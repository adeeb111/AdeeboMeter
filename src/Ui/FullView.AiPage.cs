// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "yes, build it" - the AI agent view, two tabs, icons, an AI look kept quiet): on the bar only when an AI app or
    // agent is on this PC (AiApps).
    //   Now     - is the PC free for heavy work; who uses the CPU, memory and the graphics card's memory (agents / you / free -
    //             the one bold element); each agent as a row that opens in place (no hover); what fits now and a speed test;
    //             today's cost (your plans + power at your price, ≈ when estimated) and tokens (with Count tokens on)
    //   History - agent hours for 7 days, what happened (crashes, a local model on the internet, ran during a call or a game),
    //             each agent's week, this month's cost, the AI folders on disk, the speed tests
    // One indigo accent for this view (its bar colour); the rest is the app's own greys, amber only for a problem. No animation
    // (no loop on a page left open). Numbers are read off the UI thread; nothing runs for the page when it's closed.
    sealed partial class FullView
    {
        Panel aiPage; DB aiCanvas; long aiNavVer = -1, aiVer = -1; string aiTab = "now"; readonly HashSet<string> aiOpenRows = new HashSet<string>(StringComparer.Ordinal);
        static readonly Color AiInk = Theme.C("#534AB7"), AiSoftL = Theme.C("#EEEDFE"), AiSoftD = Theme.C("#2A2750"), AiBar = Theme.C("#7F77DD"), AiBar2 = Theme.C("#AFA9EC");
        static Color AiSoft { get { return Theme.Dark ? AiSoftD : AiSoftL; } }
        static Color AiText { get { return Theme.Dark ? Theme.C("#CECBF6") : AiInk; } }
        Panel BuildAiPage()
        {
            aiPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            aiCanvas = new DB { Name = "aiCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            aiCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, aiCanvas, () => PaintAi(e.Graphics)); }; Wire(aiCanvas);
            aiPage.Controls.Add(aiCanvas);
            return aiPage;
        }
        void AiTick()
        {
            AiApps.Tick(); Agents.PageOpen = tab == "ai" && Visible;
            long v = System.Threading.Interlocked.Read(ref AiApps.Ver);
            if (v != aiNavVer) { aiNavVer = v; AiOnBar(); if (navStrip != null) BuildNavBar(); }
            if (tab != "ai" || aiCanvas == null) return;
            if (Agents.PageOpen) Agents.Tick(M);
            long av = System.Threading.Interlocked.Read(ref Agents.Ver) * 31 + (AgentLab.Testing ? 1 : 0);
            if (av != aiVer) { aiVer = av; aiCanvas.Invalidate(); }
        }
        static void AiOnBar()
        {
            if (Cfg.AiBar) return;   /* 21 Dec (Adeeb): on the bar once for everyone, not only with an AI app */
            Cfg.AiBar = true; var l = Cfg.NavClean(Cfg.Nav).Split(',').Where(z => z != "").ToList();
            if (!l.Contains("ai") && l.Count < Cfg.NavMax) { int at = l.IndexOf("time"); if (at < 0) l.Add("ai"); else l.Insert(at, "ai"); Cfg.Nav = Cfg.NavClean(string.Join(",", l)); }
            Cfg.Save();
        }

        void PaintAi(Graphics g)
        {
            g.TranslateTransform(aiCanvas.AutoScrollPosition.X, aiCanvas.AutoScrollPosition.Y);
            float x = 22 * S, y = 16 * S, w = aiCanvas.ClientSize.Width - 44 * S; Begin(aiCanvas);
            var nw = Agents.Current;
            var tile = new RectangleF(x, y, 34 * S, 34 * S); Theme.Fill(g, tile, 9 * S, AiSoft); Ico(g, "ai", new RectangleF(tile.X + 7 * S, tile.Y + 7 * S, 20 * S, 20 * S), AiText);
            using (var ink = new SolidBrush(Theme.Ink)) Txt(g, L.T("AI agents"), Draw.fTitle, ink, x + 46 * S, y + (34 * S - Draw.fTitle.GetHeight(g)) / 2);
            int lv; string verdict = AiVerdict(nw, out lv);
            var vs = g.MeasureString(verdict, Draw.fSmall); var vr = new RectangleF(x + w - vs.Width - 18 * S, y + 6 * S, vs.Width + 18 * S, 24 * S);
            Theme.Fill(g, vr, 12 * S, Theme.LvSoft(lv)); using (var vb = new SolidBrush(Theme.LvText(lv))) Txt(g, verdict, Draw.fSmall, vb, vr.X + 9 * S, vr.Y + 4 * S);
            y += 48 * S;
            float tx = x;
            foreach (var t in new[] { new[] { "now", "Now", "speed" }, new[] { "hist", "History", "time" } })
            {
                bool on = aiTab == t[0]; string label = L.T(t[1]); var ts = g.MeasureString(label, Draw.fBodyB);
                var r = new RectangleF(tx, y, ts.Width + 26 * S, 28 * S); Color c = on ? AiText : Theme.Muted;
                Ico(g, t[2], new RectangleF(r.X, r.Y + 4 * S, 16 * S, 16 * S), c);
                using (var b = new SolidBrush(c)) Txt(g, label, on ? Draw.fBodyB : Draw.fBody, b, r.X + 22 * S, r.Y + 2 * S);
                if (on) Theme.Fill(g, new RectangleF(r.X, r.Bottom - 2 * S, r.Width, 2.5f * S), 1 * S, AiText);
                string id = t[0]; Act(aiCanvas, r, delegate { aiTab = id; aiCanvas.AutoScrollPosition = Point.Empty; aiCanvas.Invalidate(); }, label);
                tx = r.Right + 18 * S;
            }
            using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, x, y + 28 * S, x + w, y + 28 * S);
            y += 42 * S;
            y = aiTab == "hist" ? AiHistory(g, x, y, w) : AiNow(g, nw, x, y, w);
            Need(aiCanvas, y + 24 * S);
        }
        static string AiVerdict(Agents.Now nw, out int lv)
        {
            string detail, why = AgentDoor.Ready(nw.CpuAll, nw.GpuUsedMb, nw.GpuTotalMb, out detail); bool blind = why == "" && double.IsNaN(nw.CpuAll); lv = blind ? 3 : why == "" ? 0 : 1;   /* one rule with the agents' readiness */
            return why == "user" ? L.T("You're busy - keep agents light") : why == "gpu" ? L.T("GPU memory almost full") : why == "cpu" ? L.T("The PC is busy") : why == "incident" ? L.T("A problem is open - keep agents light") : blind ? L.T("Not measured") : L.T("Free for heavy work");
        }

        // ================================================================== Now
        float AiNow(Graphics g, Agents.Now nw, float x, float y, float w)
        {
            bool wide = w >= 860 * S; float lw = wide ? (w - 16 * S) * 0.6f : w, rx = wide ? x + lw + 16 * S : x, rw = wide ? w - lw - 16 * S : w;
            float ly = AiUsage(g, nw, x, y, lw);
            ly = AiAgentList(g, nw, x, ly + 14 * S, lw);
            ly = AiGpu(g, nw, x, ly + 14 * S, lw);   /* 21 Dec (the GPU view) */
            float ry = wide ? y : ly + 14 * S;
            ry = AiReady(g, nw, rx, ry, rw);
            ry = AiToday(g, rx, ry + 14 * S, rw);
            ry = AiPlansCard(g, rx, ry + 14 * S, rw);   /* 21 Dec: the plans, edited on the page */
            return Math.Max(ly, ry);
        }
        // 21 Dec (Adeeb, the GPU view): who holds the graphics card's memory, how much of the loaded model spilled onto the
        // processor, which model sizes this card can run, and the room left - the shared reader (GpuNow), nothing new collected
        float AiGpu(Graphics g, Agents.Now nw, float x, float y, float w)
        {
            var s = GpuNow.Last; if (s == null || !s.Real || s.Integrated || double.IsNaN(s.DedTotalMb) || s.DedTotalMb <= 0) return y - 14 * S;
            var oll = nw == null ? null : nw.List.FirstOrDefault(a => !double.IsNaN(a.OnCpuPct)); double spill = oll == null ? double.NaN : oll.OnCpuPct;
            int rowsN = GpuNow.ModelSizes.Length; float h = 46 * S + 44 * S + (double.IsNaN(spill) || spill < 1 ? 0 : 24 * S) + 26 * S + rowsN * 24 * S + 34 * S;
            var c = AiCard(g, x, y, w, h); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "cpu", L.T("Graphics card") + " · " + Draw.Trunc(s.Name, 40), ix, iy); iy += 30 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                var bar = new RectangleF(ix, iy, iw, 16 * S); Theme.Fill(g, bar, 5 * S, Theme.Track); float bx = bar.X; var shades = new[] { AiBar, AiBar2, Color.FromArgb(120, AiBar2) };
                int si = 0; foreach (var a in s.Apps.Where(z => z.DedMb >= 64).Take(3)) { float pw = (float)(bar.Width * Math.Min(1, a.DedMb / s.DedTotalMb)); if (pw < 2 * S) continue; Theme.Fill(g, new RectangleF(bx, bar.Y, pw - 2 * S, bar.Height), 4 * S, shades[si++]); bx += pw; }
                string lead = string.Format(L.T("{0} free"), Gb(s.FreeMb())) + "   " + string.Join("   ", s.Apps.Where(z => z.DedMb >= 64).Take(3).Select(a => a.Name + " " + Gb(a.DedMb)));
                Txt(g, lead.Trim(), Draw.fTiny, muted, new RectangleF(ix, bar.Bottom + 5 * S, iw, 16 * S), nowrap); iy = bar.Bottom + 28 * S;
                if (!double.IsNaN(spill) && spill >= 1)
                {
                    using (var ab = new SolidBrush(Theme.LvText(1))) Txt(g, string.Format(L.T("{0}% of the loaded model runs on the processor - those layers run several times slower"), Math.Round(spill)), Draw.fSmall, ab, new RectangleF(ix, iy, iw, 18 * S), nowrap);
                    iy += 24 * S;
                }
                Txt(g, string.Format(L.T("If the card were free: {0} · 4-bit · 8K context"), Gb(s.DedTotalMb)), Draw.fSmall, ink, new RectangleF(ix, iy, iw, 18 * S), nowrap); iy += 24 * S;
                double card = s.DedTotalMb / 1024;
                foreach (var m in GpuNow.ModelSizes)
                {
                    int lv; string fit = GpuNow.Fits(m[1], s, out lv);
                    Txt(g, m[0].ToString("0", CultureInfo.InvariantCulture) + "B", Draw.fBodyB, ink, ix, iy - 1 * S);
                    MsBar(g, ix + 48 * S, iy + 6 * S, iw - 48 * S - 230 * S, m[1] / card, lv == 0 ? AiBar : Theme.Lv(lv));
                    Txt(g, m[1].ToString("0.#", CultureInfo.CurrentCulture) + " GB", Draw.fSmall, muted, ix + iw - 222 * S, iy);
                    using (var fb = new SolidBrush(Theme.LvText(lv))) Txt(g, L.T(fit), Draw.fSmall, fb, new RectangleF(ix + iw - 158 * S, iy, 158 * S, 18 * S), nowrap);
                    iy += 24 * S;
                }
                Txt(g, L.T("Weights + context memory + the runtime, roughly. A real model file's size wins over this."), Draw.fTiny, muted, new RectangleF(ix, iy + 4 * S, iw, 16 * S), nowrap);
            }
            return c.Bottom;
        }
        RectangleF AiCard(Graphics g, float x, float y, float w, float h) { var r = new RectangleF(x, y, w, h); Theme.Fill(g, r, 12 * S, Theme.Soft); return r; }
        void AiLabel(Graphics g, string icon, string text, float x, float y)
        {
            Ico(g, icon, new RectangleF(x, y + 1 * S, 15 * S, 15 * S), Theme.Muted);
            using (var b = new SolidBrush(Theme.Sub)) Txt(g, text, Draw.fSmall, b, x + 21 * S, y);
        }
        // the signature: one stacked bar each for the CPU, memory and the card's memory - agents, the rest of the PC, free
        float AiUsage(Graphics g, Agents.Now nw, float x, float y, float w)
        {
            bool nv = !double.IsNaN(nw.GpuTempC) || !double.IsNaN(nw.GpuWatts);
            var c = AiCard(g, x, y, w, (nv ? 172 : 150) * S); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "cpu", L.T("Who's using this PC"), ix, iy); iy += 28 * S;
            double ramAgents = nw.RamMb > 0 ? 100 * nw.AgentsMemMb / nw.RamMb : double.NaN;
            double gpuAg = nw.GpuTotalMb > 0 ? 100 * nw.AgentsGpuMb / nw.GpuTotalMb : double.NaN, gpuAll = nw.GpuTotalMb > 0 ? 100 * nw.GpuUsedMb / nw.GpuTotalMb : double.NaN;
            var rows = new[] { Tuple.Create(L.T("CPU"), nw.AgentsCpu, nw.CpuAll), Tuple.Create(L.T("Memory"), ramAgents, nw.MemPct), Tuple.Create(L.T("GPU memory"), gpuAg, gpuAll) };
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                foreach (var r in rows)
                {
                    float labW = 110 * S, valW = 78 * S; Txt(g, r.Item1, Draw.fBody, ink, new RectangleF(ix, iy, labW, 20 * S), nowrap);
                    var track = new RectangleF(ix + labW, iy + 6 * S, iw - labW - valW, 9 * S); Theme.Fill(g, track, 4.5f * S, Theme.Track);
                    double ag = double.IsNaN(r.Item2) ? 0 : Math.Max(0, Math.Min(100, r.Item2)), all = double.IsNaN(r.Item3) ? ag : Math.Max(ag, Math.Min(100, r.Item3));
                    if (all > 0) Theme.Fill(g, new RectangleF(track.X, track.Y, Math.Max(4 * S, track.Width * (float)(all / 100)), track.Height), 4.5f * S, Theme.Line);
                    if (ag > 0) Theme.Fill(g, new RectangleF(track.X, track.Y, Math.Max(4 * S, track.Width * (float)(ag / 100)), track.Height), 4.5f * S, AiBar);
                    string v = double.IsNaN(r.Item3) ? L.T("not known") : string.Format(L.T("{0} free"), Math.Round(100 - all).ToString(CultureInfo.CurrentCulture) + "%");   /* 22 Dec: "free" alone is translated as free of charge */
                    var vsz = g.MeasureString(v, Draw.fSmall); Txt(g, v, Draw.fSmall, muted, ix + iw - vsz.Width, iy + 2 * S);
                    iy += 26 * S;
                }
            if (nv)   /* NVIDIA's own reading: the card's temperature, power and how busy it is */
            {
                string t = "NVIDIA" + (double.IsNaN(nw.GpuTempC) ? "" : "  " + Math.Round(nw.GpuTempC) + "°C") + (double.IsNaN(nw.GpuWatts) ? "" : "  · " + Math.Round(nw.GpuWatts) + " W") + (double.IsNaN(nw.GpuBusyNv) ? "" : "  · " + Math.Round(nw.GpuBusyNv) + "% " + L.T("busy"));
                using (var tb = new SolidBrush(!double.IsNaN(nw.GpuTempC) && nw.GpuTempC >= Limits.GpuHotC ? Theme.LvText(1) : Theme.Muted)) Txt(g, t, Draw.fSmall, tb, ix + 110 * S, iy - 4 * S);
                iy += 18 * S;
            }
            float lx = ix + 110 * S;
            foreach (var lg in new[] { Tuple.Create(AiBar, L.T("agents")), Tuple.Create(Theme.Line, L.T("you and the rest")), Tuple.Create(Theme.Track, L.T("not in use")) })
            {
                Theme.Fill(g, new RectangleF(lx, iy + 4 * S, 9 * S, 9 * S), 2 * S, lg.Item1);
                using (var b = new SolidBrush(Theme.Muted)) Txt(g, lg.Item2, Draw.fSmall, b, lx + 13 * S, iy);
                lx += 13 * S + g.MeasureString(lg.Item2, Draw.fSmall).Width + 14 * S;
            }
            return c.Bottom;
        }
        // each agent: one row, opened in place by a click
        float AiAgentList(Graphics g, Agents.Now nw, float x, float y, float w)
        {
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (nw.List.Count == 0)
                {
                    var c0 = AiCard(g, x, y, w, 74 * S);
                    AiLabel(g, "ai", L.T("Agents"), c0.X + 14 * S, c0.Y + 12 * S);
                    string said = !Cfg.AgentWatch ? L.T("Watch AI agents is off.") : L.T("No agent running now.") + "  " + L.T("Found on this PC") + ": " + string.Join(" · ", AiApps.Found);
                    using (var m = new SolidBrush(Theme.Muted)) Txt(g, said, Draw.fBody, m, new RectangleF(c0.X + 14 * S, c0.Y + 40 * S, c0.Width - 28 * S, 22 * S), nowrap);
                    if (!Cfg.AgentWatch) using (var bl = new SolidBrush(AiText)) { var on = L.T("Turn on"); var ow = g.MeasureString(on, Draw.fBodyB).Width; var or = new RectangleF(c0.Right - 14 * S - ow, c0.Y + 40 * S, ow, 20 * S); Txt(g, on, Draw.fBodyB, bl, or.X, or.Y); Act(aiCanvas, or, delegate { Cfg.AgentWatch = true; Cfg.Save(); aiCanvas.Invalidate(); }, on); }
                    return c0.Bottom;
                }
                float rowH = 54 * S; Func<Agents.A, float> OpenH = ag => { int cols = w - 28 * S > 600 * S ? 3 : 2; return ((7 + cols - 1) / cols) * 52 * S + Math.Min(2, ag.Problems.Count) * 18 * S + 10 * S; };   /* seven tiles, then up to two problems */
                float h = 40 * S + nw.List.Sum(a => rowH + (aiOpenRows.Contains(a.Key) ? OpenH(a) : 0));
                var c = AiCard(g, x, y, w, h); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
                AiLabel(g, "ai", string.Format(L.T("Agents ({0})"), nw.List.Count), ix, iy); iy += 28 * S;
                var days0 = Days.Since(DateTime.Today); var today = days0.GroupBy(t => t.Item2).ToDictionary(t => t.Key, t => t.First().Item3);
                double shared0; var planSplit = AiCost.Split(AiCost.Plans(), AiMinutes(days0), p => p.Day, out shared0);   /* each agent's share of the plans today */
                using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var ln = new Pen(Theme.Line2))
                    foreach (var a in nw.List)
                    {
                        bool open = aiOpenRows.Contains(a.Key); var row = new RectangleF(ix, iy, iw, rowH);
                        g.DrawLine(ln, ix, iy, ix + iw, iy);
                        var it = new RectangleF(ix, iy + 11 * S, 30 * S, 30 * S); Theme.Fill(g, it, 8 * S, AiSoft); Ico(g, a.Icon, new RectangleF(it.X + 7 * S, it.Y + 7 * S, 16 * S, 16 * S), AiText);
                        Txt(g, a.Name, Draw.fBodyB, ink, ix + 40 * S, iy + 8 * S);
                        float nx = ix + 40 * S + g.MeasureString(a.Name, Draw.fBodyB).Width + 6 * S;
                        int slv = a.Problems.Count > 0 ? 1 : a.Status == "idle" ? 3 : 0; string st = L.T(a.Status == "working" ? "working" : a.Status == "generating" ? "generating" : "idle");
                        using (var sb = new SolidBrush(Theme.LvText(slv))) { g.FillEllipse(sb, nx, iy + 13 * S, 7 * S, 7 * S); Txt(g, st + " · " + AiDur(DateTime.Now - a.Since), Draw.fSmall, sb, nx + 11 * S, iy + 8 * S); }
                        var parts = new List<string> { Math.Round(a.Cpu).ToString(CultureInfo.CurrentCulture) + "% CPU", Keep.Mb((long)(a.MemMb * 1048576)), (a.Procs == 1 ? L.T("1 process") : string.Format(L.T("{0} processes"), a.Procs)) };
                        if (a.GpuMb >= 50) parts.Add(Gb(a.GpuMb) + " GPU");
                        if (a.Models != "") parts.Add(a.Models.Split(' ')[0].Split('(')[0].Replace('_', ' '));
                        Txt(g, string.Join(" · ", parts), Draw.fSmall, muted, new RectangleF(ix + 40 * S, iy + 30 * S, iw - 70 * S, 18 * S), nowrap);
                        Ico(g, open ? "back" : "go", new RectangleF(ix + iw - 16 * S, iy + 19 * S, 14 * S, 14 * S), Theme.Muted);
                        string nm = a.Key; Act(aiCanvas, row, delegate { if (!aiOpenRows.Remove(nm)) aiOpenRows.Add(nm); aiCanvas.Invalidate(); }, a.Name);
                        iy += rowH;
                        if (!open) continue;
                        Days.D d; today.TryGetValue(a.Agent, out d);   /* the day lines are per kind of agent */
                        var tiles = new List<string[]>();
                        if (!a.Local) tiles.Add(new[] { "world", L.T("AI service"), !Cfg.AiProbe ? L.T("not checked") : double.IsNaN(a.ApiMs) ? (a.ApiFails > 0 ? string.Format(L.T("{0} failed"), a.ApiFails) : "-") : Math.Round(a.ApiMs) + " ms" + (a.ApiFails > 0 ? " · " + string.Format(L.T("{0} failed"), a.ApiFails) : "") });
                        else tiles.Add(new[] { "cpu", L.T("On the CPU"), double.IsNaN(a.OnCpuPct) ? (Cfg.AiLook ? "-" : L.T("Look at Ollama is off")) : Math.Round(a.OnCpuPct) + "%" });
                        tiles.Add(new[] { "calc", L.T("Tokens today"), !Cfg.AiTokens ? L.T("off") : d != null && d.TokIn + d.TokOut > 0 ? AiTok(d.TokIn + d.TokOut) : "-" });
                        tiles.Add(new[] { "link", L.T("Connections"), a.Local ? string.Format(L.T("{0} ({1} to the internet)"), a.Conns, a.External) : a.Conns.ToString(CultureInfo.CurrentCulture) });
                        tiles.Add(new[] { "disk", L.T("Disk writes"), Keep.Mb((long)(a.WriteMb * 1048576)) });
                        tiles.Add(new[] { "speed", L.T("Power today"), d != null && d.Wh > 0 ? "≈ " + d.Wh.ToString("0", CultureInfo.CurrentCulture) + " Wh" + (Cfg.KwhPrice > 0 ? " · " + AiCost.Money(AiCost.PowerCost(d.Wh)) : "") : "-" });
                        tiles.Add(new[] { "time", L.T("Hours today"), d != null ? AiDur(TimeSpan.FromMinutes(d.Minutes)) : "-" });
                        double share; tiles.Add(new[] { "calc", L.T("Plans today"), planSplit.TryGetValue(a.Agent, out share) && share >= 0.005 ? AiCost.Money(share) : "-" });
                        int cols = iw > 600 * S ? 3 : 2; float tw = (iw - 40 * S - (cols - 1) * 8 * S) / cols, th = 46 * S;
                        for (int i = 0; i < tiles.Count; i++)
                        {
                            var tr = new RectangleF(ix + 40 * S + (i % cols) * (tw + 8 * S), iy + (i / cols) * (th + 6 * S), tw, th); Theme.Fill(g, tr, 8 * S, Theme.Card);
                            Ico(g, tiles[i][0], new RectangleF(tr.X + 8 * S, tr.Y + 7 * S, 13 * S, 13 * S), Theme.Muted);
                            Txt(g, tiles[i][1], Draw.fSmall, muted, new RectangleF(tr.X + 25 * S, tr.Y + 5 * S, tw - 30 * S, 16 * S), nowrap);
                            Txt(g, tiles[i][2], Draw.fBody, ink, new RectangleF(tr.X + 8 * S, tr.Y + 23 * S, tw - 14 * S, 20 * S), nowrap);
                        }
                        float py = iy + ((tiles.Count + cols - 1) / cols) * (th + 6 * S);
                        using (var wb = new SolidBrush(Theme.LvText(1))) foreach (var p in a.Problems.Take(2)) { Txt(g, "⚠ " + p, Draw.fSmall, wb, new RectangleF(ix + 40 * S, py, iw - 40 * S, 18 * S), nowrap); py += 18 * S; }
                        iy += OpenH(a);
                    }
                return c.Bottom;
            }
        }
        // a tick, or a cross for "not now"
        void AiMark(Graphics g, bool yes, RectangleF r, Color c)
        {
            if (yes) { Ico(g, "check", r, c); return; }
            var sm = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var p = new Pen(c, Math.Max(1.2f, r.Width / 9)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
            { float m = r.Width * 0.25f; g.DrawLine(p, r.X + m, r.Y + m, r.Right - m, r.Bottom - m); g.DrawLine(p, r.Right - m, r.Y + m, r.X + m, r.Bottom - m); }
            g.SmoothingMode = sm;
        }
        static string AiDur(TimeSpan t) { return t.TotalMinutes < 60 ? Math.Max(0, (int)t.TotalMinutes) + "m" : t.TotalHours < 24 ? (int)t.TotalHours + "h " + t.Minutes.ToString("00", CultureInfo.InvariantCulture) + "m" : (int)t.TotalDays + "d " + t.Hours + "h"; }
        static string AiTok(double n) { return n >= 1e6 ? (n / 1e6).ToString("0.#", CultureInfo.CurrentCulture) + " M" : n >= 1e3 ? (n / 1e3).ToString("0", CultureInfo.CurrentCulture) + " k" : n.ToString("0", CultureInfo.CurrentCulture); }
        static string Gb(double mb) { return (mb / 1024).ToString(Math.Abs(mb) >= 10240 ? "0" : "0.#", CultureInfo.CurrentCulture) + " GB"; }

        // what fits now, one more worker, and the speed test
        float AiReady(Graphics g, Agents.Now nw, float x, float y, float w)
        {
            double freeV = !double.IsNaN(nw.GpuTotalMb) && !double.IsNaN(nw.GpuUsedMb) ? nw.GpuTotalMb - nw.GpuUsedMb : double.NaN, freeR = nw.RamMb > 0 && !double.IsNaN(nw.MemPct) ? nw.RamMb * (100 - nw.MemPct) / 100 : 0;
            AgentLab.Refresh(freeV, freeR, nw.GpuTotalMb);
            var models = AgentLab.Models().OrderByDescending(m => m.Mb).Take(5).ToList(); var sp = AgentLab.LastSpeed;
            float h = 48 * S + Math.Max(1, models.Count) * 24 * S + 24 * S + 44 * S + (sp != null ? 22 * S : 0);
            var c = AiCard(g, x, y, w, h); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "speed", L.T("Ready for"), ix, iy); iy += 28 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var bl = new SolidBrush(AiText))
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (models.Count == 0)
                {
                    string why = Cfg.AiLook ? L.T("No local model found.") : L.T("Look at Ollama is off.");
                    Txt(g, why, Draw.fBody, muted, ix, iy);
                    if (!Cfg.AiLook) { var on = L.T("Turn on"); var ow = g.MeasureString(on, Draw.fBodyB).Width; var or = new RectangleF(ix + iw - ow, iy, ow, 20 * S); Txt(g, on, Draw.fBodyB, bl, or.X, or.Y); Act(aiCanvas, or, delegate { Cfg.AiLook = true; Cfg.Save(); aiCanvas.Invalidate(); }, on); }
                    iy += 24 * S;
                }
                foreach (var m in models)
                {
                    int lv = m.Fit == "gpu" ? 0 : m.Fit == "partly" || m.Fit == "tight" ? 1 : 2;
                    AiMark(g, m.Fit != "no", new RectangleF(ix, iy + 2 * S, 14 * S, 14 * S), Theme.LvText(lv));
                    Txt(g, m.Name, Draw.fBody, ink, new RectangleF(ix + 22 * S, iy, iw - 150 * S, 20 * S), nowrap);
                    string fit = Gb(m.Mb) + " · " + L.T(m.Fit == "gpu" ? "on the GPU" : m.Fit == "tight" ? "may just fit" : m.Fit == "partly" ? "partly on CPU" : "not now");
                    var fs = g.MeasureString(fit, Draw.fSmall); using (var fb = new SolidBrush(Theme.LvText(lv == 0 ? 3 : lv))) Txt(g, fit, Draw.fSmall, fb, ix + iw - fs.Width, iy + 2 * S);
                    iy += 24 * S;
                }
                string whyNot; bool worker = freeR >= 2048 && (double.IsNaN(nw.CpuAll) || nw.CpuAll <= 70) && AgentDoor.Ready(nw.CpuAll, nw.GpuUsedMb, nw.GpuTotalMb, out whyNot) == "";   /* 22 Dec: a green tick stood beside "keep agents light" - one rule with the line above */
                AiMark(g, worker, new RectangleF(ix, iy + 2 * S, 14 * S, 14 * S), Theme.LvText(worker ? 0 : 1));
                Txt(g, L.T("One more agent or worker"), Draw.fBody, ink, ix + 22 * S, iy); iy += 30 * S;
                string bt = AgentLab.Testing ? L.T("Testing...") : L.T("Test speed"); var bs = g.MeasureString(bt, Draw.fBodyB);
                var br = new RectangleF(ix, iy, bs.Width + 40 * S, 30 * S); Theme.Fill(g, br, Kit.RBtn * S, AiSoft);
                Ico(g, "go", new RectangleF(br.X + 12 * S, br.Y + 8 * S, 14 * S, 14 * S), AiText); Txt(g, bt, Draw.fBodyB, bl, br.X + 30 * S, br.Y + 5 * S);
                if (!AgentLab.Testing) Act(aiCanvas, br, delegate { AgentLab.Test(() => { try { if (!IsDisposed) BeginInvoke((Action)delegate { aiVer = -1; if (aiCanvas != null) aiCanvas.Invalidate(); }); } catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; } }); aiCanvas.Invalidate(); }, bt);
                Txt(g, L.T("one short answer from your Ollama"), Draw.fSmall, muted, new RectangleF(br.Right + 10 * S, br.Y + 7 * S, Math.Max(10 * S, ix + iw - br.Right - 10 * S), 18 * S), nowrap);
                iy += 38 * S;
                if (sp != null)
                {
                    string said = sp.Error != "" ? sp.Error : string.Format(L.T("{0} tokens/s · first token {1} s · {2}"), Math.Round(sp.TokS), (sp.FirstMs / 1000).ToString("0.0", CultureInfo.CurrentCulture), sp.Model);
                    using (var sb = new SolidBrush(sp.Error != "" ? Theme.LvText(1) : Theme.Ink)) Txt(g, said, Draw.fSmall, sb, new RectangleF(ix, iy, iw, 18 * S), nowrap);
                }
            }
            return c.Bottom;
        }
        // agent minutes per kind of agent in some days (what a plan for all agents is split by)
        static Dictionary<string, double> AiMinutes(IEnumerable<Tuple<DateTime, string, Days.D>> days)
        {
            return days.GroupBy(t => t.Item2, StringComparer.OrdinalIgnoreCase).ToDictionary(t => t.Key, t => t.Sum(z => z.Item3.Minutes), StringComparer.OrdinalIgnoreCase);
        }
        // "Claude Code $5.10 · Codex $2.13 · shared $0.66"
        static string AiShareLine(Dictionary<string, double> split, double shared)
        {
            var l = split.Where(kv => kv.Value >= 0.005).OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " " + AiCost.Money(kv.Value)).ToList();
            if (shared >= 0.005) l.Add(L.T("shared") + " " + AiCost.Money(shared));
            return string.Join(" · ", l);
        }
        // a plan, one line: its name and an amount at the right
        void AiPlanLine(Graphics g, string name, string val, float ix, float iy, float iw, Brush nb, Brush vb, StringFormat nowrap)
        {
            var vs = g.MeasureString(val, Draw.fSmall); Txt(g, val, Draw.fSmall, vb, ix + iw - vs.Width, iy);
            Txt(g, name, Draw.fSmall, nb, new RectangleF(ix, iy, Math.Max(10 * S, iw - vs.Width - 10 * S), 18 * S), nowrap);
        }
        // today's money: your plans (per day) + power at your price; tokens with Count tokens on. 21 Dec (Adeeb: "how do you
        // count that"): each plan's day share, each agent's share and how it is counted, under the total
        float AiToday(Graphics g, float x, float y, float w)
        {
            var days = Days.Since(DateTime.Today); double wh = days.Sum(t => t.Item3.Wh), tok = days.Sum(t => t.Item3.TokIn + t.Item3.TokOut), power = AiCost.PowerCost(wh);
            var pl = AiCost.Plans(); double plans = pl.Sum(p => p.Day), shared; var split = AiCost.Split(pl, AiMinutes(days), p => p.Day, out shared);
            int shown = Math.Min(pl.Count, 6);
            float h = 186 * S + (pl.Count == 0 ? 0 : shown * 20 * S + (pl.Count > shown ? 18 * S : 0) + 22 * S + 38 * S);
            var c = AiCard(g, x, y, w, h); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "calc", L.T("Today"), ix, iy); iy += 26 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var bl = new SolidBrush(AiText))
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                double total = plans + (double.IsNaN(power) ? 0 : power);
                Txt(g, pl.Count == 0 && double.IsNaN(power) ? "-" : AiCost.Money(total), Draw.fHead, ink, ix, iy); iy += 34 * S;
                string sub = L.T("plans") + " " + (pl.Count == 0 ? L.T("not set") : AiCost.Money(plans)) + " · " + L.T("power") + " " + (double.IsNaN(power) ? "≈ " + wh.ToString("0", CultureInfo.CurrentCulture) + " Wh" : "≈ " + AiCost.Money(power));
                Txt(g, sub, Draw.fSmall, muted, new RectangleF(ix, iy, iw, 18 * S), nowrap); iy += 22 * S;
                if (total > 0)
                {
                    var tr = new RectangleF(ix, iy, iw, 7 * S); Theme.Fill(g, tr, 3.5f * S, Theme.Track);
                    float pf = (float)(plans / total); if (plans > 0) Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(4 * S, tr.Width * pf), tr.Height), 3.5f * S, AiBar);
                    if (!double.IsNaN(power) && power > 0) Theme.Fill(g, new RectangleF(tr.X + tr.Width * pf, tr.Y, Math.Max(3 * S, tr.Width * (1 - pf)), tr.Height), 3.5f * S, AiBar2);
                }
                iy += 16 * S;
                if (pl.Count > 0)
                {
                    foreach (var p in pl.Take(shown)) { AiPlanLine(g, p.Name, string.Format(L.T("{0} a day"), AiCost.Money(p.Day)), ix, iy, iw, ink, muted, nowrap); iy += 20 * S; }
                    if (pl.Count > shown) { Txt(g, string.Format(L.T("and {0} more"), pl.Count - shown), Draw.fSmall, muted, ix, iy); iy += 18 * S; }
                    string sh = AiShareLine(split, shared);
                    Txt(g, L.T("Each agent's share") + ": " + (sh == "" ? "-" : sh), Draw.fSmall, ink, new RectangleF(ix, iy + 2 * S, iw, 18 * S), nowrap); iy += 22 * S;
                    string how = L.T("Plans: monthly price × 12 ÷ 365 a day, all plans added.") + " " + (shared >= 0.005 ? L.T("A plan for all agents stays shared until an agent has time today.") : L.T("A plan for all agents is split by each agent's time today."));
                    Txt(g, how, Draw.fTiny, muted, new RectangleF(ix, iy, iw, 34 * S)); iy += 38 * S;
                }
                Txt(g, L.T("Tokens") + ": " + (Cfg.AiTokens ? AiTok(tok) : L.T("off")), Draw.fSmall, muted, ix, iy); iy += 26 * S;
                float lx = ix;
                foreach (var lk in new[] { Tuple.Create(L.T("Power price"), (Action)AskKwh), Tuple.Create(Cfg.AiTokens ? L.T("Stop counting tokens") : L.T("Count tokens"), (Action)delegate { Cfg.AiTokens = !Cfg.AiTokens; Cfg.Save(); aiCanvas.Invalidate(); }) })
                {
                    var ls = g.MeasureString(lk.Item1, Draw.fBodyB); var lr = new RectangleF(lx, iy, ls.Width, 20 * S);
                    if (lr.Right > ix + iw) { lx = ix; iy += 22 * S; lr = new RectangleF(lx, iy, ls.Width, 20 * S); }
                    Txt(g, lk.Item1, Draw.fBodyB, bl, lr.X, lr.Y); Act(aiCanvas, lr, lk.Item2, lk.Item1); lx = lr.Right + 16 * S;
                }
            }
            return c.Bottom;
        }
        void AskKwh()
        {
            string v = AiAsk(L.T("Power price"), L.T("What one kWh costs you, as on your power bill (for example 0.13). Power is estimated from how busy each agent keeps the processor and the graphics card - real watts only where NVIDIA reports them."), Cfg.KwhPrice > 0 ? Cfg.KwhPrice.ToString("0.####", CultureInfo.CurrentCulture) : "");
            if (v == null) return; double d;
            if (v.Trim() == "") Cfg.KwhPrice = 0; else if (double.TryParse(v.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0 && d < 100) Cfg.KwhPrice = d;
            Cfg.Save(); aiCanvas.Invalidate();
        }
        // 21 Dec (Adeeb: "I've three separate plans ... people could have a plan no one heard about, so let them write the plan
        // name and price"): the plans edited on the page. One row each - name, price a month, which agents it pays for (all, or
        // some), × to remove; then a name box, a price box and Add. The suggestions only fill in the name: prices differ by
        // country and change, so none is built in.
        //   [calc] My plans                         $255 a month · $8.38 a day
        //   Claude Max      $200 a month   Claude Code, Claude app  ›  ×
        //   ChatGPT Plus    $20 a month    All agents               ›  ×
        //   Zorblax Ultra   $35 a month    Codex                    ›  ×
        //   [ Plan name - any name ] [ Price a month ] ( + Add )
        //   (Claude Pro) (Claude Max) (ChatGPT Plus) (ChatGPT Pro) (Cursor Pro) (GitHub Copilot)
        static readonly string[] AiPlanNames = { "Claude Pro", "Claude Max", "ChatGPT Plus", "ChatGPT Pro", "Cursor Pro", "GitHub Copilot" };
        string aiDraftName = "", aiDraftPrice = "", aiPlanSaid = ""; int aiPlanOpen = -1; bool aiPlanNoSave;
        List<RectangleF> AiChips(Graphics g, IList<string> labels, float x, float y, float w)
        {
            var l = new List<RectangleF>(); float cx = x, cy = y;
            foreach (var t in labels)
            {
                float tw = g.MeasureString(t, Draw.fSmall).Width + 18 * S; if (cx > x && cx + tw > x + w) { cx = x; cy += 30 * S; }
                l.Add(new RectangleF(cx, cy, Math.Min(tw, w), 24 * S)); cx += tw + 6 * S;
            }
            return l;
        }
        void AiChip(Graphics g, RectangleF r, string text, bool on, StringFormat nowrap)
        {
            Theme.Fill(g, r, 12 * S, on ? AiSoft : Theme.Card); if (!on) Theme.Stroke(g, r, 12 * S, Theme.Line, 1);
            using (var b = new SolidBrush(on ? AiText : Theme.Ink)) Txt(g, text, on ? Draw.fBodyB : Draw.fSmall, b, new RectangleF(r.X + 9 * S, r.Y + 4 * S, r.Width - 12 * S, 18 * S), nowrap);
        }
        // a box over the page where its field is painted (mirrored in Arabic); the Flow editor's own inline box
        void AiEdit(RectangleF r, string value, Action<string> commit)
        {
            var sr = L.IsRtl ? new RectangleF(aiCanvas.ClientSize.Width - r.Right, r.Y, r.Width, r.Height) : r;
            FlowFieldEdit(aiCanvas, sr, value, false, commit);
        }
        float AiPlansCard(Graphics g, float x, float y, float w)
        {
            var plans = AiCost.Plans(); if (aiPlanOpen >= plans.Count) aiPlanOpen = -1;
            float iw = w - 28 * S; bool two = iw < 440 * S; float rowH = two ? 50 * S : 32 * S, xw = 22 * S, priceW = two ? 104 * S : 120 * S;
            var covLabels = new List<string> { L.T("All agents") }; covLabels.AddRange(Agents.Defs.Select(d => d.Name));
            var cov = aiPlanOpen >= 0 ? AiChips(g, covLabels, 0, 0, iw) : null; float covH = cov == null ? 0 : cov.Max(r => r.Bottom) + 10 * S;
            var sugg = AiChips(g, AiPlanNames, 0, 0, iw); float suggH = sugg.Max(r => r.Bottom);
            float h = 40 * S + (plans.Count == 0 ? 26 * S : plans.Count * rowH) + covH + 12 * S + 40 * S + suggH + 10 * S + (aiPlanSaid != "" ? 20 * S : 0) + 50 * S;
            var c = AiCard(g, x, y, w, h); float ix = c.X + 14 * S, iy = c.Y + 12 * S;
            AiLabel(g, "calc", L.T("My plans"), ix, iy);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var bl = new SolidBrush(AiText)) using (var ln = new Pen(Theme.Line2))
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (plans.Count > 0)
                {
                    string tot = string.Format(L.T("{0} a month"), AiCost.Money(plans.Sum(p => p.Month))) + " · " + string.Format(L.T("{0} a day"), AiCost.Money(plans.Sum(p => p.Day)));
                    var ts = g.MeasureString(tot, Draw.fSmall); Txt(g, tot, Draw.fSmall, muted, ix + iw - ts.Width, iy);
                }
                iy += 28 * S;
                if (plans.Count == 0) { Txt(g, L.T("No plans yet - add each one you pay for, by any name."), Draw.fBody, muted, new RectangleF(ix, iy, iw, 20 * S), nowrap); iy += 26 * S; }
                for (int i = 0; i < plans.Count; i++)
                {
                    var p = plans[i]; int i0 = i; bool open = i == aiPlanOpen;
                    g.DrawLine(ln, ix, iy, ix + iw, iy);
                    float nameW = two ? iw - priceW - xw - 16 * S : iw * 0.34f;
                    var nr = new RectangleF(ix, iy + 5 * S, nameW, 22 * S);
                    var pr = new RectangleF(two ? ix + iw - xw - 8 * S - priceW : ix + nameW + 8 * S, iy + 5 * S, priceW, 22 * S);
                    var cr = two ? new RectangleF(ix, iy + 27 * S, iw - xw - 8 * S, 20 * S) : new RectangleF(pr.Right + 8 * S, iy + 5 * S, ix + iw - xw - 8 * S - pr.Right - 8 * S, 22 * S);
                    var xr = new RectangleF(ix + iw - xw, iy + 6 * S, xw, 20 * S);
                    Txt(g, p.Name, Draw.fBodyB, ink, new RectangleF(nr.X, nr.Y + 1 * S, nr.Width, 20 * S), nowrap);
                    Act(aiCanvas, nr, delegate { AiEdit(nr, p.Name, v => AiPlanRename(i0, v)); }, L.T("Rename") + ": " + p.Name);
                    Txt(g, string.Format(L.T("{0} a month"), AiCost.Money(p.Month)), Draw.fBody, ink, new RectangleF(pr.X, pr.Y + 1 * S, pr.Width, 20 * S), nowrap);
                    Act(aiCanvas, pr, delegate { AiEdit(pr, p.Month.ToString("0.##", CultureInfo.CurrentCulture), v => AiPlanReprice(i0, v)); }, L.T("Change") + ": " + L.T("Price") + " · " + p.Name);
                    string ct = p.Covers.Count == 0 ? L.T("All agents") : string.Join(", ", p.Covers);
                    Txt(g, ct, Draw.fSmall, bl, new RectangleF(cr.X, cr.Y + 2 * S, Math.Max(10 * S, cr.Width - 18 * S), 18 * S), nowrap);
                    Ico(g, open ? "back" : "go", new RectangleF(cr.Right - 14 * S, cr.Y + 4 * S, 12 * S, 12 * S), AiText);
                    Act(aiCanvas, cr, delegate { aiPlanOpen = aiPlanOpen == i0 ? -1 : i0; aiCanvas.Invalidate(); }, L.T("Change") + ": " + ct);
                    AiMark(g, false, new RectangleF(xr.X + 3 * S, xr.Y + 2 * S, 16 * S, 16 * S), Theme.Muted);
                    Act(aiCanvas, xr, delegate { AiPlanRemove(i0); }, L.T("Remove") + ": " + p.Name);
                    iy += rowH;
                    if (!open) continue;
                    for (int k = 0; k < covLabels.Count; k++)
                    {
                        var r = cov[k]; r.Offset(ix, iy); string who = k == 0 ? "" : covLabels[k]; bool on = k == 0 ? p.Covers.Count == 0 : p.Covers.Contains(who, StringComparer.OrdinalIgnoreCase);
                        AiChip(g, r, covLabels[k], on, nowrap);
                        Act(aiCanvas, r, delegate { AiPlanCover(i0, who); }, L.T("Change") + ": " + covLabels[k]);
                    }
                    iy += covH;
                }
                g.DrawLine(ln, ix, iy, ix + iw, iy); iy += 12 * S;
                /* the new plan: a name box, a price box, Add */
                string add = L.T("Add"); float addW = g.MeasureString(add, Draw.fBodyB).Width + 40 * S;
                var nb = new RectangleF(ix, iy, Math.Max(60 * S, iw - priceW - addW - 16 * S), 30 * S); var pb = new RectangleF(nb.Right + 8 * S, iy, priceW, 30 * S); var ab = new RectangleF(pb.Right + 8 * S, iy, addW, 30 * S);
                foreach (var bx in new[] { Tuple.Create(nb, aiDraftName, L.T("Plan name - any name")), Tuple.Create(pb, aiDraftPrice, L.T("Price a month")) })
                {
                    Theme.Fill(g, bx.Item1, 7 * S, Theme.Card); Theme.Stroke(g, bx.Item1, 7 * S, Theme.Line, 1);
                    Txt(g, bx.Item2 == "" ? bx.Item3 : bx.Item2, Draw.fBody, bx.Item2 == "" ? muted : ink, new RectangleF(bx.Item1.X + 8 * S, bx.Item1.Y + 5 * S, bx.Item1.Width - 12 * S, 20 * S), nowrap);
                }
                var nb0 = nb; var pb0 = pb;
                Act(aiCanvas, nb, delegate { AiEdit(nb0, aiDraftName, v => { aiDraftName = v.Trim(); aiPlanSaid = ""; }); }, L.T("Edit") + ": " + L.T("Plan name - any name"));
                Act(aiCanvas, pb, delegate { AiEdit(pb0, aiDraftPrice, v => { aiDraftPrice = v.Trim(); aiPlanSaid = ""; }); }, L.T("Edit") + ": " + L.T("Price a month"));
                Theme.Fill(g, ab, Kit.RBtn * S, AiSoft); Ico(g, "plus", new RectangleF(ab.X + 12 * S, ab.Y + 8 * S, 14 * S, 14 * S), AiText); Txt(g, add, Draw.fBodyB, bl, ab.X + 30 * S, ab.Y + 5 * S);
                Act(aiCanvas, ab, AiPlanAdd, add);
                iy += 40 * S;
                for (int k = 0; k < AiPlanNames.Length; k++)
                {
                    var r = sugg[k]; r.Offset(ix, iy); string nm = AiPlanNames[k];
                    AiChip(g, r, nm, aiDraftName == nm, nowrap);
                    Act(aiCanvas, r, delegate { aiDraftName = nm; aiPlanSaid = ""; aiCanvas.Invalidate(); }, nm);
                }
                iy += suggH + 10 * S;
                if (aiPlanSaid != "") { using (var wb = new SolidBrush(Theme.LvText(1))) Txt(g, aiPlanSaid, Draw.fSmall, wb, new RectangleF(ix, iy, iw, 18 * S), nowrap); iy += 20 * S; }
                Txt(g, L.T("Any plan by any name, at the price on your bill, in your own money. A suggestion only fills in the name."), Draw.fTiny, muted, new RectangleF(ix, iy, iw, 44 * S));
            }
            return c.Bottom;
        }
        void AiPlansSet(List<AiCost.Plan> l)
        {
            Cfg.AiPlans = AiCost.Write(l); if (!aiPlanNoSave) Cfg.Save();
            if (aiCanvas != null) aiCanvas.Invalidate();
        }
        static string AiPlanName(string v) { v = (v ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); return v.Length > 40 ? v.Substring(0, 40).Trim() : v; }
        void AiPlanAdd()
        {
            var l = AiCost.Plans(); string name = AiPlanName(aiDraftName); double price = AiCost.Price(aiDraftPrice);
            if (name == "") aiPlanSaid = L.T("Give the plan a name.");
            else if (double.IsNaN(price)) aiPlanSaid = L.T("Type what it costs a month, for example 20.");
            else if (l.Count >= AiCost.Max) aiPlanSaid = string.Format(L.T("{0} plans at most."), AiCost.Max);
            else { l.Add(new AiCost.Plan { Name = name, Month = price }); aiDraftName = ""; aiDraftPrice = ""; aiPlanSaid = ""; AiPlansSet(l); return; }
            if (aiCanvas != null) aiCanvas.Invalidate();
        }
        void AiPlanRemove(int i) { var l = AiCost.Plans(); if (i < 0 || i >= l.Count) return; l.RemoveAt(i); if (aiPlanOpen == i) aiPlanOpen = -1; else if (aiPlanOpen > i) aiPlanOpen--; AiPlansSet(l); }
        void AiPlanRename(int i, string v) { var l = AiCost.Plans(); string n = AiPlanName(v); if (i < 0 || i >= l.Count || n == "") return; l[i].Name = n; AiPlansSet(l); }
        void AiPlanReprice(int i, string v)
        {
            var l = AiCost.Plans(); if (i < 0 || i >= l.Count) return; double p = AiCost.Price(v);
            if (double.IsNaN(p)) { aiPlanSaid = L.T("Type what it costs a month, for example 20."); if (aiCanvas != null) aiCanvas.Invalidate(); return; }
            l[i].Month = p; aiPlanSaid = ""; AiPlansSet(l);
        }
        /* "" = all agents; an agent's name turns it on or off for that plan (none left = all agents again) */
        void AiPlanCover(int i, string agent)
        {
            var l = AiCost.Plans(); if (i < 0 || i >= l.Count) return; var cv = l[i].Covers;
            if (agent == "") cv.Clear(); else if (cv.RemoveAll(z => string.Equals(z, agent, StringComparison.OrdinalIgnoreCase)) == 0) cv.Add(agent);
            AiPlansSet(l);
        }
        // self-test: the editor adds plans by any name, refuses a missing name or price, sets what a plan pays for and removes one
        internal string AiPlansCheck()
        {
            var bad = new List<string>(); string was = Cfg.AiPlans, saidWas = aiPlanSaid; aiPlanNoSave = true;
            try
            {
                Cfg.AiPlans = "";
                aiDraftName = "Claude Max"; aiDraftPrice = "$200"; AiPlanAdd();
                aiDraftName = "Zorblax Ultra | team; 2"; aiDraftPrice = "35,50"; AiPlanAdd();
                aiDraftName = ""; aiDraftPrice = "20"; AiPlanAdd(); if (aiPlanSaid == "") bad.Add("a plan with no name was taken");
                aiDraftName = "ChatGPT Plus"; aiDraftPrice = "twenty"; AiPlanAdd(); if (aiPlanSaid == "") bad.Add("a price that isn't one was taken");
                aiDraftPrice = "20"; AiPlanAdd();
                var l = AiCost.Plans();
                if (string.Join("/", l.Select(p => p.Name + "=" + p.Month.ToString(CultureInfo.InvariantCulture))) != "Claude Max=200/Zorblax Ultra | team; 2=35.5/ChatGPT Plus=20") bad.Add("added: " + Cfg.AiPlans);
                if (aiDraftName != "" || aiDraftPrice != "" || aiPlanSaid != "") bad.Add("the boxes weren't emptied after Add");
                AiPlanCover(1, "Codex"); AiPlanCover(1, "Claude Code"); AiPlanCover(1, "Claude Code");
                l = AiCost.Plans(); if (l.Count != 3 || string.Join(",", l[1].Covers) != "Codex") bad.Add("covers: " + Cfg.AiPlans);
                AiPlanCover(1, ""); if (AiCost.Plans()[1].Covers.Count != 0) bad.Add("All agents didn't clear the list");
                AiPlanReprice(2, "22.5"); AiPlanRename(2, "  ChatGPT Plus (work)  ");
                AiPlanRemove(0); l = AiCost.Plans();
                if (l.Count != 2 || l[0].Name != "Zorblax Ultra | team; 2" || l[1].Name != "ChatGPT Plus (work)" || l[1].Month != 22.5) bad.Add("after remove: " + Cfg.AiPlans);
            }
            finally { Cfg.AiPlans = was; aiPlanNoSave = false; aiDraftName = ""; aiDraftPrice = ""; aiPlanSaid = saidWas; aiPlanOpen = -1; }
            return string.Join("; ", bad);
        }
        string AiAsk(string title, string text, string value)
        {
            using (var f = new Form { Text = AdeeboMeter.L.T("AdeeboMeter - ") + title, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(Sc(460), Sc(170)), BackColor = Theme.Card, Font = Draw.fBody, ShowInTaskbar = false, Icon = Theme.AppIcon })
            {
                var lb = new Label { Text = text, Location = new Point(Sc(14), Sc(12)), Size = new Size(Sc(430), Sc(64)), ForeColor = Theme.Sub };
                var tb = new TextBox { Location = new Point(Sc(14), Sc(82)), Width = Sc(430), Text = value ?? "", MaxLength = 300 };
                var ok = new Button { Text = L.T("Save"), DialogResult = DialogResult.OK, Location = new Point(Sc(274), Sc(124)), Size = new Size(Sc(80), Sc(30)) }; var cancel = new Button { Text = L.T("Cancel"), DialogResult = DialogResult.Cancel, Location = new Point(Sc(364), Sc(124)), Size = new Size(Sc(80), Sc(30)) };
                f.Controls.AddRange(new Control[] { lb, tb, ok, cancel }); f.AcceptButton = ok; f.CancelButton = cancel;
                Kit.Polish(f); return f.ShowDialog(this) == DialogResult.OK ? tb.Text : null;
            }
        }

        // ================================================================== History
        // 21 Dec (idle cost): History's files (days, sessions, the week's events, calls and games, AI on disk, speed tests) read
        // once per Agents.Ver and minute - not on every paint
        sealed class AiHistData
        {
            public long Ver; public DateTime Min, At; public List<Tuple<DateTime, string, Days.D>> Days30, Month; public List<string[]> Week, Track, Speeds;
            public List<Ledger.E> Events; public List<Tuple<string, long, long>> Storage; public List<string> Twice;
        }
        AiHistData aiHist;
        AiHistData AiHist()
        {
            long v = System.Threading.Interlocked.Read(ref Agents.Ver); var now = DateTime.Now; var min = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
            var h = aiHist; if (h != null && h.Min == min && (h.Ver == v || (now - h.At).TotalSeconds < 15)) return h;   /* the agents' tick moves Ver every 5 s with the page open */
            h = new AiHistData { Ver = v, Min = min, At = now };
            h.Days30 = Days.Since(DateTime.Today.AddDays(-30)); h.Month = Days.Since(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
            h.Week = Agents.Read(DateTime.Now.AddDays(-7), "");
            try { h.Events = Ledger.Events(DateTime.Now.AddDays(-7)).Where(e => e.Kind == "agents").ToList(); } catch (Exception ex) { if (ex is OutOfMemoryException) throw; h.Events = new List<Ledger.E>(); }
            h.Track = AppTrack.Read(DateTime.Now.AddDays(-7), "", "").Where(z => z.Length > 15 && (z[3] == "call" || z[3] == "game")).ToList();
            List<string> twice; h.Storage = AgentLab.Storage(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1), out twice); h.Twice = twice ?? new List<string>();
            h.Speeds = AgentLab.Speeds() ?? new List<string[]>();
            aiHist = h; return h;
        }
        float AiHistory(Graphics g, float x, float y, float w)
        {
            bool wide = w >= 860 * S; float lw = wide ? (w - 16 * S) * 0.55f : w, rx = wide ? x + lw + 16 * S : x, rw = wide ? w - lw - 16 * S : w;
            var days = AiHist().Days30; var week = AiHist().Week;
            float ly = AiWeekChart(g, days, x, y, lw);
            ly = AiHappened(g, week, x, ly + 14 * S, lw);
            ly = AiPerAgent(g, week, x, ly + 14 * S, lw);
            float ry = wide ? y : ly + 14 * S;
            ry = AiMonth(g, rx, ry, rw);
            ry = AiDisk(g, rx, ry + 14 * S, rw);
            ry = AiSpeeds(g, rx, ry + 14 * S, rw);
            return Math.Max(ly, ry);
        }
        float AiWeekChart(Graphics g, List<Tuple<DateTime, string, Days.D>> days, float x, float y, float w)
        {
            var c = AiCard(g, x, y, w, 170 * S); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "time", L.T("Agent hours, last 7 days"), ix, iy); iy += 30 * S;
            var per = Enumerable.Range(0, 7).Select(i => DateTime.Today.AddDays(i - 6)).Select(d => Tuple.Create(d, days.Where(t => t.Item1 == d).Sum(t => t.Item3.Minutes) / 60)).ToList();
            double most = Math.Max(1, per.Max(p => p.Item2)); float chartH = 106 * S, bw = (iw - 6 * 10 * S) / 7;
            using (var muted = new SolidBrush(Theme.Muted))
                for (int i = 0; i < 7; i++)
                {
                    float bx = ix + i * (bw + 10 * S), top = iy + 18 * S, colH = chartH - 34 * S, bh = (float)(per[i].Item2 / most) * colH;
                    Theme.Fill(g, new RectangleF(bx, top, bw, colH), 4 * S, Theme.Track);
                    if (per[i].Item2 > 0) Theme.Fill(g, new RectangleF(bx, top + colH - Math.Max(3 * S, bh), bw, Math.Max(3 * S, bh)), 4 * S, i == 6 ? AiBar : AiBar2);
                    string dn = per[i].Item1.ToString("ddd", CultureInfo.CurrentCulture); var ds = g.MeasureString(dn, Draw.fSmall); Txt(g, dn, Draw.fSmall, muted, bx + (bw - ds.Width) / 2, top + colH + 2 * S);
                    if (per[i].Item2 > 0) { string hv = per[i].Item2.ToString(per[i].Item2 < 10 ? "0.#" : "0", CultureInfo.CurrentCulture) + "h"; var hs = g.MeasureString(hv, Draw.fSmall); Txt(g, hv, Draw.fSmall, muted, bx + (bw - hs.Width) / 2, top + colH - Math.Max(3 * S, bh) - 17 * S); }
                }
            return c.Bottom;
        }
        // the last 7 days: what the agents did that is worth knowing, newest first
        float AiHappened(Graphics g, List<string[]> week, float x, float y, float w)
        {
            var items = new List<Tuple<DateTime, string, string, int>>();   /* time, icon, text, level */
            try { foreach (var e in AiHist().Events) items.Add(Tuple.Create(e.T, e.Text.Contains("crash") ? "more" : e.Text.Contains("internet") ? "world" : "cpu", e.Text, Math.Max(1, e.Lv))); }
            catch (Exception ex) { if (ex is OutOfMemoryException) throw; }
            Func<string, DateTime> T = v => { DateTime t; return v == "running" ? DateTime.Now : DateTime.TryParseExact(v, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; };
            foreach (var s in AiHist().Track)
            {
                DateTime a = T(s[0]), b = T(s[1]); var hit = week.FirstOrDefault(ag => T(ag[0]) < b && T(ag[1]) > a && P0(ag[4]) >= 5); if (hit == null) continue;
                items.Add(Tuple.Create(a, s[3] == "call" ? "phone" : "game", string.Format(L.T(s[3] == "call" ? "{0} worked during your call at {1}: {2} lag spikes" : "{0} worked during your game at {1}: {2} lag spikes"), hit[2], a.ToString(a.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture), s[15] == "" ? "0" : s[15]), 1));
            }
            items = items.OrderByDescending(i => i.Item1).Take(8).ToList();
            var c = AiCard(g, x, y, w, 44 * S + Math.Max(1, items.Count) * 24 * S); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "report", L.T("What happened"), ix, iy); iy += 28 * S;
            using (var muted = new SolidBrush(Theme.Muted)) using (var tb = new SolidBrush(Theme.Ink)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (items.Count == 0) Txt(g, L.T("Nothing worth knowing this week."), Draw.fBody, muted, ix, iy);
                foreach (var it in items)
                {
                    Ico(g, it.Item2, new RectangleF(ix, iy + 2 * S, 14 * S, 14 * S), Theme.LvText(it.Item4));
                    string when = it.Item1.ToString(it.Item1.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture); var wsz = g.MeasureString(when, Draw.fSmall);
                    Txt(g, it.Item3, Draw.fBody, tb, new RectangleF(ix + 22 * S, iy, iw - 30 * S - wsz.Width, 20 * S), nowrap);
                    Txt(g, when, Draw.fSmall, muted, ix + iw - wsz.Width, iy + 2 * S);
                    iy += 24 * S;
                }
            }
            return c.Bottom;
        }
        float AiPerAgent(Graphics g, List<string[]> week, float x, float y, float w)
        {
            var per = week.GroupBy(r => r[2]).Select(gr => new { Name = gr.Key, Hours = gr.Sum(r => P0(r[3])) / 60, Cpu = gr.Average(r => P0(r[4])), Mem = gr.Max(r => P0(r[6])), Crash = gr.Count(r => r[13].StartsWith("crash", StringComparison.Ordinal)) }).OrderByDescending(a => a.Hours).Take(8).ToList();
            var c = AiCard(g, x, y, w, 44 * S + Math.Max(1, per.Count) * 26 * S); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "ai", L.T("Each agent this week"), ix, iy); iy += 28 * S;
            double most = Math.Max(0.1, per.Count == 0 ? 1 : per.Max(a => a.Hours)); float nw = 110 * S, vw = 200 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (per.Count == 0) Txt(g, L.T("No agent sessions kept yet."), Draw.fBody, muted, ix, iy);
                foreach (var a in per)
                {
                    Txt(g, a.Name, Draw.fBody, ink, new RectangleF(ix, iy, nw, 20 * S), nowrap);
                    var tr = new RectangleF(ix + nw, iy + 7 * S, Math.Max(30 * S, iw - nw - vw), 6 * S); Theme.Fill(g, tr, 3 * S, Theme.Track); Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(3 * S, tr.Width * (float)(a.Hours / most)), tr.Height), 3 * S, AiBar);
                    string v = a.Hours.ToString("0.#", CultureInfo.CurrentCulture) + "h · " + Math.Round(a.Cpu) + "% CPU · " + Keep.Mb((long)(a.Mem * 1048576)) + (a.Crash > 0 ? " · " + L.T("crashes") + " " + a.Crash : "");
                    var vs = g.MeasureString(v, Draw.fSmall); using (var vb = new SolidBrush(a.Crash > 0 ? Theme.LvText(1) : Theme.Muted)) Txt(g, v, Draw.fSmall, vb, ix + iw - Math.Min(vw - 8 * S, vs.Width), iy + 2 * S);
                    iy += 26 * S;
                }
            }
            return c.Bottom;
        }
        static double P0(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        float AiMonth(Graphics g, float x, float y, float w)
        {
            var month = AiHist().Month; double wh = month.Sum(t => t.Item3.Wh), hours = month.Sum(t => t.Item3.Minutes) / 60, tok = month.Sum(t => t.Item3.TokIn + t.Item3.TokOut);
            var pl = AiCost.Plans(); double plans = pl.Sum(p => p.Month), power = AiCost.PowerCost(wh), total = plans + (double.IsNaN(power) ? 0 : power);
            double shared; var split = AiCost.Split(pl, AiMinutes(month), p => p.Month, out shared); int shown = Math.Min(pl.Count, 6);
            float h = 150 * S + (pl.Count == 0 ? 0 : shown * 18 * S + (pl.Count > shown ? 18 * S : 0) + 4 * S + 22 * S + 36 * S);
            var c = AiCard(g, x, y, w, h); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "calc", L.T("This month"), ix, iy); iy += 28 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                bool first = true;
                foreach (var r in new[] { Tuple.Create(L.T("Plans"), pl.Count == 0 ? double.NaN : plans, AiBar), Tuple.Create(L.T("Power") + " ≈", power, AiBar2) })
                {
                    Txt(g, r.Item1, Draw.fBody, ink, ix, iy);
                    var tr = new RectangleF(ix + 90 * S, iy + 7 * S, Math.Max(30 * S, iw - 170 * S), 6 * S); Theme.Fill(g, tr, 3 * S, Theme.Track);
                    if (!double.IsNaN(r.Item2) && total > 0) Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(3 * S, tr.Width * (float)(r.Item2 / total)), tr.Height), 3 * S, r.Item3);
                    string v = double.IsNaN(r.Item2) ? L.T("not set") : AiCost.Money(r.Item2); var vs = g.MeasureString(v, Draw.fSmall); Txt(g, v, Draw.fSmall, muted, ix + iw - vs.Width, iy + 2 * S);
                    iy += 26 * S;
                    if (first && pl.Count > 0)   /* each plan under Plans */
                    {
                        foreach (var p in pl.Take(shown)) { AiPlanLine(g, p.Name, AiCost.Money(p.Month), ix + 14 * S, iy, iw - 14 * S, muted, muted, nowrap); iy += 18 * S; }
                        if (pl.Count > shown) { Txt(g, string.Format(L.T("and {0} more"), pl.Count - shown), Draw.fSmall, muted, ix + 14 * S, iy); iy += 18 * S; }
                        iy += 4 * S;
                    }
                    first = false;
                }
                string per = hours > 0 && total > 0 ? "≈ " + AiCost.Money(total / hours) + " " + L.T("per agent hour") : (Math.Round(hours, 1) == 1 ? L.T("1 agent hour") : hours.ToString("0.#", CultureInfo.CurrentCulture) + " " + L.T("agent hours"));
                Txt(g, per + (Cfg.AiTokens ? " · " + AiTok(tok) + " " + L.T("tokens") : ""), Draw.fSmall, muted, ix, iy + 4 * S);
                Txt(g, wh.ToString("0", CultureInfo.CurrentCulture) + " Wh " + L.T("estimated"), Draw.fSmall, muted, ix, iy + 24 * S);
                if (pl.Count > 0)
                {
                    iy += 48 * S; string sh = AiShareLine(split, shared);
                    Txt(g, L.T("Each agent's share") + ": " + (sh == "" ? "-" : sh), Draw.fSmall, ink, new RectangleF(ix, iy, iw, 18 * S), nowrap); iy += 22 * S;
                    Txt(g, L.T("Plans: the monthly prices added. A plan for some agents goes to them, a plan for all agents by each agent's hours this month."), Draw.fTiny, muted, new RectangleF(ix, iy, iw, 32 * S));
                }
            }
            return c.Bottom;
        }
        float AiDisk(Graphics g, float x, float y, float w)
        {
            var hd = AiHist(); List<string> twice = hd.Twice; var st = hd.Storage.Take(6).ToList();
            var c = AiCard(g, x, y, w, 44 * S + Math.Max(1, st.Count) * 26 * S + twice.Take(2).Count() * 20 * S); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "disk", L.T("AI on your disk"), ix, iy); iy += 28 * S;
            long most = Math.Max(1, st.Count == 0 ? 1 : st.Max(s => s.Item3));
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var wb = new SolidBrush(Theme.LvText(1))) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (st.Count == 0) Txt(g, L.T("Measured once a day with the daily checks."), Draw.fBody, muted, ix, iy);
                foreach (var s in st)
                {
                    Txt(g, s.Item1, Draw.fBody, ink, new RectangleF(ix, iy, 140 * S, 20 * S), nowrap);
                    var tr = new RectangleF(ix + 140 * S, iy + 7 * S, Math.Max(30 * S, iw - 140 * S - 110 * S), 6 * S); Theme.Fill(g, tr, 3 * S, Theme.Track); Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(3 * S, tr.Width * (float)s.Item3 / most), tr.Height), 3 * S, AiBar2);
                    long grew = s.Item3 - s.Item2; string v = Gb(s.Item3 / 1048576.0) + (Math.Abs(grew) >= (512L << 20) ? (grew > 0 ? "  +" : "  ") + Gb(grew / 1048576.0) : "");
                    var vs = g.MeasureString(v, Draw.fSmall); Txt(g, v, Draw.fSmall, muted, ix + iw - vs.Width, iy + 2 * S);
                    iy += 26 * S;
                }
                foreach (var t in twice.Take(2)) { Txt(g, L.T("Same file twice") + ": " + t, Draw.fSmall, wb, new RectangleF(ix, iy, iw, 18 * S), nowrap); iy += 20 * S; }
            }
            return c.Bottom;
        }
        float AiSpeeds(Graphics g, float x, float y, float w)
        {
            var l = AiHist().Speeds.ToList(); l.Reverse(); l = l.Where(r => r.Length >= 5).Take(5).ToList();   /* a copy: the kept list isn't reversed in place */
            var c = AiCard(g, x, y, w, 44 * S + Math.Max(1, l.Count) * 22 * S); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "speed", L.T("Speed tests"), ix, iy); iy += 28 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (l.Count == 0) Txt(g, L.T("None yet - Test speed is on the Now tab."), Draw.fBody, muted, ix, iy);
                foreach (var r in l)
                {
                    Txt(g, r[1], Draw.fBody, ink, new RectangleF(ix, iy, iw * 0.45f, 20 * S), nowrap);
                    string v = r[2] + " tok/s · " + (P0(r[3]) / 1000).ToString("0.0", CultureInfo.CurrentCulture) + " s · " + r[0].Replace('T', ' ');
                    var vs = g.MeasureString(v, Draw.fSmall); Txt(g, v, Draw.fSmall, muted, ix + iw - vs.Width, iy + 2 * S);
                    iy += 22 * S;
                }
            }
            return c.Bottom;
        }
    }
}
