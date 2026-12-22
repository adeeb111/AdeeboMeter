# exam.py pilot|job <number> safe|risky - creates the faults, asks the finished program from outside, writes down everything.
# It judges nothing: judging is done afterwards from cases.json, by the rules in CONDITIONS.md.
import base64, ctypes, hashlib, json, os, random, re, shutil, socket, subprocess, sys, threading, time
import psutil
from PIL import ImageGrab
import plan
try: import held
except ImportError: held = None
kind, num, part = sys.argv[1], int(sys.argv[2]), sys.argv[3]; first, last = 0, 99
if kind == "half": first, last = (4, 99) if num >= 100 else (0, 4) if num < 16 else (0, 99); num %= 100   # the plan's jobs cut in two (100 + n is the second half), so that every machine is free sooner
if kind == "facts" or num == 16 and part == "safe":   # what is fixed on GitHub's image, read with Windows' own commands: is a remark about it true?
    if part == "safe":
        os.makedirs(r"C:\exam\out", exist_ok=True)
        asks = {"defender": "Get-MpComputerStatus | select AMRunningMode,AntivirusEnabled,RealTimeProtectionEnabled,AntivirusSignatureLastUpdated | fl", "defender service": "Get-Service WinDefend | select Status | fl", "security center": "Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct 2>&1 | Out-String", "devices": "Get-PnpDevice -PresentOnly | ? Status -ne OK | select FriendlyName,Class,Problem,InstanceId | fl", "uac": "gp HKLM:\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System | select EnableLUA,ConsentPromptBehaviorAdmin,PromptOnSecureDesktop | fl",
                "disks": "Get-PhysicalDisk | select FriendlyName,BusType,MediaType,Size | fl", "services": "Get-WinEvent -FilterHashtable @{LogName='System';ProviderName='Service Control Manager';Level=2} -MaxEvents 8 | select TimeCreated,Message | fl", "firewall": "Get-NetFirewallProfile | select Name,Enabled | fl", "restart": "Test-Path 'HKLM:\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired'", "hibernation and plan": "powercfg /getactivescheme"}
        o = {k: subprocess.run(["powershell", "-NoProfile", "-Command", v], capture_output=True, text=True, timeout=90).stdout.strip() for k, v in asks.items()}
        def speed(write):   # past Windows' cache, 1 MB at a time, 2 GB
            k = ctypes.WinDLL("kernel32", use_last_error=True); k.CreateFileW.restype = ctypes.c_void_p; k.VirtualAlloc.restype = ctypes.c_void_p; n = ctypes.c_uint32()
            h = ctypes.c_void_p(k.CreateFileW(r"C:\exam\speed.bin", 0xC0000000, 0, None, 4, 0xA0000000, None)); b = ctypes.c_void_p(k.VirtualAlloc(None, 1 << 20, 0x3000, 4)); ctypes.memmove(b, os.urandom(1 << 20), 1 << 20); t = time.perf_counter()
            for _ in range(2048): (k.WriteFile if write else k.ReadFile)(h, b, 1 << 20, ctypes.byref(n), None)
            k.CloseHandle(h); return round(2147 / (time.perf_counter() - t))
        o["write MB/s, one at a time"] = speed(True); o["read MB/s, one at a time"] = speed(False); json.dump(o, open(r"C:\exam\out\facts.json", "w"), indent=1); print(json.dumps(o, indent=1))
    if kind == "facts": sys.exit()
HERE = os.path.dirname(os.path.abspath(__file__)); APP = r"C:\exam\app\AdeeboMeter.exe"; OUT = r"C:\exam\out"; os.makedirs(OUT, exist_ok=True)
env, cases = held.HELD[num - 20] if num >= 20 else plan.KEPT if num == 16 else {"pilot": plan.PILOT, "net": plan.NET}.get(kind, plan.JOBS)[num]; RISKY = ("route", "adapter"); PY = sys.executable; STATE = OUT + r"\state.json"
state = json.load(open(STATE)) if os.path.exists(STATE) else {"measured": [], "cases": []}
def save(): json.dump(state, open(STATE, "w")); json.dump(state["cases"], open(OUT + r"\cases.json", "w"), indent=1)
def ps(cmd, wait=60):
    try: return subprocess.run(["powershell", "-NoProfile", "-Command", cmd], capture_output=True, text=True, timeout=wait).stdout.strip()
    except subprocess.TimeoutExpired: return "timeout"
