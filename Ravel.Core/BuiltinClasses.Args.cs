namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{

    internal static RuntimeException BadArg(string what, string expect, object actual)
        => new(Messages.T("runtime.call.needs_argument_type", what, expect, actual), ErrorKind.Argument);

    internal static T Arg<T>(RuntimeValue v, string what) where T : RuntimeValue
        => v as T ?? throw BadArg(what, TypeName(typeof(T)), v.Type);

    internal static T Arg<T>(RuntimeValue v, string what, string expect) where T : RuntimeValue
        => v as T ?? throw BadArg(what, expect, v.Type);

    internal static string TypeName(Type t) => Messages.T("runtime.what.type_" + ArgNames.Of(t));

    internal static T Operand<T>(RuntimeValue v, string op) where T : RuntimeValue
        => v as T ?? throw new RuntimeException(Messages.T("runtime.operator.unsupported_operand", op, v.Type), ErrorKind.Type);

    private static string? Text(RuntimeValue v) => v switch
    {
        StringVal s => s.Value,
        CharVal c => c.Value.ToString(),
        _ => null,
    };

    internal static string TextArg(RuntimeValue a, string what)
        => Text(a) ?? throw BadArg(what + " ", Messages.T("runtime.what.text_argument"), a.Type);

    internal static string AsText(RuntimeValue v, string op)
        => Text(v) ?? throw new RuntimeException(Messages.T("runtime.operator.unsupported_operand", op, v.Type), ErrorKind.Type);

    internal static Type NetType(RuntimeValue a, string what) => a switch
    {
        DotNetTypeVal t => t.DotNetType,
        DotNetVal { Value: Type ty } => ty,
        _ => throw new RuntimeException(Messages.T("runtime.what.net_type_needs", what, a.Type), ErrorKind.Argument),
    };

    internal static FunctionVal AsFunction(RuntimeValue v, string what)
        => v as FunctionVal ?? throw new RuntimeException(Messages.T("runtime.function.only_for_functions", what, v.Type), ErrorKind.Type);
}
