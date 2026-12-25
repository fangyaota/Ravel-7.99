namespace Ravel;

using Ravel.Runtime;

public abstract record AstNode
{
    public int Line { get; init; }
    public int Column { get; init; }
}

public abstract record Statement : AstNode;

public record VarDefinition(string Name, Expression? TypeAnnotation, Expression Value, List<string>? Attrs = null, bool Named = false) : Statement
{
    public bool IsOperator => OperatorSymbols.IsSymbol(Name);

    public bool Preset { get; init; }

    public bool Synthetic { get; init; }

    public bool IgnoreType { get; init; }
}
public record Assignment(string Name, Expression Value) : Statement;

public record SlotAssign(Expression Path, Expression Value, bool Define = false) : Statement;

public record ExpressionStatement(Expression Expr) : Statement
{
    public bool Synthetic { get; init; }
}

public record DirectiveExpr(string Name, List<Expression> Args) : Expression;

public record BindStatement(string Name, Expression Monad) : Statement;

public record ReturnStatement(Expression Value) : Statement;

public record BreakStatement(int LoopId, string? Label) : Statement;

public record ContinueStatement(int LoopId, string? Label) : Statement;

public record LabeledStatement(string Label, Statement Inner) : Statement;

public record DoExpr(List<Statement> Statements) : Expression;

public record Destructure(List<string> Attrs, Pattern Pattern, Expression Value) : Statement
{
    public bool HasAttrs => Attrs.Count > 0;

    public bool Assign { get; init; }
}

public abstract record Pattern : AstNode
{
    public Expression? Type { get; init; }

    public bool IgnoreType { get; init; }

    public Expression? Guard { get; init; }

    public Expression? When { get; init; }

    public List<string>? Attrs { get; init; }
}

public record LiteralPattern(Expression Value, Expression Domain, string Text) : Pattern;

public record DictPatEntry(Expression Key, Pattern Sub) : AstNode;

public record DictPattern(List<DictPatEntry> Entries) : Pattern;

public record NamePattern(string Name) : Pattern
{
    public Pattern? Sub { get; init; }
    public string? Member { get; init; }
}

public record SkipPattern : Pattern;

public record RestPattern(string Name) : Pattern;

public record PlacePattern(Expression Place) : Pattern;

public record ListPattern(List<Pattern> Parts) : Pattern;

public record MemberPattern(List<NamePattern> Names) : Pattern;

public record WholePattern(Pattern Inner) : Pattern;

public abstract record Expression : AstNode
{

    public bool Parenthesized { get; init; }
}

public record NumberLiteral(string Lexeme, bool IsFloat = false) : Expression
{
    public int Radix
    {
        get
        {
            var start = Lexeme.StartsWith('-') ? 1 : 0;
            return Lexeme.Length > start + 1 && Lexeme[start] == '0'
                && (Lexeme[start + 1] is 'x' or 'X' or 'b' or 'B' or 'o' or 'O')
                ? Lexeme[start + 1] is 'x' or 'X' ? 16 : Lexeme[start + 1] is 'b' or 'B' ? 2 : 8
                : 10;
        }
    }

    public char Suffix
    {
        get
        {
            if (Lexeme.Length == 0) return '\0';
            var last = Lexeme[^1];
            return Radix == 10
                ? last is 'i' or 'f' or 'n' ? last : '\0'
                : last is 'i' or 'n' ? last : '\0';
        }
    }

    internal string Digits
    {
        get
        {
            var text = Suffix == '\0' ? Lexeme : Lexeme[..^1];
            var sign = "";
            if (text.StartsWith('-'))
            {
                sign = "-";
                text = text[1..];
            }
            if (Radix != 10) text = text[2..];
            return sign + text.Replace("_", "");
        }
    }

    internal RuntimeValue? Parsed;
}

public record StringLiteral(string Value) : Expression
{
    internal StringVal? Packed;
}
public record CharLiteral(char Value) : Expression;

public record FStringExpr(List<FStringPart> Parts) : Expression;

public record FStringPart(string Text, Expression? Interp) : AstNode;

public record IdentifierExpr(string Name) : Expression;
public record CallExpr(Expression Function, Expression Argument) : Expression
{
    public bool BareUnitArg { get; init; }
    public int LoopId { get; init; }
}
public record MemberAccess(Expression Object, string Member) : Expression;

public record IndexExpr(Expression Object, Expression Index) : Expression;
public record BinaryExpr(Expression Left, string Op, Expression Right) : Expression;

public record ChainCompare(List<Expression> Operands, List<string> Ops) : Expression;

public record ConditionalExpr(Expression Condition, Expression WhenTrue, Expression WhenFalse) : Expression;
public record UnaryExpr(string Op, Expression Operand) : Expression;
public record LambdaExpr(Parameter Param, BlockExpr Body) : Expression
{
    public bool Sugar { get; init; }
}
public record PipeExpr(Expression Left, Expression Right) : Expression;
public record ListLiteral(List<Expression> Elements) : Expression;
public record RangeExpr(Expression? Lo, Expression? Hi, bool StartClosed, bool EndClosed) : Expression;
public record SetLiteral(List<Expression> Elements) : Expression;
public record DictEntry(Expression Key, Expression Value);
public record DictLiteral(List<DictEntry> Entries) : Expression;
public record VoidLiteral : Expression;

public enum ConvertKind
{
    List,
    Set,
    Dict,
}

public record ContainerConvert(Expression Object, ConvertKind Kind) : Expression;

public enum CompKind
{
    List,
    Set,
    Dict,
    Generator,
}

public abstract record CompClause : AstNode;

public record CompFor(Pattern Pattern, Expression Source) : CompClause;

public record CompIf(Expression Cond) : CompClause;

public record Comprehension(
    Expression Value,
    Expression? DictValue,
    List<CompClause> Clauses,
    CompKind Kind) : Expression;

public record SlotExpr(Expression Path) : Expression;

public record LiteralExpr(RuntimeValue Value) : Expression;
public record HoleExpr(int Index) : Expression;
public record BlockExpr(List<Statement> Statements) : Expression
{
    public string? Source { get; init; }
}

public record Parameter(string Name, Expression Type, Pattern? Pattern = null)
{
    public List<string>? Attrs { get; init; }

    public bool IgnoreType { get; init; }
}

public record Program(List<Statement> Statements) : AstNode
{
    public string? Source { get; init; }
}
