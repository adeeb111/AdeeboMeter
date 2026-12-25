// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // What the agents and the PC did, minute by minute: agentline-yyyy-MM.csv in the ledger folder, one line a minute while an agent
    // runs (its average over that minute) and one per event. No command line, no file, no text of an agent - names of programs only.
    // Kept and removed with the other program records (Keep.Nightly: ClockGuard.MayDelete and Settings > History & data); nothing is
    // deleted here. A month's file stops taking points at 12 MB and events at 14 MB. Written about every 5 minutes and at quit.
    enum AiSpan { Min5, Min30, Hour, Today, Days7 }
    static class AgentTimeline
    {
        public sealed class Part { public string Name = ""; public double Cpu = double.NaN, MemMb = double.NaN, GpuMb = double.NaN; }
        // NaN = not read. Cpu and GpuPct are % of the whole PC. Gap: nothing was read between the point before and this one (don't join them)
        public sealed class Point { public DateTime T; public int Agents; public double Cpu = double.NaN, MemMb = double.NaN, GpuMb = double.NaN, GpuPct = double.NaN, PcCpu = double.NaN, PcMemPct = double.NaN, PcGpuMb = double.NaN; public bool Gap, Off;   /* Off: seen with recording off or paused - shown while the app is open, never written */ public List<Part> By = new List<Part>(); }
        // Kind: started, running (was already open), closed, crashed, tool_started, tool_ended, memory, left. Value: processes left / memory %; NaN = none
        public sealed class Event { public DateTime T; public string Kind = "", Agent = "", Instance = "", Program = "", ProgramKind = ""; public double Value = double.NaN; public int Level; public bool Off; }
        public static string EventWord(string kind)
        {
            switch (kind) { case "started": return "Started"; case "running": return "Was already running"; case "closed": return "Closed"; case "crashed": return "Crashed"; case "tool_started": return "Started a program"; case "tool_ended": return "Its program ended"; case "memory": return "Memory almost full"; case "left": return "Left programs running"; default: return ""; }
        }
        // Ready false: still being read (lists empty). Notes: fixed English texts (nothing kept, history off, some events left out...)
        public sealed class View { public AiSpan Span; public DateTime From, To; public bool Ready; public List<Point> Points = new List<Point>(); public List<Event> Events = new List<Event>(); public AiVal MinutesRead = AiVal.No("Not read yet"); public List<string> Notes = new List<string>(); }
        public static long Ver;   /* goes up when a new View is ready */
        // cheap: the last view of that span in memory; asks for a fresh one in the background when it is old. Points oldest first
        // (at most 300), events newest first (at most 500)
        public static View Read(AiSpan span)
        {
            View v; bool go = false;
            lock (k)
            {
                if (!views.TryGetValue(span, out v)) v = new View { Span = span };
                DateTime at; if (!loading.Contains(span) && !Testing && (!asked.TryGetValue(span, out at) || (Clock.Mono - at).TotalSeconds >= Every(span))) { loading.Add(span); asked[span] = Clock.Mono; go = true; }
            }
            if (go) Task.Factory.StartNew(() =>
            {
                try { int ep = clears; var n = Load(span, DateTime.Now, 300); lock (k) if (ep == clears) views[span] = n; System.Threading.Interlocked.Increment(ref Ver); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("agent timeline: " + e.Message); }
                finally { lock (k) loading.Remove(span); }
            });
            return v;
        }
        internal static bool Testing;   /* no background read, no file unless the test gave a folder */
        static readonly object k = new object(), fk = new object();   /* fk: one reader or writer of the file at a time; taken before k, never inside it */
        static readonly Dictionary<AiSpan, View> views = new Dictionary<AiSpan, View>(); static readonly Dictionary<AiSpan, DateTime> asked = new Dictionary<AiSpan, DateTime>(); static readonly HashSet<AiSpan> loading = new HashSet<AiSpan>();
        static int Every(AiSpan s) { return s == AiSpan.Min5 ? 5 : s == AiSpan.Min30 ? 15 : s == AiSpan.Hour ? 30 : s == AiSpan.Today ? 60 : 300; }
        public static DateTime FromOf(AiSpan s, DateTime now) { return s == AiSpan.Min5 ? now.AddMinutes(-5) : s == AiSpan.Min30 ? now.AddMinutes(-30) : s == AiSpan.Hour ? now.AddHours(-1) : s == AiSpan.Today ? now.Date : now.AddDays(-7); }

        // ---------- what comes in (AgentWork.Commit, once a reading)
        const double GapSec = 150;   /* two missed minutes: nothing was read between */
        static List<Point> ring = new List<Point>();      /* every reading of the last hour */
        static List<Point> minute = new List<Point>();    /* this minute's readings, averaged into one line */
        static List<Point> waitP = new List<Point>(); static List<Event> waitE = new List<Event>();   /* not written yet (or never, with history off) */
        static DateTime wroteAt = DateTime.MinValue; static volatile bool full;
        internal static void Add(Point p, DateTime t)
        {
            p.Off = !SoftRun.Recorded();
            lock (k)
            {
                ring.Add(p); ring.RemoveAll(x => x.T < t.AddMinutes(-65) || x.T > t.AddMinutes(1)); if (ring.Count > 900) ring.RemoveRange(0, ring.Count - 900);   /* a clock set back: the points "ahead" are in the file already */
                if (minute.Count > 0 && (t < minute[0].T || (t - minute[0].T).TotalSeconds >= 55 || minute[0].Off != p.Off)) Close();
                minute.Add(p);
            }
            if (Clock.Since(wroteAt).TotalMinutes >= 5) Flush(false);
        }
        internal static void Say(Event e) { e.Off |= !SoftRun.Recorded(); lock (k) { waitE.Add(e); if (waitE.Count > 1000) waitE.RemoveRange(0, waitE.Count - 1000); } }
        // no agent runs: the last lines still get written
        internal static void Idle(DateTime t) { bool some; lock (k) some = minute.Count + waitP.Count + waitE.Count > 0; if (some && Clock.Since(wroteAt).TotalMinutes >= 5) Flush(true); }
        static void Close() { if (minute.Count == 0) return; waitP.Add(Mean(minute)); minute = new List<Point>(); if (waitP.Count > 1500) waitP.RemoveRange(0, waitP.Count - 1500); }   /* under k */
        public static void Flush() { Flush(true); }
        static void Flush(bool all)
        {
            wroteAt = DateTime.UtcNow; if (!Cfg.History || Testing && Ledger.DirOverride == null) return;
            lock (fk)
            {
                List<Point> ps; List<Event> es; int ep; lock (k) { ep = clears; if (all) Close(); ps = waitP.Where(p => !p.Off).ToList(); es = waitE.Where(e => !e.Off).ToList(); waitP = waitP.Where(p => p.Off).ToList(); waitE = waitE.Where(e => e.Off).ToList(); }
                if (ps.Count + es.Count == 0) return; bool ok = true;
                try
                {
                    Directory.CreateDirectory(Ledger.Dir);
                    foreach (var g in ps.Select(p => Tuple.Create(p.T, LineP(p), true)).Concat(es.Select(e => Tuple.Create(e.T, LineE(e), false))).GroupBy(x => FileOf(x.Item1)))
                    {
                        if (ep != clears) return;   /* the history was deleted meanwhile */
                        long size = File.Exists(g.Key) ? new FileInfo(g.Key).Length : 0; full = size > PointCap;
                        var lines = g.Where(x => size <= (x.Item3 ? PointCap : EventCap)).OrderBy(x => x.Item1).Select(x => x.Item2).ToList(); if (lines.Count > 0) File.AppendAllText(g.Key, string.Join("\r\n", lines) + "\r\n");
                        /* a second month that fails keeps only its own lines */ ps = ps.Where(p => FileOf(p.T) != g.Key).ToList(); es = es.Where(e => FileOf(e.T) != g.Key).ToList();
                    }
                }
                catch (IOException e) { ok = false; Program.Log("agent timeline: " + e.Message); } catch (UnauthorizedAccessException e) { ok = false; Program.Log("agent timeline: " + e.Message); }
                if (!ok) lock (k) if (ep == clears) { waitP.InsertRange(0, ps); waitE.InsertRange(0, es); }   /* in use: written next time */
            }
        }
        internal static long PointCap = 12L << 20, EventCap = 14L << 20;
        static string FileOf(DateTime t) { return Path.Combine(Ledger.Dir, "agentline-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }

        // ---------- the lines: p,time,agents,cpu,memory,gpu memory,gpu busy,pc cpu,pc memory %,pc gpu memory,name~cpu~memory~gpu;...
        //            e,time,kind,agent,instance,program,its kind,value,level        (empty = not read)
        const string Iso = "yyyy-MM-ddTHH:mm:ss";
        static string N(double v, string f) { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }
        static string C(string s) { s = s ?? ""; if (s.Length > 80) s = s.Substring(0, 80); foreach (var ch in ",;~\r\n") s = s.Replace(ch, ' '); return s; }
        static double D(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        internal static string LineP(Point p) { return "p," + p.T.ToString(Iso, CultureInfo.InvariantCulture) + "," + p.Agents.ToString(CultureInfo.InvariantCulture) + "," + N(p.Cpu, "0.#") + "," + N(p.MemMb, "0") + "," + N(p.GpuMb, "0") + "," + N(p.GpuPct, "0") + "," + N(p.PcCpu, "0") + "," + N(p.PcMemPct, "0") + "," + N(p.PcGpuMb, "0") + "," + string.Join(";", p.By.Select(b => C(b.Name) + "~" + N(b.Cpu, "0.#") + "~" + N(b.MemMb, "0") + "~" + N(b.GpuMb, "0"))); }
        internal static string LineE(Event e) { return "e," + e.T.ToString(Iso, CultureInfo.InvariantCulture) + "," + string.Join(",", C(e.Kind), C(e.Agent), C(e.Instance), C(e.Program), C(e.ProgramKind), N(e.Value, "0.#"), e.Level.ToString(CultureInfo.InvariantCulture)); }
        static void Parse(string line, DateTime from, DateTime to, List<Point> ps, List<Event> es)
        {
            var c = line.Split(','); DateTime t; if (c.Length < 9 || !DateTime.TryParseExact(c[1], Iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || t < from || t > to) return;
            if (c[0] == "e") { es.Add(new Event { T = t, Kind = c[2], Agent = c[3], Instance = c[4], Program = c[5], ProgramKind = c[6], Value = D(c[7]), Level = c[8] == "1" ? 1 : c[8] == "2" ? 2 : 0 }); return; }
            if (c[0] != "p" || c.Length < 11) return; var a = D(c[2]);
            var p = new Point { T = t, Agents = double.IsNaN(a) ? 0 : (int)a, Cpu = D(c[3]), MemMb = D(c[4]), GpuMb = D(c[5]), GpuPct = D(c[6]), PcCpu = D(c[7]), PcMemPct = D(c[8]), PcGpuMb = D(c[9]) };
            foreach (var b in c[10].Split(';')) { var f = b.Split('~'); if (f.Length == 4) p.By.Add(new Part { Name = f[0], Cpu = D(f[1]), MemMb = D(f[2]), GpuMb = D(f[3]) }); }
            ps.Add(p);
        }

        // ---------- reading it back: the file, what isn't written yet, and the last hour's own readings. Off the UI thread
        internal static View Load(AiSpan span, DateTime now, int most)
        {
            var v = new View { Span = span, From = FromOf(span, now), To = now, Ready = true }; DateTime to = now.AddMinutes(1); var ps = new List<Point>(); var es = new List<Event>();   /* a line dated ahead (a clock that was wrong) isn't shown */
            lock (fk)
            {
                if (!Testing || Ledger.DirOverride != null)
                    for (var mo = new DateTime(v.From.Year, v.From.Month, 1); mo <= now; mo = mo.AddMonths(1))
                        try { var f = FileOf(mo); if (File.Exists(f)) using (var rd = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) { string line; while ((line = rd.ReadLine()) != null) Parse(line, v.From, to, ps, es); } }
                        catch (IOException e) { Program.Log("agent timeline read: " + e.Message); v.Notes.Add("Part of the record couldn't be read just now"); } catch (UnauthorizedAccessException e) { Program.Log("agent timeline read: " + e.Message); v.Notes.Add("Part of the record couldn't be read just now"); }
                lock (k)
                {
                    ps.AddRange(waitP.Where(p => p.T >= v.From && p.T <= to)); es.AddRange(waitE.Where(e => e.T >= v.From && e.T <= to));
                    var live = (span == AiSpan.Today || span == AiSpan.Days7 ? minute : ring).Where(p => p.T >= v.From && p.T <= to).ToList();
                    if (live.Count > 0) { var first = live.Min(p => p.T); if (span != AiSpan.Today && span != AiSpan.Days7) ps.RemoveAll(p => p.T >= first.AddSeconds(-30)); ps.AddRange(live); }   /* the last hour: each reading, not its minute's average too */
                }
            }
            ps = ps.OrderBy(p => p.T).ToList(); v.MinutesRead = AiVal.Measured(ps.Select(p => p.T.Ticks / TimeSpan.TicksPerMinute).Distinct().Count());
            v.Points = Thin(ps, v.From, now, most); if (es.Count > 500) v.Notes.Add("Only the newest 500 events are shown"); v.Events = es.OrderByDescending(e => e.T).Take(500).ToList();
            if (!Cfg.History) v.Notes.Add("History is off: only what was seen since AdeeboMeter started"); if (full) v.Notes.Add("This month's record is full: only events are added"); if (ps.Count == 0) v.Notes.Add("No agent was seen running in this time"); else v.Notes.Add("Kept only while an agent runs and AdeeboMeter is open; a program shorter than a minute can be missed");
            return v;
        }
        // at most `most` points: the average of what was read in each slice; a gap before a slice is said, never drawn over
        internal static List<Point> Thin(List<Point> ps, DateTime from, DateTime to, int most)
        {
            var r = new List<Point>(); if (ps.Count == 0) return r; double slice = ps.Count <= most ? 0 : Math.Max(1, (to - from).TotalSeconds / most); var part = new List<Point>(); long at = -1; DateTime prev = DateTime.MinValue; bool gap = false;
            foreach (var p in ps)
            {
                long i = slice > 0 ? (long)((p.T - from).TotalSeconds / slice) : at + 1;
                if (part.Count > 0 && i != at) { var one = Mean(part); one.Gap = gap; r.Add(one); part = new List<Point>(); }
                if (part.Count == 0) gap = prev != DateTime.MinValue && (p.T - prev).TotalSeconds > GapSec;
                at = i; part.Add(p); prev = p.T;
            }
            if (part.Count > 0) { var one = Mean(part); one.Gap = gap; r.Add(one); }
            return r;
        }
        internal static Point Mean(List<Point> l)
        {
            if (l.Count == 1) { var o = l[0]; return new Point { T = o.T, Agents = o.Agents, Cpu = o.Cpu, MemMb = o.MemMb, GpuMb = o.GpuMb, GpuPct = o.GpuPct, PcCpu = o.PcCpu, PcMemPct = o.PcMemPct, PcGpuMb = o.PcGpuMb, By = o.By, Off = o.Off }; }
            Func<Func<Point, double>, double> avg = f => Avg(l.Select(f));
            return new Point { T = l[l.Count - 1].T, Off = l.Any(p => p.Off), Agents = l.Max(p => p.Agents), Cpu = avg(p => p.Cpu), MemMb = avg(p => p.MemMb), GpuMb = avg(p => p.GpuMb), GpuPct = avg(p => p.GpuPct), PcCpu = avg(p => p.PcCpu), PcMemPct = avg(p => p.PcMemPct), PcGpuMb = avg(p => p.PcGpuMb),
                By = l.SelectMany(p => p.By).GroupBy(b => b.Name).Take(12).Select(g => new Part { Name = g.Key, Cpu = Avg(g.Select(b => b.Cpu)), MemMb = Avg(g.Select(b => b.MemMb)), GpuMb = Avg(g.Select(b => b.GpuMb)) }).ToList() };
        }
        static double Avg(IEnumerable<double> l) { double s = 0; int n = 0; foreach (var v in l) if (!double.IsNaN(v)) { s += v; n++; } return n == 0 ? double.NaN : s / n; }
        // Clear history: what waits in memory goes too
        static volatile int clears;
        internal static void Clear() { lock (k) { clears++; ring.Clear(); minute.Clear(); waitP.Clear(); waitE.Clear(); views.Clear(); asked.Clear(); full = false; } lock (fk) { }   /* a write under way ends before the files are deleted */ System.Threading.Interlocked.Increment(ref Ver); }
        internal static void ViewsForTest(DateTime t) { foreach (AiSpan s in Enum.GetValues(typeof(AiSpan))) { var v = Load(s, t, 300); lock (k) views[s] = v; } System.Threading.Interlocked.Increment(ref Ver); }
        internal static List<Event> WaitingForTest() { lock (k) return waitE.ToList(); }
    }
}
