namespace Ravel;

using System.Globalization;
using Ravel.Runtime;

internal static class BytecodeInstructions
{
    private enum OperandKind
    {
        Const,
        Name,
        Int,
    }

    private static readonly Dictionary<string, BcOp> OpNames = BuildOpNames();

    internal static BlockExpr ParseBlock(string text, string? source, int lineOffset = 0)
    {
        var prefix = lineOffset > 0 ? new string('\n', lineOffset) : "";
        var tokens = new Lexer(prefix + text, source).Tokenize();
        var program = new Parser(tokens, source, false).ParseTree();
        return new BlockExpr(program.Statements) { Line = 1, Column = 1, Source = source };
    }

    internal static void EmitStatements(CompilerCodegenContext ctx, BlockExpr block)
    {
        if (block.Statements.Count == 1 && block.Statements[0] is ExpressionStatement { Expr: VoidLiteral or LiteralExpr { Value: VoidVal } } empty)
        {
            ctx.EmitVoid(empty.Line, empty.Column);
            return;
        }
        foreach (var stmt in block.Statements)
        {
            if (stmt is not ExpressionStatement statement)
                throw Error(ctx.Source, stmt.Line, stmt.Column, "parse.inline.statement");
            EmitInstruction(ctx, statement);
        }
    }

    internal static BcChunk CompileText(string text, string? source)
    {
        var block = ParseBlock(text, source);
        var builder = new BcCompiler.Builder(source);
        var ctx = new CompilerCodegenContext(builder);
        EmitStatements(ctx, block);
        return builder.BuildRoot();
    }

    internal static ByteCodesVal ParseByteCodes(string text, string? source)
    {
        var chunk = CompileText(text, source);
        return new ByteCodesVal(chunk, 0, chunk.RootEnd);
    }

    private static Dictionary<string, BcOp> BuildOpNames()
    {
        var map = new Dictionary<string, BcOp>(StringComparer.OrdinalIgnoreCase);
        foreach (var op in Enum.GetValues<BcOp>()) map[op.ToString()] = op;
        return map;
    }

    private static (OperandKind? A, OperandKind? B) Signature(BcOp op) => op switch
    {
        BcOp.LdCst => (OperandKind.Const, null),
        BcOp.Load or BcOp.Assign or BcOp.GetMbr or BcOp.CalMbr or BcOp.GetSlV or BcOp.GetSlM
            or BcOp.Reject => (OperandKind.Name, null),
        BcOp.Define or BcOp.SetMbr or BcOp.DefLam or BcOp.SetSlV or BcOp.SetSlM or BcOp.ChkMbr
            => (OperandKind.Name, OperandKind.Int),
        BcOp.AsgnOp or BcOp.BegMbr => (OperandKind.Name, OperandKind.Name),
        BcOp.MkList or BcOp.MkSet or BcOp.MkDict or BcOp.MkRng or BcOp.Seq or BcOp.Arg
            or BcOp.Jmp or BcOp.JmpF or BcOp.SetArg or BcOp.HalfCt => (OperandKind.Int, null),
        BcOp.MkBlk or BcOp.MkCode => (OperandKind.Int, OperandKind.Int),
        _ => (null, null),
    };

    private static void EmitInstruction(CompilerCodegenContext ctx, ExpressionStatement statement)
    {
        var args = new List<Expression>();
        var root = statement.Expr;
        while (root is CallExpr call)
        {
            args.Add(call.Argument);
            root = call.Function;
        }
        args.Reverse();

        if (root is not IdentifierExpr id)
            throw Error(ctx.Source, statement.Line, statement.Column, "parse.inline.opcode", AstPrinter.Source(root));
        if (!OpNames.TryGetValue(id.Name, out var op))
            throw Error(ctx.Source, statement.Line, statement.Column, "parse.inline.unknown_op", id.Name);

        var (kindA, kindB) = Signature(op);
        var expected = (kindA is null ? 0 : 1) + (kindB is null ? 0 : 1);
        if (args.Count != expected)
            throw Error(ctx.Source, statement.Line, statement.Column, "parse.inline.operand_count", id.Name, expected, args.Count);

        var a = 0;
        var b = 0;
        if (kindA is { } ka) a = ResolveOperand(ctx, ka, args[0], id.Name, statement);
        if (kindB is { } kb) b = ResolveOperand(ctx, kb, args[1], id.Name, statement);
        ctx.Emit(op, statement.Line, statement.Column, a, b);
    }

