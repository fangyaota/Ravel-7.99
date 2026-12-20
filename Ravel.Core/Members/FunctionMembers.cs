namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class FunctionMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(FunctionMembers), ObjectMembers.Set);

    [ClassProperty("Name")]
    private static RuntimeValue Name(RuntimeValue self) => new StringVal(((ObjectVal)self).Name ?? "");

    [ClassPropertySetter("Name")]
    private static RuntimeValue Rename(RuntimeValue self, RuntimeValue arg)
    {
        var sv = BuiltinClasses.Arg<StringVal>(arg, "Name ", Messages.T("runtime.what.string_name"));
        ((ObjectVal)self).Name = sv.Value;
        return VoidVal.Instance;
    }

    [ClassMethod("Scope")]
    private static RuntimeValue Scope(RuntimeValue self)
        => new ScopeVal(BuiltinClasses.AsFunction(self, "Scope").CaptureScope ?? new Scope());

    [ClassMethod("Body")]
    private static RuntimeValue Body(RuntimeValue self) => self switch
    {
        LambdaVal lam => new BlockVal(lam.Chunk, lam.Entry, lam.End, lam.CaptureScope),
        ClassVal c => c.ClassBody ?? BuiltinClasses.EmptyBody,
        BlockVal b => b,
        _ => BuiltinClasses.EmptyBody,
    };

    [ClassMethod("SetScope")]
    private static RuntimeValue SetScope(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not ScopeVal sv) throw new RuntimeException(Messages.T("runtime.function.set_scope_needs_scope", arg.Type), ErrorKind.Argument);
        BuiltinClasses.AsFunction(self, "SetScope").CaptureScope = sv.Inner;
        return VoidVal.Instance;
    }

    [ClassProperty("While")]
    private static RuntimeValue While(RuntimeValue self)
        => new ControlFunction(ControlTemplates.While, 2, RList<RuntimeValue>.Empty.Add(self));

    [ClassMethod("Prepend")]
    private static RuntimeValue Prepend(RuntimeValue self, RuntimeValue arg)
    {
        var p = BuiltinClasses.Arg<FunctionVal>(arg, "prepend ", Messages.T("runtime.what.function_argument"));
        return BuiltinClasses.AsFunction(self, "Prepend").Prepend(p);
    }

    [ClassMethod("Append")]
    private static RuntimeValue Append(RuntimeValue self, RuntimeValue arg)
    {
        var p = BuiltinClasses.Arg<FunctionVal>(arg, "append ", Messages.T("runtime.what.function_argument"));
        return BuiltinClasses.AsFunction(self, "Append").Append(p);
    }
}
