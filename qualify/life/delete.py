"""1. Delete all saved history, then a normal restart; the same with two files held open by another program."""
from life import *
A = App(r"C:\amq\delete"); D = A.data; now = dt.datetime.now()
ASK = [("agent_history", {"days": 60}), ("ai_cost", {"days": 60}), ("agent_timeline", {"span": "7d"}), ("app_history", {"days": 60}), ("sessions", {"days": 60}), ("app_compare", {"app": "zz", "days": 60}), ("storage_growth", {"months": 3}), ("ai_lab", {}), ("what_happened", {"hours": 48}),
       ("events_since", {"after": 0}), ("incidents", {"days": 60}), ("daily_summary", {"days": 60}), ("agent_passport", {}), ("agent_orphans", {}), ("privacy_log", {"days": 30}), ("security_events", {"hours": 168}), ("networks", {}), ("recent_events", {"hours": 72}), ("capabilities", {})]
def seed():
    """earlier days and an earlier month, in the program's own plain formats"""
    os.makedirs(D + r"\history", exist_ok=True); os.makedirs(D + r"\ledger", exist_ok=True)
    for i in (1, 2, 40):
        d = (now - dt.timedelta(days=i)); day = d.strftime("%Y-%m-%d"); mo = d.strftime("%Y-%m")
        open(D + r"\history\%s.csv" % day, "w", newline="").write("".join("%02d:%02d:00,0,20,50,3,2,14,70,1,5,30,0,300,2,1,zzseednet,4,2,0,e\r\n" % (m // 60, m % 60) for m in range(540, 900)))
        open(D + r"\history\%s-events.csv" % day, "w", newline="").write("14:00:10,2,net,zzseedevent\r\n")
        s = d.strftime("%Y-%m-%dT10:00"); e = d.strftime("%Y-%m-%dT10:30")
        open(D + r"\ledger\agents-%s.csv" % mo, "a", newline="").write("%s,%s,Aider,30,12,40,500,0,3,5,2,,0,normal,2.5,zzseednet,1:1\r\n" % (s, e))
        open(D + r"\ledger\aidays-%s.csv" % mo, "a", newline="").write("%s,Aider,30,2.5,0,0,0\r\n" % day)
        open(D + r"\ledger\sessions-%s.csv" % mo, "a", newline="").write("%s,%s,zzseedapp,,1,30,12,40,300,400,350,0,,,,,0,,,,,,,zzseednet\r\n" % (s, e))
        open(D + r"\ledger\agentline-%s.csv" % mo, "a", newline="").write("p,%s:00,1,5,400,,,20,50,,Aider~5~400~\r\ne,%s:00,started,Aider,Aider,,,,0\r\n" % (s, s))
def used(tag, a, b):
    """an agent and a program that end before the deletion, and one agent that runs right through it"""
    p, q = program(a), program(b); time.sleep(6 * 60 + 40); end(p, q); time.sleep(75)
    A.ask("mark_timeline", text=tag + "note"); scan(A)
    note("a finished walk of V:, " + tag, bool(until(lambda: walked(A), 240)))
def delete(tag):
    """Settings > History & data > Delete all saved history now > Yes, as a person does it"""
    h = A.open(); [x for x in tree(h) if x[0] == "Search settings"] or A.press("Settings", left=True); time.sleep(1); A.press("History & data.*", left=True); time.sleep(1); shot(tag + "-page"); A.press("Delete all saved history now")
def card(secs=10):
    """the question or notice over the window: (handle, its words)"""
    m = A.window(); w = until(lambda: [x for x in A.windows() if x[0] != m and x[2][2] - x[2][0] > 300 and 100 < x[2][3] - x[2][1] < 700 and any(e[0] in ("Yes", "OK") for e in tree(x[0]))], secs)
    return (w[0][0], [w[0][1]] + [e[0] for e in tree(w[0][0]) if e[0]]) if w else (None, [])
WIN = re.compile("Windows (started|installed|was|shut|stopped|closed)")   # what Windows' own log says is read again from there; judged apart
def left(t, marks): return {"with a name from before": holds(D, marks, ("AdeeboMeter.log",)), "with a time from before": {k: w[:3] for k, w in ((k, [l for l in v if not WIN.search(l)]) for k, v in times(D, dt.datetime(2026, 1, 1), t - dt.timedelta(seconds=61)).items()) if w}, "walks": [n for n, f in files(D).items() if n.startswith("storage-") and os.path.getmtime(f) < t.timestamp()]}
def bare(v):
    """the answer without its fixed words (notes, the trust part)"""
    try: j = json.loads(v.split("] ", 1)[1])
    except (ValueError, IndexError): return v
    for k in ("note", "trust", "from", "to", "read_at", "changes_from", "normal_from", "verify_with"): j.pop(k, None)
    for k in ("events", "changes"):
        if isinstance(j.get(k), list): j[k] = [x for x in j[k] if not WIN.search(json.dumps(x))]
    return json.dumps(j, ensure_ascii=False)
def said(tag, t, marks):
    r = {k: bare(v) for k, v in A.answers(tag, ASK).items()}; bad = {k: [m for m in marks if m.lower() in v.lower()] for k, v in r.items()}; bad = {k: v for k, v in bad.items() if v}
    for k, v in r.items():   # a time from before, in the answers that list what was recorded
        if k.split()[0] in ("agent_timeline", "agent_history", "sessions", "what_happened", "events_since", "recent_events", "incidents", "daily_summary"):
            for m in re.finditer(r"(\d{4}-\d\d-\d\d)[T ](\d\d:\d\d)(:\d\d)?", re.sub(r'"(from|to|read_at|changes_from|normal_from|taken|now)":\s*"[^"]*"', "", v)):
                x = dt.datetime.fromisoformat(m.group(1) + " " + m.group(2))
                if x < t - dt.timedelta(seconds=61): bad.setdefault(k, []).append(m.group(0)); break
    return bad
def plain():
    seed(); vdisk() and fill("V:", 300, 6, 20000); A.start(); cl = program("claude"); used("zzfirst", "codex", "zzbefore"); marks = ["codex", "zzbefore", "zzseed", "zzfirstnote", "aider"]
    b = said("1-before-the-deletion", now - dt.timedelta(days=99), marks); note("files with the names before", {k: len(v) for k, v in holds(D, marks).items()}); note("all files before", sorted(files(D)))
    seen = {m for v in b.values() for m in v}; check("the test itself: before the deletion the names are in the files and in the answers", "codex, zzbefore, seeds and a walk", (sorted(seen), bool(walked(A))), {"codex", "zzbefore", "zzseed", "aider"} <= seen and bool(walked(A)))
    delete("1-delete"); h, w = card(); note("the question", w); shot("1-delete-question"); A.press("Yes", h=h); t = dt.datetime.now(); time.sleep(3); h, w = card(3); shot("1-after-yes"); check("Delete with nothing held: no word about files left", "no notice", w, not w); h and A.press("OK", h=h)
    l = left(t, marks); check("right after the deletion the files hold nothing from before", "nothing", l, not any(l.values())); note("files right after", {n: os.path.getsize(f) for n, f in files(D).items()})
    b = said("1-right-after", t, marks); check("right after the deletion no answer holds anything from before", "nothing", b, not b)
    time.sleep(60); note("closed normally", A.quit()); l = left(t, marks); check("after a normal close the files hold nothing from before (an agent ran through the deletion)", "nothing", l, not any(l.values()))
    A.start(45); b = said("1-after-restart", t, marks); check("after the restart no answer holds anything from before", "nothing", b, not b); time.sleep(75); note("what Windows' own log says of the time before, read again", {k: [l for l in v if WIN.search(l)][:4] for k, v in times(D, dt.datetime(2026, 1, 1), t - dt.timedelta(seconds=61)).items()}); l = left(t, marks); check("and the files after the restart", "nothing", l, not any(l.values())); A.open(["My PC", MY_STORAGE]); time.sleep(2); shot("1-storage-after"); A.open(["AI & Agents"]); time.sleep(2); shot("1-ai-after")
def held():
    A.start(); marks = ["openclaw", "zzheld", "zzheldnote"]; used("zzheld", "openclaw", "zzheldapp"); a = next(iter([f for n, f in files(D).items() if re.match(r"ledger\\agentline-", n)]), None); b = D + r"\storage-V.txt"; b2 = D + r"\storage-V-history.txt"; note("held open", (a, b, os.path.exists(b)))
    note("files with the names before, second time", {k: len(v) for k, v in holds(D, marks).items()}); before = set(files(D))
    hs = [open(f, "rb") for f in (a, b) if f and os.path.exists(f)]; names = [os.path.relpath(h.name, D) for h in hs]   # opened for reading, the way a backup or a viewer does: writing is allowed, deleting isn't
    delete("2-delete"); h, w = card(); A.press("Yes", h=h); t = dt.datetime.now(); time.sleep(2); h, w = card(8); shot("2-notice"); note("the notice's words (UI Automation)", w)
    check("held files: the person is told that something is left", "a notice", w or "no notice", bool(w)); said_n = re.search(r"\d+", " ".join(w)); note("number said", said_n and said_n.group(0)); h and A.press("OK", h=h)
    l = left(t, marks); other = {k: [n for n in v if n not in names] for k, v in l.items()}; check("held files: every other file from before is gone", "only " + str(names), {k: v if k == "walks" else {n: l[k][n] for n in v} for k, v in other.items()}, not any(other.values())); note("left in all", l)
    time.sleep(20); b = {k: v for k, v in said("2-while-held", t, marks).items() if not k.startswith("agent_timeline")}; check("held files: no answer holds anything from before", "nothing, but the timeline, whose own file is held", b, not b); [x.close() for x in hs]
    note("closed normally, second time", A.quit()); A.start(45); b = {k: v for k, v in said("2-after-restart", t, marks).items() if not k.startswith("agent_timeline")}; check("held files, let go, then a restart: no answer holds anything from before", "nothing, but the timeline, whose own file was left and said", b, not b); l = left(t, marks); o = {k: [n for n in v if n not in names] for k, v in l.items()}; check("held files, let go, then a restart: the files", "nothing from before but the two said", o, not any(o.values()))
    delete("3-delete"); h, w = card(); A.press("Yes", h=h); time.sleep(3); h, w = card(3); l = left(t, marks); check("Delete again once nothing is held: all gone, no notice", "nothing left", (w, l), not w and not any(l.values())); A.quit()
part(plain); part(held); end(*[p for p in made if p.poll() is None]); finish()
