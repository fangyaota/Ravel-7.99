namespace Ravel.Runtime;

public record SetVal : ObjectVal
{
    public HashSet<RuntimeValue> Elements { get; init; }

    /// <summary>固化过(<c>!容器</c>)的副本:不能再改,见 <see cref="ContainerFreeze"/>。</summary>
    public bool Const { get; init; }

    internal override bool IsFrozen => Const;

    internal override bool FrozenEquals(ObjectVal other, int depth)
        => other is SetVal other2 && other2.Const
           && FrozenCompare.SameSet(Elements, other2.Elements, depth);

    internal override int FrozenHash(int depth) => FrozenCompare.HashSet(Elements, depth);

    public SetVal(HashSet<RuntimeValue> elements, Scope? members = null)
        : base(BuiltinClasses.Set, members)
        => Elements = new HashSet<RuntimeValue>(elements, SameComparer.Instance);

    // 与 list 同一条规矩:固化过的带 `!` 前缀(`!{1 2}` 能原样造回来)。
    public override string ToString()
        => ShowDepth.Guard(() => (Const ? "!" : "") + "{" + string.Join(" ", Elements) + "}");
}
