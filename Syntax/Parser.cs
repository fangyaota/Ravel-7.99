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
        => new Parser(new Lexer(source, fileName).Tokenize(), fileName, moreControlFlow)
            .Parse(DeclaresNoLower(source));

    public static Program ParseSourceUnlowered(string source, string? fileName, bool moreControlFlow)
        => new Parser(new Lexer(source, fileName).Tokenize(), fileName, moreControlFlow).ParseTree();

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

    public static bool DeclaresMoreControlFlow(string source, bool fallback = true)
    {
        const string name = "more-control-flow";
        var on = fallback;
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
        else if (pair[0] == "more-control-flow") _moreControlFlow = on;
        else throw ParseError(Messages.T("parse.parser.unknown_directive", pair[0]));
        _pos++;
    }

    public static bool DeclaresWarn(string source) => Declares(source, "--warn");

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

    private bool GluedToPrev(int off = 0)
    {
        int i = _pos + off;
        if (i <= 0 || i >= tokens.Count) return false;
        var t = tokens[i];
        var p = tokens[i - 1];
        return t.Line == p.Line && t.Column == p.Column + p.Length;
    }

    private bool StartsPrefixArg()
    {
        if (Check(TokenType.Minus) || Check(TokenType.Plus)) return !GluedToPrev() && GluedToPrev(1);
        return Check(TokenType.Identifier) && Peek().Lexeme is "'-" or "'+" && GluedToPrev(1);
    }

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

    private SyntaxException FailAt(string key, SourceSpot spot, params object?[] args)
        => new SyntaxException(Messages.T(key, args), spot);

    private SyntaxException FailAt(string key, Token at, params object?[] args)
        => FailAt(key, new SourceSpot(source, at.Line, at.Column), args);
}
