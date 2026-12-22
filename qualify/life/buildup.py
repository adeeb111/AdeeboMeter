"""Does anything build up? An hour (not 72 hours): thousands of short-lived programs with names of their own, many connections, the
network off and on, first with the window closed, then open on Home, then on My Internet. Read from outside, once a minute."""
from life import *
import csv, socket, socketserver
HOUR = {"closed": 27, "home": 15, "my internet": 15}; go = True; count = {"programs": 0, "connections": 0, "network off": 0}
A = App(r"C:\amq\buildup"); G = u32.GetGuiResources; G.argtypes = [wt.HANDLE, wt.DWORD]; k32.OpenProcess.restype = wt.HANDLE; k32.CloseHandle.argtypes = [wt.HANDLE]
def programs():
    """one new name about every second, 20 s each; every 12th takes 320 MB so that it counts as a session; an agent started again every 90 s"""
    end(program("zzbase", secs=1, mb=1, cpu=1)); live = []; i = 0; d = r"C:\amq\many"; os.makedirs(d, exist_ok=True)
    while go:
        i += 1; e = "%s\\zz%05d.exe" % (d, i); os.link(r"C:\amq\progs\base.exe", e); live.append((time.monotonic(), e, subprocess.Popen([e, "20", "320" if i % 12 == 0 else "2", "15" if i % 5 == 0 else "1"])))
        if i % 90 == 1: q = os.path.join(d, "codex.exe"); os.path.exists(q) or os.link(r"C:\amq\progs\base.exe", q); live.append((time.monotonic() + 50, None, subprocess.Popen([q, "70", "60", "30"])))
        for x in [x for x in live if x[2].poll() is not None]:
            live.remove(x)
            try: x[1] and os.remove(x[1])
            except OSError: pass
        count["programs"] = i; time.sleep(.8)
