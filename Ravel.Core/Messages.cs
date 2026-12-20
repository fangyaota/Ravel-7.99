namespace Ravel.Runtime;

using System.Reflection;
using System.Text;

public static class Messages
{
    private const string Neutral = "zh";

    private static readonly Dictionary<string, string> Zh = Load(Embedded(Neutral) ?? "");
    private static Dictionary<string, string> Over = Zh;

    public static string Lang { get; private set; } = Neutral;

    private static readonly bool Strict = Environment.GetEnvironmentVariable("RAVEL_STRICT_I18N") is "1" or "true";

    public static bool Has(string key) => Over.ContainsKey(key) || Zh.ContainsKey(key);

    public static string T(string key, params object?[] args)
    {
        if (!Over.TryGetValue(key, out var found) && !Zh.TryGetValue(key, out found))
        {
            if (Strict) throw new InvalidOperationException("i18n 缺少键：" + key);
            found = key;
        }
        var text = found;
        if (args.Length == 0) return text;
        try { return string.Format(text, args); }
        catch (FormatException) { return text; }
    }

    public static bool Use(string code)
    {
        if (code == Neutral) { Over = Zh; Lang = Neutral; return true; }

        var file = Path.Combine(AppContext.BaseDirectory, "i18n", code + ".toml");
        if (!File.Exists(file)) return false;

        var table = new Dictionary<string, string>(Zh, StringComparer.Ordinal);
        foreach (var (k, v) in Load(File.ReadAllText(file, Encoding.UTF8))) table[k] = v;
        Over = table;
        Lang = code;
        return true;
    }

    public static void FromEnvironment()
    {
        var code = Environment.GetEnvironmentVariable("RAVEL_LANG");
        if (!string.IsNullOrWhiteSpace(code)) Use(code.Trim());
    }

    private static string? Embedded(string code)
    {
        var asm = typeof(Messages).Assembly;
        var name = $"Ravel.i18n.{code}.toml";
        using var stream = asm.GetManifestResourceStream(name);
        if (stream is null) return null;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static Dictionary<string, string> Load(string text)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        var section = "";

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Length == 0 || line[0] == '#') continue;

            if (line[0] == '[')
            {
                var close = line.IndexOf(']');
                if (close > 0) section = line[1..close].Trim();
                continue;
            }

            var eq = IndexOfOutsideQuotes(line, '=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim();
            var quote = line.IndexOf('"', eq + 1);
            if (quote < 0) continue;
            var value = ReadString(line, quote);
            table[section.Length == 0 ? key : section + "." + key] = value;
        }

        return table;
    }

    private static int IndexOfOutsideQuotes(string s, char c)
    {
        var inQuote = false;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && inQuote) { i++; continue; }
            if (s[i] == '"') inQuote = !inQuote;
            else if (s[i] == c && !inQuote) return i;
        }
        return -1;
    }

    private static string ReadString(string s, int quote)
    {
        var sb = new StringBuilder();
        for (var i = quote + 1; i < s.Length; i++)
        {
            var ch = s[i];
            if (ch == '"') break;
            if (ch != '\\') { sb.Append(ch); continue; }
            if (++i >= s.Length) break;
            sb.Append(s[i] switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '"' => '"', '\\' => '\\', var other => other });
        }
        return sb.ToString();
    }
}
