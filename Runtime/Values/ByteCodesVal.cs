namespace Ravel.Runtime;

public sealed record ByteCodesVal : ObjectVal
{
    public ByteCodesVal(string kind, int line, int column, Dictionary<string, RuntimeValue> values)
        : base(BuiltinClasses.ByteCodes, null)
    {
        Kind = kind;
        Line = line;
        Column = column;
        Values = values;
    }

    public string Kind { get; }

    public int Line { get; }

    public int Column { get; }

    public Dictionary<string, RuntimeValue> Values { get; }

    internal BcChunk? Chunk;

    public ByteCodesVal Patch(IEnumerable<KeyValuePair<string, RuntimeValue>> patch)
    {
        var copy = new Dictionary<string, RuntimeValue>(Values, StringComparer.Ordinal);
        foreach (var kv in patch) copy[kv.Key] = kv.Value;
        return new ByteCodesVal(Kind, Line, Column, copy);
    }

    public IEnumerable<ByteCodesVal> Kids
    {
        get
        {
            foreach (var v in Values.Values)
            {
                switch (v)
                {
                    case ByteCodesVal t: yield return t; break;
                    case ListVal l:
                        foreach (var e in l.Elements)
                            if (e is ByteCodesVal et) yield return et;
                        break;
                }
            }
        }
    }

    public override string ToString() => ByteCodes.Source(this);
}
