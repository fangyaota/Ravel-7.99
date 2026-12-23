# 13、标准库索引

Ravel 的库都是 `.rav` 源码，放在仓库的 `lib/` 下。`lib/prelude.rav` 会自动引入，所以迭代器、生成器、排序、时间、异常、`expected` 这些不用手动 `using`；其余库按需引入：`using "math.rav"`，或整包引入 .NET 扩展 `using "Ravel.Extensions"`。

本章只做索引：每个库一句话，用到时再去读源码——源码就是文档，名字本身说明用途。

## 13.1 数值与数学

| 库 | 作用 |
| --- | --- |
| `math.rav` | `Math.Pi`、`Math.Square` 这类数学常量与函数 |
| `numbers.rav` | 数值表示与转换 |
| `bits.rav` | 位运算辅助：`Test`、`Count`、`Mask`、`Field`、`Bytes` |
| `random.rav` | 随机数 |
| `hash.rav` | 哈希 |

**实例**

```ravel
using "math.rav"
print (Math.Pi)
print (Math.Square 5)
```

```text
3.141592653589793
25
```

## 13.2 序列与函数

| 库 | 作用 |
| --- | --- |
| `iterator.rav` | `IEnumerable`、`IEnumerator`、`IList`、`Enumerator`、`RangeCursor`（`IEnumerable` 的默认实现） |
| `generator.rav` | 惰性序列 `Generator` 与 `Yield` |
| `monad.rav` | `IMonad`、`Option`、`Some`、`None`（`?.`、`??` 背后的单子协议） |
| `iomonad.rav` | `IO` 的单子实现 |
| `sorting.rav` | 排序 |
| `cached.rav` | 记忆化 |
| `func.rav` | `Func.Gather n g`：收满 `n` 个值后打包成列表交给 `g` |

`Map` / `Where` / `Foreach` / `Fold` / `SortBy` 这些是引擎成员，不用引入库；`ToList ()` / `ToSet ()` / `ToDict ()` / `Distinct ()` / `Take` / `Skip` / `Concat` / `Join` / `Flatten ()` / `Chunk n` / `Zip ys` / `Group f` / `Frequency ()` 来自 `iterator.rav` 的 `IEnumerable`，先 `using "iterator.rav"` 才能用。

`Func.Gather n g` 收齐 `n` 个值之后把它们打包成一个列表交给 `g`，返回 `g` 的返回值；收齐之前它返回的是「只再收一个值」的函数：

**实例**

```ravel
using "func.rav"
pack3 := Func.Gather 3 ((xs: list) => { xs.Join "-"; })
print (pack3 "a" "b" "c")
```

```text
a-b-c
```

## 13.3 容器与对象

| 库 | 作用 |
| --- | --- |
| `keys.rav` | `IDict`、`IKey`、`Keyed`（先用 `.Key ()` 取规范键） |
| `enum.rav` | 枚举 |
| `dataclass.rav` | `dataclass` 数据类（见 8.6） |
| `singleton.rav` | 单例 |
| `copyable.rav` | `ICopyable`：能复制的值（见 7.8） |
| `generic.rav` | 泛型 `Generic ["T"]`（见 8.10） |
| `optics.rav` | 透镜与遍历：`Field "x"` / `Index i` / `KeyAt "k"` / `Each`，组合用 `Then`；应用器 `Get` / `Set` / `Over` / `GetAll` / `OverAll`；和类型用 `Prism` 配 `Match` / `Review` / `SetThrough`，只看第一格用 `Preview` |
| `structures.rav` | `Ravel.Structures` 里的 `Stack`、`Queue`、`Graph`、`SortedDict` |

**实例**

```ravel
using "structures.rav"
s := Structures.Stack ()
s.Push 1
s.Push 2
print (s.Pop ())
```

```text
2
```

## 13.4 文本与格式

| 库 | 作用 |
| --- | --- |
| `text.rav` | 字符串处理 |
| `format.rav` | 表格化的对齐输出 |
| `encoding.rav` | 编码转换 |
| `regex.rav` | 正则 |
| `csv.rav` | CSV 读写 |
| `xml.rav`、`html.rav` | XML / HTML 构造与解析 |
| `table.rav` | 宽字符宽度表 |
| `terminal.rav` | 终端控制 |
| `docsite.rav` | 从 `.rav` 生成文档站 |

## 13.5 IO 与系统

| 库 | 作用 |
| --- | --- |
| `io.rav` | 文件读写、目录遍历 |
| `glob.rav` | 路径匹配 |
| `args.rav` | 命令行参数 |
| `native.rav` | 加载 .NET 扩展 |
| `adaptor.rav` | .NET 类型与 Ravel 值互相适配 |
| `crypto.rav` | 加密散列 |
| `zip.rav` | 压缩包 |
| `time.rav` | 时间与解析 |

## 13.6 网络、并发与服务

| 库 | 作用 |
| --- | --- |
| `http.rav` | HTTP 客户端 |
| `httpd.rav` | HTTP 服务端 |
| `sqlite.rav` | SQLite |
| `tasks.rav` | 协作式任务（见第 11 章） |
| `log.rav` | 日志 |

## 13.7 开发与工具

