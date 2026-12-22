"""4. A storage walk and an AI folder scan cut off half way: the last complete result stays. 6. The hour picked, and drive checks off."""
from life import *
def walk():
    A = App(r"C:\amq\walk"); vdisk(mb=6000); fill("V:", 200, 10, 5000); A.start(); storage(A); not walked(A) and "Stop" not in [e[0] for e in tree(A.window())] and A.press("(Scan now|Check again)"); ok = until(lambda: walked(A), 180); time.sleep(4); first = walked(A); shot("walk-1-complete"); note("first walk", (first or "")[:400])
    if not check("the test itself: a first walk of V: finishes", "storage-V.txt", bool(first), bool(first)): return
    fill("V:\\more", 3000, 40); g = A.ask("storage_growth", drive="V:", months=3)[1]; note("storage_growth after the first walk", g[:600])
    for how in ("killed", "closed normally", "Stop"):
        if not A.p.is_running(): A.start(30)
        storage(A); A.press("(Check again|Scan now)"); on = until(lambda: "Checking" in " ".join(e[0] for e in tree(A.window())) or os.path.exists(A.data + r"\storage-V.partial") or "Stop" in [e[0] for e in tree(A.window())], 8, .2); time.sleep(1.5); shot("walk-%s-in-the-middle" % how.split()[0]); mid = walked(A) == first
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
def ai():
    home = os.environ["USERPROFILE"]; d = home + r"\.codex"; fill(d, 20, 10, 1000); A = App(r"C:\amq\ai", softhour=-1, softmin=10)
    def scanned(): return "".join(text(f) for n, f in files(A.data).items() if "aistore-" in n)
    A.start(); until(scanned, 400, 3); full = scanned(); note("the first scan", full); size = 20 * 10 * 1000
    if not check("the test itself: a first scan of the AI folders is kept", "Codex, %d bytes" % size, full, "Codex,%d" % size in full): A.quit(); return
    a0 = A.ask("ai_lab")[2].get("ai_folders"); note("ai_lab after the first scan", a0); A.quit()
    # many more files than one scan may read (300,000 or 30 s): it can't finish. As on the next day, nothing is ready yet
    t = time.monotonic(); left = until_full(d, 330000, 600); note("files added", (left, round(time.monotonic() - t))); f = A.data + r"\tool-results.json"; os.path.exists(f) and os.remove(f)
    A.start(); until(lambda: "soft run: " in A.log().split("Start ")[-1] or scanned() != full, 420, 3); time.sleep(40); s = scanned(); a = A.ask("ai_lab"); note("ai_lab after the cut-off scan", a[1][:1500]); note("its log", A.log()[-1500:])
    n = size + left; got = [int(l.split(",")[2]) for l in s.splitlines() if ",Codex," in l]; note("sizes kept, whole then", (got, n)); marked = re.search("partial|not finished|at least|cut", s + json.dumps(a[2].get("ai_folders")), re.I)
    check("an AI folder scan that couldn't finish", "the last complete size (%d) stays, or the number is said to be partial; %d would be the whole" % (size, n), (s, json.dumps(a[2].get("ai_folders"))[:400]), size in got and all(x in (size, n) for x in got) or bool(marked)); A.quit(); A.start(40); check("and after a restart", "the same", A.ask("ai_lab")[2].get("ai_folders"), scanned() == s); A.quit()
def until_full(d, count, secs):
    """empty-ish files, 1 byte each, eight threads"""
    done = [0] * 8; stop = time.monotonic() + secs
    def go(k):
        for i in range(count // 8 // 500):
            p = "%s\\big\\%d\\%d" % (d, k, i); os.makedirs(p, exist_ok=True)
            for j in range(500):
                with open("%s\\%d" % (p, j), "wb") as f: f.write(b"x")
            done[k] += 500
            if time.monotonic() > stop: return
    th = [threading.Thread(target=go, args=(k,)) for k in range(8)]; [x.start() for x in th]; [x.join() for x in th]; return sum(done)
def background(A): return {"log": [l for l in A.log().split("Start ")[-1].splitlines() if re.search("soft run|drive check: .*walk|catching up", l)], "walk files": [n for n in files(A.data) if n.startswith("storage-")], "kept answers": len(re.findall('"id"', text(A.data + r"\tool-results.json"))) if os.path.exists(A.data + r"\tool-results.json") else 0}
def hour():
    """the hour picked is 11; Windows' clock says 10:47"""
    c = Clock(); n = dt.datetime.now(); A = App(r"C:\amq\hour", softhour=11, drivecheck=1); eleven = n.replace(hour=11, minute=0, second=0) + dt.timedelta(days=1)
    try:
        c.set(eleven - dt.timedelta(minutes=13)); A.start(); load = program("zzload", secs=360, mb=20, cpu=99); l2 = program("zzload2", secs=360, mb=20, cpu=70); time.sleep(max(0, (eleven - dt.datetime.now()).total_seconds() - 20)); b = background(A); note("processor in use meanwhile", psutil.cpu_percent(3))
        check("nothing runs in the background before the hour picked (6 minutes of a busy PC, 6 quiet)", "no soft run, no drive walk, no kept answer", b, not b["log"] and not b["walk files"]); time.sleep(20); ok = until(lambda: [x for x in background(A)["log"] if "soft run" in x] or background(A)["kept answers"] > 3, 420, 5); time.sleep(5); b = background(A); check("after the hour it runs", "a soft run within 7 minutes", b, bool(ok))
    finally: c.back(); end(*[p for p in made if p.poll() is None])
    A.quit()
def closed():
    """automatic drive checks off: opening My storage starts nothing"""
    A = App(r"C:\amq\closed", drivecheck=0); A.start(); A.open(["My PC", "My storage"]); time.sleep(20); shot("drive-checks-off"); w = [e[0] for e in tree(A.window()) if e[0]]; b = background(A); f = [n for n in files(A.data) if n.startswith("storage-")]
    check("automatic drive checks off: opening My storage starts no walk", "no Stop button, no file of a walk", ("Stop" in w, f, b["log"]), "Stop" not in w and not f); A.quit()
part(closed); part(walk); part(hour); part(ai); finish()
