namespace Ravel;

using System.Linq;
using Ravel.Runtime;

public partial class Parser
{
    private bool LooksLikePatternDestructure()
    {

        if (Peek().Type == TokenType.Identifier && TypeAt(1) == TokenType.DictArrow)
            return ScanDepthZero(_pos + 2, static t => t.Type is TokenType.ColonEqual or TokenType.Equal,
                                 stopAtNewline: true) >= 0;

        if (Peek().Type is not (TokenType.LeftBracket or TokenType.LeftBrace or TokenType.LeftParen))
            return false;

        var off = SkipBalanced(0);
        if (off < 0) return false;
        if (TypeAt(off) == TokenType.ColonEqual) return true;

        if (TypeAt(off) == TokenType.Equal) return true;

        if (TypeAt(off) == TokenType.PipeInto)
            return ScanDepthZero(_pos + off + 1, static t => t.Type == TokenType.ColonEqual, stopAtNewline: true) >= 0;

        if (TypeAt(off) != TokenType.Colon) return false;
        var after = SkipTypeAnnotation(off + 1);
        return after >= 0 && TypeAt(after) is TokenType.Equal or TokenType.ColonEqual;
    }

    private int SkipBalanced(int off)
    {
        var walk = new BracketWalk(tokens, _pos + off, 0, stopAtNewline: false);
        while (walk.MoveNext())
        {
            if (walk.Step == BracketStep.Close && walk.Depth == 0) return walk.Index - _pos + 1;
        }

        return -1;
    }

    private bool EndsThisPart()
        => Check(TokenType.Colon) || Check(TokenType.Identifier) || Check(TokenType.DotDot)
        || Check(TokenType.LeftBracket) || Check(TokenType.LeftBrace)
        || Check(TokenType.RightBracket) || Check(TokenType.RightBrace)
        || Check(TokenType.RightParen)
        || Check(TokenType.ColonEqual)
        || Check(TokenType.Equal)
        || Check(TokenType.PipeInto)
        || Check(TokenType.DictArrow)
        || Check(TokenType.Number) || Check(TokenType.String)
        || Check(TokenType.LeftParen)
        || Check(TokenType.Newline) || IsAtEnd();

    private bool IsLiteralStart()
        => Check(TokenType.Number) || Check(TokenType.String) || Check(TokenType.Char)
        || (Check(TokenType.LeftParen) && TypeAt(1) == TokenType.RightParen)
        || (Check(TokenType.Identifier) && Peek().Lexeme is "true" or "false");

    private Pattern ParseLiteralPattern()
    {
        var at = Peek();
        var neg = Match(TokenType.Minus);
        var kind = Peek().Type;
        var raw = Peek().Lexeme;
        var lit = ParsePrimary(bareLambda: false);

        var text = kind switch
        {
            TokenType.LeftParen => "()",
            TokenType.String => "\"" + raw + "\"",
            TokenType.Char => "'" + raw + "'",
            _ => (neg ? "-" : "") + raw,
        };
        var domain = kind switch
        {
            TokenType.String => "string",
            TokenType.Char => "char",
            TokenType.LeftParen => "void",
            TokenType.Identifier => "bool",
            _ => "INumber",
        };
        var value = neg
            ? lit is NumberLiteral number && !number.Lexeme.StartsWith('-')
                ? NegativeLiteral(number, at)
                : new UnaryExpr("-", lit) { Line = at.Line, Column = at.Column }
            : lit;
        return new LiteralPattern(value, new IdentifierExpr(domain) { Line = at.Line, Column = at.Column }, text)
            { Line = at.Line, Column = at.Column };
    }

    private bool LooksLikeDictEntry()
    {
        var off = 0;
        switch (TypeAt(off))
        {
            case TokenType.String or TokenType.Number or TokenType.Identifier: off++; break;
            case TokenType.LeftParen when TypeAt(1) == TokenType.RightParen: off += 2; break;
            case TokenType.Minus when TypeAt(1) == TokenType.Number: off += 2; break;
            default: return false;
        }
        while (TypeAt(off) == TokenType.Dot && TypeAt(off + 1) == TokenType.Identifier) off += 2;
        return TypeAt(off) == TokenType.DictArrow;
    }

