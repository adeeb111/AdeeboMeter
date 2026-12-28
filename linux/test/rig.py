# AdeeboMeter for Linux - the test rig: a pretend home, router, provider and internet out of network namespaces, and one engine in it.
# Nothing outside the namespaces is touched: every cable is made inside them, and resolv.conf is theirs (/etc/netns/<name>/).
#   device --- switch --- router --- provider --- internet
#    eth0     sd   sr    lan  wan    cust   far    net
import datetime, json, os, shutil, signal, subprocess, sys, tempfile, threading, time

HERE = os.path.dirname(os.path.abspath(__file__))
PRE = os.environ.get("AB_PREFIX") or "abt%d" % os.getpid()
NET4 = ["1.1.1.1", "8.8.8.8", "203.0.113.53", "203.0.113.80"]
NET6 = ["2606:4700:4700::1111", "2001:4860:4860::8888", "2001:db8:80::80"]

SIX = os.path.exists("/proc/net/if_inet6")   # a kernel started without IPv6 can still run every other test
if not SIX: NET6 = []

class Bad(Exception): pass

def sh(*a, check=True, timeout=30, **k):
    r = subprocess.run([str(x) for x in a], stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=timeout, **k)
    if check and r.returncode: raise RuntimeError("%s -> %s: %s" % (" ".join(map(str, a)), r.returncode, r.stdout.strip()))
    return r.stdout

def when(s):
    """a time out of an answer, as seconds; without a zone it's this machine's local time"""
    if s in (None, ""): return None
    if isinstance(s, (int, float)): return float(s)
    return datetime.datetime.fromisoformat(s.strip().replace("Z", "+00:00").replace(" ", "T", 1)).timestamp()

def clock(t): return "-" if t is None else time.strftime("%H:%M:%S", time.localtime(t))

