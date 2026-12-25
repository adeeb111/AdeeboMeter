// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Walk my home (Lab, 1.1.9): the page side of HomeWalk.cs. It opens inside the Lab page - not a tab of its own - and Your Wi-Fi
// links to it. Pick a room, stand still 10 seconds, see the rooms side by side; New walk keeps the last one to compare with.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        static readonly string[] WalkRooms = { "Living room", "Bedroom", "Kitchen", "Office", "Bathroom", "Upstairs", "Basement" };
        FlowLayoutPanel walkBar; RoundBox walkName; PillButton walkGo; bool walkOn; List<HomeWalk.Walk> walks; string walkRename = ""; volatile bool walkBusy, walkStop; volatile int walkLeft; string walkRoom = "", walkNote = ""; Rectangle walkCount;

        Control BuildWalkBar()
        {
            walkBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, Sc(60)), BackColor = Theme.Card, Padding = new Padding(Sc(20), Sc(12), Sc(8), Sc(4)), WrapContents = true, Visible = false };
            var back = new PillButton("‹ " + L.T("Lab"), PillButton.K.Chip) { Action = true }; back.Click += delegate { WalkClose(); };
            walkName = new RoundBox(Sc(240), Draw.fInput, L.T("Another room...")) { Margin = new Padding(Sc(10), 0, 0, 0) }; walkName.Box.MaxLength = 30;
            walkGo = new PillButton(L.T("Measure here"), PillButton.K.Primary) { Margin = new Padding(Sc(10), 0, 0, 0) }; walkGo.Click += delegate { if (walkBusy) walkStop = true; else WalkEnter(); };
            walkName.Box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (!walkBusy) WalkEnter(); } };
            walkBar.Controls.Add(back); walkBar.Controls.Add(walkName); walkBar.Controls.Add(walkGo); return walkBar;
        }
        List<HomeWalk.Walk> Walks { get { return walks ?? (walks = HomeWalk.Load()); } }
        void WalkKeep() { var copy = Walks.ToList(); ThreadPool.QueueUserWorkItem(delegate { try { HomeWalk.Save(copy); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("walk save: " + e.Message); } }); }
        // the box: a new room to measure, or the new name of the one being renamed
        void WalkEnter()
        {
            if (walkRename == "") { WalkMeasure(walkName.Box.Text); return; }
            string to = Program.Plain(walkName.Box.Text.Trim()); var w = Walks.LastOrDefault(); var r = w == null ? null : w.Rooms.FirstOrDefault(z => z.Name == walkRename);
            if (to == "") { walkNote = L.T("Type the new name first."); labCanvas.Invalidate(); return; }
            if (r != null && w.Rooms.Any(z => z != r && string.Equals(z.Name, to, StringComparison.CurrentCultureIgnoreCase))) { walkNote = "\"" + to + "\" " + L.T("is already a room - pick another name, or remove that one first."); labCanvas.Invalidate(); return; }
            if (r != null) { r.Name = to; WalkKeep(); } WalkRenameEnd();
        }
        void WalkRenameEnd() { walkRename = ""; walkNote = ""; walkName.Box.Text = ""; walkGo.Text = L.T("Measure here"); labCanvas.Invalidate(); }
        internal void WalkOpen() { walkOn = true; walkNote = ""; walkBar.Visible = true; tab = "lab"; ShowTab(); SyncNav(); labCanvas.AutoScrollPosition = Point.Empty; labCanvas.Invalidate(); }
        void WalkClose() { if (walkRename != "") WalkRenameEnd(); walkStop = true; walkOn = false; walkBar.Visible = false; labCanvas.AutoScrollPosition = Point.Empty; labCanvas.Invalidate(); }
        void WalkMeasure(string room)
        {
            if (walkRename != "") WalkRenameEnd();
            room = Program.Plain((room ?? "").Trim()); if (walkBusy) return;
            if (room == "") { walkNote = L.T("Type the room's name, or pick one below."); labCanvas.Invalidate(); return; }
            walkBusy = true; walkStop = false; walkRoom = room; walkLeft = HomeWalk.Seconds; walkNote = ""; walkGo.Text = L.T("Stop"); labCanvas.Invalidate();
            new Thread(() =>
            {
                HomeWalk.Room r = null; string note = "";
                try { r = HomeWalk.Measure(room, M, () => walkStop || IsDisposed, n => { walkLeft = n; try { BeginInvoke((Action)delegate { if (tab == "lab" && walkOn) labCanvas.Invalidate(walkCount); }); } catch (InvalidOperationException) { } }); if (r == null) note = L.T("This PC isn't on Wi-Fi right now."); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("walk: " + e.Message); note = L.T("Couldn't measure here - try again."); }
                bool stopped = walkStop; walkBusy = false;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        walkGo.Text = L.T("Measure here"); walkNote = stopped ? "" : note;
                        if (r != null && !stopped)
                        {
                            if (Walks.Count == 0 || walks[walks.Count - 1].Rooms.Any(z => HomeWalk.OtherNet(z, r))) walks.Add(new HomeWalk.Walk()); if (walks.Count > 2) walks.RemoveRange(0, walks.Count - 2);   /* another network is another walk */
                            var w = walks[walks.Count - 1]; int at = w.Rooms.FindIndex(z => string.Equals(z.Name, r.Name, StringComparison.CurrentCultureIgnoreCase));
                            if (at >= 0) w.Rooms[at] = r; else if (w.Rooms.Count < HomeWalk.MaxRooms) w.Rooms.Add(r); else walkNote = L.T("That's the most rooms one walk holds.");
                            walkName.Box.Text = ""; WalkKeep();
                        }
                        labCanvas.Invalidate();
                    });
                }
                catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "walk my home", Priority = ThreadPriority.BelowNormal }.Start();
        }
        void WalkNew() { if (walkBusy) return; if (Walks.Count > 0 && walks[walks.Count - 1].Rooms.Count == 0) return; walks.Add(new HomeWalk.Walk()); if (walks.Count > 2) walks.RemoveRange(0, walks.Count - 2); walkNote = ""; labCanvas.Invalidate(); }

        float PaintWalk(Graphics g, float x, float y, float w)
        {
            var now = Walks.Count > 0 ? walks[walks.Count - 1] : new HomeWalk.Walk(); var before = walks.Count > 1 ? walks[walks.Count - 2] : null;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                y = Kit.Header(g, x, y, w, "wifi", "Walk my home", "Stand in a room, pick its name, and keep still for 10 seconds.", "learn") + 4 * S;
                // the rooms to pick from; one already measured has its dot and can be measured again
                float cx = x;
                foreach (var n in WalkRooms.Select(z => L.T(z)).Concat(now.Rooms.Select(r => r.Name)).Distinct(StringComparer.CurrentCultureIgnoreCase))
                {
                    string name = n; var zs = g.MeasureString(name, Draw.fBody); var done = now.Rooms.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.CurrentCultureIgnoreCase)); float cw = zs.Width + (done != null ? 44 : 28) * S; if (cx + cw > x + w && cx > x) { cx = x; y += 40 * S; }
                    var r0 = new RectangleF(cx, y, cw, 32 * S); bool me = walkBusy && string.Equals(walkRoom, name, StringComparison.CurrentCultureIgnoreCase); Theme.Fill(g, r0, 16 * S, me ? Theme.BlueSoft : Theme.Card); Theme.Stroke(g, r0, 16 * S, me ? Theme.Blue : Theme.Line, me ? 1.5f * S : 1);
                    if (done != null) Draw.LvDot(g, HomeWalk.Level(done), r0.X + 13 * S, r0.Y + 12 * S, 8 * S, 8 * S);
                    g.DrawString(name, Draw.fBody, ink, r0.X + (done != null ? 28 : 14) * S, r0.Y + (32 * S - zs.Height) / 2); Act(labCanvas, r0, delegate { WalkMeasure(name); }, name); cx = r0.Right + 8 * S;
                }
                y += 48 * S;
                if (walkBusy)
                {
                    var br = new RectangleF(x, y, w, 64 * S); Theme.Fill(g, br, 14 * S, Theme.BlueSoft); var sp = labCanvas.AutoScrollPosition; walkCount = Rectangle.Ceiling(new RectangleF(br.X + sp.X, br.Y + sp.Y, br.Width, br.Height));
                    using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString(string.Format(L.T("{0}: stay still, {1} s left"), walkRoom, walkLeft), Draw.fBodyB, bb, new RectangleF(x + 18 * S, y + 14 * S, w - 36 * S, 22 * S), nf);
                    var tr = new RectangleF(x + 18 * S, y + 44 * S, w - 36 * S, 5 * S); Theme.Fill(g, tr, 2.5f * S, Theme.Track); Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(5 * S, tr.Width * (HomeWalk.Seconds - walkLeft) / HomeWalk.Seconds), tr.Height), 2.5f * S, Theme.Blue); y = br.Bottom + 14 * S;
                }
                if (walkNote != "") { using (var nb = new SolidBrush(Theme.LvText(1))) g.DrawString(walkNote, Draw.fBodyB, nb, new RectangleF(x, y, w, 22 * S), nf); y += 32 * S; }
                // the home in one sentence, and what to do
                var v = HomeWalk.Verdict(now);
                if (v[1] != "")
                {
                    int lv = int.Parse(v[0], CultureInfo.InvariantCulture); float tw = w - 60 * S, hh = Draw.Measure(v[1], Draw.fBig, (int)tw).Height, th = v[2] == "" ? 0 : Draw.Measure(v[2], Draw.fBody, (int)tw).Height + 4 * S; var vr = new RectangleF(x, y, w, 18 * S + hh + th + 16 * S); Kit.Box(g, vr, 14 * S);
                    Draw.LvDot(g, lv, x + 18 * S, y + 18 * S + hh / 2 - 6 * S, 12 * S, 12 * S); g.DrawString(v[1], Draw.fBig, ink, new RectangleF(x + 42 * S, y + 16 * S, tw, hh + 4)); if (th > 0) g.DrawString(v[2], Draw.fBody, sub, new RectangleF(x + 42 * S, y + 20 * S + hh, tw, th)); y = vr.Bottom + 16 * S;
                }
                // location off: what's missing, and where to turn it on
                if (now.Rooms.Any(r => r.Hidden))
                {
                    string t = L.T("Windows hides the signal because location is off, so only the delay is measured. If the switch is grey, your company controls it."), bt = L.T("Open setting"); var bz = g.MeasureString(bt, Draw.fBtn); float tw = w - bz.Width - 76 * S, th = Draw.Measure(t, Draw.fBody, (int)tw).Height, hh = Math.Max(56 * S, th + 24 * S);
                    Theme.Fill(g, new RectangleF(x, y, w, hh), 12 * S, Theme.LvSoft(1)); g.DrawString(t, Draw.fBody, ink, new RectangleF(x + 18 * S, y + (hh - th) / 2, tw, th + 4)); var br = new RectangleF(x + w - bz.Width - 42 * S, y + (hh - 34 * S) / 2, bz.Width + 28 * S, 34 * S);
                    Theme.Fill(g, br, 10 * S, Theme.Card); Theme.Stroke(g, br, 10 * S, Theme.Line, 1); using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString(bt, Draw.fBtn, bb, br.X + 14 * S, br.Y + (34 * S - bz.Height) / 2); Act(labCanvas, br, delegate { SecFix("ms-settings:privacy-location"); }, bt); y += hh + 16 * S;
                }
                // the rooms: best signal first - bars, then the numbers in one quiet line
                int cols = w > 1240 * S ? 4 : w > 840 * S ? 3 : w > 480 * S ? 2 : 1; float gap = 12 * S, rw = (w - (cols - 1) * gap) / cols, rh = 146 * S; int i = 0;
                foreach (var r in now.Rooms.OrderBy(r => HomeWalk.Level(r) == 3 ? 9 : HomeWalk.Level(r)).ThenByDescending(r => r.Rssi == 0 ? -200 : r.Rssi))
                {
                    var b = new RectangleF(x + (i % cols) * (rw + gap), y + (i / cols) * (rh + gap), rw, rh); i++; int lv = HomeWalk.Level(r); Kit.Box(g, b, 14 * S);
                    g.DrawString(r.Name, Draw.fName, ink, new RectangleF(b.X + 16 * S, b.Y + 14 * S, rw - 84 * S, 24 * S), nf);
                    int bars = r.Signal < 0 && r.Rssi == 0 ? 0 : r.Rssi != 0 ? (r.Rssi >= -60 ? 4 : r.Rssi >= -69 ? 3 : r.Rssi >= -77 ? 2 : 1) : (r.Signal >= 80 ? 4 : r.Signal >= 60 ? 3 : r.Signal >= 45 ? 2 : 1);
                    for (int k = 0; k < 4; k++) { float bh = (6 + k * 5) * S; Theme.Fill(g, new RectangleF(b.Right - 48 * S + k * 8 * S, b.Y + 36 * S - bh, 5 * S, bh), 1.5f * S, k < bars ? Theme.Lv(lv) : Theme.Track); }
                    using (var lb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Sub)) g.DrawString(HomeWalk.Says(r), Draw.fBody, lb, new RectangleF(b.X + 16 * S, b.Y + 44 * S, rw - 32 * S, 22 * S), nf);
                    string nums = string.Join("  ·  ", new[] { r.Rssi != 0 ? r.Rssi + " dBm" : r.Signal >= 0 ? r.Signal + "%" : "", r.Band, double.IsNaN(r.Ms) ? "" : r.Ms.ToString("0", CultureInfo.CurrentCulture) + " ms", !double.IsNaN(r.Loss) && r.Loss >= 1 ? r.Loss.ToString("0", CultureInfo.CurrentCulture) + "% " + L.T("lost") : "" }.Where(z => z != ""));
                    g.DrawString(nums, Draw.fSmall, mut, new RectangleF(b.X + 16 * S, b.Y + 70 * S, rw - 32 * S, 20 * S), nf);
                    var ch = HomeWalk.Change(before, r); if (ch != null) using (var cb = new SolidBrush(ch >= 3 ? Theme.LvText(0) : ch <= -3 ? Theme.LvText(1) : Theme.Muted)) g.DrawString(Math.Abs(ch.Value) < 3 ? L.T("Same as the last walk") : string.Format(L.T(ch > 0 ? "{0} dB better than the last walk" : "{0} dB worse than the last walk"), Math.Abs(ch.Value)), Draw.fSmall, cb, new RectangleF(b.X + 16 * S, b.Y + 92 * S, rw - 32 * S, 20 * S), nf);
                    // rename, remove
                    var room = r; float lx = b.X + 16 * S; if (walkBusy) continue;
                    foreach (var lk in new[] { Tuple.Create(L.T("Rename"), (Action)delegate { walkRename = room.Name; walkName.Box.Text = room.Name; walkName.Box.Focus(); walkName.Box.SelectAll(); walkGo.Text = L.T("Save the new name"); walkNote = ""; labCanvas.Invalidate(); }), Tuple.Create(L.T("Remove"), (Action)delegate { now.Rooms.Remove(room); WalkKeep(); if (walkRename != "") WalkRenameEnd(); labCanvas.Invalidate(); }) })
                    { var zs = g.MeasureString(lk.Item1, Draw.fSmall); var lr = new RectangleF(lx, b.Bottom - 30 * S, zs.Width, zs.Height); using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString(lk.Item1, Draw.fSmall, bb, lr.X, lr.Y); Act(labCanvas, lr, lk.Item2, lk.Item1 + " " + room.Name); lx = lr.Right + 14 * S; }
                }
                y += ((i + cols - 1) / cols) * (rh + gap) + 6 * S;
                if (now.Rooms.Count > 0 && !walkBusy) { var nr = MkBtn(g, L.T("New walk"), x, y, false); Act(labCanvas, nr, WalkNew, L.T("New walk")); g.DrawString(L.T("Moved the router? Walk again and compare."), Draw.fSmall, mut, nr.Right + 12 * S, y + 8 * S); y += 48 * S; }
                g.DrawString(L.T("Only your own router is asked. Kept on this PC."), Draw.fSmall, mut, x, y); y += 26 * S;
            }
            return y;
        }
        // Your Wi-Fi's card: how the last walk went, and the way in. It's here because bad Wi-Fi is noticed here
        float PaintWalkCard(Graphics g, float x, float y, float w)
        {
            var last = Walks.LastOrDefault(z => z.Rooms.Count > 0); var v = HomeWalk.Verdict(last); int lv; int.TryParse(v[0], NumberStyles.None, CultureInfo.InvariantCulture, out lv);
            string t = last == null ? L.T("Find the rooms with bad Wi-Fi, and why") : v[1], bt = L.T(last == null ? "Start" : "Open"); var bz = g.MeasureString(bt, Draw.fBtn); float tw = w - bz.Width - 150 * S, th = Draw.Measure(t, Draw.fBody, (int)tw).Height, hh = Math.Max(72 * S, 36 * S + th + 14 * S);
            var c = new RectangleF(x, y, w, hh); Kit.Box(g, c, 14 * S); Glyphs.Tile(g, "house", new RectangleF(x + 16 * S, y + (hh - 40 * S) / 2, 40 * S, 40 * S), Theme.Blue, 11 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var lb = new SolidBrush(last != null && (lv == 1 || lv == 2) ? Theme.LvText(lv) : Theme.Sub)) { g.DrawString(L.T("Walk my home"), Draw.fBodyB, ink, x + 70 * S, y + 13 * S); g.DrawString(t, Draw.fBody, lb, new RectangleF(x + 70 * S, y + 35 * S, tw, th + 4)); }
            var br = new RectangleF(c.Right - bz.Width - 44 * S, y + (hh - 34 * S) / 2, bz.Width + 28 * S, 34 * S); Theme.Fill(g, br, 10 * S, Theme.BlueSoft); using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString(bt, Draw.fBtn, bb, br.X + 14 * S, br.Y + (34 * S - bz.Height) / 2);
            Hint(linkCanvas, new RectangleF(x, y, w - bz.Width - 60 * S, hh), "link.WALK"); Act(linkCanvas, br, WalkOpen, L.T("Walk my home")); return c.Bottom + 16 * S;
        }
    }
}
