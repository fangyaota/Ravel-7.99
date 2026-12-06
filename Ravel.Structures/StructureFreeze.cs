namespace Ravel.Runtime;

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

    public static void NeedMutable(RuntimeValue self, string what)
    {
        if (IsConst(self))
            throw PluginKit.Fail(Messages.T("runtime.container.frozen", what), ErrorKind.Access);
    }
}
