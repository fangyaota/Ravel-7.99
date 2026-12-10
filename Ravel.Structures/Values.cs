namespace Ravel.Runtime;

using Ravel.Runtime.Values;

public abstract record StructureVal : ObjectVal
{
    protected StructureVal(ClassVal? classType, Scope? scope) : base(classType, scope) { }

    public bool Const { get; init; }

    public abstract string Kind { get; }

    public sealed override string ToString()
        => PluginKit.Guard(() => (Const ? "!" : "") + Render());

    protected abstract string Render();
}

internal interface IStructureItems
{
    int Count { get; }

    void Clear();

    IEnumerable<RuntimeValue> Snapshot();
}

public record QueueVal : StructureVal, IStructureItems
{
    public Queue<RuntimeValue> Items { get; init; }

    public QueueVal(IEnumerable<RuntimeValue> items, Scope? members = null)
        : base(PluginKit.ClassOf("Queue"), members ?? new Scope())
        => Items = new Queue<RuntimeValue>(items);

    public override string Kind => "Queue";

    int IStructureItems.Count => Items.Count;

    void IStructureItems.Clear() => Items.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot() => new Queue<RuntimeValue>(Items);

    protected override string Render() => "Queue [" + string.Join(" ", Items) + "]";
}

public record StackVal : StructureVal, IStructureItems
{
    public Stack<RuntimeValue> Items { get; init; }

    public StackVal(IEnumerable<RuntimeValue> items, Scope? members = null)
        : base(PluginKit.ClassOf("Stack"), members ?? new Scope())
        => Items = new Stack<RuntimeValue>(items);

    public override string Kind => "Stack";

    int IStructureItems.Count => Items.Count;

    void IStructureItems.Clear() => Items.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot() => new Stack<RuntimeValue>(Items.Reverse());

    protected override string Render() => "Stack [" + string.Join(" ", Items) + "]";
}

public record DequeVal : StructureVal, IStructureItems
{
    public LinkedList<RuntimeValue> Items { get; init; }

    public DequeVal(IEnumerable<RuntimeValue> items, Scope? members = null)
        : base(PluginKit.ClassOf("Deque"), members ?? new Scope())
        => Items = new LinkedList<RuntimeValue>(items);

    public override string Kind => "Deque";

    int IStructureItems.Count => Items.Count;

    void IStructureItems.Clear() => Items.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot() => new LinkedList<RuntimeValue>(Items);

    protected override string Render() => "Deque [" + string.Join(" ", Items) + "]";
}

public record HeapVal : StructureVal, IStructureItems
{
    public List<RuntimeValue> Items { get; init; } = [];

    public bool Max { get; init; }

    public HeapVal(bool max = false, Scope? members = null)
        : base(PluginKit.ClassOf("Heap"), members ?? new Scope())
        => Max = max;

    public override string Kind => "Heap";

    int IStructureItems.Count => Items.Count;

    void IStructureItems.Clear() => Items.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot()
    {

        var copy = new HeapVal(Max) { Items = [.. Items] };
        while (copy.Items.Count > 0) yield return copy.Pop();
    }

    protected override string Render() => (Max ? "MaxHeap [" : "Heap [") + string.Join(" ", Items) + "]";

    private bool Above(RuntimeValue a, RuntimeValue b) => Max ? PluginKit.Compare(b, a) < 0 : PluginKit.Compare(a, b) < 0;

    public void Push(RuntimeValue v)
    {
        Items.Add(v);
        var i = Items.Count - 1;
        while (i > 0)
        {
            var up = (i - 1) / 2;
            if (!Above(Items[i], Items[up])) break;
            (Items[up], Items[i]) = (Items[i], Items[up]);
            i = up;
        }
    }

    public RuntimeValue Pop()
    {
        if (Items.Count == 0) throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Heap.Pop", Messages.T("structure.heap")), ErrorKind.Index);
        var top = Items[0];
        var last = Items[^1];
        Items.RemoveAt(Items.Count - 1);
        if (Items.Count == 0) return top;

        Items[0] = last;
        for (var i = 0; ; )
        {
            var left = (2 * i) + 1;
            if (left >= Items.Count) break;
            var pick = left + 1 < Items.Count && Above(Items[left + 1], Items[left]) ? left + 1 : left;
            if (!Above(Items[pick], Items[i])) break;
            (Items[pick], Items[i]) = (Items[i], Items[pick]);
            i = pick;
        }

        return top;
    }

    public RuntimeValue Peek()
        => Items.Count > 0 ? Items[0] : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Heap.Peek", Messages.T("structure.heap")), ErrorKind.Index);
}

public record SortedSetVal : StructureVal, IStructureItems
{
    public SortedSet<RuntimeValue> Elements { get; init; }

    public SortedSetVal(SortedSet<RuntimeValue> elements, Scope? members = null)
        : base(PluginKit.ClassOf("SortedSet"), members ?? new Scope())
        => Elements = elements;

    public override string Kind => "SortedSet";

    int IStructureItems.Count => Elements.Count;

    void IStructureItems.Clear() => Elements.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot() => new SortedSet<RuntimeValue>(Elements, Elements.Comparer);

    protected override string Render() => "SortedSet {" + string.Join(" ", Elements) + "}";
}

