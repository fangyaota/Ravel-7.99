# 7、容器

列表、集合、字典装值，`->` 造一对键值。本章介绍三种容器的构造、成员、推导式以及它们之间的转换。

## 7.1 三种容器与 pair

| 写法 | 类型 | 特点 |
| --- | --- | --- |
| `[1 2 3]` | list | 有序、可重复 |
| `{1 2}` | set | 不重复 |
| `{"a" -> 1}` | dict | 键值对应 |
| `1 -> 2` | pair | 一对值 |

**实例**

```ravel
xs := [1 2 3]
s := {1 2}
d := {"a" -> 1 "b" -> 2}
p := 1 -> 2
print xs
print s
print d
print p
print (p.Key)
print (p.Value)
print (p.At 0)
```

```text
[1 2 3]
{1 2}
{a: 1 b: 2}
1 -> 2
1
2
1
```

**说明**

- 集合里重复的项自动合并。

## 7.2 容器的加减

`+` 拼接或合并，`-` 按右操作数删：

**实例**

```ravel
print ([1 2] + [2 3])
print ([1 2 3] - [2])
print ({1 2} + {2 3})
print ({1 2 3} - {2})
print ({"a" -> 1 "b" -> 2} + {"b" -> 9 "c" -> 3})
print ({"a" -> 1 "b" -> 2} - {"b" -> 0})
```

```text
[1 2 2 3]
[1 3]
{1 2 3}
{1 3}
{a: 1 b: 9 c: 3}
{a: 1}
```

**说明**

- `+` 与 `-` 交回新容器，原容器保持原样。
- 字典的 `-` 只看键：`- {"b" -> 0}` 把键 `b` 删掉，右边的值不起作用。

## 7.3 序列成员

| 成员 | 作用 |
| --- | --- |
| `Count ()`、`IsEmpty ()` | 个数、是否为空 |
| `Contains v` | 是否含该元素 |
| `Foreach f` | 逐项执行 |
| `Map f` | 逐项变换，交回 list |
| `Where p` | 保留满足项 |
| `Fold init f` | 从初值折叠 |
| `SortBy f` | 按键排序 |
| `ToList ()`、`ToSet ()`、`ToDict ()` | 换容器 |
| `Distinct ()`、`Take n`、`Skip n`、`Concat ys` | 去重、取前 n、跳过前 n、接上 |
| `Join sep`、`Sum ()`、`Min ()`、`Max ()` | 拼接文本、求和、最小、最大 |
| `Flatten ()`、`Chunk n`、`Zip ys`、`Group f`、`Frequency ()` | 摊平、切块、配对、分组、计数 |

**实例**

```ravel
using "iterator.rav"
nums := [1 2 2 3]
print (nums.Count ())
print (nums.IsEmpty ())
print (nums.Contains 3)
nums.Foreach ((x) => { print x; })
print (nums.Map ((x) => { x * 2; }))
print (nums.Where ((x) => { x > 1; }))
print (nums.Fold 0 ((a x) => { a + x; }))
print ([3 1 2].SortBy ((x) => { x; }))
print (nums.Distinct ())
print (nums.Take 2)
print (nums.Skip 2)
print (nums.Concat [4])
print (nums.Join ",")
print (nums.Sum ())
print (nums.Min ())
print (nums.Max ())
print ([1 2].ToSet ())
print ([(1 -> 2)].ToDict ())
```

```text
4
false
true
1
2
2
3
[2 4 4 6]
[2 2 3]
8
[1 2 3]
[1 2 3]
[1 2]
[2 3]
[1 2 2 3 4]
1,2,2,3
8
1
3
{1 2}
{1: 2}
```

**说明**

- `Map` 在 list 上交回急切的 list；`ToDict` 需要 pair 作元素。

## 7.4 推导式

从源序列造 list、set、dict：

| 写法 | 交回 |
| --- | --- |
| `[值 for 模式 in 源 if 条件]` | list |
| `{值 for 模式 in 源}` | set |
| `{键 -> 值 for 模式 in 源}` | dict |
| `值 for 模式 in 源` | Generator（惰性序列） |

**实例**

```ravel
using "iterator.rav"
print ([x * x for x in [1 2 3] if (x > 1)])
print ({x for x in [1 1 2]})
print ({x -> x * 10 for x in [1 2]})
print (typeof [x for x in [1 2]])
print (typeof (c for c in "ab"))
g := (x * 2 for x in [1..3])
print (typeof g)
print (g.ToList ())
```

