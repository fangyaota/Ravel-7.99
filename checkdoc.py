# -*- coding: utf-8 -*-
"""校对教程:把**成对**的 ```ravel 代码块跑一遍,和紧随其后的 ```text 输出块比对。

    python checkdoc.py                      # 全查 docs/tutorial/*.md
    python checkdoc.py docs/tutorial/05-functions.md ...

**只校对成对的块**(实例 + 输出)。没跟输出块的 ravel 块跳过 —— 那些是片段,不要求能跑。

**报错只比第一句**:跑出来的完整那坨里带着库的**绝对路径**(`out/…`),那是钉不住的,
所以文档里也只写 `Error: …` 那一行。

要改教程就先跑这个(先备好发布产物:`bash build.sh --no-test`;脚本会把所用 dll 的
修改时间打出来,免得拿一份陈旧的产物校对)。
"""
import io, os, subprocess, sys, tempfile, glob, time

ROOT = os.path.dirname(os.path.abspath(__file__))
# build.sh 只产 out/(Release + `publish -o out`);bin/Debug 那份是 VS Code 按 F5 时编的,
# 拿它校对会和发布产物对不上,所以认 out/ 这一份。
RAVEL = os.path.join(ROOT, 'out', 'ravel.dll')


def run(src):
    with tempfile.TemporaryDirectory() as d:
        p = os.path.join(d, 'x.rav')
        with io.open(p, 'w', encoding='utf-8') as f:
            f.write(src + '\n')
        # 在仓库根跑:教程里的例子按「读者站在仓库根」写(比如 11-tasks 那段要读
        # README.md),换到临时目录当工作目录就会得到「未找到文件」的假差异。
        r = subprocess.run(['dotnet', RAVEL, p], capture_output=True, cwd=ROOT)
        # stdout 被重定向时,子进程的编码取决于运行环境:这台机器上是 UTF-8,
        # 但也有可能是窄字符环境的 GBK。先按 UTF-8 严格解,不成立再退 GBK ——
        # 写死其中一个都会把另一半变成「want: 一 / got: 涓�」那种假差异。
        try:
            raw = r.stdout.decode('utf-8')
        except UnicodeDecodeError:
            raw = r.stdout.decode('gbk', errors='replace')
        if '── Output ──' in raw:
            raw = raw.split('── Output ──', 1)[1]
        return '\n'.join(l.rstrip() for l in raw.split('\n') if l.strip() != '').strip()


def check(path):
    lines = io.open(path, encoding='utf-8-sig').read().split('\n')
    i, n, ok, bad, checked = 0, len(lines), 0, [], 0
    while i < n:
        if lines[i].strip() != '```ravel':
            i += 1
            continue
        block, code, i = i, [], i + 1
        while i < n and lines[i].strip() != '```':
            code.append(lines[i])
            i += 1
        i += 1                                   # 跳过收尾的 ```
        j = i
        while j < n and lines[j].strip() == '':
            j += 1
        # 教程的新格式:代码块之后紧跟一个 ```text 输出块(中间可隔空行),不再有
        # 「执行以上程序会输出如下结果：」那句过渡语。不是 ```text 就说明这是片段,
        # 旁边没有输出,不校对。
        if j >= n or lines[j].strip() != '```text':
            continue                             # 片段:不校对
        want, j = [], j + 1
        while j < n and lines[j].strip() != '```':
            want.append(lines[j])
            j += 1
        i = j + 1                                # 输出块也读完了,从它后面接着找
        got = run('\n'.join(code))
        want_s = '\n'.join(l.rstrip() for l in want).strip()
        checked += 1
        same = got == want_s
        if not same and want_s.startswith('Error:') and '\n' not in want_s:
            same = got.split('\n')[0].strip() == want_s
        if same:
            ok += 1
        else:
            # 代码块开头那一行(1 起);输出块从那儿往后数,改文档时好定位
            bad.append((block + 1, want_s, got))
    print(f'{path}: 校对 {checked} 段,对 {ok},错 {len(bad)}')
    for line, want, got in bad:
        print(f'  第 {line} 行那个块:')
        print('    want: ' + want.replace('\n', '\\n'))
        print('    got:  ' + got.replace('\n', '\\n'))
    return len(bad), checked


def main():
    paths = sys.argv[1:] or sorted(glob.glob(os.path.join(ROOT, 'docs', 'tutorial', '*.md')))
    if not os.path.exists(RAVEL):
        print(f'先备好发布产物:`bash build.sh --no-test`(找不到 {RAVEL})', file=sys.stderr)
        return 2
    # 校对结果和 dll 新旧强相关:把这一份的时间打出来,见到 10 月的就先去重编
    print(f'用 {RAVEL}(修改于 {time.strftime("%Y-%m-%d %H:%M:%S", time.localtime(os.path.getmtime(RAVEL)))})')
    bad_sum = checked_sum = 0
    for p in paths:
        bad, checked = check(p)
        bad_sum += bad
        checked_sum += checked
    # 一段都没校对上,多半是格式又变了(比如输出块不再是 ```text)—— 按失败算,
    # 不能因为"没错"就悄悄退出 0。
    if checked_sum == 0:
        print('没有校对到任何一段:ravel 代码块后面要跟一个 ```text 输出块', file=sys.stderr)
        return 1
    return 1 if bad_sum else 0


if __name__ == '__main__':
    sys.exit(main())
