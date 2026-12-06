namespace Ravel;
using Ravel.Runtime;

public partial class Parser
{

    private Expression ParseIndexPostfixes(Expression expr)
    {
        while (AdjacentToPrevious())
        {
            if (Check(TokenType.LeftBracket) && TypeAt(1) != TokenType.RightBracket)
            {
                expr = ParseIndex(expr);
                continue;
            }

            if (Check(TokenType.LeftParen) && RangeInsideParens())
            {
                expr = ParseIndex(expr);
                continue;
            }

            break;
        }

        return expr;
    }

    private Expression ParsePostfixRest(Expression expr, Postfix policy, bool guarded = false)
    {
        expr = ParseIndexPostfixes(expr);

        expr = ParseAdjacentCallAndConvert(expr, policy);

        if (!policy.Args && !policy.Pipe) return expr;

        LoopCtx? loop = null;

        while (true)
        {
            if (TryPostfixPipeInto(expr, policy, guarded) is { } piped)
            {
                expr = piped;
                continue;
            }

            if (TryPostfixArg(expr, policy, ref loop) is not { } called) break;
            expr = called;
        }

        return expr;
    }

    private Expression? TryPostfixPipeInto(Expression expr, Postfix policy, bool guarded)
    {

        if (!Check(TokenType.PipeInto) || !policy.Pipe) return null;
        _pos++;
        BumpExprDepth();

        if (Check(TokenType.Dot) || Check(TokenType.QuestionDot))
            return ParseMemberChain(expr, policy, guarded);

        if (PipeIntoOperatorAhead()) return ParsePipeIntoOperator(expr, policy);

        return ParsePipeIntoCall(expr, policy);
    }

    private bool PipeIntoOperatorAhead()
        => IsOperatorToken(Peek().Type)

           && Peek().Type is not (TokenType.Colon or TokenType.PipeInto or TokenType.Bang);

    private Expression ParsePipeIntoOperator(Expression left, Postfix policy)
    {
        var sym = Peek();
        _pos++;
        BumpExprDepth();
        var right = Operators.IsPowerLike(sym.Type)
            ? ParsePower(policy)
            : ParseClimb(policy, Operators.TryToken(sym.Type, out var pipeOp) ? pipeOp.Rbp : 0);
        return new BinaryExpr(left, sym.Lexeme, right) { Line = sym.Line, Column = sym.Column };
    }

    private Expression ParsePipeIntoCall(Expression left, Postfix policy)
    {
        if (!StartsPrimary() && !IsOperatorToken(Peek().Type))
            throw ParseError(Messages.T("parse.parser.pipe_missing_target"));

        var fn = ParsePipeIntoClause(policy);

        while (Match(TokenType.Pipe))
        {
            BumpExprDepth();
            var bar = Previous();
            fn = new BinaryExpr(fn, "|", ParsePipeIntoClause(policy)) { Line = bar.Line, Column = bar.Column };
        }

        if (HasHoles(fn)) fn = DesugarHoles(fn);

        return new CallExpr(fn, left) { Line = left.Line, Column = left.Column };
    }

    private Expression ParsePipeIntoClause(Postfix policy)
    {
        var one = ParseMemberChain(ParsePrimary(), policy);
        return ParsePostfixRest(one, policy.NoPipe);
    }

    private Expression? TryPostfixArg(Expression expr, Postfix policy, ref LoopCtx? loop)
    {

        if (!policy.Args || (!StartsPrimary() && !Check(TokenType.Bang) && !StartsPrefixArg())
            || IsInfixWordOperator(Peek())
            || IsCompBoundary()
            || IsWord("else")
            || (!policy.Block && Check(TokenType.LeftBrace))) return null;

        if (loop is null) loop = OpenPendingLoop(expr);

        var bareUnit = Check(TokenType.LeftParen) && TypeAt(1) == TokenType.RightParen;

        var arg = ParseAssignment(Postfix.Bare);

        var at = Previous();

        if (loop is { } ctx && ++ctx.BodySeen == ctx.BodyAt)
        {
            if (ctx.ContUsed) arg = WrapLoopBody(arg, ctx.Cont, at);
            expr = new CallExpr(expr, arg)
            {
                Line = expr.Line,
                Column = expr.Column,
            };
            if (ctx.BrkUsed && ctx.Label is null) expr = WrapLoopWhole(expr, ctx.Brk, at);
            _loops.RemoveAt(_loops.Count - 1);
            loop = null;
            return expr;
        }

        expr = new CallExpr(expr, arg)
        {
            Line = expr.Line,
            Column = expr.Column,
            BareUnitArg = bareUnit,
        };
        return expr;
    }

    private static int LoopBodyIndex(Expression expr) => expr switch
    {
        IdentifierExpr { Name: "while" } => 2,
        MemberAccess { Member: "Foreach" } => 1,
        _ => 0,
    };

