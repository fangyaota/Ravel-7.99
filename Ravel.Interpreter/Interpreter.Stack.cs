namespace Ravel.Runtime;

public partial class Interpreter
{
    private const int MaxTrace = 12;

    private Frame _top = null!;
    private RuntimeValue _result = VoidVal.Instance;
    private Scope _rootScope = null!;

    private RuntimeValue RunStack(Program? p, BcChunk? rootChunk = null)
    {
        _rootScope = _global;

        _top = rootChunk is not null
            ? new CodeFrame(rootChunk) { Parent = null, Scope = _rootScope }
            : BlockFrame(new BlockExpr(p!.Statements) { Line = 1, Column = 1, Source = p!.Source }, null, _rootScope);
        _result = VoidVal.Instance;

        var prev = RuntimeHost.Current;
        RuntimeHost.Current = this;
        var loadingDepth = _loading.Count;
        try
        {
            while (_top != null) StepOnce();
            return _result;
        }
        finally
        {
            UnwindLoading(loadingDepth);
            _traceSuppress = 0;
            RuntimeHost.Current = prev;
        }
    }

    private Scope AmbientScope()
    {
        var f = _top;
        while (f is not CodeFrame && f.Parent != null) f = f.Parent;
        return f.Scope;
    }

    private void SetAmbientScope(Scope scope)
    {
        var f = _top;
        while (f is not CodeFrame && f.Parent != null) f = f.Parent;
        f.Scope = scope;
        if (f.Parent == null) _rootScope = scope;
    }

    public RuntimeValue? ActiveInstance(Scope? start, int implId)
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
            if (_top is CodeFrame cf)
                StepCode(cf);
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

    internal FunctionVal? TraceHook
    {
        get => _traceHook;
        set
        {
            _traceHook = value;
            if (value is null)
            {
                _traceSuppress = 0;
                return;
            }

            for (var f = _top; f != null; f = f.Parent)
            {
                var scope = f.Scope;
                if (f is CodeFrame frame)
                {
                    scope.LastTraceLine = frame.Line;
                    scope.LastTraceSource = frame.Chunk.Source;
                }
                else
                {
                    scope.LastTraceLine = 0;
                    scope.LastTraceSource = null;
                }
            }
        }
    }

    private FunctionVal? _traceHook;
    private int _traceSuppress;

    private bool _reporting;

    private RuntimeException? _handed;

    private void ReapLoading()
    {
        var live = 0;
        for (var f = (Frame?)_top; f != null; f = f.Parent)
            if (f is CodeFrame { ControlData: LoadingState state })
            {
                live = state.Depth + 1;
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
            string? source;
            int line, col;
            if (f is CodeFrame cf) { source = cf.Chunk.Source; (line, col) = (cf.Line, cf.Column); }
            else continue;
            if (trace.Count >= MaxTrace) continue;
            if (line == 0) continue;
            trace.Add(source is { } src ? $"{ErrorReport.ShortPath(src)}:{line}:{col}" : $"{line}:{col}");
        }

        return trace;
    }

    private static string? NearestSource(Frame top)
    {
        for (var f = top; f != null; f = f.Parent)
        {
            if (f is CodeFrame { Chunk.Source: { } src2 }) return src2;
        }
        return null;
    }

    private static (int Line, int Column) FrameSpot(Frame f) => f switch
    {
        CodeFrame cf => (cf.Line, cf.Column),
        _ => (0, 0),
    };

    private void Return(Frame f, RuntimeValue v)
    {
        _top = f.Parent == null ? null! : f.Parent.WithResult(v);
        _result = f.Parent == null ? v : _result;
    }

    private sealed record TraceSink(CodeFrame Resume, Interpreter Owner) : Frame
    {
        public override Frame WithResult(RuntimeValue v)
        {
            if (Owner._traceSuppress > 0) Owner._traceSuppress--;
            return Resume;
        }
    }

    private static readonly StringVal TraceFileKey = new("file");
    private static readonly StringVal TraceLineKey = new("line");
    private static readonly StringVal TraceColumnKey = new("column");
    private static readonly StringVal TraceScopeKey = new("scope");

    private void StartTrace(FunctionVal hook, CodeFrame cf, string source, int line, int column)
    {
        var sink = new TraceSink(cf, this) { Scope = cf.Scope };
        var ev = new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [TraceFileKey] = new StringVal(source),
            [TraceLineKey] = IntVal.Of(line),
            [TraceColumnKey] = IntVal.Of(column),
            [TraceScopeKey] = new ScopeVal(cf.Scope),
        });
        _traceSuppress++;
        try
        {
            CallInto(sink, hook, ev);
        }
        catch
        {
            if (_traceSuppress > 0) _traceSuppress--;
            throw;
        }

        if (ReferenceEquals(_top, cf) && _traceSuppress > 0) _traceSuppress--;
    }

    private static Frame Clone(Frame f)
    {
        var chain = new List<Frame>();
        for (var node = f; node != null; node = node.Parent) chain.Add(node);

        Frame? parent = null;
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            parent = chain[i] switch
            {
                CodeFrame cf => new CodeFrame(cf.Chunk)
                {
                    Parent = parent, Scope = cf.Scope, Ip = cf.Ip, End = cf.End, ImportIp = cf.ImportIp,
                    ImportResumed = cf.ImportResumed,
                    Line = cf.Line, Column = cf.Column, Stack = new List<RuntimeValue>(cf.Stack),
                    MemberState = cf.MemberState, Pending = cf.Pending,
                    ControlArgs = cf.ControlArgs, ControlData = cf.ControlData,
                },
                TraceSink ts => new TraceSink(ts.Resume, ts.Owner)
                {
                    Parent = parent, Scope = ts.Scope,
                },
                var other => throw new InvalidOperationException("未知的帧类型：" + other.GetType().Name),
            };
        }

        return parent!;
    }

    private static Frame BlockFrame(BlockExpr block, Frame? parent, Scope scope)
        => new CodeFrame(BcCompiler.Compile(block)) { Parent = parent, Scope = scope };

    private static Frame BlockFrame(BcChunk chunk, Frame? parent, Scope scope)
        => new CodeFrame(chunk) { Parent = parent, Scope = scope };

    private static Frame BlockFrame(BcChunk chunk, int entry, int end, Frame? parent, Scope scope)
        => new CodeFrame(chunk) { Parent = parent, Scope = scope, Ip = entry, End = end };

    internal void WarnForgotAt(string? source, int line, int col, RuntimeValue v)
    {
        if (!WarnForgotCall) return;
        if (v is not FunctionVal fn || fn is BoolVal or ContinuationVal) return;

        var spot = new SourceSpot(source, line, col);
        if (!_warnedForgotCall.Add((spot.File, spot.Line, spot.Column))) return;

        Console.Error.WriteLine(ErrorReport.Warning(
            Messages.T("runtime.call.function_not_invoked", Brief(fn)), spot));
    }

    private readonly HashSet<(string?, int, int)> _warnedForgotCall = [];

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
