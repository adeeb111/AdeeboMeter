"""B. The program's numbers against Windows' own, same definition, same time window. The tolerances below were written before the first run."""
import ctypes, socket, statistics as st, subprocess, sys, tempfile, threading, time, os, asyncio
from lib import *
from pyclient import client, ask

TOL = {"processor": "5 points (time busy, GetSystemTimes, both averaged over the same 45 s of steady load)", "memory": "2 points (GlobalMemoryStatusEx load)", "disk busy": "15 points (100 minus PhysicalDisk % Idle Time, the busiest disk)",
       "network": "10 % of the adapter's own byte counter over the same 45 s", "known download": "15 % of size / time", "storage": "0.5 GB", "uptime": "2 minutes", "latency": "5 ms or 30 %, whichever is more", "clock": "0.5 s", "listening ports": "every port Windows lists"}
R = Results("measure"); R.note("tolerances_before_measuring", TOL); say(TOL)
app = App(r"C:\amq\measure", ["mcp=2", "setupdone=1"]); app.start(60); app.close_window()
import win32pdh  # noqa: pywin32 comes with mcp
class Pdh:
    def __init__(self, path): self.q = win32pdh.OpenQuery(); self.c = win32pdh.AddEnglishCounter(self.q, path); win32pdh.CollectQueryData(self.q)
    def read(self): win32pdh.CollectQueryData(self.q); return win32pdh.GetFormattedCounterValue(self.c, win32pdh.PDH_FMT_DOUBLE)[1]
def adapter():
    n = psutil.net_io_counters(pernic=True); return max(n.items(), key=lambda x: x[1].bytes_recv if "loopback" not in x[0].lower() else -1)[0]
NIC = adapter()
class Busiest:
    """since 86e2e997 the program shows the busiest disk, by name (disk_busiest): so Windows' busiest single disk is the comparison, not the average of all"""
    def __init__(self):
        names = [n for n in win32pdh.EnumObjectItems(None, None, "PhysicalDisk", win32pdh.PERF_DETAIL_WIZARD)[1] if n != "_Total"]; self.sum = {n: [] for n in names}; self.p = {n: Pdh(r"\PhysicalDisk(%s)\% Idle Time".replace("%s", n)) for n in names}
    def read(self):
        for n, p in self.p.items():
            try: self.sum[n].append(100 - min(100, p.read()))
            except Exception: pass
    def mean(self): return {n: round(st.mean(v[1:]), 1) for n, v in self.sum.items() if len(v) > 1}
async def window(s, sec=45):
    """asks status every 3.2 s and reads Windows over exactly that time"""
    idle = Busiest(); c0 = psutil.cpu_times(); n0 = psutil.net_io_counters(pernic=True)[NIC]; t0 = time.time(); a, mem, disk = [], [], []
    while time.time() - t0 < sec:
        t = time.time(); x = js((await ask(s, "status")).text)
        if x and "pc" in x: a.append(x)
        mem.append(psutil.virtual_memory()); 
        idle.read()
        await asyncio.sleep(max(0, 3.2 - (time.time() - t)))
    c1 = psutil.cpu_times(); n1 = psutil.net_io_counters(pernic=True)[NIC]; dt = time.time() - t0; tot = sum(c1[:3]) - sum(c0[:3])
    def avg(f): v = [f(x) for x in a if f(x) is not None]; return st.mean(v) if v else float("nan")
    return {"answers": len(a), "app": {"cpu": avg(lambda x: x["pc"]["cpu_pct"]), "mem": avg(lambda x: x["pc"]["memory_pct"]), "disk": avg(lambda x: x["pc"]["disk_busy_pct"]), "down": avg(lambda x: x["measured"]["download_mbps"]), "up": avg(lambda x: x["measured"]["upload_mbps"]), "ms": avg(lambda x: x["measured"]["internet_ms"])},
            "windows": {"cpu": 100 * (1 - (c1.idle - c0.idle) / tot), "mem": st.mean(m.percent for m in mem), "disk": max(idle.mean().values()) if idle.mean() else float("nan"), "each_disk": idle.mean(), "down": (n1.bytes_recv - n0.bytes_recv) * 8 / dt / 1e6, "up": (n1.bytes_sent - n0.bytes_sent) * 8 / dt / 1e6}}
def judge(name, key, w, tol):
    a, b = w["app"][key], w["windows"][key]; d = a - b; R.add(name, "within " + str(tol) + " of Windows' %.1f" % b, "program %.1f, Windows %.1f, difference %+.1f (%d answers)" % (a, b, d, w["answers"]), abs(d) <= tol if isinstance(tol, (int, float)) else abs(d) <= float(tol.split()[0]) / 100 * b)