    private Expression ParseDictKey()
    {
        var at = Peek();
        Expression key;
        if (Match(TokenType.Minus))
        {
            var lit = ParsePrimary(bareLambda: false);
            key = lit is NumberLiteral number && !number.Lexeme.StartsWith('-')
                ? NegativeLiteral(number, at)
                : new UnaryExpr("-", lit) { Line = at.Line, Column = at.Column };
        }
        else
            key = ParsePrimary(bareLambda: false);
        while (Match(TokenType.Dot))
            key = new MemberAccess(key, ParseMemberName()) { Line = at.Line, Column = at.Column };
        return key;
    }

    private Pattern ParsePattern()
    {
        _patternDepth++;
        try
        {
            if (_patternDepth > Limits.MaxParseDepth)
                throw ParseError(Messages.T("parse.parser.pattern_nesting_too_deep"));
            return ParsePatternHere();
        }
        finally { _patternDepth--; }
    }

    private int _patternDepth;

    private Pattern ParseArrowChain()
    {
        var left = ParsePatternBare();
        if (!Match(TokenType.DictArrow)) return left;
        return new ListPattern([left, ParseArrowChain()]) { Line = left.Line, Column = left.Column };
    }

    private Pattern ParsePatternHere()
    {

        var attrs = CollectModifiers();

        var p = ParsePatternBare();
        if (attrs is not null) p = p with { Attrs = attrs };

        if (Match(TokenType.DictArrow))
            p = new ListPattern([p, ParseArrowChain()]) { Line = p.Line, Column = p.Column };
        if (Match(TokenType.Colon))
            p = p with { Type = ParseTypeAnnotation(), IgnoreType = GetFlag("IgnoreTypes") };
        else if (GetFlag("IgnoreTypes"))
            p = p with { IgnoreType = true };

        if (Match(TokenType.PipeInto))
            p = p with { When = ParseClimb(Postfix.Bare, 0) };

        if (_patternDepth > 1 && p is NamePattern np
            && (Check(TokenType.ColonEqual) || Check(TokenType.Equal)))
        {
            _pos++;
            p = np with { Sub = ParsePattern() };
        }
        return p;
    }

    private Pattern ParsePatternBare()
    {
        var at = Peek();

        if (Match(TokenType.LeftBracket)) return ParseListPattern(at);
        if (Match(TokenType.LeftBrace)) return ParseBracePattern(at);
        if (Match(TokenType.DotDot)) return ParseRestPattern(at);

        if (IsLiteralStart() || Check(TokenType.Minus)) return ParseLiteralPattern();
        if (Match(TokenType.LeftParen)) return ParseGroupPattern();

        return ParseNamePattern(at);
    }

    private Pattern ParseListPattern(Token at)
    {
        var parts = new List<Pattern>();
        while (!Check(TokenType.RightBracket) && !IsAtEnd())
        {
            var part = ParsePattern();
            RejectBareSub(part);
            parts.Add(part);
            SkipNewlines();
        }
        Consume(TokenType.RightBracket, Messages.T("parse.pattern.list_needs_close_bracket"));

        EnsureRestIsLast(parts);
        return new ListPattern(parts) { Line = at.Line, Column = at.Column };
    }

    private Pattern ParseBracePattern(Token at)
    {
        var names = new List<NamePattern>();
        var entries = new List<DictPatEntry>();
        while (!Check(TokenType.RightBrace) && !IsAtEnd())
        {
            if (LooksLikeDictEntry())
            {
                if (names.Count > 0)
                    throw ParseError(Messages.T("parse.pattern.object_members_then_dict_entries"));
                entries.Add(ParseDictEntry(at));
            }
            else
            {
                if (entries.Count > 0)
                    throw ParseError(Messages.T("parse.pattern.dict_entries_then_object_members"));
                names.Add(ParseMemberEntry());
            }
            SkipNewlines();
        }
        Consume(TokenType.RightBrace, Messages.T("parse.pattern.needs_close_brace"));
        if (entries.Count > 0) return new DictPattern(entries) { Line = at.Line, Column = at.Column };
        if (names.Count == 0) throw ParseError(Messages.T("parse.pattern.empty_brace_pattern"));
        return new MemberPattern(names) { Line = at.Line, Column = at.Column };
    }

