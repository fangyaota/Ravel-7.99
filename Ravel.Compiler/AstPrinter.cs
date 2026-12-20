namespace Ravel.Runtime;

using System.Globalization;
using System.Text;

internal static class AstPrinter
{
    private const int MaxLength = 72;

    private const int Step = 4;

    private const int InlineMax = 60;

    public static string Program(Program p, bool verbatim = false)
    {
        var prev = Verbatim;
        Verbatim = verbatim;
        try { return Join("\n", p.Statements.Select(s => Statement(s, 0))); }
        finally { Verbatim = prev; }
    }

    private static bool Verbatim;

    private static List<Statement> Visible(BlockExpr b)
        => Verbatim
            ? b.Statements
            : b.Statements.Where(s => s is not (ExpressionStatement { Synthetic: true } or VarDefinition { Synthetic: true })).ToList();

    private static string Param(string name, Expression type, Pattern? pattern, int indent,
                                List<string>? attrs = null)
        => Attrs(attrs)
         + (pattern is null || indent >= 0 ? name + ": " + Annotated(type, indent)
          : IsUnitPattern(pattern) ? "()"
          : Pattern(pattern, indent));

    internal static bool IsUnitPattern(Pattern p) => p switch
    {
        LiteralPattern { Value: VoidLiteral } => true,
        WholePattern w => IsUnitPattern(w.Inner),
        _ => false,
    };

    private static string Param(Parameter p, int indent)
        => Param(p.Name, p.Type, p.Pattern, indent, p.Attrs);

    public static string Describe(Pattern p) => IsUnitPattern(p) ? "()" : Pattern(p, -1);

    public static string Block(BlockExpr b) => Fit(BlockInner(b, -1));

    public static string Source(AstNode node) => node switch
    {
        Statement s => Strip(Statement(s, 0)),
        Expression e => Expr(e, 0),
        Pattern p => Pattern(p, 0),
        _ => node.ToString() ?? "",
    };

    private static string Strip(string s) => s.EndsWith(";", StringComparison.Ordinal) ? s[..^1] : s;

    private static string Tail(Statement s) => s is DirectiveStatement or ExpandStatement ? "" : ";";

    private static string BlockInner(BlockExpr b, int indent)
    {
        var stmts = Visible(b);
        if (stmts is []) return "{ }";

        var inline = "{ " + Join(" ", stmts.Select(s => Statement(s, -1) + Tail(s))) + " }";

        if (indent < 0) return inline;

        if (inline.Length <= InlineMax && !inline.Contains('\n'))
            return "{ " + Join(" ", stmts.Select(s => Statement(s, indent) + Tail(s))) + " }";

        var lines = stmts.Select(s => Pad(indent + 1) + Statement(s, indent + 1) + Tail(s));
        return "{\n" + Join("\n", lines) + "\n" + Pad(indent) + "}";
    }

    private static Exception Unknown(object node)
        => new InvalidOperationException(Messages.T("runtime.eval.ast_unknown_node", node.GetType().Name));

    private static string Pad(int indent) => new(' ', indent * Step);

    private static string Attrs(List<string>? attrs)
        => attrs is { Count: > 0 } ? Join(" ", attrs) + " " : "";

    private static string Statement(Statement s, int indent) => s switch
    {

        VarDefinition v =>
            Attrs(v.Attrs)
            + v.Name

            + (v.TypeAnnotation != null ? (v.Named ? "::" : ": ") + Annotated(v.TypeAnnotation, indent) + " = "
                                        : v.Named ? " ::= " : " := ")
            + Expr(v.Value, indent),
        Assignment a => a.Name + " = " + Expr(a.Value, indent),
        SlotAssign sa => "by " + Expr(sa.Path, indent) + (sa.Define ? " := " : " = ") + Expr(sa.Value, indent),
        ExpressionStatement es => Expr(es.Expr, indent),

        DirectiveStatement dir => "#[" + dir.Name + (dir.Value is null ? "" : " = " + Expr(dir.Value, indent)) + "]",

        ExpandStatement ex => "#[Expand = " + Expr(ex.Target, indent) + "]\n" + Pad(Math.Max(indent, 0)) + Statement(ex.Body, Math.Max(indent, 0)),

        BindStatement bd => bd.Name + " :< " + Expr(bd.Monad, indent),
        Destructure d => Attrs(d.Attrs) + Pattern(d.Pattern, indent) + (d.Assign ? " = " : " := ") + Expr(d.Value, indent),
        _ => throw Unknown(s),
    };

