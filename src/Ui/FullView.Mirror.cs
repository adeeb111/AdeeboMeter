// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "mirror the new pages in Arabic too"): a page painted with left-to-right coordinates, turned round for a
    // right-to-left language in one place instead of in every line.
    //   MirPaint - the page's shapes (cards, bars, rings, lines, icons) are drawn through a flipped transform
    //   Txt      - text never flips: it is drawn unflipped where the flipped layout puts it, right-aligned; right-to-left only
    //              when it has Arabic in it (tool output stays English)
    //   Img      - pictures never flip (the world map, an app's icon)
    //   Act/Hint - the click areas a page registers while it paints mirrored are mirrored the same way
    // In every other language MirPaint just paints and Txt / Img are g.DrawString / g.DrawImage.
    sealed partial class FullView
    {
        Graphics mirG; Control mirOf; float mirW;

        void MirPaint(Graphics g, Control c, Action paint)
        {
            if (!L.IsRtl) { paint(); return; }
            mirW = c.ClientSize.Width; mirOf = c; mirG = g;
            var st = g.Save();
            try { g.TranslateTransform(mirW, 0); g.ScaleTransform(-1, 1); paint(); }
            finally { g.Restore(st); mirG = null; mirOf = null; }
        }
        // a click area registered while its page paints mirrored (Act, Hint)
        RectangleF MirRect(Control c, RectangleF r) { return c != null && c == mirOf ? new RectangleF(mirW - r.Right, r.Y, r.Width, r.Height) : r; }

        // ---------- text
        void Txt(Graphics g, string s, Font f, Brush b, float x, float y)
        {
            if (g != mirG) { g.DrawString(s, f, b, x, y); return; }
            TxtAt(g, s, f, b, x, y, null);
        }
        void Txt(Graphics g, string s, Font f, Brush b, PointF p) { Txt(g, s, f, b, p.X, p.Y); }
        void Txt(Graphics g, string s, Font f, Brush b, float x, float y, StringFormat fmt)
        {
            if (g != mirG) { g.DrawString(s, f, b, x, y, fmt); return; }
            TxtAt(g, s, f, b, x, y, fmt);
        }
        void Txt(Graphics g, string s, Font f, Brush b, PointF p, StringFormat fmt) { Txt(g, s, f, b, p.X, p.Y, fmt); }
        void Txt(Graphics g, string s, Font f, Brush b, RectangleF r)
        {
            if (g != mirG) { g.DrawString(s, f, b, r); return; }
            TxtIn(g, s, f, b, r, null);
        }
        void Txt(Graphics g, string s, Font f, Brush b, RectangleF r, StringFormat fmt)
        {
            if (g != mirG) { g.DrawString(s, f, b, r, fmt); return; }
            TxtIn(g, s, f, b, r, fmt);
        }
        // text placed at a point: it ran from x to the right; mirrored it ends at x's mirror and runs to the left. A wide box
        // ending there, right-aligned, never wraps it (a point never did)
        static readonly StringFormat mirSfRtl = new StringFormat(StringFormatFlags.DirectionRightToLeft | StringFormatFlags.NoWrap | StringFormatFlags.NoClip) { Alignment = StringAlignment.Near };
        static readonly StringFormat mirSfLtr = new StringFormat(StringFormatFlags.NoWrap | StringFormatFlags.NoClip) { Alignment = StringAlignment.Far };
        void TxtAt(Graphics g, string s, Font f, Brush b, float x, float y, StringFormat fmt)
        {
            var al = fmt != null ? fmt.Alignment : StringAlignment.Near;
            /* 21 Dec review: left-aligned text (most of it) needs no measuring - its mirrored right edge is where it started */
            float w = al == StringAlignment.Near ? 0 : g.MeasureString(s ?? "", f).Width, h = f.GetHeight(g) * Math.Max(1, (s ?? "").Split('\n').Length) + 4;
            float left = al == StringAlignment.Center ? x - w / 2 : al == StringAlignment.Far ? x - w : x;   /* where the text sat, left to right */
            float top = fmt != null && fmt.LineAlignment == StringAlignment.Center ? y - h / 2 : fmt != null && fmt.LineAlignment == StringAlignment.Far ? y - h : y;
            var sr = MirScreen(g, new RectangleF(left, top, w, h));
            var box = new RectangleF(sr.Right - w - 4000, sr.Y, w + 4000, sr.Height);
            s = Arrows(s); bool rtl = Rtl(s);
            var sf = rtl ? mirSfRtl : mirSfLtr; Unflipped(g, () => g.DrawString(s, f, b, box, sf));   /* two kept formats, not one per text (painting is on the window's thread only) */
        }
        // text in a box: the box mirrored; right-to-left turns Near into the right edge, so the alignment stays as it was
        void TxtIn(Graphics g, string s, Font f, Brush b, RectangleF r, StringFormat fmt)
        {
            var sr = MirScreen(g, r); s = Arrows(s);
            using (var sf = fmt != null ? (StringFormat)fmt.Clone() : new StringFormat())
            {
                if (Rtl(s)) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
                else sf.Alignment = sf.Alignment == StringAlignment.Near ? StringAlignment.Far : sf.Alignment == StringAlignment.Far ? StringAlignment.Near : sf.Alignment;   /* English (tool output) keeps its own direction, set against the other edge */
                Unflipped(g, () => g.DrawString(s, f, b, sr, sf));
            }
        }

        // text with an Arabic letter in it reads right to left; English and numbers keep left to right, so "it." doesn't become ".it"
        static bool Rtl(string s)
        {
            if (s == null) return false;
            foreach (char ch in s) if (ch >= '\u0590' && ch <= '\u08FF' || ch >= '\uFB1D' && ch <= '\uFEFC') return true;
            return false;
        }

        // arrows point the way the page reads: -> becomes <- (an arrow keeps its shape in right-to-left text); in text with no
        // Arabic, the angle quotes turn too (Arabic text turns them itself)
        static string Arrows(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            bool rtl = Rtl(s); var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] == '\u2192') c[i] = '\u2190'; else if (c[i] == '\u2190') c[i] = '\u2192';
                else if (!rtl && c[i] == '\u203A') c[i] = '\u2039'; else if (!rtl && c[i] == '\u2039') c[i] = '\u203A';
            }
            return new string(c);
        }

        // self-test: a box and its click area drawn through the mirror land on the other side; text is not flipped
        internal List<string> MirTest()
        {
            var bad = new List<string>();
            using (var c = new DB { Width = 200, Height = 60 }) using (var bmp = new Bitmap(200, 60)) using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White); Action hit = delegate { };
                MirPaint(g, c, () => { g.FillRectangle(Brushes.Black, 10, 10, 20, 10); Act(c, new RectangleF(10, 10, 20, 10), hit); });
                if (L.IsRtl)
                {
                    if (bmp.GetPixel(175, 15).R > 50 || bmp.GetPixel(15, 15).R < 200) bad.Add("the box wasn't drawn on the other side");
                    List<KeyValuePair<RectangleF, Action>> l; if (!acts.TryGetValue(c, out l) || !l.Any(kv => kv.Value == hit && Math.Abs(kv.Key.X - 170) < 0.5f)) bad.Add("the click area wasn't mirrored with it");
                }
                else if (bmp.GetPixel(15, 15).R > 50) bad.Add("mirrored in English");
                if (mirG != null) bad.Add("still drawing mirrored after the page");
                acts.Remove(c); actAcc.Remove(c);
            }
            if (!Rtl("\u0645\u0631\u062d\u0628\u0627") || Rtl("DUMeter.exe.")) bad.Add("Arabic text not told from English");
            if (Arrows("\u2192 go") != "\u2190 go" || Arrows("All apps \u203A") != "All apps \u2039") bad.Add("arrows not turned");
            return bad;
        }

        // ---------- pictures
        void Img(Graphics g, Image im, Rectangle r) { if (g != mirG) { g.DrawImage(im, r); return; } var sr = MirScreen(g, r); Unflipped(g, () => g.DrawImage(im, Rectangle.Round(sr))); }
        void Img(Graphics g, Image im, RectangleF r) { if (g != mirG) { g.DrawImage(im, r); return; } var sr = MirScreen(g, r); Unflipped(g, () => g.DrawImage(im, sr)); }
        void Img(Graphics g, Image im, float x, float y, float w, float h) { Img(g, im, new RectangleF(x, y, w, h)); }

        // ---------- icons: a shield or a clock is the same in both directions - drawn unflipped where the layout puts it;
        //            go and back point the way the page reads, so they turn with it
        void Ico(Graphics g, string name, RectangleF r, Color c) { if (g != mirG || name == "go" || name == "back") { Kit.Icon(g, name, r, c); return; } var sr = MirScreen(g, r); Unflipped(g, () => Kit.Icon(g, name, sr, c)); }
        void Gly(Graphics g, string key, RectangleF r, Color c) { if (g != mirG) { Glyphs.Draw(g, key, r, c); return; } var sr = MirScreen(g, r); Unflipped(g, () => Glyphs.Draw(g, key, sr, c)); }

        // where a rectangle of the page lands on the screen (through the scroll and the flip)
        static RectangleF MirScreen(Graphics g, RectangleF r)
        {
            var pts = new[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Bottom) };
            using (var m = g.Transform) m.TransformPoints(pts);
            return RectangleF.FromLTRB(Math.Min(pts[0].X, pts[1].X), Math.Min(pts[0].Y, pts[1].Y), Math.Max(pts[0].X, pts[1].X), Math.Max(pts[0].Y, pts[1].Y));
        }
        static void Unflipped(Graphics g, Action draw)
        {
            var st = g.Save();
            try { g.ResetTransform(); draw(); } finally { g.Restore(st); }
        }
    }
}
