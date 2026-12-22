"""The terminal half of "Agent Check": AdeeboMeter.exe --tool from six kinds of shell, driven from outside."""
import ctypes, glob, json, os, re, struct, subprocess, sys, threading, time
from lib import *
from pyclient import once, Ans
import story

R = Results("terminal"); app = App(r"C:\amq\term folder")   # a space in the path, as in many homes
W = r"C:\amq\shells"; os.makedirs(W, exist_ok=True); BASH = r"C:\Program Files\Git\bin\bash.exe"; PWSH = "pwsh"; last = [0.0]
def pace(n=1):
    """30 questions a minute is the documented limit for all together: this suite asks slower than that"""
    time.sleep(max(0, last[0] + 2.2 * n - time.time())); last[0] = time.time()
def guard(name):
    def d(f):
        try: f()
        except Exception as e: R.add(name, "runs to the end", "%s: %s" % (type(e).__name__, e), False)
    return d
def consoles():
    out = []; u = ctypes.windll.user32
    @ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)
    def cb(h, _):
        c = ctypes.create_unicode_buffer(60); u.GetClassNameW(ctypes.c_void_p(h), c, 60)
        if c.value in ("ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS") and u.IsWindowVisible(ctypes.c_void_p(h)): out.append(h)
        return True
    u.EnumWindows(cb, 0); return out
class Out:
    def __init__(self, code, out, err, sec): self.code, self.out, self.err, self.sec = code, out, err, sec
    def __repr__(self): return "exit %s, %.1f s, out %r, err %r" % (self.code, self.sec, self.out[:160], self.err[:120])
def run(cmd, timeout=200, **k):
    t = time.time(); r = subprocess.run(cmd, capture_output=True, timeout=timeout, cwd=W, **k); return Out(r.returncode, r.stdout, r.stderr, time.time() - t)
def write(name, text, enc="utf-8"):
    p = os.path.join(W, name); open(p, "w", encoding=enc, newline="\r\n" if not name.endswith(".sh") else "\n").write(text); return p
def pq(a): return "'" + a.replace("'", "''") + "'"
def in_shell(shell, args):
    """runs --tool <args> in that shell the documented way; what the shell itself holds afterwards is written to a UTF-8 file"""
    f = os.path.join(W, "got.txt"); c = os.path.join(W, "code.txt")
    for x in (f, c):
        if os.path.exists(x): os.remove(x)
    e = app.exe
    if shell in ("powershell51", "pwsh7"):
        esc = (lambda a: a.replace('"', '\\"')) if shell == "powershell51" else (lambda a: a)   # 5.1 hands a quote on only when it is escaped
        s = write("t.ps1", "$t = & %s --tool %s | Out-String\r\n[IO.File]::WriteAllText(%s, $t, (New-Object Text.UTF8Encoding $false))\r\n[IO.File]::WriteAllText(%s, \"$LASTEXITCODE\")\r\n" % (pq(e), " ".join(pq(esc(a)) for a in args), pq(f), pq(c)), "utf-8-sig")
        o = run([("powershell" if shell == "powershell51" else PWSH), "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", s])
    elif shell == "cmd":
        q = lambda a: '"' + a.replace("%", "%%").replace('"', '\\"') + '"'
        s = write("t.cmd", "@echo off\nchcp 65001 >nul\n\"%s\" --tool %s > \"%s\"\n(echo %%errorlevel%%)>\"%s\"\n" % (e, " ".join(q(a) for a in args), f, c)); o = run(["cmd", "/c", s])
    elif shell == "gitbash":
        q = lambda a: "'" + a.replace("'", "'\\''") + "'"
        s = write("t.sh", "MSYS_NO_PATHCONV=1 %s --tool %s > got.txt\necho $? > code.txt\n" % (q(e.replace("\\", "/")), " ".join(q(a) for a in args))); o = run([BASH, "t.sh"])
    elif shell == "python": o = run([e, "--tool"] + args); open(f, "wb").write(o.out); open(c, "w").write(str(o.code))
    elif shell == "node":
        s = write("t.mjs", "import{spawnSync}from'child_process';import fs from'fs';const r=spawnSync(process.argv[2],['--tool',...JSON.parse(process.argv[3])]);fs.writeFileSync('got.txt',r.stdout);fs.writeFileSync('code.txt',''+r.status);process.stderr.write(r.stderr)")
        o = run(["node", s, e, json.dumps(args)])
    raw = open(f, "rb").read() if os.path.exists(f) else b""; code = open(c).read().strip() if os.path.exists(c) else "none"
    return Out(int(code) if code.lstrip("-").isdigit() else None, raw, o.err, o.sec)
