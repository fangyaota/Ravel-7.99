namespace Ravel;

using Ravel.Runtime;

// AggressiveInline 按名字和调用形态直接内联内建控制调用，不做作用域和成员查找。
// 激进假设：
// 1. 内建控制名不被遮蔽或重定义：using/eval/export/with/Ravel/while 的标识符调用，
//    以及 .While/.Evaluate/.Map/.Foreach/.Where/.All/.Any/.Find/.SortBy/.Fold 成员调用。
// 2. .While 的接收者每轮重新求值，假设 c 在循环内不变且 getter 无副作用。
// 3. while 的条件和循环体为字面块时编进当前帧，假设块捕获当前作用域；
//    非字面块按无参可调处理。
// 4. t.Evaluate () 视为 RunBc，假设 t 是 ByteCodes 且非自定义 Evaluate。
// 5. 序列方法视为内建 self-binding 方法，标准形态 xs.Method fn / xs.Fold init fn。
// 6. 实参类型只由对应 opcode 检查（字符串/模块/块）。
// 7. callcc、>>/<<、构造、impl、trait 不内联。
public sealed class AggressiveInlineFeature : CompilerFeature
{
    public override string Name => "AggressiveInline";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;

    public override bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveExpr directive)
    {
        if (BoolValue(directive.Args.Count > 0 ? directive.Args[0] : null) is { } flag) ctx.SetFlag(Name, flag);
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
