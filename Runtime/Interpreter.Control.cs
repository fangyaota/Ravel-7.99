namespace Ravel.Runtime;

public partial class Interpreter
{
    private void StepControl(ControlFrame cf)
    {
        switch (cf.Kind)
        {

            case ControlKind.With: StepWith(cf); break;
            case ControlKind.CallCC: StepCallCC(cf); break;
            case ControlKind.Using: StepUsing(cf); break;
            case ControlKind.Eval: StepEval(cf); break;
            case ControlKind.ClassInit: StepClassInit(cf); break;
            case ControlKind.ImplMake: StepImplMake(cf); break;
            case ControlKind.SeqOp: StepSeqOp(cf); break;
            case ControlKind.Compose: StepCompose(cf); break;
            case ControlKind.Then: StepThen(cf); break;
            case ControlKind.TraitOp: StepTraitOp(cf); break;
            case ControlKind.CallAssign: StepCallAssign(cf); break;
            case ControlKind.CallReturn: StepCallReturn(cf); break;
            case ControlKind.CtorApply: StepCtorApply(cf); break;
            case ControlKind.Ravel: StepRavel(cf); break;
            case ControlKind.While: StepWhile(cf); break;
            case ControlKind.ByteCodesEval: StepByteCodesEval(cf); break;
            case ControlKind.Export: StepExport(cf); break;
            case ControlKind.AutoImport: StepAutoImport(cf); break;

            default: throw new InvalidOperationException(Messages.T("runtime.eval.unhandled_control_kind", cf.Kind));
        }
    }

    private void StepWith(ControlFrame cf)
    {
        var obj = cf.Arg<RuntimeValue>(0, "with");
        var body = cf.Arg<BlockVal>(1, "with");
        if (cf.Count == 0)
        {

            var bodyScope = BuiltinClasses.HasOwnTable(obj)
                ? new BodyScope(body.CaptureScope, ((ObjectVal)obj).Scope)
                : body.CaptureScope.Push();
            _top = BlockFrame(body.Chunk, body.Entry, body.End, cf, bodyScope);
            return;
        }

        Return(cf, obj);
    }

    private void StepRavel(ControlFrame cf)
    {
        var name = cf.Arg<StringVal>(0, "Ravel");
        var body = cf.Arg<BlockVal>(1, "Ravel");
        if (cf.Count == 0)
        {
            var mv = EnterModuleBlock(name.Value, cf.Scope);
            _top = BlockFrame(body.Chunk, body.Entry, body.End, cf with { State = mv }, mv.Scope);
            return;
        }

        Return(cf, cf.State);
    }

    private void StepByteCodesEval(ControlFrame cf)
    {
        var tree = cf.Arg<ByteCodesVal>(0, "Evaluate");
        if (cf.Count == 0)
        {
            var chunk = tree.Chunk ??= BcCompiler.CompileNode(ByteCodes.ToNode(tree));
            if (chunk.Source == null)
                for (var f = cf.Parent; f != null; f = f.Parent)
                    if (f is CodeFrame pcf && pcf.Chunk.Source is { } src) { chunk.Source = src; break; }
            _top = new CodeFrame(chunk) { Parent = cf, Scope = cf.Scope };
            return;
        }

        Return(cf, cf.Result(0));
    }

    private void StepWhile(ControlFrame cf)
    {
        var wf = new WhileFrame
        {
            Parent = cf.Parent,
            Scope = cf.Scope,
            CallSite = cf.CallSite,
            Cond = cf.Arg<RuntimeValue>(0, "While"),
            Action = cf.Arg<RuntimeValue>(1, "While"),
        };
        _top = wf;
        StepWhileFrame(wf);
    }

