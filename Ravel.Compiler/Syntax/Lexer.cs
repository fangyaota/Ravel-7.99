namespace Ravel;

using Ravel.Runtime;

public class Lexer(string source, string? file = null)
{
    private int _pos;
    private int _line = 1;
    private int _col = 1;

    private readonly List<TokenType> _groups = [];

    private bool NewlineCounts()
        => _groups.Count == 0 || _groups[^1] == TokenType.LeftBrace;

    private void TrackGroup(TokenType t)
    {
        if (t is TokenType.LeftParen or TokenType.LeftBracket or TokenType.LeftBrace or TokenType.AttributeOpen)
            _groups.Add(t);
        else if (t is TokenType.RightParen or TokenType.RightBracket or TokenType.RightBrace
                 && _groups.Count > 0)
            _groups.RemoveAt(_groups.Count - 1);
    }

    public List<(int Start, int Length)> Comments { get; } = [];

    public List<Token> Tokenize()
    {
        var tokens = new List<Token>();

        while (_pos < source.Length)
        {
            char c = Peek();

            if (char.IsWhiteSpace(c) && c != '\n')
            {
                Advance();
                continue;
            }

            if (EmitNewline(tokens, c)) continue;

            if (c == ';')
            {
                int line = _line, col = _col;
                Advance();
                if (NewlineCounts())
                    tokens.Add(new Token(TokenType.Newline, ";", line, col, 1));
                continue;
            }

            if (EmitCommentOrDirective(tokens, c)) continue;

            if (EmitQuoteOperator(tokens, c)) continue;

            if (MatchMultiChar(tokens)) continue;

            if (SingleCharOps.TryGetValue(c, out var single))
            {
                int line = _line, col = _col;
                Advance();
                tokens.Add(new Token(single, c.ToString(), line, col, 1));
                TrackGroup(single);
                continue;
            }

            if (EmitWordOrLiteral(tokens, c)) continue;

            if (c == '$')
                throw new SyntaxException(Messages.T("parse.lexer.dollar_only_in_string"),
                    new SourceSpot(file, _line, _col));

            if (c == '?')
                throw new SyntaxException(Messages.T("parse.lexer.question_only_in_chain"),
                    new SourceSpot(file, _line, _col));

            throw new SyntaxException(Messages.T("parse.lexer.unexpected_char", c), new SourceSpot(file, _line, _col));
        }

        StripLeadingInfixNewlines(tokens);

        tokens.Add(new Token(TokenType.EndOfFile, "", _line, _col, 0));
        return tokens;
    }

    private bool EmitNewline(List<Token> tokens, char c)
    {
        if (c != '\n') return false;

        int startLine = _line;
        while (_pos < source.Length && source[_pos] == '\n')
        {
            Advance();
            _line++;
            _col = 1;
        }

        if (LeadingDotAhead(out var dotLine, out var dotCol)
            && (tokens.Count == 0
                || tokens[^1].Type is not (TokenType.Newline or TokenType.PipeInto)))
            tokens.Add(new Token(TokenType.PipeInto, "|>", dotLine, dotCol, 2));
        else if (NewlineCounts() && (tokens.Count == 0 || tokens[^1].Type != TokenType.PipeInto))
            tokens.Add(new Token(TokenType.Newline, "\\n", _line - 1, 1, _line - startLine));
        return true;
    }

    private bool EmitQuoteOperator(List<Token> tokens, char c)
    {
        if (c != '\'') return false;
        if (_pos + 1 >= source.Length) return false;
        char op = source[_pos + 1];
        if (op is not ('-' or '+')) return false;
        if (_pos + 2 < source.Length && source[_pos + 2] == '\'') return false;

        int line = _line, col = _col;
        Advance();
        Advance();
        tokens.Add(new Token(TokenType.Identifier, "'" + op, line, col, 2));
        return true;
    }

    private bool EmitCommentOrDirective(List<Token> tokens, char c)
    {
        if (c != '#') return false;

        // #[ 是属性开头，不是注释：名字、值与 ] 照常按 token 走。
        if (_pos + 1 < source.Length && source[_pos + 1] == '[')
        {
            tokens.Add(new Token(TokenType.AttributeOpen, "#[", _line, _col, 2));
            TrackGroup(TokenType.AttributeOpen);
            _pos += 2;
            _col += 2;
            return true;
        }

        int at = _pos;
        while (_pos < source.Length && source[_pos] != '\n')
            _pos++;
        var text = source[at.._pos];
        Comments.Add((at, _pos - at));
        _col += text.Length;
        return true;
    }

