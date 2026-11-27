namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static partial class BuiltinClasses
{
    // 前缀取负的唯一实现:int / real / bigint / fraction / bigfraction 五个类的 `` `- `` 都指到这儿。
    // 从前它写在求值器的 `StepUnary` 里,那条路已经退化成"前缀就是一次成员调用",所以搬到这里,
    // 与 `+ - * /` 那些二元运算符表住在同一层。
    internal static RuntimeValue Negate(RuntimeValue v) => v switch
    {
        // -int.MinValue 翻不过来(2147483648 装不下),别静默回绕成它自己
        IntVal i => Narrow(-(long)i.Value, $"-({i.Value})"),
        RealVal f => new RealVal(-f.Value),
        BigIntVal b => new BigIntVal(-b.Value),
        FractionVal fr => new FractionVal(-fr.Num, fr.Den),
        BigFractionVal bf => new BigFractionVal(-bf.Num, bf.Den),
        _ => throw new RuntimeException(Messages.T("runtime.operator.unary_minus_unsupported", v.Type), ErrorKind.Type),
    };
}
