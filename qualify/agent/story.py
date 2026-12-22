"""One whole assistant's story: something is wrong -> find it -> run the check -> snapshot -> change the machine -> verify.
The fault is ours: a program that keeps almost the whole processor busy. The change is ours: it is ended."""
import subprocess, sys, time, os
from lib import js, psutil, say
def tell(R, route, ask):
    hogs = [subprocess.Popen([sys.executable, "-c", "while True: pass"]) for _ in range(os.cpu_count())]; time.sleep(60)
    try:
        busy = psutil.cpu_percent(5); a = ask("status", {}); d = js(a.text) or {}; R.add("story over %s, 1 notice: status shows the busy processor" % route, "within 15 points of Windows' %.0f%%" % busy, d.get("pc"), a.ok and abs((d.get("pc") or {}).get("cpu_pct", -99) - busy) <= 15)
        a = ask("diagnose", {"family": "pc"}); d = js(a.text) or {}; low = a.text.lower(); R.note("story_diagnose_" + route, a.text)
        R.add("story over %s, 2 find: the diagnosis blames the processor" % route, "level 1 or 2 and the processor or python in the headline", {k: d.get(k) for k in ("headline", "level", "confidence")}, a.ok and d.get("level", 0) >= 1 and any(w in str(d.get("headline")).lower() for w in ("processor", "cpu", "python")), a.sec)
        R.add("story over %s: the diagnosis keeps its published time" % route, "120 s at most (5 s more for the way)", "%.1f s with every processor thread busy" % a.sec, a.sec <= 125)
        # since 4f0e09f3 the public page says "about 160 s with the processor full"; the older promise above stays in the suite
        R.add("story over %s: the diagnosis keeps the time the page states since 4f0e09f3" % route, "about 160 s with the processor full (5 s more for the way)", "%.1f s; complete: %s, says what it left out: %s" % (a.sec, d.get("complete"), bool(d.get("not_measured"))), a.sec <= 165 and (d.get("complete") is not False or bool(d.get("not_measured"))))
        a = ask("run_check", {"id": "pcwhy"}); R.note("story_check_" + route, a.text); R.add("story over %s, 3 check: Why is this PC struggling names the program" % route, "python in the rows", a.text[:300], a.ok and "python" in a.text.lower(), a.sec)
        s = ask("snapshot", {}); sid = (js(s.text) or {}).get("id"); R.add("story over %s, 4 snapshot" % route, "an id", sid, bool(sid))
    finally: [h.kill() for h in hogs]
    time.sleep(45); v = ask("verify", {"id": sid, "goal": "cpu_pct"}); d = js(v.text) or {}
    R.add("story over %s, 5 verify after ending the program" % route, "improved", {k: d.get(k) for k in ("verdict", "judged_on")} or v.text[:200], d.get("verdict") == "improved", v.sec)
