namespace Ravel.Runtime;

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal sealed record RavcFile(BcChunk Chunk);

internal static class Ravc
{
    private const int Version = 11;
    private static readonly byte[] Magic = [(byte)'R', (byte)'A', (byte)'V', (byte)'C'];
    private static readonly byte[] EngineId = typeof(Ravc).Assembly.ManifestModule.ModuleVersionId.ToByteArray();

    private static string Canonical(string path) => Path.GetFullPath(path);

    private const string CacheDirName = "__ravelcache__";

    internal static string CachePath(string sourcePath)
    {
        var canonical = Canonical(sourcePath);
        var dir = Path.GetDirectoryName(canonical) ?? "";
        return Path.Combine(dir, CacheDirName, Path.GetFileName(canonical) + "c");
    }

    private static bool Cacheable(string path) =>
        !string.IsNullOrEmpty(path) && !path.StartsWith('<');

    private static bool TryExpand(string source, string sourcePath, out string expanded, out bool flow, bool fallback)
    {
        expanded = "";
        flow = fallback;
        try
        {
            expanded = Attributes.Expand(source, sourcePath);
            flow = Attributes.DeclaresLeading(expanded, "MoreControlFlow", fallback);
            return true;
        }
        catch (Exception e) when (e is SyntaxException or RuntimeException or IOException
            or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static RavcFile? TryLoad(string sourcePath, string source, bool baseFlow)
    {
        if (!Cacheable(sourcePath)) return null;
        var cachePath = CachePath(sourcePath);
        if (!TryExpand(source, sourcePath, out var expanded, out var flow, baseFlow)) return null;
        try
        {
            if (!File.Exists(cachePath)) return null;
            using var fs = File.OpenRead(cachePath);
            using var r = new BinaryReader(fs, Encoding.UTF8, leaveOpen: true);
            var magic = r.ReadBytes(4);
            if (magic.Length != 4 || !magic.AsSpan().SequenceEqual(Magic)) return null;
            if (r.ReadInt32() != Version) return null;
            var mvid = r.ReadBytes(16);
            if (mvid.Length != 16 || !mvid.AsSpan().SequenceEqual(EngineId)) return null;
            if (r.ReadString() != Canonical(sourcePath)) return null;
            if (r.ReadBoolean() != flow) return null;
            var hash = r.ReadBytes(32);
            if (hash.Length != 32 || !hash.AsSpan().SequenceEqual(Hash(expanded))) return null;

            return ReadBody(r, sourcePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or EndOfStreamException or NotSupportedException
            or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    public static RavcFile? TryReadRaw(string cachePath)
    {
        try
        {
            if (!File.Exists(cachePath)) return null;
            using var fs = File.OpenRead(cachePath);
            using var r = new BinaryReader(fs, Encoding.UTF8, leaveOpen: true);
            var magic = r.ReadBytes(4);
            if (magic.Length != 4 || !magic.AsSpan().SequenceEqual(Magic)) return null;
            if (r.ReadInt32() != Version) return null;
            var mvid = r.ReadBytes(16);
            if (mvid.Length != 16) return null;
            var path = r.ReadString();
            _ = r.ReadBoolean();
            var hash = r.ReadBytes(32);
            if (hash.Length != 32) return null;

            return ReadBody(r, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or EndOfStreamException or NotSupportedException
            or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    private static RavcFile? ReadBody(BinaryReader r, string sourcePath)
    {
        var chunk = ReadChunk(r);
        chunk.Source = sourcePath;
        BcCompiler.SortTables(chunk);
        return new RavcFile(chunk);
    }

    public static void Save(string sourcePath, string source, bool baseFlow, BcChunk chunk)
    {
        if (!Cacheable(sourcePath)) return;
        if (!TryExpand(source, sourcePath, out var expanded, out var flow, baseFlow)) return;
        try
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(Magic);
                w.Write(Version);
                w.Write(EngineId);
                w.Write(Canonical(sourcePath));
                w.Write(flow);
                w.Write(Hash(expanded));
                WriteChunk(w, chunk);
            }

            var cachePath = CachePath(sourcePath);
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            File.WriteAllBytes(cachePath, ms.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
    }

    private static byte[] Hash(string source) => SHA256.HashData(Encoding.UTF8.GetBytes(source));

    private static void WriteRuntimeValue(BinaryWriter w, RuntimeValue value)
    {
        switch (value)
        {
            case VoidVal:
                w.Write((byte)0);
                break;
            case BoolVal b:
                w.Write((byte)1);
                w.Write(b.Value);
                break;
            case IntVal i:
                w.Write((byte)2);
                w.Write(i.Value);
                break;
            case RealVal r:
                w.Write((byte)3);
                w.Write(BitConverter.DoubleToInt64Bits(r.Value));
                break;
            case BigIntVal bi:
                w.Write((byte)4);
                w.Write(bi.Value.ToString());
                break;
            case StringVal s:
                w.Write((byte)5);
                w.Write(s.Value);
                break;
            case CharVal c:
                w.Write((byte)6);
                w.Write((ushort)c.Value);
                break;
            default:
                throw new NotSupportedException("ravc: 不能保存常量类型 " + value.GetType().Name);
        }
    }

    private static RuntimeValue ReadRuntimeValue(BinaryReader r)
    {
        switch (r.ReadByte())
        {
            case 0:
                return VoidVal.Instance;
            case 1:
                return new BoolVal(r.ReadBoolean());
            case 2:
                return IntVal.Of(r.ReadInt32());
            case 3:
                return new RealVal(BitConverter.Int64BitsToDouble(r.ReadInt64()));
            case 4:
                return new BigIntVal(System.Numerics.BigInteger.Parse(r.ReadString()));
            case 5:
                return new StringVal(r.ReadString());
            case 6:
                return new CharVal((char)r.ReadUInt16());
            default:
                throw new InvalidDataException("ravc: 未知常量类型");
        }
    }

    private static void WriteChunk(BinaryWriter w, BcChunk chunk)
    {
        w.Write(chunk.Source is not null);
        if (chunk.Source is not null) w.Write(chunk.Source);
        w.Write(chunk.RootEnd);

        w.Write(chunk.Code.Length);
        foreach (var ins in chunk.Code)
        {
            w.Write((byte)ins.Op);
            w.Write(ins.A);
            w.Write(ins.B);
        }

        WriteInts(w, chunk.Lines);
        WriteInts(w, chunk.Cols);

        w.Write(chunk.Consts.Length);
        foreach (var constant in chunk.Consts) WriteRuntimeValue(w, constant);

        w.Write(chunk.Names.Length);
        foreach (var name in chunk.Names) w.Write(name);
    }

    private static BcChunk ReadChunk(BinaryReader r)
    {
        var chunk = new BcChunk();
        if (r.ReadBoolean()) chunk.Source = r.ReadString();
        chunk.RootEnd = r.ReadInt32();

        var codeCount = r.ReadInt32();
        chunk.Code = new BcIns[codeCount];
        for (var i = 0; i < codeCount; i++)
            chunk.Code[i] = new BcIns((BcOp)r.ReadByte(), r.ReadInt32(), r.ReadInt32());

        chunk.Lines = ReadInts(r);
        chunk.Cols = ReadInts(r);

        var constCount = r.ReadInt32();
        chunk.Consts = new RuntimeValue[constCount];
        for (var i = 0; i < constCount; i++) chunk.Consts[i] = ReadRuntimeValue(r);

        var nameCount = r.ReadInt32();
        chunk.Names = new string[nameCount];
        for (var i = 0; i < nameCount; i++) chunk.Names[i] = r.ReadString();

        return chunk;
    }

    private static void WriteInts(BinaryWriter w, int[] values)
    {
        w.Write(values.Length);
        foreach (var value in values) w.Write(value);
    }

    private static int[] ReadInts(BinaryReader r)
    {
        var count = r.ReadInt32();
        var values = new int[count];
        for (var i = 0; i < count; i++) values[i] = r.ReadInt32();
        return values;
    }
}
