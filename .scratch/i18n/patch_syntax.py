import io, sys

FAILS = []

def sub(path, old, new, count=1):
    with io.open(path, encoding="utf-8", newline="") as f:
        text = f.read()
    found = text.count(old)
    if found != count:
        FAILS.append(f"[MISS] {path}: expected {count}, found {found}: {old[:70]!r}")
        return
    with io.open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text.replace(old, new))

A = "Syntax/Parser.Atoms.cs"
C = "Syntax/Parser.Comprehensions.cs"
D = "Syntax/Parser.Definitions.cs"
E = "Syntax/Parser.Expressions.cs"
P = "Syntax/Parser.Patterns.cs"
Q = "Syntax/Parser.Postfix.cs"
R = "Syntax/Parser.Rejections.cs"
S = "Syntax/Parser.Statements.cs"
W = "Syntax/CompileWarnings.cs"

# ---------------- Parser.Atoms.cs ----------------
sub(A, '''Consume(TokenType.RightBracket, "推导式后需要 ']'");''',
       '''Consume(TokenType.RightBracket, Messages.T("parse.parser.expected_comprehension_terminator", "]"));''')
sub(A, '''Consume(TokenType.LeftBrace, "do 后面需要 '{'");''',
       '''Consume(TokenType.LeftBrace, Messages.T("parse.parser.do_needs_brace"));''')
sub(A, '''Consume(TokenType.RightBrace, "do 块末尾需要 '}'");''',
       '''Consume(TokenType.RightBrace, Messages.T("parse.parser.do_end_needs_brace"));''')
sub(A, '''ParseUserLambdaBody("lambda 体", Previous())''',
       '''ParseUserLambdaBody(Messages.T("parse.parser.lambda_body"), Previous())''', 2)
sub(A, '''ParseUserLambdaBody("lambda 体", arrow)''',
       '''ParseUserLambdaBody(Messages.T("parse.parser.lambda_body"), arrow)''', 2)
sub(A, '''Consume(TokenType.RightParen, "lambda 参数后需要 ')'");''',
       '''Consume(TokenType.RightParen, Messages.T("parse.parser.lambda_param_needs", ")"));''')
sub(A, '''Consume(TokenType.Arrow, "lambda 参数后需要 '=>'");''',
       '''Consume(TokenType.Arrow, Messages.T("parse.parser.lambda_param_needs", "=>"));''', 2)
sub(A, '''Consume(TokenType.Identifier, "lambda 参数需要一个名字（`(x: int) => …`）");''',
       '''Consume(TokenType.Identifier, Messages.T("parse.parser.lambda_param_needs_name"));''')
sub(A, '''Consume(TokenType.RightParen, "表达式后需要 ')'");''',
       '''Consume(TokenType.RightParen, Messages.T("parse.parser.expression_needs_close_paren"));''')
sub(A, '''Consume(TokenType.RightBrace, "推导式后需要 '}'");''',
       '''Consume(TokenType.RightBrace, Messages.T("parse.parser.expected_comprehension_terminator", "}"));''', 2)
sub(A, '''Consume(TokenType.RightBrace, "集合元素后需要 '}'");''',
       '''Consume(TokenType.RightBrace, Messages.T("parse.parser.set_element_needs_close_brace"));''')
sub(A, '''Consume(TokenType.DictArrow, "字典键后需要 '->'");''',
       '''Consume(TokenType.DictArrow, Messages.T("parse.parser.dict_key_needs_arrow"));''', 2)
sub(A, '''Consume(TokenType.RightBrace, "字典条目后需要 '}'");''',
       '''Consume(TokenType.RightBrace, Messages.T("parse.parser.dict_entry_needs_close_brace"));''')
sub(A, '''Consume(TokenType.Arrow, "模式后需要 '=>'");''',
       '''Consume(TokenType.Arrow, Messages.T("parse.parser.pattern_needs_arrow"));''')
sub(A, '''new StringLiteral($"实参不满足 '{param}' 的守卫")''',
       '''new StringLiteral(Messages.T("parse.parser.arg_guard_rejected", param))''')
sub(A, '''Consume(TokenType.LeftBrace, $"{context}需要 '{{' 开头");''',
       '''Consume(TokenType.LeftBrace, Messages.T("parse.parser.context_needs_open_brace", context));''')
