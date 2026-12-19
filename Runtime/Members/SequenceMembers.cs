namespace Ravel.Runtime;

using System.Linq;
using Ravel.Runtime.Values;

internal abstract class SequenceMembers
{

    [ClassValue("Foreach")]
    private static readonly RuntimeValue Foreach = new SeqMethod(SeqMode.Each, 3) { Name = "Foreach" };

    [ClassValue("Map")]
    private static readonly RuntimeValue Map = new SeqMethod(SeqMode.Map, 3) { Name = "Map" };

    [ClassValue("Where")]
    private static readonly RuntimeValue Where = new SeqMethod(SeqMode.Where, 3) { Name = "Where" };

    [ClassValue("All")]
    private static readonly RuntimeValue All = new SeqMethod(SeqMode.All, 3) { Name = "All" };

    [ClassValue("Any")]
    private static readonly RuntimeValue Any = new SeqMethod(SeqMode.Any, 3) { Name = "Any" };

    [ClassValue("Find")]
    private static readonly RuntimeValue Find = new SeqMethod(SeqMode.Find, 3) { Name = "Find" };

    [ClassValue("SortBy")]
    private static readonly RuntimeValue SortBy = new SeqMethod(SeqMode.SortBy, 3) { Name = "SortBy" };

    [ClassValue("Fold")]
    private static readonly RuntimeValue Fold = new SeqMethod(SeqMode.Fold, 4) { Name = "Fold" };

    protected static IEnumerable<RuntimeValue> Items(RuntimeValue s) => s switch
    {
        ListVal l => l.Elements,
        SetVal st => st.Elements,
        DictVal d => Pairs(d),

        PairVal p => [p.Key, p.Value],
        _ => throw new RuntimeException(Messages.T("runtime.sequence.method_needs_sequence", s.Type), ErrorKind.Type),
    };

    protected static IEnumerable<RuntimeValue> Pairs(DictVal d)
    {

        foreach (var (k, v) in d.Entries) yield return new PairVal(k, v);
    }

    [ClassMethod("Count")]
    private static RuntimeValue Count(RuntimeValue self)
        => self is DictVal d ? IntVal.Of(d.Entries.Count) : IntVal.Of(Items(self).Count());

    [ClassMethod("IsEmpty")]
    private static RuntimeValue IsEmpty(RuntimeValue self)
        => new BoolVal(self is DictVal d ? d.Entries.Count == 0 : !Items(self).Any());

    [ClassMethod("First")]
    private static RuntimeValue First(RuntimeValue self)
    {
        if (self is DictVal d)
        {
            foreach (var kv in d.Entries) return new PairVal(kv.Key, kv.Value);
            throw Empty("First");
        }
        return FirstOf(Items(self), "First");
    }

    [ClassMethod("Last")]
    private static RuntimeValue Last(RuntimeValue self)
    {
        if (self is DictVal d)
        {
            var found = false;
            var last = default(KeyValuePair<RuntimeValue, RuntimeValue>);
            foreach (var kv in d.Entries) { last = kv; found = true; }
            if (found) return new PairVal(last.Key, last.Value);
            throw Empty("Last");
        }
        return LastOf(Items(self), "Last");
    }

    private static RuntimeException Empty(string what)
        => new(Messages.T("runtime.sequence.sequence_empty", what, Messages.T("runtime.what.sequence")), ErrorKind.Index);

    [ClassMethod("ToList")]
    private static RuntimeValue ToList(RuntimeValue self) => new ListVal([.. Items(self)]);

    [ClassMethod("ToSet")]
    private static RuntimeValue ToSet(RuntimeValue self) => new SetVal([.. Items(self)]);

    [ClassMethod("Distinct")]
    private static RuntimeValue Distinct(RuntimeValue self)
    {
        var seen = new HashSet<RuntimeValue>(SameComparer.Instance);
        var kept = new List<RuntimeValue>();
        foreach (var x in Items(self))
            if (seen.Add(x))
                kept.Add(x);
        return new ListVal(kept);
    }

