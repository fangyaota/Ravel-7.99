namespace Ravel.Runtime;

using Ravel.Runtime.Values;

// `Pair` 的成员表。父级走 `SequenceMembers`:一对也是"一串两格",
// 所以 `Count ()` / `First ()` / `ToList ()` / `Foreach` / `Map` / `Fold` 跟着来。
internal sealed class PairMembers : SequenceMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(PairMembers), ObjectMembers.Set);

    // `p.Key` / `p.Value` —— 与 `p.At 0` / `p.At 1` 同义,
    // 但把"我读的就是一对"写在名字上,不用记哪一格是键。
    // 和 `Option.Value` 一样是只读的 `by` 槽:读走 getter,写不进来。
    // 一对天生就是固定的:两格是只读的、也没有"往里加"的方法 —— 于是 `IsConst` 恒为真,
    // `!p` 原样交回自己(和"固化过的容器再 `!` 一次"同一条规则)。
    [ClassProperty("IsConst", ReadOnly = true)]
    private static RuntimeValue IsConst(RuntimeValue self) => new BoolVal(true);

    [ClassMethod("!")]
    private static RuntimeValue Freeze(RuntimeValue self) => self;

    [ClassProperty("Key", ReadOnly = true)]
    private static RuntimeValue Key(RuntimeValue self) => ((PairVal)self).Key;

    [ClassProperty("Value", ReadOnly = true)]
    private static RuntimeValue Value(RuntimeValue self) => ((PairVal)self).Value;

    // `At` 只认 0 / 1。给出 `()` 来顶"没有第三格"会让 `[a b c] := p` 变成
    // 静默偏差,所以越界照实报。
    [ClassMethod("At")]
    private static RuntimeValue At(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is RangeVal)
            throw new RuntimeException(
                Messages.T("runtime.call.needs_argument_type", "At ", "下标实参", arg), ErrorKind.Argument);
        if (arg is not IntVal i)
            throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "At ", "int 实参", arg.Type), ErrorKind.Argument);

        var p = (PairVal)self;
        return i.Value switch
        {
            0 => p.Key,
            1 => p.Value,
            _ => throw new RuntimeException(Messages.T("runtime.shared.index_out_of_range", "pair.At", $"索引 {i.Value}", "2"),
                ErrorKind.Index),
        };
    }
}
