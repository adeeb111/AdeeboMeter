from ui import *
from collections import Counter
MODE = sys.argv[1]; bad, worst = [], []
def blank(im, box):
    c = im.crop(box).resize((400, 220)).convert('RGB'); n = Counter(c.getdata()); return n.most_common(1)[0][1] / 88000, len(n)
def seen(q, h, fz, name):
    """one page: alive, answered, not empty, with its picture"""
    time.sleep(1.8); im = shot(f'{MODE}-{name}', 'jpg'); w = fz.take(); l, t, r, b = win32gui.GetWindowRect(h); l, t = max(l, 0), max(t, 0)
    share, colours = blank(im, (min(l + 230, r - 50), t + 215, r - 15, b - 45)); worst.append((w, name)); alive = q.is_running()
    ok = alive and w < 5000 and share < .995; cost(q, f'{MODE} {name}')
    if not ok: bad.append(name)
    check(f'page {name} ({MODE})', 'alive, answers within 5 s, not empty', f'alive {alive}, longest wait {w} ms, one colour {share:.1%}, {colours} colours', ok)
def nav(h): return [i for i in items(h, ('Button',)) if i[2][2] <= win32gui.GetWindowRect(h)[0] + 240 and i[1]]
TABS = {'Storage', 'Doctor', 'Running', 'Cable', 'Wi-Fi', 'Live', 'Today', "What's wrong?", 'Internet traffic', "Where's the break?", 'World outages', 'Check a destination', 'Network story', 'PC Care', 'My storage', 'Health', 'GPU', 'Hardware', 'Network Doctor', "What's running", 'Your cable', 'Your Wi-Fi', 'Live capture',
        'All apps', 'Passport', 'Start-up', 'Overview', 'Connections', 'Privacy', 'Checkup', 'World', 'Toolbox', 'My checks', "What's happened", 'Replay', 'Topics', 'Inside Windows', 'My teams', 'Live scores', 'Fixtures', 'Headlines', 'Stream check', 'World markets', 'Currencies', 'Commodities', 'Line check', 'Casual investor', 'Terminal', 'Flow', 'Now', 'History', 'Agents', 'Activity', 'Cost', 'Can I run more?', 'Can I run', 'More?'}
def subs(h):
    l, t, _, _ = win32gui.GetWindowRect(h); l, t = max(l, 0), max(t, 0); return [i for i in items(h, ('Button',)) if i[2][0] > l + 214 and t + 120 < i[2][1] < t + 270 and re.sub(r'[\s\d]+$', '', i[1]) in TABS]
