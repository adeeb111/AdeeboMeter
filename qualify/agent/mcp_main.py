"""A. Real assistants: levels, every question, the approval card, many at once, a killed client, broken messages, history, command line."""
import asyncio, json, os, subprocess, sys, threading, time, datetime as dt
import jsonschema
from lib import *
from pyclient import client, ask, once

R = Results("mcp"); HERE = os.path.dirname(os.path.abspath(__file__))
DOC = {t["name"]: t for t in json.load(open(os.path.join(HERE, "agent-tools.json"), encoding="utf8"))["tools"]}
app = App(r"C:\amq\mcp"); app.start(40); SP = SettingsPage(app)
LV = {"Look": 1, "Look and run checks": 2, "Act": 3}
SKIP = {"incident_file", "correlate", "note_incident"}   # need an incident of this PC: asked in the history part when there is one
ARGS = {"compare": {"metric": "cpu", "a": "today", "b": "yesterday"}, "seen_before": {"kind": "inet"}, "check_destination": {"target": "example.com:443"}, "app_compare": {"app": "chrome"}, "app_passport": {"app": "edge"}, "flow_run": {"flow": "examiner"}, "flow_propose": {"name": "examiner", "script": "dig example.com", "when": "manual"},
        "can_i_start": {"work": "build"}, "mark_timeline": {"text": "examiner asked everything"}, "diagnose": {"family": "net"}, "run_check": {"id": "dig", "inputs": ["example.com"]}, "verify": {"id": "s1"}, "incident_file": {"id": 1}, "correlate": {"id": 1},
        "note_incident": {"id": 1, "text": "x"}, "pin_destination": {"target": "example.org:443"}, "unpin_destination": {"target": "example.org:443"}}
def guard(name):
    def d(f):
        if os.environ.get("AMQ_SHORT") and name not in os.environ["AMQ_SHORT"].split("|"): return
        try: f()
        except Exception as e: R.add(name, "runs to the end", "%s: %s" % (type(e).__name__, e), False); shot("stopped-" + name.replace(" ", "-")[:40])
    return d
def ts(calls, gap=0, timeout=300):
    r = subprocess.run(["node", "client.mjs", app.exe, json.dumps(calls), str(gap)], cwd=HERE, capture_output=True, timeout=timeout)
    return [json.loads(l) for l in r.stdout.decode("utf8").splitlines() if l.startswith("{")], r.stderr.decode("utf8", "replace")[-400:]

@guard("access off")
def _():
    async def go():
        async with client(app.exe) as s:
            tools = [t.name for t in (await s.list_tools()).tools]; R.note("tools_listed_when_off", tools); bad = []; n = 0
            # 18 a minute: under the documented 20 for one assistant
            for name in list(DOC):
                if name == "capabilities": continue
                a = await ask(s, name, ARGS.get(name, {})); n += 1
                if a.ok or not ("AI assistants" in a.text): bad.append(name + ": " + a.text[:120])
                await asyncio.sleep(max(0, 3.1 - a.sec) if n > 15 else 0)
            R.add("first start, access off: all %d questions refused, each naming AI assistants" % n, "0 answered or unclear", bad[:6] or 0, not bad)
    asyncio.run(go())

@guard("level Look")
def _():
    SP.set(1); shot("level-look")
    o, err = ts([["status", {}], ["whats_wrong", {}], ["run_check", {"id": "dig", "inputs": ["example.com"]}], ["mark_timeline", {"text": "x"}], ["flush_dns", {}]])
    R.add("official TypeScript SDK connects", "adeebometer 1.1.9", o[0] if o else err, bool(o) and o[0]["server"]["name"] == "adeebometer")
    want = sorted(n for n, t in DOC.items() if LV[t["level"]] <= 1); got = sorted(o[1]["tools"]); R.add("level Look: the list is the documented %d" % len(want), "same names", {"missing": sorted(set(want) - set(got)), "extra": sorted(set(got) - set(want))}, want == got)
    a = [x for x in o if "isError" in x]; R.add("level Look: status is answered", "an answer", a[0]["text"][:200], not a[0]["isError"], a[0]["ms"] / 1000)
    R.add("level Look: checks, notes and actions are refused", "4 refusals naming the level needed", [x["text"][:140] for x in a[1:]], all(x["isError"] and "needs" in x["text"] for x in a[1:]))

