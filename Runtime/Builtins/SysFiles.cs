namespace Ravel.Runtime;

using static Ravel.Runtime.Interpreter;
using static Ravel.Runtime.SysKit;

internal static class SysFiles
{
    [Sys("FileExists")]
    public static RuntimeValue FileExists(RuntimeValue a)
        => Fs("FileExists", () => new BoolVal(File.Exists(PathOf(a, "FileExists"))));

    [Sys("DirExists")]
    public static RuntimeValue DirExists(RuntimeValue a)
        => Fs("DirExists", () => new BoolVal(Directory.Exists(PathOf(a, "DirExists"))));

    [Sys("ReadText")]
    public static RuntimeValue ReadText(RuntimeValue a) => Fs("读文件", () =>
    {
        var p = PathOf(a, "ReadText");
        NeedFile(p, "读文件");
        return new StringVal(File.ReadAllText(p));
    });

    [Sys("WriteText")]
    public static RuntimeValue WriteText(RuntimeValue a, RuntimeValue b) => Fs("写文件", () =>
    {
        var p = PathOf(a, "WriteText");
        NeedParentDir(p, "写文件");
        File.WriteAllText(p, As<StringVal>(b, "WriteText 的内容").Value);
        return VoidVal.Instance;
    });

    [Sys("AppendText")]
    public static RuntimeValue AppendText(RuntimeValue a, RuntimeValue b) => Fs("追加文件", () =>
    {
        var p = PathOf(a, "AppendText");
        NeedParentDir(p, "追加文件");
        File.AppendAllText(p, As<StringVal>(b, "AppendText 的内容").Value);
        return VoidVal.Instance;
    });

    [Sys("ReadBytes")]
    public static RuntimeValue ReadBytes(RuntimeValue a) => Fs("读字节", () =>
    {
        var p = PathOf(a, "ReadBytes");
        NeedFile(p, "读字节");
        return BytesList(File.ReadAllBytes(p));
    });

    [Sys("WriteBytes")]
    public static RuntimeValue WriteBytes(RuntimeValue a, RuntimeValue b) => Fs("写字节", () =>
    {
        var p = PathOf(a, "WriteBytes");
        NeedParentDir(p, "写字节");
        File.WriteAllBytes(p, BytesOf(b, "WriteBytes 的内容"));
        return VoidVal.Instance;
    });

    // ── 交回句柄的孪生:同名 + `Task` 后缀 ──
    //
    // 同步那五条**一根毫毛没动**。这一族不阻塞,只交回一个 `Waitable` ——
    // 任务里 `group.Await` 它,别的任务接着跑。底下和同步那条共用一句报错
    // (`FsAsync` 和 `Fs` 判的是同一份 `IsFsFault`),所以失败文案一模一样。
    //
    // 收益说实话**比网络那条小**:本地文件通常快,重叠看不出来;真正有感觉的是
    // 几百 MB 那种读写。加它是因为"每个会等的操作都该有个可等的入口"这条规矩。

    [Sys("ReadTextTask")]
    public static RuntimeValue ReadTextTask(RuntimeValue a) => new WaitableVal(FsAsync("读文件", async () =>
    {
        var p = PathOf(a, "ReadTextTask");
        NeedFile(p, "读文件");
        return new StringVal(await File.ReadAllTextAsync(p));
    }));

    [Sys("WriteTextTask")]
    public static RuntimeValue WriteTextTask(RuntimeValue a, RuntimeValue b)
    {
        var text = As<StringVal>(b, "WriteTextTask 的内容").Value;
        return new WaitableVal(FsAsync("写文件", async () =>
        {
            var p = PathOf(a, "WriteTextTask");
            NeedParentDir(p, "写文件");
            await File.WriteAllTextAsync(p, text);
            return VoidVal.Instance;
        }));
    }

    [Sys("AppendTextTask")]
    public static RuntimeValue AppendTextTask(RuntimeValue a, RuntimeValue b)
    {
        var text = As<StringVal>(b, "AppendTextTask 的内容").Value;
        return new WaitableVal(FsAsync("追加文件", async () =>
        {
            var p = PathOf(a, "AppendTextTask");
            NeedParentDir(p, "追加文件");
            await File.AppendAllTextAsync(p, text);
            return VoidVal.Instance;
        }));
    }

    [Sys("ReadBytesTask")]
    public static RuntimeValue ReadBytesTask(RuntimeValue a) => new WaitableVal(FsAsync("读字节", async () =>
    {
        var p = PathOf(a, "ReadBytesTask");
        NeedFile(p, "读字节");
        return BytesList(await File.ReadAllBytesAsync(p));
    }));

    [Sys("WriteBytesTask")]
    public static RuntimeValue WriteBytesTask(RuntimeValue a, RuntimeValue b)
    {
        var bytes = BytesOf(b, "WriteBytesTask 的内容");
        return new WaitableVal(FsAsync("写字节", async () =>
        {
            var p = PathOf(a, "WriteBytesTask");
            NeedParentDir(p, "写字节");
            await File.WriteAllBytesAsync(p, bytes);
            return VoidVal.Instance;
        }));
    }

    [Sys("DeletePath")]
    public static RuntimeValue DeletePath(RuntimeValue a) => Fs("删除", () =>
    {
        var p = PathOf(a, "DeletePath");
        if (Directory.Exists(p))
        {
            if (Directory.EnumerateFileSystemEntries(p).Any())
                throw new RuntimeException(Messages.T("runtime.io.delete_dir_not_empty", p), ErrorKind.Io);
            Directory.Delete(p);
            return VoidVal.Instance;
        }

        if (!File.Exists(p)) throw new RuntimeException(Messages.T("runtime.io.delete_not_found", p), ErrorKind.Io);
        File.Delete(p);
        return VoidVal.Instance;
    });

