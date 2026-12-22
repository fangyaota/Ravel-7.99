namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class ByteCodesMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(ByteCodesMembers), ObjectMembers.Set);

    [ClassProperty("Evaluate")]
    private static RuntimeValue Evaluate(RuntimeValue self)
        => new ControlFunction(ControlTemplates.ByteCodesEval, 1, RList<RuntimeValue>.Empty.Add(self));

    [ClassMethod("Count")]
    private static RuntimeValue Count(RuntimeValue self)
    {
        var value = (ByteCodesVal)self;
        return IntVal.Of(value.End - value.Entry);
    }

    [ClassMethod("ToString")]
    private static RuntimeValue ToString(RuntimeValue self)
        => new StringVal(BytecodeText.Text((ByteCodesVal)self));

    [ClassMethod("Lines")]
    private static RuntimeValue Lines(RuntimeValue self)
        => new ListVal([.. BytecodeText.InstructionLines((ByteCodesVal)self).Select(s => (RuntimeValue)new StringVal(s))]);

    [ClassMethod("Consts")]
    private static RuntimeValue Consts(RuntimeValue self)
    {
        var value = (ByteCodesVal)self;
        var chunk = BytecodeText.Project(value.Chunk, value.Entry, value.End);
        return new ListVal([.. chunk.Consts]);
    }

    [ClassMethod("Names")]
    private static RuntimeValue Names(RuntimeValue self)
    {
        var value = (ByteCodesVal)self;
        var chunk = BytecodeText.Project(value.Chunk, value.Entry, value.End);
        return new ListVal([.. chunk.Names.Select(s => (RuntimeValue)new StringVal(s))]);
    }
}
