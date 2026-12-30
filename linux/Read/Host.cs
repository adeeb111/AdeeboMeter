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
        // what it printed; null = it isn't there, it failed (code: how), or it took too long or never stopped talking
        public static string Ask(string name, int ms, out int code, params string[] args)
        {
            code = -1; string f = Find(name); if (f == "") return null; var i = new ProcessStartInfo(f) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = "/" };
            foreach (var a in args) i.ArgumentList.Add(a); i.Environment["LC_ALL"] = "C"; i.Environment["SYSTEMD_PAGER"] = ""; i.Environment["SYSTEMD_COLORS"] = "0";
            try
            {
                using (var p = Process.Start(i))
                {
                    const int Most = 4 << 20; var text = new StringBuilder(); bool big = false; p.StandardInput.Close(); Action end = () => { try { p.Kill(true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } };
                    ThreadStart read = () => { try { var b = new char[8192]; int n; while ((n = p.StandardOutput.Read(b, 0, b.Length)) > 0) { if (text.Length + n > Most) { big = true; end(); return; } text.Append(b, 0, n); } } catch (IOException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { } }, skip = () => { try { var b = new char[4096]; while (p.StandardError.Read(b, 0, b.Length) > 0) { } } catch (IOException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { } };
                    var t1 = new Thread(read) { IsBackground = true }; var t2 = new Thread(skip) { IsBackground = true }; t1.Start(); t2.Start(); if (!p.WaitForExit(ms)) { end(); return null; } if (!t1.Join(2000) || big) return null; code = p.ExitCode; return code == 0 ? text.ToString() : null;
                }
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is IOException) { Program.Log(name + ": " + e.Message); return null; }
        }
        public static string Ask(string name, int ms, params string[] args) { int code; return Ask(name, ms, out code, args); }
    }

    sealed class Unit { public string Id = "", Name = "", Active = "", Sub = "", Result = ""; public long Starts; }
    sealed class Room { public string At = "", Type = "", Dev = ""; public double FreeGb, Gb; public bool ReadOnly; public long Errors = -1; public double FullIn = double.NaN; public int Lv; public bool Hurt; }

    // troubles that last: said when one starts, said when it is over, and not again and again for one that comes and goes
    sealed class Troubles
    {
        sealed class T { public int Lv; public string Kind = "", Over = ""; public DateTime Seen; public List<DateTime> Times = new List<DateTime>(); }
        readonly Dictionary<string, T> on = new Dictionary<string, T>(StringComparer.Ordinal), was = new Dictionary<string, T>(StringComparer.Ordinal); readonly string file; bool dirty; readonly object k = new object();
        const int PerDay = 10; sealed class Fam { public List<DateTime> At = new List<DateTime>(); public DateTime More = DateTime.MinValue; } readonly Dictionary<string, Fam> told = new Dictionary<string, Fam>(StringComparer.Ordinal);
        public Troubles(string file) { this.file = file; }
        public void Load() { lock (k) foreach (var r in Store.Read(file)) { int lv; if (r.Length == 4 && int.TryParse(r[1], NumberStyles.None, CultureInfo.InvariantCulture, out lv) && lv >= 1 && lv <= 2) on[r[0]] = new T { Lv = lv, Kind = r[2], Over = r[3], Seen = Clock.Mono, Times = new List<DateTime> { Clock.Mono } }; } }
        public bool On(string key) { lock (k) return on.ContainsKey(key); }
        // names that are new every time (run-r1a2b.service, job@17.service) are one family: so many lines a day for it, then one that says there are more. They never use up the room of another service
        internal static string Family(string key) { int a = key.IndexOf('@'); if (a > 0) key = key.Substring(0, a); return Regex.Replace(key, "[0-9a-f]*[0-9][0-9a-f]*", "#"); }
        bool Tell(string key, string kind, int lv, string text)
        {
            var now = Clock.Mono; string fam = Family(key); Fam f; if (!told.TryGetValue(fam, out f)) { if (told.Count > 2000) told.Clear(); told[fam] = f = new Fam(); } f.At.RemoveAll(x => (now - x).TotalHours > 24);
            if (f.At.Count < PerDay) { f.At.Add(now); Notes.Log(kind, lv, text, "", ""); return true; } if (f.More == DateTime.MinValue || (now - f.More).TotalHours > 24) { f.More = now; Notes.Log(kind, 1, "There are more like the last one today than are written here. \"adeebometer device\" shows how it is now.", "", ""); } return false;
        }
        public void Forget(Func<string, bool> which) { lock (k) foreach (var key in on.Keys.Where(which).ToList()) { on.Remove(key); dirty = true; } }
        public void Is(string key, string kind, int lv, string text, string over)
        {
            lock (k)
            {
                var now = Clock.Mono; T t; if (on.TryGetValue(key, out t)) { t.Seen = now; if (lv <= t.Lv) return; t.Lv = lv; dirty = true; if (t.Over != "-") Tell(key, kind, lv, text); return; }
                if (!was.TryGetValue(key, out t)) t = new T(); t.Kind = kind; t.Lv = lv; t.Seen = now; t.Times.RemoveAll(x => (now - x).TotalHours > 24); t.Times.Add(now); on[key] = t; was.Remove(key); if (was.Count > 500) was.Clear(); t.Over = Tell(key, kind, lv, text) ? over : "-"; dirty = true;   /* "-": its start wasn't written, so neither is its end */
            }
        }
        // it can't be said now whether it's over: it stays
        public void Stay(string key) { lock (k) { T t; if (on.TryGetValue(key, out t)) t.Seen = Clock.Mono; } }
        // mine: the keys that were looked at just now. A trouble that wasn't looked at isn't over. how: other words for its end, by how things are now ("" = none, null = as it was)
        public void Done(Func<string, bool> mine, Func<string, string> how = null)
        {
            lock (k)
            {
                var now = Clock.Mono; foreach (var key in on.Keys.Where(mine).ToList()) { var t = on[key]; if ((now - t.Seen).TotalMinutes < Math.Min(360, 5 * Math.Pow(2, t.Times.Count - 1))) continue; on.Remove(key); was[key] = t; dirty = true; string over = t.Over == "-" ? "" : (how == null ? null : how(key)) ?? t.Over; if (over != "") Notes.Log(t.Kind, 0, over, "", ""); }
                if (dirty) { dirty = false; Store.Write(file, on.Select(x => new[] { x.Key, x.Value.Lv.ToString(CultureInfo.InvariantCulture), x.Value.Kind, x.Value.Over })); }
            }
        }
    }

    // everything known about the machine at one moment. null = that can't be read here, never "none". Wrong: what needs a person; the answer
    // and the history are both made from it, so they can't disagree
    sealed class HostNow
    {
        public List<Unit> Failed, Looping; public int Services; public List<Room> Rooms = new List<Room>(); public List<string> Hidden = new List<string>(); public List<Tuple<int, string>> Wrong = new List<Tuple<int, string>>();
        public int Waiting = -1, Security = -1, Held = -1; public double ListDays = double.NaN; public bool? Restart; public string RestartWhy = "", Why = "", Kernel = ""; public DateTime Booted = DateTime.MinValue; public bool Looked, All;   /* All: every part was looked at once */
        public DateTime At = DateTime.MinValue;   /* of one part: when it was last looked at */
    }

    static class Host
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        // three parts, each looked at on a thread of its own: a drive or a program that hangs holds nothing else up, and what is old isn't told as now
        public static volatile HostNow Deep = new HostNow(); public static volatile Dictionary<string, long> StartsOf = new Dictionary<string, long>();   /* Deep: what the longer looks found (engine/Habits.cs). Again: how often the system started each service again */
        static volatile HostNow svc = new HostNow(), drv = new HostNow(), upd = new HostNow(); const double OldMin = 6;
        public static HostNow Now
        {
            get
            {
                var a = svc; var b = drv; var c = upd; var now = Clock.Mono; Func<HostNow, bool> fresh = x => x.At != DateTime.MinValue && (now - x.At).TotalMinutes <= OldMin; var h = new HostNow { Why = Get("why"), Kernel = Clean(Running, 80), Looked = a.At != DateTime.MinValue || b.At != DateTime.MinValue || c.At != DateTime.MinValue }; if (Clocks.Known) h.Booted = Clocks.Utc().AddSeconds(-Clocks.Up());
                if (fresh(a)) { h.Failed = a.Failed; h.Looping = a.Looping; h.Services = a.Services; h.Wrong.AddRange(a.Wrong); } if (fresh(b)) { h.Rooms = b.Rooms; h.Hidden = b.Hidden; h.Wrong.AddRange(b.Wrong); } if (fresh(c)) { h.Waiting = c.Waiting; h.Security = c.Security; h.Held = c.Held; h.ListDays = c.ListDays; h.Restart = c.Restart; h.RestartWhy = c.RestartWhy; h.Wrong.AddRange(c.Wrong); }
                h.All = (fresh(a) || fresh(b) || fresh(c)) && a.At != DateTime.MinValue && b.At != DateTime.MinValue && c.At != DateTime.MinValue; if (fresh(Deep)) h.Wrong.AddRange(Deep.Wrong); string hang = Hanging(); if (hang != "") { h.Wrong.Add(Tuple.Create(1, hang)); h.Wrong.AddRange(b.Wrong.Select(w => Tuple.Create(w.Item1, "Last known: " + w.Item2))); }
                h.At = new[] { a, b, c }.Where(x => x.At != DateTime.MinValue).Select(x => x.At).DefaultIfEmpty(DateTime.MinValue).Min(); h.Wrong = h.Wrong.OrderByDescending(x => x.Item1).ToList(); return h;
            }
        }
        static volatile string asking = "";   /* the drive that is being asked for its room just now */
        static string Hanging() { if (svc.At != DateTime.MinValue && (Clock.Mono - svc.At).TotalMinutes > 3) return "";   /* nobody looked at anything: this device was asleep */
            var at = drv.At == DateTime.MinValue ? begun : drv.At; if (at == DateTime.MinValue || (Clock.Mono - at).TotalMinutes <= OldMin) return ""; string on = asking; return (on == "" ? "Its drives haven't" : "The disk at " + on + " hasn't") + " answered for " + Math.Floor((Clock.Mono - at).TotalMinutes).ToString("0", C) + " minutes" + (on == "" ? ". One of them may be hanging." : ". It may be hanging."); }
        static DateTime begun = DateTime.MinValue; static Troubles troubles = new Troubles("troubles.txt");
        internal static Func<string> Units = () => Tool.Ask("systemctl", 15000, "show", "*.service", "*.mount", "*.timer", "*.socket", "--no-pager", "--property=Id,Description,LoadState,ActiveState,SubState,Result,NRestarts");
        internal const string Broken = "broken";
        internal static Func<string> Apt = () => { int code; string t = Tool.Ask("apt-get", 120000, out code, "-s", "-q", "-o", "Debug::NoLocking=1", "-o", "APT::Get::Show-User-Simulation-Note=0", "upgrade", "--with-new-pkgs"); return t ?? (code == 100 ? Broken : null); };
        static string Clean(string s, int max) { s = new string((s ?? "").Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? ' ' : c).ToArray()).Trim(); return s.Length > max ? s.Substring(0, max) + "..." : s; }

        static void Say(HostNow h, string key, string kind, int lv, string text, string over) { h.Wrong.Add(Tuple.Create(lv, text)); troubles.Is(key, kind, lv, text, over); }
        internal static string Size(double gb) { gb = Math.Max(0, gb); return gb < 1 ? Math.Floor(gb * 1024).ToString("0", C) + " MB" : gb.ToString("0.0", C) + " GB"; }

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
        // a service that is started again and again never stays "failed": three new starts in ten minutes tell it, or four in two hours
        sealed class Starts { public List<KeyValuePair<DateTime, long>> Seen = new List<KeyValuePair<DateTime, long>>(); public DateTime Last; }
        static readonly Dictionary<string, Starts> starts = new Dictionary<string, Starts>(StringComparer.Ordinal);
        internal static bool Again(Unit u)
        {
            Starts x; var now = Clock.Mono; if (!starts.TryGetValue(u.Id, out x)) { if (u.Starts == 0) return false; starts[u.Id] = x = new Starts(); }
            var l = x.Seen; if (l.Count > 0) { long was = l[l.Count - 1].Value; if (u.Starts < was) l.Clear(); else if (u.Starts > was) x.Last = now; } l.Add(new KeyValuePair<DateTime, long>(now, u.Starts)); l.RemoveAll(e => (now - e.Key).TotalMinutes > 125);
            long far = u.Starts - l[0].Value, near = u.Starts - l.First(e => (now - e.Key).TotalMinutes <= 10.5).Value; if (near >= 3) return true; if (far < 4) return false; var one = l.First(e => e.Value > l[0].Value); return (now - x.Last).TotalMinutes < Math.Max(10, 3 * (x.Last - one.Key).TotalMinutes / Math.Max(1, u.Starts - one.Value));   /* quiet for three times its usual pause: it holds */
        }
        static void Services(HostNow h)
        {
            string hang = Hanging(); if (hang != "") troubles.Is("h:drives", "storage", 2, hang, "The drives answer again."); if (drv.At != DateTime.MinValue && hang == "") troubles.Done(k => k == "h:drives"); else troubles.Stay("h:drives");
            var l = Read(Units()); if (l == null || l.Count == 0) return; StartsOf = l.GroupBy(u => u.Id).ToDictionary(q => q.Key, q => q.First().Starts); h.Services = l.Count(u => u.Id.EndsWith(".service", StringComparison.Ordinal)); h.Failed = l.Where(u => u.Active == "failed").ToList(); h.Looping = l.Where(u => Again(u) && u.Active != "failed" && u.Active != "inactive").ToList(); var by = new Dictionary<string, Unit>(StringComparer.Ordinal); foreach (var u in l) by[u.Id] = u; foreach (var k in starts.Keys.Where(k => !by.ContainsKey(k)).ToList()) starts.Remove(k);
            foreach (var u in h.Failed) { string b = Because(u); Say(h, "s:" + u.Id, "service", 2, Called(u) + " failed" + (b == "" ? "." : ": " + b + "."), Called(u) + " is no longer failed."); }
            foreach (var u in h.Looping) Say(h, "l:" + u.Id, "service", 2, Called(u) + " keeps stopping and being started again.", Called(u) + " stays up again.");
            bool young = (Clock.Mono - begun).TotalMinutes < 125; Func<Unit, bool> lately = u => { Starts x; return starts.TryGetValue(u.Id, out x) && x.Last != DateTime.MinValue && (Clock.Mono - x.Last).TotalMinutes < 120; }; Func<string, Unit> of = k => { Unit u; by.TryGetValue(k.Substring(2), out u); return u; }; Func<Unit, bool> rests = u => u == null || u.Active == "inactive" || u.Active == "failed";
            foreach (var u in l) { if (u.Active == "activating" || u.Active == "deactivating" || u.Active == "reloading") { troubles.Stay("s:" + u.Id); troubles.Stay("l:" + u.Id); } else if ((young || lately(u)) && !rests(u)) troubles.Stay("l:" + u.Id); }   /* on its way: neither well nor failed yet. And that one holds is only written after two quiet hours that were watched */
            troubles.Done(k => k.StartsWith("s:", StringComparison.Ordinal) || k.StartsWith("l:", StringComparison.Ordinal), k => { var u = of(k); if (k[0] == 'l') return u == null ? k.Substring(2) + " is stopped now." : u.Active == "failed" ? "" : u.Active == "inactive" ? Called(u) + " is stopped now." : null; return u == null ? null : u.Active == "active" ? Called(u) + " runs again." : null; });
        }

        // ---------- the drives
        static readonly HashSet<string> Real = new HashSet<string> { "ext2", "ext3", "ext4", "xfs", "btrfs", "f2fs", "vfat", "exfat", "ntfs", "ntfs3", "fuseblk", "zfs", "bcachefs" };
        static string Plain(string s) { return Regex.Replace(s, @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString()); }
        internal sealed class Mount { public string At = "", Type = "", Dev = "", Num = ""; public bool ReadOnly, Hurt; }   /* Hurt: Linux itself stopped writing to it after an error */
        // the drives as they are mounted: each once, the state of the drive itself (this service sees everything read-only), and what lies hidden under something else
        internal static List<Mount> Mounts(string text, List<string> hidden)
        {
            var at = new Dictionary<string, Mount>(StringComparer.Ordinal); var all = new List<Mount>();
            foreach (var x in text.Split('\n'))
            {
                int i = x.IndexOf(" - ", StringComparison.Ordinal); if (i < 0) continue; var a = x.Substring(0, i).Split(' '); var b = x.Substring(i + 3).Split(' '); if (a.Length < 6 || b.Length < 3) continue;
                var m = new Mount { At = Plain(a[4]), Type = b[0], Dev = Plain(b[1]), Num = a[2], Hurt = b[2].Split(',').Contains("emergency_ro"), ReadOnly = b[2].Split(',').Any(o => o == "ro" || o == "emergency_ro") }; at[m.At] = m; if (Real.Contains(m.Type) && !m.Dev.StartsWith("/dev/loop", StringComparison.Ordinal) && (m.Dev.StartsWith("/dev/", StringComparison.Ordinal) || m.Type == "zfs")) all.Add(m);
            }
            var r = new List<Mount>(); foreach (var g in all.GroupBy(m => m.Type == "zfs" ? m.Dev.Split('/')[0] : m.Dev)) { var m = g.Where(x => at[x.At] == x && !Under(x.At, at)).OrderBy(x => x.At.Length).FirstOrDefault(); if (m != null) r.Add(m); else hidden.Add(g.OrderBy(x => x.At.Length).First().At); } return r.OrderBy(m => m.At, StringComparer.Ordinal).ToList();
        }
        // the number of the drive that holds a folder, whatever is mounted there (a service's own folder is mounted once more; memory is no drive)
        internal static string Holder(string text, string dir, out string kind)
        {
            string at = "", num = ""; kind = ""; foreach (var x in text.Split('\n')) { int i = x.IndexOf(" - ", StringComparison.Ordinal); if (i < 0) continue; var a = x.Substring(0, i).Split(' '); if (a.Length < 6) continue; string p = Plain(a[4]); if ((p == "/" || dir == p || dir.StartsWith(p + "/", StringComparison.Ordinal)) && p.Length >= at.Length) { at = p; num = a[2]; string t = x.Substring(i + 3); kind = t.StartsWith("tmpfs ", StringComparison.Ordinal) || t.StartsWith("ramfs ", StringComparison.Ordinal) || t.StartsWith("overlay ", StringComparison.Ordinal) && (t.Contains("upperdir=/media/root-rw") || t.Contains("upperdir=/overlay/")) ? "memory" : ""; } } return num;   /* overlay: the way Raspberry Pi OS keeps its card read only (raspi-config) */
        }
        static bool Under(string p, Dictionary<string, Mount> at) { for (int i = p.LastIndexOf('/'); i > 0; i = p.LastIndexOf('/', i - 1)) { Mount m; if (at.TryGetValue(p.Substring(0, i), out m) && m.Dev == "tmpfs" && (p.StartsWith("/home/", StringComparison.Ordinal) || p.StartsWith("/root/", StringComparison.Ordinal))) return true; } return false; }
        // a small partition (the one it starts from) is judged by its share, a normal one the way the app judges drives
        internal static int Level(double free, double all) { if (!(all > 0)) return 0; if (all >= 8) return Situation.RoomLv(free, all); double p = free / all; return p < 0.02 ? 2 : p < 0.08 ? 1 : 0; }
        // the last two weeks, one reading a day: days until it's full at this pace. NaN: can't be told (too few days, or they don't lie on a line). Infinity: it isn't filling up
        internal static double FullIn(List<KeyValuePair<double, double>> days, double free)
        {
            days = days.OrderBy(d => d.Key).ToList(); if (days.Count < 7) return double.NaN; double n = days.Count, mx = days.Average(d => d.Key), my = days.Average(d => d.Value), xx = days.Sum(d => (d.Key - mx) * (d.Key - mx)), xy = days.Sum(d => (d.Key - mx) * (d.Value - my)), yy = days.Sum(d => (d.Value - my) * (d.Value - my));
            if (xx <= 0) return double.NaN; double slope = xy / xx; if (yy <= 0 || slope >= 0 || days[days.Count - 1].Value >= days[days.Count - 3].Value) return double.PositiveInfinity; int down = 0; for (int i = 1; i < days.Count; i++) if (days[i].Value < days[i - 1].Value) down++;
            return xy * xy / (xx * yy) < 0.8 || down < 0.7 * (days.Count - 1) ? double.NaN : free / -slope;   /* one big copy is no pace: most days have to take their part */
        }
        // it filled up like this before and was emptied again (a log that is thrown away every month): no news
        internal static bool Swings(List<KeyValuePair<double, double>> all, double fall) { all = all.OrderBy(d => d.Key).ToList(); for (int i = 1; i < all.Count; i++) if (all[i].Value - all[i - 1].Value > fall * 0.5) return true; return false; }
        internal static Func<string, double[]> Space = p => { try { var d = new DriveInfo(p); return new[] { d.AvailableFreeSpace / 1073741824.0, d.TotalSize / 1073741824.0 }; } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { return null; } };
        const string RoomFile = "room.txt"; static readonly HashSet<string> wrote = new HashSet<string>(StringComparer.Ordinal);
        static void Drives(HostNow h)
        {
            string text = Sys.Read("/proc/self/mountinfo"); if (text == "") return; var mounts = Mounts(text, h.Hidden); double day = Math.Floor(Clocks.Seconds(Clocks.Utc()) / 86400); bool clock = Clocks.Set, more = false; var old = Store.Read(RoomFile).Where(r => r.Length == 4).ToList(); string kind, mine = Holder(text, Cfg.DataDir, out kind); if (kind == "memory") h.Wrong.Add(Tuple.Create(1, "Its history isn't kept: this system writes changes to memory only, so a restart or a power cut clears it."));
            var seen = new HashSet<string>(StringComparer.Ordinal); foreach (var m in mounts)
            {
                asking = Clean(m.At, 120); var s = Space(m.At); asking = ""; if (s == null || !(s[1] > 0)) continue; var r = new Room { At = Clean(m.At, 120), Type = m.Type, Dev = Clean(m.Dev, 80), FreeGb = Math.Max(0, s[0]), Gb = s[1], ReadOnly = m.ReadOnly, Lv = m.ReadOnly ? 0 : Level(s[0], s[1]) }; h.Rooms.Add(r); seen.Add(r.At);
                string dev = m.Dev; if (m.Type.StartsWith("ext", StringComparison.Ordinal)) foreach (var d in Sys.Dirs("/sys/fs/ext4").Select(x => Path.GetFileName(x))) if (Sys.Read("/sys/class/block/" + d + "/dev").Trim() == m.Num) { long e = Sys.Num("/sys/fs/ext4/" + d + "/errors_count"); if (e >= 0) r.Errors = e; }
                string k = r.At.Replace('\t', ' '); var kept = new List<KeyValuePair<double, double>>(); foreach (var o in old) { double dd, f, g; if (o[0] == k && double.TryParse(o[1], NumberStyles.Float, C, out dd) && double.TryParse(o[2], NumberStyles.Float, C, out f) && double.TryParse(o[3], NumberStyles.Float, C, out g) && Math.Abs(g - r.Gb) < r.Gb * 0.01 && dd < day) kept.Add(new KeyValuePair<double, double>(dd, f)); }
                if (clock) { var days = kept.Where(d => d.Key > day - 14).Concat(new[] { new KeyValuePair<double, double>(day, r.FreeGb) }).ToList(); r.FullIn = FullIn(days, r.FreeGb); if (r.FullIn > 3 && r.FullIn <= 90 && Swings(kept, days.Max(d => d.Value) - r.FreeGb)) r.FullIn = double.NaN; if (!old.Any(o => o[0] == k && o[1] == day.ToString(C))) { old.Add(new[] { k, day.ToString(C), r.FreeGb.ToString("0.000", C), r.Gb.ToString("0.000", C) }); more = true; } }
                string name = r.At == "/" ? "The disk" : "The disk at " + r.At, full = name + " is almost full: " + Size(r.FreeGb) + " free."; bool own = m.Num == mine;   /* the one that holds the history: Health writes about it, the answer names it here too */
                if (r.Lv > 0) { if (own) h.Wrong.Add(Tuple.Create(r.Lv, full)); else Say(h, "d:full:" + r.At, "storage", r.Lv, full, name + " has room again."); }
                string pace = "d:pace:" + r.At; if (r.FullIn <= 14 && r.Lv == 0) Say(h, pace, "storage", 1, name + " fills up: at this pace it is full in about " + Days(r.FullIn) + ".", name + " no longer fills up that fast."); else if (!(r.FullIn > 20) || r.Lv > 0) troubles.Stay(pace);   /* over only when it's seen to be better */
                string ro = "d:ro:" + r.At, id = m.Num + " " + m.At; if (!m.ReadOnly) wrote.Add(id); else if (own || m.Hurt || wrote.Contains(id) || troubles.On(ro))
                {
                    bool bad = m.Hurt || r.Errors > 0; string tells = name + (bad ? " had an error, so Linux only lets it be read now. Copy what matters." : " can only be read now."); r.Hurt = true; if (own && !bad) h.Wrong.Add(Tuple.Create(1, tells)); else Say(h, ro, "storage", bad ? 2 : 1, tells, name + " can be written again.");
                }
                if (r.Errors > 0) Say(h, "d:err:" + r.At, "storage", 2, name + " has errors in its file system (" + r.Errors.ToString(C) + " counted). Copy what matters, then have it checked.", "");
            }
            foreach (var d in Sys.Dirs("/sys/class/block").Select(x => Path.GetFileName(x)).Where(x => x.StartsWith("mmcblk", StringComparison.Ordinal) && !x.Contains("p") && !x.Contains("boot"))) { long e = Hex(Sys.Read("/sys/class/block/" + d + "/device/pre_eol_info")); if (e == 2 || e == 3) Say(h, "d:worn:" + d, "storage", e == 3 ? 2 : 1, "The built-in storage (" + d + ") says it is " + (e == 3 ? "nearly worn out. Copy what matters and replace it soon." : "wearing out: most of its spare room is used."), ""); }
            if (more) { old.RemoveAll(o => { double d; return !double.TryParse(o[1], NumberStyles.Float, C, out d) || d < day - 60 || d > day; }); Store.Write(RoomFile, old); }
            troubles.Done(k => k.StartsWith("d:", StringComparison.Ordinal) && (k.StartsWith("d:worn:", StringComparison.Ordinal) || seen.Contains(k.Substring(k.IndexOf(':', 2) + 1))) && (clock || !k.StartsWith("d:pace:", StringComparison.Ordinal)));   /* a drive that was taken out says nothing; without the right day no pace is over */
        }
        static long Hex(string s) { long v; s = s.Trim().Split(' ')[0]; return s.StartsWith("0x", StringComparison.Ordinal) && long.TryParse(s.Substring(2), NumberStyles.HexNumber, C, out v) ? v : -1; }
        internal static string Days(double d) { return d < 1.5 ? "a day" : Math.Max(2, Math.Floor(d)).ToString("0", C) + " days"; }

        // ---------- updates: what the package lists on this machine already say. Nothing is fetched
        internal static List<string> Count(string text, out int all, out int held)
        {
            var names = new List<string>(); all = held = 0; bool back = false; foreach (var l in text.Split('\n'))
            {
                if (l.StartsWith("The following packages have been kept back", StringComparison.Ordinal)) { back = true; continue; } if (back && l.StartsWith("  ", StringComparison.Ordinal)) { held += l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length; continue; } back = false;
                if (!l.StartsWith("Inst ", StringComparison.Ordinal)) continue; all++; int i = l.IndexOf('('); if (i >= 0) i = l.IndexOf(' ', i);   /* past the version: "2.0-security-fix" is none */ if (i >= 0 && l.IndexOf("security", i, StringComparison.OrdinalIgnoreCase) >= 0) names.Add(l.Substring(5).Split(' ')[0]);
            }
            return names;
        }
        static double ListAge()
        {
            DateTime t = DateTime.MinValue; bool any = false; foreach (var f in Sys.Dirs("/var/lib/apt/lists")) { string n = Path.GetFileName(f); if (n.EndsWith("Release", StringComparison.Ordinal) || n.EndsWith("Packages", StringComparison.Ordinal)) any = true; } if (!any) return double.NaN;
            foreach (var p in new[] { "/var/lib/apt/lists", "/var/lib/apt/lists/partial", "/var/lib/apt/periodic/update-success-stamp" }) try { string f = Cfg.Root + p; if (File.Exists(f) || Directory.Exists(f)) { var x = File.GetLastWriteTimeUtc(f); if (x > t) t = x; } } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return t == DateTime.MinValue ? double.NaN : Math.Max(0, (Clocks.Utc() - t).TotalDays);
        }
        // a kernel's name: its version (6.8.0-51, 6.18.65), then what kind it is (-generic-64k, +rpt-rpi-v8). Only the same kind with a higher version is a newer one
        static List<long> Version(string k, out string kind)
        {
            var m = Regex.Match(k, "^[0-9]+([.-][0-9]+)*(?=[^0-9a-z]|$)"); kind = Regex.Replace(k.Substring(m.Length), "\\+deb[0-9]+(u[0-9]+)?", "+deb"); var v = Regex.Matches(m.Value, "[0-9]{1,15}").Cast<Match>().Select(x => long.Parse(x.Value, C)).ToList(); var old = Regex.Match(kind, "^-rpi([0-9]{1,9})-"); if (old.Success) { v.Add(long.Parse(old.Groups[1].Value, C)); kind = "-rpi-" + kind.Substring(old.Length); } return v;
        }
        internal static bool Newer(string a, string than)
        {
            string ka, kb; var x = Version(a, out ka); var y = Version(than, out kb); if (ka != kb || x.Count == 0) return false; for (int i = 0; i < Math.Min(x.Count, y.Count); i++) if (x[i] != y[i]) return x[i] > y[i]; return x.Count > y.Count;
        }
        internal static string Running { get { return Sys.Read("/proc/sys/kernel/osrelease").Trim(); } }
        static void Restart(HostNow h)
        {
            string k = Clean(Running, 80); string newer = k == "" ? "" : new[] { "/lib/modules", "/usr/lib/modules" }.SelectMany(d => Sys.Dirs(d)).Where(d => File.Exists(d + "/modules.dep")).Select(d => Path.GetFileName(d)).Where(d => Newer(d, k)).Aggregate("", (best, d) => best == "" || Newer(d, best) ? d : best);
            bool asked = File.Exists(Cfg.Root + "/run/reboot-required") || File.Exists(Cfg.Root + "/var/run/reboot-required"); h.Restart = asked || newer != ""; h.RestartWhy = newer != "" ? "A newer kernel is installed (" + Clean(newer, 80) + "); it runs after a restart." : asked ? "An update asks for a restart." : ""; if (h.Restart == true) h.Wrong.Add(Tuple.Create(1, h.RestartWhy));
        }
        static DateTime aptAt = DateTime.MinValue; static int aptAll = -1, aptHeld = -1; static List<string> aptSec; static string aptFor = ""; static bool aptBroken; const string SecFile = "security.txt";
        static void Updates(HostNow h)
        {
            Restart(h); h.ListDays = ListAge(); if (double.IsNaN(h.ListDays)) { aptAll = aptHeld = -1; aptSec = null; return; } if (h.ListDays > 14) h.Wrong.Add(Tuple.Create(1, "The list of updates is " + Days(h.ListDays) + " old, so there may be more."));
            string mark = string.Join("|", new[] { "/var/lib/apt/lists", "/var/lib/dpkg/status" }.Select(p => { try { return File.GetLastWriteTimeUtc(Cfg.Root + p).Ticks.ToString(C); } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; } }));
            if (aptAt == DateTime.MinValue || (Clock.Mono - aptAt).TotalMinutes >= (aptSec == null ? 30 : 720) || mark != aptFor && (Clock.Mono - aptAt).TotalMinutes >= 10) { aptFor = mark; string t = Apt(); aptAt = Clock.Mono; aptBroken = t == Broken; aptAll = aptHeld = -1; aptSec = null; if (t != null && !aptBroken) aptSec = Count(t, out aptAll, out aptHeld); }
            if (aptBroken) h.Wrong.Add(Tuple.Create(1, "Its updates can't be worked out: apt reports an error. \"sudo apt-get check\" says which.")); if (aptSec == null) return; h.Waiting = aptAll; h.Held = aptHeld; h.Security = aptSec.Count;
            if (h.Security > 0) h.Wrong.Add(Tuple.Create(1, h.Security == 1 ? "1 security update is waiting." : h.Security.ToString(C) + " security updates are waiting.")); if (!Clocks.Set) return;   /* without the right time nothing is late, and nothing is over */
            double now = Clocks.Seconds(Clocks.Utc()), at; var since = new Dictionary<string, double>(StringComparer.Ordinal); foreach (var r in Store.Read(SecFile)) if (r.Length == 2 && double.TryParse(r[1], NumberStyles.Float, C, out at) && at > 820540800 && at <= now) since[r[0]] = at;   /* seconds since 2000: nothing from before 2026 is real */
            var next = aptSec.Distinct().ToDictionary(n => n, n => since.TryGetValue(n, out at) ? at : now); if (next.Count != since.Count || next.Keys.Any(n => !since.ContainsKey(n))) Store.Write(SecFile, next.Select(x => new[] { x.Key, x.Value.ToString("0", C) }).ToList());
            double age = next.Count == 0 ? 0 : (now - next.Values.Min()) / 86400; if (age > 3) troubles.Is("u:security", "updates", 1, "A security update has been waiting for " + Days(age) + ".", "The security updates that waited are in.");   /* many systems take them in by themselves within a day or two: that is no news */
            troubles.Done(k => k == "u:security");
        }

        // ---------- why it started again. Written down on the way out, read on the way in
        static readonly Dictionary<string, string> kept = new Dictionary<string, string>(StringComparer.Ordinal); const string KeptFile = "host.txt";
        static string Get(string k) { string v; lock (kept) return kept.TryGetValue(k, out v) ? v : ""; }
        static void Put(string k, string v) { lock (kept) { if (v == "") kept.Remove(k); else kept[k] = v; Store.Write(KeptFile, kept.Select(x => new[] { x.Key, x.Value }).ToList()); } }
        internal static Func<string> Jobs = () => Tool.Ask("systemctl", 5000, "list-jobs", "--no-legend", "--no-pager", "--plain");
        internal static string Leaving(string jobs) { return jobs == null ? "" : Regex.IsMatch(jobs, @"\b(reboot|kexec|soft-reboot)\.target\s+start") ? "restart" : Regex.IsMatch(jobs, @"\b(poweroff|halt)\.target\s+start") ? "off" : ""; }
        public static void Ending() { if (!Cfg.Device) return; string how = Leaving(Jobs()); if (how != Get("leaving")) Put("leaving", how); }   /* never the word of a restart that was called off */
        public static void Begin(Run last, bool sameBoot)
        {
            lock (kept) { kept.Clear(); foreach (var r in Store.Read(KeptFile)) if (r.Length == 2) kept[r[0]] = r[1]; } troubles.Load(); begun = Clock.Mono; if (sameBoot) { if (Get("leaving") != "") Put("leaving", ""); return; } troubles.Forget(k => k.StartsWith("d:ro:", StringComparison.Ordinal));   /* read only from the start on is how someone wants it, unless Linux says it had an error */
            string how = Get("leaving"), k = Clean(Running, 80), old = Get("kernel"); bool other = old != "" && k != "" && old != k; string plus = other ? " Its kernel changed: " + old + " before, " + k + " now." : "", why = "";
            if (last == null) why = ""; else if (!last.Clean) why = "It lost its power, was reset or froze: nothing shut it down." + plus; else if (how == "restart") why = "It was restarted in order: by someone or by an update." + plus; else if (how == "off") why = "It was shut down in order and switched on again." + plus; else why = "Why it started again isn't known." + plus;
            if (k != "") Put("kernel", k); Put("leaving", ""); Put("why", why); if (last != null && last.Clean && why != "") Notes.Log("restart", 3, "This device started again. " + why, "", "");   /* one without a shutdown is written by the engine already */
        }

        // ---------- once a minute
        static void One(Action<HostNow> part, Action<HostNow> keep) { var h = new HostNow(); try { part(h); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("device: " + e); return; } h.At = Clock.Mono; keep(h); }
        internal static void LookServices() { One(Services, h => svc = h); } static void LookDrives() { One(Drives, h => drv = h); } static void LookUpdates() { One(Updates, h => upd = h); }
        internal static void Look() { LookServices(); LookDrives(); LookUpdates(); }
        static readonly ManualResetEvent stop = new ManualResetEvent(false);
        public static void Start()
        {
            if (!Cfg.Device) return; int wait = 20000; foreach (var part in new Action[] { LookServices, LookDrives, LookUpdates }) { int first = wait; wait += 5000; var go = part; new Thread(() => { if (stop.WaitOne(first)) return; do go(); while (!stop.WaitOne(60000)); }) { IsBackground = true, Name = "device" }.Start(); }
        }
        public static void Stop() { stop.Set(); }
        internal static void ResetForTest() { Deep = new HostNow(); starts.Clear(); wrote.Clear(); aptAt = DateTime.MinValue; aptFor = ""; aptAll = aptHeld = -1; aptSec = null; aptBroken = false; begun = DateTime.MinValue; svc = new HostNow(); drv = new HostNow(); upd = new HostNow(); troubles = new Troubles("troubles.txt"); lock (kept) kept.Clear(); }
    }
}
