# 14、速查与易错点

## 14.1 定义与赋值

```ravel
x := 1                 # 定义
x : int = 1            # 带类型的定义(等价写法)
x : int                # 只声明，值是 default int
x = 2                  # 写回已有变量
x += 1                 # 复合写回：+= -= *= /= %=
[x y] := [1 2]         # 解构定义
[a b] = pair           # 解构写回
y ::= 1                # 类体里的字段定义
init := 1              # 构造器的名字是 init
```

`:=` 只在当前作用域找重名；外层同名变量不会被覆盖，会新开一个遮蔽的内层变量。

## 14.2 字面量

```ravel
1  2 ** 10  1.5  2.0     # int / int / real / real
"abc"  'x'  f"n={1 + 2}" # string / char / 插值字符串
true  false  ()          # bool / bool / void
[1 2 3]  {1 2}  {"a" -> 1}   # list / set / dict
1 -> "a"                 # pair
(1..5)  [1..5)           # Range
```

## 14.3 运算符优先级(从松到紧)

| 档 | 运算符 |
| --- | --- |
| 1 | `a if c else b`(右结合) |
| 2 | `\|\|`、`or` |
| 4 | `\|` |
| 6 | `&`、`^` |
| 8 | `&&`、`and` |
| 10 | `<` `>` `<=` `>=` `==` `!=` `===` `!==` `:` `<:` `:>`(同档可串成链式比较) |
| 11 | `->`(右结合，造 pair) |
| 12 | `<<` `>>` `<<<` `>>>` |
| 14 | `+` `-` |
| 16 | `*` `/` `%` |
| 18 | `**`(右结合) |

赋值与 `|>`/`<|` 比上表都松；`|>` 左边是表达式、右边是一个成员或运算符。

## 14.4 管道与组合

```ravel
5 |> + 1              # 6，右边是运算符时用它封左侧
[1 2] |> .Count ()    # 2，右边是成员时直接挂
1 + <| add 2 3        # 封右操作数
f >> g                # 先 f 后 g
f << g                # 先 g 后 f
f.Prepend inj         # 这次调用先跑 inj(拿到调用作用域)
```

行首写 `.` 或 `?.` 等价于上一行末尾写了 `|>`。

## 14.5 控制流

```ravel
cond { A; } { B; }          # 必须两个块
while (cond) { … }
cond.While { … }            # 同上，条件写成函数时
xs.Foreach (x: object) => { … }
[1 2 3].Chunk 2   # [[1 2] [3]]；另有 Flatten ()/Zip ys/Group f/Frequency ()
a if c else b               # 挑值，优先级 1
do { … }
with (obj) { … }
try { … } (e: Exception) => { … }
@loop while (true) { break; }
```

`return`/`break`/`continue` 由 `#[MoreControlFlow = …]` 控制，默认开；写 `#[MoreControlFlow = false]` 关掉后它们退回普通名字。

## 14.6 函数与洞

```ravel
f := (x: int) => { x * 2; }
g := (a b) => { a + b; }        # 参数用空格分隔
h := _ + 1                      # 洞：h(1) 得 2
k := _ + _                      # 两参：k(1 2) 得 3
p := (x) => { x; } | (x: int) => { x + 1; }   # 兜底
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
x for x in [1 2]                # Generator(惰性)
s[]   s{}   s{->}               # 转 list / set / dict，紧贴写
```

`for` 后面那格是完整模式：`[[k v] for [k v] in pairs]`、`[x for (x: int) in xs]` 都成立。

Json：`Json.FromString s` 解析文本、`Json v` 包裹普通值、`string j` 写回、`j.Extract ()` 换回普通值。

## 14.8 类与接口

```bash
Point ::= class { x := 0; y := 0 }
Vec ::= class { + := (o) => { Vec (self.x + o.x) } }
impl (IEnumerable Point {;})
```

`:`、`===`、`!==`、`->` 四个运算符钉住，类里 `:=` 遮不掉它们；其余运算符可以自定义。

## 14.9 易错点

1. 单块 `cond { A; }` 静默不执行，值是待调函数。挑一支跑必须给两个块。
2. `f () > 1` 读成 `f (() > 1)`。拿调用结果参与运算要写 `(f ()) > 1`。
3. 单行块要 `;`：`x > 0 { print 1; }` 才是块，`{ print 1 }` 是 Set。
4. 列表字面量里空格断调用：`[a b]` 是两个元素，`[a (f x)]` 才是一个调用结果。
5. `5 |> .ToList ()` 之后还是 `Generator` 时要显式 `ToList ()`；list 源才是急的。
6. `print (2 ** 100)` 先按 int 算，溢出后不会自动升 bigint。
7. 字典当序列枚举的是 `[键 值]`，`Min ()`/`Join` 这类成员看到的是两格项，按值算要先 `.Values ()`。

## 14.10 命令行与指令

```text
ravel <脚本>            # 跑脚本
ravel                   # 交互式(REPL)
ravel test class        # 跑用例组，--pick= 必填
ravel strip lib         # 去注释
ravel ast -s -o <目录>  # 去糖后的源码
```

```ravel
#[MoreControlFlow = false]
#[IgnoreTypes = true]
#[NoLower = true]
#[Include = "lib/radix.rav"]
```
