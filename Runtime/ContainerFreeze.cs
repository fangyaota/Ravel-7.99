namespace Ravel.Runtime;

/// <summary>
/// 容器固化。<c>!容器</c> 交回一个不可再改的副本,<c>!已固化的容器</c> 交回它自己。
///
/// **副本是浅的**:只固化这一层,里面装着的东西原样带过去(要连里面一起固化,
/// 那是另一个语义 —— 得连键的身份都换掉,`d.At 原键` 就再也对不上了)。
///
/// **比较不参与**:固化出来的副本是另一个对象,而容器的 <c>==</c> 本来就按身份算,
/// 于是"固化的"与"未固化的"比较**永远为 false**,和没固化时一个样。
/// 固化只说一件事:这个容器不许再改了。
/// </summary>
internal static class ContainerFreeze
{
    /// <summary>这个容器固化过没有。非容器一律 false。</summary>
    public static bool IsConst(RuntimeValue value) => value switch
    {
        ListVal { Const: true } or SetVal { Const: true } or DictVal { Const: true } => true,
        _ => false,
    };

    /// <summary><c>!容器</c>:未固化的拷一份固化的,已固化的原样交回(所以 <c>!!c == !c</c>)。</summary>
    public static RuntimeValue Bang(RuntimeValue self)
        => IsConst(self) ? self : Copy(self);

    private static RuntimeValue Copy(RuntimeValue value) => value switch
    {
        ListVal l => new ListVal([.. l.Elements]) { Const = true },
        SetVal s => new SetVal(s.Elements) { Const = true },
        DictVal d => new DictVal(d.Entries) { Const = true },
        _ => value,
    };

    /// <summary>动容器之前先问一句:固化过的当场拒绝。</summary>
    public static void NeedMutable(RuntimeValue self, string what)
    {
        if (IsConst(self))
            throw new RuntimeException(Messages.T("runtime.container.frozen", what), ErrorKind.Access);
    }
}
