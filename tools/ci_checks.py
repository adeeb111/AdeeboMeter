#!/usr/bin/env python3
# Cheap source checks that run on every build (hunt-5): each guards a mistake that already shipped once.
#  1. code swallowed by a // comment on a one-line statement (football keys, the Bluetooth send links, a lost comma)
#  2. every script in the site's pages and the two workers parses (the phone page had no automated run at all)
#  3. the phone page and the PC agree: the same 256 matching words, and both sign the same pairing fields (R-1)
from pathlib import Path
import glob, json, os, re, subprocess, sys, tempfile

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.chdir(root)
bad = []

# 1 ---------------------------------------------------------------------------------------------------------------
stmt = re.compile(r'(\b(?:public|private|internal|static|readonly|protected)\b[^;]*[=;]|\belse\b\s*\{|\bif\s*\(.*\)\s*\{?.*;|\w+\s*\(.*\)\s*;\s*\}|=\s*new\s+\w+.*;|\breturn\b[^.]*;\s*\}|^\s*\w[\w.]*\s*\(.*\)\s*;)')
tail = re.compile(r'(?:^|[\s;{}])[A-Z]\w*(?:\.[A-Z]\w*)*\s*\([^()]*\)\s*;\s*$')   # PascalCase call ending the comment
def comment_of(line):
    i, ins, verb = 0, None, False
    while i < len(line):
        c = line[i]
        if ins:
            if c == '\\' and not verb: i += 2; continue
            if c == ins:
                if verb and line[i + 1:i + 2] == '"': i += 2; continue
                ins = None
        else:
            if line.startswith('//', i): return line[:i], line[i + 2:]
            if line.startswith('/*', i):
                j = line.find('*/', i + 2); i = len(line) if j < 0 else j + 2; continue
            if c in '"\'': ins, verb = c, i > 0 and line[i - 1] == '@'
        i += 1
    return line, None
for f in glob.glob('src/**/*.cs', recursive=True):
    for n, l in enumerate(open(f, encoding='utf-8', errors='replace'), 1):
        code, com = comment_of(l.rstrip('\n'))
        if com is None or not code.strip(): continue
        if stmt.search(com):   # round 6: no word in front of the code excuses it
            bad.append('%s:%d: code after // looks swallowed: %s' % (f, n, com.strip()[:120]))
        elif tail.search(com):   # 30 Nov: a call at the END of a comment, after some words (ThemeScrollbars in ApplyTheme)
            bad.append('%s:%d: a call ends this // comment - swallowed?: %s' % (f, n, com.strip()[-120:]))

# 1b (30 Nov, after the fifth swallowed call): no // comment after code at all. Code added to the end of such a line
# silently becomes comment. Comments after code are /* ... */, which has an end, so anything after it still runs.
# Whole-line // comments are fine. The scan follows @"..." strings across lines (a certificate in one holds "//").
def trailing_slashes(t):
    hits = []; inverb = False
    for n, line in enumerate(t.split('\n'), 1):
        i, L, ins, verb, code = 0, len(line), ('"' if inverb else None), inverb, False
        while i < L:
            c = line[i]
            if ins:
                if c == '\\' and not verb: i += 2; continue
                if c == ins:
                    if verb and line[i + 1:i + 2] == '"': i += 2; continue
                    ins, verb = None, False
                i += 1; continue
            if line.startswith('//', i):
                if code: hits.append(n)
                break
            if line.startswith('/*', i):
                j = line.find('*/', i + 2); i = L if j < 0 else j + 2; continue
            if c in '"\'': ins, verb = c, i > 0 and line[i - 1] == '@'
            if not c.isspace(): code = True
            i += 1
        inverb = ins == '"' and verb
    return hits
for f in sorted(glob.glob('src/**/*.cs', recursive=True)):
    for n in trailing_slashes(open(f, encoding='utf-8-sig', errors='replace').read()):
        bad.append('%s:%d: // comment after code - use /* ... */ (code added after a // is silently lost)' % (f, n))

