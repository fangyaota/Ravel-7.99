namespace Ravel;

using System.Linq;
using Ravel.Runtime;

public partial class Parser
{

    private void RejectRetiredStatementStart()
    {
        RejectBareIncDec();
        RejectRetiredOperatorSyntax();
        RejectRetiredInitSyntax();
        RejectRetiredModifier();
    }

    private void RejectBareIncDec()
    {
        if (!Check(TokenType.PlusPlus) && !Check(TokenType.MinusMinus)) return;
        var inc = Peek();
        throw ParseError($"'{inc.Lexeme}' 只能跟在变量或字段后面、自己单独成句（`x{inc.Lexeme}`）——"
                       + "它是 `x += 1` 的简写，不交回值，所以写不进表达式里（前缀 `"
                       + inc.Lexeme + "x` 也不认）");
    }

    private void RejectRetiredOperatorSyntax()
    {
        if (!Check(TokenType.Identifier) || Peek().Lexeme != "operator") return;
        if (_pos + 1 >= tokens.Count || !IsOperatorToken(tokens[_pos + 1].Type)) return;
        throw ParseError(Messages.T("parse.parser.retired_modifier", "运算符定义"));
    }

    private void RejectRetiredInitSyntax()
    {
        if (!Check(TokenType.Identifier) || Peek().Lexeme != ObjectVal.InitMember) return;
        if (_pos + 1 >= tokens.Count || tokens[_pos + 1].Type != TokenType.Identifier) return;
        if (_pos + 2 >= tokens.Count) return;
        if (tokens[_pos + 2].Type is not (TokenType.ColonEqual or TokenType.ColonColonEqual)) return;
        throw ParseError(Messages.T("parse.parser.retired_modifier", "init"));
    }

    private void RejectRetiredModifier()
    {
        if (!Check(TokenType.Identifier)) return;
        if (_pos + 1 >= tokens.Count || tokens[_pos + 1].Type != TokenType.Identifier) return;
        switch (Peek().Lexeme)
        {

            case "override" or "new" or "forInstance":
                throw ParseError(Messages.T("parse.parser.retired_modifier", Peek().Lexeme));
        }
    }

    private void RejectNonLValueAssign(Expression expr)
    {
        if (expr is BinaryExpr { Op: "=" or ":=" or "+=" or "-=" or "*=" or "**=" or "/=" or "%=" } bad
            && bad.Left is not (IdentifierExpr or MemberAccess or IndexExpr))
            throw new SyntaxException(
                Messages.T("parse.parser.need_lvalue"),
                new SourceSpot(source, bad.Line, bad.Column));
    }

    private void RejectBareSub(Pattern p)
    {
        if (p is NamePattern { Sub: NamePattern { Sub: null, Member: null, Type: null, Guard: null, When: null } })
            throw ParseError(Messages.T("parse.parser.expected_destructure_pattern"));
    }
}
