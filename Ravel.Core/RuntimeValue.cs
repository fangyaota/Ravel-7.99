using System.Runtime.CompilerServices;
using Ravel.Runtime.Values;

namespace Ravel.Runtime;

public abstract record RuntimeValue
{
    public abstract ObjectVal Type { get; }

    internal string KindName => this is ModuleVal m
        ? Messages.T("runtime.value.module_label", m.Label)
        : Messages.T("runtime.value.type_label", Type.DisplayName);

    public bool IsClosure => this is FunctionVal and not (BoolVal or ClassVal);

    public virtual Scope MemberScope => ValueMemberTable(this);

    private static readonly ConditionalWeakTable<RuntimeValue, Scope> ValueTables = new();
    private static readonly ConditionalWeakTable<ClassVal, Scope> TypeTables = new();

    internal static Scope ValueMemberTable(RuntimeValue v)
        => v is ObjectVal and not BoolVal || v.Type is not ClassVal type
            ? ValueTables.GetValue(v, static x => new ValueTable(x))
            : TypeTables.GetValue(type, static t => new TypeTable(t));

    public virtual bool HasOwnMembers => false;

    internal virtual bool IsFrozen => false;

    internal virtual bool FrozenEquals(RuntimeValue other, int depth) => ReferenceEquals(this, other);

    internal virtual int FrozenHash(int depth) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    internal virtual string DisplayName => Type.DisplayName;
}

public enum ErrorKind
{
    Error,
    Type,
    Name,
    Attribute,
    Index,
    Key,
    ZeroDivision,
    Assert,
    Access,
    Argument,
    Value,
    Io,
    Regex,
}

public class RuntimeException(string message, ErrorKind kind = ErrorKind.Error) : Exception(message)
{
    public ErrorKind Kind { get; } = kind;

    public string? File { get; internal set; }
    public int Line { get; internal set; }
    public int Column { get; internal set; }

    public IReadOnlyList<string> Trace { get; internal set; } = [];

    internal bool Located => Line != 0;

    internal bool Escalated { get; set; }
}

public sealed class TypeMismatchException(string message) : RuntimeException(message, ErrorKind.Type);

public class ExitException(string message) : Exception(message);

public sealed record SourceSpot(string? File, int Line, int Column);

public sealed class SyntaxException(string message, SourceSpot spot) : Exception(message)
{
    public SourceSpot Spot { get; } = spot;
}
