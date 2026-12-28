# AdeeboMeter for Linux - pulls the device's own plug: the disk is copied as it is at that moment, and the engine starts on the copy.
# Run by powercut.sh. The disk is an ext4 image; its backing file holds what the file system has really sent to the disk, so the copy
# is what a pulled plug leaves (a real disk may also lose what sits in its own cache, which only the flush the engine asks for empties).
import errno, glob, os, random, shutil, signal, subprocess, sys, threading, time, traceback, uuid
import rig
from rig import Bad, Engine, Net, sh, clock

EXE, WORK = sys.argv[1], sys.argv[2]; ONLY = sys.argv[3:]; CUTS = int(os.environ.get("AB_CUTS") or 5)   # cuts a disk, on four disks
FAST = "router_seconds=1\ninternet_seconds=5\n"; results = []; out = threading.Lock()

def say(ok, name, text):
    with out: results.append((ok, name)); print("%-7s %-12s %s" % ("PASS" if ok else "FAIL", name, text), flush=True)

class Disk:
    def __init__(self, dir, mb=24, opts=""):
        os.makedirs(dir, exist_ok=True); self.img, self.at = os.path.join(dir, "disk.img"), os.path.join(dir, "disk"); os.makedirs(self.at, exist_ok=True); self.opts = opts
        with open(self.img, "wb") as f: f.truncate(mb << 20)
        sh("mkfs.ext4", "-q", "-F", "-m", "0", self.img); self.mount(self.img, self.at)
    def mount(self, img, at): os.makedirs(at, exist_ok=True); sh("mount", "-o", "loop" + ("," + self.opts if self.opts else ""), img, at)
    def pull(self, to):
        """the disk as it is right now: no sync, and not a mixture of two moments (read again if something was written meanwhile)"""
        def read():
            with open(self.img, "rb") as f: return f.read()
        a = read()
        for _ in range(50):
            t = time.time(); b = read()
            if a == b: break
            a = b
        else: raise Bad("the disk never stood still for one read")
        with open(to, "wb") as f: f.write(b)
        return t
    def close(self, at=None): sh("umount", at or self.at, check=False)

class Flapper(threading.Thread):
    """the router and the line, out and back, so there is always something being written"""
    def __init__(self, net, seed): super().__init__(daemon=True); self.net, self.r, self.end = net, random.Random(seed), threading.Event()
    def run(self):
        if self.end.wait(20): return
        while True:
            for on in (0, 1):
                for f in ([self.net.router] if self.k() else [self.net.line]) if on == 0 else [self.net.router, self.net.line]: f(on)
                if self.end.wait(self.r.uniform(25, 45) if on == 0 else self.r.uniform(12, 25)): return
    def k(self): return self.r.random() < 0.5

class Watcher(threading.Thread):
    """a caller like MindBot: every line it was given, and when"""
    def __init__(self, e): super().__init__(daemon=True); self.e, self.got, self.end, self.bad = e, {}, threading.Event(), ""
    def run(self):
        after = 0; k = lambda e: e["id"]
        while not self.end.wait(0.4):
            try: v = self.e.ask("events_since", {"after": after, "limit": 100})
            except Bad as x:
                if not self.end.is_set(): self.bad = str(x)
                continue
            t = time.time()
            for e in v["events"]:
                if e["id"] in self.got: self.bad = "event %s given twice" % e["id"]
                self.got[e["id"]] = (t, e)
            after = max([after] + [e["id"] for e in v["events"]])

def same(a, b): return all(a[k] == b[k] for k in ("id", "time", "level", "kind", "what"))
def ids(ev): return [int(e["id"]) for e in ev]
def in_order(ev, who):
    i = ids(ev)
    if len(set(i)) != len(i): raise Bad("%s: a number is there twice: %s" % (who, sorted(x for x in set(i) if i.count(x) > 1)[:5]))
    if i != sorted(i): raise Bad("%s: numbers out of order" % who)

