"""9. Screen scales at the smallest window. 7. A kept-results file near its limit. 8. No network; a standard account."""
from life import *
sys.path.insert(0, HERE)
def big():
    """kept pages of nearly the size one may have, up to just under the 6 MB the file may be; then the program adds its own"""
    A = App(r"C:\amq\big", softhour=-1, softmin=10); f = A.data + r"\tool-results.json"; at = (dt.datetime.now() - dt.timedelta(hours=2)).strftime("%Y-%m-%dT%H:%M:%S.0000000") + "+00:00"
    body = json.dumps({"Rows": [["0", "row %d" % i, "a kept value"] for i in range(9000)]}); ids = ["page:zzkept%d" % i for i in range(30)]; ents = []
    for i in ids:
        e = {"id": i, "rule": 1, "key": "", "at": at, "rows": [[body[:390000]]]}
        if len(json.dumps(ents + [e])) > 5950000: break
        ents.append(e)
    json.dump(ents, open(f, "w")); names = [e["id"] for e in ents]; size0 = os.path.getsize(f); has = lambda: [n for n in names if n in text(f)] if os.path.exists(f) else []
    A.start(); until(lambda: "soft run: " in A.log(), 420, 5); time.sleep(8); note("kept file: before, with the program's own answers", (size0, os.path.getsize(f), len(has()), len(names))); A.quit(); n1 = len(has()); s1 = os.path.getsize(f); own = lambda: sorted(set(re.findall(r'"id":\s*"([^"]+)"', text(f))) - set(names)); o1 = own()
    A.start(); time.sleep(5); A.open(["My PC", "PC Care"]); time.sleep(3); shot("big-pc-care"); until(lambda: "soft run: " in A.log().split("Start ")[-1], 60, 5); A.quit(); n2 = len(has()); o2 = own(); note("log", [l for l in A.log().splitlines() if "tool memory" in l][-6:])
    check("kept pages near the limit survive a restart", "all %d pages, and the program's own %d answers" % (len(names), len(o1)), {"file before": size0, "after the first close": (n1, s1, len(o1)), "after the restart": (n2, os.path.getsize(f), len(o2)), "own gone": sorted(set(o1) - set(o2))[:8]}, n1 == n2 == len(names) and not set(o1) - set(o2))

# ---------------------------------------------------------------- the screen's scale, the way Settings > Display sets it
class LUID(ctypes.Structure): _fields_ = [("lo", wt.DWORD), ("hi", wt.LONG)]
def path():
    np, nm = wt.UINT(), wt.UINT(); u32.GetDisplayConfigBufferSizes(2, ctypes.byref(np), ctypes.byref(nm)); p, m = (ctypes.c_byte * (72 * np.value))(), (ctypes.c_byte * (64 * nm.value))(); r = u32.QueryDisplayConfig(2, ctypes.byref(np), p, ctypes.byref(nm), m, None); a = bytes(p)
    return r, LUID.from_buffer_copy(a[0:8]), int.from_bytes(a[8:12], "little")
SC = [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500]
class Get(ctypes.Structure): _fields_ = [("type", ctypes.c_int), ("size", wt.UINT), ("a", LUID), ("id", wt.UINT), ("lo", ctypes.c_int), ("cur", ctypes.c_int), ("hi", ctypes.c_int)]
class Set(ctypes.Structure): _fields_ = [("type", ctypes.c_int), ("size", wt.UINT), ("a", LUID), ("id", wt.UINT), ("rel", ctypes.c_int)]
def scale(pct=None):
    r, a, i = path(); g = Get(-3, ctypes.sizeof(Get), a, i); u32.DisplayConfigGetDeviceInfo(ctypes.byref(g)); rec = -g.lo; now_ = SC[rec + g.cur]; can = SC[:rec + g.hi + 1]
    if pct is None: return now_, can
    s = Set(-4, ctypes.sizeof(Set), a, i, SC.index(pct) - rec); e = u32.DisplayConfigSetDeviceInfo(ctypes.byref(s)); time.sleep(4); return e, scale()[0]
def modes():
    class DM(ctypes.Structure): _fields_ = [("n", wt.WCHAR * 32), ("v", wt.WORD), ("dv", wt.WORD), ("size", wt.WORD), ("x", wt.WORD), ("fields", wt.DWORD), ("u", ctypes.c_byte * 16), ("s", ctypes.c_short * 5), ("form", wt.WCHAR * 32), ("lp", wt.WORD), ("bpp", wt.DWORD), ("w", wt.DWORD), ("h", wt.DWORD), ("r", ctypes.c_byte * 40)]
    l, i = {}, 0; d = DM(); d.size = ctypes.sizeof(DM)
    while u32.EnumDisplaySettingsW(None, i, ctypes.byref(d)): l[(d.w, d.h)] = i; i += 1
    note("screen sizes", sorted(l)); return l, d, u32
