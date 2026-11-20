# 11、并发

`lib/tasks.rav` 把可挂起的工作包成任务，`Tasks.Cycle` 在一条线程上轮流推进它们。

### 11.1 任务就是待调函数

要把一段工作排进队列、稍后再跑，用 `Tasks.Task` 包一层。

```ravel
using "tasks.rav"
t := Tasks.Task (g: Tasks.TaskGroup) => { "算完了"; }
print (t.IsDone)
print (Tasks.Cycle [t])
print (t.IsDone)
```

```text
false
()
true
```

坑：`Tasks.Cycle` 交回 `()`，任务的结果留在 `t.Value` 上。

### 11.2 只有一个让出点

几个任务交错跑，靠 `g.Await` 让出线程。

```ravel
using "tasks.rav"
a := Tasks.Task (g: Tasks.TaskGroup) => { print "a 1"; print "a 2"; g.Await (Tasks.After 1); print "a 3"; }
b := Tasks.Task (g: Tasks.TaskGroup) => { print "b 1"; }
Tasks.Cycle [a b]
```

```text
a 1
a 2
b 1
a 3
```

坑：`Tasks.After` 的单位是毫秒；一个体里从头到尾不 `Await`，别的任务一步也走不了。

### 11.3 两个任务并行

两件事各自挂着等，线程在等待期间去推别的任务。

```ravel
using "tasks.rav"
a := Tasks.Task (g: Tasks.TaskGroup) => { print "a 开始"; g.Await (Tasks.After 100); print "a 结束"; "A"; }
b := Tasks.Task (g: Tasks.TaskGroup) => { print "b 开始"; g.Await (Tasks.After 10); print "b 结束"; "B"; }
print (Tasks.Cycle [a b])
print (a.Value)
print (b.Value)
```

```text
a 开始
b 开始
b 结束
a 结束
()
A
B
```

坑：顺序是交错的，两个体读写同一份共享状态，谁先跑由挂起的先后决定。

### 11.4 ITask 与 TaskBase

想造一种能被 `g.Await` 等的东西，实现 `ITask`；`TaskBase` 备好了各字段，只留 `WaitOn` 给子类写。

```ravel
using "tasks.rav"
ReadyTask ::= class Tasks.TaskBase {
    init = () => { this; }
    WaitOn = (g: Tasks.TaskGroup) => { Done = true; Val = 7; }
}
x := ReadyTask ()
out := 0
t := Tasks.Task (g: Tasks.TaskGroup) => { out = g.Await x; }
Tasks.Cycle [t]
print out
```

```text
7
```

坑：`ITask` 要求 `Done`、`Ok`、`Err`、`Claimed`、`IsDone`、`Value`、`WaitOn`、`Schedule`；`Tasks.Cycle` 的列表只收 `Task`，自己写的 `TaskBase` 子类要靠 `g.Await` 等。

### 11.5 系统活儿包成任务

文件读、命令跑这类系统调用交回 `WaitableVal`，`Tasks.Of` 把它包成任务。

```ravel
using "tasks.rav"
n := 0
t := Tasks.Task (g: Tasks.TaskGroup) => { n = (g.Await (Tasks.Of (System.ReadTextTask "README.md"))).Length (); }
Tasks.Cycle [t]
print (n > 0)
```

```text
true
```

坑：`Tasks.Of` 收的是 `System.*Task` 交回的 `WaitableVal`，不是路径；`Tasks.Cycle` 只收 `Tasks.Task` 包出来的任务，`Tasks.Of` 的结果要喂给 `g.Await`。
