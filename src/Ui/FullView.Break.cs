// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet › Outages › Where's the break? (5 Dec 2026, Adeeb's go): the ladder from this PC outward (BreakCheck), one press,
// the verdict on top and the six steps under it - each with its icon, a status dot and what it found.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        BreakResult breakRes; volatile bool breakBusy;
        static readonly string[] BreakNames = { "This PC", "Your router", "Your provider", "Name lookups", "Big sites", "Your apps' servers" };   /* translated where drawn (L.T) */

        void StartBreak()
        {
            if (breakBusy) return;
            var r = new BreakResult(); breakRes = r; breakBusy = true; outCanvas.Invalidate();
            var apps = MyNet.Current.Top.ToList();
            new Thread(() =>
            {
                var __bz = Busy.Begin(L.T("Looking for the break"));
                try { BreakCheck.Run(M, r, apps, delegate { try { BeginInvoke((Action)(() => { if (tab == "outages") outCanvas.Invalidate(); })); } catch (InvalidOperationException) { } }); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("break: " + e.Message); r.Verdict = L.T("The check stopped - try again"); r.Level = 1; r.Done = true; }
                finally { breakBusy = false; __bz.End(); try { BeginInvoke((Action)(() => outCanvas.Invalidate())); } catch (InvalidOperationException) { } }
            }) { IsBackground = true, Name = "break", Priority = ThreadPriority.BelowNormal }.Start();
        }

        float PaintOutBreak(Graphics g, float x, float y, float w)
        {
            var r = breakRes; float cw = Math.Min(w, 760 * S);
            // the verdict (or what pressing does), with the button on the right
            string head = r == null ? L.T("Find where your connection breaks") : !r.Done ? L.T("Looking for the break...") : r.Verdict;
            string body = r == null ? L.T("One press walks out from this PC - router, provider, name lookups, big sites, your apps' servers - and names the first step that fails. About 10 seconds.") : !r.Done ? "" : r.Why;
            int lv = r == null ? 3 : !r.Done ? -2 : r.Level;
            float bh = body == "" ? 0 : Draw.Measure(body, Draw.fSmall, (int)(cw - 200 * S)).Height;
            var vb = new RectangleF(x, y, cw, Math.Max(64 * S, 44 * S + bh + 10 * S));
            Color bg = lv == -2 ? Theme.BlueSoft : lv == 3 ? Theme.Soft : Theme.LvSoft(lv), fg = lv == -2 ? Theme.BlueDark : lv == 3 ? Theme.Ink : Theme.LvText(lv);
            Theme.Fill(g, vb, 12 * S, bg);
            using (var b = new SolidBrush(fg)) g.DrawString(head, Draw.fHead, b, new RectangleF(x + 16 * S, y + 12 * S, cw - 200 * S, 26 * S));
            if (body != "") using (var b = new SolidBrush(lv == 3 ? Theme.Sub : fg)) g.DrawString(body, Draw.fSmall, b, new RectangleF(x + 16 * S, y + 40 * S, cw - 200 * S, bh + 4));
            string bl = breakBusy ? L.T("Checking...") : r == null ? L.T("Find the break") : L.T("Check again");
            float bw = g.MeasureString(bl, Draw.fBody).Width + 28 * S; var br = new RectangleF(vb.Right - 16 * S - bw, y + 16 * S, bw, 32 * S);
            Theme.Fill(g, br, 16 * S, breakBusy ? Theme.Track : Theme.Blue);
            using (var tb = new SolidBrush(breakBusy ? Theme.Muted : Theme.OnBlue)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(bl, Draw.fBody, tb, br, cf);
            if (!breakBusy) Act(outCanvas, br, StartBreak, bl);
            y = vb.Bottom + 14 * S;

            // the ladder: one row a step, the break marked
            var card = new RectangleF(x, y, cw, 6 * 48 * S + 12 * S); Kit.Box(g, card, 12 * S);
            float py = y + 6 * S, px = x + 16 * S, pw = cw - 32 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var lp = new Pen(Theme.Line2))
            using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            using (var rf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, Alignment = StringAlignment.Far })
                for (int i = 0; i < 6; i++)
                {
                    int sl = r == null ? -1 : r.Lv[i]; bool at = r != null && r.Done && r.BreakAt == i;
                    var row = new RectangleF(px - 8 * S, py, pw + 16 * S, 48 * S);
                    if (at) Theme.Fill(g, row, 8 * S, Theme.LvSoft(r.Level));
                    if (i > 0) g.DrawLine(lp, px, py, px + pw, py);
                    // the dot: grey waiting or skipped, blue ring while running, the result's colour when done
                    var dr = new RectangleF(px, py + 19 * S, 10 * S, 10 * S);
                    if (sl == -2) using (var p = new Pen(Theme.Blue, 2 * S)) g.DrawEllipse(p, dr);
                    else using (var db = new SolidBrush(sl < 0 || sl == 3 ? Theme.Track : Theme.Lv(sl))) g.FillEllipse(db, dr);
                    Kit.Icon(g, BreakResult.Icons[i], new RectangleF(px + 22 * S, py + 14 * S, 20 * S, 20 * S), sl < 0 || sl == 3 ? Theme.Muted : Theme.Sub);
                    g.DrawString(L.T(BreakNames[i]), at ? Draw.fBodyB : Draw.fBody, ink, new RectangleF(px + 52 * S, py + 14 * S, pw * 0.4f, 22 * S), nf);
                    string v = r == null ? "" : sl == -2 ? L.T("checking...") : r.Val[i];
                    using (var vb2 = new SolidBrush(sl == 2 ? Theme.LvText(2) : Theme.Sub)) g.DrawString(v, Draw.fSmall, vb2, new RectangleF(px + 52 * S + pw * 0.4f, py + 15 * S, pw * 0.6f - 52 * S, 20 * S), rf);
                    py += 48 * S;
                }
            y = card.Bottom + 12 * S;
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T("Only when you press it. The big sites are three public servers reached by address; your apps' servers are the busiest ones My Internet saw. Nothing about this PC is sent."), Draw.fSmall, mb, new RectangleF(x, y, cw, 40 * S));
            return y + 46 * S;
        }
    }
}