sub(A, '''Consume(TokenType.RightBrace, "代码块末尾需要 '}'");''',
       '''Consume(TokenType.RightBrace, Messages.T("parse.parser.block_needs_close_brace"));''')

# ---------------- Parser.Comprehensions.cs ----------------
sub(C, '''ConsumeWord("in", "循环变量后面要跟 `in`");''',
       '''ConsumeWord("in", Messages.T("parse.parser.comprehension_needs_in"));''')

# ---------------- Parser.Definitions.cs ----------------
sub(D, '''Consume(TokenType.Identifier, "注解需要一个类型名，或者括号里的表达式")''',
       '''Consume(TokenType.Identifier, Messages.T("parse.parser.annotation_needs_type_name"))''')
sub(D, '''Consume(TokenType.Identifier, "'.' 后需要成员名")''',
       '''Consume(TokenType.Identifier, Messages.T("parse.parser.member_after_dot_needs_name"))''')
sub(D, '''Consume(TokenType.Identifier, "需要变量名")''',
       '''Consume(TokenType.Identifier, Messages.T("parse.parser.needs_variable_name"))''', 2)
sub(D, '''Consume(TokenType.Equal, "需要 '=' 或 ':='")''',
       '''Consume(TokenType.Equal, Messages.T("parse.parser.needs_equal_or_colon_equal"))''')
sub(D, '''Consume(TokenType.Equal, "需要 '='")''',
       '''Consume(TokenType.Equal, Messages.T("parse.parser.needs_equal"))''')

# ---------------- Parser.Expressions.cs ----------------
sub(E, '''        ConsumeWord("else", "`if` 后面要跟 `else` —— 三元写成 `a if 条件 else b`;"
                          + "只想挑一支跑,就写 `cond { } { }`");''',
       '''        ConsumeWord("else", Messages.T("parse.parser.ternary_needs_else"));''')

# ---------------- Parser.Patterns.cs ----------------
sub(P, '''Consume(TokenType.RightBracket, "列表模式末尾需要 ']'");''',
       '''Consume(TokenType.RightBracket, Messages.T("parse.pattern.list_needs_close_bracket"));''')
sub(P, '''Consume(TokenType.RightBrace, "模式末尾需要 '}'");''',
       '''Consume(TokenType.RightBrace, Messages.T("parse.pattern.needs_close_brace"));''')
sub(P, '''Consume(TokenType.DictArrow, "字典项的键后面需要 '->'");''',
       '''Consume(TokenType.DictArrow, Messages.T("parse.pattern.dict_key_needs_arrow"));''')
sub(P, '''Consume(TokenType.Identifier, "'..' 后面要跟个名字（`..rest` —— 名字自己起）");''',
       '''Consume(TokenType.Identifier, Messages.T("parse.pattern.rest_needs_name"));''')
sub(P, '''Consume(TokenType.RightParen, "模式括号没闭上");''',
       '''Consume(TokenType.RightParen, Messages.T("parse.pattern.unclosed_paren"));''')
sub(P, r'''Consume(TokenType.Identifier, "模式里要写一个名字、`_`、`..名字`、还是一个字面量（`1` / \"看\" / `()` / `true`）");''',
       r'''Consume(TokenType.Identifier, Messages.T("parse.pattern.expected_pattern"));''')
sub(P, '''                throw new SyntaxException(Messages.T("parse.pattern.rest_not_last"),
                    new SourceSpot(source, parts[i].Line, parts[i].Column));''',
       '''                throw FailAt("parse.pattern.rest_not_last",
                    new SourceSpot(source, parts[i].Line, parts[i].Column));''')

# ---------------- Parser.Postfix.cs ----------------
sub(Q, '''Consume(TokenType.RightParen, "括号实参没有收尾的 ')'");''',
       '''Consume(TokenType.RightParen, Messages.T("parse.parser.paren_arg_needs_close"));''')
sub(Q, '''Consume(TokenType.RightBracket, "索引要一个 ']' 收尾（`xs[0]`）");''',
       '''Consume(TokenType.RightBracket, Messages.T("parse.parser.index_needs_close_bracket"));''')

