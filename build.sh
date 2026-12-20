#!/usr/bin/env bash
# Ravel 的构建脚本 —— 把 README「编译运行」那几步收成一条命令。
#
#     bash build.sh --pick=pattern  发布到 out/,再跑 pattern 那几条用例
#     bash build.sh --warn --pick=class  测试那趟带 `--warn` 跑(逮"少给一块"那种静默失败;
#                                **同一套用例**,所以不另跑一趟普通的)
#     bash build.sh --rebuild    顺带做一次 -t:Rebuild,有 C# 警告就当场红
#     bash build.sh --no-test    只发布
#     bash build.sh --debug      用 Debug 配置(**默认 Release**,见下)
#     bash build.sh --pick=net --fast  只跑 net/ 里不带 `# slow` 的
#
# **测试必须挑词**(至少一个 `--pick=`):全量那一趟已经取消,不挑就当场报错。
# **挑中的文件最多二十个**:挑宽了(例如 `--pick=lang`)当场拒绝,把词写窄或者删测试。
#
# 两条讲究都在 README 的「编译运行」里写着,别改:
#   * **先删 out/**:增量 publish 有时不更新它,会跑到陈旧产物、得出假的结论;
#   * **`DOTNET_GCHeapHardLimit`**:压住 GC 堆,和平时跑法一致(不然行为会飘)。
#
# **默认 Release**:解释器是个把每一次求值都走一遍状态机的东西,Release 的 JIT 优化
# 在这儿不是几个百分点 —— 基准脚本(`fib 22` + 30 万轮 `while` + 20 万次 `foreach`)
# 实测 Debug 27.0s、Release 7.0s,**3.9 倍**。发布出去的那一份(以及 `ravel` 的日常跑法)
# 不该是没开优化的。Debug 只在"要调引擎自己"时才要(`--debug`),那时构建快一点。
# 这一条不影响语义:同一套用例 Debug 和 Release 都得全绿,代码里没有一处 `#if DEBUG`。
#
# 找不到 dotnet?脚本自己翻(`$DOTNET` → PATH → 几个常见装法),翻不到就把怎么修说全;
# 换个终端(WSL、没继承系统 PATH 的 git-bash)时值在这 —— 别指望 `dotnet` 一定在 PATH 上。
#
# 发布产物是**自洽**的:插件 dll(`plugins/`)、标准库(`lib/`)和例子(`examples/`)
# 都拷到 dll 旁边(见 Ravel.csproj 的 `CopyPlugins` / `CopyLib` / `CopyExamples`),
# 搜索路径里有"程序集目录"那两格(见 Ravel.Interpreter/ModuleSearchPath.cs)——
# 所以 `out/` 那一份**换哪个工作目录都跑得起来**。最后一步的冒烟就是从别处跑它。
set -euo pipefail

# `pwd -W` 是 git-bash 的:给的是 `D:/...` 这种 **Windows 认的**绝对路径。
# 少了它,`/d/...` 这种 MSYS 路径交给 dotnet.exe 是找不到文件的(冒烟那一步要绝对路径)。
ROOT=$(cd "$(dirname "$0")" && { pwd -W 2>/dev/null || pwd; })
cd "$ROOT"

# 找 dotnet:`$DOTNET` → PATH → 几个常见装法。**别假设它在 PATH 上** —— 换个终端
# (WSL、没继承系统 PATH 的 git-bash)就会是 `dotnet: command not found`,那是 shell 的话,
# 不是 Ravel 的错;脚本半路停下还看不出该修哪儿,所以这儿自己找、找不到就把话说全。
find_dotnet() {
    if [ -n "${DOTNET:-}" ]; then
        if [ -x "$DOTNET" ] || command -v "$DOTNET" >/dev/null 2>&1; then
            printf '%s' "$DOTNET"; return 0
        fi
        echo "DOTNET='$DOTNET' 指的那个东西用不了" >&2
        return 1
    fi
    command -v dotnet >/dev/null 2>&1 && { command -v dotnet; return 0; }
    for p in \
        "$HOME/.dotnet/dotnet" "$HOME/.dotnet/dotnet.exe" \
        "/c/Program Files/dotnet/dotnet.exe" \
        "/mnt/c/Program Files/dotnet/dotnet.exe" \
        "/usr/share/dotnet/dotnet" "/usr/local/share/dotnet/dotnet"
    do
        [ -x "$p" ] && { printf '%s' "$p"; return 0; }
    done
    cat >&2 <<'MSG'
找不到 dotnet。三选一:
  * 装一个 SDK:https://dotnet.microsoft.com/download
  * 把它加进 PATH —— git-bash 里:  export PATH="$PATH:/c/Program Files/dotnet"
  * 或者直接指给脚本:  DOTNET="/c/Program Files/dotnet/dotnet.exe" bash build.sh
MSG
    return 1
}
DOTNET=$(find_dotnet)

# 调的是 Windows 那个 `dotnet.exe` 时,**绝对路径得是 Windows 形式** ——
# git-bash 那边 `pwd -W` 已经给了(`D:/...`);WSL 那边给的是 `/mnt/d/...`,而 dotnet.exe
# 不认那个,得用 `wslpath -w` 翻一道。原生 Linux 的 dotnet 认 `/mnt/...`,所以只对 `.exe` 翻。
win_path() {
    case "$DOTNET" in
        *.exe)
            if command -v wslpath >/dev/null 2>&1; then wslpath -w "$1"
            else printf '%s' "$1"; fi ;;
        *) printf '%s' "$1" ;;
    esac
}

CONF=Release
GC=0x10000000
run_warn=0
run_rebuild=0
run_test=1
test_args=""
have_pick=0

