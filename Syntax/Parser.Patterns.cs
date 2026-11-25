namespace Ravel;

using System.Linq;
using Ravel.Runtime;

// 模式 — 解构目标长什么样（名字 / 位置 / 字面量 / 列表 / 字典 / 成员）
public partial class Parser
{
    private bool LooksLikePatternDestructure()
    {
        // `k -> v := e`：不带括号的箭头模式，后面跟 `:=` / `=` 才算解构
        if (Peek().Type == TokenType.Identifier && TypeAt(1) == TokenType.DictArrow)
            return ScanDepthZero(_pos + 2, static t => t.Type is TokenType.ColonEqual or TokenType.Equal,
                                 stopAtNewline: true) >= 0;

        if (Peek().Type is not (TokenType.LeftBracket or TokenType.LeftBrace or TokenType.LeftParen))
            return false;

        // '(' 只是分组，里面仍是模式
        var off = SkipBalanced(0);
        if (off < 0) return false;
        if (TypeAt(off) == TokenType.ColonEqual) return true;
        // 括号后跟 '=' 是解构赋值：名字必须已存在
        if (TypeAt(off) == TokenType.Equal) return true;

        // `[a b] |> f := e`：'|>' 后挂整块条件
        if (TypeAt(off) == TokenType.PipeInto)
            return ScanDepthZero(_pos + off + 1, static t => t.Type == TokenType.ColonEqual, stopAtNewline: true) >= 0;

        if (TypeAt(off) != TokenType.Colon) return false;
        var after = SkipTypeAnnotation(off + 1);
        return after >= 0 && TypeAt(after) is TokenType.Equal or TokenType.ColonEqual;
    }

    // 不并进 ScanDepthZero:那个问的是"本层有没有某个 token",这个要的是"配好对之后停在哪儿"
    private int SkipBalanced(int off)
    {
        var depth = 0;
        while (true)
        {
            switch (TypeAt(off))
            {
                case TokenType.EndOfFile: return -1;
                case TokenType.LeftParen:
                case TokenType.LeftBracket:
                case TokenType.LeftBrace:
                    depth++;
                    break;
                case TokenType.RightParen:
                case TokenType.RightBracket:
                case TokenType.RightBrace:
                    if (--depth == 0) return off + 1;
                    break;
            }
            off++;
        }
    }

    // 这些是这一格收尾或下一格开头
    private bool EndsThisPart()
        => Check(TokenType.Colon) || Check(TokenType.Identifier) || Check(TokenType.DotDot)
        || Check(TokenType.LeftBracket) || Check(TokenType.LeftBrace)
        || Check(TokenType.RightBracket) || Check(TokenType.RightBrace)
        || Check(TokenType.RightParen)             // 分组收尾
        || Check(TokenType.ColonEqual)             // `p := 子模式`
        || Check(TokenType.Equal)                  // `{新名 = 成员名}`
        || Check(TokenType.PipeInto)               // '|>' 归 ParsePattern
        || Check(TokenType.DictArrow)             // `k -> v` 归 ParsePattern
        || Check(TokenType.Number) || Check(TokenType.String)   // 字面量的下一格
        || Check(TokenType.LeftParen)              // `()` 是下一格的分组
        || Check(TokenType.Newline) || IsAtEnd();