class Net:
    def __init__(self, n, dir, v6=False, dns="router", noaddr=False):
        self.id, self.dir, self.v6, self.dns, self.procs = "%s-%s" % (PRE, n), dir, v6, dns, []
        self.d, self.s, self.r, self.p, self.i = (self.id + x for x in "dsrpi")
        os.makedirs(dir, exist_ok=True); self.ctl = os.path.join(dir, "internet.ctl"); open(self.ctl, "w").close()
        for ns in (self.d, self.s, self.r, self.p, self.i): sh("ip", "netns", "add", ns); sh("ip", "-n", ns, "link", "set", "lo", "up")
        for ns in (self.d, self.r, self.p, self.i): self.sysctl(ns, *(["net.ipv6.conf.all.accept_dad=0", "net.ipv6.conf.default.accept_dad=0", "net.ipv6.conf.default.accept_ra=0"] if SIX else []), "net.ipv4.conf.all.rp_filter=0", "net.ipv4.conf.default.rp_filter=0")
        def cable(a, x, b, y): sh("ip", "-n", a, "link", "add", x, "type", "veth", "peer", "name", y, "netns", b)
        cable(self.d, "eth0", self.s, "sd"); cable(self.r, "lan", self.s, "sr"); cable(self.r, "wan", self.p, "cust"); cable(self.p, "far", self.i, "net")
        ip = lambda ns, *a: sh("ip", "-n", ns, *a)
        ip(self.s, "link", "add", "br0", "type", "bridge"); ip(self.s, "link", "set", "br0", "up")
        for x in ("sd", "sr"): ip(self.s, "link", "set", x, "master", "br0"); ip(self.s, "link", "set", x, "up")
        for ns, x in ((self.d, "eth0"), (self.r, "lan"), (self.r, "wan"), (self.p, "cust"), (self.p, "far"), (self.i, "net")): ip(ns, "link", "set", x, "up")
        for ns in (self.r, self.p): self.sysctl(ns, "net.ipv4.ip_forward=1", *(["net.ipv6.conf.all.forwarding=1"] if SIX else []))
        # the internet's own echo is off: fakenet.py answers, so the answers can be late
        self.sysctl(self.i, "net.ipv4.icmp_echo_ignore_all=1", *(["net.ipv6.icmp.echo_ignore_all=1"] if SIX else []))
        for a in NET4: ip(self.i, "addr", "add", a + "/32", "dev", "lo")
        for a in NET6: ip(self.i, "-6", "addr", "add", a + "/128", "dev", "lo", "nodad")
        for ns, x, a in ((self.r, "lan", "192.168.1.1/24"), (self.r, "wan", "100.64.0.2/24"), (self.p, "cust", "100.64.0.1/24"), (self.p, "far", "198.51.100.1/24"), (self.i, "net", "198.51.100.2/24")): ip(ns, "addr", "add", a, "dev", x)
        for ns, x, a in ((self.r, "lan", "fe80::1/64"), (self.r, "lan", "2001:db8:1::1/64"), (self.r, "wan", "2001:db8:2::2/64"), (self.p, "cust", "2001:db8:2::1/64"), (self.p, "far", "2001:db8:3::1/64"), (self.i, "net", "2001:db8:3::2/64")) if SIX else (): ip(ns, "-6", "addr", "add", a, "dev", x, "nodad")
        ip(self.r, "route", "add", "default", "via", "100.64.0.1"); SIX and ip(self.r, "-6", "route", "add", "default", "via", "2001:db8:2::1")
        self.customer(); ip(self.p, "route", "add", "default", "via", "198.51.100.2"); SIX and ip(self.p, "-6", "route", "add", "default", "via", "2001:db8:3::2")
        ip(self.i, "route", "add", "default", "via", "198.51.100.1"); SIX and ip(self.i, "-6", "route", "add", "default", "via", "2001:db8:3::1")
        etc = "/etc/netns/" + self.d; os.makedirs(etc); self.resolv = etc + "/resolv.conf"
        with open(etc + "/nsswitch.conf", "w") as f: f.write("passwd: files\ngroup: files\nhosts: files dns\n")
        self.names("2001:4860:4860::8888" if v6 else "203.0.113.53" if dns == "provider" else "192.168.1.1")
        self.spawn(self.i, sys.executable, os.path.join(HERE, "fakenet.py"), "internet", self.ctl, *NET4, *NET6)
        self.router_dns = None; self.router_names("forward") if dns == "router" and not v6 else None
        if not noaddr: self.address()
    # ---------- pieces
    def sysctl(self, ns, *kv): self.ex(ns, "sysctl", "-qw", *kv)
    def ex(self, ns, *a, **k): return sh("ip", "netns", "exec", ns, *a, **k)
    def spawn(self, ns, *a, log=None):
        p = subprocess.Popen(["ip", "netns", "exec", ns] + [str(x) for x in a], stdin=subprocess.DEVNULL, stdout=open(log or os.path.join(self.dir, "net.log"), "ab"), stderr=subprocess.STDOUT, start_new_session=True); self.procs.append(p); return p
    def names(self, *servers):
        with open(self.resolv, "w") as f: f.write("".join("nameserver %s\n" % s for s in servers))
    def router_names(self, mode):
        """the router's own name server: forward (nothing remembered), servfail, cache"""
        if self.router_dns: stop(self.router_dns)
        if mode == "forward": self.router_dns = self.spawn(self.r, "dnsmasq", "--keep-in-foreground", "--conf-file=/dev/null", "--no-resolv", "--no-hosts", "--cache-size=0", "--server=203.0.113.53", "--listen-address=192.168.1.1", "--bind-interfaces", "--user=root", "--pid-file=", "--log-facility=-")
        else: self.router_dns = self.spawn(self.r, sys.executable, os.path.join(HERE, "fakenet.py"), "dns", mode, "192.168.1.1")
    def address(self):
        """what a DHCP client does when it gets an answer"""
        if self.v6: sh("ip", "-n", self.d, "-6", "addr", "replace", "2001:db8:1::20/64", "dev", "eth0", "nodad"); sh("ip", "-n", self.d, "-6", "route", "replace", "default", "via", "fe80::1", "dev", "eth0"); return
        sh("ip", "-n", self.d, "addr", "replace", "192.168.1.20/24", "dev", "eth0"); sh("ip", "-n", self.d, "route", "replace", "default", "via", "192.168.1.1", "dev", "eth0", "metric", "100")
    def no_address(self): sh("ip", "-n", self.d, "route", "flush", "default", check=False); sh("ip", "-n", self.d, "addr", "flush", "dev", "eth0")
    def customer(self): sh("ip", "-n", self.p, "route", "replace", "192.168.1.0/24", "via", "100.64.0.2"); SIX and sh("ip", "-n", self.p, "-6", "route", "replace", "2001:db8:1::/64", "via", "2001:db8:2::2")
    def drop(self, ns, name, *rules):
        """packet rules in one namespace, by name; no rules = gone"""
        t = "table inet %s\ndelete table inet %s\n" % (name, name)
        if rules: t += "table inet %s {\n chain f { type filter hook forward priority 0;\n%s\n }\n chain i { type filter hook input priority 0;\n%s\n }\n}\n" % (name, "\n".join(rules), "\n".join(rules))
        self.ex(ns, "nft", "-f", "-", input=t)
    # ---------- what goes wrong. Each gives back the moment it was done
    def router(self, on): sh("ip", "-n", self.s, "link", "set", "sr", "up" if on else "down"); return time.time()
    def cable(self, on):
        """the device's own link goes with it, and the DHCP client takes the way out away"""
        sh("ip", "-n", self.s, "link", "set", "sd", "up" if on else "down")
        if on: self.address()
        else: self.no_address()
        return time.time()
    def line(self, on, how="link"):
        """link: the provider's end goes dark, the router says "unreachable". silent: packets just vanish"""
        if how == "silent": self.drop(self.p, "line", *([] if on else ["drop"]))
        else:
            sh("ip", "-n", self.p, "link", "set", "cust", "up" if on else "down")
            if on:
                if SIX: sh("ip", "-n", self.p, "-6", "addr", "replace", "2001:db8:2::1/64", "dev", "cust", "nodad")
                self.customer()
        return time.time()
    def loss(self, pct):
        """on the way past the router; a kernel without nft's dice: the internet itself forgets to answer as often"""
        try: self.drop(self.p, "loss", *(['iifname "cust" numgen random mod 100 < %d drop' % pct] if pct else []))
        except RuntimeError:
            with open(self.ctl, "w") as f: f.write("loss_pct=%d\n" % pct)
        return time.time()
    def delay(self, ms):
        with open(self.ctl, "w") as f: f.write("delay_ms=%d\n" % ms)
        return time.time()
    def no_ping(self, ns): self.drop(ns, "noping", "icmp type echo-request drop", "icmpv6 type echo-request drop"); return time.time()
    def close(self):
        for p in self.procs: stop(p)
        for ns in (self.d, self.s, self.r, self.p, self.i):
            for pid in sh("ip", "netns", "pids", ns, check=False).split():
                if pid.isdigit(): kill(int(pid))
            sh("ip", "netns", "del", ns, check=False)
        shutil.rmtree("/etc/netns/" + self.d, ignore_errors=True)

