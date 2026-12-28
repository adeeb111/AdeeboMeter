# AdeeboMeter for Linux - pulls the plugs in a pretend home and checks what the engine says about it. Run by unplug.sh.
# Every scenario has its own namespaces, engine and data folder. What was really done, and when, is compared with what it wrote.
import os, random, re, sys, time, traceback
from concurrent.futures import ThreadPoolExecutor
import rig
from rig import Bad, Engine, Net, clock

EXE, WORK = sys.argv[1], sys.argv[2]; PICK = sys.argv[3:]; NEAR = 20
if any(not p.isdigit() for p in PICK): sys.exit("scenario numbers only: " + " ".join(PICK))
LIST = []
def scenario(name, why, **net):
    def add(f): LIST.append((name, why, net, f)); return f
    return add

class Run:
    def __init__(self, name, net, dir): self.net, self.dir, self.e, self.notes, self.net_ = Net(name, dir, **net), dir, None, [], None
    def engine(self, conf="", wrap=(), wait=25): self.e = Engine(EXE, self.net, self.dir, conf=conf, wrap=wrap).start(wait); return self.e
    def note(self, s): self.notes.append(s)
    def until(self, want, within, never=()):
        """waits for one of these states; never: words that must not be said on the way"""
        want = want.split("|"); t0 = time.time()
        while True:
            s = self.e.state()
            if s in never: raise Bad("said %s (%s), expected %s, after %d s" % (s, self.e.seen[-1][2], "|".join(want), time.time() - t0))
            if s in want: self.note("%s after %d s" % (s, time.time() - t0)); return time.time()
            if time.time() - t0 > within: raise Bad("still %s (%s) after %d s, expected %s" % (s, self.e.seen[-1][2], within, "|".join(want)))
            time.sleep(2)
    def hold(self, secs, only=None, never=()):
        """watches for a while; the state may only be one of these"""
        end = time.time() + secs
        while time.time() < end:
            s = self.e.state()
            if s in never or only and s not in only.split("|"): raise Bad("said %s (%s) while only %s was expected" % (s, self.e.seen[-1][2], only or "not " + "/".join(never)))
            time.sleep(2)
    def healthy(self, hold=10): self.until("ok", 75, never=("no_internet", "no_router")); self.hold(hold, "ok")
    def none(self):
        o = self.e.outages()
        if o: raise Bad("expected no outage, it wrote %d: %s" % (len(o), brief(o)))
    def one(self, down, up, cause, start_to=None):
        """exactly one outage, over, with these causes, starting and ending when it really did"""
        end = time.time() + 40
        while True:
            o = self.e.outages()
            if len(o) == 1 and not o[0].get("ongoing") or time.time() > end: break
            time.sleep(2)
        if len(o) != 1: raise Bad("expected one outage (%s, %s-%s), it wrote %d: %s" % (cause, clock(down), clock(up), len(o), brief(o)))
        o = o[0]; a, b = rig.when(o.get("start")), rig.when(o.get("end")); wrong = []
        if o.get("cause") not in cause.split("|"): wrong.append("cause %s, expected %s" % (o.get("cause"), cause))
        if a is None or not down - NEAR <= a <= (start_to or down) + NEAR: wrong.append("start %s, really %s" % (clock(a), clock(down)))
        if o.get("ongoing"): wrong.append("still going on, really over at %s" % clock(up))
        elif not o.get("end_known"): wrong.append("its end isn't known, really %s" % clock(up))
        elif b is None or abs(b - up) > NEAR: wrong.append("end %s, really %s" % (clock(b), clock(up)))
        if wrong: raise Bad("; ".join(wrong) + " - " + brief([o]))
        self.note("outage %s start %+d s, end %+d s" % (o["cause"], a - down, b - up))
    def outage(self, cut, back, state, cause, within=100, down=100, never=()):
        """healthy, cut, the right word in time, still that word, back, ok again, one outage written"""
        self.hold(random.uniform(0, 15), "ok")   # another moment between two questions each time: that is where a wrong word hides
        t0 = cut(); self.until(state, within, never=never); self.hold(max(5, t0 + down - time.time()), never=("ok",) + tuple(never)); t1 = back(); self.until("ok|slow", 100); self.one(t0, t1, cause)

