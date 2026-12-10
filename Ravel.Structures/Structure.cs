namespace Ravel.Runtime;

internal static class Structure
{
    public static List<RuntimeValue> Seed(RuntimeValue arg, string what) => arg switch
    {
        VoidVal => [],
        _ => PluginKit.Elements(arg, Messages.T("structure.ctor_arg", what)),
    };

    private static readonly IComparer<RuntimeValue> Order = Comparer<RuntimeValue>.Create(
        (a, b) => PluginKit.Compare(a, b));

    public static SortedDictionary<RuntimeValue, RuntimeValue> NewSortedDict() => new(Order);

    public static SortedSet<RuntimeValue> NewSortedSet() => new(Order);
}
