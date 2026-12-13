namespace Ravel;

using System.Linq;
using Ravel.Runtime;

public partial class Parser
{

    private static bool IsMod(string kw) => Attr.All.Contains(kw);

    private bool IsSectionStart()
        => IsOperatorToken(Peek().Type)
           && _pos + 1 < tokens.Count && tokens[_pos + 1].Type == TokenType.Dot;

    private static bool IsOperatorToken(TokenType t) => t switch
    {
        TokenType.Colon or TokenType.EqualEqualEqual or TokenType.NotEqualEqual or TokenType.DictArrow
            or TokenType.Plus or TokenType.Minus or TokenType.Star or TokenType.StarStar or TokenType.Slash or TokenType.Percent
            or TokenType.EqualEqual or TokenType.NotEqual
            or TokenType.Less or TokenType.Greater or TokenType.LessEqual or TokenType.GreaterEqual
            or TokenType.Subtype or TokenType.Supertype
            or TokenType.ShiftLeft or TokenType.ShiftRight or TokenType.RotateLeft or TokenType.RotateRight
            or TokenType.And or TokenType.Pipe or TokenType.Caret
            or TokenType.Bang => true,
        _ => false,
    };

    private static bool IsDefinitionOp(TokenType t)
        => t is TokenType.ColonEqual or TokenType.ColonColonEqual or TokenType.ColonColon or TokenType.Colon;

    private static readonly HashSet<string> ReservedWords =
        [ObjectVal.BlockMember, Attr.Core];

    private int _doDepth;

    private sealed class LoopCtx
    {
        public string? Label;
        public string Brk = "";
        public string Cont = "";
        public bool BrkUsed;
        public bool ContUsed;
        public int BodySeen;
        public int BodyAt = 2;
    }

    private readonly List<LoopCtx> _loops = [];

    private int _loopCount;

    private string? _pendingLabel;

    private string? _pendingBrk;

    private string? _pendingLabelName;

    private bool _pendingBrkUsed;

    private readonly List<bool> _returnUsed = [];

    private Statement ParseBreakContinue()
    {
        var kw = Peek();
        _pos++;
        string? label = null;
        if (Check(TokenType.Identifier) && !CheckNext(TokenType.Equal))
        {
            label = Peek().Lexeme;
            _pos++;
        }

        var ctx = label is null
            ? (_loops.Count > 0 ? _loops[^1] : null)
            : _loops.FindLast(c => c.Label == label);

        if (ctx is null)
        {
            if (label is null) throw FailAt("parse.parser.break_continue_outside_loop", kw);
            throw FailAt("parse.parser.label_not_found", kw, label);
        }

        var isBreak = kw.Lexeme == "break";
        var name = isBreak ? ctx.Brk : ctx.Cont;
        if (name.Length == 0)
        {
            name = (isBreak ? "__brk" : "__cont") + (++_loopCount);
            if (isBreak) ctx.Brk = name; else ctx.Cont = name;
        }
        if (isBreak) ctx.BrkUsed = true; else ctx.ContUsed = true;
        if (label is not null && label == _pendingLabelName) _pendingBrkUsed = true;

        var fn = new IdentifierExpr(name) { Line = kw.Line, Column = kw.Column };
        var arg = new VoidLiteral { Line = kw.Line, Column = kw.Column };
        return new ExpressionStatement(new CallExpr(fn, arg) { Line = kw.Line, Column = kw.Column })
            { Line = kw.Line, Column = kw.Column };
    }

    private Expression WrapLoopBody(Expression body, string cont, Token at)
        => body is LambdaExpr lam
            ? lam with { Body = AsBlock(CallCC(cont, AsBlock(lam.Body, at), at), at) }
            : AsBlock(CallCC(cont, AsBlock(body, at), at), at);

    private Expression WrapLoopWhole(Expression loop, string brk, Token at)
        => CallCC(brk, AsBlock(loop, at), at);

    private Expression CallCC(string name, BlockExpr body, Token at)
    {
        var param = new Parameter(name, new IdentifierExpr("object") { Line = at.Line, Column = at.Column });
        var lam = new LambdaExpr(param, body) { Line = at.Line, Column = at.Column };
        return new CallExpr(new IdentifierExpr("callcc") { Line = at.Line, Column = at.Column }, lam)
            { Line = at.Line, Column = at.Column };
    }

    private Statement WrapLabelStmt(Statement inner, string brk, Token lbl)
    {
        var at = new SourceSpot(source, lbl.Line, lbl.Column);
        var param = new Parameter(brk, new IdentifierExpr("object") { Line = lbl.Line, Column = lbl.Column });
        var lam = new LambdaExpr(param, Block([inner], lbl)) { Line = lbl.Line, Column = lbl.Column };
        var call = new CallExpr(new IdentifierExpr("callcc") { Line = lbl.Line, Column = lbl.Column }, lam)
            { Line = lbl.Line, Column = lbl.Column };
        return new ExpressionStatement(call) { Line = lbl.Line, Column = lbl.Column };
    }

