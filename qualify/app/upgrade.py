from data import *
WITH = sys.argv[1] == 'assistants'   # AI assistants on: one set up under 1.1.8 knows the old path, so that name may stay
MINE['mcp'] = '1' if WITH else '0'
class Exists(threading.Thread):
    """200 times a second or so: is there a whole program, and does Windows' own entry point at one?"""
    def __init__(s): super().__init__(daemon=True); s.go, s.bad, s.n, s.log, s.last = True, [], 0, [], None; s.t = time.time(); s.start()
    def run(s):
        size = {'1.1.8': OLD.stat().st_size, '1.1.9': NEW.stat().st_size}
        while s.go:
            st = {}
            for v in size:
                try: st[v] = os.stat(BASE / v / 'AdeeboMeter.exe').st_size
                except OSError: st[v] = 0
            loc = os.path.basename(hkcu(UN).get('InstallLocation', '')); st['entry'] = loc; s.n += 1; key = json.dumps(st)
            if key != s.last: s.last = key; s.log.append((round(time.time() - s.t, 3), st))
            if not any(st[v] == size[v] for v in size) or st.get(loc) != size.get(loc): s.bad.append((round(time.time() - s.t, 3), st))
            time.sleep(.004)
def upgrade():
    t = time.time(); q = install(OLD, 'old', '1.1.8'); check('the released 1.1.8 installs', 'running', q and q.info['exe'][-28:], q, t); time.sleep(8); killall()
    seed(); os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); time.sleep(75); shot('up-1-old-with-data'); f = hotkey_open(q.pid); time.sleep(5); shot('up-2-old-full')
    if f: win32gui.PostMessage(f['h'], win32con.WM_CLOSE, 0, 0)
    time.sleep(2); a = snapshot(); note('1.1.8 dropped of the made-up settings', {k: (v, a['settings'].get(k)) for k, v in MINE.items() if a['settings'].get(k) != v}); note('1.1.8 pins', a['settings']['pin']); note('history days before', {k: len(v) for k, v in a['history'].items()}); cost(q, '1.1.8 before the update')
    check('1.1.8 is running when the update starts', 'yes', q.is_running(), q.is_running()); ex = Exists(); t = time.time(); n = install(NEW, 'new', '1.1.9'); check('1.1.9 installs over the running 1.1.8', 'running from the 1.1.9 folder', n and n.info['exe'][-28:], n, t)
    x = until(lambda: widget(n.pid), 20); check('the widget is back after the update', 'a small window bottom right', x and x['rect'], x); x and drawn(x, 'after the update'); check('one copy runs', 1, len(installed()), len(installed()) == 1)
    e = BASE / '1.1.9/AdeeboMeter.exe'; u = hkcu(UN); check('Start menu and Settings > Apps name 1.1.9', '1.1.9', (target() == str(e), u.get('DisplayVersion')), target() == str(e) and u.get('DisplayVersion') == '1.1.9')
    check('still not starting with Windows (it was off)', 'no Run entry', hkcu(RUN).get('AdeeboMeter'), not hkcu(RUN).get('AdeeboMeter'))
    time.sleep(20); b = snapshot('1.1.9'); b['mtr'] = True; l = compare(a, b); check('settings, history, pins, phone and other data after the update', 'nothing lost or changed', l or 'all kept', not l)
    note('other settings that changed', {k: (v, b['settings'].get(k)) for k, v in a['settings'].items() if b['settings'].get(k) != v and k not in MINE}); note('new settings', sorted(set(b['settings']) - set(a['settings'])))
    f = hotkey_open(n.pid); time.sleep(4); shot('up-3-new-full')
    if f: dump(f['h'], 'after-upgrade')
    old = BASE / '1.1.8/AdeeboMeter.exe'; up = time.time() - n.create_time(); time.sleep(max(0, 150 - up)); check('the old version is still there after 2 min 30 s', 'exists', old.exists(), old.exists())
    gone = until(lambda: not old.exists() or old.stat().st_size != OLD.stat().st_size, 90, .5); at = round(time.time() - n.create_time()); note('old program file gone after, seconds', at if gone else 'still there'); time.sleep(5); left = tree(BASE / '1.1.8')
    if WITH: check('about 3 minutes later the old version is gone; its exe name is a link to the new program', '1.1.9 under the old name, a note, at most the old exe set aside', left, old.exists() and sha(old) == sha(NEW) and not [z for z in left if not re.match(r'(AdeeboMeter\.exe|AdeeboMeter\.forward|old-\d+\.exe) ', z)])
    else: check('about 3 minutes later the old version is gone', 'no 1.1.8 folder', left, not (BASE / '1.1.8').exists())
    if old.exists(): note('links of the old name', subprocess.run(['fsutil', 'hardlink', 'list', str(old)], capture_output=True, text=True).stdout)
    ex.go = False; note('program files over time', ex.log); check('a whole program exists at every moment and Windows points at one', '0 gaps', f'{len(ex.bad)} gaps in {ex.n} looks {ex.bad[:4]}', not ex.bad)
    c = snapshot('1.1.9'); l = compare(a, c); check('after the clean-up: still nothing lost', 'nothing lost', l or 'all kept', not l); note('files after', tree(BASE)); cost(n, '1.1.9 after the clean-up')
    killall(); os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); time.sleep(8); l = compare(a, snapshot('1.1.9')); check('after a restart: still nothing lost', 'nothing lost', l or 'all kept', bool(q) and not l)
    if q: part(storage_header, q)
    if WITH: time.sleep(200); left = tree(BASE / '1.1.8'); check('3 minutes after the next start the old program set aside is gone too', 'no old-*.exe', left, not [z for z in left if z.startswith('old-')])
def storage_header(q):
    h = hotkey_open(q.pid)['h']; win32gui.SetForegroundWindow(h); time.sleep(2); press(h, '^Got it$', secs=2); i = press(h, r'^(My PC|Mon PC)$', ('Button',)); time.sleep(2); j = press(h, r'^(My storage|Storage|Mon stockage|Stockage)$', ('Button',)); time.sleep(4); shot('up-4-my-storage'); dump(h, 'my-storage')
    T = [z[1] for z in items(h) if re.search(r'once a (week|day)|while the PC is idle|par (semaine|jour)', z[1], re.I)]; note('My storage says', T); check('My storage says how often it looks', 'Checked once a week while the PC is idle', T or 'not in the texts Windows is given; see the picture', any('once a week' in x or 'par semaine' in x for x in T) if T else SKIP)
    win32gui.PostMessage(h, win32con.WM_CLOSE, 0, 0); time.sleep(2)
about(); wipe(); part(upgrade); finish()