@guard("every question")
def _():
    time.sleep(55); SP.set(2)
    async def go():
        async with client(app.exe) as s:
            l = await s.list_tools(); live = {t.name: t for t in l.tools}
            want = sorted(n for n, t in DOC.items() if LV[t["level"]] <= 2); R.add("level checks: the list is the documented %d" % len(want), "same names", {"missing": sorted(set(want) - set(live)), "extra": sorted(set(live) - set(want))}, want == sorted(live))
            bad = []
            for n, t in live.items():
                try: jsonschema.Draft202012Validator.check_schema(t.inputSchema)
                except Exception as e: bad.append(n + ": " + str(e)[:100])
                if n in DOC and t.inputSchema != DOC[n]["inputSchema"]: bad.append(n + ": differs from agent-tools.json")
            R.add("every input schema is valid JSON Schema and equals the published one", "0 wrong", bad[:5] or 0, not bad)
            no, miss, slow, notrust, answers, sentence = [], [], [], [], {}, []
            for n in want:
                args = ARGS.get(n, {}); 
                if n == "verify": args = {"id": (js(answers.get("snapshot", "")) or {}).get("id", "s1")}
                if n in SKIP: continue
                a = await ask(s, n, args); answers[n] = a.text; open(os.path.join(OUT, "ans-%s.txt" % n), "w", encoding="utf8").write(json.dumps(args) + "\n" + a.text)
                try: jsonschema.validate(args, live[n].inputSchema)
                except Exception as e: no.append(n + ": the examiner's own input is wrong " + str(e)[:80])
                d = js(a.text)
                if not a.ok: no.append(n + ": " + a.text[:140])
                elif DOC[n]["answer_fields"]:
                    if not isinstance(d, dict): (sentence if DOC[n]["answer_fields"] == ["text"] else miss).append(n + ": not JSON")
                    else:
                        m = [f for f in DOC[n]["answer_fields"] if f not in d]
                        if m: miss.append(n + ": " + ",".join(m))
                if a.ok and isinstance(d, dict) and n not in ("capabilities",) and "trust" not in d: notrust.append(n)
                c = DOC[n]["cost"]; cap = 2 if c == "instant" else 60 if c == "seconds" else 125
                if a.sec > cap: slow.append("%s %.1f s (%s)" % (n, a.sec, c))
                await asyncio.sleep(max(0, 3.2 - a.sec))
            R.note("refused_or_empty", no)
            R.add("every question at level checks is answered (%d asked)" % len(answers), "an answer, or a clear reason why there is none yet", no or "all answered", all(len(x) > 25 and "protocol error" not in x and "couldn't finish" not in x for x in no))
            R.add("every answer has the fields the published schema names", "0 without", miss or 0, not miss)
            R.add("a tool that answers with one sentence is published as such", "agent-tools.json doesn't list a field for it, or says the answer is a sentence", sentence or 0, not sentence or all("sentence" in json.dumps(DOC[x.split(":")[0]]) for x in sentence))   # own row: 'am capabilities' in the app says "one sentence", the public list says a field "text"
            R.add("every JSON answer says how far to trust it", "0 without trust", notrust or 0, not notrust)
            R.add("answers within the published time (instant <= 2 s, seconds <= 60 s, else 125 s)", "0 slower", slow or 0, not slow)
    asyncio.run(go())

