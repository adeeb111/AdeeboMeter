// AdeeboMeter - the page My Machines, drawn the same on Windows and on Linux: one sentence for the home, a line for each machine, and the one
// that's picked with everything it could measure. It only shows: there is no button here that does something to a machine.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    sealed class MachinesView
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static float S { get { return Draw.S; } }
        public Dictionary<string, object> All; public DateTime At = DateTime.MinValue; public string Me = "", Picked, Trouble = ""; public bool Busy;   /* Me: this machine's id in the list; At: when the list was fetched (UTC) */
        public Action<RectangleF, string, Action> Act = delegate { }; public Action Check = delegate { }, Repaint = delegate { }; public Func<string, string> Say = s => L.T(s);
        List<object> Machines { get { return All == null ? new List<object>() : Report1.L(All, "machines"); } }
        static bool Late(object m) { return Report1.Get(m, "late") as bool? == true; }
        static int Lv(object m) { double v = Report1.N(m, "lv"); return Late(m) || !(v >= 0 && v <= 2) ? 3 : (int)v; }
        static string Name(object m) { return Report1.S(m, "name"); }
        bool Mine(object m) { return Report1.S(m, "id") == Me; }
        // the sentence for all of them. What isn't here now is said to be away, never fine
        public int Level { get { var l = Machines.Select(Lv).Where(v => v < 3).ToList(); return l.Count == 0 ? 3 : l.Max(); } }
        string Head()
        {
            var l = Machines; if (l.Count == 0) return L.T(Busy ? "Asking your machines..." : "Nothing to show yet."); if (l.Count == 1) return L.T("Only one machine so far."); int lv = Level; var bad = l.Where(m => Lv(m) == lv).ToList();
            if (lv == 3) return L.T("None of them is here right now."); if (lv == 0) return L.T(l.Any(m => Lv(m) == 3) ? "Every machine that is here is fine." : "All your machines are fine."); return bad.Count == 1 ? L.F(lv == 2 ? "{0} has a problem." : "{0} is worth a look.", Name(bad[0])) : L.F(lv == 2 ? "{0} machines have a problem." : "{0} machines are worth a look.", bad.Count.ToString(C));
        }
        string Line()
        {
            var l = Machines; if (l.Count == 0) return Trouble == "" ? "" : L.T(Trouble); if (l.Count == 1) return L.T("Add the others in Settings, My Machines."); var s = new List<string>(); int lv = Level; var bad = l.Where(m => Lv(m) == lv).ToList(); if ((lv == 1 || lv == 2) && bad.Count == 1) s.Add(Say(Report1.S(bad[0], "head"))); var away = l.Where(Late).ToList(); if (away.Count == 1) s.Add(L.F("{0} is away.", Name(away[0]))); else if (away.Count > 1) s.Add(L.F("{0} machines are away.", away.Count.ToString(C))); return string.Join(" ", s);
        }
        internal static string When(DateTime utc)
        {
            if (utc == DateTime.MinValue) return ""; var t = utc.ToLocalTime(); string hm = t.ToString("HH:mm", C); return t.Date == DateTime.Today ? L.F("today {0}", hm) : t.Date == DateTime.Today.AddDays(-1) ? L.F("yesterday {0}", hm) : t.ToString("yyyy-MM-dd", C) + " " + hm;
        }
        static RectangleF Mir(RectangleF r, float x, float w) { return L.IsRtl ? new RectangleF(2 * x + w - r.Right, r.Y, r.Width, r.Height) : r; }
        static StringFormat Fmt(bool wrap, StringAlignment a) { return new StringFormat { FormatFlags = (wrap ? 0 : StringFormatFlags.NoWrap) | (L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = wrap ? StringTrimming.EllipsisWord : StringTrimming.EllipsisCharacter, Alignment = a }; }
        static void T(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment a = StringAlignment.Near) { if (s == "") return; using (var b = new SolidBrush(c)) using (var sf = Fmt(false, a)) Draw.Str(g, s, f, b, new RectangleF(r.X, r.Y, Math.Max(1, r.Width), f.GetHeight() + 3), sf); }
        static float Tw(Graphics g, string s, Font f, Color c, float x, float y, float w) { if (s == "") return 0; float h = Draw.Measure(s, f, (int)w).Height; using (var b = new SolidBrush(c)) using (var sf = Fmt(true, StringAlignment.Near)) Draw.Str(g, s, f, b, new RectangleF(x, y, w, h + 4), sf); return h; }
        static float W(string s, Font f) { return Draw.Measure(s, f, 0).Width; }
        static void Icon(Graphics g, string kind, RectangleF r, Color c) { Glyphs.Draw(g, kind == "pi" ? "chip" : kind == "laptop" ? "laptop" : kind == "linux" ? "server" : "pc", r, c); }
        void Button(Graphics g, RectangleF r, string text, bool main, Action go) { var c = Kit.Btn(g, r, main); T(g, text, Draw.fBtn, c, new RectangleF(r.X, r.Y + (r.Height - Draw.fBtn.GetHeight()) / 2, r.Width, r.Height), StringAlignment.Center); Act(r, text, go); }

        public float Paint(Graphics g, float x, float y, float w)
        {
            // when, and look again
            string b = L.T(Busy ? "Asking..." : "Refresh"), up = At == DateTime.MinValue ? "" : L.F("Collected {0}", When(Machines.Select(m => Report1.Time(Report1.S(m, "seen"))).Where(t => t != DateTime.MinValue && t < At.AddMinutes(-1)).DefaultIfEmpty(At).Max())); float bw = W(b, Draw.fBtn) + 32 * S; var br = Mir(new RectangleF(x + w - bw, y, bw, 34 * S), x, w); Button(g, br, b, false, Check);
            var ur = Mir(new RectangleF(x + 2 * S, y + (34 * S - Draw.fBody.GetHeight()) / 2, w - bw - 18 * S, 1), x, w); T(g, Machines.Count > 0 && Trouble != "" ? L.T(Trouble) + (up == "" ? "" : "  \u00b7  " + up) : up, Draw.fBody, Machines.Count > 0 && Trouble != "" ? Theme.LvText(1) : Theme.Sub, ur); y += 46 * S;
            // the plate: one sentence for all
            string head = Head(), line = Line(); float gw = w > 560 * S ? 150 * S : 0, iw = w - gw - 48 * S; var hf = W(head, Draw.fHero) <= iw ? Draw.fHero : Draw.fBig; float hh = Draw.Measure(head, hf, (int)iw).Height, lh = line == "" ? 0 : Draw.Measure(line, Draw.fBody, (int)iw).Height + 4 * S; var r = new RectangleF(x, y, w, Math.Max(112 * S, hh + lh + 40 * S));
            Theme.Fill(g, r, 20 * S, Theme.Blue); if (gw > 0) Theme.Gauge(g, Mir(new RectangleF(x + 22 * S, y + (r.Height - gw * 0.55f) / 2, gw - 26 * S, gw * 0.55f), x, w), Level, Theme.OnBlue); float ix = L.IsRtl ? x + 24 * S : x + 24 * S + gw, ty = y + (r.Height - hh - lh) / 2; Tw(g, head, hf, Theme.OnBlue, ix, ty, iw); Tw(g, line, Draw.fBody, Kit.Mix(Theme.Blue, Theme.OnBlue, 0.86f), ix + 2 * S, ty + hh + 4 * S, iw); y = r.Bottom + 14 * S; if (Machines.Count == 0) return y;
            // the machines, and the one that's picked
            var l = Machines; object cur = l.FirstOrDefault(m => Report1.S(m, "id") == Picked) ?? l.FirstOrDefault(m => Lv(m) == Level && Level > 0 && Level < 3) ?? l[0]; bool two = w > 700 * S; float gap = 14 * S, cw = two ? (w - gap) / 2 : w, lx = L.IsRtl && two ? x + cw + gap : x, dx = L.IsRtl || !two ? x : x + cw + gap, left = List(g, l, cur, lx, y, cw), dy = two ? y : left + gap, right = One(g, cur, dx, dy, cw); y = Math.Max(left, right) + gap;
            // everything else that machine could measure
            var more = Report1.L(cur, "more"); float[] at = { y, y }; for (int i = 0; i < more.Count; i++) { int k = two && at[1] < at[0] ? 1 : 0; at[k] = Group(g, more[i], (k == 1) != (L.IsRtl && two) ? x + (two ? cw + gap : 0) : x, at[k], cw) + gap; } return Math.Max(at[0], at[1]);
        }
        float List(Graphics g, List<object> l, object cur, float x, float y, float w)
        {
            float rh = 62 * S; string note = L.T("Read only, and only on your home network."); float nh = Draw.Measure(note, Draw.fSmall, (int)(w - 58 * S)).Height; var card = new RectangleF(x, y, w, l.Count * rh + 12 * S + nh + 20 * S); Kit.Box(g, card); y += 6 * S;
            foreach (var m0 in l)
            {
                var m = m0; int lv = Lv(m); bool warn = lv == 1 || lv == 2, late = Late(m); var r = new RectangleF(x + 6 * S, y, w - 12 * S, rh); if (ReferenceEquals(m, cur)) Theme.Fill(g, r, 12 * S, Theme.RowSel); string id = Report1.S(m, "id"); Act(r, Name(m), () => { Picked = id; Repaint(); });
                var ir = Mir(new RectangleF(x + 18 * S, y + (rh - 40 * S) / 2, 40 * S, 40 * S), x, w); Theme.Fill(g, ir, Kit.RBtn * S, warn ? Theme.LvSoft(lv) : Theme.Soft); Icon(g, Report1.S(m, "kind"), RectangleF.Inflate(ir, -10 * S, -10 * S), lv < 3 ? Theme.LvText(lv) : Theme.Muted);
                string word = L.T(late ? "Away" : lv == 0 ? "Fine" : lv == 1 ? "Worth a look" : lv == 2 ? "Problem" : "not known"); float ww = W(word, Draw.fBodyB) + 4 * S; T(g, word, Draw.fBodyB, lv < 3 ? Theme.LvText(lv) : Theme.Muted, Mir(new RectangleF(x + w - 18 * S - ww, y + (rh - Draw.fBodyB.GetHeight()) / 2, ww, 1), x, w));
                var tr = Mir(new RectangleF(x + 72 * S, y, w - 100 * S - ww, 1), x, w); var seen = Report1.Time(Report1.S(m, "seen")); string say = late ? seen == DateTime.MinValue ? L.T("Nothing came from it yet.") : L.F("Last seen {0}.", When(seen)) : Mine(m) && lv == 0 ? L.T("This machine. Nothing to do.") : Say(Report1.S(m, "head")); T(g, Name(m), Draw.fHead, Theme.Ink, new RectangleF(tr.X, y + 11 * S, tr.Width, 1)); T(g, say, Draw.fSmall, Theme.Sub, new RectangleF(tr.X, y + 32 * S, tr.Width, 1)); y += rh;
            }
            Glyphs.Draw(g, "house", Mir(new RectangleF(x + 20 * S, y + 8 * S, 16 * S, 16 * S), x, w), Theme.Muted); var nr = Mir(new RectangleF(x + 46 * S, y + 8 * S, w - 58 * S, 1), x, w); Tw(g, note, Draw.fSmall, Theme.Sub, nr.X, nr.Y, nr.Width); return card.Bottom;
        }
        float One(Graphics g, object m, float x, float y0, float w)
        {
            int lv = Lv(m); var seen = Report1.Time(Report1.S(m, "seen")); string head = Late(m) ? L.T("Off, asleep or not at home.") + (seen == DateTime.MinValue ? "" : " " + L.T("This is how it was then.")) : Say(Report1.S(m, "head")), line = Say(Report1.S(m, "line")); float px = x + 18 * S, pw = w - 36 * S, hh = Draw.Measure(head, Draw.fBody, (int)pw).Height, lh = line == "" ? 0 : Draw.Measure(line, Draw.fSmall, (int)pw).Height + 4 * S;
            var bars = Report1.L(m, "bars"); var days = Report1.L(m, "days"); var log = Report1.L(m, "log").Take(4).ToList(); bool strip = days.Count > 1; float h = 48 * S + hh + lh + 12 * S + bars.Count * 28 * S + (strip ? 72 * S : 0) + (log.Count > 0 ? 8 * S : 0) + log.Sum(z => LogH(z, pw)) + 34 * S; var card = new RectangleF(x, y0, w, h); Kit.Box(g, card); float y = y0 + 14 * S;
            string when = seen == DateTime.MinValue || Mine(m) ? "" : When(seen); float sw = when == "" ? 0 : W(when, Draw.fSmall) + 4 * S; T(g, when, Draw.fSmall, Theme.Sub, Mir(new RectangleF(px + pw - sw, y + 6 * S, sw, 1), px, pw)); T(g, Name(m), Draw.fTitle, Theme.Ink, Mir(new RectangleF(px, y, pw - sw - 10 * S, 1), px, pw)); y += 32 * S;
            Tw(g, head, Draw.fBody, lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Sub, px, y, pw); y += hh; if (line != "") { Tw(g, line, Draw.fSmall, Theme.Sub, px, y + 4 * S, pw); y += lh; } y += 14 * S;
            foreach (var b in bars)
            {
                int bl = (int)Report1.N(b, "l"); bool warn = (bl == 1 || bl == 2) && !Late(m); float nw = Math.Min(110 * S, pw * 0.3f), vw = 74 * S; T(g, L.T(Report1.S(b, "n")), Draw.fBody, Theme.Sub, Mir(new RectangleF(px, y, nw, 1), px, pw)); T(g, L.Iso(Report1.S(b, "s")), Draw.fBodyB, Theme.Ink, Mir(new RectangleF(px + pw - vw, y, vw, 1), px, pw), StringAlignment.Far);
                var tr = Mir(new RectangleF(px + nw + 8 * S, y + 6 * S, pw - nw - vw - 20 * S, 7 * S), px, pw); Theme.Fill(g, tr, tr.Height / 2, Theme.Track); double p = Report1.N(b, "p"); if (p > 0) { float fw = Math.Max(tr.Height, tr.Width * (float)Math.Min(1, p / 100)); Theme.Fill(g, new RectangleF(L.IsRtl ? tr.Right - fw : tr.X, tr.Y, fw, tr.Height), tr.Height / 2, Late(m) ? Theme.Grey : warn ? Theme.Lv(bl) : Theme.BlueLine); } y += 28 * S;
            }
            // the last days: seven with their names, or as many as the collector has kept, up to thirty
            if (strip)
            {
                T(g, L.F("Last {0} days", days.Count.ToString(C)), Draw.fBodyB, Theme.Ink, Mir(new RectangleF(px, y, pw, 1), px, pw)); y += 24 * S; bool names = days.Count <= 7; float ds = (names ? 6 : 3) * S, dw = (pw - ds * (days.Count - 1)) / days.Count; for (int i = 0; i < days.Count; i++) { int dl = (int)Report1.N(days[i], "l"); var dr = Mir(new RectangleF(px + i * (dw + ds), y, dw, 20 * S), px, pw); Theme.Fill(g, dr, Math.Min(6 * S, dw / 3), dl >= 0 && dl < 3 ? dl == 0 ? Kit.Mix(Theme.Card, Theme.Lv(0), 0.7f) : Theme.Lv(dl) : Theme.Track); DateTime d; if (names && DateTime.TryParseExact(Report1.S(days[i], "d"), "yyyy-MM-dd", C, DateTimeStyles.None, out d)) T(g, d.ToString("ddd", L.Code == "en" ? C : CultureInfo.CurrentUICulture), Draw.fTiny, Theme.Muted, new RectangleF(dr.X - 3 * S, dr.Bottom + 4 * S, dr.Width + 6 * S, 1), StringAlignment.Center); } if (!names) { T(g, Report1.S(days[0], "d"), Draw.fTiny, Theme.Muted, Mir(new RectangleF(px, y + 24 * S, 90 * S, 1), px, pw)); } y += 48 * S;
            }
            if (log.Count > 0) y += 4 * S; foreach (var z in log) { string t = When(Report1.Time(Report1.S(z, "t"))); float nw = LogW(pw); T(g, t, Draw.fSmall, Theme.Muted, Mir(new RectangleF(px, y, nw, 1), px, pw)); var tr = Mir(new RectangleF(px + nw + 8 * S, y, pw - nw - 8 * S, 1), px, pw); Tw(g, Say(Report1.S(z, "s")), Draw.fSmall, Theme.Ink, tr.X, y, tr.Width); y += LogH(z, pw); }
            T(g, string.Join(", ", new[] { Report1.S(m, "system"), Report1.S(m, "app") }.Where(z => z != "")), Draw.fSmall, Theme.Muted, new RectangleF(px, card.Bottom - 28 * S, pw, 1)); return card.Bottom;
        }
        static float LogW(float pw) { return Math.Min(116 * S, pw * 0.34f); }
        float LogH(object z, float pw) { return Draw.Measure(Say(Report1.S(z, "s")), Draw.fSmall, (int)(pw - LogW(pw) - 8 * S)).Height + 6 * S; }
        float Group(Graphics g, object q, float x, float y, float w)
        {
            var rows = Report1.L(q, "r"); float px = x + 18 * S, pw = w - 36 * S, h = 46 * S; var hs = new List<float>(); Func<List<object>, float> nameW = r => Math.Min(pw * 0.55f, W(L.T((string)r[0]), Draw.fSmall) + 6 * S); foreach (List<object> r in rows) { float rh = Math.Max(Draw.fSmall.GetHeight(), Draw.Measure((string)r[1], Draw.fSmall, (int)(pw - nameW(r) - 12 * S)).Height) + 9 * S; hs.Add(rh); h += rh; }
            var card = new RectangleF(x, y, w, h + 6 * S); Kit.Box(g, card); T(g, L.T(Report1.S(q, "n")), Draw.fHead, Theme.Ink, new RectangleF(px, y + 13 * S, pw, 1)); y += 42 * S;
            for (int i = 0; i < rows.Count; i++) { var r = (List<object>)rows[i]; int lv = r.Count > 2 && r[2] is double ? (int)(double)r[2] : 3; float nw = nameW(r); if (i > 0) using (var p = new Pen(Theme.Line2)) g.DrawLine(p, px, y, px + pw, y); T(g, L.T((string)r[0]), Draw.fSmall, Theme.Sub, Mir(new RectangleF(px, y + 4 * S, nw, 1), px, pw)); var vr = Mir(new RectangleF(px + nw + 12 * S, y + 4 * S, pw - nw - 12 * S, hs[i]), px, pw); using (var b = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) using (var sf = new StringFormat { Alignment = L.IsRtl ? StringAlignment.Near : StringAlignment.Far, Trimming = StringTrimming.EllipsisWord }) Draw.Str(g, (string)r[1], Draw.fSmall, b, vr, sf); y += hs[i]; } return card.Bottom;
        }
    }
}
