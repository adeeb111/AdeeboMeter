// AdeeboMeter's window on Linux - the drawing calls the Windows app's own look (src/Look) makes, done by Skia. Only what that code and
// the pages here use. Measures follow GDI+ (a sixth of an em on each side of a text, the font's line spacing), so the same page
// comes out with the same distances on both systems.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using HarfBuzzSharp;
using SkiaSharp;

namespace System.Drawing.Drawing2D
{
    sealed class AdjustableArrowCap { public readonly float Width, Height; public AdjustableArrowCap(float w, float h, bool filled = true) { Width = w; Height = h; } }   /* an arrow's head, in widths of its line */
    enum SmoothingMode { Default, HighSpeed, HighQuality, None, AntiAlias }
    enum LineCap { Flat, Square, Round }
    enum LineJoin { Miter, Bevel, Round }
    enum DashStyle { Solid, Dash, Dot, DashDot, DashDotDot, Custom }
    enum CombineMode { Replace, Intersect }
    enum FillMode { Alternate, Winding }
    sealed class GraphicsState { internal int N; internal SmoothingMode M; }
    sealed class GraphicsPath : IDisposable
    {
        internal readonly SKPath P = new SKPath { FillType = SKPathFillType.EvenOdd }; bool fresh = true;
        void To(float x, float y) { if (fresh) { P.MoveTo(x, y); fresh = false; } else P.LineTo(x, y); }
        public void StartFigure() { fresh = true; }
        public void CloseFigure() { P.Close(); fresh = true; }
        public void AddArc(float x, float y, float w, float h, float start, float sweep)
        {
            if (Math.Abs(sweep) >= 360) { P.AddOval(new SKRect(x, y, x + w, y + h)); fresh = true; return; }
            P.ArcTo(new SKRect(x, y, x + w, y + h), start, sweep, fresh); fresh = false;
        }
        public void AddArc(RectangleF r, float start, float sweep) { AddArc(r.X, r.Y, r.Width, r.Height, start, sweep); }
        public void AddLine(float x1, float y1, float x2, float y2) { To(x1, y1); P.LineTo(x2, y2); }
        public void AddLine(PointF a, PointF b) { AddLine(a.X, a.Y, b.X, b.Y); }
        public void AddLines(PointF[] p) { foreach (var q in p) To(q.X, q.Y); }
        public void AddBezier(float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4) { To(x1, y1); P.CubicTo(x2, y2, x3, y3, x4, y4); }
        public void AddBezier(PointF a, PointF b, PointF c, PointF d) { AddBezier(a.X, a.Y, b.X, b.Y, c.X, c.Y, d.X, d.Y); }
        public void AddEllipse(RectangleF r) { P.AddOval(Graphics.R(r)); fresh = true; }
        public void AddEllipse(float x, float y, float w, float h) { AddEllipse(new RectangleF(x, y, w, h)); }
        public void AddRectangle(RectangleF r) { P.AddRect(Graphics.R(r)); fresh = true; }
        public void AddPolygon(PointF[] p) { fresh = true; AddLines(p); CloseFigure(); }
        // GDI+'s cardinal spline: through every point, bent by the tension
        public void AddCurve(PointF[] p, float t)
        {
            To(p[0].X, p[0].Y); float k = t / 3;
            for (int i = 0; i < p.Length - 1; i++)
            {
                var a = p[Math.Max(0, i - 1)]; var b = p[i]; var c = p[i + 1]; var d = p[Math.Min(p.Length - 1, i + 2)];
                P.CubicTo(b.X + k * (c.X - a.X), b.Y + k * (c.Y - a.Y), c.X - k * (d.X - b.X), c.Y - k * (d.Y - b.Y), c.X, c.Y);
            }
        }
        public int PointCount { get { return P.PointCount; } }
        public RectangleF GetBounds() { var r = P.Bounds; return new RectangleF(r.Left, r.Top, r.Width, r.Height); }
        public void Dispose() { P.Dispose(); }
    }
    sealed class Matrix : IDisposable { internal SKMatrix M; public void Dispose() { } }
}
namespace System.Drawing.Text
{
    enum TextRenderingHint { SystemDefault, SingleBitPerPixelGridFit, SingleBitPerPixel, AntiAliasGridFit, AntiAlias, ClearTypeGridFit }
    enum HotkeyPrefix { None, Show, Hide }
    sealed class InstalledFontCollection : IDisposable { public FontFamily[] Families { get { return SKFontManager.Default.GetFontFamilies().Select(n => new FontFamily(n, null)).ToArray(); } } public void Dispose() { } }
    // the fonts in the program, by the name Windows gives them ("Barlow SemiBold"), a family's bold beside its regular
    sealed class PrivateFontCollection : IDisposable
    {
        readonly Dictionary<string, FontFamily> all = new Dictionary<string, FontFamily>(StringComparer.Ordinal);
        public void AddMemoryFont(IntPtr mem, int length)
        {
            using (var d = SKData.CreateCopy(mem, (ulong)length)) { var t = SKTypeface.FromData(d); if (t == null) return; string n = NameOf(t); FontFamily f; if (!all.TryGetValue(n, out f)) all[n] = f = new FontFamily(n, null); f.Put(t, t.FontWeight >= 600 && all.Count > 0 && f.Has); }
        }
        public FontFamily[] Families { get { return all.Values.ToArray(); } }
        // the family name of the font's own table (name 1), as Windows reads it
        static string NameOf(SKTypeface t)
        {
            byte[] b; if (!t.TryGetTableData(0x6E616D65, out b) || b.Length < 6) return t.FamilyName; int n = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(2)), at = BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(4));
            for (int i = 0; i < n; i++) { var r = b.AsSpan(6 + 12 * i, 12); if (BinaryPrimitives.ReadUInt16BigEndian(r) == 3 && BinaryPrimitives.ReadUInt16BigEndian(r.Slice(6)) == 1) return Encoding.BigEndianUnicode.GetString(b, at + BinaryPrimitives.ReadUInt16BigEndian(r.Slice(10)), BinaryPrimitives.ReadUInt16BigEndian(r.Slice(8))); }
            return t.FamilyName;
        }
        public void Dispose() { }
    }
}
namespace System.Drawing
{
    [Flags] enum FontStyle { Regular = 0, Bold = 1, Italic = 2, Underline = 4, Strikeout = 8 }
    enum GraphicsUnit { World, Display, Pixel, Point }
    enum StringAlignment { Near, Center, Far }
    enum StringTrimming { None, Character, Word, EllipsisCharacter, EllipsisWord, EllipsisPath }
    [Flags] enum StringFormatFlags { DirectionRightToLeft = 1, DirectionVertical = 2, FitBlackBox = 4, NoFontFallback = 1024, MeasureTrailingSpaces = 2048, NoWrap = 4096, LineLimit = 8192, NoClip = 16384 }
    sealed class StringFormat : IDisposable
    {
        public StringAlignment Alignment, LineAlignment; public StringTrimming Trimming = StringTrimming.Character; public StringFormatFlags FormatFlags; public HotkeyPrefix HotkeyPrefix; internal bool Tight;
        public StringFormat() { }
        public StringFormat(StringFormatFlags f) { FormatFlags = f; }
        public StringFormat(StringFormat f) { if (f == null) return; Alignment = f.Alignment; LineAlignment = f.LineAlignment; Trimming = f.Trimming; FormatFlags = f.FormatFlags; Tight = f.Tight; }
        public object Clone() { return new StringFormat(this); }
        public static StringFormat GenericTypographic { get { return new StringFormat { Tight = true, FormatFlags = StringFormatFlags.NoClip | StringFormatFlags.LineLimit | StringFormatFlags.FitBlackBox, Trimming = StringTrimming.None }; } }
        public static StringFormat GenericDefault { get { return new StringFormat(); } }
        public void Dispose() { }
    }
    sealed class FontFamily
    {
        // Windows' own faces, by what they are used for; whatever sans serif this system has stands in for the rest
        static readonly string[] Mono = { "JetBrains Mono", "DejaVu Sans Mono", "Noto Sans Mono", "Liberation Mono", "Ubuntu Mono", "monospace" }, Sans = { "Noto Sans", "Cantarell", "Ubuntu", "DejaVu Sans", "Liberation Sans", "sans-serif" };
        public readonly string Name; SKTypeface reg, bold;
        internal FontFamily(string name, SKTypeface t) { Name = name; reg = t; }
        public FontFamily(string name)
        {
            Name = name; if (name.Contains("Emoji")) throw new ArgumentException("no such font: " + name);   /* the app then writes "(emoji)" */
            var tries = name == "Consolas" || name.StartsWith("Cascadia", StringComparison.Ordinal) ? Mono : new[] { name }.Concat(Sans);
            foreach (var n in tries) { reg = SKFontManager.Default.MatchFamily(n, SKFontStyle.Normal); if (reg != null) { bold = SKFontManager.Default.MatchFamily(n, SKFontStyle.Bold); break; } }
            if (reg == null) reg = SKTypeface.Default;
        }
        internal bool Has { get { return reg != null; } }
        internal void Put(SKTypeface t, bool asBold) { if (asBold || t.FontWeight >= 700 && reg != null) bold = t; else if (t.FontWeight >= 700 && Name == "Barlow Semi Condensed") bold = t; else reg = t; }
        internal SKTypeface Face(FontStyle s) { return (s & FontStyle.Bold) != 0 ? bold ?? reg : reg ?? bold; }
        internal bool Fake(FontStyle s) { return (s & FontStyle.Bold) != 0 && bold == null; }
        public bool IsStyleAvailable(FontStyle s) { return (s & FontStyle.Bold) != 0 ? bold != null : reg != null; }
        public int GetEmHeight(FontStyle s) { return Face(s).UnitsPerEm; }
        internal float Asc(FontStyle s) { float a, d, l; Metrics(Face(s), out a, out d, out l); return a; }
        internal float Line(FontStyle s) { float a, d, l; Metrics(Face(s), out a, out d, out l); return l; }
        public int GetCellAscent(FontStyle s) { return (int)Math.Round(Asc(s) * GetEmHeight(s)); }
        static readonly Dictionary<IntPtr, float[]> kept = new Dictionary<IntPtr, float[]>();
        // per em: the ascent, the descent and the line, from the same tables Windows uses (OS/2's win heights, hhea's gap)
        static void Metrics(SKTypeface t, out float a, out float d, out float l)
        {
            float[] m; lock (kept) if (!kept.TryGetValue(t.Handle, out m))
                {
                    byte[] o, h; float em = t.UnitsPerEm; m = new float[] { 0.95f, 0.25f, 1.2f };
                    if (t.TryGetTableData(0x4F532F32, out o) && o.Length >= 78 && t.TryGetTableData(0x68686561, out h) && h.Length >= 10)
                    {
                        float wa = BinaryPrimitives.ReadUInt16BigEndian(o.AsSpan(74)), wd = BinaryPrimitives.ReadUInt16BigEndian(o.AsSpan(76)), ha = BinaryPrimitives.ReadInt16BigEndian(h.AsSpan(4)), hd = -BinaryPrimitives.ReadInt16BigEndian(h.AsSpan(6)), hg = BinaryPrimitives.ReadInt16BigEndian(h.AsSpan(8));
                        m = new[] { wa / em, wd / em, (wa + wd + Math.Max(0, hg - (wa + wd - ha - hd))) / em };
                    }
                    kept[t.Handle] = m;
                }
            a = m[0]; d = m[1]; l = m[2];
        }
    }
    sealed class Font : IDisposable
    {
        public readonly FontFamily FontFamily; public readonly float Size; public readonly FontStyle Style; public readonly GraphicsUnit Unit;
        public Font(FontFamily f, float size, FontStyle s, GraphicsUnit u) { FontFamily = f; Size = size; Style = s; Unit = u; }
        public Font(string f, float size, FontStyle s, GraphicsUnit u) : this(new FontFamily(f), size, s, u) { }
        public string Name { get { return FontFamily.Name; } }
        public bool Bold { get { return (Style & FontStyle.Bold) != 0; } }
        public float GetHeight(Graphics g) { return GetHeight(); }
        public float GetHeight() { return Size * FontFamily.Line(Style); }
        public void Dispose() { }
    }
    abstract class Brush : IDisposable { internal abstract void On(SKPaint p); public virtual void Dispose() { } }
    class SolidBrush : Brush { public Color Color; public SolidBrush(Color c) { Color = c; } internal override void On(SKPaint p) { p.Color = Graphics.C(Color); } }
    sealed class Pen : IDisposable
    {
        public Color Color; public float Width; public LineCap StartCap, EndCap; public LineJoin LineJoin; public DashStyle DashStyle; public float[] DashPattern; public AdjustableArrowCap CustomEndCap;
        public Pen(Color c) : this(c, 1) { }
        public Pen(Color c, float w) { Color = c; Width = w; }
        public void Dispose() { }
        internal SKPaint Paint(bool aa)
        {
            var p = new SKPaint { Style = SKPaintStyle.Stroke, Color = Graphics.C(Color), StrokeWidth = Math.Max(Width, 0.5f), IsAntialias = aa, StrokeCap = StartCap == LineCap.Round ? SKStrokeCap.Round : StartCap == LineCap.Square ? SKStrokeCap.Square : SKStrokeCap.Butt, StrokeJoin = LineJoin == LineJoin.Round ? SKStrokeJoin.Round : LineJoin == LineJoin.Bevel ? SKStrokeJoin.Bevel : SKStrokeJoin.Miter };
            var d = DashPattern ?? (DashStyle == DashStyle.Dash ? new float[] { 3, 1 } : DashStyle == DashStyle.Dot ? new float[] { 1, 1 } : null); if (d != null) using (var e = SKPathEffect.CreateDash(d.Select(v => v * p.StrokeWidth).ToArray(), 0)) p.PathEffect = e;
            return p;
        }
    }
    sealed class Region : IDisposable { internal readonly GraphicsPath P; public Region(GraphicsPath p) { P = p; } public void Dispose() { } }
    sealed class Bitmap : IDisposable
    {
        internal readonly SKBitmap B; public int Width { get { return B.Width; } } public int Height { get { return B.Height; } }
        public Bitmap(int w, int h) { B = new SKBitmap(w, h); }
        public Bitmap(int w, int h, System.Drawing.Imaging.PixelFormat f) : this(w, h) { }
        public void Save(string f, System.Drawing.Imaging.ImageFormat i) { System.IO.File.WriteAllBytes(f, Png()); } public void Save(System.IO.Stream s, System.Drawing.Imaging.ImageFormat i) { var b = Png(); s.Write(b, 0, b.Length); }
        public byte[] Png() { using (var i = SKImage.FromBitmap(B)) using (var d = i.Encode(SKEncodedImageFormat.Png, 100)) return d.ToArray(); }
        public void Dispose() { B.Dispose(); }
    }