    [ClassMethod("Reverse")]
    private static RuntimeValue Reverse(RuntimeValue self) => new ListVal([.. Enumerable.Reverse(Items(self))]);

    [ClassMethod("Take")]
    private static RuntimeValue Take(RuntimeValue self, RuntimeValue arg)
        => new ListVal([.. Enumerable.Take(Items(self), BuiltinClasses.IntArg(arg, "Take"))]);

    [ClassMethod("Skip")]
    private static RuntimeValue Skip(RuntimeValue self, RuntimeValue arg)
        => new ListVal([.. Enumerable.Skip(Items(self), BuiltinClasses.IntArg(arg, "Skip"))]);

    [ClassMethod("Concat")]
    private static RuntimeValue Concat(RuntimeValue self, RuntimeValue arg)
        => new ListVal([.. Items(self), .. BuiltinClasses.ElementsOf(arg, "Concat")]);

    [ClassMethod("Join")]
    private static RuntimeValue Join(RuntimeValue self, RuntimeValue arg)
    {
        var sep = BuiltinClasses.Arg<StringVal>(arg, "Join ", Messages.T("runtime.what.string_separator"));
        return new StringVal(string.Join(sep.Value, Items(self).Select(x => x.ToString())));
    }

    [ClassMethod("Sum")]
    private static RuntimeValue Sum(RuntimeValue self)
    {
        RuntimeValue acc = IntVal.Of(0);
        var first = true;
        foreach (var x in Items(self))
        {
            acc = first ? x : ApplyOp("+", acc, x);
            first = false;
        }
        return acc;
    }

    [ClassMethod("Min")]
    private static RuntimeValue Min(RuntimeValue self) => Extreme(Items(self), "Min", keepLess: true);

    [ClassMethod("Max")]
    private static RuntimeValue Max(RuntimeValue self) => Extreme(Items(self), "Max", keepLess: false);

    private static RuntimeValue FirstOf(IEnumerable<RuntimeValue> xs, string what)
    {
        foreach (var x in xs) return x;
        throw new RuntimeException(Messages.T("runtime.sequence.sequence_empty", what, Messages.T("runtime.what.sequence")), ErrorKind.Index);
    }

    private static RuntimeValue LastOf(IEnumerable<RuntimeValue> xs, string what)
    {
        if (xs is IReadOnlyList<RuntimeValue> list)
        {
            if (list.Count == 0) throw new RuntimeException(Messages.T("runtime.sequence.sequence_empty", what, Messages.T("runtime.what.sequence")), ErrorKind.Index);
            return list[^1];
        }

        var found = false;
        RuntimeValue last = VoidVal.Instance;
        foreach (var x in xs) { last = x; found = true; }
        if (!found) throw new RuntimeException(Messages.T("runtime.sequence.sequence_empty", what, Messages.T("runtime.what.sequence")), ErrorKind.Index);
        return last;
    }

    private static RuntimeValue ApplyOp(string op, RuntimeValue a, RuntimeValue b)
        => a.MemberScope.LookupField(op)?.Value is BuiltinMethodVal m
            ? m.Impl(a, b)
            : throw new RuntimeException(Messages.T("runtime.operator.unsupported_between", op, a.Type, b.Type), ErrorKind.Type);

    private static RuntimeValue Extreme(IEnumerable<RuntimeValue> xs, string what, bool keepLess)
    {
        using var e = xs.GetEnumerator();
        if (!e.MoveNext()) throw new RuntimeException(Messages.T("runtime.sequence.extreme_on_empty", what, what), ErrorKind.Value);
        var best = e.Current;
        while (e.MoveNext())
        {
            var x = e.Current;

            if (keepLess ? BuiltinClasses.Less(x, best) : BuiltinClasses.Less(best, x)) best = x;
        }

        return best;
    }
}
