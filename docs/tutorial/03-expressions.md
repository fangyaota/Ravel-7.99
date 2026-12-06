# 3、运算符与表达式

表达式由运算符与实参组成，优先级决定结合次序。

## 3.1 算术

整数与实数在除法上分道，幂运算右结合。

```ravel
print (7 / 2)
print (7 % 2)
print (7.0 / 2)
print (2 ** 10)
print (2 ** 3 ** 2)
print (-2 ** 2)
```

```text
3
1
3.5
1024
512
-4
```

`**` 比一元负号紧，`-2 ** 2` 是 `-(2 ** 2)`。

前缀的 `-` 与 `+` 也是糖，降法与 `!` 同一条：`-a` 就是 `a.'- ()`，`+a` 就是 `a.'+ ()`。成员名前面那个单引号，
是为了跟二元的 `-` / `+` 分家——二元那个收一个右操作数，前缀这个只收自己（`!` 不用引号，它本来就能当成员名）：

```ravel
Box ::= class {
    v: int = 0
    init = (n: int) => { v = n; this; }
    '- := () => { Box (0 - v); }
}

print (('-Box 5).v)
print ('+4)
print (!true)
print ((Box 5).'- () |> .v)
```

```text
-5
4
false
-5
```

`'-` 是"把前缀写清楚"的形式，用不着管空格（`!` 同理，就是 `a.! ()`）。裸的 `-` / `+` 要看空格：`f -a` 里 `-` 前面有空格、
后面紧贴，算一个实参，等于 `f (-a)`；`f - a` 里两边都空着，是减法；`a-b` 贴着左边，也还是减法。
`xs.At -1` 因此不必写成 `xs.At (-1)`。

## 3.2 比较与链式比较

同一档的比较可以连写，中间那个值只求一次。

```ravel
print (0 < 5 < 10)
print (1 < 2 == true)
print (1 <= 1 <= 1)
```

```text
true
false
true
```

同档的 `==`、`===`、`:` 都能串：`1 < 2 == true` 展开成 `(1 < 2) && (2 == true)`，第二截为假，整句为假。

## 3.3 逻辑

布尔值之间做与、或、非。

```ravel
print (true && false)
print (true || false)
print (!true)
p := (_ > 0) and (_ < 10)
print (p 5)
```

```text
false
true
false
true
```

`and` 与 `or` 组合谓词，不组合两个布尔值，`true and false` 交回一个函数。

`!` 也是糖，但降的是成员调用：`!a` 就是 `a.! ()`。所以 `!` 认不认由 a 的成员表说了算——bool 内置了一份（取反），别的类型自己写一份就行：

```ravel
Flip ::= class {
    init = (b: bool) => { v = b; this; }
    v: bool = false
    ! := () => { Flip (!(this.v)); }
}

print (string (!(Flip true)).v)
```

```text
false
```

和 `+.2` 一样，`!.` 也是节：`!.()` 留空左边，得到"收一个值、取它的 `!`"的函数。
`-.` / `+.` 是同一个形状（留空的是**二元** `-` / `+` 的左操作数）：`-.1` 就是 `(x) => x - 1`，`+.2` 就是 `(x) => x + 2`。

```ravel
neg := !.()
print (neg true)
print (true |> !.())
```

```text
false
false
```

容器各有一份：`!列表` / `!集合` / `!字典`（`Structures` 那几个结构也一样）交回一个**固化的副本**，
`IsConst` 说明手里这个是固化的还是活的。已固化的再 `!` 一次原样交回自己；固化过的改不动了，
活的照旧能改：

```ravel
xs := [1 2 3]
frozen := !xs
print (string frozen.IsConst)
print (string (frozen == !xs))
print (string (frozen == xs))
try { frozen.Add 9; } (e: Exception) => { print e.Message; }
xs.Add 9
print (string xs)
```

```text
true
true
false
list.Add：容器已固化
[1 2 3 9]
```

固化过的两枚按内容比：`frozen == !xs` 是 `true`，嵌套、集合、字典同理（集合不看顺序）。固化与未固化之间仍是 `false` —— 没固化那份还会变，内容相等说明不了什么；两枚都没固化时照旧按身份。
打印时固化过的容器前面带一个 `!`（`![1 2 3]`），带嵌套也一样（`[![1 2] 3]`）——印出来的就是要造回它得写的源码。

