import io, sys

FAILS = []

def sub(path, old, new, count=1):
    with io.open(path, encoding="utf-8", newline="") as f:
        text = f.read()
    found = text.count(old)
    if found != count:
        FAILS.append(f"[MISS] {path}: expected {count}, found {found}: {old[:70]!r}")
        return
    with io.open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text.replace(old, new))

AST = "Cli/AstDump.cs"
PS = "Cli/PathSet.cs"
ST = "Cli/Strip.cs"
PR = "Cli/Program.cs"
GT = "Cli/Testing/GoldenTestRunner.cs"

# ---------------- AstDump.cs ----------------
sub(AST, '''"用法: ravel ast [--source | --out <目录>] <文件或目录>…"''',
         '''Messages.T("cli.ast.usage")''')
sub(AST, '''$"{file}: 印出来再解析,树对不上 —— {FirstDifference(was, now)}"''',
         '''Messages.T("cli.ast.roundtrip_mismatch", file, FirstDifference(was, now))''')
sub(AST, '''$"{file}: 印出来解析不了 —— {FirstLine(ex)}"''',
         '''Messages.T("cli.ast.roundtrip_unparsable", file, FirstLine(ex))''')
sub(AST, '''$",其中 {failed} 个报错"''', '''Messages.T("cli.ast.tail_failed", failed)''')
sub(AST, '''$",{broken} 个往返后树对不上"''', '''Messages.T("cli.ast.tail_broken", broken)''')
sub(AST, '''$",{skipped} 个含内置占位符跳过自验"''', '''Messages.T("cli.ast.tail_skipped", skipped)''')
sub(AST, r'''$"\n{(source ? "印出" : "转储")} {files.Count} 个文件{tail}"''',
         r'''Messages.T(source ? "cli.ast.summary_printed" : "cli.ast.summary_dumped", files.Count, tail)''')
sub(AST, r'''$"\n{files.Count} 个文件,每个两份 → {outDir.Replace('\\', '/')}{tail}"''',
         r'''Messages.T("cli.ast.summary_two_copies", files.Count, outDir.Replace('\\', '/'), tail)''')
sub(AST, '''"（没了）"''', '''Messages.T("cli.ast.missing")''', 2)
sub(AST, '''$"第 {i + 1} 行起：原 {Clip(x)} / 新 {Clip(y)}"''',
         '''Messages.T("cli.ast.line_diff", i + 1, Clip(x), Clip(y))''')
sub(AST, '''"（逐行相同？）"''', '''Messages.T("cli.ast.all_same")''')

# ---------------- PathSet.cs ----------------
sub(PS, '''namespace Ravel.Cli;

internal static class PathSet''',
        '''namespace Ravel.Cli;

using Ravel.Runtime;

internal static class PathSet''')
sub(PS, '''$"找不到: {path}"''', '''Messages.T("cli.file_not_found", path)''')

# ---------------- Strip.cs ----------------
sub(ST, '''"用法: ravel strip <文件或目录>…"''', '''Messages.T("cli.strip.usage")''')
sub(ST, '''$"剥不了 {file}: {ex.Message}"''', '''Messages.T("cli.strip.unparsable", file, ex.Message)''')
sub(ST, '''$"剥过 {files.Count} 个文件,去掉 {removed} 个字符的注释"''',
        '''Messages.T("cli.strip.summary", files.Count, removed)''')

# ---------------- Program.cs ----------------
sub(PR, '''"跑 golden 用例(必须挑词,一次最多 20 个文件、每时段最多 20 条,时段随用量变长,全量已取消)"''',
        '''Messages.T("cli.test_description")''')
sub(PR, '''"剥掉 .rav 里的注释(就地)"''', '''Messages.T("cli.strip_description")''')
sub(PR, '''"把 AST 转储成文本(结构,给 diff 用)"''', '''Messages.T("cli.ast_description")''')
sub(PR, '''$"不认识的开关 '{args[i]}'。"''', '''Messages.T("cli.unknown_switch", args[i])''')
sub(PR, '''"用法: ravel [--warn] [--more-control-flow] [--lang <代号>] [脚本.rav [参数…]]"''',
        '''Messages.T("cli.usage_head")''')
sub(PR, '''"      ravel test <词…> [--fast]   (一次最多 20 个文件,每时段最多 20 条,时段随用量变长)"''',
        '''Messages.T("cli.usage_test")''')
