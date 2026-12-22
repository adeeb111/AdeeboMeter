from data import *
# pages ready before they are opened: a PC in use (the mouse moves all the time), a fresh install, then a day later (Windows' clock)
def one(): return until(lambda: next(iter(installed()), None), 20)
class Person(threading.Thread):
    """someone at the PC: the mouse moves a little every 10 seconds, so Windows never counts it as idle"""
    def __init__(s): super().__init__(daemon=True); s.go = True; s.start()
    def run(s):
        while s.go:
            for d in (3, -3): win32api.mouse_event(win32con.MOUSEEVENTF_MOVE, d, 0, 0, 0); time.sleep(.1)
            time.sleep(10)
class Load(threading.Thread):
    """the program's processor use as a share of the whole PC, every 2 seconds, with its background helpers"""
    def __init__(s, q): super().__init__(daemon=True); s.q, s.v, s.go = q, [], True; s.start()
    def cpu(s): return sum(sum(p.cpu_times()[:2]) for p in [s.q] + s.q.children(recursive=True))
    def run(s):
        a, t = s.cpu(), time.time()
        while s.go:
            time.sleep(2)
            try: b, u = s.cpu(), time.time(); s.v.append((round(u - s.q.create_time()), round(max(0, b - a) / (u - t) / psutil.cpu_count() * 100, 1))); a, t = b, u
            except psutil.Error: break
def runs():
    """what its log says about quiet runs; only to know when to look"""
    r = []
    for f in list(BASE.glob('1.1.9/AdeeboMeter*.log')) + list(DATA.glob('AdeeboMeter*.log')): r += [l for l in f.read_text(encoding='utf-8', errors='replace').splitlines() if 'soft run' in l or 'drive check' in l or 'storage' in l.lower()]
    return r
def quietly(q, label, limit, more=0):
    n = len(runs()); l = Load(q); until(lambda: len([x for x in runs()[n:] if 'soft run' in x]) > 0, limit, 2); up = round(time.time() - q.create_time()); time.sleep(more); l.go = False; v = [x[1] for x in l.v]; got = runs()[n:]
    note(label + ': runs in its log', got[:20]); note(label + ': processor % over time', l.v[::3]); busy = [x[1] for x in l.v if x[0] > 60]
    check(label + ': the quiet run comes while the PC is in use', f'within {limit} s', (f'{up} s after start', got[:2]), any('soft run' in x for x in got))
    check(label + ': the processor stays low meanwhile', 'average under 10 %, never 5 looks (10 s) over 50 %', (round(sum(busy) / max(1, len(busy)), 1), max(busy or [0])), busy and sum(busy) / len(busy) < 10 and not any(min(busy[i:i + 5]) > 50 for i in range(len(busy) - 4)))
PAGES = [('My PC', None), ('My PC', 'My storage'), ('My PC', 'Health'), ('My Internet', None), ('My Internet', "Where's the break?"), ('My Apps', None), ('My Security', None), ('My Security', 'Checkup')]
def look(q, label):
    """each page 0.8 s after the click, and again 6 s later: ready at once means both show the same thing"""
    f = full(q.pid) or hotkey_open(q.pid); h = f['h']; time.sleep(2); press(h, '^Got it$'); win32gui.SetForegroundWindow(h)
    for a, b in PAGES:
        press(h, '^' + a + '$', ('Button',)) if not b else None
        if b:
            if not find(h, re.escape(b) + '$', ('Button',)): press(h, '^' + a + '$', ('Button',)); time.sleep(1)
            press(h, '^' + re.escape(b) + '$', ('Button',))
        time.sleep(.4); n = f'{label}-{a}-{b or "first"}'.replace(' ', '').replace("'", '').replace('?', ''); x = shot(n + '-at-once', 'jpg'); words = [i[1] for i in items(h, ('Text', 'Button', 'Pane')) if i[1]]; dump(h, n); time.sleep(5); y = shot(n + '-6s', 'jpg')
        from PIL import ImageChops
        box = (230, 200, 1890, 985); d = ImageChops.difference(x.crop(box).convert('L'), y.crop(box).convert('L')).point(lambda v: 255 if v > 24 else 0); p = round(sum(1 for v in d.resize((400, 220)).getdata() if v) / 880, 1)
        w = [z for z in words if re.search(r'not checked yet|Checking|Press Scan now|not run yet', z, re.I)]; check(f'{label}: {a}{" - " + b if b else ""} opens with its result', 'the same picture 0.8 s and 6 s after the click (under 6 % differs), no "not checked yet"', (f'{p} % differs', w[:4]), p < 6 and not w)
def start():
    wipe(); q = install(NEW, 'quiet', '1.1.9'); time.sleep(3); killall(); seed('1.1.9', mine={**MINE, 'lang': 'en', 'theme': 'light', 'mcp': '0', 'zoom': '100', 'view': 'everything', 'hidden': ''}); os.startfile(LNK); q = one(); until(lambda: widget(q.pid), 30); clear(); return q
