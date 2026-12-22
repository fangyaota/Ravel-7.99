namespace Ravel.Eval;

using Ravel.Runtime;

public sealed class EvalFeature : CompilerFeature
{
    private const string SessionKey = "Ravel.Eval.session";

    public override string Name => "Eval";

    public override bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveExpr directive)
    {
        if (directive.Args.Count == 0)
            throw Error(ctx, directive, "parse.eval.needs_expression");

        var expr = directive.Args[0];
        for (var i = 1; i < directive.Args.Count; i++)
            expr = new CallExpr(expr, directive.Args[i]) { Line = expr.Line, Column = expr.Column };

        var session = ctx.GetState(SessionKey) as Interpreter;
        if (session is null)
        {
            session = Interpreter.CreateIsolated();
            ctx.SetState(SessionKey, session);
        }

        RuntimeValue result;
        try
        {
            var program = new Program(ToStatements(expr)) { Source = ctx.Source };
            result = session.Interpret(Lowering.Apply(program));
        }
        catch (RuntimeException ex)
        {
            throw Error(ctx, directive, "parse.eval.failed", ex.Message);
        }

        EmitValue(ctx, directive, result, new HashSet<RuntimeValue>(ReferenceEqualityComparer.Instance));
        return true;
    }

    private static void EmitValue(
        CompilerCodegenContext ctx,
        DirectiveExpr directive,
        RuntimeValue value,
        HashSet<RuntimeValue> active)
    {
        switch (value)
        {
            case ListVal list:
                EmitContainer(ctx, directive, list, list.Const, active, () =>
                {
                    foreach (var element in list.Elements)
                        EmitValue(ctx, directive, element, active);
                    ctx.Emit(BcOp.MkList, directive.Line, directive.Column, list.Elements.Count);
                });
                return;

            case SetVal set:
                EmitContainer(ctx, directive, set, set.Const, active, () =>
                {
                    foreach (var element in set.Elements)
                        EmitValue(ctx, directive, element, active);
                    ctx.Emit(BcOp.MkSet, directive.Line, directive.Column, set.Elements.Count);
                });
                return;

            case DictVal dict:
                EmitContainer(ctx, directive, dict, dict.Const, active, () =>
                {
                    foreach (var entry in dict.Entries)
                    {
                        EmitValue(ctx, directive, entry.Key, active);
                        EmitValue(ctx, directive, entry.Value, active);
                    }
                    ctx.Emit(BcOp.MkDict, directive.Line, directive.Column, dict.Entries.Count);
                });
                return;

            case RangeVal range:
                EmitValue(ctx, directive, range.Start, active);
                EmitValue(ctx, directive, range.End, active);
                var flags = BcRangeFlags.HasLo | BcRangeFlags.HasHi
                    | (range.StartClosed ? BcRangeFlags.StartClosed : 0)
                    | (range.EndClosed ? BcRangeFlags.EndClosed : 0);
                ctx.Emit(BcOp.MkRng, directive.Line, directive.Column, flags);
                return;

            case VoidVal or BoolVal or IntVal or RealVal or BigIntVal or StringVal or CharVal:
                ctx.EmitConst(value, directive.Line, directive.Column);
                return;
        }

        throw Error(ctx, directive, "parse.eval.constant_type", TypeName(value));
    }

    private static void EmitContainer(
        CompilerCodegenContext ctx,
        DirectiveExpr directive,
        RuntimeValue container,
        bool frozen,
        HashSet<RuntimeValue> active,
        Action build)
    {
        if (!active.Add(container))
            throw Error(ctx, directive, "parse.eval.cyclic");

        build();
        active.Remove(container);

        if (frozen)
        {
            ctx.EmitVoid(directive.Line, directive.Column);
            ctx.Emit(BcOp.CalMbr, directive.Line, directive.Column, ctx.Intern("!"));
        }
    }

    private static string TypeName(RuntimeValue value) => value.Type.Name ?? value.GetType().Name;

    private static List<Statement> ToStatements(Expression expr) => expr switch
    {
        DoExpr d => d.Statements,
        BlockExpr b => b.Statements,
        BinaryExpr { Left: IdentifierExpr id, Op: ":=" } b => [Define(id, b)],
        BinaryExpr { Left: IdentifierExpr id, Op: "=" } b => [Assign(id, b)],
        BinaryExpr { Left: MemberAccess ma, Op: ":=" or "=" } b =>
            [new SlotAssign(ma, b.Right, b.Op == ":=") { Line = b.Line, Column = b.Column }],
        _ => [new ExpressionStatement(expr) { Line = expr.Line, Column = expr.Column }],
    };

    private static VarDefinition Define(IdentifierExpr id, BinaryExpr b)
        => new(id.Name, null, b.Right) { Line = b.Line, Column = b.Column };

    private static Statement Assign(IdentifierExpr id, BinaryExpr b)
        => new Assignment(id.Name, b.Right) { Line = b.Line, Column = b.Column };

    private static SyntaxException Error(CompilerCodegenContext ctx, DirectiveExpr directive, string key, params string[] args)
        => new(Messages.T(key, args), new SourceSpot(ctx.Source, directive.Line, directive.Column));
}