    private bool EmitWordOrLiteral(List<Token> tokens, char c)
    {

        if (c is >= '0' and <= '9')
        {
            tokens.Add(ReadNumber());
            return true;
        }

        if (c == '"' && _pos + 2 < source.Length && source[_pos + 1] == '"' && source[_pos + 2] == '"')
        {
            tokens.Add(ReadRawString());
            return true;
        }

        if (c == 'f' && _pos + 1 < source.Length && source[_pos + 1] == '"'
            && !(_pos + 3 < source.Length && source[_pos + 2] == '"' && source[_pos + 3] == '"'))
        {
            int fLine = _line, fCol = _col;
            _pos++;
            _col++;
            var fstr = ReadString(fstring: true);
            tokens.Add(fstr.At(fLine, fCol, fstr.Length + 1));
            return true;
        }

        if (c == '"')
        {
            tokens.Add(ReadString());
            return true;
        }

        if (c == '\'')
        {
            tokens.Add(ReadChar());
            return true;
        }

        if (!IsIdentStart(c)) return false;
        tokens.Add(ReadIdentifier());
        return true;
    }

    private static void StripLeadingInfixNewlines(List<Token> tokens)
    {
        for (var i = tokens.Count - 1; i > 0; i--)
            if (tokens[i - 1].Type == TokenType.Newline
                && tokens[i - 1].Lexeme != ";"
                && Parser.IsInfixOperator(tokens[i])
                && (i + 1 >= tokens.Count
                    || tokens[i + 1].Type is not (TokenType.ColonEqual or TokenType.ColonColonEqual
                                                or TokenType.Equal or TokenType.Colon)))
                tokens.RemoveAt(i - 1);
    }

    private bool LeadingDotAhead(out int line, out int col)
    {
        var i = _pos;
        var l = _line;
        var c = _col;
        while (i < source.Length)
        {
            var ch = source[i];
            if (ch is ' ' or '\t' or '\r') { i++; c++; continue; }
            if (ch == '\n') { i++; l++; c = 1; continue; }
            if (ch == '#')
            {
                if (i + 1 < source.Length && source[i + 1] == '[')
                {
                    i += 2;
                    c += 2;
                    while (i < source.Length && source[i] != ']' && source[i] != '\n') { i++; c++; }
                    if (i < source.Length && source[i] == ']') { i++; c++; }
                    continue;
                }

                while (i < source.Length && source[i] != '\n') { i++; c++; }
                continue;
            }
            break;
        }

        line = l;
        col = c;
        if (i >= source.Length) return false;
        if (source[i] == '?') return i + 1 < source.Length && source[i + 1] == '.';
        return source[i] == '.'
            && (i + 1 >= source.Length || (source[i + 1] != '.' && !char.IsDigit(source[i + 1])));
    }

    private static readonly Dictionary<char, TokenType> SingleCharOps = new()
    {
        ['~'] = TokenType.Tilde,
        [':'] = TokenType.Colon,
        ['='] = TokenType.Equal,
        ['<'] = TokenType.Less,
        ['>'] = TokenType.Greater,
        ['@'] = TokenType.At,
        ['+'] = TokenType.Plus,
        ['-'] = TokenType.Minus,
        ['*'] = TokenType.Star,
        ['/'] = TokenType.Slash,
        ['%'] = TokenType.Percent,
        ['&'] = TokenType.And,
        ['^'] = TokenType.Caret,
        ['!'] = TokenType.Bang,
        ['('] = TokenType.LeftParen,
        [')'] = TokenType.RightParen,
        ['['] = TokenType.LeftBracket,
        [']'] = TokenType.RightBracket,
        ['{'] = TokenType.LeftBrace,
        ['}'] = TokenType.RightBrace,
        [','] = TokenType.Comma,
        ['.'] = TokenType.Dot,
        ['|'] = TokenType.Pipe,
    };

