namespace Ravel.Runtime;

internal abstract class ContainerMembers : SequenceMembers
{
    [ClassProperty("IsConst", ReadOnly = true)]
    private static RuntimeValue IsConst(RuntimeValue self) => new BoolVal(ContainerFreeze.IsConst(self));

    [ClassMethod("!")]
    private static RuntimeValue Freeze(RuntimeValue self) => ContainerFreeze.Bang(self);
}
