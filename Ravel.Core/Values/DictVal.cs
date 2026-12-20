namespace Ravel.Runtime;

public record DictVal : ObjectVal
{
    public Dictionary<RuntimeValue, RuntimeValue> Entries { get; init; }

    public bool Const { get; init; }

    internal override bool IsFrozen => Const;

    internal override bool FrozenEquals(ObjectVal other, int depth)
        => other is DictVal other2 && other2.Const
           && FrozenCompare.SameDict(Entries, other2.Entries, depth);

    internal override int FrozenHash(int depth) => FrozenCompare.HashDict(Entries, depth);

    public DictVal(Dictionary<RuntimeValue, RuntimeValue> entries, Scope? members = null)
        : base(BuiltinClasses.Dict, members)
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
