namespace Ravel.Runtime;

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

internal sealed record RavcFile(BlockExpr Root, BcChunk Chunk);

internal static class Ravc
{
    private const int Version = 1;
    private static readonly byte[] Magic = [(byte)'R', (byte)'A', (byte)'V', (byte)'C'];
    private static readonly byte[] EngineId = typeof(Ravc).Assembly.ManifestModule.ModuleVersionId.ToByteArray();

    private static readonly Lazy<Dictionary<string, Type>> TypesByName = new(() =>
    {
        var map = new Dictionary<string, Type>(StringComparer.Ordinal);
        foreach (var type in typeof(AstNode).Assembly.GetTypes())
            if (type.FullName is { } name && !type.IsAbstract && !type.IsInterface && !type.IsGenericTypeDefinition)
                map[name] = type;
        return map;
    });

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropCache = new();

    private static PropertyInfo[] WritableProps(Type type) => PropCache.GetOrAdd(type, static t =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && p.SetMethod is not null && p.GetIndexParameters().Length == 0)
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .ToArray());

    private static string Canonical(string path) => Path.GetFullPath(path);

    internal static string CachePath(string sourcePath) => Canonical(sourcePath) + "c";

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

            var count = r.ReadInt32();
            if (count <= 0 || count > 10_000_000) return null;
            var types = new Type[count];
            for (var i = 0; i < count; i++)
            {
                var name = r.ReadString();
                if (!TypesByName.Value.TryGetValue(name, out var type)) return null;
                types[i] = type;
            }

            var nodes = new object[count];
            for (var i = 0; i < count; i++) nodes[i] = RuntimeHelpers.GetUninitializedObject(types[i]);

            for (var i = 0; i < count; i++)
            {
                var props = WritableProps(types[i]);
                if (r.ReadInt32() != props.Length) return null;
                for (var j = 0; j < props.Length; j++)
                {
                    var value = ReadValue(r, nodes, props[j].PropertyType);
                    props[j].SetValue(nodes[i], value);
                }
            }

            var rootId = r.ReadInt32();
            if (rootId < 0 || rootId >= count || nodes[rootId] is not BlockExpr root) return null;
            var chunk = ReadChunk(r, nodes);
            chunk.Source = sourcePath;
            BcCompiler.RegisterTree(root, chunk);
            return new RavcFile(root, chunk);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or EndOfStreamException or NotSupportedException
            or TargetInvocationException or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    public static void Save(string sourcePath, string source, bool baseFlow, BlockExpr root, BcChunk chunk)
    {
        if (!Cacheable(sourcePath)) return;
        if (!TryExpand(source, sourcePath, out var expanded, out var flow, baseFlow)) return;
        try
        {
            var table = new NodeTable();
            table.Visit(root);
            table.VisitChunk(chunk);

            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(Magic);
                w.Write(Version);
                w.Write(EngineId);
                w.Write(Canonical(sourcePath));
                w.Write(flow);
                w.Write(Hash(expanded));

                w.Write(table.Nodes.Count);
                foreach (var node in table.Nodes) w.Write(node.GetType().FullName!);
                foreach (var node in table.Nodes) WriteProps(w, table, node);
                w.Write(table.Id(root));
                WriteChunk(w, table, chunk);
            }

            File.WriteAllBytes(CachePath(sourcePath), ms.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
    }

    private static byte[] Hash(string source) => SHA256.HashData(Encoding.UTF8.GetBytes(source));

    private sealed class NodeTable
    {
        public readonly List<object> Nodes = [];
        private readonly Dictionary<object, int> _ids = new(ReferenceEqualityComparer.Instance);

        public int Id(object node)
        {
            if (!_ids.TryGetValue(node, out var id))
                throw new InvalidOperationException("ravc: 节点没有登记");
            return id;
        }

        public void Visit(object? node)
        {
            if (node is null || _ids.ContainsKey(node)) return;
            _ids[node] = Nodes.Count;
            Nodes.Add(node);
            foreach (var prop in WritableProps(node.GetType()))
                VisitValue(prop.GetValue(node), prop.PropertyType);
        }

        private void VisitValue(object? value, Type type)
        {
            if (value is null) return;
            if (type.IsValueType) return;
            if (type == typeof(string) || typeof(RuntimeValue).IsAssignableFrom(type) || type.IsEnum) return;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            {
                var elem = type.GetGenericArguments()[0];
                if (elem.IsValueType) return;
                foreach (var item in (IList)value) VisitValue(item, elem);
                return;
            }

            Visit(value);
        }

        public void VisitChunk(BcChunk chunk)
        {
            foreach (var def in chunk.Defs) Visit(def);
            foreach (var range in chunk.Blocks)
            {
                Visit(range.Block);
                VisitChunk(range.Chunk);
            }

            foreach (var lambda in chunk.Lambdas)
            {
                Visit(lambda.Node);
                VisitChunk(lambda.Chunk);
            }

            foreach (var node in chunk.Nodes) Visit(node);
        }
    }

    private static void WriteProps(BinaryWriter w, NodeTable table, object node)
    {
        var props = WritableProps(node.GetType());
        w.Write(props.Length);
        foreach (var prop in props) WriteValue(w, table, prop.GetValue(node), prop.PropertyType);
    }

    private static void WriteValue(BinaryWriter w, NodeTable table, object? value, Type type)
    {
        if (!type.IsValueType)
        {
            w.Write(value is not null);
            if (value is null) return;
        }

        if (type == typeof(bool)) w.Write((bool)value!);
        else if (type == typeof(int)) w.Write((int)value!);
        else if (type == typeof(char)) w.Write((ushort)(char)value!);
        else if (type == typeof(string)) w.Write((string)value!);
        else if (type.IsEnum) w.Write(Convert.ToInt32(value));
        else if (typeof(RuntimeValue).IsAssignableFrom(type)) WriteRuntimeValue(w, (RuntimeValue)value!);
        else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            var list = (IList)value!;
            w.Write(list.Count);
            var elem = type.GetGenericArguments()[0];
            foreach (var item in list) WriteValue(w, table, item, elem);
        }
        else w.Write(table.Id(value!));
    }

    private static object? ReadValue(BinaryReader r, object?[] nodes, Type type)
    {
        if (!type.IsValueType && !r.ReadBoolean()) return null;

        if (type == typeof(bool)) return r.ReadBoolean();
        if (type == typeof(int)) return r.ReadInt32();
        if (type == typeof(char)) return (char)r.ReadUInt16();
        if (type == typeof(string)) return r.ReadString();
        if (type.IsEnum) return Enum.ToObject(type, r.ReadInt32());
        if (typeof(RuntimeValue).IsAssignableFrom(type)) return ReadRuntimeValue(r);
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            var count = r.ReadInt32();
            var elem = type.GetGenericArguments()[0];
            var list = (IList)Activator.CreateInstance(type)!;
            for (var i = 0; i < count; i++) list.Add(ReadValue(r, nodes, elem));
            return list;
        }

        var id = r.ReadInt32();
        if (id < 0 || id >= nodes.Length) throw new InvalidDataException("ravc: 节点下标越界");
        return nodes[id];
    }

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

    private static void WriteChunk(BinaryWriter w, NodeTable table, BcChunk chunk)
    {
        w.Write(chunk.Source is not null);
        if (chunk.Source is not null) w.Write(chunk.Source);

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

        w.Write(chunk.Defs.Length);
        foreach (var def in chunk.Defs) w.Write(table.Id(def));

        w.Write(chunk.Ranges.Length);
        foreach (var range in chunk.Ranges)
        {
            w.Write(range.HasLo);
            w.Write(range.HasHi);
            w.Write(range.StartClosed);
            w.Write(range.EndClosed);
        }

        w.Write(chunk.Blocks.Length);
        foreach (var block in chunk.Blocks)
        {
            w.Write(table.Id(block.Block));
            WriteChunk(w, table, block.Chunk);
        }

        w.Write(chunk.Lambdas.Length);
        foreach (var lambda in chunk.Lambdas)
        {
            w.Write(table.Id(lambda.Node));
            WriteChunk(w, table, lambda.Chunk);
        }

        w.Write(chunk.Nodes.Length);
        foreach (var node in chunk.Nodes) w.Write(table.Id(node));
    }

    private static BcChunk ReadChunk(BinaryReader r, object?[] nodes)
    {
        var chunk = new BcChunk();
        if (r.ReadBoolean()) chunk.Source = r.ReadString();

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

        var defCount = r.ReadInt32();
        chunk.Defs = new VarDefinition[defCount];
        for (var i = 0; i < defCount; i++) chunk.Defs[i] = (VarDefinition)NodeAt(nodes, r.ReadInt32());

        var rangeCount = r.ReadInt32();
        chunk.Ranges = new BcRangeInfo[rangeCount];
        for (var i = 0; i < rangeCount; i++)
            chunk.Ranges[i] = new BcRangeInfo(r.ReadBoolean(), r.ReadBoolean(), r.ReadBoolean(), r.ReadBoolean());

        var blockCount = r.ReadInt32();
        chunk.Blocks = new BcBlockInfo[blockCount];
        for (var i = 0; i < blockCount; i++)
        {
            var id = r.ReadInt32();
            var sub = ReadChunk(r, nodes);
            chunk.Blocks[i] = new BcBlockInfo((BlockExpr)NodeAt(nodes, id), sub);
        }

        var lambdaCount = r.ReadInt32();
        chunk.Lambdas = new BcLambdaInfo[lambdaCount];
        for (var i = 0; i < lambdaCount; i++)
        {
            var id = r.ReadInt32();
            var sub = ReadChunk(r, nodes);
            var node = (LambdaExpr)NodeAt(nodes, id);
            chunk.Lambdas[i] = new BcLambdaInfo(node, sub) { Signature = AstPrinter.Signature(node) };
        }

        var nodeCount = r.ReadInt32();
        chunk.Nodes = new AstNode[nodeCount];
        for (var i = 0; i < nodeCount; i++) chunk.Nodes[i] = (AstNode)NodeAt(nodes, r.ReadInt32());
        return chunk;
    }

    private static object NodeAt(object?[] nodes, int id)
    {
        if (id < 0 || id >= nodes.Length || nodes[id] is null)
            throw new InvalidDataException("ravc: 节点下标越界");
        return nodes[id]!;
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
