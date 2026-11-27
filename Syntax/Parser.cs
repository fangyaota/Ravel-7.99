namespace Ravel;

using System.Linq;
using Ravel.Runtime;

public partial class Parser(List<Token> tokens, string? source = null, bool moreControlFlow = true)
{
    private int _pos;

    private int _holeCount;
    private bool _discardIsName;

    private int _nilCount;

    private int _depth;
    private const int MaxDepth = 200;

    private int _exprDepth;

    private bool _ignoreTypes;
    private bool _moreControlFlow = moreControlFlow;

    private const int MaxExprDepth = 400;

    private readonly struct ExprDepth : IDisposable
    {
        private readonly Parser _parser;
        private readonly int _start;

        private ExprDepth(Parser parser, int start)
        {
            _parser = parser;
            _start = start;
        }

        public static ExprDepth Begin(Parser parser) => new(parser, parser._exprDepth);

        public void Dispose() => _parser._exprDepth = _start;
    }

    //  入口

    public static Program ParseSource(string source, string? fileName = null)
        => ParseSource(source, fileName, DeclaresMoreControlFlow(source));

    public static Program ParseSource(string source, string? fileName, bool moreControlFlow)
        => new Parser(new Lexer(source, fileName).Tokenize(), fileName, moreControlFlow)
            .Parse(DeclaresNoLower(source));

    // 不脱糖的入口：给打印往返自验用
    public static Program ParseSourceUnlowered(string source, string? fileName, bool moreControlFlow)
        => new Parser(new Lexer(source, fileName).Tokenize(), fileName, moreControlFlow).ParseTree();

