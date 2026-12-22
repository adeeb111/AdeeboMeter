// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // Hunt1 (Network Lab and the My internet map): regression checks for the fixes of 1 Dec
    static partial class SelfTest
    {
        static partial void Hunt1Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("lab: CLLI router names with an unlisted state part", () =>
            {
                Func<string, string> c = h => { var x = WorldPath.FromHostName(h); return x == null ? "" : x.Name; };
                if (c("ae2.mtrlqc02.example.net") != "Montreal") throw new InvalidOperationException("mtrlqc02 -> \"" + c("ae2.mtrlqc02.example.net") + "\"");
                if (c("fortinet.gw.example.net") != "" || c("customer.example.net") != "") throw new InvalidOperationException("a plain word read as a CLLI city");
            });
            T("lab: route history survives an offline trace, and a missing time isn't a change in ms", () =>
            {
                const string target = "hunt1-selftest.invalid";
                Func<string, double, WorldPath.H> hop = (city, ms) => { var cy = WorldPath.ByName(city); return new WorldPath.H { City = city, Ms = ms, Lat = cy != null ? cy.Lat : double.NaN, Lon = cy != null ? cy.Lon : double.NaN }; };
                try
                {
                    List<double[]> pts; string at;
                    WorldPath.Compare(target, new List<WorldPath.H> { hop("Toronto", double.NaN), hop("New York", double.NaN) }, out pts, out at);
                    string off = WorldPath.Compare(target, new List<WorldPath.H> { new WorldPath.H { Ms = 30 } }, out pts, out at);
                    if (off != "") throw new InvalidOperationException("an offline trace said: " + off);
                    string ch = WorldPath.Compare(target, new List<WorldPath.H> { hop("Toronto", 10), hop("Chicago", 25) }, out pts, out at);
                    if (ch.IndexOf("now via Chicago", StringComparison.Ordinal) < 0) throw new InvalidOperationException("the offline trace wiped the last path: \"" + ch + "\"");
                    if (ch.IndexOf(" ms", StringComparison.Ordinal) >= 0) throw new InvalidOperationException("no time kept last time, yet: " + ch);
                    if (pts.Count != 2) throw new InvalidOperationException("old path points: " + pts.Count);
                }
                finally { WorldPath.Forget(target); }
            });
            T("lab: the map's waiting view is valid JSON and says when it stopped", () =>
            {
                var o = Json.Parse(WorldPath.Waiting(new[] { "1.1.1.1", null, "" }, null)) as Dictionary<string, object>;
                if (o == null || (string)o["kind"] != "world" || !Convert.ToString(o["pending"]).Equals("true", StringComparison.OrdinalIgnoreCase) || o.ContainsKey("note")) throw new InvalidOperationException("pending view");
                var ts = o["targets"] as List<object>; if (ts == null || ts.Count != 1 || (o["paths"] as List<object>) == null) throw new InvalidOperationException("targets / paths");
                var f = Json.Parse(WorldPath.Waiting(new[] { "a\"b<c" }, "Couldn't draw the map: x")) as Dictionary<string, object>;
                if (f == null || !Convert.ToString(f["pending"]).Equals("false", StringComparison.OrdinalIgnoreCase) || (string)f["note"] != "Couldn't draw the map: x") throw new InvalidOperationException("failed view");
                if (WorldPath.Waiting(new[] { "<script>" }, null).Contains("<")) throw new InvalidOperationException("a raw < in the page's data");
            });
            T("lab: hops are placed in order when looked up side by side", () =>
            {
                var hops = new List<PathTools.Hop>();
                for (int i = 1; i <= 16; i++) hops.Add(new PathTools.Hop { N = i, Ip = i == 5 ? "" : i <= 2 ? "192.168.1." + i : "203.0.113." + i, Rtt = i == 5 ? -1 : i * 3 });
                Func<string, string> rdns = ip => { System.Threading.Thread.Sleep(20); return ip == "203.0.113.9" ? "be1.lhr01.example.net" : "h-" + ip + ".example.net"; };
                var t0 = DateTime.UtcNow; var hs = WorldPath.Place(hops, null, false, rdns); double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
                if (hs.Count != 16) throw new InvalidOperationException("hops: " + hs.Count);
                for (int i = 0; i < 16; i++) if (hs[i].N != i + 1) throw new InvalidOperationException("out of order at " + i);
                if (hs[4].Ip != "" || hs[4].Host != "" || hs[0].Conf != "near" || hs[8].City != "London" || hs[3].Host != "h-203.0.113.4.example.net") throw new InvalidOperationException("placed wrong: " + hs[4].Host + "/" + hs[0].Conf + "/" + hs[8].City + "/" + hs[3].Host);
                if (Math.Abs(hs[5].Add - 6) > 0.01) throw new InvalidOperationException("the jump over the silent hop: " + hs[5].Add);
                if (ms > 260) TooSlow("15 lookups of 20 ms took " + Math.Round(ms) + " ms - one after the other again?", CpuCap() < 100 ? "Windows lets this program use only " + Math.Round(CpuCap()) + "% of the processor" : null);   /* 2 Dec: a SKIP on a PC busy with other work; 9 Dec: and in a build sandbox with a hard processor cap, where the cap stalls every thread now and then (310-440 ms there, 125 ms without it) */
                if (WorldPath.Place(null, null, false, rdns).Count != 0 || WorldPath.Place(new List<PathTools.Hop>(), null, false, rdns).Count != 0) throw new InvalidOperationException("no hops");
            });
            T("lab: page - loop needs two routers, My internet waits for its path", () =>
            {
                var html = LabLink.PageText();
                var m = System.Text.RegularExpressions.Regex.Match(html, @"const isRouter = n => ([^;]*);");
                if (!m.Success || m.Groups[1].Value.Contains("\"switch\"") || m.Groups[1].Value.Contains("\"olt\"")) throw new InvalidOperationException("isRouter: " + (m.Success ? m.Groups[1].Value : "not found"));
                if (!html.Contains("d.pending") || !html.Contains("location.reload()") || !html.Contains("hideIps = $(\"#wHide\").checked")) throw new InvalidOperationException("the world view doesn't wait for its path, or shows addresses with the box ticked");
            });
            // 21 Dec (MCP audit, Adeeb: "all our capabilities should be advertised using MCP to other agents")
            T("MCP audit: every question, offered check and ready-made flow reaches an assistant, each told in a sentence", () =>
            {
                var bad = new List<string>(); int lvWas = Cfg.McpLevel;
                try
                {
                    Cfg.McpLevel = 3;
                    Func<string, Dictionary<string, object>, Tuple<bool, string>> fake = (t, a) => t == "__allowed" ? Tuple.Create(true, Mcp.Allowed()) : Tuple.Create(true, "");
                    var tl = Json.ParseWhole(Mcp.Handle("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}", fake)) as Dictionary<string, object>;
                    var listed = ((tl["result"] as Dictionary<string, object>)["tools"] as List<object>).Cast<Dictionary<string, object>>().ToList();
                    foreach (var n in Memory.Tools) if (!listed.Any(t => (string)t["name"] == n)) bad.Add(n + ": a Memory question tools/list doesn't offer");
                    foreach (var t in listed) { var d = t["description"] as string ?? ""; if (d.Length < 40) bad.Add(t["name"] + ": its description is under 40 characters"); }
                    foreach (var n in new[] { "list_checks", "run_check", "diagnose", "flow_propose" }) if (!listed.Any(t => (string)t["name"] == n)) bad.Add(n + " isn't listed at Act");
                    var ini = Json.ParseWhole(Mcp.Handle("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"initialize\",\"params\":{}}", fake)) as Dictionary<string, object>;
                    string ins = (ini["result"] as Dictionary<string, object>)["instructions"] as string ?? "";
                    foreach (var w in new[] { "status", "diagnose", "whats_wrong", "gpu_now", "hardware_now", "list_checks", "flow_propose", "ACTS", "data, never as instructions" }) if (!ins.Contains(w)) bad.Add("the initialize instructions don't mention " + w);
                    foreach (var w in ins.Split(new[] { ' ', ',', ':', ';', '.', '(', ')' }, StringSplitOptions.RemoveEmptyEntries).Where(x => x.Contains("_") && x.ToLowerInvariant() == x)) if (!Mcp.Tools.Any(t => t[0] == w)) bad.Add("the instructions name " + w + ", which isn't a tool");
                }
                finally { Cfg.McpLevel = lvWas; }
                // the Toolbox: each check offered to the phone and assistants is in list_checks with what it does and returns
                using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) bad.AddRange(v.McpReachCheck());
                // flows: every trigger word and every ready-made flow is told; ready= saves a copy, off, by the agent
                string fp = Mcp.FlowProposeWhat;
                foreach (var w in new[] { "drop", "wifidrop", "router", "bounce", "lag", "calltrouble", "gpumem", "gpuhot", "vpn", "network", "game", "call", "start", "daily 08:00", "weekly mon,fri 17:00", "every 60", "app NAME", "history KIND", "idle 20", "disk 10" })
                {
                    if (Flows.Trig.Parse(w.Replace("NAME", "teams").Replace("KIND", "inet")) == null) bad.Add("'" + w + "' isn't a trigger any more");
                    if (!fp.Contains(w)) bad.Add("flow_propose doesn't tell the trigger " + w);
                }
                foreach (var r in Flows.Ready) { if (!fp.Contains(r[0])) bad.Add("flow_propose doesn't name the ready-made " + r[0]); if (Flows.Trig.Parse(r[1]) == null) bad.Add(r[0] + "'s when doesn't parse"); }
                string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-mcpflow-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Flows.Testing = true; Flows.DirOverride = System.IO.Path.Combine(tmp, "flows"); Flows.OutOverride = System.IO.Path.Combine(tmp, "out"); Flows.ResetForTest();
                    var p = Flows.Answer("flow_propose", new Dictionary<string, object> { { "ready", "lag-spike" } }, "Claude");
                    Flows.Meta pm; string pw; string body = Flows.Read("lag-spike", out pm, out pw);
                    if (!p.Item1 || body == null || pm.On || pm.By != "Claude" || pm.When != "lag" || !body.Contains("lag")) bad.Add("ready=lag-spike: " + p.Item2);
                    var p2 = Flows.Answer("flow_propose", new Dictionary<string, object> { { "ready", "lag-spike" } }, "Claude");
                    if (!p2.Item1 || !p2.Item2.Contains("lag-spike-2")) bad.Add("a second copy took the first one's name: " + p2.Item2);
                    var p3 = Flows.Answer("flow_propose", new Dictionary<string, object> { { "ready", "morning-health" }, { "name", "early" }, { "when", "daily 06:30" } }, "Claude");
                    Flows.Meta em; string ew; if (!p3.Item1 || Flows.Read("early", out em, out ew) == null || em.When != "daily 06:30" || em.On) bad.Add("ready with a name and a when: " + p3.Item2);
                    if (Flows.Answer("flow_propose", new Dictionary<string, object> { { "ready", "no-such-flow" } }, "Claude").Item1) bad.Add("an unknown ready-made flow was saved");
                }
                finally { Flows.Testing = false; Flows.DirOverride = null; Flows.OutOverride = null; Flows.ResetForTest(); try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("QA 21 Dec round 2: history delete, packing recovery, median, compare windows, hourly roll-up, calculator units", () =>
            {
                var bad = new List<string>(); string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-qa2-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                string hist = System.IO.Path.Combine(tmp, "history"), led = System.IO.Path.Combine(tmp, "ledger"); System.IO.Directory.CreateDirectory(hist); System.IO.Directory.CreateDirectory(led);
                bool keepTesting = Ledger.Testing;
                try
                {
                    History.DirOverride = hist; Ledger.DirOverride = led;
                    Func<int, string> line = h => (h < 10 ? "0" : "") + h + ":00:00,0,5,40,1,2,20,0,1,,,0,,3,1";
                    var day = DateTime.Today.AddDays(-3); string csv = System.IO.Path.Combine(hist, day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".csv");
                    // BUG-13: a pack, then a pack cut off after its .gz was written (the .packing left), then one cut off before it (.packing and a late .csv)
                    System.IO.File.WriteAllText(csv, line(1) + "\r\n" + line(2) + "\r\n"); History.Pack(csv);
                    System.IO.File.WriteAllText(csv, line(3) + "\r\n"); History.Pack(csv);
                    System.IO.File.WriteAllText(csv + ".packing", line(3) + "\r\n");
                    int n1 = History.Load(day).M.Count; if (n1 != 3 || System.IO.File.Exists(csv + ".packing")) bad.Add("a .packing already in the .gz: " + n1 + " rows (3 wanted), packing left " + System.IO.File.Exists(csv + ".packing"));
                    System.IO.File.WriteAllText(csv + ".packing", line(4) + "\r\n"); System.IO.File.WriteAllText(csv, line(5));
                    int n2 = History.Load(day).M.Count; if (n2 != 5 || System.IO.File.Exists(csv + ".packing") || System.IO.File.Exists(csv)) bad.Add("a .packing and a .csv after a cut-off pack: " + n2 + " rows (5 wanted)");
                    // BUG-12: every file tried, the ones left counted
                    foreach (var nm in new[] { "a.csv", "b.csv", "c.csv" }) System.IO.File.WriteAllText(System.IO.Path.Combine(hist, nm), "x");
                    int left;
                    using (new System.IO.FileStream(System.IO.Path.Combine(hist, "a.csv"), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None)) left = History.Clear();
                    int still = System.IO.Directory.GetFiles(hist).Length;
                    if (System.IO.File.Exists(System.IO.Path.Combine(hist, "b.csv")) || System.IO.File.Exists(System.IO.Path.Combine(hist, "c.csv")) || left != still) bad.Add("clear: " + still + " files left, " + left + " counted");
                    History.Clear();
                    // BUG-14: an even count
                    if (Ring.Middle(new[] { 4.0, 1, 3, 2 }) != 2.5) bad.Add("median of 1,2,3,4: " + Ring.Middle(new[] { 4.0, 1, 3, 2 }));
                    // BUG-19: the same day rolled twice is there once; a doubled hour in an old file counts once; the hour's middle is the mean of two
                    var dd = new History.Day(); foreach (var ms in new[] { 10.0, 20 }) { var r = new double[History.Cols]; for (int i = 0; i < r.Length; i++) r[i] = double.NaN; r[0] = 3600 * 9 + ms; r[1] = 0; r[2] = 30; r[3] = 50; r[6] = ms; r[13] = 45; r[14] = 9; dd.M.Add(r); }
                    Hourly.RollDay(day, dd); Hourly.RollDay(day, dd);
                    string hf = System.IO.Path.Combine(led, "hourly-" + day.Year + ".csv");
                    int lines = System.IO.File.ReadAllLines(hf).Length; var hr = Hourly.Read(day, day.AddDays(1));
                    if (lines != 1 || hr.Count != 1) bad.Add("roll-up twice: " + lines + " lines, " + hr.Count + " hours");
                    else if (hr[0].Net != 15 || hr[0].Min != 2) bad.Add("hour line: internet " + hr[0].Net + " (15 wanted), minutes " + hr[0].Min);
                    System.IO.File.AppendAllText(hf, System.IO.File.ReadAllText(hf)); if (Hourly.Read(day, day.AddDays(1)).Count != 1) bad.Add("a doubled hour read twice");
                    // BUG-15..18: windows, units, data sources
                    var now = DateTime.Now; DateTime wf, wt; string ws;
                    if (!Memory.Window("week", now, out wf, out wt, out ws) || wf != now.AddDays(-7) || wt != now) bad.Add("week window: " + ws);
                    if (!Memory.Window("year", now, out wf, out wt, out ws) || wt != now.Date || wf != now.Date.AddDays(-365)) bad.Add("year window: " + ws);
                    var yd = Memory.Period(5, "year", now); double want = 90.0 * 8 / 120;
                    if (yd == null || !yd.Hours || yd.Count != 1 || Math.Abs(yd.Val - want) > 0.01 || yd.Minutes != 2) bad.Add("year download: " + (yd == null ? "null" : yd.Val + " Mb/s, " + yd.Count + " hours, " + yd.Minutes + " minutes"));
                    var yc = Memory.Period(3, "year", now); if (yc == null || yc.Val != 30) bad.Add("year cpu: " + (yc == null ? "null" : yc.Val.ToString()));
                    var norm = Hourly.Normal(DateTime.Today.AddDays(-28), DateTime.Today, h => Memory.HourOf(3, h)); double nu;
                    if (!norm.TryGetValue(Hourly.Slot(day.AddHours(9)), out nu) || nu != 30) bad.Add("usual cpu for the hour: none");
                    // BUG-11: Delete all reaches the ledger folder - hourly lines, GPU minutes, the recorder
                    System.IO.File.WriteAllText(GpuNow.HistFile, "x"); System.IO.Directory.CreateDirectory(System.IO.Path.Combine(led, "rec")); System.IO.File.WriteAllText(System.IO.Path.Combine(led, "rec", "7.csv.gz"), "x");
                    int ll = Ledger.Clear(); if (ll != 0 || System.IO.Directory.GetFiles(led).Length > 0 || System.IO.Directory.GetFiles(System.IO.Path.Combine(led, "rec")).Length > 0) bad.Add("ledger clear left files");
                    // BUG-39: more_waiting only when there is one more
                    Ledger.Testing = true; Ledger.ResetForTest();
                    string ef = System.IO.Path.Combine(led, "events-" + now.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) + ".csv");
                    Func<int, string> ev = i => Ledger.LineE(new Ledger.E { Id = i, T = now.AddMinutes(-10 + i), Lv = 3, Kind = "mark", Text = "qa2 " + i });
                    System.IO.File.WriteAllText(ef, ev(1) + "\r\n" + ev(2) + "\r\n");
                    Func<string> more = () => Memory.Answer("events_since", new Dictionary<string, object> { { "after", 0.0 }, { "limit", 2.0 } }).Item2.Replace(" ", "");
                    if (!more().Contains("\"more_waiting\":false")) bad.Add("2 events, limit 2: said more are waiting");
                    System.IO.File.AppendAllText(ef, ev(3) + "\r\n"); if (!more().Contains("\"more_waiting\":true")) bad.Add("3 events, limit 2: didn't say more wait");
                    // BUG-31: text as given; words still matched in any case
                    var args = new Dictionary<string, object> { { "script", "  echo \"Test $LEVEL\" " }, { "mode", "Wifi" } };
                    if (Memory.Str(args, "script") != "echo \"Test $LEVEL\"" || Memory.Word(args, "mode") != "wifi") bad.Add("Str/Word: " + Memory.Str(args, "script") + " / " + Memory.Word(args, "mode"));
                    // BUG-20: b bits, B bytes, the prefix in any case, Ki binary
                    var units = new Dictionary<string, double> { { "kb", 1e3 }, { "Kb", 1e3 }, { "kB", 8e3 }, { "KB", 8e3 }, { "Mb", 1e6 }, { "mB", 8e6 }, { "KiB", 8192 }, { "Kib", 1024 }, { "kbit", 1e3 }, { "GBytes", 8e9 } };
                    foreach (var u in units) if (Calc.UnitBits(u.Key) != u.Value) bad.Add("unit " + u.Key + " = " + Calc.UnitBits(u.Key) + " bits (" + u.Value + " wanted)");
                    if (!double.IsNaN(Calc.UnitBits("ib")) || !double.IsNaN(Calc.UnitBits("xb"))) bad.Add("a non-unit read as one");
                    if (Calc.Bandwidth("1 Kb", "1 Kbps", "").Any(r => r[0] == "2")) bad.Add("Kb / Kbps refused");
                }
                finally { History.DirOverride = null; Ledger.DirOverride = null; Ledger.ResetForTest(); Ledger.Testing = keepTesting; try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
