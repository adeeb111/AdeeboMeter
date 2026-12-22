"""A. The one who asked is gone in the middle of a check (assistant killed, command killed, Ctrl+C, the helper itself killed).
The next check is asked at once, as the next assistant would: how long until it answers, counted from the end of the first one?"""
import json, os, subprocess, sys, threading, time
from lib import *
from pyclient import once

R = Results("gone"); HERE = os.path.dirname(os.path.abspath(__file__)); rows = []; LIMIT = 10
open("ctrlc.py", "w").write("import ctypes,sys,time\nk=ctypes.windll.kernel32\nk.FreeConsole()\nassert k.AttachConsole(int(sys.argv[1]))\nk.SetConsoleCtrlHandler(None,True)\nk.GenerateConsoleCtrlEvent(0,0)\ntime.sleep(1)\n")
PING = ("run_check", {"id": "ping", "inputs": ["1.1.1.1", "600", "100"]}); MTR = ("run_check", {"id": "mtr", "inputs": ["example.com"]})
WAYS = [("assistant killed", PING), ("assistant killed", MTR), ("assistant killed", ("diagnose", {"family": "pc"})), ("helper killed", PING), ("command killed", PING), ("Ctrl+C in PowerShell", PING)]
def mine(app, word):
    out = []
    for q in psutil.process_iter(["exe", "cmdline"]):
        try:
            if (q.info["exe"] or "").lower() == app.exe.lower() and word in (q.info["cmdline"] or []): out.append(q)
        except psutil.Error: pass
    return out
def one(app, way, call, word):
    if word == "--mcp":
        p = subprocess.Popen(["node", "client.mjs", app.exe, json.dumps([call])], cwd=HERE, stdout=subprocess.PIPE)
        for l in p.stdout:
            if b"asking" in l: break
    elif way == "command killed": p = subprocess.Popen([app.exe, "--tool", "run_check", "id=ping", "inputs=1.1.1.1|600|100"], stdout=subprocess.DEVNULL)
    else:
        si = subprocess.STARTUPINFO(); si.dwFlags = 1; si.wShowWindow = 7
        p = subprocess.Popen(["powershell", "-NoProfile", "-Command", "& '%s' --tool run_check id=ping 'inputs=1.1.1.1|600|100' | Out-String" % app.exe], creationflags=subprocess.CREATE_NEW_CONSOLE, startupinfo=si); time.sleep(4)
    time.sleep(5); was = mine(app, word); busy = p.poll() is None and bool(was)
    if way == "helper killed": was[0].kill()
    elif way.startswith("Ctrl"): subprocess.run([sys.executable, "ctrlc.py", str(p.pid)], timeout=20)
    else: p.kill()
    t = time.time(); box = []
    th = threading.Thread(target=lambda: box.append((once(app.exe, ("run_check", {"id": "dig", "inputs": ["example.com"]}))[0], time.time() - t)), daemon=True); th.start()
    gone = None
    while time.time() - t < 200 and (th.is_alive() or gone is None):
        if gone is None and not any(q.is_running() for q in was): gone = round(time.time() - t, 1)
        time.sleep(.2)
    a = box[0] if box else None
    rows.append({"way": way, "check": call[0] + " " + str(call[1].get("id") or call[1].get("family") or ""), "was_running": busy, "asker_process_gone_s": gone, "next_answer_s": round(a[1], 1) if a else None, "next_ok": bool(a and a[0].ok), "said": a[0].text[:100] if a else "no answer in 200 s"}); say(rows[-1]); R.note("rows", rows)
    if p.poll() is None: p.kill()
for turn in range(2):
    for i, (way, call) in enumerate(WAYS):
        try:
            app = App(r"C:\amq\gone%d_%d" % (turn, i), ["mcp=2", "setupdone=1"]); app.start(25)   # a fresh start each time: the limits per 10 minutes begin anew
            one(app, way, call, "--mcp" if way in ("assistant killed", "helper killed") else "--tool"); app.quit()
        except Exception as e: rows.append({"way": way, "check": call[0], "was_running": False, "asker_process_gone_s": None, "next_answer_s": None, "next_ok": False, "said": "this suite stopped: %s: %s" % (type(e).__name__, e)}); say(rows[-1])
for way in dict.fromkeys(w for w, _ in WAYS):
    z = [r for r in rows if r["way"] == way]; short = [(r["check"], r["asker_process_gone_s"], r["next_answer_s"], r["next_ok"]) for r in z]
    R.add(way + ": a check was running at that moment", "every time", [r["was_running"] for r in z], all(r["was_running"] for r in z))
    R.add(way + ": the next check answers", "within %d s, every time (check, asker's process gone after s, answer after s, ok)" % LIMIT, short, all(r["next_ok"] and r["next_answer_s"] <= LIMIT for r in z))
    R.add(way + ": the asker's AdeeboMeter process is gone", "within %d s" % LIMIT, short, all(r["asker_process_gone_s"] is not None and r["asker_process_gone_s"] <= LIMIT for r in z))
sys.exit(R.finish())