    sealed class Graphics : IDisposable
    {
        internal readonly SKCanvas K; readonly bool own;
        internal Graphics(SKCanvas k, bool own = false) { K = k; this.own = own; }
        public static Graphics FromImage(Bitmap b) { return new Graphics(new SKCanvas(b.B), true); }
        public void Dispose() { if (own) K.Dispose(); }
        public SmoothingMode SmoothingMode = SmoothingMode.AntiAlias; public TextRenderingHint TextRenderingHint; public int TextContrast;
        bool AA { get { return SmoothingMode == SmoothingMode.AntiAlias || SmoothingMode == SmoothingMode.HighQuality; } }
        internal static SKColor C(Color c) { return new SKColor(c.R, c.G, c.B, c.A); }
        internal static SKRect R(RectangleF r) { return new SKRect(r.X, r.Y, r.Right, r.Bottom); }

        // ---------- where
        public RectangleF ClipBounds { get { var r = K.LocalClipBounds; return new RectangleF(r.Left, r.Top, r.Width, r.Height); } }
        public bool IsVisible(RectangleF r) { return !K.QuickReject(R(r)); }
        public GraphicsState Save() { return new GraphicsState { N = K.Save(), M = SmoothingMode }; }
        public void Restore(GraphicsState s) { K.RestoreToCount(s.N); SmoothingMode = s.M; }
        public Matrix Transform { get { return new Matrix { M = K.TotalMatrix }; } set { K.SetMatrix(value.M); } }
        public void TranslateTransform(float x, float y) { K.Translate(x, y); }
        public void ScaleTransform(float x, float y) { K.Scale(x, y); }
        public void RotateTransform(float a) { K.RotateDegrees(a); }
        public void IntersectClip(RectangleF r) { K.ClipRect(R(r), SKClipOperation.Intersect, true); }
        public void SetClip(RectangleF r, CombineMode m) { IntersectClip(r); }
        public void SetClip(GraphicsPath p, CombineMode m) { K.ClipPath(p.P, SKClipOperation.Intersect, true); }
        public void ExcludeClip(Region r) { K.ClipPath(r.P.P, SKClipOperation.Difference, true); }

