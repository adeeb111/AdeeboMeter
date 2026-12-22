# Private bytes of the installed AdeeboMeter from the outside: every page (twice), then with the window closed, then opened again.
# What the bytes are made of comes from qualify/memory/heap at a few points.
from ui import *
MODE = sys.argv[1] if len(sys.argv) > 1 else 'wide'
HEAP = ['dotnet', str(Path('heapbin/heap.dll').absolute())]; rows = []
def pb(p): return round(p.memory_info().private / 1048576, 1)
def take(p, label):
    try: v = pb(p); rows.append((label, v)); note('MB', f'{v:6}  {label}')
    except psutil.Error as e: check('running at ' + label, 'yes', repr(e), False)
def look(p, label, deep=True):
    r = subprocess.run(HEAP + [str(p.pid)] + (['deep'] if deep else []), capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=240)
    t = r.stdout + r.stderr[-1500:]; (OUT / f'heap-{re.sub("[^A-Za-z0-9]+", "-", label)}.txt').write_text(t, encoding='utf-8'); print(f'\n######## {label}\n{t}', flush=True); time.sleep(1)
def nav(h): return [i for i in items(h, ('Button',)) if i[2][2] <= win32gui.GetWindowRect(h)[0] + 240 and i[1]]
TABS = {'Storage', 'Doctor', 'Running', 'Cable', 'Wi-Fi', 'Live', 'Today', "What's wrong?", 'Internet traffic', "Where's the break?", 'World outages', 'Check a destination', 'Network story', 'PC Care', 'My storage', 'Health', 'GPU', 'Hardware', 'Network Doctor', "What's running", 'Your cable', 'Your Wi-Fi', 'Live capture',
        'All apps', 'Passport', 'Start-up', 'Overview', 'Connections', 'Privacy', 'Checkup', 'World', 'Toolbox', 'My checks', "What's happened", 'Replay', 'Topics', 'Inside Windows', 'My teams', 'Live scores', 'Fixtures', 'Headlines', 'Stream check', 'World markets', 'Currencies', 'Commodities', 'Line check', 'Casual investor', 'Terminal', 'Flow', 'Now', 'History'}
def subs(h):
    l, t, _, _ = win32gui.GetWindowRect(h); l, t = max(l, 0), max(t, 0); return [i for i in items(h, ('Button',)) if i[2][0] > l + 214 and t + 120 < i[2][1] < t + 270 and re.sub(r'[\s\d]+$', '', i[1]) in TABS]
def hit(i): click((i[2][0] + i[2][2]) / 2, (i[2][1] + i[2][3]) / 2)
def tour(q, h, rnd, looks=()):
    for n in [i[1] for i in nav(h)][:-1]:
        i = next((z for z in nav(h) if z[1] == n), None)
        if not i: continue
        hit(i); time.sleep(2); take(q, f'{rnd} {n}'); shot(f'{rnd}-{n}', 'jpg')
        for m in [z[1] for z in subs(h)][1:]:
            j = next((z for z in subs(h) if z[1] == m), None)
            if j: hit(j); time.sleep(2); take(q, f'{rnd} {n} - {m}'); shot(f'{rnd}-{n}-{m}', 'jpg')
            if m in looks: look(q, f'{rnd} {m}', False)
def shut(q, rnd, minutes):
    win32gui.PostMessage(full(q.pid)['h'], win32con.WM_CLOSE, 0, 0); until(lambda: not full(q.pid), 10); t = time.time()
    for s in [3, 10, 20, 30, 45, 60] + [60 + 20 * k for k in range(1, (minutes - 1) * 3 + 1)]:
        time.sleep(max(0, t + s - time.time())); take(q, f'{rnd} closed {s} s')
        if s == 30 and rnd == 'first': look(q, f'{rnd} closed 30 s')
def go():
    q = install(NEW, 'mem', '1.1.9'); time.sleep(3); h = (full(q.pid) or hotkey_open(q.pid))['h']; clear(); win32gui.SetForegroundWindow(h); skip_questions(h)
    press(h, '^View', ('SplitButton', 'Button')); time.sleep(1); choose(q.pid, h, '^Everything'); time.sleep(3); press(h, '^Got it$'); note('view now', read_setting('view'))
    if MODE == 'narrow': win32gui.ShowWindow(h, win32con.SW_RESTORE); time.sleep(1); win32gui.MoveWindow(h, 60, 20, 500, 900, True); time.sleep(3); h = full(q.pid)['h']
    time.sleep(5); take(q, 'start'); look(q, 'start'); tour(q, h, 'first', ('My storage', 'GPU', 'Hardware')); look(q, 'first tour done'); tour(q, h, 'second'); look(q, 'second tour done', False)
    shut(q, 'first', 5); look(q, 'closed 5 min')
    f = hotkey_open(q.pid); time.sleep(5); take(q, 'opened again'); shot('opened-again'); check('the window opens again', 'yes', f and f['rect'], f)
    if f: tour(q, f['h'], 'third'); shut(q, 'second', 2); look(q, 'second closed')
    top = max(v for _, v in rows); note('peak', top); end = [v for n, v in rows if n.startswith('first closed')]; (OUT / 'memory.csv').write_text('\n'.join(f'{n},{v}' for n, v in rows), encoding='utf-8')
    check('never over 99 MB', '< 99 MB private', top, top < 99); check('closed for 5 minutes', 'at most 64 MB private', end[-1], end[-1] <= 64)
    if os.environ.get('GITHUB_STEP_SUMMARY'):
        with open(os.environ['GITHUB_STEP_SUMMARY'], 'a', encoding='utf-8') as s: s.write('|MB private|at|\n|-|-|\n' + ''.join(f'|{v}|{n}|\n' for n, v in rows))
about(); wipe(); part(go); finish()
