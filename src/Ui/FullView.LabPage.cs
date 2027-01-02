// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Network Lab's page in the app (Adeeb, 22 Nov: "open that in the app like the way we do, then from a click we open the webpage").
    // What to draw is chosen here - a new diagram, one of yours, AdeeboMeter's own drawings of your network, an example, a file -
    // and only that click opens the lab's window (one at a time: the last one is closed first, and keeps what you drew).
    sealed partial class FullView
    {
        Panel labPage; DB labCanvas; List<string[]> labSaved; volatile bool labSavedBusy; DateTime labSavedAt = DateTime.MinValue; int labRetry;
        static readonly string[][] LabViewTiles = {
            new[] { "lan", "See my LAN", L.N("Every device, and how fast each answers."), "users" },
            new[] { "path", "My path", L.N("The route of your last trace, hop by hop."), "route" },
            new[] { "world", L.N("My internet"), L.N("Who carries your traffic, on a world map."), "internet" },   /* Adeeb, 1 Dec: the third view */
            new[] { "wifi", L.N("Wi-Fi around you"), L.N("The networks this PC hears, by channel."), "wifi" },
            new[] { "phone", L.N("Your phone vs this PC"), L.N("Where each one's way out goes."), "phone" },
            new[] { "vpn", "VPN split", L.N("What goes through the tunnel, and what doesn't."), "lock" },
            new[] { "walk", L.N("Walk my home"), L.N("Which rooms have bad Wi-Fi, and why."), "house" } };   /* 1.1.9: opens inside this page (FullView.HomeWalk.cs) */
        static readonly string[][] LabExamples = { new[] { "gamer", "Gamer" }, new[] { "cell", "On 4G / 5G" }, new[] { "trader", "Trader" }, new[] { "streamer", "Streamer" }, new[] { "iptv", "IPTV viewer" }, new[] { "server", "Server owner" } };

        Panel BuildLabPage()
        {
            labPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            labCanvas = new DB { Name = "labCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            labCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintLabPage(e.Graphics); }; Wire(labCanvas);
            labPage.Controls.Add(labCanvas); labPage.Controls.Add(BuildWalkBar());
            Activated += delegate { if (tab == "lab") LabPageShown(); };   /* T83-6: drawings saved in the lab window show when you come back to this one */
            return labPage;
        }
        // your diagrams live in the lab window's own browser storage: read again when the page is shown (at most every 5 s)
        void LabPageShown()
        {
            if (labSavedBusy || (DateTime.UtcNow - labSavedAt).TotalSeconds < 5) { labCanvas.Invalidate(); return; }
            labSavedBusy = true; labSavedAt = DateTime.UtcNow;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<string[]> l = null; try { l = LabLink.SavedDiagrams(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("lab page: " + e.Message); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        var had = labSaved;
                        // finding 25: an empty read while Edge is mid-write isn't "none yet" - keep what we had and look again soon
                        if ((l == null || l.Count == 0) && labSaved != null && labSaved.Count > 0) labSavedAt = DateTime.UtcNow.AddSeconds(-4);
                        else { labSaved = l ?? new List<string[]>(); if (labSaved.Count == 0) labSavedAt = DateTime.UtcNow.AddSeconds(-4); }
                        labSavedBusy = false; bool same = had != null && labSaved != null && had.Count == labSaved.Count && had.Zip(labSaved, (x, y) => x.SequenceEqual(y)).All(z => z);   /* looked again and found the same: nothing to paint */
                        if (!same && labCanvas != null) labCanvas.Invalidate();
                        /* T83-6: "look again soon" needs something to look - one quiet retry in 1.5 s while the page stays open, at most 5 in a row */
                        if (l == null || l.Count == 0) { if (labRetry < 5) { labRetry++; var rt = new Timer { Interval = 1500 }; rt.Tick += delegate { rt.Stop(); rt.Dispose(); if (tab == "lab" && !IsDisposed) LabPageShown(); }; rt.Start(); } }
                        else labRetry = 0;
                    });
                }
                catch (InvalidOperationException) { labSavedBusy = false; }
            });
        }
        void LabExport()
        {
            using (var dlg = new SaveFileDialog { Title = L.T("Save a copy of all my diagrams"), Filter = L.T("Network Lab drawings") + " (*.json)|*.json", FileName = "Network Lab diagrams " + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".json" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string file = dlg.FileName;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string note; bool saved = false;
                    try { int n = LabLink.ExportDiagrams(file); saved = n > 0; note = n < 0 ? L.T("Couldn't read your diagrams just now - try again in a moment.") : n + " " + L.T("diagrams saved to") + " " + file; }
                    catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; note = L.T("Couldn't save:") + " " + e.Message; }
                    try { BeginInvoke((Action)delegate { labNote = note; labNoteOk = saved ? note : ""; if (labCanvas != null) labCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
                });
            }
        }
        void LabOpenFile()
        {
            using (var dlg = new OpenFileDialog { Title = L.T("Open a lab drawing"), Filter = L.T("Network Lab drawings") + " (*.json;*.adeebolab)|*.json;*.adeebolab|" + L.T("All files") + " (*.*)|*.*" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var fi = new FileInfo(dlg.FileName); if (fi.Length > 2000000) { labNote = L.T("That file is over 2 MB - too big for a lab drawing."); labCanvas.Invalidate(); return; }
                    string t = File.ReadAllText(dlg.FileName).Trim();
                    var d = AdeeboMeter.Json.ParseWhole(t) as Dictionary<string, object>; int many = 0;
                    if (d != null && d.ContainsKey("diagrams") && d["diagrams"] is List<object>) { var all = (List<object>)d["diagrams"]; many = all.Count; d = all.Select(o => o as Dictionary<string, object>).FirstOrDefault(o => o != null && o.ContainsKey("nodes") && o["nodes"] is List<object>); }   /* a saved copy of all diagrams: the first good one (hunters17 LAB17-L9: a bad first entry refused the whole file) */
                    if (d == null || !(d.ContainsKey("nodes") && d["nodes"] is List<object>)) { labNote = L.T("That file isn't a lab drawing."); labCanvas.Invalidate(); return; }
                    labNote = many > 1 ? L.T("That file holds several diagrams - the first one is opened; each one you change is kept in Your diagrams.") : null; OpenLab(null, false, "open", false, null, AdeeboMeter.Json.Write(d));   /* finding 1: the parsed drawing written back, never the file's own text */
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is FormatException || e is InvalidDataException)) throw; labNote = L.T("Couldn't read that file:") + " " + e.Message; labCanvas.Invalidate(); }
            }
        }

        // 25 Dec (Adeeb: "lab ... the same consistency"): the pages' one way - a plate with a picture of what this is for and its button, then plain
        // lines: what can be drawn from your own network, what to practise on, what you drew. Everything that was here still opens
        void PaintLabPage(Graphics g)
        {
            g.TranslateTransform(labCanvas.AutoScrollPosition.X, labCanvas.AutoScrollPosition.Y); Begin(labCanvas);
            if (walkOn) { float wy = PaintWalk(g, 24 * S, 20 * S, labCanvas.ClientSize.Width - 48 * S); SetNeed(labCanvas, new Size(0, (int)(wy + 20 * S))); return; }
            g.TranslateTransform(-labCanvas.AutoScrollPosition.X, -labCanvas.AutoScrollPosition.Y); MirPaint(g, labCanvas, () => PaintLabHome(g));
        }
        void PaintLabHome(Graphics g)
        {
            g.TranslateTransform(0, labCanvas.AutoScrollPosition.Y); float x = 24 * S, y = 18 * S, w = labCanvas.ClientSize.Width - 48 * S, gap = 14 * S;
            y = PaintLabPlate(g, x, y, w);
            if (!string.IsNullOrEmpty(labNote)) using (var nb = new SolidBrush(Theme.LvText(labNote == labNoteOk ? 0 : 1))) { float nh = Draw.Measure(labNote, Draw.fBodyB, (int)w).Height; using (var nf = Reads(labNote)) Txt(g, labNote, Draw.fBodyB, nb, new RectangleF(x + 4 * S, y, w, nh + 4), nf); y += nh + 12 * S; }
            bool two = w > 860 * S; float cw = two ? (w - gap) / 2 : w, y1 = y, y2;
            y1 = PaintSayRows(g, labCanvas, x, LabCap(g, "Your network, drawn for you", x, y1), cw, LabNetRows(), 60 * S);
            float x2 = two ? x + cw + gap : x; y2 = two ? y : y1;
            y2 = PaintSayRows(g, labCanvas, x2, LabCap(g, "Practise", x2, y2), cw, LabPlayRows(), 60 * S);
            y2 = PaintSayRows(g, labCanvas, x2, LabCap(g, "Your diagrams", x2, y2), cw, LabSavedRows(), 60 * S);
            y = Math.Max(y1, y2); string foot = L.T("Opens in its own window and keeps what you drew. Needs Microsoft Edge."); float fh = Draw.Measure(foot, Draw.fSmall, (int)w).Height;
            using (var mut = new SolidBrush(Theme.Muted)) using (var ff = Reads(foot)) Txt(g, foot, Draw.fSmall, mut, new RectangleF(x + 4 * S, y, w - 8 * S, fh + 4), ff); Need(labCanvas, y + fh);
        }
        float LabCap(Graphics g, string s, float x, float y) { using (var b = new SolidBrush(Theme.Sub)) Txt(g, L.T(s), Draw.fBodyB, b, x + 4 * S, y); return y + 26 * S; }
        // the plate: a small network drawn the way the lab draws one, what it is for, and the two ways to start
        float PaintLabPlate(Graphics g, float x, float y, float w)
        {
            bool pic = w > 760 * S; float pw = pic ? 380 * S : 0, tx = x + 26 * S, tw = Math.Max(120 * S, w - pw - 52 * S); string head = L.T("Draw a network. Then break it."), line = L.T("See the path a packet takes, and where it stops."), b1 = L.T("New diagram"), b2 = L.T("Open a file...");
            float hh = Draw.Measure(head, Draw.fHero, (int)tw).Height, lh = Draw.Measure(line, Draw.fBody, (int)tw).Height; var r = new RectangleF(x, y, w, Math.Max(168 * S, hh + lh + 104 * S)); if (!Kit.Off(g, r)) { Theme.Fill(g, r, 20 * S, OvPlate); if (Theme.HighContrast) Theme.Stroke(g, r, 20 * S, Theme.Line, 1); }
            float ty = r.Y + (r.Height - hh - lh - 58 * S) / 2;
            using (var ink = new SolidBrush(OvInk)) using (var soft = new SolidBrush(OvSoftInk)) using (var hf = Reads(head)) using (var lf = Reads(line)) { Txt(g, head, Draw.fHero, ink, new RectangleF(tx, ty, tw + 4 * S, hh + 4), hf); Txt(g, line, Draw.fBody, soft, new RectangleF(tx + 2 * S, ty + hh + 4 * S, tw, lh + 4), lf); }
            float by = ty + hh + lh + 20 * S, bw = g.MeasureString(b1, Draw.fBtn).Width + 36 * S, bw2 = g.MeasureString(b2, Draw.fBtn).Width + 36 * S; var r1 = new RectangleF(tx, by, bw, 38 * S); var r2 = new RectangleF(r1.Right + 10 * S, by, bw2, 38 * S);
            ActNamed(labCanvas, r1, delegate { OpenLab(null, false, "new", false); }, b1); ActNamed(labCanvas, r2, LabOpenFile, b2);
            using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) using (var on = new SolidBrush(OvPlate)) using (var ink = new SolidBrush(OvInk)) { Theme.Fill(g, r1, 19 * S, OvInk); Txt(g, b1, Draw.fBtn, on, r1, cf); Theme.Fill(g, r2, 19 * S, Kit.Mix(OvPlate, OvInk, 0.16f)); Txt(g, b2, Draw.fBtn, ink, r2, cf); }
            if (pic)
            {
                // PC and phone - router - internet - server; the last link is the broken one
                float px = r.Right - pw, cy = r.Y + r.Height / 2, d = 50 * S; var at = new[] { new PointF(px + 40 * S, cy - 40 * S), new PointF(px + 40 * S, cy + 40 * S), new PointF(px + 138 * S, cy), new PointF(px + 236 * S, cy), new PointF(px + 334 * S, cy) }; var ic = new[] { "laptop", "phone", "wifi", "internet", "server" };
                using (var p = new Pen(OvSoftInk, 2.2f * S)) { g.DrawLine(p, at[0], at[2]); g.DrawLine(p, at[1], at[2]); g.DrawLine(p, at[2], at[3]); } using (var p = new Pen(OvLv(2), 2.4f * S) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash }) g.DrawLine(p, at[3], at[4]);
                for (int i = 0; i < at.Length; i++) { var br = new RectangleF(at[i].X - d / 2, at[i].Y - d / 2, d, d); Theme.Fill(g, br, 15 * S, Kit.Mix(OvPlate, OvInk, 0.18f)); SayIcon(g, ic[i], RectangleF.Inflate(br, -14 * S, -14 * S), OvInk); }
                var m = new PointF((at[3].X + at[4].X) / 2, cy); var mr = new RectangleF(m.X - 10 * S, m.Y - 10 * S, 20 * S, 20 * S); Theme.Fill(g, mr, 10 * S, OvLv(2)); using (var p = new Pen(OvPlate, 2.2f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }) { g.DrawLine(p, m.X - 3.5f * S, m.Y - 3.5f * S, m.X + 3.5f * S, m.Y + 3.5f * S); g.DrawLine(p, m.X + 3.5f * S, m.Y - 3.5f * S, m.X - 3.5f * S, m.Y + 3.5f * S); }
            }
            return r.Bottom + 18 * S;
        }
        List<SayRow> LabNetRows()
        {
            var rows = new List<SayRow>(); bool hasPath = LabViews.Path(M) != null, saved = WorldChain.HasSaved(Brain.NetKey);
            foreach (var t in LabViewTiles)
            {
                string v = t[0]; var r = new SayRow { Icon = t[3], Head = L.T(t[1]), Line = L.T(t[2]), Go = delegate { OpenLab(null, false, v, false); } };
                if (v == "path" && !hasPath) { r.Line = L.T("Run a trace first, then it can be drawn."); r.Btn = L.T("Trace"); r.Go = delegate { OpenToolFromHome("mtr"); }; }
                else if (v == "lan") { r.Btn = L.T("Ask their names"); r.Row = r.Go; r.Go = delegate { OpenLab(null, false, "lan", true); }; }   /* the devices are asked first, about 8 s */
                else if (v == "world")
                {
                    r.Go = delegate { if (!WorldChain.HasSaved(Brain.NetKey)) Toast(L.T("Tracing 1.1.1.1 and placing it on the map (10-30 s)...")); OpenWorld("1.1.1.1", null, false, null, 1); };   /* 1.1.8: lab world <address> in Terminal for any other place */
                    if (!Cfg.WorldCc) { r.Btn = L.T("Show countries"); r.Row = r.Go; r.Go = delegate { Cfg.WorldCc = true; Cfg.Save(); RirCountry.Refresh(true); Toast(L.T("Getting the country lists (once a month)...")); labCanvas.Invalidate(); }; }   /* 5 Dec (Adeeb): switched on right here, never a trip to Settings */
                    else if (saved) { r.Btn = L.T("Redraw"); r.Row = r.Go; r.Go = delegate { Toast(L.T("Tracing 1.1.1.1 and placing it on the map (10-30 s)...")); OpenWorld("1.1.1.1", null, false, null, 2); }; }   /* 1 Dec: the saved drawing opens at once; this draws it again */
                }
                else if (v == "walk") r.Go = WalkOpen;
                rows.Add(r);
            }
            return rows;
        }
        List<SayRow> LabPlayRows()
        {
            return new List<SayRow> {
                new SayRow { Icon = "tool", Head = L.T("Break it"), Line = L.T("Pick a fault and watch where the packet dies."), Go = delegate { OpenLab(null, true); } },
                new SayRow { Icon = "firewall", Head = L.T("Challenges"), Line = L.T("8 broken networks. Find the fault."), Go = delegate { OpenLab(null, false, "chal", false); } },
                new SayRow { Icon = "house", Head = L.T("Example homes"), Line = L.T("A gamer, a trader, a streamer: ready to break."), Go = LabExampleMenu },
                new SayRow { Icon = "play", Head = L.T("Multicast theater"), Line = L.T("How one TV channel reaches many homes."), Go = delegate { OpenLab(null, false, "mcast", false); } },
                new SayRow { Icon = "tower", Head = L.T("Cellular: phone to internet"), Line = L.T("How a phone joins, and what breaks where."), Go = delegate { OpenLab(null, false, "cell", false); } } };
        }
        void LabExampleMenu() { var m = Menus.Make(); foreach (var ex in LabExamples) { string id = ex[0]; m.Items.Add(L.T(ex[1]), null, delegate { OpenLab(null, false, "ex", false, id, null); }); } Menus.LetGo(m); m.Show(Cursor.Position); }
        List<SayRow> LabSavedRows()
        {
            if (labSaved == null) return new List<SayRow> { new SayRow { Icon = "route", Head = L.T("Looking...") } }; if (labSaved.Count == 0) return new List<SayRow> { new SayRow { Icon = "route", Head = L.T("None yet"), Line = L.T("Every drawing you change is kept here, on this PC.") } };
            var rows = labSaved.Take(24).Select(d => { string id = d[0]; return new SayRow { Icon = "route", Head = d[1], Line = d[2], Go = delegate { OpenLab(null, false, "file", false, id, null); } }; }).ToList();
            rows.Add(new SayRow { Icon = "database", Head = L.T("Save a copy of all my diagrams"), Line = labSaved.Count > 24 ? string.Format(CultureInfo.CurrentCulture, L.T("and {0} more - Open a file... in the lab lists them all"), labSaved.Count - 24) : "", Go = LabExport }); return rows;
        }
    }
}
