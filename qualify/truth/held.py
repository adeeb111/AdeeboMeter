# The held-out set: written before the final build existed, kept off the public branch until the final round starts, told to nobody.
S = lambda c, shape, fam="net", **k: (c, dict(shape=shape, **k), fam)
C = lambda prog, n, **k: ("cpu", dict(prog=prog, n=n, **k), "pc")
two = lambda a, b, fam="all": ("two:" + a[0] + "+" + b[0], {"parts": [a, b]}, fam)
ended = lambda a, on, off, fam: ("ended:" + a[0], {"parts": [a], "on": on, "off": off}, fam)
H = lambda use, fam: ("healthy", {"use": use}, fam)
mem2 = ("memory", {"prog": "two", "pct": 93}, "pc")
diskD = ("disk", {"prog": "ruby-D"}, "pc")
spaceD = ("space", {"where": "D", "left": .3}, "pc")
HELD = [
 ("answering", [C("ruby", 4), H("backup", "pc"), S("dns_slow", {"dns": "slow", "dns_ms": 900}), S("loss", {"loss": .20}), H("bigdown", "net"), spaceD, two(C("perl", 4), S("loss", {"loss": .25}))]),
 ("raw", [H("spike", "pc"), mem2, S("dns_all", {"dns": "refused"}), diskD, H("mem70", "pc"), S("noinet", {"block": "beyond"}, "nonet", settle=30), ended(S("dns_slow", {"dns": "slow", "dns_ms": 1200}), 80, 200, "net")]),
 ("answering", [H("noping", "net"), S("slow", {"delay": 450}), C("perl", 4, settle=35), S("bigload", {"rate": 8, "queue": 500}, prog="python"), H("dns60", "net"), S("dns_flap", {"dns": "flap", "period": 7}), two(mem2, S("dns_all", {"dns": "refused"}))]),
 ("raw", [S("dns_name", {"dns": "name_nx", "name": "www.ietf.org"}, target="www.ietf.org"), H("blip", "net"), ("space", {"where": "C", "left": 0.9}, "pc"), H("bigdown", "all"), ("service", {"target": "www.w3.org"}, "net"), H("backup", "all"), two(diskD, S("slow", {"delay": 450}))]),
]
# 30-32: a regression check on a later build, made from this set's answers, so it is no score: the faults that went wrong, again, and four more healthy periods.
HELD += [None] * 6 + [
 ("raw", [("space", {"where": "C", "left": 0.9}, "pc"), H("bigdown", "all"), H("web", "net")]),
 ("answering", [spaceD, S("bigload", {"rate": 8, "queue": 500}, prog="python"), H("idle", "pc")]),
 ("raw", [S("noinet", {"block": "beyond"}, "nonet", settle=30), H("idle", "pc"), H("idle", "all")]),
]
# 40-43: the regression check on the release candidate, no score either: what went wrong before, again, and seven healthy periods (h09-1 is one of them).
HELD += [None] * 7 + [
 ("answering", [spaceD, C("python", 3), H("onecore", "all"), H("idle", "pc")]),
 ("raw", [("space", {"where": "C", "left": 0.9}, "pc"), H("bigdown", "all"), S("bigload", {"rate": 20, "queue": 400}, prog="powershell"), H("web", "net")]),
 ("raw", [S("loss", {"loss": 0.30}), S("noinet", {"block": "beyond"}, "nonet", settle=30), H("idle", "pc"), H("idle", "all")]),
 ("answering", [H("backup", "pc"), H("web", "all"), H("onecore", "net")]),
]
# 44-45 on the candidate and 33 on the build before it: is an outage called a DNS fault, and does it take packet loss just before it? And the busy line, alone.
_out = S("noinet", {"block": "beyond"}, "nonet", settle=30); _loss = S("loss", {"loss": 0.30})
HELD += [("raw", [_out, _loss, _out]), ("raw", [S("bigload", {"rate": 20, "queue": 400}, prog="powershell"), _out])]
HELD[33 - 20] = ("raw", [_loss, _out])
# 50-54 on the commit after the candidate (compiled on the machine): the outage after packet loss, the outage on a fresh machine, one address blocked while the rest works,
# the busy processor, the busy line alone, and an outage that has ended.
_direct = S("noinet", {"block": "beyond"}, "nonet", settle=30, before={"loss": 0.30}); _one = S("oneaddr", {"addr": ["1.1.1.1"]}, settle=30)
HELD += [None] * 4 + [
 ("raw", [_loss, _out, C("python", 3)]),
 ("answering", [_out, _direct, H("idle", "net")]),
 ("raw", [_direct, _one, H("web", "all")]),
 ("raw", [S("bigload", {"rate": 20, "queue": 400}, prog="powershell"), S("oneaddr", {"addr": ["1.1.1.1"]}, settle=150)]),
 ("answering", [_one, ended(_out, 100, 150, "net"), H("backup", "all")]),
]
# 60 on the final version's own file: the outage that has ended, once more.
HELD += [None] * 5 + [("answering", [ended(_out, 100, 150, "net")])]
