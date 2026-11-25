namespace Ravel.Cli;

/// <summary>
/// 命令行里"文件或目录"参数的展开。`strip` 和 `ast` 都要同一套规矩 ——
/// 目录递归收 *.rav、文件直取、有一个找不到就报一句并放弃 —— 抽在这儿,
/// 两处的行为就不会各走各的(以前是两份逐字抄来的循环)。
/// </summary>
internal static class PathSet
{
    /// <summary>
    /// 展开成文件表(保留入参给的路径原样,直接丢给 File.*)。路径不存在时打印
    /// 「找不到: …」并返回 false —— 和以前一样,调用方立刻放弃整趟。
    /// </summary>
    public static bool TryCollect(IReadOnlyList<string> paths, out List<string> files)
    {
        files = new();
        foreach (var path in paths)
        {
            if (Directory.Exists(path)) files.AddRange(Directory.GetFiles(path, "*.rav", SearchOption.AllDirectories));
            else if (File.Exists(path)) files.Add(path);
            else
            {
                Console.WriteLine($"找不到: {path}");
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 展开成 (原路径, 相对 cwd 的路径) 表。相对路径只用来拼输出文件名 / 打标题:
    /// 在仓库外面(`..` 开头)时只留文件名,免得产出一串 `../..`。
    /// </summary>
    public static bool TryCollectRelative(IReadOnlyList<string> paths, out List<(string Path, string Rel)> files)
    {
        files = new();
        if (!TryCollect(paths, out var plain)) return false;

        var cwd = Directory.GetCurrentDirectory();
        foreach (var file in plain)
        {
            var rel = Path.GetRelativePath(cwd, Path.GetFullPath(file));
            files.Add((file, rel.StartsWith("..") ? Path.GetFileName(file) : rel));
        }

        return true;
    }
}
