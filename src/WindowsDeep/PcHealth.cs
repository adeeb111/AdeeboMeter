// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // The PC itself: memory pressure, disk latency, heat / throttling, driver interrupts, frozen windows, slow leaks,
    // crashes, background jobs, what changed, battery and disk space. All local, all without admin.
    static class PcHealth
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string Gb(double b) { return (b / 1073741824.0).ToString(b >= 10737418240 ? "0" : "0.0", CultureInfo.CurrentCulture) + " GB"; }

        // ---------- performance counters (made once, read every few seconds by Brain; NaN when Windows won't give them)
        static readonly object k = new object(); static Dictionary<string, PerformanceCounter> pc; static DateTime pcBrokenAt = DateTime.MinValue; static Pdh hp; static DateTime hpBrokenAt = DateTime.MinValue;
        static readonly string[][] Wanted = {
            new[] { "faults", "Memory", "Pages Input/sec", "" }, new[] { "commit", "Memory", "Committed Bytes", "" }, new[] { "limit", "Memory", "Commit Limit", "" },
            new[] { "diskms", "PhysicalDisk", "Avg. Disk sec/Transfer", "_Total" }, new[] { "queue", "PhysicalDisk", "Current Disk Queue Length", "_Total" },
            new[] { "perf", "Processor Information", "% Processor Performance", "_Total" }, new[] { "intr", "Processor", "% Interrupt Time", "_Total" }, new[] { "dpc", "Processor", "% DPC Time", "_Total" },
            new[] { "idle", "PhysicalDisk", "% Idle Time", "_Total" }, new[] { "dbytes", "PhysicalDisk", "Disk Bytes/sec", "_Total" },
            new[] { "plimit", "Processor Information", "% Performance Limit", "_Total" } };   /* 21 Dec (diagnosis): the firmware holding the processor back, in the felt-slow record */
        public static Dictionary<string, double> Sample()
        {
            var v = new Dictionary<string, double>();
            lock (k)
            {
                // 1 Dec (widget idle cost): the ten numbers come from one PDH collect every 5 s - ten PerformanceCounters each read and
                // parsed their whole category block. The counters below are the fallback where PDH isn't usable.
                if (hp == null && pc == null && (DateTime.UtcNow - hpBrokenAt).TotalSeconds > 60)
                {
                    hp = Pdh.Open(Wanted.Select(w => "\\" + w[1] + (w[3] != "" ? "(" + w[3] + ")" : "") + "\\" + w[2]).ToArray());
                    if (hp == null) hpBrokenAt = DateTime.UtcNow;
                }
                if (hp != null)
                {
                    var vals = new double[Wanted.Length];
                    if (hp.Read(vals))
                    {
                        for (int i = 0; i < Wanted.Length; i++) v[Wanted[i][0]] = vals[i];
                        if (!double.IsNaN(v["diskms"])) v["diskms"] *= 1000;
                        Clamp(v); return v;
                    }
                    hp.Dispose(); hp = null; hpBrokenAt = DateTime.UtcNow;   /* the collect failed: the counters take over for a minute */
                }
                if (pc == null && (DateTime.UtcNow - pcBrokenAt).TotalSeconds > 60)   /* PC-044: tried again a minute later - Windows' counters can come back */
                {
                    pc = new Dictionary<string, PerformanceCounter>();
                    foreach (var w in Wanted) try { var c = new PerformanceCounter(w[1], w[2], w[3], true); c.NextValue(); pc[w[0]] = c; } catch (Exception e) { Program.Log("counter " + w[2] + ": " + e.Message); }
                    if (pc.Count == 0) { pcBrokenAt = DateTime.UtcNow; pc = null; }
                }
                foreach (var w in Wanted) { PerformanceCounter c; double x = double.NaN; if (pc != null && pc.TryGetValue(w[0], out c)) try { x = c.NextValue(); } catch { } v[w[0]] = x; }
            }
            if (!double.IsNaN(v["diskms"])) v["diskms"] *= 1000;
            Clamp(v); return v;
        }
        // 19 Dec (17ef2a30): Windows' "% Idle Time" goes over 100 under load (a known counter quirk) - a percentage is kept in 0-100 where it's read
        static void Clamp(Dictionary<string, double> v) { double x; if (v.TryGetValue("idle", out x) && !double.IsNaN(x)) v["idle"] = Math.Max(0, Math.Min(100, x)); }
        public static void Release() { lock (k) { if (hp != null) { hp.Dispose(); hp = null; } hpBrokenAt = DateTime.MinValue; if (pc != null) foreach (var c in pc.Values) c.Dispose(); pc = null; pcBrokenAt = DateTime.MinValue; } }

        // 1 Jan 2027: a processor with nothing to do slows down on purpose - "held back" only when it is asked to work
        internal static int SpeedLv(double perf, double cpu) { return double.IsNaN(perf) || perf <= 0 ? 3 : perf >= Limits.PerfLow ? 0 : cpu > 50 ? 1 : 3; }
        public static List<string[]> Pressure(Monitor m)
        {
            var rows = new List<string[]>(); var v = Sample(); Thread.Sleep(1000); v = Sample();
            double f = v["faults"], cm = v["commit"], lim = v["limit"], dms = v["diskms"], q = v["queue"], perf = v["perf"], intr = v["intr"], dpc = v["dpc"]; if (perf <= 0) perf = double.NaN;   /* 0%: not reported (some virtual machines) */
            double mUse = m == null ? double.NaN : m.Mem.Avg(3), cUse = lim > 0 ? 100 * cm / lim : double.NaN; bool tight = double.IsNaN(mUse) && double.IsNaN(cUse) || mUse > Limits.MemShort || cUse > Limits.MemShort;   /* 22 Dec: pages alone don't mean memory is full */
            rows.Add(double.IsNaN(f) ? R(3, "Memory pressure", "Windows didn't give this counter", "", "u") : R(!(f > Limits.PagesAmber) || !tight ? 0 : f > Limits.PagesRed ? 2 : 1, "Memory read back from disk", f.ToString("0", CultureInfo.CurrentCulture) + " pages/s", f > Limits.PagesAmber && !tight ? "Memory isn't full, so these are mostly files and programs being opened - not a shortage." : f > Limits.PagesAmber ? "Memory is full, so Windows keeps reading parts of programs back from the disk - that's what feels slow. Close a heavy app (What's running shows who)." : "Memory isn't under pressure.", "w"));
            if (!double.IsNaN(cm) && !double.IsNaN(lim) && lim > 0) rows.Add(R(cm / lim > Limits.CommitRed ? 2 : cm / lim > Limits.CommitAmber ? 1 : 0, "Committed memory", Gb(cm) + " of " + Gb(lim) + " (" + (100 * cm / lim).ToString("0", CultureInfo.CurrentCulture) + "%)", cm / lim > 0.9 ? "Near the limit: programs may fail to start or crash. Close apps, or let Windows grow the page file." : "", "w"));
            rows.Add(double.IsNaN(dms) ? R(3, "Disk latency", "not available", "", "u") : R(dms > Limits.DiskMsRed && !(q < 0.5) ? 2 : /* 22 Dec: one slow request with nothing waiting is not a slow disk (443 ms at queue 0 led over a full line) */ dms > Limits.DiskMsRed || dms > Limits.DiskMsAmber && !(q < 0.5) ? 1 : 0, "Disk latency", dms.ToString("0.0", CultureInfo.CurrentCulture) + " ms per request" + (double.IsNaN(q) ? "" : " · queue " + q.ToString("0", CultureInfo.CurrentCulture)), dms > 15 ? "Normal is under 10 ms (SSD under 2). Slow disk = slow everything. See 'Disk' for who's using it and the disk's health." : "", "w"));
            rows.Add(double.IsNaN(perf) ? R(3, "Processor speed", "not available", "", "u") : R(SpeedLv(perf, m == null ? double.NaN : m.Cpu.Avg(3)), "Processor speed", perf.ToString("0", CultureInfo.CurrentCulture) + "% of its rated speed", SpeedLv(perf, m == null ? double.NaN : m.Cpu.Avg(3)) == 3 ? "It has little to do right now, so it runs slowly to save power. Not judged." : perf < Limits.PerfLow ? "It's being held back (" + HwLive.HeldWhyNow() + "). Plug in, check vents, Settings > Power > Best performance." : "", "w"));
            if (!double.IsNaN(intr) && !double.IsNaN(dpc)) rows.Add(R(intr + dpc > Limits.DriverRed ? 2 : intr + dpc > Limits.DriverAmber ? 1 : 0, "Driver interrupts", (intr + dpc).ToString("0.0", CultureInfo.CurrentCulture) + "% of the processor", intr + dpc > 6 ? "A driver is keeping the processor busy - the usual cause of crackling audio and stuttering mice. Update Wi-Fi, audio and graphics drivers." : "", "w"));
            var ps = System.Windows.Forms.SystemInformation.PowerStatus;
            // a desktop or VM says "unknown" (255): no battery talk then
            bool noBat = (ps.BatteryChargeStatus & (System.Windows.Forms.BatteryChargeStatus.NoSystemBattery | System.Windows.Forms.BatteryChargeStatus.Unknown)) != 0 || ps.BatteryLifePercent > 1f;
            rows.Add(R(3, "Power", ps.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online || (noBat && ps.PowerLineStatus != System.Windows.Forms.PowerLineStatus.Offline) ? "plugged in" : noBat ? "on battery" : "on battery " + (ps.BatteryLifePercent * 100).ToString("0", CultureInfo.CurrentCulture) + "%", "", "w"));
            return rows;
        }

        // ---------- graphics card per app (GPU engine counters, sampled twice on press)
        // a program crash or hang, as Windows' own Application Error / Application Hang record it (other programs use 1000 and 1002 too, PC-048) - every reader uses this
        internal const string CrashProviders = "((EventID=1000 and Provider[@Name='Application Error']) or (EventID=1002 and Provider[@Name='Application Hang']))";
        // 21 Dec (duplicate reads): the per-program view of the one GPU reader (GpuNow) - every card, each program's busiest engine,
        // as Task Manager; the row format "N% of the graphics card" stays (the tool's picture reads it)
        public static List<string[]> Gpu()
        {
            var rows = new List<string[]>();
            GpuNow.Snap s = null; try { s = GpuNow.Get(2); } catch (Exception e) { if (e is OutOfMemoryException) throw; rows.Add(R(3, "Graphics card", "Windows didn't give GPU counters here (" + Draw.Trunc(e.Message, 50) + ")", "", "u")); return rows; }
            if (s == null || !s.Real) { rows.Add(R(3, "Graphics card", "Windows gave no graphics counters here - can't tell what uses it", "", "u")); return rows; }
            var by = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            return GpuRows(s, by);
        }
        internal static List<string[]> GpuRows(GpuNow.Snap s, Dictionary<string, double> by)
        {
            var rows = new List<string[]>(); if (s.PidBusy.Count == 0 && double.IsNaN(s.Busy)) { rows.Add(R(3, "Graphics card", "Windows didn't report how busy it is", "", "u")); return rows; }
            foreach (var kv in s.PidBusy) { string n = GpuNow.NameOf(kv.Key); double o; by.TryGetValue(n, out o); by[n] = Math.Min(100, o + kv.Value); }
            foreach (var kv in by.Where(x => x.Value >= 0.5).OrderByDescending(x => x.Value).Take(8)) rows.Add(R(kv.Value > 60 ? 1 : 0, kv.Key, kv.Value.ToString("0", CultureInfo.CurrentCulture) + "% of the graphics card", "", "w"));
            if (rows.Count == 0) rows.Add(R(0, "Graphics card", "nothing is using it noticeably right now", "", "w"));
            return rows;
        }

        // ---------- frozen windows (checked by Brain every 10 s)
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        // PC-045: a frozen program is remembered by pid, name and start time, so an exit or a reused pid isn't told as "recovered"
        sealed class Hung { public DateTime Since, Started; public string Name = "A program"; }
        static DateTime StartOf(int pid) { try { using (var p = Process.GetProcessById(pid)) return p.StartTime; } catch (ArgumentException) { return DateTime.MinValue; } catch (InvalidOperationException) { return DateTime.MinValue; } catch (System.ComponentModel.Win32Exception) { return DateTime.MaxValue; } catch (NotSupportedException) { return DateTime.MaxValue; } }   /* MaxValue: running, but its start time can't be read (an elevated program) - bug-hunt ML-162 */
        static readonly Dictionary<int, Hung> hungSince = new Dictionary<int, Hung>();
        // memory hunt 13 Dec: one callback and one set for every 10 s check, not a new closure and delegate each time (both guarded by hungSince)
        static readonly HashSet<int> hungNow = new HashSet<int>();
        // Windows draws a stand-in ("Ghost") over a frozen program's window, and dwm owns it: "dwm stopped responding" named the wrong program (1 Jan 2027)
        [DllImport("user32.dll")] static extern IntPtr HungWindowFromGhostWindow(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder b, int most);
        static IntPtr Behind(IntPtr h)
        {
            var b = new StringBuilder(16); if (GetClassName(h, b, b.Capacity) == 0 || b.ToString() != "Ghost") return h;
            try { return HungWindowFromGhostWindow(h); } catch (EntryPointNotFoundException) { return IntPtr.Zero; }   /* no name is better than a wrong one */
        }
        static readonly EnumProc hungCb = delegate(IntPtr h, IntPtr l) { if (IsWindowVisible(h) && GetWindow(h, 4) == IntPtr.Zero && IsHungAppWindow(h)) { int pid; if (GetWindowThreadProcessId(Behind(h), out pid) != 0) hungNow.Add(pid); } return true; };
        public static void HungTick(Monitor m)
        {
            lock (hungSince)
            {
                var now = hungNow; now.Clear();
                EnumWindows(hungCb, IntPtr.Zero);
                foreach (int pid in now) if (!hungSince.ContainsKey(pid)) { var h = new Hung { Since = DateTime.Now, Started = StartOf(pid) }; try { using (var p = Process.GetProcessById(pid)) h.Name = p.ProcessName; } catch (ArgumentException) { } catch (InvalidOperationException) { } hungSince[pid] = h; }
                foreach (var pid in hungSince.Keys.ToList())
                {
                    var h = hungSince[pid]; var st = StartOf(pid); bool same = st != DateTime.MinValue && (st == h.Started || st == DateTime.MaxValue || h.Started == DateTime.MaxValue);   /* unreadable but still running counts as the same program */
                    if (now.Contains(pid) && same) continue;
                    var secs = (DateTime.Now - h.Since).TotalSeconds; hungSince.Remove(pid);
                    if (secs >= 8) m.Events.Add(1, "pc", h.Name + (same ? " stopped responding for " + secs.ToString("0", CultureInfo.CurrentCulture) + " s" : " stopped responding and closed (after about " + secs.ToString("0", CultureInfo.CurrentCulture) + " s)"));
                }
            }
        }

        // ---------- slow leaks: memory and handles per program, every 5 minutes, last 2 hours (in memory only)
        static readonly List<Tuple<DateTime, Dictionary<string, long[]>>> snaps = new List<Tuple<DateTime, Dictionary<string, long[]>>>();
        public static void LeakTick()
        {
            var d = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
            var all = ProcSnap.Take();   /* 2 Dec: memory and handles per program from Windows' one list */
            if (all != null) { foreach (var q in all) { if (q.Pid == 0 || q.Name == "") continue; long[] o; if (!d.TryGetValue(q.Name, out o)) d[Pooled(q.Name)] = o = new long[3]; o[0] += q.Private; o[1] += q.Handles; o[2]++; } }
            else
                foreach (var p in Process.GetProcesses())
                    using (p) try { long[] o; if (!d.TryGetValue(p.ProcessName, out o)) d[Pooled(p.ProcessName)] = o = new long[3]; o[0] += p.PrivateMemorySize64; o[1] += p.HandleCount; o[2]++; } catch { }
            lock (snaps) { snaps.Add(Tuple.Create(DateTime.Now, d)); while (snaps.Count > 25) snaps.RemoveAt(0); }
        }
        // memory hunt 13 Dec: the 25 kept snapshots (and the 60 disk minutes) share one string per program name, not a fresh copy each time
        static readonly Dictionary<string, string> namePool = new Dictionary<string, string>(StringComparer.Ordinal);
        static string Pooled(string n)
        {
            lock (namePool)
            {
                string s; if (namePool.TryGetValue(n, out s)) return s;
                if (namePool.Count > 3000) namePool.Clear();   /* capped: names in older snapshots stay valid, they just aren't shared */
                namePool[n] = n; return n;
            }
        }
        public static List<string[]> Leaks()
        {
            List<Tuple<DateTime, Dictionary<string, long[]>>> s; lock (snaps) s = snaps.ToList(); return LeaksOf(s);
        }
        // 1 Jan 2027: 15 minutes of growth is a program starting up. It takes an hour of looks, growing in most of them - memory and handles alike
        internal const int LeakLooks = 12;
        internal static List<string[]> LeaksOf(List<Tuple<DateTime, Dictionary<string, long[]>>> s)
        {
            var rows = new List<string[]>(); bool sure = s.Count >= LeakLooks;
            if (s.Count < 3) { rows.Add(R(3, "Slow leaks", "still watching - needs about an hour (" + s.Count + " of " + LeakLooks + " looks)", "AdeeboMeter checks every program's memory every 5 minutes while it runs.", "u")); return rows; }
            var a = s.First(); var b = s.Last(); double hrs = Math.Max(0.1, (b.Item1 - a.Item1).TotalHours);
            foreach (var kv in b.Item2)
            {
                long[] o; if (!a.Item2.TryGetValue(kv.Key, out o)) continue;
                // PC-046: more copies of a program isn't a leak - growth only counts while the same number of copies runs
                var counts = s.Select(x => { long[] y; return x.Item2.TryGetValue(kv.Key, out y) && y.Length > 2 ? y[2] : -1; }).ToList();
                if (counts.Distinct().Count() > 1) { long dm2 = kv.Value[0] - o[0]; if (dm2 > 300L << 20) rows.Add(R(3, kv.Key, "+" + Gb(dm2) + " in " + hrs.ToString("0.#", CultureInfo.CurrentCulture) + " h, but it went from " + counts.First() + " to " + counts.Last() + " running copies - more windows or tabs, not a leak", "", "w")); continue; }
                long dm = kv.Value[0] - o[0], dh = kv.Value[1] - o[1];
                Func<int, bool> steady = at => { var v = s.Select(x => { long[] y; return x.Item2.TryGetValue(kv.Key, out y) ? y[at] : 0; }).ToList(); return v.Zip(v.Skip(1), (p, q) => q >= p).Count(t => t) >= (s.Count - 1) * 0.8 && v[v.Count - 1] > v[v.Count / 2]; };   /* and still growing in the second half */
                bool memUp = dm > 300L << 20 && steady(0); if (memUp || dh > 3000 && steady(1)) rows.Add(R(!sure ? 3 : memUp && dm > 1L << 30 ? 2 : 1, kv.Key, (dm > 0 ? "+" + Gb(dm) : "") + (dh > 3000 ? (dm > 0 ? " · " : "") + "+" + dh + " handles" : "") + " in " + hrs.ToString("0.#", CultureInfo.CurrentCulture) + " h", sure ? "It has kept growing all this time. Restarting it frees the memory. If it happens every day, update the app." : "It has grown so far. Still watching: an hour tells whether it stops.", "w"));
            }
            if (rows.Count == 0) rows.Add(R(sure ? 0 : 3, "Slow leaks", "no program has kept growing over the last " + hrs.ToString("0.#", CultureInfo.CurrentCulture) + " h", "", "w"));
            return rows;
        }

        // what a program's crashes say about a culprit. 22 Dec (numbers): one crash in a Windows file read "the same add-in each time -
        // disable it". A file is named only when it was there in 3 crashes or more; Windows' own files are never the advice
        internal static string CrashAdvice(string app, List<string[]> mods)
        {
            const string plain = "Update the app; if it keeps happening, repair or reinstall it.";
            var top = mods.GroupBy(m => m[0], StringComparer.OrdinalIgnoreCase).Where(g => g.Count() >= 3 && !g.Key.Equals("unknown", StringComparison.OrdinalIgnoreCase) && !g.Key.Equals(app, StringComparison.OrdinalIgnoreCase)).OrderByDescending(g => g.Count()).FirstOrDefault(); if (top == null) return plain;
            string path = top.Select(m => m[1] ?? "").FirstOrDefault(p => p != "") ?? "", n = top.Key + " was the file in " + top.Count() + " of these crashes";
            if (path.IndexOf("\\DriverStore\\", StringComparison.OrdinalIgnoreCase) >= 0) return n + " - it belongs to a device driver: update that driver from the maker's site.";
            if (path == "" || WindowsFile(path)) return plain;   /* no path: whose file it is isn't known */
            string dir = Path.GetDirectoryName(path) ?? ""; return n + " (" + Draw.Trunc(dir, 70) + "). Update the app it belongs to; if it's an add-in, try without it.";
        }
        static bool WindowsFile(string path) { string w = Environment.GetFolderPath(Environment.SpecialFolder.Windows); return (w != "" && path.StartsWith(w.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) || Regex.IsMatch(path, @"^([A-Za-z]:)?\\Windows\\", RegexOptions.IgnoreCase); }
        // ---------- crashes and hangs from the Application log
        public static List<string[]> Crashes()
        {
            var rows = new List<string[]>(); string err;
            // PC-048: the crash and hang reporters only - other programs use IDs 1000 and 1002 too. PC-047: enough to cover a week, and said when it doesn't
            const int Cap = 300; var evs = EvLog.Recent("Application", CrashProviders, 24 * 7, Cap, out err);
            if (err != "") { rows.Add(R(3, "Crashes", err, "", "u")); return rows; }
            var g = evs.Select(e =>
            {
                var app = Regex.Match(e.Text, @"(?:Faulting application name|The program)\s*:?\s*([^\s,]+)", RegexOptions.IgnoreCase);
                var mod = Regex.Match(e.Text, @"Faulting module name\s*:\s*([^\s,]+)", RegexOptions.IgnoreCase);
                // the event's own data (the same in every language): 1000 and 1002 carry the program first, 1000 the module 4th
                var data = Regex.Matches(e.Xml ?? "", @"<Data(?: Name=['""][^'""]*['""])?>([^<]*)</Data>").Cast<Match>().Select(z => System.Net.WebUtility.HtmlDecode(z.Groups[1].Value).Trim()).ToList();
                string appX = data.Count > 0 && data[0].EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? data[0] : "", modX = e.Id == 1000 && data.Count > 3 && data[3] != "" ? data[3] : "", modP = e.Id == 1000 && data.Count > 11 && data[11].IndexOf('\\') > 0 ? data[11] : "";
                return new { e, ModPath = modP, App = appX != "" ? appX : app.Success ? app.Groups[1].Value : "a program", Mod = modX != "" ? modX : mod.Success ? mod.Groups[1].Value : "", Hang = e.Id == 1002 };
            }).GroupBy(x => x.App + (x.Hang ? " (hang)" : "")).OrderByDescending(x => x.Count()).ToList(); int moreProgs = Math.Max(0, g.Count - 8);
            foreach (var x in g.Take(8))
            {
                var mods = x.Where(y => y.Mod != "").GroupBy(y => y.Mod).OrderByDescending(y => y.Count()).Select(y => y.Key).Take(2).ToList();
                rows.Add(R(x.Count() >= 3 ? 2 : 1, x.Key, x.Count() + (x.Count() == 1 ? " time" : " times") + (evs.Capped ? " (at least)" : "") + " this week · last " + x.First().e.T.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture) + (mods.Count > 0 ? " · in " + string.Join(", ", mods) : ""),
                    CrashAdvice(x.First().App, x.Where(y => y.Mod != "").Select(y => new[] { y.Mod, y.ModPath }).ToList()), "w"));
            }
            if (moreProgs > 0) rows.Add(R(1, "More programs", "+" + moreProgs + " more crashed or hung this week: " + string.Join(", ", g.Skip(8).Take(4).Select(z => z.Key)) + (moreProgs > 4 ? ", ..." : ""), "", "w"));   /* T99-5 */
            if (rows.Count == 0) rows.Add(R(0, "Crashes", "no program crashed or hung in the last 7 days", "", "w"));
            else if (evs.Capped) rows.Insert(0, R(3, "Counted", "the newest " + Cap + " crashes and hangs (" + evs.Last().T.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture) + " onwards) - there were more this week, so the counts are at least these", "", "i"));
            return rows;
        }

        // ---------- background jobs right now
        static readonly string[][] Jobs = {
            new[] { "MsMpEng", "Microsoft Defender scanning" }, new[] { "SearchIndexer", "Windows Search indexing your files" }, new[] { "SearchProtocolHost", "Windows Search reading files" },
            new[] { "TiWorker", "Windows Update installing" }, new[] { "TrustedInstaller", "Windows Update installing" }, new[] { "MoUsoCoreWorker", "Windows Update checking / downloading" },
            new[] { "OneDrive", "OneDrive syncing" }, new[] { "OfficeClickToRun", "Office updating" }, new[] { "CompatTelRunner", "Windows compatibility check" },
            new[] { "MicrosoftEdgeUpdate", "Edge updating" }, new[] { "dllhost", "" }, new[] { "WmiPrvSE", "Windows management queries (often another program asking)" } };
        public static List<string[]> Background()
        {
            var rows = new List<string[]>(); var first = new Dictionary<int, Tuple<string, string, TimeSpan, ulong>>();
            foreach (var j in Jobs.Where(x => x[1] != ""))
                foreach (var p in Process.GetProcessesByName(j[0]))
                    using (p) try { var io = ProcIo.Of(p.Id); first[p.Id] = Tuple.Create(j[0], j[1], p.TotalProcessorTime, io == null ? 0UL : io[0] + io[1]); } catch { }
            int dosvc = 0; try { var s = Svc.List().FirstOrDefault(x => x.Name == "DoSvc" && x.Pid > 0); if (s != null) dosvc = s.Pid; } catch { }
            Thread.Sleep(1500);
            foreach (var kv in first)
            {
                try
                {
                    using (var p = Process.GetProcessById(kv.Key))
                    {
                        double cpu = (p.TotalProcessorTime - kv.Value.Item3).TotalSeconds / 1.5 / Environment.ProcessorCount * 100;
                        if (!string.Equals(p.ProcessName, kv.Value.Item1, StringComparison.OrdinalIgnoreCase)) continue;   /* 20 Dec: the number went to another program in those 1.5 s */
                        var io = ProcIo.Of(kv.Key); ulong now = io == null ? 0UL : io[0] + io[1]; double mbs = io == null || now < kv.Value.Item4 ? 0 : (now - kv.Value.Item4) / 1.5 / 1048576.0;   /* never below zero (an unsigned wrap read as trillions of MB/s) */
                        if (cpu < 2 && mbs < 1) continue;
                        rows.Add(R(cpu > 25 || mbs > 30 ? 1 : 0, kv.Value.Item2, cpu.ToString("0", CultureInfo.CurrentCulture) + "% processor · " + mbs.ToString("0.0", CultureInfo.CurrentCulture) + " MB/s disk", "It finishes on its own. If it's every day at a bad time, the schedule can usually be changed in its settings.", "w"));
                    }
                }
                catch { }
            }
            if (dosvc > 0) rows.Add(R(3, "Delivery Optimization", "running (Windows Update's downloader, pid " + dosvc + ")", "It can share updates with other PCs on your network; Settings > Windows Update > Advanced > Delivery Optimization limits its bandwidth.", "w"));
            if (rows.Count == 0) rows.Add(R(0, "Background jobs", "none busy right now", "", "w"));
            return rows;
        }

        // Windows' install date is the last install OR update: "updated" when the app was seen here before that day, else both words
        internal static string InstallWord(DateTime day, DateTime firstSeen) { return firstSeen != DateTime.MinValue && firstSeen.Date < day.Date ? "Updated" : "Installed or updated"; }
        // ---------- what changed in the last 7 days
        public static List<string[]> Changes()
        {
            var rows = new List<string[]>(); var when = new Dictionary<string[], DateTime>(); var since = DateTime.Today.AddDays(-7); var notRead = new List<string>();
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                foreach (var path in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                    try
                    {
                        using (var k2 = root.OpenSubKey(path)) if (k2 != null) foreach (var s in k2.GetSubKeyNames())
                                    using (var a = k2.OpenSubKey(s))
                                    {
                                        if (a == null) continue; string d = Convert.ToString(a.GetValue("InstallDate", ""), CultureInfo.InvariantCulture), n = Convert.ToString(a.GetValue("DisplayName", ""), CultureInfo.InvariantCulture); DateTime t;
                                        if (n != "" && DateTime.TryParseExact(d, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t >= since && t <= DateTime.Today.AddDays(1) && !rows.Any(r => r[2] == n)) { var first = Storage.OwnFolder(Convert.ToString(a.GetValue("InstallLocation", ""), CultureInfo.InvariantCulture).Trim().Trim('"')) ? Watch.FirstSeen(Convert.ToString(a.GetValue("InstallLocation", ""), CultureInfo.InvariantCulture).Trim().Trim('"'), "") : DateTime.MinValue; rows.Add(R(3, InstallWord(t, first) + " " + PcKnows.Fmt(t, "ddd d MMM"), n + (InstallWord(t, first) == "Updated" ? " (here since " + first.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + " or earlier)" : ""), "", "w")); when[rows[rows.Count - 1]] = t; }
                                    }
                    }
                    catch (Exception e) { Program.Log("uninstall reg: " + e.Message); if (!notRead.Contains("the list of installed programs")) notRead.Add("the list of installed programs"); }
            string err;
            var wu = EvLog.Recent("System", "EventID=19", 24 * 7, 200, out err); bool capped = wu.Capped;   /* T99-4: room for a Patch Tuesday week, and said when even that isn't all */
            int defs = 0;   /* the antivirus list, several times a day: one line, not nineteen */
            foreach (var e in wu.Where(x => x.Text.IndexOf("Installation Successful", StringComparison.OrdinalIgnoreCase) >= 0 || x.Xml.Contains("WindowsUpdateClient")))
            { string t = EvLog.Field(e.Xml, "updateTitle"); if (t.Contains("KB2267602")) { defs++; continue; } rows.Add(R(3, "Windows Update " + PcKnows.Fmt(e.T, "ddd d MMM"), t != "" ? t : Draw.Trunc(e.Text, 120), "", "w")); when[rows[rows.Count - 1]] = e.T; }
            if (!string.IsNullOrEmpty(err)) notRead.Add("Windows' System log");
            string err2;
            var drv = EvLog.Recent("System", "EventID=20001", 24 * 7, 100, out err2); capped |= drv.Capped;
            foreach (var e in drv) { rows.Add(R(3, "Driver " + PcKnows.Fmt(e.T, "ddd d MMM"), Draw.Trunc(Regex.Replace(e.Text, @"\s+", " "), 140), "", "w")); when[rows[rows.Count - 1]] = e.T; }
            rows = rows.OrderByDescending(x => when[x]).ToList(); int changes = rows.Count;
            if (defs > 0) rows.Add(R(3, "Antivirus list", "updated " + defs + (defs == 1 ? " time" : " times"), "Windows Security refreshes it by itself; it isn't counted as a change.", "w"));
            if (!string.IsNullOrEmpty(err2) && string.IsNullOrEmpty(err)) notRead.Add("Windows' System log");
            // 17 Dec (T34-2): "nothing installed or updated" only when what's read was read
            if (changes == 0 && notRead.Count > 0) rows.Insert(0, R(3, "What changed", "nothing found - but " + string.Join(" and ", notRead) + " couldn't be read", "", "u"));
            else if (changes == 0) rows.Insert(0, R(0, "What changed", "nothing installed or updated in the last 7 days", "", "w"));
            else rows.Insert(0, R(3, "Last 7 days", (capped ? "at least " : "") + changes + (changes == 1 ? " change" : " changes") + (capped ? " (only the newest updates and drivers were read)" : "") + " - if the PC got slow on one of these days, start there", "", "i"));
            return rows;
        }

        // ---------- battery (powercfg's own report, read and deleted)
        public static List<string[]> Battery()
        {
            var rows = new List<string[]>();
            if ((System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) != 0) { rows.Add(R(3, "Battery", "this PC has no battery", "", "w")); return rows; }   /* Unknown (255) has the no-battery bit too: read as no battery */
            string f = Path.Combine(Path.GetTempPath(), "adeebometer-battery-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".xml");   /* its own name: two runs at once don't delete each other's */
            try
            {
                Job.Run(Job.Sys("powercfg.exe"), "/batteryreport /xml /output \"" + f + "\"", 20000);
                string x = File.Exists(f) ? File.ReadAllText(f) : "";
                // PC-049: each <Battery> on its own - a laptop with two batteries gets two answers, not the first one's numbers
                var blocks = Regex.Matches(x, @"<Battery>(.*?)</Battery>", RegexOptions.Singleline).Cast<Match>().Select(mb => mb.Groups[1].Value).ToList(); if (blocks.Count == 0) blocks.Add(x);
                int bi = 0;
                foreach (var bx in blocks)
                {
                    bi++; string tag = blocks.Count > 1 ? " (battery " + bi + ")" : "";
                    Func<string, double> num = n => { var mm = Regex.Match(bx, "<" + n + ">(\\d+)</" + n + ">"); double v; return mm.Success && double.TryParse(mm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
                    double des = num("DesignCapacity"), full = num("FullChargeCapacity"), cyc = num("CycleCount");
                    if (double.IsNaN(des) || double.IsNaN(full) || des <= 0) { rows.Add(R(3, "Battery" + tag, "Windows didn't report its capacity here", "", "u")); continue; }
                    double h = 100 * full / des;
                    rows.Add(R(h < Limits.BatteryRed ? 2 : h < Limits.BatteryAmber ? 1 : 0, "Battery health" + tag, h.ToString("0", CultureInfo.CurrentCulture) + "% of its design capacity (" + (full / 1000).ToString("0.#", CultureInfo.CurrentCulture) + " of " + (des / 1000).ToString("0.#", CultureInfo.CurrentCulture) + " Wh)", h < 80 ? "Worn - it lasts noticeably less than when new. Below about 60% a replacement makes sense." : "", "w"));
                    if (!double.IsNaN(cyc) && cyc > 0) rows.Add(R(3, "Charge cycles" + tag, cyc.ToString("0", CultureInfo.CurrentCulture), "", "w"));
                }
                rows.AddRange(PcInside.WearRows(PcInside.CapacityHistory(x)));   /* 1.1.7 (D6): the report's own weekly record */
            }
            catch (Exception e) { rows.Add(R(3, "Battery", "couldn't read: " + Draw.Trunc(e.Message, 60), "", "u")); }
            finally { try { File.Delete(f); } catch { } }
            return rows;
        }

        // ---------- disk: who reads / writes most over the last hour (sampled every minute by Brain), health, space
        static readonly Dictionary<string, long> lastIo = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        static readonly List<Dictionary<string, long>> ioMin = new List<Dictionary<string, long>>();   /* bytes per program per minute, last 60 */
        public static void IoTick()
        {
            var cur = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var all = ProcSnap.Take();   /* 2 Dec: the bytes each program read and wrote come in Windows' one list - no program opened */
            if (all != null) { foreach (var q in all) { if (q.Pid == 0 || q.Name == "") continue; long o; cur.TryGetValue(q.Name, out o); cur[q.Name] = o + q.ReadBytes + q.WriteBytes; } }
            else
                foreach (var p in Process.GetProcesses()) using (p) try { var io = ProcIo.Of(p.Id); if (io == null) continue; long o; cur.TryGetValue(p.ProcessName, out o); cur[p.ProcessName] = o + (long)(io[0] + io[1]); } catch { }
            var delta = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            lock (ioMin)
            {
                foreach (var kv in cur) { long o; if (lastIo.TryGetValue(kv.Key, out o) && kv.Value > o) delta[Pooled(kv.Key)] = kv.Value - o; }   /* memory hunt 13 Dec: only programs that moved bytes are kept (0 was stored for every program, 60 minutes long) */
                lastIo.Clear(); foreach (var kv in cur) lastIo[kv.Key] = kv.Value;
                ioMin.Add(delta); while (ioMin.Count > 60) ioMin.RemoveAt(0);
            }
        }
        // the program that moved the most disk data in the last minute ("" when nothing moved 5 MB)
        internal static long IoLastMinute(string name) { lock (ioMin) { if (ioMin.Count == 0) return 0; long b; return ioMin[ioMin.Count - 1].TryGetValue(name, out b) ? b : 0; } }
        internal static string TopIo() { lock (ioMin) { if (ioMin.Count == 0) return ""; var d = ioMin[ioMin.Count - 1]; return Mover(d, 5L << 20); } }
        // who moved the most: only when it is a fair part of the whole, else nobody is named
        internal static string Mover(Dictionary<string, long> d, long atLeast) { var top = d.OrderByDescending(x => x.Value).FirstOrDefault(); return top.Key != null && top.Value > atLeast && top.Value >= d.Values.Sum() * 0.3 ? top.Key : ""; }
        // the bytes each program has moved so far, and who moved the most between two looks
        internal static Dictionary<string, long> IoNow() { var all = ProcSnap.Take(); if (all == null) return null; var cur = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase); foreach (var q in all) { if (q.Pid == 0 || q.Name == "") continue; long o; cur.TryGetValue(q.Name, out o); cur[q.Name] = o + q.ReadBytes + q.WriteBytes; } return cur; }
        internal static string MoverSince(Dictionary<string, long> was, Dictionary<string, long> now) { if (was == null || now == null) return ""; var d = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase); foreach (var kv in now) { long o; if (was.TryGetValue(kv.Key, out o) && kv.Value > o) d[kv.Key] = kv.Value - o; } return Mover(d, 3L << 20); }
        public static List<string[]> Disk(Monitor m)
        {
            var rows = new List<string[]>();
            var v = Sample(); Thread.Sleep(800); v = Sample();
            double dms = v["diskms"], q = v["queue"];
            if (!double.IsNaN(dms)) rows.Add(R(q < 0.5 ? (dms > 50 ? 1 : 0) : dms > 50 ? 2 : dms > 15 ? 1 : 0, "Latency now", dms.ToString("0.0", CultureInfo.CurrentCulture) + " ms per request · queue " + (double.IsNaN(q) ? "-" : q.ToString("0", CultureInfo.CurrentCulture)), dms > 15 ? "Busy or slow - under 10 ms is normal." : "", "w"));
            List<Dictionary<string, long>> mins; lock (ioMin) mins = ioMin.ToList();
            var tot = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase); foreach (var d in mins) foreach (var kv in d) { long o; tot.TryGetValue(kv.Key, out o); tot[kv.Key] = o + kv.Value; }
            foreach (var kv in tot.OrderByDescending(x => x.Value).Take(6).Where(x => x.Value > 10L << 20))
                rows.Add(R(kv.Value > 5L << 30 ? 1 : 3, "Busy: " + kv.Key, Gb(kv.Value) + " read + written in the last " + mins.Count + " min", "", "w"));
            if (mins.Count == 0) rows.Add(R(3, "Who uses the disk", "still collecting - one sample a minute", "", "u"));
            else rows.Add(R(3, "How it's counted", "one look a minute at the programs running then - one that starts, works and closes between two looks isn't counted", "", "i"));   /* PC-065 */
            try
            {
                var scope = new System.Management.ManagementScope(@"\\.\root\Microsoft\Windows\Storage", new System.Management.ConnectionOptions { Timeout = TimeSpan.FromSeconds(8) });
                using (var s = new System.Management.ManagementObjectSearcher(scope, new System.Management.ObjectQuery("SELECT FriendlyName, MediaType, HealthStatus, Size FROM MSFT_PhysicalDisk"), new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(10), ReturnImmediately = true, Rewindable = false }))   /* a sleeping USB disk or a broken WMI can't hang it forever */
                    using (var wmiSet1 = s.Get()) foreach (System.Management.ManagementObject d in wmiSet1)
                        using (d)
                        {
                            int hs = Convert.ToInt32(d["HealthStatus"] ?? 5, CultureInfo.InvariantCulture), mt = Convert.ToInt32(d["MediaType"] ?? 0, CultureInfo.InvariantCulture);
                            rows.Add(R(hs == 0 ? 0 : hs == 1 ? 1 : hs == 2 ? 2 : 3, Convert.ToString(d["FriendlyName"], CultureInfo.InvariantCulture), (mt == 4 ? "SSD" : mt == 3 ? "hard disk" : "disk") + " · " + Math.Round(Convert.ToDouble(d["Size"] ?? 0, CultureInfo.InvariantCulture) / 1073741824.0).ToString("#,0", CultureInfo.CurrentCulture) + " GB · Windows says: " + HwSpecs.HealthWord(hs), hs == 2 ? "Back up now - Windows sees the disk failing." : hs == 1 ? "Windows has a warning about this disk. It isn't failing yet, but make sure you have a backup." : "", "w"));
                        }
            }
            catch (Exception e) { bool denied = e is UnauthorizedAccessException || (e is System.Management.ManagementException && ((System.Management.ManagementException)e).ErrorCode == System.Management.ManagementStatus.AccessDenied);   /* PC-066 */
                rows.Add(R(3, "Disk health", denied ? "Windows keeps this to admins here" : "Windows' storage service didn't answer (" + Draw.Trunc(e.Message, 40) + ") - try again in a minute", "", "u")); }
            rows.AddRange(SpaceRows()); return rows;
        }
        // 22 Dec: free space, read now - a kept drive check gets these in place of its own ("0.9 GB free" was said two minutes after the file was gone)
        internal static List<string[]> SpaceRows()
        {
            var rows = new List<string[]>(); string sys = ""; try { sys = Path.GetPathRoot(Environment.SystemDirectory) ?? ""; } catch (ArgumentException) { }
            foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady && !Storage.CloudDrive(x)))
            {
                double free = d.AvailableFreeSpace, size = d.TotalSize; if (size <= 0) continue; string trend = SpaceTrend(d.Name);
                bool win = string.Equals(d.Name.TrimEnd('\\'), sys.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); int lv = Limits.Drive(free, size);
                /* review: only the Windows drive slows Windows down - another drive's space is information */
                if (!win && OtherFull(d)) { rows.Add(R(1, "Space on " + d.Name.TrimEnd('\\'), (free / 1073741824).ToString("0.00", CultureInfo.CurrentCulture) + " GB free of " + Gb(size) + trend, "Almost no room: saving to this drive may fail.", "w")); continue; }
                rows.Add(R(win ? lv : 3, "Space on " + d.Name.TrimEnd('\\'), Gb(free) + " free of " + Gb(size) + trend, win && lv > 0 ? "Windows slows down and can't update when the system disk is nearly full. 'Where did my space go?' shows the usual suspects." : !win && lv > 0 ? "Not the Windows drive - only matters for what you save there." : "", "w"));
            }
            return rows;
        }
        // how a drive's space counts in History: the Windows drive by the shared limits, another one only when next to nothing is left on it
        internal static int SpaceLv(DriveInfo d)
        {
            bool win = string.Equals(d.Name.TrimEnd('\\'), (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            return SpaceLv(Limits.Drive(d.AvailableFreeSpace, d.TotalSize), win, !win && OtherFull(d));
        }
        internal static int SpaceLv(int drive, bool win, bool otherGone) { return win ? drive : otherGone ? 1 : 0; }
        // another drive with next to nothing left (a maker's recovery partition is full by design)
        internal static bool OtherFull(DriveInfo d)
        {
            try { return d.DriveType == DriveType.Fixed && d.IsReady && !string.Equals(d.Name.TrimEnd('\\'), (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && Situation.RoomGone(d.AvailableFreeSpace / 1073741824.0, d.TotalSize / 1073741824.0) && !Monitor.MakersOwn(d.VolumeLabel) && !Storage.CloudDrive(d); }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }
        // one line a day per drive in space.txt (30 days)
        public static void SpaceTick()
        {
            try
            {
                string day = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var rows = Store.Read("space.txt").Where(r => r.Length >= 3 && string.CompareOrdinal(r[0], ClockGuard.Cut(DateTime.Today.AddDays(-30)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) >= 0 && r[0] != day).ToList();
                foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady && !Storage.CloudDrive(x))) rows.Add(new[] { day, d.Name, Store.S(d.AvailableFreeSpace / 1073741824.0), VolId(d.Name) });   /* PC-068: which volume, not only its letter */
                Store.Write("space.txt", rows);
            }
            catch (Exception e) { Program.Log("space: " + e.Message); }
        }
        static string SpaceTrend(string drive)
        {
            string id = VolId(drive), from = DateTime.Today.AddDays(-7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var r = Store.Read("space.txt").Where(x => x.Length >= 4 && x[1] == drive && x[3] == id && id != "" && string.CompareOrdinal(x[0], from) >= 0).OrderBy(x => x[0]).ToList();
            var week = r.FirstOrDefault();
            if (week == null || r.Count < 2 || week[0] == r.Last()[0]) return "";   /* PC-067: two different days inside the week, or no trend */
            double d = Store.D(r.Last()[2]) - Store.D(week[2]);
            return Math.Abs(d) < 1 ? " · steady this week" : d < 0 ? " · lost " + (-d).ToString("0", CultureInfo.CurrentCulture) + " GB since " + week[0].Substring(5) : " · gained " + d.ToString("0", CultureInfo.CurrentCulture) + " GB since " + week[0].Substring(5);
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool GetVolumeInformationW(string root, IntPtr name, int nameLen, out uint serial, out uint maxLen, out uint flags, IntPtr fs, int fsLen);
        static string VolId(string root) { uint sn, ml, fl; try { return GetVolumeInformationW(root, IntPtr.Zero, 0, out sn, out ml, out fl, IntPtr.Zero, 0) ? sn.ToString("X8", CultureInfo.InvariantCulture) : ""; } catch (EntryPointNotFoundException) { return ""; } }
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        // PC-069: where Windows really keeps Downloads (it can be moved), not just the usual place
        static string DownloadsDir(string profile) { IntPtr p; try { if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out p) == 0) { try { var s = Marshal.PtrToStringUni(p); if (!string.IsNullOrEmpty(s)) return s; } finally { Marshal.FreeCoTaskMem(p); } } } catch (EntryPointNotFoundException) { } return Path.Combine(profile, "Downloads"); }
        // where did my space go - the usual suspects, sized with a time limit (nothing is deleted)
        // the places it measures: name, folder, what to do. Also what a "folder:<name>" link opens (Adeeb, 29 Nov: one click to the
        // folder) - a link names the place, never carries the path, so a shared or exported result holds no user name
        static string[][] Places()
        {
            string up = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), la = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ra = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return new[] {
                new[] { "Downloads", DownloadsDir(up), "Old installers and files you downloaded - safe to sort and delete what you don't need." },
                new[] { "Temp files", Path.GetTempPath(), "Safe to clean: Settings > System > Storage > Temporary files." },
                new[] { "Teams cache (classic)", Path.Combine(ra, "Microsoft", "Teams"), "Rebuilt by Teams; clearing it fixes many Teams glitches (quit Teams first)." },
                new[] { "Teams cache (new)", Path.Combine(la, "Packages"), "" },
                new[] { "Edge cache", Path.Combine(la, "Microsoft", "Edge", "User Data"), "Edge > Settings > Privacy > Clear browsing data." },
                new[] { "Chrome cache", Path.Combine(la, "Google", "Chrome", "User Data"), "Chrome > Settings > Privacy > Clear browsing data." },
                new[] { "OneDrive (copies on this PC)", Environment.GetEnvironmentVariable("OneDrive") ?? "", "Right-click the OneDrive folder > Free up space - files stay in the cloud." },
                new[] { "Windows Update leftovers", Path.Combine(win, "SoftwareDistribution", "Download"), "Settings > System > Storage > Temporary files > Windows Update Cleanup." },
                new[] { "Previous Windows", Path.Combine(Path.GetPathRoot(win) ?? "C:\\", "Windows.old"), "The old Windows from the last big upgrade - Storage > Temporary files removes it." } };
        }
        // the folder a "folder:<name>" link opens - only these places, and only if it's there (new Teams: its own package folder)
        public static string PlacePath(string name)
        {
            var pl = Places().FirstOrDefault(p => p[0] == name); if (pl == null || pl[1] == "" || !Directory.Exists(pl[1])) return null;
            if (name == "Teams cache (new)") { try { var t = Directory.GetDirectories(pl[1], "MSTeams_*").FirstOrDefault(); if (t != null) return t; } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            return pl[1];
        }
        public static List<string[]> Space(Action<string> progress)
        {
            var found = new List<Tuple<long, string[]>>(); var deadline = DateTime.UtcNow.AddSeconds(20);
            var places = Places();
            var skipped = new List<string>(); bool anyCut = false;   /* PC-070: places not (fully) measured are said, not taken as small */
            foreach (var pl in places)
            {
                if (pl[1] == "" || !Directory.Exists(pl[1])) continue;
                if (DateTime.UtcNow > deadline) { skipped.Add(pl[0]); continue; }
                progress(string.Format(L.T("Measuring {0}..."), pl[0]));
                bool cut, unread; long b = Size(pl[1], deadline, pl[0].StartsWith("Teams cache (new)", StringComparison.Ordinal) ? "MSTeams_" : null, out cut, out unread);
                if (cut) anyCut = true;
                if (b < 50L << 20) { if (cut || unread) skipped.Add(pl[0]); continue; }
                found.Add(Tuple.Create(b, R(b > 10L << 30 ? 1 : 3, pl[0], Gb(b) + (cut ? "+ (stopped counting - time limit)" : unread ? "+ (some folders couldn't be read)" : ""), (pl[2] + " This check deletes nothing.").Trim(), "w").Concat(new[] { "fix:folder:" + pl[0] }).ToArray()));   /* Open: the folder itself */
            }
            var rows = found.OrderByDescending(x => x.Item1).Select(x => x.Item2).ToList();
            if (skipped.Count > 0) rows.Add(R(3, "Not fully measured", string.Join(", ", skipped) + " - the 20-second limit ran out, or a folder couldn't be read", "", "u"));
            if (found.Count == 0) rows.Insert(0, skipped.Count > 0 || anyCut ? R(3, "Space", "none of those measured is big, but not everything was measured", "", "u") : R(0, "Space", "none of the usual suspects is big", "", "w"));
            return rows;
        }
        static long Size(string dir, DateTime deadline, string onlySub, out bool cut, out bool unread)
        {
            long t = 0; cut = false; unread = false;   /* T149-2: unread = a folder couldn't be listed - the size is a floor */ var stack = new List<string> { dir };   /* a plain list used as a stack */
            while (stack.Count > 0)
            {
                if (DateTime.UtcNow > deadline) { cut = true; break; }
                string d = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1);
                try
                {
                    var di = new DirectoryInfo(d);
                    /* 20 Dec: a link (junction, symlink) isn't followed, but a cloud folder (OneDrive Files On-Demand marks its folders as
                       reparse points too, with cloud flags) is walked - listing never downloads anything */
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0 && d != dir && ((int)di.Attributes & (0x400000 | 0x40000 | 0x80000 | 0x100000)) == 0) continue;
                    foreach (var f in di.EnumerateFiles()) try { if (((int)f.Attributes & (0x400000 | 0x40000 | 0x1000)) == 0) t += f.Length; } catch { }   /* not on this PC: cloud-only (RECALL_ON_DATA_ACCESS, RECALL_ON_OPEN) or Offline */
                    foreach (var s in di.EnumerateDirectories()) if (onlySub == null || d != dir || s.Name.StartsWith(onlySub, StringComparison.OrdinalIgnoreCase)) stack.Add(s.FullName);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; unread = true; }
            }
            return t;
        }
    }
}
