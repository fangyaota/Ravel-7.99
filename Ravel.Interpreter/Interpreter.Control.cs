namespace Ravel.Runtime;

public partial class Interpreter
{
    internal sealed record LoadingState(string Full, int Depth);

    internal sealed record RavelControlState(ModuleVal Module);

    private sealed record ClassState(ObjectVal Inst, ClassVal Type, RuntimeValue Arg, List<BodyStep> Bodies);

    private sealed record SeqState(SeqMode Mode, string Label, List<RuntimeValue> Elems, RuntimeValue Acc, FunctionVal Fn);

    private sealed record ComposeState(Scope? Scope);

    private static readonly object ControlMarker = new();

    private static T ControlArg<T>(CodeFrame cf, int i, string owner) where T : RuntimeValue
    {
        var v = cf.ControlArgs!.At(i);
        return v as T ?? throw new RuntimeException(
            Messages.T("runtime.what.param_needs", owner, i + 1, BuiltinClasses.TypeName(typeof(T)), v.Type), ErrorKind.Type);
    }

    private void OpWith(CodeFrame cf, int ip)
    {
        var obj = ControlArg<RuntimeValue>(cf, 0, "with");
        var body = ControlArg<BlockVal>(cf, 1, "with");
        if (cf.ControlData is null)
        {
            cf.ControlData = ControlMarker;
            var bodyScope = BuiltinClasses.HasOwnTable(obj)
                ? new BodyScope(body.CaptureScope, ((ObjectVal)obj).Scope)
                : body.CaptureScope.Push();
            cf.Ip = ip;
            _top = BlockFrame(body.Chunk, body.Entry, body.End, cf, bodyScope);
            return;
        }

        cf.Stack.Add(obj);
    }

    private void OpRavel(CodeFrame cf, int ip)
    {
        var name = ControlArg<StringVal>(cf, 0, "Ravel");
        var body = ControlArg<BlockVal>(cf, 1, "Ravel");
        if (cf.ControlData is not RavelControlState state)
        {
            state = new RavelControlState(EnterModuleBlock(name.Value, cf.Scope));
            cf.ControlData = state;
            cf.Ip = ip;
            _top = BlockFrame(body.Chunk, body.Entry, body.End, cf, state.Module.Scope);
            return;
        }

        cf.Stack.Add(state.Module);
    }

    private void OpRunBc(CodeFrame cf, int ip)
    {
        if (cf.ControlData is not null) return;

        var bc = ControlArg<ByteCodesVal>(cf, 0, "Evaluate");
        cf.ControlData = ControlMarker;
        cf.Ip = ip;
        _top = new CodeFrame(bc.Chunk) { Parent = cf, Scope = cf.Scope, Ip = bc.Entry, End = bc.End };
    }

    private void OpCallCC(CodeFrame cf, int ip)
    {
        var fn = ControlArg<RuntimeValue>(cf, 0, "callcc");
        CallInto(cf, fn, new ContinuationVal(Clone(cf)) { Loading = SnapshotLoading() });
    }

    private void OpExport(CodeFrame cf, int ip)
    {
        var target = ControlArg<RuntimeValue>(cf, 0, "export");
        if (target is ModuleVal module)
        {
            ExportInto(cf.Scope, module);
            cf.Stack.Add(VoidVal.Instance);
            return;
        }

        throw new RuntimeException(
            Messages.T("runtime.builtin.export_needs_module", target.Type), ErrorKind.Argument);
    }

    private void FinishAutoImport(CodeFrame cf)
    {
        if (ControlArg<BoolVal>(cf, 2, "auto-import").Value)
        {
            var modules = ControlArg<ListVal>(cf, 1, "auto-import");
            foreach (var m in modules.Elements)
                if (m is StringVal s && _modules.TryGetValue(s.Value, out var mv))
                    ExportInto(cf.Scope, mv);
        }

        cf.Stack.Add(VoidVal.Instance);
    }

