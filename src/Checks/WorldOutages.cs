// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Check › Outages (1.1.8, Adeeb 2 Dec): the world's internet outages next to what this PC saw - kept apart, so you know which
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
        public sealed class Snap { public DateTime At; public List<Ev> Countries = new List<Ev>(), Nets = new List<Ev>(); public List<Svc> Services = new List<Svc>(); }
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
            foreach (var o in list.Take(1000))
            {
                double st = D(o, "s"); if (st <= 0) continue;
                l.Add(new Ev { Code = Draw.Trunc(S(o, "c"), 12), Name = Draw.Trunc(S(o, "n"), 80), Start = FromUnix(st), Min = (int)Math.Min(100000, Math.Max(0, D(o, "m"))), Score = (int)Math.Min(int.MaxValue, Math.Max(0, D(o, "sc"))) });
            }
            return l;
        }
        // the Live service's answer; null when it isn't one (a portal page, a damaged file)
        public static Snap Parse(string json)
        {
            var o = Json.Parse(json ?? "") as Dictionary<string, object>; if (o == null || P(o, "countries") == null) return null;
            var s = new Snap { At = D(o, "at") > 0 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(D(o, "at")).ToLocalTime() : DateTime.Now, Countries = Evs(P(o, "countries")), Nets = Evs(P(o, "nets")) };
            var sv = P(o, "services") as List<object>;
            if (sv != null) foreach (var x in sv.Take(60)) s.Services.Add(new Svc { Name = Draw.Trunc(S(x, "n"), 60), Ind = Draw.Trunc(S(x, "i"), 20), Desc = Draw.Trunc(S(x, "d"), 120) });
            return s;
        }
        static readonly object k = new object(); static Snap last; static bool lastRead;
        // the kept answer from the last Refresh (read from disk once)
        public static Snap Last()
        {
            lock (k)
            {
                if (lastRead) return last; lastRead = true;
                try { if (File.Exists(LastFile) && new FileInfo(LastFile).Length < 4000000) last = Parse(File.ReadAllText(LastFile)); }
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
            lock (k) { last = s; lastRead = true; }
            try
            {
                SafeFile.WriteText(LastFile, j);
                var lines = File.Exists(LogFile) ? File.ReadAllLines(LogFile).ToList() : new List<string>();
                lines.Add(DateTime.Now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture) + "\t" + s.Countries.Count + "\t" + s.Nets.Count + "\t" + s.Services.Count + "\t" + (Mine(s.Nets, myAsn) != null ? "provider" : "") + "\t" + (Mine(s.Countries, myCc) != null ? "country" : ""));
                if (lines.Count > 300) lines = lines.Skip(lines.Count - 300).ToList();
                SafeFile.WriteText(LogFile, string.Concat(lines.Select(l => l + "\r\n")));
            }
            catch (IOException e) { Program.Log("outages: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("outages: " + e.Message); }
            return "";
        }
        public sealed class LogLine { public DateTime At; public int Countries, Nets, Services; public bool Provider, Country; }
        public static List<LogLine> Log(int n)
        {
            var o = new List<LogLine>();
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
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return o;
        }
        // your provider's (or country's) strongest event in a list; null when it isn't there
        public static Ev Mine(List<Ev> l, string code)
        {
            if (l == null || string.IsNullOrEmpty(code)) return null; string c = code.Trim().TrimStart('A', 'S', 'a', 's');
            return l.Where(e => e.Code.Equals(code, StringComparison.OrdinalIgnoreCase) || e.Code == c).OrderByDescending(e => e.Score).FirstOrDefault();
        }
        // your provider's network number, as My internet last drew it for this network (no lookup of its own)
        // kept a minute per network: the Outages page asks on every paint, and this reads and parses a saved file (potato PCs)
        static string asnKey = "", asnVal = ""; static DateTime asnAt = DateTime.MinValue;
        public static string MyAsn(Monitor m)
        {
            string net = Brain.NetKey ?? ""; lock (k) if (net == asnKey && (DateTime.UtcNow - asnAt).TotalSeconds < 60) return asnVal;
            string v = "";
            try { var w = WorldChain.Saved(m, net); if (w != null) { var o = Json.Parse(w) as Dictionary<string, object>; v = S(P(o, "isp"), "asn"); } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            lock (k) { asnKey = net; asnVal = v; asnAt = DateTime.UtcNow; }
            return v;
        }
        public static string MyCountry() { try { return new RegionInfo(CultureInfo.CurrentCulture.Name).TwoLetterISORegionName; } catch (ArgumentException) { try { return RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { return ""; } } }

        // ================================================================== Compare my connections (from History)
        public sealed class Conn { public string Key = "", Label = "", Link = ""; public int Minutes, Fine, Dropouts; public double DelayMs = double.NaN, Loss = double.NaN, TopMbps = double.NaN; public List<double> D = new List<double>(); }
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
                    var row = d.M[r]; c.Minutes++; if (row[1] == 0) c.Fine++;
                    if (!double.IsNaN(row[6])) c.D.Add(row[6]);
                    if (!double.IsNaN(row[11])) c.Loss = double.IsNaN(c.Loss) ? row[11] : c.Loss + row[11];
                    if (!double.IsNaN(row[13])) { double mbps = row[13] * 8 / 60; if (double.IsNaN(c.TopMbps) || mbps > c.TopMbps) c.TopMbps = mbps; }
                    bool off = !double.IsNaN(row[11]) && row[11] >= 50 || double.IsNaN(row[6]) && !double.IsNaN(row[5]);
                    if (off && !(down && downKey == key)) c.Dropouts++; down = off; downKey = key;
                }
            }
            var o = by.Values.Where(c => c.Minutes >= 30).ToList();
            foreach (var c in o)
            {
                if (c.D.Count > 0) { var s = c.D.OrderBy(v => v).ToList(); c.DelayMs = s[s.Count / 2]; }
                if (!double.IsNaN(c.Loss)) c.Loss /= c.Minutes;
                c.Label = Usage.LabelOf(c.Key); c.D = null;
            }
            return o.OrderByDescending(c => c.Minutes).Take(6).ToList();
        }
        // the short line under a connection: the best one for calls and games, what a VPN adds, or how steady it is
        public static string Verdict(Conn c, List<Conn> all)
        {
            var best = all.Where(x => !double.IsNaN(x.DelayMs) && x.Minutes >= 60).OrderByDescending(x => x.Fine * 1.0 / Math.Max(1, x.Minutes)).ThenBy(x => x.DelayMs).FirstOrDefault();
            if (c == best && all.Count > 1) return "Best for calls and games";
            if (c.Link.EndsWith("v", StringComparison.Ordinal)) { var plain = all.FirstOrDefault(x => x.Key == c.Key && x.Link == c.Link.TrimEnd('v')); if (plain != null && !double.IsNaN(plain.DelayMs) && !double.IsNaN(c.DelayMs)) return string.Format(L.T("The VPN adds {0} ms"), Math.Max(0, Math.Round(c.DelayMs - plain.DelayMs))); }
            double steady = c.Fine * 100.0 / Math.Max(1, c.Minutes);
            return steady >= 95 ? "Steady" : steady >= 80 ? "Mostly steady" : "Often unsteady";
        }
    }
}
