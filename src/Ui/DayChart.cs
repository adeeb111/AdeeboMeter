using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // One day in History (redrawn 26 Dec 2026, Adeeb: "doesn't feel natural or looks good"). What it was: every minute as a spike, the
    // Wi-Fi line over the delay line on two scales, and a dot for every event. Now three quiet lanes, read from the top:
    //   the router's delay as a smooth line (the usual of each few minutes) over a pale shape of the highest ones,
    //   the Wi-Fi signal in a lane of its own (left out on a cable), and the day's state as a row of 20-minute blocks, the fine ones
    //   pale so the others stand out - Replay's knob sits on it.
    // The exact numbers are in words at the top, so nothing the smoothing hides is lost.
    static class DayChart
    {
        internal const float High = 196;
        // where things are, for the page that draws the cursor and the knob over the picture; s: the scale
        internal static RectangleF Plot(float x, float y, float w, float s) { return new RectangleF(x + 54 * s, y + 42 * s, w - 68 * s, 112 * s); }
        internal static RectangleF Bar(float x, float y, float w, float s) { var p = Plot(x, y, w, s); return new RectangleF(p.X, p.Bottom + 8 * s, p.Width, 10 * s); }

        internal struct Pt { public double T, Mid, Max; }
        static bool Num(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }
        // a column in steps of so many seconds: each step's middle value and its highest; a step with nothing in it isn't there
        internal static List<Pt> Steps(List<double[]> rows, int col, double step)
        {
            return rows.Where(m => m.Length > col && Num(m[0]) && Num(m[col]) && m[col] >= 0).GroupBy(m => (int)(m[0] / step)).OrderBy(b => b.Key).Select(b =>
            {
                var v = b.Select(m => m[col]).OrderBy(z => z).ToList(); return new Pt { T = (b.Key + 0.5) * step, Mid = v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2, Max = v[v.Count - 1] };
            }).ToList();
        }
        // a round top for the scale: most of the highs fit, one wild minute doesn't flatten the day
        internal static double Top(List<Pt> l)
        {
            if (l.Count == 0) return 10; var v = l.Select(p => p.Max).OrderBy(z => z).ToList(); double want = Math.Max(v[(int)((v.Count - 1) * 0.97)], l.Max(p => p.Mid)) * 1.1;
            foreach (var t in new double[] { 10, 20, 30, 50, 100, 200, 300, 500, 1000, 2000, 5000 }) if (want <= t) return t; return want;
        }
        static IEnumerable<List<Pt>> Runs(List<Pt> l, double step)
        {
            var run = new List<Pt>();
            foreach (var p in l) { if (run.Count > 0 && p.T - run[run.Count - 1].T > step * 2.5) { yield return run; run = new List<Pt>(); } run.Add(p); }
            if (run.Count > 0) yield return run;
        }

        // a day ready to draw: heights from 0 to 1 of their lane, so one day can turn into another (FeelHistory.cs)
        internal struct Node { public double T; public float Mid, Max; }
        internal sealed class Look { public double Step, Top; public bool Wifi; public List<Pt> Air; public List<List<Node>> Delay = new List<List<Node>>(), Wave = new List<List<Node>>(); public int[] Lv; public Dictionary<double, Node> DelayAt = new Dictionary<double, Node>(), WaveAt = new Dictionary<double, Node>(); }
        internal static Look Of(History.Day d, float w, float s)
        {
            float pw = Plot(0, 0, w, s).Width; double step = Math.Max(300, Math.Ceiling(86400.0 / (Math.Max(1, pw) / (5 * s)) / 60) * 60); var delay = Steps(d.M, 5, step); var k = new Look { Step = step, Air = Steps(d.M, 7, step), Top = Top(delay), Lv = Blocks(d.M) }; k.Wifi = k.Air.Count > 1;
            foreach (var r in Runs(delay, step)) k.Delay.Add(Soft(r).Select(p => new Node { T = p.T, Mid = (float)(Math.Min(p.Mid, k.Top) / k.Top), Max = (float)(Math.Min(p.Max, k.Top) / k.Top) }).ToList());
            if (k.Wifi) foreach (var r in Runs(k.Air, step)) k.Wave.Add(r.Select(p => new Node { T = p.T, Mid = (float)(Math.Min(p.Mid, 100) / 100) }).ToList());
            foreach (var n in k.Delay.SelectMany(r => r)) k.DelayAt[n.T] = n; foreach (var n in k.Wave.SelectMany(r => r)) k.WaveAt[n.T] = n; return k;
        }
        static RectangleF DelayLane(Look k, RectangleF plot, float s) { return new RectangleF(plot.X, plot.Y, plot.Width, k.Wifi ? plot.Height - 34 * s : plot.Height); }
        static RectangleF AirLane(RectangleF plot, float s) { return new RectangleF(plot.X, plot.Bottom - 22 * s, plot.Width, 22 * s); }
        internal static float DelayY(Look k, double v, float x, float y, float w, float s) { var l = DelayLane(k, Plot(x, y, w, s), s); return l.Bottom - (float)(Math.Min(v, k.Top) / k.Top) * l.Height; }
        // the lines and the day's state. was: the day it comes from, t of the way; where that one has nothing to come from, the new day is simply there
        internal static void Front(Graphics g, Look k, Look was, float t, float x, float y, float w, float s)
        {
            var plot = Plot(x, y, w, s); var bar = Bar(x, y, w, s); if (plot.Width < 40 * s) return; var dl = DelayLane(k, plot, s); var al = AirLane(plot, s); if (t >= 1) was = null;
            Func<double, float> X = sec => plot.X + (float)(Math.Max(0, Math.Min(86400, sec)) / 86400.0) * plot.Width; Func<float, float, float> mix = (a, b) => a + (b - a) * t;
            var keep = g.Save(); g.SetClip(new RectangleF(dl.X, dl.Y - 2 * s, dl.Width, dl.Height + 4 * s), CombineMode.Intersect);
            foreach (var r in k.Delay)
            {
                var hi = new List<PointF>(r.Count); var mid = new List<PointF>(r.Count); foreach (var n in r) { Node o; bool from = was != null && was.DelayAt.TryGetValue(n.T, out o); if (!from) o = n; else was.DelayAt.TryGetValue(n.T, out o); hi.Add(new PointF(X(n.T), dl.Bottom - mix(o.Max, n.Max) * dl.Height)); mid.Add(new PointF(X(n.T), dl.Bottom - mix(o.Mid, n.Mid) * dl.Height)); }
                Shape(g, hi, dl.Bottom, Color.FromArgb(Theme.Dark ? 56 : 34, Theme.Blue)); Line(g, mid, Theme.Blue, 2 * s);
            }
            g.Restore(keep);
            foreach (var r in k.Wave) { var pts = new List<PointF>(r.Count); foreach (var n in r) { Node o; if (was == null || !was.WaveAt.TryGetValue(n.T, out o)) o = n; pts.Add(new PointF(X(n.T), al.Bottom - mix(o.Mid, n.Mid) * al.Height)); } Line(g, pts, Theme.Green, 1.5f * s); }
            // the day's state: 72 blocks of 20 minutes, the hours not recorded left empty
            Func<int, Color> col = l => l < 0 ? Theme.Track : l == 0 ? Kit.Mix(Theme.Card, Theme.Lv(0), 0.45f) : Theme.Lv(l); var lv = k.Lv; float bw = bar.Width / lv.Length, gap = Math.Min(2 * s, bw * 0.25f);
            for (int i = 0; i < lv.Length; i++) { var br = new RectangleF(bar.X + i * bw + gap / 2, bar.Y, bw - gap, bar.Height); Theme.Fill(g, br, Math.Min(2.5f * s, br.Width / 2), was == null || was.Lv[i] == lv[i] ? col(lv[i]) : Kit.Mix(col(was.Lv[i]), col(lv[i]), t)); }
        }
        internal static void Paint(Graphics g, History.Day d, float x, float y, float w, float s) { var k = Of(d, w, s); Back(g, d, k, x, y, w, s); Front(g, k, null, 1, x, y, w, s); }
        internal static void Back(Graphics g, History.Day d, Look k, float x, float y, float w, float s)
        {
            var plot = Plot(x, y, w, s); var bar = Bar(x, y, w, s); if (plot.Width < 40 * s) return;
            Func<double, float> X = sec => plot.X + (float)(Math.Max(0, Math.Min(86400, sec)) / 86400.0) * plot.Width; var air = k.Air; bool wifi = k.Wifi; var dl = DelayLane(k, plot, s); var al = AirLane(plot, s);
            double top = k.Top; float gut = plot.X - 8 * s;
            using (var muted = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink)) using (var grid = new Pen(Theme.Line2)) using (var far = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap }) using (var nw = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                // the words: what the line is, the day's usual and highest
                string name = L.T("Router delay"); float nx = x + 14 * s + 14 * s, ny = y + 10 * s; Dot(g, Theme.Blue, x + 14 * s, ny + 5 * s, s);
                var ns = g.MeasureString(name, Draw.fBodyB); g.DrawString(name, Draw.fBodyB, ink, nx, ny);
                var all = d.M.Where(m => m.Length > 5 && Num(m[5]) && m[5] >= 0).Select(m => m[5]).OrderBy(v => v).ToList(); string an = L.T("Wi-Fi signal") + (wifi ? "  " + air.Select(p => p.Mid).OrderBy(v => v).ElementAt(air.Count / 2).ToString("0", CultureInfo.CurrentCulture) + "%" : ""); float aw = wifi ? g.MeasureString(an, Draw.fSmall).Width : 0;
                if (all.Count > 0) g.DrawString(L.F("usually {0} ms, highest {1} ms", all[all.Count / 2].ToString("0", CultureInfo.CurrentCulture), all[all.Count - 1].ToString("0", CultureInfo.CurrentCulture)), Draw.fSmall, muted, new RectangleF(nx + ns.Width + 4 * s, ny + 2 * s, Math.Max(1, x + w - 40 * s - aw - nx - ns.Width), 20 * s), nw);
                if (wifi) { g.DrawString(an, Draw.fSmall, muted, x + w - 14 * s - aw, ny + 2 * s); Dot(g, Theme.Green, x + w - 14 * s - aw - 13 * s, ny + 6 * s, s); }

                // the scale: three thin lines, two numbers
                foreach (var f in new[] { 0.0, 0.5, 1.0 }) { float yy = dl.Bottom - (float)f * dl.Height; g.DrawLine(grid, dl.X, yy, dl.Right, yy); if (f > 0) g.DrawString((top * f).ToString("0", CultureInfo.CurrentCulture) + (f == 1 ? " ms" : ""), Draw.fTiny, muted, new RectangleF(x, yy - 9 * s, gut - x, 18 * s), far); }
                if (wifi) g.DrawString("100%", Draw.fTiny, muted, new RectangleF(x, al.Y - 9 * s, gut - x, 18 * s), far);
                bool ampm = Draw.Loc("HH:mm").IndexOf('t') >= 0; int every = plot.Width < 420 * s ? 6 : 3;
                for (int hr = 0; hr <= 24; hr += every)
                {
                    string t = ampm ? DateTime.Today.AddHours(hr).ToString("h tt", CultureInfo.CurrentCulture) : (hr % 24).ToString("00", CultureInfo.CurrentCulture) + ":00"; float tw = g.MeasureString(t, Draw.fTiny).Width, tx = Math.Max(plot.X - 6 * s, Math.Min(plot.Right + 8 * s - tw, X(hr * 3600) - tw / 2));
                    g.DrawString(t, Draw.fTiny, muted, tx, bar.Bottom + 8 * s);
                }
            }
        }
        // the peaks behind the line as one soft shape: each step's highest shared with the steps beside it
        static List<Pt> Soft(List<Pt> r)
        {
            var hi = r.Select((p, i) => Math.Max(p.Max, Math.Max(i > 0 ? r[i - 1].Max : 0, i < r.Count - 1 ? r[i + 1].Max : 0))).ToList();
            return r.Select((p, i) => new Pt { T = p.T, Mid = p.Mid, Max = (hi[Math.Max(0, i - 1)] + 2 * hi[i] + hi[Math.Min(r.Count - 1, i + 1)]) / 4 }).ToList();
        }
        // the state of each 20 minutes: red for 3 minutes or more of a problem, amber for a shorter one or for 3 minutes of a warning,
        // grey when it mostly wasn't measured, -1 when nothing was recorded
        internal static int[] Blocks(List<double[]> rows)
        {
            var n = new int[72][]; var o = new int[72];
            foreach (var m in rows)
            {
                if (m.Length < 2 || !Num(m[0]) || m[0] < 0 || m[0] >= 86400) continue; int i = (int)(m[0] / 1200), l = double.IsNaN(m[1]) ? 3 : Math.Max(0, Math.Min(3, (int)m[1]));
                if (n[i] == null) n[i] = new int[4]; n[i][l]++;
            }
            for (int i = 0; i < 72; i++) { var c = n[i]; o[i] = c == null ? -1 : c[2] >= 3 ? 2 : c[2] > 0 || c[1] >= 3 ? 1 : c[3] > c[0] + c[1] ? 3 : 0; }
            return o;
        }
        static void Dot(Graphics g, Color c, float x, float y, float s) { using (var b = new SolidBrush(c)) g.FillEllipse(b, x, y, 8 * s, 8 * s); }
        static void Line(Graphics g, List<PointF> p, Color c, float w)
        {
            if (p.Count == 1) { using (var b = new SolidBrush(c)) g.FillEllipse(b, p[0].X - w, p[0].Y - w, 2 * w, 2 * w); return; }
            using (var pen = new Pen(c, w) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) if (p.Count == 2) g.DrawLine(pen, p[0], p[1]); else g.DrawCurve(pen, p.ToArray(), 0.4f);
        }
        static void Shape(Graphics g, List<PointF> p, float bottom, Color c)
        {
            if (p.Count < 2) return;
            using (var path = new GraphicsPath()) using (var b = new SolidBrush(c)) { if (p.Count == 2) path.AddLine(p[0], p[1]); else path.AddCurve(p.ToArray(), 0.4f); path.AddLine(p[p.Count - 1].X, bottom, p[0].X, bottom); path.CloseFigure(); g.FillPath(b, path); }
        }
    }
}
