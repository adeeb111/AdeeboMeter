# Outside examiner for the installed AdeeboMeter: what a person can do (mouse, keyboard) and what Windows itself says
# (processes, files, registry, UI Automation). Nothing here calls the program's own test functions.
import ctypes, glob, gzip, hashlib, json, os, platform, re, shutil, subprocess, sys, threading, time, traceback, winreg
from ctypes import wintypes
from pathlib import Path
import psutil, win32api, win32con, win32crypt, win32gui, win32process
from PIL import Image, ImageGrab
from pywinauto import Desktop, mouse
from pywinauto.keyboard import send_keys

LOCAL, ROAM, HOME = Path(os.environ['LOCALAPPDATA']), Path(os.environ['APPDATA']), Path(os.environ['USERPROFILE'])
BASE, DATA = LOCAL / 'Programs' / 'AdeeboMeter', LOCAL / 'AdeeboMeter'
LNK = ROAM / 'Microsoft/Windows/Start Menu/Programs/AdeeboMeter.lnk'
UN, RUN = r'Software\Microsoft\Windows\CurrentVersion\Uninstall\AdeeboMeter', r'Software\Microsoft\Windows\CurrentVersion\Run'
OUT = Path('out').absolute(); OUT.mkdir(exist_ok=True)
OLD, NEW = Path('old/AdeeboMeter.exe').absolute(), Path('new/AdeeboMeter.exe').absolute()
u32 = ctypes.windll.user32
results, facts, T0, SKIP = [], {}, time.time(), 'SKIP'

def save(): (OUT / 'results.json').write_text(json.dumps({'facts': facts, 'checks': results}, indent=1, ensure_ascii=False), encoding='utf-8')
def check(name, expected, got, ok, since=None):
    # only the word SKIP means not tested: an empty answer is a failure
    r = 'not-tested' if ok is SKIP else 'pass' if ok else 'fail'
    results.append({'name': name, 'expected': str(expected)[:1500], 'got': str(got)[:3000], 'result': r, 'seconds': round(time.time() - (since or time.time()), 1), 'at': round(time.time() - T0, 1)}); save()
    print(f'{r.upper():10} {name}   [{str(got)[:900]}]', flush=True); return bool(ok)
def note(name, v): facts[name] = v; save(); print(f'  note     {name}: {str(v)[:1500]}', flush=True)
def part(f, *a):
    print(f'\n== {f.__name__} {a or ""}', flush=True); t = time.time()
    try: return f(*a)
    except Exception as e: traceback.print_exc(); shot('error-' + f.__name__); check(f'{f.__name__} {a or ""} ran to its end', 'no examiner error', repr(e), False, t)
def finish():
    logs('end'); n = {k: sum(1 for r in results if r['result'] == k) for k in ('pass', 'fail', 'not-tested')}; note('totals', n)
    p = os.environ.get('GITHUB_STEP_SUMMARY')
    if p:
        with open(p, 'a', encoding='utf-8') as s:
            s.write(f"## {sys.argv[0]} {n}\n\n|result|check|got|\n|-|-|-|\n" + ''.join('|%s|%s|%s|\n' % (r['result'], r['name'], r['got'][:200].replace('|', '/').replace('\n', ' ')) for r in results))
    sys.exit(1 if n['fail'] else 0)

def until(f, secs=20, step=.2):
    end = time.time() + secs
    while True:
        try:
            v = f()
            if v: return v
        except Exception: pass
        if time.time() > end: return None
        time.sleep(step)
def sha(p): return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def shot(name, ext='png'):
    p = OUT / (re.sub(r'[^A-Za-z0-9._-]+', '-', name) + '.' + ext)
    try: im = ImageGrab.grab(include_layered_windows=True); im.save(p, **({'quality': 80} if ext == 'jpg' else {'optimize': True})); return im
    except Exception as e: note('no screenshot ' + name, repr(e))

def screen(w=1920, h=1080):
    try:
        d = win32api.EnumDisplaySettings(None, win32con.ENUM_CURRENT_SETTINGS); note('screen before', f'{d.PelsWidth}x{d.PelsHeight}')
        d.PelsWidth, d.PelsHeight, d.Fields = w, h, win32con.DM_PELSWIDTH | win32con.DM_PELSHEIGHT
        note('screen change', win32api.ChangeDisplaySettings(d, 0)); time.sleep(2)
    except Exception as e: note('screen change', repr(e))
    try: dpi = u32.GetDpiForSystem()
    except Exception: dpi = '?'
    note('screen', f'{u32.GetSystemMetrics(0)}x{u32.GetSystemMetrics(1)} dpi {dpi}')
