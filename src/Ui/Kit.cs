// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Windows' own dialogs and controls in the app's look; the cards, tiles, chips and icons are in src/Look/Kit.cs
    static partial class Kit
    {
        // ---------- one look for every small window (24 Nov, Adeeb: "make the pop-ups go with our flow"): the card colour, a dark
        // title bar in the dark theme, calm text boxes, one blue button (the window's OK) and quiet outlined ones for the rest.
        // Called just before ShowDialog; the window's own layout is kept.
        public static void Polish(Form f)
        {
            if (f == null) return;
            f.BackColor = Theme.Card; f.ForeColor = Theme.Ink;
            f.HandleCreated += delegate { DarkTitle(f.Handle); };
            PolishAll(f, f);
        }
        internal static void PaintPill(Button b, Graphics g, bool main)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            float S = Draw.S; var r = new RectangleF(0.5f, 0.5f, b.Width - 2, b.Height - 2);
            bool hot = b.Enabled && b.ClientRectangle.Contains(b.PointToClient(Control.MousePosition)), down = hot && Control.MouseButtons == MouseButtons.Left;
            g.Clear(b.Parent != null ? b.Parent.BackColor : Theme.Card);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            Color fg;
            if (main) { Theme.Fill(g, r, RBtn * S, !b.Enabled ? Theme.Grey : down ? Mix(Theme.Blue, Color.Black, 0.25f) : hot ? Mix(Theme.Blue, Color.Black, 0.12f) : Theme.Blue); fg = Theme.OnBlue; }
            else { Theme.Fill(g, r, RBtn * S, down ? Theme.Line : hot ? Theme.Soft : Theme.Card); Theme.Stroke(g, r, RBtn * S, Theme.Line, 1); fg = b.Enabled ? Theme.Ink : Theme.Muted; }
            using (var tb = new SolidBrush(fg)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(b.Text, b.Font, tb, new RectangleF(4 * S, 0, b.Width - 8 * S, b.Height), sf);
            if (b.Focused) { if (main) Theme.Stroke(g, new RectangleF(3.5f, 3.5f, b.Width - 8, b.Height - 8), 7 * S, Theme.OnBlue, 1.5f); else Theme.Stroke(g, new RectangleF(1.5f, 1.5f, b.Width - 4, b.Height - 4), 9 * S, Theme.BlueDark, 2); }   /* blue on blue was invisible on the main one */
        }
        // B3 ML-6: the dark title bar - attribute 20 on Windows 10 2004 and later, 19 on 1809-1909
        public static void DarkTitle(IntPtr h)
        {
            try { int on = Theme.Dark ? 1 : 0; if (Native.DwmSetWindowAttribute(h, 20, ref on, 4) != 0) Native.DwmSetWindowAttribute(h, 19, ref on, 4); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }
        static void PolishAll(Control parent, Form f)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is RoundBox) continue;   /* B3 ML-4: it draws its own rounded border - a square one inside it looked doubled */
                var mc = c as MonthCalendar;
                if (mc != null)
                {
                    // B3 ML-5: the calendar follows the theme too - Windows' visual style is taken off it so its colours apply
                    Action paint = () => { try { Native.SetWindowTheme(mc.Handle, "", ""); } catch (Exception e) { if (e is OutOfMemoryException) throw; } mc.BackColor = Theme.Card; mc.ForeColor = Theme.Ink; mc.TitleBackColor = Theme.Blue; mc.TitleForeColor = Color.White; mc.TrailingForeColor = Theme.Muted; };
                    if (mc.IsHandleCreated) paint(); else mc.HandleCreated += delegate { paint(); };
                    continue;
                }
                var tb = c as TextBox; var lb = c as ListBox; var cb = c as ComboBox; var bt = c as Button; var la = c as Label; var ck = c as CheckBox; var rb = c as RadioButton;
                if (tb != null) { tb.BackColor = Theme.Dark ? Theme.Soft : Color.White; tb.ForeColor = Theme.Ink; tb.BorderStyle = BorderStyle.FixedSingle; }
                else if (lb != null) { lb.BackColor = Theme.Card; lb.ForeColor = Theme.Ink; lb.BorderStyle = BorderStyle.FixedSingle; }
                else if (cb != null) { cb.BackColor = Theme.Dark ? Theme.Soft : Color.White; cb.ForeColor = Theme.Ink; cb.FlatStyle = FlatStyle.Flat; }
                else if (bt != null)
                {
                    bool main = ReferenceEquals(f.AcceptButton, bt) || (f.AcceptButton == null && bt.DialogResult == DialogResult.OK);
                    // B3 ML-1: a button the dialog has already coloured (a selected state, the company picker's choices) keeps
                    // its colours - only its frame is made flat
                    bool own = !main && !bt.UseVisualStyleBackColor && bt.BackColor != SystemColors.Control && bt.BackColor != Color.Transparent;
                    bt.FlatStyle = FlatStyle.Flat; bt.Cursor = Cursors.Hand;
                    if (own) { bt.FlatAppearance.BorderColor = Theme.Line; continue; }
                    bt.UseVisualStyleBackColor = false;
                    bt.BackColor = main ? Theme.Blue : Theme.Card; bt.ForeColor = main ? Color.White : Theme.Ink;
                    bt.FlatAppearance.BorderSize = main ? 0 : 1; bt.FlatAppearance.BorderColor = Theme.Line;
                    bt.FlatAppearance.MouseOverBackColor = main ? Theme.BlueHot : Theme.Soft; bt.FlatAppearance.MouseDownBackColor = main ? Theme.BlueHot : Theme.Line;
                    // B3 L-3: no bold on the main button - it clipped longer translations; the blue says which one it is
                    // B3 L-6: one button style - a dialog's own buttons are drawn as the app's pills (main = the blue one)
                    if (!(bt.Tag is string && (string)bt.Tag == "pilled")) { bt.Tag = bt.Tag ?? "pilled"; bool mainB = main; bt.Paint += (s, e) => PaintPill((Button)s, e.Graphics, mainB); bt.MouseEnter += delegate { bt.Invalidate(); }; bt.MouseLeave += delegate { bt.Invalidate(); }; }
                }
                else if (la != null) { if (la.ForeColor == SystemColors.ControlText || la.ForeColor.ToArgb() == Color.Black.ToArgb()) la.ForeColor = Theme.Ink; }
                else if (ck != null || rb != null) { c.ForeColor = Theme.Ink; }
                if (c.HasChildren && !(c is PillButton)) PolishAll(c, f);
            }
        }
        // the small arrow of something that opens in place, t of the way from pointing down (closed) to up (open)
        public static void Turn(Graphics g, float cx, float cy, float a, float t, Color col, float pen)
        {
            double r = Math.PI * Math.Max(0, Math.Min(1, t)); float cos = (float)Math.Cos(r), sin = (float)Math.Sin(r); Func<float, float, PointF> at = (x, y) => new PointF(cx + x * cos - y * sin, cy + x * sin + y * cos);
            using (var p = new Pen(col, pen) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(p, new[] { at(-a, -a / 2), at(0, a / 2), at(a, -a / 2) });
        }
        public static void BarFrame(Graphics g, Control c, Color rest, float hot, float down, bool on, bool focus)
        {
            var r = new RectangleF(0.5f, 0.5f, c.Width - 2, c.Height - 2); float rad = RBtn * S;
            bool tint = rest == Theme.BlueSoft; Color step = tint ? Theme.Blue : Theme.Ink;
            Theme.Fill(g, r, rad, Mix(rest, step, Math.Max(0.14f * down, (tint ? 0.08f : 0.05f) * (on ? 1 : hot))));
            Theme.Stroke(g, r, rad, on || focus ? Theme.BlueLine : tint ? Mix(Theme.BlueSoft, Theme.Blue, 0.25f) : Theme.Line, on || focus ? 2 : 1);
        }
    }
}
