"""Outside examiner "life": starts the built program as a portable copy, asks it as an assistant does (--tool, --mcp), presses its
window through Windows' UI Automation, reads its files. Nothing here calls the program's own tests."""
import ctypes, ctypes.wintypes as wt, datetime as dt, gzip, json, os, re, shutil, subprocess, sys, threading, time
import psutil
os.environ.pop("PSModulePath", None)
EXE, OUT, HERE = r"C:\amq\dl\AdeeboMeter.exe", r"C:\amq\out", os.path.dirname(os.path.abspath(__file__))
os.makedirs(OUT, exist_ok=True); T0 = time.monotonic(); u32 = ctypes.windll.user32; k32 = ctypes.windll.kernel32
JOB = os.path.basename(sys.argv[0])[:-3]; rows, notes = [], {"commit": open(r"C:\amq\dl\commit.txt").read().strip()}

def say(*a): print("%5d s" % (time.monotonic() - T0), *a, flush=True)
def save(): json.dump({"checks": rows, "notes": notes}, open(OUT + r"\results.json", "w", encoding="utf8"), indent=1, default=str, ensure_ascii=False)
def check(name, expected, got, ok):
    """ok None = not tested"""
    r = "pass" if ok is True else "not tested" if ok is None else "FAIL"; rows.append({"result": r, "name": name, "expected": str(expected), "got": str(got)[:6000]}); say(r.upper(), "|", name, "|", str(got)[:1500]); save(); return ok
def note(k, v): notes[k] = v; save(); say("note", k, "|", str(v)[:1200])
def part(f):
    say("=====", f.__name__)
    try: f()
    except Exception as e:
        import traceback; traceback.print_exc(); shot("stopped-" + f.__name__); check(f.__name__ + " ran to its end (a fault here is the examiner's until shown otherwise)", "yes", repr(e), False)
    finally:
        for q in psutil.process_iter(["exe"]):   # a part that stopped half way leaves nothing running for the next one
            if (q.info["exe"] or "").lower().startswith("c:\\amq\\") and q.info["exe"].endswith("AdeeboMeter.exe"):
                try: q.kill()
                except psutil.Error: pass
def finish():
    save(); s = ["### life / %s - commit `%s`" % (JOB, notes["commit"][:8]), "", "|result|check|expected|got|", "|-|-|-|-|"] + ["|%s|%s|%s|%s|" % tuple(re.sub(r"[\r\n|]+", " ", str(r[k]))[:300] for k in ("result", "name", "expected", "got")) for r in rows]
    p = os.environ.get("GITHUB_STEP_SUMMARY"); p and open(p, "a", encoding="utf8").write("\n".join(s) + "\n"); sys.exit(1 if any(r["result"] == "FAIL" for r in rows) else 0)
def ps(cmd, wait=120):
    try: r = subprocess.run(["powershell", "-NoProfile", "-Command", cmd], capture_output=True, text=True, timeout=wait); return (r.stdout + r.stderr).strip()
    except subprocess.TimeoutExpired: return "timeout"
def until(f, secs, step=.5):
    end = time.monotonic() + secs
    while True:
        v = f()
        if v or time.monotonic() > end: return v
        time.sleep(step)
def shot(name):
    try:
        from PIL import ImageGrab
        im = ImageGrab.grab(include_layered_windows=True); im.save(OUT + "\\" + re.sub(r"[^\w.-]+", "-", name) + ".png", optimize=True); return im
    except Exception as e: say("no picture", name, e)

def screen(w=1920, h=1080):
    class DM(ctypes.Structure): _fields_ = [("n", wt.WCHAR * 32), ("v", wt.WORD), ("dv", wt.WORD), ("size", wt.WORD), ("x", wt.WORD), ("fields", wt.DWORD), ("u", ctypes.c_byte * 16), ("s", ctypes.c_short * 5), ("form", wt.WCHAR * 32), ("lp", wt.WORD), ("bpp", wt.DWORD), ("w", wt.DWORD), ("h", wt.DWORD), ("r", ctypes.c_byte * 40)]
    l, i = {}, 0; d = DM(); d.size = ctypes.sizeof(DM)
    while u32.EnumDisplaySettingsW(None, i, ctypes.byref(d)): l[(d.w, d.h)] = i; i += 1
    best = (w, h) if (w, h) in l else max(l, key=lambda x: x[0] * x[1]); u32.EnumDisplaySettingsW(None, l[best], ctypes.byref(d)); d.fields = 0x180000; note("screen", (best, u32.ChangeDisplaySettingsW(ctypes.byref(d), 0), "possible", sorted(l))); time.sleep(3)

