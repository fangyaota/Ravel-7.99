namespace Ravel.Runtime;

public partial class Interpreter
{
    private static RuntimeValue MakeNumber(NumberLiteral nn)
    {
        if (nn.Parsed is { } cached) return cached;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var text = nn.Digits;

        RuntimeValue v = nn.Suffix switch
        {
            'f' => new RealVal(double.Parse(text, ci)),
            'n' when !nn.IsFloat => new BigIntVal(System.Numerics.BigInteger.Parse(text, ci)),
            'i' when !nn.IsFloat => int.TryParse(text, System.Globalization.NumberStyles.None, ci, out var i)
                ? IntVal.Of(i)
                : throw new RuntimeException(Messages.T("runtime.value.int_suffix_out_of_range", text), ErrorKind.Value),
            '\0' => nn.IsFloat
                ? new RealVal(double.Parse(text, ci))
                : int.TryParse(text, System.Globalization.NumberStyles.None, ci, out var d)
                    ? IntVal.Of(d)
                    : new BigIntVal(System.Numerics.BigInteger.Parse(text, ci)),
            _ => throw new RuntimeException(Messages.T("runtime.value.float_suffix_needs_int", nn.Suffix, text), ErrorKind.Value),
        };

        return nn.Parsed = v;
    }

    private void StepNode(NodeFrame nf)
    {
        switch (nf.Node)
        {
            case NumberLiteral nn: if (nf.Count == 0) Return(nf, MakeNumber(nn)); break;
            case StringLiteral ss: if (nf.Count == 0) Return(nf, ss.Packed ??= new StringVal(ss.Value)); break;
            case CharLiteral cc: if (nf.Count == 0) Return(nf, new CharVal(cc.Value)); break;
            case VoidLiteral: if (nf.Count == 0) Return(nf, VoidVal.Instance); break;
            case SlotExpr slot: StepSlot(nf, slot); break;
            case SlotAssign sa: StepSlotAssign(nf, sa); break;
            case LiteralExpr le: if (nf.Count == 0) Return(nf, le.Value); break;
            case IdentifierExpr id: StepIdent(nf, id); break;
            case BinaryExpr bin: StepBinary(nf, bin); break;
            case UnaryExpr un: StepUnary(nf, un); break;
            case CallExpr call: StepCall(nf, call); break;
            case MemberAccess ma: StepMemberAccess(nf, ma); break;
            case PipeExpr pipe: StepPipe(nf, pipe); break;
            case ListLiteral l:
                StepSequenceLiteral(nf, l.Elements.Count, i => l.Elements[i], v => new ListVal(v));
                break;
            case RangeExpr r: StepRange(nf, r); break;
            case SetLiteral sl:
                StepSequenceLiteral(nf, sl.Elements.Count, i => sl.Elements[i],
                    v => new SetVal(new HashSet<RuntimeValue>(v)));
                break;
            case DictLiteral dl:

                StepSequenceLiteral(nf, dl.Entries.Count * 2,
                    i => i % 2 == 0 ? dl.Entries[i / 2].Key : dl.Entries[i / 2].Value,
                    v =>
                    {
                        var dict = new Dictionary<RuntimeValue, RuntimeValue>();
                        for (int i = 0; i < dl.Entries.Count; i++) dict[v[2 * i]] = v[2 * i + 1];
                        return new DictVal(dict);
                    });
                break;
            case BlockExpr b: if (nf.Count == 0) Return(nf, new BlockVal(b, nf.Scope)); break;
            case LambdaExpr lam: StepLambda(nf, lam); break;
            case VarDefinition v: StepVarDef(nf, v); break;
            case Assignment a: StepAssign(nf, a.Name, a.Value); break;

            case DirectiveStatement d: StepDirective(nf, d); break;
            case ExpandStatement ex: StepExpand(nf, ex); break;
            case ExpandExpr ee: StepExpandExpr(nf, ee); break;

            default: throw new InvalidOperationException(Messages.T("runtime.eval.unhandled_node_kind", nf.Node.GetType().Name));
        }
    }

    private void StepExpandExpr(NodeFrame nf, ExpandExpr ee)
    {
        switch (nf.Count)
        {
            case 0:
                PushChild(nf, ee.Target);
                break;
            case 1:
                CallInto(nf, nf.Result(0), Trees.From(ee.Body));
                break;
            default:
                Return(nf, nf.Result(1));
                break;
        }
    }

    private void StepExpand(NodeFrame nf, ExpandStatement ex)
    {
        switch (nf.Count)
        {
            case 0:
                PushChild(nf, ex.Target);
                break;
            case 1:
                CallInto(nf, nf.Result(0), Trees.From(ex.Body is ExpressionStatement alone ? alone.Expr : ex.Body));
                break;
            default:
                Return(nf, nf.Result(1));
                break;
        }
    }

