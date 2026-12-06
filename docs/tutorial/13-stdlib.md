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
| `func.rav` | `Gather n g`：收满 `n` 个值后打包成列表交给 `g` |

`Func.Gather n g` 收齐 `n` 个值之后把它们打包成一个列表再交给 `g`，返回 `g` 的返回值；收齐之前它返回的是"只再收一个值"的函数：

```ravel
using "func.rav"
pack3 := Func.Gather 3 ((xs: list) => { xs.Join "-"; })
print (pack3 "a" "b" "c")
```

```text
a-b-c
```

`Map`/`Where`/`Foreach`/`Fold`/`SortBy` 这些是引擎成员，不用引入库。`ToList ()`/`ToSet ()`/`ToDict ()`/`Distinct ()`/`Take`/`Skip`/`Concat`/`Join`/`Flatten ()`/`Chunk n`/`Zip ys`/`Group f`/`Frequency ()` 来自 `IEnumerable`。

## 13.3 容器与对象

| 库 | 作用 |
| --- | --- |
| `keys.rav` | `IDict`、`IKey`、`Keyed`(先用 `.Key ()` 取规范键) |
| `enum.rav` | 枚举 |
| `dataclass.rav` | `dataclass` 的数据类 |
| `singleton.rav` | 单例 |
| `copyable.rav` | `ICopyable`：能复制的值（容器、`Json`、各值类型） |
| `generic.rav` | 泛型：`Generic ["T"]`，`Box int` 得到具体类；`Generic 父类 ["T"] {…}` 带父类；`Generic 元类 父类 ["T"] {…}` 交给别的元类建类 |
| `optics.rav` | 透镜与遍历（profunctor）：`Field "x"` / `Index i` / `KeyAt "k"` / `Each`，组合用 `Then`；应用器 `Get` / `Set` / `Over` / `GetAll` / `OverAll`。和类型用 `Prism` 配 `Match` / `Review` / `SetThrough`，只看第一格用 `Preview` |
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

## 13.9 泛型：`Generic`

`Generic ["T" …]` 在定义时只写**参数名**；`Box int` 给类型实参，得到一个**具体类**（同一个泛型、同一组类型实参只建一次），类名带实参：`Box<Integer>`。运行期泛型：字段值不按参数检查。

类收什么实参，**由类体自己写的 `init` 决定** —— 与普通类一个规矩：写了 `init` 就按它收，没写就是无参构造。

```ravel
using "generic.rav"

Box ::= Generic ["T"] {
    value: object = ()
    init = (v: object) => { value = v; this; }
}
print (string (Box int))                  # 类
print (string ((Box int) == (Box int)))   # 同一个类
b := Box int 42                           # 实例
print b.value
```

```text
Box<Integer>
true
42
```

三条规矩：参数名必须是字符串、不重复、能当标识符（**声明时**就查，`Generic ["T" "T"]` 当场报错）；字段必须带初始值（类体在每个实例上重跑，没有初值的字段等于对未定义的名字赋值）；`_` 开头的成员留给 `Generic`。

也可以带父类：`Generic 父类 ["T"] { 类体 }`；不带父类仍旧写两段 `Generic ["T"] { 类体 }`。父类的字段保留默认值，实例当然也是父类的实例。

再往前一格，可以指定"由哪个元类来建这个类"：`Generic 元类 父类 ["T"] { 类体 }`，没有父类就写 `object`。类型实参照样会在类体里以名字出现，而建类这件事交给那个元类 —— 于是 `variant`、`dataclass` 这些也能吃到类型参数。

实参的读法只有按个数这一条：`Generic ["T"] { 类体 }` 两段；`Generic 父类 ["T"] { 类体 }` 三格，那第一格是父类；`Generic 元类 父类 ["T"] { 类体 }` 四格，前两格依次是元类和父类。

```ravel
using "generic.rav"
using "variant.rav"

Opt ::= Generic variant object ["T"] {
    Some := {
        v: T = default T
    }
    None := { ; }
}

oi := Opt int
s := oi.Some 5
print (string oi)
print (string s.v)
print (string (s : oi))
```

```text
Opt<Integer>
5
true
```

```ravel
using "generic.rav"

Base ::= class {
    tag: object = "b"
    Hello := () => { "hi " + (string tag); }
}

Tagged ::= Generic Base ["T"] {
    value: object = ()
    init = (v: object) => { value = v; this; }
}

t := Tagged int 42
print (string (Tagged int))
print t.value
print t.tag
print (t : Base)
print (t.Hello ())
```

```text
Tagged<Integer>
42
b
true
hi b
```

## 13.10 `ICopyable`：能复制的值

`Copy ()` 不是每个值都有：容器（list / set / dict）、`Json` 与各值类型（整数、实数、分数、大数、字符串、字符、bool、`()`、`pair`、区间）实现 `ICopyable`，自定义类不实现。想收窄参数就写 `(x : ICopyable)`。

```ravel
using "copyable.rav"

C ::= class {

    v: int = 1
}
print ((5) : ICopyable)
print ([1 2] : ICopyable)
print ((C ()) : ICopyable)
```

```text
true
true
false
```
