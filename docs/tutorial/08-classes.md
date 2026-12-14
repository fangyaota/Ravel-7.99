# 8、类与接口

`class` 造类，`interface` 声明成员集合，`impl` 把实现接到类上，`Generic` 造泛型。本章从定义到继承再到接口逐一介绍。

## 8.1 定义类与构造实例

`名字 ::= class { … }` 造类；`init` 是类内构造器；方法体里 `this` 指实例，`self` 指函数自身：

**实例**

```ravel
Point ::= class {
    x := 0
    y := 0
    init = (a: int b: int) => { x = a; y = b; this; }
    Sum := () => { this.x + this.y; }
}
p := Point 2 3
print (p.Sum ())
print p.x
print (typeof p)
```

```text
5
2
Point
```

**注意**

- `init` 用 `=` 覆盖预置构造器，末句要交回 `this`；写成 `init :=` 报「'init' 已被定义」。
- 类体要分行书写：单行的 `{ … }` 会被当成集合字面量。

## 8.2 访问控制

| 修饰符 | 效果 |
| --- | --- |
| `private` | 只许类内读 |
| `internal` | 外部可读，写入被拦 |
| `readonly` | 赋值一次之后只读 |

**实例**

```ravel
C ::= class {
    private secret := 7
    internal n := 1
    readonly k := 2
    Get := () => { secret; }
    Bump := () => { n = n + 1; n; }
}
c := C ()
print (c.Get ())
print (c.Bump ())
print c.n
print c.k
```

```text
7
2
2
2
```

## 8.3 属性

`property` 把字段包成 getter / setter；`by` 给属性起对外名字：

**实例**

```ravel
P ::= class {
    _name: string = ""
    by name := property (() => { _name; }) ((v: string) => { _name = v; })
    by nick := _
}
u := P ()
u.name = "Alice"
print u.name
print (u.nick)
print (typeof u.nick)
```

```text
Alice
()
Void
```

**说明**

- `by` 写在类体顶层；`by nick := _` 的属性读回 `()`、写入被丢弃。

## 8.4 运算符

在类体里写 `运算符 := (右操作数) => { … }` 给类定义运算，通常交回新实例：

**实例**

```ravel
Vec ::= class {
    x := 0
    y := 0
    init = (a: int b: int) => { x = a; y = b; this; }
    + := (o) => { Vec (this.x + o.x) (this.y + o.y); }
}
sum := (Vec 1 2) + (Vec 3 4)
print sum.x
print sum.y
print ((Vec 1 2) === (Vec 1 2))
print ((Vec 1 2) !== (Vec 1 2))
```

```text
4
6
false
true
```

**注意**

- `:`、`===`、`!==`、`->` 四个运算符由语言固定，类体里遮不掉；其余运算符都可以自定义。

## 8.5 继承

`Dog ::= class Animal { … }` 从 `Animal` 派生：没写的成员沿用父类，包括构造器；覆盖同名成员用 `=`：

**实例**

```ravel
Animal ::= class {
    name := ""
    init = (n: string) => { name = n; this; }
    Speak := () => { name + " 发出声音"; }
}
Dog ::= class Animal {
    Speak = () => { name + " 汪汪"; }
}
d := Dog "小黑"
print (d.Speak ())
print (string (d : Animal))
print (typeof d)
```

```text
小黑 汪汪
true
Dog
```

**说明**

- 实例属于父类：`d : Animal` 为真；`typeof d` 仍报派生类名 `Dog`。
- 派生类不写 `init` 时沿用父类的构造器，`Dog "小黑"` 用的就是 `Animal` 的 `init`。

**注意**

- 覆盖同名成员要用 `=`；写 `:=` 是"重新定义"：类定义本身不报错，第一次实例化时报「'Speak' 已被定义」：

```ravel
Animal ::= class {
    Speak := () => { "父类"; }
}
print (try {
    Dog ::= class Animal {
        Speak := () => { "汪"; }
    }
    d := Dog ()
    "没报错"
} (e: Exception) => {
    "接住: " + e.Message
})
```

```text
接住: 'Speak' 已被定义
```

## 8.6 接口与实现

`interface` 声明成员槽，`impl (接口 类 { … })` 把实现接到类上：

**实例**