    private LoopCtx? OpenPendingLoop(Expression expr)
    {
        var bodyAt = LoopBodyIndex(expr);
        if (!_moreControlFlow || bodyAt == 0) return null;

        var loop = new LoopCtx { Label = _pendingLabel, Brk = _pendingBrk ?? "", BodyAt = bodyAt };
        if (_pendingLabel is not null) _pendingLabel = null;
        _loops.Add(loop);
        return loop;
    }

    private Expression ParseAdjacentCallAndConvert(Expression expr, Postfix policy)
    {
        var built = false;

        while (true)
        {
            if (!AdjacentToPrevious()) break;

            if (built && Check(TokenType.Dot))
            {
                expr = ParseMemberChain(expr, policy);
                built = false;
                continue;
            }

            if (Check(TokenType.LeftParen))
            {
                var q = Peek();
                _pos++;
                BumpExprDepth();
                var unit = Check(TokenType.RightParen);
                var arg = unit
                    ? new VoidLiteral { Line = q.Line, Column = q.Column }
                    : ParseAssignment(Postfix.Full);
                Consume(TokenType.RightParen, Messages.T("parse.parser.paren_arg_needs_close"));
                expr = new CallExpr(expr, arg)
                {
                    Line = expr.Line,
                    Column = expr.Column,
                    BareUnitArg = unit,
                };
                built = true;
                continue;
            }

            if (Check(TokenType.LeftBracket) && TypeAt(1) == TokenType.RightBracket)
            {
                expr = new ContainerConvert(expr, ConvertKind.List) { Line = expr.Line, Column = expr.Column };
                _pos += 2;
                built = true;
                continue;
            }

            if (Check(TokenType.LeftBrace))
            {
                if (TypeAt(1) == TokenType.RightBrace)
                {
                    expr = new ContainerConvert(expr, ConvertKind.Set) { Line = expr.Line, Column = expr.Column };
                    _pos += 2;
                    built = true;
                    continue;
                }

                if (TypeAt(1) == TokenType.DictArrow && TypeAt(2) == TokenType.RightBrace)
                {
                    expr = new ContainerConvert(expr, ConvertKind.Dict) { Line = expr.Line, Column = expr.Column };
                    _pos += 3;
                    built = true;
                    continue;
                }
            }

            break;
        }

        return expr;
    }

    private bool AdjacentToPrevious()
    {
        var prev = Previous();
        var next = Peek();
        return prev.Line == next.Line && prev.Column + prev.Length == next.Column;
    }

    private Expression ParseIndex(Expression expr)
    {
        var opener = Peek();
        _pos++;

        Expression index;
        if (opener.Type == TokenType.LeftParen)
        {
            index = TryParseRange(false) ?? ParseIndexExpression();
        }
        else
        {
            index = TryParseRange(true) ?? ParseIndexExpression();
        }

        return new IndexExpr(expr, index) { Line = expr.Line, Column = expr.Column };
    }

    private Expression ParseIndexExpression()
    {
        var index = ParseExpression();
        SkipNewlines();
        Consume(TokenType.RightBracket, Messages.T("parse.parser.index_needs_close_bracket"));
        return index;
    }

    private bool RangeInsideParens()
        => ScanDepthZero(_pos + 1, static t => t.Type == TokenType.DotDot) >= 0;

    private Expression ParseMemberChain(Expression e, Postfix policy, bool guarded = false)
    {
        while (true)
        {
            if (TryPostfixDot(ref e)) continue;

            if (!Check(TokenType.QuestionDot)) break;

            if (guarded)
            {
                ParseGuardedDot(ref e);
                continue;
            }

            return OpenGuardedChain(e, policy);
        }

        return e;
    }

    private bool TryPostfixDot(ref Expression e)
    {
        if (!Match(TokenType.Dot)) return false;
        BumpExprDepth();
        var member = ParseMemberName();
        e = new MemberAccess(e, member) { Line = e.Line, Column = e.Column };
        return true;
    }

    private void ParseGuardedDot(ref Expression e)
    {
        var q = Peek();
        _pos++;

        BumpExprDepth();
        var m = ParseMemberName();
        e = new MemberAccess(e, m) { Line = q.Line, Column = q.Column };
    }

    private Expression OpenGuardedChain(Expression e, Postfix policy)
    {
        var q = Peek();
        _pos++;
        return GuardedChain(e, policy, q);
    }

    private Expression GuardedChain(Expression receiver, Postfix policy, Token q)
    {
        var name = "_nil" + _nilCount++;
        var id = new IdentifierExpr(name) { Line = q.Line, Column = q.Column };
        Expression rest = new MemberAccess(id, ParseMemberName()) { Line = q.Line, Column = q.Column };
        rest = ParseMemberChain(rest, policy, guarded: true);
        rest = ParsePostfixRest(rest, policy, guarded: true);

        var step = new LambdaExpr(new Parameter(name, ObjectType(q)), AsBlock(rest, q))
            { Line = q.Line, Column = q.Column, Sugar = true };
        return Call(new MemberAccess(receiver, "Map") { Line = q.Line, Column = q.Column }, step, q);
    }
}
