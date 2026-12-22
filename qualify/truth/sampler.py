# Our own measurement, every 2 s, without asking the program: sampler.py out.jsonl gateway dns-server
import ctypes as C, json, os, random, socket, struct, subprocess, sys, threading, time, string, shutil
import psutil
out, gw, dns = sys.argv[1:4]; watch = os.environ.get("EXAM_NAMES", "").split(",") if os.environ.get("EXAM_NAMES") else []
psutil.Process().nice(psutil.HIGH_PRIORITY_CLASS); cur = {}; N = 2.0
names = ["www.microsoft.com", "www.python.org", "en.wikipedia.org", "www.debian.org", "www.bbc.co.uk", "archive.org", "www.mozilla.org", "www.ietf.org", "example.com", "www.w3.org"]
def ask(name, wait=4.0):
    i = random.randrange(65536); q = struct.pack("!HHHHHH", i, 0x100, 1, 0, 0, 0) + b"".join(bytes([len(x)]) + x.encode() for x in name.split(".")) + b"\0\0\1\0\1"
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); s.settimeout(wait); t = time.perf_counter()
    try:
        s.sendto(q, (dns, 53)); r = s.recv(4096); return round((time.perf_counter() - t) * 1000, 1), r[3] & 15
    except OSError: return None, -1
    finally: s.close()
def tcp(h, p=443, wait=4.0):
    s = socket.socket(); s.settimeout(wait); t = time.perf_counter()
    try: s.connect((h, p)); return round((time.perf_counter() - t) * 1000, 1)
    except OSError: return None
    finally: s.close()
ic = C.WinDLL("iphlpapi"); ic.IcmpCreateFile.restype = C.c_void_p; ic.IcmpSendEcho.argtypes = [C.c_void_p, C.c_uint32, C.c_void_p, C.c_uint16, C.c_void_p, C.c_void_p, C.c_uint32, C.c_uint32]
def png(ip):
    h = ic.IcmpCreateFile(); b = C.create_string_buffer(256); t = time.perf_counter(); n = ic.IcmpSendEcho(h, struct.unpack("<I", socket.inet_aton(ip))[0], b"x" * 32, 32, None, b, 256, 1000); ms = round((time.perf_counter() - t) * 1000, 1)
    ok = n and struct.unpack_from("<I", b, 4)[0] == 0; ic.IcmpCloseHandle(C.c_void_p(h)); return ms if ok else None
def loop(key, f):
    def go():
        while True:
            t = time.time()
            try: cur[key] = f()
            except Exception as e: cur[key] = "error " + type(e).__name__
            cur[key + "_t"] = round(time.time(), 1); time.sleep(max(0.2, N - (time.time() - t)))
    threading.Thread(target=go, daemon=True).start()
loop("dns", lambda: ask(random.choice(names))); loop("tcp", lambda: tcp("1.1.1.1")); loop("tcp2", lambda: tcp("8.8.8.8")); loop("ping_gw", lambda: png(gw)); loop("ping", lambda: png("1.1.1.1"))
for w in watch: loop("name_" + w, lambda w=w: ask(w)); 
sites = {}
def site(w):
    if w not in sites: sites[w] = socket.gethostbyname(w)
    return tcp(sites[w])
for w in watch: loop("site_" + w, lambda w=w: site(w))
def disk():   # each disk on its own: "_Total" is the average of all disks, so one full disk of two reads 50%
    p = subprocess.Popen(["typeperf", r"\PhysicalDisk(*)\% Idle Time", r"\PhysicalDisk(*)\Current Disk Queue Length", r"\PhysicalDisk(*)\Disk Bytes/sec", "-si", "2"], stdout=subprocess.PIPE, text=True); head = None
    for l in p.stdout:
        c = [x.strip('"') for x in l.strip().split('","')]
        if head is None and "PhysicalDisk" in l: head = c; continue
        try:
            d = {}
            for h, v in list(zip(head or [], c))[1:]: n = h[h.index("(") + 1:h.index(")")]; d.setdefault(n, {})[h.rsplit("\\", 1)[1]] = float(v)
            if d: cur["disks"] = {n: round(max(0, 100 - x["% Idle Time"]), 1) for n, x in d.items()}; m = max((n for n in d if n != "_Total"), key=lambda n: cur["disks"][n]); cur["disk_active"] = cur["disks"][m]; cur["disk_queue"] = d[m]["Current Disk Queue Length"]; cur["disk_mbs"] = round(d[m]["Disk Bytes/sec"] / 1e6, 1)
        except (ValueError, IndexError, KeyError): pass
threading.Thread(target=disk, daemon=True).start()
psutil.cpu_percent(); last = psutil.net_io_counters(); lt = time.time(); f = open(out, "a", buffering=1)
while True:
    time.sleep(N); n = psutil.net_io_counters(); t = time.time(); m = psutil.virtual_memory(); r = {"t": round(t, 1), "cpu": psutil.cpu_percent(), "mem": m.percent, "avail_gb": round(m.available / 2**30, 2),
        "down": round((n.bytes_recv - last.bytes_recv) * 8 / 1e6 / (t - lt), 2), "up": round((n.bytes_sent - last.bytes_sent) * 8 / 1e6 / (t - lt), 2), "free": {}}
    last, lt = n, t
    for l in string.ascii_uppercase[2:]:
        try:
            if os.path.exists(l + ":\\"): u = shutil.disk_usage(l + ":\\"); r["free"][l] = [round(u.free / 2**30, 2), round(u.total / 2**30, 2)]
        except OSError: pass
    r.update(cur); f.write(json.dumps(r) + "\n")
