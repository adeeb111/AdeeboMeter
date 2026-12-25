// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 25 Dec (Adeeb: "focus on plain statements ... so the app is for everyone"): My PC, My Internet, My Security and History open with the
    // answer in one sentence, then what it means for you - the figure beside the words, never instead of them. Every number is still
    // here: "Show the numbers" opens the whole page under it, and the choice is kept (Cfg.Numbers). A statement is only made from
    // something measured; anything else says it isn't measured. The Classic layout keeps its pages as they were.
    sealed partial class FullView
    {
        sealed class SayRow { public string Icon = "", Head = "", Line = "", Num = "", Btn = ""; public int Lv = 3; public Action Go; }
        static bool PlainOnly { get { return SideLook && !Cfg.Numbers; } }

        // the plate: the gauge, the answer, one line under it, one button. Returns the y under it
        float PaintSay(Graphics g, DB c, float x, float y, float w, int lv, string head, string line, string btn, Action go)
        {
            float gw = w > 720 * S ? 150 * S : 0, bw = btn == "" ? 0 : g.MeasureString(btn, Draw.fBtn).Width + 36 * S, ix = x + 24 * S + gw, iw = Math.Max(120 * S, w - gw - 48 * S - (bw > 0 ? bw + 16 * S : 0));
            var hf = Draw.Measure(head, Draw.fHero, 0).Width <= iw ? Draw.fHero : Draw.fBig; float hh = Draw.Measure(head, hf, (int)iw).Height, lh = line == "" ? 0 : Draw.Measure(line, Draw.fBody, (int)iw).Height + 4 * S;
            var r = new RectangleF(x, y, w, Math.Max(116 * S, hh + lh + 40 * S));
            if (!Kit.Off(g, r))
            {
                Theme.Fill(g, r, 20 * S, OvPlate); if (Theme.HighContrast) Theme.Stroke(g, r, 20 * S, Theme.Line, 1);
                if (gw > 0) Theme.Gauge(g, new RectangleF(x + 22 * S, y + (r.Height - gw * 0.55f) / 2, gw - 26 * S, gw * 0.55f), lv, OvInk);
                float ty = y + (r.Height - hh - lh) / 2;
                using (var b = new SolidBrush(OvInk)) using (var f = Reads(head)) g.DrawString(head, hf, b, new RectangleF(ix, ty, iw + 4 * S, hh + 4), f);
                if (line != "") using (var b = new SolidBrush(OvSoftInk)) using (var f = Reads(line)) g.DrawString(line, Draw.fBody, b, new RectangleF(ix + 2 * S, ty + hh + 4 * S, iw, lh + 4), f);
            }
            if (bw > 0)
            {
                var br = new RectangleF(r.Right - 22 * S - bw, y + (r.Height - 38 * S) / 2, bw, 38 * S); ActNamed(c, br, go, btn);
                if (!Kit.Off(g, br)) { Theme.Fill(g, br, 19 * S, OvInk); using (var b = new SolidBrush(OvPlate)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(btn, Draw.fBtn, b, br, cf); }
            }
            return r.Bottom + 14 * S;
        }
        // a card of statements: an icon in the state's colour, the statement, what it means, the figure, and a button or a tick
        float PaintSayRows(Graphics g, DB c, float x, float y, float w, List<SayRow> rows)
        {
            if (rows.Count == 0) return y; float rh = 62 * S; var card = new RectangleF(x, y, w, rows.Count * rh + 12 * S); Kit.Box(g, card, 18 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted)) using (var one = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                for (int i = 0; i < rows.Count; i++)
                {
                    var q = rows[i]; var r = new RectangleF(x + 8 * S, y + 6 * S + i * rh, w - 16 * S, rh); float right = r.Right - 12 * S; bool known = q.Lv >= 0 && q.Lv <= 2;
                    if (q.Btn != "")
                    {
                        float bw = g.MeasureString(q.Btn, Draw.fBtn).Width + 28 * S; var br = new RectangleF(right - bw, r.Y + (rh - 34 * S) / 2, bw, 34 * S); right = br.X - 14 * S; ActNamed(c, br, q.Go, q.Btn + ": " + q.Head);
                        if (!Kit.Off(g, br)) using (var bb = new SolidBrush(Kit.Btn(g, br, q.Lv == 2))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(q.Btn, Draw.fBtn, bb, br, cf);
                    }
                    else if (q.Lv == 0) { Kit.Icon(g, "check", new RectangleF(right - 18 * S, r.Y + (rh - 18 * S) / 2, 18 * S, 18 * S), Theme.LvText(0)); right -= 32 * S; }
                    if (Kit.Off(g, r)) continue;
                    if (q.Num != "") { float nw = g.MeasureString(q.Num, Draw.fBody).Width; g.DrawString(q.Num, Draw.fBody, mut, right - nw, r.Y + (rh - Draw.fBody.GetHeight(g)) / 2); right -= nw + 14 * S; }
                    var ir = new RectangleF(r.X + 10 * S, r.Y + (rh - 38 * S) / 2, 38 * S, 38 * S); Color ic = known ? Theme.LvText(q.Lv) : Theme.Muted;
                    Theme.Fill(g, ir, 11 * S, q.Lv == 1 || q.Lv == 2 ? Theme.LvSoft(q.Lv) : Theme.Soft); Glyphs.Draw(g, q.Icon, new RectangleF(ir.X + 9 * S, ir.Y + 9 * S, 20 * S, 20 * S), ic);
                    float tx = ir.Right + 14 * S, tw = Math.Max(30 * S, right - tx), h1 = Draw.fBodyB.GetHeight(g), h2 = q.Line == "" ? 0 : Draw.fSmall.GetHeight(g) + 3 * S, ty = r.Y + (rh - h1 - h2) / 2;
                    g.DrawString(q.Head, Draw.fBodyB, ink, new RectangleF(tx, ty, tw, h1 + 2), one); if (q.Line != "") g.DrawString(q.Line, Draw.fSmall, sub, new RectangleF(tx, ty + h1 + 3 * S, tw, h2 + 2), one);
                }
            return card.Bottom + 14 * S;
        }
        // the way to every number on the page, in the same place whether it is open or not
        float PaintNumbersBtn(Graphics g, DB c, float x, float y, float w)
        {
            string t = L.T(Cfg.Numbers ? "Hide the numbers" : "Show the numbers"); float bw = g.MeasureString(t, Draw.fBtn).Width + 52 * S; var r = new RectangleF(x, y, bw, 36 * S);
            ActNamed(c, r, delegate { Cfg.Numbers = !Cfg.Numbers; Cfg.Save(); c.Invalidate(); }, t); if (Kit.Off(g, r)) return r.Bottom + 16 * S;
            using (var b = new SolidBrush(Kit.Btn(g, r, false))) g.DrawString(t, Draw.fBtn, b, r.X + 16 * S, r.Y + (r.Height - Draw.fBtn.GetHeight(g)) / 2);
            float ax = r.Right - 20 * S, ay = r.Y + r.Height / 2, d = Cfg.Numbers ? -1 : 1;
            using (var p = new Pen(Theme.Muted, 1.7f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }) g.DrawLines(p, new[] { new PointF(ax - 5 * S, ay - 2.5f * S * d), new PointF(ax, ay + 2.5f * S * d), new PointF(ax + 5 * S, ay - 2.5f * S * d) });
            return r.Bottom + 16 * S;
        }
        static string Count1(int n, string one, string many) { return n == 1 ? L.T(one) : string.Format(CultureInfo.CurrentCulture, L.T(many), n); }

        // ---------- My PC
        internal static string CarePlain(int[] cnt, int all, bool busy)
        {
            return busy ? L.T("Checking your PC...") : cnt[2] > 0 ? Count1(cnt[2], "One thing on your PC needs fixing.", "{0} things on your PC need fixing.") : cnt[3] == all ? L.T("Your PC hasn't been checked yet.")
                : cnt[1] > 0 ? Count1(cnt[1], "Your PC is fine. One thing is worth a look.", "Your PC is fine. {0} things are worth a look.") : L.T("Your PC is fine.");
        }
        string plainPc = "", plainNet = ""; float careCardH;
        float PaintCareCards(Graphics g, float x, float y, float w)
        {
            careCardH = 118 * S; float cx = x, cy = y, cw = w; PaintCareWords(g, cx, cy, cw);
            LiveSpot(careCanvas, "care.words", new RectangleF(x, y, w, careCardH), careCanvas.BackColor, gg => PaintCareWords(gg, cx, cy, cw));
            return y + careCardH + 14 * S;
        }
        void PaintCareWords(Graphics g, float x, float y, float w)
        {
            var s = snap; int lv = s.Path.Length > 0 ? s.Path[0] : 3; var pf = s.Sit == null ? null : s.Sit.Worst(Situation.Part.Pc); bool mem, held, disk; PcReading(lv, pf, s, out mem, out held, out disk);
            bool bad = (lv == 1 || lv == 2) && pf != null, cpuBad = bad && !mem && !disk && pf.K != Situation.Kind.Space; var l = new List<Tuple<string, string, string, string, double, int, string>>();   /* icon, name, word, line, 0..100, level, page */
            string busy = s.Busiest != null && s.Busiest.Named ? s.Busiest.Name : "", top = s.TopMem.Count > 0 ? s.TopMem[0].Name : "";
            l.Add(Tuple.Create("cpu", "Speed", double.IsNaN(s.Cpu) ? "Not measured yet" : s.Cpu > 88 ? "Very busy" : s.Cpu >= 70 ? "Busy" : "Plenty of room", !double.IsNaN(s.Cpu) && s.Cpu >= 40 && busy != "" ? string.Format(CultureInfo.CurrentCulture, L.T("{0} is working the most."), busy) : "", s.Cpu, cpuBad ? lv : 0, "hw"));
            l.Add(Tuple.Create("chart", "Memory", double.IsNaN(s.Mem) ? "Not measured yet" : s.Mem >= 90 ? "Nearly full" : s.Mem >= 80 ? "Getting full" : "Plenty free", top != "" ? string.Format(CultureInfo.CurrentCulture, L.T("{0} holds the most."), top) : "", s.Mem, bad && mem ? lv : 0, "hw"));
            double room = double.NaN; lock (careRes) { double v; if (careBar.TryGetValue("disk", out v)) room = v * 100; }
            l.Add(Tuple.Create("database", "Space", double.IsNaN(room) ? "Not measured yet" : room >= 90 ? "Nearly full" : room >= 80 ? "Getting full" : "Fine for now", L.T("The drive Windows is on."), room, double.IsNaN(room) ? 0 : CareBarLv(room / 100, 0), "storage"));
            var ps = SystemInformation.PowerStatus; double bat = ps.BatteryLifePercent >= 0 && ps.BatteryLifePercent <= 1 ? ps.BatteryLifePercent * 100 : double.NaN;
            if (!double.IsNaN(bat) && (ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryChargeStatus != BatteryChargeStatus.Unknown)
            { bool plug = ps.PowerLineStatus == PowerLineStatus.Online; l.Add(Tuple.Create("bolt", "Battery", plug && bat < 98 ? "Charging" : plug ? "Full" : bat < 20 ? "Running low" : "Good charge", "", bat, !plug && bat < 20 ? 1 : 0, "tool:battery")); }
            float gap = 12 * S, cw = (w - (l.Count - 1) * gap) / l.Count;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var mut = new SolidBrush(Theme.Muted)) using (var one = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                for (int i = 0; i < l.Count; i++)
                {
                    var q = l[i]; var r = new RectangleF(x + i * (cw + gap), y, cw, careCardH); bool warn = q.Item6 == 1 || q.Item6 == 2; string go = q.Item7;
                    ActNamed(careCanvas, r, delegate { if (go.StartsWith("tool:", StringComparison.Ordinal)) FixGo(go); else { tab = go; ShowTab(); SyncNav(); } }, L.T(q.Item2) + ": " + L.T(q.Item3)); if (Kit.Off(g, r)) continue;
                    Kit.Box(g, r, 18 * S); Glyphs.Draw(g, q.Item1, new RectangleF(r.X + 16 * S, r.Y + 15 * S, 18 * S, 18 * S), Theme.BlueText);
                    string num = Draw.Fmt(q.Item5, "0", "%"); float nw = double.IsNaN(q.Item5) ? 0 : g.MeasureString(num, Draw.fBody).Width; if (nw > 0) g.DrawString(num, Draw.fBody, mut, r.Right - 16 * S - nw, r.Y + 14 * S);
                    g.DrawString(L.T(q.Item2), Draw.fBodyB, sub, new RectangleF(r.X + 40 * S, r.Y + 14 * S, r.Width - 60 * S - nw, 20 * S), one);
                    using (var wb = new SolidBrush(warn ? Theme.LvText(q.Item6) : Theme.Ink)) g.DrawString(L.T(q.Item3), Draw.fTitle, wb, new RectangleF(r.X + 15 * S, r.Y + 41 * S, r.Width - 28 * S, Draw.fTitle.GetHeight(g) + 2), one);
                    if (q.Item4 != "") g.DrawString(q.Item4, Draw.fSmall, sub, new RectangleF(r.X + 16 * S, r.Y + 68 * S, r.Width - 30 * S, Draw.fSmall.GetHeight(g) + 2), one);
                    var tr = new RectangleF(r.X + 16 * S, r.Bottom - 19 * S, r.Width - 32 * S, 6 * S); Theme.Fill(g, tr, 3 * S, Theme.Track);
                    if (!double.IsNaN(q.Item5)) Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(6 * S, tr.Width * (float)Math.Max(0, Math.Min(100, q.Item5)) / 100), tr.Height), 3 * S, warn ? Theme.Lv(q.Item6) : Theme.Green);
                }
        }

        // ---------- My Internet
        // what the measured delay, wobble and loss mean for a call and a game; level 3 = not measured
        internal static int CallLv(double ping, double jit, double loss) { return double.IsNaN(ping) || double.IsNaN(loss) ? 3 : loss >= 3 || ping >= 300 || !double.IsNaN(jit) && jit >= 50 ? 2 : loss >= 1 || ping >= 150 || !double.IsNaN(jit) && jit >= 30 ? 1 : 0; }
        internal static int GameLv(double ping, double jit, double loss) { return double.IsNaN(ping) || double.IsNaN(loss) ? 3 : loss >= 3 || ping >= 150 ? 2 : loss >= 1 || ping >= 60 || !double.IsNaN(jit) && jit >= 20 ? 1 : 0; }
        internal static string DownTime(double gb, double mbps) { double m = gb * 8000 / mbps / 60; return m < 1.5 ? L.T("a minute") : m < 90 ? L.F("{0} minutes", Math.Round(m).ToString("0", CultureInfo.CurrentCulture)) : L.F("{0} hours", (m / 60).ToString(m < 600 ? "0.0" : "0", CultureInfo.CurrentCulture)); }
        float PaintNetPlain(Graphics g, float x, float y, float w)
        {
            var s = snap; int part = 0, lv = 0; bool any = false; for (int i = 1; i < 5 && i < s.Path.Length; i++) { if (s.Path[i] <= 2 && s.Path[i] >= 0) any = true; if ((s.Path[i] == 1 || s.Path[i] == 2) && s.Path[i] > lv) { lv = s.Path[i]; part = i; } }
            double ping = double.IsNaN(s.PingSteady) ? s.Ping : s.PingSteady, loss = double.IsNaN(s.LossSteady) ? s.LossPct : s.LossSteady, jit = s.Jitter; string ms = Draw.Fmt(ping, "0", " ms");
            int show = s.Offline ? 2 : !any || s.Waiting && lv == 0 ? 3 : lv;
            string head = L.T(s.Offline ? "You're offline." : show == 3 ? "Checking your internet..." : lv == 2 ? "Your internet has a problem." : lv == 1 ? "Your internet is a bit slow." : "Your internet is working well.");
            string line = s.Offline || show == 3 ? "" : lv == 0 ? (ping < 60 && loss < 1 ? L.T("It answers quickly and nothing gets lost.") : "") : L.T(part == 1 ? "The trouble is between this PC and your router." : part == 2 ? "The trouble is at your provider." : part == 3 ? "The trouble is with finding websites by name." : "The trouble is out on the internet, past your router.");
            y = PaintSay(g, mynetCanvas, x, y, w, show, head, line, L.T(lv > 0 || s.Offline ? "Find the break" : "Speed test"), lv > 0 || s.Offline ? (Action)delegate { tab = "break"; ShowTab(); SyncNav(); } : delegate { FixGo("run:speedtest"); });
            if (s.Offline) return y;
            int cl = CallLv(ping, jit, loss), gl = GameLv(ping, jit, loss); var sp = SpeedTest.Last; double down = sp == null ? double.NaN : sp.Down; bool fast = !double.IsNaN(down) && down > 0; int films = fast ? (int)(down / 25) : 0;
            var rows = new List<SayRow> {
                new SayRow { Icon = "camera", Lv = cl, Head = L.T("Video calls"), Line = L.T(cl == 3 ? "Not measured yet" : cl == 0 ? "They should stay smooth." : cl == 1 ? "They may stutter now and then." : "They are likely to break up."), Num = double.IsNaN(jit) ? "" : L.T("wobble") + " " + Draw.Fmt(jit, "0", " ms") },
                new SayRow { Icon = "game", Lv = gl, Head = L.T("Online games"), Line = L.T(gl == 3 ? "Not measured yet" : gl == 0 ? "Quick enough for fast games." : gl == 1 ? "Fine for most games." : "You will feel a delay."), Num = double.IsNaN(ping) ? "" : ms },
                new SayRow { Icon = "play", Lv = !fast ? 3 : films >= 1 ? 0 : 1, Head = L.T("Films in 4K"), Line = !fast ? L.T("A speed test tells.") : films >= 2 ? string.Format(CultureInfo.CurrentCulture, L.T("About {0} at the same time."), Math.Min(films, 20)) : L.T(films == 1 ? "One at a time." : "Too slow for 4K. HD should work."), Num = fast ? Draw.Fmt(down, down < 10 ? "0.0" : "0", " Mb/s") : "" },
                new SayRow { Icon = "database", Lv = !fast ? 3 : 0, Head = L.T("Big downloads"), Line = !fast ? L.T("A speed test tells.") : string.Format(CultureInfo.CurrentCulture, L.T("A 50 GB game takes about {0}."), DownTime(50, down)) } };
            return PaintSayRows(g, mynetCanvas, x, y, w, rows);
        }

        // ---------- My Security
        float PaintSecPlain(Graphics g, float x, float y, float w, SecVisualData d, int fix, int look)
        {
            var list = d == null ? new List<Tuple<string, string[]>>() : d.Fix; string first = list.Count > 0 ? L.T(list[0].Item2[1]) : "";
            string head = d == null ? L.T("Your PC hasn't had a security checkup yet.") : fix > 0 ? Count1(fix, "One thing to fix on this PC.", "{0} things to fix on this PC.") : look > 0 ? Count1(look, "Nothing to fix. One thing is worth a look.", "Nothing to fix. {0} things are worth a look.") : L.T("Nothing to fix.");
            if (d != null && fix == 0 && list.Count > 0) head = Count1(list.Count, "One thing to fix on this PC.", "{0} things to fix on this PC.");   /* never "safe" over a list of open locks */
            y = PaintSay(g, secviewCanvas, x, y, w, d == null ? 3 : list.Count > 0 && list[0].Item2[0] == "2" ? 2 : fix > 0 || list.Count > 0 || look > 0 ? 1 : 0, head, first != "" ? L.F("Start with: {0}", first) : "", d == null ? L.T("Run the checkup") : L.T("Open the checkup"), delegate { MsGo("security"); if (d == null) SecRun(null); });
            var rows = new List<SayRow>();
            foreach (var t in list.Take(4))
            {
                var o = t.Item2; var lk = SecLocks.FirstOrDefault(z => z[0] == t.Item1); string fx = o.Length > 5 && o[5].StartsWith("fix:", StringComparison.Ordinal) ? o[5].Substring(4) : "";
                rows.Add(new SayRow { Icon = lk == null ? "shield" : lk[2], Lv = o[0] == "2" ? 2 : 1, Head = L.T(o[1]) + (o[2] != "" ? " - " + L.T(o[2]) : ""), Line = o.Length > 3 ? L.T(o[3]) : "", Btn = L.T(fx == "" ? "Open the checkup" : fx.StartsWith("url:", StringComparison.Ordinal) ? "Open the router" : "Open setting"), Go = fx == "" ? (Action)delegate { MsGo("security"); } : delegate { SecFix(fx); } });
            }
            if (list.Count > 4) rows.Add(new SayRow { Icon = "book", Head = string.Format(CultureInfo.CurrentCulture, L.T("{0} more in the checkup"), list.Count - 4), Btn = L.T("Open the checkup"), Go = delegate { MsGo("security"); } });
            y = PaintSayRows(g, secviewCanvas, x, y, w, rows); rows = new List<SayRow>();
            if (d != null)
            {
                var ok = Enumerable.Range(0, SecLocks.Length).Where(i => d.Locks[i] == 0).Select(i => L.T(SecLocks[i][1])).ToList();
                if (ok.Count > 0) rows.Add(new SayRow { Icon = "lock", Lv = 0, Head = string.Format(CultureInfo.CurrentCulture, L.T(ok.Count == SecLocks.Length ? "All {0} of Windows' locks are fine" : "{0} of Windows' locks are fine"), ok.Count), Line = string.Join(", ", ok) });
            }
            var open = msSess.Where(z => z.Open).Select(z => z.App).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); var used = msSess.Where(z => !z.Open && z.Stop >= DateTime.Today).Select(z => z.App).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (msVer >= 0) rows.Add(new SayRow { Icon = "camera", Lv = open.Count > 0 ? 1 : 0, Head = L.T(open.Count > 0 ? "Your camera or microphone is in use" : "Nobody is using your camera or microphone"), Line = open.Count > 0 ? string.Join(", ", open.Take(4)) : used.Count > 0 ? L.F("Used today by {0}", string.Join(", ", used.Take(3))) : L.T("Not used today"), Btn = open.Count > 0 ? L.T("Show me") : "", Go = delegate { MsGo("privacy"); } });
            return PaintSayRows(g, secviewCanvas, x, y, w, rows);
        }

        // ---------- History
        float PaintDayPlain(Graphics g, float x, float y, float w)
        {
            var day = Notes.Recent().Where(n => n.T >= DateTime.Today && n.Held == "").ToList(); int bad = day.Count(n => n.Lv == 2), look = day.Count(n => n.Lv == 1); var top = day.Where(n => n.Lv == (bad > 0 ? 2 : 1)).OrderByDescending(n => n.T).FirstOrDefault();
            string head = bad > 0 ? Count1(bad, "One problem today.", "{0} problems today.") : look > 0 ? Count1(look, "Nothing serious today. One thing is worth a look.", "Nothing serious today. {0} things are worth a look.") : L.T("A quiet day.");
            return PaintSay(g, changesCanvas, x, y, w, bad > 0 ? 2 : look > 0 ? 1 : 0, head, top != null ? EventShown(top.Title) : L.T("No problems seen so far today."), "", null);
        }

        // once a second, only the page that is open, and only when what it says changed
        void PlainTick()
        {
            if (!SideLook) return; var s = snap;
            if (tab == "care")
            {
                string k = Draw.Fmt(s.Cpu, "0", "|") + Draw.Fmt(s.Mem, "0", "|") + (s.Path.Length > 0 ? s.Path[0] : 3) + "|" + (int)(SystemInformation.PowerStatus.BatteryLifePercent * 100) + SystemInformation.PowerStatus.PowerLineStatus;
                if (k != plainPc) { plainPc = k; RedrawSpots(careCanvas, "care.words"); }
            }
            else if (tab == "mynet")
            {
                double p = double.IsNaN(s.PingSteady) ? s.Ping : s.PingSteady; var sp = SpeedTest.Last;
                string k = string.Join(",", s.Path.Skip(1)) + "|" + s.Offline + s.Waiting + "|" + (double.IsNaN(p) ? "-" : Math.Round(p / 5).ToString(CultureInfo.InvariantCulture)) + "|" + (double.IsNaN(s.Jitter) ? "-" : Math.Round(s.Jitter / 5).ToString(CultureInfo.InvariantCulture)) + "|" + Draw.Fmt(s.LossSteady, "0", "") + "|" + (sp == null ? 0 : sp.T.Ticks);
                if (k != plainNet) { plainNet = k; mynetCanvas.Invalidate(new Rectangle(0, 0, mynetCanvas.ClientSize.Width, Math.Max(1, Sc(420) + mynetCanvas.AutoScrollPosition.Y))); }
            }
        }
    }
}
