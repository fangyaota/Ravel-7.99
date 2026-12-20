using System.Collections;
using System.Numerics;

namespace Ravel.Runtime;

internal static class NetBridge
{
    public static object? ToNet(RuntimeValue v) => v switch
    {
        DotNetVal dn => dn.Value,
        DotNetTypeVal dt => dt.DotNetType,
        IntVal i => i.Value,

        BigIntVal b when b.Value >= long.MinValue && b.Value <= long.MaxValue => (long)b.Value,
        RealVal r => r.Value,
        BoolVal b => b.Value,
        StringVal s => s.Value,
        CharVal c => c.Value,
        VoidVal => null,
        ListVal l => l.Elements.Select(ToNet).ToArray(),

        FunctionVal => throw new RuntimeException(
            Messages.T("runtime.interop.ravel_function_not_callable"), ErrorKind.Type),
        _ => throw new RuntimeException(Messages.T("runtime.interop.value_not_convertible"), ErrorKind.Type),
    };

    public static RuntimeValue FromNet(object? o) => new DotNetVal(o);

    public static RuntimeValue ToRavel(object? o) => o switch
    {
        null => VoidVal.Instance,
        RuntimeValue rv => rv,
        bool b => new BoolVal(b),
        string s => new StringVal(s),
        char c => new CharVal(c),
        byte or sbyte or short or ushort or int => IntVal.Of(Convert.ToInt32(o)),
        uint u => u <= int.MaxValue ? IntVal.Of((int)u) : new BigIntVal(u),
        long l => l is >= int.MinValue and <= int.MaxValue ? IntVal.Of((int)l) : new BigIntVal(l),
        float f => new RealVal(f),
        double d => new RealVal(d),
        decimal m => new RealVal((double)m),
        BigInteger bi => new BigIntVal(bi),

        IEnumerable seq => ListFromNet(seq),
        _ => new DotNetVal(o)
    };

    public static string Show(object? o) => o is null ? "()" : o.ToString() ?? o.GetType().Name;

    private static readonly List<(Type Target, Func<object?, Type, object?> Conv)> Rules = [];

    public static void Register(Type target, Func<object?, Type, object?> conv)
        => Rules.Add((target, conv));

    public static object? To(object? v, Type target, string what)
    {
        if (v is null) return null;
        if (target == typeof(object)) return v;
        if (target.IsInstanceOfType(v)) return v;

        for (var i = Rules.Count - 1; i >= 0; i--)
        {
            var (t, conv) = Rules[i];
            if (t == target || (t.IsGenericTypeDefinition && target.IsGenericType
                                && target.GetGenericTypeDefinition() == t))
                return conv(v, target);
        }

        var under = Nullable.GetUnderlyingType(target);
        if (under is not null) return To(v, under, what);

        if (target.IsArray && target.GetArrayRank() == 1 && v is object?[] arr)
        {
            var elem = target.GetElementType()!;
            var outp = Array.CreateInstance(elem, arr.Length);
            for (var i = 0; i < arr.Length; i++)
                outp.SetValue(To(arr[i], elem, Messages.T("runtime.what.element_of", what, i + 1)), i);
            return outp;
        }

        if (v is object?[] seq && target.IsGenericType && target.GetGenericArguments().Length == 1)
        {
            var arg = target.GetGenericArguments()[0];
            var arrT = arg.MakeArrayType();
            if (target.IsAssignableFrom(arrT)) return To(seq, arrT, what);
            if (target.IsAssignableFrom(typeof(List<>).MakeGenericType(arg)))
                return Activator.CreateInstance(typeof(List<>).MakeGenericType(arg), To(seq, arrT, what));
        }

        if (target.IsEnum)
        {
            if (v is string es) return Enum.Parse(target, es, ignoreCase: true);
            if (v is IConvertible) return Enum.ToObject(target, v);
        }

        if (v is IConvertible && typeof(IConvertible).IsAssignableFrom(target))
        {
            try { return Convert.ChangeType(v, target); }
            catch (Exception)
            {
                throw new RuntimeException(Messages.T("runtime.interop.conversion_failed_context", Show(v), target.Name, what), ErrorKind.Type);
            }
        }

        throw new RuntimeException(
            Messages.T("runtime.interop.no_registered_converter",what,Show(v)), ErrorKind.Type);
    }

    private static ListVal ListFromNet(IEnumerable seq)
    {
        var items = new List<RuntimeValue>();
        foreach (var x in seq) items.Add(FromNet(x));
        return new ListVal(items);
    }
}
