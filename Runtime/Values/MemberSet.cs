namespace Ravel.Runtime.Values;

using System.Reflection;

internal interface IMemberSet
{
    IEnumerable<string> Names { get; }

    FunctionVal? Ctor { get; }

    Variable? Create(ClassVal owner, string name);
}

internal enum MemberKind
{
    Method,
    Operator,
    Property,
    Value,
}

internal sealed class MemberSet : IMemberSet
{
    private readonly record struct Spec(MethodInfo? Method, RuntimeValue? Value, MemberKind Kind, bool ReadOnly);

    private readonly Dictionary<string, Spec> _own = new(StringComparer.Ordinal);

    private readonly Dictionary<string, MethodInfo> _setters = new(StringComparer.Ordinal);
    private readonly List<string> _order = [];
    private readonly IMemberSet? _parent;

    private MemberSet(IMemberSet? parent) => _parent = parent;

    public FunctionVal? Ctor { get; private set; }

    internal static MemberSet Scan(Type spec, IMemberSet? parent = null)
    {
        var set = new MemberSet(parent);
        for (var t = spec; t is not null && t != typeof(object); t = t.BaseType)
        {
            foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Public
                                         | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (m.GetCustomAttribute<ClassCtorAttribute>() is not null)
                {
                    set.Ctor ??= FunctionVal.Direct(arg => ClassRegistry.Call(m, [arg]));
                    continue;
                }

                if (m.GetCustomAttribute<ClassPropertySetterAttribute>() is { } setter)
                {
                    set._setters[setter.Name] = m;
                    continue;
                }

                var (name, kind, readOnly) = Classify(m);
                if (name is null || !set._own.TryAdd(name, new Spec(m, null, kind, readOnly))) continue;
                set._order.Add(name);
            }

            foreach (var f in t.GetFields(BindingFlags.Static | BindingFlags.Public
                                        | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (f.GetCustomAttribute<ClassValueAttribute>() is not { } value) continue;
                if (f.GetValue(null) is not RuntimeValue built)
                    throw new InvalidOperationException(
                        Messages.T("runtime.interop.class_value_needs_runtime_value"));
                if (!set._own.TryAdd(value.Name, new Spec(null, built, MemberKind.Value, false))) continue;
                set._order.Add(value.Name);
            }
        }

        return set;
    }

    internal static IMemberSet Combine(params IMemberSet[] sets) => new Combined(sets);

    private sealed class Combined(IMemberSet[] sets) : IMemberSet
    {
        public IEnumerable<string> Names
        {
            get
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var set in sets)
                    foreach (var name in set.Names)
                        if (seen.Add(name)) yield return name;
            }
        }

        public FunctionVal? Ctor
        {
            get
            {
                foreach (var set in sets)
                    if (set.Ctor is { } ctor) return ctor;
                return null;
            }
        }

        public Variable? Create(ClassVal owner, string name)
        {
            foreach (var set in sets)
                if (set.Create(owner, name) is { } v) return v;
            return null;
        }
    }

    private static (string? Name, MemberKind Kind, bool ReadOnly) Classify(MethodInfo m)
    {
        if (m.GetCustomAttribute<ClassMethodAttribute>() is { } method)
            return (method.Name, MemberKind.Method, false);

        if (m.GetCustomAttribute<ClassOpAttribute>() is { } op)
        {

            if (!OperatorSymbols.IsSymbol(op.Op))
                throw new InvalidOperationException(
                    Messages.T("runtime.value.unknown_operator", op.Op));
            return (op.Op, MemberKind.Operator, op.ReadOnly);
        }

        if (m.GetCustomAttribute<ClassPropertyAttribute>() is { } prop)
            return (prop.Name, MemberKind.Property, prop.ReadOnly);

        return (null, default, false);
    }

    public IEnumerable<string> Names
    {
        get
        {
            foreach (var name in _order) yield return name;
            if (_parent is null) yield break;
            foreach (var name in _parent.Names)
                if (!_own.ContainsKey(name)) yield return name;
        }
    }

    public Variable? Create(ClassVal owner, string name)
    {
        if (!_own.TryGetValue(name, out var spec)) return _parent?.Create(owner, name);

        if (spec.Kind == MemberKind.Value)
        {

            var given = new Variable(name, spec.Value!);
            given.SetAttr(Attr.Readonly);
            return given;
        }

        var acc = ClassRegistry.Bind(owner, spec.Method!, name);

        if (spec.Kind == MemberKind.Property)
        {

            var put = _setters.TryGetValue(name, out var setterMethod)
                ? ClassRegistry.Bind(owner, setterMethod, name)
                : spec.ReadOnly
                    ? FunctionVal.Direct(_ => throw new RuntimeException(
                        Messages.T("runtime.builtin.property_requires_setter"), ErrorKind.Argument))
                    : acc;
            var slot = new Variable(name, new PropertyVal(acc, put));
            slot.SetAttr(Attr.By);
            if (spec.ReadOnly) slot.SetAttr(Attr.Readonly);
            return slot;
        }

        var v = new Variable(name, acc);

        v.SetAttr(Attr.Readonly);

        if (spec.ReadOnly) v.SetAttr(Attr.NoShadow);
        return v;
    }
}
