namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static partial class BuiltinClasses
{

    internal static RuntimeValue Negate(RuntimeValue v) => v switch
    {

        IntVal i => Narrow(-(long)i.Value, $"-({i.Value})"),
        RealVal f => new RealVal(-f.Value),
        BigIntVal b => new BigIntVal(-b.Value),
        FractionVal fr => new FractionVal(-fr.Num, fr.Den),
        BigFractionVal bf => new BigFractionVal(-bf.Num, bf.Den),
        _ => throw new RuntimeException(Messages.T("runtime.operator.unary_minus_unsupported", v.Type), ErrorKind.Type),
    };
}