    private void OpImport(CodeFrame cf, int ip)
    {
        if (cf.ControlData is null)
        {
            var path = ControlArg<StringVal>(cf, 0, "auto-import").Value;
            RecordReference(path);
            var chunk = LoadModuleAst(path);
            if (chunk == null)
            {
                FinishAutoImport(cf);
                return;
            }

            var full = ResolveModulePath(path)!;
            _refsByPath.TryAdd(full, []);
            var depth = _loading.Count;
            _loading.Push(full);
            cf.ControlData = new LoadingState(full, depth);
            cf.Ip = ip;
            _top = BlockFrame(chunk, 0, chunk.RootEnd, cf, GlobalScope);
            return;
        }

        if (cf.ControlData is LoadingState state)
        {
            cf.ControlData = ControlMarker;
            _loading.Pop();
            var s = state.Full;
            if (!_moduleByPath.ContainsKey(s)
                && _refsByPath.TryGetValue(s, out var refs) && refs.Count > 0)
                GlobalModule().ReferencePaths.AddRange(refs);
        }

        FinishAutoImport(cf);
    }

    // 把对象自有成员里公开的名字放进目标作用域；已有的名字不动。
    private static void ExportInto(Scope target, ObjectVal obj)
    {
        foreach (var kv in obj.Scope.Variables)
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
        if (cf.ControlData is null)
        {
            var path = ControlArg<StringVal>(cf, 0, "using").Value;
            RecordReference(path);
            var chunk = LoadModuleAst(path);
            if (chunk == null)
            {
                cf.Stack.Add(VoidVal.Instance);
                return;
            }

            var full = ResolveModulePath(path)!;
            _refsByPath.TryAdd(full, []);
            var depth = _loading.Count;
            _loading.Push(full);
            cf.ControlData = new LoadingState(full, depth);
            cf.Ip = ip;
            _top = BlockFrame(chunk, 0, chunk.RootEnd, cf, GlobalScope);
            return;
        }

        if (cf.ControlData is LoadingState state)
        {
            cf.ControlData = ControlMarker;
            _loading.Pop();
            var s = state.Full;
            if (!_moduleByPath.ContainsKey(s)
                && _refsByPath.TryGetValue(s, out var refs) && refs.Count > 0)
                GlobalModule().ReferencePaths.AddRange(refs);
        }

        cf.Stack.Add(VoidVal.Instance);
    }

    private void OpEval(CodeFrame cf, int ip)
    {
        if (cf.ControlData is not null) return;

        var code = ControlArg<StringVal>(cf, 0, "eval").Value;
        var block = Parser.ParseBlock(code, "<eval>", Parser.DeclaresMoreControlFlow(code, MoreControlFlow));
        if (WarnForgotCall) ReportCompileWarnings(block.Statements, block.Source);
        cf.ControlData = ControlMarker;
        cf.Ip = ip;
        _top = BlockFrame(block, cf, cf.Scope);
    }

    private static Scope LayerScope(ClassVal type, Scope lexical, Scope instanceScope, ClassVal? owner = null)
        => type.IsAssignableTo(BuiltinClasses.BaseInterface)
            ? instanceScope
            : new BodyScope(lexical, instanceScope, owner);

    private void OpNew(CodeFrame cf, int ip)
    {
        if (cf.ControlData is not ClassState state)
        {
            var type = ControlArg<ClassVal>(cf, 0, "class");
            var arg = ControlArg<RuntimeValue>(cf, 1, "class");
            var bodies = BuiltinClasses.CollectBodies(type);

            ObjectVal obj = type.IsAssignableTo(BuiltinClasses.Type)
                ? new ClassVal(type, null)
                : new ObjectVal(type, null);

            var instanceScope = obj.Scope;
            instanceScope.Reparent(type.ClassBody!.CaptureScope);
            instanceScope.Define(ObjectVal.ThisMember, obj);
            state = new ClassState(obj, type, arg, bodies);
            cf.ControlData = state;
        }

        var inst = state.Inst;
        var blocks = state.Bodies;
        var count = cf.Stack.Count;
        if (count < blocks.Count)
        {
            var step = blocks[count];
            cf.Ip = ip;
            if (step.Body is BlockVal block)
            {
                _top = BlockFrame(block.Chunk, block.Entry, block.End, cf, LayerScope(state.Type, step.Lexical, inst.Scope, step.Owner));
                return;
            }

            CallInto(cf, step.Body, new ScopeVal(LayerScope(state.Type, step.Lexical, inst.Scope, step.Owner)));
            return;
        }

        if (count == blocks.Count)
        {
            cf.Ip = ip;
            CallClassInit(cf, state.Type, inst, state.Arg);
            return;
        }

        cf.Stack.Add(HalfCtor(inst, cf.Stack[^1]));
        cf.ControlData = null;
    }

