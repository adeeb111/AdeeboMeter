"""Is it growing? Judged by numbers written down here, before any run: the warm-up (first fifth) is left out, then the last fifth is
compared with the second, and a straight line is fitted. "Growing" = more than LIMIT between them AND a rising line with r > 0.5."""
LIMIT = {"private_mb": 10, "handles": 100, "gdi": 50, "user": 50, "threads": 10}
def judge(rows):
    out = {}; n = len(rows); f = max(1, n // 5)
    for k, lim in LIMIT.items():
        v = [r[k] for r in rows[f:]]; t = [r["t"] for r in rows[f:]]
        if len(v) < 6: out[k] = {"growing": None}; continue
        a, b = sum(v[:f]) / f, sum(v[-f:]) / f; mt, mv = sum(t) / len(t), sum(v) / len(v); sxy = sum((x - mt) * (y - mv) for x, y in zip(t, v)); sxx = sum((x - mt) ** 2 for x in t) or 1; syy = sum((y - mv) ** 2 for y in v)
        r = sxy / (sxx * syy) ** .5 if syy else 0; out[k] = {"start": round(a, 1), "end": round(b, 1), "change": round(b - a, 1), "limit": lim, "per_hour": round(sxy / sxx * 3600, 1), "r": round(r, 2), "max": max(v), "growing": b - a > lim and r > .5}
    return out
def show(j): return {k: "%s > %s (r %s)" % (v.get("start"), v.get("end"), v.get("r")) for k, v in j.items()}
