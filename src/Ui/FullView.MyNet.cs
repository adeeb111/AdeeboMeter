// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// My Internet › My Internet (5 Dec 2026, Adeeb's go on the blueprint): who this PC talks to, on the shared world map.
// Still by default: opening the tab takes one snapshot of Windows' connection table (local, nothing sent); 30 s, 1 min and 2 min
// watch and stop on their own; Live runs until Stop. Leaving the section stops it unless the Live Explorer is open.
// The map is drawn once into a bitmap per size, theme and set of countries - samples only move the lines on top.
// Countries need the registries' lists: asked for right here (Yes turns the setting on and fetches them - no trip to Settings).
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
        Panel mynetPage; DB mynetCanvas; Bitmap mnMapBmp; string mnMapKey = ""; int mnVer = -1; bool mnWaitLists; bool mnAskedNo;
        MyNetExplorer mnExplorer;
        internal Monitor Monitor { get { return M; } }
        internal static string CountryLabel(string cc) { return CountryName(cc); }

        Panel BuildMyNetPage()
        {
            mynetPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            mynetCanvas = new DB { Name = "mynetCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            mynetCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintMyNet(e.Graphics); }; Wire(mynetCanvas);
            mynetCanvas.MouseMove += delegate(object s, MouseEventArgs e) { MnPoint(e.Location, false); }; mynetCanvas.MouseLeave += delegate { if (!TouchPan.Finger()) MnPoint(new Point(-9999, -9999), false); }; mynetCanvas.MouseClick += delegate(object s, MouseEventArgs e) { MnPoint(e.Location, true); };
            mynetPage.Controls.Add(mynetCanvas);
            return mynetPage;
        }
        void MyNetShown()
        {
            /* 22 Dec: the last look and the last counts at once (PageKeep, "page:mynet" and "page:bytes"), then one new snapshot behind
               them (a local table read, about a second, nothing leaves the PC). Windows' counts per app can take 20 seconds: the
               soft run asks for them; here only when none were ever kept, or on Check again */
            if (!ToolMemory.Ready && !PageKeep.Testing) ToolMemory.Warm();   /* KeptTick calls again once they're read in */
            else
            {
                KeptShow("mynet"); if (dbaKept == null && AppBytes.Current.State == AppBytes.State.Idle || !SoftRun.Recorded()) AppBytes.Refresh();   /* recording off: nothing is kept, so it is asked again here */
                var v = MyNet.Current; if (v.State == MyNet.State.Idle || v.Old != DateTime.MinValue && !v.Running) MyNet.Start(M, 0);
            }
            if (Cfg.WorldCc && !RirCountry.Fresh() && RirCountry.LastError == "") { RirCountry.Refresh(); mnWaitLists = true; }   /* after a failed download: only when you press Try again */
        }
        // leaving the page: the bitmap goes; leaving the section stops the watching - unless the Explorer is open
        void MyNetHidden(string next)
        {
            if (mnMapBmp != null) { mnMapBmp.Dispose(); mnMapBmp = null; mnMapKey = ""; }
            bool explorer = mnExplorer != null && !mnExplorer.IsDisposed;
            if (SecOf(next) != "check" && !explorer && MyNet.Current.Running) MyNet.Stop();
            if (next != "dest") TrekLeave();
            if (SecOf(next) != "check") { if (destMapBmp != null) { destMapBmp.Dispose(); destMapBmp = null; destMapKey = ""; } }   /* Check a destination's map bitmap goes when you leave the section */
        }
        void MyNetTick()
        {
            if (mnWaitLists && !RirCountry.Busy) { mnWaitLists = false; if (Cfg.WorldCc && RirCountry.Fresh() && !MyNet.Current.Running) MyNet.Start(M, 0); if (tab == "mynet" && mynetCanvas != null) mynetCanvas.Invalidate(); }
            if (tab == "mynet" && mynetCanvas != null && (MyNet.Version != mnVer || AppBytes.Version != dbaVer)) 
            {
                if (AppBytes.Version != dbaVer && AppBytes.Current.State == AppBytes.State.Ready && (dbaKept == null || AppBytes.Current.At > dbaKept.At)) { dbaKept = AppBytes.Current; KeepOwn("bytes", PageKeep.Of(dbaKept), 0); }
                var v = MyNet.Current; if (MyNet.Version != mnVer && v.State == MyNet.State.Done && v.Old == DateTime.MinValue) KeepOwn("mynet", PageKeep.Of(v), 30);
                mnVer = MyNet.Version; dbaVer = AppBytes.Version; mynetCanvas.Invalidate();
            }
        }
        static string ModeName(int secs) { return secs == MyNet.Live ? L.T("Live") : secs == 0 ? L.T("Snapshot") : secs == 30 ? L.T("30 s") : secs == 60 ? L.T("1 min") : L.T("2 min"); }
        // a running time: 1:01, and 1:01:01 from the first hour on (QA-099: an hour and a minute read as a minute)
        internal static string Clock3(double secs)
        {
            var d = TimeSpan.FromSeconds(double.IsNaN(secs) ? 0 : Math.Max(0, Math.Min(secs, 1e8)));
            return (d.TotalHours >= 1 ? ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture) + ":" : "") + d.ToString(d.TotalHours >= 1 ? @"mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);
        }
        // "now" only while it watches; a snapshot or a stopped watch says when it was (QA-016). "" = now
        internal static string MyNetWas(MyNet.View v) { return v.Running && v.Old == DateTime.MinValue || v.State == MyNet.State.Idle ? "" : MyNetTime(v); }
        static string MyNetTime(MyNet.View v) { var t = v.Old != DateTime.MinValue ? v.Old : v.Ended != DateTime.MinValue ? v.Ended : v.Started; return t.ToString(Draw.Loc(t.Date == DateTime.Today || t.Year < 2020 ? "HH:mm" : "d MMM HH:mm"), CultureInfo.CurrentCulture); }
        internal static string MyNetStatus(MyNet.View v)
        {
            if (v.State == MyNet.State.Failed) return L.T("Couldn't read the connection table") + (v.Error != "" ? " - " + v.Error : "");
            if (v.State == MyNet.State.Idle) return L.T("Nothing watched yet");
            string t = Clock3(v.Elapsed);
            if (v.Running) return v.Secs == MyNet.Live ? L.T("Watching live") + " · " + t : v.Secs > 0 ? string.Format(L.T("Watching · {0} left"), Clock3(Math.Ceiling(v.Secs - v.Elapsed))) : L.T("Taking a snapshot...");
            return v.Secs == 0 ? string.Format(L.T("Snapshot at {0}"), v.Old != DateTime.MinValue ? MyNetTime(v) : v.Started.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture)) : string.Format(L.T("Watched {0} · stopped"), t);
        }

        void PaintMyNet(Graphics g)
        {
            var sp = mynetCanvas.AutoScrollPosition; g.TranslateTransform(sp.X, sp.Y); Begin(mynetCanvas); mnRows.Clear();
            float x = 24 * S, y = 16 * S, w = mynetCanvas.ClientSize.Width - 48 * S;
            var v = MyNet.Current; var ranks = AppRanks(v);
            y = Kit.Header(g, x, y, w, "world", "Internet traffic", MyNetStatus(v), "dest");

            { bool rb = AppBytes.Busy || MyNet.Current.Running; Again(mynetCanvas, L.T(rb ? "Reading..." : "Check again"), rb ? (Action)null : delegate { AppBytes.Refresh(true); MyNet.Start(M, 0); }); }
            y = PaintDataByApp(g, x, y, w);   /* 1.1.9: what ate my internet, first (FullView.DataByApp.cs) */

            // ---- the controls: a snapshot, three timed watches, Live; Stop while it runs; the Explorer
            float bx = x, by = y;
            foreach (var m in new[] { 0, 30, 60, 120, MyNet.Live })
            {
                bool on = v.Secs == m && v.State != MyNet.State.Idle; int mm = m;
                var r = MkPill(g, m == 0 ? L.T("Snapshot") : ModeName(m), bx, by, on);
                Act(mynetCanvas, r, delegate { MyNet.Start(M, mm); mynetCanvas.Invalidate(); }, m == 0 ? L.T("Snapshot") : ModeName(m)); bx = r.Right + 8 * S;
                if (bx > x + w - 120 * S) { bx = x; by += 40 * S; }
            }
            if (v.Running && v.Secs != 0) { var r = MkBtn(g, L.T("Stop"), bx, by, false); Act(mynetCanvas, r, delegate { MyNet.Stop(); }, L.T("Stop")); bx = r.Right + 8 * S; }
            {
                string el = L.T("Open Explorer") + " ›"; var es = g.MeasureString(el, Draw.fBody);
                var er = new RectangleF(Math.Max(bx, x + w - es.Width - 28 * S), by, es.Width + 28 * S, 32 * S);
                if (er.Right > x + w + 1) { by += 40 * S; er = new RectangleF(x, by, es.Width + 28 * S, 32 * S); }
                Kit.Btn(g, er, true); using (var wb = new SolidBrush(Theme.OnBlue)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) Draw.Str(g, el, Draw.fBody, wb, er, cf);
                Act(mynetCanvas, er, OpenMyNetExplorer, L.T("Open Explorer"));
            }
            // a timed watch: a thin line that fills as it runs, so it's clear when it will stop
            if (v.Running && v.Secs > 0)
            {
                float f = (float)Math.Max(0, Math.Min(1, v.Elapsed / v.Secs)), lw = Math.Min(w, 420 * S);
                Theme.Fill(g, new RectangleF(x, by + 39 * S, lw, 3 * S), 1.5f * S, Theme.Track);
                Theme.Fill(g, new RectangleF(x, by + 39 * S, Math.Max(3 * S, lw * f), 3 * S), 1.5f * S, Theme.Blue);
            }
            y = by + 52 * S;

            // ---- the countries' lists: asked here, switched on here
            if (!Cfg.WorldCc && !mnAskedNo) y = PaintMyNetAsk(g, x, y, w);
            else if (Cfg.WorldCc && (mnWaitLists || RirCountry.Busy)) { using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, L.T("Getting the country lists (once a month)..."), Draw.fBody, mb, x, y); y += 30 * S; }
            else if (Cfg.WorldCc && !RirCountry.Fresh() && RirCountry.LastError != "")
            {
                /* review 5 Dec: a blocked download said "Getting..." forever - now it says so, with a way to try again */
                string t = L.T("Couldn't get the country lists") + " · "; var ts = g.MeasureString(t, Draw.fBody);
                using (var eb = new SolidBrush(Theme.LvText(1))) Draw.Str(g, t, Draw.fBody, eb, x, y);
                var tr = new RectangleF(x + ts.Width, y, g.MeasureString(L.T("Try again"), Draw.fBody).Width, ts.Height);
                using (var lb = new SolidBrush(Theme.BlueText)) Draw.Str(g, L.T("Try again"), Draw.fBody, lb, tr.X, tr.Y);
                Act(mynetCanvas, tr, delegate { RirCountry.Refresh(true); mnWaitLists = true; mynetCanvas.Invalidate(); }, L.T("Try again"));
                y += 30 * S;
            }

            // ---- the map, with the summary beside it (or under it on a narrow window)
            bool wide = w > 760 * S; float sideW = wide ? 290 * S : w, mapW = wide ? w - sideW - 14 * S : w, mapH = WorldMap.HeightFor(mapW - 24 * S);
            var box = new RectangleF(x, y, mapW, mapH + 72 * S); Kit.Box(g, box, 14 * S);
            var mr = new RectangleF(x + 12 * S, y + 12 * S, mapW - 24 * S, mapH);
            var places = v.Places; int topN = places.Count > 0 ? Math.Max(1, places.Max(p => p.Flows)) : 1;
            string key = (int)mr.Width + "x" + (int)mr.Height + (Theme.Dark ? "d" : "l") + Theme.Blue.ToArgb() + string.Join(",", places.Select(p => p.Cc + ":" + (int)Math.Round(4 * Math.Log(1 + p.Flows) / Math.Log(1 + topN))));
            if (mnMapBmp == null || mnMapKey != key)
            {
                if (mnMapBmp != null) mnMapBmp.Dispose();
                mnMapBmp = new Bitmap(Math.Max(1, (int)mr.Width), Math.Max(1, (int)mr.Height)); mnMapKey = key;
                var shade = places.ToDictionary(p => p.Cc, p => p.Flows, StringComparer.OrdinalIgnoreCase);
                WorldMap.Paint(mnMapBmp, c => { int n; return shade.TryGetValue(c.Cc, out n) ? Kit.Mix(Theme.Track, Theme.Blue, 0.2f + 0.4f * (float)(Math.Log(1 + n) / Math.Log(1 + topN))) : Theme.Track; });
            }
            g.DrawImageUnscaled(mnMapBmp, (int)mr.X, (int)mr.Y);
            MyNetArcs(g, mr, v, 50, 0f, ranks, true); LiveSpot(mynetCanvas, "mn.map", new RectangleF(mr.X - 7 * S, mr.Y - 8 * S, mr.Width + 14 * S, mr.Height + 9 * S), Theme.Card, gg => { if (mnMapBmp != null) gg.DrawImageUnscaled(mnMapBmp, (int)mr.X, (int)mr.Y); MyNetArcs(gg, mr, v, 50, 0f, ranks, true); });
            PaintMyNetKey(g, x + 16 * S, box.Bottom - 54 * S, mapW - 32 * S, MyNetWas(v));

            // ---- under the map: what kind of traffic, and the busiest addresses
            float uy = box.Bottom + 14 * S;
            bool two = mapW > 640 * S; float cw = two ? (mapW - 14 * S) / 2 : mapW;
            float b1 = PaintMyNetKinds(g, x, uy, cw, v);
            float b2 = PaintMyNetTop(g, two ? x + cw + 14 * S : x, two ? uy : b1 + 14 * S, cw, v, ranks);
            float leftBottom = Math.Max(b1, b2);

            // ---- the side: four tiles, then the apps and the countries
            float sx = wide ? box.Right + 14 * S : x, sy = wide ? y : leftBottom + 14 * S;
            sy = MyNetSide(g, sx, sy, sideW, v, ranks);
            float bottom = Math.Max(leftBottom, sy) + 24 * S;
            bottom = PaintToolGroups(g, mynetCanvas, x, bottom, w, NetToolGroups);   /* 1.1.9: the network tools, one click away */
            mynetCanvas.AutoScrollMinSize = new Size(0, (int)(bottom + 20 * S));
        }

        // the top four apps (the unknown one left out) each get a series colour; the rest are grey - the same in the Explorer
        internal static Dictionary<string, int> AppRanks(MyNet.View v)
        {
            var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); int i = 0;
            foreach (var a in v.Apps) { if (a.Name == "?") continue; d[a.Name] = i++; if (i >= 4) break; }
            return d;
        }
        internal static Color AppColor(Dictionary<string, int> ranks, string app) { int i; return app != null && ranks.TryGetValue(app, out i) ? Theme.Series(i) : Theme.Grey; }
        internal static string AppLabel(string app) { return app == "?" ? L.T("Unknown app") : app; }

        // the key: you, a line open now, a line from earlier; then what "country" means
        void PaintMyNetKey(Graphics g, float x, float y, float w, string was)
        {
            using (var mb = new SolidBrush(Theme.Muted))
            {
                float kx = x, ky = y + 9 * S;
                using (var wb = new SolidBrush(Theme.Card)) g.FillEllipse(wb, kx, ky - 5 * S, 10 * S, 10 * S);
                using (var bp = new Pen(Theme.Blue, 2 * S)) g.DrawEllipse(bp, kx, ky - 5 * S, 10 * S, 10 * S);
                kx += 16 * S; string t = L.T("you"); Draw.Str(g, t, Draw.fSmall, mb, kx, y); kx += g.MeasureString(t, Draw.fSmall).Width + 16 * S;
                using (var lp = new Pen(Theme.Sub, 2 * S)) g.DrawLine(lp, kx, ky, kx + 18 * S, ky);
                kx += 24 * S; t = was != "" ? string.Format(L.T("open at {0}"), was) : L.T("open now"); Draw.Str(g, t, Draw.fSmall, mb, kx, y); kx += g.MeasureString(t, Draw.fSmall).Width + 16 * S;
                using (var lp = new Pen(Theme.Sub, 2 * S) { DashStyle = DashStyle.Dash }) g.DrawLine(lp, kx, ky, kx + 18 * S, ky);
                kx += 24 * S; t = L.T("earlier"); Draw.Str(g, t, Draw.fSmall, mb, kx, y); kx += g.MeasureString(t, Draw.fSmall).Width + 16 * S;
                t = L.T("darker = more connections"); if (kx + g.MeasureString(t, Draw.fSmall).Width < x + w) Draw.Str(g, t, Draw.fSmall, mb, kx, y);
                using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                    Draw.Str(g, L.T("Country = where the address is registered, not where the server stands."), Draw.fSmall, mb, new RectangleF(x, y + 24 * S, w, 20 * S), nf);
            }
        }

        float PaintMyNetAsk(Graphics g, float x, float y, float w)
        {
            string t = L.T("Show which countries?"), b = L.T("Downloads the five internet registries' public address lists (once a month). Your connections are matched on this PC - no address is sent anywhere.");
            float bh = Draw.Measure(b, Draw.fSmall, (int)(w - 32 * S)).Height;
            var card = new RectangleF(x, y, w, 42 * S + bh + 58 * S); Kit.Box(g, card, 14 * S);
            Kit.Icon(g, "world", new RectangleF(x + 16 * S, y + 16 * S, 20 * S, 20 * S), Theme.BlueText);
            using (var ib = new SolidBrush(Theme.Ink)) Draw.Str(g, t, Draw.fHead, ib, x + 44 * S, y + 14 * S);
            using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, b, Draw.fSmall, mb, new RectangleF(x + 16 * S, y + 42 * S, w - 32 * S, bh + 4));
            var yes = MkBtn(g, L.T("Yes, show countries"), x + 16 * S, card.Bottom - 46 * S, true);
            Act(mynetCanvas, yes, delegate { Cfg.WorldCc = true; Cfg.Save(); RirCountry.Refresh(true); mnWaitLists = true; mynetCanvas.Invalidate(); }, L.T("Yes, show countries"));
            var no = MkBtn(g, L.T("Not now"), yes.Right + 8 * S, yes.Y, false);
            Act(mynetCanvas, no, delegate { mnAskedNo = true; mynetCanvas.Invalidate(); }, L.T("Not now"));
            return card.Bottom + 20 * S;
        }

        // the lines from you to each country, in the colour of the app that goes there most: thicker for more connections,
        // solid while some are open now, dashed when they were all earlier
        internal void MyNetArcs(Graphics g, RectangleF mr, MyNet.View v, int max, float glow, Dictionary<string, int> ranks, bool point = false)
        {
            var me = WorldMap.Find(WorldOutages.MyCountry(M));   /* no country for this PC (Windows' region unset): the dots without the lines */
            var a = me == null ? PointF.Empty : WorldMap.Proj(me.Lon, me.Lat, mr); int topN = v.Places.Count > 0 ? Math.Max(1, v.Places.Max(p => p.Flows)) : 1;
            foreach (var p in v.Places.Take(max).Reverse())   /* the biggest drawn last, on top */
            {
                bool lit = false; float keep = point ? MnKeep(p, out lit) : 1;   /* the one pointed at in the list stays, the rest step back */
                var c = WorldMap.Find(p.Cc); if (c == null) continue;
                var b = WorldMap.Proj(c.Lon, c.Lat, mr); float share = (float)(Math.Log(1 + p.Flows) / Math.Log(1 + topN));
                var col = AppColor(ranks, p.Apps.Count > 0 ? p.Apps[0].Key : null);
                if (me == null || c == me) {   /* 19 Dec (H5-25): your own country gets its dot too - no line to itself */ using (var db0 = new SolidBrush(Color.FromArgb((int)((p.Active > 0 ? 230 : 150) * keep), col))) g.FillEllipse(db0, b.X - (3 + 3 * share) * S, b.Y - (3 + 3 * share) * S, (6 + 6 * share) * S, (6 + 6 * share) * S); continue; }
                var mid = new PointF((a.X + b.X) / 2, Math.Min(a.Y, b.Y) - Math.Abs(b.X - a.X) * 0.18f - 6 * S);
                int alpha = (int)(110 + 100 * share + (p.Active > 0 ? 40 * glow : 0)); alpha = lit ? 255 : (int)(Math.Max(60, Math.Min(245, alpha)) * keep);
                using (var pen = new Pen(Color.FromArgb(alpha, col), (1.2f + 2f * share + (lit ? 0.8f : 0)) * S))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; if (p.Active == 0) pen.DashStyle = DashStyle.Dash;
                    g.DrawBezier(pen, a, mid, mid, b);
                }
                using (var db = new SolidBrush(Color.FromArgb((int)((p.Active > 0 ? 235 : 160) * keep), col))) g.FillEllipse(db, b.X - 3.5f * S, b.Y - 3.5f * S, 7 * S, 7 * S);
            }
            if (me == null) return;
            using (var wb = new SolidBrush(Theme.Card)) g.FillEllipse(wb, a.X - 6 * S, a.Y - 6 * S, 12 * S, 12 * S);
            using (var bp = new Pen(Theme.Blue, 2.5f * S)) g.DrawEllipse(bp, a.X - 6 * S, a.Y - 6 * S, 12 * S, 12 * S);
        }

        // four tiles - each with its icon and a small bar - then the apps (their colour) and the countries (split by app colour)
        float MyNetSide(Graphics g, float x, float y, float w, MyNet.View v, Dictionary<string, int> ranks)
        {
            PhBack(g, "mynet", x, y, w); var card = new RectangleF(x, y, w, 10); float py = y + 14 * S, px = x + 14 * S, pw = w - 28 * S;
            int kept = v.Secure + v.Web + v.OtherPort, fam = v.V4 + v.V6, placed = v.Places.Sum(p => p.Flows), unknown = v.Unplaced + v.NoList;
            Func<int, int, string> pct = (a, b) => b == 0 ? "-" : ((int)Math.Round(100.0 * a / b)).ToString(CultureInfo.CurrentCulture) + "%";
            string was = MyNetWas(v);
            var tiles = new[] {
                Tuple.Create("join", was != "" ? string.Format(L.T("Open at {0}"), was) : L.T("Open now"), v.Active.ToString("N0", CultureInfo.CurrentCulture), string.Format(L.T("of {0}"), v.Unique.ToString("N0", CultureInfo.CurrentCulture)), v.Unique == 0 ? 0f : v.Active / (float)v.Unique),
                Tuple.Create("world", L.T("Countries"), v.Places.Count.ToString(CultureInfo.CurrentCulture), unknown > 0 ? string.Format(L.T("+{0} unknown"), unknown) : "", placed + unknown == 0 ? 0f : placed / (float)(placed + unknown)),
                Tuple.Create("lock", L.T("Secure web"), pct(v.Secure, kept), "", kept == 0 ? 0f : v.Secure / (float)kept),
                Tuple.Create("route", "IPv6", pct(v.V6, fam), "", fam == 0 ? 0f : v.V6 / (float)fam) };
            float tw = (pw - 10 * S) / 2, th = 76 * S;
            if (was != "" && g.MeasureString(tiles[0].Item2, Draw.fSmall).Width > tw - 34 * S) tiles[0] = Tuple.Create(tiles[0].Item1, L.T("Open then"), tiles[0].Item3, tiles[0].Item4, tiles[0].Item5);   /* the time is under the map too */
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                for (int i = 0; i < tiles.Length; i++)
                {
                    var t = tiles[i]; var tr = new RectangleF(px + (i % 2) * (tw + 10 * S), py + (i / 2) * (th + 10 * S), tw, th);
                    Theme.Fill(g, tr, 10 * S, Theme.Soft);
                    Kit.Icon(g, t.Item1, new RectangleF(tr.X + 10 * S, tr.Y + 10 * S, 14 * S, 14 * S), Theme.Sub);
                    Draw.Str(g, t.Item2, Draw.fSmall, mut, new RectangleF(tr.X + 28 * S, tr.Y + 7 * S, tr.Width - 34 * S, 18 * S), nf);
                    var vs = g.MeasureString(t.Item3, Draw.fHead); Draw.Str(g, t.Item3, Draw.fHead, ink, tr.X + 10 * S, tr.Y + 27 * S);
                    if (t.Item4 != "") Draw.Str(g, t.Item4, Draw.fSmall, mut, new RectangleF(tr.X + 12 * S + vs.Width, tr.Y + 27 * S + Kit.Drop(Draw.fHead, Draw.fSmall), tr.Right - tr.X - 18 * S - vs.Width, 18 * S), nf);
                    var br = new RectangleF(tr.X + 10 * S, tr.Bottom - 14 * S, tr.Width - 20 * S, 4 * S);
                    Theme.Fill(g, br, 2 * S, Theme.Track); if (t.Item5 > 0) Theme.Fill(g, new RectangleF(br.X, br.Y, Math.Max(3 * S, br.Width * t.Item5), br.Height), 2 * S, Theme.Blue);
                }
                py += 2 * (th + 10 * S) + 8 * S;
                if (v.Truncated > 0) { Draw.Str(g, string.Format(L.T("{0} more counted, not kept in detail"), v.Truncated.ToString("N0", CultureInfo.CurrentCulture)), Draw.fSmall, mut, new RectangleF(px, py, pw, 20 * S), nf); py += 22 * S; }

                // apps: their colour, then how many and how many countries
                Draw.Str(g, L.T("Apps"), Draw.fBodyB, ink, px, py); py += 26 * S;
                int topA = Math.Max(1, v.Apps.Count > 0 ? v.Apps[0].Flows : 1);
                foreach (var ap in v.Apps.Take(6))
                {
                    var col = AppColor(ranks, ap.Name); MnRow(new RectangleF(px, py - 3 * S, pw, 29 * S), "a:" + ap.Name);
                    using (var db = new SolidBrush(col)) g.FillEllipse(db, px, py + 5 * S, 9 * S, 9 * S);
                    string meta = ap.Flows.ToString("N0", CultureInfo.CurrentCulture) + (ap.Countries == 1 ? " · " + L.T("1 country") : ap.Countries > 1 ? " · " + string.Format(L.T("{0} countries"), ap.Countries) : "");
                    var ms = g.MeasureString(meta, Draw.fSmall);
                    Draw.Str(g, AppLabel(ap.Name), Draw.fSmall, ink, new RectangleF(px + 16 * S, py, pw - 20 * S - ms.Width, 20 * S), nf);
                    Draw.Str(g, meta, Draw.fSmall, mut, px + pw - ms.Width, py);
                    Theme.Fill(g, new RectangleF(px + 16 * S, py + 20 * S, pw - 16 * S, 3 * S), 1.5f * S, Theme.Track);
                    Theme.Fill(g, new RectangleF(px + 16 * S, py + 20 * S, Math.Max(3 * S, (pw - 16 * S) * ap.Flows / (float)topA), 3 * S), 1.5f * S, col);
                    py += 30 * S;
                }
                if (v.Apps.Count == 0) { Draw.Str(g, L.T("Nothing seen yet"), Draw.fSmall, mut, px, py); py += 22 * S; }
                py += 8 * S;

                // countries: each bar split by the apps that go there
                Draw.Str(g, L.T("Countries"), Draw.fBodyB, ink, px, py); py += 26 * S;
                int topC = Math.Max(1, v.Places.Count > 0 ? v.Places[0].Flows : 1); float lw = Math.Min(118 * S, pw * 0.42f), nw = 36 * S, bw = pw - lw - nw;
                foreach (var pl in v.Places.Take(6))
                {
                    MnRow(new RectangleF(px, py - 2 * S, pw, 23 * S), "c:" + pl.Cc); Draw.Str(g, CountryName(pl.Cc), Draw.fSmall, ink, new RectangleF(px, py, lw - 6 * S, 20 * S), nf);
                    var br = new RectangleF(px + lw, py + 6 * S, bw, 6 * S); Theme.Fill(g, br, 3 * S, Theme.Track);
                    float full = Math.Max(3 * S, bw * pl.Flows / (float)topC), bx = br.X; int left = pl.Flows;
                    var gs = g.Save(); using (var gp = Theme.Round(new RectangleF(br.X, br.Y, full, br.Height), 3 * S)) g.SetClip(gp, CombineMode.Intersect);
                    foreach (var ap in pl.Apps) { if (left <= 0) break; int n = Math.Min(left, ap.Value); float sw2 = full * n / pl.Flows; using (var sb = new SolidBrush(AppColor(ranks, ap.Key))) g.FillRectangle(sb, bx, br.Y, sw2 + 0.5f, br.Height); bx += sw2; left -= n; }
                    if (left > 0) using (var sb = new SolidBrush(Theme.Grey)) g.FillRectangle(sb, bx, br.Y, br.X + full - bx, br.Height);
                    g.Restore(gs);
                    var ns = pl.Flows.ToString("N0", CultureInfo.CurrentCulture); var sz = g.MeasureString(ns, Draw.fSmall); Draw.Str(g, ns, Draw.fSmall, mut, px + pw - sz.Width, py);
                    py += 24 * S;
                }
                if (v.NoList > 0 && v.Places.Count == 0) { Draw.Str(g, Cfg.WorldCc ? L.T("Waiting for the country lists") : L.T("Countries show once the lists are on"), Draw.fSmall, mut, new RectangleF(px, py, pw, 20 * S), nf); py += 22 * S; }
                if (v.Unplaced > 0) { Draw.Str(g, string.Format(L.T("{0} with no country in the registry lists"), v.Unplaced), Draw.fSmall, mut, new RectangleF(px, py, pw, 20 * S), nf); py += 22 * S; }
                if (v.NoList > 0 && v.Places.Count > 0) { Draw.Str(g, string.Format(L.T("{0} waiting for the country lists"), v.NoList), Draw.fSmall, mut, new RectangleF(px, py, pw, 20 * S), nf); py += 22 * S; }
            }
            card.Height = py - y + 8 * S; PhTall("mynet", card.Height, mynetCanvas);
            Theme.Stroke(g, card, 14 * S, Theme.Line, 1);
            return card.Bottom;
        }

        // what kind of traffic: by remote port (secure web, web, the rest) and by address family
        float PaintMyNetKinds(Graphics g, float x, float y, float w, MyNet.View v)
        {
            float px = x + 16 * S, pw = w - 32 * S, py = y + 14 * S; int all = v.Secure + v.Web + v.OtherPort, fam = v.V4 + v.V6;
            float h = 14 * S + 26 * S + 12 * S + 24 * S + 30 * S + 14 * S;
            var card = new RectangleF(x, y, w, h); Kit.Box(g, card, 14 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted))
            {
                Draw.Str(g, L.T("What kind of traffic"), Draw.fBodyB, ink, px, py); py += 26 * S;
                if (all == 0) { Draw.Str(g, L.T("Nothing seen yet"), Draw.fSmall, mut, px, py); return card.Bottom; }
                var parts = new[] { Tuple.Create(v.Secure, Theme.Blue, L.T("Secure web") + " 443"), Tuple.Create(v.Web, Kit.Mix(Theme.Blue, Theme.Track, 0.55f), L.T("Web") + " 80"), Tuple.Create(v.OtherPort, Theme.Grey, L.T("Other ports")) };
                var br = new RectangleF(px, py, pw, 10 * S); Theme.Fill(g, br, 5 * S, Theme.Track);
                var gs = g.Save(); using (var gp = Theme.Round(br, 5 * S)) g.SetClip(gp, CombineMode.Intersect);
                float bx = px; foreach (var pt in parts) { float sw = pw * pt.Item1 / all; using (var sb = new SolidBrush(pt.Item2)) g.FillRectangle(sb, bx, br.Y, sw + 0.5f, br.Height); bx += sw; }
                g.Restore(gs); py += 18 * S;
                float kx = px;
                foreach (var pt in parts)
                {
                    string t = pt.Item3 + " · " + pt.Item1.ToString("N0", CultureInfo.CurrentCulture); var ts = g.MeasureString(t, Draw.fSmall);
                    if (kx + 14 * S + ts.Width > px + pw && kx > px) break;
                    using (var sb = new SolidBrush(pt.Item2)) g.FillEllipse(sb, kx, py + 5 * S, 8 * S, 8 * S);
                    Draw.Str(g, t, Draw.fSmall, mut, kx + 12 * S, py); kx += 12 * S + ts.Width + 12 * S;
                }
                py += 30 * S;
                // IPv4 and IPv6, side by side on one bar
                string l4 = "IPv4 " + v.V4.ToString("N0", CultureInfo.CurrentCulture), l6 = "IPv6 " + v.V6.ToString("N0", CultureInfo.CurrentCulture);
                float w4 = g.MeasureString(l4, Draw.fSmall).Width, w6 = g.MeasureString(l6, Draw.fSmall).Width;
                Draw.Str(g, l4, Draw.fSmall, mut, px, py); Draw.Str(g, l6, Draw.fSmall, mut, px + pw - w6, py);
                var fb = new RectangleF(px + w4 + 10 * S, py + 6 * S, Math.Max(10 * S, pw - w4 - w6 - 20 * S), 6 * S);
                Theme.Fill(g, fb, 3 * S, Theme.Track); if (fam > 0 && v.V4 > 0) Theme.Fill(g, new RectangleF(fb.X, fb.Y, Math.Max(3 * S, fb.Width * v.V4 / fam), fb.Height), 3 * S, Theme.Blue);
            }
            return card.Bottom;
        }

        // the busiest remote addresses: app colour, address, country, port, open or not - a click copies the address
        float PaintMyNetTop(Graphics g, float x, float y, float w, MyNet.View v, Dictionary<string, int> ranks)
        {
            float px = x + 16 * S, pw = w - 32 * S, py = y + 14 * S; var rows = v.Top.Take(6).ToList();
            var card = new RectangleF(x, y, w, 14 * S + 26 * S + Math.Max(1, rows.Count) * 24 * S + 12 * S); Kit.Box(g, card, 14 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                Draw.Str(g, L.T("Busiest addresses"), Draw.fBodyB, ink, px, py); py += 26 * S;
                if (rows.Count == 0) { Draw.Str(g, L.T("Nothing seen yet"), Draw.fSmall, mut, px, py); return card.Bottom; }
                foreach (var r in rows)
                {
                    using (var db = new SolidBrush(AppColor(ranks, r.App))) g.FillEllipse(db, px, py + 5 * S, 8 * S, 8 * S);
                    string meta = (r.Cc != "" ? r.Cc.ToUpperInvariant() + " · " : "") + r.Port.ToString(CultureInfo.InvariantCulture) + " · " + (r.Open ? L.T("open") : L.T("closed"));
                    var ms = g.MeasureString(meta, Draw.fSmall);
                    using (var mb = new SolidBrush(r.Open ? Theme.Sub : Theme.Muted)) Draw.Str(g, meta, Draw.fSmall, mb, px + pw - ms.Width, py);
                    var ir = new RectangleF(px + 14 * S, py + 1 * S, pw - 20 * S - ms.Width, 20 * S);
                    Draw.Str(g, r.Ip, Draw.fMonoS, ink, ir, nf);
                    string ip = r.Ip, who = AppLabel(r.App);
                    Act(mynetCanvas, new RectangleF(px - 4 * S, py - 2 * S, pw + 8 * S, 22 * S), delegate { try { Clip.Text(ip); } catch (Exception ce) { CopyFailed(ce); } }, who + " · " + ip + " - " + L.T("Copy"));
                    py += 24 * S;
                }
            }
            return card.Bottom;
        }

        void OpenMyNetExplorer()
        {
            if (mnExplorer != null && !mnExplorer.IsDisposed) { if (mnExplorer.WindowState == FormWindowState.Minimized) mnExplorer.WindowState = FormWindowState.Normal; mnExplorer.Activate(); return; }
            if (MyNet.Current.State == MyNet.State.Idle) MyNet.Start(M, 0);
            mnExplorer = new MyNetExplorer(this); mnExplorer.FormClosed += delegate
            {
                mnExplorer = null;
                if (SecOf(tab) != "check" && MyNet.Current.Running) MyNet.Stop();   /* no window and not in the section: nothing keeps watching */
            };
            mnExplorer.Show(this);
        }
    }
}