    private static readonly (string Text, TokenType Type)[] MultiCharOps =
    [

        (":<", TokenType.BindArrow),
        (":>", TokenType.Supertype),
        ("<:", TokenType.Subtype),
        (":=", TokenType.ColonEqual),
        ("::=", TokenType.ColonColonEqual),
        ("::", TokenType.ColonColon),
        ("=>", TokenType.Arrow),
        ("===", TokenType.EqualEqualEqual),
        ("==", TokenType.EqualEqual),
        ("!==", TokenType.NotEqualEqual),
        ("!=", TokenType.NotEqual),

        ("<<<", TokenType.RotateLeft),
        (">>>", TokenType.RotateRight),
        ("<<", TokenType.ShiftLeft),
        (">>", TokenType.ShiftRight),
        ("<=", TokenType.LessEqual),
        ("<|", TokenType.PipeLeft),
        ("|>", TokenType.PipeInto),
        (">=", TokenType.GreaterEqual),
        ("&&", TokenType.AndAnd),
        ("||", TokenType.OrOr),

        ("->", TokenType.DictArrow),
        ("++", TokenType.PlusPlus),
        ("--", TokenType.MinusMinus),
        ("+=", TokenType.PlusEqual),
        ("-=", TokenType.MinusEqual),

        ("**=", TokenType.StarStarEqual),
        ("**", TokenType.StarStar),
        ("*=", TokenType.StarEqual),
        ("/=", TokenType.SlashEqual),
        ("%=", TokenType.PercentEqual),

        ("??=", TokenType.CoalesceEqual),
        ("??", TokenType.Coalesce),
        ("?.", TokenType.QuestionDot),

        ("..", TokenType.DotDot),
    ];

    private bool MatchMultiChar(List<Token> tokens)
    {
        var c = Peek();
        foreach (var (text, type) in MultiCharOps)
            if (text[0] == c && TryMatch(text, type, tokens))
                return true;

        return false;
    }

    private bool TryMatch(string s, TokenType type, List<Token> tokens)
    {
        if (_pos + s.Length > source.Length) return false;
        for (int i = 0; i < s.Length; i++)
            if (source[_pos + i] != s[i])
                return false;

        int line = _line, col = _col;
        for (int i = 0; i < s.Length; i++) Advance();
        tokens.Add(new Token(type, s, line, col, s.Length));
        return true;
    }

    private char Peek() => source[_pos];

    private void Advance()
    {
        _pos++;
        _col++;
    }

    private static bool IsIdentStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsIdentChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private Token ReadNumber()
    {
        int start = _pos, line = _line, col = _col;

        SyntaxException Bad(string text)
            => new(Messages.T("parse.lexer.invalid_number", text), new SourceSpot(file, line, col));

        SyntaxException BadDigit(char c, int radix, string text)
            => new(Messages.T("parse.lexer.invalid_number_digit", c, radix), new SourceSpot(file, line, col));

        string TextFrom(int from)
        {
            int end = Math.Min(from, source.Length);
            while (end < source.Length
                   && (char.IsLetterOrDigit(source[end]) || source[end] is '_' or '.' or '+' or '-'))
                end++;
            return source[start..end];
        }

        static bool IsDigitFor(char c, int radix) => radix switch
        {
            2 => c is '0' or '1',
            8 => c is >= '0' and <= '7',
            10 => c is >= '0' and <= '9',
            16 => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F',
            _ => false,
        };

        bool IdentCharAt(int at)
            => at < source.Length && IsIdentChar(source[at]);

        bool ConsumeDigits(int radix)
        {
            bool any = false, lastDigit = false;
            while (_pos < source.Length)
            {
                char c = source[_pos];
                if (c == '_')
                {
                    if (!lastDigit || _pos + 1 >= source.Length || !IsDigitFor(source[_pos + 1], radix))
                        throw Bad(TextFrom(_pos));
                    _pos++;
                    lastDigit = false;
                    continue;
                }

                if (IsDigitFor(c, radix))
                {
                    _pos++;
                    any = true;
                    lastDigit = true;
                    continue;
                }

                break;
            }

            return any;
        }

        if (source[_pos] == '0' && _pos + 1 < source.Length
            && source[_pos + 1] is 'x' or 'X' or 'b' or 'B' or 'o' or 'O')
        {
            char prefix = source[_pos + 1];
            int radix = prefix is 'x' or 'X' ? 16 : prefix is 'b' or 'B' ? 2 : 8;
            _pos += 2;
            if (!ConsumeDigits(radix))
            {
                if (_pos < source.Length && char.IsLetterOrDigit(source[_pos]))
                    throw BadDigit(source[_pos], radix, TextFrom(_pos));
                throw Bad(TextFrom(_pos));
            }

            if (_pos < source.Length && (char.IsLetterOrDigit(source[_pos]) || source[_pos] == '_'))
            {
                char c = source[_pos];
                if (c is 'i' or 'n')
                {
                    if (IdentCharAt(_pos + 1)) throw Bad(TextFrom(_pos));
                    _pos++;
                }
                else if (char.IsLetterOrDigit(c))
                    throw BadDigit(c, radix, TextFrom(_pos));
                else
                    throw Bad(TextFrom(_pos));
            }
        }
        else
        {
            ConsumeDigits(10);
            if (_pos + 1 < source.Length && source[_pos] == '.' && IsDigitFor(source[_pos + 1], 10))
            {
                _pos++;
                ConsumeDigits(10);
            }

            if (_pos < source.Length && source[_pos] is 'e' or 'E')
            {
                int next = _pos + 1;
                if (next < source.Length && source[next] is '+' or '-')
                    next++;
                if (next >= source.Length || !IsDigitFor(source[next], 10))
                    throw Bad(TextFrom(_pos));
                _pos = next;
                ConsumeDigits(10);
            }

            if (_pos + 1 < source.Length && source[_pos] == '.' && IsDigitFor(source[_pos + 1], 10))
                throw Bad(TextFrom(_pos));

            if (_pos < source.Length && (char.IsLetter(source[_pos]) || source[_pos] == '_'))
            {
                char c = source[_pos];
                if (c is 'i' or 'f' or 'n')
                {
                    if (IdentCharAt(_pos + 1)) throw Bad(TextFrom(_pos));
                    _pos++;
                }
                else
                    throw Bad(TextFrom(_pos));
            }
        }

        string num = source[start.._pos];
        _col += _pos - start;
        return new Token(TokenType.Number, num, line, col, _pos - start);
    }

