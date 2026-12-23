namespace Ravel.Runtime;

public partial class Interpreter
{
    internal sealed record LoadingState(string Full, int Depth, ListVal? Modules, bool Exported);

    internal sealed record RavelControlState(ModuleVal Module);

    private sealed record WithState(RuntimeValue Obj);

    private sealed record ClassState(ObjectVal Inst, ClassVal Type, RuntimeValue Arg, List<BodyStep> Bodies, int Next, bool InitStarted);

    private sealed record ImplState(ObjectVal Impl, ObjectVal Target);

    private sealed record SeqState(SeqMode Mode, string Label, List<RuntimeValue> Elems, RuntimeValue Acc, FunctionVal Fn, int Done, int Stage);

    private sealed record ComposeState(Scope? Scope, RuntimeValue Original, FunctionVal Block, RuntimeValue Arg, bool IsPrepend, int Stage, RuntimeValue? First);

    private sealed record TraitState(RuntimeValue Arg, int Stage);

    private static readonly object ControlMarker = new();

    private static readonly BcChunk EmptyChunk = new()
    {
        Code = [],
        Lines = [],
        Cols = [],
        Consts = [],
        Names = [],
        RootEnd = 0,
    };

    private static T Typed<T>(RuntimeValue v, string owner, int i) where T : RuntimeValue
        => v as T ?? throw new RuntimeException(
            Messages.T("runtime.what.param_needs", owner, i + 1, BuiltinClasses.TypeName(typeof(T)), v.Type), ErrorKind.Type);

    private static RuntimeValue[] OpArgs(CodeFrame cf, int argc)
    {
        var args = new RuntimeValue[argc];
        if (cf.ControlArgs != null)
        {
            for (var i = 0; i < argc; i++) args[i] = cf.ControlArgs.At(i);
            return args;
        }

        for (var i = argc - 1; i >= 0; i--)
        {
            args[i] = cf.Stack[^1];
            cf.Stack.RemoveAt(cf.Stack.Count - 1);
        }

        return args;
    }

    private static RuntimeValue PopResult(CodeFrame cf)
    {
        var v = cf.Stack[^1];
        cf.Stack.RemoveAt(cf.Stack.Count - 1);
        return v;
    }

    private static CodeFrame CallSink(Frame parent, Scope scope)
        => new(EmptyChunk) { Parent = parent, Scope = scope };

    private void OpWith(CodeFrame cf, int ip)
    {
        if (cf.ControlData is WithState state)
        {
            PopResult(cf);
            cf.Stack.Add(state.Obj);
            cf.ControlData = null;
            return;
        }

        var args = OpArgs(cf, 2);
        var obj = args[0];
        var body = Typed<BlockVal>(args[1], "with", 1);
        var bodyScope = BuiltinClasses.HasOwnTable(obj)
            ? new BodyScope(body.CaptureScope, ((ObjectVal)obj).Scope)
            : body.CaptureScope.Push();
        cf.ControlData = new WithState(obj);
        cf.Ip = ip;
        _top = BlockFrame(body.Chunk, body.Entry, body.End, cf, bodyScope);
    }

    private void OpRavel(CodeFrame cf, int ip)
    {
        if (cf.ControlData is RavelControlState state)
        {
            PopResult(cf);
            cf.Stack.Add(state.Module);
            cf.ControlData = null;
            return;
        }

        var args = OpArgs(cf, 2);
        var name = Typed<StringVal>(args[0], "Ravel", 0);
        var body = Typed<BlockVal>(args[1], "Ravel", 1);
        var made = new RavelControlState(EnterModuleBlock(name.Value, cf.Scope));
        cf.ControlData = made;
        cf.Ip = ip;
        _top = BlockFrame(body.Chunk, body.Entry, body.End, cf, made.Module.Scope);
    }

    private void OpRunBc(CodeFrame cf, int ip)
    {
        if (cf.ControlData is not null)
        {
            cf.ControlData = null;
            return;
        }

        var bc = Typed<ByteCodesVal>(OpArgs(cf, 1)[0], "Evaluate", 0);
        cf.ControlData = ControlMarker;
        cf.Ip = ip;
        _top = new CodeFrame(bc.Chunk) { Parent = cf, Scope = cf.Scope, Ip = bc.Entry, End = bc.End };
    }

    private void OpCallCC(CodeFrame cf, int ip)
    {
        var fn = OpArgs(cf, 1)[0];
        CallInto(cf, fn, new ContinuationVal(Clone(cf)) { Loading = SnapshotLoading() });
    }