    private bool LooksLikeUseOfTheName()
        => IsDefinitionOp(NextType()) || CheckNext(TokenType.Equal)
           || CheckNext(TokenType.Dot) || CheckNext(TokenType.QuestionDot);

    private bool IsBindStart() => Check(TokenType.Identifier) && CheckNext(TokenType.BindArrow);

    private Statement ParseStatement()
    {
        if (TryParseDirectiveStatement() is { } directive) return directive;
        if (TryParseBindStatement() is { } bind) return bind;
        if (TryParseOperatorDefinitionStatement() is { } operatorDef) return operatorDef;

        RejectRetiredStatementStart();

        if (TryParseModifiedStatement() is { } modified) return modified;
        if (TryParseControlFlowStatement() is { } flow) return flow;
        if (TryParseDefinitionOrAssign() is { } decl) return decl;
        return ParseExpressionStatement();
    }

    private Statement? TryParseDirectiveStatement()
    {
        if (!Check(TokenType.Directive)) return null;
        var at = Peek();
        TakeDirective();
        SkipNewlines();

        if (Attributes.TrySplit(at.Lexeme, out var name, out var value) && name == "Expand")
        {
            var target = DottedName(value, at);
            if (IsAtEnd() || Check(TokenType.RightBrace))
                throw FailAt("parse.parser.expand_needs_body", new SourceSpot(source, at.Line, at.Column));
            var body = ParseStatement();
            return new ExpandStatement(target, body) { Line = at.Line, Column = at.Column };
        }

        return new DirectiveStatement("#[" + at.Lexeme + "]") { Line = at.Line, Column = at.Column };
    }

    private Expression DottedName(string text, Token at)
    {
        Expression? whole = null;
        foreach (var raw in text.Split('.'))
        {
            var part = raw.Trim();
            if (part.Length == 0 || !char.IsLetter(part[0]) && part[0] != '_')
                throw FailAt("parse.parser.expand_needs_name", new SourceSpot(source, at.Line, at.Column), text);
            Expression piece = new IdentifierExpr(part) { Line = at.Line, Column = at.Column };
            whole = whole is null ? piece : new MemberAccess(whole, part) { Line = at.Line, Column = at.Column };
        }
        return whole ?? throw FailAt("parse.parser.expand_needs_name", new SourceSpot(source, at.Line, at.Column), text);
    }

    private Statement? TryParseBindStatement()
    {
        if (!IsBindStart()) return null;
        if (_doDepth == 0) throw ParseError(Messages.T("parse.parser.return_bind_outside_do"));

        var name = Consume(TokenType.Identifier, Messages.T("parse.parser.needs_variable_name"));
        Consume(TokenType.BindArrow, Messages.T("parse.parser.needs_bind_arrow"));
        var monad = ParseHoleExpression();
        SkipNewlines();
        return new BindStatement(name.Lexeme, monad) { Line = name.Line, Column = name.Column };
    }

    private Statement? TryParseOperatorDefinitionStatement()
    {
        if (!IsOperatorToken(Peek().Type) || _pos + 1 >= tokens.Count) return null;
        if (tokens[_pos + 1].Type is not (TokenType.ColonEqual or TokenType.Equal)) return null;
        return ParseOperatorDefinition();
    }

    private List<string> CollectStatementModifiers()
    {
        var attrs = new List<string>();
        while (Check(TokenType.Identifier))
        {
            var kw = Peek().Lexeme;
            if (!IsMod(kw)) break;

            if (IsDefinitionOp(NextType())) break;
            _pos++;
            attrs.Add(kw);
        }
        return attrs;
    }

    private Statement? TryParseModifiedStatement()
    {
        var attrs = CollectStatementModifiers();

        if (LooksLikePatternDestructure())
            return ParseDestructure(attrs);

        if (attrs.Count == 0) return null;

        if (attrs.Count == 1 && attrs.Contains(Attr.By) && IsSlotAssignStart())
            return ParseSlotAssign();

        if (attrs.Contains(Attr.By) && Check(TokenType.Identifier) && CheckNext(TokenType.Dot))
            throw ParseError(Messages.T("parse.parser.slot_read_not_statement"));

        if ((Check(TokenType.Identifier) && IsDefinitionOp(NextType())) || IsDefinitionOp(Peek().Type))
            return ParseDefinition(attrs);
        throw ParseError(Messages.T("parse.pattern.modifier_in_destructuring"));
    }

    private Statement? TryParseControlFlowStatement()
    {
        if (!_moreControlFlow) return null;
        if (TryParseReturnStatement() is { } ret) return ret;
        if (TryParseBreakContinueStatement() is { } loop) return loop;
        if (Check(TokenType.At)) return ParseLabeledStatement();
        return null;
    }

