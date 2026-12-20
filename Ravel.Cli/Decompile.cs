namespace Ravel.Cli;

using System.Text;
using Ravel.Runtime;

internal static class Decompile
{
    public static bool Run(IReadOnlyList<string> paths, string? outDir = null)
    {
        if (paths.Count == 0)
        {
            Console.WriteLine(Messages.T("cli.decompile.usage"));
            return false;
        }

        var files = new List<(string Path, string Rel)>();
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                foreach (var file in Directory.GetFiles(path, "*.*", SearchOption.AllDirectories))
                {
                    var ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext is ".ravc" or ".ravb") files.Add(Relative(file));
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
                var text = Decompiler.FromFile(file);
                var output = outDir is null
                    ? Path.ChangeExtension(file, ".rav")
                    : Path.Combine(outDir, Path.ChangeExtension(rel, ".rav"));
                if (!used.Add(output))
                {
                    var ext = Path.GetExtension(file);
                    output = Path.ChangeExtension(output, null) + ext + ".rav";
                    used.Add(output);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.WriteAllText(output, text, new UTF8Encoding(false));
                Console.WriteLine(Messages.T("cli.decompile.written", output.Replace('\\', '/')));
            }
            catch (Exception ex) when (ex is DecompileException or IOException or UnauthorizedAccessException
                or SyntaxException or RuntimeException)
            {
                failed++;
                Console.WriteLine(Messages.T("cli.decompile.failed", file.Replace('\\', '/'),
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
