namespace Ravel.Runtime;

public partial class Interpreter
{

    private void Reject(Frame sink, Scope? scope, string message)
    {

        if (scope?.OwnField("reject")?.Value is FunctionVal fn)
        {
            CallInto(sink, fn, BuiltinClasses.NewException(message, ErrorKind.Type));
            return;
        }

        throw new TypeMismatchException(message);
    }

    private void CallInto(Frame sink, RuntimeValue fn, RuntimeValue arg, Scope? callScope = null)
    {
        switch (fn)
        {
            case ControlFunction cf:

                if (cf.Declared is { } decls && cf.Args.Count < decls.Count
                    && decls[cf.Args.Count] is { } d && !Accepts(arg, d.Type))
                {
                    Reject(sink, null, Messages.T("runtime.call.param_type_mismatch", d.Name, d.Type, arg.Type));
                    return;
                }

                if (cf.IsFinalAfter(1))
                    PushControl(sink, cf.Kind, cf.Args.Add(arg));
                else
                    _top = sink.WithResult(cf.Accumulate(arg));
                break;
            case LambdaVal lam:

                var lamScope = callScope ?? lam.CaptureScope.Push();
                lamScope.Define("self", lam);
                var paramVar = lamScope.Define(lam.ParamName, arg);

                if (lam.ParamAttrs != null)
                    foreach (var a in lam.ParamAttrs)
                        paramVar.SetAttr(a);

                if (lam.ParamAttrs is null
                    || !lam.ParamAttrs.Any(a => a is Attr.Public or Attr.Private or Attr.Protected))
                    paramVar.SetAttr(Attr.Private);

                _top = new BlockExecFrame(lam.Block) { Parent = sink, Scope = lamScope };
                break;
            case NativeClosure nc:
            {

                if (!Accepts(arg, nc.ParamType))
                {
                    Reject(sink, null, Messages.T("runtime.call.param_type_mismatch", nc.ParamName, nc.ParamType, arg.Type));
                    return;
                }
                var ncScope = _top.Scope.Push();
                ncScope.Define("self", nc);
                ncScope.Define(nc.ParamName, arg);
                _top = sink.WithResult(nc.Fn(ncScope, arg));
                break;
            }

            case BlockVal blk:
                _top = new BlockExecFrame(blk.Block) { Parent = sink, Scope = callScope ?? blk.CaptureScope };
                break;

            case ClassVal cv:
                CallClassInto(sink, cv, arg);
                break;
            case ComposeVal comp:
                PushControl(sink, ControlKind.Compose,
                    RList<RuntimeValue>.Empty.Add(comp.Original).Add(comp.Block).Add(arg).Add(new BoolVal(comp.IsPrepend)));
                break;
            case BoundTraitOp bto:

                PushControl(sink, ControlKind.TraitOp,
                    RList<RuntimeValue>.Empty.Add(bto.Self).Add(arg).Add(new StringVal(bto.OpName)),
                    callSite: false);
                break;

            case BoundTraitQuery q:
                _top = sink.WithResult(q.Kind == TraitQueryKind.Implements
                    ? BuiltinClasses.Implements(this, q.Self)
                    : BuiltinClasses.Implementors(this, q.Self));
                break;
            case PartialCtor pc:
                PushControl(sink, ControlKind.CtorApply, RList<RuntimeValue>.Empty.Add(pc.Partial).Add(arg).Add(pc.Target));
                break;
            case ContinuationVal k:

                if (k.Jump is not null)
                {
                    CallInto(sink, k.Jump, arg);
                    break;
                }

                if (k.Captured is null)
                    throw new RuntimeException(Messages.T("runtime.call.default_continuation_not_callable"), ErrorKind.Value);

                RestoreLoadingIfNeeded(k.Loading);
                _handed = null;
                _top = Clone(k.Captured).WithResult(arg);
                break;
            case BoolVal bv:

                if (arg is not BlockVal thenBlock) throw new RuntimeException(Messages.T("runtime.call.wrong_block_count", arg.Type), ErrorKind.Argument);
                _top = sink.WithResult(new PartialBool(bv.Value, thenBlock));
                break;
            case PartialBool pb:
                if (arg is not BlockVal elseBlock) throw new RuntimeException(Messages.T("runtime.call.wrong_block_count", arg.Type), ErrorKind.Argument);
                var chosen = pb.Value ? pb.Then : elseBlock;

                _top = new BlockExecFrame(chosen.Block) { Parent = sink, Scope = chosen.CaptureScope };
                break;

            case FunctionVal fv:
                _top = sink.WithResult(fv.Body(arg));
                break;

            default:
                throw new RuntimeException(Messages.T("runtime.call.not_a_function", fn), ErrorKind.Type);
        }
    }

    private void CallClassInto(Frame sink, ClassVal t, RuntimeValue arg)
    {
        if (ReferenceEquals(t, BuiltinClasses.Ravel))
        {
            _top = sink.WithResult(new ControlFunction(ControlKind.Ravel, 2, RList<RuntimeValue>.Empty.Add(arg)));
            return;
        }

        if (t.ClassBody == null)
            throw new RuntimeException(Messages.T("runtime.call.not_a_constructor", t.DisplayName), ErrorKind.Type);
        PushControl(sink, ControlKind.ClassInit, RList<RuntimeValue>.Empty.Add(t).Add(arg));
    }

    private void PushControl(Frame sink, ControlKind kind, RList<RuntimeValue> args,
                             RuntimeValue? state = null, bool callSite = true)
    {
        _top = new ControlFrame(kind, args, state ?? VoidVal.Instance)
        {
            Parent = sink,
            Scope = sink.Scope,
            CallSite = callSite ? (_top as NodeFrame)?.Node : null,
        };
    }

    private void PushCallAssign(NodeFrame nf, FunctionVal bound, RuntimeValue arg, string target)
    {
        var args = RList<RuntimeValue>.Empty.Add(bound).Add(arg).Add(new StringVal(target));
        _top = new ControlFrame(ControlKind.CallAssign, args, VoidVal.Instance) { Parent = nf.Parent, Scope = nf.Scope };
    }

    private void PushCallReturn(Frame parent, FunctionVal fn, RuntimeValue arg, RuntimeValue result)
    {
        var args = RList<RuntimeValue>.Empty.Add(fn).Add(arg).Add(result);
        _top = new ControlFrame(ControlKind.CallReturn, args, VoidVal.Instance) { Parent = parent, Scope = parent.Scope };
    }
}