# ---------------------------------------------------------------- the machine's clock (GitHub's throwaway machines only)
class Clock:
    def __init__(s): s.w, s.m = time.time(), time.monotonic(); subprocess.run(["net", "stop", "w32time"], capture_output=True)
    def set(s, d):
        """local time d"""
        class ST(ctypes.Structure): _fields_ = [(n, wt.WORD) for n in "y mo dw d h mi s ms".split()]
        g = dt.datetime.fromtimestamp(d.timestamp(), dt.timezone.utc); x = ST(g.year, g.month, 0, g.day, g.hour, g.minute, g.second, 0)
        ok = k32.SetSystemTime(ctypes.byref(x)); say("clock set to", dt.datetime.now(), "ok" if ok else "FAILED"); return bool(ok)
    def back(s): s.set(dt.datetime.fromtimestamp(s.w + time.monotonic() - s.m)); subprocess.run(["net", "start", "w32time"], capture_output=True)

# ---------------------------------------------------------------- made-up programs: a few lines of our own, under any name
SRC = r"""using System; using System.Threading; class P { static void Main(string[] a) { int s = int.Parse(a[0]), mb = int.Parse(a[1]), cpu = int.Parse(a[2]); var b = new byte[mb][]; for (int i = 0; i < mb; i++) { b[i] = new byte[1 << 20]; for (int j = 0; j < b[i].Length; j += 4096) b[i][j] = 1; }
 var w = System.Diagnostics.Stopwatch.StartNew(); while (w.Elapsed.TotalSeconds < s) { var t = System.Diagnostics.Stopwatch.StartNew(); while (t.ElapsedMilliseconds < cpu) { } Thread.Sleep(Math.Max(1, 100 - cpu)); } GC.KeepAlive(b); } }"""
made = []
def program(name, secs=3600, mb=350, cpu=60):
    """cpu: % of one core"""
    d = r"C:\amq\progs"; os.makedirs(d, exist_ok=True); base = d + r"\base.exe"
    if not os.path.exists(base):
        open(d + r"\p.cs", "w").write(SRC); r = subprocess.run([r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "/nologo", "/optimize+", "/target:winexe", "/out:" + base, d + r"\p.cs"], capture_output=True, text=True)
        if not os.path.exists(base): raise RuntimeError(r.stdout)
    e = d + "\\" + name + ".exe"; os.path.exists(e) or shutil.copy(base, e); p = subprocess.Popen([e, str(secs), str(mb), str(cpu)]); made.append(p); say("started", name, p.pid); return p
def end(*ps_):
    for p in ps_: p.kill(); p.wait()

