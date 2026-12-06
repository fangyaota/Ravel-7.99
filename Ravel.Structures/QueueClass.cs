namespace Ravel.Runtime;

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
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Queue.Dequeue", Messages.T("structure.queue")), ErrorKind.Index);
    }

    [ClassMethod("Peek")]
    public static RuntimeValue Peek(RuntimeValue self)
        => Val(self).Items.Count > 0
            ? Val(self).Items.Peek()
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Queue.Peek", Messages.T("structure.queue")), ErrorKind.Index);

    private static QueueVal Val(RuntimeValue self) => StructureCast.Val<QueueVal>(self);
}
