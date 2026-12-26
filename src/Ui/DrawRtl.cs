// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System.Drawing;

namespace AdeeboMeter
{
    // 26 Dec: on a page painted left to right, a sentence with Arabic in it still reads right to left - drawn plainly, a number, a
    // name or the full stop landed at the wrong end. It keeps the place it had: the same left edge, centre or right edge.
    // In every other language, and for text with no Arabic, these are g.DrawString
    static partial class Draw
    {
        static bool Turned(string s, StringFormat f)
        {
            if (!L.IsRtl || s == null || f != null && (f.FormatFlags & StringFormatFlags.DirectionRightToLeft) != 0) return false;
            foreach (char c in s) if (c >= '\u0600' && c <= '\u08ff' || c >= '\ufb50' && c <= '\ufefc') return true;
            return false;
        }
        static StringFormat Turn(StringFormat f)
        {
            var n = f == null ? new StringFormat() : (StringFormat)f.Clone(); n.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            n.Alignment = n.Alignment == StringAlignment.Near ? StringAlignment.Far : n.Alignment == StringAlignment.Far ? StringAlignment.Near : n.Alignment; return n;
        }
        public static void Str(Graphics g, string s, Font f, Brush b, float x, float y) { Str(g, s, f, b, x, y, null); }
        public static void Str(Graphics g, string s, Font f, Brush b, PointF p) { Str(g, s, f, b, p.X, p.Y, null); }
        public static void Str(Graphics g, string s, Font f, Brush b, PointF p, StringFormat sf) { Str(g, s, f, b, p.X, p.Y, sf); }
        public static void Str(Graphics g, string s, Font f, Brush b, float x, float y, StringFormat sf)
        {
            if (!Turned(s, sf)) { if (sf == null) g.DrawString(s, f, b, x, y); else g.DrawString(s, f, b, x, y, sf); return; }
            using (var n = Turn(sf))
            {
                n.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip; var a = sf == null ? StringAlignment.Near : sf.Alignment; var v = n.LineAlignment;
                const float wide = 4000; float left = a == StringAlignment.Near ? x : a == StringAlignment.Center ? x - wide / 2 : x - wide, top = v == StringAlignment.Near ? y : v == StringAlignment.Center ? y - wide / 2 : y - wide;
                g.DrawString(s, f, b, new RectangleF(left, top, wide, wide), n);   /* a point has no box: a wide one with the same edge there */
            }
        }
        public static void Str(Graphics g, string s, Font f, Brush b, RectangleF r) { Str(g, s, f, b, r, null); }
        public static void Str(Graphics g, string s, Font f, Brush b, RectangleF r, StringFormat sf)
        {
            if (!Turned(s, sf)) { if (sf == null) g.DrawString(s, f, b, r); else g.DrawString(s, f, b, r, sf); return; }
            using (var n = Turn(sf)) g.DrawString(s, f, b, r, n);
        }
    }
}
