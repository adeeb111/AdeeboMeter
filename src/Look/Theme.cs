// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== drawing
    static partial class Theme
    {
        // Colour tokens. Light and dark follow Windows' own "app mode" setting and switch live.
        public static bool Dark;
        public static Color Ink, Muted, Sub, Line, Line2, Track, Soft, Card, Bg, Rail, UpText, BlueSoft, BlueDark, RowNew, RowGone, RowSel, RowHot, Grey;
        // declared before the colours below: static fields start in the order they're written, and C() needs this one
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Color> parsed = new System.Collections.Concurrent.ConcurrentDictionary<string, Color>(StringComparer.Ordinal);
        // 23 Nov polish: the website's colours - the faceplate blue, and the logo's three arcs as the status colours (deeper on light)
        public static Color Blue = C("#1155E0"), BlueHot = C("#0E47BD"); public static readonly Color Orange = C("#E36209"); public static Color Green = C("#1F9E6B"), Amber = C("#B7791F"), Red = C("#D9473A");
        static readonly Color[] lvText = new Color[4], lvSoft = new Color[4];
        static Theme() { Apply(false); }
        // bug-hunt L-261: each hex is parsed once - paints call this often
        public static Color C(string h) { if (h == null) return ColorTranslator.FromHtml(h); return parsed.GetOrAdd(h, x => ColorTranslator.FromHtml(x)); }
        // the themes past Light and Dark (ForceTheme 2, 3, ...): name -> bg, card, soft, line, line2, track, ink, muted, sub, rail,
        // blueSoft, blueDark, accent, rowSel, rowHot, grey, upText, ok/warn/bad text, ok/warn/bad wash
        public static readonly string[] Palettes = { "neon", "midnight", "sunset", "mint" };
        public static readonly string[] PaletteNames = { "Neon", "Midnight", "Sunset", "Mint" };
        public static readonly bool[] PaletteDark = { true, true, true, false };
        public static readonly Dictionary<string, string[]> PaletteColors = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "neon", new[] { "#07080D", "#10121A", "#161925", "#262B3D", "#1A1E2B", "#222739", "#EEF4FF", "#9AA2BA", "#C9D0E0", "#323A52", "#0C2A33", "#7FF7FF", "#00E5FF", "#0F2A36", "#141826", "#4C536C", "#FF9EF0", "#5CFFB0", "#FFE066", "#FF7A99", "#0D2A1E", "#2D2709", "#331421" } },
            { "midnight", new[] { "#08142B", "#0E1F3D", "#12264A", "#22396A", "#162B52", "#1C3360", "#E8F1FF", "#9DB0CF", "#C6D5EE", "#2C4878", "#10355A", "#8AF0DD", "#3DE0C2", "#133158", "#11264A", "#4A6290", "#FFC38A", "#7EE8B0", "#F5D06A", "#FF9A9A", "#0F3326", "#3A3112", "#3D1C26" } },
            { "sunset", new[] { "#1A1016", "#241720", "#2C1C27", "#43303B", "#301F2A", "#3A2531", "#FBEFF2", "#C9AEBA", "#EBD2DC", "#563846", "#3E2230", "#FFC2A3", "#FF7A59", "#3A2030", "#2A1A24", "#6B4C5A", "#FFD27A", "#86E5A6", "#FFD36E", "#FF9C9C", "#16301F", "#3A2F12", "#43191F" } },
            { "mint", new[] { "#EEF7F4", "#FFFFFF", "#F2FAF7", "#CBE3DA", "#E4F2ED", "#DDEFE8", "#14302A", "#4F6A62", "#2F4C45", "#B2D1C6", "#E0F5EE", "#0B6E58", "#0E9C78", "#DDF3EC", "#F5FBF9", "#9FBAB1", "#9A4A00", "#116329", "#7D4E00", "#B42318", "#DAFBE1", "#FFF8C5", "#FFEBE9" } }
        };
        public static string Palette = "standard";
        // text on the main accent: white on deep blues, near-black on Neon's cyan and Midnight's aqua
        public static Color OnBlue { get { return OnColor(Blue); } }
        // series colours (5 Dec, My Internet): one per top app - never green, amber or red, which mean OK / look / problem everywhere.
        // A touch lighter on dark themes so a thin line still stands out on the dark card.
        // fixed, not from the palette: a palette's own accent can be green (Mint) or coral (Sunset) - review 5 Dec. Blue, violet,
        // petrol and magenta stay clear of every palette's OK / look / problem colours
        static readonly Color[] series = { C("#2F6FE4"), C("#7B5BE6"), C("#0E7490"), C("#C2417B") };
        public static Color Series(int i)
        {
            if (i < 0 || i >= series.Length) return Grey;
            return Dark ? Kit.Mix(series[i], Color.White, 0.25f) : series[i];
        }
        // AM-CG-198: Mint's white-on-green was 3.47:1 - choose the foreground by computed contrast
        // round 6 H6-ML3: the accent used as text - itself where it reads at 4.5:1 on a card, otherwise moved toward the text colour
        // step by step until it does (Mint's green and the dark theme's blue were 3.5-3.7:1)
        public static double Ratio(Color a, Color b) { Func<double, double> lin = c => { c /= 255; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }; Func<Color, double> L = x => 0.2126 * lin(x.R) + 0.7152 * lin(x.G) + 0.0722 * lin(x.B); double la = L(a), lb = L(b); return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05); }
        // hunters13 display ML-5: the download colour as a line or a bar - itself where it shows at 3:1 on the card, the graph's panel
        // and the empty track, otherwise moved toward the text colour until it does (raw blue was 2.3-2.8:1 in the dark theme)
        public static Color BlueLine { get { var c = Blue; for (int i = 1; i <= 10 && (Ratio(c, Card) < 3 || Ratio(c, Soft) < 3 || Ratio(c, Track) < 3); i++) c = Kit.Mix(Blue, Ink, i * 0.1f); return c; } }
        public static Color BlueText { get { var c = Blue; for (int i = 1; i <= 10 && (Ratio(c, Card) < 4.5 || Ratio(c, BlueSoft) < 4.5); i++) c = Kit.Mix(Blue, Ink, i * 0.1f); return c; } }
        public static Color OnColor(Color bg)
        {
            Func<double, double> lin = c => { c /= 255; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); };
            double L = 0.2126 * lin(bg.R) + 0.7152 * lin(bg.G) + 0.0722 * lin(bg.B); var dark = C("#06121A"); double Ld = 0.2126 * lin(dark.R) + 0.7152 * lin(dark.G) + 0.0722 * lin(dark.B);
            return 1.05 / (L + 0.05) >= (L + 0.05) / (Ld + 0.05) ? Color.White : dark;
        }
        // AM-CG-204: a change from one contrast theme to another (still high contrast) re-applies too
        public static string AppliedSig = "";
        public static string ContrastSig() { return SystemColors.Window.ToArgb() + "|" + SystemColors.WindowText.ToArgb() + "|" + SystemColors.Highlight.ToArgb() + "|" + SystemColors.HighlightText.ToArgb() + "|" + SystemColors.HotTrack.ToArgb(); }
        public static bool ContrastChanged() { return System.Windows.Forms.SystemInformation.HighContrast != AppliedContrast || (System.Windows.Forms.SystemInformation.HighContrast && ContrastSig() != AppliedSig); }
        public static bool AppliedContrast;   /* the high-contrast state the colours were made for (a change re-applies them) */
        public static void Apply(bool dark)
        {
            Dark = dark; AppliedContrast = SystemInformation.HighContrast; AppliedSig = ContrastSig();
            if (!dark)
            {
                Ink = C("#16191E"); Muted = C("#5A6270"); Sub = C("#4B5360"); Line = C("#DDE1E7"); Line2 = C("#EEF0F3"); Track = C("#E6E9ED"); Soft = C("#F1F3F6");
                Card = C("#FFFFFF"); Bg = C("#EDF0F4"); Rail = C("#C9CED6"); UpText = C("#9A4A00"); BlueSoft = C("#EAF0FD"); BlueDark = C("#0D47BD");
                RowNew = C("#E6F4EC"); RowGone = C("#FCEBE8"); RowSel = C("#E8EEFC"); RowHot = C("#F6F8FB"); Grey = C("#B3B9C2");
                lvText[0] = C("#17794F"); lvText[1] = C("#875A00"); lvText[2] = C("#B42318");
                // the light level-text colours are a step darker than the website's (#17794F / #875A00 / #B42318): small text on
                // Windows needs 5:1 or more, the website draws them larger (review L-10, kept on purpose)
                lvSoft[0] = C("#E6F4EC"); lvSoft[1] = C("#FCF1DC"); lvSoft[2] = C("#FCEBE8");
                Green = C("#1F9E6B"); Amber = C("#B7791F"); Red = C("#D9473A");
            }
            else
            {
                // graphite, not navy (23 Nov): the website's dark
                Ink = C("#EEF1F5"); Muted = C("#858E9B");   /* a touch lighter than the website's #7E8794: that was 4.3:1 on a soft tile */ Sub = C("#A9B1BD"); Line = C("#2A2F37"); Line2 = C("#20242A"); Track = C("#2A2F37"); Soft = C("#20242A");
                // review 24 Nov (design ML-4 / L-10), kept on purpose: dark link text is #9CB9FA here, #5B91F7 on the website. Windows
                // draws text thinner than a browser, so the app's links take the lighter blue (8.8:1 on the card); the website's
                // value also serves as a button fill, where a lighter blue would fail under white text.
                Card = C("#181B20"); Bg = C("#0E1013"); Rail = C("#3A3F47"); UpText = C("#F0A060"); BlueSoft = C("#16233D"); BlueDark = C("#9CB9FA");
                RowNew = C("#14271F"); RowGone = C("#3A1E1C"); RowSel = C("#1C2638"); RowHot = C("#1C1F24"); Grey = C("#4A5058");
                lvText[0] = C("#5EF2B0"); lvText[1] = C("#FCD34D"); lvText[2] = C("#FF7A6B");
                lvSoft[0] = C("#14271F"); lvSoft[1] = C("#3A2E14"); lvSoft[2] = C("#3A1E1C");
                Green = C("#5EF2B0"); Amber = C("#FCD34D"); Red = C("#FF7A6B");   /* the logo's gauge colours, as on the website and phone */
            }
            Blue = C("#1155E0"); BlueHot = C("#0D47BD"); Palette = "standard";
            // 1.1.5 themes on top of Light / Dark: their own background, cards, lines and main accent. Green, amber and red
            // keep their meaning in every one (only their shades move), and the text stays readable (self-tested).
            string pal = Program.ForceTheme >= 2 && Program.ForceTheme < Palettes.Length + 2 ? Palettes[Program.ForceTheme - 2] : "standard";
            string[] v; if (pal != "standard" && PaletteColors.TryGetValue(pal, out v) && Program.WantDark() == dark)
            {
                Palette = pal;
                Bg = C(v[0]); Card = C(v[1]); Soft = C(v[2]); Line = C(v[3]); Line2 = C(v[4]); Track = C(v[5]); Ink = C(v[6]); Muted = C(v[7]); Sub = C(v[8]); Rail = C(v[9]);
                BlueSoft = C(v[10]); BlueDark = C(v[11]); Blue = C(v[12]); BlueHot = Kit.Mix(Blue, dark ? Color.White : Color.Black, 0.15f); RowSel = C(v[13]); RowHot = C(v[14]); Grey = C(v[15]); UpText = C(v[16]);
                lvText[0] = C(v[17]); lvText[1] = C(v[18]); lvText[2] = C(v[19]); lvSoft[0] = C(v[20]); lvSoft[1] = C(v[21]); lvSoft[2] = C(v[22]);
                RowNew = lvSoft[0]; RowGone = lvSoft[2];
            }
            lvText[3] = Muted; lvSoft[3] = Line2;
            // Windows High Contrast: the user's own colours for text, background and lines (levels keep their hue, text the
            // system's) - so nothing becomes unreadable on a black-on-yellow or white-on-black theme
            if (SystemInformation.HighContrast)
            {
                Ink = Sub = SystemColors.WindowText; Muted = SystemColors.GrayText; Card = Soft = RowHot = SystemColors.Window; Bg = SystemColors.Control;
                Line = Line2 = Rail = Track = SystemColors.WindowFrame; RowSel = SystemColors.Highlight; BlueDark = SystemColors.HotTrack; BlueSoft = SystemColors.Window;   /* tinted panels: the window colour, so their text stays readable */
                for (int i = 0; i < 4; i++) { lvText[i] = SystemColors.WindowText; lvSoft[i] = SystemColors.Window; }
            }
        }
        public static bool HighContrast { get { return SystemInformation.HighContrast; } }
        // 25 Dec (the new look): what a page is painted on. Cards sit on it one step lighter, without outlines - it was a panel in a
        // panel in a window, every card outlined
        public static Color Page { get { return Bg; } }
        public static Color Lv(int l) { return l == 2 ? Red : l == 1 ? Amber : l == 0 ? Green : Grey; }
        public static Color LvText(int l) { return lvText[l < 0 || l > 3 ? 3 : l]; }
        public static Color LvSoft(int l) { return lvSoft[l < 0 || l > 3 ? 3 : l]; }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = Math.Max(1, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        // 28 Nov (perf): a card outside what's being painted - scrolled away, or outside a partial repaint - costs nothing.
        // The rounded fill was the biggest cost on most pages (45% of a draw on What's wrong?, 35% on Learn), mostly for cards nobody could see.
        public static void Fill(Graphics g, RectangleF r, float rad, Color c) { if (Kit.BadRect(r) || float.IsNaN(rad) || !g.IsVisible(r)) return; using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        // 25 Dec: a card is its fill - the hairline around big boxes is left out here, once, for every page (high contrast keeps it;
        // buttons, chips and boxes to type in keep theirs)
        static bool CardEdge(RectangleF r, float rad, Color c, float w) { return w <= 1 && rad >= 9 * Draw.S && r.Height >= 46 * Draw.S && !HighContrast && (c.ToArgb() == Line.ToArgb() || c.ToArgb() == Line2.ToArgb()); }
        public static void Stroke(Graphics g, RectangleF r, float rad, Color c, float w) { if (CardEdge(r, rad, c, w)) return; if (Kit.BadRect(new RectangleF(r.X, r.Y, Math.Abs(r.Width) + 1, Math.Abs(r.Height) + 1)) || float.IsNaN(rad) || float.IsNaN(w) || float.IsInfinity(w) || w <= 0 || !g.IsVisible(RectangleF.Inflate(r, w + 1, w + 1))) return; using (var p = Round(r, rad)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p); }

        // The AdeeboMeter mark: a gauge (green, amber, red) with its needle, over a three-stop path. Same drawing as docs/img/logo.svg.
        public static void Logo(Graphics g, RectangleF r, bool arrows) { Logo(g, r, arrows, float.NaN, null); }
        // needle: degrees from straight up (- = green side, + = red side; NaN = the drawn 36); glow: 0..1 per dot (the ping)
        public static void Logo(Graphics g, RectangleF r, bool arrows, float needle, float[] glow)
        {
            float k = r.Width / 64f; bool tiny = r.Width < 24;
            Func<float, float> X = delegate(float v) { return r.X + v * k; };
            Func<float, float> Y = delegate(float v) { return r.Y + v * k; };
            Fill(g, new RectangleF(X(4), Y(4), 56 * k, 56 * k), 14 * k, C("#1155E0"));
            float w = (tiny ? 6.5f : 5f) * k;
            var arc = new RectangleF(X(16), Y(17.6f), 32 * k, 32 * k);
            foreach (var seg in new[] { new { a = 184f, c = "#5EF2B0" }, new { a = 248f, c = "#FCD34D" }, new { a = 312f, c = "#FF7A6B" } })
                using (var p = new Pen(C(seg.c), w)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawArc(p, arc, seg.a, 44); }
            float nx = 40.5f, ny = 21.9f;
            if (!float.IsNaN(needle)) { double a = needle * Math.PI / 180; nx = 32f + (float)(14.46 * Math.Sin(a)); ny = 33.6f - (float)(14.46 * Math.Cos(a)); }
            using (var pn = new Pen(Color.White, (tiny ? 3f : 1.6f) * k)) { pn.StartCap = LineCap.Round; pn.EndCap = LineCap.Round; g.DrawLine(pn, X(32), Y(33.6f), X(nx), Y(ny)); }
            using (var wb = new SolidBrush(Color.White)) { float h = tiny ? 3.4f : 2.6f; g.FillEllipse(wb, X(32 - h), Y(33.6f - h), 2 * h * k, 2 * h * k); }
            if (!tiny) using (var pl = new Pen(Color.White, 0.9f * k)) g.DrawLine(pl, X(18.8f), Y(42.6f), X(45.2f), Y(42.6f));
            using (var db = new SolidBrush(C("#A8F5D4"))) using (var hb = new SolidBrush(Color.White))
            {
                float d = tiny ? 3f : 2.3f; var xs = new[] { 18.8f, 32f, 45.2f };
                for (int i = 0; i < 3; i++) { float gl = glow != null && i < glow.Length ? Math.Max(0, Math.Min(1, glow[i])) : 0, dd = d * (1 + 0.35f * gl); g.FillEllipse(gl > 0.5f ? hb : db, X(xs[i] - dd), Y(42.6f - dd), 2 * dd * k, 2 * dd * k); }
            }
        }
        // Home's gauge (24 Nov mockup): the logo's three arcs without the blue plate, an ink needle that points at the level
        // (0 = the green side, 1 = straight up, 2 = the red side). deg: where the needle is on its way there (Home), else at the level.
        public static void Gauge(Graphics g, RectangleF r, int level) { Gauge(g, r, level, Ink); }
        public static void Gauge(Graphics g, RectangleF r, int level, Color ink, double deg = double.NaN)
        {
            var sm = g.SmoothingMode; g.SmoothingMode = SmoothingMode.AntiAlias;
            float d = Math.Min(r.Width, r.Height * 1.55f), w = d * 0.085f;
            var arc = new RectangleF(r.X + (r.Width - d) / 2 + w, r.Y + w, d - 2 * w, d - 2 * w);
            float cx = arc.X + arc.Width / 2, cy = arc.Y + arc.Height / 2, rad = arc.Width / 2;
            bool unknown = level != 0 && level != 1 && level != 2;   /* 17 Dec: still checking (or not measured) - faded, no needle: never "green" */
            foreach (var seg in new[] { new { a = 184f, c = "#5EF2B0" }, new { a = 248f, c = "#FCD34D" }, new { a = 312f, c = "#FF7A6B" } })
                using (var p = new Pen(unknown ? Color.FromArgb(70, C(seg.c)) : C(seg.c), w)) { p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; g.DrawArc(p, arc, seg.a, 44); }
            if (unknown) { g.SmoothingMode = sm; return; }
            double a = (!double.IsNaN(deg) ? deg : level == 2 ? 48 : level == 1 ? 0 : -48) * Math.PI / 180;
            using (var pn = new Pen(ink, Math.Max(1.5f, d * (ink == Ink ? 0.035f : 0.045f)))) { pn.StartCap = LineCap.Round; pn.EndCap = LineCap.Round; g.DrawLine(pn, cx, cy, cx + (float)(rad * 0.78 * Math.Sin(a)), cy - (float)(rad * 0.78 * Math.Cos(a))); }
            using (var hb = new SolidBrush(ink)) { float h = d * (ink == Ink ? 0.05f : 0.065f); g.FillEllipse(hb, cx - h, cy - h, 2 * h, 2 * h); }
            g.SmoothingMode = sm;
        }
        public static void Pill(Graphics g, string text, Font f, float x, float y, int level, float S)
        {
            var sz = g.MeasureString(text, f);
            Fill(g, new RectangleF(x, y, sz.Width + 8 * S, sz.Height + 1 * S), (sz.Height + S) / 2, LvSoft(level));
            using (var b = new SolidBrush(LvText(level))) g.DrawString(text, f, b, x + 4 * S, y + 0.5f * S);
        }
        public static void Spark(Graphics g, double[] v, RectangleF r, Color c, double cap, bool fill)
        {
            if (v == null || v.Length < 2) return;
            double mx = cap;
            if (mx <= 0) { mx = 1; foreach (var x in v) if (!double.IsNaN(x) && x > mx) mx = x; mx *= 1.15; }
            // AM-CG-205: each run of measured samples is drawn on its own; a missing sample is a gap, never a dip to zero
            var run = new List<PointF>();
            Action flush = () =>
            {
                if (run.Count >= 2)
                {
                    if (fill) { var poly = new List<PointF>(run); poly.Add(new PointF(run[run.Count - 1].X, r.Bottom)); poly.Add(new PointF(run[0].X, r.Bottom)); using (var b = new SolidBrush(Color.FromArgb(56, c))) g.FillPolygon(b, poly.ToArray()); }
                    using (var p = new Pen(c, 1.4f)) g.DrawLines(p, run.ToArray());
                }
                else if (run.Count == 1) using (var b = new SolidBrush(c)) g.FillEllipse(b, run[0].X - 1.2f, run[0].Y - 1.2f, 2.4f, 2.4f);
                run.Clear();
            };
            for (int i = 0; i < v.Length; i++)
            {
                if (double.IsNaN(v[i])) { flush(); continue; }
                double y = Math.Min(1, v[i] / mx);
                run.Add(new PointF(r.X + (float)i / (v.Length - 1) * r.Width, r.Bottom - 1 - (float)y * (r.Height - 2)));
            }
            flush();
        }
    }
}
