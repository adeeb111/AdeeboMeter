// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== History (2 Jan 2027): one day turning into another, the exact reading
    // under the pointer or a tap, the knob, the row of days you flick through, and Details opening
    sealed partial class FullView
    {
        // ---------- a day's chart: 0 = What's happened, 1 = Time Machine. The lines go from one day's shape to the next in 0.18 s; a gap is a
        // gap from the start. The words and the scale are the new day's at once
        readonly DayChart.Look[] dayLook = new DayChart.Look[2], dayFrom = new DayChart.Look[2]; readonly Bitmap[] dayBack = new Bitmap[2]; readonly Turn[] dayGo = new Turn[2]; readonly DateTime[] dayOf = new DateTime[2];
        readonly int[] dayHot = { -1, -1 }; readonly RectangleF[] dayBox = new RectangleF[2];
        static readonly string[] DaySpot = { "hist.chart", "replay.chart" };
        DB DayOn(int i) { return i == 0 ? changesCanvas : replayCanvas; }
        // the chart's picture is made again; had: there was one before it on this page
        void DayTurned(int i, History.Day d, DateTime day, float w, bool had)
        {
            var look = DayChart.Of(d, w, S); var was = dayLook[i]; bool other = had && was != null && dayOf[i] != day && was.Step == look.Step; dayLook[i] = look; dayOf[i] = day; dayHot[i] = -1; if (!other) return;
            if (dayGo[i] == null) { int k = i; dayGo[i] = new Turn(DayOn(i), "day", delegate { if (!RedrawSpots(DayOn(k), DaySpot[k])) DayOn(k).Invalidate(); if (dayGo[k].T >= 1) DayRest(k); }); }
            if (!dayGo[i].Start(Motion.Menu, true, 15)) return; dayFrom[i] = was; if (dayBack[i] != null) dayBack[i].Dispose();
            dayBack[i] = new Bitmap(Math.Max(1, (int)w), Math.Max(1, (int)(DayChart.High * S)), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(dayBack[i])) { Prep(g); g.Clear(i == 0 ? Theme.Page : Theme.Card); if (i == 0) Kit.Box(g, new RectangleF(0, 0, w, DayChart.High * S)); DayChart.Back(g, d, look, 0, 0, w, S); }
        }
        void DayRest(int i) { dayFrom[i] = null; if (dayBack[i] != null) { dayBack[i].Dispose(); dayBack[i] = null; } }
        void PaintDay(Graphics g, int i, Bitmap full, float x, float y, float w)
        {
            if (dayGo[i] == null || !dayGo[i].Runs || dayGo[i].T >= 1 || dayBack[i] == null || dayFrom[i] == null) { if (full != null) g.DrawImageUnscaled(full, (int)x, (int)y); return; }
            g.DrawImageUnscaled(dayBack[i], (int)x, (int)y); DayChart.Front(g, dayLook[i], dayFrom[i], Motion.Out(dayGo[i].T), (int)x, (int)y, w, S);
        }
        // pointing at the chart, or a tap on it: the reading kept for that minute, as it was written (the line is the middle of a few minutes)
        void DayPoint(int i, Point p, bool tap)
        {
            if (!tap && TouchPan.Finger()) return; var d = i == 0 ? histData : replayData; var c = DayOn(i); int hot = -1; var box = dayBox[i]; if (box.Width > 0) { var sp = c.AutoScrollPosition; box.Offset(sp.X, sp.Y); }
            if (d != null && box.Width > 0 && box.Contains(p) && !replayDrag)
            {
                double sec = (p.X - box.X) / box.Width * 86400, best = 181; for (int k = 0; k < d.M.Count; k++) { var m = d.M[k]; if (m.Length < 6 || double.IsNaN(m[5]) || m[5] < 0) continue; double a = Math.Abs(m[0] - sec); if (a < best) { best = a; hot = k; } }
                if (tap && hot == dayHot[i] && TouchPan.Finger()) hot = -1;   /* the same place again: put away */
            }
            if (hot == dayHot[i]) return; var old = DayReadBox(i, d); dayHot[i] = hot; DayPart(i, old, DayReadBox(i, d));
        }
        // a piece of the chart, where something was and where it is now: the rest of it stays as it is
        RectangleF dayPart;
        void DayPart(int i, RectangleF a, RectangleF b)
        {
            var c = DayOn(i); var u = a.Width <= 0 ? b : b.Width <= 0 ? a : RectangleF.Union(a, b); dayPart = u; if (u.Width <= 0) return; Dictionary<string, RectangleF> sp; RectangleF whole = RectangleF.Empty; if (liveSpots.TryGetValue(c, out sp)) sp.TryGetValue(DaySpot[i], out whole);
            Dictionary<string, KeyValuePair<Color, Action<Graphics>>> pd; KeyValuePair<Color, Action<Graphics>> p; bool moving = dayGo[i] != null && dayGo[i].Runs || i == 1 && sparks.Count > 0;
            if (!moving && whole.Width > 0 && spotPainters.TryGetValue(c, out pd) && pd.TryGetValue(DaySpot[i], out p)) { var r = Rectangle.Ceiling(OnScreen(c, u)); r.Inflate(2, 2); r.Intersect(Rectangle.Inflate(Rectangle.Round(whole), 3, 3)); if (r.Width <= 0 || r.Height <= 0 || PaintSpotNow(c, r, p.Key, p.Value)) return; }
            if (!RedrawSpots(c, DaySpot[i])) c.Invalidate();
        }
        // the reading's line, dot and words
        RectangleF DayReadBox(int i, History.Day d)
        {
            int k = dayHot[i]; if (k < 0 || d == null || k >= d.M.Count || dayBox[i].Width <= 0) return RectangleF.Empty; var at = dayBox[i].X + (float)(d.M[k][0] / 86400) * dayBox[i].Width; var q = DayReadAt(DayRead(d.M[k]), at, dayBox[i]);
            return RectangleF.Union(q, new RectangleF(at - 6 * S, dayBox[i].Y - 6 * S, 12 * S, dayBox[i].Height + 12 * S));
        }
        RectangleF DayReadAt(string t, float at, RectangleF p) { var ts = Draw.Measure(t, Draw.fSmall, 0); float w = ts.Width + 16 * S; return new RectangleF(at + 10 * S + w > p.Right ? at - 10 * S - w : at + 10 * S, p.Y + 2 * S, w, ts.Height + 8 * S); }
        internal static string DayRead(double[] m)
        {
            string t = DateTime.Today.AddSeconds(m[0]).ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + "  ·  " + m[5].ToString("0.#", CultureInfo.CurrentCulture) + " ms";
            return m.Length > 7 && !double.IsNaN(m[7]) && m[7] >= 0 ? t + "  ·  Wi-Fi " + m[7].ToString("0", CultureInfo.CurrentCulture) + "%" : t;
        }
        void PaintDayRead(Graphics g, int i, History.Day d, float x, float y, float w)
        {
            if (!spotOnly) dayBox[i] = DayChart.Plot(x, y, w, S); int k = dayHot[i]; if (k < 0 || d == null || k >= d.M.Count || dayLook[i] == null) return; var m = d.M[k]; if (m.Length < 6) return;
            var p = DayChart.Plot(x, y, w, S); var at = new PointF(p.X + (float)(m[0] / 86400) * p.Width, DayChart.DelayY(dayLook[i], m[5], x, y, w, S)); string t = DayRead(m);
            using (var pen = new Pen(Theme.Muted, 1)) g.DrawLine(pen, at.X, p.Y, at.X, p.Bottom);
            using (var b = new SolidBrush(Theme.Card)) g.FillEllipse(b, at.X - 5 * S, at.Y - 5 * S, 10 * S, 10 * S); using (var b = new SolidBrush(Theme.Blue)) g.FillEllipse(b, at.X - 3.5f * S, at.Y - 3.5f * S, 7 * S, 7 * S);
            var r = DayReadAt(t, at.X, p);
            Theme.Fill(g, r, 8 * S, Theme.Card); Theme.Stroke(g, r, 8 * S, Theme.Line, 1); using (var b = new SolidBrush(Theme.Ink)) Draw.Str(g, t, Draw.fSmall, b, r.X + 8 * S, r.Y + 4 * S);
        }

        // ---------- Time Machine's chart with its knob: it follows the hand at once, and glides there when a button sent it. What the minute was
        // is written at once either way
        Turn knobGo; double knobFrom; float replayUnder; RectangleF replayChart;
        double KnobSec()
        {
            var d = replayData; if (d == null || replayIdx < 0 || replayIdx >= d.M.Count) return -1; double to = d.M[replayIdx][0];
            return knobGo != null && knobGo.Runs ? knobFrom + (to - knobFrom) * Motion.InOut(knobGo.T) : to;
        }
        void KnobGlide(Action move)
        {
            double at = KnobSec(); if (knobGo == null) knobGo = new Turn(replayCanvas, "knob", KnobPaint);
            if (at >= 0) { knobFrom = at; knobGo.Start(Motion.Menu, true, 15); } move();
        }
        float knobWas = -1;
        void KnobPaint()
        {
            double sec = KnobSec(); if (sec < 0 || replayTrack.Width <= 0 || knobWas < 0) { replayCanvas.Invalidate(); return; }
            Func<float, RectangleF> box = x => new RectangleF(x - 12 * S, dayBox[1].Y - 2 * S, 24 * S, replayTrack.Bottom + 12 * S - dayBox[1].Y); DayPart(1, box(knobWas), box(replayTrack.X + (float)(sec / 86400.0) * replayTrack.Width));
        }
        void PaintReplayChart(Graphics g, History.Day data, float x, float y, float w)
        {
            PaintDay(g, 1, replayBmp, x, y, w); var plot = DayChart.Plot(x, y, w, S); double sec = KnobSec(); if (sec < 0) return;
            float cx = replayTrack.X + (float)(sec / 86400.0) * replayTrack.Width, ky = replayTrack.Y + replayTrack.Height / 2; knobWas = cx;
            using (var cur = new Pen(Theme.Ink, 1.5f * S)) g.DrawLine(cur, cx, plot.Y, cx, ky); PaintDayRead(g, 1, data, x, y, w);
            using (var kb = new SolidBrush(Theme.Card)) using (var kp = new Pen(Theme.Blue, 2.5f * S)) { g.FillEllipse(kb, cx - 9 * S, ky - 9 * S, 18 * S, 18 * S); g.DrawEllipse(kp, cx - 9 * S, ky - 9 * S, 18 * S, 18 * S); }
            if (spotOnly && sparks.Count > 0) PaintSparks(g);
        }
        // another minute: the knob now; what is under the chart 25 times a second at most while the hand moves, and always the last one. Nothing
        // above it changes
        Timer underT; int underAt;
        void ReplayMoved()
        {
            KnobPaint(); if (underT != null && underT.Enabled) return;
            int since = unchecked(Environment.TickCount - underAt); if (!replayDrag || since < 0 || since >= 40) { PaintUnder(); return; }
            if (underT == null) { underT = new Timer(); underT.Tick += delegate { underT.Stop(); if (!replayCanvas.IsDisposed) PaintUnder(); }; replayCanvas.Disposed += delegate { underT.Dispose(); }; }
            underT.Interval = Math.Max(1, 40 - since); underT.Start();
        }
        void PaintUnder()
        {
            underAt = Environment.TickCount; int top = (int)(replayUnder + replayCanvas.AutoScrollPosition.Y); replayCanvas.Invalidate(new Rectangle(0, top, replayCanvas.ClientSize.Width, Math.Max(1, replayCanvas.ClientSize.Height - top)));
        }

        // ---------- another day picked: the one on show stays until the new one is read (0.3 s at most), then one turns into the other
        DateTime? dialPick;
        void PickDay(DateTime day)
        {
            if (replayData == null || replayExample || replayLoading || replayDay == null) { dialPick = null; replayDay = day; replayData = null; replayExample = false; ReplayOpen(); return; }
            if (day == replayDay) { if (dialPick != null) { dialPick = null; replayGen++; } ReplayOpen(); return; }
            dialPick = day; int gen = ++replayGen; var wait = new Timer { Interval = 300 };
            Action late = delegate { wait.Stop(); wait.Dispose(); if (gen != replayGen || dialPick != day) return; dialPick = null; replayDay = day; replayData = null; replayLoading = true; replayCanvas.Invalidate(); }; wait.Tick += delegate { late(); }; wait.Start();
            ReplayRead(day, gen, -1, false); if (!RedrawSpots(replayCanvas, "replay.days")) replayCanvas.Invalidate();
        }

        // ---------- the row of days: every day kept, newest first. Drag or flick it and it runs on, slows down and stops at a day; a press picks one
        sealed class DialDay { public DateTime D; public string T; public float X, W; }
        readonly List<DialDay> dial = new List<DialDay>(); float dialX, dialMax; RectangleF dialR; DateTime dialFor; int dialGrab = int.MinValue; float dialX0; bool dialMoved, dialRuns; readonly List<KeyValuePair<int, float>> dialPath = new List<KeyValuePair<int, float>>();
        static string DayName(DateTime d) { return d == DateTime.Today ? L.T("Today") : d == DateTime.Today.AddDays(-1) ? L.T("Yesterday") : d.ToString(AdeeboMeter.Draw.Loc("ddd d MMM"), CultureInfo.CurrentCulture); }
        float DialTo(float x) { return Math.Max(0, Math.Min(dialMax, x)); }
        // the day's edge nearest to there; the far end counts as one
        float DialSnap(float x) { if (x <= 0 || dial.Count == 0) return 0; if (x >= dialMax) return dialMax; return DialTo(dial.Select(d => d.X).Concat(new[] { dialMax }).OrderBy(e => Math.Abs(e - x)).First()); }
        void DialPaint() { if (!RedrawSpots(replayCanvas, "replay.days")) replayCanvas.Invalidate(); }
        void DialStop() { if (dialRuns) Motion.Stop(replayCanvas, "dial"); }
        // run on to there, fast first: tau is how long the speed lasts
        void DialGlide(float to, double tau)
        {
            DialStop(); if (Math.Abs(to - dialX) < 0.5f || Ease.Instant(replayCanvas, true)) { dialX = to; replayCanvas.Invalidate(); return; }
            float from = dialX; double gone = 0; int last = Environment.TickCount; dialRuns = true;
            Motion.Run(replayCanvas, "dial", delegate
            {
                int n = Environment.TickCount; gone += Math.Min(40, Math.Max(1, unchecked(n - last))); last = n; double left = Math.Exp(-gone / tau); dialX = to - (to - from) * (float)left;
                if (Math.Abs(to - dialX) < 0.5f) return false; DialPaint(); return true;
            }, delegate { dialRuns = false; if (dialGrab == int.MinValue) dialX = to; if (!replayCanvas.IsDisposed) replayCanvas.Invalidate(); });   /* the whole page once: where each day can be pressed */
        }
        bool DialHit(Point p) { var r = dialR; var sp = replayCanvas.AutoScrollPosition; r.Offset(sp.X, sp.Y); return dialMax > 0 && r.Contains(p); }
        void DialDown(Point p) { dialMoved = dialRuns; dialGrab = p.X; DialStop(); dialX0 = dialX; dialPath.Clear(); dialPath.Add(new KeyValuePair<int, float>(Environment.TickCount, dialX)); }
        void DialMove(Point p)
        {
            if (dialGrab == int.MinValue) return; int dx = p.X - dialGrab; if (!dialMoved && Math.Abs(dx) < 6 * S) return; dialMoved = true;
            float x = dialX0 - dx; if (x < 0) x /= 3; else if (x > dialMax) x = dialMax + (x - dialMax) / 3;   /* past the end it gives, less and less */
            dialX = x; int now = Environment.TickCount; dialPath.Add(new KeyValuePair<int, float>(now, x)); dialPath.RemoveAll(q => unchecked(now - q.Key) > 100); DialPaint();
        }
        void DialUp()
        {
            if (dialGrab == int.MinValue) return; dialGrab = int.MinValue; if (!dialMoved) return; dialMoved = false; int now = Environment.TickCount; dialPath.RemoveAll(q => unchecked(now - q.Key) > 100);
            double v = 0; if (dialPath.Count > 1) { var a = dialPath[0]; var b = dialPath[dialPath.Count - 1]; int ms = unchecked(b.Key - a.Key); if (ms > 0) v = (b.Value - a.Value) / ms; }
            bool flick = Math.Abs(v) > 0.11; DialGlide(DialSnap(dialX + (flick && !Ease.Instant(replayCanvas, true) ? (float)(v * 260) : 0)), flick ? 260 : 60);
        }
        float PaintDial(Graphics g, List<DateTime> days, float x, float y, float w)
        {
            float h = 28 * S, arrow = 30 * S, end = x + w; var sel = dialPick ?? replayDay;
            if (days.Count > 8)
            {
                string ot = L.T("Older..."); var os = g.MeasureString(ot, Draw.fBody); var or = new RectangleF(end - os.Width - 22 * S, y, os.Width + 22 * S, h); using (var tb = new SolidBrush(Kit.Pick(g, or, false))) Draw.Str(g, ot, Draw.fBody, tb, or.X + 11 * S, y + (h - os.Height) / 2);
                ActNamed(replayCanvas, or, delegate { var pick = PickHistoryDay(days); if (pick != null) { dialPick = null; replayDay = pick; replayData = null; replayExample = false; ReplayOpen(); } }, ot); end = or.X - 8 * S;
            }
            dial.Clear(); float at = 0; foreach (var d in days) { string t = DayName(d); float cw = g.MeasureString(t, Draw.fBody).Width + 22 * S; dial.Add(new DialDay { D = d, T = t, X = at, W = cw }); at += cw + 8 * S; }
            float all = Math.Max(0, at - 8 * S); bool runs = all > end - x + 1; dialR = runs ? new RectangleF(x + arrow + 6 * S, y, Math.Max(40 * S, end - x - 2 * arrow - 12 * S), h) : new RectangleF(x, y, end - x, h); dialMax = runs ? Math.Max(0, all - dialR.Width) : 0;
            if (dialGrab == int.MinValue && !dialRuns)
            {
                dialX = DialTo(dialX); var on = sel == null ? null : dial.FirstOrDefault(d => d.D == sel.Value);
                if (on != null && dialFor != on.D) { dialFor = on.D; if (on.X < dialX) dialX = DialTo(on.X); else if (on.X + on.W > dialX + dialR.Width) dialX = DialSnap(Math.Min(dialMax, on.X + on.W - dialR.Width + 60 * S)); }   /* the day on show is in sight */
            }
            var row = new RectangleF(x, y - 1, end - x, h + 2); PaintDialRow(g, x, end, y); LiveSpot(replayCanvas, "replay.days", row, replayCanvas.BackColor, gg => PaintDialRow(gg, x, end, y));
            foreach (var d in dial)
            {
                var r = RectangleF.Intersect(new RectangleF(dialR.X + d.X - dialX, y, d.W, h), dialR); if (r.Width < 14 * S) continue; var dd = d.D; ActNamed(replayCanvas, r, delegate { if (!dialMoved) PickDay(dd); }, d.T);
            }
            if (runs)
            {
                float page = Math.Max(60 * S, dialR.Width * 0.8f);
                if (dialX > 0.5f) ActNamed(replayCanvas, new RectangleF(x, y, arrow, h), delegate { DialGlide(DialSnap(dialX - page), 70); }, L.T("Newer"));
                if (dialX < dialMax - 0.5f) ActNamed(replayCanvas, new RectangleF(end - arrow, y, arrow, h), delegate { DialGlide(DialSnap(dialX + page), 70); }, L.T("Older"));
            }
            return y + 42 * S;
        }
        void PaintDialRow(Graphics g, float x, float end, float y)
        {
            float h = 28 * S; var sel = dialPick ?? replayDay; var st = g.Save(); g.SetClip(new RectangleF(dialR.X - 1, dialR.Y - 1, dialR.Width + 2, dialR.Height + 2), System.Drawing.Drawing2D.CombineMode.Intersect);
            foreach (var d in dial)
            {
                var r = new RectangleF(dialR.X + d.X - dialX, y, d.W, h); if (r.Right < dialR.X || r.X > dialR.Right) continue; var ts = g.MeasureString(d.T, Draw.fBody);
                using (var tb = new SolidBrush(Kit.Pick(g, r, sel == d.D))) Draw.Str(g, d.T, Draw.fBody, tb, r.X + 11 * S, y + (h - ts.Height) / 2);
            }
            g.Restore(st); if (dialMax <= 0) return; float aw = 30 * S;
            foreach (bool left in new[] { true, false })
            {
                var r = new RectangleF(left ? x : end - aw, y, aw, h); bool can = left ? dialX > 0.5f : dialX < dialMax - 0.5f; if (can) Kit.Pick(g, r, false); float cx = r.X + aw / 2 + (left ? 2 : -2) * S, cy = r.Y + h / 2, k = (left ? -4 : 4) * S;
                using (var p = new Pen(can ? Theme.Ink : Theme.Line, 1.8f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(p, new[] { new PointF(cx, cy - 5 * S), new PointF(cx + k, cy), new PointF(cx, cy + 5 * S) });
            }
        }

        // ---------- What's happened: Details opens downwards from its line
        Turn noteGo; Notes.N noteNew;
        void NoteOpens(Notes.N n) { noteNew = n; if (noteGo == null) noteGo = new Turn(changesCanvas, "note", delegate { if (!RedrawSpots(changesCanvas, "note.open")) changesCanvas.Invalidate(); }); noteGo.Start(Motion.Menu, true, 15); }
        void PaintNoteDeep(Graphics g, Notes.N n, string text, RectangleF r, float tx)
        {
            bool fresh = n == noteNew && noteGo != null; float k = fresh && noteGo.Runs ? 0.25f + 0.75f * Motion.Out(noteGo.T) : 1; var st = g.Save(); if (k < 1) g.SetClip(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height * k + 1), System.Drawing.Drawing2D.CombineMode.Intersect);
            Theme.Fill(g, k < 1 ? new RectangleF(r.X, r.Y, r.Width, Math.Max(16 * S, r.Height * k)) : r, 8 * S, Theme.Soft); using (var sub = new SolidBrush(Theme.Sub)) Draw.Str(g, text, Draw.fSmall, sub, new RectangleF(tx, r.Y + 3 * S, r.Width - 16 * S, r.Height - 4 * S)); g.Restore(st);
            if (fresh) LiveSpot(changesCanvas, "note.open", r, Theme.Card, gg => PaintNoteDeep(gg, n, text, r, tx));
        }

        // the self-test: each of them starts, rests where Motion off is, and a moved minute repaints to what the whole page would be
        internal string HistoryMotionCheck()
        {
            var bad = new List<string>(); int lv = Motion.TestLevel, n0 = Motion.Running; var c = replayCanvas;
            Func<Bitmap> pic = () => { var b = new Bitmap(Math.Max(1, c.Width), Math.Max(1, c.Height)); c.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); return b; };
            Func<Bitmap, Bitmap, int> diff = (a, b) => { int n = 0; for (int y = 0; y < a.Height; y += 2) for (int x = 0; x < a.Width - 24; x += 2) if (a.GetPixel(x, y) != b.GetPixel(x, y)) n++; return n; };
            Action<string> rest = what => { var w = System.Diagnostics.Stopwatch.StartNew(); while (Motion.Running > n0 && w.ElapsedMilliseconds < 4000) { Application.DoEvents(); System.Threading.Thread.Sleep(2); } if (Motion.Running > n0) bad.Add(what + " never rests"); };
            Action<DateTime> show = day => { replayGen++; replayLoading = false; dialPick = null; replayDay = day; replayData = ExampleDay.Make(day); if (day != DateTime.Today) foreach (var m in replayData.M) if (!double.IsNaN(m[5])) m[5] = m[5] * 1.7 + 3; replayIdx = 600; replayGap = -1; replayExample = false; };
            try
            {
                Motion.TestLevel = 0; GoTab("replay"); Application.DoEvents(); var d1 = DateTime.Today; var d2 = d1.AddDays(-1); show(d2); pic().Dispose(); show(d1); using (var end = pic())
                {
                    show(d2); pic().Dispose(); Motion.TestLevel = 2; show(d1); using (var mid = pic()) { if (dayGo[1] == null || !dayGo[1].Runs) bad.Add("the day jumps"); if (diff(mid, end) == 0) bad.Add("no way between two days"); }
                    rest("the day"); if (dayBack[1] != null) bad.Add("its picture is kept"); using (var b = pic()) if (diff(b, end) > 0) bad.Add("the day ends on another picture");
                }
                Motion.TestLevel = 1; show(d2); pic().Dispose(); if (dayGo[1].Runs) bad.Add("Reduced: the lines travel"); Motion.TestLevel = 2; show(d1); pic().Dispose(); rest("the day 2");
                // the knob: a button sends it gliding, the keyboard and the hand put it there; the page after it is the page drawn whole
                ReplayStep(10); if (!knobGo.Runs || replayIdx == 600) bad.Add("no glide"); rest("the knob"); double s1 = KnobSec(); if (s1 != replayData.M[replayIdx][0]) bad.Add("the knob stops elsewhere"); Motion.Key(() => ReplayStep(10)); if (knobGo.Runs) bad.Add("the keyboard waits");
                replayDrag = true; ReplayAt(0.3); if (knobGo.Runs || KnobSec() != replayData.M[replayIdx][0]) bad.Add("the hand is ahead of the knob"); replayDrag = false; AppCtx.Rewind = null;
                // the reading: pointing and a tap say the same, and it is the minute as it was written
                var box = dayBox[1]; var sp = c.AutoScrollPosition; var at = new Point((int)(box.X + sp.X + box.Width * 0.5f), (int)(box.Y + sp.Y + box.Height / 2)); DayPoint(1, at, false); int h1 = dayHot[1]; DayPoint(1, new Point(-99, -99), false); if (dayHot[1] != -1) bad.Add("the reading stays"); DayPoint(1, at, true);
                if (h1 < 0 || dayHot[1] != h1) bad.Add("a tap reads another number"); else if (DayRead(replayData.M[h1]).IndexOf(replayData.M[h1][5].ToString("0.#", CultureInfo.CurrentCulture) + " ms", StringComparison.Ordinal) < 0) bad.Add("not the reading kept"); DayPoint(1, new Point(-99, -99), false);
                // what is repainted covers all that changes: two whole pictures differ only inside it
                Action<string, Action> inside = (what, then) =>
                {
                    using (var p0 = pic()) { then(); using (var p1 = pic()) { var z = dayPart; z.Offset(sp.X, sp.Y); z.Inflate(2, 2); int n = 0, all = 0; for (int y = (int)(dayBox[1].Y + sp.Y); y < replayTrack.Bottom + sp.Y + 12 * S && y < p0.Height; y++) for (int x = 0; x < p0.Width - 24; x++) if (p0.GetPixel(x, y) != p1.GetPixel(x, y)) { all++; if (!z.Contains(x, y)) n++; } if (all == 0) bad.Add(what + ": nothing changed"); if (n > 0) bad.Add(what + ": " + n + " points left behind"); } }
                };
                DayPoint(1, at, true); inside("the reading", () => DayPoint(1, new Point(at.X + (int)(60 * S), at.Y), false)); DayPoint(1, new Point(-99, -99), false);
                replayDrag = true; inside("the knob", () => ReplayAt(0.34)); replayDrag = false; AppCtx.Rewind = null;
                // the days: a flick runs on and stops at a day's edge; a small move is still a press; with Motion off it stops where it was let go
                var many = Enumerable.Range(0, 30).Select(i => DateTime.Today.AddDays(-i)).ToList(); Action row = () => { using (var b = new Bitmap(900, 60)) using (var g = Graphics.FromImage(b)) { Prep(g); PaintDial(g, many, 10, 10, 700 * S); } }; row(); if (dialMax <= 0) bad.Add("30 days don't run");
                Func<bool> edge = () => dialX == dialMax || dial.Any(d => Math.Abs(d.X - dialX) < 0.6f); DialDown(new Point(400, 20)); DialMove(new Point(398, 20)); if (dialMoved) bad.Add("a shaky press drags"); DialMove(new Point(340, 20)); System.Threading.Thread.Sleep(30); DialMove(new Point(260, 20)); float let = dialX; DialUp(); if (!dialRuns) bad.Add("a flick stops dead");
                var wt = System.Diagnostics.Stopwatch.StartNew(); while (dialRuns && wt.ElapsedMilliseconds < 4000) { Motion.Tick(); System.Threading.Thread.Sleep(5); } if (dialRuns || dialX <= let || !edge()) bad.Add("the flick ends between days: " + dialX.ToString("0.0", CultureInfo.InvariantCulture)); if (dialMoved) bad.Add("the next press is lost");
                Motion.TestLevel = 0; row(); DialDown(new Point(400, 20)); DialMove(new Point(430, 20)); DialUp(); if (dialRuns || !edge()) bad.Add("Off: the days run on"); dialX = 0;
            }
            finally { Motion.TestLevel = lv; replayDrag = false; ReplayForget(); AppCtx.Rewind = null; }
            return string.Join("; ", bad);
        }
    }
}
