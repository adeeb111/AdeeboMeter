using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // Gaming's panel on top: your ping, jitter / lost / link / background, and one verdict - ready to queue, or what to
    // fix first. Redrawn on its own each second (only the panel).
    sealed partial class FullView
    {
        string hudKey = "";
        void GamerHudTick()
        {
            if (tab != "gamer" || gamerCanvas == null) return;
            var s = snap; string bg = HudBackground();
            string k = Ms(s.Ping) + "|" + Ms(s.Jitter) + "|" + (double.IsNaN(SumLoss(s)) ? "-" : SumLoss(s).ToString("0.#", CultureInfo.InvariantCulture)) /* R2-154: the tenth the panel shows */ + "|" + bg + "|" + s.Level + NumRx.Replace(s.Headline ?? "", "#") + "|" + (s.NetHist.Length > 0 ? s.NetHist[s.NetHist.Length - 1].ToString(CultureInfo.InvariantCulture) : "");
            if (k != hudKey) { hudKey = k; if (!RedrawSpots(gamerCanvas, "gm.hud")) gamerCanvas.Invalidate(); }
        }
        static DateTime hudBgAt; static volatile string hudBg = ""; static int hudBgBusy;
        // R2-047: the process list is read on a pool thread every 10 s - the paint and the tick only read the last answer
        // R2-048: a process that won't give its name (protected, elevated) is skipped, never the whole list
        static string HudBackground()
        {
            if ((DateTime.UtcNow - hudBgAt).TotalSeconds < 10 || System.Threading.Interlocked.CompareExchange(ref hudBgBusy, 1, 0) != 0) return hudBg;
            hudBgAt = DateTime.UtcNow;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var snap = ProcSnap.Recent(15); var names = snap == null ? new System.Collections.Generic.List<string>() : snap.Select(p => p.Name).ToList();
                    var hit = GamerTools.Updaters.FirstOrDefault(u => names.Any(n => string.Equals(n, u[0], StringComparison.OrdinalIgnoreCase)));
                    hudBg = hit != null ? hit[1] : "";
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; hudBg = ""; }
                finally { System.Threading.Interlocked.Exchange(ref hudBgBusy, 0); }
            });
            return hudBg;
        }
        // busy against what the line carries, once a speed test said so: 25 Mb/s is nothing on a gigabit line and all of a slow one
        static bool LineBusy(Snap s) { var t = SpeedTest.Last; return LineFull(s.Down, t == null ? double.NaN : t.Down, 20) || LineFull(s.Up, t == null ? double.NaN : t.Up, 5); }
        internal static bool LineFull(double now, double can, double untested) { return !double.IsNaN(now) && now > (!double.IsNaN(can) && can > 0 ? can / 2 : untested); }
        static bool WinUpdating(string bg) { return bg == GamerTools.Updaters[0][1]; }   /* its installer runs - the update service alone is there for hours, idle */
        // 24 Nov (Adeeb, v8: "the black screen doesn't go well with the flow"): the panel is a card like every other one, laid
        // out as the approved mockup - your ping big on the left with the verdict under it, then jitter, lost, link and
        // background in columns. No gauge, no neon, no line chart: the numbers and one coloured word say it.
        float PaintGamerHud(System.Drawing.Graphics g, float x, float y, float w)
        {
            var s = snap; float h = 112 * S; var r = new RectangleF(x, y, w, h);
            Kit.Box(g, r, 14 * S);
            double ping = s.Ping, loss = SumLoss(s), pj = double.IsNaN(ping) ? ping : SumPing(s);   /* the steady readings judge; the last one only shows */
            bool none = M.NetPing.Values(6).Length == 0;   /* review 1.1.6 U1 #2: nothing measured yet (or the internet check is off) is grey, never "no connection" */
            int plv = none ? 3 : double.IsNaN(ping) ? 2 : GameLv(pj, double.NaN, 0);   /* the same limits as the Summary */
            string kind; int sig; lock (M.L) { kind = M.AdapterKind; sig = M.WifiSignal; }
            string bg = HudBackground(); bool busy = LineBusy(s), win = WinUpdating(bg); if (!busy && !win) bg = "";   /* 26 Dec: "wait" stood beside the Summary's "ready" because a sync program was open, doing nothing */
            // the verdict
            string verdict = none ? (Cfg.NetSec == 0 ? "NOT CHECKED - the internet check is off in Settings" : "CHECKING YOUR CONNECTION...") : double.IsNaN(ping) ? "NO CONNECTION - check Home first" : bg != "" ? "WAIT - " + bg : busy ? "WAIT - SOMETHING IS USING YOUR LINE" : pj >= 80 || loss > 2 ? "EXPECT LAG - " + (loss > 2 ? "PACKETS ARE BEING LOST" : "THE LINE IS SLOW RIGHT NOW") : "READY TO QUEUE · GG";
            int vlv = none ? 3 : verdict.StartsWith("READY", StringComparison.Ordinal) ? 0 : verdict.StartsWith("NO", StringComparison.Ordinal) ? 2 : 1;
            // shown in the app's language: each part translated on its own ("WAIT - " + a program's name stays a program's name)
            // sentence case like the rest of the app (review 24 Nov); the program's own name keeps its spelling
            string shown = verdict.StartsWith("WAIT - ", StringComparison.Ordinal) && verdict != "WAIT - SOMETHING IS USING YOUR LINE" ? Kit.Sent("WAIT - ") + verdict.Substring(7)
                : verdict.StartsWith("EXPECT LAG - ", StringComparison.Ordinal) ? Kit.Sent(L.T("EXPECT LAG - ") + L.T(verdict.Substring(13))) : Kit.Sent(verdict);
            { int ilv; string issue = LiveIssue(out ilv); if (issue != "" && vlv == 0) { shown = issue; vlv = ilv; } }
            // hunt 19 T15-3: "ready" agrees with its own readings - an amber ping, jitter, loss or a weak Wi-Fi makes it "ready, with care",
            // and jitter or loss not measured yet keeps it from a green ready
            if (vlv == 0)
            {
                int jl = double.IsNaN(s.Jitter) ? 3 : s.Jitter >= 50 ? 2 : s.Jitter >= 20 ? 1 : 0, ll = double.IsNaN(loss) ? 3 : loss > 0 ? 1 : 0, wl = kind == "Wi-Fi" ? (sig < 0 ? 3 : sig < 40 ? 1 : 0) : 0;
                string why = plv == 1 ? L.T("ping") : jl >= 1 && jl < 3 ? L.T("jitter") : ll == 1 ? L.T("lost packets") : wl == 1 ? L.T("weak Wi-Fi") : "";
                if (why != "") { shown = Kit.Sent(L.T("READY, WITH CARE - ")) + why; vlv = jl == 2 ? 2 : 1; }
                else if (jl == 3 || ll == 3) { shown = Kit.Sent(L.T("READY? JITTER AND LOSS AREN'T MEASURED YET")); vlv = 3; }
            }   /* 2 Dec UX fix: the ping can be fine while DNS or the PC is not - the headline's problem wins over "ready" */
            float px = x + 22 * S;
            using (var sub = new SolidBrush(Theme.Sub)) using (var ink = new SolidBrush(plv == 0 ? Theme.Ink : Theme.LvText(plv)))
            {
                Draw.Str(g, L.T("Your ping right now"), Draw.fSmall, sub, px, y + 16 * S);
                string pv = double.IsNaN(ping) ? "--" : Ms(ping); var ps = g.MeasureString(pv, Draw.fHero);
                Draw.Str(g, pv, Draw.fHero, ink, px - 2 * S, y + 32 * S);
                Draw.Str(g, L.T("ms"), Draw.fBody, sub, px + ps.Width - 4 * S, y + 32 * S + ps.Height - g.MeasureString("ms", Draw.fBody).Height - 6 * S);
            }
            float leftW = 230 * S;
            Draw.LvDot(g, vlv, px, y + h - 26 * S, 8 * S, 8 * S);
            using (var vb = new SolidBrush(Theme.LvText(vlv))) using (var ef = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                Draw.Str(g, shown, Draw.fBodyB, vb, new RectangleF(px + 14 * S, y + h - 31 * S, leftW - 14 * S, 20 * S), ef);
            // the four readings in columns, each a label over its value; a value is coloured only when it isn't fine
            var stats = new[] {
                Tuple.Create("Jitter", double.IsNaN(s.Jitter) ? "-" : Ms(s.Jitter) + " ms", double.IsNaN(s.Jitter) ? 3 : s.Jitter >= 50 ? 2 : s.Jitter >= 20 ? 1 : 0),
                Tuple.Create("Lost", double.IsNaN(loss) ? "-" : loss.ToString("0.#", CultureInfo.InvariantCulture) + "%", double.IsNaN(loss) ? 3 : loss > 2 ? 2 : loss > 0 ? 1 : 0),
                Tuple.Create(kind == "Wi-Fi" ? "Wi-Fi" : "Link", kind == "Wi-Fi" ? (sig >= 0 ? sig + "%" : L.T("signal hidden")) : LinkWord(kind) == "" ? "-" : LinkWord(kind), string.IsNullOrEmpty(kind) ? 3 : kind == "Wi-Fi" && sig >= 0 && sig < 40 ? 1 : 0),
                Tuple.Create("Background", win ? L.T("updating") : busy ? L.T("busy line") : L.T("quiet"), bg != "" || busy ? 1 : 0) };
            float sx = x + leftW + 24 * S, sw = (x + w - 22 * S - sx) / stats.Length;
            if (sw > 70 * S)
                using (var sub = new SolidBrush(Theme.Sub)) using (var nw = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    for (int i = 0; i < stats.Length; i++)
                    {
                        float cx = sx + i * sw;
                        Draw.Str(g, L.T(stats[i].Item1), Draw.fSmall, sub, new RectangleF(cx, y + 30 * S, sw - 10 * S, 20 * S), nw);
                        using (var vb = new SolidBrush(stats[i].Item3 == 1 || stats[i].Item3 == 2 ? Theme.LvText(stats[i].Item3) : Theme.Ink)) Draw.Str(g, stats[i].Item2, Draw.fTitle, vb, new RectangleF(cx, y + 50 * S, sw - 10 * S, 28 * S), nw);
                    }
            LiveSpot(gamerCanvas, "gm.hud", r, gamerCanvas.BackColor, gg => PaintGamerHud(gg, x, y, w));   /* draws itself on the tick (perf hunt M1), not the whole page */
            return y + h + 16 * S;
        }
    }
}
