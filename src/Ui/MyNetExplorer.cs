// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet › Live Explorer (5 Dec 2026, Adeeb's go): its own window over the same watcher (MyNet) - it never starts a second one.
// The map zooms (wheel) and pans (drag); hovering a country shows its apps and addresses; the list on the right switches
// between countries and apps, and picking an app keeps only its countries on the map.
// Quiet by design: lines to countries with connections open now brighten and dim slowly (about 12 frames a second, only while
// watching, visible, not paused and Windows' "Show animations" on) - no moving packets. Hidden or minimized, nothing is drawn;
// closed, everything is let go. Colours: the same app colours as the My Internet tab (FullView.AppRanks).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed class MyNetExplorer : Form
    {
        readonly FullView fv; readonly DB canvas; readonly Timer timer;
        float S;
        int ver = -1; bool paused; bool byApp; string onlyApp = "";
        float zoom = 1; PointF pan = PointF.Empty;          /* pan in map pixels at this zoom */
        Bitmap baseBmp; string baseKey = ""; PointF bmpPan;   /* the countries drawn once per size, zoom, pan and shading */
        bool dragging; Point dragFrom; PointF panFrom;
        Point mouse = new Point(-1, -1);
        readonly List<Tuple<RectangleF, Action, string>> hits = new List<Tuple<RectangleF, Action, string>>();
        readonly List<Tuple<PointF, MyNet.Place>> dots = new List<Tuple<PointF, MyNet.Place>>();
        RectangleF mapRect;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        public MyNetExplorer(FullView owner)
        {
            fv = owner; S = Draw.S;   /* the app's own scale (DeviceDpi isn't on every runtime) */
            Text = L.T("My Internet") + " - " + L.T("Live Explorer"); Icon = owner.Icon; ShowInTaskbar = true; KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent; Size = new Size((int)(1100 * S), (int)(680 * S)); MinimumSize = new Size((int)(720 * S), (int)(460 * S));
            BackColor = Theme.Card; if (L.IsRtl) { RightToLeft = RightToLeft.Yes; RightToLeftLayout = true; }
            canvas = new DB { Dock = DockStyle.Fill, BackColor = Theme.Card };
            canvas.Paint += delegate(object s, PaintEventArgs e) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.TextRenderingHint = Draw.WindowText; PaintAll(e.Graphics); };
            canvas.MouseMove += OnMove; canvas.MouseDown += OnDown; canvas.MouseUp += OnUp; canvas.MouseWheel += OnWheel;
            canvas.MouseLeave += delegate { mouse = new Point(-1, -1); if (hoverCc != null) { hoverCc = null; MapInvalidate(); } };   /* the card only: the map, never the window */
            Controls.Add(canvas);
            timer = new Timer { Interval = 500 }; timer.Tick += OnTick; timer.Start();
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            Resize += delegate { Retime(); };
            FormClosed += delegate { timer.Stop(); timer.Dispose(); if (zoomDone != null) { zoomDone.Stop(); zoomDone.Dispose(); } if (baseBmp != null) { baseBmp.Dispose(); baseBmp = null; } };
        }

        // the glow pulses for 8 s after something new is seen, then holds still (redraw hunt 13 Dec: it ran 12 frames a second for as
        // long as the window was open)
        long glowUntil = 8000; string glowSig = "";
        string hoverCc;   /* the country whose card shows; null: none */
        void MapInvalidate() { if (mapRect.Width > 0) canvas.Invalidate(Rectangle.Round(RectangleF.Inflate(mapRect, 4, 4))); else canvas.Invalidate(); }
        bool Animating { get { var v = MyNet.Current; return Visible && WindowState != FormWindowState.Minimized && !paused && Motion.On && clock.ElapsedMilliseconds < glowUntil && v.Running && v.Places.Any(p => p.Active > 0); } }
        void Retime() { int want = Animating ? 80 : 500; if (timer.Interval != want) timer.Interval = want; }
        void OnTick(object s, EventArgs e)
        {
            if (WindowState == FormWindowState.Minimized || !Visible) return;   /* hidden: nothing drawn */
            Retime();
            if (MyNet.Version != ver)
            {
                ver = MyNet.Version;
                // hunt 19 H3-6: the glow is for a change you can see (a country lit or gone dark) - a publish every second kept it going for good
                var v0 = MyNet.Current; string sig = v0 == null ? "" : string.Join(",", v0.Places.Where(p => p.Active > 0).Select(p => p.Cc).OrderBy(c => c, StringComparer.Ordinal));
                if (sig != glowSig) { glowSig = sig; glowUntil = clock.ElapsedMilliseconds + 8000; Retime(); }
                canvas.Invalidate();
            }
            else if (Animating && mapRect.Width > 0) canvas.Invalidate(Rectangle.Round(mapRect));   /* the glow: the map only */
        }

        // ---------- painting
        void PaintAll(Graphics g)
        {
            var v = MyNet.Current; float W = canvas.ClientSize.Width, H = canvas.ClientSize.Height;
            // a map-only repaint (glow, drag, hover card): the bar, the side list and their click areas stay as they are
            if (mapRect.Width > 0 && RectangleF.Inflate(mapRect, 5, 5).Contains(g.ClipBounds)) { dots.Clear(); PaintMap(g, v); PaintHover(g); return; }
            hits.Clear(); dots.Clear();
            float top = 56 * S, sideW = Math.Min(300 * S, W * 0.3f);
            PaintBar(g, v, W);
            mapRect = new RectangleF(12 * S, top, W - sideW - 36 * S, H - top - 40 * S);
            PaintMap(g, v);
            PaintSide(g, v, new RectangleF(mapRect.Right + 12 * S, top, sideW, H - top - 12 * S));
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T("Country = where the address is registered, not where the server stands.") + "  " + L.T("Wheel: zoom · drag: move"), Draw.fSmall, mb, 14 * S, H - 30 * S);
            PaintHover(g);
        }
        void PaintBar(Graphics g, MyNet.View v, float W)
        {
            using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(FullView.MyNetStatus(v), Draw.fHead, ib, 16 * S, 16 * S);
            float x = W - 16 * S;
            Func<string, bool?, Action, float> btn = (t, on, a) =>   /* on: one of two views, or null for a plain button */
            {
                var sz = g.MeasureString(t, Draw.fBody); var r = new RectangleF(x - sz.Width - 28 * S, 12 * S, sz.Width + 28 * S, 32 * S);
                using (var b = new SolidBrush(on.HasValue ? Kit.Pick(g, r, on.Value) : Kit.Btn(g, r, false))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(t, Draw.fBody, b, r, cf);
                hits.Add(Tuple.Create(r, a, t)); x = r.X - 8 * S; return r.X;
            };
            if (v.Running) btn(L.T("Stop"), null, delegate { MyNet.Stop(); canvas.Invalidate(); });
            else btn(L.T("Live"), null, delegate { MyNet.Start(fv.Monitor, MyNet.Live); canvas.Invalidate(); });
            if (Motion.On) btn(paused ? L.T("Resume animation") : L.T("Pause animation"), null, delegate { paused = !paused; Retime(); canvas.Invalidate(); });   /* animations off in Windows: nothing to pause */
            btn(L.T("Reset view"), null, delegate { zoom = 1; pan = PointF.Empty; canvas.Invalidate(); });
            btn(L.T("Apps"), byApp, delegate { byApp = true; canvas.Invalidate(); });
            btn(L.T("Countries"), !byApp, delegate { byApp = false; onlyApp = ""; canvas.Invalidate(); });
        }
        // the world in this window's pixels at the zoom and pan
        RectangleF World() { float w = mapRect.Width * zoom, h = WorldMap.HeightFor(w); return new RectangleF(mapRect.X + (mapRect.Width - w) / 2 + pan.X, mapRect.Y + (mapRect.Height - h) / 2 + pan.Y, w, h); }   /* centred in the window, then zoomed and moved */
        void PaintMap(Graphics g, MyNet.View v)
        {
            Kit.Box(g, mapRect, 14 * S);
            var places = ShownPlaces(v); int topN = places.Count > 0 ? Math.Max(1, places.Max(p => p.Flows)) : 1;
            var world = World();
            string key = (int)mapRect.Width + "x" + (int)mapRect.Height + "|" + zoom.ToString("0.00", CultureInfo.InvariantCulture) + (Theme.Dark ? "d" : "l") + "|" + onlyApp + "|" + string.Join(",", places.Select(p => p.Cc + ":" + (int)Math.Round(4 * Math.Log(1 + p.Flows) / Math.Log(1 + topN))));
            bool zooming = baseBmp != null && clock.ElapsedMilliseconds < zoomingUntil;   /* 19 Dec (H5-21): while the wheel turns, the last drawing is stretched - the world is drawn again once it stops */
            if (!dragging && !zooming && (baseBmp == null || baseKey != key || bmpPan != pan))
            {
                if (baseBmp != null) baseBmp.Dispose();
                baseBmp = new Bitmap(Math.Max(1, (int)mapRect.Width), Math.Max(1, (int)mapRect.Height)); baseKey = key; bmpPan = pan; bmpWorld = world;
                var shade = places.ToDictionary(p => p.Cc, p => p.Flows, StringComparer.OrdinalIgnoreCase);
                WorldMap.Paint(baseBmp, c => { int n; return shade.TryGetValue(c.Cc, out n) ? Kit.Mix(Theme.Track, Theme.Blue, 0.25f + 0.5f * (float)(Math.Log(1 + n) / Math.Log(1 + topN))) : Theme.Track; },
                    new RectangleF(world.X - mapRect.X, world.Y - mapRect.Y, world.Width, world.Height));
            }
            var clip = g.Clip; g.SetClip(mapRect);
            if (baseBmp != null && zooming && bmpWorld.Width > 0 && bmpWorld.Height > 0)
            {
                float sx = world.Width / bmpWorld.Width, sy = world.Height / bmpWorld.Height;
                g.DrawImage(baseBmp, new RectangleF(world.X + (mapRect.X - bmpWorld.X) * sx, world.Y + (mapRect.Y - bmpWorld.Y) * sy, baseBmp.Width * sx, baseBmp.Height * sy));
            }
            else if (baseBmp != null) g.DrawImageUnscaled(baseBmp, (int)(mapRect.X + pan.X - bmpPan.X), (int)(mapRect.Y + pan.Y - bmpPan.Y));   /* while dragging: the last drawing, moved */
            float glow = Animating ? (float)(0.5 + 0.5 * Math.Sin(clock.Elapsed.TotalSeconds * 2.2)) : 0.6f;   /* still: a steady middle brightness */
            var shown = new MyNet.View { Places = places };
            fv.MyNetArcs(g, world, shown, 50, glow, FullView.AppRanks(v));
            foreach (var p in places.Take(80)) { var c = WorldMap.Find(p.Cc); if (c != null) dots.Add(Tuple.Create(WorldMap.Proj(c.Lon, c.Lat, world), p)); }
            g.Clip = clip; clip.Dispose();
        }
        List<MyNet.Place> ShownPlaces(MyNet.View v)
        {
            if (onlyApp == "") return v.Places;
            return v.Places.Where(p => p.Apps.Any(a => a.Key.Equals(onlyApp, StringComparison.OrdinalIgnoreCase))).ToList();
        }
        void PaintSide(Graphics g, MyNet.View v, RectangleF r)
        {
            Kit.Box(g, r, 14 * S); float x = r.X + 16 * S, y = r.Y + 14 * S, w = r.Width - 32 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                string was = FullView.MyNetWas(v);   /* stopped: the last look, with its time, never "now" */
                g.DrawString(string.Format(L.T(was != "" ? "{0} connections · {1} open at {2}" : "{0} connections · {1} open now"), v.Unique.ToString("N0", CultureInfo.CurrentCulture), v.Active.ToString("N0", CultureInfo.CurrentCulture), was), Draw.fSmall, mut, new RectangleF(x, y, w, 20 * S), nf); y += 28 * S;
                var ranks = FullView.AppRanks(v);
                var rows = byApp
                    ? v.Apps.Select(a => Tuple.Create(FullView.AppLabel(a.Name), a.Flows, a.Active, a.Countries == 1 ? L.T("1 country") : string.Format(L.T("{0} countries"), a.Countries))).ToList()
                    : ShownPlaces(v).Select(p => Tuple.Create(FullView.CountryLabel(p.Cc), p.Flows, p.Active, string.Join(", ", p.Apps.Take(3).Select(a => FullView.AppLabel(a.Key))))).ToList();
                var cols = byApp ? v.Apps.Select(a => FullView.AppColor(ranks, a.Name)).ToList() : ShownPlaces(v).Select(p => FullView.AppColor(ranks, p.Apps.Count > 0 ? p.Apps[0].Key : null)).ToList();
                int top = rows.Count > 0 ? Math.Max(1, rows.Max(z => z.Item2)) : 1;
                if (byApp && onlyApp != "") { var cr = new RectangleF(x, y, w, 22 * S); using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString("‹ " + L.T("Show all apps"), Draw.fSmall, bb, cr, nf); hits.Add(Tuple.Create(cr, (Action)delegate { onlyApp = ""; canvas.Invalidate(); }, L.T("Show all apps"))); y += 26 * S; }
                for (int ri = 0; ri < rows.Count; ri++)
                {
                    var row = rows[ri];
                    if (y > r.Bottom - 44 * S) { g.DrawString(string.Format(L.T("+{0} more"), rows.Count - ri), Draw.fSmall, mut, x, y); break; }
                    string rowApp = byApp && row.Item1 == L.T("Unknown app") ? "?" : row.Item1;
                    bool sel = byApp && rowApp.Equals(onlyApp, StringComparison.OrdinalIgnoreCase);
                    var rr = new RectangleF(x - 6 * S, y - 4 * S, w + 12 * S, 44 * S);
                    if (sel) Theme.Fill(g, rr, 8 * S, Theme.BlueSoft);
                    var col = cols[ri];
                    using (var db = new SolidBrush(col)) g.FillEllipse(db, x, y + 6 * S, 9 * S, 9 * S);
                    g.DrawString(row.Item1, Draw.fBodyB, ink, new RectangleF(x + 16 * S, y, w - 66 * S, 20 * S), nf);
                    var ns = row.Item2.ToString("N0", CultureInfo.CurrentCulture); var nsz = g.MeasureString(ns, Draw.fSmall); g.DrawString(ns, Draw.fSmall, mut, x + w - nsz.Width, y + 2 * S);
                    Theme.Fill(g, new RectangleF(x, y + 22 * S, w, 4 * S), 2 * S, Theme.Track);
                    Theme.Fill(g, new RectangleF(x, y + 22 * S, Math.Max(3 * S, w * row.Item2 / (float)top), 4 * S), 2 * S, row.Item3 > 0 ? col : Kit.Mix(Theme.Track, col, 0.5f));
                    g.DrawString(row.Item4, Draw.fTiny, mut, new RectangleF(x, y + 27 * S, w, 14 * S), nf);
                    if (byApp) { string app = rowApp; hits.Add(Tuple.Create(rr, (Action)delegate { onlyApp = onlyApp == app ? "" : app; canvas.Invalidate(); }, app)); }
                    y += 50 * S;
                }
                if (rows.Count == 0) g.DrawString(Cfg.WorldCc ? L.T("Nothing seen yet - press Live") : L.T("Countries show once the lists are on"), Draw.fSmall, mut, new RectangleF(x, y, w, 40 * S));
            }
        }
        // hovering a country's dot: its name, how many, which apps, a few addresses
        void PaintHover(Graphics g)
        {
            if (mouse.X < 0 || dragging) return;
            var near = dots.Where(d => Math.Abs(d.Item1.X - mouse.X) < 10 * S && Math.Abs(d.Item1.Y - mouse.Y) < 10 * S).OrderBy(d => Math.Abs(d.Item1.X - mouse.X) + Math.Abs(d.Item1.Y - mouse.Y)).FirstOrDefault();
            if (near == null) return; var p = near.Item2;   /* NearDot: the same pick */
            string was = FullView.MyNetWas(MyNet.Current);
            var lines = new List<string> { FullView.CountryLabel(p.Cc), was != "" ? string.Format(L.T("{0} connections · {1} open at {2}"), p.Flows, p.Active, was) : string.Format(L.T("{0} connections · {1} open now"), p.Flows, p.Active) };
            lines.AddRange(p.Apps.Take(4).Select(a => FullView.AppLabel(a.Key) + " · " + a.Value));
            lines.AddRange(p.Ips.Take(4));
            float w = lines.Max(l => g.MeasureString(l, Draw.fSmall).Width) + 24 * S, h = lines.Count * 19 * S + 16 * S;
            float x = Math.Max(mapRect.X + 4, Math.Min(mouse.X + 14 * S, mapRect.Right - w - 4 * S)), y = Math.Max(mapRect.Y + 4, Math.Min(mouse.Y + 14 * S, mapRect.Bottom - h - 4 * S));   /* kept inside the map, so a map-only repaint clears it */
            var r = new RectangleF(x, y, w, h); Theme.Fill(g, r, 10 * S, Theme.Card); Theme.Stroke(g, r, 10 * S, Theme.Line, 1);
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted))
                for (int i = 0; i < lines.Count; i++) g.DrawString(lines[i], i == 0 ? Draw.fBodyB : Draw.fSmall, i == 0 ? ink : mut, x + 12 * S, y + 8 * S + i * 19 * S);
        }

        // ---------- the mouse
        void OnMove(object s, MouseEventArgs e)
        {
            if (dragging) { pan = new PointF(panFrom.X + e.X - dragFrom.X, panFrom.Y + e.Y - dragFrom.Y); canvas.Invalidate(Rectangle.Round(mapRect)); return; }
            mouse = e.Location;
            canvas.Cursor = hits.Any(h => h.Item1.Contains(e.Location)) ? Cursors.Hand : mapRect.Contains(e.Location) && zoom > 1 ? Cursors.SizeAll : Cursors.Default;
            // the card follows the mouse over a dot; over empty map nothing changes, so nothing is drawn (it was the map on every move)
            var near = mapRect.Contains(e.Location) && !dragging ? NearDot(e.Location) : null;
            if (near != null || hoverCc != null) { hoverCc = near; MapInvalidate(); }
        }
        string NearDot(Point m)
        {
            var near = dots.Where(d => Math.Abs(d.Item1.X - m.X) < 10 * S && Math.Abs(d.Item1.Y - m.Y) < 10 * S).OrderBy(d => Math.Abs(d.Item1.X - m.X) + Math.Abs(d.Item1.Y - m.Y)).FirstOrDefault();
            return near == null ? null : near.Item2.Cc;
        }
        void OnDown(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            var h = hits.FirstOrDefault(z => z.Item1.Contains(e.Location)); if (h != null) { h.Item2(); return; }
            if (mapRect.Contains(e.Location)) { dragging = true; dragFrom = e.Location; panFrom = pan; }
        }
        void OnUp(object s, MouseEventArgs e) { if (dragging) { dragging = false; Clamp(); canvas.Invalidate(); } }
        void OnWheel(object s, MouseEventArgs e)
        {
            if (!mapRect.Contains(e.Location)) return;
            var w0 = World(); float fx = (e.X - w0.X) / w0.Width, fy = (e.Y - w0.Y) / w0.Height;   /* the point under the mouse stays put */
            float old = zoom; zoom = Math.Max(1f, Math.Min(8f, zoom * (e.Delta > 0 ? 1.25f : 0.8f))); if (Math.Abs(old - zoom) < 0.001f) return;
            var w1 = World(); pan = new PointF(pan.X + (e.X - (w1.X + fx * w1.Width)), pan.Y + (e.Y - (w1.Y + fy * w1.Height)));
            Clamp(); zoomingUntil = clock.ElapsedMilliseconds + 250; canvas.Invalidate();
            if (zoomDone == null) { zoomDone = new System.Windows.Forms.Timer { Interval = 280 }; zoomDone.Tick += delegate { zoomDone.Stop(); if (!IsDisposed) canvas.Invalidate(); }; }
            zoomDone.Stop(); zoomDone.Start();
        }
        long zoomingUntil; System.Windows.Forms.Timer zoomDone; RectangleF bmpWorld;
        void Clamp()
        {
            if (zoom <= 1.001f) { pan = PointF.Empty; return; }
            float w = mapRect.Width * zoom, h = WorldMap.HeightFor(w), mx = (w - mapRect.Width) / 2, my = Math.Max(0, (h - mapRect.Height) / 2);
            pan = new PointF(Math.Max(-mx, Math.Min(mx, pan.X)), Math.Max(-my, Math.Min(my, pan.Y)));
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); Retime(); }
    }
}