SHELLS = ["powershell51", "pwsh7", "cmd", "gitbash", "python", "node"]
def T(b): return b.decode("utf-8-sig", "replace").strip()
def bare(o):
    """an answer without the parts that say when it was given"""
    if isinstance(o, dict): return {k: bare(v) for k, v in o.items() if k not in ("trust", "answered_at", "measured_at", "time", "newest_reading_seconds_ago", "age_seconds")}
    return [bare(x) for x in o] if isinstance(o, list) else o

@guard("program not started yet")
def _():
    a = [in_shell(s, ["status", "--json"]) for s in SHELLS]; R.add("not running: exit code 3 and a clear message in every shell", "3, JSON that says it isn't running", [(s, x.code, T(x.out)[:110]) for s, x in zip(SHELLS, a)], all(x.code == 3 and isinstance(js(T(x.out)), dict) and "open AdeeboMeter" in T(x.out) for x in a), max(x.sec for x in a))
app.start(45)
@guard("access off")
def _():
    a = []
    for s in SHELLS: pace(); a.append(in_shell(s, ["status", "--json"]))
    R.add("access off: exit code 1 and where to turn it on, in every shell", "1, JSON naming the setting", [(s, x.code, T(x.out)[:110]) for s, x in zip(SHELLS, a)], all(x.code == 1 and isinstance(js(T(x.out)), dict) and "AI assistants" in T(x.out) for x in a))
SettingsPage(app).set(2); shot("level-2"); app.close_window()

@guard("same answer")
def _():
    got = {}
    for s in SHELLS: pace(); got[s] = in_shell(s, ["capabilities", "tool=incidents", "--json"])
    first = bare(js(T(got["python"].out))); R.note("same_answer", {s: repr(x) for s, x in got.items()})
    R.add("the same question gives the same answer in all six shells", "identical, exit 0", {s: [x.code, "same" if first and bare(js(T(x.out))) == first else "different: " + T(x.out)[:200]] for s, x in got.items()}, first is not None and all(x.code == 0 and bare(js(T(x.out))) == first for x in got.values()))
    x = got["python"]; R.add("valid JSON alone on standard output, no byte order mark, nothing on standard error", "one JSON object", "starts %r, ends %r, error text %r" % (x.out[:12], x.out[-12:], x.err[:100]), x.out[:1] == b"{" and js(T(x.out)) is not None and x.err == b"")
@guard("exit codes")
def _():
    rows = []
    for want, a in ((0, ["status"]), (1, ["flush_dns"]), (2, ["nosuch"]), (2, ["recent_events", "hours=abc"])):
        for s in SHELLS: pace(); x = in_shell(s, a); rows.append([s, a[0], want, x.code])
    R.add("documented exit codes 0, 1 and 2 in every shell", "as documented", [r for r in rows if r[2] != r[3]] or "24 of 24 right", all(r[2] == r[3] for r in rows))
    pace(); o = run([app.exe, "--tool", "nosuch", "--json"]); R.add("an error is written to standard error, not standard output", "error on standard error (asked for by the release list; the public page doesn't say where)", repr(o), o.err != b"" and o.out == b"")
    pace(); o = run([app.exe, "--tool", "help"]); p = run([app.exe, "--tool", "--help"]); R.add("--tool help and --tool --help list the questions", "the list with exit codes", [o.code, len(o.out), p.code, T(o.out)[:200]], o.code == p.code == 0 and o.out == p.out and b"exit code" in o.out)
    pace(); o = run([app.exe, "--help"], timeout=40); time.sleep(3); shot("exe-help"); R.add("AdeeboMeter.exe --help says how to use the command line", "a help text", repr(o) + ", window opened: %s" % bool(app.window()), len(o.out) > 100); app.close_window()
