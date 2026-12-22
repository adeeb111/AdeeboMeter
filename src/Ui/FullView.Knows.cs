// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// 1.1.9 (Adeeb, 19 Dec): the Toolbox's tools on the pages they belong to (My PC, My Internet - "just giving more ways to see the
// tools"), Home's "Something you may not know", and who used the camera, microphone and location on the Security page.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        internal static bool CareBusy { get { return careBusy; } }
        static readonly string[] SoftWhen = { "Off", "When I'm away", "After 7:00", "After 12:00", "After 18:00", "After 22:00" }, SoftMins = { "2 minutes", "5 minutes", "10 minutes" };
        static readonly int[] SoftHours = { -2, -1, 7, 12, 18, 22 }, SoftMinN = { 2, 5, 10 };

        // ================================================================ a page's own tools: one line a group, the tools as chips
        // id, name, icon, the Toolbox groups (TbLayout) it shows
        static readonly string[][] PcToolGroups = {
            new[] { "pct.hw", "Hardware", "board", "HARDWARE NERDS|PARTS & LINKS" },
            new[] { "pct.pc", "Health and fixes", "pc", "THE PC" },
            new[] { "pct.win", "Windows", "win", "WINDOWS|INSIDE WINDOWS" } };
        static readonly string[][] NetToolGroups = {
            new[] { "nett.reach", "Path and reach", "route", "PATH & ROUTING|IS IT REACHABLE?" },
            new[] { "nett.speed", "Speed", "chart", "SPEED & QUALITY" },
            new[] { "nett.names", "Names and time", "dns", "NAMES & TIME" },
            new[] { "nett.lan", "Your network", "rack", "ON YOUR NETWORK" },
            new[] { "nett.time", "Over time and privacy", "clock", "OVER TIME|PRIVACY & IPV6" } };
        readonly HashSet<string> toolGroupsOpen = new HashSet<string>(StringComparer.Ordinal);
        // a chip's dot: what the tool last found (7 days), hollow when it wasn't run. A click opens the tool in the Toolbox
        float PaintToolGroups(Graphics g, DB canvas, float x, float y, float w, string[][] groups)
        {
            var tools = Tools2();
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var lp = new Pen(Theme.Line2))
            {
                g.DrawString(L.T("Tools"), Draw.fHead, ink, x, y); y += 34 * S;
                float chipH = 28 * S, step = 34 * S, left = x + 62 * S, right = x + w - 20 * S, fh = Draw.fSmall.GetHeight(g);
                // laid out first (the card is drawn under them): each group's chips, row by row
                var plan = new List<Tuple<string[], List<Tuple<Tool, RectangleF>>, int, float, RectangleF>>(); float ty = y;
                foreach (var gr in groups)
                {
                    var names = gr[3].Split('|'); var mine = names.SelectMany(n => tools.Where(t => t.Group == n && (!SnmpView(t.Id) || t.Id == "snmp"))).ToList(); if (mine.Count == 0) continue;
                    bool open = toolGroupsOpen.Contains(gr[0]); var chips = new List<Tuple<Tool, RectangleF>>(); float cx = left, cy = ty + 54 * S; RectangleF more = RectangleF.Empty;
                    string mt = "+" + mine.Count + " " + L.T("more"); float mw = g.MeasureString(mt, Draw.fSmall).Width + 20 * S;
                    for (int i = 0; i < mine.Count; i++)
                    {
                        float cw = Math.Min(right - left, g.MeasureString(L.T(mine[i].Title), Draw.fSmall).Width + 32 * S); bool last = i == mine.Count - 1;
                        if (!open && (cx + cw > right - (last ? 0 : mw + 6 * S) || chips.Count >= 6) && chips.Count > 0) { more = new RectangleF(cx, cy, mw, chipH); break; }
                        if (cx + cw > right && cx > left) { cx = left; cy += step; }
                        chips.Add(Tuple.Create(mine[i], new RectangleF(cx, cy, cw, chipH))); cx += cw + 6 * S;
                    }
                    float h = cy + chipH + 14 * S - ty; plan.Add(Tuple.Create(gr, chips, mine.Count, ty, more)); ty += h;
                }
                var card = new RectangleF(x, y, w, ty - y); Kit.Box(g, card, 14 * S);
                for (int gi = 0; gi < plan.Count; gi++)
                {
                    var p = plan[gi]; var gr = p.Item1; float gy = p.Item4, gb = gi + 1 < plan.Count ? plan[gi + 1].Item4 : ty; bool open = toolGroupsOpen.Contains(gr[0]), off = Kit.Off(g, new RectangleF(x, gy, w, gb - gy)); string gid = gr[0];
                    var head = new RectangleF(x, gy, w, 52 * S); string gname = L.T(gr[1]);
                    Act(canvas, head, delegate { if (!toolGroupsOpen.Remove(gid)) toolGroupsOpen.Add(gid); canvas.Invalidate(); }, gname);
                    if (!off)
                    {
                        Glyphs.Tile(g, gr[2], new RectangleF(x + 16 * S, gy + 12 * S, 34 * S, 34 * S), Theme.Blue, 9 * S);
                        var gs = g.MeasureString(gname, Draw.fBodyB); g.DrawString(gname, Draw.fBodyB, ink, left, gy + 19 * S); g.DrawString(p.Item3 + " " + L.T("tools"), Draw.fSmall, muted, left + gs.Width + 6 * S, gy + 21 * S);
                        using (var cp = new Pen(Theme.Sub, 1.6f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                        { float ax = x + w - 28 * S, ay = gy + 29 * S, d = open ? -1 : 1; g.DrawLines(cp, new[] { new PointF(ax - 5 * S, ay - 2.5f * S * d), new PointF(ax, ay + 2.5f * S * d), new PointF(ax + 5 * S, ay - 2.5f * S * d) }); }
                        if (gi + 1 < plan.Count) g.DrawLine(lp, x + 16 * S, gb, x + w - 16 * S, gb);
                    }
                    using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                        foreach (var c in p.Item2)
                        {
                            string id = c.Item1.Id, t = L.T(c.Item1.Title); var r = c.Item2; Act(canvas, r, delegate { FixGo("tool:" + id); }, t); Hint(canvas, r, "tb." + id);
                            if (off) continue;
                            Theme.Fill(g, r, 8 * S, Theme.Soft); var kept = ToolMemory.Latest(id, ToolMemory.View); var dot = new RectangleF(r.X + 10 * S, r.Y + 10 * S, 8 * S, 8 * S);
                            if (kept != null) Draw.LvDot(g, ToolMemory.Level(kept), dot.X, dot.Y, dot.Width, dot.Height); else using (var ob = new Pen(Theme.Line, 1.4f * S)) g.DrawEllipse(ob, dot.X, dot.Y, dot.Width, dot.Height);
                            g.DrawString(t, Draw.fSmall, sub, new RectangleF(r.X + 23 * S, r.Y + (chipH - fh) / 2, r.Width - 25 * S, fh + 2), nf);
                        }
                    if (p.Item5.Width > 0)
                    {
                        string mt = "+" + (p.Item3 - p.Item2.Count) + " " + L.T("more"); Act(canvas, p.Item5, delegate { toolGroupsOpen.Add(gid); canvas.Invalidate(); }, gname + " " + mt);
                        if (!off) { Theme.Fill(g, p.Item5, 8 * S, Theme.Soft); using (var bb = new SolidBrush(Theme.BlueText)) g.DrawString(mt, Draw.fSmall, bb, p.Item5.X + 10 * S, p.Item5.Y + (chipH - fh) / 2); }
                    }
                }
                return card.Bottom + 20 * S;
            }
        }
        // the soft run's jobs are the Toolbox's own tools with no boxes to fill, and PC Care's cards are all among them (self-test)
        internal string SoftRunCheck()
        {
            var tools = Tools2(); var ids = SoftRun.Jobs.Select(j => j.Id).Where(id => !id.StartsWith(SoftRun.SecPrefix, StringComparison.Ordinal) && !id.StartsWith(PageKeep.Prefix, StringComparison.Ordinal)).ToList();   /* a page's kept facts are no tool */
            return string.Join("; ", ids.Where(id => !tools.Any(t => t.Id == id && t.Inputs.Length == 0)).Select(id => id + ": not a tool that runs by itself").Concat(CareRun.Where(c => !ids.Contains(c)).Select(c => c + ": PC Care's card isn't in the soft run")).Concat(ids.Where(id => !ToolMemory.Keeps(id)).Select(id => id + ": its answer isn't kept")));
        }
        // every group above exists in the Toolbox (self-test)
        internal static string ToolGroupsCheck() { return string.Join(", ", PcToolGroups.Concat(NetToolGroups).SelectMany(p => p[3].Split('|')).Where(n => !TbLayout.Any(t => t[0] == n)).Concat(PcToolGroups.Concat(NetToolGroups).Select(p => p[2]).Concat(PcKnows.Senses.Select(s => s[2])).Concat(new[] { "bulb", "house" }).Where(i => !Glyphs.Has(i)).Select(i => "icon " + i))); }

        // ================================================================ Home: "Something you may not know"
        float PaintFinding(Graphics g, float x, float y, float w)
        {
            var f = Findings.Next(id => ToolMemory.Latest(id, 7 * 1440), Cfg.FindGone); if (f == null) return y;
            string a = L.T("Show me"), b = L.T("Got it"); var az = g.MeasureString(a, Draw.fBtn); var bz = g.MeasureString(b, Draw.fBtn); float bw = az.Width + bz.Width + 60 * S; bool stack = w < bw + 300 * S;
            float tw = Math.Max(100 * S, w - 70 * S - (stack ? 0 : bw)), th = Draw.Measure(f.Text, Draw.fBodyB, (int)tw).Height, hh = 32 * S + th + 14 * S + (stack ? 42 * S : 0); hh = Math.Max(64 * S, hh);
            var r = new RectangleF(x, y, w, hh); Kit.Box(g, r, 14 * S); Glyphs.Tile(g, "bulb", new RectangleF(x + 14 * S, y + 14 * S, 36 * S, 36 * S), Theme.Blue, 10 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) { g.DrawString(L.T("Something you may not know"), Draw.fSmall, mut, x + 62 * S, y + 11 * S); g.DrawString(f.Text, Draw.fBodyB, ink, new RectangleF(x + 62 * S, y + 30 * S, tw, th + 4)); }
            float by = stack ? r.Bottom - 42 * S : y + (hh - 32 * S) / 2, bx = stack ? x + 62 * S : r.Right - 14 * S - bz.Width - 20 * S - 10 * S - az.Width - 24 * S;
            var ar = new RectangleF(bx, by, az.Width + 24 * S, 32 * S); var br = new RectangleF(ar.Right + 10 * S, by, bz.Width + 20 * S, 32 * S);
            Theme.Fill(g, ar, 10 * S, Theme.BlueSoft); using (var ab = new SolidBrush(Theme.BlueText)) g.DrawString(a, Draw.fBtn, ab, ar.X + 12 * S, ar.Y + (32 * S - az.Height) / 2); using (var sb = new SolidBrush(Theme.Sub)) g.DrawString(b, Draw.fBtn, sb, br.X + 10 * S, br.Y + (32 * S - bz.Height) / 2);
            string tool = f.Tool, key = f.Key; Act(overviewCanvas, ar, delegate { CareOpen(tool); }, a + ": " + f.Text); Act(overviewCanvas, br, delegate { Cfg.FindGone = Findings.Gone(Cfg.FindGone, key); Cfg.Save(); overviewCanvas.Invalidate(); }, b);
            return r.Bottom + 18 * S;
        }

        // ================================================================ Security: who used the camera, microphone and location
        List<PcKnows.Use>[] secUse; volatile bool secUseBusy; DateTime secUseAt = DateTime.MinValue;
        void SecUseRead()
        {
            if (secUseBusy || (DateTime.UtcNow - secUseAt).TotalSeconds < 10) return; secUseBusy = true; secUseAt = DateTime.UtcNow;
            Task.Factory.StartNew(() =>
            {
                List<PcKnows.Use>[] got = null; try { got = PcKnows.Senses.Select(s => PcKnows.Uses(s[0])).ToArray(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("camera use: " + e.Message); }
                secUseBusy = false; try { BeginInvoke((Action)delegate { if (got != null) secUse = got; if (tab == "security") secCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            });
        }
        float PaintSecUse(Graphics g, float x, float y, float w)
        {
            var u = secUse; if (u == null || u.All(l => l.Count == 0)) return y;   /* nothing on record (an older Windows): no empty card */
            bool wide = w > 760 * S; int cols = wide ? 3 : 1, most = 4; float gap = 24 * S, cw = (w - 36 * S - (cols - 1) * gap) / cols, rowH = 28 * S; int rows = Math.Max(1, u.Max(l => Math.Min(most, l.Count)));
            float[] hs = u.Select(l => 40 * S + (wide ? rows : Math.Max(1, Math.Min(most, l.Count))) * rowH).ToArray(); float hh = 46 * S + (wide ? hs.Max() : hs.Sum()) + 8 * S; var card = new RectangleF(x, y, w, hh); Kit.Box(g, card, 14 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var lb = new SolidBrush(Theme.BlueText)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                string all = L.T("See all") + " ›"; var az = g.MeasureString(all, Draw.fSmall); var ar = new RectangleF(card.Right - 18 * S - az.Width, y + 17 * S, az.Width, az.Height);
                g.DrawString(L.T("Who used your camera, microphone and location"), Draw.fBodyB, ink, new RectangleF(x + 18 * S, y + 15 * S, w - az.Width - 48 * S, 22 * S), nf);
                g.DrawString(all, Draw.fSmall, lb, ar.X, ar.Y); Act(secCanvas, ar, delegate { FixGo("run:camuse"); }, L.T("See all"));
                for (int i = 0; i < u.Length && i < PcKnows.Senses.Length; i++)
                {
                    var s = PcKnows.Senses[i]; float cx = x + 18 * S + (wide ? i * (cw + gap) : 0), cy = y + 46 * S + (wide ? 0 : hs.Take(i).Sum());
                    Glyphs.Draw(g, s[2], new RectangleF(cx, cy + 6 * S, 18 * S, 18 * S), Theme.BlueText); g.DrawString(L.T(s[1]), Draw.fSmall, mut, cx + 26 * S, cy + 7 * S); cy += 34 * S;
                    if (u[i].Count == 0) { g.DrawString(L.T("No app on record"), Draw.fSmall, mut, cx, cy + 4 * S); continue; }
                    foreach (var one in u[i].Take(most))
                    {
                        string when = one.Now ? L.T("using it now") : PcKnows.When(one.At, DateTime.Now); var wz = g.MeasureString(when, Draw.fSmall);
                        g.DrawString(one.App, Draw.fBody, ink, new RectangleF(cx, cy + 3 * S, cw - wz.Width - 10 * S, 22 * S), nf); using (var wb = new SolidBrush(one.Now ? Theme.BlueText : Theme.Muted)) g.DrawString(when, Draw.fSmall, wb, cx + cw - wz.Width, cy + 5 * S); cy += rowH;
                    }
                }
            }
            return card.Bottom + 14 * S;
        }
    }
}
