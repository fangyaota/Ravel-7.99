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
                    PushTemplate(sink, cf.Template, cf.Args.Add(arg));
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

                _top = BlockFrame(lam.Chunk, lam.Entry, lam.End, sink, lamScope);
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
                _top = BlockFrame(blk.Chunk, blk.Entry, blk.End, sink, callScope ?? blk.CaptureScope);
                break;

            case ClassVal cv:
                CallClassInto(sink, cv, arg);
                break;
            case ComposeVal comp:
                PushTemplate(sink, ControlTemplates.Compose,
                    RList<RuntimeValue>.Empty.Add(comp.Original).Add(comp.Block).Add(arg).Add(new BoolVal(comp.IsPrepend)));
                break;
            case BoundTraitOp bto:

                PushTemplate(sink, ControlTemplates.TraitOp,
                    RList<RuntimeValue>.Empty.Add(bto.Self).Add(arg).Add(new StringVal(bto.OpName)));
                break;

            case BoundTraitQuery q:
                _top = sink.WithResult(q.Kind == TraitQueryKind.Implements
                    ? BuiltinClasses.Implements(this, q.Self)
                    : BuiltinClasses.Implementors(this, q.Self));
                break;
            case PartialCtor pc:
                PushTemplate(sink, ControlTemplates.CtorApply, RList<RuntimeValue>.Empty.Add(pc.Partial).Add(arg).Add(pc.Target));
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

                _top = BlockFrame(chosen.Chunk, chosen.Entry, chosen.End, sink, chosen.CaptureScope);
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
            _top = sink.WithResult(new ControlFunction(ControlTemplates.Ravel, 2, RList<RuntimeValue>.Empty.Add(arg)));
            return;
        }

        if (t.ClassBody == null)
            throw new RuntimeException(Messages.T("runtime.call.not_a_constructor", t.DisplayName), ErrorKind.Type);
        PushTemplate(sink, ControlTemplates.ClassInit, RList<RuntimeValue>.Empty.Add(t).Add(arg));
    }

    private void PushTemplate(Frame sink, ControlTemplate template, RList<RuntimeValue> args)
    {
        _top = new CodeFrame(template.Chunk)
        {
            Parent = sink,
            Scope = sink.Scope,
            ControlArgs = args,
        };
    }

    private void PushCallReturn(Frame parent, FunctionVal fn, RuntimeValue arg, RuntimeValue result)
    {
        var args = RList<RuntimeValue>.Empty.Add(fn).Add(arg).Add(result);
        PushTemplate(parent, ControlTemplates.CallReturn, args);
    }
}
