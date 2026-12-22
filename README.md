# Ravel

一门解释型语言。引擎用 C# 写，标准库用 Ravel 自己写 —— 凡是这门语言自己写得出来的，就不写在 C# 里。注释、文档、报错全是中文。

设计上的取舍记在 [`docs/adr/`](docs/adr/)。

## 长什么样

```ravel
# 没有关键字：条件就是"布尔值收两个块"
fact := (n: int) => { (n <= 1 { 1; } { n * (fact (n - 1)); }); }
print (fact 5)                        # 120
```

```ravel
# 数据类：写几个字段，自动拿到打印、相等、按位置构造
using "dataclass.rav"
Point ::= dataclass {
    x: int = 0
    y: int = 0
}
p := Point 1 2
print p                               # Point(x=1, y=2)
print (p == (Point 1 2))              # true
```

```ravel
# 序列方法来自接口的默认实现：列表、区间、生成器、Option 一样白拿
Users := ["ada" "bob" "cyd"]
print (Users.Where ((s: string) => { s == "bob"; }) |> .ToList ())   # [bob]
print (Users.Map ((s: string) => { s + "!"; }) |> .ToList ())       # [ada! bob! cyd!]
```

```ravel
# 没有 null：可能没有值的地方交回 Option，用 ValueOr 收口
Users := ["ada" "bob" "cyd"]
print ((Users.TryFind ((s: string) => { s == "bob"; })).ValueOr "没人")   # bob
print ((Users.TryFind ((s: string) => { s == "zed"; })).ValueOr "没人")   # 没人

# 报错按类分，可以按类型接
try { 1 + "a"; } (e: TypeError) => { print ("类型错: " + e.Message); }
# 类型错: 运算符 '+' 不支持 String 操作数
```

上面代码里的注释，就是它跑出来的输出。

## 有什么

- **没有关键字**：`with`、`use`、`impl`、`eval` 都是普通名字，绑在标准库上；布尔值自己就能调用，`(true { 甲 } { 乙 })` 挑一支跑。
- **柯里化**：`f a b` ≡ `(f a) b`，配套 `_` 占位、`+.1` 这种留空左操作数的节、`|>` 与 `<|`。
- **原始字符串**：`"""…"""` 里一个字符都不动，块按收尾引号对齐。
- **接口 + 默认实现**：`impl` 一个接口，它那一族默认方法立刻都有。
- **元类**：`dataclass`、`enum`、`variant`（带载荷的变体 + 多子句分派）、`singleton`、`Generic` —— 都是库里的 Ravel 代码，不是引擎特例。
- **一等续延**：`callcc` 交回的值有类型 `Continuation`，`try` 和生成器都建在它上面。
- **`do { }`**：`x :< xs` 折成 Bind 链，Option、序列、Io 都在这一族里。
- **容器**：list / set / dict，加上 `Stack`、`Queue`、`Deque`、`Heap`、`SortedDict`、`SortedSet`、`Graph`。
- **出得了网**：HTTP 客户端与服务端、JSON、XML、CSV、ZIP、正则、时间、终端、任务、SQLite。
- **错误按类分**：`TypeError`、`NameError`、`KeyError`、`IoError` 这些都挂在 `Exception` 下。
- **报错文案可翻译**：`--lang en` 换一门语言，缺的键回退中文。
- **REPL 本身是 Ravel 写的**。
- **全中文**：注释、文档、报错、提交信息。

## 跑起来

```bash
bash build.sh --pick=lang        # 编译发布到 out/、跑匹配的用例、再冒烟
dotnet out/ravel.dll             # REPL
dotnet out/ravel.dll hello.rav   # 跑一个脚本
dotnet out/ravel.dll test lang   # 跑用例（要挑词，一次最多 20 个文件）
```

其余参数见 `bash build.sh --help`。

## 文档

| 想干什么 | 读哪儿 |
|---|---|
| 学这门语言 | [`docs/tutorial.md`](docs/tutorial.md)（从 Hello World 到元类，带输出） |
| 改引擎，或看某个设计为什么这样 | [`docs/adr/`](docs/adr/) |
| 上手写库 | [`lib/`](lib/) —— 全是 Ravel，挑一个照着写 |

## 仓库结构

```
Ravel.Core/        值类型、作用域、内置类、运行时共享层
Ravel.Compiler/    词法、语法、AST、字节码编译器
Ravel.Interpreter/ 解释器与系统模块
Ravel.Decompiler/  字节码反编译器
Ravel.Obfuscator/  源码混淆器
Ravel.Cli/         命令行入口与测试运行器
Ravel.Eval/        编译器扩展：编译时求值（`#[Eval]`）
Ravel.Structures/  官方插件：数据结构那一族
Ravel.Extensions/  官方扩展：几个库的本机半边
lib/               标准库，用 Ravel 写
tests/             golden 用例
examples/          例子
docs/              教程与 ADR
i18n/              报错文案
vscode-ravel/      VS Code 扩展
```

## VS Code

打开仓库就有任务：`Ctrl+Shift+B` 跑当前文件，`F5` 调试；命令面板里还能挑词跑测试、开 REPL。

扩展不是打开仓库就生效的，要接进扩展目录（目录联接，改源码、重载窗口就见效）。`.rava` 按 Ravel 源码高亮，`.ravb` 按字节码转储格式高亮：

```bash
cd "%USERPROFILE%\.vscode\extensions"
cmd //c mklink /J "ravel.ravel-language-0.7.0" "D:\path\to\ravel\vscode-ravel"
```

版本号在文件夹名里，`package.json` 升了顺手改这个名。

## 友情链接

[Bish](https://github.com/labbish/Bish) —— 另一门 .NET 语言（字节码 VM、LSP、插件），感谢它的大力支持。

## 许可

[Apache-2.0](LICENSE)
