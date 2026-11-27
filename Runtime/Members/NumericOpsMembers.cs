namespace Ravel.Runtime;

using Ravel.Runtime.Values;

/// <summary>
/// <see cref="RealVal"/> / <see cref="FractionVal"/> / <see cref="BigIntVal"/> /
/// <see cref="BigFractionVal"/> 四种数值类**共用的比较类运算符**（<c>== != &lt; &gt; &lt;= &gt;=</c>）。
///
/// 为什么单拎一个基类：这六个运算符原本在四个 Members 类里一字不差地各抄了一份（24 段同样的
/// 函数体，全走 <see cref="BuiltinClasses.CompareNumeric"/>），连
/// <c>BuiltinClasses.Operators.cs</c> 的整数那条表里还有第 5 份。抄五遍的坏处不是省几行，而是
/// **改一处忘四处**：比较口径（比如以后要区分 NaN 的排序）只要动一个地方就必须五处同时动。
///
/// 走 C# 基类链是仓库既有的做法（见 <c>Ravel.Structures/GraphClass.cs</c> 的
/// <c>GraphMethods</c> → <c>GraphClass</c>）：<see cref="MemberSet.Scan"/> 本来就沿
/// <c>BaseType</c> 逐层扫，派生类的成员集合里自然就有基类这一份。
///
/// **两条红线，写在这儿免得后来人顺手加东西：**
/// <list type="number">
/// <item>这里**绝不能**出现 <c>[ClassCtor]</c>。<see cref="MemberSet.Scan"/> 里那句
/// <c>set.Ctor ??= …</c> 会沿基类继承，四个数值类就会**白捡同一个强转构造函数** ——
/// 而它们的构造各自不同（<c>CastToFloat</c> / <c>CastToFraction</c> / <c>CastToBigInt</c> /
/// <c>CastToBigFraction</c>），共用一个就是让 <c>Real(1/2)</c> 变成别的东西。
/// 各自的 <c>[ClassCtor]</c> 一概留在派生类里。</item>
/// <item>这个集合是**四个数值类共有的**，因此只许放"对所有数值都有意义"的符号。别把
/// <c>:</c> / <c>===</c> / <c>-&gt;</c> 挪进来：那几个钉在
/// <see cref="ObjectOperatorMembers"/> 上，配合 <see cref="ObjectMembers.Any"/> 的兜底，
/// 会变成对所有值可见，语义就散了。</item>
/// </list>
///
/// 副作用（已知并接受）：成员在 <see cref="IMemberSet.Names"/> 里会排到派生类**之后**
/// （<see cref="MemberSet.Names"/> 是本类声明顺序接上基类那一段），于是这四个类的
/// <c>Fields()</c> 输出里，六个比较运算符会挪到末尾。
/// </summary>
internal abstract class NumericOpsMembers
{
    // 六个比较运算符的**唯一实现**：派生类的一份、以及 Operators 表里整数那份，都指到这儿。

    // 前缀取负 / 取正:四个数值类共用一份(整数的在 `IntegerMembers` 里另有一份,
    // 两个都指向 `BuiltinClasses.Negate`,没有第二套语义)。
    [ClassMethod("`-")]
    internal static RuntimeValue Negate(RuntimeValue self) => BuiltinClasses.Negate(self);

    [ClassMethod("`+")]
    internal static RuntimeValue Positive(RuntimeValue self) => self;

    [ClassOp("==")]
    internal static RuntimeValue Equal(RuntimeValue a, RuntimeValue b)
        => new BoolVal(BuiltinClasses.CompareNumeric(a, b, "==") == 0);

    [ClassOp("!=")]
    internal static RuntimeValue NotEqual(RuntimeValue a, RuntimeValue b)
        => new BoolVal(BuiltinClasses.CompareNumeric(a, b, "!=") != 0);

    [ClassOp("<")]
    internal static RuntimeValue Less(RuntimeValue a, RuntimeValue b)
        => new BoolVal(BuiltinClasses.CompareNumeric(a, b, "<") < 0);

    [ClassOp(">")]
    internal static RuntimeValue Greater(RuntimeValue a, RuntimeValue b)
        => new BoolVal(BuiltinClasses.CompareNumeric(a, b, ">") > 0);

    [ClassOp("<=")]
    internal static RuntimeValue LessOrEqual(RuntimeValue a, RuntimeValue b)
        => new BoolVal(BuiltinClasses.CompareNumeric(a, b, "<=") <= 0);

    [ClassOp(">=")]
    internal static RuntimeValue GreaterOrEqual(RuntimeValue a, RuntimeValue b)
        => new BoolVal(BuiltinClasses.CompareNumeric(a, b, ">=") >= 0);
}
