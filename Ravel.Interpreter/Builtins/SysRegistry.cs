namespace Ravel.Runtime;

using System.Reflection;

internal static class SysRegistry
{
    private static readonly List<(string Name, MethodInfo Method)> Found = Scan();

    public static void Register(Interpreter self, Action<string, FunctionVal> def)
    {
        foreach (var (name, method) in Found)
            def(name, Bind(self, method));
    }

    private static List<(string, MethodInfo)> Scan()
    {
        var found = new List<(string, MethodInfo)>();
        foreach (var type in typeof(Interpreter).Assembly.GetTypes())
        foreach (var m in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (m.GetCustomAttribute<SysAttribute>() is not { } attr) continue;

            if (!Check(m, out var why))
                throw new InvalidOperationException(Messages.T("runtime.class.bad_signature", Messages.T("runtime.interop.builtin_label", attr.Name)));
            if (found.Any(f => f.Item1 == attr.Name))
                throw new InvalidOperationException(Messages.T("runtime.interop.builtin_registered_twice",attr.Name));

            found.Add((attr.Name, m));
        }

        found.Sort((a, b) => string.CompareOrdinal(a.Item1, b.Item1));
        return found;
    }

    private static bool Check(MethodInfo m, out string why)
    {
        var ps = m.GetParameters();
        var first = ps.Length > 0 && typeof(IInterpreter).IsAssignableFrom(ps[0].ParameterType);

        if (m.ReturnType != typeof(RuntimeValue)) { why = Messages.T("runtime.class.bad_signature_why_return"); return false; }
        if (ps.Skip(first ? 1 : 0).Any(p => p.ParameterType != typeof(RuntimeValue)))
        {
            why = Messages.T("runtime.class.bad_signature_why_params");
            return false;
        }

        var arity = ps.Length - (first ? 1 : 0);
        if (arity is < 1 or > 3) { why = Messages.T("runtime.class.bad_signature_why_arity", arity); return false; }
        why = "";
        return true;
    }

    private static FunctionVal Bind(Interpreter self, MethodInfo m) => ClassRegistry.Fn(self, m);
}
