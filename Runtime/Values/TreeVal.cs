namespace Ravel.Runtime;

public sealed record TreeVal : ObjectVal
{
    public TreeVal(string kind, int line, int column, Dictionary<string, RuntimeValue> values)
        : base(BuiltinClasses.Tree, null)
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

    public TreeVal Patch(IEnumerable<KeyValuePair<string, RuntimeValue>> patch)
    {
        var copy = new Dictionary<string, RuntimeValue>(Values, StringComparer.Ordinal);
        foreach (var kv in patch) copy[kv.Key] = kv.Value;
        return new TreeVal(Kind, Line, Column, copy);
    }

    public IEnumerable<TreeVal> Kids
    {
        get
        {
            foreach (var v in Values.Values)
            {
                switch (v)
                {
                    case TreeVal t: yield return t; break;
                    case ListVal l:
                        foreach (var e in l.Elements)
                            if (e is TreeVal et) yield return et;
                        break;
                }
            }
        }
    }

    public override string ToString() => Trees.Source(this);
}
