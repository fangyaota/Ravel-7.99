namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal sealed class PairMembers : SequenceMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(PairMembers), ValueCopyMembers.Set);

    [ClassProperty("IsConst", ReadOnly = true)]
    private static RuntimeValue IsConst(RuntimeValue self) => new BoolVal(true);

    [ClassMethod("!")]
    private static RuntimeValue Freeze(RuntimeValue self) => self;

    [ClassProperty("Key", ReadOnly = true)]
    private static RuntimeValue Key(RuntimeValue self) => ((PairVal)self).Key;

    [ClassProperty("Value", ReadOnly = true)]
    private static RuntimeValue Value(RuntimeValue self) => ((PairVal)self).Value;

    [ClassMethod("At")]
    private static RuntimeValue At(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is RangeVal)
            throw new RuntimeException(
                Messages.T("runtime.call.needs_argument_type", "At ", Messages.T("runtime.what.subscript"), arg), ErrorKind.Argument);
        if (arg is not IntVal i)
            throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "At ", Messages.T("runtime.what.int_argument"), arg.Type), ErrorKind.Argument);

        var p = (PairVal)self;
        return i.Value switch
        {
            0 => p.Key,
            1 => p.Value,
            _ => throw new RuntimeException(Messages.T("runtime.shared.index_out_of_range", "pair.At", Messages.T("runtime.what.index", i.Value), "2"),
                ErrorKind.Index),
        };
    }
}
