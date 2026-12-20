namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class ObjectOperatorMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(ObjectOperatorMembers), ObjectMembers.Set);

    [ClassOp(":", ReadOnly = true)]
    private static RuntimeValue TypeTest(IInterpreter interp, RuntimeValue self, RuntimeValue type)
        => type is ObjectVal t
            ? new BoolVal(BuiltinClasses.Matches(interp, self, t))
            : throw new RuntimeException(Messages.T("runtime.operator.colon_needs_type", type.Type), ErrorKind.Type);

    [ClassOp("==")]
    private static RuntimeValue Equal(RuntimeValue a, RuntimeValue b)
        => new BoolVal(BuiltinClasses.SameValue(a, b, "=="));

    [ClassOp("!=")]
    private static RuntimeValue NotEqual(RuntimeValue a, RuntimeValue b)
        => new BoolVal(!BuiltinClasses.SameValue(a, b, "!="));

    [ClassOp("->", ReadOnly = true)]
    private static RuntimeValue PairOf(RuntimeValue a, RuntimeValue b) => BuiltinClasses.MakePair(a, b);

    [ClassOp("===", ReadOnly = true)]
    private static RuntimeValue Identical(RuntimeValue a, RuntimeValue b)
        => new BoolVal(BuiltinClasses.StrictSame(a, b));

    [ClassOp("!==", ReadOnly = true)]
    private static RuntimeValue NotIdentical(RuntimeValue a, RuntimeValue b)
        => new BoolVal(!BuiltinClasses.StrictSame(a, b));

    [ClassOp("<:")]
    private static RuntimeValue SubtypeOf(IInterpreter interp, RuntimeValue a, RuntimeValue b)
    {
        var (x, y) = BuiltinClasses.AsTypes(a, b, "<:");
        return new BoolVal(BuiltinClasses.MatchesType(interp, x, y));
    }

    [ClassOp(":>")]
    private static RuntimeValue SupertypeOf(IInterpreter interp, RuntimeValue a, RuntimeValue b)
    {
        var (x, y) = BuiltinClasses.AsTypes(a, b, ":>");
        return new BoolVal(BuiltinClasses.MatchesType(interp, y, x));
    }
}
