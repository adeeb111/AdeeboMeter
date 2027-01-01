// Pin this moment (1.1.7 idea from PR #29's snapshots, done inside the existing History): pin a minute you want to
// remember - "before the router swap", "the evening it was bad" - and later compare that pinned minute with now.
// The minute's numbers already live in history, so a pin is only a time; nothing else is stored.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        const int TmPinMax = 64;
        static List<DateTime> tmPins;
        static string TmPinFile { get { return Path.Combine(Program.DataDir, "time-pins.txt"); } }
        static DateTime tmPinsRetry = DateTime.MinValue;
        static List<DateTime> TmPins()
        {
            if (tmPins != null) return tmPins;
            if (Clock.Mono < tmPinsRetry) return new List<DateTime>();
            /* 19 Dec (T56-3): a big file is read to its newest pins (not skipped); a read that fails is tried again in a minute, not cached as "no pins" */
            var got = new HashSet<DateTime>(); int bad = 0;
            try
            {
                if (File.Exists(TmPinFile))
                    foreach (var l in File.ReadLines(TmPinFile).Take(200000))
                    {
                        DateTime t; if (DateTime.TryParseExact(l.Trim(), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) got.Add(t); else if (l.Trim() != "") bad++;
                    }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tmPins: " + e.Message + " - tried again in a minute"); tmPinsRetry = Clock.Mono.AddMinutes(1); return new List<DateTime>(); }
            if (bad > 0 || got.Count > TmPinMax) Program.Log("tmPins: " + got.Count + " kept (newest " + TmPinMax + " shown), " + bad + " lines not understood");
            tmPins = got.OrderBy(t => t).Skip(Math.Max(0, got.Count - TmPinMax)).ToList();
            return tmPins;
        }
        static void SaveTmPins()
        {
            if (tmPins == null) { Program.Log("tmPins: not saved - the kept pins couldn't be read, so writing would erase them"); return; }
            try { SafeFile.WriteText(TmPinFile, string.Join("\r\n", TmPins().Select(t => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).ToArray())); }
            catch (Exception e) { Program.Log("tmPins: " + e.Message); }
        }
        static DateTime TmMinute(DateTime t) { return new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0); }

        // "now" for the comparison: the newest minute history wrote today, re-read at most once a minute
        // review (perf): read on a worker, never inside paint - the comparison shows once today's file is in
        sealed class TmNowDay { public History.Day D; public DateTime For; }
        static volatile TmNowDay tmNow; static DateTime tmNowAt = DateTime.MinValue; static int tmNowBusy;
        double[] TmPinNow(out string net, out DateTime at)
        {
            net = ""; at = DateTime.MinValue;
            if (((DateTime.UtcNow - tmNowAt).TotalSeconds > 60 || tmNow == null) && System.Threading.Interlocked.CompareExchange(ref tmNowBusy, 1, 0) == 0)
            {
                tmNowAt = DateTime.UtcNow;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try { var today = DateTime.Today; var day = History.Load(today); if (day != null) tmNow = new TmNowDay { D = day, For = today }; }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tmPins: " + e.Message); }
                    finally { tmNowBusy = 0; }
                    try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)delegate { if (replayCanvas != null && !replayCanvas.IsDisposed) replayCanvas.Invalidate(); }); }
                    catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; }
                });
            }
            var c = tmNow; if (c == null) return null;
            return TmDayRow(c.D, c.For, DateTime.Today, out net, out at);
        }

        internal static double[] TmDayRow(History.Day d, DateTime dayOf, DateTime today, out string net, out DateTime at)
        {
            net = ""; at = DateTime.MinValue;
            if (d == null || d.M.Count == 0 || dayOf.Date != today.Date) return null;   /* a day loaded for another date is not "now" */
            int i = d.M.Count - 1; net = i < d.Net.Count ? d.Net[i] : ""; at = dayOf.Date.AddSeconds(d.M[i][0]); return d.M[i];
        }

        // drawn under the plain-words box of History; returns the new y
        float PaintTmPins(Graphics g, float x, float y, float w, DateTime at, double[] row, string netName)
        {
            if (replayExample) return y;
            var ps = TmPins(); var m = TmMinute(at); bool pinned = ps.Contains(m);
            using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, Kit.Sent("PINNED MOMENTS"), Draw.fTiny, mb, x, y + 8 * S);
            float cx = x + 140 * S;
            // pin / unpin this minute
            string pt = pinned ? L.T("Unpin") + " " + m.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : L.T("Pin this minute");
            var pts = g.MeasureString(pt, Draw.fBodyB); var pr = new RectangleF(cx, y, pts.Width + 50 * S, 30 * S);
            Kit.Btn(g, pr, false); if (pinned) Theme.Fill(g, pr, Kit.RBtn * S, Theme.BlueSoft);
            Glyphs.Draw(g, "star", new RectangleF(cx + 10 * S, y + 5 * S, 20 * S, 20 * S), pinned ? Theme.Blue : Theme.Sub, 1.8f);
            using (var tb = new SolidBrush(Theme.Ink)) Draw.Str(g, pt, Draw.fBodyB, tb, cx + 36 * S, y + (30 * S - pts.Height) / 2);
            Act(replayCanvas, pr, delegate { var l = TmPins(); if (l.Contains(m)) l.Remove(m); else { l.Add(m); l.Sort(); while (l.Count > TmPinMax) l.RemoveAt(0); } SaveTmPins(); replayCanvas.Invalidate(); });
            cx += pr.Width + 10 * S;
            // the other tmPins: click to go there (newest first)
            /* 19 Dec (T100-4): pins that don't fit get a "+N older" chip - it goes to the newest one not shown, so every pin can be reached */
            var others = ps.Where(t => t != m).OrderByDescending(t => t).ToList(); int shownN = 0; float moreW = g.MeasureString("+00 " + L.T("older"), Draw.fSmall).Width + 18 * S;
            foreach (var p in others.Take(8))
            {
                string ct = p.Date == DateTime.Today ? p.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : p.ToString(AdeeboMeter.Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture);
                var cs = g.MeasureString(ct, Draw.fSmall); if (cx + cs.Width + 18 * S + (others.Count > shownN + 1 ? moreW : 0) > x + w) break;
                shownN++;
                var cr = new RectangleF(cx, y + 3 * S, cs.Width + 18 * S, 24 * S); Theme.Stroke(g, cr, 12 * S, Theme.Line, 1);
                using (var tb = new SolidBrush(Theme.Ink)) Draw.Str(g, ct, Draw.fSmall, tb, cx + 9 * S, y + 3 * S + (24 * S - cs.Height) / 2);
                var pp = p; Act(replayCanvas, cr, delegate { string keep = replayFrom, back = replayBack; replayDay = pp.Date; replayData = null; ReplayAt(pp.TimeOfDay.TotalSeconds / 86400.0); replayFrom = keep; replayBack = back; replayCanvas.Invalidate(); });
                cx += cr.Width + 6 * S;
            }
            if (others.Count > shownN)
            {
                string mt = "+" + (others.Count - shownN) + " " + L.T("older"); var ms2 = g.MeasureString(mt, Draw.fSmall); var mr = new RectangleF(cx, y + 3 * S, ms2.Width + 18 * S, 24 * S);
                Theme.Stroke(g, mr, 12 * S, Theme.Line, 1); using (var tb = new SolidBrush(Theme.Sub)) Draw.Str(g, mt, Draw.fSmall, tb, cx + 9 * S, y + 3 * S + (24 * S - ms2.Height) / 2);
                var nextP = others[shownN]; Act(replayCanvas, mr, delegate { string keep = replayFrom, back = replayBack; replayDay = nextP.Date; replayData = null; ReplayAt(nextP.TimeOfDay.TotalSeconds / 86400.0); replayFrom = keep; replayBack = back; replayCanvas.Invalidate(); });
            }
            y += 40 * S;
            if (!pinned) return y;

            // a pinned minute compared with now: only what history kept, changes marked
            string netNow; DateTime nowAt; var now = TmPinNow(out netNow, out nowAt);
            if (now == null || nowAt <= m) return y;
            Func<double[], int, double> V = (r, i) => r != null && i < r.Length ? r[i] : double.NaN;
            Func<double, string, string> F = (v, u) => double.IsNaN(v) ? "-" : v.ToString("0", CultureInfo.CurrentCulture) + u;
            var rows = new List<string[]> {
                new[] { "Router answered in", F(V(row, 5), " ms"), F(V(now, 5), " ms"), TmMark(V(row, 5), V(now, 5), 10, true, 25) },
                new[] { "Internet answered in", F(V(row, 6), " ms"), F(V(now, 6), " ms"), TmMark(V(row, 6), V(now, 6), 20, true, 100) },
                new[] { "Lost replies", F(V(row, 11), "%"), F(V(now, 11), "%"), TmMark(V(row, 11), V(now, 11), 1, true, 5) },
                new[] { "Wi-Fi signal", V(row, 7) >= 0 ? F(V(row, 7), "%") : "-", V(now, 7) >= 0 ? F(V(now, 7), "%") : "-", TmMark(V(row, 7), V(now, 7), 10, false, 50) },
                new[] { "Wi-Fi link rate", F(V(row, 12), " Mb/s"), F(V(now, 12), " Mb/s"), TmMark(V(row, 12), V(now, 12), 50, false, 0) },
                new[] { "Processor", F(V(row, 2), "%"), F(V(now, 2), "%"), TmMark(V(row, 2), V(now, 2), 20, true, 80) } };
            if (Cfg.Details) rows.Add(new[] { "Network", Draw.Trunc(netName ?? "", 22), Draw.Trunc(netNow, 22), (netName ?? "") != netNow && netName != "" && netNow != "" ? "c" : "" });
            using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, Kit.Sent("PINNED") + " " + m.ToString(AdeeboMeter.Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture) + "  ·  " + Kit.Sent("NOW") + " " + nowAt.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), Draw.fTiny, mb, x, y); y += 22 * S;
            Kit.Box(g, new RectangleF(x, y, w, rows.Count * 28 * S + 10 * S)); y += 5 * S;
            float c1 = x + 16 * S, c2 = x + Math.Min(260 * S, w * 0.4f), c3 = c2 + Math.Min(170 * S, w * 0.25f), c4 = c3 + Math.Min(170 * S, w * 0.25f);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub))
                foreach (var r in rows)
                {
                    Draw.Str(g, L.T(r[0]), Draw.fBody, sub, c1, y + 4 * S); Draw.Str(g, r[1], Draw.fBody, ink, c2, y + 4 * S);
                    Color nc = r[3] == "w" ? Theme.LvText(2) : r[3] == "b" ? Theme.LvText(0) : Theme.Ink;
                    using (var nb = new SolidBrush(nc)) Draw.Str(g, r[2], Draw.fBodyB, nb, c3, y + 4 * S);
                    if (r[3] != "") using (var nb = new SolidBrush(nc)) Draw.Str(g, L.T(r[3] == "w" ? "worse now" : r[3] == "b" ? "better now" : "changed"), Draw.fSmall, nb, c4, y + 6 * S);
                    y += 28 * S;
                }
            return y + 14 * S;
        }
        // red only when the value now is itself past the limit the judge uses: 12 ms to 33 ms changed, it isn't worse in a way anyone feels. "c" = changed
        internal static string TmMark(double then, double now, double step, bool higherIsWorse, double limit) { string m = TmWorse(then, now, step, higherIsWorse); return m == "w" && !(higherIsWorse ? now > limit : now < limit) ? "c" : m; }
        // "w" worse now, "b" better now, "" about the same (a change smaller than the step doesn't count)
        internal static string TmWorse(double then, double now, double step, bool higherIsWorse)
        {
            if (double.IsNaN(then) || double.IsNaN(now) || then < 0 || now < 0 || Math.Abs(now - then) < step) return "";
            return (now > then) == higherIsWorse ? "w" : "b";
        }
    }
}
