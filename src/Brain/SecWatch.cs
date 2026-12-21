// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Security's watchers (1.1.9, Adeeb 21 Dec: "build all" - My Security, its own section). What already watched stays where
// it was and is read from History: a program online for the first time or from Downloads (Watch, kind "app"), a big upload
// (Watch), a new DNS server or gateway (Monitor, kinds "dns" and "net"). New here, each a line in History - never a pop-up:
//   - an app waiting for connections from the network on a port it never used (every 5 minutes; this PC talking to itself is
//     left out, and Windows' own high ports count as one)
//   - the proxy and the hosts file changed (every 15 minutes)
//   - a new start-up item (every 15 minutes)
//   - an app using the camera or the microphone for the first time, and each use kept (every minute) for the Privacy page
//   - an app that uploaded several times its usual amount today (Windows' own per-app count, when it has a new answer)
// The first look at each is learning: what's there already is noted as known, nothing is said. Off with Watch my security
// or with History off (then nothing is kept). No admin, nothing sent, nothing scanned.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace AdeeboMeter
{
    static class SecWatch
    {
        internal const string SeenFile = "secwatch.txt", CamFile = "camuse.txt";
        public static readonly string[] Kinds = { "security", "startup", "app", "dns" };   /* what My Security's "What changed" reads from History */
        public static readonly string[][] Senses = { new[] { "webcam", "Camera" }, new[] { "microphone", "Microphone" } };
        public sealed class Sess { public string Sense = "", App = ""; public DateTime Start, Stop; public bool Open { get { return Stop == DateTime.MinValue; } } }

        static readonly object k = new object();
        static Dictionary<string, DateTime> seen; static List<Sess> cams; static bool dirty, camDirty;
        static DateTime lastListen = DateTime.MinValue, lastSlow = DateTime.MinValue; static int upVer = -1;
        internal static bool Testing;
        internal static readonly List<string[]> Said = new List<string[]>();   /* the self-test's view of what would have gone to History */
        public static volatile int Ver;

        static void Load()
        {
            if (seen != null) return;
            seen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); cams = new List<Sess>();
            if (Testing) return;
            foreach (var r in Store.Read(SeenFile, 6000)) { long t; if (r.Length >= 2 && long.TryParse(r[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) seen[r[0]] = Utc(t); }
            foreach (var r in Store.Read(CamFile, 6000))
            {
                long a, b; if (r.Length < 4 || !long.TryParse(r[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out a) || !long.TryParse(r[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out b)) continue;
                cams.Add(new Sess { Sense = r[0], App = r[1], Start = Utc(a).ToLocalTime(), Stop = b == 0 ? DateTime.MinValue : Utc(b).ToLocalTime() });
            }
        }
        static DateTime Utc(long ticks) { return ticks <= 0 || ticks > DateTime.MaxValue.Ticks ? DateTime.MinValue : new DateTime(ticks, DateTimeKind.Utc); }
        static void Save()
        {
            if (Testing) return;
            if (dirty) { Store.Write(SeenFile, seen.OrderBy(x => x.Value).Select(x => new[] { x.Key, x.Value.Ticks.ToString(CultureInfo.InvariantCulture) })); dirty = false; }
            if (camDirty) { Store.Write(CamFile, cams.Select(c => new[] { c.Sense, c.App, c.Start.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture), c.Open ? "0" : c.Stop.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) })); camDirty = false; }
        }
        public static void Forget() { lock (k) { seen = null; cams = null; dirty = camDirty = false; Store.Delete(SeenFile); Store.Delete(CamFile); } Ver++; }
        internal static void TestingSet(bool on) { Testing = on; }
        public static void ResetForTest() { lock (k) { seen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); cams = new List<Sess>(); Said.Clear(); } }

        // a key seen for the first time: true. learn: the first look at this kind - noted, not new
        static bool Fresh(string key, string kind)
        {
            if (seen.ContainsKey(key)) return false;
            if (seen.Count > 5000) foreach (var old in seen.OrderBy(x => x.Value).Take(500).Select(x => x.Key).ToList()) seen.Remove(old);   /* capped: the oldest go */
            seen[key] = DateTime.UtcNow; dirty = true;
            return seen.ContainsKey("base|" + kind);
        }
        static void Based(string kind) { if (!seen.ContainsKey("base|" + kind)) { seen["base|" + kind] = DateTime.UtcNow; dirty = true; } }
        static void Say(string kind, int lv, string title, string text, string act)
        {
            lock (Said) { Said.Add(new[] { kind, title, text, act }); if (Said.Count > 50) Said.RemoveAt(0); }
            Ver++;
            if (!Testing) try { Notes.Log(kind, lv, title, text, act); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("security watch: " + e.Message); }
        }

        // ---------------------------------------------------------------- the minute (Brain.Flush, off the window's thread)
        public static void Minute(Monitor m)
        {
            if (!Cfg.SecWatch || !Cfg.History || Report.Active) return;
            lock (k)
            {
                Load();
                try { Cams(PcKnowsUses()); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("camera watch: " + e.Message); }
                if (Clock.Since(lastListen).TotalMinutes >= 5)
                {
                    lastListen = DateTime.UtcNow;
                    try { Dictionary<int, string> names; lock (m.L) names = m.PidNames; Listeners(Tables.Tcp(true, names, true)); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("listen watch: " + e.Message); }
                }
                if (Clock.Since(lastSlow).TotalMinutes >= 15)
                {
                    lastSlow = DateTime.UtcNow;
                    try { var p = ProxyReg.Get(); if (p.Read) Proxy(p.On, p.Server, p.Pac); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("proxy watch: " + e.Message); }
                    try { Hosts(ReadHosts()); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hosts watch: " + e.Message); }
                    try { Startup(HwSpecs.StartupApps()); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("startup watch: " + e.Message); }
                    if (DateTime.Now.Minute < 15 || upVer < 0) AppBytes.Refresh();   /* about once an hour: Windows' own per-app count, asked off this thread */
                }
                int v = AppBytes.Version;
                if (v != upVer && !AppBytes.Busy) { upVer = v; try { Uploads(AppBytes.Current); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("upload watch: " + e.Message); } }
                Save();
            }
        }
        static List<PcKnows.Use> PcKnowsUses() { var l = new List<PcKnows.Use>(); foreach (var s in Senses) l.AddRange(PcKnows.Uses(s[0])); return l; }

        // ---------------------------------------------------------------- listening: who waits for connections from the network
        // null: this PC only (loopback) - not exposure. Windows' high ports (49152+) are one key per program: they change every start
        internal static string ListenKey(string proc, string local, int port)
        {
            string ip = local ?? ""; int c = ip.LastIndexOf(':'); if (c > 0) ip = ip.Substring(0, c); ip = ip.Trim('[', ']');
            IPAddress a; if (IPAddress.TryParse(ip, out a) && IPAddress.IsLoopback(a)) return null;
            if (port <= 0) return null;
            return "listen|" + (proc ?? "").ToLowerInvariant() + "|" + (port >= 49152 ? "high" : port.ToString(CultureInfo.InvariantCulture));
        }
        internal static void Listeners(List<Conn> all)
        {
            var now = all.Where(c => c.State == "LISTEN").Select(c => new { c, key = ListenKey(c.Proc, c.Local, c.LocalPort) }).Where(x => x.key != null).GroupBy(x => x.key).Select(g => g.First()).ToList();
            foreach (var x in now)
                if (Fresh(x.key, "listen") && x.c.LocalPort < 49152 && x.c.Pid != Program.MyPid)
                    Say("security", 1, string.Format(CultureInfo.InvariantCulture, "{0} is waiting for connections on port {1}", x.c.Proc, x.c.LocalPort),
                        "Open to your network, not just this PC. Normal for a server or a game you host; otherwise look at what it is.", "conn");
            Based("listen");
        }

        // ---------------------------------------------------------------- the proxy and the hosts file
        internal static void Proxy(bool on, string server, string pac)
        {
            string now = (on ? "on " + server : "off") + (pac != "" ? " pac " + pac : "");
            string was = seen.Where(x => x.Key.StartsWith("proxy|", StringComparison.Ordinal)).OrderByDescending(x => x.Value).Select(x => x.Key.Substring(6)).FirstOrDefault();
            if (was == now) return;
            bool known = seen.ContainsKey("base|proxy");
            foreach (var old in seen.Keys.Where(z => z.StartsWith("proxy|", StringComparison.Ordinal)).ToList()) seen.Remove(old);
            seen["proxy|" + now] = DateTime.UtcNow; dirty = true; Based("proxy");
            if (!known) return;
            if (on || pac != "") Say("security", 1, "A proxy was set: " + Draw.Trunc(on ? server : pac, 60), "Every website now goes through it. Fine if your work or VPN set it; adware sets proxies too.", "secview");
            else Say("security", 0, "The proxy was turned off", "Websites go straight to the internet again.", "secview");
        }
        internal static string ReadHosts()
        {
            string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");
            var fi = new FileInfo(f); if (!fi.Exists || fi.Length > 4 << 20) return "";
            return File.ReadAllText(f);
        }
        // the lines that do something: comments and blank lines left out, spaces made one
        internal static List<string> HostsLines(string text)
        {
            return (text ?? "").Split('\n').Select(l => { int h = l.IndexOf('#'); return System.Text.RegularExpressions.Regex.Replace((h >= 0 ? l.Substring(0, h) : l).Trim(), @"\s+", " "); })
                .Where(l => l != "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        internal static void Hosts(string text)
        {
            var lines = HostsLines(text); string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)))).Replace("-", "").Substring(0, 16);
            string was = seen.Keys.FirstOrDefault(z => z.StartsWith("hosts|", StringComparison.Ordinal));
            if (was == "hosts|" + hash) return;
            bool known = seen.ContainsKey("base|hosts"); int had = 0;
            if (was != null) { seen.Remove(was); had = seen.Count(z => z.Key.StartsWith("hostline|", StringComparison.Ordinal)); }
            foreach (var old in seen.Keys.Where(z => z.StartsWith("hostline|", StringComparison.Ordinal)).ToList()) seen.Remove(old);
            seen["hosts|" + hash] = DateTime.UtcNow; foreach (var l in lines.Take(200)) seen["hostline|" + l] = DateTime.UtcNow; dirty = true; Based("hosts");
            if (!known) return;
            Say("security", 1, "The hosts file changed", string.Format(CultureInfo.InvariantCulture, "It now sends {0} names to fixed addresses (was {1}). Ad blockers and some apps do this; a site that goes to the wrong place starts here.", lines.Count, had), "secview");
        }

        // ---------------------------------------------------------------- start-up items
        internal static void Startup(List<string> items)
        {
            foreach (var n in items.Where(z => !string.IsNullOrEmpty(z)))
                if (Fresh("start|" + n, "start")) Say("startup", 1, "New start-up item: " + Draw.Trunc(n, 60), "It now starts with Windows. Turn it off in Task Manager › Startup apps if you don't need it.", "secview");
            Based("start");
        }

        // ---------------------------------------------------------------- the camera and the microphone
        internal static void Cams(List<PcKnows.Use> uses)
        {
            foreach (var u in uses)
            {
                if (u.Start == DateTime.MinValue || string.IsNullOrEmpty(u.App)) continue;
                string sense = u.What;
                var s = cams.FirstOrDefault(c => c.Sense == sense && c.App.Equals(u.App, StringComparison.OrdinalIgnoreCase) && Math.Abs((c.Start - u.Start).TotalSeconds) < 2);
                if (s == null) { s = new Sess { Sense = sense, App = u.App, Start = u.Start, Stop = u.Now ? DateTime.MinValue : u.Stop }; cams.Add(s); camDirty = true; Ver++; }
                else if (s.Open && !u.Now) { s.Stop = u.Stop; camDirty = true; Ver++; }
                if (Fresh("cam|" + sense + "|" + u.App, "cam"))
                    Say("security", 1, u.App + " used the " + (sense == "webcam" ? "camera" : "microphone") + " for the first time", "Windows' own record says when. Don't know the app? Turn it off in Settings › Privacy & security.", "privacy");
            }
            Based("cam");
            var cut = DateTime.Now.AddDays(-90);
            if (cams.Count > 3000 || cams.Any(c => c.Start < cut)) { cams = cams.Where(c => c.Start >= cut).OrderByDescending(c => c.Start).Take(3000).ToList(); camDirty = true; }
        }
        public static List<Sess> Sessions(DateTime from) { lock (k) { Load(); return cams.Where(c => c.Start >= from || c.Open || c.Stop >= from).Select(c => new Sess { Sense = c.Sense, App = c.App, Start = c.Start, Stop = c.Stop }).OrderBy(c => c.Start).ToList(); } }

        // ---------------------------------------------------------------- an upload well over the app's usual
        // today's upload against its daily average over the 29 days before (Windows' own count): at least 500 MB and 4 times usual,
        // or 1 GB from an app with no upload before
        internal static bool BigUpload(long todayUp, long monthUp, out double usualPerDay)
        {
            usualPerDay = Math.Max(0, monthUp - todayUp) / 29.0;
            if (todayUp < 500L << 20) return false;
            return usualPerDay < 1 << 20 ? todayUp >= 1L << 30 : todayUp >= 4 * usualPerDay;
        }
        internal static void Uploads(AppBytes.View v)
        {
            if (v == null || v.State != AppBytes.State.Ready || v.Days[0].Count == 0) return;
            string day = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (var r in v.Days[0])
            {
                var month = v.Days[2].FirstOrDefault(x => x.Name == r.Name); double usual;
                if (!BigUpload(r.Up, month != null ? month.Up : r.Up, out usual)) continue;
                if (!Fresh("up|" + day + "|" + r.Name, "up")) continue;
                Say("security", 1, string.Format(CultureInfo.InvariantCulture, "{0} uploaded {1} today", r.Name, CareFix.Size(r.Up)), usual < 1 << 20 ? "It hardly uploaded before. Backups and photo syncs do this; if you didn't expect it, look at it." : string.Format(CultureInfo.InvariantCulture, "Usually about {0} a day. Backups and photo syncs do this; if you didn't expect it, look at it.", CareFix.Size((long)usual)), "mynet");
            }
            seen["base|up"] = DateTime.UtcNow;   /* upload judging needs no learning: it compares with Windows' own month */
            foreach (var old in seen.Keys.Where(z => z.StartsWith("up|", StringComparison.Ordinal) && string.CompareOrdinal(z.Substring(3, 10), DateTime.Now.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0).ToList()) seen.Remove(old);
            dirty = true;
        }

        // ---------------------------------------------------------------- what My Security, the tool and the Terminal read
        public static List<Ledger.E> Changes(DateTime from)
        {
            return Ledger.Events(from).Where(e => Kinds.Contains(e.Kind) && e.T >= from).OrderByDescending(e => e.T).ToList();
        }
    }
}
