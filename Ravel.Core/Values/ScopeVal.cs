namespace Ravel.Runtime;

public record ScopeVal : RuntimeValue
{
    public Scope Inner { get; init; }

    public override ObjectVal Type => BuiltinClasses.ScopeType;

    public ScopeVal(Scope inner, Scope? members = null)
        => Inner = inner;

    public override string ToString() => "<scope>";
}
