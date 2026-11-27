namespace Ravel.Runtime;

/// <summary>
/// 队列 / 栈 / 双端队列 / 有序集合 / 堆这五个结构**共用的四件套**:
/// <c>IsEmpty</c> / <c>Count</c> / <c>ToList</c> / <c>Clear</c>。
///
/// 为什么抽出来:这十六个成员原来是五份一模一样的东西(每份都只是"数一数 / 清空 / 拍成列表"),
/// 唯一的差别是取哪个属性 —— <c>Items</c> 还是 <c>Elements</c>,以及集合类型是
/// <c>Queue&lt;T&gt;</c> / <c>Stack&lt;T&gt;</c> / <c>LinkedList&lt;T&gt;</c> / <c>SortedSet&lt;T&gt;</c> / <c>List&lt;T&gt;</c>。
/// 抄五遍的代价不是行数,是**行为漂移**:真有哪次给 <c>Count</c> 加个约束(比如空的时候抛而不是回 0),
/// 得同时记着五个文件。
///
/// 值与类怎么分工:<see cref="StructureOps"/> 只管"四件套的形",值自己实现
/// <see cref="IStructureItems"/>(多少 / 清空 / 快照)那三格。这样这边一句具体的集合类型都不用提,
/// 也就不用管 <c>Queue&lt;T&gt;</c> 只实现了 <c>IReadOnlyCollection&lt;T&gt;</c>、没有 <c>ICollection&lt;T&gt;</c>
/// 这回事(硬套 <c>ICollection&lt;T&gt;</c> 编译就过不去)。
///
/// **有序字典与图故意不继承它**:它们没有 <c>ToList</c> 的现成语义(字典的"列表"是键还是键值对?
/// 图的顶点表已经有 <c>Vertices</c> 了),凭空加一个就是新增公开成员、而不是消除重复 ——
/// 那两家的 <c>Count</c> / <c>IsEmpty</c> / <c>Clear</c> 留在各自的 Class 里,本来也只有一份
/// (图那三种共用 GraphMethods,没有重复可消)。
///
/// 副作用(已知并接受):四件套在 <see cref="MemberSet.Names"/> 里排到派生类自己声明的成员**之后**
/// (那是"本类声明顺序接上基类"的次序),所以这五个类的 <c>Fields()</c> 里四个成员会挪到末尾。
/// </summary>
internal abstract class StructureOps
{
    // 固化与只读槽:五个结构共用(有序字典和图各自挂,它们不走这条基类)。
    [ClassProperty("IsConst", ReadOnly = true)]
    public static RuntimeValue IsConstMember(RuntimeValue self) => new BoolVal(StructureFreeze.IsConst(self));

    [ClassMethod("!")]
    public static RuntimeValue Freeze(RuntimeValue self) => StructureFreeze.Bang(self);

    [ClassMethod("IsEmpty")]
    public static RuntimeValue IsEmpty(RuntimeValue self) => new BoolVal(Items(self).Count == 0);

    [ClassMethod("Count")]
    public static RuntimeValue Count(RuntimeValue self) => IntVal.Of(Items(self).Count);

    [ClassMethod("ToList")]
    public static RuntimeValue ToList(RuntimeValue self) => new ListVal([.. Items(self).Snapshot()]);

    [ClassMethod("Clear")]
    public static RuntimeValue Clear(RuntimeValue self)
    {
        StructureFreeze.NeedMutable(self, "Clear");
        Items(self).Clear();
        return VoidVal.Instance;
    }

    // 取那三格。**改过一次行为**:原来五处都是裸强转 `(QueueVal)self`,拿错类型抛的是
    // InvalidCastException(一句 C# 的英文栈,用户看不懂);现在折成一句 Ravel 的报错。
    // 正常路径走不到这儿(Ravel 那边成员表是按类分的,`Queue` 的方法拿不到 `Stack` 的值),
    // 只有 C# 侧自己传错才会 —— 真到那一步,给句人话比给个栈有用。
    private static IStructureItems Items(RuntimeValue self)
        => self as IStructureItems
           ?? throw PluginKit.Fail(Messages.T("structures.ops.no_items", self.GetType().Name), ErrorKind.Type);
}
