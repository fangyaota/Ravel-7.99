namespace Ravel.Runtime;

public record DotNetVal : RuntimeValue
{
    private readonly ClassVal? _classType;

    public object? Value { get; init; }

    public override ObjectVal Type => _classType ?? BuiltinClasses.DotNetObject;

    public DotNetVal(object? value, Scope? members = null)
        => Value = value;

    public DotNetVal(object? value, ClassVal classType, Scope? members = null)
    {
        Value = value;
        _classType = classType;
    }

    public override string ToString()
        => ShowDepth.Guard(() => Value is null ? "DotNetObject (null)" : "DotNetObject " + NetBridge.Show(Value));

    public object? ToObject(Type target, string what = "ToObject") => NetBridge.To(Value, target, what);
}
