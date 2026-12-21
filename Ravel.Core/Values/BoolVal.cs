namespace Ravel.Runtime;

public record BoolVal : FunctionVal
{
    public static readonly BoolVal True = new(true);
    public static readonly BoolVal False = new(false);

    public bool Value { get; init; }

    public static BoolVal Of(bool value) => value ? True : False;

    public BoolVal(bool value) : base(null!, (_, _) => FunctionVal.PlaceholderBody("BoolVal"))
    {

        ClassType = BuiltinClasses.Bool;
        Value = value;
    }

    public override ObjectVal Type => ClassType ??= BuiltinClasses.Bool;

    public override Scope Scope => ValueMemberTable(this);

    public virtual bool Equals(BoolVal? other) => other is not null && Value == other.Value;

    public override int GetHashCode() => Value.GetHashCode();

    public override string ToString() => Value.ToString().ToLower();
}
