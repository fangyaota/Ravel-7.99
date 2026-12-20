namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class ValueCopyMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(ValueCopyMembers), ObjectMembers.Set);

    [ClassMethod("Copy")]
    private static RuntimeValue Copy(RuntimeValue self) => self;
}
