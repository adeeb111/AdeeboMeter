"""Shared parts of the outside examiner: results, starting the program as a portable copy, UI Automation, Windows' own counters.
Nothing here calls the program's own tests. Clicks and reads go through Windows' UI Automation; numbers come from Windows."""
import ctypes, hashlib, json, os, platform, re, subprocess, sys, time
import ctypes.wintypes as wt
import psutil
os.environ.pop("PSModulePath", None)   # set by PowerShell 7 for itself: Windows PowerShell 5.1 started below it then misses its own commands

EXE_SRC = os.environ.get("AM_EXE", r"C:\amq\dl\AdeeboMeter.exe")
OUT = os.environ.get("AM_OUT", r"C:\amq\out")
os.makedirs(OUT, exist_ok=True)
T0 = time.time()

def say(*a):
    print(time.strftime("%H:%M:%S"), *a, flush=True)

class Results:
    def __init__(self, job):
        self.job, self.rows, self.notes = job, [], {}
        self.meta = {"job": job, "exe_sha256": sha(EXE_SRC), "exe_version": file_version(EXE_SRC), "build_commit": os.environ.get("AM_COMMIT", ""),
                     "windows": platform.version(), "edition": edition(), "screen": screen(), "scale_pct": scale(),
                     "cores": os.cpu_count(), "memory_gb": round(psutil.virtual_memory().total / 2**30, 1), "run": os.environ.get("GITHUB_RUN_ID", "")}
        self.save()
    def add(self, name, expected, got, ok, seconds=None):
        r = {"name": name, "expected": str(expected), "got": str(got)[:1500], "result": "pass" if ok is True else "fail" if ok is False else "not tested",
             "seconds": None if seconds is None else round(seconds, 2)}
        self.rows.append(r); say(r["result"].upper(), "|", name, "|", r["got"][:300]); self.save(); return ok
    def note(self, k, v):
        self.notes[k] = v; self.save()
    def save(self):
        with open(os.path.join(OUT, "results.json"), "w", encoding="utf8") as f:
            json.dump({"meta": self.meta, "checks": self.rows, "notes": self.notes}, f, indent=1, default=str)
    def finish(self):
        self.save(); n = {k: sum(r["result"] == k for r in self.rows) for k in ("pass", "fail", "not tested")}
        s = ["### %s: %d passed, %d failed, %d not tested" % (self.job, n["pass"], n["fail"], n["not tested"]), "",
             "commit `%s`, SHA256 `%s`, Windows %s, screen %s at %s%%" % (self.meta["build_commit"][:8], self.meta["exe_sha256"], self.meta["windows"], self.meta["screen"], self.meta["scale_pct"]),
             "", "| result | check | expected | got | s |", "|---|---|---|---|---|"]
        for r in self.rows:
            s.append("| %s | %s | %s | %s | %s |" % tuple([r["result"]] + [re.sub(r"[\r\n|]+", " ", x)[:220] for x in (r["name"], r["expected"], r["got"])] + ["" if r["seconds"] is None else r["seconds"]]))
        p = os.environ.get("GITHUB_STEP_SUMMARY")
        if p: open(p, "a", encoding="utf8").write("\n".join(s) + "\n")
        say(n); return 1 if n["fail"] else 0

def sha(p):
    try: return hashlib.sha256(open(p, "rb").read()).hexdigest()
    except OSError: return "?"
def ps(cmd, timeout=60):
    r = subprocess.run(["powershell", "-NoProfile", "-Command", cmd], capture_output=True, text=True, timeout=timeout)
    return (r.stdout + ("\n" + r.stderr if r.stderr.strip() else "")).strip()
def file_version(p): return ps("(Get-Item '%s').VersionInfo.FileVersion" % p)
def edition(): return ps("(Get-CimInstance Win32_OperatingSystem).Caption")
def screen():
    u = ctypes.windll.user32; u.SetProcessDPIAware(); return "%dx%d" % (u.GetSystemMetrics(0), u.GetSystemMetrics(1))
def scale():
    try: return round(ctypes.windll.user32.GetDpiForSystem() * 100 / 96)
    except AttributeError: return "?"

