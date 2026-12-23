namespace Ravel.Runtime;

public partial class Interpreter
{
    private static RuntimeValue Pop(CodeFrame cf)
    {
        var v = cf.Stack[^1];
        cf.Stack.RemoveAt(cf.Stack.Count - 1);
        return v;
    }

    private void StepCode(CodeFrame cf)
    {
        var chunk = cf.Chunk;
        while (true)
        {
            if (cf.Ip >= cf.End)
            {
                var v = cf.Stack.Count > 0 ? cf.Stack[^1] : VoidVal.Instance;
                Return(cf, v);
                return;
            }

            if (_traceHook is { } trace && _traceSuppress == 0 && chunk.Source is { } source)
            {
                var traceLine = chunk.Lines[cf.Ip];
                var traceScope = cf.Scope;
                if (traceLine > 0
                    && (traceLine != traceScope.LastTraceLine || source != traceScope.LastTraceSource))
                {
                    traceScope.LastTraceLine = traceLine;
                    traceScope.LastTraceSource = source;
                    cf.Line = traceLine;
                    cf.Column = chunk.Cols[cf.Ip];
                    StartTrace(trace, cf, source, traceLine, cf.Column);
                    return;
                }
            }

            var ip = cf.Ip++;
            var ins = chunk.Code[ip];
            cf.Line = chunk.Lines[ip];
            cf.Column = chunk.Cols[ip];
            switch (ins.Op)
            {
                case BcOp.LdCst:
                    cf.Stack.Add(chunk.Consts[ins.A]);
                    break;

                case BcOp.Load:
                {
                    var name = chunk.Names[ins.A];
                    var resumed = cf.ImportResumed;
                    cf.ImportResumed = false;

                    var v = cf.Scope.LookupVar(name, out var owner);
                    if (v == null)
                    {
                        if (!resumed && cf.Scope.AutoImportEnabled && TryAutoImportCode(cf, ip, name)) return;
                        throw new RuntimeException(Messages.T("runtime.scope.undefined_variable", name), ErrorKind.Name);
                    }

                    BoxedValue.GateRead(v, name, this);
                    if (owner is null && (v.HasAttr(Attr.Private) || v.HasAttr(Attr.Protected))
                        && cf.Scope.TryLookup(ObjectVal.ThisMember)?.Value is ObjectVal self
                        && ReferenceEquals(self.Scope.LookupField(name), v))
                        owner = self;
                    if (owner is not null && !CheckFieldAccess(v, owner)) throw BoxedValue.AccessDenied(v, name);
                    if (v.HasAttr(Attr.By))
                    {
                        var prop = owner is null ? v.Value : BuiltinClasses.BindProperty(v.Value, owner);
                        CallInto(cf, PropertyGetter(prop, name), VoidVal.Instance);
                        return;
                    }

                    cf.Stack.Add(v.Value);
                    break;
                }

                case BcOp.Define:
                {
                    var name = chunk.Names[ins.A];
                    var val = Pop(cf);

                    var vr = (ins.B & DefineFlags.Preset) != 0
                        ? cf.Scope.DefineOrReplace(name, val)
                        : cf.Scope.Define(name, val, new DefineSite(chunk, ip));
                    foreach (var (bit, attr) in DefineFlags.Attrs)
                        if ((ins.B & bit) != 0) vr.SetAttr(attr);

                    if ((ins.B & DefineFlags.Named) != 0 && val is ObjectVal named)
                        named.Name = name;

                    cf.Stack.Add(VoidVal.Instance);
                    break;
                }

                case BcOp.Assign:
                {
                    var name = chunk.Names[ins.A];
                    var val = Pop(cf);
                    var field = cf.Scope.LookupVar(name, out var owner);
                    if (field != null)
                    {
                        if (owner is null && (field.HasAttr(Attr.Private) || field.HasAttr(Attr.Protected))
                            && cf.Scope.TryLookup(ObjectVal.ThisMember)?.Value is ObjectVal self
                            && ReferenceEquals(self.Scope.LookupField(name), field))
                            owner = self;
                        if (owner is not null && !CheckFieldAccess(field, owner))
                            throw new RuntimeException(Messages.T(field.HasAttr(Attr.Private)
                                ? "runtime.member.field_private"
                                : "runtime.member.field_protected", name), ErrorKind.Access);
                        if (field.HasAttr(Attr.Core) && !IsUnsafe)
                            throw new RuntimeException(Messages.T("runtime.member.core_field_requires_unsafe", name), ErrorKind.Access);

                        RuntimeValue? prop = owner is null ? null : BuiltinClasses.BindProperty(field.Value, owner);
                        if (field.HasAttr(Attr.By))
                        {
                            field.CheckWritable();
                            PushCallReturn(cf, PropertySetter(prop ?? field.Value, field.Name), val, val);
                            return;
                        }

                        field.Assign(val);
                        cf.Stack.Add(val);
                        break;
                    }

                    cf.Scope.Assign(name, val);
                    cf.Stack.Add(val);
                    break;
                }

                case BcOp.GetMbr:
                {
                    var name = chunk.Names[ins.A];
                    var obj = Pop(cf);
                    if (BoxedValue.TryGetByGetter(this, obj, name) is { } getter)
                    {
                        CallInto(cf, getter, VoidVal.Instance);
                        return;
                    }

                    cf.Stack.Add(new BoxedValue(obj, this).GetMember(name).Value);
                    break;
                }

                case BcOp.Call:
                {
                    var arg = Pop(cf);
                    var fn = Pop(cf);
                    CallInto(cf, fn, arg);
                    return;
                }

                case BcOp.CalMbr:
                {
                    var name = chunk.Names[ins.A];
                    var arg = Pop(cf);
                    var obj = Pop(cf);
                    if (obj is BoolVal or not ObjectVal)
                    {
                        var slot = obj.MemberScope.LookupField(name);
                        if (slot?.Value is BuiltinMethodVal direct)
                        {
                            cf.Stack.Add(direct.Invoke(this, obj, arg));
                            break;
                        }
                    }

                    if (BoxedValue.TryGetByGetter(this, obj, name) is { } getter)
                    {
                        PushTemplate(cf, ControlTemplates.MemberCall, RList<RuntimeValue>.Empty.Add(getter).Add(arg));
                        return;
                    }

                    CallInto(cf, new BoxedValue(obj, this).GetMember(name).Value, arg);
                    return;
                }

                case BcOp.AsgnOp:
                {
                    var target = chunk.Names[ins.A];
                    var op = chunk.Names[ins.B];
                    var right = Pop(cf);
                    var left = Pop(cf);
                    (left, right) = PromoteNumbers(left, right, op);
                    var (fn, _) = BindOperator(left, op);
                    if (fn is not BuiltinMethodVal bm)
                    {
                        var args = RList<RuntimeValue>.Empty
                            .Add(BindSelf(fn, left))
                            .Add(right)
                            .Add(new StringVal(target));
                        _top = new CodeFrame(ControlTemplates.CallAssign.Chunk)
                        {
                            Parent = cf,
                            Scope = cf.Scope,
                            ControlArgs = args,
                        };
                        return;
                    }

                    var r = bm.Invoke(this, left, right);
                    cf.Scope.Assign(target, r);
                    cf.Stack.Add(r);
                    break;
                }

                case BcOp.Jmp:
                    cf.Ip += ins.A;
                    break;

                case BcOp.Arg:
                    cf.Stack.Add(cf.ControlArgs!.At(ins.A));
                    break;

                case BcOp.JmpF:
                {
                    var v = Pop(cf);
                    if (v is not BoolVal b)
                        throw new RuntimeException(Messages.T("runtime.call.while_needs_bool", v.Type), ErrorKind.Type);
                    if (!b.Value) cf.Ip += ins.A;
                    break;
                }

                case BcOp.Swap:
                {
                    var top = cf.Stack[^1];
                    cf.Stack[^1] = cf.Stack[^2];
                    cf.Stack[^2] = top;
                    break;
                }

                case BcOp.SetArg:
                {
                    var v = Pop(cf);
                    cf.Scope.Assign(((StringVal)cf.ControlArgs!.At(ins.A)).Value, v);
                    cf.Stack.Add(v);
                    break;
                }

                case BcOp.HalfCt:
                {
                    var ret = Pop(cf);
                    var target = (ObjectVal)cf.ControlArgs!.At(ins.A);
                    cf.Stack.Add(HalfCtor(target, ret));
                    break;
                }

                case BcOp.With: OpWith(cf, ip); break;
                case BcOp.Ravel: OpRavel(cf, ip); break;
                case BcOp.Using: OpUsing(cf, ip); break;
                case BcOp.Import: OpImport(cf, ip); break;
                case BcOp.Eval: OpEval(cf, ip); break;
                case BcOp.EvalScope: OpEvalScope(cf, ip); break;
                case BcOp.New: OpNew(cf, ip); break;
                case BcOp.Impl: OpImpl(cf, ip); break;
                case BcOp.Seq: OpSeq(cf, ip); break;
                case BcOp.Comps: OpCompose(cf, ip); break;
                case BcOp.Trait: OpTrait(cf, ip); break;
                case BcOp.CallCC: OpCallCC(cf, ip); break;
                case BcOp.Export: OpExport(cf, ip); break;
                case BcOp.RunBc: OpRunBc(cf, ip); break;

                case BcOp.Pop:
                    cf.Stack.RemoveAt(cf.Stack.Count - 1);
                    break;

                case BcOp.MkList:
                {
                    var vals = new RuntimeValue[ins.A];
                    for (int i = vals.Length - 1; i >= 0; i--) vals[i] = Pop(cf);
                    cf.Stack.Add(new ListVal([.. vals]));
                    break;
                }

                case BcOp.MkSet:
                {
                    var vals = new RuntimeValue[ins.A];
                    for (int i = vals.Length - 1; i >= 0; i--) vals[i] = Pop(cf);
                    cf.Stack.Add(new SetVal(new HashSet<RuntimeValue>(vals)));
                    break;
                }

                case BcOp.MkDict:
                {
                    var entries = ins.A;
                    var vals = new RuntimeValue[entries * 2];
                    for (int i = vals.Length - 1; i >= 0; i--) vals[i] = Pop(cf);
                    var dict = new Dictionary<RuntimeValue, RuntimeValue>();
                    for (int i = 0; i < entries; i++) dict[vals[2 * i]] = vals[2 * i + 1];
                    cf.Stack.Add(new DictVal(dict));
                    break;
                }

                case BcOp.MkRng:
                {
                    RuntimeValue hi = (ins.A & BcRangeFlags.HasHi) != 0 ? Pop(cf) : PositiveInfinity;
                    RuntimeValue lo = (ins.A & BcRangeFlags.HasLo) != 0 ? Pop(cf) : NegativeInfinity;
                    if (!BuiltinClasses.TryAsDouble(lo, out _) || !BuiltinClasses.TryAsDouble(hi, out _))
                        throw new RuntimeException(
                            Messages.T("runtime.range.endpoint_needs_number", !BuiltinClasses.TryAsDouble(lo, out _) ? lo : hi), ErrorKind.Type);
                    cf.Stack.Add(new RangeVal(lo, hi, (ins.A & BcRangeFlags.StartClosed) != 0, (ins.A & BcRangeFlags.EndClosed) != 0));
                    break;
                }

                case BcOp.DefLam:
                {
                    List<string>? attrs = null;
                    foreach (var (bit, attr) in DefineFlags.Attrs)
                        if ((ins.B & bit) != 0) (attrs ??= []).Add(attr);
                    cf.Pending = new PendingLambda(chunk.Names[ins.A], attrs);
                    break;
                }

                case BcOp.MkBlk:
                {
                    var entry = ip + 1 + ins.A;
                    var end = ip + 1 + ins.B;
                    if (cf.Pending is { } lam)
                    {
                        cf.Pending = null;
                        var pt = AsClass(Pop(cf), lam.ParamName);
                        cf.Stack.Add(new LambdaVal(lam.ParamName, pt, chunk, entry, end)
                        {
                            CaptureScope = cf.Scope,
                            ParamAttrs = lam.ParamAttrs,
                        });
                    }
                    else
                    {
                        cf.Stack.Add(new BlockVal(chunk, entry, end, cf.Scope));
                    }
                    break;
                }

                case BcOp.SetAut:
                    if (Pop(cf) is BoolVal flag) cf.Scope.AutoImportHere = flag.Value;
                    cf.Stack.Add(VoidVal.Instance);
                    break;

                case BcOp.WarnFn:
                    if (cf.Stack.Count > 0)
                        WarnForgotAt(chunk.Source, chunk.Lines[ip], chunk.Cols[ip], cf.Stack[^1]);
                    break;

                case BcOp.MkCode:
                {
                    cf.Stack.Add(new ByteCodesVal(chunk, ip + 1 + ins.A, ip + 1 + ins.B));
                    break;
                }

                case BcOp.Reject:
                    throw new RuntimeException(chunk.Names[ins.A]);

                case BcOp.GetSlV:
                {
                    var name = chunk.Names[ins.A];
                    var v = cf.Scope.LookupVar(name)
                            ?? throw new RuntimeException(Messages.T("runtime.scope.undefined_variable", name), ErrorKind.Name);
                    CheckSlot(v, name);
                    cf.Stack.Add(v.Value);
                    break;
                }

                case BcOp.GetSlM:
                {
                    var name = chunk.Names[ins.A];
                    var target = Pop(cf);
                    if (!target.HasOwnMembers)
                        throw new RuntimeException(Messages.T("runtime.eval.by_needs_property", Messages.T("runtime.eval.by_read"), target.Type), ErrorKind.Type);
                    var field = target.MemberScope.LookupField(name)
                                ?? BuiltinClasses.TraitSlot(this, target, name)?.Slot
                                ?? throw new RuntimeException(Messages.T("runtime.member.no_field", name), ErrorKind.Attribute);
                    BoxedValue.GateRead(field, name, this);
                    if (!CheckFieldAccess(field, target)) throw BoxedValue.AccessDenied(field, name);
                    CheckSlot(field, name);
                    cf.Stack.Add(field.Value);
                    break;
                }

                case BcOp.SetSlV:
                {
                    var name = chunk.Names[ins.A];
                    var define = ins.B != 0;
                    var val = Pop(cf);
                    var v = cf.Scope.LookupVar(name);
                    if (define && v != null && !cf.Scope.Contains(name)) v = null;
                    if (v == null)
                    {
                        if (!define)
                            throw new RuntimeException(Messages.T("runtime.scope.undefined_variable", name), ErrorKind.Name);
                        DefineSlot(cf.Scope, name, val);
                        cf.Stack.Add(val);
                        break;
                    }

                    if (v.HasAttr(Attr.Core) && !IsUnsafe)
                        throw new RuntimeException(Messages.T("runtime.member.core_field_requires_unsafe", name), ErrorKind.Access);
                    CheckSlot(v, name);
                    v.ReplaceSlot(val);
                    cf.Stack.Add(val);
                    break;
                }

                case BcOp.SetSlM:
                {
                    var name = chunk.Names[ins.A];
                    var define = ins.B != 0;
                    var val = Pop(cf);
                    var target = Pop(cf);
                    if (!target.HasOwnMembers)
                        throw new RuntimeException(Messages.T("runtime.eval.by_needs_property", Messages.T("runtime.eval.by_write"), target.Type), ErrorKind.Type);
                    if (define)
                    {
                        DefineSlot(target.MemberScope, name, val);
                        cf.Stack.Add(val);
                        break;
                    }

                    var field = target.MemberScope.OwnField(name)
                                ?? BuiltinClasses.TraitSlot(this, target, name)?.Slot;
                    if (field == null && BuiltinClasses.ClassBySlot(target, name) is { } clsSlot)
                    {
                        CheckMemberAccess(clsSlot, target, name);
                        clsSlot.CheckWritable();
                        DefineSlot(target.MemberScope, name, val);
                        cf.Stack.Add(val);
                        break;
                    }

                    if (field == null)
                        throw new RuntimeException(Messages.T("runtime.member.no_field", name), ErrorKind.Attribute);
                    CheckMemberAccess(field, target, name);
                    CheckSlot(field, name);
                    field.ReplaceSlot(val);
                    cf.Stack.Add(val);
                    break;
                }

                case BcOp.ChkMbr:
                {
                    var member = chunk.Names[ins.A];
                    var isDefine = ins.B != 0;
                    var obj = cf.Stack[^1];
                    if (!obj.HasOwnMembers)
                        throw new RuntimeException(Messages.T("runtime.member.value_type_has_no_members", obj.Type, member), ErrorKind.Type);
                    var ownF = obj.MemberScope.LookupField(member) ?? BuiltinClasses.ClassBySlot(obj, member);
                    var field = ownF ?? (ownF == null ? BuiltinClasses.TraitSlot(this, obj, member, allowPlain: true)?.Slot : null);
                    if (field == null)
                    {
                        if (!isDefine)
                            throw new RuntimeException(Messages.T("runtime.member.no_field", member), ErrorKind.Attribute);
                    }
                    else
                    {
                        CheckMemberAccess(field, obj, member);
                    }

                    break;
                }

                case BcOp.SetMbr:
                {
                    var member = chunk.Names[ins.A];
                    var isDefine = ins.B != 0;
                    var rv = Pop(cf);
                    var obj2 = Pop(cf);
                    if (isDefine)
                    {
                        obj2.MemberScope.DefineOrReplace(member, rv);
                        cf.Stack.Add(rv);
                        break;
                    }

                    var own2 = obj2.MemberScope.LookupField(member) ?? BuiltinClasses.ClassBySlot(obj2, member);
                    var hit2 = own2 == null ? BuiltinClasses.TraitSlot(this, obj2, member, allowPlain: true) : null;
                    var field2 = own2 ?? hit2?.Slot
                                 ?? throw new RuntimeException(Messages.T("runtime.member.no_field", member), ErrorKind.Attribute);
                    var prop = PropOf(field2, hit2, obj2);
                    if (field2.HasAttr(Attr.By))
                    {
                        field2.CheckWritable();
                        PushCallReturn(cf, PropertySetter(prop, field2.Name), rv, rv);
                        return;
                    }

                    field2.Assign(rv);
                    cf.Stack.Add(rv);
                    break;
                }

                case BcOp.BegMbr:
                {
                    var member = chunk.Names[ins.A];
                    var op = chunk.Names[ins.B];
                    var right = Pop(cf);
                    var obj = Pop(cf);
                    if (!obj.HasOwnMembers)
                        throw new RuntimeException(Messages.T("runtime.eval.compound_assignment_no_own_members", obj.Type), ErrorKind.Type);
                    var own = obj.MemberScope.LookupField(member) ?? BuiltinClasses.ClassBySlot(obj, member);
                    var hit = own == null ? BuiltinClasses.TraitSlot(this, obj, member, allowPlain: true) : null;
                    var field = own ?? hit?.Slot
                                ?? throw new RuntimeException(Messages.T("runtime.member.no_field", member), ErrorKind.Attribute);
                    CheckMemberAccess(field, obj, member);

                    if (field.HasAttr(Attr.By))
                    {
                        var prop = PropOf(field, hit, obj);
                        cf.MemberState = new MemberCompoundState
                        {
                            Obj = obj, Right = right, Member = member, Op = op, By = true, Field = field, Prop = prop,
                        };
                        CallInto(cf, PropertyGetter(prop, member), VoidVal.Instance);
                        return;
                    }

                    var (pv, pr) = PromoteNumbers(field.Value, right, op);
                    var (fn, _) = BindOperator(pv, op);
                    if (fn is BuiltinMethodVal bm)
                    {
                        var r = bm.Invoke(this, pv, pr);
                        field.Assign(r);
                        cf.Stack.Add(r);
                        break;
                    }

                    cf.MemberState = new MemberCompoundState
                    {
                        Obj = obj, Right = right, Member = member, Op = op, Field = field,
                    };
                    CallInto(cf, BindSelf(fn, field.Value), right);
                    return;
                }

                case BcOp.ResMbr:
                {
                    var st = cf.MemberState;
                    if (st == null) break;
                    if (st.By)
                    {
                        if (st.Stage == 0)
                        {
                            var cur = Pop(cf);
                            var (fn, _) = BindOperator(cur, st.Op);
                            st.NewValue = cur;
                            st.Stage = 1;
                            CallInto(cf, BindSelf(fn, cur), st.Right);
                            return;
                        }

                        if (st.Stage == 1)
                        {
                            var newVal = Pop(cf);
                            st.NewValue = newVal;
                            st.Stage = 2;
                            st.Field!.CheckWritable();
                            CallInto(cf, PropertySetter(st.Prop!, st.Member), newVal);
                            return;
                        }

                        Pop(cf);
                        cf.Stack.Add(st.NewValue!);
                        cf.MemberState = null;
                        break;
                    }

                    var final = Pop(cf);
                    st.Field!.Assign(final);
                    cf.Stack.Add(final);
                    cf.MemberState = null;
                    break;
                }

                default:
                    throw new InvalidOperationException("未知的字节码指令：" + ins.Op);
            }

            if (!ReferenceEquals(_top, cf)) return;
        }
    }

    private bool TryAutoImportCode(CodeFrame cf, int ip, string name)
    {
        var lib = FindLibrary(name, out var exported);
        if (lib == null) return false;

        cf.ImportIp = ip;

        var moduleList = new ListVal(lib.Modules.Select(m => (RuntimeValue)new StringVal(m)).ToList());
        _top = new CodeFrame(ControlTemplates.AutoImport.Chunk)
        {
            Parent = cf,
            Scope = cf.Scope,
            ControlArgs = RList<RuntimeValue>.Empty.Add(new StringVal(lib.Path)).Add(moduleList).Add(BoolVal.Of(exported)),
        };
        return true;
    }
}
