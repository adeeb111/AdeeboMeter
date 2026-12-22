"""The release's own deep test, as a separate item (the one own-test call that is allowed), read the way build.yml reads it."""
import shutil, subprocess, sys, time
from lib import *
R = Results("deeptest"); app = App(r"C:\amq\deep"); t = time.time(); p = subprocess.Popen([app.exe, "--deeptest", "--minutes", "45"], cwd=app.dir)
peak = 0; code = None; last = 0
while time.time() - t < 55 * 60:
    code = p.poll()
    if code is not None: break
    try: peak = max(peak, psutil.Process(p.pid).memory_info().private / 2**20)
    except psutil.Error: pass
    if time.time() - last > 600: last = time.time(); shot("deep-%d" % ((time.time() - t) / 60)); say("running", round(time.time() - t), "s, private", round(peak), "MB at most")
    time.sleep(5)
if code is None: p.kill()
import glob
f = [x for x in glob.glob(app.dir + r"\**\AdeeboMeter-deeptest.txt", recursive=True)]; txt = open(f[0], encoding="utf-8-sig", errors="replace").read() if f else ""
for x in f + glob.glob(app.dir + r"\*.log"): shutil.copy(x, OUT)
print(txt); sec = time.time() - t; R.note("peak_private_mb", round(peak))
R.add("ends by itself", "inside 55 minutes", "exit %s after %.0f s" % (code, sec), code is not None, sec)
R.add("report written", "a report", "%d characters" % len(txt), txt != "")
R.add("no FAILED line", "none", [l for l in txt.splitlines() if " FAILED" in l][:12] or "none", txt != "" and " FAILED" not in txt)
R.add("not INCOMPLETE", "finished inside its cap", [l for l in txt.splitlines() if "INCOMPLETE" in l][:5] or "complete", txt != "" and "INCOMPLETE" not in txt)
R.add("exit code", 0, code, code == 0); R.add("ALL PASSED line", "present", [l for l in txt.splitlines() if "ALL PASSED" in l][:2], "ALL PASSED" in txt)
sys.exit(R.finish())
