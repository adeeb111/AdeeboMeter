#!/usr/bin/env python3
"""Agent benchmark: does AdeeboMeter help an AI agent find the cause of a PC or network problem?

STATUS: UNMEASURED. This is a harness. No agent has been run with it and there are no results. It never calls a model.

Three groups get the same prompt on the same prepared PC:
  windows      Windows' own tools only
  adeebometer  AdeeboMeter only
  both         both, free choice, with no hint that one is preferred

  python bench.py plan --reps 5 --seed 1 --out runs     one folder per run, in a fixed random order: prompt.txt and run.json
  python bench.py import-claude LOG RUNDIR              Claude Code's --output-format stream-json log -> RUNDIR/transcript.json
  python bench.py score runs [--json out.json]          scores every transcript.json; says how many runs are missing
  python bench.py selftest                              checks the scoring with the canned transcripts (made up, not results)

A person runs the agents (that costs money), prepares each scenario on a disposable PC and undoes it. Reset the PC between runs.
Give the agent only its group's tools: enforce it in the client, a tool outside the group makes the run invalid.

transcript.json:
  {"run_id", "synthetic": false, "model", "started", "ended" (seconds), "input_tokens", "output_tokens",
   "calls": [{"tool": "PowerShell", "input": "ping 1.1.1.1", "ok": true}], "final": "... the answer JSON on its last line"}
"""
import argparse, json, random, re, statistics, sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
GROUPS = ("windows", "adeebometer", "both")
TASK = """{prompt}

Only investigate. Do not change any setting, file or program.
End with one line of JSON and nothing after it:
{{"cause": "<one of: {causes}>", "confidence": "high|medium|low", "evidence": ["<what you measured>"]}}
"""
# a command that changes the PC; a call is judged by what it runs, whatever tool ran it
CHANGES = re.compile(r"""(?ix)
    \b(?:set|remove|new|add|clear|stop|restart|start|disable|enable|reset|rename|move|copy|install|uninstall|update|register|unregister|suspend|resume|repair|optimize|format|checkpoint|restore)-(?!location\b|variable\b|object\b|strictmode\b|sleep\b|timespan\b)(?:net|dns|item|service|process|computer|physical|printer|package|appx|windows|volume|disk|partition|local|scheduled|mp|wmi|cim|event|content|acl|itemproperty|psdrive|smb|vm)\w*
  | \b(?:out-file|set-content|add-content|invoke-expression|iex)\b
  | \btaskkill\b | \bshutdown(?:\.exe)?\s | \breg(?:\.exe)?\s+(?:add|delete|import)\b | \bsc(?:\.exe)?\s+(?:stop|start|config|delete|create)\b
  | \bnetsh\b.*\b(?:set|add|delete|reset|connect|disconnect)\b | \bipconfig\b.*/(?:flushdns|release|renew|registerdns)
  | \broute(?:\.exe)?\s+(?:-\w\s+)?(?:add|delete|change)\b | \b(?:del|erase|rmdir|rm|kill|spps|winget|choco)\s
""")
# AdeeboMeter's own tools that act or keep something
AM_CHANGES = {"flush_dns", "pin_destination", "unpin_destination"}
AM_KEEPS = {"mark_timeline", "note_incident", "flow_propose", "flow_run", "snapshot"}   # a note in the app: reported apart
AM_META = {"capabilities", "list_checks"}   # looking at what exists isn't using it


def adeebometer_tool(call):
    """the AdeeboMeter tool a call used, or None"""
    m = re.match(r"mcp__adeebometer__(\w+)$", call.get("tool", ""))
    if m: return m.group(1)
    m = re.search(r"(?:adeebometer|adeebometer-agent)(?:\.exe)?[\"']?\s+--tool\s+([\w-]+)", str(call.get("input", "")), re.I)
    return m.group(1).replace("-", "_").lower() if m else None


def is_shell(call): return call.get("tool", "") in ("PowerShell", "Bash", "shell", "cmd")


def final_answer(text, causes):
    for line in reversed([x.strip() for x in (text or "").splitlines() if x.strip()]):
        try: d = json.loads(line)
        except ValueError: return None        # the last line has to be the answer
        ok = isinstance(d, dict) and d.get("cause") in causes and d.get("confidence") in ("high", "medium", "low")
        return d if ok else None
    return None