sub(PR, '''"      ravel strip <文件或目录…>"''', '''Messages.T("cli.usage_strip")''')
sub(PR, '''"      ravel ast <文件或目录…>"''', '''Messages.T("cli.usage_ast")''')
sub(PR, '''"      ravel --help"''', '''Messages.T("cli.usage_help")''')
sub(PR, '''$"读不到文件 '{path}': {ex.Message}"''', '''Messages.T("cli.read_failed", path, ex.Message)''')
sub(PR, '''$"!! 解释器内部错误 {ex.GetType().Name}: {ex.Message}{Inner(ex)}"''',
        '''Messages.T("cli.internal_error", ex.GetType().Name, ex.Message, Inner(ex))''')

# ---------------- GoldenTestRunner.cs ----------------
sub(GT, '''"没挑词 —— 全量那一趟已经取消。给个沾相对路径的词,例如:"''',
        '''Messages.T("cli.test.no_pick_hint")''')
sub(GT, '''"    ravel test 367           编号里带 367 的那条"''',
        '''Messages.T("cli.test.example_367")''', 2)
sub(GT, '''"    ravel test pattern       整个 pattern 那几条"''',
        '''Messages.T("cli.test.example_pattern")''')
sub(GT, '''"    ravel test net --fast    只跑 net/ 里不带 # slow 的"''',
        '''Messages.T("cli.test.example_net_fast")''', 2)
sub(GT, '''$"没有一条用例对得上:{string.Join(" ", pick!)}"''',
        '''Messages.T("cli.test.no_match", string.Join(" ", pick!))''')
sub(GT, '''$"挑出 {chosen.Count} 个文件,超过上限 {MaxFiles} —— 把词写窄一点,或者删掉一些测试"''',
        '''Messages.T("cli.test.too_many", chosen.Count, MaxFiles)''')
sub(GT, '''"限流账本正被另一个 ravel test 占着 —— 重试三次没拿到,这次先不跑"''',
        '''Messages.T("cli.test.budget_locked")''')
sub(GT, '''$"这一时段最多 {MaxFilesPerMinute} 条:本时段({Human(budget.Length)})已经跑了 {budget.Used} 条,这次又要 {chosen.Count} 条"''',
        '''Messages.T("cli.test.rate_limited", MaxFilesPerMinute, Human(budget.Length), budget.Used, chosen.Count)''')
sub(GT, '''$"    等 {waitSec} 秒再来,或者把词写窄一点 —— 这是按时段算的上限,分批也绕不过去"''',
        '''Messages.T("cli.test.rate_limited_wait", waitSec)''')
sub(GT, '''$"    用满 {MaxFilesPerMinute} 条的话,下一时段会是 {Human(whenFull)}"''',
        '''Messages.T("cli.test.rate_limited_next", MaxFilesPerMinute, Human(whenFull))''')
sub(GT, '''$"(回环服务器起不来: {ex.Message})"''', '''Messages.T("cli.test.loopback_failed", ex.Message)''')
sub(GT, '''$"(跳过 {skipped} 条 # slow)"''', '''Messages.T("cli.test.tail_skipped_slow", skipped)''')
sub(GT, '''$"(更新 {updated} 条期望)"''', '''Messages.T("cli.test.tail_updated", updated)''')
sub(GT, r'''$"\n  {passed} passed, {failed} failed, {todo} todo {tail}"''',
        '''Messages.T("cli.test.summary", passed, failed, todo, tail)''')
sub(GT, '''$"!! C# 异常 {ex.GetType().Name} 漏到顶层(不该出现,应转成 RuntimeException): {ex.Message}"''',
        '''Messages.T("cli.test.internal_leak", ex.GetType().Name, ex.Message)''')
sub(GT, '''"找不到 tests/ 目录,试过这些位置:"''', '''Messages.T("cli.test.tests_dir_missing")''')
sub(GT, '''$"{total} 秒"''', '''Messages.T("cli.test.seconds", total)''')
sub(GT, '''$"{min} 分钟"''', '''Messages.T("cli.test.minutes", min)''')
sub(GT, '''$"{min} 分 {sec} 秒"''', '''Messages.T("cli.test.minutes_seconds", min, sec)''')

if FAILS:
    print("\n".join(FAILS))
    sys.exit(1)
print("all cli replacements applied")
