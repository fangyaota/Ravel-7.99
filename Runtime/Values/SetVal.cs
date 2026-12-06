namespace Ravel.Runtime;

public record SetVal : ObjectVal
{
    public HashSet<RuntimeValue> Elements { get; init; }

    public bool Const { get; init; }

    internal override bool IsFrozen => Const;

    internal override bool FrozenEquals(ObjectVal other, int depth)
        => other is SetVal other2 && other2.Const
           && FrozenCompare.SameSet(Elements, other2.Elements, depth);

    internal override int FrozenHash(int depth) => FrozenCompare.HashSet(Elements, depth);

    public SetVal(HashSet<RuntimeValue> elements, Scope? members = null)
        : base(BuiltinClasses.Set, members)
        => Elements = new HashSet<RuntimeValue>(elements, SameComparer.Instance);

    public override string ToString()
        => ShowDepth.Guard(() => (Const ? "!" : "") + "{" + string.Join(" ", Elements) + "}");
}