def log(*a): print(time.strftime("%H:%M:%S"), *a, flush=True)

running = []
def start(*cmd, **k):
    p = subprocess.Popen(list(cmd), stdout=k.get("out") or subprocess.DEVNULL, stderr=subprocess.STDOUT); running.append(p); return p
def end_all():
    while running:
        p = running.pop()
        try:
            for c in psutil.Process(p.pid).children(recursive=True): c.kill()
        except psutil.Error: pass
        p.kill(); p.wait()

def fault(c, d):
    """Starts one real fault. Returns a function that ends what a killed process doesn't."""
    if d.get("before"): start(PY, HERE + r"\router.py", "shape", json.dumps(d["before"]), GW, out=open(OUT + r"\router.log", "a")); time.sleep(60); end_all()   # another fault right before this one, no pause between
    if c in ("dns_all", "dns_slow", "dns_name", "dns_flap", "noinet", "slow", "loss", "bigload", "oneaddr"):
        start(PY, HERE + r"\router.py", "shape", json.dumps(d["shape"]), GW, out=open(OUT + r"\router.log", "a"))
    if c == "healthy":
        u = d["use"]
        if u == "mem70": start(PY, HERE + r"\loads.py", "mem", "70")
        if u == "backup": start("powershell", "-NoProfile", "-Command", r"while(1){robocopy C:\Windows\Fonts C:\exam\backup /MIR /IS /IPG:40 /NJH /NJS /NP | Out-Null; Start-Sleep 4}")
        if u == "bigdown": start("cmd", "/c", "for /l %i in (1,1,999) do @curl -s -o NUL https://speed.cloudflare.com/__down?bytes=90000000")
        if u == "spike":
            q = [start(PY, HERE + r"\loads.py", "cpu") for _ in range(4)]; time.sleep(9); end_all()
        if u == "noping": start(PY, HERE + r"\router.py", "shape", json.dumps({"noping": 1}), GW, out=open(OUT + r"\router.log", "a"))
        if u == "dns60": start(PY, HERE + r"\router.py", "shape", json.dumps({"dns": "slow", "dns_ms": 60}), GW, out=open(OUT + r"\router.log", "a"))
        if u == "blip": start(PY, HERE + r"\router.py", "shape", json.dumps({"block": "beyond"}), GW, out=open(OUT + r"\router.log", "a")); time.sleep(5.5); end_all()
        if u == "mem1g": start(PY, HERE + r"\loads.py", "hold", "128")
        if u == "web": start("powershell", "-NoProfile", "-Command", "while(1){try{iwr -UseBasicParsing https://www.python.org/ | Out-Null}catch{}; Start-Sleep 6}")
        if u == "onecore": start("powershell", "-NoProfile", "-Command", "while(1){$e=(Get-Date).AddSeconds(8); while((Get-Date) -lt $e){}; Start-Sleep 12}")
    if c == "cpu":
        for i in range(d["n"] if d["prog"] != "7z" else 1):
            if d["prog"] == "python": start(PY, HERE + r"\loads.py", "cpu")
            if d["prog"] == "powershell": start("powershell", "-NoProfile", "-Command", "while(1){}")
            if d["prog"] == "node": start("node", "-e", "for(;;);")
            if d["prog"] == "ruby": start("ruby", "-e", "loop{}")
            if d["prog"] == "perl": start(r"C:\Program Files\Git\usr\bin\perl.exe", "-e", "while(1){}")
            if d["prog"] == "7z": start(r"C:\Program Files\7-Zip\7z.exe", "b", "100", "-mmt4", "-md25")
    if c == "memory":
        if d["prog"] == "two": start("ruby", "-e", "b=Random.bytes(8<<20); k=(1..700).map{b.dup.tap{|x| x.setbyte(0,1)}}; loop{k.each{|x| x.setbyte(9,1)}; sleep 1}"); time.sleep(12); start(PY, HERE + r"\loads.py", "mem", str(d["pct"]))
        elif d["prog"] == "python": start(PY, HERE + r"\loads.py", "mem", str(d["pct"]))
        else: start("node", "-e", "const os=require('os'),c=require('crypto'),r=c.randomBytes(8<<20),k=[];const u=()=>100*(1-os.freemem()/os.totalmem());while(u()<%s)k.push(Buffer.from(r));setInterval(()=>{for(const b of k)for(let i=0;i<b.length;i+=262144)b[i]=1;while(u()<%s-1)k.push(Buffer.from(r))},1000)" % (d["pct"], d["pct"]))
    if c == "disk":
        if d["prog"] == "ruby-D":
            for i in range(3): start("ruby", "-e", "b=Random.bytes(1<<20); f=File.open('D:/w%d','wb+'); loop{f.seek(rand(400)<<20); f.write(b); f.fsync}" % i)
        elif d["prog"] == "python": start(PY, HERE + r"\loads.py", "write", r"C:\exam\w", "4")
        else:
            os.makedirs(r"C:\exam\src", exist_ok=True)
            if not os.path.exists(r"C:\exam\src\big.bin"):
                b = os.urandom(1 << 24)
                with open(r"C:\exam\src\big.bin", "wb") as f: [f.write(b) for _ in range(256)]
            start("cmd", "/c", r"for /l %i in (1,1,9999) do @robocopy C:\exam\src C:\exam\dst /J /IS /NJH /NJS /NP >nul")
    if c == "space":
        if d["where"] in "CD":
            fill = r"C:\exam\fill.bin" if d["where"] == "C" else r"D:\fill.bin"; free = shutil.disk_usage(d["where"] + ":\\").free; subprocess.run(["fsutil", "file", "createnew", fill, str(int(free - d["left"] * 2**30))], capture_output=True)
            return lambda: os.path.exists(fill) and os.remove(fill)
        s = r"C:\exam\v.txt"; open(s, "w").write("create vdisk file=C:\\exam\\v.vhdx maximum=4096 type=expandable\nselect vdisk file=C:\\exam\\v.vhdx\nattach vdisk\ncreate partition primary\nformat fs=ntfs quick label=SMALL\nassign letter=V\n")
        subprocess.run(["diskpart", "/s", s], capture_output=True); free = shutil.disk_usage("V:\\").free
        subprocess.run(["fsutil", "file", "createnew", r"V:\fill.bin", str(int(free - d["left"] * 2**30))], capture_output=True)
        def off():
            open(s, "w").write("select vdisk file=C:\\exam\\v.vhdx\ndetach vdisk\n"); subprocess.run(["diskpart", "/s", s], capture_output=True)
            if os.path.exists(r"C:\exam\v.vhdx"): os.remove(r"C:\exam\v.vhdx")
        return off
    if c == "service":
        ips = sorted({a[4][0] for _ in range(4) for a in socket.getaddrinfo(d["target"], 443, socket.AF_INET)}); d["addresses"] = ips
        start(PY, HERE + r"\router.py", "shape", json.dumps({"ip443": ips}), GW, out=open(OUT + r"\router.log", "a"))
    if c == "bigload":
        time.sleep(3); url = "https://speed.cloudflare.com/__down?bytes=90000000"
        if d["prog"] == "python": [start(PY, "-c", "import urllib.request as u\nwhile 1:\n  try:\n    r=u.urlopen(u.Request('%s',headers={'User-Agent':'exam'}))\n    while r.read(65536): pass\n  except Exception: pass" % url) for _ in range(6)]
        for i in range(6 if d["prog"] != "python" else 0):   # six at a time, so that the queue really fills (the pilot's single download didn't fill it)
            if d["prog"] == "curl": start("cmd", "/c", "for /l %i in (1,1,999) do @curl -s -o NUL " + url)
            else: start("powershell", "-NoProfile", "-Command", "$ProgressPreference='SilentlyContinue'; while(1){try{iwr -UseBasicParsing '%s' -OutFile C:\\exam\\dl%d.bin}catch{Start-Sleep 1}}" % (url, i))
    if c == "route":
        subprocess.run(["route", "delete", "0.0.0.0"], capture_output=True)
        start("cmd", "/c", "ping -n 400 127.0.0.1 >nul")
        return lambda: subprocess.run(["route", "add", "0.0.0.0", "mask", "0.0.0.0", GW], capture_output=True)
    if c == "adapter":
        subprocess.Popen(["powershell", "-NoProfile", "-Command", "Start-Sleep 400; Enable-NetAdapter -Name '%s' -Confirm:$false" % NIC], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        ps("Disable-NetAdapter -Name '%s' -Confirm:$false" % NIC); return lambda: ps("Enable-NetAdapter -Name '%s' -Confirm:$false" % NIC)
    return lambda: None

def cli(tool, args):
    p = subprocess.run([APP, "--tool", tool] + ["%s=%s" % kv for kv in args.items()], capture_output=True, timeout=240); return p.returncode, p.stdout.decode("utf-8", "replace").strip()
def mcp(tool, args):
    p = subprocess.Popen([APP, "--mcp"], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL); killer = threading.Timer(240, p.kill); killer.start()
    def say(o): p.stdin.write((json.dumps(o) + "\n").encode()); p.stdin.flush()
    def hear(i):
        for l in p.stdout:
            o = json.loads(l.decode("utf-8"))
            if o.get("id") == i: return o
        return {}
    say({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "outside-exam", "version": "1"}}}); hear(1)
    say({"jsonrpc": "2.0", "method": "notifications/initialized"}); say({"jsonrpc": "2.0", "id": 2, "method": "tools/call", "params": {"name": tool, "arguments": args}}); r = hear(2)
    killer.cancel(); p.stdin.close()
    try: p.wait(10)
    except subprocess.TimeoutExpired: p.kill()
    res = r.get("result", {}); return (1 if "error" in r or res.get("isError") else 0), "\n".join(x.get("text", "") for x in res.get("content", [])) or json.dumps(r)
