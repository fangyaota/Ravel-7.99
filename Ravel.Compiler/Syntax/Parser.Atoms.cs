namespace Ravel;

using System.Linq;
using Ravel.Runtime;

public partial class Parser
{

    private Expression ParsePrimary(bool bareLambda = true)
    {

        if (Check(TokenType.Identifier) && Peek().Lexeme == "do" && NextType() == TokenType.LeftBrace)
            return Nested(ParseDo);

        if (Check(TokenType.Identifier) && Peek().Lexeme == "by" && NextType() == TokenType.Identifier)
        {
            _pos++;
            return new SlotExpr(ParseMemberChain(ParsePrimary(), Postfix.Full)) { Line = Previous().Line, Column = Previous().Column };
        }

        if (Check(TokenType.At))
            throw ParseError(Messages.T("parse.parser.label_prefix_misplaced"));

        if (IsSectionStart())
        {
            var sym = Peek();
            _pos += 2;
            _holeCount++;
            var hole = new HoleExpr(_holeCount - 1) { Line = sym.Line, Column = sym.Column };

            var arg = ParseCall(Postfix.Bare);
            Expression body = sym.Type == TokenType.Bang
                ? new CallExpr(new MemberAccess(hole, "!"), arg) { Line = sym.Line, Column = sym.Column }
                : new BinaryExpr(hole, sym.Lexeme, arg) { Line = sym.Line, Column = sym.Column };

            return DesugarHoles(body);
        }

        if (Match(TokenType.Tilde))
        {
            BumpExprDepth();
            var tilde = Previous();
            var atom = ParseMemberChain(ParsePrimary(bareLambda: false), Postfix.Bare);
            return Block([new ExpressionStatement(atom) { Line = tilde.Line, Column = tilde.Column }], tilde);
        }

        if (bareLambda && BarePatternLambdaAhead())
            return ParseBarePatternLambda();

        if (Match(TokenType.Number))
        {
            var lexeme = Previous().Lexeme;
            var isFloat = lexeme.Contains('.');
            return new NumberLiteral(lexeme, isFloat)
                { Line = Previous().Line, Column = Previous().Column };
        }

        if (Match(TokenType.String))
        {
            var str = Previous();
            return str.Parts is { } parts
                ? new FStringExpr(FStringParts(parts)) { Line = str.Line, Column = str.Column }
                : new StringLiteral(str.Lexeme) { Line = str.Line, Column = str.Column };
        }

        if (Match(TokenType.Char))
            return new CharLiteral(Previous().Lexeme[0])
                { Line = Previous().Line, Column = Previous().Column };

        if (bareLambda && Check(TokenType.Identifier) && CheckNext(TokenType.Arrow))
            return ParseBareLambda();

        if (Match(TokenType.Identifier))
        {
            var lexeme = Previous().Lexeme;
            if (lexeme == "_" && !_discardIsName)
            {
                _holeCount++;
                return new HoleExpr(_holeCount - 1) { Line = Previous().Line, Column = Previous().Column };
            }

            return new IdentifierExpr(lexeme)
                { Line = Previous().Line, Column = Previous().Column };
        }

        if (Match(TokenType.LeftParen))
            return Nested(MarkParen);

        if (Match(TokenType.LeftBracket))
        {
            int line = Previous().Line, col = Previous().Column;
            return Nested(() =>
            {

                if (TryParseRange(startClosed: true) is { } rng) return rng;

                if (ForAhead())
                {
                    var comp = ParseComprehension(ParseCompHead(), null, CompKind.List);
                    Consume(TokenType.RightBracket, Messages.T("parse.parser.expected_comprehension_terminator", "]"));
                    return comp with { Line = line, Column = col };
                }

                var elements = ParseSpaceSeparatedList(TokenType.RightBracket, "]");
                return new ListLiteral(elements) { Line = line, Column = col };
            });
        }

        if (Match(TokenType.LeftBrace))
            return Nested(ParseBrace);

        throw ParseError(Messages.T("parse.parser.expected_expression", Describe(Peek())));
    }