    private void OpExport(CodeFrame cf, int ip)
    {
        var target = OpArgs(cf, 1)[0];
        if (target is ModuleVal module)
        {
            ExportInto(cf.Scope, module);
            cf.Stack.Add(VoidVal.Instance);
            return;
        }

        throw new RuntimeException(
            Messages.T("runtime.builtin.export_needs_module", target.Type), ErrorKind.Argument);
    }

    private void FinishImport(CodeFrame cf, ListVal modules, bool exported)
    {
        if (exported)
        {
            foreach (var m in modules.Elements)
                if (m is StringVal s && _modules.TryGetValue(s.Value, out var mv))
                    ExportInto(cf.Scope, mv);
        }

        cf.Stack.Add(VoidVal.Instance);
    }

    private void ResumeLoading(CodeFrame cf)
    {
        var state = (LoadingState)cf.ControlData!;
        var result = PopResult(cf);
        cf.ControlData = null;
        _loading.Pop();
        var s = state.Full;
        if (!_moduleByPath.ContainsKey(s)
            && _refsByPath.TryGetValue(s, out var refs) && refs.Count > 0)
            GlobalModule().ReferencePaths.AddRange(refs);
        _moduleResults[s] = result;
        if (state.Modules != null)
        {
            FinishImport(cf, state.Modules, state.Exported);
            return;
        }

        cf.Stack.Add(result);
    }

    private void OpImport(CodeFrame cf, int ip)
    {
        if (cf.ControlData is LoadingState)
        {
            ResumeLoading(cf);
            return;
        }

        var args = OpArgs(cf, 3);
        var path = Typed<StringVal>(args[0], "auto-import", 0).Value;
        var modules = Typed<ListVal>(args[1], "auto-import", 1);
        var exported = Typed<BoolVal>(args[2], "auto-import", 2).Value;
        RecordReference(path);
        var chunk = LoadModuleAst(path);
        if (chunk == null)
        {
            FinishImport(cf, modules, exported);
            return;
        }

        var full = ResolveModulePath(path)!;
        _refsByPath.TryAdd(full, []);
        var depth = _loading.Count;
        _loading.Push(full);
        cf.ControlData = new LoadingState(full, depth, modules, exported);
        cf.Ip = ip;
        _top = BlockFrame(chunk, 0, chunk.RootEnd, cf, GlobalScope);
    }

    // 把对象自有成员里公开的名字放进目标作用域；已有的名字不动。
    private static void ExportInto(Scope target, RuntimeValue obj)
    {
        foreach (var kv in obj.MemberScope.Variables)
        {
            var v = kv.Value;
            if (v.HasAttr(Attr.Private)) continue;
            if (target.TryLookup(kv.Key) != null) continue;
            var made = target.DefineOrReplace(kv.Key, v.Value);
            if (v.HasAttr(Attr.Readonly)) made.SetAttr(Attr.Readonly);
        }
    }

    private void OpUsing(CodeFrame cf, int ip)
    {
        if (cf.ControlData is LoadingState)
        {
            ResumeLoading(cf);
            return;
        }

        var path = Typed<StringVal>(OpArgs(cf, 1)[0], "using", 0).Value;
        RecordReference(path);
        var chunk = LoadModuleAst(path);
        var full = ResolveModulePath(path)!;
        if (chunk == null)
        {
            cf.Stack.Add(_moduleResults.TryGetValue(full, out var cached) ? cached : VoidVal.Instance);
            return;
        }

        _refsByPath.TryAdd(full, []);
        var depth = _loading.Count;
        _loading.Push(full);
        cf.ControlData = new LoadingState(full, depth, null, false);
        cf.Ip = ip;
        _top = BlockFrame(chunk, 0, chunk.RootEnd, cf, GlobalScope);
    }

    private void OpEval(CodeFrame cf, int ip)
    {
        if (cf.ControlData is not null)
        {
            cf.ControlData = null;
            return;
        }

        var arg = OpArgs(cf, 1)[0];
        if (arg is ScopeVal target)
        {
            cf.Stack.Add(new ControlFunction(ControlTemplates.EvalScope, 1, RList<RuntimeValue>.Empty.Add(target)));
            return;
        }

        var code = Typed<StringVal>(arg, "eval", 0).Value;
        var block = Parser.ParseBlock(code, "<eval>", Parser.DeclaresMoreControlFlow(code, MoreControlFlow));
        if (WarnForgotCall) ReportCompileWarnings(block.Statements, block.Source);
        cf.ControlData = ControlMarker;
        cf.Ip = ip;
        _top = BlockFrame(block, cf, cf.Scope);
    }

