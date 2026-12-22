namespace Ravel.Cli;

using System.Text;
using Ravel.Runtime;

internal static class BytecodeDump
{
    public static bool Run(IReadOnlyList<string> paths, string? outDir = null)
    {
        if (paths.Count == 0)
        {
            Console.WriteLine(Messages.T("cli.bc.usage"));
            return false;
        }

        if (!PathSet.TryCollectRelative(paths, out var files)) return false;
        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));

        try { Console.OutputEncoding = new UTF8Encoding(false); }
        catch (IOException) { }
        using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));

        var failed = 0;
        foreach (var (file, rel) in files)
        {
            var title = "──── " + file.Replace('\\', '/') + " ────";
            string text;
            try
            {
                var src = File.ReadAllText(file);
                var flow = Parser.DeclaresMoreControlFlow(src);
                var program = Parser.ParseSource(src, file, flow);
                var root = new BlockExpr(program.Statements) { Line = 1, Column = 1, Source = program.Source };
                var chunk = BcCompiler.Compile(root);
                text = title + "\n" + BytecodeText.Render(chunk);
            }
            catch (Exception ex) when (ex is SyntaxException or RuntimeException)
            {
                failed++;
                text = title + "\n!! " + ErrorReport.Format(ex) + "\n";
            }

            if (outDir is null)
            {
                stdout.Write(text + "\n");
                continue;
            }

            var path = Path.Combine(outDir, Path.ChangeExtension(rel, null)! + ".ravb");
            WriteFile(path, text);
        }

        var tail = failed > 0 ? Messages.T("cli.bc.tail_failed", failed) : "";
        Console.Error.WriteLine(outDir is null
            ? Messages.T("cli.bc.summary_printed", files.Count, tail)
            : Messages.T("cli.bc.summary_dumped", files.Count, outDir.Replace('\\', '/'), tail));
        stdout.Flush();
        return failed == 0;
    }

    public static bool Compile(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            Console.WriteLine(Messages.T("cli.compile.usage"));
            return false;
        }

        if (!PathSet.TryCollectRelative(paths, out var files)) return false;
        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));

        var failed = 0;
        foreach (var (file, rel) in files)
        {
            try
            {
                var src = File.ReadAllText(file);
                var flow = Parser.DeclaresMoreControlFlow(src);
                var program = Parser.ParseSource(src, file, flow);
                var root = new BlockExpr(program.Statements) { Line = 1, Column = 1, Source = program.Source };
                var chunk = BcCompiler.Compile(root);
                Ravc.Save(file, src, flow, chunk);
                Console.WriteLine(Messages.T("cli.compile.written", Ravc.CachePath(file).Replace('\\', '/')));
            }
            catch (Exception ex) when (ex is SyntaxException or RuntimeException)
            {
                failed++;
                Console.WriteLine(Messages.T("cli.compile.failed", file.Replace('\\', '/'),
                    ErrorReport.Format(ex).Split('\n')[0]));
            }
        }
        return failed == 0;
    }

    private static void WriteFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
        Console.Error.WriteLine("  " + path.Replace('\\', '/'));
    }
}
