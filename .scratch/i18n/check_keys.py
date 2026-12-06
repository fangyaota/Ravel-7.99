import io, re, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

def load_toml(path):
    sec = None
    out = {}
    dup = []
    for line in io.open(path, encoding="utf-8"):
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        m = re.match(r'^\[([^\]]+)\]$', line)
        if m:
            sec = m.group(1)
            continue
        m = re.match(r'^([A-Za-z0-9_]+)\s*=\s*"(.*)"\s*$', line)
        if m and sec:
            full = sec + "." + m.group(1)
            if full in out:
                dup.append(full)
            out[full] = m.group(2)
    return out, dup

zh, _ = load_toml(os.path.join(ROOT, "i18n", "zh.toml"))
new, ndup = load_toml(os.path.join(ROOT, ".scratch", "i18n", "parser-cli.toml"))

overlap = sorted(set(zh) & set(new))
print("duplicate keys inside scratch toml:", ndup)
print("keys defined in BOTH zh.toml and scratch (would collide):", overlap)

used = {}
pat = re.compile(r'Messages\.T\(\s*"([^"]+)"')
files = []
for base in ("Syntax", "Cli"):
    for dp, _, fns in os.walk(os.path.join(ROOT, base)):
        for fn in fns:
            if fn.endswith(".cs"):
                files.append(os.path.join(dp, fn))

for f in files:
    txt = io.open(f, encoding="utf-8").read()
    for m in pat.finditer(txt):
        used.setdefault(m.group(1), []).append(os.path.relpath(f, ROOT))

# also keys appearing as ternary branches inside Messages.T(...)
pat2 = re.compile(r'Messages\.T\([^;]*?"((?:cli|parse|runtime)\.[A-Za-z0-9_.]+)"')
for f in files:
    txt = io.open(f, encoding="utf-8").read()
    for m in pat2.finditer(txt):
        used.setdefault(m.group(1), []).append(os.path.relpath(f, ROOT))

missing = sorted(k for k in used if k not in zh and k not in new)
print()
print("used keys:", len(used), "| defined total:", len(zh) + len(new))
print("MISSING (used but defined nowhere):")
for k in missing:
    print("   ", k, "<-", sorted(set(used[k])))
if ndup:
    print("WARNING duplicate keys in scratch:", ndup)
