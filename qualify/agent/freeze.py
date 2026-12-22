"""C. Does a person meet a frozen window while a PC diagnosis runs? Half of the rounds nothing is clicked and the program's own watchdog
is read; in the other half the menu is clicked with the mouse and timed until the screen changes, first in quiet, then during the diagnosis."""
import sys, threading, time
from lib import *
from pyclient import once
R = Results("freeze"); rows = []; PAIRS = [("Home", "Settings"), ("Toolbox", "My PC")]
def ticks(app, since):
    """'slow tick' lines of the window after the diagnosis began: (seconds after its start, ms)"""
    out = []
    for l in open(os.path.join(app.dir, "AdeeboMeter.log"), encoding="utf-8-sig", errors="replace"):
        m = re.match(r"(\S+ \S+)\s+slow tick: .*?(\d+) ms", l)
        if m:
            at = time.mktime(time.strptime(m.group(1), "%Y-%m-%d %H:%M:%S")) - since
            if at >= -1: out.append((round(at), int(m.group(2))))
    return out
for turn in range(4):
    for pair in PAIRS:
        hands = turn % 2 == 1; app = App(r"C:\amq\fr%d_%d" % (turn, PAIRS.index(pair)), ["mcp=2", "setupdone=1"]); app.start(40); h = app.open_window(); time.sleep(3); tr = tree(h)
        spots = [[x for x in tr if x[0] == p and x[2][0] < 220] for p in pair]; ok = all(spots); spots = [x[0] for x in spots if x]
        press(spots[0][3]); time.sleep(12); row = {"page": pair[0] if not hands else "/".join(pair), "clicked": hands, "reached": ok}
        if hands: end = time.time() + 30; row["quiet_slowest_click_s"] = max(x[1] for x in Clicks([x[2] for x in spots]).go(lambda: time.time() > end).took)
        box = []; t = time.time(); th = threading.Thread(target=lambda: box.append(once(app.exe, ("diagnose", {"family": "pc"}))[0]), daemon=True); th.start()
        if hands:
            c = Clicks([x[2] for x in spots]).go(lambda: not th.is_alive()).took; row["clicks"] = len(c); row["slowest_click_s"] = max(x[1] for x in c); row["over_1_s"] = [(round(x[0] - t, 1), x[1]) for x in c if x[1] > 1]
        th.join(200); row["answered"] = bool(box) and box[0].ok; row["took_s"] = round(time.time() - t); time.sleep(4); row["watchdog"] = freezes(app); row["slow_ticks"] = ticks(app, t); shot("freeze-%d-%d" % (turn, PAIRS.index(pair))); rows.append(row); say(row); R.note("rows", rows); app.quit()
a = [r for r in rows if not r["clicked"]]; b = [r for r in rows if r["clicked"]]
R.add("PC diagnosis with the window open, nothing clicked", "no 'window froze' in the program's log (2 s and more)", [(r["page"], r["watchdog"]) for r in a], all(r["reached"] and r["answered"] and not r["watchdog"] for r in a))
R.add("the menu in quiet: click until the entry is blue", "within 1 s", [r["quiet_slowest_click_s"] for r in b], all(r["quiet_slowest_click_s"] <= 1 for r in b))
R.add("the menu while a PC diagnosis runs: click until the entry is blue", "within 2 s", [(r["page"], r["clicks"], r["slowest_click_s"], r["over_1_s"]) for r in b], all(r["answered"] and r["slowest_click_s"] < 2 for r in b))
R.add("the program's log in those rounds", "no 'window froze'", [r["watchdog"] for r in b], all(not r["watchdog"] for r in b))
R.add("the window's own tick while a PC diagnosis runs", "none over 200 ms", [(r["page"], r["slow_ticks"]) for r in rows], all(ms <= 200 for r in rows for _, ms in r["slow_ticks"]))
sys.exit(R.finish())
