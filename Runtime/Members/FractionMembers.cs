namespace Ravel.Runtime;

using Ravel.Runtime.Values;

// 六个比较运算符在基类 `NumericOpsMembers` 里（四种数值类共用一份，见那个文件顶上的说明）。
internal sealed class FractionMembers : NumericOpsMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(FractionMembers), ObjectMembers.Set);

    [ClassCtor]
    private static RuntimeValue Init(RuntimeValue arg) => BuiltinClasses.CastToFraction(arg);

    [ClassOp("**")]
    private static RuntimeValue Pow(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.FractionPow(BuiltinClasses.Operand<FractionVal>(a, "**"), b);

    [ClassOp("+")]
    private static RuntimeValue Add(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.FractionBinOp(a, b, (na, da, nb, db) => BuiltinClasses.MakeFraction(na * db + nb * da, da * db));

    [ClassOp("-")]
    private static RuntimeValue Subtract(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.FractionBinOp(a, b, (na, da, nb, db) => BuiltinClasses.MakeFraction(na * db - nb * da, da * db));

    [ClassOp("*")]
    private static RuntimeValue Multiply(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.FractionBinOp(a, b, (na, da, nb, db) => BuiltinClasses.MakeFraction(na * nb, da * db));

    [ClassOp("/")]
    private static RuntimeValue Divide(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.FractionBinOp(a, b, (na, da, nb, db) =>
            nb != 0
                ? BuiltinClasses.MakeFraction(na * db, da * nb)
                : throw new RuntimeException(Messages.T("runtime.operator.divide_by_zero", "/"), ErrorKind.ZeroDivision));

    [ClassOp("%")]
    private static RuntimeValue Modulo(RuntimeValue a, RuntimeValue b)
        => BuiltinClasses.FractionBinOp(a, b, (na, da, nb, db) =>
            nb != 0
                ? BuiltinClasses.MakeFraction(na * db - ((na * db) / (da * nb)) * (nb * da), da * db)
                : throw new RuntimeException(Messages.T("runtime.operator.divide_by_zero", "%"), ErrorKind.ZeroDivision));
}
