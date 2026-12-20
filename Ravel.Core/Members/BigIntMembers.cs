namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal sealed class BigIntMembers : NumericOpsMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(BigIntMembers), ValueCopyMembers.Set);

    [ClassCtor]
    private static RuntimeValue Init(RuntimeValue arg) => BuiltinClasses.CastToBigInt(arg);

    [ClassOp("**")]
    private static RuntimeValue Pow(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.BigIntPow(BuiltinClasses.AsBigInt(a, "**"), b);

    [ClassOp("+")]
    private static RuntimeValue Add(RuntimeValue a, RuntimeValue b)
        => new BigIntVal(BuiltinClasses.AsBigInt(a, "+") + BuiltinClasses.AsBigInt(b, "+"));

    [ClassOp("-")]
    private static RuntimeValue Subtract(RuntimeValue a, RuntimeValue b)
        => new BigIntVal(BuiltinClasses.AsBigInt(a, "-") - BuiltinClasses.AsBigInt(b, "-"));

    [ClassOp("*")]
    private static RuntimeValue Multiply(RuntimeValue a, RuntimeValue b)
        => new BigIntVal(BuiltinClasses.AsBigInt(a, "*") * BuiltinClasses.AsBigInt(b, "*"));

    [ClassOp("/")]
    private static RuntimeValue Divide(RuntimeValue a, RuntimeValue b)
        => new BigIntVal(BuiltinClasses.AsBigInt(a, "/") / BuiltinClasses.NonZero(BuiltinClasses.AsBigInt(b, "/"), "/"));

    [ClassOp("%")]
    private static RuntimeValue Modulo(RuntimeValue a, RuntimeValue b)
        => new BigIntVal(BuiltinClasses.AsBigInt(a, "%") % BuiltinClasses.NonZero(BuiltinClasses.AsBigInt(b, "%"), "%"));

    [ClassOp("<<")]
    private static RuntimeValue ShiftLeft(RuntimeValue a, RuntimeValue b)
        => new BigIntVal(BuiltinClasses.BigIntShiftLeft(BuiltinClasses.AsBigInt(a, "<<"), BuiltinClasses.ShiftCount(b, "<<")));

    [ClassOp(">>")]
    private static RuntimeValue ShiftRight(RuntimeValue a, RuntimeValue b)
        => new BigIntVal(BuiltinClasses.AsBigInt(a, ">>") >> BuiltinClasses.ShiftCount(b, ">>"));

    [ClassOp("<<<")]
    private static RuntimeValue RotateLeft(RuntimeValue a, RuntimeValue b)
        => throw new RuntimeException(
            Messages.T("runtime.operator.bigint_rotate_unsupported", "<<<", "<<"), ErrorKind.Type);

    [ClassOp(">>>")]
    private static RuntimeValue RotateRight(RuntimeValue a, RuntimeValue b)
        => throw new RuntimeException(
            Messages.T("runtime.operator.bigint_rotate_unsupported", ">>>", ">>"), ErrorKind.Type);
}
