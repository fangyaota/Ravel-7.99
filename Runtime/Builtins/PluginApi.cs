namespace Ravel.Runtime;

using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Ravel.Runtime.Values;

[AttributeUsage(AttributeTargets.Class)]
public sealed class RavelModuleAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class RavelFnAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class RavelConstAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class RavelPropertyAttribute(string name) : Attribute
{
    public string Name { get; } = name;
    public bool ReadOnly { get; set; }
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class RavelClassAttribute(string name) : Attribute
{
    public string Name { get; } = name;

    public string Parent { get; init; } = "Object";

    public string? Implements { get; init; }
}

public readonly record struct GuardRule(Func<Exception, bool> Fault, ErrorKind Kind, Func<string, Exception, string> Message)
{
    public static GuardRule Keyed(Func<Exception, bool> fault, ErrorKind kind, string key)
        => new(fault, kind, (what, ex) => Messages.T(key, what, ex.Message));

    internal static GuardRule? Of(GuardRule[] rules, Exception ex)
    {
        if (ex is RuntimeException or ExitException or SyntaxException) return null;
        foreach (var rule in rules)
            if (rule.Fault(ex))
                return rule;
        return null;
    }
}

public static class PluginKit
{
    public static int Compare(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.Less(a, b) ? -1 : BuiltinClasses.Less(b, a) ? 1 : 0;

    public static List<RuntimeValue> Elements(RuntimeValue container, string what)
        => BuiltinClasses.ElementsOf(container, what);

    public static RuntimeValue Key(RuntimeValue k, string _what) => k;

    public static ClassVal ClassOf(string name, string? what = null) => BuiltinClasses.ClassOf(name, what ?? Messages.T("runtime.class.what_type"));

    public static ClassVal New(string name) => BuiltinClasses.New(name);

    public static string Guard(Func<string> show) => ShowDepth.Guard(show);

    public static RuntimeException Fail(string message, ErrorKind kind = ErrorKind.Value)
        => new(message, kind);

    public static RuntimeValue Void => VoidVal.Instance;

    public static ClassVal Any => BuiltinClasses.Object;

    public static FunctionVal Closure(string parameter, Func<RuntimeValue, RuntimeValue> body)
        => new NativeClosure(parameter, BuiltinClasses.Object, (_, v) => body(v));

    public static StringVal Text(RuntimeValue v, string what) => Interpreter.As<StringVal>(v, what);

    public static DictVal Dict(RuntimeValue v, string what) => Interpreter.As<DictVal>(v, what);

    public static ListVal List(RuntimeValue v, string what) => Interpreter.As<ListVal>(v, what);

    public static int Int(RuntimeValue v, string what) => BuiltinClasses.IntArg(v, what);

    public static int Limit(string name, RuntimeValue v)
    {
        if (v is not IntVal iv)
            throw new RuntimeException(Messages.T("runtime.builtin.limit_needs_int", name, v.Type), ErrorKind.Argument);
        if (iv.Value < 1)
            throw new RuntimeException(Messages.T("runtime.builtin.limit_needs_positive", name, iv.Value), ErrorKind.Argument);
        return iv.Value;
    }

    public static bool Bool(RuntimeValue v, string what) => Interpreter.As<BoolVal>(v, what).Value;

    public static char Char(RuntimeValue v, string what) => Interpreter.As<CharVal>(v, what).Value;

    public static double Num(RuntimeValue v, string what)
        => BuiltinClasses.TryAsDouble(v, out var d)
            ? d
            : throw Fail(Messages.T("runtime.call.needs_argument", what, Messages.T("runtime.what.numeric")), ErrorKind.Type);

    public static byte[] Bytes(RuntimeValue v, string what) => SysKit.BytesOf(v, what);

    public static ListVal BytesList(byte[] bytes) => SysKit.BytesList(bytes);

    public static RuntimeValue Narrow(long n)
        => n >= int.MinValue && n <= int.MaxValue ? IntVal.Of((int)n) : new BigIntVal(n);

    public static long Long(RuntimeValue v, string what) => v switch
    {
        IntVal i => i.Value,
        BigIntVal b when b.Value >= long.MinValue && b.Value <= long.MaxValue => (long)b.Value,
        _ => throw Fail(Messages.T("runtime.call.needs_argument", what, Messages.T("runtime.what.integer")), ErrorKind.Type),
    };

    public static T[] ArrOf<T>(RuntimeValue v, string what, Func<RuntimeValue, string, T> one)
    {
        var elems = List(v, what).Elements;
        var outp = new T[elems.Count];
        for (var i = 0; i < outp.Length; i++)
            outp[i] = one(elems[i], Messages.T("runtime.what.element_of", what, i + 1));
        return outp;
    }

    public static string[] Strs(RuntimeValue v, string what)  => ArrOf(v, what, (e, w) => Text(e, w).Value);
    public static char[]   Chars(RuntimeValue v, string what) => ArrOf(v, what, (e, w) => Char(e, w));
    public static int[]    Ints(RuntimeValue v, string what)  => ArrOf(v, what, (e, w) => Int(e, w));
    public static long[]   Longs(RuntimeValue v, string what) => ArrOf(v, what, (e, w) => Long(e, w));
    public static bool[]   Bools(RuntimeValue v, string what) => ArrOf(v, what, (e, w) => Bool(e, w));
    public static double[] Reals(RuntimeValue v, string what) => ArrOf(v, what, (e, w) => Num(e, w));

    public static string PathOf(RuntimeValue v, string what) => SysKit.PathOf(v, what);

    public static string Show(RuntimeValue v) => Interpreter.Show(v);

    public static void NeedFile(string p, string what) => SysKit.NeedFile(p, what);

    public static void NeedParentDir(string p, string what) => SysKit.NeedParentDir(p, what);

    public static RuntimeValue? Opt(DictVal d, string key) => SysKit.Opt(d, key);

    public static string OptText(DictVal d, string key, string dflt) => SysKit.OptText(d, key, dflt);
    public static int OptInt(DictVal d, string key, int dflt) => SysKit.OptInt(d, key, dflt);
    public static bool OptBool(DictVal d, string key, bool dflt) => SysKit.OptBool(d, key, dflt);

    public static object? ToNet(RuntimeValue v) => NetBridge.ToNet(v);

    public static RuntimeValue ToRavel(object? o) => NetBridge.ToRavel(o);

    public static string NetShow(object? o) => NetBridge.Show(o);

    public static RuntimeValue Wrap(object? v, string className)
        => BuiltinClasses.ClassOrNull(className) is { } cls ? new DotNetVal(v, cls) : new DotNetVal(v);

    public static object? ToObject(RuntimeValue v, Type target, string what)
        => NetBridge.To(NetBridge.ToNet(v), target, what);

    public static void RegisterConverter(Type target, Func<object?, Type, object?> conv)
        => NetBridge.Register(target, conv);

    public static RuntimeValue Guarded(string what, Func<RuntimeValue> body) => SysKit.Fs(what, body);

    public static RuntimeValue Guarded(string what, Func<RuntimeValue> body, GuardRule[] rules)
        => SysKit.Guarded(what, body, rules);

    public static Task<RuntimeValue> GuardedAsync(string what, Func<Task<RuntimeValue>> body, GuardRule[] rules)
        => SysKit.GuardedAsync(what, body, rules);

    public static RuntimeValue Await(Task<RuntimeValue> task) => task.GetAwaiter().GetResult();
}

internal static class PluginLoader
{
    public static void Load(Interpreter self, Assembly asm, Scope global, Dictionary<string, ModuleVal> modules)
    {
        HookDependencies(asm);

        var found = new List<Found>();

        foreach (var type in asm.GetTypes())
        {
            var module = type.GetCustomAttribute<RavelModuleAttribute>()?.Name;
            var cls = type.GetCustomAttribute<RavelClassAttribute>();

            if (cls is not null) InstallClass(self, type, cls, module, global, modules);
            if (module is null) continue;

            foreach (var m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (m.GetCustomAttribute<RavelFnAttribute>() is { } fn)
                    found.Add(new Found(module, fn.Name, m, null));

                else if (m.GetCustomAttribute<RavelPropertyAttribute>() is { } prop)
                    found.Add(new Found(module, prop.Name, m, null, Property: true, ReadOnly: prop.ReadOnly));

            foreach (var f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (f.GetCustomAttribute<RavelConstAttribute>() is { } c)
                    found.Add(new Found(module, c.Name, null, ReadField(f)));
        }

        found.Sort((a, b) => string.CompareOrdinal(a.Module, b.Module) is var m && m != 0
            ? m
            : string.CompareOrdinal(a.Name, b.Name));

        foreach (var f in found)
        {

            var scope = ScopeOf(self, f.Module, global, modules);

            if (f.Property)
            {

                var slot = scope.DefineOrReplace(f.Name, ClassRegistry.PropertyOf(self, f.Method!));
                slot.SetAttr(Attr.By);
                if (f.ReadOnly) slot.SetAttr(Attr.Readonly);
                continue;
            }

            scope.DefineOrReplace(f.Name, f.Method is null ? f.Value! : ClassRegistry.Fn(self, f.Method));
        }
    }

    private readonly record struct Found(string Module, string Name, MethodInfo? Method, RuntimeValue? Value,
                                         bool Property = false, bool ReadOnly = false);

    private static RuntimeValue ReadField(FieldInfo f)
        => f.GetValue(null) as RuntimeValue
           ?? throw new InvalidOperationException(
               Messages.T("runtime.what.const_needs_static_readonly", f.DeclaringType?.Name, f.Name, f.FieldType.Name));

    private static void InstallClass(Interpreter self, Type type, RavelClassAttribute cls, string? module,
                                     Scope global, Dictionary<string, ModuleVal> modules)
    {

        if (!Known(cls.Name))
        {
            var klass = BuiltinClasses.New(cls.Name);
            var parent = BuiltinClasses.ClassOf(cls.Parent, Messages.T("runtime.what.parent_of", cls.Name));
            BuiltinClasses.Link(klass, parent, BuiltinClasses.Type);
            BuiltinClasses.AddType(klass);

            if (cls.Implements is { } impl)
            {
                if (impl != "IValue")
                    throw new InvalidOperationException(
                        Messages.T("runtime.interop.unsupported_implements"));
                klass.IsValueLike = true;
            }

            var members = MemberSet.Scan(type, (parent as ClassVal)?.Members ?? ObjectMembers.Set);
            klass.Members = members;

            if (members.Ctor is { } ctor)
                BuiltinClasses.BuiltinCtor(klass, ctor);
        }

        if (module is not null)
            ScopeOf(self, module, global, modules)
                .DefineOrReplace(cls.Name, BuiltinClasses.ClassOf(cls.Name));
    }

    private static bool Known(string name)
        => BuiltinClasses.AllTypes.Any(t => t.DisplayName == name);

    private static void HookDependencies(Assembly asm)
    {
        Dirs.Add(Path.GetDirectoryName(asm.Location)!);
        if (_hooked) return;
        _hooked = true;

        AssemblyLoadContext.Default.ResolvingUnmanagedDll += (_, name) =>
        {
            foreach (var dir in Dirs)
            {
                if (FindNative(dir, name) is not { } p) continue;
                return NativeLibrary.Load(p);
            }

            return IntPtr.Zero;
        };
    }

    private static string? FindNative(string dir, string name)
    {
        var rid = RuntimeInformation.RuntimeIdentifier;
        foreach (var suffix in new[] { ".dll", ".so", ".dylib" })
        {
            var flat = Path.Combine(dir, name + suffix);
            if (File.Exists(flat)) return flat;

            var underRuntimes = Path.Combine(dir, "runtimes", rid, "native", name + suffix);
            if (File.Exists(underRuntimes)) return underRuntimes;
        }

        return null;
    }

    private static readonly List<string> Dirs = [];
    private static bool _hooked;

    private static Scope ScopeOf(Interpreter self, string name, Scope global, Dictionary<string, ModuleVal> modules)
    {
        if (name.Length == 0) return global;
        if (modules.TryGetValue(name, out var mv)) return mv.Scope;

        mv = ModuleVal.WithOwnTable(name, global, self);
        modules[name] = mv;
        global.Define(name, mv);
        return mv.Scope;
    }
}