    [Sys("CreateDir")]
    public static RuntimeValue CreateDir(RuntimeValue a) => Fs("建目录", () =>
    {
        Directory.CreateDirectory(PathOf(a, "CreateDir"));
        return VoidVal.Instance;
    });

    [Sys("ListDir")]
    public static RuntimeValue ListDir(RuntimeValue a) => Fs("列目录", () =>
    {
        var p = PathOf(a, "ListDir");
        if (!Directory.Exists(p)) throw new RuntimeException(Messages.T("runtime.io.dir_op_failed", "列目录", p), ErrorKind.Io);

        var entries = new Dictionary<RuntimeValue, RuntimeValue>();
        foreach (var d in Directory.EnumerateDirectories(p)) entries[new StringVal(Path.GetFileName(d))] = new BoolVal(true);
        foreach (var f in Directory.EnumerateFiles(p)) entries[new StringVal(Path.GetFileName(f))] = new BoolVal(false);
        return new DictVal(entries);
    });

    // ── 问一个路径的事 ──

    [Sys("PathSize")]
    public static RuntimeValue PathSize(RuntimeValue a) => Fs("看文件大小", () =>
    {
        var p = PathOf(a, "PathSize");
        NeedFile(p, "看文件大小");
        return IntVal.Of((int)new FileInfo(p).Length);
    });

    [Sys("PathTime")]
    public static RuntimeValue PathTime(RuntimeValue a) => Fs("看修改时间", () =>
    {
        var p = PathOf(a, "PathTime");
        NeedFile(p, "看修改时间");
        return new StringVal(File.GetLastWriteTime(p).ToString("yyyy-MM-dd HH:mm:ss"));
    });

    [Sys("CopyPath")]
    public static RuntimeValue CopyPath(RuntimeValue a, RuntimeValue b) => Fs("复制", () =>
    {
        var src = PathOf(a, "CopyPath");
        var dst = PathOf(b, "CopyPath");
        NeedFile(src, "复制");
        if (Directory.Exists(dst)) throw new RuntimeException(Messages.T("runtime.io.copy_target_is_directory", dst), ErrorKind.Io);
        NeedParentDir(dst, "复制");
        File.Copy(src, dst, overwrite: true);
        return VoidVal.Instance;
    });

    [Sys("MovePath")]
    public static RuntimeValue MovePath(RuntimeValue a, RuntimeValue b) => Fs("移动", () =>
    {
        var src = PathOf(a, "MovePath");
        var dst = PathOf(b, "MovePath");
        NeedFile(src, "移动");
        NeedParentDir(dst, "移动");
        File.Move(src, dst, overwrite: true);
        return VoidVal.Instance;
    });

    [Sys("CurrentDir")]
    public static RuntimeValue CurrentDir(RuntimeValue _)
        => Fs("读当前目录", () => new StringVal(Directory.GetCurrentDirectory()));

    [Sys("ChDir")]
    public static RuntimeValue ChDir(RuntimeValue a) => Fs("切目录", () =>
    {
        var p = PathOf(a, "ChDir");
        if (!Directory.Exists(p)) throw new RuntimeException(Messages.T("runtime.io.dir_op_failed", "切换工作目录", p), ErrorKind.Io);
        Directory.SetCurrentDirectory(p);
        return VoidVal.Instance;
    });

    [Sys("SplitLines")]
    public static RuntimeValue SplitLines(RuntimeValue a) => Fs("按行切", () =>
    {
        var text = As<StringVal>(a, "SplitLines 的内容").Value;
        var lines = new List<RuntimeValue>();
        if (text.Length > 0)
        {
            var parts = text.Split('\n');
            var last = parts.Length - 1;
            while (last > 0 && parts[last].Length == 0) last--;      // 末尾的空行不产出
            for (var i = 0; i <= last; i++)
                lines.Add(new StringVal(parts[i].TrimEnd('\r')));
        }

        return new ListVal(lines);
    });

    // ── 路径函数 ──
    // 交给 .NET 的 Path(分隔符、盘符、`..` 这些自己写容易错)。

    [Sys("PathClean")]
    public static RuntimeValue PathClean(RuntimeValue a) => Fs("规整路径", () =>
        new StringVal(Path.TrimEndingDirectorySeparator(PathOf(a, "PathClean"))));

    [Sys("PathJoin")]
    public static RuntimeValue PathJoin(RuntimeValue a, RuntimeValue b) => Fs("拼路径", () =>
        new StringVal(Path.Combine(PathOf(a, "PathJoin"), PathOf(b, "PathJoin"))));

    [Sys("PathDir")]
    public static RuntimeValue PathDir(RuntimeValue a) => Fs("取目录名", () =>
        new StringVal(Path.GetDirectoryName(PathOf(a, "PathDir")) ?? ""));

    [Sys("PathBase")]
    public static RuntimeValue PathBase(RuntimeValue a) => Fs("取文件名", () =>
        new StringVal(Path.GetFileName(PathOf(a, "PathBase"))));

    [Sys("PathExt")]
    public static RuntimeValue PathExt(RuntimeValue a) => Fs("取扩展名", () =>
        new StringVal(Path.GetExtension(PathOf(a, "PathExt"))));
}
