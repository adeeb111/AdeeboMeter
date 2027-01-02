// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 25 Dec (Adeeb: "the first tab called Summary ... inside clicking takes to other tabs, so people get a plain view of the whole
    // section and the main home page is summary of summary", "consistency among all the sections"): the sections with several
    // pages open on a Summary. All of them are one page with one layout: the gauge and one sentence, four cards, then lines that open the
    // tab behind them. The full pages stay as they are. Home shows each section's own sentence (HeadOf), so the two always agree.
    // A statement is only made from something measured or kept; anything else says it isn't known. Nothing is checked for it.
    sealed partial class FullView
    {
        internal sealed class SayRow { public string Icon = "", Head = "", Line = "", Num = "", Btn = ""; public int Lv = 3; public Action Go, Row; }   /* Row: what the line itself opens when it also has a button */
        // a card: its name, the word, a line under it, the figure, how full its bar is (NaN: no bar), its level, what it opens
        sealed class SayCard { public string Icon = "", Name = "", Word = "", Line = "", Num = "", Group = ""; public double Bar = double.NaN; public int Lv = 3; public Action Go; public string Key { get { return Word + "|" + Line + "|" + Num + "|" + Lv; } } }
        static readonly string[] SumPages = { "sumnet", "sumpc", "sumapps", "sumsec", "sumtime", "sumgamer", "sumstream", "sumtrade", "sumai" };
        internal static bool IsSum(string page) { return Array.IndexOf(SumPages, page) >= 0; }
        internal static string FirstPage(string sec) { return Secs.First(z => z[0] == sec)[2]; }
        Panel sumPage; DB sumCanvas; string sumKey = "", sumCardKey = ""; int sumVer = -1;
        Panel BuildSumPage()
        {
            sumPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            sumCanvas = new DB { Name = "sumCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            sumCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, sumCanvas, () => PaintSum(e.Graphics)); }; Wire(sumCanvas); sumPage.Controls.Add(sumCanvas); return sumPage;
        }
        // what each needs when it opens: the kept answers its own pages show, nothing more
        string sumShown = "";
        void SumShow()
        {
            if (sumPage == null) return; bool on = IsSum(tab); sumPage.Visible = on; if (!on) { sumShown = ""; return; }
            if (sumShown != tab) { sumShown = tab; sumCanvas.AutoScrollPosition = Point.Empty; }
            if (tab == "sumpc") CareShown(); else if (tab == "sumsec") { MsLocks(); KeptShow("secview"); MsReadSoon(true); } else if (tab == "sumnet") KeptShow("mynet"); else if (tab == "sumapps") { AppsSumSoon(); if (appsSum == null) AppsOpen(false); }
            else if (tab == "sumtrade") MarketsFetch("follow"); else if (tab == "sumgamer" || tab == "sumstream") GpuNow.Touch();
            sumCanvas.Invalidate();
        }
        void GoTab(string page) { tab = page; ShowTab(); SyncNav(); }
        void PaintSum(Graphics g)
        {
            g.TranslateTransform(0, sumCanvas.AutoScrollPosition.Y); Begin(sumCanvas); float x = 24 * S, y = 18 * S, w = sumCanvas.ClientSize.Width - 48 * S; string page = tab; if (!IsSum(page)) return;
            var h = HeadOf(page); var cards = CardsOf(page); var rows = RowsOf(page); sumKey = SumKeyOf(h, rows); sumCardKey = string.Join("/", cards.Select(c => c.Key));
            y = PaintSay(g, sumCanvas, x, y, w, h.Lv, h.Head, h.Line, h.Btn, h.Go);
            float cy = y, ch; PaintSayCards(g, sumCanvas, x, cy, w, cards, out ch); if (!L.IsRtl) LiveSpot(sumCanvas, "sum.cards", new RectangleF(x, cy, w, ch), sumCanvas.BackColor, gg => { float z; PaintSayCards(gg, sumCanvas, x, cy, w, CardsOf(page), out z); });
            y = PaintSayRows(g, sumCanvas, x, y + ch + 14 * S, w, rows, 62 * S); Need(sumCanvas, y);
        }
        static string SumKeyOf(SayRow h, List<SayRow> rows) { return h.Lv + "|" + h.Head + "|" + h.Line + "|" + h.Btn + "\n" + string.Join("\n", rows.Select(r => r.Lv + "|" + r.Head + "|" + r.Line + "|" + r.Num + "|" + r.Btn)); }
        SayRow HeadOf(string page) { return page == "sumnet" ? HeadNet() : page == "sumpc" ? HeadPc() : page == "sumapps" ? HeadApps() : page == "sumsec" ? HeadSec() : page == "sumgamer" ? HeadGamer() : page == "sumstream" ? HeadWatch() : page == "sumtrade" ? HeadTrade() : page == "sumai" ? HeadAi() : HeadTime(); }
        List<SayCard> CardsOf(string page) { return page == "sumnet" ? CardsNet() : page == "sumpc" ? CardsPc() : page == "sumapps" ? CardsApps() : page == "sumsec" ? CardsSec() : page == "sumgamer" ? CardsGamer() : page == "sumstream" ? CardsWatch() : page == "sumtrade" ? CardsTrade() : page == "sumai" ? CardsAi() : CardsTime(); }
        List<SayRow> RowsOf(string page) { return page == "sumnet" ? RowsNet() : page == "sumpc" ? RowsPc() : page == "sumapps" ? RowsApps() : page == "sumsec" ? RowsSec() : page == "sumgamer" ? RowsGamer() : page == "sumstream" ? RowsWatch() : page == "sumtrade" ? RowsTrade() : page == "sumai" ? RowsAi() : RowsTime(); }

        // the plate: the gauge, the answer, one line under it, one button. Returns the y under it
        // Reads() is for a page that isn't mirrored; on one that is, Txt turns the text itself - with both, Arabic sat at the button's end (26 Dec)
        StringFormat SayFmt(Graphics g, string t) { return g == mirG ? new StringFormat() : Reads(t); }
        float PaintSay(Graphics g, DB c, float x, float y, float w, int lv, string head, string line, string btn, Action go)
        {
            float gw = w > 720 * S ? 150 * S : 0, bw = btn == "" ? 0 : g.MeasureString(btn, Draw.fBtn).Width + 36 * S, ix = x + 24 * S + gw, iw = Math.Max(120 * S, w - gw - 48 * S - (bw > 0 ? bw + 16 * S : 0));
            var hf = Draw.Measure(head, Draw.fHero, 0).Width <= iw ? Draw.fHero : Draw.fBig; float hh = Draw.Measure(head, hf, (int)iw).Height, lh = line == "" ? 0 : Draw.Measure(line, Draw.fBody, (int)iw).Height + 4 * S;
            var r = new RectangleF(x, y, w, Math.Max(116 * S, hh + lh + 40 * S));
            if (!Kit.Off(g, r))
            {
                Theme.Fill(g, r, 20 * S, OvPlate); if (Theme.HighContrast) Theme.Stroke(g, r, 20 * S, Theme.Line, 1);
                if (gw > 0) { var gr = new RectangleF(x + 22 * S, y + (r.Height - gw * 0.55f) / 2, gw - 26 * S, gw * 0.55f); if (g == mirG) { var sr = MirScreen(g, gr); Unflipped(g, () => Theme.Gauge(g, sr, lv, OvInk)); } else Theme.Gauge(g, gr, lv, OvInk); }   /* the needle never flips */
                float ty = y + (r.Height - hh - lh) / 2;
                using (var b = new SolidBrush(OvInk)) using (var f = SayFmt(g, head)) Txt(g, head, hf, b, new RectangleF(ix, ty, iw + 4 * S, hh + 4), f);
                if (line != "") using (var b = new SolidBrush(OvSoftInk)) using (var f = SayFmt(g, line)) Txt(g, line, Draw.fBody, b, new RectangleF(ix + 2 * S, ty + hh + 4 * S, iw, lh + 4), f);
            }
            if (bw > 0)
            {
                var br = new RectangleF(r.Right - 22 * S - bw, y + (r.Height - 38 * S) / 2, bw, 38 * S); ActNamed(c, br, go, btn);
                if (!Kit.Off(g, br)) { Theme.Fill(g, br, 19 * S, OvInk); using (var b = new SolidBrush(OvPlate)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Txt(g, btn, Draw.fBtn, b, br, cf); }
            }
            return r.Bottom + 14 * S;
        }
        // a card of statements: an icon in the state's colour, the statement, what it means, the figure, and a button or a tick
        float PaintSayRows(Graphics g, DB c, float x, float y, float w, List<SayRow> rows, float rh)
        {
            if (rows.Count == 0) return y; var card = new RectangleF(x, y, w, rows.Count * rh + 12 * S); Kit.Box(g, card, 18 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted)) using (var one = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                for (int i = 0; i < rows.Count; i++)
                {
                    var q = rows[i]; var r = new RectangleF(x + 8 * S, y + 6 * S + i * rh, w - 16 * S, rh); float right = r.Right - 12 * S; bool known = q.Lv >= 0 && q.Lv <= 2;
                    if (q.Btn != "")
                    {
                        if (q.Row != null) ActNamed(c, r, q.Row, q.Head);
                        float bw = g.MeasureString(q.Btn, Draw.fBtn).Width + 28 * S; var br = new RectangleF(right - bw, r.Y + (rh - 34 * S) / 2, bw, 34 * S); right = br.X - 14 * S; ActNamed(c, br, q.Go, q.Btn + ": " + q.Head);
                        if (!Kit.Off(g, br)) using (var bb = new SolidBrush(Kit.Btn(g, br, q.Lv == 2))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Txt(g, q.Btn, Draw.fBtn, bb, br, cf);
                    }
                    else if (q.Go != null) { float ax = right - 8 * S, ay = r.Y + rh / 2; ActNamed(c, r, q.Go, q.Head + (q.Line != "" ? ". " + q.Line : "")); if (!Kit.Off(g, r)) using (var p = new Pen(Theme.Muted, 1.8f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }) g.DrawLines(p, new[] { new PointF(ax - 3 * S, ay - 5 * S), new PointF(ax + 2.5f * S, ay), new PointF(ax - 3 * S, ay + 5 * S) }); right -= 26 * S; if (q.Lv == 0) { if (!Kit.Off(g, r)) Ico(g, "check", new RectangleF(right - 18 * S, r.Y + (rh - 18 * S) / 2, 18 * S, 18 * S), Theme.LvText(0)); right -= 30 * S; } }   /* the line opens the tab behind it */
                    else if (q.Lv == 0) { Ico(g, "check", new RectangleF(right - 18 * S, r.Y + (rh - 18 * S) / 2, 18 * S, 18 * S), Theme.LvText(0)); right -= 32 * S; }
                    if (Kit.Off(g, r)) continue;
                    if (q.Num != "") { float nw = g.MeasureString(q.Num, Draw.fBody).Width; Txt(g, q.Num, Draw.fBody, mut, right - nw, r.Y + (rh - Draw.fBody.GetHeight(g)) / 2); right -= nw + 14 * S; }
                    var ir = new RectangleF(r.X + 10 * S, r.Y + (rh - 38 * S) / 2, 38 * S, 38 * S); Color ic = known ? Theme.LvText(q.Lv) : Theme.Muted;
                    Theme.Fill(g, ir, 11 * S, q.Lv == 1 || q.Lv == 2 ? Theme.LvSoft(q.Lv) : Theme.Soft); SayIcon(g, q.Icon, new RectangleF(ir.X + 9 * S, ir.Y + 9 * S, 20 * S, 20 * S), ic);
                    float tx = ir.Right + 14 * S, tw = Math.Max(30 * S, right - tx), h1 = Draw.fBodyB.GetHeight(g), h2 = q.Line == "" ? 0 : Draw.fSmall.GetHeight(g) + 3 * S, ty = r.Y + (rh - h1 - h2) / 2;
                    Txt(g, q.Head, Draw.fBodyB, ink, new RectangleF(tx, ty, tw, h1 + 2), one); if (q.Line != "") Txt(g, q.Line, Draw.fSmall, sub, new RectangleF(tx, ty + h1 + 3 * S, tw, h2 + 2), one);
                }
            return card.Bottom + 14 * S;
        }
        void SayIcon(Graphics g, string icon, RectangleF r, Color c) { if (Glyphs.Has(icon)) Gly(g, icon, r, c); else Ico(g, icon, r, c); }
        // four cards in one row, two and two when it's narrow
        void PaintSayCards(Graphics g, DB c, float x, float y, float w, List<SayCard> l, out float h)
        {
            h = 0; if (l.Count == 0) return;
            if (l[0].Group != "")   /* two rows with a name each: Your internet, Your PC */
            {
                foreach (var grp in l.GroupBy(z => z.Group)) { if (h > 0) h += 14 * S; var cr = new RectangleF(x + 4 * S, y + h, w - 8 * S, 22 * S); if (!Kit.Off(g, cr)) using (var sub = new SolidBrush(Theme.Sub)) Txt(g, L.T(grp.Key), Draw.fBodyB, sub, cr.X, cr.Y); h += 26 * S; float gh; PaintSayCards(g, c, x, y + h, w, grp.Select(z => new SayCard { Icon = z.Icon, Name = z.Name, Word = z.Word, Line = z.Line, Num = z.Num, Bar = z.Bar, Lv = z.Lv, Go = z.Go }).ToList(), out gh); h += gh; }
                return;
            }
             int cols = w > 700 * S || l.Count == 3 && w > 560 * S ? l.Count : Math.Min(2, l.Count), lines = (l.Count + cols - 1) / cols; float gap = 12 * S, ch = 132 * S, cw = (w - (cols - 1) * gap) / cols; h = lines * ch + (lines - 1) * gap;
            using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted)) using (var one = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) using (var two = new StringFormat { FormatFlags = StringFormatFlags.LineLimit, Trimming = StringTrimming.EllipsisWord })   /* the line under the word may take two: at four in a row it was cut in the middle of a word */
                for (int i = 0; i < l.Count; i++)
                {
                    var q = l[i]; var r = new RectangleF(x + (i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch); bool warn = q.Lv == 1 || q.Lv == 2;
                    if (q.Go != null) ActNamed(c, r, q.Go, q.Name + ": " + q.Word); if (Kit.Off(g, r)) continue;
                    Kit.Box(g, r, 18 * S); SayIcon(g, q.Icon, new RectangleF(r.X + 16 * S, r.Y + 15 * S, 18 * S, 18 * S), Theme.BlueText);
                    float nw = q.Num == "" ? 0 : g.MeasureString(q.Num, Draw.fBody).Width; if (nw > 0) Txt(g, q.Num, Draw.fBody, mut, r.Right - 16 * S - nw, r.Y + 14 * S);
                    Txt(g, q.Name, Draw.fBodyB, sub, new RectangleF(r.X + 40 * S, r.Y + 14 * S, r.Width - 60 * S - nw, 20 * S), one);
                    using (var wb = new SolidBrush(warn ? Theme.LvText(q.Lv) : q.Lv == 3 ? Theme.Muted : Theme.Ink)) Txt(g, q.Word, Draw.fTitle, wb, new RectangleF(r.X + 15 * S, r.Y + 41 * S, r.Width - 28 * S, Draw.fTitle.GetHeight(g) + 2), one);
                    if (q.Line != "") Txt(g, q.Line, Draw.fSmall, sub, new RectangleF(r.X + 16 * S, r.Y + 68 * S, r.Width - 28 * S, Draw.fSmall.GetHeight(g) * 2 + 3), two);
                    if (double.IsNaN(q.Bar)) continue; var tr = new RectangleF(r.X + 16 * S, r.Bottom - 17 * S, r.Width - 32 * S, 6 * S); Theme.Fill(g, tr, 3 * S, Theme.Track);
                    if (q.Bar > 0) Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(6 * S, tr.Width * (float)Math.Min(1, q.Bar)), tr.Height), 3 * S, warn ? Theme.Lv(q.Lv) : Theme.Ink);
                }
        }
        // Home: one line per section, each the sentence its Summary opens with
        internal static readonly string[][] SumOnHome = { new[] { "sumnet", "world", "check" }, new[] { "sumpc", "cpu", "pc" }, new[] { "sumapps", "app", "myapps" }, new[] { "sumsec", "shield", "sec" }, new[] { "sumtime", "time", "time" } };
        List<SayRow> HomeSums() { return SumOnHome.Where(z => !Cfg.Off(z[2])).Select(z => { var h = z[0] == "sumpc" ? HeadPc(true) : HeadOf(z[0]); if (z[0] == "sumtime" && snap.Level >= 1 && MajorSay() == null) h.Line = ""; string pg = z[0]; return new SayRow { Icon = z[1], Lv = h.Lv, Head = h.Head, Line = h.Line == "" ? L.T(NavName(z[2])) : L.T(NavName(z[2])) + "  \u00b7  " + h.Line, Go = delegate { GoTab(pg); } }; }).ToList(); }
        string htSum = "";
        float PaintHomeSums(Graphics g, float x, float y, float w)
        {
            var rows = HomeSums(); htSum = SumKeyOf(new SayRow(), rows); float rh = 54 * S, h = rows.Count * rh + 12 * S;
            MirPaint(g, overviewCanvas, () => PaintSayRows(g, overviewCanvas, L.IsRtl ? overviewCanvas.ClientSize.Width - x - w : x, y, w, rows, rh)); HomeVeil(g, x, y, w, rows.Count, rh);
            if (!L.IsRtl) LiveSpot(overviewCanvas, "ov.sums", new RectangleF(x, y, w, h), overviewCanvas.BackColor, gg => { PaintSayRows(gg, overviewCanvas, x, y, w, HomeSums(), rh); HomeVeil(gg, x, y, w, rows.Count, rh); });
            return y + h + 14 * S;
        }
        void HomeSumsTick() { AppsSumSoon(); string k = SumKeyOf(new SayRow(), HomeSums()); if (k == htSum) return; htSum = k; if (!homeWrong && !RedrawSpots(overviewCanvas, "ov.sums")) overviewCanvas.Invalidate(); }
        // once a second, only the Summary that is open, and only when what it says changed
        void SumTick()
        {
            if (!IsSum(tab) || sumCanvas == null) return; int v = ToolMemory.Version; if (v != sumVer) { sumVer = v; if (tab == "sumapps") AppsSumSoon(); if (tab == "sumsec") { MsLocks(); KeptShow("secview"); } if (tab == "sumnet") KeptShow("mynet"); if (tab == "sumpc") CareShown(); }
            if (tab == "sumgamer" || tab == "sumstream") GpuNow.Touch();   /* the graphics card is read while the page is open, as on its own page */
            string k = SumKeyOf(HeadOf(tab), RowsOf(tab)), ck = string.Join("/", CardsOf(tab).Select(c => c.Key));
            if (k != sumKey) { sumKey = k; sumCardKey = ck; sumCanvas.Invalidate(); } else if (ck != sumCardKey) { sumCardKey = ck; if (!RedrawSpots(sumCanvas, "sum.cards")) sumCanvas.Invalidate(); }
        }
        static string Count1(int n, string one, string many) { return n == 1 ? L.T(one) : string.Format(CultureInfo.CurrentCulture, L.T(many), n); }

        // ---------- My PC
        internal static string CarePlain(int[] cnt, int all, bool busy)
        {
            return busy ? L.T("Checking your PC...") : cnt[2] > 0 ? Count1(cnt[2], "One thing on your PC needs fixing.", "{0} things on your PC need fixing.") : cnt[3] == all ? L.T("Your PC hasn't been checked yet.")
                : cnt[3] > 0 ? L.T("Fine so far") + (cnt[1] > 0 ? " · " + string.Format(L.T("{0} worth a look"), cnt[1]) : "") + " · " + string.Format(L.T("{0} not checked"), cnt[3])   /* 26 Dec: "fine" stood for areas nobody had looked at */
                : cnt[1] > 0 ? Count1(cnt[1], "Your PC is fine. One thing is worth a look.", "Your PC is fine. {0} things are worth a look.") : cnt[0] == 0 && cnt[4] > 0 ? L.T("Checked") /* only information came back: nothing was judged */ : L.T("Your PC is fine.");
        }
        // PC Care's areas from its kept answers, worked out again only when an answer changed (or the minute, for free space)
        List<SectionSay.Tile> sumTiles; string sumTilesKey = "";
        List<SectionSay.Tile> SumTiles()
        {
            Dictionary<string, List<string[]>> res; lock (careRes) res = new Dictionary<string, List<string[]>>(careRes);
            string k = ToolMemory.Version + "|" + res.Count + "|" + careAt.Ticks + "|" + careBusy + "|" + DateTime.Now.ToString("HHmm", CultureInfo.InvariantCulture); if (sumTiles == null || k != sumTilesKey) { sumTiles = CareTiles(res); sumTilesKey = k; } return sumTiles;
        }
        void CareGo(string area) { careArea = area; GoTab("care"); careCanvas.Invalidate(); }
        static double UpDays() { try { return Native.GetTickCount64() / 86400000.0; } catch (EntryPointNotFoundException) { return 0; } }
        // what the PC struggles with this minute, by the same judgement as Home's headline - the kept checks know nothing of it; null: nothing
        internal static SayRow PcNow(Snap s)
        {
            int lv = s.Path.Length > 0 ? s.Path[0] : 3; var pf = s.Sit == null ? null : s.Sit.Worst(Situation.Part.Pc); if (lv != 1 && lv != 2 || pf == null || pf.K == Situation.Kind.Space) return null;
            bool mem, held, disk; PcReading(lv, pf, s, out mem, out held, out disk); string top = s.TopMem.Count > 0 ? s.TopMem[0].Name : "", busy = s.Busiest != null && s.Busiest.Named ? s.Busiest.Name : "";
            if (mem) return new SayRow { Lv = lv, Head = L.T(s.Mem >= 90 ? "Your PC's memory is nearly full." : "Your PC's memory is getting full."), Line = top != "" ? L.F("{0} holds the most.", top) : L.T("Close what you don't need.") };
            if (disk) return new SayRow { Lv = lv, Head = L.T("Your drive is slow right now."), Line = L.T("Programs are waiting for it.") };
            /* 1 Jan 2027: each cause has its own sentence - a held processor or a full graphics card was told as "busy", with an innocent program named */
            if (pf.K == Situation.Kind.Held) return new SayRow { Lv = lv, Head = L.T("Your processor is held back."), Line = L.F("It runs at {0}% of its speed.", double.IsNaN(pf.Pct) ? "?" : pf.Pct.ToString("0", CultureInfo.CurrentCulture)) };
            if (pf.K == Situation.Kind.Driver) return new SayRow { Lv = lv, Head = L.T("A driver is keeping your processor busy."), Line = L.T("It can cause stutter and crackling sound.") };
            if (pf.K == Situation.Kind.Graphics) return new SayRow { Lv = lv, Head = L.T("Your graphics card's memory is full."), Line = L.T("Games, video and windows may stutter.") };
            return new SayRow { Lv = lv, Head = L.T("Your PC is busy right now."), Line = busy != "" ? L.F("{0} is working the most.", busy) : L.T("Close what you don't need.") };
        }
        // home: the headline over it already names what the PC struggles with now, so its row says what the kept checks found - unless they found nothing
        SayRow HeadPc(bool home = false)
        {
            var ts = SumTiles(); var cnt = SectionSay.Count(ts); bool busy = careBusy;
            var now = PcNow(snap); if (now != null && !busy && !(cnt[2] > 0 && now.Lv < 2) && !(home && cnt[1] + cnt[2] > 0)) { now.Btn = L.T("Show me"); now.Go = delegate { GoTab("procs"); }; return now; }
            int lv = busy || cnt[3] == ts.Count || cnt[0] + cnt[1] + cnt[2] == 0 ? 3 : cnt[2] > 0 ? 2 : cnt[1] > 0 ? 1 : 0;
            var h = new SayRow { Lv = lv, Head = CarePlain(cnt, ts.Count, busy) }; if (busy) return h;
            if (cnt[3] == ts.Count) { h.Btn = L.T("Check my PC"); h.Go = delegate { GoTab("care"); CareCheck(); }; return h; }
            var worst = ts.FirstOrDefault(t => t.Known && !t.Failed && !t.Info && t.Lv == lv && lv > 0);
            if (worst != null) { h.Line = L.T(worst.Title) + ": " + CareLine(worst); string id = worst.Id; h.Btn = L.T("Show me"); h.Go = delegate { CareGo(id); }; }
            else if (cnt[3] == 0 && UpDays() >= 14) { h.Lv = 1; h.Head = L.T("Your PC is fine. A restart would do it good."); h.Line = string.Format(CultureInfo.CurrentCulture, L.T("It last restarted {0} days ago."), PcMore.DaysAgo(DateTime.Now.AddDays(-UpDays()), DateTime.Now)); }   /* the same 14 days as Home's headline */
            else { var at = ts.Where(t => t.Known).Select(t => t.At).DefaultIfEmpty(DateTime.MinValue).Max(); if (at > DateTime.MinValue) h.Line = L.F("Last checked {0}.", Checkups.Ago(at)); }
            return h;
        }
        static string CareLine(SectionSay.Tile t) { string st, ln; int lv; CareTileSays(t, 0, out st, out ln, out lv); return ln; }
        List<SayCard> CardsPc()
        {
            var s = snap; int lv = s.Path.Length > 0 ? s.Path[0] : 3; var pf = s.Sit == null ? null : s.Sit.Worst(Situation.Part.Pc); bool mem, held, disk; PcReading(lv, pf, s, out mem, out held, out disk);
            bool bad = (lv == 1 || lv == 2) && pf != null, cpuBad = bad && !mem && !disk && pf.K != Situation.Kind.Space && pf.K != Situation.Kind.Graphics; var l = new List<SayCard>();
            string busy = s.Busiest != null && s.Busiest.Named ? s.Busiest.Name : "", top = s.TopMem.Count > 0 ? s.TopMem[0].Name : ""; bool nc = double.IsNaN(s.Cpu), nm = double.IsNaN(s.Mem);
            l.Add(new SayCard { Icon = "cpu", Name = L.T("Processor"), Word = L.T(nc ? "Not measured yet" : s.Cpu > 88 ? "Very busy" : s.Cpu >= 70 ? "Busy" : cpuBad ? (held ? "A bit slow" : "Busy") : "Plenty of room"), Line = !nc && s.Cpu >= 40 && busy != "" ? L.F("{0} is working the most.", busy) : nc || s.Cpu >= 40 || cpuBad ? "" : L.T("It's barely working."), Num = Draw.Fmt(s.Cpu, "0", "%"), Bar = s.Cpu / 100, Lv = nc ? 3 : cpuBad ? lv : 0, Go = delegate { GoTab("procs"); } });
            l.Add(new SayCard { Icon = "chart", Name = L.T("Memory"), Word = L.T(nm ? "Not measured yet" : s.Mem >= 90 ? "Nearly full" : s.Mem >= 80 ? "Getting full" : s.Mem >= 70 ? "Fine for now" : "Plenty free"), Line = top != "" ? L.F("{0} holds the most.", top) : "", Num = Draw.Fmt(s.Mem, "0", "%"), Bar = s.Mem / 100, Lv = nm ? 3 : bad && mem ? lv : s.Mem >= 90 ? 1 : 0, /* red is the judge's word, never a number's */ Go = delegate { GoTab("procs"); } });
            double room; lock (careRes) if (!careBar.TryGetValue("disk", out room)) room = double.NaN; bool nr = double.IsNaN(room); var stt = SumTiles().FirstOrDefault(z => z.Id == "storage"); var rm = M.Room; bool win = rm != null && rm.WinSize > 0 && !double.IsNaN(rm.WinFree); if (win) { room = 1 - rm.WinFree / rm.WinSize; nr = false; }
            int rl = nr ? 3 : win ? Limits.Drive(rm.WinFree * 1073741824.0, rm.WinSize * 1073741824.0) /* this drive's own room - the whole storage area coloured it */ : stt != null && stt.Known && !stt.Info && stt.Lv >= 1 ? stt.Lv : room >= 0.9 ? 2 : 0;   /* PC Care's own verdict on Storage: never "getting full" over a line that says it is fine */
            l.Add(new SayCard { Icon = "database", Name = L.T("Space"), Word = L.T(nr ? "Not measured yet" : rl == 2 || !win && room >= 0.9 ? "Nearly full" : rl > 0 && room >= 0.7 ? "Getting full" : rl > 0 ? "Worth a look" : "Fine for now"), Line = L.T("The drive Windows is on."), Num = nr ? "" : Draw.Fmt(room * 100, "0", "%"), Bar = room, Lv = rl, Go = delegate { GoTab("storage"); } });
            var ps = SystemInformation.PowerStatus; double bat = ps.BatteryLifePercent; bool has = bat >= 0 && bat <= 1 && (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown, plug = ps.PowerLineStatus == PowerLineStatus.Online;
            if (has) l.Add(new SayCard { Icon = "bolt", Name = L.T("Battery"), Word = L.T(plug && (ps.BatteryChargeStatus & BatteryChargeStatus.Charging) != 0 && bat < 0.98 ? "Charging" : plug && bat >= 0.98 ? "Full" : plug ? "Plugged in" : bat < 0.2 ? "Running low" : "Good charge"), Num = Draw.Fmt(bat * 100, "0", "%"), Bar = bat, Lv = !plug && bat < 0.2 ? 1 : 0, Go = delegate { FixGo("tool:battery"); } });
            return l;
        }
        List<SayRow> RowsPc()
        {
            var ts = SumTiles(); var rows = new List<SayRow>();
            foreach (var t in ts.Where(z => z.Known && !z.Failed && !z.Info && z.Lv >= 1).OrderByDescending(z => z.Lv)) { string id = t.Id; rows.Add(new SayRow { Icon = t.Icon, Lv = t.Lv == 2 ? 2 : 1, Head = L.T(t.Title), Line = CareLine(t), Go = delegate { if (id == "storage") GoTab("storage"); else CareGo(id); } }); }
            int pl = snap.Path.Length > 0 ? snap.Path[0] : 3; bool slow = pl == 1 || pl == 2;   /* the kept "fine" never stands under a live problem */
            var ok = ts.Where(z => z.Known && !z.Failed && !z.Info && z.Lv == 0 && !(slow && z.Id == "speed")).Select(z => L.T(z.Title)).ToList(); var info = ts.Where(z => z.Known && !z.Failed && z.Info).Select(z => L.T(z.Title)).ToList(); var not = ts.Where(z => !z.Known || z.Failed).Select(z => L.T(z.Title)).ToList();
            if (ok.Count > 0) rows.Add(new SayRow { Icon = "cpu", Lv = 0, Head = L.T(rows.Count > 0 || not.Count > 0 ? "The rest is fine" : "Everything checked is fine"), Line = string.Join(", ", ok), Go = delegate { CareGo(""); } });
            if (info.Count > 0) rows.Add(new SayRow { Icon = "report", Head = L.T("Checked"), Line = string.Join(", ", info), Go = delegate { CareGo(""); } });   /* it only brought information: nothing there was judged fine */
            if (not.Count > 0) rows.Add(new SayRow { Icon = "clock", Head = L.T("Not checked yet"), Line = string.Join(", ", not), Go = delegate { CareGo(""); } });
            rows.Add(new SayRow { Icon = "report", Head = L.T("Check my PC"), Line = L.T("Speed, disk, battery, stability - one report"), Go = delegate { FixGo("run:mypc"); } });   /* 25 Dec (2.0): from Home's row of quick checks */
            return rows;
        }

        // ---------- My Internet
        // what the measured delay, wobble and loss mean for a call and a game; level 3 = not measured
        internal static int CallLv(double ping, double jit, double loss) { return double.IsNaN(ping) || double.IsNaN(loss) ? 3 : loss >= 3 || ping >= 300 || !double.IsNaN(jit) && jit >= 50 ? 2 : loss >= 1 || ping >= 150 || !double.IsNaN(jit) && jit >= 30 ? 1 : 0; }
        internal static int GameLv(double ping, double jit, double loss) { return double.IsNaN(ping) || double.IsNaN(loss) ? 3 : loss >= 3 || ping >= 150 ? 2 : loss >= 1 || ping >= 60 || !double.IsNaN(jit) && jit >= 20 ? 1 : 0; }
        internal static bool FilmsKnown(double down, bool tested) { return !double.IsNaN(down) && down > 0 && (tested || down >= 25); }
        internal static string DownTime(double gb, double mbps) { double m = gb * 8000 / mbps / 60; return m < 1.5 ? L.T("a minute") : m < 90 ? L.F("{0} minutes", Math.Round(m).ToString("0", CultureInfo.CurrentCulture)) : L.F("{0} hours", (m / 60).ToString(m < 600 ? "0.0" : "0", CultureInfo.CurrentCulture)); }
        static double SumPing(Snap s) { return double.IsNaN(s.PingSteady) ? s.Ping : s.PingSteady; }
        static double SumLoss(Snap s) { return double.IsNaN(s.LossSteady) ? s.LossPct : s.LossSteady; }
        // the connection's level as Home's judge gave it (router, provider, names, internet), the one answer for every page that says it in
        // its own words: 1 Jan 2027, Outlook and Sports judged 20 seconds of raw loss and said "Unsteady" over one lost probe in 30.
        // part: the leg it is about. 3 = not known; Limited alone isn't: with the internet judged fine, only the PC's own part is missing
        internal static int NetLv(Snap s, out int part)
        {
            part = 0; if (s == null || s.Path == null) return 3; int lv = 0; bool any = false;
            for (int i = 1; i < 5 && i < s.Path.Length; i++) { if (s.Path[i] <= 2 && s.Path[i] >= 0) any = true; if ((s.Path[i] == 1 || s.Path[i] == 2) && s.Path[i] > lv) { lv = s.Path[i]; part = i; } }
            return s.Offline ? 2 : lv > 0 ? lv : !any || s.Waiting && !(s.Limited && s.Path.Length > 4 && s.Path[4] == 0) ? 3 : 0;
        }
        internal static int NetLv(Snap s) { int p; return NetLv(s, out p); }
        // not known: still looking, or (a check that is off, a proxy) Home's own sentence - "Checking..." stood there for good
        internal static string NotKnownSay(Snap s) { return s != null && s.Limited && !string.IsNullOrEmpty(s.Headline) ? s.Headline : L.T("Checking your internet..."); }
        // the way this PC is connected, in a word; "" when it isn't known. Mobile data was called a cable (1 Jan 2027)
        internal static string LinkWord(string kind) { return string.IsNullOrEmpty(kind) ? "" : kind == "LAN" ? L.T("Cable") : kind == "Mobile" || kind == "Cellular" ? L.T("Mobile data") : kind; }
        SayRow HeadNet()
        {
            var s = snap; int part, show = NetLv(s, out part), lv = show == 3 ? 0 : show;
            double ping = SumPing(s), loss = SumLoss(s); bool bad = lv > 0 || s.Offline;
            return new SayRow { Lv = show, Head = show == 3 ? NotKnownSay(s) : L.T(s.Offline ? "You're offline." : lv == 2 ? "Your internet has a problem." : lv == 1 ? "Your internet is a bit slow." : "Your internet is working well."),
                Line = s.Offline || show == 3 ? "" : lv == 0 ? (ping < 60 && loss < 1 ? L.T("It answers quickly and nothing gets lost.") : "") : L.T(part == 1 ? "The trouble is between this PC and your router." : part == 2 ? "The trouble is at your provider." : part == 3 ? "The trouble is with finding websites by name." : "The trouble is out on the internet, past your router."),
                Btn = L.T(bad ? "Find the break" : "Speed test"), Go = bad ? (Action)delegate { GoTab("break"); } : delegate { FixGo("run:speedtest"); } };
        }
        // self-test (26 Dec): what the network Summaries say with no connection - their headline, and any line still called fine
        internal List<string> TestOffline()
        {
            var was = snap; var said = new List<string>();
            try
            {
                snap = new Snap { Offline = true, Waiting = false, Level = 2, Path = new[] { 0, 2, 2, 2, 2 }, Ping = 12, Jitter = 1, LossPct = 0, PingSteady = 12, LossSteady = 0, Cpu = 5, Mem = 40 };
                foreach (var p in new[] { "sumnet", "sumgamer", "sumstream", "sumtrade" }) { var h = HeadOf(p); said.Add(p + "|" + h.Lv + "|" + h.Head); }
                foreach (var c in CardsNet()) if (c.Lv == 0 && c.Icon != "wifi") said.Add("fine|" + c.Name);
                foreach (var r in RowsNet().Take(4)) if (r.Lv == 0) said.Add("fine|" + r.Head);
            }
            finally { snap = was; }
            return said;
        }
        // self-test (1 Jan 2027): what a Summary says for a made-up reading: the headline, then each card and row, as level|name|word|line
        internal List<string> TestSummary(string page, Snap s)
        {
            var was = snap;
            try { snap = s; var h = HeadOf(page); var o = new List<string> { h.Lv + "|head|" + h.Head + "|" + h.Line }; o.AddRange(CardsOf(page).Select(c => c.Lv + "|" + c.Name + "|" + c.Word + "|" + c.Line)); o.AddRange(RowsOf(page).Select(r => r.Lv + "|" + r.Head + "|" + r.Line)); return o; }
            finally { snap = was; }
        }
        List<SayCard> CardsNet()
        {
            var s = snap; var l = new List<SayCard>(); var sp = SpeedTest.Last; double down = sp == null || sp.Down <= 0 ? double.NaN : sp.Down, ping = s.Offline ? double.NaN : SumPing(s), loss = s.Offline ? double.NaN : SumLoss(s); string kind; int sig; lock (M.L) { kind = M.AdapterKind; sig = M.WifiSignal; } string none = s.Offline ? "No answer" : "Not measured yet";
            bool nd = double.IsNaN(down), np = double.IsNaN(ping), nl = double.IsNaN(loss), wifi = kind == "Wi-Fi";
            l.Add(new SayCard { Icon = "traffic", Name = L.T("Speed"), Word = L.T(nd ? "Not measured yet" : down >= 100 ? "Fast" : down >= 25 ? "Good" : "Slow"), Line = L.T(nd ? "A speed test tells." : "From your last speed test."), Num = nd ? "" : Draw.Fmt(down, down < 10 ? "0.0" : "0", " Mb/s"), Lv = nd || s.Offline ? 3 : down >= 25 ? 0 : 1, Go = delegate { FixGo("run:speedtest"); } });
            l.Add(new SayCard { Icon = "clock", Name = L.T("Answers in"), Word = L.T(np ? none : ping < 60 ? "Quick" : ping < 150 ? "A bit slow" : "Slow"), Line = np ? "" : L.T(ping < 60 ? "Pages start right away." : "Pages take a moment to start."), Num = np ? "" : Draw.Fmt(Math.Round(ping / 2) * 2, "0", " ms"), Lv = np ? 3 : ping < 60 ? 0 : 1, Go = delegate { GoTab("break"); } });
            l.Add(new SayCard { Icon = "pulse", Name = L.T("Steady"), Word = L.T(nl ? none : loss < 1 ? "Nothing lost" : loss < 3 ? "A little lost" : "Too much lost"), Line = nl ? "" : L.T(loss < 1 ? "Everything sent arrives." : "Some of what you send never arrives."), Num = nl || Math.Abs(s.LossRaw - loss) >= 0.5 ? "" : Draw.Fmt(loss, "0", "%"), Lv = nl ? 3 : loss < 1 ? 0 : loss < 3 ? 1 : 2, Go = delegate { GoTab("break"); } });
            l.Add(wifi ? new SayCard { Icon = "wifi", Name = L.T("Your Wi-Fi"), Word = L.T(sig < 0 ? (s.LinkWait || (DateTime.Now - Program.Started).TotalSeconds < 60 ? "Not measured yet" : "Hidden by Windows") : sig >= 60 ? "Strong" : sig >= 40 ? "Fair" : "Weak"), Line = sig < 0 ? "" : L.T(sig >= 60 ? "You're close enough to the router." : "Closer to the router would help."), Num = sig < 0 ? "" : Draw.Fmt(sig, "0", "%"), Bar = sig < 0 ? double.NaN : sig / 100.0, Lv = sig < 0 ? 3 : sig >= 40 ? 0 : 1, /* weak is under 40, as on Home and in the judge: "Fair" was amber beside Home's green */ Go = delegate { GoTab("link"); } }
                : new SayCard { Icon = kind == "Mobile" ? "tower" : "switch", Name = L.T("Connection"), Word = s.Offline || s.LinkWait || kind == "LAN" ? L.T(s.Offline ? "Not connected" : s.LinkWait ? "Not measured yet" : "By cable") : LinkWord(kind) != "" ? LinkWord(kind) : L.T("Connected"), Line = s.Offline || s.LinkWait || kind != "LAN" ? "" : L.T("No Wi-Fi to worry about."), Lv = s.Offline ? 2 : s.LinkWait ? 3 : 0, Go = delegate { GoTab("link"); } });
            return l;
        }
        List<SayRow> RowsNet()
        {
            var s = snap; double ping = SumPing(s), loss = SumLoss(s), jit = s.Jitter; if (s.Offline) ping = loss = jit = double.NaN; var rows = new List<SayRow>(); Action brk = delegate { GoTab("break"); }, test = delegate { FixGo("run:speedtest"); };
            int cl = CallLv(ping, jit, loss), gl = GameLv(ping, jit, loss); bool tested; double down = CanCarry(out tested); bool fast = !s.Offline && FilmsKnown(down, tested); /* the week's busiest minute is only the least it can carry: 9 Mb/s of it isn't "too slow for 4K" */ string tell = L.T(s.Offline ? "You're offline." : "A speed test tells."), none = s.Offline ? "You're offline." : "Not measured yet"; int films = fast ? (int)(down / 25) : 0;
            rows.Add(new SayRow { Icon = "users", Lv = cl, Head = L.T("Video calls"), Line = L.T(cl == 3 ? none : cl == 0 ? "They should stay smooth." : cl == 1 ? "They may stutter now and then." : "They are likely to break up."), Go = delegate { FixGo("case:calls"); } });
            rows.Add(new SayRow { Icon = "game", Lv = gl, Head = L.T("Online games"), Line = L.T(gl == 3 ? none : gl == 0 ? "Quick enough for fast games." : gl == 1 ? "Fine for most games." : "You will feel a delay."), Go = delegate { GoTab("sumgamer"); } });
            rows.Add(new SayRow { Icon = "play", Lv = !fast ? 3 : films >= 1 ? 0 : 1, Head = L.T("Films in 4K"), Line = !fast ? tell : films >= 2 ? string.Format(CultureInfo.CurrentCulture, L.T("About {0} at the same time."), Math.Min(films, 20)) : L.T(films == 1 ? "One at a time." : down >= 5 ? "Too slow for 4K. HD should work." : "Your internet is slow for video."), Go = test });
            rows.Add(new SayRow { Icon = "database", Lv = !fast || !tested ? 3 : 0, Head = L.T("Big downloads"), Line = !fast || !tested ? tell : L.F("A 50 GB game takes about {0}.", DownTime(50, down)), Go = test });
            var v = DbaPick(AppBytes.Current, dbaKept); var top = v.State == AppBytes.State.Ready ? v.Days[1].FirstOrDefault() : null;
            rows.Add(new SayRow { Icon = "chart", Head = top == null ? L.T("Who uses your internet") : L.F("{0} used the most internet this week", top.Name), Line = top == null ? L.T("Every app, and who it talks to.") : Storage.Size(top.All), Go = delegate { GoTab("mynet"); } });
            rows.Add(new SayRow { Icon = "internet", Head = L.T("A website won't open?"), Line = L.T("See if it's you or the site."), Go = delegate { GoTab("dest"); } });
            rows.Add(new SayRow { Icon = "mail", Head = L.T("Report for my provider"), Line = L.T("Measurements you can send to your provider"), Go = delegate { FixGo("run:ispreport"); } });   /* 25 Dec (2.0): from Home's row of quick checks */
            return rows;
        }

        // ---------- My Apps: a few counts from the kept list, worked out behind the page - the list itself isn't held for this
        internal sealed class AppsSay { public int N, Week, Start, Look, Idle; public bool Use, Full; public long Disk, TopB, IdleB; public string Top = "", Starts = "", LookName = "", LookWhy = ""; }
        volatile AppsSay appsSum; volatile bool appsSumBusy; long appsSumOf = -1;
        internal static AppsSay AppsSayOf(List<Storage.App> list, List<Startup.Item> start, Dictionary<string, AppUse> use, DateTime since, DateTime now)
        {
            var a = new AppsSay { Use = use != null && use.Count > 0, Full = AppsIdleKnown(since, now) }; int worst = 0; DateTime last = DateTime.MinValue;
            foreach (var p in list.Where(z => z.Known > 0 || z.Install != ""))   /* All apps' own filter */
            {
                a.N++; a.Disk += Math.Max(0, p.Known); if (p.Known > a.TopB) { a.TopB = p.Known; a.Top = p.Name; } AppUse u; if (use == null || !use.TryGetValue(AppKey(p), out u) || u == null) continue;
                if (u.Last >= now.AddDays(-7)) a.Week++; if (u.Last == DateTime.MinValue || u.Last < now.AddDays(-90)) { a.Idle++; a.IdleB += Math.Max(0, p.Known); }
                if (u.Look) { a.Look++; if (a.LookName == "" || u.Lv > worst || u.Lv == worst && u.Last > last) { worst = u.Lv; last = u.Last; a.LookName = p.Name; a.LookWhy = u.Why; } }
            }
            var on = (start ?? new List<Startup.Item>()).Where(z => !z.Off).Select(z => z.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); a.Start = on.Count; a.Starts = string.Join(", ", on.Select(StartupShown).Distinct(StringComparer.OrdinalIgnoreCase).Take(6)); return a;
        }
        void AppsSumSoon()
        {
            if (appsSumBusy || PageKeep.Testing || !ToolMemory.Ready) return; var ra = ToolMemory.Latest(PageKeep.Prefix + "apps", ToolMemory.View); if (ra == null) return; var ru = ToolMemory.Latest(PageKeep.Prefix + "appuse", ToolMemory.View);
            long k = ra.At.Ticks ^ (ru == null ? 0 : ru.At.Ticks * 31); if (k == appsSumOf) return; appsSumOf = k; appsSumBusy = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var l = PageKeep.Unrow<PageKeep.Apps>(ra); var u = PageKeep.Unrow<PageKeep.Uses>(ru); Dictionary<string, AppUse> d = null;
                    if (u != null) { d = new Dictionary<string, AppUse>(StringComparer.Ordinal); foreach (var r in u.List) if (r.Use != null && r.Key != "") d[r.Key] = r.Use; }
                    if (l != null && l.List != null && d != null) { var run = new AppsWatch().Look(AppsProcs(), new AppsOwners(l.List), Clock.Mono, Native.ExePath, Environment.ProcessorCount); if (run != null) foreach (var rk in run.Keys) { AppUse ru1; if (d.TryGetValue(rk, out ru1)) ru1.Last = DateTime.Now; } }   /* running now is used this week, as on All apps (12 here, 17 there) */
                    if (l != null && l.List != null) appsSum = AppsSayOf(l.List, l.Start, d, u == null ? DateTime.Now : u.Since, DateTime.Now);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps summary: " + e.GetType().Name + " " + e.Message); }
                finally { appsSumBusy = false; }
            });
        }
        SayRow HeadApps()
        {
            var a = appsSum; if (a == null) return new SayRow { Head = L.T(appsReading || myAppsLoading || appsSumBusy ? "Reading your apps..." : "Your apps haven't been looked at yet."), Btn = L.T("Open the list"), Go = delegate { GoTab("apps"); } };
            var h = new SayRow { Lv = !a.Use ? 3 : a.Look > 0 ? 1 : 0, Head = !a.Use ? Count1(a.N, "One app on this PC.", "{0} apps on this PC.") : a.Look > 0 ? Count1(a.Look, "One app is worth a look.", "{0} apps are worth a look.") : L.T("Your apps look fine.") };
            if (a.Use && a.Look > 0) { string n = a.LookName; h.Line = n + (a.LookWhy != "" ? ": " + a.LookWhy : ""); h.Btn = L.T("Show me"); h.Go = delegate { OpenPassportByName(n); }; } else if (a.Top != "") h.Line = L.F("{0} takes the most room.", a.Top);
            return h;
        }
        List<SayCard> CardsApps()
        {
            var a = appsSum; bool no = a == null; string wait = L.T("Not measured yet"); Action list = delegate { GoTab("apps"); };
            return new List<SayCard> {
                new SayCard { Icon = "app", Name = L.T("Installed"), Word = no ? wait : Count1(a.N, "One app", "{0} apps"), Line = no || a.Week == 0 ? "" : L.F("{0} used this week", a.Week), Lv = no ? 3 : 0, Go = list },
                new SayCard { Icon = "database", Name = L.T("Room"), Word = no ? wait : Storage.Size(a.Disk), Line = no || a.Top == "" ? "" : L.F("{0} takes the most room.", a.Top), Lv = no ? 3 : 0, Go = list },
                new SayCard { Icon = "clock", Name = L.T("Start with Windows"), Word = no ? wait : a.Start == 0 ? L.T("None") : Count1(a.Start, "One app", "{0} apps"), Line = no || a.Start == 0 ? "" : L.T("Fewer means a quicker start."), Lv = no ? 3 : 0, Go = delegate { GoTab("startup"); } },
                new SayCard { Icon = "shield", Name = L.T("Worth a look"), Word = no || !a.Use ? wait : a.Look == 0 ? L.T("None") : Count1(a.Look, "One app", "{0} apps"), Line = no || a.Look == 0 ? "" : a.LookName, Lv = no || !a.Use ? 3 : a.Look > 0 ? 1 : 0, Go = no || a.Look == 0 ? list : delegate { passApp = null; pass = null; passFailed = false; passWant = passWantPath = ""; GoTab("passport"); } } };   /* the picker lists the apps worth a look first */
        }
        List<SayRow> RowsApps()
        {
            var a = appsSum; var rows = new List<SayRow>(); if (a == null) return rows;
            if (a.Look > 0) { string n = a.LookName; rows.Add(new SayRow { Icon = "shield", Lv = 1, Head = n, Line = a.LookWhy, Go = delegate { OpenPassportByName(n); } }); }
            if (a.Top != "") { string t = a.Top; rows.Add(new SayRow { Icon = "database", Head = L.F("{0} takes the most room", t), Line = Storage.Size(a.TopB), Go = delegate { OpenPassportByName(t); } }); }
            if (a.Start > 0) rows.Add(new SayRow { Icon = "clock", Head = Count1(a.Start, "One app starts with Windows", "{0} apps start with Windows"), Line = a.Starts, Go = delegate { GoTab("startup"); } });
            if (a.Use && a.Full && a.Idle > 0) rows.Add(new SayRow { Icon = "app", Head = Count1(a.Idle, "One app wasn't seen running in 90 days", "{0} apps weren't seen running in 90 days"), Line = a.IdleB > 0 ? L.F("{0} you could free", Storage.Size(a.IdleB)) : "", Go = delegate { appsSort = "used"; GoTab("apps"); } });
            rows.Add(new SayRow { Icon = "book", Head = L.T("Every app on this PC"), Line = L.T("Its size, what it does and who made it."), Go = delegate { GoTab("apps"); } });
            return rows;
        }

        // ---------- My Security
        // the checkup's own counts; what it found is "to fix" (SecCounts), so the sentence, the rows and the Checkup page agree
        SecVisualData SecNums(out int fix)
        {
            var d = secVis; int look; fix = 0; if (d == null || d.Locks.All(v => v == 3)) return null;
            if (!SecCounts(out fix, out look)) fix = d.Locks.Count(v => v == 2) + d.Fix.Count(t => t.Item1 == "" && t.Item2[0] == "2"); return d;
        }
        SayRow HeadSec()
        {
            int fix; var d = SecNums(out fix); if (d == null) return new SayRow { Head = L.T("Your PC hasn't had a security checkup yet."), Btn = L.T("Run the checkup"), Go = delegate { GoTab("security"); SecRun(null); } };
            var todo = SecFixes(); string first = todo.Count > 0 ? L.T(todo[0].Item2[1]) : "";
            /* "Nothing to fix" with a tick only when all of it was looked at: every check of this PC, its Windows fixes and its apps */
            if (fix == 0 && SecPart(d)) return new SayRow { Head = L.T("Nothing to fix in the checks that ran."), Btn = L.T("Open the checkup"), Go = delegate { GoTab("security"); } };
            return new SayRow { Lv = todo.Count > 0 && todo[0].Item2[0] == "2" ? 2 : fix > 0 ? 1 : 0, Head = fix > 0 ? FixHead(fix, todo) : L.T("Nothing to fix."), Line = first != "" ? L.F("Start with: {0}", first) : "", Btn = L.T("Open the checkup"), Go = delegate { GoTab("security"); } };
        }
        // "on this PC" only when all of it is: a site's certificate or an open share on the network isn't
        internal static string FixHead(int n, List<Tuple<string, string[]>> todo)
        {
            bool here = todo.All(t => t.Item1 == "" || Security.All.Any(c => c.Id == t.Item1 && SecPcOnly(c)));
            return here ? Count1(n, "One thing to fix on this PC.", "{0} things to fix on this PC.") : Count1(n, "One thing to fix.", "{0} things to fix.");
        }
        SayCard SenseCard(string sense, string icon, string name)
        {
            var open = msSess.Where(z => z.Sense == sense && z.Open).Select(z => z.App).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); var used = msSess.Where(z => z.Sense == sense && !z.Open && z.Stop >= DateTime.Today).Select(z => z.App).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); bool no = msVer < 0, off = !no && open.Count == 0 && !SecWatch.Watching;   /* off or paused: nobody looked, so nobody knows */
            return new SayCard { Icon = icon, Name = L.T(name), Word = L.T(no ? "Not measured yet" : off ? "Not being watched" : open.Count > 0 ? "In use now" : "Not in use"), Line = no || off && used.Count == 0 ? "" : open.Count > 0 ? string.Join(", ", open) : used.Count > 0 ? L.F("Used today by {0}", string.Join(", ", used.Take(3))) : L.T("Not used today"), Lv = no || off ? 3 : open.Count > 0 ? 1 : 0, Go = delegate { GoTab("privacy"); } };
        }
        List<SayCard> CardsSec()
        {
            int fix; var d = SecNums(out fix); int n = d == null ? 0 : d.Locks.Length, ok = d == null ? 0 : d.Locks.Count(z => z == 0), off = d == null ? 0 : d.Locks.Count(z => z == 1 || z == 2); bool no = d == null, ns = msVer < 0; int ch = msChanges.Count; bool unseen = !ns && ch == 0 && !SecWatch.Watching; int warn = msChanges.Count(e => (e.Lv == 1 || e.Lv == 2) && !SecWatch.Acked(e));
            return new List<SayCard> {
                new SayCard { Icon = "lock", Name = L.T("Windows' locks"), Word = no ? L.T("Not checked yet") : off > 0 ? Count1(off, "One is open", "{0} are open") : ok == n ? L.T("All locked") : L.F("{0} not checked", n - ok), Line = no ? "" : L.T("Antivirus, firewall, updates and more."), Num = no ? "" : ok + "/" + n, Bar = no || n == 0 ? double.NaN : (double)ok / n, Lv = no ? 3 : d.Locks.Contains(2) ? 2 : off > 0 ? 1 : 0, Go = delegate { GoTab("security"); } },
                SenseCard("webcam", "camera", "Camera"), SenseCard("microphone", "mic", "Microphone"),
                new SayCard { Icon = "clock", Name = L.T("Last 24 hours"), Word = ns ? L.T("Not measured yet") : unseen ? L.T("Not being watched") : ch == 0 ? L.T("Nothing changed") : Count1(ch, "One change", "{0} changes"), Line = ns || unseen ? "" : ch == 0 ? (FirstHour() == "" ? "" : L.F("Watching {0}.", FirstHour())) : warn > 0 ? Count1(warn, "One is worth a look", "{0} are worth a look") : L.T("Nothing unusual."), Lv = ns || unseen || ch == 0 && FirstHour() != "" ? 3 : warn > 0 ? 1 : 0, Go = delegate { GoTab("secview"); } } };
        }
        List<SayRow> RowsSec()
        {
            int fix; var d = SecNums(out fix); var rows = new List<SayRow>(); var list = d == null ? new List<Tuple<string, string[]>>() : SecFixes();
            foreach (var t in list.Take(4))
            {
                var o = t.Item2; var lk = SecLocks.FirstOrDefault(z => z[0] == t.Item1); string fx = o.Length > 5 && o[5].StartsWith("fix:", StringComparison.Ordinal) ? o[5].Substring(4) : "";
                rows.Add(new SayRow { Icon = lk == null ? "shield" : lk[2], Lv = o[0] == "2" ? 2 : 1, Head = L.T(o[1]) + (o[2] != "" ? " - " + L.T(o[2]) : ""), Line = o.Length > 3 ? L.T(o[3]) : "", Btn = fx == "" ? "" : L.T(SecFixWords(fx)), Go = fx == "" ? (Action)delegate { GoTab("security"); } : delegate { SecFix(fx); } });
            }
            int more = Math.Max(fix, list.Count) - rows.Count; if (list.Count > 0 && more > 0) rows.Add(new SayRow { Icon = "book", Head = string.Format(CultureInfo.CurrentCulture, L.T("{0} more in the checkup"), more), Go = delegate { GoTab("security"); } });
            var ok = d == null ? new List<string>() : Enumerable.Range(0, SecLocks.Length).Where(i => d.Locks[i] == 0).Select(i => L.T(SecLocks[i][1])).ToList();
            if (ok.Count > 0 && ok.Count < SecLocks.Length) rows.Add(new SayRow { Icon = "lock", Lv = 0, Head = string.Format(CultureInfo.CurrentCulture, L.T(ok.Count == SecLocks.Length ? "All {0} of Windows' locks are fine" : "{0} of Windows' locks are fine"), ok.Count), Line = string.Join(", ", ok), Go = delegate { GoTab("security"); } });
            var ch = msChanges.Where(e => !SecWatch.Acked(e)).OrderByDescending(e => e.Lv == 1 || e.Lv == 2 ? e.Lv : 0).ThenByDescending(e => e.T).FirstOrDefault(); if (ch != null) rows.Add(new SayRow { Icon = MsKindIcon(ch.Kind), Lv = ch.Lv == 1 || ch.Lv == 2 ? ch.Lv : 3, Head = ch.Text, Line = MsWhen(ch.T), Go = delegate { GoTab("secview"); } });
            rows.Add(new SayRow { Icon = "internet", Head = L.T("Who your PC is talking to"), Line = L.T("Every app that is online now."), Go = delegate { GoTab("conn"); } });
            return rows;
        }

        // ---------- History
        List<Notes.N> sumDay; string sumDayKey = "";
        List<Notes.N> SumNotes() { string k = Notes.Version + "|" + DateTime.Today.Ticks; if (sumDay == null || k != sumDayKey) { sumDay = Notes.Recent().Where(n => n.T >= DateTime.Today.AddDays(-1) && n.Held == "").OrderByDescending(n => n.T).ToList(); sumDayKey = k; } return sumDay; }
        // 20 Dec: something major that hasn't been seen. 25 Dec (Adeeb: "that major alarm is in wrong place in home" - a red box over the answer,
        // while the History line said "nothing serious"): it is History's own sentence until What's happened is opened, in History's own place
        SayRow MajorSay()
        {
            string major = Cfg.Alerts ? Ledger.Pending : ""; if (string.IsNullOrEmpty(major)) return null; var at = Ledger.PendingAt; var s = snap;
            DateTime mend; int mst = MajorState(M.Events.Recent(300), at, s.Level, out mend); if (mst == 1 && !SameFinding(major, s.Headline)) mst = 0;   /* R119: busy with something else now - never "still going" */
            if (majorAt != at) { majorAt = at; majorEnded = DateTime.MinValue; } if (mst == 2) majorEnded = mend; else if (majorEnded != DateTime.MinValue) { mst = 2; mend = majorEnded; }
            Func<DateTime, string> clock = t => t.ToString(Draw.Loc(t.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm"), CultureInfo.CurrentCulture);
            int cut = major.IndexOf(" - ", StringComparison.Ordinal); string head = cut > 0 ? major.Substring(0, cut) : major, rest = cut > 0 ? major.Substring(cut + 3) : "";   /* QA-005: when, and whether it's over, before what to do */
            return new SayRow { Lv = mst == 2 ? 1 : 2, Head = head, Line = clock(at) + (mst == 2 ? "  \u00b7  " + string.Format(L.T("ended {0}"), clock(mend)) : mst == 1 ? "  \u00b7  " + L.T("still going") : "") + (rest != "" ? "  \u00b7  " + rest : ""), Btn = L.T("See what happened"), Go = delegate { GoTab("changes"); } };
        }
        // the first hour on this PC: nothing seen yet is no all-clear
        static string FirstHour()
        {
            var t = SecWatch.FirstSeen("base|start"); if (t == DateTime.MinValue && (DateTime.Now - Program.Started).TotalMinutes < 10) t = Program.Started;
            return t == DateTime.MinValue || (DateTime.Now - t).TotalHours >= 1 ? "" : string.Format(L.T("since {0}"), t.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture));
        }
        SayRow HeadTime()
        {
            var mj = MajorSay(); if (mj != null) return mj;
            var day = SumNotes().Where(n => n.T >= DateTime.Today).ToList(); int bad = day.Count(n => n.Lv == 2), look = day.Count(n => n.Lv == 1); var top = day.FirstOrDefault(n => n.Lv == (bad > 0 ? 2 : 1));
            string young = FirstHour(); if (young != "" && bad + look == 0) return new SayRow { Lv = 3, Head = L.T("Nothing to report yet."), Line = L.F("Watching {0}.", young) };
            return new SayRow { Lv = bad > 0 ? 2 : look > 0 ? 1 : 0, Head = bad > 0 ? Count1(bad, "One problem today.", "{0} problems today.") : look > 0 ? Count1(look, "Nothing serious today. One thing is worth a look.", "Nothing serious today. {0} things are worth a look.") : L.T("A quiet day."),
                Line = top != null ? EventShown(top.Title) : L.T("No problems seen so far today."), Btn = top != null ? L.T("See what happened") : "", Go = delegate { GoTab("changes"); } };
        }
        List<SayCard> CardsTime()
        {
            var day = SumNotes().Where(n => n.T >= DateTime.Today).ToList(); int bad = day.Count(n => n.Lv == 2), look = day.Count(n => n.Lv == 1); Action go = delegate { GoTab("changes"); }; string none = L.T("None today"), young = FirstHour(); int ok = young == "" ? 0 : 3;
            var outs = Outages.Last(M, 1).Where(o => o.Ongoing || o.To >= DateTime.Today).ToList(); bool rec = Cfg.History, down = snap.Offline || outs.Any(o => o.Ongoing), blip = day.Any(n => n.Lv == 2 && n.Kind == "inet");   /* blip: it went quiet, too short or too unsure to count as a drop - then never "it stayed up" */
            return new List<SayCard> {
                new SayCard { Icon = "internet", Name = L.T("Internet drops"), Word = !rec ? L.T("Not recorded") : outs.Count == 0 && !down ? none : Count1(Math.Max(1, outs.Count), "One drop", "{0} drops"), Line = !rec ? "" : (outs.Count == 0 && blip && !down ? "" : L.T(down ? "It is down now." : outs.Count == 0 ? "None seen while AdeeboMeter was running." : "It came back.") + (young != "" && !down && outs.Count == 0 ? " " + L.F("Watching {0}.", young) : "")), Lv = !rec ? 3 : down ? 2 : outs.Count > 0 ? 1 : ok, Go = go },
                new SayCard { Icon = "warn", Name = L.T("Problems"), Word = bad == 0 ? none : bad.ToString(CultureInfo.CurrentCulture), Lv = bad > 0 ? 2 : ok, Go = go },
                new SayCard { Icon = "bulb", Name = L.T("Worth a look"), Word = look == 0 ? none : look.ToString(CultureInfo.CurrentCulture), Lv = look > 0 ? 1 : ok, Go = go },
                new SayCard { Icon = "traffic", Name = L.T("Internet used"), Word = Usage.Mb(Usage.Today(Brain.NetKey)), Line = L.T("Today, on this network."), Lv = 0, Go = delegate { GoTab("mynet"); } } };
        }
        List<SayRow> RowsTime()
        {
            var all = SumNotes(); var day = all.Where(n => n.T >= DateTime.Today).ToList(); var rows = new List<SayRow>(); Action go = delegate { GoTab("changes"); };
            foreach (var n in day.OrderByDescending(z => z.Lv == 1 || z.Lv == 2 ? z.Lv : 0).ThenByDescending(z => z.T).Take(4)) rows.Add(new SayRow { Icon = n.Lv == 1 || n.Lv == 2 ? "warn" : "clock", Lv = n.Lv >= 0 && n.Lv <= 2 ? n.Lv : 3, Head = EventShown(n.Title), Line = MsWhen(n.T) + (n.Text != "" ? "  \u00b7  " + n.Text.Replace("\n", " ") : ""), Go = go });
            if (day.Count > 4) rows.Add(new SayRow { Icon = "book", Head = string.Format(CultureInfo.CurrentCulture, L.T("{0} more today"), day.Count - 4), Go = go });
            var was = all.Where(n => n.T < DateTime.Today).ToList(); int wb = was.Count(n => n.Lv == 2), wl = was.Count(n => n.Lv == 1); if (was.Count > 0) rows.Add(new SayRow { Icon = "time", Lv = wb > 0 ? 2 : wl > 0 ? 1 : 0, Head = L.T("Yesterday"), Line = wb > 0 ? Count1(wb, "One problem.", "{0} problems.") : wl > 0 ? Count1(wl, "One thing was worth a look.", "{0} things were worth a look.") : L.T("No problems."), Go = go });
            if (Cfg.History) rows.Add(new SayRow { Icon = "play", Head = L.T("Replay any minute of today"), Line = L.T("See what your internet and PC were doing then."), Go = delegate { GoTab("replay"); } });
            return rows;
        }
    }
}
