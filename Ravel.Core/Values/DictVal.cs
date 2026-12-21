namespace Ravel.Runtime;

public record DictVal : RuntimeValue
{
    public Dictionary<RuntimeValue, RuntimeValue> Entries { get; init; }

    public bool Const { get; init; }

    public override ObjectVal Type => BuiltinClasses.Dict;

    internal override bool IsFrozen => Const;

    internal override bool FrozenEquals(RuntimeValue other, int depth)
        => other is DictVal other2 && other2.Const
           && FrozenCompare.SameDict(Entries, other2.Entries, depth);

    internal override int FrozenHash(int depth) => FrozenCompare.HashDict(Entries, depth);

    public DictVal(Dictionary<RuntimeValue, RuntimeValue> entries, Scope? members = null)
        => Entries = new Dictionary<RuntimeValue, RuntimeValue>(entries, SameComparer.Instance);

    public override string ToString() => ShowDepth.Guard(() =>
    {

        var head = Const ? "!" : "";
        if (Entries.Count == 0) return head + "{->}";
        var pairs = new List<string>();
        foreach (var kv in Entries) pairs.Add(kv.Key + ": " + kv.Value);
        return head + "{" + string.Join(" ", pairs) + "}";
    });
}
