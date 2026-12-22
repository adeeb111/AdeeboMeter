from data import *
def one(): return until(lambda: next(iter(installed()), None), 20)
def switches(h): return {i[1]: i[3].get_toggle_state() for i in items(h, ('CheckBox',)) if i[1]}
def change():
    q = install(NEW, 'set', '1.1.9'); time.sleep(3); clear(); h = (full(q.pid) or hotkey_open(q.pid))['h']; win32gui.SetForegroundWindow(h); skip_questions(h)
    press(h, '^Night theme'); time.sleep(3); h = full(q.pid)['h']; press(h, '^Settings$'); time.sleep(3); shot('settings-page'); dump(h, 'settings'); press(h, '^Got it$'); was = read(settings_file('1.1.9'))
    for cat in ('General', 'Widget', 'Alerts', 'History & data'):
        i = min((z for z in items(h, ('Button',)) if z[1] == cat), key=lambda z: z[2][0]); click(i[2][0] + 40, i[2][1] + 18); time.sleep(1.5); dump(h, 'settings-' + cat); shot('settings-' + cat, 'jpg'); rows = {}
        for z in items(h, ('Button', 'CheckBox', 'RadioButton')):
            if z[2][0] > 700 and 260 < z[2][1] < 960 and z[2][3] - z[2][1] < 60: rows.setdefault(z[2][1] // 12, []).append(z)
        rows = [v for _, v in sorted(rows.items()) if len(v) > 1 and not any(z[1] in ('English', 'Everything', 'Streamer + Trader') for z in v)]; note('choices in ' + cat, [[z[1] for z in v] for v in rows][:12])
        for v in rows[1:4]: z = v[-1]; click((z[2][0] + z[2][2]) / 2, (z[2][1] + z[2][3]) / 2); time.sleep(1); h = full(q.pid)['h']
        if cat == 'Widget': z = next((z for z in items(h, ('Button', 'RadioButton')) if z[1].startswith('Speed only')), None); click(*((z[2][0] + 60, z[2][1] + 15) if z else (560, 408))); time.sleep(1.5)
        shot('settings-' + cat + '-changed', 'jpg')
    now = read(settings_file('1.1.9')); d = {k: (was.get(k), v) for k, v in now.items() if was.get(k) != v}; note('changed through Settings', d); check('choices clicked in Settings are saved', 'history 180 days, records and programs 12 months, three alerts no longer major, another corner widget', d, now.get('histdays') == '180' and now.get('keepprog') == '12' and now.get('keeprec') == '12' and len(now.get('majoroff', '').split(',')) == 3 and [k for k in d if k not in ('histdays', 'keepprog', 'keeprec', 'majoroff', 'seentip', 'searches')])
    press(h, '^Language', ('SplitButton',)); time.sleep(1); shot('language-list'); click(996 + 163, 270); time.sleep(4); h = full(q.pid)['h']; time.sleep(1); a = read(settings_file('1.1.9')); check('language and theme are saved', 'fr, dark', (a.get('lang'), a.get('theme')), a.get('lang') == 'fr' and a.get('theme') == 'dark')
    win32gui.PostMessage(h, win32con.WM_CLOSE, 0, 0); time.sleep(2); check('full window closed: still running, widget there', 'yes', (q.is_running(), widget(q.pid)), q.is_running() and widget(q.pid)); f = DATA / 'history' / (time.strftime('%Y-%m-%d') + '.csv'); n = len(lines(f) or []); time.sleep(130); m = len(lines(f) or []); check('monitoring goes on with the window closed', '2 more minutes in the history file', (n, m), m >= n + 2); cost(q, 'widget only after use')
    for k in range(3): os.startfile(LNK); time.sleep(2.5)
    p = installed(); check('starting it again three times: one copy', 1, len(p), len(p) == 1 and p[0].pid == q.pid); check('starting it again opens the window', 'open', full(q.pid), full(q.pid)); shot('second-start')
    win32gui.PostMessage(full(q.pid)['h'], win32con.WM_CLOSE, 0, 0); time.sleep(1); ok = tray(button='right'); shot('tray-menu-fr'); c = choose(q.pid, 0, '^(Quitter|Fermer|Exit)') if ok else None; gone = until(lambda: not q.is_running(), 15); check('Exit in the tray menu ends it', 'no process', (c, gone), gone)
    if not gone: killall()
    time.sleep(1); os.startfile(LNK); q = one(); time.sleep(5); h = hotkey_open(q.pid)['h']; time.sleep(3); shot('after-restart'); b = read(settings_file('1.1.9')); d = {k: (v, b.get(k)) for k, v in a.items() if b.get(k) != v}; note('settings that differ after the restart', d); check('settings after a restart', 'the same', d or 'the same', not [k for k in d if k not in ('seentip', 'searches')])
    check('the window speaks French after the restart', 'Accueil', [i[1] for i in items(h, ('Button',))][:12], find(h, '^Accueil$'))
def palette(h, text):
    win32gui.SetForegroundWindow(h); send_keys('^k'); time.sleep(1); send_keys(text, with_spaces=True); time.sleep(1.5); shot('palette-' + text); send_keys('{ENTER}'); time.sleep(3)
def report():
    wipe(); q = install(NEW, 'rep', '1.1.9'); time.sleep(3); killall(); seed('1.1.9', mine={**MINE, 'lang': 'en', 'theme': 'light', 'mcp': '0', 'zoom': '100'}); os.startfile(LNK); q = one(); time.sleep(10); h = hotkey_open(q.pid)['h']; time.sleep(3); palette(h, 'Report for my provider'); shot('report-tool'); dump(h, 'report-tool')
    docs = HOME / 'Documents'; had = set(DATA.rglob('*.html')) | set(docs.rglob('*.html')); b = find(h, '^Run$', ('Button',)); note('the Run button', b and b[:3]); e = next(i for i in items(h, ('Edit',)) if i[1] == 'How long'); click(e[2][0] + 20, e[2][1] + 8); send_keys('1'); press(h, '^Run$', ('Button',)); t = time.time(); f = until(lambda: (set(DATA.rglob('*.html')) | set(docs.rglob('*.html'))) - had, 420, 1); note('seconds to make the report', round(time.time() - t)); time.sleep(3); shot('report-result'); dump(h, 'report-result'); f = f and sorted(f)[0]
    check('a report for the provider is made from the window', 'an HTML file', f and f.name, f)
    if f:
        t = f.read_text(encoding='utf-8', errors='replace'); shutil.copy(f, OUT / 'report-made.html'); from html.parser import HTMLParser; HTMLParser().feed(t); check('the report is a whole page with the made-up outages in it', '<html ... </html>, and the outage data', (len(t), t.strip()[-8:]), '<html' in t.lower() and t.strip().lower().endswith('</html>') and re.search(r'14:0|14:1|outage', t, re.I) and 'NaN' not in t and '\ufffd' not in t)
    secret = HOME / 'Documents/plain-note.txt'; secret.write_text('A made-up note 4711'); palette(h, 'Encrypt a file'); shot('lock-tool'); dump(h, 'lock-tool'); e = [i for i in items(h, ('Edit',)) if i[2][0] > 230 and i[2][1] > 150]; note('fields', [i[1:3] for i in e])
    if e:
        l, t, r, b2 = e[0][2]; click((l + r) / 2, (t + b2) / 2); send_keys('^a' + str(secret).replace('(', '{(}').replace(')', '{)}'), with_spaces=True); time.sleep(.5); shot('lock-filled'); press(h, '^Run$', ('Button',))
    k = until(lambda: list(secret.parent.glob('*.adeebo')), 60, 1); time.sleep(2); shot('lock-result'); dump(h, 'lock-result'); check('a locked .adeebo file is made from the window', 'a file', k and k[0].name, k)
    if k:
        check('the locked file does not show its text', 'not readable', '', b'4711' not in k[0].read_bytes()); win32gui.PostMessage(h, win32con.WM_CLOSE, 0, 0); time.sleep(2)
        for n, stop in (('while it runs', False), ('when it is closed', True)):
            if stop: killall()
            os.startfile(k[0]); time.sleep(4); q = one();   # a second start hands over and ends: the one that stays is looked at
            f = until(lambda: full(q.pid), 25); time.sleep(4); shot('open-locked-' + n); g = f and [(i[1], i[3].get_value()) for i in items(f['h'], ('Edit',))]; check('a double-click on the .adeebo file opens it, ' + n, 'the Open page with its path', g, g and any(k[0].name in str(v) for _, v in g)); f and win32gui.PostMessage(f['h'], win32con.WM_CLOSE, 0, 0); time.sleep(2)
about(); wipe(); part({'change': change, 'report': report}[sys.argv[1]]); finish()