def cuts(name, seed, opts):
    """one disk, CUTS pulled plugs at random moments, each started again on its own copy as another boot"""
    dir = os.path.join(WORK, name); home = after = disk = e = None; done = 0
    try:
        disk = Disk(dir, opts=opts); home = Net(name + "h", os.path.join(dir, "home")); after = Net(name + "a", os.path.join(dir, "after"))
        e = Engine(EXE, home, os.path.join(dir, "home"), data=os.path.join(disk.at, "data"), conf=FAST, boot=str(uuid.UUID(int=seed))).start(); w = Watcher(e); w.start(); f = Flapper(home, seed); f.start(); r = random.Random(seed * 7); time.sleep(45)
        for n in range(1, CUTS + 1):
            time.sleep(r.uniform(4, 28)); copy = os.path.join(dir, "cut%d.img" % n); at = os.path.join(dir, "cut%d" % n); t = disk.pull(copy); had = {i: ev for i, (seen, ev) in list(w.got.items()) if seen < t - 1}
            who = "%s cut %d" % (name, n); e2 = None; disk.mount(copy, at)
            try:
                raw = Engine(EXE, after, os.path.join(dir, "run%d" % n), data=os.path.join(at, "data"), conf=FAST, boot=str(uuid.uuid4())); e2 = raw.start(); time.sleep(2)
                ev = e2.events(); in_order(ev, who); now = {x["id"]: x for x in ev}; top = max(list(had) + [0])
                lost = [x for i, x in had.items() if i not in now or not same(now[i], x)]
                if lost: raise Bad("%d of %d lines it had confirmed are gone or changed, the first: #%d %s %s %s" % (len(lost), len(had), lost[0]["id"], lost[0]["time"], lost[0]["kind"], lost[0]["what"][:80]))
                power = [x for x in ev if x["kind"] == "power" and "lost its power" in x["what"]]
                if not power: raise Bad("it doesn't say the device lost its power; the last lines: %s" % [(x["id"], x["kind"], x["what"][:60]) for x in ev[-3:]])
                if power[-1]["id"] <= top: raise Bad("the power line has number %d, but %d was given out before the cut" % (power[-1]["id"], top))
                # was an outage open when the plug went? by its own lines before the power line
                inet = [x for x in ev if x["kind"] == "inet" and x["id"] < power[-1]["id"]]; opened = inet[-1] if inet and inet[-1]["level"] == 2 else None
                o = e2.outages()
                if opened:
                    mine = [x for x in o if x["start"] == opened["time"]]
                    if len(mine) != 1 or mine[0]["end_known"] or mine[0]["ongoing"]: raise Bad("the outage open at the cut (since %s) isn't closed with an unknown end: %s" % (opened["time"], mine or o))
                if any(x["ongoing"] for x in o): raise Bad("an outage goes on, on a network that works: %s" % o[-1])
                done += 1; out.acquire(); print("        %s at %s: %d lines confirmed, all there%s" % (who, clock(t), len(had), "; the open outage closed, end not known" if opened else ""), flush=True); out.release()
            except Bad as x: raise Bad("%s at %s: %s; log: %s" % (who, clock(t), x, e2.tail(3) if e2 else raw.tail(3)))
            finally:
                if e2: e2.stop()
                else: raw.stop()
                disk.close(at)
            os.remove(copy)
        if not e.alive(): raise Bad("the engine itself ended: " + e.tail())
        if w.bad: raise Bad("the caller had trouble: " + w.bad)
        w.end.set(); f.end.set(); n = len(w.got)
        if sum(1 for _, x in w.got.values() if x["kind"] == "inet") < 2: raise Bad("the test is worth nothing: no outage was written")
        say(True, name, "%d pulled plugs (%s), %d lines, nothing confirmed was lost" % (done, opts or "default mount", n))
    except Bad as x: say(False, name, str(x))
    except Exception: say(False, name, "the test itself broke: " + traceback.format_exc()[-600:])
    finally:
        for x in ("w", "f"):
            if x in locals(): locals()[x].end.set()
        if e: e.stop()
        for x in (home, after):
            if x: x.close()
        if disk: disk.close()

def with_net(name, f):
    dir = os.path.join(WORK, name); net = None; held = []
    try: net = Net(name, dir); say(True, name, f(dir, net, held))
    except Bad as x: say(False, name, str(x) + "".join("; log: " + e.tail(4) for e in held if isinstance(e, Engine)))
    except Exception: say(False, name, "the test itself broke: " + traceback.format_exc()[-600:])
    finally:
        for x in held:
            if isinstance(x, Engine): x.stop()
        if net: net.close()
        for x in held:
            if isinstance(x, Disk): x.close()

def until(e, state, secs):
    end = time.time() + secs
    while True:
        s = e.state()
        if s in state.split("|"): return
        if time.time() > end: raise Bad("still %s after %d s, expected %s" % (s, secs, state))
        time.sleep(1)