    private void StepDirective(NodeFrame nf, DirectiveStatement d)
    {
        if (d.Name == "AutoImport" && d.Value != null)
        {
            if (nf.Count == 0)
            {
                PushChild(nf, d.Value);
                return;
            }

            if (nf.Result(0) is BoolVal flag) nf.Scope.AutoImportHere = flag.Value;
            Return(nf, VoidVal.Instance);
            return;
        }

        if (nf.Count == 0) Return(nf, VoidVal.Instance);
    }

    private void StepIdent(NodeFrame nf, IdentifierExpr id)
    {
        var imported = false;
        if (nf.Phase == 1)
        {
            imported = true;
            nf.Phase = 0;
            nf.Results = RList<RuntimeValue>.Empty;
        }
        else if (nf.Count > 0)
        {
            return;
        }

        var v = nf.Scope.LookupVar(id.Name, out var owner);
        if (v == null)
        {
            if (!imported && nf.Scope.AutoImportEnabled && TryAutoImport(nf, id.Name)) return;
            throw new RuntimeException(Messages.T("runtime.scope.undefined_variable", id.Name), ErrorKind.Name);
        }

        BoxedValue.GateRead(v, id.Name, this);
        if (owner is null && (v.HasAttr(Attr.Private) || v.HasAttr(Attr.Protected))
            && nf.Scope.TryLookup(ObjectVal.ThisMember)?.Value is ObjectVal self
            && ReferenceEquals(self.Scope.LookupField(id.Name), v))
            owner = self;
        if (owner is not null && !CheckFieldAccess(v, owner)) throw BoxedValue.AccessDenied(v, id.Name);
        if (v.HasAttr(Attr.By))
        {

            var prop = owner is null ? v.Value : BuiltinClasses.BindProperty(v.Value, owner);
            CallInto(nf.Parent!, PropertyGetter(prop, id.Name), VoidVal.Instance);
            return;
        }

        Return(nf, v.Value);
    }

    private void StepCall(NodeFrame nf, CallExpr call)
    {
        if (call.Function is MemberAccess ma)
        {
            StepMemberCall(nf, call, ma);
            return;
        }

        if (nf.Count == 0)
        {
            PushChild(nf, call.Function);
            return;
        }

        if (nf.Count == 1)
        {

            if (call.Argument is BlockExpr b) CallInto(nf.Parent!, nf.Result(0), new BlockVal(b, nf.Scope));
            else PushChild(nf, call.Argument);
            return;
        }

        CallInto(nf.Parent!, nf.Result(0), nf.Result(1));
    }

    private void StepMemberCall(NodeFrame nf, CallExpr call, MemberAccess ma)
    {
        switch (nf.Phase)
        {
            case 0:
                nf.Phase = 1;
                PushChild(nf, ma.Object);
                return;
            case 1:
            {
                var obj = nf.Result(0);
                var byGetter = BoxedValue.TryGetByGetter(this, obj, ma.Member);
                if (byGetter != null)
                {
                    nf.Phase = 3;
                    CallInto(nf, byGetter, VoidVal.Instance);
                    return;
                }

                var box = new BoxedValue(obj, this);
                var raw = box.GetMemberValue(ma.Member);
                if (raw is BuiltinMethodVal bm && obj is not ModuleVal
                    && !(obj is PropertyVal && (ma.Member == ObjectVal.GetterMember || ma.Member == ObjectVal.SetterMember)))
                    nf.Builtin = bm;
                else
                    nf.Stash = box.GetMember(ma.Member).Value;

                nf.Phase = 2;
                if (call.Argument is BlockExpr blk) FinishMemberCall(nf, new BlockVal(blk, nf.Scope), ma.Member);
                else PushChild(nf, call.Argument);
                return;
            }
            case 2:
                FinishMemberCall(nf, nf.Result(1), ma.Member);
                return;
            case 3:
                if (call.Argument is BlockExpr b)
                {
                    CallInto(nf.Parent!, nf.Result(1), new BlockVal(b, nf.Scope));
                    return;
                }
                nf.Phase = 4;
                PushChild(nf, call.Argument);
                return;
            default:
                CallInto(nf.Parent!, nf.Result(1), nf.Result(2));
                return;
        }
    }

    private void FinishMemberCall(NodeFrame nf, RuntimeValue arg, string member)
    {
        var obj = nf.Result(0);
        var (promoted, promotedArg) = PromoteNumbers(obj, arg, member);
        if (!ReferenceEquals(promoted, obj))
        {
            var pbox = new BoxedValue(promoted, this);
            if (pbox.GetMemberValue(member) is BuiltinMethodVal pm)
            {
                _top = nf.Parent!.WithResult(pm.Invoke(this, promoted, promotedArg));
                return;
            }
        }

        if (nf.Builtin is { } bm)
        {
            _top = nf.Parent!.WithResult(bm.Invoke(this, obj, arg));
            return;
        }

        CallInto(nf.Parent!, nf.Stash!, arg);
    }