def brief(o): return "; ".join("%s-%s %s known=%s ongoing=%s" % (clock(rig.when(x.get("start"))), clock(rig.when(x.get("end"))), x.get("cause"), x.get("end_known"), x.get("ongoing")) for x in o) or "none"

# ---------- the scenarios
@scenario("1", "healthy: ok, nothing written")
def s1(r): r.engine(); r.healthy(120); r.none()

@scenario("2", "router off, the cable's link stays: no_router")
def s2(r): r.engine(); r.healthy(); r.outage(lambda: r.net.router(0), lambda: r.net.router(1), "no_router", "router", never=("no_internet",))

@scenario("2b", "the same, names asked at the provider", dns="provider")
def s2b(r): s2(r)

@scenario("3", "router off and the link with it: no_router")
def s3(r): r.engine(); r.healthy(); r.outage(lambda: r.net.cable(0), lambda: r.net.cable(1), "no_router", "router", never=("no_internet",))

@scenario("4", "provider's line dead, the router says unreachable: no_internet")
def s4(r): r.engine(); r.healthy(); r.outage(lambda: r.net.line(0), lambda: r.net.line(1), "no_internet", "line", never=("no_router",))

@scenario("4b", "provider's line dead, silence, names asked at the provider", dns="provider")
def s4b(r): r.engine(); r.healthy(); r.outage(lambda: r.net.line(0, "silent"), lambda: r.net.line(1, "silent"), "no_internet", "line", never=("no_router",))

@scenario("5", "line dead, the router's name server says SERVFAIL")
def s5(r, mode="servfail"):
    def cut(): t = r.net.line(0, "silent"); r.net.router_names(mode); return t
    def back(): t = r.net.line(1, "silent"); r.net.router_names("forward"); return t
    r.engine(); r.healthy(); r.outage(cut, back, "no_internet", "line", never=("no_router",))

@scenario("5b", "line dead, the router still answers names from its memory")
def s5b(r): s5(r, "cache")

@scenario("6", "line dead, then the router is restarted: the cause stays line")
def s6(r):
    r.engine(); r.healthy(); t0 = r.net.line(0); r.until("no_internet", 100, never=("no_router",)); r.hold(30, never=("ok", "no_router")); r.net.router(0); r.hold(45, never=("ok",)); r.net.router(1); r.hold(40, never=("ok",)); t1 = r.net.line(1); r.until("ok|slow", 100); r.one(t0, t1, "line")

@scenario("7", "router dies, comes back, the internet 60 s later: one outage, router")
def s7(r):
    r.engine(); r.healthy(); t0 = r.net.router(0); r.until("no_router", 100, never=("no_internet",)); r.hold(max(5, t0 + 80 - time.time()), never=("ok",)); r.net.line(0); r.net.router(1); r.hold(60, never=("ok",)); t1 = r.net.line(1); r.until("ok|slow", 100); r.one(t0, t1, "router")

# the loss is random: mostly seen in a minute or two, now and then only after four
@scenario("8", "a quarter of everything lost past the router: slow, not dead")
def s8(r): r.engine(); r.healthy(); r.net.loss(25); r.until("slow", 480, never=("no_internet", "no_router")); r.hold(60, never=("no_internet", "no_router")); r.none()

@scenario("9", "only the names dead: no_names, no outage")
def s9(r): r.engine(); r.healthy(); r.net.drop(r.net.p, "names", "udp dport 53 drop", "tcp dport 53 drop"); r.until("no_names", 200, never=("no_internet", "no_router")); r.hold(40, never=("no_internet", "no_router")); r.none()

@scenario("10", "answers take 400 ms: slow")
def s10(r): r.engine(); r.healthy(); r.net.delay(400); r.until("slow", 200, never=("no_internet", "no_router")); r.hold(30, "slow"); r.none()

