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
            // Ask pilot: the page rides in the exe (an installed copy has no ask folder) and unpacks whole, once per build
            T("ask: off until turned on - off, Ctrl+K finds pages, settings and checks and offers to turn it on; on, it is asked in Ask; the setting is kept", () =>
            {
                var bad = new List<string>(); bool was = Cfg.AskOn;
                var fv = new FullView(null, M); fv.WindowState = System.Windows.Forms.FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); System.Windows.Forms.Application.DoEvents();
                try
                {
                    if (!Cfg.Known.Contains("ask")) bad.Add("ask is not a known setting");
                    Cfg.Read("ask", "0"); if (Cfg.AskOn) bad.Add("ask=0 left it on");
                    if (!Cfg.Lines().Contains("ask=0")) bad.Add("off is not saved as ask=0");
                    var off = fv.AskRows("my internet is really slow today");
                    if (off == null || off.Count == 0 || off.Any(r => r.Title == L.T("Ask about this"))) bad.Add("off: the search still sends the problem to Ask"); if (off != null && off.Any(r => r.Answer != null)) bad.Add("off: the search still answers"); if (off == null || off.Count(r => r.Title == L.T("Turn on Ask (pilot)")) != 1 || off[0].Title == L.T("Turn on Ask (pilot)")) bad.Add("off: turning Ask on isn't offered, or comes before the checks"); Cfg.Read("ask", ""); if (Cfg.AskOn) bad.Add("on without being asked for");
                    Cfg.Read("ask", "1"); if (!Cfg.AskOn) bad.Add("ask=1 left it off");
                    var on = fv.AskRows("my internet is really slow today");
                    if (on == null || on.Count != 1 || on[0].Title != L.T("Ask about this")) bad.Add("on: the search doesn't offer Ask");
                }
                finally { Cfg.AskOn = was; fv.Close(); fv.Dispose(); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("ask: the page beside the program is this version's, whole - a changed one is never opened, and an install takes it along", () =>
            {
                var l = AskFiles.Listed(); string from = System.IO.Path.Combine(Program.Dir, AskFiles.Dir);
                foreach (var f in new[] { "index.html", "app.js", "adeeboask.js", "adeeboask.css", "mindbot.css", "questions.txt", "mindbot/index.js", "mindbot/package.json" }) if (!l.Any(z => z.Key == f)) throw new InvalidOperationException("the list lacks " + f);
                if (l.Any(z => z.Key.EndsWith(".d.ts", StringComparison.Ordinal))) throw new InvalidOperationException("type files are listed");
                if (!AskFiles.Whole(from)) throw new InvalidOperationException("the ask folder isn't beside this program, or isn't this version's");
                string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-ask-" + Guid.NewGuid().ToString("N")), a = System.IO.Path.Combine(tmp, "a"), b = System.IO.Path.Combine(tmp, "b");
                try
                {
                    if (!AskFiles.Copy(from, a) || !AskFiles.Whole(a) || System.IO.Directory.GetFiles(a, "*", System.IO.SearchOption.AllDirectories).Length != l.Count) throw new InvalidOperationException("the copy isn't whole");
                    System.IO.File.AppendAllText(System.IO.Path.Combine(a, "index.html"), " "); if (AskFiles.Whole(a) || AskFiles.Copy(a, b) || System.IO.Directory.Exists(b)) throw new InvalidOperationException("a changed page was taken");
                    if (!AskFiles.Copy(from, a) || !AskFiles.Whole(a)) throw new InvalidOperationException("a changed page wasn't replaced");
                    if (System.IO.Directory.Exists(a + ".old") || System.IO.Directory.Exists(a + ".part")) throw new InvalidOperationException("the copy left its working folders behind");
                    string ro = System.IO.Path.Combine(a, "index.html"); System.IO.File.SetAttributes(ro, System.IO.FileAttributes.ReadOnly);
                    try { if (!AskFiles.Copy(a, b) || (System.IO.File.GetAttributes(System.IO.Path.Combine(b, "index.html")) & System.IO.FileAttributes.ReadOnly) != 0) throw new InvalidOperationException("a read-only source gave a copy that can't be removed"); }
                    finally { System.IO.File.SetAttributes(ro, System.IO.FileAttributes.Normal); }
                    if (AskFiles.Beside(System.IO.Path.Combine(Program.Dir, "AdeeboMeter.exe")) != from) throw new InvalidOperationException("the folder beside the program isn't found");
                }
                finally { if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true); }
            });
            T("ask: a copy of what MindBot kept is made once before its update, and goes when something is forgotten", () =>
            {
                string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-askm-" + Guid.NewGuid().ToString("N")), data = System.IO.Path.Combine(tmp, "ask-webview"), page = System.IO.Path.Combine(tmp, "page"), keep = data + "-before-update", db = System.IO.Path.Combine(data, "EBWebView", "Default", "IndexedDB", "x"); var bad = new List<string>();
                try
                {
                    System.IO.Directory.CreateDirectory(page); System.IO.Directory.CreateDirectory(db); string pin = System.IO.Path.Combine(page, "MINDBOT-PIN.txt"), was = System.IO.Path.Combine(keep, "x", "1.log");
                    System.IO.File.WriteAllText(System.IO.Path.Combine(db, "1.log"), "first"); System.IO.File.WriteAllText(System.IO.Path.Combine(db, "LOCK"), ""); System.IO.File.WriteAllText(pin, "commit aaa\nmore\n");
                    AskFiles.KeepMemory(data, page); if (!System.IO.File.Exists(was) || System.IO.File.ReadAllText(was) != "first") bad.Add("no copy before the update");
                    System.IO.File.WriteAllText(System.IO.Path.Combine(db, "1.log"), "second"); AskFiles.KeepMemory(data, page); if (System.IO.File.ReadAllText(was) != "first") bad.Add("copied again with the same MindBot");
                    System.IO.File.WriteAllText(pin, "commit bbb\n"); AskFiles.KeepMemory(data, page); if (System.IO.File.ReadAllText(was) != "second") bad.Add("the next update made no copy of its own");
                    AskFiles.DropKept(data); if (System.IO.Directory.Exists(keep)) bad.Add("what was forgotten lives on in the copy"); if (!System.IO.File.Exists(System.IO.Path.Combine(db, "1.log"))) bad.Add("what MindBot keeps went with the copy");
                    AskFiles.KeepMemory(data, page); if (System.IO.Directory.Exists(keep)) bad.Add("the copy came back"); if (AskFiles.Plain("not asked 12 <b>") != "not asked  b") bad.Add("log word: " + AskFiles.Plain("not asked 12 <b>"));
                }
                finally { if (System.IO.Directory.Exists(tmp)) System.IO.Directory.Delete(tmp, true); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // Ask: "what is my ip" and the like, read from the live sampler; the public address is never looked up from the chat
            T("ask: my ip, router, dns, link and Wi-Fi read from the live numbers", () =>
            {
                Func<string, string> ask = q => string.Join(" | ", AskWindow.NetFacts(q, "192.168.1.23", "192.168.1.1", "1.1.1.1", "Wi-Fi", "Intel Wi-Fi", "Home", 72, 866, "866 Mb/s").ToArray());
                string a;
                if (!(a = ask("what is my ip")).Contains("192.168.1.23") || a.Contains("192.168.1.1.")) throw new InvalidOperationException("my ip: " + a);
                if (!(a = ask("what's my router's ip")).Contains("192.168.1.1") || a.Contains("192.168.1.23")) throw new InvalidOperationException("router ip: " + a);
                if (!(a = ask("which dns server am i using")).Contains("1.1.1.1")) throw new InvalidOperationException("dns: " + a);
                if (!(a = ask("whats my wifi link speed")).Contains("866 Mb/s")) throw new InvalidOperationException("link: " + a);
                if (!(a = ask("how strong is my wifi signal")).Contains("72%")) throw new InvalidOperationException("signal: " + a);
                if (!(a = ask("what is my public ip")).Contains("isn't looked up") || a.Contains("192.168.1.23")) throw new InvalidOperationException("public ip: " + a);
                if (ask("my internet is slow") != "" || ask("what is latency") != "") throw new InvalidOperationException("answered a question that isn't about its numbers");
                a = string.Join(" | ", AskWindow.NetFacts("how strong is my wifi signal", "10.0.0.5", "10.0.0.1", "", "LAN", "Realtek", "", -1, -1, "1 Gb/s").ToArray());
                if (!a.Contains("not Wi-Fi")) throw new InvalidOperationException("signal on a cable: " + a);
            });
            // 21 Dec (Adeeb: "he should be able to create the flows ... and help how to connect claude, gpt or other llms")
            T("ask: flows, the new pages and connecting an assistant - understood, answered, only real commands", () =>
            {
                var bad = new List<string>();
                var want = new[] { new[] { "how do i create a flow", "flow_make" }, new[] { "make a flow", "flow_make" }, new[] { "list my flows", "flow_list" }, new[] { "run my morning flow", "flow_run" },
                    new[] { "what did my flows find", "flow_results" }, new[] { "how busy is my gpu", "feat_gpu" }, new[] { "what hardware do i have", "feat_hw" }, new[] { "why is my ai model slow", "feat_aiwhy" },
                    new[] { "is my pc secure", "feat_sec" }, new[] { "show me the app passport", "feat_apps" }, new[] { "what are my ai agents doing", "feat_ai" }, new[] { "connect claude", "connect" },
                    new[] { "how do i use this with chatgpt", "connect" }, new[] { "can codex use adeebometer", "connect" }, new[] { "set up mcp for cursor", "connect" } };
                foreach (var w in want) { var g = Ask.Topic(w[0]); if (g == null || g.Intent != w[1]) { var u = Ask.Understand(w[0]); bad.Add("\"" + w[0] + "\" -> " + (g == null ? "none (" + u.Intent + " " + u.Score.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")" : g.Intent)); } }
                foreach (var q in new[] { "my game is lagging", "why is my internet slow", "my wifi keeps dropping", "my pc is slow", "my disk is full", "zoom is choppy" })
                    if (Ask.Topic(q) != null) bad.Add("a problem taken as an app question: " + q);
                if (Ask.Problems().Any(p => Ask.IsTopic(p.Key))) bad.Add("an app question sent to MindBot as a problem");
                /* connecting: only what AdeeboMeter supports - the exe with --mcp, and the setup Settings copies */
                string exe = @"C:\Apps\AdeeboMeter.exe";
                foreach (var q in new[] { "connect claude", "use with chatgpt", "connect codex", "connect cursor", "other ai", "mcp" })
                {
                    string c = AskTopics.Connect(q, exe, 2);
                    if (!c.Contains(Mcp.SetupJson(exe)) || !c.Contains("--mcp") || !c.Contains("Look and run checks now")) bad.Add(q + ": no setup, --mcp or level");
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(c, @"(?<![\w-])--[a-z][\w-]*")) if (m.Value != "--mcp") bad.Add(q + ": a flag AdeeboMeter doesn't have: " + m.Value);
                    foreach (var made in new[] { "claude mcp add", "codex mcp", "npx ", "pip install", "localhost", "http://", "https://", "uvx" }) if (c.IndexOf(made, StringComparison.OrdinalIgnoreCase) >= 0) bad.Add(q + ": names a command AdeeboMeter doesn't give: " + made);
                }
                if (!AskTopics.Connect("use with chatgpt", exe, 0).Contains("can't start a program on your PC")) bad.Add("ChatGPT isn't told plainly");
                if (!Mcp.SetupJson(exe).Contains("\"args\": [\"--mcp\"]")) bad.Add("the setup isn't the exe with --mcp");
                /* every chip is a call the window knows */
                foreach (var t in new[] { "connect", "feat_gpu", "feat_hw", "feat_aiwhy", "feat_sec", "feat_apps", "feat_ai", "flow_make", "flow_list", "flow_results" })
                {
                    var a = AskTopics.AnswerFor(t, "");
                    if (a == null || !(a["text"] is string) || ((string)a["text"]).Length < 20) { bad.Add(t + ": no answer"); continue; }
                    foreach (Dictionary<string, object> ch in (List<object>)a["chips"])
                    {
                        string call = (string)ch["call"];
                        bool ok = call.StartsWith("open:", StringComparison.Ordinal) ? AskTopics.PageKnown(call.Substring(5)) : call.StartsWith("flow_ready:", StringComparison.Ordinal) ? Flows.Ready.Any(r => r[0] == call.Substring(11)) : call == "copy_mcp_setup" || call == "run_check" || Mcp.Tools.Any(x => x[0] == call);
                        if (!ok) bad.Add(t + ": a chip the window can't run: " + call);
                    }
                }
                var ca = AskTopics.AnswerFor("connect", "connect claude");
                if (!((List<object>)ca["chips"]).Cast<Dictionary<string, object>>().Any(c => (string)c["call"] == "open:settings:ai")) bad.Add("connect: no chip to Settings › AI assistants");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("ask: a why answer offers the flow for next time; setting it up makes it on, and never twice", () =>
            {
                var bad = new List<string>(); int ver0 = Flows.Ver;
                string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-askflow-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Flows.Testing = true; Flows.DirOverride = System.IO.Path.Combine(tmp, "flows"); Flows.OutOverride = System.IO.Path.Combine(tmp, "out"); Flows.ResetForTest();
                    string line;
                    var want = new[] { new[] { "game", "why did my game lag", "lag-spike" }, new[] { "drops", "why does my wifi keep dropping", "why-did-it-drop" }, new[] { "calls", "why was my teams call choppy", "call-trouble" }, new[] { "pc", "my gpu memory is full", "gpu-memory-full" } };
                    foreach (var w in want)
                    {
                        var o = AskTopics.NextOffer(w[0], w[1], out line);
                        if (o == null || (string)o["call"] != "flow_ready:" + w[2] || line == null || !line.Contains(Flows.ReadyTitle(w[2]))) bad.Add(w[0] + ": offers " + (o == null ? "nothing" : (string)o["call"]) + " / " + line);
                    }
                    var lag = AskTopics.NextOffer("game", "why did my game lag", out line);
                    if (lag == null || !((string)lag["label"]).Contains("lags")) bad.Add("the lag chip: " + (lag == null ? "none" : (string)lag["label"]));
                    if (AskTopics.NextOffer("trade", "my broker app is slow", out line) != null) bad.Add("a flow offered where none fits");
                    string made = AskTopics.SetUpReady("lag-spike");
                    var fl = Flows.List();
                    var f = fl.FirstOrDefault(z => z.Name == "lag-spike");
                    if (!made.StartsWith("Done", StringComparison.Ordinal) || f == null || !f.M.On || f.M.By != "" || f.T.Kind != "lag") bad.Add("set up: " + made + " / " + (f == null ? "no flow" : f.M.On + " " + f.M.By + " " + f.T.Kind));
                    if (!made.Contains(AskTopics.FlowsPage + " › Outputs") || !made.Contains("lag spike")) bad.Add("doesn't say when it runs and where the results are: " + made);
                    if (Flows.Ver == ver0) bad.Add("Flows.Ver didn't move - the page wouldn't see it");
                    string again = AskTopics.SetUpReady("lag-spike");
                    if (!again.Contains("already") || Flows.List().Count != 1) bad.Add("a second copy: " + again + " (" + Flows.List().Count + " flows)");
                    if (AskTopics.NextOffer("game", "why did my game lag", out line) != null || line == null || !line.Contains("already set up")) bad.Add("after it's made the why answer still offers it: " + line);
                    if (AskTopics.SetUpReady("nonsense").IndexOf("No ready-made", StringComparison.Ordinal) < 0) bad.Add("an unknown ready-made flow");
                    /* the flow questions over the same store */
                    string lt = (string)AskTopics.AnswerFor("flow_list", "list my flows")["text"];
                    if (!lt.Contains("lag-spike") || !lt.Contains("on,")) bad.Add("list: " + lt);
                    var rr = AskTopics.AnswerFor("flow_run", "run the lag spike flow"); var off = rr.ContainsKey("offer") ? (Dictionary<string, object>)rr["offer"] : null;
                    if (off == null || (string)off["call"] != "flow_run" || ((Dictionary<string, object>)off["args"])["flow"] as string != "lag-spike") bad.Add("run: " + rr["text"]);
                    var mk = AskTopics.AnswerFor("flow_make", "how do i make a flow for lag");
                    string mt = (string)mk["text"];
                    if (!mt.Contains("New flow") || !mt.Contains("On") || !mt.Contains("You already have the Lag spike flow")) bad.Add("how to make one: " + mt);
                    if (((List<object>)mk["chips"]).Cast<Dictionary<string, object>>().Any(c => (string)c["call"] == "flow_ready:lag-spike")) bad.Add("how to make one offers a second Lag spike");
                    if (!((string)AskTopics.AnswerFor("flow_results", "what did my flows find")["text"]).Contains("No runs kept yet")) bad.Add("results with no runs");
                }
                finally { Flows.Testing = false; Flows.DirOverride = null; Flows.OutOverride = null; Flows.ResetForTest(); try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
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