public record SortedDictVal : StructureVal
{
    public SortedDictionary<RuntimeValue, RuntimeValue> Entries { get; init; }

    public SortedDictVal(SortedDictionary<RuntimeValue, RuntimeValue> entries, Scope? members = null)
        : base(PluginKit.ClassOf("SortedDict"), members ?? new Scope())
        => Entries = entries;

    public override string Kind => "SortedDict";

    protected override string Render()
    {
        var pairs = new List<string>();
        foreach (var kv in Entries) pairs.Add(kv.Key + ": " + kv.Value);
        return "SortedDict {" + string.Join(" ", pairs) + "}";
    }
}

public record GraphVal : StructureVal
{
    public readonly record struct Edge(RuntimeValue To, double Weight);

    public override string Kind { get; }

    public bool Directed { get; }

    public bool Weighted { get; }

    public List<RuntimeValue> Order { get; } = [];

    public Dictionary<RuntimeValue, List<Edge>> Adj { get; } = [];

    public GraphVal(string kind, bool directed, bool weighted, Scope? members = null)
        : base(PluginKit.ClassOf(kind), members ?? new Scope())
    {
        Kind = kind;
        Directed = directed;
        Weighted = weighted;
    }

    protected override string Render()
    {
        var edges = new List<string>();
        foreach (var (from, to, w) in AllEdges())
        {
            var arrow = Directed ? "->" : "-";
            edges.Add(Weighted ? $"{from}{arrow}{to}({Number(w)})" : $"{from}{arrow}{to}");
        }

        return $"{Kind} [{string.Join(" ", Order)}] {{{string.Join(" ", edges)}}}";
    }

    public bool Has(RuntimeValue v) => Adj.ContainsKey(v);

    public RuntimeValue Need(RuntimeValue v, string what)
    {
        var k = PluginKit.Key(v, Messages.T("structures.graph.what_vertex", what));
        return Has(k) ? k : throw PluginKit.Fail(Messages.T("structures.graph.no_vertex", what, k), ErrorKind.Key);
    }

    public RuntimeValue AddVertex(RuntimeValue v)
    {
        var k = PluginKit.Key(v, Messages.T("structures.graph.what_add_vertex", Kind));
        Ensure(k);
        return k;
    }

    private void Ensure(RuntimeValue v)
    {
        if (Adj.ContainsKey(v)) return;
        Order.Add(v);
        Adj[v] = [];
    }

    public bool RemoveVertex(RuntimeValue v)
    {
        if (!Adj.Remove(v)) return false;
        Order.Remove(v);
        foreach (var list in Adj.Values) list.RemoveAll(e => e.To.Equals(v));
        return true;
    }

    public void Link(RuntimeValue a, RuntimeValue b, double w)
    {
        Ensure(a);
        Ensure(b);

        var list = Adj[a];
        var at = list.FindIndex(e => e.To.Equals(b));
        if (at >= 0) list[at] = new Edge(b, w);
        else list.Add(new Edge(b, w));

        if (!Directed && !b.Equals(a))
        {
            var back = Adj[b];
            var bt = back.FindIndex(e => e.To.Equals(a));
            if (bt >= 0) back[bt] = new Edge(a, w);
            else back.Add(new Edge(a, w));
        }
    }

    public bool Unlink(RuntimeValue a, RuntimeValue b)
    {
        if (!Has(a) || !Has(b)) return false;
        var gone = Adj[a].RemoveAll(e => e.To.Equals(b)) > 0;
        if (!Directed && !b.Equals(a)) Adj[b].RemoveAll(e => e.To.Equals(a));
        return gone;
    }

    public Edge? FindEdge(RuntimeValue a, RuntimeValue b)
    {
        if (!Adj.TryGetValue(a, out var list)) return null;
        foreach (var e in list)
            if (e.To.Equals(b)) return e;
        return null;
    }

    public List<Edge> Out(RuntimeValue v) => Adj.TryGetValue(v, out var list) ? list : [];

    public List<Edge> In(RuntimeValue v)
    {
        if (!Directed) return Out(v);
        var found = new List<Edge>();
        foreach (var kv in Adj)
            foreach (var e in kv.Value)
                if (e.To.Equals(v)) found.Add(new Edge(kv.Key, e.Weight));
        return found;
    }

    public List<(RuntimeValue From, RuntimeValue To, double Weight)> AllEdges()
    {
        var seen = new Dictionary<RuntimeValue, int>();
        for (var i = 0; i < Order.Count; i++) seen[Order[i]] = i;

        var edges = new List<(RuntimeValue, RuntimeValue, double)>();
        foreach (var from in Order)
            foreach (var e in Out(from))
            {
                if (!Directed && seen[from] > seen[e.To]) continue;
                edges.Add((from, e.To, e.Weight));
            }
        return edges;
    }

    public static RuntimeValue Number(double d)
        => d == Math.Floor(d) && !double.IsInfinity(d) && Math.Abs(d) < 9e15
            ? PluginKit.Narrow((long)d)
            : new RealVal(d);

    public void RequireDirected(string what)
    {
        if (!Directed) throw PluginKit.Fail(Messages.T("structures.graph.needs_directed", what, Kind), ErrorKind.Type);
    }
}

internal static class StructureCast
{
    public static T Val<T>(RuntimeValue self) where T : ObjectVal => (T)self;
}