# 1c (30 Nov): the same rule for the website's JavaScript - no // comment after code in docs/*.js, inline <script>s,
# the workers and the playground sources. Uses a real parser (acorn, via tools/js_trailing_comments.js) because JS has
# regex literals and template strings. Skipped with a note if node or acorn isn't there.
_js = ['docs/*.js', 'docs/**/*.html', 'tools/relay/worker.js', 'tools/remote/worker.js', 'tools/shell/*.js', 'tools/shell/shell.src.html', 'tools/lab/*.js', 'tools/lab/lab.src.html']
_jsf = sorted(set(p for g in _js for p in glob.glob(g, recursive=True)))
try:
    _r = subprocess.run(['node', 'tools/js_trailing_comments.js'] + _jsf, capture_output=True, text=True, timeout=600)
    if _r.returncode == 3: print('note: JS comment check skipped - ' + _r.stdout.strip())
    elif _r.returncode != 0: bad.extend(l for l in _r.stdout.splitlines() if l.strip())
except (OSError, subprocess.TimeoutExpired) as e:
    print('note: JS comment check skipped - %s' % e)

# 2 ---------------------------------------------------------------------------------------------------------------
# node --check starts one process per script: they run side by side (21 Dec), the answers are read in the same order as before
from concurrent.futures import ThreadPoolExecutor
tmp = tempfile.TemporaryDirectory()
checked = [0]
jobs = []   # (path, message for its stderr)
def node_check(src, label):
    checked[0] += 1
    p = os.path.join(tmp.name, 'x%d.js' % checked[0])
    with open(p, 'w', encoding='utf-8') as o: o.write(src)
    jobs.append((p, lambda err: '%s: script does not parse: %s' % (label, ([l for l in err.splitlines() if 'Error' in l] or err.strip().splitlines() or ['?'])[0][:200])))   # the error, not node's version line under it
for f in sorted(glob.glob('docs/*.html')):
    html = open(f, encoding='utf-8').read()
    for k, m in enumerate(re.finditer(r'<script(?![^>]*\bsrc=)(?![^>]*type="(?!text/javascript|module)[^"]*")[^>]*>([\s\S]*?)</script>', html)):
        if m.group(1).strip(): node_check(m.group(1), '%s script %d' % (f, k + 1))
for f in ['tools/relay/worker.js', 'tools/remote/worker.js'] + glob.glob('docs/*.js'):
    if os.path.exists(f): jobs.append((f, lambda err, f=f: '%s: does not parse: %s' % (f, err.strip()[-200:])))
with ThreadPoolExecutor(max(2, min(8, os.cpu_count() or 2))) as pool:
    for (p, say), r in zip(jobs, pool.map(lambda j: subprocess.run(['node', '--check', j[0]], capture_output=True, text=True), jobs)):
        if r.returncode != 0: bad.append(say(r.stderr))
tmp.cleanup()

# 3 ---------------------------------------------------------------------------------------------------------------
cs = open('src/Remote/RemoteWords.cs', encoding='utf-8').read()
pc_words = re.search(r'List = "([^"]+)"', cs).group(1).split(' ')
app = open('docs/app.html', encoding='utf-8').read()
m = re.search(r'WORDS\s*=\s*"([^"]+)"\.split\(" "\)', app) or re.search(r'WORDS\s*=\s*(\[[^\]]+\])', app)
phone_words = (m.group(1).split(' ') if m and not m.group(1).startswith('[') else json.loads(m.group(1).replace("'", '"'))) if m else None
if not phone_words or phone_words != pc_words: bad.append('docs/app.html: the matching-word list differs from src/Remote/RemoteWords.cs')
rem = open('src/Remote/Remote.cs', encoding='utf-8').read()
if 'm.wv !== 2' not in app: bad.append('docs/app.html: the phone no longer refuses fewer matching words than it asked for (R-1)')
if '!/^[A-Za-z0-9+\\/=]*$/.test(c.d)' not in app: bad.append('docs/app.html: a screen picture from the PC goes into the page without its letters being checked (peekGot)')
for label in ['"hi2|', '"key2|']:
    if label not in rem or label.replace('"', '"') not in app: bad.append('pairing: %s is signed on one side only (Remote.cs vs app.html)' % label)

