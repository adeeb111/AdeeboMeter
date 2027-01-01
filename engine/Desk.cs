// AdeeboMeter's engine - two questions only the desktop can answer: the whole journey of a packet and every check at once. They read what belongs to the one
// who asks (this login's Wi-Fi, apps and files), so the engine never runs them: "adeebometer mcp" does, as that user, and only where the desktop's tools are installed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    static partial class Mcp
    {
        // the names, inputs and answers are the Windows app's own (src/Mcp.cs)
        internal static readonly string[][] Desk = {
            new[] { "packet_journey", "Follows one packet to a site and back, step by step, from this PC's own route table, Wi-Fi, DNS, certificate and path: the address mask sum, MAC tables, NAT, TTL, the radio, TCP, TLS, HTTP and the way back, each on its OSI layer. What was read on this PC is kept apart from how networks work in general. Checks the site first (60 s at most); more questions about the same site within 5 minutes measure nothing. Inputs: target; step (optional): all steps in short without it; 14 or L2 gives that step or layer in full, with the frame bit by bit. For the measured facts alone, journey is shorter.", "journey", "2" },
            new[] { "all_checks", "Every check of this PC and its internet once, a few minutes, quietly. Without an action it starts nothing: how far a run is and what each check last said, worst first. Input: action (optional) = read (default), start, stop.", "allch", "2" } };
        static Dictionary<string, object> DeskIn(string[] t)
        {
            Func<string, object> P = d => new Dictionary<string, object> { { "type", "string" }, { "description", d } }; var r = new Dictionary<string, object> { { "type", "object" } };
            if (t[2] == "allch") r["properties"] = new Dictionary<string, object> { { "action", P("Optional: read (default), start or stop") } }; else { r["properties"] = new Dictionary<string, object> { { "target", P("A host name, address or URL, optionally with :port") }, { "step", P("Optional: a step's number, e.g. 14, or a layer, e.g. L2, in full. Without it all steps in short") } }; r["required"] = new List<object> { "target" }; } return r;
        }
        internal static bool HasDesk { get { return File.Exists(Place.Tools); } }
        // the answer to this message when it is about one of the two, else null. engine: asks the running engine; nobody: what is said when it isn't there
        internal static string AtDesk(string line, string nobody, Func<string, string> engine) { return HasDesk ? AtDesk(line, nobody, engine, DeskRun) : null; }
        internal static string AtDesk(string line, string nobody, Func<string, string> engine, Func<string, string, Tuple<bool, string>> run)
        {
            if (!Json.Closed(line)) return null; var m = Json.ParseWhole(line) as Dictionary<string, object>; object v, id, p; if (m == null || !m.TryGetValue("jsonrpc", out v) || v as string != "2.0" || !m.TryGetValue("id", out id) || !(id is string || id is double) || !m.TryGetValue("method", out v)) return null; string method = v as string;
            if (method == "tools/list")
            {
                string a = engine(line) ?? nobody; if (a == null || !a.EndsWith("]}}", StringComparison.Ordinal) || a.IndexOf("\"tools\":[", StringComparison.Ordinal) < 0 || Off(a)) return a; var b = new StringBuilder(a, 0, a.Length - 3, a.Length + 4000);
                foreach (var t in Desk) b.Append(',').Append(Json.Write(new Dictionary<string, object> { { "name", t[0] }, { "description", t[1] }, { "inputSchema", DeskIn(t) }, { "annotations", new Dictionary<string, object> { { "readOnlyHint", true }, { "destructiveHint", false }, { "openWorldHint", true } } } })); return b.Append("]}}").ToString();
            }
            if (method != "tools/call" || !m.TryGetValue("params", out p)) return null; var q = p as Dictionary<string, object>; if (q == null || !q.TryGetValue("name", out v)) return null; var one = Desk.FirstOrDefault(t => t[0] == v as string); if (one == null) return null;
            if (id is double) { string raw = Json.TopLevelNumber(line, "id"); if (raw != null) id = new Json.RawNum(raw); } object ao; var args = q.TryGetValue("arguments", out ao) && ao != null ? ao as Dictionary<string, object> : new Dictionary<string, object>(); if (args == null) return Err(id, -32602, "Invalid params: arguments must be an object");
            var known = (Dictionary<string, object>)DeskIn(one)["properties"]; var odd = args.Keys.FirstOrDefault(k => !known.ContainsKey(k)); Tuple<bool, string> r;
            if (odd != null) r = No("\"" + Short(odd) + "\" isn't an input of " + one[0] + ". It takes: " + string.Join(", ", known.Keys) + ".");
            else { string l = engine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}"); r = l != null && Off(l) ? No("The tools are off in the settings of this device (tools=no). What the engine knows by itself can still be asked.") : run(one[0], Json.Write(args)); }
            return Ok(id, new Dictionary<string, object> { { "content", new List<object> { new Dictionary<string, object> { { "type", "text" }, { "text", r.Item2 } } } }, { "isError", !r.Item1 } });
        }
        static bool Off(string list) { return list.IndexOf("\"name\":\"ping\"", StringComparison.Ordinal) < 0; }   /* tools=no: the engine lists none that measures */
        internal static Tuple<bool, string> DeskRun(string tool, string args)
        {
            var i = new ProcessStartInfo(Place.Tools) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true }; i.ArgumentList.Add("ask"); i.ArgumentList.Add(tool);
            try
            {
                using (var p = Process.Start(i))
                {
                    p.ErrorDataReceived += (o, e) => { }; p.BeginErrorReadLine(); var said = p.StandardOutput.ReadToEndAsync(); try { p.StandardInput.Write(args); p.StandardInput.Close(); } catch (IOException) { }
                    if (!p.WaitForExit(75000)) { try { p.Kill(true); } catch (InvalidOperationException) { } return No("It took too long and was stopped. Try again in a minute."); } string a = said.Wait(3000) ? said.Result.Trim() : ""; return a == "" ? No("The desktop's tools gave no answer. Install both again from the same package.") : Tuple.Create(p.ExitCode == 0, a);
                }
            }
            catch (System.ComponentModel.Win32Exception e) { return No("The desktop's tools can't be started: " + e.Message); }
        }
    }
}
