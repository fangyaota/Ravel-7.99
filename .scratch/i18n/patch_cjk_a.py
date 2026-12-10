"""CJK 字面量 → Messages.T 键：SysFiles / SysTime / ReflectModule / BuiltinClasses.Interfaces

每个替换都断言出现次数，避免误伤；文案本身逐字不变，只换承载方式。
"""
import io, sys

REPL = {
"Runtime/Builtins/SysFiles.cs": [
    # ---- ReadText
    ('Fs("读文件", () =>', 'Fs(Messages.T("runtime.io.op_read_text"), () =>', 1),
    ('NeedFile(p, "读文件")', 'NeedFile(p, Messages.T("runtime.io.op_read_text"))', 2),
    # ---- WriteText
    ('Fs("写文件", () =>', 'Fs(Messages.T("runtime.io.op_write_text"), () =>', 1),
    ('NeedParentDir(p, "写文件")', 'NeedParentDir(p, Messages.T("runtime.io.op_write_text"))', 2),
    ('As<StringVal>(b, "WriteText 的内容")', 'As<StringVal>(b, Messages.T("runtime.io.arg_content", "WriteText"))', 1),
    # ---- AppendText
    ('Fs("追加文件", () =>', 'Fs(Messages.T("runtime.io.op_append_text"), () =>', 1),
    ('NeedParentDir(p, "追加文件")', 'NeedParentDir(p, Messages.T("runtime.io.op_append_text"))', 2),
    ('As<StringVal>(b, "AppendText 的内容")', 'As<StringVal>(b, Messages.T("runtime.io.arg_content", "AppendText"))', 1),
    # ---- ReadBytes
    ('Fs("读字节", () =>', 'Fs(Messages.T("runtime.io.op_read_bytes"), () =>', 1),
    ('NeedFile(p, "读字节")', 'NeedFile(p, Messages.T("runtime.io.op_read_bytes"))', 2),
    # ---- WriteBytes
    ('Fs("写字节", () =>', 'Fs(Messages.T("runtime.io.op_write_bytes"), () =>', 1),
    ('NeedParentDir(p, "写字节")', 'NeedParentDir(p, Messages.T("runtime.io.op_write_bytes"))', 2),
    ('BytesOf(b, "WriteBytes 的内容")', 'BytesOf(b, Messages.T("runtime.io.arg_content", "WriteBytes"))', 1),
    # ---- 异步族
    ('FsAsync("读文件", async () =>', 'FsAsync(Messages.T("runtime.io.op_read_text"), async () =>', 1),
    ('As<StringVal>(b, "WriteTextTask 的内容")', 'As<StringVal>(b, Messages.T("runtime.io.arg_content", "WriteTextTask"))', 1),
    ('FsAsync("写文件", async () =>', 'FsAsync(Messages.T("runtime.io.op_write_text"), async () =>', 1),
    ('As<StringVal>(b, "AppendTextTask 的内容")', 'As<StringVal>(b, Messages.T("runtime.io.arg_content", "AppendTextTask"))', 1),
    ('FsAsync("追加文件", async () =>', 'FsAsync(Messages.T("runtime.io.op_append_text"), async () =>', 1),
    ('FsAsync("读字节", async () =>', 'FsAsync(Messages.T("runtime.io.op_read_bytes"), async () =>', 1),
    ('BytesOf(b, "WriteBytesTask 的内容")', 'BytesOf(b, Messages.T("runtime.io.arg_content", "WriteBytesTask"))', 1),
    ('FsAsync("写字节", async () =>', 'FsAsync(Messages.T("runtime.io.op_write_bytes"), async () =>', 1),
    # ---- 其余操作
    ('Fs("删除", () =>', 'Fs(Messages.T("runtime.io.op_delete"), () =>', 1),
    ('Fs("建目录", () =>', 'Fs(Messages.T("runtime.io.op_mkdir"), () =>', 1),
    ('Fs("列目录", () =>', 'Fs(Messages.T("runtime.io.op_list_dir"), () =>', 1),
    ('Messages.T("runtime.io.dir_op_failed", "列目录", p)', 'Messages.T("runtime.io.dir_op_failed", Messages.T("runtime.io.op_list_dir"), p)', 1),
    ('Fs("看文件大小", () =>', 'Fs(Messages.T("runtime.io.op_path_size"), () =>', 1),
    ('NeedFile(p, "看文件大小")', 'NeedFile(p, Messages.T("runtime.io.op_path_size"))', 1),
    ('Fs("看修改时间", () =>', 'Fs(Messages.T("runtime.io.op_path_time"), () =>', 1),
    ('NeedFile(p, "看修改时间")', 'NeedFile(p, Messages.T("runtime.io.op_path_time"))', 1),
    ('Fs("复制", () =>', 'Fs(Messages.T("runtime.io.op_copy"), () =>', 1),
    ('NeedFile(src, "复制")', 'NeedFile(src, Messages.T("runtime.io.op_copy"))', 1),
    ('NeedParentDir(dst, "复制")', 'NeedParentDir(dst, Messages.T("runtime.io.op_copy"))', 1),
    ('Fs("移动", () =>', 'Fs(Messages.T("runtime.io.op_move"), () =>', 1),
    ('NeedFile(src, "移动")', 'NeedFile(src, Messages.T("runtime.io.op_move"))', 1),
    ('NeedParentDir(dst, "移动")', 'NeedParentDir(dst, Messages.T("runtime.io.op_move"))', 1),
    ('Fs("读当前目录", () =>', 'Fs(Messages.T("runtime.io.op_current_dir"), () =>', 1),
    ('Fs("切目录", () =>', 'Fs(Messages.T("runtime.io.op_chdir"), () =>', 1),
    ('Messages.T("runtime.io.dir_op_failed", "切换工作目录", p)', 'Messages.T("runtime.io.dir_op_failed", Messages.T("runtime.io.op_change_dir"), p)', 1),
    ('Fs("按行切", () =>', 'Fs(Messages.T("runtime.io.op_split_lines"), () =>', 1),
    ('As<StringVal>(a, "SplitLines 的内容")', 'As<StringVal>(a, Messages.T("runtime.io.arg_content", "SplitLines"))', 1),
    ('Fs("规整路径", () =>', 'Fs(Messages.T("runtime.io.op_path_clean"), () =>', 1),
    ('Fs("拼路径", () =>', 'Fs(Messages.T("runtime.io.op_path_join"), () =>', 1),
    ('Fs("取目录名", () =>', 'Fs(Messages.T("runtime.io.op_path_dir"), () =>', 1),
    ('Fs("取文件名", () =>', 'Fs(Messages.T("runtime.io.op_path_base"), () =>', 1),
    ('Fs("取扩展名", () =>', 'Fs(Messages.T("runtime.io.op_path_ext"), () =>', 1),
],

"Runtime/Builtins/SysTime.cs": [
    ('Fs("取当前时间", () =>', 'Fs(Messages.T("runtime.time.op_now_ms"), () =>', 1),
    ('Fs("拆时间", () =>', 'Fs(Messages.T("runtime.time.op_time_parts"), () =>', 1),
    ('Fs("拼时间", () =>', 'Fs(Messages.T("runtime.time.op_make_time"), () =>', 1),
    ('As<DictVal>(a, "MakeTime 的 parts")', 'As<DictVal>(a, Messages.T("runtime.time.arg_parts", "MakeTime"))', 1),
    ('Fs("等待", () =>', 'Fs(Messages.T("runtime.time.op_sleep"), () =>', 1),
    ('BuiltinClasses.IntArg(a, "Sleep 的毫秒数")', 'BuiltinClasses.IntArg(a, Messages.T("runtime.time.arg_ms", "Sleep"))', 1),
    ('Fs("格式化时间", () =>', 'Fs(Messages.T("runtime.time.op_format_time"), () =>', 1),
    ('As<StringVal>(b, "FormatTime 的格式串")', 'As<StringVal>(b, Messages.T("runtime.time.arg_format", "FormatTime"))', 1),
    ('Fs("解析时间", () =>', 'Fs(Messages.T("runtime.time.op_parse_time"), () =>', 1),
    ('As<StringVal>(a, "ParseTime 的文本")', 'As<StringVal>(a, Messages.T("runtime.time.arg_text", "ParseTime"))', 1),
    ('As<StringVal>(b, "ParseTime 的格式串")', 'As<StringVal>(b, Messages.T("runtime.time.arg_format", "ParseTime"))', 1),
    ('what + " 的毫秒数", " bigint"', 'Messages.T("runtime.time.arg_ms", what), " bigint"', 1),
],

"Ravel.Reflect/ReflectModule.cs": [
    ('PluginKit.Text(name, "Reflect.Type 的类型名")', 'PluginKit.Text(name, Messages.T("runtime.reflect.arg_type_name", "Reflect.Type"))', 1),
    ('TypeOf(t, "Reflect.New 的类型")', 'TypeOf(t, Messages.T("runtime.what.type_of", "Reflect.New"))', 1),
    ('"构造 " + type.Name', 'Messages.T("runtime.reflect.construct", type.Name)', 1),
    ('PluginKit.Text(name, "Reflect.Call 的名字")', 'PluginKit.Text(name, Messages.T("runtime.reflect.arg_method_name", "Reflect.Call"))', 1),
    ('var scope = static_ ? "静态" : "实例";',
     'var scope = Messages.T(static_ ? "runtime.reflect.scope_static" : "runtime.reflect.scope_instance");', 1),
    ('? $"有这个名字,但参数个数对不上。它有的是:{ArityList(arities)}"',
     '? Messages.T("runtime.reflect.no_member_arity_mismatch", ArityList(arities))', 1),
    (': $"没有这个名字。用 `Reflect.Type \\"…\\" |> .Members ()` 或 `t.Members ()` 列一下有什么";',
     ': Messages.T("runtime.reflect.no_member_missing");', 1),
    ('x + " 个"', 'Messages.T("runtime.reflect.arity_count", x)', 1),
    ('? "（一个都没有）"', '? Messages.T("runtime.reflect.arity_none")', 1),
],

"Runtime/BuiltinClasses.Interfaces.cs": [
    ('''                $"`interface` 后面只能跟接口（一个要求：`interface 某接口 {{ … }}`）"
                + $"或一张要求表（`interface [A B] {{ … }}`）—— {of} 是个类；"
                + "要给某个类实现接口就写成 `某个接口 那个类 { … }`", ErrorKind.Type),''',
     '''                Messages.T("runtime.interface.class_not_interface", of), ErrorKind.Type),''', 1),
    ('''                "`interface` 后面要跟一个代码块（`interface { … }`）、一个接口（一个要求，"
                + "`interface 某接口 { … }`）或一张要求表（`interface [A B] { … }`），"
                + $"得到 {param.Type}", ErrorKind.Argument),''',
     '''                Messages.T("runtime.interface.needs_block_or_interface", param.Type), ErrorKind.Argument),''', 1),
    ('("实现体", Block)', '(Messages.T("runtime.interface.impl_body"), Block)', 1),
    ('''                "造实现要写成 `某个接口 那个类 { … }`（接口后面跟一个**类对象**），"
                + $"得到 {param.Type}", ErrorKind.Argument),''',
     '''                Messages.T("runtime.interface.impl_needs_class", param.Type), ErrorKind.Argument),''', 1),
    ('''                "`instance` 只在实现体的槽里有效：此刻没有正在被服务的实例"
                + "（它指的是「这一次调用在服务谁」，离开那次调用就没有了）", ErrorKind.Name));''',
     '''                Messages.T("runtime.interface.instance_outside_impl"), ErrorKind.Name));''', 1),
    ('''            "`instance` 是只读的：它由引擎指到这一次服务的实例，不能赋值", ErrorKind.Access));''',
     '''            Messages.T("runtime.interface.instance_read_only"), ErrorKind.Access));''', 1),
],
}

fail = 0
for path, subs in REPL.items():
    s = io.open(path, encoding="utf-8", newline="").read()
    for old, new, want in subs:
        got = s.count(old)
        if got != want:
            print(f"!! {path}: expected {want}x, found {got}x :: {old[:60]!r}")
            fail += 1
            continue
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)

print("failures:", fail)
sys.exit(1 if fail else 0)
