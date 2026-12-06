namespace Ravel.Runtime;

internal static partial class BuiltinClasses
{

    internal const string InstanceMember = "instance";
    internal const string InstanceActiveMember = "instance$active";
    internal const string ImplActiveMember = "impl$active";
    internal const string ImplIdMember = "impl$id";
    internal const string TargetMember = "target";
    internal const string GenerationMember = "generation";
    internal const string UseRegMember = "use$impls";
    internal const string DisposeMember = "Dispose";

    private static void InstallInterfaceInit()
    {

        BuiltinCtor(Interface, new NativeClosure("_", Object, (scope, param) => param switch
        {
            ListVal rs => FunctionVal.From(body => BuildInterface(scope, Requirements(rs), body)),

            ObjectVal { IsClass: true } of when of.Type.IsAssignableTo(Interface)
                => FunctionVal.From(body => BuildInterface(scope, [of], body)),

            ObjectVal { IsClass: true } of => throw new RuntimeException(
                $"`interface` 后面只能跟接口（一个要求：`interface 某接口 {{ … }}`）"
                + $"或一张要求表（`interface [A B] {{ … }}`）—— {of} 是个类；"
                + "要给某个类实现接口就写成 `某个接口 那个类 { … }`", ErrorKind.Type),

            FunctionVal => BuildInterface(scope, [], param),

            _ => throw new RuntimeException(
                "`interface` 后面要跟一个代码块（`interface { … }`）、一个接口（一个要求，"
                + "`interface 某接口 { … }`）或一张要求表（`interface [A B] { … }`），"
                + $"得到 {param.Type}", ErrorKind.Argument),
        }));

        BuiltinCtor(BaseInterface, new NativeClosure("_", Object, (scope, param) => param switch
        {
            ObjectVal { IsClass: true } of => new ControlFunction(ControlKind.ImplMake, 3,
                    RList<RuntimeValue>.Empty.Add(scope.Lookup(ObjectVal.ThisMember).Value).Add(of))
                { Declared = [null, null, ("实现体", Block)] },

            _ => throw new RuntimeException(
                "造实现要写成 `某个接口 那个类 { … }`（接口后面跟一个**类对象**），"
                + $"得到 {param.Type}", ErrorKind.Argument),
        }));

        IValue.ClassBody = BaseInterface.ClassBody;

    }

    private static List<ObjectVal> Requirements(ListVal list)
    {
        var reqs = new List<ObjectVal>();
        for (var i = 0; i < list.Elements.Count; i++)
        {
            if (list.Elements[i] is not ObjectVal { Type: var meta } o || !meta.IsAssignableTo(Interface))
                throw new RuntimeException(Messages.T("runtime.class.requirement_not_interface",i + 1), ErrorKind.Type);
            reqs.Add(o);
        }

        return reqs;
    }

    private static RuntimeValue BuildInterface(Scope scope, List<ObjectVal> requires, RuntimeValue body)
    {
        if (body is not BlockVal blk)
            throw new RuntimeException(Messages.T("runtime.class.interface_body_not_block", body.Type), ErrorKind.Argument);

        var trait = Install(scope, BaseInterface, blk);

        if (requires.Count > 0)
        {
            trait.Requires = requires;
            trait.Scope.DefineOrReplace(ObjectVal.RequiresMember, new ListVal([.. requires]))
                .SetAttr(Attr.Unreadable);
        }

        return trait;
    }

    internal static void FinishImplementation(Interpreter interp, ObjectVal impl, ObjectVal target)
    {

        impl.Scope.Define(TargetMember, target).SetAttr(Attr.Unreadable);
        impl.Scope.Define(GenerationMember, IntVal.Of(0)).SetAttr(Attr.Unreadable);

        impl.Scope.DefineOrReplace(ObjectVal.ThisMember, impl);
        InstallInstance(interp, impl);
    }

    private static void InstallInstance(Interpreter interp, ObjectVal impl)
    {
        if (impl.Scope.LookupField(InstanceMember) != null)
            throw new RuntimeException(Messages.T("runtime.class.interface_reserved_slot_name", impl.Type.DisplayName, InstanceMember), ErrorKind.Argument);

        var id = ImplId(impl);
        var getter = new NativeClosure(InstanceMember, Object, (scope, _) =>
            interp.ActiveInstance(scope, id.Value) ?? throw new RuntimeException(
                "`instance` 只在实现体的槽里有效：此刻没有正在被服务的实例"
                + "（它指的是「这一次调用在服务谁」，离开那次调用就没有了）", ErrorKind.Name));
        var setter = new NativeClosure(InstanceMember, Object, (_, _) => throw new RuntimeException(
            "`instance` 是只读的：它由引擎指到这一次服务的实例，不能赋值", ErrorKind.Access));

        var vr = impl.Scope.Define(InstanceMember, new PropertyVal(getter, setter));
        vr.SetAttr(Attr.By);
        vr.SetAttr(Attr.Readonly);

        vr.SetAttr(Attr.Protected);
    }

    private static int _implCount;

    private static IntVal ImplId(ObjectVal impl)
    {
        if (impl.Scope.LookupField(ImplIdMember)?.Value is IntVal had) return had;

        var id = IntVal.Of(++_implCount);
        impl.Scope.Define(ImplIdMember, id).SetAttr(Attr.Unreadable);
        return id;
    }

    internal static RuntimeValue Use(Interpreter interp, RuntimeValue v, Scope into, string caller)
    {
        if (v is not ObjectVal impl || impl.Scope.LookupField(TargetMember)?.Value is not ObjectVal)
            throw new RuntimeException(Messages.T("runtime.class.expected_implementation", v.Type), ErrorKind.Type);

        if (!ReferenceEquals(into, interp.GlobalScope)) interp.SawScopedUse = true;
        RegisterUse(into, impl);
        return impl;
    }

    internal static void RegisterUse(Scope scope, ObjectVal impl)
    {
        if (scope.LookupField(UseRegMember)?.Value is not ListVal reg)
        {
            reg = new ListVal([]);
            scope.DefineOrReplace(UseRegMember, reg).SetAttr(Attr.Unreadable);
        }

        reg.Elements.RemoveAll(x => x is ListVal e && e.Elements.Count > 0 && ReferenceEquals(e.Elements[0], impl));
        reg.Elements.Add(new ListVal([impl, IntVal.Of(Generation(impl))]));

        BumpRegistry();

        if (ReferenceEquals(impl.Type, IValue)
            && impl.Scope.LookupField(TargetMember)?.Value is ClassVal target)
            target.IsValueLike = true;
    }

    internal static RuntimeValue DisposeImplementation(ObjectVal impl)
    {
        BumpRegistry();

        if (ReferenceEquals(impl.Type, IValue)
            && impl.Scope.LookupField(TargetMember)?.Value is ClassVal target)
            target.IsValueLike = false;

        if (impl.Scope.LookupField(GenerationMember) is { } gen)
            gen.Assign(IntVal.Of(((IntVal)gen.Value).Value + 1));
        return VoidVal.Instance;
    }
}
