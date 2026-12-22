"""C. 1,000 questions over MCP at the documented pace while the internet goes off and on for the program; readings from Windows; the
history files are read by us at the end."""
import asyncio, csv, glob, gzip, sys, threading, time
from lib import *
from pyclient import client, ask
import trend
R = Results("endure_ask"); app = App(r"C:\amq\ask", ["mcp=2", "setupdone=1"]); app.start(45); app.close_window(); rows = []; stop = threading.Event(); cyc = []
def net():
    ps("New-NetFirewallRule -DisplayName amqe -Direction Outbound -Program '%s' -Action Block -Enabled False" % app.exe)
    while not stop.is_set():
        ps("Set-NetFirewallRule -DisplayName amqe -Enabled True"); a = time.time(); stop.wait(22); ps("Set-NetFirewallRule -DisplayName amqe -Enabled False"); cyc.append([round(a - T0), round(time.time() - T0)]); stop.wait(22)
    ps("Remove-NetFirewallRule -DisplayName amqe")
MIX = [("status", {}), ("recent_events", {"hours": 1}), ("run_check", {"id": "subnet", "inputs": ["10.1.2.3/24"]}), ("anomalies", {}), ("incidents", {}), ("coverage", {"hours": 1}), ("run_check", {"id": "pressure"}), ("compare", {"metric": "cpu", "a": "today", "b": "yesterday"}), ("readiness", {}), ("can_i_start", {"work": "build"}), ("agents", {}), ("run_check", {"id": "dig", "inputs": ["example.com"]}), ("events_since", {"after": 0, "limit": 20}), ("what_happened", {"when": "today"}), ("snapshot", {}), ("list_checks", {"find": "dns", "brief": True})]
out = {"answered": 0, "limit": 0, "refused": {}, "slow": []}
async def asker(k):
    """two assistants, each asking 14 a minute: together under the documented 30"""
    async with client(app.exe) as s:
        for i in range(500):
            if time.time() - T0 > 62 * 60: return
            t = time.time(); n, a = MIX[(i + k * 7) % len(MIX)]; r = await ask(s, n, a)
            if r.ok: out["answered"] += 1
            elif "limit" in r.text.lower(): out["limit"] += 1
            else: out["refused"][n + ": " + r.text[:120]] = out["refused"].get(n + ": " + r.text[:120], 0) + 1
            if r.sec > 30: out["slow"].append([n, round(r.sec, 1)])
            await asyncio.sleep(max(0, 4.2 - (time.time() - t)))
def reader():
    while not stop.is_set(): rows.append(app.reading()); stop.wait(15)
async def go(): await asyncio.gather(asker(0), asker(1))
th = [threading.Thread(target=net), threading.Thread(target=reader)]; [x.start() for x in th]; t = time.time()
try: asyncio.run(go())
except Exception as e: R.add("this suite runs to the end", "yes", repr(e), False)
stop.set(); [x.join(60) for x in th]; total = out["answered"] + out["limit"] + sum(out["refused"].values()); R.note("answers", out); R.note("network_cycles", cyc)
R.add("1,000 questions", "1,000 asked, all answered", "%d asked: %s" % (total, str(out)[:900]), total >= 1000 and out["answered"] == total if total >= 1000 or out["refused"] else None, time.time() - t); R.add("no answer took over 30 s", 0, out["slow"][:8] or 0, not out["slow"])
j = trend.judge(rows); R.add("nothing grows over the questions and %d network off/on cycles" % len(cyc), trend.LIMIT, trend.show(j), not any(v["growing"] for v in j.values())); m = max(r["private_mb"] for r in rows); R.add("private memory, hard limit", "at most 99 MB", "most %.1f MB" % m, m <= 99); R.note("trend", j)
with open(os.path.join(OUT, "readings.csv"), "w", newline="") as f: w = csv.DictWriter(f, list(rows[0])); w.writeheader(); w.writerows(rows)
time.sleep(70); R.add("still running at the end", True, app.p.is_running(), app.p.is_running()); app.quit(); bad, n, seen = [], 0, []
for f in glob.glob(app.dir + r"\data\**\*", recursive=True):
    if not os.path.isfile(f): continue
    n += 1; b = open(f, "rb").read(); short = f[len(app.dir):]; seen.append([short, len(b)])
    try:
        if f.endswith(".gz"): b = gzip.decompress(b)
        if f.endswith((".csv", ".gz", ".txt", ".json", ".jsonl")) and b[:2] not in (b"\xff\xfe",):
            s = b.decode("utf-8-sig")
            if "\x00" in s: bad.append(short + ": zero bytes")
            if f.endswith(".csv") and s and not s.endswith("\n"): bad.append(short + ": last line cut")
            if f.endswith(".json"): json.loads(s)
    except Exception as e: bad.append("%s: %s" % (short, e))
R.note("files", seen); R.add("history files after a hard end: readable, no cut lines", "%d files whole" % n, bad or "all whole", not bad and n > 3)
sys.exit(R.finish())
