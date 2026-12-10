"""可选批次：SysEnv / SysCmd / SysRegistry / SysCore / SysTask 的残余中文
每个替换断言出现次数；文案逐字不变。
"""
import io, sys

REPL = {
"Runtime/Builtins/SysEnv.cs": [
    ('Fs("读环境变量", () =>', 'Fs(Messages.T("runtime.io.op_read_env"), () =>', 2),
    ('As<StringVal>(b, "EnvOr 的默认值")', 'As<StringVal>(b, Messages.T("runtime.io.arg_default", "EnvOr"))', 1),
    ('Fs("设环境变量", () =>', 'Fs(Messages.T("runtime.io.op_set_env"), () =>', 1),
    ('As<StringVal>(b, "SetEnv 的值")', 'As<StringVal>(b, Messages.T("runtime.io.arg_value", "SetEnv"))', 1),
    ('Fs("删环境变量", () =>', 'Fs(Messages.T("runtime.io.op_delete_env"), () =>', 1),
],
"Runtime/Builtins/SysCmd.cs": [
    ('Await("跑命令", () =>', 'Await(Messages.T("runtime.io.op_run_cmd"), () =>', 1),
    ('FsAsync("跑命令", () =>', 'FsAsync(Messages.T("runtime.io.op_run_cmd"), () =>', 1),
    ('As<StringVal>(a, "cmd 的命令")', 'As<StringVal>(a, Messages.T("runtime.io.arg_command", "cmd"))', 1),
    ('As<StringVal>(a, "Open 的目标")', 'As<StringVal>(a, Messages.T("runtime.io.arg_target", "Open"))', 1),
],
"Runtime/Builtins/SysCore.cs": [
    ('As<StringVal>(a, "exit 的消息")', 'As<StringVal>(a, Messages.T("runtime.builtin.arg_message", "exit"))', 1),
    ('As<StringVal>(a, "ravel 的模块名")', 'As<StringVal>(a, Messages.T("runtime.builtin.arg_module_name", "ravel"))', 1),
    ('"SetErrorHook ", "一个函数"', '"SetErrorHook ", Messages.T("runtime.builtin.arg_function")', 1),
    ('"default ", "一个类型"', '"default ", Messages.T("runtime.builtin.arg_type")', 1),
    ('$"这一格要的是 {type}，得到 {value.Type}"', 'Messages.T("runtime.builtin.reject_type", type, value.Type)', 1),
],
"Runtime/Builtins/SysTask.cs": [
    ('As<ListVal>(a, "WaitAny 的句柄表")', 'As<ListVal>(a, Messages.T("runtime.task.arg_handles", "WaitAny"))', 1),
    ('As<WaitableVal>(list.Elements[i], "WaitAny 的元素")', 'As<WaitableVal>(list.Elements[i], Messages.T("runtime.task.arg_element", "WaitAny"))', 1),
    ('As<WaitableVal>(a, "HandleValue 的句柄")', 'As<WaitableVal>(a, Messages.T("runtime.task.arg_handle", "HandleValue"))', 1),
    ('$"那个活儿被取消了({h.Job.Status})"', 'Messages.T("runtime.task.cancelled", h.Job.Status)', 1),
    ('BuiltinClasses.IntArg(a, "Sleepable 的毫秒数")', 'BuiltinClasses.IntArg(a, Messages.T("runtime.time.arg_ms", "Sleepable"))', 1),
],
"Runtime/Builtins/SysRegistry.cs": [
    ('$"内置函数 \'{attr.Name}\'"', 'Messages.T("runtime.interop.builtin_label", attr.Name)', 1),
    ('why = " 要返回 RuntimeValue";', 'why = Messages.T("runtime.class.bad_signature_why_return");', 1),
    ('why = " 的参数要么是开头的 Interpreter，要么是 RuntimeValue";',
     'why = Messages.T("runtime.class.bad_signature_why_params");', 1),
    ('why = $" 要收 1~3 个实参（现在 {arity} 个）";',
     'why = Messages.T("runtime.class.bad_signature_why_arity", arity);', 1),
],
}

fail = 0
for path, items in REPL.items():
    text = io.open(path, encoding="utf-8").read()
    for old, new, count in items:
        got = text.count(old)
        if got != count:
            print(f"FAIL {path}: 期望 {count} 次，实际 {got} 次 -> {old[:60]}")
            fail += 1
            continue
        text = text.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(text)
    print(f"ok   {path}: {len(items)} 组替换")

print("failures:", fail)
sys.exit(1 if fail else 0)