def connections():
    """20 a second to ever other addresses of this PC (127.x.y.z), each open 10 s; one every 5 s to the internet"""
    class H(socketserver.BaseRequestHandler):
        def handle(s):
            try: s.request.recv(1)
            except OSError: pass
    class S(socketserver.ThreadingTCPServer): daemon_threads = True; request_queue_size = 200
    srv = S(("0.0.0.0", 18080), H); threading.Thread(target=srv.serve_forever, daemon=True).start(); live = []; n = 0; out = ["example.com", "www.python.org", "github.com", "www.wikipedia.org", "www.cloudflare.com", "www.mozilla.org", "www.kernel.org"]
    while go:
        n += 1
        try: c = socket.create_connection(("127.%d.%d.%d" % (1 + n // 62500 % 250, 1 + n // 250 % 250, 1 + n % 250), 18080), 2); live.append((time.monotonic(), c))
        except OSError: pass
        if n % 100 == 0:
            try: live.append((time.monotonic(), socket.create_connection((out[n // 100 % len(out)], 443), 2)))
            except OSError: pass
        while live and time.monotonic() - live[0][0] > 10: live.pop(0)[1].close()
        count["connections"] = n; time.sleep(.05)
def network():
    """off for 25 s, every 4 minutes"""
    while go:
        time.sleep(215); ps("Get-NetAdapter -Physical | Disable-NetAdapter -Confirm:$false; Start-Sleep 25; Get-NetAdapter | Enable-NetAdapter -Confirm:$false", 90); count["network off"] += 1
def heap():
    t = ps("Get-CimInstance Win32_PerfRawData_NETFramework_NETCLRMemory -Filter \"Name like 'AdeeboMeter%'\" | select -First 1 | % { \"$($_.NumberBytesinallHeaps) $($_.NumberGen2Collections)\" }", 40).split()
    return (round(int(t[0]) / 2**20, 1), int(t[1])) if len(t) == 2 and t[0].isdigit() else (None, None)
def read(phase):
    m = A.p.memory_info(); h = k32.OpenProcess(0x400, False, A.p.pid); g, us = G(h, 0), G(h, 1); k32.CloseHandle(h); hp, g2 = heap(); c = A.p.cpu_times()
    return {"minute": round((time.monotonic() - T0) / 60, 1), "phase": phase, "handles": A.p.num_handles(), "gdi": g, "user": us, "threads": A.p.num_threads(), "private_mb": round(m.private / 2**20, 1), "heap_mb": hp, "gen2": g2, "working_set_mb": round(m.wset / 2**20, 1), "cpu_s": round(c.user + c.system, 1), **count}
LIMIT = {"handles": 50, "gdi": 30, "user": 30, "threads": 4, "private_mb": 8, "heap_mb": 8}
def judge(name, r):
    n = len(r) // 3; avg = lambda k, x: (lambda v: sum(v) / len(v) if v else None)([y[k] for y in x if y[k] is not None]); d = {}
    for k in LIMIT:
        a, b = avg(k, r[:n]), avg(k, r[-n:]); d[k] = None if a is None or b is None else (round(a, 1), round(b, 1), round(b - a, 1))
    over = [k for k, v in d.items() if v and v[2] > LIMIT[k]]; check("%s: nothing keeps climbing from the first third to the last" % name, "growth at most " + json.dumps(LIMIT), {"first third, last third, growth": d, "over": over, "minutes": len(r)}, not over)
def run():
    global go
    A.start(60); th = [threading.Thread(target=f, daemon=True) for f in (programs, connections, network)]; [t.start() for t in th]; time.sleep(240); allr, sizes = [], []
    f = open(OUT + r"\minutes.csv", "w", newline=""); w = None; z = open(OUT + r"\file-sizes.csv", "w", newline=""); zw = csv.writer(z); zw.writerow(["minute", "file", "bytes"])
    for phase, mins in HOUR.items():
        if phase != "closed":
            A.open(["Home"] if phase == "home" else ["My Internet"]); shot("open-" + phase)
            time.sleep(60)   # the page's own first minute isn't judged
        r = []
        for i in range(mins):
            t = time.monotonic(); x = read(phase); r.append(x); allr.append(x)
            if w is None: w = csv.DictWriter(f, list(x)); w.writeheader()
            w.writerow(x); f.flush(); s = {n: os.path.getsize(p) for n, p in files(A.dir).items() if os.path.exists(p) and not n.endswith(".exe")}; sizes.append((x["minute"], s)); [zw.writerow([x["minute"], n, b]) for n, b in s.items()]; z.flush()
            if i % 5 == 0: say(x)
            if not A.p.is_running(): check(phase + ": still running", "yes", "it ended", False); return
            if phase != "closed" and not A.window(): note(phase + ": the window was gone at minute", x["minute"])
            time.sleep(max(1, 60 - (time.monotonic() - t)))
        judge(phase, r)
    go = False; top = max(allr, key=lambda x: x["private_mb"]); check("memory stays under 99 MB", "private memory, every minute", top, top["private_mb"] < 99); note("what was done meanwhile", count); note("readings (minute, phase, private MB, heap MB, handles, GDI, USER, threads)", [[x[k] for k in ("minute", "phase", "private_mb", "heap_mb", "handles", "gdi", "user", "threads")] for x in allr])
    a, b = sizes[0][1], sizes[-1][1]; mid = sizes[len(sizes) // 2][1]; grew = {n: (a.get(n, 0), mid.get(n, 0), v) for n, v in b.items() if v > a.get(n, 0) + 2000}; note("files that grew: first, middle, last (bytes)", dict(sorted(grew.items(), key=lambda x: -x[1][2]))); note("all files at the end", dict(sorted(b.items(), key=lambda x: -x[1])))
    check("the log stays under its limit", "at most 256 KB, and one older one", {n: v for n, v in b.items() if ".log" in n}, all(v < 300000 for n, v in b.items() if ".log" in n)); check("all files together", "under the 150 MB the settings promise", sum(b.values()), sum(b.values()) < 150 << 20)
    note("closed normally", A.quit()); note("an hour is not 72 hours", "slow growth of under about 8 MB an hour can't be told from noise here")
part(run); go = False; time.sleep(3); ps("Get-NetAdapter | Enable-NetAdapter -Confirm:$false; Start-Sleep 15", 60); finish()
