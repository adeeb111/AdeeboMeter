// AdeeboMeter's window on Linux - the pages. Home is the Windows app's Home, stop for stop; the others show what the engine keeps.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace AdeeboMeter
{
    static partial class Win
    {
        static float Page(Graphics g, float x, float y, float w)
        {
            if (D.Trouble != "" && !Alone.Contains(Tab) && !(D.Trouble == "wait" && D.At != DateTime.MinValue)) return NoEngine(g, x, y, w);
            switch (Tab) { case "today": return Today(g, x, y, w); case "wrong": return Wrong(g, x, y, w); case "traffic": return Traffic(g, x, y, w); case "outages": return Outages(g, x, y, w); case "health": return Health(g, x, y, w); case "storage": return Storage(g, x, y, w); case "services": return Services(g, x, y, w); case "history": return Happened(g, x, y, w); case "toolbox": return Toolbox(g, x, y, w);
                case "sumnet": return Summary(g, x, y, w, "net"); case "sumpc": return Summary(g, x, y, w, "pc"); case "sumsec": return Summary(g, x, y, w, "sec"); case "break": return Broken(g, x, y, w); case "dest": return Destination(g, x, y, w); case "link": return WifiPage(g, x, y, w); case "hw": return Hardware(g, x, y, w); case "procs": return Running(g, x, y, w); case "log": return SysLog(g, x, y, w); case "apps": return AllApps(g, x, y, w); case "startup": return Startup(g, x, y, w); case "security": return Secure(g, x, y, w); case "conn": return Connections(g, x, y, w); default: return Settings(g, x, y, w); }
        }
        static string Num(double v, string f = "0") { return double.IsNaN(v) ? "-" : v.ToString(f, C); }
        static string Ms(double v) { return double.IsNaN(v) ? L.T("no answer") : v.ToString("0", C) + " ms"; }
        static string Pct(double v) { return double.IsNaN(v) ? "-" : v.ToString("0", C) + "%"; }
        static string Gb(double v) { return double.IsNaN(v) ? "-" : v >= 1000 ? (v / 1024).ToString("0.0", C) + " TB" : v < 1 ? (v * 1024).ToString("0", C) + " MB" : v.ToString(v < 10 ? "0.0" : "0", C) + " GB"; }
        static string Length(double min) { if (double.IsNaN(min)) return ""; if (min < 1) return L.T("under a minute"); long m = (long)Math.Round(min); return m < 60 ? m + " min" : m < 2880 ? m / 60 + " h" + (m % 60 > 0 ? " " + m % 60 + " min" : "") : L.F("{0} days", (m / 1440).ToString(C)); }
        static void Card(Graphics g, RectangleF r) { Kit.Box(g, r); }
        static void Bar(Graphics g, RectangleF r, double pct, int lv) { Theme.Fill(g, r, r.Height / 2, Theme.Track); if (double.IsNaN(pct)) return; float f = (float)Math.Max(0, Math.Min(1, pct / 100)); if (f > 0) { float fw = Math.Max(r.Height, r.Width * f); Theme.Fill(g, new RectangleF(L.IsRtl ? r.Right - fw : r.X, r.Y, fw, r.Height), r.Height / 2, lv == 1 || lv == 2 ? Theme.Lv(lv) : Theme.BlueLine); } }

        // no engine: what that means and the one line that helps
        static float NoEngine(Graphics g, float x, float y, float w)
        {
            string head, line, cmd = ""; switch (D.Trouble) { case "closed": head = "You may not ask AdeeboMeter yet."; line = "Add yourself to its group once, then sign out and in again."; cmd = "sudo usermod -aG adeebometer " + Environment.UserName; break; case "off": head = "AdeeboMeter's engine isn't running."; line = "It is the part that watches your network. Start it with this line in a terminal."; cmd = "sudo systemctl start adeebometer"; break; case "old": head = "AdeeboMeter's engine is older than this window."; line = "Install both again from the same package."; break; default: head = "Checking your connection..."; line = "Asking AdeeboMeter's engine."; break; }
            head = L.T(head); line = L.T(line); float iw = w - 262 * S, hh = Draw.Measure(head, Draw.fHero, (int)iw).Height, lh = Draw.Measure(line, Draw.fBody, (int)iw).Height; var r = new RectangleF(x, y, w, Math.Max(150 * S, 36 * S + hh + lh + (cmd == "" ? 0 : 66 * S))); Theme.Fill(g, r, 20 * S, Theme.Blue); var gr = Mir(new RectangleF(x + 26 * S, y + (r.Height - 118 * S) / 2, 182 * S, 118 * S), x, w); Theme.Gauge(g, gr, 3, Theme.OnBlue);
            float tx = L.IsRtl ? x + 24 * S : x + 238 * S, ty = y + 18 * S; Color soft = Kit.Mix(Theme.Blue, Theme.OnBlue, 0.86f); Tw(g, head, Draw.fHero, Theme.OnBlue, tx - 4 * S, ty, iw + 4 * S); ty += hh + 6 * S; Tw(g, line, Draw.fBody, soft, tx, ty, iw); ty += lh + 14 * S;
            if (cmd != "") { float cw = Math.Min(iw - 90 * S, g.MeasureString(cmd, Draw.fMono).Width + 24 * S); var cr = new RectangleF(tx, ty, cw, 34 * S); Theme.Fill(g, cr, 9 * S, Kit.Mix(Theme.Blue, Color.Black, 0.35f)); using (var b = new SolidBrush(Color.White)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) g.DrawString(cmd, Draw.fMono, b, new RectangleF(cr.X + 8 * S, cr.Y + 8 * S, cw - 12 * S, 20 * S), nf); string c = L.T("Copy"); var br = new RectangleF(cr.Right + 10 * S, ty, Mw(c, Draw.fBtn) + 26 * S, 34 * S); Theme.Fill(g, br, 9 * S, Kit.Mix(Theme.Blue, Theme.OnBlue, Hot(br) ? 0.3f : 0.18f)); T(g, c, Draw.fBtn, Theme.OnBlue, br.X, ty + (34 * S - Draw.fBtn.GetHeight()) / 2, br.Width, StringAlignment.Center); Act(br, c, () => Copy(cmd)); }
            return r.Bottom + 14 * S;
        }

        // ---------- Home
        static Color PlateLv(int lv) { return lv == 0 ? Theme.C("#5EF2B0") : lv == 1 ? Theme.C("#FCD34D") : Theme.C("#FF9A8D"); }
        static float Today(Graphics g, float x, float y, float w)
        {
            int lv = D.Lv("status.level"), pc = PcLevel(); string state = D.S("status.state"), head = D.S("status.verdict"); bool calm = state == "ok" && lv == 0; if (calm && head.StartsWith("All quiet", StringComparison.Ordinal)) head = L.T(pc == 1 || pc == 2 ? "All quiet." : "All quiet. Nothing needs you."); else head = Say.It(head);
            double net = D.N("status.measured.internet_ms"), jit = D.N("status.measured.jitter_ms"), loss = D.N("status.measured.loss_pct"); string line = double.IsNaN(net) ? "" : string.Join(L.IsRtl ? "، " : L.Code == "zh" ? "，" : ", ", new[] { L.F("{0} ms to the internet", Num(net)), double.IsNaN(jit) ? "" : L.F("wobbling {0} ms", Num(jit)), loss == 0 ? L.T("no drops") : double.IsNaN(loss) ? "" : L.F("{0}% lost", Num(loss)) }.Where(s => s != "")); if (calm && line != "") line = L.T("Calm") + ": " + line;
            float gw = w > 860 * S ? 214 * S : w > 720 * S ? 170 * S : w > 560 * S ? 150 * S : 0, ix = L.IsRtl ? x + 24 * S : x + 24 * S + gw, iw = w - 48 * S - gw; var f = Draw.Measure(head, Draw.fHero, 0).Width <= iw ? Draw.fHero : Draw.fBig; float hh = Draw.Measure(head, f, (int)iw).Height, lh = line == "" ? 0 : Draw.Measure(line, Draw.fBody, (int)iw).Height + 4 * S; var stops = Stops(pc); bool more = stops.Any(s => s[2] != ""); float th = (more ? 134 : 104) * S;
            var r = new RectangleF(x, y, w, 18 * S + hh + 4 * S + lh + 18 * S + th + 14 * S); Theme.Fill(g, r, 20 * S, Theme.Blue); if (gw > 0) Theme.Gauge(g, Mir(new RectangleF(x + 26 * S, y + (r.Height - gw * 0.55f) / 2, gw - 32 * S, gw * 0.55f), x, w), lv, Theme.OnBlue); Color soft = Kit.Mix(Theme.Blue, Theme.OnBlue, 0.86f);
            Tw(g, head, f, Theme.OnBlue, ix - (f == Draw.fHero ? 4 : 2) * S, y + 18 * S, iw + 4 * S); if (line != "") Tw(g, line, Draw.fBody, soft, ix, y + 22 * S + hh, iw); PaintStops(g, stops, ix, y + 18 * S + hh + 4 * S + lh + 18 * S, iw, th, soft); y = r.Bottom + 14 * S;
            // something feels wrong, and the checkup
            string a = L.T("Something feels wrong?"), b = L.T("Full checkup"); float bh = 52 * S, bw = Math.Max(170 * S, Mw(b, Draw.fBtn) + 48 * S); BigBtn(g, Mir(new RectangleF(x, y, w - bw - 12 * S, bh), x, w), a, "warn", true, () => Go("wrong")); BigBtn(g, Mir(new RectangleF(x + w - bw, y, bw, bh), x, w), b, "", false, () => { Go("wrong"); Checkup(); }); y += bh + 14 * S;
            return Rows(g, x, y, w, Sums());
        }
        static List<string[]> Stops(int pc)
        {
            int home = D.Lv("status.path.home_network.level"), prov = D.Lv("status.path.provider.level"), names = D.Lv("status.path.names.level"), web = D.Lv("status.path.internet.level"), o = new[] { prov, names, web }.Max(v => v == 3 ? -1 : v); if (o < 0) o = 3; string kind = D.S("status.network.kind"), gw = D.S("status.network.gateway"), state = D.S("status.state"); double sig = D.N("status.network.wifi_signal_pct"); bool wifi = kind == "Wi-Fi", cell = kind == "Mobile", none = gw == "" && !D.B("status.network.vpn");
            Func<int, string> word = v => v == 0 ? L.T("Fine") : v == 1 ? L.T("Slow") : v == 2 ? L.T("Problem") : L.T("not measured"); Func<string, string> why = p => Say.It(D.S("status.path." + p + ".says")); string worst = o == prov ? "provider" : o == names ? "names" : "internet"; bool dot = none || state == "no_router" && D.B("status.offline");
            return new List<string[]> { new[] { "This PC", pc == 0 ? L.T("Fine") : pc == 1 ? L.T("Worth a look") : pc == 2 ? L.T("Problem") : L.T("not yet"), "", pc.ToString(C), "laptop" },
                new[] { wifi ? "Wi-Fi" : cell ? "4G/5G" : "Connection", dot ? L.T("Not connected") : !wifi || double.IsNaN(sig) ? L.T("Connected") : L.T(sig >= 60 ? "Strong" : sig >= 40 ? "Fair" : "Weak"), "", dot ? "2" : wifi && sig < 40 ? "1" : "0", wifi ? "wifi" : cell ? "tower" : "switch" },
                new[] { "Router", dot ? L.T("not measured") : word(home), !dot && (home == 1 || home == 2) ? why("home_network") : "", (dot ? 3 : home).ToString(C), "cpe" }, new[] { "Internet", word(o), (o == 1 || o == 2) && !dot && home != 2 ? why(worst) : "", o.ToString(C), "internet" } };
        }
        static void PaintStops(Graphics g, List<string[]> stops, float x, float y, float w, float h, Color soft)
        {
            int n = stops.Count; float slot = w / n, box = 54 * S; Func<int, float> cx = i => x + (L.IsRtl ? n - 1 - i : i) * slot + slot / 2; for (int i = 0; i < n - 1; i++) { float a = Math.Min(cx(i), cx(i + 1)) + box / 2 + 11 * S, b = Math.Max(cx(i), cx(i + 1)) - box / 2 - 10 * S, cy = y + box / 2; using (var d = new SolidBrush(Kit.Mix(Theme.Blue, Theme.OnBlue, 0.45f))) for (float px = a; px < b; px += 7 * S) g.FillEllipse(d, px - 1.3f * S, cy - 1.3f * S, 2.6f * S, 2.6f * S); }
            for (int i = 0; i < n; i++)
            {
                var t = stops[i]; int lv = int.Parse(t[3], C); float c = cx(i); var br = new RectangleF(c - box / 2, y, box, box); Theme.Fill(g, br, 17 * S, Kit.Mix(Theme.Blue, Theme.OnBlue, 0.14f)); Theme.Stroke(g, RectangleF.Inflate(br, -S, -S), 16 * S, lv < 3 ? PlateLv(lv) : Kit.Mix(Theme.Blue, Theme.OnBlue, 0.4f), 2.2f * S); Glyphs.Draw(g, t[4], new RectangleF(c - 13 * S, y + box / 2 - 13 * S, 26 * S, 26 * S), Theme.OnBlue); float ly = y + box + 7 * S;
                T(g, L.T(t[0]), Draw.fSmall, soft, c - slot / 2, ly, slot, StringAlignment.Center); T(g, t[1], Draw.fTitle, Theme.OnBlue, c - slot / 2, ly + 16 * S, slot, StringAlignment.Center); if (t[2] != "") using (var sb = new SolidBrush(soft)) using (var two = Wrap()) { two.Alignment = StringAlignment.Center; two.FormatFlags |= StringFormatFlags.LineLimit; Draw.Str(g, t[2], Draw.fTiny, sb, new RectangleF(c - slot / 2 + 4 * S, ly + 38 * S, slot - 8 * S, 2 * Draw.fTiny.GetHeight() + 2), two); }
                Act(new RectangleF(c - slot / 2 + 3 * S, y, slot - 6 * S, h), L.T(t[0]), i == 0 ? (Action)(() => Go("health")) : () => Go("traffic"));
            }
        }
        static void BigBtn(Graphics g, RectangleF r, string text, string icon, bool dark, Action go)
        {
            Color bg = dark ? Theme.Dark ? Theme.BlueSoft : Theme.Ink : Theme.Card, ink = dark ? Theme.Dark ? Theme.Ink : Theme.Card : Theme.BlueText; Theme.Fill(g, r, Kit.CardRad, Hot(r) ? Kit.Mix(bg, dark && !Theme.Dark ? Theme.Card : Theme.Ink, 0.07f) : bg); var f = dark ? Draw.fHead : Draw.fBtn; float ic = icon == "" ? 0 : 30 * S, ar = dark ? 26 * S : 0, tw = Math.Min(Mw(text, f) + 2, r.Width - ic - ar - 20 * S), x0 = r.X + (r.Width - ic - tw - ar) / 2; Func<float, float, float> at = (o, wd) => L.IsRtl ? 2 * r.X + r.Width - (x0 + o) - wd : x0 + o;
            if (icon != "") Glyphs.Draw(g, icon, new RectangleF(at(0, 22 * S), r.Y + (r.Height - 22 * S) / 2, 22 * S, 22 * S), ink); T(g, text, f, ink, at(ic, tw), r.Y + (r.Height - f.GetHeight()) / 2, tw); if (dark) Go2(g, at(ic + tw + 8 * S, 12 * S) + 6 * S, r.Y + r.Height / 2, ink); Act(r, text, go); Ring(g, r, text, Kit.CardRad);
        }
        static void Go2(Graphics g, float x, float y, Color c) { float a = 4.5f * S, k = L.IsRtl ? -1 : 1; using (var p = new Pen(c, 1.8f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(p, new[] { new PointF(x - a / 2 * k, y - a), new PointF(x + a / 2 * k, y), new PointF(x - a / 2 * k, y + a) }); }

        sealed class Row { public int Lv; public string Icon, Head, Line; public Action Go; }
        static List<Row> Sums()
        {
            var l = new List<Row>(); int lv = D.Lv("status.level"); string s = D.S("status.state"); string net = lv == 0 ? "Your internet is working well." : lv == 1 ? "Your internet is a bit slow." : lv == 2 ? "Your internet has a problem." : "Checking your internet..."; double ms = D.N("status.measured.internet_ms");
            l.Add(new Row { Lv = lv, Icon = "world", Head = L.T(net), Line = L.T("My Internet") + "  ·  " + (lv == 0 ? L.T("It answers quickly and nothing gets lost.") : Say.It(D.S("status.verdict"))), Go = () => Go("traffic") });
            var w = Wrongs(); int pc = PcLevel(); l.Add(new Row { Lv = pc, Icon = "cpu", Head = pc == 0 ? L.T("Your PC is fine.") : pc == 3 ? L.T("Your PC hasn't been checked yet.") : w.Count == 1 ? L.T(pc == 2 ? "One thing on your PC needs fixing." : "Your PC is fine. One thing is worth a look.") : L.F(pc == 2 ? "{0} things on your PC need fixing." : "Your PC is fine. {0} things are worth a look.", w.Count.ToString(C)), Line = L.T("My PC") + (w.Count > 0 ? "  ·  " + Say.It(w[0].Item2) : ""), Go = () => Go(w.Count > 0 && D.Lv("health.level") != 1 && D.Lv("health.level") != 2 ? "services" : "health") });
            var t = Got("outages-today", () => Link.Tool("outages", new Dictionary<string, object> { { "when", "today" } })); double n = t == null ? double.NaN : (Now.Get(t, "count") as double? ?? double.NaN), min = t == null ? double.NaN : (Now.Get(t, "minutes_in_all") as double? ?? 0);
            l.Add(new Row { Lv = double.IsNaN(n) ? 3 : n > 0 ? 1 : 0, Icon = "time", Head = double.IsNaN(n) ? L.T("Checking...") : n == 0 ? L.T("No outage seen today.") : n == 1 ? L.T("The internet was out once today.") : L.F("The internet was out {0} times today.", Num(n)), Line = L.T("History") + (n > 0 ? "  ·  " + L.F("{0} in all", Length(min)) : ""), Go = () => Go("outages") }); return l;
        }
        static List<Tuple<int, string>> Wrongs() { return D.Ls("health.wrong").Concat(D.Ls("device.wrong")).Select(o => Tuple.Create((int)(Now.Get(o, "level") as double? ?? 1), Now.Get(o, "what") as string ?? "")).Where(t => t.Item2 != "").GroupBy(t => t.Item2).Select(q => q.First()).OrderByDescending(t => t.Item1).ToList(); }
        static float Rows(Graphics g, float x, float y, float w, List<Row> rows)
        {
            float rh = 54 * S; Card(g, new RectangleF(x, y, w, rows.Count * rh + 12 * S)); y += 6 * S; foreach (var r in rows)
            {
                var rr = new RectangleF(x + 6 * S, y, w - 12 * S, rh); if (r.Go != null && Hot(rr)) Theme.Fill(g, rr, 12 * S, Theme.RowHot); var ir = Mir(new RectangleF(x + 18 * S, y + 8 * S, 38 * S, 38 * S), x, w); Theme.Fill(g, ir, Kit.RBtn * S, r.Lv == 1 || r.Lv == 2 ? Theme.LvSoft(r.Lv) : Theme.Soft); Ico(g, r.Icon, RectangleF.Inflate(ir, -10 * S, -10 * S), r.Lv < 3 ? Theme.Lv(r.Lv) : Theme.Muted);
                var tr = Mir(new RectangleF(x + 72 * S, 0, w - 140 * S, 1), x, w); bool two = !string.IsNullOrEmpty(r.Line); T(g, r.Head, Draw.fHead, Theme.Ink, tr.X, y + (two ? 8 * S : (rh - Draw.fHead.GetHeight()) / 2), tr.Width); if (two) T(g, r.Line, Draw.fSmall, Theme.Sub, tr.X, y + 27 * S, tr.Width);
                if (r.Go != null) { var gr = Mir(new RectangleF(x + w - 34 * S, y + rh / 2, 12 * S, 1), x, w); if (r.Lv == 0) Kit.Icon(g, "check", Mir(new RectangleF(x + w - 62 * S, y + rh / 2 - 8 * S, 16 * S, 16 * S), x, w), Theme.Lv(0)); Go2(g, gr.X + 6 * S, y + rh / 2, Theme.Muted); Act(rr, r.Head, r.Go); Ring(g, rr, r.Head, 12 * S); } y += rh;
            }
            return y + 20 * S;
        }

        // ---------- an answer asked for off the paint and kept: asked again after a minute, or when something new happened
        sealed class Kept { public object V; public DateTime At; public double Ev; public bool Busy; }
        static readonly Dictionary<string, Kept> kept = new Dictionary<string, Kept>();
        static Dictionary<string, object> Got(string key, Func<Dictionary<string, object>> ask) { return Got<Dictionary<string, object>>(key, ask); }
        static X Got<X>(string key, Func<X> ask, double old = 60) where X : class
        {
            double ev = D.N("last_event"); lock (kept)
            {
                Kept k; if (!kept.TryGetValue(key, out k)) kept[key] = k = new Kept(); if (!k.Busy && ((DateTime.UtcNow - k.At).TotalSeconds > old || ev != k.Ev && (DateTime.UtcNow - k.At).TotalSeconds > 3))
                { k.Busy = true; k.Ev = ev; ThreadPool.QueueUserWorkItem(delegate { X v = null; try { v = ask(); } catch (Exception e) { Program.Log(e.ToString()); } lock (kept) { if (v != null) k.V = v; k.At = DateTime.UtcNow; k.Busy = false; } Repaint(); }); }
                return k.V as X;
            }
        }

        // ---------- My Internet
        static float Traffic(Graphics g, float x, float y, float w)
        {
            double down = D.N("status.measured.download_mbps"), up = D.N("status.measured.upload_mbps"), gw = D.N("status.measured.router_ms"), net = D.N("status.measured.internet_ms"); double[] dr = D.Row("live.down"), ur = D.Row("live.up"), rr = D.Row("live.router"), nr = D.Row("live.internet"); int n = w > 640 * S ? 4 : 2; float cw = (w - (n - 1) * 12 * S) / n, ch = 104 * S; int i = 0;
            Action<string, string, string, double[], Color, int> tile = (name, num, unit, row, col, lv) =>
            {
                var r = Mir(new RectangleF(x + i % n * (cw + 12 * S), y + i / n * (ch + 12 * S), cw, ch), x, w); i++; Card(g, r); Draw.LvDot(g, lv, L.IsRtl ? r.Right - 22 * S : r.X + 14 * S, r.Y + 15 * S, 8 * S, 8 * S); var tr = Mir(new RectangleF(r.X + 28 * S, 0, cw - 40 * S, 1), r.X, cw); T(g, L.T(name), Draw.fSmall, Theme.Sub, tr.X, r.Y + 10 * S, tr.Width);
                float nw = Mw(num, Draw.fCardNum), uw = Mw(unit, Draw.fSmall), nx = L.IsRtl ? r.Right - 12 * S - nw - uw : r.X + 12 * S; using (var b = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) g.DrawString(num, Draw.fCardNum, b, nx, r.Y + 28 * S); using (var b = new SolidBrush(Theme.Sub)) g.DrawString(unit, Draw.fSmall, b, nx + nw - 4 * S, r.Y + 28 * S + Kit.Drop(Draw.fCardNum, Draw.fSmall)); Theme.Spark(g, row, new RectangleF(r.X + 14 * S, r.Bottom - 34 * S, cw - 28 * S, 24 * S), col, 0, true);
            };
            Func<double, string> mb = v => double.IsNaN(v) ? "-" : v.ToString(v < 10 ? "0.0" : "0", C); int hl = D.Lv("status.path.home_network.level"), pl = D.Lv("status.path.provider.level"); tile("Download", mb(down), " Mb/s", dr, Theme.BlueLine, 0); tile("Upload", mb(up), " Mb/s", ur, Theme.Series(1), 0); tile("Your router", double.IsNaN(gw) ? "-" : Num(gw, gw < 10 ? "0.#" : "0"), " ms", rr, Theme.BlueLine, hl); tile("The internet", double.IsNaN(net) ? "-" : Num(net), " ms", nr, Theme.Series(1), pl); y += (i + n - 1) / n * (ch + 12 * S);
            y = Chart(g, x, y, w, "Network delay", " ms", new[] { "Your router", "The internet" }, new[] { rr, nr }, new[] { Theme.BlueLine, Theme.Series(1) }, new[] { D.N("live.router_every"), D.N("live.internet_every") }, 10); y = Chart(g, x, y, w, "Internet traffic", " Mb/s", new[] { "Download", "Upload" }, new[] { dr, ur }, new[] { Theme.BlueLine, Theme.Series(1) }, new[] { 1.0, 1.0 }, 1);
            var f = new List<string[]>(); string kind = D.S("status.network.kind"), ssid = D.S("status.network.wifi_name"), ad = D.S("status.network.adapter"); double sig = D.N("status.network.wifi_signal_pct"), loss = D.N("status.measured.loss_pct"), dns = D.N("status.measured.dns_ms"); f.Add(new[] { "Connection", kind + (ad != "" ? "  (" + ad + ")" : "") }); if (ssid != "") f.Add(new[] { "Wi-Fi", ssid }); if (!double.IsNaN(sig)) f.Add(new[] { "Wi-Fi signal", Pct(sig), "bar", Num(sig), sig < 40 ? "1" : "0" });
            string ip = Got<string>("ip-" + ad, () => MyIp(ad)); if (!string.IsNullOrEmpty(ip)) f.Add(new[] { "Address", ip }); if (D.S("status.network.gateway") != "") f.Add(new[] { "Router", D.S("status.network.gateway") }); if (D.S("status.network.dns_server") != "") f.Add(new[] { "DNS server", D.S("status.network.dns_server") + (double.IsNaN(dns) ? "" : "  ·  " + Ms(dns)) }); f.Add(new[] { "Loss", Pct(loss) }); f.Add(new[] { "VPN", L.T(D.B("status.network.vpn") ? "on" : "off") }); return Facts(g, x, y, w, "Connection", f);
        }
        static string MyIp(string ad) { try { foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) if (n.Name == ad) return string.Join("  ", n.GetIPProperties().UnicastAddresses.Where(a => !a.Address.IsIPv6LinkLocal).OrderBy(a => a.Address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Take(2).Select(a => a.Address.ToString())); } catch (NetworkInformationException) { } return ""; }
        // lines over time: each its own step, the newest at the right edge
        static float Chart(Graphics g, float x, float y, float w, string name, string unit, string[] who, double[][] v, Color[] col, double[] step, double least)
        {
            float h = 176 * S; var r = new RectangleF(x, y, w, h); Card(g, r); T(g, L.T(name), Draw.fHead, Theme.Ink, x + 16 * S, y + 12 * S, w - 32 * S); float kx = L.IsRtl ? x + 16 * S : x + w - 16 * S; for (int i = who.Length - 1; i >= 0; i--) { string t = L.T(who[i]); float tw = Mw(t, Draw.fSmall); if (L.IsRtl) { using (var b = new SolidBrush(col[i])) g.FillEllipse(b, kx, y + 18 * S, 8 * S, 8 * S); T(g, t, Draw.fSmall, Theme.Sub, kx + 11 * S, y + 13 * S, tw + 4); kx += tw + 26 * S; } else { kx -= tw; T(g, t, Draw.fSmall, Theme.Sub, kx, y + 13 * S, tw + 4); kx -= 12 * S; using (var b = new SolidBrush(col[i])) g.FillEllipse(b, kx, y + 18 * S, 8 * S, 8 * S); kx -= 14 * S; } }
            var p = new RectangleF(x + 62 * S, y + 46 * S, w - 80 * S, h - 76 * S); double top = least; foreach (var a in v) foreach (var q in a) if (!double.IsNaN(q) && q * 1.1 > top) top = q * 1.1; double nice = 1; foreach (var t in new[] { 1.0, 2, 5, 10, 20, 30, 50, 100, 200, 300, 500, 1000, 2000, 5000, 10000 }) if (top <= t) { nice = t; break; } else nice = top; const double span = 240;
            using (var grid = new Pen(Theme.Line2)) using (var m = new SolidBrush(Theme.Muted)) using (var far = new StringFormat { Alignment = StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap }) { foreach (var q in new[] { 0.0, 0.5, 1 }) { float gy = p.Bottom - (float)q * p.Height; g.DrawLine(grid, p.X, gy, p.Right, gy); if (q > 0) g.DrawString((nice * q).ToString("0.#", C) + (q == 1 ? unit : ""), Draw.fTiny, m, new RectangleF(x, gy - 8 * S, 58 * S, 18 * S), far); } for (int s = 0; s <= 4; s++) { string t = s == 4 ? L.T("now") : "-" + (4 - s) + " min"; float tw = Mw(t, Draw.fTiny), tx = p.X + p.Width * s / 4; g.DrawString(t, Draw.fTiny, m, Math.Max(p.X - 4 * S, Math.Min(p.Right - tw + 4 * S, tx - tw / 2)), p.Bottom + 7 * S); } }
            var keep = g.Save(); g.IntersectClip(RectangleF.Inflate(p, 1, 2 * S)); for (int i = 0; i < v.Length; i++)
            {
                double st = Math.Max(0.5, double.IsNaN(step[i]) ? 1 : step[i]); int n = v[i].Length; var run = new List<PointF>(); Action flush = () => { if (run.Count > 1) { var poly = new List<PointF>(run) { new PointF(run[run.Count - 1].X, p.Bottom), new PointF(run[0].X, p.Bottom) }; using (var b = new SolidBrush(Color.FromArgb(Theme.Dark ? 34 : 22, col[i]))) g.FillPolygon(b, poly.ToArray()); using (var pen = new Pen(col[i], 1.7f * S) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLines(pen, run.ToArray()); } else if (run.Count == 1) using (var b = new SolidBrush(col[i])) g.FillEllipse(b, run[0].X - 1.5f * S, run[0].Y - 1.5f * S, 3 * S, 3 * S); run.Clear(); };
                for (int k = 0; k < n; k++) { double ago = (n - 1 - k) * st; if (ago > span + st) continue; float px = p.Right - (float)(ago / span) * p.Width; if (double.IsNaN(v[i][k])) { flush(); using (var b = new SolidBrush(Theme.Red)) g.FillEllipse(b, px - 1.5f * S, p.Bottom - 4 * S, 3 * S, 3 * S); continue; } run.Add(new PointF(px, p.Bottom - (float)(Math.Min(v[i][k], nice) / nice) * p.Height)); } flush();
            }
            g.Restore(keep); return r.Bottom + 12 * S;
        }
        // a card of names and what they are: { name, value [, "bar", percent, level] }
        static float Facts(Graphics g, float x, float y, float w, string title, List<string[]> f)
        {
            float rh = 32 * S; var r = new RectangleF(x, y, w, 44 * S + f.Count * rh + 8 * S); Card(g, r); T(g, L.T(title), Draw.fHead, Theme.Ink, x + 16 * S, y + 12 * S, w - 32 * S); y += 44 * S; float nw = Math.Min(w * 0.4f, 220 * S);
            for (int i = 0; i < f.Count; i++) { if (i > 0) using (var p = new Pen(Theme.Line2)) g.DrawLine(p, x + 16 * S, y, x + w - 16 * S, y); var a = Mir(new RectangleF(x + 16 * S, 0, nw, 1), x, w); T(g, L.T(f[i][0]), Draw.fBody, Theme.Sub, a.X, y + 7 * S, a.Width); bool bar = f[i].Length > 3; a = Mir(new RectangleF(x + 24 * S + nw, 0, bar ? 64 * S : w - nw - 44 * S, 1), x, w); T(g, f[i][1], Draw.fBodyB, Theme.Ink, a.X, y + 7 * S + Kit.Drop(Draw.fBody, Draw.fBodyB), a.Width); if (bar) Bar(g, Mir(new RectangleF(x + 92 * S + nw, y + 12 * S, Math.Min(220 * S, w - nw - 112 * S), 8 * S), x, w), double.Parse(f[i][3], C), int.Parse(f[i][4], C)); y += rh; } return r.Bottom + 12 * S;
        }
        static string span = "today";
        static DateTime When(object d, string k) { DateTime t; return DateTime.TryParseExact(Now.Get(d, k) as string ?? "", "yyyy-MM-dd HH:mm:ss", C, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
        static string Cause(string c) { return L.T(c == "router" ? "Your router, not the line" : c == "line" ? "The line, not your router" : c == "vpn" ? "Maybe the VPN; your router was fine" : c == "blocked" ? "Something blocked it; your router was fine" : c == "sign_in" ? "The network wanted a sign-in" : "The cause isn't known"); }
        static float Outages(Graphics g, float x, float y, float w)
        {
            y = Pills(g, x, y, w, new[] { new[] { "last_night", L.T("Last night") }, new[] { "today", L.T("Today") }, new[] { "yesterday", L.T("Yesterday") }, new[] { "week", L.T("Last 7 days") } }, span, s => { span = s; Repaint(); }); string sp = span; var d = Got("outages-" + sp, () => Link.Tool("outages", new Dictionary<string, object> { { "when", sp } })); if (d == null) { T(g, L.T("Checking..."), Draw.fBody, Theme.Muted, x, y, w); return y + 40 * S; }
            var l = (Now.Get(d, "outages") as List<object> ?? new List<object>()); int n = l.Count; double all = Now.Get(d, "minutes_in_all") as double? ?? 0, seen = Now.Get(d, "watched_minutes") as double? ?? 0; DateTime a = When(d, "from"), b = When(d, "to"); string head = seen <= 0 && n == 0 ? L.T("Nothing was watched in that time.") : n == 0 ? L.T("No outage seen.") : (n == 1 ? L.T("The internet was out once.") : L.F("The internet was out {0} times.", n.ToString(C))) + "  " + L.F("{0} in all", Length(all)) + ".";
            var r = new RectangleF(x, y, w, 128 * S); Card(g, r); Draw.LvDot(g, n > 0 ? 2 : seen <= 0 ? 3 : 0, L.IsRtl ? x + w - 28 * S : x + 16 * S, y + 19 * S, 12 * S, 12 * S); var hr = Mir(new RectangleF(x + 36 * S, 0, w - 52 * S, 1), x, w); T(g, head, Draw.fTitle, Theme.Ink, hr.X, y + 13 * S, hr.Width);
            // the time as one bar: green watched, red out, grey not watched
            if (b > a) { var p = new RectangleF(x + 18 * S, y + 52 * S, w - 36 * S, 26 * S); Func<DateTime, float> X = t => p.X + (float)Math.Max(0, Math.Min(1, (t - a).TotalSeconds / (b - a).TotalSeconds)) * p.Width; var st = g.Save(); using (var c = Theme.Round(p, 7 * S)) g.SetClip(c, CombineMode.Intersect); Theme.Fill(g, p, 1, Kit.Mix(Theme.Card, Theme.Lv(0), 0.55f)); foreach (var o in Now.Get(d, "not_watched") as List<object> ?? new List<object>()) { float s0 = X(When(o, "from")), s1 = X(When(o, "to")); using (var q = new SolidBrush(Theme.Track)) g.FillRectangle(q, s0, p.Y, Math.Max(1, s1 - s0), p.Height); } foreach (var o in l) { DateTime f = When(o, "start"), e = When(o, "end"); if (f == DateTime.MinValue) continue; if (e == DateTime.MinValue) e = b; float s0 = X(f), s1 = X(e); using (var q = new SolidBrush(Theme.Lv(2))) g.FillRectangle(q, s0, p.Y, Math.Max(3 * S, s1 - s0), p.Height); } g.Restore(st);
                bool days = (b - a).TotalDays > 2; for (int i = 0; i <= 4; i++) { var t = a.AddSeconds((b - a).TotalSeconds * i / 4); string s = t.ToString(days ? "MM-dd" : "HH:mm", C); float tw = Mw(s, Draw.fTiny); using (var q = new SolidBrush(Theme.Muted)) g.DrawString(s, Draw.fTiny, q, Math.Max(p.X - 3 * S, Math.Min(p.Right - tw + 3 * S, p.X + p.Width * i / 4 - tw / 2)), p.Bottom + 6 * S); } float kx = x + 18 * S; foreach (var k in new[] { Tuple.Create("watched", Kit.Mix(Theme.Card, Theme.Lv(0), 0.55f)), Tuple.Create("out", Theme.Lv(2)), Tuple.Create("not watched", Theme.Track) }) { string s = L.T(k.Item1); Theme.Fill(g, new RectangleF(kx, y + 106 * S, 10 * S, 10 * S), 3 * S, k.Item2); float tw = Mw(s, Draw.fTiny); using (var q = new SolidBrush(Theme.Muted)) g.DrawString(s, Draw.fTiny, q, kx + 13 * S, y + 102 * S); kx += tw + 28 * S; } }
            y = r.Bottom + 12 * S; if (n > 0) { var rows = l.AsEnumerable().Reverse().Take(60).Select(o => { DateTime f = When(o, "start"), e = When(o, "end"); bool on = Now.Get(o, "ongoing") as bool? ?? false; string c = Now.Get(o, "cause") as string ?? "", t = Now.Get(o, "then") as string ?? ""; return new Row { Lv = 2, Icon = c == "router" ? "g:cpe" : c == "line" ? "world" : "time", Head = (f == DateTime.MinValue ? "?" : Day(f) + " " + f.ToString("HH:mm", C)) + " - " + (on ? L.T("now") : e == DateTime.MinValue ? "?" : e.ToString("HH:mm", C)) + (on ? "" : "   " + Length(Now.Get(o, "minutes") as double? ?? double.NaN)), Line = Cause(c) + (t != "" ? "  ·  " + L.F("then: {0}", Cause(t)) : "") }; }).ToList(); y = Rows(g, x, y, w, rows); }
            if (Now.Get(d, "clock_known") as bool? == false) y += Tw(g, L.T("The clock of this PC isn't set by a time server yet, so times can be off."), Draw.fSmall, Theme.Muted, x, y, w) + 8 * S; return y;
        }
        static string Day(DateTime t) { return t.Date == DateTime.Today ? L.T("Today") : t.Date == DateTime.Today.AddDays(-1) ? L.T("Yesterday") : t.ToString("yyyy-MM-dd", C); }

        // ---------- My PC
        static float Notes(Graphics g, float x, float y, float w, IEnumerable<Tuple<int, string>> l) { var rows = l.Select(t => new Row { Lv = t.Item1, Icon = "warn", Head = Say.It(t.Item2) }).ToList(); foreach (var r in rows) r.Icon = "g:warn"; return rows.Count == 0 ? y : Rows(g, x, y, w, rows) - 8 * S; }
        static float Health(Graphics g, float x, float y, float w)
        {
            y = Notes(g, x, y, w, D.Ls("health.wrong").Select(o => Tuple.Create((int)(Now.Get(o, "level") as double? ?? 1), Now.Get(o, "what") as string ?? ""))); double cpu = D.N("health.cpu_pct"), mem = D.N("health.memory_pct"), free = D.N("health.memory_free_mb"), disk = D.N("health.disk_free_gb"), heat = D.N("health.heat_c"), up = D.N("health.up_hours"); var root = D.Ls("device.storage").FirstOrDefault(o => Now.Get(o, "mount") as string == "/"); double used = Now.Get(root, "used_pct") as double? ?? double.NaN; int n = w > 640 * S ? 2 : 1; float cw = (w - (n - 1) * 12 * S) / n, ch = 100 * S; int i = 0;
            Action<string, string, string, string, double, int> card = (icon, name, num, sub, pct, lv) => { var r = Mir(new RectangleF(x + i % n * (cw + 12 * S), y + i / n * (ch + 12 * S), cw, ch), x, w); i++; Card(g, r); var ic = Mir(new RectangleF(r.X + 16 * S, r.Y + 16 * S, 38 * S, 38 * S), r.X, cw); Theme.Fill(g, ic, Kit.RBtn * S, lv == 1 || lv == 2 ? Theme.LvSoft(lv) : Theme.Soft); Glyphs.Draw(g, icon, RectangleF.Inflate(ic, -9 * S, -9 * S), lv == 1 || lv == 2 ? Theme.Lv(lv) : Theme.BlueLine); float vw = Mw(num, Draw.fBig); var tr = Mir(new RectangleF(r.X + 66 * S, 0, cw - 86 * S - vw, 1), r.X, cw); T(g, L.T(name), Draw.fHead, Theme.Ink, tr.X, r.Y + 16 * S, tr.Width); if (sub != "") T(g, sub, Draw.fSmall, Theme.Sub, tr.X, r.Y + 35 * S, tr.Width); var vr = Mir(new RectangleF(r.Right - 16 * S - vw, 0, vw + 4, 1), r.X, cw); T(g, num, Draw.fBig, lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink, vr.X, r.Y + 20 * S, vr.Width); Bar(g, new RectangleF(r.X + 16 * S, r.Bottom - 26 * S, cw - 32 * S, 9 * S), pct, lv); };
            Func<string, int> bad = k => D.Ls("health.wrong").Select(o => Now.Get(o, "what") as string ?? "").Any(s => s.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) ? Math.Max(1, D.Lv("health.level")) : 0; card("chip", "Processor", Pct(cpu), "", cpu, 0); card("ram", "Memory", Pct(mem), double.IsNaN(free) ? "" : L.F("{0} free", Gb(free / 1024)), mem, bad("memory")); card("disk", "Disk", Pct(used), double.IsNaN(disk) ? "" : L.F("{0} free", Gb(disk)), used, bad("disk")); if (!double.IsNaN(heat)) card("thermo", "Heat", Num(heat) + " °C", "", heat, bad("hot")); y += (i + n - 1) / n * (ch + 12 * S);
            var f = new List<string[]>(); if (D.S("health.model") != "") f.Add(new[] { "Model", D.S("health.model") }); if (!double.IsNaN(up)) f.Add(new[] { "Running for", Length(up * 60) }); var lo = Now.Get(D.All, "health.power.low_voltage_now") as bool?; if (lo != null) f.Add(new[] { "Power supply", L.T(lo == true ? "too weak right now" : D.B("health.power.low_voltage_since_start") ? "was too weak at times" : "steady") }); if (D.S("device.started.kernel") != "") f.Add(new[] { "Linux kernel", D.S("device.started.kernel") }); string why = D.S("device.started.why"); if (why != "") f.Add(new[] { "Last start", (D.S("device.started.at").Length > 15 ? D.S("device.started.at").Substring(0, 16) + "  ·  " : "") + Say.It(why) }); return f.Count == 0 ? y : Facts(g, x, y, w, "This PC", f);
        }
        static float Storage(Graphics g, float x, float y, float w)
        {
            y = Notes(g, x, y, w, Wrongs().Where(t => D.Ls("device.storage").Any(o => t.Item2.StartsWith("The disk at " + (Now.Get(o, "mount") as string) + " ", StringComparison.Ordinal)) || t.Item2.StartsWith("The disk ", StringComparison.Ordinal) || t.Item2.StartsWith("The built-in storage", StringComparison.Ordinal))); var l = D.Ls("device.storage"); if (l.Count == 0) { T(g, L.T("The drives haven't been read yet: that takes a minute after the start."), Draw.fBody, Theme.Muted, x, y + 8 * S, w); return y + 44 * S; }
            foreach (var o in l.OrderBy(o => (Now.Get(o, "read_only") as bool? ?? false) ? 1 : 0).ThenByDescending(o => Now.Get(o, "size_gb") as double? ?? 0))
            {
                double used = Now.Get(o, "used_pct") as double? ?? double.NaN, days = Now.Get(o, "full_in_days") as double? ?? double.NaN; int lv = (int)(Now.Get(o, "level") as double? ?? 0); bool ro = Now.Get(o, "read_only") as bool? ?? false; var r = new RectangleF(x, y, w, 86 * S); Card(g, r); var ic = Mir(new RectangleF(x + 16 * S, y + 14 * S, 38 * S, 38 * S), x, w); Theme.Fill(g, ic, Kit.RBtn * S, lv == 1 || lv == 2 ? Theme.LvSoft(lv) : Theme.Soft); Glyphs.Draw(g, "disk", RectangleF.Inflate(ic, -9 * S, -9 * S), lv == 1 || lv == 2 ? Theme.Lv(lv) : Theme.BlueLine); string v = Pct(used); float vw = Mw(v, Draw.fBig); var tr = Mir(new RectangleF(x + 66 * S, 0, w - 90 * S - vw, 1), x, w);
                T(g, Now.Get(o, "mount") as string ?? "", Draw.fHead, Theme.Ink, tr.X, y + 13 * S, tr.Width); T(g, string.Format(L.T("{0} free of {1}"), Gb(Now.Get(o, "free_gb") as double? ?? double.NaN), Gb(Now.Get(o, "size_gb") as double? ?? double.NaN)) + "  ·  " + (Now.Get(o, "type") as string ?? "") + (ro ? "  ·  " + L.T("read only") : "") + (double.IsNaN(days) ? "" : "  ·  " + L.F("full in about {0} days", Num(days))), Draw.fSmall, Theme.Sub, tr.X, y + 32 * S, tr.Width); var vr = Mir(new RectangleF(x + w - 16 * S - vw, 0, vw + 4, 1), x, w); T(g, v, Draw.fBig, lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink, vr.X, y + 18 * S, vr.Width); Bar(g, new RectangleF(x + 16 * S, r.Bottom - 22 * S, w - 32 * S, 9 * S), used, lv); y = r.Bottom + 10 * S;
            }
            return y;
        }
        static float Services(Graphics g, float x, float y, float w)
        {
            var bad = D.Ls("device.services.failed").Select(o => Tuple.Create(o, "failed")).Concat(D.Ls("device.services.restarting").Select(o => Tuple.Create(o, "keeps starting again"))).ToList(); bool known = D.B("device.services.known"); var rows = new List<Row>(); if (!known) rows.Add(new Row { Lv = 3, Icon = "g:settings", Head = L.T("Services can't be read here.") }); else if (bad.Count == 0) rows.Add(new Row { Lv = 0, Icon = "g:settings", Head = L.T("Every service works."), Line = L.F("{0} watched", Num(D.N("device.services.watched"))) });
            foreach (var b in bad) rows.Add(new Row { Lv = 2, Icon = "g:settings", Head = (Now.Get(b.Item1, "name") as string ?? "") + "  " + L.T(b.Item2), Line = Now.Get(b.Item1, "service") as string ?? "" }); y = Rows(g, x, y, w, rows) - 8 * S;
            double wait = D.N("device.updates.waiting"), sec = D.N("device.updates.security"), held = D.N("device.updates.kept_back"), age = D.N("device.updates.list_age_days"); if (!D.B("device.updates.known")) return Rows(g, x, y, w, new List<Row> { new Row { Lv = 3, Icon = "g:shield", Head = L.T("Updates can't be read here."), Line = L.T("That works where apt is used: Debian, Ubuntu, Raspberry Pi OS.") } });
            var u = new List<Row> { new Row { Lv = sec > 0 ? 1 : 0, Icon = "shield", Head = sec > 0 ? sec == 1 ? L.T("One security update is waiting.") : L.F("{0} security updates are waiting.", Num(sec)) : wait > 0 ? L.F("{0} updates are waiting, none for security.", Num(wait)) : L.T("Everything is up to date."), Line = sec > 0 ? L.F("{0} updates in all", Num(wait)) + (held > 0 ? "  ·  " + L.F("{0} kept back", Num(held)) : "") : age > 14 ? L.F("The list of updates is {0} days old.", Num(age)) : "" } }; if (D.B("device.updates.restart_needed")) u.Add(new Row { Lv = 1, Icon = "g:bolt", Head = L.T("A restart is needed."), Line = Say.It(D.S("device.updates.restart_why")) }); return Rows(g, x, y, w, u);
        }

        // ---------- History
        static string kindOf = "all";
        static float Happened(Graphics g, float x, float y, float w)
        {
            y = Pills(g, x, y, w, new[] { new[] { "all", L.T("Everything") }, new[] { "net", L.T("Internet") }, new[] { "pc", L.T("This PC") }, new[] { "bad", L.T("Problems") } }, kindOf, s => { kindOf = s; Repaint(); });
            var ev = Got<List<object>>("events", () => { var r = new List<object>(); double at = Math.Max(0, D.N("last_event") - 400); if (double.IsNaN(at)) at = 0; for (int i = 0; i < 6; i++) { var d = Link.Tool("events_since", new Dictionary<string, object> { { "after", at } }); if (d == null) return i == 0 ? null : r; var l = Now.Get(d, "events") as List<object> ?? new List<object>(); r.AddRange(l); at = Now.Get(d, "ask_next_with_after") as double? ?? 0; if (l.Count == 0 || !(Now.Get(d, "more_waiting") as bool? ?? false)) break; } return r; }); if (ev == null) { T(g, L.T("Checking..."), Draw.fBody, Theme.Muted, x, y, w); return y + 40 * S; }
            var pc = new HashSet<string> { "power", "hardware", "service", "storage", "updates", "restart" }; var show = ev.AsEnumerable().Reverse().Where(e => { string k = Now.Get(e, "kind") as string ?? ""; if (k == "cause") return false;   /* the engine's own note for the outages page */ int lv = (int)(Now.Get(e, "level") as double? ?? 3); return kindOf == "all" || kindOf == "bad" && (lv == 1 || lv == 2) || kindOf == "pc" && pc.Contains(k) || kindOf == "net" && !pc.Contains(k); }).ToList(); if (show.Count == 0) { Kit.Empty(g, x, y, w, "time", "time", "Nothing here yet", "What changes on your network and this PC is listed here.", null); return y + 130 * S; }
            foreach (var day in show.GroupBy(e => When(e, "time").Date))
            {
                T(g, Day(day.Key), Draw.fHead, Theme.Ink, x + 2 * S, y + 4 * S, w); y += 30 * S; var l = day.ToList(); var hs = l.Select(e => Math.Max(20 * S, Draw.Measure(Say.It(Now.Get(e, "what") as string ?? ""), (Now.Get(e, "level") as double? ?? 3) == 2 ? Draw.fBodyB : Draw.fBody, (int)(w - 112 * S)).Height) + 12 * S).ToList(); Card(g, new RectangleF(x, y, w, hs.Sum() + 8 * S)); y += 4 * S;
                for (int i = 0; i < l.Count; i++) { var e = l[i]; if (y + oy < view.Bottom && y + hs[i] + oy > view.Y) { int lv = (int)(Now.Get(e, "level") as double? ?? 3); if (i > 0) using (var p = new Pen(Theme.Line2)) g.DrawLine(p, x + 14 * S, y, x + w - 14 * S, y); string t = When(e, "time").ToString("HH:mm", C) + (Now.Get(e, "time_known") as bool? == false ? "?" : ""); var a = Mir(new RectangleF(x + 14 * S, 0, 54 * S, 1), x, w); T(g, t, Draw.fSmall, Theme.Muted, a.X, y + 7 * S, a.Width); Draw.LvDot(g, lv, L.IsRtl ? x + w - 82 * S : x + 72 * S, y + 11 * S, 10 * S, 10 * S); a = Mir(new RectangleF(x + 94 * S, 0, w - 112 * S, 1), x, w); Tw(g, Say.It(Now.Get(e, "what") as string ?? ""), lv == 2 ? Draw.fBodyB : Draw.fBody, lv == 2 ? Theme.LvText(2) : Theme.Ink, a.X, y + 6 * S + (lv == 2 ? Kit.Drop(Draw.fBody, Draw.fBodyB) : 0), a.Width); } y += hs[i]; } y += 14 * S;
            }
            return y;
        }

        // ---------- Settings
        static float Settings(Graphics g, float x, float y, float w)
        {
            Action<string, float> head = (t, h) => T(g, L.T(t), Draw.fHead, Theme.Ink, x + 2 * S, h, w); head("Theme", y); y += 28 * S; var th = new List<string[]> { new[] { "-1", L.T("As the system") }, new[] { "0", L.T("Light") }, new[] { "1", L.T("Dark") } }; for (int i = 0; i < Theme.PaletteNames.Length; i++) th.Add(new[] { (i + 2).ToString(C), L.T(Theme.PaletteNames[i]) }); y = Pills(g, x, y, w, th.ToArray(), Cfg.Theme.ToString(C), s => { Cfg.Theme = int.Parse(s, C); Cfg.Save(); Look(); ThemeChanged(); Repaint(); }) + 8 * S;
            head("Size", y); y += 28 * S; y = Pills(g, x, y, w, new[] { 80, 90, 100, 110, 125, 150, 175 }.Select(z => new[] { z.ToString(C), z + "%" }).ToArray(), Cfg.Zoom.ToString(C), s => Zoom(int.Parse(s, C))) + 8 * S; head("Text", y); y += 28 * S; y = Pills(g, x, y, w, new[] { new[] { "brand", "AdeeboMeter" }, new[] { "reading", L.T("Easy to read") } }, Cfg.TextFont, s => { Cfg.TextFont = s; Cfg.Save(); Draw.UseLanguageFonts(); Draw.ClearMeasured(); Repaint(); }) + 8 * S;
            head("Language", y); y += 28 * S; y = Pills(g, x, y, w, L.Languages, L.Code, s => { Cfg.Lang = s; Cfg.Save(); L.Use(s); Draw.UseLanguageFonts(); Draw.ClearMeasured(); Repaint(); }) + 8 * S; var f = new List<string[]> { new[] { "This window", Program.Version }, new[] { "Engine", D.S("status.app") == "" ? "-" : D.S("status.app").Replace("AdeeboMeter ", "") }, new[] { "The engine's settings", "/etc/adeebometer.conf" }, new[] { "History", L.T("kept a year, on this PC only") } }; return Facts(g, x, y, w, "About", f);
        }
    }
}
namespace AdeeboMeter
{
    static partial class Win
    {
        // what the open page shows, in short: the same as a second ago means nothing to draw
        public static string Shows()
        {
            var d = D; string k = Tab + d.Trouble + d.S("status.state") + d.S("status.verdict") + d.Lv("status.level") + PcLevel() + d.N("last_event") + (DateTime.UtcNow - selfAt).TotalSeconds.ToString("0").Length; if (Tab == "traffic") return k + d.At.Ticks; if (Moving.Contains(Tab)) return k + DateTime.UtcNow.Ticks / 30000000; if (Tab == "toolbox" || Tab == "settings") return k;
            foreach (var p in new[] { "status.path.home_network.level", "status.path.provider.level", "status.path.names.level", "status.path.internet.level", "health.cpu_pct", "health.memory_pct", "health.disk_free_gb", "health.heat_c", "device.looked_seconds_ago" }) if (p != "device.looked_seconds_ago") k += "|" + d.N(p).ToString("0"); if (Tab == "today") k += "|" + d.N("status.measured.internet_ms").ToString("0") + "|" + d.N("status.measured.jitter_ms").ToString("0") + d.N("status.measured.loss_pct").ToString("0"); return k + d.S("device.summary");
        }
    }
}
