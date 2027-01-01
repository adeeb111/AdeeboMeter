// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "add worth adding"): making the kept records work together.
    //   correlate       - for an incident: each measure before vs during (from its flight recording), the programs busiest then, what
    //                     happened in the window, and the measures that moved most - a probable explanation, never a cause
    //   anomalies       - now vs this hour's own normal (the last 4 weeks): the few most unusual measures, ranked
    //   coverage        - how much of a time was actually recorded: minutes with a minute line, gaps, what this PC can't measure -
    //                     added to the history answers too, so a missing record is never read as "nothing happened"
    //   mark_timeline   - a note on the timeline ("restarted the router") from you or an agent; History shows it with the changes
    // Rules on kept numbers - no model. Read-only but for the mark.
    static class Proof
    {
        public static readonly string[] Tools = { "correlate", "anomalies", "coverage", "mark_timeline" };
        static object R(double v, int d) { return double.IsNaN(v) ? (object)"" : Math.Round(v, d); }
        static double Mid(List<double> l) { return Ring.Middle(l.ToArray()); }   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
        public static Tuple<bool, string> Answer(string tool, Dictionary<string, object> a, Monitor m, string by)
        {
            switch (tool)
            {
                case "correlate":
                    {
                        long id = (long)Memory.Num(a, "id", 0); if (id <= 0) return Tuple.Create(false, "Give id: an incident's id (incidents lists them).");
                        var inc = Ledger.Incidents(DateTime.Now.AddYears(-1)).FirstOrDefault(i => i.Id == id);
                        if (inc == null) return Tuple.Create(false, "No incident with id " + id + " in the kept year (incidents lists them).");
                        return Tuple.Create(true, Json.Write(Correlate(inc)));
                    }
                case "anomalies": return Tuple.Create(true, Json.Write(Anomalies(m, (int)Math.Max(1, Math.Min(10, Memory.Num(a, "top", 5))))));
                case "coverage":
                    {
                        double hours = Math.Max(0.25, Math.Min(24 * 365, Memory.Num(a, "hours", 24)));
                        return Tuple.Create(true, Json.Write(Coverage(DateTime.Now.AddHours(-hours), DateTime.Now)));
                    }
                case "mark_timeline":
                    {
                        object tv; string text = a != null && a.TryGetValue("text", out tv) && tv is string ? ((string)tv).Trim() : "";
                        if (text == "") return Tuple.Create(false, "Give the text of the mark.");
                        if (text.Length > 200) text = text.Substring(0, 200);
                        text = new string(text.Where(ch => !char.IsControl(ch)).ToArray());
                        try { Notes.Log("mark", 0, text + " (" + by + ")", "", "changes"); } catch (Exception e) { if (e is OutOfMemoryException) throw; return Tuple.Create(false, "The mark couldn't be kept: " + e.Message); }
                        return Tuple.Create(true, "Marked on the timeline at " + DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture) + ".");
                    }
            }
            return Tuple.Create(false, "Unknown: " + tool);
        }

        // ---------- correlate: before vs during, from the incident's own seconds
        static readonly string[] Cols = { "router_ms", "internet_ms", "internet_lost", "wifi_signal_pct", "link_mbps", "down_mbps", "up_mbps", "cpu_pct", "memory_pct", "disk_ms", "driver_pct", "cpu_limit_pct", "gpu_memory_pct", "gpu_busy_pct" };   /* 21 Dec: the last five are only in recordings since then - older ones read as not measured */
        internal static Dictionary<string, object> Correlate(Ledger.Inc inc)
        {
            int total; var rows = Recorder.Read(inc.Id, 0, 100000, out total);
            var before = new List<double[]>(); var during = new List<double[]>();
            if (rows != null)
                foreach (var s in rows.Skip(1))
                {
                    var c = s.Split(','); if (c.Length < 10) continue; DateTime t;
                    if (!DateTime.TryParseExact(c[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                    var v = new double[Cols.Length]; for (int i = 0; i < Cols.Length; i++) { double d; v[i] = i == 2 ? (c[3] == "1" ? 1 : c[2] != "" ? 0 : double.NaN /* 21 Dec: only seconds with an internet check count - lost checks were divided by every second */) : i + 1 < c.Length && double.TryParse(c[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : double.NaN; }
                    if (t < inc.Start) before.Add(v); else if (t <= inc.Last.AddSeconds(30)) during.Add(v);
                }
            var measures = new List<Tuple<string, double, double, double>>();   /* name, before, during, how much it moved (0 = not) */
            for (int i = 0; i < Cols.Length; i++)
            {
                double b = i == 2 ? (before.Count == 0 ? double.NaN : 100.0 * before.Select(x => x[2]).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Average()) : Mid(before.Select(x => x[i]).ToList());
                double d = i == 2 ? (during.Count == 0 ? double.NaN : 100.0 * during.Select(x => x[2]).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Average()) : Mid(during.Select(x => x[i]).ToList());
                string name = i == 2 ? "internet_lost_pct" : Cols[i];   /* 21 Dec: Moved was asked about "internet_lost", a name it doesn't know - lost checks never counted as moved */
                double moved = Moved(name, b, d); measures.Add(Tuple.Create(name, b, d, moved));
            }
            bool routerGone = RouterGone(before, during);
            // the programs busiest in those hours, and sessions running then
            var apps = AppsAround(inc.Start, inc.Last)
                .GroupBy(c => c[1]).Select(g => new { App = g.Key, Cpu = g.Select(c => AppHistory.Num(c[2])).Where(x => !double.IsNaN(x)).DefaultIfEmpty(0).Max(), Mem = g.Max(c => P(c[3])) }).OrderByDescending(x => x.Cpu).Take(6).Select(x => (object)(x.App + " " + x.Cpu.ToString("0", CultureInfo.InvariantCulture) + "% cpu, " + x.Mem.ToString("0", CultureInfo.InvariantCulture) + " MB")).ToList();
            Func<string, DateTime> T = v => { DateTime t; return v == "running" ? DateTime.Now : DateTime.TryParseExact(v, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; };
            var sessions = AppTrack.Read(inc.Start.AddDays(-1), "", "").Where(c => T(c[0]) <= inc.Last && T(c[1]) >= inc.Start).Select(c => (object)(c[2] + (c[3] != "" ? " (" + c[3] + ")" : ""))).Distinct().Take(10).ToList();
            var agents = Agents.Read(inc.Start.AddDays(-1), "").Where(c => T(c[0]) <= inc.Last && T(c[1]) >= inc.Start).Select(c => (object)c[2]).Distinct().ToList();
            var events = Ledger.Events(inc.Start.AddMinutes(-10)).Where(e => e.T <= inc.Last.AddMinutes(2) && e.Inc != inc.Id).OrderBy(e => e.T).Take(15).Select(e => (object)(e.T.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " " + e.Text)).ToList();
            var ranked = measures.Where(x => x.Item4 > 0).OrderByDescending(x => x.Item4).ToList();
            string cant = routerGone ? "" : CantTell(before.Count, during.Count, measures.Count(x => !double.IsNaN(x.Item2) && !double.IsNaN(x.Item3)));
            var sp = SpeedTest.LastHere; string hop = Brain.GwNow; bool homeHop = hop == "" || NetWatch.HomeRouter(hop);
            string probable = cant != "" ? cant : ranked.Count == 0 && !routerGone ? "Nothing measured moved clearly." : Probable(ranked.Select(x => x.Item1).ToList(), measures.ToDictionary(x => x.Item1, x => x), routerGone, sp == null ? double.NaN : sp.Down, sp == null ? double.NaN : sp.Up, homeHop);
            return new Dictionary<string, object> { { "incident", (double)inc.Id }, { "title", inc.Title }, { "start", inc.Start.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) },
                { "measures", measures.Select(x => (object)new Dictionary<string, object> { { "measure", x.Item1 }, { "before", R(x.Item2, 1) }, { "during", R(x.Item3, 1) }, { "result", routerGone && x.Item1 == "router_ms" ? "stopped answering" : double.IsNaN(x.Item2) || double.IsNaN(x.Item3) ? "not measured" : x.Item4 > 0 ? "moved" : "stable" } }).ToList() },
                { "moved_most", ranked.Take(3).Select(x => (object)x.Item1).ToList() }, { "probable", probable }, { "programs_busiest_then", apps }, { "sessions_then", sessions }, { "agents_then", agents }, { "events_around", events },
                { "coverage", new Dictionary<string, object> { { "seconds_before", (double)before.Count }, { "seconds_during", (double)during.Count }, { "recording", rows == null ? "none - only incidents since 20 Dec have one" : "yes" } } },
                { "note", "Things that moved together - a probable explanation, not proof of the cause." } };
        }
        // 22 Dec: nothing to compare isn't "nothing moved" - what is missing, or "" when there is something to compare
        internal const string NoCompare = "Can't tell: ";
        internal static string CantTell(int before, int during, int both)
        {
            if (before == 0 && during == 0) return NoCompare + "there is no by-the-second recording of this incident to compare.";
            if (before == 0 || during == 0) return NoCompare + "the recording has no seconds " + (before == 0 ? "from before" : "during") + " the incident to compare with.";
            return both == 0 ? NoCompare + "no measure was read both before and during the incident." : "";
        }
        // QA 21 Dec round 4 (BUG-60): the programs of the hour before the start to the end - by time, across midnight and months
        internal static List<string[]> AppsAround(DateTime start, DateTime last)
        {
            var h = new DateTime(start.Year, start.Month, start.Day, start.Hour, 0, 0); var from = h.Ticks >= TimeSpan.TicksPerHour ? h.AddHours(-1) : h;
            bool cut; return AppHistory.Read(from, last < from ? from : last, "", out cut);
        }
        static double P(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        // how much a measure moved, 0 when within its usual wobble
        internal static double Moved(string k, double b, double d)
        {
            if (double.IsNaN(b) || double.IsNaN(d)) return 0;
            double diff = Math.Abs(d - b);
            if (k.EndsWith("_ms", StringComparison.Ordinal)) return diff >= Math.Max(15, b * 0.5) ? diff / Math.Max(5, b) : 0;
            if (k == "internet_lost_pct") return diff >= 2 ? diff / 2 : 0;
            if (k == "driver_pct") return diff >= 4 ? diff / 4 : 0;
            if (k.EndsWith("_pct", StringComparison.Ordinal)) return diff >= 15 ? diff / 15 : 0;
            if (k.EndsWith("_mbps", StringComparison.Ordinal)) return diff >= Math.Max(2, b * 0.5) ? diff / Math.Max(1, b) : 0;
            return 0;
        }
        // 21 Dec: the router answered before and was silent for at least half of the incident - "it stayed fine" would be false
        internal static bool RouterGone(List<double[]> before, List<double[]> during)
        {
            Func<List<double[]>, double> silent = l => l.Count == 0 ? double.NaN : l.Count(x => double.IsNaN(x[0])) / (double)l.Count;
            return silent(before) <= 0.2 && silent(during) >= 0.5;
        }
        // the plain-words reading of what moved: the network layer it points at
        internal static string Probable(List<string> moved, Dictionary<string, Tuple<string, double, double, double>> m, bool routerGone = false, double lineDown = double.NaN, double lineUp = double.NaN, bool homeRouter = true)
        {
            Func<string, bool> Up = k => moved.Contains(k) && m[k].Item3 > m[k].Item2; Func<string, bool> Down = k => moved.Contains(k) && m[k].Item3 < m[k].Item2;
            // 1 Jan 2027: a first hop that isn't a home router (a modem in bridge mode, a provider's or a public address) is never called "your home"
            if (routerGone && !homeRouter) return "The first stop after this PC stopped answering too. On this network that isn't a router in your home, so it may be your provider's equipment, or the modem.";
            if (routerGone) return "Inside your home: the router stopped answering too" + (Down("wifi_signal_pct") ? ", and the Wi-Fi signal dropped" : "") + " - the router, or the cable or Wi-Fi to it, not your provider.";
            // 1 Jan 2027: the signal or link speed moved but the router answered as fast as before: the Wi-Fi didn't slow anything down by itself
            Tuple<string, double, double, double> rs; bool steady = m.TryGetValue("router_ms", out rs) && !double.IsNaN(rs.Item2) && !double.IsNaN(rs.Item3) && !Up("router_ms"), weaker = Down("wifi_signal_pct") || Down("link_mbps");
            if (steady && weaker && (Up("internet_ms") || Up("internet_lost_pct")) && !(Up("up_mbps") || Up("down_mbps"))) return "Probably beyond your router: the internet got slower or lost checks while the router answered as fast as before. The " + (Down("wifi_signal_pct") ? "Wi-Fi signal" : "link speed") + " also dropped, so the Wi-Fi may have a part in it.";
            if (!steady) if (Up("router_ms") || Down("wifi_signal_pct") || Down("link_mbps")) return "Inside your home: the router or Wi-Fi got slower together with everything else (" + string.Join(", ", new[] { Up("router_ms") ? "router time up" : "", Down("wifi_signal_pct") ? "signal down" : "", Down("link_mbps") ? "link speed down" : "" }.Where(x => x != "")) + ").";
            if ((Up("internet_ms") || Up("internet_lost_pct")) && (Up("up_mbps") || Up("down_mbps")))
            {
                // 1 Jan 2027: 3 Mbps more on a 500 Mbps line fills nothing - a full line is half of what the speed test measured, or it is only a maybe
                Func<string, double, int> fills = (k, line) => !Up(k) ? 0 : !(line > 0) ? 1 : m[k].Item3 >= line * 0.5 ? 2 : 0;
                int u = fills("up_mbps", lineUp), d = fills("down_mbps", lineDown); string doing = u >= d ? "uploading" : "downloading";
                if (Math.Max(u, d) == 2) return "Your own traffic: internet time rose while this PC was " + doing + " much more - a full line, not a provider fault.";
                if (Math.Max(u, d) == 1) return "Maybe your own traffic: internet time rose while this PC was " + doing + " more. Without a speed test this can't tell whether that filled the line or the provider slowed down.";
            }
            Tuple<string, double, double, double> rt; if ((Up("internet_ms") || Up("internet_lost_pct")) && m.TryGetValue("router_ms", out rt) && (double.IsNaN(rt.Item2) || double.IsNaN(rt.Item3))) return "The internet got slower or lost checks. The router wasn't measured then, so it can be your home side or your provider.";
            if (Up("internet_ms") || Up("internet_lost_pct")) return "Beyond your router: the internet got slower or lost checks while the router stayed fine - your provider or further out.";
            if (Up("driver_pct")) return "This PC itself: a driver kept the processor busy (interrupt time up) - stutter and drops that look like the network.";
            if (Up("gpu_memory_pct") || Up("gpu_busy_pct")) return "This PC itself: the graphics card filled up or got much busier at that time.";
            if (Up("cpu_limit_pct")) return "This PC itself: the processor was held back (heat, power plan or charger) at that time.";
            if (Up("disk_ms")) return "This PC itself: the disk got much slower to answer at that time.";
            if (Up("cpu_pct") || Up("memory_pct")) return "This PC itself: the CPU or memory got much busier at that time.";
            if (weaker) return "The " + (Down("wifi_signal_pct") ? "Wi-Fi signal" : "link speed") + " dropped, but the router answered as fast as before.";
            return "Some measures moved: " + string.Join(", ", moved.Take(3)) + ".";
        }

        // ---------- anomalies: now vs this hour's normal
        internal static Dictionary<string, object> Anomalies(Monitor m, int top)
        {
            var snap = m != null ? m.Latest : null; var now = DateTime.Now;
            var hist = Hourly.Read(now.AddDays(-28), now.AddHours(-1)).Where(h => h.T.Hour == now.Hour).ToList();
            var cur = new Dictionary<string, double> { { "router_ms", snap != null ? snap.GwSteady : double.NaN }, { "internet_ms", snap != null ? snap.PingSteady : double.NaN }, { "internet_lost_pct", snap != null ? snap.LossSteady : double.NaN }, { "cpu_pct", m != null ? m.Cpu.Avg(10) : double.NaN }, { "memory_pct", m != null ? m.Mem.Avg(10) : double.NaN } };
            var norm = new Dictionary<string, double> { { "router_ms", Mid(hist.Select(h => h.Gw).ToList()) }, { "internet_ms", Mid(hist.Select(h => h.Net).ToList()) }, { "internet_lost_pct", Mid(hist.Select(h => h.Loss).ToList()) }, { "cpu_pct", Mid(hist.Select(h => h.Cpu).ToList()) }, { "memory_pct", Mid(hist.Select(h => h.Mem).ToList()) } };
            var found = new List<Tuple<double, string, object, object>>();
            foreach (var k in cur.Keys) { double mv = Moved(k, norm[k], cur[k]); if (mv > 0) found.Add(Tuple.Create(mv, k + " " + (cur[k] > norm[k] ? "up" : "down") + ": " + R(cur[k], 1) + " now, " + R(norm[k], 1) + " usual at this hour", R(cur[k], 1), R(norm[k], 1))); }
            // the graphics card's memory, the agents' process counts, free space on the system drive
            var card = AppTrack.GpuCard(); if (!double.IsNaN(card[0]) && !double.IsNaN(card[1]) && card[1] > 0 && card[0] / card[1] >= Limits.GpuMemFull / 100) found.Add(Tuple.Create(5 + 10 * (card[0] / card[1] - 0.9), "GPU memory " + Math.Round(100 * card[0] / card[1]) + "% full", R(card[0], 0), R(card[1], 0)));
            foreach (var ag in Agents.Current.List.Where(x => x.Problems.Count > 0)) found.Add(Tuple.Create(3.0, ag.Name + ": " + string.Join("; ", ag.Problems), (object)"", (object)""));
            try { var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); var di = new DriveInfo(root); double pct = 100.0 * di.AvailableFreeSpace / Math.Max(1, di.TotalSize); if (pct < 10) found.Add(Tuple.Create(4 + (10 - pct), root + " has " + pct.ToString("0", CultureInfo.InvariantCulture) + "% free", (object)Math.Round(di.AvailableFreeSpace / 1073741824.0, 1), (object)"")); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var list = found.OrderByDescending(x => x.Item1).Take(top).Select((x, i) => (object)new Dictionary<string, object> { { "rank", (double)(i + 1) }, { "finding", x.Item2 } }).ToList();
            return new Dictionary<string, object> { { "anomalies", list }, { "normal_from", (double)hist.Count + " hours like this one (same hour, last 4 weeks)" }, { "normal_hours", (double)hist.Count }, { "note", NormalNote(hist.Count, cur.Values.Count(v => !double.IsNaN(v)), cur.Count, list.Count) } };
        }
        // 1 Jan 2027: nothing read now is not "nothing unusual"
        internal static string NormalNote(int hours, int read, int all, int found)
        {
            return read == 0 && found == 0 ? "Not measured: this PC has no current readings yet, so nothing can be compared." : (hours < Trust.Medium ? "Only " + hours + " earlier hour" + (hours == 1 ? "" : "s") + " like this one: too few to know what is usual here." : found == 0 ? "Nothing unusual compared with this hour's normal." : "Ranked by how far from its own normal - unusual, not necessarily wrong.") + (read > 0 && read < all ? " " + (all - read) + " of " + all + " measures aren't being read now." : "");
        }

        // ---------- coverage: how much of a time was recorded, and what this PC can't measure
        // 21 Dec (the outside review): distinct minutes (a minute written twice counts once), every missing minute is a gap,
        // and each kind of measure says for itself whether it was being kept - judged from what was written in that time
        // where the files show it, from today's settings only where nothing else can tell (and then it says so)
        internal static Dictionary<string, object> Coverage(DateTime from, DateTime to)
        {
            var minutes = new HashSet<long>();
            if (Cfg.History)
                try
                {
                    for (var d = from.Date; d <= to.Date; d = d.AddDays(1))
                    {
                        var day = History.Load(d); if (day == null) continue; var dd = d;
                        foreach (var r in day.M) if (r.Length > 0 && !double.IsNaN(r[0])) { var t = dd.AddSeconds(r[0]); if (t >= from && t <= to) minutes.Add(t.Ticks / TimeSpan.TicksPerMinute); }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return CoverageOf(minutes, from, to);
        }
        internal static Dictionary<string, object> CoverageOf(HashSet<long> minutes, DateTime from, DateTime to)
        {
            long m0 = from.Ticks / TimeSpan.TicksPerMinute, m1 = to.Ticks / TimeSpan.TicksPerMinute; long asked = Math.Max(1, m1 - m0);
            int got = 0, gap = 0, run = 0, longest = 0; var gaps = new List<object>(); long gapStart = -1;
            for (long mm = m0; mm < m1; mm++)
            {
                if (minutes.Contains(mm)) { got++; if (run > 0) { if (gaps.Count < 5) gaps.Add(new DateTime(gapStart * TimeSpan.TicksPerMinute).ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) + " for " + run + " min"); longest = Math.Max(longest, run); run = 0; } }
                else { if (run == 0) gapStart = mm; run++; gap++; }
            }
            if (run > 0) { longest = Math.Max(longest, run); if (gaps.Count < 5) gaps.Add(new DateTime(gapStart * TimeSpan.TicksPerMinute).ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) + " for " + run + " min (up to now)"); }
            double pct = 100.0 * got / asked;
            // each kind of measure: kept in this time or not
            Func<string, bool> AnyFile = prefix => { try { if (!Directory.Exists(Ledger.Dir)) return false; for (var mo = new DateTime(from.Year, from.Month, 1); mo <= to; mo = mo.AddMonths(1)) if (File.Exists(Path.Combine(Ledger.Dir, prefix + "-" + mo.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"))) return true; } catch (Exception e) { if (e is OutOfMemoryException) throw; } return false; };
            bool now = (DateTime.Now - to).TotalMinutes < 2;   /* the time asked reaches now: sessions still running count, though nothing is written until they end */
            var kinds = new Dictionary<string, object>
            {
                { "network_and_pc_minutes", Math.Round(pct) + "% of minutes" },
                { "program_sessions", AnyFile("sessions") ? "kept in this time (sessions over 2 minutes)" : now && AppTrack.OpenCount() > 0 ? "running now (" + AppTrack.OpenCount() + "); a session is kept when it ends" : Cfg.AppsSec == 0 ? "not kept (the program list is off now)" : "nothing kept in this time" },
                { "agents", AnyFile("agents") ? "kept in this time (read once a minute: sessions under a minute can be missed)" : now && Agents.Current.List.Count > 0 ? "running now (" + Agents.Current.List.Count + "); a session is kept when it ends" : !Cfg.AgentWatch ? "not kept (Watch AI agents is off now)" : "nothing kept in this time" },
                { "per_program_gpu", AppTrack.GpuNow() == null ? "unavailable on this PC (Windows has no such counter here)" : "available now; history only inside sessions" },
                { "agent_tokens", AnyFile("aidays") && Cfg.AiTokens ? "counted where Count tokens was on" : "not counted (Count tokens is off now)" },
                { "agent_task_events", "never - agents don't report their tasks to AdeeboMeter" }
            };
            return new Dictionary<string, object> { { "asked_minutes", (double)asked }, { "recorded_minutes", (double)got }, { "coverage_pct", Math.Round(pct) }, { "gap_minutes", (double)gap }, { "longest_gap_minutes", (double)longest }, { "gaps", gaps },
                { "by_kind", kinds }, { "conclusion", pct >= 90 ? "good" : pct >= 50 ? "partial_evidence" : "little_evidence" },
                { "note", "A gap is time nothing was recorded: the PC was off or asleep, AdeeboMeter wasn't running, or recording was paused or off - nothing seen there doesn't mean nothing happened. \"now\" means today's setting; earlier settings aren't kept." } };
        }
        // the history answers get it too: events_since, differences, compare, daily_summary, incidents, sessions, agent_history
        internal static string WithCoverage(string tool, Dictionary<string, object> a, string json)
        {
            double hours;
            switch (tool)
            {
                case "events_since": case "differences": hours = Memory.Num(a, "hours", 24); break;
                case "daily_summary": case "sessions": case "agent_history": case "incidents": hours = Memory.Num(a, "days", tool == "daily_summary" ? 1 : 7) * 24; break;
                default: return json;
            }
            try
            {
                var d = Json.Parse(json) as Dictionary<string, object>; if (d == null) return json;
                // 21 Dec: differences before=<a past time> carried the coverage of the last hours, not of the time asked about
                DateTime from = DateTime.Now.AddHours(-Math.Max(0.25, Math.Min(24 * 365, hours))), to = DateTime.Now, f0, t0; object fo, to0;
                if (tool == "differences" && d.TryGetValue("from", out fo) && d.TryGetValue("to", out to0) && DateTime.TryParseExact(fo as string, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out f0) && DateTime.TryParseExact(to0 as string, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t0)) { from = f0; to = t0 < to ? t0 : to; }
                var c = Coverage(from, to); c.Remove("note"); d["coverage"] = c;
                return Json.Write(d);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return json; }
        }
    }
}