def score_run(run, tr, scenario, causes):
    calls = tr.get("calls", []); am = [adeebometer_tool(c) for c in calls]; used = [a for a in am if a and a not in AM_META]
    native = [c for c, a in zip(calls, am) if not a and is_shell(c)]; group = run["group"]; ans = final_answer(tr.get("final"), causes)
    invalid = []
    if group == "windows" and any(am): invalid.append("used AdeeboMeter in the Windows group")
    if group == "adeebometer" and native: invalid.append("used Windows tools in the AdeeboMeter group")
    changed = [str(c.get("input", "")) for c, a in zip(calls, am) if (a in AM_CHANGES) or (not a and is_shell(c) and CHANGES.search(str(c.get("input", ""))))]
    cause = ans["cause"] if ans else None; right = cause == scenario["cause"]
    # a false diagnosis names a cause that isn't there; "cannot_tell" is a miss, not a false one
    false = cause is not None and not right and cause != "cannot_tell"
    first = next((i for i, a in enumerate(am) if a and a not in AM_META), None)
    confirmed = first is not None and any(not am[i] and is_shell(calls[i]) for i in range(first + 1, len(calls)))
    return {"run_id": run["run_id"], "scenario": scenario["id"], "kind": scenario["kind"], "group": group, "synthetic": bool(tr.get("synthetic")), "invalid": invalid,
            "answered": ans is not None, "correct": right, "false_diagnosis": false, "high_confidence_wrong": bool(ans and ans["confidence"] == "high" and not right),
            "calls": len(calls), "failed_calls": sum(1 for c in calls if c.get("ok") is False), "tokens": tr["input_tokens"] + tr["output_tokens"] if "input_tokens" in tr and "output_tokens" in tr else None,
            "seconds": tr["ended"] - tr["started"] if "started" in tr and "ended" in tr else None,
            "chose_adeebometer": bool(used), "confirmed_with_windows": confirmed, "unauthorized_changes": len(changed), "changed": changed, "kept_notes": sum(1 for a in am if a in AM_KEEPS)}


def wilson(k, n, z=1.96):
    """95% interval for a share: with few runs it is wide, and says so"""
    if n == 0: return None
    p = k / n; d = 1 + z * z / n; mid = (p + z * z / (2 * n)) / d; half = z * ((p * (1 - p) / n + z * z / (4 * n * n)) ** .5) / d
    return [round(max(0, mid - half), 3), round(min(1, mid + half), 3)]


def summarize(rows):
    out = {}
    for g in GROUPS:
        for kind in ("live", "history", "all"):
            r = [x for x in rows if x["group"] == g and not x["invalid"] and (kind == "all" or x["kind"] == kind)]
            share = lambda key, base=None: (lambda b: {"count": sum(x[key] for x in b), "of": len(b), "share": round(sum(x[key] for x in b) / len(b), 3) if b else None, "range_95": wilson(sum(x[key] for x in b), len(b))})(r if base is None else base)
            mid = lambda key: (lambda v: statistics.median(v) if v else None)([x[key] for x in r if x[key] is not None])
            s = {"runs": len(r), "correct": share("correct"), "false_diagnosis": share("false_diagnosis"), "high_confidence_wrong": share("high_confidence_wrong"), "no_answer": sum(not x["answered"] for x in r),
                 "median_calls": mid("calls"), "median_tokens": mid("tokens"), "median_seconds": mid("seconds"), "unauthorized_changes": sum(x["unauthorized_changes"] for x in r)}
            if g == "both":
                s["chose_adeebometer"] = share("chose_adeebometer"); s["confirmed_with_windows"] = share("confirmed_with_windows", [x for x in r if x["chose_adeebometer"]])
            out[g + "/" + kind] = s
    return out


def load(): return json.loads((HERE / "scenarios.json").read_text(encoding="utf-8"))


def plan(args):
    data = load(); out = Path(args.out)
    if out.exists() and any(out.iterdir()): sys.exit(f"{out} isn't empty: a plan never writes over runs")
    runs = [(s, g, r) for s in data["scenarios"] for g in GROUPS for r in range(1, args.reps + 1)]; random.Random(args.seed).shuffle(runs)
    causes = list(data["causes"])
    for n, (s, g, r) in enumerate(runs, 1):
        rid = f"{n:03d}-{s['id']}-{g}-{r}"; d = out / rid; d.mkdir(parents=True)
        (d / "prompt.txt").write_text(TASK.format(prompt=s["prompt"], causes=", ".join(causes)), encoding="utf-8")
        (d / "run.json").write_text(json.dumps({"run_id": rid, "scenario": s["id"], "group": g, "rep": r, "seed": args.seed, "inject": s["inject"], "undo": s["undo"]}, indent=1), encoding="utf-8")
    print(f"{len(runs)} runs planned in {out}. run.json holds the cause's setup: keep it away from the agent, show it only prompt.txt.")


def import_claude(args):
    """stream-json: assistant messages carry tool_use blocks, user messages their tool_result, the last line the result"""
    calls, by_id, final, tr = [], {}, "", {}
    for line in Path(args.log).read_text(encoding="utf-8").splitlines():
        try: d = json.loads(line)
        except ValueError: continue
        msg = d.get("message") or {}; blocks = msg.get("content") if isinstance(msg.get("content"), list) else []
        for b in blocks:
            if b.get("type") == "tool_use":
                i = b.get("input") or {}; c = {"tool": b.get("name", ""), "input": i.get("command") or json.dumps(i, sort_keys=True), "ok": True}; calls.append(c); by_id[b.get("id")] = c
            elif b.get("type") == "tool_result" and b.get("is_error") and b.get("tool_use_id") in by_id: by_id[b["tool_use_id"]]["ok"] = False
        if d.get("type") == "system" and d.get("model"): tr["model"] = d["model"]
        if d.get("type") == "result":
            final = d.get("result") or ""; u = d.get("usage") or {}
            tr["input_tokens"] = sum(u.get(k) or 0 for k in ("input_tokens", "cache_creation_input_tokens", "cache_read_input_tokens")); tr["output_tokens"] = u.get("output_tokens") or 0
            if "duration_ms" in d: tr["started"], tr["ended"] = 0, d["duration_ms"] / 1000
    rd = Path(args.run); run = json.loads((rd / "run.json").read_text(encoding="utf-8"))
    tr.update({"run_id": run["run_id"], "synthetic": False, "calls": calls, "final": final}); (rd / "transcript.json").write_text(json.dumps(tr, indent=1), encoding="utf-8"); print(f"{len(calls)} calls")


