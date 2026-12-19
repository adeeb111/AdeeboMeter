// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My storage, the weekly drive check (14 Dec 2026, Adeeb's design: PLAN-1.1.9.md "Weekly drive check", mockups mock-1..4):
// the line on top (when it was checked, when it's next, Scan now / Stop), and what the check shows: when the drive fills up,
// what grew since the last check, cloud folders, leftovers of removed apps, the biggest folders, code and game folders.
// It deletes nothing: buttons open the folder or the cloud app.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        bool storageBusy { get { DriveCheck.LetGoIfStuck(); return DriveCheck.Running != ""; } }   /* hunt 19 H2-8: a stopped walk stuck in one folder lets the page go */
        Storage.Progress storageProg { get { return DriveCheck.Prog; } }
        bool storageWired;

        // a walk finished (on its own thread): the page takes it if it's the drive shown
        void StorageCheckDone(string drive, Storage.Scan s)
        {
            string note = DriveCheck.Note;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed) return;
                    if (s == null) storageNote = note == "stopped" ? L.T("Stopped - the next check goes on from where it stopped.") : note == "toobig" ? L.T("Stopped: this drive needs more memory than the app may use. The last check stays.") : L.T("The check stopped - try again");
                    else storageNote = "";
                    if (s != null && string.Equals(drive, storageDrive, StringComparison.OrdinalIgnoreCase)) { SetStorage(s, null); LoadStorageApps(s); }
                    if (s != null && drive == SystemDrive()) appsScan = null;
                    if (tab == "storage" && storageCanvas != null) storageCanvas.Invalidate();
                }));
            }
            catch (InvalidOperationException) { }
        }

        // ---------- small pieces
        RectangleF StorageBtn(Graphics g, float right, float cy, string label, Action act, bool primary)
        {
            float bw = g.MeasureString(label, Draw.fSmall).Width + 26 * S; var r = new RectangleF(right - bw, cy - 13 * S, bw, 26 * S);
            if (primary) Theme.Fill(g, r, 13 * S, Theme.Blue); else { Theme.Fill(g, r, 13 * S, Theme.Card); Theme.Stroke(g, r, 13 * S, Theme.Line2, 1); }
            using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(primary ? Theme.OnBlue : Theme.BlueText)) g.DrawString(label, Draw.fSmall, b, r, cf);
            if (act != null) Act(storageCanvas, r, act, label);
            return r;
        }
        static string Ago(DateTime at, DateTime now)
        {
            int days = (int)(now.Date - at.Date).TotalDays;
            return days <= 0 ? L.T("today") : days == 1 ? L.T("yesterday") : string.Format(L.T("{0} days ago"), days.ToString(CultureInfo.CurrentCulture));
        }
        static string Delta(long d) { return (d >= 0 ? "+" : "−") + Storage.Size(Math.Abs(d)); }
        float StorageSection(Graphics g, float x, float y, string title, Brush ink)
        {
            g.DrawString(title, Draw.fHead, ink, x, y); return y + 30 * S;
        }

        // ---------- the line on top
        float PaintStorageCheckLine(Graphics g, float x, float y, float w, Point sp)
        {
            var card = new RectangleF(x, y, w, 50 * S);
            DrawStorageCheckLine(g, card, true);
            storageLive = Rectangle.Round(new RectangleF(card.X + sp.X - 2, card.Y + sp.Y - 2, card.Width + 4, card.Height + 4));
            if (storageBusy) LiveSpot(storageCanvas, "st.status", card, storageCanvas.BackColor, gg => DrawStorageCheckLine(gg, card, false));
            return card.Bottom + 12 * S;
        }
        void DrawStorageCheckLine(Graphics g, RectangleF card, bool full)
        {
            Kit.Box(g, card, 12 * S);
            var now = DateTime.Now; string run = DriveCheck.Running; bool busy = run != "";
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted))
            using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                float tx = card.X + 44 * S, cy = card.Y + card.Height / 2;
                string head, tail;
                if (busy)
                {
                    Kit.Icon(g, "search", new RectangleF(card.X + 14 * S, cy - 9 * S, 18 * S, 18 * S), Theme.Blue);
                    head = string.Format(L.T("Checking {0}"), run.TrimEnd('\\'));
                    tail = DriveCheck.Manual ? L.T("Scan now") : L.T("slowly, so the PC stays quick");
                    var s0 = storageScan; if (s0 != null && string.Equals(s0.Drive, run, StringComparison.OrdinalIgnoreCase)) tail += " · " + string.Format(L.T("showing the check from {0} until it's done"), s0.At.ToString("d MMM", CultureInfo.CurrentCulture));
                }
                else
                {
                    var s = storageScan;
                    if (s == null) { Kit.Icon(g, "disk", new RectangleF(card.X + 14 * S, cy - 9 * S, 18 * S, 18 * S), Theme.Muted); head = L.T("Not checked yet"); tail = L.T("the first check takes a few minutes"); }
                    else
                    {
                        Kit.Icon(g, "check", new RectangleF(card.X + 14 * S, cy - 9 * S, 18 * S, 18 * S), Theme.Green);
                        head = string.Format(L.T("Checked {0}"), Ago(s.At, now));
                        double nextDays = (s.At.AddDays(DriveCheck.WeekDays) - now).TotalDays;
                        tail = !Cfg.DriveWeekly ? L.T("weekly check is off (Settings)") : nextDays <= 0.5 ? L.T("next check the next time the PC is idle") : string.Format(L.T("next check in about {0} days, while the PC is idle"), Math.Max(1, (int)Math.Round(nextDays)).ToString(CultureInfo.CurrentCulture));
                    }
                    if (storageNote != "") tail = storageNote;
                }
                string bl = busy ? L.T("Stop") : L.T("Scan now");
                float bw = g.MeasureString(bl, Draw.fSmall).Width + 26 * S, right = card.Right - 14 * S;
                float pctW = busy ? 46 * S : 0;
                float textW = right - bw - pctW - 12 * S - tx;
                float hw = Math.Min(textW, g.MeasureString(head, Draw.fBodyB).Width + 2 * S);   /* the words get all the room they ask for */
                float ty = busy ? card.Y + 7 * S : cy - 10 * S;
                g.DrawString(head, Draw.fBodyB, ink, new RectangleF(tx, ty, hw, 22 * S), nf);
                g.DrawString(" · " + tail, Draw.fSmall, mut, new RectangleF(tx + hw - 7 * S, ty + 2 * S, Math.Max(10 * S, textW - hw + 7 * S), 20 * S), nf);   /* MeasureString pads both ends: the dot sits right after the words (seen 14 Dec) */
                if (busy)
                {
                    long used = 0; var s1 = storageScan; if (s1 != null && string.Equals(s1.Drive, run, StringComparison.OrdinalIgnoreCase)) used = s1.Used; else { long[] r; if (storageRoom.TryGetValue(run, out r)) used = r[0] - r[1]; }
                    double f = DriveCheck.Done01(used);
                    var bar = new RectangleF(tx, card.Y + 33 * S, Math.Max(20 * S, textW * 0.7f), 5 * S); Theme.Fill(g, bar, 2.5f * S, Theme.Track);
                    if (f > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * (float)f), bar.Height), 2.5f * S, Theme.Blue);
                    using (var rf = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center }) g.DrawString(((int)(f * 100)).ToString(CultureInfo.CurrentCulture) + "%", Draw.fSmall, mut, new RectangleF(right - bw - pctW - 8 * S, card.Y, pctW, card.Height), rf);
                }
                if (full) StorageBtn(g, right, cy, bl, busy ? (Action)DriveCheck.Stop : StartStorage, false);
                else
                {
                    /* the spot repaint draws the button the same, without registering a click */
                    var r = new RectangleF(right - bw, cy - 13 * S, bw, 26 * S); Theme.Fill(g, r, 13 * S, Theme.Card); Theme.Stroke(g, r, 13 * S, Theme.Line2, 1);
                    using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) using (var b = new SolidBrush(Theme.BlueText)) g.DrawString(bl, Draw.fSmall, b, r, cf);
                }
            }
        }

        // ---------- the drives: a chip each, cloud drive letters dashed and never checked
        float PaintStorageChips(Graphics g, float x, float y, float w, Brush ink, Brush sub, StringFormat nf)
        {
            float cx = x;
            foreach (var d in StorageDrives())
            {
                bool cloud = storageCloud.Contains(d.Name);
                var room = StorageRoom(d); long tot = room[0], free = room[1];
                string label = d.Name.TrimEnd('\\'), val = cloud ? (storageLabel.ContainsKey(d.Name) ? storageLabel[d.Name] : L.T("cloud drive")) : tot <= 0 ? L.T("not read") : string.Format(L.T("{0} of {1}"), Storage.Size(tot - free), Storage.Size(tot));   /* 19 Dec (H2-31): a size Windows didn't give is "not read", never 0 */
                float cw = Math.Max(160 * S, g.MeasureString(label + "  " + val, Draw.fSmall).Width + 40 * S);
                if (cx + cw > x + w && cx > x) { cx = x; y += 52 * S; }   /* hunt 19 H2-19: a drive that doesn't fit goes on the next line, never dropped */
                var chip = new RectangleF(cx, y, cw, 44 * S); bool on = string.Equals(d.Name, storageDrive, StringComparison.OrdinalIgnoreCase);
                Theme.Fill(g, chip, 10 * S, on ? Kit.Soft("home") : Theme.Card);
                if (cloud) using (var dp = new Pen(Theme.Line2, 1) { DashStyle = DashStyle.Dash }) using (var rp = Theme.Round(chip, 10 * S)) g.DrawPath(dp, rp);
                else Theme.Stroke(g, chip, 10 * S, on ? Theme.BlueLine : Theme.Line2, 1);
                g.DrawString(label, Draw.fBodyB, ink, chip.X + 12 * S, chip.Y + 5 * S);
                g.DrawString(" · " + val, Draw.fSmall, sub, new RectangleF(chip.X + 12 * S + g.MeasureString(label, Draw.fBodyB).Width, chip.Y + 8 * S, cw, 18 * S), nf);
                if (cloud)
                {
                    Glyphs.Draw(g, "cloud", new RectangleF(chip.X + 12 * S, chip.Y + 26 * S, 14 * S, 14 * S), Theme.Muted);
                    g.DrawString(L.T("in the cloud, not checked"), Draw.fTiny, sub, new RectangleF(chip.X + 30 * S, chip.Y + 26 * S, cw - 36 * S, 16 * S), nf);
                }
                else
                {
                    var bar = new RectangleF(chip.X + 12 * S, chip.Bottom - 11 * S, cw - 24 * S, 4 * S); Theme.Fill(g, bar, 2 * S, Theme.Track);
                    if (tot > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(2 * S, bar.Width * (float)((tot - free) / (double)tot)), bar.Height), 2 * S, free < tot / 10 ? Theme.Amber : Theme.Blue);
                    string dn = d.Name;
                    if (!on) Act(storageCanvas, chip, delegate { storageDrive = dn; storageScan = null; storageApps = null; storageBin = -1; storageTrail.Clear(); storageNote = ""; StorageShown(); storageCanvas.Invalidate(); }, label);   /* hunt 19 H2-18: the bin was the last drive's */
                }
                cx += cw + 8 * S;
            }
            return y + 56 * S;
        }
        // which drives are cloud windows (asked with the list, off the window's thread)
        HashSet<string> storageCloud = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> storageLabel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // ---------- when the drive fills up: past checks and the line on to full
        float PaintStorageFill(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut)
        {
            var h = DriveCheck.HistoryOf(s.Drive); var f = DriveCheck.FillsUp(h);
            if (f == null || f.Weeks > 260) return y;   /* not growing, or not in the next five years: nothing worth a chart */
            y = StorageSection(g, x, y, string.Format(L.T("When {0} fills up"), s.Drive.TrimEnd('\\')), ink);
            var card = new RectangleF(x, y, w, 160 * S); Kit.Box(g, card, 12 * S);
            string big = f.Weeks < 8 ? string.Format(L.T("about {0} weeks"), Math.Max(1, (int)Math.Round(f.Weeks)).ToString(CultureInfo.CurrentCulture)) : f.Weeks < 104 ? string.Format(L.T("about {0} months"), ((int)Math.Round(f.Weeks / 4.35)).ToString(CultureInfo.CurrentCulture)) : string.Format(L.T("about {0} years"), ((int)Math.Round(f.Weeks / 52)).ToString(CultureInfo.CurrentCulture));
            using (var bf = new Font(Draw.fHead.FontFamily, Draw.fHead.Size * 1.25f, FontStyle.Bold))
            {
                g.DrawString(big, bf, f.Weeks < 13 ? new SolidBrush(Theme.LvText(1)) : ink, card.X + 16 * S, card.Y + 10 * S);
                float bw = g.MeasureString(big, bf).Width;
                g.DrawString(string.Format(L.T("at {0} a week, from {1} checks"), "+" + Storage.Size(f.PerWeek), f.Checks.ToString(CultureInfo.CurrentCulture)), Draw.fSmall, sub, card.X + 22 * S + bw, card.Y + 18 * S);
            }
            /* the chart: used space at each check, then a dashed line to the day it's full */
            var area = new RectangleF(card.X + 16 * S, card.Y + 50 * S, card.Width - 32 * S, 80 * S);
            long t0 = f.Points[0][0], tLast = f.Points[f.Points.Count - 1][0], total = f.Points[f.Points.Count - 1][2];
            long tFull = tLast + (long)(f.Weeks * 7 * TimeSpan.TicksPerDay);
            long lo = Math.Max(0, f.Points.Min(p => p[1]) - (total - f.Points.Min(p => p[1])) / 3);
            Func<long, float> X = t => area.X + area.Width * (float)((t - t0) / (double)Math.Max(1, tFull - t0));
            Func<long, float> Y = v => area.Bottom - area.Height * (float)((v - lo) / (double)Math.Max(1, total - lo));
            using (var dp = new Pen(Theme.Amber, Math.Max(1f, S)) { DashStyle = DashStyle.Dash }) g.DrawLine(dp, area.X, Y(total), area.Right, Y(total));
            using (var rf = new StringFormat { Alignment = StringAlignment.Far }) using (var ab = new SolidBrush(Theme.LvText(1))) g.DrawString(string.Format(L.T("full · {0}"), Storage.Size(total)), Draw.fTiny, ab, new RectangleF(area.X, Y(total) - 17 * S, area.Width, 16 * S), rf);
            var pts = f.Points.Select(p => new PointF(X(p[0]), Y(p[1]))).ToArray();
            using (var lp = new Pen(Theme.Blue, 2.4f * S) { LineJoin = LineJoin.Round }) if (pts.Length > 1) g.DrawLines(lp, pts);
            using (var fp = new Pen(StorageTint(4), 2 * S) { DashStyle = DashStyle.Dash }) g.DrawLine(fp, pts[pts.Length - 1], new PointF(X(tFull), Y(total)));
            using (var db = new SolidBrush(Theme.Blue)) foreach (var p in pts) g.FillEllipse(db, p.X - 3.5f * S, p.Y - 3.5f * S, 7 * S, 7 * S);
            using (var cf = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.DrawString(new DateTime(t0, DateTimeKind.Utc).ToLocalTime().ToString("d MMM", CultureInfo.CurrentCulture), Draw.fTiny, mut, area.X, area.Bottom + 6 * S);
                g.DrawString(L.T("today"), Draw.fTiny, mut, new RectangleF(pts[pts.Length - 1].X - 40 * S, area.Bottom + 6 * S, 80 * S, 16 * S), cf);
                using (var rf = new StringFormat { Alignment = StringAlignment.Far }) g.DrawString(new DateTime(tFull, DateTimeKind.Utc).ToLocalTime().ToString("MMM yyyy", CultureInfo.CurrentCulture), Draw.fTiny, mut, new RectangleF(area.X, area.Bottom + 6 * S, area.Width, 16 * S), rf);
            }
            return card.Bottom + 22 * S;
        }

        // ---------- what grew since the check before
        float PaintStorageGrew(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf)
        {
            var h = DriveCheck.HistoryOf(s.Drive); var ch = DriveCheck.Grew(h, 6); if (ch.Count == 0) return y;
            y = StorageSection(g, x, y, L.T("What grew since the last check"), ink);
            long most = Math.Max(1, ch.Max(c => Math.Abs(c.Delta)));
            var card = new RectangleF(x, y, w, ch.Count * 46 * S + 8 * S); Kit.Box(g, card, 12 * S);
            float ry = y + 4 * S;
            using (var pf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisPath })
                foreach (var c in ch)
                {
                    var row = new RectangleF(x + 16 * S, ry, w - 32 * S, 46 * S); bool up = c.Delta > 0;
                    float bw = Math.Min(200 * S, row.Width * 0.22f), vw = 90 * S;
                    g.DrawString(System.IO.Path.GetFileName(c.Path), Draw.fBody, ink, new RectangleF(row.X, row.Y + 5 * S, row.Width - bw - vw - 20 * S, 20 * S), nf);
                    g.DrawString(c.Path, Draw.fTiny, mut, new RectangleF(row.X, row.Y + 25 * S, row.Width - bw - vw - 20 * S, 16 * S), pf);
                    var bar = new RectangleF(row.Right - vw - bw - 10 * S, row.Y + 20 * S, bw, 5 * S); Theme.Fill(g, bar, 2.5f * S, Theme.Track);
                    Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * Math.Abs(c.Delta) / (float)most), bar.Height), 2.5f * S, up ? Theme.Amber : Theme.Green);
                    using (var db = new SolidBrush(Theme.LvText(up ? 1 : 0))) g.DrawString(Delta(c.Delta), Draw.fBodyB, db, new RectangleF(row.Right - vw, row.Y + 13 * S, vw, 20 * S), rf);
                    string p = c.Path; Act(storageCanvas, row, delegate { StorageOpen(p, false); }, System.IO.Path.GetFileName(c.Path));
                    ry += 46 * S;
                }
            y = card.Bottom + 6 * S;
            if (h.BeforeAt != DateTime.MinValue) g.DrawString(string.Format(L.T("Compared with the check on {0}."), h.BeforeAt.ToString("d MMM", CultureInfo.CurrentCulture)), Draw.fSmall, mut, x, y);
            return y + 34 * S;
        }

        // ---------- cloud folders: what's only in the cloud, and what's kept here (real space the cloud app can free)
        float PaintStorageCloud(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf)
        {
            var cl = s.Clouds.Where(c => c.Local + c.Remote > 0 || c.Unlisted > 0).ToList(); if (cl.Count == 0) return y;
            y = StorageSection(g, x, y, L.T("In the cloud"), ink);
            var card = new RectangleF(x, y, w, cl.Count * 50 * S + 8 * S); Kit.Box(g, card, 12 * S);
            float ry = y + 4 * S; long most = Math.Max(1, cl.Max(c => c.Local + c.Remote));
            using (var pf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisPath })
                foreach (var c in cl)
                {
                    var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 50 * S);
                    Glyphs.Tile(g, "cloud", new RectangleF(row.X, row.Y + 10 * S, 30 * S, 30 * S), Theme.Blue, 8 * S);
                    string name = c.Name.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) ? c.Name.Replace(" - ", " · ") : c.Name;
                    string op = string.Format(L.T("Open {0}"), c.Name.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase) ? "OneDrive" : c.Name);
                    float ow = g.MeasureString(op, Draw.fSmall).Width + 26 * S, kw = Math.Min(220 * S, row.Width * 0.26f);
                    float tw = row.Width - 42 * S - ow - kw - 24 * S;
                    g.DrawString(name, Draw.fBody, ink, new RectangleF(row.X + 42 * S, row.Y + 6 * S, tw, 20 * S), nf);
                    string more = string.Format(L.T("{0} only in the cloud"), Storage.Size(c.Remote)) + (c.Unlisted > 0 ? " · " + string.Format(L.T("{0} folders not listed"), c.Unlisted.ToString("N0", CultureInfo.CurrentCulture)) : "");
                    g.DrawString(more, Draw.fTiny, mut, new RectangleF(row.X + 42 * S, row.Y + 27 * S, tw, 16 * S), nf);
                    float kx = row.Right - ow - 12 * S - kw;
                    g.DrawString(L.T("kept on this PC"), Draw.fSmall, sub, new RectangleF(kx, row.Y + 8 * S, kw, 18 * S), nf);
                    g.DrawString(Storage.Size(c.Local), Draw.fBodyB, ink, new RectangleF(kx, row.Y + 6 * S, kw, 20 * S), rf);
                    var bar = new RectangleF(kx, row.Y + 31 * S, kw, 5 * S); Theme.Fill(g, bar, 2.5f * S, Theme.Track);
                    if (c.Local > 0) Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * c.Local / (float)Math.Max(1, c.Local + c.Remote)), bar.Height), 2.5f * S, Theme.Blue);
                    string path = c.Path; StorageBtn(g, row.Right, row.Y + 25 * S, op, delegate { StorageOpen(path, false); }, false);
                    ry += 50 * S;
                }
            y = card.Bottom + 6 * S;
            g.DrawString(L.T("Online-only files are never opened or downloaded. \"Kept on this PC\" takes real space; the cloud app can free it."), Draw.fSmall, mut, new RectangleF(x, y, w, 20 * S), nf);
            return y + 34 * S;
        }

        // ---------- leftovers of removed apps: probably, so it opens the folder and lets you say it isn't one
        float PaintStorageLeftovers(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf)
        {
            var apps = storageApps; if (apps == null) return y;
            var left = DriveCheck.Leftovers(s, apps); if (left.Count == 0) return y;
            g.DrawString(L.T("Leftovers from removed apps"), Draw.fHead, ink, x, y);
            float hw = g.MeasureString(L.T("Leftovers from removed apps"), Draw.fHead).Width;
            string tag = L.T("probably"); float tw = g.MeasureString(tag, Draw.fTiny).Width + 14 * S;
            var tr = new RectangleF(x + hw + 8 * S, y + 4 * S, tw, 18 * S); Theme.Fill(g, tr, 9 * S, Kit.Mix(Theme.Amber, Theme.Card, 0.84f));
            using (var tb = new SolidBrush(Theme.LvText(1))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(tag, Draw.fTiny, tb, tr, cf);
            y += 30 * S;
            var card = new RectangleF(x, y, w, left.Count * 50 * S + 8 * S); Kit.Box(g, card, 12 * S);
            float ry = y + 4 * S;
            using (var pf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisPath })
                foreach (var l in left)
                {
                    var row = new RectangleF(x + 14 * S, ry, w - 28 * S, 50 * S);
                    Glyphs.Tile(g, "cabinet", new RectangleF(row.X, row.Y + 10 * S, 30 * S, 30 * S), Theme.Blue, 8 * S);
                    string path = l.Key;
                    var nb = StorageBtn(g, row.Right, row.Y + 25 * S, L.T("Not a leftover"), delegate { Cfg.NotLeftover = (Cfg.NotLeftover == "" ? "" : Cfg.NotLeftover + "|") + path; Cfg.Save(); storageCanvas.Invalidate(); }, false);
                    var ob = StorageBtn(g, nb.X - 8 * S, row.Y + 25 * S, L.T("Open folder"), delegate { StorageOpen(path, false); }, false);
                    float vw = 80 * S, tw2 = ob.X - row.X - 42 * S - vw - 12 * S;
                    g.DrawString(System.IO.Path.GetFileName(l.Key), Draw.fBody, ink, new RectangleF(row.X + 42 * S, row.Y + 6 * S, tw2, 20 * S), nf);
                    g.DrawString(l.Key, Draw.fTiny, mut, new RectangleF(row.X + 42 * S, row.Y + 27 * S, tw2, 16 * S), pf);
                    g.DrawString(Storage.Size(l.Value), Draw.fBody, ink, new RectangleF(ob.X - vw - 10 * S, row.Y + 15 * S, vw, 20 * S), rf);
                    ry += 50 * S;
                }
            y = card.Bottom + 6 * S;
            g.DrawString(L.T("No installed app matches these names. Look inside before deleting."), Draw.fSmall, mut, new RectangleF(x, y, w, 20 * S), nf);
            return y + 34 * S;
        }

        // ---------- the biggest folders, a bar each
        float PaintStorageBiggest(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf)
        {
            var big = DriveCheck.Biggest(s, 8); if (big.Count == 0) return y;
            y = StorageSection(g, x, y, string.Format(L.T("Biggest folders on {0}"), s.Drive.TrimEnd('\\')), ink);
            long most = Math.Max(1, big[0].Value);
            var card = new RectangleF(x, y, w, big.Count * 46 * S + 8 * S); Kit.Box(g, card, 12 * S);
            float ry = y + 4 * S;
            using (var pf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisPath })
                foreach (var b in big)
                {
                    var row = new RectangleF(x + 16 * S, ry, w - 32 * S, 46 * S);
                    float bw = Math.Min(260 * S, row.Width * 0.28f), vw = 80 * S, tw = row.Width - bw - vw - 24 * S;
                    g.DrawString(System.IO.Path.GetFileName(b.Key), Draw.fBody, ink, new RectangleF(row.X, row.Y + 5 * S, tw, 20 * S), nf);
                    g.DrawString(b.Key, Draw.fTiny, mut, new RectangleF(row.X, row.Y + 25 * S, tw, 16 * S), pf);
                    var bar = new RectangleF(row.Right - vw - bw - 10 * S, row.Y + 20 * S, bw, 5 * S); Theme.Fill(g, bar, 2.5f * S, Theme.Track);
                    Theme.Fill(g, new RectangleF(bar.X, bar.Y, Math.Max(3 * S, bar.Width * b.Value / (float)most), bar.Height), 2.5f * S, Theme.Blue);
                    g.DrawString(Storage.Size(b.Value), Draw.fBody, ink, new RectangleF(row.Right - vw, row.Y + 13 * S, vw, 20 * S), rf);
                    string p = b.Key; Act(storageCanvas, row, delegate { StorageOpen(p, false); }, System.IO.Path.GetFileName(b.Key));
                    ry += 46 * S;
                }
            return card.Bottom + 22 * S;
        }

        // ---------- code folders (only over 1 GB in all) and games and virtual machines, side by side when there's room
        float PaintStoragePiles(Graphics g, float x, float y, float w, Storage.Scan s, Brush ink, Brush sub, Brush mut, StringFormat nf, StringFormat rf)
        {
            var code = s.Piles.Where(p => p.Kind == Storage.KCode).OrderByDescending(p => p.Bytes).Take(4).ToList();
            if (code.Sum(p => p.Bytes) < 1L << 30) code.Clear();
            var games = s.Piles.Where(p => p.Kind == Storage.KGames).OrderByDescending(p => p.Bytes).Select(p => new object[] { p.Name, p.Count > 1 ? string.Format(L.T("{0} folders"), p.Count.ToString(CultureInfo.CurrentCulture)) : "", p.Bytes, p.Top })
                .Concat(s.Vms.OrderByDescending(v => v.Bytes).Select(v => new object[] { System.IO.Path.GetFileName(v.Path), L.T("virtual disk"), v.Bytes, v.Path })).Take(4).ToList();
            if (code.Count == 0 && games.Count == 0) return y;
            var lists = new List<KeyValuePair<string, List<object[]>>>();
            if (code.Count > 0) lists.Add(new KeyValuePair<string, List<object[]>>(L.T("Code folders"), code.Select(p => new object[] { p.Name, p.Count > 1 ? string.Format(L.T("{0} folders"), p.Count.ToString(CultureInfo.CurrentCulture)) : "", p.Bytes, p.Top }).ToList()));
            if (games.Count > 0) lists.Add(new KeyValuePair<string, List<object[]>>(L.T("Games and virtual machines"), games));
            bool side = lists.Count == 2 && w >= 700 * S; float colW = side ? (w - 16 * S) / 2 : w; float yEnd = y;
            for (int i = 0; i < lists.Count; i++)
            {
                float cx = side ? x + i * (colW + 16 * S) : x, cy = side ? y : yEnd;
                g.DrawString(lists[i].Key, Draw.fHead, ink, cx, cy); cy += 30 * S;
                var card = new RectangleF(cx, cy, colW, lists[i].Value.Count * 46 * S + 8 * S); Kit.Box(g, card, 12 * S);
                float ry = cy + 4 * S;
                using (var pf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisPath })
                    foreach (var r in lists[i].Value)
                    {
                        var row = new RectangleF(cx + 16 * S, ry, colW - 32 * S, 46 * S); float vw = 70 * S;
                        string nm = (string)r[0], extra = (string)r[1], top = (string)r[3];
                        float nw = Math.Min(row.Width - vw - 8 * S, g.MeasureString(nm, Draw.fBody).Width + 2 * S);
                        g.DrawString(nm, Draw.fBody, ink, new RectangleF(row.X, row.Y + 5 * S, nw, 20 * S), nf);
                        if (extra != "") g.DrawString(" · " + extra, Draw.fSmall, mut, new RectangleF(row.X + nw, row.Y + 7 * S, Math.Max(0, row.Width - vw - nw - 8 * S), 18 * S), nf);
                        g.DrawString((extra != "" && extra != L.T("virtual disk") ? L.T("largest") + ": " : "") + top, Draw.fTiny, mut, new RectangleF(row.X, row.Y + 25 * S, row.Width - vw - 8 * S, 16 * S), pf);
                        g.DrawString(Storage.Size((long)r[2]), Draw.fBody, ink, new RectangleF(row.Right - vw, row.Y + 13 * S, vw, 20 * S), rf);
                        string p = top; bool file = extra == L.T("virtual disk");
                        Act(storageCanvas, row, delegate { StorageOpen(p, file); }, nm);
                        ry += 46 * S;
                    }
                yEnd = Math.Max(yEnd, card.Bottom + 22 * S);
            }
            return yEnd;
        }
    }
}
