namespace Ravel;

using System.Linq;
using Ravel.Runtime;

public partial class Parser
{
    // 语句
    // init 不是修饰符，是构造器名字
    private static bool IsMod(string kw) => Attr.All.Contains(kw);

    private bool IsSectionStart()
        => IsOperatorToken(Peek().Type)
           && _pos + 1 < tokens.Count && tokens[_pos + 1].Type == TokenType.Dot;

    // 能当运算符用的 token:运算符定义(`+ := …`)、运算符当槽名、一节的开头(`+.2`)都查这一张。
    // ':' 也在表里 —— 它平时是类型判断(`a : b`),但上面那几处认的是同一个形状,没为它开特例。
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
        [ObjectVal.ThisTypeMember, ObjectVal.BlockMember, Attr.Core];

    private int _doDepth;

    private sealed class LoopCtx
    {
        public string? Label;
        public string Brk = "";
        public string Cont = "";
        public bool BrkUsed;
        public bool ContUsed;
        public int BodySeen;      // 走到第几个实参了
        public int BodyAt = 2;    // 体是第几个实参（while 2、Foreach 1）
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
            throw new SyntaxException(
                label is null
                    ? "'break' / 'continue' 得写在循环里（`while` / `.Foreach`，或者带标签的语句）"
                    : $"找不到标签 '{label}' 标的那个循环",
                new SourceSpot(source, kw.Line, kw.Column));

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

    // 只看 token 分派，各形自己成句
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

    // 开关语句：改掉开关，不产出代码
    private Statement? TryParseDirectiveStatement()
    {
        if (!Check(TokenType.Directive)) return null;
        var at = Peek();
        TakeDirective();
        SkipNewlines();
        return new DirectiveStatement("#" + at.Lexeme) { Line = at.Line, Column = at.Column };
    }

    // ':<' 只在 do 块里有意义
    private Statement? TryParseBindStatement()
    {
        if (!IsBindStart()) return null;
        if (_doDepth == 0) throw ParseError(Messages.T("parse.parser.return_bind_outside_do"));

        var name = Consume(TokenType.Identifier, "需要变量名");
        Consume(TokenType.BindArrow, "需要 ':<'");
        _holeCount = 0;
        var monad = ParseExpression();
        SkipNewlines();
        if (HasHoles(monad)) monad = DesugarHoles(monad);
        SkipNewlines();
        return new BindStatement(name.Lexeme, monad) { Line = name.Line, Column = name.Column };
    }

    // 运算符定义：`+ := f` / `+ = f`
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
            // 下个是定义符 → 它是名字，不是修饰符
            if (IsDefinitionOp(NextType())) break;
            _pos++;
            attrs.Add(kw);
        }
        return attrs;
    }

    // 修饰符、解构、换槽、定义都在这一段
    private Statement? TryParseModifiedStatement()
    {
        var attrs = CollectStatementModifiers();

        if (LooksLikePatternDestructure())
            return ParseDestructure(attrs);

        if (attrs.Count == 0) return null;

        // `by a = X` 换槽；只有单独一个 by 走这条
        if (attrs.Count == 1 && attrs.Contains(Attr.By) && IsSlotAssignStart())
            return ParseSlotAssign();

        // 取槽是表达式，语句开头没地方落脚
        if (attrs.Contains(Attr.By) && Check(TokenType.Identifier) && CheckNext(TokenType.Dot))
            throw ParseError(Messages.T("parse.parser.slot_read_not_statement"));

        // `readonly x := 1` 或 `readonly := 1`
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

    // return 是上下文关键字，只在语句开头认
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
        if (value is not null && HasHoles(value)) value = DesugarHoles(value);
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

    // '@名字' 给语句起名；前缀换过，':' 已归类型判断
    private Statement ParseLabeledStatement()
    {
        _pos++;
        var lbl = Consume(TokenType.Identifier, "'@' 后面需要标签名");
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
            throw new SyntaxException(
                Messages.T("parse.parser.unused_label",lbl.Lexeme),
                new SourceSpot(source, lbl.Line, lbl.Column));
        return WrapLabelStmt(inner, "__brk_" + lbl.Lexeme, lbl);
    }

    private Statement? TryParseDefinitionOrAssign()
    {
        if (Check(TokenType.Identifier) && NextType() == TokenType.Colon)
        {
            // ':' 也可能只是类型判断，后面跟 '=' 才是定义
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

        // 紧贴着刚算完的表达式看，不跨换行
        if (Check(TokenType.PlusPlus) || Check(TokenType.MinusMinus))
            return ParseIncDec(expr);

        SkipNewlines();
        if (HasHoles(expr)) expr = DesugarHoles(expr);
        return new ExpressionStatement(expr) { Line = expr.Line, Column = expr.Column };
    }

    // `a == 1 = e`：左边是条件，绑给条件里最左的名字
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
            throw new SyntaxException(
                Messages.T("parse.parser.invalid_inc_dec_target",op.Lexeme),
                new SourceSpot(source, op.Line, op.Column));

        var inc = new UnaryExpr(op.Lexeme, target) { Line = target.Line, Column = target.Column };

        // 不报错的话 `a--b` 会被静默读成两条语句
        if (!Check(TokenType.Newline) && !Check(TokenType.RightBrace) && !IsAtEnd())
            throw new SyntaxException(
                $"'{op.Lexeme}' 后面得收尾 —— `a{op.Lexeme}b` 会被读成 `a{op.Lexeme}` 和 `b` 两条语句"
                + (op.Type == TokenType.MinusMinus
                    ? "（连着写两个负号的话，中间那个空格不能省：`a - -b`）"
                    : ""),
                new SourceSpot(source, Peek().Line, Peek().Column));

        SkipNewlines();
        return new ExpressionStatement(inc) { Line = inc.Line, Column = inc.Column };
    }

    // by 在这儿是建槽：修饰符摊到每个名字
    private Statement ParseDestructure(List<string> attrs)
    {
        var at = Peek();

        var pattern = ParsePattern();
        RejectBareSub(pattern);

        var typed = pattern.Type is not null;
        var assign = false;
        if (Match(TokenType.ColonEqual))
        {
            // 定义
        }
        else if (Match(TokenType.Equal))
        {
            // 不带注解的 '=' 是解构赋值
            assign = !typed;
        }
        else
            // 到不了:进 ParseDestructure 之前,LooksLikePatternDestructure 的前瞻已经要求
            // 括号后面是 ':=' / '=' / ': 类型 =' 三者之一。
            throw new InvalidOperationException("引擎内部:解构后面既不是 '=' 也不是 ':='");

        _holeCount = 0;
        var value = ParseExpression();
        SkipNewlines();
        if (HasHoles(value)) value = DesugarHoles(value);

        if (assign && attrs.Count > 0)
            throw new SyntaxException(Messages.T("parse.pattern.modifier_in_destructuring"),
                new SourceSpot(source, at.Line, at.Column));

        return new Destructure(attrs, pattern, value) { Line = at.Line, Column = at.Column, Assign = assign };
    }
}