    private Statement? TryParseReturnStatement()
    {
        if (!Check(TokenType.Identifier) || Peek().Lexeme != "return") return null;
        if (LooksLikeUseOfTheName()) return null;
        if (_returnUsed.Count == 0)
            throw ParseError(Messages.T("parse.parser.return_outside_function"));

        var kw = Peek();
        _pos++;
        _holeCount = 0;
        Expression? value = null;
        if (!Check(TokenType.Newline) && !Check(TokenType.RightBrace) && !IsAtEnd())
            value = ParseExpression();
        SkipNewlines();
        if (value is not null) value = DesugarHolesIfAny(value);
        _returnUsed[^1] = true;

        var fn = new IdentifierExpr("__return") { Line = kw.Line, Column = kw.Column };
        var arg = value ?? new VoidLiteral { Line = kw.Line, Column = kw.Column };
        var call = new CallExpr(fn, arg) { Line = kw.Line, Column = kw.Column };
        return new ExpressionStatement(call) { Line = kw.Line, Column = kw.Column };
    }

    private Statement? TryParseBreakContinueStatement()
    {
        if (!Check(TokenType.Identifier)) return null;
        if (Peek().Lexeme is not ("break" or "continue")) return null;
        if (LooksLikeUseOfTheName()) return null;
        return ParseBreakContinue();
    }

    private Statement ParseLabeledStatement()
    {
        _pos++;
        var lbl = Consume(TokenType.Identifier, Messages.T("parse.parser.needs_label_name"));
        var outerLabel = _pendingLabel;
        var outerLabelName = _pendingLabelName;
        var outerBrk = _pendingBrk;
        var outerUsed = _pendingBrkUsed;
        _pendingLabel = lbl.Lexeme;
        _pendingLabelName = lbl.Lexeme;
        _pendingBrk = "__brk_" + lbl.Lexeme;
        _pendingBrkUsed = false;
        var inner = ParseStatement();
        var used = _pendingBrkUsed;
        _pendingLabel = outerLabel;
        _pendingLabelName = outerLabelName;
        _pendingBrk = outerBrk;
        _pendingBrkUsed = outerUsed;
        if (!used)
            throw FailAt("parse.parser.unused_label", lbl, lbl.Lexeme);
        return WrapLabelStmt(inner, "__brk_" + lbl.Lexeme, lbl);
    }

    private Statement? TryParseDefinitionOrAssign()
    {
        if (Check(TokenType.Identifier) && NextType() == TokenType.Colon)
        {

            var afterType = SkipTypeAnnotation(2);
            if (afterType >= 0 && TypeAt(afterType) == TokenType.Equal)
                return ParseDefinition();
        }
        else if (Check(TokenType.Identifier) && IsDefinitionOp(NextType()))
        {
            return ParseDefinition();
        }

        if (Check(TokenType.Identifier) && CheckNext(TokenType.Equal))
            return ParseAssignment();

        return null;
    }

    private Statement ParseExpressionStatement()
    {
        _holeCount = 0;
        var startTok = _pos;
        var expr = ParseExpression();

        if (expr is BinaryExpr { Op: ":=", Left: not (IdentifierExpr or MemberAccess) } constraint)
            return ParseConstraintDefinition(constraint, startTok);

        RejectNonLValueAssign(expr);

        if (Check(TokenType.PlusPlus) || Check(TokenType.MinusMinus))
            return ParseIncDec(expr);

        SkipNewlines();
        expr = DesugarHolesIfAny(expr);
        return new ExpressionStatement(expr) { Line = expr.Line, Column = expr.Column };
    }

    private Statement ParseConstraintDefinition(BinaryExpr constraint, int startTok)
    {
        var nm = FirstIdentName(startTok, _pos)
            ?? throw ParseError(Messages.T("parse.parser.need_lvalue"));
        var pat = new NamePattern(nm)
            { Guard = constraint.Left, Line = constraint.Left.Line, Column = constraint.Left.Column };
        return new Destructure([], pat, constraint.Right)
            { Line = constraint.Line, Column = constraint.Column };
    }

    private Statement ParseIncDec(Expression target)
    {
        var op = Peek();
        _pos++;

        if (target is not (IdentifierExpr or MemberAccess))
            throw FailAt("parse.parser.invalid_inc_dec_target", op, op.Lexeme);

        var inc = new UnaryExpr(op.Lexeme, target) { Line = target.Line, Column = target.Column };

        if (!Check(TokenType.Newline) && !Check(TokenType.RightBrace) && !IsAtEnd())
            throw FailAt("parse.parser.inc_dec_needs_terminator", Peek(), op.Lexeme,
                op.Type == TokenType.MinusMinus ? Messages.T("parse.parser.inc_dec_minus_minus_hint") : "");

        SkipNewlines();
        return new ExpressionStatement(inc) { Line = inc.Line, Column = inc.Column };
    }

    private Statement ParseDestructure(List<string> attrs)
    {
        var at = Peek();

        var pattern = ParsePattern();
        RejectBareSub(pattern);

        var typed = pattern.Type is not null;
        var assign = false;
        if (Match(TokenType.ColonEqual))
        {

        }
        else if (Match(TokenType.Equal))
        {

            assign = !typed;
        }
        else

            throw new InvalidOperationException(Messages.T("parse.parser.internal_destructure_needs_assign"));

        var value = ParseHoleExpression();

        if (assign && attrs.Count > 0)
            throw FailAt("parse.pattern.modifier_in_destructuring", at);

        return new Destructure(attrs, pattern, value) { Line = at.Line, Column = at.Column, Assign = assign };
    }
}