# ---------------------------------------------------------------- the program under test
BASE = {"setupdone": "1", "welcome": "4", "mcp": "2", "lang": "en", "theme": "light", "view": "everything", "history2": "1", "hist30": "1", "agentwatch": "1", "softhour": "-2", "drivecheck": "0", "autostart": "0", "speedsrv": "auto"}
class App:
    def __init__(s, folder, **settings):
        s.dir = folder; os.makedirs(folder, exist_ok=True); s.exe = folder + r"\AdeeboMeter.exe"; s.data = folder + r"\data"; s.cfg = folder + r"\AdeeboMeter.settings"; s.p = None
        shutil.copy(EXE, s.exe); open(folder + r"\AdeeboMeter.portable", "a").close(); os.makedirs(s.data, exist_ok=True); s.put(**{**BASE, **settings})
    def settings(s):
        try: return dict(l.split("=", 1) for l in open(s.cfg, encoding="utf-8-sig", errors="replace").read().splitlines() if "=" in l)
        except OSError: return {}
    def put(s, **kv): d = s.settings(); d.update({k: str(v) for k, v in kv.items()}); open(s.cfg, "w", encoding="utf8", newline="").write("\r\n".join(k + "=" + v for k, v in d.items()) + "\r\n")
    def start(s, settle=20):
        s.p = psutil.Popen([s.exe], cwd=s.dir); s.at = dt.datetime.now(); time.sleep(settle)
        if not s.p.is_running(): raise RuntimeError("the program ended right after its start")
        say("program started", s.p.pid); return s
    def quit(s):
        """closed normally: the program's own Quit, asked for the way an update asks; True when it left by itself"""
        k32.OpenEventW.restype = wt.HANDLE; h = k32.OpenEventW(2, False, "Local\\AdeeboMeter.quit"); h and (k32.SetEvent(wt.HANDLE(h)), k32.CloseHandle(wt.HANDLE(h)))
        try: s.p.wait(40); ok = True
        except psutil.TimeoutExpired: ok = False; shot("did-not-quit"); s.p.kill()
        s.keep_log(); say("closed", "by itself" if ok else "HARD"); time.sleep(1); return ok
    def kill(s): s.p.kill(); s.p.wait(); s.keep_log(); say("killed")
    def keep_log(s):
        t = s.log(); open(OUT + r"\log-%s.txt" % os.path.basename(s.dir), "w", encoding="utf8").write(t)
    def log(s):
        t = ""
        for f in (s.dir + r"\AdeeboMeter.log.1", s.dir + r"\AdeeboMeter.log", s.data + r"\AdeeboMeter.log"):
            try: t += open(f, encoding="utf8", errors="replace").read()
            except OSError: pass
        return t
    # ---- asked from outside
    def ask(s, name, **a):
        r = subprocess.run([s.exe, "--tool", name] + ["%s=%s" % x for x in a.items()], capture_output=True, timeout=300); t = r.stdout.decode("utf8", "replace").strip(); time.sleep(.4)
        if "limit" in t[:200].lower() and r.returncode == 3: say("asked too often, waiting"); time.sleep(62); return s.ask(name, **a)
        try: j = json.loads(t)
        except ValueError: j = None
        return r.returncode, t, j if isinstance(j, dict) else {}
    def answers(s, tag, asks):
        """a set of answers, kept as evidence; {name: text}"""
        d = {}
        for n, a in asks: c, t, j = s.ask(n, **a); d[n + (" " + json.dumps(a) if a else "")] = "[exit %d] %s" % (c, t)
        open(OUT + r"\answers-%s.txt" % tag, "w", encoding="utf8").write("\n\n".join("## %s\n%s" % x for x in d.items())); return d
    # ---- its window
    def windows(s):
        out = []
        @ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)
        def cb(h, _):
            pid = wt.DWORD(); u32.GetWindowThreadProcessId(h, ctypes.byref(pid))
            if pid.value == s.p.pid and u32.IsWindowVisible(h):
                b = ctypes.create_unicode_buffer(300); u32.GetWindowTextW(h, b, 300); r = wt.RECT(); u32.GetWindowRect(h, ctypes.byref(r)); out.append((h, b.value, (r.left, r.top, r.right, r.bottom)))
            return True
        u32.EnumWindows(cb, 0); return sorted(out, key=lambda w: -(w[2][2] - w[2][0]) * (w[2][3] - w[2][1]))
    def window(s): return next((h for h, t, r in s.windows() if r[2] - r[0] >= 700 and r[3] - r[1] >= 450), None)
    def open(s, page=None):
        if not s.window(): subprocess.Popen([s.exe], cwd=s.dir); until(s.window, 25); time.sleep(3)
        h = s.window()
        if not h: raise RuntimeError("the window didn't open")
        u32.SetForegroundWindow(h)
        for name in ("Got it",) if page and any(e[0] == "Got it" for e in tree(h)) else (): s.press(name)
        for name in page or (): s.press(name, left=True); time.sleep(1.5)
        return h
    def press(s, rx, types=None, left=False, secs=8, last=False, where=None, h=None):
        """left: the side bar and tabs; where(rect): only there"""
        def look(): return [e for e in tree(h or s.window()) if re.fullmatch(rx, e[0].strip()) and (types is None or e[1] in types) and (where is None or where(e[2]))]
        e = until(look, secs)
        if not e: raise RuntimeError("not on the page: %s; there is: %s" % (rx, sorted({x[0] for x in tree(h or s.window()) if x[0]})[:150]))
        e = sorted(e, key=lambda x: (x[2][0], x[2][1]))[0] if left else e[-1 if last else 0]; act(e); time.sleep(.6); return e
    def search(s, text):
        """Settings, its search box"""
        h = s.open(); e = [x for x in tree(h) if x[0] == "Search settings"]
        if not e: s.press("Settings", left=True); time.sleep(1.5); e = [x for x in tree(h) if x[0] == "Search settings"]
        try: e[0][3].GetValuePattern().SetValue(text)
        except Exception: click(e[0][2]); uia.SendKeys("{Ctrl}a" + text)
        time.sleep(1.5); return h

import uiautomation as uia
uia.SetGlobalSearchTimeout(5)
def tree(h, limit=3000):
    out = []
    try:
        for c, d in uia.WalkControl(uia.ControlFromHandle(h), True, 14):
            try: r = c.BoundingRectangle; out.append((c.Name or "", c.ControlTypeName, (r.left, r.top, r.right, r.bottom), c))
            except Exception: continue
            if len(out) >= limit: break
    except Exception as e: say("tree:", e)
    return out
