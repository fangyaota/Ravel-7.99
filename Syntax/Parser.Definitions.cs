namespace Ravel;

using System.Linq;
using Ravel.Runtime;

public partial class Parser
{

    private Statement ParseOperatorDefinition()
    {
        var sym = Peek();
        _pos++;
        if (Match(TokenType.ColonEqual))
            return new VarDefinition(sym.Lexeme, null, ParseExpression()) { Line = sym.Line, Column = sym.Column };

        Match(TokenType.Equal);
        return new Assignment(sym.Lexeme, ParseExpression()) { Line = sym.Line, Column = sym.Column };
    }

    private Expression ParseTypeAnnotation()
    {
        if (Check(TokenType.LeftParen)) return ParsePrimary();

        var t = Consume(TokenType.Identifier, Messages.T("parse.parser.annotation_needs_type_name"));
        Expression e = new IdentifierExpr(t.Lexeme) { Line = t.Line, Column = t.Column };
        while (Match(TokenType.Dot))
        {
            var m = Consume(TokenType.Identifier, Messages.T("parse.parser.member_after_dot_needs_name"));
            e = new MemberAccess(e, m.Lexeme) { Line = t.Line, Column = t.Column };
        }

        return e;
    }

    private static CallExpr EmptyProperty(Expression at)
        => new CallExpr(
               new IdentifierExpr("property") { Line = at.Line, Column = at.Column },
               new LiteralExpr(VoidVal.Instance) { Line = at.Line, Column = at.Column })
           { Line = at.Line, Column = at.Column };

    private Statement ParseDefinition(List<string>? attrs = null)
    {
        var (name, line, col) = ParseDefinedName(attrs);

        if (ReservedWords.Contains(name))
            throw ParseError(Messages.T("parse.parser.reserved_word", name));

        var (typeAnnotation, autoName) = ParseDefinitionSign();
        var value = ParseDefinitionValue(attrs, typeAnnotation);

        if (name == "_")
            return new ExpressionStatement(value) { Line = line, Column = col };

        return new VarDefinition(name, typeAnnotation, value, attrs, autoName)
        {
            IgnoreType = _ignoreTypes,
            Line = line,
            Column = col,
        };
    }

    private (string Name, int Line, int Column) ParseDefinedName(List<string>? attrs)
    {
        if (Check(TokenType.Identifier))
        {
            var n = Consume(TokenType.Identifier, Messages.T("parse.parser.needs_variable_name"));
            return (n.Lexeme, n.Line, n.Column);
        }

        if (attrs is { Count: > 0 })
            return (attrs[0], Previous().Line, Previous().Column);

        throw new InvalidOperationException("引擎内部:定义处既没有标识符、也没有可以当名字的修饰符");
    }

    private (Expression? Type, bool AutoName) ParseDefinitionSign()
    {
        if (Match(TokenType.ColonColonEqual)) return (null, true);
        if (Match(TokenType.ColonColon))
        {
            var type = ParseTypeAnnotation();
            RequireAfterTypeAnnotation();
            return (type, true);
        }
        if (Match(TokenType.ColonEqual)) return (null, false);
        if (Match(TokenType.Colon))
        {
            var type = ParseTypeAnnotation();
            RequireAfterTypeAnnotation();
            return (type, false);
        }

        throw new InvalidOperationException("引擎内部:定义符既不是 '::=' '::' ':=' ':' 也不是类型注解");
    }

    private void RequireAfterTypeAnnotation()
    {
        if (!Match(TokenType.ColonEqual) && !Match(TokenType.Equal))
            throw ParseError(Messages.T("parse.parser.expected_assign_after_type_annotation"));
    }

    private Expression ParseDefinitionValue(List<string>? attrs, Expression? typeAnnotation)
    {
        _holeCount = 0;
        var value = ParseExpression();
        SkipNewlines();

        if (value is HoleExpr && attrs?.Contains(Attr.By) == true)
            value = EmptyProperty(value);

        var bare = value is HoleExpr && typeAnnotation != null && attrs?.Contains(Attr.By) != true;
        if (!bare && HasHoles(value)) value = DesugarHoles(value);
        SkipNewlines();
        return value;
    }

    private bool IsSlotAssignStart()
    {

        if (IsOperatorToken(Peek().Type) && _pos + 1 < tokens.Count)
            return tokens[_pos + 1].Type is TokenType.Equal or TokenType.ColonEqual;

        if (!Check(TokenType.Identifier)) return false;
        var i = _pos + 1;
        while (i + 1 < tokens.Count && tokens[i].Type == TokenType.Dot && tokens[i + 1].Type == TokenType.Identifier)
            i += 2;
        return i < tokens.Count && tokens[i].Type is TokenType.Equal or TokenType.ColonEqual;
    }

    private Statement ParseSlotAssign()
    {

        Expression path;
        if (IsOperatorToken(Peek().Type))
        {
            var sym = Peek();
            _pos++;
            path = new IdentifierExpr(sym.Lexeme) { Line = sym.Line, Column = sym.Column };
        }
        else
        {
            path = ParseMemberChain(ParsePrimary(), Postfix.Full);
        }
        var define = Match(TokenType.ColonEqual);
        if (!define) Consume(TokenType.Equal, Messages.T("parse.parser.needs_equal_or_colon_equal"));
        _holeCount = 0;
        var value = ParseExpression();
        SkipNewlines();

        if (value is HoleExpr) value = EmptyProperty(value);
        if (HasHoles(value)) value = DesugarHoles(value);
        return new SlotAssign(path, value, define) { Line = path.Line, Column = path.Column };
    }

    private Statement ParseAssignment()
    {
        var nameToken = Consume(TokenType.Identifier, Messages.T("parse.parser.needs_variable_name"));
        Consume(TokenType.Equal, Messages.T("parse.parser.needs_equal"));
        _holeCount = 0;
        var value = ParseExpression();
        SkipNewlines();
        if (HasHoles(value)) value = DesugarHoles(value);
        if (nameToken.Lexeme == "_")
            return new ExpressionStatement(value) { Line = nameToken.Line, Column = nameToken.Column };

        return new Assignment(nameToken.Lexeme, value)
        {
            Line = nameToken.Line,
            Column = nameToken.Column,
        };
    }
}
