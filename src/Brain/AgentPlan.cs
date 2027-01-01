// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // worth a look: only from numbers that were read
    static class AgentLook
    {
        // Id: idle_memory, left_behind, memory_growing, memory_full, heavy_together, crash_loop. Level 1 worth a look, 2 problem.
        // Key: the instance ("" = the whole PC or a kind of agent)
        public sealed class Finding { public string Id = "", Title = "", Agent = "", Instance = "", Key = "", NotKnown = "", Next = ""; public int Level = 1; public List<AiFact> Evidence = new List<AiFact>(); }
        static volatile List<Finding> now = new List<Finding>();
        public static List<Finding> Now() { return now; }   /* cheap; changes with AgentWork.Ver */

        // the rules, in one place
        internal const double MemFull = 90, IdleMin = 30, IdleMb = 1024, GrowMin = 60, GrowMb = 500, GrowTimes = 1.5, HeavyCpu = 25, HeavyMb = 2048, PcBusy = 85, LeftMin = 2, Loop = 3;
        static DateTime heavySince = DateTime.MinValue;
        internal static void Clear() { now = new List<Finding>(); heavySince = DateTime.MinValue; }
        static string Mb(double v) { return v >= 1024 ? (v / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB" : v.ToString("0", CultureInfo.InvariantCulture) + " MB"; }
        static string Mins(double m) { return m >= 120 ? (m / 60).ToString("0.#", CultureInfo.InvariantCulture) + " h" : Math.Round(m).ToString(CultureInfo.InvariantCulture) + " min"; }
        static string Pct(double v) { return Math.Round(v).ToString(CultureInfo.InvariantCulture) + "%"; }
        // memory that kept climbing: an hour or more watched, cut in six parts - the middle of each no lower than the one before
        // (2% of play), the last at least 1.5 times and 500 MB over the first. {MB then, MB now, minutes}; null = no
        internal static double[] Grew(List<double[]> mem)
        {
            if (mem.Count < 30) return null; double from = mem[0][0], len = mem[mem.Count - 1][0] - from; if (len < GrowMin) return null; var mid = new double[6];
            for (int i = 0; i < 6; i++) { var part = mem.Where(x => Math.Min(5, (int)((x[0] - from) / len * 6)) == i).Select(x => x[1]).ToArray(); if (part.Length == 0) return null; mid[i] = Ring.Middle(part); if (i > 0 && mid[i] < mid[i - 1] * 0.98) return null; }
            return mid[5] >= mid[0] * GrowTimes && mid[5] - mid[0] >= GrowMb ? new[] { mid[0], mid[5], len } : null;
        }
        internal static void Judge(Agents.Now nw, List<AgentWork.Passport> ps, Dictionary<string, AgentWork.W> open, List<AgentWork.Left> left, DateTime t)
        {
            var l = new List<Finding>();
            foreach (var g in Agents.Defs) { var c = Agents.CrashTimes(g.Name); int n = Agents.LastHour(c, t); if (n >= Loop) l.Add(new Finding { Id = "crash_loop", Level = 2, Title = "An agent keeps crashing", Agent = g.Name, Evidence = { new AiFact("Crashes in the last hour", n.ToString(CultureInfo.InvariantCulture)), new AiFact("Last crash", c.Max().ToString("HH:mm", CultureInfo.InvariantCulture)) }, NotKnown = "Why it crashed: Windows records the program, not the reason in the agent", Next = "Update or reinstall the agent, and look at Windows' crash record before starting it again" }); }
            if (ps.Count > 0 && !double.IsNaN(nw.MemPct) && nw.MemPct >= MemFull)
            {
                var with = ps.Where(p => p.MemMb.Known).OrderByDescending(p => p.MemMb.V).ToList(); double all = with.Sum(p => p.MemMb.V);
                if (all >= 1024 && ps.Any(p => p.Status != "idle")) l.Add(new Finding { Id = "memory_full", Level = nw.MemPct >= 95 ? 2 : 1, Title = "Memory is nearly full while agents work", Evidence = { new AiFact("Memory in use", Pct(nw.MemPct)), new AiFact("Held by agents", Mb(all)), new AiFact("The biggest", with[0].Name + " " + Mb(with[0].MemMb.V)) }, NotKnown = "Whether the agents are what filled it: other programs use memory too", Next = "Close an agent that is idle, or wait before starting another" });
            }
            var heavy = ps.Where(p => p.Status != "idle" && (p.Cpu.Known && p.Cpu.V >= HeavyCpu || p.MemMb.Known && p.MemMb.V >= HeavyMb)).ToList();
            bool full = !double.IsNaN(nw.CpuAll) && nw.CpuAll >= PcBusy || !double.IsNaN(nw.MemPct) && nw.MemPct >= PcBusy;
            if (heavy.Count < 2 || !full) heavySince = DateTime.MinValue; else if (heavySince == DateTime.MinValue || heavySince > t) heavySince = t;
            if (heavySince != DateTime.MinValue && (t - heavySince).TotalSeconds >= 55)   /* one busy reading is not a finding */
            {
                var f = new Finding { Id = "heavy_together", Title = "Several heavy agents at once", NotKnown = "How much faster each would be alone", Next = "Let one finish before the next heavy job" };
                foreach (var p in heavy.Take(4)) f.Evidence.Add(new AiFact(p.Name, (p.Cpu.Known ? Pct(p.Cpu.V) + " CPU, " : "") + (p.MemMb.Known ? Mb(p.MemMb.V) : "-")));
                if (!double.IsNaN(nw.CpuAll)) f.Evidence.Add(new AiFact("Processor in use", Pct(nw.CpuAll))); if (!double.IsNaN(nw.MemPct)) f.Evidence.Add(new AiFact("Memory in use", Pct(nw.MemPct))); l.Add(f);
            }
            foreach (var g in left.Where(x => (t - x.Closed).TotalMinutes >= LeftMin).GroupBy(x => x.AgentKey))
            {
                var a = g.First(); var mem = g.Where(x => x.MemMb.Known).Select(x => x.MemMb.V).ToList(); if (g.Count() < 3 && mem.Sum() < 200) continue;   /* one small helper is not worth a line; the list shows it */
                var f = new Finding { Id = "left_behind", Title = "A closed agent left programs running", Agent = a.Agent, Instance = a.Instance, Key = a.AgentKey, Evidence = { new AiFact("Still running", g.Count() + ": " + string.Join(", ", g.Select(x => x.Program).Distinct(StringComparer.OrdinalIgnoreCase).Take(5))), new AiFact("Closed for", Mins((t - a.Closed).TotalMinutes)) }, NotKnown = "Whether you still want them, such as a server it started for you", Next = "If you don't need them, end them in Task Manager" };
                if (mem.Count > 0) f.Evidence.Insert(1, new AiFact("Memory they hold", Mb(mem.Sum()))); l.Add(f);
            }
            foreach (var p in ps)
            {
                AgentWork.W w; if (!open.TryGetValue(p.Key, out w)) continue;
                if (p.IdleSince != DateTime.MinValue && p.IdleForMin.Known && w.IdleRun >= IdleMin && p.MemMb.Known && p.MemMb.V >= IdleMb) l.Add(new Finding { Id = "idle_memory", Title = "An idle agent holds a lot of memory", Agent = p.Agent, Instance = p.Name, Key = p.Key, Evidence = { new AiFact("Memory it holds", Mb(p.MemMb.V)), new AiFact("Idle for", Mins(w.IdleRun)) }, NotKnown = "Whether it is waiting for your answer: idle only means no processor, graphics card or disk work", Next = "Close it if you are done with it; most agents can pick a conversation up again" });
                var gr = Grew(w.Mem); if (gr != null) l.Add(new Finding { Id = "memory_growing", Title = "An agent's memory keeps growing", Agent = p.Agent, Instance = p.Name, Key = p.Key, Evidence = { new AiFact("Memory then", Mb(gr[0])), new AiFact("Memory now", Mb(gr[1])), new AiFact("Watched for", Mins(gr[2])) }, NotKnown = "Whether it is a leak or just a long job", Next = "Restart it when its job is done: that gives the memory back" });
            }
            now = l.OrderByDescending(f => f.Level).ToList();
        }
    }
    // what fits now
    static class AgentPlan
    {
        // Id: agent, model, call, build. Verdict: fits, tight, not_now, unknown (VerdictWord gives the words)
        public sealed class Answer { public string Id = "", Title = "", Agent = "", Verdict = "unknown", Why = "", Caveat = ""; public double SizeGb = double.NaN; public int Sessions; public List<AiFact> Facts = new List<AiFact>(); }
        public static string VerdictWord(string v) { return v == "fits" ? "Fits" : v == "tight" ? "Tight" : v == "not_now" ? "Not now" : "Not known yet"; }
        public static long Ver;   /* goes up when the past sessions were read; the numbers of now change with AgentWork.Ver */
        // cheap: from what is in memory. Claude Code, Codex, a call, a big build, then the usual model sizes
        public static List<Answer> Now()
        {
            var e = env; var r = new List<Answer> { AgentIn("Claude Code", e, Past("Claude Code")), AgentIn("Codex", e, Past("Codex")), Call(e), Build(e) };
            foreach (var z in GpuNow.ModelSizes) { var m = ModelIn(z[1], z[1], e); m.Facts.Insert(0, new AiFact("Model", z[0].ToString("0", CultureInfo.InvariantCulture) + "B, 4-bit", AiBasis.Estimated)); r.Add(m); }   /* those sizes have the context in them already */
            return r;
        }
        public static Answer Agent(string agent) { return AgentIn(agent, env, Past(agent)); }
        // sizeGb: the model's file; the context and the runtime are added (as Can I start and the model list do)
        public static Answer Model(double sizeGb) { return ModelIn(sizeGb, sizeGb * 1.15 + 0.5, env); }

        // ---------- the PC now: kept by every reading (AgentWork.Commit), so a page only reads memory
        internal sealed class Env { public DateTime At = DateTime.MinValue; public double Cpu = double.NaN, RamFree = double.NaN, RamTotal = double.NaN, Disk = double.NaN, Loss = double.NaN; public bool Offline, Battery, GpuRead; public string Busy = ""; public GpuNow.Snap Card; }
        static volatile Env env = new Env();
        internal static void Clear() { env = new Env(); }
        internal static void Forget() { lock (k) { past.Clear(); pastAt.Clear(); } System.Threading.Interlocked.Increment(ref Ver); }   /* the past sessions were deleted */
        internal static void ForTest(Env e, Peaks claude, Peaks codex) { env = e; lock (k) { past.Clear(); pastAt.Clear(); if (claude != null) past["Claude Code"] = claude; if (codex != null) past["Codex"] = codex; } System.Threading.Interlocked.Increment(ref Ver); }
        internal static void Keep(Agents.Now nw, Monitor m, int agents, DateTime t)
        {
            var e = new Env { At = t };
            if (nw.RamMb > 0 && !double.IsNaN(nw.MemPct)) { e.RamTotal = nw.RamMb / 1024; e.RamFree = e.RamTotal * (1 - nw.MemPct / 100); }
            var cp = m != null ? m.Cpu.Values(10).Where(v => !double.IsNaN(v)).ToArray() : new double[0]; e.Cpu = cp.Length > 0 ? Ring.Middle(cp) : nw.CpuAll;
            var sn = m != null ? m.Latest : null; if (sn != null) { e.Loss = sn.LossSteady;   /* Home's figure: one lost check is luck */ e.Offline = sn.Offline; }
            if (m != null) { e.Busy = AppTrack.Busy(); e.Battery = DriveCheck.Saving(); try { e.Disk = new DriveInfo(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))).AvailableFreeSpace / 1073741824.0; } catch (IOException) { } catch (ArgumentException) { } catch (UnauthorizedAccessException) { } }
            Card(e, agents > 0 || Agents.PageOpen ? GpuNow.Fresh(70) : GpuNow.Last); env = e; if (m != null && agents > 0) { Past("Claude Code"); Past("Codex"); }   /* the past sessions are read before the page asks (every 10 minutes) */   /* a PC without an agent: no graphics card read for this */
        }
        static void Card(Env e, GpuNow.Snap g) { if (g == null || !g.Real || Clock.Age(g.At).TotalMinutes > 4) return; e.Card = g; e.GpuRead = true; }
        // for a question from the Terminal or an assistant, on its own thread: the graphics card and the past sessions read first
        internal static void Ready(Monitor m = null)
        {
            /* the once-a-minute reading can be from before a build started: the processor and memory are read again for the question */
            var o = env; if (m != null && o.At != DateTime.MinValue)
            {
                var n = new Env { At = o.At, Cpu = o.Cpu, RamFree = o.RamFree, RamTotal = o.RamTotal, Disk = o.Disk, Loss = o.Loss, Offline = o.Offline, Battery = o.Battery, GpuRead = o.GpuRead, Busy = o.Busy, Card = o.Card };
                var cp = m.Cpu.Values(10).Where(v => !double.IsNaN(v)).ToArray(); if (cp.Length > 0) n.Cpu = Ring.Middle(cp);
                var ms = new Native.MEMORYSTATUSEX(); if (Native.GlobalMemoryStatusEx(ms)) { n.RamFree = ms.ullAvailPhys / 1073741824.0; n.RamTotal = ms.ullTotalPhys / 1073741824.0; }
                env = n; System.Threading.Interlocked.Increment(ref Ver);
            }
            Card(env, GpuNow.Get(60)); foreach (var a in new[] { "Claude Code", "Codex" }) Load(a); }

        // ---------- an agent's own last sessions: the highest memory and processor use of each instance (agents-*.csv), newest 10
        internal sealed class Peaks { public int N; public double Usual = double.NaN, Most = double.NaN, Cpu = double.NaN; }
        static readonly object k = new object(); static readonly Dictionary<string, Peaks> past = new Dictionary<string, Peaks>(StringComparer.OrdinalIgnoreCase); static readonly Dictionary<string, DateTime> pastAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        static Peaks Past(string agent)
        {
            Peaks p; bool go = false; lock (k) { past.TryGetValue(agent, out p); DateTime at; if (!Agents.Testing && (!pastAt.TryGetValue(agent, out at) || (Clock.Mono - at).TotalMinutes >= 10)) { pastAt[agent] = Clock.Mono; go = true; } }
            if (go) Task.Factory.StartNew(() => { try { Load(agent); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("agent plan: " + e.Message); } });
            return p;
        }
        static void Load(string agent) { int ep = Days.Epoch; var p = Of(Agents.Read(DateTime.Now.AddDays(-60), agent).Where(c => string.Equals(c[2], agent, StringComparison.OrdinalIgnoreCase))); if (ep != Days.Epoch) return; lock (k) { past[agent] = p; pastAt[agent] = Clock.Mono; } System.Threading.Interlocked.Increment(ref Ver); }
        // one instance can have several lines (the PC slept in between): together they are one session. Under 5 minutes says little
        internal static Peaks Of(IEnumerable<string[]> rows)
        {
            Func<string, double> P = x => { double v; return double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
            var l = rows.Where(c => c.Length >= 16 && c[1] != "running").GroupBy(c => c.Length > 16 && c[16] != "" ? c[16] : c[0]).Select(g => new { End = g.Max(c => c[1]), Min = g.Sum(c => double.IsNaN(P(c[3])) ? 0 : P(c[3])), Mem = g.Select(c => P(c[6])).Where(v => !double.IsNaN(v) && v > 0).DefaultIfEmpty(double.NaN).Max(), Cpu = g.Select(c => P(c[5])).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Max() })
                .Where(x => x.Min >= 5 && !double.IsNaN(x.Mem)).OrderByDescending(x => x.End, StringComparer.Ordinal).Take(10).ToList();
            var r = new Peaks { N = l.Count }; if (l.Count == 0) return r; r.Usual = Ring.Middle(l.Select(x => x.Mem).ToArray()); r.Most = l.Max(x => x.Mem); var c2 = l.Select(x => x.Cpu).Where(v => !double.IsNaN(v)).ToArray(); if (c2.Length > 0) r.Cpu = Ring.Middle(c2); return r;
        }

        // ---------- the rules (pure): the worst reason wins; a missing number is "unknown", never a yes
        static readonly string[] Rank = { "fits", "tight", "unknown", "not_now" };
        internal const double Need = 3;
        static string G(double gb) { return gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB"; }
        static string Pc(double v) { return Math.Round(v).ToString(CultureInfo.InvariantCulture) + "%"; }
        static void Say(Answer a, string v, string why) { if (Array.IndexOf(Rank, v) > Array.IndexOf(Rank, a.Verdict) || a.Why == "") { a.Verdict = v; a.Why = why; } }
        static Answer New(string id, string title, Env e)
        {
            var a = new Answer { Id = id, Title = title, Verdict = "fits" };
            if (e.At == DateTime.MinValue) Say(a, "unknown", Cfg.AgentWatch ? "Not read yet: that happens once a minute" : "Watch AI agents is off, so nothing is read");
            return a;
        }
        static void Now(Answer a, Env e, bool cpu, bool ram) { if (cpu) a.Facts.Add(double.IsNaN(e.Cpu) ? new AiFact("Processor in use", "", AiBasis.Unknown) : new AiFact("Processor in use", Pc(e.Cpu))); if (ram) a.Facts.Add(double.IsNaN(e.RamFree) ? new AiFact("Free memory", "", AiBasis.Unknown) : new AiFact("Free memory", G(e.RamFree))); }
        internal static Answer AgentIn(string agent, Env e, Peaks p)
        {
            var a = New("agent", "Another session", e); a.Agent = agent; a.Sessions = p == null ? 0 : p.N; a.Caveat = "From its own past sessions: a bigger job can need more";
            if (a.Verdict == "unknown") return a;
            a.Facts.Add(new AiFact("Past sessions", a.Sessions.ToString(CultureInfo.InvariantCulture)));
            if (a.Sessions > 0) { a.Facts.Add(new AiFact("Memory at its highest, usually", G(p.Usual / 1024))); a.Facts.Add(new AiFact("Memory at its highest, the most", G(p.Most / 1024))); if (!double.IsNaN(p.Cpu)) a.Facts.Add(new AiFact("Processor at its highest, usually", Pc(p.Cpu))); }
            Now(a, e, true, true);
            if (e.Offline) Say(a, "not_now", "This PC is offline, and this agent needs its service");
            if (e.Cpu > 85) Say(a, "not_now", "The processor is already busy");
            if (e.RamFree < 1.5) Say(a, "not_now", "Too little memory is free");
            if (double.IsNaN(e.Cpu) || double.IsNaN(e.RamFree)) Say(a, "unknown", "A number it needs couldn't be read");
            if (p == null) Say(a, "unknown", "Its past sessions are still being read"); else if (p.N < Need) Say(a, "unknown", "Not enough sessions yet");
            else if (!double.IsNaN(e.RamFree))
            {
                double most = e.RamFree - p.Most / 1024, usual = e.RamFree - p.Usual / 1024;
                if (usual < 0.5) Say(a, "not_now", "Its usual memory doesn't fit in what is free"); else if (most < 2) Say(a, "tight", "It fits, with little memory left over");
            }
            if (e.Cpu > 60) Say(a, "tight", "It fits, but the processor is already fairly busy");
            if (a.Why == "") a.Why = "Its biggest past session fits, with room left"; return a;
        }
        internal static Answer ModelIn(double sizeGb, double need, Env e)
        {
            var a = New("model", "A local model", e); a.SizeGb = sizeGb; a.Caveat = "An estimate from its size: a long conversation needs more"; if (a.Verdict == "unknown") return a;
            if (double.IsNaN(need) || need <= 0) { Say(a, "unknown", "Give the model's size"); return a; }
            a.Facts.Add(new AiFact("Needs about", G(need), AiBasis.Estimated)); double free = e.Card == null || e.Card.Integrated ? double.NaN : e.Card.FreeMb() / 1024; bool card = !double.IsNaN(free);
            a.Facts.Add(card ? new AiFact("Free graphics memory", G(free)) : e.Card != null && e.Card.Integrated ? new AiFact("This graphics card shares the PC's memory", e.Card.Name) : new AiFact("Free graphics memory", "", AiBasis.Unknown)); Now(a, e, false, true);
            string fit = AgentLab.FitOf(need, free, e.RamFree);   /* 22 Dec: the one rule - Can I start, this and the model list said three things about one model */
            if (fit == "gpu") Say(a, "fits", "It fits on the graphics card");
            else if (fit == "tight") Say(a, "tight", "It only just fits on the graphics card");
            else if (fit == "unknown") Say(a, "unknown", "A number it needs couldn't be read");
            else if (fit == "no") Say(a, "not_now", card && need <= e.Card.DedTotalMb / 1024 ? "Other programs hold the graphics card's memory now" : "It needs more memory than is free");
            else Say(a, "tight", card ? "Part of it would run on the processor, which is much slower" : "It would run on the processor, which is much slower");
            if (e.Busy != "") Say(a, "not_now", "You are playing or in a call"); return a;
        }
        internal static Answer Call(Env e)
        {
            var a = New("call", "A video call", e); a.Caveat = "General limits for a call, not measured on yours"; if (a.Verdict == "unknown") return a; Now(a, e, true, true);
            a.Facts.Add(double.IsNaN(e.Loss) ? new AiFact("Internet checks lost", "", AiBasis.Unknown) : new AiFact("Internet checks lost", Pc(e.Loss)));
            if (e.Offline) Say(a, "not_now", "This PC is offline"); if (e.Cpu > 85) Say(a, "not_now", "The processor is already busy"); if (e.RamFree < 0.7) Say(a, "not_now", "Too little memory is free"); if (e.Loss >= 20) Say(a, "not_now", "The internet is losing too many checks");
            if (double.IsNaN(e.Cpu) || double.IsNaN(e.RamFree) || !e.Offline && double.IsNaN(e.Loss)) Say(a, "unknown", "A number it needs couldn't be read");
            if (e.Cpu > 60 || e.RamFree < 1.5) Say(a, "tight", "It works, but the PC is already fairly busy"); if (e.Loss >= 5) Say(a, "tight", "The internet is losing some checks"); if (a.Why == "") a.Why = "The processor, memory and internet have room"; return a;
        }
        internal static Answer Build(Env e)
        {
            var a = New("build", "A big build", e); a.Caveat = "General limits for a big build, not measured on yours"; if (a.Verdict == "unknown") return a; Now(a, e, true, true);
            a.Facts.Add(double.IsNaN(e.Disk) ? new AiFact("Free on the system drive", "", AiBasis.Unknown) : new AiFact("Free on the system drive", G(e.Disk)));
            if (e.Busy != "") Say(a, "not_now", "You are playing or in a call"); if (e.Cpu > 85) Say(a, "not_now", "The processor is already busy"); if (e.RamFree < 3) Say(a, "not_now", "Too little memory is free"); if (e.Disk < 5) Say(a, "not_now", "The system drive is almost full"); if (e.Battery) Say(a, "not_now", "This PC is on battery");
            if (double.IsNaN(e.Cpu) || double.IsNaN(e.RamFree) || double.IsNaN(e.Disk)) Say(a, "unknown", "A number it needs couldn't be read");
            if (e.Cpu > 60) Say(a, "tight", "It fits, but the processor is already fairly busy"); if (e.RamFree < 5) Say(a, "tight", "It fits, with little memory left over"); if (a.Why == "") a.Why = "The processor, memory and drive have room"; return a;
        }
    }
}