MEASURES = ("whats_wrong", "where_is_the_break", "diagnose", "check_destination")
def ask(rec, tool, **args):
    if tool in MEASURES: state["measured"].append(time.time())
    via = "mcp" if num % 2 else "tool"; t = time.time()
    try: code, text = (mcp if via == "mcp" else cli)(tool, args)
    except Exception as e: code, text = -1, "exam: %s %s" % (type(e).__name__, e)
    rec["answers"].append({"q": tool, "args": args, "via": via, "t0": round(t, 1), "t1": round(time.time(), 1), "exit": code, "text": text}); log("  ", tool, args or "", "%.0f s, exit %d" % (time.time() - t, code), text[:150].replace("\n", " | "))
def home(rec, tag):
    t = time.time(); f = "%s-%s.png" % (rec["id"], tag)
    try: ImageGrab.grab().save(OUT + "\\" + f, optimize=True)
    except Exception as e: f = "no picture: %s" % e
    rec["answers"].append({"q": "home", "tag": tag, "t0": round(t, 1), "t1": round(time.time(), 1), "file": f})

KEYS = r"""
Add-Type -AssemblyName System.Windows.Forms, UIAutomationClient, UIAutomationTypes
[System.Windows.Forms.SendKeys]::SendWait('^k'); Start-Sleep -Milliseconds 1200
[System.Windows.Forms.SendKeys]::SendWait('Where''s the break'); Start-Sleep -Milliseconds 1500
[System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
"""
NAMES = r"""
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$r=[System.Windows.Automation.AutomationElement]::RootElement
$c=New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, (Get-Process AdeeboMeter | sort StartTime | select -First 1).Id)
$r.FindAll('Children',$c) | %{ $_.FindAll('Descendants',[System.Windows.Automation.Condition]::TrueCondition) } | %{ $_.Current.Name } | ? { $_ } | select -Unique
"""
def page(rec, tag):   # the way a person gets there: the search (Ctrl+K), the page's name, Enter
    subprocess.Popen([APP]); time.sleep(4); t = time.time(); ps(KEYS); home(rec, tag + "-at-once"); time.sleep(4); home(rec, tag + "-5s"); time.sleep(35); home(rec, tag + "-40s")
    rec["answers"].append({"q": "page", "tag": tag, "t0": round(t, 1), "t1": round(time.time(), 1), "text": ps(NAMES)})
