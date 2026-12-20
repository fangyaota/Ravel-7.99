namespace Ravel.Runtime;

public sealed record ByteCodesVal : ObjectVal
{
    public ByteCodesVal(BcChunk chunk, int entry, int end)
        : base(BuiltinClasses.ByteCodes, null)
    {
        Chunk = chunk;
        Entry = entry;
        End = end;
    }

    public BcChunk Chunk { get; }

    public int Entry { get; }

    public int End { get; }

    public override string ToString() => "<ByteCodes>";
}