# 4 ---------------------------------------------------------------------------------------------------------------
# rule 8: no vendor or employer names anywhere in what ships (the source zip is `git archive HEAD`). The words are kept
# rot13 here so this file doesn't name them itself.
import codecs, subprocess
words = [codecs.decode(w, 'rot13') for w in ('abxvn', 'fe[ -]?bf', 'gvzbf')]
try:
    out = subprocess.run(['git', 'grep', '-n', '-i', '-I', '-E', r'\b(' + '|'.join(words) + r')\b', '--', '.', ':!review*'], capture_output=True, text=True).stdout
    for line in out.splitlines()[:10]: bad.append('rule 8: ' + line[:160])
except FileNotFoundError: pass

# rule 9 (hunters17): the offline cache's version V matches the files it lists
# (rules 9-11, 13 and 14 are five scripts that only read: they run side by side, 21 Dec)
with ThreadPoolExecutor(5) as pool:
    r9, r10, r11, r13, r14 = pool.map(lambda a: subprocess.run([sys.executable, str(Path(__file__).resolve().parent / a[0])] + a[1:], capture_output=True, text=True),
                            [['site_cache.py', '--check'], ['version.py'], ['store_listing.py', '--check'], ['agent_tools.py', '--check'], ['demo_data.py', '--check']])
if r9.returncode != 0: bad.append('rule 9: ' + (r9.stdout + r9.stderr).strip()[:200])
# rule 10 (hunters17, plan 7): every place that states the current version agrees with Program.Version
if r10.returncode != 0: bad.append('rule 10: ' + (r10.stdout + r10.stderr).strip()[:300])
# rule 11 (hunters17, plan 7): the Store listing in the repo matches the website, and the site's tool count is the Toolbox's
if r11.returncode != 0: bad.append('rule 11: ' + (r11.stdout + r11.stderr).strip()[:300])
# rule 13 (21 Dec): the website's list of questions for AI agents is the app's own (made from Mcp.Tools, never typed)
if r13.returncode != 0: bad.append('rule 13: ' + (r13.stdout + r13.stderr).strip()[:300])
# rule 14 (22 Dec): the website's app demo has the app's own tools, example results and words
if r14.returncode != 0: bad.append('rule 14: ' + (r14.stdout + r14.stderr).strip()[-300:])
# rule 12 (hunters17 release L-7): every top-level page is in the sitemap or says noindex (remote, r, 404 on purpose)
_sm = Path('docs/sitemap.xml').read_text(encoding='utf-8')
for _p in sorted(Path('docs').glob('*.html')):
    if _p.name == 'index.html': continue
    _t = _p.read_text(encoding='utf-8', errors='replace')
    if 'name="robots" content="noindex"' in _t: continue
    if ('adeebometer.com/' + _p.name) not in _sm and ('adeebometer.com/' + _p.stem + '<') not in _sm: bad.append('rule 12: docs/%s is neither in sitemap.xml nor noindex' % _p.name)
# rule 15 (28 Dec, the split): the core knows no system and no window, the engine no system. What a system does its own way is in its own folder (src/, linux/)
_sys = r'DllImport|Microsoft\.Win32|"/(proc|sys|etc|var|run|dev)/'
for _g, _no in (('src/Core/*.cs', _sys + r'|System\.Windows|System\.Drawing|System\.Management'), ('src/Brain/Situation.cs', _sys + r'|System\.Windows|System\.Drawing|System\.Management'), ('engine/*.cs', _sys)):
    for _f in sorted(glob.glob(_g)):
        for _n, _l in enumerate(open(_f, encoding='utf-8'), 1):
            if re.search(_no, _l) and not _l.lstrip().startswith('//'): bad.append('rule 15: %s:%d belongs in a system folder, not in the shared code: %s' % (_f, _n, _l.strip()[:80]))
print('\n'.join(bad) if bad else 'ci checks: all clean (%d scripts parsed, %d matching words agree)' % (checked[0], len(pc_words)))
sys.exit(1 if bad else 0)
