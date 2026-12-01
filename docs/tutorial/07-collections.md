# 7、容器

列表、集合、字典装值，`->` 造一对键值。

## 7.1 三种容器与 pair

要一次装进一组有序值、一组不重复的值，或一组键值对应，分别写 `[...]`、`{...}`、`键 -> 值`。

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

坑：`{1 2}` 是集合，重复项自动合并；`->` 两侧的值构成 pair。

## 7.2 容器的加减

要拼接列表、合并集合、合并字典，或按右操作数删元素，用 `+` 与 `-`。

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

坑：`+` 与 `-` 交回新容器，原容器保持原样。

## 7.3 序列成员

要计数、查找、逐项变换、筛选、折叠、排序、截取或换容器，用下列成员。

| 成员 | 作用 |
|---|---|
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

```ravel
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

坑：`Map` 在 list 上交回急 list；`ToDict` 需要 pair。

后五个当场交回 list / dict；`Group` 的键按字典口径比，组内保持原顺序。

## 7.4 推导式

要从源序列造 list、set、dict，或拿一个惰性序列，写 `[值 for 模式 in 源 if 条件]` 等三种推导式；裸写法交回 `Generator`。

```ravel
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

坑：列表源是急的，`Range`、字符串源才是懒的；裸写法需要 `ToList ()` 才成 list。

## 7.5 for 后的模式

要让推导式按结构、类型或条件接收元素，把 `for` 后那格写成完整模式。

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

坑：模式不匹配会报错；筛选用 `if`。

## 7.6 下标与切片

要按位置取一格或一段，写在容器后的 `[]` 里。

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

坑：`[a..b]` 两端都含，`(a..b)` 两端都不含。

## 7.7 容器互转与字典视图

要把序列摊成集合或字典，用后缀 `[]`、`{}`、`{->}` 与字典成员。

```ravel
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

坑：字典枚举出的每项是一对，按 `[键 值]` 解构；`Contains` 比整对，查单键或单值用 `ContainsKey`、`ContainsValue`；`Add` 也收一整对，与 `Contains` 对称，键已存在就覆盖。

## 7.8 Json

JSON 文本交给 `Json.FromString` 变成值：按键、按下标读，就地改，`string` 写回。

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

读：`Kind ()`、`Get 键`、`GetOr 键 默认`、`At 下标`、`Count ()`、`Keys ()`、`IsNull ()`；`Extract ()` 换回普通值（对象变字典、数组变列表）。写：`Set 键 值`、`SetAt 下标 值`、`Add 值`、`Remove 键`、`RemoveAt 下标`。

坑：`Get` 缺键直接抛错，容错用 `GetOr`；默认值要给普通值，包成 Json 会报错。
