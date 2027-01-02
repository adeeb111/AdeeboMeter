// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 22 Dec (Adeeb: "I don't like the current ai and agents view, it's very shallow"): the page answers five questions, one tab each
    //   Overview        what are my agents doing, and what is worth a look
    //   Agents          each one's passport: time, highest use, what it started
    //   Activity        what happened while I was away
    //   Cost            plans, power, tokens - never added up from numbers nobody knows
    //   Can I run more? what fits now, from this PC's own past sessions
    // The cards themselves are in FullView.AiPage.cs. A value that isn't known says so; it is never shown as 0.
    sealed partial class FullView
    {
        delegate float Q(float x, float y, float w);
        AiSpan aiSpan = AiSpan.Today;
        static readonly string[][] AiTabs = { new[] { "over", "Overview", "home" }, new[] { "agents", "Agents", "ai" }, new[] { "act", "Activity", "time" }, new[] { "cost", "Cost", "calc" }, new[] { "run", "Can I run more?", "speed" } };
        // links from before (ai:now, ai:hist) still open the tab that took over
        internal static string AiTabOf(string sub) { string s = sub == "now" ? "over" : sub == "hist" ? "act" : sub ?? ""; return AiTabs.Any(t => t[0] == s) ? s : ""; }
        void AiOpenTab(string sub) { string t = AiTabOf(sub); if (t != "") aiTab = t; }
        void AiGo(string t) { aiTab = t; aiCanvas.AutoScrollPosition = Point.Empty; aiCanvas.Invalidate(); }
        // two columns on a wide window, one under the other on a narrow one
        float AiCols(float x, float y, float w, float part, Q[] left, Q[] right)
        {
            bool wide = w >= 860 * S; float lw = wide ? (w - 16 * S) * part : w, rx = wide ? x + lw + 16 * S : x, rw = wide ? w - lw - 16 * S : w, ly = y;
            foreach (var f in left) ly = f(x, ly, lw) + 14 * S;
            float ry = wide ? y : ly; foreach (var f in right) ry = f(rx, ry, rw) + 14 * S;
            return Math.Max(ly, ry) - 14 * S;
        }
        float AiBody(Graphics g, Agents.Now nw, float x, float y, float w)
        {
            Func<Q[], Q[]> F = l => l;
            if (aiTab == "agents") { float ay = AiAgentList(g, nw, x, y, w); return AiLeft(g, x, ay + 14 * S, w); }
            if (aiTab == "act")
            {
                y = AiTime(g, aiSpan, true, x, y, w) + 14 * S;
                return AiCols(x, y, w, 0.55f, F(new Q[] { (a, b, c) => AiEvents(g, a, b, c), (a, b, c) => AiHappened(g, AiHist().Week, a, b, c) }), F(new Q[] { (a, b, c) => AiWeekChart(g, AiHist().Days30, a, b, c), (a, b, c) => AiPerAgent(g, AiHist().Week, a, b, c) }));
            }
            if (aiTab == "cost") return AiCols(x, y, w, 0.5f, F(new Q[] { (a, b, c) => AiToday(g, a, b, c), (a, b, c) => AiMonth(g, a, b, c) }), F(new Q[] { (a, b, c) => AiPlansCard(g, a, b, c) }));
            if (aiTab == "run") return AiCols(x, y, w, 0.5f, F(new Q[] { (a, b, c) => AiFits(g, a, b, c), (a, b, c) => AiReady(g, nw, a, b, c), (a, b, c) => AiSpeeds(g, a, b, c) }), F(new Q[] { (a, b, c) => AiGpu(g, nw, a, b, c), (a, b, c) => AiDisk(g, a, b, c) }));
            y = AiTiles(g, nw, x, y, w) + 14 * S;
            return AiCols(x, y, w, 0.55f, F(new Q[] { (a, b, c) => AiLook(g, nw, a, b, c), (a, b, c) => AiUsage(g, nw, a, b, c) }), F(new Q[] { (a, b, c) => AiTime(g, AiSpan.Today, false, a, b, c) }));
        }
        // the four answers at the top, each opening its tab
        float AiTiles(Graphics g, Agents.Now nw, float x, float y, float w)
        {
            var days = Days.Since(DateTime.Today); double wh = days.Sum(t => t.Item3.Wh), power = AiCost.PowerCost(wh); var pl = AiCost.Plans(); double plans = pl.Sum(p => p.Day);
            int n = nw.List.Count, idle = nw.List.Count(a => a.Status == "idle"); int lv; string room = AiVerdict(nw, out lv); bool read = AgentWork.ReadAt != DateTime.MinValue; string wait = L.T("Reading...");
            var tl = new[] {
                new[] { "agents", "ai", L.T("Agents running"), !Cfg.AgentWatch ? L.T("off") : !read ? wait : n.ToString(CultureInfo.CurrentCulture), !Cfg.AgentWatch ? L.T("Watch AI agents is off.") : !read ? "" : n == 0 ? L.T("No agent running now.") : string.Format(L.T("{0} working, {1} idle"), n - idle, idle) },
                new[] { "cost", "calc", L.T("Cost today"), pl.Count == 0 && double.IsNaN(power) ? L.T("not set") : AiCost.Money(plans + (double.IsNaN(power) ? 0 : power)), L.T("plans") + " " + (pl.Count == 0 ? L.T("not set") : AiCost.Money(plans)) + " · " + L.T("power") + " ≈ " + (double.IsNaN(power) ? wh.ToString("0", CultureInfo.CurrentCulture) + " Wh" : AiCost.Money(power)) },
                new[] { "agents", "cpu", L.T("What they use"), !read ? wait : double.IsNaN(nw.AgentsCpu) ? L.T("not known") : Math.Round(nw.AgentsCpu).ToString(CultureInfo.CurrentCulture) + "% CPU", n == 0 ? "-" : string.Format(L.T("{0} of memory"), AiMem(nw.AgentsMemMb)) },
                new[] { "run", "speed", L.T("Room for more"), lv == 0 ? L.T("Yes") : lv == 3 ? L.T("not known") : L.T("Not now"), room } };
            int cols = w >= 860 * S ? 4 : 2; float tw = (w - (cols - 1) * 12 * S) / cols, th = 92 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
                for (int i = 0; i < tl.Length; i++)
                {
                    var c = AiCard(g, x + (i % cols) * (tw + 12 * S), y + (i / cols) * (th + 12 * S), tw, th); string go = tl[i][0];
                    AiLabel(g, tl[i][1], tl[i][2], c.X + 14 * S, c.Y + 12 * S);
                    Txt(g, tl[i][3], Draw.fBig, ink, new RectangleF(c.X + 14 * S, c.Y + 32 * S, tw - 24 * S, 32 * S), nowrap);
                    Txt(g, tl[i][4], Draw.fSmall, muted, new RectangleF(c.X + 14 * S, c.Y + 66 * S, tw - 24 * S, 18 * S), nowrap);
                    Act(aiCanvas, c, delegate { AiGo(go); }, tl[i][2] + ": " + tl[i][3]);
                }
            return y + ((tl.Length + cols - 1) / cols) * (th + 12 * S) - 12 * S;
        }

        // ================================================================== a value with where it comes from
        // "1.2 GB" + Measured; one that isn't known says why, never 0
        static string AiSay(AiVal v, Func<double, string> say) { return v == null ? L.T("Not read yet") : !v.Known ? (v.Why == "" ? L.T("Not known") : L.T(v.Why)) : (v.From == AiBasis.Estimated ? "≈ " : "") + say(v.V); }
        static string AiMin(double m) { return AiDur(TimeSpan.FromMinutes(m)); }
        static string AiMem(double mb) { return mb >= 1024 ? (mb / 1024).ToString("0.0", CultureInfo.CurrentCulture) + " GB" : Keep.Mb((long)(mb * 1048576)); }
        static string AiPct(double p) { return p.ToString(p < 10 ? "0.#" : "0", CultureInfo.CurrentCulture) + "%"; }
        RectangleF AiButton(Graphics g, string text, float right, float y, Action a, string name)
        {
            float bw = g.MeasureString(text, Draw.fSmall).Width + 22 * S; var r = new RectangleF(right - bw, y, bw, 26 * S);
            Theme.Fill(g, r, Kit.RBtn * S, AiSoft); Areas.Tint(g, r, Kit.RBtn * S, AiText); using (var b = new SolidBrush(AiText)) Txt(g, text, Draw.fSmall, b, r.X + 11 * S, r.Y + 5 * S);
            Act(aiCanvas, r, a, name); return r;
        }

        // ================================================================== Overview: worth a look
        float AiLook(Graphics g, Agents.Now nw, float x, float y, float w)
        {
            var l = AgentLook.Now().OrderByDescending(f => f.Level).Take(5).ToList(); float rowH = 66 * S;
            var c = AiCard(g, x, y, w, l.Count == 0 ? 74 * S : 40 * S + l.Count * rowH); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "search", L.T("Worth a look"), ix, iy); iy += 28 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var ln = new Pen(Theme.Line2)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (l.Count == 0) Txt(g, Cfg.AgentWatch && AgentWork.ReadAt == DateTime.MinValue ? L.T("Reading...") : nw.List.Count == 0 ? L.T("No agent running now.") : L.T("Nothing stands out."), Draw.fBody, muted, ix, iy);
                foreach (var f in l)
                {
                    g.DrawLine(ln, ix, iy, ix + iw, iy); string who = f.Instance != "" ? f.Instance : f.Agent, title = L.T(f.Title) + (who == "" ? "" : " · " + who), key = f.Key;
                    using (var db = new SolidBrush(Theme.LvText(f.Level))) g.FillEllipse(db, ix, iy + 13 * S, 8 * S, 8 * S);
                    var br = AiButton(g, L.T("Look into it"), ix + iw, iy + 18 * S, delegate { if (f.Id == "left_behind") AiGo("agents"); else if (key != "" && AgentWork.Of(key) != null) { aiOpenRows.Add(key); AiGo("agents"); } else AiGo("act"); }, L.T("Look into it") + ": " + title);
                    float tw = br.X - ix - 28 * S;
                    Txt(g, title, Draw.fBodyB, ink, new RectangleF(ix + 16 * S, iy + 7 * S, tw, 20 * S), nowrap);
                    Txt(g, string.Join(" · ", f.Evidence.Select(e => L.T(e.Label) + ": " + e.Value)), Draw.fSmall, muted, new RectangleF(ix + 16 * S, iy + 27 * S, tw, 18 * S), nowrap);
                    Txt(g, L.T(f.Next), Draw.fSmall, muted, new RectangleF(ix + 16 * S, iy + 45 * S, tw, 18 * S), nowrap);
                    iy += rowH;
                }
            }
            return c.Bottom;
        }

        // ================================================================== Agents: the passport
        // draw false: only its height, with the same sums
        float AiPassport(Graphics g, Agents.A a, Days.D d, string plan, float x, float y, float w, bool draw)
        {
            var p = AgentWork.Of(a.Key); var t = new List<string[]>();
            Action<string, AiVal, Func<double, string>> add = (name, v, say) => t.Add(new[] { L.T(name), AiSay(v, say), v == null || !v.Known ? "" : L.T(v.Label) });
            if (p != null)
            {
                add("Working this session", p.ActiveMin, AiMin); add("Idle this session", p.IdleMin, AiMin); if (p.IdleSince != DateTime.MinValue) add("Idle for", p.IdleForMin, AiMin);
                add("Highest memory", p.MemPeakMb, AiMem); add("Processor", p.Cpu, AiPct); add("GPU memory", p.GpuMb, AiMem);
                add("Disk writes", p.WriteMb, AiMem); add("Energy", p.EnergyWh, v => v.ToString("0.#", CultureInfo.CurrentCulture) + " Wh");
                add("Tokens in today", p.TokensInToday, AiTok); add("Tokens out today", p.TokensOutToday, AiTok);
            }
            string meas = L.T(AiVal.Word(AiBasis.Measured));
            if (a.Local) t.Add(new[] { L.T("On the CPU"), double.IsNaN(a.OnCpuPct) ? (Cfg.AiLook ? L.T("Not known") : L.T("Look at Ollama is off")) : Math.Round(a.OnCpuPct) + "%", double.IsNaN(a.OnCpuPct) ? "" : L.T(AiVal.Word(AiBasis.Reported)) });
            else t.Add(new[] { L.T("AI service"), !Cfg.AiProbe ? L.T("not checked") : double.IsNaN(a.ApiMs) ? (a.ApiFails > 0 ? string.Format(L.T("{0} failed"), a.ApiFails) : L.T("Not known")) : Math.Round(a.ApiMs) + " ms" + (a.ApiFails > 0 ? " · " + string.Format(L.T("{0} failed"), a.ApiFails) : ""), Cfg.AiProbe && !double.IsNaN(a.ApiMs) ? meas : "" });
            t.Add(new[] { L.T("Connections"), a.Local ? string.Format(L.T("{0} ({1} to the internet)"), a.Conns, a.External) : a.Conns.ToString(CultureInfo.CurrentCulture), meas });
            t.Add(new[] { L.T("Plans today"), plan ?? L.T("not set"), plan == null ? "" : L.T(AiVal.Word(AiBasis.Estimated)) });
            int cols = Math.Max(2, Math.Min(5, (int)(w / (150 * S)))); float tw = (w - (cols - 1) * 8 * S) / cols, th = 60 * S, y0 = y;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var wb = new SolidBrush(Theme.LvText(1))) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                Action<string, Font, Brush, float, float, float> say = (s, f, b, sx, sy, sw) => { if (draw) Txt(g, s, f, b, new RectangleF(sx, sy, Math.Max(10 * S, sw), 20 * S), nowrap); };
                for (int i = 0; i < t.Count; i++)
                {
                    float cx = x + (i % cols) * (tw + 8 * S), cy = y + (i / cols) * (th + 8 * S); if (draw) Theme.Fill(g, new RectangleF(cx, cy, tw, th), 8 * S, Theme.Card);
                    say(t[i][0], Draw.fSmall, muted, cx + 8 * S, cy + 5 * S, tw - 14 * S); say(t[i][1], Draw.fBody, ink, cx + 8 * S, cy + 21 * S, tw - 14 * S); say(t[i][2], Draw.fTiny, muted, cx + 8 * S, cy + 42 * S, tw - 14 * S);
                }
                y += ((t.Count + cols - 1) / cols) * (th + 8 * S);
                foreach (var pr in a.Problems.Take(2)) { say(pr, Draw.fSmall, wb, x, y, w); y += 20 * S; }
                if (p == null) { say(L.T("Not read yet"), Draw.fSmall, muted, x, y, w); return y + 20 * S - y0; }
                if (p.Groups.Count > 0)
                {
                    y += 6 * S; say(L.T("What it runs"), Draw.fSmall, sub, x, y, w); y += 22 * S;
                    foreach (var k in p.Groups)
                    {
                        string v = AiSay(k.Cpu, AiPct) + " CPU · " + AiSay(k.MemMb, AiMem);
                        say(L.T(AgentWork.KindWord(k.Kind)) + (k.Procs > 1 ? " × " + k.Procs : ""), Draw.fBody, ink, x, y, w * 0.34f); say(string.Join(", ", k.Programs), Draw.fSmall, muted, x + w * 0.35f, y + 2 * S, w * 0.32f); say(v, Draw.fSmall, muted, x + w * 0.68f, y + 2 * S, w * 0.32f); y += 22 * S;
                    }
                }
                if (p.Tree.Count > 1)
                {
                    y += 6 * S; say(L.T("What started what"), Draw.fSmall, sub, x, y, w); y += 22 * S;
                    foreach (var ch in p.Tree.Take(12))
                    {
                        float ind = Math.Min(6, ch.Depth) * 16 * S; say((ch.Depth > 0 ? "└ " : "") + ch.Program, Draw.fSmall, ink, x + ind, y, w * 0.6f - ind); say(AiSay(ch.MemMb, AiMem) + (ch.Started == DateTime.MinValue ? "" : " · " + ch.Started.ToString("HH:mm", CultureInfo.CurrentCulture)), Draw.fSmall, muted, x + w * 0.68f, y, w * 0.32f); y += 19 * S;
                    }
                    if (p.Tree.Count > 12) { say(string.Format(L.T("and {0} more"), p.Tree.Count - 12), Draw.fSmall, muted, x, y, w); y += 19 * S; }
                }
                y += 6 * S; say(L.T("Can't be known") + ": " + string.Join(" · ", AgentWork.CantKnow.Select(s => L.T(s))), Draw.fTiny, muted, x, y, w); y += 18 * S;
            }
            return y - y0;
        }
        // programs an agent started that still run after it closed
        float AiLeft(Graphics g, float x, float y, float w)
        {
            var l = AgentWork.LeftBehind(); if (l.Count == 0) return y - 14 * S; int n = Math.Min(8, l.Count);
            var c = AiCard(g, x, y, w, 44 * S + n * 24 * S + (l.Count > n ? 20 * S : 0)); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "more", L.T("Still running after the agent closed"), ix, iy); iy += 28 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                foreach (var o in l.Take(n))
                {
                    Txt(g, o.Program, Draw.fBody, ink, new RectangleF(ix, iy, iw * 0.35f, 20 * S), nowrap);
                    Txt(g, (o.Instance != "" ? o.Instance : o.Agent) + " · " + string.Format(L.T("closed {0} ago"), AiDur(DateTime.Now - o.Closed)) + " · " + AiSay(o.MemMb, AiMem), Draw.fSmall, muted, new RectangleF(ix + iw * 0.36f, iy + 2 * S, iw * 0.64f, 18 * S), nowrap); iy += 24 * S;
                }
                if (l.Count > n) Txt(g, string.Format(L.T("and {0} more"), l.Count - n), Draw.fSmall, muted, ix, iy);
            }
            return c.Bottom;
        }

        // ================================================================== Activity: one time line for the agents and the PC
        static readonly KeyValuePair<AiSpan, string>[] AiSpans = { new KeyValuePair<AiSpan, string>(AiSpan.Min5, "5 min"), new KeyValuePair<AiSpan, string>(AiSpan.Min30, "30 min"), new KeyValuePair<AiSpan, string>(AiSpan.Hour, "1 hour"), new KeyValuePair<AiSpan, string>(AiSpan.Today, "Today"), new KeyValuePair<AiSpan, string>(AiSpan.Days7, "7 days") };
        float AiTime(Graphics g, AiSpan span, bool pick, float x, float y, float w)
        {
            var v = AgentTimeline.Read(span); float ph = (pick ? 84 : 54) * S, h = (pick ? 84 : 44) * S + 2 * (ph + 22 * S) + 34 * S;
            var c = AiCard(g, x, y, w, h); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S; double ram = Agents.Current.RamMb;
            AiLabel(g, "time", pick ? L.T("Agents and this PC over time") : L.T("Today"), ix, iy); iy += 28 * S;
            using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (pick)
                {
                    float px = ix; foreach (var s in AiSpans) { string lb = L.T(s.Value); float pw = g.MeasureString(lb, s.Key == span ? Draw.fBodyB : Draw.fSmall).Width + 18 * S; var pr = new RectangleF(px, iy, pw, 24 * S); AiChip(g, pr, lb, s.Key == span, nowrap); var k = s.Key; Act(aiCanvas, pr, delegate { aiSpan = k; aiCanvas.Invalidate(); }, lb); px += pw + 6 * S; }
                    iy += 40 * S;
                }
                bool any = v.Ready && v.Points.Count > 1 && v.To > v.From;
                AiPlot(g, L.T("CPU"), any ? v : null, q => q.Cpu, q => q.PcCpu, ix, iy, iw, ph); iy += ph + 22 * S;
                AiPlot(g, L.T("Memory"), any ? v : null, q => ram > 0 ? 100 * q.MemMb / ram : double.NaN, q => q.PcMemPct, ix, iy, iw, ph); iy += ph + 6 * S;
                if (any)
                {
                    string fmt = Draw.Loc(span == AiSpan.Days7 ? "ddd HH:mm" : "HH:mm"), a0 = AiFrom(v).ToString(fmt, CultureInfo.CurrentCulture), b0 = v.To.ToString(fmt, CultureInfo.CurrentCulture);
                    Txt(g, a0, Draw.fTiny, muted, ix, iy); Txt(g, b0, Draw.fTiny, muted, ix + iw - g.MeasureString(b0, Draw.fTiny).Width, iy);
                }
                iy += 18 * S; float lx = ix;
                foreach (var lg in new[] { Tuple.Create(AiBar, L.T("agents")), Tuple.Create(Theme.Muted, L.T("the whole PC")) }) { Theme.Fill(g, new RectangleF(lx, iy + 4 * S, 9 * S, 9 * S), 2 * S, lg.Item1); Txt(g, lg.Item2, Draw.fSmall, muted, lx + 13 * S, iy); lx += 13 * S + g.MeasureString(lg.Item2, Draw.fSmall).Width + 14 * S; }
                string note = !v.Ready ? L.T("Reading...") : !any ? L.T("Nothing kept for this time yet.") : v.Notes.Count > 0 ? L.T(v.Notes[0]) : ""; if (note != "") Txt(g, note, Draw.fSmall, muted, new RectangleF(lx, iy, Math.Max(10 * S, ix + iw - lx), 18 * S), nowrap);
            }
            return c.Bottom;
        }
        // the graph starts where the readings do, not at an empty midnight
        static DateTime AiFrom(AgentTimeline.View v) { var p = v.Points.Count > 0 ? v.Points[0].T : v.From; return p > v.From && p < v.To ? p : v.From; }
        // 0-100%: the PC as a thin line, the agents filled under it; a gap in the readings stays a gap
        void AiPlot(Graphics g, string name, AgentTimeline.View v, Func<AgentTimeline.Point, double> agents, Func<AgentTimeline.Point, double> pc, float x, float y, float w, float h)
        {
            using (var muted = new SolidBrush(Theme.Muted)) using (var ln = new Pen(Theme.Line2))
            {
                Txt(g, name, Draw.fTiny, muted, x, y - 2 * S); float top = y + 14 * S, bot = y + h; string full = "100%"; Txt(g, full, Draw.fTiny, muted, x + w - g.MeasureString(full, Draw.fTiny).Width, y - 2 * S);
                g.DrawLine(ln, x, top, x + w, top); g.DrawLine(ln, x, bot, x + w, bot); if (v == null) return;
                var t0 = AiFrom(v); double sec = Math.Max(1, (v.To - t0).TotalSeconds); Func<DateTime, float> X = t => x + (float)(w * Math.Max(0, Math.Min(1, (t - t0).TotalSeconds / sec))); Func<double, float> Y = p => bot - (float)((bot - top) * Math.Max(0, Math.Min(100, p)) / 100);
                var sm = g.SmoothingMode; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                foreach (bool ag in new[] { true, false })
                {
                    var run = new List<PointF>(); Action flush = delegate
                    {
                        if (run.Count == 1) run.Add(new PointF(run[0].X + 1.5f * S, run[0].Y));
                        if (run.Count > 1 && ag) { var poly = new List<PointF>(run); poly.Add(new PointF(run[run.Count - 1].X, bot)); poly.Add(new PointF(run[0].X, bot)); using (var fb = new SolidBrush(Color.FromArgb(70, AiBar))) g.FillPolygon(fb, poly.ToArray()); }
                        if (run.Count > 1) using (var pn = new Pen(ag ? AiBar : Theme.Muted, (ag ? 1.8f : 1.2f) * S) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawLines(pn, run.ToArray());
                        run.Clear();
                    };
                    foreach (var q in v.Points) { double val = ag ? agents(q) : pc(q); if (q.Gap || double.IsNaN(val)) flush(); if (!double.IsNaN(val)) run.Add(new PointF(X(q.T), Y(val))); }
                    flush();
                }
                g.SmoothingMode = sm;
                foreach (var e in v.Events.Where(e => e.Kind == "started" || e.Kind == "closed" || e.Kind == "crashed" || e.Kind == "memory").Take(60)) using (var pn = new Pen(e.Level > 0 ? Theme.LvText(e.Level) : AiBar2, 1.5f * S)) { float ex = X(e.T); g.DrawLine(pn, ex, bot - 6 * S, ex, bot + 3 * S); }
            }
        }
        // programs an agent starts are routine: one line a minute with their names, and their ends left out - so a crash or full memory stands out
        static List<AgentTimeline.Event> AiEventRows(List<AgentTimeline.Event> all)
        {
            var l = new List<AgentTimeline.Event>();
            foreach (var e in all.Where(z => z.Kind != "tool_ended"))
            {
                var p = l.Count > 0 ? l[l.Count - 1] : null;
                if (p != null && e.Kind == "tool_started" && p.Kind == e.Kind && p.Instance == e.Instance && p.Agent == e.Agent && p.T.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture) == e.T.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture))
                { if (!p.Program.Split(new[] { ", " }, StringSplitOptions.None).Contains(e.Program)) p.Program += ", " + e.Program; continue; }
                l.Add(new AgentTimeline.Event { T = e.T, Kind = e.Kind, Agent = e.Agent, Instance = e.Instance, Program = e.Program, ProgramKind = e.ProgramKind, Value = e.Value, Level = e.Level });
            }
            return l;
        }
        float AiEvents(Graphics g, float x, float y, float w)
        {
            var v = AgentTimeline.Read(aiSpan); var l = AiEventRows(v.Events); int more = Math.Max(0, l.Count - 14); l = l.Take(14).ToList();
            var c = AiCard(g, x, y, w, 44 * S + Math.Max(1, l.Count) * 23 * S + (more > 0 ? 20 * S : 0)); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "report", L.T("Events in this time"), ix, iy); iy += 28 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (l.Count == 0) Txt(g, v.Ready ? L.T("Nothing kept for this time yet.") : L.T("Reading..."), Draw.fBody, muted, ix, iy);
                foreach (var e in l)
                {
                    string when = e.T.ToString(Draw.Loc(e.T.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm"), CultureInfo.CurrentCulture), who = e.Instance != "" ? e.Instance : e.Agent;
                    string what = L.T(AgentTimeline.EventWord(e.Kind)) + (e.Program != "" ? ": " + e.Program : "") + (double.IsNaN(e.Value) ? "" : " · " + e.Value.ToString("0", CultureInfo.CurrentCulture) + (e.Kind == "memory" ? "%" : ""));
                    Txt(g, when, Draw.fSmall, muted, ix, iy + 2 * S); using (var eb = new SolidBrush(e.Level > 0 ? Theme.LvText(e.Level) : Theme.Ink)) Txt(g, (who == "" ? "" : who + " · ") + what, Draw.fBody, eb, new RectangleF(ix + 72 * S, iy, iw - 72 * S, 20 * S), nowrap); iy += 23 * S;
                }
                if (more > 0) Txt(g, string.Format(L.T("and {0} more"), more), Draw.fSmall, muted, ix, iy);
            }
            return c.Bottom;
        }

        // ================================================================== Can I run more?
        float AiFits(Graphics g, float x, float y, float w)
        {
            var l = AgentPlan.Now(); float rowH = 48 * S; var c = AiCard(g, x, y, w, l.Count == 0 ? 74 * S : 44 * S + l.Count * rowH + 4 * S); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "check", L.T("What fits right now"), ix, iy); iy += 28 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var ln = new Pen(Theme.Line2)) using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (l.Count == 0) Txt(g, L.T("Not read yet"), Draw.fBody, muted, ix, iy);
                foreach (var a in l)
                {
                    g.DrawLine(ln, ix, iy, ix + iw, iy); string word = L.T(AgentPlan.VerdictWord(a.Verdict)); int lv = a.Verdict == "fits" ? 0 : a.Verdict == "tight" ? 1 : a.Verdict == "not_now" ? 2 : 3; float vw = g.MeasureString(word, Draw.fBodyB).Width;
                    Txt(g, L.T(a.Title) + (a.Agent != "" ? " · " + a.Agent : a.SizeGb > 0 ? " · " + a.SizeGb.ToString("0.#", CultureInfo.CurrentCulture) + " GB" : ""), Draw.fBodyB, ink, new RectangleF(ix, iy + 6 * S, iw - vw - 14 * S, 20 * S), nowrap);
                    using (var vb = new SolidBrush(Theme.LvText(lv))) Txt(g, word, Draw.fBodyB, vb, ix + iw - vw, iy + 6 * S);
                    string why = ""; foreach (var f in a.Facts) { string one = (why == "" ? "" : why + " · ") + L.T(f.Label) + ": " + (f.Value == "" ? "-" : f.Value); if (why != "" && g.MeasureString(one, Draw.fSmall).Width > iw) break; why = one; } if (why == "") why = L.T(a.Why);   /* whole facts only: none cut in the middle */
                    Txt(g, why, Draw.fSmall, muted, new RectangleF(ix, iy + 26 * S, iw, 18 * S), nowrap); iy += rowH;
                }
            }
            return c.Bottom;
        }

        // self-test: every tab paints, wide and narrow, with agents open; old links land; a missing value never reads as 0
        internal string AiTabsCheck()
        {
            var bad = new List<string>(); string was = aiTab; if (aiCanvas == null) BuildAiPage(); var size = aiCanvas.Size; var dock = aiCanvas.Dock; var open = aiOpenRows.ToList();
            try
            {
                if (AiTabOf("now") != "over" || AiTabOf("hist") != "act" || AiTabOf("run") != "run" || AiTabOf("nowhere") != "" || AiTabOf(null) != "") bad.Add("links to a tab");
                string wd; int vl; if (AgentDoor.Ready(10, 95, double.NaN, double.NaN, out wd) == "" || AiVerdict(new Agents.Now { CpuAll = 10, MemPct = 95, RamMb = 16384 }, out vl) == L.T("Free for heavy work")) bad.Add("free for heavy work with the memory full");
                string no = AiSay(AiVal.No("Not read yet"), AiMem), none = AiSay(null, AiMem), nan = AiSay(AiVal.Measured(double.NaN), AiMem), est = AiSay(AiVal.Estimated(5), AiPct);
                if (no != L.T("Not read yet") || none != L.T("Not read yet") || nan != L.T("Not known") || !est.StartsWith("≈", StringComparison.Ordinal)) bad.Add("values: " + no + " / " + none + " / " + nan + " / " + est);
                SelfTest.AgentDemo.Load(); foreach (var a in Agents.Current.List) aiOpenRows.Add(a.Key);
                aiCanvas.Dock = DockStyle.None;
                foreach (int w in new[] { 1100, 520 }) foreach (var t in AiTabs)
                    using (var bmp = new Bitmap(w, 900)) using (var g = Graphics.FromImage(bmp))
                    {
                        aiCanvas.Size = new Size(w, 900); aiTab = t[0]; try { Prep(g); PaintAi(g); } catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add(t[0] + " at " + w + ": " + e.GetType().Name + " " + e.Message); }
                        if (aiCanvas.AutoScrollMinSize.Height <= 60) bad.Add(t[0] + " at " + w + ": nothing on it");
                    }
            }
            finally { SelfTest.AgentDemo.Clear(); aiTab = was; aiOpenRows.Clear(); foreach (var k in open) aiOpenRows.Add(k); aiCanvas.Size = size; aiCanvas.Dock = dock; }
            return string.Join("; ", bad);
        }
        // the five tabs as pictures, for a person to look at: only when a test run names a folder (ADEEBOMETER_AIPICS)
        internal void AiTabsPictures(string dir)
        {
            System.IO.Directory.CreateDirectory(dir); if (aiCanvas == null) BuildAiPage(); string was = aiTab, lang = L.Code; bool dark = Theme.Dark; aiCanvas.Dock = DockStyle.None;
            try
            {
                SelfTest.AgentDemo.Load(); foreach (var a in Agents.Current.List.Take(1)) aiOpenRows.Add(a.Key);
                foreach (var m in new[] { Tuple.Create("light", "en", false, 1100), Tuple.Create("dark", "en", true, 1100), Tuple.Create("arabic", "ar", false, 1100), Tuple.Create("french-narrow", "fr", false, 560) })
                {
                    L.Use(m.Item2); Theme.Apply(m.Item3);
                    foreach (var t in AiTabs)
                    {
                        aiTab = t[0]; aiCanvas.Size = new Size(m.Item4, 1500);
                        for (int pass = 0; pass < 2; pass++)   /* the first paint asks for what is read in the background */
                            using (var bmp = new Bitmap(m.Item4, 1500)) using (var g = Graphics.FromImage(bmp))
                            {
                                g.Clear(Theme.Page); Prep(g); MirPaint(g, aiCanvas, () => PaintAi(g)); if (pass == 0) { System.Threading.Thread.Sleep(700); continue; }
                                bmp.Save(System.IO.Path.Combine(dir, m.Item1 + "-" + t[0] + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                            }
                    }
                }
            }
            finally { SelfTest.AgentDemo.Clear(); L.Use(lang); Theme.Apply(dark); aiTab = was; aiOpenRows.Clear(); aiCanvas.Dock = DockStyle.Fill; }
        }
    }
}
