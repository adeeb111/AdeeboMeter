// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec: an agent with no screen used every question and the Terminal - what it got wrong is said, what it reads is JSON
    static partial class SelfTest
    {
        static partial void R119TermTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Func<string, Dictionary<string, object>> J = s => Json.ParseWhole(s) as Dictionary<string, object>;
            T("r119 term: a wrong input is said with the right ones, never passed over; numbers as text are numbers", () =>
            {
                var bad = new List<string>(); Func<string, string, object, string> R = (t, k, v) => { var a = new Dictionary<string, object> { { k, v } }; return AgentInput.Read(t, a, new List<string>()); };
                foreach (var x in new[] { new object[] { "incidents", "day", 30.0, "did you mean days" }, new object[] { "incidents", "days", "abc", "must be a number" }, new object[] { "events_since", "severity", "critical", "major" }, new object[] { "what_happened", "time", "yesterday", "did you mean when" }, new object[] { "status", "foo", 1.0, "takes none" }, new object[] { "readiness", "mode", "loud", "compact" }, new object[] { "world_snapshot", "refresh", "maybe", "true or false" }, new object[] { "incident_file", "id", null, "needs id" }, new object[] { "daily_summary", "days", new List<object> { 1.0 }, "a list" } })
                { string e = R((string)x[0], (string)x[1], x[2]); if (!e.Contains((string)x[3]) || !e.Contains("For example")) bad.Add(x[0] + " " + x[1] + ": " + e); }
                var ok = new Dictionary<string, object> { { "days", " 30 " }, { "id", null }, { "state", "OPEN" }, { "seconds", "yes" }, { "limit", 9999.0 } }; var moved = new List<string>(); string w = AgentInput.Read("incidents", ok, moved);
                if (w != "" || !ok["days"].Equals(30.0) || ok.ContainsKey("id") || (string)ok["state"] != "open" || !ok["seconds"].Equals(true) || !ok["limit"].Equals(500.0) || moved.Count != 1) bad.Add("a good question changed: " + w + " " + Json.Write(ok));
                var one = new Dictionary<string, object> { { "id", "dig" }, { "inputs", "example.com|A" } }; if (AgentInput.Read("run_check", one, moved) != "" || !(one["inputs"] is List<object>) || ((List<object>)one["inputs"]).Count != 2) bad.Add("inputs given as one text");
                // every example this gives is itself a good question, and every rule names an input that exists
                foreach (var t in Mcp.Tools)
                {
                    var parts = AgentInput.Example(t[0]).Split(new[] { ' ' }, 2); var a = new Dictionary<string, object>(); if (parts.Length > 1) foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(parts[1], "(\\w+)=(\"[^\"]*\"|\\S+)")) a[m.Groups[1].Value] = m.Groups[2].Value.Trim('"');
                    string e = AgentInput.Read(t[0], a, new List<string>()); if (e != "") bad.Add("the example of " + t[0] + ": " + e);
                }
                foreach (var k in AgentInput.Choices.Keys.Concat(AgentInput.Ranges.Keys.Where(z => z.Contains(".")))) { var p = k.Split('.'); var t = Mcp.Tools.FirstOrDefault(z => z[0] == p[0]); if (t == null || !((Dictionary<string, object>)Mcp.Schema(t)["properties"]).ContainsKey(p[1])) bad.Add("a rule for nothing: " + k); }
                foreach (var k in AgentInput.Paged.Keys) if (!((Dictionary<string, object>)Mcp.Schema(Mcp.Tools.First(z => z[0] == k))["properties"]).ContainsKey("limit")) bad.Add(k + " has no limit");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 term: grep -r doesn't fetch online-only files, and says so", () =>
            {
                string d = Path.Combine(Program.DataDir, "grep-cloud-test"); Directory.CreateDirectory(d); string far = Path.Combine(d, "far.txt"); int ex;
                try
                {
                    File.WriteAllText(Path.Combine(d, "near.txt"), "needle\n"); File.WriteAllText(far, "needle\n"); File.SetAttributes(far, FileAttributes.Offline);   /* the mark cloud apps leave */
                    using (var fv = new FullView(SystemIcons.Application, M))
                    {
                        string o = fv.TestShell("grep -r needle /data/grep-cloud-test", out ex);
                        if (ex != 0 || !o.Contains("near.txt") || o.Contains("far.txt") || !o.Contains("1 file or folder is online only")) throw new InvalidOperationException(ex + " " + o);
                        o = fv.TestShell("grep needle /data/grep-cloud-test/far.txt", out ex); if (ex != 0 || !o.Contains("needle")) throw new InvalidOperationException("a file you name isn't read: " + ex + " " + o);
                    }
                }
                finally { if (File.Exists(far)) File.SetAttributes(far, FileAttributes.Normal); Directory.Delete(d, true); }
            });
            T("r119 kept answers: a page never waits on a save, and the file reads back the same", () =>
            {
                string file = Path.Combine(Path.GetTempPath(), "am-kept-save.json"); var rnd = new Random(7); var ids = Enumerable.Range(0, 8).Select(i => PageKeep.Prefix + "savetest" + i).ToList(); var want = new Dictionary<string, string>();
                try
                {
                    foreach (var id in ids) { var t = new StringBuilder(); while (t.Length < 300000) t.Append(rnd.Next()).Append(" \"\\\u00e9\n"); want[id] = t.ToString(); ToolMemory.Put(id, null, new List<string[]> { new[] { "3", "kept page", want[id], "", "i" } }); }
                    Exception bad = null; var w = new System.Threading.Thread(() => { try { ToolMemory.SaveForTest(file); } catch (Exception e) { bad = e; } }); double worst = 0; int asked = 0; w.Start();
                    do { var sw = System.Diagnostics.Stopwatch.StartNew(); var r = ToolMemory.Latest(ids[asked % ids.Count], ToolMemory.View); worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds); asked++; if (r == null) throw new InvalidOperationException("a kept page is gone during the save"); System.Threading.Thread.Sleep(1); } while (w.IsAlive);
                    if (bad != null) throw bad; if (worst >= 50) throw new InvalidOperationException("a page waited " + worst.ToString("0") + " ms on a save");
                    var got = ToolMemory.AllForTest(file); foreach (var id in ids) { ToolMemory.Res r; if (!got.TryGetValue(id, out r) || r.Rows.Count != 1 || r.Rows[0].Length != 5 || r.Rows[0][2] != want[id]) throw new InvalidOperationException(id + " reads back differently"); if (ToolMemory.Level(r) != 3) throw new InvalidOperationException(id + " judged"); }
                    sb.AppendLine("      8 pages of 300 KB saved; the slowest of " + asked + " asks took " + worst.ToString("0.0") + " ms");
                }
                finally { ToolMemory.Forget(ids); try { File.Delete(file); } catch (IOException) { } }
            });
            T("r119 kept answers: a file too big to read back is never written; the biggest pages stay out, the small ones are kept", () =>
            {
                string file = Path.Combine(Path.GetTempPath(), "am-kept-big.json"); var ids = Enumerable.Range(0, 12).Select(i => PageKeep.Prefix + "bigtest" + i).ToList(); string small = PageKeep.Prefix + "bigtest-small";
                try
                {
                    foreach (var id in ids) ToolMemory.Put(id, null, new List<string[]> { new[] { "3", "kept page", new string('\u4e2d', 330000 + ids.IndexOf(id)), "", "i" } });   /* 3 bytes each in the file: about 1 MB a page */
                    ToolMemory.Put(small, null, new List<string[]> { new[] { "3", "kept page", "small", "", "i" } });
                    ToolMemory.SaveForTest(file); long len = new FileInfo(file).Length; if (len > 6000000) throw new InvalidOperationException("the file is " + len + " bytes");
                    var got = ToolMemory.AllForTest(file); ToolMemory.Res s; int big = ids.Count(got.ContainsKey);
                    if (!got.TryGetValue(small, out s) || s.Rows[0][2] != "small") throw new InvalidOperationException("the small page was lost");
                    if (big < 3 || big > 6) throw new InvalidOperationException(big + " of the big pages written"); if (ids.Any(id => ToolMemory.Latest(id, ToolMemory.View) == null)) throw new InvalidOperationException("a page left out of the file is gone from memory too");
                }
                finally { ToolMemory.Forget(ids.Concat(new[] { small })); try { File.Delete(file); } catch (IOException) { } }
            });
            T("r119 storage: a drive that goes away during a walk isn't kept as a whole one; a locked folder is only a locked folder", () =>
            {
                var roots = Storage.DataRootsFor; var links = Storage.LinkRootsFor; string root = Storage.Norm(Path.Combine(Path.GetTempPath(), "am-gone-fake")); var bad = new List<string>();
                try
                {
                    Storage.DataRootsFor = new string[0]; Storage.LinkRootsFor = new[] { Path.Combine(root, "none") };
                    foreach (bool gone in new[] { true, false })
                    {
                        Storage.GoneFor = () => gone;
                        Storage.ListFor = (path, folders) =>
                        {
                            string rel = path.Length > root.Length ? path.Substring(root.Length).Trim('\\') : "";
                            if (rel == "") return folders ? new[] { "a", "b", "c" }.Select(n => new Storage.Entry { Name = n, Attr = FileAttributes.Directory }) : new Storage.Entry[0];
                            if (rel == "b") throw new IOException("the device isn't ready"); return folders ? new Storage.Entry[0] : new[] { new Storage.Entry { Name = "f.bin", Attr = FileAttributes.Normal, Length = 100, WriteUtc = DateTime.UtcNow.Ticks } };
                        };
                        var p = new Storage.Progress { AppMax = long.MaxValue }; var s = Storage.Run(root, p, null, TimeSpan.Zero, null);
                        if (gone ? !s.Partial || !p.Stop || s.Files != 1 : s.Partial || p.Stop || s.Files != 2 || s.BlockedCount != 1) bad.Add((gone ? "gone" : "locked") + ": partial " + s.Partial + ", stop " + p.Stop + ", files " + s.Files + ", locked " + s.BlockedCount);
                    }
                }
                finally { Storage.GoneFor = null; Storage.ListFor = null; Storage.DataRootsFor = roots; Storage.LinkRootsFor = links; }
                string[] bt = { OverTime.BtSays(true, true), OverTime.BtSays(false, true), OverTime.BtSays(null, true), OverTime.BtSays(null, false) }; if (bt.Distinct().Count() != 4 || bt[0] != "connected now" || bt[1] != "paired, not connected") bad.Add("Bluetooth: " + string.Join(" / ", bt));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 access: every button and switch of our own drawing can be pressed by a screen reader", () =>
            {
                using (var f = new System.Windows.Forms.Form())
                {
                    var h = f.Handle; var bad = new List<string>(); int seen = 0;
                    var kinds = typeof(FullView).Assembly.GetTypes().Where(t => t.Namespace == "AdeeboMeter" && t.BaseType == typeof(System.Windows.Forms.Control) && t.GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly) != null).ToList();
                    Func<Type, System.Windows.Forms.Control> make = t => { var c = t.GetConstructors().OrderBy(x => x.GetParameters().Length).First(); return (System.Windows.Forms.Control)c.Invoke(c.GetParameters().Select(x => x.HasDefaultValue ? x.DefaultValue : x.ParameterType == typeof(string) ? "x" : x.ParameterType.IsValueType ? Activator.CreateInstance(x.ParameterType) : null).ToArray()); };
                    foreach (var t in kinds.Where(z => z.Name.EndsWith("Button", StringComparison.Ordinal) || z.Name.EndsWith("Pill", StringComparison.Ordinal) || z.Name == "SlideSwitch"))
                    {
                        System.Windows.Forms.Control c; try { c = make(t); } catch (System.Reflection.TargetInvocationException e) { bad.Add(t.Name + " can't be made: " + e.InnerException.Message); continue; }
                        using (c) { int n = 0; c.Click += delegate { n++; }; f.Controls.Add(c); var ch = c.Handle; c.AccessibilityObject.DoDefaultAction(); System.Windows.Forms.Application.DoEvents(); if (n != 1 || string.IsNullOrEmpty(c.AccessibilityObject.DefaultAction)) bad.Add(t.Name + " pressed " + n); else seen++; f.Controls.Remove(c); }
                    }
                    using (var th = new ThemeSwitch()) if (string.IsNullOrEmpty(th.AccessibilityObject.DefaultAction) || !(th.AccessibilityObject is PressAccess)) bad.Add("ThemeSwitch");
                    if (seen < 7) bad.Add("only " + seen + " kinds"); if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
                }
            });
            T("r119 term: a message cut off halfway is an error, a long list can be continued, not measured is null", () =>
            {
                var bad = new List<string>(); int asked = 0; Func<string, Dictionary<string, object>, Tuple<bool, string>> fake = (t, a) => { asked++; return Tuple.Create(true, "x"); };
                foreach (var cut in new[] { "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"status", "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"status\",\"arguments\":{", "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"status\"}" }) if (!Mcp.Handle(cut, fake).Contains("-32700") || asked > 0) bad.Add("half a message was run: " + cut);
                if (!Json.Closed("{\"a\":\"}\\\"{\"}") || Json.Closed("{\"a\":1}}") || Json.Closed(null)) bad.Add("closed");
                string l = "{\"hours\":2,\"events\":[" + string.Join(",", Enumerable.Range(1, 7).Select(i => "{\"n\":" + i + "}")) + "],\"trust\":{\"source\":\"x\"}}"; var seen = 0; object next = 0.0; int turns = 0;
                while (next != null && turns++ < 9) { var d = J(AgentInput.Finish("recent_events", new Dictionary<string, object> { { "limit", 3.0 }, { "skip", next } }, new List<string>(), l)); seen += ((List<object>)d["events"]).Count; next = d["next_skip"]; if (!d["listed_of"].Equals(7.0) || d.Keys.Last() != "trust") bad.Add("a page"); }
                if (seen != 7 || turns != 3) bad.Add("pages: " + seen + " in " + turns);
                string day = AgentInput.Finish("history_day", new Dictionary<string, object> { { "limit", 2.0 } }, new List<string>(), l); if (!day.Contains("{\"n\":6},{\"n\":7}")) bad.Add("a day's limit isn't its newest");
                { var c = J(AgentInput.Finish("coverage", new Dictionary<string, object>(), new List<string> { "hours: 0 is outside" }, "{\"a\":1,\"gaps\":[]}")); var ad = c.ContainsKey("adjusted") ? c["adjusted"] as List<object> : null; if (ad == null || ad.Count != 1 || !ad[0].Equals("hours: 0 is outside")) bad.Add("adjusted isn't said"); if (!c.ContainsKey("coverage_pct") || c["coverage_pct"] != null || !(c["gaps"] is List<object>)) bad.Add("a promised field is missing, or one that was there was changed"); }   /* 22 Dec: every field the tool list names is there, null when not known */
                if (AgentInput.Unmeasured("{\"cpu_pct\":\"\",\"last_time\":\"\",\"before\":\"\",\"title\":\"\"}") != "{\"cpu_pct\":null,\"last_time\":\"\",\"before\":null,\"title\":\"\"}") bad.Add("not measured");
                foreach (var x in new[] { Tuple.Create(1, "Not allowed: AdeeboMeter's Settings"), Tuple.Create(1, "The user didn't allow it (no answer)."), Tuple.Create(1, Mcp.NoAnswer(true)), Tuple.Create(3, Mcp.NoAnswer(false)), Tuple.Create(3, "AdeeboMeter is busy answering other questions - try again in a moment."), Tuple.Create(3, "Resource limit: 30 questions a minute - wait a moment."), Tuple.Create(3, "The check took too long and was stopped."), Tuple.Create(1, "This flow was proposed by an assistant and waits for the person to turn it on."), Tuple.Create(2, "The check dig needs inputs: Name"), Tuple.Create(2, "No incident with id 9 in the kept year."), Tuple.Create(2, "incidents has no input \"day\"") }) if (AgentInput.Exit(false, x.Item2) != x.Item1) bad.Add("exit code of: " + x.Item2);
                if ((string)AgentDoor.Activity(null)["advice"] == "good_time_for_heavy_work") bad.Add("a go-ahead without a processor reading");
                if (Decide.Fill("It was {a}. Then", new Dictionary<string, string> { { "a", "this PC." } }) != "It was this PC. Then") bad.Add("two full stops");
                if (Flows.Found(new Flows.Rec()) != "nothing to run" || Flows.Found(new Flows.Rec { Steps = { new Flows.Step { State = 0 } } }) != "all fine") bad.Add("an empty flow says all fine");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 term: in the Terminal --json is JSON alone, a finding ends 1 with its $LEVEL, a wrong word ends 2", () =>
            {
                var bad = new List<string>(); FullView fv = null;
                try
                {
                    fv = new FullView(SystemIcons.Application, M); var h = fv.Handle; int ex;
                    foreach (var q in new[] { "status --json", "am status", "am coverage hours=2", "am recent_events limit=2", "evidence --json", "tools dns --json", "checkup list --json", "diagnose list --json", "calc 2+2 --json" })
                    {
                        if (q.StartsWith("calc", StringComparison.Ordinal) && fv.TestShell("tools calc", out ex).IndexOf("  calc ", StringComparison.Ordinal) < 0) continue;
                        string o = fv.TestShell(q, out ex).Trim(); var v = Json.Closed(o) ? Json.ParseWhole(o) : null; if (ex > 1 || v == null || o.IndexOf('\n') >= 0) bad.Add(q + " -> " + ex + " " + (o.Length > 120 ? o.Substring(0, 120) : o));
                    }
                    foreach (var q in new[] { "whatswrong foo", "diagnose foo", "checkup foo", "am incidents day=3", "am incidents days=abc", "am foo", "am diagnose family=pc" }) { fv.TestShell(q, out ex); if (ex != 2) bad.Add(q + " ended " + ex); }
                    if (fv.ShLevel(2, "x", "y") != 1 || fv.TestShell("echo $LEVEL", out ex).Trim() != "2" || fv.ShLevel(1, "x", "y") != 1 || fv.ShLevel(0, "x", "y") != 0 || fv.ShLevel(3, "x", "y") != 3) bad.Add("how a diagnosis ends");
                    // five from another tester, 22 Dec
                    string ta = fv.TestTypeAhead(new[] { "echo one-$((1+1))", "echo two-$((2+2))" }, false); int p1 = ta.IndexOf("\none-2\n", StringComparison.Ordinal), p2 = ta.IndexOf("\ntwo-4\n", StringComparison.Ordinal); if (p1 < 0 || p2 < p1) bad.Add("lines typed ahead: " + ta);
                    ta = fv.TestTypeAhead(new[] { "echo three-$((3+3))" }, true); if (ta.Contains("three-6") || !ta.Contains("not run: echo three")) bad.Add("a line typed ahead ran after Ctrl+C");
                    foreach (var d in new[] { "31 feb", "31 sep", "31 june", "feb 30", "June 31st" }) { fv.TestShell("date -d \"" + d + "\"", out ex); if (ex == 0) bad.Add("date took " + d); }
                    foreach (var d in new[] { "28 feb 2026=2026-02-28", "14 Nov 2025 18:40=2025-11-14", "2026-02-03=2026-02-03", "Feb 3 2026=2026-02-03", "3 Feb 2026 10:00=2026-02-03" }) { var q = d.Split('='); if (fv.TestShell("date -d \"" + q[0] + "\" +%F", out ex).Trim() != q[1]) bad.Add("date refused or changed " + d); }
                    DateTime dt; if (Picks.ParseWhen("31 feb", out dt)) bad.Add("a check took 31 feb");
                    var sw = System.Diagnostics.Stopwatch.StartNew(); if (fv.TestShell("while true; do echo lol; done | head -2", out ex) != "lol\nlol\n" || ex != 0 || sw.ElapsedMilliseconds > 5000) bad.Add("a pipe into head ran on: " + sw.ElapsedMilliseconds + " ms");
                    if (fv.TestShell("seq 1 30 | head -n 3 | wc -l", out ex).Trim() != "3" || fv.TestShell("seq 1 30 | head", out ex).Trim().Split('\n').Length != 10 || fv.TestShell("seq 1 30 | head -n -28", out ex).Trim() != "1\n2" || fv.TestShell("(echo a; echo b >/dev/null; echo c) | head -5 | wc -l", out ex).Trim() != "2") bad.Add("head counts");
                    if (System.Text.RegularExpressions.Regex.IsMatch(fv.TestShell("uptime", out ex), "load average: 0\\.00, 0\\.00, 0\\.00")) bad.Add("uptime says 0.00 before it measured");
                    string con = fv.TestShell("mkdir /data/con 2>&1", out ex); if (ex == 0 || !con.Contains("Windows keeps the name con") || con.Contains("inside /data")) bad.Add("a device's name: " + con);
                    fv.TestShell("hwinfo foo", out ex); if (ex != 2) bad.Add("hwinfo took a part it doesn't have");
                    string help = fv.TestShell("help", out ex); if (!help.Contains("am help")) bad.Add("help doesn't name am"); if (!fv.TestShell("man am", out ex).Contains("what_happened") || !fv.TestShell("man grep", out ex).Contains("grep -i") || !fv.TestShell("man incidents", out ex).Contains("am incidents")) bad.Add("man of a command or a question");
                }
                finally { if (fv != null) fv.Dispose(); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 term: an answer keeps its time limit on a busy PC, names what is missing and leaves nothing running", () =>
            {
                var bad = new List<string>(); var sw = System.Diagnostics.Stopwatch.StartNew(); int n = 0;
                if (Within.Run(3, "test steps", (stop, step) => { while (true) { step(); System.Threading.Interlocked.Increment(ref n); System.Threading.Thread.Sleep(20); } }) || sw.Elapsed.TotalSeconds > 4) bad.Add("steps ran on: " + sw.ElapsedMilliseconds);
                int n1 = n; System.Threading.Thread.Sleep(200); if (n != n1) bad.Add("work went on behind the answer");
                if (!Within.Run(5, "test quick", (stop, step) => step())) bad.Add("quick work was cut"); try { Within.Run(5, "test throws", (stop, step) => { throw new ArgumentException("why"); }); bad.Add("an error was lost"); } catch (InvalidOperationException e) { if (e.Message != "why") bad.Add("the error's words"); }
                sw.Restart(); var rows = PcReport.Run(M, new Toolkit.Run { Deadline = DateTime.UtcNow }); if (sw.Elapsed.TotalSeconds > 5 || rows.Any(r => r[0] == "0" && r[1] == "Verdict") || !rows.Any(r => r.Length > 4 && r[4] == "u")) bad.Add("a PC report without time: " + sw.ElapsedMilliseconds + " ms, " + rows.Count + " rows");
                sw.Restart(); var g = new GuideRun(); if (Investigate.Run("whats", M, g, 2) || g.Lv != 3 || g.NotEst.Count == 0 || sw.Elapsed.TotalSeconds > 5) bad.Add("a guided check without time: " + g.Lv + " " + g.Finding + " " + sw.ElapsedMilliseconds);
                var def = new Checkups.Def { Id = "termtest", Title = "Test" }; foreach (var id in new[] { "ta", "tb", "tc" }) def.Steps.Add(new Checkups.Step { Kind = "tool", Id = id, Area = "Network" });
                sw.Restart(); var v = Checkups.Run(def, M, "", (id, x, run) => { while (!run.Expired) System.Threading.Thread.Sleep(20); return new List<string[]> { new[] { "0", "part", "read", "", "m" } }; }, t => t, null, null, 16);
                var d = Dx.ToDict(v, 16); if (sw.Elapsed.TotalSeconds > 16 || !v.Stopped || v.NotRun.Count == 0 || !d.ContainsKey("to_get_the_rest") || !((List<object>)d["not_measured"]).Contains("tc") || v.Lv == 0) bad.Add("a checkup without time: " + sw.ElapsedMilliseconds + " ms, left out " + string.Join(",", v.NotRun) + ", level " + v.Lv);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 term: a pipe's writer stops when any reader is done, and counts stay right; ip -j is JSON", () =>
            {
                var bad = new List<string>(); FullView fv = null;
                try
                {
                    fv = new FullView(SystemIcons.Application, M); var h = fv.Handle; int ex;
                    foreach (var q in new[] { "grep -m1 lol=lol", "grep -m 2 -n o | cat=1:lol|2:lol", "sed 2q=lol|lol", "awk '{print NR; if (NR == 3) exit}'=1|2|3", "cat | tr a-z A-Z | head -2=LOL|LOL", "grep l | sed 1q=lol", "grep -q lol=", "head -c 5=lol|l", "sed 2z 2>/dev/null=" })
                    { int eq = q.LastIndexOf('='); if (q.Contains("NR ==")) eq = q.IndexOf("'=", StringComparison.Ordinal) + 1; var sw = System.Diagnostics.Stopwatch.StartNew(); string o = fv.TestShell("while true; do echo lol; done | " + q.Substring(0, eq), out ex).Trim().Replace("\n", "|"); if (o != q.Substring(eq + 1) || sw.ElapsedMilliseconds > 5000) bad.Add(q + " -> " + o + " in " + sw.ElapsedMilliseconds + " ms"); }
                    foreach (var q in new[] { "seq 1 100 | grep -c 1=20", "seq 1 10 | sed 3q | wc -l=3", "seq 1 5 | sed -n '$p'=5", "seq 1 100 | grep 9 | sed -n '$p'=99", "seq 1 100 | awk '{s+=$1} END {print s}'=5050", "seq 1 50 | grep -v 7 | wc -l=45", "seq 1 9 | sed '/4/Q' | tail -n 1=3", "seq 1 40 | tr 1 x | sort | head -1=2" })
                    { int eq = q.LastIndexOf('='); string o = fv.TestShell(q.Substring(0, eq), out ex).Trim(); if (o != q.Substring(eq + 1)) bad.Add(q + " -> " + o); }
                    fv.TestShell("seq 1 9 | sed 2q5", out ex); if (ex != 5) bad.Add("sed q5 ended " + ex);
                    var a = Json.ParseWhole(fv.TestShell("ip -j a", out ex)) as List<object>; if (ex != 0 || a == null || a.Count == 0 || !((Dictionary<string, object>)a[0]).ContainsKey("addr_info")) bad.Add("ip -j a"); var rt = Json.ParseWhole(fv.TestShell("ip -j route", out ex)) as List<object>; if (rt == null || rt.Count == 0) bad.Add("ip -j route");
                    if (fv.TestShell("ip -4 a", out ex).Contains("inet6")) bad.Add("ip -4"); fv.TestShell("ip -br a", out ex); if (ex != 2) bad.Add("ip -br was passed over");
                    using (var tv = new TermView(new Font("Consolas", 10f))) { bool before = tv.TitleShown; tv.Flash("a notice"); if (!before || tv.TitleShown) bad.Add("the title is drawn under the notice"); }
                }
                finally { if (fv != null) fv.Dispose(); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 term: can I start: an overloaded PC is said with every kind of work, and never high without readings", () =>
            {
                var bad = new List<string>();
                foreach (var w in new[] { "coding_agent", "local_model", "build", "tests", "download", "heavy" })
                {
                    Func<double, double, Dictionary<string, object>> f = (cpu, ram) => AgentDoor.Decide(w, 2, 1, new AgentDoor.In { Cpu = cpu, RamFree = ram, RamTotal = 32, VramFree = 12, Disk = 200, Net = 20, Loss = 0, Cores = 8, CpuSamples = 10 });
                    var full = f(100, 16); if ((string)full["caveat"] == "" || !true.Equals(full["pc_overloaded"]) || (string)full["confidence"] == "high" || (string)full["verdict"] == "ready" && !((string)((List<object>)full["why"])[0]).Contains("overloaded")) bad.Add(w + " at 100%: " + Json.Write(full));
                    if ((string)f(20, 1)["caveat"] == "") bad.Add(w + " with 1 GB free"); var ok = f(20, 16); if ((string)ok["verdict"] != "ready" || (string)ok["caveat"] != "" || (string)ok["confidence"] != "high") bad.Add(w + " on a free PC: " + Json.Write(ok));
                    var none = f(double.NaN, 16); if ((string)none["caveat"] == "" || (string)none["confidence"] == "high" || none["pc_overloaded"] != null) bad.Add(w + " with no reading: " + Json.Write(none));
                }
                var r = new Flows.Rec { Output = "text" }; r.Steps.Add(new Flows.Step { State = 4 }); if (Flows.Found(r) != "nothing to run") bad.Add("only skipped steps: " + Flows.Found(r)); r.Steps.Add(new Flows.Step { State = 0 }); if (Flows.Found(r) != "all fine") bad.Add("one ran: " + Flows.Found(r));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