| 库 | 作用 |
| --- | --- |
| `test.rav` | 测试断言与结果汇总 |
| `repl.rav` | 交互式解释器（不带参数跑 `ravel` 时用它） |
| `exceptions.rav` | `Exception`、`IndexError`、`TypeError` 等 |
| `expected.rav` | 成功 / 失败两态的结果值 |
| `amb.rav` | 非确定性回溯：`amb`、`fail`、`require`、`all`、`one` |
| `bench.rav` | 墙钟基准：`Elapsed`、`Bench`、`BenchEach`、`Show`、`Cases`、`Filter`、`RunSuite`、`ShowSuite`、`TestOverall` |
| `app.rav` | 一组示例，不是库 |
| `pdb.rav` | 逐行调试器：断点、单步、查看调用栈与作用域 |

## 13.8 找东西的办法

想看一个模块有哪些名字，用 `Fields ()`。

**实例**

```ravel
using "math.rav"
print ((Math.Fields ()).Contains "Pi")
```

```text
true
```

**说明**

- 类实例上也可以问 `Fields ()`，拿到成员名清单。
- `System` 是平铺作用域：类对象（如 `System.List`）、原生函数（如 `System.Default`）、子模块都在里面；但 `math.rav` 交回的 `Math` 是独立的模块值，不在 `System` 下面——所以查它的名字用 `Math.Fields ()`，不是 `System.Math.Fields ()`。

## 13.9 调试追踪

`System.SetTrace` 装一个逐行回调，传 `()` 取消。回调收到一个字典，键为 `file`、`line`、`column`、`scope`；`scope` 是该行所在作用域的作用域值，包装同一作用域的两个作用域值用 `==` 判等。回调运行时不触发追踪。

**实例**

```ravel
lines := []
f := () => {
    handler := (e: dict) => {
        lines.Add (e.At "line")
    }
    System.SetTrace handler
    a := 1
    b := 2
    System.SetTrace ()
}
f ()
print lines
```

```text
[7 8 9]
```

**说明**

- 进入新的一行源码时触发；同一行上连续执行的指令只报一次，循环按行重复触发。
- 库文件（如 `lib/prelude.rav`）的代码也会触发，可按 `file` 过滤。

## 13.10 动态求值

`eval` 有两种写法：`eval "代码"` 在当前作用域执行；`eval scope "代码"` 在给定的作用域值里执行。作用域值由 `System.CurrentScope ()` 取到，可以读、改、定义那个作用域里的名字。传一个作用域再传代码时，也可以先把作用域给出去，得到一个等待代码的函数。

**实例**

```ravel
x := 10
s := System.CurrentScope ()
print (eval s "x + 5")
eval s "x = 20"
print x
print (eval "x + 1")
```

```text
15
20
21
```

**说明**

- `eval` 的代码按 Ravel 源码编译，编译错误的行号相对 `<eval>`。
- 给定的作用域决定名字的查找起点：内层名字改动该作用域里的变量，定义的新名字留在该作用域。

## 13.11 调试器

`lib/pdb.rav` 是 Python pdb 风格的逐行调试器。`Pdb.RunFile "脚本.rav"` 调试一个文件，`Pdb.RunSource "源码"` 直接调试一段源码；交互时从标准输入读命令。脚本里需要预置命令时可用 `Pdb.RunSourceWithCommands "源码" ["n" "p x" "c"]` 或 `Pdb.RunFileWithCommands "脚本.rav" [...]`。

**实例**

```ravel
using "pdb.rav"
Pdb.RunSourceWithCommands "x := 1\ny := x + 1\nprint y\n" ["n" "p x" "c"]
```

```text
> <source>:1
-> x := 1
> <source>:2
-> y := x + 1
1
2
```

**说明**

- 被调试源码在 `eval` 里执行，库文件的代码不触发停靠。
- 命令：`l` 看周围代码（`ll` 看整个文件），`s` 进函数，`n` 下一行，`r` 返回，`c` 继续，`b 行号` 下断点，`tbreak 行号` 临时断点，`cl` 清除断点，`p 表达式` 求值，`! 语句` 改值，`w` 看调用栈，`u`/`d` 切换栈帧，`locals` 看当前帧的局部变量，`h` 看帮助，`q` 退出。
- 进入一个函数时会先在它的定义行停一次（编译器在这里检查参数类型），按 `n` 进入函数体。
- 被调试源码里调用 `Pdb.SetTrace ()` 会在下一行停下。

## 13.12 基准测试

`lib/bench.rav` 是墙钟基准套件。`Bench.Cases ()` 返回内置用例表，按组分为 `num`、`control`、`func`、`list`、`dict`、`set`、`string`、`object` 与 `clbg`（`binary-trees`、`n-body`、`spectral-norm`、`fannkuch-redux`、`mandelbrot`）；`Bench.Filter cases word` 按用例名或组名筛选；`Bench.RunSuite cases runs` 每项先预热一次、再计时 `runs` 次，返回含 `name`、`group`、`runs`、`total`、`min`、`avg` 的结果表；`Bench.ShowSuite results` 打印结果表；`Bench.TestOverall ()` 对全部用例各跑 5 轮并直接打印结果。

**实例**

```ravel
using "bench.rav"
c := Bench.Case "spin" "demo" (() => {
    i := 0
    while { i < 100000; } {
        i += 1
    }
    i
})
r := (Bench.RunSuite [c] 3).At 0
print (r.At "name")
print (r.At "runs")
```

```text
spin
3
```

**说明**

- `Bench.Case name group fn` 构造自定义用例；`Bench.Bench n fn` 返回 `runs`、`total`、`min`、`avg` 四个键；`Bench.Elapsed fn` 返回一次运行的毫秒数。
- 用例表里的结果字典用 `.At` 读取。
- `Bench.Show` 打印单个 `Bench.Bench` 的结果；`Bench.BenchEach n xs f` 对列表每项运行一次并返回结果表。
