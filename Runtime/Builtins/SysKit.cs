namespace Ravel.Runtime;

internal static class SysKit
{
    public static string PathOf(RuntimeValue v, string what)
        => v is StringVal s
            ? s.Value
            : throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", what + " ", Messages.T("runtime.builtin.arg_path_string"), v.Type), ErrorKind.Argument);

    public static void NeedFile(string p, string what)
    {
        if (Directory.Exists(p))
            throw new RuntimeException(Messages.T("runtime.io.path_is_directory", what, p), ErrorKind.Io);
        if (!File.Exists(p))
            throw new RuntimeException(Messages.T("runtime.io.file_not_found", what, p), ErrorKind.Io);
    }

    public static void NeedParentDir(string p, string what)
    {

        var cut = Math.Max(p.LastIndexOf('/'), p.LastIndexOf('\\'));
        if (cut <= 0) return;
        var dir = p[..cut];
        if (!Directory.Exists(dir))
            throw new RuntimeException(Messages.T("runtime.io.parent_dir_not_found", what, dir), ErrorKind.Io);
    }

    public static string EnvName(RuntimeValue v, string what)
    {
        var name = Interpreter.As<StringVal>(v, Messages.T("runtime.io.arg_name", what)).Value;
        if (name.Length == 0) throw new RuntimeException(Messages.T("runtime.io.env_name_empty"), ErrorKind.Value);
        return name;
    }

    public static RuntimeValue Fs(string what, Func<RuntimeValue> body) => Guarded(what, body, FsFaults);

    public static RuntimeValue Pure(string what, Func<RuntimeValue> body) => Guarded(what, body, PureFaults);

    public static Task<RuntimeValue> FsAsync(string what, Func<Task<RuntimeValue>> body)
        => GuardedAsync(what, body, FsFaults);

    public static RuntimeValue Await(string what, Func<Task<RuntimeValue>> body)
        => Fs(what, () => PluginKit.Await(body()));

    private static readonly GuardRule[] PureFaults =
    [
        new(_ => true, ErrorKind.Value, (what, ex) => Messages.T("runtime.io.native_exception", what, ex.GetType().Name)),
    ];

    private static readonly GuardRule[] FsFaults =
    [
        GuardRule.Keyed(IsFsFault, ErrorKind.Io, "runtime.io.operation_failed"),
        new(_ => true, ErrorKind.Value, (what, ex) => Messages.T("runtime.io.native_exception", what, ex.GetType().Name)),
    ];

    public static RuntimeValue Guarded(string what, Func<RuntimeValue> body, GuardRule[] rules)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (GuardRule.Of(rules, ex) is { } rule)
        {
            throw new RuntimeException(rule.Message(what, ex), rule.Kind);
        }
    }

    public static async Task<RuntimeValue> GuardedAsync(string what, Func<Task<RuntimeValue>> body, GuardRule[] rules)
    {
        try
        {
            return await body();
        }
        catch (Exception ex) when (GuardRule.Of(rules, ex) is { } rule)
        {
            throw new RuntimeException(rule.Message(what, ex), rule.Kind);
        }
    }

    private static bool IsFsFault(Exception ex)
        => ex is IOException or UnauthorizedAccessException or ArgumentException
           or OverflowException
           or NotSupportedException or System.Security.SecurityException;

    public static RuntimeValue? Opt(DictVal d, string key)
        => d.Entries.TryGetValue(new StringVal(key), out var v) && v is not VoidVal ? v : null;

    public static string OptText(DictVal d, string key, string dflt) => Opt(d, key) is StringVal s ? s.Value : dflt;
    public static int OptInt(DictVal d, string key, int dflt) => Opt(d, key) is IntVal i ? i.Value : dflt;
    public static bool OptBool(DictVal d, string key, bool dflt) => Opt(d, key) is BoolVal b ? b.Value : dflt;

    public static byte[] BytesOf(RuntimeValue v, string what)
    {
        if (v is not ListVal l)
            throw new RuntimeException(Messages.T("runtime.io.not_byte_list",what), ErrorKind.Type);

        var bytes = new byte[l.Elements.Count];
        for (var i = 0; i < bytes.Length; i++)
        {
            if (l.Elements[i] is not IntVal n || n.Value is < 0 or > 255)
                throw new RuntimeException(Messages.T("runtime.io.byte_out_of_range",what,i), ErrorKind.Value);
            bytes[i] = (byte)n.Value;
        }

        return bytes;
    }

    public static ListVal BytesList(byte[] bytes) => new([.. bytes.Select(b => (RuntimeValue)IntVal.Of(b))]);
}