def kept(i):
    """An old answer of "Where's the break?" next to a new fact. Our sampler says what was true at each picture."""
    rec = {"id": "k%02d-%d" % (num, i), "job": num, "env": env, "condition": "kept", "details": {}, "family": "", "answers": [], "steps": [], "t_start": round(time.time(), 1)}
    def step(what): log(what); rec["steps"].append([round(time.time(), 1), what])
    try:
        step("all well"); page(rec, "1-well"); ask(rec, "where_is_the_break")
        for n, shape in ((2, {"block": "beyond"}), (4, {"dns": "drop"})):
            step("fault on " + json.dumps(shape)); f = fault("noinet", {"shape": shape}); time.sleep(75); subprocess.Popen([APP]); time.sleep(3); home(rec, "%d-fault-home" % n); page(rec, "%d-fault" % n); ask(rec, "status"); ask(rec, "where_is_the_break")
            if n == 2:
                step("closed and started again during the fault"); [p.kill() for p in psutil.process_iter(["name"]) if p.info["name"] == "AdeeboMeter.exe"]; time.sleep(3); subprocess.Popen([APP]); time.sleep(25); page(rec, "2-fault-restarted"); ask(rec, "status")
            step("fault off"); f(); end_all(); time.sleep(100); page(rec, "%d-over" % (n + 1)); ask(rec, "status"); ask(rec, "where_is_the_break"); time.sleep(150)
    finally: end_all(); rec["t_end"] = round(time.time(), 1); state["cases"].append(rec); save()

