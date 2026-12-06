namespace Ravel.Cli;

using System.Text;
using Ravel.Runtime;

internal static class Strip
{
    public static bool Run(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            Console.WriteLine("用法: ravel strip <文件或目录>…");
            return false;
        }

        if (!PathSet.TryCollect(paths, out var files)) return false;

        long removed = 0;
        foreach (var file in files)
        {

            var raw = File.ReadAllBytes(file);
            var hasBom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
            var source = File.ReadAllText(file);

            string stripped;
            try
            {
                stripped = CommentStripper.Strip(source);
            }
            catch (Exception ex) when (ex is InvalidOperationException or SyntaxException)
            {

                Console.WriteLine($"剥不了 {file}: {ex.Message}");
                return false;
            }

            if (stripped == source) continue;
            File.WriteAllText(file, stripped, new UTF8Encoding(hasBom));
            removed += source.Length - stripped.Length;
        }

        Console.WriteLine($"剥过 {files.Count} 个文件,去掉 {removed} 个字符的注释");
        return true;
    }
}
