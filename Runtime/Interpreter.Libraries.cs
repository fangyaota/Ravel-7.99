namespace Ravel.Runtime;

public partial class Interpreter
{
    private sealed record LibraryEntry(string Path, string Name, List<string> Modules, HashSet<string> Names);

    private string _libraryKey = "";
    private List<LibraryEntry>? _libraries;

    // 扫描根目录：ReferencesPath 里列出的目录，再接默认搜索路径。
    private List<string> LibraryDirs()
    {
        var dirs = new List<string>();
        foreach (var e in ReferencesPath.Elements)
            if (e is StringVal s && s.Value.Length > 0 && !dirs.Contains(s.Value))
                dirs.Add(s.Value);
        foreach (var d in ModuleSearchPath.Defaults)
            if (!dirs.Contains(d))
                dirs.Add(d);
        return dirs;
    }

    // 扫描结果按目录清单缓存；ReferencesPath 一变，键就变，下次用到时重扫。
    private List<LibraryEntry> Libraries()
    {
        var dirs = LibraryDirs();
        var key = string.Join("\n", dirs);
        if (_libraries != null && key == _libraryKey) return _libraries;
        _libraryKey = key;

        var list = new List<LibraryEntry>();
        var seen = new HashSet<string>();
        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*.rav"))
            {
                var full = Path.GetFullPath(file);
                if (!seen.Add(full)) continue;
                string text;
                try { text = File.ReadAllText(full); } catch { continue; }
                var lib = Attributes.LeadingValue(text, "Library");
                if (string.IsNullOrEmpty(lib)) continue;
                var (modules, names) = ScanLibrary(text, full);
                list.Add(new LibraryEntry(full, lib!, modules, names));
            }
        }

        _libraries = list;
        return list;
    }

    private static (List<string> Modules, HashSet<string> Names) ScanLibrary(string text, string file)
    {
        var modules = new List<string>();
        var names = new HashSet<string>();
        try
        {
            var program = Parser.ParseSourceUnlowered(text, file, Parser.DeclaresMoreControlFlow(text));
            foreach (var stmt in program.Statements) CollectLibraryNames(stmt, modules, names);
        }
        catch
        {
            // 扫不动的文件跳过；真要用它时加载会报出原来的错。
        }
        return (modules, names);
    }

    private static void CollectLibraryNames(Statement stmt, List<string> modules, HashSet<string> names)
    {
        if (stmt is VarDefinition top && !top.Name.StartsWith("_", StringComparison.Ordinal))
        {
            names.Add(top.Name);
            return;
        }
        if (stmt is not ExpressionStatement { Expr: CallExpr outer }) return;
        if (outer.Argument is not BlockExpr block) return;
        if (outer.Function is not CallExpr inner) return;
        if (inner.Function is not IdentifierExpr { Name: "Ravel" }) return;
        if (inner.Argument is not StringLiteral name) return;
        if (!modules.Contains(name.Value)) modules.Add(name.Value);
        foreach (var body in block.Statements)
            if (body is VarDefinition v && !v.Name.StartsWith("_", StringComparison.Ordinal))
                names.Add(v.Name);
    }

    // name 是不是某个库的名字（属性名或模块名），或者是某个库导出的名字。
    private LibraryEntry? FindLibrary(string name, out bool exported)
    {
        exported = false;
        foreach (var lib in Libraries())
        {
            if (lib.Name == name || lib.Modules.Contains(name)) return lib;
            if (lib.Names.Contains(name))
            {
                exported = true;
                return lib;
            }
        }
        return null;
    }

    private bool TryAutoImport(NodeFrame nf, string name)
    {
        var lib = FindLibrary(name, out var exported);
        if (lib == null) return false;

        nf.Phase = 1;
        var moduleList = new ListVal(lib.Modules.Select(m => (RuntimeValue)new StringVal(m)).ToList());
        _top = new ControlFrame(
            ControlKind.AutoImport,
            RList<RuntimeValue>.Empty.Add(new StringVal(lib.Path)).Add(moduleList).Add(new BoolVal(exported)),
            VoidVal.Instance)
        {
            Parent = nf,
            Scope = nf.Scope,
            CallSite = nf.CallSite
        };
        return true;
    }
}
