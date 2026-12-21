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

    public override bool WrapsStatement => true;

    public override bool WrapsExpression => true;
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

    public override void OnParse(CompilerParseContext ctx, Expression? value)
    {
        if (BoolValue(value) is { } flag) ctx.SetFlag(Name, flag);
    }
}

public sealed class IgnoreTypesFeature : CompilerFeature
{
    public override string Name => "IgnoreTypes";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;

    public override void OnParse(CompilerParseContext ctx, Expression? value)
    {
        if (BoolValue(value) is { } flag) ctx.SetFlag(Name, flag);
    }
}

public sealed class AutoImportFeature : CompilerFeature
{
    public override string Name => "AutoImport";

    public override CompilerValueKind ValueKind => CompilerValueKind.Bool;

    public override bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveStatement directive)
    {
        if (directive.Value != null)
        {
            ctx.CompileExpr(directive.Value);
            ctx.Emit(BcOp.SetAut, directive.Line, directive.Column);
        }
        else
        {
            ctx.EmitVoid(directive.Line, directive.Column);
        }

        return true;
    }
}
