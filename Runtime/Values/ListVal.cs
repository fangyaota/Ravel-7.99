namespace Ravel.Runtime;

public record ListVal : ObjectVal
{
    public List<RuntimeValue> Elements { get; init; }

    /// <summary>固化过(<c>!容器</c>)的副本:不能再改,见 <see cref="ContainerFreeze"/>。</summary>
    public bool Const { get; init; }

    internal override bool IsFrozen => Const;

    internal override bool FrozenEquals(ObjectVal other, int depth)
        => other is ListVal other2 && other2.Const
           && FrozenCompare.SameSequence(Elements, other2.Elements, depth);

    internal override int FrozenHash(int depth) => FrozenCompare.HashSequence(Elements, depth);

    public ListVal(List<RuntimeValue> elements, Scope? members = null)
        : base(BuiltinClasses.List, members)
        => Elements = elements;

    // 固化过的在前面带一个 `!`:印出来 `![1 2 3]`,正好是造出它那句源码 ——
    // 不这样,调试时分不清手里这串是活的还是固化的。
    public override string ToString()
        => ShowDepth.Guard(() => (Const ? "!" : "") + "[" + string.Join(" ", Elements) + "]");
}
