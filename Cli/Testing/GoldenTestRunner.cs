namespace Ravel.Testing;

using Ravel.Runtime;

internal static class GoldenTestRunner
{
    private const string ExpectedSeparator = "# --- expected ---";

    private const string WarnMarker = "# warn";

    private const string NetMarker = "# net";

    private const string SlowMarker = "# slow";

    private const int MaxFiles = 20;

    private const int MaxFilesPerMinute = 20;

    private const long BaseWindowMs = 60_000;

    private const int ThrottleKnee = 10;

    private const int ThrottleStepPercent = 10;

    private const long MaxWindowMs = 60 * 60_000;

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
            Console.WriteLine("没挑词 —— 全量那一趟已经取消。给个沾相对路径的词,例如:");
            Console.WriteLine("    ravel test 367           编号里带 367 的那条");
            Console.WriteLine("    ravel test pattern       整个 pattern 那几条");
            Console.WriteLine("    ravel test net --fast    只跑 net/ 里不带 # slow 的");
            return false;
        }

        var chosen = Directory.GetFiles(testDir, "*.rav", SearchOption.AllDirectories)
            .Where(f => Matches(f, testDir, pick))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

        if (chosen.Count == 0)
        {

            Console.WriteLine($"没有一条用例对得上:{string.Join(" ", pick!)}");
            return false;
        }

        if (chosen.Count > MaxFiles)
        {
            Console.WriteLine($"挑出 {chosen.Count} 个文件,超过上限 {MaxFiles} —— 把词写窄一点,或者删掉一些测试");
            Console.WriteLine("    ravel test 367           编号里带 367 的那条");
            Console.WriteLine("    ravel test net --fast    只跑 net/ 里不带 # slow 的");
            return false;
        }

        var budget = LoadBudget(testDir);
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (budget.Length <= 0) budget = new Budget(nowMs, BaseWindowMs, 0);

        if (nowMs >= budget.Start + budget.Length)
            budget = new Budget(nowMs, NextWindowMs(budget.Length, budget.Used), 0);
        if (budget.Used + chosen.Count > MaxFilesPerMinute)
        {
            var waitSec = Math.Max(1, (budget.Start + budget.Length - nowMs + 999) / 1000);
            var whenFull = NextWindowMs(budget.Length, MaxFilesPerMinute);
            Console.WriteLine($"这一时段最多 {MaxFilesPerMinute} 条:本时段({Human(budget.Length)})已经跑了 {budget.Used} 条,这次又要 {chosen.Count} 条");
            Console.WriteLine($"    等 {waitSec} 秒再来,或者把词写窄一点 —— 这是按时段算的上限,分批也绕不过去");
            Console.WriteLine($"    用满 {MaxFilesPerMinute} 条的话,下一时段会是 {Human(whenFull)}");
            return false;
        }
        SaveBudget(testDir, budget with { Used = budget.Used + chosen.Count });

        int passed = 0, failed = 0, todo = 0, skipped = 0, updated = 0;
        foreach (var file in chosen)
        {
            var test = Parse(File.ReadAllText(file));

            if (fast && test.Slow) { skipped++; continue; }
            Console.Write($"{Path.GetRelativePath(testDir, file).Replace('\\', '/'),-35} ");

            if (test.Net)
            {
                try { _server ??= new LoopbackServer(); }
                catch (Exception ex) { Console.WriteLine($"(回环服务器起不来: {ex.Message})"); }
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

        _server?.Dispose();
        _server = null;

        var tail = (skipped > 0 ? $"(跳过 {skipped} 条 # slow)" : "")
                   + (updated > 0 ? $"(更新 {updated} 条期望)" : "");
        Console.WriteLine($"\n  {passed} passed, {failed} failed, {todo} todo {tail}");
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
        => test.ExpectError ? output.StartsWith("Error:") : output.Trim() == test.Expected.Trim();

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

            return $"!! C# 异常 {ex.GetType().Name} 漏到顶层(不该出现,应转成 RuntimeException): {ex.Message}";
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

            if (trimmed.StartsWith("# expect-error")) { expectError = true; sourceLines.Add(""); continue; }
            if (trimmed.StartsWith("# todo")) { isTodo = true; sourceLines.Add(""); continue; }
            if (trimmed == WarnMarker) { warn = true; sourceLines.Add(""); continue; }
            if (trimmed == NetMarker) { net = true; sourceLines.Add(""); continue; }
            if (trimmed == SlowMarker) { slow = true; sourceLines.Add(""); continue; }

            sourceLines.Add(line);
        }

        return new GoldenTest(string.Join("\n", sourceLines), string.Join("\n", expectedLines), expectError, isTodo, warn, net, slow);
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

        Console.WriteLine("找不到 tests/ 目录,试过这些位置:");
        foreach (var path in tried) Console.WriteLine($"    {path}");
        return null;
    }

    #region 每分钟上限的账本

    private static string BudgetPath(string testDir)
    {
        var key = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(testDir))))[..16];
        var dir = Path.Combine(Path.GetTempPath(), "ravel-test-budget");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, key + ".log");
    }

    private static long NextWindowMs(long length, int used)
    {
        if (used <= ThrottleKnee) return BaseWindowMs;
        var percent = 100 + ((used - ThrottleKnee) * ThrottleStepPercent);
        return Math.Min(MaxWindowMs, length * percent / 100);
    }

    private static string Human(long ms)
    {
        var total = (int)Math.Round(ms / 1000.0);
        if (total < 60) return $"{total} 秒";
        var min = total / 60;
        var sec = total % 60;
        return sec == 0 ? $"{min} 分钟" : $"{min} 分 {sec} 秒";
    }

    private static Budget LoadBudget(string testDir)
    {
        var path = BudgetPath(testDir);
        if (!File.Exists(path)) return new Budget(0, 0, 0);
        try
        {
            var line = File.ReadAllLines(path).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));
            if (line == null) return new Budget(0, 0, 0);
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length != 3) return new Budget(0, 0, 0);
            if (!long.TryParse(parts[0], out var start)) return new Budget(0, 0, 0);
            if (!long.TryParse(parts[1], out var length)) return new Budget(0, 0, 0);
            if (!int.TryParse(parts[2], out var used)) return new Budget(0, 0, 0);
            return new Budget(start, length, used);
        }
        catch (IOException) { return new Budget(0, 0, 0); }
    }

    private static void SaveBudget(string testDir, Budget budget)
    {
        var path = BudgetPath(testDir);
        try { File.WriteAllText(path, $"{budget.Start} {budget.Length} {budget.Used}"); }
        catch (IOException) {  }
    }

    private readonly record struct Budget(long Start, long Length, int Used);

    #endregion
}

internal sealed record GoldenTest(string Source, string Expected, bool ExpectError, bool IsTodo, bool Warn, bool Net, bool Slow);
