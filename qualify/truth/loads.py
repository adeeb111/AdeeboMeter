# The known programs that make a PC busy: loads.py cpu 4 | mem 94 | write | read ... each ends when killed
import os, sys, time, threading, ctypes, random
k = sys.argv[1]
if k == "cpu":
    while True: pass
if k == "mem":
    import psutil
    pct = float(sys.argv[2]); b = os.urandom(8 << 20); keep = []; low = 0
    while psutil.virtual_memory().percent < pct: keep.append(bytearray(b))
    while True:
        for x in keep:
            for i in range(0, len(x), 4096 * 64): x[i] = 1
        while psutil.virtual_memory().percent < pct - 1: keep.append(bytearray(b))
        time.sleep(1)
if k == "hold":
    b = bytearray(os.urandom(8 << 20) * int(sys.argv[2])); time.sleep(9999)
if k == "write":
    p = sys.argv[2]; b = os.urandom(1 << 20)
    def go(n):
        f = os.open(p + str(n), os.O_RDWR | os.O_CREAT | os.O_BINARY)
        while True: os.lseek(f, random.randrange(512) << 20, 0); os.write(f, b); os.fsync(f)
    [threading.Thread(target=go, args=(n,)).start() for n in range(int(sys.argv[3]))]