        // ---------- shapes
        public void Clear(Color c) { K.Clear(C(c)); }
        SKPaint Fill(Brush b) { var p = new SKPaint { IsAntialias = AA }; b.On(p); return p; }
        public void FillPath(Brush b, GraphicsPath p) { using (var q = Fill(b)) K.DrawPath(p.P, q); }
        public void DrawImage(Bitmap b, RectangleF r) { K.DrawBitmap(b.B, new SKRect(r.X, r.Y, r.Right, r.Bottom)); }
        public void DrawImageUnscaled(Bitmap b, int x, int y) { K.DrawBitmap(b.B, new SKRect(x, y, x + b.Width, y + b.Height)); }
        public void DrawPath(Pen n, GraphicsPath p) { using (var q = n.Paint(AA)) K.DrawPath(p.P, q); }
        public void FillRectangle(Brush b, RectangleF r) { using (var q = Fill(b)) K.DrawRect(R(r), q); }
        public void FillRectangle(Brush b, float x, float y, float w, float h) { FillRectangle(b, new RectangleF(x, y, w, h)); }
        public void DrawRectangle(Pen n, float x, float y, float w, float h) { using (var q = n.Paint(AA)) K.DrawRect(new SKRect(x, y, x + w, y + h), q); }
        public void FillEllipse(Brush b, RectangleF r) { using (var q = Fill(b)) K.DrawOval(R(r), q); }
        public void FillEllipse(Brush b, float x, float y, float w, float h) { FillEllipse(b, new RectangleF(x, y, w, h)); }
        public void DrawEllipse(Pen n, RectangleF r) { using (var q = n.Paint(AA)) K.DrawOval(R(r), q); }
        public void DrawEllipse(Pen n, float x, float y, float w, float h) { DrawEllipse(n, new RectangleF(x, y, w, h)); }
        public void FillPolygon(Brush b, PointF[] p) { using (var g = new GraphicsPath()) { g.AddPolygon(p); FillPath(b, g); } }
        public void DrawPolygon(Pen n, PointF[] p) { using (var g = new GraphicsPath()) { g.AddPolygon(p); DrawPath(n, g); } }
        public void FillPie(Brush b, float x, float y, float w, float h, float a, float s) { using (var g = new GraphicsPath()) { g.AddLine(x + w / 2, y + h / 2, x + w / 2, y + h / 2); g.AddArc(x, y, w, h, a, s); g.CloseFigure(); FillPath(b, g); } }
        public void DrawLine(Pen n, float x1, float y1, float x2, float y2) { if (n.CustomEndCap != null) Head(n, x1, y1, ref x2, ref y2); using (var q = n.Paint(AA)) K.DrawLine(x1, y1, x2, y2, q); }
        // the head's point stands where the line would end; the line stops inside it
        void Head(Pen n, float x1, float y1, ref float x2, ref float y2) { float dx = x2 - x1, dy = y2 - y1, l = (float)Math.Sqrt(dx * dx + dy * dy); if (l < 0.01f) return; dx /= l; dy /= l; float h = n.CustomEndCap.Height * n.Width, w = n.CustomEndCap.Width * n.Width / 2, bx = x2 - dx * h, by = y2 - dy * h; using (var b = new SolidBrush(n.Color)) FillPolygon(b, new[] { new PointF(x2, y2), new PointF(bx - dy * w, by + dx * w), new PointF(bx + dy * w, by - dx * w) }); x2 = bx + dx; y2 = by + dy; }
        public void DrawLine(Pen n, PointF a, PointF b) { DrawLine(n, a.X, a.Y, b.X, b.Y); }
        public void DrawLines(Pen n, PointF[] p) { if (n.CustomEndCap != null && p.Length > 1) { p = (PointF[])p.Clone(); float ex = p[p.Length - 1].X, ey = p[p.Length - 1].Y; Head(n, p[p.Length - 2].X, p[p.Length - 2].Y, ref ex, ref ey); p[p.Length - 1] = new PointF(ex, ey); } using (var g = new GraphicsPath()) { g.AddLines(p); DrawPath(n, g); } }
        public void DrawCurve(Pen n, PointF[] p, float t) { using (var g = new GraphicsPath()) { g.AddCurve(p, t); DrawPath(n, g); } }
        public void DrawBezier(Pen n, float x1, float y1, float x2, float y2, float x3, float y3, float x4, float y4) { using (var g = new GraphicsPath()) { g.AddBezier(x1, y1, x2, y2, x3, y3, x4, y4); DrawPath(n, g); } }
        public void DrawBezier(Pen n, PointF a, PointF b, PointF c, PointF d) { DrawBezier(n, a.X, a.Y, b.X, b.Y, c.X, c.Y, d.X, d.Y); }
        public void DrawArc(Pen n, RectangleF r, float start, float sweep) { using (var g = new GraphicsPath()) { g.AddArc(r, start, sweep); DrawPath(n, g); } }
        public void DrawArc(Pen n, float x, float y, float w, float h, float start, float sweep) { DrawArc(n, new RectangleF(x, y, w, h), start, sweep); }

