namespace Ravel.Runtime;

public abstract record Frame
{
    public Frame? Parent { get; internal set; }

    public object? CallSite { get; internal set; }
    public Scope Scope { get; set; } = null!;
    public RList<RuntimeValue> Results { get; internal set; } = RList<RuntimeValue>.Empty;
    public int Count => Results.Count;
    public RuntimeValue Result(int i) => Results.At(i);
    public RuntimeValue Last => Results.Last;

    public virtual Frame WithResult(RuntimeValue v)
    {
        Results = Results.Add(v);
        return this;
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