```ravel
I ::= interface {
    by Name : string = default
}
C ::= class { n: string = "hi"; }
impl (I C {
    by Name = property (() => { instance.n; }) ((v: string) => { instance.n = v; })
})
c := C ()
print c.Name
c.Name = "yo"
print c.n
print (string (c : I))
```

```text
hi
yo
true
```

**注意**

- 实现块里用 `instance` 指被服务的实例；槽用 `=` 覆盖，不用 `:=`。

## 8.7 数据类与值语义

`dataclass`（`using "dataclass.rav"` 之后可用）免写构造器与相等判断；`IValue` 是值语义类型，`===` 按内容比，可做字典键：

**实例**

```ravel
using "dataclass.rav"
Point ::= dataclass {
    x: int = 0
    y: int = 0
}
p := Point 1 2
print p
print (string (p == Point 1 2))
print (string (p === Point 1 2))
print (string ("a" : IValue))
```

```text
Point(x=1, y=2)
true
false
true
```

**说明**

- `dataclass` 的字段要带默认值；`==` 按内容，`===` 按身份。
- 内建值类型（整数、字符串、pair 等）的 `===` 按内容比。

## 8.8 封类：`seal`

`seal` 封住一个类或接口，之后不允许再派生：

**实例**

```ravel
C := class { init = () => { this; }; }
seal C
print (try { D := class C { init = () => { this; }; }; "派生成功"; } (e: Exception) => { "派生被拒"; })
```

```text
派生被拒
```

**说明**

- `seal` 收的是类与接口，别的值会被它拒掉。

## 8.9 临时装上实现：`use`

`T C { … }` 造出"接口 + 实现表"的值。`use 它` 之后，作用域里这批实例才带上 `T` 的成员；`Dispose ()` 卸掉：

**实例**

```ravel
T ::= interface {
    by a : int = _
}

C ::= class {
    n : int = 0
}

one := T C {
    by a = property (() => { 1; }) ((v: int) => { (); })
}

c := C ()
print (string (c : T))
use one
print (string (c : T))
print c.a
one.Dispose ()
print (string (c : T))
```

```text
false
true
1
false
```

**注意**

- `use` 在当前作用域生效，离开作用域自动卸掉；它不是模块导入，那是 `using`。

## 8.10 泛型：`Generic`

`Generic ["T"] { 类体 }` 在定义时只写参数名；`Box int` 给出类型实参，得到一个具体类，同名同参只建一次：

**实例**

```ravel
using "generic.rav"

Box ::= Generic ["T"] {
    value: object = ()
    init = (v: object) => { value = v; this; }
}
print (string (Box int))
print (string ((Box int) == (Box int)))
b := Box int 42
print b.value
```

```text
Box<Integer>
true
42
```

**说明**

- 类收什么实参由类体自己写的 `init` 决定，与普通类同一规矩。
- 三条规矩：参数名必须是字符串、不重复、能当标识符（声明时就检查）；字段必须带初始值；`_` 开头的成员留给 `Generic`。

带父类写三段 `Generic 父类 ["T"] { 类体 }`，父类的字段与方法都保留：

**实例**

```ravel
using "generic.rav"

Base ::= class {
    tag: object = "b"
    Hello := () => { "hi " + (string tag); }
}

Tagged ::= Generic Base ["T"] {
    value: object = ()
    init = (v: object) => { value = v; this; }
}

t := Tagged int 42
print (string (Tagged int))
print t.value
print t.tag
print (string (t : Base))
print (t.Hello ())
```

```text
Tagged<Integer>
42
b
true
hi b
```

再往前一格可以指定"由哪个元类建类"：`Generic 元类 父类 ["T"] { 类体 }`，没有父类就写 `object`。于是 `variant`、`dataclass` 这些元类也能吃到类型参数：

**实例**

```ravel
using "generic.rav"
using "variant.rav"

Opt ::= Generic variant object ["T"] {
    Some := {
        v: T = default T
    }
    None := { ; }
}

oi := Opt int
s := oi.Some 5
print (string oi)
print (string s.v)
print (string (s : oi))
```

```text
Opt<Integer>
5
true
```

**说明**

- 实参的读法只看个数：两段是无父类；三段的第一格是父类；四段的前两格依次是元类与父类。
