# pings.py - was "loss 65%" at a steady 300 ms delay (h13-7) the program's, or this rig's? First pings of our own with several streams
# at once and no AdeeboMeter running, then AdeeboMeter's own pre-call check. A second pair of eyes (router.py watch) notes every request and answer.
import hashlib, json, os, subprocess, sys, time
import psutil
HERE = os.path.dirname(os.path.abspath(__file__)); APP = r"C:\exam\app\AdeeboMeter.exe"; OUT = r"C:\exam\out"; os.makedirs(OUT, exist_ok=True); PY = sys.executable
GW = subprocess.run(["powershell", "-NoProfile", "-Command", "(Get-NetRoute -DestinationPrefix 0.0.0.0/0 | sort RouteMetric | select -First 1).NextHop"], capture_output=True, text=True).stdout.strip()
NET = "1.1.1.1"; LIMIT = 900; up = []; res = {"commit": os.environ.get("EXAM_COMMIT"), "build": os.environ.get("EXAM_BUILD"), "sha256": hashlib.sha256(open(APP, "rb").read()).hexdigest(), "steps": []}
def rig(*a):
    p = subprocess.Popen([PY, HERE + r"\router.py"] + list(a), stdout=open(OUT + r"\%s.log" % "-".join(x for x in a if x.isalpha()), "a"), stderr=subprocess.STDOUT); up.append(p); time.sleep(5)   # one at a time: the first one installs the driver
    if p.poll() is not None: raise SystemExit("the rig did not start: " + " ".join(a))
    return p
# .NET's Ping class, one Ping object per stream, one round a second. "gw+net" asks the router and then the internet in each round, as the program does.
STREAM = r"""$p=New-Object System.Net.NetworkInformation.Ping; $o=@(); for($i=0;$i -lt %d;$i++){ $t=[DateTime]::UtcNow; foreach($a in '%s'.Split(',')){ try{ $r=$p.Send($a,%d); $o+=($a+' '+$r.Status+' '+$r.RoundtripTime) }catch{ $o+=($a+' error 0') } }; $w=1000-[int]([DateTime]::UtcNow-$t).TotalMilliseconds; if($w -gt 0){Start-Sleep -Milliseconds $w} }; $o"""
def wire(t0, t1):   # what really went out and came back in that time, by address
    r = {}; ans = {}
    for l in open(OUT + r"\watch-in.log"):
        f = l.split()
        if len(f) == 5 and f[1] == 'in': ans.setdefault((f[2], f[3], f[4]), []).append(float(f[0]))
    for l in open(OUT + r"\watch-out.log"):
        f = l.split()
        if len(f) == 5 and f[1] == 'out' and t0 <= float(f[0]) <= t1:
            w = r.setdefault(f[2], {"sent": 0, "answered in time": 0, "late": 0, "never": 0, "ms": []}); w["sent"] += 1; b = [x for x in ans.get((f[2], f[3], f[4]), []) if 0 <= x - float(f[0]) < 5]
            if not b: w["never"] += 1; continue
            ms = (b[0] - float(f[0])) * 1000; w["ms"].append(ms); w["answered in time" if ms <= LIMIT else "late"] += 1
    for w in r.values(): m = sorted(w.pop("ms")); w["ms min/median/max"] = [round(m[0]), round(m[len(m) // 2]), round(m[-1])] if m else None
    return r
def step(name, does):
    t0 = time.time(); got = does(); t1 = time.time(); time.sleep(2); s = {"step": name, "t0": round(t0, 1), "t1": round(t1, 1), "got": got, "on the wire": wire(t0, t1), "rig up": all(p.poll() is None for p in up)}
    res["steps"].append(s); json.dump(res, open(OUT + r"\pings.json", "w"), indent=1); print(json.dumps(s, indent=1)[:6000], flush=True)
def streams(*what, rounds=60):
    def go():
        q = [subprocess.Popen(["powershell", "-NoProfile", "-Command", STREAM % (rounds, w, LIMIT)], stdout=subprocess.PIPE, text=True) for w in what]; o = []
        for w, p in zip(what, q):
            n = {}
            for l in p.communicate(timeout=300)[0].splitlines():
                a, st, ms = l.split(); v = n.setdefault(a, {"asked": 0, "lost": 0, "how": {}, "ms": []}); v["asked"] += 1
                if st == "Success": v["ms"].append(int(ms))
                else: v["lost"] += 1; v["how"][st] = v["how"].get(st, 0) + 1
            for v in n.values(): m = sorted(v.pop("ms")); v["ms min/median/max"] = [m[0], m[len(m) // 2], m[-1]] if m else None
            o.append(n)
        return o
    return go
def tool(*a):
    def go():
        try: p = subprocess.run([APP, "--tool"] + list(a), capture_output=True, timeout=280); return {"exit": p.returncode, "text": (p.stdout.decode("utf-8", "replace") + p.stderr.decode("utf-8", "replace")).strip()}
        except subprocess.TimeoutExpired: return {"exit": -1, "text": "no answer in 280 s"}
    return go
try:
    rig("ping", GW); rig("watch", "out"); rig("watch", "in"); time.sleep(4); ALL = (NET, NET, NET, GW)
    step("0 no delay: 3 streams + router", streams(*ALL, rounds=20))
    shape = rig("shape", json.dumps({"delay": 300}), GW); time.sleep(6)
    step("a one stream", streams(NET)); step("b 3 streams + router", streams(*ALL)); step("b again", streams(*ALL)); step("b2 router then internet in one stream", streams(GW + "," + NET))
    open(r"C:\exam\app\AdeeboMeter.portable", "w").close(); open(r"C:\exam\app\AdeeboMeter.settings", "w").write("setupdone=1\r\nwelcome=4\r\nmcp=2\r\n")
    subprocess.Popen([APP]); time.sleep(90); step("the program running, nothing asked", lambda: time.sleep(30)); step("which checks", tool("list_checks", "find=call", "brief=true"))
    step("c0 as asked: --tool precall", tool("precall"))   # the program has no tool of this name; its Toolbox check is asked for with run_check
    first = subprocess.run([APP, "--tool", "run_check", "id=precall"], capture_output=True, timeout=280); ok = first.returncode == 0; res["run_check precall"] = first.stdout.decode("utf-8", "replace")[:3000]; time.sleep(5)
    for i in (1, 2, 3): step("c%d %s" % (i, "run_check precall" if ok else "run_check teams"), tool("run_check", "id=" + ("precall" if ok else "teams"))); time.sleep(5)
    step("d diagnose, as in h13-7", tool("diagnose", "family=all"))
    if res["steps"][-1]["got"]["exit"] != 0: time.sleep(420); step("d again after the program's own limit", tool("diagnose", "family=all"))
    step("e the program running + 3 streams + router", streams(*ALL))
finally:
    for p in up: p.kill()
    for p in psutil.process_iter(["name"]):
        if p.info["name"] == "AdeeboMeter.exe": p.kill()
    json.dump(res, open(OUT + r"\pings.json", "w"), indent=1)
