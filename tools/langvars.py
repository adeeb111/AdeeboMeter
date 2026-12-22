#!/usr/bin/env python3
# Lists texts that reach L.T() through a table, which tools/langcheck.py can't see, and have no translation.
#   python3 tools/langvars.py          -> each missing text with its languages, file and table; changes nothing; exit 1 if any
# How: it finds every static string table (string[] / string[][]) in src/, follows it to a loop variable or a direct index
# ("foreach (var c in LearnCards) ... L.T(c[1])", "L.T(Quick[i][2])"), and checks the texts in the columns that are translated.
# Single words that are ids or names (calls, SSH, Telnet) are left out; a longer name is listed: give it a line with the same words.
import glob, os, re, sys
sys.stdout.reconfigure(encoding='utf-8')
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LANGS = ('fr', 'es', 'ar', 'bn', 'zh')
have = {}
for c in LANGS:
    t = have[c] = set()
    for line in open(os.path.join(root, 'knowledge', 'lang-%s.txt' % c), encoding='utf-8'):
        k, tab, v = line.rstrip('\r\n').partition('\t')
        if tab and v.strip() and not k.startswith('#'): t.add(k)

def end_of(t, i, stop):
    """the index of the first `stop` outside brackets and texts, from i"""
    depth = 0
    while i < len(t):
        c = t[i]
        if c == '"':
            i += 1
            while i < len(t) and t[i] != '"': i += 2 if t[i] == '\\' else 1
        elif t.startswith('/*', i): i = (t.find('*/', i + 2) + 1) or len(t)
        elif c == "'" and re.match(r"'(\\.|[^'\\])'", t[i:i + 4]): i += 3 if t[i + 1] == '\\' else 2
        elif depth == 0 and c in stop: return i
        elif c in '{([': depth += 1
        elif c in '})]': depth -= 1
        i += 1
    return len(t)

def parts(t):
    """the comma-separated parts of an initialiser's inside"""
    out, i = [], 0
    while i < len(t):
        j = end_of(t, i, ','); out.append(t[i:j]); i = j + 1
    return out

SAME = {'Telnet', 'Kerberos'}   # names, the same in every language
LIT = re.compile(r'^\s*(?:/\*.*?\*/\s*)*(?:(?:AdeeboMeter\.)?L\.[TN]\(\s*)?"((?:[^"\\]|\\.)*)"\s*\)?\s*(?:/\*.*?\*/\s*)*$', re.S)
def text(p):
    m = LIT.match(p); return re.sub(r'\\(["\\])', r'\1', m.group(1)) if m else None

files = [f for f in glob.glob(os.path.join(root, 'src', '**', '*.cs'), recursive=True) if 'SelfTest' not in f]
src = {f: open(f, encoding='utf-8-sig').read() for f in files}
words = {f: set(re.findall(r'\w+', t)) for f, t in src.items()}
missing, seen = {}, 0
for f, t in src.items():
    for m in re.finditer(r'static\s+(?:readonly\s+)?string\s*(\[\](?:\[\])?)\s+(\w+)\s*=\s*(?:new\s*(?:string)?\s*\[\](?:\[\])?\s*)?\{', t):
        two, name = m.group(1) == '[][]', m.group(2); body = t[m.end():end_of(t, m.end(), '}')]
        cols, whole = set(), False
        others = [f] if len(re.findall(r'\b%s\b' % name, t)) > 1 else []
        others += [g for g in files if g != f and name in words[g] and not re.search(r'static\s+(?:readonly\s+)?\S+\s+%s\s*=' % name, src[g])]
        for g in others:
            u = src[g]; T = r'(?:L\.[TF]|Kit\.Sent)\(\s*'
            for k in re.finditer(T + name + r'\[[^\]]+\]\[(\d)\]', u): cols.add(int(k.group(1)))
            if re.search(T + name + r'\[[^\]]+\]\s*[),]', u): whole = True
            for k in re.finditer(r'(?:foreach\s*\(\s*var\s+(\w+)\s+in\s+%s\b)|(?:var\s+(\w+)\s*=\s*%s\[[^\]]+\]\s*[;,])' % (name, name), u):
                v = k.group(1) or k.group(2); near = u[k.end():k.end() + 4000]
                for q in re.finditer(T + v + r'\[(\d)\]', near): cols.add(int(q.group(1)))
                if re.search(T + v + r'\s*\)', near): whole = True
        if not cols and not whole: continue
        for row in parts(body):
            if two:
                r = re.match(r'\s*(?:/\*.*?\*/\s*)*new\s*(?:string)?\s*\[\]\s*\{', row, re.S)
                cells = parts(row[r.end():end_of(row, r.end(), '}')]) if r else []; texts = [text(cells[c]) for c in cols if c < len(cells)]
            else: texts = [text(row)] if whole else []
            for s in texts:
                if not s or not re.search(r'[A-Za-z]{2}', s) or s in SAME or (' ' not in s and (s[0].islower() or len(re.findall('[A-Z]', s)) > 1)): continue
                seen += 1; no = [c for c in LANGS if s not in have[c]]
                if no: missing.setdefault(s, (no, os.path.relpath(f, root), name))
for s, (no, f, name) in sorted(missing.items(), key=lambda z: (z[1][1], z[1][2])): print('%-15s %-40s %-16s %s' % (','.join(no), f, name, s))
print('%d texts in tables, %d without a translation in some language' % (seen, len(missing)))
sys.exit(1 if missing else 0)
