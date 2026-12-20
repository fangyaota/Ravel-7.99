namespace Ravel.Runtime;

public partial class Interpreter
{
    private void RecordReference(string path)
    {

        if (_loading.Count > 0 && _refsByPath.TryGetValue(_loading.Peek(), out var list))
        {
            list.Add(path);
            return;
        }

        for (Frame? f = _top; f != null; f = f.Parent)
            if (f is CodeFrame { ControlData: RavelControlState state })
            {
                state.Module.ReferencePaths.Add(path);
                return;
            }

        GlobalModule().ReferencePaths.Add(path);
    }

    public IReadOnlyList<ModuleVal> ResolveReferences(ModuleVal mv)
    {
        var found = new List<ModuleVal>();
        foreach (var p in mv.ReferencePaths)
        {
            var hits = FindModuleFiles(p);
            found.Add(hits.Count == 1 && _moduleByPath.TryGetValue(hits[0].Full, out var m)
                ? m : GlobalModule());
        }

        return found;
    }

    private ModuleVal GlobalModule()
        => _globalModule ??= new ModuleVal("<global>", _global) { Owner = this };

    private List<(string Written, string Full)> FindModuleFiles(string path)
    {
        var refs = new List<string>();
        refs.AddRange(ReferencesPath.Elements.Select(e => As<StringVal>(e, Messages.T("runtime.what.references_element")).Value));
        refs.AddRange(ModuleSearchPath.Defaults);

        var hits = new List<(string Written, string Full)>();
        foreach (var candidate in new[] { path, path + ".rav", path + ".rava", path + ".ravc", path + ".dll" })
            foreach (var d in refs)
            {
                var p = Path.Combine(d, candidate);
                if (!File.Exists(p))
                {
                    if (!path.EndsWith(".ravc", StringComparison.OrdinalIgnoreCase)) continue;
                    var dir = Path.GetDirectoryName(candidate) ?? "";
                    p = Path.Combine(d, dir, "__ravelcache__", Path.GetFileName(candidate));
                    if (!File.Exists(p)) continue;
                }
                hits.Add((candidate, Path.GetFullPath(p)));
                break;
            }

        return hits;
    }

    private string? ResolveModulePath(string path)
    {
        var hits = FindModuleFiles(path);
        if (hits.Count == 0) return null;
        if (hits.Count == 1) return hits[0].Full;

        throw new RuntimeException(
            Messages.T("runtime.module.ambiguous_import", path, string.Join(" ", hits.Select(h => "`" + h.Written + "`"))), ErrorKind.Io);
    }

    private BcChunk? LoadModuleAst(string path)
    {
        var full = ResolveModulePath(path);
        if (full == null) throw new RuntimeException(Messages.T("runtime.module.file_not_found", path), ErrorKind.Io);
        if (_loading.Contains(full)) throw new RuntimeException(Messages.T("runtime.module.circular_import", path));
        if (_loaded.Contains(full)) return null;
        _loaded.Add(full);

        try
        {
            if (full.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    PluginLoader.Load(this, LoadPluginAssembly(full), _global, _modules);
                }
                catch (Exception e) when (e is not RuntimeException)
                {
                    throw new RuntimeException(Messages.T("runtime.module.bad_plugin", path, e.Message), ErrorKind.Io);
                }

                return null;
            }

            return ParseLibBlock(full, MoreControlFlow);
        }
        catch
        {
            _loaded.Remove(full);
            throw;
        }
    }

    private static System.Reflection.Assembly LoadPluginAssembly(string full)
    {
        var name = Path.GetFileNameWithoutExtension(full);
        foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
            if (string.Equals(loaded.GetName().Name, name, StringComparison.OrdinalIgnoreCase))
                return loaded;

        return System.Reflection.Assembly.LoadFrom(full);
    }

    internal ModuleVal EnterModuleBlock(string name, Scope into)
    {
        if (name.Length == 0) return ModuleVal.WithOwnTable("", into, this);

        if (!_modules.TryGetValue(name, out var mv))
        {
            mv = ModuleVal.WithOwnTable(name, into, this);
            _modules[name] = mv;
        }

        mv.Owner = this;
        into.DefineOrReplace(name, mv);
        if (_loading.Count > 0)
        {
            mv.ReferencePaths = _refsByPath.TryGetValue(_loading.Peek(), out var acc) ? acc : [];
            _moduleByPath.TryAdd(_loading.Peek(), mv);
        }
        return mv;
    }

}
