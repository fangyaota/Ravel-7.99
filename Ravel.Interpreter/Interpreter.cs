namespace Ravel.Runtime;

using System.IO;

public partial class Interpreter : IInterpreter
{
    public Scope GlobalScope => _global;

    public bool SawScopedUse { get; set; }

    public int HasTraitMemoVersion { get; set; } = -1;
    public Dictionary<(ObjectVal Cls, ObjectVal Trait), bool> HasTraitMemo { get; } = [];

    private readonly Scope _global;

    public Scope CurrentScope { get; set; }

    public IReadOnlyList<string> ScriptArgs { get; }

    private ListVal _referencesPath = new ListVal([]) { Const = true };

    internal ListVal ReferencesPath => _referencesPath;

    internal void SetReferencesPath(RuntimeValue value)
    {
        if (value is not ListVal lv)
            throw new RuntimeException(Messages.T("runtime.builtin.references_path_needs_list", value.Type), ErrorKind.Argument);
        var items = new List<RuntimeValue>(lv.Elements.Count);
        foreach (var e in lv.Elements)
        {
            if (e is not StringVal)
                throw new RuntimeException(Messages.T("runtime.builtin.references_path_needs_string", e.Type), ErrorKind.Argument);
            items.Add(e);
        }
        _referencesPath = new ListVal(items) { Const = true };
    }

    public bool WarnForgotCall { get; set; }

    public bool MoreControlFlow { get; set; } = true;

