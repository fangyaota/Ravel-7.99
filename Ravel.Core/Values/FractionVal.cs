namespace Ravel.Runtime;

public record FractionVal : RuntimeValue
{
    public int Num { get; }
    public int Den { get; }
    public override ObjectVal Type => BuiltinClasses.Fraction;

    public FractionVal(int num, int den)
    {

        if (den == 0)
        {
            Num = num;
            Den = den;
            return;
        }

        long n = num, d = den;
        if (d < 0) { n = -n; d = -d; }
        var g = Gcd(Math.Abs(n), d);
        var rn = n / g;
        var rd = d / g;
        if (rn < int.MinValue || rn > int.MaxValue || rd < int.MinValue || rd > int.MaxValue)
            throw new RuntimeException(Messages.T("runtime.operator.fraction_result_out_of_int_range"), ErrorKind.Value);
        Num = (int)rn;
        Den = (int)rd;
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    public override string ToString() => $"{Num}/{Den}";
}
