from data import *
# pages ready before they are opened: a PC in use (the mouse moves all the time), a fresh install, then a day later (Windows' clock)
DEFAULT = {k: v for k, v in MINE.items() if k != 'softhour'}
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
def quietly(q, label, limit):
    """waits, with no window open, for the catch-up that finishes; its log only tells when"""
    n, l = len(runs()), Load(q); soft = lambda: [x for x in runs()[n:] if 'soft run' in x]
    def whole(): m = [re.search(r': (\d+) of (\d+) checks', x) for x in soft()]; return [z.group(0) for z in m if z and int(z.group(1)) >= int(z.group(2)) - 2]
    first = until(soft, limit, 2); t1 = round(time.time() - q.create_time()); done = until(whole, max(1, limit - t1), 2); t2 = round(time.time() - q.create_time()); l.go = False; got = runs()[n:]; v = [x[1] for x in l.v if x[0] > 20]
    note(label + ': lines in its log', got[:30]); note(label + ': processor % over time', l.v[::3]); check(label + ': the catch-up starts by itself while the PC is in use', f'"catching up" within {limit} s of the start', (first and first[0], f'{t1} s'), first and 'catching up' in first[0])
    check(label + ': the catch-up gets through its checks', 'all but at most 2', (done, soft(), f'{t2} s'), done); check(label + ': the processor stays low meanwhile', 'average under 10 %, never 5 looks (10 s) over 50 %', (round(sum(v) / max(1, len(v)), 1), max(v or [0])), v and sum(v) / len(v) < 10 and not any(min(v[i:i + 5]) > 50 for i in range(len(v) - 4)))
# what must be on the page to call it ready: names in UI Automation; the break page is painted, so it must differ from its own empty state
PAGES = [('My PC', 'PC Care', r'^Storage, (Fine|Look|Problem|Checked)'), ('My PC', 'My storage', None), ('My PC', 'Health', None), ('My Internet', "Where's the break?", None), ('My Apps', 'All apps', r'^Microsoft Edge$'), ('My Security', 'Overview', r'^Check again$'), ('My Security', 'Checkup', r'^Antivirus - ')]
BOX, EMPTY = (230, 200, 1890, 985), {}
def differs(x, y):
    from PIL import ImageChops
    d = ImageChops.difference(x.crop(BOX).convert('L'), y.crop(BOX).convert('L')).point(lambda v: 255 if v > 24 else 0); return round(sum(1 for v in d.resize((400, 220)).getdata() if v) / 880, 1)
def go(h, a, b): press(h, '^' + a + '$', ('Button',)); time.sleep(.6); press(h, '^' + re.escape(b) + '$', ('Button',))
def look(q, label):
    """each page about a second after the click, and again 5 s later: ready means its result is there and stays the same"""
    f = full(q.pid) or hotkey_open(q.pid); h = f['h']; time.sleep(2); press(h, '^Got it$', None, 1); win32gui.SetForegroundWindow(h)
    for a, b, rx in PAGES:
        go(h, a, b); time.sleep(.4); n = re.sub(r"[ '?,]", '', f'{label}-{a}-{b}'); x = shot(n + '-at-once', 'jpg'); w = [i[1] for i in items(h) if i[1]]; dump(h, n); time.sleep(5); y = shot(n + '-6s', 'jpg'); p = differs(x, y)
        if b == 'My storage': ok, why = bool(kept()) and 'Stop' not in w, ('a finished walk is kept', kept(), 'a walk is running' if 'Stop' in w else '')
        elif b in EMPTY: e = differs(EMPTY[b], x); ok, why = e > 1.5, f'{e} % differs from the empty page'
        else: hit = [z for z in w if re.search(rx, z)]; ok, why = bool(hit), hit[:2]
        check(f'{label}: {a} - {b} opens with its result', 'its result about a second after the click, and the same 5 s later (under 6 %)', (why, f'{p} % changed'), ok and p < 6)
def start():
    wipe(); q = install(NEW, 'quiet', '1.1.9'); time.sleep(3); killall(); seed('1.1.9', mine={**DEFAULT, 'lang': 'en', 'theme': 'light', 'mcp': '0', 'zoom': '100', 'view': 'everything', 'hidden': ''}); os.startfile(LNK); q = one(); until(lambda: widget(q.pid), 30); clear(); return q
def close(q): f = full(q.pid); f and win32gui.PostMessage(f['h'], win32con.WM_CLOSE, 0, 0); time.sleep(1.5)
def again_and_stop(q, label):
    """Check again and then Stop: the result from before must still be there"""
    h = full(q.pid)['h']; go(h, 'My PC', 'PC Care'); time.sleep(1); rx = PAGES[0][2]; names = lambda: [i[1] for i in items(h, ('Button',)) if re.match(r'(Storage|Speed|Devices|Windows|Stability|Start-up|Battery and sleep), ', i[1])]
    a = names(); ok = press(h, '^Check again$', ('Button',)); time.sleep(1); shot(label + '-again-1s'); dump(h, label + '-again'); m = names(); s = press(h, '^Stop', ('Button',), 3); time.sleep(3); shot(label + '-again-stopped'); dump(h, label + '-again-stopped'); z = names(); note(label + ': PC Care before, during, after Stop', (ok, s, a, m, z))
    if ok and a: check('PC Care: the old answers stay while Check again runs', 'no card without an answer', m, len(m) == len(a) and not any(re.search('not checked yet', x, re.I) for x in m)); check('PC Care: and after Stop', 'no card without an answer', (s, z), len(z) == len(a) and not any(re.search('not checked yet', x, re.I) for x in z) if s else SKIP)
    else: check('PC Care: Check again', 'a button and earlier answers', (ok, a), SKIP)
