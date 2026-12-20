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
                hits.Add((Messages.T("parse.warn.bare_unit_arg_swallowed"), arg));
        }

        foreach (var block in Blocks(p))
            for (var i = 0; i < block.Count - 1; i++)
            {
                if (block[i] is not ExpressionStatement { Expr: { } e } st) continue;

                if (AsOperatorChain(e) is { Op: ":" })
                    hits.Add((Messages.T("parse.warn.type_test_without_bind"), st));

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
