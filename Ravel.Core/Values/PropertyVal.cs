namespace Ravel.Runtime;

public record PropertyVal : RuntimeValue
{
    public FunctionVal Getter { get; init; }
    public FunctionVal Setter { get; init; }

    public Variable? Var { get; init; }

    public override ObjectVal Type => BuiltinClasses.Property;

    public PropertyVal(FunctionVal getter, FunctionVal setter, Variable? var = null, Scope? members = null)
    {
        Getter = getter;
        Setter = setter;
        Var = var;
    }

    public override string ToString() => "<property>";
}