        // ---------- text
        public SizeF MeasureString(string s, Font f) { return MeasureString(s, f, 0, null); }
        public SizeF MeasureString(string s, Font f, int width) { return MeasureString(s, f, width, null); }
        public SizeF MeasureString(string s, Font f, PointF at, StringFormat sf) { return MeasureString(s, f, 0, sf); }
        public SizeF MeasureString(string s, Font f, int width, StringFormat sf) { return MeasureString(s, f, new SizeF(width, 0), sf); }
        public SizeF MeasureString(string s, Font f, SizeF room, StringFormat sf)
        {
            if (string.IsNullOrEmpty(s)) return SizeF.Empty; float pad = sf != null && sf.Tight ? 0 : f.Size / 6; bool wrap = room.Width > 0 && (sf == null || (sf.FormatFlags & StringFormatFlags.NoWrap) == 0);
            var l = Type.Break(s, f, wrap ? room.Width - 2 * pad : float.MaxValue); return new SizeF(l.Max(x => Type.Width(x, f)) + 2 * pad, l.Count * f.GetHeight());
        }
        // how many letters and lines fit: LinesOf counts lines with it
        public SizeF MeasureString(string s, Font f, SizeF room, StringFormat sf, out int chars, out int lines)
        {
            chars = lines = 0; if (string.IsNullOrEmpty(s)) return SizeF.Empty; var l = Type.Break(s, f, room.Width - f.Size / 3); lines = room.Height > 0 ? Math.Max(1, Math.Min(l.Count, (int)((room.Height + 1) / f.GetHeight()))) : l.Count; chars = lines == l.Count ? s.Length : l.Take(lines).Sum(x => x.Length); return new SizeF(l.Take(lines).Max(x => Type.Width(x, f)) + f.Size / 3, lines * f.GetHeight());
        }
        public void DrawString(string s, Font f, Brush b, float x, float y) { DrawString(s, f, b, new RectangleF(x, y, 0, 0), null); }
        public void DrawString(string s, Font f, Brush b, PointF p) { DrawString(s, f, b, new RectangleF(p.X, p.Y, 0, 0), null); }
        public void DrawString(string s, Font f, Brush b, float x, float y, StringFormat sf) { DrawString(s, f, b, new RectangleF(x, y, 0, 0), sf); }
        public void DrawString(string s, Font f, Brush b, RectangleF r) { DrawString(s, f, b, r, null); }
        public void DrawString(string s, Font f, Brush b, RectangleF r, StringFormat sf)
        {
            if (string.IsNullOrEmpty(s)) return; var fl = sf == null ? 0 : sf.FormatFlags; bool point = r.Width <= 0, rtl = (fl & StringFormatFlags.DirectionRightToLeft) != 0, nowrap = (fl & StringFormatFlags.NoWrap) != 0;
            float pad = sf != null && sf.Tight ? 0 : f.Size / 6, room = point ? float.MaxValue : Math.Max(1, r.Width - 2 * pad), lh = f.GetHeight(); var lines = Type.Break(s, f, point || nowrap ? float.MaxValue : room);
            var trim = sf == null ? StringTrimming.Character : sf.Trimming; bool dots = trim == StringTrimming.EllipsisCharacter || trim == StringTrimming.EllipsisWord || trim == StringTrimming.EllipsisPath;
            if (!point && r.Height > 0 && !nowrap)
            {
                int fit = Math.Max(1, (int)Math.Floor((r.Height + ((fl & StringFormatFlags.LineLimit) != 0 ? 1 : lh * 0.75f)) / lh));
                if (lines.Count > fit) { string rest = string.Join(" ", lines.Skip(fit - 1)); lines = lines.Take(fit - 1).ToList(); lines.Add(dots ? Type.Cut(rest, f, room, trim) : lines.Count == fit - 1 ? Type.Break(rest, f, room)[0] : rest); }
            }
            if (!point && nowrap) for (int i = 0; i < lines.Count; i++) if (Type.Width(lines[i], f) > room + 0.5f) lines[i] = Type.Cut(lines[i], f, room, trim);
            float top = r.Y; if (r.Height > 0 && sf != null) top += sf.LineAlignment == StringAlignment.Center ? (r.Height - lines.Count * lh) / 2 : sf.LineAlignment == StringAlignment.Far ? r.Height - lines.Count * lh : 0;
            var al = sf == null ? StringAlignment.Near : sf.Alignment; float asc = f.Size * f.FontFamily.Asc(f.Style);
            using (var p = new SKPaint { IsAntialias = true }) { b.On(p); for (int i = 0; i < lines.Count; i++)
                {
                    float w = al == StringAlignment.Near && (!rtl || point) ? 0 : Type.Width(lines[i], f), x = r.X + pad;
                    if (point) x = al == StringAlignment.Center ? r.X - w / 2 : al == StringAlignment.Far ? r.X - w - pad : rtl ? r.X - pad - w : x;
                    else if (al == StringAlignment.Center) x = r.X + (r.Width - w) / 2; else if (al == StringAlignment.Far != rtl) x = r.Right - pad - w;
                    Type.Draw(K, lines[i], f, x, (float)Math.Round(top + i * lh + asc), p, rtl);
                } }
        }
    }

