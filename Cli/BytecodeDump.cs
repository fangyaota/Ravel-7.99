namespace Ravel.Cli;

using System.Globalization;
using System.Text;
using Ravel.Runtime;

internal static class BytecodeDump
{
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
                Render(sb, chunk, "主块", 0);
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

            var path = Path.Combine(outDir, Path.ChangeExtension(rel, null)! + ".bc.txt");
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
                Ravc.Save(file, src, flow, root, chunk);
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

    private static void Render(StringBuilder sb, BcChunk chunk, string title, int depth)
    {
        var pad = new string(' ', depth * 2);
        sb.Append(pad).Append("== ").Append(title).Append(" ==\n");
        for (var i = 0; i < chunk.Code.Length; i++)
        {
            var ins = chunk.Code[i];
            var line = i < chunk.Lines.Length ? chunk.Lines[i] : 0;
            var col = i < chunk.Cols.Length ? chunk.Cols[i] : 0;
            var loc = line.ToString(CultureInfo.InvariantCulture) + ":" + col.ToString(CultureInfo.InvariantCulture);
            sb.Append(pad).Append("  ")
                .Append(i.ToString(CultureInfo.InvariantCulture).PadLeft(3)).Append("  ")
                .Append(loc.PadRight(8)).Append(' ')
                .Append(ins.Op.ToString().PadRight(20)).Append(' ')
                .Append(Describe(chunk, ins)).Append('\n');
        }

        for (var i = 0; i < chunk.Blocks.Length; i++)
        {
            var b = chunk.Blocks[i];
            Render(sb, b.Chunk, "块 #" + i + " @ " + b.Block.Line + ":" + b.Block.Column, depth + 1);
        }

        for (var i = 0; i < chunk.Lambdas.Length; i++)
        {
            var l = chunk.Lambdas[i];
            Render(sb, l.Chunk,
                "lambda #" + i + " (" + l.Node.Param.Name + ") @ " + l.Node.Line + ":" + l.Node.Column, depth + 1);
        }
    }

    private static string Name(BcChunk c, int i) => i >= 0 && i < c.Names.Length ? c.Names[i] : "#" + i;

    private static string Describe(BcChunk c, BcIns ins)
    {
        Func<int, string> arg = i => i >= 0 && i < c.Consts.Length ? ShowConst(c.Consts[i]) : "#" + i;
        switch (ins.Op)
        {
            case BcOp.Const:
                return "值 #" + ins.A + " = " + arg(ins.A);
            case BcOp.Load:
                return "名字 #" + ins.A + " " + Name(c, ins.A);
            case BcOp.Define:
                return ins.A >= 0 && ins.A < c.Defs.Length
                    ? "定义 #" + ins.A + " " + c.Defs[ins.A].Name
                    : "定义 #" + ins.A;
            case BcOp.Assign:
                return "变量 " + Name(c, ins.A);
            case BcOp.GetMember:
                return "成员 " + Name(c, ins.A);
            case BcOp.SetMember:
            case BcOp.MemberCheck:
                return "成员 " + Name(c, ins.A) + (ins.B != 0 ? "（`:=` 定义）" : "（`=` 赋值）");
            case BcOp.CompoundAssign:
                return "变量 " + Name(c, ins.A) + " " + Name(c, ins.B) + "=";
            case BcOp.CompoundMemberBegin:
                return "成员 " + Name(c, ins.A) + " " + Name(c, ins.B) + "=";
            case BcOp.Call:
                return "调用";
            case BcOp.Pipe:
                return "管道";
            case BcOp.Pop:
                return "丢弃";
            case BcOp.MakeList:
                return "列表 " + ins.A + " 项";
            case BcOp.MakeSet:
                return "集合 " + ins.A + " 项";
            case BcOp.MakeDict:
                return "字典 " + ins.A + " 项";
            case BcOp.MakeRange:
                return ins.A >= 0 && ins.A < c.Ranges.Length
                    ? "区间 #" + ins.A + " " + ShowRange(c.Ranges[ins.A])
                    : "区间 #" + ins.A;
            case BcOp.MakeBlock:
                return ins.A >= 0 && ins.A < c.Blocks.Length
                    ? "块 #" + ins.A + " @ " + c.Blocks[ins.A].Block.Line + ":" + c.Blocks[ins.A].Block.Column
                    : "块 #" + ins.A;
            case BcOp.MakeLambda:
                return ins.A >= 0 && ins.A < c.Lambdas.Length
                    ? "lambda #" + ins.A + " (" + c.Lambdas[ins.A].Node.Param.Name + ") @ " +
                      c.Lambdas[ins.A].Node.Line + ":" + c.Lambdas[ins.A].Node.Column
                    : "lambda #" + ins.A;
            case BcOp.MakeByteCodes:
                return ins.A >= 0 && ins.A < c.Nodes.Length
                    ? "节点 #" + ins.A + " " + c.Nodes[ins.A].GetType().Name
                    : "节点 #" + ins.A;
            case BcOp.UnaryThrow:
                return "一元 " + Name(c, ins.A);
            case BcOp.SlotVar:
                return "槽位 " + Name(c, ins.A);
            case BcOp.SlotMember:
                return "成员槽位 " + Name(c, ins.A);
            case BcOp.SlotAssignVar:
                return "槽位变量 " + Name(c, ins.A) + (ins.B != 0 ? "（`:=`）" : "（`=`）");
            case BcOp.SlotAssignMember:
                return "槽位成员 " + Name(c, ins.A) + (ins.B != 0 ? "（`:=`）" : "（`=`）");
            case BcOp.Fail:
                return "失败 " + Name(c, ins.A);
            case BcOp.CompoundMemberResume:
                return "复合成员继续";
            case BcOp.SetAutoImport:
                return "设置自动导入";
            case BcOp.WarnForgot:
                return "缺调用警告";
            default:
                return ins.ToString();
        }
    }

    private static string ShowRange(BcRangeInfo r)
    {
        var left = r.StartClosed ? "[" : "(";
        var right = r.EndClosed ? "]" : ")";
        return left + (r.HasLo ? "lo" : "") + " .. " + (r.HasHi ? "hi" : "") + right;
    }

    private static string ShowConst(RuntimeValue v) => v switch
    {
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
                _ => ch.ToString(),
            });
        }
        return sb.ToString();
    }
}
