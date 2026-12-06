namespace Ravel;

using Ravel.Runtime;

internal static class CompileWarnings
{
    public static List<(int Line, int Column)> Report(IReadOnlyList<Statement> statements, string? file)
        => Report(new Program([.. statements]) { Source = file });

    private static List<(int Line, int Column)> Report(Program p)
    {

        var seen = new HashSet<(int, int)>();
        var said = new List<(int, int)>();

        foreach (var (msg, at) in Holes(p))
        {
            if (!seen.Add((at.Line, at.Column))) continue;
            said.Add((at.Line, at.Column));
            Console.Error.WriteLine(
                ErrorReport.Warning(msg, new SourceSpot(p.Source, at.Line, at.Column)));
        }
        return said;
    }

    private static IEnumerable<(string Msg, AstNode At)> Holes(Program p)
    {
        var hits = new List<(string Msg, AstNode At)>();

        foreach (var node in AstWalk.Nodes(p))
        {

            if (node is CallExpr { BareUnitArg: true, Argument: var raw }
                && AsOperatorChain(raw) is { } arg && StartsAtVoid(arg))
                hits.Add(("这一格的 `()` 被后面的运算符吃进**实参**里了"
                        + "（`f () > 1` 读成的是 `f (() > 1)`）—— 要拿调用结果去算就给它加括号："
                        + "`(f ()) > 1`", arg));
        }

        foreach (var block in Blocks(p))
            for (var i = 0; i < block.Count - 1; i++)
            {
                if (block[i] is not ExpressionStatement { Expr: { } e } st) continue;

                if (e is BinaryExpr { Op: ":" })
                    hits.Add(("这一句只是个类型判断，什么都没绑 —— 想定义是不是漏了 '='？", st));

            }

        return hits.OrderBy(h => h.At.Line).ThenBy(h => h.At.Column);
    }

    private static IEnumerable<IReadOnlyList<Statement>> Blocks(Program p)
    {
        yield return p.Statements;
        foreach (var node in AstWalk.Nodes(p))
            if (node is BlockExpr b) yield return b.Statements;
    }

    private static BinaryExpr? AsOperatorChain(Expression e) => e switch
    {
        BinaryExpr b => b,
        CallExpr { Function: MemberAccess m, Argument: var a } when OperatorSymbols.IsSymbol(m.Member)
            => new BinaryExpr(m.Object, m.Member, a) { Line = m.Line, Column = m.Column },
        _ => null,
    };

    private static bool StartsAtVoid(Expression e) => e switch
    {
        VoidLiteral => true,
        BinaryExpr b => StartsAtVoid(b.Left),

        _ => AsOperatorChain(e) is { } chain && StartsAtVoid(chain.Left),
    };
}
