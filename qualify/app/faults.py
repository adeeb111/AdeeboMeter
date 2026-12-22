from data import *
def ready():
    """1.1.8 installed, with data, running"""
    wipe(); q = install(OLD, 'case', '1.1.8')
    if not q: raise Exception('1.1.8 did not install')
    time.sleep(2); killall(); seed(days=4); os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); until(lambda: widget(q.pid), 20); time.sleep(6); return q, snapshot()
def state(): return {'1.1.8 exe': size('1.1.8'), '1.1.9 exe': size('1.1.9'), 'part': (BASE / '1.1.9/AdeeboMeter.exe.part').exists(), '1.1.9 settings': settings_file('1.1.9').exists(), 'entry': hkcu(UN).get('DisplayVersion'), 'start menu': (target() or '')[-23:], 'running': [p.info['exe'][-23:] for p in installed()]}
def size(v):
    try: return os.stat(BASE / v / 'AdeeboMeter.exe').st_size
    except OSError: return None
def after(name, a, start=True):
    """what the person has now: does the Start menu entry give a working program with their data?"""
    s = state(); note(name + ': left behind', s); shot('fault-' + name)
    q = next(iter(installed()), None)
    if not q and start:
        try: os.startfile(LNK)
        except OSError as e: note(name + ': the Start menu entry', repr(e))
        q = until(lambda: next(iter(installed()), None), 20)
    w = q and until(lambda: q.is_running() and widget(q.pid), 25); time.sleep(5); ok = bool(q and q.is_running() and w); v = q and Path(q.info['exe']).parent.name
    check(name + ': a working program', 'started, with its widget', (v, w and w['rect']), ok); shot('fault-' + name + '-running')
    l = compare(a, {**snapshot(v), 'mtr': True}) if v else ['no program']; check(name + ': settings and history', 'all kept', l or 'all kept', not l)
    b = snapshot('1.1.8') if settings_file('1.1.8').exists() else None; note(name + ': data beside 1.1.8', b and (compare(a, b) or 'whole'))
def again(name, a):
    killold = [p.kill() for p in procs() if 'Downloads' in (p.info['exe'] or '')]; time.sleep(1); n = install(NEW, name + '-again', '1.1.9'); time.sleep(3); l = compare(a, {**snapshot('1.1.9'), 'mtr': True}) if n else ['did not install']
    check(name + ': running the setup again finishes it', '1.1.9 runs, all kept', l or 'all kept', bool(n) and not l and sha(BASE / '1.1.9/AdeeboMeter.exe') == sha(NEW))
E9 = lambda: size('1.1.9') is not None
POINTS = {'at-once': lambda q: True, 'old-has-quit': lambda q: not q.is_running(), 'half-copy': lambda q: (BASE / '1.1.9/AdeeboMeter.exe.part').exists() or E9(), 'program-there': lambda q: E9(),
          'settings-there': lambda q: settings_file('1.1.9').exists(), 'entries-written': lambda q: hkcu(UN).get('DisplayVersion') == '1.1.9', 'new-just-started': lambda q: any('1.1.9' in p.info['exe'] for p in installed())}
def kill_at(name):
    q, a = ready(); p, w = start_setup(NEW); time.sleep(.6); hit = POINTS[name]; t = time.time(); press_main(w)
    while time.time() - t < 40 and not hit(q): pass
    ms = round((time.time() - t) * 1000); p.kill()
    if name == 'new-just-started': [z.kill() for z in installed()]
    p.wait(10); time.sleep(1); note(name + ': killed after ms', ms); after('killed-' + name, a); again('killed-' + name, a)
def hold(f):
    import win32file
    return win32file.CreateFile(str(f), win32con.GENERIC_READ, 0, None, win32con.OPEN_EXISTING, 0, None)
def locked():
    """another program holds the settings before Install is pressed: the setup must say so and leave 1.1.8 alone"""
    q, a = ready(); h = hold(settings_file('1.1.8')); seen = []
    try:
        p, w = start_setup(NEW); shot('locked-offer'); time.sleep(.6); press_main(w); t = time.time()
        while time.time() - t < 15: seen.append(q.is_running()); time.sleep(.05)
        shot('locked-result'); s = state(); note('locked: with the lock still on', s)
        check('locked settings file: 1.1.8 is never stopped', 'the same process all the time', f'{seen.count(False)} of {len(seen)} looks without it', all(seen))
        check('locked settings file: Windows still points at 1.1.8', '1.1.8', (s['entry'], s['start menu']), s['entry'] == '1.1.8' and '1.1.8' in s['start menu'])
        b = snap_held(h, '1.1.8', a); check('locked settings file: history untouched while it is held', 'all kept', b or 'all kept', not b)
    finally: h.Close()
    p.kill(); after('locked-settings', a); again('locked-settings', a)
