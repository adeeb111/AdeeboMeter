# after a tour, the window closed and nobody touching the program: does its memory level off once the drive walk has ended?
import csv, datetime
from ui import *
from clr import clr
u32.GetGuiResources.argtypes = [wintypes.HANDLE, wintypes.DWORD]
def objects(pid):
    h = ctypes.windll.kernel32.OpenProcess(0x400, False, pid)
    try: return {'gdi': u32.GetGuiResources(wintypes.HANDLE(h), 0), 'user': u32.GetGuiResources(wintypes.HANDLE(h), 1)}
    finally: ctypes.windll.kernel32.CloseHandle(wintypes.HANDLE(h))
def slope(rows, key):
    """MB an hour, a straight line through the minutes"""
    p = [(r['min'] / 60, r[key]) for r in rows if isinstance(r.get(key), (int, float))]
    if len(p) < 10: return None
    x, y = sum(a for a, _ in p) / len(p), sum(b for _, b in p) / len(p); return round(sum((a - x) * (b - y) for a, b in p) / sum((a - x) ** 2 for a, _ in p), 2)
def watch(q, minutes):
    rows, start = [], time.time()
    for k in range(1, minutes + 1):
        time.sleep(max(0, start + 60 * k - time.time()))
        try:
            with q.oneshot(): r = {'min': k, 'at': datetime.datetime.now().strftime('%Y-%m-%d %H:%M:%S'), 'private_mb': round(q.memory_info().private / 1048576, 2), 'working_set_mb': round(q.memory_info().rss / 1048576, 1), 'handles': q.num_handles(), 'threads': q.num_threads(), 'cpu_s': round(sum(q.cpu_times()[:2]), 1)}
        except psutil.Error as e: check('the program keeps running', f'{minutes} minutes', f'gone at minute {k}: {e!r}', False); break
        r.update(objects(q.pid)); r.update(clr('AdeeboMeter')); rows.append(r); print('  minute', r, flush=True)
        with open(OUT / 'minutes.csv', 'w', newline='', encoding='utf-8') as f: w = csv.DictWriter(f, sorted({z for x in rows for z in x}, key=lambda z: list(rows[0]).index(z) if z in rows[0] else 99)); w.writeheader(); w.writerows(rows)
        if k % 10 == 0: note('minutes', rows)
    note('minutes', rows); log = []
    for f in list(BASE.glob('*/AdeeboMeter*.log')) + list(DATA.glob('AdeeboMeter*.log')): log += f.read_text(encoding='utf-8', errors='replace').splitlines()
    log = sorted({x for x in log if re.search(r'  (Start |drive check|soft run|leak watch)', x)}); note('from the program log', [x[:260] for x in log])
    ends = [x[:19] for x in log if re.search(r'walk held at most .*?, (\d{6,}) files', x)]; end = ends[-1] if ends else None; after = [r for r in rows if end and r['at'] > end]; note('the drive walk ended at', end)
    keys = [k for k in ('private_mb', 'heap_mb', 'committed_mb', 'large_mb', 'working_set_mb', 'handles', 'threads', 'gdi', 'user')]; s = {f'last {n} min': {k: slope(rows[-n:], k) for k in keys} for n in (60, 90)}; s['since the walk ended'] = {k: slope(after, k) for k in keys}; note('per hour', s); note('minutes after the walk ended', len(after))
    check('Windows gives the .NET heap numbers', 'a number each minute', sum(1 for r in rows if 'heap_mb' in r), True if any('heap_mb' in r for r in rows) else SKIP)
    v = s['last 60 min']['private_mb']; check('private memory levels off after the walk', 'less than 2 MB an hour over the last 60 minutes, all of them after the walk', (v, f'{len(after)} minutes after the walk'), SKIP if len(after) < 60 or v is None else v < 2)
    m = max(r['private_mb'] for r in rows); check('private memory in the whole time', '< 99 MB', m, m < 99)
