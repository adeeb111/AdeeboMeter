// AdeeboMeter - My Machines, drawn the same on Windows and on Linux: Summary (the home at a glance), Compare (the machines side by side: was it
// this one, or the internet?) and Details (one machine with everything it could measure). It only shows: no button here does something to a machine.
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
        public int Page; public Action<int> Open = delegate { }; string metric = "net"; int hours = 24;   /* Page: 0 Summary, 1 Compare, 2 Details */
        public Action<RectangleF, string, Action> Act = delegate { }; public Action Check = delegate { }, Repaint = delegate { }; public Action Settings;   /* set while it is off here: that button takes the place of Refresh */ public Func<string, string> Say = s => L.T(s);
        List<object> Machines { get { return All == null ? new List<object>() : Report1.L(All, "machines"); } }
        static bool Late(object m) { return Report1.Get(m, "late") as bool? == true; }
        static int Lv(object m) { double v = Report1.N(m, "lv"); return Together.Silent(m) ? 2 : Late(m) || !(v >= 0 && v <= 2) ? 3 : (int)v; }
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
            var l = Machines; if (l.Count == 0) return Trouble == "" ? "" : L.T(Trouble); if (l.Count == 1) return L.T("Add the others in Settings, My Machines."); var s = new List<string>(); int lv = Level; var bad = l.Where(m => Lv(m) == lv).ToList(); if ((lv == 1 || lv == 2) && bad.Count == 1) s.Add(Together.Silent(bad[0]) ? L.F("{0} should always be on, but nothing comes from it.", Name(bad[0])) : Say(Report1.S(bad[0], "head"))); var away = l.Where(m => Late(m) && !Together.Silent(m)).ToList(); if (away.Count == 1) s.Add(L.F("{0} is away.", Name(away[0]))); else if (away.Count > 1) s.Add(L.F("{0} machines are away.", away.Count.ToString(C))); return string.Join(" ", s);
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
            bool off = Settings != null && Machines.Count == 0; string b = L.T(off ? "Open Settings" : Busy ? "Asking..." : "Refresh"), up = At == DateTime.MinValue ? "" : L.F("Collected {0}", When(Machines.Select(m => Report1.Time(Report1.S(m, "seen"))).Where(t => t != DateTime.MinValue && t < At.AddMinutes(-1)).DefaultIfEmpty(At).Max())); float bw = W(b, Draw.fBtn) + 32 * S; var br = Mir(new RectangleF(x + w - bw, y, bw, 34 * S), x, w); Button(g, br, b, off, off ? Settings : Check);
            var ur = Mir(new RectangleF(x + 2 * S, y + (34 * S - Draw.fBody.GetHeight()) / 2, w - bw - 18 * S, 1), x, w); T(g, Machines.Count > 0 && Trouble != "" ? L.T(Trouble) + (up == "" ? "" : "  \u00b7  " + up) : up, Draw.fBody, Machines.Count > 0 && Trouble != "" ? Theme.LvText(1) : Theme.Sub, ur); y += 46 * S;
            if (Machines.Count == 0) return Plate(g, x, y, w); return Page == 1 ? Compare(g, x, y, w) : Page == 2 ? Details(g, x, y, w) : Summary(g, x, y, w);
        }
        // the plate: one sentence for all
        float Plate(Graphics g, float x, float y, float w)
        {
            string head = Head(), line = Line(); float gw = w > 560 * S ? 150 * S : 0, iw = w - gw - 48 * S; var hf = W(head, Draw.fHero) <= iw ? Draw.fHero : Draw.fBig; float hh = Draw.Measure(head, hf, (int)iw).Height, lh = line == "" ? 0 : Draw.Measure(line, Draw.fBody, (int)iw).Height + 4 * S; var r = new RectangleF(x, y, w, Math.Max(112 * S, hh + lh + 40 * S));
            Theme.Fill(g, r, 20 * S, Theme.Blue); if (gw > 0) Theme.Gauge(g, Mir(new RectangleF(x + 22 * S, y + (r.Height - gw * 0.55f) / 2, gw - 26 * S, gw * 0.55f), x, w), Level, Theme.OnBlue); float ix = L.IsRtl ? x + 24 * S : x + 24 * S + gw, ty = y + (r.Height - hh - lh) / 2; Tw(g, head, hf, Theme.OnBlue, ix, ty, iw); Tw(g, line, Draw.fBody, Kit.Mix(Theme.Blue, Theme.OnBlue, 0.86f), ix + 2 * S, ty + hh + 4 * S, iw); return r.Bottom + 14 * S;
        }
        static double F(object m, string k) { return Report1.N(Report1.Get(m, "facts"), k); }
        DateTime Asked { get { var t = Report1.Time(Report1.S(All, "now")); return t == DateTime.MinValue ? At : t; } }
        string Told(Together.Found f) { return f.Say((t, a) => L.F(t, a)); }

        // ---------- Summary: how the home is, in four figures, a day and what stands out
        float Summary(Graphics g, float x, float y, float w)
        {
            y = Plate(g, x, y, w); var l = Machines; var found = Together.Look(l, Asked, 24); int outs, slows; Together.Home(found, out outs, out slows); var odd = Together.Odd(l); var once = Together.Once(odd.Concat(found.Where(f => f.Kind != "alone")).ToList()); float gap = 12 * S; int n = w > 700 * S ? 4 : 2; float cw = (w - (n - 1) * gap) / n; int i = 0; float ch = 104 * S, y0 = y;
            Action<string, string, string, string, double, int> tile = (icon, name, big, sub, pct, lv) =>
            {
                var r = Mir(new RectangleF(x + i % n * (cw + gap), y0 + i / n * (ch + gap), cw, ch), x, w); i++; Kit.Box(g, r); Glyphs.Draw(g, icon, Mir(new RectangleF(r.X + 14 * S, r.Y + 14 * S, 16 * S, 16 * S), r.X, cw), Theme.BlueText); T(g, name, Draw.fSmall, Theme.Sub, Mir(new RectangleF(r.X + 38 * S, r.Y + 13 * S, cw - 50 * S, 1), r.X, cw)); T(g, big, Draw.fTitle, lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink, Mir(new RectangleF(r.X + 14 * S, r.Y + 36 * S, cw - 26 * S, 1), r.X, cw)); T(g, sub, Draw.fSmall, Theme.Sub, Mir(new RectangleF(r.X + 14 * S, r.Y + 62 * S, cw - 26 * S, 1), r.X, cw));
                if (!double.IsNaN(pct)) Bar(g, new RectangleF(r.X + 14 * S, r.Bottom - 16 * S, cw - 28 * S, 6 * S), pct, lv);
            };
            int here = l.Count(m => !Late(m)); tile("house", L.T("Here now"), L.F("{0} of {1}", here.ToString(C), l.Count.ToString(C)), string.Join(", ", l.Where(Late).Select(Name)) == "" ? L.T("nobody is missing") : L.F("away: {0}", string.Join(", ", l.Where(Late).Select(Name))), 100.0 * here / l.Count, l.Any(Together.Silent) ? 2 : 0);
            bool seen = l.Any(m => Together.Signs(m, "net", Together.From(Asked, 24), 96).Any(c => c != '.')); tile("internet", L.T("Internet, last 24 h"), !seen ? L.T("not known") : outs > 0 ? L.F("Out, times: {0}", outs.ToString(C)) : slows > 0 ? L.F("Slow, times: {0}", slows.ToString(C)) : L.T("Fine"), !seen ? "" : L.T("for the whole home"), double.NaN, outs > 0 ? 2 : slows > 0 ? 1 : 0);
            var full = l.Where(m => !double.IsNaN(F(m, "disk"))).OrderByDescending(m => F(m, "disk")).FirstOrDefault(); if (full != null) { double d = F(full, "disk"), fi = Together.FullIn(full); tile("disk", L.T("Fullest disk"), L.Iso(d.ToString("0", C) + "%"), Name(full) + (double.IsNaN(fi) ? "" : ", " + L.F("full in about {0} days", fi.ToString("0", C))), d, d >= 95 ? 2 : d >= 90 || fi <= 30 ? 1 : 0); } else tile("disk", L.T("Fullest disk"), L.T("not known"), "", double.NaN, 3);
            int need = l.Count(m => Lv(m) == 1 || Lv(m) == 2); tile("warn", L.T("Need a look"), need == 0 ? L.T("None") : need.ToString(C), need == 0 ? odd.Count > 0 ? L.T("but see what stands out") : L.T("nothing to do") : string.Join(", ", l.Where(m => Lv(m) == 1 || Lv(m) == 2).Select(Name)), double.NaN, Level < 3 ? Level : 0); y = y0 + (i + n - 1) / n * (ch + gap) + 2 * S;
            y = Times(g, x, y, w, 24, true) + 14 * S; bool two = w > 700 * S; float hw = two ? (w - 14 * S) / 2 : w, lx = L.IsRtl && two ? x + hw + 14 * S : x, rx = L.IsRtl || !two ? x : x + hw + 14 * S; float a = List(g, l, null, lx, y, hw), b = Finds(g, L.T("What stands out"), once.Take(6).ToList(), rx, two ? y : a + 14 * S, hw, L.T("Nothing stands out. That's good.")); return Math.Max(a, b) + 14 * S;
        }
        void Bar(Graphics g, RectangleF tr, double p, int lv) { Theme.Fill(g, tr, tr.Height / 2, Theme.Track); if (!(p > 0)) return; float fw = Math.Max(tr.Height, tr.Width * (float)Math.Min(1, p / 100)); Theme.Fill(g, new RectangleF(L.IsRtl ? tr.Right - fw : tr.X, tr.Y, fw, tr.Height), tr.Height / 2, lv == 1 || lv == 2 ? Theme.Lv(lv) : Theme.BlueLine); }
        // the home's internet as each machine saw it, one under the other: the same moment is the same place
        float Times(Graphics g, float x, float y, float w, int h, bool press)
        {
            var l = Machines.Where(m => Report1.Get(m, "strip") != null).ToList(); int n = h * 60 / Together.Quarter, per = h > 48 ? 4 : 1, cells = n / per; var from = Together.From(Asked, h); float rh = 26 * S, nw = Math.Min(150 * S, w * 0.24f), px = x + 18 * S, pw = w - 36 * S, bw = pw - nw - 8 * S; var card = new RectangleF(x, y, w, 48 * S + l.Count * rh + 30 * S + 26 * S); Kit.Box(g, card); string t = L.F("The internet at each machine, last {0}", h > 48 ? L.F("{0} days", (h / 24).ToString(C)) : L.F("{0} hours", h.ToString(C))); if (press) Act(card, t, () => Open(1)); T(g, t, Draw.fHead, Theme.Ink, new RectangleF(px, y + 13 * S, pw, 1)); y += 44 * S;
            foreach (var m in l)
            {
                string s = Together.Signs(m, "net", from, n); T(g, Name(m), Draw.fSmall, Theme.Sub, Mir(new RectangleF(px, y + 2 * S, nw, 1), px, pw)); float cw = bw / cells; for (int i = 0; i < cells; )
                {
                    char c = Worst(s, i * per, per); int j = i + 1; while (j < cells && Worst(s, j * per, per) == c) j++; var r = Mir(new RectangleF(px + nw + 8 * S + i * cw, y, (j - i) * cw, 18 * S), px, pw); using (var b = new SolidBrush(c == '0' || c == '/' ? Kit.Mix(Theme.Card, Theme.Lv(0), 0.62f) : c == '1' ? Theme.Lv(1) : c == '2' ? Theme.Lv(2) : Theme.Track)) g.FillRectangle(b, r.X, r.Y, Math.Max(c == '1' || c == '2' ? 2.5f * S : 0.5f, r.Width), r.Height); i = j;
                }
                y += rh;
            }
            for (int i = 0; i <= 4; i++) { var a = from.AddMinutes(n * (double)Together.Quarter * i / 4).ToLocalTime(); string z = a.ToString(h > 48 ? "MM-dd" : "HH:mm", C); float zw = W(z, Draw.fTiny) + 4 * S; var r = Mir(new RectangleF(px + nw + 8 * S + Math.Max(0, Math.Min(bw - zw, bw * i / 4 - zw / 2)), y + 1 * S, zw, 1), px, pw); T(g, z, Draw.fTiny, Theme.Muted, r); } y += 22 * S;
            float kx = px; foreach (var q in new[] { new { n = "fine", c = Kit.Mix(Theme.Card, Theme.Lv(0), 0.62f) }, new { n = "slow", c = Theme.Lv(1) }, new { n = "out", c = Theme.Lv(2) }, new { n = "not watched, or away", c = Theme.Track } }) { string z = L.T(q.n); float zw = W(z, Draw.fTiny) + 4 * S; if (kx + zw + 16 * S > px + pw) break; Theme.Fill(g, Mir(new RectangleF(kx, y + 3 * S, 9 * S, 9 * S), px, pw), 2 * S, q.c); T(g, z, Draw.fTiny, Theme.Sub, Mir(new RectangleF(kx + 14 * S, y, zw, 1), px, pw)); kx += zw + 30 * S; } return card.Bottom;
        }
        static char Worst(string s, int at, int n) { char c = '.'; for (int i = at; i < at + n && i < s.Length; i++) if (s[i] > c) c = s[i]; return c; }
        float Finds(Graphics g, string title, List<KeyValuePair<Together.Found, int>> l, float x, float y, float w, string none)
        {
            float px = x + 18 * S, pw = w - 36 * S, tw = pw - 34 * S, h = 48 * S; Func<KeyValuePair<Together.Found, int>, string> when = q => q.Key.A == default(DateTime) ? "" : L.F("between {0} and {1}", When(q.Key.A), q.Key.B.ToLocalTime().ToString("HH:mm", C)) + (q.Value > 1 ? ", " + L.F("{0} times in all", q.Value.ToString(C)) : ""); Func<KeyValuePair<Together.Found, int>, float> rh = q => Draw.Measure(Told(q.Key), Draw.fBody, (int)tw).Height + (when(q) == "" ? 0 : Draw.fTiny.GetHeight() + 2 * S) + 14 * S; h += l.Count == 0 ? Draw.Measure(none, Draw.fBody, (int)pw).Height + 8 * S : l.Sum(rh); var card = new RectangleF(x, y, w, h + 8 * S); Kit.Box(g, card); T(g, title, Draw.fHead, Theme.Ink, new RectangleF(px, y + 13 * S, pw, 1)); y += 44 * S; if (l.Count == 0) { Tw(g, none, Draw.fBody, Theme.Sub, px, y, pw); return card.Bottom; }
            foreach (var q in l) { var f = q.Key; Draw.LvDot(g, f.Kind == "alone" ? 3 : f.Lv, L.IsRtl ? px + pw - 12 * S : px + 2 * S, y + 6 * S, 9 * S, 9 * S); var r = Mir(new RectangleF(px + 24 * S, y, tw, 1), px, pw); float th = Tw(g, Told(f), Draw.fBody, Theme.Ink, r.X, y, tw); if (when(q) != "") T(g, when(q), Draw.fTiny, Theme.Muted, new RectangleF(r.X, y + th + 1 * S, tw, 1)); y += rh(q); } return card.Bottom;
        }

        // ---------- Compare: side by side
        float Picks(Graphics g, float x, float y, float w, string[][] l, string on, Action<string> pick) { float cx = x; foreach (var p in l) { string id = p[0], t = p[1]; float pw = W(t, Draw.fBody) + 26 * S; if (cx + pw > x + w && cx > x) { cx = x; y += 38 * S; } var r = Mir(new RectangleF(cx, y, Math.Min(pw, w), 30 * S), x, w); var c = Kit.Pick(g, r, id == on); T(g, t, Draw.fBody, c, new RectangleF(r.X, y + (30 * S - Draw.fBody.GetHeight()) / 2, r.Width, 1), StringAlignment.Center); Act(r, t, () => { pick(id); Repaint(); }); cx += pw + 8 * S; } return y + 42 * S; }
        static readonly string[][] Rows = { new[] { "net", "Internet delay", " ms" }, new[] { "gw", "Router delay", " ms" }, new[] { "loss", "Loss", "%" }, new[] { "wifi", "Wi-Fi signal", "%" }, new[] { "cpu", "Processor", "%" }, new[] { "mem", "Memory used", "%" }, new[] { "ram", "Memory in all", " GB" }, new[] { "disk", "Disk used", "%" }, new[] { "free", "Free space", " GB" }, new[] { "heat", "Heat", " \u00b0C" }, new[] { "updates", "Updates waiting", "" }, new[] { "up", "Running for", " h" } };
        float Compare(Graphics g, float x, float y, float w)
        {
            y = Picks(g, x, y, w, new[] { new[] { "24", L.F("{0} hours", "24") }, new[] { "168", L.F("{0} days", "7") } }, hours.ToString(C), s => hours = int.Parse(s, C)); y = Times(g, x, y, w, hours, false) + 14 * S; y = Finds(g, L.T("Whose trouble was it?"), Together.Look(Machines, Asked, hours).Select(f => new KeyValuePair<Together.Found, int>(f, 1)).Take(hours > 48 ? 12 : 8).ToList(), x, y, w, L.T(Machines.Count < 2 ? "It takes a second machine to tell." : "No trouble in that time.")) + 14 * S;
            // the figures: a column for each machine, as many as fit; the one that stands apart is marked
            var l = Machines; float px = x + 18 * S, pw = w - 36 * S, nw = Math.Min(150 * S, pw * 0.3f); int fit = Math.Max(1, (int)((pw - nw) / (92 * S))); var show = l.Take(fit).ToList(); float cw = (pw - nw) / show.Count, rh = 30 * S; var rows = Rows.Where(q => l.Any(m => !double.IsNaN(F(m, q[0])))).ToList(); if (rows.Count > 0)
            {
                var card = new RectangleF(x, y, w, 78 * S + rows.Count * rh + 8 * S); Kit.Box(g, card); T(g, L.T("Side by side"), Draw.fHead, Theme.Ink, new RectangleF(px, y + 13 * S, pw, 1)); y += 44 * S; for (int i = 0; i < show.Count; i++) T(g, Name(show[i]), Draw.fBodyB, Late(show[i]) ? Theme.Muted : Theme.Ink, Mir(new RectangleF(px + nw + i * cw, y, cw - 6 * S, 1), px, pw), StringAlignment.Center); y += 28 * S;
                foreach (var q in rows)
                {
                    using (var p = new Pen(Theme.Line2)) g.DrawLine(p, px, y, px + pw, y); T(g, L.T(q[1]), Draw.fBody, Theme.Sub, Mir(new RectangleF(px, y + 6 * S, nw - 6 * S, 1), px, pw)); for (int i = 0; i < show.Count; i++) { double v = F(show[i], q[0]); int lv = double.IsNaN(v) ? 3 : Mark(q[0], v, l.Where(m => !ReferenceEquals(m, show[i])).Select(m => F(m, q[0])).Where(z => !double.IsNaN(z)).ToList()); string t = double.IsNaN(v) ? "-" : q[0] == "up" ? v >= 48 ? L.F("{0} days", (v / 24).ToString("0", C)) : v.ToString("0", C) + " h" : L.Iso(v.ToString(v < 10 && q[0] != "updates" ? "0.#" : "0", C) + q[2]); T(g, t, lv == 1 || lv == 2 ? Draw.fBodyB : Draw.fBody, lv == 1 || lv == 2 ? Theme.LvText(lv) : Late(show[i]) || double.IsNaN(v) ? Theme.Muted : Theme.Ink, Mir(new RectangleF(px + nw + i * cw, y + 6 * S, cw - 6 * S, 1), px, pw), StringAlignment.Center); } y += rh;
                } y = card.Bottom + 14 * S;
            }
            // a month in lines
            var ks = new[] { new[] { "net", "Internet delay", " ms" }, new[] { "mem", "Memory used", "%" }, new[] { "disk", "Disk used", "%" }, new[] { "free", "Free space", " GB" }, new[] { "heat", "Heat", " \u00b0C" }, new[] { "gb", "Data used", " GB" } }.Where(k => l.Any(m => Together.Line(m, k[0]).Count > 0)).ToArray(); if (ks.Length == 0) return y; var on = ks.FirstOrDefault(k => k[0] == metric) ?? ks[0]; y = Picks(g, x, y, w, ks.Select(k => new[] { k[0], L.T(k[1]) }).ToArray(), on[0], s => metric = s); return Lines(g, x, y, w, L.T(on[1]) + ", " + L.F("last {0} days", "30"), on[2], l.Where(m => Together.Line(m, on[0]).Count > 0).ToList(), on[0], 210 * S) + 14 * S;
        }
        static int Mark(string k, double v, List<double> others) { double o = others.Count == 0 ? double.NaN : others.OrderBy(z => z).ElementAt(others.Count / 2); switch (k) { case "net": return v >= o * 2 && v >= o + 20 ? 1 : 0; case "gw": return v >= o * 3 && v >= o + 15 ? 1 : 0; case "loss": return v >= 5 ? 1 : 0; case "wifi": return v < 40 ? 1 : 0; case "mem": return v >= 90 ? 1 : 0; case "disk": return v >= 95 ? 2 : v >= 90 ? 1 : 0; case "heat": return v >= 80 ? 1 : 0; case "updates": return v > 0 && o == 0 ? 1 : 0; default: return 0; } }
        static Color Hue(int i) { return i < 4 ? i == 0 ? Theme.BlueLine : Theme.Series(i) : Kit.Mix(Theme.Muted, Theme.Card, 0.15f * (i - 4) % 0.6f); }
        float Lines(Graphics g, float x, float y, float w, string title, string unit, List<object> l, string key, float h)
        {
            var card = new RectangleF(x, y, w, h); Kit.Box(g, card); float px = x + 18 * S, pw = w - 36 * S; T(g, title, Draw.fHead, Theme.Ink, new RectangleF(px, y + 13 * S, pw, 1)); var all = l.Select(m => Together.Line(m, key)).ToList(); var end = all.SelectMany(z => z).Max(z => z.Key); var from = end.AddDays(-29); double top = all.SelectMany(z => z).Max(z => z.Value) * 1.15; if (unit == "%") top = 100; if (!(top > 0)) top = 1; bool one = l.Count == 1;
            var r = Mir(new RectangleF(px + 48 * S, y + 44 * S, pw - 52 * S, h - (one ? 74 : 100) * S), px, pw); Func<DateTime, float> X = t => { float f = (float)((t - from).TotalDays / 29) * r.Width; return L.IsRtl ? r.Right - f : r.X + f; }; Func<double, float> Y = v => r.Bottom - (float)Math.Max(0, Math.Min(1, v / top)) * r.Height; using (var p = new Pen(Theme.Line2)) foreach (var q in new[] { 0, 0.5, 1 }) { g.DrawLine(p, r.X, Y(top * q), r.Right, Y(top * q)); if (q > 0) T(g, L.Iso((top * q).ToString(top < 10 ? "0.0" : "0", C) + unit), Draw.fTiny, Theme.Muted, Mir(new RectangleF(px - 2 * S, Y(top * q) - 7 * S, 50 * S, 1), px, pw)); }
            for (int i = 0; i < all.Count; i++) { var pts = all[i].Where(z => z.Key >= from).Select(z => new PointF(X(z.Key), Y(z.Value))).ToArray(); using (var p = new Pen(Hue(i), 2 * S) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) if (pts.Length > 1) g.DrawLines(p, pts); using (var b = new SolidBrush(Hue(i))) if (pts.Length > 0) { var e = pts[pts.Length - 1]; g.FillEllipse(b, e.X - 3.5f * S, e.Y - 3.5f * S, 7 * S, 7 * S); } }
            T(g, from.ToString("MM-dd", C), Draw.fTiny, Theme.Muted, Mir(new RectangleF(px + 48 * S, r.Bottom + 5 * S, 60 * S, 1), px, pw)); T(g, end.ToString("MM-dd", C), Draw.fTiny, Theme.Muted, Mir(new RectangleF(px + pw - 64 * S, r.Bottom + 5 * S, 60 * S, 1), px, pw), StringAlignment.Far); if (one) return card.Bottom;
            float kx = px; for (int i = 0; i < l.Count; i++) { string t = Name(l[i]); float tw = W(t, Draw.fSmall) + 4 * S; if (kx + tw + 14 * S > px + pw) break; using (var b = new SolidBrush(Hue(i))) { var d = Mir(new RectangleF(kx, card.Bottom - 22 * S, 8 * S, 8 * S), px, pw); g.FillEllipse(b, d); } T(g, t, Draw.fSmall, Theme.Sub, Mir(new RectangleF(kx + 13 * S, card.Bottom - 27 * S, tw, 1), px, pw)); kx += tw + 28 * S; } return card.Bottom;
        }

        // ---------- Details: one machine
        float Details(Graphics g, float x, float y, float w)
        {
            var l = Machines; object cur = l.FirstOrDefault(m => Report1.S(m, "id") == Picked) ?? l.FirstOrDefault(m => Lv(m) == Level && Level > 0 && Level < 3) ?? l[0]; y = Picks(g, x, y, w, l.Select(m => new[] { "m" + Report1.S(m, "id"), Name(m) }).ToArray(), "m" + Report1.S(cur, "id"), s => Picked = s.Substring(1)); bool two = w > 700 * S; float gap = 14 * S, cw = two ? (w - gap) / 2 : w; Func<int, float> col = k => two && (k == 1) != L.IsRtl ? x + cw + gap : x; float[] at = { One(g, cur, col(0), y, cw) + gap, y }; if (!two) at[1] = at[0];
            // its month, then everything else it could measure: always into the shorter column
            Action<Func<float, float, float>> put = f => { int k = two && at[1] < at[0] ? 1 : 0; at[k] = f(col(k), at[k]) + gap; }; foreach (var q in new[] { new[] { "net", "Internet delay", " ms" }, new[] { "heat", "Heat", " \u00b0C" }, new[] { "mem", "Memory used", "%" }, new[] { "free", "Free space", " GB" }, new[] { "gb", "Data used", " GB" } }) if (Together.Line(cur, q[0]).Count > 1) { var z = q; put((cx, cy) => Lines(g, cx, cy, cw, L.T(z[1]) + ", " + L.F("last {0} days", "30"), z[2], new List<object> { cur }, z[0], 150 * S)); }
            foreach (var q in Report1.L(cur, "more")) { var z = q; put((cx, cy) => Group(g, z, cx, cy, cw)); } return two ? Math.Max(at[0], at[1]) : at[0];
        }
        float List(Graphics g, List<object> l, object cur, float x, float y, float w)
        {
            float rh = 62 * S; string note = L.T("Read only, and only on your home network."); float nh = Draw.Measure(note, Draw.fSmall, (int)(w - 58 * S)).Height; var card = new RectangleF(x, y, w, l.Count * rh + 12 * S + nh + 20 * S); Kit.Box(g, card); y += 6 * S;
            foreach (var m0 in l)
            {
                var m = m0; int lv = Lv(m); bool warn = lv == 1 || lv == 2, late = Late(m); var r = new RectangleF(x + 6 * S, y, w - 12 * S, rh); if (ReferenceEquals(m, cur)) Theme.Fill(g, r, 12 * S, Theme.RowSel); string id = Report1.S(m, "id"); Act(r, Name(m), () => { Picked = id; Open(2); Repaint(); });
                var ir = Mir(new RectangleF(x + 18 * S, y + (rh - 40 * S) / 2, 40 * S, 40 * S), x, w); Theme.Fill(g, ir, Kit.RBtn * S, warn ? Theme.LvSoft(lv) : Theme.Soft); Icon(g, Report1.S(m, "kind"), RectangleF.Inflate(ir, -10 * S, -10 * S), lv < 3 ? Theme.LvText(lv) : Theme.Muted);
                string word = L.T(late && !Together.Silent(m) ? "Away" : lv == 0 ? "Fine" : lv == 1 ? "Worth a look" : lv == 2 ? "Problem" : "not known"); float ww = W(word, Draw.fBodyB) + 4 * S; T(g, word, Draw.fBodyB, lv < 3 ? Theme.LvText(lv) : Theme.Muted, Mir(new RectangleF(x + w - 18 * S - ww, y + (rh - Draw.fBodyB.GetHeight()) / 2, ww, 1), x, w));
                var tr = Mir(new RectangleF(x + 72 * S, y, w - 100 * S - ww, 1), x, w); var seen = Report1.Time(Report1.S(m, "seen")); string say = Together.Silent(m) ? L.T("Should always be on, but nothing comes.") : late ? seen == DateTime.MinValue ? L.T("Nothing came from it yet.") : L.F("Last seen {0}.", When(seen)) : Mine(m) && lv == 0 ? L.T("This machine. Nothing to do.") : Say(Report1.S(m, "head")); T(g, Name(m), Draw.fHead, Theme.Ink, new RectangleF(tr.X, y + 11 * S, tr.Width, 1)); T(g, say, Draw.fSmall, Theme.Sub, new RectangleF(tr.X, y + 32 * S, tr.Width, 1)); y += rh;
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