def kill(pid, sig=signal.SIGKILL):
    try: os.kill(pid, sig)
    except ProcessLookupError: pass

def stop(p, sig=signal.SIGTERM, wait=6):
    """our own process and its group"""
    if p.poll() is not None: return p.returncode
    try: os.killpg(p.pid, sig)
    except ProcessLookupError: pass
    try: return p.wait(wait)
    except subprocess.TimeoutExpired: pass
    try: os.killpg(p.pid, signal.SIGKILL)
    except ProcessLookupError: pass
    return p.wait(5)

class Engine:
    """one engine in a device's namespace"""
    def __init__(self, exe, net, dir, data=None, conf="", boot=None, wrap=()):
        self.exe, self.net, self.dir, self.boot, self.wrap = exe, net, dir, boot, list(wrap); self.data = data or os.path.join(dir, "data"); self.run = os.path.join(dir, "run"); self.log = os.path.join(dir, "engine.log"); self.p = None; self.seen = []
        for d in (self.data, self.run): os.makedirs(d, exist_ok=True)
        self.conf = os.path.join(dir, "adeebometer.conf"); open(self.conf, "w").write(conf)
        if boot:
            self.bootfile = os.path.join(dir, "boot_id"); open(self.bootfile, "w").write(boot + "\n")
    def start(self, wait=25):
        a = self.wrap + [self.exe, "run", "--data", self.data, "--run", self.run, "--conf", self.conf]
        # another boot: "ip netns exec" gives the command its own mounts, so this one never leaves it
        if self.boot: a = ["sh", "-c", 'mount --bind "$0" /proc/sys/kernel/random/boot_id && exec "$@"', self.bootfile] + a
        self.since = time.time(); self.p = self.net.spawn(self.net.d, *a, log=self.log); end = time.time() + wait
        while True:
            try: self.ask("status"); return self
            except Bad as e:
                if self.p.poll() is not None: raise Bad("the engine ended by itself (code %s): %s" % (self.p.returncode, self.tail(3)))
                if time.time() > end: raise Bad("no answer %d s after the start: %s" % (wait, e))
                time.sleep(0.3)
    def alive(self): return self.p is not None and self.p.poll() is None
    def stop(self): return stop(self.p) if self.p else None
    def crash(self): return stop(self.p, signal.SIGKILL)
    def ask(self, what, args=None, timeout=10):
        try: r = subprocess.run([self.exe, "ask", what, json.dumps(args or {}), "--run", self.run], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=timeout)
        except subprocess.TimeoutExpired: raise Bad("ask %s: no answer in %d s" % (what, timeout))
        try: v = json.loads(r.stdout)
        except ValueError: raise Bad("ask %s: code %d, not JSON: %r %r" % (what, r.returncode, r.stdout[:200], r.stderr[:200]))
        if r.returncode: raise Bad("ask %s: code %d: %s" % (what, r.returncode, r.stdout[:200]))
        return v
    def state(self):
        if not self.alive(): raise Bad("the engine ended by itself (code %s): %s" % (self.p.returncode, self.tail(3)))
        s = self.ask("status")
        if not self.seen or self.seen[-1][1] != s.get("state"): self.seen.append((time.time(), s.get("state"), s.get("verdict", "")))
        return s.get("state")
    def outages(self): return self.ask("outages", {"hours": 1})["outages"]
    def events(self):
        """everything written, in pages"""
        out, after = [], 0
        for _ in range(200):
            v = self.ask("events_since", {"after": after, "limit": 100}); page = v.get("events", [])
            out += page
            if not page: return out
            last = max(e["id"] for e in page)
            if last <= after: return out
            after = last
        return out
    def tail(self, n=5):
        try: return " | ".join(open(self.log, errors="replace").read().strip().split("\n")[-n:])[:900]
        except OSError: return ""
    def path(self, since=0): return " > ".join("%s@%s" % (s, clock(t)) for t, s, _ in self.seen if t >= since)
