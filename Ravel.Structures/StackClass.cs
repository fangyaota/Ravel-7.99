namespace Ravel.Runtime;

// 四件套在基类 `StructureOps` 里(见那个文件顶上);这个类只留 Stack 自己的进出和看顶。
[RavelModule("Structures")]
[RavelClass("Stack")]
internal sealed class StackClass : StructureOps
{
    [ClassCtor]
    public static RuntimeValue New(RuntimeValue arg) => new StackVal(Structure.Seed(arg, "Stack"));

    [ClassMethod("Push")]
    public static RuntimeValue Push(RuntimeValue self, RuntimeValue v)
    {
        StructureFreeze.NeedMutable(self, "Stack.Push");
        Val(self).Items.Push(v);
        return VoidVal.Instance;
    }

    [ClassMethod("PushRange")]
    public static RuntimeValue PushRange(RuntimeValue self, RuntimeValue xs)
    {
        StructureFreeze.NeedMutable(self, "Stack.PushRange");
        var items = Val(self).Items;
        foreach (var x in PluginKit.Elements(xs, "Stack.PushRange")) items.Push(x);
        return VoidVal.Instance;
    }

    [ClassMethod("Pop")]
    public static RuntimeValue Pop(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "Stack.Pop");
        return Val(self).Items.Count > 0
            ? Val(self).Items.Pop()
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Stack.Pop", "栈"), ErrorKind.Index);
    }

    [ClassMethod("Peek")]
    public static RuntimeValue Peek(RuntimeValue self)
        => Val(self).Items.Count > 0
            ? Val(self).Items.Peek()
            : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Stack.Peek", "栈"), ErrorKind.Index);

    private static StackVal Val(RuntimeValue self) => StructureCast.Val<StackVal>(self);
}
