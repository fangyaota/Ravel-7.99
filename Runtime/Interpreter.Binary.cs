namespace Ravel.Runtime;

public partial class Interpreter
{
    private (FunctionVal Fn, bool Builtin) BindOperator(RuntimeValue left, string op)
    {
        var fn = left.MemberScope.LookupField(op)?.Value as FunctionVal;
        if (fn == null && left is ObjectVal o && HasTraitOperator(o, op))
            return (new BoundTraitOp(o, op), false);

        if (fn == null)
            throw new RuntimeException(Messages.T("runtime.operator.unsupported", left.Type, op), ErrorKind.Type);

        return (fn, fn is BuiltinMethodVal);
    }

    private static FunctionVal BindSelf(FunctionVal fn, RuntimeValue self)
        => fn is ISelfBinding ? ObjectVal.BindMethod(fn, self) : fn;

    private bool HasTraitOperator(ObjectVal self, string op)
        => (self.Scope.LookupField(op) is { } own && own.HasAttr(Attr.By))
           || BuiltinClasses.TraitSlot(this, self, op) != null;

    private static readonly RealVal PositiveInfinity = new(double.PositiveInfinity);
    private static readonly RealVal NegativeInfinity = new(double.NegativeInfinity);

    private static (RuntimeValue Left, RuntimeValue Right) PromoteNumbers(RuntimeValue a, RuntimeValue b, string op)
    {
        if (op is not ("+" or "-" or "*" or "/" or "%" or "**")) return (a, b);
        if (!BuiltinClasses.IsNumeric(a) || !BuiltinClasses.IsNumeric(b)) return (a, b);
        if (a is RealVal || b is RealVal)
            return (new RealVal(BuiltinClasses.AsDouble(a, op)), new RealVal(BuiltinClasses.AsDouble(b, op)));
        if (a is BigFractionVal || b is BigFractionVal
            || a is FractionVal && b is BigIntVal || b is FractionVal && a is BigIntVal)
            return (ToBigFraction(a), ToBigFraction(b));
        if (a is FractionVal || b is FractionVal)
            return (ToFraction(a), ToFraction(b));
        return (a, b);
    }

    private static RuntimeValue ToFraction(RuntimeValue v) => v switch
    {
        IntVal i => new FractionVal(i.Value, 1),
        _ => v,
    };

    private static RuntimeValue ToBigFraction(RuntimeValue v) => v switch
    {
        FractionVal f => new BigFractionVal(f.Num, f.Den),
        BigIntVal bi => new BigFractionVal(bi.Value, System.Numerics.BigInteger.One),
        IntVal i => new BigFractionVal(i.Value, System.Numerics.BigInteger.One),
        _ => v,
    };

    private static string BaseOp(string compound)
        => compound == "**=" ? "**" : compound[..1];

    private RuntimeValue PropOf(Variable field, TraitHit? hit, RuntimeValue self)
        => hit is { } h && field.HasAttr(Attr.By) ? BuiltinClasses.Activate(this, h)
                                                  : BuiltinClasses.BindProperty(field.Value, self);

    private void CheckMemberAccess(Variable field, ObjectVal obj, string member)
    {
        if (field.HasAttr(Attr.Core) && !IsUnsafe)
            throw new RuntimeException(Messages.T("runtime.member.core_field_requires_unsafe", member), ErrorKind.Access);
        if (field.HasAttr(Attr.Internal))
            throw new RuntimeException(Messages.T("runtime.member.internal_field_not_writable", member), ErrorKind.Access);
        if (!CheckFieldAccess(field, obj))
            throw new RuntimeException(Messages.T(field.HasAttr(Attr.Private)
                ? "runtime.member.field_private"
                : "runtime.member.field_protected", member), ErrorKind.Access);
    }
}
