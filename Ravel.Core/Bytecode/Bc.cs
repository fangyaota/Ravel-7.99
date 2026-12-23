namespace Ravel.Runtime;

public enum BcOp : byte
{
    LdCst,
    Load,
    Define,
    Assign,
    GetMbr,
    SetMbr,
    Call,
    AsgnOp,
    Pop,
    MkList,
    MkSet,
    MkDict,
    MkRng,
    MkBlk,
    DefLam,
    SetAut,
    WarnFn,
    MkCode,
    GetSlV,
    GetSlM,
    SetSlV,
    SetSlM,
    ChkMbr,
    Reject,
    BegMbr,
    ResMbr,
    Jmp,
    Arg,
    JmpF,
    Swap,
    SetArg,
    HalfCt,
    With,
    Ravel,
    Using,
    Import,
    Eval,
    New,
    Impl,
    Seq,
    Comps,
    Trait,
    CallCC,
    Export,
    RunBc,
    CalMbr,
    EvalScope,
}

public readonly record struct BcIns(BcOp Op, int A = 0, int B = 0);

public static class BcRangeFlags
{
    public const int HasLo = 1;
    public const int HasHi = 2;
    public const int StartClosed = 4;
    public const int EndClosed = 8;
}

public sealed class BcChunk
{
    public string? Source;
    public int RootEnd;
    public BcIns[] Code = [];
    public int[] Lines = [];
    public int[] Cols = [];
    public RuntimeValue[] Consts = [];
    public string[] Names = [];
}

internal sealed record PendingLambda(string ParamName, List<string>? ParamAttrs);

internal sealed record CodeFrame(BcChunk Chunk) : Frame
{
    public int Ip;
    public int End = Chunk.RootEnd;
    public List<RuntimeValue> Stack = new();
    public int ImportIp = -1;
    public bool ImportResumed;
    public int Line;
    public int Column;
    public MemberCompoundState? MemberState;
    public PendingLambda? Pending;
    public RList<RuntimeValue>? ControlArgs;
    public object? ControlData;

    public override Frame WithResult(RuntimeValue v)
    {
        if (ImportIp >= 0)
        {
            Ip = ImportIp;
            ImportIp = -1;
            ImportResumed = true;
            return this;
        }

        Stack.Add(v);
        return this;
    }
}

internal sealed class MemberCompoundState
{
    public RuntimeValue Obj = null!;
    public RuntimeValue Right = null!;
    public string Member = "";
    public string Op = "";
    public bool By;
    public int Stage;
    public Variable? Field;
    public RuntimeValue? Prop;
    public RuntimeValue? NewValue;
}
