namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class VoidOperatorMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(VoidOperatorMembers), ObjectOperatorMembers.Set);

    [ClassOp("==")]
    private static RuntimeValue Equal(RuntimeValue self, RuntimeValue other)
        => new BoolVal(other is VoidVal);

    [ClassOp("!=")]
    private static RuntimeValue NotEqual(RuntimeValue self, RuntimeValue other)
        => new BoolVal(other is not VoidVal);
}
