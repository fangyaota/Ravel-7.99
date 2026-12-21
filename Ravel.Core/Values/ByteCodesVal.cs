namespace Ravel.Runtime;

public sealed record ByteCodesVal : RuntimeValue
{
    public ByteCodesVal(BcChunk chunk, int entry, int end)
    {
        Chunk = chunk;
        Entry = entry;
        End = end;
    }

    public override ObjectVal Type => BuiltinClasses.ByteCodes;

    public BcChunk Chunk { get; }

    public int Entry { get; }

    public int End { get; }

    public override string ToString() => "<ByteCodes>";
}
