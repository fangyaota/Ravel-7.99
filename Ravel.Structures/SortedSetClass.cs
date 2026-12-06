namespace Ravel.Runtime;

[RavelModule("Structures")]
[RavelClass("SortedSet")]
internal sealed class SortedSetClass : StructureOps
{
    [ClassCtor]
    public static RuntimeValue New(RuntimeValue arg)
    {
        var set = Structure.NewSortedSet();
        foreach (var x in Structure.Seed(arg, "SortedSet")) set.Add(x);
        return new SortedSetVal(set);
    }

    [ClassMethod("Add")]
    public static RuntimeValue Add(RuntimeValue self, RuntimeValue v)
    {
        StructureFreeze.NeedMutable(self, "SortedSet.Add");
        Val(self).Elements.Add(v);
        return VoidVal.Instance;
    }

    [ClassMethod("Has")]
    public static RuntimeValue Has(RuntimeValue self, RuntimeValue v) => new BoolVal(Val(self).Elements.Contains(v));

    [ClassMethod("Remove")]
    public static RuntimeValue Remove(RuntimeValue self, RuntimeValue v)
    {
        StructureFreeze.NeedMutable(self, "SortedSet.Remove");
        return new BoolVal(Val(self).Elements.Remove(v));
    }

    [ClassMethod("Min")]
    public static RuntimeValue Min(RuntimeValue self)
        => Val(self).Elements.Count > 0
            ? Val(self).Elements.Min!
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "SortedSet.Min", Messages.T("structure.set")), ErrorKind.Index);

    [ClassMethod("Max")]
    public static RuntimeValue Max(RuntimeValue self)
        => Val(self).Elements.Count > 0
            ? Val(self).Elements.Max!
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "SortedSet.Max", Messages.T("structure.set")), ErrorKind.Index);

    private static SortedSetVal Val(RuntimeValue self) => StructureCast.Val<SortedSetVal>(self);
}
