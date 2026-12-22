// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec: the engine behind AI & Agents (AgentWork, AgentTimeline, AgentLook, AgentPlan) - with made-up processes and times
    static partial class SelfTest
    {
        static partial void R119EngineTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> End = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            var t0 = DateTime.Today.AddHours(12); long bn = t0.AddMinutes(-1).ToFileTime();
            Func<int, int, long, string, string, Agents.Proc> P = (pid, par, born, name, cmd) => new Agents.Proc { Pid = pid, Parent = par, Born = born, Name = name, Cmd = cmd };
            Func<Agents.Proc, double, double, AgentWork.Read> R = (p, cpu, mb) => new AgentWork.Read { P = p, Key = p.Key, Cpu = cpu, MemMb = mb };
            Func<string, Agents.Proc, double, double, Agents.A> A = (status, root, cpu, mb) => new Agents.A { Agent = "Claude Code", Name = "Claude Code", Key = root.Key, Status = status, Cpu = cpu, MemMb = mb, Procs = 1 };
            // one reading: the agent, the processes, the whole list Windows gives
            Action<Agents.A, List<AgentWork.Read>, double, DateTime> Tick = (a, reads, memPct, t) =>
            {
                var nw = new Agents.Now { At = t, MemPct = memPct, RamMb = 16384, CpuAll = 20 }; if (a != null) { nw.List.Add(a); AgentWork.Seen(a, reads, false, false, t); }
                AgentWork.Commit(nw, reads.Select(r => r.P).ToList(), t, null);
            };
            Action<Action<string>> InTest = act =>
            {
                string keep = Ledger.DirOverride, dir = Path.Combine(Path.GetTempPath(), "am-engine-" + Guid.NewGuid().ToString("N").Substring(0, 8)); bool hist = Cfg.History; Directory.CreateDirectory(dir);
                Agents.Testing = true; Days.Testing = true; AgentTimeline.Testing = true; Agents.ResetForTest(); Days.ResetForTest(); AgentWork.ResetForTest(); AgentTimeline.Clear(); AgentWork.MemRead = p => 300;
                try { Cfg.History = true; Ledger.DirOverride = dir; act(dir); }
                finally { AgentWork.ResetForTest(); AgentTimeline.Clear(); Agents.ResetForTest(); Days.ResetForTest(); Agents.Testing = false; Days.Testing = false; AgentTimeline.Testing = false; Ledger.DirOverride = keep; Cfg.History = hist; try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            };
            T("r119 engine: programs by kind, with parents, and nothing read is not 0", () => InTest(dir =>
            {
                var bad = new List<string>(); var root = P(10, 1, bn, "claude.exe", ""); var sh = P(11, 10, bn + 1, "bash.exe", "");
                var l = new List<AgentWork.Read> { R(root, double.NaN, 400), R(sh, double.NaN, 5), R(P(12, 11, bn + 2, "git.exe", ""), double.NaN, 8), R(P(13, 11, bn + 3, "csc.exe", ""), double.NaN, 90), R(P(14, 10, bn + 4, "node.exe", "node C:\\x\\@modelcontextprotocol/server-files secret-word"), double.NaN, 60), R(P(15, 11, bn + 5, "node.exe", "node node_modules/jest/bin/jest.js"), double.NaN, 70), R(P(16, 11, bn + 6, "node.exe", "node app.js"), double.NaN, double.NaN), R(P(17, 11, bn + 7, "python.exe", "x.py"), double.NaN, 40) };
                Tick(A("idle", root, 0, 673), l, 50, t0); var p = AgentWork.Of(root.Key); if (p == null) { bad.Add("no passport"); End(bad); }
                foreach (var kv in new[] { "agent", "terminal", "git", "build", "mcp", "test", "node", "python" }) if (p.Groups.Count(g => g.Kind == kv && g.Procs == 1) != 1) bad.Add("kind " + kv);
                if (p.Cpu.Known || p.Cpu.V == 0 || p.Cpu.Why == "" || p.Groups[0].Cpu.Known) bad.Add("the first look has a processor figure"); if (p.GpuMb.Known || p.GpuPct.Known) bad.Add("an unread graphics card has a figure");
                if (p.Groups.First(g => g.Kind == "node").MemMb.Known) bad.Add("unreadable memory has a figure"); if (p.TokensInToday.Known && !Cfg.AiTokens) bad.Add("tokens with Count tokens off");
                var git = p.Tree.First(c => c.Program == "git"); if (git.ParentKey != sh.Key || git.Depth != 2 || p.Tree[0].ParentKey != "" || p.Started != t0.AddMinutes(-1)) bad.Add("parents: " + git.ParentKey + " " + git.Depth);
                AgentTimeline.Flush(); if (Directory.GetFiles(dir).Any(f => File.ReadAllText(f).Contains("secret-word")) || Json.Write(AgentPassportForTest()).Contains("secret-word")) bad.Add("a command line was kept or shown");
                End(bad);
            }));
            T("r119 engine: active and idle minutes across sleep and a clock set back", () => InTest(dir =>
            {
                var bad = new List<string>(); var root = P(10, 1, bn, "claude.exe", ""); Action<string, DateTime> go = (st, t) => Tick(A(st, root, st == "idle" ? 0 : 20, 400), new List<AgentWork.Read> { R(root, st == "idle" ? 0 : 20, 400) }, 50, t);
                go("working", t0); go("working", t0.AddMinutes(1)); go("working", t0.AddMinutes(2)); go("idle", t0.AddMinutes(3)); go("idle", t0.AddMinutes(4)); var p = AgentWork.Of(root.Key);
                if (Math.Abs(p.ActiveMin.V - 2) > 0.01 || Math.Abs(p.IdleMin.V - 2) > 0.01 || p.IdleSince != t0.AddMinutes(2) || Math.Abs(p.IdleForMin.V - 2) > 0.01) bad.Add("minutes: " + p.ActiveMin.V + " " + p.IdleMin.V + " since " + p.IdleSince);
                go("idle", t0.AddHours(-1)); go("idle", t0.AddMinutes(-59)); p = AgentWork.Of(root.Key); if (Math.Abs(p.IdleMin.V - 3) > 0.01 || p.IdleSince > p.ReadAt || p.Since > p.ReadAt) bad.Add("the clock went back an hour: idle " + p.IdleMin.V + " since " + p.IdleSince);
                go("idle", t0.AddHours(7)); p = AgentWork.Of(root.Key); if (p.IdleMin.V != 0 || p.IdleForMin.V != 0 || p.Since != t0.AddHours(7)) bad.Add("eight hours asleep were counted: " + p.IdleMin.V);
                if (AgentTimeline.WaitingForTest().Count(e => e.Kind == "started") != 1) bad.Add("started was said " + AgentTimeline.WaitingForTest().Count(e => e.Kind == "started") + " times");
                Days.Add("Codex", 4, 0); Days.Work("Codex", 3, 1); var d = Days.Today("Codex"); if (d == null || d.Active != 3 || d.Idle != 1) bad.Add("the day's active and idle");
                End(bad);
            }));
            T("r119 engine: what a closed agent left running - never a reused process id", () => InTest(dir =>
            {
                var bad = new List<string>(); var root = P(10, 1, bn, "claude.exe", ""); var srv = P(20, 10, bn + 1, "node.exe", ""); var cl = P(21, 10, bn + 2, "conhost.exe", ""); var all = new List<AgentWork.Read> { R(root, 5, 400), R(srv, 1, 300), R(cl, 0, 6) };
                Tick(A("working", root, 5, 700), all, 50, t0); AgentWork.Closed(root.Key, "Claude Code", "Claude Code", false, new List<Agents.Proc> { srv, cl }, t0.AddMinutes(1));
                Tick(null, new List<AgentWork.Read> { R(srv, 0, 0), R(P(21, 1, bn + 999, "conhost.exe", ""), 0, 0) }, 50, t0.AddMinutes(1)); var l = AgentWork.LeftBehind();
                if (l.Count != 1 || l[0].Program != "node" || l[0].MemMb.V != 300 || l[0].Closed != t0.AddMinutes(1)) bad.Add("left: " + string.Join(",", l.Select(x => x.Program + x.Pid)));
                if (AgentWork.Passports().Count != 0 || AgentTimeline.WaitingForTest().Any(e => e.Kind == "left")) bad.Add("told at once, before a second look"); Tick(null, new List<AgentWork.Read> { R(srv, 0, 0) }, 50, t0.AddMinutes(4));
                if (AgentTimeline.WaitingForTest().Count(e => e.Kind == "left" && e.Value == 1) != 1) bad.Add("no left event"); if (AgentLook.Now().Count(f => f.Id == "left_behind" && f.Evidence.Count == 3) != 1) bad.Add("no finding");
                Tick(null, new List<AgentWork.Read> { R(P(20, 1, bn + 500, "node.exe", ""), 0, 0) }, 50, t0.AddMinutes(5)); if (AgentWork.LeftBehind().Count != 0 || AgentLook.Now().Count != 0) bad.Add("a reused id is still called left behind");
                End(bad);
            }));
            T("r119 engine: worth a look only with the numbers for it", () => InTest(dir =>
            {
                var bad = new List<string>(); var root = P(10, 1, bn, "claude.exe", ""); Func<string, bool> has = id => AgentLook.Now().Any(f => f.Id == id && f.Evidence.Count > 0 && f.NotKnown != "" && f.Next != "");
                for (int i = 0; i <= 40; i++) Tick(A("idle", root, 0, 0), new List<AgentWork.Read> { R(root, 0, double.NaN) }, double.NaN, t0.AddMinutes(i)); if (AgentLook.Now().Count != 0) bad.Add("a finding with memory unread: " + AgentLook.Now()[0].Id);
                AgentWork.ResetForTest(); AgentWork.MemRead = p => 300; for (int i = 0; i <= 29; i++) Tick(A("idle", root, 0, 2000), new List<AgentWork.Read> { R(root, 0, 2000) }, 50, t0.AddMinutes(i)); if (has("idle_memory")) bad.Add("idle too soon"); Tick(A("idle", root, 0, 2000), new List<AgentWork.Read> { R(root, 0, 2000) }, 50, t0.AddMinutes(30)); Tick(A("idle", root, 0, 2000), new List<AgentWork.Read> { R(root, 0, 2000) }, 92, t0.AddMinutes(31)); if (!has("idle_memory") || has("memory_full")) bad.Add("idle and holding memory: " + string.Join(",", AgentLook.Now().Select(f => f.Id)));
                Tick(A("working", root, 30, 2000), new List<AgentWork.Read> { R(root, 30, 2000) }, 96, t0.AddMinutes(32)); if (has("idle_memory") || !has("memory_full") || AgentLook.Now()[0].Level != 2) bad.Add("memory full while it works"); if (AgentTimeline.WaitingForTest().Count(e => e.Kind == "memory") != 1) bad.Add("memory event");
                Func<Func<int, double>, List<double[]>> S = f => Enumerable.Range(0, 91).Select(i => new[] { (double)i, f(i) }).ToList(); if (AgentLook.Grew(S(i => 500 + i * 20)) == null || AgentLook.Grew(S(i => i < 45 ? 500 : 2500 - i * 20)) != null || AgentLook.Grew(S(i => 500 + i)) != null || AgentLook.Grew(S(i => 500 + i * 20).Take(50).ToList()) != null) bad.Add("memory that keeps growing");
                foreach (var m in new[] { 1, 5, 9 }) Agents.CrashForTest("Codex", t0.AddMinutes(m)); Tick(A("working", root, 3, 300), new List<AgentWork.Read> { R(root, 3, 300) }, 50, t0.AddMinutes(33)); if (!has("crash_loop")) bad.Add("crash loop"); Tick(null, new List<AgentWork.Read> { R(root, 3, 300) }, 50, t0.AddHours(3)); if (has("crash_loop")) bad.Add("an old crash loop stays");
                End(bad);
            }));
            T("r119 engine: the timeline on disk - gaps, a wrong clock, full, bounded", () => InTest(dir =>
            {
                var bad = new List<string>(); var root = P(10, 1, bn, "claude.exe", ""); var git = P(12, 10, bn + 2, "git.exe", ""); long cap = AgentTimeline.PointCap;
                Action<DateTime, bool> go = (t, g) => { var l = new List<AgentWork.Read> { R(root, 10, 400) }; if (g) l.Add(R(git, 1, 8)); Tick(A("working", root, 10, 400), l, 50, t); };
                for (int i = 0; i < 10; i++) go(t0.AddMinutes(i), i == 4); for (int i = 30; i < 40; i++) go(t0.AddMinutes(i), false); AgentTimeline.Flush();
                string f = Path.Combine(dir, "agentline-" + t0.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); if (!File.Exists(f) || File.ReadAllLines(f).Count(x => x.StartsWith("p,", StringComparison.Ordinal)) != 20) bad.Add("one line a minute");
                File.AppendAllText(f, "p," + t0.AddDays(2).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + ",1,99,1,,,,,,\r\np,cut\r\n"); var v = AgentTimeline.Load(AiSpan.Hour, t0.AddMinutes(40), 300);
                if (v.Points.Count != 20 || v.Points.Count(p => p.Gap) != 1 || !v.Points[10].Gap || v.MinutesRead.V != 20) bad.Add("points " + v.Points.Count + ", gaps " + v.Points.Count(p => p.Gap) + ", minutes " + v.MinutesRead.V);
                if (v.Points.Any(p => !double.IsNaN(p.GpuMb) || double.IsNaN(p.PcMemPct))) bad.Add("a graphics card nobody read isn't missing"); if (v.Events.Count(e => e.Kind == "tool_started" && e.Program == "git") != 1 || v.Events.Count(e => e.Kind == "tool_ended") != 1 || v.Events[0].T < v.Events[v.Events.Count - 1].T) bad.Add("events: " + string.Join(",", v.Events.Select(e => e.Kind)));
                if (AgentTimeline.Load(AiSpan.Min5, t0.AddMinutes(40), 300).Points.Count > 6) bad.Add("five minutes"); if (AgentTimeline.Load(AiSpan.Days7, t0.AddMinutes(40), 5).Points.Count > 5) bad.Add("not thinned");
                try { long before = new FileInfo(f).Length; AgentTimeline.PointCap = 10; go(t0.AddMinutes(41), true); go(t0.AddMinutes(43), true); AgentTimeline.Flush(); var added = File.ReadAllText(f).Substring((int)before); if (added.Contains("p,2") || !added.Contains("tool_started")) bad.Add("a full file: " + added); } finally { AgentTimeline.PointCap = cap; }
                using (new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { AgentWork.Closed(root.Key, "Claude Code", "Claude Code", false, new List<Agents.Proc>(), t0.AddMinutes(44)); AgentTimeline.Flush(); } AgentTimeline.Flush(); if (!File.ReadAllText(f).Contains(",closed,")) bad.Add("an event was lost while the file was in use");
                bool? clock = ClockGuard.ForTest; string hWas = History.DirOverride, old = Path.Combine(dir, "agentline-2020-01.csv"); File.WriteAllText(old, "x"); try { History.DirOverride = Path.Combine(dir, "h"); ClockGuard.ForTest = false; Keep.Nightly(); if (!File.Exists(old)) bad.Add("deleted on a clock that can't be believed"); ClockGuard.ForTest = true; Keep.Nightly(); if (File.Exists(old) && !Cfg.Unread) bad.Add("an old month stays"); } finally { ClockGuard.ForTest = clock; History.DirOverride = hWas; }
                End(bad);
            }));
            T("r119 engine: what fits - from its own sessions, and unknown is never yes", () =>
            {
                var bad = new List<string>(); var ok = new AgentPlan.Env { At = t0, Cpu = 10, RamFree = 10, RamTotal = 16, Disk = 100, Loss = 0 }; Func<int, string, string, string, string[]> Row = (i, min, mem, key) => new[] { "2026-12-0" + i + "T10:00", "2026-12-0" + i + "T11:00", "Codex", min, "5", "30", mem, "0", "3", "0", "0", "", "0", "normal", "0", "", key };
                var two = AgentPlan.Of(new[] { Row(1, "60", "3000", "1:1"), Row(2, "60", "3000", "2:2"), Row(3, "60", "4000", "2:2"), Row(4, "2", "9000", "3:3") }); if (two.N != 2 || two.Most != 4000) bad.Add("two sessions: " + two.N + " " + two.Most);
                var a = AgentPlan.AgentIn("Codex", ok, two); if (a.Verdict != "unknown" || a.Why != "Not enough sessions yet") bad.Add("two sessions answer " + a.Verdict); ok.Cpu = 70; if (AgentPlan.AgentIn("Codex", ok, two).Verdict != "unknown") bad.Add("too few sessions, and it said it fits"); ok.Cpu = 10;
                var three = AgentPlan.Of(new[] { Row(1, "60", "3000", "1:1"), Row(2, "60", "3000", "2:2"), Row(3, "60", "4000", "4:4") }); if (AgentPlan.AgentIn("Codex", ok, three).Verdict != "fits") bad.Add("it fits"); ok.RamFree = 5; if (AgentPlan.AgentIn("Codex", ok, three).Verdict != "tight") bad.Add("tight"); ok.RamFree = 3; if (AgentPlan.AgentIn("Codex", ok, three).Verdict != "not_now") bad.Add("not now");
                ok.RamFree = double.NaN; foreach (var x in new[] { AgentPlan.AgentIn("Codex", ok, three), AgentPlan.Build(ok), AgentPlan.Call(ok), AgentPlan.ModelIn(5, 6, ok), AgentPlan.Build(new AgentPlan.Env()) }) if (x.Verdict != "unknown" || x.Why == "") bad.Add(x.Id + " with memory unread: " + x.Verdict);
                ok.RamFree = 10; if (AgentPlan.Build(ok).Verdict != "fits" || AgentPlan.Call(ok).Verdict != "fits") bad.Add("a free PC"); ok.Loss = double.NaN; if (AgentPlan.Call(ok).Verdict != "unknown") bad.Add("a call with the line unread"); ok.Battery = true; if (AgentPlan.Build(ok).Verdict != "not_now") bad.Add("a build on battery");
                ok.Card = new GpuNow.Snap { Real = true, DedTotalMb = 12288, DedUsedMb = 2048 }; if (AgentPlan.ModelIn(5, 6, ok).Verdict != "fits" || AgentPlan.ModelIn(9, 9.5, ok).Verdict != "tight" || AgentPlan.ModelIn(42, 42, ok).Verdict != "not_now") bad.Add("models: " + AgentPlan.ModelIn(5, 6, ok).Verdict + " " + AgentPlan.ModelIn(9, 9.5, ok).Verdict + " " + AgentPlan.ModelIn(42, 42, ok).Verdict); ok.Card = null; if (AgentPlan.ModelIn(5, 6, ok).Verdict != "tight") bad.Add("no card: the processor does it");
                End(bad);
            });
            T("r119 engine: the made-up agents fill every list the page reads, and go again", () =>
            {
                var bad = new List<string>(); long ver = AgentWork.Ver;
                try
                {
                    AgentDemo.Load(); var ids = AgentLook.Now().Select(f => f.Id).ToList(); if (AgentWork.Passports().Count != 4 || Agents.Current.List.Count != 4 || AgentWork.LeftBehind().Count != 3 || AgentWork.Ver == ver) bad.Add("agents " + AgentWork.Passports().Count + ", left " + AgentWork.LeftBehind().Count);
                    foreach (var id in new[] { "idle_memory", "memory_growing", "left_behind", "memory_full" }) if (!ids.Contains(id)) bad.Add("no " + id + " in " + string.Join(",", ids)); foreach (AiSpan s in Enum.GetValues(typeof(AiSpan))) { var v = AgentTimeline.Read(s); if (!v.Ready || v.Points.Count == 0) bad.Add(s + " is empty"); }
                    if (AgentTimeline.Read(AiSpan.Hour).Events.Count < 5 || AgentPlan.Now().Select(a => a.Verdict).Distinct().Count() < 4) bad.Add("events or answers: " + string.Join(",", AgentPlan.Now().Select(a => a.Verdict)));
                }
                finally { AgentDemo.Clear(); }
                if (AgentWork.Passports().Count + AgentWork.LeftBehind().Count + AgentLook.Now().Count + Agents.Current.List.Count != 0 || AgentTimeline.Read(AiSpan.Hour).Points.Count != 0) bad.Add("something stays"); End(bad);
            });
            T("r119 engine: the four questions answer, read-only", () => InTest(dir =>
            {
                var bad = new List<string>(); var root = P(10, 1, bn, "claude.exe", ""); Tick(A("working", root, 10, 400), new List<AgentWork.Read> { R(root, 10, 400) }, 50, t0);
                foreach (var q in new[] { "agent_passport", "agent_timeline", "agent_orphans" })
                {
                    var r = Memory.Answer(q, new Dictionary<string, object>(), "you", M); var d = r.Item1 ? Json.ParseWhole(r.Item2) as Dictionary<string, object> : null; if (d == null) { bad.Add(q + ": " + r.Item2); continue; }
                    foreach (var f in Memory.Outputs[q].Split(',')) if (!d.ContainsKey(f)) bad.Add(q + " lacks " + f); if (Mcp.Tools.First(z => z[0] == q)[3] != "1") bad.Add(q + " isn't read-only");
                }
                if (Memory.Answer("agent_timeline", new Dictionary<string, object> { { "span", "9y" } }, "you", M).Item1) bad.Add("an unknown span"); if (Memory.Answer("agent_passport", new Dictionary<string, object> { { "agent", "nobody" } }, "you", M).Item1) bad.Add("an unknown agent");
                End(bad);
            }));
        }
        // ---------- made-up agents, for pictures of the page: AgentDemo.Load() fills every list the page reads, AgentDemo.Clear() ends it.
        // Nothing is read from this PC and nothing is written to disk while it is on
        internal static class AgentDemo
        {
            public static void Load()
            {
                Agents.Testing = true; Days.Testing = true; AgentTimeline.Testing = true; Agents.ResetForTest(); Days.ResetForTest(); AgentWork.ResetForTest(); AgentTimeline.Clear(); AgentWork.MemRead = p => p.Name == "node.exe" ? 412 : 38;
                var end = DateTime.Now; var t0 = end.AddMinutes(-90); Func<int, int, double, string, string, Agents.Proc> P = (pid, par, min, name, cmd) => new Agents.Proc { Pid = pid, Parent = par, Born = t0.AddMinutes(min).ToFileTime(), Name = name, Cmd = cmd };
                Func<Agents.Proc, double, double, AgentWork.Read> R = (p, cpu, mb) => new AgentWork.Read { P = p, Key = p.Key, Cpu = cpu, MemMb = mb }; Agents.Now last = null;
                Agents.Proc c1 = P(100, 1, -30, "claude.exe", ""), c2 = P(200, 1, 5, "claude.exe", ""), cx = P(300, 1, -1, "codex.exe", ""), ol = P(400, 1, -200, "ollama.exe", ""), gm = P(500, 1, 0, "node.exe", "@google/gemini-cli"), srv = P(501, 500, 1, "node.exe", "vite"), sh = P(502, 500, 1, "bash.exe", ""), ch = P(503, 502, 1, "conhost.exe", "");
                for (int i = 0; i <= 90; i++)
                {
                    var t = t0.AddMinutes(i); if (i == 60) Agents.CrashForTest("Codex", t); bool build = i % 20 >= 14, busy = i % 9 != 8; double wave = 12 + 8 * Math.Sin(i / 5.0);
                    var nw = new Agents.Now { At = t, RamMb = 32768, CpuAll = Math.Min(97, 18 + wave + (build ? 45 : 0)), MemPct = Math.Min(93, 58 + i * 0.36), GpuUsedMb = 7100, GpuTotalMb = 12288, WattsMeasured = false };
                    Action<string, string, Agents.Proc, string, bool, double, List<AgentWork.Read>> add = (agent, name, root, status, local, gpu, l) =>
                    {
                        var a = new Agents.A { Agent = agent, Name = name, Key = root.Key, Icon = Agents.Defs.First(d => d.Name == agent).Icon, Local = local, Status = status, Since = t0, Procs = l.Count, Cpu = l.Sum(r => r.Cpu), MemMb = l.Sum(r => r.MemMb), GpuMb = gpu, GpuPct = local && busy ? 46 : 0, Conns = local ? 1 : 6, External = local ? 0 : 5, WriteMb = status == "working" ? 3 : 0 };
                        nw.List.Add(a); nw.AgentsCpu += a.Cpu; nw.AgentsMemMb += a.MemMb; nw.AgentsGpuMb += a.GpuMb; Days.Add(agent, i == 0 ? 0 : 1, 0.2); AgentWork.Seen(a, l, true, true, t);
                    };
                    var l1 = new List<AgentWork.Read> { R(c1, busy ? wave : 0.4, 820), R(P(101, 100, 1, "bash.exe", ""), 0.2, 9), R(P(102, 100, 0, "node.exe", "@modelcontextprotocol/server-files"), 0.3, 96), R(P(103, 100, 0, "python.exe", "x.py"), 1.1, 140) }; if (build) { l1.Add(R(P(110 + i / 20, 101, i / 20 * 20 + 14, "csc.exe", ""), 38, 640)); l1.Add(R(P(120 + i / 20, 101, i / 20 * 20 + 14, "git.exe", ""), 0.5, 14)); }
                    add("Claude Code", i < 5 ? "Claude Code" : "Claude Code #1", c1, busy || build ? "working" : "idle", false, 0, l1);
                    if (i >= 5) add("Claude Code", "Claude Code #2", c2, i < 40 ? "working" : "idle", false, 0, new List<AgentWork.Read> { R(c2, i < 40 ? 9 : 0.1, 2300), R(P(201, 200, 6, "bash.exe", ""), 0, 8) });
                    add("Codex", "Codex", cx, "working", false, 0, new List<AgentWork.Read> { R(cx, 14, 600 + i * 22), R(P(301, 300, 2, "pwsh.exe", ""), 0.4, 70), R(P(302, 301, 3, "node.exe", "node_modules/vitest/x.js"), 6, 310) });
                    add("Ollama", "Ollama", ol, busy ? "generating" : "idle", true, 5400, new List<AgentWork.Read> { R(ol, busy ? 7 : 0.2, 1900) });
                    if (i < 70) add("Gemini CLI", "Gemini CLI", gm, "working", false, 0, new List<AgentWork.Read> { R(gm, 4, 380), R(srv, 1, 412), R(sh, 0, 7), R(ch, 0, 6) }); else if (i == 70) AgentWork.Closed(gm.Key, "Gemini CLI", "Gemini CLI", false, new List<Agents.Proc> { srv, sh, ch }, t);
                    AgentWork.Commit(nw, new List<Agents.Proc> { srv, sh, ch }, t, null); last = nw;
                }
                last.GpuPctAll = 46; last.Watts = 74; Agents.NowForTest(last);
                AgentPlan.ForTest(new AgentPlan.Env { At = end, Cpu = 48, RamFree = 6.2, RamTotal = 32, Disk = 140, Loss = 0, GpuRead = true, Card = new GpuNow.Snap { At = end, Real = true, Full = true, Name = "Example graphics card", DedTotalMb = 12288, DedUsedMb = 7100 } }, new AgentPlan.Peaks { N = 9, Usual = 1400, Most = 2300, Cpu = 41 }, new AgentPlan.Peaks { N = 2, Usual = 1900, Most = 2600, Cpu = 35 });
                AgentTimeline.ViewsForTest(end);
            }
            public static void Clear() { AgentWork.ResetForTest(); AgentTimeline.Clear(); AgentPlan.ForTest(new AgentPlan.Env(), null, null); Agents.ResetForTest(); Agents.NowForTest(null); Days.ResetForTest(true); Agents.Testing = false; Days.Testing = false; AgentTimeline.Testing = false; }
        }
        static object AgentPassportForTest() { var r = AgentDoor.Answer("agent_passport", new Dictionary<string, object>(), null); return r.Item2; }
    }
}
