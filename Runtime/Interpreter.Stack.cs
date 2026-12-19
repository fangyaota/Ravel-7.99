namespace Ravel.Runtime;

public partial class Interpreter
{
    private const int MaxTrace = 12;

    private Frame _top = null!;
    private RuntimeValue _result = VoidVal.Instance;
    private Scope _rootScope = null!;

    private RuntimeValue RunStack(Program p)
    {
        _rootScope = _global;

        _top = new BlockExecFrame(new BlockExpr(p.Statements) { Line = 1, Column = 1, Source = p.Source })
        {
            Scope = _rootScope
        };
        _result = VoidVal.Instance;

        var loadingDepth = _loading.Count;
        try
        {
            while (_top != null) StepOnce();
            return _result;
        }
        finally
        {

            UnwindLoading(loadingDepth);
        }
    }

    private Scope AmbientScope()
    {
        var f = _top;
        while (f is not BlockExecFrame && f.Parent != null) f = f.Parent;
        return f.Scope;
    }

    private void SetAmbientScope(Scope scope)
    {
        var f = _top;
        while (f is not BlockExecFrame && f.Parent != null) f = f.Parent;
        f.Scope = scope;
        if (f.Parent == null) _rootScope = scope;
    }

    internal RuntimeValue? ActiveInstance(Scope? start, int implId)
    {
        for (var s = start; s != null; s = s.Parent)
            if (ActiveAt(s, implId) is { } lexical) return lexical;

        for (var f = _top; f != null; f = f.Parent)
            for (var s = f.Scope; s != null; s = s.Parent)
                if (ActiveAt(s, implId) is { } dynamic) return dynamic;

        return null;
    }

    private static RuntimeValue? ActiveAt(Scope s, int implId)
        => s.LookupField(BuiltinClasses.InstanceActiveMember) is { } vr
           && s.LookupField(BuiltinClasses.ImplActiveMember)?.Value is IntVal id && id.Value == implId
            ? vr.Value
            : null;

    private void StepOnce()
    {

        if (_loading.Count > 0) ReapLoading();

        CurrentScope = _top.Scope;
        try
        {
            switch (_top)
            {
                case NodeFrame nf: StepNode(nf); break;
                case BlockExecFrame bf: StepBlockExec(bf); break;
                case ControlFrame cf: StepControl(cf); break;
                case WhileFrame wf: StepWhileFrame(wf); break;
            }
        }
        catch (RuntimeException ex)
        {
            if (ex.Escalated) throw;
            if (!ex.Located) Locate(ex, _top);
            if (HandToRavelHandler(ex)) return;
            throw;
        }
        catch (SyntaxException sx)
        {

            var ex = new RuntimeException(sx.Message)
            {
                File = sx.Spot.File, Line = sx.Spot.Line, Column = sx.Spot.Column,
                Trace = StackTraceOf(_top),
            };
            if (HandToRavelHandler(ex)) return;
            throw;
        }
    }

    private void RestoreLoadingIfNeeded(RuntimeValue? snap)
    {
        if (snap is null) return;
        if (ReferenceEquals(snap, EmptyLoading) && _loading.Count == 0) return;
        RestoreLoading(snap);
    }

    internal RuntimeValue SnapshotLoading()
    {
        if (_loading.Count == 0) return EmptyLoading;
        return new ListVal([.. _loading.Select(m => (RuntimeValue)new StringVal(m))]);
    }

    private static readonly ListVal EmptyLoading = new([]);

    internal RuntimeValue RestoreLoading(RuntimeValue snap)
    {
        if (snap is not ListVal loading) return VoidVal.Instance;
        if (loading.Elements.Count == 0 && _loading.Count == 0) return VoidVal.Instance;

        var keep = new List<string>();
        foreach (var e in loading.Elements)
            if (e is StringVal m) keep.Add(m.Value);

        foreach (var m in _loading)
            if (!keep.Contains(m)) _loaded.Remove(m);

        _loading.Clear();
        for (var i = keep.Count - 1; i >= 0; i--) _loading.Push(keep[i]);

        return VoidVal.Instance;
    }

    private void UnwindLoading(int depth)
    {
        while (_loading.Count > depth) _loaded.Remove(_loading.Pop());
    }

    internal FunctionVal? ErrorHook
    {
        get => _errorHook;
        set => _errorHook = value;
    }

    private FunctionVal? _errorHook;

    private bool _reporting;

    private RuntimeException? _handed;

    private void ReapLoading()
    {
        var live = 0;
        for (var f = (Frame?)_top; f != null; f = f.Parent)
            if (f is ControlFrame { Kind: ControlKind.Using or ControlKind.AutoImport, State: ListVal { Elements: [_, IntVal d] } })
            {
                live = d.Value + 1;
                break;
            }

        if (live < _loading.Count) UnwindLoading(live);
    }

    private bool HandToRavelHandler(RuntimeException ex)
    {

        if (_reporting) return false;
        if (_errorHook is not { } hook) return false;

        _handed = ex;
        _reporting = true;
        try
        {

            CallInto(_top.Parent ?? _top, hook, BuiltinClasses.NewException(ex.Message, ex.Kind));
        }
        catch
        {

            _handed = null;
            throw;
        }
        finally
        {
            _reporting = false;
        }
        return true;
    }

    internal RuntimeException? Handed => _handed;