def kills(dir, net, held):
    """killed ten times in the middle of one outage: one outage"""
    e = Engine(EXE, net, dir, conf=FAST); held.append(e); e.start(); until(e, "ok", 75); time.sleep(65); t0 = net.line(0, "silent"); until(e, "no_internet", 100); r = random.Random(3); end = time.time() + 40
    while not e.outages():   # it is written after the third silence
        if time.time() > end: raise Bad("no outage written 40 s after it said no_internet")
        time.sleep(1)
    for _ in range(10): time.sleep(r.uniform(0.5, 7)); e.crash(); time.sleep(r.uniform(0, 2)); e.start()
    ev = e.events(); in_order(ev, "after ten kills"); o = e.outages()
    if len(o) != 1 or not o[0]["ongoing"]: raise Bad("after ten kills in one outage it knows %d: %s" % (len(o), o))
    if not any("without a word" in x["what"] for x in ev): raise Bad("it never says it was stopped and started again")
    if any("lost its power" in x["what"] for x in ev): raise Bad("a killed program was called a power cut")
    until(e, "no_internet", 60); time.sleep(20)   # time to judge again: the cause has to be known in the end
    t1 = net.line(1, "silent"); until(e, "ok|slow", 100); end = time.time() + 30
    while e.outages()[0]["ongoing"] and time.time() < end: time.sleep(1)
    o = e.outages()
    if len(o) != 1 or not o[0]["end_known"] or abs(rig.when(o[0]["start"]) - t0) > 40 or abs(rig.when(o[0]["end"]) - t1) > 40 or o[0]["cause"] != "line": raise Bad("expected one outage %s-%s, line: %s" % (clock(t0), clock(t1), o))
    return "ten kill -9 in one outage: one outage, %s-%s" % (o[0]["start"][11:], o[0]["end"][11:])

