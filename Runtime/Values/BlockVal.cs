namespace Ravel.Runtime;

public record BlockVal : FunctionVal
{
    public override ObjectVal Type => ClassType ??= BuiltinClasses.Block;
    public BcChunk Chunk { get; init; }

    public BlockVal(BcChunk chunk, Scope captureScope)
        : base(null!, (_, _) => FunctionVal.PlaceholderBody("BlockVal"))
    {
        Chunk = chunk;
        CaptureScope = captureScope;
        ClassType = BuiltinClasses.Block;
    }

    public override string ToString() => "<block>";
}