@guard("special characters")
def _():
    base = 'caf\u00e9 Z\u00fcrich \u6771\u4eac \u0645\u0631\u062d\u0628\u0627 "two words" & 100% ^caret it\'s <a> | b;$HOME `x` '
    sent = {}
    for s in SHELLS: pace(); sent[s] = in_shell(s, ["mark_timeline", "text=" + base + s])
    pace(); raw = run([app.exe, "--tool", "differences", "hours=1", "--json"]); ev = json.dumps(js(T(raw.out)), ensure_ascii=False); evs = [str(v) for e in (js(T(raw.out)) or {}).get("changes", []) for v in (e.values() if isinstance(e, dict) else [e])]
    bad = {s: [v[:160] for v in evs if s in v] or ("not there, exit %s: %s" % (sent[s].code, T(sent[s].out)[:160])) for s in SHELLS if not any(base + s in v for v in evs)}
    R.add("quotes, spaces, & % ^ | < > ; $ and non-English letters in an input arrive unchanged from every shell", "the same text in the history, six times", bad or "6 of 6", not bad); R.note("history_after_marks", ev[:6000])
    got = {}
    for s in SHELLS: pace(); got[s] = T(in_shell(s, ["differences", "hours=1"]).out)
    bad = {s: re.findall(r".{0,20}two words.{0,10}", t)[:1] or t[:160] for s, t in got.items() if "Z\u00fcrich \u6771\u4eac \u0645\u0631\u062d\u0628\u0627" not in t}
    R.add("non-English letters in an answer are read right in every shell (the documented command)", "Z\u00fcrich \u6771\u4eac \u0645\u0631\u062d\u0628\u0627", bad or "6 of 6", not bad)
@guard("pipes and files")
def _():
    e = app.exe; r = {}
    pace(); r["5.1 | ConvertFrom-Json"] = run(["powershell", "-NoProfile", "-Command", "(& '%s' --tool status --json | ConvertFrom-Json).app" % e])
    pace(); r["7 | ConvertFrom-Json"] = run([PWSH, "-NoProfile", "-Command", "(& '%s' --tool status --json | ConvertFrom-Json).app" % e])
    pace(); r["cmd | python -m json.tool"] = run(["cmd", "/c", write("p1.cmd", "@\"%s\" --tool status --json | python -X utf8 -m json.tool\n" % e)])
    pace(); r["cmd | findstr"] = run(["cmd", "/c", write("p2.cmd", "@\"%s\" --tool status --json | findstr verdict\n" % e)])
    pace(); write("p3.sh", "'%s' --tool status --json | python -X utf8 -m json.tool\n" % e.replace("\\", "/")); r["bash | python -m json.tool"] = run([BASH, "p3.sh"])
    ok = {k: x.code == 0 and b"AdeeboMeter 1.1.9" in x.out for k, x in r.items()}; R.add("works in pipes: ConvertFrom-Json, python -m json.tool, findstr", "5 of 5", {k: repr(r[k]) for k in ok if not ok[k]} or "5 of 5", all(ok.values()))
    f = {}
    pace(); run(["powershell", "-NoProfile", "-Command", "& '%s' --tool status --json > f51.json" % e]); pace(); run([PWSH, "-NoProfile", "-Command", "& '%s' --tool status --json > f7.json" % e])
    pace(); run(["cmd", "/c", write("p4.cmd", "@\"%s\" --tool status --json > fcmd.json\n" % e)]); pace(); write("p5.sh", "'%s' --tool status --json > fbash.json\n" % e.replace("\\", "/")); run([BASH, "p5.sh"])
    for n in ("f51", "f7", "fcmd", "fbash"):
        p = os.path.join(W, n + ".json"); b = open(p, "rb").read() if os.path.exists(p) else b""; t = b.decode("utf-16" if b[:2] == b"\xff\xfe" else "utf-8-sig", "replace"); f[n] = isinstance(js(t), dict) or "%d bytes: %r" % (len(b), b[:80])
    for n, sh in (("f51b", "powershell"), ("f7b", PWSH)): pace(); run([sh, "-NoProfile", "-Command", "& '%s' --tool status --json | Out-String | Set-Content -Encoding UTF8 %s.json" % (e, n)])
    f2 = {n: isinstance(js(T(open(os.path.join(W, n + ".json"), "rb").read())), dict) for n in ("f51b", "f7b")}; R.add("written to a file with the documented | Out-String in PowerShell 5.1 and 7", "2 files with the whole JSON", f2, all(f2.values()))
    R.add("redirected to a file (>) in PowerShell 5.1, 7, cmd and Git Bash", "4 files with the whole JSON", f, all(v is True for v in f.values()))
