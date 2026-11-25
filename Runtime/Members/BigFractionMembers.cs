namespace Ravel.Runtime;

using Ravel.Runtime.Values;

// 六个比较运算符在基类 `NumericOpsMembers` 里（四种数值类共用一份，见那个文件顶上的说明）。
internal sealed class BigFractionMembers : NumericOpsMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(BigFractionMembers), ObjectMembers.Set);

    [ClassCtor]
    private static RuntimeValue Init(RuntimeValue arg) => BuiltinClasses.CastToBigFraction(arg);

    [ClassOp("**")]
    private static RuntimeValue Pow(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.BigFractionPow(BuiltinClasses.Operand<BigFractionVal>(a, "**"), b);

    [ClassOp("+")]
    private static RuntimeValue Add(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.BigFractionBinOp(a, b, (na, da, nb, db) => new BigFractionVal(na * db + nb * da, da * db));

    [ClassOp("-")]
    private static RuntimeValue Subtract(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.BigFractionBinOp(a, b, (na, da, nb, db) => new BigFractionVal(na * db - nb * da, da * db));

    [ClassOp("*")]
    private static RuntimeValue Multiply(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.BigFractionBinOp(a, b, (na, da, nb, db) => new BigFractionVal(na * nb, da * db));

    [ClassOp("/")]
    private static RuntimeValue Divide(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.BigFractionBinOp(a, b, (na, da, nb, db) =>
            nb.IsZero
                ? throw new RuntimeException(Messages.T("runtime.operator.divide_by_zero", "/"), ErrorKind.ZeroDivision)
                : new BigFractionVal(na * db, da * nb));

    [ClassOp("%")]
    private static RuntimeValue Modulo(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.BigFractionBinOp(a, b, (na, da, nb, db) =>
            nb.IsZero
                ? throw new RuntimeException(Messages.T("runtime.operator.divide_by_zero", "%"), ErrorKind.ZeroDivision)
                : new BigFractionVal(na * db - ((na * db) / (da * nb)) * (nb * da), da * db));
}
