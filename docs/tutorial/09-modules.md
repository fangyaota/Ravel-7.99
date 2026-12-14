# 9、模块

`Ravel "名字" { … }` 造一个带命名空间的模块，`using` 从文件加载模块，`#[…]` 属性调整解释器行为。

## 9.1 用 `Ravel` 包一个模块

把一组名字收进独立命名空间，成员按 `模块.名字` 访问：

**实例**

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

**说明**

- `Ravel` 既是模块的类型也是它的构造，名字是字符串。
- 名字写成空串时不留名字、只拿返回值；同名再写一次，往同一个模块里追加成员。

**注意**

- 块里以 `名字 -> 名字` 打头的语句会被当成字典字面量；要定义这样的名字，加括号写成 `(a -> b) := …`。

## 9.2 从文件加载模块

`using "文件.rav"` 加载文件里的模块，成员带模块前缀：

**实例**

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

**注意**

- `using` 是模块导入；`use` 管的是接口实现（见 8.9），两者只有两个字母之差。

## 9.3 `#[…]` 属性

`#[名字 = true/false]` 调整解释器行为。它不算注释：`]` 之后照常解析，同一行还能接着写代码。

**实例**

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

四个开关：

| 属性 | 作用 |
| --- | --- |
| `#[MoreControlFlow = …]` | `return` / `break` / `continue` / 标签，默认开，写在开头管整段 |
| `#[IgnoreTypes = …]` | 跳过类型检查 |
| `#[Warn = …]` | 编译警告（「函数没被调用」一类） |
| `#[NoLower = …]` | 关掉语法糖变换，糖原样进运行期 |

`#[Include = "路径"]` 把那个文件的内容原样插到这一行：先按当前文件所在目录找，再按工作目录、`lib/` 找。

**实例**

```ravel
print "前"
#[Include = "lib/radix.rav"]
print (Radix.Hex 255)
```

```text
前
ff
```

**注意**

- `#[IgnoreTypes = true]` 只关类型检查，值本身的类型保持原样。
- 不认识的属性名会被忽略：`#[任意名字] 1 + 2` 里的 `1 + 2` 是正常代码。

## 9.4 `System` 平铺作用域与别名

标准库的原始名字都在 `System` 里；常用类型在 Ravel 侧有平铺别名：

**实例**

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

## 9.5 预置库

`lib/predefined.rav` 自动引入一批常用库，不用手动 `using`：

**实例**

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

**注意**

- 预置只覆盖 `lib/predefined.rav` 列出的文件，其余库需要显式 `using`（清单见第 13 章）。

## 9.6 把代码当值：`Tree` 与 `Expand`

`#[Expand = 函数] 表达式` 先把这条表达式变成一棵树，交给那个函数；函数的返回值就是这条表达式的值。

**实例**

```ravel
Ravel "Macros" {
    Double := (t: Tree) => { (t.Evaluate ()) * 2; }
}
print (#[Expand = Macros.Double] 1 + 2)
```

```text
6
```

**说明**

- 树本身是值：`Kind` 是节点种类，`Get "格名"` 取一格，`With {"格名" -> 新值}` 返回改过的新树（原树不动），`Children ()` 是直接子节点，`Text ()` 打回源码，`Evaluate ()` 把它当代码执行。
- 乘号在这里是成员调用，所以 `1 + 2` 的 `Kind` 是 `CallExpr`，`Function` 一格是 `1.+`。

**实例**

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

**说明**

- 块也能交给宏：`#[Expand = 函数] { … }` 得到的是一棵 `BlockExpr`。
