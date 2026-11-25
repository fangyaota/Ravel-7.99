namespace Ravel.Runtime;

using Ravel.Runtime.Values;

// 六个比较运算符在基类 `NumericOpsMembers` 里（四种数值类共用一份，见那个文件顶上的说明）。
internal sealed class RealMembers : NumericOpsMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(RealMembers), ObjectMembers.Set);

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
