namespace Ravel.Runtime;

public readonly struct BoxedValue(RuntimeValue value, Interpreter interp)
{
    public RuntimeValue Value { get; } = value;

    public static FunctionVal? TryGetByGetter(Interpreter interp, RuntimeValue value, string name)
    {

        var vr = value switch
        {
            ModuleVal mv => mv.Scope.Contains(name) ? mv.Scope.Lookup(name) : null,

            ObjectVal obj => obj.Scope.LookupField(name) ?? BuiltinClasses.ClassBySlot(obj, name),
            _ => null,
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

    private FunctionVal ResolveOperator(string op)
    {
        if (Value.MemberScope.LookupField(op)?.Value is FunctionVal fn)

            return fn is ISelfBinding ? ObjectVal.BindMethod(fn, Value) : fn;

        if (Value is ObjectVal o
            && ((o.Scope.LookupField(op) is { } own && own.HasAttr(Attr.By))
                || BuiltinClasses.TraitSlot(interp, o, op) != null))
            return new BoundTraitOp(o, op);

        throw new RuntimeException(Messages.T("runtime.operator.unsupported", Value.Type, op), ErrorKind.Type);
    }

    public BoxedValue GetMember(string name)
    {

        if (OperatorSymbols.IsSymbol(name))
            return new BoxedValue(ResolveOperator(name), interp);

        if (Value is PropertyVal pv)
        {
            if (name == ObjectVal.GetterMember) return new BoxedValue(pv.Getter, interp);
            if (name == ObjectVal.SetterMember) return new BoxedValue(pv.Setter, interp);
        }

        if (Value is ModuleVal mv && mv.Scope.Contains(name))
        {
            var vr = mv.Scope.Lookup(name);
            CheckModuleReadAccess(mv, vr, name);
            return new BoxedValue(vr.Value, interp);
        }

        var member = Value.MemberScope.LookupField(name);
        if (member == null)
        {

            if (Value is not ModuleVal
                && BuiltinClasses.TraitSlot(interp, Value, name, allowPlain: true) is { } plain
                && !plain.Slot.HasAttr(Attr.By))
            {
                if (Value is ObjectVal owner) CheckObjectReadAccess(owner, plain.Slot, name);
                return new BoxedValue(BuiltinClasses.BindPlain(plain), interp);
            }

            throw new RuntimeException(Messages.T("runtime.member.unknown_method", Value.KindName, name), ErrorKind.Attribute);
        }

        if (Value is ObjectVal obj) CheckObjectReadAccess(obj, member, name);

        var v = member.Value;
        return new BoxedValue(
            v is ISelfBinding && v is FunctionVal sf ? ObjectVal.BindMethod(sf, Value) : v,
            interp);
    }

    internal static void GateRead(Variable v, string name, Interpreter interp)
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
