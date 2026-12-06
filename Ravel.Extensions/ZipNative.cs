namespace Ravel.Extensions;

using System.IO.Compression;
using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class ZipNative
{
    private static readonly Dictionary<int, ZipArchive> Opened = [];
    private static int _next;

    [RavelFn("ZipOpen")]
    public static RuntimeValue ZipOpen(RuntimeValue path) => Io(Messages.T("ext.zip.op_open"), () =>
    {
        var p = PathOf(path, "ZipOpen");
        NeedFile(p, Messages.T("ext.zip.op_open"));
        var id = ++_next;
        Opened[id] = ZipFile.Open(p, ZipArchiveMode.Read);
        return IntVal.Of(id);
    });

    [RavelFn("ZipCreate")]
    public static RuntimeValue ZipCreate(RuntimeValue path) => Io(Messages.T("ext.zip.op_create"), () =>
    {
        var p = PathOf(path, "ZipCreate");
        NeedParentDir(p, Messages.T("ext.zip.op_create"));
        var id = ++_next;
        Opened[id] = new ZipArchive(File.Create(p), ZipArchiveMode.Create);
        return IntVal.Of(id);
    });

    [RavelFn("ZipList")]
    public static RuntimeValue ZipList(RuntimeValue handle) => Io(Messages.T("ext.zip.op_list"), () =>
    {
        var names = new List<RuntimeValue>();
        foreach (var e in Connection(handle, "ZipList").Entries)
            names.Add(new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
            {
                [new StringVal("name")] = new StringVal(e.FullName),
                [new StringVal("size")] = SizeOf(e.Length),
                [new StringVal("packed")] = SizeOf(e.CompressedLength),
                [new StringVal("isDir")] = new BoolVal(IsDir(e)),
            }));

        names.Sort((a, b) => string.CompareOrdinal(Name(a), Name(b)));
        return new ListVal(names);
    });

    [RavelFn("ZipRead")]
    public static RuntimeValue ZipRead(RuntimeValue handle, RuntimeValue name) => Io(Messages.T("ext.zip.op_read"), () =>
    {
        using var stream = Entry(handle, name, "ZipRead").Open();
        var ms = new MemoryStream();
        stream.CopyTo(ms);
        return BytesList(ms.ToArray());
    });

    [RavelFn("ZipWrite")]
    public static RuntimeValue ZipWrite(RuntimeValue handle, RuntimeValue name, RuntimeValue data) => Io(Messages.T("ext.zip.op_write"), () =>
    {
        var e = Connection(handle, "ZipWrite").CreateEntry(Text(name, Messages.T("ext.zip.arg_name", "ZipWrite")).Value);
        using var stream = e.Open();
        stream.Write(Bytes(data, Messages.T("ext.zip.arg_content", "ZipWrite")));
        return Void;
    });

    [RavelFn("ZipAddFile")]
    public static RuntimeValue ZipAddFile(RuntimeValue handle, RuntimeValue name, RuntimeValue path) => Io(Messages.T("ext.zip.op_add_file"), () =>
    {
        var p = PathOf(path, "ZipAddFile");
        NeedFile(p, Messages.T("ext.zip.op_add_file"));
        var e = Connection(handle, "ZipAddFile").CreateEntry(Text(name, Messages.T("ext.zip.arg_name", "ZipAddFile")).Value);
        using var stream = e.Open();
        using var src = File.OpenRead(p);
        src.CopyTo(stream);
        return Void;
    });

    [RavelFn("ZipExtract")]
    public static RuntimeValue ZipExtract(RuntimeValue handle, RuntimeValue name, RuntimeValue path) => Io(Messages.T("ext.zip.op_extract"), () =>
    {
        var p = PathOf(path, "ZipExtract");
        NeedParentDir(p, Messages.T("ext.zip.op_extract"));
        using var stream = Entry(handle, name, "ZipExtract").Open();
        using var dst = File.Create(p);
        stream.CopyTo(dst);
        return Void;
    });

    [RavelFn("ZipClose")]
    public static RuntimeValue ZipClose(RuntimeValue handle) => Io(Messages.T("ext.zip.op_close"), () =>
    {
        if (Opened.Remove(Int(handle, Messages.T("ext.zip.arg_handle", "ZipClose")), out var archive)) archive.Dispose();
        return Void;
    });

    private static ZipArchive Connection(RuntimeValue h, string what)
    {
        var id = Int(h, Messages.T("ext.zip.arg_handle", what));
        return Opened.TryGetValue(id, out var a)
            ? a
            : throw Fail(Messages.T("ext.zip.closed", id));
    }

    private static ZipArchiveEntry Entry(RuntimeValue h, RuntimeValue name, string what)
    {
        var archive = Connection(h, $"{what}");
        var n = Text(name, Messages.T("ext.zip.arg_name", what)).Value;
        if (archive.Mode == ZipArchiveMode.Create)
            throw Fail(Messages.T("ext.zip.created_not_flushed", what), ErrorKind.Io);

        return archive.GetEntry(n)
               ?? throw Fail(Messages.T("ext.zip.member_missing", what, n), ErrorKind.Key);
    }

    private static bool IsDir(ZipArchiveEntry e) => e.FullName.EndsWith('/');

    private static string Name(RuntimeValue v) => ((StringVal)((DictVal)v).Entries[new StringVal("name")]).Value;

    private static RuntimeValue SizeOf(long n) => Narrow(n);

    private static RuntimeValue Io(string what, Func<RuntimeValue> body)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                                   or NotSupportedException or ArgumentException)
        {
            throw Fail(Messages.T("ext.zip.operation_failed", what, ex.Message), ErrorKind.Io);
        }
    }
}
