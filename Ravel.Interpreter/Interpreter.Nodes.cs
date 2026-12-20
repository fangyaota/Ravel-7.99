namespace Ravel.Runtime;

public partial class Interpreter
{
    private static ObjectVal AsClass(RuntimeValue v, string what)
        => v as ObjectVal is { IsClass: true } cls
            ? cls
            : throw new RuntimeException(Messages.T("runtime.class.type_annotation_not_type", what, v.Type), ErrorKind.Type);

    private static void CheckSlot(Variable v, string name)
    {
        if (!v.HasAttr(Attr.By))
            throw new RuntimeException(Messages.T("runtime.eval.by_target_not_property", name), ErrorKind.Type);
    }

    private static Variable DefineSlot(Scope scope, string name, RuntimeValue value)
    {
        var v = scope.DefineOrReplace(name, value);
        v.SetAttr(Attr.By);
        return v;
    }
}
