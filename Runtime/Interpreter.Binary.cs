namespace Ravel.Runtime;

public partial class Interpreter
{

    private void StepBinary(NodeFrame nf, BinaryExpr bin)
    {

        if (bin is { Left: MemberAccess ma } && bin.Op is "=" or ":=")
        {
            StepMemberAssign(nf, bin, ma);
            return;
        }

        if (bin is { Left: IdentifierExpr id } && bin.Op == "=")
        {
            StepAssign(nf, id.Name, bin.Right);
            return;
        }

        if (bin is { Left: IdentifierExpr } && bin.Op == ":=")
            throw new RuntimeException(Messages.T("runtime.eval.definition_used_as_expression"));

        if ((bin.Op is "+=" or "-=" or "*=" or "/=" or "%=") && bin.Left is MemberAccess mac)
        {
            StepCompoundAssign(nf, bin, mac);
            return;
        }

        if (nf.Count == 0)
        {
            PushChild(nf, bin.Left);
            return;
        }

        if (nf.Count == 1)
        {
            PushChild(nf, bin.Right);
            return;
        }

        StepBinaryOp(nf, bin);
    }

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

    private void StepRange(NodeFrame nf, RangeExpr rng)
    {
        var wantLo = rng.Lo is not null;
        var wantHi = rng.Hi is not null;
        var need = (wantLo ? 1 : 0) + (wantHi ? 1 : 0);

        if (nf.Count < need)
        {
            if (wantLo && nf.Count == 0) PushChild(nf, rng.Lo!);
            else PushChild(nf, rng.Hi!);
            return;
        }

        var lo = wantLo ? nf.Result(0) : NegativeInfinity;
        var hi = wantHi ? nf.Result(wantLo ? 1 : 0) : PositiveInfinity;

        if (!BuiltinClasses.TryAsDouble(lo, out _) || !BuiltinClasses.TryAsDouble(hi, out _))
            throw new RuntimeException(
                Messages.T("runtime.range.endpoint_needs_number", !BuiltinClasses.TryAsDouble(lo, out _) ? lo : hi), ErrorKind.Type);

        Return(nf, new RangeVal(lo, hi, rng.StartClosed, rng.EndClosed));
    }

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

    private void StepBinaryOp(NodeFrame nf, BinaryExpr bin)
    {
        var left = nf.Result(0);
        var right = nf.Result(1);
        (left, right) = PromoteNumbers(left, right, bin.Op);

        if (bin.Op == "=")
            throw new RuntimeException(Messages.T("runtime.eval.assignment_target_invalid", left.Type));

        if (bin.Op is "+=" or "-=" or "*=" or "**=" or "/=" or "%=")
        {
            StepCompoundAssignVar(nf, bin, left, right);
            return;
        }

        var (fn, builtin) = BindOperator(left, bin.Op);

        if (builtin && bin.Op is "<:" or ":>" && right is ObjectVal rt
            && left is ObjectVal { IsClass: true } lt && rt.IsClass)
        {
            var (x, y) = bin.Op == "<:" ? (lt, rt) : (rt, lt);
            Return(nf, new BoolVal(BuiltinClasses.MatchesType(this, x, y)));
            return;
        }

        if (fn is BuiltinMethodVal bm) Return(nf, bm.Invoke(this, left, right));
        else CallInto(nf.Parent!, BindSelf(fn, left), right);
    }

    private static string BaseOp(string compound)
        => compound == "**=" ? "**" : compound[..1];

    private void StepCompoundAssignVar(NodeFrame nf, BinaryExpr bin, RuntimeValue left, RuntimeValue right)
    {
        if (bin.Left is not IdentifierExpr target)
            throw new RuntimeException(Messages.T("runtime.eval.compound_assignment_target_invalid", left.Type));
        (left, right) = PromoteNumbers(left, right, BaseOp(bin.Op));
        var (fn, builtin) = BindOperator(left, BaseOp(bin.Op));
        if (fn is not BuiltinMethodVal bm)
        {
            PushCallAssign(nf, BindSelf(fn, left), right, target.Name);
            return;
        }

        var r = bm.Invoke(this, left, right);
        nf.Scope.Assign(target.Name, r);
        Return(nf, r);
    }

