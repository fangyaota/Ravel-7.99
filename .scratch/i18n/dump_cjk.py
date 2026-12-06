import io, re, sys

targets = [
    "Syntax/Parser.Atoms.cs",
    "Syntax/Parser.Comprehensions.cs",
    "Syntax/Parser.Definitions.cs",
    "Syntax/Parser.Expressions.cs",
    "Syntax/Parser.Patterns.cs",
    "Syntax/Parser.Postfix.cs",
    "Syntax/Parser.Rejections.cs",
    "Syntax/Parser.Statements.cs",
    "Syntax/CompileWarnings.cs",
]

cjk = re.compile(r"[\u4e00-\u9fff]")

for path in targets:
    with io.open(path, encoding="utf-8", newline="") as f:
        lines = f.read().split("\n")
    for i, line in enumerate(lines, 1):
        if cjk.search(line):
            print(f"{path}:{i}: {line!r}")
