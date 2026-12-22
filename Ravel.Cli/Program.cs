using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using Spectre.Console.Cli;

namespace Ravel.Cli;

using Ravel.Runtime;
using Ravel.Testing;

public static class Program
{
    private static string[] _scriptArgs = [];

    private static readonly string[] HeadSwitches =
        ["-h", "--help", "-v", "--version", "-w", "--warn", "--more-control-flow", "--lang"];

    public static int Main(string[] args)
    {
        Messages.FromEnvironment();
        foreach (var error in CompilerExtensions.Registry.LoadErrors)
            Console.Error.WriteLine(Messages.T("compiler.extension.load_failed", error));
        args = TakeLang(args);

        if (CheckHead(args) != 0) return 1;

        var (head, tail) = Split(args);
        _scriptArgs = tail;

        var app = new CommandApp<RunCommand>();
        app.Configure(config =>
        {
            config.SetApplicationName("ravel");

            config.SetApplicationVersion(
                typeof(Program).Assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                    ?.InformationalVersion?.Split('+')[0] ?? "?");
            config.SetApplicationCulture(new CultureInfo("zh-CN"));
            config.Settings.StrictParsing = true;
            config.AddCommand<TestCommand>("test").WithDescription(Messages.T("cli.test_description"))
                .WithExample("test", "class")
                .WithExample("test", "pattern")
                .WithExample("test", "net", "--fast");
            config.AddCommand<StripCommand>("strip").WithDescription(Messages.T("cli.strip_description"))
                .WithExample("strip", "out/lib");
            config.AddCommand<AstCommand>("ast").WithDescription(Messages.T("cli.ast_description"))
                .WithExample("ast", "lib tests examples")
                .WithExample("ast", "--source lib/prelude.rav")
                .WithExample("ast", "--out out/ast lib tests examples");
            config.AddCommand<BcCommand>("bc").WithDescription(Messages.T("cli.bc_description"))
                .WithExample("bc", "lib/table.rav")
                .WithExample("bc", "--out out/bc lib");
            config.AddCommand<CompileCommand>("compile").WithDescription(Messages.T("cli.compile_description"))
                .WithExample("compile", "examples/smoke.rav");
            config.AddCommand<DecompileCommand>("decompile").WithDescription(Messages.T("cli.decompile_description"))
                .WithExample("decompile", "__ravelcache__/smoke.ravc")
                .WithExample("decompile", "out/bc/smoke.ravb");
            config.AddCommand<ObfuscateCommand>("obfuscate").WithDescription(Messages.T("cli.obfuscate_description"))
                .WithExample("obfuscate", "examples/smoke.rav")
                .WithExample("obfuscate", "--out out/obf examples");
        });
        return app.Run(head);
    }

