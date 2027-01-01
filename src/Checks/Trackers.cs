// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Is this site a tracker, and what does your DNS block? (the Privacy page, 1 Jan 2027). Nothing is blocked here.
//   1. your own exceptions come first (trackers.txt)
//   2. then a short built-in list of well-known ad and analytics names (ours, written by hand)
//   3. then, only when you turn it on, HaGeZi's public "Light" list (GPL-3.0). It isn't part of AdeeboMeter and isn't shared
//      on by it: your PC gets it from its authors once a week, and it is read from disk for each question, never kept in memory
// The DNS test asks only your own DNS server, only when you press it. It says "blocks" when it saw a block, "doesn't" when every
// name came through, and "couldn't tell" for the rest - a filter that doesn't know a test name is not proof of no filter.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace AdeeboMeter
{
    static class Trackers
    {
        public const string Url = "https://raw.githubusercontent.com/hagezi/dns-blocklists/main/wildcard/light-onlydomains.txt";
        internal const string MineFile = "trackers.txt";
        public static string ListFile { get { return Path.Combine(Program.DataDir, "lists", "trackers-light.txt"); } }
        public static bool Applies { get { return Cfg.TrackList && !Policy.NoOnline; } }
        // name, whose it is, what it does
        internal static readonly string[][] Built = {
            new[] { "doubleclick.net", "Google", "ads" }, new[] { "googlesyndication.com", "Google", "ads" }, new[] { "googleadservices.com", "Google", "ads" }, new[] { "google-analytics.com", "Google", "analytics" }, new[] { "googletagmanager.com", "Google", "analytics" },
            new[] { "app-measurement.com", "Google", "analytics" }, new[] { "crashlytics.com", "Google", "analytics" }, new[] { "connect.facebook.net", "Meta", "ads" }, new[] { "adnxs.com", "Microsoft", "ads" }, new[] { "clarity.ms", "Microsoft", "analytics" }, new[] { "bat.bing.com", "Microsoft", "ads" },
            new[] { "amazon-adsystem.com", "Amazon", "ads" }, new[] { "scorecardresearch.com", "Comscore", "analytics" }, new[] { "criteo.com", "Criteo", "ads" }, new[] { "criteo.net", "Criteo", "ads" }, new[] { "taboola.com", "Taboola", "ads" }, new[] { "outbrain.com", "Outbrain", "ads" },
            new[] { "rubiconproject.com", "Magnite", "ads" }, new[] { "pubmatic.com", "PubMatic", "ads" }, new[] { "openx.net", "OpenX", "ads" }, new[] { "casalemedia.com", "Index Exchange", "ads" }, new[] { "adsrvr.org", "The Trade Desk", "ads" }, new[] { "hotjar.com", "Hotjar", "analytics" },
            new[] { "mixpanel.com", "Mixpanel", "analytics" }, new[] { "amplitude.com", "Amplitude", "analytics" }, new[] { "segment.io", "Twilio Segment", "analytics" }, new[] { "fullstory.com", "FullStory", "analytics" }, new[] { "mouseflow.com", "Mouseflow", "analytics" },
            new[] { "omtrdc.net", "Adobe", "analytics" }, new[] { "demdex.net", "Adobe", "analytics" }, new[] { "everesttech.net", "Adobe", "ads" }, new[] { "quantserve.com", "Quantcast", "analytics" }, new[] { "chartbeat.net", "Chartbeat", "analytics" }, new[] { "moatads.com", "Oracle", "ads" },
            new[] { "bluekai.com", "Oracle", "ads" }, new[] { "krxd.net", "Salesforce", "analytics" }, new[] { "appsflyer.com", "AppsFlyer", "analytics" }, new[] { "adjust.com", "Adjust", "analytics" }, new[] { "branch.io", "Branch", "analytics" }, new[] { "applovin.com", "AppLovin", "ads" },
            new[] { "flurry.com", "Flurry", "analytics" }, new[] { "ads-twitter.com", "X", "ads" }, new[] { "analytics.tiktok.com", "TikTok", "analytics" }, new[] { "ads.linkedin.com", "LinkedIn", "ads" }, new[] { "mc.yandex.ru", "Yandex", "analytics" } };

        public sealed class Answer { public string Host = "", Rule = "", From = "", Owner = "", Kind = ""; public int Is = -1; /* 1 yes, 0 on no list, 2 you said no, -1 not a site name */ public bool List; public DateTime At; }

        // "https://www.Example.com/x?y" -> "www.example.com"; "" when it isn't a site's name
        internal static string Host(string s)
        {
            s = (s ?? "").Trim(); int i = s.IndexOf("://", StringComparison.Ordinal); if (i >= 0) s = s.Substring(i + 3); i = s.IndexOfAny(new[] { '/', '?', '#' }); if (i >= 0) s = s.Substring(0, i);
            i = s.LastIndexOf('@'); if (i >= 0) s = s.Substring(i + 1); i = s.IndexOf(':'); if (i >= 0) s = s.Substring(0, i); s = s.Trim().Trim('.'); if (s.Length == 0 || s.Length > 253) return "";
            try { s = new IdnMapping().GetAscii(s).ToLowerInvariant(); } catch (ArgumentException) { return ""; }
            IPAddress ip; if (s.IndexOf('.') < 0 || IPAddress.TryParse(s, out ip)) return ""; return s.All(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-' || c == '.' || c == '_') && s.IndexOf("..", StringComparison.Ordinal) < 0 ? s : "";
        }
        // a name and the names above it: a.b.example.com, b.example.com, example.com
        internal static List<string> Ups(string host) { var o = new List<string>(); while (host.IndexOf('.') > 0) { o.Add(host); host = host.Substring(host.IndexOf('.') + 1); } return o; }

        // ---------------------------------------------------------------- your exceptions: name -> true (a tracker) or false (not one)
        static Dictionary<string, bool> mine; static readonly object k = new object(); public static volatile int Ver;
        static Dictionary<string, bool> MineMap() { lock (k) { if (mine == null) { mine = new Dictionary<string, bool>(StringComparer.Ordinal); if (!SelfTest.Running) foreach (var r in Store.Read(MineFile, 500)) if (r.Length >= 2 && r[0] != "") mine[r[0]] = r[1] == "1"; } return mine; } }
        public static List<KeyValuePair<string, bool>> Mine() { lock (k) return MineMap().OrderBy(z => z.Key, StringComparer.Ordinal).ToList(); }
        public static void Set(string host, bool? tracker)
        {
            host = Host(host); if (host == "") return;
            lock (k) { var m = MineMap(); if (!tracker.HasValue) m.Remove(host); else if (m.ContainsKey(host) || m.Count < 500) m[host] = tracker.Value; if (!SelfTest.Running) Store.Write(MineFile, m.Select(z => new[] { z.Key, z.Value ? "1" : "0" })); } Ver++;
        }
        internal static void TestReset() { lock (k) mine = null; }

        public static Answer Check(string typed)
        {
            var a = new Answer { Host = Host(typed) }; if (a.Host == "") return a; var ups = Ups(a.Host); a.List = HaveList(out a.At); a.Is = 0;
            lock (k) foreach (var u in ups) { bool t; if (MineMap().TryGetValue(u, out t)) { a.Is = t ? 1 : 2; a.Rule = u; a.From = "you"; return a; } }
            foreach (var u in ups) { var b = Built.FirstOrDefault(z => z[0] == u); if (b != null) { a.Is = 1; a.Rule = u; a.Owner = b[1]; a.Kind = b[2]; a.From = "built"; return a; } }
            if (a.List) { var hit = InList(ups); if (hit.Count > 0) { a.Is = 1; a.Rule = ups.First(u => hit.Contains(u)); a.From = "list"; } }
            return a;
        }
        // many names at once (the watcher): host -> the name that matched. One pass over the file
        public static Dictionary<string, string> Known(IEnumerable<string> hosts)
        {
            var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var left = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase); DateTime at;
            foreach (var h0 in hosts)
            {
                string h = Host(h0); if (h == "") continue; var ups = Ups(h); bool done = false;
                lock (k) foreach (var u in ups) { bool t; if (MineMap().TryGetValue(u, out t)) { if (t) o[h0] = u; done = true; break; } }
                if (!done) { var b = ups.FirstOrDefault(u => Built.Any(z => z[0] == u)); if (b != null) { o[h0] = b; done = true; } } if (!done) left[h0] = ups;
            }
            if (left.Count > 0 && HaveList(out at)) { var hit = InList(left.Values.SelectMany(z => z)); foreach (var l in left) { var u = l.Value.FirstOrDefault(z => hit.Contains(z)); if (u != null) o[l.Key] = u; } }
            return o;
        }
        static HashSet<string> InList(IEnumerable<string> names)
        {
            var want = new HashSet<string>(names, StringComparer.Ordinal); var hit = new HashSet<string>(StringComparer.Ordinal);
            try { foreach (var line in File.ReadLines(ListFile)) if (line.Length > 0 && line[0] != '#' && want.Contains(line)) { hit.Add(line); if (hit.Count == want.Count) break; } }
            catch (IOException e) { Program.Log("tracker list: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("tracker list: " + e.Message); }
            return hit;
        }

        // ---------------------------------------------------------------- the list you can turn on
        public static volatile string LastError = ""; static int busyN; public static bool Busy { get { return System.Threading.Volatile.Read(ref busyN) == 1; } }
        public static bool HaveList(out DateTime at) { at = DateTime.MinValue; if (!Cfg.TrackList) return false; try { var f = new FileInfo(ListFile); if (!f.Exists || f.Length < 1000) return false; at = f.LastWriteTime; return true; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        public static int Count() { int n = 0; DateTime at; if (HaveList(out at)) try { foreach (var l in File.ReadLines(ListFile)) if (l.Length > 0 && l[0] != '#') n++; } catch (IOException) { } catch (UnauthorizedAccessException) { } return n; }
        // the lines that are names; null when it doesn't look like the list (a sign-in page, a cut-off answer)
        internal static List<string> Parse(IEnumerable<string> lines)
        {
            var o = new List<string>(); int bad = 0; foreach (var l0 in lines) { string l = l0.Trim(); if (l == "" || l[0] == '#') continue; if (o.Count >= 400000) return null; if (Host(l) == l) o.Add(l); else if (++bad > 200) return null; }
            return o.Count < 10000 || bad * 20 > o.Count ? null : o;
        }
        public static void Tick() { DateTime at; if (!Applies || Busy || HaveList(out at) && Clock.Age(at).TotalDays < 7 || Program.LastTried("trackers").AddHours(6) > DateTime.UtcNow) return; Refresh(null); }
        public static void Refresh(Action done)
        {
            if (!Applies || System.Threading.Interlocked.CompareExchange(ref busyN, 1, 0) != 0) return; Program.MarkTried("trackers");
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    string t = HttpSmall.Get(Url, 12288, null, null) ?? ""; var l = Parse(t.Split('\n')); t = null;
                    if (l == null) { LastError = "the answer didn't look like the list"; Program.Log("tracker list: " + LastError + " - kept the old one"); return; }
                    Directory.CreateDirectory(Path.GetDirectoryName(ListFile)); string tmp = Program.TmpFor(ListFile);
                    File.WriteAllLines(tmp, new[] { "# HaGeZi's Light DNS blocklist, GPL-3.0 - " + Url }.Concat(l)); Program.ReplaceFile(tmp, ListFile); LastError = ""; Program.Log("tracker list: " + l.Count + " names");
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; LastError = Draw.Trunc(e.Message, 80); Program.Log("tracker list: " + LastError); }
                finally { System.Threading.Volatile.Write(ref busyN, 0); Ver++; if (done != null) done(); }
            }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
        }
        public static void Drop() { try { if (File.Exists(ListFile)) File.Delete(ListFile); } catch (IOException e) { Program.Log("tracker list: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("tracker list: " + e.Message); } Ver++; }

        // ---------------------------------------------------------------- what your DNS blocks
        // Sure: an unblocked name proves something (any ad filter knows these). Otherwise the names are one company's test names
        public sealed class Cat { public string Id = "", Title = "", Icon = ""; public bool Sure; public string[] Names; public int Blocked, Open, None; public string Say { get { return Blocked == 0 && Open == 0 ? "unknown" : Blocked > 0 && Open == 0 ? "blocks" : Blocked > 0 ? (Sure ? "some" : "blocks") : Sure && Open >= 2 ? "open" : "unknown"; } } }
        public sealed class Dns { public DateTime At; public string Server = "", Err = ""; public List<Cat> Cats = new List<Cat>(); }
        internal static List<Cat> Cats()
        {
            return new List<Cat> {
                new Cat { Id = "ads", Title = "Ads", Icon = "play", Sure = true, Names = new[] { "doubleclick.net", "criteo.com", "taboola.com", "www.adnxs.com" }   /* adnxs.com itself has no address anywhere */ },
                new Cat { Id = "trackers", Title = "Trackers", Icon = "route", Sure = true, Names = new[] { "google-analytics.com", "app-measurement.com", "hotjar.com" } },
                new Cat { Id = "malware", Title = "Dangerous sites", Icon = "warn", Names = new[] { "malware.testcategory.com", "phishing.testcategory.com", "isitblocked.org" } },
                new Cat { Id = "adult", Title = "Adult sites", Icon = "users", Names = new[] { "nudity.testcategory.com" } } };
        }
        // 1 blocked, 0 came through, -1 no usable answer. A blocker answers with nowhere (0.0.0.0, this PC, a home address) or "no such name"
        internal static int Judge(int rcode, IEnumerable<string> addresses)
        {
            if (rcode == 3) return 1; if (rcode != 0) return -1; var l = addresses.ToList(); if (l.Count == 0) return -1;   /* no error and no address: a name can simply have none */
           
            return l.All(a => { IPAddress ip; return IPAddress.TryParse(a, out ip) && !Watch.IsPublic(a); }) ? 1 : 0;
        }
        static int Ask(IPAddress srv, string name)
        {
            var m = Toolkit.Query(srv, name, 1, true) ?? Toolkit.Query(srv, name, 1, true); if (m == null) return -1;
            return Judge(m.Rcode, m.Rrs.Where(r => r.Type == "A").Select(r => r.Data.Trim()));
        }
        public static volatile Dns Last;
        public static Dns Test(Monitor m)
        {
            var o = new Dns { At = DateTime.Now, Cats = Cats() }; string s; lock (m.L) s = m.DnsServer; s = (s ?? "").Split(',', ' ', ';').FirstOrDefault(z => z != "") ?? ""; o.Server = s; IPAddress srv;
            if (!IPAddress.TryParse(s, out srv)) { o.Err = "no DNS server"; return Last = o; }
            // a plain name first: with no answer to it, a block can't be told from a broken DNS
            if (Ask(srv, "example.com") != 0) { o.Err = "no answer"; return Last = o; }
            var jobs = o.Cats.SelectMany(c => c.Names.Select(n => Tuple.Create(c, n))).ToList();
            System.Threading.Tasks.Parallel.ForEach(jobs, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, j => { int r = Ask(srv, j.Item2); lock (o) { if (r == 1) j.Item1.Blocked++; else if (r == 0) j.Item1.Open++; else j.Item1.None++; } });
            return Last = o;
        }
    }
}
