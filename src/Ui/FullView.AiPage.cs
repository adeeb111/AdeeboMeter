// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "yes, and only show it when you detect it's installed"): AI & Agents - on the bar only when an AI app is on
    // this PC (AiApps). One look: is the PC free for heavy work, the graphics card's memory, the models Ollama holds (with Look
    // at Ollama on), the AI apps' time today and the times they ran during a call or a game. The numbers come off the UI thread
    // every 10 s while the page is open; nothing runs for it when it is closed.
    sealed partial class FullView
    {
        Panel aiPage; DB aiCanvas;
        sealed class AiSnap { public double GpuUsed = double.NaN, GpuTotal = double.NaN, Cpu = double.NaN, Mem = double.NaN; public string Busy = "", Models = ""; public List<Tuple<string, double, bool>> Today = new List<Tuple<string, double, bool>>(); public List<string> Clashes = new List<string>(); }
        volatile AiSnap aiSnap; DateTime aiAt = DateTime.MinValue; volatile bool aiBusy; long aiNavVer = -1;
        Panel BuildAiPage()
        {
            aiPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            aiCanvas = new DB { Name = "aiCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            aiCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintAi(e.Graphics); }; Wire(aiCanvas);
            aiPage.Controls.Add(aiCanvas);
            return aiPage;
        }
        // each second (the window's tick): the bar when the AI apps found change, the page's numbers while it is open
        void AiTick()
        {
            AiApps.Tick();
            long v = System.Threading.Interlocked.Read(ref AiApps.Ver);
            if (v != aiNavVer) { aiNavVer = v; AiOnBar(); if (navStrip != null) BuildNavBar(); }
            if (tab != "ai" || aiCanvas == null || aiBusy || (DateTime.UtcNow - aiAt).TotalSeconds < 10) return;
            aiAt = DateTime.UtcNow; aiBusy = true; var m = M;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try { aiSnap = AiRead(m); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ai page: " + e.Message); }
                finally { aiBusy = false; }
                try { if (!IsDisposed) BeginInvoke((Action)delegate { if (aiCanvas != null && tab == "ai") aiCanvas.Invalidate(); }); } catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; }
            });
        }
        // the first time an AI app is found, the page gets a place on the bar (once - after that the user's bar is the user's)
        static void AiOnBar()
        {
            if (!AiApps.Shown || Cfg.AiBar) return;
            Cfg.AiBar = true; var l = Cfg.NavClean(Cfg.Nav).Split(',').Where(z => z != "").ToList();
            if (!l.Contains("ai") && l.Count < Cfg.NavMax) { int at = l.IndexOf("time"); if (at < 0) l.Add("ai"); else l.Insert(at, "ai"); Cfg.Nav = Cfg.NavClean(string.Join(",", l)); }
            Cfg.Save();
        }
        static AiSnap AiRead(Monitor m)
        {
            var s = new AiSnap(); var gpu = AppTrack.GpuCard(); s.GpuUsed = gpu[0]; s.GpuTotal = gpu[1]; s.Busy = AppTrack.Busy(); s.Models = Cfg.AiLook ? AppTrack.ModelsNow : "";
            if (m != null) { s.Cpu = m.Cpu.Last; s.Mem = m.Mem.Last; }
            var today = AppTrack.Read(DateTime.Today, "", "ai");
            s.Today = today.GroupBy(c => AiApps.Pretty(c[2])).Select(g => Tuple.Create(g.Key, g.Sum(c => { double v; return double.TryParse(c[5], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }) / 60, g.Any(c => c[1] == "running"))).OrderByDescending(t => t.Item2).Take(6).ToList();
            // an AI app that ran during a call or a game in the last 7 days, and the lag in that call or game
            var week = AppTrack.Read(DateTime.Now.AddDays(-7), "", ""); Func<string, DateTime> T = v => { DateTime t; return v == "running" ? DateTime.Now : DateTime.TryParseExact(v, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; };
            var ai = week.Where(c => c[3] == "ai").ToList();
            foreach (var c in week.Where(c => c[3] == "call" || c[3] == "game").OrderByDescending(c => c[0], StringComparer.Ordinal))
            {
                DateTime a = T(c[0]), b = T(c[1]); var hit = ai.FirstOrDefault(x => T(x[0]) < b && T(x[1]) > a); if (hit == null) continue;
                string when = a.ToString(a.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentCulture); string spikes = c[15] == "" ? "0" : c[15];
                s.Clashes.Add(c[3] + "|" + string.Format(L.T(c[3] == "call" ? "{0} ran during your call at {1}: {2} lag spikes" : "{0} ran during your game at {1}: {2} lag spikes"), AiApps.Pretty(hit[2]), when, spikes));
                if (s.Clashes.Count >= 3) break;
            }
            return s;
        }
        void PaintAi(Graphics g)
        {
            g.TranslateTransform(aiCanvas.AutoScrollPosition.X, aiCanvas.AutoScrollPosition.Y);
            float x = 22 * S, y = 16 * S, w = aiCanvas.ClientSize.Width - 44 * S; Begin(aiCanvas);
            var s = aiSnap; if (s == null) { aiAt = DateTime.MinValue; s = new AiSnap(); }
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                // the head and the verdict
                Kit.Icon(g, "ai", new RectangleF(x, y + 2 * S, 24 * S, 24 * S), Theme.Blue);
                g.DrawString(L.T("AI & Agents"), Draw.fHead, ink, x + 32 * S, y);
                bool busyCpu = !double.IsNaN(s.Cpu) && s.Cpu > 70; int lv = s.Busy != "" || busyCpu ? 1 : 0;
                string verdict = s.Busy != "" ? L.T("You're busy - keep agents light") : busyCpu ? L.T("The PC is busy") : L.T("Free for heavy work");
                var vs = g.MeasureString(verdict, Draw.fSmall); var vr = new RectangleF(x + w - vs.Width - 16 * S, y + 4 * S, vs.Width + 16 * S, 22 * S);
                Theme.Fill(g, vr, 11 * S, Theme.LvSoft(lv)); using (var vb = new SolidBrush(Theme.LvText(lv))) g.DrawString(verdict, Draw.fSmall, vb, vr.X + 8 * S, vr.Y + 3 * S);
                y += 44 * S;
                // two tiles: the graphics card's memory, and you
                float tw = (w - 12 * S) / 2, th = 96 * S;
                var t1 = new RectangleF(x, y, tw, th); var t2 = new RectangleF(x + tw + 12 * S, y, tw, th);
                Theme.Fill(g, t1, 10 * S, Theme.Soft); Theme.Fill(g, t2, 10 * S, Theme.Soft);
                g.DrawString(L.T("GPU memory free"), Draw.fSmall, sub, new RectangleF(t1.X + 12 * S, t1.Y + 10 * S, tw - 24 * S, 18 * S), nowrap);
                if (!double.IsNaN(s.GpuUsed) && !double.IsNaN(s.GpuTotal) && s.GpuTotal > 0)
                {
                    g.DrawString(Gb(Math.Max(0, s.GpuTotal - s.GpuUsed)), Draw.fHead, ink, t1.X + 12 * S, t1.Y + 28 * S);
                    Bar(g, new RectangleF(t1.X + 12 * S, t1.Y + 62 * S, tw - 24 * S, 6 * S), s.GpuUsed / s.GpuTotal);
                    g.DrawString(string.Format(L.T("{0} of {1} used"), Gb(s.GpuUsed), Gb(s.GpuTotal)), Draw.fSmall, muted, new RectangleF(t1.X + 12 * S, t1.Y + 72 * S, tw - 24 * S, 18 * S), nowrap);
                }
                else g.DrawString(L.T("Not known on this PC"), Draw.fBody, muted, new RectangleF(t1.X + 12 * S, t1.Y + 34 * S, tw - 24 * S, 40 * S));
                g.DrawString(L.T("You"), Draw.fSmall, sub, t2.X + 12 * S, t2.Y + 10 * S);
                g.DrawString(s.Busy == "" ? L.T("Not busy") : s.Busy.StartsWith("playing", StringComparison.Ordinal) ? L.T("Playing") : L.T("In a call"), Draw.fHead, ink, new RectangleF(t2.X + 12 * S, t2.Y + 28 * S, tw - 24 * S, 32 * S), nowrap);
                float cy = t2.Y + 64 * S, half = (tw - 36 * S) / 2;
                AiMini(g, L.T("CPU"), s.Cpu, new RectangleF(t2.X + 12 * S, cy, half, 24 * S), muted);
                AiMini(g, L.T("Memory"), s.Mem, new RectangleF(t2.X + 24 * S + half, cy, half, 24 * S), muted);
                y += th + 22 * S;
                // the models Ollama holds
                g.DrawString(L.T("Loaded models"), Draw.fBodyB, ink, x, y); y += 26 * S;
                if (!Cfg.AiLook)
                {
                    g.DrawString(L.T("Look at Ollama is off."), Draw.fBody, muted, x, y);
                    var on = L.T("Turn on"); var ow = g.MeasureString(on, Draw.fBodyB).Width; var or = new RectangleF(x + w - ow, y, ow, 22 * S);
                    using (var bl = new SolidBrush(Theme.Blue)) g.DrawString(on, Draw.fBodyB, bl, or.X, or.Y);
                    Act(aiCanvas, or, delegate { Cfg.AiLook = true; Cfg.Save(); aiAt = DateTime.MinValue; aiCanvas.Invalidate(); }, on);
                    y += 30 * S;
                }
                else if (s.Models == "") { g.DrawString(L.T("No model loaded."), Draw.fBody, muted, x, y); y += 30 * S; }
                else
                    foreach (var mdl in s.Models.Split(' ').Where(z => z != "").Take(6))
                    {
                        int p = mdl.IndexOf('('); string name = (p > 0 ? mdl.Substring(0, p) : mdl).Replace('_', ' '), mem = p > 0 ? mdl.Substring(p + 1).Replace("MB_GPU)", "") : "";
                        using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, x, y - 4 * S, x + w, y - 4 * S);
                        Kit.Icon(g, "disk", new RectangleF(x, y + 2 * S, 16 * S, 16 * S), Theme.Sub);
                        g.DrawString(name, Draw.fBody, ink, new RectangleF(x + 24 * S, y, w - 120 * S, 20 * S), nowrap);
                        double mb; if (double.TryParse(mem, NumberStyles.Float, CultureInfo.InvariantCulture, out mb)) { var t = Gb(mb); var ts = g.MeasureString(t, Draw.fSmall); g.DrawString(t, Draw.fSmall, muted, x + w - ts.Width, y + 2 * S); }
                        y += 28 * S;
                    }
                y += 10 * S;
                // the AI apps' time today
                g.DrawString(L.T("Today"), Draw.fBodyB, ink, x, y); y += 26 * S;
                if (s.Today.Count == 0) { g.DrawString(L.T("No AI app ran today."), Draw.fBody, muted, x, y); y += 30 * S; }
                else
                {
                    double most = Math.Max(1, s.Today.Max(t => t.Item2)); float lw = 130 * S, vw = 70 * S;
                    foreach (var t in s.Today)
                    {
                        g.DrawString(t.Item1, Draw.fBody, ink, new RectangleF(x, y, lw, 20 * S), nowrap);
                        Bar(g, new RectangleF(x + lw, y + 7 * S, w - lw - vw, 6 * S), t.Item2 / most, false);
                        string h = t.Item2 < 1 ? Math.Round(t.Item2 * 60).ToString(CultureInfo.CurrentCulture) + " min" : t.Item2.ToString("0.#", CultureInfo.CurrentCulture) + " h";
                        var hs = g.MeasureString(h, Draw.fSmall); g.DrawString(h, Draw.fSmall, muted, x + w - hs.Width, y + 2 * S);
                        if (t.Item3) using (var gr = new SolidBrush(Theme.Lv(0))) g.FillEllipse(gr, x + lw - 12 * S, y + 7 * S, 6 * S, 6 * S);   /* running now */
                        y += 26 * S;
                    }
                }
                y += 10 * S;
                // what found it, and when it got in the way of a call or a game
                foreach (var cl in s.Clashes)
                {
                    int bar = cl.IndexOf('|'); string c = cl.Substring(bar + 1);
                    Kit.Icon(g, cl.StartsWith("game", StringComparison.Ordinal) ? "game" : "phone", new RectangleF(x, y + 1 * S, 16 * S, 16 * S), Theme.LvText(1));
                    using (var wb = new SolidBrush(Theme.LvText(1))) g.DrawString(c, Draw.fBody, wb, new RectangleF(x + 24 * S, y, w - 24 * S, 20 * S), nowrap);
                    y += 26 * S;
                }
                if (s.Clashes.Count > 0) y += 8 * S;
                g.DrawString(L.T("Found on this PC") + ": " + string.Join(" · ", AiApps.Found), Draw.fSmall, muted, new RectangleF(x, y, w, 18 * S), nowrap); y += 24 * S;
                Kit.Icon(g, "shell", new RectangleF(x, y + 1 * S, 14 * S, 14 * S), Theme.Muted);
                g.DrawString(L.T("Agents: ask readiness before a big job."), Draw.fSmall, muted, new RectangleF(x + 20 * S, y, w - 20 * S, 18 * S), nowrap); y += 30 * S;
            }
            Need(aiCanvas, y + 20 * S);
        }
        static string Gb(double mb) { return (mb / 1024).ToString(mb >= 10240 ? "0" : "0.#", CultureInfo.CurrentCulture) + " GB"; }
        static void Bar(Graphics g, RectangleF r, double f, bool warn = true)   /* warn: a share of something full (memory) turns amber at 90%; a length (hours) never does */
        {
            Theme.Fill(g, r, r.Height / 2, Theme.Track);
            if (double.IsNaN(f) || f <= 0) return; f = Math.Min(1, f);
            Theme.Fill(g, new RectangleF(r.X, r.Y, Math.Max(r.Height, r.Width * (float)f), r.Height), r.Height / 2, warn && f >= 0.9 ? Theme.Lv(1) : Theme.Blue);
        }
        static void AiMini(Graphics g, string label, double pct, RectangleF r, Brush muted)
        {
            var v = double.IsNaN(pct) ? "-" : Math.Round(pct).ToString(CultureInfo.CurrentCulture) + "%";
            g.DrawString(label + " " + v, Draw.fSmall, muted, r.X, r.Y);
            Bar(g, new RectangleF(r.X, r.Y + 18 * S, r.Width, 4 * S), pct / 100);
        }
    }
}
