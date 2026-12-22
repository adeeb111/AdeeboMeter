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
def go():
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
