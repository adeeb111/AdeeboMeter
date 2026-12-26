// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// "Ready?" cards (2 Dec, Adeeb: "we have 200+ tools - use them to improve the dashboards"): Gamer, Streaming, Markets and
// Sports each get one card on top with the last answer of the check made for that moment (Ready to play?, Going live?,
// Ready for the open?, Will the match play smoothly?) and its age - or Unknown and a Check button that runs it. Under it,
// the other Toolbox checks made for that page, one tap each. Nothing runs by itself: kept answers only (ToolMemory).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        // page -> { card id, title, icon, the tool Check runs, the tools whose kept answers judge it (hours kept) }, then the chips
        static readonly Dictionary<string, string[][]> ReadyCards = new Dictionary<string, string[][]>(StringComparer.Ordinal) {
            { "gamer", new[] { new[] { "gready", "Ready to play?", "game", "prematch", "2", "prematch", "cpuheld", "bg" },
                               new[] { "tonight", "besttime", "lag", "gpn", "tickrate", "console", "board", "srvchange", "gpucheck", "feltslow" } } },
            { "stream", new[] { new[] { "sready", "Going live?", "camera", "golive", "2", "golive", "obs", "cpuheld" },
                                new[] { "obs", "afterstream", "uptime", "bloat", "netcap", "capfc", "datause", "gpucheck" } } },
            { "trade", new[] { new[] { "mready", "Ready for the open?", "chart", "marketopen", "4", "marketopen", "clock", "tradelat" },
                               new[] { "tradelat", "tradetape", "clock", "ntp", "board", "fxconv", "pnl", "possize", "avgcost", "pctback" } } },
            { "sports", new[] { new[] { "pready", "Will the match play smoothly?", "play", "speedtest", "6", "speedtest" },
                                new[] { "rushhour", "besttime", "speedtest", "datause", "capfc", "dltime", "console" } } } };

        internal static IEnumerable<string> ReadyIds() { return ReadyCards.Values.SelectMany(v => v[1].Concat(v[0].Skip(5)).Concat(new[] { v[0][3] })); }
        // a kept answer arrived (read in at start, or a tool just ran): the page that shows kept answers draws again, once
        int keptSeen, worldSeen; readonly HashSet<string> readyOpen = new HashSet<string>(StringComparer.Ordinal);
        void KeptTick()
        {
            int ws = WorldOutages.Seen; if (ws != worldSeen) { worldSeen = ws; if (tab == "outages" && outCanvas != null) outCanvas.Invalidate(); }
            int v = ToolMemory.Version; if (v == keptSeen) return; keptSeen = v;
            /* PC Care left out: CareTick redraws only the tile that changed (review: this redrew the whole page 10 times a run) */
            Control c = tab == "overview" ? (Control)overviewCanvas : tab == "care" && !careBusy ? careCanvas : tab == "security" && !secBusy ? secCanvas : tab == "mynet" ? mynetCanvas : tab == "gamer" ? gamerCanvas : tab == "stream" ? streamCanvas : OnTrade(tab) ? tradeCanvas : OnSports(tab) ? sportsCanvas : null;
            if (c == careCanvas) CareShown(); if (c == secCanvas) SecShown(); if (tab == "overview") MsLocks();   /* 1.1.9: the kept answers were just read in, or the soft run added one */
            if (c != null) c.Invalidate();
            /* 22 Dec: and the pages that open on their own kept view - the soft run just made a newer one, or the file was just read in */
            if (tab == "doctor") DoctorShown(); else if (tab == "health") HealthShown(); else if (tab == "outages") OutCompareOpen(); else if (tab == "world") WorldFlawsSoon(); else if (tab == "passport") PassOpen(); else if (tab == "mynet") MyNetShown(); else if (tab == "secview") { MsLocks(); secviewCanvas.Invalidate(); }
            var kc = KeptShow(tab); if (kc != null) kc.Invalidate();
            if (tab == "doctor") doctorCanvas.Invalidate(); if (tab == "health") healthCanvas.Invalidate(); if (tab == "world") worldCanvas.Invalidate(); if (tab == "outages") outCanvas.Invalidate();
        }
        void OutCompareOpen() { if (outTab == "compare") OutCompare(false); }
        float PaintReady(Graphics g, DB canvas, string page, float x, float y, float w)
        {
            string[][] def; if (!ReadyCards.TryGetValue(page, out def)) return y;
            var c = def[0]; double hours; if (!double.TryParse(c[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hours)) hours = 2;
            var t = SectionSay.Ready(c[0], c[1], c[2], c[3], c.Skip(5).ToArray(), id => ToolMemory.Latest(id, hours * 60), hours);
            var tools = Tools2();
            var all = def[1].Select(id => tools.FirstOrDefault(z => z.Id == id)).Where(z => z != null).ToList();
            // polish 2 Dec ("too much clutter"): four checks, the rest behind "+N more" (opened per page)
            bool open = readyOpen.Contains(page); var chips = open ? all : all.Take(4).ToList(); int hidden = all.Count - chips.Count;
            float cw = w, chipH = 28 * S, cx0 = x + 18 * S, chipsW = cw - 36 * S;
            // the chips wrap: measure the rows first, so the card is the right height
            var placed = new List<Tuple<Tool, RectangleF>>(); float px = cx0, prow = 0;
            foreach (var tl in chips)
            {
                string lab = L.T(tl.Title); float lw = Math.Min(chipsW, g.MeasureString(lab, Draw.fSmall).Width + 22 * S);
                if (px > cx0 && px + lw > cx0 + chipsW) { px = cx0; prow++; }
                placed.Add(Tuple.Create(tl, new RectangleF(px, prow * (chipH + 6 * S), lw, chipH))); px += lw + 6 * S;
            }
            string moreLab = hidden > 0 ? string.Format(L.T("+{0} more"), hidden) : ""; RectangleF moreR = RectangleF.Empty;
            if (moreLab != "") { float mw = g.MeasureString(moreLab, Draw.fSmall).Width + 22 * S; if (px > cx0 && px + mw > cx0 + chipsW) { px = cx0; prow++; } moreR = new RectangleF(px, prow * (chipH + 6 * S), mw, chipH); }
            float chipsH = chips.Count == 0 ? 0 : (prow + 1) * (chipH + 6 * S) + 4 * S;
            var r = new RectangleF(x, y, cw, 84 * S + chipsH);
            if (Kit.Off(g, r)) return r.Bottom + 14 * S;
            Kit.Box(g, r, 14 * S);
            int rilv; bool liveBad = LiveIssue(out rilv) != "";
            Color tc = !t.Known || t.Info || (liveBad && t.Lv == 0) ? Theme.Muted : Theme.LvText(t.Lv);   /* review r2: an earlier "Fine" under a live problem is never green - it shows grey with its age */   /* "Checked" (only information came back) is never green */
            Glyphs.Tile(g, t.Icon, new RectangleF(r.X + 16 * S, r.Y + 16 * S, 40 * S, 40 * S), t.Known && t.Lv > 0 ? tc : Theme.Blue, 10 * S);
            string state = !t.Known ? L.T("Not checked yet") : t.Info ? L.T("Checked") : t.Lv == 2 ? L.T("Problem") : t.Lv == 1 ? L.T("Look") : liveBad ? L.T("Fine before") : L.T("Fine");   /* 17 Dec: an earlier "Fine" under a live problem doesn't say "Fine" */
            string said = t.Line; foreach (var pre in new[] { t.Title + " - ", L.T(t.Title) + " - " }) if (said.StartsWith(pre, StringComparison.Ordinal)) said = said.Substring(pre.Length);   /* the card already says its own name */
            string line = !t.Known ? L.T("Run the check before you start - it takes a few seconds.") : (said != "" ? SectionSay.Brief(said) : t.Info ? L.T("Checked") : L.T("Nothing to do")) + "  ·  " + Checkups.Ago(t.At);
            string bt = L.T(t.Known ? "Check again" : "Check"); var bs = g.MeasureString(bt, Draw.fBtn); var br = new RectangleF(r.Right - 18 * S - bs.Width - 28 * S, r.Y + 22 * S, bs.Width + 28 * S, 36 * S);
            float tx = r.X + 70 * S, tw = Math.Max(60 * S, br.X - tx - 12 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sb = new SolidBrush(tc)) using (var sub = new SolidBrush(Theme.Sub))
            using (var nw = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | (L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0) })
            {
                string title = L.T(t.Title); float ttw = Math.Min(tw, g.MeasureString(title, Draw.fHead).Width + 2);
                g.DrawString(title, Draw.fHead, ink, new RectangleF(tx, r.Y + 16 * S, ttw, 26 * S), nw);
                if (tw - ttw > 40 * S) g.DrawString(state, Draw.fSmall, sb, new RectangleF(tx + ttw + 10 * S, r.Y + 16 * S + Kit.Drop(Draw.fHead, Draw.fSmall), tw - ttw - 10 * S, 20 * S), nw);
                g.DrawString(line, Draw.fSmall, sub, new RectangleF(tx, r.Y + 46 * S, tw, 20 * S), nw);   /* the state word carries the colour */
                if (chips.Count > 0)
                {
                    float cy = r.Y + 80 * S;
                    foreach (var p in placed)
                    {
                        var pr = new RectangleF(p.Item2.X, cy + p.Item2.Y, p.Item2.Width, p.Item2.Height); string id = p.Item1.Id;
                        var kept = ToolMemory.Latest(id, 24 * 60); int lv = kept == null ? 3 : ToolMemory.Level(kept);   /* 19 Dec (T4-9): a chip is coloured by today's answer only - last week's problem doesn't ring it red */
                        Theme.Fill(g, pr, 14 * S, Theme.Soft); if (lv == 0 || lv == 1 || lv == 2) Theme.Stroke(g, pr, 14 * S, Theme.LvText(lv), 1);   /* 19 Dec (T31-3): checked-fine has a green edge; never checked is fainter - three states, three looks */
                        using (var cb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : kept == null ? Theme.Muted : Theme.Sub))   /* 17 Dec: the chip's own colour, not the card's */
                        g.DrawString(L.T(p.Item1.Title), Draw.fSmall, cb, new RectangleF(pr.X + 11 * S, pr.Y + (chipH - Draw.fSmall.GetHeight(g)) / 2, pr.Width - 16 * S, chipH), nw);
                        string go = "tool:" + id; Act(canvas, pr, delegate { FixGo(go); }); canvas.Acc.Add(Tuple.Create(L.T(p.Item1.Title), Rectangle.Round(pr), (Action)delegate { FixGo(go); }));
                    }
                    if (moreLab != "")
                    {
                        var mr = new RectangleF(moreR.X, cy + moreR.Y, moreR.Width, moreR.Height); Theme.Stroke(g, mr, 14 * S, Theme.Line, 1);
                        using (var bl = new SolidBrush(Theme.BlueText)) g.DrawString(moreLab, Draw.fSmall, bl, new RectangleF(mr.X + 11 * S, mr.Y + (chipH - Draw.fSmall.GetHeight(g)) / 2, mr.Width - 14 * S, chipH), nw);
                        string pg = page; Action ex = delegate { readyOpen.Add(pg); canvas.Invalidate(); }; Act(canvas, mr, ex); canvas.Acc.Add(Tuple.Create(moreLab, Rectangle.Round(mr), ex));
                    }
                }
            }
            using (var bb = new SolidBrush(Kit.Btn(g, br, true))) g.DrawString(bt, Draw.fBtn, bb, br.X + 14 * S, br.Y + (36 * S - bs.Height) / 2);
            string run = "run:" + t.Run; Act(canvas, br, delegate { FixGo(run); }); canvas.Acc.Add(Tuple.Create(L.T(t.Title) + ": " + bt, Rectangle.Round(br), (Action)delegate { FixGo(run); }));
            return r.Bottom + 14 * S;
        }
    }
}
