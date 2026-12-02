// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Widget suggestions (1.1.8, Adeeb 2 Dec: "keep what is there today, just add widget suggestions"): at the foot of Sports,
// Markets, Gamer and Outlook, the corner widget that goes with the page - drawn for real (the same pictures as Settings ›
// Widget, from this minute's numbers or an example) - with one button to put it in the corner.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        float PaintWidgetSuggest(Graphics g, Control canvas, float x, float y, float w, string style, string what)
        {
            bool on = Cfg.WidgetStyle == style; float h = 170 * S; var r = new RectangleF(x, y + 8 * S, w, h);   /* review: full width like the cards above it */
            if (Kit.Off(g, r)) return r.Bottom + 16 * S;
            Kit.Box(g, r, 14 * S);
            var strip = WPic(style, false); var card = WPic(style, true);
            float pw = Math.Min(300 * S, r.Width * 0.42f), py = r.Y + 14 * S, px = r.X + 14 * S;
            var q = g.InterpolationMode; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            if (strip != null) { float k = Math.Min(1f, pw / strip.Width); g.DrawImage(strip, new RectangleF(px, py, strip.Width * k, strip.Height * k)); py += strip.Height * k + 6 * S; }
            if (card != null) { float k = Math.Min(Math.Min(1f, pw / card.Width), (r.Bottom - 12 * S - py) / card.Height); if (k > 0.1f) g.DrawImage(card, new RectangleF(px, py, card.Width * k, card.Height * k)); }
            g.InterpolationMode = q;
            float tx = r.X + pw + 34 * S, tw = r.Right - tx - 16 * S;
            using (var ink = new SolidBrush(Theme.Ink)) g.DrawString(L.T(on ? "On your widget now" : "Put this on your widget"), Draw.fHead, ink, new RectangleF(tx, r.Y + 18 * S, tw, 26 * S));
            using (var sub = new SolidBrush(Theme.Sub)) g.DrawString(L.T(what), Draw.fSmall, sub, new RectangleF(tx, r.Y + 50 * S, tw, 40 * S));
            if (previewExample) using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T("example"), Draw.fTiny, mb, px, r.Bottom - 22 * S);
            if (!on)
            {
                string bt = L.T("Use this widget"); var bs = g.MeasureString(bt, Draw.fBtn); var br = new RectangleF(tx, r.Bottom - 54 * S, bs.Width + 32 * S, 38 * S);
                Theme.Fill(g, br, 19 * S, Theme.Blue); using (var wb = new SolidBrush(Theme.OnBlue)) g.DrawString(bt, Draw.fBtn, wb, br.X + 16 * S, br.Y + (38 * S - bs.Height) / 2);
                Action use = delegate { Cfg.WidgetStyle = style; Cfg.Save(); canvas.Invalidate(); };
                Act(canvas, br, use); var db = canvas as DB; if (db != null) db.Acc.Add(Tuple.Create(bt, Rectangle.Round(br), use));
            }
            else using (var ok = new SolidBrush(Theme.LvText(0))) g.DrawString(L.T("Change it any time in Settings › Widget."), Draw.fSmall, ok, new RectangleF(tx, r.Bottom - 44 * S, tw, 20 * S));
            return r.Bottom + 16 * S;
        }
    }
}
