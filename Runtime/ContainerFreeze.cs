namespace Ravel.Runtime;

internal static class ContainerFreeze
{

    public static bool IsConst(RuntimeValue value) => value switch
    {
        ListVal { Const: true } or SetVal { Const: true } or DictVal { Const: true } => true,
        _ => false,
    };

    public static RuntimeValue Bang(RuntimeValue self)
        => IsConst(self) ? self : Copy(self);

    private static RuntimeValue Copy(RuntimeValue value) => value switch
    {
        ListVal l => new ListVal([.. l.Elements]) { Const = true },
        SetVal s => new SetVal(s.Elements) { Const = true },
        DictVal d => new DictVal(d.Entries) { Const = true },
        _ => value,
    };

    public static void NeedMutable(RuntimeValue self, string what)
    {
        if (IsConst(self))
            throw new RuntimeException(Messages.T("runtime.container.frozen", what), ErrorKind.Access);
    }
}
