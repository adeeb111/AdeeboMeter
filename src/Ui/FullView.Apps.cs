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
        Panel appsPage; DB appsCanvas; TextBox appsFind;
        List<Storage.App> appsList; Storage.Scan appsScan; bool myAppsLoading;
        List<string> appsDrives = new List<string>();   /* 14 Dec: the drives whose checks gave the sizes (C: and D:...) */
        Dictionary<string, DriveCheck.History> appsHist = new Dictionary<string, DriveCheck.History>(StringComparer.OrdinalIgnoreCase); string appsSort = "total", appsOpen = ""; bool appsAll;
        readonly Dictionary<string, double[]> appsRun = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);   /* app name -> { memory bytes, CPU % } */
        readonly Dictionary<int, TimeSpan> appsCpu = new Dictionary<int, TimeSpan>(); DateTime appsCpuAt; volatile bool appsSampling; int appsTick;
        readonly Dictionary<string, AppFacts> appsFacts = new Dictionary<string, AppFacts>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> appsCrashes;   /* exe name -> crashes and hangs in 30 days; null until read */
        Dictionary<string, Bitmap> appsIcons;   /* app name -> its own icon, read off the window's thread; let go when the page closes */
        sealed class AppFacts { public bool Done; public string Signer = "", Exe = ""; public bool Startup; public int Crashes = -1; }

        Panel BuildAppsPage()
        {
            appsPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            appsCanvas = new DB { Name = "appsCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            appsCanvas.Paint += delegate(object s, PaintEventArgs e)
            {
                Prep(e.Graphics); var sp = appsCanvas.AutoScrollPosition; e.Graphics.TranslateTransform(sp.X, sp.Y); Begin(appsCanvas);
                float x = 24 * S, y = 18 * S, w = appsCanvas.ClientSize.Width - 48 * S;
                y = Kit.Header(e.Graphics, x, y, w, "app", "My apps", "What each app takes on the disk, and what it's doing. Nothing is changed for you.", "home") + 10 * S;
                y = PaintApps(e.Graphics, x, y, w, sp); Need(appsCanvas, y + 16 * S);
            };
            Wire(appsCanvas); appsPage.Controls.Add(appsCanvas);
            return appsPage;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr AppsCue(IntPtr h, int msg, IntPtr w, string l);
        static string SystemDrive() { return System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? ""; }

        // ---------- opening the page: the app list and My storage's kept walk of Windows' drive, read off the window's thread
        void AppsShown()
        {
            if (myAppsLoading) return;
            myAppsLoading = true; string drive = SystemDrive(); var known = storageScan != null && storageScan.Drive == drive ? storageScan : null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Storage.App> filled = null; Storage.Scan s = null; var drives = new List<string>(); var hist = new Dictionary<string, DriveCheck.History>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    s = known ?? Storage.Kept(drive); var apps = Storage.InstalledApps();
                    // 14 Dec: every local drive's check gives its install folders - an app on D: gets its real size too
                    var all = s; if (s != null) { drives.Add(s.Drive); hist[s.Drive] = DriveCheck.HistoryOf(s.Drive); }
                    foreach (var d in Storage.Drives())
                    {
                        if (string.Equals(d.Name, drive, StringComparison.OrdinalIgnoreCase) || Storage.CloudDrive(d)) continue;
                        var o = Storage.Kept(d.Name); if (o == null) continue;
                        if (all == null) all = new Storage.Scan { Drive = drive };
                        else if (all == s) all = new Storage.Scan { Drive = s.Drive, At = s.At, Data = s.Data, Installs = new Dictionary<string, long>(s.Installs, StringComparer.OrdinalIgnoreCase) };
                        foreach (var kv in o.Installs) all.Installs[kv.Key] = kv.Value;
                        drives.Add(o.Drive); hist[o.Drive] = DriveCheck.HistoryOf(o.Drive);
                    }
                    filled = Storage.Fill(apps, all);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps: " + e.Message); }
                try { BeginInvoke((Action)(() => { myAppsLoading = false; if (filled != null) { appsList = filled; appsScan = s; appsDrives = drives; appsHist = hist; if (tab == "apps") AppsLoadIcons(filled); } if (tab == "apps") appsCanvas.Invalidate(); })); }
                catch (InvalidOperationException) { myAppsLoading = false; }
            });
            AppsSample();
        }
        void AppsHidden()
        {
            if (appsFind != null) appsFind.Visible = false;
            var ic = appsIcons; appsIcons = null; if (ic != null) foreach (var b in ic.Values) if (b != null) b.Dispose();   /* light: the pictures go with the page */
        }
        // each app's own icon (the file its uninstall entry names), once per visit
        void AppsLoadIcons(List<Storage.App> list)
        {
            if (appsIcons != null) return;
            var mine = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase); appsIcons = mine;
            var want = list.Where(a => a.IconFile != "").Take(400).Select(a => new KeyValuePair<string, string>(a.Name, a.IconFile)).ToList();
            ThreadPool.QueueUserWorkItem(delegate
            {
                var got = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in want)
                {
                    try { if (!System.IO.File.Exists(kv.Value)) continue; using (var ico = Icon.ExtractAssociatedIcon(kv.Value)) if (ico != null) got[kv.Key] = ico.ToBitmap(); }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* no icon: the row shows its first letter */
                }
                try { BeginInvoke((Action)(() => { if (appsIcons == mine) { foreach (var kv in got) mine[kv.Key] = kv.Value; if (tab == "apps") appsCanvas.Invalidate(); } else foreach (var b in got.Values) b.Dispose(); })); }
                catch (InvalidOperationException) { foreach (var b in got.Values) b.Dispose(); }
            });
        }
        // once a second (OnTimer2): the running apps every 3 s, while the page is open
        void AppsTick() { if (tab != "apps" || appsCanvas == null) return; if (++appsTick % 3 == 0) AppsSample(); }

        // which apps are running: a process whose program sits in an app's own install folder is that app's
        void AppsSample()
        {
            var list = appsList; if (list == null || appsSampling) return;
            appsSampling = true;
            var folders = list.Where(a => a.Install != "" && Storage.OwnFolder(a.Install)).Select(a => new KeyValuePair<string, string>(a.Install + "\\", a.Name)).OrderByDescending(kv => kv.Key.Length).ToList();
            ThreadPool.QueueUserWorkItem(delegate
            {
                var mem = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); var cpuNow = new Dictionary<int, TimeSpan>(); var cpuBy = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                DateTime at = DateTime.UtcNow; double secs = appsCpuAt == DateTime.MinValue ? 0 : (at - appsCpuAt).TotalSeconds;
                Process[] ps = new Process[0];
                try { ps = Process.GetProcesses(); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
                foreach (var p in ps)
                {
                    try
                    {
                        string path = Native.ExePath(p.Id); if (path == "") continue;
                        string app = null; foreach (var f in folders) if (path.StartsWith(f.Key, StringComparison.OrdinalIgnoreCase)) { app = f.Value; break; }
                        if (app == null) continue;
                        double m; mem.TryGetValue(app, out m); mem[app] = m + p.WorkingSet64;
                        TimeSpan t; try { t = p.TotalProcessorTime; } catch (Exception e) { if (e is OutOfMemoryException) throw; continue; }   /* another account's process: memory only */
                        cpuNow[p.Id] = t; TimeSpan before;
                        if (secs > 0 && appsCpu.TryGetValue(p.Id, out before)) { double c; cpuBy.TryGetValue(app, out c); cpuBy[app] = c + Math.Max(0, (t - before).TotalSeconds) / secs / Environment.ProcessorCount * 100; }
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* gone mid-look */
                    finally { p.Dispose(); }
                }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        appsSampling = false; appsCpu.Clear(); foreach (var kv in cpuNow) appsCpu[kv.Key] = kv.Value; appsCpuAt = at;
                        appsRun.Clear(); foreach (var kv in mem) { double c; appsRun[kv.Key] = new[] { kv.Value, cpuBy.TryGetValue(kv.Key, out c) ? c : double.NaN }; }
                        if (tab == "apps") appsCanvas.Invalidate();
                    }));
                }
                catch (InvalidOperationException) { appsSampling = false; }
            });
        }

        // the opened app: who signed its program ("no signature in its file" is not "unsigned": some programs, Microsoft's
        // among them, are signed in Windows' catalogue instead - seen on Visual Studio, 14 Dec), does it start with Windows, how often did it crash - once, off the window's thread
        void AppsLookAt(Storage.App a)
        {
            if (appsFacts.ContainsKey(a.Name)) return;
            var f = new AppFacts(); appsFacts[a.Name] = f; var aa = a; bool readCrashes = appsCrashes == null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, int> crashes = null;
                try
                {
                    var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (aa.Exe != "") exes.Add(System.IO.Path.GetFileName(aa.Exe));
                    string main = aa.Exe != "" && System.IO.File.Exists(aa.Exe) ? aa.Exe : "";
                    if (aa.Install != "" && Storage.OwnFolder(aa.Install) && StorageLocalDisk(aa.Install) && System.IO.Directory.Exists(aa.Install))
                    {
                        var top = new System.IO.DirectoryInfo(aa.Install).EnumerateFiles("*.exe").Take(40).ToList();
                        foreach (var x in top) if (!x.Name.StartsWith("unins", StringComparison.OrdinalIgnoreCase)) exes.Add(x.Name);
                        if (main == "") { var big = top.Where(x => !x.Name.StartsWith("unins", StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Length).FirstOrDefault(); if (big != null) main = big.FullName; }
                    }
                    f.Exe = main; f.Signer = main != "" ? Signed.Name(main) : "";
                    foreach (var it in Startup.List()) if (!it.Off && it.Exe != "" && (exes.Contains(System.IO.Path.GetFileName(it.Exe)) || (aa.Install != "" && it.Exe.StartsWith(aa.Install + "\\", StringComparison.OrdinalIgnoreCase)))) { f.Startup = true; break; }
                    if (readCrashes) crashes = AppsReadCrashes();
                    var cr = crashes ?? appsCrashes;
                    if (cr != null) { int n = 0, c; foreach (var e in exes) if (cr.TryGetValue(e, out c)) n += c; f.Crashes = n; }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps look: " + e.Message); }
                try { BeginInvoke((Action)(() => { if (crashes != null) appsCrashes = crashes; f.Done = true; if (tab == "apps") appsCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            });
        }
        // the crash and hang reporters' events of the last 30 days, by program (the same events PC Care reads for a week)
        static Dictionary<string, int> AppsReadCrashes()
        {
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); string err;
            var evs = EvLog.Recent("Application", "(EventID=1000 and Provider[@Name='Application Error']) or (EventID=1002 and Provider[@Name='Application Hang'])", 24 * 30, 600, out err);
            foreach (var e in evs)
            {
                var m = System.Text.RegularExpressions.Regex.Match(e.Xml ?? "", @"<Data(?: Name=['""][^'""]*['""])?>([^<]*\.exe)</Data>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (!m.Success) continue; string exe = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim(); int c; d.TryGetValue(exe, out c); d[exe] = c + 1;
            }
            return d;
        }

        // ---------- the page
        static readonly string[][] AppsSorts = { new[] { "total", "Size" }, new[] { "install", "Install" }, new[] { "cache", "Cache" }, new[] { "data", "Data" }, new[] { "name", "Name" } };
        static long AppsKey(Storage.App a, string sort)
        {
            switch (sort)
            {
                case "install": return a.Measured >= 0 ? a.Measured : a.RegKb * 1024;
                case "cache": return a.Cache; case "data": return a.Data;
                default: return a.Known;
            }
        }

        float PaintApps(Graphics g, float x, float y, float w, Point sp)
        {
            var list = appsList; var s = appsScan;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted)) using (var blue = new SolidBrush(Theme.BlueText))
            using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var rf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, Alignment = StringAlignment.Far })
            using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                if (list == null) { if (appsFind != null) appsFind.Visible = false; g.DrawString(L.T("Reading the list of installed apps..."), Draw.fSmall, sub, x, y); return y + 34 * S; }

                // ---- the summary, and where the sizes come from
                var shown = list.Where(a => a.Known > 0 || a.Install != "").ToList();
                long sum = shown.Sum(a => a.Known);
                g.DrawString(string.Format(L.T("{0} apps · {1}"), shown.Count.ToString("N0", CultureInfo.CurrentCulture), Storage.Size(sum)), Draw.fBodyB, ink, x, y);
                string from = s == null ? L.T("Install sizes are Windows' own estimates until My storage scans this drive.")
                            : string.Format(L.T("Sizes from My storage's check of {0}, {1}."), string.Join(", ", appsDrives.Select(d => d.TrimEnd('\\'))), s.At.Date == DateTime.Today ? L.T("today") : s.At.ToString("d MMM", CultureInfo.CurrentCulture));
                g.DrawString(from, Draw.fSmall, sub, new RectangleF(x, y + 24 * S, w, 20 * S), nf);
                if (s == null)
                {
                    string go = L.T("Scan in My storage"); float gw = g.MeasureString(go, Draw.fSmall).Width + 24 * S;
                    var gb = new RectangleF(x + w - gw, y, gw, 28 * S); Theme.Stroke(g, gb, 14 * S, Theme.Line2, 1); g.DrawString(go, Draw.fSmall, blue, gb, cf);
                    Act(appsCanvas, gb, delegate { tab = "storage"; ShowTab(); SyncNav(); }, go);
                }
                y += 54 * S;

                // ---- sort chips and the search box
                float cx = x;
                foreach (var so in AppsSorts)
                {
                    string lb = L.T(so[1]); float cw = g.MeasureString(lb, Draw.fSmall).Width + 24 * S; var chip = new RectangleF(cx, y, cw, 28 * S); bool on = appsSort == so[0];
                    Theme.Fill(g, chip, 14 * S, on ? Kit.Soft("home") : Theme.Card); Theme.Stroke(g, chip, 14 * S, on ? Theme.BlueLine : Theme.Line2, 1);
                    g.DrawString(lb, Draw.fSmall, on ? ink : sub, chip, cf);
                    string id = so[0]; Act(appsCanvas, chip, delegate { appsSort = id; appsCanvas.Invalidate(); }, L.T("Sort by") + " " + lb);
                    cx += cw + 6 * S;
                }
                if (appsFind == null)
                {
                    appsFind = new TextBox { Font = Draw.fInput, MaxLength = 80, BorderStyle = BorderStyle.None, AccessibleName = L.T("Find an app") };
                    appsFind.TextChanged += delegate { appsAll = false; appsCanvas.Invalidate(); };
                    appsFind.KeyDown += (o, e) => { if (e.KeyCode == Keys.Escape && appsFind.Text != "") { e.SuppressKeyPress = true; e.Handled = true; appsFind.Text = ""; } };   /* Esc empties the box first */
                    string cue = L.T("Find an app"); var box = appsFind;
                    appsFind.HandleCreated += delegate { AppsCue(box.Handle, 0x1501, (IntPtr)1, cue); };   /* EM_SETCUEBANNER: the grey hint in the empty box */
                    appsCanvas.Controls.Add(appsFind);
                }
                // the search field: drawn like the chips beside it (rounded, a search glyph, a clear button), the real text box inside
                float fw = Math.Min(260 * S, Math.Max(150 * S, x + w - cx - 10 * S));
                var field = new RectangleF(x + w - fw, y, fw, 28 * S);
                Theme.Fill(g, field, 14 * S, Theme.Soft); Theme.Stroke(g, field, 14 * S, appsFind.Focused ? Theme.BlueLine : Theme.Line2, 1);
                Kit.Icon(g, "search", new RectangleF(field.X + 10 * S, field.Y + 7 * S, 14 * S, 14 * S), Theme.Muted);
                bool hasText = appsFind.Text != "";
                float tx = field.X + 30 * S, tw = field.Width - 30 * S - (hasText ? 28 * S : 12 * S);
                var fb = new Rectangle((int)tx, (int)(field.Y + (field.Height - appsFind.PreferredHeight) / 2 + sp.Y) + 1, (int)tw, appsFind.PreferredHeight);
                if (appsFind.Bounds != fb) appsFind.Bounds = fb;
                if (!appsFind.Visible) appsFind.Visible = true;
                appsFind.BackColor = Theme.Soft; appsFind.ForeColor = Theme.Ink;
                if (hasText)
                {
                    var xr = new RectangleF(field.Right - 26 * S, field.Y + 4 * S, 20 * S, 20 * S);
                    using (var pen = new Pen(Theme.Muted, 1.6f * S)) { float c = 5 * S, mx = xr.X + xr.Width / 2, my = xr.Y + xr.Height / 2; g.DrawLine(pen, mx - c, my - c, mx + c, my + c); g.DrawLine(pen, mx - c, my + c, mx + c, my - c); }
                    Act(appsCanvas, xr, delegate { appsFind.Text = ""; appsFind.Focus(); }, L.T("Clear"));
                }
                y += 40 * S;

                // ---- the rows
                string q = appsFind.Text.Trim();
                var rows = shown.Where(a => q == "" || a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 || a.Publisher.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
                rows = appsSort == "name" ? rows.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList() : rows.OrderByDescending(a => AppsKey(a, appsSort)).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                if (rows.Count == 0) { g.DrawString(q == "" ? L.T("Windows didn't list any installed apps this account can see.") : L.T("No app matches that."), Draw.fSmall, sub, x, y); return y + 34 * S; }
                int max = appsAll ? rows.Count : Math.Min(30, rows.Count);
                long most = Math.Max(1, rows.Take(max).Max(a => Math.Max(0, AppsKey(a, appsSort == "name" ? "total" : appsSort))));
                var open = rows.Take(max).FirstOrDefault(a => AppKey(a) == appsOpen);   /* 19 Dec (H2-32): name and publisher - two apps of one name open the one clicked */
                float openH = open != null ? AppsDetailH(open) : 0;
                var card = new RectangleF(x, y, w, max * 46 * S + openH + 8 * S); Kit.Box(g, card, 12 * S);
                float ry = y + 4 * S, nameW = w * 0.5f;
                foreach (var a in rows.Take(max))
                {
                    var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 46 * S); bool isOpen = a == open;
                    if (isOpen) Theme.Fill(g, new RectangleF(x + 4 * S, ry, w - 8 * S, 46 * S + openH), 8 * S, Kit.Soft("home"));
                    var pic = new RectangleF(row.X - 2 * S, row.Y + 11 * S, 22 * S, 22 * S); Bitmap bmp = null; var ic = appsIcons;
                    if (ic != null && ic.TryGetValue(a.Name, out bmp) && bmp != null) { var im = g.InterpolationMode; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(bmp, pic); g.InterpolationMode = im; }
                    else
                    {   /* no icon of its own: the first letter, quiet */
                        Theme.Fill(g, pic, 6 * S, Theme.Track);
                        string ch = a.Name.Length > 0 ? a.Name.Substring(0, 1).ToUpperInvariant() : "?";
                        g.DrawString(ch, Draw.fSmall, sub, pic, cf);
                    }
                    // the disclosure chevron: points right, down when the row is open
                    {
                        var cr = new RectangleF(row.Right - 12 * S, row.Y + 17 * S, 12 * S, 12 * S); float mx = cr.X + cr.Width / 2, my = cr.Y + cr.Height / 2, c = 3.5f * S;
                        using (var pen = new Pen(Theme.Muted, 1.6f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                            if (isOpen) g.DrawLines(pen, new[] { new PointF(mx - c, my - c / 2), new PointF(mx, my + c / 2), new PointF(mx + c, my - c / 2) });
                            else g.DrawLines(pen, new[] { new PointF(mx - c / 2, my - c), new PointF(mx + c / 2, my), new PointF(mx - c / 2, my + c) });
                    }
                    double[] run; bool running = appsRun.TryGetValue(a.Name, out run);
                    g.DrawString(Program.Plain(a.Name), Draw.fBody, ink,   /* T13-6 */ new RectangleF(row.X + 26 * S, row.Y + 5 * S, nameW - 30 * S, 20 * S), nf);
                    string meta = a.Publisher + (a.Version != "" ? (a.Publisher != "" ? " · " : "") + a.Version : "");
                    g.DrawString(meta, Draw.fTiny, mut, new RectangleF(row.X + 26 * S, row.Y + 25 * S, nameW - 30 * S, 16 * S), nf);
                    float tagX = row.X + nameW;
                    if (running)
                    {
                        string rt = L.T("running"); float rw = g.MeasureString(rt, Draw.fTiny).Width + 16 * S; var rr = new RectangleF(tagX, row.Y + 13 * S, rw, 20 * S);
                        Theme.Fill(g, rr, 10 * S, Kit.Soft("home")); g.DrawString(rt, Draw.fTiny, blue, rr, cf); tagX = rr.Right + 4 * S;
                    }
                    // 14 Dec: the drive when it isn't Windows' own, and how much it grew since the last check (amber)
                    {
                        string root = a.Install.Length >= 3 ? a.Install.Substring(0, 3) : "";
                        string dt = root.TrimEnd('\\'); float dw = g.MeasureString(dt, Draw.fTiny).Width + 14 * S;
                        if (root != "" && !string.Equals(root, SystemDrive(), StringComparison.OrdinalIgnoreCase) && tagX + dw <= row.X + nameW + 76 * S)
                        { var dr = new RectangleF(tagX, row.Y + 13 * S, dw, 20 * S); Theme.Fill(g, dr, 10 * S, Kit.Soft("home")); g.DrawString(dt, Draw.fTiny, blue, dr, cf); tagX = dr.Right + 4 * S; }
                        DriveCheck.History hh; long grew = root != "" && appsHist.TryGetValue(root, out hh) ? DriveCheck.AppDelta(hh, a) : 0;
                        string gt = "+" + Storage.Size(grew); float gw2 = g.MeasureString(gt, Draw.fTiny).Width + 14 * S;
                        if (grew >= 100L << 20 && tagX + gw2 <= row.X + nameW + 76 * S)
                        { var gr = new RectangleF(tagX, row.Y + 13 * S, gw2, 20 * S); Theme.Fill(g, gr, 10 * S, Kit.Mix(Theme.Amber, Theme.Card, 0.84f)); using (var ab = new SolidBrush(Theme.LvText(1))) g.DrawString(gt, Draw.fTiny, ab, gr, cf); }
                    }
                    long key = Math.Max(0, AppsKey(a, appsSort == "name" ? "total" : appsSort));
                    float bx = row.X + nameW + 80 * S, bw = row.Right - 110 * S - bx;
                    if (bw > 30 * S) { var bar = new RectangleF(bx, row.Y + 21 * S, bw, 4 * S); Theme.Fill(g, bar, 2 * S, Theme.Track); if (key > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * key / (float)most), bar.Height), 2 * S, Theme.Blue); }
                    string size = appsSort == "cache" ? (a.Cache >= 0 ? Storage.Size(a.Cache) : L.T("can't see")) : appsSort == "data" ? (a.Data >= 0 ? Storage.Size(a.Data) : L.T("can't see"))
                                : appsSort == "install" ? (a.Measured >= 0 ? Storage.Size(a.Measured) : a.RegKb > 0 ? string.Format(L.T("about {0}"), Storage.Size(a.RegKb * 1024)) : L.T("can't see"))
                                : a.Known > 0 ? Storage.Size(a.Known) : L.T("can't see");
                    g.DrawString(size, Draw.fSmall, key > 0 ? ink : mut, new RectangleF(row.Right - 106 * S, row.Y + 13 * S, 86 * S, 20 * S), rf);
                    string nm = AppKey(a); var aa = a;
                    Act(appsCanvas, row, delegate { appsOpen = appsOpen == nm ? "" : nm; if (appsOpen != "") AppsLookAt(aa); appsCanvas.Invalidate(); }, a.Name);
                    ry += 46 * S;
                    if (isOpen) ry = PaintAppDetail(g, x + 14 * S, ry, w - 28 * S, a, running ? run : null, ink, sub, mut, blue, nf, rf, cf);
                }
                y = card.Bottom + 6 * S;
                g.DrawString(L.T("Install is counted exactly. Data, cache and logs are the app's folders in AppData and ProgramData, matched by name - about, or \"can't see\" when none match."), Draw.fSmall, mut, new RectangleF(x, y, w, 20 * S), nf);
                y += 24 * S;
                if (rows.Count > 30)
                {
                    string more = appsAll ? L.T("Show fewer") : string.Format(L.T("Show all {0}"), rows.Count.ToString(CultureInfo.CurrentCulture));
                    float mw = g.MeasureString(more, Draw.fSmall).Width; g.DrawString(more, Draw.fSmall, blue, x, y);
                    Act(appsCanvas, new RectangleF(x, y, mw, 20 * S), delegate { appsAll = !appsAll; appsCanvas.Invalidate(); }, more);
                    y += 26 * S;
                }
                return y + 10 * S;
            }
        }
        // PaintAppDetail's own steps: the facts line, a bar per part it can see (or one line when it sees none), the buttons
        float AppsDetailH(Storage.App a) { return 30 * S + (AppsSeesData(a) ? 4 : 2) * 26 * S + 4 * S + 46 * S; }
        static string AppKey(Storage.App a) { return a.Name + "\u0001" + a.Publisher + "\u0001" + a.Install; }
        static string DataRoot(string p) { return p.IndexOf(@"\AppData\Local\", StringComparison.OrdinalIgnoreCase) >= 0 ? "Local" : p.IndexOf(@"\AppData\Roaming\", StringComparison.OrdinalIgnoreCase) >= 0 ? "Roaming" : p.IndexOf(@"\AppData\LocalLow\", StringComparison.OrdinalIgnoreCase) >= 0 ? "LocalLow" : "ProgramData"; }
        static bool AppsSeesData(Storage.App a) { return a.Data >= 0 || a.Cache >= 0 || a.Logs >= 0; }

        // the opened app: one line of facts, its four parts as bars (install, data, cache, logs - they add up), and the buttons
        float PaintAppDetail(Graphics g, float x, float y, float w, Storage.App a, double[] run, Brush ink, Brush sub, Brush mut, Brush blue, StringFormat nf, StringFormat rf, StringFormat cf)
        {
            AppFacts f; appsFacts.TryGetValue(a.Name, out f);
            var facts = new List<string>();
            if (f == null || !f.Done) facts.Add(L.T("Looking..."));
            else
            {
                if (f.Signer != "") facts.Add(string.Format(L.T("signed by {0}"), f.Signer)); else if (f.Exe != "") facts.Add(L.T("no signature in its file"));   /* no program found: nothing to say */
                if (f.Startup) facts.Add(L.T("starts with Windows"));
                if (f.Crashes >= 0) facts.Add(f.Crashes == 0 ? L.T("no crashes in 30 days") : string.Format(f.Crashes == 1 ? L.T("1 crash in 30 days") : L.T("{0} crashes in 30 days"), f.Crashes.ToString(CultureInfo.CurrentCulture)));
            }
            if (run != null) facts.Insert(0, string.Format(L.T("running: {0} memory"), Storage.Size((long)run[0])) + (double.IsNaN(run[1]) ? "" : ", " + string.Format(L.T("{0}% CPU"), run[1].ToString(run[1] < 10 ? "0.0" : "0", CultureInfo.CurrentCulture))));
            if (a.Installed != DateTime.MinValue) facts.Add(string.Format(L.T("installed {0}"), a.Installed.ToString("d MMM yyyy", CultureInfo.CurrentCulture)));
            g.DrawString(string.Join(" · ", facts), Draw.fSmall, sub, new RectangleF(x + 26 * S, y + 4 * S, w - 26 * S, 20 * S), nf);
            y += 30 * S;
            long inst = a.Measured >= 0 ? a.Measured : -1, cache = a.Cache, logs = a.Logs, data = a.Data >= 0 ? Math.Max(0, a.Data - Math.Max(0, a.Cache) - Math.Max(0, a.Logs)) : -1;
            var parts = new[] { new object[] { L.T("Install"), inst, a.Measured < 0 && a.RegKb > 0 ? string.Format(L.T("about {0}"), Storage.Size(a.RegKb * 1024)) : null },
                                new object[] { L.T("Data"), data, null }, new object[] { L.T("Cache"), cache, null }, new object[] { L.T("Logs"), logs, null } };
            if (!AppsSeesData(a)) parts = new[] { parts[0], new object[] { L.T("Data"), -1L, L.T("no AppData folder matches its name") } };   /* one line, not three empty bars */
            long most = Math.Max(1, parts.Max(p => Math.Max(0, (long)p[1])));
            float lw = 90 * S, vw = 90 * S, bx = x + 26 * S + lw, bw = w - 26 * S - lw - vw - 10 * S;
            for (int pi = 0; pi < parts.Length; pi++)
            {
                var p = parts[pi]; long v = (long)p[1];
                g.DrawString((string)p[0], Draw.fSmall, ink, new RectangleF(x + 26 * S, y + 3 * S, lw, 20 * S), nf);
                if (v < 0 && pi > 0 && p[2] != null) { g.DrawString((string)p[2], Draw.fSmall, mut, new RectangleF(bx, y + 3 * S, w - 26 * S - lw, 20 * S), nf); y += 26 * S; continue; }   /* sees none of its folders: said once, in words */
                var bar = new RectangleF(bx, y + 10 * S, Math.Max(10 * S, bw), 5 * S); Theme.Fill(g, bar, 2.5f * S, Theme.Track);
                if (v > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * v / (float)most), bar.Height), 2.5f * S, Theme.Blue);
                string t = v == 0 && pi > 0 ? L.T("none") : v >= 0 ? (pi == 0 ? Storage.Size(v) : string.Format(L.T("about {0}"), Storage.Size(v))) : (string)p[2] ?? L.T("can't see");
                g.DrawString(t, Draw.fSmall, v >= 0 ? ink : mut, new RectangleF(x + w - vw, y + 3 * S, vw, 20 * S), rf);
                y += 26 * S;
            }
            y += 4 * S;
            // the buttons: open, never change
            float btx = x + 26 * S; var aa = a;
            var btns = new List<KeyValuePair<string, Action>>();
            if (a.Install != "" && !a.Install.StartsWith(@"\\", StringComparison.Ordinal) && StorageLocalDisk(a.Install))   /* never a network path while painting: it can hang - 19 Dec (H2-30): no disk read in paint either; the click checks it's there */
                btns.Add(new KeyValuePair<string, Action>(L.T("Open folder"), delegate { StorageOpen(aa.Install, false); }));
            // 19 Dec (H2-32): each place its data was found (Local, Roaming, ProgramData), not only the first
            if (a.DataPaths.Count == 1) btns.Add(new KeyValuePair<string, Action>(L.T("Data folder"), delegate { StorageOpen(aa.DataPaths[0], false); }));
            else foreach (var dp in a.DataPaths.Take(3)) { string dp0 = dp; btns.Add(new KeyValuePair<string, Action>(L.T("Data") + ": " + DataRoot(dp0), delegate { StorageOpen(dp0, false); })); }
            if (run != null) btns.Add(new KeyValuePair<string, Action>(L.T("Connections"), delegate { tab = "conn"; ShowTab(); SyncNav(); }));
            btns.Add(new KeyValuePair<string, Action>(L.T("Uninstall in Windows"), delegate { SecFix("ms-settings:appsfeatures"); }));
            foreach (var b in btns)
            {
                float bwid = g.MeasureString(b.Key, Draw.fSmall).Width + 22 * S; var bb = new RectangleF(btx, y + 6 * S, bwid, 28 * S);
                Theme.Fill(g, bb, 14 * S, Theme.Card); Theme.Stroke(g, bb, 14 * S, Theme.Line2, 1); g.DrawString(b.Key, Draw.fSmall, blue, bb, cf);
                Act(appsCanvas, bb, b.Value, b.Key + " " + a.Name); btx += bwid + 8 * S;
            }
            return y + 46 * S;
        }
    }
}
