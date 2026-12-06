namespace Ravel.Runtime;

public sealed record PartialBool : FunctionVal
{
    public bool Value { get; init; }
    public BlockVal Then { get; init; }

    public PartialBool(bool value, BlockVal then)
        : base(null!, (_, _) => FunctionVal.PlaceholderBody("PartialBool"))
    {
        Value = value;
        Then = then;

    }

    public override string ToString() => base.ToString();
}
