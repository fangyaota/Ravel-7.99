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
| `bench.rav` | 墙钟计时：`Elapsed`、`Bench`、`BenchEach`、`Show` |
| `app.rav` | 一组示例，不是库 |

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
