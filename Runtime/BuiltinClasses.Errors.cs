namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{
    // 错误族的**唯一一张表**：类名、错误族（`ErrorKind`）、以及那枚类对象都只在这儿列一次。
    // 从前同一份名单在六处各排一遍（建类、挂 parent、进 `AllTypes`、挂类体、注册进模块、
    // `ErrorKind` → 类的分派），加一个错误类型得记住改六处，漏一处就是"类建出来了但
    // `catch` 抓不住"或者"模块里根本没有这个名字"。表里的顺序就是原来那份名单的顺序，
    // 所以 `AllTypes` 的次序（对外可见的类型编号）不变。
    internal sealed class ErrorClassDef(ErrorKind kind, string name)
    {
        internal ErrorKind Kind { get; } = kind;

        internal string Name { get; } = name;

        // 建类那趟才填得上：类对象要等 `New` 走完才存在。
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

    // 只有十二行，线性找一遍就够 —— 这条路是**出错时**才走的，不值当再维护一张索引，
    // 也不用操心索引和表谁先填好。
    internal static ClassVal ErrorClass(ErrorKind kind)
    {
        foreach (var e in ErrorClasses)
            if (e.Kind == kind) return e.Type;

        // `ErrorKind.Error`（以及将来新加的族）一律落 `Exception`：族底就是它，
        // `try (e: Exception)` 照旧能全接。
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
