namespace Ravel.Runtime;

using Ravel.Runtime.Values;

internal static class FunctionMembers
{
    internal static readonly IMemberSet Set = MemberSet.Scan(typeof(FunctionMembers), ObjectMembers.Set);

    private static FunctionVal AsFunction(RuntimeValue s, string what)
        => s as FunctionVal ?? throw new RuntimeException(Messages.T("runtime.function.only_for_functions", what, s.Type), ErrorKind.Type);

    // 名字是**一个字符串**,不是方法:`f.Name` 直接读到值,`f.Name = "x"` 改掉它 ——
    // 所以挂成 `by` 槽(`[ClassProperty]` 读半边、`[ClassPropertySetter]` 写半边),
    // 不提供 `Name ()` 那种调用形状(从前两种写法并存,是这套特判留下的)。
    [ClassProperty("Name")]
    private static RuntimeValue Name(RuntimeValue self) => new StringVal(((ObjectVal)self).Name ?? "");

    [ClassPropertySetter("Name")]
    private static RuntimeValue Rename(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not StringVal sv)
            throw new RuntimeException(
                Messages.T("runtime.call.needs_argument_type", "Name ", "字符串名称", arg.Type),
                ErrorKind.Argument);
        ((ObjectVal)self).Name = sv.Value;
        return VoidVal.Instance;
    }

    [ClassMethod("Scope")]
    private static RuntimeValue Scope(RuntimeValue self)
        => new ScopeVal(AsFunction(self, "Scope").CaptureScope ?? new Scope());

    [ClassMethod("Body")]
    private static RuntimeValue Body(RuntimeValue self) => self switch
    {
        LambdaVal lam => new BlockVal(lam.Block, lam.CaptureScope),
        ClassVal c => c.ClassBody ?? BuiltinClasses.EmptyBody,
        BlockVal b => b,
        _ => BuiltinClasses.EmptyBody,
    };

    // 换作用域 / prepend / append 只有真函数能做(类对象的作用域是它的实例作用域,不能换)

    [ClassMethod("SetScope")]
    private static RuntimeValue SetScope(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not ScopeVal sv) throw new RuntimeException(Messages.T("runtime.function.set_scope_needs_scope", arg.Type), ErrorKind.Argument);
        AsFunction(self, "SetScope").CaptureScope = sv.Inner;
        return VoidVal.Instance;
    }

    [ClassMethod("Prepend")]
    private static RuntimeValue Prepend(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not FunctionVal p) throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "prepend ", "函数实参", arg.Type), ErrorKind.Argument);
        return AsFunction(self, "Prepend").Prepend(p);
    }

    [ClassMethod("Append")]
    private static RuntimeValue Append(RuntimeValue self, RuntimeValue arg)
    {
        if (arg is not FunctionVal p) throw new RuntimeException(Messages.T("runtime.call.needs_argument_type", "append ", "函数实参", arg.Type), ErrorKind.Argument);
        return AsFunction(self, "Append").Append(p);
    }
}