    private void CallClassInit(CodeFrame cf, ClassVal type, ObjectVal inst, RuntimeValue arg)
    {
        var init = inst.Scope.LookupField(ObjectVal.InitMember)?.Value as FunctionVal
                   ?? throw new RuntimeException(Messages.T("runtime.call.type_has_no_constructor", type.DisplayName), ErrorKind.Type);

        cf.Scope = inst.Scope;
        CallInto(cf, init, arg);
    }

    private static RuntimeValue HalfCtor(ObjectVal target, RuntimeValue returned)
        => returned is FunctionVal rest && rest.IsClosure && returned is not ContinuationVal
            ? new PartialCtor(target, rest)
            : returned;

    private void OpImpl(CodeFrame cf, int ip)
    {
        var impl = ControlArg<ObjectVal>(cf, 0, "ImplMake");
        var target = ControlArg<ObjectVal>(cf, 1, "ImplMake");
        var body = ControlArg<RuntimeValue>(cf, 2, "ImplMake");
        if (cf.ControlData is null)
        {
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
            cf.ControlData = ControlMarker;
            cf.Ip = ip;
            _top = BlockFrame(blk.Chunk, blk.Entry, blk.End, cf, impl.Scope);
            return;
        }

        BuiltinClasses.FinishImplementation(this, impl, target);
        cf.Stack.Add(impl);
    }

    private void OpSeq(CodeFrame cf, int ip)
    {
        var self = ControlArg<RuntimeValue>(cf, 0, "SeqOp");
        var mode = (SeqMode)ControlArg<IntVal>(cf, 1, "SeqOp").Value;
        var label = SeqMethod.Label(mode);

        if (cf.ControlData is not SeqState state)
        {
            var elems = BuiltinClasses.ElementsOf(self, label);
            var fnAt = mode == SeqMode.Fold ? 3 : 2;

            var arg = ControlArg<RuntimeValue>(cf, fnAt, label);
            if (arg is not FunctionVal fn)
            {
                if (mode == SeqMode.Any && arg is VoidVal)
                {
                    cf.Stack.Add(new BoolVal(elems.Count > 0));
                    return;
                }

                throw new RuntimeException(Messages.T("runtime.call.needs_argument", label, Messages.T("runtime.what.function_argument")), ErrorKind.Argument);
            }

            RuntimeValue acc = mode switch
            {
                SeqMode.Map or SeqMode.Where or SeqMode.SortBy => new ListVal([]),
                SeqMode.All => new BoolVal(true),
                SeqMode.Any => new BoolVal(false),
                SeqMode.Fold => ControlArg<RuntimeValue>(cf, 2, "Fold"),
                _ => VoidVal.Instance,
            };
            state = new SeqState(mode, label, elems, acc, fn);
            cf.ControlData = state;
        }

        if (state.Mode == SeqMode.Fold) RunSeqFold(cf, ip, state);
        else RunSeqPredicate(cf, ip, state);
    }

    private void RunSeqFold(CodeFrame cf, int ip, SeqState state)
    {
        var done = cf.Stack.Count;
        if (done > 0 && done % 2 == 0)
        {
            state = state with { Acc = cf.Stack[^1] };
            cf.ControlData = state;
        }

        if (done % 2 == 1)
        {
            cf.Ip = ip;
            CallInto(cf, cf.Stack[^1], state.Elems[done / 2]);
            return;
        }

        if (done / 2 >= state.Elems.Count)
        {
            cf.Stack.Add(state.Acc);
            return;
        }

        cf.Ip = ip;
        CallInto(cf, state.Fn, state.Acc);
    }

