namespace Ravel;

using System.Globalization;
using System.Numerics;
using Ravel.Runtime;

public static class NumberValue
{
    public static bool IsFloat(string lexeme)
    {
        var start = lexeme.StartsWith('-') ? 1 : 0;
        if (lexeme.Length > start + 1 && lexeme[start] == '0'
            && (lexeme[start + 1] is 'x' or 'X' or 'b' or 'B' or 'o' or 'O'))
            return false;
        return lexeme.Contains('.') || lexeme.Contains('e') || lexeme.Contains('E');
    }

    public static RuntimeValue MakeNumber(NumberLiteral nn)
    {
        if (nn.Parsed is { } cached) return cached;
        var ci = CultureInfo.InvariantCulture;
        var text = nn.Digits;

        RuntimeValue v = nn.Suffix switch
        {
            'f' => new RealVal(double.Parse(text, NumberStyles.Float, ci)),
            'n' when !nn.IsFloat => new BigIntVal(ParseInteger(text, nn.Radix, ci)),
            'i' when !nn.IsFloat => IntSuffix(nn, text, ci),
            '\0' => nn.IsFloat
                ? new RealVal(double.Parse(text, NumberStyles.Float, ci))
                : DefaultInteger(nn, text, ci),
            _ => throw new RuntimeException(Messages.T("runtime.value.float_suffix_needs_int", nn.Suffix, text), ErrorKind.Value),
        };

        return nn.Parsed = v;
    }

    internal static bool TryInteger(NumberLiteral nn, out long value)
    {
        value = 0;
        if (nn.IsFloat || nn.Suffix is not ('\0' or 'i')) return false;
        var big = ParseInteger(nn.Digits, nn.Radix, CultureInfo.InvariantCulture);
        if (big < long.MinValue || big > long.MaxValue) return false;
        value = (long)big;
        return true;
    }

    private static RuntimeValue IntSuffix(NumberLiteral nn, string text, CultureInfo ci)
    {
        var value = ParseInteger(text, nn.Radix, ci);
        if (value < int.MinValue || value > int.MaxValue)
        {
            var display = nn.Radix == 10 ? text : nn.Lexeme[..^1];
            throw new RuntimeException(Messages.T("runtime.value.int_suffix_out_of_range", display), ErrorKind.Value);
        }

        return IntVal.Of((int)value);
    }

    private static RuntimeValue DefaultInteger(NumberLiteral nn, string text, CultureInfo ci)
    {
        var value = ParseInteger(text, nn.Radix, ci);
        if (value < int.MinValue || value > int.MaxValue)
        {
            var display = nn.Radix == 10 ? text : nn.Lexeme;
            throw new RuntimeException(Messages.T("runtime.value.int_literal_out_of_range", display), ErrorKind.Value);
        }

        return IntVal.Of((int)value);
    }

    private static BigInteger ParseInteger(string text, int radix, CultureInfo ci)
    {
        if (radix == 10) return BigInteger.Parse(text, NumberStyles.AllowLeadingSign, ci);
        var negative = text.StartsWith('-');
        if (negative) text = text[1..];
        BigInteger value = 0;
        foreach (var c in text)
        {
            var digit = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => 0,
            };
            value = value * radix + digit;
        }

        return negative ? -value : value;
    }
}