def damage(dir, net, held):
    """files as a broken card leaves them: it starts, answers, and what is whole is still read"""
    good = os.path.join(dir, "good"); e = Engine(EXE, net, dir, data=good, conf=FAST); held.append(e); e.start(); until(e, "ok", 75); time.sleep(62); net.line(0, "silent"); until(e, "no_internet", 100); time.sleep(5); net.line(1, "silent"); until(e, "ok|slow", 100); time.sleep(3); e.stop()
    base = [os.path.relpath(p, good) for p in glob.glob(good + "/**/*", recursive=True) if os.path.isfile(p)]; r = random.Random(5); ways = {
        "half a last line": lambda b: b[:-max(1, len(b.rstrip().split(b"\n")[-1]) // 2 + 1)], "zeros at the end": lambda b: b + bytes(4096), "half a line, then zeros": lambda b: b[:-5] + bytes(4096),
        "only zeros": lambda b: bytes(max(4096, len(b))), "empty": lambda b: b"", "garbage": lambda b: r.randbytes(5000), "a line of a million letters": lambda b: b + b"x" * 1000000 + b"\n", "numbers too big": lambda b: b + b"99999999999999999999999,9999-99-99T99:99:99,9,M,inet,1,,x\n9223372036854775807,2026-01-01T00:00:00,2,M,inet,1,,x\n"[:59] }
    whole = sorted(glob.glob(good + "/**/events*", recursive=True)); n = 0; bad = []
    if not whole: raise Bad("no events file among %s" % base)
    before = None
    for file in base + ["*"]:
        for way, f in ways.items():
            n += 1; d = os.path.join(dir, "try"); shutil.rmtree(d, ignore_errors=True); shutil.copytree(good, d)
            for x in base if file == "*" else [file]:
                p = os.path.join(d, x); b = open(p, "rb").read(); open(p, "wb").write(f(b))
            e = Engine(EXE, net, os.path.join(dir, "t"), data=d, conf=FAST); held.append(e); what = "%s: %s" % ("every file" if file == "*" else file, way)
            open(e.log, "w").close()
            try:
                e.start(15); ev = e.events(); in_order(ev, what); e.ask("outages", {"hours": 1}); e.ask("health"); old = [l for p in whole for l in open(p).read().split("\n") if l]
                hit = file == "*" or os.path.join(good, file) in whole; keep = 0 if hit and way in ("only zeros", "empty", "garbage") else len(old) - (1 if hit and way.startswith("half") else 0); have = {int(x["id"]) for x in ev}; miss = [l for l in old[:keep] if int(l.split(",")[0]) not in have]
                if miss: raise Bad("%d of %d whole lines aren't read any more, the first: %s" % (len(miss), keep, miss[0][:90]))
                if ev and way != "numbers too big" and max(have) > 100000: raise Bad("a number jumped to %d" % max(have))
                if e.stop() not in (0, -15, 143): raise Bad("it ended with code %s" % e.p.returncode)
            except Bad as x: bad.append("%s: %s" % (what, x))
            finally: e.stop(); held.remove(e)
    if bad: raise Bad("%d of %d: %s" % (len(bad), n, "\n         ".join(bad[:8])))
    return "%d kinds of damage (%d files): it always starts and reads the whole lines" % (n, len(base))

def full(dir, net, held):
    """a full disk, room again, then a disk that turns read-only"""
    d = Disk(dir, mb=8, opts="errors=remount-ro"); held.append(d); e = Engine(EXE, net, dir, data=os.path.join(d.at, "data"), conf=FAST); held.append(e); e.start(); until(e, "ok", 75); fill = os.path.join(d.at, "fill")
    with open(fill, "wb", buffering=0) as f:
        for size in (65536, 4096, 512):
            try:
                while True: f.write(b"x" * size)
            except OSError: pass
    if os.statvfs(d.at).f_bavail > 0: raise Bad("the test failed to fill the disk")
    net.line(0, "silent"); until(e, "no_internet", 100); time.sleep(8); o = e.outages()
    if len(o) != 1 or not o[0]["ongoing"]: raise Bad("disk full: expected one outage going on, it says %s" % o)
    e.ask("health"); os.remove(fill); time.sleep(2); t1 = net.line(1, "silent"); until(e, "ok|slow", 100); time.sleep(8); text = "".join(open(p).read() for p in glob.glob(d.at + "/data/**/events*", recursive=True)); o = e.outages()
    if len(o) != 1 or not o[0]["end_known"]: raise Bad("room again: expected one outage, over: %s" % o)
    if text.count(",inet,") < 2: raise Bad("room again, but the outage's start (%s) never got to the disk" % o[0]["start"])
    # the disk turns read-only by itself, as Linux does with a worn card: the file system meets an error (its own test switch)
    old = e.events(); loop = os.path.basename(sh("findmnt", "-no", "SOURCE", d.at).strip())
    if not loop.startswith("loop") or os.path.realpath(open("/sys/block/%s/loop/backing_file" % loop).read().strip()) != os.path.realpath(d.img): raise RuntimeError("not the test's own disk: " + loop)
    with open("/sys/fs/ext4/%s/trigger_fs_error" % loop, "w") as f: f.write("test")
    time.sleep(1)
    # newer kernels say so only in /proc/mounts (emergency_ro), no longer in statvfs - so a write is what tells
    try: open(os.path.join(d.at, "try"), "w").close(); raise RuntimeError("the test failed to make the disk read-only")
    except OSError as x:
        if x.errno != errno.EROFS: raise
    net.router(0); until(e, "no_router", 100); time.sleep(40); o = e.outages(); h = e.ask("health")
    wrong = []
    if h.get("disk_read_only") is not True: wrong.append("health doesn't say it: %s" % h.get("feels"))
    if len(o) != 2 or not o[-1]["ongoing"]: wrong.append("expected a second outage going on (state %s): %s" % (e.state(), [(x["start"], x["end"], x["cause"]) for x in o]))
    if wrong: raise Bad("disk read-only: " + "; ".join(wrong))
    net.router(1); until(e, "ok|slow", 100); e.stop(); d.close(); sh("e2fsck", "-fy", d.img, check=False); d.mount(d.img, d.at); e.start(); time.sleep(2); ev = e.events(); in_order(ev, "after the disk was repaired"); now = {x["id"]: x for x in ev}
    lost = [x for x in old if x["id"] not in now or not same(now[x["id"]], x)]
    if lost: raise Bad("lines from before the disk turned read-only are gone: %s" % lost[:2])
    return "disk full, then read-only: it runs and answers; what it held is written once there is room"

def readonly_start(dir, net, held):
    """started on a disk that is already read-only: it still watches and answers"""
    d = Disk(dir, mb=8); held.append(d); os.makedirs(d.at + "/data"); sh("mount", "-o", "remount,ro", d.at); e = Engine(EXE, net, dir, data=os.path.join(d.at, "data"), conf=FAST); held.append(e); e.start(); until(e, "ok", 75); e.outages(); e.ask("health")
    return "started on a read-only disk: it watches and answers"

JOBS = [("cuts-a", lambda: cuts("cuts-a", 11, "")), ("cuts-b", lambda: cuts("cuts-b", 12, "")), ("cuts-c", lambda: cuts("cuts-c", 13, "data=writeback")), ("cuts-d", lambda: cuts("cuts-d", 14, "")),
        ("kills", lambda: with_net("kills", kills)), ("damage", lambda: with_net("damage", damage)), ("full", lambda: with_net("full", full)), ("ro-start", lambda: with_net("ro-start", readonly_start))]
if __name__ == "__main__":
    signal.signal(signal.SIGTERM, lambda *a: os._exit(143)); t = time.time(); l = [threading.Thread(target=f) for n, f in JOBS if not ONLY or n in ONLY]
    if not l: sys.exit("there are: " + " ".join(n for n, _ in JOBS))
    for x in l: x.start()
    for x in l: x.join()
    bad = [n for ok, n in results if not ok]; print("%s: %d of %d failed, %d s" % ("FAIL" if bad else "PASS", len(bad), len(l), time.time() - t)); sys.exit(1 if bad or len(results) < len(l) else 0)
