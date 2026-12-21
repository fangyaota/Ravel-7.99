namespace Ravel;

using Ravel.Runtime;

public sealed class AggressiveInlineFeature : CompilerFeature
{
    public override string Name => "AggressiveInline";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;

    public override bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveStatement directive)
    {
        if (BoolValue(directive.Value) is { } flag) ctx.SetFlag(Name, flag);
        ctx.EmitVoid(directive.Line, directive.Column);
        return true;
    }

    public override bool TryCompileCall(CompilerCodegenContext ctx, CallExpr call)
        => ctx.GetFlag(Name) && Inline(ctx, call);

    private static bool Inline(CompilerCodegenContext ctx, CallExpr c)
    {
        if (c.Function is IdentifierExpr idf && idf.Name is "using" or "eval" or "export")
        {
            ctx.CompileExpr(c.Argument);
            ctx.Emit(idf.Name switch
            {
                "using" => BcOp.Using,
                "eval" => BcOp.Eval,
                _ => BcOp.Export,
            }, c.Line, c.Column);
            return true;
        }

        if (c.Function is CallExpr inner
            && inner.Function is IdentifierExpr idf2
            && idf2.Name is "with" or "Ravel" or "while")
        {
            if (idf2.Name == "while")
            {
                InlineWhile(ctx, inner.Argument, c.Argument, c.Line, c.Column);
                return true;
            }

            ctx.CompileExpr(inner.Argument);
            ctx.CompileExpr(c.Argument);
            ctx.Emit(idf2.Name == "with" ? BcOp.With : BcOp.Ravel, c.Line, c.Column);
            return true;
        }

        if (c.Function is MemberAccess { Member: "While" } wa
            && wa.Object is IdentifierExpr or BlockExpr)
        {
            InlineWhile(ctx, wa.Object, c.Argument, c.Line, c.Column);
            return true;
        }

        if (c.Function is MemberAccess { Member: "Evaluate" } ev)
        {
            ctx.CompileExpr(ev.Object);
            ctx.CompileExpr(c.Argument);
            ctx.Emit(BcOp.Pop, c.Line, c.Column);
            ctx.Emit(BcOp.RunBc, c.Line, c.Column);
            return true;
        }

        return InlineSeq(ctx, c);
    }

    private static bool InlineSeq(CompilerCodegenContext ctx, CallExpr c)
    {
        if (c.Function is MemberAccess { Member: var name, Object: var xs } ma
            && SeqName(name) is { } mode && mode != SeqMode.Fold)
        {
            ctx.CompileExpr(xs);
            ctx.EmitConst(IntVal.Of((int)mode), ma.Line, ma.Column);
            ctx.CompileExpr(c.Argument);
            ctx.Emit(BcOp.Seq, c.Line, c.Column, 3);
            return true;
        }

        if (c.Function is CallExpr inner
            && inner.Function is MemberAccess { Member: "Fold", Object: var xs2 })
        {
            ctx.CompileExpr(xs2);
            ctx.EmitConst(IntVal.Of((int)SeqMode.Fold), inner.Line, inner.Column);
            ctx.CompileExpr(inner.Argument);
            ctx.CompileExpr(c.Argument);
            ctx.Emit(BcOp.Seq, c.Line, c.Column, 4);
            return true;
        }

        return false;
    }

    private static SeqMode? SeqName(string name) => name switch
    {
        "Foreach" => SeqMode.Each,
        "Map" => SeqMode.Map,
        "Where" => SeqMode.Where,
        "Fold" => SeqMode.Fold,
        "All" => SeqMode.All,
        "Any" => SeqMode.Any,
        "Find" => SeqMode.Find,
        "SortBy" => SeqMode.SortBy,
        _ => null,
    };

    private static void InlineWhile(CompilerCodegenContext ctx, Expression cond, Expression body, int line, int column)
    {
        ctx.EmitConst(VoidVal.Instance, line, column);
        int loopStart = ctx.CodeCount;
        InvokeValue(ctx, cond, line, column);
        int jmpF = ctx.EmitJump(BcOp.JmpF, cond.Line, cond.Column);
        InvokeValue(ctx, body, line, column);
        ctx.Emit(BcOp.Swap, line, column);
        ctx.Emit(BcOp.Pop, line, column);
        int jmp = ctx.EmitJump(BcOp.Jmp, line, column);
        int end = ctx.CodeCount;
        ctx.JumpTo(jmpF, end);
        ctx.JumpTo(jmp, loopStart);
    }

    private static void InvokeValue(CompilerCodegenContext ctx, Expression expr, int line, int column)
    {
        if (expr is BlockExpr block)
        {
            ctx.CompileInlineBlock(block);
            return;
        }

        ctx.CompileExpr(expr);
        ctx.EmitConst(VoidVal.Instance, line, column);
        ctx.Emit(BcOp.Call, line, column);
    }
}