if os.environ.get("AMQ_SHORT"): SP.set(2)   # the part that sets it, "every question", is left out there
@guard("checks run")
def _():
    time.sleep(20)
    r = once(app.exe, ("run_check", {"id": "dig", "inputs": ["example.com"]}), ("run_check", {"id": "nosuch"}), ("run_check", {"id": "dig", "inputs": {"a": 1}}), ("check_destination", {"target": "127.0.0.1:445"}))
    ips = ps("(Resolve-DnsName example.com -Type A -DnsOnly).IPAddress").split()
    R.add("run_check dig example.com gives an address Windows also gets", ips, r[0].text[:400], r[0].ok and any(i in r[0].text for i in ips), r[0].sec)
    R.add("a check that doesn't exist, a wrong input type and this PC itself are refused with the reason", "3 refusals", [x.text[:130] for x in r[1:]], all(not x.ok and len(x.text) > 20 for x in r[1:]))

@guard("snapshot and verify")
def _():
    time.sleep(30); s0 = once(app.exe, ("snapshot", {}))[0]; sid = js(s0.text)["id"]; before = js(s0.text)["measures"]
    hog = subprocess.Popen([sys.executable, "-c", "import time\nb=bytearray(int(%d))\nfor i in range(0,len(b),4096): b[i]=1\ntime.sleep(400)" % int(psutil.virtual_memory().total * .3)]); time.sleep(45)
    win = psutil.virtual_memory().percent; v = once(app.exe, ("verify", {"id": sid, "goal": "memory_used_pct"}), ("snapshot", {})); d = js(v[0].text) or {}
    R.add("verify after 30% more memory in use", "degraded, memory near Windows' %s%%" % win, {k: d.get(k) for k in ("verdict", "judged_on", "measures")}, d.get("verdict") == "degraded", v[0].sec)
    hog.kill(); time.sleep(40); s2 = js(v[1].text)["id"]; v = once(app.exe, ("verify", {"id": s2, "goal": "memory_used_pct"}))[0]; d = js(v.text) or {}
    R.add("verify after the memory was given back", "improved", {k: d.get(k) for k in ("verdict", "judged_on")}, d.get("verdict") == "improved", v.sec); R.note("snapshot_measures", before)

@guard("story over MCP")
def _():
    app.quit(); app.start(60); import story
    story.tell(R, "MCP", lambda n, a: once(app.exe, (n, a))[0])

@guard("ten at once")
def _():
    time.sleep(62); R.note("handles_before_10", app.reading()); res = []
    def one(i):
        t = time.time()
        try: a = once(app.exe, ("status", {}), ("recent_events", {"hours": 1}))
        except Exception as e: res.append((i, "exception " + repr(e)[:200], time.time() - t)); return
        res.append((i, a, time.time() - t))
    th = [threading.Thread(target=one, args=(i,)) for i in range(10)]; t = time.time(); [x.start() for x in th]; [x.join(120) for x in th]; took = time.time() - t
    good = [r for r in res if isinstance(r[1], list) and all(a.ok or "limit" in a.text.lower() for a in r[1])]; n = sum(a.ok for r in res if isinstance(r[1], list) for a in r[1])
    R.add("10 assistants at once, 2 questions each", "all 20 answered (documented: 20 a minute each)", "%d of 20 answered, others: %s" % (n, sorted({a.text[:100] for r in res if isinstance(r[1], list) for a in r[1] if not a.ok} | {r[1] for r in res if isinstance(r[1], str)})), len(good) == 10 and n == 20, took)
    time.sleep(8); R.note("handles_after_10", app.reading()); R.add("their helpers are gone afterwards", 0, app.helpers(), not app.helpers())

def next_check(app, cap=400):
    """status, then a quick check; it may wait behind a check whose asker is gone: how long is measured, up to 400 s"""
    box = []; th = threading.Thread(target=lambda: box.append(once(app.exe, ("status", {}), ("run_check", {"id": "dig", "inputs": ["example.com"]}))), daemon=True); t = time.time(); th.start(); th.join(cap)
    from pyclient import Ans
    return box[0] if box else [Ans(False, "?", 0), Ans(False, "no answer in %d s" % cap, time.time() - t)]
