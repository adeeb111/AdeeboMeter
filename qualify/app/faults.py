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
def locked():
    q, a = ready(); import win32file
    h = win32file.CreateFile(str(settings_file('1.1.8')), win32con.GENERIC_READ, 0, None, win32con.OPEN_EXISTING, 0, None)
    try:
        p, w = start_setup(NEW); shot('locked-offer'); time.sleep(.6); press_main(w); time.sleep(15); shot('locked-result'); s = state(); note('locked: with the lock still on', s)
        check('locked settings file: the earlier version is running again, by itself', '1.1.8 running', s['running'], any('1.1.8' in z for z in s['running']))
        check('locked settings file: Windows still points at 1.1.8', '1.1.8', (s['entry'], s['start menu']), s['entry'] == '1.1.8' and '1.1.8' in s['start menu'])
    finally: h.Close()
    p.kill(); after('locked-settings', a); again('locked-settings', a)
def control(v, lock=True):
    """no setup at all: the program is started for 70 s, with or without another program holding its settings file; then once more"""
    n = f'{v} started for 70 s, settings file ' + ('held by another program' if lock else 'free'); wipe(); q = install(OLD if v == '1.1.8' else NEW, 'control-' + v, v); time.sleep(2); killall(); seed(v, days=45); a = snapshot(v); h = None
    if lock:
        import win32file
        h = win32file.CreateFile(str(settings_file(v)), win32con.GENERIC_READ, 0, None, win32con.OPEN_EXISTING, 0, None)
    try:
        os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); w = q and until(lambda: widget(q.pid), 30); time.sleep(5); shot(f'control-{v}-{lock}'); check(n + ': the widget appears', 'yes', (w and w['rect'], q and q.is_running(), [(x['title'], x['rect']) for x in windows(q.pid)] if q else None), w); time.sleep(65); shot(f'control-{v}-{lock}-later')
    finally:
        if h: h.Close()
    b = snapshot(v); l = compare(a, b); check(n + ': nothing lost', 'all kept', (f'{len(l)} lost', l[:4]) if l else 'all kept', not l); logs(f'control-{lock}'); killall(); os.startfile(LNK); time.sleep(12); l = compare(a, snapshot(v)); check(n + ', then started again: nothing lost', 'all kept', (f'{len(l)} lost', l[:4]) if l else 'all kept', not l)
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
