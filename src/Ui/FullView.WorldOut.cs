// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Check › Outages (1.1.8, Adeeb's go on the 2 Dec mockup): three tabs - Map (the world's outages, your provider and this PC),
// Last 24 hours (lanes: seen here / your provider / your country / big services) and Compare my connections (History by
// network and link). The world list is fetched only by Refresh (WorldOutages.cs); the map is drawn once into a bitmap per
// size, theme and list, so the page costs nothing while it sits there.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed partial class FullView
    {
        Panel outPage; DB outCanvas; string outTab = "map"; volatile bool outBusy; string outMsg = "";
        List<WorldOutages.Conn> outConns; volatile bool outConnsBusy;
        Bitmap outMapBmp; string outMapKey = "";

        Panel BuildOutagesPage()
        {
            outPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            outCanvas = new DB { Name = "outCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            outCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintOutagesPage(e.Graphics); }; Wire(outCanvas);
            outPage.Controls.Add(outCanvas);
            return outPage;
        }
        void OutagesHidden() { if (outMapBmp != null) { outMapBmp.Dispose(); outMapBmp = null; outMapKey = ""; } outConns = null; }   /* potato PCs: the map's bitmap (~1 MB) and the 30-day comparison go when the page does */
        void OutagesShown()
        {
            if (outTab == "compare") OutCompare(false);
            // review 2 Dec: the kept outage list, the world outline, your provider and the log are read here on a worker - the
            // first paint used to read and parse them (up to 4 MB) on the window's thread
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { WorldOutages.Last(); WorldLands(); WorldOutages.Log(5); WorldOutages.MyAsn(M); WorldOutages.MyCountry(M); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("outages warm: " + e.Message); }
                try { BeginInvoke((Action)(() => { if (outCanvas != null && !outCanvas.IsDisposed) outCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            });
        }
        void OutRefresh()
        {
            if (outBusy) return; outBusy = true; outMsg = ""; outCanvas.Invalidate();
            new System.Threading.Thread(() =>
            {
                string asn = WorldOutages.MyAsn(M), cc = WorldOutages.MyCountry(M);   /* review: worked out here, not on the click */
                string r = ""; try { r = WorldOutages.Refresh(asn, cc); } catch (Exception e) { if (e is OutOfMemoryException) throw; r = e.Message; }
                finally { outBusy = false; }
                try { BeginInvoke((Action)(() => { outMsg = r; outMapKey = ""; outCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "outages", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }
        void OutCompare(bool again)
        {
            if (outConnsBusy || outConns != null && !again) return; outConnsBusy = true;
            new System.Threading.Thread(() =>
            {
                List<WorldOutages.Conn> l = null; try { l = WorldOutages.Compare(30); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("compare: " + e.Message); l = new List<WorldOutages.Conn>(); }
                finally { outConnsBusy = false; }
                try { BeginInvoke((Action)(() => { outConns = l; outCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "compare", Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }

        void PaintOutagesPage(Graphics g)
        {
            g.TranslateTransform(outCanvas.AutoScrollPosition.X, outCanvas.AutoScrollPosition.Y);
            Begin(outCanvas); outCanvas.Acc.Clear();
            float x = 24 * S, y = 18 * S, w = outCanvas.ClientSize.Width - 48 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(L.T("Outages"), Draw.fTitle, ink, x, y); y += 38 * S;
                g.DrawString(L.T("What this PC saw, next to what was reported publicly - kept apart, so you know which is which."), Draw.fBody, sub, new RectangleF(x, y, w, 24 * S), nowrap); y += 34 * S;
                // the tabs, and Refresh on the right (the only thing that fetches)
                float tx = x;
                foreach (var t in new[] { new[] { "map", "Map" }, new[] { "day", "Last 24 hours" }, new[] { "compare", "Compare my connections" } })
                {
                    var r = MkPill(g, L.T(t[1]), tx, y, outTab == t[0]); string id = t[0];
                    Act(outCanvas, r, delegate { outTab = id; if (id == "compare") OutCompare(false); outCanvas.Invalidate(); }); outCanvas.Acc.Add(Tuple.Create(L.T(t[1]), Rectangle.Round(r), (Action)delegate { outTab = id; outCanvas.Invalidate(); }));
                    tx = r.Right + 8 * S;
                }
                var snap = WorldOutages.Last();
                if (outTab != "compare")
                {
                    string rl = outBusy ? L.T("Refreshing...") : L.T("Refresh"); float rw = g.MeasureString(rl, Draw.fBody).Width + 28 * S;
                    if (WorldOutages.Allowed)
                    {
                        var rb = MkPill(g, rl, x + w - rw, y, false); if (!outBusy) { Act(outCanvas, rb, OutRefresh); outCanvas.Acc.Add(Tuple.Create(rl, Rectangle.Round(rb), (Action)OutRefresh)); }
                        string when = snap == null ? L.T("Not fetched yet") : L.T("updated") + " " + Ago(snap.At);
                        var ws = g.MeasureString(when, Draw.fSmall); g.DrawString(when, Draw.fSmall, muted, rb.X - ws.Width - 10 * S, y + 8 * S);
                    }
                    else
                    {
                        string on = Policy.NoOnline ? L.T("Online lookups are off on this PC") : L.T("Turn on the outage map") + " ›"; var os = g.MeasureString(on, Draw.fSmall); var orr = new RectangleF(x + w - os.Width, y + 8 * S, os.Width, os.Height);
                        using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(on, Draw.fSmall, lb, orr.X, orr.Y);
                        if (!Policy.NoOnline) Act(outCanvas, orr, delegate { Cfg.OutMap = true; Cfg.Save(); OutRefresh(); });   /* 2 Dec (Adeeb: "clicking turn on the outage map, it's not working") - it opened Settings' first page and left you to find the switch; the click is the yes, so it turns the map on here and fetches once (Settings › Privacy & online lookups turns it off) */
                    }
                }
                y += 46 * S;
                if (outMsg != "") { using (var eb = new SolidBrush(Theme.LvText(1))) g.DrawString(outMsg, Draw.fSmall, eb, new RectangleF(x, y, w, 20 * S), nowrap); y += 24 * S; }
                if (outTab == "map") y = PaintOutMap(g, x, y, w, snap, ink, sub, muted, nowrap);
                else if (outTab == "day") y = PaintOutDay(g, x, y, w, snap, ink, sub, muted, nowrap);
                else y = PaintOutCompare(g, x, y, w, ink, sub, muted, nowrap);
                Need(outCanvas, y + 16 * S);
            }
        }
        // 2 Dec (first live list): IODA reports outages that began days ago (the Netherlands: 22 Nov, 15,129 min) - a start
        // shown as "02:31" read as today, and "15129 min" as nothing. A start before today carries its date; a length reads in min, hours or days
        static string OutWhen(DateTime t) { return t.Date == DateTime.Today ? t.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : t.ToString(Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture); }
        static string OutLen(int min) { return min < 120 ? string.Format(L.T("{0} min"), min) : min < 2880 ? string.Format(L.T("{0} hours"), min / 60) : string.Format(L.T("{0} days"), min / 1440); }
        static Color OutPurple { get { return Theme.C(Theme.Dark ? "#C9A7FF" : "#6D4BD8"); } }   /* "reported" - the My internet map's purple */
        static string CountryName(string cc) { try { return cc != "" ? new RegionInfo(cc).DisplayName : L.T("Your country"); } catch (ArgumentException) { return L.T("Your country"); } }
        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t; if (d.TotalMinutes < 1) return L.T("just now");
            return d.TotalHours < 1 ? string.Format(L.T("{0} min ago"), (int)d.TotalMinutes) : d.TotalDays < 1 ? string.Format(L.T("{0} h ago"), (int)d.TotalHours) : t.ToString(Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture);
        }

        // ---------- the world outline (knowledge/net-world.txt), read once: each country's rings in degrees
        internal sealed class Land { public string Cc, Name; public float Lon, Lat; public List<PointF[]> Rings = new List<PointF[]>(); }
        static List<Land> lands; static readonly object landK = new object();
        internal static List<Land> WorldLands()
        {
            lock (landK)
            {
                if (lands != null) return lands; var l = new List<Land>();
                foreach (var line in Knowledge.RawText("net-world").Split('\n'))
                {
                    if (line.StartsWith("#", StringComparison.Ordinal)) continue; var f = line.TrimEnd('\r').Split('\t'); float lo, la;
                    if (f.Length < 5 || f[1] == "Antarctica" || !float.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out lo) || !float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out la)) continue;
                    var c = new Land { Cc = f[0], Name = f[1], Lon = lo, Lat = la };
                    foreach (var ring in f[4].Split(';'))
                    {
                        var pts = new List<PointF>(); int ax = 0, ay = 0;
                        foreach (var p in ring.Split(' ')) { var xy = p.Split(','); int dx, dy; if (xy.Length != 2 || !int.TryParse(xy[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out dx) || !int.TryParse(xy[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out dy)) continue; ax += dx; ay += dy; pts.Add(new PointF(ax / 10f, ay / 10f)); }
                        if (pts.Count >= 3) c.Rings.Add(pts.ToArray());
                    }
                    l.Add(c);
                }
                return lands = l;
            }
        }
        const float MapTop = 83, MapBottom = -58;   /* the inhabited band: no Antarctica, no empty Arctic */
        static PointF Proj(float lon, float lat, RectangleF r) { return new PointF(r.X + (lon + 180) / 360f * r.Width, r.Y + (MapTop - lat) / (MapTop - MapBottom) * r.Height); }

        float PaintOutMap(Graphics g, float x, float y, float w, WorldOutages.Snap snap, Brush ink, Brush sub, Brush muted, StringFormat nowrap)
        {
            bool wide = w > 760 * S; float sideW = wide ? 270 * S : w, mapW = wide ? w - sideW - 14 * S : w, mapH = mapW * (MapTop - MapBottom) / 360f;
            var box = new RectangleF(x, y, mapW, mapH + 44 * S); Kit.Box(g, box, 14 * S);
            var mr = new RectangleF(x + 12 * S, y + 12 * S, mapW - 24 * S, mapH - 24 * S * (MapTop - MapBottom) / 360f);
            string asn = WorldOutages.MyAsn(M), cc = WorldOutages.MyCountry(M);
            var mineNet = snap != null ? WorldOutages.Mine(snap.Nets, asn) : null; var mineCc = snap != null ? WorldOutages.Mine(snap.Countries, cc) : null;
            // the map: drawn once per size, theme and list into a bitmap
            string key = (int)mr.Width + "x" + (int)mr.Height + (Theme.Dark ? "d" : "l") + (snap != null ? snap.At.Ticks.ToString(CultureInfo.InvariantCulture) : "-");
            if (outMapBmp == null || outMapKey != key)
            {
                if (outMapBmp != null) outMapBmp.Dispose();
                outMapBmp = new Bitmap(Math.Max(1, (int)mr.Width), Math.Max(1, (int)mr.Height)); outMapKey = key;
                using (var bg = Graphics.FromImage(outMapBmp))
                {
                    bg.SmoothingMode = SmoothingMode.AntiAlias; bg.Clear(Theme.Card); var rr = new RectangleF(0, 0, mr.Width, mr.Height);
                    var hit = snap == null ? new Dictionary<string, int>() : snap.Countries.GroupBy(e => e.Code.ToUpperInvariant()).ToDictionary(gr => gr.Key, gr => gr.Max(e => e.Score));
                    int top = hit.Count > 0 ? Math.Max(1, hit.Values.Max()) : 1;
                    using (var edge = new Pen(Theme.Card, 0.6f))
                        foreach (var c in WorldLands())
                        {
                            int sc; bool out1 = hit.TryGetValue(c.Cc.ToUpperInvariant(), out sc);
                            using (var fill = new SolidBrush(out1 ? Color.FromArgb(70 + (int)(120 * Math.Min(1.0, Math.Log(1 + sc) / Math.Log(1 + top))), Theme.Red) : Theme.Track))
                                foreach (var ring in c.Rings)
                                {
                                    bool wrap = false; for (int i = 1; i < ring.Length && !wrap; i++) if (Math.Abs(ring[i].X - ring[i - 1].X) > 180) wrap = true;
                                    // a ring across the date line (Russia's far east, Fiji): unwrapped east of 180, drawn twice - once off the
                                    // right edge, once shifted a whole map to the left - and the bitmap keeps only what's on it
                                    var pts = ring.Select(p => Proj(wrap && p.X < 0 ? p.X + 360 : p.X, p.Y, rr)).ToArray();
                                    bg.FillPolygon(fill, pts); bg.DrawPolygon(edge, pts);
                                    if (wrap) { var left = pts.Select(p => new PointF(p.X - rr.Width, p.Y)).ToArray(); bg.FillPolygon(fill, left); bg.DrawPolygon(edge, left); }
                                }
                        }
                }
            }
            g.DrawImageUnscaled(outMapBmp, (int)mr.X, (int)mr.Y);
            // you: where your Windows region's country is (or My internet's place), ringed red when your provider has an outage
            var me = WorldLands().FirstOrDefault(c => c.Cc.Equals(cc, StringComparison.OrdinalIgnoreCase));
            if (me != null)
            {
                var p = Proj(me.Lon, me.Lat, mr);
                if (mineNet != null) using (var rb = new SolidBrush(Color.FromArgb(60, Theme.Red))) g.FillEllipse(rb, p.X - 14 * S, p.Y - 14 * S, 28 * S, 28 * S);
                using (var wb = new SolidBrush(Theme.Card)) g.FillEllipse(wb, p.X - 6 * S, p.Y - 6 * S, 12 * S, 12 * S);
                using (var bp = new Pen(Theme.Blue, 2.5f * S)) g.DrawEllipse(bp, p.X - 6 * S, p.Y - 6 * S, 12 * S, 12 * S);
            }
            // the key under the map
            float ky = box.Bottom - 28 * S, kx = x + 16 * S;
            foreach (var it in new[] { Tuple.Create(Color.FromArgb(150, Theme.Red), L.T("an outage in that country")), Tuple.Create(Theme.Blue, L.T("you")) })
            {
                using (var kb = new SolidBrush(it.Item1)) g.FillEllipse(kb, kx, ky + 4 * S, 10 * S, 10 * S); g.DrawString(it.Item2, Draw.fSmall, muted, kx + 16 * S, ky); kx += 16 * S + g.MeasureString(it.Item2, Draw.fSmall).Width + 18 * S;
            }

            // ---- the side: counts, then you first, then the world
            float sx = wide ? box.Right + 14 * S : x, sy = wide ? y : box.Bottom + 12 * S;
            var side = new RectangleF(sx, sy, sideW, 10); float py = sy + 14 * S, px = sx + 16 * S, pw = sideW - 32 * S;
            var rows = new List<Tuple<int, string, string>>();   /* level (0 fine, 1 slow, 2 outage, 4 reported), title, line */
            var here = Outages.Last(M, 1); var now = here.FirstOrDefault(o => o.Ongoing);
            int ilv; string issue = LiveIssue(out ilv);   /* 2 Dec UX fix: never "fine" while the headline names a problem */
            rows.Add(Tuple.Create(now != null ? 2 : issue != "" ? ilv : 0, L.T("This PC"), now != null ? L.T("no internet right now") : issue != "" ? issue + (here.Count > 0 ? " · " + string.Format(L.T("{0} outage(s) today"), here.Count) : "") : here.Count > 0 ? string.Format(L.T("fine now · {0} outage(s) today"), here.Count) : L.T("fine right now")));
            if (snap != null)
            {
                rows.Add(Tuple.Create(asn == "" ? 3 : mineNet != null ? 4 : 0, L.T("Your provider"), asn == "" ? L.T("draw My internet once so it knows your provider") : mineNet != null ? string.Format(L.T("reported since {0}"), OutWhen(mineNet.Start)) : L.T("nothing reported")));
                if (mineCc != null) rows.Add(Tuple.Create(4, mineCc.Name, string.Format(L.T("reported since {0}"), OutWhen(mineCc.Start))));
                foreach (var c in snap.Countries.Where(e => e != mineCc).Take(3)) rows.Add(Tuple.Create(4, c.Name, string.Format(L.T("since {0} · {1}"), OutWhen(c.Start), OutLen(c.Min))));
                foreach (var s2 in snap.Services.Take(3)) rows.Add(Tuple.Create(5, s2.Name, s2.Desc));
            }
            float tilesH = snap != null ? 62 * S : 0;
            float sideH = 14 * S + (snap != null ? 26 * S + tilesH + 10 * S : 0) + rows.Count * 46 * S + 10 * S;
            side.Height = Math.Max(wide ? box.Height : 0, sideH); Kit.Box(g, side, 14 * S);
            if (snap != null)
            {
                g.DrawString(L.T("Now"), Draw.fBodyB, ink, px, py); py += 26 * S;
                float tw = (pw - 16 * S) / 3; var vals = new[] { Tuple.Create(snap.Countries.Count, L.T("countries")), Tuple.Create(snap.Nets.Count, L.T("networks")), Tuple.Create(snap.Services.Count, L.T("services")) };
                for (int i = 0; i < 3; i++)
                {
                    var tr = new RectangleF(px + i * (tw + 8 * S), py, tw, tilesH - 8 * S); Theme.Fill(g, tr, 10 * S, Theme.Soft);
                    g.DrawString(vals[i].Item1.ToString(CultureInfo.CurrentCulture), Draw.fCardNum, ink, tr.X + 8 * S, tr.Y + 2 * S);
                    g.DrawString(vals[i].Item2, Draw.fSmall, muted, new RectangleF(tr.X + 8 * S, tr.Bottom - 20 * S, tr.Width - 10 * S, 18 * S), nowrap);
                }
                py += tilesH + 10 * S;
            }
            using (var lp = new Pen(Theme.Line2))
                foreach (var r in rows)
                {
                    g.DrawLine(lp, px, py, px + pw, py);
                    Color dc = r.Item1 == 2 ? Theme.Red : r.Item1 == 4 ? Color.FromArgb(150, Theme.Red) : r.Item1 == 5 || r.Item1 == 1 ? Theme.Amber : r.Item1 == 3 ? Theme.Grey : Theme.Green;
                    using (var db = new SolidBrush(dc)) g.FillEllipse(db, px, py + 12 * S, 9 * S, 9 * S);
                    g.DrawString(r.Item2, Draw.fBodyB, ink, new RectangleF(px + 18 * S, py + 6 * S, pw - 18 * S, 20 * S), nowrap);
                    g.DrawString(r.Item3, Draw.fSmall, muted, new RectangleF(px + 18 * S, py + 26 * S, pw - 18 * S, 18 * S), nowrap);
                    py += 46 * S;
                }
            y = Math.Max(box.Bottom, side.Bottom) + 14 * S;
            if (snap == null) { g.DrawString(WorldOutages.Allowed ? L.T("Press Refresh to get the world's outages - one request to adeebometer.com, nothing about this PC sent.") : L.T("The world's outages come only when you turn on the outage map and press Refresh. Until then this page shows what this PC saw."), Draw.fSmall, muted, new RectangleF(x, y, w, 40 * S)); y += 40 * S; }
            // the earlier looks: one line each, kept on this PC
            var log = WorldOutages.Log(5);
            if (log.Count > 1)
            {
                g.DrawString(L.T("Earlier looks"), Draw.fBodyB, sub, x, y); y += 26 * S;
                foreach (var l in log.Skip(1))
                {
                    string t = l.At.ToString(Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture) + "  ·  " + string.Format(L.T("{0} countries, {1} networks, {2} services"), l.Countries, l.Nets, l.Services) + (l.Provider ? "  ·  " + L.T("your provider was on the list") : "");
                    using (var lb = new SolidBrush(l.Provider ? Theme.LvText(2) : Theme.Sub)) g.DrawString(t, Draw.fSmall, lb, new RectangleF(x, y, w, 18 * S), nowrap); y += 22 * S;
                }
            }
            g.DrawString(L.T("Reported outages: IODA (Georgia Tech) and the services' own status pages, through adeebometer.com. A network can be out for some of its customers and not others."), Draw.fSmall, muted, new RectangleF(x, y + 6 * S, w, 40 * S));
            return y + 46 * S;
        }

        // ---------- the last 24 hours as lanes, then each event tagged by where it was seen
        float PaintOutDay(Graphics g, float x, float y, float w, WorldOutages.Snap snap, Brush ink, Brush sub, Brush muted, StringFormat nowrap)
        {
            string asn = WorldOutages.MyAsn(M), cc = WorldOutages.MyCountry(M); DateTime to = DateTime.Now, from = to.AddHours(-24);
            var here = Outages.Last(M, 2).Where(o => o.To >= from).ToList();
            var prov = snap == null || asn == "" ? new List<WorldOutages.Ev>() : snap.Nets.Where(e => WorldOutages.Mine(new List<WorldOutages.Ev> { e }, asn) != null && e.End >= from).ToList();
            var ctry = snap == null || cc == "" ? new List<WorldOutages.Ev>() : snap.Countries.Where(e => e.Code.Equals(cc, StringComparison.OrdinalIgnoreCase) && e.End >= from).ToList();
            float labW = 170 * S, barX = x + 16 * S + labW, barW = w - 32 * S - labW, laneH = 44 * S;
            var box = new RectangleF(x, y, w, 20 * S + 4 * laneH + 40 * S); Kit.Box(g, box, 14 * S); float ly = y + 16 * S;
            Func<DateTime, float> X = t => barX + (float)Math.Max(0, Math.Min(1, (t - from).TotalMinutes / 1440.0)) * barW;
            var lanes = new[] {
                Tuple.Create("pc", L.T("Seen here"), L.T("this PC's own checks"), here.Select(o => Tuple.Create(o.From, o.Ongoing ? to : o.To, Theme.Red)).ToList()),
                Tuple.Create("route", L.T("Your provider"), asn == "" ? L.T("draw My internet once") : L.T("reported publicly"), prov.Select(e => Tuple.Create(e.Start, e.End, OutPurple)).ToList()),
                Tuple.Create("globe", CountryName(cc), L.T("reported publicly"), ctry.Select(e => Tuple.Create(e.Start, e.End, OutPurple)).ToList()),
                Tuple.Create("cloud", L.T("Big services"), L.T("their status pages, now"), snap == null ? new List<Tuple<DateTime, DateTime, Color>>() : snap.Services.Select(s2 => Tuple.Create(snap.At.AddMinutes(-20), snap.At, OutPurple)).Take(1).ToList()) };
            foreach (var ln in lanes)
            {
                Glyphs.Draw(g, ln.Item1 == "pc" ? "pc" : ln.Item1 == "route" ? "route" : ln.Item1 == "globe" ? "internet" : "cloud", new RectangleF(x + 16 * S, ly + 8 * S, 20 * S, 20 * S), Theme.BlueText);
                g.DrawString(ln.Item2, Draw.fBodyB, ink, new RectangleF(x + 44 * S, ly + 2 * S, labW - 30 * S, 20 * S), nowrap);
                g.DrawString(ln.Item3, Draw.fSmall, muted, new RectangleF(x + 44 * S, ly + 22 * S, labW - 30 * S, 18 * S), nowrap);
                var bar = new RectangleF(barX, ly + 8 * S, barW, 26 * S); Theme.Fill(g, bar, 6 * S, Theme.Soft);
                foreach (var seg in ln.Item4) { float a = X(seg.Item1), b = Math.Max(a + 4 * S, X(seg.Item2)); Theme.Fill(g, new RectangleF(a, bar.Y, b - a, bar.Height), 4 * S, seg.Item3); }
                ly += laneH;
            }
            for (int i = 0; i <= 4; i++) { var t = from.AddHours(6 * i); string s = i == 4 ? L.T("now") : t.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture); var ss = g.MeasureString(s, Draw.fSmall); g.DrawString(s, Draw.fSmall, muted, Math.Min(barX + barW - ss.Width, Math.Max(barX, barX + barW * i / 4 - ss.Width / 2)), ly + 4 * S); }
            y = box.Bottom + 12 * S;
            // the events, each tagged: seen here and reported, seen here only, reported only
            var evs = new List<Tuple<int, DateTime, string, string>>();
            foreach (var o in here)
            {
                bool rep = prov.Concat(ctry).Any(e => e.Start <= (o.Ongoing ? to : o.To) && e.End >= o.From);
                evs.Add(Tuple.Create(rep ? 0 : 1, o.From, o.From.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + (o.Ongoing ? " - " + L.T("no internet, now") : "-" + o.To.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + " - " + L.T("no internet")), rep ? L.T("Reported at the same time - so it wasn't you") : L.T("Nothing reported - look at your Wi-Fi or router")));
            }
            foreach (var e in prov.Concat(ctry).Where(e => !here.Any(o => e.Start <= (o.Ongoing ? to : o.To) && e.End >= o.From)))
                evs.Add(Tuple.Create(2, e.Start, OutWhen(e.Start) + " - " + e.Name, L.T("This PC didn't notice")));
            if (snap != null) foreach (var s2 in snap.Services) evs.Add(Tuple.Create(2, snap.At, s2.Name + " - " + s2.Desc, L.T("from its status page")));
            if (evs.Count == 0) { g.DrawString(snap == null && !WorldOutages.Allowed ? L.T("Nothing seen here in the last 24 hours. Turn on the outage map to see what was reported.") : L.T("Nothing in the last 24 hours."), Draw.fBody, muted, x, y); return y + 30 * S; }
            float rowH = 44 * S; var card = new RectangleF(x, y, w, Math.Min(12, evs.Count) * rowH); Kit.Box(g, card, 14 * S); float ry = y;
            string[] tags = { L.T("Seen here + reported"), L.T("Seen here only"), L.T("Reported only") };
            using (var lp = new Pen(Theme.Line2))
                foreach (var e in evs.OrderByDescending(v => v.Item2).Take(12))
                {
                    var ts = g.MeasureString(tags[e.Item1], Draw.fSmall); var tg = new RectangleF(x + 14 * S, ry + (rowH - 24 * S) / 2, ts.Width + 16 * S, 24 * S);
                    Color tc = e.Item1 == 0 ? Theme.Red : e.Item1 == 1 ? Theme.Blue : OutPurple;
                    Theme.Fill(g, tg, 12 * S, Color.FromArgb(Theme.Dark ? 50 : 26, tc)); using (var tb = new SolidBrush(e.Item1 == 0 ? Theme.LvText(2) : tc)) g.DrawString(tags[e.Item1], Draw.fSmall, tb, tg.X + 8 * S, tg.Y + (24 * S - ts.Height) / 2);
                    float lx = tg.Right + 12 * S; g.DrawString(e.Item3, Draw.fBodyB, ink, new RectangleF(lx, ry + 4 * S, w - (lx - x) - 14 * S, 20 * S), nowrap);
                    g.DrawString(e.Item4, Draw.fSmall, muted, new RectangleF(lx, ry + 24 * S, w - (lx - x) - 14 * S, 18 * S), nowrap);
                    ry += rowH; if (ry < card.Bottom - 1) g.DrawLine(lp, x + 14 * S, ry, x + w - 14 * S, ry);
                }
            return card.Bottom + 14 * S;
        }

        // ---------- Compare my connections: History by network and how the PC reached it
        float PaintOutCompare(Graphics g, float x, float y, float w, Brush ink, Brush sub, Brush muted, StringFormat nowrap)
        {
            g.DrawString(L.T("From History - the last 30 days, for each connection this PC used. Nothing new is measured."), Draw.fSmall, muted, new RectangleF(x, y, w, 20 * S), nowrap); y += 28 * S;
            var l = outConns;
            if (l == null) { g.DrawString(L.T("Reading History..."), Draw.fBody, muted, x, y); return y + 30 * S; }
            if (!Cfg.History) { g.DrawString(L.T("History is off in Settings, so there's nothing to compare."), Draw.fBody, muted, x, y); return y + 30 * S; }
            if (l.Count == 0) { g.DrawString(L.T("Not enough History yet - each connection needs at least half an hour."), Draw.fBody, muted, x, y); return y + 30 * S; }
            int cols = w > 1000 * S ? 4 : w > 720 * S ? 3 : w > 460 * S ? 2 : 1; float gap = 12 * S, cw = (w - (cols - 1) * gap) / cols, ch = 228 * S;
            double maxD = Math.Max(1, l.Where(c => !double.IsNaN(c.DelayMs)).Select(c => c.DelayMs).DefaultIfEmpty(1).Max()), maxL = Math.Max(1, l.Where(c => !double.IsNaN(c.Loss)).Select(c => c.Loss).DefaultIfEmpty(1).Max()), maxT = Math.Max(1, l.Where(c => !double.IsNaN(c.TopMbps)).Select(c => c.TopMbps).DefaultIfEmpty(1).Max()), maxO = Math.Max(1, l.Max(c => c.Dropouts));
            for (int i = 0; i < l.Count; i++)
            {
                var c = l[i]; var r = new RectangleF(x + (i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch); string v = WorldOutages.Verdict(c, l); bool best = v == "Best for calls and games";
                Kit.Box(g, r, 14 * S); if (best) Theme.Stroke(g, r, 14 * S, Theme.Blue, 2 * S);
                bool wifi = c.Link.StartsWith("w", StringComparison.Ordinal), vpn = c.Link.EndsWith("v", StringComparison.Ordinal);
                Glyphs.Draw(g, vpn ? "shield" : wifi ? "wifi" : c.Link == "" ? "house" : "switch", new RectangleF(r.X + 14 * S, r.Y + 14 * S, 20 * S, 20 * S), Theme.BlueText);
                string kind = vpn ? L.T("VPN on") : wifi ? L.T("Wi-Fi") : c.Link == "" ? "" : L.T("Cable");
                g.DrawString(c.Label, Draw.fBodyB, ink, new RectangleF(r.X + 40 * S, r.Y + 14 * S, r.Width - 54 * S, 20 * S), nowrap);
                g.DrawString((kind != "" ? kind + " · " : "") + string.Format(L.T("{0} hours"), (c.Minutes / 60).ToString(CultureInfo.CurrentCulture)), Draw.fSmall, muted, new RectangleF(r.X + 40 * S, r.Y + 36 * S, r.Width - 54 * S, 18 * S), nowrap);
                var m = new[] {
                    Tuple.Create(L.T("Delay"), double.IsNaN(c.DelayMs) ? double.NaN : c.DelayMs / maxD, double.IsNaN(c.DelayMs) ? "-" : Math.Round(c.DelayMs) + " ms"),
                    Tuple.Create(L.T("Steady"), c.Fine * 1.0 / Math.Max(1, c.Minutes), Math.Round(100.0 * c.Fine / Math.Max(1, c.Minutes)) + "%"),
                    Tuple.Create(L.T("Loss"), double.IsNaN(c.Loss) ? double.NaN : c.Loss / maxL, double.IsNaN(c.Loss) ? "-" : c.Loss.ToString("0.#", CultureInfo.CurrentCulture) + "%"),
                    Tuple.Create(L.T("Fastest minute"), double.IsNaN(c.TopMbps) ? double.NaN : c.TopMbps / maxT, double.IsNaN(c.TopMbps) ? "-" : Math.Round(c.TopMbps) + " Mb/s"),
                    Tuple.Create(L.T("Dropouts"), c.Dropouts * 1.0 / maxO, c.Dropouts.ToString(CultureInfo.CurrentCulture)) };
                float my = r.Y + 66 * S, lw = 96 * S, vw = 64 * S;
                foreach (var it in m)
                {
                    g.DrawString(it.Item1, Draw.fSmall, sub, new RectangleF(r.X + 14 * S, my, lw, 18 * S), nowrap);
                    var tr = new RectangleF(r.X + 14 * S + lw, my + 6 * S, r.Width - 28 * S - lw - vw, 6 * S); Theme.Fill(g, tr, 3 * S, Theme.Track);
                    if (!double.IsNaN(it.Item2)) Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(3 * S, tr.Width * (float)Math.Min(1, it.Item2)), tr.Height), 3 * S, Theme.Blue);
                    using (var rf = new StringFormat(nowrap) { Alignment = StringAlignment.Far }) g.DrawString(it.Item3, Draw.fSmall, ink, new RectangleF(r.Right - 14 * S - vw, my, vw, 18 * S), rf);
                    my += 24 * S;
                }
                using (var vb = new SolidBrush(best || v == "Steady" ? Theme.LvText(0) : Theme.LvText(1))) g.DrawString(L.T(v), Draw.fSmall, vb, new RectangleF(r.X + 14 * S, r.Bottom - 30 * S, r.Width - 28 * S, 18 * S), nowrap);
            }
            y += ((l.Count + cols - 1) / cols) * (ch + gap);
            g.DrawString(L.T("Wi-Fi or cable and VPN are noted from 1.1.8 on - older minutes count under the network alone."), Draw.fSmall, muted, new RectangleF(x, y, w, 20 * S), nowrap);
            return y + 28 * S;
        }
    }
}
