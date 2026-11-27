namespace Ravel.Runtime;

// 四件套在基类 `StructureOps` 里(见那个文件顶上);这个类只留双端队列自己的两头进出。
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
        if (items.Count == 0) throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Deque.PopFront", "双端队列"), ErrorKind.Index);
        var v = items.First!.Value;
        items.RemoveFirst();
        return v;
    }

    [ClassMethod("PopBack")]
    public static RuntimeValue PopBack(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "Deque.PopBack");
        var items = Val(self).Items;
        if (items.Count == 0) throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Deque.PopBack", "双端队列"), ErrorKind.Index);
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
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Deque.PeekFront", "双端队列"), ErrorKind.Index);

    [ClassMethod("PeekBack")]
    public static RuntimeValue PeekBack(RuntimeValue self)
        => Val(self).Items.Last is { } l
            ? l.Value
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Deque.PeekBack", "双端队列"), ErrorKind.Index);

    private static DequeVal Val(RuntimeValue self) => StructureCast.Val<DequeVal>(self);
}
