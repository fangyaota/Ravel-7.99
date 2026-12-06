namespace Ravel.Runtime;

[RavelModule("Structures")]
[RavelClass("Deque")]
internal sealed class DequeClass : StructureOps
{
    [ClassCtor]
    public static RuntimeValue New(RuntimeValue arg) => new DequeVal(Structure.Seed(arg, "Deque"));

    [ClassMethod("PushFront")]
    public static RuntimeValue PushFront(RuntimeValue self, RuntimeValue v)
    {
        StructureFreeze.NeedMutable(self, "Deque.PushFront");
        Val(self).Items.AddFirst(v);
        return VoidVal.Instance;
    }

    [ClassMethod("PushBack")]
    public static RuntimeValue PushBack(RuntimeValue self, RuntimeValue v)
    {
        StructureFreeze.NeedMutable(self, "Deque.PushBack");
        Val(self).Items.AddLast(v);
        return VoidVal.Instance;
    }

    [ClassMethod("Push")]
    public static RuntimeValue Push(RuntimeValue self, RuntimeValue v) => PushBack(self, v);

    [ClassMethod("PopFront")]
    public static RuntimeValue PopFront(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "Deque.PopFront");
        var items = Val(self).Items;
        if (items.Count == 0) throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Deque.PopFront", Messages.T("structure.deque")), ErrorKind.Index);
        var v = items.First!.Value;
        items.RemoveFirst();
        return v;
    }

    [ClassMethod("PopBack")]
    public static RuntimeValue PopBack(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "Deque.PopBack");
        var items = Val(self).Items;
        if (items.Count == 0) throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Deque.PopBack", Messages.T("structure.deque")), ErrorKind.Index);
        var v = items.Last!.Value;
        items.RemoveLast();
        return v;
    }

    [ClassMethod("Pop")]
    public static RuntimeValue Pop(RuntimeValue self) => PopBack(self);

    [ClassMethod("PeekFront")]
    public static RuntimeValue PeekFront(RuntimeValue self)
        => Val(self).Items.First is { } f
            ? f.Value
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Deque.PeekFront", Messages.T("structure.deque")), ErrorKind.Index);

    [ClassMethod("PeekBack")]
    public static RuntimeValue PeekBack(RuntimeValue self)
        => Val(self).Items.Last is { } l
            ? l.Value
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Deque.PeekBack", Messages.T("structure.deque")), ErrorKind.Index);

    private static DequeVal Val(RuntimeValue self) => StructureCast.Val<DequeVal>(self);
}
