# All cases, fixed before the first run. Each job: (environment, [cases]); a case: (condition, details, family)
H = lambda k, fam: ("healthy", {"use": k}, fam)
cpu = lambda p, n=4: ("cpu", {"prog": p, "n": n}, "pc")
mem = lambda p, x: ("memory", {"prog": p, "pct": x}, "pc")
disk = lambda p: ("disk", {"prog": p}, "pc")
space = lambda w, gb: ("space", {"where": w, "left": gb}, "pc")
dns = lambda m, **k: ({"drop": "dns_all", "servfail": "dns_all", "slow": "dns_slow", "flap": "dns_flap"}[m], {"shape": dict(dns=m, **k)}, "net")
name = lambda n, m: ("dns_name", {"shape": {"dns": m, "name": n}, "target": n}, "net")
noinet = ("noinet", {"shape": {"block": "beyond"}}, "nonet")
service = lambda n: ("service", {"target": n}, "net")
slow = lambda ms: ("slow", {"shape": {"delay": ms}}, "net")
loss = lambda x: ("loss", {"shape": {"loss": x}}, "net")
big = lambda p: ("bigload", {"shape": {"rate": 20, "queue": 400}, "prog": p}, "net")
two = lambda a, b: ("two:" + a[0] + "+" + b[0], {"parts": [a, b]}, "all")
ended = lambda a: ("ended:" + a[0], {"parts": [a]}, a[2] if a[2] != "nonet" else "net")
route = ("route", {}, "nonet"); adapter = ("adapter", {}, "nonet")
PILOT = [("raw", [H("idle", "net"), dns("drop"), cpu("python")]), ("answering", [H("idle", "all"), noinet, loss(.30)]), ("raw", [big("curl"), route, adapter])]
JOBS = [
 ("raw", [H("idle", "all"), cpu("powershell"), dns("drop"), slow(300), H("web", "net"), space("C", 1.5), ended(dns("drop")), adapter]),
 ("answering", [H("idle", "net"), loss(.12), mem("python", 94), dns("slow", dns_ms=500), H("mem1g", "pc"), noinet, disk("robocopy"), two(cpu("python"), dns("drop"))]),
 ("raw", [H("onecore", "pc"), mem("node", 96), dns("servfail"), service("en.wikipedia.org"), H("idle", "net"), disk("python"), big("curl"), route]),
 ("answering", [dns("slow", dns_ms=1500), H("web", "all"), cpu("7z"), slow(600), space("V", .06), H("idle", "pc"), ended(noinet), two(mem("python", 94), loss(.30))]),
 ("raw", [cpu("node"), H("idle", "pc"), name("www.python.org", "name_nx"), noinet, H("web", "net"), mem("python", 92), dns("flap", period=12), two(space("C", 1), dns("slow", dns_ms=1500))]),
 ("answering", [H("mem1g", "all"), big("curl"), disk("python"), dns("drop"), H("onecore", "net"), service("archive.org"), loss(.30), ended(cpu("python"))]),
 ("raw", [H("web", "pc"), loss(.30), space("C", .5), name("www.debian.org", "name_drop"), H("idle", "all"), cpu("python", 3), dns("slow", dns_ms=500), adapter]),
 ("answering", [slow(300), H("idle", "net"), mem("node", 93), dns("flap", period=12), H("web", "pc"), cpu("node"), noinet, two(big("curl"), cpu("node"))]),
 ("raw", [H("idle", "net"), disk("robocopy"), dns("drop"), big("powershell"), H("mem1g", "all"), service("stackoverflow.com"), ended(loss(.30)), route]),
 ("answering", [cpu("python", 3), H("onecore", "all"), name("en.wikipedia.org", "name_nx"), loss(.12), H("idle", "net"), space("C", 1), dns("servfail"), two(disk("robocopy"), noinet)]),
 ("raw", [H("web", "net"), mem("python", 96), dns("slow", dns_ms=1500), slow(600), H("idle", "pc"), space("V", .06), noinet, two(cpu("7z"), mem("node", 93))]),
 ("answering", [H("onecore", "pc"), dns("servfail"), cpu("powershell"), big("powershell"), H("web", "net"), name("archive.org", "name_drop"), disk("python"), ended(dns("servfail"))]),
 ("raw", [dns("flap", period=12), H("idle", "all"), disk("robocopy"), service("archive.org"), H("mem1g", "net"), mem("node", 93), ended(noinet), adapter]),
 ("answering", [H("web", "all"), slow(600), space("V", .06), noinet, H("idle", "pc"), cpu("7z"), loss(.30), two(slow(300), space("C", 1))]),
 ("raw", [noinet, H("onecore", "net"), mem("python", 94), dns("flap", period=20), H("web", "all"), disk("python"), ended(mem("python", 94)), route]),
 ("answering", [H("idle", "all"), service("en.wikipedia.org"), dns("slow", dns_ms=1500), cpu("node"), H("mem1g", "net"), name("www.python.org", "name_drop"), big("curl"), two(dns("drop"), mem("node", 93))]),
]
# second round on 6ab15391: only what that build changed (outage, missing route, DNS outage, adapter off), and healthy periods beside it
NET = [
 ("answering", [noinet, H("idle", "net"), dns("drop"), noinet, dns("servfail")]),
 ("raw", [H("idle", "net"), dns("drop"), noinet, dns("servfail"), route, adapter]),
 ("answering", [dns("servfail"), noinet, H("web", "net"), dns("drop"), route]),
 ("raw", [noinet, H("web", "net"), dns("drop"), noinet, adapter, route]),
 ("answering", [H("mem1g", "net"), noinet, dns("drop"), ended(noinet), adapter]),
]
# second round only, counted on its own: job 16
KEPT = ("answering", [("kept", {}, "net")])
if __name__ == "__main__":
    import collections; c = collections.Counter(x[0].split(":")[0] for _, j in JOBS for x in j); print(sum(c.values()), dict(c)); print("healthy share", round(c["healthy"] / sum(c.values()), 2), "combinations", len({x[0] for _, j in JOBS for x in j if x[0].startswith("two")}))