    private void StepMemberAccess(NodeFrame nf, MemberAccess ma)
    {
        if (nf.Count == 0)
        {
            PushChild(nf, ma.Object);
            return;
        }

        var obj = nf.Result(0);
        var byGetter = BoxedValue.TryGetByGetter(this, obj, ma.Member);
        if (byGetter != null)
        {
            CallInto(nf.Parent!, byGetter, VoidVal.Instance);
            return;
        }

        Return(nf, new BoxedValue(obj, this).GetMember(ma.Member).Value);
    }

    private void StepPipe(NodeFrame nf, PipeExpr pipe)
    {
        if (nf.Count == 0)
        {
            PushChild(nf, pipe.Right);
            return;
        }

        if (nf.Count == 1)
        {
            PushChild(nf, pipe.Left);
            return;
        }

        if (nf.Result(1) is not FunctionVal fn) throw new RuntimeException(Messages.T("runtime.seq.pipe_lhs_not_function", nf.Result(1).Type), ErrorKind.Type);
        CallInto(nf.Parent!, fn, nf.Result(0));
    }

    private void StepUnary(NodeFrame nf, UnaryExpr un)
    {
        if (nf.Count == 0)
        {
            PushChild(nf, un.Operand);
            return;
        }

        throw new RuntimeException(Messages.T("runtime.value.unknown_unary_operator", un.Op));
    }

    private void StepSequenceLiteral(NodeFrame nf, int slots, Func<int, Expression> at,
                                     Func<List<RuntimeValue>, RuntimeValue> wrap)
    {
        if (nf.Count < slots)
        {
            PushChild(nf, at(nf.Count));
            return;
        }

        var vals = new List<RuntimeValue>(nf.Count);
        for (int i = 0; i < nf.Count; i++) vals.Add(nf.Result(i));
        Return(nf, wrap(vals));
    }

    private void StepLambda(NodeFrame nf, LambdaExpr lam)
    {
        if (nf.Count == 0)
        {
            PushChild(nf, lam.Param.Type);
            return;
        }

        var pt = AsClass(nf.Result(0), lam.Param.Name);
        Return(nf, new LambdaVal(lam.Param.Name, lam.Param.Type, pt, lam.Body)
        {
            CaptureScope = nf.Scope,
            ParamPattern = lam.Param.Pattern,
            ParamAttrs = lam.Param.Attrs,
        });
    }

    private static ObjectVal AsClass(RuntimeValue v, string what)
        => v as ObjectVal is { IsClass: true } cls
            ? cls
            : throw new RuntimeException(Messages.T("runtime.class.type_annotation_not_type", what, v.Type), ErrorKind.Type);

    private void StepVarDef(NodeFrame nf, VarDefinition v)
    {

        if (nf.Count == 0)
        {
            PushChild(nf, v.Value);
            return;
        }

        var isBy = v.Attrs?.Contains(Attr.By) ?? false;

        var val = nf.Result(0);

        var vr = v.Preset
            ? nf.Scope.DefineOrReplace(v.Name, val)
            : nf.Scope.Define(v.Name, val, v);
        if (v.Attrs != null)
            foreach (var a in v.Attrs)
                vr.SetAttr(a);

        if (v.Named && val is ObjectVal named)
        {
            named.Name = v.Name;
        }

        Return(nf, VoidVal.Instance);
    }

    private void StepSlot(NodeFrame nf, SlotExpr slot)
    {

        if (slot.Path is IdentifierExpr id)
        {
            var v = nf.Scope.LookupVar(id.Name) ?? throw new RuntimeException(Messages.T("runtime.scope.undefined_variable", id.Name), ErrorKind.Name);
            CheckSlot(v, id.Name);
            Return(nf, v.Value);
            return;
        }

        var ma = (MemberAccess)slot.Path;
        if (nf.Count == 0)
        {
            PushChild(nf, ma.Object);
            return;
        }

        var target = nf.Result(0);
        if (target is not ObjectVal obj)
            throw new RuntimeException(Messages.T("runtime.eval.by_needs_property", Messages.T("runtime.eval.by_read"), target.Type), ErrorKind.Type);

        var field = obj.Scope.LookupField(ma.Member)
                    ?? BuiltinClasses.TraitSlot(this, obj, ma.Member)?.Slot
                    ?? throw new RuntimeException(Messages.T("runtime.member.no_field", ma.Member), ErrorKind.Attribute);
        BoxedValue.GateRead(field, ma.Member, this);
        if (!CheckFieldAccess(field, obj)) throw BoxedValue.AccessDenied(field, ma.Member);
        CheckSlot(field, ma.Member);
        Return(nf, field.Value);
    }

