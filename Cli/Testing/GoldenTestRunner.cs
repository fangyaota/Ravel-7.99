namespace Ravel.Testing;

using Ravel.Runtime;

internal static class GoldenTestRunner
{
    private const string ExpectedSeparator = "# --- expected ---";

    private const string WarnMarker = "# warn";

    private const string NetMarker = "# net";

    private const string SlowMarker = "# slow";

    private static LoopbackServer? _server;

    public static bool RunAll(bool warn = false, string[]? pick = null, bool fast = false, bool moreControlFlow = false,
                              bool update = false)
    {
        var testDir = FindTestDir();
        if (testDir == null)
        {
            Console.WriteLine("No tests/ directory found.");
            return false;
        }

        if (pick is not { Length: > 0 })
        {
            Console.WriteLine(Messages.T("cli.test.no_pick_hint"));
            Console.WriteLine(Messages.T("cli.test.example_367"));
            Console.WriteLine(Messages.T("cli.test.example_pattern"));
            Console.WriteLine(Messages.T("cli.test.example_net_fast"));
            return false;
        }

        var chosen = Directory.GetFiles(testDir, "*.rav", SearchOption.AllDirectories)
            .Where(f => Matches(f, testDir, pick))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        if (chosen.Count == 0)
        {

            Console.WriteLine(Messages.T("cli.test.no_match", string.Join(" ", pick!)));
            return false;
        }

        int passed = 0, failed = 0, todo = 0, skipped = 0, updated = 0;
        try
        {
            foreach (var file in chosen)
            {
                var test = Parse(File.ReadAllText(file));

                if (fast && test.Slow) { skipped++; continue; }
                Console.Write($"{Path.GetRelativePath(testDir, file).Replace('\\', '/'),-35} ");

                if (test.Net)
                {
                    try { _server ??= new LoopbackServer(); }
                    catch (Exception ex) { Console.WriteLine(Messages.T("cli.test.loopback_failed", ex.Message)); }
                }

                var output = CaptureOutput(test.Source, file, captureErr: test.Warn,
                    warn: warn || test.Warn, moreControlFlow: moreControlFlow);
                if (IsPassing(test, output))
                {
                    Console.WriteLine(test.ExpectError ? "OK (expected error)" : "OK");
                    passed++;
                    continue;
                }

                if (update && !test.IsTodo)
                {
                    UpdateExpectations(file, output);
                    Console.WriteLine("UPDATED");
                    updated++;
                    continue;
                }

                if (test.IsTodo)
                {
                    Console.WriteLine("TODO");
                    todo++;
                }
                else
                {
                    Console.WriteLine("FAIL");
                    failed++;
                }

                Report(test, output);
            }
        }
        finally
        {
            _server?.Dispose();
            _server = null;
            Environment.SetEnvironmentVariable(LoopbackServer.EnvName, null, EnvironmentVariableTarget.Process);
        }

        var tail = (skipped > 0 ? Messages.T("cli.test.tail_skipped_slow", skipped) : "")
                   + (updated > 0 ? Messages.T("cli.test.tail_updated", updated) : "");
        Console.WriteLine(Messages.T("cli.test.summary", passed, failed, todo, tail));
        return failed == 0;
    }

    private static void UpdateExpectations(string file, string output)
    {
        var lines = File.ReadAllText(file).Replace("\r\n", "\n").Split('\n').ToList();
        var sep = lines.FindIndex(l => l.TrimStart() == ExpectedSeparator);
        if (sep < 0) return;

        var kept = lines.Take(sep + 1).ToList();
        var body = output.TrimEnd('\n');
        if (body.Length > 0)
            kept.AddRange(body.Split('\n').Select(l => l.Length == 0 ? "" : "# " + l));
        kept.Add("");
        File.WriteAllText(file, string.Join("\n", kept));
    }