    private void OpEvalScope(CodeFrame cf, int ip)
    {
        if (cf.ControlData is not null)
        {
            cf.ControlData = null;
            return;
        }

        var args = OpArgs(cf, 2);
        var target = Typed<ScopeVal>(args[0], "eval", 0).Inner;
        var code = Typed<StringVal>(args[1], "eval", 1).Value;
        var block = Parser.ParseBlock(code, "<eval>", Parser.DeclaresMoreControlFlow(code, MoreControlFlow));
        if (WarnForgotCall) ReportCompileWarnings(block.Statements, block.Source);
        cf.ControlData = ControlMarker;
        cf.Ip = ip;
        _top = BlockFrame(block, cf, target);
    }

    private static Scope LayerScope(ClassVal type, Scope lexical, Scope instanceScope, ClassVal? owner = null)
        => type.IsAssignableTo(BuiltinClasses.BaseInterface)
            ? instanceScope
            : new BodyScope(lexical, instanceScope, owner);

    private void OpNew(CodeFrame cf, int ip)
    {
        ClassState state;
        if (cf.ControlData is ClassState existing)
        {
            state = existing;
            if (state.InitStarted)
            {
                cf.Stack[^1] = HalfCtor(state.Inst, cf.Stack[^1]);
                cf.ControlData = null;
                return;
            }

            PopResult(cf);
        }
        else
        {
            var args = OpArgs(cf, 2);
            var type = Typed<ClassVal>(args[0], "class", 0);
            var arg = args[1];
            var bodies = BuiltinClasses.CollectBodies(type);
            ObjectVal obj = type.IsAssignableTo(BuiltinClasses.Type)
                ? new ClassVal(type, null)
                : new ObjectVal(type, null);
            var instanceScope = obj.Scope;
            instanceScope.Reparent(type.ClassBody!.CaptureScope);
            instanceScope.Define(ObjectVal.ThisMember, obj);
            state = new ClassState(obj, type, arg, bodies, 0, false);
            cf.ControlData = state;
        }

        if (state.Next < state.Bodies.Count)
        {
            var step = state.Bodies[state.Next];
            state = state with { Next = state.Next + 1 };
            cf.ControlData = state;
            cf.Ip = ip;
            var scope = LayerScope(state.Type, step.Lexical, state.Inst.Scope, step.Owner);
            if (step.Body is BlockVal block)
            {
                _top = BlockFrame(block.Chunk, block.Entry, block.End, cf, scope);
                return;
            }

            CallInto(cf, step.Body, new ScopeVal(scope));
            return;
        }

        var init = state.Inst.Scope.LookupField(ObjectVal.InitMember)?.Value as FunctionVal
                   ?? throw new RuntimeException(Messages.T("runtime.call.type_has_no_constructor", state.Type.DisplayName), ErrorKind.Type);
        state = state with { InitStarted = true };
        cf.ControlData = state;
        cf.Ip = ip;
        var sink = CallSink(cf, state.Inst.Scope);
        _top = sink;
        CallInto(sink, init, state.Arg);
    }

    private static RuntimeValue HalfCtor(ObjectVal target, RuntimeValue returned)
        => returned is FunctionVal rest && rest.IsClosure && returned is not ContinuationVal
            ? new PartialCtor(target, rest)
            : returned;

    private void OpImpl(CodeFrame cf, int ip)
    {
        if (cf.ControlData is ImplState state)
        {
            PopResult(cf);
            BuiltinClasses.FinishImplementation(this, state.Impl, state.Target);
            cf.Stack.Add(state.Impl);
            cf.ControlData = null;
            return;
        }

        var args = OpArgs(cf, 3);
        var impl = Typed<ObjectVal>(args[0], "ImplMake", 0);
        var target = Typed<ObjectVal>(args[1], "ImplMake", 1);
        var body = args[2];
        var trait = impl.Type;

        if (BuiltinClasses.SealedUp(trait))
            throw new RuntimeException(
                Messages.T("runtime.class.sealed", trait.DisplayName), ErrorKind.Access);

        if (trait.Requires is { Count: > 0 } reqs)
            foreach (var rt in reqs)
                if (!BuiltinClasses.HasTrait(this, target, rt))
                    throw new RuntimeException(Messages.T("runtime.class.impl_required", trait.DisplayName, target.DisplayName, rt.DisplayName), ErrorKind.Type);

        if (body is not BlockVal blk)
        {
            BuiltinClasses.FinishImplementation(this, impl, target);
            cf.Stack.Add(impl);
            return;
        }

        impl.Scope.Reparent(blk.CaptureScope);
        cf.ControlData = new ImplState(impl, target);
        cf.Ip = ip;
        _top = BlockFrame(blk.Chunk, blk.Entry, blk.End, cf, impl.Scope);
    }

