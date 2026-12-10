namespace Ravel.Runtime;

internal static class Slices
{

    internal static void NeedIndex(RuntimeValue arg)
    {
        if (arg is RangeVal)
            throw BuiltinClasses.BadArg("At ", Messages.T("runtime.what.subscript"), arg);
    }

    internal static (int From, int To, bool Reverse) Bounds(RangeVal rng, int length, string what, bool clamp = false)
    {

        System.Numerics.BigInteger first, last;
        bool up;
        if (rng.IsBounded())
        {
            (first, last, up) = rng.Walk();
        }
        else if (RangeVal.Infinite(rng.Start, out _) && RangeVal.Infinite(rng.End, out _))
        {
            throw new RuntimeException(Messages.T("runtime.string.slice_both_unbounded"), ErrorKind.Index);
        }
        else if (RangeVal.Infinite(rng.End, out _))
        {

            (first, up) = rng.Head();
            last = length - 1;
        }
        else
        {

            (last, _) = rng.Head();
            first = 0;
            up = true;
        }

        if (up ? first > last : first < last) return (0, 0, false);

        var lo = System.Numerics.BigInteger.Min(first, last);
        var hi = System.Numerics.BigInteger.Max(first, last);
        if (lo < 0 || hi + 1 > length)
        {
            if (!clamp)
                throw new RuntimeException(Messages.T("runtime.shared.index_out_of_range", what, rng, length), ErrorKind.Index);

            lo = System.Numerics.BigInteger.Max(lo, 0);
            hi = System.Numerics.BigInteger.Min(hi, length - 1);
            if (lo > hi) return (0, 0, false);
        }

        return ((int)lo, (int)(hi + 1), !up);
    }
}