    private static int ResolveOperand(
        CompilerCodegenContext ctx, OperandKind kind, Expression expr, string opName, ExpressionStatement statement)
    {
        return kind switch
        {
            OperandKind.Const => ctx.InternConst(Constant(ctx.Source, expr, opName, statement)),
            OperandKind.Name => ctx.Intern(NameText(ctx.Source, expr, opName, statement)),
            _ => Integer(ctx.Source, expr, opName, statement),
        };
    }

    private static string NameText(string? source, Expression expr, string opName, ExpressionStatement statement)
    {
        switch (expr)
        {
            case IdentifierExpr id:
                if (id.Name.Length == 2 && id.Name[0] == '\'' && id.Name[1] is '-' or '+')
                    return id.Name[1..];
                return id.Name;
            case StringLiteral s:
                return s.Value;
            default:
                throw Error(source, statement.Line, statement.Column, "parse.inline.name", opName, AstPrinter.Source(expr));
        }
    }

    private static RuntimeValue Constant(string? source, Expression expr, string opName, ExpressionStatement statement)
    {
        switch (expr)
        {
            case NumberLiteral nn:
                return NumberValue.MakeNumber(nn);
            case StringLiteral ss:
                return new StringVal(ss.Value);
            case CharLiteral cc:
                return new CharVal(cc.Value);
            case VoidLiteral:
                return VoidVal.Instance;
            case IdentifierExpr { Name: "true" }:
                return BoolVal.True;
            case IdentifierExpr { Name: "false" }:
                return BoolVal.False;
            case IdentifierExpr { Name: "NaN" }:
                return new RealVal(double.NaN);
            case IdentifierExpr { Name: "Inf" or "Infinity" }:
                return new RealVal(double.PositiveInfinity);
            case UnaryExpr { Op: "+", Operand: var inner }:
            {
                var value = Constant(source, inner, opName, statement);
                if (value is IntVal or RealVal or BigIntVal) return value;
                throw Error(source, statement.Line, statement.Column, "parse.inline.constant", opName,
                    AstPrinter.Source(expr));
            }
            case UnaryExpr { Op: "-", Operand: var inner }:
            {
                var value = Constant(source, inner, opName, statement);
                return value switch
                {
                    IntVal i => IntVal.Of(-i.Value),
                    RealVal r => new RealVal(-r.Value),
                    BigIntVal b => new BigIntVal(-b.Value),
                    _ => throw Error(source, statement.Line, statement.Column, "parse.inline.constant", opName,
                        AstPrinter.Source(expr)),
                };
            }
            default:
                throw Error(source, statement.Line, statement.Column, "parse.inline.constant", opName,
                    AstPrinter.Source(expr));
        }
    }

    private static bool TryInteger(NumberLiteral nn, out long value)
    {
        value = 0;
        if (nn.IsFloat || nn.Suffix is not ('\0' or 'i')) return false;
        return long.TryParse(nn.Digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static int Integer(string? source, Expression expr, string opName, ExpressionStatement statement)
    {
        if (expr is NumberLiteral nn && TryInteger(nn, out var v) && v <= int.MaxValue)
            return (int)v;
        if (expr is UnaryExpr { Op: "+", Operand: var inner })
            return Integer(source, inner, opName, statement);
        if (expr is UnaryExpr { Op: "-", Operand: NumberLiteral neg }
            && TryInteger(neg, out var nv) && nv <= (long)int.MaxValue + 1)
            return nv == (long)int.MaxValue + 1 ? int.MinValue : -(int)nv;
        throw Error(source, statement.Line, statement.Column, "parse.inline.integer", opName,
            AstPrinter.Source(expr));
    }

    private static SyntaxException Error(string? source, int line, int column, string key, params object[] args)
        => new(Messages.T(key, args), new SourceSpot(source, line, column));
}
