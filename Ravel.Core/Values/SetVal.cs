namespace Ravel.Runtime;

public record SetVal : RuntimeValue
{
    public HashSet<RuntimeValue> Elements { get; init; }

    public bool Const { get; init; }

    public override ObjectVal Type => BuiltinClasses.Set;

    internal override bool IsFrozen => Const;

    internal override bool FrozenEquals(RuntimeValue other, int depth)
        => other is SetVal other2 && other2.Const
           && FrozenCompare.SameSet(Elements, other2.Elements, depth);

    internal override int FrozenHash(int depth) => FrozenCompare.HashSet(Elements, depth);

    public SetVal(HashSet<RuntimeValue> elements, Scope? members = null)
        => Elements = new HashSet<RuntimeValue>(elements, SameComparer.Instance);

    public override string ToString()
        => ShowDepth.Guard(() => (Const ? "!" : "") + "{" + string.Join(" ", Elements) + "}");
}
