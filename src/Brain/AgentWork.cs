// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // 22 Dec (Adeeb: the AI & Agents page is "very shallow"): the engine behind its five questions. Everything here is worked out
    // from what Agents.cs already reads (process list, processor time, memory, the graphics card) - no prompt, code, file name or
    // clipboard, and a command line only to recognise a program (as Agents.cs does), never kept or shown.
    //   AgentWork      - what each agent is doing: its passport, the programs it started, what it left running
    //   AgentTimeline  - what happened: one point a minute and the events, kept on disk
    //   AgentLook      - worth a look: findings, each with its evidence, what isn't known and a next step
    //   AgentPlan      - what fits now
    // Every value says where it comes from (AiBasis). Missing is never 0: V is NaN and Why says why.
    // The words a page shows (Title, Label, NotKnown, Next, Why) are fixed English texts: L.T(...) them; numbers sit beside them.
    enum AiBasis { Unknown, Measured, Reported, Estimated }
    sealed class AiVal
    {
        public readonly double V; public readonly AiBasis From; public readonly string Why;
        AiVal(double v, AiBasis from, string why) { bool no = double.IsNaN(v) || double.IsInfinity(v); V = no ? double.NaN : v; From = no ? AiBasis.Unknown : from; Why = why ?? ""; }
        public bool Known { get { return From != AiBasis.Unknown; } }
        public string Label { get { return Word(From); } }
        public static string Word(AiBasis b) { return b == AiBasis.Measured ? "Measured" : b == AiBasis.Reported ? "Reported" : b == AiBasis.Estimated ? "Estimated" : "Can't be known"; }
        public static AiVal Measured(double v, string why = "") { return new AiVal(v, AiBasis.Measured, why); }
        public static AiVal Reported(double v, string why = "") { return new AiVal(v, AiBasis.Reported, why); }
        public static AiVal Estimated(double v, string why = "") { return new AiVal(v, AiBasis.Estimated, why); }
        public static AiVal No(string why) { return new AiVal(double.NaN, AiBasis.Unknown, why); }
    }
    // one line of evidence: a fixed English label, its value (numbers and names), where it comes from
    sealed class AiFact { public string Label = "", Value = ""; public AiBasis From = AiBasis.Measured; public AiFact() { } public AiFact(string label, string value, AiBasis from = AiBasis.Measured) { Label = label; Value = value; From = from; } }

    static class AgentWork
    {
        // the kinds of program an agent starts, in this order; KindWord gives the words for a page
        public static readonly string[] Kinds = { "agent", "terminal", "git", "build", "test", "mcp", "node", "python", "other" };
        public static string KindWord(string kind)
        {
            switch (kind) { case "agent": return "The agent itself"; case "terminal": return "Terminal"; case "git": return "Git"; case "build": return "Compiler or build"; case "test": return "Test runner"; case "mcp": return "MCP server"; case "node": return "Node"; case "python": return "Python"; default: return "Other programs"; }
        }
        public sealed class KindUse { public string Kind = ""; public int Procs; public AiVal Cpu, MemMb; public List<string> Programs = new List<string>(); }
        // one process of an agent's family. ParentKey: the Key of the process that started it ("" for the root); Depth 0 = the root
        public sealed class Child { public int Pid, Depth; public string Key = "", ParentKey = "", Program = "", Kind = ""; public DateTime Started = DateTime.MinValue; public AiVal Cpu, MemMb; }
        public sealed class Passport
        {
            public string Key = "", Agent = "", Name = "", Icon = "", Status = "", Models = ""; public bool Local, Truncated; public DateTime ReadAt;
            public DateTime Started = DateTime.MinValue;     /* when its program started (Windows says); MinValue = not known */
            public DateTime Since;                          /* watched since: this session's first reading */
            public DateTime IdleSince = DateTime.MinValue;   /* MinValue = not idle now */
            public AiVal IdleForMin, ActiveMin, IdleMin;     /* this session */
            public AiVal ActiveTodayMin, IdleTodayMin;       /* today, every instance of this kind of agent */
            public AiVal Cpu, MemMb, MemPeakMb, GpuMb, GpuPeakMb, GpuPct, WriteMb, EnergyWh, TokensInToday, TokensOutToday; public int Procs, ProcsPeak, Conns, External;
            public List<KindUse> Groups = new List<KindUse>(); public List<Child> Tree = new List<Child>();   /* parents before their children */
        }
        // a process an agent started that is still running after the agent closed
        public sealed class Left { public string Agent = "", Instance = "", AgentKey = "", Key = "", Program = "", Kind = ""; public int Pid; public DateTime Closed, Started = DateTime.MinValue; public AiVal MemMb; }
        // what no reading can say, for every agent
        public static readonly string[] CantKnow = { "What it was asked, and what it answered", "Which files it read or sent", "Whether it is thinking or waiting for you", "What one task cost" };

        static volatile List<Passport> passports = new List<Passport>(); static volatile List<Left> left = new List<Left>();
        public static long Ver;   /* goes up after every reading */
        // cheap: the last reading, already in memory (every minute; every 5 s while Agents.PageOpen). Don't change the lists.
        public static List<Passport> Passports() { return passports; }
        public static Passport Of(string key) { return passports.FirstOrDefault(p => p.Key == key); }
        public static List<Left> LeftBehind() { return left; }
        public static DateTime ReadAt { get; private set; }   /* MinValue = nothing read yet */

        // ---------- which kind a program is: by its name; node and python also by the words in their command line that name a known
        // server or test runner (looked at here, never kept)
        static readonly Dictionary<string, string> ByName = Make();
        static Dictionary<string, string> Make()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Action<string, string> add = (kind, names) => { foreach (var n in names.Split(' ')) d[n] = kind; };
            add("terminal", "bash sh zsh fish dash cmd powershell pwsh conhost OpenConsole WindowsTerminal wt wsl wslhost mintty winpty-agent"); add("git", "git git-remote-http git-remote-https git-lfs git-credential-manager gh");
            add("build", "csc vbc fsc VBCSCompiler MSBuild cl link lib rc gcc g++ cc1 cc1plus clang clang-cl lld-link ld rustc cargo go javac ninja make nmake mingw32-make cmake gradle mvn tsc esbuild"); add("test", "testhost testhost.x86 testhost.net48 vstest.console xunit.console nunit3-console pytest ctest jest vitest");
            add("node", "node bun deno npm npx pnpm yarn"); add("python", "python pythonw python3 py uv uvx pip"); return d;
        }
        static readonly Regex McpCmd = new Regex(@"@modelcontextprotocol/|\bmcp[-_]server|\bserver[-_]mcp\b|[-_]mcp(\.|\s|""|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled), TestCmd = new Regex(@"[\\/](jest|vitest|mocha|playwright|pytest)[\\/. ""]|-m\s+(pytest|unittest)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        internal static string Bare(string exe) { exe = exe ?? ""; return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe.Substring(0, exe.Length - 4) : exe; }
        internal static string KindOf(Agents.Proc p)
        {
            if (Agents.Match(p) != null) return "agent"; string n = Bare(p.Name), k0; if (!ByName.TryGetValue(n, out k0)) return Regex.IsMatch(n, @"(^|[-_.])mcp([-_.]|$)", RegexOptions.IgnoreCase) ? "mcp" : "other";
            if (k0 == "node" || k0 == "python") { string c = p.Cmd ?? ""; if (McpCmd.IsMatch(c)) return "mcp"; if (TestCmd.IsMatch(c)) return "test"; }
            return k0;
        }
        // when a process started, from Windows' own time (100 ns ticks); MinValue = Windows didn't say
        internal static DateTime BornAt(long born) { if (born < 116444736000000000L || born > 2650467743990000000L) return DateTime.MinValue; return DateTime.FromFileTime(born); }

        // ---------- one reading of one agent (Agents.Measure gives it): NaN = Windows didn't say, or a first look at the processor time
        internal sealed class Read { public Agents.Proc P; public string Key = ""; public double Cpu = double.NaN, MemMb = double.NaN; }
        internal sealed class W
        {
            public string Key = "", Agent = "", Name = ""; public DateTime Since, Last, IdleSince = DateTime.MinValue; public double Active, Idle, IdleRun, Watched, MemPeak = double.NaN, GpuPeak = double.NaN, Wh; public int ProcsPeak;
            public readonly List<double[]> Mem = new List<double[]>();   /* {watched minutes, MB}: one a minute, the last 3 hours */
            public readonly Dictionary<string, string> Tools = new Dictionary<string, string>();   /* git, build, test running now: kind -> programs */
        }
        static readonly object k = new object(); static readonly Dictionary<string, W> open = new Dictionary<string, W>(); static readonly HashSet<string> known = new HashSet<string>(); static readonly Dictionary<string, Passport> fresh = new Dictionary<string, Passport>();
        static readonly HashSet<string> family = new HashSet<string>(); static readonly HashSet<string> leftTold = new HashSet<string>(); static bool memFull; static DateTime toolDay; static int toolEvents;
        internal static Func<Agents.Proc, double> MemRead = Agents.MemOf;   /* the self-test's own */

        internal static void Seen(Agents.A a, List<Read> reads, bool gpuMem, bool gpuBusy, DateTime t)
        {
            lock (k)
            {
                W w; bool isNew = !open.TryGetValue(a.Key, out w); var root = reads.Count > 0 ? reads[0] : null; var born = root != null ? BornAt(root.P.Born) : DateTime.MinValue;
                if (!isNew && (t - w.Last).TotalMinutes > Agents.GapMinutes) isNew = true;   /* asleep or not read: a new session, as in Agents.Track - no made-up minutes */
                if (isNew) open[a.Key] = w = new W { Key = a.Key, Agent = a.Agent, Since = t, Last = t };
                if (known.Add(a.Key)) { if (!SoftRun.Recorded()) offStart.Add(a.Key); double age = born == DateTime.MinValue ? double.NaN : (t - born).TotalMinutes; AgentTimeline.Say(new AgentTimeline.Event { T = age >= 0 && age <= 3 ? born : t, Kind = age >= 0 && age <= 3 ? "started" : "running", Agent = a.Agent, Instance = a.Name }); }
                double min = Math.Max(0, (t - w.Last).TotalMinutes); w.Last = t; w.Name = a.Name;   /* the clock going back takes nothing away */
                if (w.IdleSince > t) w.IdleSince = t; if (w.Since > t) w.Since = t;
                bool cpuKnown = reads.Any(r => !double.IsNaN(r.Cpu)), memKnown = reads.Any(r => !double.IsNaN(r.MemMb)); int noMem = reads.Count(r => double.IsNaN(r.MemMb)); bool idle = a.Status == "idle";
                w.Watched += min;
                if (cpuKnown)
                {
                    if (idle) { w.Idle += min; if (w.IdleSince == DateTime.MinValue) { w.IdleSince = t.AddMinutes(-min); w.IdleRun = 0; } w.IdleRun += min; } else { w.Active += min; w.IdleSince = DateTime.MinValue; w.IdleRun = 0; }
                    if (min > 0) Days.Work(a.Agent, idle ? 0 : min, idle ? min : 0);
                }
                double wh = Agents.WhOf(a, min * 60); w.Wh += wh; w.ProcsPeak = Math.Max(w.ProcsPeak, a.Procs);
                if (memKnown) { if (double.IsNaN(w.MemPeak) || a.MemMb > w.MemPeak) w.MemPeak = a.MemMb; if (w.Mem.Count == 0 || w.Watched - w.Mem[w.Mem.Count - 1][0] >= 0.9) { w.Mem.Add(new[] { w.Watched, a.MemMb }); if (w.Mem.Count > 180) w.Mem.RemoveAt(0); } }
                if (gpuMem && (double.IsNaN(w.GpuPeak) || a.GpuMb > w.GpuPeak)) w.GpuPeak = a.GpuMb;

                // the family: parents before their children, with depth
                var tree = new List<Child>(); var byPid = new Dictionary<int, Child>();
                foreach (var r in reads)
                {
                    Child par; byPid.TryGetValue(r.P.Parent, out par); if (tree.Count == 0) par = null;
                    var c = new Child { Pid = r.P.Pid, Key = r.Key, ParentKey = par != null ? par.Key : "", Depth = par != null ? par.Depth + 1 : 0, Program = Bare(r.P.Name), Kind = KindOf(r.P), Started = BornAt(r.P.Born), Cpu = double.IsNaN(r.Cpu) ? AiVal.No("Needs a second reading") : AiVal.Measured(r.Cpu), MemMb = double.IsNaN(r.MemMb) ? AiVal.No("Windows didn't let it be read") : AiVal.Measured(r.MemMb) };
                    tree.Add(c); byPid[c.Pid] = c; family.Add(r.Key);
                }
                var groups = tree.GroupBy(c => c.Kind).OrderBy(g => Array.IndexOf(Kinds, g.Key)).Select(g => new KindUse { Kind = g.Key, Procs = g.Count(), Cpu = Sum(g.Select(c => c.Cpu)), MemMb = Sum(g.Select(c => c.MemMb)), Programs = g.Select(c => c.Program).Distinct(StringComparer.OrdinalIgnoreCase).Take(12).ToList() }).ToList();
                Tools(w, tree, a, isNew, t);

                var day = Days.Today(a.Agent); bool part = day != null && day.Active + day.Idle < day.Minutes - 1.5; string partWhy = part ? "Part of today isn't split into active and idle" : "";
                bool logs = a.Agent == "Claude Code" || a.Agent == "Codex"; Func<Func<Days.D, double>, AiVal> tok = f => !logs ? AiVal.No("This agent keeps no token record that can be read") : !Cfg.AiTokens ? AiVal.No("Count tokens is off") : day == null || day.TokIn + day.TokOut + day.TokCached <= 0 ? AiVal.No("No tokens counted yet today") : AiVal.Reported(f(day));
                fresh[a.Key] = new Passport
                {
                    Key = a.Key, Agent = a.Agent, Name = a.Name, Icon = a.Icon, Status = a.Status, Models = a.Models, Local = a.Local, Truncated = a.Truncated, ReadAt = t, Started = born, Since = w.Since, IdleSince = w.IdleSince,
                    IdleForMin = !cpuKnown ? AiVal.No("Needs a second reading") : w.IdleSince == DateTime.MinValue ? AiVal.Measured(0) : AiVal.Measured(w.IdleRun), ActiveMin = AiVal.Measured(w.Active), IdleMin = AiVal.Measured(w.Idle),
                    ActiveTodayMin = day == null ? AiVal.No("Nothing counted yet today") : AiVal.Measured(day.Active, partWhy), IdleTodayMin = day == null ? AiVal.No("Nothing counted yet today") : AiVal.Measured(day.Idle, partWhy),
                    Cpu = cpuKnown ? AiVal.Measured(a.Cpu) : AiVal.No("Needs a second reading"), MemMb = memKnown ? AiVal.Measured(a.MemMb, noMem > 0 ? "Some of its programs couldn't be read" : "") : AiVal.No("Windows didn't let it be read"), MemPeakMb = double.IsNaN(w.MemPeak) ? AiVal.No("Windows didn't let it be read") : AiVal.Measured(w.MemPeak),
                    GpuMb = gpuMem ? AiVal.Measured(a.GpuMb) : AiVal.No("The graphics card couldn't be read"), GpuPeakMb = double.IsNaN(w.GpuPeak) ? AiVal.No("The graphics card couldn't be read") : AiVal.Measured(w.GpuPeak), GpuPct = gpuBusy ? AiVal.Measured(a.GpuPct) : AiVal.No("Read only while a page shows it"),
                    WriteMb = cpuKnown ? AiVal.Measured(a.WriteMb) : AiVal.No("Needs a second reading"), EnergyWh = Agents.PowerKnown && w.Watched > 0 ? AiVal.Estimated(w.Wh) : AiVal.No("Not enough read yet"), TokensInToday = tok(d => d.TokIn), TokensOutToday = tok(d => d.TokOut),
                    Procs = a.Procs, ProcsPeak = w.ProcsPeak, Conns = a.Conns, External = a.External, Groups = groups, Tree = tree
                };
            }
        }
        // what could be read, added; nothing readable is not known, never 0
        static AiVal Sum(IEnumerable<AiVal> l) { double s = 0; int n = 0, no = 0; string why = ""; foreach (var v in l) if (v.Known) { s += v.V; n++; } else { no++; why = v.Why; } return n == 0 ? AiVal.No(why) : AiVal.Measured(s, no > 0 ? "Some of its programs couldn't be read" : ""); }
        // git, a compiler or a test runner that an agent started or that ended: names of programs only, at most 400 lines a day.
        // Read once a minute: a shorter run can be missed
        static void Tools(W w, List<Child> tree, Agents.A a, bool first, DateTime t)
        {
            if (toolDay != t.Date) { toolDay = t.Date; toolEvents = 0; }
            foreach (var kind in new[] { "git", "build", "test" })
            {
                var on = tree.Where(c => c.Kind == kind && !string.Equals(c.Program, "VBCSCompiler", StringComparison.OrdinalIgnoreCase)).ToList(); string was; bool had = w.Tools.TryGetValue(kind, out was);   /* the compiler server stays on by itself between builds */
                if ((on.Count > 0) == had) continue;
                string names = on.Count > 0 ? string.Join(" ", on.Select(c => c.Program).Distinct(StringComparer.OrdinalIgnoreCase).Take(3)) : was; if (on.Count > 0) w.Tools[kind] = names; else w.Tools.Remove(kind);
                if (first || ++toolEvents > 400) continue;
                DateTime at = t; if (on.Count > 0) { var s0 = on.Min(c => c.Started); if (s0 > t.AddMinutes(-3) && s0 <= t) at = s0; }
                AgentTimeline.Say(new AgentTimeline.Event { T = at, Kind = on.Count > 0 ? "tool_started" : "tool_ended", Agent = a.Agent, Instance = a.Name, Program = names, ProgramKind = kind });
            }
        }

        // 22 Dec: seen first while recording was off or paused: its end isn't written either ("closed" named a program that ran only then)
        static readonly HashSet<string> offStart = new HashSet<string>(StringComparer.Ordinal);
        // an instance went away (Agents.Close): what it left. mine: its own processes (same id and start time) still running
        internal static void Closed(string key, string agent, string name, bool crashed, List<Agents.Proc> mine, DateTime t)
        {
            lock (k)
            {
                open.Remove(key); known.Remove(key); fresh.Remove(key);
                AgentTimeline.Say(new AgentTimeline.Event { T = t, Kind = crashed ? "crashed" : "closed", Agent = agent, Instance = name, Level = crashed ? 1 : 0, Off = offStart.Remove(key) });
                int own = 0; try { using (var me = System.Diagnostics.Process.GetCurrentProcess()) own = me.Id; } catch (InvalidOperationException) { }
                var l = left.ToList(); foreach (var p in mine) if (p.Pid != own && !l.Any(x => x.Key == p.Key)) l.Add(new Left { Agent = agent, Instance = name, AgentKey = key, Key = p.Key, Program = Bare(p.Name), Kind = KindOf(p), Pid = p.Pid, Closed = t, Started = BornAt(p.Born), MemMb = AiVal.No("Not read yet") });
                left = l;
            }
        }
        // the end of one reading: what was left is looked at again, then everything is published at once
        internal static void Commit(Agents.Now nw, List<Agents.Proc> procs, DateTime t, Monitor m)
        {
            lock (k)
            {
                if (left.Count > 0 && procs.Count > 0)
                {
                    var by = procs.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First()); var l = new List<Left>();
                    foreach (var x in left)
                    {
                        Agents.Proc p; if (!by.TryGetValue(x.Pid, out p)) continue; if (p.Born == 0) p.Born = Agents.Born(p.Pid); if (p.Key != x.Key || family.Contains(x.Key)) continue;   /* ended, the id is another program's now, or it belongs to a running agent */
                        double mb = MemRead(p); l.Add(new Left { Agent = x.Agent, Instance = x.Instance, AgentKey = x.AgentKey, Key = x.Key, Program = x.Program, Kind = x.Kind, Pid = x.Pid, Closed = x.Closed > t ? t : x.Closed, Started = x.Started, MemMb = double.IsNaN(mb) ? AiVal.No("Windows didn't let it be read") : AiVal.Measured(mb) });
                    }
                    left = l;
                    foreach (var g in l.Where(x => (t - x.Closed).TotalSeconds >= 50).GroupBy(x => x.AgentKey)) if (leftTold.Add(g.Key)) AgentTimeline.Say(new AgentTimeline.Event { T = t, Kind = "left", Agent = g.First().Agent, Instance = g.First().Instance, Program = string.Join(" ", g.Select(x => x.Program).Distinct(StringComparer.OrdinalIgnoreCase).Take(3)), Value = g.Count(), Level = 1 });   /* still there at a later reading: not one that was just ending */
                }
                family.Clear(); if (known.Count > 2000) known.Clear(); if (leftTold.Count > 500) leftTold.Clear();
                var ps = nw.List.Where(a => fresh.ContainsKey(a.Key)).Select(a => fresh[a.Key]).ToList(); fresh.Clear();
                foreach (var gone in open.Keys.Where(x => !ps.Any(p => p.Key == x)).ToList()) open.Remove(gone);
                if (ps.Count > 0 && !double.IsNaN(nw.MemPct) && nw.MemPct >= AgentLook.MemFull && !memFull) { memFull = true; AgentTimeline.Say(new AgentTimeline.Event { T = t, Kind = "memory", Value = Math.Round(nw.MemPct), Level = 1 }); }
                else if (nw.MemPct < AgentLook.MemFull - 5) memFull = false;
                if (ps.Count > 0) AgentTimeline.Add(PointOf(nw, ps, t), t); else AgentTimeline.Idle(t);
                AgentLook.Judge(nw, ps, open, left, t); AgentPlan.Keep(nw, m, ps.Count, t);
                passports = ps; ReadAt = t; System.Threading.Interlocked.Increment(ref Ver);
            }
        }
        static AgentTimeline.Point PointOf(Agents.Now nw, List<Passport> ps, DateTime t)
        {
            Func<Func<Passport, AiVal>, double> sum = f => { var l = ps.Select(f).Where(v => v.Known).ToList(); return l.Count == 0 ? double.NaN : l.Sum(v => v.V); };
            return new AgentTimeline.Point { T = t, Agents = ps.Count, Cpu = Math.Min(100, sum(p => p.Cpu)), MemMb = sum(p => p.MemMb), GpuMb = sum(p => p.GpuMb), GpuPct = Math.Min(100, sum(p => p.GpuPct)), PcCpu = nw.CpuAll, PcMemPct = nw.MemPct, PcGpuMb = nw.GpuUsedMb,
                By = ps.Take(8).Select(p => new AgentTimeline.Part { Name = p.Name, Cpu = p.Cpu.V, MemMb = p.MemMb.V, GpuMb = p.GpuMb.V }).ToList() };
        }
        // Watch AI agents was turned off: nothing is known any more
        internal static void Off() { lock (k) { open.Clear(); known.Clear(); fresh.Clear(); family.Clear(); left = new List<Left>(); passports = new List<Passport>(); memFull = false; AgentLook.Clear(); AgentPlan.Clear(); ReadAt = DateTime.MinValue; } System.Threading.Interlocked.Increment(ref Ver); }
        internal static void ResetForTest() { Off(); lock (k) { leftTold.Clear(); toolEvents = 0; MemRead = Agents.MemOf; } }
    }
}