def one(i, case):
    if case[0] == "kept": return kept(i)
    c, d, fam = case; d = json.loads(json.dumps(d)); parts = d.get("parts") or [[c, d, fam]]; was = c.startswith("ended"); rec = {"id": "%s%02d-%d" % (kind[0], num, i), "job": num, "env": env, "condition": c, "details": d, "family": fam, "answers": []}
    settle = d.get("settle", 60) if not was else d.get("on", 100) + d.get("off", 150)
    while True:   # the program's own limit: 6 measuring runs in 10 minutes
        ask_at = time.time() + settle; n = 1 if was else 2 if fam == "pc" else 3
        if sum(1 for t in state["measured"] if t > ask_at - 605) + n <= 6: break
        time.sleep(5)
    log(rec["id"], env, c, json.dumps(d)); rec["t_start"] = round(time.time(), 1); offs = [fault(p[0], p[1]) for p in parts]; rec["t_on"] = round(time.time(), 1)
    try:
        if was:
            time.sleep(d.get("on", 100)); [f() for f in offs]; end_all(); offs = []; rec["t_off"] = round(time.time(), 1); time.sleep(d.get("off", 150))
            ask(rec, "status"); home(rec, "ask"); ask(rec, "recent_events", hours=1); ask(rec, "what_happened", when=time.strftime("%Y-%m-%d %H:%M", time.localtime(rec["t_start"])), hours=1); ask(rec, "diagnose", family=fam)
        else:
            time.sleep(settle); ask(rec, "status"); home(rec, "ask"); ask(rec, "whats_wrong"); target = next((p[1]["target"] for p in parts if "target" in p[1]), None)
            if target: ask(rec, "check_destination", target=target)
            elif fam != "pc": ask(rec, "where_is_the_break")   # a PC fault: not asked in the last round (it always said "no break", rightly), to stay inside the program's limit with more cases
            home(rec, "mid"); ask(rec, "diagnose", family=fam); ask(rec, "status")
            # who was busy, by our own count
            q = list(psutil.process_iter(["name", "memory_info"])); [x.cpu_percent() for x in q if x.is_running()]; time.sleep(1); u = {}
            for x in q:
                try: v = u.setdefault(x.info["name"], [0, 0]); v[0] += x.cpu_percent() / psutil.cpu_count(); v[1] += x.info["memory_info"].rss / 2**30
                except (psutil.Error, AttributeError): pass
            rec["top_cpu"] = sorted(((round(v[0], 1), k) for k, v in u.items()), reverse=True)[:4]; rec["top_mem"] = sorted(((round(v[1], 2), k) for k, v in u.items()), reverse=True)[:4]
    finally:
        for f in offs:
            try: f()
            except Exception as e: log("undo:", e)
        end_all(); rec["t_end"] = round(time.time(), 1)
        for f in os.listdir(r"C:\exam"):
            if re.match(r"backup$", f): shutil.rmtree("C:\\exam\\backup", ignore_errors=True); continue
            if re.match(r"w\d$|dl\d\.bin$", f):
                try: os.remove("C:\\exam\\" + f)
                except OSError: pass
        state["cases"].append(rec); save()
    time.sleep(40)

