"""Does physical.ps1 itself work? A few minutes on GitHub: to its end, stopped by the STOP file, stopped by Ctrl+C, refused beside a running copy."""
import glob, shutil, subprocess, sys, time
from lib import *
R = Results("physical_test"); S = os.path.join(os.path.dirname(os.path.abspath(__file__)), "physical.ps1")
def args(folder, minutes, *more): return ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", S, "-Exe", EXE_SRC, "-Hours", str(minutes / 60), "-EverySeconds", "5", "-WarmMinutes", "1", "-Folder", folder] + list(more)
def alive(): return [p.pid for p in psutil.process_iter(["name"]) if p.info["name"] == "AdeeboMeter.exe"]
def report(folder, name):
    p = os.path.join(folder, "report.json"); shutil.copytree(folder, os.path.join(OUT, name), ignore=shutil.ignore_patterns("portable")); return json.load(open(p, encoding="utf-8-sig")) if os.path.exists(p) else None
def ok(d, by): return bool(d) and by in d["stopped_by"] and d["readings"] >= 5 and all(c["result"] == "pass" for c in d["checks"] if c["name"] in ("leaves when asked", "never ended by itself")) and not alive()
f = r"C:\amq\ph1"; t = time.time(); r = subprocess.run(args(f, 6, "-OpenWindow", "-KeepAwake"), capture_output=True, text=True, timeout=700); d = report(f, "to-the-end"); print(r.stdout[-3000:], r.stderr[-1500:])
R.add("runs to its end and reports", "stopped by: time is up, AdeeboMeter left by itself, nothing left running", d and [d["stopped_by"], d["readings"], [(c["name"], c["result"], c["got"]) for c in d["checks"]]] or r.stderr[-600:], ok(d, "time is up"), time.time() - t)
f = r"C:\amq\ph2"; p = subprocess.Popen(args(f, 30)); time.sleep(75); open(f + r"\STOP", "w").close()
try: p.wait(60)
except subprocess.TimeoutExpired: p.kill()
d = report(f, "stop-file"); R.add("the STOP file stops it cleanly", "report written, nothing left running", d and [d["stopped_by"], d["readings"], alive()], ok(d, "STOP"))
f = r"C:\amq\ph3"; p = subprocess.Popen(args(f, 30), creationflags=subprocess.CREATE_NEW_CONSOLE); time.sleep(75)
subprocess.run([sys.executable, "-c", "import ctypes,sys,time\nk=ctypes.windll.kernel32\nk.FreeConsole()\nassert k.AttachConsole(%d)\nk.SetConsoleCtrlHandler(None,True)\nk.GenerateConsoleCtrlEvent(0,0)\ntime.sleep(1)" % p.pid])
try: p.wait(60)
except subprocess.TimeoutExpired: p.kill()
d = report(f, "ctrl-c"); R.add("Ctrl+C stops it cleanly", "report written, nothing left running", d and [d["stopped_by"], d["readings"], alive()], ok(d, "Ctrl+C") or ok(d, "by hand"))
app = App(r"C:\amq\own"); app.start(20); r = subprocess.run(args(r"C:\amq\ph4", 1), capture_output=True, text=True, timeout=120); R.add("beside a running AdeeboMeter it refuses and leaves that one alone", "exit 3, the other still runs", [r.returncode, r.stdout.strip()[:200], app.p.is_running()], r.returncode == 3 and app.p.is_running())
app.quit(); sys.exit(R.finish())