@guard("no console window, early reader")
def _():
    b = open(app.exe, "rb").read(4096); pe = struct.unpack_from("<I", b, 0x3c)[0]; sub = struct.unpack_from("<H", b, pe + 24 + 68)[0]
    before = len(consoles()); pace(); p = subprocess.Popen([app.exe, "--tool", "list_checks"], stdout=subprocess.PIPE, creationflags=8); seen = 0; t = time.time()
    while time.time() - t < 2: seen = max(seen, len(consoles()) - before); time.sleep(.05)
    p.stdout.read(); p.wait(20); R.add("started by a program without a console: no console window appears", "window program, 0 new console windows", "subsystem %d, %d new" % (sub, seen), sub == 2 and seen <= 0)
    rows = []
    for _ in range(5):
        pace(); p = subprocess.Popen([app.exe, "--tool", "list_checks"], stdout=subprocess.PIPE, stderr=subprocess.PIPE); p.stdout.read(10); p.stdout.close(); t = time.time()
        try: p.wait(20); rows.append([p.returncode, round(time.time() - t, 1), p.stderr.read()[:200].decode("utf8", "replace")])
        except subprocess.TimeoutExpired: p.kill(); rows.append(["still running after 20 s"])
    wer = [q.name() for q in psutil.process_iter() if q.name().lower() == "werfault.exe"]; crash = ps("(Get-WinEvent -FilterHashtable @{LogName='Application';ProviderName='.NET Runtime','Application Error';StartTime=(Get-Date).AddMinutes(-3)} -ErrorAction SilentlyContinue | Where-Object Message -match AdeeboMeter | Measure-Object).Count")
    R.add("a reader that closes after 10 bytes: the command ends quietly", "ends within 20 s, no crash recorded by Windows, 5 times", {"exits": rows, "crash_windows": wer, "crashes_in_event_log": crash}, all(len(r) == 3 for r in rows) and not wer and crash.strip() == "0")
@guard("two terminals")
def _():
    pace(4); res = []; th = [threading.Thread(target=lambda n=n: res.append(run([app.exe, "--tool", "run_check", "id=dig", "inputs=" + n]))) for n in ("example.com", "example.org")]; [t.start() for t in th]; [t.join() for t in th]
    R.add("two terminals ask for a check at the same moment", "two answers, exit 0", res, len(res) == 2 and all(x.code == 0 and js(T(x.out)) for x in res), max(x.sec for x in res))
CTRL = "import ctypes,sys,time\nk=ctypes.windll.kernel32\nk.FreeConsole()\nassert k.AttachConsole(int(sys.argv[1]))\nk.SetConsoleCtrlHandler(None,True)\nprint(k.GenerateConsoleCtrlEvent(0,0))\ntime.sleep(1)\n"
@guard("Ctrl+C")
def _():
    write("ctrlc.py", CTRL); rows = []; e = app.exe
    ways = {"powershell51": ["powershell", "-NoProfile", "-Command", "& '%s' --tool run_check id=ping 'inputs=1.1.1.1|600|100' | Out-String" % e], "pwsh7": [PWSH, "-NoProfile", "-Command", "& '%s' --tool run_check id=ping 'inputs=1.1.1.1|600|100' | Out-String" % e],
            "cmd": ["cmd", "/c", write("c1.cmd", "@\"%s\" --tool run_check id=ping \"inputs=1.1.1.1|600|100\" > c1.txt\n" % e)], "gitbash": [BASH, "-c", "'%s' --tool run_check id=ping 'inputs=1.1.1.1|600|100' > c2.txt" % e.replace("\\", "/")]}
    for n, cmd in ways.items():
        pace(2); si = subprocess.STARTUPINFO(); si.dwFlags = 1; si.wShowWindow = 7; p = subprocess.Popen(cmd, cwd=W, creationflags=subprocess.CREATE_NEW_CONSOLE, startupinfo=si); time.sleep(9)
        tools = [q.pid for q in psutil.process_iter(["cmdline"]) if "--tool" in (q.info["cmdline"] or []) and "run_check" in (q.info["cmdline"] or [])]; kids = psutil.Process(p.pid).children(recursive=True) if p.poll() is None else []
        c = run([sys.executable, "ctrlc.py", str(p.pid)]); t = time.time()
        while time.time() - t < 45 and any(psutil.pid_exists(x) for x in tools): time.sleep(.2)
        gone = time.time() - t; left = [x for x in tools if psutil.pid_exists(x)]
        try: code = p.wait(10)
        except subprocess.TimeoutExpired: code = "shell still running"
        pace(); u = time.time()
        try: q = run([e, "--tool", "run_check", "id=dig", "inputs=example.com"], timeout=75); nxt = [q.code, round(q.sec, 1), T(q.out)[:100]]
        except subprocess.TimeoutExpired: nxt = [None, 75.0, "no answer in 75 s"]
        rows.append({"shell": n, "was_running": len(tools), "signal": T(c.out) or T(c.err)[-120:], "command_gone_s": round(gone, 1), "left_running": len(left), "shell_exit": code, "next_check": nxt}); say(rows[-1])
        for x in left:
            try: psutil.Process(x).kill()
            except psutil.Error: pass
        for k in kids + ([psutil.Process(p.pid)] if p.poll() is None else []):
            try: k.kill()
            except psutil.Error: pass
        app.quit(); app.start(45); app.close_window()
    R.note("ctrl_c", rows)
    R.add("Ctrl+C in the middle of a check: nothing is left running", "the command ends within 5 s in every shell", [(r["shell"], r["was_running"], r["command_gone_s"], r["left_running"], r["shell_exit"]) for r in rows], all(r["was_running"] and not r["left_running"] and r["command_gone_s"] <= 5 for r in rows))
    R.add("Ctrl+C: the check itself stops too, so the next one doesn't wait for it", "the next check answers within 15 s (the stopped one is a 600-packet ping)", [(r["shell"], r["next_check"]) for r in rows], all(r["next_check"][0] == 0 and r["next_check"][1] <= 15 for r in rows))
