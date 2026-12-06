namespace Ravel.Runtime;

internal abstract class StructureOps
{

    [ClassProperty("IsConst", ReadOnly = true)]
    public static RuntimeValue IsConstMember(RuntimeValue self) => new BoolVal(StructureFreeze.IsConst(self));

    [ClassMethod("!")]
    public static RuntimeValue Freeze(RuntimeValue self) => StructureFreeze.Bang(self);

    [ClassMethod("IsEmpty")]
    public static RuntimeValue IsEmpty(RuntimeValue self) => new BoolVal(Items(self).Count == 0);

    [ClassMethod("Count")]
    public static RuntimeValue Count(RuntimeValue self) => IntVal.Of(Items(self).Count);

    [ClassMethod("ToList")]
    public static RuntimeValue ToList(RuntimeValue self) => new ListVal([.. Items(self).Snapshot()]);

    [ClassMethod("Clear")]
    public static RuntimeValue Clear(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "Clear");
        Items(self).Clear();
        return VoidVal.Instance;
    }

    private static IStructureItems Items(RuntimeValue self)
        => self as IStructureItems
           ?? throw PluginKit.Fail(Messages.T("structures.ops.no_items", self.GetType().Name), ErrorKind.Type);
}
