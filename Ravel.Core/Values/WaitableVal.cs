namespace Ravel.Runtime;

public sealed record WaitableVal(Task<RuntimeValue> Job) : RuntimeValue
{
    public override ObjectVal Type => BuiltinClasses.Waitable;
    public override string ToString() => Messages.T("runtime.value.waitable");
}
