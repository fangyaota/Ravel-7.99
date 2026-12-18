namespace Ravel.Runtime;

public abstract record Frame
{
    public Frame? Parent { get; internal set; }

    public AstNode? CallSite { get; internal set; }
    public Scope Scope { get; set; } = null!;
    public RList<RuntimeValue> Results { get; internal set; } = RList<RuntimeValue>.Empty;
    public int Count => Results.Count;
    public RuntimeValue Result(int i) => Results.At(i);
    public RuntimeValue Last => Results.Last;

    public Frame WithResult(RuntimeValue v)
    {
        Results = Results.Add(v);
        return this;
    }
}

public record NodeFrame : Frame
{
    public AstNode Node { get; internal set; }

    internal RuntimeValue? Stash;
    internal BuiltinMethodVal? Builtin;
    internal int Phase;

    public NodeFrame(AstNode node) => Node = node;

    internal NodeFrame Rent(AstNode node, Frame parent)
    {
        Node = node;
        Parent = parent;
        Scope = parent.Scope;
        Results = RList<RuntimeValue>.Empty;
        CallSite = null;
        Stash = null;
        Builtin = null;
        Phase = 0;
        return this;
    }
}

public record BlockExecFrame(BlockExpr Block) : Frame
{
    public int Index { get; internal set; }

    internal BlockExecFrame Advance()
    {
        Index++;
        return this;
    }

}

internal sealed record WhileFrame : Frame
{
    public RuntimeValue Cond = null!;
    public RuntimeValue Action = null!;
    public RuntimeValue LastVal = VoidVal.Instance;
    public int Phase = 2;
}

public record ControlFrame(ControlKind Kind, RList<RuntimeValue> Args, RuntimeValue State) : Frame
{

    public T Arg<T>(int i, string owner) where T : RuntimeValue
    {
        var v = Args.At(i);
        return v as T ?? throw new RuntimeException(
            Messages.T("runtime.what.param_needs", owner, i + 1, BuiltinClasses.TypeName(typeof(T)), v.Type), ErrorKind.Type);
    }
}

internal static class ArgNames
{
    public static string Of(Type t) => t switch
    {
        _ when t == typeof(BlockVal) => "block",
        _ when t == typeof(StringVal) => "string",
        _ when t == typeof(IntVal) => "int",
        _ when t == typeof(RealVal) => "real",
        _ when t == typeof(CharVal) => "char",
        _ when t == typeof(ListVal) => "list",
        _ when t == typeof(DictVal) => "dict",
        _ when t == typeof(ObjectVal) => "object",
        _ when t == typeof(BoolVal) => "bool",
        _ when t == typeof(ClassVal) => "class",
        _ when t == typeof(FunctionVal) => "function",
        _ => "value",
    };
}