# ------------------------------------------------------------------ the program under test, as a portable copy
class App:
    """A portable copy (AdeeboMeter.portable beside it: its own data folder). settings=None is a first start with nothing chosen."""
    def __init__(self, folder, settings=None):
        self.dir = folder; os.makedirs(folder, exist_ok=True); self.exe = os.path.join(folder, "AdeeboMeter.exe")
        if not os.path.exists(self.exe):
            import shutil; shutil.copy(EXE_SRC, self.exe)
        open(os.path.join(folder, "AdeeboMeter.portable"), "a").close()
        self.cfg = os.path.join(folder, "AdeeboMeter.settings")
        if settings is not None: open(self.cfg, "w", encoding="utf8").write("\r\n".join(settings) + "\r\n")
        self.p = None
    def start(self, settle=25):
        self.p = psutil.Popen([self.exe], cwd=self.dir); time.sleep(settle)
        if not self.p.is_running(): raise RuntimeError("the program ended right after its start")
        return self
    def setting(self, key):
        try:
            for l in open(self.cfg, encoding="utf-8-sig", errors="replace"):
                if l.startswith(key + "="): return l.strip().split("=", 1)[1]
        except OSError: pass
        return None
    def settings_all(self, key):
        try: return [l.strip().split("=", 1)[1] for l in open(self.cfg, encoding="utf-8-sig", errors="replace") if l.startswith(key + "=")]
        except OSError: return []
    def open_window(self, wait=25):
        """The way a person does it: start the program again; the running copy opens its window."""
        subprocess.Popen([self.exe], cwd=self.dir); t = time.time()
        while time.time() - t < wait:
            w = self.window()
            if w: return w
            time.sleep(.3)
        return None
    def windows(self):
        """visible top windows of the program: (handle, title, rectangle), biggest first"""
        out = []; u = ctypes.windll.user32
        @ctypes.WINFUNCTYPE(ctypes.c_bool, wt.HWND, wt.LPARAM)
        def cb(h, _):
            pid = wt.DWORD(); u.GetWindowThreadProcessId(h, ctypes.byref(pid))
            if pid.value == self.p.pid and u.IsWindowVisible(h):
                b = ctypes.create_unicode_buffer(300); u.GetWindowTextW(h, b, 300); r = wt.RECT(); u.GetWindowRect(h, ctypes.byref(r))
                out.append((h, b.value, (r.left, r.top, r.right, r.bottom)))
            return True
        u.EnumWindows(cb, 0); return sorted(out, key=lambda w: -(w[2][2] - w[2][0]) * (w[2][3] - w[2][1]))
    def window(self):
        for h, t, r in self.windows():
            if r[2] - r[0] >= 700 and r[3] - r[1] >= 450: return h
        return None
    def close_window(self):
        h = self.window()
        if h: ctypes.windll.user32.PostMessageW(h, 0x10, 0, 0)
        t = time.time()
        while self.window() and time.time() - t < 15: time.sleep(.1)
        return not self.window()
    def quit(self):
        """ended hard: this examiner has no clean way to click the tray's Quit on every machine"""
        import glob, shutil
        for f in glob.glob(os.path.join(self.dir, "AdeeboMeter.log*")):   # the program's own log, as evidence
            App.logs = getattr(App, "logs", 0) + 1; shutil.copy(f, os.path.join(OUT, "log-%d-%s.txt" % (App.logs, os.path.basename(f).replace(".", "-"))))
        for q in psutil.process_iter(["exe"]):
            try:
                if (q.info["exe"] or "").lower().startswith(self.dir.lower()): q.kill()
            except psutil.Error: pass
        time.sleep(2)
    def gdi(self, flag=0):
        k = ctypes.windll.kernel32; k.OpenProcess.restype = wt.HANDLE; h = k.OpenProcess(0x400, False, self.p.pid)
        g = ctypes.windll.user32.GetGuiResources; g.argtypes = [wt.HANDLE, wt.DWORD]; n = g(h, flag); k.CloseHandle.argtypes = [wt.HANDLE]; k.CloseHandle(h); return n
    def reading(self):
        m = self.p.memory_info(); c = self.p.cpu_times()
        return {"t": round(time.time() - T0, 1), "private_mb": round(m.private / 2**20, 1), "ws_mb": round(m.wset / 2**20, 1), "handles": self.p.num_handles(),
                "threads": self.p.num_threads(), "gdi": self.gdi(0), "user": self.gdi(1), "cpu_s": round(c.user + c.system, 3)}
    def helpers(self):
        n = []
        for q in psutil.process_iter(["exe", "cmdline"]):
            try:
                if (q.info["exe"] or "").lower() == self.exe.lower() and "--mcp" in (q.info["cmdline"] or []): n.append(q.pid)
            except psutil.Error: pass
        return n

class Pulse:
    """does the window answer Windows? One empty message every 0.1 s; how long the longest answer took (what a person feels as a freeze)"""
    def __init__(self, app):
        import threading
        self.app, self.longest, self.over, self.stop = app, 0.0, [], False; self.th = threading.Thread(target=self.go, daemon=True); self.th.start()
    def go(self):
        f = ctypes.windll.user32.SendMessageTimeoutW; f.argtypes = [wt.HWND, wt.UINT, ctypes.c_size_t, ctypes.c_ssize_t, wt.UINT, wt.UINT, ctypes.c_void_p]; r = ctypes.c_size_t()
        while not self.stop:
            h = self.app.window()
            if h:
                t = time.time(); f(h, 0, 0, 0, 0, 30000, ctypes.byref(r)); d = time.time() - t; self.longest = max(self.longest, d)
                if d > 1: self.over.append([round(t - T0), round(d, 2)])
            time.sleep(.1)
    def end(self): self.stop = True; self.th.join(35); return round(self.longest, 2), self.over

def freezes(app):
    """what the program's own watchdog wrote: freezes of its message queue of 2 s and more"""
    try: return [l.strip()[:150] for l in open(os.path.join(app.dir, "AdeeboMeter.log"), encoding="utf-8-sig", errors="replace") if "window froze" in l]
    except OSError: return ["no log"]