    // 文件头那几行 `#…`:撞见第一行不是 `#` 的就是代码开始了,再往后的指令不认
    private static IEnumerable<string> HeaderLines(string source)
    {
        foreach (var raw in source.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line[0] != '#') yield break;
            yield return line;
        }
    }

    // 文件头扫一遍：`#more-control-flow true` 得在开跑前就知道
    //（Interpreter 的跑与 eval 也要它；正文里再写只影响它后面）
    public static bool DeclaresMoreControlFlow(string source, bool fallback = true)
    {
        const string name = "more-control-flow";
        var on = fallback;                                    // 默认开,写 `#more-control-flow false` 才关
        foreach (var line in HeaderLines(source))
        {
            var body = line[1..].TrimStart();
            if (!body.StartsWith(name)) continue;
            var value = body[name.Length..].Trim();
            if (value == "true") on = true;
            else if (value == "false") on = false;
        }
        return on;
    }

    private void TakeDirective()
    {
        var pair = Peek().Lexeme.Split(' ', 2);
        var on = pair.Length > 1 && pair[1] == "true";
        if (pair[0] == "ignore-types") _ignoreTypes = on;
        else _moreControlFlow = on;
        _pos++;
    }

    // `#program --warn`：只给这个文件开编译期警告
    public static bool DeclaresWarn(string source) => Declares(source, "--warn");

    // 转储出来的是**脱糖后**的程序：文件头写 `#program --no-lower=true`,回读时别再脱一遍。
    public static bool DeclaresNoLower(string source)
    {
        foreach (var line in HeaderLines(source))
        {
            if (!line.StartsWith("#program", StringComparison.Ordinal)) continue;
            var rest = line["#program".Length..].Trim();
            if (rest.StartsWith("--no-lower=", StringComparison.Ordinal))
                return rest["--no-lower=".Length..].Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
            if (rest.StartsWith("--no-lower", StringComparison.Ordinal)
                && (rest.Length == "--no-lower".Length || char.IsWhiteSpace(rest["--no-lower".Length])))
                return true;
        }

        return false;
    }

    private static bool Declares(string source, string name)
    {
        foreach (var line in HeaderLines(source))
        {
            if (line != "#program" && !line.StartsWith("#program ")) continue;
            foreach (var part in line["#program".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (part == name || part == name + "=true") return true;
        }
        return false;
    }

    public static BlockExpr ParseBlock(string source, string? fileName = null, bool moreControlFlow = true)
        => new(ParseSource(source, fileName, moreControlFlow).Statements) { Line = 1, Column = 1, Source = fileName };

    internal static Expression ParseExpressionSnippet(string src, string? file, int line, int col)
    {
        var toks = new Lexer(src, file).Tokenize();
        for (var i = 0; i < toks.Count; i++)
        {
            var t = toks[i];
            toks[i] = new Token(t.Type, t.Lexeme, t.Line + line - 1,
                t.Line == 1 ? t.Column + col - 1 : t.Column, t.Length) { Parts = t.Parts };
        }

        return Lowering.Apply(new Parser(toks, file).ParseExpression(), file);
    }

    // `noLower`: 源码已经是脱糖后的（`ravel ast -s` 产出的 `.src.rav` 文件头带
    // `#program --no-lower=true`），再脱一遍会把 `__df…` 那些临时名当用户代码处理。
    public Program Parse(bool noLower = false) => noLower ? ParseTree() : Lowering.Apply(ParseTree());

    public Program ParseTree()
    {
        var statements = new List<Statement>();

        while (!IsAtEnd())
        {
            if (Match(TokenType.Newline))
                continue;
            statements.Add(ParseStatement());
        }

        return new Program(statements) { Source = source };
    }

    //  辅助

    private bool StartsPrimary() => StartsPrimaryAt(0);

    // 这个 token 紧贴着上一个吗(同行、列号正好接上)—— 前缀运算符的空格敏感判定靠它。
    // 只看 token 的 Line/Column/Length,不需要词法器额外记"前面有没有空白"。
    private bool GluedToPrev(int off = 0)
    {
        int i = _pos + off;
        if (i <= 0 || i >= tokens.Count) return false;
        var t = tokens[i];
        var p = tokens[i - 1];
        return t.Line == p.Line && t.Column == p.Column + p.Length;
    }

    // 实参位的"前缀实参":`f -a` → `f (-a)`,`f - a` → 减法。
    // 判据是空格的方向 —— 前面有空格(不是中缀)且后面紧贴(是一个操作数)。
    private bool StartsPrefixArg()
    {
        if (Check(TokenType.Minus) || Check(TokenType.Plus)) return !GluedToPrev() && GluedToPrev(1);
        return Check(TokenType.Identifier) && Peek().Lexeme is "`-" or "`+" or "`!" && GluedToPrev(1);
    }

    private bool StartsPrimaryAt(int off)
        => TypeAt(off) is TokenType.Number or TokenType.String or TokenType.Char or TokenType.Identifier
            or TokenType.LeftParen or TokenType.LeftBracket
            or TokenType.LeftBrace
            or TokenType.Tilde;

    private static string Describe(Token t) => t.Type switch
    {
        TokenType.EndOfFile => "表达式结束",
        TokenType.Newline => "换行",
        TokenType.Identifier => $"标识符 '{t.Lexeme}'",
        TokenType.Number or TokenType.String => $"字面量 {t.Lexeme}",
        _ => $"'{t.Lexeme}'",
    };

    private Token Peek() => tokens[_pos];
    private Token Previous() => tokens[_pos - 1];
    private bool IsAtEnd() => _pos >= tokens.Count || tokens[_pos].Type == TokenType.EndOfFile;

    private bool Check(TokenType type) => !IsAtEnd() && Peek().Type == type;

    private TokenType TypeAt(int off) => _pos + off < tokens.Count ? tokens[_pos + off].Type : TokenType.EndOfFile;

    private TokenType NextType() => TypeAt(1);

    private bool CheckNext(TokenType type) => NextType() == type;

    private bool Match(TokenType type)
    {
        if (Check(type))
        {
            _pos++;
            return true;
        }

        return false;
    }

    private Token Consume(TokenType type, string errorMessage)
    {
        if (Check(type)) return tokens[_pos++];
        throw ParseError(errorMessage);
    }

    private void SkipNewlines()
    {
        while (Match(TokenType.Newline))
        {
        }
    }

    // 从 from 往后扫,一边数括号深度,一边只看"本层"(深度 0)的 token:命中 hit 就返回它的下标。
    // 本层先收尾(还没进括号就撞见右括号)、遇到 EOF、或 stopAtNewline 时遇到换行,都算没扫到,返回 -1。
    // 起始位置落在哪一层由调用方决定:从 `(` 本身起算时,配对的那个 `)` 只把深度减回 0,
    // 扫描会越过它继续看 —— 所以 `f (a) .. b` 认得出括号后面的 `..`;从 `(` 里面起算,
    // 则一撞见配对的 `)` 就收手。两种问法只差这一个偏移,共用这一处扫描。
    private int ScanDepthZero(int from, Func<Token, bool> hit, bool stopAtNewline = false)
    {
        var depth = 0;
        for (var i = from; i < tokens.Count; i++)
        {
            var t = tokens[i];
            switch (t.Type)
            {
                case TokenType.LeftParen or TokenType.LeftBracket or TokenType.LeftBrace:
                    depth++;
                    break;
                case TokenType.RightParen or TokenType.RightBracket or TokenType.RightBrace:
                    if (depth == 0) return -1;
                    depth--;
                    break;
                case TokenType.EndOfFile:
                    return -1;
                case TokenType.Newline when stopAtNewline:
                    return -1;
                default:
                    if (depth == 0 && hit(t)) return i;
                    break;
            }
        }

        return -1;
    }

    private SyntaxException ParseError(string message)
    {
        var token = IsAtEnd() ? tokens[^1] : Peek();
        return new SyntaxException(message, new SourceSpot(source, token.Line, token.Column));
    }
}
