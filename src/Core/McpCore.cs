// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdeeboMeter
{
    // MCP, one JSON message a line: the protocol both doors speak (Windows: the named pipe; Linux: the local socket). Pure: a line in,
    // a line out. The tools, their inputs (Schema) and who may ask are each system's own.
    static partial class Mcp
    {
        public const string Proto = "2025-06-18";
        static readonly string[] Protos = { "2024-11-05", "2025-03-26", "2025-06-18" };
        internal static string Handle(string line, Func<string, Dictionary<string, object>, Tuple<bool, string>> ask)
        {
            object parsed; try { parsed = Json.Closed(line) ? Json.ParseWhole(line) : null;   /* 22 Dec: a message cut off halfway was read as if it were whole */ } catch (Exception e) { if (e is OutOfMemoryException) throw; parsed = null; }
            if (parsed == null) return Err(null, -32700, "Parse error");   /* 21 Dec QA (BUG-10): broken JSON always gets an answer */
            var msg = parsed as Dictionary<string, object>;
            if (msg == null) return Err(null, -32600, parsed is List<object> ? "Invalid request: batches aren't supported - send one message per line" : "Invalid request: a JSON-RPC message is an object");
            object id; bool hasId = msg.TryGetValue("id", out id) && id != null;
            if (hasId && !(id is string || id is double)) return Err(null, -32600, "Invalid request: id must be a string or a number");
            if (id is double) { string raw = Json.TopLevelNumber(line, "id"); if (raw != null) id = new Json.RawNum(raw); }   /* BUG-40: the id echoed exactly as sent */
            object jv; if (!msg.TryGetValue("jsonrpc", out jv) || !(jv is string) || (string)jv != "2.0") return Err(hasId ? id : null, -32600, "Invalid request: jsonrpc must be \"2.0\"");   /* BUG-08 */   /* 19 Dec (H1-46): JSON-RPC ids are never echoed as objects */
            object mo; string method = msg.TryGetValue("method", out mo) ? mo as string : null;
            if (method == null) return hasId ? Err(id, -32600, "Invalid request") : null;   /* a reply to us (we never ask) */
            object po; bool hasPrm = msg.TryGetValue("params", out po) && po != null; var prm = hasPrm ? po as Dictionary<string, object> : null;
            if (!hasId) return null;   /* notifications/initialized, cancelled, ... - nothing to answer */
            if (hasPrm && prm == null) return Err(id, -32602, "Invalid params: params must be an object");   /* BUG-09 */
            switch (method)
            {
                case "initialize":
                    {
                        object pv; string ver = prm != null && prm.TryGetValue("protocolVersion", out pv) && pv is string ? (string)pv : Proto;
                        if (Array.IndexOf(Protos, ver) < 0) ver = Proto;   /* 19 Dec (H1-26): a version this helper speaks, never an echo of any string */
                        return Ok(id, new Dictionary<string, object> {
                            { "protocolVersion", ver },
                            { "capabilities", new Dictionary<string, object> { { "tools", new Dictionary<string, object>() } } },
                            { "serverInfo", new Dictionary<string, object> { { "name", "adeebometer" }, { "version", Program.Version } } },
                            { "instructions", Instructions } });
                    }
                case "ping": return Ok(id, new Dictionary<string, object>());
                case "tools/list":
                    {
                        var list = new List<object>(); var allowed = ask("__allowed", new Dictionary<string, object>());
                        var names = allowed.Item1 ? new HashSet<string>(allowed.Item2.Split(',')) : null;   /* the app not running: every tool is listed; calls then say how to start it */
                        foreach (var t in Tools)
                        {
                            if (names != null ? !names.Contains(t[0]) : t[3] == "3") continue;   /* 19 Dec (H1-27): the app off - only the tools that read, never the ones that act */
                            var schema = Schema(t);
                            list.Add(new Dictionary<string, object> { { "name", t[0] }, { "description", t[1] }, { "inputSchema", schema },
                                { "annotations", new Dictionary<string, object> { { "readOnlyHint", t[3] != "3" && !Writes(t[0]) }, { "destructiveHint", false }, { "openWorldHint", t[3] == "2" } } } });
                        }
                        return Ok(id, new Dictionary<string, object> { { "tools", list } });
                    }
                case "tools/call":
                    {
                        object no; string name = prm != null && prm.TryGetValue("name", out no) ? no as string : null;
                        if (name == null || !Tools.Any(t => t[0] == name)) return Err(id, -32602, "Unknown tool: " + (name ?? "") + (name != null ? NearTool(name) : ""));
                        object ao; bool hasArgs = prm.TryGetValue("arguments", out ao) && ao != null; var args = hasArgs ? ao as Dictionary<string, object> : null;
                        if (hasArgs && args == null) return Err(id, -32602, "Invalid params: arguments must be an object");   /* BUG-09: was quietly read as no arguments */
                        Tuple<bool, string> res;
                        try { res = ask(name, args ?? new Dictionary<string, object>()); }
                        catch (Exception e) { if (e is OutOfMemoryException) throw; res = Tuple.Create(false, "AdeeboMeter couldn't answer: " + e.Message); }
                        return Ok(id, new Dictionary<string, object> {
                            { "content", new List<object> { new Dictionary<string, object> { { "type", "text" }, { "text", res.Item2 ?? "" } } } },
                            { "isError", !res.Item1 } });
                    }
                default: return Err(id, -32601, "Method not found: " + method);
            }
        }
        internal static string NearTool(string name)
        {
            var parts = name.Split('_').Where(p => p.Length > 2).ToList(); var l = Tools.Select(t => t[0]).Where(t => t.StartsWith(name.Substring(0, Math.Min(3, name.Length)), StringComparison.Ordinal) || parts.Any(p => t.Contains(p))).Take(4).ToList();
            return l.Count > 0 ? " (did you mean " + string.Join(", ", l) + "?)" : "";
        }
        static string Ok(object id, object result) { return Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "result", result } }); }
        static string Err(object id, int code, string m) { return Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "error", new Dictionary<string, object> { { "code", (double)code }, { "message", m } } } }); }
    }
}