`&&` 与 `||` 是糖：`a || b` 就是 `a { true } { b }`，`a && b` 就是 `a { b } { false }`。选中那支才是结果，所以右边只在需要时才求值——短路是形状带来的，不是单独一条规则。也正因如此，右边不必是布尔值：`true && 1` 得 `1`。

## 3.4 类型判定

判断一个值属于哪族，或一族是否落在另一族里。

```ravel
print (1 : int)
print (1 : real)
print (int <: object)
print (object :> int)
```

```text
true
false
true
true
```

整数不在实数族里，`1 : real` 为假；要实数写 `real 1`。

## 3.5 赋值

`=` 把值写回已有名字，`+=`、`-=`、`*=`、`/=`、`%=` 先取旧值算一步再写回。

```ravel
x := 10
x -= 3
print x
x *= 2
print x
x /= 5
print x
x %= 2
print x
print (x = 9)
```

```text
7
14
2
0
9
```

赋值是表达式，`print (x = 9)` 打印 9 并把 `x` 写成 9。

## 3.6 管道与组合

把值顺着管道喂给函数，或把两个函数接成一条。

```ravel
inc := (n: int) => { n + 1; }
dbl := (n: int) => { n * 2; }
print (5 |> inc)
print (5 |> + 1)
print (inc <| 5)
print ((inc >> dbl) 5)
print ((inc << dbl) 5)
```

```text
6
6
6
12
11
```

`|>` 右边只写一个运算符时，左边的值成为它的左操作数。

## 3.7 条件表达式

按条件在两个值里挑一个，可嵌套。

```ravel
print (1 if true else 2)
print (1 if false else 2 if true else 3)
print (0 if 1 < 2 else 9)
```

```text
1
2
0
```

条件表达式右结合，`a if c else b if d else e` 读成 `a if c else (b if d else e)`。

## 3.8 下标与切片

取单个元素，或按区间取一段。

```ravel
xs := [10 20 30 40]
print (xs[0])
print (xs[1..3])
print (xs[1..3))
print (xs(0..2])
print (xs[2..])
```

```text
10
[20 30 40]
[20 30]
[20 30]
[30 40]
```

`[a..b]` 两端都含，`[a..b)` 不含右端，`(a..b]` 不含左端。

## 3.9 转换容器

把一种容器转成另一种，写法是把目标符号紧贴在值后面。

```ravel
xs := [1 2 2 3]
print (xs[])
print (xs{})
ps := [1 -> "a" 2 -> "b"]
print (ps{->})
```

```text
[1 2 2 3]
{1 2 3}
{1: a 2: b}
```

符号必须紧贴，`xs []` 用空列表作实参调用 `xs`。

## 3.10 优先级

一串运算符连写时，先算谁由优先级决定。

| 档 | 运算符 | 例 |
|---|---|---|
| 18 | `**`，右结合 | `2 ** 3 ** 2` 得 512 |
| 17 | 一元 `!` / `-` / `+`（`x.! ()` 这类成员调用的糖） | `!true` 得 false，`-2` 得 -2 |
| 16 | `* / %` | `2 + 3 * 4` 得 14 |
| 14 | `+ -` | `1 + 2 - 3` 得 0 |
| 12 | 移位 | `1 << 2 + 1` 得 8 |
| 11 | `->`，右结合 | `1 -> 2 : pair` 得 true |
| 10 | 比较、`:`、`<:`、`:>`、`==`、`===` | `1 + 2 == 3` 得 true |
| 8 | `&&`、`and` | `true || false && false` 得 true |
| 6 | `&`、`^` | `1 & 3` 得 1 |
| 4 | `\|` | `1 \| 2` 得 3 |
| 2 | `\|\|`、`or` | `true || false` 得 true |
| 1 | `a if c else b`，右结合 | `1 if true else 2` 得 1 |
| 0 | `=`、`+=` 等赋值 | `x := 1 if false else 2` 得 2 |
