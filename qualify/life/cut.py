"""4. A storage walk cut off half way (killed, closed, Stop): the last complete result is still there after a restart."""
from life import *
def walk():
    A = App(r"C:\amq\walk"); vdisk(mb=6000); fill("V:", 200, 10, 5000); A.start(); scan(A); ok = until(lambda: walked(A), 180); time.sleep(4); first = walked(A); shot("walk-1-complete"); note("first walk", (first or "")[:400])
    if not check("the test itself: a first walk of V: finishes", "storage-V.txt", bool(first), bool(first)): return
    fill("V:\\more", 3000, 40); g = A.ask("storage_growth", drive="V:", months=3)[1]; note("storage_growth after the first walk", g[:600])
    for how in ("killed", "closed normally", "Stop"):
        if not A.p.is_running(): A.start(30)
        scan(A); on = until(lambda: "Checking" in " ".join(e[0] for e in tree(A.window())) or os.path.exists(A.data + r"\storage-V.partial") or "Stop" in [e[0] for e in tree(A.window())], 8, .2); time.sleep(1.5); shot("walk-%s-in-the-middle" % how.split()[0]); mid = walked(A) == first
        if how == "Stop":
            try: A.press("Stop", secs=2)
            except RuntimeError: note("Stop wasn't there", True)
            time.sleep(4); A.quit()
        elif how == "killed": A.kill()
        else: A.quit()
        half = os.path.exists(A.data + r"\storage-V.partial"); now_ = walked(A); check("walk cut off (%s): the last complete result is still in its file" % how, "the same file", ("running when cut: %s" % on, "partial file: %s" % half, "same" if now_ == first else (now_ or "gone")[:300]), None if not on or not half and now_ != first and mid else now_ == first)
        A.start(30); storage(A); time.sleep(3); shot("walk-%s-after-restart" % how.split()[0]); w = [e[0] for e in tree(A.window()) if e[0]]; dump(A.window(), "walk-after-" + how.split()[0]); check("walk cut off (%s), after a restart: the page still has the result" % how, "Check again (not Scan now, not a new walk)", [x for x in w if re.search("Scan|Check again|Stop|d\\d+|read", x)][:12], "Check again" in w); now_ = walked(A)
        if now_ != first: note("the file after the restart (%s)" % how, (now_ or "gone")[:300]); first = now_ or first
    A.quit()
part(walk); finish()
