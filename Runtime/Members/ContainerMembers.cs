namespace Ravel.Runtime;

internal abstract class ContainerMembers : SequenceMembers
{
    [ClassMethod("Copy")]
    private static RuntimeValue Copy(RuntimeValue self) => BuiltinClasses.CopyValue(self);

    [ClassProperty("IsConst", ReadOnly = true)]
    private static RuntimeValue IsConst(RuntimeValue self) => new BoolVal(ContainerFreeze.IsConst(self));

    [ClassMethod("!")]
    private static RuntimeValue Freeze(RuntimeValue self) => ContainerFreeze.Bang(self);
}
