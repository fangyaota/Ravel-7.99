namespace Ravel.Runtime;

public record BlockVal : FunctionVal
{
    public override ObjectVal Type => ClassType ??= BuiltinClasses.Block;
    public BcChunk Chunk { get; init; }
    public int Entry { get; init; }
    public int End { get; init; }

    public BlockVal(BcChunk chunk, Scope captureScope)
        : this(chunk, 0, chunk.RootEnd, captureScope)
    {
    }

    public BlockVal(BcChunk chunk, int entry, int end, Scope captureScope)
        : base(null!, (_, _) => FunctionVal.PlaceholderBody("BlockVal"))
    {
        Chunk = chunk;
        Entry = entry;
        End = end;
        CaptureScope = captureScope;
        ClassType = BuiltinClasses.Block;
    }

    public override string ToString() => "<block>";
}