def snap_held(h, v, a):
    """history and files only: the settings file can't be read while it is held"""
    n = {'settings': a['settings'], 'history': {f.name.split('.')[0]: lines(f) for f in (DATA / 'history').glob('20*')}, 'files': {n: phones() if n == 'phones.txt' else lines(DATA / n) for n in KEEP}, 'mtr': True}; return compare(a, n)
def late(secs, name):
    """the lock is taken at the moment 1.1.8 has quit, and held for a while"""
    q, a = ready(); p, w = start_setup(NEW); time.sleep(.6); press_main(w); h, t = None, time.time()
    while time.time() - t < 20 and not h:
        if not q.is_running():
            try: h = hold(settings_file('1.1.8'))
            except Exception: pass
    note(name + ': lock taken', (bool(h), round((time.time() - t) * 1000), state()))
    if not h: check(name, 'the lock could be taken after 1.1.8 quit', 'no', SKIP); p.kill(); return
    t = time.time(); first = None
    while time.time() - t < secs:
        if first is None and installed(): first = (round(time.time() - t, 1), installed()[0].info['exe'][-23:])
        time.sleep(.1)
    shot(name + '-while-held'); s = state(); note(name + ': while held', s); b = snap_held(h, '1.1.8', a); h.Close(); note(name + ': something started while held', first)
    check(name + ': no 1.1.8 started while its settings are held', 'none', first, not first or '1.1.8' not in first[1]); check(name + ': history untouched while held', 'all kept', b or 'all kept', not b)
    time.sleep(12); shot(name + '-released'); note(name + ': 12 s after release', state()); p.kill(); after(name, a); again(name, a)
def lateshort(): late(8, 'late-lock-8s')
def latelong(): late(40, 'late-lock-40s')
LONG = {**MINE, 'histdays': '90', 'keepprog': '12', 'flowkeep': '365'}   # what the person chose; the defaults are shorter
def extra():
    """old made-up files of the other kinds the program keeps for a time, named as it names them itself"""
    t = dt.datetime.now(); m = (t - dt.timedelta(days=270)).strftime('%Y-%m'); r = (t - dt.timedelta(days=200)).strftime('%Y-%m-%d_101010')
    for n in (f'ledger/apps-{m}.csv', f'ledger/sessions-{m}.csv', f'ledger/events-{m}.csv', f'flow-output/made-up-flow/{r}/result.txt'):
        f = DATA / n; f.parent.mkdir(parents=True, exist_ok=True); f.write_text('made-up line\r\n', newline='')
def extras(): return sorted(str(f.relative_to(DATA)) for d in ('ledger', 'flow-output') for f in (DATA / d).rglob('*') if f.is_file() and 'made-up' in f.read_text(errors='replace'))
def control(v, lock=True, bak='stale'):
    """no setup at all: the program is started for 70 s, with or without another program holding its settings file; then once more"""
    n = f'{v} started for 70 s, settings file ' + ('held by another program' if lock else 'free') + {'stale': ', its .bak older than the settings (made so by the examiner)', 'none': ', no .bak', 'own': ', .bak written by its own saves'}[bak]; wipe(); q = install(OLD if v == '1.1.8' else NEW, 'control-' + v, v); time.sleep(2); killall(); seed(v, days=45, mine=LONG); own_bak(v, bak); extra(); a = snapshot(v); xs = extras(); h = None
    if lock:
        import win32file
        h = win32file.CreateFile(str(settings_file(v)), win32con.GENERIC_READ, 0, None, win32con.OPEN_EXISTING, 0, None)
    try:
        os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); w = q and until(lambda: widget(q.pid), 30); time.sleep(5); shot(f'control-{v}-{lock}-{bak}'); check(n + ': the widget appears', 'yes', (w and w['rect'], q and q.is_running(), [(x['title'], x['rect']) for x in windows(q.pid)] if q else None), w); time.sleep(65); shot(f'control-{v}-{lock}-later')
    finally:
        if h: h.Close()
    b = snapshot(v); l = compare(a, b); check(n + ': nothing lost', 'all kept', (f'{len(l)} lost', l[:4]) if l else 'all kept', not l); x = [f for f in xs if f not in extras()]; check(n + ': records and recordings kept', len(xs), x[:6] or 'all kept', not x); logs(f'control-{lock}-{bak}'); killall(); os.startfile(LNK); time.sleep(12); l = compare(a, snapshot(v)); check(n + ', then started again: nothing lost', 'all kept', (f'{len(l)} lost', l[:4]) if l else 'all kept', not l)
