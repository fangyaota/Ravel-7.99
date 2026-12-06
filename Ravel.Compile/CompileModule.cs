using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Ravel.Runtime;

[RavelModule("Compile")]
internal static class CompileModule
{
    [RavelFn("Cs")]
    public static RuntimeValue Cs(RuntimeValue source, RuntimeValue outPath, RuntimeValue extraRefs)
    {
        var src  = PluginKit.Text(source, "Compile.Cs 的源码").Value;
        var outp = PluginKit.PathOf(outPath, "Compile.Cs 的输出路径");
        var name = Path.GetFileNameWithoutExtension(outp);

        var tree = CSharpSyntaxTree.ParseText(src);
        var opts = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithOptimizationLevel(OptimizationLevel.Release)
            .WithDeterministic(true);

        var comp = CSharpCompilation.Create(name, [tree], References(extraRefs), opts);

        PluginKit.NeedParentDir(outp, "Compile.Cs 的输出路径");

        EmitResult result;
        var tmp = outp + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var fs = File.Create(tmp))
            {
                try { result = comp.Emit(fs); }
                catch (Exception ex)
                {
                    throw PluginKit.Fail(Messages.T("runtime.compile.crashed", name, ex.GetType().Name, ex.Message));
                }
            }

            if (!result.Success)
            {

                var errs = result.Diagnostics
                    .Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(d => "  " + d);
                throw PluginKit.Fail(Messages.T("runtime.compile.failed", name, string.Join("\n", errs)),
                                     ErrorKind.Value);
            }

            File.Move(tmp, outp, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp))
            {
                try { File.Delete(tmp); }
                catch (IOException) { }
            }
        }

        return PluginKit.Void;
    }

    private static List<MetadataReference> References(RuntimeValue extraRefs)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<MetadataReference>();

        void Add(string? loc)
        {
            if (string.IsNullOrEmpty(loc) || !File.Exists(loc)) return;
            if (!seen.Add(Path.GetFileName(loc))) return;
            list.Add(MetadataReference.CreateFromFile(loc));
        }

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
            foreach (var p in tpa.Split(Path.PathSeparator)) Add(p);
        else
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) Add(a.Location);

        Add(typeof(RuntimeValue).Assembly.Location);

        foreach (var e in PluginKit.Elements(extraRefs, "Compile.Cs 的额外引用"))
            Add(PluginKit.PathOf(e, "Compile.Cs 的额外引用"));

        return list;
    }
}