    private Expression ParseDo()
    {
        var at = Peek();
        _pos++;
        Consume(TokenType.LeftBrace, Messages.T("parse.parser.do_needs_brace"));
        SkipNewlines();

        var stmts = new List<Statement>();
        var outerFlags = _flags;
        _flags = new Dictionary<string, bool>(_flags);
        _doDepth++;
        try
        {
            while (!Check(TokenType.RightBrace) && !IsAtEnd())
            {
                stmts.Add(ParseStatement());
                SkipNewlines();
            }
        }
        finally
        {
            _doDepth--;
            _flags = outerFlags;
        }

        Consume(TokenType.RightBrace, Messages.T("parse.parser.do_end_needs_brace"));
        if (stmts.Count == 0) throw ParseError(Messages.T("parse.parser.empty_do_block"));
        if (stmts[^1] is BindStatement) throw ParseError(Messages.T("parse.parser.do_block_last_not_value"));

        return new DoExpr(stmts) { Line = at.Line, Column = at.Column };
    }

    private string FreshParam() => TempNames.Next("__p", source);

    private static IdentifierExpr ObjectType(Token at) => new("object") { Line = at.Line, Column = at.Column };

    private BlockExpr Block(List<Statement> stmts, Token at)
        => new(stmts) { Line = at.Line, Column = at.Column, Source = source };

    private BlockExpr ParseUserLambdaBody(string what, Token at)
    {
        _returnUsed.Add(false);

        var body = Check(TokenType.LeftBrace) ? ParseMandatoryBlock(what)
                 : Check(TokenType.Tilde) ? (BlockExpr)ParsePrimary()
                 : ParseShorthandBody(at);
        var used = _returnUsed[^1];
        _returnUsed.RemoveAt(_returnUsed.Count - 1);
        if (!used) return body;

        var param = new Parameter("__return", ObjectType(at));
        var lam = new LambdaExpr(param, body) { Line = at.Line, Column = at.Column };
        var call = new CallExpr(new IdentifierExpr("callcc") { Line = at.Line, Column = at.Column }, lam)
            { Line = at.Line, Column = at.Column };
        return Block([new ExpressionStatement(call) { Line = at.Line, Column = at.Column }], at);
    }

    private BlockExpr AsBlock(Expression e, Token at)
        => e is BlockExpr b ? b : Block([new ExpressionStatement(e) { Line = e.Line, Column = e.Column }], at);

    private Expression Nested(Func<Expression> parse)
    {
        if (_depth >= Limits.MaxParseDepth) throw ParseError(Messages.T("parse.parser.expression_nesting_too_deep"));

        _depth++;
        try
        {
            return parse();
        }
        finally
        {
            _depth--;
        }
    }

    private Expression MarkParen() => ParseParen() with { Parenthesized = true };

    private Expression ParseParen()
    {
        int line = Previous().Line, col = Previous().Column;

        if (Match(TokenType.RightParen))
            return ParseUnitParen(line, col);

        if (LooksLikeLambdaParams() || IsLambdaAfterParen())
            return ParseLambdaParen(line, col);

        if (TryParseRange(startClosed: false) is { } rng) return rng;

        return ParseGroupedParen();
    }

    private Expression ParseUnitParen(int line, int col)
    {
        if (!Match(TokenType.Arrow))
            return new VoidLiteral { Line = line, Column = col };

        var body = ParseUserLambdaBody(Messages.T("parse.parser.lambda_body"), Previous());
        var unit = new LiteralPattern(
            new VoidLiteral { Line = line, Column = col },
            new IdentifierExpr("void") { Line = line, Column = col },
            "()") { Line = line, Column = col };

        var whole = new WholePattern(unit) { Line = line, Column = col };
        var param = new Parameter(FreshParam(),
            new IdentifierExpr("object") { Line = line, Column = col }, whole)
        { IgnoreType = GetFlag("IgnoreTypes") };
        return new LambdaExpr(param, body) { Line = line, Column = col };
    }

    private Expression ParseLambdaParen(int line, int col)
    {
        var @params = new List<Parameter>();
        var guard = ParseParamList(@params);

        Consume(TokenType.RightParen, Messages.T("parse.parser.lambda_param_needs", ")"));

        if (GetFlag("IgnoreTypes")) @params = @params.Select(q => q with { IgnoreType = true }).ToList();
        Consume(TokenType.Arrow, Messages.T("parse.parser.lambda_param_needs", "=>"));
        var arrow = Previous();
        var body = ParseUserLambdaBody(Messages.T("parse.parser.lambda_body"), arrow);
        if (guard is not null) body = PrependGuard(body, guard, @params[^1].Name, arrow);

        return BuildLambda(@params, body, line, col);
    }

    private Expression? ParseParamList(List<Parameter> @params)
    {
        while (true)
        {
            if (ParseParamItem(@params, out var guard)) return guard;
        }
    }