BURN = "import time,sys\nd=float(sys.argv[1])\nwhile 1:\n t=time.perf_counter()\n while time.perf_counter()-t<d*.05: pass\n time.sleep((1-d)*.05) if d<1 else None"
async def main():
    async with client(app.exe) as s:
        w = await window(s); R.note("idle", w); R.note("answers_in_45_s", "15 expected"); judge("processor, idle", "cpu", w, 5); judge("memory, idle", "mem", w, 2); judge("disk busy, idle", "disk", w, 15)
        for load in (.3, 1.0):
            p = [subprocess.Popen([sys.executable, "-c", BURN, str(load)]) for _ in range(os.cpu_count())]; await asyncio.sleep(40); w = await window(s); [x.kill() for x in p]; R.note("cpu_%d" % (load * 100), w); judge("processor, load of about %d %% made by us" % (load * 100), "cpu", w, 5); R.add("status stays instant at about %d %% load" % (load * 100), "15 answers in 45 s, asked every 3.2 s", w["answers"], w["answers"] >= 13)
        gb = int(psutil.virtual_memory().total * .4); p = subprocess.Popen([sys.executable, "-c", "import time\nb=bytearray(%d)\nfor i in range(0,len(b),4096): b[i]=1\ntime.sleep(600)" % gb]); await asyncio.sleep(40); w = await window(s); p.kill(); R.note("memory_40", w); judge("memory with %.1f GB taken by us" % (gb / 2**30), "mem", w, 2)
        f = os.path.join(tempfile.gettempdir(), "amq.bin"); p = subprocess.Popen([sys.executable, "-c", "import os,time,sys\nb=os.urandom(8<<20)\nwhile 1:\n f=open(sys.argv[1],'wb',0)\n for i in range(64): f.write(b); os.fsync(f.fileno()); time.sleep(.03)\n f.close()", f]); await asyncio.sleep(40); w = await window(s); p.kill(); R.note("disk_write", w); judge("disk busy while we write", "disk", w, 15)
        size = 400_000_000; url = "https://proof.ovh.net/files/1Gb.dat"; t = time.time(); p = [subprocess.Popen(["curl", "-s", "-o", "NUL", "-w", "%{size_download} %{time_total}", "--limit-rate", "1250K", "-r", "0-%d" % (size // 4 - 1), url], stdout=subprocess.PIPE) for _ in range(4)]; await asyncio.sleep(25); w = await window(s)
        got = [x.communicate(timeout=200)[0].decode().split() for x in p]; took = time.time() - t; bytes_ = sum(float(g[0]) for g in got if g); R.note("download", [w, got, took])
        if bytes_ < size * .99: R.add("download of known size", "400 MB", "only %d bytes came: %s" % (bytes_, got), None)
        else: judge("network while 400 MB come in at a set pace", "down", w, "10 %"); k = st.mean(float(g[0]) * 8 / float(g[1]) / 1e6 for g in got) * 4; R.add("network against the known size and time", "within 15 %% of %.1f Mbps" % k, "program %.1f" % w["app"]["down"], abs(w["app"]["down"] - k) <= .15 * k)
        await asyncio.sleep(30)
        h = js((await ask(s, "hardware_now")).text) or {}; boot = ps("(Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToString('yyyy-MM-dd HH:mm')"); up = (h.get("board_and_power") or {}).get("Up since", ""); import datetime as D
        try: d = abs((D.datetime.fromisoformat(up) - D.datetime.fromisoformat(boot)).total_seconds()) / 60
        except ValueError: d = 999
        R.add("up since", "within 2 minutes of " + boot, up, d <= 2)
        r = js((await ask(s, "snapshot")).text)["measures"]; du = psutil.disk_usage("C:\\"); m = psutil.virtual_memory(); R.add("free space on C:", "%.1f GB (Windows, 1 GB = 2^30)" % (du.free / 2**30), r["disk_free_gb"], abs(r["disk_free_gb"] - du.free / 2**30) <= .5); R.add("free memory", "%.1f GB" % (m.available / 2**30), r["memory_free_gb"], abs(r["memory_free_gb"] - m.available / 2**30) <= .5)
        x = (await ask(s, "pc_report")).text; g = re.search(r"Free space on C::? *:?\s*(\d+)%", x); want = 100 * du.free / du.total; R.add("PC report: free space on C:", "%.0f %%, within 1 point" % want, g.group(0) if g else x[:200], bool(g) and abs(int(g.group(1)) - want) <= 1)
        a = await ask(s, "run_check", {"id": "listen"}); ports = set(ps("Get-NetTCPConnection -State Listen | Select-Object -ExpandProperty LocalPort -Unique").split()); miss = [p for p in ports if not re.search(r"(?<!\d)%s(?!\d)" % p, a.text)]; open(os.path.join(OUT, "listen.txt"), "w", encoding="utf8").write(a.text); R.add("programs waiting for connections", "all %d ports Windows lists" % len(ports), "missing: %s" % miss if miss else "none missing", not miss)
        a = await ask(s, "run_check", {"id": "handles"}); top = ps("(Get-Process | Where-Object Id -gt 4 | Sort-Object HandleCount -Descending | Select-Object -First 3).ProcessName").split(); open(os.path.join(OUT, "handles.txt"), "w", encoding="utf8").write(a.text); R.add("process list: the programs with the most handles", "one of Windows' top three %s named" % top, a.text[:500], any(t.lower() in a.text.lower() for t in top))
        def tcp(host, port, n):
            v = []
            for _ in range(n):
                q = time.perf_counter()
                try: k = socket.socket(); k.connect((host, port)); v.append((time.perf_counter() - q) * 1000); k.close()   # blocking: with a time limit Python waits in 15 ms steps
                except OSError: v.append(None)
                time.sleep(1)
            return v
        loop = asyncio.get_running_loop(); mine = loop.run_in_executor(None, tcp, "1.1.1.1", 443, 20); a = await ask(s, "run_check", {"id": "tcpping", "inputs": ["1.1.1.1:443", "20"]}); v = await mine; good = [x for x in v if x is not None]; open(os.path.join(OUT, "tcpping.txt"), "w", encoding="utf8").write(a.text + "\n" + str(v)); med = st.median(good)
        nums = [float(z) for z in re.findall(r"(?:avg|average|median|typical)\D{0,12}([\d.]+)\s*ms", a.text)] or [float(z) for z in re.findall(r"([\d.]+)\s*ms", a.text)]; tol = max(5, .3 * med)
        R.add("latency: TCP connect to 1.1.1.1:443, 20 times at the same time", "within %.1f ms of %.1f" % (tol, med), "%s | %s" % (nums[:6], a.text[:300]), bool(nums) and any(abs(z - med) <= tol for z in nums[:3]))
        R.add("loss, partial", "a known part of packets dropped", "GitHub blocks ping and Windows has no built-in way to drop a part of the packets", None); R.add("latency and loss by ping (ICMP)", "ping", "GitHub blocks ping: ping -n 4 1.1.1.1 -> " + ps("(ping -n 4 1.1.1.1 | Select-String 'Lost').Line"), None)
        ps("New-NetFirewallRule -DisplayName amqm -Direction Outbound -Program '%s' -Action Block" % app.exe); await asyncio.sleep(170); x = js((await ask(s, "status")).text) or {}; ps("Remove-NetFirewallRule -DisplayName amqm"); R.note("blocked", x); R.add("loss when nothing gets through for 170 s", "100 %, or offline said", {"loss_pct": (x.get("measured") or {}).get("loss_pct"), "offline": x.get("offline"), "verdict": x.get("verdict")}, (x.get("measured") or {}).get("loss_pct") == 100 or x.get("offline") is True)
        a = await ask(s, "run_check", {"id": "ntp"}); w32 = ps("w32tm /stripchart /computer:time.windows.com /samples:3 /dataonly"); off = [abs(float(z)) for z in re.findall(r", ([+-][\d.]+)s", w32)]; mm = re.search(r"([+-]?[\d.]+)\s*(ms|s)\b[^\"]{0,30}(?:off|ahead|behind|fast|slow)|(?:off|ahead|behind|fast|slow)[^\"]{0,30}?([\d.]+)\s*(ms|s)\b", a.text); open(os.path.join(OUT, "ntp.txt"), "w", encoding="utf8").write(a.text + "\n" + w32)
        R.add("clock against time.windows.com", "Windows' own w32tm: %s s" % (off or "no answer"), a.text[:400], None if not off or not a.ok else ("Your clock" in a.text and (off[0] > .5) == bool(re.search(r'"level":"[12]","name":"Your clock', a.text))))
try: asyncio.run(main())
except Exception as e: import traceback; R.add("this suite runs to the end", "yes", traceback.format_exc()[-700:], False)
app.quit(); sys.exit(R.finish())
