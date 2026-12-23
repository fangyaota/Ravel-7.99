namespace Ravel;

public sealed class InlineFeature : CompilerFeature
{
    public override string Name => "Inline";

    public override CompilerValueKind ValueKind => CompilerValueKind.BlockOrString;

    public override bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveExpr directive)
    {
        if (directive.Args.Count == 0) return false;
        BlockExpr? block = directive.Args[0] switch
        {
            BlockExpr b => b,
            StringLiteral s => BytecodeInstructions.ParseBlock(s.Value, ctx.Source, s.Line),
            _ => null,
        };
        if (block is null) return false;
        if (block.Statements.Count == 0)
        {
            ctx.EmitVoid(directive.Line, directive.Column);
            return true;
        }
        BytecodeInstructions.EmitStatements(ctx, block);
        return true;
    }
}
