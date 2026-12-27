// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Home's new look (25 Dec 2026, the approved mockup): the stops on the way out of this PC, drawn on the blue plate, and the
    // three live tiles under it - My Internet, My PC, My Security. Everything here shows what the app has already measured; nothing
    // is checked for it. Each part redraws alone, and only when its own numbers change.
    sealed partial class FullView
    {
        // the plate: the logo's blue (a colour theme's own accent), its words white or dark by contrast; Windows' colours in high contrast
        static Color OvPlate { get { return Theme.HighContrast ? Theme.Card : Theme.Blue; } }
        static Color OvInk { get { return Theme.HighContrast ? Theme.Ink : Theme.OnBlue; } }
        static Color OvSoftInk { get { return Theme.HighContrast ? Theme.Muted : Kit.Mix(OvPlate, OvInk, 0.86f); } }
        // the logo's three arc colours: the status rings on the plate, in every theme
        static Color OvLv(int lv) { return Theme.C(lv == 2 ? "#FF7A6B" : lv == 1 ? "#FCD34D" : "#5EF2B0"); }

        // ---------- the stops: { name, reading, what it means, level, hint key }, with the links between them
        readonly RectangleF[] ovLinks = new RectangleF[3];
        RectangleF[] PaintStops(Graphics g, string[][] stops, float x, float y, float w, float h)
        {
            int n = stops.Length; float slot = w / n, box = 54 * S; bool rtl = L.IsRtl; var rects = new RectangleF[n];
            Func<int, float> cx = i => x + (rtl ? n - 1 - i : i) * slot + slot / 2;
            for (int i = 0; i < n - 1; i++)
            {
                float a = Math.Min(cx(i), cx(i + 1)) + box / 2 + 9 * S, b = Math.Max(cx(i), cx(i + 1)) - box / 2 - 9 * S;
                var lr = new RectangleF(a, y + box / 2 - 8 * S, Math.Max(1, b - a), 16 * S); if (!spotOnly && i < ovLinks.Length) ovLinks[i] = lr;
                PaintLink(g, i, lr); int k = i; if (i < ovLinks.Length) LiveSpot(overviewCanvas, "ov.link" + i.ToString(CultureInfo.InvariantCulture), lr, OvPlate, gg => PaintLink(gg, k, ovLinks[k]));
            }
            using (var ink = new SolidBrush(OvInk)) using (var soft = new SolidBrush(OvSoftInk))
            using (var mid = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter })
            using (var two = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.LineLimit | (rtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisWord })
                for (int i = 0; i < n; i++)
                {
                    var t = stops[i]; int lv = int.Parse(t[3], CultureInfo.InvariantCulture); float c = cx(i);
                    var br = new RectangleF(c - box / 2, y, box, box); rects[i] = new RectangleF(c - slot / 2 + 3 * S, y, slot - 6 * S, h);
                    Theme.Fill(g, br, 17 * S, Kit.Mix(OvPlate, OvInk, 0.14f));
                    Theme.Stroke(g, RectangleF.Inflate(br, -1 * S, -1 * S), 16 * S, lv >= 0 && lv <= 2 ? OvLv(lv) : Kit.Mix(OvPlate, OvInk, 0.4f), 2.2f * S);
                    Glyphs.Draw(g, t[5], new RectangleF(c - 13 * S, y + box / 2 - 13 * S, 26 * S, 26 * S), OvInk);
                    float ly = y + box + 7 * S, lh = Draw.fBodyB.GetHeight(g);
                    Draw.Str(g, L.T(t[0]), Draw.fSmall, soft, new RectangleF(c - slot / 2, ly, slot, lh + 2), mid);
                    Draw.Str(g, t[1], Draw.fTitle, ink, new RectangleF(c - slot / 2, ly + 16 * S, slot, Draw.fTitle.GetHeight(g) + 2), mid);
                    if (t[2] != "") Draw.Str(g, t[2], Draw.fTiny, soft, new RectangleF(c - slot / 2 + 6 * S, ly + 38 * S, slot - 12 * S, Math.Max(16 * S, y + h - ly - 36 * S)), two);
                    if (t[4] != "") Hint(overviewCanvas, rects[i], t[4]);
                }
            return rects;
        }
        // one link: a dotted line, and the dot of a check on its way when it is on this link
        void PaintLink(Graphics g, int i, RectangleF r)
        {
            if (Kit.BadRect(r) || r.Width < 8 * S) return; float cy = r.Y + r.Height / 2;
            using (var b = new SolidBrush(Kit.Mix(OvPlate, OvInk, 0.45f))) for (float px = r.X + 2 * S; px < r.Right - 1 * S; px += 7 * S) g.FillEllipse(b, px - 1.3f * S, cy - 1.3f * S, 2.6f * S, 2.6f * S);
            float at = ovDot - i; if (ovDot < 0 || at < 0 || at > 1) return;
            float dx = r.X + 6 * S + (L.IsRtl ? 1 - at : at) * (r.Width - 12 * S);
            using (var b = new SolidBrush(OvInk)) g.FillEllipse(b, dx - 5.5f * S, cy - 5.5f * S, 11 * S, 11 * S);
        }
        // the moving dot is a real check: when the internet has just answered a new ping, one dot runs along the way once. No loop -
        // between checks nothing moves and nothing is redrawn. Off with Windows' animations off, in Penny mode and while a game is played
        float ovDot = -1; DateTime ovDotAt; Timer ovDotTimer; string ovPings = "";
        void OvDotTick()
        {
            var v = M.NetPing.Values(6); string k = string.Join(",", v.Select(z => z.ToString("0.00", CultureInfo.InvariantCulture)));
            if (k == ovPings) return; bool first = ovPings == ""; ovPings = k;
            if (first || v.Length == 0 || double.IsNaN(v[v.Length - 1]) || Cfg.NetSec == 0 || !Motion.On || GamePing.Me.Playing != null || (DateTime.UtcNow - ovDotAt).TotalSeconds < 5 || !Visible || WindowState == FormWindowState.Minimized) return;
            ovDotAt = DateTime.UtcNow;
            if (ovDotTimer == null) { ovDotTimer = new Timer { Interval = 33 }; ovDotTimer.Tick += delegate { OvDotMove(); }; Disposed += delegate { ovDotTimer.Dispose(); }; }
            ovDotTimer.Start();
        }
        void OvDotMove()
        {
            float was = ovDot, now = (float)((DateTime.UtcNow - ovDotAt).TotalMilliseconds / 1500 * ovLinks.Length);
            bool end = now >= ovLinks.Length || tab != "overview" || !Visible; ovDot = end ? -1 : now; if (end) ovDotTimer.Stop();
            if (tab != "overview") return;
            foreach (var i in new[] { (int)Math.Floor(was), (int)Math.Floor(ovDot) }.Distinct()) if (i >= 0 && i < ovLinks.Length) RedrawSpots(overviewCanvas, "ov.link" + i.ToString(CultureInfo.InvariantCulture));
        }

        // ---------- the three tiles
        string htNet = "", htPc = "", htSec = ""; bool htDay;
        void HomeTilesTick()
        {
            var s = snap; string kn = Rate(s.Down) + "|" + Rate(s.Up) + "|" + (s.DownHist.Length > 0 ? s.DownHist.Sum().ToString("0.0", CultureInfo.InvariantCulture) : ""), kp = Draw.Fmt(s.Cpu, "0", "|") + Draw.Fmt(s.Mem, "0", "|") + Draw.Fmt(s.Disk, "0", "|") + (s.Path.Length > 0 ? s.Path[0] : 3);
            if (kn != htNet) { htNet = kn; RedrawSpots(overviewCanvas, "ov.tnet"); }
            if (kp != htPc) { htPc = kp; RedrawSpots(overviewCanvas, "ov.tpc"); }
            /* the changes My Security counts: the kept day once, read again when something new changed (5 minutes apart at most) */
            if (!htDay) { if (ToolMemory.Ready) { htDay = true; KeptShow("secview"); } } else if (SecWatch.Ver != msVer && Clock.Since(msRead).TotalSeconds >= 300) MsReadSoon(false);
            string ks = string.Join("|", ToolMemory.Version, secVisAt.Ticks, msAt.Ticks, SecWatch.Ver, Cfg.SecStrict); if (ks != htSec) { htSec = ks; if (SecVisualNow == null) MsLocks();   /* the checkup's kept answers, read once per new answer - never a check */ RedrawSpots(overviewCanvas, "ov.tsec"); }
            HomeSumsTick(); OvDotTick();
        }
        static string Rate(double v) { return double.IsNaN(v) ? "-" : v.ToString(v < 10 ? "0.0" : "0", CultureInfo.CurrentCulture); }
        float PaintHomeTiles(Graphics g, float x, float y, float w)
        {
            float gap = 14 * S, h = 176 * S; bool one = w > 700 * S; float unit = (w - (one ? 2 : 1) * gap) / (one ? 3.5f : 2f);
            var rn = new RectangleF(x, y, one ? unit * 1.5f : w, h); float y2 = one ? y : y + h + gap;
            var rp = new RectangleF(one ? rn.Right + gap : x, y2, unit, h); var rs = new RectangleF(rp.Right + gap, y2, unit, h);
            if (L.IsRtl) { Func<RectangleF, RectangleF> mir = q => new RectangleF(2 * x + w - q.X - q.Width, q.Y, q.Width, q.Height); rn = mir(rn); rp = mir(rp); rs = mir(rs); }
            HomeTile(g, "ov.tnet", rn, TileNet, "check"); HomeTile(g, "ov.tpc", rp, TilePc, "pc"); HomeTile(g, "ov.tsec", rs, TileSec, "sec");
            return Math.Max(rn.Bottom, rs.Bottom) + 22 * S;
        }
        void HomeTile(Graphics g, string id, RectangleF r, Action<Graphics, RectangleF> paint, string nav)
        {
            if (!Kit.Off(g, r)) paint(g, r);
            LiveSpot(overviewCanvas, id, RectangleF.Inflate(r, 3 * S, 4 * S), overviewCanvas.BackColor, gg => paint(gg, r)); ActNamed(overviewCanvas, r, delegate { OpenNav(nav); }, L.T(NavName(nav)));
        }
        // the tile's own head: its icon and its name. Returns the y under it
        float TileHead(Graphics g, RectangleF r, string icon, string name)
        {
            Kit.Box(g, r); bool rtl = L.IsRtl; float px = 18 * S;
            Kit.Icon(g, icon, new RectangleF(rtl ? r.Right - px - 18 * S : r.X + px, r.Y + 15 * S, 18 * S, 18 * S), Theme.BlueLine);
            using (var b = new SolidBrush(Theme.Sub)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter })
                Draw.Str(g, L.T(name), Draw.fHead, b, new RectangleF(rtl ? r.X + px : r.X + px + 26 * S, r.Y + 24 * S - Draw.fHead.GetHeight(g) / 2, r.Width - 2 * px - 26 * S, Draw.fHead.GetHeight(g) + 2), nf);
            return r.Y + 42 * S;
        }
        void TileNet(Graphics g, RectangleF r)
        {
            var s = snap; float y = TileHead(g, r, "world", "My Internet"), px = r.X + 18 * S;
            // the last readings of what this PC uses: download over upload, on one scale, to the tile's own rounded foot
            var gr = new RectangleF(r.X, y + 42 * S, r.Width, r.Bottom - y - 42 * S); var st = g.Save();
            using (var p = Theme.Round(r, Kit.RLg * S)) g.SetClip(p, CombineMode.Intersect);
            double cap = 1; foreach (var v in s.DownHist.Concat(s.UpHist)) if (!double.IsNaN(v) && v > cap) cap = v; cap *= 1.12;
            Theme.Spark(g, s.DownHist, gr, Theme.BlueLine, cap, true); Theme.Spark(g, s.UpHist, gr, Theme.Muted, cap, false); g.Restore(st);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub))
                foreach (var it in new[] { new[] { "\u2193", Rate(s.Down) }, new[] { "\u2191", Rate(s.Up) } })
                {
                    var b = it[0] == "\u2193" ? ink : sub; var f = Draw.fCardNum; float nw = g.MeasureString(it[1], f).Width, dy = y + Kit.Drop(f, Draw.fBody);
                    TileArrow(g, new PointF(px + 6 * S, y + f.GetHeight(g) * 0.56f), it[0] == "\u2193", it[0] == "\u2193" ? Theme.BlueLine : Theme.Muted);
                    Draw.Str(g, it[1], f, b, px + 14 * S, y); Draw.Str(g, "Mb/s", Draw.fBody, sub, px + 12 * S + nw, dy); px += nw + 14 * S + g.MeasureString("Mb/s", Draw.fBody).Width + 16 * S;
                }
        }
        static void TileArrow(Graphics g, PointF c, bool down, Color col)
        {
            float k = down ? 1 : -1, a = 6 * S; using (var p = new Pen(col, 2 * S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { g.DrawLine(p, c.X, c.Y - a * k, c.X, c.Y + a * k); g.DrawLines(p, new[] { new PointF(c.X - 4 * S, c.Y + (a - 4 * S) * k), new PointF(c.X, c.Y + a * k), new PointF(c.X + 4 * S, c.Y + (a - 4 * S) * k) }); }
        }
        void TilePc(Graphics g, RectangleF r)
        {
            var s = snap; float y = TileHead(g, r, "cpu", "My PC") + 4 * S, px = r.X + 18 * S, pw = r.Width - 36 * S; bool rtl = L.IsRtl;
            // a colour is the judge's: the reading it named is amber or red, the others stay green - never a second opinion here
            int lv = s.Path.Length > 0 ? s.Path[0] : 3; var pf = s.Sit == null ? null : s.Sit.Worst(Situation.Part.Pc); bool mem, held, disk; PcReading(lv, pf, s, out mem, out held, out disk); bool bad = lv == 1 || lv == 2, room = bad && pf != null && pf.K == Situation.Kind.Space;
            using (var ink = new SolidBrush(Theme.Ink)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter }) using (var far = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Alignment = rtl ? StringAlignment.Near : StringAlignment.Far })
                foreach (var it in new[] { Tuple.Create("Processor", s.Cpu, bad && !mem && !disk && !room), Tuple.Create("Memory", s.Mem, bad && mem), Tuple.Create("Disk", s.Disk, bad && disk) })
                {
                    float lh = Draw.fBody.GetHeight(g); Draw.Str(g, L.T(it.Item1), Draw.fBody, ink, new RectangleF(rtl ? px + 50 * S : px - 2 * S, y, pw - 48 * S, lh + 2), nf);
                    Draw.Str(g, Draw.Fmt(it.Item2, "0", "%"), Draw.fBodyB, ink, new RectangleF(rtl ? px : px + pw - 60 * S, y, 62 * S, lh + 2), far);
                    var tr = new RectangleF(px, y + lh + 4 * S, pw, 7 * S); Theme.Fill(g, tr, 3.5f * S, Theme.Track);
                    if (!double.IsNaN(it.Item2)) { float fw = Math.Max(7 * S, tr.Width * (float)Math.Max(0, Math.Min(100, it.Item2)) / 100f); Theme.Fill(g, new RectangleF(rtl ? tr.Right - fw : tr.X, tr.Y, fw, tr.Height), 3.5f * S, it.Item3 ? Theme.Lv(lv) : Theme.Green); }
                    y += 40 * S;
                }
        }
        void TileSec(Graphics g, RectangleF r)
        {
            float y = TileHead(g, r, "shield", "My Security"); var d = secVis; int n = d == null || d.Locks.All(z => z == 3) ? 0 : d.Locks.Length, ok = d == null ? 0 : d.Locks.Count(z => z == 0); bool rtl = L.IsRtl;
            float dm = Math.Min(104 * S, r.Bottom - y - 16 * S); if (r.Width < 230 * S) dm = Math.Min(dm, 84 * S);
            var rr = new RectangleF(rtl ? r.Right - 20 * S - dm : r.X + 20 * S, y + (r.Bottom - 12 * S - y - dm) / 2, dm, dm); float pw = 9.5f * S; var arc = RectangleF.Inflate(rr, -pw / 2, -pw / 2);
            string say; bool known = n > 0; int lv = SecSay(out say);
            using (var p = new Pen(Theme.Track, pw)) g.DrawEllipse(p, arc);
            if (known && ok > 0) using (var p = new Pen(Theme.Green, pw) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { float sw = 360f * ok / n; if (ok == n) g.DrawEllipse(p, arc); else g.DrawArc(p, arc, -90, sw); }
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var mid = new StringFormat { Alignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            {
                if (known)
                {
                    Draw.Str(g, ok.ToString(CultureInfo.CurrentCulture) + "/" + n.ToString(CultureInfo.CurrentCulture), Draw.fBig, ink, new RectangleF(rr.X, rr.Y + dm / 2 - Draw.fBig.GetHeight(g) * 0.72f, dm, Draw.fBig.GetHeight(g) + 2), mid);
                    Draw.Str(g, L.T("locks fine"), Draw.fTiny, mut, new RectangleF(rr.X, rr.Y + dm / 2 + Draw.fBig.GetHeight(g) * 0.24f, dm, Draw.fTiny.GetHeight(g) + 2), mid);
                }
                else Glyphs.Draw(g, "shield", new RectangleF(rr.X + dm / 2 - 15 * S, rr.Y + dm / 2 - 15 * S, 30 * S, 30 * S), Theme.Muted);
                float tx = rtl ? r.X + 14 * S : rr.Right + 14 * S, tw = Math.Max(10, (rtl ? rr.X : r.Right) - 14 * S - tx); 
                float th = Draw.Measure(say, Draw.fHead, (int)tw).Height; using (var sf = Reads(say)) using (var b = new SolidBrush(lv == 3 ? Theme.Muted : lv > 0 ? Theme.LvText(1) : Theme.Ink)) Draw.Str(g, say, Draw.fHead, b, new RectangleF(tx, rr.Y + (dm - th) / 2, tw, th + 2), sf);
            }
        }
    }
}
