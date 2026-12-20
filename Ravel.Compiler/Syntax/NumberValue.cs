namespace Ravel;

using Ravel.Runtime;

public static class NumberValue
{
    public static RuntimeValue MakeNumber(NumberLiteral nn)
    {
        if (nn.Parsed is { } cached) return cached;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var text = nn.Digits;

        RuntimeValue v = nn.Suffix switch
        {
            'f' => new RealVal(double.Parse(text, ci)),
            'n' when !nn.IsFloat => new BigIntVal(System.Numerics.BigInteger.Parse(text, ci)),
            'i' when !nn.IsFloat => int.TryParse(text, System.Globalization.NumberStyles.None, ci, out var i)
                ? IntVal.Of(i)
                : throw new RuntimeException(Messages.T("runtime.value.int_suffix_out_of_range", text), ErrorKind.Value),
            '\0' => nn.IsFloat
                ? new RealVal(double.Parse(text, ci))
                : int.TryParse(text, System.Globalization.NumberStyles.None, ci, out var d)
                    ? IntVal.Of(d)
                    : new BigIntVal(System.Numerics.BigInteger.Parse(text, ci)),
            _ => throw new RuntimeException(Messages.T("runtime.value.float_suffix_needs_int", nn.Suffix, text), ErrorKind.Value),
        };

        return nn.Parsed = v;
    }
}
