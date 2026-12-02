// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== the outage log: every time the internet went quiet
    // Built from the timeline's own "inet" events (went quiet -> back), from saved history when it's on, plus the last two
    // hours in memory. Nothing new is recorded for it.
    static class Outages
    {
        // Cause (1.1.8, Adeeb 2 Dec: "my internet was turned off by me - how would you tell?"): "" = a real outage (the PC still had
        // its network, the internet stopped answering); "you" = Wi-Fi turned off or disconnected on this PC (Windows' Wi-Fi log
        // says by the user), or "That was me"; "sleep" = the PC slept; "nonet" = no network on this PC at all (Wi-Fi off, cable
        // out, airplane mode); "moved" = it changed networks. Only real ones count - in verdicts, the 7-day count, the ISP report.
        public sealed class O { public DateTime From, To; public bool Ongoing, EndUnseen; public string Cause = ""; public bool Marked; public bool Counts { get { return Cause == ""; } } public TimeSpan Len { get { var d = To - From; return d < TimeSpan.Zero ? TimeSpan.Zero : d; } } /* local times: a DST fall-back mid-outage must not give a negative length */ }
        // one cache per length: the Overview asks for today, the outage list for 7 days - a single slot made them reload each other every tick
        static readonly Dictionary<int, KeyValuePair<DateTime, List<O>>> cache = new Dictionary<int, KeyValuePair<DateTime, List<O>>>();
        static readonly object k = new object();
        // the outages that count (what every count, verdict and report uses)
        public static List<O> Last(Monitor m, int days) { return All(m, days).Where(o => o.Counts).ToList(); }
        // every gap, with its cause - the outage list shows these, the ones you made in grey
        public static List<O> All(Monitor m, int days)
        {
            lock (k)
            {
                KeyValuePair<DateTime, List<O>> c; if (cache.TryGetValue(days, out c) && (DateTime.UtcNow - c.Key).TotalSeconds < 60) return c.Value;
                var evs = new List<Timeline.Ev>();
                if (Cfg.History) foreach (var d in History.Days(true).Where(d => d >= DateTime.Today.AddDays(-(days - 1)))) evs.AddRange(History.EventsOf(d));
                // carry-over (round-2 ML2): keyed to the second - History keeps whole seconds, the live list doesn't, so the same event now matches
                // bug-hunt ML-137: one set lookup per event (it was a scan of every event per event)
                var seen = new HashSet<string>(evs.Select(x => (x.T.Ticks / TimeSpan.TicksPerSecond).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + x.Text));
                if (m != null) foreach (var e in m.Events.Recent(300)) if (seen.Add((e.T.Ticks / TimeSpan.TicksPerSecond).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + e.Text)) evs.Add(e);
                var res = Pair(evs.Where(e => e.Kind == "inet").OrderBy(e => e.T).ToList(), DateTime.Now, m != null && m.NetQuiet);
                var mine = Mine(); List<DateTime> wlan; try { wlan = UserWifiOffs(DateTime.Now.AddDays(-days)); } catch (TypeLoadException) { wlan = new List<DateTime>(); }   /* no Windows event log here */
                foreach (var o in res) o.Cause = CauseOf(o, evs, wlan, mine);
                cache[days] = new KeyValuePair<DateTime, List<O>>(DateTime.UtcNow, res);
                return res;
            }
        }
        // what made a gap (see O.Cause): the PC's own events around its start, Windows' Wi-Fi log, and "That was me"
        internal static string CauseOf(O o, List<Timeline.Ev> evs, List<DateTime> userWifiOff, HashSet<string> mine)
        {
            if (mine.Contains(Key(o.From))) { o.Marked = true; return "you"; }
            Func<double, double, Func<Timeline.Ev, bool>, bool> near = (before, after, f) => evs.Any(e => e.T >= o.From.AddSeconds(-before) && e.T <= o.From.AddSeconds(after) && f(e));
            if (userWifiOff.Any(t => t >= o.From.AddSeconds(-180) && t <= o.From.AddSeconds(60))) return "you";
            if (near(300, 120, e => e.Kind == "power" && e.Text.StartsWith("PC going to sleep", StringComparison.Ordinal))) return "sleep";
            if (near(120, 120, e => e.Kind == "net" && e.Text.StartsWith("No network on this PC", StringComparison.Ordinal))) return "nonet";
            if (o.EndUnseen && evs.Any(e => e.Kind == "inet" && e.Lv == 1 && e.Text.StartsWith("Network changed", StringComparison.Ordinal) && e.T >= o.From && e.T <= o.From.AddHours(12))) return "moved";
            return "";
        }
        public static string CauseText(string c)
        {
            switch (c) { case "you": return "you turned it off"; case "sleep": return "the PC was asleep"; case "nonet": return "no network on this PC (Wi-Fi off, cable out or airplane mode)"; case "moved": return "this PC changed networks"; default: return ""; }
        }
        // "That was me": outages you mark yourself, by their start (minute), kept 60 days
        static string MineFile { get { return System.IO.Path.Combine(Program.DataDir, "outages-mine.txt"); } }
        static string Key(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture); }
        static HashSet<string> Mine()
        {
            try { return System.IO.File.Exists(MineFile) ? new HashSet<string>(System.IO.File.ReadAllLines(MineFile).Select(l => l.Trim()).Where(l => l != "")) : new HashSet<string>(); }
            catch (System.IO.IOException) { return new HashSet<string>(); } catch (UnauthorizedAccessException) { return new HashSet<string>(); }
        }
        public static void MarkMine(O o, bool mineNow)
        {
            var s = Mine(); if (mineNow) s.Add(Key(o.From)); else s.Remove(Key(o.From));
            string cut = Key(DateTime.Now.AddDays(-60));
            try { SafeFile.WriteText(MineFile, string.Concat(s.Where(x => string.CompareOrdinal(x, cut) >= 0).OrderBy(x => x).Select(x => x + "\r\n"))); }
            catch (System.IO.IOException e) { Program.Log("outages mine: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("outages mine: " + e.Message); }
            lock (k) cache.Clear();
        }
        // Windows' own Wi-Fi log: "disconnected by the user" (WLAN-AutoConfig 8003, reason 1 / "by the user") - read where a
        // normal account may; nothing when it may not
        static DateTime wlanAt = DateTime.MinValue; static List<DateTime> wlanCache = new List<DateTime>();
        internal static List<DateTime> UserWifiOffs(DateTime since)
        {
            if ((DateTime.UtcNow - wlanAt).TotalSeconds < 60) return wlanCache;
            var l = new List<DateTime>();
            try
            {
                var q = new System.Diagnostics.Eventing.Reader.EventLogQuery("Microsoft-Windows-WLAN-AutoConfig/Operational", System.Diagnostics.Eventing.Reader.PathType.LogName, "*[System[(EventID=8003) and TimeCreated[timediff(@SystemTime) <= " + (long)Math.Min(30L * 86400000, Math.Max(60000, (DateTime.Now - since).TotalMilliseconds)) + "]]]") { ReverseDirection = true };
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(q))
                    for (int n = 0; n < 400; n++)
                    {
                        using (var e = r.ReadEvent())
                        {
                            if (e == null) break; string d = "";
                            try { d = e.FormatDescription() ?? ""; } catch (Exception fe) { if (fe is OutOfMemoryException) throw; }
                            if (d.IndexOf("by the user", StringComparison.OrdinalIgnoreCase) >= 0 && e.TimeCreated.HasValue) l.Add(e.TimeCreated.Value);
                        }
                    }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* no log, no right to read it, not Windows: nothing known */
            wlanCache = l; wlanAt = DateTime.UtcNow; return l;
        }
        // went quiet (level 2) ... back (level 0) -> one outage; a quiet with no "back" yet is ongoing
        // A "went quiet" long after another with no "back" between (the app closed, the PC slept, the check was switched
        // off): the first one's end wasn't seen - it's listed without a made-up length. An open one at the end is ongoing
        // only while the internet is still quiet now.
        public static List<O> Pair(List<Timeline.Ev> inet, DateTime now) { return Pair(inet, now, true); }
        public static List<O> Pair(List<Timeline.Ev> inet, DateTime now, bool quietNow)
        {
            var r = new List<O>(); O open = null; DateTime lastQuiet = DateTime.MinValue;
            foreach (var e in inet)
            {
                if (e.Lv == 2 && open != null && (e.T - lastQuiet).TotalMinutes > 10) { open.To = lastQuiet; open.EndUnseen = true; r.Add(open); open = null; }
                if (e.Lv == 2) { lastQuiet = e.T; if (open == null) open = new O { From = e.T }; }
                else if (e.Lv == 0 && open != null) { open.To = e.T; r.Add(open); open = null; }
                // "network changed" / "check switched off" (level 1): the outage's end wasn't seen - never a made-up end time
                else if (e.Lv == 1 && open != null) { open.To = lastQuiet; open.EndUnseen = true; r.Add(open); open = null; }
            }
            if (open != null) { if (quietNow) { open.To = now; open.Ongoing = true; } else { open.To = lastQuiet; open.EndUnseen = true; } r.Add(open); }
            r.Reverse();
            return r;
        }
        public static string Text(O o)
        {
            if (o.Cause != "") return o.From.ToString(AdeeboMeter.Draw.Loc("ddd d MMM  HH:mm"), CultureInfo.CurrentCulture) + "  ·  " + CauseText(o.Cause) + " - not counted";
            var c = CultureInfo.CurrentCulture;
            string len = o.Len.TotalMinutes < 1 ? Math.Max(1, (int)o.Len.TotalSeconds) + " s" : o.Len.TotalHours < 1 ? (int)o.Len.TotalMinutes + " min" : (int)o.Len.TotalHours + " h " + o.Len.Minutes + " min";
            if (o.EndUnseen) return o.From.ToString(AdeeboMeter.Draw.Loc("ddd d MMM  HH:mm"), c) + "  ·  end not seen (AdeeboMeter was closed, the PC slept or the network changed)";
            return o.From.ToString(AdeeboMeter.Draw.Loc("ddd d MMM  HH:mm"), c) + " - " + (o.Ongoing ? "now" : o.To.ToString(AdeeboMeter.Draw.Loc("HH:mm"), c)) + "  ·  " + len + (o.Ongoing ? " so far" : "");
        }
    }
}
