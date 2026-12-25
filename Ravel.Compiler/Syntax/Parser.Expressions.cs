namespace Ravel;

using System.Linq;
using Ravel.Runtime;

public partial class Parser
{

    private Expression ParseExpression() => ParseExpression(Postfix.Full);

    private Expression ParseExpression(Postfix policy)
    {
        using var _expr = ExprDepth.Begin(this);
        var e = ParsePipe(policy);

        return policy.Comp && IsWord("for")
            ? ParseComprehension(e, null, CompKind.Generator)
            : e;
    }

    private Expression ParsePipe(Postfix policy)
    {
        var left = ParseAssignment(policy);

        if (Match(TokenType.PipeLeft))
        {
            BumpExprDepth();
            var right = ParsePipe(policy);
            right = DesugarHolesIfAny(right);
            return new PipeExpr(left, right) { Line = left.Line, Column = left.Column };
        }

        return left;
    }

    private Expression ParseAssignment(Postfix policy)
    {
        var left = ParseTernary(policy);

        if (Match(TokenType.CoalesceEqual))
        {
            var op = Previous();
            if (left is not (IdentifierExpr or MemberAccess))
                throw ParseError(Messages.T("parse.parser.need_lvalue"));
            BumpExprDepth();
            var right = ParseAssignment(policy);
            return new BinaryExpr(left, op.Lexeme, right) { Line = left.Line, Column = left.Column };
        }

        if (Match(TokenType.Equal) || Match(TokenType.ColonEqual) || Match(TokenType.PlusEqual) ||
            Match(TokenType.MinusEqual) || Match(TokenType.StarEqual) || Match(TokenType.StarStarEqual) ||
            Match(TokenType.SlashEqual) || Match(TokenType.PercentEqual))
        {
            var op = Previous().Lexeme;
            BumpExprDepth();
            var right = ParseAssignment(policy);
            return new BinaryExpr(left, op, right) { Line = left.Line, Column = left.Column };
        }

        return left;
    }

    private Expression ParseTernary(Postfix policy)
    {
        var value = ParseNullCoalesce(policy);
        if (!policy.Ternary || !IsWord("if")) return value;

        BumpExprDepth();
        _pos++;
        var cond = ParseTernary(Postfix.CompHead);
        ConsumeWord("else", Messages.T("parse.parser.ternary_needs_else"));
        BumpExprDepth();
        var otherwise = ParseTernary(Postfix.CompHead);
        return new ConditionalExpr(cond, value, otherwise) { Line = value.Line, Column = value.Column };
    }

    private Expression ParseNullCoalesce(Postfix policy)
    {
        var left = ParseBlockArgs(policy);
        if (!Match(TokenType.Coalesce)) return left;

        BumpExprDepth();
        var op = Previous();
        var right = ParseNullCoalesce(policy);
        return new BinaryExpr(left, op.Lexeme, right) { Line = left.Line, Column = left.Column };
    }

    private Expression ParseBlockArgs(Postfix policy)
    {
        var e = ParseClimb(policy, 0);
        if (!policy.Args) return e;

        if (GetFlag("MoreControlFlow") && e is IdentifierExpr { Name: "while" } or MemberAccess { Member: "While" })
            return ParseClimbRest(ParsePostfixRest(e, policy.WithBlocks), policy, 0);

        var hadBlocks = false;
        while (Check(TokenType.LeftBrace))
        {
            e = new CallExpr(e, ParsePrimary()) { Line = e.Line, Column = e.Column };
            e = ParsePostfixRest(e, policy);
            hadBlocks = true;
        }

        return hadBlocks ? ParseClimbRest(e, policy, 0) : e;
    }

    private LambdaExpr Thunk(Expression e, Token at)
        => new(new Parameter("_", new IdentifierExpr("void") { Line = at.Line, Column = at.Column }), AsBlock(e, at))
            { Line = at.Line, Column = at.Column, Sugar = true };

    private static IdentifierExpr Ident(string name, Token at) => new(name) { Line = at.Line, Column = at.Column };

    private static CallExpr Call(Expression fn, Expression arg, Token at)
        => new(fn, arg) { Line = at.Line, Column = at.Column };

    private static bool IsInfixWordOperator(Token t)
        => t.Type == TokenType.Identifier && Operators.TryWord(t.Lexeme, out _);

    internal static bool IsInfixOperator(Token t)
        => Operators.IsInfixToken(t.Type) || IsInfixWordOperator(t)
        || t.Type is TokenType.Coalesce or TokenType.PipeInto;

    private Expression ParseClimb(Postfix policy, int minBp)
    {
        using var _climb = ExprDepth.Begin(this);
        var left = ParsePower(policy);
        return ParseClimbRest(left, policy, minBp);
    }

