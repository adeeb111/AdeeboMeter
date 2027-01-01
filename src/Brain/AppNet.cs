// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// What each app does online, remembered per day (the Privacy page, 1 Jan 2027). No reading of its own: My Security's watcher
// reads Windows' connection table every 5 minutes anyway and hands the same list on (SecWatch.Minute). Kept per app: first and
// last seen, the days it was online, how often its window wasn't in front, its most connections at once, how many different
// addresses (a short code of each, never the address), and countries when the country lists are on.
// What looks unusual is an observation, never a warning. What isn't known is said: no names means "sites unknown".
// Off with Watch my security or History off. Deleted with History. Nothing is sent.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    static class AppNet
    {
        internal const string FileName = "appnet.txt";
        internal const int DayCap = 35, AppCap = 250, DestCap = 300, DestAll = 20000, EvCap = 200, LearnDays = 3;
        public sealed class Day { public int D, On, Back, Peak, From, To; }   /* D: days since 2000 · On, Back: 5-minute looks online, and with no window in front · From, To: minute of the day */
        public sealed class App
        {
            public string Name = ""; public DateTime First, Last; public bool Front;   /* Front: its window was seen in front at least once */
            public List<Day> Days = new List<Day>(); public Dictionary<int, int> Dest = new Dictionary<int, int>();   /* code of an address -> last day */
            public Dictionary<string, DateTime> Cc = new Dictionary<string, DateTime>(StringComparer.Ordinal); public Dictionary<string, int> Trk = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   /* tracker name -> last day */
            public int Named;   /* connections Windows gave a name for: 0 means its sites are unknown */
            public Day On(int d) { for (int i = Days.Count - 1; i >= 0; i--) if (Days[i].D == d) return Days[i]; return null; }
        }
        // Kind: new · quiet (talks again after weeks) · burst (many more connections than usual) · back (now talks with no window in front) · country · tracker
        public sealed class Ev { public DateTime T; public string Kind = "", App = "", Arg = ""; }

        static readonly object k = new object(); static Dictionary<string, App> apps; static List<Ev> evs; static DateTime began, saved, ccSince; static readonly List<int> looks = new List<int>(); static bool dirty;   /* ccSince: countries read since; looks: the days that had a look, newest last */
        static readonly Dictionary<string, string> askCc = new Dictionary<string, string>(); static DateTime ccAt = DateTime.MinValue;   /* new addresses waiting for a country: ip -> app */
        static readonly Dictionary<string, string> askTrk = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal static bool Testing; public static volatile int Ver;

        internal static int DayOf(DateTime t) { return (int)(t.Date - new DateTime(2000, 1, 1)).TotalDays; }
        internal static DateTime DateOf(int d) { return new DateTime(2000, 1, 1).AddDays(d); }
        static string I(long v) { return v.ToString(CultureInfo.InvariantCulture); }
        static long N(string s) { long v; return long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static DateTime At(string s) { long v = N(s); return v <= 0 || v > DateTime.MaxValue.Ticks ? DateTime.MinValue : new DateTime(v, DateTimeKind.Utc).ToLocalTime(); }
        static string Tk(DateTime t) { return t == DateTime.MinValue ? "0" : I(t.ToUniversalTime().Ticks); }
        // an address as a short number: enough to count different ones, not to read one back from the file
        internal static int Code(string ip) { unchecked { uint h = 2166136261; foreach (char c in ip ?? "") h = (h ^ c) * 16777619; return (int)h; } }

        // ---------------------------------------------------------------- the file: one line per app and per event
        internal static List<string[]> Rows()
        {
            var o = new List<string[]> { new[] { "#", Tk(began), Tk(ccSince), string.Join(";", looks.Select(z => I(z))) } };
            foreach (var a in apps.Values.OrderBy(z => z.Last))
                o.Add(new[] { "a", a.Name, Tk(a.First), Tk(a.Last), a.Front ? "1" : "0", I(a.Named),
                    string.Join(";", a.Days.Select(d => I(d.D) + "," + I(d.On) + "," + I(d.Back) + "," + I(d.Peak) + "," + I(d.From) + "," + I(d.To))),
                    string.Join(";", a.Dest.Select(d => I(d.Key) + "," + I(d.Value))), string.Join(";", a.Cc.Select(c => c.Key + "," + Tk(c.Value))), string.Join(";", a.Trk.Select(c => c.Key + "," + I(c.Value))) });
            foreach (var e in evs) o.Add(new[] { "e", Tk(e.T), e.Kind, e.App, e.Arg });
            return o;
        }
        internal static void Use(List<string[]> rows)
        {
            apps = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase); evs = new List<Ev>(); began = ccSince = DateTime.MinValue; looks.Clear();
            foreach (var r in rows)
            {
                if (r.Length >= 2 && r[0] == "#") { began = At(r[1]); if (r.Length >= 4) { ccSince = At(r[2]); foreach (var z in r[3].Split(';')) if (N(z) > 0 && looks.Count < 400) looks.Add((int)N(z)); } }
                else if (r.Length >= 5 && r[0] == "e") evs.Add(new Ev { T = At(r[1]), Kind = r[2], App = r[3], Arg = r[4] });
                else if (r.Length >= 10 && r[0] == "a" && r[1] != "" && apps.Count < AppCap)
                {
                    var a = new App { Name = r[1], First = At(r[2]), Last = At(r[3]), Front = r[4] == "1", Named = (int)Math.Min(1000000, N(r[5])) };
                    foreach (var p in r[6].Split(';')) { var c = p.Split(','); if (c.Length == 6) a.Days.Add(new Day { D = (int)N(c[0]), On = (int)N(c[1]), Back = (int)N(c[2]), Peak = (int)N(c[3]), From = (int)N(c[4]), To = (int)N(c[5]) }); }
                    foreach (var p in r[7].Split(';')) { var c = p.Split(','); if (c.Length == 2 && a.Dest.Count < DestCap) a.Dest[(int)N(c[0])] = (int)N(c[1]); }
                    foreach (var p in r[8].Split(';')) { var c = p.Split(','); if (c.Length == 2 && c[0].Length == 2) a.Cc[c[0]] = At(c[1]); }
                    foreach (var p in r[9].Split(';')) { var c = p.Split(','); if (c.Length == 2 && c[0] != "") a.Trk[c[0]] = (int)N(c[1]); }
                    apps[a.Name] = a;
                }
            }
        }
        static void Load() { if (apps == null) Use(Testing ? new List<string[]>() : Store.Read(FileName, 2000)); }
        static void Save(bool now) { if (Testing || !dirty || !Cfg.History || !now && Clock.Since(saved).TotalMinutes < 30) return; Store.Write(FileName, Rows()); dirty = false; saved = DateTime.UtcNow; }
        public static void Flush() { lock (k) if (apps != null) Save(true); }
        public static void Forget() { lock (k) { apps = null; evs = null; dirty = false; askCc.Clear(); askTrk.Clear(); if (!Testing) Store.Delete(FileName); } Ver++; }
        internal static void TestReset(bool on) { lock (k) { Testing = on; apps = null; evs = null; dirty = false; askCc.Clear(); askTrk.Clear(); } }

        // ---------------------------------------------------------------- the look, every 5 minutes, with the list already read
        public static void Note(List<Conn> all, Dictionary<string, string> ipNames, string front, DateTime now)
        {
            var by = all.Where(c => c.State == "ESTABLISHED" && c.Pid != Program.MyPid && !SecWatch.Unnamed(c.Proc) && Watch.IsPublic(c.RemoteIp)).GroupBy(c => c.Proc, StringComparer.OrdinalIgnoreCase).ToList();
            // an app History has known for longer isn't new because this page began later. Asked before the lock: Watch reads files in its own
            var since = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); List<string> ask; lock (k) { Load(); ask = by.Select(g => g.Key).Where(z => !apps.ContainsKey(z)).ToList(); }
            foreach (var z in ask) since[z] = SinceForTest != null ? SinceForTest(z) : Testing ? DateTime.MinValue : Watch.Since(z);
            lock (k)
            {
                Load(); if (began == DateTime.MinValue || began > now) { began = now; dirty = true; }
                int d = DayOf(now); if (looks.Count == 0 || looks[looks.Count - 1] != d) { looks.RemoveAll(z => z >= d); looks.Add(d); while (looks.Count > 400) looks.RemoveAt(0); dirty = true; }
                bool ccNew = Cfg.WorldCc && !Testing && (ccSince == DateTime.MinValue || (now - ccSince).TotalDays < LearnDays);   /* the country lists are new here: every address is asked once, not only new ones */
                int min = (int)now.TimeOfDay.TotalMinutes; bool learned = (now - began).TotalDays >= LearnDays; int total = apps.Values.Sum(z => z.Dest.Count);
                foreach (var g in by)
                {
                    App a; bool fresh = !apps.TryGetValue(g.Key, out a);
                    if (fresh)
                    {
                        if (apps.Count >= AppCap) apps.Remove(apps.Values.OrderBy(z => z.Last).First().Name);   /* capped: the one not seen for the longest goes */
                        DateTime w; if (!since.TryGetValue(g.Key, out w) || w == DateTime.MinValue || w > now) w = now; apps[g.Key] = a = new App { Name = g.Key, First = w, Last = now }; if (learned && (now - w).TotalHours < 1) Add(now, "new", a.Name, "");
                    }
                    else if (learned) { int last = DayOf(a.Last), quiet = looks.Count(z => z > last && z <= d); if (quiet >= 21) Add(now, "quiet", a.Name, I(quiet)); }   /* only days that were watched: after a holiday every app would have been quiet */
                    a.Last = now; bool inFront = g.Key.Equals(front, StringComparison.OrdinalIgnoreCase); if (inFront) a.Front = true;
                    var t = a.On(d); if (t == null) { a.Days.Add(t = new Day { D = d, From = min }); while (a.Days.Count > DayCap) a.Days.RemoveAt(0); }
                    t.On++; t.To = min; if (!inFront) t.Back++; int n = g.Count(), was = t.Peak; if (n > was) t.Peak = n;
                    // five earlier days to compare with: clearly more at once than its usual most, or talking unseen when it never did
                    var old = a.Days.Where(z => z.D < d).ToList();
                    if (old.Count >= 5)
                    {
                        double usual = Ring.Middle(old.Select(z => (double)z.Peak).ToArray());
                        if (Burst(n, usual) && !Burst(was, usual)) Add(now, "burst", a.Name, I(n) + "/" + I((long)Math.Round(usual)));
                        if (a.Front && t.Back == 3 && old.All(z => z.Back <= 1)) Add(now, "back", a.Name, "");
                    }
                    foreach (var c in g)
                    {
                        int code = Code(c.RemoteIp); bool known = a.Dest.ContainsKey(code);
                        if (!known && (a.Dest.Count >= DestCap || total >= DestAll)) { if (a.Dest.Count == 0) continue; var gone = a.Dest.OrderBy(z => z.Value).First(); if (gone.Value >= d) continue; a.Dest.Remove(gone.Key); total--; }
                        a.Dest[code] = d; if (!known) total++; if ((!known || ccNew) && askCc.Count < 2000) askCc[a.Name + "\t" + c.RemoteIp] = a.Name;
                        string host; if (ipNames != null && ipNames.TryGetValue(c.RemoteIp, out host) && !string.IsNullOrEmpty(host)) { if (a.Named < 1000000) a.Named++; if (askTrk.Count < 2000) askTrk[a.Name + "\t" + host] = a.Name; }
                    }
                    dirty = true;
                }
                foreach (var a in apps.Values.Where(z => z.Dest.Count > 0)) foreach (var x in a.Dest.Where(z => z.Value < d - 30).Select(z => z.Key).ToList()) a.Dest.Remove(x);
                if (by.Count > 0) Ver++;
            }
            Later(now); lock (k) Save(false); Tell();
        }
        internal static bool Burst(int n, double usual) { return n >= usual * 3 && n >= usual + 15; }
        // into History as information: no incident, no mark in the tray. Said outside the lock - History writes to disk
        static readonly List<Ev> tell = new List<Ev>(); internal static readonly List<string> Told = new List<string>();
        internal static void Tell()
        {
            List<Ev> l; lock (k) { if (tell.Count == 0) return; l = tell.ToList(); tell.Clear(); }
            foreach (var e in l)
            {
                if (Testing) { Told.Add(Say(e)); continue; }
                try { Notes.Log("app", 3, Say(e), "An observation, not a warning.", "privacy"); } catch (Exception x) { if (x is OutOfMemoryException) throw; Program.Log("app net: " + x.Message); }
            }
        }
        static void Add(DateTime t, string kind, string app, string arg)
        {
            int d = DayOf(t); if (evs.Any(e => e.Kind == kind && e.App.Equals(app, StringComparison.OrdinalIgnoreCase) && DayOf(e.T) == d && (kind != "tracker" || e.Arg == arg))) return;
            evs.Add(new Ev { T = t, Kind = kind, App = app, Arg = arg }); while (evs.Count > EvCap) evs.RemoveAt(0); dirty = true; Ver++; if (kind != "new") tell.Add(evs[evs.Count - 1]);   /* "new" is in History already (Watch.cs) */
        }
        // names and countries of what is new, together: names at once, countries at most once an hour (the lists are large to open)
        static void Later(DateTime now)
        {
            List<KeyValuePair<string, string>> hosts, ips = new List<KeyValuePair<string, string>>();
            lock (k) { hosts = askTrk.ToList(); askTrk.Clear(); if (askCc.Count > 0 && !Testing && Cfg.WorldCc && Clock.Since(ccAt).TotalMinutes >= 60 && RirCountry.Fresh()) { ips = askCc.ToList(); askCc.Clear(); ccAt = DateTime.UtcNow; if (ccSince == DateTime.MinValue) { ccSince = now; dirty = true; } } else if (!Cfg.WorldCc) { askCc.Clear(); if (ccSince != DateTime.MinValue && !Testing) { ccSince = DateTime.MinValue; dirty = true; } } }
            if (hosts.Count > 0) { var hit = Trackers.Known(hosts.SelectMany(z => After(z.Key).Split(' ')).Distinct()); lock (k) { Load(); foreach (var h in hosts) Match(h.Value, After(h.Key), hit, now); } }
            if (ips.Count == 0) return;
            var cc = new List<KeyValuePair<string, string>>(); RirCountry.Use(); try { foreach (var p in ips) { string c = RirCountry.Country(After(p.Key)); if (!string.IsNullOrEmpty(c) && c.Length == 2) cc.Add(new KeyValuePair<string, string>(p.Value, c)); } } finally { RirCountry.Release(); }
            lock (k) { Load(); foreach (var p in cc) Country(p.Key, p.Value, now); }
        }
        static string After(string key) { return key.Substring(key.LastIndexOf('\t') + 1); }   /* "app, tab, name": two apps at one address are two questions */
        static void Match(string app, string host, Dictionary<string, string> hit, DateTime now)
        {
            App a; string rule = null, one; foreach (var n in host.Split(' ')) { if (!hit.TryGetValue(n, out one)) return; rule = rule ?? one; }   /* an address several sites share: a tracker only when every name on it is one */
            if (rule == null || !apps.TryGetValue(app, out a)) return;
            bool first = !a.Trk.ContainsKey(rule); if (first && a.Trk.Count >= 40) a.Trk.Remove(a.Trk.OrderBy(z => z.Value).First().Key); a.Trk[rule] = DayOf(now); dirty = true; if (first) Add(now, "tracker", app, rule);
        }
        // a browser reaches every country; an app that already reaches many says nothing new with one more
        internal static void Country(string app, string cc, DateTime now)
        {
            App a; if (!apps.TryGetValue(app, out a) || a.Cc.ContainsKey(cc)) return; bool tell = a.Cc.Count > 0 && a.Cc.Count <= 8 && a.Days.Count > 0 && DayOf(now) - a.Days[0].D >= LearnDays && (Testing && ccSince == DateTime.MinValue || ccSince != DateTime.MinValue && (now - ccSince).TotalDays >= LearnDays) && !Browser(app);
            a.Cc[cc] = now; dirty = true; if (tell) Add(now, "country", app, cc);
        }
        internal static bool Browser(string app) { return Array.IndexOf(new[] { "chrome", "msedge", "edge", "firefox", "brave", "opera", "vivaldi", "arc", "iexplore", "librewolf", "chromium" }, (app ?? "").ToLowerInvariant()) >= 0; }

        // ---------------------------------------------------------------- what the pages and Ask read (copies)
        public static List<App> Apps()
        {
            lock (k) { Load(); return apps.Values.Select(a => new App { Name = a.Name, First = a.First, Last = a.Last, Front = a.Front, Named = a.Named, Days = a.Days.Select(d => new Day { D = d.D, On = d.On, Back = d.Back, Peak = d.Peak, From = d.From, To = d.To }).ToList(), Dest = new Dictionary<int, int>(a.Dest), Cc = new Dictionary<string, DateTime>(a.Cc), Trk = new Dictionary<string, int>(a.Trk, StringComparer.OrdinalIgnoreCase) }).OrderByDescending(a => a.Last).ToList(); }
        }
        public static List<Ev> Events(DateTime from) { lock (k) { Load(); return evs.Where(e => e.T >= from).OrderByDescending(e => e.T).ToList(); } }
        internal static Func<string, DateTime> SinceForTest;
        internal static void CcSinceForTest(DateTime t) { lock (k) { Load(); ccSince = t; } }
        public static DateTime CcSince { get { lock (k) { Load(); return ccSince; } } }
        // online with its window closed or behind, in %; NaN: too few looks, or its window belongs to another program (a built-in browser)
        internal static double Unseen(IEnumerable<App> l) { var m = l.Where(a => !a.Name.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase)).ToList(); int on = m.Sum(a => a.Days.Sum(z => z.On)), back = m.Sum(a => a.Days.Sum(z => z.Back)); return on < 3 ? double.NaN : 100.0 * back / on; }
        public static DateTime Began { get { lock (k) { Load(); return began; } } }
        public static bool Learning(DateTime now) { var b = Began; return b == DateTime.MinValue || (now - b).TotalDays < LearnDays; }
        public static string Nice(string app) { string a = MyNet.AppName(app); return a == app ? SectionSay.AppName(app) : a; }
        // English, for History-like answers (Ask, assistants); the page says the same through L.T
        public static string Say(Ev e) { return string.Format(CultureInfo.CurrentCulture, Word(e), Args(e)); }
        internal static string Word(Ev e)
        {
            switch (e.Kind)
            {
                case "new": return "{0} went online for the first time";
                case "quiet": return "{0} talked again after {1} quiet days";
                case "burst": return "{0} held {1} connections at once, usually about {2}";
                case "back": return "{0} now talks with its window closed or behind";
                case "country": return "{0} reached an address registered in a new country: {1}";
                case "tracker": return "{0} reached an address used by a tracker: {1}";
            }
            return "{0}";
        }
        internal static object[] Args(Ev e)
        {
            var p = e.Arg.Split('/'); string a = p[0], b = p.Length > 1 ? p[1] : ""; if (e.Kind == "country") a = Land(e.Arg);
            return new object[] { Nice(e.App), a, b };
        }
        internal static string Land(string cc) { try { return new RegionInfo(cc).DisplayName; } catch (ArgumentException) { return cc; } }
    }
}