def clear():
    """the machine's own console window lies over everything: minimised"""
    def cb(h, _):
        if win32gui.IsWindowVisible(h) and win32gui.GetClassName(h) in ('CASCADIA_HOSTING_WINDOW_CLASS', 'ConsoleWindowClass'): win32gui.ShowWindow(h, win32con.SW_MINIMIZE)
    win32gui.EnumWindows(cb, None)
def about():
    u32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4)); clear(); screen()
    note('windows', platform.platform() + ' build ' + reg(winreg.HKEY_LOCAL_MACHINE, r'SOFTWARE\Microsoft\Windows NT\CurrentVersion').get('CurrentBuild', '?')); note('commit under test', os.environ.get('TESTED_COMMIT', '?')); note('sha256 new', sha(NEW)); note('size new', NEW.stat().st_size)
    if OLD.exists(): note('sha256 1.1.8', sha(OLD))
    note('elevated', bool(ctypes.windll.shell32.IsUserAnAdmin())); note('explorer running', any(p.info['name'] == 'explorer.exe' for p in psutil.process_iter(['name']))); shot('desktop-at-start')
def reg(root, path):
    r = {}
    try:
        with winreg.OpenKey(root, path) as k:
            i = 0
            while True:
                try: n, v, _ = winreg.EnumValue(k, i); r[n] = v; i += 1
                except OSError: break
    except OSError: return {}
    return r
def hkcu(path): return reg(winreg.HKEY_CURRENT_USER, path)
def target():
    if not LNK.exists(): return None
    import win32com.client
    return win32com.client.Dispatch('WScript.Shell').CreateShortcut(str(LNK)).TargetPath

# ---------------------------------------------------------------- processes and windows
def procs():
    r = []
    for p in psutil.process_iter(['pid', 'name', 'exe']):
        if (p.info['name'] or '').lower().startswith('adeebometer'): r.append(p)
    return r
def installed():
    """the installed copies running now (not a setup from Downloads, not a helper started with --mcp)"""
    r = []
    for p in procs():
        try:
            c = p.cmdline(); a = c[0] if c else ''   # the path it was started by: on a mounted disk Windows reports the image under another name
            if a.lower().startswith(str(BASE).lower()) and '--mcp' not in c: p.info['exe'] = a; r.append(p)
        except psutil.Error: pass
    return r
def killall():
    for p in procs():
        try: p.kill()
        except psutil.Error: pass
    until(lambda: not procs(), 10)
def windows(pid, visible=True):
    r = []
    def cb(h, _):
        if win32process.GetWindowThreadProcessId(h)[1] == pid and (not visible or win32gui.IsWindowVisible(h)):
            x = win32gui.GetWindowRect(h); r.append({'h': h, 'title': win32gui.GetWindowText(h), 'cls': win32gui.GetClassName(h), 'rect': x, 'w': x[2] - x[0], 'hgt': x[3] - x[1], 'layered': bool(win32gui.GetWindowLong(h, win32con.GWL_EXSTYLE) & win32con.WS_EX_LAYERED)})
    win32gui.EnumWindows(cb, None); return r
def full(pid):
    """the full window: the program's largest ordinary window"""
    w = [x for x in windows(pid) if x['w'] > 600 and x['hgt'] > 400]
    return max(w, key=lambda x: x['w'] * x['hgt']) if w else None
def widget(pid):
    """the corner widget: a small layered window that is on the screen, right and bottom half"""
    sw, sh = u32.GetSystemMetrics(0), u32.GetSystemMetrics(1)
    w = [x for x in windows(pid) if x['layered'] and 60 < x['w'] < 600 and 15 < x['hgt'] < 400 and x['rect'][0] > sw / 2 and x['rect'][1] > sh / 2 and x['rect'][2] <= sw + 20 and x['rect'][3] <= sh + 20]
    return w[0] if w else None
def drawn(w, label):
    """is the widget really to be seen? Windows keeps a window out of every picture when the program asks for it; then no picture from outside can tell"""
    v = wintypes.DWORD(); ctypes.windll.user32.GetWindowDisplayAffinity(wintypes.HWND(w['h']), ctypes.byref(v))
    if v.value: check(label + ': the widget is drawn on the screen', 'seen in a picture', f'the widget keeps itself out of pictures (display affinity 0x{v.value:x}), so only its place and size are known', SKIP); return
    from PIL import ImageChops
    b = tuple(w['rect']); time.sleep(4); x = ImageGrab.grab(b, include_layered_windows=True).convert('RGB'); y = ImageGrab.grab(b).convert('RGB'); d = ImageChops.difference(x, y).convert('L').point(lambda v: 255 if v > 12 else 0); p = round(100 * sum(1 for v in d.getdata() if v) / (d.width * d.height), 1)
    check(label + ': the widget is drawn on the screen', 'over 3 % of its place differs from the desktop behind it', f'{p} %', p > 3)
