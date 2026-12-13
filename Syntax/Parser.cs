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

    public static Program ParseSource(string source, string? fileName = null)
        => ParseSource(source, fileName, DeclaresMoreControlFlow(source));

    public static Program ParseSource(string source, string? fileName, bool moreControlFlow)
    {
        source = Attributes.Expand(source, fileName);
        var flow = Attributes.DeclaresLeading(source, "MoreControlFlow", moreControlFlow);
        return new Parser(new Lexer(source, fileName).Tokenize(), fileName, flow)
            .Parse(DeclaresNoLower(source));
    }

    public static Program ParseSourceUnlowered(string source, string? fileName, bool moreControlFlow)
    {
        source = Attributes.Expand(source, fileName);
        var flow = Attributes.DeclaresLeading(source, "MoreControlFlow", moreControlFlow);
        return new Parser(new Lexer(source, fileName).Tokenize(), fileName, flow).ParseTree();
    }

    public static bool DeclaresMoreControlFlow(string source, bool fallback = true)
        => Attributes.DeclaresLeading(source, "MoreControlFlow", fallback);

    public static bool DeclaresWarn(string source) => Attributes.Declares(source, "Warn", false);

    public static bool DeclaresNoLower(string source) => Attributes.Declares(source, "NoLower", false);

    private void TakeDirective()
    {
        var text = Peek().Lexeme;
        var eq = text.IndexOf('=');
        var name = (eq < 0 ? text : text[..eq]).Trim();
        var value = eq < 0 ? "" : text[(eq + 1)..].Trim();
        _pos++;

        switch (name)
        {
            case "Include":
                return;
            case "MoreControlFlow":
            case "IgnoreTypes":
                if (value is not ("true" or "false"))
                    throw ParseError(Messages.T("parse.parser.directive_needs_bool", name, value));
                if (name == "MoreControlFlow") _moreControlFlow = value == "true";
                else _ignoreTypes = value == "true";
                return;
            case "Warn":
            case "NoLower":
                return;
            default:
                return;
        }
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

    private bool StartsPrimary() => StartsPrimaryAt(0);

    // 唯一的紧贴判定：token[i] 与前一个 token 在同一行且列号首尾相接。
    // 越界返回 false（历史上 AdjacentToPrevious 在越界时会抛，但所有调用点都在已有前一项处）。
    private bool GluedAt(int i)
    {
        if (i <= 0 || i >= tokens.Count) return false;
        var t = tokens[i];
        var p = tokens[i - 1];
        return t.Line == p.Line && t.Column == p.Column + p.Length;
    }

    private bool GluedToPrev(int off = 0) => GluedAt(_pos + off);

    // 引号算符 '±（Lexer 产出 Identifier token，词素带前导单引号）。
    private bool IsQuoteSign() => Check(TokenType.Identifier) && Peek().Lexeme is "'-" or "'+";

    private bool StartsPrefixArg()
    {
        if (Check(TokenType.Minus) || Check(TokenType.Plus)) return !GluedToPrev() && GluedToPrev(1);
        return IsQuoteSign() && GluedToPrev(1);
    }

    // 表达式收尾的唯一入口：重置洞计数 → 解析 → 可选跳换行 → 可选去糖。
    private Expression ParseHoleExpression(bool skipNewlines = true, bool desugar = true)
    {
        _holeCount = 0;
        var e = ParseExpression();
        if (skipNewlines) SkipNewlines();
        return desugar ? DesugarHolesIfAny(e) : e;
    }

    private Expression DesugarHolesIfAny(Expression e) => HasHoles(e) ? DesugarHoles(e) : e;

    private bool StartsPrimaryAt(int off)
        => TypeAt(off) is TokenType.Number or TokenType.String or TokenType.Char or TokenType.Identifier
            or TokenType.LeftParen or TokenType.LeftBracket
            or TokenType.LeftBrace
            or TokenType.Tilde;

    private static string Describe(Token t) => t.Type switch
    {
        TokenType.EndOfFile => Messages.T("parse.parser.describe_eof"),
        TokenType.Newline => Messages.T("parse.parser.describe_newline"),
        TokenType.Identifier => Messages.T("parse.parser.describe_identifier", t.Lexeme),
        TokenType.Number or TokenType.String => Messages.T("parse.parser.describe_literal", t.Lexeme),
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

    // 括号行走的唯一实现：按 ()[]{} 维护深度，供 6 处预扫共用。
    // depth 传入起点之前已处于的层数；StopAtNewline 时任何换行（含 ';' 生成的 Newline）都终止。
    private enum BracketStep
    {
        Token,
        Open,
        Close,
        Unbalanced,
        Newline,
        Eof,
    }

    private struct BracketWalk
    {
        private readonly List<Token> _tokens;
        private readonly bool _stopAtNewline;
        private int _index;
        private int _depth;
        private BracketStep _step;

        public BracketWalk(List<Token> tokens, int from, int depth, bool stopAtNewline)
        {
            _tokens = tokens;
            _stopAtNewline = stopAtNewline;
            _index = from - 1;
            _depth = depth;
            _step = BracketStep.Token;
        }

        public int Index => _index;
        public int Depth => _depth;
        public BracketStep Step => _step;
        public Token Current => _tokens[_index];

        public bool MoveNext()
        {
            if (++_index >= _tokens.Count)
            {
                _step = BracketStep.Eof;
                return false;
            }

            var t = _tokens[_index];
            switch (t.Type)
            {
                case TokenType.LeftParen or TokenType.LeftBracket or TokenType.LeftBrace:
                    _depth++;
                    _step = BracketStep.Open;
                    return true;
                case TokenType.RightParen or TokenType.RightBracket or TokenType.RightBrace:
                    if (_depth == 0)
                    {
                        _step = BracketStep.Unbalanced;
                        return false;
                    }

                    _depth--;
                    _step = BracketStep.Close;
                    return true;
                case TokenType.EndOfFile:
                    _step = BracketStep.Eof;
                    return false;
                case TokenType.Newline when _stopAtNewline:
                    _step = BracketStep.Newline;
                    return false;
                default:
                    _step = BracketStep.Token;
                    return true;
            }
        }
    }

    private int ScanDepthZero(int from, Func<Token, bool> hit, bool stopAtNewline = false)
    {
        var walk = new BracketWalk(tokens, from, 0, stopAtNewline);
        while (walk.MoveNext())
        {
            if (walk.Step == BracketStep.Token && walk.Depth == 0 && hit(walk.Current)) return walk.Index;
        }

        return -1;
    }

    private SyntaxException ParseError(string message)
    {
        var token = IsAtEnd() ? tokens[^1] : Peek();
        return new SyntaxException(message, new SourceSpot(source, token.Line, token.Column));
    }

    private SyntaxException FailAt(string key, SourceSpot spot, params object?[] args)
        => new SyntaxException(Messages.T(key, args), spot);

    private SyntaxException FailAt(string key, Token at, params object?[] args)
        => FailAt(key, new SourceSpot(source, at.Line, at.Column), args);
}
