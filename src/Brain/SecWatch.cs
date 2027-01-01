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
        static DateTime lastListen = DateTime.MinValue, lastSlow = DateTime.MinValue, lastSign = DateTime.MinValue; static int upVer = -1;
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
        public static void Forget() { lock (k) { seen = null; cams = null; sigs = null; dirty = camDirty = false; Store.Delete(SeenFile); Store.Delete(CamFile); Store.Delete(SigFile); } Ver++; }
        internal static void TestingSet(bool on) { Testing = on; }
        public static void ResetForTest() { lock (k) { seen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); cams = new List<Sess>(); sigs = null; remoteState = -1; Said.Clear(); } }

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
            if (!Cfg.History || Cfg.Paused || Report.Active) return;
            try { Away.Minute(DateTime.Now, DriveCheck.IdleSeconds()); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("away: " + e.Message); }
            if (!Cfg.SecWatch) return;
            /* 26 Dec (speed test: Start-up and My Security waited up to 4.9 s for this round): Windows is asked outside the lock the pages
               use; the lock is held only to compare and note. One round at a time */
            if (!System.Threading.Monitor.TryEnter(round)) return;
            try
            {
                Step("remote", delegate { bool now = RemoteNowRead(); return () => Remote(now); });
                Step("camera", delegate { var uses = PcKnowsUses(); return () => Cams(uses); });
                if (Clock.Since(lastListen).TotalMinutes >= 5)
                {
                    lastListen = DateTime.UtcNow; List<Conn> all = null;
                    Step("listen", delegate { Dictionary<int, string> names; lock (m.L) names = m.PidNames; all = Tables.Tcp(true, names, true); return () => { Listeners(all); RdpIn(all); }; });
                    if (all != null) Step("app net", delegate { AppNetNote(m, all); return null; });   /* 1 Jan 2027: the Privacy page's memory of each app, from the list just read */
                    if (Clock.Since(lastSign).TotalMinutes >= 15 && all != null) { lastSign = DateTime.UtcNow; Step("signer", delegate { Signers(all); return null; }); }
                }
                if (Clock.Since(lastSlow).TotalMinutes >= 15)
                {
                    lastSlow = DateTime.UtcNow;
                    Step("proxy", delegate { var p = ProxyReg.Get(); return p.Read ? () => Proxy(p.On, p.Server, p.Pac) : (Action)null; });
                    Step("hosts", delegate { string h = ReadHosts(); return () => Hosts(h); });
                    Step("wifi", delegate
                    {
                        var o = Security.Run("netsh.exe", "wlan show interfaces", 8000); var fl = o == null ? null : LinkInfo.Fields(LinkInfo.ActiveBlock(o)); string ssid = "", auth = "";
                        return fl != null && fl.TryGetValue("SSID", out ssid) && fl.TryGetValue("Authentication", out auth) ? () => Wifi(ssid.Trim(), auth.Trim()) : (Action)null;
                    });
                    Step("startup", delegate { var st = AdeeboMeter.Startup.List().Where(z => !z.Off && z.Name != "").ToList(); return () => { StartupSeen(st); StartupKeys(st); }; });
                    if (DateTime.Now.Minute < 15 || upVer < 0) AppBytes.Refresh();   /* about once an hour: Windows' own per-app count, asked off this thread */
                }
                int v = AppBytes.Version;
                if (v != upVer && !AppBytes.Busy) { upVer = v; Step("upload", delegate { var now = AppBytes.Current; return () => Uploads(now); }); }
                lock (k) { Load(); Save(); }
            }
            finally { System.Threading.Monitor.Exit(round); }
        }
        static readonly object round = new object();
        // one look: read (no lock held), then note what it found (null: nothing to note)
        static void Step(string what, Func<Action> read)
        {
            try { var note = read(); if (note != null) lock (k) { Load(); note(); } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log(what + " watch: " + e.Message); }
        }
        static List<PcKnows.Use> PcKnowsUses() { var l = new List<PcKnows.Use>(); foreach (var s in Senses) l.AddRange(PcKnows.Uses(s[0])); return l; }

        // ---------------------------------------------------------------- listening: who waits for connections from the network
        // null: this PC only (loopback) - not exposure. Windows' high ports (49152+) are one key per program: they change every start
        internal static string ListenKey(string proc, string local, int port)
        {
            string ip = local ?? ""; int c = ip.LastIndexOf(':'); if (c > 0) ip = ip.Substring(0, c); ip = ip.Trim('[', ']');
            IPAddress a; if (IPAddress.TryParse(ip, out a) && IPAddress.IsLoopback(a)) return null;
            if (port <= 0) return null;
            string who = (proc ?? "").ToLowerInvariant(); if (Unnamed(who)) who = "?";   /* 22 Dec: "pid 1520" is another number after each start - and was a new listener each time */
            return "listen|" + who + "|" + (port >= 49152 ? "high" : port.ToString(CultureInfo.InvariantCulture));
        }
        // the program whose window is in front, by the name the connection table uses
        static void AppNetNote(Monitor m, List<Conn> all)
        {
            Dictionary<int, string> names; Dictionary<string, string> hosts; lock (m.L) { names = m.PidNames; hosts = m.IpNames; if (m.IpShared.Count > 0) { hosts = new Dictionary<string, string>(hosts); foreach (var z in m.IpShared) hosts[z.Key] = z.Value; } }
            uint pid = 0; string front = ""; var h = Native.GetForegroundWindow(); if (h != IntPtr.Zero) Native.GetWindowThreadProcessId(h, out pid); if (pid != 0) names.TryGetValue((int)pid, out front);
            if ("ApplicationFrameHost".Equals(front, StringComparison.OrdinalIgnoreCase)) { var inner = Native.FindWindowEx(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null); if (inner != IntPtr.Zero) { Native.GetWindowThreadProcessId(inner, out pid); names.TryGetValue((int)pid, out front); } }   /* a Store app's frame belongs to Windows, the app is inside it */
            AppNet.Note(all, Cfg.IpNames ? hosts : null, front ?? "", DateTime.Now);
        }
        internal static bool Unnamed(string proc) { return string.IsNullOrEmpty(proc) || (proc.StartsWith("pid ", StringComparison.OrdinalIgnoreCase) && proc.Length > 4 && proc.Skip(4).All(char.IsDigit)); }
        // the ports Windows itself keeps open on every PC (RPC, file sharing, nearby devices, update sharing) - known, when it is
        // Windows' own process on them or one it won't name without admin
        static readonly int[] WinPorts = { 135, 139, 445, 5040, 5357, 7680 };
        internal static bool WindowsPort(string proc, int port) { return WinPorts.Contains(port) && (Unnamed(proc) || System.Text.RegularExpressions.Regex.IsMatch(proc, @"^(svchost|system|services|lsass|wininit)(\.exe)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)); }
        internal static void Listeners(List<Conn> all)
        {
            var now = all.Where(c => c.State == "LISTEN").Select(c => new { c, key = ListenKey(c.Proc, c.Local, c.LocalPort) }).Where(x => x.key != null).GroupBy(x => x.key).Select(g => g.First()).ToList();
            foreach (var x in now)
                if (Fresh(x.key, "listen") && x.c.LocalPort < 49152 && x.c.Pid != Program.MyPid && !WindowsPort(x.c.Proc, x.c.LocalPort))
                    Say("security", 1, string.Format(CultureInfo.InvariantCulture, "{0} is waiting for connections on port {1}", Unnamed(x.c.Proc) ? "A program Windows won't name without admin" : x.c.Proc, x.c.LocalPort),
                        "It listens for your network, not just this PC; Windows' firewall may still keep others out. Normal for a server or a game you host. Otherwise look at what it is.", "conn");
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
            var fi = new FileInfo(f); if (!fi.Exists) return ""; if (fi.Length > 4 << 20) return null;   /* too big to read: not known, never "0 names" */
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
            if (text == null) return;
            var lines = HostsLines(text); string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)))).Replace("-", "").Substring(0, 16);
            string was = seen.Keys.FirstOrDefault(z => z.StartsWith("hosts|", StringComparison.Ordinal));
            if (was == "hosts|" + hash) return;
            bool known = seen.ContainsKey("base|hosts"); int had = 0;
            if (was != null) { seen.Remove(was); had = seen.Count(z => z.Key.StartsWith("hostline|", StringComparison.Ordinal)); string n0 = seen.Keys.FirstOrDefault(z => z.StartsWith("hostcount|", StringComparison.Ordinal)); int n1; if (n0 != null && int.TryParse(n0.Substring(10), NumberStyles.Integer, CultureInfo.InvariantCulture, out n1)) had = n1; else if (had >= 200) had = -1;   /* only 200 lines are kept: how many there were isn't known from an older version's list */ }
            foreach (var old in seen.Keys.Where(z => z.StartsWith("hostline|", StringComparison.Ordinal) || z.StartsWith("hostcount|", StringComparison.Ordinal)).ToList()) seen.Remove(old); seen["hostcount|" + lines.Count.ToString(CultureInfo.InvariantCulture)] = DateTime.UtcNow;
            seen["hosts|" + hash] = DateTime.UtcNow; foreach (var l in lines.Take(200)) seen["hostline|" + l] = DateTime.UtcNow; dirty = true; Based("hosts");
            if (!known) return;
            Say("security", 1, "The hosts file changed", string.Format(CultureInfo.InvariantCulture, "It now sends {0} names to fixed addresses (was {1}). Ad blockers and some apps do this; a site that goes to the wrong place starts here.", lines.Count, had < 0 ? "200 or more" : had.ToString(CultureInfo.InvariantCulture)), "secview");
        }

        // ---------------------------------------------------------------- start-up items
        // Microsoft Store apps' tasks are read since 22 Dec: the first look at them only learns what is there, as the first look at
        // the rest did - they are not news
        internal static void StartupSeen(List<Startup.Item> st)
        {
            Startup(st.Where(z => z.Bucket != "Store").Select(z => z.Name).ToList());
            Startup(st.Where(z => z.Bucket == "Store").Select(z => z.Name).ToList(), "startstore");
        }
        internal static void Startup(List<string> items, string kind = "start")
        {
            foreach (var n in items.Where(z => !string.IsNullOrEmpty(z)))
                if (Fresh("start|" + n, kind)) Say("startup", 1, "New start-up item: " + Draw.Trunc(n, 60), "It now starts with Windows. Turn it off in Task Manager › Startup apps if you don't need it.", "secview");
            Based(kind);
        }

        // each entry by its own scope and list too, so two of the same name keep their own first-seen dates (QA-066). The first look
        // takes over the name's date: what was already there doesn't become new today. No second line in History: the name's is enough
        internal static void StartupKeys(List<Startup.Item> items)
        {
            bool first = !seen.ContainsKey("base|startkey");
            foreach (var it in items)
            {
                string key = "start|" + it.Key; if (seen.ContainsKey(key)) continue; DateTime t; Fresh(key, "startkey");
                if (first && seen.TryGetValue("start|" + it.Name, out t)) seen[key] = t;
            }
            Based("startkey");
        }

        // ---------------------------------------------------------------- the camera and the microphone
        // written down now? Off or paused, nothing here is news: no page may say "nothing is using it" or "using it now" from it
        internal static bool Watching { get { return Cfg.History && Cfg.SecWatch && !Cfg.Paused; } }
        static DateTime camsAt = DateTime.MinValue;   /* the last look at who uses them */
        internal static void Cams(List<PcKnows.Use> uses)
        {
            camsAt = DateTime.Now;
            // Windows keeps only each app's newest use. A newer one means the one still open here has ended: when isn't known, but not
            // after the new one began. An app gone from Windows' list isn't using anything either
            foreach (var s in cams.Where(c => c.Open).ToList())
            {
                var u = uses.FirstOrDefault(z => z.What == s.Sense && z.Start != DateTime.MinValue && s.App.Equals(z.App, StringComparison.OrdinalIgnoreCase));
                if (u != null ? (u.Start - s.Start).TotalSeconds >= 2 : uses.Any(z => z.What == s.Sense)) { s.Stop = u != null ? u.Start : s.Start; camDirty = true; Ver++; }
            }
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
            var cut = ClockGuard.Cut(DateTime.Now.AddDays(-90));
            if (cams.Count > 3000 || cams.Any(c => c.Start < cut)) { cams = cams.Where(c => c.Start >= cut).OrderByDescending(c => c.Start).Take(3000).ToList(); camDirty = true; }
        }
        public static List<Sess> Sessions(DateTime from) { lock (k) { Load(); bool now = Testing || Watching; return cams.Select(c => new Sess { Sense = c.Sense, App = c.App, Start = c.Start, Stop = c.Open && !now ? (camsAt > c.Start ? camsAt : c.Start) : c.Stop }).Where(c => c.Start >= from || c.Open || c.Stop >= from).OrderBy(c => c.Start).ToList(); } }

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
            Allowances(v, Caps(Cfg.AppCaps));
            if (v == null || v.State != AppBytes.State.Ready || v.Days[0].Count == 0) return;
            string day = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); bool older = v.Days[2].Sum(z => z.All) > v.Days[1].Sum(z => z.All);   /* Windows counts per network: with nothing older than a week there is no usual yet */
            foreach (var r in v.Days[0])
            {
                var month = v.Days[2].FirstOrDefault(x => x.Name == r.Name); var week = v.Days[1].FirstOrDefault(x => x.Name == r.Name); double usual; long wk = week != null ? Math.Max(0, week.Up - r.Up) : 0;
                if (!older || !BigUpload(r.Up, Math.Max(month != null ? month.Up : r.Up, r.Up + (long)(wk / 6.0 * 29)), out usual)) continue;   /* few days on this network: the last six days say the usual better than a month of blanks */
                if (!Fresh("up|" + day + "|" + r.Name, "up")) continue;
                Say("security", 1, string.Format(CultureInfo.InvariantCulture, "{0} uploaded {1} today", r.Name, CareFix.Size(r.Up)), usual < 1 << 20 ? "It hardly uploaded before. Backups and photo syncs do this; if you didn't expect it, look at it." : string.Format(CultureInfo.InvariantCulture, "Usually about {0} a day. Backups and photo syncs do this; if you didn't expect it, look at it.", CareFix.Size((long)usual)), "mynet");
            }
            seen["base|up"] = DateTime.UtcNow;   /* upload judging needs no learning: it compares with Windows' own month */
            foreach (var old in seen.Keys.Where(z => z.StartsWith("up|", StringComparison.Ordinal) && string.CompareOrdinal(z.Substring(3, 10), DateTime.Now.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0).ToList()) seen.Remove(old);
            dirty = true;
        }

        // ---------------------------------------------------------------- a remote session, and Remote Desktop coming in
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        static bool RemoteNowRead() { try { return GetSystemMetrics(0x1000) != 0; } catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) return false; throw; } }   /* SM_REMOTESESSION */
        static int remoteState = -1;   /* -1 not looked yet, 0 local, 1 remote */
        public static bool RemoteNow { get { return remoteState == 1; } }
        internal static void Remote(bool remote)
        {
            int now = remote ? 1 : 0; if (remoteState == now) return; bool first = remoteState < 0; remoteState = now; Ver++;
            if (first && !remote) return;
            if (remote) Say("security", 1, "This Windows session is remote", "Someone is using this PC through Remote Desktop or a similar tool. Expected if it's you from another PC.", "secview");
            else Say("security", 0, "The remote session ended", "This PC is used at its own screen again.", "secview");
        }
        internal static void RdpIn(List<Conn> all)
        {
            foreach (var c in all.Where(z => z.State == "ESTABLISHED" && z.LocalPort == 3389 && !string.IsNullOrEmpty(z.RemoteIp)).GroupBy(z => z.RemoteIp).Select(g => g.First()))
                if (Fresh("rdp|" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + c.RemoteIp, "rdp"))
                    Say("security", 1, "Someone connected by Remote Desktop from " + c.RemoteIp, "Remote Desktop is open on this PC. If it wasn't you or your IT team, turn it off in Settings › System › Remote Desktop.", "conn");
            Based("rdp");
        }

        // ---------------------------------------------------------------- an app's identity: same file path, another publisher
        sealed class Sig { public string Stamp = "", Signer = ""; }
        static Dictionary<string, Sig> sigs; static bool sigDirty; internal const string SigFile = "secsign.txt";
        static void LoadSigs() { if (sigs != null) return; sigs = new Dictionary<string, Sig>(StringComparer.OrdinalIgnoreCase); if (Testing) return; foreach (var r in Store.Read(SigFile, 1000)) if (r.Length >= 3) sigs[r[0]] = new Sig { Stamp = r[1], Signer = r[2] }; }
        // the programs online now: a path seen before whose file changed is checked again; a new publisher, or none, is said
        internal static void Signers(List<Conn> all)
        {
            var paths = all.Where(c => c.State == "ESTABLISHED" && Watch.IsPublic(c.RemoteIp) && c.Pid != Program.MyPid && c.Pid > 4).Select(c => c.Pid).Distinct().Take(60).Select(pid => { try { return Native.ExePath(pid); } catch (Exception e) { if (e is OutOfMemoryException) throw; return ""; } }).Where(p => p != "").Distinct(StringComparer.OrdinalIgnoreCase).Take(40).ToList();
            foreach (var p in paths) { string stamp; try { var fi = new FileInfo(p); if (!fi.Exists) continue; stamp = fi.Length.ToString(CultureInfo.InvariantCulture) + "|" + fi.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture); } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; } SignerSeen(p, stamp, () => SignerOf(p)); }
        }
        // who signed it; "" = nobody, null = the file couldn't be read now (another program holds it, an update is being written) - never "unsigned"
        internal static string SignerOf(string path)
        {
            string s = Signed.Name(path); if (s != "") return s; if (!Readable(path)) return null; return Signed.Name(path);   /* read once more: it may have been busy a moment ago */
        }
        internal static bool Readable(string path) { try { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) return f.Length == 0 || f.ReadByte() >= 0; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        internal static void SignerSeen(string path, string stamp, Func<string> signer)
        {
            Sig s; lock (k) { LoadSigs(); if (sigs.TryGetValue(path, out s) && s.Stamp == stamp) return; }
            string now = signer(), app = Path.GetFileName(path);   /* reading a signature is slow: outside the lock */ if (now == null) return;   /* couldn't be read: nothing is noted, and it is looked at again next time */
            lock (k) SignerNote(path, stamp, now, app, s);
        }
        static void SignerNote(string path, string stamp, string now, string app, Sig s)
        {
            LoadSigs();
            if (s != null && s.Signer != "" && !s.Signer.Equals(now, StringComparison.OrdinalIgnoreCase))
            {
                if (now == "") Say("security", 2, app + " is no longer signed", "It was signed by " + s.Signer + ". After an update this file has no valid signature - if you didn't update it, look at it.", "conn");
                else Say("security", 2, app + "'s publisher changed", "It was signed by " + s.Signer + ", now by " + now + ". Fine after a company rename; otherwise the file may have been replaced.", "conn");
            }
            if (sigs.Count > 800) foreach (var old in sigs.Keys.Take(100).ToList()) sigs.Remove(old);
            sigs[path] = new Sig { Stamp = stamp, Signer = now }; sigDirty = true;
            if (!Testing && sigDirty) { Store.Write(SigFile, sigs.Select(x => new[] { x.Key, x.Value.Stamp, x.Value.Signer })); sigDirty = false; }
        }

        // ---------------------------------------------------------------- Wi-Fi that got less secure under the same name
        // 3 WPA3 or Enhanced Open, 2 WPA2, 1 WPA, 0 open or WEP; -1 unknown
        internal static int WifiRank(string auth)
        {
            string a = (auth ?? "").ToUpperInvariant();
            if (a == "") return -1; if (a.Contains("WPA3") || a.Contains("OWE") || a.Contains("ENHANCED OPEN")) return 3; if (a.Contains("WPA2")) return 2; if (a.Contains("WPA")) return 1;
            if (a.Contains("WEP") || System.Text.RegularExpressions.Regex.IsMatch(a, "^(OPEN|NONE|OUVERT|OFFEN|ABIERT|APERT|ABERT|OTWARTE)")) return 0; return -1;
        }
        internal static void Wifi(string ssid, string auth)
        {
            int r = WifiRank(auth); if (ssid == "" || r < 0) return;
            string pre = "wifisec|" + ssid + "|"; var had = seen.Keys.Where(z => z.StartsWith(pre, StringComparison.Ordinal)).Select(z => { int v; return int.TryParse(z.Substring(pre.Length), out v) ? v : -1; }).DefaultIfEmpty(-1).Max();
            if (r > had) { foreach (var old in seen.Keys.Where(z => z.StartsWith(pre, StringComparison.Ordinal)).ToList()) seen.Remove(old); seen[pre + r.ToString(CultureInfo.InvariantCulture)] = DateTime.UtcNow; dirty = true; return; }
            seen["base|wifidown"] = DateTime.UtcNow;   /* WPA3 to WPA2 is what one router's two bands do all day: only a fall to WPA, WEP or open is said */
            if (had >= 2 && r < 2 && Fresh("wifidown|" + ssid + "|" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "wifidown"))
                Say("security", r <= 0 ? 2 : 1, "Wi-Fi \"" + Draw.Trunc(ssid, 40) + "\" is less secure now", "It was " + (had == 3 ? "WPA3" : "WPA2") + " before, now " + auth + ". Someone may be copying your network's name - don't sign in to anything until you've checked the router.", "link");
            seen["base|wifidown"] = DateTime.UtcNow;
        }

        // ---------------------------------------------------------------- per-app data limits (Settings: Cfg.AppCaps, GB in 30 days)
        internal static Dictionary<string, double> Caps(string s)
        {
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (s ?? "").Split(new[] { ';', ',', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.LastIndexOf('='); if (eq <= 0) continue; double gb;
                string n = part.Substring(0, eq).Trim(); if (n == "" || n.Length > 60) continue;
                if (double.TryParse(part.Substring(eq + 1).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out gb) && gb > 0 && gb < 100000) d[n] = gb;
            }
            return d;
        }
        internal static string CapsText(Dictionary<string, double> d) { return string.Join("; ", d.Select(x => x.Key + "=" + x.Value.ToString("0.##", CultureInfo.InvariantCulture))); }
        internal static void Allowances(AppBytes.View v, Dictionary<string, double> caps)
        {
            if (caps.Count == 0 || v == null || v.State != AppBytes.State.Ready) return; string month = DateTime.Now.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            seen["base|cap"] = DateTime.UtcNow;   /* no learning: the user set the limit, every crossing is said */
            foreach (var c in caps)
            {
                var r = v.Days[2].FirstOrDefault(x => x.Name.Equals(c.Key, StringComparison.OrdinalIgnoreCase) || x.Name.StartsWith(c.Key + " ", StringComparison.OrdinalIgnoreCase)); if (r == null) continue;
                double used = r.All / 1073741824.0, pct = 100 * used / c.Value; int step = pct >= 100 ? 100 : pct >= 80 ? 80 : 0; if (step == 0) continue;
                if (!Fresh("cap|" + month + "|" + c.Key + "|" + step, "cap")) continue;
                Say("usage", step == 100 ? 2 : 1, string.Format(CultureInfo.InvariantCulture, "{0} used {1:0.#} GB of its {2:0.#} GB", r.Name, used, c.Value), step == 100 ? "Over the limit you set for 30 days. Nothing is blocked - AdeeboMeter only counts." : "80% of the limit you set for 30 days.", "mynet");
            }
            seen["base|cap"] = DateTime.UtcNow;
        }

        // ---------------------------------------------------------------- what My Security, the tool and the Terminal read
        // "Expected": the user marked a line fine - the same kind and title stays out of My Security's list (it stays in History)
        static string AckKey(Ledger.E e) { string t = e.Text ?? ""; int d = t.IndexOf(" - ", StringComparison.Ordinal); return "ok|" + e.Kind + "|" + (d > 0 ? t.Substring(0, d) : t).Trim().ToLowerInvariant(); }
        public static bool Acked(Ledger.E e) { lock (k) { Load(); return seen.ContainsKey(AckKey(e)); } }
        public static void Ack(Ledger.E e) { lock (k) { Load(); seen[AckKey(e)] = DateTime.UtcNow; dirty = true; Save(); } Ver++; }
        public static void UnackAll() { lock (k) { Load(); foreach (var x in seen.Keys.Where(z => z.StartsWith("ok|", StringComparison.Ordinal)).ToList()) seen.Remove(x); dirty = true; Save(); } Ver++; }
        // when a key was first noted (MinValue: never) - My Apps › Start-up says "new since"
        public static DateTime FirstSeen(string key) { lock (k) { Load(); DateTime t; return seen.TryGetValue(key, out t) ? t.ToLocalTime() : DateTime.MinValue; } }
        public static List<Ledger.E> Changes(DateTime from)
        {
            return Ledger.Events(from).Where(e => Kinds.Contains(e.Kind) && e.T >= from).OrderByDescending(e => e.T).ToList();
        }
    }

    // ================================================================== While you were away (1.1.9, Adeeb 21 Dec)
    // When you come back after 2 hours or more without touching the PC (or after sleep), one card on My Security: what History
    // has for that time - data used, updates, new start-up items, apps online for the first time, dropouts, security lines -
    // and how much of the time was watched (asleep or closed is a gap, said as one). Nothing pops up.
    static class Away
    {
        public sealed class Sum { public DateTime From, To; public int Minutes, Watched, Updates, Startup, NewApps, Drops, Security; public double DownMb, UpMb; }
        static DateTime lastActive = DateTime.MinValue; static bool seeded; static Sum last; public static volatile int Ver; static DateTime dismissed = DateTime.MinValue;
        public static Sum Last { get { var s = last; return s != null && s.To > dismissed && (DateTime.Now - s.To).TotalHours < 12 ? s : null; } }
        public static void Dismiss() { dismissed = DateTime.Now; Ver++; }
        internal static void Here(DateTime now, double idleSec) { if (idleSec < 120) { seeded = true; lastActive = now; } }
        public static void Minute(DateTime now, double idleSec)
        {
            if (idleSec >= 120) return;
            if (!seeded) { seeded = true; try { var h = Mins.Read(now.AddHours(-24), now.AddMinutes(-2)); if (h.Count > 0) lastActive = h[h.Count - 1].T; } catch (Exception e) { if (e is OutOfMemoryException) throw; } }   /* a restart (or a shut-down night) is an absence too */
            if (lastActive != DateTime.MinValue && (now - lastActive).TotalHours >= 2) { last = Build(lastActive, now, Mins.Read(lastActive, now), Ledger.Events(lastActive).Where(e => e.T <= now).ToList()); Ver++; }
            lastActive = now;
        }
        internal static Sum Build(DateTime from, DateTime to, List<Mins.M1> mins, List<Ledger.E> ev)
        {
            var s = new Sum { From = from, To = to, Minutes = (int)Math.Round((to - from).TotalMinutes), Watched = mins.Count };
            foreach (var h in mins) { if (!double.IsNaN(h.MbDown)) s.DownMb += h.MbDown; if (!double.IsNaN(h.MbUp)) s.UpMb += h.MbUp; }
            s.Updates = ev.Count(e => e.Kind == "update"); s.Startup = ev.Count(e => e.Kind == "startup"); s.NewApps = ev.Count(e => e.Kind == "app" && e.Lv != 3);   /* level 3: what an app did (AppNet), not a new one */
            { var at = DateTime.MinValue; foreach (var e in ev.Where(e => (e.Kind == "inet" || e.Kind == "wifi" || e.Kind == "gw") && e.Lv == 2).OrderBy(e => e.T)) { if (at == DateTime.MinValue || (e.T - at).TotalMinutes > 2) s.Drops++; at = e.T; } }   /* 22 Dec: the Wi-Fi, the router and the internet each write a line for one dropout */ s.Security = ev.Count(e => e.Kind == "security" && (e.Lv == 1 || e.Lv == 2));
            return s;
        }
        internal static void SetForTest(Sum s) { last = s; dismissed = DateTime.MinValue; seeded = true; Ver++; }
    }

    // ================================================================== Before and after (1.1.9): a mark, then History's averages
    // before it (up to 24 hours) against since it (30 minutes at least), judged with the agents' own tolerances (AgentDoor.Verify)
    static class BeforeAfter
    {
        const string File0 = "before-after.txt";
        public static DateTime Mark { get { var r = Store.Read(File0, 4); long t; return r.Count > 0 && r[r.Count - 1].Length > 0 && long.TryParse(r[r.Count - 1][0], NumberStyles.Integer, CultureInfo.InvariantCulture, out t) && t > 0 && t < DateTime.MaxValue.Ticks ? new DateTime(t, DateTimeKind.Local) : DateTime.MinValue; } }
        public static void Save(string why) { Store.Write(File0, new[] { new[] { DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture), (why ?? "").Replace("\t", " ") } }); try { Ledger.Record(DateTime.Now, "mark", 0, "Before-and-after mark" + (string.IsNullOrEmpty(why) ? "" : ": " + why), "", true); } catch (Exception e) { if (e is OutOfMemoryException) throw; } }
        public static void Clear() { Store.Delete(File0); }
        static double Med(IEnumerable<double> v) { return Ring.Middle(v.Where(x => !double.IsNaN(x) && x >= 0).ToArray()); }   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
        internal static Dictionary<string, double> Avg(List<Mins.M1> mins)
        {
            return new Dictionary<string, double> { { "internet_ms", Med(mins.Select(h => h.Net)) }, { "router_ms", Med(mins.Select(h => h.Gw)) }, { "internet_lost_pct", mins.Count == 0 ? double.NaN : mins.Where(h => !double.IsNaN(h.Loss)).Select(h => h.Loss).DefaultIfEmpty(double.NaN).Average() }, { "cpu_pct", Med(mins.Select(h => h.Cpu)) }, { "memory_used_pct", Med(mins.Select(h => h.Mem)) } };
        }
        // null: no mark, or under 30 minutes since it
        public static Dictionary<string, object> Compare(DateTime mark, DateTime now, Func<DateTime, DateTime, List<Mins.M1>> read)
        {
            if (mark == DateTime.MinValue || (now - mark).TotalMinutes < 30) return null;
            var before = read(mark.AddHours(-24), mark); var after = read(mark, now);
            var d = AgentDoor.Verify(Avg(before), Avg(after), mark.AddHours(-24), now); d["minutes_before"] = (double)before.Count; d["minutes_after"] = (double)after.Count; return d;
        }
    }

    // the History's minutes between two times (each day's file, read as the History page reads it): delays, loss, CPU, memory, data
    static class Mins
    {
        public sealed class M1 { public DateTime T; public double Gw, Net, Loss, Cpu, Mem, MbDown, MbUp; }
        public static List<M1> Read(DateTime from, DateTime to)
        {
            var l = new List<M1>(); if (to <= from) return l;
            for (var d = from.Date; d <= to.Date && l.Count < 20000; d = d.AddDays(1))
            {
                History.Day day; try { day = History.Load(d); } catch (Exception e) { if (e is OutOfMemoryException) throw; continue; }
                if (day == null) continue;
                foreach (var r in day.M)
                {
                    if (r.Length < 15) continue; var t = d.AddSeconds(r[0]); if (t < from || t >= to) continue;
                    l.Add(new M1 { T = t, Cpu = r[2], Mem = r[3], Gw = r[5], Net = r[6], Loss = r[11], MbDown = r[13], MbUp = r[14] });
                }
            }
            return l;
        }
    }
}
