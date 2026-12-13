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

## 9.3 `#[…]` 属性

要调整解释器行为，写 `#[名字 = true/false]`。它不算注释：`]` 之后照常解析，同一行还能接着写代码。

```ravel
#[IgnoreTypes = true]
x: int = "abc"
print x
#[IgnoreTypes = false]
print (1 + 2)
```

```text
abc
3
```

四个开关：`#[MoreControlFlow = …]`（`return`/`break`/`continue`/标签，默认开，写在开头管整段）、`#[IgnoreTypes = …]`（跳过类型检查）、`#[Warn = …]`（编译出「函数没被调用」一类警告）、`#[NoLower = …]`（关掉降糖，`||`、`+` 这类糖原样进运行期）。

`#[Include = "路径"]` 把那个文件的内容原样插到这一行：先按当前文件所在目录找，再按工作目录、`lib/` 找。

```ravel
print "前"
#[Include = "lib/radix.rav"]
print (Radix.Hex 255)
```

```text
前
ff
```

坑：`#[IgnoreTypes = true]` 只关类型检查，值本身的类型保持原样；不认识的属性名会被忽略，`#[任意名字] 1 + 2` 里的 `1 + 2` 是正常代码。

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

## 9.6 把代码当值：Tree 与 Expand

`#[Expand = 函数] 表达式` 先把这条表达式变成一棵树，交给那个函数，函数的返回值就是这条表达式的值。

```ravel
Ravel "Macros" {
    Double := (t: Tree) => { (t.Evaluate ()) * 2; }
}
print (#[Expand = Macros.Double] 1 + 2)
```

```text
6
```

树本身是值，`Kind` 是节点种类，`Get "格名"` 取一格，`With {"格名" -> 新值}` 返回改过的新树（原树不动），`Children ()` 是直接子节点，`Text ()` 打回源码，`Evaluate ()` 把它当代码执行、返回结果。乘号在这里是成员调用，所以 `1 + 2` 的 `Kind` 是 `CallExpr`，`Function` 一格是 `1.+`。

```ravel
Ravel "Macros" {
    Flip := (t: Tree) => {
        fn := t.Get "Function"
        lhs := fn.Get "Object"
        turned := fn.With ({"Object" -> (t.Get "Argument")})
        (t.With ({"Function" -> turned  "Argument" -> lhs})).Evaluate ();
    }
}
print (#[Expand = Macros.Flip] 10 - 3)
```

```text
-7
```

块也能交给宏：`#[Expand = 函数] { … }` 得到的是一棵 `BlockExpr`。