PAGES = {"home": ["Home"], "ai": ["AI & Agents"], "storage": ["My PC", "My storage"], "security": ["My Security"], "settings": ["Settings"], "data-by-app": ["My Internet", "Internet traffic"]}
def scales():
    l, d, _ = modes(); best = max(l, key=lambda x: x[0] * x[1]); u32.EnumDisplaySettingsW(None, l[best], ctypes.byref(d)); d.fields = 0x180000; note("screen set", (best, u32.ChangeDisplaySettingsW(ctypes.byref(d), 0))); time.sleep(3); note("scale now, possible", scale()); A = App(r"C:\amq\look"); cl = program("claude", mb=100, cpu=20)
    for s in (100, 125, 150, 175, 200):
        r = scale(s)
        if r[1] != s: check("scale %d %%" % s, "Windows takes it", r, None); continue
        A.start(12); h = A.open(); u32.ShowWindow(h, 9); time.sleep(.5); u32.SetWindowPos(h, 0, 0, 0, 200, 200, 0x14); time.sleep(2); b = wt.RECT(); u32.GetWindowRect(h, ctypes.byref(b)); dpi = u32.GetDpiForWindow(h); note("%d %%: the smallest window" % s, ((b.right - b.left, b.bottom - b.top), "dpi", dpi))
        for name, way in PAGES.items():
            try: [(A.press(w, left=True), time.sleep(1.2)) for w in way]
            except RuntimeError as e: note("%d %% %s: a step isn't there" % (s, name), str(e)[:900])
            time.sleep(1.5); im = shot("full"); f = "scale-%d-%s" % (s, name); u32.GetWindowRect(h, ctypes.byref(b)); im and im.crop((max(0, b.left), max(0, b.top), b.right, b.bottom)).save(OUT + "\\" + f + ".png"); t = tree(h); dump(h, f); W = (b.left, b.top, b.right, b.bottom)
            c = [(e[0], e[2]) for e in t if e[1] in ("ButtonControl", "CheckBoxControl", "RadioButtonControl", "TabItemControl", "HyperlinkControl", "EditControl", "ComboBoxControl", "SplitButtonControl", "ListItemControl") and e[2][2] > e[2][0] and e[2][3] > e[2][1]]
            out = [x for x in c if (x[1][0] < W[0] - 2 or x[1][2] > W[2] + 2) and x[1][3] > W[1] and x[1][1] < W[3]]; lap = []
            for i, x in enumerate(c):
                for y in c[i + 1:]:
                    q, z = x[1], y[1]; ox, oy = min(q[2], z[2]) - max(q[0], z[0]), min(q[3], z[3]) - max(q[1], z[1]); small = min((q[2] - q[0]) * (q[3] - q[1]), (z[2] - z[0]) * (z[3] - z[1])); inside = (q[0] >= z[0] - 2 and q[1] >= z[1] - 2 and q[2] <= z[2] + 2 and q[3] <= z[3] + 2) or (z[0] >= q[0] - 2 and z[1] >= q[1] - 2 and z[2] <= q[2] + 2 and z[3] <= q[3] + 2)
                    if ox > 3 and oy > 3 and not inside and ox * oy > small * .08: lap.append((x, y))
            check("scale %d %%, %s: what can be pressed" % (s, name), "inside the window's width, none over another", {"cut off": out[:8], "overlapping": lap[:6], "elements": len(c)}, bool(c) and not out and not lap)
        A.quit()
    os.path.exists(OUT + r"\full.png") and os.remove(OUT + r"\full.png"); scale(100); end(cl)

