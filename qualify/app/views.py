from data import *
# AI & Agents belongs to its own view and to Everything: read from the side bar (and "More") through UI Automation
def one(): return until(lambda: next(iter(installed()), None), 20)
def bar(h): return [i[1] for i in items(h, ('Button',)) if i[2][2] <= win32gui.GetWindowRect(h)[0] + 240 and i[1] and i[2][3] - i[2][1] > 20]
def view_is(h): i = find(h, '^View', ('SplitButton', 'Button')); return i and i[1]
def pick(q, name):
    h = full(q.pid)['h']; press(h, '^View', ('SplitButton', 'Button')); time.sleep(1.2)
    for k in range(3):
        c = next((i for i in items(h, ('Button', 'RadioButton', 'ListItem')) if i[2][0] > 300 and i[2][1] > 100 and re.match(re.escape(name) + r'(?![\w ]*\+)', i[1])), None)
        if c and c[2][1] < 960: click(c[2][0] + 60, c[2][1] + 25); time.sleep(2.5); return True
        mouse.scroll(coords=(950, 600), wheel_dist=-6); time.sleep(.7)
    shot('view-missing-' + name); dump(h, 'view-missing'); send_keys('{ESC}'); return False
NAMES = ['My setup', 'Everyday', 'Gamer', 'Streamer', 'Trader', 'Sports fan', 'AI & Agents', 'Engineer', 'Everything', 'Gamer + Streamer', 'Gamer + Trader', 'Streamer + Trader']
def judge(q, name, label):
    h = full(q.pid)['h']; b = bar(h); has = 'AI & Agents' in b; want = name in ('AI & Agents', 'Everything'); check(f'{label}: AI & Agents in the side bar of {name}', 'shown' if want else 'not shown', (view_is(h), b), has == want and name in (view_is(h) or '')); shot(f'view-{label}-{name}', 'jpg')
def fresh():
    wipe(); q = install(NEW, 'views', '1.1.9'); time.sleep(3); h = (full(q.pid) or hotkey_open(q.pid))['h']; clear(); win32gui.SetForegroundWindow(h); skip_questions(h); press(h, '^Got it$'); judge(q, 'My setup', 'new install')
    for n in NAMES[1:]:
        if pick(q, n): judge(q, n, 'new install')
        else: check(f'new install: the view {n} can be chosen', 'in the list', 'not found', False)
    # Settings > Navigation shows it in another view
    pick(q, 'Trader'); h = full(q.pid)['h']; press(h, '^Settings$'); time.sleep(2); i = min((z for z in items(h, ('Button',)) if z[1] == 'Navigation'), key=lambda z: z[2][0], default=None)
    if i: click(i[2][0] + 40, i[2][1] + 18); time.sleep(1.5)
    dump(h, 'navigation'); shot('settings-navigation'); on = None
    for k in range(6):   # the row says "Show AI & Agents": its On is on the same height
        L = items(h); row = next((z for z in L if re.search(r'Show AI & Agents', z[1])), None); cand = [z for z in L if z[0] == 'Button' and z[1].startswith('On')]
        note(f'navigation rows {k}', [(z[1], z[2]) for z in L if 'AI' in z[1] or z[1] in ('On', 'Off')][:30]); ons = sorted(z[2] for z in cand if 230 < z[2][1] < 960)
        if row and 230 < row[2][1] < 960: on = min(ons, key=lambda r: abs(r[1] - row[2][1]), default=None); break
        if len(ons) >= 5: on = ons[4]; break   # Streaming, Markets, Gamer, Sports, AI: the order the page draws them
        mouse.scroll(coords=(950, 600), wheel_dist=-4); time.sleep(.7)
    if on: click((on[0] + on[2]) / 2, (on[1] + on[3]) / 2); time.sleep(2)
    shot('settings-navigation-after'); note('hidden, view, nav', [read_setting(k) for k in ('hidden', 'view', 'nav')]); b = bar(full(q.pid)['h']); more = any('AI & Agents' == i[1] for i in items(h, ('Button', 'MenuItem', 'ListItem')) if i[2][0] < 240)
    check('Settings > Navigation shows AI & Agents in the Trader view', 'in the side bar or under More', (on, b), more or 'AI & Agents' in b); a = b
    pick(q, 'Everyday'); check('and Everyday stays without it', 'not shown', bar(full(q.pid)['h']), 'AI & Agents' not in bar(full(q.pid)['h'])); pick(q, 'Trader'); check('back in Trader it is still shown', 'shown', bar(full(q.pid)['h']), 'AI & Agents' in bar(full(q.pid)['h']) or not a)
def kept():
    """settings an earlier 1.1.9 wrote: Engineer, with the page on the bar"""
    for v in ('engineer', 'everyday', 'everything'):
        wipe(); q = install(NEW, 'kept-' + v, '1.1.9'); time.sleep(3); killall(); f = settings_file('1.1.9')
        seed('1.1.9', mine={**MINE, 'lang': 'en', 'theme': 'light', 'view': v, 'hidden': '' if v != 'everyday' else 'stream,trade,gamer,sports', 'aibar': '1', 'nav': 'home,toolbox,shell,lab,check,pc,myapps,sec,ai,time,learn'}); t = f.read_text(encoding='utf-8'); f.write_text(re.sub(r'(?m)^aiview=.*\r?\n', '', t), encoding='utf-8', newline='')
        os.startfile(LNK); q = one(); time.sleep(6); hotkey_open(q.pid); time.sleep(3); judge(q, {'engineer': 'Engineer', 'everyday': 'Everyday', 'everything': 'Everything'}[v], 'settings of an earlier 1.1.9')
def upgraded():
    for v in ('engineer', 'everything'):
        wipe(); q = install(OLD, 'v118-' + v, '1.1.8'); time.sleep(2); killall(); seed(mine={**MINE, 'lang': 'en', 'theme': 'light', 'view': v}); os.startfile(LNK); q = one(); time.sleep(8); n = install(NEW, 'v119-' + v, '1.1.9'); time.sleep(4); hotkey_open(n.pid); time.sleep(3); q = n; h = full(q.pid)['h']; press(h, '^Got it$')
        judge(q, {'engineer': 'Engineer', 'everything': 'Everything'}[v], 'after 1.1.8')
        if pick(q, 'AI & Agents'): judge(q, 'AI & Agents', 'after 1.1.8 with ' + v)
        if pick(q, 'Gamer'): judge(q, 'Gamer', 'after 1.1.8 with ' + v)
about(); part(fresh); part(kept); part(upgraded); finish()