    private Expression ParseClimbRest(Expression left, Postfix policy, int minBp)
    {
        while (true)
        {
            var t = Peek();
            if (!TryInfixBinding(t, policy, out var lbp, out var rbp)) break;

            if (lbp <= minBp) break;

            _pos++;

            if (TryParsePipeLeftOperand(policy, out var sealedRight))
            {
                left = new BinaryExpr(left, t.Lexeme, sealedRight) { Line = t.Line, Column = t.Column };
                continue;
            }
            BumpExprDepth();
            var op = t.Lexeme;
            var right = ParseClimb(policy, rbp);
            if (IsCompareOp(op) && TryFoldCompare(ref left, op, right)) continue;

            left = new BinaryExpr(left, op, right) { Line = left.Line, Column = left.Column };
        }

        return left;
    }

    private bool TryInfixBinding(Token t, Postfix policy, out int lbp, out int rbp)
    {

        if (t.Type == TokenType.DictArrow && !policy.Arrow)
        {
            lbp = rbp = 0;
            return false;
        }

        if (Operators.TryToken(t.Type, out var info))
        {
            (lbp, rbp) = (info.Lbp, info.Rbp);
            return true;
        }

        if (IsInfixWordOperator(t))
        {
            Operators.TryWord(t.Lexeme, out var infoOfWord);

            if (!StartsPrimaryAt(1) && !IsOperatorToken(TypeAt(1)))
                throw ParseError(Messages.T("parse.parser.infix_missing_operand",t.Lexeme));
            (lbp, rbp) = (infoOfWord.Lbp, infoOfWord.Rbp);
            return true;
        }

        lbp = rbp = 0;
        return false;
    }

    private bool TryParsePipeLeftOperand(Postfix policy, out Expression right)
    {
        right = null!;
        if (!Check(TokenType.PipeLeft)) return false;
        _pos++;
        BumpExprDepth();
        right = ParsePipe(policy);
        right = DesugarHolesIfAny(right);
        return true;
    }

    private static bool TryFoldCompare(ref Expression left, string op, Expression right)
    {
        if (left is BinaryExpr { Parenthesized: false } prev && IsCompareOp(prev.Op))
        {
            left = new ChainCompare([prev.Left, prev.Right, right], [prev.Op, op])
                { Line = left.Line, Column = left.Column };
            return true;
        }

        if (left is ChainCompare { Parenthesized: false } chain)
        {
            chain.Operands.Add(right);
            chain.Ops.Add(op);
            return true;
        }

        return false;
    }

    private static bool IsCompareOp(string op) => Operators.IsCompare(op);

    private Expression ParsePower(Postfix policy)
    {
        var left = ParseCall(policy);

        if (Operators.IsPowerLike(Peek().Type))
        {
            BumpExprDepth();
            var t = Peek();
            _pos++;
            var right = ParsePower(policy);
            return new BinaryExpr(left, t.Lexeme, right) { Line = left.Line, Column = left.Column };
        }

        return left;
    }

    private Expression ParseCall(Postfix policy)
    {
        if (Check(TokenType.AttributeOpen))
        {
            var at = Peek();
            var directive = ParseAttribute();
            ApplyAttributeFlags(directive, at);
            return directive;
        }

        if (policy.Args && Check(TokenType.Minus) && BarePatternLambdaAhead(1))
            return ParseBarePatternLambda();

        if (TryParseUnaryCall(policy, out var unary)) return unary;

        var expr = ParseMemberChain(ParsePrimary(), policy);
        return ParsePostfixRest(expr, policy);
    }

    private bool TryParseUnaryCall(Postfix policy, out Expression expr)
    {
        expr = null!;

        if ((Check(TokenType.Bang) || Check(TokenType.Minus) || Check(TokenType.Plus))
            && TypeAt(1) == TokenType.Dot) return false;

        if (IsQuoteSign())
        {
            BumpExprDepth();
            var bop = tokens[_pos++];
            expr = new UnaryExpr(bop.Lexeme, ParsePower(policy)) { Line = bop.Line, Column = bop.Column };
            return true;
        }

        if (!Match(TokenType.Bang) && !Match(TokenType.Minus) && !Match(TokenType.Plus)) return false;
        BumpExprDepth();
        var op = Previous();
        var operand = ParsePower(policy);
        expr = op.Type == TokenType.Minus && operand is NumberLiteral number && !number.Lexeme.StartsWith('-')
            ? NegativeLiteral(number, op)
            : new UnaryExpr(op.Lexeme, operand) { Line = op.Line, Column = op.Column };
        return true;
    }

    private static NumberLiteral NegativeLiteral(NumberLiteral number, Token at)
    {
        var lexeme = "-" + number.Lexeme;
        return new NumberLiteral(lexeme, NumberValue.IsFloat(lexeme)) { Line = at.Line, Column = at.Column };
    }

    private void BumpExprDepth()
    {
        if (++_exprDepth > Limits.MaxExprDepth)
            throw ParseError(Messages.T("parse.parser.expression_nesting_too_deep"));
    }
}
