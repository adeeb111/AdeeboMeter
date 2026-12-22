from ui import *
def fresh():
    had = not subprocess.run(['reg', 'query', 'HKCU\\' + RUN], capture_output=True).returncode; t = time.time(); p, w = start_setup(NEW); check('the setup window opens', 'a window within 25 s', w and (w['title'], w['w'], w['hgt']), w, t)
    time.sleep(1); shot('fresh-1-setup'); dump(w['h'], 'setup'); n = [i for i in items(w['h']) if i[0] in ('Button', 'CheckBox', 'Text')]
    check('the setup window names its buttons to a screen reader', 'Install, Start with Windows, Just run it from here', [i[:2] for i in n], len(n) >= 2)
    check('nothing is installed before Install is pressed', 'no files, no entries', (tree(BASE), hkcu(UN), LNK.exists()), not tree(BASE) and not hkcu(UN) and not LNK.exists())
    t = time.time(); press_main(w); q = until(lambda: next(iter(installed()), None), 60, .02); check('Install: the installed program starts by itself', 'running within 60 s', q and q.info['exe'].replace(str(LOCAL), '%LOCALAPPDATA%'), q, t)
    if not q: time.sleep(3); shot('fresh-2-failed'); return
    x = until(lambda: widget(q.pid), 40, .02); note('start to widget, seconds', round(time.time() - q.create_time(), 2)); check('first start: the corner widget appears', 'a small window bottom right', x and x['rect'] or windows(q.pid), x, t)
    time.sleep(4); shot('fresh-2-done'); press_main(w, 477 / 540); check('Done closes the setup', 'setup ends', '', until(lambda: not p.is_running(), 10)); time.sleep(3); shot('fresh-3-after-done')
    note('files installed', tree(BASE)); note('data files', tree(DATA)); u = hkcu(UN); note('uninstall entry', {k: str(v).replace(str(LOCAL), '%LOCALAPPDATA%') for k, v in u.items()})
    v = '1.1.9'; e = BASE / v / 'AdeeboMeter.exe'
    check('the installed file is the downloaded one', sha(NEW), e.exists() and sha(e), e.exists() and sha(e) == sha(NEW)); check('the installed file has no download mark', 'no Zone.Identifier', '', not os.path.exists(str(e) + ':Zone.Identifier'))
    check('Start menu entry', e, target(), target() and target().lower() == str(e).lower()); check('Settings > Apps entry', v, u.get('DisplayVersion'), u.get('DisplayVersion') == v and u.get('DisplayName') == 'AdeeboMeter' and u.get('InstallLocation', '').lower() == str(e.parent).lower())
    r = until(lambda: hkcu(RUN).get('AdeeboMeter'), 15); note('the Run key was there before', had)
    check('starts with Windows (the switch was on)', e, r, r and str(e).lower() in r.lower())
    if not r:   # the same again on an account whose Run key exists
        killall(); subprocess.run(['reg', 'add', 'HKCU\\' + RUN, '/f'], capture_output=True); os.startfile(LNK); r = until(lambda: hkcu(RUN).get('AdeeboMeter'), 20); check('starts with Windows, on an account whose Run key exists', e, r, r and str(e).lower() in r.lower()); q = until(lambda: next(iter(installed()), None), 20); time.sleep(20)
    hk = reg(winreg.HKEY_LOCAL_MACHINE, UN); check('nothing for all users', 'no HKLM entry, nothing in Program Files', hk, not hk and not list(Path(os.environ['ProgramFiles']).glob('Adeebo*')))
    cost(q, 'widget only, just started'); time.sleep(30); cost(q, 'widget only, 30 s later'); shot('fresh-4-widget'); drawn(widget(q.pid), 'fresh')
    t = time.time(); f = hotkey_open(q.pid); check('Ctrl+Alt+A opens the full window', 'a window within 15 s', f and f['rect'], f, t); time.sleep(4); shot('fresh-5-full')
    if f: dump(f['h'], 'first-full'); note('names in the window', [i[:2] for i in items(f['h'])][:120]); cost(q, 'full window, first time')
    try:
        tb = [(c.element_info.control_type, c.element_info.name) for b in Desktop(backend='uia').windows(class_name='Shell_TrayWnd') for c in b.descendants()]; note('taskbar', tb)
    except Exception as e2: note('taskbar', repr(e2))
    note('all windows', [(x['title'], x['cls'], x['rect']) for x in windows(q.pid)])
about(); wipe(); part(fresh); finish()
