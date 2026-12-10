# 9、模块

`Ravel "名字" { … }` 收出一个模块，`using` 从文件加载模块。

## 9.1 用 Ravel 包一个模块

要把一组名字收进独立命名空间，用 `Ravel "名字" { … }` 包住，成员按 `模块.名字` 访问。

```ravel
Ravel "MyMath" {
    pi := 3.14
    double := (x: int) => { x * 2; }
}
print (MyMath.pi)
print (MyMath.double 4)
print (MyMath : Ravel)
```

```text
3.14
8
true
```

坑：`Ravel` 既是模块的类型也是它的构造，名字是字符串；写成空串是不留名字、只拿返回值，同名再写一次往同一个模块里追加成员。块里以 `名字 -> 名字` 打头的语句会被当成字典字面量，加上括号写成 `(a -> b) := …` 就行。

## 9.2 从文件加载模块

要复用文件里的模块，写 `using "文件.rav"`，加载后按模块名访问成员。

```ravel
using "math.rav"
print Math.Pi
print (Math.Sqrt 9)
print (Math : Ravel)
```

```text
3.141592653589793
3
true
```

坑：`using` 只登记模块，成员带模块前缀；`use` 管接口实现，不是模块导入。

## 9.3 #program 与 # 指令

要调整解释器行为，文件头写 `#program --warn`、`#program --no-lower=true`，代码里写 `#more-control-flow true/false`、`#ignore-types true/false` 等 `#` 指令。

```ravel
#more-control-flow false
#ignore-types true
x: int = "abc"
print x
#ignore-types false
print (1 + 2)
```

```text
abc
3
```

坑：`#ignore-types true` 只关类型检查，值本身的类型保持原样。

## 9.4 System 平铺作用域与别名

要用标准库的原始名字，走 `System`；常用类型在 Ravel 侧有平铺别名。

```ravel
print (System.List == list)
print (System.Pair == pair)
print ([1 2] : System.List)
print ((1 -> 2) : System.Pair)
```

```text
true
true
true
true
```

坑：`System.List`、`System.Pair` 与 `list`、`pair` 指同一个类型，别名由 predefined 给出。

## 9.5 预置库

要直接用数字、序列、排序、时间、异常等常见库，`lib/predefined.rav` 自动 `using` 它们。

```ravel
print ([3 1 2].Sort ())
print ([1 2 3].Sum ())
print ([1 2 3].Reverse ())
```

```text
[1 2 3]
6
[3 2 1]
```

坑：预置库只覆盖 `lib/predefined.rav` 列出的文件，其余库需要显式 `using`。