    internal RuntimeValue Unhandled(RuntimeValue e)
    {
        var ex = _handed;
        _handed = null;
        if (ex != null)
            throw new RuntimeException(ex.Message, ex.Kind)
            {
                File = ex.File,
                Line = ex.Line,
                Column = ex.Column,
                Trace = ex.Trace,
            };
        throw new RuntimeException(BuiltinClasses.ExceptionMessage(e) ?? Show(e));
    }

    internal RuntimeValue Escalate(RuntimeValue e)
    {
        var ex = _handed;
        _handed = null;
        if (ex != null)
        {
            ex.Escalated = true;
            throw ex;
        }
        var fresh = new RuntimeException(BuiltinClasses.ExceptionMessage(e) ?? Show(e)) { Escalated = true };
        throw fresh;
    }

    private static (int Line, int Column) ErrorSpot(Frame top)
    {
        for (var f = top; f != null; f = f.Parent)
        {

            if (f is ControlFrame { CallSite: { } site } && site.Line > 0)
                return (site.Line, site.Column);

            var (line, col) = FrameSpot(f);
            if (line > 0) return (line, col);
        }

        return (0, 0);
    }

    private static RuntimeException Locate(RuntimeException ex, Frame top)
    {
        (ex.Line, ex.Column) = ErrorSpot(top);
        ex.File = NearestSource(top);
        ex.Trace = StackTraceOf(top);
        return ex;
    }

    private static List<string> StackTraceOf(Frame top)
    {
        var trace = new List<string>();
        for (var f = top; f != null; f = f.Parent)
        {
            if (f is not BlockExecFrame bf) continue;
            if (trace.Count >= MaxTrace) continue;
            var (line, col) = FrameSpot(bf);
            if (line == 0) continue;
            trace.Add(bf.Block.Source is { } src ? $"{ErrorReport.ShortPath(src)}:{line}:{col}" : $"{line}:{col}");
        }

        return trace;
    }

    private static string? NearestSource(Frame top)
    {
        for (var f = top; f != null; f = f.Parent)
            if (f is BlockExecFrame { Block.Source: { } src }) return src;
        return null;
    }

    private static (int Line, int Column) FrameSpot(Frame f) => f switch
    {
        NodeFrame nf => (nf.Node.Line, nf.Node.Column),
        BlockExecFrame bf => (bf.Block.Line, bf.Block.Column),
        _ => (0, 0),
    };

    private void Return(Frame f, RuntimeValue v)
    {
        _top = f.Parent == null ? null! : f.Parent.WithResult(v);
        _result = f.Parent == null ? v : _result;

        if (f is NodeFrame nf) Recycle(nf);
    }

    private readonly Stack<NodeFrame> _nodePool = [];

    private void Recycle(NodeFrame nf)
    {
        nf.Parent = null;
        _nodePool.Push(nf);
    }

    private NodeFrame RentNode(AstNode node, Frame parent)
        => _nodePool.Count > 0 ? _nodePool.Pop().Rent(node, parent) : new NodeFrame(node) { Parent = parent, Scope = parent.Scope };

    private void PushChild(Frame parent, AstNode child) => _top = RentNode(child, parent);

    private static Frame Clone(Frame f)
    {
        var chain = new List<Frame>();
        for (var node = f; node != null; node = node.Parent) chain.Add(node);

        Frame? parent = null;
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            parent = chain[i] switch
            {
                NodeFrame nf => nf with { Parent = parent },
                BlockExecFrame bf => bf with { Parent = parent },
                ControlFrame cf => cf with { Parent = parent },
                WhileFrame wf => wf with { Parent = parent },
                var other => throw new InvalidOperationException("未知的帧类型：" + other.GetType().Name),
            };
        }

        return parent!;
    }

    private void StepBlockExec(BlockExecFrame bf)
    {
        if (bf.Index < bf.Block.Statements.Count)
        {

            if (bf.Index > 0) WarnIfForgotCall(bf);

            var stmt = bf.Block.Statements[bf.Index];

            _top = RentNode(stmt is ExpressionStatement es ? es.Expr : stmt, bf.Advance());
            return;
        }

        var v = bf.Index == 0 ? VoidVal.Instance : bf.Last;

        Return(bf, v);
    }

    private readonly HashSet<(string?, int, int)> _warnedForgotCall = [];

    private void WarnIfForgotCall(BlockExecFrame bf)
    {
        if (!WarnForgotCall) return;

        var stmt = bf.Block.Statements[bf.Index - 1];
        if (stmt is not ExpressionStatement es) return;

        if (es.Expr is BinaryExpr bin && OperatorSymbols.AssignOps.Contains(bin.Op)) return;
        if (bf.Last is not FunctionVal fn || fn is BoolVal or ContinuationVal) return;

        if (es.Expr is not (IdentifierExpr or MemberAccess)) return;

        var spot = new SourceSpot(bf.Block.Source, stmt.Line, stmt.Column);
        if (!_warnedForgotCall.Add((spot.File, spot.Line, spot.Column))) return;

        Console.Error.WriteLine(ErrorReport.Warning(
            Messages.T("runtime.call.function_not_invoked", Brief(fn)), spot));
    }

    private static string Brief(FunctionVal fn)
    {
        var sb = new System.Text.StringBuilder(80);
        var gap = false;
        foreach (var c in fn.ToString())
        {
            if (char.IsWhiteSpace(c)) { gap = sb.Length > 0; continue; }
            if (sb.Length >= 80) { sb.Append('…'); break; }
            if (gap) { sb.Append(' '); gap = false; }
            sb.Append(c);
        }

        return sb.ToString();
    }
}
