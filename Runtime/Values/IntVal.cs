namespace Ravel.Runtime;

public record IntVal : RuntimeValue
{
    private const int Lo = -128;
    private const int Hi = 4096;

    public virtual bool Equals(IntVal? other) => other is not null && other.Value == Value;

    public override int GetHashCode() => Value;

    private static readonly IntVal[] Pool = Build();

    private static IntVal[] Build()
    {
        var pool = new IntVal[Hi - Lo + 1];
        for (var i = 0; i < pool.Length; i++) pool[i] = new IntVal(Lo + i);
        return pool;
    }

    public int Value { get; private init; }

    private IntVal(int value) => Value = value;

    public static IntVal Of(int value)
        => value >= Lo && value <= Hi ? Pool[value - Lo] : new IntVal(value);

    public override ObjectVal Type => BuiltinClasses.Int;

    public override string ToString() => Value.ToString();
}
