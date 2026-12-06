# 8、类与接口

`class` 造类，`interface` 声明成员集合，`impl` 把实现接到类上。

## 8.1 定义类与构造实例

要造带字段与方法的对象，写 `名字 ::= class { … }`；`init` 是类内构造器，`Point := (x: int) => { … }` 则是交回实例的工厂函数；方法体里 `this` 指实例，`self` 指函数自身。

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

坑：`init` 用 `=` 覆盖默认构造器，末句交回 `this`，交回别的值就得不到实例；写 `:=` 会报重复定义。

## 8.2 访问控制

要限定字段的读写范围，在成员前写 `private`、`internal`、`readonly`。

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

坑：`private` 只许类内读；`internal` 外部可读，写入被拦；`readonly` 赋值一次后只读。

## 8.3 属性

要把字段包成 getter/setter，用 `property`。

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

坑：`by` 写在类体顶层；`by nick := _` 的属性读回 `()`、写入被丢弃。`Copy ()` 挂在容器（list / set / dict）、`Json` 与各值类型（整数、实数、字符串、字符、bool、`()`、`pair`、区间）上 —— 自定义类的实例没有可靠的拷贝语义（方法要沿捕获作用域找名字，换一张成员表就断），所以压根没有这个成员，调用报“未包含方法 'Copy'”。

## 8.4 运算符

要给类定义 `+` 这类运算，在类体里写 `运算符 := (右操作数) => { … }`，交回新实例。

```ravel
Vec ::= class {
    x := 0
    y := 0
    init = (a: int b: int) => { x = a; y = b; this; }
    + := (o) => { Vec (this.x + o.x) (this.y + o.y); }
}
sum := (Vec 1 2) + (Vec 3 4)
print sum
print sum.x
print sum.y
print ((Vec 1 2) === (Vec 1 2))
print ((Vec 1 2) !== (Vec 1 2))
print (1 : int)
print (1 -> 2)
```

```text
Vec { this = Vec {...}, x = 4, y = 6 }
4
6
false
true
true
1 -> 2
```

坑：`:`、`===`、`!==`、`->` 四个运算符由语言钉住，类体里的 `:=` 遮不掉。

## 8.5 接口与实现

要为一组类声明统一成员，用 `interface` 定义槽，再用 `impl (接口 类 { … })` 接上实现。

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
print (c : I)
```

```text
hi
yo
true
```

坑：实现块里用 `instance` 指被服务的实例；槽用 `=` 覆盖，不用 `:=`。

## 8.6 数据类与值语义

要免写构造器与相等判断，用 `dataclass`；`IValue` 是值语义类型，`===` 按内容，可做字典键；`Fields ()` 列出成员名。

```ravel
using "dataclass.rav"
Point ::= dataclass {
    x: int = 0
    y: int = 0
}
p := Point 1 2
print p
print (p == Point 1 2)
print (p === Point 1 2)
print ({(1 -> 2) -> "a"}.Get (1 -> 2))
print (1 === 1.0)
print ((1 -> 2) === (1 -> 2))
print ("a" : IValue)
```

```text
Point(x=1, y=2)
true
false
a
false
true
true
```

坑：`dataclass` 字段要带默认值；`==` 按内容，`===` 按引用，`IValue` 的内建类型的值 `===` 按内容。
