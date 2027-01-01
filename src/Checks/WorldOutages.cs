// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet › World outages (1.1.8, Adeeb 2 Dec): the world's internet outages next to what this PC saw - kept apart, so you know which
// is which - and a comparison of the connections this PC has used.
//   The world: adeebometer.com's Live service (/outages) - IODA's public outage events (Georgia Tech) for whole countries and
//   single networks over the last 24 hours, and the big services' own status pages. Fetched ONLY when you press Refresh, and
//   only with Settings › Privacy & online lookups › Outage map on. Nothing about this PC goes with the request: "your
//   provider" and "your country" are matched here, on the PC. The last answer is kept (outages-last.json) and each refresh
//   leaves one line in outages-log.txt, so the page opens on the previous look and you can see earlier ones.
//   Compare: History's own minutes, grouped by network and how the PC reached it (Wi-Fi or cable, VPN or not).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    static class WorldOutages
    {
        public const string Url = "https://adeebometer-live.orkoadeeb.workers.dev/outages";
        public sealed class Ev { public string Code = "", Name = ""; public DateTime Start; public int Min, Score; public DateTime End { get { return Start.AddMinutes(Math.Max(1, Min)); } } }
        public sealed class Svc { public string Name = "", Ind = "", Desc = ""; }
        public sealed class Snap { public DateTime At, Fetched; /* At: the server's time; Fetched: this PC's clock when it came */ public List<Ev> Countries = new List<Ev>(), Nets = new List<Ev>(); public List<Svc> Services = new List<Svc>(); public List<Ev> Odd = new List<Ev>(), OddNets = new List<Ev>();   /* left out, see SameMinute */ }
        static string LastFile { get { return Path.Combine(Program.DataDir, "outages-last.json"); } }
        static string LogFile { get { return Path.Combine(Program.DataDir, "outages-log.txt"); } }
        public static bool Allowed { get { return Cfg.OutMap && !Policy.NoOnline; } }

        static object P(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        static string S(object o, string k) { var v = P(o, k); return v == null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture); }
        static double D(object o, string k) { double v; return double.TryParse(S(o, k), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static DateTime FromUnix(double s) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(s).ToLocalTime(); }
        static List<Ev> Evs(object block)
        {
            var l = new List<Ev>(); var list = P(block, "list") as List<object>; if (list == null) return l;
            var seenEv = new HashSet<string>(StringComparer.Ordinal);   /* 19 Dec (T131-2): one event per code and start */
            foreach (var o in list.Take(1000))
            {
                if (!seenEv.Add(S(o, "c") + "|" + S(o, "s"))) continue;
                double st = D(o, "s"); if (!(st > 0 && st < 4e9)) continue;   /* r119: a time past what a date holds threw out of Parse */
                l.Add(new Ev { Code = Draw.Trunc(S(o, "c"), 12), Name = Draw.Trunc(S(o, "n"), 80), Start = FromUnix(st), Min = (int)Math.Min(100000, Math.Max(0, D(o, "m"))), Score = (int)Math.Min(int.MaxValue, Math.Max(0, D(o, "sc"))) });
            }
            return l;
        }
        // 30 Dec 2026: 57 countries "went down" in one and the same minute. That is the source's measuring that failed, not the countries: a real
        // cause, even a cut sea cable, reaches them minutes apart. For these nothing is known - they are neither out nor fine
        public const int SameMinuteMost = 20;
        internal static List<Ev> SameMinute(List<Ev> l) { return l.GroupBy(e => e.Start).Where(q => q.Select(e => e.Code).Distinct().Count() >= SameMinuteMost).SelectMany(q => q).ToList(); }
        // the Live service's answer; null when it isn't one (a portal page, a damaged file)
        public static Snap Parse(string json)
        {
            var o = Json.Parse(json ?? "") as Dictionary<string, object>; if (o == null || P(o, "countries") == null) return null;
            if (P(P(o, "countries"), "list") as List<object> == null || P(o, "error") != null) return null;   /* final check M-2: an answer without its list (an error) is not "no outages" */
            var s = new Snap { At = D(o, "at") > 0 && D(o, "at") < 4e12 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(D(o, "at")).ToLocalTime() : DateTime.Now, Countries = Evs(P(o, "countries")), Nets = Evs(P(o, "nets")) };
            s.Odd = SameMinute(s.Countries); s.Countries = s.Countries.Except(s.Odd).ToList(); var bad = new HashSet<DateTime>(s.Odd.Select(e => e.Start)); s.OddNets = s.Nets.Where(e => bad.Contains(e.Start)).ToList(); s.Nets = s.Nets.Except(s.OddNets).ToList();   /* the networks of that same moment came from the same fault */
            s.Fetched = s.At;   /* the callers set this PC's own time of the fetch */
            var sv = P(o, "services") as List<object>;
            if (sv != null) foreach (var x in sv.Take(60)) if (!s.Services.Any(z => z.Name == Draw.Trunc(S(x, "n"), 60))) s.Services.Add(new Svc { Name = Draw.Trunc(S(x, "n"), 60), Ind = Draw.Trunc(S(x, "i"), 20), Desc = Draw.Trunc(S(x, "d"), 120) });
            return s;
        }
        static readonly object k = new object(); static Snap last; static bool lastRead;
        // the kept answer from the last Refresh (read from disk once)
        public static Snap Last()
        {
            lock (k)
            {
                if (lastRead) return last; lastRead = true;
                try { if (File.Exists(LastFile) && new FileInfo(LastFile).Length < 4000000) { last = Parse(File.ReadAllText(LastFile)); if (last != null) last.Fetched = File.GetLastWriteTime(LastFile); } }
                catch (IOException e) { Program.Log("outages: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("outages: " + e.Message); }
                return last;
            }
        }
        // Refresh: one request to the Live service. Returns "" when it worked, otherwise why not (the kept answer stays).
        public static string Refresh(string myAsn, string myCc)
        {
            if (Policy.NoOnline) return L.T("Your IT team turned online lookups off.");
            if (!Cfg.OutMap) return L.T("Turn on Outage map in Settings › Privacy & online lookups first.");
            string j;
            try { j = HttpSmall.Get(Url, 4000); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return L.T("Couldn't reach the outage list:") + " " + Draw.Trunc(e.Message, 80); }
            var s = Parse(j); if (s == null) return L.T("The outage list didn't look right - kept the last one.");
            s.Fetched = DateTime.Now;
            lock (k) { last = s; lastRead = true; }
            try
            {
                SafeFile.WriteText(LastFile, j);
                var lines = File.Exists(LogFile) ? File.ReadAllLines(LogFile).ToList() : new List<string>();
                lines.Add(DateTime.Now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture) + "\t" + s.Countries.Count + "\t" + s.Nets.Count + "\t" + s.Services.Count + "\t" + (MineAt(s.Nets, myAsn, DateTime.Now, DateTime.Now, s.Fetched) != null ? "provider" : "") + "\t" + (MineAt(s.Countries, myCc, DateTime.Now, DateTime.Now, s.Fetched) != null ? "country" : "")   /* final check M-3: only what's running now */);
                if (lines.Count > 300) lines = lines.Skip(lines.Count - 300).ToList();
                SafeFile.WriteText(LogFile, string.Concat(lines.Select(l => l + "\r\n"))); lock (k) logCache = null;
            }
            catch (IOException e) { Program.Log("outages: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("outages: " + e.Message); }
            return "";
        }
        public sealed class LogLine { public DateTime At; public int Countries, Nets, Services; public bool Provider, Country; }
        // review 2 Dec: the Map tab paints this - read once, again only after a Refresh wrote a line
        static List<LogLine> logCache; static int logCacheN;
        internal static void ForgetLog() { Store.Delete("outages-log.txt"); lock (k) logCache = null; }
        public static List<LogLine> Log(int n)
        {
            lock (k) if (logCache != null && logCacheN == n) return logCache;
            bool failed; var r = LogRead(n, out failed); if (!failed) lock (k) { logCache = r; logCacheN = n; } return r;   /* 19 Dec (T63-2): a read that failed isn't kept as the answer - the next paint reads again */
        }
        static List<LogLine> LogRead(int n) { bool failed; return LogRead(n, out failed); }
        static List<LogLine> LogRead(int n, out bool failed)
        {
            var o = new List<LogLine>(); failed = false;
            try
            {
                if (!File.Exists(LogFile)) return o;
                foreach (var l in File.ReadAllLines(LogFile).Reverse().Take(n))
                {
                    var f = l.Split('\t'); DateTime t; int a, b, c;
                    if (f.Length < 6 || !DateTime.TryParseExact(f[0], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || !int.TryParse(f[1], out a) || !int.TryParse(f[2], out b) || !int.TryParse(f[3], out c)) continue;
                    o.Add(new LogLine { At = t, Countries = a, Nets = b, Services = c, Provider = f[4] == "provider", Country = f[5] == "country" });
                }
            }
            catch (IOException) { failed = true; } catch (UnauthorizedAccessException) { failed = true; }
            return o;
        }
        // your provider's (or country's) strongest event in a list; null when it isn't there
        public static Ev Mine(List<Ev> l, string code)
        {
            if (l == null || string.IsNullOrEmpty(code)) return null; string c = code.Trim();
            if (c.Length > 2 && c.StartsWith("AS", StringComparison.OrdinalIgnoreCase) && char.IsDigit(c[2])) c = c.Substring(2);   /* "AS577" -> 577; never the country codes AS and SA */
            return l.Where(e => !string.IsNullOrEmpty(e.Code)).Where(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase) || e.Code == c).OrderByDescending(e => e.Score).FirstOrDefault();
        }
        // the same, only events that overlap [from, to] - now, or the outage this PC is in - never anything else from the last 24 h.
        // An event still running when the list was fetched (its end is the fetch) counts as still running for 2 hours after it.
        public static Ev MineAt(List<Ev> l, string code, DateTime from, DateTime to, DateTime fetched)
        {
            if (l == null) return null;
            return Mine(l.Where(e => Overlaps(e, from, to, fetched)).ToList(), code);
        }
        internal static bool Overlaps(Ev e, DateTime from, DateTime to, DateTime fetched)
        {
            DateTime end = e.End;
            if (end >= fetched.AddMinutes(-20) && (to - fetched).TotalHours < 2 && end < to) end = to;
            return e.Start <= to.AddMinutes(10) && end >= from.AddMinutes(-10);
        }
        // your provider's network number, as My internet last drew it for this network (no lookup of its own)
        // kept a minute per network: the Outages page asks on every paint, and this reads and parses a saved file (potato PCs)
        static string asnKey = "", asnVal = "", ccVal = ""; static DateTime asnAt = DateTime.MinValue;
        // review 2 Dec: pages ask while painting - they get what's known (worked out on a worker); a background caller waits
        public static string MyAsn(Monitor m) { Saved(m, NotUi()); lock (k) return asnVal; }
        // your country (Here.cs): the clock and Windows' country setting lead; where My internet found your address listed only helps
        // when it agrees with them (26 Dec: a shared address moved someone in Bangladesh to Canada, the UK and Australia)
        public static string MyCountry(Monitor m) { Saved(m, NotUi()); string c; lock (k) c = ccVal; return Here.Country(c); }
        // only when My internet has placed your address: this one can lead a verdict (Decide)
        public static string MyCountrySaved(Monitor m) { Saved(m, NotUi()); string c; lock (k) c = ccVal; return c != "" ? Here.Country(c) : ""; }
        static bool NotUi() { return !System.Windows.Forms.Application.MessageLoop; }   /* only the window's thread runs a message loop (--report's main thread waits too) */
        static int working; public static int Seen;   /* goes up when the provider or country is known: the Outages page redraws */
        static void Saved(Monitor m, bool wait)
        {
            string net = Brain.NetKey ?? ""; lock (k) if (net == asnKey && (DateTime.UtcNow - asnAt).TotalSeconds < 60) return;
            if (!wait)
            {
                if (System.Threading.Interlocked.Exchange(ref working, 1) == 1) return;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { Read(net); } finally { System.Threading.Interlocked.Exchange(ref working, 0); } });
                return;
            }
            Read(net);
        }
        static void Read(string net)
        {
            string v = "", cc = "";
            try
            {
                var w = WorldChain.SavedRaw(net);
                if (w != null) { var o = Json.Parse(w) as Dictionary<string, object>; v = S(P(o, "isp"), "asn"); var me = P(o, "me"); cc = HomeCc(S(me, "label"), S(me, "cc")); }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            lock (k) { asnKey = net; asnVal = v; ccVal = cc; asnAt = DateTime.UtcNow; } System.Threading.Interlocked.Increment(ref Seen);
        }
        internal static string HomeCc(string label, string cc) { return label.StartsWith("You", StringComparison.Ordinal) && cc != null && cc.Length == 2 ? cc.ToUpperInvariant() : ""; }
        public static string MyCountry() { return Here.Country(""); }

        // ================================================================== Compare my connections (from History)
        public sealed class Conn { public string Key = "", Label = "", Link = ""; public int Minutes, Fine, Dropouts, LossN, Judged = -1;   /* Judged: minutes with a level 0-2; -1 = a kept list from before it was counted */ public double DelayMs = double.NaN, Loss = double.NaN, TopMbps = double.NaN; public List<double> D = new List<double>(); }
        public static List<Conn> Compare(int days)
        {
            var by = new Dictionary<string, Conn>(StringComparer.Ordinal);
            for (int i = 0; i < days; i++)
            {
                var d = History.Load(DateTime.Today.AddDays(-i)); bool down = false; string downKey = "";
                for (int r = 0; r < d.M.Count; r++)
                {
                    string net = r < d.Net.Count ? d.Net[r] : "", link = r < d.Link.Count ? d.Link[r] : ""; if (net == "" || net == "offline") continue;
                    string key = net + "|" + link; Conn c; if (!by.TryGetValue(key, out c)) by[key] = c = new Conn { Key = net, Link = link };
                    var row = d.M[r]; c.Minutes++; if (c.Judged < 0) c.Judged = 0; if (row[1] >= 0 && row[1] <= 2) c.Judged++; if (row[1] == 0) c.Fine++;
                    if (!double.IsNaN(row[6])) c.D.Add(row[6]);
                    if (!double.IsNaN(row[11])) { c.Loss = double.IsNaN(c.Loss) ? row[11] : c.Loss + row[11]; c.LossN++; }   /* 19 Dec (T18-5): averaged over the minutes that measured it */
                    if (!double.IsNaN(row[13])) { double mbps = row[13] * 8 / 60; if (double.IsNaN(c.TopMbps) || mbps > c.TopMbps) c.TopMbps = mbps; }
                    bool off = !double.IsNaN(row[11]) && row[11] >= 50 || double.IsNaN(row[6]) && !double.IsNaN(row[5]);
                    if (off && !(down && downKey == key)) c.Dropouts++; down = off; downKey = key;
                }
            }
            var o = by.Values.Where(c => c.Minutes >= 30).ToList();
            foreach (var c in o)
            {
                if (c.D.Count > 0) c.DelayMs = Ring.Middle(c.D.ToArray());   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
                if (!double.IsNaN(c.Loss)) c.Loss /= Math.Max(1, c.LossN);
                c.Label = Usage.LabelOf(c.Key); c.D = null;
            }
            return o.OrderByDescending(c => c.Minutes).Take(6).ToList();
        }
        // the share of fine minutes among those judged: a minute nothing could be said about is neither fine nor rough. NaN = none judged
        internal static double Steady(Conn c) { int n = c.Judged < 0 ? c.Minutes : c.Judged; return n <= 0 ? double.NaN : 100.0 * c.Fine / n; }
        // the short line under a connection: the best one for calls and games, what a VPN adds, or how steady it is
        public static string Verdict(Conn c, List<Conn> all)
        {
            var best = all.Where(x => !double.IsNaN(x.DelayMs) && x.Minutes >= 60 && (x.Judged < 0 || x.Judged >= 60)).OrderByDescending(x => Steady(x)).ThenBy(x => x.DelayMs).FirstOrDefault();
            if (c == best && all.Count > 1 && Steady(c) >= 95) return "Best for calls and games";   /* T18-5: the least bad of bad connections isn't "best for calls" */
            if (c.Link.EndsWith("v", StringComparison.Ordinal)) { var plain = all.FirstOrDefault(x => x.Key == c.Key && x.Link == c.Link.TrimEnd('v')); if (plain != null && !double.IsNaN(plain.DelayMs) && !double.IsNaN(c.DelayMs)) return string.Format(L.T("The VPN adds {0} ms"), Math.Max(0, Math.Round(c.DelayMs - plain.DelayMs))); }
            double steady = Steady(c); if (double.IsNaN(steady)) return "Couldn't tell";
            return steady >= 95 ? "Steady" : steady >= 80 ? "Mostly steady" : "Often unsteady";
        }
    }
}
