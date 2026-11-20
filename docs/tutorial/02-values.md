# 2、值与类型

每个值都带一个类型，类型本身也是值。

## 2.1 用 typeof 看类型

拿到一个值，先看清它属于哪一族。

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

`typeof` 结合得比类型判断松：`typeof 1 : int` 读成 `typeof (1 : int)`，判断类对象要写 `(typeof 1) : int`。

## 2.2 零值与 bigint

未赋值的坑位由 `default` 给零值，大整数要显式进 `bigint`。

```ravel
print (default int)
print (default bool)
print (default list)
print ((bigint 2) ** 100)
```

```text
0
false
[]
1267650600228229401496703205376
```

`2 ** 100` 报「2 ** 100 超出 int 的表示范围」，大数先转 `bigint`。

## 2.3 == 与 ===

两个值是否相等，要看清比的是值还是身份。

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

列表、集合、字典的 `==` 也按身份，两个内容相同的列表互不相等；`pair` 按内容比。

## 2.4 容器与 pair 的写法

列表、集合、字典、pair 各有字面量写法与打印样式。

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

空字典写成 `{->}`，`{}` 是空集合。

## 2.5 插值字符串

把表达式的结果嵌进字符串，省去拼接。

```ravel
n := 3
print (f"n = {n}")
print (f"{1 + 2}")
```

```text
n = 3
3
```

## 2.6 类与函数也是值

类定义、类型对象、函数都能作为值查看类型。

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

`C` 是类型对象，`C ()` 才是实例，两者 `typeof` 不同。
