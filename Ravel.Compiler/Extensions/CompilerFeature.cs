namespace Ravel;

using System.Reflection;
using Ravel.Runtime;

public enum CompilerValueKind
{
    Any,
    Bool,
    String,
    Block,
    BlockOrString,
}

public sealed class CompilerParseContext
{
    private readonly Parser _parser;

    internal CompilerParseContext(Parser parser)
    {
        _parser = parser;
    }

    public bool GetFlag(string name) => _parser.GetFlag(name);

    public void SetFlag(string name, bool value) => _parser.SetFlag(name, value);
}

public sealed class CompilerSourceContext
{
    private readonly List<string> _loading;

    internal CompilerSourceContext(string? file, List<string> loading, int depth, SourceSpot spot)
    {
        FilePath = file;
        _loading = loading;
        Depth = depth;
        Spot = spot;
    }

    public string? FilePath { get; }

    public int Depth { get; }

    public SourceSpot Spot { get; }

    public string ResolveInclude(string value) => Attributes.ResolveIncludePath(value, FilePath, Spot);

    public bool IsLoading(string path) => _loading.Contains(path);

    public string ExpandFile(string value, string path)
    {
        if (_loading.Contains(path))
            throw new SyntaxException(Messages.T("parse.include.cycle", value), Spot);
        if (Depth >= Limits.MaxIncludeDepth)
            throw new SyntaxException(Messages.T("parse.include.too_deep", value), Spot);
        var body = File.ReadAllText(path);
        _loading.Add(path);
        try
        {
            return Attributes.ExpandText(body, path, _loading, Depth + 1);
        }
        finally
        {
            _loading.RemoveAt(_loading.Count - 1);
        }
    }
}

public sealed class CompilerCodegenContext
{
    internal readonly BcCompiler.Builder Builder;

    internal CompilerCodegenContext(BcCompiler.Builder builder)
    {
        Builder = builder;
    }

    public bool GetFlag(string name) => Builder.GetFlag(name);

    public void SetFlag(string name, bool value) => Builder.SetFlag(name, value);

    public object? GetState(string name) => Builder.GetExtensionState(name);

    public void SetState(string name, object? value) => Builder.SetExtensionState(name, value);

    public void CompileExpr(Expression expr) => Builder.CompileExpr(expr);

    public void CompileBlockBody(BlockExpr block) => Builder.CompileBody(block);

    public void CompileInlineBlock(BlockExpr block) => Builder.CompileInlineBlock(block);

    public void EmitByteCodes(AstNode node, int line, int column) => Builder.EmitMakeByteCodes(node, line, column);

    public void Emit(BcOp op, int line, int column, int a = 0, int b = 0) => Builder.Emit(op, line, column, a, b);

    public void EmitConst(RuntimeValue value, int line, int column) => Builder.EmitConst(value, line, column);

    public void EmitVoid(int line, int column) => Builder.EmitConst(VoidVal.Instance, line, column);

    public int CodeCount => Builder.Mark();

    public int Intern(string name) => Builder.Intern(name);

    public int InternConst(RuntimeValue value) => Builder.InternConst(value);

    public string? Source => Builder.Source;

    public int EmitJump(BcOp op, int line, int column) => Builder.EmitJump(op, line, column);

    public void JumpTo(int jumpIndex, int target) => Builder.JumpTo(jumpIndex, target);
}

public abstract class CompilerFeature
{
    public abstract string Name { get; }

    public virtual CompilerValueKind ValueKind => CompilerValueKind.Any;

    public virtual bool ExpandsSource => false;

    public virtual void OnParse(CompilerParseContext ctx, DirectiveExpr directive)
    {
    }

    public virtual bool OnCompileDirective(CompilerCodegenContext ctx, DirectiveExpr directive) => false;

    public virtual bool TryCompileCall(CompilerCodegenContext ctx, CallExpr call) => false;

    public virtual string? ExpandSource(CompilerSourceContext ctx, string value) => null;

    protected static bool? BoolValue(Expression? value) => value switch
    {
        IdentifierExpr { Name: "true" } => true,
        IdentifierExpr { Name: "false" } => false,
        _ => null,
    };
}

public sealed class CompilerExtensionRegistry
{
    private readonly List<CompilerFeature> _features = [];
    private readonly Dictionary<string, CompilerFeature> _byName = new(StringComparer.Ordinal);
    private readonly List<string> _errors = [];

