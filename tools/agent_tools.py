#!/usr/bin/env python3
"""The questions an AI agent can ask, for the website - read from the app's own catalog in the C# sources, never typed by hand.
Writes docs/agent-tools.json, the question table in docs/agents.html (between its two marks) and docs/agents.md (that page as Markdown).
  python tools/agent_tools.py          write them
  python tools/agent_tools.py --check  fail when one is stale, or when the C# has a form this reader doesn't know (tools/ci_checks.py runs it)
  python tools/agent_tools.py --app <file>  compare with a dump of the built app: name, description, level, schema per line, tabs between"""
import html, json, re, sys
from html.parser import HTMLParser
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / 'docs'
SITE = 'https://adeebometer.com/'
STR = r'"(?:[^"\\]|\\.)*"'
LEVELS = {1: 'Look', 2: 'Look and run checks', 3: 'Act'}


def src(p): return (ROOT / p).read_text(encoding='utf-8-sig').replace('\r\n', '\n')
def text(lit): return json.loads(lit)   # these C# literals use only the escapes JSON has; anything else stops here
def need(ok, what):
    if not ok: raise SystemExit('agent_tools: ' + what + ' - the C# changed form, teach tools/agent_tools.py')
def block(s, start, end):
    i = s.find(start); need(i >= 0, start); j = s.find(end, i); need(j > i, end); return s[i + len(start):j]


def catalog():
    mcp, card, mem, flows = (src('src/' + p) for p in ('Mcp.cs', 'Brain/AgentCard.cs', 'Brain/Memory.cs', 'Brain/Flows.cs'))
    # FlowProposeWhat: text pieces and the ready-made flows, joined as the C# does
    ready = re.findall(r'new\[\] \{ (%s), (%s), (%s),\n' % (STR, STR, STR), block(flows, 'string[][] Ready = {', '\n        public static string ReadyTitle'))
    join = """string.Join("; ", Flows.Ready.Select(r => r[0] + " (" + r[1] + ") " + r[2].TrimEnd('.')))"""
    body = block(mcp, 'string FlowProposeWhat =', ';\n\n'); need(join in body and len(ready) > 5, 'FlowProposeWhat')
    body = body.replace(join, json.dumps('; '.join('%s (%s) %s' % (text(a), text(b), text(c).rstrip('.')) for a, b, c in ready), ensure_ascii=False))
    need(not re.sub(STR, '', body).replace('+', '').strip(), 'FlowProposeWhat')
    consts = {'FlowProposeWhat': ''.join(text(x) for x in re.findall(STR, body))}

    b = block(mcp, 'string[][] Tools = {', '\n        };')
    rows = re.findall(r'new\[\] \{ "(\w+)", (%s|\w+), "(\w*)", "([123])" \}' % STR, b)
    need(len(rows) == len(re.findall(r'(?m)^\s*new\[\] \{', b)) > 20, 'Mcp.Tools')

    b = block(mcp, 'Schema(string[] t)\n', 'AgentInput.Rules(')
    props, required, seen = {}, {}, 0
    cond = re.compile(r'if \(t\[2\] == "(\w+)"((?: \|\| t\[2\] == "\w+")*)\) ')
    for line in b.split('\n'):
        m = cond.search(line)
        if not m:
            need('t[2]' not in line and (not re.search(r'props\[|req\.Add', line) or 'Action<string, string, string> P' in line), 'Mcp.Schema: ' + line.strip()[:80]); continue
        rest = line[m.end():]; found = {}
        for n, ty, d in re.findall(r'\bP\("(\w+)", "(\w+)", (%s)\)' % STR, rest): found[n] = {'type': ty, 'description': text(d)}
        for n, ty, items, d in re.findall(r'props\["(\w+)"\] = new Dictionary<string, object> \{ \{ "type", "(\w+)" \},( \{ "items", new Dictionary<string, object> \{ \{ "type", "string" \} \} \},)? \{ "description", (%s) \} \}' % STR, rest):
            found[n] = dict([('type', ty)] + ([('items', {'type': 'string'})] if items else []) + [('description', text(d))])
        need(found and len(found) == len(re.findall(r'\bP\(|props\[', rest)), 'Mcp.Schema: ' + line.strip()[:80])
        for key in [m.group(1)] + re.findall(r'"(\w+)"', m.group(2)):
            props.setdefault(key, {}).update(found); required.setdefault(key, []).extend(re.findall(r'req\.Add\("(\w+)"\)', rest))

    # AgentInput.cs: the choices and the range of an input, by question.input or input alone, as AgentInput.Rules writes them
    inp = src('src/Brain/AgentInput.cs')
    cb = block(inp, 'string> Choices = ', '\n        };'); choices = dict(re.findall(r'\{ "([\w.]+)", "([\w,]+)" \}', cb)); need(len(choices) == cb.count('{ "'), 'AgentInput.Choices')
    rb = block(inp, 'double[]> Ranges = ', '\n        };'); ranges = {k: [float(a), float(b)] for k, a, b in re.findall(r'\{ "([\w.]+)", new\[\] \{ ([\d.]+), ([\d.e]+) \} \}', rb)}; need(len(ranges) == rb.count('{ "'), 'AgentInput.Ranges')
    def rules(name, props):
        out = {}
        for k, d in props.items():
            d = dict(d); c = choices.get(name + '.' + k)
            if c: d['enum'] = c.split(',')
            r = ranges.get(name + '.' + k) or ranges.get(k)
            if d['type'] == 'number' and r: d['minimum'], d['maximum'] = [int(x) if x == int(x) else x for x in r]
            out[k] = d
        return out

    use = {n: [text(x) for x in (a, c, f)] for n, a, c, f in re.findall(r'\{ "(\w+)", new\[\] \{ (%s), (%s), (%s) \} \}' % (STR, STR, STR), block(card, 'string[]> Use = ', '\n        };'))}
    pairs = lambda b: {k: text(v) for k, v in re.findall(r'\{ "(\w+)", (%s) \}' % STR, b)}
    changes = pairs(block(mem, 'string> Changes = ', '\n        };')); outputs = pairs(block(mem, 'string> Outputs = ', '\n        };'))
    schema = re.search(r'const string Schema = "([\d.]+)"', card); need(schema, 'AgentCard.Schema')
    acts = {'flush_dns': "Windows' name cache", 'pin_destination': "AdeeboMeter's watched list", 'unpin_destination': "AdeeboMeter's watched list"}
    tools = []
    for name, what, key, level in rows:
        need(name in use, 'AgentCard.Use has no ' + name); level = int(level); need(level < 3 or name in acts, 'what ' + name + ' changes')
        sch = {'type': 'object', 'properties': rules(name, props.get(key, {}))}
        if required.get(key): sch['required'] = required[key]
        tools.append({'name': name, 'description': text(what) if what[0] == '"' else consts[what], 'inputSchema': sch,
                      'when': use[name][0], 'cost': use[name][1], 'fresh': use[name][2], 'level': LEVELS[level],
                      'changes': acts[name] if level == 3 else changes.get(name, 'nothing'),
                      # 22 Dec (outside test): 'text' stands for one plain sentence, not for a field of that name
                      'answer_fields': outputs[name].split(',') if name in outputs and outputs[name] != 'text' else [],
                      **({'answer': 'one plain sentence, not JSON'} if outputs.get(name) == 'text' else {})})
    return schema.group(1), tools


