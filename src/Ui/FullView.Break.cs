// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet › Where's the break? (its own tab since 5 Dec, Adeeb: "outside of its own section") (5 Dec 2026, Adeeb's go): one press - the quick ladder (BreakCheck, ~10 s) names the
// break first, then the full check (LayerCheck, about a minute) fills eight layer tiles, PC Care's way: the icon in its result's
// colour, the layer and its tag (L1-L7), the state word, one line. A click on a tile shows its facts, each with the tool it came from.
// Under the tiles, the quick ladder step by step.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        Panel breakPage; DB breakCanvas;
        Panel BuildBreakPage()
        {
            breakPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            breakCanvas = new DB { Name = "breakCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            breakCanvas.Paint += delegate(object s, PaintEventArgs e)
            {
                Prep(e.Graphics); e.Graphics.TranslateTransform(breakCanvas.AutoScrollPosition.X, breakCanvas.AutoScrollPosition.Y); Begin(breakCanvas);
                float x = 24 * S, y = 18 * S, w = breakCanvas.ClientSize.Width - 48 * S;
                y = Kit.Header(e.Graphics, x, y, w, "route", "Where's the break?", "One press finds where your connection breaks, then checks every layer from the link to the web.", "dest") + 10 * S;
                y = PaintOutBreak(e.Graphics, x, y, w); Need(breakCanvas, y + 16 * S);
            };
            Wire(breakCanvas); breakPage.Controls.Add(breakCanvas);
            return breakPage;
        }
        BreakResult breakRes, breakOld; LayerResult layerRes, layerOld; /* the last finished walk, shown until the new one is whole */ volatile bool breakBusy, breakStop; string breakSel = "";
        static readonly string[] BreakNames = { "This PC", "Your router", "Your provider", "Name lookups", "Big sites", "Your apps' servers" };   /* translated where drawn (L.T) */

        // the page opens on the last walk (its own, or the daily soft run's) with its time
        bool breakAsked;
        void BreakShown()
        {
            if (breakBusy || breakAsked) return;
            if (breakRes != null) { var peek = ToolMemory.Latest(PageKeep.Prefix + "break", ToolMemory.View); if (peek == null || peek.At <= breakRes.At.AddMinutes(3)) return; }   /* 22 Dec: a window left open for days shows the soft run's newer walk (a walk is kept when it ends, up to 3 minutes after its own time) */
            breakAsked = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                BreakResult r = null; LayerResult lr = null;
                try { var k = PageKeep.Kept("break"); r = PageKeep.ToBreak(PageKeep.Unrow<PageKeep.Break>(k), out lr); if (r != null) r.At = k.At; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("break kept: " + e.Message); }
                try { BeginInvoke((Action)delegate { breakAsked = false; if (IsDisposed || r == null || breakRes != null && breakRes.At >= r.At || breakBusy) return; breakRes = r; layerRes = lr; breakCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            });
        }
        void StartBreak()
        {
            if (breakBusy) return;
            if (breakRes != null && breakRes.Done) { breakOld = breakRes; layerOld = layerRes; } var r = new BreakResult(); var lr = new LayerResult(); breakRes = r; layerRes = lr; breakSel = ""; breakBusy = true; breakStop = false; breakCanvas.Invalidate();
            var apps = MyNet.Current.Top.ToList(); var tools = Tools2();
            Action changed = delegate { try { BeginInvoke((Action)(() => { if (tab == "break") breakCanvas.Invalidate(); })); } catch (InvalidOperationException) { } };
            new Thread(() =>
            {
                var __bz = Busy.Begin(L.T("Looking for the break"));
                try
                {
                    BreakCheck.Run(M, r, apps, changed, () => breakStop || IsDisposed);
                    LayerCheck.Run(M, r, lr,
                        (id, ins) => { var t = tools.FirstOrDefault(z => z.Id == id); return t == null ? null : t.Do(ins, new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(45) }); },
                        id => { var t = tools.FirstOrDefault(z => z.Id == id); return t != null ? t.Title : id; }, changed, () => breakStop || IsDisposed);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("break: " + e.Message); if (!r.Done) { r.Verdict = L.T("The check stopped - try again"); r.Level = 1; r.Done = true; } lr.Done = true; }
                finally { BreakEnd(r, lr, breakStop); breakBusy = false; __bz.End(); changed(); }
                if (r.Done && lr.Done && r.Verdict != "" && !breakStop && !IsDisposed) try { PageKeep.Keep("break", PageKeep.Of(r, lr)); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("break keep: " + e.Message); }
            }) { IsBackground = true, Name = "break", Priority = ThreadPriority.BelowNormal }.Start();
        }

        // stopped before it was whole: the last finished walk comes back
        void BreakEnd(BreakResult r, LayerResult lr, bool stopped)
        {
            if (stopped && breakOld != null && breakRes == r) { breakRes = breakOld; layerRes = layerOld; }
            breakOld = null; layerOld = null;
        }

        internal static bool BreakPast(int level, DateTime at, DateTime now) { return level > 0 && Math.Abs((now - at).TotalSeconds) >= 60; }
        float PaintOutBreak(Graphics g, float x, float y, float w)
        {
            var r = breakRes; var lr = layerRes; var ro = breakOld; var lo = layerOld; bool prev = r != null && !r.Done && ro != null;   /* prev: the last verdict stays while the next one is worked out */
            // ---- the verdict (or what pressing does), the button on the right
            string head = r == null ? L.T("Find where your connection breaks") : prev ? ro.Verdict : !r.Done ? L.T("Looking for the break...") : r.Verdict;
            string sure = r != null && r.Done && r.Basis != "" ? (r.Sure ? L.T("Confirmed") : L.T("Likely")) + " · " + r.Basis + ". " : "";   /* IDEA-001: how sure, and on what */
            string body = r == null ? L.T("One press walks out from this PC - router, provider, name lookups, big sites, your apps' servers - and names the first step that fails. Then it checks every layer, link to web, with the tools the app already has. About a minute.") : !r.Done ? "" : r.Why;
            if (r != null && r.Done && lr != null && !lr.Done) body = (body + " " + L.T("Now checking layer by layer") + (lr.Status != "" ? ": " + lr.Status : "...")).Trim();
            if (r != null && r.Done && lr != null && lr.Done) body = (body + " " + LayerSummary(lr)).Trim();   /* the full check's own line, so the headline never hides a problem tile */
            if (sure != "") body = sure + body;
            if (r != null && r.Done && !breakBusy) body = KeptText(r.At, false, DateTime.Now) + ". " + body;   /* a kept walk says how old it is */
            if (prev) body = KeptText(ro.At, true, DateTime.Now) + " " + ro.Why;
            int lv = r == null ? 3 : prev ? ro.Level : !r.Done ? -2 : r.Level;
            /* 22 Dec: "your DNS server isn't answering" stood in red, with no time, under "It works again now" - a problem found a minute ago or more is said with its time, and not in the colour of one that is there now */
            if (r != null && r.Done && !breakBusy && BreakPast(r.Level, r.At, DateTime.Now)) { head = r.At.ToString(Draw.Loc(r.At.Date == DateTime.Today ? "HH:mm" : "d MMM HH:mm"), CultureInfo.CurrentCulture) + " · " + head; lv = 3; }
            float bw = 0; string bl = breakBusy ? L.T("Stop") : r == null ? L.T("Find the break") : L.T("Check again");
            bw = g.MeasureString(bl, Draw.fBody).Width + 28 * S;
            float tw = w - bw - 48 * S, bh = body == "" ? 0 : Draw.Measure(body, Draw.fSmall, (int)tw).Height, hh = Math.Max(26 * S, Draw.Measure(head, Draw.fHead, (int)tw).Height);   /* a long French or Arabic verdict wraps, never cut (review 5 Dec) */
            var vb = new RectangleF(x, y, w, Math.Max(64 * S, 18 * S + hh + bh + 22 * S));
            Color bg = lv == -2 ? Theme.BlueSoft : lv == 3 ? Theme.Soft : Theme.LvSoft(lv), fg = lv == -2 ? Theme.BlueDark : lv == 3 ? Theme.Ink : Theme.LvText(lv);
            Theme.Fill(g, vb, 12 * S, bg);
            using (var b = new SolidBrush(fg)) g.DrawString(head, Draw.fHead, b, new RectangleF(x + 16 * S, y + 12 * S, tw, hh + 2));
            if (body != "") using (var b = new SolidBrush(lv == 3 ? Theme.Sub : fg)) g.DrawString(body, Draw.fSmall, b, new RectangleF(x + 16 * S, y + 14 * S + hh, tw, bh + 4));
            var br = new RectangleF(vb.Right - 16 * S - bw, y + 16 * S, bw, 32 * S);
            using (var tb = new SolidBrush(Kit.Btn(g, br, !breakBusy))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(bl, Draw.fBody, tb, br, cf);
            Act(breakCanvas, br, breakBusy ? (Action)delegate { breakStop = true; } : StartBreak, bl);
            // the strip of eight, one part a layer, in the order of the tiles (grey = not checked or skipped)
            if (lr != null)
            {
                float sx = x + 16 * S, sy = vb.Bottom - 14 * S, segW = Math.Min(40 * S, (tw - 7 * 4 * S) / 8);
                foreach (var l in lr.Layers) { Theme.Fill(g, new RectangleF(sx, sy, segW, 4 * S), 2 * S, l.State == 2 && l.Lv >= 0 && l.Lv <= 2 ? Theme.Lv(l.Lv) : l.State == 1 ? Theme.Blue : Theme.Line); sx += segW + 4 * S; }
            }
            y = vb.Bottom + 14 * S;

            // ---- the eight layers (PC Care's tiles)
            var layers = lr != null ? lr.Layers : new LayerResult().Layers;
            int cols = w > 1000 * S ? 4 : w > 480 * S ? 2 : 1; float gap = 10 * S, cw = (w - (cols - 1) * gap) / cols, ch = 84 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    var l = layers[i]; var tr = new RectangleF(x + (i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch); string id = l.Id; bool open = breakSel == id;
                    int shown = l.State == 2 && l.Lv >= 0 && l.Lv <= 2 ? l.Lv : -1;
                    string state = lr == null || l.State == 0 ? (lr == null ? "" : L.T("Waiting...")) : l.State == 1 ? L.T("Checking...") : l.State == 3 ? L.T("Skipped") : shown == 2 ? L.T("Problem") : shown == 1 ? L.T("Look") : shown == 0 ? L.T("Fine") : L.T("Checked");
                    string line = lr == null ? L.T(LayerWhat(id)) : l.State == 2 || l.State == 3 ? l.Line : ""; if (line == "" && lo != null) { var ol = lo.Get(id); if (ol != null) line = ol.Line; }
                    Color ic = shown >= 0 ? Theme.Lv(shown) : l.State == 1 ? Theme.Blue : Theme.Muted;
                    Theme.Fill(g, tr, 14 * S, Theme.Card); if (open) Theme.Fill(g, tr, 14 * S, Color.FromArgb(Theme.Dark ? 22 : 14, ic));
                    Theme.Stroke(g, tr, 14 * S, open ? ic : (Theme.Dark ? Theme.Line : Theme.Line2), 1);
                    var ir = new RectangleF(tr.X + 12 * S, tr.Y + 12 * S, 30 * S, 30 * S); Glyphs.Tile(g, l.Glyph, ir, ic, 8 * S);
                    float sw = g.MeasureString(state, Draw.fSmall).Width;
                    using (var sb = new SolidBrush(shown >= 0 ? Theme.LvText(shown) : Theme.Muted)) g.DrawString(state, Draw.fSmall, sb, tr.Right - 12 * S - sw, tr.Y + 16 * S);
                    float tx = ir.Right + 10 * S; string nm = L.T(l.Name); var ns = g.MeasureString(nm, Draw.fBodyB);
                    g.DrawString(nm, Draw.fBodyB, ink, new RectangleF(tx, tr.Y + 14 * S, tr.Right - tx - sw - 18 * S, 22 * S), nf);
                    if (tx + ns.Width + 30 * S < tr.Right - sw - 14 * S) { var tg = new RectangleF(tx + ns.Width + 6 * S, tr.Y + 17 * S, g.MeasureString(l.Tag, Draw.fTiny).Width + 10 * S, 16 * S); Theme.Fill(g, tg, 4 * S, Theme.Soft); using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(l.Tag, Draw.fTiny, mut, tg, cf); }
                    using (var lb = new SolidBrush(shown >= 0 ? Theme.Sub : Theme.Muted)) g.DrawString(line, Draw.fSmall, lb, new RectangleF(tr.X + 12 * S, tr.Y + 52 * S, tr.Width - 24 * S, 20 * S), nf);
                    if (lr != null && (l.State == 2 || l.State == 3)) Act(breakCanvas, tr, delegate { breakSel = breakSel == id ? "" : id; breakCanvas.Invalidate(); }, nm + ", " + state);
                }
                y += ((layers.Length + cols - 1) / cols) * (ch + gap) + 4 * S;

                // ---- the open tile: its facts, worst first, each with the tool it came from
                var sel = lr != null && breakSel != "" ? lr.Get(breakSel) : null;
                if (sel != null)
                {
                    var facts = sel.FactsCopy().OrderBy(f => f[0] == "2" ? 0 : f[0] == "1" ? 1 : 2).ToList();
                    var card = new RectangleF(x, y, w, 48 * S + Math.Max(1, facts.Count) * 26 * S); Kit.Box(g, card, 12 * S);
                    g.DrawString(L.T(sel.Name) + "  ·  " + sel.Tag, Draw.fBodyB, ink, x + 16 * S, y + 14 * S);
                    float fy = y + 42 * S, half = (w - 32 * S) * 0.62f;
                    if (facts.Count == 0) g.DrawString(sel.State == 3 ? sel.Line : L.T("nothing to report"), Draw.fSmall, mut, x + 16 * S, fy);
                    foreach (var f in facts)
                    {
                        int flv = int.Parse(f[0], CultureInfo.InvariantCulture);
                        using (var db = new SolidBrush(flv <= 2 ? Theme.Lv(flv) : Theme.Track)) g.FillEllipse(db, x + 16 * S, fy + 5 * S, 8 * S, 8 * S);
                        string t = f[1] + (f[2] != "" ? ": " + f[2] : "");
                        using (var tb = new SolidBrush(flv == 2 ? Theme.LvText(2) : Theme.Ink)) g.DrawString(t, Draw.fSmall, tb, new RectangleF(x + 32 * S, fy, half, 20 * S), nf);
                        using (var rf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, Alignment = StringAlignment.Far })
                            g.DrawString(f[3], Draw.fSmall, mut, new RectangleF(x + 40 * S + half, fy, w - 56 * S - half, 20 * S), rf);
                        fy += 26 * S;
                    }
                    y = card.Bottom + 14 * S;
                }
            }

            // ---- the quick ladder, step by step
            if (r != null)
            {
                using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(L.T("The way out, step by step"), Draw.fBodyB, ib, x, y + 4 * S);
                y += 30 * S;
                var card = new RectangleF(x, y, Math.Min(w, 760 * S), 6 * 44 * S + 8 * S); Kit.Box(g, card, 12 * S);
                float py = y + 4 * S, px = x + 16 * S, pw = card.Width - 32 * S;
                using (var ink = new SolidBrush(Theme.Ink)) using (var lp = new Pen(Theme.Line2))
                using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                using (var rf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, Alignment = StringAlignment.Far })
                    for (int i = 0; i < 6; i++)
                    {
                        int sl = r.Lv[i]; bool at = r.Done && r.BreakAt == i;
                        if (at) Theme.Fill(g, new RectangleF(px - 8 * S, py, pw + 16 * S, 44 * S), 8 * S, Theme.LvSoft(r.Level));
                        if (i > 0) g.DrawLine(lp, px, py, px + pw, py);
                        var dr = new RectangleF(px, py + 17 * S, 10 * S, 10 * S);
                        if (sl == -2) using (var p = new Pen(Theme.Blue, 2 * S)) g.DrawEllipse(p, dr);
                        else using (var db = new SolidBrush(sl < 0 || sl == 3 ? Theme.Track : Theme.Lv(sl))) g.FillEllipse(db, dr);
                        Kit.Icon(g, BreakResult.Icons[i], new RectangleF(px + 22 * S, py + 12 * S, 20 * S, 20 * S), sl < 0 || sl == 3 ? Theme.Muted : Theme.Sub);
                        g.DrawString(L.T(BreakNames[i]), at ? Draw.fBodyB : Draw.fBody, ink, new RectangleF(px + 52 * S, py + 12 * S, pw * 0.4f, 22 * S), nf);
                        string v = sl == -2 ? L.T("checking...") : r.Val[i]; if (sl == -1 && ro != null && string.IsNullOrEmpty(v)) v = ro.Val[i];
                        using (var vb2 = new SolidBrush(sl == 2 ? Theme.LvText(2) : sl < 0 ? Theme.Muted : Theme.Sub)) g.DrawString(v, Draw.fSmall, vb2, new RectangleF(px + 52 * S + pw * 0.4f, py + 13 * S, pw * 0.6f - 52 * S, 20 * S), rf);
                        py += 44 * S;
                    }
                y = card.Bottom + 12 * S;
            }
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T("Runs when you press it, and in the daily background check. The big sites are public servers reached by address; the layers use a well-known site; your apps' servers are the busiest ones Internet traffic saw. Nothing about this PC is sent."), Draw.fSmall, mb, new RectangleF(x, y, Math.Min(w, 900 * S), 56 * S));
            return y + 62 * S;
        }
        // "Full check: 1 problem (Names) · 1 to look at (Addressing)" - or all fine, or how many were skipped
        internal static string LayerSummary(LayerResult lr)
        {
            var bad = lr.Layers.Where(l => l.State == 2 && l.Lv == 2).Select(l => L.T(l.Name)).ToList(); var look = lr.Layers.Where(l => l.State == 2 && l.Lv == 1).Select(l => L.T(l.Name)).ToList();
            int fine = lr.Layers.Count(l => l.State == 2 && Levels.IsFine(l.Lv)), skipped = lr.Layers.Count(l => l.State == 3), notRun = lr.Layers.Count(l => l.State == 0 || l.State == 1);   /* T94-7: layers a Stop left unreached */
            int unknown = lr.Layers.Count(l => l.State == 2 && !Levels.IsFine(l.Lv) && l.Lv != Levels.Look && l.Lv != Levels.Bad);   /* 16 Dec: a layer that couldn't be checked was counted as fine */
            var parts = new List<string>();
            if (bad.Count > 0) parts.Add(string.Format(bad.Count == 1 ? L.T("1 problem ({0})") : L.T("{1} problems ({0})"), string.Join(", ", bad), bad.Count));
            if (look.Count > 0) parts.Add(string.Format(L.T("{1} to look at ({0})"), string.Join(", ", look), look.Count));
            if (parts.Count == 0 && unknown == 0 && skipped == 0 && notRun == 0) parts.Add(string.Format(L.T("all {0} layers fine"), fine));
            else if (parts.Count == 0) parts.Add(string.Format(L.T("{0} fine"), fine));
            if (unknown > 0) parts.Add(string.Format(L.T("{0} couldn't be checked"), unknown));
            if (skipped > 0) parts.Add(string.Format(L.T("{0} skipped"), skipped));
            if (notRun > 0) parts.Add(string.Format(L.T("{0} not checked (stopped)"), notRun));
            return L.T("Full check") + ": " + string.Join(" · ", parts);
        }
        // before the first run: what each layer looks at
        static string LayerWhat(string id)
        {
            switch (id)
            {
                case "link": return "Wi-Fi or cable, drops";
                case "local": return "your router, address clashes";
                case "addr": return "IPv4 and IPv6";
                case "path": return "the hops on the way";
                case "mtu": return "the biggest packet that passes";
                case "transport": return "TCP and ping";
                case "names": return "DNS, encrypted DNS";
                default: return "HTTPS, certificate, proxy";
            }
        }
    }
}
