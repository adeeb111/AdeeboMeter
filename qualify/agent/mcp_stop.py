"""A. Access is turned off on the Settings page in the middle of a check, again and again. Does the check end, is the next request
refused quickly, and does a check after access is back on answer (an earlier tester saw one hang for over 75 s)?"""
import asyncio, sys, time
from lib import *
from pyclient import client, ask
from concurrent.futures import ThreadPoolExecutor
import comtypes
UI = ThreadPoolExecutor(1, initializer=comtypes.CoInitialize)   # every touch of the window from one thread of its own

R = Results("stop"); rows = []; DEADLINE = time.time() + 55 * 60
ORDER = [("diagnose", {"family": "net"}), ("diagnose", {"family": "pc"}), ("run_check", {"id": "mtr", "inputs": ["example.com"]}), ("diagnose", {"family": "all"}), ("whats_wrong", {}), ("where_is_the_break", {})]
LATER = ("run_check", {"id": "dig", "inputs": ["example.com"]})
async def cycle(app, sp, i, call):
    loop = asyncio.get_running_loop(); row = {"cycle": i, "check": call[0] + " " + str(call[1])}
    await loop.run_in_executor(UI, sp.set, 2); await loop.run_in_executor(UI, sp.ready, 0)
    async with client(app.exe) as s:
        fin = []; task = asyncio.create_task(ask(s, *call)); task.add_done_callback(lambda _: fin.append(time.time())); began = time.time()
        await asyncio.sleep(8 + i / 12 if call[0] == "where_is_the_break" else 3 + (i % 4) * 3)   # that check takes about 9 s: aim at its end
        t = await loop.run_in_executor(UI, sp.set, 0); row["took_effect_s"] = round(time.time() - t, 2)
        row["answer_came_before_the_click"] = bool(fin) and fin[0] < t; row["still_running_when_stopped"] = not row["answer_came_before_the_click"]
        async with client(app.exe) as s2:
            q = time.time(); a = await ask(s2, "status"); row["next_request_s"] = round(time.time() - q, 2); row["next_request"] = a.text[:100]; row["next_refused"] = not a.ok
        try: a = await asyncio.wait_for(task, 200); row["check_ended_s"] = round(time.time() - t, 1); row["check_said"] = a.text[:140]; row["check_refused"] = not a.ok
        except asyncio.TimeoutError: row["check_ended_s"] = 999; row["check_said"] = "nothing in 200 s"; row["check_refused"] = False
        row["check_took_s"] = round(fin[0] - began, 2) if fin else None; row["answer_after_click_s"] = round(fin[0] - t, 2) if fin else None
        await loop.run_in_executor(UI, sp.set, 2)
        q = time.time(); a = await ask(s, *LATER); row["later_check_s"] = round(time.time() - q, 1); row["later_ok"] = a.ok; row["later_said"] = a.text[:140]
    rows.append(row); say(row); R.note("cycles", rows)
i = 0
for session in range(3):
    if time.time() > DEADLINE: break
    app = App(r"C:\amq\stop%d" % session, ["mcp=2", "setupdone=1"]); app.start(40); sp = SettingsPage(app); start = app.reading()
    for call in ORDER:
        if time.time() > DEADLINE: break
        i += 1
        try: asyncio.run(cycle(app, sp, i, call))
        except Exception as e: rows.append({"cycle": i, "check": call[0], "error": repr(e)[:300]}); say(rows[-1]); shot("cycle-%d" % i)
        time.sleep(8)
    R.note("readings_%d" % session, [start, app.reading()]); R.note("log_%d" % session, [l for l in open(os.path.join(app.dir, "AdeeboMeter.log"), encoding="utf8", errors="replace").read().splitlines() if "mcp" in l][-60:] if os.path.exists(os.path.join(app.dir, "AdeeboMeter.log")) else None)
    app.quit()
ok = [r for r in rows if "error" not in r]; mid = [r for r in ok if r["still_running_when_stopped"]]; n = len(mid)
R.add("access was turned off in the middle of a check", "at least 10 times", "%d of %d cycles (%d cycles stopped with an error of this suite)" % (n, len(rows), len(rows) - len(ok)), n >= 10)
R.add("the running check ends and its answer isn't given", "refused within 15 s of the click, every time", [(r["check"], r["answer_after_click_s"], r["check_refused"]) for r in mid], bool(mid) and all(r["check_refused"] and r["check_ended_s"] <= 15 for r in mid), max([r["check_ended_s"] for r in mid] or [0]))
R.add("the next request while access is off is refused", "within 5 s, every time", [(r["next_request_s"], r["next_refused"]) for r in ok], bool(ok) and all(r["next_refused"] and r["next_request_s"] <= 5 for r in ok), max([r["next_request_s"] for r in ok] or [0]))
R.add("access back on: a later check answers (no hang)", "an answer within 75 s, every time", [(r["later_check_s"], r["later_ok"], "" if r["later_ok"] else r["later_said"]) for r in ok], bool(ok) and all(r["later_ok"] and r["later_check_s"] <= 75 for r in ok), max([r["later_check_s"] for r in ok] or [0]))
sys.exit(R.finish())
