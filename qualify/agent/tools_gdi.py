"""C. Does opening the Toolbox's tools again and again keep creating window objects? The tools are opened from outside, in passes;
Windows' own count (GetGuiResources) is read on the list after each pass. Growth in every pass is a leak; a step early on and then
a level line is something made once."""
import sys, time
from lib import *
from pyclient import once
R = Results("tools_gdi"); app = App(r"C:\amq\gdi", ["mcp=2", "setupdone=1"]); app.start(45)
titles = {c["title"] for c in js(once(app.exe, ("list_checks", {}))[0].text)["checks"]}; h = app.open_window(); time.sleep(3)
nav = [e for e in tree(h) if e[0] == "Toolbox" and e[2][0] < 220]; press(nav[0][3]); time.sleep(3)
def listed():
    for go in range(12):
        tr = tree(h); it = {}
        for e in tr:
            if e[0] in titles and e[0] not in it: it[e[0]] = e[3]
        if len(it) >= 20: return it
        b = [e for e in tr if e[0] in ("All tools", "Toolbox", "Back") and e[2][0] > 220 and e[2][3] > e[2][1]]
        b = b or nav; press(b[go % len(b)][3]); time.sleep(.6)   # one of them is the way back to the list
    R.note("stuck_names", [e[0] for e in tr][:200]); shot("stuck"); raise RuntimeError("the list of tools didn't come back")
rows = []; opened = {}; END = time.time() + 45 * 60; steps = []
try:
    first = listed(); names = sorted(first)[::max(1, len(first) // 15)][:15]   # few tools, many passes: growth per pass shows itself; R.note("tools", names); shot("list"); r = app.reading(); rows.append({"pass": 0, "gdi": r["gdi"], "user": r["user"], "handles": r["handles"], "private_mb": r["private_mb"]})
    # the comparison: this suite only looks (reads all names of the window) and opens nothing. What that alone costs isn't the tools' doing
    for k in range(60): tree(h)
    time.sleep(8); q = app.reading(); R.note("after_60_looks_without_opening", {"before": rows[0], "after": q}); say(q); base = q["private_mb"]
    for n in range(1, 41):
        if time.time() > END: break
        it = listed(); ok = 0
        for name in names:
            c = it.get(name) or listed().get(name)
            if c is None: continue
            press(c); time.sleep(.35); ok += 1
            if ok == 5: shot("pass-%d-tool" % n)
            it = listed(); g = app.gdi(0); steps.append((n, name, g))
            if time.time() > END: break
        R.note("after_each_tool", steps); time.sleep(8); r = app.reading(); rows.append({"pass": n, "opened": ok, "gdi": r["gdi"], "user": r["user"], "handles": r["handles"], "private_mb": r["private_mb"]}); say(rows[-1]); R.note("rows", rows)
except Exception as e: R.add("the suite reaches the tools", "to the end", "%s: %s" % (type(e).__name__, e), False)
up = [(a[0], b[1], b[2] - a[2]) for a, b in zip(steps, steps[1:]) if a[0] == b[0] >= 2 and b[2] != a[2]]; R.note("tools_that_change_it_from_pass_2", up)
late = [r["gdi"] for r in rows if r["pass"] >= 2]; user = [r["user"] for r in rows if r["pass"] >= 2]
R.add("opening %d tools again and again" % len(rows and R.notes.get("tools", [])), "from the 2nd pass on, GDI and USER objects end at most 5 higher (the deep test's own limit)", [(r["pass"], r.get("opened"), r["gdi"], r["user"]) for r in rows], None if len(late) < 4 else late[-1] - late[0] <= 5 and user[-1] - user[0] <= 5)
m = max(r["private_mb"] for r in rows); R.add("private memory while tools are opened, hard limit", "at most 99 MB", "most %.1f MB" % m, m <= 99)
R.add("no freeze meanwhile", "no 'window froze' in the program's log", freezes(app) or "none", not freezes(app))
app.close_window(); time.sleep(120); R.note("two_minutes_after_closing", app.reading())
app.quit(); sys.exit(R.finish())
