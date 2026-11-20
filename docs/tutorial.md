# Ravel 教程

Ravel 是一门带一等续延、模式匹配与运算符重载的解释型语言，实现是单个 .NET 控制台程序。这份教程按语言部件分章：每章只讲一件事 —— 要解决什么问题、代码怎么写、跑出来是什么。示例都在当前版本上实跑过。

想当网页看(左边目录、右边正文、上一篇/下一页)：

```bash
ravel examples/serve.rav        # 生成 + 起服务器，浏览器里打开它印出来的地址
ravel examples/site.rav         # 只生成到 site/，双击 site/index.html 也能看
```

## 目录

1. [起步](tutorial/01-start.md) —— 第一段程序，`:=`、`print`、REPL 与命令行的四个子命令。
2. [值与类型](tutorial/02-values.md) —— 数值、字符串、容器、`pair`、`typeof`、`default`，`==` 与 `===`。
3. [表达式](tutorial/03-expressions.md) —— 算术、比较、逻辑、类型判定、管道、链式比较、三元、下标与区间。
4. [控制流](tutorial/04-control.md) —— `cond` 要两个块、`while`、`Foreach`、早期退出、`try`、标签。
5. [函数](tutorial/05-functions.md) —— lambda、洞与部分应用、参数类型、守卫、`|` 兜底、组合、`seal`。
6. [模式](tutorial/06-patterns.md) —— 名字、字面量、解构、对象模式、位置模式、守卫。
7. [容器](tutorial/07-collections.md) —— list / set / dict / pair、成员与运算符、推导式、下标。
8. [类与接口](tutorial/08-classes.md) —— `init`、`self`、访问控制、`property`、运算符定义、`impl`。
9. [模块](tutorial/09-modules.md) —— `ravel "…"`、`using`、`#` 指令、`System`。
10. [错误处理](tutorial/10-errors.md) —— `throw`、`try`、异常类型、`|` 拒收与 `reject`。
11. [并发](tutorial/11-tasks.md) —— 协作式任务，`Tasks.Of` 与 `Await` 何时让出。
12. [服务端与网络](tutorial/12-server.md) —— HTTP 客户端与服务端、SQLite、套接字。
13. [标准库索引](tutorial/13-stdlib.md) —— `lib/` 下每个库一句话，怎么自己找名字。
14. [速查与易错点](tutorial/14-cheatsheet.md) —— 语法速查、优先级表、最常见的坑。

先读 01、02、04 能写出带判断和循环的小程序；再读 05、07 处理列表与函数；类、模式、模块按需查。

## 想深挖

- [CONTEXT.md](../CONTEXT.md) —— 求值器架构与语言取舍。
- [docs/adr/](adr/) —— 几条大决定。
- [examples/](../examples/) —— 能跑的例子：猜数字、lambda 演算、Brainfuck、协作式任务、真出网、画模块引用图。
- `tests/` —— golden 用例，找某个特性的边界时最全。