def listing(schema, tools):
    return json.dumps({
        'about': 'Every question an AI agent can ask AdeeboMeter over MCP (--mcp) or the command line (--tool), made from the app\'s own catalog. The copy on a PC can differ: ask it for capabilities, which also says what is allowed now.',
        'page': SITE + 'agents.html', 'schema_version': schema,
        'cost': 'time to an answer; "measures" in fresh means it runs now and sends test traffic',
        'level': 'the access the person has to choose in Settings > General > AI assistants; each level includes the ones before it',
        'count': len(tools), 'tools': tools}, ensure_ascii=False, indent=1) + '\n'


def table(tools):
    e = lambda s: html.escape(s, quote=False)
    out = []
    for level in (1, 2, 3):
        mine = [t for t in tools if t['level'] == LEVELS[level]]
        out.append('<details><summary>%s <span>%d questions</span></summary>\n<div class="scroll" role="region" aria-label="Questions at %s" tabindex="0"><table><thead><tr><th scope="col">Ask</th><th scope="col">When it helps</th><th scope="col">Inputs</th><th scope="col">Time</th></tr></thead><tbody>' % (LEVELS[level], len(mine), LEVELS[level]))
        for t in mine:
            sch = t['inputSchema']; ins = ' '.join('<code>%s%s</code>' % (k, '*' if k in sch.get('required', []) else '') for k in sch['properties'])
            out.append('<tr><td><code>%s</code></td><td>%s</td><td>%s</td><td>%s</td></tr>' % (t['name'], e(t['when']) + ('' if t['changes'] == 'nothing' else '. Changes: ' + e(t['changes'])), ins or 'none', e(t['cost'])))
        out.append('</tbody></table></div></details>')
    return '\n'.join(out)