    private static void CheckSlot(Variable v, string name)
    {
        if (!v.HasAttr(Attr.By))
            throw new RuntimeException(Messages.T("runtime.eval.by_target_not_property", name), ErrorKind.Type);
    }

    private static Variable DefineSlot(Scope scope, string name, RuntimeValue value)
    {
        var v = scope.DefineOrReplace(name, value);
        v.SetAttr(Attr.By);
        return v;
    }

    private void StepSlotAssign(NodeFrame nf, SlotAssign sa)
    {

        if (sa.Path is IdentifierExpr id) StepSlotAssignVar(nf, sa, id);
        else StepSlotAssignMember(nf, sa, (MemberAccess)sa.Path);
    }

    private void StepSlotAssignVar(NodeFrame nf, SlotAssign sa, IdentifierExpr id)
    {

        if (nf.Count == 0)
        {
            PushChild(nf, sa.Value);
            return;
        }

        var val = nf.Result(0);
        var v = nf.Scope.LookupVar(id.Name);

        if (sa.Define && v != null && !nf.Scope.Contains(id.Name)) v = null;
        if (v == null)
        {
            if (!sa.Define) throw new RuntimeException(Messages.T("runtime.scope.undefined_variable", id.Name), ErrorKind.Name);
            DefineSlot(nf.Scope, id.Name, val);
            Return(nf, val);
            return;
        }

        if (v.HasAttr(Attr.Core) && !IsUnsafe)
            throw new RuntimeException(Messages.T("runtime.member.core_field_requires_unsafe", id.Name), ErrorKind.Access);
        CheckSlot(v, id.Name);
        v.ReplaceSlot(val);
        Return(nf, val);
    }

    private void StepSlotAssignMember(NodeFrame nf, SlotAssign sa, MemberAccess ma)
    {

        if (nf.Count == 0)
        {
            PushChild(nf, ma.Object);
            return;
        }

        if (nf.Count == 1)
        {
            PushChild(nf, sa.Value);
            return;
        }

        var target = nf.Result(0);
        if (target is not ObjectVal obj)
            throw new RuntimeException(Messages.T("runtime.eval.by_needs_property", Messages.T("runtime.eval.by_write"), target.Type), ErrorKind.Type);
        var val2 = nf.Result(1);
        if (sa.Define)
        {

            DefineSlot(obj.Scope, ma.Member, val2);
            Return(nf, val2);
            return;
        }

        var field = obj.Scope.OwnField(ma.Member)
                    ?? BuiltinClasses.TraitSlot(this, obj, ma.Member)?.Slot;

        if (field == null && BuiltinClasses.ClassBySlot(obj, ma.Member) is { } clsSlot)
        {
            CheckMemberAccess(clsSlot, obj, ma.Member);
            clsSlot.CheckWritable();
            DefineSlot(obj.Scope, ma.Member, val2);
            Return(nf, val2);
            return;
        }

        if (field == null) throw new RuntimeException(Messages.T("runtime.member.no_field", ma.Member), ErrorKind.Attribute);
        CheckMemberAccess(field, obj, ma.Member);
        CheckSlot(field, ma.Member);
        field.ReplaceSlot(val2);
        Return(nf, val2);
    }

    private void StepAssign(NodeFrame nf, string name, Expression value)
    {
        if (nf.Count == 0)
        {
            PushChild(nf, value);
            return;
        }

        var val = nf.Result(0);
        var field = nf.Scope.LookupVar(name, out var owner);
        if (field != null)
        {
            if (owner is null && (field.HasAttr(Attr.Private) || field.HasAttr(Attr.Protected))
                && nf.Scope.TryLookup(ObjectVal.ThisMember)?.Value is ObjectVal self
                && ReferenceEquals(self.Scope.LookupField(name), field))
                owner = self;
            if (owner is not null && !CheckFieldAccess(field, owner))
                throw new RuntimeException(Messages.T(field.HasAttr(Attr.Private)
                    ? "runtime.member.field_private"
                    : "runtime.member.field_protected", name), ErrorKind.Access);
            if (field.HasAttr(Attr.Core) && !IsUnsafe)
                throw new RuntimeException(Messages.T("runtime.member.core_field_requires_unsafe", name), ErrorKind.Access);

            WriteVariable(nf, field, val, owner is null ? null : BuiltinClasses.BindProperty(field.Value, owner));
            return;
        }

        nf.Scope.Assign(name, val);
        Return(nf, val);
    }

    private void WriteVariable(NodeFrame nf, Variable field, RuntimeValue val, RuntimeValue? prop = null)
    {

        if (field.HasAttr(Attr.By))
        {

            field.CheckWritable();
            PushCallReturn(nf.Parent!, PropertySetter(prop ?? field.Value, field.Name), val, val);
            return;
        }

        field.Assign(val);
        Return(nf, val);
    }

}
