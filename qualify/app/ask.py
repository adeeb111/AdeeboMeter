from data import *
# Ask: turned on from the tray menu, asked by keyboard, its strip with Run and Stop; and every button of the top bar through UI Automation alone
def one(): return until(lambda: next(iter(installed()), None), 20)
def askwin(pid): return next((x for x in windows(pid) if x['title'] == 'Ask' and x['w'] > 300), None)
def words(h): return [i[1] for i in items(h, ('Text', 'Button', 'Edit', 'Document', 'ListItem', 'Hyperlink', 'Group')) if i[1]]
def traffic(secs=2):
    a = psutil.net_io_counters(); time.sleep(secs); b = psutil.net_io_counters(); return round((b.bytes_recv - a.bytes_recv + b.bytes_sent - a.bytes_sent) / secs / 1024)
def start():
    wipe(); q = install(NEW, 'ask', '1.1.9'); time.sleep(3); killall(); seed('1.1.9', mine={**MINE, 'lang': 'en', 'theme': 'light', 'mcp': '0', 'zoom': '100', 'view': 'everything'}); os.startfile(LNK); q = one(); until(lambda: widget(q.pid), 30); time.sleep(5); clear(); return q
def question(q, text, name, rx):
    h = askwin(q.pid)['h']; win32gui.SetForegroundWindow(h); time.sleep(.5); e = until(lambda: find(h, '^Message$', ('Edit',)), 15); l, t, r, b = win32gui.GetWindowRect(h)
    note(name + ': the box is in UI Automation', bool(e)); click(*(((e[2][0] + e[2][2]) / 2, (e[2][1] + e[2][3]) / 2) if e else ((l + r) / 2 - 20, b - 75))); time.sleep(.5); send_keys(text, with_spaces=True, pause=.02); time.sleep(.5); shot(name + '-typed'); send_keys('{ENTER}')
    ok = until(lambda: find(h, '^Run$', ('Button',)), 25); shot(name + '-offer'); note(name + ': words when it offers', words(h)[-40:]); check(name + ': it asks first, with Run and Not now', 'both buttons', (bool(ok), bool(find(h, '^Not now$'))), ok and find(h, '^Not now$'))
    if not ok: return
    quiet = traffic(); click((ok[2][0] + ok[2][2]) / 2, (ok[2][1] + ok[2][3]) / 2); time.sleep(1.5); busy, strips = [], []
    for k in range(3): busy.append(traffic(1)); strips.append([i[1] for i in items(h, ('Text', 'Button')) if re.search(r' - \d+ s$|^Running$|^Stop$', i[1])])
    shot(name + '-running'); s = find(h, '^Stop$', ('Button',)); note(name + ': the strip while it runs', strips); flat = [z for x in strips for z in x]; secs = [int(m.group(1)) for z in flat for m in [re.search(r' - (\d+) s$', z)] if m]
    check(name + ': the strip says Running, what, and counts the seconds, with Stop', 'Running / ... - N s / Stop', flat, 'Running' in flat and 'Stop' in flat and len(set(secs)) > 1)
    if name == 'speed':
        t = time.time(); moving = until(lambda: traffic(1) > 1000, 40, .1); check('speed: the line is really used while it runs', '> 1000 kB/s within 40 s of pressing Run', (moving, round(time.time() - t, 1)), moving); shot('speed-running-later'); s = find(h, '^Stop$', ('Button',))
    if not s: note(name + ': words now', words(h)[-40:]); return
    before = words(h); t = time.time(); click((s[2][0] + s[2][2]) / 2, (s[2][1] + s[2][3]) / 2); gone = until(lambda: not find(h, '^Stop$', ('Button',)), 20, .1); took = round(time.time() - t, 1); time.sleep(1); after = traffic(); time.sleep(2); shot(name + '-stopped'); new = [w for w in words(h) if w not in before]
    check(name + ': Stop ends it within 5 seconds', '< 5 s', took, gone and took < 5); note(name + ': traffic kB/s before, running, after Stop', (quiet, busy, after)); check(name + ': the chat says it was stopped, or what was measured', 'a sentence', new, any(re.search(r'stop|measured', w, re.I) for w in new)); cost(q, name)