@scenario("11", "ping blocked everywhere from the start, connections work: not dead")
def s11(r): r.net.no_ping(r.net.r); r.net.no_ping(r.net.p); r.engine(); r.until("ok|slow", 100, never=("no_internet", "no_router")); r.hold(120, never=("no_internet", "no_router")); r.none()

@scenario("11b", "ping gets blocked while it runs: not dead")
def s11b(r): r.engine(); r.healthy(); r.net.no_ping(r.net.r); r.net.no_ping(r.net.p); r.hold(180, never=("no_internet", "no_router")); r.none()

@scenario("12", "a router that never answers ping, line dead: can't tell which", dns="provider")
def s12(r): r.net.no_ping(r.net.r); r.engine(); r.until("ok", 75); r.hold(10, "ok"); r.outage(lambda: r.net.line(0, "silent"), lambda: r.net.line(1, "silent"), "no_internet", "cant_tell", never=("no_router",))

@scenario("13", "never an address from the router: no_router", noaddr=True)
def s13(r): r.engine(); t0 = time.time(); r.until("no_router", 120, never=("ok", "no_internet")); r.hold(20, "no_router"); r.net.address(); t1 = time.time(); r.until("ok", 100); r.one(t0, t1, "router")

@scenario("13b", "the address is gone, the link stays: no_router")
def s13b(r): r.engine(); r.healthy(); r.outage(lambda: (r.net.no_address(), time.time())[1], lambda: (r.net.address(), time.time())[1], "no_router", "router", never=("no_internet",))

@scenario("14", "the line gone for 5 s: no outage")
def s14(r):
    r.engine("internet_seconds=5\n"); r.healthy()
    for _ in range(2): r.net.line(0, "silent"); time.sleep(5); r.net.line(1, "silent"); r.hold(45, never=("no_internet", "no_router"))
    r.none()

@scenario("15", "docker, veth, a bridge and a second way out beside it: the right router")
def s15(r):
    d = r.net.d; ip = lambda *a: rig.sh("ip", "-n", d, *a)
    for b, a in (("docker0", "172.17.0.1/16"), ("br-0a1b2c3d4e5f", "172.18.0.1/16")): ip("link", "add", b, "type", "bridge"); ip("addr", "add", a, "dev", b); ip("link", "set", b, "up")
    ip("link", "add", "veth12ab34", "type", "veth", "peer", "name", "inner"); ip("link", "set", "inner", "master", "docker0"); ip("addr", "add", "10.44.0.1/24", "dev", "veth12ab34")
    for x in ("veth12ab34", "inner"): ip("link", "set", x, "up")
    # the spare: a real-looking adapter whose router is always there, and costs more
    ip("link", "add", "eth1", "type", "veth", "peer", "name", "spare", "netns", r.net.s); rig.sh("ip", "-n", r.net.s, "addr", "add", "10.9.9.1/24", "dev", "spare"); rig.sh("ip", "-n", r.net.s, "link", "set", "spare", "up"); ip("addr", "add", "10.9.9.20/24", "dev", "eth1"); ip("link", "set", "eth1", "up"); ip("route", "add", "default", "via", "10.9.9.1", "dev", "eth1", "metric", "600")
    r.engine(); r.healthy(); s = str(r.e.ask("status"))
    for bad in ("172.17.0.1", "172.18.0.1", "10.9.9.1", "docker0", "veth12ab34"):
        if bad in s: raise Bad("status names %s: %s" % (bad, s[:300]))
    r.outage(lambda: r.net.router(0), lambda: r.net.router(1), "no_router", "router", never=("no_internet",))

@scenario("16", "started while the line is dead, on a network it knew: an outage")
def s16(r):
    r.engine(); r.healthy(70); r.e.stop(); t0 = r.net.line(0); time.sleep(3); r.engine(); r.until("no_internet", 120, never=("no_router", "ok")); r.hold(60, never=("ok",)); t1 = r.net.line(1); r.until("ok|slow", 100); r.one(t0, t1, "line", start_to=r.e.since)