@guard("client killed in the middle")
def _():
    app.quit(); app.start(60); once(app.exe, ("run_check", {"id": "ping", "inputs": ["1.1.1.1", "100", "100"]}), ("run_check", {"id": "mtr", "inputs": ["example.com"]}), ("whats_wrong", {}), ("run_check", {"id": "dig", "inputs": ["example.com"]})); time.sleep(20); h0 = app.reading(); rows = []   # started again: the limit of 6 measuring checks in 10 minutes begins anew
    for i, call in enumerate([["run_check", {"id": "ping", "inputs": ["1.1.1.1", "600", "100"]}], ["run_check", {"id": "mtr", "inputs": ["example.com"]}], ["whats_wrong", {}]]):
        p = subprocess.Popen(["node", "client.mjs", app.exe, json.dumps([call])], cwd=HERE, stdout=subprocess.PIPE)
        for l in p.stdout:
            if b"asking" in l: break
        time.sleep(4); was = app.helpers(); p.kill(); t = time.time()
        while app.helpers() and time.time() - t < 420: time.sleep(.5)
        gone = time.time() - t; q = time.time(); a = next_check(app); rows.append({"killed_during": call[0], "helper_was_there": len(was), "helper_gone_after_s": round(gone, 1), "status_after_s": round(a[0].sec, 1), "next_check_ok": a[1].ok, "next_check_s": round(a[1].sec, 1), "next_check": a[1].text[:120]}); say(rows[-1])
    time.sleep(30); h1 = app.reading(); R.note("killed_clients", rows)
    R.add("assistant killed in the middle: its helper ends", "within 130 s (a diagnosis' own limit is 120)", rows, all(r["helper_was_there"] and r["helper_gone_after_s"] < 130 for r in rows))
    R.add("the next check after a killed assistant works", "answered within 75 s, three times", [(r["killed_during"], r["next_check_ok"], r["next_check_s"]) for r in rows], all(r["next_check_ok"] and r["next_check_s"] < 75 for r in rows))
    R.add("the program's handles after three killed assistants", "at most 60 more than before", {"before": h0["handles"], "after": h1["handles"], "threads": [h0["threads"], h1["threads"]]}, h1["handles"] - h0["handles"] <= 60)

