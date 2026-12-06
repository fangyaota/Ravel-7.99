"""列出 .cs 里含中日韩字符的字符串字面量。用法: python tools/scan_cjk.py [--count]"""
import io, os, re, sys

CJK = re.compile(r'[\u3000-\u303f\u4e00-\u9fff\uff00-\uffef]')

def literals(src):
    i, n = 0, len(src)
    line = 1
    while i < n:
        c = src[i]
        if c == '\n':
            line += 1; i += 1; continue
        if c == '/' and i + 1 < n and src[i+1] == '/':
            while i < n and src[i] != '\n': i += 1
            continue
        if c == '/' and i + 1 < n and src[i+1] == '*':
            i += 2
            while i + 1 < n and not (src[i] == '*' and src[i+1] == '/'):
                if src[i] == '\n': line += 1
                i += 1
            i += 2; continue
        if c in '"\'@$':
            start_line = line
            j = i
            verbatim = False
            if src[j] == '$': j += 1
            if j < n and src[j] == '@': verbatim = True; j += 1
            elif src[j] == '@': verbatim = True; j += 1
            if j >= n or src[j] != '"': i += 1; continue
            j += 1
            buf = []
            while j < n:
                ch = src[j]
                if verbatim and ch == '"' and j + 1 < n and src[j+1] == '"':
                    buf.append('"'); j += 2; continue
                if not verbatim and ch == '\\' and j + 1 < n:
                    buf.append(src[j:j+2]); j += 2; continue
                if ch == '"':
                    j += 1; break
                if ch == '\n': line += 1
                buf.append(ch); j += 1
            text = ''.join(buf)
            if CJK.search(text):
                yield start_line, text
            i = j; continue
        if c == "'":
            j = i + 1
            if j < n and src[j] == '\\': j += 2
            else: j += 1
            while j < n and src[j] != "'":
                if src[j] == '\n': break
                j += 1
            i = j + 1; continue
        i += 1

rows = []
for root, dirs, files in os.walk('.'):
    if 'obj' in root or 'bin' in root or '.git' in root: continue
    for f in files:
        if not f.endswith('.cs'): continue
        p = os.path.join(root, f)
        try: src = io.open(p, encoding='utf-8', errors='replace').read()
        except OSError: continue
        for ln, text in literals(src):
            rows.append((p.replace('\\','/')[2:], ln, text))

only_count = '--count' in sys.argv
if only_count:
    from collections import Counter
    for p, c in Counter(r[0] for r in rows).most_common(): print(f"{c:4d}  {p}")
    print(f"合计 {len(rows)} 处, {len(set(r[0] for r in rows))} 个文件")
else:
    for p, ln, text in rows:
        print(f"{p}:{ln}: {text[:70]}")
    print(f"合计 {len(rows)} 处")