    private bool IsLiteralStart()
        => Check(TokenType.Number) || Check(TokenType.String) || Check(TokenType.Char)
        || (Check(TokenType.LeftParen) && TypeAt(1) == TokenType.RightParen)   // `()`,不是 `(f x)`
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
            TokenType.String => "\"" + raw + "\"",     // 词法存的是解码后的值
            TokenType.Char => "'" + raw + "'",
            _ => (neg ? "-" : "") + raw,
        };
        var domain = kind switch
        {
            TokenType.String => "string",
            TokenType.Char => "char",
            TokenType.LeftParen => "void",
            TokenType.Identifier => "bool",              // `true` / `false`
            _ => "INumber",
        };
        var value = neg ? new UnaryExpr("-", lit) { Line = at.Line, Column = at.Column } : lit;
        return new LiteralPattern(value, new IdentifierExpr(domain) { Line = at.Line, Column = at.Column }, text)
            { Line = at.Line, Column = at.Column };
    }

    private bool LooksLikeDictEntry()
    {
        var off = 0;
        switch (TypeAt(off))
        {
            case TokenType.String or TokenType.Number or TokenType.Identifier: off++; break;
            case TokenType.LeftParen when TypeAt(1) == TokenType.RightParen: off += 2; break;   // `()`
            case TokenType.Minus when TypeAt(1) == TokenType.Number: off += 2; break;           // `-1`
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
            key = new UnaryExpr("-", ParsePrimary(bareLambda: false)) { Line = at.Line, Column = at.Column };
        else
            key = ParsePrimary(bareLambda: false);
        while (Match(TokenType.Dot))
            key = new MemberAccess(key, ParseMemberName()) { Line = at.Line, Column = at.Column };
        return key;
    }

    private Pattern ParsePattern()
    {
        _patternDepth++;
        try { return ParsePatternHere(); }
        finally { _patternDepth--; }
    }

    private int _patternDepth;

    // `a -> b -> c` 右结合：一层只吃一格，右边再走一遍
    private Pattern ParseArrowChain()
    {
        var left = ParsePatternBare();
        if (!Match(TokenType.DictArrow)) return left;
        return new ListPattern([left, ParseArrowChain()]) { Line = left.Line, Column = left.Column };
    }

    private Pattern ParsePatternHere()
    {
        // 每一格也能写修饰符，和外层叠加
        var attrs = CollectModifiers();

        var p = ParsePatternBare();
        if (attrs is not null) p = p with { Attrs = attrs };
        // `k -> v` 就是 `[k v]`：两格列表模式。右边自己还能再写 `->`（右结合）
        if (Match(TokenType.DictArrow))
            p = new ListPattern([p, ParseArrowChain()]) { Line = p.Line, Column = p.Column };
        if (Match(TokenType.Colon))
            p = p with { Type = ParseTypeAnnotation(), IgnoreType = _ignoreTypes };
        else if (_ignoreTypes)
            p = p with { IgnoreType = true };
        // `|>` 贴刚结束的那一格
        if (Match(TokenType.PipeInto))
            p = p with { When = ParseClimb(Postfix.Bare, 0) };

        // 值和拆法都要：约束本身说明这是定义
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
        // 字面量那一格：要求等于它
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
        Consume(TokenType.RightBracket, "列表模式末尾需要 ']'");
        // `[]` 是零格：要求它是空的
        EnsureRestIsLast(parts);
        return new ListPattern(parts) { Line = at.Line, Column = at.Column };
    }

    // 成员名和字典项不许混，两套取法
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
        Consume(TokenType.RightBrace, "模式末尾需要 '}'");
        if (entries.Count > 0) return new DictPattern(entries) { Line = at.Line, Column = at.Column };
        if (names.Count == 0) throw ParseError(Messages.T("parse.pattern.empty_brace_pattern"));
        return new MemberPattern(names) { Line = at.Line, Column = at.Column };
    }

    private DictPatEntry ParseDictEntry(Token at)
    {
        var key = ParseDictKey();
        Consume(TokenType.DictArrow, "字典项的键后面需要 '->'");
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

        // `{新名 = 成员名}`：右边是成员名，不是子模式
        // 右边取成员不算声明，挂修饰符会静默丢掉
        if (n.Sub is not NamePattern { Sub: null, Member: null, Type: null, Guard: null, When: null } sel
            || sel.Attrs is not null)
            throw ParseError(Messages.T("parse.pattern.expected_member_name"));
        return n with { Member = sel.Name, Sub = null };
    }

    private Pattern ParseRestPattern(Token at)
    {
        var n = Consume(TokenType.Identifier, "'..' 后面要跟个名字（`..rest` —— 名字自己起）");
        // '..' 后要真名字，'_' 是占位记号
        if (n.Lexeme == "_")
            throw ParseError(Messages.T("parse.parser.need_lvalue"));
        return new RestPattern(n.Lexeme) { Line = at.Line, Column = at.Column };
    }

    // 括号只是分组，连套几层折成一层
    private Pattern ParseGroupPattern()
    {
        var open = Previous();
        var inner = ParsePattern();
        Consume(TokenType.RightParen, "模式括号没闭上");
        return inner is WholePattern ? inner : new WholePattern(inner) { Line = open.Line, Column = open.Column };
    }

    private Pattern ParseNamePattern(Token at)
    {
        var saveAt = _pos;
        var name = Consume(TokenType.Identifier, "模式里要写一个名字、`_`、`..名字`、还是一个字面量（`1` / \"看\" / `()` / `true`）");

        // 名字后紧跟 '[' 或 '.' 就是位置
        if (name.Lexeme != "_" && AdjacentToPrevious()
            && (Check(TokenType.LeftBracket) || Check(TokenType.Dot)))
            return ParsePlacePattern(at, saveAt);

        if (name.Lexeme == "_")
        {
            // '_' 什么也不绑，挂不了东西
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

    // 带条件的一格：取条件里最左的名字
    private Pattern ParseGuardedNamePattern(Token at, int saveAt)
    {
        _pos = saveAt;
        var from = _pos;
        var guard = ParseClimb(Postfix.Bare, 0);
        // 到不了:这一格是从"已经吃下一个标识符"的地方进来的,条件里最左边一定有名字可绑。
        if (FirstIdentName(from, _pos) is not { } nm)
            throw new InvalidOperationException("引擎内部:守卫那一格找不到可绑的名字");
        return new NamePattern(nm) { Guard = guard, Line = at.Line, Column = at.Column };
    }

    private void EnsureRestIsLast(List<Pattern> parts)
    {
        for (var i = 0; i < parts.Count - 1; i++)
            if (parts[i] is RestPattern)
                throw new SyntaxException(Messages.T("parse.pattern.rest_not_last"),
                    new SourceSpot(source, parts[i].Line, parts[i].Column));
    }

    // 运算符符号本身就是成员名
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
