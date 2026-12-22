# Made-up user data for the upgrade tests, in the plain files the public documentation names. No real person's.
import base64, datetime as dt, random
from ui import *
MINE = {'theme': 'dark', 'histdays': '90', 'hist30': '1', 'alerts': '1', 'capgb': '100', 'lang': 'fr', 'zoom': '110', 'gw': '10', 'net': '60', 'softhour': '9', 'watch': '1', 'pinwatch': '1', 'wunits': 'bytes', 'persona': None, 'addrname': 'Tester', 'tbpins': 'ping,dns',
        'view': 'engineer', 'bigwidget': '1', 'setupdone': '1', 'welcome': '4', 'market': 'custom', 'fxlist': None, 'mcp': '1', 'mcpask': 'none', 'speedsrv': 'auto', 'gmon': 'examplegame', 'fade': None, 'onlinemin': '60', 'quiet': '1', 'autostart': '0'}
MINE = {k: v for k, v in MINE.items() if v is not None}
PINS = ['example.com', 'example.org:443', '192.0.2.10']
def settings_file(v): return BASE / v / 'AdeeboMeter.settings'
def read(f):
    d, pins = {}, []
    for l in Path(f).read_text(encoding='utf-8-sig', errors='replace').splitlines():
        if '=' in l:
            k, v = l.split('=', 1)
            if k == 'pin': pins.append(v)
            else: d[k] = v
    d['pin'] = sorted(pins); return d
def seed(version='1.1.8', days=10, mine=None):
    """with the program closed: settings, history days, pins, notes, thresholds, language, start-up choice, a paired phone"""
    f = settings_file(version); d = read(f) if f.exists() else {}; pins = PINS; d.pop('pin', None); last = d.pop('setupuses', ''); d.update(mine or MINE)
    f.write_text('\r\n'.join([f'{k}={v}' for k, v in d.items()] + ['pin=' + p for p in pins] + ['setupuses=' + last]) + '\r\n', encoding='utf-8', newline='')
    h = DATA / 'history'; h.mkdir(parents=True, exist_ok=True); rnd = random.Random(7); today = dt.date.today()
    for i in range(1, days + 1):
        day = (today - dt.timedelta(days=i)).isoformat(); rows = []
        for m in range(8 * 60, 20 * 60):
            bad = m // 60 == 14 and m % 60 < 12
            rows.append(f"{m // 60:02}:{m % 60:02}:00,{2 if bad else 0},{rnd.randint(3, 40)},{rnd.randint(40, 70)},{rnd.randint(0, 90)},{rnd.randint(1, 5)},{rnd.randint(200, 400) if bad else rnd.randint(9, 25)},70,{rnd.randint(0, 9)},{rnd.randint(5, 9)},{rnd.randint(26, 60)},{12 if bad else 0},300,{rnd.randint(0, 50)},{rnd.randint(0, 9)},Example network,4,2,0,e")
        (h / f'{day}.csv').write_text('\r\n'.join(rows) + '\r\n', newline=''); (h / f'{day}-events.csv').write_text(f'14:00:10,2,net,Made-up outage number {i}\r\n14:12:00,0,net,Made-up outage number {i} is over\r\n', newline='')
    iso = [(today - dt.timedelta(days=i)).isoformat() for i in range(1, 30)]
    def w(n, t): (DATA / n).write_text(t, encoding='utf-8', newline='')
    w('usage.txt', ''.join(f'{x}\texample-key\tExample network\t{rnd.randint(1, 900) * 1000000}\t{rnd.randint(1, 90) * 1000000}\r\n' for x in reversed(iso)))
    w('time-pins.txt', f'{iso[0]} 14:05\r\n{iso[2]} 14:03'); w('walk.txt', 'Kitchen\t12\t2\t0\t80\t65\r\nOffice\t8\t1\t0\t200\t90\r\n')
    w('board-watch.txt', '15\nexample.com, example.org\n'); w('games.txt', 'game|examplegame|Example Game|example.exe\r\nserver|examplegame|Example server|Testland|192.0.2.20|7777|udp\r\n')
    tick = lambda d: int((d - dt.datetime(1, 1, 1)).total_seconds()) * 10**7
    w('points.txt', f'journey.explain|{tick(dt.datetime(2026, 11, 1))}|-|3|0\r\nquiz.5|{tick(dt.datetime(2026, 11, 2))}|-|3|0\r\n')
    # a remembered phone, made the way Windows' own key protection works (this Windows account only)
    b = win32crypt.CryptProtectData(bytes(range(32)), None, b'adeebometer remembered phone v1', None, None, 0)
    w('phones.txt', f"0011223344556677\tExample phone\t{base64.b64encode(b).decode()}\t2026-11-03T10:00:00.0000000Z\r\n")
    (DATA / 'scripts').mkdir(exist_ok=True); w('scripts/my-check.sh', 'ping 192.0.2.1\n'); (DATA / 'lines').mkdir(exist_ok=True); w('lines/my-lines.txt', 'A made-up line\r\n')
    m = BASE / version / 'mtr'; m.mkdir(exist_ok=True); (m / 'example.csv').write_text('time,hop,ms\r\n10:00,1,3\r\n')
KEEP = ['usage.txt', 'time-pins.txt', 'walk.txt', 'board-watch.txt', 'games.txt', 'points.txt', 'phones.txt', 'scripts/my-check.sh', 'lines/my-lines.txt']
def lines(f):
    f = Path(f)
    if not f.exists(): return None
    b = f.read_bytes(); b = gzip.decompress(b) if b[:2] == b'\x1f\x8b' else b
    return [l for l in b.decode('utf-8-sig', 'replace').replace('\r', '').split('\n') if l]
def phones():
    """what a remembered phone is: its id, name, key and the day it was added. The file itself is locked anew by Windows at
    every save, so its bytes always differ (measured: 1.1.9 also adds a last-used date)"""
    r = []
    for l in lines(DATA / 'phones.txt') or []:
        f = l.split('\t'); k = win32crypt.CryptUnprotectData(base64.b64decode(f[2]), b'adeebometer remembered phone v1', None, None, 0)[1]; r.append(f'{f[0]} {f[1]} {hashlib.sha256(k).hexdigest()[:16]} {f[3][:19]}')
    return r
def snapshot(version='1.1.8'):
    h = {}
    for f in (DATA / 'history').glob('20*'): h[f.name.split('.')[0]] = lines(f)
    return {'settings': read(settings_file(version)), 'history': h, 'files': {n: phones() if n == 'phones.txt' else lines(DATA / n) for n in KEEP}, 'mtr': (BASE / version / 'mtr/example.csv').exists()}
def compare(a, b):
    """what a person would miss; b may hold more than a, never less"""
    lost = []
    for k, v in a['settings'].items():
        if k in MINE or k == 'pin':
            if b['settings'].get(k) != v: lost.append(f"setting {k}: {v} -> {b['settings'].get(k)}")
    for d, l in a['history'].items():
        n = b['history'].get(d)
        if n is None: lost.append('history day gone: ' + d)
        else:
            m = len(set(l) - set(n))
            if m: lost.append(f'history {d}: {m} of {len(l)} lines gone')
    for n, l in a['files'].items():
        g = b['files'].get(n)
        if l and g is None: lost.append('file gone: ' + n)
        elif l and set(l) - set(g): lost.append(f'{n}: lines changed {sorted(set(l) - set(g))[:2]}')
    if a['mtr'] and not b['mtr']: lost.append('path recording mtr/example.csv gone')
    return lost
