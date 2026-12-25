# 14、速查与易错点

## 14.1 定义与赋值

```ravel
x := 1                 # 定义
x : int = 1            # 带类型的定义
x : int                # 类型判定：值为 int 时得 true，不绑定名字
x = 2                  # 写回已有变量
x += 1                 # 复合写回：+= -= *= /= %=
[x y] := [1 2]         # 解构定义
[a b] = p              # 解构写回（p 是一个 pair）
y ::= 1                # 类体里的字段定义
```

`:=` 只在当前作用域找重名；外层同名变量不会被覆盖，会新开一个遮蔽的内层变量。

## 14.2 字面量

```ravel
1  2 ** 10  1.5  2.0     # int / int / real / real
1_000  0xFF  0b1010  0o17  1e3  1.5e-2  # 下划线、进制前缀、指数
5n  5f  5i               # bigint / real / int，后缀直接定档；超 int 的大数必须加 n
"abc"  'x'  f"n={1 + 2}" # string / char / 插值字符串
"""原样
多行"""                  # 多行原始字符串，反斜杠不转义
true  false  ()          # bool / bool / void
[1 2 3]  {1 2}  {"a" -> 1}   # list / set / dict
1 -> "a"                 # pair
(1..5)                   # Range
```

带小数点或指数的字面量是 `real`，后缀 `f`/`i`/`n` 分别定档为 real/int/bigint；`.5`、`1.`、`1e`、`0b102`、`123abc` 都不是合法的数字字面量。

## 14.3 运算符优先级（从紧到松）

| 档 | 运算符 |
| --- | --- |
| 18 | `**`（右结合） |
| 17 | 一元 `!` `-` `+` |
| 16 | `*` `/` `%` |
| 14 | `+` `-` |
| 12 | `<<` `>>` `<<<` `>>>` |
| 11 | `->`（右结合） |
| 10 | `<` `>` `<=` `>=` `==` `!=` `===` `!==` `:` `<:` `:>`（同档可串成链式比较） |
| 8 | `&&`、`and` |
| 6 | `&`、`^` |
| 4 | `\|` |
| 2 | `\|\|`、`or` |
| 1.5 | `??`（右结合） |
| 1 | `a if c else b`（右结合） |
| 0 | `=`、`+=` 等赋值 |

`|>` / `<|` 比上表都松：左边是表达式，右边是一个成员或运算符。`??=` 与赋值同档。

## 14.4 管道与组合

```ravel
5 |> + 1              # 6，右边是运算符时封左侧
[1 2] |> .Count ()    # 2，右边是成员时直接挂
1 + <| add 2 3        # 封右操作数
f >> g                # 先 f 后 g
f << g                # 先 g 后 f
f.Prepend inj         # 这次调用先跑 inj（拿到调用作用域）
```

行首写 `.` 或 `?.` 等价于上一行末尾写了 `|>`。

## 14.5 控制流

```ravel
cond { A; } { B; }          # 必须两个块
while { i < 3; } { …; }     # 条件块 + 体块
c.While { …; }              # 条件已是函数时
xs.Foreach (x: object) => { … }
[1 2 3].Chunk 2             # [[1 2] [3]]；另有 Flatten () / Zip ys / Group f / Frequency ()
a if c else b               # 挑值，优先级 1
do { … }
do { x :< [1 2]; [x * 2] }  # :< 从单子里取值（绑定箭头是 :<，不是 <-）
with obj { … }
try { … } (e: Exception) => { … }
@loop while { true; } { break loop; }
```

`return` / `break` / `continue` 由 `#[MoreControlFlow …]` 控制，默认开（块内生效，出块恢复）；写 `#[MoreControlFlow false]` 关掉后它们退回普通名字。

## 14.6 函数与洞

```ravel
f := (x: int) => { x * 2; }
g := (a b) => { a + b; }        # 参数用空格分隔
h := _ + 1                       # 洞：h 1 得 2
k := _ + _                       # 两参：k 1 2 得 3
p := (x) => { x; } | (x: int) => { x + 1; }   # 兜底
t := ~(1 + 2)                   # 包成块，t () 得 3
```

