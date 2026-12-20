using System.Text;

namespace Ravel.Runtime;

using static Ravel.Runtime.Interpreter;
using static Ravel.Runtime.SysKit;

internal static class SysCmd
{

    [Sys("Cmd")]
    public static RuntimeValue RunCmd(RuntimeValue a) => Await(Messages.T("runtime.io.op_run_cmd"), () => RunCmdCore(a));

    [Sys("CmdTask")]
    public static RuntimeValue CmdTask(RuntimeValue a) => new WaitableVal(FsAsync(Messages.T("runtime.io.op_run_cmd"), () => RunCmdCore(a)));

    private static async Task<RuntimeValue> RunCmdCore(RuntimeValue a)
    {
        var command = As<StringVal>(a, Messages.T("runtime.io.arg_command", "cmd")).Value;
        var windows = OperatingSystem.IsWindows();
        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = windows ? "cmd.exe" : "/bin/sh",
            Arguments = (windows ? "/c " : "-c ") + command,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var proc = System.Diagnostics.Process.Start(psi)
            ?? throw new RuntimeException(Messages.T("runtime.io.process_start_failed"), ErrorKind.Io);

        var outTask = ReadAllBytes(proc.StandardOutput.BaseStream);
        var errTask = ReadAllBytes(proc.StandardError.BaseStream);
        await proc.WaitForExitAsync();

        var entries = new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("out")] = new StringVal(DecodeOutput(await outTask)),
            [new StringVal("err")] = new StringVal(DecodeOutput(await errTask)),
            [new StringVal("code")] = IntVal.Of(proc.ExitCode),
        };
        return new DictVal(entries);
    }

    public static async Task<byte[]> ReadAllBytes(Stream s)
    {
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms);
        return ms.ToArray();
    }

    [Sys("Open")]
    public static RuntimeValue Open(RuntimeValue a)
    {
        var target = As<StringVal>(a, Messages.T("runtime.io.arg_target", "Open")).Value;

        if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) || uri.IsFile)
        {
            if (!File.Exists(target) && !Directory.Exists(target))
                throw new RuntimeException(Messages.T("runtime.io.open_path_not_found", target), ErrorKind.Io);
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target)
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception
                                      or InvalidOperationException
                                      or FileNotFoundException)
        {
            throw new RuntimeException(Messages.T("runtime.io.open_failed", target, ex.Message), ErrorKind.Io);
        }

        return VoidVal.Instance;
    }

    public static string DecodeOutput(byte[] bytes)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (System.Text.DecoderFallbackException)
        {
            return Console.OutputEncoding.GetString(bytes);
        }
    }
}