    public IReadOnlyList<CompilerFeature> Features => _features;

    public IReadOnlyList<string> LoadErrors => _errors;

    public void Register(CompilerFeature feature)
    {
        if (string.IsNullOrWhiteSpace(feature.Name))
            throw new InvalidOperationException("compiler feature name is empty");
        if (!_byName.TryAdd(feature.Name, feature))
            throw new InvalidOperationException("duplicate compiler feature: " + feature.Name);
        _features.Add(feature);
    }

    public CompilerFeature? Find(string name) => _byName.GetValueOrDefault(name);

    public int LoadDirectory(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        var loaded = 0;
        var files = Directory.GetFiles(dir, "*.dll");
        Array.Sort(files, StringComparer.Ordinal);
        foreach (var file in files) loaded += LoadAssembly(file);
        return loaded;
    }

    public int LoadAssembly(string path)
    {
        try
        {
            return LoadAssembly(Assembly.LoadFrom(path), path);
        }
        catch (Exception ex)
        {
            _errors.Add(path + ": " + ex.Message);
            return 0;
        }
    }

    public int LoadAssembly(Assembly assembly, string? origin = null)
    {
        var loaded = 0;
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(t => t != null).ToArray()!;
        }
        catch (Exception ex)
        {
            _errors.Add((origin ?? assembly.FullName ?? "assembly") + ": " + ex.Message);
            return 0;
        }

        foreach (var type in types)
        {
            if (!type.IsClass || type.IsAbstract || !typeof(CompilerFeature).IsAssignableFrom(type)) continue;
            if (type.GetConstructor(Type.EmptyTypes) is null) continue;
            try
            {
                Register((CompilerFeature)Activator.CreateInstance(type)!);
                loaded++;
            }
            catch (Exception ex)
            {
                _errors.Add(type.FullName + ": " + ex.Message);
            }
        }

        return loaded;
    }
}

public static class CompilerExtensions
{
    private static readonly Lazy<CompilerExtensionRegistry> Default = new(CreateDefault);

    public static CompilerExtensionRegistry Registry => Default.Value;

    public static IReadOnlyList<CompilerFeature> Features => Registry.Features;

    public static CompilerFeature? Find(string name) => Registry.Find(name);

    public static bool DeclaresBool(string source, string name, bool fallback)
        => Attributes.Declares(source, name, fallback);

    public static bool DeclaresLeadingBool(string source, string name, bool fallback)
        => Attributes.DeclaresLeading(source, name, fallback);

    internal static bool TryCompileCall(BcCompiler.Builder builder, CallExpr call)
    {
        var ctx = new CompilerCodegenContext(builder);
        var list = Features;
        for (var i = 0; i < list.Count; i++)
            if (list[i].TryCompileCall(ctx, call))
                return true;
        return false;
    }

    private static CompilerExtensionRegistry CreateDefault()
    {
        var registry = new CompilerExtensionRegistry();
        registry.Register(new IncludeFeature());
        registry.Register(new LibraryFeature());
        registry.Register(new ExpandFeature());
        registry.Register(new NoLowerFeature());
        registry.Register(new WarnFeature());
        registry.Register(new MoreControlFlowFeature());
        registry.Register(new IgnoreTypesFeature());
        registry.Register(new AutoImportFeature());
        registry.Register(new AggressiveInlineFeature());
        registry.Register(new InlineFeature());

        foreach (var dir in ExtensionDirectories())
            registry.LoadDirectory(dir);
        return registry;
    }

    private static IEnumerable<string> ExtensionDirectories()
    {
        var dirs = new List<string>();
        var env = Environment.GetEnvironmentVariable("RAVEL_COMPILER_EXTENSIONS");
        if (!string.IsNullOrEmpty(env))
        {
            foreach (var part in env.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                dirs.Add(part);
        }
        dirs.Add(Path.Combine(AppContext.BaseDirectory, "compiler-extensions"));
        dirs.Add(Path.Combine(Directory.GetCurrentDirectory(), "compiler-extensions"));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dir in dirs)
        {
            string full;
            try { full = Path.GetFullPath(dir); } catch { continue; }
            if (seen.Add(full)) yield return full;
        }
    }
}
