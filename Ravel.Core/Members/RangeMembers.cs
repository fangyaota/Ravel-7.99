namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class RangeMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(RangeMembers), ValueCopyMembers.Set);

    [ClassMethod("Start")]
    private static RuntimeValue Start(RuntimeValue self) => ((RangeVal)self).Start;

    [ClassMethod("End")]
    private static RuntimeValue End(RuntimeValue self) => ((RangeVal)self).End;

    [ClassMethod("Count")]
    private static RuntimeValue Count(RuntimeValue self)
    {
        var n = ((RangeVal)self).CountValue();
        return n >= int.MinValue && n <= int.MaxValue ? IntVal.Of((int)n) : new BigIntVal(n);
    }

    [ClassMethod("IsEmpty")]
    private static RuntimeValue IsEmpty(RuntimeValue self) => new BoolVal(((RangeVal)self).IsEmpty());

    [ClassMethod("IsBounded")]
    private static RuntimeValue IsBounded(RuntimeValue self) => new BoolVal(((RangeVal)self).IsBounded());

    [ClassMethod("IsWhole")]
    private static RuntimeValue IsWhole(RuntimeValue self) => new BoolVal(((RangeVal)self).IsWhole());

    [ClassMethod("Step")]
    private static RuntimeValue Step(RuntimeValue self) => IntVal.Of(((RangeVal)self).Step());

    [ClassMethod("Contains")]
    private static RuntimeValue Contains(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(((RangeVal)self).ContainsValue(arg));

    [ClassMethod("Covers")]
    private static RuntimeValue Covers(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(((RangeVal)self).CoversValue(arg));

    [ClassMethod("ToList")]
    private static RuntimeValue ToList(RuntimeValue self)
    {
        var r = (RangeVal)self;
        if (!r.IsBounded())
            throw new RuntimeException(
                r.IsWhole()
                    ? Messages.T("runtime.range.whole_has_no_table", r)
                    : Messages.T(r.StartInfinite ? "runtime.range.unbounded_below_has_no_table" : "runtime.range.unbounded_has_no_table", r),
                ErrorKind.Value);
        var (first, last, up) = r.Walk();
        var out_ = new List<RuntimeValue>();
        for (var i = first; up ? i <= last : i >= last; i += up ? 1 : -1) out_.Add(r.Element(i));
        return new ListVal(out_);
    }

    [ClassMethod("ToString")]
    private static RuntimeValue Text(RuntimeValue self) => new StringVal(self.ToString()!);

    [ClassMethod("First")]
    private static RuntimeValue First(RuntimeValue self)
    {
        var r = (RangeVal)self;
        if (r.IsEmpty()) throw new RuntimeException(Messages.T("runtime.sequence.sequence_empty", "First", Messages.T("runtime.what.sequence")), ErrorKind.Index);
        return r.FirstElement();
    }

    [ClassMethod("Last")]
    private static RuntimeValue Last(RuntimeValue self)
    {
        var r = (RangeVal)self;
        if (r.IsEmpty()) throw new RuntimeException(Messages.T("runtime.sequence.sequence_empty", "Last", Messages.T("runtime.what.sequence")), ErrorKind.Index);
        return r.LastElement();
    }
}