@scenario("16b", "started with the cable out, on a network it knew: an outage, router")
def s16b(r):
    r.engine(); r.healthy(70); r.e.stop(); t0 = r.net.cable(0); time.sleep(3); r.engine(); r.until("no_router", 120, never=("no_internet", "ok")); r.hold(60, never=("ok",)); t1 = r.net.cable(1); r.until("ok|slow", 100); r.one(t0, t1, "router", start_to=r.e.since)

@scenario("17", "IPv6 only: ok, then the line", v6=True)
def s17(r): r.engine(); r.healthy(20); r.none(); r.outage(lambda: r.net.line(0, "silent"), lambda: r.net.line(1, "silent"), "no_internet", "line", never=("no_router",))

@scenario("17b", "IPv6 only: the router", v6=True)
def s17b(r): r.engine(); r.healthy(); r.outage(lambda: r.net.router(0), lambda: r.net.router(1), "no_router", "router", never=("no_internet",))

@scenario("18", "not allowed to ping: judged by connections, the router never blamed")
def s18(r):
    r.net.sysctl(r.net.d, "net.ipv4.ping_group_range=1 0"); r.engine(wrap=("setpriv", "--bounding-set=-net_raw", "--inh-caps=-net_raw")); st = open("/proc/%s/status" % engine_pid(r)).read()
    if int(re.search(r"CapEff:\s*(\w+)", st).group(1), 16) >> 13 & 1: raise Bad("the rig failed: the engine still has CAP_NET_RAW")
    r.until("ok|slow", 100, never=("no_internet", "no_router")); r.hold(60, never=("no_internet", "no_router")); r.none(); r.outage(lambda: r.net.line(0, "silent"), lambda: r.net.line(1, "silent"), "no_internet", "line|cant_tell", never=("no_router",))

def engine_pid(r):
    """the engine itself, not the helper that started it"""
    for pid in rig.sh("ip", "netns", "pids", r.net.d).split():
        try:
            if os.path.realpath("/proc/%s/exe" % pid) == os.path.realpath(EXE): return pid
        except OSError: pass
    return r.e.p.pid

# ----------
def go(s):
    name, why, net, f = s; dir = os.path.join(WORK, name); t = time.time(); r = None
    if net.get("v6") and not rig.SIX: return "NOT RUN", name, why, "this kernel has no IPv6", 0
    try: r = Run(name, net, dir); f(r); res, say = "PASS", ", ".join(r.notes)
    except Bad as e: res, say = "FAIL", str(e) + ("\n         states: " + r.e.path() + "\n         log: " + r.e.tail(4) if r and r.e else "")
    except Exception as e: res, say = "FAIL", "the test itself broke: " + "".join(traceback.format_exception_only(e)).strip() + " at " + traceback.format_exc().split("\n")[-4].strip()
    finally:
        try:
            if r and r.e: r.e.stop()
        finally:
            if r: r.net.close()
    return res, name, why, say, time.time() - t

def main():
    todo = [s for s in LIST if not PICK or re.match(r"\d+", s[0]).group() in PICK]
    if not todo: sys.exit("no such scenario: " + " ".join(PICK))
    at_once = int(os.environ.get("AB_JOBS") or max(4, 7 * (os.cpu_count() or 1))); t = time.time(); bad = skipped = 0
    print("%d scenarios, %d at a time" % (len(todo), at_once), flush=True)
    todo.sort(key=lambda s: s[0] not in ("6", "7", "8", "16", "16b", "18"))   # the long ones first
    with ThreadPoolExecutor(at_once) as pool:
        for res, name, why, say, took in pool.map(go, todo) if len(todo) == 1 else done(pool, todo):
            bad += res == "FAIL"; skipped += res == "NOT RUN"; print("%-7s %-3s %s\n         %s (%d s)" % (res, name, why, say, took), flush=True)
    print("%s: %d of %d failed, %d not run, %d s" % ("FAIL" if bad else "PASS", bad, len(todo), skipped, time.time() - t)); sys.exit(1 if bad else 0)

def done(pool, todo):
    from concurrent.futures import as_completed
    for f in as_completed([pool.submit(go, s) for s in todo]): yield f.result()

if __name__ == "__main__":
    import signal; signal.signal(signal.SIGTERM, lambda *a: os._exit(143)); main()