    private Token ReadString(bool fstring = false)
    {
        int start = _pos, line = _line, col = _col;
        Advance();
        var sb = new System.Text.StringBuilder();
        List<StringPart>? parts = null;
        int litLine = _line, litCol = _col;

        void FlushLiteral()
        {
            if (parts == null) return;
            parts.Add(new StringPart(sb.ToString(), IsExpr: false, litLine, litCol));
            sb.Clear();
        }

        while (_pos < source.Length && source[_pos] != '"')
        {
            char c = source[_pos];

            if (fstring ? c == '{' : c == '$' && _pos + 1 < source.Length && source[_pos + 1] == '{')
            {
                if (fstring && _pos + 1 < source.Length && source[_pos + 1] == '{')
                {
                    sb.Append('{');
                    _pos += 2;
                    _col += 2;
                    continue;
                }

                parts ??= [];
                FlushLiteral();
                _pos += fstring ? 1 : 2;
                _col += fstring ? 1 : 2;

                int exprLine = _line, exprCol = _col;
                var text = ReadBracedInterpolation(line, col);
                parts.Add(new StringPart(text, IsExpr: true, exprLine, exprCol));
                litLine = _line;
                litCol = _col;
                continue;
            }

            if (fstring && c == '}' && _pos + 1 < source.Length && source[_pos + 1] == '}')
            {
                sb.Append('}');
                _pos += 2;
                _col += 2;
                continue;
            }

            if (c == '\\' && _pos + 1 < source.Length)
            {

                _pos++;
                _col += 2;
                var esc = source[_pos];
                sb.Append(esc switch
                {
                    'n' => "\n",
                    't' => "\t",
                    'r' => "\r",
                    '\\' => "\\",
                    '"' => "\"",
                    '$' => "$",

                    '{' when fstring => "{",
                    '}' when fstring => "}",

                    _ => "\\" + esc,
                });
            }
            else
            {
                if (c == '\n') { _line++; _col = 1; }
                else _col++;
                sb.Append(c);
            }

            _pos++;
        }

        if (_pos >= source.Length)
            throw new SyntaxException(Messages.T("parse.lexer.unterminated_string", "\""), new SourceSpot(file, line, col));

        Advance();
        FlushLiteral();

        return new Token(TokenType.String, sb.ToString(), line, col, _pos - start) { Parts = parts };
    }

    private Token ReadRawString()
    {
        int start = _pos, line = _line, col = _col;
        _pos += 3;
        _col += 3;

        int probe = _pos;
        while (probe < source.Length && source[probe] is ' ' or '\t') probe++;
        if (probe < source.Length && source[probe] == '\n')
        {
            _pos = probe + 1;
            _line++;
            _col = 1;
        }
        else if (probe + 1 < source.Length && source[probe] == '\r' && source[probe + 1] == '\n')
        {
            _pos = probe + 2;
            _line++;
            _col = 1;
        }

        int contentStart = _pos;

        int close = -1;
        for (int i = _pos; i + 2 < source.Length; i++)
        {
            if (source[i] == '"' && source[i + 1] == '"' && source[i + 2] == '"')
            {
                close = i;
                break;
            }
        }

        if (close < 0)
            throw new SyntaxException(Messages.T("parse.lexer.unterminated_raw_string"), new SourceSpot(file, line, col));

        int lineStart = close == 0 ? 0 : source.LastIndexOf('\n', close - 1) + 1;
        string before = source[lineStart..close];
        bool ownLine = before.All(ch => ch is ' ' or '\t');

        string body = source[contentStart..close].Replace("\r\n", "\n");
        string text = StripRawIndent(body, ownLine ? before : "", ownLine, line, col);

        _pos = contentStart;
        while (_pos < close + 3)
        {
            if (source[_pos] == '\n') { _line++; _col = 1; } else _col++;
            _pos++;
        }

        return new Token(TokenType.String, text, line, col, _pos - start);
    }

