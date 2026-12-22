# A small router for the exam (GitHub machines only, never a person's PC). It uses the signed WinDivert 2.2.2 driver that
# ships in the pydivert package. Two roles, each its own process:
#   router.py ping            answers ping like a home line: gateway ~1 ms, hop 2 (100.64.0.1) ~4 ms, everything else ~9 ms
#   router.py shape {json}    drops, delays or queues real packets until it is ended:
#       delay  ms added to each round trip      loss  share of packets dropped (one draw per direction, ping: both draws at once)
#       rate   Mbit/s arriving, with a queue of `queue` ms      block "beyond": nothing passes the gateway
#       addr   addresses from and to which nothing passes
#       dns    drop | servfail | slow | flap | name_nx | name_drop, with dns_ms, name, period     ip443  addresses whose port 443 is dropped
# Connections of GitHub's own runner processes pass untouched, and so does the machine's own service address on port 80.
import ctypes as C, heapq, json, os, random, struct, sys, threading, time
import psutil, importlib.util
C.windll.winmm.timeBeginPeriod(1)
psutil.Process().nice(psutil.HIGH_PRIORITY_CLASS)
d = os.path.join(os.path.dirname(importlib.util.find_spec("pydivert").origin), "windivert_dll", "WinDivert64.dll")
W = C.WinDLL(d, use_last_error=True)
class Addr(C.Structure):
    _fields_ = [("ts", C.c_int64), ("bits", C.c_uint32), ("r2", C.c_uint32), ("u", C.c_ubyte * 64)]
W.WinDivertOpen.restype = C.c_void_p; W.WinDivertOpen.argtypes = [C.c_char_p, C.c_int, C.c_int16, C.c_uint64]
W.WinDivertRecv.argtypes = [C.c_void_p, C.c_void_p, C.c_uint, C.POINTER(C.c_uint), C.POINTER(Addr)]
W.WinDivertSend.argtypes = [C.c_void_p, C.c_void_p, C.c_uint, C.POINTER(C.c_uint), C.POINTER(Addr)]
W.WinDivertHelperCalcChecksums.argtypes = [C.c_void_p, C.c_uint, C.POINTER(Addr), C.c_uint64]
W.WinDivertSetParam.argtypes = [C.c_void_p, C.c_int, C.c_uint64]
OUT = 1 << 17
def opened(flt, prio):
    h = W.WinDivertOpen(flt.encode(), 0, prio, 0)
    if h in (None, C.c_void_p(-1).value): raise OSError("WinDivertOpen failed: %d" % C.get_last_error())
    W.WinDivertSetParam(h, 0, 16384); W.WinDivertSetParam(h, 1, 8000); W.WinDivertSetParam(h, 2, 33554432)
    print("open " + flt, flush=True); return h
buf = C.create_string_buffer(65535)
def recv(h):
    n = C.c_uint(0); a = Addr()
    while not W.WinDivertRecv(h, buf, 65535, C.byref(n), C.byref(a)): time.sleep(0.001)
    return bytearray(buf.raw[:n.value]) if n.value > 4096 else bytearray(C.string_at(buf, n.value)), a
def send(h, p, a, sums=False):
    b = (C.c_char * len(p)).from_buffer(p)
    if sums: W.WinDivertHelperCalcChecksums(b, len(p), C.byref(a), 0)
    W.WinDivertSend(h, b, len(p), None, C.byref(a))
def turned(a):
    b = Addr(); C.memmove(C.byref(b), C.byref(a), C.sizeof(a)); b.bits &= ~OUT & 0xffffffff; return b
heap = []; hc = threading.Condition(); seq = 0
def later(h, due, p, a, sums=False):
    global seq
    with hc: seq += 1; heapq.heappush(heap, (due, seq, h, p, a, sums)); hc.notify()
def sender():
    while True:
        with hc:
            while not heap: hc.wait()
            due = heap[0][0]; now = time.perf_counter()
            if due > now: hc.wait(min(due - now, 0.5)); continue
            _, _, h, p, a, s = heapq.heappop(heap)
        send(h, p, a, s)
threading.Thread(target=sender, daemon=True).start()
ip4 = lambda b: ".".join(map(str, b)); raw4 = lambda s: bytes(map(int, s.split(".")))

def ping():
    gw = raw4(sys.argv[2]); hop2 = raw4("100.64.0.1"); h = opened("outbound and ip and icmp.Type == 8 and !loopback", 0)
    while True:
        p, a = recv(h); ihl = (p[0] & 15) * 4; ttl = p[8]; dst = bytes(p[16:20]); src = bytes(p[12:16]); near = dst == gw
        def expired(frm, ms):
            body = bytes(p[:ihl + 8]); q = bytearray(struct.pack("!BBHHHBBH4s4s", 0x45, 0, 28 + len(body), random.randrange(65536), 0, 64, 1, 0, frm, src) + b"\x0b\0\0\0\0\0\0\0" + body)
            later(h, time.perf_counter() + ms / 1000, q, turned(a), True)
        j = random.random()
        if not near and ttl == 1: expired(gw, 1 + j); continue
        if not near and ttl == 2 and dst != hop2: expired(hop2, 4 + j); continue
        p[12:16], p[16:20] = dst, src; p[8] = 64 if near else 56; p[ihl] = 0
        later(h, time.perf_counter() + ((1 + j) if near else (4 + j) if dst == hop2 else (9 + 2 * j)) / 1000, p, turned(a), True)

