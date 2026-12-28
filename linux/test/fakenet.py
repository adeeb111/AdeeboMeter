#!/usr/bin/env python3
# AdeeboMeter for Linux - the pretend internet (and a pretend router's name server) of the tests. Runs inside a network namespace.
#   fakenet.py internet CTL ADDR...   answers ping, names (UDP 53), TCP 443 and the test page (TCP 80) on every address
#   fakenet.py dns MODE ADDR...       a router's own name server: servfail = "can't", at once; cache = the names it remembers, silence for others
# CTL is a small file read again whenever it changes: delay_ms=400 (ping and names answer that much later), loss_pct=25 (or not at all)
import os, random, select, socket, struct, sys, threading, time, heapq

KNOWN = {"www.msftconnecttest.com", "microsoft.com", "www.microsoft.com", "cloudflare.com", "www.cloudflare.com"}
PAGE4, PAGE6 = "203.0.113.80", "2001:db8:80::80"

def fam(a): return socket.AF_INET6 if ":" in a else socket.AF_INET

def name_of(q):
    i, parts = 12, []
    while q[i]:
        parts.append(q[i + 1:i + 1 + q[i]].decode("latin1")); i += 1 + q[i]
    return ".".join(parts).lower(), struct.unpack("!H", q[i + 1:i + 3])[0], i + 5

def answer(q, mode="internet"):
    """the reply to one question; None = silence"""
    try: name, kind, end = name_of(q)
    except (IndexError, struct.error): return None
    def head(code, n): return q[:2] + struct.pack("!HHHHH", 0x8180 | code, 1, n, 0, 0) + q[12:end]
    if mode == "servfail": return head(2, 0)
    if name not in KNOWN: return None if mode == "cache" else head(3, 0)
    ip = {1: PAGE4, 28: PAGE6}.get(kind)
    if not ip: return head(0, 0)
    raw = socket.inet_pton(fam(ip), ip)
    return head(0, 1) + b"\xc0\x0c" + struct.pack("!HHIH", kind, 1, 60, len(raw)) + raw

def checksum(b):
    if len(b) % 2: b += b"\0"
    s = sum(struct.unpack("!%dH" % (len(b) // 2), b))
    while s >> 16: s = (s & 0xFFFF) + (s >> 16)
    return ~s & 0xFFFF

def udp(a, port):
    s = socket.socket(fam(a), socket.SOCK_DGRAM); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); s.bind((a, port)); return s

def web(a, port):
    s = socket.socket(fam(a), socket.SOCK_STREAM); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); s.bind((a, port)); s.listen(64)
    def one(c):
        try:
            c.settimeout(5)
            if port == 80:
                c.recv(4096); b = b"Microsoft Connect Test"
                c.sendall(b"HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: %d\r\nConnection: close\r\n\r\n" % len(b) + b)
            else: c.recv(1)
        except OSError: pass
        finally: c.close()
    def loop():
        while True:
            c, _ = s.accept(); threading.Thread(target=one, args=(c,), daemon=True).start()
    threading.Thread(target=loop, daemon=True).start()

def main():
    what, arg, addrs = sys.argv[1], sys.argv[2], sys.argv[3:]
    socks, late, seq, delay, lost, stamp, looked = {}, [], 0, 0.0, 0.0, None, 0.0
    for a in addrs:
        socks[udp(a, 53)] = ("dns", a)
        if what != "internet": continue
        # the kernel's own echo is switched off in this namespace: these sockets answer, so an answer can be late
        s = socket.socket(fam(a), socket.SOCK_RAW, socket.IPPROTO_ICMPV6 if ":" in a else socket.IPPROTO_ICMP); s.bind((a, 0)); socks[s] = ("ping", a)
        web(a, 443); web(a, 80)
    print("ready", flush=True)
    while True:
        now = time.monotonic()
        if what == "internet" and now - looked > 0.3:
            looked = now
            try:
                st = os.stat(arg).st_mtime_ns
                if st != stamp:
                    stamp = st; delay = lost = 0.0
                    for l in open(arg):
                        if l.startswith("delay_ms="): delay = float(l.split("=")[1]) / 1000
                        if l.startswith("loss_pct="): lost = float(l.split("=")[1])
            except (OSError, ValueError): pass
        while late and late[0][0] <= now:
            _, _, s, b, to = heapq.heappop(late)
            try: s.sendto(b, to)
            except OSError: pass
        ready, _, _ = select.select(list(socks), [], [], min(0.3, max(0, late[0][0] - now)) if late else 0.3)
        for s in ready:
            kind, a = socks[s]
            try: b, to = s.recvfrom(4096)
            except OSError: continue
            if kind == "dns": r = answer(b, "internet" if what == "internet" else arg)
            elif ":" in a:
                if len(b) < 8 or b[0] != 128: continue
                r = b"\x81\0\0\0" + b[4:]                      # the kernel fills in the IPv6 checksum
            else:
                b = b[(b[0] & 15) * 4:]
                if len(b) < 8 or b[0] != 8: continue
                r = b"\0\0\0\0" + b[4:]; r = r[:2] + struct.pack("!H", checksum(r)) + r[4:]
            if r is None or lost and random.random() * 100 < lost: continue
            if kind == "ping": to = (to[0], 0) + tuple(to[2:])
            seq += 1; heapq.heappush(late, (time.monotonic() + delay, seq, s, r, to))

if __name__ == "__main__": main()
