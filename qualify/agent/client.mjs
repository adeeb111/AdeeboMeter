// The official MCP TypeScript SDK as an assistant would use it: one JSON line per answer.
// node client.mjs <program> '[["status",{}],["diagnose",{"family":"net"}]]' [ms between questions]
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";
const [exe, calls, gap] = [process.argv[2], JSON.parse(process.argv[3] || "[]"), +(process.argv[4] || 0)];
const out = (o) => process.stdout.write(JSON.stringify(o) + "\n");
const transport = new StdioClientTransport({ command: exe, args: ["--mcp"] });
const client = new Client({ name: "outside-examiner-ts", version: "1.0.0" }, { capabilities: {} });
let t = Date.now();
await client.connect(transport);
out({ connected: true, ms: Date.now() - t, server: client.getServerVersion(), instructions: (client.getInstructions() || "").length, helper: transport.pid });
t = Date.now(); const l = await client.listTools(); out({ tools: l.tools.map((x) => x.name), ms: Date.now() - t });
for (const [name, args] of calls) {
  t = Date.now(); out({ asking: name });
  try { const r = await client.callTool({ name, arguments: args }, undefined, { timeout: 400000 }); out({ name, isError: !!r.isError, text: r.content.map((c) => c.text || "").join("\n"), ms: Date.now() - t }); }
  catch (e) { out({ name, isError: true, protocolError: String(e), text: String(e), ms: Date.now() - t }); }
  if (gap) await new Promise((r) => setTimeout(r, gap));
}
await client.close(); out({ closed: true }); process.exit(0);
