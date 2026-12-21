namespace Ravel.Runtime;

public readonly struct BoxedValue(RuntimeValue value, IInterpreter interp)
{
    public RuntimeValue Value { get; } = value;

    public static FunctionVal? TryGetByGetter(IInterpreter interp, RuntimeValue value, string name)
    {

        var vr = value switch
        {
            ModuleVal mv => mv.Scope.Contains(name) ? mv.Scope.Lookup(name) : null,

            ObjectVal obj => obj.Scope.LookupField(name) ?? BuiltinClasses.ClassBySlot(obj, name),
            _ => value.MemberScope.LookupField(name),
        };

        var prop = vr?.Value;
        if (vr == null && value is not ModuleVal && BuiltinClasses.TraitSlot(interp, value, name) is { } hit)
        {
            vr = hit.Slot;
            prop = BuiltinClasses.Activate(interp, hit);
        }

        if (vr == null || !vr.HasAttr(Attr.By)) return null;

        var boxed = new BoxedValue(value, interp);

        if (value is ModuleVal m) boxed.CheckModuleReadAccess(m, vr, name);
        else if (value is ObjectVal obj) boxed.CheckObjectReadAccess(obj, vr, name);

        return interp.PropertyGetter(BuiltinClasses.BindProperty(prop!, value), name);
    }

    private RuntimeValue ResolveOperatorValue(string op)
    {
        if (Value.MemberScope.LookupField(op)?.Value is FunctionVal fn)
            return fn;

        if ((Value.MemberScope.LookupField(op) is { } own && own.HasAttr(Attr.By))
            || BuiltinClasses.TraitSlot(interp, Value, op) != null)
            return new BoundTraitOp(Value, op);

        throw new RuntimeException(Messages.T("runtime.operator.unsupported", Value.Type, op), ErrorKind.Type);
    }

    private bool IsUnbound(RuntimeValue value, string name)
        => !OperatorSymbols.IsSymbol(name)
           && ((value is ModuleVal mv && mv.Scope.Contains(name))
               || (value is PropertyVal && (name == ObjectVal.GetterMember || name == ObjectVal.SetterMember)));

    public BoxedValue GetMember(string name)
    {
        var v = GetMemberValue(name);
        return new BoxedValue(
            !IsUnbound(Value, name) && v is ISelfBinding && v is FunctionVal sf ? ObjectVal.BindMethod(sf, Value) : v,
            interp);
    }

    public RuntimeValue GetMemberValue(string name)
    {
        if (OperatorSymbols.IsSymbol(name))
            return ResolveOperatorValue(name);

        if (Value is PropertyVal pv)
        {
            if (name == ObjectVal.GetterMember) return pv.Getter;
            if (name == ObjectVal.SetterMember) return pv.Setter;
        }

        if (Value is ModuleVal mv && mv.Scope.Contains(name))
        {
            var vr = mv.Scope.Lookup(name);
            CheckModuleReadAccess(mv, vr, name);
            return vr.Value;
        }

        var member = Value.MemberScope.LookupField(name);
        if (member == null)
        {
            if (Value is not ModuleVal
                && BuiltinClasses.TraitSlot(interp, Value, name, allowPlain: true) is { } plain
                && !plain.Slot.HasAttr(Attr.By))
            {
                if (Value is ObjectVal owner) CheckObjectReadAccess(owner, plain.Slot, name);
                return BuiltinClasses.BindPlain(plain);
            }

            throw new RuntimeException(Messages.T("runtime.member.unknown_method", Value.KindName, name), ErrorKind.Attribute);
        }

        if (Value is ObjectVal obj) CheckObjectReadAccess(obj, member, name);
        return member.Value;
    }

    internal static void GateRead(Variable v, string name, IInterpreter interp)
    {
        if (v.HasAttr(Attr.Unreadable)) throw new RuntimeException(Messages.T("runtime.scope.variable_unreadable", name), ErrorKind.Access);
        if (v.HasAttr(Attr.Core) && !interp.IsUnsafe)
            throw new RuntimeException(Messages.T("runtime.member.core_field_requires_unsafe", name), ErrorKind.Access);
        if (v.HasAttr(Attr.Outdated)) Console.Error.WriteLine($"[outdated] '{name}' is deprecated");
    }

    private void CheckModuleReadAccess(ModuleVal mv, Variable vr, string name)
    {
        GateRead(vr, name, interp);
        if ((vr.HasAttr(Attr.Private) || vr.HasAttr(Attr.Protected)) && !IsInsideModule(mv))
            throw AccessDenied(vr, name);
    }

    private void CheckObjectReadAccess(ObjectVal obj, Variable vr, string name)
    {
        GateRead(vr, name, interp);
        if (!interp.CheckFieldAccess(vr, obj))
            throw AccessDenied(vr, name);
    }

    private bool IsInsideModule(ModuleVal mv)
    {
        for (var cur = interp.CurrentScope; cur != null; cur = cur.Parent)
            if (cur == mv.Scope) return true;
        return false;
    }

    internal static RuntimeException AccessDenied(Variable vr, string name)
        => new(Messages.T(vr.HasAttr(Attr.Private)
            ? "runtime.member.field_private"
            : "runtime.member.field_protected", name), ErrorKind.Access);

    public override string ToString() => Value.ToString();
}
