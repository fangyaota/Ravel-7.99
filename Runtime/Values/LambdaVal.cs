namespace Ravel.Runtime;

public sealed record LambdaVal(string ParamName, string ParamDisplay, ObjectVal ParamType, BcChunk Chunk, string Signature)
    : FunctionVal(null!, (_, _) => FunctionVal.PlaceholderBody("LambdaVal"))
{
    public List<string>? ParamAttrs { get; init; }

    public override string ToString()
        => "<function " + (Name is { Length: > 0 } n ? n + " " : "") + Describe() + ">";

    internal string Describe()
    {
        var text = Signature;
        var applied = Applied();
        if (applied.Count > 0) text += " applied " + string.Join(" ", applied);
        return text;
    }

    private List<string> Applied()
    {
        var outer = new List<string>();
        for (var scope = CaptureScope; scope != null;)
        {
            if (scope.LookupField("self")?.Value is not FunctionVal caller) break;
            var name = caller switch
            {
                LambdaVal l => l.ParamDisplay,
                NativeClosure nc => nc.ParamName,
                _ => null,
            };
            if (name == null || scope.LookupField(name) is not { } arg) break;

            outer.Insert(0, name + "=" + ShowDepth.Guard(() => arg.Value.ToString() ?? "()"));
            scope = caller.CaptureScope;
        }

        return outer;
    }
}
