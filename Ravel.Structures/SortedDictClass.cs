namespace Ravel.Runtime;

[RavelModule("Structures")]
[RavelClass("SortedDict")]
internal static class SortedDictClass
{
    [ClassCtor]
    public static RuntimeValue New(RuntimeValue arg)
    {
        var d = Structure.NewSortedDict();
        if (arg is DictVal src)
            foreach (var (k, v) in src.Entries) d[PluginKit.Key(k, Messages.T("structure.key_of", "SortedDict"))] = v;
        else if (arg is SortedDictVal sorted)
            foreach (var (k, v) in sorted.Entries) d[k] = v;
        else
            foreach (var x in Structure.Seed(arg, "SortedDict"))
                if (x is PairVal p) d[PluginKit.Key(p.Key, Messages.T("structure.key_of", "SortedDict"))] = p.Value;
                else throw new RuntimeException(Messages.T("runtime.dict.not_a_pair", "SortedDict ", x.Type), ErrorKind.Argument);

        return new SortedDictVal(d);
    }

    [ClassProperty("IsConst", ReadOnly = true)]
    public static RuntimeValue IsConstMember(RuntimeValue self) => new BoolVal(StructureFreeze.IsConst(self));

    [ClassMethod("!")]
    public static RuntimeValue Freeze(RuntimeValue self) => StructureFreeze.Bang(self);

    [ClassMethod("Set")]
    public static RuntimeValue Set(RuntimeValue self, RuntimeValue k) => FunctionVal.From(v =>
    {
        StructureFreeze.NeedMutable(self, "SortedDict.Set");
        Val(self).Entries[PluginKit.Key(k, Messages.T("structure.key_of", "SortedDict.Set"))] = v;
        return VoidVal.Instance;
    });

    [ClassMethod("Get")]
    public static RuntimeValue Get(RuntimeValue self, RuntimeValue k)
    {
        var key = PluginKit.Key(k, Messages.T("structure.key_of", "SortedDict.Get"));
        return Val(self).Entries.TryGetValue(key, out var v)
            ? v
            : throw PluginKit.Fail(Messages.T("structures.sorted_dict.key_missing", key), ErrorKind.Key);
    }

    [ClassMethod("GetOr")]
    public static RuntimeValue GetOr(RuntimeValue self, RuntimeValue k) => FunctionVal.From(dflt =>
    {
        var key = PluginKit.Key(k, Messages.T("structure.key_of", "SortedDict.GetOr"));
        return Val(self).Entries.TryGetValue(key, out var v) ? v : dflt;
    });

    [ClassMethod("Has")]
    public static RuntimeValue Has(RuntimeValue self, RuntimeValue k)
        => new BoolVal(Val(self).Entries.ContainsKey(PluginKit.Key(k, Messages.T("structure.key_of", "SortedDict.Has"))));

    [ClassMethod("Remove")]
    public static RuntimeValue Remove(RuntimeValue self, RuntimeValue k)
    {
        StructureFreeze.NeedMutable(self, "SortedDict.Remove");
        return new BoolVal(Val(self).Entries.Remove(PluginKit.Key(k, Messages.T("structure.key_of", "SortedDict.Remove"))));
    }

    [ClassMethod("Keys")]
    public static RuntimeValue Keys(RuntimeValue self) => new ListVal([.. Val(self).Entries.Keys]);

    [ClassMethod("Values")]
    public static RuntimeValue Values(RuntimeValue self) => new ListVal([.. Val(self).Entries.Values]);

    [ClassMethod("Count")]
    public static RuntimeValue Count(RuntimeValue self) => IntVal.Of(Val(self).Entries.Count);

    [ClassMethod("IsEmpty")]
    public static RuntimeValue IsEmpty(RuntimeValue self) => new BoolVal(Val(self).Entries.Count == 0);

    [ClassMethod("Clear")]
    public static RuntimeValue Clear(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "SortedDict.Clear");
        Val(self).Entries.Clear();
        return VoidVal.Instance;
    }

    private static SortedDictVal Val(RuntimeValue self) => StructureCast.Val<SortedDictVal>(self);
}
