namespace Ravel.Runtime;

public record FunctionVal : ObjectVal
{
    public Func<RuntimeValue, RuntimeValue> Body { get; set; }

    public Scope CaptureScope { get; set; }

    public override ObjectVal Type => ClassType ??= BuiltinClasses.Function;

    public override string ToString() => Name != null ? "<function " + Name + ">" : "<function>";

    public FunctionVal(Scope captureScope, Func<Scope, RuntimeValue, RuntimeValue> rawBody, Scope? members = null)
        : base(null!, members)
    {

        ClassType = BuiltinClasses.Function;
        CaptureScope = captureScope;
        Body = a => rawBody(CaptureScope, a);
    }

    public static RuntimeValue PlaceholderBody(string what)
        => throw new RuntimeException(Messages.T("runtime.function.body_not_callable", what));

    public static FunctionVal From(Func<RuntimeValue, RuntimeValue> f)
        => new(null!, (_, a) => f(a));

    public static FunctionVal Direct(Func<RuntimeValue, RuntimeValue> f)
        => new(null!, (_, a) => f(a)) { Body = f };

    public static FunctionVal Direct(Func<RuntimeValue, RuntimeValue, RuntimeValue> f)
        => Direct(a1 => Partial(a2 => f(a1, a2)));

    public static FunctionVal Direct(Func<RuntimeValue, RuntimeValue, RuntimeValue, RuntimeValue> f)
        => Direct(a1 => Partial(a2 => Partial(a3 => f(a1, a2, a3))));

    public static FunctionVal From(Func<RuntimeValue, RuntimeValue, RuntimeValue> f)
        => From(a1 => Partial(a2 => f(a1, a2)));

    public static FunctionVal From(Func<RuntimeValue, RuntimeValue, RuntimeValue, RuntimeValue> f)
        => From(a1 => Partial(a2 => Partial(a3 => f(a1, a2, a3))));

    private static FunctionVal Partial(Func<RuntimeValue, RuntimeValue> f)
        => new(null!, (_, a) => f(a)) ;

    public FunctionVal Prepend(FunctionVal prefix) => this switch
    {
        ControlFunction { Kind: ControlKind.Then } c when c.Args.Count > 0
            => c with { Args = Replace(c.Args, 0, f => f.Prepend(prefix)) },
        _ => new ComposeVal(this, prefix, true),
    };

    public FunctionVal Append(FunctionVal suffix) => this switch
    {
        ControlFunction { Kind: ControlKind.Then } c when c.Args.Count > 0
            => c with { Args = Replace(c.Args, c.Args.Count - 1, f => f.Append(suffix)) },
        _ => new ComposeVal(this, suffix, false),
    };

    private static RList<RuntimeValue> Replace(RList<RuntimeValue> args, int index, Func<FunctionVal, FunctionVal> f)
    {
        var outArgs = RList<RuntimeValue>.Empty;
        for (var i = 0; i < args.Count; i++)
        {
            var a = args.At(i);
            outArgs = outArgs.Add(i == index && a is FunctionVal fn ? f(fn) : a);
        }

        return outArgs;
    }
}