    private void StepWhileFrame(WhileFrame wf)
    {
        if (wf.Phase == 0)
        {
            if (wf.Last is not BoolVal b)
                throw new RuntimeException(Messages.T("runtime.call.while_needs_bool", wf.Last.Type), ErrorKind.Type);

            if (!b.Value)
            {
                Return(wf, wf.LastVal);
                return;
            }

            wf.Phase = 1;
            wf.Results = RList<RuntimeValue>.Empty;
            CallInto(wf, wf.Action, VoidVal.Instance);
            return;
        }

        if (wf.Phase == 1)
        {
            wf.LastVal = wf.Last;
            wf.Results = RList<RuntimeValue>.Empty;
        }

        wf.Phase = 0;
        CallInto(wf, wf.Cond, VoidVal.Instance);
    }

    private void StepCallCC(ControlFrame cf)
    {
        if (cf.Count == 0)
        {

            CallInto(cf, cf.Arg<RuntimeValue>(0, "callcc"),
                     new ContinuationVal(Clone(cf)) { Loading = SnapshotLoading() });
            return;
        }

        Return(cf, cf.Result(0));
    }

    private void StepExport(ControlFrame cf)
    {
        if (cf.Count == 0)
        {
            var target = cf.Arg<RuntimeValue>(0, "export");
            if (target is ModuleVal module)
            {
                ExportInto(cf.Scope, module);
                Return(cf, VoidVal.Instance);
                return;
            }

            throw new RuntimeException(
                Messages.T("runtime.builtin.export_needs_module", target.Type), ErrorKind.Argument);
        }

        Return(cf, cf.Result(0));
    }

    private void StepAutoImport(ControlFrame cf)
    {
        if (cf.Count == 0)
        {
            var path = cf.Arg<StringVal>(0, "auto-import").Value;
            RecordReference(path);
            var ast = LoadModuleAst(path);
            if (ast == null)
            {
                FinishAutoImport(cf);
                return;
            }

            var full = ResolveModulePath(path)!;
            _refsByPath.TryAdd(full, []);
            var depth = _loading.Count;
            _loading.Push(full);
            _top = BlockFrame(ast, cf with { State = new ListVal([new StringVal(full), IntVal.Of(depth)]) }, GlobalScope);
            return;
        }

        if (cf.State is ListVal state)
        {
            _loading.Pop();
            var s = (StringVal)state.Elements[0];
            if (!_moduleByPath.ContainsKey(s.Value)
                && _refsByPath.TryGetValue(s.Value, out var refs) && refs.Count > 0)
                GlobalModule().ReferencePaths.AddRange(refs);
        }

        FinishAutoImport(cf);
    }

