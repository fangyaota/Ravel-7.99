# 1、起步

Ravel 是一门解释型语言，实现用 C#，求值器是显式持久帧栈。

## 1.1 在 REPL 里算一道加法

先确认解释器可用：把一行源码交给它，看它交回什么。在仓库根目录执行 `printf 'print (1 + 2)\n' | dotnet out/ravel.dll`。

```ravel
print (1 + 2)
```

```text
3
```

REPL 逐行求值，一行报错，它后面的行都不执行。

## 1.2 第一段程序

把赋值、字符串、算术、函数调用放进同一段程序。

```ravel
x := 1
y := 2
name := "Ravel"
print (x + y)
print name
add := (a: int b: int) => { a + b; }
print (add 3 4)
```

```text
3
Ravel
7
```

字符串字面量用双引号，单引号留给字符。

## 1.3 绑定名字的三种写法

绑定名字有三种写法：让类型从右边推断、写明类型再赋值、只做类型判断。

```ravel
x := 1
y : int = 2
print (x + y)
print (x : int)
```

```text
3
true
```

`x : int` 只判断类型，不绑定名字；单独成句时 `--warn` 会提醒是不是漏了 `=`。

## 1.4 注释与语句分隔

源码里要写说明，也允许把两条语句放在一行。

```ravel
# 从 # 到行尾都是注释
x := 1; y := 2
print (x + y)   # 行尾注释
```

```text
3
```

## 1.5 脚本与 ravel 命令

把程序存成 `.rav` 文件后执行 `dotnet out/ravel.dll hello.rav`，或执行 `ravel hello.rav`；`ravel test <词>` 跑名字带这个词的用例，`ravel strip` 就地剥注释，`ravel ast` 转储语法树。

```ravel
print "ok"
```

```text
ok
```

`ravel test` 必须给一个词，一次最多跑 20 个用例。
