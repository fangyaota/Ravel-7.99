namespace Ravel.Runtime;

internal static class Structure
{
    public static List<RuntimeValue> Seed(RuntimeValue arg, string what) => arg switch
    {
        VoidVal => [],
        _ => PluginKit.Elements(arg, $"{what} 的构造参数"),
    };

    // 这儿原来还有 `Elements` / `Key` 两个纯转发方法（各自只是把参数递给 `PluginKit` 的同名方法）。
    // 全仓零调用 —— 直接调 `PluginKit` 的那三十来处比绕一道清楚，转发层只在 `Seed` 里还剩一处
    // 必要用途（`Seed` 自己要用），所以那一处就地改成直调。
    // `Seed` / `NewSortedDict` / `NewSortedSet` 是构造那七个结构类时要用的，留着。

    private static readonly IComparer<RuntimeValue> Order = Comparer<RuntimeValue>.Create(
        (a, b) => PluginKit.Compare(a, b));    // `Compare` 本来就交 -1/0/1

    public static SortedDictionary<RuntimeValue, RuntimeValue> NewSortedDict() => new(Order);

    public static SortedSet<RuntimeValue> NewSortedSet() => new(Order);
}