    private void FinishAutoImport(ControlFrame cf)
    {
        if (cf.Arg<BoolVal>(2, "auto-import").Value)
        {
            var modules = cf.Arg<ListVal>(1, "auto-import");
            foreach (var m in modules.Elements)
                if (m is StringVal s && _modules.TryGetValue(s.Value, out var mv))
                    ExportInto(cf.Scope, mv);
        }

        Return(cf, VoidVal.Instance);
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

    private void StepUsing(ControlFrame cf)
    {
        if (cf.Count == 0)
        {
            var path = cf.Arg<StringVal>(0, "using").Value;

            RecordReference(path);
            var ast = LoadModuleAst(path);
            if (ast == null)
            {
                Return(cf, VoidVal.Instance);
                return;
            }

            var full = ResolveModulePath(path)!;
            _refsByPath.TryAdd(full, []);
            var depth = _loading.Count;
            _loading.Push(full);

            _top = BlockFrame(ast, cf with { State = new ListVal([new StringVal(full), IntVal.Of(depth)]) }, GlobalScope);
            return;
        }

        if (cf.State is ListVal state)
        {

            _loading.Pop();
            var s = (StringVal)state.Elements[0];

            if (!_moduleByPath.ContainsKey(s.Value)
                && _refsByPath.TryGetValue(s.Value, out var refs) && refs.Count > 0)
                GlobalModule().ReferencePaths.AddRange(refs);
        }
        Return(cf, VoidVal.Instance);
    }

    private void StepEval(ControlFrame cf)
    {
        if (cf.Count == 0)
        {
            var code = cf.Arg<StringVal>(0, "eval").Value;

            var block = Parser.ParseBlock(code, "<eval>", Parser.DeclaresMoreControlFlow(code, MoreControlFlow));

            if (WarnForgotCall) ReportCompileWarnings(block.Statements, block.Source);
            _top = BlockFrame(block, cf, cf.Scope);
            return;
        }

        Return(cf, cf.Result(0));
    }

    private static Scope LayerScope(ClassVal type, Scope lexical, Scope instanceScope, ClassVal? owner = null)
        => type.IsAssignableTo(BuiltinClasses.BaseInterface)
            ? instanceScope
            : new BodyScope(lexical, instanceScope, owner);

    private void StepClassInit(ControlFrame cf)
    {
        var type = cf.Arg<ClassVal>(0, "class");
        var arg = cf.Arg<RuntimeValue>(1, "class");

        if (cf.State is not ListVal state)
        {
            var bodies = BuiltinClasses.CollectBodies(type);

            ObjectVal obj = type.IsAssignableTo(BuiltinClasses.Type)
                ? new ClassVal(type, null)
                : new ObjectVal(type, null);

            var instanceScope = obj.Scope;
            instanceScope.Reparent(type.ClassBody!.CaptureScope);
            instanceScope.Define(ObjectVal.ThisMember, obj);

            state = new ListVal([
                obj,
                new ListVal([.. bodies.Select(b => (RuntimeValue)b.Body)]),
                new ListVal([.. bodies.Select(b => (RuntimeValue)new ScopeVal(b.Lexical))]),
                new ListVal([.. bodies.Select(b => (RuntimeValue)b.Owner!)])
            ]);
            cf = cf with { State = state };
            _top = cf;
            RunClassBodyLayer(cf, type, state, 0);
            return;
        }

        var inst = (ObjectVal)state.Elements[0];
        var blocks = ((ListVal)state.Elements[1]).Elements;

        if (cf.Count < blocks.Count)
        {
            RunClassBodyLayer(cf, type, state, cf.Count);
            return;
        }

        if (cf.Count == blocks.Count)
        {
            CallClassInit(cf, type, inst, arg);
            return;
        }

        Return(cf, HalfCtor(inst, cf.Last));
    }

    private void RunClassBodyLayer(ControlFrame cf, ClassVal type, ListVal state, int layer)
    {
        var inst = (ObjectVal)state.Elements[0];
        var body = (FunctionVal)((ListVal)state.Elements[1]).Elements[layer];
        var lexical = ((ScopeVal)((ListVal)state.Elements[2]).Elements[layer]).Inner;
        var owner = ((ListVal)state.Elements[3]).Elements[layer] as ClassVal;

        if (body is BlockVal block)
        {
            _top = BlockFrame(block.Chunk, block.Entry, block.End, cf, LayerScope(type, lexical, inst.Scope, owner));
            return;
        }

        CallInto(cf, body, new ScopeVal(LayerScope(type, lexical, inst.Scope, owner)));
    }

    private void CallClassInit(ControlFrame cf, ClassVal type, ObjectVal inst, RuntimeValue arg)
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

    private void StepImplMake(ControlFrame cf)
    {
        var impl = cf.Arg<ObjectVal>(0, "ImplMake");
        var target = cf.Arg<ObjectVal>(1, "ImplMake");

        var body = cf.Arg<RuntimeValue>(2, "ImplMake");

        if (cf.Count == 0)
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
                Return(cf, impl);
                return;
            }

            impl.Scope.Reparent(blk.CaptureScope);
            _top = BlockFrame(blk.Chunk, blk.Entry, blk.End, cf, impl.Scope);
            return;
        }