    // ---------- letters: which font has them, in what order they stand, and how they join
    static class Type
    {
        sealed class Run { public SKTypeface T; public bool Fake, Rtl; public ushort[] G; public SKPoint[] At; public float W; }
        static readonly Dictionary<string, Run[]> runs = new Dictionary<string, Run[]>(StringComparer.Ordinal); static readonly Queue<string> order = new Queue<string>();
        static readonly Dictionary<int, SKTypeface> other = new Dictionary<int, SKTypeface>(); static readonly Dictionary<IntPtr, HarfBuzzSharp.Font> shapers = new Dictionary<IntPtr, HarfBuzzSharp.Font>();
        internal static float Width(string s, Font f) { float w = 0; foreach (var r in Of(s, f, false)) w += r.W; return w; }
        internal static void Draw(SKCanvas k, string s, Font f, float x, float y, SKPaint p, bool rtl)
        {
            foreach (var r in Of(s, f, rtl))
            {
                if (r.G.Length > 0) using (var sk = new SKFont(r.T, f.Size) { Edging = SKFontEdging.Antialias, Hinting = SKFontHinting.Slight, Subpixel = true, Embolden = r.Fake }) using (var tb = new SKTextBlobBuilder()) { tb.AddPositionedRun(r.G, sk, r.At); using (var blob = tb.Build()) if (blob != null) k.DrawText(blob, x, y, p); }
                x += r.W;
            }
        }
        static bool Right(int c) { return c >= 0x590 && c <= 0x8FF || c >= 0xFB1D && c <= 0xFDFF || c >= 0xFE70 && c <= 0xFEFF; }
        static bool Mark(char c) { var k = char.GetUnicodeCategory(c); return k == System.Globalization.UnicodeCategory.NonSpacingMark || k == System.Globalization.UnicodeCategory.SpacingCombiningMark; }   /* the signs of a Bengali letter belong to it */
        static bool Silent(int c) { return c == 0x200E || c == 0x200F || c == 0xFE0F || c >= 0x2066 && c <= 0x2069; }
        static bool Join(int c) { return c == 0x200D || c == 0x200C; }
        static Run[] Of(string s, Font f, bool rtl)
        {
            string key = f.Name + "|" + (int)f.Style + "|" + f.Size.ToString("R") + (rtl ? "<" : "|") + s; lock (runs)
            {
                Run[] r; if (runs.TryGetValue(key, out r)) return r; r = Make(s, f, rtl); if (runs.Count >= 1500) for (int i = 0; i < 400; i++) runs.Remove(order.Dequeue()); runs[key] = r; order.Enqueue(key); return r;
            }
        }
        // pieces of one direction and one font; the pieces of a right-to-left line stand the other way round. A space or a sign goes with what is around it
        static Run[] Make(string s, Font f, bool rtl)
        {
            var cps = new List<int>(); for (int i = 0; i < s.Length; i++) { int c = char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]) ? char.ConvertToUtf32(s[i], s[++i]) : s[i]; if (!Silent(c) && c >= 32) cps.Add(c); else if (c == '\t') cps.Add(' '); }
            int n = cps.Count; if (n == 0) return new Run[0]; bool any = cps.Any(Right); if (!any) rtl = false;   /* nothing in it is read from the right: a path or a line of settings stays as it is, only its place is on the right */ var dir = new bool[n];
            if (any)
            {
                var strong = cps.Select(c => Right(c) || rtl && c == 0xB7 ? 1 : c >= 0x300 && c < 0x10000 && Mark((char)c) ? 0 : c < 0x250 && (char.IsLetterOrDigit((char)c) || c == '%') || c >= 0x250 && c < 0x10000 && char.IsLetter((char)c) ? 0 : 2).ToArray();
                for (int i = 0; i < n; i++) { if (strong[i] != 2) { dir[i] = strong[i] == 1; continue; } int a = i - 1, b = i + 1; while (a >= 0 && strong[a] == 2) a--; while (b < n && strong[b] == 2) b++; int l = a >= 0 ? strong[a] : rtl ? 1 : 0, r = b < n ? strong[b] : rtl ? 1 : 0; dir[i] = l == r ? l == 1 : rtl; }
            }
            var main = f.FontFamily.Face(f.Style); bool fake = f.FontFamily.Fake(f.Style); var outp = new List<Run>(); int at = 0;
            while (at < n)
            {
                var t = FaceFor(main, cps[at], f.Style); int e = at + 1; while (e < n && dir[e] == dir[at] && (Join(cps[e]) || cps[e] == ' ' && t.ContainsGlyph(' ') || FaceFor(main, cps[e], f.Style) == t)) e++;
                outp.Add(Shape(cps, at, e, t, fake && t == main, dir[at], f.Size)); at = e;
            }
            if (!any) return outp.ToArray();
            var res = new List<Run>(); for (int i = 0; i < outp.Count;) { int e = i; while (e < outp.Count && outp[e].Rtl == outp[i].Rtl) e++; var part = outp.GetRange(i, e - i); if (part[0].Rtl) part.Reverse(); if (rtl) res.InsertRange(0, part); else res.AddRange(part); i = e; }
            return res.ToArray();
        }
        static SKTypeface FaceFor(SKTypeface main, int c, FontStyle st)
        {
            if (c < 128 || Join(c) || main.ContainsGlyph(c)) return main; int k = c * 2 + ((st & FontStyle.Bold) != 0 || main.FontWeight >= 600 ? 1 : 0); SKTypeface t;
            if (!other.TryGetValue(k, out t)) other[k] = t = SKFontManager.Default.MatchCharacter(null, (k & 1) == 1 ? SKFontStyle.Bold : SKFontStyle.Normal, null, c) ?? main; return t;
        }
        static Run Shape(List<int> cps, int a, int b, SKTypeface t, bool fake, bool rtl, float size)
        {
            HarfBuzzSharp.Font h; if (!shapers.TryGetValue(t.Handle, out h))
            {
                int ix; var st = t.OpenStream(out ix); if (st.Length > 4000000) { st.Dispose(); shapers[t.Handle] = null; return Shape(cps, a, b, t, fake, rtl, size); }   /* a Chinese font: 20 MB to copy, and its signs don't join */
                var bytes = new byte[st.Length]; st.Read(bytes, bytes.Length); var pin = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
                using (var blob = new Blob(pin.AddrOfPinnedObject(), bytes.Length, MemoryMode.ReadOnly, () => pin.Free())) using (var face = new Face(blob, ix)) { face.UnitsPerEm = t.UnitsPerEm; h = new HarfBuzzSharp.Font(face); h.SetFunctionsOpenType(); h.SetScale(t.UnitsPerEm, t.UnitsPerEm); }
                shapers[t.Handle] = h;
            }
            if (h == null)
            {
                using (var sk = new SKFont(t, size) { Subpixel = true }) { var g = cps.GetRange(a, b - a).Where(c => !Join(c)).Select(c => sk.GetGlyph(c)).ToArray(); var ws = sk.GetGlyphWidths(g); var r = new Run { T = t, Fake = fake, Rtl = rtl, G = g, At = new SKPoint[g.Length] }; for (int i = 0; i < g.Length; i++) { r.At[i] = new SKPoint(r.W, 0); r.W += ws[i]; } return r; }
            }
            using (var u = new HarfBuzzSharp.Buffer())
            {
                u.AddCodepoints(cps.GetRange(a, b - a).ToArray()); u.GuessSegmentProperties(); u.Direction = rtl ? Direction.RightToLeft : Direction.LeftToRight; h.Shape(u); var gi = u.GetGlyphInfoSpan(); var gp = u.GetGlyphPositionSpan();
                var r = new Run { T = t, Fake = fake, Rtl = rtl, G = new ushort[gi.Length], At = new SKPoint[gi.Length] }; float x = 0, k = size / t.UnitsPerEm;
                for (int i = 0; i < gi.Length; i++) { r.G[i] = (ushort)gi[i].Codepoint; r.At[i] = new SKPoint(x + gp[i].XOffset * k, -gp[i].YOffset * k); x += gp[i].XAdvance * k; }
                r.W = x; return r;
            }
        }
        static readonly Dictionary<string, List<string>> broken = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        // lines no wider than that: between words, Chinese between any two signs, a word longer than the line anywhere
        internal static List<string> Break(string s, Font f, float w)
        {
            s = s.Replace("\r", ""); if (w > 1e6f) return s.Split('\n').ToList(); string key = f.Name + "|" + (int)f.Style + "|" + f.Size.ToString("R") + "|" + w.ToString("R") + "|" + s; List<string> l; lock (broken) if (broken.TryGetValue(key, out l)) return l.ToList();
            l = new List<string>(); foreach (var para in s.Split('\n'))
            {
                if (Width(para, f) <= w) { l.Add(para); continue; } string cur = "";
                foreach (var word in Words(para))
                {
                    if (cur != "" && Width((cur + word).TrimEnd(), f) > w) { l.Add(cur.TrimEnd()); cur = ""; }
                    cur += cur == "" ? word.TrimStart() : word; while (Width(cur.TrimEnd(), f) > w && cur.Length > 1) { int n = cur.Length - 1; while (n > 1 && Width(cur.Substring(0, n), f) > w) n--; l.Add(cur.Substring(0, n)); cur = cur.Substring(n); }
                }
                if (cur.Trim() != "" || l.Count == 0) l.Add(cur.TrimEnd());
            }
            lock (broken) { if (broken.Count > 800) broken.Clear(); broken[key] = l; } return l.ToList();
        }
        static IEnumerable<string> Words(string s)
        {
            int a = 0; for (int i = 0; i < s.Length; i++) { bool han = s[i] >= 0x3000 && s[i] <= 0x9FFF || s[i] >= 0xFF00 && s[i] <= 0xFFEF, close = i + 1 < s.Length && "，。、：；！？）」』”".IndexOf(s[i + 1]) >= 0; if ((s[i] == ' ' || han && !close) && i + 1 < s.Length) { yield return s.Substring(a, i + 1 - a); a = i + 1; } }
            yield return s.Substring(a);
        }
        internal static string Cut(string s, Font f, float w, StringTrimming t)
        {
            if (Width(s, f) <= w) return s; string end = t == StringTrimming.None || t == StringTrimming.Character ? "" : "…"; int lo = 0, hi = s.Length; while (lo < hi) { int m = (lo + hi + 1) / 2; if (Width(s.Substring(0, m) + end, f) <= w) lo = m; else hi = m - 1; }
            if (lo > 0 && lo < s.Length && char.IsHighSurrogate(s[lo - 1])) lo--; string r = s.Substring(0, lo); if (t == StringTrimming.EllipsisWord) { int sp = r.LastIndexOf(' '); if (sp > r.Length / 2) r = r.Substring(0, sp); } return r.TrimEnd() + end;
        }
    }
}
namespace System.Drawing.Imaging { enum PixelFormat { Format32bppArgb, Format32bppPArgb, Format24bppRgb } sealed class ImageFormat { public static readonly ImageFormat Png = new ImageFormat(), Jpeg = Png, Bmp = Png, Icon = Png; } }
