"""First contact with the official MCP Python SDK, level Off, then what the machine and the program look like from outside."""
import asyncio, json, os, sys, time
from lib import *
from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

R = Results("first"); app = App(r"C:\amq\first")
async def session(fn):
    async with stdio_client(StdioServerParameters(command=app.exe, args=["--mcp"])) as (r, w):
        async with ClientSession(r, w) as s:
            t = time.time(); i = await asyncio.wait_for(s.initialize(), 20); return await fn(s, i, time.time() - t)
def text(res): return "\n".join(getattr(c, "text", "") for c in res.content)
async def off(s, i, took):
    R.add("official Python SDK connects", "server adeebometer, a version", "%s %s, protocol %s" % (i.serverInfo.name, i.serverInfo.version, i.protocolVersion), i.serverInfo.name == "adeebometer", took)
    l = await s.list_tools(); R.note("tools_when_off", [t.name for t in l.tools])
    res = await s.call_tool("status", {}); R.add("first start: status refused", "refused with a clear reason", text(res), bool(res.isError) and "AI assistants" in text(res))
    res = await s.call_tool("capabilities", {}); d = js(text(res)) or {}; R.add("first start: capabilities says access_off", "access_off", d.get("state"), d.get("state") == "access_off")
app.start(30); shot("first-start"); R.note("windows_at_start", app.windows())
try: asyncio.run(session(off))
except Exception as e: R.add("official Python SDK, access off", "works", repr(e), False)
h = app.open_window(); time.sleep(4); shot("window")
if h:
    json.dump([(a, b, c) for a, b, c, _ in tree(h)], open(os.path.join(OUT, "tree-home.json"), "w"), indent=0)
    try:
        s = SettingsPage(app); s.show(); shot("settings"); json.dump([(a, b, c) for a, b, c, _ in tree(h)], open(os.path.join(OUT, "tree-settings.json"), "w"), indent=0)
        t = time.time(); s.set(2); R.add("the level is changed on the Settings page from outside", "mcp=2 kept", app.setting("mcp"), app.setting("mcp") == "2", time.time() - t); shot("settings-2")
    except Exception as e: R.add("the level is changed on the Settings page from outside", "mcp=2 kept", repr(e), False); shot("settings-failed")
else: R.add("window opens", "a window", app.windows(), False)
async def look(s, i, took):
    l = await s.list_tools(); R.note("tools_at_2", [t.name for t in l.tools])
    for n, a in (("status", {}), ("list_checks", {}), ("snapshot", {}), ("hardware_now", {}), ("coverage", {}), ("pc_report", {}), ("incidents", {}), ("flow_list", {})):
        t = time.time(); r = await s.call_tool(n, a); open(os.path.join(OUT, "ans-%s.txt" % n), "w", encoding="utf8").write(text(r)); R.add("answers: " + n, "an answer", text(r)[:200], not r.isError, time.time() - t)
try: asyncio.run(session(look))
except Exception as e: R.add("official Python SDK, level checks", "works", repr(e), False)
R.note("settings_file", open(app.cfg, encoding="utf-8-sig").read().splitlines() if os.path.exists(app.cfg) else None)
app.quit(); sys.exit(R.finish())
