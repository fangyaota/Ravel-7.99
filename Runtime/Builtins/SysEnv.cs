namespace Ravel.Runtime;

using static Ravel.Runtime.Interpreter;
using static Ravel.Runtime.SysKit;

internal static class SysEnv
{
    [Sys("Args")]
    public static RuntimeValue ScriptArgList(Interpreter self, RuntimeValue _)
        => new ListVal([.. self.ScriptArgs.Select(a => (RuntimeValue)new StringVal(a))]);

    [Sys("Env")]
    public static RuntimeValue GetEnv(RuntimeValue a) => Fs(Messages.T("runtime.io.op_read_env"), () =>
    {
        var name = EnvName(a, "Env");
        var v = Environment.GetEnvironmentVariable(name);
        if (v == null) throw new RuntimeException(Messages.T("runtime.io.env_var_missing", name), ErrorKind.Key);
        return new StringVal(v);
    });

    [Sys("EnvOr")]
    public static RuntimeValue GetEnvOr(RuntimeValue a, RuntimeValue b) => Fs(Messages.T("runtime.io.op_read_env"), () =>
    {
        var name = EnvName(a, "EnvOr");
        var dflt = As<StringVal>(b, Messages.T("runtime.io.arg_default", "EnvOr")).Value;
        return new StringVal(Environment.GetEnvironmentVariable(name) ?? dflt);
    });

    [Sys("SetEnv")]
    public static RuntimeValue SetEnv(RuntimeValue a, RuntimeValue b) => Fs(Messages.T("runtime.io.op_set_env"), () =>
    {
        var name = EnvName(a, "SetEnv");
        var value = As<StringVal>(b, Messages.T("runtime.io.arg_value", "SetEnv")).Value;

        Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.Process);
        return VoidVal.Instance;
    });

    [Sys("UnsetEnv")]
    public static RuntimeValue UnsetEnv(RuntimeValue a) => Fs(Messages.T("runtime.io.op_delete_env"), () =>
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
