namespace Ravel;

using System.Globalization;
using Ravel.Runtime;

public sealed class InlineFeature : CompilerFeature
{
    private enum OperandKind
    {
        Const,
        Name,
        Int,
    }

    private static readonly Dictionary<string, BcOp> OpNames = BuildOpNames();

    public override string Name => "Inline";

    public override CompilerValueKind ValueKind => CompilerValueKind.Block;

    public override bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveExpr directive)
    {
        if (directive.Args.Count == 0 || directive.Args[0] is not BlockExpr block) return false;

        if (block.Statements.Count == 0)
        {
            ctx.EmitVoid(directive.Line, directive.Column);
            return true;
        }

        foreach (var stmt in block.Statements)
        {
            if (stmt is not ExpressionStatement statement)
                throw Error(ctx, stmt.Line, stmt.Column, "parse.inline.statement");
            EmitInstruction(ctx, statement);
        }

        return true;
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
            throw Error(ctx, statement.Line, statement.Column, "parse.inline.opcode", AstPrinter.Source(root));
        if (!OpNames.TryGetValue(id.Name, out var op))
            throw Error(ctx, statement.Line, statement.Column, "parse.inline.unknown_op", id.Name);

        var (kindA, kindB) = Signature(op);
        var expected = (kindA is null ? 0 : 1) + (kindB is null ? 0 : 1);
        if (args.Count != expected)
            throw Error(ctx, statement.Line, statement.Column, "parse.inline.operand_count", id.Name, expected, args.Count);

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
            OperandKind.Const => ctx.InternConst(Constant(ctx, expr, opName, statement)),
            OperandKind.Name => ctx.Intern(NameText(ctx, expr, opName, statement)),
            _ => Integer(ctx, expr, opName, statement),
        };
    }

    private static string NameText(
        CompilerCodegenContext ctx, Expression expr, string opName, ExpressionStatement statement)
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
                throw Error(ctx, statement.Line, statement.Column, "parse.inline.name", opName, AstPrinter.Source(expr));
        }
    }

    private static RuntimeValue Constant(
        CompilerCodegenContext ctx, Expression expr, string opName, ExpressionStatement statement)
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
                var value = Constant(ctx, inner, opName, statement);
                if (value is IntVal or RealVal or BigIntVal) return value;
                throw Error(ctx, statement.Line, statement.Column, "parse.inline.constant", opName,
                    AstPrinter.Source(expr));
            }
            case UnaryExpr { Op: "-", Operand: var inner }:
            {
                var value = Constant(ctx, inner, opName, statement);
                return value switch
                {
                    IntVal i => IntVal.Of(-i.Value),
                    RealVal r => new RealVal(-r.Value),
                    BigIntVal b => new BigIntVal(-b.Value),
                    _ => throw Error(ctx, statement.Line, statement.Column, "parse.inline.constant", opName,
                        AstPrinter.Source(expr)),
                };
            }
            default:
                throw Error(ctx, statement.Line, statement.Column, "parse.inline.constant", opName,
                    AstPrinter.Source(expr));
        }
    }

    private static bool TryInteger(NumberLiteral nn, out long value)
    {
        value = 0;
        if (nn.IsFloat || nn.Suffix is not ('\0' or 'i')) return false;
        return long.TryParse(nn.Digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static int Integer(
        CompilerCodegenContext ctx, Expression expr, string opName, ExpressionStatement statement)
    {
        if (expr is NumberLiteral nn && TryInteger(nn, out var v) && v <= int.MaxValue)
            return (int)v;
        if (expr is UnaryExpr { Op: "+", Operand: var inner })
            return Integer(ctx, inner, opName, statement);
        if (expr is UnaryExpr { Op: "-", Operand: NumberLiteral neg }
            && TryInteger(neg, out var nv) && nv <= (long)int.MaxValue + 1)
            return nv == (long)int.MaxValue + 1 ? int.MinValue : -(int)nv;
        throw Error(ctx, statement.Line, statement.Column, "parse.inline.integer", opName,
            AstPrinter.Source(expr));
    }

    private static SyntaxException Error(
        CompilerCodegenContext ctx, int line, int column, string key, params object[] args)
        => new(Messages.T(key, args), new SourceSpot(ctx.Source, line, column));
}