    private static string Expr(Expression e, int indent) => e switch
    {
        ExpandExpr ee => "#[Expand = " + Expr(ee.Target, indent) + "] " + Expr(ee.Body, indent),
        NumberLiteral n => n.Lexeme,
        StringLiteral s => StringLiteralText(s.Value),

        FStringExpr f => "f\""
            + string.Concat(f.Parts.Select(p => p.Interp is { } x
                ? "{" + Expr(x, indent) + "}"
                : p.Text.Replace("{", "{{").Replace("}", "}}")))
            + "\"",
        CharLiteral c => "'" + EscapeChar(c.Value) + "'",
        IdentifierExpr i => i.Name,
        VoidLiteral => "()",

        ContainerConvert cc => Atom(cc.Object, indent) + (cc.Kind switch
        {
            ConvertKind.List => "[]",
            ConvertKind.Set => "{}",
            _ => "{->}",
        }),
        HoleExpr h => "_" + h.Index,
        ListLiteral l => "[" + Join(" ", l.Elements.Select(x => Arg(x, indent))) + "]",
        SetLiteral s => "{" + Join(" ", s.Elements.Select(x => Arg(x, indent))) + "}",

        DictLiteral d => d.Entries.Count == 0 ? "{->}" : "{" + Join(" ", d.Entries.Select(x =>
            Arg(x.Key, indent) + " -> " + Arg(x.Value, indent))) + "}",

        Comprehension cp => Comp(cp, indent),

        RangeExpr r => (r.StartClosed ? "[" : "(")
                       + (r.Lo is null ? "" : Expr(r.Lo, indent)) + ".."
                       + (r.Hi is null ? "" : Expr(r.Hi, indent))
                       + (r.EndClosed ? "]" : ")"),

        MemberAccess m => (m.Object is CallExpr ? "(" + Expr(m.Object, indent) + ")" : Atom(m.Object, indent))
                          + "." + m.Member,

        CallExpr { Function: MemberAccess m, Argument: var ra } when OperatorSymbols.IsSymbol(m.Member) => Binary(
            new BinaryExpr(m.Object, m.Member, ra), indent),

        CallExpr c when c.Function is CallExpr fn
            => "(" + Expr(fn, indent) + ") " + Arg(c.Argument, indent),
        CallExpr c => Atom(c.Function, indent) + " " + Arg(c.Argument, indent),
        IndexExpr ix => Atom(ix.Object, indent) + "[" + Expr(ix.Index, indent) + "]",
        BinaryExpr b => Binary(b, indent),
        ChainCompare c => Chain(c, indent),

        ConditionalExpr cd => Paren(cd.WhenTrue, 2, indent) + " if " + Paren(cd.Condition, 2, indent)
                              + " else " + Paren(cd.WhenFalse, 1, indent),

        UnaryExpr u => u.Op + Paren(u.Operand, Operators.UnaryPrec + 1, indent),
        PipeExpr p => Paren(p.Left, 1, indent) + " <| " + Paren(p.Right, 2, indent),
        LambdaExpr lam => "(" + Param(lam.Param, indent) + ") => " + BlockInner(lam.Body, indent),
        BlockExpr b => BlockInner(b, indent),
        SlotExpr sl => "by " + Expr(sl.Path, indent),

        LiteralExpr le => Literal(le.Value),

        DoExpr d => "do " + BlockInner(new BlockExpr(d.Statements), indent),
        _ => throw Unknown(e),
    };