def act(e):
    """the element's own action, as a screen reader presses it; else the mouse"""
    for f in (lambda: e[3].GetInvokePattern().Invoke(), lambda: e[3].GetLegacyIAccessiblePattern().DoDefaultAction()):
        try: f(); return
        except Exception: pass
    click(e[2])
def click(r): uia.Click((r[0] + r[2]) // 2, (r[1] + r[3]) // 2, waitTime=.05)
def dump(h, name): open(OUT + r"\tree-%s.txt" % name, "w", encoding="utf8").write("\n".join("%s | %s | %s" % e[:3] for e in tree(h)))

# ---------------------------------------------------------------- its files
def text(f):
    try: b = open(f, "rb").read()
    except OSError as e: return "UNREADABLE " + str(e)
    if b[:2] == b"\x1f\x8b": b = gzip.decompress(b)
    return b.decode("utf8", "replace")
def files(d): return {os.path.relpath(os.path.join(a, f), d): os.path.join(a, f) for a, _, n in os.walk(d) for f in n}
def holds(d, marks, but=()):
    """which files hold one of these words, with the first line that does"""
    r = {}
    for n, f in files(d).items():
        if n in but: continue
        t = text(f)
        for m in marks:
            if m.lower() in t.lower(): r.setdefault(n, []).append(next(l for l in t.splitlines() if m.lower() in l.lower())[:200])
    return r
def times(d, frm, to):
    """lines of the kept history whose own time lies between two moments: {file: [lines]}. history/<day>.csv has the day in its name."""
    r = {}
    for n, f in files(d).items():
        if not re.match(r"(history|ledger)\\", n) or not re.search(r"\.csv(\.gz)?$", n): continue
        day = re.match(r"history\\(\d{4}-\d\d-\d\d)", n)
        for l in text(f).splitlines():
            for m in ([re.match(r"(\d\d:\d\d(:\d\d)?)", l)] if day else re.finditer(r"(\d{4}-\d\d-\d\d)[T ](\d\d:\d\d(:\d\d)?)", l)):
                if not m: continue
                try: t = dt.datetime.fromisoformat((day.group(1) + " " + m.group(1)) if day else m.group(1) + " " + m.group(2))
                except ValueError: continue
                if frm <= t <= to: r.setdefault(n, []).append(l[:200]); break
    return r
def vdisk(letter="V", mb=1500):
    s = r"C:\amq\v.txt"; open(s, "w").write("create vdisk file=C:\\amq\\v.vhdx maximum=%d type=expandable\nselect vdisk file=C:\\amq\\v.vhdx\nattach vdisk\ncreate partition primary\nformat fs=ntfs quick label=SMALL\nassign letter=%s\n" % (mb, letter))
    r = subprocess.run(["diskpart", "/s", s], capture_output=True, text=True); os.path.exists(letter + ":\\") or say(r.stdout); return os.path.exists(letter + ":\\")
def fill(d, dirs, each, size=0):
    for i in range(dirs):
        p = "%s\\d%d\\s%d" % (d, i % 40, i); os.makedirs(p, exist_ok=True)
        for j in range(each):
            with open("%s\\f%d.dat" % (p, j), "wb") as f: size and f.write(b"x" * size)
def storage(app, letter="V"):
    """My PC > My storage, the drive's chip"""
    h = app.open(["My PC", MY_STORAGE]); until(lambda: any(re.fullmatch("[A-Z]:.*", e[0].strip()) for e in tree(h)), 15)
    if any(re.fullmatch(letter + ":.*", e[0].strip()) for e in tree(h)): app.press(letter + ":.*")   # the drive already chosen isn't among the pressable ones
    time.sleep(2); return h
def scan(app, letter="V"):
    """a walk of that drive, asked for by its button; one of another drive that began by itself is stopped first"""
    storage(app, letter); t = [e[0] for e in tree(app.window())]
    if "Stop" in t and any(re.match("Checking (?!%s:)" % letter, x) for x in t): note("a walk nobody asked for was running", [x for x in t if x.startswith("Checking")][:2]); app.press("Stop"); time.sleep(4); storage(app, letter)
    "Stop" in [e[0] for e in tree(app.window())] or app.press("(Scan now|Check again)")
def walked(app, letter="V"): f = app.data + "\\storage-%s.txt" % letter; return os.path.exists(f) and text(f)
MY_STORAGE = "(My storage|Storage)"
if JOB != "look": screen()