ASK = [("status", {}), ("my_internet", {}), ("whats_wrong", {}), ("where_is_the_break", {}), ("hardware_now", {}), ("gpu_now", {}), ("agents", {}), ("agent_passport", {}), ("workload_plan", {}), ("readiness", {}), ("snapshot", {}), ("networks", {}), ("compare", {"metric": "internet_ms"}), ("compare", {"metric": "cpu"}), ("devices_and_drivers", {}), ("security_events", {}), ("pc_report", {}), ("diagnose", {"family": "pc"}), ("diagnose", {"family": "net"})] + [("run_check", {"id": i}) for i in ("disk", "pressure", "crash", "bsod", "pcsecure", "drivers", "winupdate", "svcfail", "startup", "endurance", "gateway", "dupip", "pcwhy", "events", "speedtest", "mtu")]
def offline():
    A = App(r"C:\amq\offline"); A.start(30); subprocess.Popen(["powershell", "-NoProfile", "-Command", "Start-Sleep 540; Get-NetAdapter | Enable-NetAdapter -Confirm:$false"])
    try:
        note("adapters off", ps("Get-NetAdapter -Physical | Disable-NetAdapter -Confirm:$false; Get-NetAdapter | select Name,Status | ft")); time.sleep(75); r = A.answers("offline", ASK); [(A.open(p), time.sleep(2.5), shot("offline-" + n)) for n, p in (("home", ["Home"]), ("traffic", ["My Internet", "Internet traffic"]), ("break", ["My Internet", "Where's the break\\?"]))]
        A.quit(); A.start(60); r2 = A.answers("offline-from-the-start", ASK[:14]); A.open(["Home"]); time.sleep(2); shot("offline-started-home")
    finally: note("adapters on", ps("Get-NetAdapter | Enable-NetAdapter -Confirm:$false; Start-Sleep 20; Test-NetConnection 1.1.1.1 -Port 443 -InformationLevel Quiet"))
    A.quit()
    for tag, x in (("offline", r), ("started offline", r2)):
        s = x["snapshot"]; m = json.loads(s.split("] ", 1)[1]).get("measures", {}); check(tag + ": a snapshot's internet numbers", "none, or 100 % lost; never 0 ms or 0 % lost", m, not any(v == 0 for k, v in m.items() if re.search("internet|dns|router", k)))
        check(tag + ": status says there is no connection", "offline / no connection", x["status"][:900], bool(re.search(r"offline|no (internet|network|connection)|not connected|disconnected|unplugged|isn't connected|no adapter", x["status"], re.I)))
        note(tag + ": what's wrong", x["whats_wrong"][:1200])
def standard():
    """a standard Windows account made for this run on this throwaway machine"""
    import secrets; pw = secrets.token_urlsafe(16) + "aA1!"; r = subprocess.run(["net", "user", "lifestd", pw, "/add"], capture_output=True, text=True); d = r"C:\amq\std"; A = App(d); subprocess.run(["icacls", d, "/grant", "lifestd:(OI)(CI)F", "/T"], capture_output=True); o = d + r"\out"; os.makedirs(o, exist_ok=True)
    open(d + r"\asks.json", "w").write(json.dumps(ASK)); shutil.copy(HERE + r"\std.py", d); env = os.environ.copy(); env["LIFE_PW"] = pw
    r = subprocess.run(["powershell", "-NoProfile", "-Command", "$c = New-Object Management.Automation.PSCredential('lifestd', (ConvertTo-SecureString $env:LIFE_PW -AsPlainText -Force)); Remove-Item Env:LIFE_PW; $p = Start-Process '%s' -ArgumentList '%s' -WorkingDirectory '%s' -Credential $c -PassThru; if (-not $p.WaitForExit(600000)) { 'too long'; Stop-Process $p -Force }; 'exit ' + $p.ExitCode" % (sys.executable, d + r"\std.py", d)], capture_output=True, text=True, env=env, timeout=700); note("standard account run", (r.stdout + r.stderr)[-600:])
    for f in os.listdir(o): shutil.copy(o + "\\" + f, OUT + r"\std-" + f)
    if not os.path.exists(o + r"\answers.json"): check("a standard account runs it", "answers", r.stdout + r.stderr, None); return
    std = json.load(open(o + r"\answers.json", encoding="utf8")); note("who", std["who"]); check("a standard account: the program runs and answers", "status", std["answers"]["status {}"][:200], std["answers"]["status {}"].startswith("[exit 0]") and "S-1-5-32-544" not in std["who"])
    A.start(40); adm = A.answers("admin", ASK); A.quit(); diff = {}
    for k, v in adm.items():
        w = std["answers"].get(k if "{" in k else k + " {}", ""); a_, b_ = ([l.strip() for l in x.splitlines() if l.strip()] for x in (v, w)); diff[k] = {"only as admin": [l for l in a_ if l not in b_][:12], "only as standard": [l for l in b_ if l not in a_][:12]}
    json.dump(diff, open(OUT + r"\std-against-admin.json", "w", encoding="utf8"), indent=1, ensure_ascii=False); note("what Windows itself refuses that account", std["windows"])
part(scales); part(big); part(standard); part(offline); finish()