@guard("MCP and terminal agree")
def _():
    time.sleep(62); qs = [("capabilities", {"tool": "verify"}), ("list_checks", {"find": "dns", "brief": True}), ("history_day", {"date": time.strftime("%Y-%m-%d"), "limit": 5}), ("devices_and_drivers", {}), ("run_check", {"id": "subnet", "inputs": ["10.20.30.40/27"]}), ("flow_list", {}), ("parts", {}), ("status", {}), ("hardware_now", {})]
    bad, n = {}, 0; m = once(app.exe, *qs); time.sleep(5)
    for (name, a), x in zip(qs, m):
        pace(); y = run([app.exe, "--tool", name] + ["%s=%s" % (k, "|".join(v) if isinstance(v, list) else str(v).lower() if isinstance(v, bool) else v) for k, v in a.items()] + ["--json"]); p, q = bare(js(x.text)), bare(js(T(y.out)))
        if name == "status" and p and q: p, q = [dict(app=z["app"], net=z["network"], path=sorted(z["path"])) for z in (p, q)]
        if name == "hardware_now" and p and q: p, q = [dict(cpu=z["processor"]["Processor"], slots=z["memory"]["Slots"], board=z["board_and_power"], disks=sorted(z["disks"])) for z in (p, q)]
        n += 1
        if p is None or p != q: bad[name] = [json.dumps(p)[:300], json.dumps(q)[:300]]
    R.add("the same question over MCP and over the terminal gives the same facts", "%d of %d equal, apart from times" % (n, n), bad or "%d of %d" % (n, n), not bad)
@guard("documented commands")
def _():
    time.sleep(30); o = {}
    for line in ("capabilities", "diagnose family=net", 'what_happened when="%s"' % time.strftime("%Y-%m-%d %H:%M"), "help incidents", "list_checks find=dns brief=true", "list_checks id=dig"):
        pace(); x = run(["powershell", "-NoProfile", "-Command", "$am = '%s'; & $am --tool %s | Out-String -Width 9999999; exit $LASTEXITCODE" % (app.exe, line)]); o[line] = [x.code, js(x.out.decode("oem", "replace")) is not None or T(x.out)[:200], round(x.sec, 1)]
    R.add("the commands on the public page work as printed in Windows PowerShell 5.1", "exit 0 and JSON", o, all(v[0] == 0 and v[1] is True for v in o.values()))
@guard("story over the terminal")
def _():
    app.quit(); app.start(60)
    def ask(n, a): pace(); x = run([app.exe, "--tool", n] + ["%s=%s" % (k, "|".join(v) if isinstance(v, list) else v) for k, v in a.items()]); return Ans(x.code == 0, T(x.out), x.sec)
    story.tell(R, "the terminal", ask)
@guard("Claude Code connects")
def _():
    i = run("npm install --no-audit --no-fund --prefix C:\\amq\\cc @anthropic-ai/claude-code", shell=True); cl = r"C:\amq\cc\node_modules\.bin\claude.cmd"
    a = run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", "& '%s' mcp add --scope user adeebometer '--' '%s' --mcp; & '%s' mcp list" % (cl, app.exe, cl)], timeout=120); t = T(a.out)
    try: c = json.load(open(os.path.expanduser("~/.claude.json"), encoding="utf8"))["mcpServers"]["adeebometer"]
    except (OSError, KeyError, ValueError): c = None
    R.add("Claude Code takes the documented command in Windows PowerShell 5.1", "command = the program, args = --mcp", c or t[-300:], (c.get("command") == app.exe and c.get("args") == ["--mcp"]) if c else (False if os.path.exists(cl) else None), a.sec)
    R.add("Claude Code's own connection", "Connected", t[-200:], True if "onnected" in t and "ailed" not in t else None)   # it checks only in a folder a person said they trust
app.quit(); sys.exit(R.finish())
