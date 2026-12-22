namespace Ravel;

using Ravel.Runtime;

public sealed class IncludeFeature : CompilerFeature
{
    public override string Name => "Include";

    public override CompilerValueKind ValueKind => CompilerValueKind.String;

    public override bool ExpandsSource => true;

    public override string? ExpandSource(CompilerSourceContext ctx, string value)
    {
        var path = ctx.ResolveInclude(value);
        return ctx.ExpandFile(value, path);
    }
}

public sealed class LibraryFeature : CompilerFeature
{
    public override string Name => "Library";

    public override CompilerValueKind ValueKind => CompilerValueKind.String;
}

public sealed class ExpandFeature : CompilerFeature
{
    public override string Name => "Expand";

    public override bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveExpr directive)
    {
        if (directive.Args.Count != 2)
            throw new SyntaxException(Messages.T("parse.parser.expand_needs_args"),
                new SourceSpot(ctx.Source, directive.Line, directive.Column));
        ctx.CompileExpr(Lowering.Apply(directive.Args[0], ctx.Source));
        ctx.EmitByteCodes(Lowering.Apply(directive.Args[1], ctx.Source), directive.Line, directive.Column);
        ctx.Emit(BcOp.Call, directive.Line, directive.Column);
        return true;
    }
}

public sealed class NoLowerFeature : CompilerFeature
{
    public override string Name => "NoLower";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;
}

public sealed class WarnFeature : CompilerFeature
{
    public override string Name => "Warn";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;
}

public sealed class MoreControlFlowFeature : CompilerFeature
{
    public override string Name => "MoreControlFlow";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;

    public override void OnParse(CompilerParseContext ctx, DirectiveExpr directive)
    {
        if (BoolValue(directive.Args.Count > 0 ? directive.Args[0] : null) is { } flag) ctx.SetFlag(Name, flag);
    }
}

public sealed class IgnoreTypesFeature : CompilerFeature
{
    public override string Name => "IgnoreTypes";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;

    public override void OnParse(CompilerParseContext ctx, DirectiveExpr directive)
    {
        if (BoolValue(directive.Args.Count > 0 ? directive.Args[0] : null) is { } flag) ctx.SetFlag(Name, flag);
    }
}

public sealed class AutoImportFeature : CompilerFeature
{
    public override string Name => "AutoImport";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;

    public override bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveExpr directive)
    {
        if (directive.Args.Count > 0)
        {
            ctx.CompileExpr(directive.Args[0]);
            ctx.Emit(BcOp.SetAut, directive.Line, directive.Column);
        }
        else
        {
            ctx.EmitVoid(directive.Line, directive.Column);
        }

        return true;
    }
}
