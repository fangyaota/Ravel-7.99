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
        Num = (int)(n / g);
        Den = (int)(d / g);
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    public override string ToString() => $"{Num}/{Den}";
}
