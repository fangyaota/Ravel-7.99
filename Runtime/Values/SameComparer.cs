namespace Ravel.Runtime;

internal sealed class SameComparer : IEqualityComparer<RuntimeValue>
{
    internal static readonly SameComparer Instance = new();

    public bool Equals(RuntimeValue? a, RuntimeValue? b)
        => a is not null && b is not null && BuiltinClasses.StrictSame(a, b);

    public int GetHashCode(RuntimeValue v)
        => v is ObjectVal f && f.IsFrozen

            ? f.FrozenHash(0)
            : v is ObjectVal o && o.Type is not ClassVal { IsValueLike: true }
                ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v)
                : v.GetHashCode();
}
