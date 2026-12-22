# Private bytes of the installed AdeeboMeter from the outside: every page (twice), then with the window closed, then opened again.
# What the bytes are made of comes from qualify/memory/heap at a few points.
from ui import *
MODE = sys.argv[1] if len(sys.argv) > 1 else 'wide'
HEAP = ['dotnet', str(Path('heapbin/heap.dll').absolute())]; rows = []; VER = '1.1.8' if os.environ.get('REF') == 'v1.1.8' else '1.1.9'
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
class MBI(ctypes.Structure): _fields_ = [('base', ctypes.c_void_p), ('abase', ctypes.c_void_p), ('aprot', wintypes.DWORD), ('part', wintypes.DWORD), ('size', ctypes.c_size_t), ('state', wintypes.DWORD), ('prot', wintypes.DWORD), ('type', wintypes.DWORD)]
def regions(pid):
    k = ctypes.WinDLL('kernel32'); k.OpenProcess.restype = ctypes.c_void_p; k.VirtualQueryEx.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_size_t]
    p = k.OpenProcess(0x410, 0, pid); a, out, m = 0, {}, MBI()
    while a < 0x7fffffff0000 and k.VirtualQueryEx(p, a, ctypes.byref(m), ctypes.sizeof(m)):
        if m.state == 0x1000 and m.type != 0x40000: out[m.base or 0] = (m.size, m.prot, m.type, m.abase)
        a = (m.base or 0) + m.size
    return p, out
def snap(q): return pb(q), {m.path for m in q.memory_maps()}, regions(q.pid)[1]
def step(q, label, was):
    '''what one step added: files loaded, the biggest new blocks and the texts in them'''
    k = ctypes.WinDLL('kernel32'); k.ReadProcessMemory.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_size_t, ctypes.c_void_p]
    now = snap(q); note(label, f'{was[0]} -> {now[0]} MB'); print('   files: ', sorted(os.path.basename(x) for x in now[1] - was[1])); h = regions(q.pid)[0]
    new = sorted(((s - was[2].get(b, (0,))[0], b, s, pr, ty, ab) for b, (s, pr, ty, ab) in now[2].items() if s > was[2].get(b, (0,))[0]), reverse=True); print('   new blocks: %d, %.1f MB' % (len(new), sum(x[0] for x in new) / 1048576))
    for d, b, s, pr, ty, ab in new[:8]:
        n = min(d, 2 << 20); buf = ctypes.create_string_buffer(n); k.ReadProcessMemory(h, b + s - d, buf, n, None); raw = buf.raw
        t = [x.decode('ascii') for x in re.findall(rb'[ -~]{10,60}', raw)]; w = [x.decode('utf-16-le') for x in re.findall(rb'(?:[ -~]\x00){8,60}', raw)]
        print(f'   {d / 1048576:6.2f} MB at {b:x} (from {ab:x}) prot {pr:x} type {ty:x}, zero {raw.count(0) * 100 // max(1, n)} %  first {raw[:24].hex()}\n        texts {t[:: max(1, len(t) // 10)][:10]}\n        wide {w[:: max(1, len(w) // 10)][:10]}')
    return now
def checks():
    q = install(NEW, 'mem', VER); time.sleep(3); h = (full(q.pid) or hotkey_open(q.pid))['h']; clear(); win32gui.SetForegroundWindow(h); skip_questions(h)
    press(h, '^View', ('SplitButton', 'Button')); time.sleep(1); choose(q.pid, h, '^Everything'); time.sleep(3); press(h, '^Got it$'); time.sleep(5); s = snap(q)
    for rnd in ('first', 'again'):
        for name in ('Toolbox', 'My checks', 'Terminal', 'Toolbox', 'My checks'):
            i = next((z for z in (subs(h) if name == 'My checks' else nav(h)) if re.sub(r'[\s\d]+$', '', z[1]) == name), None)
            if not i: note('no button', name); continue
            hit(i); time.sleep(.5); s = step(q, f'{rnd} {name} 0.5 s', s); time.sleep(3); s = step(q, f'{rnd} {name} 4 s', s); subs(h); s = step(q, f'{rnd} {name} read by UI Automation', s); shot(f'{rnd}-{name}', 'jpg')
        if rnd == 'first': shut(q, 'first', 1); h = hotkey_open(q.pid)['h']; time.sleep(4); s = step(q, 'opened again', s)
def uia_in(q): return any('uiautomationcore' in m.path.lower() for m in q.memory_maps())
def place(q):
    h = full(q.pid)['h']
    if MODE == 'realfirst': win32gui.ShowWindow(h, win32con.SW_MAXIMIZE); time.sleep(2); win32gui.SetForegroundWindow(h); return h
    win32gui.ShowWindow(h, win32con.SW_RESTORE); time.sleep(1); win32gui.MoveWindow(h, 20, 10, 1600, 960, True); time.sleep(2); win32gui.SetForegroundWindow(h); return h