def ask():
    q = start(); check('Ask is off at first', 'ask=0 or none', read_setting('ask'), read_setting('ask') in (None, '0')); check('no Ask window by itself', 'none', askwin(q.pid), not askwin(q.pid))
    tray(button='right'); shot('ask-tray'); c = choose(q.pid, 0, '^Turn on Ask'); t = time.time(); w = until(lambda: askwin(q.pid), 25); check('Ask turns on from the tray menu', 'its window opens', (c, w and w['rect'], round(time.time() - t, 1)), w)
    if not w: return
    time.sleep(8); shot('ask-open'); dump(w['h'], 'ask'); question(q, 'run a speed test', 'speed', 'speed test - ')
    time.sleep(3); question(q, 'run a traceroute to 1.1.1.1', 'traceroute', '(trace|path|route).* - ')
    h = askwin(q.pid); h and win32gui.PostMessage(h['h'], win32con.WM_CLOSE, 0, 0); time.sleep(3); check('closing Ask leaves the program running', 'yes', q.is_running(), q.is_running() and not askwin(q.pid))
def differ(a, b, box):
    from PIL import ImageChops
    d = ImageChops.difference(a.crop(box).convert('L'), b.crop(box).convert('L')).point(lambda v: 255 if v > 24 else 0); return round(sum(1 for v in d.resize((400, 220)).getdata() if v) / 880, 1)
def push(c):
    """the press a screen reader sends: no mouse, no key"""
    got = []
    for n, f in (('Invoke', lambda: c.iface_invoke.Invoke()), ('Toggle', lambda: c.iface_toggle.Toggle()), ('ExpandCollapse', lambda: c.iface_expand_collapse.Expand())):
        try: f(); return n
        except Exception as e: got.append(type(e).__name__)
    return None
def topbar():
    if not installed(): start()
    q = one(); h = hotkey_open(q.pid)['h']; time.sleep(4); press(h, '^Got it$'); top = win32gui.GetWindowRect(h)[1] + 8; dump(h, 'topbar'); shot('topbar')
    rows = [('Ask', '^Ask'), ('search', '^Search anything'), ('language', '^Language'), ('view', '^View'), ('menu', '^More:'), ('theme', '^Night theme'), ('side bar: My PC', '^My PC$'), ('tab: Health', '^Health$'), ('PC status', '^PC  ·'), ('back to corner', '^Back to corner')]
    for name, rx in rows:
        f = full(q.pid) or hotkey_open(q.pid); h = f['h']; win32gui.SetForegroundWindow(h); mouse.move(coords=(1500, 1015)); time.sleep(1); i = find(h, rx, ('Button', 'SplitButton', 'CheckBox', 'TabItem', 'RadioButton'))
        if not i: check(f'{name}: answers to a UI Automation press', 'in the window', 'not found', SKIP if name == 'Ask' and read_setting('ask') != '1' else False); continue
        a = ImageGrab.grab(); wa = {x['h'] for x in windows(q.pid)}; theme = read_setting('theme'); how = push(i[3]); time.sleep(2.5); b = shot('press-' + name.replace(':', '')); wb = {x['h'] for x in windows(q.pid)}; d = differ(a, b, (0, 0, 1920, 1000)); s = (full(q.pid) is not None, read_setting('theme'))
        ok = bool(how) and (s[1] != theme if name == 'theme' else not s[0] if name.startswith('back') else bool(askwin(q.pid)) if name == 'Ask' else d > 1 or wa != wb)
        check(f'{name}: answers to a UI Automation press', 'something happens', {'pattern': how, 'picture changed %': d, 'windows': (len(wa), len(wb)), 'theme': (theme, s[1])}, ok)
        if name == 'Ask' and askwin(q.pid): win32gui.PostMessage(askwin(q.pid)['h'], win32con.WM_CLOSE, 0, 0)
        elif name in ('search', 'language', 'view', 'menu'): send_keys('{ESC}')
        elif name == 'theme':
            z = find(full(q.pid)['h'], rx); z and push(z[3])
        time.sleep(1.5)
about(); part(ask); part(topbar); finish()
