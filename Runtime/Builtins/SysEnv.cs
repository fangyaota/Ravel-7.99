namespace Ravel.Runtime;

using static Ravel.Runtime.Interpreter;
using static Ravel.Runtime.SysKit;

internal static class SysEnv
{
    [Sys("Args")]
    public static RuntimeValue ScriptArgList(Interpreter self, RuntimeValue _)
        => new ListVal([.. self.ScriptArgs.Select(a => (RuntimeValue)new StringVal(a))]);

    [Sys("Env")]
    public static RuntimeValue GetEnv(RuntimeValue a) => Fs("读环境变量", () =>
    {
        var name = EnvName(a, "Env");
        var v = Environment.GetEnvironmentVariable(name);
        if (v == null) throw new RuntimeException(Messages.T("runtime.io.env_var_missing", name), ErrorKind.Key);
        return new StringVal(v);
    });

    [Sys("EnvOr")]
    public static RuntimeValue GetEnvOr(RuntimeValue a, RuntimeValue b) => Fs("读环境变量", () =>
    {
        var name = EnvName(a, "EnvOr");
        var dflt = As<StringVal>(b, "EnvOr 的默认值").Value;
        return new StringVal(Environment.GetEnvironmentVariable(name) ?? dflt);
    });

    [Sys("SetEnv")]
    public static RuntimeValue SetEnv(RuntimeValue a, RuntimeValue b) => Fs("设环境变量", () =>
    {
        var name = EnvName(a, "SetEnv");
        var value = As<StringVal>(b, "SetEnv 的值").Value;

        if (value.Length == 0)
        {
            Environment.SetEnvironmentVariable(name, null, EnvironmentVariableTarget.Process);
            return VoidVal.Instance;
        }

        Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.Process);
        return VoidVal.Instance;
    });

    [Sys("UnsetEnv")]
    public static RuntimeValue UnsetEnv(RuntimeValue a) => Fs("删环境变量", () =>
    {
        Environment.SetEnvironmentVariable(EnvName(a, "UnsetEnv"), null, EnvironmentVariableTarget.Process);
        return VoidVal.Instance;
    });

    [Sys("EnvAll")]
    public static RuntimeValue EnvAll(RuntimeValue _)
    {
        var entries = new Dictionary<RuntimeValue, RuntimeValue>();
        foreach (var n in Environment.GetEnvironmentVariables().Keys.Cast<string>().OrderBy(n => n, StringComparer.Ordinal))
            entries[new StringVal(n)] = new StringVal(Environment.GetEnvironmentVariable(n) ?? "");
        return new DictVal(entries);
    }
}
