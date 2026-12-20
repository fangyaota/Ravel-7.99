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
            ListVal rs => FunctionVal.Direct(body => BuildInterface(scope, Requirements(rs), body)),

            ObjectVal { IsClass: true } of when of.Type.IsAssignableTo(Interface)
                => FunctionVal.Direct(body => BuildInterface(scope, [of], body)),

            ObjectVal { IsClass: true } of => throw new RuntimeException(
                Messages.T("runtime.interface.class_not_interface", of), ErrorKind.Type),

            FunctionVal => BuildInterface(scope, [], param),

            _ => throw new RuntimeException(
                Messages.T("runtime.interface.needs_block_or_interface", param.Type), ErrorKind.Argument),
        }));

        BuiltinCtor(BaseInterface, new NativeClosure("_", Object, (scope, param) => param switch
        {
            ObjectVal { IsClass: true } of => new ControlFunction(ControlTemplates.ImplMake, 3,
                    RList<RuntimeValue>.Empty.Add(scope.Lookup(ObjectVal.ThisMember).Value).Add(of))
                { Declared = [null, null, (Messages.T("runtime.interface.impl_body"), Block)] },

            _ => throw new RuntimeException(
                Messages.T("runtime.interface.impl_needs_class", param.Type), ErrorKind.Argument),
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

    internal static void FinishImplementation(IInterpreter interp, ObjectVal impl, ObjectVal target)
    {

        impl.Scope.Define(TargetMember, target).SetAttr(Attr.Unreadable);
        impl.Scope.Define(GenerationMember, IntVal.Of(0)).SetAttr(Attr.Unreadable);

        impl.Scope.DefineOrReplace(ObjectVal.ThisMember, impl);
        InstallInstance(interp, impl);
    }

    private static void InstallInstance(IInterpreter interp, ObjectVal impl)
    {
        if (impl.Scope.LookupField(InstanceMember) != null)
            throw new RuntimeException(Messages.T("runtime.class.interface_reserved_slot_name", impl.Type.DisplayName, InstanceMember), ErrorKind.Argument);

        var id = ImplId(impl);
        var getter = new NativeClosure(InstanceMember, Object, (scope, _) =>
            interp.ActiveInstance(scope, id.Value) ?? throw new RuntimeException(
                Messages.T("runtime.interface.instance_outside_impl"), ErrorKind.Name));
        var setter = new NativeClosure(InstanceMember, Object, (_, _) => throw new RuntimeException(
            Messages.T("runtime.interface.instance_read_only"), ErrorKind.Access));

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

    internal static RuntimeValue Use(IInterpreter interp, RuntimeValue v, Scope into, string caller)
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