class Clicks:
    """What a person feels: a real mouse click on one of two menu entries, then the time until that entry turns blue on the screen.
    (Pulse, above, only sees a window that is blocked outright: a .NET window that waits still answers sent messages.)"""
    def __init__(self, spots): self.spots, self.took, self.stop = spots, [], False
    def go(self, until):
        from PIL import ImageGrab
        def blue(r):
            x, y = r[0] + 6, (r[1] + r[3]) // 2; p = ImageGrab.grab((x, y, x + 1, y + 1)).getpixel((0, 0)); return p[2] > 150 and p[2] - p[0] > 80
        i = 0
        while not until() and not self.stop:
            r = self.spots[i % 2]; i += 1; t = time.time(); click(r)
            while not blue(r) and time.time() - t < 30: time.sleep(.02)
            self.took.append((round(t, 1), round(time.time() - t, 2))); time.sleep(.35)
        return self

def shot(name, app=None):
    try:
        from PIL import ImageGrab
        im = ImageGrab.grab(include_layered_windows=True); p = os.path.join(OUT, name + ".png"); im.save(p); return p
    except Exception as e: say("no picture", name, e)

# ------------------------------------------------------------------ UI Automation from outside
import uiautomation as uia
uia.SetGlobalSearchTimeout(5)

def tree(h, limit=4000):
    """every named element under a window: (name, type, rectangle, control)"""
    out = []; root = uia.ControlFromHandle(h)
    for c, d in uia.WalkControl(root, True, 14):
        try: r = c.BoundingRectangle; out.append((c.Name or "", c.ControlTypeName, (r.left, r.top, r.right, r.bottom), c))
        except Exception: continue
        if len(out) >= limit: break
    return out
def press(c):
    """the element's own action, as a screen reader presses it"""
    for f in (lambda: c.GetInvokePattern().Invoke(), lambda: c.GetLegacyIAccessiblePattern().DoDefaultAction()):
        try: f(); return True
        except Exception: pass
    return False
def click(rect):
    x, y = (rect[0] + rect[2]) // 2, (rect[1] + rect[3]) // 2; uia.Click(x, y, waitTime=0.05)

def find(h, name, types=None):
    return [e for e in tree(h) if e[0] == name and (types is None or e[1] in types)]

LEVELS = ["Off", "Look", "Look and run checks", "Act"]
class SettingsPage:
    """Settings > General > AI assistants, reached the way a person does: window, Settings, search box, the choice."""
    def __init__(self, app): self.app = app; self.cache = None
    def show(self):
        h = self.app.window() or self.app.open_window()
        if not h: raise RuntimeError("the window didn't open")
        if not find(h, "Search settings", ("EditControl",)):
            b = [e for e in tree(h) if e[0].strip().lower() in ("settings",)]
            if not b: raise RuntimeError("no Settings button: " + str(sorted({e[0] for e in tree(h) if e[0]})[:80]))
            press(b[0][3]); time.sleep(1.5)
        e = find(h, "Search settings", ("EditControl",))
        if not e: raise RuntimeError("Settings' search box not found")
        try: e[0][3].GetValuePattern().SetValue("mcp")
        except Exception: click(e[0][2]); uia.SendKeys("mcp")
        time.sleep(1.2); self.h = h; return h
    def option(self, level):
        t = tree(self.h); a = [e for e in t if e[0] == "Look and run checks"]
        if not a: raise RuntimeError("the AI assistants row isn't on the page: " + str(sorted({e[0] for e in t if e[0]})[:80]))
        y = a[0][2][1]; same = [e for e in t if e[0] == LEVELS[level] and abs(e[2][1] - y) < 12]
        if not same: raise RuntimeError("no choice " + LEVELS[level])
        return same[0]
    def ready(self, level):
        """finds the choice beforehand, so the click itself takes no time"""
        self.show(); self.cache = self.option(level); return self.cache
    def set(self, level, wait=8):
        c = self.cache if self.cache is not None and self.cache[0] == LEVELS[level] else None
        if c is None: self.show(); c = self.option(level)
        self.cache = None; t = time.time()
        if not press(c[3]): click(c[2])
        while self.app.setting("mcp") != str(level) and time.time() - t < wait: time.sleep(.05)
        if self.app.setting("mcp") != str(level): raise RuntimeError("the level didn't change: mcp=" + str(self.app.setting("mcp")))
        return t

def card(app, wait=20):
    """the approval card: its window handle, or None"""
    t = time.time()
    while time.time() - t < wait:
        for h, title, r in app.windows():
            if title == "AI assistant": return h
        time.sleep(.1)
    return None
def card_press(h, name):
    e = find(h, name)
    if not e: return False
    return press(e[0][3])

# ------------------------------------------------------------------ the command line
def tool(app, *args, timeout=200):
    t = time.time(); r = subprocess.run([app.exe, "--tool"] + list(args), capture_output=True, timeout=timeout)
    return r.returncode, r.stdout.decode("utf8", "replace").strip(), time.time() - t
def js(s):
    try: return json.loads(s)
    except Exception: return None
