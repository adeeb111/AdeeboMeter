# pages that were wrong or cut, again in the narrowest window, in English and French; the pictures are looked at by a person
from data import *
WANT = [('My PC', 'Cable'), ('Markets', 'Currencies'), ('Markets', 'Commodities'), ('Sports', 'Fixtures'), ('Sports', 'Headlines')]
def side(h): l = max(win32gui.GetWindowRect(h)[0], 0); return [i for i in items(h, ('Button',)) if i[2][2] <= l + 240 and i[1]]
def tabs(h): l, t, _, _ = win32gui.GetWindowRect(h); return [i for i in items(h, ('Button',)) if i[2][0] > l + 214 and t + 120 < i[2][1] < t + 270 and i[1]]
def hit(i): click((i[2][0] + i[2][2]) / 2, (i[2][1] + i[2][3]) / 2)
def narrow(q):
    h = (full(q.pid) or hotkey_open(q.pid))['h']; win32gui.SetForegroundWindow(h); win32gui.ShowWindow(h, win32con.SW_RESTORE); time.sleep(1); win32gui.MoveWindow(h, 60, 20, 500, 1000, True); time.sleep(2); return full(q.pid)['h']
def go():
    q = install(NEW, 'cards', '1.1.9'); time.sleep(3); h = (full(q.pid) or hotkey_open(q.pid))['h']; clear(); win32gui.SetForegroundWindow(h); skip_questions(h); press(h, '^View', ('SplitButton', 'Button')); time.sleep(1); choose(q.pid, h, '^Everything'); time.sleep(3); press(h, '^Got it$'); time.sleep(60); place = {}
    for lang in ('en', 'fr'):
        if lang == 'fr':
            win32gui.PostMessage(full(q.pid)['h'], win32con.WM_CLOSE, 0, 0); time.sleep(3); killall(); f = settings_file('1.1.9'); s = re.sub(r'(?m)^lang=.*$', 'lang=fr', f.read_text(encoding='utf-8-sig')); f.write_text(s if 'lang=fr' in s else s + '\r\nlang=fr\r\n', encoding='utf-8', newline=''); os.startfile(LNK); q = until(lambda: next(iter(installed()), None), 20); time.sleep(75)
        h = narrow(q); note(lang + ' window', win32gui.GetWindowRect(h)); note(lang + ' side bar', [i[1] for i in side(h)])
        for a, b in WANT:
            S = side(h)
            if lang == 'en': k = next((n for n, i in enumerate(S) if i[1] == a), None); place[a] = k
            hit(S[place[a]]); time.sleep(2); T = tabs(h)
            if lang == 'en': place[a, b] = next((n for n, i in enumerate(T) if re.sub(r'[\s\d!]+$', '', i[1]) in (b, 'Your ' + b.lower())), None)
            k = place[a, b]; ok = k is not None and k < len(T)
            if ok: hit(T[k]); time.sleep(4)
            shot(f'{lang}-{a}-{b}'); dump(h, f'{lang}-{a}-{b}'); check(f'{lang}: {a} - {b} opened for a picture', 'opened', T[k][1] if ok else [i[1] for i in T], ok)
about(); wipe(); part(go); finish()
