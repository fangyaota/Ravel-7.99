namespace Ravel;

public static class OperatorSymbols
{
    public static readonly HashSet<string> All =
        ["+", "-", "*", "/", "%", "**", "==", "!=", "===", "!==", "<", ">", "<=", ">=", "&", "|", "^",
         "<<", ">>", "<<<", ">>>", "->", ":", "is", "isnot", "<:", ":>"];

    public static bool IsSymbol(string name) => All.Contains(name);

    public static readonly HashSet<string> AssignOps =
        ["=", ":=", "+=", "-=", "*=", "**=", "/=", "%="];
}