    private static string Literal(RuntimeValue v) => v switch
    {
        VoidVal => "()",
        BoolVal b => b.Value ? "true" : "false",
        IntVal i => i.Value.ToString(CultureInfo.InvariantCulture),
        RealVal r => RealText(r.Value),
        BigIntVal bi => bi.Value.ToString(CultureInfo.InvariantCulture) + "n",
        StringVal s => StringLiteralText(s.Value),
        CharVal c => "'" + EscapeChar(c.Value) + "'",
        FunctionVal => "default function",
        _ => "()",
    };

    internal static string RealText(double v)
    {
        if (double.IsNaN(v)) return "NaN";
        if (double.IsPositiveInfinity(v)) return "Inf";
        if (double.IsNegativeInfinity(v)) return "-Inf";
        var s = v.ToString("R", CultureInfo.InvariantCulture);
        var e = s.IndexOfAny(['E', 'e']);
        if (e >= 0)
        {
            var exp = int.Parse(s[(e + 1)..], CultureInfo.InvariantCulture);
            var mant = s[..e];
            var neg = mant.StartsWith('-');
            if (neg) mant = mant[1..];
            var dot = mant.IndexOf('.');
            var digits = dot >= 0 ? mant.Remove(dot, 1) : mant;
            var point = (dot >= 0 ? dot : digits.Length) + exp;
            if (point <= 0) s = (neg ? "-0." : "0.") + new string('0', -point) + digits;
            else if (point >= digits.Length)
                s = (neg ? "-" : "") + digits + new string('0', point - digits.Length) + ".0";
            else s = (neg ? "-" : "") + digits[..point] + "." + digits[point..];
        }
        if (!s.Contains('.')) s += ".0";
        return s;
    }

    private static int PrintPrec(string symbol) => Operators.PrintPrec(symbol);

    private static string Chain(ChainCompare c, int indent)
    {
        var min = PrintPrec("<") + 1;
        var parts = new List<string> { Paren(c.Operands[0], min, indent) };
        for (var i = 0; i < c.Ops.Count; i++)
        {
            parts.Add(c.Ops[i]);
            parts.Add(Paren(c.Operands[i + 1], min, indent));
        }
        return Join(" ", parts);
    }

    private static string Comp(Comprehension c, int indent)
    {
        var value = c.Kind == CompKind.Dict
            ? Expr(c.Value, indent) + " -> " + Expr(c.DictValue!, indent)
            : Expr(c.Value, indent);

        var clauses = string.Concat(c.Clauses.Select(x => x switch
        {
            CompFor f => " for " + Describe(f.Pattern) + " in " + Expr(f.Source, indent),
            CompIf i => " if " + Expr(i.Cond, indent),
            _ => "",
        }));

        return c.Kind switch
        {
            CompKind.List => "[" + value + clauses + "]",
            CompKind.Set => "{" + value + clauses + "}",
            CompKind.Dict => "{" + value + clauses + "}",
            _ => value + clauses,
        };
    }

    private static string Binary(BinaryExpr b, int indent)
    {
        var p = PrintPrec(b.Op);

        var known = Operators.TrySymbol(b.Op, out var info);
        var right = known && info.RightAssoc;

        var cmp = Operators.IsCompare(b.Op);
        var left = Paren(b.Left, cmp ? p + 1 : right ? p + 1 : p, indent);

        var rightOp = Paren(b.Right, known ? info.Rbp + 1 : p + 1, indent);
        return left + " " + b.Op + " " + rightOp;
    }

    private static string Paren(Expression e, int min, int indent)
        => Prec(e) < min ? "(" + Expr(e, indent) + ")" : Expr(e, indent);