    private void StepCompoundAssign(NodeFrame nf, BinaryExpr bin, MemberAccess ma)
    {
        var op = BaseOp(bin.Op);
        if (nf.Count == 0) { PushChild(nf, ma.Object); return; }
        if (nf.Count == 1) { PushChild(nf, bin.Right); return; }

        if (!nf.Result(0).HasOwnMembers)
            throw new RuntimeException(Messages.T("runtime.eval.compound_assignment_no_own_members", nf.Result(0).Type), ErrorKind.Type);
        var ov = (ObjectVal)nf.Result(0);

        var own = ov.Scope.LookupField(ma.Member) ?? BuiltinClasses.ClassBySlot(ov, ma.Member);
        var hit = own == null ? BuiltinClasses.TraitSlot(this, ov, ma.Member, allowPlain: true) : null;
        var field = own ?? hit?.Slot ?? throw new RuntimeException(Messages.T("runtime.member.no_field", ma.Member), ErrorKind.Attribute);
        CheckMemberAccess(field, ov, ma.Member);

        if (field.HasAttr(Attr.By))
        {

            StepByCompoundAssign(nf, op, field, PropOf(field, hit, ov), ma.Member);
            return;
        }

        if (nf.Count == 2)
        {
            var (pv, pr) = PromoteNumbers(field.Value, nf.Result(1), op);
            var (fn, _) = BindOperator(pv, op);
            if (fn is BuiltinMethodVal bm)
            {
                var r = bm.Invoke(this, pv, pr);
                field.Assign(r);
                Return(nf, r);
                return;
            }

            CallInto(nf, BindSelf(fn, field.Value), nf.Result(1));
            return;
        }

        field.Assign(nf.Result(2));
        Return(nf, nf.Result(2));
    }

    private RuntimeValue PropOf(Variable field, TraitHit? hit, RuntimeValue self)
        => hit is { } h && field.HasAttr(Attr.By) ? BuiltinClasses.Activate(this, h)
                                                  : BuiltinClasses.BindProperty(field.Value, self);

    private void StepByCompoundAssign(NodeFrame nf, string op, Variable field, RuntimeValue prop, string member)
    {
        if (nf.Count == 2)
        {
            CallInto(nf, PropertyGetter(prop, member), VoidVal.Instance);
            return;
        }

        if (nf.Count == 3)
        {
            var (fn, _) = BindOperator(nf.Result(2), op);
            CallInto(nf, BindSelf(fn, nf.Result(2)), nf.Result(1));
            return;
        }

        if (nf.Count == 4)
        {

            field.CheckWritable();
            CallInto(nf, PropertySetter(prop, member), nf.Result(3));
            return;
        }

        Return(nf, nf.Result(3));
    }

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

    private void StepMemberAssign(NodeFrame nf, BinaryExpr bin, MemberAccess ma)
    {
        var isDefine = bin.Op == ":=";
        if (nf.Count == 0)
        {
            PushChild(nf, ma.Object);
            return;
        }

        if (nf.Count == 1)
        {
            var obj = nf.Result(0);

            if (!obj.HasOwnMembers)
                throw new RuntimeException(Messages.T("runtime.member.value_type_has_no_members", obj.Type, ma.Member), ErrorKind.Type);
            var ov = (ObjectVal)obj;

            var ownF = ov.Scope.LookupField(ma.Member) ?? BuiltinClasses.ClassBySlot(ov, ma.Member);
            var field = ownF ?? (ownF == null ? BuiltinClasses.TraitSlot(this, ov, ma.Member, allowPlain: true)?.Slot : null);
            if (field == null)
            {
                if (!isDefine) throw new RuntimeException(Messages.T("runtime.member.no_field", ma.Member), ErrorKind.Attribute);
            }
            else
            {
                CheckMemberAccess(field, ov, ma.Member);
            }

            PushChild(nf, bin.Right);
            return;
        }

        var obj2 = nf.Result(0);
        var rv = nf.Result(1);
        var ov2 = (ObjectVal)obj2;

        if (isDefine)
        {
            ov2.Scope.DefineOrReplace(ma.Member, rv);
            Return(nf, rv);
            return;
        }

        var own2 = ov2.Scope.LookupField(ma.Member) ?? BuiltinClasses.ClassBySlot(ov2, ma.Member);
        var hit2 = own2 == null ? BuiltinClasses.TraitSlot(this, ov2, ma.Member, allowPlain: true) : null;
        var field2 = own2 ?? hit2?.Slot ?? throw new RuntimeException(Messages.T("runtime.member.no_field", ma.Member), ErrorKind.Attribute);
        WriteVariable(nf, field2, rv, PropOf(field2, hit2, ov2));
    }
}