def close(q): f = full(q.pid); f and win32gui.PostMessage(f['h'], win32con.WM_CLOSE, 0, 0); time.sleep(1.5)
def again_and_stop(q, label):
    h = full(q.pid)['h']; press(h, '^My PC$', ('Button',)); time.sleep(1.5); shot(label + '-before-again'); ok = press(h, '^Check again$', ('Button',)); time.sleep(1); shot(label + '-again-1s'); dump(h, label + '-again'); time.sleep(2); s = press(h, '^Stop', ('Button',), 3); time.sleep(3); shot(label + '-again-stopped'); note(label + ': pressed Check again, Stop', (ok, s))
    press(h, "^My Internet$", ('Button',)); time.sleep(1); press(h, "^Where's the break\\?$", ('Button',)); time.sleep(1); shot(label + '-break-before'); ok = press(h, '^(Find the break|Check again|Find it again)', ('Button',)); time.sleep(1); shot(label + '-break-1s'); dump(h, label + '-break'); s = press(h, '^Stop', ('Button',), 3); time.sleep(3); shot(label + '-break-stopped'); note(label + ': break: pressed run, Stop', (ok, s))
def pages():
    me = Person(); q = start(); quietly(q, 'new install', 600); look(q, 'new install'); again_and_stop(q, 'stop'); close(q); killall(); os.startfile(LNK); q = one(); time.sleep(6); look(q, 'right after a restart'); close(q); killall()
    # a day later: Windows' clock 26 hours on, the program closed meanwhile
    subprocess.run(['net', 'stop', 'w32time'], capture_output=True); t0, m0 = time.time(), time.monotonic()
    def clock(v): win32api.SetSystemTime(*(lambda g: (g.tm_year, g.tm_mon, 0, g.tm_mday, g.tm_hour, g.tm_min, g.tm_sec, 0))(time.gmtime(v)))
    clock(t0 + 26 * 3600)
    try: note('the clock now', time.ctime()); os.startfile(LNK); q = one(); time.sleep(6); look(q, 'a day later, before any run'); close(q); quietly(q, 'a day later', 900); look(q, 'a day later, after the run')
    finally: clock(t0 + time.monotonic() - m0); subprocess.run(['net', 'start', 'w32time'], capture_output=True); note('the clock put back', time.ctime())
    me.go = False
def kept(): return [(x.name, x.stat().st_size, round(x.stat().st_mtime)) for x in DATA.glob('storage-*') if not x.name.endswith('.partial')]
def open_storage(q, name):
    hotkey_open(q.pid); time.sleep(2); h = full(q.pid)['h']; press(h, '^Got it$', None, 1); press(h, '^My PC$', ('Button',)); time.sleep(.5); press(h, '^My storage$', ('Button',)); time.sleep(.8); shot(name); dump(h, name); w = [i[1] for i in items(h) if i[1] and i[2][0] > 230 and i[2][1] > 210]; note(name + ': words on the page', w[:60]); return h, w
def storage():
    """nobody opens the page: do the drives get walked by themselves while someone uses the PC?"""
    me = Person(); q = start(); l = Load(q); t = time.time(); done = until(kept, 38 * 60, 5); up = round(time.time() - t); l.go = False; v = [x[1] for x in l.v]
    note('files of a drive walk', [(x.name, x.stat().st_size) for x in DATA.glob('storage-*')]); note('its log', runs()[-12:]); note('processor %', l.v[::15]); shot('storage-end-of-wait')
    check('My storage: the drives are walked by themselves while the PC is in use', 'a finished walk within 38 minutes of the start, the page never opened', (done, f'{up} s'), done); check('My storage: the processor stays low meanwhile', 'average under 10 %', round(sum(v) / max(1, len(v)), 1), v and sum(v) / len(v) < 10); open_storage(q, 'storage-1-at-once'); me.go = False
def view():
    """a finished walk stays on the page while a new one runs, after Stop and after a restart"""
    me = Person(); q = start(); h, w = open_storage(q, 'view-0-first'); time.sleep(2); press(h, '^Scan now', ('Button',), 3); t = time.time(); done = until(kept, 30 * 60, 3); note('seconds of the first walk', (round(time.time() - t), done)); time.sleep(6); shot('view-1-done')
    if not done: check('My storage: a walk asked for by hand ends', 'within 30 minutes', [(x.name, x.stat().st_size) for x in DATA.glob('storage-*')], False); return
    h, w = open_storage(q, 'view-1-again'); ok = press(h, '^(Scan now|Scan again|Check again)', ('Button',), 5); time.sleep(2.5); a = shot('view-2-while-it-runs'); dump(h, 'view-2'); time.sleep(5); s = press(h, '^Stop', ('Button',), 3); time.sleep(3); shot('view-3-stopped'); dump(h, 'view-3'); note('scan again pressed, Stop pressed', (ok, s))
    close(q); killall(); os.startfile(LNK); q = one(); time.sleep(6); open_storage(q, 'view-4-after-restart'); me.go = False
about(); part({'pages': pages, 'storage': storage, 'view': view}[sys.argv[1]]); finish()
