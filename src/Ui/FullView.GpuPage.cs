// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "much better, build all"): My PC › GPU and My PC › Hardware, as the mockup. One signature on GPU - the bar
    // of who holds the graphics memory - and one line on Hardware that says what holds the PC back. Colour only for state
    // (blue normal, amber near a limit, red a hard stop); numbers with small bars; nothing hidden behind hover; no animation.
    sealed partial class FullView
    {
        Panel gpuPage, hwPage; DB gpuCanvas, hwCanvas; string gpuRange = "now"; GpuNow.View gpuLive; readonly Dictionary<string, GpuNow.View> gpuHists = new Dictionary<string, GpuNow.View>(StringComparer.Ordinal); GpuNow.Snap gpuKept;   /* gpuKept: the last whole reading kept, until this visit's first */ string gpuHistAsked = ""; DateTime gpuHistAskedAt = DateTime.MinValue; int gpuHistGen; string[] gpuSigs; string hwSig = ""; DateTime gpuSaidAt = DateTime.MinValue, hwSaidAt = DateTime.MinValue;
        DateTime gpuDrawn = DateTime.MinValue, hwDrawn = DateTime.MinValue; string gpuSideSig = ""; volatile bool hwFactsBusy; volatile HwSpecs.Specs hwSpecs; DateTime hwCopied = DateTime.MinValue;   /* hwSpecs: taken on the facts thread - paint never asks WMI */

        Panel[] BuildGpuPages()
        {
            gpuPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            gpuCanvas = new DB { Name = "gpuCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            gpuCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintGpuPage(e.Graphics); }; Wire(gpuCanvas); gpuPage.Controls.Add(gpuCanvas);
            hwPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            hwCanvas = new DB { Name = "hwCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            hwCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintHwPage(e.Graphics); }; Wire(hwCanvas); hwPage.Controls.Add(hwCanvas);
            return new Panel[] { gpuPage, hwPage };
        }
        void GpuPagesShow()
        {
            if (gpuPage == null) return;
            gpuPage.Visible = tab == "gpu"; hwPage.Visible = tab == "hw";
            if (tab == "gpu") { gpuSigs = null; gpuSaidAt = DateTime.MinValue; KeptShow("gpu"); GpuNow.Touch(); GpuHistLoad(); }
            if (tab == "hw") { hwSig = ""; hwSaidAt = DateTime.MinValue; HwLive.Touch(); GpuNow.Touch(); HwFactsLoad(false); }
        }
        // the 1 s tick: keep what's shown fresh, a reading every 5 s (the readers run on their own threads); redraw only when a
        // new reading landed - on AI & Agents (its Now tab, where the card is) and Gamer only when a value their card shows changed
        void GpuPagesTick()
        {
            if (gpuPage == null) return;
            if (tab == "gpu" && gpuPage.Visible) { GpuNow.Touch(); GpuHistLoad(); var s = GpuNow.Last; if (s != null && s.At != gpuDrawn) { gpuDrawn = s.At; GpuRedraw(s); if (s.Full) KeepOwn("gpu", PageKeep.Of(s), 30); } SayValues(gpuCanvas, ref gpuSaidAt, GpuSpoken); }
            if (tab != "hw" && tab != "gamer" && !HwLive.Wanted) HwLive.Release();
            if (tab == "hw" && hwPage.Visible) { HwTouch5(); GpuNow.Touch(5); var l = HwLive.Last; if (l != null && l.At != hwDrawn) { hwDrawn = l.At; HwRedraw(l); } SayValues(hwCanvas, ref hwSaidAt, HwSpoken); }
            if (tab != "hw" && tab != "gamer") HwLive.Drop();
            if (tab == "gamer" || (tab == "ai" && (aiTab == "over" || aiTab == "agents" || aiTab == "run")))
            {
                GpuNow.Touch(5); if (tab == "gamer") HwTouch5();
                var s = GpuNow.Last; if (s != null && s.At != gpuDrawn)
                {
                    gpuDrawn = s.At; string sig = GpuSideSig(s, tab == "gamer");
                    if (sig != gpuSideSig) { gpuSideSig = sig; var cv = tab == "gamer" ? (Control)gamerCanvas : aiCanvas; if (cv != null) cv.Invalidate(); }
                }
            }
            else gpuSideSig = "";   /* coming back draws it again */
        }
        // QA-028/029: a new reading redraws only the cards whose words or bars changed (the painter marks them with LiveSpot); the
        // whole page only when its shape changed (another card, a new headline)
        static readonly string[] GpuSpots = { "", "verdict", "tiles", "mem", "doing", "chart", "details" };
        void GpuRedraw(GpuNow.Snap s)
        {
            var was = gpuSigs; var now = gpuSigs = GpuSigs(s, GpuViewNow(s));
            if (was == null || was[0] != now[0]) { gpuCanvas.Invalidate(); return; }
            var ids = Enumerable.Range(1, now.Length - 1).Where(i => was[i] != now[i]).Select(i => GpuSpots[i]).ToArray();
            if (ids.Length > 0 && !RedrawSpots(gpuCanvas, ids)) gpuCanvas.Invalidate();
        }
        internal static string[] GpuSigs(GpuNow.Snap s, GpuNow.View v)
        {
            Func<double[], string> three = a => a == null ? "" : string.Join(",", a.Select(GN0)); int lv; string say = GpuNow.Verdict(s, out lv);
            return new[] {
                s.Real + "|" + s.Name + "|" + s.Integrated + "|" + s.Nv + "|" + s.DedTotalMb + "|" + s.Driver + "|" + s.LinkGen + "|" + s.LinkWidth, lv + say,
                string.Join("|", GN0(s.Busy), Gb1(s.DedUsedMb), Gb1(s.SharedUsedMb), GN0(s.TempC), s.Held, GN0(s.Watts), GN0(s.WattLimit), GN0(s.Clk), GN0(s.Fan), v == null ? "" : three(v.StBusy) + "|" + three(v.StTemp) + "|" + Gb1(v.StMem[2])),
                Gb1(s.DedUsedMb) + string.Join("|", s.Apps.Take(4).Select(a => a.Name + Gb1(a.DedMb))),
                string.Join("|", s.Eng.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => e.Key + GN0(e.Value))),
                v == null ? "" : v.Key + v.At.Ticks + GpuNow.SaveFailing,
                string.Join("|", GN0(s.Clk), GN0(s.ClkMax), GN0(s.MemClk), GN0(s.Fan), s.Held, s.Held == "power" ? GN0(s.Watts) : "", s.Busy >= 30, s.Rebar) };
        }
        void HwRedraw(HwLive.Live l)
        {
            var gs = GpuNow.Last; var h = HwLive.Holding(hwSpecs, HwLive.FactsNow, l, gs); int hl; string head = HwLive.Headline(h, out hl), why = string.Join("|", h.Select(z => z.Text));
            string sig = string.Join("|", hl, head, why, l.Threads.Length, l.CpuLost, gs == null ? -1 : gs.Rebar, hwReading, hwFactsBusy, hwCopied.Ticks, Clock.Age(hwCopied).TotalSeconds < 3, DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture));   /* the minute: "up since" and how old the kept facts are */
            bool same = sig == hwSig; hwSig = sig; if (!same || !RedrawSpots(hwCanvas, "cpu", "ram", "disks")) hwCanvas.Invalidate();
        }
        // QA-011/012: what the page shows, in words, as the canvas's description - a screen reader reads it when asked; no event is
        // sent, and it is made at most every 10 s
        static void SayValues(Control c, ref DateTime at, Func<string> say)
        {
            if (Clock.Age(at).TotalSeconds < 10) return; at = DateTime.Now;
            string t = say(); if (c.AccessibleDescription != t) c.AccessibleDescription = t;
        }
        static string GpuRangeName(string r) { return r == "now" ? L.T("The last few minutes") : r == "1h" ? L.T("The last hour") : r == "24h" ? L.T("The last 24 hours") : L.T("The last 7 days"); }
        string GpuSpoken() { var s = GpuNow.Last; return GpuWords(s, s == null ? null : GpuViewNow(s), GpuRangeName(gpuRange)); }
        internal static string GpuWords(GpuNow.Snap s, GpuNow.View v, string range)
        {
            int lv; if (s == null || !s.Real) return GpuNow.Verdict(s, out lv);
            Func<double, string, string> N = (x, u) => double.IsNaN(x) ? L.T("not known") : GN0(x) + u; Func<double, string> M = x => double.IsNaN(x) ? L.T("not known") : Gb1(x);
            var r = new List<string> { s.Name, L.T("GPU busy") + " " + N(s.Busy, "%"), (s.Integrated ? L.T("Borrowed memory") : L.T("Graphics memory")) + " " + M(s.HeldMb()) + (s.Integrated || double.IsNaN(s.DedTotalMb) ? "" : " " + L.T("of") + " " + Gb1(s.DedTotalMb)), L.T("Temperature") + " " + N(s.TempC, "°C"), L.T("Power") + " " + N(s.Watts, " W") };
            if (v != null && !double.IsNaN(v.StBusy[0])) r.Add(range + ": " + L.T("busy") + " " + L.T("low") + " " + GN0(v.StBusy[0]) + "%, " + L.T("usual") + " " + GN0(v.StBusy[1]) + "%, " + L.T("high") + " " + GN0(v.StBusy[2]) + "%" + (double.IsNaN(v.StMem[2]) ? "" : ", " + L.T("memory") + " " + L.T("high") + " " + Gb1(v.StMem[2])));
            return string.Join(". ", r) + ".";
        }
        string HwSpoken() { int lv; var l = HwLive.Last; return HwWords(HwLive.Headline(HwLive.Holding(hwSpecs, HwLive.FactsNow, l, GpuNow.Last), out lv), l, hwSpecs == null ? 0 : hwSpecs.BaseMhz); }
        internal static string HwWords(string headline, HwLive.Live l, int baseMhz)
        {
            if (l == null) return L.T("Reading the hardware...");
            Func<double, string> P = x => double.IsNaN(x) ? L.T("not known") : GN0(x) + "%"; double ghz = l.GhzNow(baseMhz);
            var r = new List<string> { headline.TrimEnd('.'), L.T("Processor") + ": " + L.T("Busy") + " " + P(l.Busy) + (double.IsNaN(ghz) ? "" : ", " + ghz.ToString("0.0#", CultureInfo.CurrentCulture) + " GHz"), L.T("Memory") + ": " + (double.IsNaN(l.UsedMb()) ? L.T("not known") : Gb1(l.UsedMb()) + " " + L.T("of") + " " + Gb1(l.TotalMb)) };
            var d = l.Disks.Where(z => !double.IsNaN(z.Value[0])).OrderBy(z => z.Key, StringComparer.Ordinal).Take(6).Select(z => z.Key + " " + L.T("busy") + " " + GN0(z.Value[0]) + "%").ToList();
            if (d.Count > 0) r.Add(L.T("Storage") + ": " + string.Join(", ", d));
            return string.Join(". ", r) + ".";
        }
        static void HwTouch5() { var l = HwLive.Last; if (l == null || (DateTime.Now - l.At).TotalSeconds >= 5) HwLive.Touch(); }
        // what the AI card (free memory, who holds it) or Gamer's card (memory, busy, heat, who else, the processor) shows, as text
        static string GpuSideSig(GpuNow.Snap s, bool gamer)
        {
            if (!s.Real) return "none";
            var sb = new System.Text.StringBuilder(GpuNow.Gb(s.FreeMb())).Append('|').Append(GpuNow.Gb(s.HeldMb())).Append('|').Append(GpuNow.Gb(s.DedTotalMb));
            foreach (var a in s.Apps.Take(4)) sb.Append('|').Append(a.Name).Append(' ').Append(GpuNow.Gb(a.DedMb)).Append(gamer ? " " + GN0(a.Busy) : "");
            if (gamer) { var l = HwLive.Last; sb.Append('|').Append(GN0(s.Busy)).Append('|').Append(GN0(s.TempC)).Append('|').Append(s.Held).Append('|').Append(l == null ? "" : GN0(l.Busy)); }
            return sb.ToString();
        }
        // 1.1.9 (21 Dec): the slow facts - WMI's specs, the memory sticks, the screens, 30 days of hardware errors - from the soft
        // run's kept read (PageKeep, "page:hw") at once; read again on Check again, or when nothing is kept. The live
        // counters (busy, speed, heat, memory in use, disk and graphics card) stay live while the page is open
        DateTime hwAt = DateTime.MinValue; volatile bool hwReading;
        void HwFactsLoad(bool fresh)
        {
            if (hwFactsBusy) return;
            var peek = ToolMemory.Latest(PageKeep.Prefix + "hw", ToolMemory.View);
            if (!fresh && hwSpecs != null && HwLive.FactsNow != null && (peek == null || peek.At <= hwAt) && PageKeep.Plan(hwAt, false) == 0) return;
            hwFactsBusy = true; DateTime shownAt = hwAt; if (fresh) { hwReading = true; PageKeep.Asked("hw"); }
            Task.Factory.StartNew(() =>
            {
                try
                {
                    PageKeep.Hw k = null; int plan = 2;
                    if (!fresh) { var r = PageKeep.Kept("hw"); k = PageKeep.Unrow<PageKeep.Hw>(r); if (k != null && k.Specs != null && k.Facts != null) { k.At = r.At; plan = PageKeep.Plan(r, false); } else k = null; }
                    if (plan != 0 && !fresh) { hwReading = true; PageKeep.Asked("hw"); }
                    if (k != null && k.At > shownAt) { if (plan == 0) HwUse(k); else HwPost(k); }   /* QA-036: shown at once only when a slow read follows - the end draws the rest */
                    if (fresh || plan != 0)
                    {
                        var f = PageKeep.Testing ? null : PageKeep.ReadHw();   /* 21 Dec: the specs (WMI, can wait 30 s) here, not in paint */
                        if (f != null) { PageKeep.Keep("hw", f); HwUse(f); }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hw facts: " + e.Message); }
                finally { hwFactsBusy = false; hwReading = false; }
                try { BeginInvoke((Action)delegate { if (!IsDisposed && hwCanvas != null) hwCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
        internal void HwUse(PageKeep.Hw k) { hwSpecs = k.Specs; HwLive.UseKept(k.Facts); hwAt = k.At; }
        void HwPost(PageKeep.Hw k) { HwUse(k); try { BeginInvoke((Action)delegate { if (!IsDisposed && hwCanvas != null) hwCanvas.Invalidate(); }); } catch (InvalidOperationException) { } }
        // QA-017/023/024/034: a series is kept with the range and the card it was read for, stays while it is under a minute old, is read
        // again while the page is open, and an answer that isn't the newest question's is dropped
        static string GpuHistKey(string range, GpuNow.Snap s) { return range + "|" + s.Integrated + "|" + GpuNow.AdapterKey(s.Name); }
        internal static bool GpuHistDue(string want, string have, DateTime haveAt, string asked, DateTime askedAt)
        {
            if (want == have && Clock.Age(haveAt).TotalSeconds < 60) return false;
            return want != asked || Clock.Age(askedAt).TotalSeconds >= 30;
        }
        void GpuHistLoad()
        {
            var s = GpuNow.Last ?? gpuKept; if (gpuRange == "now" || s == null || !s.Real) return;
            string r = gpuRange, key = GpuHistKey(r, s), card = s.Name; bool own = s.Integrated;
            GpuNow.View had; gpuHists.TryGetValue(key, out had);
            if (!GpuHistDue(key, had == null ? "" : key, had == null ? DateTime.MinValue : had.At, gpuHistAsked, gpuHistAskedAt)) return;
            int gen = ++gpuHistGen; gpuHistAsked = key; gpuHistAskedAt = DateTime.Now;
            Task.Factory.StartNew(() =>
            {
                var at = DateTime.Now; bool failed = true; var h = new List<GpuNow.Pt>();
                try { h = GpuNow.History(at.AddHours(r == "1h" ? -1 : r == "24h" ? -24 : -24 * 7), at, out failed); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu hist: " + e.Message); }
                var v = GpuNow.Build(h, card, own, key, at, 150); v.Failed = failed;   /* one line a minute: two missing is a gap. QA-030: the numbers are worked out once here, not in every paint */
                try { BeginInvoke((Action)delegate { if (IsDisposed || gen != gpuHistGen) return; gpuHistAsked = ""; if (!v.Failed || !gpuHists.ContainsKey(key)) { if (gpuHists.Count > 5) gpuHists.Clear(); gpuHists[key] = v; }   /* 22 Dec: each range keeps its last view - switching never blanks it */ gpuSaidAt = DateTime.MinValue; if (gpuCanvas != null && gpuRange != "now" && !RedrawSpots(gpuCanvas, "tiles", "chart")) gpuCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
        // the series for the range shown; null while it is being read
        GpuNow.View GpuViewNow(GpuNow.Snap s)
        {
            string key = GpuHistKey(gpuRange, s);
            if (gpuRange != "now") { GpuNow.View h; return gpuHists.TryGetValue(key, out h) ? h : null; }
            if (gpuLive == null || gpuLive.At != s.At || gpuLive.Key != key) gpuLive = GpuNow.Build(GpuNow.Recent(), s.Name, s.Integrated, key, s.At, GpuNow.ReadEvery * 4);
            return gpuLive;
        }
        static string Gb1(double mb) { return GpuNow.Gb(mb); }
        static string GN0(double v) { return double.IsNaN(v) ? "—" : Math.Round(v).ToString("#,0", CultureInfo.CurrentCulture); }

        // a small line chart (values 0..1): busy a solid line, memory a dashed one; the right edge is now (QA-025), a gap stays a gap
        Pen GpuPen(bool busy) { var p = new Pen(busy ? Theme.Blue : Color.FromArgb(200, Theme.Blue), (busy ? 2f : 1.6f) * S); if (!busy) p.DashPattern = new[] { 4f, 2.5f }; return p; }
        void GpuLines(Graphics g, RectangleF r, GpuNow.View v)
        {
            using (var ln = new Pen(Theme.Line2)) { g.DrawLine(ln, r.X, r.Y, r.Right, r.Y); g.DrawLine(ln, r.X, r.Y + r.Height / 2, r.Right, r.Y + r.Height / 2); }
            using (var ln = new Pen(Theme.Line)) g.DrawLine(ln, r.X, r.Bottom, r.Right, r.Bottom);
            using (var m = new SolidBrush(Theme.Muted))
                for (int i = 0; i <= 2; i++) { string t = (100 - 50 * i) + "%"; var ts = g.MeasureString(t, Draw.fTiny); Draw.Str(g, t, Draw.fTiny, m, r.X - 4 * S - ts.Width, r.Y + r.Height * i / 2 - ts.Height / 2); }
            if (v.T.Length < 2) return;
            var t0 = v.T[0]; double span = Math.Max(1, (v.At - t0).TotalSeconds); float floor = r.Bottom - 1.5f * S;   /* a flat line stays visible above the axis */
            var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int k2 = 2; k2 >= 1; k2--)
            {
                var vals = k2 == 1 ? v.Busy : v.Mem; Func<int, PointF> at = i => new PointF(r.X + (float)Math.Max(0, Math.Min(1, (v.T[i] - t0).TotalSeconds / span)) * r.Width, Math.Min(floor, r.Bottom - (float)Math.Max(0, Math.Min(1, vals[i])) * r.Height));
                using (var p = GpuPen(k2 == 1)) using (var b = new SolidBrush(p.Color))
                    foreach (var run in GpuNow.Runs(v.T, vals, v.GapSec))
                    {
                        if (run[0] == run[1]) { var o = at(run[0]); g.FillEllipse(b, o.X - 1.2f * S, o.Y - 1.2f * S, 2.4f * S, 2.4f * S); continue; }   /* a reading on its own: a dot */
                        g.DrawLines(p, Enumerable.Range(run[0], run[1] - run[0] + 1).Select(at).ToArray());
                    }
            }
            g.SmoothingMode = sm;
        }
        RectangleF GpuSeg(Graphics g, Control c, float right, float y, string[][] opts, string cur, Action<string> pick)
        {
            float tw = 0; foreach (var o in opts) tw += g.MeasureString(L.T(o[1]), Draw.fSmall).Width + 22 * S;
            var box = new RectangleF(right - tw - 6 * S, y, tw + 6 * S, 30 * S); Theme.Fill(g, box, 9 * S, Theme.Track); float x = box.X + 3 * S;
            foreach (var o in opts)
            {
                string t = L.T(o[1]); float w = g.MeasureString(t, Draw.fSmall).Width + 22 * S; var r = new RectangleF(x, y + 3 * S, w, 24 * S);
                bool on = o[0] == cur; if (on) Theme.Fill(g, r, 7 * S, Theme.Card);
                using (var b = new SolidBrush(on ? Theme.Ink : Theme.Sub)) Draw.Str(g, t, on ? Draw.fBodyB : Draw.fSmall, b, r.X + 11 * S, r.Y + (on ? 2 : 4) * S);
                string id = o[0]; Act(c, r, delegate { pick(id); }, t); x += w;
            }
            return box;
        }
        // three small numbers under a tile: low / usual / high
        void LowUsualHigh(Graphics g, float x, float y, double[] st, string unit)
        {
            if (st == null || double.IsNaN(st[0])) return; float cx = x;
            using (var m = new SolidBrush(Theme.Muted))
                foreach (var t in new[] { Tuple.Create(L.T("low"), st[0]), Tuple.Create(L.T("usual"), st[1]), Tuple.Create(L.T("high"), st[2]) })
                { string s = t.Item1 + " " + GN0(t.Item2) + unit; Draw.Str(g, s, Draw.fTiny, m, cx, y); cx += g.MeasureString(s, Draw.fTiny).Width + 6 * S; }
        }

        // ================================================================== My PC › GPU
        void PaintGpuPage(Graphics g)
        {
            g.TranslateTransform(gpuCanvas.AutoScrollPosition.X, gpuCanvas.AutoScrollPosition.Y);
            float x = 24 * S, y = 16 * S, w = gpuCanvas.ClientSize.Width - 48 * S; Begin(gpuCanvas);
            var s = GpuNow.Last ?? gpuKept; bool kept = GpuNow.Last == null && s != null;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var seg = GpuSeg(g, gpuCanvas, x + w, y + 5 * S, new[] { new[] { "now", "Now" }, new[] { "1h", "1 h" }, new[] { "24h", "24 h" }, new[] { "7d", "7 days" } }, gpuRange, v => { gpuRange = v; gpuSaidAt = DateTime.MinValue; GpuHistLoad(); gpuCanvas.Invalidate(); });
                string gt = s == null ? L.T("Reading the graphics card...") : s.Real ? s.Name : L.T("No graphics card"), line = "";
                if (s != null && s.Real)
                {
                    line = string.Join(" · ", new[] { s.Integrated ? L.T("built-in graphics") : Gb1(s.DedTotalMb), s.Driver != "" ? L.T("driver") + " " + s.Driver : "", s.MaxWidth > 0 ? "PCIe " + s.LinkGen + ".0 x" + s.LinkWidth : "", "" }.Where(z => z != ""));
                }
                if (s == null || !s.Real)   /* 26 Dec: one card, once - it said "Reading the graphics card..." twice on bare grey */
                {
                    int lv0; y = Kit.Empty(g, x, seg.Bottom + 14 * S, w, "cpu", "home", gt, s == null ? "This takes a few seconds." : GpuNow.Verdict(s, out lv0), null); Need(gpuCanvas, y); return;
                }
                y = Kit.Header(g, x, y, seg.X - x - 14 * S, "g:gpu", gt, line, "home") + 4 * S;
                int vlv; string verdict = GpuNow.Verdict(s, out vlv); if (kept) { vlv = 3; verdict = KeptText(s.At, true, DateTime.Now) + " · " + verdict; }   /* never a colour for now from an earlier reading */
                Theme.Fill(g, new RectangleF(x, y + 5 * S, 9 * S, 9 * S), 4.5f * S, Theme.Lv(vlv));
                using (var vb = new SolidBrush(vlv == 1 || vlv == 2 ? Theme.LvText(vlv) : Theme.Ink)) Draw.Str(g, verdict, Draw.fBody, vb, new RectangleF(x + 18 * S, y, w - 18 * S, 20 * S), nowrap);
                LiveSpot(gpuCanvas, "verdict", new RectangleF(x, y, w, 20 * S)); y += 30 * S;

                // ---- the history behind low / usual / high, and the chart
                var view = GpuViewNow(s); var none = new[] { double.NaN, double.NaN, double.NaN };
                double[] stBusy = view == null ? none : view.StBusy, stTemp = view == null ? none : view.StTemp, stMem = view == null ? none : view.StMem;
                string noSensor = s.NeedsSmi() ? L.T("needs NVIDIA's nvidia-smi") : L.T("not readable here"), noSensor2 = s.NeedsSmi() ? L.T("needs nvidia-smi") : L.T("not readable here");   /* QA-021 */

                // ---- four tiles
                bool four = w >= 820 * S; int cols = four ? 4 : 2; float tg = 12 * S, tw2 = (w - (cols - 1) * tg) / cols, th = 98 * S;
                double mp = s.MemPct(); bool memHigh = !s.Integrated && mp >= 90;
                for (int i = 0; i < 4; i++)
                {
                    var r = new RectangleF(x + (i % cols) * (tw2 + tg), y + (i / cols) * (th + tg), tw2, th); Kit.Box(g, r, 14 * S);
                    float ix = r.X + 16 * S, iw = r.Width - 32 * S;
                    if (i == 0)
                    {
                        var rr = new RectangleF(ix, r.Y + 20 * S, 56 * S, 56 * S); var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var p = new Pen(Theme.Track, 6 * S)) g.DrawEllipse(p, rr);
                        if (!double.IsNaN(s.Busy) && s.Busy > 0.5) using (var p = new Pen(Theme.Blue, 6 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, rr, -90, (float)(3.6 * Math.Min(100, s.Busy)));
                        g.SmoothingMode = sm;
                        float bx = rr.Right + 14 * S;
                        Draw.Str(g, L.T("GPU busy"), Draw.fSmall, muted, bx, r.Y + 14 * S);
                        Draw.Str(g, double.IsNaN(s.Busy) ? "—" : GN0(s.Busy) + "%", Draw.fCardNum, ink, bx - 2 * S, r.Y + 30 * S);
                        LowUsualHigh(g, bx, r.Y + 70 * S, stBusy, "");
                        continue;
                    }
                    string lab, val, foot = ""; double frac = double.NaN; Color c = Theme.Blue; Color vc = Theme.Ink;
                    if (i == 1)
                    {
                        lab = s.Integrated ? L.T("Borrowed memory") : L.T("Graphics memory");
                        val = s.Integrated ? Gb1(s.SharedUsedMb) : Gb1(s.DedUsedMb) + " / " + Gb1(s.DedTotalMb);
                        frac = s.Integrated ? (s.SharedTotalMb > 0 ? s.SharedUsedMb / s.SharedTotalMb : double.NaN) : mp / 100; if (memHigh) { c = Theme.Amber; vc = Theme.LvText(1); }
                        foot = (s.SharedUsedMb > 300 && !s.Integrated ? "+" + Gb1(s.SharedUsedMb) + " " + L.T("shared") + "  " : "") + (double.IsNaN(stMem[2]) ? "" : L.T("high") + " " + Gb1(stMem[2]));
                    }
                    else if (i == 2)
                    {
                        lab = L.T("Temperature") + (s.Held == "" ? "" : " · " + (s.Hot() ? L.T("held by heat") : L.T("not slowing")));
                        val = double.IsNaN(s.TempC) ? "—" : GN0(s.TempC) + "°C"; frac = double.IsNaN(s.TempC) ? double.NaN : s.TempC / 100; if (s.Hot()) { c = Theme.Amber; vc = Theme.LvText(1); }
                        foot = double.IsNaN(s.TempC) ? noSensor : "";
                    }
                    else
                    {
                        lab = L.T("Power"); val = double.IsNaN(s.Watts) ? "—" : GN0(s.Watts) + (double.IsNaN(s.WattLimit) ? " W" : " / " + GN0(s.WattLimit) + " W");
                        frac = double.IsNaN(s.Watts) || double.IsNaN(s.WattLimit) || s.WattLimit <= 0 ? double.NaN : s.Watts / s.WattLimit;
                        foot = double.IsNaN(s.Watts) ? noSensor : string.Join("   ", new[] { double.IsNaN(s.Clk) ? "" : GN0(s.Clk) + " MHz", double.IsNaN(s.Fan) ? "" : L.T("fan") + " " + GN0(s.Fan) + "%" }.Where(z => z != ""));
                    }
                    Draw.Str(g, lab, Draw.fSmall, muted, new RectangleF(ix, r.Y + 12 * S, iw, 18 * S), nowrap);
                    using (var vb = new SolidBrush(vc)) Draw.Str(g, val, Draw.fCardNum, vb, new RectangleF(ix - 2 * S, r.Y + 28 * S, iw + 4 * S, 34 * S), nowrap);
                    if (!double.IsNaN(frac)) MsBar(g, ix, r.Y + 64 * S, iw, frac, c);
                    if (i == 2 && !double.IsNaN(s.TempC)) LowUsualHigh(g, ix, r.Y + 74 * S, stTemp, "");
                    else Draw.Str(g, foot, Draw.fTiny, muted, new RectangleF(ix, r.Y + 74 * S, iw, 16 * S), nowrap);
                }
                LiveSpot(gpuCanvas, "tiles", new RectangleF(x, y, w, (4 / cols) * (th + tg) - tg)); y += (4 / cols) * (th + tg) + 2 * S;

                // ---- who holds the graphics memory (the signature)
                if (!s.Integrated && !double.IsNaN(s.DedTotalMb) && s.DedTotalMb > 0)
                {
                    var card = new RectangleF(x, y, w, 104 * S); Kit.Box(g, card, 14 * S);
                    MsLabel(g, "gpu", L.T("Who holds the graphics memory"), card.X + 16 * S, card.Y + 14 * S);
                    double free = s.FreeMb(); string lead = Gb1(s.DedUsedMb) + " " + L.T("of") + " " + Gb1(s.DedTotalMb) + (s.MemPct() >= Limits.GpuMemFull /* a share of this card: 6 GB free of 8 is nearly all of it */ ? " · " + string.Format(L.T("{0} free - a game starting now may spill into shared memory"), Gb1(free)) : " · " + string.Format(L.T("{0} free"), Gb1(free)));
                    float lx = card.X + 16 * S + g.MeasureString(L.T("Who holds the graphics memory"), Draw.fBodyB).Width + 34 * S;
                    var top = s.Apps.FirstOrDefault(a => a.DedMb >= 64);
                    float linkW = 0; if (top != null) { string lt = L.T("Open an app's passport") + " ›"; linkW = g.MeasureString(lt, Draw.fSmall).Width; string tn = top.Name; MsLink(g, gpuCanvas, lt, card.Right - 16 * S - linkW, card.Y + 15 * S, delegate { OpenPassportByName(tn); }); }
                    Draw.Str(g, lead, Draw.fSmall, muted, new RectangleF(lx, card.Y + 15 * S, Math.Max(10 * S, card.Right - 32 * S - linkW - lx), 18 * S), nowrap);
                    var bar = new RectangleF(card.X + 16 * S, card.Y + 42 * S, card.Width - 32 * S, 24 * S);
                    var parts = new List<Tuple<string, double, Color>>(); var shades = new[] { Theme.Blue, Color.FromArgb(200, Theme.Blue), Color.FromArgb(130, Theme.Blue), Color.FromArgb(80, Theme.Blue) };
                    double named = 0; foreach (var a in s.Apps.Where(a => a.DedMb >= 64).Take(4)) { parts.Add(Tuple.Create(a.Name, a.DedMb, shades[parts.Count])); named += a.DedMb; }
                    double other = Math.Max(0, (double.IsNaN(s.DedUsedMb) ? 0 : s.DedUsedMb) - named); if (other > 32) parts.Add(Tuple.Create(L.T("Windows and others"), other, Color.FromArgb(50, Theme.Blue)));
                    if (memHigh && parts.Count > 0) parts[0] = Tuple.Create(parts[0].Item1, parts[0].Item2, Theme.Amber);
                    Theme.Fill(g, bar, 7 * S, Theme.Track); float bx = bar.X;
                    foreach (var p in parts) { float pw = (float)(bar.Width * Math.Min(1, p.Item2 / s.DedTotalMb)); if (pw < 2 * S) continue; Theme.Fill(g, new RectangleF(bx, bar.Y, Math.Max(2 * S, pw - 2 * S), bar.Height), 5 * S, p.Item3); bx += pw; }
                    float lgx = bar.X, lgy = bar.Bottom + 12 * S;
                    foreach (var p in parts)
                    {
                        string t = p.Item1 + " " + Gb1(p.Item2); var ts = g.MeasureString(t, Draw.fSmall);
                        if (lgx + ts.Width + 20 * S > bar.Right) break;
                        Theme.Fill(g, new RectangleF(lgx, lgy + 4 * S, 9 * S, 9 * S), 2 * S, p.Item3); Draw.Str(g, t, Draw.fSmall, sub, lgx + 14 * S, lgy); lgx += ts.Width + 30 * S;
                    }
                    if (parts.Count == 0) Draw.Str(g, L.T("No program holds much of it right now"), Draw.fSmall, muted, lgx, lgy);
                    LiveSpot(gpuCanvas, "mem", card); y = card.Bottom + 12 * S;
                }
                else LiveSpot(gpuCanvas, "mem", RectangleF.Empty);

                // ---- what it's doing / the chart
                bool wide = w >= 860 * S; float lw = wide ? (w - 12 * S) * 0.42f : w, rx = wide ? x + lw + 12 * S : x, rw = wide ? w - lw - 12 * S : w;
                var dc = new RectangleF(x, y, lw, 176 * S); Kit.Box(g, dc, 14 * S); MsLabel(g, "chart", L.T("What it's doing"), dc.X + 16 * S, dc.Y + 14 * S);
                float ey = dc.Y + 46 * S;
                foreach (var e in GpuNow.EngOrder)
                {
                    double v; if (!s.Eng.TryGetValue(e, out v)) v = double.NaN;   /* QA-026: not listed by Windows - a dash, not 0% */
                    Draw.Str(g, L.T(GpuNow.EngName(e)), Draw.fSmall, ink, new RectangleF(dc.X + 16 * S, ey - 2 * S, 100 * S, 18 * S), nowrap);
                    if (!double.IsNaN(v)) MsBar(g, dc.X + 120 * S, ey + 4 * S, dc.Width - 186 * S, v / 100, Theme.Blue);
                    string vt = double.IsNaN(v) ? "—" : GN0(v) + "%"; var vs = g.MeasureString(vt, Draw.fBodyB); using (var vb = new SolidBrush(v >= 0.5 ? Theme.Ink : Theme.Muted)) Draw.Str(g, vt, Draw.fBodyB, vb, dc.Right - 16 * S - vs.Width, ey - 3 * S);
                    ey += 24 * S;
                }
                LiveSpot(gpuCanvas, "doing", dc); float cy0 = wide ? y : dc.Bottom + 12 * S;
                var cc = new RectangleF(rx, cy0, rw, 176 * S); Kit.Box(g, cc, 14 * S);
                string ct = GpuRangeName(gpuRange); LiveSpot(gpuCanvas, "chart", cc);
                MsLabel(g, "clock", ct, cc.X + 16 * S, cc.Y + 14 * S);
                float kx = cc.X + 16 * S + g.MeasureString(ct, Draw.fBodyB).Width + 36 * S;
                foreach (var kk in new[] { Tuple.Create(L.T("busy"), true), Tuple.Create(L.T("memory"), false) })   /* QA-022: told apart by the line, not only its shade */
                { using (var p = GpuPen(kk.Item2)) g.DrawLine(p, kx, cc.Y + 23 * S, kx + 18 * S, cc.Y + 23 * S); Draw.Str(g, kk.Item1, Draw.fTiny, muted, kx + 22 * S, cc.Y + 16 * S); kx += g.MeasureString(kk.Item1, Draw.fTiny).Width + 38 * S; }
                var chart = new RectangleF(cc.X + 16 * S, cc.Y + 50 * S, cc.Width - 32 * S, 92 * S);
                if (view == null || !view.Any) Draw.Str(g, gpuRange == "now" ? string.Format(L.T("Drawing as it reads, every {0} seconds..."), GpuNow.ReadEvery) : view == null ? L.T("Reading...") : view.Failed ? L.T("couldn't read") : Cfg.GpuHistory ? L.T("Not enough history yet - one point is kept each minute.") : L.T("GPU history is off in Settings."), Draw.fSmall, muted, chart.X, chart.Y + 30 * S);
                else
                {
                    float scale = g.MeasureString("100%", Draw.fTiny).Width + 4 * S; chart.X += scale; chart.Width -= scale; if (g.IsVisible(cc)) GpuLines(g, chart, view);   /* only when this part is being redrawn */
                    string f = gpuRange == "7d" ? "ddd HH:mm" : "HH:mm"; string a0 = view.T[0].ToString(Draw.Loc(f), CultureInfo.CurrentCulture), a1 = L.T("now");
                    Draw.Str(g, a0, Draw.fTiny, muted, chart.X, chart.Bottom + 6 * S); var a1s = g.MeasureString(a1, Draw.fTiny); Draw.Str(g, a1, Draw.fTiny, muted, chart.Right - a1s.Width, chart.Bottom + 6 * S);
                }
                if (gpuRange != "now" && Cfg.GpuHistory && GpuNow.SaveFailing)   /* QA-035 */
                {
                    string sf = L.T("Can't save the history - trying again each minute"); var ss = g.MeasureString(sf, Draw.fTiny); float sfw = Math.Min(ss.Width + 2, cc.Width - 150 * S);
                    using (var ab = new SolidBrush(Theme.LvText(1))) Draw.Str(g, sf, Draw.fTiny, ab, new RectangleF(cc.X + (cc.Width - sfw) / 2, chart.Bottom + 6 * S, sfw, 16 * S), nowrap);
                }
                y = Math.Max(dc.Bottom, cc.Bottom) + 12 * S;

                // ---- details
                var det = new RectangleF(x, y, w, 0); int dcols = w >= 900 * S ? 6 : 3; float dw = (w - 32 * S - (dcols - 1) * 14 * S) / dcols;
                var cells = new List<Tuple<string, string, double, int, string>> {
                    Tuple.Create(L.T("Core clock"), double.IsNaN(s.Clk) ? "—" : GN0(s.Clk) + " MHz", double.IsNaN(s.Clk) || double.IsNaN(s.ClkMax) || s.ClkMax <= 0 ? double.NaN : s.Clk / s.ClkMax, 0, double.IsNaN(s.ClkMax) ? noSensor2 : string.Format(L.T("of {0} max"), GN0(s.ClkMax))),
                    Tuple.Create(L.T("Memory clock"), double.IsNaN(s.MemClk) ? "—" : GN0(s.MemClk) + " MHz", double.IsNaN(s.MemClk) || double.IsNaN(s.MemClkMax) || s.MemClkMax <= 0 ? double.NaN : s.MemClk / s.MemClkMax, 0, double.IsNaN(s.MemClkMax) ? noSensor2 : s.MemClk >= s.MemClkMax * 0.98 ? L.T("full speed") : string.Format(L.T("of {0} max"), GN0(s.MemClkMax))),
                    Tuple.Create(L.T("GPU fan"), double.IsNaN(s.Fan) ? "—" : GN0(s.Fan) + "%", s.Fan / 100, 0, double.IsNaN(s.Fan) ? noSensor2 : L.T("NVIDIA gives %, not RPM")),
                    Tuple.Create(L.T("Slot link"), s.MaxWidth > 0 ? "PCIe " + s.LinkGen + ".0 x" + s.LinkWidth : "—", s.MaxWidth > 0 ? (double)(s.LinkGen * s.LinkWidth) / Math.Max(1, s.MaxGen * s.MaxWidth) : double.NaN, s.Narrow(HwLive.HasBattery()) ? 1 : s.MaxWidth > 0 && (s.LinkWidth < s.MaxWidth || s.LinkGen < s.MaxGen) ? 3 : 0, s.MaxWidth <= 0 ? L.T("not readable here") : s.LinkWidth >= s.MaxWidth && s.LinkGen >= s.MaxGen ? L.T("best the card can do") : s.LinkWidth >= s.MaxWidth && s.Busy < 30 ? L.T("lowered while idle") : string.Format(L.T("can do {0}"), s.MaxGen + ".0 x" + s.MaxWidth)),
                    Tuple.Create(L.T("Held back by"), s.Held == "" ? "—" : L.T(GpuNow.HeldWords(s.Held)), s.Held == "power" ? (double.IsNaN(s.Watts) || double.IsNaN(s.WattLimit) ? 1 : s.Watts / s.WattLimit) : double.NaN, s.Held == "heat" || s.Held == "hardware" ? 1 : 0, s.Held == "" ? noSensor2 : s.Held == "power" ? L.T("not heat") : ""),
                    Tuple.Create(L.T("Driver"), s.Driver == "" ? "—" : s.Driver, double.NaN, 0, s.Rebar == 1 ? L.T("Resizable BAR on") : s.Rebar == 0 ? L.T("Resizable BAR off") : "") };
                /* 26 Dec: "not readable here" stood under six dashes on built-in graphics - what can't be read is named once */
                string cant = ""; if (!s.NeedsSmi()) { cant = string.Join(", ", cells.Where(c => c.Item2 == "—").Select(c => c.Item1)); cells.RemoveAll(c => c.Item2 == "—"); if (cant != "") cant = L.F("Not readable here: {0}", cant); }
                int rowsN = (cells.Count + dcols - 1) / dcols; det.Height = 46 * S + rowsN * 70 * S + (cant != "" ? 26 * S : 0); Kit.Box(g, det, 14 * S);
                if (cant != "") Draw.Str(g, cant, Draw.fSmall, muted, new RectangleF(det.X + 16 * S, det.Bottom - 32 * S, det.Width - 32 * S, 20 * S), nowrap);
                MsLabel(g, "settings", L.T("Details"), det.X + 16 * S, det.Y + 14 * S);
                var hwl = L.T("Hardware") + " ›"; MsLink(g, gpuCanvas, hwl, det.Right - 16 * S - g.MeasureString(hwl, Draw.fSmall).Width, det.Y + 15 * S, delegate { MsGo("hw"); });
                for (int i = 0; i < cells.Count; i++)
                {
                    var c = cells[i]; float cx = det.X + 16 * S + (i % dcols) * (dw + 14 * S), cy = det.Y + 44 * S + (i / dcols) * 70 * S;
                    Draw.Str(g, c.Item1, Draw.fSmall, muted, new RectangleF(cx, cy, dw, 18 * S), nowrap);
                    using (var vb = new SolidBrush(c.Item4 == 1 ? Theme.LvText(1) : Theme.Ink)) Draw.Str(g, c.Item2, Draw.fBodyB, vb, new RectangleF(cx, cy + 17 * S, dw, 20 * S), nowrap);
                    if (!double.IsNaN(c.Item3)) MsBar(g, cx, cy + 40 * S, dw, c.Item3, c.Item4 == 1 ? Theme.Amber : c.Item1 == L.T("Slot link") && c.Item4 == 0 ? Theme.Green : Theme.Blue);
                    Draw.Str(g, c.Item5, Draw.fTiny, muted, new RectangleF(cx, cy + 49 * S, dw, 16 * S), nowrap);
                }
                LiveSpot(gpuCanvas, "details", det); y = det.Bottom + 12 * S;
            }
            Need(gpuCanvas, y);
        }

        // ================================================================== My PC › Hardware
        static bool NoBattery() { try { return (SystemInformation.PowerStatus.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0; } catch (Exception e) { if (e is OutOfMemoryException) throw; return false; } }   /* "desktop" only when Windows says there is none: a laptop whose battery wasn't read said it too */
        void PaintHwPage(Graphics g)
        {
            g.TranslateTransform(hwCanvas.AutoScrollPosition.X, hwCanvas.AutoScrollPosition.Y);
            float x = 24 * S, y = 16 * S, w = hwCanvas.ClientSize.Width - 48 * S; Begin(hwCanvas);
            var hs = hwSpecs;   /* the copy the facts thread took - never WMI in paint */
            var f = HwLive.FactsNow; var l = HwLive.Last; var gs = GpuNow.Last;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                // ---- the one line
                var h = HwLive.Holding(hs, f, l, gs); int hl; HwLive.Headline(h, out hl); bool first = f == null && l == null; if (first) hl = 3;   /* 26 Dec: green and "no heat slowdown" before anything was read */
                string why = first ? "" : h.Count > 0 ? string.Join(" · ", h.Where(z => z.Where != "errors").Select(z => z.Text)) + (h.Any(z => z.Where == "errors") ? (h.All(z => z.Where == "errors") ? "" : "  ·  ") + L.T("Past errors") + ": " + string.Join(" · ", h.Where(z => z.Where == "errors").Select(z => z.Text)) : "") : f != null && f.Whea == 0 && f.BlueScreens == 0 ? L.T("No heat slowdown, no hardware errors in 30 days.") : L.T("No heat slowdown right now.");
                float whyH = Math.Min(54 * S, Draw.Measure(why, Draw.fSmall, (int)(w - 132 * S - g.MeasureString(L.T("Copy report"), Draw.fBodyB).Width)).Height + 2);
                var sc = new RectangleF(x, y, w, 60 * S + whyH); Kit.Box(g, sc, 14 * S);
                var tile = new RectangleF(sc.X + 16 * S, sc.Y + 16 * S, 44 * S, 44 * S); Theme.Fill(g, tile, 12 * S, Theme.LvSoft(hl)); Glyphs.Draw(g, h.Count == 0 ? "thermo" : "chip", new RectangleF(tile.X + 11 * S, tile.Y + 11 * S, 22 * S, 22 * S), Theme.LvText(hl));
                string cp = Clock.Age(hwCopied).TotalSeconds < 3 ? L.T("Copied") : L.T("Copy report"); var cs = g.MeasureString(cp, Draw.fBodyB); var cr = new RectangleF(sc.Right - 16 * S - cs.Width - 28 * S, sc.Y + 22 * S, cs.Width + 28 * S, 32 * S);
                using (var cb = new SolidBrush(Kit.Btn(g, cr, false))) Draw.Str(g, cp, Draw.fBodyB, cb, cr.X + 14 * S, cr.Y + 6 * S);
                Act(hwCanvas, cr, delegate { try { Clipboard.SetText(HwReportText()); hwCopied = DateTime.Now; } catch (Exception ce) { CopyFailed(ce); } hwCanvas.Invalidate(); }, cp);
                float tx = tile.Right + 14 * S, tw = cr.X - tx - 14 * S;
                Draw.Str(g, f == null && l == null ? L.T("Reading the hardware...") : h.Count == 0 && h is HwLive.Finds && ((HwLive.Finds)h).Unread ? L.T("Couldn't read enough to say what holds this PC back") : h.Count == 0 ? L.T("Nothing is holding this PC back right now") : HwLive.Slowing(h) == 0 ? L.T("Nothing slows this PC right now, but it had errors in the last 30 days") : HwLive.Slowing(h) == 1 ? L.T("1 thing is holding this PC back") : string.Format(L.T("{0} things are holding this PC back"), HwLive.Slowing(h)), Draw.fHead, ink, new RectangleF(tx, sc.Y + 14 * S, tw, 26 * S), nowrap);
                using (var cut = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit }) Draw.Str(g, why, Draw.fSmall, sub, new RectangleF(tx, sc.Y + 42 * S, tw, whyH + 2), cut);
                y = sc.Bottom + 12 * S;
                y = KeptLine(g, hwCanvas, x, y, w, hs == null ? DateTime.MinValue : hwAt, hwReading || (hs == null && hwFactsBusy), delegate { HwFactsLoad(true); }, L.T("Parts list and errors"));   /* the bars are live: only the list has a read time */   /* 1.1.9: the specs and errors read by the soft run - when, and Check again */
                { string gl = L.T("Graphics card - how busy, and which app uses it") + " ›"; var gz = g.MeasureString(gl, Draw.fBody); MsLink(g, hwCanvas, gl, x, y, delegate { GoTab("gpu"); }); y += gz.Height + 12 * S; }

                bool wide = w >= 860 * S; float cw = wide ? (w - 12 * S) / 2 : w;
                Func<RectangleF, string, string, string, float> Head = (r, icon, title, right) =>
                {
                    MsLabel(g, icon, title, r.X + 16 * S, r.Y + 14 * S);
                    if (right != "") { var rs = g.MeasureString(right, Draw.fSmall); Draw.Str(g, right, Draw.fSmall, muted, new RectangleF(Math.Max(r.X + 160 * S, r.Right - 16 * S - rs.Width), r.Y + 15 * S, Math.Min(rs.Width + 2, r.Width - 176 * S), 18 * S), nowrap); }
                    return r.Y + 44 * S;
                };
                // a row: name | bar | value (lv 1 amber)
                Func<RectangleF, float, string, double, string, int, float> Row = (r, ry, name, frac, val, lv) =>
                {
                    float nameW = 132 * S, valW = Math.Min(150 * S, r.Width * 0.32f);
                    using (var nb = new SolidBrush(lv == 1 ? Theme.LvText(1) : Theme.Ink)) Draw.Str(g, name, lv == 1 ? Draw.fBodyB : Draw.fSmall, nb, new RectangleF(r.X + 16 * S, ry, nameW, 18 * S), nowrap);
                    if (!double.IsNaN(frac)) MsBar(g, r.X + 16 * S + nameW + 8 * S, ry + 6 * S, r.Width - 32 * S - nameW - valW - 20 * S, frac, lv == 1 ? Theme.Amber : Theme.Blue);
                    var vs = g.MeasureString(val, Draw.fSmall); float vw = Math.Min(vs.Width + 2, valW);
                    using (var vb = new SolidBrush(lv == 1 ? Theme.LvText(1) : lv == 0 && val != "" && char.IsDigit(val[0]) ? Theme.Ink : Theme.Ink)) Draw.Str(g, val, lv == 1 ? Draw.fBodyB : Draw.fSmall, vb, new RectangleF(r.Right - 16 * S - vw, ry, vw, 18 * S), nowrap);
                    using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, r.X + 16 * S, ry + 23 * S, r.Right - 16 * S, ry + 23 * S);
                    return ry + 28 * S;
                };
                Func<double, string> P = v => double.IsNaN(v) ? "—" : GN0(v) + "%";

                // ---- processor
                var pc = new RectangleF(x, y, cw, 0); float py;
                {
                    /* 22 Dec: never a silent row of dashes - the last good reading with its age, or why there is none */
                    var lc = l == null ? null : l.ForCpu(DateTime.Now) ?? l; string cnote = l == null ? L.T("Reading...") : HwLive.CpuNote(l, DateTime.Now); int thr = lc != null ? lc.Threads.Length : 0;
                    pc.Height = 44 * S + 7 * 28 * S + (thr > 0 ? 56 * S : 0) + (cnote != "" ? 34 * S : 0) + 40 * S; Kit.Box(g, pc, 14 * S);
                    py = Head(pc, "chip", L.T("Processor"), hs == null ? "" : hs.Cpu + " · " + hs.Cores + " " + L.T("cores") + " · " + hs.Threads + " " + L.T("threads"));
                    double ghz = l == null ? double.NaN : lc.GhzNow(hs == null ? 0 : hs.BaseMhz);   /* 21 Dec: against the counter's own nominal speed */
                    py = Row(pc, py, L.T("Speed now"), l == null ? double.NaN : lc.PerfPct / 120, double.IsNaN(ghz) ? "—" : ghz.ToString("0.0#", CultureInfo.CurrentCulture) + " GHz · " + P(lc.PerfPct) + " " + L.T("of base"), 0);
                    py = Row(pc, py, L.T("Busy"), l == null ? double.NaN : l.Busy / 100, l == null ? "—" : P(l.Busy), l != null && l.Busy >= 90 ? 1 : 0);
                    py = Row(pc, py, L.T("Resting (C-states)"), l == null ? double.NaN : lc.Resting / 100, l == null || double.IsNaN(lc.Resting) ? "—" : string.Format(L.T("{0} of the time"), P(lc.Resting)), 0);
                    py = Row(pc, py, L.T("Driver time (DPC)"), l == null ? double.NaN : lc.DriverPct() / 20, l == null || double.IsNaN(lc.Dpc) ? "—" : lc.DriverPct().ToString("0.#", CultureInfo.CurrentCulture) + "%" + (lc.DriverPct() < Limits.DriverAmber ? " · " + L.T("fine") : ""), l != null && lc.DriverPct() >= Limits.DriverAmber ? 1 : 0);
                    py = Row(pc, py, L.T("Waiting to run"), l == null || hs == null ? double.NaN : l.Queue / Math.Max(1, hs.Threads), l == null || double.IsNaN(l.Queue) ? "—" : Math.Round(l.Queue) == 1 ? L.T("1 thread") : string.Format(L.T("{0} threads"), GN0(l.Queue)), l != null && hs != null && l.Queue > hs.Threads * 2 ? 1 : 0);
                    py = Row(pc, py, L.T("Switches"), l == null ? double.NaN : l.Switches / 150000, l == null ? "—" : GN0(l.Switches) + " /s", 0);
                    py = Row(pc, py, L.T("Heat / power limit"), l == null || double.IsNaN(lc.Limit) || lc.Limit <= 0 ? double.NaN : !lc.Held() ? 0 : Math.Max(0, 100 - lc.Limit) / 100, l == null || lc.CpuLost ? "—" : double.IsNaN(lc.Limit) || lc.Limit <= 0 ? L.T("not reported") : lc.Limit >= 99.5 ? L.T("not used") : !lc.Held() ? L.T("not slowing it now") : string.Format(L.T("{0} held back"), P(100 - lc.Limit)), l != null && lc.Held() ? 1 : 0);   /* % Performance Limit: what the firmware allows (100 = no limit, 0 = not reported) */
                    if (thr > 0)
                    {
                        float bw = (pc.Width - 32 * S) / thr, bh = 30 * S, by = py + 4 * S;
                        for (int i = 0; i < thr; i++) { float hh = Math.Max(2 * S, bh * (float)Math.Min(1, lc.Threads[i] / 100)); Theme.Fill(g, new RectangleF(pc.X + 16 * S + i * bw, by + bh - hh, Math.Max(2 * S, bw - 3 * S), hh), 2 * S, Theme.Blue); }
                        Draw.Str(g, L.T("each thread") + (lc.Parked >= 0 ? " · " + string.Format(L.T("parked: {0}"), lc.Parked) : ""), Draw.fTiny, muted, pc.X + 16 * S, by + bh + 4 * S); py = by + bh + 22 * S;
                    }
                    if (cnote != "") { Draw.Str(g, cnote, Draw.fTiny, muted, new RectangleF(pc.X + 16 * S, py + 2 * S, pc.Width - 32 * S, 32 * S)); py += 34 * S; }
                    string inside = f == null ? L.T("Reading...") : string.Join(" · ", new[] { lc != null && lc.NominalMhz > 0 /* one figure: WMI's and the counter's differ (2.3 then 1.8 GHz) */ ? L.T("base") + " " + (HwLive.BaseMhz(hs, lc) / 1000.0).ToString("0.0#", CultureInfo.CurrentCulture) + " GHz" : "", f.L2Kb > 0 ? "L2 " + (f.L2Kb >= 1024 ? (f.L2Kb / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " MB" : f.L2Kb + " KB") : "", f.L3Kb > 0 ? "L3 " + (f.L3Kb / 1024.0).ToString("0.#", CultureInfo.CurrentCulture) + " MB" : "", string.Join(" ", f.Features), f.Virt == 1 ? L.T("virtualization on") : f.Virt == 0 ? L.T("virtualization off") : "", f.Family }.Where(z => z != ""));
                    Draw.Str(g, inside, Draw.fTiny, muted, new RectangleF(pc.X + 16 * S, py + 2 * S, pc.Width - 32 * S, 32 * S));
                }
                // ---- memory
                var mc = new RectangleF(wide ? x + cw + 12 * S : x, wide ? y : pc.Bottom + 12 * S, cw, 0);
                {
                    int nst = f == null ? 0 : f.Sticks.Count; int slots = f == null ? 0 : Math.Max(f.Slots, nst); int scol = Math.Min(4, Math.Max(1, slots)); int srow = slots == 0 ? 0 : (slots + scol - 1) / scol;
                    mc.Height = 44 * S + 50 * S + 3 * 28 * S + srow * 50 * S + 34 * S; Kit.Box(g, mc, 14 * S);
                    string tright = hs == null ? "" : HwTools.Gb(hs.RamGb) + (HwSpecs.RamTypeOf(hs) != "" ? " " + HwSpecs.RamTypeOf(hs) : "") + (slots > 0 ? " · " + string.Format(L.T("{0} of {1} slots"), nst, slots) : "");
                    float my = Head(mc, "ram", L.T("Memory"), tright);
                    var bar = new RectangleF(mc.X + 16 * S, my, mc.Width - 32 * S, 18 * S); Theme.Fill(g, bar, 5 * S, Theme.Track);
                    if (l != null && !double.IsNaN(l.TotalMb) && l.TotalMb > 0)
                    {
                        double used = l.UsedMb(), comp = double.IsNaN(l.CompressedMb) ? 0 : l.CompressedMb, cache = double.IsNaN(l.CacheMb) ? 0 : Math.Min(l.CacheMb, l.AvailMb);
                        float bx = bar.X; foreach (var p in new[] { Tuple.Create(Math.Max(0, used - comp), Theme.Blue), Tuple.Create(comp, Color.FromArgb(190, Theme.Blue)), Tuple.Create(cache, Color.FromArgb(90, Theme.Blue)) })
                        { float pw = (float)(bar.Width * p.Item1 / l.TotalMb); if (pw < 2 * S) continue; Theme.Fill(g, new RectangleF(bx, bar.Y, pw - 2 * S, bar.Height), 4 * S, p.Item2); bx += pw; }
                        string lg = string.Format(L.T("{0} in use"), Gb1(used)) + (comp > 0 ? "   " + string.Format(L.T("{0} compressed"), Gb1(comp)) : "") + (cache > 0 ? "   " + string.Format(L.T("{0} cache"), Gb1(cache)) : "") + "   " + string.Format(L.T("{0} free"), Gb1(Math.Max(0, l.AvailMb - cache)));
                        Draw.Str(g, lg, Draw.fTiny, sub, new RectangleF(bar.X, bar.Bottom + 6 * S, bar.Width, 16 * S), nowrap);
                    }
                    my += 50 * S;
                    my = Row(mc, my, L.T("Hard page reads"), l == null ? double.NaN : l.PagesIn / 1000, l == null || double.IsNaN(l.PagesIn) ? "—" : GN0(l.PagesIn) + " /s" + (l.PagesIn < Limits.PagesAmber ? " · " + L.T("not swapping") : ""), l != null && l.MemShort() ? 1 : 0);   /* amber as the Terminal: only when memory is also nearly full */
                    my = Row(mc, my, L.T("Committed"), l == null || double.IsNaN(l.CommitLimitMb) || l.CommitLimitMb <= 0 ? double.NaN : l.CommitMb / l.CommitLimitMb, l == null ? "—" : Gb1(l.CommitMb) + " " + L.T("of") + " " + Gb1(l.CommitLimitMb), 0);
                    var slow = f == null ? null : f.Sticks.FirstOrDefault(z => z.Rated > 0 && z.Mts > 0 && z.Mts + 100 < z.Rated); var any = f == null ? null : f.Sticks.FirstOrDefault(z => z.Mts > 0);
                    my = Row(mc, my, L.T("Speed"), slow != null ? (double)slow.Mts / slow.Rated : any != null ? 1 : double.NaN, slow != null ? string.Format(L.T("{0} of {1} MT/s"), slow.Mts.ToString("#,0", CultureInfo.CurrentCulture), slow.Rated.ToString("#,0", CultureInfo.CurrentCulture)) : any != null ? any.Mts.ToString("#,0", CultureInfo.CurrentCulture) + " MT/s" : "—", slow != null ? 1 : 0);
                    if (slots > 0)
                    {
                        float sw = (mc.Width - 32 * S - (scol - 1) * 6 * S) / scol;
                        for (int i = 0; i < slots; i++)
                        {
                            var st = i < nst ? f.Sticks[i] : null; var sr = new RectangleF(mc.X + 16 * S + (i % scol) * (sw + 6 * S), my + 4 * S + (i / scol) * 50 * S, sw, 44 * S);
                            if (st != null) Theme.Fill(g, sr, 8 * S, Theme.BlueSoft);
                            using (var p = new Pen(st != null ? Theme.BlueLine : Theme.Line)) using (var path = Theme.Round(sr, 8 * S)) g.DrawPath(p, path);
                            Draw.Str(g, st == null ? L.T("empty") : HwTools.Gb(st.Gb), st == null ? Draw.fSmall : Draw.fBodyB, st == null ? muted : ink, new RectangleF(sr.X + 8 * S, sr.Y + 5 * S, sr.Width - 12 * S, 18 * S), nowrap);
                            if (st != null) Draw.Str(g, string.Join(" · ", new[] { st.Slot, st.Maker, st.Part }.Where(z => z != "")), Draw.fTiny, muted, new RectangleF(sr.X + 8 * S, sr.Y + 24 * S, sr.Width - 12 * S, 16 * S), nowrap);
                        }
                        my += srow * 50 * S;
                    }
                    string mfoot = f == null || hs == null ? "" : string.Join(" · ", new[] { hs.Channels == 2 ? L.T("Dual channel") : hs.Channels == 1 ? L.T("Single channel") : hs.Channels > 2 ? hs.Channels + " " + L.T("channels") : "", f.MaxGb > 0 ? string.Format(L.T("up to {0} GB"), Math.Round(f.MaxGb)) : "", f.MemIntegrity == 1 ? L.T("memory integrity on") : "" }.Where(z => z != ""));
                    Draw.Str(g, mfoot, Draw.fTiny, muted, new RectangleF(mc.X + 16 * S, my + 6 * S, mc.Width - 32 * S, 16 * S), nowrap);
                }
                LiveSpot(hwCanvas, "cpu", pc); LiveSpot(hwCanvas, "ram", mc); y = Math.Max(pc.Bottom, mc.Bottom) + 12 * S;

                // ---- storage | board & power
                var dk = new RectangleF(x, y, cw, 0);
                {
                    var disks = hs == null ? new List<HwSpecs.Disk>() : hs.Disks; dk.Height = 44 * S + Math.Max(1, disks.Count) * 44 * S + 28 * S; Kit.Box(g, dk, 14 * S);
                    float dy = Head(dk, "disk", L.T("Storage"), "");
                    foreach (var d in disks.Take(6))
                    {
                        double[] v = null; if (l != null) foreach (var lt in d.Letters.Split(',')) { double[] xx; if (lt.Trim() != "" && l.Disks.TryGetValue(lt.Trim(), out xx)) { v = xx; break; } }
                        bool ok = d.Health == 0, unk = d.Health == 5;
                        Draw.Str(g, d.Name, Draw.fBodyB, ink, new RectangleF(dk.X + 16 * S, dy, dk.Width * 0.42f, 18 * S), nowrap);
                        Draw.Str(g, d.WinGb() + " GB · " + d.Bus + (d.Media != "" && d.Bus != "NVMe" ? " " + d.Media : "") + (d.Letters != "" ? " · " + d.Letters : ""), Draw.fTiny, muted, new RectangleF(dk.X + 16 * S, dy + 18 * S, dk.Width * 0.42f, 16 * S), nowrap);
                        float bx = dk.X + 16 * S + dk.Width * 0.44f, bw = dk.Width - 32 * S - dk.Width * 0.44f - 130 * S;
                        if (v != null && !double.IsNaN(v[0])) MsBar(g, bx, dy + 10 * S, bw, v[0] / 100, Theme.Blue);
                        string val = (v != null && !double.IsNaN(v[1]) ? v[1].ToString("0.#", CultureInfo.CurrentCulture) + " ms · " : "") + (ok ? L.T("healthy") : unk ? L.T("not reported") : d.Health == 1 ? L.T("warning") : L.T("unhealthy"));
                        var vs = g.MeasureString(val, Draw.fSmall); using (var vb = new SolidBrush(ok ? Theme.Ink : unk ? Theme.Muted : Theme.LvText(d.Health == 1 ? 1 : 2))) Draw.Str(g, val, Draw.fSmall, vb, dk.Right - 16 * S - Math.Min(vs.Width, 126 * S), dy + 4 * S);
                        dy += 44 * S;
                    }
                }
                LiveSpot(hwCanvas, "disks", dk);
                var bp = new RectangleF(wide ? x + cw + 12 * S : x, wide ? y : dk.Bottom + 12 * S, cw, 0);
                {
                    bool bat = f != null && !double.IsNaN(f.BatDesign) && f.BatDesign > 0 && !double.IsNaN(f.BatFull);
                    var cells = new List<string[]> {
                        new[] { L.T("Motherboard"), f == null || f.Board == "" ? "—" : f.Board, "" },
                        new[] { L.T("BIOS"), f == null || f.BiosVer == "" ? "—" : f.BiosVer, f == null ? "" : (f.BiosDate != "" ? f.BiosDate : "") + (f.Uefi == 1 ? " · UEFI" : f.Uefi == 0 ? " · " + L.T("legacy") : "") },
                        new[] { L.T("Secure Boot"), f == null ? "—" : f.SecureBoot == 1 ? L.T("on") : f.SecureBoot == 0 ? L.T("off") : L.T("not reported"), "" },
                        new[] { L.T("Power plan"), hs == null || hs.Power == "" ? "—" : hs.Power, "" },
                        new[] { L.T("Up since"), hs == null ? "—" : MsWhen(hs.Boot), hs == null ? "" : UpFor(DateTime.Now - hs.Boot) },
                        new[] { L.T("Battery"), f == null ? "—" : !bat ? (NoBattery() ? L.T("none") : "—") : Math.Round(100 * f.BatFull / f.BatDesign) + "% " + L.T("health"), f == null ? "" : !bat ? (NoBattery() ? L.T("desktop") : L.T("not reported")) : f.BatCycles > 0 ? string.Format(L.T("{0} cycles"), f.BatCycles) : "" },
                        new[] { L.T("Game Mode"), f == null ? "—" : f.GameMode == 1 ? L.T("on") : L.T("off"), "" },
                        new[] { L.T("GPU scheduling"), f == null ? "—" : f.Hags == 1 ? L.T("on") : f.Hags == 0 ? L.T("off") : L.T("not offered"), "" },
                        new[] { L.T("Resizable BAR"), gs == null || gs.Rebar < 0 ? "—" : gs.Rebar == 1 ? L.T("on") : L.T("off"), gs == null || gs.Rebar < 0 ? L.T("NVIDIA only") : "" } };
                    int bc = 3, brow = (cells.Count + bc - 1) / bc; bp.Height = Math.Max(dk.Height, 44 * S + brow * 54 * S + 6 * S); Kit.Box(g, bp, 14 * S);
                    float by = Head(bp, "board", L.T("Board & power"), ""); float bw = (bp.Width - 32 * S - (bc - 1) * 14 * S) / bc;
                    for (int i = 0; i < cells.Count; i++)
                    {
                        float cx = bp.X + 16 * S + (i % bc) * (bw + 14 * S), cy = by + (i / bc) * 54 * S;
                        Draw.Str(g, cells[i][0], Draw.fTiny, muted, new RectangleF(cx, cy, bw, 16 * S), nowrap);
                        Draw.Str(g, cells[i][1], Draw.fBodyB, ink, new RectangleF(cx, cy + 15 * S, bw, 20 * S), nowrap);
                        if (cells[i][2] != "") Draw.Str(g, cells[i][2], Draw.fTiny, muted, new RectangleF(cx, cy + 34 * S, bw, 16 * S), nowrap);
                    }
                    if (!wide) bp.Height = Math.Max(bp.Height, 0);
                }
                y = Math.Max(dk.Bottom, bp.Bottom) + 12 * S;

                // ---- screens & devices | hardware errors
                var sd = new RectangleF(x, y, cw, 0);
                {
                    var scr = f == null ? new List<HwLive.Screen>() : f.Screens; int n = Math.Max(1, scr.Count) + 2;
                    sd.Height = 44 * S + n * 44 * S + 4 * S; Kit.Box(g, sd, 14 * S);
                    float sy = Head(sd, "pc", L.T("Screens & devices"), "");
                    Action<string, string, string, string, int> Line = (name, small, mid, val, lv) =>
                    {
                        Draw.Str(g, name, Draw.fBodyB, ink, new RectangleF(sd.X + 16 * S, sy, sd.Width * 0.36f, 18 * S), nowrap);
                        if (small != "") Draw.Str(g, small, Draw.fTiny, muted, new RectangleF(sd.X + 16 * S, sy + 18 * S, sd.Width * 0.36f, 16 * S), nowrap);
                        Draw.Str(g, mid, Draw.fSmall, muted, new RectangleF(sd.X + 16 * S + sd.Width * 0.38f, sy + 4 * S, sd.Width * 0.32f, 18 * S), nowrap);
                        var vs = g.MeasureString(val, lv == 1 ? Draw.fBodyB : Draw.fSmall); using (var vb = new SolidBrush(lv == 1 ? Theme.LvText(1) : Theme.Ink)) Draw.Str(g, val, lv == 1 ? Draw.fBodyB : Draw.fSmall, vb, sd.Right - 16 * S - Math.Min(vs.Width, sd.Width * 0.28f), sy + 4 * S);
                        using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, sd.X + 16 * S, sy + 38 * S, sd.Right - 16 * S, sy + 38 * S);
                        sy += 44 * S;
                    };
                    if (scr.Count == 0) Line(L.T("Screens"), "", f == null ? L.T("Reading...") : L.T("not reported"), "", 3);
                    foreach (var s2 in scr.Take(4)) Line(s2.Name, string.Join(" · ", new[] { s2.Conn, s2.Year > 0 ? string.Format(L.T("made {0}"), s2.Year) : "" }.Where(z => z != "")), s2.W + " × " + s2.H, s2.MaxHz > s2.Hz + 5 ? string.Format(L.T("{0} of {1} Hz"), s2.Hz, s2.MaxHz) : s2.Hz + " Hz", s2.MaxHz > s2.Hz + 5 ? 1 : 0);
                    Line(L.T("Network"), hs == null ? "" : hs.Nic, hs == null ? "" : hs.NicKind == "Wi-Fi" ? L.T("Wi-Fi link") : hs.NicKind == "Cable" ? L.T("cable link") : hs.NicKind == "Mobile data" ? L.T("Mobile data") : hs.NicKind, hs == null || double.IsNaN(hs.NicMbps) ? "—" : (hs.NicMbps >= 1000 ? (hs.NicMbps / 1000).ToString("0.#", CultureInfo.CurrentCulture) + " Gb/s" : GN0(hs.NicMbps) + " Mb/s"), 0);
                    Line(L.T("USB"), f == null || f.Usb < 0 ? "" : string.Format(L.T("{0} devices"), f.Usb), "", "", 0);
                }
                var er = new RectangleF(wide ? x + cw + 12 * S : x, wide ? y : sd.Bottom + 12 * S, cw, 0);
                {
                    var rows = new[] { Tuple.Create(L.T("Errors the hardware reported (WHEA)"), f == null ? -2 : f.Whea, 2), Tuple.Create(L.T("Sudden power-offs"), f == null ? -2 : f.PowerOffs, 1), Tuple.Create(L.T("Blue screens"), f == null ? -2 : f.BlueScreens, f == null ? 3 : Limits.BlueScreens(f.BlueScreens)), Tuple.Create(L.T("Graphics driver resets"), f == null ? -2 : f.GpuResets, 1), Tuple.Create(L.T("Disk errors"), f == null ? -2 : f.DiskErrors, 2), Tuple.Create(L.T("Disk controller resets"), f == null ? -2 : f.DiskResets, 1) };
                    er.Height = Math.Max(sd.Height, 44 * S + rows.Length * 28 * S + 30 * S); Kit.Box(g, er, 14 * S);
                    float ey = Head(er, "warn", L.T("Hardware errors · 30 days"), "");
                    foreach (var r in rows)
                    {
                        Draw.Str(g, r.Item1, Draw.fSmall, ink, new RectangleF(er.X + 16 * S, ey, er.Width - 120 * S, 18 * S), nowrap);
                        string v = r.Item2 == -2 ? "…" : r.Item2 < 0 ? L.T("couldn't read") : r.Item2.ToString(CultureInfo.CurrentCulture); int lv = r.Item2 > 0 ? r.Item3 : r.Item2 == 0 ? 0 : 3;
                        var vs = g.MeasureString(v, Draw.fBodyB); using (var vb = new SolidBrush(Theme.LvText(lv))) Draw.Str(g, v, Draw.fBodyB, vb, er.Right - 16 * S - vs.Width, ey - 1 * S);
                        using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, er.X + 16 * S, ey + 23 * S, er.Right - 16 * S, ey + 23 * S);
                        ey += 28 * S;
                    }
                    MsLink(g, hwCanvas, L.T("All in History") + " ›", er.X + 16 * S, ey + 4 * S, delegate { MsGo("changes"); });
                }
                y = Math.Max(sd.Bottom, er.Bottom) + 12 * S;

                // ---- what isn't read
                string nrt = L.T("Needs admin, so not shown: CPU and case fans · CPU core temperature and voltage · CPU power in watts · memory timings · disk wear and temperature."); float nrh = Draw.Measure(nrt, Draw.fSmall, (int)(w - 56 * S)).Height;
                var nr = new RectangleF(x, y, w, Math.Max(40 * S, nrh + 22 * S)); Kit.Box(g, nr, 12 * S); Glyphs.Draw(g, "lock", new RectangleF(nr.X + 16 * S, nr.Y + 12 * S, 16 * S, 16 * S), Theme.Muted);
                Draw.Str(g, nrt, Draw.fSmall, muted, new RectangleF(nr.X + 40 * S, nr.Y + 11 * S, nr.Width - 56 * S, nrh + 4));
                y = nr.Bottom + 20 * S;
            }
            Need(hwCanvas, y);
        }
        // ================================================================== Gamer: is it the graphics card?
        // one answer, what was checked (graphics memory, busy, heat, the processor), and who else is on the card - from the
        // shared reader; the network side stays in the Gamer page's own spike list
        float PaintGamerGpu(Graphics g, float x, float y, float w)
        {
            var s = GpuNow.Last; if (s == null || !s.Real) return y;
            var playing = GamePing.Me.Playing; var game = playing == null ? null : Games.All.FirstOrDefault(z => z.Id == playing);
            string exe = game != null && game.Exes.Length > 0 ? game.Exes[0] : null;
            int lv; string ans = GpuNow.Blame(s, exe, out lv); var l = HwLive.Last;
            var others = s.Apps.Where(a => exe == null || a.Name.IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0).Take(3).ToList();
            var checks = new List<Tuple<string, double, string, int>> {
                Tuple.Create(L.T("Graphics memory"), s.RoomMb() > 0 ? s.HeldMb() / s.RoomMb() : double.NaN, s.Integrated ? GpuNow.Gb(s.SharedUsedMb) : GpuNow.Gb(s.DedUsedMb) + " " + L.T("of") + " " + GpuNow.Gb(s.DedTotalMb), s.Short() ? 1 : 0),
                Tuple.Create(L.T("GPU busy"), s.Busy / 100, double.IsNaN(s.Busy) ? L.T("not read") : GN0(s.Busy) + "%", double.IsNaN(s.Busy) ? 3 : s.Busy >= 97 ? 1 : 0),
                Tuple.Create(L.T("Temperature"), s.TempC / 100, double.IsNaN(s.TempC) ? L.T("not read") : GN0(s.TempC) + "°C" + (s.Hot() ? "" : " · " + L.T("not slowing")), double.IsNaN(s.TempC) ? 3 : s.Hot() ? 1 : 0) };   /* not read is grey, never green */
            if (l != null && !double.IsNaN(l.Busy)) checks.Add(Tuple.Create(L.T("Processor"), l.Busy / 100, GN0(l.Busy) + "%", l.Busy >= 95 ? 1 : 0));
            bool wide = w >= 860 * S; float lw = wide ? (w - 12 * S) * 0.58f : w, rx = wide ? x + lw + 12 * S : x, rw = wide ? w - lw - 12 * S : w;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var c = new RectangleF(x, y, lw, 70 * S + checks.Count * 28 * S); Kit.Box(g, c, 14 * S);
                var tile = new RectangleF(c.X + 16 * S, c.Y + 14 * S, 32 * S, 32 * S); Theme.Fill(g, tile, 9 * S, Theme.LvSoft(lv)); Glyphs.Draw(g, "gpu", new RectangleF(tile.X + 7 * S, tile.Y + 7 * S, 18 * S, 18 * S), Theme.LvText(lv));
                Draw.Str(g, L.T("Is it the graphics card?") + (game != null ? " · " + game.Name : ""), Draw.fSmall, muted, new RectangleF(tile.Right + 12 * S, c.Y + 12 * S, c.Width - 80 * S, 18 * S), nowrap);
                using (var ab = new SolidBrush(lv == 1 ? Theme.LvText(1) : Theme.Ink)) Draw.Str(g, ans, Draw.fBodyB, ab, new RectangleF(tile.Right + 12 * S, c.Y + 30 * S, c.Width - 80 * S, 20 * S), nowrap);
                float cy = c.Y + 62 * S;
                foreach (var ck in checks)
                {
                    Theme.Fill(g, new RectangleF(c.X + 16 * S, cy + 5 * S, 8 * S, 8 * S), 4 * S, Theme.Lv(ck.Item4));
                    Draw.Str(g, ck.Item1, Draw.fSmall, ink, new RectangleF(c.X + 32 * S, cy, 130 * S, 18 * S), nowrap);
                    if (!double.IsNaN(ck.Item2)) MsBar(g, c.X + 168 * S, cy + 6 * S, c.Width - 168 * S - 170 * S, ck.Item2, ck.Item4 == 1 ? Theme.Amber : Theme.Blue);
                    using (var vb = new SolidBrush(ck.Item4 == 1 ? Theme.LvText(1) : Theme.Ink)) Draw.Str(g, ck.Item3, Draw.fSmall, vb, new RectangleF(c.Right - 156 * S, cy, 140 * S, 18 * S), nowrap);
                    cy += 28 * S;
                }
                var oc = new RectangleF(rx, wide ? y : c.Bottom + 12 * S, rw, wide ? c.Height : 56 * S + Math.Max(1, others.Count) * 30 * S + 30 * S); Kit.Box(g, oc, 14 * S);
                MsLabel(g, "gpu", L.T("Also on the graphics card"), oc.X + 16 * S, oc.Y + 14 * S); float oy = oc.Y + 44 * S;
                if (others.Count == 0) Draw.Str(g, L.T("Nothing else holds much of it"), Draw.fSmall, muted, oc.X + 16 * S, oy);
                foreach (var a in others)
                {
                    bool big = !s.Integrated && s.DedTotalMb > 0 && a.DedMb / s.DedTotalMb >= 0.25;
                    Draw.Str(g, a.Name, Draw.fBodyB, ink, new RectangleF(oc.X + 16 * S, oy, oc.Width * 0.55f, 18 * S), nowrap);
                    string v = GpuNow.Gb(a.DedMb) + (a.Busy >= 1 ? " · " + GN0(a.Busy) + "%" : ""); var vs = g.MeasureString(v, Draw.fSmall);
                    using (var vb = new SolidBrush(big ? Theme.LvText(1) : Theme.Ink)) Draw.Str(g, v, Draw.fSmall, vb, oc.Right - 16 * S - vs.Width, oy + 1 * S);
                    if (!s.Integrated && s.DedTotalMb > 0) MsBar(g, oc.X + 16 * S, oy + 20 * S, oc.Width - 32 * S, a.DedMb / s.DedTotalMb, big ? Theme.Amber : Theme.Blue);
                    oy += 30 * S;
                }
                Draw.Str(g, L.T("Frame rate isn't measured - it needs admin rights."), Draw.fTiny, muted, new RectangleF(oc.X + 16 * S, oc.Bottom - 22 * S, oc.Width - 32 * S, 16 * S), nowrap);
                return Math.Max(c.Bottom, oc.Bottom) + 16 * S;
            }
        }
        static string UpFor(TimeSpan t) { return t.TotalDays >= 1 ? string.Format(L.T("up {0} d {1} h"), (int)t.TotalDays, t.Hours) : string.Format(L.T("up {0} h {1} min"), (int)t.TotalHours, t.Minutes); }
        string HwReportText()
        {
            var hs = hwSpecs;   /* the click runs on the UI thread - the kept copy, never WMI */
            var rows = HwLive.Rows("", hs, HwLive.FactsNow, HwLive.Last, GpuNow.Last).Concat(GpuNow.Rows(GpuNow.Last).Select((r, i) => i == 0 ? new[] { "-1", "GRAPHICS CARD", "", "", "" } : r));
            var sb = new System.Text.StringBuilder(); sb.AppendLine("AdeeboMeter - Hardware - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            foreach (var r in rows) sb.AppendLine(r[0] == "-1" ? "\r\n" + r[1] : "  " + r[1].Trim() + ": " + r[2]);
            return sb.ToString();
        }
    }
}
