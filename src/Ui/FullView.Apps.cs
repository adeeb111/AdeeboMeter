// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My PC › My apps (14 Dec 2026, Adeeb's design): every installed app with what it takes on the disk - its install folder
// (counted exactly), its data, cache and logs in AppData (matched by name: "about") - and, for the one you open, who signed
// it, whether it is running (memory, CPU), whether it starts with Windows and how often it crashed in the last 30 days.
// The sizes come from My storage's kept walk of Windows' drive: this page never walks the disk itself. Running apps are
// looked at every 3 s, and only while this page is open; the signature, start-up and crash look happen once, for the app
// you open. Nothing is changed: buttons open the folder, Connections or Windows' own Apps settings.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        Panel appsPage; DB appsCanvas; TextBox appsFind; RoundBox appsFindBox;
        List<Storage.App> appsList; Storage.Scan appsScan; bool myAppsLoading;
        List<string> appsDrives = new List<string>();   /* 14 Dec: the drives whose checks gave the sizes (C: and D:...) */
        Dictionary<string, DriveCheck.History> appsHist = new Dictionary<string, DriveCheck.History>(StringComparer.OrdinalIgnoreCase); string appsSort = "total", appsOpen = ""; bool appsAll;
        readonly Dictionary<string, double[]> appsRun = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);   /* AppKey -> { memory bytes, CPU % } */
        volatile bool appsSampling; DateTime appsAskedAt = DateTime.MinValue, appsRunAt = DateTime.MinValue;   /* Clock.Mono: the last look asked for, the last good one */
        readonly AppsWatch appsWatch = new AppsWatch(); AppsOwners appsOwn; List<Storage.App> appsOwnFor;   /* the sampler's own (one look at a time) */
        int appsRunVer;   /* appsRunVer: goes up when an app starts or ends */
        readonly Dictionary<string, AppFacts> appsFacts = new Dictionary<string, AppFacts>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> appsLooking = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   /* a look at these is on its way */
        Dictionary<string, Bitmap> appsIcons;   /* AppKey -> its own icon, read off the window's thread; let go when the page closes */
        readonly HashSet<string> appsIconAsked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // the rows in order, kept until the list, the filter, the sort or what it sorts by changes (QA-091)
        List<Storage.App> appsRows; List<string> appsRowKeys = new List<string>(); object[] appsRowsFor;
        // what the last paint showed of the live numbers: a new sample repaints only what differs from it (QA-080, QA-082)
        HashSet<string> appsDrawnRun = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int appsDrawnVer = -1; string appsDrawnLine, appsDrawnGpu = "", appsPassDrawn = ""; RectangleF appsLineAt;
        // 19 Dec PC review: appsFacts, appsRun and appsIcons are keyed by AppKey (name, publisher, folder) like the open row -
        // a per-user and a machine-wide install of one app no longer share their signer, crashes, memory or icon
        sealed class AppFacts { public DateTime At; public string Signer = "", Exe = "", CrashWho = ""; public bool Startup; public int Crashes = -1, Hangs; public bool CrashCapped, CrashErr; }
        internal sealed class AppsCrashLog { public readonly List<string[]> Ev = new List<string[]>(); public bool Capped; public string Err = ""; }   /* Ev: { program's file name, its full path or "" } */
        const int AppsCrashMax = 600;

        Panel BuildAppsPage()
        {
            appsPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            appsCanvas = new DB { Name = "appsCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            appsCanvas.Paint += delegate(object s, PaintEventArgs e)
            {
                Prep(e.Graphics); var sp = appsCanvas.AutoScrollPosition; e.Graphics.TranslateTransform(sp.X, sp.Y); Begin(appsCanvas);
                float x = 24 * S, y = 18 * S, w = appsCanvas.ClientSize.Width - 48 * S;
                y = Kit.Header(e.Graphics, x, y, w, "app", "My apps", "What each app takes on the disk, and what it's doing. Nothing is changed for you.", "home") + 10 * S;
                y = KeptLine(e.Graphics, appsCanvas, x, y, w, appsAt, appsReading, delegate { AppsOpen(true); });   /* 1.1.9: read by the soft run - when, and Check again */
                y = AppsSummary(e.Graphics, x, y, w);   /* 21 Dec (My Apps): installed, on disk, not seen running in 90 days, worth a look */
                y = PaintApps(e.Graphics, x, y, w, sp); Need(appsCanvas, y + 16 * S);
            };
            Wire(appsCanvas); appsPage.Controls.Add(appsCanvas);
            return appsPage;
        }

        static string SystemDrive() { return System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? ""; }

        // ---------- opening the page (1.1.9, 21 Dec): the soft run's kept list (PageKeep, "page:apps") at once - the installed
        // apps with their sizes from My storage's kept walks, what starts with Windows and who signed it. Read again only on
        // Check again, or when nothing is kept (22 Dec: an old one is shown with its age; the soft run reads it again)
        DateTime appsAt = DateTime.MinValue; volatile bool appsReading;   /* when the list shown was read; a new read going */
        internal static string SystemDriveOf() { return SystemDrive(); }
        void AppsShown() { AppsOpen(false); AppsSample(); }
        internal void AppsOpen(bool refresh)
        {
            if (myAppsLoading) return;
            var peek = ToolMemory.Latest(PageKeep.Prefix + "apps", ToolMemory.View);   /* the soft run may have read since */
            if (!refresh && appsList != null && (peek == null || peek.At <= appsAt) && PageKeep.Plan(appsAt, false) == 0) return;
            myAppsLoading = true; string drive = SystemDrive(); var known = storageScan != null && storageScan.Drive == drive ? storageScan : null; DateTime shownAt = appsAt;
            if (refresh) { appsReading = true; PageKeep.Asked("apps"); sharedCrashOld = true; appsUseAgain = true; }
            ThreadPool.QueueUserWorkItem(delegate
            {
                Action last = null;   /* QA-083: the last list and "done" land together - one repaint */
                try
                {
                    PageKeep.Apps k = null; int plan = 2;
                    if (!refresh) { var r = PageKeep.Kept("apps"); k = PageKeep.Unrow<PageKeep.Apps>(r); if (k != null) { k.At = r.At; plan = PageKeep.Plan(r, false); } }
                    if (plan != 0 && !refresh) { appsReading = true; PageKeep.Asked("apps"); }
                    if (k == null && !PageKeep.Testing) try { BeginInvoke((Action)(() => { if (tab == "startup" && stItems == null) StartupLoad(); })); } catch (InvalidOperationException) { }   /* 22 Dec: nothing kept - the start-up list alone takes a moment, every app and its size takes much longer */
                    if (k != null && k.At > shownAt)
                    {
                        last = AppsReady(k);
                        if (plan != 0) { var first = last; last = null; try { BeginInvoke(first); } catch (InvalidOperationException) { } }   /* the kept one stays up while it is read again */
                    }
                    if (refresh || plan != 0)
                    {
                        var f = PageKeep.Testing ? null : PageKeep.ReadApps(known);
                        if (f != null) { PageKeep.Keep("apps", f); last = AppsReady(f); }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps: " + e.Message); }
                finally { appsReading = false; }
                try { BeginInvoke((Action)(() => { myAppsLoading = false; if (last != null) last(); if (tab == "apps") appsCanvas.Invalidate(); if (tab == "startup") startupCanvas.Invalidate(); })); }
                catch (InvalidOperationException) { myAppsLoading = false; }
            });
        }
        // a list read (kept or now) onto the pages - off the window's thread up to the hand-over
        Action AppsReady(PageKeep.Apps k)
        {
            var hist = new Dictionary<string, DriveCheck.History>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in k.Drives) try { hist[d] = DriveCheck.HistoryOf(d); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var sig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var x in k.Signers) if (x.Length > 1) sig[x[0]] = x[1];
            return () => AppsUse(k, hist, sig);
        }
        internal void AppsUse(PageKeep.Apps k, Dictionary<string, DriveCheck.History> hist, Dictionary<string, string> sig)
        {
            if (IsDisposed || k.List == null) return;
            var was = appsList == null || appsOpen == "" ? null : appsList.FirstOrDefault(a => AppKey(a) == appsOpen);
            appsList = k.List; AppsUseLoad(k.List); appsAskedAt = DateTime.MinValue; appsAt = k.At; appsScan = k.ScanAt > DateTime.MinValue ? new Storage.Scan { Drive = k.ScanDrive, At = k.ScanAt } : null; appsDrives = k.Drives; appsHist = hist;
            if (k.Start != null) { stItems = k.Start; stSigner = sig; stAt = k.At; }
            if (tab == "sumapps" && appsSum == null) appsSum = AppsSayOf(k.List, k.Start, appsUse, appsSince, DateTime.Now);   /* nothing is kept (recording off): from the list just read */
            // what was kept for apps no longer listed goes (QA-084); an upgraded app has a new key - its open row stays open
            var keys = new HashSet<string>(k.List.Select(AppKey), StringComparer.OrdinalIgnoreCase);
            foreach (var gone in appsFacts.Keys.Where(z => !keys.Contains(z)).ToList()) appsFacts.Remove(gone);
            if (appsIcons != null) foreach (var gone in appsIcons.Keys.Where(z => !keys.Contains(z)).ToList()) { appsIcons[gone].Dispose(); appsIcons.Remove(gone); }
            appsIconAsked.IntersectWith(keys);
            if (was != null) { var now = k.List.FirstOrDefault(a => AppKey(a) == appsOpen) ?? k.List.FirstOrDefault(a => a.Name == was.Name && a.Publisher == was.Publisher && a.Install == was.Install); appsOpen = now == null ? "" : AppKey(now); if (now != null && tab == "apps") AppsLookAt(now); }
            if (tab == "apps") appsCanvas.Invalidate();
            if (tab == "startup") startupCanvas.Invalidate(); if (tab == "passport") passportCanvas.Invalidate();
        }
        void AppsHidden()
        {
            if (appsFindBox != null) appsFindBox.Visible = false;
            appsIconAsked.Clear(); var ic = appsIcons; appsIcons = null; if (ic != null) foreach (var b in ic.Values) if (b != null) b.Dispose();   /* light: the pictures go with the page */
        }
        // each app's own icon (the file its uninstall entry names): asked for by the paint, for the rows on (or near) the screen,
        // once per visit each - so a new app, a filtered one or a return to the page gets its picture (QA-087, QA-088, QA-090)
        void AppsLoadIcons(List<Storage.App> rows)
        {
            if (PageKeep.Testing) return;
            var want = rows.Where(a => a.IconFile != "" && appsIconAsked.Add(AppKey(a))).Select(a => new KeyValuePair<string, string>(AppKey(a), a.IconFile)).ToList();   /* asked once: one bitmap per key (QA-089) */
            if (want.Count == 0) return;
            if (appsIcons == null) appsIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase); var mine = appsIcons;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var got = new List<KeyValuePair<string, Bitmap>>();
                foreach (var kv in want)
                {
                    try { if (!System.IO.File.Exists(kv.Value)) continue; using (var ico = Icon.ExtractAssociatedIcon(kv.Value)) if (ico != null) got.Add(new KeyValuePair<string, Bitmap>(kv.Key, ico.ToBitmap())); }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* no icon: the row shows its first letter */
                }
                if (got.Count == 0) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        foreach (var kv in got)
                        {
                            if (IsDisposed || appsIcons != mine || !appsIconAsked.Contains(kv.Key)) { kv.Value.Dispose(); continue; }   /* the page closed, or the app went */
                            Bitmap old; if (mine.TryGetValue(kv.Key, out old)) old.Dispose(); mine[kv.Key] = kv.Value;
                        }
                        if (!IsDisposed && tab == "apps" && appsIcons == mine) appsCanvas.Invalidate();
                    }));
                }
                catch (InvalidOperationException) { foreach (var kv in got) kv.Value.Dispose(); }
            });
        }
        // every tick (OnTimer2, twice a second): the running apps every 3 s by the clock, while the page is open (QA-073: it counted ticks)
        void AppsTick()
        {
            if ((tab != "apps" && tab != "passport") || appsCanvas == null || !AppsDue(appsAskedAt, Clock.Mono)) return;
            if (tab == "apps" && appsSort == "gpu") GpuNow.Touch();
            AppsSample();
        }
        internal static bool AppsDue(DateTime last, DateTime now) { return last == DateTime.MinValue || (now - last).TotalSeconds >= 2.9; }

        // which app a program belongs to: the app that names this very program first, then the app of the nearest folder above it.
        // Two apps on one folder: the one whose own program is in it, then by key - the same one every time (QA-075, QA-076)
        internal sealed class AppsOwners
        {
            readonly Dictionary<string, string> exe = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), dir = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public AppsOwners(IEnumerable<Storage.App> list)
            {
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
                foreach (var a in list.OrderBy(a => In(a.Exe, a.Install) ? 0 : 1).ThenBy(AppKey, StringComparer.OrdinalIgnoreCase))
                {
                    string k = AppKey(a);
                    if (a.Exe != "" && !In(a.Exe, win) && !exe.ContainsKey(a.Exe)) exe[a.Exe] = k;   /* an entry that borrows a Windows program for its picture (msiexec.exe) doesn't own it */
                    if (a.Install != "" && Storage.OwnFolder(a.Install)) { string d = a.Install.TrimEnd('\\'); if (!dir.ContainsKey(d)) dir[d] = k; }
                }
            }
            static bool In(string path, string folder) { return folder != "" && path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
            public string Of(string path)   /* null: no installed app's */
            {
                string k; if (string.IsNullOrEmpty(path)) return null; if (exe.TryGetValue(path, out k)) return k;
                for (int i = path.LastIndexOf('\\'); i > 2; i = path.LastIndexOf('\\', i - 1)) if (dir.TryGetValue(path.Substring(0, i), out k)) return k;
                return null;
            }
        }
        // the running programs from one look to the next, each known by its pid and start time - a new program on an old pid starts
        // afresh (QA-077). Its path is asked for once (QA-074); its CPU counts from the look before, and only when that was seconds ago (QA-078)
        internal sealed class AppsWatch
        {
            sealed class Seen { public long Born; public string Path = "", App; public TimeSpan Cpu; public int Tries; }
            Dictionary<int, Seen> seen = new Dictionary<int, Seen>(); AppsOwners own; DateTime at = DateTime.MinValue;
            public const int GapSec = 10;
            // AppKey -> { memory bytes, CPU % (NaN: not known yet) }; null when there was no list to read - what is known stays (QA-079)
            public Dictionary<string, double[]> Look(List<ProcSnap.P> ps, AppsOwners o, DateTime now, Func<int, string> pathOf, int cores)
            {
                if (ps == null || ps.Count == 0) return null;
                double secs = at == DateTime.MinValue ? 0 : (now - at).TotalSeconds; if (secs > GapSec) secs = 0;
                var next = new Dictionary<int, Seen>(ps.Count); var run = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in ps)
                {
                    if (p.Pid <= 4) continue;
                    Seen s; bool same = seen.TryGetValue(p.Pid, out s) && s.Born == p.Born && p.Born != 0;   /* no start time: can't be told from its forerunner */
                    if (!same) s = new Seen { Born = p.Born };
                    if (s.Path == "" && s.Tries < 3)
                    {
                        s.Tries++; string path = pathOf(p.Pid) ?? "";
                        if (s.Tries == 1 && path != "" && p.Name != "" && !ProcSnap.ShortName(path).Equals(p.Name, StringComparison.OrdinalIgnoreCase)) path = "";   /* perhaps the pid moved on while we asked: asked again next time (a renamed running program is then taken as it is) */
                        s.Path = path; s.App = o.Of(path);
                    }
                    else if (own != o) s.App = o.Of(s.Path);
                    double cpu = same && secs > 0 ? Math.Max(0, (p.Cpu - s.Cpu).TotalSeconds) / secs / Math.Max(1, cores) * 100 : double.NaN;
                    s.Cpu = p.Cpu; next[p.Pid] = s; if (s.App == null) continue;
                    double[] r; if (!run.TryGetValue(s.App, out r)) run[s.App] = r = new[] { 0, double.NaN };
                    r[0] += p.Mem; if (!double.IsNaN(cpu)) r[1] = (double.IsNaN(r[1]) ? 0 : r[1]) + cpu;
                }
                seen = next; own = o; at = now; return run;
            }
        }
        // the running programs: Windows' one list; its slower way where there is none; null when neither answers
        static List<ProcSnap.P> AppsProcs()
        {
            var l = ProcSnap.Take(); if (l != null) return l;
            Process[] ps; try { ps = Process.GetProcesses(); } catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
            l = new List<ProcSnap.P>();
            foreach (var p in ps)
            {
                try
                {
                    var q = new ProcSnap.P { Pid = p.Id, Name = p.ProcessName, WorkingSet = p.WorkingSet64 };
                    try { long b = p.StartTime.ToFileTimeUtc(); q.Cpu = p.TotalProcessorTime; q.Born = b; } catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* another account's: memory only */
                    l.Add(q);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* gone mid-look */
                finally { p.Dispose(); }
            }
            return l;
        }
        void AppsSample()
        {
            var list = appsList; if (list == null || appsSampling) return;
            appsSampling = true; appsAskedAt = Clock.Mono;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, double[]> run = null;
                try
                {
                    if (appsOwnFor != list) { appsOwn = new AppsOwners(list); appsOwnFor = list; }
                    var ps = AppsProcs(); run = appsWatch.Look(ps, appsOwn, Clock.Mono, Native.ExePath, Environment.ProcessorCount);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps running: " + e.Message); }
                try { BeginInvoke((Action)(() => { appsSampling = false; AppsLand(run); })); }
                catch (InvalidOperationException) { appsSampling = false; }
            });
        }
        // a look landed: the page is redrawn only where it now says something else than what is painted
        void AppsLand(Dictionary<string, double[]> run)
        {
            if (IsDisposed) return;
            if (run != null) appsRunAt = Clock.Mono;
            else if (appsRun.Count == 0 || (Clock.Mono - appsRunAt).TotalSeconds <= 30) return;   /* a failed look: the last good one stands for half a minute, then nothing is said to be running */
            else run = new Dictionary<string, double[]>();
            if (run.Count != appsRun.Count || run.Keys.Any(k => !appsRun.ContainsKey(k))) appsRunVer++;
            appsRun.Clear(); foreach (var kv in run) appsRun[kv.Key] = kv.Value;
            if (tab == "passport")
            {   /* QA-081: its CPU and memory, and its tiles' "running now" */
                double[] r; string now = appsRunVer.ToString(CultureInfo.InvariantCulture); if (passApp != null && appsRun.TryGetValue(AppKey(passApp), out r)) now += "|" + Storage.Size((long)r[0]) + "|" + r[1].ToString("0", CultureInfo.InvariantCulture);
                if (now != appsPassDrawn) { appsPassDrawn = now; passportCanvas.Invalidate(); }
                return;
            }
            if (tab != "apps") return;
            if (appsRows == null) { appsCanvas.Invalidate(); return; }
            var use = appsUse; DateTime wk = DateTime.Now.AddDays(-7);
            Func<string, bool> counted = k => { AppUse u; return use != null && (!use.TryGetValue(k, out u) || u.Last < wk); };   /* only running puts it in "seen this week" */
            if (AppsMoved(appsDrawnRun, appsRun.Keys, appsSort, appsRowKeys, AppsMax(appsRows.Count), counted) || (appsSort == "gpu" && AppsGpuSig() != appsDrawnGpu)) { appsCanvas.Invalidate(); return; }
            double[] open; if (appsDrawnLine != null && appsRun.TryGetValue(appsOpen, out open) && AppsRunText(open) != appsDrawnLine)
            { var sp = appsCanvas.AutoScrollPosition; var at = Rectangle.Ceiling(appsLineAt); at.Offset(sp.X, sp.Y); at.Inflate(2, 2); appsCanvas.Invalidate(at); }   /* the open app's own line only */
        }
        // did an app start or end that the page shows: a drawn row, any matching row when they stand by last use, or one of the counts on top
        internal static bool AppsMoved(ICollection<string> was, ICollection<string> now, string sort, List<string> rows, int max, Func<string, bool> counted)
        {
            var d = new HashSet<string>(was, StringComparer.OrdinalIgnoreCase); d.SymmetricExceptWith(now); if (d.Count == 0) return false;
            if (d.Any(counted)) return true;
            int n = sort == "used" ? rows.Count : Math.Min(max, rows.Count); for (int i = 0; i < n; i++) if (d.Contains(rows[i])) return true;
            return false;
        }
        int AppsMax(int rows) { return appsAll ? rows : Math.Min(30, rows); }
        static string AppsRunText(double[] run) { return string.Format(L.T("running: {0} memory"), L.Iso(Storage.Size((long)run[0]))) + (double.IsNaN(run[1]) ? "" : ", " + string.Format(L.T("{0}% CPU"), run[1].ToString(run[1] < 10 ? "0.0" : "0", CultureInfo.CurrentCulture))); }

        // graphics memory held now, per app: every program of the app added up (QA-093), once per reading of the card. A reading over
        // 20 s old isn't "now" (QA-094)
        Dictionary<string, double> appsGpu = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); object[] appsGpuFor;
        internal static bool AppsGpuFresh(DateTime at, DateTime now) { double s = (now - at).TotalSeconds; return s > -300 && s <= 20; }
        internal static double AppsGpuSum(IEnumerable<GpuNow.App> all, Func<string, bool> mine) { return all.Where(z => !double.IsNaN(z.DedMb) && mine(z.Name)).Sum(z => z.DedMb); }
        Dictionary<string, double> AppsGpuNow()
        {
            var gs = GpuNow.Last; if (gs != null && !AppsGpuFresh(gs.At, DateTime.Now)) gs = null;
            var want = new object[] { gs, appsList, appsUse }; if (appsGpuFor != null && want.SequenceEqual(appsGpuFor)) return appsGpu;
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (gs != null && appsList != null && appsUse != null) foreach (var a in appsList) { var aa = a; double mb = AppsGpuSum(gs.Apps, n => AppMatchesGpu(aa, n)); if (mb >= 16) d[AppKey(a)] = mb; }
            appsGpu = d; appsGpuFor = want; return d;
        }
        string AppsGpuSig() { return string.Join("|", AppsGpuNow().OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + GpuNow.Gb(kv.Value))); }
        string AppsGpuText(Storage.App a)
        {
            var st = appsUse; AppUse u; if (st == null || !st.TryGetValue(AppKey(a), out u)) return L.T("Reading...");
            double mb; if (AppsGpuNow().TryGetValue(AppKey(a), out mb)) return GpuNow.Gb(mb) + " · " + L.T("now");
            return double.IsNaN(u.Gpu) || u.Gpu <= 0 ? "—" : GpuNow.Gb(u.Gpu) + " · " + L.T("most held");
        }

        // the opened app: who signed its program ("no signature in its file" is not "unsigned": some programs, Microsoft's
        // among them, are signed in Windows' catalogue instead - seen on Visual Studio, 14 Dec), does it start with Windows, how often did it crash - once, off the window's thread
        void AppsLookAt(Storage.App a)
        {
            // looked at again after 10 minutes, or when the list was read since (Check again); the last answer stays up meanwhile
            string key = AppKey(a); AppFacts had; if (appsFacts.TryGetValue(key, out had) && had.At >= appsAt && Clock.Age(had.At).TotalMinutes < 10) return;
            if (!appsLooking.Add(key)) return; var f = new AppFacts { At = DateTime.Now }; var aa = a;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string main; var exes = AppPassport.ExesOf(aa, out main); var me = new AppPassport.P { App = aa, Main = main, Exes = exes };   /* the passport's own answers: which program is the app's, and what starts it */
                    f.Exe = main; f.Signer = main != "" ? Signed.Name(main) : "";
                    f.Startup = Startup.List().Any(it => AppPassport.StartsIt(me, it));
                    var cr = AppsReadCrashesShared();
                    if (cr != null && cr.Err != "") f.CrashErr = true;   /* 19 Dec PC review: a failed read is said, never "no crashes" */
                    else if (cr != null) { f.Crashes = AppsCountCrashes(cr, exes, aa.Install != "" && Storage.OwnFolder(aa.Install) ? aa.Install : "", main); f.Hangs = AppsCountHangs(cr, exes, aa.Install != "" && Storage.OwnFolder(aa.Install) ? aa.Install : "", main); f.CrashCapped = cr.Capped; f.CrashWho = AppsCrashWho(cr, exes, aa.Install != "" && Storage.OwnFolder(aa.Install) ? aa.Install : "", main); }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps look: " + e.Message); }
                try { BeginInvoke((Action)(() => { appsLooking.Remove(key); appsFacts[key] = f; if (tab == "apps") appsCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            });
        }
        // the crash and hang reporters' events of the last 30 days, by program (the same events PC Care reads for a week)
        // 19 Dec PC review: the read's error and its cap are kept - a failed read said "no crashes in 30 days", over 600 events
        // was a count with no "at least"
        // the one crash log - My apps, the passport and its tool: read again after 10 minutes, on Check again, or half a minute after
        // a failed read (QA-085). One read at a time: whoever asks meanwhile gets that one's answer, or waits 10 s at most (QA-086)
        static AppsCrashLog sharedCrashes; static DateTime sharedCrashesAt = DateTime.MinValue; static volatile bool sharedCrashOld; static readonly object sharedCrashK = new object();
        internal static AppsCrashLog AppsReadCrashesShared() { return AppsReadCrashesShared(AppsReadCrashes); }
        internal static AppsCrashLog AppsReadCrashesShared(Func<AppsCrashLog> read)
        {
            if (!System.Threading.Monitor.TryEnter(sharedCrashK, 10000)) return new AppsCrashLog { Err = "The crash log is still being read." };
            try
            {
                if (sharedCrashes == null || sharedCrashOld || Clock.Since(sharedCrashesAt).TotalMinutes > (sharedCrashes.Err == "" ? 10 : 0.5)) { sharedCrashOld = false; sharedCrashes = read(); sharedCrashesAt = DateTime.UtcNow; }
                return sharedCrashes;
            }
            finally { System.Threading.Monitor.Exit(sharedCrashK); }
        }
        internal static void AppsCrashesOld() { sharedCrashOld = true; }
        static AppsCrashLog AppsReadCrashes()
        {
            string err;
            var evs = EvLog.Recent("Application", PcHealth.CrashProviders, 24 * 30, AppsCrashMax, out err);
            var log = AppsParseCrashes(evs.Select(e => e.Xml));
            log.Capped = evs.Capped || ((err ?? "") != "" && evs.Count > 0);   /* cut short by an error mid-read: what was read is a floor */
            log.Err = evs.Count == 0 ? err ?? "" : "";
            return log;
        }
        // each event's program: its file name, and its full path when the event carries one. By the fields' names (AppName, AppPath;
        // a hang's ExeFileName) - never the faulting module's, whatever the order (QA-052). An older Windows gives no names: the
        // first program named is the app, and only a path to that same file is its path
        internal static AppsCrashLog AppsParseCrashes(IEnumerable<string> xmls)
        {
            var log = new AppsCrashLog();
            foreach (var x in xmls)
            {
                string name = "", path = ""; bool nameSure = false, pathSure = false;
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(x ?? "", @"<Data(?:\s+Name=['""]([^'""]*)['""])?\s*>([^<]*)</Data>", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                {
                    string field = m.Groups[1].Value; if (field.StartsWith("Module", StringComparison.OrdinalIgnoreCase)) continue;
                    string v = System.Net.WebUtility.HtmlDecode(m.Groups[2].Value).Trim(); if (!v.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (v.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) v = @"\\" + v.Substring(8); else if (v.StartsWith(@"\\?\", StringComparison.Ordinal)) v = v.Substring(4);
                    bool full = v.Length > 3 && (v[1] == ':' && v[2] == '\\' || v.StartsWith(@"\\", StringComparison.Ordinal));   /* a network path is a path too (QA-050) */
                    string file = v.Substring(v.LastIndexOf('\\') + 1);
                    if (field.Equals("AppName", StringComparison.OrdinalIgnoreCase)) { name = file; nameSure = true; }
                    else if (name == "" && !nameSure) name = file;
                    if (!full || pathSure) continue;
                    if (field.Equals("AppPath", StringComparison.OrdinalIgnoreCase) || field.Equals("ExeFileName", StringComparison.OrdinalIgnoreCase)) { path = v; pathSure = true; if (!nameSure) name = file; }
                    else if (path == "" && file.Equals(name, StringComparison.OrdinalIgnoreCase)) path = v;
                }
                if (name != "") log.Ev.Add(new[] { name, path, System.Text.RegularExpressions.Regex.IsMatch(x, @"<EventID[^>]*>\s*1002\s*</EventID>") ? "hang" : "" });
            }
            return log;
        }
        // 19 Dec PC review: by the program's full path when the event has it - inside the app's own folder, or its own program -
        // so another app's Update.exe doesn't add to this one; by file name only when the event names no path
        internal static int AppsCountCrashes(AppsCrashLog log, HashSet<string> exes, string install, string main) { return AppsCrashesOf(log, exes, install, main).Count(e => e.Length < 3 || e[2] == ""); }
        // "stopped responding" (Windows' event 1002) is not a crash: the program may have come back
        internal static int AppsCountHangs(AppsCrashLog log, HashSet<string> exes, string install, string main) { return AppsCrashesOf(log, exes, install, main).Count(e => e.Length > 2 && e[2] == "hang"); }
        static IEnumerable<string[]> AppsCrashesOf(AppsCrashLog log, HashSet<string> exes, string install, string main)
        {
            string inDir = install != "" ? install.TrimEnd('\\') + "\\" : ""; bool byPath = inDir != "" || main != "";
            return log.Ev.Where(e => byPath && e[1] != "" ? (inDir != "" && e[1].StartsWith(inDir, StringComparison.OrdinalIgnoreCase)) || (main != "" && string.Equals(e[1], main, StringComparison.OrdinalIgnoreCase)) : exes.Contains(e[0]));
        }
        // QA-053: which program crashed, when it wasn't (only) the app's main one - a helper in its folder counts, and is named
        internal static string AppsCrashWho(AppsCrashLog log, HashSet<string> exes, string install, string main)
        {
            var by = AppsCrashesOf(log, exes, install, main).GroupBy(e => e[0], StringComparer.OrdinalIgnoreCase).OrderByDescending(z => z.Count()).ThenBy(z => z.Key, StringComparer.OrdinalIgnoreCase).Select(z => z.Key).ToList();
            string m = main.Substring(main.LastIndexOf('\\') + 1); if (by.All(z => z.Equals(m, StringComparison.OrdinalIgnoreCase))) return "";
            return string.Join(", ", by.Take(2)) + (by.Count > 2 ? ", ..." : "");
        }
        internal static string AppsCrashText(int n, bool capped)
        {
            if (capped) return n == 0 ? string.Format(L.T("no crashes among the newest {0} crash reports"), AppsCrashMax.ToString(CultureInfo.CurrentCulture))
                                      : n == 1 ? L.T("at least 1 crash in 30 days") : string.Format(L.T("at least {0} crashes in 30 days"), n.ToString(CultureInfo.CurrentCulture));
            return n == 0 ? L.T("no crashes in 30 days") : string.Format(n == 1 ? L.T("1 crash in 30 days") : L.T("{0} crashes in 30 days"), n.ToString(CultureInfo.CurrentCulture));
        }
        // 19 Dec PC review: an install folder the walk didn't count falls back to Windows' own estimate - said "about" wherever
        // it's shown (Size, the page total), not only under Install
        internal static bool AppsEstimated(Storage.App a) { return a.Measured < 0 && a.RegKb > 0; }
        internal static string AppsSizeText(long b, bool about) { string s = L.Iso(Storage.Size(b)); return about ? string.Format(L.T("about {0}"), s) : s; }
        // 19 Dec PC review (Arabic): the page reads from the right - a rectangle or a point mirrored across the column x..x+w
        internal static RectangleF AppsM(RectangleF r, float x, float w) { return L.IsRtl ? new RectangleF(2 * x + w - r.Right, r.Y, r.Width, r.Height) : r; }
        internal static PointF AppsM(PointF p, float x, float w) { return L.IsRtl ? new PointF(2 * x + w - p.X, p.Y) : p; }

        // ---------- the page
        static readonly string[][] AppsSorts = { new[] { "used", "Last used" }, new[] { "total", "Size" }, new[] { "net", "Internet use" }, new[] { "cpu", "CPU" }, new[] { "gpu", "Graphics card" }, new[] { "install", "Install" }, new[] { "cache", "Cache" }, new[] { "data", "Data" }, new[] { "name", "Name" } };   /* 21 Dec (My Apps): last used, internet use and CPU from what is kept (AppsUseLoad) */
        long AppsKey(Storage.App a, string sort)
        {
            switch (sort)
            {
                case "install": return a.Measured >= 0 ? a.Measured : a.RegKb * 1024;
                case "cache": return a.Cache; case "data": return a.Data;
                case "used": case "net": case "cpu": case "gpu": { var st = appsUse; AppUse u; if (st == null || !st.TryGetValue(AppKey(a), out u)) return -1; if (sort == "used") { var last = AppsLast(a, u); return last == DateTime.MinValue ? -1 : Math.Max(0, (long)(last - DateTime.Now.AddDays(-90)).TotalMinutes); }   /* 21 Dec PC test: minutes inside the last 90 days, so the bar is how recent (minutes since year 1 filled every bar) */ if (sort == "gpu") { double mb; return AppsGpuNow().TryGetValue(AppKey(a), out mb) ? (long)mb : double.IsNaN(u.Gpu) ? -1 : (long)u.Gpu; }   /* MB held now, or the most it held in a session - raw, for the bars (QA-092); the order puts "now" first (AppsOrder) */ return sort == "net" ? u.Net : (long)(u.Cpu * 100); }
                default: return a.Known;
            }
        }

        // the rows in order; made again only when the list, the words searched, the sort or what it sorts by changed
        List<Storage.App> AppsOrder(List<Storage.App> list, string q)
        {
            var gpu = appsSort == "gpu" ? AppsGpuNow() : null;
            var want = new object[] { list, q, appsSort, appsUse, appsSort == "used" ? appsRunVer : 0, gpu, L.Code };
            if (appsRows != null && appsRowsFor != null && want.SequenceEqual(appsRowsFor)) return appsRows;
            var hit = list.Where(a => (a.Known > 0 || a.Install != "") && (q == "" || a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || a.Publisher.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0));
            var rows = appsSort == "name" ? hit.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
                     : hit.OrderBy(a => gpu != null && gpu.ContainsKey(AppKey(a)) ? 0 : 1).ThenByDescending(a => AppsKey(a, appsSort)).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            appsRows = rows; appsRowKeys = rows.Select(AppKey).ToList(); appsRowsFor = want; return rows;
        }

        float PaintApps(Graphics g, float x, float y, float w, Point sp)
        {
            appsDrawnLine = null; if (appsDrawnVer != appsRunVer) { appsDrawnRun = new HashSet<string>(appsRun.Keys, StringComparer.OrdinalIgnoreCase); appsDrawnVer = appsRunVer; }
            if (appsSort == "gpu") { GpuNow.Touch(); appsDrawnGpu = AppsGpuSig(); }
            var list = appsList; var s = appsScan; bool rtl = L.IsRtl;   /* 19 Dec PC review: Arabic mirrors the rows, bars and chevrons too, not only the header */
            var dir = rtl ? StringFormatFlags.DirectionRightToLeft : 0;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted)) using (var blue = new SolidBrush(Theme.BlueText))
            using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | dir, Trimming = StringTrimming.EllipsisCharacter })
            using (var rf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | dir, Trimming = StringTrimming.EllipsisCharacter, Alignment = StringAlignment.Far })
            using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | dir, Trimming = StringTrimming.EllipsisCharacter })
            {
                if (list == null) { if (appsFindBox != null) appsFindBox.Visible = false; g.DrawString(L.T("Reading the list of installed apps..."), Draw.fSmall, sub, new RectangleF(x, y, w, 20 * S), nf); return y + 34 * S; }

                // ---- the summary, and where the sizes come from
                var shown = list.Where(a => a.Known > 0 || a.Install != "").ToList();
                long sum = shown.Sum(a => a.Known); bool anyEst = shown.Any(AppsEstimated);   /* 19 Dec PC review: a total with an estimate in it is "about" */
                g.DrawString(string.Format(L.T("{0} apps · {1}"), shown.Count.ToString("N0", CultureInfo.CurrentCulture), AppsSizeText(sum, anyEst)), Draw.fBodyB, ink, new RectangleF(x, y, w, 24 * S), nf);
                string from = s == null ? L.T("Install sizes are Windows' own estimates until My storage scans this drive.")
                            : string.Format(L.T("Sizes from My storage's check of {0}, {1}."), L.Iso(string.Join(", ", appsDrives.Select(d => d.TrimEnd('\\')))), s.At.Date == DateTime.Today ? L.T("today") : L.Iso(PcKnows.Day(s.At, DateTime.Now)));
                g.DrawString(from, Draw.fSmall, sub, new RectangleF(x, y + 24 * S, w, 20 * S), nf);
                if (s == null)
                {
                    string go = L.T("Scan in My storage"); float gw = g.MeasureString(go, Draw.fSmall).Width + 24 * S;
                    var gb = AppsM(new RectangleF(x + w - gw, y, gw, 28 * S), x, w); Kit.Btn(g, gb, false); g.DrawString(go, Draw.fSmall, blue, gb, cf);
                    Act(appsCanvas, gb, delegate { tab = "storage"; ShowTab(); SyncNav(); }, go);
                }
                y += 54 * S;

                // ---- sort chips and the search box
                float cx = x;
                foreach (var so in AppsSorts)
                {
                    string lb = L.T(so[1]); float cw = g.MeasureString(lb, Draw.fSmall).Width + 24 * S; if (cx > x && cx + cw > x + w) { cx = x; y += 34 * S; }   /* R119 pages: a narrow window - Name ran off the page, under the search box */ var chip = AppsM(new RectangleF(cx, y, cw, 28 * S), x, w); bool on = appsSort == so[0];
                    Theme.Fill(g, chip, 14 * S, on ? Kit.Soft("home") : Theme.Card); Theme.Stroke(g, chip, 14 * S, on ? Theme.BlueLine : Theme.Line2, 1);
                    g.DrawString(lb, Draw.fSmall, on ? ink : sub, chip, cf);
                    string id = so[0]; Act(appsCanvas, chip, delegate { appsSort = id; appsCanvas.Invalidate(); }, L.T("Sort by") + " " + lb);
                    cx += cw + 6 * S;
                }
                if (appsFind == null)
                {
                    appsFindBox = new RoundBox((int)(200 * S), Draw.fInput, "Find an app"); appsFind = appsFindBox.Box; appsFind.MaxLength = 80;   /* the same field as every other page, with a hint that can be read in dark */
                    appsFind.TextChanged += delegate { appsAll = false; if (appsCanvas.AutoScrollPosition.Y != 0) appsCanvas.AutoScrollPosition = Point.Empty; appsCanvas.Invalidate(); };   /* QA-095: the first match in sight */
                    appsFind.KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape && appsFind.Text != "") { e.SuppressKeyPress = true; e.Handled = true; appsFind.Text = ""; } };   /* Esc empties the box first */
                    appsCanvas.Controls.Add(appsFindBox);
                }
                var wantDir = rtl ? RightToLeft.Yes : RightToLeft.No; if (appsFind.RightToLeft != wantDir) appsFind.RightToLeft = wantDir;
                // the search field, 36 high beside the 28 px chips; with text in it, a clear button after it
                if (x + w - cx - 10 * S < 150 * S) { cx = x; y += 40 * S; }   /* no room beside the chips: a line of its own */
                float fw = Math.Min(260 * S, Math.Max(150 * S, x + w - cx - 10 * S));
                var field0 = new RectangleF(x + w - fw, y - 4 * S, fw, 36 * S);
                bool hasText = appsFind.Text != "";
                var tbr = AppsM(new RectangleF(field0.X, field0.Y, field0.Width - (hasText ? 30 * S : 0), field0.Height), x, w);
                var fb = new Rectangle((int)tbr.X, (int)(tbr.Y + sp.Y), (int)tbr.Width, (int)tbr.Height);
                if (appsFindBox.Bounds != fb) appsFindBox.Bounds = fb;
                if (!appsFindBox.Visible) appsFindBox.Visible = true;
                if (hasText)
                {
                    var xr = AppsM(new RectangleF(field0.Right - 22 * S, field0.Y + 8 * S, 20 * S, 20 * S), x, w);
                    using (var pen = new Pen(Theme.Muted, 1.6f * S)) { float c = 5 * S, mx = xr.X + xr.Width / 2, my = xr.Y + xr.Height / 2; g.DrawLine(pen, mx - c, my - c, mx + c, my + c); g.DrawLine(pen, mx - c, my + c, mx + c, my - c); }
                    Act(appsCanvas, xr, delegate { appsFind.Text = ""; appsFind.Focus(); }, L.T("Clear"));
                }
                y += 40 * S;

                // ---- the rows
                string q = appsFind.Text.Trim();
                var rows = AppsOrder(list, q);
                if (rows.Count == 0) { g.DrawString(q == "" ? L.T("Windows didn't list any installed apps this account can see.") : L.T("No app matches that."), Draw.fSmall, sub, new RectangleF(x, y, w, 20 * S), nf); return y + 34 * S; }
                int max = AppsMax(rows.Count);
                long most = Math.Max(1, rows.Take(max).Max(a => Math.Max(0, AppsKey(a, appsSort == "name" ? "total" : appsSort))));
                var open = rows.Take(max).FirstOrDefault(a => AppKey(a) == appsOpen);   /* 19 Dec (H2-32): name and publisher - two apps of one name open the one clicked */
                float openH = open != null ? AppsDetailH(open) : 0;
                var card = new RectangleF(x, y, w, max * 46 * S + openH + 8 * S); Kit.Box(g, card, 12 * S);
                float ry = y + 4 * S, nameW = w * 0.5f;
                {   /* the pictures for the rows on the screen, and a screen either side */
                    float rh = 46 * S, seenH = appsCanvas.ClientSize.Height; int from0 = Math.Max(0, (int)((-sp.Y - seenH - ry - openH) / rh)), to0 = Math.Min(max, (int)Math.Ceiling((-sp.Y + 2 * seenH - ry) / rh));
                    if (to0 > from0) AppsLoadIcons(rows.GetRange(from0, to0 - from0));
                }
                foreach (var a in rows.Take(max))
                {
                    string nm = AppKey(a);
                    var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 46 * S); bool isOpen = a == open;
                    if (isOpen) Theme.Fill(g, new RectangleF(x + 4 * S, ry, w - 8 * S, 46 * S + openH), 8 * S, Kit.Soft("home"));
                    var pic = AppsM(new RectangleF(row.X - 2 * S, row.Y + 11 * S, 22 * S, 22 * S), x, w); Bitmap bmp = null; var ic = appsIcons;
                    if (ic != null && ic.TryGetValue(nm, out bmp) && bmp != null) { var im = g.InterpolationMode; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(bmp, pic); g.InterpolationMode = im; }
                    else
                    {   /* no icon of its own: the first letter, quiet */
                        Theme.Fill(g, pic, 6 * S, Theme.Track);
                        string ch = a.Name.Length > 0 ? a.Name.Substring(0, 1).ToUpperInvariant() : "?";
                        g.DrawString(ch, Draw.fSmall, sub, pic, cf);
                    }
                    // the disclosure chevron: points right (left in Arabic), down when the row is open
                    {
                        var cr = new RectangleF(row.Right - 12 * S, row.Y + 17 * S, 12 * S, 12 * S); float mx = cr.X + cr.Width / 2, my = cr.Y + cr.Height / 2, c = 3.5f * S;
                        using (var pen = new Pen(Theme.Muted, 1.6f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                            if (isOpen) g.DrawLines(pen, new[] { AppsM(new PointF(mx - c, my - c / 2), x, w), AppsM(new PointF(mx, my + c / 2), x, w), AppsM(new PointF(mx + c, my - c / 2), x, w) });
                            else g.DrawLines(pen, new[] { AppsM(new PointF(mx - c / 2, my - c), x, w), AppsM(new PointF(mx + c / 2, my), x, w), AppsM(new PointF(mx - c / 2, my + c), x, w) });
                    }
                    double[] run; bool running = appsRun.TryGetValue(nm, out run);
                    g.DrawString(L.Iso(Program.Plain(a.Name)), Draw.fBody, ink,   /* T13-6 */ AppsM(new RectangleF(row.X + 26 * S, row.Y + 5 * S, nameW - 30 * S, 20 * S), x, w), nf);
                    string meta = a.Publisher + (a.Version != "" ? (a.Publisher != "" ? " · " : "") + a.Version : "");
                    g.DrawString(L.Iso(meta), Draw.fTiny, mut, AppsM(new RectangleF(row.X + 26 * S, row.Y + 25 * S, nameW - 30 * S, 16 * S), x, w), nf);
                    float tagX = row.X + nameW;
                    if (running)
                    {
                        string rt = L.T("running"); float rw = g.MeasureString(rt, Draw.fTiny).Width + 16 * S; var rr = new RectangleF(tagX, row.Y + 13 * S, rw, 20 * S);
                        var rm = AppsM(rr, x, w); Theme.Fill(g, rm, 10 * S, Kit.Soft("home")); g.DrawString(rt, Draw.fTiny, blue, rm, cf); tagX = rr.Right + 4 * S;
                    }
                    // 14 Dec: the drive when it isn't Windows' own, and how much it grew since the last check (amber)
                    {
                        string root = a.Install.Length >= 3 ? a.Install.Substring(0, 3) : "";
                        string dt = root.TrimEnd('\\'); float dw = g.MeasureString(dt, Draw.fTiny).Width + 14 * S;
                        if (root != "" && !string.Equals(root, SystemDrive(), StringComparison.OrdinalIgnoreCase) && tagX + dw <= row.X + nameW + 76 * S)
                        { var dr = new RectangleF(tagX, row.Y + 13 * S, dw, 20 * S); var dm = AppsM(dr, x, w); Theme.Fill(g, dm, 10 * S, Kit.Soft("home")); g.DrawString(L.Iso(dt), Draw.fTiny, blue, dm, cf); tagX = dr.Right + 4 * S; }
                        DriveCheck.History hh; long grew = root != "" && appsHist.TryGetValue(root, out hh) ? DriveCheck.AppDelta(hh, a) : 0;
                        string gt = "+" + Storage.Size(grew); float gw2 = g.MeasureString(gt, Draw.fTiny).Width + 14 * S;
                        if (grew >= 100L << 20 && tagX + gw2 <= row.X + nameW + 76 * S)
                        { var gr = AppsM(new RectangleF(tagX, row.Y + 13 * S, gw2, 20 * S), x, w); Theme.Fill(g, gr, 10 * S, Kit.Mix(Theme.Amber, Theme.Card, 0.84f)); using (var ab = new SolidBrush(Theme.LvText(1))) g.DrawString(L.Iso(gt), Draw.fTiny, ab, gr, cf); }
                    }
                    long key = Math.Max(0, AppsKey(a, appsSort == "name" ? "total" : appsSort));
                    float bx = row.X + nameW + 80 * S, bw = row.Right - 132 * S - bx;
                    if (bw > 30 * S) { var bar = new RectangleF(bx, row.Y + 21 * S, bw, 4 * S); Theme.Fill(g, AppsM(bar, x, w), 2 * S, Theme.Track); if (key > 0) Theme.Fill(g, AppsM(new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * key / (float)most), bar.Height), x, w), 2 * S, Theme.Blue); }
                    string size = appsSort == "cache" ? (a.Cache >= 0 ? AppsSizeText(a.Cache, false) : L.T("can't see")) : appsSort == "data" ? (a.Data >= 0 ? AppsSizeText(a.Data, false) : L.T("can't see"))
                                : appsSort == "install" ? (a.Measured >= 0 ? AppsSizeText(a.Measured, false) : a.RegKb > 0 ? AppsSizeText(a.RegKb * 1024, true) : L.T("can't see"))
                                : appsSort == "used" || appsSort == "net" || appsSort == "cpu" ? AppsUseText(a, appsSort) : appsSort == "gpu" ? AppsGpuText(a)
                                : a.Known > 0 ? AppsSizeText(a.Known, AppsEstimated(a)) : L.T("can't see");   /* 19 Dec PC review: Windows' estimate is "about" under Size too */
                    g.DrawString(size, Draw.fSmall, key > 0 ? ink : mut, AppsM(new RectangleF(row.Right - 128 * S, row.Y + 13 * S, 108 * S, 20 * S)   /* 22 Dec: "about 1020.5 MB" was cut */, x, w), rf);
                    var aa = a;
                    Act(appsCanvas, row, delegate { appsOpen = appsOpen == nm ? "" : nm; if (appsOpen != "") AppsLookAt(aa); appsCanvas.Invalidate(); }, a.Name);
                    ry += 46 * S;
                    if (isOpen) ry = PaintAppDetail(g, x + 14 * S, ry, w - 28 * S, a, running ? run : null, ink, sub, mut, blue, nf, rf, cf);
                }
                y = card.Bottom + 6 * S;
                string foot = anyEst ? L.T("Install is counted exactly, or is Windows' own estimate (\"about\") where My storage didn't count its folder. Data, cache and logs are the app's folders in AppData and ProgramData, matched by name - about, or \"can't see\" when none match.")
                                     : L.T("Install is counted exactly. Data, cache and logs are the app's folders in AppData and ProgramData, matched by name - about, or \"can't see\" when none match.");
                float fh = Draw.Measure(foot, Draw.fSmall, (int)w).Height;
                using (var wf = new StringFormat { FormatFlags = dir }) g.DrawString(foot, Draw.fSmall, mut, new RectangleF(x, y, w, fh + 4 * S), wf);
                y += fh + 6 * S;
                if (rows.Count > 30)
                {
                    string more = appsAll ? L.T("Show fewer") : string.Format(L.T("Show all {0}"), rows.Count.ToString(CultureInfo.CurrentCulture));
                    float mw = g.MeasureString(more, Draw.fSmall).Width; var mr = AppsM(new RectangleF(x, y, mw + 4 * S, 20 * S), x, w); g.DrawString(more, Draw.fSmall, blue, mr, nf);
                    Act(appsCanvas, mr, delegate { appsAll = !appsAll; appsCanvas.Invalidate(); }, more);
                    y += 26 * S;
                }
                return y + 10 * S;
            }
        }
        // PaintAppDetail's own steps: the facts line, a bar per part it can see (or one line when it sees none), the buttons
        float AppsDetailH(Storage.App a) { return 30 * S + (AppsSeesData(a) ? 4 : 2) * 26 * S + 4 * S + 46 * S; }
        // one installed app: also by its version and program, so two versions side by side aren't one (QA-049) and an upgrade is looked
        // at afresh (QA-084). Only ever kept in memory - nothing stored uses it
        internal static string AppKey(Storage.App a) { return a.Name + "\u0001" + a.Publisher + "\u0001" + a.Install + "\u0001" + a.Version + "\u0001" + a.Exe; }
        static string DataRoot(string p) { return p.IndexOf(@"\AppData\Local\", StringComparison.OrdinalIgnoreCase) >= 0 ? "Local" : p.IndexOf(@"\AppData\Roaming\", StringComparison.OrdinalIgnoreCase) >= 0 ? "Roaming" : p.IndexOf(@"\AppData\LocalLow\", StringComparison.OrdinalIgnoreCase) >= 0 ? "LocalLow" : "ProgramData"; }
        static bool AppsSeesData(Storage.App a) { return a.Data >= 0 || a.Cache >= 0 || a.Logs >= 0; }

        // the opened app: one line of facts, its four parts as bars (install, data, cache, logs - they add up), and the buttons
        float PaintAppDetail(Graphics g, float x, float y, float w, Storage.App a, double[] run, Brush ink, Brush sub, Brush mut, Brush blue, StringFormat nf, StringFormat rf, StringFormat cf)
        {
            AppFacts f; appsFacts.TryGetValue(AppKey(a), out f);
            var facts = new List<string>();
            if (f == null) facts.Add(L.T("Looking..."));
            else
            {
                if (f.Signer != "") facts.Add(string.Format(L.T("signed by {0}"), L.Iso(f.Signer))); else if (f.Exe != "") facts.Add(L.T("no signature in its file"));   /* no program found: nothing to say */
                if (f.Startup) facts.Add(L.T("starts with Windows"));
                if (f.CrashErr) facts.Add(L.T("couldn't read the crash log"));   /* 19 Dec PC review: not "no crashes" */
                else if (f.Crashes >= 0) facts.Add(AppsCrashText(f.Crashes, f.CrashCapped) + (f.Hangs == 0 ? "" : ", " + (f.Hangs == 1 ? L.T("stopped responding once") : L.F("stopped responding {0} times", f.Hangs.ToString(CultureInfo.CurrentCulture)))) + (f.CrashWho != "" ? " (" + L.Iso(f.CrashWho) + ")" : ""));
            }
            if (run != null) { appsDrawnLine = AppsRunText(run); facts.Insert(0, appsDrawnLine); appsLineAt = new RectangleF(x, y + 4 * S, w, 20 * S); }
            if (a.Installed != DateTime.MinValue) 
            {   /* 22 Dec (numbers): Windows writes this date again at each update - an app here since October was "installed 18 Dec" */
                var first = a.Install != "" && Storage.OwnFolder(a.Install) ? Watch.FirstSeen(a.Install, a.Exe) : DateTime.MinValue; Func<DateTime, string> dt = t => L.Iso(t.ToString("d MMM yyyy", CultureInfo.CurrentCulture));
                facts.Add(first != DateTime.MinValue && first.Date < a.Installed.Date ? L.F("first seen here {0}, last updated {1}", dt(first), dt(a.Installed)) : L.F("installed or updated {0}", dt(a.Installed)));
            }
            g.DrawString(string.Join(" · ", facts), Draw.fSmall, sub, AppsM(new RectangleF(x + 26 * S, y + 4 * S, w - 26 * S, 20 * S), x, w), nf);   /* 19 Dec PC review: AppsM - Arabic reads from the right */
            y += 30 * S;
            long inst = a.Measured >= 0 ? a.Measured : -1, cache = a.Cache, logs = a.Logs, data = a.Data >= 0 ? Math.Max(0, a.Data - Math.Max(0, a.Cache) - Math.Max(0, a.Logs)) : -1;
            var parts = new[] { new object[] { L.T("Install"), inst, AppsEstimated(a) ? AppsSizeText(a.RegKb * 1024, true) : null },
                                new object[] { L.T("Data"), data, null }, new object[] { L.T("Cache"), cache, null }, new object[] { L.T("Logs"), logs, null } };
            if (!AppsSeesData(a)) parts = new[] { parts[0], new object[] { L.T("Data"), -1L, L.T("no AppData folder matches its name") } };   /* one line, not three empty bars */
            long most = Math.Max(1, parts.Max(p => Math.Max(0, (long)p[1])));
            float lw = 90 * S, vw = 90 * S, bx = x + 26 * S + lw, bw = w - 26 * S - lw - vw - 10 * S;
            for (int pi = 0; pi < parts.Length; pi++)
            {
                var p = parts[pi]; long v = (long)p[1];
                g.DrawString((string)p[0], Draw.fSmall, ink, AppsM(new RectangleF(x + 26 * S, y + 3 * S, lw, 20 * S), x, w), nf);
                if (v < 0 && pi > 0 && p[2] != null) { g.DrawString((string)p[2], Draw.fSmall, mut, AppsM(new RectangleF(bx, y + 3 * S, w - 26 * S - lw, 20 * S), x, w), nf); y += 26 * S; continue; }   /* sees none of its folders: said once, in words */
                var bar = new RectangleF(bx, y + 10 * S, Math.Max(10 * S, bw), 5 * S); Theme.Fill(g, AppsM(bar, x, w), 2.5f * S, Theme.Track);
                if (v > 0) Theme.Fill(g, AppsM(new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * v / (float)most), bar.Height), x, w), 2.5f * S, Theme.Blue);
                string t = v == 0 && pi > 0 ? L.T("none") : v >= 0 ? AppsSizeText(v, pi > 0) : (string)p[2] ?? L.T("can't see");
                g.DrawString(t, Draw.fSmall, v >= 0 ? ink : mut, AppsM(new RectangleF(x + w - vw, y + 3 * S, vw, 20 * S), x, w), rf);
                y += 26 * S;
            }
            y += 4 * S;
            // the buttons: open, never change
            float btx = x + 26 * S; var aa = a;
            var btns = new List<KeyValuePair<string, Action>>();
            btns.Add(new KeyValuePair<string, Action>(L.T("Passport") + (L.IsRtl ? " ‹" : " ›"), delegate { OpenPassport(aa); }));   /* 21 Dec: My Apps › Passport - everything kept about this app */
            if (a.Install != "" && !a.Install.StartsWith(@"\\", StringComparison.Ordinal) && StorageLocalDisk(a.Install))   /* never a network path while painting: it can hang - 19 Dec (H2-30): no disk read in paint either; the click checks it's there */
                btns.Add(new KeyValuePair<string, Action>(L.T("Open folder"), delegate { StorageOpen(aa.Install, false); }));
            // 19 Dec (H2-32): each place its data was found (Local, Roaming, ProgramData), not only the first
            if (a.DataPaths.Count == 1) btns.Add(new KeyValuePair<string, Action>(L.T("Data folder"), delegate { StorageOpen(aa.DataPaths[0], false); }));
            else foreach (var dp in a.DataPaths.Take(3)) { string dp0 = dp; btns.Add(new KeyValuePair<string, Action>(L.T("Data") + ": " + DataRoot(dp0), delegate { StorageOpen(dp0, false); })); }
            if (run != null) btns.Add(new KeyValuePair<string, Action>(L.T("Connections"), delegate { tab = "conn"; ShowTab(); SyncNav(); }));
            btns.Add(new KeyValuePair<string, Action>(L.T("Uninstall in Windows"), delegate { SecFix("ms-settings:appsfeatures"); }));
            foreach (var b in btns)
            {
                float bwid = g.MeasureString(b.Key, Draw.fSmall).Width + 22 * S; var bb = AppsM(new RectangleF(btx, y + 6 * S, bwid, 28 * S), x, w);
                Kit.Btn(g, bb, false); g.DrawString(b.Key, Draw.fSmall, blue, bb, cf);
                Act(appsCanvas, bb, b.Value, b.Key + " " + a.Name); btx += bwid + 8 * S;
            }
            return y + 46 * S;
        }
    }
}
