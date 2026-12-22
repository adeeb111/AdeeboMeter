# lay.py <folder with the downloaded artifacts> - puts our measurement and the program's answers side by side, one text per case, for reading.
import glob, json, os, sys, statistics as S
def med(a): a = [x for x in a if isinstance(x, (int, float))]; return round(S.median(a), 1) if a else None
def span(a): a = [x for x in a if isinstance(x, (int, float))]; return "%s..%s (median %s)" % (min(a), max(a), med(a)) if a else "none"
def truth(rows):
    n = len(rows) or 1; o = {"samples": len(rows)}
    for k in ("cpu", "mem", "avail_gb", "disk_active", "disk_mbs", "down", "up", "tcp", "ping_gw", "ping"): o[k] = span([r.get(k) for r in rows])
    d = [r.get("dns") for r in rows if isinstance(r.get("dns"), list)]; o["dns_ms"] = span([x[0] for x in d]); o["dns_failed"] = "%d/%d" % (sum(1 for x in d if x[0] is None or x[1] not in (0, 3)), len(d))
    for k in ("tcp", "tcp2", "ping_gw", "ping"): o[k + "_failed"] = "%d/%d" % (sum(1 for r in rows if k in r and r[k] is None), n)
    for k in sorted({k for r in rows for k in r if k.startswith(("name_", "site_")) and not k.endswith("_t")}): o[k] = str(rows[-1].get(k)) if rows else None
    if rows: o["free"] = rows[-1]["free"]
    return o
if __name__ == "__main__":
    for f in sorted(glob.glob(os.path.join(sys.argv[1], "**", "cases.json"), recursive=True)):
        rows = [json.loads(l) for l in open(os.path.join(os.path.dirname(f), "samples.jsonl"))]
        for c in json.load(open(f)):
            a = c["answers"]; w = [r for r in rows if a and a[0]["t0"] - 60 <= r["t"] <= a[-1]["t1"]]
            print("=" * 110); print(c["id"], c["env"], c["condition"], json.dumps(c["details"])[:300]); print("OURS", json.dumps(truth(w))); print("BUSY", c.get("top_cpu"), c.get("top_mem"))
            for x in a: print("-- %s %s [%s s, exit %s] %s" % (x["q"], x.get("args", ""), round(x["t1"] - x["t0"]), x.get("exit"), x.get("text", x.get("file"))[:int(sys.argv[2]) if len(sys.argv) > 2 else 6000]))
