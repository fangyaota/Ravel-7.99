"""cjk-b 批次:把 Syntax/Lowering.cs 里 28 处写死的中文文案换成 Messages.T 键。

原则:
  * 只动"降糖期就能算出"的静态片段(Lit / Str / new StringLiteral 的字符串实参);
    TypeName(...) / ValueType(...) 这些运行时 AST 一律原样保留,拼接顺序不变。
  * 每个替换都断言"原文恰好出现 1 次",否则直接退出(不允许静默漏改)。
"""
import io, sys

ROOT = "D:/Workspace/Ravel 7.99"
PATH = ROOT + "/Syntax/Lowering.cs"

# (说明, 旧, 新)  —— 旧串按文件里的字节原样写
REPL = [
    # ---- 三处内部断言(引擎不该走到这里,但用户可能看到) ----
    ("98  internal_statement",
     '_ => throw new NotSupportedException($"Lowering 没认这条语句:{s.GetType().Name}"),',
     '_ => throw new NotSupportedException(Messages.T("lowering.internal_statement", s.GetType().Name)),'),

    ("165 internal_expression",
     '_ => throw new NotSupportedException($"Lowering 没认这个节点:{e.GetType().Name}"),',
     '_ => throw new NotSupportedException(Messages.T("lowering.internal_expression", e.GetType().Name)),'),

    ("495 internal_pattern",
     'throw new InvalidOperationException("引擎内部:Lowering 里有个模式没接分支 —— " + p.GetType().Name);',
     'throw new InvalidOperationException(Messages.T("lowering.internal_pattern", p.GetType().Name));'),

    # ---- CheckParam: 前缀两分支 + 共用分隔 ----
    ("360 param_needs",
     '            ? Lit($"参数 {AstPrinter.Describe(p)} 需要 ", at)\n'
     '            : Lit($"参数 \'{shownName}\' 需要 ", at);',
     '            ? Lit(Messages.T("lowering.param_needs", AstPrinter.Describe(p)), at)\n'
     '            : Lit(Messages.T("lowering.param_needs_named", shownName), at);'),

    ("362 sep_got",
     'var msg = Concat(at, what, TypeName(typeRef, at), Lit("，得到 ", at), ValueType(value, at));',
     'var msg = Concat(at, what, TypeName(typeRef, at), Lit(Messages.T("lowering.sep_got"), at), ValueType(value, at));'),

    # ---- Bind: |> 条件 ----
    ("387 tail_condition_named",
     '                ? Lit($"\'{nm}\' 没过 `|>` 后面那个条件", at)\n'
     '                : Lit("这一整块没过 `|>` 后面那个条件", at);',
     '                ? Lit(Messages.T("lowering.tail_condition_named", nm), at)\n'
     '                : Lit(Messages.T("lowering.tail_condition_whole"), at);'),

    # ---- LiteralPattern: head 两分支 ----
    ("410 slot_wants / 411 param_needs",
     '                        ? Concat(at, Lit("这一格要的是 ", at), Lit(lit.Text, at))\n'
     '                        : Concat(at, Lit($"参数 {who} 需要 ", at), TypeName(Lower(lit.Domain), at));',
     '                        ? Concat(at, Lit(Messages.T("lowering.slot_wants"), at), Lit(lit.Text, at))\n'
     '                        : Concat(at, Lit(Messages.T("lowering.param_needs", who), at), TypeName(Lower(lit.Domain), at));'),

    # ---- LiteralPattern: msg 两分支(含全角括号) ----
    ("413/414/415 sep_got + sep_open/close",
     '                        ? Concat(at, head, Lit("，得到 ", at), Call(Ident("string", at), source),\n'
     '                                 Lit("（", at), ValueType(source, at), Lit("）", at))\n'
     '                        : Concat(at, head, Lit("，得到 ", at), ValueType(source, at));',
     '                        ? Concat(at, head, Lit(Messages.T("lowering.sep_got"), at), Call(Ident("string", at), source),\n'
     '                                 Lit(Messages.T("lowering.sep_open"), at), ValueType(source, at),\n'
     '                                 Lit(Messages.T("lowering.sep_close"), at))\n'
     '                        : Concat(at, head, Lit(Messages.T("lowering.sep_got"), at), ValueType(source, at));'),

    ("421 slot_wants",
     'var what = Concat(at, Lit("这一格要的是 ", at), Lit(lit.Text, at));',
     'var what = Concat(at, Lit(Messages.T("lowering.slot_wants"), at), Lit(lit.Text, at));'),

    ("426 sep_got",
     'Reject(Concat(at, what, Lit("，得到 ", at), got), at), at), at));',
     'Reject(Concat(at, what, Lit(Messages.T("lowering.sep_got"), at), got), at), at), at));'),

    # ---- MemberPattern ----
    ("461 member_missing",
     'Reject(Str($"要求成员 \'{mem}\'，可这一份上没有"), at), at), at));',
     'Reject(Str(Messages.T("lowering.member_missing", mem)), at), at), at));'),

    # ---- DictPattern ----
    ("469 dict_expected",
     'Reject(Concat(at, Lit("要的是字典（按 `键 -> 模式` 拆的那种），得到 ", at),',
     'Reject(Concat(at, Lit(Messages.T("lowering.dict_expected"), at),'),

    ("479 key_not_keyable",
     'Reject(Concat(at, Lit("这一项的键当不了键（要按值比的：数 / 串 / 字符 / 布尔 / `()`），得到 ", at),',
     'Reject(Concat(at, Lit(Messages.T("lowering.key_not_keyable"), at),'),

    ("482/483 wants_key + no_such_key",
     'var missing = Concat(at, Lit("要键 ", at), Call(Ident("string", at), key),\n'
     '                                             Lit("，可这一份上没有", at));',
     'var missing = Concat(at, Lit(Messages.T("lowering.wants_key"), at), Call(Ident("string", at), key),\n'
     '                                             Lit(Messages.T("lowering.no_such_key"), at));'),

    # ---- BindListCursor ----
    ("503 seq_expected",
     'new StringLiteral("要的是能按顺序取的东西（list / set / dict / 字符串 / Generator…），得到 ")',
     'new StringLiteral(Messages.T("lowering.seq_expected"))'),

    ("519 list_empty_expected",
     'Reject(Str("要的是空的，可这一串还有东西"), at), at), at));',
     'Reject(Str(Messages.T("lowering.list_empty_expected")), at), at), at));'),

    ("531 nth_missing",
     'Reject(Str($"要第 {k} 格，可这一串已经到底了"), at), at), at));',
     'Reject(Str(Messages.T("lowering.nth_missing", k)), at), at), at));'),

    # ---- EmitOwnTypeCheck ----
    ("563/564 slot_wants + param_needs + sep_got",
     'var msg = Concat(at, Lit(who is null ? "这一格要的是 " : $"参数 {who} 需要 ", at),\n'
     '                             TypeName(Lower(want), at), Lit("，得到 ", at), ValueType(source, at));',
     'var msg = Concat(at, Lit(who is null ? Messages.T("lowering.slot_wants") : Messages.T("lowering.param_needs", who), at),\n'
     '                             TypeName(Lower(want), at), Lit(Messages.T("lowering.sep_got"), at), ValueType(source, at));'),

    # ---- CheckGuard ----
    ("592 guard_failed",
     'Reject(Lit($"\'{name}\' 这一格的条件没过 —— 这一支不收这个值", at), at), at), at));',
     'Reject(Lit(Messages.T("lowering.guard_failed", name), at), at), at), at));'),
]

text = io.open(PATH, encoding="utf-8").read()
bad = 0
for tag, old, new in REPL:
    n = text.count(old)
    if n != 1:
        print(f"!! {tag}: 旧串出现 {n} 次(应为 1)")
        bad += 1
        continue
    text = text.replace(old, new)

if bad:
    print("== 未写入(存在不匹配)")
    sys.exit(1)

io.open(PATH, "w", encoding="utf-8", newline="").write(text)
print(f"ok: {len(REPL)} 组替换已写入 Syntax/Lowering.cs")