def shape():
    o = json.loads(sys.argv[2]); gw = raw4(sys.argv[3]); dns = o.get("dns"); only_dns = set(o) <= {"dns", "dns_ms", "name", "period"}
    if only_dns: f = "ip and !loopback and (udp.DstPort == 53 or tcp.DstPort == 53 or udp.SrcPort == 53)"
    elif set(o) == {"ip443"}: f = "outbound and ip and tcp.DstPort == 443 and (" + " or ".join("ip.DstAddr == " + i for i in o["ip443"]) + ")"
    else: f = "ip and !loopback"
    mine = set()
    def ports():
        while True:
            try:
                pids = {q.pid for q in psutil.process_iter(["name"]) if (q.info["name"] or "").lower().startswith(("runner.", "provisioner", "windowsazure", "waappagent"))}
                s = {c.laddr.port for c in psutil.net_connections("tcp4") if c.pid in pids and c.laddr}
                mine.update(s)
            except Exception: pass
            time.sleep(0.4)
    if not only_dns: threading.Thread(target=ports, daemon=True).start(); time.sleep(1.5)
    h = opened(f, 100); delay = o.get("delay", 0) / 1000; loss = o.get("loss", 0); rate = o.get("rate", 0) * 1e6 / 8; qmax = o.get("queue", 300) / 1000
    free = 0.0; name = o.get("name", "").encode(); t0 = time.perf_counter(); dropped = seen = 0; last = t0
    enc = b"".join(bytes([len(x)]) + x for x in name.split(b".")) if name else b""
    while True:
        p, a = recv(h); now = time.perf_counter(); out = bool(a.bits & OUT); ihl = (p[0] & 15) * 4; pr = p[9]; due = now
        if now - last > 10: print("%.0f s: seen %d, dropped %d" % (now - t0, seen, dropped), flush=True); last = now
        sp = dp = 0
        if pr in (6, 17) and len(p) >= ihl + 4: sp, dp = struct.unpack_from("!HH", p, ihl)
        far = bytes(p[16:20] if out else p[12:16])
        if pr == 6 and (sp if out else dp) in mine or far == b"\xa8\x3f\x81\x10" and 53 not in (sp, dp) or far == b"\xa9\xfe\xa9\xfe": send(h, p, a); continue
        seen += 1
        if pr == 17 and (sp in (67, 68) or dp in (67, 68)): send(h, p, a); continue
        if dns and 53 in (sp, dp):
            hit = dns != "flap" or int((now - t0) / o.get("period", 12)) % 2 == 0
            if dns in ("drop", "flap") and hit and out: dropped += 1; continue
            if dns == "slow" and not out: later(h, now + o["dns_ms"] / 1000, p, a); continue
            if out and pr == 17 and (dns in ("servfail", "refused") or dns in ("name_nx", "name_drop") and enc.lower() in bytes(p[ihl + 20:]).lower()):
                dropped += 1
                if dns == "name_drop": continue
                q = bytearray(p); q[12:16], q[16:20] = p[16:20], p[12:16]; q[ihl:ihl + 2], q[ihl + 2:ihl + 4] = p[ihl + 2:ihl + 4], p[ihl:ihl + 2]
                q[ihl + 10] = 0x81; q[ihl + 11] = 0x80 | (3 if dns == "name_nx" else 5 if dns == "refused" else 2); later(h, now + 0.004, q, turned(a), True); continue
            if out and pr == 6 and dns in ("servfail", "refused"): dropped += 1; continue
        if o.get("ip443") and out and pr == 6 and dp == 443 and ip4(far) in o["ip443"]: dropped += 1; continue
        if o.get("noping") and pr == 1: dropped += 1; continue
        if ip4(far) in o.get("addr", ()): dropped += 1; continue
        if o.get("block") == "beyond" and far != gw and not (pr == 1 and out and p[8] == 1) and far[0] < 224: dropped += 1; continue
        if loss and far != gw and random.random() < (1 - (1 - loss) ** 0.5 if pr != 1 else loss): dropped += 1; continue
        if rate:
            wait = max(0.0, free - now)
            if not out:
                if wait > qmax and pr != 1: dropped += 1; continue
                free = max(now, free) + len(p) / rate; due = free
            elif pr == 1 and far != gw: due = now + wait
        if delay and out and far != gw: due = max(due, now) + delay
        if due <= now: send(h, p, a)
        else: later(h, due, p, a)

def watch():   # router.py watch out|in: only looks (copies, nothing is held or changed): every ping request as it leaves, every answer as it arrives
    o = sys.argv[2] == "out"; h = W.WinDivertOpen((("outbound" if o else "inbound") + " and ip and icmp.Type == " + ("8" if o else "0") + " and !loopback").encode(), 0, 1000 if o else -1000, 5)
    if h in (None, C.c_void_p(-1).value): raise OSError("WinDivertOpen failed: %d" % C.get_last_error())
    while True:
        p, a = recv(h); t = time.time(); i = (p[0] & 15) * 4; print("%.3f %s %s %d %d" % ((t, sys.argv[2], ip4(p[16:20] if o else p[12:16])) + struct.unpack_from("!HH", p, i + 4)), flush=True)

{"ping": ping, "shape": shape, "watch": watch}[sys.argv[1]]()