    private static bool Matches(string file, string testDir, string[]? pick)
    {
        if (pick is null || pick.Length == 0) return true;
        var rel = Path.GetRelativePath(testDir, file).Replace('\\', '/');
        return pick.Any(p => rel.Contains(p, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsPassing(GoldenTest test, string output)
    {
        if (!test.ExpectError) return output.Trim() == test.Expected.Trim();
        if (!output.StartsWith("Error:")) return false;
        if (test.ErrorKey.Length == 0) return true;
        var first = output.Split('\n')[0];
        return first["Error:".Length..].TrimStart().StartsWith(test.ErrorKey, StringComparison.Ordinal);
    }

    private static void Report(GoldenTest test, string output)
    {
        Console.WriteLine($"       expected: {Flatten(test.Expected)}");
        Console.WriteLine($"       got:      {Flatten(output)}");
    }

    private static string Flatten(string s) => s.Trim().Replace("\n", "\\n");

    private static string CaptureOutput(string source, string? file, bool captureErr, bool warn,
                                        bool moreControlFlow)
    {
        var oldOut = Console.Out;
        var oldErr = Console.Error;
        var sw = new StringWriter();
        Console.SetOut(sw);
        if (captureErr) Console.SetError(sw);
        try
        {

            var flow = moreControlFlow || Parser.DeclaresMoreControlFlow(source);
        new Interpreter { WarnForgotCall = warn, MoreControlFlow = flow }
            .Interpret(Parser.ParseSource(source, file, flow));
        }

        catch (Exception ex) when (ex is RuntimeException or SyntaxException)
        {
            return "Error: " + ErrorReport.Format(ex);
        }
        catch (ExitException ex)
        {

            return "Error: " + ex.Message;
        }
        catch (Exception ex)
        {

            return Messages.T("cli.test.internal_leak", ex.GetType().Name, ex.Message);
        }
        finally
        {
            Console.SetOut(oldOut);
            Console.SetError(oldErr);
        }

        return sw.ToString().Replace("\r\n", "\n").TrimEnd();
    }

    private static GoldenTest Parse(string content)
    {
        bool expectError = false, isTodo = false, warn = false, net = false, slow = false, inExpected = false;
        var errorKey = "";
        var sourceLines = new List<string>();
        var expectedLines = new List<string>();

        foreach (var raw in content.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            var trimmed = line.TrimStart();

            if (trimmed == ExpectedSeparator) { inExpected = true; continue; }

            if (inExpected)
            {
                expectedLines.Add(trimmed.StartsWith("# ") ? trimmed[2..] : line);
                continue;
            }

            if (trimmed.StartsWith("# expect-error")) { expectError = true; errorKey = trimmed["# expect-error".Length..].Trim(); sourceLines.Add(""); continue; }
            if (trimmed.StartsWith("# todo")) { isTodo = true; sourceLines.Add(""); continue; }
            if (trimmed == WarnMarker) { warn = true; sourceLines.Add(""); continue; }
            if (trimmed == NetMarker) { net = true; sourceLines.Add(""); continue; }
            if (trimmed == SlowMarker) { slow = true; sourceLines.Add(""); continue; }

            sourceLines.Add(line);
        }

        return new GoldenTest(string.Join("\n", sourceLines), string.Join("\n", expectedLines), expectError, errorKey, isTodo, warn, net, slow);
    }

    private static string? FindTestDir()
    {
        var tried = new List<string>();

        var here = Path.GetFullPath("tests");
        tried.Add(here);
        if (Directory.Exists(here)) return here;

        for (DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var isRoot = File.Exists(Path.Combine(dir.FullName, "Ravel.csproj"))
                         || Directory.Exists(Path.Combine(dir.FullName, ".git"));
            if (!isRoot) continue;

            var tests = Path.Combine(dir.FullName, "tests");
            tried.Add(tests);
            if (Directory.Exists(tests)) return tests;
        }

        Console.WriteLine(Messages.T("cli.test.tests_dir_missing"));
        foreach (var path in tried) Console.WriteLine($"    {path}");
        return null;
    }

}

internal sealed record GoldenTest(string Source, string Expected, bool ExpectError, string ErrorKey, bool IsTodo, bool Warn, bool Net, bool Slow);
