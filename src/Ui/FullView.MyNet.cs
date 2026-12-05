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
            mynetPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            mynetCanvas = new DB { Name = "mynetCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            mynetCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintMyNet(e.Graphics); }; Wire(mynetCanvas);
            mynetPage.Controls.Add(mynetCanvas);
            return mynetPage;
        }
        void MyNetShown()
        {
            if (MyNet.Current.State == MyNet.State.Idle) MyNet.Start(M, 0);   /* one snapshot: a local table read, nothing leaves the PC */
            if (Cfg.WorldCc && !RirCountry.Fresh()) { RirCountry.Refresh(); mnWaitLists = true; }
        }
        // leaving the page: the bitmap goes; leaving the section stops the watching - unless the Explorer is open
        void MyNetHidden(string next)
        {
            if (mnMapBmp != null) { mnMapBmp.Dispose(); mnMapBmp = null; mnMapKey = ""; }
            bool explorer = mnExplorer != null && !mnExplorer.IsDisposed;
            if (SecOf(next) != "check" && !explorer && MyNet.Current.Running) MyNet.Stop();
        }
        void MyNetTick()
        {
            if (mnWaitLists && !RirCountry.Busy) { mnWaitLists = false; if (Cfg.WorldCc && RirCountry.Fresh() && !MyNet.Current.Running) MyNet.Start(M, 0); if (tab == "mynet" && mynetCanvas != null) mynetCanvas.Invalidate(); }
            if (tab == "mynet" && mynetCanvas != null && MyNet.Version != mnVer) { mnVer = MyNet.Version; mynetCanvas.Invalidate(); }
        }
        static string ModeName(int secs) { return secs == MyNet.Live ? L.T("Live") : secs == 0 ? L.T("Snapshot") : secs == 30 ? L.T("30 s") : secs == 60 ? L.T("1 min") : L.T("2 min"); }
        internal static string MyNetStatus(MyNet.View v)
        {
            if (v.State == MyNet.State.Failed) return L.T("Couldn't read the connection table") + (v.Error != "" ? " - " + v.Error : "");
            if (v.State == MyNet.State.Idle) return L.T("Nothing watched yet");
            string t = TimeSpan.FromSeconds(Math.Max(0, v.Elapsed)).ToString(@"m\:ss", CultureInfo.InvariantCulture);
            if (v.Running) return v.Secs == MyNet.Live ? L.T("Watching live") + " · " + t : v.Secs > 0 ? string.Format(L.T("Watching · {0} of {1}"), t, ModeName(v.Secs)) : L.T("Taking a snapshot...");
            return v.Secs == 0 ? string.Format(L.T("Snapshot at {0}"), v.Started.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture)) : string.Format(L.T("Watched {0} · stopped"), t);
        }

        void PaintMyNet(Graphics g)
        {
            var sp = mynetCanvas.AutoScrollPosition; g.TranslateTransform(sp.X, sp.Y); Begin(mynetCanvas);
            float x = 18 * S, y = 16 * S, w = mynetCanvas.ClientSize.Width - 36 * S;
            var v = MyNet.Current;
            y = Kit.Header(g, x, y, w, "world", "My Internet", MyNetStatus(v), "dest");

            // ---- the controls: a snapshot, three timed watches, Live; Stop while it runs; the Explorer
            float bx = x, by = y;
            foreach (var m in new[] { 0, 30, 60, 120, MyNet.Live })
            {
                bool on = v.Secs == m && v.State != MyNet.State.Idle; int mm = m;
                var r = MkPill(g, m == 0 ? L.T("Snapshot") : ModeName(m), bx, by, on);
                Act(mynetCanvas, r, delegate { MyNet.Start(M, mm); mynetCanvas.Invalidate(); }, m == 0 ? L.T("Snapshot") : ModeName(m)); bx = r.Right + 8 * S;
                if (bx > x + w - 120 * S) { bx = x; by += 40 * S; }
            }
            if (v.Running && v.Secs != 0) { var r = MkPill(g, L.T("Stop"), bx, by, false); Act(mynetCanvas, r, delegate { MyNet.Stop(); }, L.T("Stop")); bx = r.Right + 8 * S; }
            {
                string el = L.T("Open Explorer") + " ›"; var es = g.MeasureString(el, Draw.fBody);
                var er = new RectangleF(Math.Max(bx, x + w - es.Width - 28 * S), by, es.Width + 28 * S, 32 * S);
                if (er.Right > x + w + 1) { by += 40 * S; er = new RectangleF(x, by, es.Width + 28 * S, 32 * S); }
                Theme.Fill(g, er, 16 * S, Theme.Blue); using (var wb = new SolidBrush(Theme.OnBlue)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(el, Draw.fBody, wb, er, cf);
                Act(mynetCanvas, er, OpenMyNetExplorer, L.T("Open Explorer"));
            }
            y = by + 46 * S;

            // ---- the countries' lists: asked here, switched on here
            if (!Cfg.WorldCc && !mnAskedNo) y = PaintMyNetAsk(g, x, y, w);
            else if (Cfg.WorldCc && (mnWaitLists || RirCountry.Busy)) { using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T("Getting the country lists (once a month)..."), Draw.fBody, mb, x, y); y += 30 * S; }

            // ---- the map, with the summary beside it (or under it on a narrow window)
            bool wide = w > 760 * S; float sideW = wide ? 280 * S : w, mapW = wide ? w - sideW - 14 * S : w, mapH = WorldMap.HeightFor(mapW - 24 * S);
            var box = new RectangleF(x, y, mapW, mapH + 52 * S); Kit.Box(g, box, 14 * S);
            var mr = new RectangleF(x + 12 * S, y + 12 * S, mapW - 24 * S, mapH);
            var places = v.Places; int topN = places.Count > 0 ? Math.Max(1, places.Max(p => p.Flows)) : 1;
            string key = (int)mr.Width + "x" + (int)mr.Height + (Theme.Dark ? "d" : "l") + string.Join(",", places.Select(p => p.Cc + ":" + (int)Math.Round(4 * Math.Log(1 + p.Flows) / Math.Log(1 + topN))));
            if (mnMapBmp == null || mnMapKey != key)
            {
                if (mnMapBmp != null) mnMapBmp.Dispose();
                mnMapBmp = new Bitmap(Math.Max(1, (int)mr.Width), Math.Max(1, (int)mr.Height)); mnMapKey = key;
                var shade = places.ToDictionary(p => p.Cc, p => p.Flows, StringComparer.OrdinalIgnoreCase);
                WorldMap.Paint(mnMapBmp, c => { int n; return shade.TryGetValue(c.Cc, out n) ? Kit.Mix(Theme.Track, Theme.Blue, 0.25f + 0.5f * (float)(Math.Log(1 + n) / Math.Log(1 + topN))) : Theme.Track; });
            }
            g.DrawImageUnscaled(mnMapBmp, (int)mr.X, (int)mr.Y);
            MyNetArcs(g, mr, v, 50, 0f);
            // the key under the map
            float ky = box.Bottom - 32 * S;
            using (var mb = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(L.T("Country = where the address is registered, not where the server stands."), Draw.fSmall, mb, new RectangleF(x + 16 * S, ky, mapW - 32 * S, 20 * S), nf);

            // ---- the side: four numbers, then the countries and the apps as bars
            float sx = wide ? box.Right + 14 * S : x, sy = wide ? y : box.Bottom + 14 * S, sw = sideW;
            sy = MyNetSide(g, sx, sy, sw, v);
            float bottom = Math.Max(box.Bottom, sy) + 24 * S;
            mynetCanvas.AutoScrollMinSize = new Size(0, (int)(bottom + 20 * S));
        }

        float PaintMyNetAsk(Graphics g, float x, float y, float w)
        {
            string t = L.T("Show which countries?"), b = L.T("Downloads the five internet registries' public address lists (once a month). Your connections are matched on this PC - no address is sent anywhere.");
            float bh = Draw.Measure(b, Draw.fSmall, (int)(w - 32 * S)).Height;
            var card = new RectangleF(x, y, w, 42 * S + bh + 58 * S); Kit.Box(g, card, 14 * S);
            Kit.Icon(g, "world", new RectangleF(x + 16 * S, y + 16 * S, 20 * S, 20 * S), Theme.BlueText);
            using (var ib = new SolidBrush(Theme.Ink)) g.DrawString(t, Draw.fHead, ib, x + 44 * S, y + 14 * S);
            using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(b, Draw.fSmall, mb, new RectangleF(x + 16 * S, y + 42 * S, w - 32 * S, bh + 4));
            var yes = MkPill(g, L.T("Yes, show countries"), x + 16 * S, card.Bottom - 46 * S, true);
            Act(mynetCanvas, yes, delegate { Cfg.WorldCc = true; Cfg.Save(); RirCountry.Refresh(); mnWaitLists = true; mynetCanvas.Invalidate(); }, L.T("Yes, show countries"));
            var no = MkPill(g, L.T("Not now"), yes.Right + 8 * S, yes.Y, false);
            Act(mynetCanvas, no, delegate { mnAskedNo = true; mynetCanvas.Invalidate(); }, L.T("Not now"));
            return card.Bottom + 20 * S;
        }

        // the lines from you to each country: thicker for more connections, stronger while some are open now
        internal void MyNetArcs(Graphics g, RectangleF mr, MyNet.View v, int max, float glow)
        {
            var me = WorldMap.Find(WorldOutages.MyCountry(M));   /* no country for this PC (Windows' region unset): the dots without the lines */
            var a = me == null ? PointF.Empty : WorldMap.Proj(me.Lon, me.Lat, mr); int topN = v.Places.Count > 0 ? Math.Max(1, v.Places.Max(p => p.Flows)) : 1;
            foreach (var p in v.Places.Take(max))
            {
                var c = WorldMap.Find(p.Cc); if (c == null || c == me) continue;
                var b = WorldMap.Proj(c.Lon, c.Lat, mr); float share = (float)(Math.Log(1 + p.Flows) / Math.Log(1 + topN));
                if (me == null) { using (var db0 = new SolidBrush(Color.FromArgb(p.Active > 0 ? 230 : 150, Theme.Blue))) g.FillEllipse(db0, b.X - (3 + 3 * share) * S, b.Y - (3 + 3 * share) * S, (6 + 6 * share) * S, (6 + 6 * share) * S); continue; }
                var mid = new PointF((a.X + b.X) / 2, Math.Min(a.Y, b.Y) - Math.Abs(b.X - a.X) * 0.18f - 6 * S);
                int alpha = (int)(70 + 120 * share + (p.Active > 0 ? 50 * glow : 0)); alpha = Math.Max(30, Math.Min(240, alpha));
                using (var pen = new Pen(Color.FromArgb(alpha, Theme.Blue), (1f + 2.2f * share) * S)) { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; g.DrawBezier(pen, a, mid, mid, b); }
                using (var db = new SolidBrush(Color.FromArgb(p.Active > 0 ? 230 : 150, Theme.Blue))) g.FillEllipse(db, b.X - 3.5f * S, b.Y - 3.5f * S, 7 * S, 7 * S);
            }
            if (me == null) return;
            using (var wb = new SolidBrush(Theme.Card)) g.FillEllipse(wb, a.X - 6 * S, a.Y - 6 * S, 12 * S, 12 * S);
            using (var bp = new Pen(Theme.Blue, 2.5f * S)) g.DrawEllipse(bp, a.X - 6 * S, a.Y - 6 * S, 12 * S, 12 * S);
        }

        float MyNetSide(Graphics g, float x, float y, float w, MyNet.View v)
        {
            var card = new RectangleF(x, y, w, 10); float py = y + 14 * S, px = x + 16 * S, pw = w - 32 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted))
            {
                // four numbers, two by two
                var nums = new[] {
                    Tuple.Create(L.T("Connections seen"), v.Unique), Tuple.Create(L.T("Open now"), v.Active),
                    Tuple.Create(L.T("Countries"), v.Places.Count), Tuple.Create(L.T("Apps"), v.Apps.Count) };
                for (int i = 0; i < nums.Length; i++)
                {
                    float cx = px + (i % 2) * (pw / 2), cy = py + (i / 2) * 50 * S;
                    g.DrawString(nums[i].Item1, Draw.fSmall, mut, cx, cy);
                    g.DrawString(nums[i].Item2.ToString("N0", CultureInfo.CurrentCulture), Draw.fHead, ink, cx, cy + 18 * S);
                }
                py += 106 * S;
                if (v.Truncated > 0) { g.DrawString(string.Format(L.T("{0} more counted, not kept in detail"), v.Truncated.ToString("N0", CultureInfo.CurrentCulture)), Draw.fSmall, mut, px, py); py += 22 * S; }
                // countries
                py = MyNetBars(g, px, py, pw, L.T("Countries"), v.Places.Take(6).Select(p => Tuple.Create(CountryName(p.Cc), p.Flows)).ToList(), Math.Max(1, v.Places.Count > 0 ? v.Places[0].Flows : 1));
                if (v.NoList > 0 && v.Places.Count == 0) { g.DrawString(L.T("Countries show once the lists are on"), Draw.fSmall, mut, px, py); py += 22 * S; }
                if (v.Unplaced > 0) { g.DrawString(string.Format(L.T("{0} with no country"), v.Unplaced), Draw.fSmall, mut, px, py); py += 22 * S; }
                py += 6 * S;
                // apps
                py = MyNetBars(g, px, py, pw, L.T("Apps"), v.Apps.Take(6).Select(a => Tuple.Create(a.Name == "?" ? L.T("Unknown app") : a.Name, a.Flows)).ToList(), Math.Max(1, v.Apps.Count > 0 ? v.Apps[0].Flows : 1));
            }
            card.Height = py - y + 8 * S;
            Theme.Stroke(g, card, 14 * S, Theme.Line, 1);
            return card.Bottom;
        }
        float MyNetBars(Graphics g, float x, float y, float w, string title, List<Tuple<string, int>> rows, int top)
        {
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                g.DrawString(title, Draw.fBodyB, ink, x, y); y += 26 * S;
                float lw = Math.Min(120 * S, w * 0.4f), nw = 44 * S, bw = w - lw - nw - 8 * S;
                foreach (var r in rows)
                {
                    g.DrawString(r.Item1, Draw.fSmall, ink, new RectangleF(x, y, lw - 6 * S, 20 * S), nf);
                    Theme.Fill(g, new RectangleF(x + lw, y + 6 * S, bw, 6 * S), 3 * S, Theme.Track);
                    Theme.Fill(g, new RectangleF(x + lw, y + 6 * S, Math.Max(3 * S, bw * r.Item2 / (float)top), 6 * S), 3 * S, Theme.Blue);
                    var ns = r.Item2.ToString("N0", CultureInfo.CurrentCulture); var sz = g.MeasureString(ns, Draw.fSmall);
                    g.DrawString(ns, Draw.fSmall, mut, x + w - sz.Width, y);
                    y += 22 * S;
                }
            }
            return y + 6 * S;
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