@guard("broken messages")
def _():
    time.sleep(62)
    p = subprocess.Popen([app.exe, "--mcp"], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
    def send(b, wait=True):
        p.stdin.write(b + b"\n"); p.stdin.flush(); box = []
        if not wait: return None
        th = threading.Thread(target=lambda: box.append(p.stdout.readline()), daemon=True); th.start(); th.join(20); return box[0].decode("utf8", "replace").strip() if box else None
    J = lambda o: json.dumps(o).encode()
    send(J({"jsonrpc": "2.0", "id": 0, "method": "initialize", "params": {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "x", "version": "1"}}}))
    cases = [("cut JSON", b'{"jsonrpc":"2.0","id":1,"method":"tools/c', -32700), ("not JSON", b"hello", -32700), ("a list", b'[{"jsonrpc":"2.0","id":1,"method":"ping"}]', -32600), ("no version", b'{"id":2,"method":"ping"}', -32600),
             ("id is an object", b'{"jsonrpc":"2.0","id":{},"method":"ping"}', -32600), ("params is a string", b'{"jsonrpc":"2.0","id":3,"method":"tools/call","params":"x"}', -32602), ("unknown method", b'{"jsonrpc":"2.0","id":4,"method":"no/such"}', -32601),
             ("unknown tool", J({"jsonrpc": "2.0", "id": 5, "method": "tools/call", "params": {"name": "format_disk"}}), -32602), ("5 MB message", b'{"jsonrpc":"2.0","id":6,"method":"ping","params":{"x":"' + b"a" * 5000000 + b'"}}', -32600), ("binary", bytes(range(1, 256)).replace(b"\n", b"").replace(b"\r", b""), -32700)]
    bad = []
    for n, b, code in cases:
        o = js(send(b) or ""); got = ((o or {}).get("error") or {}).get("code")
        if got != code: bad.append("%s: expected %s, got %s" % (n, code, str(o)[:160]))
    R.add("10 broken messages each get the JSON-RPC error meant for them", "0 wrong", bad or 0, not bad)
    wrong = [("history_day", {"date": 5}), ("history_day", {"date": "2026-02-31"}), ("recent_events", {"hours": "abc"}), ("compare", {"metric": "nosuch"}), ("events_since", {"after": []}), ("check_destination", {"target": {"a": 1}}), ("run_check", {"id": 7}), ("can_i_start", {}), ("status", {"nosuch": 1}), ("mark_timeline", {})]; un = []
    for i, (n, a) in enumerate(wrong):
        o = js(send(J({"jsonrpc": "2.0", "id": 100 + i, "method": "tools/call", "params": {"name": n, "arguments": a}})) or "") or {}; r = o.get("result") or {}; tx = json.dumps(o)
        if not (r.get("isError") or o.get("error")) or len(tx) < 60: un.append("%s %s: %s" % (n, str(a)[:40], tx[:200]))
        R.notes.setdefault("wrong_inputs", []).append([n, str(a)[:40], tx[:300]])
    R.add("10 wrong-typed inputs are refused with the reason", "0 accepted", un or 0, not un)
    a = js(send(J({"jsonrpc": "2.0", "id": 999, "method": "ping"})) or ""); R.add("the same connection still answers after all that", "id 999", a, bool(a) and a.get("id") == 999)
    p.stdin.close(); t = time.time()
    try: p.wait(15); R.add("the helper ends when the assistant closes the connection", "exit 0 within 15 s", p.returncode, p.returncode == 0, time.time() - t)
    except subprocess.TimeoutExpired: p.kill(); R.add("the helper ends when the assistant closes the connection", "within 15 s", "still running", False)

@guard("history with correct times")
def _():
    # a real fault of known time: Windows' firewall stops this copy's traffic for 75 s
    time.sleep(62); once(app.exe, ("mark_timeline", {"text": "examiner mark"})); marked = dt.datetime.now()
    a0 = dt.datetime.now(); ps("New-NetFirewallRule -DisplayName amq -Direction Outbound -Program '%s' -Action Block" % app.exe); time.sleep(75); st = once(app.exe, ("status", {}))[0]; ps("Remove-NetFirewallRule -DisplayName amq"); a1 = dt.datetime.now()
    R.note("status_during_block", st.text); shot("blocked"); time.sleep(75)
    r = once(app.exe, ("events_since", {"after": 0}), ("recent_events", {"hours": 1}), ("history_day", {}), ("what_happened", {"when": "today"}), ("incidents", {"days": 1}))
    for n, x in zip(("events_since", "recent_events", "history_day", "what_happened", "incidents"), r): open(os.path.join(OUT, "hist-%s.txt" % n), "w", encoding="utf8").write(x.text)
    R.note("block_from_to", [a0, a1]); ev = (js(r[0].text) or {}).get("events", []); R.note("events", ev)
    times = [e for e in ev if "examiner mark" in json.dumps(e)]
    def near(e, a, b):
        for v in e.values():
            m = re.match(r"(\d{4}-\d\d-\d\d)[ T](\d\d:\d\d(:\d\d)?)", str(v))
            if m:
                x = dt.datetime.fromisoformat(m.group(1) + " " + m.group(2)); return a - dt.timedelta(seconds=65) <= x <= b + dt.timedelta(seconds=65)
        return None
    R.add("the note is in the history at the minute it was made", marked.strftime("%H:%M"), times[:1], bool(times) and near(times[0], marked, marked))
    inet = [e for e in ev if near(e, a0, a1) and any(k in json.dumps(e).lower() for k in ("internet", "inet", "drop", "offline", "outage"))]
    R.add("75 s without internet is in the history at the right time", "%s to %s" % (a0.strftime("%H:%M:%S"), a1.strftime("%H:%M:%S")), inet[:3] or ev[-6:], bool(inet))