    private DictPatEntry ParseDictEntry(Token at)
    {
        var key = ParseDictKey();
        Consume(TokenType.DictArrow, Messages.T("parse.pattern.dict_key_needs_arrow"));
        var sub = ParsePattern();
        RejectBareSub(sub);
        return new DictPatEntry(key, sub) { Line = at.Line, Column = at.Column };
    }

    private NamePattern ParseMemberEntry()
    {
        if (Check(TokenType.Identifier) && Peek().Lexeme == "_")
            throw ParseError(Messages.T("parse.pattern.no_underscore_member"));
        if (ParsePattern() is not NamePattern n)
            throw ParseError(Messages.T("parse.pattern.expected_member_name"));

        if (n.Sub is null) return n;

        if (n.Sub is not NamePattern { Sub: null, Member: null, Type: null, Guard: null, When: null } sel
            || sel.Attrs is not null)
            throw ParseError(Messages.T("parse.pattern.expected_member_name"));
        return n with { Member = sel.Name, Sub = null };
    }

    private Pattern ParseRestPattern(Token at)
    {
        var n = Consume(TokenType.Identifier, Messages.T("parse.pattern.rest_needs_name"));

        if (n.Lexeme == "_")
            throw ParseError(Messages.T("parse.parser.need_lvalue"));
        return new RestPattern(n.Lexeme) { Line = at.Line, Column = at.Column };
    }

    private Pattern ParseGroupPattern()
    {
        var open = Previous();
        var inner = ParsePattern();
        Consume(TokenType.RightParen, Messages.T("parse.pattern.unclosed_paren"));
        return inner is WholePattern ? inner : new WholePattern(inner) { Line = open.Line, Column = open.Column };
    }

    private Pattern ParseNamePattern(Token at)
    {
        var saveAt = _pos;
        var name = Consume(TokenType.Identifier, Messages.T("parse.pattern.expected_pattern"));

        if (name.Lexeme != "_" && GluedToPrev()
            && (Check(TokenType.LeftBracket) || Check(TokenType.Dot)))
            return ParsePlacePattern(at, saveAt);

        if (name.Lexeme == "_")
        {

            if (Check(TokenType.Colon) || Check(TokenType.PipeInto) || !EndsThisPart())
                throw ParseError(Messages.T("parse.pattern.wildcard_cannot_be_annotated"));
            return new SkipPattern { Line = at.Line, Column = at.Column };
        }

        if (EndsThisPart())
            return new NamePattern(name.Lexeme) { Line = at.Line, Column = at.Column };

        return ParseGuardedNamePattern(at, saveAt);
    }

    private Pattern ParsePlacePattern(Token at, int saveAt)
    {
        _pos = saveAt;
        var place = ParseClimb(Postfix.Bare, 0);
        if (place is IndexExpr or MemberAccess)
            return new PlacePattern(place) { Line = at.Line, Column = at.Column };
        throw ParseError(Messages.T("parse.parser.need_lvalue"));
    }

    private Pattern ParseGuardedNamePattern(Token at, int saveAt)
    {
        _pos = saveAt;
        var from = _pos;
        var guard = ParseClimb(Postfix.Bare, 0);

        if (FirstIdentName(from, _pos) is not { } nm)
            throw new InvalidOperationException(Messages.T("parse.parser.internal_guard_bind_missing"));
        return new NamePattern(nm) { Guard = guard, Line = at.Line, Column = at.Column };
    }

    private void EnsureRestIsLast(List<Pattern> parts)
    {
        for (var i = 0; i < parts.Count - 1; i++)
            if (parts[i] is RestPattern)
                throw FailAt("parse.pattern.rest_not_last",
                    new SourceSpot(source, parts[i].Line, parts[i].Column));
    }

    private string ParseMemberName()
    {
        if (Check(TokenType.Identifier) || IsOperatorToken(Peek().Type))
        {
            _pos++;
            return Previous().Lexeme;
        }

        throw ParseError(Messages.T("parse.parser.expected_member_name_after_dot"));
    }
}
