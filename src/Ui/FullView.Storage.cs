// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My PC › My storage (12 Dec 2026, Adeeb's design: tools/design/1.1.8-ask-window-and-my-storage.md). One page: the drive's
// space, a treemap (click a block to go in), the kinds of file (donut; games, virtual machines and code by what they're
// for), how old your files are, where space can come back, big files left alone for half a year (oldest first) and one
// line for the apps - their own page, My apps (14 Dec), shows each app from this same walk.
// 14 Dec: the walk is the weekly drive check (DriveCheck.cs) - once a week while the PC is idle, or Scan now; the first look
// at a drive never checked starts when the page opens. What the check adds (fills up, what grew, cloud, leftovers, biggest
// folders, code and games) is painted in FullView.StorageCheck.cs. It deletes nothing: buttons open the folder, the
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
        Storage.Scan storageScan; List<Storage.App> storageApps; string storageDrive = "", storageNote = "";
        long storageBin = -1;
        readonly List<Storage.Node> storageTrail = new List<Storage.Node>();   /* where the treemap is: the root, then each block gone into */
        Rectangle storageLive = Rectangle.Empty;   /* the status line, repainted alone while a walk runs */

        Panel BuildStoragePage()
        {
            storagePage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            storageCanvas = new DB { Name = "storageCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            storageCanvas.Paint += delegate(object s, PaintEventArgs e)
            {
                Prep(e.Graphics); var sp = storageCanvas.AutoScrollPosition; e.Graphics.TranslateTransform(sp.X, sp.Y); Begin(storageCanvas);
                float x = 24 * S, y = 18 * S, w = storageCanvas.ClientSize.Width - 48 * S;
                y = Kit.Header(e.Graphics, x, y, w, "disk", "My storage", StorageWhen(Cfg.DriveWeekly, Cfg.SoftHour), "home") + 10 * S;   /* 21 Dec: the daily soft run walks it (DriveCheck.DailyDue) */
                y = PaintStorage(e.Graphics, x, y, w, sp); Need(storageCanvas, y + 16 * S);
            };
            Wire(storageCanvas); storagePage.Controls.Add(storageCanvas);
            if (!storageWired) { storageWired = true; DriveCheck.Finished += StorageCheckDone; FormClosed += delegate { DriveCheck.Finished -= StorageCheckDone; }; }
            return storagePage;
        }

        // ---------- opening and leaving the page
        // 1.1.9 (21 Dec, Adeeb: "my storage should also go in a soft run"): the page opens at once on the kept walk - walked by the
        // daily soft run while the PC was idle (DriveCheck.DailyDue) - and says when it was read; Check again walks in front of you.
        // Nothing kept: the first look starts (as before). Kept over a day and a half: shown, with its time in amber (22 Dec: not
        // walked again on opening - the daily soft run does that, or Check again)
        bool storageLooking;   /* the kept walk is being read in: the page says Reading..., never "Not checked yet" */
        void StorageShown()
        {
            if (storageDrive == "") storageDrive = System.IO.Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "";   /* Windows' drive, first in the list anyway - no drive is asked on the window's thread */
            string drive = storageDrive; storageLooking = storageScan == null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var kept = storageScan != null && storageScan.Drive == drive ? storageScan : Storage.Kept(drive);   /* read off the window's thread */
                if (kept != null) Storage.Opened(drive);   /* 19 Dec PC review: looked at - the 90 days of TidyTmp start again */
                bool partial = System.IO.File.Exists(Storage.PartialFor(drive));
                try { BeginInvoke((Action)(() => StorageApply(drive, kept, partial, tab == "storage"))); }
                catch (InvalidOperationException) { }
            });
        }
        // what opening does: 0 show the kept walk, 2 walk (nothing kept). partial: a walk stopped half way (the weekly check goes on with it)
        // auto: the automatic drive checks are on (22 Dec: with them off, only the button starts a walk)
        internal static int StoragePlan(DateTime keptAt, bool partial, bool auto) { return auto && keptAt == DateTime.MinValue && !partial ? 2 : 0; }
        internal void StorageApply(string drive, Storage.Scan kept, bool partial, bool onPage)
        {
            if (IsDisposed || drive != storageDrive) return; storageLooking = false;
            if (kept != null && kept != storageScan) { SetStorage(kept, storageApps); if (storageApps == null && !PageKeep.Testing) LoadStorageApps(kept); }
            else if (kept != null && !PageKeep.Testing) RefreshBin(kept);   /* hunt 19 H2-18: the Recycle Bin is asked again on every visit - it may have been emptied */
            int plan = StoragePlan(kept == null ? DateTime.MinValue : kept.At, partial, Cfg.DriveWeekly);
            if (onPage && plan != 0 && (!SelfTest.Running || PageKeep.Testing) && !storageBusy) StartStorage();
            if (tab == "storage") storageCanvas.Invalidate();
        }
        // the self-test (PageKeep.Testing on: nothing is walked): My storage opens on a kept walk without walking, says when it was
        // read, draws Check again - and Check again starts a fresh walk. An old kept walk is shown too, never walked again by itself
        internal string StorageKeptCheck(Storage.Scan kept)
        {
            var bad = new List<string>(); Func<int> n = () => PageKeep.AskedCount("storage");
            string was = storageDrive; storageDrive = kept.Drive; storageScan = null; storageApps = new List<Storage.App>();
            try
            {
                int a0 = n(); StorageApply(kept.Drive, kept, false, true);
                if (storageScan != kept) bad.Add("the kept walk wasn't shown");
                if (n() != a0) bad.Add("opened on a fresh kept walk and still walked the drive");
                storageCanvas.Size = new Size(1100, 900); keptShown.Remove(storageCanvas.Name);
                try { using (var b = new Bitmap(1100, 900)) storageCanvas.DrawToBitmap(b, new Rectangle(0, 0, 1100, 900)); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add("the page didn't paint - " + e.GetType().Name + " " + e.Message); }
                if (KeptText(kept.At, false, DateTime.Now) == "") bad.Add("the read time isn't said");
                Action rf; if (!keptShown.TryGetValue(storageCanvas.Name, out rf)) bad.Add("no Check again button");
                else if (!storageBusy) { int b0 = n(); rf(); if (n() != b0 + 1) bad.Add("Check again didn't start a fresh walk"); }
                var old = new Storage.Scan { Drive = kept.Drive, At = DateTime.Now.AddHours(-40), Root = kept.Root }; int o0 = n();
                if (!storageBusy) { StorageApply(kept.Drive, old, false, true); if (n() != o0) bad.Add("a walk 40 h old was walked again on opening"); if (storageScan != old) bad.Add("a walk 40 h old wasn't shown"); }
                if (StoragePlan(DateTime.MinValue, false, true) != 2 || StoragePlan(DateTime.MinValue, false, false) != 0 || StoragePlan(DateTime.Now.AddHours(-3), false, true) != 0 || StoragePlan(DateTime.Now.AddDays(-9), false, true) != 0 || StoragePlan(DateTime.MinValue, true, true) != 0) bad.Add("the opening plan");
            }
            finally { storageDrive = was; storageScan = null; storageApps = null; storageTrail.Clear(); }
            return string.Join("; ", bad);
        }
        void StorageHidden() { }   /* 14 Dec: a check goes on when you leave the page - it's slow and light, and Stop is on its line */
        void SetStorage(Storage.Scan s, List<Storage.App> apps)
        {
            storageScan = s; storageTrail.Clear(); if (s != null) storageTrail.Add(s.Root);
            storageApps = apps != null && s != null ? Storage.Fill(apps, s) : apps;
        }
        void LoadStorageApps(Storage.Scan s)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                /* 22 Dec: the soft run's kept list first - every app and its size takes much longer than the page may wait */
                try { var ka = PageKeep.Unrow<PageKeep.Apps>(PageKeep.Kept("apps")); if (ka != null && ka.List.Count > 0) { var early = Storage.Fill(ka.List, s); BeginInvoke((Action)(() => { if (storageScan == s && storageApps == null) { storageApps = early; if (tab == "storage") storageCanvas.Invalidate(); } })); } } catch (InvalidOperationException) { }
                var apps = Storage.InstalledApps(); var filled = Storage.Fill(apps, s); long bin = RecycleBytes(s.Drive);
                try { BeginInvoke((Action)(() => { if (storageScan == s) { storageApps = filled; storageBin = bin; if (tab == "storage") storageCanvas.Invalidate(); } })); } catch (InvalidOperationException) { }
            });
        }

        void RefreshBin(Storage.Scan s)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                long bin = RecycleBytes(s.Drive);
                try { BeginInvoke((Action)(() => { if (storageScan == s && bin != storageBin) { storageBin = bin; if (tab == "storage") storageCanvas.Invalidate(); } })); } catch (InvalidOperationException) { }
            });
        }
        void StartStorage()
        {
            if (storageBusy || storageDrive == "") return;
            storageNote = "";
            if (PageKeep.Testing) { PageKeep.Asked("storage"); return; }   /* the self-test: counted, nothing walked */
            if (!DriveCheck.Start(storageDrive, true)) return;
            if (storageCanvas != null) storageCanvas.Invalidate();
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
                    var l = Storage.Drives(true); var room = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
                    var cloud = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var d in l) { var r = new long[2]; try { r[0] = d.TotalSize; r[1] = d.AvailableFreeSpace; } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } room[d.Name] = r; if (Storage.CloudDrive(d)) { cloud.Add(d.Name); string lb = Storage.DriveLabel(d); if (lb != "") labels[d.Name] = lb; } }
                    try { BeginInvoke((Action)delegate { storageDrivesBusy = false; storageDrives = l; storageRoom = room; storageCloud = cloud; storageLabel = labels; if (storageCanvas != null && tab == "storage") storageCanvas.Invalidate(); }); }
                    catch (InvalidOperationException) { storageDrivesBusy = false; }
                });
            }
            return storageDrives ?? new List<System.IO.DriveInfo>();
        }
        bool storageDrivesBusy;
        // a folder on a fixed disk of this PC (a mapped network letter or a disc can take a minute to answer while painting)
        internal static bool StorageLocalDisk(string path)
        {
            try { string root = System.IO.Path.GetPathRoot(path); return !string.IsNullOrEmpty(root) && (new System.IO.DriveInfo(root).DriveType == System.IO.DriveType.Fixed || new System.IO.DriveInfo(root).DriveType == System.IO.DriveType.Removable); }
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
            storageCol = new RectangleF(x, 0, w, 1); storageRtl = L.IsRtl;   /* 19 Dec PC review (Arabic): the page is placed left to right, then mirrored in this column (SM) */
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted))
            using (var nf = SFmt(StringAlignment.Near))   /* in Arabic: right to left, Near is the right edge, Far the left */
            using (var rf = SFmt(StringAlignment.Far))
            using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | (storageRtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter })
            {
                // ---- 14 Dec: when it was checked, Scan now / Stop; then the drives
                y = PaintStorageCheckLine(g, x, y, w, sp);
                y = PaintStorageChips(g, x, y, w, ink, sub, nf);

                if (s == null)
                {
                    var card = new RectangleF(x, y, w, 70 * S); Theme.Fill(g, card, 12 * S, Theme.Soft);
                    g.DrawString(storageLooking ? L.T("Reading...") : storageBusy ? L.T("The first look can take 20 minutes or more on a full drive. You can use the rest of the app meanwhile.") : L.T("Press Scan now to see what fills this drive."), Draw.fBody, sub, new RectangleF(card.X + 18 * S, card.Y + 14 * S, card.Width - 36 * S, card.Height - 20 * S), WrapFmt());
                    return card.Bottom + 12 * S;
                }

                // ---- 21 Dec (Adeeb: "the ready view leads with what changed and anything amber or red"): low free space, then what grew
                y = PaintStorageLow(g, x, y, w, s);
                y = PaintStorageGrew(g, x, y, w, s, ink, sub, mut, nf, rf);

                // ---- used, free, and what it couldn't see
                // 19 Dec PC review (Arabic): read from the right - the bars fill from the right, sizes stay one piece (L.F / L.Iso)
                bool rtl = L.IsRtl;
                using (var hnf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter })
                {
                    long used = s.Used, unseen = Math.Max(0, used - s.Counted);
                    var bar = new RectangleF(x, y + 26 * S, w, 10 * S); Theme.Fill(g, bar, 5 * S, Theme.Track);
                    if (s.Total > 0)
                    {
                        float fc = (float)Math.Min(1, s.Counted / (double)s.Total), fu = (float)Math.Min(1, used / (double)s.Total);
                        float wu = Math.Max(5 * S, bar.Width * fu), wc = Math.Max(5 * S, bar.Width * Math.Min(fc, fu > 0 ? fu : fc));
                        if (fu > 0) Theme.Fill(g, new RectangleF(rtl ? bar.Right - wu : bar.X, bar.Y, wu, bar.Height), 5 * S, Theme.Line2);
                        if (fc > 0) Theme.Fill(g, new RectangleF(rtl ? bar.Right - wc : bar.X, bar.Y, wc, bar.Height), 5 * S, Theme.Blue);
                    }
                    /* 19 Dec PC review: these are the check's numbers (the chips above are today's) - its day is said when it wasn't today */
                    string head = (s.Total > 0 ? L.F("{0} used of {1} · {2} free", Storage.Size(used), Storage.Size(s.Total), Storage.Size(s.Free)) : L.F("{0} counted", Storage.Size(s.Counted))) + CheckDay(s.At, now);
                    g.DrawString(head, Draw.fBodyB, ink, new RectangleF(x, y, w, 24 * S), hnf);
                    y = bar.Bottom + 8 * S;
                    string legend = (s.Total > 0 && s.Counted > used + used / 100 ? L.F("Blue: counted ({0}) - more than is used, because some files have several names and are counted under each", Storage.Size(s.Counted)) : L.F("Blue: counted ({0})", Storage.Size(s.Counted))) + (unseen > 0 ? "   " + L.F("Grey: can't see ({0}) - Windows' own space, file-system overhead and folders this account can't read", Storage.Size(unseen)) : "");   /* 19 Dec (H2-22): always said when there is grey, and what it holds */
                    g.DrawString(legend, Draw.fSmall, sub, new RectangleF(x, y, w, 20 * S), hnf);
                    y += 24 * S;
                    if (s.BlockedCount > 0)
                    {
                        string bt = string.Format(s.BlockedCount == 1 ? L.T("Can't see 1 folder") : L.T("Can't see {0} folders"), s.BlockedCount.ToString("N0", CultureInfo.CurrentCulture)) + ": " + string.Join(", ", s.Blocked.Take(3).Select(b => L.Iso(b))) + (s.BlockedCount > 3 ? " ..." : "");
                        g.DrawString(bt, Draw.fSmall, mut, new RectangleF(x, y, w, 20 * S), hnf);
                        y += 24 * S;
                    }
                    y += 6 * S;
                }

                // ---- 14 Dec: from the checks - when it fills up (what grew is on top, 21 Dec)
                y = PaintStorageFill(g, x, y, w, s, ink, sub, mut);

                // ---- the two maps: the treemap (where) and the donut (what kind)
                bool side = w >= 760 * S; float mapW = side ? w * 0.62f : w, mapH = 280 * S;
                float yMap = y;
                y = PaintStorageTree(g, x, y, mapW, mapH, ink, sub, nf, cf);
                if (side) y = Math.Max(y, PaintStorageKinds(g, x + mapW + 20 * S, yMap, w - mapW - 20 * S, ink, sub, nf, rf));
                else y = PaintStorageKinds(g, x, y + 8 * S, w, ink, sub, nf, rf);
                y += 16 * S;

                // ---- how old your files are (not Windows' or installed programs')
                y = PaintStorageAges(g, x, y, w, s, ink, sub, mut, nf, rf);

                // ---- where space can come back
                y = PaintStorageFree(g, x, y, w, s, ink, sub, mut, nf, rf);

                // ---- 14 Dec: cloud folders, leftovers of removed apps, the biggest folders, code and games
                y = PaintStorageCloud(g, x, y, w, s, ink, sub, mut, nf, rf);
                y = PaintStorageLeftovers(g, x, y, w, s, ink, sub, mut, nf, rf);
                y = PaintStorageBiggest(g, x, y, w, s, ink, sub, mut, nf, rf);
                y = PaintStoragePiles(g, x, y, w, s, ink, sub, mut, nf, rf);

                // ---- big files left alone, oldest first
                SPut(g, L.T("Big files not changed for 6 months"), Draw.fHead, ink, x, y); y += 30 * S;
                if (s.Old.Count == 0) { SPut(g, L.T("None over 100 MB - nothing forgotten here."), Draw.fSmall, sub, x, y); y += 30 * S; }
                else
                {
                    var olds = s.Old.Take(12).ToList(); long most = olds.Max(o => o.Bytes);
                    var card = new RectangleF(x, y, w, olds.Count * 44 * S + 8 * S); Kit.Box(g, card, 12 * S);
                    float ry = y + 4 * S;
                    foreach (var o in olds)
                    {
                        string name = Program.Plain(System.IO.Path.GetFileName(o.Path)), dir = Program.Plain(System.IO.Path.GetDirectoryName(o.Path) ?? "");   /* 19 Dec (T13-6): drawn as it is - no right-to-left override making one name look like another */
                        var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 44 * S);
                        g.DrawString(SI(name), Draw.fBody, ink, SM(new RectangleF(row.X, row.Y + 5 * S, row.Width * 0.45f, 20 * S)), nf);
                        using (var pf = PathFmt()) g.DrawString(dir, Draw.fTiny, mut, SM(new RectangleF(row.X, row.Y + 25 * S, row.Width * 0.45f, 16 * S)), pf);   /* the middle goes: the drive and the last folder both stay */
                        float vx = row.X + row.Width * 0.47f, vw = row.Width * 0.15f;   /* narrower bar so the date fits ("changed a ye..." at 1024 px, 14 Dec) */
                        g.DrawString(SI(Storage.Size(o.Bytes)), Draw.fBody, ink, SM(new RectangleF(vx, row.Y + 5 * S, vw, 20 * S)), nf);
                        var mb = new RectangleF(vx, row.Y + 28 * S, vw - 12 * S, 4 * S); Theme.Fill(g, SM(mb), 2 * S, Theme.Track); Theme.Fill(g, SM(new RectangleF(mb.X, mb.Y, Math.Max(3 * S, mb.Width * o.Bytes / (float)most), mb.Height)), 2 * S, Theme.Blue);
                        string op = L.T("Open folder"); float ow = g.MeasureString(op, Draw.fSmall).Width + 20 * S;
                        RectangleF obL = new RectangleF(row.Right - ow, row.Y + 8 * S, ow, 26 * S), ob = SM(obL);
                        g.DrawString(string.Format(L.T("changed {0} ago"), Storage.Age(o.Modified, now)), Draw.fSmall, sub, SM(new RectangleF(vx + vw, row.Y + 11 * S, Math.Max(10 * S, obL.X - vx - vw - 8 * S), 20 * S)), nf);   /* ends before the button (seen overlapping at 1024 px, 14 Dec) */ Theme.Stroke(g, ob, 13 * S, Theme.Line2, 1);
                        using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(op, Draw.fSmall, lb, ob, cf);
                        string path = o.Path; Act(storageCanvas, ob, delegate { StorageOpen(path, true); }, op + " " + name);
                        ry += 44 * S;
                    }
                    y = card.Bottom + 6 * S;
                    g.DrawString(L.T("Oldest first, by when they were last changed. Look before you delete - some are worth keeping."), Draw.fSmall, mut, SM(new RectangleF(x, y, w, 20 * S)), nf);
                    y += 34 * S;
                }

                // ---- apps: one line, their own page
                y = PaintStorageAppsLine(g, x, y, w, ink, sub, cf);

                string foot = L.T("Sizes are what the files hold. Links and junctions aren't followed.")
                    /* hunt 19 H2-5: what was found under another name (hard links in Windows), counted once - now said */
                    + (s.Shared > 0 ? " " + L.F("{0} in Windows is the same files under a second name, counted once.", Storage.Size(s.Shared)) : "")
                    + (s.CloudOnly > 0 ? " " + L.F("{0} is online only (cloud) and takes no space here.", Storage.Size(s.CloudOnly)) : "")
                    + (s.Lean ? " " + L.T("Memory ran short during the check, so fewer folders are listed; the totals are complete.") : "")
                    + " " + L.T("Nothing leaves this PC.");
                float fh = Draw.Measure(foot, Draw.fSmall, (int)Math.Min(w, 900 * S)).Height;
                g.DrawString(foot, Draw.fSmall, mut, SM(new RectangleF(x, y, Math.Min(w, 900 * S), fh + 4)), WrapFmt());
                return y + fh + 10 * S;
            }
        }

        // back to the crumb at index back - only while the trail still has that crumb there (a finished walk resets it to one)
        internal static bool TrailBack(List<Storage.Node> trail, int back, Storage.Node at)
        {
            if (back < 0 || trail.Count <= back + 1 || trail[back] != at) return false;
            trail.RemoveRange(back + 1, trail.Count - back - 1); return true;
        }
        float PaintStorageTree(Graphics g, float x, float y, float w, float h, Brush ink, Brush sub, StringFormat nf, StringFormat cf)
        {
            if (storageTrail.Count == 0 && storageScan != null) storageTrail.Add(storageScan.Root);
            var cur = storageTrail[storageTrail.Count - 1];
            // the trail: C: › Users › you (each part goes back there)
            float tx = x;
            /* 19 Dec (H2-40): the trail fits beside the total - long names are cut, and the middle folds into "…" when it's still too wide */
            string totalT = Storage.Size(cur.Bytes); float room = w - g.MeasureString(totalT, Draw.fSmall).Width - 16 * S;
            Func<int, string> tname = j => Draw.Trunc(Program.Plain(j == 0 ? storageTrail[0].Name.TrimEnd('\\') : storageTrail[j].Name), 28);
            Func<int, float> twid = j => g.MeasureString(tname(j), j == storageTrail.Count - 1 ? Draw.fBodyB : Draw.fBody).Width + 16 * S;
            int skipFrom = 1, skipTo = 0;   /* parts skipFrom..skipTo are shown as one "…" */
            float full = Enumerable.Range(0, storageTrail.Count).Sum(j => twid(j));
            while (full > room && skipTo < storageTrail.Count - 2) { skipTo++; full -= twid(skipTo); if (skipTo == 1) full += g.MeasureString("…", Draw.fBody).Width + 16 * S; }
            for (int i = 0; i < storageTrail.Count; i++)
            {
                if (i >= skipFrom && i <= skipTo) { if (i == skipFrom) { SPut(g, storageRtl ? "… ‹" : "… ›", Draw.fBody, sub, tx, y); tx += g.MeasureString("… ›", Draw.fBody).Width + 4 * S; } continue; }
                string nm = tname(i);
                var f = i == storageTrail.Count - 1 ? Draw.fBodyB : Draw.fBody; float tw = g.MeasureString(nm, f).Width;
                if (i < storageTrail.Count - 1) { using (var lb = new SolidBrush(Theme.BlueText)) SPut(g, nm, f, lb, tx, y); int back = i; var at = storageTrail[i]; Act(storageCanvas, SM(new RectangleF(tx, y, tw, 22 * S)), delegate { TrailBack(storageTrail, back, at); storageCanvas.Invalidate(); }, nm); }   /* 19 Dec PC review: a walk that finished before the repaint reset the trail - a stale crumb does nothing, never throws */
                else SPut(g, nm, f, ink, tx, y);
                tx += tw; if (i < storageTrail.Count - 1) { SPut(g, storageRtl ? "‹" : "›", Draw.fBody, sub, tx + 2 * S, y); tx += 16 * S; }   /* 19 Dec PC review (Arabic): the trail runs from the right, its arrows point left */
            }
            string total = Storage.Size(cur.Bytes); float tt = g.MeasureString(total, Draw.fSmall).Width;
            SPut(g, total, Draw.fSmall, sub, x + w - tt, y + 3 * S);
            y += 28 * S;
            var area = new RectangleF(x, y, w, h);
            var kids = cur.Kids.Where(k => k.Bytes > 0).ToList();
            if (kids.Count == 0) { Theme.Fill(g, SM(area), 10 * S, Theme.Soft); g.DrawString(cur.Blocked ? L.T("can't see") : L.T("nothing to show here"), Draw.fSmall, sub, SM(area), cf); return area.Bottom + 6 * S; }
            var boxes = Storage.Squarify(kids.Select(k => k.Bytes).ToList(), area.X, area.Y, area.Width, area.Height);
            int rank = 0;
            foreach (var b in boxes.OrderByDescending(b => kids[b.Index].Bytes))
            {
                var k = kids[b.Index]; bool grey = k.Name == "" || k.Name == "*" || k.Blocked;
                var r = SM(new RectangleF(b.X + 1.5f * S, b.Y + 1.5f * S, Math.Max(0, b.W - 3 * S), Math.Max(0, b.H - 3 * S)));   /* 19 Dec PC review (Arabic): the biggest block top right */
                Color fill = grey ? Theme.Track : StorageTint(rank); Color txt = grey ? Theme.Sub : StorageText(rank);
                if (r.Width < 6 * S || r.Height < 6 * S) continue;   /* 19 Dec (H2-35): a sliver too small to see or label isn't a click target either */
                Theme.Fill(g, r, Math.Min(6 * S, Math.Min(r.Width, r.Height) / 2), fill);
                string nm = k.Name == "" ? L.T("Files in this folder") : k.Name == "*" ? string.Format(L.T("{0} smaller folders"), k.Files.ToString(CultureInfo.CurrentCulture)) : SI(Program.Plain(k.Name));
                if (r.Width > 54 * S && r.Height > 34 * S)
                    using (var tb = new SolidBrush(txt))
                    {
                        g.DrawString(nm, Draw.fSmall, tb, new RectangleF(r.X + 7 * S, r.Y + 5 * S, r.Width - 12 * S, 18 * S), nf);
                        g.DrawString(k.Blocked ? SI("≥ " + Storage.Size(k.Bytes)) + " · " + L.T("can't see") : SI(Storage.Size(k.Bytes)), Draw.fTiny, tb,   /* 19 Dec (H2-26): part of it couldn't be read - at least this much */ new RectangleF(r.X + 7 * S, r.Y + 22 * S, r.Width - 12 * S, 16 * S), nf);
                    }
                var kk = k; string label = nm + ", " + Storage.Size(k.Bytes);
                if (k.Name != "" && k.Name != "*" && k.Kids.Count > 0) Act(storageCanvas, r, delegate { if (storageTrail.Count > 0 && storageTrail[storageTrail.Count - 1] == cur) storageTrail.Add(kk); storageCanvas.Invalidate(); }, label);   /* 19 Dec PC review: a block of the walk before never goes into the new one's trail */
                else if (k.Name != "*") Act(storageCanvas, r, delegate { StorageOpen(kk.Path, false); }, label);
                if (!grey) rank++;
            }
            int hidden = cur.Kids.Count(k => k.Bytes == 0 && k.Blocked);   /* 19 Dec (H2-26): folders that couldn't be read at all have no size, so no block - said under the map */
            g.DrawString(L.T("Click a block to go in; a block with nothing more inside opens in Explorer.") + (hidden > 0 ? "  " + string.Format(L.T("{0} folders here can't be seen."), hidden) : ""), Draw.fTiny, sub, SM(new RectangleF(x, area.Bottom + 4 * S, w, 16 * S)), nf);
            return area.Bottom + 24 * S;
        }

        float PaintStorageKinds(Graphics g, float x, float y, float w, Brush ink, Brush sub, StringFormat nf, StringFormat rf)
        {
            var s = storageScan;
            SPut(g, L.T("Kinds of file"), Draw.fBodyB, ink, x, y); y += 28 * S;
            var all = Enumerable.Range(0, Storage.Kinds.Length).Where(i => s.TypeBytes[i] > 0).OrderByDescending(i => s.TypeBytes[i]).ToList();
            var top = all.Where(i => i != Storage.Kinds.Length - 1).Take(5).ToList();
            long rest = all.Where(i => !top.Contains(i)).Sum(i => s.TypeBytes[i]);
            var parts = top.Select(i => new { Name = L.T(Storage.Kinds[i]), Bytes = s.TypeBytes[i], Grey = false }).ToList();
            if (rest > 0) parts.Add(new { Name = L.T("Other"), Bytes = rest, Grey = true });
            long sum = parts.Sum(p => p.Bytes);
            float d = Math.Min(150 * S, w * 0.45f); RectangleF ringL = new RectangleF(x, y, d, d), ring = SM(ringL);   /* ringL: where it sits left to right, for the legend */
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
                using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {   /* 19 Dec (H2-27): the centre says what it is - the files counted, not the drive's used space */
                    var c1 = new RectangleF(ring.X, ring.Y, ring.Width, ring.Height - 14 * S); g.DrawString(SI(Storage.Size(sum)), Draw.fBodyB, ink, c1, cf);
                    g.DrawString(L.T("counted"), Draw.fTiny, sub, new RectangleF(ring.X, ring.Y + ring.Height / 2 + 4 * S, ring.Width, 16 * S), cf);
                }
            }
            // the legend beside the ring (under it when narrow), each with its bar
            bool beside = w - d > 170 * S; float lx = beside ? ringL.Right + 16 * S : x, ly = beside ? y : ringL.Bottom + 12 * S, lw = beside ? w - d - 16 * S : w;
            int rk = 0;
            foreach (var p in parts)
            {
                using (var db = new SolidBrush(p.Grey ? Theme.Track : StorageTint(rk))) g.FillEllipse(db, SM(new RectangleF(lx, ly + 5 * S, 9 * S, 9 * S)));
                g.DrawString(Program.Plain(p.Name), Draw.fSmall, ink, SM(new RectangleF(lx + 15 * S, ly, lw * 0.62f, 20 * S)), nf);
                g.DrawString(SI(Storage.Size(p.Bytes)), Draw.fSmall, sub, SM(new RectangleF(lx, ly, lw, 20 * S)), rf);
                ly += 24 * S; if (!p.Grey) rk++;
            }
            return Math.Max(ring.Bottom, ly) + 8 * S;
        }

        float PaintStorageFree(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf)
        {
            SPut(g, L.T("Where space can come back"), Draw.fHead, ink, x, y); y += 30 * S;
            long v;
            var rows = new List<object[]>();   /* glyph, title, size or -1, what it means, button, action */
            if (s.Places.TryGetValue("downloads", out v)) rows.Add(new object[] { "send", L.T("Downloads"), v, L.T("the whole folder - check what you still need"), L.T("Open folder"), (Action)delegate { StorageOpen(Remote.DownloadsDir(), false); } });   /* hunt 19 H2-10/H2-20 */
            if (storageBin >= 0) rows.Add(new object[] { "cabinet", L.T("Recycle Bin"), storageBin, L.T("deleted files still taking space"), L.T("Open"), (Action)delegate { SecFix("shell:RecycleBinFolder"); } });
            long tempOld; bool hasOld = s.Places.TryGetValue("tempold", out tempOld);   /* hunt 19 H2-20: what PC Care would clear, not every temp file */
            if (s.Places.TryGetValue("temp", out v)) rows.Add(new object[] { "clock", L.T("Temp files"), hasOld ? tempOld : v, hasOld ? L.F("older than a week, of {0} in all - PC Care clears these, after asking", Storage.Size(v)) : L.T("PC Care clears the ones older than a week, after asking"), L.T("PC Care"), (Action)delegate { tab = "care"; ShowTab(); SyncNav(); } });
            rows.Add(new object[] { "win", L.T("Windows clean-up"), -1L, L.T("update leftovers, thumbnails, old Windows files - Windows' own Storage settings"), L.T("Open"), (Action)delegate { SecFix("ms-settings:storagesense"); } });
            rows.Add(new object[] { "board", L.T("Apps you don't use"), -1L, L.T("uninstalling frees their install, cache and data"), L.T("My apps"), (Action)delegate { tab = "apps"; ShowTab(); SyncNav(); } });
            var card = new RectangleF(x, y, w, rows.Count * 50 * S + 8 * S); Kit.Box(g, card, 12 * S);
            float ry = y + 4 * S;
            using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                foreach (var r in rows)
                {
                    var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 50 * S);
                    Glyphs.Tile(g, (string)r[0], SM(new RectangleF(row.X, row.Y + 10 * S, 30 * S, 30 * S)), Theme.Blue, 8 * S);
                    float tx = row.X + 42 * S; long size = (long)r[2];
                    string op = (string)r[4]; float ow = g.MeasureString(op, Draw.fSmall).Width + 22 * S;
                    RectangleF obL = new RectangleF(row.Right - ow, row.Y + 12 * S, ow, 26 * S), ob = SM(obL);   /* obL: left to right, for the pieces beside it */
                    float vw = size >= 0 ? 90 * S : 0;
                    g.DrawString((string)r[1], Draw.fBody, ink, SM(new RectangleF(tx, row.Y + 6 * S, obL.X - tx - vw - 10 * S, 20 * S)), nf);
                    g.DrawString((string)r[3], Draw.fSmall, mut, SM(new RectangleF(tx, row.Y + 26 * S, obL.X - tx - vw - 10 * S, 18 * S)), nf);
                    if (size >= 0) g.DrawString(SI(Storage.Size(size)), Draw.fBodyB, size >= 1L << 30 ? ink : sub, SM(new RectangleF(obL.X - vw - 10 * S, row.Y + 14 * S, vw, 20 * S)), rf);
                    Theme.Stroke(g, ob, 13 * S, Theme.Line2, 1);
                    using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(op, Draw.fSmall, lb, ob, cf);
                    Act(storageCanvas, ob, (Action)r[5], op + " " + (string)r[1]);
                    ry += 50 * S;
                }
            return card.Bottom + 22 * S;
        }

        // your files by when they last changed: today ... older than a year (Windows and installed programs left out)
        float PaintStorageAges(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf)
        {
            long all = s.AgeBytes.Sum(); if (all <= 0) return y;
            SPut(g, L.T("How old your files are"), Draw.fHead, ink, x, y); y += 30 * S;
            long most = Math.Max(1, s.AgeBytes.Max());
            var card = new RectangleF(x, y, w, Storage.Ages.Length * 30 * S + 12 * S); Kit.Box(g, card, 12 * S);
            float ry = y + 8 * S, lw = 130 * S, vw = 110 * S;
            for (int i = 0; i < Storage.Ages.Length; i++)
            {
                long v = s.AgeBytes[i];
                g.DrawString(L.T(Storage.Ages[i]), Draw.fSmall, ink, SM(new RectangleF(x + 16 * S, ry + 3 * S, lw, 20 * S)), nf);
                var bar = new RectangleF(x + 16 * S + lw, ry + 10 * S, Math.Max(20 * S, w - 32 * S - lw - vw - 10 * S), 6 * S); Theme.Fill(g, SM(bar), 3 * S, Theme.Track);
                if (v > 0) Theme.Fill(g, SM(new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * v / (float)most), bar.Height)), 3 * S, i == Storage.Ages.Length - 1 ? Theme.Blue : StorageTint(4));
                g.DrawString(SI(Storage.Size(v)), Draw.fSmall, v > 0 ? ink : mut, SM(new RectangleF(x + w - 16 * S - vw, ry + 3 * S, vw - 44 * S, 20 * S)), rf);
                g.DrawString(((int)Math.Round(100.0 * v / all)).ToString(CultureInfo.CurrentCulture) + "%", Draw.fSmall, mut, SM(new RectangleF(x + w - 16 * S - 40 * S, ry + 3 * S, 40 * S, 20 * S)), rf);
                ry += 30 * S;
            }
            y = card.Bottom + 6 * S;
            g.DrawString(L.T("By when each file last changed. Windows and installed programs are left out - these are yours and your apps' data."), Draw.fSmall, mut, SM(new RectangleF(x, y, w, 20 * S)), nf);
            return y + 34 * S;
        }

        // the apps' total, and a way to their page
        float PaintStorageAppsLine(Graphics g, float x, float y, float w, Brush ink, Brush sub, StringFormat cf)
        {
            var apps = storageApps; if (apps == null) return y;
            var known = apps.Where(a => a.Known > 0).ToList(); if (known.Count == 0) return y;
            var card = new RectangleF(x, y, w, 52 * S); Kit.Box(g, card, 12 * S);
            Glyphs.Tile(g, "board", SM(new RectangleF(x + 14 * S, y + 11 * S, 30 * S, 30 * S)), Theme.Blue, 8 * S);
            SPut(g, L.F("Apps: {0} in {1} apps", Storage.Size(known.Sum(a => a.Known)), known.Count.ToString("N0", CultureInfo.CurrentCulture)), Draw.fBody, ink, x + 56 * S, y + 7 * S);
            SPut(g, L.T("Each app's install, data, cache and logs"), Draw.fSmall, sub, x + 56 * S, y + 28 * S);
            string op = L.T("My apps"); float ow = g.MeasureString(op, Draw.fSmall).Width + 22 * S;
            var ob = SM(new RectangleF(card.Right - 14 * S - ow, y + 13 * S, ow, 26 * S)); Theme.Stroke(g, ob, 13 * S, Theme.Line2, 1);
            using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(op, Draw.fSmall, lb, ob, cf);
            Act(storageCanvas, ob, delegate { tab = "apps"; ShowTab(); SyncNav(); }, op);
            return card.Bottom + 22 * S;
        }
    }
}