    private static int Prec(Expression e) => e switch
    {
        BinaryExpr b => PrintPrec(b.Op),
        ChainCompare => PrintPrec("<"),

        Comprehension => 1,

        ConditionalExpr => 1,

        UnaryExpr => Operators.UnaryPrec,
        IdentifierExpr i when IsWordOperator(i) => -1,
        CallExpr or LambdaExpr or BlockExpr or SlotExpr or DoExpr or PipeExpr => -1,
        _ => 100,
    };

    private static bool IsWordOperator(Expression e) => e is IdentifierExpr { Name: "or" or "and" };

    private static string Atom(Expression e, int indent) => e switch
    {
        IdentifierExpr i when IsWordOperator(i) => "(" + Expr(e, indent) + ")",
        NumberLiteral or StringLiteral or CharLiteral or IdentifierExpr or VoidLiteral or HoleExpr
            or RangeExpr or ListLiteral or SetLiteral or DictLiteral or MemberAccess or CallExpr or ContainerConvert
            or FStringExpr or LiteralExpr or IndexExpr => Expr(e, indent),
        _ => "(" + Expr(e, indent) + ")",
    };

    private static string Arg(Expression e, int indent) => e switch
    {
        IdentifierExpr i when IsWordOperator(i) => "(" + Expr(e, indent) + ")",
        NumberLiteral or StringLiteral or CharLiteral or IdentifierExpr or VoidLiteral or HoleExpr
            or RangeExpr or ListLiteral or SetLiteral or DictLiteral or MemberAccess
            or FStringExpr or LiteralExpr or IndexExpr => Expr(e, indent),
        _ => "(" + Expr(e, indent) + ")",
    };

    private static string Annotated(Expression type, int indent) => Paren(type, 100, indent);

    private static string Pattern(Pattern p, int indent)
    {

        var text = Attrs(p.Attrs) + (p switch
        {

            NamePattern { Guard: { } g } => Expr(g, indent),
            NamePattern n => n.Member is { } m ? n.Name + " = " + m : n.Name,
            SkipPattern => "_",
            RestPattern r => ".." + r.Name,
            PlacePattern pl => Expr(pl.Place, indent),

            WholePattern w => "(" + Pattern(w.Inner, indent) + ")",
            ListPattern l => "[" + Join(" ", l.Parts.Select(x => Pattern(x, indent))) + "]",
            MemberPattern mp => "{" + Join(" ", mp.Names.Select(x => Pattern(x, indent))) + "}",
            LiteralPattern lit => lit.Text,
            DictPattern d => "{" + Join(" ", d.Entries.Select(x => Expr(x.Key, indent) + " -> " + Pattern(x.Sub, indent))) + "}",
            _ => throw Unknown(p),
        });

        if (p.Type is { } type) text += ": " + Annotated(type, indent);
        if (p is NamePattern { Sub: { } sub }) text += " = " + Pattern(sub, indent);
        if (p.When is { } when) text += " |> " + Expr(when, indent);
        return text;
    }

    private static string StringLiteralText(string value)
    {
        var sb = new StringBuilder("\"");
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '$' && i + 1 < value.Length && value[i + 1] == '{') sb.Append("\\$");
            else sb.Append(EscapeString(value[i]));
        }
        return sb.Append('"').ToString();
    }

    private static string EscapeString(char c) => c switch
    {
        '\\' => "\\\\",
        '"' => "\\\"",
        '\n' => "\\n",
        '\r' => "\\r",
        '\t' => "\\t",
        _ => c.ToString(),
    };

    private static string EscapeChar(char c) => c switch
    {
        '\\' => "\\\\",
        '\'' => "\\'",
        '\n' => "\\n",
        '\r' => "\\r",
        '\t' => "\\t",
        '\0' => "\\0",
        _ => c.ToString(),
    };

    private static string Join(string sep, IEnumerable<string> parts) => string.Join(sep, parts);

    private static string Fit(string s)
    {
        if (s.Length <= MaxLength) return s;
        var cut = s[..(MaxLength - 1)];
        var space = cut.LastIndexOf(' ');
        if (space > MaxLength / 2) cut = cut[..space];
        return cut + "...";
    }
}
