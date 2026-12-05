// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet › Check a destination, under the result (5 Dec 2026, Adeeb's go):
//   On the map - where you, the hops and the destination are registered, on the shared world map (WorldMap). The countries come
//                from the registries' lists read on this PC (asked for right here, like My Internet); nothing is looked up online.
//   Watch it   - 1, 5 or 15 minutes of one look a second at the destination: ping when it answers ping, otherwise a TCP connect to
//                its port. Only while you're in the section; a new check or leaving the section stops it. Nothing is saved.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        Bitmap destMapBmp; string destMapKey = "";
        // the watch: one at a time, a session number so a late sample from an old watch is dropped
        readonly object dwK = new object(); List<double> dwVals = new List<double>(); string dwTarget = ""; int dwSecs, dwGen; bool dwTcp; volatile bool dwRunning;
        RectangleF dwRect;

        // ---------- On the map
        float PaintDestMap(Graphics g, DestResult d, float x, float y, float w)
        {
            IPAddress ip; if (d.Ip == "" || !IPAddress.TryParse(d.Ip, out ip) || !Online.Shareable(d.Ip)) return y;   /* a private destination has no country */
            if (!Cfg.WorldCc)
            {
                var card0 = new RectangleF(x, y, w, 64 * S); Kit.Box(g, card0, 12 * S);
                Kit.Icon(g, "world", new RectangleF(x + 14 * S, y + 14 * S, 18 * S, 18 * S), Theme.BlueText);
                using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(L.T("See the way there on the map"), Draw.fBodyB, ib, x + 40 * S, y + 12 * S);
                using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T("Uses the registries' country lists, read on this PC"), Draw.fSmall, mb, x + 40 * S, y + 34 * S);
                var yes = MkPill(g, L.T("Yes, show countries"), x + w - 14 * S - g.MeasureString(L.T("Yes, show countries"), Draw.fBody).Width - 28 * S, y + 16 * S, true);
                Act(destCanvas, yes, delegate { Cfg.WorldCc = true; Cfg.Save(); RirCountry.Refresh(); destCanvas.Invalidate(); }, L.T("Yes, show countries"));
                return card0.Bottom + 14 * S;
            }
            // you, then each country the answering hops are registered in (in order, repeats folded), then the destination
            var seq = new List<string>(); string me = WorldOutages.MyCountry(M) ?? "";
            if (me != "") seq.Add(me.ToUpperInvariant());
            foreach (var c in (d.HopCcs ?? new List<string>()).Concat(new[] { d.Cc ?? "" })) { if (c == "") continue; var u = c.ToUpperInvariant(); if (seq.Count == 0 || seq[seq.Count - 1] != u) seq.Add(u); }
            float mapW = Math.Min(w - 28 * S, 560 * S), mapH = WorldMap.HeightFor(mapW);
            var card = new RectangleF(x, y, w, mapH + 52 * S); Kit.Box(g, card, 12 * S);
            using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(L.T("On the map"), Draw.fBodyB, ib, x + 14 * S, y + 12 * S);
            var mr = new RectangleF(x + 14 * S, y + 38 * S, mapW, mapH);
            string key = (int)mr.Width + "x" + (int)mr.Height + (Theme.Dark ? "d" : "l") + Theme.Blue.ToArgb() + string.Join(",", seq);
            if (destMapBmp == null || destMapKey != key)
            {
                if (destMapBmp != null) destMapBmp.Dispose();
                destMapBmp = new Bitmap(Math.Max(1, (int)mr.Width), Math.Max(1, (int)mr.Height)); destMapKey = key;
                var on = new HashSet<string>(seq, StringComparer.OrdinalIgnoreCase);
                WorldMap.Paint(destMapBmp, c => on.Contains(c.Cc) ? Kit.Mix(Theme.Track, Theme.Blue, 0.35f) : Theme.Track);
            }
            g.DrawImageUnscaled(destMapBmp, (int)mr.X, (int)mr.Y);
            var pts = seq.Select(c => WorldMap.Find(c)).Where(c => c != null).Select(c => WorldMap.Proj(c.Lon, c.Lat, mr)).ToList();
            using (var pen = new Pen(Theme.Blue, 2 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                for (int i = 1; i < pts.Count; i++)
                {
                    PointF a = pts[i - 1], b = pts[i]; var mid = new PointF((a.X + b.X) / 2, Math.Min(a.Y, b.Y) - Math.Abs(b.X - a.X) * 0.18f - 4 * S);
                    g.DrawBezier(pen, a, mid, mid, b);
                }
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i]; bool ends = i == 0 || i == pts.Count - 1;
                if (i == 0 && me != "") { using (var wb = new SolidBrush(Theme.Card)) g.FillEllipse(wb, p.X - 5 * S, p.Y - 5 * S, 10 * S, 10 * S); using (var bp = new Pen(Theme.Blue, 2 * S)) g.DrawEllipse(bp, p.X - 5 * S, p.Y - 5 * S, 10 * S, 10 * S); }
                else using (var db = new SolidBrush(Theme.Blue)) g.FillEllipse(db, p.X - (ends ? 4.5f : 3) * S, p.Y - (ends ? 4.5f : 3) * S, (ends ? 9 : 6) * S, (ends ? 9 : 6) * S);
            }
            // beside the map (or under it): the countries in order, then what "country" means
            float tx = mapW + 30 * S < w - 160 * S ? mr.Right + 16 * S : x + 14 * S, ty = tx > mr.Right ? mr.Y : mr.Bottom + 8 * S, tw = x + w - 14 * S - tx;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted))
            {
                if (seq.Count == 0 || (d.Cc ?? "") == "")
                    g.DrawString(RirCountry.Busy || !RirCountry.Fresh() ? L.T("Getting the country lists (once a month)...") + " " + L.T("Check again when they're here.") : L.T("No country in the registry lists for this address"), Draw.fSmall, mut, new RectangleF(tx, ty, tw, 40 * S));
                else
                {
                    for (int i = 0; i < seq.Count; i++)
                    {
                        string role = i == 0 && me != "" ? L.T("you") : i == seq.Count - 1 ? L.T("destination") : L.T("on the way");
                        g.DrawString(CountryName(seq[i]), Draw.fSmall, ink, tx, ty); var cs = g.MeasureString(CountryName(seq[i]), Draw.fSmall);
                        g.DrawString(role, Draw.fSmall, mut, tx + cs.Width + 6 * S, ty); ty += 20 * S;
                    }
                    ty += 4 * S;
                    g.DrawString(L.T("Country = where the address is registered, not where the server stands."), Draw.fSmall, mut, new RectangleF(tx, ty, tw, 40 * S));
                    if (d.HopCcs == null || d.HopCcs.Count == 0) g.DrawString(L.T("The hops weren't traced, so only the two ends are shown."), Draw.fSmall, mut, new RectangleF(tx, ty + 38 * S, tw, 40 * S));
                }
            }
            card.Height = Math.Max(card.Height, ty - y + 50 * S);
            return y + card.Height + 14 * S;
        }

        // ---------- Watch it
        float PaintDestWatch(Graphics g, DestResult d, float x, float y, float w)
        {
            if (d.Ip == "") return y;
            List<double> vals; string tgt; int secs; bool tcp, run; lock (dwK) { vals = dwVals.ToList(); tgt = dwTarget; secs = dwSecs; tcp = dwTcp; run = dwRunning; }
            bool mine = tgt == d.Ip; if (!mine) { vals = new List<double>(); run = false; }
            var card = new RectangleF(x, y, w, (vals.Count > 1 ? 150 : 64) * S); Kit.Box(g, card, 12 * S); dwRect = card;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted))
            {
                g.DrawString(L.T("Watch it"), Draw.fBodyB, ink, x + 14 * S, y + 12 * S);
                string how = mine && vals.Count > 0 ? (tcp ? string.Format(L.T("TCP connect to port {0}, once a second"), d.Port > 0 ? d.Port : 443) : L.T("one ping a second")) : L.T("One look a second, for as long as you pick");
                if (run) how += " · " + string.Format(L.T("{0} left"), TimeSpan.FromSeconds(Math.Max(0, secs - vals.Count)).ToString(@"m\:ss", CultureInfo.InvariantCulture));
                g.DrawString(how, Draw.fSmall, mut, x + 14 * S, y + 36 * S);
                // the lengths, and Stop while it runs
                float bx = x + w - 14 * S;
                var opts = run ? new[] { 0 } : new[] { 900, 300, 60 };
                foreach (var o in opts)
                {
                    string t = o == 0 ? L.T("Stop") : o == 60 ? L.T("1 min") : o == 300 ? L.T("5 min") : L.T("15 min");
                    float pw = g.MeasureString(t, Draw.fBody).Width + 28 * S; var r = MkPill(g, t, bx - pw, y + 14 * S, false); int oo = o;
                    Act(destCanvas, r, delegate { if (oo == 0) StopDestWatch(); else StartDestWatch(d, oo); destCanvas.Invalidate(); }, t);
                    bx = r.X - 8 * S;
                }
                if (vals.Count > 1)
                {
                    var ok = vals.Where(v => !double.IsNaN(v)).ToList(); int lost = vals.Count - ok.Count;
                    var cr = new RectangleF(x + 14 * S, y + 62 * S, w - 28 * S, 56 * S);
                    double prev = ok.Count > 0 ? ok[0] : 0; var line = new double[vals.Count];
                    for (int i = 0; i < vals.Count; i++) { if (!double.IsNaN(vals[i])) prev = vals[i]; line[i] = prev; }   /* a lost one holds the line (a dip to 0 would read as fast) - the red tick says lost */
                    Theme.Spark(g, line, cr, Theme.Blue, 0, true);
                    using (var red = new SolidBrush(Theme.Red)) for (int i = 0; i < vals.Count; i++) if (double.IsNaN(vals[i])) g.FillRectangle(red, cr.X + (float)i / (vals.Count - 1) * cr.Width - 1, cr.Bottom - 6 * S, 2 * S, 6 * S);
                    string st = ok.Count == 0 ? L.T("no answer yet") : string.Format(L.T("average {0} ms · worst {1} ms · {2} lost of {3}"), ok.Average().ToString("0", CultureInfo.CurrentCulture), ok.Max().ToString("0", CultureInfo.CurrentCulture), lost, vals.Count);
                    using (var sb = new SolidBrush(lost > 0 ? Theme.LvText(1) : Theme.Sub)) g.DrawString(st, Draw.fSmall, sb, x + 14 * S, cr.Bottom + 8 * S);
                }
            }
            return card.Bottom + 14 * S;
        }

        void StartDestWatch(DestResult d, int secs)
        {
            IPAddress ip; if (!IPAddress.TryParse(d.Ip, out ip)) return;
            bool tcp = d.Lv[2] != 0 && d.Lv[2] != 1;   /* ping didn't answer in the check: watch with a TCP connect instead */
            int port = d.Port > 0 ? d.Port : 443, g0;
            lock (dwK) { g0 = ++dwGen; dwVals = new List<double>(); dwTarget = d.Ip; dwSecs = secs; dwTcp = tcp; dwRunning = true; }
            new Thread(() =>
            {
                try
                {
                    for (int i = 0; i < secs; i++)
                    {
                        var t0 = Clock.Mono; double ms = tcp ? BreakCheck.TcpMs(ip, port) : Monitor.PingMs(ip.ToString());
                        lock (dwK) { if (g0 != dwGen) return; dwVals.Add(ms); }
                        try { BeginInvoke((Action)(() => { if (tab == "dest" && destCanvas != null) destCanvas.Invalidate(Rectangle.Round(new RectangleF(dwRect.X + destCanvas.AutoScrollPosition.X, dwRect.Y + destCanvas.AutoScrollPosition.Y, dwRect.Width, dwRect.Height + 2))); })); } catch (InvalidOperationException) { return; }
                        int wait = Math.Max(50, 1000 - (int)(Clock.Mono - t0).TotalMilliseconds);
                        for (int z = 0; z < wait; z += 50) { Thread.Sleep(50); lock (dwK) if (g0 != dwGen) return; }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("watch it: " + e.Message); }
                finally { lock (dwK) if (g0 == dwGen) dwRunning = false; try { BeginInvoke((Action)(() => { if (destCanvas != null) destCanvas.Invalidate(); })); } catch (InvalidOperationException) { } }
            }) { IsBackground = true, Name = "watch it", Priority = ThreadPriority.BelowNormal }.Start();
        }
        void StopDestWatch() { lock (dwK) { dwGen++; dwRunning = false; } }

    }
}