def real():
    '''the places are learnt from one start of the program with UI Automation; the start that is measured only gets mouse clicks and one hotkey'''
    q = install(NEW, 'mem', VER); time.sleep(3); h = (full(q.pid) or hotkey_open(q.pid))['h']; clear(); win32gui.SetForegroundWindow(h); skip_questions(h)
    try: press(h, '^View', ('SplitButton', 'Button')); time.sleep(1); choose(q.pid, h, '^Everything'); time.sleep(3); press(h, '^Got it$')
    except Exception as e: print('no View menu:', repr(e))
    h = place(q); way = []
    for n in [i[1] for i in nav(h)][:-1]:
        i = next((z for z in nav(h) if z[1] == n), None)
        if not i: continue
        hit(i); time.sleep(1.5); way.append((n, i))
        for m in [z[1] for z in subs(h)][1:]:
            j = next((z for z in subs(h) if z[1] == m), None)
            if j: hit(j); time.sleep(1); way.append((f'{n} - {m}', j))
    note('places learnt', [w[0] for w in way]); hit(way[0][1]); time.sleep(6); exe = q.info['exe']; killall(); time.sleep(2)
    if MODE == 'realfirst':   # as if never used: only the settings stay
        gone = []
        for d in (BASE, DATA):
            for f in d.rglob('*'):
                if f.is_file() and f.suffix.lower() not in ('.exe', '.settings', '.config', '.dll') and 'uninst' not in f.name.lower():
                    try: f.unlink(); gone.append(f.name)
                    except OSError as e: print('kept', f, e)
        note('files removed before the measured start', gone)
    q = psutil.Popen([exe], cwd=os.path.dirname(exe)); time.sleep(8); q = psutil.Process(q.pid) if q.poll() is None else installed()[0]; take(q, 'widget alone')
    hotkey_open(q.pid); time.sleep(3); h = place(q); time.sleep(4); take(q, 'start'); note('UI Automation loaded in the program at the start', uia_in(q))
    def walk(rnd):
        for n, i in way: hit(i); time.sleep(2.5); take(q, f'{rnd} {n}'); shot(f'{rnd}-{n}', 'jpg')
    for rnd in ('first', 'second', 'third'): walk(rnd)
    note('UI Automation loaded in the program after the tours', uia_in(q)); shut(q, 'first', 5); f = hotkey_open(q.pid); time.sleep(3); check('the window opens again', 'yes', f and f['rect'], f)
    place(q); take(q, 'opened again'); walk('reopened'); shut(q, 'second', 2); look(q, 'second closed'); result()
def result():
    for r in ('first', 'second', 'third', 'reopened'): v = [x for n, x in rows if n.startswith(r + ' ') and 'closed' not in n]; note('peak ' + r, max(v) if v else None)
    top = max(v for _, v in rows); end = [v for n, v in rows if n.startswith('first closed')]; (OUT / 'memory.csv').write_text('\n'.join(f'{n},{v}' for n, v in rows), encoding='utf-8')
    check('never over 99 MB', '< 99 MB private', top, top < 99); note('closed 5 minutes', end[-1])
def go():
    q = install(NEW, 'mem', VER); time.sleep(3); h = (full(q.pid) or hotkey_open(q.pid))['h']; clear(); win32gui.SetForegroundWindow(h); skip_questions(h)
    press(h, '^View', ('SplitButton', 'Button')); time.sleep(1); choose(q.pid, h, '^Everything'); time.sleep(3); press(h, '^Got it$'); note('view now', read_setting('view'))
    if MODE == 'narrow': win32gui.ShowWindow(h, win32con.SW_RESTORE); time.sleep(1); win32gui.MoveWindow(h, 60, 20, 500, 900, True); time.sleep(3); h = full(q.pid)['h']
    time.sleep(5); take(q, 'start'); look(q, 'start'); tour(q, h, 'first', ('My storage', 'GPU', 'Hardware')); look(q, 'first tour done'); tour(q, h, 'second'); look(q, 'second tour done', False)
    shut(q, 'first', 5); look(q, 'closed 5 min')
    f = hotkey_open(q.pid); time.sleep(5); take(q, 'opened again'); shot('opened-again'); check('the window opens again', 'yes', f and f['rect'], f)
    if MODE == 'uiaoff': w = widget(q.pid); note('UI Automation still reads the widget, the window', (len(items(w['h'])) if w else 'no widget', len(items(f['h'])))); tray(); time.sleep(1); shot('tray-after'); f = hotkey_open(q.pid); win32gui.SetForegroundWindow(f['h'])
    if f: tour(q, f['h'], 'third'); shut(q, 'second', 2); look(q, 'second closed')
    top = max(v for _, v in rows); note('peak', top); end = [v for n, v in rows if n.startswith('first closed')]; (OUT / 'memory.csv').write_text('\n'.join(f'{n},{v}' for n, v in rows), encoding='utf-8')
    check('never over 99 MB', '< 99 MB private', top, top < 99); check('closed for 5 minutes', 'at most 64 MB private', end[-1], end[-1] <= 64)
    if os.environ.get('GITHUB_STEP_SUMMARY'):
        with open(os.environ['GITHUB_STEP_SUMMARY'], 'a', encoding='utf-8') as s: s.write('|MB private|at|\n|-|-|\n' + ''.join(f'|{v}|{n}|\n' for n, v in rows))
about(); wipe(); part(checks if MODE == 'checks' else real if MODE.startswith('real') else go); finish()