def tour(q, h, deep=True):
    fz = Freeze(h); names = [i[1] for i in nav(h)]; note('side bar', names)
    for n in names[:-1]:
        i = next((z for z in nav(h) if z[1] == n), None)
        if not i: check(f'page {n} ({MODE})', 'in the side bar', 'gone', False); continue
        click((i[2][0] + i[2][2]) / 2, (i[2][1] + i[2][3]) / 2); seen(q, h, fz, n); s = [z[1] for z in subs(h)]
        if n == 'Home': dump(h, MODE + '-home')
        for m in (s[1:] if deep else []):
            j = next((z for z in subs(h) if z[1] == m), None)
            if j: click((j[2][0] + j[2][2]) / 2, (j[2][1] + j[2][3]) / 2); seen(q, h, fz, f'{n} - {m}')
        if deep:
            l, t, r, b = win32gui.GetWindowRect(h); mouse.scroll(coords=((l + r) // 2, (t + b) // 2 + 60), wheel_dist=-12); time.sleep(1); shot(f'{MODE}-{n}-scrolled', 'jpg')
    fz.go = False; note('longest waits, ms', sorted(worst, reverse=True)[:8]); check(f'every page ({MODE})', 'none bad', bad or f'{len(worst)} pages', worst and not bad)
def blind():
    """the same tour with nothing reading the window: clicks at places learnt from another instance; only Windows' own process numbers and pictures"""
    global click, bad
    from PIL import ImageChops
    q = install(NEW, 'tour', '1.1.9'); time.sleep(3); h = (full(q.pid) or hotkey_open(q.pid))['h']; clear(); win32gui.SetForegroundWindow(h); skip_questions(h); press(h, '^View', ('SplitButton', 'Button')); time.sleep(1); check('View > Everything can be chosen', 'Everything', '', choose(q.pid, h, '^Everything')); time.sleep(3); press(h, '^Got it$'); time.sleep(2)
    def again():
        for x in (full(q.pid),) if full(q.pid) else (): win32gui.PostMessage(x['h'], win32con.WM_CLOSE, 0, 0)
        time.sleep(3); killall(); time.sleep(2); os.startfile(LNK); p = until(lambda: next(iter(installed()), None), 20); time.sleep(8); return p
    q = again(); h = hotkey_open(q.pid)['h']; time.sleep(5); press(h, '^Got it$'); steps, real, shots = [], click, {}
    def click(x, y, button='left'): steps.append(('click', x, y)); real(x, y, button)
    def look(q, h, fz, name): time.sleep(1.8); shots[name] = shot('learnt-' + name, 'jpg'); steps.append(('seen', name)); worst.append((0, name)); cost(q, 'read by UI Automation: ' + name)
    wheel = mouse.scroll
    def roll(coords, wheel_dist): steps.append(('wheel', coords, wheel_dist)); wheel(coords=coords, wheel_dist=wheel_dist)
    keep = globals()['seen']; globals()['seen'] = look; mouse.scroll = roll; tour(q, h); globals()['seen'] = keep; mouse.scroll = wheel; click = real; note('steps learnt', len(steps))
    q = again(); cost(q, 'not read: widget only'); hotkey_open(q.pid); h = full(q.pid)['h']; time.sleep(5); names = []; off = []
    for s in steps:
        if s[0] == 'click': real(s[1], s[2])
        elif s[0] == 'wheel': wheel(coords=s[1], wheel_dist=s[2]); time.sleep(1)
        else:
            time.sleep(1.8); im = shot('blind-' + s[1], 'jpg'); cost(q, 'not read: ' + s[1]); names.append(s[1]); d = ImageChops.difference(im.crop((0, 40, 1880, 205)).convert('L'), shots[s[1]].crop((0, 40, 1880, 205)).convert('L')).point(lambda v: 255 if v > 60 else 0); b = ImageChops.difference(im.crop((0, 40, 214, 720)).convert('L'), shots[s[1]].crop((0, 40, 214, 720)).convert('L')).point(lambda v: 255 if v > 60 else 0); k = [round(100 * sum(1 for v in z.getdata() if v) / (z.width * z.height), 1) for z in (d, b)]
            if k[1] > 2 or k[0] > 6: off.append((s[1], k))
    c = facts['cost']; g = lambda w: max((v['private_mb'], k) for k, v in c.items() if k.startswith(w)); a, b = g('not read:'), g('read by'); note('pages whose side bar or tabs look different from the learnt ones', off)
    check('the measured tour reached the same pages', 'side bar and tabs as in the learnt tour', off or f'{len(names)} pages', names and len(off) <= 2); check('memory of a tour that nothing reads', '< 99 MB private', {'not read': a, 'read by UI Automation': b}, a[0] < 99)
    win32gui.PostMessage(h, win32con.WM_CLOSE, 0, 0)
    if MODE == 'long': import longrun; return longrun.watch(q, 150)
    for k in range(1, 31): time.sleep(60); cost(q, f'not read: {k} min after closing')
    m = [c[f'not read: {k} min after closing']['private_mb'] for k in range(1, 31)]; note('private MB each minute after closing', m); check('memory after closing fills up and does not keep growing', 'the last 10 minutes on average less than 2 MB over the 10 before', (round(sum(m[10:20]) / 10, 1), round(sum(m[20:]) / 10, 1)), sum(m[20:]) / 10 - sum(m[10:20]) / 10 < 2)
    z = c['not read: 5 min after closing']; check('memory 5 minutes after closing, nothing reading', '< 99 MB private', z, z['private_mb'] < 99)
def go():
    if MODE in ('blind', 'long'): return blind()
    q = install(NEW, 'tour', '1.1.9'); time.sleep(3); h = (full(q.pid) or hotkey_open(q.pid))['h']; clear(); win32gui.SetForegroundWindow(h); skip_questions(h)
    press(h, '^View', ('SplitButton', 'Button')); time.sleep(1); shot(MODE + '-view-menu'); note('windows with the View menu open', [(x['title'], x['rect']) for x in windows(q.pid)])
    for x in popups(q.pid, (h,)): dump(x['h'], f'view-menu-{x["h"]}')
    c = choose(q.pid, h, '^Everything'); check('View > Everything can be chosen', 'Everything', c, c); time.sleep(3); press(h, '^Got it$'); shot(MODE + '-everything'); note('view now', read_setting('view'))
    if MODE == 'light': tour(q, h)
    if MODE == 'arabic':
        press(h, '^Language', ('SplitButton', 'Button')); time.sleep(1); shot('arabic-menu'); c = find(h, 'العربية', ('Button', 'ListItem')); click(996 + 163 * 3, 270); time.sleep(4); h = full(q.pid)['h']; shot('arabic-home'); check('Arabic can be chosen', 'lang=ar', read_setting('lang'), read_setting('lang') == 'ar'); dump(h, 'arabic')
        l, t, r, b = win32gui.GetWindowRect(h); fz = Freeze(h); side = [i for i in items(h, ('Button',)) if i[2][0] >= r - 260 or i[2][2] <= l + 240]; note('side bar in Arabic', [i[1:3] for i in side])
        for n, i in enumerate(side[:20]): click((i[2][0] + i[2][2]) / 2, (i[2][1] + i[2][3]) / 2); seen(q, h, fz, f'{n:02}')
        fz.go = False; i = next((i for i in items(h, ('SplitButton',)) if 'العربية' in i[1]), None); check('the language button is still there in Arabic', 'yes', i and i[1], i)
        if i: click((i[2][0] + i[2][2]) / 2, (i[2][1] + i[2][3]) / 2); time.sleep(1); shot('arabic-menu-back'); L = [z[2] for z in items(h, ('Button',)) if z[1].startswith('English')]; note('English in the list', L); click(*(((L[0][0] + L[0][2]) / 2, (L[0][1] + L[0][3]) / 2) if L else (1920 - 996, 270))); time.sleep(4); h = full(q.pid)['h']; check('and back to English', 'lang=en, English names', (read_setting('lang'), [z[1] for z in nav(h)][:4]), read_setting('lang') == 'en' and 'Home' in [z[1] for z in nav(h)]); shot('arabic-back')
    if MODE == 'dark':
        press(h, '^Night theme'); time.sleep(3); h = full(q.pid)['h']; im = shot('dark-home'); check('dark theme', 'theme=dark, a dark page', (read_setting('theme'), im.getpixel((1000, 970))), read_setting('theme') == 'dark' and sum(im.getpixel((1000, 970))) < 250); tour(q, h, False)
    if MODE == 'narrow':
        win32gui.ShowWindow(h, win32con.SW_RESTORE); time.sleep(1); win32gui.MoveWindow(h, 60, 20, 500, 900, True); time.sleep(3); h = full(q.pid)['h']; note('the narrowest it goes', win32gui.GetWindowRect(h)); shot('narrow-home'); dump(h, 'narrow'); tour(q, h)
    if MODE in ('dark', 'narrow'): m = max(v.get('private_mb', 0) for v in facts['cost'].values()); check('memory stays under the 99 MB the program itself promises', '< 99 MB private', m, m < 99)
    if MODE == 'light':
        for x in (full(q.pid),): win32gui.PostMessage(x['h'], win32con.WM_CLOSE, 0, 0)
        time.sleep(3); t = time.time(); check('closing the window leaves the program running', 'running, no window', (q.is_running(), full(q.pid)), q.is_running() and not full(q.pid)); cost(q, 'after closing the full window'); m = max(v.get('private_mb', 0) for v in facts['cost'].values()); check('memory stays under the 99 MB the program itself promises', '< 99 MB private', m, m < 99); time.sleep(57); cost(q, 'one minute after closing the full window')
        for k in range(2, 9): time.sleep(60); cost(q, f'{k} minutes after closing the full window')
        z = facts['cost']['5 minutes after closing the full window']; check('memory 5 minutes after closing the window', 'at most 99 MB private, and the working set noted', z, z['private_mb'] < 99)
        ok = tray(button='right'); shot('tray-menu'); m = popups(q.pid); note('tray menu', [i[:2] for x in m for i in items(x['h'])]); check('the tray icon has a menu', 'Open AdeeboMeter ... Exit', ok, ok and any(find(x['h'], '^Exit AdeeboMeter') for x in m)); send_keys('{ESC}'); time.sleep(1)
        ok = tray(); f = until(lambda: full(q.pid), 10); check('a click on the tray icon opens the window', 'open', f and f['rect'], ok and f); time.sleep(2); shot('tray-opened')
about(); wipe(); part(go); finish()
