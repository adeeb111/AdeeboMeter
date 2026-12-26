// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // History > Replay: drag through a day of history and see the network as it was at that minute -
    // the five dots, the numbers (each labelled with where it came from), what changed around then, and how it
    // compares with the rest of that day. Reads the history files only; nothing is measured for it.
    sealed partial class FullView
    {
        Panel replayPage; DB replayCanvas; DateTime? replayDay; History.Day replayData; bool replayExample; int replayIdx = -1; Bitmap replayBmp; string replayKey = "";
        int rewindIdx = -1; RectangleF replayTrack; bool replayDrag, replayLoading; double pendingAt = -1; double[] replayMed = new double[History.Cols];
        // a little celebration when the cursor crosses a new device or a Wi-Fi hop: a burst of dots from the LAN dot, about a
        // second long; the timer runs only while there are dots to move
        readonly List<float[]> sparks = new List<float[]>(); System.Windows.Forms.Timer sparkT; PointF knobAt; Rectangle sparkLast = Rectangle.Empty; int sparkIdx = -1; string sparkLabel = ""; PointF sparkAt; DateTime sparkUntil;
        static readonly Color[] SparkCol = { Color.FromArgb(255, 196, 60), Color.FromArgb(70, 200, 120), Color.FromArgb(90, 160, 230), Color.FromArgb(230, 90, 160) };
        void Spark(PointF at, string label)
        {
            var rnd = new Random(); sparks.Clear(); sparkAt = at; sparkLabel = label; sparkUntil = Clock.Mono.AddSeconds(1.6);
            for (int i = 0; i < 28; i++) { double a = rnd.NextDouble() * Math.PI * 2, v = (2 + rnd.NextDouble() * 5) * S; sparks.Add(new[] { at.X, at.Y, (float)(Math.Cos(a) * v), (float)(Math.Sin(a) * v) - 2 * S, 1f, i % SparkCol.Length }); }
            if (sparkT == null) { sparkT = new System.Windows.Forms.Timer { Interval = 33 }; sparkT.Tick += delegate { SparkTick(); }; }
            sparkT.Start();
        }
        void SparkTick()
        {
            foreach (var p in sparks) { p[0] += p[2]; p[1] += p[3]; p[3] += 0.35f * S; p[4] -= 0.035f; }
            sparks.RemoveAll(p => p[4] <= 0);
            if (sparks.Count == 0 && Clock.Mono > sparkUntil) sparkT.Stop();
            if (!replayCanvas.Visible) return;
            // bug-hunt L-264: only the patch the sparks and their label cover (where they were, and where they are now) - not the page
            float lw = Math.Max(320 * S, Draw.Measure(sparkLabel ?? "", Draw.fBodyB, 0).Width + 40 * S);
            var box = new RectangleF(sparkAt.X - lw / 2, sparkAt.Y - 60 * S, lw, 90 * S);
            foreach (var p in sparks) box = RectangleF.Union(box, new RectangleF(p[0] - 6 * S, p[1] - 6 * S, 12 * S, 12 * S));
            var now = Rectangle.Ceiling(box); now.Offset(replayCanvas.AutoScrollPosition);
            replayCanvas.Invalidate(sparkLast.IsEmpty ? now : Rectangle.Union(sparkLast, now)); sparkLast = sparks.Count == 0 && Clock.Mono > sparkUntil ? Rectangle.Empty : now;
        }
        void PaintSparks(Graphics g)
        {
            foreach (var p in sparks) using (var b = new SolidBrush(Color.FromArgb((int)(255 * Math.Max(0, Math.Min(1, p[4]))), SparkCol[(int)p[5]]))) g.FillEllipse(b, p[0] - 3 * S, p[1] - 3 * S, 6 * S, 6 * S);
            if (Clock.Mono < sparkUntil && sparkLabel != "")
            {
                var ts = g.MeasureString(sparkLabel, Draw.fBodyB); var r = new RectangleF(sparkAt.X - ts.Width / 2 - 10 * S, sparkAt.Y - 46 * S, ts.Width + 20 * S, ts.Height + 8 * S);
                Theme.Fill(g, r, r.Height / 2, Theme.Blue); using (var wb = new SolidBrush(Theme.OnBlue)) g.DrawString(sparkLabel, Draw.fBodyB, wb, r.X + 10 * S, r.Y + 4 * S);
            }
        }

        Panel BuildReplayPage()
        {
            replayPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            replayCanvas = new DB { Name = "replayCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            replayCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintReplay(e.Graphics); }; Wire(replayCanvas);
            MouseEventHandler seek = delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) { replayDrag = false; return; }
                var sp = replayCanvas.AutoScrollPosition; var pt = new PointF(e.X - sp.X, e.Y - sp.Y);
                var hit = replayTrack; hit.Inflate(0, 10 * S);
                if (e.Clicks > 0 || replayDrag) { if (!hit.Contains(pt) && !replayDrag) return; replayDrag = true; }
                else return;
                if (replayTrack.Width > 0) ReplayAt((pt.X - replayTrack.X) / replayTrack.Width);
            };
            replayCanvas.MouseDown += seek; replayCanvas.MouseMove += seek;
            replayCanvas.MouseUp += delegate { replayDrag = false; };
            /* a finger on the slider drags it; anywhere else it scrolls the page (Touch.cs) */
            replayCanvas.TouchGrab = pt => { var sp = replayCanvas.AutoScrollPosition; var hit = replayTrack; hit.Inflate(0, 14 * S); return replayTrack.Width > 0 && hit.Contains(pt.X - sp.X, pt.Y - sp.Y); };
            replayCanvas.TouchDrag = pt => { var sp = replayCanvas.AutoScrollPosition; if (replayTrack.Width > 0) ReplayAt(Math.Max(0, Math.Min(1, (pt.X - sp.X - replayTrack.X) / replayTrack.Width))); };
            replayPage.Controls.Add(replayCanvas);
            return replayPage;
        }

        int replayGen; DateTime replayLoadedAt; double replayGap = -1;
        // AM-CG-268: deleting history forgets every loaded day here and on the widget; a load still running is ignored
        internal void ReplayForget() { replayGen++; replayDay = null; replayData = null; replayIdx = -1; replayMed = new double[History.Cols]; replayKey = ""; replayGap = -1; replayLoading = false; pendingAt = -1; rewindIdx = -1; AppCtx.Rewind = null; if (replayCanvas != null) replayCanvas.Invalidate(); }
        // a calendar of the days history still keeps (bold), for anything older than the chips
        DateTime? PickHistoryDay(List<DateTime> days)
        {
            if (days.Count == 0) return null;
            using (var f = new Form { Text = L.T("Pick a day"), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(Sc(10)) })
            {
                var cal = new MonthCalendar { MaxSelectionCount = 1, MinDate = days.Min(), MaxDate = days.Max(), BoldedDates = days.ToArray(), Dock = DockStyle.Fill };
                DateTime? got = null; cal.DateSelected += (s, e) => { if (days.Contains(e.Start.Date)) { got = e.Start.Date; f.DialogResult = DialogResult.OK; } };
                f.Controls.Add(cal); Kit.Polish(f); f.ShowDialog(this); return got;
            }
        }
        void ReplayOpen()
        {
            if (replayDay == null) { replayDay = DateTime.Today; replayData = null; }
            // AM-CG-270: today keeps growing - coming back after a minute reads it again, keeping the cursor where it was
            bool refresh = replayData != null && !replayExample && replayDay == DateTime.Today && (DateTime.UtcNow - replayLoadedAt).TotalSeconds > 60;
            if ((replayData == null || refresh) && !replayLoading)
            {
                // read the day's file off the UI thread - a full day is ~1,400 lines
                replayLoading = true; var day = replayDay.Value; int gen = ++replayGen; double keepSec = refresh && replayIdx >= 0 && replayIdx < replayData.M.Count ? replayData.M[replayIdx][0] : -1; bool atEnd = refresh && replayIdx == replayData.M.Count - 1;
                System.Threading.Tasks.Task.Factory.StartNew(() =>
                {
                    History.Day d = null; var med = new double[History.Cols];
                    try { d = History.Load(day); for (int c = 0; c < History.Cols; c++) med[c] = Median(d, c); } catch (Exception e) { Program.Log("replay: " + e.Message); d = new History.Day(); }   /* a day that can't be read shows as empty - never "Reading that day..." forever */
                    try { BeginInvoke((Action)delegate { if (gen != replayGen) return; replayLoading = false; if (replayDay != day || d == null) { if (replayDay != day) ReplayOpen(); return; } replayData = d; replayExample = false; replayMed = med; replayLoadedAt = DateTime.UtcNow; replayIdx = d.M.Count - 1; if (keepSec >= 0 && !atEnd) { int ki = d.M.FindIndex(rw => rw[0] >= keepSec); if (ki >= 0) replayIdx = ki; } if (pendingAt >= 0) { double f = pendingAt; pendingAt = -1; ReplayAt(f); } replayCanvas.Invalidate(); }); } catch { replayLoading = false; }
                });
            }
            replayCanvas.Invalidate();
        }
        // f = 0..1 across the day (by time of day, like the chart)
        void ReplayAt(double f)
        {
            if (replayData == null) { pendingAt = f; ReplayOpen(); return; }
            var d = replayData; if (d.M.Count == 0) return;
            double sec = Math.Max(0, Math.Min(1, f)) * 86400; int best = 0; double bd = double.MaxValue;
            for (int i = 0; i < d.M.Count; i++) { double dd = Math.Abs(d.M[i][0] - sec); if (dd < bd) { bd = dd; best = i; } }
            double gap = bd > 180 ? sec : -1;   /* AM-CG-264: more than 3 minutes from any reading: say so, don't pass the nearest off as that time */
            if (best != replayIdx || gap != replayGap) { replayIdx = best; replayGap = gap; replayCanvas.Invalidate(); }
        }
        void ReplayStep(int by) { var d = replayData; if (d == null || d.M.Count == 0) return; double now = replayGap >= 0 ? replayGap : d.M[Math.Max(0, Math.Min(d.M.Count - 1, replayIdx))][0]; ReplayAt(Math.Max(0, Math.Min(86399, now + by * 60.0)) / 86400.0); }   /* T90-2: "+10 min" is ten minutes on the clock - a gap says "No recording at", it isn't skipped */
        void ReplayNextProblem(int dir) { int i = ProblemFrom(dir); if (i >= 0) { replayIdx = i; replayGap = -1; replayCanvas.Invalidate(); } }
        internal static Situation.Kind ReplayWhy(string code, out double pct)
        {
            var p = (code ?? "").Split(':'); Situation.Kind k; if (p.Length < 2 || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out pct)) pct = double.NaN;
            return p[0] != "" && !char.IsDigit(p[0][0]) && Enum.TryParse(p[0], out k) ? k : Situation.Kind.None;
        }
        // 22 Dec: the headline and the dots from one rule. The judge knows more than the readings kept by the minute (the processor's speed,
        // the graphics card's memory), so the part it named takes the minute's colour; a red reading is never under "everything was fine".
        // Answers the level the headline goes by: 0 fine, 1-2 something to say
        internal static int ReplayDots(int lvAll, Situation.Kind why, ref int pc, ref int lan, ref int net)
        {
            if ((lvAll == 1 || lvAll == 2) && why != Situation.Kind.None)
            {
                Func<int, int> up = v => v == 3 ? lvAll : Math.Max(v, lvAll);
                switch (why)
                {
                    case Situation.Kind.Cpu: case Situation.Kind.Memory: case Situation.Kind.Disk: case Situation.Kind.Driver: case Situation.Kind.Held: case Situation.Kind.Graphics: case Situation.Kind.PcBusy: case Situation.Kind.Space: pc = up(pc); break;
                    case Situation.Kind.Offline: case Situation.Kind.NoAddress: case Situation.Kind.Near: case Situation.Kind.WifiWeak: case Situation.Kind.WifiLow: case Situation.Kind.LinkSlow: case Situation.Kind.LinkLoss: case Situation.Kind.LinkSwing: case Situation.Kind.RouterPing: lan = up(lan); break;
                    case Situation.Kind.NamesDown: case Situation.Kind.NamesSlow: break;   /* no dot of its own here: the sentence says it */
                    default: net = up(net); break;
                }
            }
            if (lvAll == 1 || lvAll == 2) return lvAll;
            int lv = 0; foreach (int v in new[] { pc, lan, net }) if (v == 1 || v == 2) lv = Math.Max(lv, v); return lv;
        }
        // the next (dir 1) or previous (dir -1) minute where a problem starts, or -1 - the buttons show disabled at the ends (review ML-3)
        int ProblemFrom(int dir)
        {
            var d = replayData; if (d == null) return -1;
            for (int i = replayIdx + dir; i >= 0 && i < d.M.Count; i += dir)
                if (!double.IsNaN(d.M[i][1]) && d.M[i][1] >= 1 && (i - dir < 0 || i - dir >= d.M.Count || double.IsNaN(d.M[i - dir][1]) || d.M[i - dir][1] < 1)) return i;
            return -1;
        }

        static double Median(History.Day d, int col) { var v = d.M.Select(r => r[col]).Where(x => !double.IsNaN(x) && x >= 0).OrderBy(x => x).ToList(); return v.Count == 0 ? double.NaN : v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2; }   /* AM-CG-263: an even count averages the two middle values */

        void PaintReplay(Graphics g)
        {
            g.TranslateTransform(replayCanvas.AutoScrollPosition.X, replayCanvas.AutoScrollPosition.Y);
            float x = 14 * S, y = 12 * S, w = replayCanvas.ClientSize.Width - 28 * S;
            Begin(replayCanvas);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
            {
                // opened at a minute from somewhere else (FullView.Gateway.cs OpenTimeAt): say from where, and a way back
                if (replayFrom != "")
                {
                    var br = new RectangleF(x, y, w, 36 * S); Theme.Fill(g, br, 10 * S, Theme.BlueSoft);
                    Glyphs.Draw(g, "clock", new RectangleF(x + 10 * S, y + 7 * S, 22 * S, 22 * S), Theme.Dark ? Theme.Ink : Theme.BlueDark, 1.7f);
                    string bk = "‹ " + L.T("Back"), xx = "×"; var bs = g.MeasureString(bk, Draw.fBodyB); var xs = g.MeasureString(xx, Draw.fBodyB);
                    var xr = new RectangleF(br.Right - xs.Width - 18 * S, y, xs.Width + 14 * S, 36 * S); var bkr = new RectangleF(xr.X - bs.Width - 22 * S, y, bs.Width + 16 * S, 36 * S);
                    using (var tb = new SolidBrush(Theme.Dark ? Theme.Ink : Theme.BlueDark)) using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    {
                        g.DrawString(L.T("Opened from") + " " + replayFrom, Draw.fBody, tb, new RectangleF(x + 40 * S, y + 9 * S, bkr.X - x - 48 * S, 20 * S), nw);
                        g.DrawString(bk, Draw.fBodyB, tb, bkr.X + 8 * S, y + (36 * S - bs.Height) / 2); g.DrawString(xx, Draw.fBodyB, tb, xr.X + 7 * S, y + (36 * S - xs.Height) / 2);
                    }
                    string back = replayBack;
                    ActNamed(replayCanvas, bkr, delegate { replayFrom = ""; if (back != "" && back != "replay") { tab = back; ShowTab(); SyncNav(); } else replayCanvas.Invalidate(); }, bk);
                    ActNamed(replayCanvas, xr, delegate { replayFrom = ""; replayCanvas.Invalidate(); }, L.T("Close"));
                    y += 44 * S;
                }
                // day chips
                var days = (HistDays(replayCanvas) ?? new List<DateTime>()).ToList();   /* review (perf): read on a worker, at most once a minute */ if (replayDay != null && !days.Contains(replayDay.Value)) days.Insert(0, replayDay.Value);
                // AM-CG-267: the newest days as chips (wrapping on a narrow window), and Older... for every other kept day
                float cx = x; var shown = days.Take(8).ToList(); if (replayDay != null && !shown.Contains(replayDay.Value)) shown.Add(replayDay.Value);
                var chips = shown.Select(d0 => Tuple.Create(d0, d0 == DateTime.Today ? "Today" : d0 == DateTime.Today.AddDays(-1) ? "Yesterday" : d0.ToString(AdeeboMeter.Draw.Loc("ddd d MMM"), CultureInfo.CurrentCulture))).ToList();
                if (days.Count > 8) chips.Add(Tuple.Create(DateTime.MinValue, L.T("Older...")));
                foreach (var ch in chips)
                {
                    var dd = ch.Item1; string t = ch.Item2;
                    var ts = g.MeasureString(t, Draw.fBody); if (cx > x && cx + ts.Width + 22 * S > x + w) { cx = x; y += 36 * S; }
                    var cr = new RectangleF(cx, y, ts.Width + 22 * S, 28 * S); bool on = replayDay == dd;
                    using (var tb = new SolidBrush(Kit.Pick(g, cr, on))) g.DrawString(t, Draw.fBody, tb, cx + 11 * S, y + (28 * S - ts.Height) / 2);
                    if (dd == DateTime.MinValue) ActNamed(replayCanvas, cr, delegate { var pick = PickHistoryDay(days); if (pick != null) { replayDay = pick; replayData = null; replayExample = false; ReplayOpen(); } }, t);
                    else ActNamed(replayCanvas, cr, delegate { replayDay = dd; replayData = null; replayExample = false; ReplayOpen(); }, t);
                    cx += cr.Width + 8 * S;
                }
                y += 42 * S;
                var data = replayData;
                if (replayExample && data != null)
                {
                    // the made-up day: a banner above it, and the way back
                    y = PaintExampleBanner(g, x, y, w, null) - 4 * S;
                    string hk = L.T("Hide the example"); var hs = g.MeasureString(hk, Draw.fSmall);
                    using (var hb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) g.DrawString(hk, Draw.fSmall, hb, x + w - hs.Width, y - 34 * S);
                    ActNamed(replayCanvas, new RectangleF(x + w - hs.Width, y - 34 * S, hs.Width, hs.Height), delegate { replayExample = false; replayData = null; replayKey = ""; ReplayOpen(); replayCanvas.Invalidate(); }, hk);
                }
                if (data == null || data.M.Count == 0)
                {
                    string t = replayLoading || (data == null && Cfg.History) ? L.T("Reading that day...") : Cfg.History ? Voice.P("Nothing recorded for this day yet - history writes one line a minute, so give it a few minutes.", "No history for this day yet (one line is written per minute).") : Voice.P("History is off, so there's nothing to replay. Turn it on in Settings - it stays on this PC and deletes itself after the days you choose.", "History is off. Enable it in Settings to replay past minutes.");
                    if (replayLoading || (data == null && Cfg.History)) g.DrawString(t, Draw.fBody, muted, new RectangleF(x, y, w, 60 * S)); else y = Kit.Empty(g, x, y, w, "time", "mine", Cfg.History ? "Nothing for this day yet" : "History is off", t, null);
                    if (!replayLoading && !(data == null && Cfg.History))
                    {
                        // nothing yet: show what a day looks like - made-up, under a banner
                        string ek = L.T("See an example day"); var er = MkBtn(g, ek, x, y, true);
                        ActNamed(replayCanvas, er, delegate
                        {
                            var d = ExampleDay.Make(replayDay ?? DateTime.Today); var med = new double[History.Cols]; for (int c = 0; c < History.Cols; c++) med[c] = Median(d, c);
                            replayData = d; replayMed = med; replayIdx = 19 * 60 + 5; replayExample = true; replayKey = ""; replayCanvas.Invalidate();
                        }, ek);
                    }
                    replayTrack = RectangleF.Empty;
                    var n0 = new Size(0, (int)(y + 80 * S)); if (replayCanvas.AutoScrollMinSize != n0) replayCanvas.AutoScrollMinSize = n0;
                    return;
                }
                if (!replayExample) PageUsed("replay");
                if (replayIdx < 0 || replayIdx >= data.M.Count) replayIdx = data.M.Count - 1;
                var row = data.M[replayIdx]; double sec = row[0];
                var at = replayDay.Value.Date.AddSeconds(sec);

                // 24 Nov (the approved mockup): the day in one card - the chart, the slider, the steps and the minute's time
                float cardY = y, ox = x, ow = w; x += 16 * S; w -= 32 * S; y += 12 * S;
                float chartCardH = 12 * S + 196 * S + 4 * S + 32 * S + 30 * S + 14 * S;
                Kit.Box(g, new RectangleF(ox, cardY, ow, chartCardH), 14 * S);
                float chh = 196 * S; string key = replayDay.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "|" + (int)w + "|" + Theme.Dark + "|" + data.M.Count;
                if (replayBmp == null || replayKey != key)
                {
                    if (replayBmp != null) replayBmp.Dispose();
                    replayBmp = new Bitmap(Math.Max(1, (int)w), Math.Max(1, (int)chh)); replayKey = key;
                    using (var bg = Graphics.FromImage(replayBmp)) { Prep(bg); bg.Clear(Theme.Card); PaintDayChart(bg, data, 0, 0, w, true); }   /* 26 Dec: already on a card - a second one left grey corners */
                }
                g.DrawImageUnscaled(replayBmp, (int)x, (int)y);
                float px = x + 40 * S, pw = w - 60 * S, top = y + 34 * S, bandY = top + 150 * S - 18 * S;
                float cxr = px + (float)(sec / 86400.0) * pw;
                using (var cur = new Pen(Theme.Ink, 2 * S)) g.DrawLine(cur, cxr, top - 6 * S, cxr, bandY + 10 * S);
                y += chh + 4 * S;
                // the slider
                replayTrack = new RectangleF(px, y + 8 * S, pw, 6 * S);
                Theme.Fill(g, replayTrack, 3 * S, Theme.Track);
                Theme.Fill(g, new RectangleF(px, y + 8 * S, cxr - px, 6 * S), 3 * S, Theme.Blue);
                using (var kb = new SolidBrush(Theme.Card)) using (var kp = new Pen(Theme.Blue, 2.5f * S)) { g.FillEllipse(kb, cxr - 9 * S, y + 2 * S, 18 * S, 18 * S); g.DrawEllipse(kp, cxr - 9 * S, y + 2 * S, 18 * S, 18 * S); }
                knobAt = new PointF(cxr, y + 11 * S);   /* review L-9: a new device or a Wi-Fi hop bursts from the minute on the slider */
                Hint(replayCanvas, new RectangleF(px, y - 4 * S, Math.Max(60 * S, cxr - px - 14 * S), 30 * S), "replay.SLIDER");   /* review L-12: its ? sits left of the knob, never on it */
                y += 32 * S;
                // step buttons, and the minute shown at the right
                cx = x;
                // review ML-4 / L-10: translated step labels, and short ones when the full row would run into the time
                string mn = " " + L.T("min"); string hmT = at.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture); float hmW = g.MeasureString(hmT, Draw.fHead).Width + 16 * S;
                var steps = new[] { Tuple.Create("‹ " + L.T("Previous problem"), -999), Tuple.Create("−10" + mn, -10), Tuple.Create("−1" + mn, -1), Tuple.Create("+1" + mn, 1), Tuple.Create("+10" + mn, 10), Tuple.Create(L.T("Next problem") + " ›", 999) };
                if (steps.Sum(b => g.MeasureString(b.Item1, Draw.fSmall).Width + 26 * S) > w - hmW)
                    steps = new[] { Tuple.Create("‹", -999), Tuple.Create("−10", -10), Tuple.Create("−1", -1), Tuple.Create("+1", 1), Tuple.Create("+10", 10), Tuple.Create("›", 999) };
                int prevP = ProblemFrom(-1), nextP = ProblemFrom(1);
                foreach (var b in steps)
                {
                    string t = b.Item1; int by = b.Item2; var ts = g.MeasureString(t, Draw.fSmall); var br = new RectangleF(cx, y, ts.Width + 20 * S, 30 * S);
                    bool off = (by == -999 && prevP < 0) || (by == 999 && nextP < 0);   /* no problem that way: shown off, not a button that does nothing */
                    Theme.Fill(g, br, 8 * S, off ? Theme.Soft : Theme.Card); if (!off) Theme.Stroke(g, br, 8 * S, Theme.Line, 1);
                    using (var tb = new SolidBrush(off ? Theme.Muted : Theme.Ink)) g.DrawString(t, Draw.fSmall, tb, cx + 10 * S, y + (30 * S - ts.Height) / 2);
                    if (off) { }
                    else if (by == -999) ActNamed(replayCanvas, br, delegate { ReplayNextProblem(-1); }, (by == -999 ? L.T("Previous problem") : by == 999 ? L.T("Next problem") : t + (t.EndsWith(mn, StringComparison.Ordinal) ? "" : mn)));
                    else if (by == 999) ActNamed(replayCanvas, br, delegate { ReplayNextProblem(1); }, (by == -999 ? L.T("Previous problem") : by == 999 ? L.T("Next problem") : t + (t.EndsWith(mn, StringComparison.Ordinal) ? "" : mn)));
                    else ActNamed(replayCanvas, br, delegate { ReplayStep(by); }, (by == -999 ? L.T("Previous problem") : by == 999 ? L.T("Next problem") : t + (t.EndsWith(mn, StringComparison.Ordinal) ? "" : mn)));
                    cx += br.Width + 6 * S;
                }
                { string hm = at.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture); var hs = g.MeasureString(hm, Draw.fHead); g.DrawString(hm, Draw.fHead, ink, x + w - hs.Width, y + (30 * S - hs.Height) / 2); }
                x = ox; w = ow; y = cardY + chartCardH + 16 * S;

                // the minute itself: one card - what it was in a sentence, then the readings beside the day's usual values
                Func<int, double> V = c => c < row.Length ? row[c] : double.NaN;
                int lvAll = double.IsNaN(V(1)) ? 3 : (int)V(1);
                double cpu = V(2), mem = V(3), down = V(4), gw = V(5), net = V(6), wifi = V(7), up = V(8), gwMax = V(9), netMax = V(10), loss = V(11), rx = V(12), mbD = V(13), mbU = V(14);
                string netName = replayIdx < data.Net.Count ? data.Net[replayIdx] : "";
                // no sample in that minute (Penny checks the internet every 5 min; a check switched off; a router that ignores ping) is
                // "not measured" - grey, never a red outage
                Func<double, string> ms = v => double.IsNaN(v) ? "not measured" : v.ToString("0", CultureInfo.CurrentCulture) + " ms";
                double pd0 = replayIdx < data.Pc.Count ? data.Pc[replayIdx][0] : double.NaN, pf0 = replayIdx < data.Pc.Count ? data.Pc[replayIdx][1] : double.NaN;
                int pcLv = (cpu > 90 || mem > 92 || pd0 > 50 || Limits.Short(mem, double.NaN, pf0)) ? 2 : (cpu > 75 || mem > 85 || pd0 > 15) ? 1 : /* 22 Dec: pages read back only count with a memory that is nearly full */ double.IsNaN(cpu) || double.IsNaN(mem) ? 3 : 0;   /* 17 Dec: fine only when CPU and memory were both measured */
                int lanLv = double.IsNaN(gw) ? 3 : gw > Situation.RouterRed ? 2 : gw > Situation.RouterAmber ? 1 : (wifi >= 0 && wifi < 35) ? 1 : 0;
                int netLv = double.IsNaN(net) ? 3 : (net > Situation.NetRed || loss > 5) ? 2 : (net > Situation.NetAmber || loss > 1) ? 1 : double.IsNaN(loss) ? 3 : 0;   /* 17 Dec: loss not measured isn't fine */
                double whyPct; var why = ReplayWhy(replayIdx < data.Why.Count ? data.Why[replayIdx] : "", out whyPct); int lvSay = ReplayDots(lvAll, why, ref pcLv, ref lanLv, ref netLv);
                var snapAt = new Snap { Level = lvAll };
                snapAt.Path = new[] { pcLv, lanLv, netLv, 3, netLv };
                snapAt.PathMain = new[] { double.IsNaN(cpu) ? "-" : cpu.ToString("0", CultureInfo.CurrentCulture) + "% CPU", ms(gw), double.IsNaN(loss) ? "-" : loss.ToString("0.#", CultureInfo.CurrentCulture) + "% lost", "not kept", ms(net) };
                snapAt.PathSub = new[] { double.IsNaN(mem) ? "" : mem.ToString("0", CultureInfo.CurrentCulture) + "% memory", wifi >= 0 ? "Wi-Fi " + wifi.ToString("0", CultureInfo.CurrentCulture) + "%" : "router", "provider", "in history", "internet" };
                snapAt.Headline = Voice.P("Time travelling: ", "Replaying ") + at.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture); snapAt.Chip = "« " + at.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture);
                // the widget on the desktop travels with you while you drag (and for a few seconds after), then comes back to now
                if (!replayExample && (replayDrag || (rewindIdx >= 0 && replayIdx != rewindIdx))) { AppCtx.Rewind = snapAt; AppCtx.RewindUntil = Clock.Mono.AddSeconds(5); }
                rewindIdx = replayIdx;   /* opening the page isn't time travel - only moving the cursor is */
                // crossing a new device or a Wi-Fi hop: a burst of dots
                if (replayIdx != sparkIdx)
                {
                    bool first = sparkIdx < 0; sparkIdx = replayIdx;
                    var hit = data.E.FirstOrDefault(e => Math.Abs((e.T - at).TotalSeconds) <= 60 && ((e.Kind == "lan" && e.Text.StartsWith("New on", StringComparison.Ordinal)) || (e.Kind == "wifi" && Monitor.IsRoamText(e.Text))));
                    if (hit != null && !first) Spark(knobAt, hit.Kind == "lan" ? Voice.P("✨ New device!", "New device") : Voice.P("🦘 Wi-Fi hop!", "Wi-Fi roamed"));
                }
                // in plain words
                // AM-CG-265: only what was measured is vouched for, and more than one cause can be named
                bool known = !double.IsNaN(gw) && !double.IsNaN(net);
                string hh = at.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture);   /* QA 29 Nov CORE-L2: every verdict below goes through L.T */
                string also = pcLv >= 1 && (netLv == 1 || netLv == 2) ? " " + string.Format(L.T("The internet was slow too ({0})."), ms(net)) : "";
                string busyWhy = why == Situation.Kind.Held && !double.IsNaN(whyPct) ? string.Format(L.T("the processor was held back to {0}% of its speed"), whyPct.ToString("0", CultureInfo.CurrentCulture)) : why == Situation.Kind.Graphics && !double.IsNaN(whyPct) ? string.Format(L.T("the graphics card's memory was {0}% full"), whyPct.ToString("0", CultureInfo.CurrentCulture)) : why == Situation.Kind.Driver && !double.IsNaN(whyPct) ? string.Format(L.T("a driver kept the processor busy ({0}% on interrupts) - stutter, crackling sound, mouse lag"), whyPct.ToString("0", CultureInfo.CurrentCulture)) : pd0 > 50 ? string.Format(L.T("the disk took {0} ms per request"), pd0.ToString("0", CultureInfo.CurrentCulture)) : why == Situation.Kind.Memory && !double.IsNaN(mem) || mem > 92 || Limits.Short(mem, double.NaN, pf0) ? string.Format(L.T("memory was {0}% full"), mem.ToString("0", CultureInfo.CurrentCulture)) : string.Format(L.T("CPU {0}%"), cpu.ToString("0", CultureInfo.CurrentCulture));
                string netDet = ms(net) + (double.IsNaN(loss) ? "" : ", " + string.Format(L.T("{0}% lost"), loss.ToString("0.#", CultureInfo.CurrentCulture)));
                string plain = lvSay == 0 && lvAll == 0 && known ? string.Format(L.T("Everything measured was fine at {0}: router {1}, internet {2}."), at.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), ms(gw), ms(net))
                    : lvSay == 0 ? string.Format(L.T("Nothing looked wrong at {0} in what was measured - router {1}, internet {2}."), at.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), ms(gw), ms(net))
                    : pcLv == 2 ? (also != "" ? string.Format(L.T("Your PC was the busy one at {0} ({1})."), hh, busyWhy) + also : string.Format(L.T("Your PC was the busy one at {0} ({1})."), hh, busyWhy))
                    : (lanLv == 1 || lanLv == 2) && (netLv == 3 || lanLv >= netLv) ? (wifi >= 0 ? string.Format(L.T("The trouble at {0} was close to you - the router took {1} with Wi-Fi at {2}%."), hh, ms(gw), wifi.ToString("0", CultureInfo.CurrentCulture)) : string.Format(L.T("The trouble at {0} was close to you - the router took {1}."), hh, ms(gw)))
                    : netLv == 1 || netLv == 2 ? (lanLv == 0 ? string.Format(L.T("Your side was fine at {0} (router {1}); the internet was slow or dropping ({2})."), hh, ms(gw), netDet) : lanLv == 3 ? string.Format(L.T("At {0} the internet was slow or dropping ({1}). The router wasn't measured then, so it could have been on your side too."), hh, netDet) : string.Format(L.T("At {0} the internet was slow or dropping ({1})."), hh, netDet))
                    : pcLv == 1 ? string.Format(L.T("Your PC was the busy one at {0} ({1})."), hh, busyWhy)
                    : why == Situation.Kind.NamesDown || why == Situation.Kind.NamesSlow ? string.Format(L.T("Websites were slow to open at {0}, or didn't: finding their addresses (DNS) was the slow part."), hh)
                    : string.Format(L.T("AdeeboMeter marked {0} as worth a look, but the readings kept from that minute don't show why."), hh);   /* 22 Dec: said over five green dots, so it says that they are */
                if (replayGap >= 0) plain = string.Format(L.T("No recording at {0} - AdeeboMeter wasn't running or history was off. The nearest reading, {1}: {2}"), replayDay.Value.Date.AddSeconds(replayGap).ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), hh, plain);
                // AM-CG-269: the hour the clocks go back happens twice - the second one says so
                if (replayIdx < data.Off.Count && data.Off[replayIdx] != int.MinValue) { int oi = data.Off[replayIdx]; if (Enumerable.Range(0, replayIdx).Any(j => j < data.Off.Count && data.Off[j] != int.MinValue && data.Off[j] != oi && Math.Abs(data.M[j][0] - sec) < 60)) plain = string.Format(L.T("({0} for the second time - the clocks went back) {1}"), hh, plain); }
                {
                    float mY = y, ix = x + 20 * S, iw = w - 40 * S, th = 80 * S;
                    float plh = Draw.Measure(plain, Draw.fBig, (int)iw).Height;
                    Func<double, string, string> dayOf = (m0, u) => double.IsNaN(m0) ? "" : L.T("usually") + " " + m0.ToString("0", CultureInfo.CurrentCulture) + u;   /* review L-4: the day's middle value, said as such */
                    var tiles = new[] {
                        new[] { "This PC", double.IsNaN(cpu) ? L.T("not measured") : cpu.ToString("0", CultureInfo.CurrentCulture) + "% " + Kit.Sent("CPU"), dayOf(replayMed[2], "%"), pcLv.ToString(CultureInfo.InvariantCulture), "path.PC" },
                        new[] { "Your router", L.T(ms(gw)), dayOf(replayMed[5], " ms"), lanLv.ToString(CultureInfo.InvariantCulture), "path.LAN" },
                        new[] { "The internet", L.T(ms(net)), dayOf(replayMed[6], " ms"), netLv.ToString(CultureInfo.InvariantCulture), "path.Internet" },
                        new[] { "Lost replies", double.IsNaN(loss) ? "-" : loss.ToString("0.#", CultureInfo.CurrentCulture) + "%", dayOf(replayMed[11], "%"), (double.IsNaN(loss) ? 3 : loss > 5 ? 2 : loss > 1 ? 1 : 0).ToString(CultureInfo.InvariantCulture), "" },
                        new[] { "Wi-Fi signal", wifi >= 0 ? wifi.ToString("0", CultureInfo.CurrentCulture) + "%" : L.T("not on Wi-Fi"), wifi >= 0 ? dayOf(replayMed[7], "%") : "", (wifi < 0 ? 3 : wifi < 35 ? 1 : 0).ToString(CultureInfo.InvariantCulture), "" } };
                    int cols = iw > 700 * S ? 5 : 3; float tilesH = (cols >= 5 ? 1 : 2) * (th + 8 * S) - 8 * S;
                    var mr = new RectangleF(x, mY, w, 18 * S + plh + 14 * S + tilesH + 14 * S);
                    Kit.Box(g, mr, 14 * S);
                    using (var pb = new SolidBrush(Theme.Ink)) g.DrawString(plain, Draw.fBig, pb, new RectangleF(ix, mY + 18 * S, iw, plh + 6));
                    using (var dl = new Pen(Theme.Line2)) g.DrawLine(dl, ix, mY + 18 * S + plh + 7 * S, ix + iw, mY + 18 * S + plh + 7 * S);
                    PaintReadings(g, replayCanvas, tiles, ix, mY + 18 * S + plh + 14 * S, iw, cols, th);
                    y = mr.Bottom + 14 * S;
                }
                if (replayIdx >= 0 && replayIdx < data.M.Count) y = PaintTmPins(g, x, y, w, at, data.M[replayIdx], netName);   /* pin this minute, compare a pin with now (FullView.TimePins.cs) */

                // every number with where it came from - for engineers (Details on); the readings above cover everyone else
                if (Cfg.Details)
                {
                // the numbers, each with where it came from; compared with the rest of that day
                g.DrawString(Kit.Sent("THAT MINUTE  ·  COMPARED WITH THE DAY'S MIDDLE VALUE"), Draw.fTiny, muted, x, y); y += 22 * S;
                var rows = new List<object[]> {
                    new object[] { L.T("Router answered in"), ms(gw) + (Cfg.Details && !double.IsNaN(gwMax) ? " (worst " + ms(gwMax) + ")" : ""), "m", replayMed[5], gw, " ms" },
                    new object[] { L.T("Internet answered in"), ms(net) + (Cfg.Details && !double.IsNaN(netMax) ? " (worst " + ms(netMax) + ")" : ""), "m", replayMed[6], net, " ms" },
                    new object[] { "Lost replies", double.IsNaN(loss) ? "-" : loss.ToString("0.#", CultureInfo.CurrentCulture) + "%", "m", replayMed[11], loss, "%" },
                    new object[] { "Wi-Fi signal", wifi >= 0 ? wifi.ToString("0", CultureInfo.CurrentCulture) + "%" : "not on Wi-Fi / hidden", wifi >= 0 ? "w" : "u", replayMed[7], wifi, "%" },
                    new object[] { "Your traffic", (double.IsNaN(down) ? "?" : down.ToString("0.0", CultureInfo.CurrentCulture)) + " Mb/s down · " + (double.IsNaN(up) ? "?" : up.ToString("0.0", CultureInfo.CurrentCulture)) + " Mb/s up", "w", double.NaN, double.NaN, "" },
                    new object[] { "Processor / memory", (double.IsNaN(cpu) ? "?" : cpu.ToString("0", CultureInfo.CurrentCulture)) + "% / " + (double.IsNaN(mem) ? "?" : mem.ToString("0", CultureInfo.CurrentCulture)) + "%", "w", replayMed[2], cpu, "%" } };
                double pdisk = replayIdx < data.Pc.Count ? data.Pc[replayIdx][0] : double.NaN, pfault = replayIdx < data.Pc.Count ? data.Pc[replayIdx][1] : double.NaN;
                if (!double.IsNaN(pdisk)) rows.Add(new object[] { "Disk latency", pdisk.ToString("0.0", CultureInfo.CurrentCulture) + " ms per request" + (pdisk > 15 ? " - slow" : ""), "w", double.NaN, double.NaN, "" });
                if (!double.IsNaN(pfault)) rows.Add(new object[] { L.T("Memory read back from disk"), pfault.ToString("0", CultureInfo.CurrentCulture) + " pages/s" + (pfault > Limits.PagesAmber ? mem > Limits.MemShort ? " - memory was nearly full" : " - memory wasn't full: mostly files being opened" : ""), "w", double.NaN, double.NaN, "" });
                if (Cfg.Details) { rows.Add(new object[] { L.T("Wi-Fi link rate"), double.IsNaN(rx) ? "-" : rx.ToString("0", CultureInfo.CurrentCulture) + " Mb/s", "w", replayMed[12], rx, " Mb/s" }); rows.Add(new object[] { L.T("Data that minute"), (double.IsNaN(mbD) ? "?" : mbD.ToString("0.0", CultureInfo.CurrentCulture)) + " MB down · " + (double.IsNaN(mbU) ? "?" : mbU.ToString("0.0", CultureInfo.CurrentCulture)) + " MB up", "w", double.NaN, double.NaN, "" }); }
                float nameW = Math.Min(230 * S, w * 0.3f), cmpW = Math.Min(220 * S, w * 0.28f);
                // the rows sit on a raised card
                Kit.Box(g, new RectangleF(x, y, w, rows.Count * 30 * S + 12 * S)); float rx0 = x, rw0 = w; x += 16 * S; w -= 32 * S; y += 6 * S; int ri = 0;
                foreach (var rr in rows)
                {
                    g.DrawString((string)rr[0], Draw.fBodyB, ink, x, y + 5 * S);
                    g.DrawString((string)rr[1], Draw.fBody, sub, x + nameW, y + 5 * S);
                    double med = (double)rr[3], val = (double)rr[4];
                    if (!double.IsNaN(med) && !double.IsNaN(val) && val >= 0)
                    {
                        string c = "day: " + med.ToString("0", CultureInfo.CurrentCulture) + ((string)rr[5]).TrimStart() ;
                        bool worse = ((string)rr[0]).StartsWith("Wi-Fi", StringComparison.Ordinal) ? val < med * 0.7 : val > Math.Max(med * 2, med + 10);
                        using (var cb = new SolidBrush(worse ? Theme.LvText(1) : Theme.Muted)) g.DrawString(c + (worse ? "  - worse than usual" : ""), Draw.fSmall, cb, x + w - cmpW - 140 * S, y + 7 * S);
                    }
                    Evidence.Pill(g, (string)rr[2], x + w - 130 * S, y + 6 * S, at);
                    Hint(replayCanvas, new RectangleF(x + w - 130 * S, y, 130 * S, 28 * S), Evidence.Key((string)rr[2]));
                    y += 30 * S; if (++ri < rows.Count) g.DrawLine(line, x, y, x + w, y);
                }
                x = rx0; w = rw0; y += 22 * S;
                }
                // what changed around then
                var near = data.E.Where(e => Math.Abs((e.T - at).TotalMinutes) <= 15).OrderBy(e => e.T).ToList();
                // in a card, like the two above (24 Nov mockup)
                float ex0 = x, ew0 = w; Kit.Box(g, new RectangleF(x, y, w, 14 * S + 22 * S + Math.Max(1, near.Count) * 26 * S + 10 * S), 14 * S); x += 16 * S; w -= 32 * S; y += 14 * S;
                g.DrawString(Kit.Sent("WHAT CHANGED 15 MINUTES EITHER SIDE"), Draw.fTiny, muted, x, y); y += 22 * S;
                if (near.Count == 0) { g.DrawString(Voice.P("Nothing changed around then. Quiet minute.", "No changes within 15 minutes."), Draw.fBody, muted, x, y); y += 26 * S; }
                using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    foreach (var e in near)
                    {
                        g.DrawString(e.T.ToString(AdeeboMeter.Draw.Loc("HH:mm:ss"), CultureInfo.CurrentCulture), Draw.fSmall, muted, x, y + 4 * S);
                        Draw.LvDot(g, e.Lv, x + 76 * S, y + 7 * S, 10 * S, 10 * S);
                        g.DrawString(EventShown(e.Text), Draw.fBody, ink, new RectangleF(x + 96 * S, y + 2 * S, w - 96 * S, 20 * S), nowrap);
                        Hint(replayCanvas, new RectangleF(x + 76 * S, y, w - 76 * S, 26 * S), "kind." + e.Kind);
                        var te = e.T; ActNamed(replayCanvas, new RectangleF(x, y, 70 * S, 26 * S), delegate { ReplayAt(te.TimeOfDay.TotalSeconds / 86400.0); }, e.T.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + " " + e.Text);
                        y += 26 * S; g.DrawLine(line, x, y, x + w, y);
                    }
                x = ex0; w = ew0; y += 24 * S;
                g.DrawString(L.T("DNS is not kept in history (the grey dot). Every number is AdeeboMeter's own one-minute average from that day's file on this PC."), Draw.fSmall, muted, new RectangleF(x, y, w, 36 * S));
                y += 40 * S;
            }
            PaintSparks(g);
            var need = new Size(0, (int)(y + 20 * S));
            SetNeed(replayCanvas, need);
        }
    }
}
