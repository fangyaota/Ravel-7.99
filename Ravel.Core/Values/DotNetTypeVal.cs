namespace Ravel.Runtime;

public record DotNetTypeVal : RuntimeValue
{
    public Type DotNetType { get; init; }

    public override ObjectVal Type => BuiltinClasses.DotNetType;

    public DotNetTypeVal(Type t, Scope? members = null)
        => DotNetType = t;

    public override string ToString() => ShowDepth.Guard(() => "DotNetType " + DotNetType.FullName);
}
