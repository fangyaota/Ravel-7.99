namespace Ravel.Runtime;

/// <summary>
/// 七个结构的固化,与 <c>Runtime/ContainerFreeze.cs</c> 同一套语义:
/// <c>!结构</c> 交回一个不可再改的副本,<c>!已固化的结构</c> 交回它自己。
/// 副本是浅的(只固化这一层),比较也不参与 —— 固化副本是另一个对象,
/// 所以"固化的"与"未固化的"按身份比,永远不等。
/// </summary>
internal static class StructureFreeze
{
    public static bool IsConst(RuntimeValue value) => value is StructureVal { Const: true };

    public static RuntimeValue Bang(RuntimeValue self) => IsConst(self) ? self : Copy(self);

    private static RuntimeValue Copy(RuntimeValue value) => value switch
    {
        QueueVal q => new QueueVal(q.Items) { Const = true },
        StackVal s => new StackVal(s.Items) { Const = true },
        DequeVal d => new DequeVal(d.Items) { Const = true },
        HeapVal h => new HeapVal(h.Max) { Items = [.. h.Items], Const = true },
        SortedSetVal ss => new SortedSetVal(new SortedSet<RuntimeValue>(ss.Elements, ss.Elements.Comparer)) { Const = true },
        SortedDictVal sd => new SortedDictVal(new SortedDictionary<RuntimeValue, RuntimeValue>(sd.Entries, sd.Entries.Comparer)) { Const = true },
        GraphVal g => CopyGraph(g),
        _ => value,
    };

    private static GraphVal CopyGraph(GraphVal g)
    {
        var copy = new GraphVal(g.Kind, g.Directed, g.Weighted) { Const = true };
        foreach (var v in g.Order) copy.Order.Add(v);
        foreach (var (k, edges) in g.Adj) copy.Adj[k] = [.. edges];
        return copy;
    }

    /// <summary>动结构之前先问一句:固化过的当场拒绝。</summary>
    public static void NeedMutable(RuntimeValue self, string what)
    {
        if (IsConst(self))
            throw PluginKit.Fail(Messages.T("runtime.container.frozen", what), ErrorKind.Access);
    }
}