# ---------------- Parser.Rejections.cs ----------------
sub(R, '''        throw ParseError($"'{inc.Lexeme}' 只能跟在变量或字段后面、自己单独成句（`x{inc.Lexeme}`）——"
                       + "它是 `x += 1` 的简写，不交回值，所以写不进表达式里（前缀 `"
                       + inc.Lexeme + "x` 也不认）");''',
       '''        throw ParseError(Messages.T("parse.parser.bare_inc_dec", inc.Lexeme));''')
sub(R, '''            throw new SyntaxException(
                Messages.T("parse.parser.need_lvalue"),
                new SourceSpot(source, bad.Line, bad.Column));''',
       '''            throw FailAt("parse.parser.need_lvalue",
                new SourceSpot(source, bad.Line, bad.Column));''')

# ---------------- Parser.Statements.cs ----------------
sub(S, '''            throw new SyntaxException(
                label is null
                    ? "'break' / 'continue' 得写在循环里（`while` / `.Foreach`，或者带标签的语句）"
                    : $"找不到标签 '{label}' 标的那个循环",
                new SourceSpot(source, kw.Line, kw.Column));''',
       '''        {
            if (label is null) throw FailAt("parse.parser.break_continue_outside_loop", kw);
            throw FailAt("parse.parser.label_not_found", kw, label);
        }''')
sub(S, '''Consume(TokenType.Identifier, "需要变量名")''',
       '''Consume(TokenType.Identifier, Messages.T("parse.parser.needs_variable_name"))''')
sub(S, '''Consume(TokenType.BindArrow, "需要 ':<'");''',
       '''Consume(TokenType.BindArrow, Messages.T("parse.parser.needs_bind_arrow"));''')
sub(S, '''Consume(TokenType.Identifier, "'@' 后面需要标签名");''',
       '''Consume(TokenType.Identifier, Messages.T("parse.parser.needs_label_name"));''')
sub(S, '''            throw new SyntaxException(
                Messages.T("parse.parser.unused_label",lbl.Lexeme),
                new SourceSpot(source, lbl.Line, lbl.Column));''',
       '''            throw FailAt("parse.parser.unused_label", lbl, lbl.Lexeme);''')
sub(S, '''            throw new SyntaxException(
                Messages.T("parse.parser.invalid_inc_dec_target",op.Lexeme),
                new SourceSpot(source, op.Line, op.Column));''',
       '''            throw FailAt("parse.parser.invalid_inc_dec_target", op, op.Lexeme);''')
sub(S, '''            throw new SyntaxException(
                $"'{op.Lexeme}' 后面得收尾 —— `a{op.Lexeme}b` 会被读成 `a{op.Lexeme}` 和 `b` 两条语句"
                + (op.Type == TokenType.MinusMinus
                    ? "（连着写两个负号的话，中间那个空格不能省：`a - -b`）"
                    : ""),
                new SourceSpot(source, Peek().Line, Peek().Column));''',
       '''            throw FailAt("parse.parser.inc_dec_needs_terminator", Peek(), op.Lexeme,
                op.Type == TokenType.MinusMinus ? Messages.T("parse.parser.inc_dec_minus_minus_hint") : "");''')
sub(S, '''            throw new SyntaxException(Messages.T("parse.pattern.modifier_in_destructuring"),
                new SourceSpot(source, at.Line, at.Column));''',
       '''            throw FailAt("parse.pattern.modifier_in_destructuring", at);''')

# ---------------- CompileWarnings.cs ----------------
sub(W, '''                hits.Add(("这一格的 `()` 被后面的运算符吃进**实参**里了"
                        + "（`f () > 1` 读成的是 `f (() > 1)`）—— 要拿调用结果去算就给它加括号："
                        + "`(f ()) > 1`", arg));''',
       '''                hits.Add((Messages.T("parse.warn.bare_unit_arg_swallowed"), arg));''')
sub(W, '''                    hits.Add(("这一句只是个类型判断，什么都没绑 —— 想定义是不是漏了 '='？", st));''',
       '''                    hits.Add((Messages.T("parse.warn.type_test_without_bind"), st));''')

if FAILS:
    print("\n".join(FAILS))
    sys.exit(1)
print("all replacements applied")
