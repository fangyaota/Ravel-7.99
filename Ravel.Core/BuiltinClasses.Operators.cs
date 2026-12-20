namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{

    internal static RuntimeValue IntOp(RuntimeValue a, RuntimeValue b, string op,
        Func<int, int, RuntimeValue> ii,
        Func<int, double, RuntimeValue> id,
        Func<int, System.Numerics.BigInteger, RuntimeValue> ib)
    {
        var x = ((IntVal)a).Value;
        return b switch
        {
            RealVal f => id(x, f.Value),
            BigIntVal g => ib(x, g.Value),
            IntVal i => ii(x, i.Value),
            _ => throw new RuntimeException(Messages.T("runtime.operator.unsupported_operand", op, b.Type), ErrorKind.Type),
        };
    }

    private const int WordBits = 32;

    internal static int ShiftCount(RuntimeValue v, string op)
    {
        if (v is IntVal i)
        {
            if (i.Value < 0)
                throw new RuntimeException(Messages.T("runtime.operator.shift_count_negative", i.Value), ErrorKind.Value);
            return i.Value;
        }

        if (v is BigIntVal g && g.Value >= 0 && g.Value <= int.MaxValue) return (int)g.Value;

        throw new RuntimeException(Messages.T("runtime.operator.shift_count_not_non_negative_int", v.Type), ErrorKind.Type);
    }

    internal static int ShiftUp(int x, int k)
        => k >= WordBits ? 0 : unchecked((int)((uint)x << k));

    internal static int ShiftDown(int x, int k)
        => k >= WordBits ? (x < 0 ? -1 : 0) : x >> k;

    internal static int RotateUp(int x, int k)
    {
        k %= WordBits;
        return k == 0 ? x : unchecked((int)(((uint)x << k) | ((uint)x >> (WordBits - k))));
    }

    internal static int RotateDown(int x, int k)
    {
        k %= WordBits;
        return k == 0 ? x : unchecked((int)(((uint)x >> k) | ((uint)x << (WordBits - k))));
    }

    internal static string RepeatText(string text, int count)
    {
        if (count <= 0 || text.Length == 0) return "";
        if ((long)text.Length * count > Limits.MaxRepeatChars)
            throw new RuntimeException(Messages.T("runtime.operator.repeat_result_too_large", text.Length, count), ErrorKind.Value);
        return string.Concat(Enumerable.Repeat(text, count));
    }

    internal static string RepeatChar(char c, int count)
    {
        if (count <= 0) return "";
        if (count > Limits.MaxRepeatChars)
            throw new RuntimeException(Messages.T("runtime.operator.repeat_result_too_large", 1, count), ErrorKind.Value);
        return new string(c, count);
    }

    internal static void GuardBigPow(System.Numerics.BigInteger x, int e)
    {
        if (e <= 1) return;
        var ax = System.Numerics.BigInteger.Abs(x);
        if (ax.IsZero || ax.IsOne) return;
        var bits = ax.GetBitLength();
        if ((long)e > Limits.MaxBigBits / bits)
            throw new RuntimeException(Messages.T("runtime.operator.pow_result_too_large", x, e), ErrorKind.Value);
    }

    internal static System.Numerics.BigInteger BigIntShiftLeft(System.Numerics.BigInteger x, int k)
    {
        if (x.IsZero || k == 0) return x;
        var bits = x.GetBitLength();
        if (k >= Limits.MaxBigBits || bits + k > Limits.MaxBigBits)
            throw new RuntimeException(Messages.T("runtime.operator.shift_result_too_large", bits + k), ErrorKind.Value);
        return x << k;
    }

    internal static IntVal Narrow(long r, string what)
        => r >= int.MinValue && r <= int.MaxValue
            ? IntVal.Of((int)r)
            : throw new RuntimeException(Messages.T("runtime.operator.value_out_of_int_range", what), ErrorKind.Value);

    internal static void RegisterOperators()
    {

    }

    internal static int NonZero(int d, string op)
        => d != 0 ? d : throw new RuntimeException(Messages.T("runtime.operator.divide_by_zero", op), ErrorKind.ZeroDivision);

    internal static System.Numerics.BigInteger NonZero(System.Numerics.BigInteger d, string op)
        => !d.IsZero ? d : throw new RuntimeException(Messages.T("runtime.operator.divide_by_zero", op), ErrorKind.ZeroDivision);

    internal static bool TryAsDouble(RuntimeValue v, out double d)
    {
        switch (v)
        {
            case IntVal i: d = i.Value; return true;
            case RealVal f: d = f.Value; return true;
            case BigIntVal bi: d = (double)bi.Value; return true;
            case FractionVal fr: d = (double)fr.Num / fr.Den; return true;
            case BigFractionVal bf: d = (double)bf.Num / (double)bf.Den; return true;
            default: d = 0; return false;
        }
    }

    internal static bool IsNumeric(RuntimeValue v)
        => v is IntVal or RealVal or BigIntVal or FractionVal or BigFractionVal;

    internal static int? CompareNumeric(RuntimeValue a, RuntimeValue b, string op)
    {

        if (op is "==" or "!=" && (!IsNumeric(a) || !IsNumeric(b))) return 1;

        if (a is IntVal or BigIntVal or FractionVal or BigFractionVal
            && b is IntVal or BigIntVal or FractionVal or BigFractionVal)
        {
            var (na, da) = Ratio(a);
            var (nb, db) = Ratio(b);
            return (na * db).CompareTo(nb * da);
        }

        var x = AsDouble(a, op);
        var y = AsDouble(b, op);
        if (double.IsNaN(x) || double.IsNaN(y)) return null;
        return x.CompareTo(y);
    }

    internal static (System.Numerics.BigInteger Num, System.Numerics.BigInteger Den) Ratio(RuntimeValue v) => v switch
    {
        IntVal i => (i.Value, System.Numerics.BigInteger.One),
        BigIntVal b => (b.Value, System.Numerics.BigInteger.One),
        FractionVal f => (f.Num, f.Den),
        BigFractionVal bf => (bf.Num, bf.Den),
        _ => throw new RuntimeException(Messages.T("runtime.operator.not_exact_number", v.Type), ErrorKind.Type),
    };

    internal static double AsDouble(RuntimeValue v, string op)
        => TryAsDouble(v, out var d) ? d : throw new RuntimeException(Messages.T("runtime.operator.unsupported_operand", op, v.Type), ErrorKind.Type);

    internal static bool SameValue(RuntimeValue a, RuntimeValue b, string op)
    {

        if (a is ObjectVal fa && b is ObjectVal fb && fa.IsFrozen && fb.IsFrozen && a.GetType() == b.GetType())
            return fa.FrozenEquals(fb, 0);

        return (a, b) switch
        {

        (ObjectVal oa, ObjectVal ob) => oa.Type is ClassVal { IsValueLike: true } ota
                                         && ReferenceEquals(ota, ob.Type)
            ? oa.Equals(ob)
            : ReferenceEquals(oa, ob),
        (not ObjectVal, not ObjectVal) => a.Equals(b),

            _ => false,
        };
    }

    internal static PairVal MakePair(RuntimeValue key, RuntimeValue value) => new(key, value);

    internal static bool StrictSame(RuntimeValue a, RuntimeValue b)
    {
        if (a.GetType() != b.GetType()) return false;

        if (a is ObjectVal oa && oa.Type is not ClassVal { IsValueLike: true })
            return oa.IsFrozen && b is ObjectVal ob && ob.IsFrozen
                ? oa.FrozenEquals(ob, 0)
                : ReferenceEquals(a, b);
        return a.Equals(b);
    }

    internal static (ObjectVal Left, ObjectVal Right) AsTypes(RuntimeValue a, RuntimeValue b, string op)
        => (AsType(a, op, Messages.T("runtime.operator.side_left")), AsType(b, op, Messages.T("runtime.operator.side_right")));

    internal static ObjectVal AsType(RuntimeValue v, string op, string side)
        => v as ObjectVal is { IsClass: true } t
            ? t
            : throw new RuntimeException(v is ModuleVal m

                ? Messages.T("runtime.operator.operand_side_needs_type_module", op, side, m.Label)
                : Messages.T("runtime.operator.operand_side_needs_type_instance", op, side, v.Type), ErrorKind.Type);

    internal static bool Matches(IInterpreter interp, RuntimeValue v, ObjectVal t)
        => v.Type.IsAssignableTo(t) || HasTrait(interp, v.Type, t);

    internal static bool MatchesType(IInterpreter interp, ObjectVal sub, ObjectVal sup)
        => sub.IsAssignableTo(sup) || HasTrait(interp, sub, sup);

    internal static System.Numerics.BigInteger AsBigInt(RuntimeValue v, string op) => v switch
    {
        IntVal i => i.Value,
        BigIntVal bi => bi.Value,
        _ => throw new RuntimeException(Messages.T("runtime.operator.unsupported_operand", op, v.Type), ErrorKind.Type)
    };

    internal static RuntimeValue FractionBinOp(RuntimeValue a, RuntimeValue b, Func<long, long, long, long, RuntimeValue> f)
    {
        long na = a is FractionVal fa ? fa.Num : Operand<IntVal>(a, Messages.T("runtime.operator.fraction_op")).Value;
        long da = a is FractionVal fa2 ? fa2.Den : 1;
        long nb = b is FractionVal fb ? fb.Num : Operand<IntVal>(b, Messages.T("runtime.operator.fraction_op")).Value;
        long db = b is FractionVal fb2 ? fb2.Den : 1;
        return f(na, da, nb, db);
    }

    internal static void FitsFraction(bool tooBig)
    {
        if (tooBig)
            throw new RuntimeException(Messages.T("runtime.operator.fraction_result_out_of_int_range"), ErrorKind.Value);
    }

    internal static RuntimeValue MakeFraction(long num, long den)
    {
        if (den == 0)
        {
            FitsFraction(num < int.MinValue || num > int.MaxValue);
            return new FractionVal((int)num, 0);
        }
        var n = num;
        var d = den;
        if (d < 0) { n = -n; d = -d; }
        var g = FractionGcd(Math.Abs(n), d);
        n /= g;
        d /= g;
        FitsFraction(n < int.MinValue || n > int.MaxValue || d < int.MinValue || d > int.MaxValue);
        return new FractionVal((int)n, (int)d);
    }

    private static long FractionGcd(long a, long b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    internal static RuntimeValue MakeFraction(System.Numerics.BigInteger num, System.Numerics.BigInteger den)
    {
        if (den.IsZero)
        {
            FitsFraction(num < int.MinValue || num > int.MaxValue);
            return new FractionVal((int)num, 0);
        }
        if (den.Sign < 0) { num = -num; den = -den; }
        var g = System.Numerics.BigInteger.GreatestCommonDivisor(num, den);
        if (!g.IsZero) { num /= g; den /= g; }
        FitsFraction(num < int.MinValue || num > int.MaxValue || den < int.MinValue || den > int.MaxValue);
        return new FractionVal((int)num, (int)den);
    }

    internal static RuntimeValue IntPow(int x, RuntimeValue b)
    {
        switch (b)
        {
            case IntVal i when i.Value >= 0:
                return NarrowIntPow(x, i.Value);
            case BigIntVal g when g.Value.Sign >= 0:
                if (g.Value > int.MaxValue) throw PowExponentTooBig(g.Value);
                return NarrowIntPow(x, (int)g.Value);
            default:
                return new RealVal(Math.Pow(x, AsDouble(b, "**")));
        }
    }

    internal static IntVal NarrowIntPow(int x, int e)
    {
        if (e > 31 && (x >= 2 || x <= -2))
            throw new RuntimeException(Messages.T("runtime.operator.pow_result_out_of_int_range", x, e), ErrorKind.Value);

        var r = System.Numerics.BigInteger.Pow(x, e);
        if (r < int.MinValue || r > int.MaxValue)
            throw new RuntimeException(Messages.T("runtime.operator.pow_result_out_of_int_range", x, e), ErrorKind.Value);
        return IntVal.Of((int)r);
    }

    internal static RuntimeValue BigIntPow(System.Numerics.BigInteger x, RuntimeValue b)
    {
        switch (b)
        {
            case IntVal i when i.Value >= 0:
                GuardBigPow(x, i.Value);
                return new BigIntVal(System.Numerics.BigInteger.Pow(x, i.Value));
            case BigIntVal g when g.Value.Sign >= 0:
                if (g.Value > int.MaxValue) throw PowExponentTooBig(g.Value);
                GuardBigPow(x, (int)g.Value);
                return new BigIntVal(System.Numerics.BigInteger.Pow(x, (int)g.Value));
            default:
                return new RealVal(Math.Pow((double)x, AsDouble(b, "**")));
        }
    }

    internal static RuntimeException PowExponentTooBig(System.Numerics.BigInteger e)
        => new RuntimeException(Messages.T("runtime.operator.exponent_too_large", e), ErrorKind.Value);

    internal static RuntimeValue FractionPow(FractionVal x, RuntimeValue b)
    {
        if (PowCount(b) is not { } k)
            return new RealVal(Math.Pow((double)x.Num / x.Den, AsDouble(b, "**")));
        if (k < 0 && x.Num == 0)
            throw new RuntimeException(Messages.T("runtime.operator.pow_zero_negative_exponent"), ErrorKind.ZeroDivision);

        if (k == int.MinValue)
            throw new RuntimeException(Messages.T("runtime.operator.pow_fraction_too_large"), ErrorKind.Value);

        if ((k > 31 || k < -31) && (Math.Abs((long)x.Num) >= 2 || Math.Abs((long)x.Den) >= 2))
            throw new RuntimeException(
                Messages.T("runtime.operator.fraction_result_out_of_int_range", Messages.T("runtime.operator.pow_fraction_prefix")), ErrorKind.Value);

        return k >= 0
            ? MakeFraction(System.Numerics.BigInteger.Pow(x.Num, k), System.Numerics.BigInteger.Pow(x.Den, k))
            : MakeFraction(System.Numerics.BigInteger.Pow(x.Den, -k), System.Numerics.BigInteger.Pow(x.Num, -k));
    }

    internal static RuntimeValue BigFractionPow(BigFractionVal x, RuntimeValue b)
    {
        if (PowCount(b) is not { } k)
            return new RealVal(Math.Pow((double)x.Num / (double)x.Den, AsDouble(b, "**")));
        if (k < 0 && x.Num.IsZero)
            throw new RuntimeException(Messages.T("runtime.operator.pow_zero_negative_exponent"), ErrorKind.ZeroDivision);
        if (k == int.MinValue)
            throw new RuntimeException(Messages.T("runtime.operator.exponent_too_large", k), ErrorKind.Value);

        var e = k < 0 ? -k : k;
        GuardBigPow(x.Num, e);
        GuardBigPow(x.Den, e);
        return k >= 0
            ? new BigFractionVal(System.Numerics.BigInteger.Pow(x.Num, k), System.Numerics.BigInteger.Pow(x.Den, k))
            : new BigFractionVal(System.Numerics.BigInteger.Pow(x.Den, e), System.Numerics.BigInteger.Pow(x.Num, e));
    }

    internal static int? PowCount(RuntimeValue b) => b switch
    {
        IntVal i => i.Value,
        BigIntVal g when g.Value >= int.MinValue && g.Value <= int.MaxValue => (int)g.Value,
        _ => null,
    };

    internal static RuntimeValue BigFractionBinOp(RuntimeValue a, RuntimeValue b,
        Func<System.Numerics.BigInteger, System.Numerics.BigInteger, System.Numerics.BigInteger,
            System.Numerics.BigInteger, RuntimeValue> f)
    {
        var na = a is BigFractionVal bfa ? bfa.Num : a is BigIntVal bia ? bia.Value : Operand<IntVal>(a, Messages.T("runtime.operator.bigfraction_op")).Value;
        var da = a is BigFractionVal bfa2 ? bfa2.Den : 1;
        var nb = b is BigFractionVal bfb ? bfb.Num : b is BigIntVal bib ? bib.Value : Operand<IntVal>(b, Messages.T("runtime.operator.bigfraction_op")).Value;
        var db = b is BigFractionVal bfb2 ? bfb2.Den : 1;
        return f(na, da, nb, db);
    }

    internal static Func<RuntimeValue, RuntimeValue, RuntimeValue>? IntegerOperator(string op) => op switch
    {
        "+" => (a, b) => IntOp(a, b, "+", (x, y) => Narrow((long)x + y, $"{x} + {y}"), (x, y) => new RealVal(x + y), (x, y) => new BigIntVal(x + y)),
        "-" => (a, b) => IntOp(a, b, "-", (x, y) => Narrow((long)x - y, $"{x} - {y}"), (x, y) => new RealVal(x - y), (x, y) => new BigIntVal(x - y)),
        "*" => (a, b) => IntOp(a, b, "*", (x, y) => Narrow((long)x * y, $"{x} * {y}"), (x, y) => new RealVal(x * y), (x, y) => new BigIntVal(x * y)),
        "/" => (a, b) => IntOp(a, b, "/", (x, y) => Narrow((long)x / NonZero(y, "/"), $"{x} / {y}"), (x, y) => new RealVal(x / y), (x, y) => new BigIntVal(x / NonZero(y, "/"))),
        "%" => (a, b) => IntOp(a, b, "%", (x, y) => Narrow((long)x % NonZero(y, "%"), $"{x} % {y}"), (x, y) => new RealVal(x % y), (x, y) => new BigIntVal(x % NonZero(y, "%"))),
        "<<" => (a, b) => IntVal.Of(ShiftUp(((IntVal)a).Value, ShiftCount(b, "<<"))),
        ">>" => (a, b) => IntVal.Of(ShiftDown(((IntVal)a).Value, ShiftCount(b, ">>"))),
        "<<<" => (a, b) => IntVal.Of(RotateUp(((IntVal)a).Value, ShiftCount(b, "<<<"))),
        ">>>" => (a, b) => IntVal.Of(RotateDown(((IntVal)a).Value, ShiftCount(b, ">>>"))),
        "**" => (a, b) => IntPow(((IntVal)a).Value, b),
        "&" => (a, b) => IntVal.Of(((IntVal)a).Value & Operand<IntVal>(b, "&").Value),
        "|" => (a, b) => IntVal.Of(((IntVal)a).Value | Operand<IntVal>(b, "|").Value),
        "^" => (a, b) => IntVal.Of(((IntVal)a).Value ^ Operand<IntVal>(b, "^").Value),

        "==" => NumericOpsMembers.Equal,
        "!=" => NumericOpsMembers.NotEqual,
        "<" => NumericOpsMembers.Less,
        ">" => NumericOpsMembers.Greater,
        "<=" => NumericOpsMembers.LessOrEqual,
        ">=" => NumericOpsMembers.GreaterOrEqual,
        _ => null,
    };
}
