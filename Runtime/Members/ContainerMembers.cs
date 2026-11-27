namespace Ravel.Runtime;

/// <summary>
/// 容器(list / set / dict)共用的两个成员:只读槽 <c>IsConst</c> 与一元 <c>!</c>(固化)。
///
/// 单独起一层,是因为 <see cref="SequenceMembers"/> 底下还挂着 pair ——
/// 一对只有两格,没有"固化"这回事,也不该白长出一个 <c>IsConst</c>。
/// </summary>
internal abstract class ContainerMembers : SequenceMembers
{
    [ClassProperty("IsConst", ReadOnly = true)]
    private static RuntimeValue IsConst(RuntimeValue self) => new BoolVal(ContainerFreeze.IsConst(self));

    // `!xs` 就是 `xs.! ()`(见 `Lowering.Bang`):未固化的拷一个固化的副本回来,已固化的原样交回。
    [ClassMethod("!")]
    private static RuntimeValue Freeze(RuntimeValue self) => ContainerFreeze.Bang(self);
}
