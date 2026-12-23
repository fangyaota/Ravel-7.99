namespace Ravel.Runtime;

public sealed record ControlTemplate(string Name, BcChunk Chunk);

public static class ControlTemplates
{
    private static ControlTemplate Make(string name, params BcIns[] code) => new(name, new BcChunk
    {
        RootEnd = code.Length,
        Code = code,
        Lines = new int[code.Length],
        Cols = new int[code.Length],
    });

    public static readonly ControlTemplate With = Make("With", new BcIns(BcOp.With));
    public static readonly ControlTemplate CallCC = Make("CallCC", new BcIns(BcOp.CallCC));
    public static readonly ControlTemplate Using = Make("Using", new BcIns(BcOp.Using));
    public static readonly ControlTemplate Eval = Make("Eval", new BcIns(BcOp.Eval));
    public static readonly ControlTemplate EvalScope = Make("EvalScope", new BcIns(BcOp.EvalScope));
    public static readonly ControlTemplate ClassInit = Make("ClassInit", new BcIns(BcOp.New));
    public static readonly ControlTemplate ImplMake = Make("ImplMake", new BcIns(BcOp.Impl));
    public static readonly ControlTemplate SeqOp = Make("SeqOp", new BcIns(BcOp.Seq));
    public static readonly ControlTemplate Compose = Make("Compose", new BcIns(BcOp.Comps));
    public static readonly ControlTemplate Then = Make("Then",
        new BcIns(BcOp.Arg, 1), new BcIns(BcOp.Arg, 0), new BcIns(BcOp.Arg, 2),
        new BcIns(BcOp.Call), new BcIns(BcOp.Call));
    public static readonly ControlTemplate TraitOp = Make("TraitOp", new BcIns(BcOp.Trait));
    public static readonly ControlTemplate CallAssign = Make("CallAssign",
        new BcIns(BcOp.Arg, 0), new BcIns(BcOp.Arg, 1), new BcIns(BcOp.Call), new BcIns(BcOp.SetArg, 2));
    public static readonly ControlTemplate CallReturn = Make("CallReturn",
        new BcIns(BcOp.Arg, 0), new BcIns(BcOp.Arg, 1), new BcIns(BcOp.Call), new BcIns(BcOp.Pop), new BcIns(BcOp.Arg, 2));
    public static readonly ControlTemplate CtorApply = Make("CtorApply",
        new BcIns(BcOp.Arg, 0), new BcIns(BcOp.Arg, 1), new BcIns(BcOp.Call), new BcIns(BcOp.HalfCt, 2));
    public static readonly ControlTemplate Ravel = Make("Ravel", new BcIns(BcOp.Ravel));
    public static readonly ControlTemplate While = new("While", new BcChunk
    {
        RootEnd = 11,
        Code =
        [
            new(BcOp.LdCst, 0), new(BcOp.Arg, 0), new(BcOp.LdCst, 0), new(BcOp.Call), new(BcOp.JmpF, 6),
            new(BcOp.Arg, 1), new(BcOp.LdCst, 0), new(BcOp.Call), new(BcOp.Swap), new(BcOp.Pop), new(BcOp.Jmp, -10),
        ],
        Lines = new int[11],
        Cols = new int[11],
        Consts = [VoidVal.Instance],
    });
    public static readonly ControlTemplate ByteCodesEval = Make("ByteCodesEval", new BcIns(BcOp.RunBc));
    public static readonly ControlTemplate Export = Make("Export", new BcIns(BcOp.Export));
    public static readonly ControlTemplate AutoImport = Make("AutoImport", new BcIns(BcOp.Import));
    public static readonly ControlTemplate MemberCall = new("MemberCall", new BcChunk
    {
        RootEnd = 5,
        Code =
        [
            new(BcOp.Arg, 0), new(BcOp.LdCst, 0), new(BcOp.Call), new(BcOp.Arg, 1), new(BcOp.Call),
        ],
        Lines = new int[5],
        Cols = new int[5],
        Consts = [VoidVal.Instance],
    });
}

public sealed record ControlFunction(ControlTemplate Template, int Arity, RList<RuntimeValue> Args)
    : FunctionVal(null!, (_, _) => FunctionVal.PlaceholderBody("ControlFunction"))
{
    public IReadOnlyList<(string Name, ObjectVal Type)?>? Declared { get; init; }

    public ControlFunction Accumulate(RuntimeValue a) => this with { Args = Args.Add(a) };

    public bool IsFinalAfter(int incoming) => Args.Count + incoming >= Arity;

    public override string ToString() => Template.Name == "Then" && Args.Count == 2
        ? $"<function {Args.At(0)} >> {Args.At(1)}>"
        : $"<builtin {Template.Name} {Args.Count}/{Arity}>";
}
