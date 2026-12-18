namespace Ravel;

using Ravel.Runtime;

// #[名字 = 值] 的位置、取值，以及 #[Include = 路径] 的文本插入。
public static class Attributes
{
    public readonly record struct Span(int Start, int Length, string Inner);

    private const int MaxDepth = 32;

    public static List<Span> Scan(string source)
    {
        var spans = new List<Span>();
        var i = 0;
        while (i < source.Length)
        {
            var c = source[i];
            if (c == '"')
            {
                i = SkipString(source, i);
                continue;
            }

            if (c == '\'')
            {
                i = SkipCharOrQuote(source, i);
                continue;
            }

            if (c == '#')
            {
                if (i + 1 < source.Length && source[i + 1] == '[')
                {
                    var end = FindAttributeEnd(source, i + 2);
                    if (end >= 0)
                    {
                        spans.Add(new Span(i, end + 1 - i, source[(i + 2)..end].Trim()));
                        i = end + 1;
                        continue;
                    }

                    i++;
                    continue;
                }

                while (i < source.Length && source[i] != '\n') i++;
                continue;
            }

            i++;
        }

        return spans;
    }

    // 从 '[' 之后找配对的 ']'；跳过字符串与字符字面量，嵌套的 [] 按层计数，不跨行。
    public static int FindAttributeEnd(string source, int start)
    {
        var depth = 0;
        var i = start;
        while (i < source.Length)
        {
            var c = source[i];
            if (c == '\n') return -1;
            if (c == '"') { i = SkipString(source, i); continue; }
            if (c == '\'') { i = SkipCharOrQuote(source, i); continue; }
            if (c == '[') { depth++; i++; continue; }
            if (c == ']')
            {
                if (depth == 0) return i;
                depth--;
                i++;
                continue;
            }

            i++;
        }

        return -1;
    }

    public static bool TrySplit(string inner, out string name, out string value)
    {
        var eq = inner.IndexOf('=');
        if (eq < 0)
        {
            name = inner.Trim();
            value = "";
            return name.Length > 0;
        }

        name = inner[..eq].Trim();
        value = inner[(eq + 1)..].Trim();
        if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            value = value[1..^1];
        return name.Length > 0;
    }

    public static bool Declares(string source, string name, bool fallback)
    {
        foreach (var span in Scan(source))
        {
            if (!TrySplit(span.Inner, out var got, out var value) || got != name) continue;
            if (value == "true") return true;
            if (value == "false") return false;
        }

        return fallback;
    }

    // 只看文件开头那一串属性与注释；遇到第一行代码就停。
    public static bool DeclaresLeading(string source, string name, bool fallback)
    {
        foreach (var raw in source.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line[0] == '#')
            {
                if (line.Length > 1 && line[1] == '[')
                {
                    var end = line.IndexOf(']');
                    if (end > 0 && TrySplit(line[2..end], out var got, out var value) && got == name)
                        return value == "true";
                }

                continue;
            }

            if (line.StartsWith("Ravel", StringComparison.Ordinal)) continue;
            break;
        }

        return fallback;
    }

    // 文件开头那串属性里取某个属性的值（去掉两端引号）；没有就是 null。
    public static string? LeadingValue(string source, string name)
    {
        foreach (var raw in source.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line[0] == '#')
            {
                if (line.Length > 1 && line[1] == '[')
                {
                    var end = line.IndexOf(']');
                    if (end > 0 && TrySplit(line[2..end], out var got, out var value) && got == name)
                        return value;
                }
                continue;
            }
            if (line.StartsWith("Ravel", StringComparison.Ordinal)) continue;
            break;
        }
        return null;
    }

    public static string Expand(string source, string? file)
        => Expand(source, file, [], 0);

    private static string Expand(string source, string? file, List<string> loading, int depth)
    {
        var spans = Scan(source);
        if (spans.Count == 0) return source;

        var text = new System.Text.StringBuilder();
        var at = 0;
        foreach (var span in spans)
        {
            if (!TrySplit(span.Inner, out var name, out var value) || name != "Include") continue;

            var spot = Spot(source, span.Start, file);
            var path = Resolve(value, file, spot);
            if (loading.Contains(path))
                throw new SyntaxException(Messages.T("parse.include.cycle", value), spot);
            if (depth >= MaxDepth)
                throw new SyntaxException(Messages.T("parse.include.too_deep", value), spot);

            var body = File.ReadAllText(path);
            text.Append(source, at, span.Start - at);
            text.Append('\n');
            loading.Add(path);
            text.Append(Expand(body, path, loading, depth + 1));
            loading.RemoveAt(loading.Count - 1);
            text.Append('\n');
            at = span.Start + span.Length;
        }

        text.Append(source, at, source.Length - at);
        return text.ToString();
    }

    private static SourceSpot Spot(string source, int at, string? file)
    {
        var line = 1;
        var col = 1;
        for (var i = 0; i < at && i < source.Length; i++)
        {
            if (source[i] == '\n') { line++; col = 1; }
            else col++;
        }

        return new SourceSpot(file, line, col);
    }

    private static string Resolve(string value, string? file, SourceSpot spot)
    {
        var candidates = new List<string>();
        if (Path.IsPathRooted(value))
            candidates.Add(value);
        else
        {
            if (!string.IsNullOrEmpty(file))
                candidates.Add(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file)) ?? ".", value));
            candidates.Add(value);
            candidates.Add(Path.Combine("lib", value));
        }

        foreach (var candidate in candidates)
            if (File.Exists(candidate))
                return Path.GetFullPath(candidate);

        throw new SyntaxException(Messages.T("parse.include.not_found", value), spot);
    }

    private static int SkipString(string source, int i)
    {
        if (i + 2 < source.Length && source[i + 1] == '"' && source[i + 2] == '"')
        {
            var close = source.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
            return close < 0 ? source.Length : close + 3;
        }

        i++;
        while (i < source.Length)
        {
            if (source[i] == '\\') { i += 2; continue; }
            if (source[i] == '"') return i + 1;
            i++;
        }

        return i;
    }

    private static int SkipCharOrQuote(string source, int i)
    {
        if (i + 1 < source.Length && source[i + 1] is '-' or '+'
            && (i + 2 >= source.Length || source[i + 2] != '\''))
            return i + 2;

        i++;
        while (i < source.Length)
        {
            if (source[i] == '\\') { i += 2; continue; }
            if (source[i] == '\'') return i + 1;
            if (source[i] == '\n') return i;
            i++;
        }

        return i;
    }
}
