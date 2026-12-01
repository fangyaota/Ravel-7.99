namespace Ravel.Runtime;

public record DictVal : ObjectVal
{
    public Dictionary<RuntimeValue, RuntimeValue> Entries { get; init; }

    /// <summary>固化过(<c>!容器</c>)的副本:不能再改,见 <see cref="ContainerFreeze"/>。</summary>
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
        // 空的印 `{->}` —— 和源码里那个写法对齐:`{}` 现在是空集合,印成 `{}` 会骗人。
        var head = Const ? "!" : "";
        if (Entries.Count == 0) return head + "{->}";
        var pairs = new List<string>();
        foreach (var kv in Entries) pairs.Add(kv.Key + ": " + kv.Value);
        return head + "{" + string.Join(" ", pairs) + "}";
    });
}
