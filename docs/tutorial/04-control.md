# 4、控制流

一段代码跑不跑、跑几次、什么时候停，由控制流决定。

## 4.1 按条件挑一支：`cond`

要解决的事：条件成立走一条路，条件不成立走另一条路。

```ravel
x := 5
cond := x > 0
print (cond { "正数"; } { "非正数"; })
```

```text
正数
```

坑：`cond` 需要两个块。只给一个块时那一块不跑，整句的值是一个待调函数，`print (cond { "正数"; })` 印出 `<function>`。

## 4.2 循环：`while`

要解决的事：同一段代码跑到条件不成立为止。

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

条件块每轮先求一次，为假就收摊。

条件已经是函数时，也能写成方法：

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

和 `while` 同义：每轮调一次 `c`，为假就停，`break` / `continue` 照常可用；返回值是最后一轮体的值（条件一开始就为假时是 `()`）。

## 4.3 逐项处理：`Foreach`

要解决的事：把集合里的每一项各交给一个函数跑一次。

```ravel
sum := 0
[1 2 3].Foreach (x: int) => { sum = sum + x; }
print sum
```

```text
6
```

## 4.4 提前停：`break`、`continue`、`return`

要解决的事：循环跑到一半要停，或者跳过这一轮。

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

这三个名字默认可用，由 `#[MoreControlFlow = …]` 管着；写成 `#[MoreControlFlow = false]` 之后，`return` 报「未定义的变量 'return'」。

## 4.5 三元：`a if c else b`

要解决的事：两个值里挑一个，不愿为这点事开两个块。

```ravel
x := 5
print (x if (x > 0) else 0)
print ((0 - x) if (x > 0) else x)
```

```text
5
-5
```

## 4.6 块作为值

要解决的事：一段计算留到需要时再跑，或者立刻跑掉取值。

```ravel
B := 100
print ({ A := 10; A + B; } ())
print (do { A := 7; A * 2; })
```

```text
110
14
```

块本身是值，要值就调它；`do` 就地跑一次，交回最后一格的值。

## 4.7 在对象的作用域里改：`with`

要解决的事：连续改一份对象的几个成员，省掉重复的名字前缀。

```ravel
Point := class { x: int = 1; y: int = 2; init = () => { this; }; }
p := Point ()
with p { x = 7; }
print p.x
```

```text
7
```

`with` 改的是对象本身，之后 `p.x` 就是 7。

块里的定义（`x := …`、`f := …`）落在对象上，但**名字查找仍然顺着你自己的作用域链** ——
`print`、模块级常量、写个 lambda，在块里都照常能用：

```ravel
with p { print x; }        # 7
with p { 记一笔 := (n: int) => { n + x; }   
         print (记一笔 3);  }   # 10
```

## 4.8 标签：`@loop`

要解决的事：从内层循环一跳就出外层。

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

坑：`break` / `continue` 后面的标签名要与贴着的那枚一致；贴了标签却未用到，报「标签 'brk' 未被使用」。

## 4.9 接住异常：`try`

要解决的事：一段代码出错时换一条路，并且拿到错误信息。

```ravel
try { 1 / 0; } (e: Exception) => { print e.Message; }
```

```text
运算符 '/' 的除数为零
```

坑：`try` 收的是异常；`reject` 交出的拒收由 `|` 接。

## 4.10 多层跳出：`callcc`

要解决的事：一次跳出好几层，把「跳出去」本身交成一个函数。

```ravel
print (callcc (k: function) => { k 42; 0; })
```

```text
42
```

续延的细节留给需要它的地方。
