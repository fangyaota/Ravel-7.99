namespace Ravel.Cli;

using Ravel.Runtime;

internal static class PathSet
{

    public static bool TryCollect(IReadOnlyList<string> paths, out List<string> files)
    {
        files = new();
        foreach (var path in paths)
        {
            if (Directory.Exists(path)) files.AddRange(Directory.GetFiles(path, "*.rav", SearchOption.AllDirectories));
            else if (File.Exists(path)) files.Add(path);
            else
            {
                Console.WriteLine(Messages.T("cli.file_not_found", path));
                return false;
            }
        }

        return true;
    }

    public static bool TryCollectRelative(IReadOnlyList<string> paths, out List<(string Path, string Rel)> files)
    {
        files = new();
        if (!TryCollect(paths, out var plain)) return false;

        var cwd = Directory.GetCurrentDirectory();
        foreach (var file in plain)
        {
            var rel = Path.GetRelativePath(cwd, Path.GetFullPath(file));
            files.Add((file, Path.IsPathRooted(rel) || rel.StartsWith("..") ? Path.GetFileName(file) : rel));
        }

        return true;
    }
}
