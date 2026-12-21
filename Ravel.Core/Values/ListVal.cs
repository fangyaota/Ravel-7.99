namespace Ravel.Runtime;

public record ListVal : RuntimeValue
{
    public List<RuntimeValue> Elements { get; init; }

    public bool Const { get; init; }

    public override ObjectVal Type => BuiltinClasses.List;

    internal override bool IsFrozen => Const;

    internal override bool FrozenEquals(RuntimeValue other, int depth)
        => other is ListVal other2 && other2.Const
           && FrozenCompare.SameSequence(Elements, other2.Elements, depth);

    internal override int FrozenHash(int depth) => FrozenCompare.HashSequence(Elements, depth);

    public ListVal(List<RuntimeValue> elements, Scope? members = null)
        => Elements = elements;

    public override string ToString()
        => ShowDepth.Guard(() => (Const ? "!" : "") + "[" + string.Join(" ", Elements) + "]");
}