紧贴的圆括号就是实参：`f(1)` 是调用，`f (1)` 是并列实参。

## 14.7 容器与推导式

```ravel
[1 2] + [3]        # [1 2 3]
{1 2} + {2 3}      # {1 2 3}
{1 2} - {2}        # {1}
[1 2] - [1]        # [2]

[x * 2 for x in [1 2 3]]        # [2 4 6]
{x for x in [1 1 2]}            # {1 2}
{k -> v for [k v] in [["a" 1]]} # {a: 1}
x for x in [1 2]                # Generator（惰性）
s[]   s{}   s{->}               # 转 list / set / dict，紧贴写
```

`for` 后面那格是完整模式：`[[k v] for [k v] in pairs]`、`[x for (x: int) in xs]` 都成立。

Json：`Json.FromString s` 解析文本、`Json v` 包裹普通值、`string j` 写回、`j.Extract ()` 换回普通值。

ByteCodes：`t.Evaluate ()` 执行、`t.Count ()`、`t.Consts ()`、`t.Names ()`、`t.Lines ()`（只有指令行）、`t.ToString ()`；`ByteCodes """…"""` 或多行块 `ByteCodes { … }` 用指令行生成字节码（每行一条指令，写法同 `#[Inline]`）。内联字节码：`#[Inline { … }]` 或 `#[Inline """…"""]`，常量与名字直接写。

编译时求值：`#[Eval 表达式]` 在编译时算出结果并嵌入字节码（同层的 `#[Eval]` 共用一个作用域，嵌套的 `#[Eval]` 使用独立作用域）；结果支持内置值类型以及由它们组成的列表、集合、字典、范围。

## 14.8 类与接口

```ravel
Point ::= class {
    x := 0
    y := 0
    init = (a: int b: int) => { x = a; y = b; this; }
}
Vec ::= class {
    init = (a: int b: int) => { x = a; y = b; this; }
    + := (o) => { Vec (this.x + o.x) (this.y + o.y); }
}
impl (I C { … })    # 接口 I 接到类 C 上，实现块里 instance 指实例
```

`:`、`===`、`!==`、`->` 四个运算符由语言钉住，类里 `:=` 遮不掉它们；其余运算符可以自定义。

## 14.9 易错点

1. 单块 `cond { A; }` 静默不执行，值是待调函数。挑一支跑必须给两个块。
2. `f () > 1` 读成 `f (() > 1)`。拿调用结果参与运算要写 `(f ()) > 1`。
3. 单行块要 `;`：`x > 0 { print 1; }` 才是块，`{ print 1 }` 是集合。
4. 列表字面量里空格断调用：`[a b]` 是两个元素，`[a (f x)]` 才是一个调用结果。
5. 裸推导式 `x for x in xs` 交回 `Generator`，要显式 `.ToList ()` 才成 list。
6. `2 ** 100` 按 int 算，溢出报错，不会自动升 `bigint`；大数先写 `5n ** 100` 或转 `bigint`。
7. 字典当序列枚举的是 `[键 值]`，`Min ()` / `Join` 这类成员看到的是两格项，按值算要先 `.Values ()`。

## 14.10 命令行与指令

```text
ravel <脚本>            # 跑脚本
ravel                   # 交互式（REPL）
ravel test <词>         # 跑名字带这个词的用例，一次最多 20 个
ravel strip lib         # 去注释
ravel ast -s -o <目录>   # 去糖后的源码（.rava）
ravel bc -o <目录> <文件> # 可视化字节码（.ravb）
ravel compile <文件>     # 生成 __ravelcache__ 里的 .ravc 缓存
ravel decompile <文件>   # .ravc / .ravb 反编译回 .rav（-o 指定目录）
ravel obfuscate <文件>   # 混淆用户名字，输出 .obf.rav（-o 指定目录）
```

```ravel
#[MoreControlFlow false]
#[IgnoreTypes true]
#[Inline {
    LdCst 1
    LdCst 2
    CalMbr "+"
}]
#[AggressiveInline true]
#[NoLower true]
#[Include "lib/radix.rav"]
```
