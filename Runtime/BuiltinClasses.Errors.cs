namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{

    internal sealed class ErrorClassDef(ErrorKind kind, string name)
    {
        internal ErrorKind Kind { get; } = kind;

        internal string Name { get; } = name;

        internal ClassVal Type { get; set; } = null!;
    }

    internal static readonly ErrorClassDef[] ErrorClasses =
    [
        new(ErrorKind.Type, "TypeError"),
        new(ErrorKind.Name, "NameError"),
        new(ErrorKind.Attribute, "AttributeError"),
        new(ErrorKind.Index, "IndexError"),
        new(ErrorKind.Key, "KeyError"),
        new(ErrorKind.ZeroDivision, "ZeroDivisionError"),
        new(ErrorKind.Assert, "AssertionError"),
        new(ErrorKind.Access, "AccessError"),
        new(ErrorKind.Argument, "ArgumentError"),
        new(ErrorKind.Value, "ValueError"),
        new(ErrorKind.Io, "IoError"),
        new(ErrorKind.Regex, "RegexError"),
    ];

    internal static ClassVal ErrorClass(ErrorKind kind)
    {
        foreach (var e in ErrorClasses)
            if (e.Kind == kind) return e.Type;

        return Exception;
    }

    internal static ObjectVal NewException(string message, ErrorKind kind = ErrorKind.Error)
    {
        var type = ErrorClass(kind);
        var obj = new ObjectVal(type, null);
        var scope = obj.Scope;
        if (type.ClassBody is { } body) scope.Reparent(body.CaptureScope);
        scope.Define(ObjectVal.ThisMember, obj);
        scope.Define(MessageMember, new StringVal(message));
        return obj;
    }
}
