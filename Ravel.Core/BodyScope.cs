namespace Ravel.Runtime;

internal sealed class BodyScope(Scope lexical, Scope instance, ClassVal? owner = null) : Scope(lexical)
{
    internal Scope Instance => instance;
    internal ClassVal? Owner => owner;

    internal override Scope? InstanceScope => instance;

    protected override Variable? LookupHere(string name)
        => instance.OwnField(name) ?? base.LookupHere(name);

    public override Variable? LookupField(string name)
        => instance.LookupField(name) ?? base.LookupField(name);

    public override Variable Define(string name, RuntimeValue initialValue, DefineSite site = default)
    {
        var v = instance.Define(name, initialValue, site);
        v.DeclaredClass ??= owner;
        return v;
    }

    public override Variable DefineOrReplace(string name, RuntimeValue initialValue)
    {
        var v = instance.DefineOrReplace(name, initialValue);
        v.DeclaredClass ??= owner;
        return v;
    }
}
