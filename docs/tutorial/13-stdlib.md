# 13、标准库索引

Ravel 的库都是 `.rav` 源码，放在仓库的 `lib/` 下。`lib/predefined.rav` 会被自动引入，所以迭代器、生成器、`expected`、`exceptions` 这些不用手动 `using`。其余库按需引入：`using "math.rav"`，或者整包 `using "Ravel.Extensions"`(.NET 扩展)。

这一章只做索引：每个库一句话，用到时再去读源码。源码就是文档，名字本身说明用途。

## 13.1 数值与数学

| 库 | 作用 |
| --- | --- |
| `math.rav` | `Math.Pi`、`Math.Square` 这类数学常量与函数 |
| `numbers.rav` | 数值表示与转换 |
| `bits.rav` | 位运算辅助：`Test`、`Count`、`Mask`、`Field`、`Bytes` |
| `random.rav` | 随机数 |
| `hash.rav` | 哈希 |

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
| `iterator.rav` | `IEnumerable`、`IList`、`IMonad`、`Enumerator`、`Generator` 的默认实现 |
| `generator.rav` | 惰性序列 `Generator` 与 `Yield` |
| `sorting.rav` | 排序 |
| `cached.rav` | 记忆化 |
| `monad.rav`、`iomonad.rav` | `?.`、`??` 背后的单子协议 |

`Map`/`Where`/`Foreach`/`Fold`/`SortBy` 这些是引擎成员，不用引入库。`ToList ()`/`ToSet ()`/`ToDict ()`/`Distinct ()`/`Take`/`Skip`/`Concat`/`Join`/`Flatten ()`/`Chunk n`/`Zip ys`/`Group f`/`Frequency ()` 来自 `IEnumerable`。

## 13.3 容器与对象

| 库 | 作用 |
| --- | --- |
| `keys.rav` | `IDict`、`IKey`、`Keyed`(先用 `.Key ()` 取规范键) |
| `enum.rav` | 枚举 |
| `dataclass.rav` | `dataclass` 的数据类 |
| `singleton.rav` | 单例 |
| `structures.rav` | `Ravel.Structures` 里的 `Stack`、`Queue`、`Graph`、`SortedDict` |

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
| `tasks.rav` | 协作式任务：`Tasks.Of`、`Await` |
| `log.rav` | 日志 |

## 13.7 开发与工具

| 库 | 作用 |
| --- | --- |
| `test.rav` | 测试断言与结果汇总 |
| `repl.rav` | 交互式解释器(不带参数跑 `ravel` 时用它) |
| `exceptions.rav` | `Exception`、`IndexError`、`TypeError` 等 |
| `expected.rav` | 成功 / 失败两态的结果值 |
| `amb.rav` | 非确定性回溯：`amb`、`fail`、`require`、`all`、`one` |
| `bench.rav` | 墙钟计时：`Elapsed`、`Bench`、`BenchEach`、`Show` |
| `app.rav` | 一组示例，不是库 |

## 13.8 找东西的办法

```ravel
print (System.Fields ())
```

`System` 是平铺作用域：类对象(`System.List`)、原生函数(`System.Default`)、模块(`System.Math`)都在里面。想看某个模块有哪些名字，就 `print (System.Math.Fields ())`。

类实例上可以问 `Fields ()` 拿到成员名清单；接口里声明的方法用 `impl` 挂上去。