    private bool ParseParamItem(List<Parameter> @params, out Expression? guard)
    {
        guard = null;
        var at = Peek();
        var saveAt = _pos;

        var attrs = CollectModifiers();

        if (Check(TokenType.LeftBracket) || Check(TokenType.LeftBrace) || IsLiteralStart()
            || Check(TokenType.LeftParen))
        {
            ParsePatternParam(@params, attrs, at);
            SkipNewlines();
            return !StartsParam();
        }

        var pName = Consume(TokenType.Identifier, Messages.T("parse.parser.lambda_param_needs_name"));

        if (Match(TokenType.Colon))
            ParseTypedParam(@params, pName, attrs);
        else if (Check(TokenType.Identifier) || Check(TokenType.RightParen) || StartsParamGroup(0))
            ParseUntypedParam(@params, pName, attrs);
        else if (Check(TokenType.DictArrow))
        {

            _pos = saveAt;
            ParsePatternParam(@params, attrs, at);
            SkipNewlines();
            return !StartsParam();
        }
        else
        {
            guard = ParseGuardParam(@params, at, saveAt, attrs);
            return true;
        }

        SkipNewlines();
        return !StartsParam();
    }

    private void ParsePatternParam(List<Parameter> @params, List<string>? attrs, Token at)
        => @params.Add(new Parameter(FreshParam(), ObjectType(at), ParsePattern())
            { Attrs = attrs });

    private void ParseTypedParam(List<Parameter> @params, Token name, List<string>? attrs)
        => DeclareParam(@params, new Parameter(name.Lexeme, ParseTypeAnnotation()) { Attrs = attrs });

    private void ParseUntypedParam(List<Parameter> @params, Token name, List<string>? attrs)
        => DeclareParam(@params, new Parameter(name.Lexeme, ObjectType(name)) { Attrs = attrs });

    private void DeclareParam(List<Parameter> @params, Parameter p)
    {
        if (@params.Any(q => q.Name == p.Name))
            throw ParseError(Messages.T("parse.parser.duplicate_parameter_name", p.Name));
        @params.Add(p);
    }

    private Expression ParseGuardParam(List<Parameter> @params, Token at, int saveAt, List<string>? attrs)
    {

        if (attrs is not null)
            throw ParseError(Messages.T("parse.parser.guard_modifier_not_allowed", attrs[0]));

        _pos = saveAt;

        var prevDiscard = _discardIsName;
        _discardIsName = true;
        Expression guard;
        try
        {

            guard = ParsePostfixRest(ParseClimb(Postfix.Bare, 0),
                                     Postfix.PipeOnly);
        }
        finally
        {
            _discardIsName = prevDiscard;
        }

        var nm = FirstIdentName(saveAt, _pos)
            ?? throw new InvalidOperationException(Messages.T("parse.parser.internal_guard_bind_missing"));
        DeclareParam(@params, new Parameter(nm, ObjectType(at)));
        return guard;
    }

    private Expression BuildLambda(List<Parameter> @params, BlockExpr body, int line, int col)
    {
        if (@params.Count == 1)
            return new LambdaExpr(@params[0], body) { Line = line, Column = col };

        Expression result = new LambdaExpr(@params[^1], body) { Line = line, Column = col };
        for (var i = @params.Count - 2; i >= 0; i--)
        {
            var layer = new BlockExpr([new ExpressionStatement(result) { Line = line, Column = col }])
                { Line = line, Column = col, Source = source };
            result = new LambdaExpr(@params[i], layer) { Line = line, Column = col };
        }

        return result;
    }

    private Expression ParseGroupedParen()
    {

        var inner = ParseExpression();
        Consume(TokenType.RightParen, Messages.T("parse.parser.expression_needs_close_paren"));

        return DesugarHolesIfAny(inner);
    }

    private Expression ParseBrace()
    {
        int line = Previous().Line, col = Previous().Column;

        if (Match(TokenType.RightBrace))
            return new SetLiteral([]) { Line = line, Column = col };

        var (arrow, newline) = ScanBraceBody();
        if (arrow) return ParseDict(line, col);
        if (newline)
        {
            var block = ParseBlockStatements();
            return new BlockExpr(block) { Line = line, Column = col, Source = source };
        }

        return ParseSet(line, col);
    }