    static Interpreter()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        BuiltinClasses.ByteCodesParser = text => BytecodeInstructions.ParseByteCodes(text, "<bytecodes>");
    }

    private void RegisterBuiltins()
    {
        var module = ModuleVal.WithOwnTable("System", _global, this);
        SysModule.Fill(this, module.Scope);
        _modules["System"] = module;
        _global.Define("System", module);
    }

    public Interpreter(IEnumerable<string>? scriptArgs = null)
    {
        ScriptArgs = scriptArgs is null ? [] : [.. scriptArgs];
        _global = new Scope();
        CurrentScope = _global;
        BuiltinClasses.ResetUserTypes();
        RegisterBuiltins();
        LoadPrelude();
    }

    public static Interpreter CreateIsolated()
    {
        (List<ClassVal> Types, int Builtin)? saved = RuntimeHost.Current is null ? null : BuiltinClasses.SnapshotAllTypes();
        var interpreter = new Interpreter();
        if (saved is { } snapshot)
            BuiltinClasses.RestoreAllTypes(snapshot.Types, snapshot.Builtin);
        return interpreter;
    }

    private readonly Dictionary<string, ModuleVal> _modules = [];
    private readonly Dictionary<string, ModuleVal> _moduleByPath = [];
    private ModuleVal? _globalModule;
    private readonly Dictionary<string, List<string>> _refsByPath = [];
    private readonly Dictionary<string, RuntimeValue> _moduleResults = [];
    private readonly HashSet<string> _loaded = [];
    private readonly Stack<string> _loading = new();
    internal readonly HashSet<Scope> UnsafeScopes = [];

    public bool IsUnsafe
    {
        get
        {
            for (var s = CurrentScope; s != null; s = s.Parent)
                if (UnsafeScopes.Contains(s)) return true;
            return false;
        }
    }

    private static readonly Dictionary<(string Path, bool Flow), BcChunk> _libBlocks = [];

    private static BcChunk ParseLibBlock(string path, bool commandLineFlow)
    {
        var ext = Path.GetExtension(path);
        if (ext.Equals(".ravc", StringComparison.OrdinalIgnoreCase))
        {
            if (_libBlocks.TryGetValue((path, commandLineFlow), out var loaded)) return loaded;
            var file = Ravc.TryReadRaw(path)
                ?? throw new RuntimeException(Messages.T("runtime.module.bad_ravc", path), ErrorKind.Io);
            file.Chunk.Source = path;
            return _libBlocks[(path, commandLineFlow)] = file.Chunk;
        }

        var text = File.ReadAllText(path);
        var flow = commandLineFlow || Parser.DeclaresMoreControlFlow(text);
        if (_libBlocks.TryGetValue((path, flow), out var hit)) return hit;

        BcChunk chunk;
        if (ext.Equals(".rava", StringComparison.OrdinalIgnoreCase))
        {
            var program = Parser.ParseSourceUnlowered(text, path, flow);
            var block = new BlockExpr(program.Statements) { Line = 1, Column = 1, Source = path };
            chunk = BcCompiler.Compile(block);
        }
        else if (Ravc.TryLoad(path, text, flow) is { } cached)
        {
            chunk = cached.Chunk;
        }
        else
        {
            var block = Parser.ParseBlock(text, path, flow);
            chunk = BcCompiler.Compile(block);
            Ravc.Save(path, text, flow, chunk);
        }
        chunk.Source ??= path;

        return _libBlocks[(path, flow)] = chunk;
    }

    private void LoadPrelude()
    {
        foreach (var d in ModuleSearchPath.Defaults)
        {
            var p = Path.Combine(d, "prelude.rav");
            if (!File.Exists(p)) continue;

            var text = File.ReadAllText(p);
            var flow = Parser.DeclaresMoreControlFlow(text);
            if (Ravc.TryLoad(p, text, flow) is { } cached)
            {
                RunStack(null, cached.Chunk);
                return;
            }

            var program = Parser.ParseSource(text, p, flow);
            var root = new BlockExpr(program.Statements) { Line = 1, Column = 1, Source = program.Source };
            var chunk = BcCompiler.Compile(root);
            Ravc.Save(p, text, flow, chunk);
            RunStack(program, chunk);
            return;
        }

        throw new RuntimeException(
            Messages.T("runtime.module.prelude_not_found",
                       string.Join(" ", ModuleSearchPath.Defaults)), ErrorKind.Io);
    }

    public RuntimeValue Interpret(Program p) => Interpret(p, null);

    internal RuntimeValue Interpret(BcChunk chunk)
    {
        SawScopedUse = false;
        return RunStack(null, chunk);
    }

    internal RuntimeValue Interpret(Program p, BcChunk? rootChunk)
    {
        SawScopedUse = false;

        var restoreWarn = WarnForgotCall;
        if (!WarnForgotCall && DeclaresWarnIn(p.Source)) WarnForgotCall = true;
        if (WarnForgotCall) ReportCompileWarnings(p.Statements, p.Source);

        try { return RunStack(p, rootChunk); }
        finally { WarnForgotCall = restoreWarn; }
    }

    internal static Interpreter? Current => RuntimeHost.Current as Interpreter;

    private void ReportCompileWarnings(IReadOnlyList<Statement> statements, string? file)
    {
        foreach (var (line, col) in CompileWarnings.Report(statements, file))
            _warnedForgotCall.Add((file, line, col));
    }

    private static bool DeclaresWarnIn(string? path)
    {
        if (path is not { Length: > 0 } || path[0] == '<') return false;
        try
        {
            return File.Exists(path) && Parser.DeclaresWarn(File.ReadAllText(path));
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public bool CheckFieldAccess(Variable field, RuntimeValue obj)
    {
        if (!field.HasAttr(Attr.Private) && !field.HasAttr(Attr.Protected)) return true;
        var remote = field.HasAttr(Attr.Private) && field.DeclaredClass is not null
            ? field.DeclaredClass
            : null;
        var objScope = obj.MemberScope;
        var objClass = obj.Type as ClassVal;

        for (var cur = CurrentScope; cur != null; cur = cur.Parent)
        {
            if (remote is not null)
            {
                if (cur is BodyScope { Owner: var owner } && owner == remote) return true;
                if ((cur == objScope || cur.InstanceScope == objScope) && objClass == remote) return true;
                continue;
            }

            if (cur == objScope || cur.InstanceScope == objScope) return true;
            if (field.HasAttr(Attr.Protected))
            {
                var t = cur.TryLookup(ObjectVal.ThisMember);
                if (t?.Value is ObjectVal o && objClass is { } oct && o.ClassType.IsAssignableTo(oct)) return true;
            }
        }

        return false;
    }

    private bool Accepts(RuntimeValue value, ObjectVal target)
        => BuiltinClasses.Matches(this, value, target);

    public FunctionVal PropertyGetter(RuntimeValue prop, string owner)
        => (prop as PropertyVal)?.Getter ?? throw NotAProperty(prop, "getter", owner);

    internal FunctionVal PropertySetter(RuntimeValue prop, string owner)
        => (prop as PropertyVal)?.Setter ?? throw NotAProperty(prop, "setter", owner);

    public PropertyVal SlotProperty(RuntimeValue prop, string owner, string what = "getter/setter")
        => prop as PropertyVal ?? throw NotAProperty(prop, what, owner);

    private static RuntimeException NotAProperty(RuntimeValue prop, string what, string owner)
        => new(Messages.T("runtime.eval.by_value_not_property", owner, prop.Type, what));

    internal static T As<T>(RuntimeValue v, string what) where T : RuntimeValue
        => BuiltinClasses.Arg<T>(v, what);

    internal static string Show(RuntimeValue v) => v.ToString();
}
