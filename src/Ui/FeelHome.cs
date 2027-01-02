// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== Home, the speed test, waiting, devices (2 Jan 2027)
    // One change shown once: from 0 to 1, then it rests. A painter may start it (nothing is painted from Start). The same again while it
    // runs begins again. The clock counts at most 40 ms a frame, as Ease does
    sealed class Turn
    {
        readonly Control c; readonly string key; readonly Action paint; double ms, gone; int last; bool runs; float t = 1;
        public Turn(Control c, string key, Action paint) { this.c = c; this.key = key; this.paint = paint; }
        public float T { get { return t; } } public bool Runs { get { return runs; } }
        public double Ms { get { return gone; } }
        // travels: something moves (not with Reduced), else only a colour changes
        public bool Start(double time, bool travels, int every = 30)
        {
            if (Ease.Instant(c, travels)) { t = 1; gone = time; return false; } ms = time; gone = 0; t = 0; last = Environment.TickCount; if (runs) return true;
            runs = true; Motion.Run(c, key, Step, delegate { runs = false; if (t < 1) { t = 1; gone = ms; if (!c.IsDisposed) paint(); } }, every); return true;
        }
        // the wait alone, painted once when it is over
        public void Wait(double time)
        {
            if (runs) return; ms = time; gone = 0; t = 0; last = Environment.TickCount; runs = true;
            Motion.Run(c, key, delegate { int now = Environment.TickCount; gone += Math.Min(200, Math.Max(1, unchecked(now - last))); last = now; return gone < ms; }, delegate { runs = false; t = 1; gone = ms; if (!c.IsDisposed) paint(); }, 100);
        }
        bool Step() { int now = Environment.TickCount; gone += Math.Min(40, Math.Max(1, unchecked(now - last))); last = now; t = (float)Math.Min(1, gone / ms); paint(); return t < 1; }
    }

    // a list that isn't read yet: after 0.3 s grey shapes stand where its rows will be, one soft light passes over them once, then they are
    // still. What is read shows at once - nothing waits for the light
    static class Skel
    {
        sealed class W { public Turn T; public RectangleF R; public int Seen; }
        const double Wait = 300, Light = 900;
        static readonly Dictionary<Control, Dictionary<string, W>> all = new Dictionary<Control, Dictionary<string, W>>();
        internal static bool Any(Control c) { return all.ContainsKey(c); }
        public static void End(Control c, string id) { Dictionary<string, W> d; if (all.TryGetValue(c, out d) && d.Remove(id) && d.Count == 0) all.Remove(c); }
        // n rows of height rh in r; returns the y under them, so the page keeps its height
        public static float Rows(Graphics g, Control c, string id, float x, float y, float w, int n, float rh)
        {
            float S = Draw.S, end = y + n * rh; Dictionary<string, W> d; if (!all.TryGetValue(c, out d)) { all[c] = d = new Dictionary<string, W>(StringComparer.Ordinal); c.Disposed += delegate { all.Remove(c); }; }
            W k; int now = Environment.TickCount; if (!d.TryGetValue(id, out k))
            {
                k = new W(); var k1 = k; d[id] = k; k.T = new Turn(c, "skel" + id, delegate { if (k1.T.Ms >= Wait - 30 && !c.IsDisposed) c.Invalidate(Rectangle.Ceiling(k1.R)); });
                k.R = Areas.Client(g, new RectangleF(x, y, w, end - y)); if (!k.T.Start(Wait + Light, true) && (!SelfTest.Running || Motion.TestLevel >= 0)) k.T.Wait(Wait);
            }
            k.R = Areas.Client(g, new RectangleF(x, y, w, end - y)); if (k.T.Runs && k.T.Ms < Wait - 30 || Theme.HighContrast) return end;
            Color bar = Kit.Mix(Theme.Track, Theme.Muted, 0.16f); float at = k.T.T >= 1 ? 1 : (float)Math.Max(0, (k.T.Ms - Wait) / Light); var st = g.Save();
            using (var b = new SolidBrush(bar))
                for (int i = 0; i < n; i++)
                {
                    float cy = y + i * rh + rh / 2, tx = x + 46 * S, tw = w - 46 * S; using (var p = Theme.Round(new RectangleF(x, cy - 15 * S, 30 * S, 30 * S), 9 * S)) g.FillPath(b, p);
                    using (var p = Theme.Round(new RectangleF(tx, cy - 11 * S, tw * (0.34f + 0.1f * (i * 7 % 3)), 9 * S), 4.5f * S)) g.FillPath(b, p); using (var p = Theme.Round(new RectangleF(tx, cy + 5 * S, tw * (0.52f + 0.12f * (i * 5 % 3)), 7 * S), 3.5f * S)) g.FillPath(b, p);
                }
            if (at > 0 && at < 1)
            {
                float lw = 160 * S, lx = x - lw + (w + lw) * (L.IsRtl ? 1 - at : at); var lr = new RectangleF(lx, y, lw, end - y); g.SetClip(new RectangleF(x, y, w, end - y), CombineMode.Intersect);
                using (var b = new LinearGradientBrush(RectangleF.Inflate(lr, 1, 1), Color.Transparent, Color.Transparent, 0f)) { var soft = Color.FromArgb(140, c.BackColor); var no = Color.FromArgb(0, soft); b.InterpolationColors = new ColorBlend { Colors = new[] { no, soft, no }, Positions = new[] { 0f, 0.5f, 1f } }; g.FillRectangle(b, lr); }
            }
            g.Restore(st); return end;
        }
    }

    sealed partial class FullView
    {
        // ---------- Home: a stop's ring. A new level fades in; one that is well again is drawn round once in green
        readonly int[] ovTo = { -9, -9, -9, -9 }, ovWas = { -9, -9, -9, -9 }; readonly Turn[] ovTurn = new Turn[4]; readonly RectangleF[] ovBox = new RectangleF[4]; readonly string[] ovPic = new string[4];
        static Color OvRing(int lv) { return lv >= 0 && lv <= 2 ? OvLv(lv) : Kit.Mix(OvPlate, OvInk, 0.4f); }
        static bool Ill(int lv) { return lv == 1 || lv == 2; }
        void PaintStop(Graphics g, int i, RectangleF br, int lv, string icon)
        {
            if (i >= 4) return; string id = "ov.stop" + i.ToString(CultureInfo.InvariantCulture); ovPic[i] = icon;
            if (!spotOnly) { ovBox[i] = br; LiveSpot(overviewCanvas, id, br, OvPlate, gg => PaintStop1(gg, i)); }
            if (ovTurn[i] == null) ovTurn[i] = new Turn(overviewCanvas, id, delegate { if (!RedrawSpots(overviewCanvas, id)) overviewCanvas.Invalidate(); });
            if (ovTo[i] != lv) { ovWas[i] = ovTo[i]; ovTo[i] = lv; if (ovWas[i] != -9) ovTurn[i].Start(Ill(ovWas[i]) && lv == 0 ? 600 : 300, false); }
            PaintStop1(g, i);
        }
        void PaintStop1(Graphics g, int i)
        {
            var br = ovBox[i]; float t = ovTurn[i].T; int lv = ovTo[i], was = ovWas[i]; Theme.Fill(g, br, 17 * S, Kit.Mix(OvPlate, OvInk, 0.14f)); var rr = RectangleF.Inflate(br, -1 * S, -1 * S);
            if (t < 1 && Ill(was) && lv == 0 && Motion.On)
            {
                float a = 360 * Motion.InOut(t); Theme.Stroke(g, rr, 16 * S, OvRing(was), 2.2f * S); var st = g.Save();
                using (var p = new GraphicsPath()) { if (a > 0.5f) { p.AddPie(br.X - br.Width, br.Y - br.Height, 3 * br.Width, 3 * br.Height, -90, L.IsRtl ? -a : a); g.SetClip(p, CombineMode.Intersect); Theme.Stroke(g, rr, 16 * S, OvRing(lv), 2.2f * S); } } g.Restore(st);
            }
            else Theme.Stroke(g, rr, 16 * S, t < 1 ? Kit.Mix(OvRing(was), OvRing(lv), Motion.Out(t)) : OvRing(lv), 2.2f * S);
            Glyphs.Draw(g, ovPic[i], new RectangleF(br.X + br.Width / 2 - 13 * S, br.Y + br.Height / 2 - 13 * S, 26 * S, 26 * S), OvInk);
        }
        // the gauge's needle swings to a new level; from "still checking" it is just there
        int ovNeedle = -9; double ovNeedleFrom; Turn ovSwing; RectangleF ovGaugeR;
        static double NeedleAt(int lv) { return lv == 2 ? 48 : lv == 1 ? 0 : -48; }
        void PaintHomeGauge(Graphics g, RectangleF r, int lv)
        {
            ovGaugeR = r; if (ovSwing == null) ovSwing = new Turn(overviewCanvas, "ovswing", delegate { if (!RedrawSpots(overviewCanvas, "ov.gauge")) overviewCanvas.Invalidate(); });
            if (ovNeedle != lv) { bool go = ovNeedle >= 0 && ovNeedle <= 2 && lv >= 0 && lv <= 2; double from = NeedleNow(); ovNeedle = lv; if (go) { ovNeedleFrom = from; ovSwing.Start(350, true, 15); } else ovNeedleFrom = NeedleAt(lv); }
            LiveSpot(overviewCanvas, "ov.gauge", r, OvPlate, gg => Theme.Gauge(gg, ovGaugeR, ovNeedle, OvInk, NeedleNow())); Theme.Gauge(g, r, lv, OvInk, NeedleNow());
        }
        double NeedleNow() { double to = NeedleAt(ovNeedle); return ovSwing.T >= 1 ? to : ovNeedleFrom + (to - ovNeedleFrom) * Motion.InOut(ovSwing.T); }

        // the first time Home opens, its rows come in one after another (0.3 s in all); they can be clicked from the start
        static bool homeCame; Turn homeIn; const double HomeIn = 320;
        void HomeVeil(Graphics g, float x, float y, float w, int n, float rh)
        {
            if (!spotOnly && !homeCame && Visible && !Theme.HighContrast)
            {
                var r = new RectangleF(x, y, w, n * rh + 12 * S); homeIn = new Turn(overviewCanvas, "homein", delegate { if (!RedrawSpots(overviewCanvas, "ov.sums")) overviewCanvas.Invalidate(Rectangle.Ceiling(OnScreen(overviewCanvas, r))); });
                if (!SelfTest.Running || Motion.TestLevel >= 0) homeCame = true; homeIn.Start(HomeIn, false);
            }
            if (homeIn == null || homeIn.T >= 1) return;
            for (int i = 0; i < n; i++) { float a = 1 - Motion.Out((homeIn.T * HomeIn - i * 35) / 170); if (a > 0.01f) using (var b = new SolidBrush(Color.FromArgb((int)(255 * a), Theme.Card))) g.FillRectangle(b, x + 8 * S, y + 6 * S + i * rh, w - 16 * S, rh); }
        }

        // ---------- the speed test: a result counts up once when it comes in (0.3 s), the button fills with the test's own progress, and a check
        // draws itself when it is done
        readonly double[] spWas = { double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity }; readonly Turn[] spUp = new Turn[3]; Turn spTick; SpeedTest.Result spLast; bool spBusy; int spStage; float spProg;
        double SpeedUp(int i, double v)
        {
            if (spUp[i] == null) { string id = "ov.sp" + i.ToString(CultureInfo.InvariantCulture); spUp[i] = new Turn(overviewCanvas, id, delegate { RedrawSpots(overviewCanvas, id); }); }
            if (!spotOnly && !v.Equals(spWas[i])) { bool came = double.IsNaN(spWas[i]) && !double.IsNaN(v); spWas[i] = v; if (came) spUp[i].Start(300, true); }
            return spUp[i].T >= 1 || double.IsNaN(v) ? v : v * Motion.Out(spUp[i].T);
        }
        // the gauge's clock saw the test move on: the card shows it now, not at the next second
        void SpeedMoved()
        {
            bool busy = SpeedTest.Busy; int st = SpeedTest.Stage; if (busy == spBusy && st == spStage) return; bool done = spBusy && !busy && SpeedTest.Last != null && SpeedTest.Last != spLast; spBusy = busy; spStage = st; spLast = SpeedTest.Last; if (!busy) spProg = 0;
            if (done) { if (spTick == null) spTick = new Turn(overviewCanvas, "sptick", delegate { if (spTick.Ms < 400 || spTick.T >= 1) RedrawSpots(overviewCanvas, "ov.spgo"); }); spTick.Start(1500, true); } overviewCanvas.Invalidate();
        }
        void PaintSpeedGo(Graphics g, RectangleF br, string bt)
        {
            bool busy = SpeedTest.Busy; var bsz = g.MeasureString(bt, Draw.fBtn); Theme.Fill(g, br, 20 * S, busy ? Theme.Soft : Theme.Blue);
            if (busy && spProg > 0.005f && !Theme.HighContrast) { float pw = br.Width * Math.Min(1, spProg); var st = g.Save(); g.SetClip(new RectangleF(L.IsRtl ? br.Right - pw : br.X, br.Y - 1, pw, br.Height + 2), CombineMode.Intersect); Theme.Fill(g, br, 20 * S, Kit.Mix(Theme.Soft, Theme.Blue, 0.24f)); g.Restore(st); }
            var ir = new RectangleF(br.X + 16 * S, br.Y + 11 * S, 18 * S, 18 * S); if (!busy) { if (spTick != null && spTick.T < 1) DrawnCheck(g, ir, (float)Math.Min(1, spTick.Ms / 280), Theme.OnBlue); else Kit.Icon(g, "speed", ir, Theme.OnBlue); }
            using (var tb = new SolidBrush(busy ? Theme.Ink : Theme.OnBlue)) Draw.Str(g, bt, Draw.fBtn, tb, busy ? br.X + (br.Width - bsz.Width) / 2 : br.X + 40 * S, br.Y + (br.Height - bsz.Height) / 2);
        }
        // the check mark as far as it is drawn, 0..1
        internal static void DrawnCheck(Graphics g, RectangleF r, float t, Color c)
        {
            float k = r.Width / 24; var p = new[] { new PointF(r.X + 5 * k, r.Y + 12.5f * k), new PointF(r.X + 10 * k, r.Y + 17 * k), new PointF(r.X + 19 * k, r.Y + 7 * k) }; float q = Motion.Out(t) * 3; if (q <= 0.02f) return;   /* the long arm is twice the short one */
            using (var pen = new Pen(c, 2.2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                if (q <= 1) g.DrawLine(pen, p[0], new PointF(p[0].X + (p[1].X - p[0].X) * q, p[0].Y + (p[1].Y - p[0].Y) * q)); else { float e = Math.Min(1, (q - 1) / 2); g.DrawLines(pen, new[] { p[0], p[1], new PointF(p[1].X + (p[2].X - p[1].X) * e, p[1].Y + (p[2].Y - p[1].Y) * e) }); }
        }

        // ---------- My Internet's map: pointing at a country or an app in the list (or tapping it) lights its lines, the others step back
        readonly List<KeyValuePair<RectangleF, string>> mnRows = new List<KeyValuePair<RectangleF, string>>(); string mnHot = ""; Ease mnLit; RectangleF mnMapR;   /* "c:ca" a country, "a:chrome" an app */
        void MnRow(RectangleF r, string what) { if (!spotOnly) mnRows.Add(new KeyValuePair<RectangleF, string>(OnScreen(mynetCanvas, r), what)); }
        void MnPoint(Point p, bool tap)
        {
            if (!tap && TouchPan.Finger()) return; string k = ""; foreach (var r in mnRows) if (r.Key.Contains(p)) { k = r.Value; break; } if (tap && k == mnHot && TouchPan.Finger()) k = "";
            if (mnLit == null) mnLit = new Ease(mynetCanvas, "mnlit", delegate { if (!RedrawSpots(mynetCanvas, "mn.map")) mynetCanvas.Invalidate(); });
            if (k == mnHot || k == "" && mnLit.Goal == 0) return; if (k == "") { mnLit.Go(0, Motion.Hover); return; }   /* mnHot stays while it fades */
            bool fresh = mnHot == "" || mnLit.V <= 0; mnHot = k; if (!fresh && mnLit.V >= 1) { if (!RedrawSpots(mynetCanvas, "mn.map")) mynetCanvas.Invalidate(); } else mnLit.Go(1, Motion.Hover);
        }
        // how much of its strength a place keeps, and whether it is the one pointed at
        float MnKeep(MyNet.Place p, out bool lit)
        {
            float v = mnLit == null ? 0 : mnLit.V; lit = false; if (v <= 0 || mnHot == "") return 1; string k = mnHot.Substring(2);
            lit = mnHot[0] == 'c' ? p.Cc.Equals(k, StringComparison.OrdinalIgnoreCase) : p.Apps.Any(a => a.Key.Equals(k, StringComparison.OrdinalIgnoreCase)); return lit ? 1 : 1 - 0.75f * v;
        }

        // ---------- the phone that has just linked: its green dot settles in, a little past its size and back
        Turn phIn; bool phWas, phSeen;
        void PaintLinkDot(Graphics g, RectangleF r)
        {
            if (phIn == null) phIn = new Turn(phoneCanvas, "phin", delegate { if (!RedrawSpots(phoneCanvas, "ph.dot")) phoneCanvas.Invalidate(); });
            if (!spotOnly && !phWas) { phWas = true; if (phSeen) phIn.Start(360, true, 15); } LiveSpot(phoneCanvas, "ph.dot", RectangleF.Inflate(r, 3 * S, 3 * S), Theme.HighContrast ? phoneCanvas.BackColor : Theme.Card, gg => PaintLinkDot(gg, r));
            float t = phIn.T, k = t >= 1 ? 1 : 0.5f + 0.5f * Motion.Out(t) + 0.3f * (float)Math.Sin(Math.PI * t) * (1 - t); var q = RectangleF.Inflate(r, r.Width * (k - 1) / 2, r.Height * (k - 1) / 2);
            using (var d = new SolidBrush(Theme.Green)) g.FillEllipse(d, q);
        }

        // the self-test: each of them starts, comes to rest, and rests on the picture Motion off shows
        internal string HomeMotionCheck()
        {
            var bad = new List<string>(); int lv = Motion.TestLevel, n0 = Motion.Running; var was = SpeedTest.Last; bool came = homeCame; var v0 = Cfg.HomeMore;
            Func<Action<Graphics>, Bitmap> pic = a => { var b = new Bitmap((int)(300 * S), (int)(200 * S)); using (var g = Graphics.FromImage(b)) { Prep(g); g.Clear(OvPlate); a(g); } return b; };
            Func<Bitmap, Bitmap, bool> same = (a, b) => { for (int y = 0; y < a.Height; y += 2) for (int x = 0; x < a.Width; x += 2) if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false; return true; };
            Action<string> rest = what => { var w = System.Diagnostics.Stopwatch.StartNew(); while (Motion.Running > n0 && w.ElapsedMilliseconds < 5000) { Application.DoEvents(); System.Threading.Thread.Sleep(2); } if (Motion.Running > n0) bad.Add(what + " never rests"); };
            try
            {
                GoTab("overview"); Application.DoEvents(); var br = new RectangleF(20 * S, 20 * S, 54 * S, 54 * S);
                Action<int> stop = l => pic(g => PaintStop(g, 0, br, l, "laptop")).Dispose(); Func<Bitmap> stop1 = () => pic(g => PaintStop1(g, 0));
                Motion.TestLevel = 0; stop(2); stop(0); if (ovTurn[0].Runs) bad.Add("Off: the ring moves"); using (var want = stop1())
                {
                    Motion.TestLevel = 2; stop(2); rest("the ring"); stop(0); if (!ovTurn[0].Runs) bad.Add("no recovery"); using (var mid = stop1()) if (same(mid, want)) bad.Add("the ring jumps");
                    ovBox[0] = br; rest("the recovery"); ovBox[0] = br; ovTo[0] = 0; ovPic[0] = "laptop"; using (var end = stop1()) if (!same(end, want)) bad.Add("the ring ends on another picture");
                }
                overviewCanvas.Invalidate(); Application.DoEvents(); rest("Home");
                var gr = new RectangleF(20 * S, 20 * S, 180 * S, 100 * S); Motion.TestLevel = 0; pic(g => PaintHomeGauge(g, gr, 0)).Dispose(); using (var want = pic(g => PaintHomeGauge(g, gr, 2)))
                {
                    pic(g => PaintHomeGauge(g, gr, 0)).Dispose(); Motion.TestLevel = 2; using (var mid = pic(g => PaintHomeGauge(g, gr, 2))) if (same(mid, want)) bad.Add("the needle jumps"); if (!ovSwing.Runs) bad.Add("no swing"); rest("the needle"); using (var end = pic(g => PaintHomeGauge(g, gr, 2))) if (!same(end, want)) bad.Add("the needle ends elsewhere");
                    Motion.TestLevel = 1; pic(g => PaintHomeGauge(g, gr, 0)).Dispose(); if (ovSwing.Runs) bad.Add("Reduced: the needle swings"); Motion.TestLevel = 2;
                }
                overviewCanvas.Invalidate(); Application.DoEvents(); rest("Home 2");
                // the speed card: a number counts up to exactly itself, never again for the same one
                SpeedUp(0, double.NaN); double d1 = SpeedUp(0, 87.4); if (!(d1 < 87.4) || !spUp[0].Runs) bad.Add("no count up"); rest("the count"); if (SpeedUp(0, 87.4) != 87.4) bad.Add("the count ends on another number"); SpeedUp(0, 90); if (spUp[0].Runs) bad.Add("a new number rolls"); spWas[0] = double.NegativeInfinity;
                // waiting: nothing for 0.3 s, then shapes, then still; gone when read
                Action sk = () => pic(g => Skel.Rows(g, overviewCanvas, "t", 10 * S, 10 * S, 280 * S, 3, 50 * S)).Dispose(); Func<Bitmap> skp = () => pic(g => Skel.Rows(g, overviewCanvas, "t", 10 * S, 10 * S, 280 * S, 3, 50 * S)); using (var none = pic(g => { })) { using (var a = skp()) if (!same(a, none)) bad.Add("shapes at once"); rest("the light"); using (var a = skp()) { if (same(a, none)) bad.Add("no shapes"); using (var b = skp()) if (!same(a, b)) bad.Add("the shapes move"); } }
                Skel.End(overviewCanvas, "t"); if (Skel.Any(overviewCanvas)) bad.Add("the wait is kept"); Motion.TestLevel = 0; sk(); Application.DoEvents(); rest("Off: waiting"); using (var none = pic(g => { })) using (var a = skp()) if (same(a, none)) bad.Add("Off: no shapes"); Skel.End(overviewCanvas, "t"); Motion.TestLevel = 2;
                // the map's lines: pointing lights one, leaving lets go
                GoTab("mynet"); Application.DoEvents(); mnRows.Clear(); mnRows.Add(new KeyValuePair<RectangleF, string>(new RectangleF(10, 10, 50, 20), "c:ca")); MnPoint(new Point(20, 15), true); if (mnHot != "c:ca" || mnLit.Goal != 1) bad.Add("a tap lights nothing"); MnPoint(new Point(200, 200), true); if (mnLit.Goal != 0) bad.Add("it stays lit"); rest("the map");
            }
            finally { Motion.TestLevel = lv; homeCame = came; Cfg.HomeMore = v0; mnHot = ""; }
            return string.Join("; ", bad);
        }
    }
}