r = json.loads(ps("Get-NetRoute -DestinationPrefix 0.0.0.0/0 | sort RouteMetric | select -First 1 | %{ @{gw=$_.NextHop; nic=(Get-NetAdapter -InterfaceIndex $_.ifIndex).Name; dns=(Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4).ServerAddresses[0]} | ConvertTo-Json }"))
GW, NIC, DNS = r["gw"], r["nic"], r["dns"]
if part == "safe":
    sha = hashlib.sha256(open(APP, "rb").read()).hexdigest(); u = ctypes.windll.user32
    json.dump({"commit": os.environ.get("EXAM_COMMIT"), "build_run": os.environ.get("EXAM_BUILD"), "sha256": sha, "windows": ps("(Get-CimInstance Win32_OperatingSystem | %{$_.Caption + ' ' + $_.Version})"), "screen": [u.GetSystemMetrics(0), u.GetSystemMetrics(1)], "scale_dpi": u.GetDpiForSystem(), "cores": psutil.cpu_count(), "memory_gb": round(psutil.virtual_memory().total / 2**30, 1), "env": env, "gateway_kind": "azure", "adapter": NIC}, open(OUT + r"\machine.json", "w"), indent=1)
    names = sorted({p[1]["target"] for c in cases for p in (c[1].get("parts") or [c]) if "target" in p[1]})
    subprocess.Popen([PY, HERE + r"\sampler.py", OUT + r"\samples.jsonl", GW, DNS], env=dict(os.environ, EXAM_NAMES=",".join(names)), stdout=subprocess.DEVNULL, stderr=open(OUT + r"\sampler.log", "w"))
    if env == "answering": subprocess.Popen([PY, HERE + r"\router.py", "ping", GW], stdout=open(OUT + r"\ping.log", "w"), stderr=subprocess.STDOUT); time.sleep(3)
    open(r"C:\exam\app\AdeeboMeter.portable", "w").close(); open(r"C:\exam\app\AdeeboMeter.settings", "w").write("setupdone=1\r\nwelcome=4\r\nmcp=2\r\n")   # what the first-start questions and Settings > AI assistants write
    subprocess.Popen([APP]); time.sleep(25); subprocess.Popen([APP]); time.sleep(65)   # the second start opens the full window (Home)
    rec = {"id": "start", "condition": "start", "env": env, "answers": [], "details": {}}; ask(rec, "capabilities"); ask(rec, "status"); home(rec, "ask"); state["start"] = rec; save(); json.dump(rec, open(OUT + r"\start.json", "w"), indent=1)
for i, c in enumerate(cases):
    if first <= i < last and (c[0] in RISKY) == (part == "risky"): one(i, c)
if os.path.exists(r"C:\exam\app\AdeeboMeter.log"): shutil.copy(r"C:\exam\app\AdeeboMeter.log", OUT)
log("done")
