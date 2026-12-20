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
    public static RuntimeValue ReadText(RuntimeValue a) => Fs(Messages.T("runtime.io.op_read_text"), () =>
    {
        var p = PathOf(a, "ReadText");
        NeedFile(p, Messages.T("runtime.io.op_read_text"));
        return new StringVal(File.ReadAllText(p));
    });

    [Sys("WriteText")]
    public static RuntimeValue WriteText(RuntimeValue a, RuntimeValue b) => Fs(Messages.T("runtime.io.op_write_text"), () =>
    {
        var p = PathOf(a, "WriteText");
        NeedParentDir(p, Messages.T("runtime.io.op_write_text"));
        File.WriteAllText(p, As<StringVal>(b, Messages.T("runtime.io.arg_content", "WriteText")).Value);
        return VoidVal.Instance;
    });

    [Sys("AppendText")]
    public static RuntimeValue AppendText(RuntimeValue a, RuntimeValue b) => Fs(Messages.T("runtime.io.op_append_text"), () =>
    {
        var p = PathOf(a, "AppendText");
        NeedParentDir(p, Messages.T("runtime.io.op_append_text"));
        File.AppendAllText(p, As<StringVal>(b, Messages.T("runtime.io.arg_content", "AppendText")).Value);
        return VoidVal.Instance;
    });

    [Sys("ReadBytes")]
    public static RuntimeValue ReadBytes(RuntimeValue a) => Fs(Messages.T("runtime.io.op_read_bytes"), () =>
    {
        var p = PathOf(a, "ReadBytes");
        NeedFile(p, Messages.T("runtime.io.op_read_bytes"));
        return BytesList(File.ReadAllBytes(p));
    });

    [Sys("WriteBytes")]
    public static RuntimeValue WriteBytes(RuntimeValue a, RuntimeValue b) => Fs(Messages.T("runtime.io.op_write_bytes"), () =>
    {
        var p = PathOf(a, "WriteBytes");
        NeedParentDir(p, Messages.T("runtime.io.op_write_bytes"));
        File.WriteAllBytes(p, BytesOf(b, Messages.T("runtime.io.arg_content", "WriteBytes")));
        return VoidVal.Instance;
    });

    [Sys("ReadTextTask")]
    public static RuntimeValue ReadTextTask(RuntimeValue a) => new WaitableVal(FsAsync(Messages.T("runtime.io.op_read_text"), async () =>
    {
        var p = PathOf(a, "ReadTextTask");
        NeedFile(p, Messages.T("runtime.io.op_read_text"));
        return new StringVal(await File.ReadAllTextAsync(p));
    }));

    [Sys("WriteTextTask")]
    public static RuntimeValue WriteTextTask(RuntimeValue a, RuntimeValue b)
    {
        var text = As<StringVal>(b, Messages.T("runtime.io.arg_content", "WriteTextTask")).Value;
        return new WaitableVal(FsAsync(Messages.T("runtime.io.op_write_text"), async () =>
        {
            var p = PathOf(a, "WriteTextTask");
            NeedParentDir(p, Messages.T("runtime.io.op_write_text"));
            await File.WriteAllTextAsync(p, text);
            return VoidVal.Instance;
        }));
    }

    [Sys("AppendTextTask")]
    public static RuntimeValue AppendTextTask(RuntimeValue a, RuntimeValue b)
    {
        var text = As<StringVal>(b, Messages.T("runtime.io.arg_content", "AppendTextTask")).Value;
        return new WaitableVal(FsAsync(Messages.T("runtime.io.op_append_text"), async () =>
        {
            var p = PathOf(a, "AppendTextTask");
            NeedParentDir(p, Messages.T("runtime.io.op_append_text"));
            await File.AppendAllTextAsync(p, text);
            return VoidVal.Instance;
        }));
    }

    [Sys("ReadBytesTask")]
    public static RuntimeValue ReadBytesTask(RuntimeValue a) => new WaitableVal(FsAsync(Messages.T("runtime.io.op_read_bytes"), async () =>
    {
        var p = PathOf(a, "ReadBytesTask");
        NeedFile(p, Messages.T("runtime.io.op_read_bytes"));
        return BytesList(await File.ReadAllBytesAsync(p));
    }));

    [Sys("WriteBytesTask")]
    public static RuntimeValue WriteBytesTask(RuntimeValue a, RuntimeValue b)
    {
        var bytes = BytesOf(b, Messages.T("runtime.io.arg_content", "WriteBytesTask"));
        return new WaitableVal(FsAsync(Messages.T("runtime.io.op_write_bytes"), async () =>
        {
            var p = PathOf(a, "WriteBytesTask");
            NeedParentDir(p, Messages.T("runtime.io.op_write_bytes"));
            await File.WriteAllBytesAsync(p, bytes);
            return VoidVal.Instance;
        }));
    }

    [Sys("DeletePath")]
    public static RuntimeValue DeletePath(RuntimeValue a) => Fs(Messages.T("runtime.io.op_delete"), () =>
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
    public static RuntimeValue CreateDir(RuntimeValue a) => Fs(Messages.T("runtime.io.op_mkdir"), () =>
    {
        Directory.CreateDirectory(PathOf(a, "CreateDir"));
        return VoidVal.Instance;
    });

    [Sys("ListDir")]
    public static RuntimeValue ListDir(RuntimeValue a) => Fs(Messages.T("runtime.io.op_list_dir"), () =>
    {
        var p = PathOf(a, "ListDir");
        if (!Directory.Exists(p)) throw new RuntimeException(Messages.T("runtime.io.dir_op_failed", Messages.T("runtime.io.op_list_dir"), p), ErrorKind.Io);

        var entries = new Dictionary<RuntimeValue, RuntimeValue>();
        foreach (var d in Directory.EnumerateDirectories(p)) entries[new StringVal(Path.GetFileName(d))] = new BoolVal(true);
        foreach (var f in Directory.EnumerateFiles(p)) entries[new StringVal(Path.GetFileName(f))] = new BoolVal(false);
        return new DictVal(entries);
    });

    [Sys("PathSize")]
    public static RuntimeValue PathSize(RuntimeValue a) => Fs(Messages.T("runtime.io.op_path_size"), () =>
    {
        var p = PathOf(a, "PathSize");
        NeedFile(p, Messages.T("runtime.io.op_path_size"));
        return PluginKit.Narrow(new FileInfo(p).Length);
    });

    [Sys("PathTime")]
    public static RuntimeValue PathTime(RuntimeValue a) => Fs(Messages.T("runtime.io.op_path_time"), () =>
    {
        var p = PathOf(a, "PathTime");
        NeedFile(p, Messages.T("runtime.io.op_path_time"));
        return new StringVal(File.GetLastWriteTime(p).ToString("yyyy-MM-dd HH:mm:ss"));
    });

    [Sys("CopyPath")]
    public static RuntimeValue CopyPath(RuntimeValue a, RuntimeValue b) => Fs(Messages.T("runtime.io.op_copy"), () =>
    {
        var src = PathOf(a, "CopyPath");
        var dst = PathOf(b, "CopyPath");
        NeedFile(src, Messages.T("runtime.io.op_copy"));
        if (Directory.Exists(dst)) throw new RuntimeException(Messages.T("runtime.io.copy_target_is_directory", dst), ErrorKind.Io);
        NeedParentDir(dst, Messages.T("runtime.io.op_copy"));
        File.Copy(src, dst, overwrite: true);
        return VoidVal.Instance;
    });

    [Sys("MovePath")]
    public static RuntimeValue MovePath(RuntimeValue a, RuntimeValue b) => Fs(Messages.T("runtime.io.op_move"), () =>
    {
        var src = PathOf(a, "MovePath");
        var dst = PathOf(b, "MovePath");
        NeedFile(src, Messages.T("runtime.io.op_move"));
        NeedParentDir(dst, Messages.T("runtime.io.op_move"));
        File.Move(src, dst, overwrite: true);
        return VoidVal.Instance;
    });

    [Sys("CurrentDir")]
    public static RuntimeValue CurrentDir(RuntimeValue _)
        => Fs(Messages.T("runtime.io.op_current_dir"), () => new StringVal(Directory.GetCurrentDirectory()));

    [Sys("ChDir")]
    public static RuntimeValue ChDir(RuntimeValue a) => Fs(Messages.T("runtime.io.op_chdir"), () =>
    {
        var p = PathOf(a, "ChDir");
        if (!Directory.Exists(p)) throw new RuntimeException(Messages.T("runtime.io.dir_op_failed", Messages.T("runtime.io.op_change_dir"), p), ErrorKind.Io);
        Directory.SetCurrentDirectory(p);
        return VoidVal.Instance;
    });

    [Sys("SplitLines")]
    public static RuntimeValue SplitLines(RuntimeValue a) => Fs(Messages.T("runtime.io.op_split_lines"), () =>
    {
        var text = As<StringVal>(a, Messages.T("runtime.io.arg_content", "SplitLines")).Value;
        var lines = new List<RuntimeValue>();
        if (text.Length > 0)
        {
            var parts = text.Split('\n');
            var last = parts.Length - 1;
            while (last > 0 && parts[last].Length == 0) last--;
            for (var i = 0; i <= last; i++)
                lines.Add(new StringVal(parts[i].TrimEnd('\r')));
        }

        return new ListVal(lines);
    });

    [Sys("PathClean")]
    public static RuntimeValue PathClean(RuntimeValue a) => Fs(Messages.T("runtime.io.op_path_clean"), () =>
        new StringVal(Path.TrimEndingDirectorySeparator(PathOf(a, "PathClean"))));

    [Sys("PathJoin")]
    public static RuntimeValue PathJoin(RuntimeValue a, RuntimeValue b) => Fs(Messages.T("runtime.io.op_path_join"), () =>
        new StringVal(Path.Combine(PathOf(a, "PathJoin"), PathOf(b, "PathJoin"))));

    [Sys("PathDir")]
    public static RuntimeValue PathDir(RuntimeValue a) => Fs(Messages.T("runtime.io.op_path_dir"), () =>
        new StringVal(Path.GetDirectoryName(PathOf(a, "PathDir")) ?? ""));

    [Sys("PathBase")]
    public static RuntimeValue PathBase(RuntimeValue a) => Fs(Messages.T("runtime.io.op_path_base"), () =>
        new StringVal(Path.GetFileName(PathOf(a, "PathBase"))));

    [Sys("PathExt")]
    public static RuntimeValue PathExt(RuntimeValue a) => Fs(Messages.T("runtime.io.op_path_ext"), () =>
        new StringVal(Path.GetExtension(PathOf(a, "PathExt"))));
}
