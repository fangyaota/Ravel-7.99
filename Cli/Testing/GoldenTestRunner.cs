namespace Ravel.Testing;

using Ravel.Runtime;

internal static class GoldenTestRunner
{
    private const string ExpectedSeparator = "# --- expected ---";

    private const string WarnMarker = "# warn";

    private const string NetMarker = "# net";

    private const string SlowMarker = "# slow";

    private const int MaxFiles = 20;

    // 每时段二十条:上限按**时间**算,不按次数算。一次二十条是"这一摊看得完",
    // 一时段二十条是"别拿分批脚本把那条规矩绕过去 —— 全量六批连着跑,和一次跑完
    // 拿到的是同一个'全绿',只不过慢了六倍"。批与批之间自然隔开,红才归得了因。
    //
    // 时段本身会随用量变长:一时段用到 10 条以内,下一时段就是 1 分钟;超过 10 条,
    // 每多 1 条下一时段加 10% —— 用满 20 条是 2 分钟,再满就是 4 分钟、8 分钟。
    // 回到 10 条以内,下一时段缩回 1 分钟。
    private const int MaxFilesPerMinute = 20;

    private const long BaseWindowMs = 60_000;

    private const int ThrottleKnee = 10;

    private const int ThrottleStepPercent = 10;

    // 涨到头也就一小时:再长就不是"等一会儿",而是"今天别跑了"。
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