    private void OpSeq(CodeFrame cf, int ip)
    {
        if (cf.ControlData is SeqState existing)
        {
            var state = existing;
            var got = PopResult(cf);
            if (state.Mode == SeqMode.Fold)
            {
                if (state.Stage == 1)
                {
                    cf.ControlData = state with { Stage = 2 };
                    cf.Ip = ip;
                    CallInto(cf, got, state.Elems[state.Done]);
                    return;
                }

                state = state with { Acc = got, Done = state.Done + 1, Stage = 0 };
                cf.ControlData = state;
                RunSeqLoop(cf, ip, state);
                return;
            }

            var elem = state.Elems[state.Done];
            switch (state.Mode)
            {
                case SeqMode.Each:
                    break;
                case SeqMode.Map:
                    ((ListVal)state.Acc).Elements.Add(got);
                    break;
                case SeqMode.SortBy:
                    ((ListVal)state.Acc).Elements.Add(new ListVal([got, elem]));
                    break;
                case SeqMode.Where:
                    if (Yes(got, state.Label)) ((ListVal)state.Acc).Elements.Add(elem);
                    break;
                case SeqMode.All:
                    if (!Yes(got, state.Label))
                    {
                        FinishSeq(cf, BoolVal.False);
                        return;
                    }

                    break;
                case SeqMode.Any:
                    if (Yes(got, state.Label))
                    {
                        FinishSeq(cf, BoolVal.True);
                        return;
                    }

                    break;
                case SeqMode.Find:
                    if (Yes(got, state.Label))
                    {
                        FinishSeq(cf, elem);
                        return;
                    }

                    break;
            }

            state = state with { Done = state.Done + 1 };
            cf.ControlData = state;
            RunSeqLoop(cf, ip, state);
            return;
        }

        RuntimeValue self;
        SeqMode mode;
        RuntimeValue fnArg;
        RuntimeValue foldAcc = VoidVal.Instance;
        if (cf.ControlArgs != null)
        {
            self = OpArgAt(cf, 0);
            mode = (SeqMode)Typed<IntVal>(OpArgAt(cf, 1), "SeqOp", 1).Value;
            var fnAt = mode == SeqMode.Fold ? 3 : 2;
            fnArg = OpArgAt(cf, fnAt);
            if (mode == SeqMode.Fold) foldAcc = OpArgAt(cf, 2);
        }
        else
        {
            var argc = cf.Chunk.Code[ip].A;
            var args = OpArgs(cf, argc);
            self = args[0];
            mode = (SeqMode)Typed<IntVal>(args[1], "SeqOp", 1).Value;
            if (mode == SeqMode.Fold)
            {
                foldAcc = args[2];
                fnArg = args[3];
            }
            else
            {
                fnArg = args[2];
            }
        }

        var label = SeqMethod.Label(mode);
        var elems = BuiltinClasses.ElementsOf(self, label);
        if (fnArg is not FunctionVal fn)
        {
            if (mode == SeqMode.Any && fnArg is VoidVal)
            {
                cf.Stack.Add(BoolVal.Of(elems.Count > 0));
                return;
            }

            throw new RuntimeException(Messages.T("runtime.call.needs_argument", label, Messages.T("runtime.what.function_argument")), ErrorKind.Argument);
        }

        RuntimeValue acc = mode switch
        {
            SeqMode.Map or SeqMode.Where or SeqMode.SortBy => new ListVal([]),
            SeqMode.All => BoolVal.True,
            SeqMode.Any => BoolVal.False,
            SeqMode.Fold => foldAcc,
            _ => VoidVal.Instance,
        };
        var created = new SeqState(mode, label, elems, acc, fn, 0, 0);
        cf.ControlData = created;
        RunSeqLoop(cf, ip, created);
    }

