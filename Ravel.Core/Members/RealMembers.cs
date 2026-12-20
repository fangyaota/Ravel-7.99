namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal sealed class RealMembers : NumericOpsMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(RealMembers), ValueCopyMembers.Set);

    [ClassCtor]
    private static RuntimeValue Init(RuntimeValue arg) => BuiltinClasses.CastToFloat(arg);

    [ClassOp("+")]
    private static RuntimeValue Add(RuntimeValue a, RuntimeValue b)
        => new RealVal(BuiltinClasses.AsDouble(a, "+") + BuiltinClasses.AsDouble(b, "+"));

    [ClassOp("-")]
    private static RuntimeValue Subtract(RuntimeValue a, RuntimeValue b)
        => new RealVal(BuiltinClasses.AsDouble(a, "-") - BuiltinClasses.AsDouble(b, "-"));

    [ClassOp("*")]
    private static RuntimeValue Multiply(RuntimeValue a, RuntimeValue b)
        => new RealVal(BuiltinClasses.AsDouble(a, "*") * BuiltinClasses.AsDouble(b, "*"));

    [ClassOp("/")]
    private static RuntimeValue Divide(RuntimeValue a, RuntimeValue b)
        => new RealVal(BuiltinClasses.AsDouble(a, "/") / BuiltinClasses.AsDouble(b, "/"));

    [ClassOp("%")]
    private static RuntimeValue Modulo(RuntimeValue a, RuntimeValue b)
        => new RealVal(BuiltinClasses.AsDouble(a, "%") % BuiltinClasses.AsDouble(b, "%"));

    [ClassOp("**")]
    private static RuntimeValue Pow(RuntimeValue a, RuntimeValue b)
        => new RealVal(Math.Pow(BuiltinClasses.AsDouble(a, "**"), BuiltinClasses.AsDouble(b, "**")));
}