def cost(p, label):
    try:
        with p.oneshot(): v = {'private_mb': round(p.memory_info().private / 1048576, 1), 'working_set_mb': round(p.memory_info().rss / 1048576, 1), 'handles': p.num_handles(), 'threads': p.num_threads(), 'cpu_s': round(sum(p.cpu_times()[:2]), 1), 'up_s': round(time.time() - p.create_time())}
    except psutil.Error as e: v = {'gone': repr(e)}
    facts.setdefault('cost', {})[label] = v; save(); print('  cost     ', label, v, flush=True); return v
def answer_ms(h, limit=5000):
    t = time.time(); r = wintypes.DWORD()
    ok = u32.SendMessageTimeoutW(wintypes.HWND(h), 0, 0, 0, 2, limit, ctypes.byref(r)); return round((time.time() - t) * 1000) if ok else None
class Freeze(threading.Thread):
    """asks the window for a sign of life all the time; the longest wait is what a person feels as a freeze"""
    def __init__(s, h): super().__init__(daemon=True); s.h, s.worst, s.go = h, 0, True; s.start()
    def run(s):
        while s.go:
            m = answer_ms(s.h, 20000); s.worst = max(s.worst, 20000 if m is None else m); time.sleep(.05)
    def take(s): v, s.worst = s.worst, 0; return v
def logs(label):
    """error lines of the program's own log and any crash file"""
    got = {}
    for f in list(BASE.glob('*/AdeeboMeter*.log')) + list(DATA.glob('AdeeboMeter*.log')) + list(BASE.glob('*/AdeeboMeter-crash.txt')) + list(DATA.glob('AdeeboMeter-crash.txt')):
        try: t = f.read_text(encoding='utf-8', errors='replace')
        except OSError: continue
        n = str(f).replace(str(LOCAL), '%LOCALAPPDATA%'); got[n] = t.count('\n'); (OUT / f"log-{label}-{f.parent.name}-{f.name}.txt").write_text(t[-60000:], encoding='utf-8')
    note('logs ' + label, got); return got
def click(x, y, button='left'): mouse.click(button=button, coords=(int(x), int(y)))

# ---------------------------------------------------------------- the setup window
def start_setup(exe=None, wait=25):
    """a downloaded file in Downloads, with the browser's mark, started like a double-click"""
    d = HOME / 'Downloads'; d.mkdir(exist_ok=True); f = d / 'AdeeboMeter.exe'; shutil.copyfile(exe or NEW, f)
    with open(str(f) + ':Zone.Identifier', 'w', newline='') as z: z.write('[ZoneTransfer]\r\nZoneId=3\r\n')
    p = psutil.Popen([str(f)], cwd=str(d)); w = until(lambda: next((x for x in windows(p.pid) if 300 < x['w'] < 1000 and x['hgt'] > 350), None), wait, .05)
    return p, w
def blue_band(im):
    """where the big blue button is in a picture of the setup window (its place moves with the text above it)"""
    im = im.convert('RGB'); x = im.width // 5; best, n = (0, 0), 0
    for y in range(int(im.height * .55), im.height):
        r, g, b = im.getpixel((x, y)); n = n + 1 if b > 110 and b > r + 80 and b > g + 50 else 0
        if n > best[0]: best = (n, y - n / 2)
    return best[1] if best[0] >= 25 else None
def press_main(w, at=406 / 540):
    x0, y0, x1, y1 = w['rect']; y = until(lambda: blue_band(ImageGrab.grab((x0, y0, x1, y1), include_layered_windows=True)), 12) if y1 - y0 > 500 else None   # a first start paints late: a press before that is lost
    time.sleep(.3)
    click((x0 + x1) / 2, y0 + (y if y else (y1 - y0) * at))
def install(exe, label, version, secs=60):
    """through the setup window to the end; returns the running installed process"""
    t = time.time(); p, w = start_setup(exe)
    if not w: shot(label + '-no-setup-window'); return None
    time.sleep(.6); until(lambda: blue_band(ImageGrab.grab(tuple(w['rect']), include_layered_windows=True)), 12); note(label + ' seconds from start to a drawn setup window', round(time.time() - t, 1)); shot(label + '-setup-offer'); press_main(w)
    r = until(lambda: next((q for q in installed() if version in q.info['exe']), None), secs, .05); note(label + ' seconds from click to running', round(time.time() - t, 1))
    time.sleep(5); shot(label + '-setup-done'); press_main(w, 477 / 540); note(label + ' setup window closed', bool(until(lambda: not p.is_running() or p.status() == 'zombie', 8)))
    return r
