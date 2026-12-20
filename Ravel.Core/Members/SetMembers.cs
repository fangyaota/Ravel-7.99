namespace Ravel.Runtime;

using System.Linq;
using Ravel.Runtime.Values;

internal sealed class SetMembers : ContainerMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(SetMembers), ObjectMembers.Set);

    [ClassMethod("Contains")]
    private static RuntimeValue Contains(RuntimeValue self, RuntimeValue arg)
        => new BoolVal(((SetVal)self).Elements.Contains(arg));

    [ClassMethod("Add")]
    private static RuntimeValue Add(RuntimeValue self, RuntimeValue arg)
    {
        ContainerFreeze.NeedMutable(self, "set.Add");
        ((SetVal)self).Elements.Add(arg);
        return VoidVal.Instance;
    }

    [ClassMethod("Remove")]
    private static RuntimeValue Remove(RuntimeValue self, RuntimeValue arg)
    {
        ContainerFreeze.NeedMutable(self, "set.Remove");
        ((SetVal)self).Elements.Remove(arg);
        return VoidVal.Instance;
    }

    [ClassMethod("Clear")]
    private static RuntimeValue Clear(RuntimeValue self)
    {
        ContainerFreeze.NeedMutable(self, "set.Clear");
        ((SetVal)self).Elements.Clear();
        return VoidVal.Instance;
    }

    [ClassMethod("Union")]
    private static RuntimeValue Union(RuntimeValue self, RuntimeValue arg)
        => new SetVal([.. ((SetVal)self).Elements, .. BuiltinClasses.ElementsOf(arg, "Union")]);

    [ClassMethod("Intersect")]
    private static RuntimeValue Intersect(RuntimeValue self, RuntimeValue arg)
    {
        var other = BuiltinClasses.ElementsOf(arg, "Intersect").ToHashSet(SameComparer.Instance);
        return new SetVal([.. ((SetVal)self).Elements.Where(other.Contains)]);
    }

    [ClassMethod("Except")]
    private static RuntimeValue Except(RuntimeValue self, RuntimeValue arg)
    {
        var other = BuiltinClasses.ElementsOf(arg, "Except").ToHashSet(SameComparer.Instance);
        return new SetVal([.. ((SetVal)self).Elements.Where(x => !other.Contains(x))]);
    }

    [ClassOp("+")]
    private static RuntimeValue UnionOp(RuntimeValue a, RuntimeValue b) => Union(a, b);

    [ClassOp("-")]
    private static RuntimeValue ExceptOp(RuntimeValue a, RuntimeValue b) => Except(a, b);

    [ClassMethod("IsSubsetOf")]
    private static RuntimeValue IsSubsetOf(RuntimeValue self, RuntimeValue arg)
    {
        var other = BuiltinClasses.ElementsOf(arg, "IsSubsetOf").ToHashSet(SameComparer.Instance);
        return new BoolVal(((SetVal)self).Elements.All(other.Contains));
    }
}
