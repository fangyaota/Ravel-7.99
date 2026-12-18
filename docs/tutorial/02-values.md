# 2、值与类型

每个值都属于一个类型，类型本身也是值。本章介绍 Ravel 的基本类型、字面量写法、相等判断以及字符串的常用成员。

## 2.1 类型总览

**实例**

```ravel
print (typeof 1)
print (typeof 1.5)
print (typeof (bigint 2))
print (typeof "hi")
print (typeof 'a')
print (typeof true)
print (typeof ())
print (typeof [1 2])
print (typeof {1 2})
print (typeof {"a" -> 1})
print (typeof (1 -> 2))
print (typeof ((n: int) => { n; }))
```

```text
Integer
Real
BigInt
String
Char
Bool
Void
List
Set
Dict
Pair
Function
```

**说明**

- 整数是 `Integer`，实数是 `Real`，两者是不同的档位（见 2.2）。
- 列表、集合、字典、pair 分别由 `[...]`、`{...}`、`键 -> 值`、`a -> b` 产生。

**注意**

- `typeof` 与 `:` 结合得较松：`typeof 1 : int` 读成 `typeof (1 : int)`。要判断类型对象本身，写成 `(typeof 1) : int`。

## 2.2 数字的档位与后缀

数字分三档：`int`、`real`、`bigint`。字面量末尾可以带一个字母直接指明档位：

| 写法 | 类型 |
| --- | --- |
| `5`、`5i` | Integer |
| `5f` | Real |
| `5n` | BigInt |

**实例**

```ravel
print (typeof 5i)
print (typeof 5n)
print (typeof 5f)
print ((bigint 2) ** 100)
```

```text
Integer
BigInt
Real
1267650600228229401496703205376
```

**说明**

- `bigint 2` 把整数转成大整数；直接写 `2n` 效果相同。
- 整数运算不会自动升级：`2 ** 100` 超出 int 的表示范围时报错，需要大数时先转 `bigint`。

## 2.3 零值

`default` 给出每种类型的零值：

**实例**

```ravel
print (default int)
print (default bool)
print (default real)
print (default list)
print (default dict)
print (default set)
print (default function)
```

```text
0
false
0
[]
{->}
{}
<function>
```

**说明**

- 字符串的零值是空字符串，打印出来是一行空白。

## 2.4 `==` 与 `===`

`==` 判断两个值相等，`===` 判断两个值是同一个：

**实例**

```ravel
print (1 == 1.0)
print (1 === 1.0)
a := [1 2]
b := [1 2]
print (a == b)
print (a == a)
print ((1 -> 2) == (1 -> 2))
```

```text
true
false
false
true
true
```

**说明**

- 数值可以跨档比较：`1 == 1.0` 为真；`===` 为假，因为它们不是同一个值。
- 列表、集合、字典无论用 `==` 还是 `===` 都按"是不是同一个"判断：内容相同的两个列表互不相等。
- pair 按内容比较。
- 经过固化的容器是例外：内容相同即相等（见 3.5）。

## 2.5 容器与 pair 的字面量

**实例**

```ravel
print [1 2 3]
print {1 2}
print {"a" -> 1}
print (1 -> 2 -> 3)
print ()
```

```text
[1 2 3]
{1 2}
{a: 1}
1 -> 2 -> 3
()
```

**说明**

- 空字典写成 `{->}`；`{}` 是空集合。
- 字典打印成 `{a: 1}` 的形式，键与值之间用冒号分隔。

## 2.6 插值字符串

`f"..."` 里用 `{表达式}` 把结果嵌进字符串：

**实例**

```ravel
n := 3
print (f"n = {n}")
print (f"{1 + 2}")
```

```text
n = 3
3
```

## 2.7 多行字符串

三引号字符串把中间的内容原样收下：换行保留，反斜杠不作为转义符。

**实例**

```ravel
print ("""
第一行
第二行""")
print ("""a\nb""")
```

```text
第一行
第二行
a\nb
```

**说明**

- 开引号后面的第一个换行不算内容；要让正文从下一行开始，就在开引号后立即换行。

## 2.8 类与函数也是值

**实例**

```ravel
C ::= class { init = () => { this; } }
c := C ()
print (typeof c)
print (typeof C)
```

```text
C
Type
```

**说明**

- `C` 是类型对象，`C ()` 是实例，两者的 `typeof` 不同。

## 2.9 字符串的常用成员

| 成员 | 作用 |
| --- | --- |
| `Length ()` | 字符个数 |
| `ToUpper ()` / `ToLower ()` | 转大写 / 转小写 |
| `Contains s` | 是否包含子串或字符 |
| `StartsWith s` / `EndsWith s` | 前缀 / 后缀判断 |
| `IndexOf s` | 子串首次出现的位置，找不到得 -1 |
| `Trim ()` | 去除首尾空白 |
| `Replace a b` | 替换子串 |
| `At i` | 取第 i 个字符 |
| `Split sep` | 按分隔符拆成列表 |
| `ToList ()` | 拆成字符列表 |
| `Reverse ()` | 反转，结果仍是字符串 |
| `Take n` / `Skip n` | 取前 n 个 / 跳过前 n 个 |
| `Where f` / `Map f` | 筛选 / 变换，返回惰性序列 |

**实例**

```ravel
using "iterator.rav"
s := "Hello"
print (s.Length ())
print (s.ToUpper ())
print (s.ToLower ())
print (s.Contains "ell")
print (s.StartsWith "He")
print ("ab".IndexOf "b")
print ("a-b".Replace "-" "+")
print ("  x ".Trim ())
print ("a-b-c".Split "-")
print ("abc".At 1)
print ("abc".ToList ())
print ("abc".Reverse ())
```

```text
5
HELLO
hello
true
true
1
a+b
x
[a b c]
b
[a b c]
cba
```

**说明**

- `Where` 与 `Map` 返回惰性序列 `Generator`，需要列表时接 `.ToList ()`：

**实例**

```ravel
using "iterator.rav"
print (("abc".Map (c: char) => { (string c) + "."; }).ToList ())
print (("abc".Where (c: char) => { c != 'b'; }).ToList ())
```

```text
[a. b. c.]
[a c]
```
