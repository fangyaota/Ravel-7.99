namespace Ravel;

internal readonly record struct Postfix(bool Args, bool Pipe, bool Block, bool Comp, bool Ternary = true, bool Arrow = true)
{
    public static readonly Postfix Full = new(true, true, false, true);

    public static readonly Postfix Bare = new(false, false, false, false);

    public static readonly Postfix PipeOnly = new(false, true, false, true);

    public static readonly Postfix CompHead = new(true, true, false, false);

    public static readonly Postfix DictKey = new(false, false, false, false, true, false);

    public Postfix NoPipe => this with { Pipe = false };

    public Postfix WithBlocks => this with { Block = true };
}
