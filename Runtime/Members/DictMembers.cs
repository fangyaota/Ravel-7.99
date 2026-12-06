namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal sealed class DictMembers : ContainerMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(DictMembers), ObjectMembers.Set);

    [ClassMethod("At")]
    private static RuntimeValue At(RuntimeValue self, RuntimeValue arg)
    {
        var d = (DictVal)self;
        if (d.Entries.TryGetValue(arg, out var v)) return v;
        throw new RuntimeException(Messages.T("runtime.dict.key_not_found", arg), ErrorKind.Key);
    }

    [ClassMethod("Set")]
    private static RuntimeValue Assign(RuntimeValue self, RuntimeValue arg)
    {
        ContainerFreeze.NeedMutable(self, "dict.Set");
        return FunctionVal.From(v =>
        {
            ContainerFreeze.NeedMutable(self, "dict.Set");
            ((DictVal)self).Entries[arg] = v;
            return VoidVal.Instance;
        });
    }

    [ClassMethod("Add")]
    private static RuntimeValue AddPair(RuntimeValue self, RuntimeValue arg)
    {
        ContainerFreeze.NeedMutable(self, "dict.Add");
        if (arg is not PairVal pair)
            throw new RuntimeException(Messages.T("runtime.dict.not_a_pair", "dict.Add ", arg.Type), ErrorKind.Argument);
        ((DictVal)self).Entries[pair.Key] = pair.Value;
        return VoidVal.Instance;
    }

    [ClassMethod("ContainsKey")]
    private static RuntimeValue HasKey(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(((DictVal)self).Entries.ContainsKey(arg));

    [ClassMethod("Keys")]
    private static RuntimeValue Keys(RuntimeValue self) => new ListVal([.. ((DictVal)self).Entries.Keys]);

    [ClassMethod("Values")]
    private static RuntimeValue Values(RuntimeValue self) => new ListVal([.. ((DictVal)self).Entries.Values]);

    [ClassMethod("Entries")]
    private static RuntimeValue Entries(RuntimeValue self) => new ListVal([.. Pairs((DictVal)self)]);

    [ClassMethod("Remove")]
    private static RuntimeValue RemoveKey(RuntimeValue self, RuntimeValue arg)
    {
        ContainerFreeze.NeedMutable(self, "dict.Remove");
        return new BoolVal(((DictVal)self).Entries.Remove(arg));
    }

    [ClassMethod("Contains")]
    private static RuntimeValue ContainsPair(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not PairVal pair)
            throw new RuntimeException(Messages.T("runtime.dict.not_a_pair", "dict.Contains ", arg.Type), ErrorKind.Argument);
        var d = (DictVal)self;
        return new BoolVal(d.Entries.TryGetValue(pair.Key, out var v)
                           && BuiltinClasses.StrictSame(v, pair.Value));
    }

    [ClassMethod("ContainsValue")]
    private static RuntimeValue HasValue(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(((DictVal)self).Entries.ContainsValue(arg));

    [ClassMethod("GetOr")]
    private static RuntimeValue GetOrElse(RuntimeValue self, RuntimeValue arg)
    {
        var d = (DictVal)self;
        return d.Entries.TryGetValue(arg, out var v)
            ? FunctionVal.From(_ => v)
            : FunctionVal.From(fallback => fallback);
    }

    [ClassMethod("Clear")]
    private static RuntimeValue Clear(RuntimeValue self)
    {
        ContainerFreeze.NeedMutable(self, "dict.Clear");
        ((DictVal)self).Entries.Clear();
        return VoidVal.Instance;
    }

    [ClassOp("+")]
    private static RuntimeValue MergeOp(RuntimeValue a, RuntimeValue b)
    {
        if (b is not DictVal other)
            throw new RuntimeException(Messages.T("runtime.dict.merge_needs_dict", b.Type), ErrorKind.Type);

        var result = new DictVal(((DictVal)a).Entries);
        foreach (var (k, v) in other.Entries) result.Entries[k] = v;
        return result;
    }

    [ClassOp("-")]
    private static RuntimeValue DropKeysOp(RuntimeValue a, RuntimeValue b)
    {
        IEnumerable<RuntimeValue> keys = b is DictVal d
            ? d.Entries.Keys
            : BuiltinClasses.ElementsOf(b, Messages.T("runtime.what.op_label", "dict", "'-'"));

        var result = new DictVal(((DictVal)a).Entries);
        foreach (var k in keys) result.Entries.Remove(k);
        return result;
    }
}
