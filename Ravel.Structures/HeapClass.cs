namespace Ravel.Runtime;

[RavelModule("Structures")]
[RavelClass("Heap")]
internal sealed class HeapClass : StructureOps
{
    [ClassCtor]
    public static RuntimeValue New(RuntimeValue arg)
    {
        var h = new HeapVal(arg is BoolVal b && b.Value);
        if (arg is BoolVal or VoidVal) return h;
        foreach (var x in PluginKit.Elements(arg, Messages.T("structure.ctor_arg", "Heap"))) h.Push(x);
        return h;
    }

    [ClassMethod("Push")]
    public static RuntimeValue Push(RuntimeValue self, RuntimeValue v)
    {
        StructureFreeze.NeedMutable(self, "Heap.Push");
        Val(self).Push(v);
        return VoidVal.Instance;
    }

    [ClassMethod("PushRange")]
    public static RuntimeValue PushRange(RuntimeValue self, RuntimeValue xs)
    {
        StructureFreeze.NeedMutable(self, "Heap.PushRange");
        var h = Val(self);
        foreach (var x in PluginKit.Elements(xs, "Heap.PushRange")) h.Push(x);
        return VoidVal.Instance;
    }

    [ClassMethod("Pop")]
    public static RuntimeValue Pop(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "Heap.Pop");
        return Val(self).Pop();
    }

    [ClassMethod("Peek")]
    public static RuntimeValue Peek(RuntimeValue self) => Val(self).Peek();

    [ClassMethod("Max")]
    public static RuntimeValue Max(RuntimeValue self) => new BoolVal(Val(self).Max);

    private static HeapVal Val(RuntimeValue self) => StructureCast.Val<HeapVal>(self);
}
