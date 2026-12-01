namespace Ravel.Runtime;

internal sealed class BodyScope(Scope lexical, Scope instance) : Scope(lexical)
{
    internal Scope Instance => instance;

    internal override Scope? InstanceScope => instance;

    protected override Variable? LookupHere(string name)
        => instance.OwnField(name) ?? base.LookupHere(name);

    // 成员的**另一半**在类型上(C# 那份 `MemberSet`:运算符、`ToString`、`init` …),
    // 那些槽不在 `OwnField` 里。`with` 把块跑在实例表上时,这一层就是那张表,
    // 所以这里得把成员链也接上,不然块里按名字取运算符/类型成员会差一格。
    public override Variable? LookupField(string name)
        => instance.LookupField(name) ?? base.LookupField(name);

    public override Variable Define(string name, RuntimeValue initialValue, Statement? site = null)
        => instance.Define(name, initialValue, site);

    public override Variable DefineOrReplace(string name, RuntimeValue initialValue)
        => instance.DefineOrReplace(name, initialValue);
}
