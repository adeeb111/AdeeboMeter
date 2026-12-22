"""5. Two assistants at once, an id from before a restart, 24 hours. 3. Midnight, passed at real speed with the machine's clock moved."""
from life import *
class Mcp:
    """an assistant: one helper process kept open"""
    def __init__(s, app): s.p = subprocess.Popen([app.exe, "--mcp"], stdin=subprocess.PIPE, stdout=subprocess.PIPE); s.n = 0; s.call("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "examiner", "version": "1"}}); s.send({"jsonrpc": "2.0", "method": "notifications/initialized"})
    def send(s, o): s.p.stdin.write((json.dumps(o) + "\n").encode()); s.p.stdin.flush()
    def call(s, m, p):
        s.n += 1; s.send({"jsonrpc": "2.0", "id": s.n, "method": m, "params": p})
        for l in s.p.stdout:
            o = json.loads(l.decode("utf8"))
            if o.get("id") == s.n: return o
        raise RuntimeError("the helper ended")
    def ask(s, name, **a):
        r = s.call("tools/call", {"name": name, "arguments": a}); x = r.get("result") or {}; t = "".join(c.get("text", "") for c in x.get("content", [])) or json.dumps(r)
        try: j = json.loads(t)
        except ValueError: j = {}
        return not x.get("isError") and "result" in r, t, j
    def close(s): s.p.stdin.close(); s.p.wait(20)
def assistants():
    A = App(r"C:\amq\assist"); A.start(45); a, b = Mcp(A), Mcp(A); ok, t, s1 = a.ask("snapshot"); hog = program("zzhog", mb=int(psutil.virtual_memory().total * .25 / 2**20), cpu=5); time.sleep(35); ok, t, s2 = b.ask("snapshot"); note("the two snapshots", (s1, s2)); m = "memory_used_pct"
    check("two assistants: two ids", "different", (s1["id"], s2["id"]), s1["id"] != s2["id"]); va, vb = a.ask("verify", id=s1["id"], goal=m), b.ask("verify", id=s2["id"], goal=m); note("the two verdicts", (va[1], vb[1]))
    check("two assistants: each is compared with its own snapshot", "first: degraded since %s; second: unchanged since %s" % (s1["taken"], s2["taken"]), [(x[2].get("verdict"), x[2].get("before_at")) for x in (va, vb)], va[2].get("before_at") == s1["taken"] and vb[2].get("before_at") == s2["taken"] and va[2].get("verdict") == "degraded" and vb[2].get("verdict") == "unchanged")
    box = {}; th = [threading.Thread(target=lambda c=c, n=n: box.__setitem__(n, [c.ask("snapshot")[2] for _ in range(4)])) for n, c in (("a", a), ("b", b))]; [x.start() for x in th]; [x.join() for x in th]; ids = [x.get("id") for l in box.values() for x in l]; check("both ask for 4 snapshots at the same moment", "8 different ids", ids, len(set(ids)) == 8 and None not in ids)
    o = b.ask("verify", id=s1["id"]); note("the second assistant uses the first one's id", o[1][:300]); a.close(); b.close(); end(hog); note("closed normally", A.quit()); A.start(45)
    a, b = Mcp(A), Mcp(A); r = a.ask("verify", id=s1["id"]); check("after a restart, before any new snapshot: the old id", "refused", r[1][:300], not r[0]); new = [b.ask("snapshot")[2] for _ in range(3)]; note("new ids", [x.get("id") for x in new])
    r = [a.ask("verify", id=x["id"]) for x in (s1, s2)]; check("after a restart and 3 new snapshots of another assistant: the old ids", "refused, never matched to another measurement", [(x[0], x[1][:260]) for x in r], not any(x[0] for x in r))
    c = Clock(); s = new[0]; t0 = dt.datetime.now()
    try:
        c.set(t0 + dt.timedelta(hours=23, minutes=30)); time.sleep(40); r = a.ask("verify", id=s["id"]); check("23.5 hours later the snapshot still answers", "answered", r[1][:200], r[0])
        c.set(t0 + dt.timedelta(hours=24, minutes=30)); time.sleep(40); r = a.ask("verify", id=s["id"]); check("24.5 hours later it has expired", "refused", r[1][:300], not r[0]); n = b.ask("snapshot"); r = a.ask("verify", id=s["id"]); check("and after another snapshot", "refused", r[1][:200], not r[0])
    finally: c.back()
    for x in (a, b): x.close()
    A.quit()
ASK = [("agent_passport", {}), ("ai_cost", {"days": 1}), ("agent_timeline", {"span": "today"}), ("history_day", {}), ("daily_summary", {"days": 1}), ("compare", {"metric": "cpu", "a": "today", "b": "yesterday"}), ("my_internet", {}), ("status", {}), ("what_happened", {"when": "today"}), ("incidents", {"days": 1}), ("agent_history", {"days": 1}), ("app_history", {"days": 1}), ("agents", {})]
def midnight():
    A = App(r"C:\amq\midnight"); c = Clock(); n = dt.datetime.now(); mid = (n + dt.timedelta(days=1)).replace(hour=0, minute=0, second=0, microsecond=0)
    try:
        c.set(mid - dt.timedelta(minutes=12)); cl = program("claude"); cx = program("codex"); p = program("zzlate"); A.start(); subprocess.run(["curl", "-s", "-o", "NUL", "https://speed.cloudflare.com/__down?bytes=90000000"], timeout=120)
        time.sleep(max(0, (mid - dt.timedelta(minutes=5) - dt.datetime.now()).total_seconds())); A.ask("mark_timeline", text="zzyesterday"); y = A.answers("before-midnight", ASK); end(cx, p); note("usage before midnight", text(D(A, "usage.txt"))); note("days before midnight", {k: text(f)[-400:] for k, f in files(A.data).items() if "aidays" in k})
        time.sleep(max(0, (mid + dt.timedelta(minutes=5, seconds=30) - dt.datetime.now()).total_seconds())); judge(A, mid, "running through midnight"); note("usage after midnight", text(D(A, "usage.txt")))
        note("closed normally", A.quit()); A.start(40); time.sleep(70); judge(A, mid, "started again after midnight"); A.open(["AI & Agents"]); time.sleep(2); shot("ai-after-midnight"); A.open(["Home"]); shot("home-after-midnight"); A.quit(); files_(A, mid)
    finally: c.back(); end(cl)
def D(A, n): return A.data + "\\" + n
def judge(A, mid, when):
    r = A.answers(when.replace(" ", "-"), ASK); el = (dt.datetime.now() - mid).total_seconds() / 60 + 1; g = lambda n: json.loads(next(v for k, v in r.items() if k.split()[0] == n).split("] ", 1)[1]); today = mid.strftime("%Y-%m-%d")
    q = [(x["instance"], k, x[k]["value"]) for x in g("agent_passport")["agents"] for k in ("active_today_min", "idle_today_min")]; check(when + ": an agent's minutes today", "active + idle at most %.0f" % el, q, bool(q) and sum(x[2] or 0 for x in q) <= el)
    d = g("ai_cost")["per_day"]; check(when + ": ai_cost for 1 day", "today only, at most %.2f h (one agent)" % (el / 60), d, all(x["day"] == today for x in d) and sum(x["agent_hours"] for x in d) <= el / 60 + .02)
    t = g("agent_timeline"); old = [x["t"] for x in t["points"] + t["events"] if x["t"] < today]; check(when + ": the timeline of today", "from midnight, nothing before", (t["from"], len(t["points"]), old[:5]), t["from"].startswith(today + " 00:00") and not old and bool(t["points"]))
    for k in ("history_day", "daily_summary"):
        v = next(v for a, v in r.items() if a.split()[0] == k); check(when + ": " + k + " of today", "nothing noted yesterday", v[:700], "zzyesterday" not in v and "codex" not in v.lower())
    w = g("what_happened"); mine = [x for x in w["changes"] if x[:10] == today]; n = re.search(r"(\d+) change", w["headline"]); note(when + ": what_happened's changes", (w["from"], w["changes_from"], w["changes"]))   # the changes begin a day earlier on purpose, dated and said (changes_from); the headline speaks of the time asked
    check(when + ": what_happened of today, its headline's number of changes", "%d (those of today), or it says from when" % len(mine), w["headline"], (int(n.group(1)) if n else 0) == len(mine) or bool(re.search("since|day before|yesterday|24 h", w["headline"]))); a = json.dumps(w.get("agents")) + json.dumps(w.get("programs")); check(when + ": what_happened of today, its agents and programs", "not the ones that ended yesterday", a[:900], "codex" not in a.lower() and "zzlate" not in a)
    for k in ("compare", "my_internet", "status"): note(when + ": " + k, next(v for a, v in r.items() if a.split()[0] == k)[:1800])
def files_(A, mid):
    today = mid.strftime("%Y-%m-%d"); f = text(D(A, "history\\" + today + ".csv")); l = f.splitlines(); late = [x for x in l if x[:2] in ("22", "23")]; check("the new day's file has only the new day's minutes", "first line 00:0x, none from 23:xx", (l[:1], l[-1:], late[:2]), bool(l) and not late)
    a = "".join(text(f) for n, f in files(A.data).items() if "aidays" in n); mine = [x.split(",") for x in a.splitlines() if x.startswith(today)]; el = (dt.datetime.now() - mid).total_seconds() / 60 + 1; check("the agents' day lines of the new day", "Claude Code only, at most %.0f minutes" % el, a, bool(mine) and all("Codex" not in x[1] and float(x[2]) <= el for x in mine))
    note("usage at the end", text(D(A, "usage.txt")))
part(assistants); part(midnight); end(*[p for p in made if p.poll() is None]); finish()
