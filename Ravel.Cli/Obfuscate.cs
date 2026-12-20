namespace Ravel.Cli;

using System.Text;
using Ravel.Runtime;

internal static class Obfuscate
{
    public static bool Run(IReadOnlyList<string> paths, string? outDir = null)
    {
        if (paths.Count == 0)
        {
            Console.WriteLine(Messages.T("cli.obfuscate.usage"));
            return false;
        }

        var files = new List<(string Path, string Rel)>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.GetFiles(path, "*.rav", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".obf.rav", StringComparison.OrdinalIgnoreCase)) continue;
                    files.Add(Relative(file));
                }
            }
            else if (File.Exists(path))
            {
                files.Add(Relative(path));
            }
            else
            {
                Console.WriteLine(Messages.T("cli.file_not_found", path));
                return false;
            }
        }
        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));

        var failed = 0;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (file, rel) in files)
        {
            try
            {
                var source = File.ReadAllText(file);
                var text = Obfuscator.Obfuscate(source, Path.GetFullPath(file));
                var output = outDir is null
                    ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file)) ?? "", Path.GetFileNameWithoutExtension(file) + ".obf.rav")
                    : Path.Combine(outDir, rel);
                if (!used.Add(output))
                {
                    var dir = Path.GetDirectoryName(output)!;
                    var stem = Path.GetFileNameWithoutExtension(output);
                    var n = 2;
                    do
                    {
                        output = Path.Combine(dir, stem + "." + n + ".rav");
                        n++;
                    } while (!used.Add(output));
                }
                var outPath = Path.GetDirectoryName(output);
                if (!string.IsNullOrEmpty(outPath)) Directory.CreateDirectory(outPath);
                File.WriteAllText(output, text, new UTF8Encoding(false));
                Console.WriteLine(Messages.T("cli.obfuscate.written", output.Replace('\\', '/')));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SyntaxException
                or RuntimeException or InvalidOperationException)
            {
                failed++;
                Console.WriteLine(Messages.T("cli.obfuscate.failed", file.Replace('\\', '/'),
                    ex.Message.Split('\n')[0]));
            }
        }
        return failed == 0;
    }

    private static (string Path, string Rel) Relative(string file)
    {
        var rel = Path.GetRelativePath(Directory.GetCurrentDirectory(), Path.GetFullPath(file));
        return (file, Path.IsPathRooted(rel) || rel.StartsWith("..", StringComparison.Ordinal)
            ? Path.GetFileName(file)
            : rel);
    }
}