@guard("command line")
def _():
    time.sleep(62); rows = []
    def c(expect, *a):
        code, out, sec = tool(app, *a); rows.append((" ".join(a), expect, code, out[:160])); return code == expect, out
    ok = [c(0, "status")[0], c(0, "capabilities")[0], c(0, "help", "incidents")[0], c(2, "nosuch")[0], c(2, "recent_events", "hours=abc")[0], c(2, "history_day", "date")[0], c(1, "flush_dns")[0]]
    R.add("exit codes: 0 answered, 1 not allowed, 2 wrong question", "as documented", rows, all(ok)); j = [c(2, "nosuch", "--json"), c(1, "flush_dns", "--json"), c(0, "check_destination", "target=example.com", "--json")]
    R.add("--json: errors and plain-text answers are JSON too", "3 JSON objects with the documented codes", [x[1][:200] for x in j], all(x[0] and isinstance(js(x[1]), dict) for x in j))

@guard("approval card")
def _():
    SP.set(3); time.sleep(62); R.note("ask_mode", app.setting("mcpask"))
    def cached(): return "amq-host" in ps("(Get-DnsClientCache).Entry -join ' '") or "github.com" in ps("(Get-DnsClientCache).Entry -join ' '")
    def go(target, answer, wait=90, mouse=False):
        box = []; th = threading.Thread(target=lambda: box.append(once(app.exe, target)[0])); t = time.time(); th.start(); h = card(app); seen = time.time() - t
        if h: time.sleep(1.4); shot("card-" + answer)
        pressed = None
        if h and answer in ("Yes", "No"):
            r = [e for e in find(h, answer)]; mouse or card_press(h, answer); th.join(.1 if mouse else 4); pressed = "automation"
            if th.is_alive(): pressed = "mouse"; r and click(r[0][2])
            mouse or AUTO.append(pressed)
        th.join(wait); return box[0] if box else None, h is not None, time.time() - t, pressed
    AUTO = []; app.open_window(); time.sleep(2)
    a, seen, sec, pr = go(("pin_destination", {"target": "example.org:443"}), "none"); pins = app.settings_all("pin"); R.add("approval card, nobody answers", "refused after 60 s, nothing watched", "%s; card %s; pins %s" % (a, seen, pins), bool(a) and seen and not a.ok and 58 <= sec <= 75 and not any("example.org" in p for p in pins), sec)
    b = once(app.exe, ("flush_dns", {}))[0]; R.add("after that No, nothing is asked for a minute", "refused at once, no card", b, not b.ok and b.sec < 5 and card(app, 1) is None)
    time.sleep(63); a, seen, sec, pr = go(("pin_destination", {"target": "example.org:443"}), "No"); time.sleep(3); pins = app.settings_all("pin"); R.add("approval card, No", "refused, nothing watched", "%s; card %s pressed %s; pins %s" % (a, seen, pr, pins), bool(a) and seen and bool(pr) and sec < 25 and not a.ok and not any("example.org" in p for p in pins), sec)
    time.sleep(63); a, seen, sec, pr = go(("pin_destination", {"target": "example.org:443"}), "Yes"); time.sleep(5); pins = app.settings_all("pin"); R.add("approval card, Yes", "done: example.org is watched", "%s; card %s pressed %s; pins %s" % (a, seen, pr, pins), bool(a) and seen and bool(pr) and sec < 25 and a.ok and any("example.org" in p for p in pins), sec)
    ps("Resolve-DnsName github.com | Out-Null"); c0 = cached(); a, seen, sec, pr = go(("flush_dns", {}), "Yes"); c1 = cached(); R.add("flush DNS after a Yes empties Windows' name cache", "github.com cached before, not after", "before %s, after %s, %s" % (c0, c1, a), None if not c0 else bool(a) and a.ok and not c1, sec)
    R.add("the card's buttons answer to Windows' UI Automation (screen readers)", "each press works within 4 s", AUTO, bool(AUTO) and all(x == "automation" for x in AUTO))
    a, seen, sec, pr = go(("unpin_destination", {"target": "example.org:443"}), "Yes", mouse=True); time.sleep(3); pins = app.settings_all("pin"); R.add("approval card, Yes with a real mouse click", "done: example.org is no longer watched", "%s; card %s pressed %s; pins %s" % (a, seen, pr, pins), bool(a) and seen and pr == "mouse" and sec < 25 and a.ok and not any("example.org" in p for p in pins), sec)
    a, seen, sec, pr = go(("pin_destination", {"target": "example.org:443"}), "Yes", mouse=True); time.sleep(3); pins = app.settings_all("pin"); R.add("approval card, a second Yes with the mouse", "done: example.org is watched again", "%s; card %s pressed %s; pins %s" % (a, seen, pr, pins), bool(a) and seen and pr == "mouse" and sec < 25 and a.ok and any("example.org" in p for p in pins), sec)
    app.close_window(); time.sleep(62); a = once(app.exe, ("unpin_destination", {"target": "example.org:443"}))[0]; R.add("window closed: an action is refused and says why", "refused, the window is closed", a, not a.ok and "window" in a.text and any("example.org" in p for p in app.settings_all("pin")), a.sec)

