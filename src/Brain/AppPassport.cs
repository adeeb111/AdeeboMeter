// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Apps › Passport (1.1.9, Adeeb 21 Dec: "a separate one called my apps for application passport because it combines all
// three"). One installed app, with what AdeeboMeter already keeps about it from every page - nothing new is collected:
//   identity   - name, publisher, version, who signed its program, a "publisher changed" line in History
//   PC         - its sessions over 30 days (hours, CPU, highest memory, memory that kept growing, versions seen, crashes)
//   disk       - its install folder and AppData (My storage's kept walk)
//   network    - Windows' own count for 30 days (data by app), its limit, places connected now, ports open to the network
//   privacy    - camera and microphone uses this week, starts with Windows
//   history    - History's lines that name it
// Matching is by the app's own folder first (its programs), then by name; what doesn't match is said, never guessed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    static class AppPassport
    {
        public sealed class P
        {
            public Storage.App App; public string Main = "", Signer = ""; public bool Startup; public int Crashes = -1; public HashSet<string> Exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public double Hours, CpuAvg = double.NaN, CpuMax = double.NaN, MemMaxMb = double.NaN, GpuMax = double.NaN /* graphics memory held, MB - the most in one session */; public int Sessions, Growing, Calls, CallsLag; public DateTime LastUsed = DateTime.MinValue;
            public List<string> Versions = new List<string>(); public long Down = -1, Up = -1; public double CapGb; public string DataName = "";
            public int Cam, Mic; public double CamMin, MicMin; public int PlacesNow = -1; public List<int> Ports = new List<int>();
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
            return name.Length >= 5 && (an.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase) || name.StartsWith(an + " ", StringComparison.OrdinalIgnoreCase));
        }
        // the app's programs: the one the uninstall list names, and the top-level programs in its own folder
        internal static HashSet<string> ExesOf(Storage.App a, out string main)
        {
            var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase); main = a.Exe != "" && File.Exists(a.Exe) ? a.Exe : "";
            if (a.Exe != "") exes.Add(Path.GetFileName(a.Exe));
            try
            {
                if (a.Install != "" && Storage.OwnFolder(a.Install) && Directory.Exists(a.Install))
                {
                    var top = new DirectoryInfo(a.Install).EnumerateFiles("*.exe").Where(x => !x.Name.StartsWith("unins", StringComparison.OrdinalIgnoreCase)).Take(40).ToList();
                    foreach (var x in top) exes.Add(x.Name);
                    if (main == "") { var big = top.OrderByDescending(x => x.Length).FirstOrDefault(); if (big != null) main = big.FullName; }
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            return exes;
        }

        // everything for one app, off the window's thread. sessions, data, cams and conns are passed in so the self-test can feed them
        public static P Build(Storage.App a, Monitor m)
        {
            string main; var exes = ExesOf(a, out main);
            List<Conn> conns = null; if (m != null) try { Dictionary<int, string> names; lock (m.L) names = m.PidNames; conns = Tables.Tcp(true, names, true); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var p = Make(a, exes, main, AppTrack.Read(DateTime.Now.AddDays(-30), "", ""), AppBytes.Fresh(8000), SecWatch.Sessions(DateTime.Today.AddDays(-6)), conns, Ledger.Events(DateTime.Now.AddDays(-30)));
            p.Signer = main != "" ? Signed.Name(main) : "";
            /* 21 Dec PC test: a session is kept only once a program is busy - Edge running quietly was "not seen running in 30 days" */
            if (m != null) try { Dictionary<int, string> names; lock (m.L) names = m.PidNames; if (names != null && names.Values.Any(n => Mine(p, n))) p.LastUsed = DateTime.Now; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { foreach (var it in Startup.List()) if (!it.Off && it.Exe != "" && (exes.Contains(Path.GetFileName(it.Exe)) || (a.Install != "" && it.Exe.StartsWith(a.Install + "\\", StringComparison.OrdinalIgnoreCase)))) { p.Startup = true; break; } } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { var cr = FullView.AppsReadCrashesShared(); if (cr != null && cr.Err == "") p.Crashes = FullView.AppsCountCrashes(cr, exes, a.Install != "" && Storage.OwnFolder(a.Install) ? a.Install : "", main); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (p.Crashes > 0) p.Look.Insert(0, string.Format(CultureInfo.InvariantCulture, "crashed {0} times in 30 days", p.Crashes));
            if (main != "" && p.Signer == "") p.Look.Add("its program has no signature in the file");
            return p;
        }
        internal static P Make(Storage.App a, HashSet<string> exes, string main, List<string[]> sessions, AppBytes.View data, List<SecWatch.Sess> cams, List<Conn> conns, List<Ledger.E> events)
        {
            var p = new P { App = a, Exes = exes, Main = main, At = DateTime.Now };
            // sessions (AppTrack's columns: start, end, program, kind, version, minutes, cpu avg, cpu max, mem start, mem max, mem end, kept growing, ..., lag spikes 15)
            var mine = sessions.Where(c => c.Length >= 16 && Mine(p, c[2])).ToList();
            Func<string, double> D = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
            p.Sessions = mine.Count; p.Hours = mine.Select(c => D(c[5])).Where(v => !double.IsNaN(v) && v > 0).Sum() / 60.0;   /* one unreadable row no longer zeroes the hours */
            var cpu = mine.Select(c => D(c[6])).Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList(); if (cpu.Count > 0) p.CpuAvg = Ring.Middle(cpu.ToArray());   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
            var cmax = mine.Select(c => D(c[7])).Where(v => !double.IsNaN(v)).ToList(); if (cmax.Count > 0) p.CpuMax = cmax.Max();
            var gmax = mine.Where(c => c.Length > 20).Select(c => D(c[20])).Where(v => !double.IsNaN(v)).ToList(); if (gmax.Count > 0) p.GpuMax = gmax.Max();   /* 21 Dec: the most graphics memory (MB) held in one session - AppTrack's column is GpuNow's per-process dedicated memory, not busy % */
            var mmax = mine.Select(c => D(c[9])).Where(v => !double.IsNaN(v)).ToList(); if (mmax.Count > 0) p.MemMaxMb = mmax.Max();
            p.Growing = mine.Count(c => c[11] == "1"); p.Calls = mine.Count(c => c[3] == "call"); p.CallsLag = mine.Count(c => c[3] == "call" && D(c[15]) > 0);
            foreach (var c in mine.OrderBy(c => c[0], StringComparer.Ordinal)) { if (c[4] != "" && (p.Versions.Count == 0 || p.Versions[p.Versions.Count - 1] != c[4])) p.Versions.Add(c[4]); DateTime t; if (c[1] == "running") p.LastUsed = DateTime.Now; else if (DateTime.TryParseExact(c[1], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t > p.LastUsed) p.LastUsed = t; }   /* AppTrack hands an open session as "running" */
            if (p.Versions.Count > 6) p.Versions = p.Versions.Skip(p.Versions.Count - 6).ToList();
            if (p.Growing > 0) p.Look.Add(string.Format(CultureInfo.InvariantCulture, "memory kept growing in {0} sessions", p.Growing));
            // Windows' own data count (the connection in use) and the limit set for it
            if (data != null && data.State == AppBytes.State.Ready)
            {
                var r = data.Days[2].FirstOrDefault(x => Mine(p, x.Name)); if (r != null) { p.Down = r.Down; p.Up = r.Up; p.DataName = r.Name; }
                double cap; var caps = SecWatch.Caps(Cfg.AppCaps); if (r != null && (caps.TryGetValue(r.Name, out cap) || caps.TryGetValue(a.Name, out cap))) { p.CapGb = cap; if ((r.Down + r.Up) / 1073741824.0 >= cap * 0.8) p.Look.Add("over 80% of its data limit"); }
            }
            // the camera and the microphone this week
            var now = DateTime.Now;
            foreach (var s in cams.Where(s => Mine(p, s.App)))
            {
                double mins = ((s.Open ? now : s.Stop) - s.Start).TotalMinutes; if (mins < 0) mins = 0;
                if (s.Sense == "webcam") { p.Cam++; p.CamMin += mins; } else { p.Mic++; p.MicMin += mins; }
            }
            // now: places connected, ports open to the network
            if (conns != null)
            {
                p.PlacesNow = conns.Where(c => c.State == "ESTABLISHED" && Watch.IsPublic(c.RemoteIp) && Mine(p, c.Proc)).Select(c => c.RemoteIp).Distinct().Count();
                p.Ports = conns.Where(c => c.State == "LISTEN" && Mine(p, c.Proc) && SecWatch.ListenKey(c.Proc, c.Local, c.LocalPort) != null).Select(c => c.LocalPort).Distinct().OrderBy(x => x).Take(8).ToList();
                if (p.Ports.Count > 0) p.Look.Add("waits for connections from the network");
            }
            // History's lines that name it
            var words = exes.Select(Base).Where(b => b.Length >= 4).Concat(new[] { a.Name }).Where(w => !string.IsNullOrEmpty(w)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            p.History = events.Where(e => e.Text != null && words.Any(w => e.Text.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).OrderByDescending(e => e.T).Take(10).ToList();
            p.PublisherChanged = p.History.Any(e => e.Text.Contains("publisher changed") || e.Text.Contains("no longer signed"));
            if (p.PublisherChanged) p.Look.Insert(0, "its publisher changed or its signature went");
            return p;
        }

        // the agent's and the command line's answer
        public static Dictionary<string, object> Json(P p)
        {
            Func<double, object> R = v => double.IsNaN(v) ? (object)"" : Math.Round(v, 1);
            var a = p.App; long disk = a.Measured >= 0 ? a.Measured : a.RegKb * 1024;
            return new Dictionary<string, object> {
                { "app", a.Name }, { "publisher", a.Publisher }, { "version", a.Version }, { "program", p.Main }, { "signed_by", p.Main == "" ? "" : p.Signer == "" ? "no signature in the file" : p.Signer },
                { "worth_a_look", p.Look.Cast<object>().ToList() },
                { "pc_30_days", new Dictionary<string, object> { { "sessions", (double)p.Sessions }, { "hours", Math.Round(p.Hours, 1) }, { "cpu_pct_typical", R(p.CpuAvg) }, { "cpu_pct_highest", R(p.CpuMax) }, { "memory_mb_highest", R(p.MemMaxMb) }, { "gpu_mem_mb_highest", R(p.GpuMax) }, { "memory_kept_growing_sessions", (double)p.Growing }, { "crashes", p.Crashes < 0 ? (object)"couldn't read" : (double)p.Crashes }, { "last_used", p.LastUsed == DateTime.MinValue ? "not seen running in 30 days" : p.LastUsed.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "versions_seen", p.Versions.Cast<object>().ToList() } } },
                { "disk", new Dictionary<string, object> { { "install_bytes", disk < 0 ? (object)"" : (double)disk }, { "appdata_bytes", a.Data < 0 ? (object)"" : (double)a.Data }, { "cache_bytes", a.Cache < 0 ? (object)"" : (double)a.Cache } } },
                { "network", new Dictionary<string, object> { { "down_bytes_30_days", p.Down < 0 ? (object)"not in Windows' count" : (double)p.Down }, { "up_bytes_30_days", p.Up < 0 ? (object)"" : (double)p.Up }, { "limit_gb_30_days", p.CapGb > 0 ? (object)p.CapGb : "" }, { "places_connected_now", p.PlacesNow < 0 ? (object)"" : (double)p.PlacesNow }, { "ports_open_to_network", p.Ports.Select(x => (object)(double)x).ToList() }, { "calls", (double)p.Calls }, { "calls_with_lag_spikes", (double)p.CallsLag } } },
                { "privacy_7_days", new Dictionary<string, object> { { "camera_uses", (double)p.Cam }, { "camera_minutes", Math.Round(p.CamMin) }, { "microphone_uses", (double)p.Mic }, { "microphone_minutes", Math.Round(p.MicMin) }, { "starts_with_windows", p.Startup } } },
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
        public static Storage.App Find(List<Storage.App> apps, string name)
        {
            if (string.IsNullOrEmpty(name) || apps == null) return null; string b = Base(name);
            return apps.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? apps.FirstOrDefault(a => a.Exe != "" && Base(a.Exe).Equals(b, StringComparison.OrdinalIgnoreCase))
                ?? (name.Length >= 4 ? apps.FirstOrDefault(a => a.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0) : null);   /* a short name ("ui", "app") would match anything */
        }
    }
}