        BuiltinClasses.FinishImplementation(this, impl, target);
        Return(cf, impl);
    }

    private void StepSeqOp(ControlFrame cf)
    {
        var self = cf.Arg<RuntimeValue>(0, "SeqOp");
        var mode = (SeqMode)cf.Arg<IntVal>(1, "SeqOp").Value;
        var label = SeqMethod.Label(mode);

        if (cf.State is not ListVal state)
        {
            cf = cf with { State = NewSeqState(mode, label, self, cf) };
            _top = cf;
            state = (ListVal)cf.State;
        }

        var elems = ((ListVal)state.Elements[0]).Elements;

        var fnAt = mode == SeqMode.Fold ? 3 : 2;

        var arg = cf.Arg<RuntimeValue>(fnAt, label);
        if (arg is not FunctionVal fn)
        {
            if (mode == SeqMode.Any && arg is VoidVal)
            {
                Return(cf, new BoolVal(elems.Count > 0));
                return;
            }

            throw new RuntimeException(Messages.T("runtime.call.needs_argument", label, Messages.T("runtime.what.function_argument")), ErrorKind.Argument);
        }

        if (mode == SeqMode.Fold) StepSeqFold(cf, elems, state, fn);
        else StepSeqPredicate(cf, mode, label, elems, state, fn);
    }

    private void StepSeqFold(ControlFrame cf, List<RuntimeValue> elems, ListVal state, FunctionVal fn)
    {
        var acc = state.Elements[1];
        var done = cf.Count;

        if (done > 0 && done % 2 == 0)
        {

            acc = cf.Last;
            cf = cf with { State = NewSeqAccum(state.Elements[0], acc) };
            _top = cf;
        }

        if (done % 2 == 1)
        {
            CallInto(cf, cf.Last, elems[done / 2]);
            return;
        }

        if (done / 2 >= elems.Count)
        {
            Return(cf, acc);
            return;
        }

        CallInto(cf, fn, acc);
    }

    private void StepSeqPredicate(ControlFrame cf, SeqMode mode, string label,
                                  List<RuntimeValue> elems, ListVal state, FunctionVal fn)
    {
        var done = cf.Count;
        var acc = state.Elements[1];

        if (done > 0)
        {
            var got = cf.Last;
            var elem = elems[done - 1];
            switch (mode)
            {
                case SeqMode.Each:
                    break;
                case SeqMode.Map:
                    ((ListVal)acc).Elements.Add(got);
                    break;
                case SeqMode.SortBy:

                    ((ListVal)acc).Elements.Add(new ListVal([got, elem]));
                    break;
                case SeqMode.Where:
                    if (Yes(got, label)) ((ListVal)acc).Elements.Add(elem);
                    break;
                case SeqMode.All:
                    if (!Yes(got, label))
                    {
                        Return(cf, new BoolVal(false));
                        return;
                    }

                    break;
                case SeqMode.Any:
                    if (Yes(got, label))
                    {
                        Return(cf, new BoolVal(true));
                        return;
                    }

                    break;
                case SeqMode.Find:
                    if (Yes(got, label))
                    {
                        Return(cf, elem);
                        return;
                    }

                    break;
            }
        }

        if (done < elems.Count)
        {
            CallInto(cf, fn, elems[done]);
            return;
        }

        Return(cf, SeqResult(mode, acc));
    }

    private static ListVal NewSeqAccum(RuntimeValue elems, RuntimeValue acc) => new([elems, acc]);

    private static ListVal NewSeqState(SeqMode mode, string label, RuntimeValue self, ControlFrame cf)
        => new([
            new ListVal(BuiltinClasses.ElementsOf(self, label)),
            mode switch
            {
                SeqMode.Map or SeqMode.Where or SeqMode.SortBy => new ListVal([]),
                SeqMode.All => new BoolVal(true),
                SeqMode.Any => new BoolVal(false),
                SeqMode.Fold => cf.Arg<RuntimeValue>(2, "Fold"),
                _ => VoidVal.Instance,
            },
        ]);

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

    private void StepCtorApply(ControlFrame cf)
    {
        var target = cf.Arg<ObjectVal>(2, "CtorApply");
        if (cf.Count == 0)
        {
            CallInto(cf, cf.Arg<FunctionVal>(0, "CtorApply"), cf.Arg<RuntimeValue>(1, "CtorApply"));
            return;
        }

        Return(cf, HalfCtor(target, cf.Result(0)));
    }

    private void StepThen(ControlFrame cf)
    {
        var f = cf.Arg<RuntimeValue>(0, ">>");
        var g = cf.Arg<RuntimeValue>(1, ">>");
        var arg = cf.Arg<RuntimeValue>(2, ">>");
        if (cf.Count == 0) { CallInto(cf, f, arg); return; }
        if (cf.Count == 1) { CallInto(cf, g, cf.Result(0)); return; }
        Return(cf, cf.Result(1));
    }

    private void StepCompose(ControlFrame cf)
    {
        var original = cf.Arg<RuntimeValue>(0, "Compose");
        var block = cf.Arg<FunctionVal>(1, "Compose");
        var arg = cf.Arg<RuntimeValue>(2, "Compose");
        var isPrepend = cf.Arg<BoolVal>(3, "Compose").Value;
        if (isPrepend)
        {
            if (cf.Count == 0)
            {

                var scope = CallScopeOf(original);
                var next = scope is null ? cf : cf with { State = new ScopeVal(scope) };
                CallInto(next, block, scope is null ? VoidVal.Instance : new ScopeVal(scope));
                return;
            }

            if (cf.Count == 1)
            {
                CallInto(cf, original, arg, (cf.State as ScopeVal)?.Inner);
                return;
            }

            Return(cf, cf.Result(1));
            return;
        }

        if (cf.Count == 0)
        {

            var scope = CallScopeOf(original);
            var next = scope is null ? cf : cf with { State = new ScopeVal(scope) };
            CallInto(next, original, arg, scope);
            return;
        }

        if (cf.Count == 1)
        {
            CallInto(cf, block, cf.State as ScopeVal is { } sv ? sv : VoidVal.Instance);
            return;
        }

        Return(cf, cf.Result(0));
    }

    private static Scope? CallScopeOf(RuntimeValue fn) => fn switch
    {
        LambdaVal lam => lam.CaptureScope.Push(),
        BlockVal b => b.CaptureScope.Push(),
        _ => null,
    };

    private void StepTraitOp(ControlFrame cf)
    {
        var self = cf.Arg<ObjectVal>(0, "TraitOp");
        var arg = cf.Arg<RuntimeValue>(1, "TraitOp");
        var op = cf.Arg<StringVal>(2, "TraitOp").Value;

        if (cf.Count == 0)
        {

            RuntimeValue prop;
            if (self.Scope.LookupField(op) is { } own && own.HasAttr(Attr.By))
                prop = own.Value;
            else if (BuiltinClasses.TraitSlot(this, self, op) is { } hit)
                prop = BuiltinClasses.Activate(this, hit);
            else
                throw new RuntimeException(Messages.T("runtime.value.unknown_operator", op), ErrorKind.Attribute);

            CallInto(cf, PropertyGetter(prop, op), VoidVal.Instance);
            return;
        }

        if (cf.Count == 1)
        {
            CallInto(cf, cf.Last, arg);
            return;
        }

        Return(cf, cf.Last);
    }

    private void StepCallAssign(ControlFrame cf)
    {
        if (cf.Count == 0)
        {
            CallInto(cf, cf.Arg<FunctionVal>(0, "CallAssign"), cf.Arg<RuntimeValue>(1, "CallAssign"));
            return;
        }

        cf.Scope.Assign(cf.Arg<StringVal>(2, "CallAssign").Value, cf.Result(0));
        Return(cf, cf.Result(0));
    }

    private void StepCallReturn(ControlFrame cf)
    {
        if (cf.Count == 0)
        {
            CallInto(cf, cf.Arg<FunctionVal>(0, "CallReturn"), cf.Arg<RuntimeValue>(1, "CallReturn"));
            return;
        }

        Return(cf, cf.Arg<RuntimeValue>(2, "CallReturn"));
    }

}
