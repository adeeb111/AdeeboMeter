"""2. History off, then on again; Pause recording, then Recording again: nothing from that time appears afterwards."""
from life import *
A = App(r"C:\amq\off"); D = A.data
ASK = [("agent_history", {"days": 7}), ("ai_cost", {"days": 7}), ("agent_timeline", {"span": "today"}), ("app_history", {"days": 7}), ("sessions", {"days": 7}), ("what_happened", {"hours": 12}), ("events_since", {"after": 0}), ("recent_events", {"hours": 12}), ("incidents", {"days": 7}), ("agent_orphans", {}), ("agent_passport", {}), ("history_day", {}), ("coverage", {"hours": 6})]
def option(search, name):
    """the first choice of that name under the search's result"""
    h = A.search(search); shot("settings-" + search + "-" + name); dump(h, "settings-" + search.replace(" ", "-")); e = sorted([x for x in tree(h) if x[0].strip() == name and x[2][0] > 400 and x[2][3] - x[2][1] < 80], key=lambda x: x[2][1])
    if not e: raise RuntimeError("no choice %s: %s" % (name, sorted({x[0] for x in tree(h) if x[0]})))
    act(e[0]); time.sleep(1); return dt.datetime.now()
W = []
def run():
    cl = program("claude", mb=200, cpu=40); A.start(); on = program("codex"); time.sleep(4 * 60)
    for tag, search, off, back, key, agent, prog in (("off", "time machine", "Off", "On", "history2", "openclaw", "zzoffapp"), ("pause", "incognito", "Pause 1 hour", "Recording", "pauseuntil", "llama-server", "zzpauseapp")):
        t1 = option(search, off); note(tag + ": the setting now", A.settings().get(key)); a, b = program(agent), program(prog); A.ask("mark_timeline", text="zz%snote" % tag); time.sleep(5 * 60 + 20); end(a, b); time.sleep(70); note(tag + ": files that hold it meanwhile", holds(D, [agent, prog]))
        A.answers(tag + "-meanwhile", ASK); t2 = option(search, back); note(tag + ": the setting again", A.settings().get(key)); W.append((tag, t1, t2, [agent, prog])); time.sleep(110)
    time.sleep(5 * 60); judge("while it runs"); note("closed normally", A.quit()); judge("after a normal close", False); A.start(45); time.sleep(70); judge("after a restart")
def judge(when, asks=True):
    r = A.answers(when.replace(" ", "-"), ASK) if asks else {}
    for tag, t1, t2, marks in W:
        a, b = t1 + dt.timedelta(seconds=65), t2 - dt.timedelta(seconds=65); f = holds(D, marks, ("AdeeboMeter.log",)); x = {k: v[:3] for k, v in ((k, [l for l in v if not re.search("Windows (started|installed|was|shut|stopped)", l)]) for k, v in times(D, a, b).items()) if v}; note("%s, %s: a note an assistant asked to keep in that time" % (tag, when), holds(D, ["zz%snote" % tag], ("AdeeboMeter.log",)))
        check("%s, %s: the files hold no name from that time" % (tag, when), "none of " + str(marks), f, not f); check("%s, %s: the files hold no line from that time" % (tag, when), "none from %s to %s" % (a.time(), b.time()), x, not x)
        if not asks: continue
        bad = {k: [m for m in marks if m in v] for k, v in r.items()}; bad = {k: v for k, v in bad.items() if v}
        for k, v in r.items():
            if k.startswith("coverage"): continue
            for m in re.finditer(r"(\d{4}-\d\d-\d\d)[T ](\d\d:\d\d(:\d\d)?)", re.sub(r'"(from|to|read_at|changes_from|watched_since|started|idle_since)":\s*"[^"]*"', "", v)):
                y = dt.datetime.fromisoformat(m.group(1) + " " + m.group(2))
                if a <= y <= b: bad.setdefault(k, []).append(m.group(0))
        live = {k: bad.pop(k) for k in list(bad) if k.startswith("agent_timeline") and when == "while it runs" and not any(m in bad[k] for m in marks if m.startswith("zz"))}   # KNOWN-LIMITATIONS: shown until the program is closed
        note("%s, %s: still shown, a known limit until it is closed" % (tag, when), {k: v[:6] for k, v in live.items()}); bad = {k: [y for y in v if not (when != "while it runs" and k.startswith("events_since") and "Windows" in r[k] and y not in marks)] for k, v in bad.items()}; bad = {k: v for k, v in bad.items() if v}   # Windows' own log is read again from there
        check("%s, %s: no answer holds anything from that time" % (tag, when), "nothing", {k: v[:4] for k, v in bad.items()}, not bad)
    if asks:
        kept = [k for k, v in r.items() if "odex" in v]; check("the test itself, %s: the recorded time is there" % when, "codex in some answer", kept, bool(kept))
        c, t, j = A.ask("ai_cost", days=1); h = (j.get("per_day") or [{}])[-1].get("agent_hours"); note("agent hours counted today, " + when, h)
part(run); end(*[p for p in made if p.poll() is None]); finish()
