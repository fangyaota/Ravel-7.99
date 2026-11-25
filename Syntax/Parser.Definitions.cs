namespace Ravel;

using System.Linq;
using Ravel.Runtime;

// 定义 — `=` / `:=` 那几形，连同槽与赋值
public partial class Parser
{
    // `:` / `===` / `!==` / `->` 这些**钉住的**成员,写法上和别的运算符一样(交给 `:=` / `=`
    // 去定义),由 `Attr.NoShadow` 在运行期拦 —— 解析期不再为某个符号单开一条 if。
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
        if (Check(TokenType.LeftParen)) return ParsePrimary();   // (任意表达式)

        var t = Consume(TokenType.Identifier, "注解需要一个类型名，或者括号里的表达式");
        Expression e = new IdentifierExpr(t.Lexeme) { Line = t.Line, Column = t.Column };
        while (Match(TokenType.Dot))
        {
            var m = Consume(TokenType.Identifier, "'.' 后需要成员名");
            e = new MemberAccess(e, m.Lexeme) { Line = t.Line, Column = t.Column };
        }

        return e;
    }

    // 槽里填的是属性那一格，所以给一对空 getter/setter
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
            var n = Consume(TokenType.Identifier, "需要变量名");
            return (n.Lexeme, n.Line, n.Column);
        }
        // 修饰符本身当名字（`readonly := …`）
        if (attrs is { Count: > 0 })
            return (attrs[0], Previous().Line, Previous().Column);
        // 到不了:attrs 为空时上面第二句就返回了,进这里时必有一格能当名字。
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
        // 到不了:调用点先按 IsDefinitionOp 四个符号验过,四支必有一支命中。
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
        // 定义处的 '_' 在 by 那格是 property ()
        if (value is HoleExpr && attrs?.Contains(Attr.By) == true)
            value = EmptyProperty(value);
        // 带注解的 `x: T = _` 交给 lowering
        var bare = value is HoleExpr && typeAnnotation != null && attrs?.Contains(Attr.By) != true;
        if (!bare && HasHoles(value)) value = DesugarHoles(value);
        SkipNewlines();
        return value;
    }

    private bool IsSlotAssignStart()
    {
        // 运算符也能当槽名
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
        // 运算符当成员名时不能走 ParsePrimary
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
        if (!define) Consume(TokenType.Equal, "需要 '=' 或 ':='");
        _holeCount = 0;
        var value = ParseExpression();
        SkipNewlines();
        // 槽里填的是属性那一格
        if (value is HoleExpr) value = EmptyProperty(value);
        if (HasHoles(value)) value = DesugarHoles(value);
        return new SlotAssign(path, value, define) { Line = path.Line, Column = path.Column };
    }

    private Statement ParseAssignment()
    {
        var nameToken = Consume(TokenType.Identifier, "需要变量名");
        Consume(TokenType.Equal, "需要 '='");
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