def pages():
    me = Person(); q = start(); h = hotkey_open(q.pid)['h']; time.sleep(3); press(h, '^Got it$'); 
    for a, b in (('My Internet', "Where's the break?"), ('My PC', 'Health')): go(h, a, b); time.sleep(1.5); EMPTY[b] = shot('empty-' + b[:6], 'jpg')
    killall(); q = start(); quietly(q, 'new install', 720); look(q, 'new install'); again_and_stop(q, 'stop'); close(q); killall(); os.startfile(LNK); q = one(); time.sleep(6); look(q, 'right after a restart'); close(q); killall()
    # a day later: Windows' clock 26 hours on, the program closed meanwhile
    subprocess.run(['net', 'stop', 'w32time'], capture_output=True); t0, m0 = time.time(), time.monotonic()
    def clock(v): win32api.SetSystemTime(*(lambda g: (g.tm_year, g.tm_mon, 0, g.tm_mday, g.tm_hour, g.tm_min, g.tm_sec, 0))(time.gmtime(v)))
    clock(t0 + 26 * 3600)
    try: note('the clock now', time.ctime()); os.startfile(LNK); q = one(); time.sleep(6); look(q, 'a day later, before any run'); close(q); killall(); os.startfile(LNK); q = one(); quietly(q, 'a day later', 1320); look(q, 'a day later, after the run')
    finally: clock(t0 + time.monotonic() - m0); subprocess.run(['net', 'start', 'w32time'], capture_output=True); note('the clock put back', time.ctime())
    me.go = False
def kept(): return [(x.name, x.stat().st_size, round(x.stat().st_mtime)) for x in DATA.glob('storage-*') if not x.name.endswith('.partial')]
def open_storage(q, name):
    hotkey_open(q.pid); time.sleep(2); h = full(q.pid)['h']; press(h, '^Got it$', None, 1); press(h, '^My PC$', ('Button',)); time.sleep(.5); press(h, '^My storage$', ('Button',)); time.sleep(.8); shot(name); dump(h, name); w = [i[1] for i in items(h) if i[1] and i[2][0] > 230 and i[2][1] > 210]; note(name + ': words on the page', w[:60]); return h, w
def storage():
    """nobody opens the page: do the drives get walked by themselves while someone uses the PC?"""
    me = Person(); q = start(); l = Load(q); t = time.time(); done = until(kept, 45 * 60, 5); up = round(time.time() - t); l.go = False; v = [x[1] for x in l.v]
    note('files of a drive walk', [(x.name, x.stat().st_size) for x in DATA.glob('storage-*')]); note('its log', runs()[-25:]); note('processor %', l.v[::15]); shot('storage-end-of-wait')
    check('My storage: the drives are walked by themselves while the PC is in use', 'a finished walk within 45 minutes of the start, the page never opened', (done, f'{up} s'), done); check('My storage: the processor stays low meanwhile', 'average under 10 %', round(sum(v) / max(1, len(v)), 1), v and sum(v) / len(v) < 10); open_storage(q, 'storage-1-at-once'); me.go = False
def view():
    """a finished walk stays on the page while a new one runs, after Stop and after a restart"""
    me = Person(); q = start(); h, w = open_storage(q, 'view-0-first'); time.sleep(2); press(h, '^Scan now', ('Button',), 3); t = time.time(); done = until(kept, 40 * 60, 3); note('seconds of the first walk', (round(time.time() - t), done)); time.sleep(6); shot('view-1-done')
    if not done: check('My storage: a walk asked for by hand ends', 'within 40 minutes', [(x.name, x.stat().st_size) for x in DATA.glob('storage-*')], False); return
    h, w = open_storage(q, 'view-1-again'); ok = press(h, '^(Scan now|Scan again|Check again)', ('Button',), 5); time.sleep(2.5); a = shot('view-2-while-it-runs'); dump(h, 'view-2'); time.sleep(5); s = press(h, '^Stop', ('Button',), 3); time.sleep(3); shot('view-3-stopped'); dump(h, 'view-3'); note('scan again pressed, Stop pressed', (ok, s))
    close(q); killall(); os.startfile(LNK); q = one(); time.sleep(6); open_storage(q, 'view-4-after-restart'); me.go = False
about(); part({'pages': pages, 'storage': storage, 'view': view}[sys.argv[1]]); finish()