    private static string[] TakeLang(string[] args)
    {
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--lang" && i + 1 < args.Length) { Messages.Use(args[++i]); continue; }
            if (args[i].StartsWith("--lang=", StringComparison.Ordinal)) { Messages.Use(args[i][7..]); continue; }
            rest.Add(args[i]);
        }
        return [.. rest];
    }

    private static int CheckHead(string[] args)
    {
        for (var i = 0; i < args.Length && args[i].StartsWith('-'); i++)
        {
            if (Array.IndexOf(HeadSwitches, args[i]) >= 0) continue;
            Console.WriteLine(Messages.T("cli.unknown_switch", args[i]));
            Console.WriteLine(Messages.T("cli.usage_head"));
            Console.WriteLine(Messages.T("cli.usage_test"));
            Console.WriteLine(Messages.T("cli.usage_strip"));
            Console.WriteLine(Messages.T("cli.usage_ast"));
            Console.WriteLine(Messages.T("cli.usage_bc"));
            Console.WriteLine(Messages.T("cli.usage_compile"));
            Console.WriteLine(Messages.T("cli.usage_decompile"));
            Console.WriteLine(Messages.T("cli.usage_obfuscate"));
            Console.WriteLine(Messages.T("cli.usage_help"));
            return 1;
        }
        return 0;
    }

    private static (string[] Head, string[] Tail) Split(string[] args)
    {
        var i = 0;
        while (i < args.Length && args[i].StartsWith('-')) i++;

        if (i >= args.Length) return (args, []);
        if (args[i] is "test" or "strip" or "ast" or "bc" or "compile" or "decompile" or "obfuscate")
        {
            var leading = args[..i];
            return ([args[i], .. leading, .. args[(i + 1)..]], []);
        }
        return (args[..(i + 1)], args[(i + 1)..]);
    }

    internal static int RunRepl(CliSettings s)
        => RunSource("using \"repl.rav\"\nRepl.Run ()\n", "<repl>", [], s);

    internal static int RunFile(string path, CliSettings s)
    {
        string source;
        try
        {
            source = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {

            Console.WriteLine(Messages.T("cli.read_failed", path, ex.Message));
            return 1;
        }
        var code = RunSource(source, path, _scriptArgs, s);
        Console.WriteLine();
        return code;
    }

    internal static int RunSource(string source, string path, string[] scriptArgs, CliSettings s)
    {
        try
        {

            var flow = s.MoreControlFlow || Parser.DeclaresMoreControlFlow(source);
            var interpreter = new Interpreter(scriptArgs) { WarnForgotCall = s.Warn, MoreControlFlow = flow };
            if (Ravc.TryLoad(path, source, flow) is { } cached)
            {
                interpreter.Interpret(cached.Chunk);
            }
            else
            {
                var program = Parser.ParseSource(source, path, flow);
                var root = new BlockExpr(program.Statements) { Line = 1, Column = 1, Source = program.Source };
                var chunk = BcCompiler.Compile(root);
                Ravc.Save(path, source, flow, chunk);
                interpreter.Interpret(program, chunk);
            }
            return 0;
        }

        catch (Exception ex) when (ex is RuntimeException or SyntaxException)
        {
            Console.WriteLine($"Error: {ErrorReport.Format(ex)}");
            return 1;
        }
        catch (ExitException ex)
        {

            if (ex.Message.Length == 0) return 0;
            Console.WriteLine($"Error: {ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {

            Console.WriteLine(Messages.T("cli.internal_error", ex.GetType().Name, ex.Message, Inner(ex)));

            if (Environment.GetEnvironmentVariable("RAVEL_TRACE") == "1") Console.WriteLine(ex.StackTrace);
            return 1;
        }
    }

    private static string Inner(Exception ex)
    {
        var text = "";
        for (var x = ex.InnerException; x is not null; x = x.InnerException)
            text += $"\n   :: {x.GetType().Name}: {x.Message}";
        return text;
    }
}

internal abstract class CliSettings : CommandSettings
{
    [CommandOption("-w|--warn")]
    [Description("开「是不是忘了调用?」的提醒(警告走 stderr)")]
    public bool Warn { get; init; }

    [CommandOption("--more-control-flow")]
    [Description("放行 return / break / continue,默认关")]
    public bool MoreControlFlow { get; init; }
}

internal sealed class RunSettings : CliSettings
{
    [CommandArgument(0, "[脚本]")]
    [Description("要跑的 .rav。它之后的参数原样交给脚本,见 System.Args ()")]
    public string? Script { get; init; }
}

internal sealed class TestSettings : CliSettings
{
    [CommandArgument(0, "[词…]")]
    [Description("只跑相对路径里带它的(可给几个);不给就报错,全量已经取消")]
    public string[] Picks { get; init; } = [];

    [CommandOption("-f|--fast")]
    [Description("跳过带 # slow 的用例")]
    public bool Fast { get; init; }

    [CommandOption("-u|--update")]
    [Description("把对不上的期望区按实跑输出重写(改文案时用)")]
    public bool Update { get; init; }
}

internal sealed class StripSettings : CliSettings
{
    [CommandArgument(0, "<文件或目录…>")]
    [Description("目录会递归收 *.rav")]
    public string[] Paths { get; init; } = [];
}

internal sealed class RunCommand : Command<RunSettings>
{
    public override int Execute(CommandContext context, RunSettings settings, CancellationToken cancellation)
        => string.IsNullOrEmpty(settings.Script)
            ? Program.RunRepl(settings)
            : Program.RunFile(settings.Script, settings);
}

internal sealed class TestCommand : Command<TestSettings>
{
    public override int Execute(CommandContext context, TestSettings settings, CancellationToken cancellation)
        => GoldenTestRunner.RunAll(settings.Warn, settings.Picks, settings.Fast, settings.MoreControlFlow, settings.Update) ? 0 : 1;
}

internal sealed class StripCommand : Command<StripSettings>
{
    public override int Execute(CommandContext context, StripSettings settings, CancellationToken cancellation)
        => Strip.Run(settings.Paths) ? 0 : 1;
}

internal sealed class AstSettings : CliSettings
{
    [CommandArgument(0, "<文件或目录…>")]
    [Description("目录会递归收 *.rav")]
    public string[] Paths { get; init; } = [];

    [CommandOption("-s|--source")]
    [Description("印成 .rava 源码(而不是结构转储);出来的是 Lowering 之后的树")]
    public bool Source { get; init; }

    [CommandOption("-o|--out")]
    [Description("写成文件而不是打到 stdout;每个 .rav 落两份(结构转储 .ast.txt + 还原的源码 .rava)")]
    public string? Out { get; init; }
}

internal sealed class AstCommand : Command<AstSettings>
{
    public override int Execute(CommandContext context, AstSettings settings, CancellationToken cancellation)
        => AstDump.Run(settings.Paths, settings.Source, settings.Out) ? 0 : 1;
}

internal sealed class BcSettings : CliSettings
{
    [CommandArgument(0, "<文件或目录…>")]
    [Description("目录会递归收 *.rav")]
    public string[] Paths { get; init; } = [];

    [CommandOption("-o|--out")]
    [Description("写成文件而不是打到 stdout；每个 .rav 落一份 .ravb")]
    public string? Out { get; init; }
}

internal sealed class BcCommand : Command<BcSettings>
{
    public override int Execute(CommandContext context, BcSettings settings, CancellationToken cancellation)
        => BytecodeDump.Run(settings.Paths, settings.Out) ? 0 : 1;
}

internal sealed class CompileSettings : CliSettings
{
    [CommandArgument(0, "<文件或目录…>")]
    [Description("目录会递归收 *.rav")]
    public string[] Paths { get; init; } = [];
}

internal sealed class CompileCommand : Command<CompileSettings>
{
    public override int Execute(CommandContext context, CompileSettings settings, CancellationToken cancellation)
        => BytecodeDump.Compile(settings.Paths) ? 0 : 1;
}

internal sealed class DecompileSettings : CliSettings
{
    [CommandArgument(0, "<文件或目录…>")]
    [Description("支持 .ravc 与 .ravb；目录会递归收集这两种文件")]
    public string[] Paths { get; init; } = [];

    [CommandOption("-o|--out")]
    [Description("写到该目录，而不是源文件旁边")]
    public string? Out { get; init; }
}

internal sealed class DecompileCommand : Command<DecompileSettings>
{
    public override int Execute(CommandContext context, DecompileSettings settings, CancellationToken cancellation)
        => Decompile.Run(settings.Paths, settings.Out) ? 0 : 1;
}

internal sealed class ObfuscateSettings : CliSettings
{
    [CommandArgument(0, "<文件或目录…>")]
    [Description("目录会递归收集 .rav 文件")]
    public string[] Paths { get; init; } = [];

    [CommandOption("-o|--out")]
    [Description("写到该目录，而不是源文件旁边")]
    public string? Out { get; init; }
}

internal sealed class ObfuscateCommand : Command<ObfuscateSettings>
{
    public override int Execute(CommandContext context, ObfuscateSettings settings, CancellationToken cancellation)
        => Obfuscate.Run(settings.Paths, settings.Out) ? 0 : 1;
}