    private void RunSeqPredicate(CodeFrame cf, int ip, SeqState state)
    {
        var done = cf.Stack.Count;
        if (done > 0)
        {
            var got = cf.Stack[^1];
            var elem = state.Elems[done - 1];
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
                        cf.Stack.Add(new BoolVal(false));
                        return;
                    }

                    break;
                case SeqMode.Any:
                    if (Yes(got, state.Label))
                    {
                        cf.Stack.Add(new BoolVal(true));
                        return;
                    }

                    break;
                case SeqMode.Find:
                    if (Yes(got, state.Label))
                    {
                        cf.Stack.Add(elem);
                        return;
                    }

                    break;
            }
        }

        if (done < state.Elems.Count)
        {
            cf.Ip = ip;
            CallInto(cf, state.Fn, state.Elems[done]);
            return;
        }

        cf.Stack.Add(SeqResult(state.Mode, state.Acc));
    }

    private static bool Yes(RuntimeValue got, string label)
        => got is BoolVal b
            ? b.Value
            : throw new RuntimeException(Messages.T("runtime.sequence.callback_must_return_bool", label, got.Type), ErrorKind.Type);

    private static RuntimeValue SeqResult(SeqMode mode, RuntimeValue acc) => mode switch
    {
        SeqMode.Each => VoidVal.Instance,
        SeqMode.All => new BoolVal(true),
        SeqMode.Any => new BoolVal(false),
        SeqMode.Find => throw new RuntimeException(Messages.T("runtime.sequence.find_no_match"), ErrorKind.Value),

        SeqMode.SortBy => new ListVal([.. BuiltinClasses
            .SortByKey(((ListVal)acc).Elements, p => ((ListVal)p).Elements[0]).Elements
            .Select(p => ((ListVal)p).Elements[1])]),
        _ => acc,
    };

    private void OpCompose(CodeFrame cf, int ip)
    {
        var original = ControlArg<RuntimeValue>(cf, 0, "Compose");
        var block = ControlArg<FunctionVal>(cf, 1, "Compose");
        var arg = ControlArg<RuntimeValue>(cf, 2, "Compose");
        var isPrepend = ControlArg<BoolVal>(cf, 3, "Compose").Value;
        if (cf.ControlData is not ComposeState state)
        {
            var scope = CallScopeOf(original);
            state = new ComposeState(scope);
            cf.ControlData = state;
            cf.Ip = ip;
            if (isPrepend)
            {
                CallInto(cf, block, scope is null ? VoidVal.Instance : new ScopeVal(scope));
            }
            else
            {
                CallInto(cf, original, arg, scope);
            }
            return;
        }

        var done = cf.Stack.Count;
        if (isPrepend)
        {
            if (done == 1)
            {
                cf.Ip = ip;
                CallInto(cf, original, arg, state.Scope);
            }
            return;
        }

        if (done == 1)
        {
            cf.Ip = ip;
            CallInto(cf, block, state.Scope is null ? VoidVal.Instance : new ScopeVal(state.Scope));
            return;
        }

        if (done == 2)
        {
            cf.Stack.Add(cf.Stack[0]);
        }
    }

    private static Scope? CallScopeOf(RuntimeValue fn) => fn switch
    {
        LambdaVal lam => lam.CaptureScope.Push(),
        BlockVal b => b.CaptureScope.Push(),
        _ => null,
    };

    private void OpTrait(CodeFrame cf, int ip)
    {
        var self = ControlArg<ObjectVal>(cf, 0, "TraitOp");
        var arg = ControlArg<RuntimeValue>(cf, 1, "TraitOp");
        var op = ControlArg<StringVal>(cf, 2, "TraitOp").Value;

        if (cf.ControlData is null)
        {
            RuntimeValue prop;
            if (self.Scope.LookupField(op) is { } own && own.HasAttr(Attr.By))
                prop = own.Value;
            else if (BuiltinClasses.TraitSlot(this, self, op) is { } hit)
                prop = BuiltinClasses.Activate(this, hit);
            else
                throw new RuntimeException(Messages.T("runtime.value.unknown_operator", op), ErrorKind.Attribute);

            cf.ControlData = ControlMarker;
            cf.Ip = ip;
            CallInto(cf, PropertyGetter(prop, op), VoidVal.Instance);
            return;
        }

        if (cf.Stack.Count == 1)
        {
            cf.Ip = ip;
            CallInto(cf, cf.Stack[^1], arg);
        }
    }
}