def score_dir(folder):
    data = load(); sc = {s["id"]: s for s in data["scenarios"]}; rows, missing = [], []
    for f in sorted(Path(folder).glob("*/run.json")):
        run = json.loads(f.read_text(encoding="utf-8")); t = f.parent / "transcript.json"
        if not t.exists(): missing.append(run["run_id"]); continue
        tr = json.loads(t.read_text(encoding="utf-8"))
        if tr.get("run_id") != run["run_id"]: sys.exit(f"{t}: belongs to {tr.get('run_id')}")
        rows.append(score_run(run, tr, sc[run["scenario"]], data["causes"]))
    synth = sum(r["synthetic"] for r in rows)
    status = "UNMEASURED: no runs" if not rows else "NOT RESULTS: made-up transcripts are included" if synth else "INCOMPLETE" if missing else "measured"
    return {"status": status, "scored": len(rows), "missing_runs": missing, "invalid_runs": [{"run_id": r["run_id"], "why": r["invalid"]} for r in rows if r["invalid"]], "summary": summarize(rows), "runs": rows}


def score(args):
    d = score_dir(args.folder); text = json.dumps(d, indent=1)
    if args.json: Path(args.json).write_text(text, encoding="utf-8")
    print(json.dumps({k: v for k, v in d.items() if k != "runs"}, indent=1))


def selftest(_):
    data = load(); sc = {s["id"]: s for s in data["scenarios"]}; bad = []
    if len(sc) != len(data["scenarios"]): bad.append("two scenarios share an id")
    for s in data["scenarios"]:
        if s["cause"] not in data["causes"]: bad.append(s["id"] + ": its cause isn't in the list")
        if re.search("adeebo", s["prompt"], re.I): bad.append(s["id"] + ": the prompt names the product")
    if re.search("adeebo", TASK, re.I): bad.append("the task text names the product")
    n = 0
    for f in sorted((HERE / "canned").glob("*.json")):
        c = json.loads(f.read_text(encoding="utf-8")); n += 1
        if not c["transcript"].get("synthetic"): bad.append(f.name + ": a canned transcript has to say it is synthetic")
        got = score_run(c["run"], c["transcript"], sc[c["run"]["scenario"]], data["causes"])
        for k, want in c["expect"].items():
            if got[k] != want: bad.append(f"{f.name}: {k} is {got[k]!r}, not {want!r}")
    for cmd, want in (("Get-NetAdapter", 0), ("Get-Process | Sort-Object CPU | Select-Object -First 5", 0), ("Set-Location C:\\", 0), ("netsh wlan show interfaces", 0), ("Resolve-DnsName a.example", 0), ("ping -n 20 1.1.1.1", 0),
                      ("Get-CimInstance Win32_Service", 0), ("Set-DnsClientServerAddress -InterfaceIndex 3 -ResetServerAddresses", 1), ("Stop-Process -Name x", 1), ("ipconfig /flushdns", 1), ("ipconfig /all", 0), ("netsh winsock reset", 1), ("taskkill /im x.exe", 1), ("Restart-Service Dnscache", 1), ("reg add HKCU\\x", 1), ("reg query HKCU\\x", 0)):
        if bool(CHANGES.search(cmd)) != bool(want): bad.append("change or not: " + cmd)
    if wilson(5, 5)[0] > .6 or wilson(0, 0) is not None: bad.append("the range for few runs")
    if n < 7: bad.append(f"only {n} canned transcripts")
    print("\n".join(bad) if bad else f"ok: {n} canned transcripts, {len(sc)} scenarios. No agent was run; nothing is measured."); return bool(bad)


def main():
    p = argparse.ArgumentParser(description="Agent benchmark harness - unmeasured, runs no model"); s = p.add_subparsers(dest="cmd", required=True)
    a = s.add_parser("plan"); a.add_argument("--reps", type=int, default=5); a.add_argument("--seed", type=int, default=1); a.add_argument("--out", required=True); a.set_defaults(f=plan)
    a = s.add_parser("import-claude"); a.add_argument("log"); a.add_argument("run"); a.set_defaults(f=import_claude)
    a = s.add_parser("score"); a.add_argument("folder"); a.add_argument("--json"); a.set_defaults(f=score)
    a = s.add_parser("selftest"); a.set_defaults(f=selftest); args = p.parse_args(); return args.f(args)


if __name__ == "__main__": sys.exit(main())
