# 10、错误处理

程序出错时，`throw` 主动抛出，`try` 接住处理，`|` 按类型分流，`reject` 在函数支之间传递。本章逐一介绍。

## 10.1 抛出与接住

`throw` 抛出一个异常对象，`try … (e: Exception) => { … }` 接住：

**实例**

```ravel
print (try {
    throw (Exception "oops")
} (e: Exception) => {
    "caught: " + e.Message
})
print (try { 2 + 3; } (e: Exception) => { 0; })
```

```text
caught: oops
5
```

**说明**

- 体顺利跑完时，`try` 的值就是体的值。
- `throw` 没人接时进程直接结束，消息打到标准错误流。

## 10.2 按类型挑处理

处理参数的类型写窄，就只接得住那一类；别的异常继续往外走：

**实例**

```ravel
print (try { 1 + "a"; } (e: TypeError) => { e.Message; })
print (try { [1 2].At 5; } (e: IndexError) => { e.Message; })
print (try { nope; } (e: NameError) => { e.Message; })
```

```text
运算符 '+' 不支持 String 操作数
list.At：索引 5 超出范围，长度为 2
未定义的变量 'nope'
```

**注意**

- 类型对不上时接不住：`(e: TypeError)` 碰上 `IndexError`，报的是 handler 参数类型不匹配。

## 10.3 异常对象只有一个 Message

**实例**

```ravel
e := Exception "x"
print (e.Message)
print (try { print e.Kind; } (h: Exception) => { h.Message; })
print (typeof e)
```

```text
x
类型 'Exception' 不存在方法 'Kind'
Exception
```

**说明**

- 异常对象上取 `Message`；没有别的字段。

## 10.4 一函数多支

同一个名字按实参类型走不同的体，用 `|` 把几支接起来：

**实例**

```ravel
f := (x: int) => { "int: " + (string x); } | (x) => { "other: " + (string x); }
print (f 1)
print (f "a")
```

```text
int: 1
other: a
```

**注意**

- 不标类型的那支什么都接：把它放在前面，后面按类型写的支一步也轮不到。

## 10.5 `reject`：主动退回下一支

体里发现实参不合用，`reject` 退回，让 `|` 去试下一支：

**实例**

```ravel
f := (v) => { try { reject (TypeError "支里拒收"); } (e: Exception) => { "try 接住"; }; } | (_) => { "下一支"; }
print (f 1)
print (try { reject (TypeError "直接拒收"); } (e: Exception) => { "try: " + e.Message; })
```

```text
下一支
try: 直接拒收
```

**注意**

- `|` 支里的 `reject` 归 `|` 管，同一支里的 `try` 接不到。
- 不在 `|` 支里时 `reject` 等同 `throw`，`try` 接得住。

## 10.6 静默不跑的那一类

单块 `cond { … }` 不报错也不执行，值是一个待调函数——见 4.1 的说明。

## 10.7 哪一类错进哪一个类

引擎给每个错误贴一个种类，种类决定它变成哪个异常类，`try` 的 handler 就是按这个类挑的：

**实例**

```ravel
print (try { [1 2].At 5; } (e: IndexError) => { "IndexError"; })
print (try { [1 2].At "a"; } (e: ArgumentError) => { "ArgumentError"; })
print (try { 1 + "a"; } (e: TypeError) => { "TypeError"; })
print (try { System.Env "RAVEL_NO_SUCH_VAR"; } (e: KeyError) => { "KeyError"; })
print (try { System.MakeTime {"year" -> 1970 "month" -> 13}; } (e: ValueError) => { "ValueError"; })
```

```text
IndexError
ArgumentError
TypeError
KeyError
ValueError
```

分类规则：

| 异常类 | 进入条件 |
| --- | --- |
| `NameError` | 名字不存在 |
| `KeyError` | 字典里没有这个键、环境变量没设 |
| `IndexError` | 下标越界 |
| `ArgumentError` | 实参类型不对 |
| `TypeError` | 参与运算的值类型不对 |
| `IoError` | 打不开、断了、超时这类外部资源出错 |
| `ValueError` | 值域不对（除零除外）；被取消的任务也进这里——取消不是外部故障 |
| `ZeroDivisionError` | 除零 |
| `AssertionError` | `assert` 失败 |
| `AccessError` | 往只读的地方写 |

## 10.8 自己拼一条错话

引擎的文案都在 `i18n/zh.toml` 里，键是固定的。库和用户代码要报同一种错时，用 `System.GetExceptionText` 按同样的键取文案：第一个实参是键，第二个是填进 `{0}`、`{1}` 的值列表：

**实例**

```ravel
print (System.GetExceptionText "runtime.builtin.assertion_failed" ["x 要大于 0"])
print (System.GetExceptionText "runtime.what.element_of" ["xs" 2])
```

```text
断言失败：x 要大于 0
xs 的第 2 个元素
```

**注意**

- 键不存在时报「缺少对应的错误文案：键名」，不会把键名当文案交出来；第二个实参不是列表也报错：

```ravel
print (try { System.GetExceptionText "nope.nope" []; } (e: Exception) => { string e; })
```

```text
缺少对应的错误文案：nope.nope
```
