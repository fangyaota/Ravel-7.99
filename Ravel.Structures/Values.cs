namespace Ravel.Runtime;

using Ravel.Runtime.Values;

// 七个结构(队列 / 栈 / 双端队列 / 堆 / 有序集合 / 有序字典 / 图)的值类型。
//
// 原来是七个各自独立的文件(QueueVal.cs、StackVal.cs、DequeVal.cs …),每个都以同样的三行开头:
// 一个集合属性、一行 `base(PluginKit.ClassOf("X"), members ?? new Scope())`、一行被
// `PluginKit.Guard` 包着的 `ToString`。抄七遍的不是"省几行"的问题,而是**打印一旦抛异常
// 整个解释器就没了**,所以那层守卫一个都不能漏 —— 漏一个就是一个只在打印大对象时才炸的坑,
// 而且不写用例撞不上。并到这儿之后守卫只写一次(在 `StructureVal.ToString` 里),
// 各类型只负责自己那点"长相"(`Render`)和自己的算法。
//
// **故意不做成 `StructureVal<T>` 一个泛型类型**:`PluginKit.ClassOf("Deque")` 要的是
// **每个类各自的对象**,Ravel 那边 `is DequeVal` 这类判定也依赖具体的 CLR 类型 ——
// 合成一个泛型就只剩"一个类",Queue 和 Stack 会变成同一种东西(Ravel 侧的类型树也就塌了)。

/// <summary>
/// 七个结构值类型的共同底座:统一 <see cref="Kind"/>、统一带守卫的 <see cref="ToString"/>。
/// </summary>
public abstract record StructureVal : ObjectVal
{
    protected StructureVal(ClassVal? classType, Scope? scope) : base(classType, scope) { }

    /// <summary>固化过(<c>!结构</c>)的副本:不能再改,见 <c>StructureFreeze</c>。</summary>
    public bool Const { get; init; }

    /// <summary>打印 / 报错文案里用的那个名字。图有三种(<c>Graph</c> / <c>Digraph</c> / <c>Weighted</c>),所以是虚的。</summary>
    public abstract string Kind { get; }

    // 守卫只写这一次。为什么非要包:ToString 里会去比较键、取元素(`string.Join` 会调每个元素的
    // ToString),而键的排序是用户代码定义的 —— 用户代码一抛,异常就从"打印"这条最不起眼的路上
    // 冒出来。`PluginKit.Guard` 把它折成一句错误文案,不往上抛。
    //
    // **必须是 `sealed`**:record 会给自己合成一个 `ToString`(打印成 `QueueVal { Items = ... }`),
    // 只有当基类这个 `ToString` 是 sealed 时,派生 record 才**不再合成** —— 于是七个结构都走这一条路、
    // 各印各的 `Render`。要是去掉 sealed,七种结构的打印会全变成 CLR 的字段转储。
    // 固化过的在前面带一个 `!`(和 list / set / dict 同一条规矩):
    // `!Queue [1 2]` 既能印又能原样造回来。
    public sealed override string ToString()
        => PluginKit.Guard(() => (Const ? "!" : "") + Render());

    /// <summary>这个类型打印出来的那一行(**不含**守卫)。各类型自己的括号/分隔符在这儿定死,输出不许变。</summary>
    protected abstract string Render();
}

/// <summary>
/// "四件套"(<c>IsEmpty</c> / <c>Count</c> / <c>ToList</c> / <c>Clear</c>)向值要的东西。
/// 只列出那四件需要的三样:多少、清空、按枚举次序拍一张。
///
/// 为什么用接口而不是往 <see cref="StructureVal"/> 上挂抽象成员:有序字典和图**用不上 ToList**
/// (字典的"列表"是键还是键值对?图已经有 <c>Vertices</c>),挂成抽象的就得给它们凭空编一个语义。
/// 接口能让"有就有、没有就别实现",而且**显式实现**,不往公开的 record 上添公开成员。
/// </summary>
internal interface IStructureItems
{
    int Count { get; }

    void Clear();

    /// <summary>按这个结构自己的枚举次序拍一张快照(堆是"一个个弹出来的次序")。</summary>
    IEnumerable<RuntimeValue> Snapshot();
}

/// <summary>FIFO 队列(值)。</summary>
public record QueueVal : StructureVal, IStructureItems
{
    public Queue<RuntimeValue> Items { get; init; }

    public QueueVal(IEnumerable<RuntimeValue> items, Scope? members = null)
        : base(PluginKit.ClassOf("Queue"), members ?? new Scope())
        => Items = new Queue<RuntimeValue>(items);

    public override string Kind => "Queue";

    int IStructureItems.Count => Items.Count;

    void IStructureItems.Clear() => Items.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot() => Items;

    protected override string Render() => "Queue [" + string.Join(" ", Items) + "]";
}

/// <summary>LIFO 栈(值)。枚举次序是**顶在前** —— 打印和 <c>ToList</c> 都靠它。</summary>
public record StackVal : StructureVal, IStructureItems
{
    public Stack<RuntimeValue> Items { get; init; }

    public StackVal(IEnumerable<RuntimeValue> items, Scope? members = null)
        : base(PluginKit.ClassOf("Stack"), members ?? new Scope())
        => Items = new Stack<RuntimeValue>(items);

    public override string Kind => "Stack";

    int IStructureItems.Count => Items.Count;

    void IStructureItems.Clear() => Items.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot() => Items;

    protected override string Render() => "Stack [" + string.Join(" ", Items) + "]";
}

/// <summary>双端队列(值)。</summary>
public record DequeVal : StructureVal, IStructureItems
{
    public LinkedList<RuntimeValue> Items { get; init; }