@guard("inspector")
def _():
    time.sleep(62); r = subprocess.run("npx mcp-inspector --cli \"%s\" --mcp --method tools/list" % app.exe, shell=True, cwd=HERE, capture_output=True, timeout=90); d = js(r.stdout.decode("utf8", "replace")); n = len((d or {}).get("tools", []))
    R.add("MCP Inspector's command line lists the questions at level Act", len(DOC), n if d else (r.stdout[-200:] + r.stderr[-300:]).decode("utf8", "replace"), n == len(DOC) if d else None)

@guard("snapshot after a restart")
def _():
    s = js(once(app.exe, ("snapshot", {}))[0].text) or {}; i = str(s.get("id")); time.sleep(20); a = once(app.exe, ("verify", {"id": i, "goal": "memory_used_pct"}))[0]
    m = once(app.exe, ("my_internet", {}))[0]; d = js(m.text) or {}
    R.add("my_internet: connections open now, or null and when they were last seen", "open_now is there; when it is null, open_when_seen and a note are there", {k: str(d.get(k, "MISSING"))[:120] for k in ("open_now", "open_when_seen", "note")}, "open_now" in d and (d["open_now"] is not None or ("open_when_seen" in d and bool(d.get("note")))))
    app.quit(); app.start(40); b = once(app.exe, ("verify", {"id": i, "goal": "memory_used_pct"}))[0]
    R.add("a snapshot's id can't be mistaken for another run's", "works before a restart, refused after it", [i, a.ok, b.ok, b.text[:160]], len(i) > 4 and a.ok and not b.ok)
R.add("a snapshot is refused after 24 hours", "refused", "a job here ends after 75 minutes", None)

@guard("program closed")
def _():
    app.quit(); a = tool(app, "status"); b = tool(app, "capabilities"); d = js(b[1]) or {}
    R.add("program closed: exit code 3, capabilities still answers not_running", "3, 0, not_running", [a[0], a[1][:160], b[0], d.get("state")], a[0] == 3 and b[0] == 0 and d.get("state") == "not_running", a[2])
    r = once(app.exe, ("status", {}))[0]; R.add("program closed: an assistant is told so", "refused, says it isn't running", r, not r.ok and "open AdeeboMeter" in r.text)
sys.exit(R.finish())