class Md(HTMLParser):
    """The page's <main> as Markdown: only the elements agents.html uses; one it doesn't know stops the build."""
    KNOWN = set('main nav h1 h2 h3 p ol ul li strong code pre a div details summary span table thead tbody tr th td br section'.split())
    def __init__(self):
        super().__init__(); self.out = []; self.on = self.skip = self.pre = False; self.lists = []; self.href = ''; self.cells = None
    def w(self, s): self.out.append(s)
    def handle_starttag(self, t, a):
        a = dict(a)
        if t == 'main': self.on = True
        if not self.on: return
        need(t in self.KNOWN, 'agents.html uses <%s>' % t)
        if t == 'nav': self.skip = True
        elif self.skip: return
        elif t in ('h1', 'h2', 'h3'): self.w('\n\n' + '#' * int(t[1]) + ' ')
        elif t == 'p': self.w('\n\n')
        elif t == 'summary': self.w('\n\n**')
        elif t in ('ol', 'ul'): self.lists.append([t, 0]); self.w('\n')
        elif t == 'li': self.lists[-1][1] += 1; self.w('\n' + ('%d. ' % self.lists[-1][1] if self.lists[-1][0] == 'ol' else '- '))
        elif t == 'strong': self.w('**')
        elif t == 'pre': self.pre = True; self.w('\n\n```\n')
        elif t == 'code' and not self.pre: self.w('`')
        elif t == 'a': self.href = a.get('href', ''); self.w('[')
        elif t == 'thead': self.w('\n')
        elif t == 'tr': self.cells = 0; self.w('\n|')
        elif t in ('td', 'th'): self.cells += 1; self.w(' ')
    def handle_endtag(self, t):
        if not self.on: return
        if t == 'main': self.on = False
        elif t == 'nav': self.skip = False
        elif self.skip: return
        elif t == 'summary': self.w('**')
        elif t in ('ol', 'ul'): self.lists.pop()
        elif t == 'strong': self.w('**')
        elif t == 'pre': self.pre = False; self.w('\n```\n')
        elif t == 'code' and not self.pre: self.w('`')
        elif t == 'a': self.w('](%s)' % (SITE + self.href[1:] if self.href.startswith('/') else SITE + 'agents.html' + self.href if self.href.startswith('#') else self.href))
        elif t in ('td', 'th'): self.w(' |')
        elif t == 'thead': self.w('\n|' + ' --- |' * self.cells)
    def handle_data(self, d):
        if self.on and not self.skip: self.w(d if self.pre else re.sub(r'\s+', ' ', d) if d.strip() else ' ' if '\n' not in d else '')


def markdown(page):
    p = Md(); p.feed(page); s = re.sub(r'\n{3,}', '\n\n', re.sub(r'[ \t]+\n', '\n', ''.join(p.out))).strip()
    return s + '\n\nThis is the Markdown copy of ' + SITE + 'agents.html\n'


def main():
    schema, tools = catalog()
    if '--app' in sys.argv:
        rows = [l.split('\t') for l in Path(sys.argv[sys.argv.index('--app') + 1]).read_text(encoding='utf-8-sig').splitlines()]
        bad = [t['name'] for t, r in zip(tools, rows) if [t['name'], t['description'], t['level'], t['inputSchema']] != [r[0], r[1], LEVELS[int(r[2])], json.loads(r[3])]]
        print('same as the app: %d questions' % len(tools) if not bad and len(rows) == len(tools) else 'differs from the app: %s (%d here, %d there)' % (', '.join(bad), len(tools), len(rows)))
        raise SystemExit(bool(bad) or len(rows) != len(tools))
    page_file = DOCS / 'agents.html'; page = page_file.read_bytes().decode('utf-8').replace('\r\n', '\n')
    mark = re.compile(r'(<!--questions-->).*?(<!--/questions-->)', re.S); need(len(mark.findall(page)) == 1, 'agents.html lost its <!--questions--> marks')
    new = mark.sub(lambda m: m.group(1) + '\n' + table(tools) + '\n' + m.group(2), page)
    outputs = {'agent-tools.json': listing(schema, tools), 'agents.html': new, 'agents.md': markdown(new)}
    stale = [n for n, s in outputs.items() if not (DOCS / n).exists() or (DOCS / n).read_bytes().decode('utf-8').replace('\r\n', '\n') != s]
    if '--check' in sys.argv:
        if stale: raise SystemExit('docs/' + ', docs/'.join(stale) + ' no longer match the app - run python tools/agent_tools.py, then python tools/site_cache.py')
        print('agent questions up to date: %d' % len(tools)); return
    for n in stale: (DOCS / n).write_text(outputs[n], encoding='utf-8', newline='\n')
    print('%d questions; wrote %s' % (len(tools), ', '.join(stale) or 'nothing (up to date)'))


if __name__ == '__main__': main()
