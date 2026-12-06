import io, os, re

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

def load(path):
    sec = None; out = {}
    for line in io.open(path, encoding="utf-8"):
        line = line.strip()
        m = re.match(r'^\[([^\]]+)\]$', line)
        if m: sec = m.group(1); continue
        m = re.match(r'^([A-Za-z0-9_]+)\s*=\s*"(.*)"\s*$', line)
        if m and sec: out[sec + "." + m.group(1)] = m.group(2)
    return out

new = load(os.path.join(ROOT, ".scratch", "i18n", "parser-cli.toml"))

def rx(text):
    # unescape the toml escapes the loader understands
    text = text.replace('\\"', '"').replace("\\n", "\n").replace("\\t", "\t")
    out = []
    i = 0
    while i < len(text):
        if text[i] == "{" and i + 1 < len(text) and text[i+1].isdigit():
            j = text.index("}", i)
            out.append(".*?")
            i = j + 1
            continue
        out.append(re.escape(text[i]))
        i += 1
    return re.compile("".join(out), re.S)

tests = []
for dp, _, fns in os.walk(os.path.join(ROOT, "tests")):
    for fn in fns:
        if fn.endswith(".rav"):
            tests.append(os.path.join(dp, fn))

hits = {}
for t in tests:
    txt = io.open(t, encoding="utf-8").read()
    if "# --- expected ---" not in txt:
        continue
    expected = txt.split("# --- expected ---", 1)[1]
    for k, v in new.items():
        if len(v) < 8:
            continue
        if rx(v).search(expected):
            hits.setdefault(os.path.relpath(t, ROOT), []).append(k)

print("tests asserting an expected block:", sum(1 for t in tests if "# --- expected ---" in io.open(t, encoding="utf-8").read()))
print("test files whose expected text contains a newly keyed string:", len(hits))
for f in sorted(hits):
    print("  ", f, "->", len(hits[f]), "keys, e.g.", hits[f][:3])
