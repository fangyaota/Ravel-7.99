import io, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FILES = [
    "Syntax/Parser.cs", "Syntax/Parser.Atoms.cs", "Syntax/Parser.Comprehensions.cs",
    "Syntax/Parser.Definitions.cs", "Syntax/Parser.Expressions.cs", "Syntax/Parser.Patterns.cs",
    "Syntax/Parser.Postfix.cs", "Syntax/Parser.Rejections.cs", "Syntax/Parser.Statements.cs",
    "Syntax/CompileWarnings.cs", "Syntax/Lexer.cs",
    "Cli/Program.cs", "Cli/AstDump.cs", "Cli/PathSet.cs", "Cli/Strip.cs",
    "Cli/Testing/GoldenTestRunner.cs",
]

def scan(path):
    s = io.open(path, encoding="utf-8").read()
    i, n = 0, len(s)
    stack = []
    line = 1
    ok = True
    while i < n:
        c = s[i]
        if c == "\n":
            line += 1; i += 1; continue
        if c == "/" and i + 1 < n and s[i+1] == "/":
            while i < n and s[i] != "\n":
                i += 1
            continue
        if c == "/" and i + 1 < n and s[i+1] == "*":
            i += 2
            while i + 1 < n and not (s[i] == "*" and s[i+1] == "/"):
                if s[i] == "\n": line += 1
                i += 1
            i += 2
            continue
        if c == '"' or (c == "@" and i + 1 < n and s[i+1] == '"') or (c == "$" and i + 1 < n):
            verbatim = False
            if c == "$":
                i += 1
                if i < n and s[i] == "@":
                    verbatim = True; i += 1
                if i < n and s[i] == '"':
                    i += 1
                else:
                    continue
            elif c == "@":
                verbatim = True; i += 1
                if i < n and s[i] == '"': i += 1
                else: continue
            else:
                i += 1
            while i < n:
                ch = s[i]
                if verbatim and ch == '"':
                    if i + 1 < n and s[i+1] == '"':
                        i += 2; continue
                    i += 1; break
                if not verbatim and ch == "\\":
                    i += 2; continue
                if not verbatim and ch == '"':
                    i += 1; break
                if ch == "\n": line += 1
                i += 1
            continue
        if c == "'":
            i += 1
            while i < n:
                ch = s[i]
                if ch == "\\":
                    i += 2; continue
                if ch == "'":
                    i += 1; break
                if ch == "\n":
                    return [(line, "unterminated char literal")]
                i += 1
            continue
        if c in "([{":
            stack.append((c, line)); i += 1; continue
        if c in ")]}":
            pair = {")": "(", "]": "[", "}": "{"}[c]
            if not stack or stack[-1][0] != pair:
                return [(line, f"unbalanced close {c!r}")]
            stack.pop(); i += 1; continue
        i += 1
    if stack:
        return [(ln, f"unclosed {ch!r}") for ch, ln in stack[:5]]
    return []

bad = 0
for f in FILES:
    p = os.path.join(ROOT, f)
    errs = scan(p)
    if errs:
        bad += 1
        print("FAIL", f, errs)
    else:
        print("ok  ", f)
print()
print("files with structure errors:", bad)