    private List<FStringPart> FStringParts(IReadOnlyList<StringPart> parts)
    {
        var list = new List<FStringPart>(parts.Count);
        foreach (var p in parts)
            list.Add(p.IsExpr
                ? new FStringPart("", Parser.ParseExpressionSnippet(p.Text, source, p.Line, p.Column))
                : new FStringPart(p.Text, null));
        return list;
    }

    private Expression ParseSet(int line, int col)
    {

        if (ForAhead())
        {
            var comp = ParseComprehension(ParseCompHead(), null, CompKind.Set);
            Consume(TokenType.RightBrace, Messages.T("parse.parser.expected_comprehension_terminator", "}"));
            return comp with { Line = line, Column = col };
        }

        var elements = new List<Expression>();
        while (!Check(TokenType.RightBrace) && !IsAtEnd())
        {
            elements.Add(ParseExpression(Postfix.Bare));
        }

        Consume(TokenType.RightBrace, Messages.T("parse.parser.set_element_needs_close_brace"));
        return new SetLiteral(elements) { Line = line, Column = col };
    }

    private Expression ParseDict(int line, int col)
    {
        var entries = new List<DictEntry>();
        while (true)
        {
            SkipNewlines();
            if (Check(TokenType.RightBrace) || IsAtEnd()) break;

            if (entries.Count == 0 && Check(TokenType.DictArrow))
            {
                Consume(TokenType.DictArrow, Messages.T("parse.parser.dict_key_needs_arrow"));
                SkipNewlines();
                break;
            }

            var key = ParseExpression(Postfix.DictKey);
            Consume(TokenType.DictArrow, Messages.T("parse.parser.dict_key_needs_arrow"));

            if (ForAhead())
            {
                var comp = ParseComprehension(key, ParseCompHead(), CompKind.Dict);
                Consume(TokenType.RightBrace, Messages.T("parse.parser.expected_comprehension_terminator", "}"));
                return comp with { Line = line, Column = col };
            }

            var value = ParseExpression(Postfix.Bare);
            entries.Add(new DictEntry(key, value));
        }

        Consume(TokenType.RightBrace, Messages.T("parse.parser.dict_entry_needs_close_brace"));
        return new DictLiteral(entries) { Line = line, Column = col };
    }

    private Expression ParseBarePatternLambda()
    {
        var at = Peek();
        var pattern = ParsePattern();
        Consume(TokenType.Arrow, Messages.T("parse.parser.pattern_needs_arrow"));
        var arrow = Previous();
        var body = ParseUserLambdaBody(Messages.T("parse.parser.lambda_body"), arrow);
        return new LambdaExpr(new Parameter(FreshParam(), ObjectType(at), pattern), body)
            { Line = at.Line, Column = at.Column };
    }

    private Expression ParseBareLambda()
    {
        var name = Peek();

        if (_pos > 0 && tokens[_pos - 1].Type == TokenType.Colon)
            throw ParseError(Messages.T("parse.parser.bare_lambda_annotation"));
        _pos++;
        Consume(TokenType.Arrow, Messages.T("parse.parser.lambda_param_needs", "=>"));
        var body = ParseUserLambdaBody(Messages.T("parse.parser.lambda_body"), Previous());
        return new LambdaExpr(new Parameter(name.Lexeme, ObjectType(name)), body)
            { Line = name.Line, Column = name.Column };
    }

    private static Expression GuardText(string param, Token at)
        => Call(Call(new MemberAccess(Ident("System", at), "GetExceptionText")
                     { Line = at.Line, Column = at.Column },
                     new StringLiteral("parse.parser.arg_guard_rejected") { Line = at.Line, Column = at.Column }, at),
                new ListLiteral([new StringLiteral(param) { Line = at.Line, Column = at.Column }])
                { Line = at.Line, Column = at.Column }, at);

    private BlockExpr PrependGuard(BlockExpr body, Expression guard, string param, Token at)
    {

        var isTypeError = new BinaryExpr(Ident("e", at), ":", Ident("TypeError", at))
            { Line = at.Line, Column = at.Column };
        var rethrow = Call(new MemberAccess(Ident("System", at), "Unhandled")
            { Line = at.Line, Column = at.Column }, Ident("e", at), at);
        var handlerBody = Call(Call(isTypeError, AsBlock(Ident("false", at), at), at),
                               AsBlock(rethrow, at), at);
        var caught = new LambdaExpr(new Parameter("e", Ident("Exception", at)),
                                    AsBlock(handlerBody, at))
            { Line = at.Line, Column = at.Column, Sugar = true };
        var checkedOk = Call(Call(Ident("try", at), AsBlock(guard, at), at), caught, at);

        var rejected = Call(Ident("reject", at),
                            Call(Ident("TypeError", at),
                                 GuardText(param, at),
                                 at), at);
        var gated = Call(Call(checkedOk, AsBlock(new NumberLiteral("0") { Line = at.Line, Column = at.Column }, at), at),
                         AsBlock(rejected, at), at);

        var stmts = new List<Statement> { new ExpressionStatement(gated) { Line = at.Line, Column = at.Column } };
        stmts.AddRange(body.Statements);
        return Block(stmts, at);
    }