def wipe():
    killall(); subprocess.run(['cmd', '/c', 'rmdir', '/s', '/q', str(BASE)], capture_output=True); shutil.rmtree(DATA, ignore_errors=True)
    for k in (UN, r'Software\Classes\.adeebo'):
        subprocess.run(['reg', 'delete', 'HKCU\\' + k, '/f'], capture_output=True)
    subprocess.run(['reg', 'delete', r'HKCU\Software\Classes\AdeeboMeter.locked', '/f'], capture_output=True); subprocess.run(['reg', 'delete', 'HKCU\\' + RUN, '/v', 'AdeeboMeter', '/f'], capture_output=True)
    LNK.unlink(missing_ok=True)
def tree(p): return sorted(f"{f.relative_to(p)} {f.stat().st_size}" for f in Path(p).rglob('*') if f.is_file()) if Path(p).exists() else []

# ---------------------------------------------------------------- the window through UI Automation
def ui(h): return Desktop(backend='uia').window(handle=h).wrapper_object()
def items(h, types=None):
    r = []
    for c in ui(h).descendants():
        try:
            i = c.element_info; b = i.rectangle
            if b.width() > 0 and b.height() > 0 and (types is None or i.control_type in types): r.append((i.control_type, (i.name or '').strip(), (b.left, b.top, b.right, b.bottom), c))
        except Exception: pass
    return r
def dump(h, name):
    (OUT / f'uia-{name}.txt').write_text('\n'.join(f'{a} | {b} | {c}' for a, b, c, _ in items(h)), encoding='utf-8')
def find(h, rx, types=None): return next((i for i in items(h, types) if re.search(rx, i[1], re.I)), None)
def press(h, rx, types=None, secs=5, button='left'):
    i = until(lambda: find(h, rx, types), secs, .3)
    if not i: return False
    l, t, r, b = i[2]; click((l + r) / 2, (t + b) / 2, button); time.sleep(.4); return True
def hotkey_open(pid, secs=15):
    if full(pid): return full(pid)
    send_keys('^%a'); return until(lambda: full(pid), secs, .05)
def tray(name='AdeeboMeter', button='left'):
    """the notification area icon, opened from the hidden icons when Windows put it there"""
    def look():
        for cls in ('Shell_TrayWnd', 'TopLevelWindowForOverflowXamlIsland'):
            for b in Desktop(backend='uia').windows(class_name=cls):
                for c in b.descendants(control_type='Button'):
                    r = c.element_info.rectangle; n = c.element_info.name or ''
                    if n.startswith(name) and 'running window' not in n and r.width() > 0: return r
    r = look()
    if not r:
        for b in Desktop(backend='uia').windows(class_name='Shell_TrayWnd'):
            for c in b.descendants(control_type='Button'):
                if 'Hidden Icons' in (c.element_info.name or ''): q = c.element_info.rectangle; click((q.left + q.right) / 2, (q.top + q.bottom) / 2); time.sleep(1.5)
        r = look()
    if not r: return False
    click((r.left + r.right) / 2, (r.top + r.bottom) / 2, button); time.sleep(1.2); return True
def popups(pid, but=()): return [x for x in windows(pid) if x['h'] not in but and x['w'] > 60 and x['hgt'] > 60]
def choose(pid, h, rx, name=None):
    """a line of a menu the program has just opened (its own window, or a list inside the full window)"""
    for x in popups(pid, (h,)) + [{'h': h}]:
        i = find(x['h'], rx, ('MenuItem', 'Button', 'ListItem', 'RadioButton'))
        if i: l, t, r, b = i[2]; click((l + r) / 2, (t + b) / 2); time.sleep(1); return i[1]
    return None
def skip_questions(h):
    """the first-start questions and the welcome cards: 'Skip' as drawn at their right top"""
    for n in range(6):
        l, t, r, b = win32gui.GetWindowRect(h); im = ImageGrab.grab((l + 230, t + 210, r - 20, t + 260)); shot(f'questions-{n}', 'jpg')
        i = find(h, r'^Skip'); click(*(((i[2][0] + i[2][2]) / 2, (i[2][1] + i[2][3]) / 2) if i else (r - 76, t + 250))); time.sleep(1.5)
        s = read_setting('setupdone'), read_setting('welcome')
        if s == ('1', '4'): break
    note('after Skip: setupdone, welcome', s)
def read_setting(k):
    for f in sorted(BASE.glob('*/AdeeboMeter.settings'), reverse=True):
        for l in f.read_text(encoding='utf-8-sig', errors='replace').splitlines():
            if l.startswith(k + '='): return l.split('=', 1)[1]
