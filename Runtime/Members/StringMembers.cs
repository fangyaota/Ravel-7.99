namespace Ravel.Runtime;

using System.Linq;
using Ravel.Runtime.Values;

internal static class StringMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(StringMembers), ValueCopyMembers.Set);

    [ClassCtor]
    private static RuntimeValue Init(RuntimeValue arg) => BuiltinClasses.CastToString(arg);

    [ClassMethod("Length")]
    private static RuntimeValue Length(RuntimeValue self) => IntVal.Of(((StringVal)self).Value.Length);

    [ClassMethod("IsEmpty")]
    private static RuntimeValue IsEmpty(RuntimeValue self) => new BoolVal(((StringVal)self).Value.Length == 0);

    [ClassMethod("At")]
    private static RuntimeValue At(RuntimeValue self, RuntimeValue arg)
    {
        Slices.NeedIndex(arg);
        var v = ((StringVal)self).Value;
        var i = BuiltinClasses.IntArg(arg, "s.At");
        if (i < 0 || i >= v.Length)
            throw new RuntimeException(Messages.T("runtime.shared.index_out_of_range", "s.At", Messages.T("runtime.what.index", i), v.Length), ErrorKind.Index);
        return new CharVal(v[i]);
    }

    [ClassMethod("Chars")]
    private static RuntimeValue Chars(RuntimeValue self)
        => new ListVal([.. ((StringVal)self).Value.Select(c => (RuntimeValue)new CharVal(c))]);

    [ClassMethod("Contains")]
    private static RuntimeValue Contains(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(((StringVal)self).Value.Contains(BuiltinClasses.TextArg(arg, "s.Contains"), StringComparison.Ordinal));

    [ClassMethod("StartsWith")]
    private static RuntimeValue StartsWith(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(((StringVal)self).Value.StartsWith(BuiltinClasses.TextArg(arg, "s.StartsWith"), StringComparison.Ordinal));

    [ClassMethod("EndsWith")]
    private static RuntimeValue EndsWith(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(((StringVal)self).Value.EndsWith(BuiltinClasses.TextArg(arg, "s.EndsWith"), StringComparison.Ordinal));

    [ClassMethod("IndexOf")]
    private static RuntimeValue IndexOf(RuntimeValue self, RuntimeValue arg)
    {
        var v = ((StringVal)self).Value;
        var i = v.IndexOf(BuiltinClasses.TextArg(arg, "s.IndexOf"), StringComparison.Ordinal);
        if (i < 0) throw new RuntimeException(Messages.T("runtime.string.search_not_found", "IndexOf", BuiltinClasses.TextArg(arg, "s.IndexOf")), ErrorKind.Value);
        return IntVal.Of(i);
    }

    [ClassMethod("Find")]
    private static RuntimeValue Find(RuntimeValue self, RuntimeValue arg)
        => IntVal.Of(((StringVal)self).Value.IndexOf(BuiltinClasses.TextArg(arg, "s.Find"), StringComparison.Ordinal));

    [ClassMethod("LastIndexOf")]
    private static RuntimeValue LastIndexOf(RuntimeValue self, RuntimeValue arg)
    {
        var v = ((StringVal)self).Value;
        var i = v.LastIndexOf(BuiltinClasses.TextArg(arg, "s.LastIndexOf"), StringComparison.Ordinal);
        if (i < 0) throw new RuntimeException(Messages.T("runtime.string.search_not_found", "LastIndexOf", BuiltinClasses.TextArg(arg, "s.LastIndexOf")), ErrorKind.Value);
        return IntVal.Of(i);
    }

    [ClassMethod("Slice")]
    private static RuntimeValue Slice(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not RangeVal rng)
            throw new RuntimeException(Messages.T("runtime.shared.slice_needs_range", arg.Type), ErrorKind.Argument);

        var v = ((StringVal)self).Value;
        var (from, to, reverse) = Slices.Bounds(rng, v.Length, "s.Slice");
        var part = v[from..to];
        if (reverse) part = string.Concat(part.Reverse());
        return new StringVal(part);
    }

    [ClassMethod("Take")]
    private static RuntimeValue Take(RuntimeValue self, RuntimeValue arg)
        => new StringVal(((StringVal)self).Value[..Math.Clamp(BuiltinClasses.IntArg(arg, "s.Take"), 0, ((StringVal)self).Value.Length)]);

    [ClassMethod("Skip")]
    private static RuntimeValue Skip(RuntimeValue self, RuntimeValue arg)
        => new StringVal(((StringVal)self).Value[Math.Clamp(BuiltinClasses.IntArg(arg, "s.Skip"), 0, ((StringVal)self).Value.Length)..]);

    [ClassMethod("Trim")]
    private static RuntimeValue Trim(RuntimeValue self) => new StringVal(((StringVal)self).Value.Trim());

    [ClassMethod("ToUpper")]
    private static RuntimeValue ToUpper(RuntimeValue self) => new StringVal(((StringVal)self).Value.ToUpperInvariant());

    [ClassMethod("ToLower")]
    private static RuntimeValue ToLower(RuntimeValue self) => new StringVal(((StringVal)self).Value.ToLowerInvariant());

    [ClassMethod("Replace")]
    private static RuntimeValue Replace(RuntimeValue self, RuntimeValue arg)
    {
        var from = BuiltinClasses.TextArg(arg, "s.Replace");
        if (from.Length == 0)
            throw new RuntimeException(Messages.T("runtime.string.replace_empty_old"), ErrorKind.Value);
        return FunctionVal.Direct(b => new StringVal(((StringVal)self).Value.Replace(from, BuiltinClasses.TextArg(b, "s.Replace"), StringComparison.Ordinal)));
    }

    [ClassMethod("Repeat")]
    private static RuntimeValue Repeat(RuntimeValue self, RuntimeValue arg) => new StringVal(
        BuiltinClasses.RepeatText(((StringVal)self).Value, Math.Max(0, BuiltinClasses.IntArg(arg, "s.Repeat"))));

    [ClassMethod("Reverse")]
    private static RuntimeValue Reverse(RuntimeValue self)
        => new StringVal(new string([.. ((StringVal)self).Value.Reverse()]));

    [ClassMethod("Split")]
    private static RuntimeValue Split(RuntimeValue self, RuntimeValue arg)
    {
        var sep = BuiltinClasses.TextArg(arg, "s.Split");
        if (sep.Length == 0)
            throw new RuntimeException(Messages.T("runtime.string.split_empty_separator"), ErrorKind.Value);
        return new ListVal([.. ((StringVal)self).Value
            .Split(sep, StringSplitOptions.None)
            .Select(p => (RuntimeValue)new StringVal(p))]);
    }
}
