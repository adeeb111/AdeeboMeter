#!/usr/bin/env python3
"""The words and tools of the app demo (docs/demo.html), read from the app itself so the demo never drifts from it.
  python tools/demo_data.py            write docs/demo/tools.js and docs/demo/<lang>.js
  python tools/demo_data.py --check    fail when one is stale or a text has no translation
  python tools/demo_data.py --todo     list the texts that need a line in tools/demo-words.txt
Texts come from T("...") in docs/demo.js; translations from knowledge/lang-*.txt, then tools/demo-words.txt (english, then fr es ar bn zh, tabs between)."""
import json, re, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'docs' / 'demo'
LANGS = ['fr', 'es', 'ar', 'bn', 'zh']
S = r'"((?:[^"\\\n]|\\.)*)"'


def read(p): return (ROOT / p).read_text(encoding='utf-8-sig').replace('\r\n', '\n')
def lit(s): return json.loads('"' + s + '"')
def dump(name, value): return '/* Written by tools/demo_data.py - do not edit. */\nwindow.' + name + '=' + json.dumps(value, ensure_ascii=False, separators=(',', ':')) + ';\n'


def tools():
    box = read('src/Ui/FullView.Toolbox.cs')
    named = {}
    for m in re.finditer(r'\bT\("([a-z0-9]+)", ?' + S + ', ?' + S + ', ?(?:' + S + r'|null|[A-Za-z.]+)', box):
        named.setdefault(m[1], (lit(m[3]), lit(m[4]) if m[4] else ''))
    layout = box[box.index('string[][] TbLayout = {'):]; layout = layout[:layout.index('};')]
    groups = {g[0]: g[1:] for g in (re.findall(S, line) for line in layout.split('\n')[1:]) if g}
    home = read('src/Ui/FullView.ToolHome.cs'); home = home[home.index('string[][] Questions = {'):]; home = home[:home.index('};')]
    questions = [re.findall(S, line)[:3] for line in home.split('\n')[1:] if '{' in line]
    tags = {}
    for part in re.split(r'(?m)^== ', read('knowledge/terms.txt'))[1:]:
        tag = re.search(r'(?m)^tag: (.+)$', part)
        for i in re.findall(r'\btb\.([a-z0-9]+)', part.split('\n', 1)[0]):
            if tag: tags[i] = tag[1].strip()
    samples = {}
    for part in re.split(r'(?m)^== ', read('knowledge/examples.txt'))[1:]:
        lines = part.split('\n'); rows, given = [], ''
        for line in lines[1:]:
            if line.startswith('in: '): given = line[4:]
            elif re.match(r'-?\d\|', line):
                c = line.split('|'); rows.append([int(c[0]), c[1], c[2] if len(c) > 2 else '', c[3] if len(c) > 3 else ''])
        samples[lines[0].strip()] = (given, rows)
    asked = [[q[0], q[1], [i for g in q[2].split('|') for i in groups[g]]] for q in questions]
    every = [i for q in asked for i in q[2]]
    bad = [i for i in every if i not in named or i not in samples or i not in tags]
    if bad or len(every) != len(set(every)) or len(every) < 200: raise SystemExit('demo_data: the tool list changed form: %s' % bad[:9])
    return {'q': asked, 't': {i: [named[i][0], tags[i], '|'.join(b.split(' - ')[0].strip() for b in named[i][1].split('|')), samples[i][0], samples[i][1]] for i in every}}


def main():
    data = tools()
    said = [lit(x) for x in re.findall(r'\bT\(' + S, read('docs/demo.js'))]
    said += [q[1] for q in data['q']]
    for t in data['t'].values(): said += [t[0]] + [b for b in t[2].split('|') if b]
    said = list(dict.fromkeys(said)); may = [t[1] for t in data['t'].values()]   # a tool's one-line description stays English in the app when it has no translation
    extra = {}
    p = ROOT / 'tools' / 'demo-words.txt'
    if p.exists():
        for line in read('tools/demo-words.txt').split('\n'):
            c = line.split('\t')
            if len(c) == 6: extra[c[0]] = c[1:]
    # the page asks for each of these only when it is needed: names with the first tool list, results one question at a time
    files, missing = {'tools.js': dump('DEMO_TOOLS', {'q': data['q'], 't': {i: t[:4] for i, t in data['t'].items()}})}, []
    for q in data['q']: files['r-%s.js' % q[0]] = dump('DEMO_ROWS', {i: data['t'][i][4] for i in q[2]})
    ui = {lit(x) for x in re.findall(r'\bT\(' + S, read('docs/demo.js'))}
    for n, code in enumerate(LANGS):
        have = dict(line.split('\t', 1) for line in read('knowledge/lang-%s.txt' % code).split('\n') if '\t' in line and not line.startswith('#'))
        words = {}
        for s in said:
            w = have.get(s) or (extra[s][n] if s in extra else None)
            if w is None: missing.append(s)
            elif w != s: words[s] = w
        words.update((s, have[s]) for s in may if s in have)
        files[code + '.js'] = dump('DEMO_WORDS', {s: w for s, w in words.items() if s in ui})
        files[code + '-tools.js'] = dump('DEMO_WORDS', {s: w for s, w in words.items() if s not in ui})
    missing = list(dict.fromkeys(missing))
    if '--todo' in sys.argv: print('\n'.join(missing)); return
    if '--check' in sys.argv:
        old = [f for f, s in files.items() if not (OUT / f).exists() or (OUT / f).read_text(encoding='utf-8') != s]
        if old or missing: raise SystemExit('demo_data: stale %s, no translation %s' % (old, missing[:9]))
        print('demo: %d tools, %d texts in 6 languages' % (len(data['t']), len(said))); return
    OUT.mkdir(exist_ok=True)
    for f, s in files.items(): (OUT / f).write_text(s, encoding='utf-8', newline='\n')
    print('demo: %d tools, %d texts, %d without a translation' % (len(data['t']), len(said), len(missing)))


main()
