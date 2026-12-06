namespace Ravel;
using Ravel.Runtime;

public partial class Parser
{
    private bool IsWord(string w) => Peek().Type == TokenType.Identifier && Peek().Lexeme == w;

    private bool IsCompBoundary() => IsWord("for") || IsWord("if");

    private void ConsumeWord(string w, string message)
    {
        if (!IsWord(w)) throw ParseError(message);
        _pos++;
    }

    private bool ForAhead()
        => ScanDepthZero(_pos, static t => t.Type == TokenType.Identifier && t.Lexeme == "for") >= 0;

    private Comprehension ParseComprehension(Expression value, Expression? dictValue, CompKind kind)
    {
        var at = Peek();
        var clauses = new List<CompClause>();

        while (true)
        {
            if (IsWord("for"))
            {
                _pos++;

                var pat = ParsePattern();
                ConsumeWord("in", Messages.T("parse.parser.comprehension_needs_in"));
                clauses.Add(new CompFor(pat, ParseCompPart())
                    { Line = pat.Line, Column = pat.Column });
                continue;
            }

            if (IsWord("if"))
            {
                _pos++;
                clauses.Add(new CompIf(ParseCompPart()));
                continue;
            }

            break;
        }

        if (clauses.Count == 0 || clauses[0] is not CompFor)
            throw ParseError(Messages.T("parse.parser.comprehension_missing_for_clause"));

        return new Comprehension(value, dictValue, clauses, kind) { Line = at.Line, Column = at.Column };
    }

    private Expression ParseCompPart() => ParseExpression(Postfix.CompHead with { Ternary = false });

    private Expression ParseCompHead() => ParseExpression(Postfix.CompHead);

}
