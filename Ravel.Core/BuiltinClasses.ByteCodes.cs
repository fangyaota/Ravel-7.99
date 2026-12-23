namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{
    internal static Func<string, ByteCodesVal>? ByteCodesParser;

    private static RuntimeValue ByteCodesCtor(RuntimeValue arg)
    {
        var text = TextArg(arg, "ByteCodes");
        if (ByteCodesParser is not { } parser)
            throw new RuntimeException(Messages.T("runtime.bytecodes.parse_error", "parser unavailable"), ErrorKind.Value);
        try
        {
            return parser(text);
        }
        catch (SyntaxException e)
        {
            throw new RuntimeException(Messages.T("runtime.bytecodes.parse_error", e.Message), ErrorKind.Value);
        }
    }
}