    public DequeVal(IEnumerable<RuntimeValue> items, Scope? members = null)
        : base(PluginKit.ClassOf("Deque"), members ?? new Scope())
        => Items = new LinkedList<RuntimeValue>(items);

    public override string Kind => "Deque";

    int IStructureItems.Count => Items.Count;

    void IStructureItems.Clear() => Items.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot() => Items;

    protected override string Render() => "Deque [" + string.Join(" ", Items) + "]";
}

/// <summary>
/// 二叉堆(值)。元素就躺在 <see cref="Items"/> 里按堆的阵列摆放,**枚举次序是阵列次序,不是弹出的次序** ——
/// 所以 <c>ToList</c> 走的是 <see cref="IStructureItems.Snapshot"/> 里那条"复制一份再一个个弹"的路
/// (弹一个修一次堆,弹完就是有序的)。
/// </summary>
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
        // 复制一份再弹:动的是副本,原堆一个不多一个不少地留着(这条是 `ToList` 的语义)。
        var copy = new HeapVal(Max) { Items = [.. Items] };
        while (copy.Items.Count > 0) yield return copy.Pop();
    }

    protected override string Render() => (Max ? "MaxHeap [" : "Heap [") + string.Join(" ", Items) + "]";

    // `Max` 决定谁算"更小" —— 大顶堆把比较翻过来,底下的上浮/下沉就一套代码。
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
        if (Items.Count == 0) throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Heap.Pop", "堆"), ErrorKind.Index);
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
        => Items.Count > 0 ? Items[0] : throw PluginKit.Fail(Messages.T("runtime.sequence.sequence_empty", "Heap.Peek", "堆"), ErrorKind.Index);
}

/// <summary>始终有序的集合(值)。</summary>
public record SortedSetVal : StructureVal, IStructureItems
{
    public SortedSet<RuntimeValue> Elements { get; init; }

    public SortedSetVal(SortedSet<RuntimeValue> elements, Scope? members = null)
        : base(PluginKit.ClassOf("SortedSet"), members ?? new Scope())
        => Elements = elements;

    public override string Kind => "SortedSet";

    int IStructureItems.Count => Elements.Count;

    void IStructureItems.Clear() => Elements.Clear();

    IEnumerable<RuntimeValue> IStructureItems.Snapshot() => Elements;

    protected override string Render() => "SortedSet {" + string.Join(" ", Elements) + "}";
}

/// <summary>
/// 始终有序的字典(值)。**没有四件套里的 ToList**:字典的"列表"该是键还是键值对,是个
/// 没人定过的语义(而且 <c>Keys</c> / <c>Values</c> 已经在),所以它不实现 <see cref="IStructureItems"/>,
/// <c>Count</c> / <c>IsEmpty</c> / <c>Clear</c> 留在自己的 Class 里。
/// </summary>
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

/// <summary>
/// 图 / 有向图 / 加权图的值。三者共用这一个值类型,<see cref="Kind"/> 是造它时给的那个名字
/// ("Graph" / "Digraph" / "Weighted")—— 报错文案、<c>ClassOf</c> 挑类、打印的第一段全用它。
///
/// 它也不实现 <see cref="IStructureItems"/>:图的"列表"就是顶点表,而那个已经有 <c>Vertices</c> 了,
/// 再加一个 <c>ToList</c> 只会让同一个东西有两个名字。<c>Count</c> / <c>Clear</c> 留在 GraphMethods 里
/// (三种图已经共用那一份了,本来就没有重复可消)。
/// </summary>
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

    // ── 长相 ──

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

    // ── 顶点 ──

    public bool Has(RuntimeValue v) => Adj.ContainsKey(v);

    public RuntimeValue Need(RuntimeValue v, string what)
    {
        var k = PluginKit.Key(v, what + " 的顶点");
        return Has(k) ? k : throw PluginKit.Fail(Messages.T("structures.graph.no_vertex", what, k), ErrorKind.Key);
    }

    public RuntimeValue AddVertex(RuntimeValue v)
    {
        var k = PluginKit.Key(v, $"{Kind}.AddVertex 的顶点");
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

    // ── 边 ──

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
        var seen = new Dictionary<RuntimeValue, int>();     // 顶点 → 它在 Order 里的位置
        for (var i = 0; i < Order.Count; i++) seen[Order[i]] = i;

        var edges = new List<(RuntimeValue, RuntimeValue, double)>();
        foreach (var from in Order)
            foreach (var e in Out(from))
            {
                if (!Directed && seen[from] > seen[e.To]) continue;   // 反着那条已经出过了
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

/// <summary>
/// 七个 Class 里那七份 <c>private static XxxVal Val(RuntimeValue self) =&gt; (XxxVal)self;</c> 的公共落点。
/// </summary>
/// <remarks>
/// 抄七遍的问题不是行数,而是"七处必须是同一句强转"这件事本身没有守卫 —— 哪天想把"拿错类型"
/// 从 <c>InvalidCastException</c>(一句 C# 的英文栈)换成一句 Ravel 的话,得同时改七个文件,
/// 漏一个就是一个只在传错类型时才现形的角落。收成一处之后,那个决定只做一次。
///
/// **语义保持裸强转**:不换成 TryCast、不吞错。正常路径永远传得对(Ravel 那边成员表按类分,
/// `Queue` 的方法拿不到 `Stack` 的值),传错只可能是 C# 侧写错了 —— 那时候让栈冒出来比猜有用。
/// </remarks>
internal static class StructureCast
{
    public static T Val<T>(RuntimeValue self) where T : ObjectVal => (T)self;
}
