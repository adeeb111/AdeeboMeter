// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Apps › Passport (1.1.9, Adeeb 21 Dec: "a separate one called my apps for application passport because it combines all
// three"). One installed app, with what AdeeboMeter already keeps about it from every page - nothing new is collected:
//   identity   - name, publisher, version, who signed its program, a "publisher changed" line in History
//   PC         - its sessions over 30 days (hours, CPU, highest memory, memory that kept growing, versions seen, crashes)
//   disk       - its install folder and AppData (My storage's kept walk)
//   network    - Windows' own count for 30 days (data by app), its limit, places connected now, ports open to the network
//   privacy    - camera and microphone uses this week, starts with Windows
//   history    - History's lines that name it
// Matching is by the app's own folder first (its programs), then by its whole name; what doesn't match, or couldn't be read,
// is said, never guessed (QA 21 Dec round 5).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static class AppPassport
    {
        public sealed class P
        {
            public Storage.App App; public string Main = "", Signer = ""; public bool? Startup; /* null: couldn't be read */ public int Crashes = -1; public HashSet<string> Exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public double Hours, CpuAvg = double.NaN, CpuMax = double.NaN, MemMaxMb = double.NaN, GpuMax = double.NaN /* graphics memory held, MB - the most in one session */; public int Sessions, Growing, Calls, CallsLag; public DateTime LastUsed = DateTime.MinValue;
            public List<string> Versions = new List<string>(); public long Down = -1, Up = -1; public double CapGb, CapUsed /* the part of its limit used, 0 to 1 and over */; public string DataName = ""; public bool DataRead;   /* DataRead: Windows gave its count (the app can still be missing in it) */
            public int Cam, Mic; public double CamMin, MicMin; public bool CamsKept = true; public int PlacesNow = -1;   /* -1: the connections couldn't be read - then Ports says nothing either */ public List<int> Ports = new List<int>();
            public List<Ledger.E> History = new List<Ledger.E>(); public List<string> Look = new List<string>(); public bool PublisherChanged;
            public DateTime At;
        }
        static string Base(string exe) { string n = Path.GetFileName(exe ?? ""); return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n; }
        // does a name from another page (a process, Windows' data count, the camera record, a session) belong to this app?
        internal static bool Mine(P p, string name)
        {
            if (string.IsNullOrEmpty(name)) return false; string b = Base(name);
            if (p.Exes.Any(e => Base(e).Equals(b, StringComparison.OrdinalIgnoreCase) || SectionSay.AppName(Base(e)).Equals(name, StringComparison.OrdinalIgnoreCase))) return true;
            string an = p.App.Name ?? ""; if (an.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
            /* QA-038: "Widget" took over "Widget Pro"'s traffic - a longer name is the same app only when the rest is its version */
            return name.Length >= 5 && (OnlyVersion(an, name) || OnlyVersion(name, an));
        }
        static readonly Regex VersionWord = new Regex(@"^(v|ver|version|x64|x86|arm64|\d+-?bit|v?\d[\d.]*|[a-z]{2}-[a-z]{2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // "Mozilla Firefox (x64 en-US)" is "Mozilla Firefox"; "Widget Pro" isn't "Widget"
        static bool OnlyVersion(string longer, string shorter)
        {
            if (shorter == "" || !longer.StartsWith(shorter + " ", StringComparison.OrdinalIgnoreCase)) return false;
            return longer.Substring(shorter.Length).Split(new[] { ' ', '(', ')', '[', ']', ',' }, StringSplitOptions.RemoveEmptyEntries).All(z => VersionWord.IsMatch(z));
        }
        // one app in two readings of the installed list (the objects are new each time)
        internal static bool Same(Storage.App a, Storage.App b) { return a == b || (a != null && b != null && FullView.AppKey(a) == FullView.AppKey(b)); }
        // the app's programs: the one the uninstall list names, and the top-level programs in its own folder
        internal static HashSet<string> ExesOf(Storage.App a, out string main)
        {
            var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase); main = a.Exe != "" && File.Exists(a.Exe) ? a.Exe : "";
            if (a.Exe != "") exes.Add(Path.GetFileName(a.Exe));
            try
            {
                if (a.Install != "" && Storage.OwnFolder(a.Install) && FullView.StorageLocalDisk(a.Install) && Directory.Exists(a.Install))   /* never a share: it can be gone and take 20 s to say so */
                {
                    var top = new DirectoryInfo(a.Install).EnumerateFiles("*.exe").Where(x => !x.Name.StartsWith("unins", StringComparison.OrdinalIgnoreCase)).Take(40).ToList();
                    foreach (var x in top) exes.Add(x.Name);
                    if (main == "") main = PickMain(top.Select(x => new KeyValuePair<string, long>(x.FullName, x.Length)).ToList(), a.Name);
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return exes;
        }

        // QA-096: the uninstall list names no program: the one that carries the app's name (or the only one there) - it was the
        // biggest, and a bundled updater's signer became the app's. None fits: "", and no signer is claimed
        static string Plain(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }
        internal static string PickMain(List<KeyValuePair<string, long>> files, string app)
        {
            string n = Plain(app); var side = new[] { "updat", "setup", "install", "crash", "helper", "report", "elevat" }.Where(w => !n.Contains(w)).ToArray();
            var can = files.Where(f => !side.Any(w => Plain(Base(LeafOf(f.Key))).Contains(w))).ToList(); if (can.Count == 1) return can[0].Key;
            Func<string, int> fit = path =>
            {
                string file = Base(LeafOf(path)), b = Plain(file); if (b.EndsWith("64", StringComparison.Ordinal) || b.EndsWith("32", StringComparison.Ordinal)) b = b.Substring(0, b.Length - 2);
                string nice = Plain(SectionSay.AppName(file)); if (b == n || nice == n) return 1000;
                return Math.Max(b.Length >= 3 && n.Contains(b) ? b.Length : 0, Math.Max(nice.Length >= 3 && n.Contains(nice) ? nice.Length : 0, n.Length >= 3 && b.StartsWith(n, StringComparison.Ordinal) ? n.Length : 0));
            };
            return can.Select(f => new { f, s = fit(f.Key) }).Where(z => z.s > 0).OrderByDescending(z => z.s).ThenByDescending(z => z.f.Value).Select(z => z.f.Key).FirstOrDefault() ?? "";
        }
        static string LeafOf(string path) { return (path ?? "").Substring((path ?? "").LastIndexOf('\\') + 1); }

        static bool FullPath(string p) { return p != null && p.Length > 3 && ((p[1] == ':' && p[2] == '\\') || p.StartsWith("\\\\", StringComparison.Ordinal)); }
        // does this start-up entry start the app? QA-097: by its full path when there is one - the same file name in another
        // folder (Update.exe) is another app's. A Startup-folder entry is a shortcut: by its name
        internal static bool StartsIt(P p, Startup.Item it)
        {
            if (it.Off) return false; if (it.Bucket == "StartupFolder" || it.Bucket == "Store") return Mine(p, it.Name);
            string path = AdeeboMeter.Startup.PathOf(it.Command ?? ""), own = p.App.Install != "" && Storage.OwnFolder(p.App.Install) ? p.App.Install.TrimEnd('\\') + "\\" : "";
            if (FullPath(path) && (own != "" || p.Main != "")) return (own != "" && path.StartsWith(own, StringComparison.OrdinalIgnoreCase)) || path.Equals(p.Main, StringComparison.OrdinalIgnoreCase);
            return it.Exe != "" && p.Exes.Contains(it.Exe);
        }

        static DateTime At(string s) { DateTime t; return DateTime.TryParseExact(s, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
        static double Num(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        // QA-042: the time the app was in use: its programs' sessions side by side count once. A session runs for its counted
        // minutes from its start (a sleeping PC isn't use), inside from..to
        internal static double Hours(IEnumerable<string[]> rows, DateTime from, DateTime to)
        {
            var iv = new List<KeyValuePair<DateTime, DateTime>>();
            foreach (var c in rows)
            {
                var a = At(c[0]); double min = Num(c[5]); if (a == DateTime.MinValue || double.IsNaN(min) || min <= 0 || min > 1e6) continue;
                var b = a.AddMinutes(min); if (b > to) b = to; if (a < from) a = from; if (b > a) iv.Add(new KeyValuePair<DateTime, DateTime>(a, b));
            }
            double sum = 0; var end = DateTime.MinValue;
            foreach (var z in iv.OrderBy(z => z.Key)) { if (z.Value <= end) continue; sum += (z.Value - (z.Key > end ? z.Key : end)).TotalHours; end = z.Value; }
            return sum;
        }
        // QA-056: since when the sessions were watched without a hole of over 7 days, up to now - one old session isn't 90 days of watching
        internal static DateTime WatchedSince(IEnumerable<string[]> rows, DateTime now)
        {
            var since = now;
            foreach (var z in rows.Select(c => new { a = At(c[0]), b = c[1] == "running" ? now : At(c[1]) }).Where(z => z.a != DateTime.MinValue && z.b != DateTime.MinValue && z.a <= now).OrderByDescending(z => z.b))
            { if ((since - z.b).TotalDays > 7) break; if (z.a < since) since = z.a; }
            return since;
        }
        // is the app's name in this line as a whole name? Not inside "WidgetsPro", and not the start of a longer one ("Widget Pro")
        internal static bool Names(string text, string word)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(word)) return false;
            for (int i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
            {
                int e = i + word.Length; Func<int, bool> letter = k => k >= 0 && k < text.Length && (char.IsLetterOrDigit(text[k]) || text[k] == '_');
                if (letter(i - 1) || letter(e) || (i > 1 && text[i - 1] == '-' && letter(i - 2)) || (e < text.Length && text[e] == '-' && letter(e + 1))) continue;
                if (e + 1 < text.Length && text[e] == ' ' && char.IsUpper(text[e + 1])) continue;
                return true;
            }
            return false;
        }
        // the watcher's two lines (SecWatch.SignerSeen): whose publisher changed or signature went; "" for any other line
        static readonly Regex SignerLine = new Regex(@"^(.+?)(?:(?:'s)? publisher changed| is no longer signed)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        internal static string SignerChange(Ledger.E e) { if (!string.Equals(e.Kind, "security", StringComparison.OrdinalIgnoreCase)) return ""; var m = SignerLine.Match(e.Text ?? ""); return m.Success ? m.Groups[1].Value.Trim() : ""; }

        // everything for one app, off the window's thread. sessions, data, cams and conns are passed in so the self-test can feed them
        // 22 Dec (Adeeb's PC: a passport took up to 2.7 s, each one reading the whole month again): what every passport is made from, read
        // once for a row of them
        internal sealed class Src { public List<string[]> Sessions; public AppBytes.View Data; public List<SecWatch.Sess> Cams; public List<Conn> Conns; public List<Ledger.E> Events; public Dictionary<int, string> Names; public List<Startup.Item> Start; }
        internal static Src Sources(Monitor m)
        {
            var s = new Src(); if (m != null) lock (m.L) s.Names = m.PidNames;
            if (m != null) try { s.Conns = Tables.Tcp(true, s.Names, true); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            s.Sessions = AppTrack.Read(DateTime.Now.AddDays(-30), "", ""); s.Data = AppBytes.Fresh(8000); s.Cams = SecWatch.Sessions(DateTime.Now.AddDays(-7)); s.Events = Ledger.Events(DateTime.Now.AddDays(-30));
            try { s.Start = Startup.List(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return s;
        }
        public static P Build(Storage.App a, Monitor m) { return Build(a, Sources(m)); }
        internal static P Build(Storage.App a, Src s)
        {
            string main; var exes = ExesOf(a, out main);
            var p = Make(a, exes, main, s.Sessions, s.Data, s.Cams, s.Conns, s.Events);
            string sig0 = main != "" ? SecWatch.SignerOf(main) : ""; p.Signer = sig0 ?? ""; p.CamsKept = Cfg.SecWatch && Cfg.History;
            /* 21 Dec PC test: a session is kept only once a program is busy - Edge running quietly was "not seen running in 30 days" */
            if (s.Names != null && s.Names.Values.Any(n => Mine(p, n))) p.LastUsed = DateTime.Now;
            if (s.Start != null) p.Startup = s.Start.Any(it => StartsIt(p, it));
            try { var cr = FullView.AppsReadCrashesShared(); if (cr != null && cr.Err == "") { string own = a.Install != "" && Storage.OwnFolder(a.Install) ? a.Install : ""; p.Crashes = FullView.AppsCountCrashes(cr, exes, own, main); int hung = FullView.AppsCountHangs(cr, exes, own, main); if (hung > 0) p.Look.Insert(0, hung == 1 ? "stopped responding once in 30 days" : string.Format(CultureInfo.InvariantCulture, "stopped responding {0} times in 30 days", hung)); } } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (p.Crashes > 0) p.Look.Insert(0, p.Crashes == 1 ? "crashed once in 30 days" : string.Format(CultureInfo.InvariantCulture, "crashed {0} times in 30 days", p.Crashes));
            if (main != "" && sig0 == "") p.Look.Add("its program has no signature in the file");
            return p;
        }
        internal static P Make(Storage.App a, HashSet<string> exes, string main, List<string[]> sessions, AppBytes.View data, List<SecWatch.Sess> cams, List<Conn> conns, List<Ledger.E> events)
        {
            var p = new P { App = a, Exes = exes, Main = main, At = DateTime.Now };
            // sessions (AppTrack's columns: start, end, program, kind, version, minutes, cpu avg, cpu max, mem start, mem max, mem end, kept growing, ..., lag spikes 15)
            // QA-054: everything here is "in 30 days" whatever was handed in (All apps hands 90 days); only the last use looks further back
            var now = DateTime.Now; DateTime month = now.AddDays(-30), week = now.AddDays(-7);
            var all = sessions.Where(c => c.Length >= 16 && Mine(p, c[2])).ToList(); var mine = all.Where(c => { var t = At(c[1]); return t == DateTime.MinValue || t >= month; }).ToList();
            Func<string, double> D = Num;
            p.Sessions = mine.Count; p.Hours = Hours(mine, month, now);
            var cpu = mine.Select(c => D(c[6])).Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList(); if (cpu.Count > 0) p.CpuAvg = Ring.Middle(cpu.ToArray());   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
            var cmax = mine.Select(c => D(c[7])).Where(v => !double.IsNaN(v)).ToList(); if (cmax.Count > 0) p.CpuMax = cmax.Max();
            var gmax = mine.Where(c => c.Length > 20).Select(c => D(c[20])).Where(v => !double.IsNaN(v)).ToList(); if (gmax.Count > 0) p.GpuMax = gmax.Max();   /* 21 Dec: the most graphics memory (MB) held in one session - AppTrack's column is GpuNow's per-process dedicated memory, not busy % */
            var mmax = mine.Select(c => D(c[9])).Where(v => !double.IsNaN(v)).ToList(); if (mmax.Count > 0) p.MemMaxMb = mmax.Max();
            p.Growing = mine.Count(c => c[11] == "1"); p.Calls = mine.Count(c => c[3] == "call"); p.CallsLag = mine.Count(c => c[3] == "call" && D(c[15]) > 0);
            foreach (var c in all) { var t = c[1] == "running" ? now : At(c[1]); if (t > p.LastUsed) p.LastUsed = t; }   /* AppTrack hands an open session as "running" */
            // QA-043: the versions of one program - its main one, or the one most used - a helper's own version isn't an update of the app
            var progs = mine.Where(c => c[4] != "").GroupBy(c => c[2], StringComparer.OrdinalIgnoreCase).ToList(); string mb = Base(main);
            var prog = progs.FirstOrDefault(z => mb != "" && (z.Key.Equals(mb, StringComparison.OrdinalIgnoreCase) || z.Key.Equals(SectionSay.AppName(mb), StringComparison.OrdinalIgnoreCase))) ?? progs.OrderByDescending(z => z.Count()).ThenBy(z => z.Key, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (prog != null) foreach (var c in prog.OrderBy(c => c[0], StringComparer.Ordinal)) if (p.Versions.Count == 0 || p.Versions[p.Versions.Count - 1] != c[4]) p.Versions.Add(c[4]);
            if (p.Versions.Count > 6) p.Versions = p.Versions.Skip(p.Versions.Count - 6).ToList();
            if (p.Growing > 0) p.Look.Add(string.Format(CultureInfo.InvariantCulture, "memory kept growing in {0} sessions", p.Growing));
            // Windows' own data count (the connection in use) and the limit set for it
            if (data != null && data.State == AppBytes.State.Ready)
            {
                // QA-037: all of its programs' rows, not whichever came first
                p.DataRead = true; var rows = data.Days[2].Where(x => Mine(p, x.Name)).OrderByDescending(x => x.All).ToList();
                if (rows.Count > 0) { p.Down = rows.Sum(x => x.Down); p.Up = rows.Sum(x => x.Up); p.DataName = rows[0].Name; }
                // a limit is set on one of Windows' names (that row's bytes count towards it) or on the app (all of them do)
                double cap; var caps = SecWatch.Caps(Cfg.AppCaps); Action<double, long> lim = (gb, bytes) => { double part = bytes / 1073741824.0 / gb; if (p.CapGb <= 0 || part > p.CapUsed) { p.CapGb = gb; p.CapUsed = part; } };
                foreach (var r in rows) if (caps.TryGetValue(r.Name, out cap)) lim(cap, r.All);
                if (p.CapGb <= 0 && rows.Count > 0 && caps.TryGetValue(a.Name, out cap)) lim(cap, p.Down + p.Up);
                if (p.CapGb > 0 && p.CapUsed >= 0.8) p.Look.Add("over 80% of its data limit");
            }
            // the camera and the microphone in the last 7 days: a use that began before counts from the edge (QA-045), and a sense
            // that is neither is neither (QA-046)
            foreach (var s in cams.Where(s => Mine(p, s.App)))
            {
                DateTime to = s.Open || s.Stop > now ? now : s.Stop, fr = s.Start < week ? week : s.Start; if (to < week) continue; double mins = Math.Max(0, (to - fr).TotalMinutes);
                if (s.Sense == "webcam") { p.Cam++; p.CamMin += mins; } else if (s.Sense == "microphone") { p.Mic++; p.MicMin += mins; }
            }
            // now: places connected, ports open to the network
            if (conns != null)
            {
                p.PlacesNow = conns.Where(c => c.State == "ESTABLISHED" && Watch.IsPublic(c.RemoteIp) && Mine(p, c.Proc)).Select(c => c.RemoteIp).Distinct().Count();
                p.Ports = conns.Where(c => c.State == "LISTEN" && Mine(p, c.Proc) && SecWatch.ListenKey(c.Proc, c.Local, c.LocalPort) != null).Select(c => c.LocalPort).Distinct().OrderBy(x => x).ToList();   /* QA-044: all of them; the page shows the first few and how many more */
                if (p.Ports.Count > 0) p.Look.Add("waits for connections from the network");
            }
            // History's lines that name it
            var words = exes.Select(Base).Where(b => b.Length >= 4).Concat(new[] { a.Name }).Where(w => !string.IsNullOrEmpty(w)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            // QA-039 to 041: the warning looks at every line, not only the ten shown, and at whose publisher it was - the whole name
            p.PublisherChanged = events.Any(e => { string who = SignerChange(e); return who != "" && Mine(p, who); });
            p.History = events.Where(e => e.Text != null && words.Any(w => Names(e.Text, w))).OrderByDescending(e => e.T).Take(10).ToList();
            if (p.PublisherChanged) p.Look.Insert(0, "its publisher changed or its signature went");
            return p;
        }

        // the agent's and the command line's answer
        public static Dictionary<string, object> Json(P p)
        {
            /* QA-047, 048, 072, 098: what isn't known is null, and a field beside it says so - never 0, an empty list or false */
            Func<double, object> R = v => double.IsNaN(v) ? null : (object)Math.Round(v, 1); bool net = p.PlacesNow >= 0;
            var a = p.App; long disk = a.Measured >= 0 ? a.Measured : a.RegKb > 0 ? a.RegKb * 1024 : -1;
            return new Dictionary<string, object> {
                { "app", a.Name }, { "publisher", a.Publisher }, { "version", a.Version }, { "update_waiting", a.Waiting == "" ? null : (object)(a.Waiting + " - restart the app to use it") }, { "program", p.Main }, { "signed_by", p.Main == "" ? "not known - the app doesn't name its program" : p.Signer == "" ? "no signature in the file" : p.Signer },
                { "worth_a_look", p.Look.Cast<object>().ToList() },
                { "pc_30_days", new Dictionary<string, object> { { "sessions", (double)p.Sessions }, { "hours", Math.Round(p.Hours, 1) }, { "cpu_pct_typical", R(p.CpuAvg) }, { "cpu_pct_highest", R(p.CpuMax) }, { "memory_mb_highest", R(p.MemMaxMb) }, { "gpu_mem_mb_highest", R(p.GpuMax) }, { "memory_kept_growing_sessions", (double)p.Growing }, { "crashes", p.Crashes < 0 ? (object)"couldn't read" : (double)p.Crashes }, { "last_used", p.LastUsed == DateTime.MinValue ? "not seen running in 30 days" : p.LastUsed.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "versions_seen", p.Versions.Cast<object>().ToList() } } },
                { "disk", new Dictionary<string, object> { { "install_bytes", disk < 0 ? null : (object)(double)disk }, { "install_from", a.Measured >= 0 ? "measured" : disk >= 0 ? "Windows' estimate" : "not known" }, { "appdata_bytes", a.Data < 0 ? null : (object)(double)a.Data }, { "cache_bytes", a.Cache < 0 ? null : (object)(double)a.Cache } } },
                { "network", new Dictionary<string, object> { { "down_bytes_30_days", p.Down < 0 ? (object)(p.DataRead ? "not in Windows' count" : "couldn't read") : (double)p.Down }, { "up_bytes_30_days", p.Up < 0 ? null : (object)(double)p.Up }, { "limit_gb_30_days", p.CapGb > 0 ? (object)p.CapGb : "" }, { "connections_read", net }, { "places_connected_now", net ? (object)(double)p.PlacesNow : null }, { "ports_open_to_network", net ? p.Ports.Take(200).Select(x => (object)(double)x).ToList() : null }, { "ports_open_count", net ? (object)(double)p.Ports.Count : null }, { "calls", (double)p.Calls }, { "calls_with_lag_spikes", (double)p.CallsLag } } },
                { "privacy_7_days", new Dictionary<string, object> { { "uses_kept", p.CamsKept }, { "camera_uses", (double)p.Cam }, { "camera_minutes", Math.Round(p.CamMin) }, { "microphone_uses", (double)p.Mic }, { "microphone_minutes", Math.Round(p.MicMin) }, { "startup_read", p.Startup.HasValue }, { "starts_with_windows", p.Startup.HasValue ? (object)p.Startup.Value : null } } },
                { "history", p.History.Select(e => (object)(e.T.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " " + e.Text)).ToList() },
                { "note", "Matched by the app's own folder first, then by name. Data is Windows' count for the connection in use. Nothing is changed." } };
        }
        // the installed apps with My storage's kept walk of Windows' drive (the same list My Apps shows)
        public static List<Storage.App> Installed()
        {
            var apps = Storage.InstalledApps(); Storage.Scan s = null;
            try { s = Storage.Kept(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? ""); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return s != null ? Storage.Fill(apps, s) : apps;
        }
        // QA-069: by the program's full path - the app whose own folder it is in (the deepest), or whose program it is. A path that
        // belongs to none: only an app of exactly this name, never another app's program of the same file name (Update.exe)
        internal static Storage.App FindAt(List<Storage.App> apps, string name, string path)
        {
            if (apps == null || !FullPath(path)) return Find(apps, name);
            return apps.FirstOrDefault(a => a.Exe.Equals(path, StringComparison.OrdinalIgnoreCase))
                ?? apps.Where(a => a.Install != "" && Storage.OwnFolder(a.Install) && path.StartsWith(a.Install.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)).OrderByDescending(a => a.Install.Length).FirstOrDefault()
                ?? apps.FirstOrDefault(a => a.Name.Equals(name ?? "", StringComparison.OrdinalIgnoreCase));
        }
        public static Storage.App Find(List<Storage.App> apps, string name)
        {
            if (string.IsNullOrEmpty(name) || apps == null) return null; string b = Base(name);
            return apps.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? apps.FirstOrDefault(a => a.Exe != "" && Base(a.Exe).Equals(b, StringComparison.OrdinalIgnoreCase))
                ?? (name.Length >= 4 ? apps.FirstOrDefault(a => a.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) : null);   /* a short name ("ui", "app") would match anything */
        }
    }
}
