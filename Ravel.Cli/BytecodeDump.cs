namespace Ravel.Cli;

using System.Globalization;
using System.Text;
using Ravel.Runtime;

internal static class BytecodeDump
{
    private const int IndexWidth = 3;
    private const int LocWidth = 6;
    private const int BodyWidth = 28;
    private const string OverflowGap = "  ";
    private const string CommentGap = "# ";

    public static bool Run(IReadOnlyList<string> paths, string? outDir = null)
    {
        if (paths.Count == 0)
        {
            Console.WriteLine(Messages.T("cli.bc.usage"));
            return false;
        }

        if (!PathSet.TryCollectRelative(paths, out var files)) return false;
        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));

        try { Console.OutputEncoding = new UTF8Encoding(false); }
        catch (IOException) { }
        using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));

        var sb = new StringBuilder();
        var failed = 0;
        foreach (var (file, rel) in files)
        {
            var title = "──── " + file.Replace('\\', '/') + " ────";
            string text;
            try
            {
                var src = File.ReadAllText(file);
                var flow = Parser.DeclaresMoreControlFlow(src);
                var program = Parser.ParseSource(src, file, flow);
                var root = new BlockExpr(program.Statements) { Line = 1, Column = 1, Source = program.Source };
                var chunk = BcCompiler.Compile(root);
                sb.Clear().Append(title).Append('\n');
                Render(sb, chunk);
                text = sb.ToString();
            }
            catch (Exception ex) when (ex is SyntaxException or RuntimeException)
            {
                failed++;
                text = title + "\n!! " + ErrorReport.Format(ex) + "\n";
            }

            if (outDir is null)
            {
                stdout.Write(text + "\n");
                continue;
            }

            var path = Path.Combine(outDir, Path.ChangeExtension(rel, null)! + ".ravb");
            WriteFile(path, text);
        }

        var tail = failed > 0 ? Messages.T("cli.bc.tail_failed", failed) : "";
        Console.Error.WriteLine(outDir is null
            ? Messages.T("cli.bc.summary_printed", files.Count, tail)
            : Messages.T("cli.bc.summary_dumped", files.Count, outDir.Replace('\\', '/'), tail));
        stdout.Flush();
        return failed == 0;
    }

    public static bool Compile(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            Console.WriteLine(Messages.T("cli.compile.usage"));
            return false;
        }

        if (!PathSet.TryCollectRelative(paths, out var files)) return false;
        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));

        var failed = 0;
        foreach (var (file, rel) in files)
        {
            try
            {
                var src = File.ReadAllText(file);
                var flow = Parser.DeclaresMoreControlFlow(src);
                var program = Parser.ParseSource(src, file, flow);
                var root = new BlockExpr(program.Statements) { Line = 1, Column = 1, Source = program.Source };
                var chunk = BcCompiler.Compile(root);
                Ravc.Save(file, src, flow, chunk);
                Console.WriteLine(Messages.T("cli.compile.written", Ravc.CachePath(file).Replace('\\', '/')));
            }
            catch (Exception ex) when (ex is SyntaxException or RuntimeException)
            {
                failed++;
                Console.WriteLine(Messages.T("cli.compile.failed", file.Replace('\\', '/'),
                    ErrorReport.Format(ex).Split('\n')[0]));
            }
        }
        return failed == 0;
    }

    private static void WriteFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
        Console.Error.WriteLine("  " + path.Replace('\\', '/'));
    }

    private static void Render(StringBuilder sb, BcChunk chunk)
    {
        if (chunk.Consts.Length > 0)
        {
            Heading(sb, "常量表");
            for (var i = 0; i < chunk.Consts.Length; i++)
                sb.Append(i.ToString(CultureInfo.InvariantCulture).PadLeft(IndexWidth)).Append("  ")
                    .Append(new string(' ', LocWidth + 1))
                    .Append(ShowConst(chunk.Consts[i])).Append('\n');
            sb.Append('\n');
        }

        if (chunk.Names.Length > 0)
        {
            Heading(sb, "名字表");
            for (var i = 0; i < chunk.Names.Length; i++)
                Row(sb, i, chunk.Names[i]);
            sb.Append('\n');
        }

        Heading(sb, "指令表");
        for (var i = 0; i < chunk.Code.Length; i++)
        {
            var ins = chunk.Code[i];
            var line = i < chunk.Lines.Length ? chunk.Lines[i] : 0;
            var col = i < chunk.Cols.Length ? chunk.Cols[i] : 0;
            var loc = line.ToString(CultureInfo.InvariantCulture) + ":" + col.ToString(CultureInfo.InvariantCulture);
            var value = Value(chunk, ins);
            var body = value.Length > 0 ? ins.Op + " " + value : ins.Op.ToString();
            sb.Append(i.ToString(CultureInfo.InvariantCulture).PadLeft(IndexWidth)).Append("  ")
                .Append(loc.PadRight(LocWidth)).Append(' ')
                .Append(body.Length >= BodyWidth ? body + OverflowGap : body.PadRight(BodyWidth))
                .Append(CommentGap).Append(Explain(chunk, ins, i)).Append('\n');
        }
    }

    private static void Row(StringBuilder sb, int index, string text)
    {
        sb.Append(index.ToString(CultureInfo.InvariantCulture).PadLeft(IndexWidth)).Append("  ")
            .Append(new string(' ', LocWidth + 1))
            .Append(text).Append('\n');
    }

    private static string Span(int entry, int end)
        => entry.ToString(CultureInfo.InvariantCulture) + " " + end.ToString(CultureInfo.InvariantCulture);

    private static void Heading(StringBuilder sb, string title)
    {
        const int width = 64;
        var text = " " + title + " ";
        var pad = (width - DisplayWidth(text)) / 2;
        var right = width - DisplayWidth(text) - pad;
        sb.Append('-', pad).Append(text).Append('-', right).Append('\n');
    }

    private static int DisplayWidth(string s)
    {
        var n = 0;
        foreach (var ch in s) n += ch > 0x7f ? 2 : 1;
        return n;
    }

    private static string Name(BcChunk c, int i) => i >= 0 && i < c.Names.Length ? c.Names[i] : "#" + i;

    private static string Value(BcChunk c, BcIns ins)
    {
        switch (ins.Op)
        {
            case BcOp.LdCst:
                return ins.A.ToString(CultureInfo.InvariantCulture);
            case BcOp.Load:
            case BcOp.Assign:
            case BcOp.GetMbr:
            case BcOp.CalMbr:
            case BcOp.Reject:
            case BcOp.GetSlV:
            case BcOp.GetSlM:
            case BcOp.MkRng:
            case BcOp.MkList:
            case BcOp.MkSet:
            case BcOp.MkDict:
                return ins.A.ToString(CultureInfo.InvariantCulture);
            case BcOp.SetMbr:
            case BcOp.ChkMbr:
            case BcOp.SetSlV:
            case BcOp.SetSlM:
            case BcOp.AsgnOp:
            case BcOp.BegMbr:
            case BcOp.MkBlk:
            case BcOp.MkCode:
            case BcOp.Define:
            case BcOp.DefLam:
                return ins.A.ToString(CultureInfo.InvariantCulture) + " " + ins.B.ToString(CultureInfo.InvariantCulture);
            case BcOp.Jmp:
            case BcOp.Arg:
            case BcOp.JmpF:
            case BcOp.SetArg:
            case BcOp.HalfCt:
                return ins.A.ToString(CultureInfo.InvariantCulture);
            default:
                return "";
        }
    }

    private static string Explain(BcChunk c, BcIns ins, int ip)
    {
        switch (ins.Op)
        {
            case BcOp.LdCst:
                return ins.A >= 0 && ins.A < c.Consts.Length ? "常量 " + ShowConst(c.Consts[ins.A]) : "常量 #" + ins.A;
            case BcOp.Load:
                return "读取变量 " + Name(c, ins.A);
            case BcOp.Define:
                return "定义变量 " + Name(c, ins.A) + DefineMods(ins.B);
            case BcOp.Assign:
                return "给变量赋值 " + Name(c, ins.A);
            case BcOp.GetMbr:
                return "读取成员 " + Name(c, ins.A);
            case BcOp.SetMbr:
                return (ins.B != 0 ? "定义成员 " : "给成员赋值 ") + Name(c, ins.A);
            case BcOp.ChkMbr:
                return (ins.B != 0 ? "准备定义成员 " : "准备给成员赋值 ") + Name(c, ins.A);
            case BcOp.Call:
                return "调用";
            case BcOp.CalMbr:
                return "调用成员 " + Name(c, ins.A);
            case BcOp.AsgnOp:
                return "复合赋值 " + Name(c, ins.A) + " " + Name(c, ins.B);
            case BcOp.BegMbr:
                return "开始复合成员赋值 " + Name(c, ins.A) + " " + Name(c, ins.B);
            case BcOp.ResMbr:
                return "继续复合成员赋值";
            case BcOp.Pop:
                return "丢弃栈顶";
            case BcOp.MkList:
                return "构造列表";
            case BcOp.MkSet:
                return "构造集合";
            case BcOp.MkDict:
                return "构造字典";
            case BcOp.MkRng:
                return "构造区间 " + ShowRange(ins.A);
            case BcOp.DefLam:
                return "定义函数 " + Name(c, ins.A) + DefineMods(ins.B);
            case BcOp.MkBlk:
                return ip > 0 && c.Code[ip - 1].Op == BcOp.DefLam
                    ? "创建函数 " + Name(c, c.Code[ip - 1].A) + " " + Span(ins.A, ins.B)
                    : "创建块 " + Span(ins.A, ins.B);
            case BcOp.MkCode:
                return "创建字节码 " + Span(ins.A, ins.B);
            case BcOp.GetSlV:
                return "读取槽位变量 " + Name(c, ins.A);
            case BcOp.GetSlM:
                return "读取槽位成员 " + Name(c, ins.A);
            case BcOp.SetSlV:
                return (ins.B != 0 ? "定义槽位变量 " : "给槽位变量赋值 ") + Name(c, ins.A);
            case BcOp.SetSlM:
                return (ins.B != 0 ? "定义槽位成员 " : "给槽位成员赋值 ") + Name(c, ins.A);
            case BcOp.Reject:
                return "抛出错误 " + Name(c, ins.A);
            case BcOp.SetAut:
                return "设置自动导入";
            case BcOp.WarnFn:
                return "检查是否忘了调用";
            case BcOp.Jmp:
                return "无条件跳转到 " + (ip + 1 + ins.A).ToString(CultureInfo.InvariantCulture);
            case BcOp.Arg:
                return "读取控制参数 " + ins.A.ToString(CultureInfo.InvariantCulture);
            case BcOp.JmpF:
                return "条件跳转到 " + (ip + 1 + ins.A).ToString(CultureInfo.InvariantCulture);
            case BcOp.Swap:
                return "交换栈顶两项";
            case BcOp.SetArg:
                return "设置控制参数 " + ins.A.ToString(CultureInfo.InvariantCulture);
            case BcOp.HalfCt:
                return "构造半成品 " + ins.A.ToString(CultureInfo.InvariantCulture);
            case BcOp.With:
                return "with 调用";
            case BcOp.Ravel:
                return "Ravel 调用";
            case BcOp.Using:
                return "using 调用";
            case BcOp.Import:
                return "自动导入";
            case BcOp.Eval:
                return "eval 调用";
            case BcOp.New:
                return "构造实例";
            case BcOp.Impl:
                return "impl 调用";
            case BcOp.Seq:
                return "序列调用";
            case BcOp.Comps:
                return "组合函数调用";
            case BcOp.Trait:
                return "trait 调用";
            case BcOp.CallCC:
                return "callcc 调用";
            case BcOp.Export:
                return "export 调用";
            case BcOp.RunBc:
                return "执行字节码";
            default:
                return ins.ToString() ?? "";
        }
    }

    private static string DefineMods(int flags)
    {
        var parts = new List<string>();
        if ((flags & DefineFlags.Preset) != 0) parts.Add("preset");
        if ((flags & DefineFlags.Named) != 0) parts.Add("named");
        foreach (var (bit, name) in DefineFlags.Attrs)
            if ((flags & bit) != 0) parts.Add(name);
        return parts.Count == 0 ? "" : " " + string.Join(" ", parts);
    }

    private static string ShowRange(int flags)
    {
        var left = (flags & BcRangeFlags.StartClosed) != 0 ? "[" : "(";
        var right = (flags & BcRangeFlags.EndClosed) != 0 ? "]" : ")";
        return left + ((flags & BcRangeFlags.HasLo) != 0 ? "?" : "") + ".." + ((flags & BcRangeFlags.HasHi) != 0 ? "?" : "") + right;
    }

    private static string ShowConst(RuntimeValue v) => v switch
    {
        VoidVal => "()",
        BoolVal b => b.Value ? "true" : "false",
        IntVal i => i.Value.ToString(CultureInfo.InvariantCulture),
        RealVal r => Ravel.Runtime.AstPrinter.RealText(r.Value),
        BigIntVal bi => bi.Value.ToString(CultureInfo.InvariantCulture) + "n",
        StringVal s => "\"" + Escape(s.Value) + "\"",
        CharVal ch => "'" + Escape(ch.Value.ToString()) + "'",
        _ => v.ToString() ?? "()",
    };

    private static string Escape(string s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s)
        {
            sb.Append(ch switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\'' => "\\'",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\0' => "\\0",
                _ => ch.ToString(),
            });
        }
        return sb.ToString();
    }
}