    private string StripRawIndent(string raw, string indent, bool ownLine, int line, int col)
    {

        if (ownLine)
        {
            int cut = raw.LastIndexOf('\n');
            raw = cut >= 0 ? raw[..cut] : "";
        }

        if (raw.Length == 0) return "";

        var rows = raw.Split('\n');
        if (indent.Length > 0)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i].StartsWith(indent)) rows[i] = rows[i][indent.Length..];
                else if (rows[i].Trim().Length != 0)
                    throw new SyntaxException(Messages.T("parse.lexer.raw_string_indent_too_shallow"),
                        new SourceSpot(file, line, col));
            }
        }

        return string.Join('\n', rows);
    }

    private string ReadBracedInterpolation(int strLine, int strCol)
    {
        int start = _pos, depth = 0;
        while (_pos < source.Length)
        {
            char c = source[_pos];
            if (c == '"')
            {

                if (_pos + 2 < source.Length && source[_pos + 1] == '"' && source[_pos + 2] == '"')
                {
                    _pos += 3; _col += 3;
                    while (_pos + 2 < source.Length &&
                           !(source[_pos] == '"' && source[_pos + 1] == '"' && source[_pos + 2] == '"'))
                    {
                        if (source[_pos] == '\n') { _line++; _col = 1; } else _col++;
                        _pos++;
                    }
                    if (_pos + 2 >= source.Length) break;
                    _pos += 3; _col += 3;
                    continue;
                }

                _pos++; _col++;
                while (_pos < source.Length && source[_pos] != '"')
                {
                    if (source[_pos] == '\\') { _pos++; _col++; }
                    _pos++; _col++;
                }
                if (_pos >= source.Length) break;
                _pos++; _col++;
                continue;
            }

            if (c == '\'')
            {
                _pos++; _col++;
                while (_pos < source.Length && source[_pos] != '\'')
                {
                    if (source[_pos] == '\\') { _pos++; _col++; }
                    _pos++; _col++;
                }
                if (_pos >= source.Length) break;
                _pos++; _col++;
                continue;
            }

            if (c == '{') depth++;
            else if (c == '}' && depth == 0)
            {
                var text = source[start.._pos];
                _pos++; _col++;
                return text;
            }
            else if (c == '}') depth--;

            if (c == '\n') { _line++; _col = 1; } else _col++;
            _pos++;
        }

        throw new SyntaxException(Messages.T("parse.lexer.unterminated_interpolation"), new SourceSpot(file, strLine, strCol));
    }

    private Token ReadChar()
    {
        int start = _pos, line = _line, col = _col;
        Advance();

        if (_pos >= source.Length || source[_pos] == '\n')
            throw new SyntaxException(Messages.T("parse.lexer.unterminated_char"), new SourceSpot(file, line, col));
        if (source[_pos] == '\'')
            throw new SyntaxException(Messages.T("parse.lexer.empty_char"), new SourceSpot(file, line, col));

        char value;
        if (source[_pos] == '\\' && _pos + 1 < source.Length)
        {
            _pos++;
            _col++;
            var esc = source[_pos];
            if (esc is not ('n' or 't' or 'r' or '\\' or '\'' or '"' or '0'))
                throw new SyntaxException(Messages.T("parse.lexer.unknown_char_escape",esc),
                    new SourceSpot(file, line, col));
            value = esc switch
            {
                'n' => '\n',
                't' => '\t',
                'r' => '\r',
                '\\' => '\\',
                '\'' => '\'',
                '"' => '"',
                _ => '\0',
            };
        }
        else
        {
            value = source[_pos];
        }

        Advance();
        if (_pos >= source.Length || source[_pos] != '\'')
            throw new SyntaxException(Messages.T("parse.lexer.char_literal_too_long"),
                new SourceSpot(file, line, col));
        Advance();
        return new Token(TokenType.Char, value.ToString(), line, col, _pos - start);
    }

    private Token ReadIdentifier()
    {
        int start = _pos, line = _line, col = _col;
        while (_pos < source.Length && IsIdentChar(source[_pos]))
            _pos++;
        string word = source[start.._pos];

        _col += (_pos - start);

        return new Token(TokenType.Identifier, word, line, col, _pos - start);
    }
}
