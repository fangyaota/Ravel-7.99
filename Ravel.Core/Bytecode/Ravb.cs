namespace Ravel.Runtime;

using System.Globalization;
using System.Numerics;
using System.Text;

internal sealed class DecompileException(string message) : Exception(message);

internal sealed record RavbData(RuntimeValue[] Consts, string[] Names, BcIns[] Code, int RootEnd, int[] Lines, int[] Cols);

internal static class Ravb
{
    internal static bool TryParse(string text, out RavbData data, out string error)
    {
        try
        {
            data = Parse(text);
            error = "";
            return true;
        }
        catch (DecompileException e)
        {
            data = new RavbData([], [], [], 0, [], []);
            error = e.Message;
            return false;
        }
    }

    internal static bool TryParseInstructions(string text, RuntimeValue[] consts, string[] names, out RavbData data, out string error)
    {
        try
        {
            var code = new List<BcIns>();
            var lines = new List<int>();
            var cols = new List<int>();
            var textLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (var raw in textLines)
            {
                var line = raw.TrimEnd();
                if (line.Length == 0) continue;
                if (line.StartsWith("────", StringComparison.Ordinal)) continue;
                if (line.StartsWith("---", StringComparison.Ordinal)) continue;
                if (line.StartsWith("!!", StringComparison.Ordinal))
                    throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line[2..].Trim()));
                if (!char.IsWhiteSpace(line[0]) && !char.IsDigit(line[0]))
                    throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
                var hash = line.IndexOf('#');
                var head = hash >= 0 ? line[..hash] : line;
                if (head.Trim().Length == 0) continue;
                var ins = ParseInstruction(head, code.Count, line, out var lineNo, out var colNo);
                code.Add(ins);
                lines.Add(lineNo);
                cols.Add(colNo);
            }
            if (code.Count == 0)
                throw new DecompileException(Messages.T("runtime.decompile.bad_dump", "指令表"));
            data = new RavbData(consts, names, [.. code], RootEndOf(code), [.. lines], [.. cols]);
            error = "";
            return true;
        }
        catch (DecompileException e)
        {
            data = new RavbData([], [], [], 0, [], []);
            error = e.Message;
            return false;
        }
    }

    private static BcIns ParseInstruction(string head, int expected, string line, out int lineNo, out int colNo)
    {
        var at = 0;
        var number = ReadInt(head, ref at);
        if (number != expected)
            throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
        SkipSpaces(head, ref at);
        var locStart = at;
        while (at < head.Length && (char.IsDigit(head[at]) || head[at] == ':')) at++;
        if (at == locStart)
            throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
        var loc = head[locStart..at];
        var colon = loc.IndexOf(':');
        if (colon < 0
            || !int.TryParse(loc[..colon], NumberStyles.Integer, CultureInfo.InvariantCulture, out lineNo)
            || !int.TryParse(loc[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out colNo))
            throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
        SkipSpaces(head, ref at);
        var parts = head[at..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is 0 or > 3)
            throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
        if (!Enum.TryParse<BcOp>(parts[0], false, out var op) || !Enum.IsDefined(op))
            throw new DecompileException(Messages.T("runtime.decompile.bad_op", parts[0]));
        var a = 0;
        var b = 0;
        if (parts.Length >= 2 && !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out a))
            throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
        if (parts.Length >= 3 && !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out b))
            throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
        return new BcIns(op, a, b);
    }

    private static int RootEndOf(List<BcIns> code)
    {
        var rootEnd = code.Count;
        for (var i = 0; i < code.Count; i++)
        {
            var ins = code[i];
            if (ins.Op is not (BcOp.MkBlk or BcOp.MkCode)) continue;
            var start = i + 1 + ins.A;
            if (start >= 0 && start < rootEnd) rootEnd = start;
        }
        return rootEnd;
    }

    private static RavbData Parse(string text)
    {
        var consts = new List<RuntimeValue>();
        var names = new List<string>();
        var code = new List<BcIns>();
        var lines = new List<int>();
        var cols = new List<int>();
        var section = 0;
        var sawCode = false;
        var textLines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        foreach (var raw in textLines)
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) continue;
            if (line.StartsWith("────", StringComparison.Ordinal)) continue;
            if (line.StartsWith("---", StringComparison.Ordinal))
            {
                if (line.Contains("常量表", StringComparison.Ordinal)) section = 1;
                else if (line.Contains("名字表", StringComparison.Ordinal)) section = 2;
                else if (line.Contains("指令表", StringComparison.Ordinal)) { section = 3; sawCode = true; }
                continue;
            }
            if (line.StartsWith("!!", StringComparison.Ordinal))
                throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line[2..].Trim()));
            if (section == 1 || section == 2)
            {
                var pos = 0;
                var index = ReadInt(line, ref pos);
                if (index != (section == 1 ? consts.Count : names.Count))
                    throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
                var value = line[pos..].TrimStart();
                if (value.Length == 0)
                    throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
                if (section == 1) consts.Add(ParseConst(value));
                else names.Add(value);
                continue;
            }
            if (section != 3) continue;

            var hash = line.IndexOf('#');
            var head = hash >= 0 ? line[..hash] : line;
            var at = 0;
            var number = ReadInt(head, ref at);
            if (number != code.Count)
                throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
            SkipSpaces(head, ref at);
            var locStart = at;
            while (at < head.Length && (char.IsDigit(head[at]) || head[at] == ':')) at++;
            if (at == locStart)
                throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
            var loc = head[locStart..at];
            var colon = loc.IndexOf(':');
            if (colon < 0
                || !int.TryParse(loc[..colon], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lineNo)
                || !int.TryParse(loc[(colon + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var colNo))
                throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
            SkipSpaces(head, ref at);
            var parts = head[at..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length is 0 or > 3)
                throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
            if (!Enum.TryParse<BcOp>(parts[0], false, out var op) || !Enum.IsDefined(op))
                throw new DecompileException(Messages.T("runtime.decompile.bad_op", parts[0]));
            var a = 0;
            var b = 0;
            if (parts.Length >= 2 && !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out a))
                throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
            if (parts.Length >= 3 && !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out b))
                throw new DecompileException(Messages.T("runtime.decompile.bad_dump", line));
            code.Add(new BcIns(op, a, b));
            lines.Add(lineNo);
            cols.Add(colNo);
        }

        if (!sawCode)
            throw new DecompileException(Messages.T("runtime.decompile.bad_dump", "指令表"));
        var rootEnd = RootEndOf(code);
        return new RavbData([.. consts], [.. names], [.. code], rootEnd, [.. lines], [.. cols]);
    }

    private static int ReadInt(string s, ref int pos)
    {
        SkipSpaces(s, ref pos);
        var start = pos;
        while (pos < s.Length && char.IsDigit(s[pos])) pos++;
        if (pos == start)
            throw new DecompileException(Messages.T("runtime.decompile.bad_dump", s));
        return int.Parse(s[start..pos], CultureInfo.InvariantCulture);
    }

    private static void SkipSpaces(string s, ref int pos)
    {
        while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++;
    }

    private static RuntimeValue ParseConst(string text)
    {
        if (text == "()") return VoidVal.Instance;
        if (text == "true") return BoolVal.True;
        if (text == "false") return BoolVal.False;
        if (text == "NaN") return new RealVal(double.NaN);
        if (text is "Inf" or "Infinity") return new RealVal(double.PositiveInfinity);
        if (text is "-Inf" or "-Infinity") return new RealVal(double.NegativeInfinity);
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
            return new StringVal(Unescape(text[1..^1]));
        if (text.Length >= 3 && text[0] == '\'' && text[^1] == '\'')
        {
            var value = Unescape(text[1..^1]);
            if (value.Length != 1)
                throw new DecompileException(Messages.T("runtime.decompile.bad_const", text));
            return new CharVal(value[0]);
        }
        if (text.Length >= 2 && text[^1] == 'n'
            && BigInteger.TryParse(text[..^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var big))
            return new BigIntVal(big);
        if ((text.Contains('.') || text.Contains('E') || text.Contains('e'))
            && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var real))
            return new RealVal(real);
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
            return IntVal.Of(i);
        throw new DecompileException(Messages.T("runtime.decompile.bad_const", text));
    }

    private static string Unescape(string s)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\')
            {
                sb.Append(s[i]);
                continue;
            }
            if (++i >= s.Length)
                throw new DecompileException(Messages.T("runtime.decompile.bad_const", s));
            sb.Append(s[i] switch
            {
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                '0' => '\0',
                '\\' => '\\',
                '"' => '"',
                '\'' => '\'',
                _ => s[i],
            });
        }
        return sb.ToString();
    }
}
