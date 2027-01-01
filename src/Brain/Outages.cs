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
        // out, airplane mode); "moved" = it changed networks; "router" = the router stopped answering too (home, not the provider). Only real ones count - in verdicts, the 7-day count, the ISP report.
        public sealed class O { public DateTime From, To; public bool Ongoing, EndUnseen; public string Cause = "", Before = ""; public bool Marked; public bool Counts { get { return Cause == ""; } } public TimeSpan Len { get { var d = To.ToUniversalTime() - From.ToUniversalTime(); return d < TimeSpan.Zero ? TimeSpan.Zero : d; } } /* 1 Jan 2027: in UTC - an outage over a clock change is as long as it was */ }
        static readonly object k = new object();
        // the outages that count (what every count, verdict and report uses)
        public static List<O> Last(Monitor m, int days) { return All(m, days).Where(o => o.Counts).ToList(); }
        // every gap, with its cause - the outage list shows these, the ones you made in grey
        // 1.1.8 (potato PCs): one list for the last 7 days (or more when asked), filtered for shorter asks - it was read three
        // times a minute (1, 2 and 7 days). After the first read, a stale list is returned at once and refreshed on a
        // background thread: the History files and Windows' Wi-Fi log are never read on the window's thread again.
        static List<O> all; static DateTime allAt = DateTime.MinValue; static int allDays, gen; static volatile bool refreshing; static readonly object cold = new object();
        public static volatile int Landed;   /* review r3: goes up when the first list lands after the window was handed an empty one - pages draw again */
        // review r2 (perf): a past day's events, only the kinds the outage list reads, kept while its file is unchanged - the minute's
        // refresh read 7 whole files (up to 28k events) each time, and the 6 past days never change
        static readonly Dictionary<DateTime, KeyValuePair<string, List<Timeline.Ev>>> dayEvs = new Dictionary<DateTime, KeyValuePair<string, List<Timeline.Ev>>>();
        // the file keeps the clock's time. In the hour that comes twice in autumn, the lines before the clock went back are the first pass: told by
        // the file's own order (a line earlier than the one before it). Without such a step it can't be told, and the second pass is taken, as Windows does
        internal static List<DateTime> Utc(List<DateTime> inOrder, TimeZoneInfo z)
        {
            inOrder = inOrder.Select(t => DateTime.SpecifyKind(t, DateTimeKind.Unspecified)).ToList(); int back = -1; for (int i = 1; i < inOrder.Count; i++) if (z.IsAmbiguousTime(inOrder[i]) && (inOrder[i - 1] - inOrder[i]).TotalSeconds > 90) back = i;
            return inOrder.Select((t, i) =>
            {
                var u = t; if (z.IsInvalidTime(u)) return DateTime.SpecifyKind(u - z.BaseUtcOffset, DateTimeKind.Utc);
                return z.IsAmbiguousTime(u) ? DateTime.SpecifyKind(u - (i < back ? z.GetAmbiguousTimeOffsets(u).Max() : z.GetAmbiguousTimeOffsets(u).Min()), DateTimeKind.Utc) : TimeZoneInfo.ConvertTimeToUtc(u, z);
            }).ToList();
        }
        static List<Timeline.Ev> EventsOf(DateTime d)
        {
            var l = History.EventsOf(d); var u = Utc(l.Select(e => e.T).ToList(), TimeZoneInfo.Local); for (int i = 0; i < l.Count; i++) l[i].T = u[i].ToLocalTime(); return l;
        }
        static List<Timeline.Ev> DayEvents(DateTime d)
        {
            if (d >= DateTime.Today) return EventsOf(d);
            string st = History.EventsStamp(d); KeyValuePair<string, List<Timeline.Ev>> c;
            lock (dayEvs) if (dayEvs.TryGetValue(d, out c) && c.Key == st) return c.Value;
            var evs = EventsOf(d).Where(e => e.Kind == "inet" || e.Kind == "gw" || e.Kind == "power" || e.Kind == "net").ToList();
            lock (dayEvs) { dayEvs[d] = new KeyValuePair<string, List<Timeline.Ev>>(st, evs); foreach (var old in dayEvs.Keys.Where(x => x < DateTime.Today.AddDays(-8)).ToList()) dayEvs.Remove(old); }
            return evs;
        }
        // review 2 Dec: only the 7-day list is shared and kept fresh; a longer ask (Your month, Six months, the roll-off) is
        // worked out for that caller and not kept - it used to make every minute's refresh read up to 180 days of files
        public static List<O> All(Monitor m, int days)
        {
            if (days > 7) return Compute(m, days);
            int want = 7; List<O> have = null;
            lock (k)
            {
                if (all != null && allDays >= want)
                {
                    have = all;
                    if ((DateTime.UtcNow - allAt).TotalSeconds >= 60 && !refreshing)
                    {
                        refreshing = true; int d0 = 7; int g0 = gen;
                        new System.Threading.Thread(() =>
                        {
                            try { var r = Compute(m, d0); lock (k) if (gen == g0) { all = r; allAt = DateTime.UtcNow; allDays = d0; } }   /* a "That was me" made meanwhile wins */
                            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("outages: " + e.Message); }
                            finally { refreshing = false; }
                        }) { IsBackground = true, Name = "outages" }.StartLow(System.Threading.ThreadPriority.BelowNormal);
                    }
                }
            }
            if (have == null)
            {
                /* review r2 (perf): the first list is never worked out on the window's thread (7 days of files on an HDD at login) -
                   the window gets an empty list and draws again when it lands; other threads wait for the one read, never start a second */
                if (System.Windows.Forms.Application.MessageLoop)
                {
                    /* hunt 19 H5-11: a read that failed isn't tried again on every paint (a minute apart); a list another thread filled still says it landed */
                    lock (k) if (!refreshing && (DateTime.UtcNow - coldFailed).TotalSeconds > 60) { refreshing = true; new System.Threading.Thread(() => { try { lock (cold) { bool need; int gc; lock (k) { need = all == null; gc = gen; } if (need) { var r = Compute(m, 7); lock (k) if (gen == gc && all == null) { all = r; allAt = DateTime.UtcNow; allDays = 7; } } Landed++;   /* 19 Dec (T73-2): a "That was me" made meanwhile wins on the cold path too */ } } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("outages: " + e.Message); lock (k) coldFailed = DateTime.UtcNow; } finally { refreshing = false; } }) { IsBackground = true, Name = "outages" }.StartLow(System.Threading.ThreadPriority.BelowNormal); }
                    return new List<O>();
                }
                lock (cold)
                {
                    lock (k) if (all != null) have = all;
                    if (have == null) { int gc2; lock (k) gc2 = gen; have = Compute(m, want); lock (k) { if (gen == gc2 && all == null) { all = have; allAt = DateTime.UtcNow; allDays = want; } else if (all != null) have = all; } }
                }
            }
            var from = DateTime.Today.AddDays(-(days - 1)); return days >= allDays ? have.ToList() : have.Where(o => o.From >= from || o.Ongoing || o.To >= from).ToList();   /* 19 Dec (H1-33): one still running (or ending) inside the window counts, and callers get their own list */
        }
        static DateTime coldFailed = DateTime.MinValue;
        // hunt 19 H5-11: false until the first list is worked out - pages say "reading" instead of reading empty as "fine"
        public static bool Ready { get { lock (k) return all != null; } }
        static List<O> Compute(Monitor m, int days)
        {
            var evs = new List<Timeline.Ev>();
            if (Cfg.History) foreach (var d in History.Days(true).Where(d => d >= DateTime.Today.AddDays(-(days - 1)))) evs.AddRange(days <= 7 ? DayEvents(d) : EventsOf(d));
            // carry-over (round-2 ML2): keyed to the second - History keeps whole seconds, the live list doesn't, so the same event now matches
            // bug-hunt ML-137: one set lookup per event (it was a scan of every event per event)
            var seen = new HashSet<string>(evs.Select(x => (x.T.Ticks / TimeSpan.TicksPerSecond).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + x.Text));
            if (m != null) foreach (var e in m.Events.Recent(300))
                {
                    // 21 Dec (Tomas 2): the clock was set while this ran (a flat battery's 2019, a new time zone) - the line stands at
                    // the time it really was, counted back on the clock that never jumps, also when History kept it with the wrong one
                    var t = RightTime(e, DateTime.Now, Clock.Mono, ClockGuard.Good); bool isNew = seen.Add((e.T.Ticks / TimeSpan.TicksPerSecond).ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + e.Text);
                    if (t == e.T) { if (isNew) evs.Add(e); continue; }
                    if (!isNew) evs.RemoveAll(x => x.Text == e.Text && x.T.Ticks / TimeSpan.TicksPerSecond == e.T.Ticks / TimeSpan.TicksPerSecond);
                    evs.Add(new Timeline.Ev { T = t, Lv = e.Lv, Kind = e.Kind, Text = e.Text, Mono = e.Mono, Part = e.Part });
                }
            var res = Pair(evs.Where(e => e.Kind == "inet").OrderBy(e => e.T.ToUniversalTime()).ToList(), DateTime.Now, m != null && m.NetQuiet);
            var mine = Mine(); var none = new List<DateTime>();   /* the marks as clicked, even before the file is written */
            foreach (var o in res)
            {
                // hunt 19 H1-19/H5-6: the cause without "That was me" is kept, so an Undo goes back to it (it became a counted outage)
                string real = CauseOf(o, evs, none, noMarks);
                if ((real == "" || real == "router") && UserTurnedWifiOff(o.From)) real = "you";   /* Windows' Wi-Fi log: only around a real outage's start, once each */
                o.Before = real; o.Cause = CauseOf(o, evs, none, mine) == "you" && mine.Contains(Key(o.From)) ? "you" : real;
            }
            return res;
        }
        // only a time that can't be right is counted back: before this version existed, ahead of now, or any while the clock isn't
        // trusted (a PC that hibernated may have stood still on the other clock, so a plain difference proves nothing)
        internal static DateTime RightTime(Timeline.Ev e, DateTime now, DateTime mono, bool clockGood)
        {
            if (e.Mono == default(DateTime) || (clockGood && e.T >= ClockGuard.Floor && e.T <= now.AddMinutes(5))) return e.T;
            var t = now - (mono - e.Mono); return Math.Abs((t - e.T).TotalMinutes) < 5 ? e.T : t;
        }
        // what made a gap (see O.Cause): the PC's own events around its start, Windows' Wi-Fi log, and "That was me"
        internal static string CauseOf(O o, List<Timeline.Ev> evs, List<DateTime> userWifiOff, HashSet<string> mine)
        {
            if (mine.Contains(Key(o.From))) { o.Marked = true; return "you"; }
            Func<double, double, Func<Timeline.Ev, bool>, bool> near = (before, after, f) => evs.Any(e => { double s = (e.T.ToUniversalTime() - o.From.ToUniversalTime()).TotalSeconds; return s >= -before && s <= after && f(e); });
            if (userWifiOff.Any(t => t >= o.From.AddSeconds(-180) && t <= o.From.AddSeconds(60))) return "you";
            // 1 Jan 2027: a sleep explains a silence that starts while the PC sleeps: not one that began earlier, nor one after it woke up again
            if (near(300, 20, e => e.Kind == "power" && e.Text.StartsWith("PC going to sleep", StringComparison.Ordinal) && !evs.Any(w => w.Kind == "power" && w.Text.StartsWith("PC woke up", StringComparison.Ordinal) && w.T.ToUniversalTime() >= e.T.ToUniversalTime() && w.T.ToUniversalTime() < o.From.ToUniversalTime().AddSeconds(-20)))) return "sleep";
            if (near(120, 30, e => e.Kind == "net" && e.Text.StartsWith("No network on this PC", StringComparison.Ordinal))) return "nonet";   /* 19 Dec (H1-34): Wi-Fi turned off while troubleshooting, minutes in, doesn't make a real outage home-made */
            // the router stopped answering too (Monitor writes a level-2 "gw" note beside "the internet went quiet"): home, not the provider
            if (near(30, Math.Min(180, Math.Max(60, 4 * Cfg.GwSec)), e => e.Kind == "gw" && e.Lv == 2)) return "router";   /* review r3: the router note can land a few misses after the start - 19 Dec: a few misses at today's pace, not 3 minutes always */
            if (o.EndUnseen && evs.Any(e => e.Kind == "inet" && e.Lv == 1 && e.Text.StartsWith("Network changed", StringComparison.Ordinal) && e.T >= o.From && e.T <= (o.To > o.From ? o.To : o.From).AddMinutes(30))) return "moved";   /* 17 Dec (T5-5): the change has to come while it was quiet (or just after), not any time in 12 h */
            return "";
        }
        public static string CauseText(string c)
        {
            switch (c) { case "you": return "you turned it off"; case "sleep": return "the PC was asleep"; case "nonet": return "no network on this PC (Wi-Fi off, cable out or airplane mode)"; case "moved": return "this PC changed networks"; case "router": return "your router wasn't answering"; default: return ""; }
        }
        // "That was me": outages you mark yourself, by their start (minute), kept 60 days
        static string MineFile { get { return System.IO.Path.Combine(Program.DataDir, "outages-mine.txt"); } }
        static string Key(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture); }
        // verifier 2 Dec: the marks live in memory once read - a click changes them at once, so a list being worked out at that
        // moment can't read the file before it's written and undo the click
        static HashSet<string> mineSet;
        static HashSet<string> Mine()
        {
            lock (mineFile) { if (mineSet == null) mineSet = MineRead(); return mineSet == null ? new HashSet<string>() : new HashSet<string>(mineSet); }   /* not read (locked): asked again next time */
        }
        static HashSet<string> MineRead()
        {
            try { return System.IO.File.Exists(MineFile) ? new HashSet<string>(System.IO.File.ReadAllLines(MineFile).Select(l => l.Trim()).Where(l => l != "")) : new HashSet<string>(); }
            catch (System.IO.IOException) { return null; } catch (UnauthorizedAccessException) { return null; }   /* 19 Dec (T4-7): null = couldn't read - never taken for "none" */
        }
        // "That was me" / Undo: the outage changes in place at once (no rebuild on the window's thread); the file is written and
        // the list refreshed in the background
        public static void MarkMine(O o, bool mineNow)
        {
            string key = Key(o.From);
            lock (k)
            {
                foreach (var x in (all ?? new List<O>()).Concat(new[] { o }).Where(x => Key(x.From) == key)) { x.Marked = mineNow; x.Cause = mineNow ? "you" : x.Before ?? ""; }
                allAt = DateTime.MinValue; gen++;
            }
            lock (mineFile) { if (mineSet == null) mineSet = MineRead(); if (mineSet == null) { pendingMine[key] = mineNow; } else if (mineNow) mineSet.Add(key); else mineSet.Remove(key); }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                lock (mineFile)
                {
                    if (mineSet == null) { mineSet = MineRead(); if (mineSet == null) { Program.Log("outages mine: the file can't be read now - your mark waits"); return; } }
                    foreach (var pm in pendingMine) { if (pm.Value) mineSet.Add(pm.Key); else mineSet.Remove(pm.Key); } pendingMine.Clear();
                    var s = new HashSet<string>(mineSet);
                    string cut = Key(ClockGuard.Cut(DateTime.Now.AddDays(-60)));
                    try { SafeFile.WriteText(MineFile, string.Concat(s.Where(x => string.CompareOrdinal(x, cut) >= 0).OrderBy(x => x).Select(x => x + "\r\n"))); }
                    catch (System.IO.IOException e) { Program.Log("outages mine: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("outages mine: " + e.Message); }
                }
            });
        }
        static readonly object mineFile = new object(); static readonly Dictionary<string, bool> pendingMine = new Dictionary<string, bool>(StringComparer.Ordinal);
        public static void ForgetMine() { lock (mineFile) { mineSet = new HashSet<string>(); try { if (System.IO.File.Exists(MineFile)) System.IO.File.Delete(MineFile); } catch (Exception e) { if (e is OutOfMemoryException) throw; } } lock (k) { all = null; allAt = DateTime.MinValue; gen++; } }
        // Windows' own Wi-Fi log: "disconnected by the user" (WLAN-AutoConfig 8003) in the 4 minutes around an outage's start - read
        // where a normal account may; nothing when it may not. One small query per outage, remembered (the log doesn't change).
        static readonly HashSet<string> noMarks = new HashSet<string>();
        static readonly Dictionary<string, DateTime> wlanSeen = new Dictionary<string, DateTime>(StringComparer.Ordinal);   /* when it was asked; DateTime.MaxValue = yes, for good */
        static bool UserTurnedWifiOff(DateTime from)
        {
            // hunt 19 H1-20: a "yes" is kept; a "no" is asked again after 5 minutes while the outage is less than a day old (the log
            // may not have been written yet, or a read failed)
            string key = Key(from); lock (wlanSeen) { DateTime at; if (wlanSeen.TryGetValue(key, out at) && (at == DateTime.MaxValue || (DateTime.UtcNow - at).TotalMinutes < 5 || (DateTime.Now - from).TotalHours > 24)) return at == DateTime.MaxValue; }
            bool hit = false; try { hit = WlanUserOff(from.AddSeconds(-180), from.AddSeconds(60)); } catch (TypeLoadException) { }   /* no Windows event log here (Mono) */
            lock (wlanSeen) { if (wlanSeen.Count > 500) wlanSeen.Clear(); wlanSeen[key] = hit ? DateTime.MaxValue : DateTime.UtcNow; }
            return hit;
        }
        static bool WlanUserOff(DateTime a, DateTime b)
        {
            try
            {
                string q = "*[System[(EventID=8003) and TimeCreated[@SystemTime>='" + a.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z", CultureInfo.InvariantCulture) + "' and @SystemTime<='" + b.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z", CultureInfo.InvariantCulture) + "']]]";
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("Microsoft-Windows-WLAN-AutoConfig/Operational", System.Diagnostics.Eventing.Reader.PathType.LogName, q)))
                    for (int n = 0; n < 10; n++)
                        using (var e = r.ReadEvent(TimeSpan.FromSeconds(10)))
                        {
                            if (e == null) break; string d = "";
                            try { d = e.FormatDescription() ?? ""; } catch (Exception fe) { if (fe is OutOfMemoryException) throw; }
                            if (ByUser(d) || ByUser(Reason(e))) return true;
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* no log, no right to read it, not Windows: nothing known */
            return false;
        }
        // the event's own "Reason" field (EventData), read by name - the description can be missing or in another layout
        static string Reason(System.Diagnostics.Eventing.Reader.EventRecord e)
        {
            try
            {
                var er = e as System.Diagnostics.Eventing.Reader.EventLogRecord; if (er == null) return "";
                var v = er.GetPropertyValues(new System.Diagnostics.Eventing.Reader.EventLogPropertySelector(new[] { "Event/EventData/Data[@Name='Reason']" }));
                return v != null && v.Count > 0 && v[0] != null ? Convert.ToString(v[0], CultureInfo.InvariantCulture) : "";
            }
            catch (Exception x) { if (x is OutOfMemoryException) throw; return ""; }
        }
        // "disconnected by the user" in Windows' own words: English, and the languages AdeeboMeter speaks (Windows writes the
        // reason in its display language). The reason code itself isn't documented for this, so the words are matched.
        static readonly string[] byUser = { "by the user", "par l'utilisateur", "par l\u2019utilisateur", "por el usuario", "vom benutzer", "dall'utente", "pelo usu\u00e1rio", "\u88ab\u7528\u6237", "\u7528\u6237\u65ad\u5f00", "\u4f7f\u7528\u8005\u4e2d\u65b7", "\u88ab\u4f7f\u7528\u8005", "\u09ac\u09cd\u09af\u09ac\u09b9\u09be\u09b0\u0995\u09be\u09b0\u09c0 \u09a6\u09cd\u09ac\u09be\u09b0\u09be", "\u0628\u0648\u0627\u0633\u0637\u0629 \u0627\u0644\u0645\u0633\u062a\u062e\u062f\u0645" };   /* review r2: the whole "by the user" phrase - the word "user" alone matched other reasons ("the user didn't respond") */
        internal static bool ByUser(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (var w in byUser) if (text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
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
                if (e.Lv == 2 && open != null && (e.T.ToUniversalTime() - lastQuiet.ToUniversalTime()).TotalMinutes > 10) { open.To = lastQuiet; open.EndUnseen = true; r.Add(open); open = null; }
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
