namespace Ravel.Runtime;

public enum BcOp : byte
{
    Const,
    Load,
    Define,
    Assign,
    GetMember,
    SetMember,
    Call,
    Pipe,
    CompoundAssign,
    Pop,
    MakeList,
    MakeSet,
    MakeDict,
    MakeRange,
    MakeBlock,
    MakeLambda,
    SetAutoImport,
    WarnForgot,
    MakeByteCodes,
    UnaryThrow,
    SlotVar,
    SlotMember,
    SlotAssignVar,
    SlotAssignMember,
    MemberCheck,
    Fail,
    CompoundMemberBegin,
    CompoundMemberResume,
}

public readonly record struct BcIns(BcOp Op, int A = 0, int B = 0);

public readonly record struct BcRangeInfo(bool HasLo, bool HasHi, bool StartClosed, bool EndClosed);

public readonly record struct BcBlockInfo(BlockExpr Block, BcChunk Chunk);

public readonly record struct BcLambdaInfo(LambdaExpr Node, BcChunk Chunk)
{
    public string Signature { get; init; } = "";
}

public sealed class BcChunk
{
    public string? Source;
    public BcIns[] Code = [];
    public int[] Lines = [];
    public int[] Cols = [];
    public RuntimeValue[] Consts = [];
    public string[] Names = [];
    public VarDefinition[] Defs = [];
    public BcRangeInfo[] Ranges = [];
    public BcBlockInfo[] Blocks = [];
    public BcLambdaInfo[] Lambdas = [];
    public AstNode[] Nodes = [];
}

internal sealed record CodeFrame(BcChunk Chunk) : Frame
{
    public int Ip;
    public List<RuntimeValue> Stack = new();
    public int ImportIp = -1;
    public int Line;
    public int Column;
    public MemberCompoundState? MemberState;

    public override Frame WithResult(RuntimeValue v)
    {
        if (ImportIp >= 0)
        {
            Ip = ImportIp;
            ImportIp = -1;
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
