namespace Ravel.Runtime;

using System.Collections;
using System.Reflection;
using Ravel.Runtime.Values;

internal static class ByteCodes
{
    private sealed record Shape(ConstructorInfo Ctor, PropertyInfo[] Props);

    private static readonly Dictionary<string, Type> Kinds = new(StringComparer.Ordinal);

    private static readonly Dictionary<Type, Shape> Shapes = [];

    static ByteCodes()
    {
        foreach (var t in typeof(AstNode).Assembly.GetTypes())
            if (!t.IsAbstract && t != typeof(AstNode) && typeof(AstNode).IsAssignableFrom(t))
                Kinds[t.Name] = t;
    }

    private static Shape ShapeOf(Type t)
    {
        if (Shapes.TryGetValue(t, out var shape)) return shape;

        var ctor = t.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var names = ctor.GetParameters().Select(p => p.Name!).ToHashSet(StringComparer.Ordinal);
        var props = t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(p => names.Contains(p.Name) && p.CanRead)
            .ToArray();

        shape = new Shape(ctor, props);
        Shapes[t] = shape;
        return shape;
    }

    public static ByteCodesVal From(AstNode node)
    {
        var shape = ShapeOf(node.GetType());
        var values = new Dictionary<string, RuntimeValue>(StringComparer.Ordinal);
        foreach (var p in shape.Props) values[p.Name] = ToValue(p.GetValue(node));
        return new ByteCodesVal(node.GetType().Name, node.Line, node.Column, values);
    }

    private static RuntimeValue ToValue(object? v) => v switch
    {
        null => VoidVal.Instance,
        RuntimeValue rv => rv,
        AstNode n => From(n),
        string s => new StringVal(s),
        char c => new StringVal(c.ToString()),
        bool b => new BoolVal(b),
        int i => IntVal.Of(i),
        Enum e => new StringVal(e.ToString()),
        IEnumerable seq => ListOf(seq),
        _ => new StringVal(v.ToString() ?? ""),
    };

    private static ListVal ListOf(IEnumerable seq)
    {
        var items = new List<RuntimeValue>();
        foreach (var item in seq) items.Add(ToValue(item));
        return new ListVal(items);
    }

    public static AstNode ToNode(ByteCodesVal tree)
    {
        if (!Kinds.TryGetValue(tree.Kind, out var type))
            throw new RuntimeException(Messages.T("runtime.bytecodes.unknown_kind", tree.Kind), ErrorKind.Value);

        var shape = ShapeOf(type);
        var ps = shape.Ctor.GetParameters();
        var args = new object?[ps.Length];

        for (var i = 0; i < ps.Length; i++)
        {
            var p = ps[i];
            if (tree.Values.TryGetValue(p.Name!, out var v)) args[i] = FromValue(v, p.ParameterType, tree, p.Name!);
            else if (p.HasDefaultValue) args[i] = p.DefaultValue;
            else throw new RuntimeException(Messages.T("runtime.bytecodes.missing_field", tree.Kind, p.Name!), ErrorKind.Key);
        }

        AstNode made;
        try { made = (AstNode)shape.Ctor.Invoke(args)!; }
        catch (Exception e)
        {
            throw new RuntimeException(Messages.T("runtime.bytecodes.invalid_node", tree.Kind, e.InnerException?.Message ?? e.Message), ErrorKind.Value);
        }

        if (made is NumberLiteral nl && !IsNumber(nl))
            throw new RuntimeException(Messages.T("runtime.bytecodes.invalid_number", nl.Lexeme), ErrorKind.Value);

        return made with { Line = tree.Line, Column = tree.Column };
    }

    private static bool IsNumber(NumberLiteral nn)
    {
        if (nn.Lexeme.Length == 0) return false;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var text = nn.Digits;
        return nn.Suffix switch
        {
            'f' => double.TryParse(text, System.Globalization.NumberStyles.Float, ci, out _),
            'n' when !nn.IsFloat => System.Numerics.BigInteger.TryParse(text, System.Globalization.NumberStyles.Integer, ci, out _),
            'i' when !nn.IsFloat => int.TryParse(text, System.Globalization.NumberStyles.None, ci, out _),
            '\0' => nn.IsFloat
                ? double.TryParse(text, System.Globalization.NumberStyles.Float, ci, out _)
                : int.TryParse(text, System.Globalization.NumberStyles.None, ci, out _) || System.Numerics.BigInteger.TryParse(text, System.Globalization.NumberStyles.Integer, ci, out _),
            _ => false,
        };
    }

    private static object? FromValue(RuntimeValue v, Type t, ByteCodesVal owner, string field)
    {
        if (t == typeof(RuntimeValue)) return v;

        if (typeof(AstNode).IsAssignableFrom(t))
            return v is ByteCodesVal tv ? ToNode(tv) : throw Mismatch(owner, field, t, v);

        if (v is VoidVal) return t.IsValueType ? throw Mismatch(owner, field, t, v) : null;

        if (t == typeof(string)) return v is StringVal s ? s.Value : throw Mismatch(owner, field, t, v);
        if (t == typeof(int)) return v is IntVal i ? i.Value : throw Mismatch(owner, field, t, v);
        if (t == typeof(bool)) return v is BoolVal b ? b.Value : throw Mismatch(owner, field, t, v);
        if (t == typeof(char))
            return v is StringVal c && c.Value.Length == 1 ? c.Value[0] : throw Mismatch(owner, field, t, v);

        if (t.IsEnum)
            return v is StringVal es && Enum.TryParse(t, es.Value, false, out var e)
                ? e
                : throw Mismatch(owner, field, t, v);

        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
        {
            if (v is not ListVal list) throw Mismatch(owner, field, t, v);
            var inner = t.GetGenericArguments()[0];
            var made = (IList)Activator.CreateInstance(t)!;
            foreach (var item in list.Elements) made.Add(FromValue(item, inner, owner, field));
            return made;
        }

        throw Mismatch(owner, field, t, v);
    }

    private static RuntimeException Mismatch(ByteCodesVal owner, string field, Type want, RuntimeValue got)
        => new(Messages.T("runtime.bytecodes.field_type", owner.Kind, field, want.Name, got.Type), ErrorKind.Argument);

    public static string Source(ByteCodesVal tree)
    {
        try
        {
            return AstPrinter.Source(ToNode(tree));
        }
        catch (RuntimeException)
        {
            return "<tree " + tree.Kind + ">";
        }
    }
}
