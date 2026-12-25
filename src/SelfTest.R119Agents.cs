// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 21 Dec, ready for agents: finding the app, how far to trust an answer, a past time in one call
    static partial class SelfTest
    {
        static partial void R119AgentsTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Func<string, Dictionary<string, object>> J = s => Json.ParseWhole(s) as Dictionary<string, object>;
            T("r119 agents: capabilities covers every tool, says why it can't answer, stays small", () =>
            {
                var bad = new List<string>(); int was = Cfg.McpLevel;
                try
                {
                    foreach (var t in Mcp.Tools) if (!AgentCard.Use.ContainsKey(t[0])) bad.Add(t[0] + " has no line in AgentCard.Use");
                    foreach (var k in AgentCard.Use.Keys) if (!Mcp.Tools.Any(t => t[0] == k)) bad.Add(k + " is in AgentCard.Use but isn't a tool");
                    foreach (var k in Memory.Changes.Keys) if (!Mcp.Tools.Any(t => t[0] == k)) bad.Add(k + " changes something but isn't a tool");
                    if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
                    foreach (var st in new[] { "ready", "access_off", "not_running", "busy" })
                    {
                        var d = J(Json.Write(AgentCard.Build(st, st == "ready" ? 1 : st == "access_off" ? 0 : -1, null)));
                        foreach (var k in new[] { "version", "schema_version", "state", "access", "next_step", "tasks", "tools", "limits" }) if (!d.ContainsKey(k)) bad.Add(st + " lacks " + k);
                        var tools = ((List<object>)d["tools"]).Cast<Dictionary<string, object>>().ToList();
                        if ((string)d["state"] != st || tools.Count != Mcp.Tools.Length) bad.Add(st + ": state or tools");
                        if (st != "ready" && tools.Any(t => (bool)t["allowed"])) bad.Add(st + " says a tool is allowed");
                        if (st == "ready" && (!(bool)tools.First(t => (string)t["name"] == "status")["allowed"] || (bool)tools.First(t => (string)t["name"] == "diagnose")["allowed"])) bad.Add("Look allows the wrong tools");
                        foreach (var t in tools) if ((string)t["when"] == "" || (string)t["cost"] == "" || (string)t["fresh"] == "" || ((string)t["changes"] == "no") != ((double)t["level"] < 3 && !Memory.Changes.ContainsKey((string)t["name"]))) bad.Add(st + ": " + t["name"]);
                    }
                    int size = Json.Write(AgentCard.Build("ready", 3, M)).Length; if (size > 14000) bad.Add("capabilities is " + size + " characters");
                    sb.AppendLine("      capabilities: " + size + " characters for " + Mcp.Tools.Length + " tools");
                    if (AgentCard.StateOf(true, true) != "busy" || AgentCard.StateOf(false, true) != "access_off" || AgentCard.StateOf(false, false) != "not_running") bad.Add("states");
                    var off = Mcp.Offline("access_off", ""); if (!off.Item1 || !((string)J(off.Item2)["next_step"]).Contains("Settings > General > AI assistants")) bad.Add("off doesn't say how to turn it on");
                    if (Mcp.NoAnswer(true).Contains("open AdeeboMeter") || !Mcp.NoAnswer(true).Contains("assistants are off") || !Mcp.NoAnswer(false).Contains("open AdeeboMeter")) bad.Add("a question asked with assistants off says the app is closed");
                    var one = J(Mcp.Offline("not_running", "incidents").Item2); if (!((Dictionary<string, object>)one["tool"]).ContainsKey("input_schema")) bad.Add("one tool in full"); if (Mcp.Offline("ready", "nope").Item1) bad.Add("an unknown tool got a card");
                    Cfg.McpLevel = 0; if (Mcp.Run("capabilities", new Dictionary<string, object>(), M).Item1) bad.Add("Off still answered an assistant through the pipe");
                    var te = Memory.Answer("capabilities", new Dictionary<string, object>(), "you", M); if (!te.Item1 || (string)J(te.Item2)["state"] != "ready") bad.Add("am capabilities in the Terminal");
                }
                finally { Cfg.McpLevel = was; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 agents: trust - added not changed, no high on thin or old data, unknown is unknown", () =>
            {
                var bad = new List<string>();
                if (Trust.Cap("high", 19, 0) == "high" || Trust.Cap("high", 20, 0) != "high" || Trust.Cap("high", 300, 600) != "low" || Trust.Cap("high", 0, 0) != "unknown" || Trust.Cap("medium", 4, 0) != "low" || Trust.Cap("nonsense", 99, 0) != "unknown") bad.Add("cap");
                string[] shape = { "source", "version", "schema_version", "answered_at", "measured_at", "age_seconds", "sample_count", "counted", "confidence", "confidence_why", "sensors_missing", "limitations", "verify_with" };
                var empty = new Monitor(); var none = new Dictionary<string, object>();
                Func<string, string, Monitor, Dictionary<string, object>> Tr = (tool, json, m) => { string w = Trust.Add(tool, none, json, m); var d = J(w); if (d == null) { bad.Add(tool + " isn't JSON any more"); return none; } var o = J(json); foreach (var k in o.Keys) if (!d.ContainsKey(k) || Json.Write(d[k]) != Json.Write(o[k])) bad.Add(tool + " changed " + k); return (Dictionary<string, object>)d["trust"]; };
                foreach (var tool in Trust.Full.Where(x => x != "check_destination" && x != "pc_report"))
                {
                    var t = Tr(tool, "{\"confidence\":\"confirmed\",\"verdict\":\"ready\"}", empty);
                    foreach (var k in shape) if (!t.ContainsKey(k)) bad.Add(tool + " lacks " + k);
                    if (t.ContainsKey("confidence") && ((string)t["confidence"] == "high" || (string)t["confidence"] == "medium")) bad.Add(tool + " is " + t["confidence"] + " with nothing measured");
                    if (t.ContainsKey("verify_with") && ((List<object>)t["verify_with"]).Count > 3) bad.Add(tool + " has too many commands");
                }
                var fresh = new Monitor(); foreach (var i in Enumerable.Range(0, 25)) { fresh.NetPing.Add(20); fresh.GwPing.Add(3); fresh.Cpu.Add(10); }
                string confirmed = "{\"confidence\":\"confirmed\",\"confidence_why\":\"x\",\"evidence_for\":[{\"kept_answer\":false}]}";
                Func<string, string, Monitor, string> Fam = (f, json, m) => Trust.Of("diagnose", new Dictionary<string, object> { { "family", f } }, J(json), m).Conf;
                if (Fam("net", confirmed, fresh) != "high") bad.Add("a direct test with 25 samples: " + Fam("net", confirmed, fresh));
                if (Fam("net", confirmed.Replace("false", "true"), fresh) != "medium") bad.Add("a kept answer was high");
                if (Fam("net", "{\"confidence\":\"insufficient\"}", fresh) != "unknown") bad.Add("insufficient isn't unknown");
                var c0 = Tr("correlate", "{\"moved_most\":[\"internet_ms\"],\"coverage\":{\"seconds_before\":300,\"seconds_during\":300}}", fresh); if ((string)c0["confidence"] != "medium") bad.Add("correlate: " + c0["confidence"]);
                var c1 = Tr("compare", "{\"metric\":\"internet\",\"today\":\"not enough data\",\"today_minutes\":3,\"week\":20,\"week_minutes\":900}", fresh); if ((string)c1["confidence"] != "unknown") bad.Add("compare without data: " + c1["confidence"]);
                if (!Trust.Add("events_since", none, "{}", null).StartsWith("{\"trust\":", StringComparison.Ordinal) || Trust.Add("mark_timeline", none, "Marked.", null) != "Marked.") bad.Add("an empty object or a sentence");
                // a caller's text never becomes a command
                foreach (var h in new[] { "a;b", "-n", "a b", "$(x)", "a|b", "a`b", "" }) if (Trust.PlainHost(h)) bad.Add("in a command: " + h);
                string dest = Trust.Add("check_destination", new Dictionary<string, object> { { "target", "example.com:8443" } }, "x", fresh); if (!dest.StartsWith("x", StringComparison.Ordinal) || !dest.Contains("Test-NetConnection example.com -Port 8443")) bad.Add("check_destination: " + dest);
                lock (empty.L) empty.Gateway = "1.1.1.1 & calc"; if (Trust.Router(empty).Contains("calc")) bad.Add("a gateway that isn't an address reached a command");
                // can_i_start: ready but never measured is not high
                var full = new AgentDoor.In { Cpu = 10, CpuSamples = 10, RamFree = 16, Disk = 200, Net = 20, Loss = 0, Cores = 8 };
                Func<string, AgentDoor.In, string> Ci = (w, x) => (string)AgentDoor.Decide(w, double.NaN, double.NaN, x)["confidence"];
                if (Ci("download", full) != "high") bad.Add("download, all measured: " + Ci("download", full)); full.Loss = double.NaN; if (Ci("download", full) == "high") bad.Add("download with the line unmeasured was high");
                full.Loss = 0; full.CpuSamples = 1; if (Ci("build", full) == "high") bad.Add("one CPU reading was high");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 agents: what_happened - its times, an unrecorded day is unknown", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 21, 15, 0, 0); DateTime f, t;
                Func<string, double, string> W = (s, h) => { string e = AgentCard.Window(s, h, now, out f, out t); return e != "" ? "!" : f.ToString("MM-dd HH:mm") + ">" + t.ToString("MM-dd HH:mm"); };
                foreach (var x in new[] { new[] { "", "12-20 00:00>12-21 00:00" }, new[] { "today", "12-21 00:00>12-21 15:00" }, new[] { "last_night", "12-20 18:00>12-21 06:00" }, new[] { "2026-12-20 21:30", "12-20 20:30>12-20 22:30" }, new[] { "2026-12-20t21:30", "12-20 20:30>12-20 22:30" }, new[] { "2026-12-19", "12-19 00:00>12-20 00:00" }, new[] { "2026-12-30", "!" }, new[] { "2020-01-01", "!" }, new[] { "whenever", "!" } })
                    if (W(x[0], double.NaN) != x[1]) bad.Add(x[0] + ": " + W(x[0], double.NaN));
                if (W("2026-12-20 21:30", 6) != "12-20 18:30>12-21 00:30") bad.Add("hours=6");
                if (!AgentCard.Headline(0, 0, 0, 3).StartsWith("Unknown", StringComparison.Ordinal) || !AgentCard.Headline(0, 0, 2, 97).StartsWith("No incident, 2 changes", StringComparison.Ordinal)) bad.Add("headline");
                var r = Memory.Answer("what_happened", new Dictionary<string, object>(), "you", M); var d = r.Item1 ? J(r.Item2) : null; if (d == null) throw new InvalidOperationException("no answer: " + r.Item2);
                foreach (var k in Memory.Outputs["what_happened"].Split(',')) if (!d.ContainsKey(k)) bad.Add("lacks " + k);
                if ((double)((Dictionary<string, object>)d["coverage"])["coverage_pct"] == 0 && (string)((Dictionary<string, object>)d["trust"])["confidence"] != "unknown") bad.Add("nothing recorded, yet " + ((Dictionary<string, object>)d["trust"])["confidence"]);
                var cov = J(Proof.WithCoverage("differences", new Dictionary<string, object> { { "hours", 5.0 } }, "{\"from\":\"2026-12-01 00:00:00\",\"to\":\"2026-12-02 00:00:00\"}")); if ((double)((Dictionary<string, object>)cov["coverage"])["asked_minutes"] != 1440) bad.Add("differences before= has another time's coverage");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 agents: connect, list, diagnose, verify over MCP; the setup survives an update", () =>
            {
                var bad = new List<string>(); int was = Cfg.McpLevel; var runWas = Mcp.CheckRun; var okWas = Mcp.CheckAllowed;
                string dir = Path.Combine(Path.GetTempPath(), "am-agent-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    lock (Mcp.askedAt) { Mcp.askedAt.Clear(); Mcp.askedBy.Clear(); } lock (Mcp.heavyAt) Mcp.heavyAt.Clear();
                    Cfg.McpLevel = 2; Mcp.CheckAllowed = id => true; Mcp.CheckRun = (id, ins, run, done) => done(id, new List<string[]> { new[] { "0", "Test", "fine", "", "" } });   /* the checkup's steps answer at once */
                    Func<string, Dictionary<string, object>, Tuple<bool, string>> ask = (t, a) => Mcp.Run(t, a, M); int n = 0;
                    Func<string, string, Dictionary<string, object>> Rpc = (method, prm) => (Dictionary<string, object>)J(Mcp.Handle("{\"jsonrpc\":\"2.0\",\"id\":" + (++n) + ",\"method\":\"" + method + "\",\"params\":" + prm + "}", ask))["result"];
                    Func<string, string, Dictionary<string, object>> Call = (tool, args) => { var r = Rpc("tools/call", "{\"name\":\"" + tool + "\",\"arguments\":" + args + "}"); string text = (string)((Dictionary<string, object>)((List<object>)r["content"])[0])["text"]; if ((bool)r["isError"]) { bad.Add(tool + ": " + text); return new Dictionary<string, object>(); } return J(text); };
                    if (!((string)Rpc("initialize", "{}")["instructions"]).Contains("capabilities")) bad.Add("the instructions don't name capabilities");
                    if (((List<object>)Rpc("tools/list", "{}")["tools"]).Count != Mcp.Tools.Count(t => t[3] != "3")) bad.Add("tools/list");
                    if ((string)Call("capabilities", "{}")["state"] != "ready") bad.Add("capabilities");
                    var dx = Call("diagnose", "{\"family\":\"pc\"}"); if (!dx.ContainsKey("confidence") || !dx.ContainsKey("trust") || ((List<object>)((Dictionary<string, object>)dx["trust"])["verify_with"]).Count == 0) bad.Add("diagnose has no commands to check it");
                    var sn = Call("snapshot", "{}"); var ve = Call("verify", "{\"id\":\"" + sn["id"] + "\"}"); if (!ve.ContainsKey("trust") || (string)((Dictionary<string, object>)ve["trust"])["confidence"] == "high") bad.Add("verify");
                    // AdeeboMeter's own chat with assistants Off: the person said Yes there, so a question that isn't instant runs
                    Cfg.McpLevel = 0; var ch = Mcp.RunForAsk("agents", new Dictionary<string, object>(), M); if (!ch.Item1 || ch.Item2.Contains("\"trust\"")) bad.Add("the chat with assistants off: " + ch.Item2);
                    if (Mcp.Run("agents", new Dictionary<string, object>(), M).Item1) bad.Add("Off answered an assistant");
                    // the link: made, kept, pointed at the next version while the old one is still open
                    Directory.CreateDirectory(dir); string v1 = Path.Combine(dir, "v1.exe"), v2 = Path.Combine(dir, "v2.exe"), ag = Path.Combine(dir, "agent"); File.WriteAllText(v1, "one"); File.WriteAllText(v2, "second");
                    string link = Mcp.LinkIn(ag, v1); if (File.ReadAllText(link) != "one" || Mcp.LinkIn(ag, v1) != link) bad.Add("link one");
                    File.Delete(v1); if (File.ReadAllText(link) != "one") bad.Add("the link died with the old version");
                    using (new FileStream(link, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) { if (Mcp.LinkIn(ag, v2) != link || File.ReadAllText(link) != "second") bad.Add("not pointed at the new version"); }
                    Mcp.LinkIn(ag, v2); if (Directory.GetFiles(ag).Length != 1) bad.Add("an old link was left");
                }
                finally { Cfg.McpLevel = was; Mcp.CheckRun = runWas; Mcp.CheckAllowed = okWas; lock (Mcp.askedAt) { Mcp.askedAt.Clear(); Mcp.askedBy.Clear(); } lock (Mcp.heavyAt) Mcp.heavyAt.Clear(); try { Directory.Delete(dir, true); } catch (IOException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