    private static RuntimeValue OpArgAt(CodeFrame cf, int i)
    {
        if (cf.ControlArgs != null) return cf.ControlArgs.At(i);
        return cf.Stack[^1];
    }

    private void RunSeqLoop(CodeFrame cf, int ip, SeqState state)
    {
        if (state.Done >= state.Elems.Count)
        {
            FinishSeq(cf, SeqResult(state.Mode, state.Acc));
            return;
        }

        cf.ControlData = state with { Stage = 1 };
        cf.Ip = ip;
        if (state.Mode == SeqMode.Fold)
            CallInto(cf, state.Fn, state.Acc);
        else
            CallInto(cf, state.Fn, state.Elems[state.Done]);
    }

    private static void FinishSeq(CodeFrame cf, RuntimeValue result)
    {
        cf.ControlData = null;
        cf.Stack.Add(result);
    }

    private static bool Yes(RuntimeValue got, string label)
        => got is BoolVal b
            ? b.Value
            : throw new RuntimeException(Messages.T("runtime.sequence.callback_must_return_bool", label, got.Type), ErrorKind.Type);

    private static RuntimeValue SeqResult(SeqMode mode, RuntimeValue acc) => mode switch
    {
        SeqMode.Each => VoidVal.Instance,
        SeqMode.All => BoolVal.True,
        SeqMode.Any => BoolVal.False,
        SeqMode.Find => throw new RuntimeException(Messages.T("runtime.sequence.find_no_match"), ErrorKind.Value),

        SeqMode.SortBy => new ListVal([.. BuiltinClasses
            .SortByKey(((ListVal)acc).Elements, p => ((ListVal)p).Elements[0]).Elements
            .Select(p => ((ListVal)p).Elements[1])]),
        _ => acc,
    };

    private void OpCompose(CodeFrame cf, int ip)
    {
        if (cf.ControlData is ComposeState state)
        {
            var got = PopResult(cf);
            if (state.Stage == 1)
            {
                var next = state with { Stage = 2, First = got };
                cf.ControlData = next;
                cf.Ip = ip;
                if (next.IsPrepend)
                    CallInto(cf, next.Original, next.Arg, next.Scope);
                else
                    CallInto(cf, next.Block, next.Scope is null ? VoidVal.Instance : new ScopeVal(next.Scope));
                return;
            }

            var result = state.IsPrepend ? got : state.First!;
            cf.ControlData = null;
            cf.Stack.Add(result);
            return;
        }

        var args = OpArgs(cf, 4);
        var original = args[0];
        var block = Typed<FunctionVal>(args[1], "Compose", 1);
        var arg = args[2];
        var isPrepend = Typed<BoolVal>(args[3], "Compose", 3).Value;
        var scope = CallScopeOf(original);
        var created = new ComposeState(scope, original, block, arg, isPrepend, 1, null);
        cf.ControlData = created;
        cf.Ip = ip;
        if (isPrepend)
            CallInto(cf, block, scope is null ? VoidVal.Instance : new ScopeVal(scope));
        else
            CallInto(cf, original, arg, scope);
    }

    private static Scope? CallScopeOf(RuntimeValue fn) => fn switch
    {
        LambdaVal lam => lam.CaptureScope.Push(),
        BlockVal b => b.CaptureScope.Push(),
        _ => null,
    };

    private void OpTrait(CodeFrame cf, int ip)
    {
        if (cf.ControlData is TraitState state)
        {
            var got = PopResult(cf);
            if (state.Stage == 1)
            {
                cf.ControlData = state with { Stage = 2 };
                cf.Ip = ip;
                CallInto(cf, got, state.Arg);
                return;
            }

            cf.ControlData = null;
            cf.Stack.Add(got);
            return;
        }

        var args = OpArgs(cf, 3);
        var self = args[0];
        var arg = args[1];
        var op = Typed<StringVal>(args[2], "TraitOp", 2).Value;
        RuntimeValue prop;
        if (self.MemberScope.LookupField(op) is { } own && own.HasAttr(Attr.By))
            prop = own.Value;
        else if (BuiltinClasses.TraitSlot(this, self, op) is { } hit)
            prop = BuiltinClasses.Activate(this, hit);
        else
            throw new RuntimeException(Messages.T("runtime.value.unknown_operator", op), ErrorKind.Attribute);
        cf.ControlData = new TraitState(arg, 1);
        cf.Ip = ip;
        CallInto(cf, PropertyGetter(prop, op), VoidVal.Instance);
    }
}
