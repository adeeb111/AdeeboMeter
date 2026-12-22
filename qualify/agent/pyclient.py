"""The official MCP Python SDK (mcp 1.30) with short names for the examiner."""
import asyncio, time
from contextlib import asynccontextmanager
from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client
from datetime import timedelta

@asynccontextmanager
async def client(exe):
    async with stdio_client(StdioServerParameters(command=exe, args=["--mcp"])) as (r, w):
        async with ClientSession(r, w, read_timeout_seconds=timedelta(seconds=420)) as s:
            s.info = await asyncio.wait_for(s.initialize(), 30); yield s
class Ans:
    def __init__(self, ok, text, sec): self.ok, self.text, self.sec = ok, text, sec
    def __str__(self): return ("answer" if self.ok else "refused") + " in %.1f s: %s" % (self.sec, self.text[:260])
async def ask(s, name, args=None):
    t = time.time()
    try: r = await s.call_tool(name, args or {}); return Ans(not r.isError, "\n".join(getattr(c, "text", "") for c in r.content), time.time() - t)
    except Exception as e: return Ans(False, "protocol error: " + str(e), time.time() - t)
def once(exe, *calls):
    async def go():
        async with client(exe) as s: return [await ask(s, n, a) for n, a in calls]
    return asyncio.run(go())
