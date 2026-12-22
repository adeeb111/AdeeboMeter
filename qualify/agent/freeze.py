"""C. Does a person meet a frozen window while a PC diagnosis runs? The window is open on a page, nothing is clicked, an assistant asks
for the diagnosis, and Windows is asked every 0.1 s whether the window answers. Without a diagnosis first, as the comparison."""
import sys, time
from lib import *
from pyclient import once
R = Results("freeze"); rows = []
for turn in range(2):
    for page in ("Home", "Settings", "Toolbox", "My PC"):
        app = App(r"C:\amq\fr%d_%s" % (turn, page.replace(" ", "")), ["mcp=2", "setupdone=1"]); app.start(40); h = app.open_window(); time.sleep(3)
        e = [x for x in find(h, page) if x[2][0] < 220]
        if e: press(e[0][3])
        time.sleep(12); p = Pulse(app); time.sleep(40); calm, _ = p.end()   # nothing touched from here on
        p = Pulse(app); t = time.time(); a = once(app.exe, ("diagnose", {"family": "pc"}))[0]; took = time.time() - t; busy, over = p.end()
        shot("freeze-%s-%d" % (page.replace(" ", ""), turn)); rows.append({"page": page, "reached": bool(e), "calm_longest_s": calm, "diagnosis_longest_s": busy, "over_1_s": [[round(x[0] - (t - T0)), x[1]] for x in over], "diagnosis_took_s": round(took), "answered": a.ok}); say(rows[-1]); R.note("rows", rows); app.quit()
for page in ("Home", "Settings", "Toolbox", "My PC"):
    z = [r for r in rows if r["page"] == page]
    R.add("window on %s, no diagnosis: it answers" % page, "within 2 s (the program's own watchdog calls 2 s a freeze)", [r["calm_longest_s"] for r in z], all(r["reached"] and r["calm_longest_s"] < 2 for r in z))
    R.add("window on %s while a PC diagnosis runs: it answers" % page, "within 2 s", [(r["diagnosis_longest_s"], r["over_1_s"], r["answered"]) for r in z], all(r["reached"] and r["answered"] and r["diagnosis_longest_s"] < 2 for r in z))
sys.exit(R.finish())
