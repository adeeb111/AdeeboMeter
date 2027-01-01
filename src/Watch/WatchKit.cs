// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== the Watch engine (PLAN-modes.md 1)
    // One set of rules for every "watch a far end" mode - Streaming now, Trading next, Gamer and Calls later: a sample of
    // the whole path every few seconds, a bad sample becomes part of a dip, each dip gets a verdict from the same evidence
    // (this PC / your Wi-Fi / your home network / your provider / the far end), and each session is kept 90 days as one
    // small record. Nothing here talks to the network: the modes measure, this judges and remembers.
    static class WatchKit
    {
        // one look at the whole path
        public sealed class Sample
        {
            public DateTime T; public double Router = double.NaN, Net = double.NaN, Far = double.NaN, Down = double.NaN, Cpu = double.NaN;
            public bool RouterLost, NetLost, FarLost, Wifi, NoProbe, Refused;   /* Refused: the host said nothing listens on that port (T167-2) */   /* NoProbe: the far end couldn't be tried (its name didn't resolve) - not a reply, not a loss */ public int Signal = -1; public string Busy = "";
            public long RouterId, NetId;   /* which ping this is (its time): one answer is looked at many times until the next, and it must count once. 0 = its own */
        }
        public sealed class Dip { public DateTime T; public int Secs; public string Blame = "", Evidence = ""; }
        public sealed class Session
        {
            public string Mode = "", What = "", Via = "", Far = ""; public DateTime Start, End; public double AvgDown = double.NaN, FarNormal = double.NaN;
            public List<Dip> Dips = new List<Dip>();
            public List<Dip> Pauses = new List<Dip>();   /* no video for a while with the service still connected: you paused, it had enough buffered, or it got stuck. Nothing here can tell which, so they are kept beside the dips and never counted as one */
            public List<float[]> Line = new List<float[]>();   /* one point a minute: minute index, download Mb/s, far ms (NaN as -1) */
            public TimeSpan Length { get { return End - Start; } }
            // a reader's own copy, taken under the writer's lock - never a list that grows while it's read (AM-CG-131/148)
            public Session Copy() { return new Session { Mode = Mode, What = What, Via = Via, Far = Far, Start = Start, End = End, AvgDown = AvgDown, FarNormal = FarNormal, Dips = Dips.ToList(), Pauses = Pauses.ToList(), Line = Line.Select(p => (float[])p.Clone()).ToList() }; }
            public Dictionary<string, int> Tally() { var d = Blames.ToDictionary(b => b, b => 0); foreach (var x in Dips) { int c; if (d.TryGetValue(x.Blame, out c)) d[x.Blame] = c + 1; } return d; }
        }
        public static readonly string[] Blames = { "pc", "wifi", "home", "provider", "far", "unsure" };
        // the 2-minute lesson that fits a verdict: { Learn topic id, what the link says }
        public static string[] Lesson(string blame, string mode)
        {
            switch (blame)
            {
                case "wifi": return new[] { "wifi", "Wi-Fi - why it drops and how to steady it" };
                case "pc": return new[] { "memory-pressure", "Why a PC gets too busy to keep up" };
                case "home": return new[] { "speed-vs-delay", "Speed vs delay - what a slow home network does" };
                case "far": return mode == "trade" ? new[] { "inv-connection", "What your connection means for trading" } : new[] { "cdn", "How streams reach you - and why a server gets slow" };
                default: return mode == "trade" ? new[] { "inv-connection", "What your connection means for trading" } : new[] { "stream-fault", "Whose fault is the buffering?" };
            }
        }
        public static string BlameName(string b, string farName)
        {
            switch (b)
            {
                case "pc": return "This PC";
                case "wifi": return "Your Wi-Fi";
                case "home": return "Your home network";
                case "provider": return "Your provider";
                case "far": return string.IsNullOrEmpty(farName) ? "The far end" : char.ToUpperInvariant(farName[0]) + farName.Substring(1);
                default: return "Not sure";
            }
        }

        // The verdict for one sample: null = fine. Earliest broken hop wins - a slow router makes everything after it slow
        // too, so it's never the provider's fault when the router itself is struggling.
        // A router too busy to answer a ping still passes traffic on: when something beyond it answers well, the way through it works.
        // netNormal: this line's own usual (NaN = not known) - satellite is always far over 250 ms, and that is no fault.
        public static string Judge(Sample s, double farNormal, double netNormal = double.NaN)
        {
            if (!double.IsNaN(s.Cpu) && s.Cpu >= 92) return "pc";
            double netMax = Math.Max(250, double.IsNaN(netNormal) ? 0 : netNormal * 2), farMax = Math.Max(150, (double.IsNaN(farNormal) ? 50 : farNormal) * 3);
            bool past = s.Net <= netMax || s.Far <= farMax, quick = s.Net <= 80 || s.Far <= 80;   /* NaN is neither */
            if (s.RouterLost && !past || s.Router > 80 && !quick) return s.Wifi ? "wifi" : "home";
            if (s.Wifi && s.Signal >= 0 && s.Signal < 30) return "wifi";
            if (s.NetLost || s.Net > netMax) return "provider";
            if (s.FarLost || s.Far > farMax) return "far";
            return null;
        }
        static string Cap(string t) { return string.IsNullOrEmpty(t) ? t : char.ToUpperInvariant(t[0]) + t.Substring(1); }
        public static string Evidence(Sample s, string blame, string farName)
        {
            Func<double, string> ms = v => double.IsNaN(v) ? "-" : v.ToString("0", CultureInfo.InvariantCulture) + " ms";
            string far = string.IsNullOrEmpty(farName) ? "the far end" : farName;
            switch (blame)
            {
                case "pc": return "Processor at " + s.Cpu.ToString("0", CultureInfo.InvariantCulture) + "%" + (s.Busy != "" ? " (" + s.Busy + ")" : "") + " - the PC itself was too busy.";
                case "wifi": return (s.RouterLost ? "Your router stopped answering" : s.Signal >= 0 && s.Signal < 30 ? "Wi-Fi signal fell to " + s.Signal + "%" : "Router answered in " + ms(s.Router)) + (s.Signal >= 0 ? " (signal " + s.Signal + "%)" : "") + " - the problem was before your router.";
                case "home": return (s.RouterLost ? "Your router stopped answering" : "Router answered in " + ms(s.Router)) + " on a cable - your home network or router.";
                case "provider": return (s.NetLost ? "The internet check lost a reply" : "Internet answered in " + ms(s.Net)) + (double.IsNaN(s.Router) ? "; your router wasn't measured, so it may be nearer home." : "; your router was fine (" + ms(s.Router) + ") - the problem was past your router.");   /* hunt 19 T12-6: an unmeasured hop is never "fine" */
                case "far": return (s.FarLost ? Cap(far) + " stopped answering" : Cap(far) + " answered in " + ms(s.Far)) + (double.IsNaN(s.Router) || double.IsNaN(s.Net) ? "; " + (double.IsNaN(s.Router) && double.IsNaN(s.Net) ? "your router and the internet weren't measured" : double.IsNaN(s.Router) ? "the internet was normal (" + ms(s.Net) + "), your router wasn't measured" : "your router was normal (" + ms(s.Router) + "), the internet wasn't measured") + "." : "; your router (" + ms(s.Router) + ") and the internet (" + ms(s.Net) + ") were normal.");
                default: return "Something was off but the evidence doesn't point one way.";
            }
        }

        // Bad samples close together become one dip; its verdict is the most common one inside it. One lost reply alone is
        // ordinary on any line: loss makes a dip when two pings or more went missing close together, or three within 5 minutes.
        public sealed class DipMaker
        {
            readonly List<Tuple<Sample, string>> run = new List<Tuple<Sample, string>>(), lone = new List<Tuple<Sample, string>>(); DateTime lastBad = DateTime.MinValue; const int LoneSec = 300;
            // the pings that went missing in it, each once; solid: something was measured bad, not only silent
            static List<string> Lost(List<Tuple<Sample, string>> l, out bool solid)
            {
                var ids = new List<string>(); solid = false; Func<long, Sample, string> id = (x, s) => (x != 0 ? x : s.T.Ticks).ToString(CultureInfo.InvariantCulture);
                foreach (var r in l)
                {
                    var s = r.Item1; bool any = false; if (r.Item2 == "pc") { solid = true; continue; }
                    if (r.Item2 == "far") { if (s.FarLost) { ids.Add("f" + id(0, s)); any = true; } }
                    else { if (s.NetLost && (r.Item2 == "provider" || s.RouterLost)) { ids.Add("n" + id(s.NetId, s)); any = true; } if (s.RouterLost && r.Item2 != "provider") { ids.Add("r" + id(s.RouterId, s)); any = true; } }
                    solid |= !any;
                }
                return ids.Distinct().ToList();
            }
            static bool Real(List<Tuple<Sample, string>> l, int atLeast) { bool solid; int n = Lost(l, out solid).Count; return solid || n >= atLeast; }
            public bool Seen { get { return run.Count > 0 && Real(run, 2); } }   /* the run going on now is more than one lost reply */
            public Dip Add(Sample s, string blame, int gapSec, string farName)
            {
                Dip done = null;
                if (blame != null)
                {
                    if (run.Count > 0 && ((s.T - lastBad).TotalSeconds > gapSec * 2.5 || s.T < lastBad)) done = Close(farName);   /* bug-hunt L-79: the clock going back closes the dip too */
                    run.Add(Tuple.Create(s, blame)); lastBad = s.T;
                }
                else if (run.Count > 0 && ((s.T - lastBad).TotalSeconds > gapSec * 2.5 || s.T < lastBad)) done = Close(farName);   /* bug-hunt L-79: the clock going back closes the dip too */
                return done;
            }
            public Dip Close(string farName)
            {
                if (run.Count == 0) return null; var l = run.ToList(); run.Clear(); bool solid, apart = false;
                if (!Real(l, 2))
                {
                    lone.AddRange(l); lone.RemoveAll(r => Math.Abs((lastBad - r.Item1.T).TotalSeconds) > LoneSec); if (!Real(lone, 3)) return null;
                    l = lone.OrderBy(r => r.Item1.T).ToList(); lone.Clear(); apart = true;
                }
                string b = l.GroupBy(r => r.Item2).OrderByDescending(gr => gr.Count()).ThenBy(gr => Array.IndexOf(Blames, gr.Key)).First().Key;
                var worst = l.Where(r => r.Item2 == b).Last().Item1; string ev = Evidence(worst, b, farName); int n = Lost(l.Where(r => r.Item2 == b).ToList(), out solid).Count(x => x[0] == (b == "provider" ? 'n' : b == "far" ? 'f' : 'r'));
                if (n > 1) { string many = n.ToString(CultureInfo.InvariantCulture) + " replies"; ev = ev.Replace(" lost a reply", " lost " + many); if (apart) ev = ev.Replace(" stopped answering", " missed " + many); }
                return new Dip { T = l[0].Item1.T, Secs = Math.Max(1, (int)(l[l.Count - 1].Item1.T - l[0].Item1.T).TotalSeconds), Blame = b, Evidence = ev };
            }
            public bool Open { get { return run.Count > 0; } }
        }

        // ---------- the 90-day store: one line per session in watch-YYYYMM.log next to History
        static readonly object k = new object(); static readonly char[] Semi = { ';' };
        static string FileOf(DateTime d) { return Path.Combine(History.Dir, "watch-" + d.ToString("yyyyMM", CultureInfo.InvariantCulture) + ".log"); }
        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Replace('|', '/').Replace('~', '-').Replace(';', ','); }
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.##", CultureInfo.InvariantCulture); }
        static double P(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        public static string Encode(Session s)
        {
            var sb = new StringBuilder();
            sb.Append("1\t").Append(Clean(s.Mode)).Append('\t').Append(Clean(s.What)).Append('\t').Append(Clean(s.Via)).Append('\t').Append(Clean(s.Far)).Append('\t')
              .Append(s.Start.ToString("o", CultureInfo.InvariantCulture)).Append('\t').Append(s.End.ToString("o", CultureInfo.InvariantCulture)).Append('\t')
              .Append(N(s.AvgDown)).Append('\t').Append(N(s.FarNormal)).Append('\t');
            sb.Append(string.Join(";", s.Dips.Select(d => d.T.ToString("o", CultureInfo.InvariantCulture) + "|" + d.Secs + "|" + d.Blame + "|" + Clean(d.Evidence)))).Append('\t');
            sb.Append(string.Join(";", s.Line.Select(p => p[0].ToString("0", CultureInfo.InvariantCulture) + "~" + p[1].ToString("0.#", CultureInfo.InvariantCulture) + "~" + p[2].ToString("0", CultureInfo.InvariantCulture))));
            if (s.Pauses.Count > 0) sb.Append('\t').Append(string.Join(";", s.Pauses.Select(d => d.T.ToString("o", CultureInfo.InvariantCulture) + "|" + d.Secs)));
            return sb.ToString();
        }
        // kept before pauses had their own place, and when one lost reply still made a dip
        static bool OldPause(Dip d) { return d.Blame == "unsure" && d.Evidence.StartsWith("no video arrived", StringComparison.Ordinal); }
        static bool OldLone(Dip d) { return d.Secs <= 1 && (d.Evidence.Contains(" lost a reply") || d.Evidence.Contains(" stopped answering")); }
        internal const string PauseSays = "Paused or buffered: no video arrived, and the service stayed connected.";
        public static Session Decode(string line)
        {
            var f = line.Split('\t'); if (f.Length < 11 || f[0] != "1") return null;
            DateTime a, b;
            if (!DateTime.TryParse(f[5], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out a) || !DateTime.TryParse(f[6], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out b)) return null;
            if (b < a) return null;   /* bug-hunt L-81: a record can't end before it starts */
            var s = new Session { Mode = f[1], What = f[2], Via = f[3], Far = f[4], Start = a, End = b, AvgDown = P(f[7]), FarNormal = P(f[8]) };
            foreach (var d in f[9].Split(Semi, StringSplitOptions.RemoveEmptyEntries).Take(2000))   /* bug-hunt L-80: capped, like the file's lines */
            {
                var p = d.Split('|'); DateTime t; int secs;
                if (p.Length < 4 || !DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) || !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out secs) || secs < 0) continue;
                var dip = new Dip { T = t, Secs = secs, Blame = Blames.Contains(p[2]) ? p[2] : "unsure", Evidence = p[3] };
                if (OldPause(dip)) { dip.Evidence = PauseSays; s.Pauses.Add(dip); } else if (!OldLone(dip)) s.Dips.Add(dip);
            }
            if (f.Length > 11) foreach (var d in f[11].Split(Semi, StringSplitOptions.RemoveEmptyEntries).Take(2000))
            {
                var p = d.Split('|'); DateTime t; int secs;
                if (p.Length >= 2 && DateTime.TryParse(p[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) && int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out secs) && secs >= 0) s.Pauses.Add(new Dip { T = t, Secs = secs, Blame = "unsure", Evidence = PauseSays });
            }
            foreach (var pt in f[10].Split(Semi, StringSplitOptions.RemoveEmptyEntries).Take(2000))
            {
                var p = pt.Split('~'); if (p.Length < 3) continue;
                s.Line.Add(new[] { (float)P(p[0]), (float)P(p[1]), (float)P(p[2]) });
            }
            return s;
        }
        public static void Save(Session s)
        {
            if (!Cfg.History) return;
            // bug-hunt L-82: the file is written under its own lock - a page asking for the cached list (lock k) never waits on the disk
            lock (fileLock)
                try { Directory.CreateDirectory(History.Dir); File.AppendAllText(FileOf(s.Start), Encode(s) + "\n"); Tidy(); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("watch store: " + e.Message); }
            lock (k) cacheAt = DateTime.MinValue;
        }
        static readonly object fileLock = new object();
        static List<Session> cache; static DateTime cacheAt; static volatile bool reading; public static long CacheVer;
        public static void Drop() { lock (k) cacheAt = DateTime.MinValue; }   /* stale, but the old list stays to show until the new one is read */
        // the last 90 days, newest first. Bug-hunt H-4: the pages ask on every paint, so the files (up to 4 x 5,000 lines) are
        // read on a background thread when the minute-old copy is stale - a paint only ever gets the copy it already has.
        // Until the first read lands that copy is empty; CacheVer moves when a new one is ready (the pages repaint on it).
        public static List<Session> Recent(string mode)
        {
            lock (k)
            {
                if ((cache == null || (DateTime.UtcNow - cacheAt).TotalSeconds > 60) && !reading)
                {
                    reading = true;
                    new Thread(() =>
                    {
                        var l = new List<Session>(); var from = DateTime.Now.AddDays(-90); bool whole = false;
                        try
                        {
                            if (Directory.Exists(History.Dir))
                                foreach (var f in Directory.GetFiles(History.Dir, "watch-*.log").OrderByDescending(x => x, StringComparer.Ordinal).Take(4))
                                    foreach (var line in File.ReadLines(f).Take(5000)) { var s = Decode(line); if (s != null && s.Start >= from) l.Add(s); }
                            whole = true;
                        }
                        catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("watch read: " + e.Message); }
                        finally { lock (k) { if (whole || cache == null) { cache = l.OrderByDescending(s => s.Start).ToList(); CacheVer++; } cacheAt = whole ? DateTime.UtcNow : DateTime.UtcNow.AddSeconds(-50); reading = false; } }   /* R2-148: a read that failed partway keeps the last whole list and tries again in 10 s */
                    }) { IsBackground = true, Name = "watch-read" }.Start();
                }
                return cache == null ? new List<Session>() : cache.Where(s => mode == null || s.Mode == mode).ToList();
            }
        }
        // for callers that need the records now and aren't on the window's thread (reports, the self-test)
        public static List<Session> RecentNow(string mode)
        {
            Recent(mode); for (int i = 0; i < 100 && reading; i++) Thread.Sleep(50);
            return Recent(mode);
        }
        static DateTime tidied;
        static void Tidy()
        {
            if ((DateTime.Now - tidied).TotalHours < 6) return; tidied = DateTime.Now;
            string keep = FileOf(DateTime.Now.AddDays(-92));
            foreach (var f in Directory.GetFiles(History.Dir, "watch-*.log"))
                if (string.CompareOrdinal(f, keep) < 0) try { File.Delete(f); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }

        // ---------- what the records say over time: the hour-by-weekday grid and the monthly report
        public static int[,] DipGrid(IEnumerable<Session> ss)
        {
            var g = new int[7, 24];
            foreach (var s in ss) foreach (var d in s.Dips) g[(int)d.T.DayOfWeek, d.T.Hour]++;
            return g;
        }
        public static string MonthReport(List<Session> all, DateTime month, string mode)
        {
            var ss = all.Where(s => s.Start.Year == month.Year && s.Start.Month == month.Month).ToList();
            double hours = ss.Sum(s => s.Length.TotalHours); var dips = ss.SelectMany(s => s.Dips).ToList();
            int past = dips.Count(d => d.Blame == "provider" || d.Blame == "far");
            var sb = new StringBuilder();
            sb.AppendLine(month.ToString("MMMM yyyy", CultureInfo.InvariantCulture) + " - " + mode + " report from AdeeboMeter (measured on my PC)");
            sb.AppendLine(hours.ToString("0.#", CultureInfo.CurrentCulture) + " h watched, " + dips.Count + " dips, " + dips.Count(d => d.Blame == "provider") + " beyond my router (router replies normal, internet check failing), " + dips.Count(d => d.Blame == "far") + " at the service's own servers, " + dips.Count(d => d.Blame == "wifi" || d.Blame == "home" || d.Blame == "pc") + " in my home or PC.");
            if (dips.Count > 0)
            {
                var worst = dips.GroupBy(d => d.T.Hour).OrderByDescending(gr => gr.Count()).First().Key;
                sb.AppendLine("Most dips around " + worst.ToString("00", CultureInfo.InvariantCulture) + ":00.");
                sb.AppendLine();
                var prov = dips.Where(x => x.Blame == "provider").OrderBy(x => x.T).ToList();   /* 19 Dec (T113-1): every provider dip - the report is the evidence */
                foreach (var d in prov.Take(500))
                    sb.AppendLine(d.T.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "  " + d.Secs + " s  " + d.Evidence);
                if (prov.Count > 500) sb.AppendLine("...and " + (prov.Count - 500) + " more (the History page has them all).");
            }
            int rests = ss.Sum(s => s.Pauses.Count); if (rests > 0) sb.AppendLine(rests + (rests == 1 ? " time" : " times") + " no video arrived for a while: paused or buffered, not counted as a dip.");
            if (past == 0 && dips.Count == 0) sb.AppendLine("No dips this month.");
            return sb.ToString();
        }
    }
}