```text
[4 9]
{1 2}
{1: 10 2: 20}
List
Generator
Generator
[2 4 6]
```

**注意**

- 列表源是急切的，`Range` 与字符串源是惰性的；裸写法交回 `Generator`，需要列表时接 `.ToList ()`。

## 7.5 `for` 后的模式

`for` 后面那格是完整模式，可以带结构、类型、字面量条件：

**实例**

```ravel
print ([[k v] for [k v] in [["a" 1] ["b" 2]]])
print ([x for (x: int) in [1 2]])
print ([x for [u == 1 x] in [[1 2] [1 3]]])
```

```text
[[a 1] [b 2]]
[1 2]
[2 3]
```

**注意**

- 模式不匹配会报错；要筛选用 `if`。

## 7.6 下标与切片

**实例**

```ravel
xs := [1 2 3 4]
print xs[0]
print xs[1..3]
print xs[2..]
```

```text
1
[2 3 4]
[3 4]
```

**说明**

- 区间写法见 3.10：`[a..b]` 两端都含，`(a..b)` 两端都不含。

## 7.7 容器互转与字典视图

后缀 `[]`、`{}`、`{->}` 把序列摊成集合或字典；字典的成员读出它的键、值与整对：

**实例**

```ravel
using "iterator.rav"
print ({1 2 3}[])
print ({1 2 3}{})
print ([(1 -> 2) (3 -> 4)]{->})
d := {"a" -> 1 "b" -> 2}
print (d.Keys ())
print (d.Values ())
print (d.Entries ())
print (d.ContainsKey "a")
print (d.ContainsValue 2)
print (d.Contains (pair "a" 1))
d.Add (pair "c" 3)
print (d["c"])
print ([k for [k v] in d])
```

```text
[1 2 3]
{1 2 3}
{1: 2 3: 4}
[a b]
[1 2]
[a -> 1 b -> 2]
true
true
true
3
[a b c]
```

**说明**

- 字典枚举出的每一项是一对，用 `[键 值]` 解构。
- `Contains` 比整对；查单键或单值用 `ContainsKey`、`ContainsValue`。
- `Add` 收一整对，键已存在就覆盖。

## 7.8 复制：`Copy` 与 `ICopyable`

`Copy ()` 交回一份可以独立修改的副本：

**实例**

```ravel
using "copyable.rav"
a := [1 2]
b := a.Copy ()
b.Add 3
print a
print b
print (string (({1 2}.Copy ()) == {1 2}))
print ((5).Copy ())
print (string ([1 2] : ICopyable))
print (string (5 : ICopyable))
C ::= class { v: int = 1; }
print (string ((C ()) : ICopyable))
```

```text
[1 2]
[1 2 3]
false
5
true
true
false
```

**说明**

- `Copy` 不是每个值都有：容器（list / set / dict）、`Json` 与各值类型（整数、实数、字符串、字符、bool、`()`、pair、区间）实现了 `ICopyable`，自定义类不实现。
- 普通副本是新的未固化容器，`==` 按"是不是同一个"判断，所以 `{1 2}.Copy () == {1 2}` 为假；要按内容比较先固化（见 3.5）。
- 想把参数收窄到"能复制的值"，写 `(x : ICopyable)`。

## 7.9 Json

`Json.FromString` 把 JSON 文本变成可操作的值：

**实例**

```ravel
j := Json.FromString "{\"a\":1,\"b\":[1,2]}"
print (j.Kind ())
a := j.Get "a"
print (a.Extract ())
b := j.Get "b"
print (b.Count ())
j.Set "c" 3
print (string j)
```

```text
object
1
2
{"a":1,"b":[1,2],"c":3}
```

| 读 | 写 |
| --- | --- |
| `Kind ()` | `Set 键 值` |
| `Get 键` / `GetOr 键 默认` | `SetAt 下标 值` |
| `At 下标` | `Add 值` |
| `Count ()`、`Keys ()`、`IsNull ()` | `Remove 键` / `RemoveAt 下标` |
| `Extract ()` 换回普通值 | `string j` 写回 JSON 文本 |

**注意**

- `Get` 缺键直接抛错，容错用 `GetOr`；`GetOr` 的默认值要给普通值，包成 Json 会报错。
