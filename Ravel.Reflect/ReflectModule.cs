using System.Reflection;

namespace Ravel.Runtime;

[RavelModule("Reflect")]
internal static class ReflectModule
{
    [RavelFn("Type")]
    public static RuntimeValue Type(RuntimeValue name)
    {
        var n = PluginKit.Text(name, Messages.T("runtime.reflect.arg_type_name", "Reflect.Type")).Value;
        var t = System.Type.GetType(n, throwOnError: false)
                ?? AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType(n, throwOnError: false))
                    .FirstOrDefault(x => x is not null);
        if (t is null)
            throw PluginKit.Fail(
                Messages.T("runtime.reflect.type_not_found", n), ErrorKind.Name);
        return new DotNetTypeVal(t);
    }

    [RavelFn("New")]
    public static RuntimeValue New(RuntimeValue t, RuntimeValue args)
    {
        var type = TypeOf(t, Messages.T("runtime.what.type_of", "Reflect.New")).DotNetType;
        var argv = Args(args);
        var ctors = type.GetConstructors()
            .Where(c => c.GetParameters().Length == argv.Length).ToList();
        if (ctors.Count == 0)
            throw PluginKit.Fail(
                Messages.T("runtime.reflect.ctor_count", type.Name, argv.Length,
                           ArityList(type.GetConstructors().Select(c => c.GetParameters().Length))),
                ErrorKind.Argument);
        return TryEach(ctors, c => c.Invoke(argv), Messages.T("runtime.reflect.construct", type.Name));
    }

    [RavelFn("Call")]
    public static RuntimeValue Call(RuntimeValue obj, RuntimeValue name, RuntimeValue args)
    {
        var n = PluginKit.Text(name, Messages.T("runtime.reflect.arg_method_name", "Reflect.Call")).Value;
        var argv = Args(args);

        if (obj is DotNetTypeVal tv) return CallStatic(tv.DotNetType, n, argv);

        var target = PluginKit.ToNet(obj);
        if (target is null) throw PluginKit.Fail(Messages.T("runtime.reflect.call_needs_target", n));
        return CallInstance(target.GetType(), target, n, argv);
    }

    [RavelFn("Text")]
    public static RuntimeValue Text(RuntimeValue v) => new StringVal(PluginKit.NetShow(PluginKit.ToNet(v)));

    [RavelFn("Unwrap")]
    public static RuntimeValue Unwrap(RuntimeValue v) => v is DotNetVal dn ? PluginKit.ToRavel(dn.Value) : v;

    private static RuntimeValue CallStatic(Type type, string name, object?[] argv)
    {
        var pick = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == name && m.GetParameters().Length == argv.Length).ToList();
        if (pick.Count == 0) throw NoMember(type, name, argv.Length, static_: true);
        return TryEach(pick, m => m.Invoke(null, argv), type.Name + "." + name);
    }

    private static RuntimeValue CallInstance(Type type, object? target, string name, object?[] argv)
    {
        var pick = type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.Name == name && m.GetParameters().Length == argv.Length).ToList();
        if (pick.Count > 0)
            return TryEach(pick, m => m.Invoke(target, argv), type.Name + "." + name);

        var prop = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        if (prop is not null && prop.GetIndexParameters().Length == argv.Length)
        {
            try { return Invoke(() => prop.GetValue(target, argv), type.Name + "." + name); }
            catch (ArgumentException ex) { throw BindFail(type.Name + "." + name, ex); }
        }

        throw NoMember(type, name, argv.Length, static_: false);
    }

    private static RuntimeValue TryEach<T>(List<T> pick, Func<T, object?> go, string what)
        where T : MethodBase
    {
        string? last = null;
        foreach (var m in pick)
        {
            try
            {
                return Invoke(() => go(m), what);
            }
            catch (ArgumentException ex)
            {
                last = ex.Message;
            }
        }
        throw PluginKit.Fail(Messages.T("runtime.reflect.args_mismatch", what, pick.Count, last), ErrorKind.Type);
    }

    private static RuntimeValue Invoke(Func<object?> go, string what)
    {
        try { return new DotNetVal(go()); }
        catch (TargetInvocationException ex)
        {
            var inner = ex.InnerException ?? ex;
            throw PluginKit.Fail(Messages.T("runtime.reflect.net_threw", what, inner.GetType().Name, inner.Message), ErrorKind.Value);
        }
    }

    private static RuntimeException BindFail(string what, ArgumentException ex)
        => PluginKit.Fail(Messages.T("runtime.reflect.bind_mismatch", what, ex.Message), ErrorKind.Type);

    private static RuntimeException NoMember(Type type, string name, int n, bool static_)
    {
        var scope = Messages.T(static_ ? "runtime.reflect.scope_static" : "runtime.reflect.scope_instance");
        var arities = type.GetMethods(BindingFlags.Public | (static_ ? BindingFlags.Static : BindingFlags.Instance))
            .Where(m => m.Name == name).Select(m => m.GetParameters().Length).ToList();
        var more = arities.Count > 0
            ? Messages.T("runtime.reflect.no_member_arity_mismatch", ArityList(arities))
            : Messages.T("runtime.reflect.no_member_missing");
        return PluginKit.Fail(Messages.T("runtime.reflect.no_member", type.Name, n, scope, name, more), ErrorKind.Attribute);
    }

    private static string ArityList(IEnumerable<int> arities)
    {
        var xs = arities.Distinct().OrderBy(x => x).Select(x => Messages.T("runtime.reflect.arity_count", x)).ToList();
        return xs.Count == 0 ? Messages.T("runtime.reflect.arity_none") : string.Join(" / ", xs);
    }

    private static DotNetTypeVal TypeOf(RuntimeValue v, string what) => v switch
    {
        DotNetTypeVal t => t,
        DotNetVal d => new DotNetTypeVal(d.Value?.GetType() ?? typeof(object)),
        _ => throw PluginKit.Fail(Messages.T("runtime.reflect.not_type", what), ErrorKind.Type)
    };

    private static object?[] Args(RuntimeValue v) => v switch
    {
        ListVal l => [.. l.Elements.Select(PluginKit.ToNet)],
        VoidVal => [],
        _ => throw PluginKit.Fail(Messages.T("runtime.reflect.args_not_list", v.Type), ErrorKind.Argument)
    };
}
