# 4、控制流

一段代码跑不跑、跑几次、什么时候停，由控制流决定。Ravel 的条件、循环、跳出、异常接住都在本章。

## 4.1 按条件挑一支：`cond { … } { … }`

条件为真跑第一块，为假跑第二块：

**实例**

```ravel
x := 5
cond := x > 0
print (cond { "正数"; } { "非正数"; })
```

```text
正数
```

**注意**

- 必须给两个块。只给一个块时那一块不会执行，整个表达式的值是一个等待补上第二块的函数：`print (cond { "正数"; })` 印出 `<function>`。

## 4.2 循环：`while`

`while 条件块 体块`：条件每轮先求一次，为假就结束。

**实例**

```ravel
i := 0
while { i < 3; } {
    print i
    i += 1
}
print "完"
```

```text
0
1
2
完
```

条件已经是一个函数时，可以写成方法形式 `c.While 体块`，两者同义：

**实例**

```ravel
i := 0
c := () => { i < 3; }
c.While {
    print i
    i += 1
}
```

```text
0
1
2
```

## 4.3 循环的返回值

`while` 是表达式，交回最后一轮体的值；条件一开始就为假时交回 `()`：

**实例**

```ravel
i := 0
r := while { i < 3; } { i += 1; }
print r
print (while { false; } { "不会跑"; })
```

```text
3
()
```

## 4.4 逐项处理：`Foreach`

把集合里的每一项各交给一个函数执行一次：

**实例**

```ravel
sum := 0
[1 2 3].Foreach (x: int) => { sum = sum + x; }
print sum
```

```text
6
```

## 4.5 提前停：`break`、`continue`、`return`

| 关键字 | 行为 |
| --- | --- |
| `break` | 立即结束所在循环 |
| `continue` | 跳过本轮剩余代码，进入下一轮 |
| `return` | 立即结束所在函数（或顶层脚本）并交回值 |

**实例**

```ravel
i := 0
while { i < 10; } { i += 1; i == 3 { break; } { 0; }; }
print i
sum := 0
[1 2 3].Foreach (x: int) => { x == 2 { continue; } { 0; }; sum += x; }
print sum
```

```text
3
4
```

**说明**

- 这三个名字默认可用，由 `#[MoreControlFlow …]` 开关管理（默认开，块内生效，出块恢复）。写成 `#[MoreControlFlow false]` 后它们退回普通名字，`return` 会报「未定义的变量 'return'」。

## 4.6 三元：`a if c else b`

两个值里挑一个，不必开两个块：

**实例**

```ravel
x := 5
print (x if (x > 0) else 0)
print ((0 - x) if (x > 0) else x)
```

```text
5
-5
```

## 4.7 块作为值

块本身就是值：调用它就执行，`do` 就地执行一次：

**实例**

```ravel
B := 100
print ({ A := 10; A + B; } ())
print (do { A := 7; A * 2; })
```

```text
110
14
```

`~` 把一条表达式包成块，用到时再调用：

**实例**

```ravel
lazy := ~(1 + 2)
print (typeof lazy)
print (lazy ())
```

```text
Block
3
```

`do { … }` 里可以用 `:<` 从列表这样的容器逐个取值，体里每一格都要交回一个同类容器：

**实例**

```ravel
using "iterator.rav"
using "monad.rav"
print ((do { x :< [1 2 3]; [x * 2] }).ToList ())
```

```text
[2 4 6]
```

**注意**

- 绑定箭头是 `:<`，不是 `<-`。

## 4.8 在对象的作用域里改：`with`

连续修改一份对象的多个成员时，`with` 省掉重复的对象名前缀：

**实例**

```ravel
Point := class { x: int = 1; y: int = 2; init = () => { this; }; }
p := Point ()
with p { x = 7; }
print p.x
with p { print x; }
with p {
    记一笔 := (n: int) => { n + x; }
    print (记一笔 3)
}
```

```text
7
7
10
```

**说明**

- `with` 改的是对象本身，之后 `p.x` 就是 7。
- 块里的定义（`x := …`、`f := …`）落在对象上；名字查找仍顺着调用方自己的作用域链，所以 `print`、外层常量都照常可用。

## 4.9 标签：`@loop`

从内层循环一跳就出外层，给外层贴标签，`break 标签`：

**实例**

```ravel
@outer while { true; } {
    [1 2 3].Foreach (x: int) => {
        x == 2 { break outer; } { 0; }
        print x
    }
}
print "跳出"
```

```text
1
跳出
```

**注意**

- `break` / `continue` 后面的标签名要与贴着的那枚一致；贴了标签却未用到，报「标签 'brk' 未被使用」。

## 4.10 接住异常：`try`

`try 体 (e: Exception) => { … }`：体里出错时跳到处理函数，错误对象交给 `e`：

**实例**

```ravel
try { 1 / 0; } (e: Exception) => { print e.Message; }
```

```text
运算符 '/' 的除数为零
```

**注意**

- `try` 接的是异常；`reject` 交出的拒收由 `|` 接（见 5.5）。

## 4.11 多层跳出：`callcc`

`callcc` 把「从这里跳出去」本身交成一个函数 `k`，调用 `k` 就跳回 `callcc` 所在的位置：

**实例**

```ravel
print (callcc (k: function) => { k 42; 0; })
```

```text
42
```

**说明**

- 上例里 `k 42` 立即跳回，`0` 一句没有执行；整条 `callcc` 的值就是交给 `k` 的那个 42。
