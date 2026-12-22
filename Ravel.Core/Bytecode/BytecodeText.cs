namespace Ravel.Runtime;

using System.Globalization;
using System.Text;

internal static class BytecodeText
{
    private const int IndexWidth = 3;
    private const int LocWidth = 6;
    private const int BodyWidth = 28;
    private const string OverflowGap = "  ";
    private const string CommentGap = "# ";

    internal static string Render(BcChunk chunk)
    {
        var sb = new StringBuilder();
        Write(sb, chunk);
        return sb.ToString();
    }

    internal static void Write(StringBuilder sb, BcChunk chunk)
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
            AppendInstruction(sb, chunk, i);
    }

    private static void AppendInstruction(StringBuilder sb, BcChunk chunk, int i)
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

    internal static BcChunk Project(BcChunk chunk, int entry, int end)
    {
        var length = chunk.Code.Length;
        entry = Math.Clamp(entry, 0, length);
        end = Math.Clamp(end, entry, length);
        var ranges = new List<(int Start, int End)> { (entry, end) };
        var seen = new HashSet<(int, int)> { (entry, end) };
        for (var r = 0; r < ranges.Count; r++)
        {
            var (a, b) = ranges[r];
            for (var i = a; i < b; i++)
            {
                var ins = chunk.Code[i];
                if (ins.Op is not (BcOp.MkBlk or BcOp.MkCode)) continue;
                var targetEntry = i + 1 + ins.A;
                var targetEnd = i + 1 + ins.B;
                if (targetEntry < 0 || targetEnd < targetEntry || targetEnd > length) continue;
                if (targetEntry >= entry && targetEnd <= end) continue;
                if (!seen.Add((targetEntry, targetEnd))) continue;
                ranges.Add((targetEntry, targetEnd));
            }
        }

        var starts = new int[ranges.Count];
        var total = 0;
        for (var i = 0; i < ranges.Count; i++)
        {
            starts[i] = total;
            total += ranges[i].End - ranges[i].Start;
        }
        var map = new Dictionary<(int, int), (int, int)>();
        for (var i = 0; i < ranges.Count; i++)
            map[ranges[i]] = (starts[i], starts[i] + ranges[i].End - ranges[i].Start);

        var code = new BcIns[total];
        var lines = new int[total];
        var cols = new int[total];
        for (var i = 0; i < ranges.Count; i++)
        {
            var (a, b) = ranges[i];
            var offset = starts[i] - a;
            for (var j = a; j < b; j++)
            {
                var dst = j + offset;
                var ins = chunk.Code[j];
                if (ins.Op is BcOp.MkBlk or BcOp.MkCode)
                {
                    var targetEntry = j + 1 + ins.A;
                    var targetEnd = j + 1 + ins.B;
                    if (map.TryGetValue((targetEntry, targetEnd), out var moved))
                        ins = new BcIns(ins.Op, moved.Item1 - (dst + 1), moved.Item2 - (dst + 1));
                }
                code[dst] = ins;
                lines[dst] = j < chunk.Lines.Length ? chunk.Lines[j] : 0;
                cols[dst] = j < chunk.Cols.Length ? chunk.Cols[j] : 0;
            }
        }

        return new BcChunk
        {
            Source = chunk.Source,
            RootEnd = ranges[0].End - ranges[0].Start,
            Code = code,
            Lines = lines,
            Cols = cols,
            Consts = chunk.Consts,
            Names = chunk.Names,
        };
    }

    internal static string Text(ByteCodesVal value)
        => Render(Project(value.Chunk, value.Entry, value.End)).TrimEnd('\n');

    internal static string[] InstructionLines(ByteCodesVal value)
    {
        var chunk = Project(value.Chunk, value.Entry, value.End);
        var rows = new string[chunk.Code.Length];
        var sb = new StringBuilder();
        for (var i = 0; i < chunk.Code.Length; i++)
        {
            sb.Clear();
            AppendInstruction(sb, chunk, i);
            if (sb.Length > 0 && sb[^1] == '\n') sb.Length--;
            rows[i] = sb.ToString();
        }
        return rows;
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
                    ? "创建函数 " + Name(c, c.Code[ip - 1].A) + " " + Span(ip + 1 + ins.A, ip + 1 + ins.B)
                    : "创建块 " + Span(ip + 1 + ins.A, ip + 1 + ins.B);
            case BcOp.MkCode:
                return "创建字节码 " + Span(ip + 1 + ins.A, ip + 1 + ins.B);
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
        RealVal r => NumberText.RealText(r.Value),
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
