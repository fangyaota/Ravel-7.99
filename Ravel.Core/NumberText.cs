namespace Ravel.Runtime;

using System.Globalization;

internal static class NumberText
{
    internal static string RealText(double v)
    {
        if (double.IsNaN(v)) return "NaN";
        if (double.IsPositiveInfinity(v)) return "Inf";
        if (double.IsNegativeInfinity(v)) return "-Inf";
        var s = v.ToString("R", CultureInfo.InvariantCulture);
        var e = s.IndexOfAny(['E', 'e']);
        if (e >= 0)
        {
            var exp = int.Parse(s[(e + 1)..], CultureInfo.InvariantCulture);
            var mant = s[..e];
            var neg = mant.StartsWith('-');
            if (neg) mant = mant[1..];
            var dot = mant.IndexOf('.');
            var digits = dot >= 0 ? mant.Remove(dot, 1) : mant;
            var point = (dot >= 0 ? dot : digits.Length) + exp;
            if (point <= 0) s = (neg ? "-0." : "0.") + new string('0', -point) + digits;
            else if (point >= digits.Length)
                s = (neg ? "-" : "") + digits + new string('0', point - digits.Length) + ".0";
            else s = (neg ? "-" : "") + digits[..point] + "." + digits[point..];
        }
        if (!s.Contains('.')) s += ".0";
        return s;
    }
}
