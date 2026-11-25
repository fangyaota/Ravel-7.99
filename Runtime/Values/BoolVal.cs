namespace Ravel.Runtime;

public record BoolVal : FunctionVal
{
    public bool Value { get; init; }

    public BoolVal(bool value) : base(null!, (_, _) => FunctionVal.PlaceholderBody("BoolVal"))
    {
        // 基类把 ClassType 填成了 `Function`(那是给普通函数用的),bool 的元类是 `Bool` ——
        // **必须显式覆盖**,`??=` 在这里不管用(ClassType 已经不是 null 了)。
        ClassType = BuiltinClasses.Bool;
        Value = value;
    }

    public override ObjectVal Type => ClassType ??= BuiltinClasses.Bool;

    // 成员表走基类那张 `ConditionalWeakTable`(见 `RuntimeValue.ValueMemberTable`),
    // 不再自己攒一个字段:自己攒等于给 record 多一份"读没读过成员"的状态,
    // 和 `IntVal` 那边就成了两套缓存(踩过:池子里的值读过成员就开始不等于自己)。
    // 要的是只读的那张(值类型的成员表都是只读的);**不能写成 `=> MemberScope`** ——
    // 基类 `ObjectVal.MemberScope` 正是 `=> Scope`,那样会绕回来。
    public override Scope Scope => ValueMemberTable(this);

    public virtual bool Equals(BoolVal? other) => other is not null && Value == other.Value;

    public override int GetHashCode() => Value.GetHashCode();

    public override string ToString() => Value.ToString().ToLower();
}