def own_bak(v, how):
    b = Path(str(settings_file(v)) + '.bak')
    if how == 'none': b.unlink(missing_ok=True)
    if how == 'own':   # a person presses the theme switch twice and exits: the program saves its settings itself, more than once
        os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); time.sleep(6); h = hotkey_open(q.pid)['h']; time.sleep(3)
        for _ in range(2):
            i = until(lambda: find(full(q.pid)['h'], '^(Night theme|Thème nuit|Th.me de nuit|.*nuit)', ('CheckBox',)), 5) or next((z for z in items(full(q.pid)['h'], ('CheckBox',)) if z[2][1] < 80), None); i and click((i[2][0] + i[2][2]) / 2, (i[2][1] + i[2][3]) / 2); time.sleep(4)
        shot(f'own-bak-{v}'); killall()
    note(f'{v} {how}: histdays in the settings and in the .bak', (read(settings_file(v)).get('histdays'), read(b).get('histdays') if b.exists() else 'no .bak'))
def control8none(): control('1.1.8', True, 'none')
def control8own(): control('1.1.8', True, 'own')
def control9none(): control('1.1.9', True, 'none')
def control9own(): control('1.1.9', True, 'own')
def control8(): control('1.1.8')
def control9(): control('1.1.9')
def control8free(): control('1.1.8', False)
def control9free(): control('1.1.9', False)
def deleted():
    q, a = ready(); p, w = start_setup(NEW); time.sleep(.6); f = BASE / '1.1.9/AdeeboMeter.exe'; press_main(w); t = time.time(); n = 0
    while time.time() - t < 20 and not n:
        try: os.remove(f); n = 1
        except OSError: pass
    note('deleted: the new exe was removed', bool(n)); time.sleep(12); shot('deleted-result'); s = state(); note('deleted: 12 s later', s)
    check('new exe deleted right after the copy: the earlier version is running again, by itself', '1.1.8 running', s['running'], any('1.1.8' in z for z in s['running']))
    check('new exe deleted: Windows still points at 1.1.8', '1.1.8', (s['entry'], s['start menu']), s['entry'] == '1.1.8' and '1.1.8' in s['start menu']); p.kill(); after('new-exe-deleted', a); again('new-exe-deleted', a)
def disk():
    """the install folder on a small disk of its own, filled up"""
    wipe(); BASE.mkdir(parents=True); v = Path('small.vhd').absolute(); s = Path('disk.txt'); s.write_text(f'create vdisk file="{v}" maximum=64 type=fixed\nselect vdisk file="{v}"\nattach vdisk\ncreate partition primary\nformat fs=ntfs quick\nassign mount="{BASE}"\n')
    r = subprocess.run(['diskpart', '/s', str(s)], capture_output=True, text=True); note('diskpart', r.stdout[-700:]); free = shutil.disk_usage(BASE).free
    if free > 200 << 20: check('full disk', 'a small disk at the install folder', r.stdout[-300:], SKIP); return
    subprocess.run(['icacls', str(BASE), '/grant', f"{os.environ['USERNAME']}:(OI)(CI)F"], capture_output=True)
    q = install(OLD, 'disk', '1.1.8')
    if not q: check('full disk', '1.1.8 on the small disk', 'it did not install there', SKIP); return
    time.sleep(2); killall(); seed(days=4); os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); time.sleep(8); a = snapshot()
    for left, name in ((3 << 20, 'disk-full-3MB-left'), (0, 'disk-full-0-left')):
        fill = BASE / 'filler.bin'; fill.unlink(missing_ok=True); n = shutil.disk_usage(BASE).free - left
        fd = os.open(fill, os.O_CREAT | os.O_WRONLY | os.O_BINARY)
        try:
            for _ in range(n >> 16): os.write(fd, b'\0' * 65536)
            while not left: os.write(fd, b'\0' * 512)
        except OSError: pass
        finally: os.close(fd)
        note(name + ': free bytes', shutil.disk_usage(BASE).free); p, w = start_setup(NEW); time.sleep(.6); press_main(w); time.sleep(14); shot(name + '-result'); s = state(); note(name + ': 14 s later', s)
        check(name + ': the earlier version runs', '1.1.8 running', s['running'], any('1.1.8' in z for z in s['running'])); check(name + ': no half program', 'none, or whole', s['1.1.9 exe'], s['1.1.9 exe'] in (None, NEW.stat().st_size)); p.kill(); after(name, a)
    fill.unlink(); again('disk-full', a)
about()
for c in sys.argv[1:]:
    if c in POINTS: part(kill_at, c)
    else: part(globals()[c])
finish()