        // 全量那一趟**取消了**:几分钟、夹着联网和起服务端的,红了也说不清是哪一摊。
        // 所以**必须挑词**。`--warn`/`--fast` 是开关,不是筛子 —— 只有它们也算没挑。
        // 另有每分钟二十条的时间上限(见 Run 里那段),分批跑也一样受管。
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
            // 挑了个什么都不沾的词,别让人对着"0 passed"发愣
            Console.WriteLine($"没有一条用例对得上:{string.Join(" ", pick!)}");
            return false;
        }

        // 一次最多二十条:挑宽了当场拒绝,免得又变成"几分钟说不清哪一摊"
        if (chosen.Count > MaxFiles)
        {
            Console.WriteLine($"挑出 {chosen.Count} 个文件,超过上限 {MaxFiles} —— 把词写窄一点,或者删掉一些测试");
            Console.WriteLine("    ravel test 367           编号里带 367 的那条");
            Console.WriteLine("    ravel test net --fast    只跑 net/ 里不带 # slow 的");
            return false;
        }

        // 每时段二十条 —— 记在仓库外的临时文件里,所以**跨进程也作数**:分批脚本
        // 一批一条命令,单看每批都"≤20",合起来照样是这个上限在管。
        var budget = LoadBudget(testDir);
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (budget.Length <= 0) budget = new Budget(nowMs, BaseWindowMs, 0);
        // 时段到点就翻篇:上一时段用了多少,决定这一时段多长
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
            // 慢的那些**整条跳过**,连名字都不打 —— 打了就是刷屏,数量留给汇总那一行说
            if (fast && test.Slow) { skipped++; continue; }
            Console.Write($"{Path.GetRelativePath(testDir, file).Replace('\\', '/'),-35} ");

            // `# net` 的用例要真发请求:先把回环服务器拉起来(它自己把基址写进环境变量)。
            // 起不来就让它起不来 —— 用例会以"连不上"明显报错,不静默跳过
            if (test.Net)
            {
                try { _server ??= new LoopbackServer(); }
                catch (Exception ex) { Console.WriteLine($"(回环服务器起不来: {ex.Message})"); }
            }

            // `# warn` 的用例把 stderr 收进比对里;**`--warn` 那一趟只开开关、不动比对** ——
            // 它是"整库过筛子",警告照旧往真 stderr 上冒,不因此让谁红掉
            var output = CaptureOutput(test.Source, file, captureErr: test.Warn,
                warn: warn || test.Warn, moreControlFlow: moreControlFlow);
            if (IsPassing(test, output))
            {
                Console.WriteLine(test.ExpectError ? "OK (expected error)" : "OK");
                passed++;
                continue;
            }

            // `--update`:把这一条的期望区按实跑输出重写。只有"对不上"的才动,
            // 已经对上的文件一个字节也不碰;重写之后这条算更新,不算失败。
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

        _server?.Dispose();          // 把回环服务器收掉(顺手清掉那个环境变量)
        _server = null;

        // 跳过的要说一声 —— `--fast` 下的"全绿"不等于全量绿
        var tail = (skipped > 0 ? $"(跳过 {skipped} 条 # slow)" : "")
                   + (updated > 0 ? $"(更新 {updated} 条期望)" : "");
        Console.WriteLine($"\n  {passed} passed, {failed} failed, {todo} todo {tail}");
        return failed == 0;
    }

    // 只重写期望区:分隔行之前的源码一个字节不动。期望区里非空行一律加 `# ` 前缀
    // (那条文件还得能直接跑),空行留空 —— 和 `Parse` 的读法对齐。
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
            // 开关在构造**之后**拨:构造时就跑完 predefined 了,那是库、不是这次要盯的代码
            var flow = moreControlFlow || Parser.DeclaresMoreControlFlow(source);
        new Interpreter { WarnForgotCall = warn, MoreControlFlow = flow }
            .Interpret(Parser.ParseSource(source, file, flow));
        }
        // 语法错误也是「用户代码的问题」,和运行时错误一样算正常的 Error 输出
        catch (Exception ex) when (ex is RuntimeException or SyntaxException)
        {
            return "Error: " + ErrorReport.Format(ex);
        }
        catch (ExitException ex)
        {
            // exit 用异常解栈,测试里当一个正常终结
            return "Error: " + ex.Message;
        }
        catch (Exception ex)
        {
            // C# 异常漏出来了——解释器里的 bug,不是 Ravel 层的错误。
            // 前缀故意不叫 "Error:",否则 `# expect-error` 的用例会被它蒙混过关
            // (判据只是 output.StartsWith("Error:"))。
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

            // 期望区里 `# ` 是注释前缀,要剥掉;源区保持原样。
            //
            // **写用例时请一律加上 `# `**(空行除外 —— 空行留空,`#` 后面那个空格会被
            // `TrimEnd` 削掉、反而变成一句 `"#"`)。理由是那份文件还得**能直接跑**:
            // `ravel tests/xxx.rav` 不走这儿,期望区就那么原样喂给解析器 —— 不注释的话
            // 会当成代码执行,一句 `--> file:line` 就够它报「未预期的字符」。
            // (这里两种都收,是为了不把历史用例判死。)
            if (inExpected)
            {
                expectedLines.Add(trimmed.StartsWith("# ") ? trimmed[2..] : line);
                continue;
            }

            // 文件级标记。**要在源码里留一个空行**:标记本身不进源码,但行号不能因此往前挪一格 ——
            // 报错和警告都按行号指回源码(见 ErrorReport),少一行会让插入符指到上一行去。
            if (trimmed.StartsWith("# expect-error")) { expectError = true; sourceLines.Add(""); continue; }
            if (trimmed.StartsWith("# todo")) { isTodo = true; sourceLines.Add(""); continue; }
            if (trimmed == WarnMarker) { warn = true; sourceLines.Add(""); continue; }
            if (trimmed == NetMarker) { net = true; sourceLines.Add(""); continue; }
            if (trimmed == SlowMarker) { slow = true; sourceLines.Add(""); continue; }

            sourceLines.Add(line);
        }

        return new GoldenTest(string.Join("\n", sourceLines), string.Join("\n", expectedLines), expectError, isTodo, warn, net, slow);
    }

    // 找测试目录,只认两个确定的落点:**当前目录**下的 `tests/`,以及**从程序集目录往上**
    // 找到仓库根(认 `Ravel.csproj` 或 `.git`)之后的 `tests/`。以前还按固定层数猜
    // `bin/Debug/net10.0` 的上级,并留了一条 Linux 时代的绝对路径 —— 换台机器、
    // 换个输出目录就静默落空。现在找不到就把试过的绝对路径全打出来。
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

    // 账本放临时目录(按 tests/ 的绝对路径分文件),不放仓库里:
    // 它是运行痕迹,不是源码,git status 不该因为它变脏。
    private static string BudgetPath(string testDir)
    {
        var key = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(testDir))))[..16];
        var dir = Path.Combine(Path.GetTempPath(), "ravel-test-budget");
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, key + ".log");
    }

    // 上一时段用了 used 条,这一时段该多长。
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
            // 旧账本是"一行一个时间戳",读不懂就当没有:上限是自律,不值得为它报错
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
        catch (IOException) { /* 账本写不进去就别因此拦人:上限是自律,不是许可证 */ }
    }

    private readonly record struct Budget(long Start, long Length, int Used);

    #endregion
}

internal sealed record GoldenTest(string Source, string Expected, bool ExpectError, bool IsTodo, bool Warn, bool Net, bool Slow);
