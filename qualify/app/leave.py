from data import *
def entry(): return hkcu(UN).get('UninstallString')
def remove(yes=True):
    u = entry(); p = psutil.Popen(u); w = until(lambda: next((x for x in windows(p.pid) if 300 < x['w'] < 1000 and x['hgt'] > 300), None), 20); time.sleep(.8); shot('leave-ask' + ('' if yes else '-keep'))
    if not w: check('the uninstall window opens', 'a window', windows(p.pid), False); return
    press_main(w, (400 - 104 + 23) / 400 if yes else (400 - 52 + 16) / 400); time.sleep(8 if yes else 3); shot('leave-result' + ('' if yes else '-keep')); return p, w
def leave():
    subprocess.run(['reg', 'add', 'HKCU\\' + RUN, '/f'], capture_output=True)
    q = install(NEW, 'leave', '1.1.9'); check('1.1.9 installs', 'running', q and 'yes', q); time.sleep(3); killall(); seed('1.1.9', mine={**MINE, 'autostart': '1'}); (HOME / 'Documents/AdeeboMeter').mkdir(parents=True, exist_ok=True); (HOME / 'Documents/AdeeboMeter/my-report.txt').write_text('mine')
    os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); time.sleep(20); a = snapshot('1.1.9'); check('Settings > Apps has a way to remove it', '--uninstall', entry(), '--uninstall' in (entry() or '')); note('before', tree(DATA))
    check('before removing: it starts with Windows', 'a Run entry', hkcu(RUN).get('AdeeboMeter'), hkcu(RUN).get('AdeeboMeter'))
    remove(False); check('Keep it: nothing is removed', 'still installed and running', (bool(entry()), len(installed())), entry() and installed() and not compare(a, snapshot('1.1.9')))
    r = remove(); p, w = r; shot('leave-removed'); press_main(w, (400 - 86 + 23) / 400); until(lambda: not p.is_running(), 15); until(lambda: not BASE.exists(), 30)
    check('removed: program files', 'gone', tree(BASE), not BASE.exists()); check('removed: nothing runs', 0, [x.info['exe'] for x in procs()], not procs()); check('removed: Start menu, Settings > Apps, Run', 'gone', (LNK.exists(), hkcu(UN), hkcu(RUN).get('AdeeboMeter')), not LNK.exists() and not hkcu(UN) and not hkcu(RUN).get('AdeeboMeter'))
    check('removed: the .adeebo file type', 'gone', (hkcu(r'Software\Classes\.adeebo'), hkcu(r'Software\Classes\AdeeboMeter.locked')), not hkcu(r'Software\Classes\.adeebo') and not hkcu(r'Software\Classes\AdeeboMeter.locked'))
    d = tree(DATA); note('left in the data folder', d); bad = [x for x in d if not re.match(r'(keys-ec\.txt|recipients|certs|points\.txt|lines)', x)]; check('removed: settings and history are gone, only the kept files the privacy page names stay', 'keys, recipients, certs, points, lines', bad or d, not bad)
    note('left in TEMP', [f.name for f in Path(os.environ['TEMP']).glob('Adeebo*')]); check('Documents\\AdeeboMeter is not touched', 'my-report.txt there', '', (HOME / 'Documents/AdeeboMeter/my-report.txt').exists())
    left = subprocess.run(['reg', 'query', 'HKCU\\Software', '/f', 'AdeeboMeter', '/s'], capture_output=True, text=True).stdout; note('registry entries that still name it', left[-3000:]); shot('leave-desktop')
    q = install(NEW, 'back', '1.1.9'); x = q and until(lambda: widget(q.pid), 20); check('installing again after removing', 'running with a widget', x and x['rect'], x); s = read(settings_file('1.1.9')); note('settings after installing again', {k: s.get(k) for k in MINE}); check('installing again starts fresh', 'English, no pins, set-up questions open', (s.get('lang'), s['pin'], s.get('setupdone')), s.get('lang') != 'fr' and not s['pin'])
    check('points and own lines stayed', 'both', '', lines(DATA / 'points.txt') and (DATA / 'lines/my-lines.txt').exists()); f = hotkey_open(q.pid); time.sleep(4); shot('back-full')
about(); wipe(); part(leave); finish()
