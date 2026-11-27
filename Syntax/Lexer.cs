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
        if (t is TokenType.LeftParen or TokenType.LeftBracket or TokenType.LeftBrace)
            _groups.Add(t);
        else if (t is TokenType.RightParen or TokenType.RightBracket or TokenType.RightBrace
                 && _groups.Count > 0)
            _groups.RemoveAt(_groups.Count - 1);   // 对不上的闭合(本来就是语法错)就当没这层
    }

    public List<(int Start, int Length)> Comments { get; } = [];

    public List<Token> Tokenize()
    {
        var tokens = new List<Token>();

        while (_pos < source.Length)
        {
            char c = Peek();

            // 空白（空格、tab 等，但不包括换行）
            if (char.IsWhiteSpace(c) && c != '\n')
            {
                Advance();
                continue;
            }

            // 换行 → Newline token(连着几个换行合成一个,所以它的跨度是那几个字符)
            if (EmitNewline(tokens, c)) continue;

            // 分号 → 视作换行
            if (c == ';')
            {
                int line = _line, col = _col;
                Advance();
                if (NewlineCounts())
                    tokens.Add(new Token(TokenType.Newline, ";", line, col, 1));
                continue;
            }

            // 注释 # 到行尾 —— 除非它是一条开关（`#ignoreTypes true`）
            if (EmitCommentOrDirective(tokens, c)) continue;

            // 反引号 + 运算符 → 一个标识符 token,词素就是 "`-" / "`+" / "`!"
            // 它是"前缀运算符也走成员表"的写法(`x.`- ()`),名字带反引号,才不跟二元的 `-` 抢槽。
            if (EmitBacktickOperator(tokens, c)) continue;

            // ========== 多字符运算符 ==========
            if (MatchMultiChar(tokens)) continue;

            // ========== 单字符 ==========

            if (SingleCharOps.TryGetValue(c, out var single))
            {
                int line = _line, col = _col;
                Advance();
                tokens.Add(new Token(single, c.ToString(), line, col, 1));
                TrackGroup(single);
                continue;
            }

            // 数字 / 字符串 / 字符 / 标识符
            if (EmitWordOrLiteral(tokens, c)) continue;

            // `$` 落到这儿 = 写到**字符串外面**来了。它的地盘只剩插值那一处,
            // 所以直说清楚,顺带把"想封右边该写什么"一并告诉他 —— 比"未预期的字符"有用。
            if (c == '$')
                throw new SyntaxException(Messages.T("parse.lexer.dollar_only_in_string"),
                    new SourceSpot(file, _line, _col));

            // 单个 `?` 落到这儿说明后面没跟 `.` / `?`。这套语言没有三目,
            // 直说它只在三条里出现,比"未预期的字符"有用。
            if (c == '?')
                throw new SyntaxException(Messages.T("parse.lexer.question_only_in_chain"),
                    new SourceSpot(file, _line, _col));

            throw new SyntaxException(Messages.T("parse.lexer.unexpected_char", c), new SourceSpot(file, _line, _col));
        }

        // **行首是二元运算符 → 那个换行不算数**(上一句自己接下去),见 StripLeadingInfixNewlines
        StripLeadingInfixNewlines(tokens);

        tokens.Add(new Token(TokenType.EndOfFile, "", _line, _col, 0));
        return tokens;
    }

    // 换行 → Newline token(连着几个换行合成一个,所以它的跨度是那几个字符)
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

        // **行首是 `.` → 这个换行当 `|>` 用**(`f x y` 换行 `.a` ≡ `f x y |> .a`)。
        // 只在词法这一层动手:下游本来就认得 `|>`,而 `|>` 对 `.成员` 的规矩正是
        // "挂到左边那条值上" —— 于是 `xs.Map (…)` 换行 `.Sum ()` 是整条的成员,
        // 不必再立一套"挂到某个实参"的重挂。括号里的换行本来不发 token,这里一样认。
        if (LeadingDotAhead(out var dotLine, out var dotCol)
            && (tokens.Count == 0
                || tokens[^1].Type is not (TokenType.Newline or TokenType.PipeInto)))
            tokens.Add(new Token(TokenType.PipeInto, "|>", dotLine, dotCol, 2));
        else if (NewlineCounts() && (tokens.Count == 0 || tokens[^1].Type != TokenType.PipeInto))
            tokens.Add(new Token(TokenType.Newline, "\\n", _line - 1, 1, _line - startLine));
        return true;
    }

    // 反引号 + 一个运算符字符 → 标识符 token(词素含反引号)。目前只收单字符的前缀op,
    // 形状刚好与 `!` / `-` / `+` 这些前缀用法对上;要多收一个符号,往下面那张表里加。
    private bool EmitBacktickOperator(List<Token> tokens, char c)
    {
        if (c != '`') return false;
        if (_pos + 1 >= source.Length) return false;
        char op = source[_pos + 1];
        if (op is not ('-' or '+' or '!')) return false;

        int line = _line, col = _col;
        Advance();
        Advance();
        tokens.Add(new Token(TokenType.Identifier, "`" + op, line, col, 2));
        return true;
    }

    // 注释 # 到行尾 —— 除非它是一条开关（`#ignoreTypes true`）
    private bool EmitCommentOrDirective(List<Token> tokens, char c)
    {
        if (c != '#') return false;

        int start = _pos;
        while (_pos < source.Length && source[_pos] != '\n')
            _pos++;
        var text = source[start.._pos];
        if (DirectiveValue(text) is { } value)
            tokens.Add(new Token(TokenType.Directive, value, _line, _col, text.Length));
        else
            Comments.Add((start, _pos - start));
        // 整段注释都算走过(和 `ReadNumber` / `ReadIdentifier` 一个口径):吃掉的每个字符
        // 都该进列号,否则以注释结尾的文件里,EOF 那枚 token 的列还停在 `#` 上
        _col += text.Length;
        return true;
    }

    // 数字 / 原始串 / f-string / 普通串 / 字符 / 标识符 —— 谁先谁后有讲究,见各条注释
    private bool EmitWordOrLiteral(List<Token> tokens, char c)
    {
        // 数字
        if (char.IsDigit(c))
        {
            tokens.Add(ReadNumber());
            return true;
        }

        // 原始字符串 `"""…"""`。**要排在普通字符串前面** ——
        // 不然开头那两下先被当成空串 `""` 吃掉,后面剩个孤零零的引号。
        if (c == '"' && _pos + 2 < source.Length && source[_pos + 1] == '"' && source[_pos + 2] == '"')
        {
            tokens.Add(ReadRawString());
            return true;
        }

        // f-string:`f"…"`。前缀**紧贴**引号 —— `f "x"` 仍然是"拿 f 去叫 x",
        // 中间那个空格就是分水岭。`f"""…"""` 不认(原始字符串里 `{` 不该有身份)。
        if (c == 'f' && _pos + 1 < source.Length && source[_pos + 1] == '"'
            && !(_pos + 3 < source.Length && source[_pos + 2] == '"' && source[_pos + 3] == '"'))
        {
            int fLine = _line, fCol = _col;
            _pos++;                                  // 吃掉前缀,引号留给 ReadString
            _col++;
            var fstr = ReadString(fstring: true);
            tokens.Add(fstr.At(fLine, fCol, fstr.Length + 1));
            return true;
        }

        // 字符串
        if (c == '"')
        {
            tokens.Add(ReadString());
            return true;
        }

        // 字符
        if (c == '\'')
        {
            tokens.Add(ReadChar());
            return true;
        }

        // 标识符 / 关键字
        if (!IsIdentStart(c)) return false;
        tokens.Add(ReadIdentifier());
        return true;
    }

    // **行首是二元运算符 → 那个换行不算数**(上一句自己接下去)。
    //
    // 为什么在这一层、而不是解析器里:换行一旦发出去,表达式就收了尾 —— 再想让
    // "上一句"接着长,得回退重读一整条语句(那正是这门语言最怕的那种翻倍)。
    // 在**发 token 之前**抽掉,下游一个字都不用改。
    //
    // 只管**真换行**:`;` 是**明写的**分隔符,它后面写运算符是另一回事(照旧报错)。
    // 括号里的换行本来就不算数(见 `NewlineCounts`),走不到这儿。
    //
    // 从后往前走:抽掉一格不会打乱还没看的那几格的编号。
    // **运算符定义不算**:`< := f` 那种,打头就是运算符,可那是它在**定义**
    // (见 `ParseOperatorDefinition` 的四种收尾:`:=` / `::=` / `: 注解 =` / `:: 注解 =`)。
    // 判据往后多看一枚 —— 运算符后面紧跟定义符/注解符的,就是那种,不能接上一行。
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

    // 这个换行之后(跳过空行、缩进、注释行)是不是一行以 `.成员` 开头。
    // `..`(区间)和 `.5`(数字)不算;只看一个字符,不解词。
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

    // ==================== helpers ====================

    // 单字符 → token。谁该在表里、谁不该,和下面那张多字符表是一套(漏了的会掉到
    // "未预期的字符"那一句)
    private static readonly Dictionary<char, TokenType> SingleCharOps = new()
    {
        ['~'] = TokenType.Tilde,       // `~x` = `{x;}`（见 ParsePrimary 里那一支）
        [':'] = TokenType.Colon,
        ['='] = TokenType.Equal,
        ['<'] = TokenType.Less,
        ['>'] = TokenType.Greater,
        ['@'] = TokenType.At,          // 标签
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
        // `:<` / `:>` 得排在 `:` 前面(单字符那批在另一个表里)
        (":<", TokenType.BindArrow),
        (":>", TokenType.Supertype),
        ("<:", TokenType.Subtype),
        (":=", TokenType.ColonEqual),
        ("::=", TokenType.ColonColonEqual),
        ("::", TokenType.ColonColon),
        ("=>", TokenType.Arrow),
        ("===", TokenType.EqualEqualEqual),   // 得排在 `==` 前面,否则读成 `==` + `=`
        ("==", TokenType.EqualEqual),
        ("!==", TokenType.NotEqualEqual),     // 同理,排在 `!=` 前面
        ("!=", TokenType.NotEqual),
        // 三个尖的排在两个尖的前面(`<<<` 别被读成 `<<` + `<`)
        ("<<<", TokenType.RotateLeft),
        (">>>", TokenType.RotateRight),
        ("<<", TokenType.ShiftLeft),
        (">>", TokenType.ShiftRight),
        ("<=", TokenType.LessEqual),
        ("<|", TokenType.PipeLeft),
        ("|>", TokenType.PipeInto),      // 和 `<|` 是一对:那个封右,这个封左
        (">=", TokenType.GreaterEqual),
        ("&&", TokenType.AndAnd),
        ("||", TokenType.OrOr),
        // `++` / `--` —— 语句级的糖(见 Parser.Statements 的 ParseIncDec)。
        // **代价写在文档里**:`a - -b` 不写空格就成了 `a--` `b`,所以连着写两个负号时
        // 中间那个空格不能省(C 也是一样)。
        // `->` 字典的键值分隔符。它和 `--` 不前缀冲突(`--` 后面跟的不是 `>`),
        // 但 **`-->` 会读成 `--` + `>`** —— C 也是这个脾气,连着写时留空格。
        ("->", TokenType.DictArrow),
        ("++", TokenType.PlusPlus),
        ("--", TokenType.MinusMinus),
        ("+=", TokenType.PlusEqual),
        ("-=", TokenType.MinusEqual),
        // `**=` 得排在 `**` 前面(前缀相同的,长的先试)—— 和 `??=` 先于 `??` 一个道理
        ("**=", TokenType.StarStarEqual),
        ("**", TokenType.StarStar),
        ("*=", TokenType.StarEqual),
        ("/=", TokenType.SlashEqual),
        ("%=", TokenType.PercentEqual),
        // `?` 这一族(空值那三条):`??=` 排在 `??` 前面,`?.` 自成一对;
        // 单独的 `?` 不是这套语言里的东西(没有三目),见单字符表后面那句
        ("??=", TokenType.CoalesceEqual),
        ("??", TokenType.Coalesce),
        ("?.", TokenType.QuestionDot),
        // 两个点连写 = **区间**的分隔符(`[1..3]` / `(3..5)`)—— 得排在单字符 `.` 前面。
        // 数字那边不受影响:`ReadNumber` 只在 `.` 后面跟数字时才当小数点,
        // 所以 `1..3` 读成 `1` + `..` + `3`,而 `1.5` 还是 real、`a.b` 还是取成员
        ("..", TokenType.DotDot),
    ];

    // `#ignore-types true|false` / `#more-control-flow true|false`
    // —— 名字后面得是空白,值只认这两种;别的 `#` 行仍是注释。
    private static readonly string[] DirectiveNames = ["ignore-types", "more-control-flow"];

    private static string? DirectiveValue(string text)
    {
        var body = text[1..].TrimStart();
        foreach (var name in DirectiveNames)
        {
            if (!body.StartsWith(name)) continue;
            var rest = body[name.Length..];
            if (rest.Length > 0 && !char.IsWhiteSpace(rest[0])) continue;
            rest = rest.Trim();
            if (rest is "true" or "false") return name + " " + rest;
        }

        return null;
    }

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
        while (_pos < source.Length && char.IsDigit(source[_pos]))
            _pos++;
        if (_pos < source.Length && source[_pos] == '.' && _pos + 1 < source.Length && char.IsDigit(source[_pos + 1]))
        {
            _pos++;
            while (_pos < source.Length && char.IsDigit(source[_pos]))
                _pos++;
        }

        // 类型后缀:`2n` 大整数 / `3i` 普通整数 / `2.5f` 浮点(见 NumberLiteral.Suffix)。
        // **要吞得干净才算**:后面再跟标识符字符就不是后缀(所以 `0if`、`2not x` 照旧读成
        // "数字 + 标识符",一个字都没变);`2n` 后面跟 `)` `.` `[` 空格这些才算数。
        if (_pos < source.Length && source[_pos] is 'n' or 'i' or 'f' &&
            (_pos + 1 >= source.Length || !IsIdentChar(source[_pos + 1])))
            _pos++;

        string num = source[start.._pos];
        _col += (_pos - start);
        return new Token(TokenType.Number, num, line, col, _pos - start);
    }

    private Token ReadString(bool fstring = false)
    {
        int start = _pos, line = _line, col = _col;
        Advance(); // skip "
        var sb = new System.Text.StringBuilder();
        List<StringPart>? parts = null;                 // 有插值才建
        int litLine = _line, litCol = _col;             // 当前**字面量段**的起点

        void FlushLiteral()
        {
            if (parts == null) return;
            parts.Add(new StringPart(sb.ToString(), IsExpr: false, litLine, litCol));
            sb.Clear();
        }

        while (_pos < source.Length && source[_pos] != '"')
        {
            char c = source[_pos];

            // 插值。两种糖纸,同一颗糖:
            //   `"…${表达式}…"` —— `$` 后面不是 `{` 就是字面量(`"$5"` 不用转义)
            //   `f"…{表达式}…"` —— `{` 就是插值(`{{` / `}}` 才是字面量花括号)
            // 要 `${` 本身,写 `\${`(f-string 里要 `{`,写 `\{` 或 `{{`)。
            if (fstring ? c == '{' : c == '$' && _pos + 1 < source.Length && source[_pos + 1] == '{')
            {
                if (fstring && _pos + 1 < source.Length && source[_pos + 1] == '{')
                {
                    sb.Append('{');                      // `{{` = 一个真的花括号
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

            // `}}` = 一个字面量的右花括号(和 `{{` 成对)。单个 `}` 也当字面量 ——
            // 这里不学 Python 那样报错,少一处让人踩的地方。
            if (fstring && c == '}' && _pos + 1 < source.Length && source[_pos + 1] == '}')
            {
                sb.Append('}');
                _pos += 2;
                _col += 2;
                continue;
            }

            if (c == '\\' && _pos + 1 < source.Length)
            {
                // 转义。以前只找下一个引号,于是字符串里根本放不进 `"`——
                // `"say \"hi\""` 会被当成两个串,再报「未预期的字符」。
                _pos++;
                _col++;
                var esc = source[_pos];
                sb.Append(esc switch
                {
                    'n' => "\n",
                    't' => "\t",
                    'r' => "\r",
                    '\\' => "\\",
                    '"' => "\"",
                    '$' => "$",          // 插值记号本身
                    // f-string 里花括号有身份,想写字面量就转义(`{{` 也行)
                    '{' when fstring => "{",
                    '}' when fstring => "}",
                    // 不认识的转义原样保留,免得把已有文本里的反斜杠吃掉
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

        // 走到源码末尾还没见着收尾的引号 —— **报错**,别把剩下的全吞成一个字符串。
        // 从前是静默接受:`print "abc` 会把换行和后面的代码一起吞进去、打印出 abc,
        // 少打一个引号的人看不出自己错了。
        if (_pos >= source.Length)
            throw new SyntaxException(Messages.T("parse.lexer.unterminated_string", "\""), new SourceSpot(file, line, col));

        Advance(); // skip closing "
        FlushLiteral();                                  // 收尾那段字面量(没有插值时不做事)
        // 跨度是**源码**跨度(含两边引号),不是解码后内容的长度 —— 两者差着转义
        return new Token(TokenType.String, sb.ToString(), line, col, _pos - start) { Parts = parts };
    }

    private Token ReadRawString()
    {
        int start = _pos, line = _line, col = _col;
        _pos += 3;
        _col += 3;

        // ① 开引号后面一路到行尾都是空白 → 那段空白连同那个换行都不算内容。
        //    (只有"开引号后面直接换行"那种写法会吃掉一个换行;`"""abc"""` 原封不动)
        //
        //    **`\r\n` 也算一个换行** —— 源码是 CRLF 检出的时候(Windows 上很常见),只认
        //    `\n` 会让这半个 `\r\n` 漏进内容:同一个库,检出时的行尾不同,字符串就不同。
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

        // ② 收尾:第一个 `"""`。**一个字符都不跳** —— `\` 和 `#` 在这中间都不是记号
        int close = -1;
        for (int i = _pos; i + 2 < source.Length; i++)
        {
            if (source[i] == '"' && source[i + 1] == '"' && source[i + 2] == '"')
            {
                close = i;
                break;
            }
        }

        // 走到源码末尾还没见着收尾 —— 和普通字符串那条"没有收尾的 \""一个口径:报错,别硬吞
        if (close < 0)
            throw new SyntaxException(Messages.T("parse.lexer.unterminated_raw_string"), new SourceSpot(file, line, col));

        // ③ 收尾引号**那一行**、它前面的那段空白 = 缩进量。
        //    前面还有别的东西(单行写法)就不算独占一行,也就是没有缩进可剥。
        int lineStart = close == 0 ? 0 : source.LastIndexOf('\n', close - 1) + 1;
        string before = source[lineStart..close];
        bool ownLine = before.All(ch => ch is ' ' or '\t');

        // 内容里的 `\r\n` 一律按 `\n` 算,和上面①同一个理由:原始字符串"画什么样就是什么样"
        // 这条,不该被检出时的行尾搅掉。(只动成对的 `\r\n`;单独一个 `\r` 是内容,留着。)
        string body = source[contentStart..close].Replace("\r\n", "\n");
        string text = StripRawIndent(body, ownLine ? before : "", ownLine, line, col);

        // ④ 游标推到收尾引号之后 —— 从 contentStart 一格一格数过去,`_line` / `_col` 才准
        //    (报错位置、以及后面 token 的行列都吃它)
        _pos = contentStart;
        while (_pos < close + 3)
        {
            if (source[_pos] == '\n') { _line++; _col = 1; } else _col++;
            _pos++;
        }

        // 跨度照旧是**源码**跨度(含两边定界符) —— 行高亮从前靠它(C# 那版 REPL 的 `ReplView`,
        // 已删;`lib/repl.rav` 那半不经过 token,自己扫一遍)
        return new Token(TokenType.String, text, line, col, _pos - start);
    }

    private string StripRawIndent(string raw, string indent, bool ownLine, int line, int col)
    {
        // 收尾引号独占一行时,它那一行(就是 `indent` 那段空白)不是内容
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
            if (c == '"')                                // 跳过一个字符串字面量
            {
                // 原始字符串另算:里头的 `"` 不成对也收不住,只有 `"""` 能收
                if (_pos + 2 < source.Length && source[_pos + 1] == '"' && source[_pos + 2] == '"')
                {
                    _pos += 3; _col += 3;
                    while (_pos + 2 < source.Length &&
                           !(source[_pos] == '"' && source[_pos + 1] == '"' && source[_pos + 2] == '"'))
                    {
                        if (source[_pos] == '\n') { _line++; _col = 1; } else _col++;
                        _pos++;
                    }
                    if (_pos + 2 >= source.Length) break;   // 没收到尾:交给词法器去报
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
        Advance(); // skip '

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
        Advance(); // skip closing '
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
