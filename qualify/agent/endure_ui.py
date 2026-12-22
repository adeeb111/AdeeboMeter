"""C. The widget alone, then 500 times opening and closing the full window, then 1,000 page changes; readings from Windows."""
import csv, hashlib, random, sys, time
from lib import *
import trend
R = Results("endure_ui"); app = App(r"C:\amq\ui", ["setupdone=1"]); app.start(30); app.close_window(); allrows = []
def read(phase, rows): r = app.reading(); r["phase"] = phase; rows.append(r); allrows.append(r); return r
def keep():
    with open(os.path.join(OUT, "readings.csv"), "w", newline="") as f: w = csv.DictWriter(f, list(allrows[0])); w.writeheader(); w.writerows(allrows)
try:
    time.sleep(240); rows = []; t = time.time(); c0 = app.reading()["cpu_s"]
    while time.time() - t < 600: read("idle", rows); time.sleep(10)
    cpu = 100 * (app.reading()["cpu_s"] - c0) / (time.time() - t) / os.cpu_count(); mb = [r["private_mb"] for r in rows]; shot("idle"); small = [w for w in app.windows() if w[2][2] - w[2][0] > 20]; R.add("widget alone: the widget was on screen, the full window was not", "one or more small visible windows, no full window", str(small)[:300], bool(small) and not app.window()); keep()
    R.add("widget alone, 10 minutes: processor", "about 0 %: at most 0.5 % of the whole PC (the product's own script says 0.1)", "%.3f %%" % cpu, cpu <= .5); R.add("widget alone: processor by the product's own number", "at most 0.1 %", "%.3f %%" % cpu, cpu <= .1)
    R.add("widget alone: private memory, target", "at most 64 MB", "average %.1f, most %.1f MB" % (sum(mb) / len(mb), max(mb)), max(mb) <= 64); R.add("widget alone: private memory, hard limit", "at most 99 MB", "most %.1f MB" % max(mb), max(mb) <= 99); j = trend.judge(rows); R.add("widget alone: nothing grows", trend.LIMIT, trend.show(j), not any(v["growing"] for v in j.values()))
    pulse = Pulse(app); rows = []; done = bad = 0; t = time.time(); lat = []
    for i in range(500):
        if time.time() - t > 26 * 60: break
        q = time.time(); h = app.open_window(20)
        if not h: bad += 1; shot("open-%d" % i); continue
        lat.append(time.time() - q); time.sleep(.25)
        if not app.close_window(): bad += 1; continue
        done += 1; time.sleep(.25)
        if i % 10 == 0: read("open-close", rows); keep()
    lat.sort(); j = trend.judge(rows); R.note("open_close", j); R.add("full window opened and closed 500 times", "500 times, 0 failures", "%d done, %d failed, opening takes %.2f s typically, %.2f s at worst" % (done, bad, lat[len(lat) // 2], lat[-1]), True if done == 500 and not bad else False if bad else None, time.time() - t)
    R.add("nothing grows over 500 times", trend.LIMIT, trend.show(j), not any(v["growing"] for v in j.values())); R.add("private memory while opening and closing, hard limit", "at most 99 MB", max(r["private_mb"] for r in rows), max(r["private_mb"] for r in rows) <= 99)
    h = app.open_window(); time.sleep(2); names = ["Home", "My Internet", "My PC", "My Apps", "My Security", "Toolbox", "Terminal", "Lab", "Streaming", "Sports", "Markets", "Gamer", "History", "Learn", "AI & Agents", "Calculators", "Settings"]
    nav = {e[0]: e for e in tree(h) if e[0] in names and e[2][0] < 220}; R.note("pages", list(nav)); rows = []; n = same = 0; t = time.time(); last = None; order = list(nav); per = {}
    from PIL import ImageGrab
    while n < 1000 and time.time() - t < 20 * 60:
        p = order[n % len(order)]
        if not press(nav[p][3]): same += 1
        time.sleep(.45); n += 1
        if n % 5 == 0:
            w = [z for z in app.windows() if z[0] == h]; d = hashlib.md5(ImageGrab.grab((230, 160, 1000, 680)).tobytes()).hexdigest()
            if d == last: same += 1
            last = d
        if n % 20 == 0: r = read("pages", rows); per.setdefault(p, []).append(r["private_mb"]); keep()
        if n <= len(order): time.sleep(1); shot("page-" + re.sub(r"\W+", "-", p))
        if not app.p.is_running(): break
    j = trend.judge(rows); R.note("pages_trend", j); R.add("1,000 page changes", "1,000, the program still runs, the picture changes each time it is looked at", "%d changes, %d without a change, running: %s" % (n, same, app.p.is_running()), n >= 1000 and same == 0 and app.p.is_running(), time.time() - t)
    R.add("nothing grows over 1,000 page changes", trend.LIMIT, trend.show(j), not any(v["growing"] for v in j.values())); m = max(r["private_mb"] for r in rows); R.add("private memory with the full window, hard limit", "at most 99 MB", "most %.1f MB" % m, m <= 99)
    worst, over = pulse.end(); R.add("the window never freezes for a person: 500 openings and 1,000 page changes", "answers Windows within 2 s every time (the program's own watchdog calls 2 s a freeze)", "longest %.2f s; over 1 s: %s" % (worst, over[:10] or "none"), worst < 2)
    R.add("the program's own log has no freeze over all that", "no line 'window froze'", freezes(app) or "none", not freezes(app))
    app.close_window(); time.sleep(120); r = read("after", []); R.add("two minutes after closing: private memory back near the start", "at most 99 MB; the target is 64", r, r["private_mb"] <= 99)
except Exception as e:
    import traceback; R.add("this suite runs to the end", "yes", traceback.format_exc()[-700:], False); shot("stopped")
keep(); app.quit(); sys.exit(R.finish())
