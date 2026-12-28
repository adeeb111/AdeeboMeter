// AdeeboMeter for Linux - what a machine nobody looks at needs somebody to know: a service that failed or keeps stopping, a disk that is
// filling up or going bad, security updates that wait, and why it started again. It only reads: nothing is started, stopped, fetched or changed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // one short question to a program of the system's own, with an end to it
    static class Tool
    {
        internal static string Find(string name) { foreach (var d in new[] { "/usr/bin/", "/bin/", "/usr/sbin/" }) if (File.Exists(d + name)) return d + name; return ""; }
        // what it printed; null = it isn't there, it failed, or it took too long
        public static string Ask(string name, int ms, params string[] args)
        {
            string f = Find(name); if (f == "") return null; var i = new ProcessStartInfo(f) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = "/" };
            foreach (var a in args) i.ArgumentList.Add(a); i.Environment["LC_ALL"] = "C"; i.Environment["SYSTEMD_PAGER"] = ""; i.Environment["SYSTEMD_COLORS"] = "0";
            try
            {
                using (var p = Process.Start(i))
                {
                    var text = new StringBuilder(); bool big = false; p.StandardInput.Close(); p.ErrorDataReceived += delegate { };
                    p.OutputDataReceived += (o, e) => { if (e.Data != null) lock (text) if (text.Length + e.Data.Length < 4 << 20) text.Append(e.Data).Append('\n'); else big = true; };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine(); if (!p.WaitForExit(ms)) { try { p.Kill(true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } return null; }
                    var rest = new Thread(p.WaitForExit) { IsBackground = true }; rest.Start(); if (!rest.Join(2000)) return null;   /* the last lines */
                    lock (text) return p.ExitCode == 0 && !big ? text.ToString() : null;
                }
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is IOException) { Program.Log(name + ": " + e.Message); return null; }
        }
    }

    sealed class Unit { public string Id = "", Name = "", Active = "", Sub = "", Result = ""; public long Starts; }
    sealed class Room { public string At = "", Type = "", Dev = ""; public double FreeGb, Gb; public bool ReadOnly; public long Errors = -1; public double FullIn = double.NaN; public int Lv; }

    // troubles that last: said when one starts, said when it is over, and not again and again for one that comes and goes
    sealed class Troubles
    {
        sealed class T { public int Lv; public string Kind = "", Over = ""; public DateTime Seen; public List<DateTime> Times = new List<DateTime>(); }
        readonly Dictionary<string, T> on = new Dictionary<string, T>(StringComparer.Ordinal), was = new Dictionary<string, T>(StringComparer.Ordinal); readonly string file; bool dirty;
        public Troubles(string file) { this.file = file; }
        public void Load() { foreach (var r in Store.Read(file)) { int lv; if (r.Length == 4 && int.TryParse(r[1], NumberStyles.None, CultureInfo.InvariantCulture, out lv) && lv >= 1 && lv <= 2) on[r[0]] = new T { Lv = lv, Kind = r[2], Over = r[3], Seen = Clock.Mono, Times = new List<DateTime> { Clock.Mono } }; } }
        public void Is(string key, string kind, int lv, string text, string over)
        {
            var now = Clock.Mono; T t; if (on.TryGetValue(key, out t)) { t.Seen = now; if (lv <= t.Lv) return; t.Lv = lv; Notes.Log(kind, lv, text, "", ""); dirty = true; return; }
            if (!was.TryGetValue(key, out t)) t = new T(); t.Kind = kind; t.Over = over; t.Lv = lv; t.Seen = now; t.Times.RemoveAll(x => (now - x).TotalHours > 24); t.Times.Add(now); on[key] = t; was.Remove(key); if (was.Count > 500) was.Clear(); Notes.Log(kind, lv, text, "", ""); dirty = true;
        }
        // mine: the keys that were looked at just now. A trouble that wasn't looked at isn't over
        public void Done(Func<string, bool> mine)
        {
            var now = Clock.Mono; foreach (var k in on.Keys.Where(mine).ToList()) { var t = on[k]; if ((now - t.Seen).TotalMinutes < Math.Min(360, 5 * Math.Pow(2, t.Times.Count - 1))) continue; on.Remove(k); was[k] = t; dirty = true; if (t.Over != "") Notes.Log(t.Kind, 0, t.Over, "", ""); }
            if (dirty) { dirty = false; Store.Write(file, on.Select(x => new[] { x.Key, x.Value.Lv.ToString(CultureInfo.InvariantCulture), x.Value.Kind, x.Value.Over })); }
        }
    }

    // everything known about the machine at one moment; replaced as a whole. null = that can't be read here, never "none"
    sealed class HostNow
    {
        public List<Unit> Failed, Looping; public int Services; public List<Room> Rooms = new List<Room>(); public List<string> Hidden = new List<string>();
        public int Waiting = -1, Security = -1; public double ListDays = double.NaN; public bool? Restart; public string RestartWhy = "", Why = "", Kernel = ""; public DateTime Booted; public bool Looked;
    }

    static class Host
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public static volatile HostNow Now = new HostNow(); static Troubles troubles = new Troubles("troubles.txt");
        internal static Func<string> Units = () => Tool.Ask("systemctl", 15000, "show", "*.service", "--no-pager", "--property=Id,Description,LoadState,ActiveState,SubState,Result,NRestarts");
        internal static Func<string> Apt = () => Tool.Ask("apt-get", 120000, "-s", "-q", "-o", "Debug::NoLocking=1", "-o", "APT::Get::Show-User-Simulation-Note=0", "upgrade", "--with-new-pkgs");
        static string Clean(string s, int max) { s = new string((s ?? "").Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? ' ' : c).ToArray()).Trim(); return s.Length > max ? s.Substring(0, max) + "..." : s; }

        // ---------- services
        internal static List<Unit> Read(string text)
        {
            var l = new List<Unit>(); if (text == null) return null; var u = new Unit(); bool loaded = false; Action end = () => { if (u.Id != "" && loaded && u.Id != "adeebometer.service") l.Add(u); u = new Unit(); loaded = false; };
            foreach (var x in text.Split('\n'))
            {
                if (x.Trim() == "") { end(); continue; } int i = x.IndexOf('='); if (i < 0) continue; string v = x.Substring(i + 1);
                switch (x.Substring(0, i)) { case "Id": u.Id = Clean(v, 120); break; case "Description": u.Name = Clean(v, 80); break; case "LoadState": loaded = v == "loaded"; break; case "ActiveState": u.Active = v; break; case "SubState": u.Sub = v; break; case "Result": u.Result = v; break; case "NRestarts": long.TryParse(v, NumberStyles.None, C, out u.Starts); break; }
            }
            end(); return l;
        }
        internal static string Called(Unit u) { return u.Name == "" || u.Name == u.Id ? u.Id : u.Name + " (" + u.Id + ")"; }
        static string Because(Unit u)
        {
            switch (u.Result) { case "exit-code": return "it ended with an error"; case "signal": case "core-dump": return "it crashed"; case "timeout": return "it took too long"; case "watchdog": return "it stopped answering"; case "oom-kill": return "memory ran out"; case "start-limit-hit": return "it failed too many times in a row"; case "resources": return "the system couldn't give it what it needs"; default: return ""; }
        }
        // a service that is started again and again never stays "failed": three new starts in ten minutes tell it
        static readonly Dictionary<string, List<KeyValuePair<DateTime, long>>> starts = new Dictionary<string, List<KeyValuePair<DateTime, long>>>(StringComparer.Ordinal);
        internal static long Again(Unit u)
        {
            List<KeyValuePair<DateTime, long>> l; var now = Clock.Mono; if (!starts.TryGetValue(u.Id, out l)) { if (u.Starts == 0) return 0; starts[u.Id] = l = new List<KeyValuePair<DateTime, long>>(); }
            if (l.Count > 0 && u.Starts < l[l.Count - 1].Value) l.Clear(); l.Add(new KeyValuePair<DateTime, long>(now, u.Starts)); l.RemoveAll(x => (now - x.Key).TotalMinutes > 10.5); return u.Starts - l[0].Value;
        }
        static void Services(HostNow h)
        {
            var l = Read(Units()); if (l == null || l.Count == 0) return; h.Services = l.Count; h.Failed = l.Where(u => u.Active == "failed").ToList(); h.Looping = l.Where(u => { long n = Again(u); return n >= 3 && u.Active != "failed"; }).ToList(); var ids = new HashSet<string>(l.Select(u => u.Id)); foreach (var k in starts.Keys.Where(k => !ids.Contains(k)).ToList()) starts.Remove(k);
            foreach (var u in h.Failed) { string b = Because(u); troubles.Is("s:" + u.Id, "service", 2, Called(u) + " failed" + (b == "" ? "." : ": " + b + "."), Called(u) + " is no longer failed."); }
            foreach (var u in h.Looping) troubles.Is("s:" + u.Id, "service", 2, Called(u) + " keeps stopping and being started again.", Called(u) + " stays up again.");
            var busy = new HashSet<string>(l.Where(u => u.Active == "activating" || u.Active == "deactivating" || u.Active == "reloading").Select(u => "s:" + u.Id)); troubles.Done(k => k.StartsWith("s:", StringComparison.Ordinal) && !busy.Contains(k));   /* on its way: neither well nor failed yet */
        }

        // ---------- the drives
        static readonly HashSet<string> Real = new HashSet<string> { "ext2", "ext3", "ext4", "xfs", "btrfs", "f2fs", "vfat", "exfat", "ntfs", "ntfs3", "fuseblk", "zfs", "bcachefs" };
        static string Plain(string s) { return Regex.Replace(s, @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString()); }
        internal sealed class Mount { public string At = "", Type = "", Dev = "", Num = ""; public bool ReadOnly; }
        // the drives as they are mounted: each once, the state of the drive itself (this service sees everything read-only), and what lies hidden under something else
        internal static List<Mount> Mounts(string text, List<string> hidden)
        {
            var at = new Dictionary<string, Mount>(StringComparer.Ordinal); var all = new List<Mount>();
            foreach (var x in text.Split('\n'))
            {
                int i = x.IndexOf(" - ", StringComparison.Ordinal); if (i < 0) continue; var a = x.Substring(0, i).Split(' '); var b = x.Substring(i + 3).Split(' '); if (a.Length < 6 || b.Length < 3) continue;
                var m = new Mount { At = Plain(a[4]), Type = b[0], Dev = Plain(b[1]), Num = a[2], ReadOnly = b[2].Split(',').Contains("ro") }; at[m.At] = m; if (Real.Contains(m.Type) && !m.Dev.StartsWith("/dev/loop", StringComparison.Ordinal) && (m.Dev.StartsWith("/dev/", StringComparison.Ordinal) || m.Type == "zfs")) all.Add(m);
            }
            var r = new List<Mount>(); foreach (var g in all.GroupBy(m => m.Dev)) { var m = g.Where(x => at[x.At] == x && !Under(x.At, at)).OrderBy(x => x.At.Length).FirstOrDefault(); if (m != null) r.Add(m); else hidden.Add(g.OrderBy(x => x.At.Length).First().At); } return r.OrderBy(m => m.At, StringComparer.Ordinal).ToList();
        }
        static bool Under(string p, Dictionary<string, Mount> at) { for (int i = p.LastIndexOf('/'); i > 0; i = p.LastIndexOf('/', i - 1)) { Mount m; if (at.TryGetValue(p.Substring(0, i), out m) && m.Dev == "tmpfs" && (p.StartsWith("/home/", StringComparison.Ordinal) || p.StartsWith("/root/", StringComparison.Ordinal))) return true; } return false; }
        // a small partition (the one it starts from) is judged by its share, a normal one the way the app judges drives
        internal static int Level(double free, double all) { if (!(all > 0)) return 0; if (all >= 8) return Situation.RoomLv(free, all); double p = free / all; return p < 0.02 ? 2 : p < 0.08 ? 1 : 0; }
        // the last two weeks, one reading a day: days until it's full at this pace. Not a number unless the days really lie on a line
        internal static double FullIn(List<KeyValuePair<double, double>> days, double free)
        {
            if (days.Count < 5) return double.NaN; double n = days.Count, mx = days.Average(d => d.Key), my = days.Average(d => d.Value), xx = days.Sum(d => (d.Key - mx) * (d.Key - mx)), xy = days.Sum(d => (d.Key - mx) * (d.Value - my)), yy = days.Sum(d => (d.Value - my) * (d.Value - my));
            if (xx <= 0 || yy <= 0) return double.NaN; double slope = xy / xx, fit = xy * xy / (xx * yy); var end = days.OrderBy(d => d.Key).Skip(days.Count - 3).ToList(); return slope >= 0 || fit < 0.8 || end[2].Value >= end[0].Value ? double.NaN : free / -slope;
        }
        internal static Func<string, double[]> Space = p => { try { var d = new DriveInfo(p); return new[] { d.AvailableFreeSpace / 1073741824.0, d.TotalSize / 1073741824.0 }; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return null; } };
        const string RoomFile = "room.txt"; static readonly HashSet<string> wrote = new HashSet<string>(StringComparer.Ordinal);
        static void Drives(HostNow h)
        {
            string text = Sys.Read("/proc/self/mountinfo"); if (text == "") return; var mounts = Mounts(text, h.Hidden); double day = Math.Floor(Clocks.Seconds(Clocks.Utc()) / 86400); bool clock = Clocks.Set, more = false; var old = Store.Read(RoomFile).Where(r => r.Length == 4).ToList(); string mine = mounts.Where(m => m.At == "/" || Cfg.DataDir.StartsWith(m.At + "/", StringComparison.Ordinal) || Cfg.DataDir == m.At).OrderByDescending(m => m.At.Length).Select(m => m.At).FirstOrDefault() ?? "";
            var seen = new HashSet<string>(StringComparer.Ordinal); foreach (var m in mounts)
            {
                var s = Space(m.At); if (s == null || !(s[1] > 0)) continue; var r = new Room { At = Clean(m.At, 120), Type = m.Type, Dev = Clean(m.Dev, 80), FreeGb = s[0], Gb = s[1], ReadOnly = m.ReadOnly, Lv = m.ReadOnly ? 0 : Level(s[0], s[1]) }; h.Rooms.Add(r); seen.Add(r.At);
                string dev = m.Dev; if (m.Type.StartsWith("ext", StringComparison.Ordinal)) foreach (var d in Sys.Dirs("/sys/fs/ext4").Select(x => Path.GetFileName(x))) if (Sys.Read("/sys/class/block/" + d + "/dev").Trim() == m.Num) { long e = Sys.Num("/sys/fs/ext4/" + d + "/errors_count"); if (e >= 0) r.Errors = e; }
                string k = r.At.Replace('\t', ' '); double was; var days = new List<KeyValuePair<double, double>>(); foreach (var o in old) { double dd, f, g; if (o[0] == k && double.TryParse(o[1], NumberStyles.Float, C, out dd) && double.TryParse(o[2], NumberStyles.Float, C, out f) && double.TryParse(o[3], NumberStyles.Float, C, out g) && Math.Abs(g - r.Gb) < r.Gb * 0.01 && dd > day - 14 && dd < day) days.Add(new KeyValuePair<double, double>(dd, f)); }
                if (clock) { was = FullIn(days.Concat(new[] { new KeyValuePair<double, double>(day, r.FreeGb) }).ToList(), r.FreeGb); if (was < 90) r.FullIn = was; if (!old.Any(o => o[0] == k && o[1] == day.ToString(C))) { old.Add(new[] { k, day.ToString(C), r.FreeGb.ToString("0.000", C), r.Gb.ToString("0.000", C) }); more = true; } }
                string name = r.At == "/" ? "The disk" : "The disk at " + r.At;
                if (r.Lv > 0 && r.At != mine && !r.ReadOnly) troubles.Is("d:full:" + r.At, "storage", r.Lv, name + " is almost full: " + r.FreeGb.ToString("0.0", C) + " GB free.", name + " has room again.");   /* the one that holds the history is Health's */
                if (r.Lv == 0 && r.FullIn <= 14) troubles.Is("d:pace:" + r.At, "storage", 1, name + " fills up: at this pace it is full in about " + Days(r.FullIn) + ".", name + " no longer fills up that fast.");
                if (!m.ReadOnly) wrote.Add(m.At); else if (wrote.Contains(m.At) && r.At != mine) troubles.Is("d:ro:" + r.At, "storage", 2, name + " can only be read now. Linux does that when a drive has errors: copy what matters.", name + " can be written again.");
                if (r.Errors > 0) troubles.Is("d:err:" + r.At, "storage", 2, name + " has errors in its file system (" + r.Errors.ToString(C) + " counted). Copy what matters, then have it checked.", "");
            }
            foreach (var d in Sys.Dirs("/sys/class/block").Select(x => Path.GetFileName(x)).Where(x => x.StartsWith("mmcblk", StringComparison.Ordinal) && !x.Contains("p") && !x.Contains("boot"))) { long e = Hex(Sys.Read("/sys/class/block/" + d + "/device/pre_eol_info")); if (e == 2 || e == 3) troubles.Is("d:worn:" + d, "storage", e == 3 ? 2 : 1, "The built-in storage (" + d + ") says it is " + (e == 3 ? "nearly worn out. Copy what matters and replace it soon." : "wearing out: most of its spare room is used."), ""); }
            if (more) { old.RemoveAll(o => { double d; return !double.TryParse(o[1], NumberStyles.Float, C, out d) || d < day - 60 || d > day; }); Store.Write(RoomFile, old); }
            troubles.Done(k => k.StartsWith("d:", StringComparison.Ordinal) && (k.StartsWith("d:worn:", StringComparison.Ordinal) || seen.Contains(k.Substring(k.IndexOf(':', 2) + 1))));   /* a drive that was taken out says nothing */
        }
        static long Hex(string s) { long v; s = s.Trim().Split(' ')[0]; return s.StartsWith("0x", StringComparison.Ordinal) && long.TryParse(s.Substring(2), NumberStyles.HexNumber, C, out v) ? v : -1; }
        internal static string Days(double d) { return d < 1.5 ? "a day" : Math.Floor(d).ToString("0", C) + " days"; }

        // ---------- updates: what the package lists on this machine already say. Nothing is fetched
        internal static void Count(string text, out int all, out int security)
        {
            all = security = 0; foreach (var l in text.Split('\n')) { if (!l.StartsWith("Inst ", StringComparison.Ordinal)) continue; all++; int i = l.IndexOf('('); if (i >= 0 && l.IndexOf("security", i, StringComparison.OrdinalIgnoreCase) >= 0) security++; }
        }
        static double ListAge()
        {
            DateTime t = DateTime.MinValue; bool any = false; foreach (var f in Sys.Dirs("/var/lib/apt/lists")) { string n = Path.GetFileName(f); if (n.EndsWith("Release", StringComparison.Ordinal) || n.EndsWith("Packages", StringComparison.Ordinal)) any = true; } if (!any) return double.NaN;
            foreach (var p in new[] { "/var/lib/apt/lists", "/var/lib/apt/lists/partial", "/var/lib/apt/periodic/update-success-stamp" }) try { string f = Cfg.Root + p; if (File.Exists(f) || Directory.Exists(f)) { var x = File.GetLastWriteTimeUtc(f); if (x > t) t = x; } } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return t == DateTime.MinValue ? double.NaN : Math.Max(0, (Clocks.Utc() - t).TotalDays);
        }
        // the numbers of a kernel's name in their order, and the rest of it: the same kind of kernel with higher numbers is a newer one
        static List<long> Numbers(string k) { return Regex.Matches(k, "[0-9]{1,15}").Cast<Match>().Select(m => long.Parse(m.Value, C)).ToList(); }
        internal static bool Newer(string a, string than)
        {
            if (Regex.Replace(a, "[0-9]+(\\.[0-9]+)*", "#") != Regex.Replace(than, "[0-9]+(\\.[0-9]+)*", "#")) return false; var x = Numbers(a); var y = Numbers(than); for (int i = 0; i < Math.Min(x.Count, y.Count); i++) if (x[i] != y[i]) return x[i] > y[i]; return x.Count > y.Count;
        }
        internal static string Running { get { return Sys.Read("/proc/sys/kernel/osrelease").Trim(); } }
        static void Restart(HostNow h)
        {
            string k = h.Kernel = Clean(Running, 80); string newer = k == "" ? "" : new[] { "/lib/modules", "/usr/lib/modules" }.SelectMany(d => Sys.Dirs(d)).Where(d => File.Exists(d + "/modules.dep")).Select(d => Path.GetFileName(d)).Where(d => Newer(d, k)).OrderByDescending(d => d, StringComparer.Ordinal).FirstOrDefault() ?? "";
            bool asked = File.Exists(Cfg.Root + "/run/reboot-required") || File.Exists(Cfg.Root + "/var/run/reboot-required"); h.Restart = asked || newer != ""; h.RestartWhy = newer != "" ? "A newer kernel is installed (" + Clean(newer, 80) + "); it runs after a restart." : asked ? "An update asks for a restart." : "";
        }
        static DateTime aptAt = DateTime.MinValue; static int aptAll = -1, aptSec = -1; static string aptFor = "";
        static void Updates(HostNow h)
        {
            Restart(h); h.ListDays = ListAge(); if (double.IsNaN(h.ListDays)) { aptAll = aptSec = -1; return; }
            string mark = string.Join("|", new[] { "/var/lib/apt/lists", "/var/lib/dpkg/status" }.Select(p => { try { return File.GetLastWriteTimeUtc(Cfg.Root + p).Ticks.ToString(C); } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; } }));
            if (aptAt == DateTime.MinValue || (Clock.Mono - aptAt).TotalHours >= 12 || mark != aptFor && (Clock.Mono - aptAt).TotalMinutes >= 10) { aptAt = Clock.Mono; aptFor = mark; string t = Apt(); aptAll = aptSec = -1; if (t != null) Count(t, out aptAll, out aptSec); }
            h.Waiting = aptAll; h.Security = aptSec; if (aptSec < 0) return; string since = Get("security-since"); double at, now = Clocks.Seconds(Clocks.Utc()); if (aptSec == 0) { if (since != "") Put("security-since", ""); }
            else if (Clocks.Set) { if (!double.TryParse(since, NumberStyles.Float, C, out at) || at > now) Put("security-since", now.ToString("0", C)); else if (now - at > 3 * 86400) troubles.Is("u:security", "updates", 1, "Security updates have been waiting for " + Days((now - at) / 86400) + ".", "The security updates are in."); }   /* many systems take them in by themselves within a day or two: that is no news */
            troubles.Done(k => k == "u:security");
        }

        // ---------- why it started again. Written down on the way out, read on the way in
        static readonly Dictionary<string, string> kept = new Dictionary<string, string>(StringComparer.Ordinal); const string KeptFile = "host.txt";
        static string Get(string k) { string v; lock (kept) return kept.TryGetValue(k, out v) ? v : ""; }
        static void Put(string k, string v) { lock (kept) { if (v == "") kept.Remove(k); else kept[k] = v; Store.Write(KeptFile, kept.Select(x => new[] { x.Key, x.Value }).ToList()); } }
        internal static Func<string> Jobs = () => Tool.Ask("systemctl", 1500, "list-jobs", "--no-legend", "--no-pager", "--plain");
        internal static string Leaving(string jobs) { return jobs == null ? "" : Regex.IsMatch(jobs, @"\b(reboot|kexec|soft-reboot)\.target\s+start") ? "restart" : Regex.IsMatch(jobs, @"\b(poweroff|halt)\.target\s+start") ? "off" : ""; }
        public static void Ending() { if (!Cfg.Device) return; string how = Leaving(Jobs()); if (how != "") Put("leaving", how); }
        public static void Begin(Run last, bool sameBoot)
        {
            lock (kept) { kept.Clear(); foreach (var r in Store.Read(KeptFile)) if (r.Length == 2) kept[r[0]] = r[1]; } troubles.Load(); if (sameBoot) return;
            string how = Get("leaving"), k = Clean(Running, 80), old = Get("kernel"); bool other = old != "" && k != "" && old != k; string plus = other ? " It runs another kernel now (" + old + " before, " + k + " now), so an update came with it." : "", why = "";
            if (last == null) why = ""; else if (!last.Clean) why = "It lost its power, was reset or froze: nothing shut it down." + plus; else if (how == "restart") why = "It was restarted in order: by someone or by an update." + plus; else if (how == "off") why = "It was shut down in order and switched on again." + plus; else why = "Why it started again isn't known." + plus;
            if (k != "") Put("kernel", k); Put("leaving", ""); Put("why", why); if (last != null && last.Clean && why != "") Notes.Log("restart", 3, "This device started again. " + why, "", "");   /* one without a shutdown is written by the engine already */
        }

        // ---------- once a minute, on a thread of its own: a drive or a program that hangs holds nothing else up
        internal static void Look()
        {
            var h = new HostNow { Why = Get("why"), Booted = DateTime.UtcNow.AddSeconds(-Clocks.Up()), Looked = true }; foreach (var part in new Action<HostNow>[] { Services, Drives, Updates }) try { part(h); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("device: " + e); } Now = h;
        }
        static readonly ManualResetEvent stop = new ManualResetEvent(false);
        public static void Start() { if (!Cfg.Device) return; new Thread(() => { if (stop.WaitOne(20000)) return; do Look(); while (!stop.WaitOne(60000)); }) { IsBackground = true, Name = "device" }.Start(); }
        public static void Stop() { stop.Set(); }
        internal static void ResetForTest() { starts.Clear(); wrote.Clear(); aptAt = DateTime.MinValue; aptFor = ""; aptAll = aptSec = -1; Now = new HostNow(); troubles = new Troubles("troubles.txt"); lock (kept) kept.Clear(); }

        // ---------- in one sentence
        public static List<Tuple<int, string>> Wrong(HostNow h)
        {
            var l = new List<Tuple<int, string>>(); Action<int, string> say = (lv, s) => l.Add(Tuple.Create(lv, s));
            foreach (var u in h.Failed ?? new List<Unit>()) { string b = Because(u); say(2, Called(u) + " failed" + (b == "" ? "." : ": " + b + ".")); } foreach (var u in h.Looping ?? new List<Unit>()) say(2, Called(u) + " keeps stopping and being started again.");
            foreach (var r in h.Rooms) { string n = r.At == "/" ? "The disk" : "The disk at " + r.At; if (r.Errors > 0) say(2, n + " has errors in its file system."); if (r.Lv > 0 && !r.ReadOnly) say(r.Lv, n + " is almost full: " + r.FreeGb.ToString("0.0", C) + " GB free."); else if (r.FullIn <= 30) say(r.FullIn <= 14 ? 1 : 0, n + " is full in about " + Days(r.FullIn) + " at this pace."); }
            if (h.Security > 0) say(1, h.Security == 1 ? "1 security update is waiting." : h.Security.ToString(C) + " security updates are waiting."); if (h.Restart == true) say(1, h.RestartWhy); if (h.ListDays > 14) say(1, "The list of updates is " + Days(h.ListDays) + " old, so there may be more."); return l.OrderByDescending(x => x.Item1).ToList();
        }
    }
}
