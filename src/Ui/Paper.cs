// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== Sports and Markets: their shared pieces
    // 25 Dec (Adeeb: "market and sports look very odd ... let's integrate and cut down some pages"): the newspaper (masthead, laurels, cream
    // paper, its own tab bar) is gone - these pages are drawn in the app's own cards, type and colours like every other page.
    static class Paper
    {
        static float S { get { return Draw.S; } }
        static Color C(string h) { return ColorTranslator.FromHtml(h); }
        public static Color Bg { get { return Theme.HighContrast ? SystemColors.Window : Theme.Bg; } }
        public static Color DeskBg { get { return Theme.HighContrast ? SystemColors.Window : Theme.Card; } }
        public static Color Line { get { return Theme.HighContrast ? SystemColors.WindowText : Theme.Line; } }
        public static Color Line2 { get { return Theme.HighContrast ? SystemColors.GrayText : Theme.Line2; } }
        public static Color Head { get { return Theme.HighContrast ? SystemColors.WindowText : Theme.Ink; } }
        public static Color Ink { get { return Theme.HighContrast ? SystemColors.WindowText : Theme.Ink; } }
        public static Color Muted { get { return Theme.HighContrast ? SystemColors.GrayText : Theme.Sub; } }
        public static Color Red { get { return Theme.HighContrast ? SystemColors.Highlight : Theme.LvText(2); } }
        public static Color Navy { get { return Theme.HighContrast ? SystemColors.Highlight : Theme.Blue; } }
        // review 24 Nov (M-1): in the app look green means good again (it was the links' blue); buttons and ticked boxes use Act
        public static Color Green { get { return Theme.HighContrast ? SystemColors.Highlight : Theme.LvText(0); } }
        public static Color Act { get { return Theme.HighContrast ? Green : Theme.Blue; } }
        // a card, a box or a field on these pages (review 24 Nov, H-1: was white even in the app look on a dark theme)
        public static Color CardBg { get { return Theme.HighContrast ? SystemColors.Window : Theme.Card; } }
        // a colour used as a fill under text or a mark (pills, ticks, rank dots). In the app look the level colours are text
        // colours (pale in dark), so the fill is their tint and the text or mark is the colour itself; the blue stays solid.
        public static Color FillOf(Color c) { return !Theme.HighContrast && c.ToArgb() != Theme.Blue.ToArgb() ? Color.FromArgb(Theme.Dark ? 56 : 32, c) : c; }
        public static Color OnFill(Color c) { return !Theme.HighContrast && c.ToArgb() != Theme.Blue.ToArgb() ? c : Theme.HighContrast ? SystemColors.HighlightText : Color.White; }
        public static Color Up { get { return Theme.HighContrast ? SystemColors.WindowText : Theme.LvText(0); } }
        public static Color Down { get { return Theme.HighContrast ? SystemColors.WindowText : Theme.LvText(2); } }
        public static Color Amber { get { return Theme.HighContrast ? SystemColors.WindowText : Theme.LvText(1); } }
        public static Color Soft { get { return Theme.HighContrast ? SystemColors.Window : Theme.Soft; } }
        public static Color GoodSoft { get { return Theme.HighContrast ? SystemColors.Window : Theme.LvSoft(0); } }
        public static Color Lv(int lv) { return lv == 0 ? Up : lv == 1 ? Amber : lv == 2 ? Down : Muted; }

        // ---------- fonts (built for the current scale; rebuilt when it changes)
        static float fontsAt = -1; static string fontsLang = "", fontsText = "";   /* fontsText: Settings > Text (review 5 Dec) */
        public static Font Head1, Head2, Head3, Body, BodyB, Small, Italic, Num, NumS;   /* Num: figures in Inter (lining digits - the serif's old-style digits are hard to read in tables) */
        public static void Fonts()
        {
            if (fontsAt == S && fontsLang == L.Code && fontsText == Cfg.TextFont) return;
            foreach (var f in new[] { Head1, Head2, Head3, Body, BodyB, Small, Italic, Num, NumS }) if (f != null) f.Dispose();
            Num = new Font(Draw.UiFamilyName(), 30 * S, FontStyle.Bold, GraphicsUnit.Pixel); NumS = new Font(Draw.UiFamilyName(), 19 * S, FontStyle.Bold, GraphicsUnit.Pixel);
            Head1 = new Font(Draw.fBig.FontFamily, Draw.Px(26 * S), Draw.fBig.Style, GraphicsUnit.Pixel); Head2 = new Font(Draw.fBig.FontFamily, Draw.Px(19 * S), Draw.fBig.Style, GraphicsUnit.Pixel);
            Head3 = new Font(Draw.fHead.FontFamily, Draw.Px(15 * S), Draw.fHead.Style, GraphicsUnit.Pixel);
            Body = new Font(Draw.fBody.FontFamily, Draw.Px(14.5f * S), Draw.fBody.Style, GraphicsUnit.Pixel); BodyB = new Font(Draw.fHead.FontFamily, Draw.Px(14.5f * S), Draw.fHead.Style, GraphicsUnit.Pixel);
            Small = new Font(Draw.fSmall.FontFamily, Draw.Px(13 * S), Draw.fSmall.Style, GraphicsUnit.Pixel); Italic = new Font(Draw.fBody.FontFamily, Draw.Px(15 * S), Draw.fBody.Style, GraphicsUnit.Pixel);
            fontsAt = S; fontsLang = L.Code; fontsText = Cfg.TextFont;
        }

        public static void Ground(Graphics g, RectangleF r)
        {
            r = RectangleF.Intersect(r, g.VisibleClipBounds); if (r.Width <= 0 || r.Height <= 0) return;   /* 28 Nov (perf): only what's being painted */
            using (var b = new SolidBrush(Bg)) g.FillRectangle(b, r);
        }

        // ---------- a desk: the boxed section with the red line on top
        public static void Desk(Graphics g, RectangleF r)
        {
            if (Kit.Off(g, r)) return;
            Kit.Box(g, r, 14 * S);
        }
        // the app look writes in sentence case like every other page ("Weather at kick-off"); the newspaper keeps its Title Case.
        // A word with more than one capital (PC, IPTV, Wi-Fi) is a name and stays as it is.
        public static string Cased(string t)
        {
            if (L.Code != "en" || string.IsNullOrEmpty(t)) return t;
            var w = t.Split(' ');
            for (int i = 1; i < w.Length; i++)
            {
                string s = w[i]; if (s.Length < 2 || !char.IsUpper(s[0])) continue;
                int caps = 0; foreach (char c in s) if (char.IsUpper(c)) caps++;
                if (caps == 1) w[i] = char.ToLowerInvariant(s[0]) + s.Substring(1);
            }
            return string.Join(" ", w);
        }
        public static float DeskTitle(Graphics g, float x, float y, string title, string aside)
        {
            Fonts();
            using (var head = new SolidBrush(Head)) using (var mut = new SolidBrush(Muted))
            {
                var t = Cased(L.T(title)); var ts = g.MeasureString(t, Head2); g.DrawString(t, Head2, head, x, y);
                if (!string.IsNullOrEmpty(aside)) g.DrawString(aside, Small, mut, x + ts.Width + 6 * S, y + ts.Height - g.MeasureString(aside, Small).Height - 3 * S);
                return y + ts.Height + 4 * S;
            }
        }
        public static RectangleF Pill(Graphics g, string text, float cx, float y, Color c, bool button = false)   /* button: something to press, with a button's corner */
        {
            var f = Draw.fBtn; var s = g.MeasureString(text, f); var r = new RectangleF(cx - s.Width / 2 - 14 * S, y, s.Width + 28 * S, s.Height + 6 * S);
            Theme.Fill(g, r, button ? Kit.RSm * S : r.Height / 2, FillOf(c)); using (var w = new SolidBrush(OnFill(c))) g.DrawString(text, f, w, r.X + 14 * S, r.Y + 3 * S);
            return r;
        }
        public static void Tick(Graphics g, RectangleF r, Color c)
        {
            using (var b = new SolidBrush(FillOf(c))) g.FillEllipse(b, r);
            using (var p = new Pen(OnFill(c), Math.Max(1.6f, r.Width / 8)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(p, new[] { new PointF(r.X + r.Width * 0.27f, r.Y + r.Height * 0.52f), new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * 0.68f), new PointF(r.X + r.Width * 0.74f, r.Y + r.Height * 0.36f) });
        }
        // a verdict mark: 0 tick (green), 1 "!" (amber), 2 cross (red) - drawn, the fonts lack the symbols
        public static void Mark(Graphics g, RectangleF r, int kind)
        {
            var mc = kind == 0 ? Green : kind == 1 ? Amber : Down;
            using (var b = new SolidBrush(FillOf(mc))) g.FillEllipse(b, r);
            using (var p = new Pen(OnFill(mc), Math.Max(1.6f, r.Width / 8)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                if (kind == 0) g.DrawLines(p, new[] { new PointF(r.X + r.Width * 0.27f, r.Y + r.Height * 0.52f), new PointF(r.X + r.Width * 0.44f, r.Y + r.Height * 0.68f), new PointF(r.X + r.Width * 0.74f, r.Y + r.Height * 0.36f) });
                else if (kind == 1) { g.DrawLine(p, r.X + r.Width / 2, r.Y + r.Height * 0.25f, r.X + r.Width / 2, r.Y + r.Height * 0.55f); g.DrawLine(p, r.X + r.Width / 2, r.Y + r.Height * 0.74f, r.X + r.Width / 2, r.Y + r.Height * 0.76f); }
                else { g.DrawLine(p, r.X + r.Width * 0.32f, r.Y + r.Height * 0.32f, r.X + r.Width * 0.68f, r.Y + r.Height * 0.68f); g.DrawLine(p, r.X + r.Width * 0.68f, r.Y + r.Height * 0.32f, r.X + r.Width * 0.32f, r.Y + r.Height * 0.68f); }
            }
        }
        // a score ring: 0-100, green / amber / red by the score, the number in the middle
        public static void Ring(Graphics g, RectangleF r, int score)
        {
            float t = r.Width / 10; var rr = new RectangleF(r.X + t / 2, r.Y + t / 2, r.Width - t, r.Height - t);
            using (var p = new Pen(Line2, t)) g.DrawEllipse(p, rr);
            if (score >= 0) using (var p = new Pen(score >= 80 ? Green : score >= 55 ? Amber : Down, t) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(p, rr, -90, 360f * score / 100);
            string n = score >= 0 ? score.ToString(CultureInfo.CurrentCulture) : "-";
            using (var f = new Font(Draw.UiFamilyName(), r.Width * 0.3f, FontStyle.Bold, GraphicsUnit.Pixel)) using (var b = new SolidBrush(Head)) using (var m = new SolidBrush(Muted))
            {
                var ns = g.MeasureString(n, f); g.DrawString(n, f, b, r.X + (r.Width - ns.Width) / 2, r.Y + r.Height / 2 - ns.Height * 0.62f);
                var os = g.MeasureString(L.T("out of 100"), Small); g.DrawString(L.T("out of 100"), Small, m, r.X + (r.Width - os.Width) / 2, r.Y + r.Height / 2 + ns.Height * 0.28f);
            }
        }
        // a line chart of one series (NaN gaps skipped), optionally filled under; scaled to its own range
        public static void Spark(Graphics g, RectangleF r, IList<double> v, Color c, bool fill)
        {
            var pts = new List<PointF>(); var ok = v.Where(z => !double.IsNaN(z)).ToList(); if (ok.Count < 2) return;
            double lo = ok.Min(), hi = ok.Max(); if (hi - lo < 1e-9) { hi = lo + 1; lo -= 1; }
            for (int i = 0; i < v.Count; i++) if (!double.IsNaN(v[i])) pts.Add(new PointF(r.X + r.Width * i / Math.Max(1, v.Count - 1), (float)(r.Bottom - (v[i] - lo) / (hi - lo) * r.Height)));
            if (fill) { var poly = new List<PointF>(pts) { new PointF(pts[pts.Count - 1].X, r.Bottom), new PointF(pts[0].X, r.Bottom) }; using (var b = new SolidBrush(Color.FromArgb(28, c))) g.FillPolygon(b, poly.ToArray()); }
            using (var p = new Pen(c, 2 * S) { LineJoin = LineJoin.Round }) g.DrawLines(p, pts.ToArray());
        }
        // "▲ 0.42%" / "▼ 0.12%" / "● 0.00%", in the up / down / flat colours (words for screen readers come from the caller)
        public static void Change(Graphics g, double pct, Font f, float rightX, float y, string fmt)
        {
            string t = double.IsNaN(pct) ? "-" : (pct > 0.005 ? "▲ " : pct < -0.005 ? "▼ " : "● ") + Math.Abs(pct).ToString(fmt ?? "0.00", CultureInfo.CurrentCulture) + "%";
            var s = g.MeasureString(t, f); using (var b = new SolidBrush(double.IsNaN(pct) ? Muted : pct > 0.005 ? Up : pct < -0.005 ? Down : Muted)) g.DrawString(t, f, b, rightX - s.Width, y);
        }

        // a flat weather glyph from the forecast's code (no emoji on the newspaper pages): sun, cloud, rain, snow, storm, fog
        public static void WeatherGlyph(Graphics g, int code, RectangleF r) { WeatherGlyph(g, code, r, true); }
        // day = false: a moon where the sun would be (24 Nov - a clear night showed a sun)
        public static void WeatherGlyph(Graphics g, int code, RectangleF r, bool day)
        {
            float u = r.Width / 64f; bool sun = code == 0 || code == 1 || code == 2, cloud = code != 0, rain = (code >= 51 && code <= 67) || (code >= 80 && code <= 82) || code >= 95, snow = (code >= 71 && code <= 77) || code == 85 || code == 86;
            if (sun && day) using (var b = new SolidBrush(C("#F5B82E"))) g.FillEllipse(b, r.X + (cloud ? 8 : 14) * u, r.Y + (cloud ? 6 : 12) * u, (cloud ? 26 : 36) * u, (cloud ? 26 : 36) * u);
            if (sun && !day)
            {
                // a crescent: a pale disc with a second disc cut out of it
                float d = (cloud ? 26 : 36) * u; var mr = new RectangleF(r.X + (cloud ? 8 : 14) * u, r.Y + (cloud ? 6 : 12) * u, d, d);
                using (var gp = new GraphicsPath()) using (var cut = new GraphicsPath()) using (var b = new SolidBrush(C("#8C98A8")))
                {
                    gp.AddEllipse(mr); cut.AddEllipse(mr.X + d * 0.34f, mr.Y - d * 0.12f, d * 0.86f, d * 0.86f);
                    using (var rg = new Region(gp)) { rg.Exclude(cut); g.FillRegion(b, rg); }
                }
            }
            if (cloud && code != 0 && code != 1)
                using (var b = new SolidBrush(C("#DCE5F0"))) using (var p = new Pen(C("#8C98A8"), 1.2f * u))
                using (var gp = new GraphicsPath())
                {
                    gp.AddEllipse(r.X + 12 * u, r.Y + 20 * u, 22 * u, 20 * u); gp.AddEllipse(r.X + 24 * u, r.Y + 12 * u, 26 * u, 26 * u); gp.AddEllipse(r.X + 40 * u, r.Y + 22 * u, 18 * u, 18 * u); gp.AddRectangle(new RectangleF(r.X + 22 * u, r.Y + 28 * u, 28 * u, 12 * u));
                    g.FillPath(b, gp);
                }
            if (rain) using (var p = new Pen(C("#1F6FEB"), 3 * u) { StartCap = LineCap.Round, EndCap = LineCap.Round }) foreach (var dx in new[] { 20f, 32f, 44f }) g.DrawLine(p, r.X + dx * u, r.Y + 46 * u, r.X + (dx - 4) * u, r.Y + 56 * u);
            if (snow) using (var b = new SolidBrush(C("#9CC2FF"))) foreach (var dx in new[] { 18f, 30f, 42f }) g.FillEllipse(b, r.X + dx * u, r.Y + 48 * u, 6 * u, 6 * u);
            if (code >= 95) using (var b = new SolidBrush(C("#F2CC60"))) g.FillPolygon(b, new[] { new PointF(r.X + 34 * u, r.Y + 40 * u), new PointF(r.X + 26 * u, r.Y + 54 * u), new PointF(r.X + 33 * u, r.Y + 54 * u), new PointF(r.X + 28 * u, r.Y + 64 * u), new PointF(r.X + 42 * u, r.Y + 48 * u), new PointF(r.X + 35 * u, r.Y + 48 * u) });
            if (code == 45 || code == 48) using (var p = new Pen(C("#AEB8C2"), 3 * u)) foreach (var dy in new[] { 46f, 52f, 58f }) g.DrawLine(p, r.X + 14 * u, r.Y + dy * u, r.X + 52 * u, r.Y + dy * u);
        }

        // ---------- the check strip under every tab: STREAM CHECK / LINE CHECK, the verdict, the main tip, a button, Details
        public sealed class StripHits { public RectangleF Button, Details; }
        public static float Strip(Graphics g, float x, float y, float w, string label, bool line, string verdict, string sub, string tip, string button, int lv, out StripHits hits)
        {
            Fonts(); hits = new StripHits(); float h = 84 * S; var r = new RectangleF(x, y, w, h);
            {
                // the app look (mockup): a card - a level dot, the answer in big type, one line under it, the button on the right
                Kit.Box(g, r, 14 * S);
                var bs0 = g.MeasureString(button, Draw.fBtn); var br0 = new RectangleF(r.Right - 20 * S - bs0.Width - 28 * S, r.Y + (h - 38 * S) / 2, bs0.Width + 28 * S, 38 * S);
                Theme.Fill(g, br0, 10 * S, Theme.Card); Theme.Stroke(g, br0, 10 * S, Theme.Line, 1);
                using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString(button, Draw.fBtn, bb, br0.X + 14 * S, br0.Y + (38 * S - bs0.Height) / 2); hits.Button = br0;
                var dl0 = L.T("Details") + " ›"; var dz0 = g.MeasureString(dl0, Draw.fSmall); hits.Details = new RectangleF(br0.X - dz0.Width - 18 * S, br0.Y, dz0.Width + 8 * S, br0.Height);
                float tx0 = r.X + 40 * S, tw0 = hits.Details.X - tx0 - 12 * S;
                if (tw0 < 160 * S) { hits.Details = RectangleF.Empty; tw0 = br0.X - tx0 - 12 * S; }   /* review L-6: narrow - the answer keeps its room, Details goes */
                else using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(dl0, Draw.fSmall, lb, hits.Details.X + 4 * S, br0.Y + (br0.Height - dz0.Height) / 2);
                tw0 = Math.Max(40 * S, tw0);
                Draw.LvDot(g, lv < 0 || lv > 2 ? 3 : lv, r.X + 20 * S, r.Y + 24 * S, 9 * S, 9 * S);
                using (var ib = new SolidBrush(Theme.Ink)) using (var sb = new SolidBrush(Theme.Sub)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                {
                    g.DrawString(verdict, Draw.fBig, ib, new RectangleF(tx0, r.Y + 14 * S, tw0, 30 * S), nf);
                    g.DrawString((string.IsNullOrEmpty(label) ? "" : Kit.Sent(label) + "  ·  ") + sub + (string.IsNullOrEmpty(tip) ? "" : "  ·  " + tip), Draw.fSmall, sb, new RectangleF(tx0, r.Y + 48 * S, tw0, 20 * S), nf);   /* review L-6: which check this is */
                }
                return y + h + 14 * S;
            }
        }
    }
}
