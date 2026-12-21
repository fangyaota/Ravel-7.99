namespace Ravel.Runtime;

public record PairVal : RuntimeValue
{
    public RuntimeValue Key { get; init; }

    public RuntimeValue Value { get; init; }

    public PairVal(RuntimeValue key, RuntimeValue value)
    {
        Key = key;
        Value = value;
    }

    public override ObjectVal Type => BuiltinClasses.Pair;

    public override string ToString() => ShowDepth.Guard(() => Cell(Key) + " -> " + Value);

    private static string Cell(RuntimeValue v) => v is PairVal p ? "(" + p + ")" : v.ToString();

    public virtual bool Equals(PairVal? other)
        => other is not null
           && BuiltinClasses.StrictSame(Key, other.Key)
           && BuiltinClasses.StrictSame(Value, other.Value);

    [ThreadStatic] private static int _hashDepth;

    public override int GetHashCode()
    {
        if (_hashDepth > 64) return 0;
        _hashDepth++;
        try
        {
            return HashCode.Combine(Key, Value);
        }
        finally
        {
            _hashDepth--;
        }
    }
}
