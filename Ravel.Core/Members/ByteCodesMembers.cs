namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class ByteCodesMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(ByteCodesMembers), ObjectMembers.Set);

    [ClassProperty("Evaluate")]
    private static RuntimeValue Evaluate(RuntimeValue self)
        => new ControlFunction(ControlTemplates.ByteCodesEval, 1, RList<RuntimeValue>.Empty.Add(self));
}
