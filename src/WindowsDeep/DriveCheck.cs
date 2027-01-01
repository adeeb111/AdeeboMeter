// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// The weekly drive check (14 Dec 2026, Adeeb's design: PLAN-1.1.9.md "Weekly drive check"). One slow walk of each drive a
// week, kept on disk, used in many places: My storage, My apps, Home, What's wrong?, History and Ctrl+K.
//   - when: a drive not checked for 7 days, only while the PC has been idle 5 minutes, on mains power, Battery saver off, no
//     game or full-screen app. Settings > My PC can turn it off. Scan now (My storage) starts one at once
//   - how light: one thread in Windows' background mode (low CPU, disk and memory priority, no admin). It sleeps between
//     batches - weekly about 6 times as long as it worked, Scan now about 1.5 times - and waits while you use the PC, the
//     CPU is over 20% or the disk is busy (weekly), or a game is in front (both). Memory: 21 Dec - what the walk holds is bounded
//     (~16 MB on any drive, see Storage.cs); if the whole app passes 99 MB it pauses and goes on later from its saved point
//   - a walk that stops (sleep, restart, Stop) goes on next time from storage-<drive>.partial
//   - never: reading the disk's own file table or change journal (both need admin), going inside a folder that is only in the
//     cloud, opening a file's contents
// History: each finished check adds one line (used space) and the sizes of the biggest folders, to storage-<drive>-history.txt
// - what grew since the last check and when the drive fills up come from it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static class DriveCheck
    {
        public const int WeekDays = 7;
        public static volatile string Running = "";   /* the drive being walked, "" when none */
        public static volatile bool Manual;           /* Scan now (faster, no waiting for idle) */
        public static volatile Storage.Progress Prog;
        public static volatile string Note = "";      /* how the last walk ended when it didn't finish ("" when it did) */
        public static event Action<string, Storage.Scan> Finished;   /* raised on the walk's thread */
        static Func<double> cpuNow = () => double.NaN, diskNow = () => double.NaN;
        static DateTime nextLook = DateTime.MinValue; static volatile bool looking;
        static volatile bool holding;   /* 26 Dec: the walk waits (you are at the PC) - the pages' own checks may go meanwhile, and it waits for them */
        public static bool Busy { get { return looking || Running != "" && !holding; } }   /* 20 Dec: also while it decides which drive - the soft run waited only for Running */

        // the corner's sampler gives the CPU and disk load (it runs anyway); without it those checks are skipped
        static Monitor mon;
        public static void Wire(Monitor m) { mon = m; if (m != null) { cpuNow = () => m.Cpu.Last; diskNow = () => m.Disk.Last; } }

        // ---------- the PC's state, asked at most once a second
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr t, int p);
        const int BackgroundBegin = 0x00010000, BackgroundEnd = 0x00020000;   /* THREAD_MODE_BACKGROUND_BEGIN / _END: CPU, disk and memory priority together */
        public static double IdleSeconds()
        {
            try { var i = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) }; if (!GetLastInputInfo(ref i)) return 0; return unchecked((uint)Environment.TickCount - i.dwTime) / 1000.0; }
            catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) return 1e9; throw; }   /* no such call (the self-test elsewhere): treated as idle */
        }
        // on battery, or Battery saver on
        public static bool Saving()
        {
            try { Native.SYSTEM_POWER_STATUS ps; if (!Native.GetSystemPowerStatus(out ps)) return false; return ps.ACLineStatus == 0 || ps.SystemStatusFlag == 1; }
            catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) return false; throw; }
        }
        static bool PcBusy() { double c = cpuNow(), d = diskNow(); return (!double.IsNaN(c) && c > 20) || (!double.IsNaN(d) && d > 80); }
        static bool Presenting() { try { return Native.Presenting(); } catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) return false; throw; } }

        // nobody at the PC for that long (0: not asked), on mains power, no game or full-screen app, nothing else busy - the one rule for
        // work that may wait (this check and the daily soft run)
        public static bool Quiet(double idleSec) { return (idleSec <= 0 || IdleSeconds() >= idleSec) && !Saving() && !Presenting() && !PcBusy(); }
        // 22 Dec (Adeeb: "it should have done a soft run"): on a PC in use all day the quiet never came, so PC Care and My storage had
        // nothing, or an old answer. A result that is due (a drive: a week, a page: a day), or none, is caught up on while you work: still background priority, still
        // never on battery or in a game or full screen, only with the processor and disk well free, and not in the first 10 minutes
        public static bool Gentle() { double c = cpuNow(), d = diskNow(); return !Saving() && !Presenting() && (double.IsNaN(c) || c <= 60) && (double.IsNaN(d) || d <= 60); }
        internal static bool Late(DateTime? last, DateTime now, int days) { return last == null || now - last.Value >= TimeSpan.FromDays(days) || last.Value > now.AddMinutes(5); }
        static DateTime upSince = DateTime.MinValue;
        internal static bool SettledIn(double min) { if (upSince == DateTime.MinValue) upSince = Clock.Mono; return (Clock.Mono - upSince).TotalMinutes >= min; }
        // 22 Dec: a picked hour holds for a quiet PC too (a walk began at 10:55 for 11:00, and the soft run waited behind it); from then on the
        // soft run's own checks go first, unless the PC has been left alone for half an hour
        internal static bool QuietMay(DateTime now, int hour, bool caughtUp, double idle) { return hour == -2 || SoftRun.HourCame(now, hour) && (caughtUp || idle >= 1800); }
        static volatile bool catchUp;   /* the walk going now is such a catch-up */
        // this thread into (or out of) Windows' background mode; false where Windows can't
        public static bool Background(bool on) { try { return SetThreadPriority(GetCurrentThread(), on ? BackgroundBegin : BackgroundEnd); } catch (Exception e) { if (!(e is DllNotFoundException || e is EntryPointNotFoundException)) throw; return false; } }

        // ---------- the weekly start: OnUi (AppCtx) calls this often; it looks once a minute, and the drives are asked off the
        // window's thread (a sleeping disk answers slowly)
        public static void Tick()
        {
            if (!Cfg.DriveWeekly || Running != "" || SoftRun.Running || looking || SelfTest.Running || Clock.Mono < nextLook) return;
            nextLook = Clock.Mono.AddMinutes(1);
            bool quiet = Quiet(300), late = !quiet && SettledIn(10) && Gentle() && (Cfg.SoftHour == -2 || SoftRun.HourCame(DateTime.Now, Cfg.SoftHour) && SoftRun.CaughtUp());   /* 22 Dec: with the page checks off too */ if (!quiet && !late) return;
            if (quiet && !QuietMay(DateTime.Now, Cfg.SoftHour, SoftRun.CaughtUp(), IdleSeconds())) return;
            looking = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { string d = Due(late); if (d != null) Start(d, false, late); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("drive check: " + e.Message); }
                finally { looking = false; }
            });
        }
        // the first local drive not checked for a week (or with a walk to finish), the system drive first
        static string Due(bool lateOnly)
        {
            foreach (var d in Storage.Drives())
            {
                bool cloud = Storage.CloudDrive(d);
                lock (logged) if (logged.Add(d.Name)) { string fs = ""; try { fs = d.DriveFormat; } catch (Exception e) { if (e is OutOfMemoryException) throw; } Program.Log("drive check: " + d.Name + " \"" + Storage.DriveLabel(d) + "\" " + fs + (cloud ? " - cloud, never walked" : "")); }   /* once a run: what each drive looks like (to confirm the cloud rule) */
                if (cloud) continue;
                if (Waiting(d.Name)) continue;   /* 19 Dec PC review: its last walk failed or ran out of memory - not again every idle minute */
                if (lateOnly) { if (Late(LastCheck(d.Name), DateTime.Now, WeekDays)) return d.Name; continue; }
                if (File.Exists(Storage.PartialFor(d.Name))) return d.Name;
                if (OldFormat(d.Name)) return d.Name;   /* kept before data folders had dates: leftovers need one more check */
                var at = LastCheck(d.Name);
                if (at == null || DateTime.Now - at.Value >= TimeSpan.FromDays(WeekDays) || at.Value > DateTime.Now.AddMinutes(5)) return d.Name;
            }
            return null;
        }
        // 22 Dec (Adeeb): once a week, not once a day - free space hardly moves in a day, and Check again is always there
        static readonly HashSet<string> logged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // 19 Dec PC review: a walk that stops on the memory limit or fails keeps nothing, so the drive stayed due and the weekly
        // check started it again the next idle minute, for ever. After one, the weekly check waits (a day; a week after the
        // memory limit - the same drive needs the same memory). Kept in storage-<drive>.wait (the time it may go again, UTC
        // ticks) so a restart doesn't forget it. Scan now still starts at once
        internal static int WaitDays(string note) { return note == "toobig" ? WeekDays : note == "failed" || note == "unreadable" ? 1 : 0; }
        internal static TimeSpan WaitFor(string note) { return note == "lowmem" ? TimeSpan.FromHours(2) : TimeSpan.FromDays(WaitDays(note)); }   /* 21 Dec: the app was heavy, not the drive - a short wait */
        // 21 Dec: the wait file is "<until, UTC ticks>\t<why>\t2". A bare time is from before the bounded walk: it waited a week
        // after the old memory limit (C: and D: on Adeeb's PC, 19 Dec), which no longer applies - cleared, so the drive goes next
        internal const string WaitStamp = "2";
        internal static bool OldWait(string text) { return (text ?? "").Trim() != "" && (text ?? "").IndexOf('\t') < 0; }
        internal static bool WaitHolds(string text, DateTime nowUtc)
        {
            long t; if (!long.TryParse((text ?? "").Split('\t')[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out t) || t <= 0 || t > DateTime.MaxValue.Ticks) return false;
            var until = new DateTime(t, DateTimeKind.Utc); return until > nowUtc && until - nowUtc <= TimeSpan.FromDays(WeekDays + 1);   /* a time far ahead (the clock was moved back) doesn't hold */
        }
        static string WaitFile(string drive) { return Storage.FileFor(drive, ".wait"); }
        internal static bool Waiting(string drive)
        {
            try
            {
                string p = WaitFile(drive); if (!File.Exists(p)) return false;
                string t = File.ReadAllText(p);
                if (OldWait(t)) { File.Delete(p); Program.Log("drive check: " + drive + " - a wait from before the bounded walk, cleared"); return false; }
                return WaitHolds(t, DateTime.UtcNow);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return false; }
        }
        internal static void SetWait(string drive, string note)
        {
            try
            {
                var wait = WaitFor(note); string p = WaitFile(drive);
                if (wait > TimeSpan.Zero) SafeFile.WriteText(p, (DateTime.UtcNow + wait).Ticks.ToString(CultureInfo.InvariantCulture) + "\t" + note + "\t" + WaitStamp);
                else if (note == "" && File.Exists(p)) File.Delete(p);   /* a walk that finished: no more waiting */
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("drive check wait: " + e.Message); }
        }
        static bool OldFormat(string drive)
        {
            try { string p = Storage.FileFor(drive); if (!File.Exists(p)) return false; using (var r = new StreamReader(p, Encoding.UTF8)) {
                    if (r.ReadLine() == "storage\t2") return true;
                    /* 26 Dec: a check kept by 1.1.9 could count files twice in "kinds of file" (fixed 22 Dec) - one that did is checked again soon */
                    long counted = 0, kinds = 0; string l;
                    while ((l = r.ReadLine()) != null) { var c = l.Split('\t'); if (c[0] == "sizes") counted = long.Parse(c[3], CultureInfo.InvariantCulture); else if (c[0] == "kind") kinds += long.Parse(c[2], CultureInfo.InvariantCulture); else if (kinds > 0) break; }
                    return kinds > counted + counted / 50;
                } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return false; }
        }
        // when a drive was last checked: the kept walk's time (read from the file's first lines only)
        public static DateTime? LastCheck(string drive)
        {
            try
            {
                string p = Storage.FileFor(drive); if (!File.Exists(p)) return null;
                using (var r = new StreamReader(p, Encoding.UTF8))
                    for (int i = 0; i < 4; i++) { var l = r.ReadLine(); if (l == null) break; if (l.StartsWith("at\t", StringComparison.Ordinal)) { long t; if (long.TryParse(l.Split('\t')[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) return new DateTime(t, DateTimeKind.Utc).ToLocalTime(); } }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return null;
        }
        public static DateTime NextCheckAfter(DateTime at) { return at.AddDays(WeekDays); }

        // the pace: how many times as long as it worked the walk sleeps. Scan now about 40% of one core; nobody at the PC a third; while
        // you work a ninth - all at Windows' background priority. 22 Dec: it was 6 and 12, and 1.2 million files took an hour with nobody
        // there and nearly two while you worked, so My storage had nothing to open on
        internal static float DutyFor(bool manual, bool saving, double idleSec) { return manual ? (saving ? 3f : 1.5f) : idleSec >= 60 ? 2f : 8f; }

        // ---------- one walk. manual: Scan now. False when a walk already runs
        static readonly object gate = new object();
        public static bool Start(string drive, bool manual) { return Start(drive, manual, false); }
        static bool Start(string drive, bool manual, bool late)
        {
            lock (gate) { if (Running != "") return false; Running = drive; }
            Manual = manual; catchUp = late; Note = "";
            var p = new Storage.Progress(); Prog = p;
            DateTime lastAsk = DateTime.MinValue, nextSay = DateTime.UtcNow.AddMinutes(10); int lastAnswer = 0;
            p.Hold = delegate
            {
                if (p.Stop) return 0;
                if ((DateTime.UtcNow - lastAsk).TotalMilliseconds < 1000) return lastAnswer;   /* asked at most once a second */
                lastAsk = DateTime.UtcNow;
                int wait = 0;
                if (!Manual && SoftRun.Running) wait = 3000; else if (Presenting()) wait = 5000;   /* a game or full-screen app: both wait */
                else if (!Manual)
                {
                    if (catchUp) wait = Gentle() ? 0 : 5000;
                    else if (IdleSeconds() < 60) wait = 3000;   /* someone is using the PC */
                    else if (Saving()) wait = 15000;       /* unplugged or Battery saver: the weekly check waits for the charger */
                    else if (PcBusy()) wait = 3000;
                }
                p.Duty = DutyFor(Manual, Saving(), IdleSeconds());
                if (DateTime.UtcNow >= nextSay) { nextSay = DateTime.UtcNow.AddMinutes(10); Program.Log("drive check: " + drive + " " + p.Files + " files so far" + (wait > 0 ? ", waiting: the PC is in use, busy or on battery" : "")); }
                lastAnswer = wait; holding = wait > 0; return wait;
            };
            p.Duty = DutyFor(manual, false, late ? 0 : 60);
            new Thread(() =>
            {
                bool bg = false;
                try { bg = SetThreadPriority(GetCurrentThread(), BackgroundBegin); } catch (Exception e) { if (!(e is DllNotFoundException || e is EntryPointNotFoundException)) throw; }
                var bz = manual ? AdeeboMeter.Busy.Begin(L.T("Looking at your storage")) : null;
                Storage.Scan s = null; string note = Note;
                try
                {
                    var apps = Storage.InstalledApps();
                    s = Storage.Run(drive, p, apps.Where(a => Storage.OwnFolder(a.Install)).Select(a => a.Install), TimeSpan.Zero, Storage.PartialFor(drive));
                    Program.Log("drive check: " + drive + " walk held at most " + (p.PeakHeld >> 20) + " MB (app " + (p.PeakApp >> 20) + " MB), " + p.Files + " files");
                    if (p.TooBig) { note = "toobig"; s = null; }
                    else if (p.LowMem) { note = "lowmem"; s = null; }   /* 21 Dec: the app was heavy - its place is kept, it goes on in 2 hours */
                    else if (p.Stop || s.Partial) { note = "stopped"; s = null; }
                    else if (Storage.Unreadable(s)) { note = "unreadable"; s = null; }
                    else { Storage.Keep(s); AddHistory(s); FolderGrowth.Add(s); Tell(s); }   /* 21 Dec: the folders kept for months too */
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("drive check: " + e.Message); note = "failed"; s = null; }
                finally
                {
                    if (!p.LetGo) { Note = note; SetWait(drive, note); }   /* 20 Dec: a walk that was let go (stuck) and ends later doesn't write over the next one's note */   /* 19 Dec PC review: failed or too big - the weekly check waits; finished - the wait is cleared */
                    if (bz != null) bz.End();
                    if (bg) try { SetThreadPriority(GetCurrentThread(), BackgroundEnd); } catch (Exception e) { if (!(e is DllNotFoundException || e is EntryPointNotFoundException)) throw; }
                    lock (gate) if (Prog == p) { Running = ""; Prog = null; }   /* hunt 19 H2-8: a walk let go of (stuck) never clears a newer one */
                    var f = Finished; if (f != null && !p.LetGo) try { f(drive, s); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("drive check done: " + e.Message); }
                }
            }, 2 << 20) { IsBackground = true, Name = "drive check" }.StartLow(ThreadPriority.Lowest);   /* the walk goes one call a folder level, at most 400 (Storage.MaxDepth). 22 Dec (memory): .NET takes the whole stack at once - 16 MB of it was most of what My storage added */
            return true;
        }
        // one line in What's happened: the check, and how much the drive changed since the one before
        static void Tell(Storage.Scan s)
        {
            var m = mon; if (m == null) return;
            var h = HistoryOf(s.Drive); string text = "Drive check: " + s.Drive.TrimEnd('\\') + " " + Storage.Size(s.Used) + " used";
            if (h.Checks.Count >= 2) { var a = h.Checks[h.Checks.Count - 2]; long d = s.Used - a[1]; text += ", " + (d >= 0 ? "+" : "-") + Storage.Size(Math.Abs(d)) + " since " + new DateTime(a[0], DateTimeKind.Utc).ToLocalTime().ToString("d MMM", CultureInfo.InvariantCulture); }
            try { m.Events.Add(3, "storage", text); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("drive check event: " + e.Message); }
        }
        public static void Stop() { var p = Prog; if (p != null) { if (!p.Stop) p.StopAt = DateTime.UtcNow; p.Stop = true; } }
        // hunt 19 H2-8: a walk told to stop that hasn't moved for 20 s is stuck in one folder or file on a sleeping or failing drive -
        // it's let go (its thread ends when Windows answers, and its result is dropped), so the page can start again
        public static bool LetGoIfStuck()
        {
            var p = Prog; if (p == null || !p.Stop || (DateTime.UtcNow - p.StopAt).TotalSeconds < 20) return false;
            lock (gate) { if (Prog != p) return false; p.LetGo = true; Running = ""; Prog = null; }
            Program.Log("drive check: let go of a walk that didn't stop in 20 s"); return true;
        }
        // how far a running walk is, 0..1, from the bytes counted against the drive's used space
        public static double Done01(long used) { var p = Prog; if (p == null || used <= 0) return 0; return Math.Max(0, Math.Min(0.99, p.Bytes / (double)used)); }

        // ---------- history: one line per check, and the biggest folders of the last two
        public sealed class History { public List<long[]> Checks = new List<long[]>(); public Dictionary<string, long> Now = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase), Before = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase); public DateTime BeforeAt; public bool NowLean, BeforeLean; }   /* Lean: memory ran short in that walk, so its list of folders is not complete */
        /* Checks: { ticks (UTC), used, total } oldest first */
        static readonly Dictionary<string, History> cache = new Dictionary<string, History>(StringComparer.OrdinalIgnoreCase);
        public static History HistoryOf(string drive)
        {
            lock (cache) { History h; if (cache.TryGetValue(drive, out h)) return h; }
            var r = ReadHistory(drive);
            lock (cache) cache[drive] = r;
            return r;
        }
        static History ReadHistory(string drive)
        {
            var h = new History();
            try
            {
                string p = Storage.HistoryFor(drive); if (!File.Exists(p)) return h;
                foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
                {
                    var f = line.Split('\t'); long a, b, c;
                    if (f[0] == "check" && f.Length >= 4 && long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out a) && long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out b) && long.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out c)) h.Checks.Add(new[] { a, b, c });
                    else if (f[0] == "f" && f.Length >= 4 && long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out a)) (f[1] == "1" ? h.Now : h.Before)[f[3]] = a;
                    else if (f[0] == "lean" && f.Length >= 2) { if (f[1] == "1") h.NowLean = true; else h.BeforeLean = true; }   /* a line of its own: an older AdeeboMeter skips it */
                    else if (f[0] == "before" && f.Length >= 2 && long.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out a)) h.BeforeAt = new DateTime(a, DateTimeKind.Utc).ToLocalTime();
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("drive history: " + e.Message); }
            return h;
        }
        // folder -> bytes from a walk: the kept tree, the apps' data folders, the install folders. Only 10 MB and up, 3000 at most
        public static Dictionary<string, long> FolderSizes(Storage.Scan s)
        {
            var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            Action<Storage.Node, int> walk = null;
            walk = (n, depth) => { if (depth > 0 && n.Name != "" && n.Name != "*" && !n.Blocked) d[n.Path] = n.Bytes; foreach (var k in n.Kids) walk(k, depth + 1); };
            if (s.Root != null) walk(s.Root, 0);
            foreach (var x in s.Data) d[x.Path] = x.Bytes;
            foreach (var kv in s.Installs) d[kv.Key] = kv.Value;
            return d.Where(kv => kv.Value >= 10L << 20).OrderByDescending(kv => kv.Value).Take(3000).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        }
        public static void AddHistory(Storage.Scan s)
        {
            if (s == null) return;
            var old = ReadHistory(s.Drive);
            long ticks = s.At.ToUniversalTime().Ticks;
            old.Checks.RemoveAll(c => Math.Abs(c[0] - ticks) < TimeSpan.TicksPerMinute);
            old.Checks.Add(new[] { ticks, s.Used, s.Total });
            var keep = old.Checks.OrderBy(c => c[0]).Skip(Math.Max(0, old.Checks.Count - 60)).ToList();   /* a little over a year of weeks */
            var b = new StringBuilder("history\t1\n");
            foreach (var c in keep) b.Append("check\t").Append(c[0].ToString(CultureInfo.InvariantCulture)).Append('\t').Append(c[1].ToString(CultureInfo.InvariantCulture)).Append('\t').Append(c[2].ToString(CultureInfo.InvariantCulture)).Append('\n');
            if (old.Now.Count > 0 && keep.Count >= 2) b.Append("before\t").Append(keep[keep.Count - 2][0].ToString(CultureInfo.InvariantCulture)).Append('\n');
            if (old.NowLean) b.Append("lean\t0\n"); if (s.Lean) b.Append("lean\t1\n");
            foreach (var kv in old.Now) b.Append("f\t0\t").Append(kv.Value.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(kv.Key.Replace('\t', ' ')).Append('\n');
            foreach (var kv in FolderSizes(s)) b.Append("f\t1\t").Append(kv.Value.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(kv.Key.Replace('\t', ' ')).Append('\n');
            try { SafeFile.WriteText(Storage.HistoryFor(s.Drive), b.ToString()); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("drive history: " + e.Message); }
            lock (cache) cache.Remove(s.Drive);
        }

        // ---------- what the history says
        // when the drive fills up: bytes a week over the checks of the last 3 months (4 or more over three weeks, growing in most of them: one big download isn't a trend).
        // null when it isn't growing or there isn't enough to say
        public sealed class Fill { public double Weeks; public long PerWeek; public int Checks; public List<long[]> Points = new List<long[]>(); }
        public static Fill FillsUp(History h)
        {
            var pts = h.Checks.Where(c => new DateTime(c[0], DateTimeKind.Utc) > DateTime.UtcNow.AddDays(-92)).OrderBy(c => c[0]).ToList();
            if (pts.Count < 4) return null;
            double span = (pts[pts.Count - 1][0] - pts[0][0]) / (double)TimeSpan.TicksPerDay; if (span < 20.5) return null;
            int up = 0; for (int i = 1; i < pts.Count; i++) if (pts[i][1] > pts[i - 1][1]) up++; if (up * 3 < (pts.Count - 1) * 2) return null;
            /* least squares: used bytes over days */
            double mx = pts.Average(c => c[0] / (double)TimeSpan.TicksPerDay), my = pts.Average(c => (double)c[1]), sxy = 0, sxx = 0;
            foreach (var c in pts) { double dx = c[0] / (double)TimeSpan.TicksPerDay - mx; sxy += dx * (c[1] - my); sxx += dx * dx; }
            if (sxx <= 0) return null;
            double perDay = sxy / sxx; if (perDay <= 0) return null;
            var last = pts[pts.Count - 1]; double free = last[2] - last[1]; if (free <= 0) return null;
            return new Fill { Weeks = free / perDay / 7, PerWeek = (long)(perDay * 7), Checks = pts.Count, Points = pts };
        }
        // what grew or shrank since the check before, by 100 MB or more; a folder whose change is mostly one inside it is left
        // out (that one says it better)
        public sealed class Change { public string Path = ""; public long Delta, Bytes; }
        public static List<Change> Grew(History h, int max)
        {
            var all = new List<Change>();
            if (h.Before.Count == 0) return all;
            foreach (var kv in h.Now) { long? delta = Delta(h, kv.Key); if (delta != null && Math.Abs(delta.Value) >= 100L << 20) all.Add(new Change { Path = kv.Key, Delta = delta.Value, Bytes = kv.Value }); }
            foreach (var kv in h.Before) if (!h.Now.ContainsKey(kv.Key) && kv.Value >= 100L << 20 && !Gone(kv.Key, h.Now)) { long? delta = Delta(h, kv.Key); if (delta != null && Math.Abs(delta.Value) >= 100L << 20) all.Add(new Change { Path = kv.Key, Delta = delta.Value, Bytes = 0 }); }
            var keep = all.Where(c => !all.Any(o => o != c && o.Path.StartsWith(c.Path + "\\", StringComparison.OrdinalIgnoreCase) && Math.Sign(o.Delta) == Math.Sign(c.Delta) && Math.Abs(o.Delta) >= Math.Abs(c.Delta) * 0.7)).ToList();
            return keep.OrderByDescending(c => Math.Abs(c.Delta)).Take(max).ToList();
        }
        /* a folder missing now only because it dropped under 10 MB or out of the kept list is not "gone": only when its parent is still listed */
        static bool Gone(string path, Dictionary<string, long> now) { int i = path.LastIndexOf('\\'); string parent = i > 2 ? path.Substring(0, i) : ""; return !now.ContainsKey(parent); }
        // 19 Dec PC review: how much a folder changed between the two checks, or null when that can't be told. A folder in only
        // one of the two lists isn't "new" or "gone" by its whole size: the lists keep the 14 biggest of a folder, 10 MB and up,
        // 3000 at most, fewer after a short-memory walk - so it may just have been left out. It counts only when its parent's
        // change (the drive's used space for a top folder) shows it was under the lists' 10 MB on the other side - really absent;
        // a parent not in both lists says nothing
        internal static long? Delta(History h, string path)
        {
            long now, was; bool n1 = h.Now.TryGetValue(path, out now), n0 = h.Before.TryGetValue(path, out was);
            if (n1 && n0) return now - was;
            if (!n1 && !n0 || n1 && !n0 && h.BeforeLean || n0 && !n1 && h.NowLean) return null;   /* missing from a short list isn't missing from the drive */
            long? pd = ParentDelta(h, path); if (pd == null) return null;
            const long Listed = 10L << 20;   /* FolderSizes keeps 10 MB and up */
            if (n1) { long least = Math.Max(0, now - pd.Value); return least < Listed && now - least > 0 ? now - least : (long?)null; }   /* it was at least this much before: under 10 MB = really new */
            long left = Math.Max(0, was + pd.Value); return left < Listed && was - left > 0 ? -(was - left) : (long?)null;                  /* at least this much is still there: under 10 MB = really gone */
        }
        static long? ParentDelta(History h, string path)
        {
            string p = (path ?? "").TrimEnd('\\'); int i = p.LastIndexOf('\\'); if (i < 0) return null;
            if (i <= 2) { if (h.Checks.Count < 2) return null; return h.Checks[h.Checks.Count - 1][1] - h.Checks[h.Checks.Count - 2][1]; }   /* C:\Users: the drive's used space */
            string parent = p.Substring(0, i); long a, b;
            return h.Now.TryGetValue(parent, out a) && h.Before.TryGetValue(parent, out b) ? a - b : (long?)null;
        }

        // ---------- what the walk itself says
        // the biggest folders: a folder mostly made of one inside it gives way to that one
        public static List<KeyValuePair<string, long>> Biggest(Storage.Scan s, int max)
        {
            var d = FolderSizes(s).Where(kv => kv.Key.TrimEnd('\\').Count(ch => ch == '\\') >= 2).ToList();   /* the drive's own top folders (Windows, Program Files) are in the treemap already */
            var keep = d.Where(kv => !d.Any(o => o.Key.Length > kv.Key.Length && o.Key.StartsWith(kv.Key + "\\", StringComparison.OrdinalIgnoreCase) && o.Value >= kv.Value / 2)).ToList();
            /* one per branch: a folder and one inside it are never both listed (dotnet beside dotnet\\sdk, seen 14 Dec) */
            var outp = new List<KeyValuePair<string, long>>();
            foreach (var one in keep.OrderByDescending(x => x.Value))
            {
                if (outp.Any(o => o.Key.StartsWith(one.Key + "\\", StringComparison.OrdinalIgnoreCase) || one.Key.StartsWith(o.Key + "\\", StringComparison.OrdinalIgnoreCase))) continue;
                outp.Add(one); if (outp.Count >= max) break;
            }
            return outp;
        }
        // folders in AppData and ProgramData that no installed app looks like and where nothing has changed for 60 days: probably
        // left by an app that was removed (it stopped writing). Program Files is left out - a folder there with no uninstall
        // entry is mostly a tool in use (an SDK, WSL), seen on the first real render. Loose on purpose the other way: anything an
        // app's name or publisher could own is not listed. 200 MB and up
        static readonly string[] NotApps = { "microsoft", "windows", "packages", "temp", "programs", "common files", "internet explorer", "windowsapps", "modifiablewindowsapps", "reference assemblies", "msbuild", "dotnet", "windows defender", "windows nt", "windows mail", "windows media player", "windows photo viewer", "windows portable devices", "windows sidebar", "windowspowershell", "package cache", "nvidia", "nvidia corporation", "intel", "amd", "realtek", "crashdumps", "d3dscache", "connecteddevicesplatform", "comms", "publishers", "virtualstore", "regid", "ssh", "adeebometer", "pip", "npm", "npm-cache", "nuget", "uninstall information", "installshield installation information", "usoshared", "usoprivate", "softwaredistribution", "ssl", "docker", "jetbrains", "github", "mozilla", "google", "apple", "adobe", "oracle", "java", "python", "steam", "epic", "unity", "hp", "dell", "lenovo", "asus", "acer", "logitech", "chocolatey", "android", "wsl", "runner" };
        public static List<KeyValuePair<string, long>> Leftovers(Storage.Scan s, List<Storage.App> apps)
        {
            var outp = new List<KeyValuePair<string, long>>(); if (s == null || apps == null) return outp;
            var hidden = new HashSet<string>((Cfg.NotLeftover ?? "").Split('|').Where(z => z != ""), StringComparer.OrdinalIgnoreCase);
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var squashed = new List<string>();
            foreach (var a in apps)
            {
                foreach (var p in a.DataPaths) claimed.Add(p);
                if (a.Install != "") claimed.Add(a.Install);
                foreach (var w in Storage.Words(a.Name).Concat(Storage.Words(a.Publisher))) if (w.Length >= 4) words.Add(w);
                squashed.Add(Squash(a.Name)); squashed.Add(Squash(a.Publisher));
            }
            var cand = new List<KeyValuePair<string, long>>(); long quiet = (DateTime.UtcNow - TimeSpan.FromDays(60)).Ticks;
            foreach (var d in s.Data) if (d.Level == 1 && d.Newest > 0 && d.Newest < quiet) cand.Add(new KeyValuePair<string, long>(d.Path, d.Bytes));   /* 0: a walk from before 14 Dec, not known - not listed */
            foreach (var c in cand)
            {
                if (c.Value < 200L << 20 || hidden.Contains(c.Key)) continue;
                string name = Leaf(c.Key); string sq = Squash(name);
                if (sq.Length < 3 || NotApps.Contains(name.ToLowerInvariant()) || name.StartsWith(".", StringComparison.Ordinal) || name.StartsWith("{", StringComparison.Ordinal)) continue;
                if (claimed.Contains(c.Key) || claimed.Any(p => p.StartsWith(c.Key + "\\", StringComparison.OrdinalIgnoreCase) || c.Key.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase))) continue;
                if (Storage.Words(name).Any(w => words.Contains(w)) || squashed.Any(q => q.Length >= 3 && (q.Contains(sq) || sq.Contains(q)))) continue;
                outp.Add(c);
            }
            return outp.OrderByDescending(c => c.Value).Take(8).ToList();
        }
        // a path's last part, by Windows' separator (the self-test runs elsewhere too)
        public static string Leaf(string p) { p = (p ?? "").TrimEnd('\\'); int i = p.LastIndexOf('\\'); return i >= 0 ? p.Substring(i + 1) : p; }
        static string Squash(string s) { return new string((s ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray()); }
        // how much an app's folders (install and data) changed since the check before; 0 when unknown
        public static long AppDelta(History h, Storage.App a)
        {
            if (h == null || h.Before.Count == 0) return 0;
            long d = 0; bool any = false;
            foreach (var p in new[] { a.Install }.Concat(a.DataPaths))
            {
                if (string.IsNullOrEmpty(p)) continue;
                long? one = Delta(h, p);   /* 19 Dec PC review: a folder in only one list counts only as far as its parent changed */
                if (one != null) { d += one.Value; any = true; }
            }
            return any ? d : 0;
        }
    }
}