for arg in "$@"; do
    case "$arg" in
        --warn)    run_warn=1 ;;
        --rebuild) run_rebuild=1 ;;
        --no-test) run_test=0 ;;
        --debug)   CONF=Debug ;;
        --release) CONF=Release ;;
        # 透给 `ravel test`:`--fast` 跳过带 `# slow` 的,`--pick=词` 只跑沾那个词的
        --fast)      test_args="$test_args --fast" ;;
        --pick=*)    test_args="$test_args ${arg#--pick=}"; have_pick=1 ;;
        -h|--help) sed -n '2,20p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "不认识的参数 '$arg'(试试 --help)" >&2; exit 2 ;;
    esac
done

# **全量那一趟取消了**:`ravel test` 不给词就报错。先拦一道 —— 别等发布完才发现。
# (`--fast`/`--warn` 是开关,不算挑词。)
if [ "$run_test" = 1 ] && [ "$have_pick" = 0 ]; then
    echo "没给 --pick= —— 全量测试已经取消,不挑词就没得跑。" >&2
    echo "  例:bash build.sh --pick=pattern     /     bash build.sh --no-test" >&2
    exit 2
fi

echo "== 发布($CONF)→ out/ =="
rm -rf out
DOTNET_GCHeapHardLimit=$GC "$DOTNET" publish Ravel.csproj -c "$CONF" -o out

if [ "$run_rebuild" = 1 ]; then
    echo
    echo "== C# 编译(-t:Rebuild) =="
    # 末尾那个 `|| { … }` **不能省**:`set -e` 之下 `log=$(失败的命令)` 会让脚本**当场退出**,
    # 而日志是进了变量的 —— 于是**编译报错时屏幕上什么都没有**(不是"没输出",是这一段压根
    # 没走到)。截住它、把编译器原话倒出来再退。
    log=$(DOTNET_GCHeapHardLimit=$GC "$DOTNET" build Ravel.csproj -c "$CONF" -t:Rebuild -v q --nologo 2>&1) || {
        printf '%s\n' "$log" >&2
        echo "^^^ C# 编译没过 —— 上面是编译器原话" >&2
        exit 1
    }
    if printf '%s\n' "$log" | grep -E ": (warning|error) "; then
        echo "^^^ 上面这些得清掉(记忆里那条:C# 警告要清 obj 重编才算数)" >&2
        exit 1
    fi
    echo "0 警告 0 错误"
fi

if [ "$run_test" = 1 ]; then
    echo
    # `--warn` 那趟是**同一套用例**的超集 —— 只是顺带报"少给一块"那种静默失败
    # (见 diag/264_warn_forgot_call.rav)。所以开了 `--warn` 就**只跑这一趟**:
    # 跑两遍要多等整整一轮(光进程启动就 ~44 秒)。
    if [ "$run_warn" = 1 ]; then
        echo '== 测试(--warn:顺带逮「少给一块」那种静默失败) =='
        DOTNET_GCHeapHardLimit=$GC "$DOTNET" out/ravel.dll --warn test $test_args
    else
        echo "== 测试 =="
        DOTNET_GCHeapHardLimit=$GC "$DOTNET" out/ravel.dll test $test_args
    fi
fi

# 发布产物自洽:在**别的目录**里跑,只认 out/ 那一份(那里没有 lib/)。
echo
echo "== 冒烟:换个工作目录跑 out/ =="
DLL=$(win_path "$ROOT/out/ravel.dll")
tmp=$(mktemp -d)
# `using "repl.rav"` 那一句是故意加的:publish 之后 **`out/lib` 是剥过注释的**
# (见 Ravel.csproj 的 `StripLibComments`),而 `repl.rav` 里那张 ASCII 大图是**原始字符串**
# —— 剥注释最容易在那儿翻车。带上它,冒烟就顺带钉住了"剥完的库还跑得起来"。
printf 'using "repl.rav"\nprint (1 + 1)\n' > "$tmp/smoke.rav"
# 取**最后一行非空**的:输出末尾本来就跟一个空行(`tail -1` 会捞到它)。
# 先 `tr -d '\r'`:管道里的 .NET 在 Windows 上写的是 CRLF,末尾那个空行于是变成单独一个
# "\r",`grep -v '^$'` 认不出来 —— 不先删 \r,这一格会在**跑得好好的**时候报失败。
# 末尾 `|| true` 同理不能省 —— **恰恰是跑不起来的时候**这条管道自身是失败的,少了它
# `set -e` 会让脚本当场退出,底下那句"多半是 out/ 里少了 lib/ 或 plugins/"就永远打不出来,
# 而那正是这一格存在的理由。
#
# 一处**挡不住的小瑕疵**:解释器那份报错是写在 **stdout** 上的(不是 stderr),于是会被
# 这一抓顺走;而 stdout 一旦是管道,.NET 就按 OEM 码页(CP936)写字节 —— 那串中文再吐回
# UTF-8 终端就是乱码。要留下"最后一行"就得抓,所以躲不开;好在底下那句提示是 ASCII 的,
# 该说清的事它说了。(stderr 就别再并进来了:它不抓,直接落终端,反而一切正常。)
got=$(cd "$tmp" && DOTNET_GCHeapHardLimit=$GC "$DOTNET" "$DLL" smoke.rav | tr -d '\r' | grep -v '^$' | tail -1) || true
rm -rf "$tmp"
if [ "$got" = "2" ]; then
    echo "ok"
else
    echo "冒烟没过(期望 2,得到 '$got')—— 多半是 out/ 里少了 lib/ 或 plugins/" >&2
    exit 1
fi
