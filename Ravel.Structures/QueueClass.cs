namespace Ravel.Runtime;

// 四件套(`IsEmpty` / `Count` / `ToList` / `Clear`)在基类 `StructureOps` 里 —— 五个结构各抄一份
// 一模一样的"数一数 / 清空 / 拍成列表",抄的意义只有"改一处忘四处"(见 StructureOps.cs 顶上)。
// 这个类只留 Queue **自己**的那几件:进出和看头。
[RavelModule("Structures")]
[RavelClass("Queue")]
internal sealed class QueueClass : StructureOps
{
    [ClassCtor]
    public static RuntimeValue New(RuntimeValue arg) => new QueueVal(Structure.Seed(arg, "Queue"));

    [ClassMethod("Enqueue")]
    public static RuntimeValue Enqueue(RuntimeValue self, RuntimeValue v)
    {
        StructureFreeze.NeedMutable(self, "Queue.Enqueue");
        Val(self).Items.Enqueue(v);
        return VoidVal.Instance;
    }

    [ClassMethod("EnqueueRange")]
    public static RuntimeValue EnqueueRange(RuntimeValue self, RuntimeValue xs)
    {
        StructureFreeze.NeedMutable(self, "Queue.EnqueueRange");
        var items = Val(self).Items;
        foreach (var x in PluginKit.Elements(xs, "Queue.EnqueueRange")) items.Enqueue(x);
        return VoidVal.Instance;
    }

    [ClassMethod("Dequeue")]
    public static RuntimeValue Dequeue(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "Queue.Dequeue");
        return Val(self).Items.Count > 0
            ? Val(self).Items.Dequeue()
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Queue.Dequeue", "队列"), ErrorKind.Index);
    }

    [ClassMethod("Peek")]
    public static RuntimeValue Peek(RuntimeValue self)
        => Val(self).Items.Count > 0
            ? Val(self).Items.Peek()
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Queue.Peek", "队列"), ErrorKind.Index);

    private static QueueVal Val(RuntimeValue self) => StructureCast.Val<QueueVal>(self);
}