    private BlockExpr ParseShorthandBody(Token at)
    {
        var e = ParseHoleExpression(skipNewlines: false);
        return Block([new ExpressionStatement(e) { Line = e.Line, Column = e.Column }], at);
    }

    private BlockExpr ParseMandatoryBlock(string context)
    {
        int line = Previous().Line, col = Previous().Column;
        Consume(TokenType.LeftBrace, Messages.T("parse.parser.context_needs_open_brace", context));

        if (!AnyNewlineBeforeClose(TokenType.RightBrace))
            throw ParseError(Messages.T("parse.parser.expected_block", context));
        var stmts = ParseBlockStatements();
        return new BlockExpr(stmts) { Line = line, Column = col, Source = source };
    }

    private Expression? TryParseRange(bool startClosed)
    {

        if (!HasDotDotAhead()) return null;

        var save = _pos;
        int loopDepth = _loops.Count;
        try
        {

            var lo = Check(TokenType.DotDot) ? null : ParseExpression();
            var dot = Peek();
            if (!Match(TokenType.DotDot))
            {
                _pos = save;
                if (_loops.Count > loopDepth) _loops.RemoveRange(loopDepth, _loops.Count - loopDepth);
                return null;
            }

            var hi = Check(TokenType.RightBracket) || Check(TokenType.RightParen)
                ? null
                : ParseExpression();

            bool endClosed;
            if (Match(TokenType.RightBracket)) endClosed = true;
            else if (Match(TokenType.RightParen)) endClosed = false;
            else
            {
                _pos = save;
                if (_loops.Count > loopDepth) _loops.RemoveRange(loopDepth, _loops.Count - loopDepth);
                return null;
            }

            return new RangeExpr(lo, hi, startClosed, endClosed)
            {
                Line = lo?.Line ?? hi?.Line ?? dot.Line,
                Column = lo?.Column ?? hi?.Column ?? dot.Column,
            };
        }
        catch (SyntaxException)
        {
            _pos = save;
            if (_loops.Count > loopDepth) _loops.RemoveRange(loopDepth, _loops.Count - loopDepth);
            return null;
        }
    }

    private List<Expression> ParseSpaceSeparatedList(TokenType closing, string closingName)
    {
        var list = new List<Expression>();
        if (Match(closing)) return list;

        while (true)
        {
            list.Add(ParseExpression(Postfix.Bare));
            if (Match(closing)) return list;
            if (Check(TokenType.Comma))
                throw ParseError(Messages.T("parse.parser.comma_not_allowed"));
            if (Match(TokenType.Newline)) continue;
            if (IsAtEnd())
                throw ParseError(Messages.T("parse.parser.expected_list_terminator", closingName));
        }
    }

    private List<Statement> ParseBlockStatements()
    {
        SkipNewlines();

        if (Previous().Type == TokenType.Newline && Check(TokenType.RightBrace))
        {
            var at = Previous();
            _pos++;
            return [new ExpressionStatement(new LiteralExpr(VoidVal.Instance) { Line = at.Line, Column = at.Column })
                { Line = at.Line, Column = at.Column }];
        }

        var list = new List<Statement>();

        var outerDo = _doDepth;
        var outerFlags = _flags;
        _flags = new Dictionary<string, bool>(_flags);
        _doDepth = 0;
        try
        {
            while (!Check(TokenType.RightBrace) && !IsAtEnd())
            {
                list.Add(ParseStatement());
                SkipNewlines();
            }
        }
        finally
        {
            _doDepth = outerDo;
            _flags = outerFlags;
        }

        Consume(TokenType.RightBrace, Messages.T("parse.parser.block_needs_close_brace"));

        if (list.Count == 0)

            throw new InvalidOperationException(Messages.T("parse.parser.internal_empty_block"));

        return list;
    }
}
