namespace Ravel.Runtime;

internal sealed class SameComparer : IEqualityComparer<RuntimeValue>
{
    internal static readonly SameComparer Instance = new();

    public bool Equals(RuntimeValue? a, RuntimeValue? b)
        => a is not null && b is not null && BuiltinClasses.StrictSame(a, b);

    public int GetHashCode(RuntimeValue v)
        => v.IsFrozen
            ? v.FrozenHash(0)
            : v.Type is not ClassVal { IsValueLike: true }
                ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v)
                : v.GetHashCode();
}
