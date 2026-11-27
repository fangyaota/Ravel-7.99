namespace Ravel.Runtime;

// 四件套在基类 `StructureOps` 里(见那个文件顶上)。这个类只留堆**自己**的:
// 构造、进、弹、看顶、问它是不是大顶堆 —— 以及 `Max`,那不是四件套之一。
[RavelModule("Structures")]
[RavelClass("Heap")]
internal sealed class HeapClass : StructureOps
{
    [ClassCtor]
    public static RuntimeValue New(RuntimeValue arg)
    {
        var h = new HeapVal(arg is BoolVal b && b.Value);
        if (arg is BoolVal or VoidVal) return h;
        foreach (var x in PluginKit.Elements(arg, "Heap 的构造参数")) h.Push(x);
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

    // 原来这儿有一份**特例** `ToList`:复制一个堆、一个个弹出来、拼成列表(所以出来是有序的)。
    // 现在那条路挪进了 `HeapVal` 的 `IStructureItems.Snapshot()` —— 基类的 `ToList` 拿到的就是
    // 那个次序,输出逐字节不变,而"堆的 ToList 和别人的不一样"这件事不用再靠一个特例方法表达。

    private static HeapVal Val(RuntimeValue self) => StructureCast.Val<HeapVal>(self);
}
