namespace Ravel.Cli;

using System.Globalization;
using System.Reflection;
using System.Text;
using Ravel.Runtime;

internal static class AstDump
{
    public static bool Run(IReadOnlyList<string> paths, bool source = false, string? outDir = null)
    {
        if (paths.Count == 0)
        {
            Console.WriteLine(Messages.T("cli.ast.usage"));
            return false;
        }

        if (!PathSet.TryCollectRelative(paths, out var files)) return false;
        files.Sort((a, b) => string.CompareOrdinal(a.Path, b.Path));

        try { Console.OutputEncoding = new UTF8Encoding(false); }
        catch (IOException) {  }
        using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));

        var sb = new StringBuilder();
        var failed = 0;
        var broken = 0;
        var skipped = 0;
        foreach (var (file, rel) in files)
        {
            var title = "──── " + file.Replace('\\', '/') + " ────";
            string? dump = null, text = null, error = null;

            try
            {
                var src = File.ReadAllText(file);
                var flow = Parser.DeclaresMoreControlFlow(src);
                var program = Parser.ParseSource(src, file, flow);

                var wantSource = outDir != null || source;
                if (outDir != null || !source)
                {
                    sb.Clear().Append(title).Append('\n');
                    Render(sb, program, 0, positions: true, meta: true);
                    dump = sb.ToString();
                }

                if (wantSource)
                {
                    var printed = AstPrinter.Program(program, verbatim: true);

                    text = Comment(title) + "\n" + NoLowerHeader + "\n" + printed + "\n";
                    try
                    {
                        if (HasEngineMadeLiteral(program))
                        {
                            skipped++;
                        }
                        else
                        {
                            var back = Parser.ParseSource(NoLowerHeader + "\n" + printed, file, flow);
                            var was = Canonical(program);
                            var now = Canonical(back);
                            if (was != now)
                            {
                                Console.Error.WriteLine(Messages.T("cli.ast.roundtrip_mismatch", file, FirstDifference(was, now)));
                                broken++;
                            }
                        }
                    }
                    catch (Exception ex) when (ex is SyntaxException or RuntimeException)
                    {
                        Console.Error.WriteLine(Messages.T("cli.ast.roundtrip_unparsable", file, FirstLine(ex)));
                        broken++;
                    }
                }
            }
            catch (Exception ex) when (ex is SyntaxException or RuntimeException)
            {
                error = "!! " + ErrorReport.Format(ex);
                failed++;
            }

            if (outDir is null)
            {
                if (error is not null)
                    stdout.Write((source ? Comment(title + "\n" + error) : title + "\n" + error) + "\n");
                else
                    stdout.Write(dump ?? text);
                continue;
            }

            var stem = Path.Combine(outDir, Path.ChangeExtension(rel, null)!);
            WriteFile(stem + ".ast.txt", error is not null ? title + "\n" + error + "\n" : dump!);

            if (text is not null) WriteFile(stem + ".src.rav", text);
        }

        var tail = failed > 0 ? Messages.T("cli.ast.tail_failed", failed) : "";
        if (broken > 0) tail += Messages.T("cli.ast.tail_broken", broken);
        if (skipped > 0) tail += Messages.T("cli.ast.tail_skipped", skipped);
        Console.Error.WriteLine(outDir is null
            ? Messages.T(source ? "cli.ast.summary_printed" : "cli.ast.summary_dumped", files.Count, tail)
            : Messages.T("cli.ast.summary_two_copies", files.Count, outDir.Replace('\\', '/'), tail));
        stdout.Flush();
        return failed == 0 && broken == 0;
    }

    private static void WriteFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
        Console.Error.WriteLine("  " + path.Replace('\\', '/'));
    }

    private static string FirstLine(Exception ex) => ErrorReport.Format(ex).Split('\n')[0];

    private static string FirstDifference(string was, string now)
    {
        var a = was.Split('\n');
        var b = now.Split('\n');
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var x = i < a.Length ? a[i].Trim() : Messages.T("cli.ast.missing");
            var y = i < b.Length ? b[i].Trim() : Messages.T("cli.ast.missing");
            if (x == y) continue;
            return Messages.T("cli.ast.line_diff", i + 1, Clip(x), Clip(y));
        }
        return Messages.T("cli.ast.all_same");
    }

    private static string Clip(string s) => s.Length <= 60 ? s : s[..60] + "…";

    private const string NoLowerHeader = "#program --no-lower=true";

    private static string Comment(string text)
        => string.Join("\n", text.Split('\n').Select(line => "# " + line));

    private static string Canonical(AstNode node)
    {
        var sb = new StringBuilder();
        Render(sb, node, 0, positions: false, meta: false);
        return sb.ToString();
    }

    private static void Render(StringBuilder sb, object node, int depth, bool positions, bool meta)
    {

        if (node is LiteralExpr { Value: VoidVal } synthesized)
        {
            Render(sb, new VoidLiteral { Line = synthesized.Line, Column = synthesized.Column },
                depth, positions, meta);
            return;
        }

        if (node is IdentifierExpr { Name: var holeRef } && holeRef.StartsWith("_", StringComparison.Ordinal))
        {
            Indent(sb, depth).Append("IdentifierExpr").Append('\n');
            Indent(sb, depth + 1).Append("Name: ").Append(Scalar("_")).Append('\n');
            return;
        }

        if (node is LambdaExpr { Param: Parameter { Name: var holeName, Pattern: null },
                Body: BlockExpr { Statements: [ExpressionStatement { Expr: var holeBody }] } }
            && holeName.StartsWith("_", StringComparison.Ordinal))
        {
            Render(sb, holeBody, depth, positions, meta);
            return;
        }

        if (node is CallExpr { Function: MemberAccess mem, Argument: var arg }
            && OperatorSymbols.IsSymbol(mem.Member))
        {
            Indent(sb, depth).Append("BinaryExpr").Append('\n');
            Indent(sb, depth + 1).Append("Left:").Append('\n');
            Render(sb, mem.Object, depth + 2, positions, meta);
            Indent(sb, depth + 1).Append("Op: ").Append(Scalar(mem.Member)).Append('\n');
            Indent(sb, depth + 1).Append("Right:").Append('\n');
            Render(sb, arg, depth + 2, positions, meta);
            return;
        }

        if (node is HoleExpr hole)
        {
            Indent(sb, depth).Append("IdentifierExpr").Append('\n');
            Indent(sb, depth + 1).Append("Name: ").Append(Scalar("_" + hole.Index)).Append('\n');
            return;
        }

        Indent(sb, depth).Append(node.GetType().Name);
        if (positions && node is AstNode positioned)
            sb.Append(" @").Append(positioned.Line).Append(':').Append(positioned.Column);
        sb.Append('\n');

        foreach (var prop in Properties(node.GetType()))
        {

            if (!meta && prop.Name is "Source" or "Sugar" or "Pattern" or "BareUnitArg"
                or "Parenthesized") continue;

            if (!meta && prop.Name is "Synthetic") continue;

            if (!meta && prop.Name is "IgnoreType") continue;
            var value = prop.GetValue(node);
            if (value is null) continue;

            Indent(sb, depth + 1).Append(prop.Name).Append(':');
            if (IsNode(value))
            {
                sb.Append('\n');
                Render(sb, value, depth + 2, positions, meta);
            }
            else if (value is IEnumerable<object> items)
            {
                sb.Append('\n');
                foreach (var item in items)
                    if (IsNode(item)) Render(sb, item, depth + 2, positions, meta);
                    else Indent(sb, depth + 2).Append(Scalar(item)).Append('\n');
            }
            else
            {
                sb.Append(' ').Append(Scalar(value)).Append('\n');
            }
        }
    }

    private static bool IsNode(object value) => value is AstNode or Parameter or DictEntry;

    private static StringBuilder Indent(StringBuilder sb, int depth) => sb.Append(' ', depth * 2);

    private static string Scalar(object value) => value switch
    {
        string s => "\"" + new string(s.SelectMany(Escape).ToArray()) + "\"",
        char c => "'" + Escape(c) + "'",
        bool b => b ? "true" : "false",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "?",
    };

    private static string Escape(char c) => c switch
    {
        '\\' => "\\\\",
        '"' => "\\\"",
        '\'' => "\\'",
        '\n' => "\\n",
        '\r' => "\\r",
        '\t' => "\\t",
        '\0' => "\\0",
        _ when char.IsControl(c) => "\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture),
        _ => c.ToString(),
    };

    private static readonly Dictionary<Type, PropertyInfo[]> Cache = [];

    private static readonly HashSet<string> Derived = ["Suffix", "IsOperator", "HasAttrs"];

    private static bool HasEngineMadeLiteral(object node)
    {
        if (node is LiteralExpr le) return le.Value is not VoidVal;

        foreach (var prop in Properties(node.GetType()))
        {
            var value = prop.GetValue(node);
            switch (value)
            {
                case AstNode child when HasEngineMadeLiteral(child):
                    return true;
                case System.Collections.IEnumerable list when value is not string:
                    foreach (var item in list)
                        if (item is AstNode itemNode && HasEngineMadeLiteral(itemNode)) return true;
                    break;
            }
        }

        return false;
    }

    private static PropertyInfo[] Properties(Type type)
    {
        if (Cache.TryGetValue(type, out var hit)) return hit;
        var props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.Name is not ("Line" or "Column") && !Derived.Contains(p.Name))
            .OrderBy(p => p.MetadataToken)
            .ToArray();
        Cache[type] = props;
        return props;
    }
}
