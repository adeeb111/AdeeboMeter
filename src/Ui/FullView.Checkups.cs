// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// The Problem page's checkups (1.1.8, Adeeb's go on the 2 Dec mockup): eight cards on top - each runs its tools together
// (Checkups.cs) - and one verdict: the sentence, the area strip, why (each fact with its tool and when, a click opens the
// tool), what to do (the rows' own buttons), what was ruled out. Everything below the cards stays as it was.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        volatile bool ckBusy, ckStop; volatile string ckStatus = ""; Checkups.Verdict ckVerdict; Checkups.Def ckDef; bool ckShow;

        void StartCheckup(string id)
        {
            var d = Checkups.Find(id); if (d == null || ckBusy) return;
            string input = d.Ask != "" ? (guideBox != null ? guideBox.Box.Text.Trim() : "") : "";
            if (d.Id == "site" && input == "") { guideNote = L.T("Type the site in the box above first, then pick A site won't open."); guideCanvas.Invalidate(); return; }
            ckDef = d; ckVerdict = null; ckShow = true; ckBusy = true; ckStop = false; ckStatus = L.T("Starting..."); guideNote = ""; guideCanvas.AutoScrollPosition = Point.Empty; guideCanvas.Invalidate();
            var tools = Tools2();
            new System.Threading.Thread(() =>
            {
                Checkups.Verdict v = null;
                try
                {
                    v = Checkups.Run(d, M, input, (tid, ins, run) => { var t = tools.FirstOrDefault(z => z.Id == tid); if (t == null) return new List<string[]> { new[] { "3", "Not in this build", tid, "", "u" } }; var res = t.Do(ins, run); return res; },
                        tid => { var t = tools.FirstOrDefault(z => z.Id == tid); return t != null ? t.Title : tid; },
                        s => { ckStatus = s; try { BeginInvoke((Action)guideCanvas.Invalidate); } catch (InvalidOperationException) { } }, () => ckStop || IsDisposed);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("checkup " + d.Id + ": " + e); }
                finally { ckBusy = false; }
                try { BeginInvoke((Action)(() => { ckVerdict = v; guideCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "checkup", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }

        // the cards, on top of the Problem page
        float PaintCheckupCards(Graphics g, float x, float y, float w)
        {
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var wordEnd = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.LineLimit })   /* 2 Dec UX fix: a card's line ends on a whole word and "…", never half a word */
            {
                g.DrawString(L.T("Checkups"), Draw.fHead, ink, x, y);
                g.DrawString(L.T("Each one runs the right tools together and gives one answer."), Draw.fSmall, muted, x + g.MeasureString(L.T("Checkups"), Draw.fHead).Width + 12 * S, y + 6 * S); y += 32 * S;
                var all = Checkups.All(); int cols = w > 900 * S ? 4 : w > 600 * S ? 2 : 1; float gap = 10 * S, cw = (w - (cols - 1) * gap) / cols, ch = 92 * S;
                for (int i = 0; i < all.Count; i++)
                {
                    var d = all[i]; var r = new RectangleF(x + (i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch);
                    Kit.Box(g, r, 14 * S);
                    Glyphs.Draw(g, d.Icon, new RectangleF(r.X + 14 * S, r.Y + 14 * S, 20 * S, 20 * S), Theme.BlueText);
                    g.DrawString(L.T(d.Title), Draw.fBodyB, ink, new RectangleF(r.X + 42 * S, r.Y + 14 * S, r.Width - 54 * S, 20 * S), nowrap);
                    g.DrawString(L.T(d.Blurb), Draw.fSmall, muted, new RectangleF(r.X + 14 * S, r.Y + 40 * S, r.Width - 28 * S, Math.Max(18 * S, Draw.fSmall.GetHeight(g) + 2)), wordEnd);
                    // one small bar per tool: how much it runs, at a glance
                    string cl = string.Format(L.T("{0} checks · ~{1} s"), d.Steps.Count, d.Seconds); float clw = g.MeasureString(cl, Draw.fTiny).Width + 8 * S;
                    int n = d.Steps.Count; float bw = Math.Max(2 * S, Math.Min(14 * S, (r.Width - 28 * S - clw - (n - 1) * 3 * S) / Math.Max(1, n)));   /* review: the label always fits after the bars */
                    for (int k = 0; k < n; k++) Theme.Fill(g, new RectangleF(r.X + 14 * S + k * (bw + 3 * S), r.Y + 64 * S, bw, 5 * S), 2.5f * S, Color.FromArgb(Theme.Dark ? 160 : 200, Theme.Blue));
                    g.DrawString(cl, Draw.fTiny, muted, new RectangleF(r.X + 14 * S + n * (bw + 3 * S) + 6 * S, r.Y + 59 * S, Math.Max(10 * S, r.Right - 14 * S - (r.X + 14 * S + n * (bw + 3 * S) + 6 * S)), 18 * S), nowrap);
                    string id = d.Id; Act(guideCanvas, r, delegate { StartCheckup(id); }); guideCanvas.Acc.Add(Tuple.Create(L.T(d.Title), Rectangle.Round(r), (Action)delegate { StartCheckup(id); }));
                }
                y += ((all.Count + cols - 1) / cols) * (ch + gap) + 18 * S;
            }
            return y;
        }

        // the verdict (or the run in progress)
        void PaintCheckupView(Graphics g, float x, float y, float w)
        {
            var v = ckVerdict; var d = ckDef;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var bk = Kit.Back(g, "All problems", x, y, "home", false);
                Act(guideCanvas, bk, delegate { if (ckBusy) ckStop = true; else { ckShow = false; ckVerdict = null; } guideCanvas.Invalidate(); });
                y += bk.Height + 14 * S;
                g.DrawString(L.T(d != null ? d.Title : "") + (v != null ? "  ·  " + L.T("checked at") + " " + v.At.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : ""), Draw.fSmall, muted, x, y); y += 26 * S;
                if (v == null)
                {
                    var card = new RectangleF(x, y, w, 70 * S); Kit.Box(g, card, 14 * S);
                    g.DrawString(ckBusy ? ckStatus : L.T("Stopped."), Draw.fBodyB, ink, new RectangleF(x + 20 * S, y + 24 * S, w - 140 * S, 24 * S), nowrap);
                    if (ckBusy) { var sb = MkPill(g, L.T("Stop"), x + w - 90 * S, y + 19 * S, false); Act(guideCanvas, sb, delegate { ckStop = true; }); }
                    SetNeed(guideCanvas, new Size(0, (int)(card.Bottom + 40 * S))); return;
                }
                // the sentence
                float sh = Draw.Measure(v.Sentence, Draw.fBig, (int)(w - 64 * S)).Height, ah = v.Also != "" ? Draw.Measure(v.Also, Draw.fBody, (int)(w - 64 * S)).Height : 0;
                var top = new RectangleF(x, y, w, 20 * S + sh + (ah > 0 ? ah + 8 * S : 0) + 20 * S + 64 * S); Kit.Box(g, top, 14 * S);
                Draw.LvDot(g, v.Lv, x + 20 * S, y + 22 * S + Draw.fBig.GetHeight(g) / 2 - 6 * S, 12 * S, 12 * S);
                g.DrawString(v.Sentence, Draw.fBig, ink, new RectangleF(x + 42 * S, y + 18 * S, w - 64 * S, sh + 4));
                if (ah > 0) g.DrawString(v.Also, Draw.fBody, sub, new RectangleF(x + 42 * S, y + 22 * S + sh, w - 64 * S, ah + 4));
                // the areas: a dot each
                float ay = top.Bottom - 60 * S, aw = (w - 40 * S - (v.Areas.Count - 1) * 8 * S) / Math.Max(1, v.Areas.Count);
                for (int i = 0; i < v.Areas.Count; i++)
                {
                    var a = v.Areas[i]; var ar = new RectangleF(x + 20 * S + i * (aw + 8 * S), ay, aw, 44 * S);
                    Theme.Fill(g, ar, 10 * S, a.Lv == 1 || a.Lv == 2 ? Color.FromArgb(Theme.Dark ? 40 : 20, Theme.Lv(a.Lv)) : Theme.Card); Theme.Stroke(g, ar, 10 * S, a.Lv == 1 || a.Lv == 2 ? Color.FromArgb(110, Theme.Lv(a.Lv)) : Theme.Line, 1);
                    Draw.LvDot(g, a.Lv, ar.X + ar.Width / 2 - 5 * S, ar.Y + 8 * S, 10 * S, 10 * S);
                    using (var cf = new StringFormat(nowrap) { Alignment = StringAlignment.Center }) g.DrawString(L.T(a.Name), Draw.fSmall, sub, new RectangleF(ar.X + 2 * S, ar.Y + 22 * S, ar.Width - 4 * S, 18 * S), cf);
                }
                y = top.Bottom + 12 * S;
                if (v.Since != "")
                {   /* 2 Dec: did the fix work? - this run next to the last one */
                    float shh = Draw.Measure(v.Since, Draw.fBodyB, (int)(w - 48 * S)).Height; var sr = new RectangleF(x, y, w, shh + 20 * S);
                    bool better = v.Since.Contains(L.T("fixed")) && !v.Since.Contains(L.T("still there")) && !v.Since.Contains(L.T("new") + ":");
                    Theme.Fill(g, sr, 10 * S, Theme.LvSoft(better ? 0 : 1));
                    using (var sb2 = new SolidBrush(Theme.LvText(better ? 0 : 1))) g.DrawString(v.Since, Draw.fBodyB, sb2, new RectangleF(x + 16 * S, y + 10 * S, w - 32 * S, shh + 4));
                    y = sr.Bottom + 12 * S;
                }
                // why (left) and do this + ruled out (right)
                bool two = w > 820 * S; float lw = two ? w * 0.58f : w, rw = two ? w - lw - 12 * S : w;
                float wy = y, rowH = 52 * S;
                var why = new RectangleF(x, wy, lw, 40 * S + Math.Max(1, v.Why.Count) * rowH); Kit.Box(g, why, 14 * S);
                g.DrawString(L.T("Why"), Draw.fBodyB, sub, x + 16 * S, wy + 12 * S); float ry = wy + 40 * S;
                if (v.Why.Count == 0) g.DrawString(L.T("Nothing found that needs you."), Draw.fBody, muted, x + 16 * S, ry + 8 * S);
                using (var lp = new Pen(Theme.Line2))
                    foreach (var f in v.Why)
                    {
                        string tag = L.T(f.Src) + " · " + (f.Kept ? Checkups.Ago(f.At) : L.T("now")); var ts = g.MeasureString(tag, Draw.fTiny); var tr = new RectangleF(x + lw - 16 * S - ts.Width - 16 * S, ry + 8 * S, ts.Width + 16 * S, 20 * S);
                        Theme.Stroke(g, tr, 10 * S, Theme.Line, 1); using (var tb = new SolidBrush(f.Kept ? Theme.Muted : Theme.BlueText)) g.DrawString(tag, Draw.fTiny, tb, tr.X + 8 * S, tr.Y + (20 * S - ts.Height) / 2);
                        if (f.SrcId != "" && !f.SrcId.StartsWith("flow:", StringComparison.Ordinal) && f.SrcId != "decide") { string go = "tool:" + f.SrcId; Act(guideCanvas, tr, delegate { FixGo(go); }); }
                        Draw.LvDot(g, f.Lv, x + 16 * S, ry + 13 * S, 9 * S, 9 * S);
                        float tw = tr.X - x - 44 * S;
                        g.DrawString(f.Name + (f.Area != "" ? "  ·  " + L.T(f.Area) : ""), Draw.fBodyB, ink, new RectangleF(x + 34 * S, ry + 6 * S, tw, 20 * S), nowrap);
                        g.DrawString(f.Val, Draw.fSmall, muted, new RectangleF(x + 34 * S, ry + 28 * S, tw, 18 * S), nowrap);
                        ry += rowH; if (ry < why.Bottom - 2) g.DrawLine(lp, x + 16 * S, ry, x + lw - 16 * S, ry);
                    }
                float rx = two ? x + lw + 12 * S : x, ry2 = two ? wy : why.Bottom + 12 * S;
                float doH = 40 * S + Math.Max(1, v.Do.Count + 1) * 44 * S + 34 * S + Math.Max(1, v.RuledOut.Count) * 26 * S + 10 * S;
                var right = new RectangleF(rx, ry2, rw, doH); Kit.Box(g, right, 14 * S);
                g.DrawString(L.T("Do this"), Draw.fBodyB, sub, rx + 16 * S, ry2 + 12 * S); float dy = ry2 + 40 * S; int k = 1;
                foreach (var dd in v.Do.Concat(new[] { new KeyValuePair<string, string>(L.T("Check again after"), "@again") }))
                {
                    float bw2 = 0;
                    if (dd.Value != "")
                    {
                        string bt = dd.Value == "@again" ? L.T("Run again") : L.T("Open"); var bs = g.MeasureString(bt, Draw.fBtn); var br = new RectangleF(rx + rw - 16 * S - bs.Width - 24 * S, dy + 4 * S, bs.Width + 24 * S, 32 * S);
                        Theme.Fill(g, br, 10 * S, Theme.Card); Theme.Stroke(g, br, 10 * S, Theme.Line, 1); using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString(bt, Draw.fBtn, bb, br.X + 12 * S, br.Y + (32 * S - bs.Height) / 2);
                        string go = dd.Value; string cid = d != null ? d.Id : ""; Act(guideCanvas, br, delegate { if (go == "@again") StartCheckup(cid); else FixGo(go); }); bw2 = br.Width + 8 * S;
                    }
                    g.DrawString(k++ + ". " + dd.Key, Draw.fBody, ink, new RectangleF(rx + 16 * S, dy + 10 * S, rw - 32 * S - bw2, 22 * S), nowrap); dy += 44 * S;
                }
                dy += 8 * S; g.DrawString(L.T("Ruled out"), Draw.fBodyB, sub, rx + 16 * S, dy); dy += 28 * S;
                if (v.RuledOut.Count == 0) { g.DrawString(L.T("Nothing yet"), Draw.fSmall, muted, rx + 16 * S, dy); dy += 26 * S; }
                foreach (var ro in v.RuledOut) { Draw.LvDot(g, 0, rx + 16 * S, dy + 5 * S, 8 * S, 8 * S); g.DrawString(ro, Draw.fSmall, sub, new RectangleF(rx + 32 * S, dy, rw - 48 * S, 18 * S), nowrap); dy += 26 * S; }
                y = Math.Max(why.Bottom, right.Bottom) + 16 * S;
                g.DrawString(L.T("Each fact says which tool it came from and when - grey ones were fresh enough to reuse. Nothing was changed on this PC."), Draw.fSmall, muted, new RectangleF(x, y, w, 20 * S), nowrap);
                SetNeed(guideCanvas, new Size(0, (int)(y + 40 * S)));
            }
        }
    }
}
