// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My PC › My storage (12 Dec 2026, Adeeb's design: tools/design/1.1.8-ask-window-and-my-storage.md). One page: the drive's
// space, a treemap (click a block to go in), the kinds of file (donut), where space can come back, big files left alone
// for half a year (oldest first) and the apps with their install, cache and data.
// The walk (Storage.Run) runs only here: when the page opens and the kept walk of that drive is a day old or more, or when
// Scan is pressed. Leaving the page stops it and nothing half-done is kept. It deletes nothing: buttons open the folder, the
// Recycle Bin, PC Care's temp clean-up (which asks first) or Windows' own Storage and Apps settings.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        Panel storagePage; DB storageCanvas;
        Storage.Scan storageScan; List<Storage.App> storageApps; string storageDrive = "", storageApp = "", storageNote = "";
        volatile bool storageBusy; Storage.Progress storageProg; long storageBin = -1;
        readonly List<Storage.Node> storageTrail = new List<Storage.Node>();   /* where the treemap is: the root, then each block gone into */
        bool storageAllApps; Rectangle storageLive = Rectangle.Empty;   /* the status line, repainted alone while a walk runs */

        Panel BuildStoragePage()
        {
            storagePage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            storageCanvas = new DB { Name = "storageCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            storageCanvas.Paint += delegate(object s, PaintEventArgs e)
            {
                Prep(e.Graphics); var sp = storageCanvas.AutoScrollPosition; e.Graphics.TranslateTransform(sp.X, sp.Y); Begin(storageCanvas);
                float x = 24 * S, y = 18 * S, w = storageCanvas.ClientSize.Width - 48 * S;
                y = Kit.Header(e.Graphics, x, y, w, "disk", "My storage", "Looked at when you open this page, at most once a day. Nothing is deleted for you.", "home") + 10 * S;
                y = PaintStorage(e.Graphics, x, y, w, sp); Need(storageCanvas, y + 16 * S);
            };
            Wire(storageCanvas); storagePage.Controls.Add(storageCanvas);
            return storagePage;
        }

        // ---------- opening and leaving the page
        void StorageShown()
        {
            if (storageDrive == "") storageDrive = System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "";   /* Windows' drive, first in the list anyway - no drive is asked on the window's thread */
            if (storageBusy) return;
            string drive = storageDrive;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var kept = storageScan != null && storageScan.Drive == drive ? storageScan : Storage.Kept(drive);   /* read off the window's thread */
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed || drive != storageDrive) return;
                        if (kept != null && kept != storageScan) { SetStorage(kept, storageApps); if (storageApps == null) LoadStorageApps(kept); }
                        if (tab == "storage" && !SelfTest.Running && Storage.Stale(kept, DateTime.Now)) StartStorage();   /* once a day, and only while the page is open */
                        if (tab == "storage") storageCanvas.Invalidate();
                    }));
                }
                catch (InvalidOperationException) { }
            });
        }
        void StorageHidden() { var p = storageProg; if (storageBusy && p != null) p.Stop = true; }   /* leaving stops the walk; nothing half-done is kept */
        void SetStorage(Storage.Scan s, List<Storage.App> apps)
        {
            storageScan = s; storageTrail.Clear(); if (s != null) storageTrail.Add(s.Root);
            storageApps = apps != null && s != null ? Storage.Fill(apps, s) : apps;
        }
        void LoadStorageApps(Storage.Scan s)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                var apps = Storage.InstalledApps(); var filled = Storage.Fill(apps, s); long bin = RecycleBytes(s.Drive);
                try { BeginInvoke((Action)(() => { if (storageScan == s) { storageApps = filled; storageBin = bin; if (tab == "storage") storageCanvas.Invalidate(); } })); } catch (InvalidOperationException) { }
            });
        }

        void StartStorage()
        {
            if (storageBusy || storageDrive == "") return;
            var p = new Storage.Progress(); storageProg = p; storageBusy = true; storageNote = ""; string drive = storageDrive;
            storageCanvas.Invalidate();
            new Thread(() =>
            {
                var bz = Busy.Begin(L.T("Looking at your storage"));
                Storage.Scan s = null; List<Storage.App> apps = null; long bin = -1;
                try
                {
                    apps = Storage.InstalledApps();
                    s = Storage.Run(drive, p, apps.Where(a => Storage.OwnFolder(a.Install)).Select(a => a.Install), TimeSpan.FromMinutes(10));
                    if (!p.Stop && Storage.Unreadable(s)) s = null;   /* the drive couldn't be read: nothing kept, the next visit tries again */
                    if (!p.Stop && s != null) { Storage.Keep(s); apps = Storage.Fill(apps, s); bin = RecycleBytes(drive); }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("storage: " + e.Message); s = null; }
                finally
                {
                    bz.End();
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            storageBusy = false;
                            if (p.Stop) storageNote = L.T("Stopped - nothing was kept. Scan again when you like.");
                            else if (s == null) storageNote = L.T("The scan stopped - try again");
                            else if (drive == storageDrive) { SetStorage(s, null); storageApps = apps; storageBin = bin; storageApp = ""; }
                            if (tab == "storage") storageCanvas.Invalidate();
                        }));
                    }
                    catch (InvalidOperationException) { storageBusy = false; }
                }
            }, 16 << 20) { IsBackground = true, Name = "storage", Priority = ThreadPriority.Lowest }.Start();   /* a big stack: the walk goes one call a folder level, and some trees are deep */
        }
        // once a second while a walk runs (OnTimer2): only the status line is repainted
        void StorageTick()
        {
            if (tab != "storage" || storageCanvas == null || !storageBusy) return;
            if (RedrawSpots(storageCanvas, "st.status")) return;   /* redraw hunt 13 Dec: the line alone, painted now - not the page under a clip */
            if (storageLive.IsEmpty) storageCanvas.Invalidate(); else storageCanvas.Invalidate(storageLive);
        }

        // the drives for the chips: looked up at most every 10 s (the page paints every second while a walk runs)
        List<System.IO.DriveInfo> storageDrives; DateTime storageDrivesAt;
        List<System.IO.DriveInfo> StorageDrives()
        {
            // hang hunt 13 Dec: the drives and their space are asked on a worker (a sleeping or failing USB disk answers slowly) -
            // the page paints the last answer and redraws when a new one arrives
            if ((storageDrives == null || (DateTime.UtcNow - storageDrivesAt).TotalSeconds > 10) && !storageDrivesBusy)
            {
                storageDrivesBusy = true; storageDrivesAt = DateTime.UtcNow;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    var l = Storage.Drives(); var room = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
                    foreach (var d in l) { var r = new long[2]; try { r[0] = d.TotalSize; r[1] = d.TotalFreeSpace; } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } room[d.Name] = r; }
                    try { BeginInvoke((Action)delegate { storageDrivesBusy = false; storageDrives = l; storageRoom = room; if (storageCanvas != null && tab == "storage") storageCanvas.Invalidate(); }); }
                    catch (InvalidOperationException) { storageDrivesBusy = false; }
                });
            }
            return storageDrives ?? new List<System.IO.DriveInfo>();
        }
        bool storageDrivesBusy;
        // a folder on a fixed disk of this PC (a mapped network letter or a disc can take a minute to answer while painting)
        static bool StorageLocalDisk(string path)
        {
            try { string root = System.IO.Path.GetPathRoot(path); return !string.IsNullOrEmpty(root) && new System.IO.DriveInfo(root).DriveType == System.IO.DriveType.Fixed; }
            catch (ArgumentException) { return false; }
        }
        // a drive's size and free space, asked of Windows with the list (every 10 s), not on every paint
        Dictionary<string, long[]> storageRoom = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        long[] StorageRoom(System.IO.DriveInfo d) { long[] r; return storageRoom.TryGetValue(d.Name, out r) ? r : new long[2]; }
        // ---------- the Recycle Bin of a drive (bytes), -1 when Windows doesn't say
        /* shellapi.h packs this to 1 byte in 32-bit Windows and leaves it at 8 in 64-bit: two shapes, the one this process needs */
        [StructLayout(LayoutKind.Sequential, Pack = 8)] struct RBINFO64 { public int cbSize; public long i64Size; public long i64NumItems; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct RBINFO32 { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int RB64(string root, ref RBINFO64 info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")] static extern int RB32(string root, ref RBINFO32 info);
        static long RecycleBytes(string drive)
        {
            try
            {
                if (IntPtr.Size == 8) { var i = new RBINFO64 { cbSize = Marshal.SizeOf(typeof(RBINFO64)) }; return RB64(drive, ref i) == 0 ? i.i64Size : -1; }
                var j = new RBINFO32 { cbSize = Marshal.SizeOf(typeof(RBINFO32)) }; return RB32(drive, ref j) == 0 ? j.i64Size : -1;
            }
            catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException || e is MarshalDirectiveException) return -1; throw; }
        }
        // a folder (or a file, selected in its folder) in Explorer - only a real, rooted path, never anything with a quote in it
        static void StorageOpen(string path, bool select)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || path.IndexOf('"') >= 0 || !System.IO.Path.IsPathRooted(path)) return;
                if (select ? !System.IO.File.Exists(path) : !System.IO.Directory.Exists(path)) { if (!select) return; path = System.IO.Path.GetDirectoryName(path); select = false; if (path == null || !System.IO.Directory.Exists(path)) return; }
                string p = path.Length > 3 ? path.TrimEnd('\\') : path;
                using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), (select ? "/select,\"" : "\"") + p + "\"") { UseShellExecute = false })) { }
            }
            catch (Exception e) { if (!(e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is System.IO.IOException || e is ArgumentException)) throw; Program.Log("storage open: " + e.Message); }
        }

        // ---------- the page
        // restrained: one accent at falling strength, grey for "everything else" and what it can't see
        static Color StorageTint(int rank) { return Kit.Mix(Theme.Blue, Theme.Card, Math.Min(0.78f, 0.08f + rank * 0.11f)); }
        static Color StorageText(int rank) { return rank <= 3 ? Theme.OnBlue : Theme.Ink; }

        float PaintStorage(Graphics g, float x, float y, float w, Point sp)
        {
            var s = storageScan; var now = DateTime.Now;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted))
            using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var rf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, Alignment = StringAlignment.Far })
            using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                // ---- the drives, and Scan / Stop
                string bl = storageBusy ? L.T("Stop") : L.T("Scan");
                float bw = g.MeasureString(bl, Draw.fBody).Width + 30 * S;
                var br = new RectangleF(x + w - bw, y, bw, 34 * S);
                Theme.Fill(g, br, 17 * S, storageBusy ? Theme.Card : Theme.Blue); if (storageBusy) Theme.Stroke(g, br, 17 * S, Theme.Line, 1);
                using (var tb = new SolidBrush(storageBusy ? Theme.Ink : Theme.OnBlue)) g.DrawString(bl, Draw.fBody, tb, br, cf);
                Act(storageCanvas, br, storageBusy ? (Action)delegate { var p = storageProg; if (p != null) p.Stop = true; } : StartStorage, bl);
                float cx = x;
                foreach (var d in StorageDrives())
                {
                    var room = StorageRoom(d); long tot = room[0], free = room[1];
                    string label = d.Name.TrimEnd('\\'), val = string.Format(L.T("{0} free"), Storage.Size(free));
                    float cw = Math.Max(150 * S, g.MeasureString(label + "  " + val, Draw.fSmall).Width + 34 * S);
                    if (cx + cw > br.X - 10 * S) break;
                    var chip = new RectangleF(cx, y, cw, 34 * S); bool on = string.Equals(d.Name, storageDrive, StringComparison.OrdinalIgnoreCase);
                    Theme.Fill(g, chip, 10 * S, on ? Kit.Soft("home") : Theme.Card); Theme.Stroke(g, chip, 10 * S, on ? Theme.BlueLine : Theme.Line2, 1);
                    Kit.Icon(g, "disk", new RectangleF(chip.X + 10 * S, chip.Y + 6 * S, 16 * S, 16 * S), on ? Theme.Blue : Theme.Muted);
                    g.DrawString(label, Draw.fBodyB, ink, chip.X + 30 * S, chip.Y + 5 * S);
                    g.DrawString(val, Draw.fSmall, sub, new RectangleF(chip.X + 30 * S + g.MeasureString(label, Draw.fBodyB).Width, chip.Y + 8 * S, cw, 18 * S), nf);
                    var bar = new RectangleF(chip.X + 10 * S, chip.Bottom - 7 * S, cw - 20 * S, 3 * S); Theme.Fill(g, bar, 1.5f * S, Theme.Track);
                    if (tot > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(2 * S, bar.Width * (float)((tot - free) / (double)tot)), bar.Height), 1.5f * S, free < tot / 10 ? Theme.Lv(1) : Theme.Blue);
                    string dn = d.Name;
                    if (!on && !storageBusy) Act(storageCanvas, chip, delegate { storageDrive = dn; storageScan = null; storageApps = null; storageTrail.Clear(); storageNote = ""; StorageShown(); storageCanvas.Invalidate(); }, label);
                    cx += cw + 8 * S;
                }
                y += 44 * S;

                // ---- the status line (alone repainted while scanning)
                string status;
                var pg = storageProg;
                if (storageBusy && pg != null) status = string.Format(L.T("Scanning... {0} files · {1} counted"), pg.Files.ToString("N0", CultureInfo.CurrentCulture), Storage.Size(pg.Bytes));
                else if (storageNote != "") status = storageNote;
                else if (s == null) status = L.T("Not scanned yet");
                else status = string.Format(L.T("Scanned {0} · {1} files in {2}"), s.At.Date == now.Date ? L.T("today") + " " + s.At.ToString("t", CultureInfo.CurrentCulture) : s.At.ToString("d MMM, t", CultureInfo.CurrentCulture),
                    s.Files.ToString("N0", CultureInfo.CurrentCulture), s.Secs >= 90 ? string.Format(L.T("{0} min"), ((int)Math.Round(s.Secs / 60)).ToString(CultureInfo.CurrentCulture)) : string.Format(L.T("{0} s"), ((int)Math.Max(1, s.Secs)).ToString(CultureInfo.CurrentCulture)))
                    + (s.Partial ? " · " + L.T("stopped at its 10-minute limit, so some folders are missing") : "");
                var sr = new RectangleF(x, y, w, 40 * S);
                storageLive = Rectangle.Round(new RectangleF(sr.X + sp.X - 2, sr.Y + sp.Y - 2, sr.Width + 4, sr.Height + 4));
                g.DrawString(status, Draw.fSmall, storageBusy ? ink : sub, new RectangleF(x, y, w, 20 * S), nf);
                if (storageBusy && pg != null) g.DrawString(pg.Now, Draw.fTiny, mut, new RectangleF(x, y + 20 * S, w, 16 * S), nf);
                if (storageBusy)
                {
                    // the walk's line repaints itself while it counts (only the count and the folder move; a finished walk redraws the page)
                    float lx = x, ly = y, lw = w;
                    LiveSpot(storageCanvas, "st.status", sr, storageCanvas.BackColor, gg =>
                    {
                        var p2 = storageProg; if (p2 == null) return;
                        using (var b1 = new SolidBrush(Theme.Ink)) using (var b2 = new SolidBrush(Theme.Muted)) using (var f2 = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                        {
                            gg.DrawString(string.Format(L.T("Scanning... {0} files · {1} counted"), p2.Files.ToString("N0", CultureInfo.CurrentCulture), Storage.Size(p2.Bytes)), Draw.fSmall, b1, new RectangleF(lx, ly, lw, 20 * S), f2);
                            gg.DrawString(p2.Now, Draw.fTiny, b2, new RectangleF(lx, ly + 20 * S, lw, 16 * S), f2);
                        }
                    });
                }
                y += 42 * S;

                if (s == null)
                {
                    var card = new RectangleF(x, y, w, 70 * S); Theme.Fill(g, card, 12 * S, Theme.Soft);
                    g.DrawString(storageBusy ? L.T("The first look takes a few minutes. You can use the rest of the app meanwhile.") : L.T("Press Scan to see what fills this drive."), Draw.fBody, sub, new RectangleF(card.X + 18 * S, card.Y + 14 * S, card.Width - 36 * S, card.Height - 20 * S));
                    return card.Bottom + 12 * S;
                }

                // ---- used, free, and what it couldn't see
                {
                    long used = s.Used, unseen = Math.Max(0, used - s.Counted);
                    var bar = new RectangleF(x, y + 26 * S, w, 10 * S); Theme.Fill(g, bar, 5 * S, Theme.Track);
                    if (s.Total > 0)
                    {
                        float fc = (float)Math.Min(1, s.Counted / (double)s.Total), fu = (float)Math.Min(1, used / (double)s.Total);
                        if (fu > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(5 * S, bar.Width * fu), bar.Height), 5 * S, Theme.Line2);
                        if (fc > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(5 * S, bar.Width * Math.Min(fc, fu > 0 ? fu : fc)), bar.Height), 5 * S, Theme.Blue);
                    }
                    string head = s.Total > 0 ? string.Format(L.T("{0} used of {1} · {2} free"), Storage.Size(used), Storage.Size(s.Total), Storage.Size(s.Free)) : string.Format(L.T("{0} counted"), Storage.Size(s.Counted));
                    g.DrawString(head, Draw.fBodyB, ink, x, y);
                    y = bar.Bottom + 8 * S;
                    string legend = string.Format(L.T("Blue: counted ({0})"), Storage.Size(s.Counted)) + (unseen > (1L << 28) ? "   " + string.Format(L.T("Grey: can't see ({0}) - Windows' own space and folders this account can't read"), Storage.Size(unseen)) : "");
                    g.DrawString(legend, Draw.fSmall, sub, new RectangleF(x, y, w, 20 * S), nf);
                    y += 24 * S;
                    if (s.BlockedCount > 0)
                    {
                        string bt = string.Format(s.BlockedCount == 1 ? L.T("Can't see 1 folder") : L.T("Can't see {0} folders"), s.BlockedCount.ToString("N0", CultureInfo.CurrentCulture)) + ": " + string.Join(", ", s.Blocked.Take(3)) + (s.BlockedCount > 3 ? " ..." : "");
                        g.DrawString(bt, Draw.fSmall, mut, new RectangleF(x, y, w, 20 * S), nf);
                        y += 24 * S;
                    }
                    y += 6 * S;
                }

                // ---- the two maps: the treemap (where) and the donut (what kind)
                bool side = w >= 760 * S; float mapW = side ? w * 0.62f : w, mapH = 280 * S;
                float yMap = y;
                y = PaintStorageTree(g, x, y, mapW, mapH, ink, sub, nf, cf);
                if (side) y = Math.Max(y, PaintStorageKinds(g, x + mapW + 20 * S, yMap, w - mapW - 20 * S, ink, sub, nf, rf));
                else y = PaintStorageKinds(g, x, y + 8 * S, w, ink, sub, nf, rf);
                y += 16 * S;

                // ---- where space can come back
                y = PaintStorageFree(g, x, y, w, s, ink, sub, mut, nf, rf);

                // ---- big files left alone, oldest first
                g.DrawString(L.T("Big files untouched for 6 months"), Draw.fHead, ink, x, y); y += 30 * S;
                if (s.Old.Count == 0) { g.DrawString(L.T("None over 100 MB - nothing forgotten here."), Draw.fSmall, sub, x, y); y += 30 * S; }
                else
                {
                    var olds = s.Old.Take(12).ToList(); long most = olds.Max(o => o.Bytes);
                    var card = new RectangleF(x, y, w, olds.Count * 44 * S + 8 * S); Kit.Box(g, card, 12 * S);
                    float ry = y + 4 * S;
                    foreach (var o in olds)
                    {
                        string name = System.IO.Path.GetFileName(o.Path), dir = System.IO.Path.GetDirectoryName(o.Path) ?? "";
                        var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 44 * S);
                        g.DrawString(name, Draw.fBody, ink, new RectangleF(row.X, row.Y + 5 * S, row.Width * 0.5f, 20 * S), nf);
                        g.DrawString(dir, Draw.fTiny, mut, new RectangleF(row.X, row.Y + 25 * S, row.Width * 0.5f, 16 * S), nf);
                        float vx = row.X + row.Width * 0.52f, vw = row.Width * 0.2f;
                        g.DrawString(Storage.Size(o.Bytes), Draw.fBody, ink, new RectangleF(vx, row.Y + 5 * S, vw, 20 * S), nf);
                        var mb = new RectangleF(vx, row.Y + 28 * S, vw - 12 * S, 4 * S); Theme.Fill(g, mb, 2 * S, Theme.Track); Theme.Fill(g, new RectangleF(mb.X, mb.Y, Math.Max(3 * S, mb.Width * o.Bytes / (float)most), mb.Height), 2 * S, Theme.Blue);
                        g.DrawString(string.Format(L.T("changed {0} ago"), Storage.Age(o.Modified, now)), Draw.fSmall, sub, new RectangleF(vx + vw, row.Y + 7 * S, row.Width * 0.18f, 20 * S), nf);
                        string op = L.T("Open folder"); float ow = g.MeasureString(op, Draw.fSmall).Width + 20 * S;
                        var ob = new RectangleF(row.Right - ow, row.Y + 8 * S, ow, 26 * S); Theme.Stroke(g, ob, 13 * S, Theme.Line2, 1);
                        using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(op, Draw.fSmall, lb, ob, cf);
                        string path = o.Path; Act(storageCanvas, ob, delegate { StorageOpen(path, true); }, op + " " + name);
                        ry += 44 * S;
                    }
                    y = card.Bottom + 6 * S;
                    g.DrawString(L.T("Oldest first, by when they were last changed. Look before you delete - some are worth keeping."), Draw.fSmall, mut, new RectangleF(x, y, w, 20 * S), nf);
                    y += 34 * S;
                }

                // ---- apps
                y = PaintStorageApps(g, x, y, w, s, ink, sub, mut, nf, rf, cf);

                string foot = L.T("Sizes are what the files hold. Links and junctions aren't followed, so nothing is counted twice.")
                    + (s.CloudOnly > 0 ? " " + string.Format(L.T("{0} in OneDrive is online only and takes no space here."), Storage.Size(s.CloudOnly)) : "")
                    + " " + L.T("Nothing leaves this PC.");
                float fh = Draw.Measure(foot, Draw.fSmall, (int)Math.Min(w, 900 * S)).Height;
                g.DrawString(foot, Draw.fSmall, mut, new RectangleF(x, y, Math.Min(w, 900 * S), fh + 4));
                return y + fh + 10 * S;
            }
        }

        float PaintStorageTree(Graphics g, float x, float y, float w, float h, Brush ink, Brush sub, StringFormat nf, StringFormat cf)
        {
            if (storageTrail.Count == 0 && storageScan != null) storageTrail.Add(storageScan.Root);
            var cur = storageTrail[storageTrail.Count - 1];
            // the trail: C: › Users › you (each part goes back there)
            float tx = x;
            for (int i = 0; i < storageTrail.Count; i++)
            {
                string nm = i == 0 ? storageTrail[0].Name.TrimEnd('\\') : storageTrail[i].Name;
                var f = i == storageTrail.Count - 1 ? Draw.fBodyB : Draw.fBody; float tw = g.MeasureString(nm, f).Width;
                if (i < storageTrail.Count - 1) { using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(nm, f, lb, tx, y); int back = i; Act(storageCanvas, new RectangleF(tx, y, tw, 22 * S), delegate { storageTrail.RemoveRange(back + 1, storageTrail.Count - back - 1); storageCanvas.Invalidate(); }, nm); }
                else g.DrawString(nm, f, ink, tx, y);
                tx += tw; if (i < storageTrail.Count - 1) { g.DrawString("›", Draw.fBody, sub, tx + 2 * S, y); tx += 16 * S; }
            }
            string total = Storage.Size(cur.Bytes); float tt = g.MeasureString(total, Draw.fSmall).Width;
            g.DrawString(total, Draw.fSmall, sub, x + w - tt, y + 3 * S);
            y += 28 * S;
            var area = new RectangleF(x, y, w, h);
            var kids = cur.Kids.Where(k => k.Bytes > 0).ToList();
            if (kids.Count == 0) { Theme.Fill(g, area, 10 * S, Theme.Soft); g.DrawString(cur.Blocked ? L.T("can't see") : L.T("nothing to show here"), Draw.fSmall, sub, area, cf); return area.Bottom + 6 * S; }
            var boxes = Storage.Squarify(kids.Select(k => k.Bytes).ToList(), area.X, area.Y, area.Width, area.Height);
            int rank = 0;
            foreach (var b in boxes.OrderByDescending(b => kids[b.Index].Bytes))
            {
                var k = kids[b.Index]; bool grey = k.Name == "" || k.Name == "*" || k.Blocked;
                var r = new RectangleF(b.X + 1.5f * S, b.Y + 1.5f * S, Math.Max(0, b.W - 3 * S), Math.Max(0, b.H - 3 * S));
                Color fill = grey ? Theme.Track : StorageTint(rank); Color txt = grey ? Theme.Sub : StorageText(rank);
                if (r.Width > 1 && r.Height > 1) Theme.Fill(g, r, Math.Min(6 * S, Math.Min(r.Width, r.Height) / 2), fill);
                string nm = k.Name == "" ? L.T("Files in this folder") : k.Name == "*" ? string.Format(L.T("{0} smaller folders"), k.Files.ToString(CultureInfo.CurrentCulture)) : k.Name;
                if (r.Width > 54 * S && r.Height > 34 * S)
                    using (var tb = new SolidBrush(txt))
                    {
                        g.DrawString(nm, Draw.fSmall, tb, new RectangleF(r.X + 7 * S, r.Y + 5 * S, r.Width - 12 * S, 18 * S), nf);
                        g.DrawString(k.Blocked ? L.T("can't see") : Storage.Size(k.Bytes), Draw.fTiny, tb, new RectangleF(r.X + 7 * S, r.Y + 22 * S, r.Width - 12 * S, 16 * S), nf);
                    }
                var kk = k; string label = nm + ", " + Storage.Size(k.Bytes);
                if (k.Name != "" && k.Name != "*" && k.Kids.Count > 0) Act(storageCanvas, r, delegate { storageTrail.Add(kk); storageCanvas.Invalidate(); }, label);
                else if (k.Name != "*") Act(storageCanvas, r, delegate { StorageOpen(kk.Path, false); }, label);
                if (!grey) rank++;
            }
            g.DrawString(L.T("Click a block to go in; a block with nothing more inside opens in Explorer."), Draw.fTiny, sub, new RectangleF(x, area.Bottom + 4 * S, w, 16 * S), nf);
            return area.Bottom + 24 * S;
        }

        float PaintStorageKinds(Graphics g, float x, float y, float w, Brush ink, Brush sub, StringFormat nf, StringFormat rf)
        {
            var s = storageScan;
            g.DrawString(L.T("Kinds of file"), Draw.fBodyB, ink, x, y); y += 28 * S;
            var all = Enumerable.Range(0, Storage.Kinds.Length).Where(i => s.TypeBytes[i] > 0).OrderByDescending(i => s.TypeBytes[i]).ToList();
            var top = all.Where(i => i != Storage.Kinds.Length - 1).Take(5).ToList();
            long rest = all.Where(i => !top.Contains(i)).Sum(i => s.TypeBytes[i]);
            var parts = top.Select(i => new { Name = L.T(Storage.Kinds[i]), Bytes = s.TypeBytes[i], Grey = false }).ToList();
            if (rest > 0) parts.Add(new { Name = L.T("Other"), Bytes = rest, Grey = true });
            long sum = parts.Sum(p => p.Bytes);
            float d = Math.Min(150 * S, w * 0.45f); var ring = new RectangleF(x, y, d, d);
            if (sum > 0)
            {
                float a = -90; int rank = 0;
                using (var pen = new Pen(Theme.Card, 2 * S))
                    foreach (var p in parts)
                    {
                        float sw = 360f * p.Bytes / sum; if (sw < 0.5f) { a += sw; continue; }
                        using (var b = new SolidBrush(p.Grey ? Theme.Track : StorageTint(rank))) g.FillPie(b, ring.X, ring.Y, ring.Width, ring.Height, a, sw);
                        g.DrawPie(pen, ring.X, ring.Y, ring.Width, ring.Height, a, sw); a += sw; if (!p.Grey) rank++;
                    }
                float hole = d * 0.58f; using (var hb = new SolidBrush(Theme.Card)) g.FillEllipse(hb, ring.X + (d - hole) / 2, ring.Y + (d - hole) / 2, hole, hole);
                using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(Storage.Size(sum), Draw.fBodyB, ink, ring, cf);
            }
            // the legend beside the ring (under it when narrow), each with its bar
            bool beside = w - d > 170 * S; float lx = beside ? ring.Right + 16 * S : x, ly = beside ? y : ring.Bottom + 12 * S, lw = beside ? w - d - 16 * S : w;
            int rk = 0;
            foreach (var p in parts)
            {
                using (var db = new SolidBrush(p.Grey ? Theme.Track : StorageTint(rk))) g.FillEllipse(db, lx, ly + 5 * S, 9 * S, 9 * S);
                g.DrawString(p.Name, Draw.fSmall, ink, new RectangleF(lx + 15 * S, ly, lw * 0.62f, 20 * S), nf);
                g.DrawString(Storage.Size(p.Bytes), Draw.fSmall, sub, new RectangleF(lx, ly, lw, 20 * S), rf);
                ly += 24 * S; if (!p.Grey) rk++;
            }
            return Math.Max(ring.Bottom, ly) + 8 * S;
        }

        float PaintStorageFree(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf)
        {
            g.DrawString(L.T("Where space can come back"), Draw.fHead, ink, x, y); y += 30 * S;
            long v;
            var rows = new List<object[]>();   /* glyph, title, size or -1, what it means, button, action */
            if (s.Places.TryGetValue("downloads", out v)) rows.Add(new object[] { "send", L.T("Downloads"), v, L.T("installers and files you've already used"), L.T("Open folder"), (Action)delegate { StorageOpen(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), false); } });
            if (storageBin >= 0) rows.Add(new object[] { "cabinet", L.T("Recycle Bin"), storageBin, L.T("deleted files still taking space"), L.T("Open"), (Action)delegate { SecFix("shell:RecycleBinFolder"); } });
            if (s.Places.TryGetValue("temp", out v)) rows.Add(new object[] { "clock", L.T("Temp files"), v, L.T("PC Care clears the ones older than a week, after asking"), L.T("PC Care"), (Action)delegate { tab = "care"; ShowTab(); SyncNav(); } });
            rows.Add(new object[] { "win", L.T("Windows clean-up"), -1L, L.T("update leftovers, thumbnails, old Windows files - Windows' own Storage settings"), L.T("Open"), (Action)delegate { SecFix("ms-settings:storagesense"); } });
            rows.Add(new object[] { "board", L.T("Apps you don't use"), -1L, L.T("uninstalling frees their install, cache and data"), L.T("Open"), (Action)delegate { SecFix("ms-settings:appsfeatures"); } });
            var card = new RectangleF(x, y, w, rows.Count * 50 * S + 8 * S); Kit.Box(g, card, 12 * S);
            float ry = y + 4 * S;
            using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                foreach (var r in rows)
                {
                    var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 50 * S);
                    Glyphs.Tile(g, (string)r[0], new RectangleF(row.X, row.Y + 10 * S, 30 * S, 30 * S), Theme.Blue, 8 * S);
                    float tx = row.X + 42 * S; long size = (long)r[2];
                    string op = (string)r[4]; float ow = g.MeasureString(op, Draw.fSmall).Width + 22 * S;
                    var ob = new RectangleF(row.Right - ow, row.Y + 12 * S, ow, 26 * S);
                    float vw = size >= 0 ? 90 * S : 0;
                    g.DrawString((string)r[1], Draw.fBody, ink, new RectangleF(tx, row.Y + 6 * S, ob.X - tx - vw - 10 * S, 20 * S), nf);
                    g.DrawString((string)r[3], Draw.fSmall, mut, new RectangleF(tx, row.Y + 26 * S, ob.X - tx - vw - 10 * S, 18 * S), nf);
                    if (size >= 0) g.DrawString(Storage.Size(size), Draw.fBodyB, size >= 1L << 30 ? ink : sub, new RectangleF(ob.X - vw - 10 * S, row.Y + 14 * S, vw, 20 * S), rf);
                    Theme.Stroke(g, ob, 13 * S, Theme.Line2, 1);
                    using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(op, Draw.fSmall, lb, ob, cf);
                    Act(storageCanvas, ob, (Action)r[5], op + " " + (string)r[1]);
                    ry += 50 * S;
                }
            return card.Bottom + 22 * S;
        }

        float PaintStorageApps(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf, StringFormat cf)
        {
            g.DrawString(L.T("Apps"), Draw.fHead, ink, x, y); y += 30 * S;
            var apps = storageApps;
            if (apps == null) { g.DrawString(L.T("Reading the list of installed apps..."), Draw.fSmall, sub, x, y); return y + 34 * S; }
            var shown = apps.Where(a => a.Known > 0).ToList();
            if (shown.Count == 0) { g.DrawString(L.T("Windows didn't list any installed apps this account can see."), Draw.fSmall, sub, x, y); return y + 34 * S; }
            int max = storageAllApps ? shown.Count : Math.Min(15, shown.Count);
            float c1 = w * 0.46f, cw = (w - c1 - 28 * S) / 3;
            g.DrawString(L.T("Install"), Draw.fSmall, mut, new RectangleF(x + 14 * S + c1, y, cw, 18 * S), rf);
            g.DrawString(L.T("Cache"), Draw.fSmall, mut, new RectangleF(x + 14 * S + c1 + cw, y, cw, 18 * S), rf);
            g.DrawString(L.T("Data"), Draw.fSmall, mut, new RectangleF(x + 14 * S + c1 + 2 * cw, y, cw, 18 * S), rf);
            y += 22 * S;
            long most = Math.Max(1, shown.Take(max).Max(a => a.Known));
            var open = shown.Take(max).FirstOrDefault(a => a.Name == storageApp);
            var card = new RectangleF(x, y, w, max * 44 * S + (open != null ? 52 * S : 0) + 8 * S); Kit.Box(g, card, 12 * S);
            float ry = y + 4 * S;
            foreach (var a in shown.Take(max))
            {
                var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 44 * S); bool isOpen = a == open;
                if (isOpen) Theme.Fill(g, new RectangleF(x + 4 * S, ry, w - 8 * S, 44 * S + 52 * S), 8 * S, Kit.Soft("home"));
                Kit.Icon(g, "app", new RectangleF(row.X, row.Y + 12 * S, 18 * S, 18 * S), Theme.Muted);
                g.DrawString(a.Name, Draw.fBody, ink, new RectangleF(row.X + 26 * S, row.Y + 5 * S, c1 - 30 * S, 20 * S), nf);
                g.DrawString(a.Publisher, Draw.fTiny, mut, new RectangleF(row.X + 26 * S, row.Y + 25 * S, c1 - 30 * S, 16 * S), nf);
                var kb = new RectangleF(row.X + 26 * S, row.Bottom - 5 * S, c1 - 40 * S, 3 * S); Theme.Fill(g, kb, 1.5f * S, Theme.Track); Theme.Fill(g, new RectangleF(kb.X, kb.Y, Math.Max(2 * S, kb.Width * a.Known / (float)most), kb.Height), 1.5f * S, Theme.Blue);
                string inst = a.Measured >= 0 ? Storage.Size(a.Measured) : a.RegKb > 0 ? string.Format(L.T("about {0}"), Storage.Size(a.RegKb * 1024)) : L.T("can't see");
                string cache = a.Cache >= 0 ? string.Format(L.T("about {0}"), Storage.Size(a.Cache)) : L.T("can't see");
                string data = a.Data >= 0 ? string.Format(L.T("about {0}"), Storage.Size(a.Data)) : L.T("can't see");
                g.DrawString(inst, Draw.fSmall, a.Measured >= 0 ? ink : sub, new RectangleF(row.X + c1, row.Y + 13 * S, cw, 20 * S), rf);
                g.DrawString(cache, Draw.fSmall, a.Cache >= 0 ? sub : mut, new RectangleF(row.X + c1 + cw, row.Y + 13 * S, cw, 20 * S), rf);
                g.DrawString(data, Draw.fSmall, a.Data >= 0 ? sub : mut, new RectangleF(row.X + c1 + 2 * cw, row.Y + 13 * S, cw, 20 * S), rf);
                string nm = a.Name; Act(storageCanvas, row, delegate { storageApp = storageApp == nm ? "" : nm; storageCanvas.Invalidate(); }, a.Name);
                ry += 44 * S;
                if (isOpen)
                {
                    float bx = row.X + 26 * S; var aa = a;
                    var btns = new List<KeyValuePair<string, Action>>();
                    if (a.Install != "" && !a.Install.StartsWith(@"\\", StringComparison.Ordinal) && StorageLocalDisk(a.Install) && System.IO.Directory.Exists(a.Install))   /* never a network path while painting: it can hang */ btns.Add(new KeyValuePair<string, Action>(L.T("Install folder"), delegate { StorageOpen(aa.Install, false); }));
                    if (a.DataPaths.Count > 0) btns.Add(new KeyValuePair<string, Action>(L.T("Data folder"), delegate { StorageOpen(aa.DataPaths[0], false); }));
                    btns.Add(new KeyValuePair<string, Action>(L.T("Uninstall in Windows"), delegate { SecFix("ms-settings:appsfeatures"); }));
                    foreach (var b in btns)
                    {
                        float bw = g.MeasureString(b.Key, Draw.fSmall).Width + 22 * S; var bb = new RectangleF(bx, ry + 10 * S, bw, 28 * S);
                        Theme.Fill(g, bb, 14 * S, Theme.Card); Theme.Stroke(g, bb, 14 * S, Theme.Line2, 1);
                        using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(b.Key, Draw.fSmall, lb, bb, cf);
                        Act(storageCanvas, bb, b.Value, b.Key + " " + a.Name); bx += bw + 8 * S;
                    }
                    ry += 52 * S;
                }
            }
            y = card.Bottom + 6 * S;
            g.DrawString(L.T("Install is counted exactly. Cache and data are the app's folders in AppData, matched by name - about, or \"can't see\" when none match."), Draw.fSmall, mut, new RectangleF(x, y, w, 20 * S), nf);
            y += 24 * S;
            if (shown.Count > 15)
            {
                string more = storageAllApps ? L.T("Show fewer") : string.Format(L.T("Show all {0}"), shown.Count.ToString(CultureInfo.CurrentCulture));
                float mw = g.MeasureString(more, Draw.fSmall).Width;
                using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(more, Draw.fSmall, lb, x, y);
                Act(storageCanvas, new RectangleF(x, y, mw, 20 * S), delegate { storageAllApps = !storageAllApps; storageCanvas.Invalidate(); }, more);
                y += 26 * S;
            }
            return y + 14 * S;
        }
    }
}
