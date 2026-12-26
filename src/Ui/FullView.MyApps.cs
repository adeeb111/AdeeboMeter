// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "build" - the My Apps mockup): its own section.
    //   All apps (apps) - the My apps page, moved from My PC; an opened row has Passport
    //   Passport        - one app, everything kept about it (AppPassport): identity, CPU and memory, data, disk, network,
    //                     privacy, versions and crashes, its History lines
    //   Start-up        - what starts with Windows: who signed it, and since when AdeeboMeter has seen it (the watcher)
    // The app's own greys and blue; amber and red only for a problem. Nothing runs while the pages are closed.
    sealed partial class FullView
    {
        Panel passportPage, startupPage; DB passportCanvas, startupCanvas;
        Storage.App passApp; AppPassport.P pass; volatile bool passBusy; bool passFailed; string passWant = "", passWantPath = "";   /* passFailed: the last read of this app gave nothing */
        Dictionary<string, Bitmap> passIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase); readonly HashSet<string> passIconAsked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   /* the tiles' icons; let go when the page closes */
        readonly List<Tuple<RectangleF, Storage.App>> passTiles = new List<Tuple<RectangleF, Storage.App>>();   /* the tiles drawn last (the self-test) */
        List<Startup.Item> stItems; Dictionary<string, string> stSigner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); volatile bool stBusy; bool stFailed; int stGen; DateTime stAsked = DateTime.MinValue; DateTime stAt = DateTime.MinValue;

        Panel[] BuildMyAppsPages()
        {
            passportPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            passportCanvas = new DB { Name = "passportCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            passportCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, passportCanvas, () => PaintPassport(e.Graphics)); }; Wire(passportCanvas); passportPage.Controls.Add(passportCanvas);
            startupPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            startupCanvas = new DB { Name = "startupCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            startupCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, startupCanvas, () => PaintStartupPage(e.Graphics)); }; Wire(startupCanvas); startupPage.Controls.Add(startupCanvas);
            return new Panel[] { passportPage, startupPage };
        }
        void MyAppsShow()
        {
            if (passportPage == null) return;
            passportPage.Visible = tab == "passport"; startupPage.Visible = tab == "startup";
            if (tab != "passport" && (passIcons.Count > 0 || passIconAsked.Count > 0)) PassIconsDrop();
            if (tab == "passport")
            {
                if (appsList == null) try { AppsShown(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("passport apps: " + e.Message); }
                PassResolve(); PassName();
                PassOpen();
            }
            if (tab == "startup") startupCanvas.AccessibleName = L.T("Start-up");
            if (tab == "startup" && stItems == null) { if (appsList == null || myAppsLoading) AppsOpen(false); else StartupLoad(); StartupWait(); }   /* 1.1.9: kept with My apps' list (PageKeep); Check again reads it again */
        }
        // 22 Dec: an app's last passport at once, with its time (PageKeep, "page:passport": the ones opened last and the most used, made
        // again by the soft run). It is put together here only for an app that has none, or on Check again - Windows' counts and
        // the crash log can take many seconds
        void PassOpen()
        {
            if (passApp == null || pass != null && AppPassport.Same(pass.App, passApp)) return;
            if (!PageKeep.Testing && !ToolMemory.Ready) { ToolMemory.Warm(); return; }   /* KeptTick calls again */
            KeptShow("passport"); if (PassFromKept()) { passportCanvas.Invalidate(); return; }
            if (pass == null || !AppPassport.Same(pass.App, passApp)) PassBuild();
        }
        // an app asked for by name before the list was there
        void PassResolve()
        {
            if (passApp != null || passWant == "" || appsList == null) return;
            var f = AppPassport.FindAt(appsList, passWant, passWantPath); if (f != null) { passApp = f; passWant = passWantPath = ""; }
        }
        // QA-013: what a screen reader calls the page - with the app it shows
        void PassName() { string n = L.T("Passport") + (passApp != null ? " - " + passApp.Name : ""); if (passportCanvas.AccessibleName != n) passportCanvas.AccessibleName = n; }
        // from All apps, Privacy, Start-up and any other page that names an app
        internal void OpenPassport(Storage.App a) { passApp = a; pass = null; passFailed = false; passWant = passWantPath = ""; tab = "passport"; ShowTab(); SyncNav(); passportCanvas.AutoScrollPosition = Point.Empty; passportCanvas.Invalidate();   /* 22 Dec: from one app to another the page stays, so it has to be told - the click showed nothing until the new one was read */ }
        internal void OpenPassportByName(string name) { OpenPassportAt(name, ""); }
        // path: the program's full path when the page knows it (Start-up) - two apps can both have an Update.exe (QA-069)
        internal void OpenPassportAt(string name, string path)
        {
            var f = appsList != null ? AppPassport.FindAt(appsList, name, path) : null;
            if (f != null) { OpenPassport(f); return; }
            passApp = null; pass = null; passFailed = false; passWant = name ?? ""; passWantPath = path ?? ""; tab = "passport"; ShowTab(); SyncNav(); passportCanvas.AutoScrollPosition = Point.Empty; passportCanvas.Invalidate();
        }
        void PassBuild()
        {
            if (passBusy || passApp == null) return; passBusy = true; int since = ToolMemory.Epoch; var a = passApp; PageKeep.Asked("passport");
            if (PageKeep.Testing) { passBusy = false; return; }   /* the self-test: nothing is really read */
            Task.Factory.StartNew(() =>
            {
                AppPassport.P p = null;
                try { p = AppPassport.Build(a, M); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("passport: " + e.Message); }
                /* QA-060: another app was opened while this one was read - its answer is dropped and the one open now is read next */
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        passBusy = false; if (IsDisposed) return; if (since != ToolMemory.Epoch) { if (tab == "passport") PassOpen(); return; }   /* the history it read was deleted meanwhile */
                        if (AppPassport.Same(passApp, a)) { if (p != null) pass = p; passFailed = p == null; }
                        else if (passApp != null && tab == "passport") PassOpen();
                        if (p != null) { var ps = PageKeep.Add(passKept, p); passKept = ps.List; KeepOwn("passport", ps, 0, since); }
                        if (tab == "passport") passportCanvas.Invalidate();
                    });
                }
                catch (InvalidOperationException) { passBusy = false; }
            }, TaskCreationOptions.LongRunning);
        }

        // ================================================================== Passport
        void PaintPassport(Graphics g)
        {
            g.TranslateTransform(passportCanvas.AutoScrollPosition.X, passportCanvas.AutoScrollPosition.Y);
            float x = 22 * S, y = 16 * S, w = passportCanvas.ClientSize.Width - 44 * S; Begin(passportCanvas);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                var back = MsLink(g, passportCanvas, "‹ " + L.T("All apps"), x, y, delegate { tab = "apps"; ShowTab(); SyncNav(); }); y += 28 * S;
                var a = passApp; var p = pass != null && a != null && AppPassport.Same(pass.App, a) ? pass : null; bool failed = p == null && passFailed && !passBusy;
                if (a != null) { float y0 = y; y = PassTiles(g, x, y, w, true); if (y > y0) y += 14 * S; }   /* 1.1.9: the other apps, one row - a click jumps to one */
                if (a != null) y = KeptLine(g, passportCanvas, x, y, w, p == null ? DateTime.MinValue : p.At, passBusy, delegate { passIconAsked.RemoveWhere(k => !passIcons.ContainsKey(k)); AppsCrashesOld(); PassBuild(); });   /* QA-063: an icon that couldn't be read is asked for again too */   /* 1.1.9: when it was put together, and Check again */
                if (a == null)
                {
                    Txt(g, passWant != "" ? (appsList == null ? L.T("Reading your apps...") : string.Format(L.T("\"{0}\" isn't in the installed apps list."), passWant)) : appsList != null ? L.T("Pick an app below, or open one in All apps.") : L.T("Open an app in All apps to see its passport."), Draw.fBody, muted, x, y + 10 * S);
                    y = PassTiles(g, x, y + 44 * S, w, false);   /* 1.1.9: the apps worth a look, then the most used - a click opens its passport */
                    Need(passportCanvas, y + 16 * S); return;
                }
                // ---- who it is
                var hb = new RectangleF(x, y, w, 76 * S); Kit.Box(g, hb, 14 * S);
                var tile = new RectangleF(hb.X + 16 * S, hb.Y + 14 * S, 48 * S, 48 * S); Theme.Fill(g, tile, 12 * S, Theme.BlueSoft);
                PassIconsLoad(new[] { a }); Bitmap ico = PassIcon(a); if (ico != null) Img(g, ico, tile.X + 8 * S, tile.Y + 8 * S, 32 * S, 32 * S);
                else { string ch = a.Name.Length > 0 ? a.Name.Substring(0, 1).ToUpperInvariant() : "?"; var cs = g.MeasureString(ch, Draw.fHead); using (var bb = new SolidBrush(Theme.BlueText)) Txt(g, ch, Draw.fHead, bb, tile.X + (tile.Width - cs.Width) / 2, tile.Y + (tile.Height - cs.Height) / 2); }
                float tx = tile.Right + 14 * S, tw = hb.Right - tx - 16 * S;
                Txt(g, a.Name, Draw.fHead, ink, new RectangleF(tx, hb.Y + 12 * S, tw * 0.6f, 26 * S), nowrap);
                string who = string.Join(" · ", new[] { a.Publisher, a.Version != "" ? L.T("version") + " " + a.Version : "", p == null ? "" : p.Main == "" ? "" : p.Signer == "" ? L.T("no signature in its file") : string.Format(L.T("signed by {0}"), p.Signer) }.Where(z => z != ""));
                Txt(g, who, Draw.fSmall, muted, new RectangleF(tx, hb.Y + 42 * S, tw * 0.62f, 18 * S), nowrap);
                string pill = failed ? L.T("couldn't read") : p == null ? L.T("Reading...") : p.Look.Count == 0 ? L.T("Nothing to look at") : string.Format(L.T("{0} worth a look"), p.Look.Count); int plv = failed ? 1 : p == null ? 3 : p.PublisherChanged ? 2 : p.Look.Count > 0 ? 1 : 0;
                var ps = g.MeasureString(pill, Draw.fSmall); var pr = new RectangleF(hb.Right - 16 * S - ps.Width - 18 * S, hb.Y + 26 * S, ps.Width + 18 * S, 24 * S);
                Theme.Fill(g, pr, 12 * S, Theme.LvSoft(plv)); using (var pb = new SolidBrush(Theme.LvText(plv))) Txt(g, pill, Draw.fSmall, pb, pr.X + 9 * S, pr.Y + 4 * S);
                y = hb.Bottom + 14 * S;
                /* what's worth a look shows where it belongs: the amber tile or row - the pill counts them */

                // ---- four counts
                double[] run; bool running = appsRun.TryGetValue(AppKey(a), out run) && run != null;
                long disk = a.Measured >= 0 ? a.Measured : a.RegKb > 0 ? a.RegKb * 1024 : -1;
                var tiles = new[] {
                    Tuple.Create(L.T("CPU"), running && !double.IsNaN(run[1]) ? run[1].ToString("0", CultureInfo.CurrentCulture) + "%" : p != null && !double.IsNaN(p.CpuAvg) ? p.CpuAvg.ToString("0", CultureInfo.CurrentCulture) + "%" : "—", running && !double.IsNaN(run[1]) ? run[1] / 100 : p != null && !double.IsNaN(p.CpuAvg) ? p.CpuAvg / 100 : double.NaN, p == null ? "" : !double.IsNaN(p.CpuMax) ? string.Format(L.T("highest {0}% · {1} h in 30 days"), p.CpuMax.ToString("0", CultureInfo.CurrentCulture), p.Hours.ToString("0.#", CultureInfo.CurrentCulture)) : L.T("not seen running in 30 days")),
                    Tuple.Create(L.T("Memory"), running ? Storage.Size((long)run[0]) : p != null && !double.IsNaN(p.MemMaxMb) ? Storage.Size((long)(p.MemMaxMb * 1048576)) : "—", running ? run[0] / ((Program.RamGB > 0 ? Program.RamGB : 4) * 1073741824.0) : double.NaN, p == null ? "" : !double.IsNaN(p.MemMaxMb) ? string.Format(L.T("highest {0}"), Storage.Size((long)(p.MemMaxMb * 1048576))) + (p.Growing > 0 ? " · " + L.T("kept growing") : "") : ""),
                    Tuple.Create(L.T("Data in 30 days"), p != null && p.Down >= 0 ? Storage.Size(p.Down + p.Up) : "—", p != null && p.Down >= 0 && p.CapGb > 0 ? p.CapUsed : double.NaN, p == null ? "" : p.Down >= 0 ? "↓ " + Storage.Size(p.Down) + "  ↑ " + Storage.Size(p.Up) + (p.CapGb > 0 ? " · " + string.Format(L.T("limit {0} GB"), p.CapGb.ToString("0.#", CultureInfo.CurrentCulture)) : "") : p.DataRead ? L.T("not in Windows' count for this connection") : L.T("couldn't read")),
                    Tuple.Create(L.T("On disk"), disk >= 0 ? AppsSizeText(disk, AppsEstimated(a)) : "—", disk >= 0 ? disk / 10737418240.0 : double.NaN, a.Cache > 0 ? string.Format(L.T("cache {0}"), Storage.Size(a.Cache)) + (a.Data > 0 ? " · " + string.Format(L.T("data {0}"), Storage.Size(a.Data)) : "") : a.Data > 0 ? string.Format(L.T("data {0}"), Storage.Size(a.Data)) : "") };
                /* the bars: CPU of all of it, memory of this PC's memory (QA-070: it was of 4 GB on every PC), data of its limit - no limit, no bar (QA-071: 50 GB looked like one). NaN: nothing to draw */
                bool four = w >= 820 * S; int cols = four ? 4 : 2; float tg = 12 * S, tw2 = (w - (cols - 1) * tg) / cols, th = 92 * S;
                for (int i = 0; i < tiles.Length; i++)
                {
                    var t = tiles[i]; var r = new RectangleF(x + (i % cols) * (tw2 + tg), y + (i / cols) * (th + tg), tw2, th); Kit.Box(g, r, 14 * S);
                    Txt(g, t.Item1, Draw.fSmall, muted, r.X + 14 * S, r.Y + 10 * S);
                    Txt(g, t.Item2, Draw.fHead, ink, new RectangleF(r.X + 14 * S, r.Y + 28 * S, r.Width - 28 * S, 26 * S), nowrap);
                    if (!double.IsNaN(t.Item3)) MsBar(g, r.X + 14 * S, r.Y + 58 * S, r.Width - 28 * S, t.Item3, t.Item1 == L.T("Data in 30 days") && p != null && p.CapGb > 0 && t.Item3 >= 0.8 ? Theme.Amber : Theme.Blue);
                    Txt(g, t.Item4, Draw.fSmall, muted, new RectangleF(r.X + 14 * S, r.Y + 68 * S, r.Width - 28 * S, 18 * S), nowrap);
                }
                y += (tiles.Length / cols) * (th + tg) + 2 * S;
                if (p == null) { Txt(g, failed ? L.T("Couldn't put this passport together just now. Check again tries once more.") : L.T("Reading..."), Draw.fSmall, muted, x, y); Need(passportCanvas, y + 40 * S); return; }

                // ---- two columns
                bool wide = w >= 860 * S; float lw = wide ? (w - 14 * S) * 0.52f : w, rx = wide ? x + lw + 14 * S : x, rw = wide ? w - lw - 14 * S : w;
                Func<RectangleF, string, string, List<Tuple<string, string, int>>, float> Card = (r0, icon, title, rows) =>
                {
                    var r = new RectangleF(r0.X, r0.Y, r0.Width, 46 * S + rows.Count * 30 * S + 6 * S); Kit.Box(g, r, 14 * S); MsLabel(g, icon, title, r.X + 16 * S, r.Y + 14 * S);
                    float ry = r.Y + 42 * S;
                    foreach (var row in rows)
                    {
                        using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, r.X + 16 * S, ry, r.Right - 16 * S, ry);
                        Txt(g, row.Item1, Draw.fSmall, ink, new RectangleF(r.X + 16 * S, ry + 7 * S, r.Width * 0.45f, 18 * S), nowrap);
                        var vs = g.MeasureString(row.Item2, Draw.fBodyB); float vw = Math.Min(vs.Width + 2, r.Width * 0.55f - 32 * S);
                        using (var vb = new SolidBrush(row.Item3 == 1 || row.Item3 == 2 ? Theme.LvText(row.Item3) : row.Item3 == 0 ? Theme.LvText(0) : Theme.Ink)) Txt(g, row.Item2, Draw.fBodyB, vb, new RectangleF(r.Right - 16 * S - vw, ry + 6 * S, vw, 20 * S), nowrap);
                        ry += 30 * S;
                    }
                    return r.Bottom;
                };
                Func<string, string, int, Tuple<string, string, int>> Rw = (k, v, lv) => Tuple.Create(k, v, lv);
                float ly = Card(new RectangleF(x, y, lw, 0), "internet", L.T("Network"), new List<Tuple<string, string, int>> {
                    Rw(L.T("Places connected now"), p.PlacesNow < 0 ? L.T("couldn't read") : p.PlacesNow.ToString(CultureInfo.CurrentCulture), 3),
                    Rw(L.T("Waiting for connections"), p.PlacesNow < 0 ? L.T("couldn't read") : p.Ports.Count == 0 ? L.T("none from the network") : L.T("port") + " " + string.Join(", ", p.Ports.Take(5)) + (p.Ports.Count > 5 ? " +" + (p.Ports.Count - 5).ToString(CultureInfo.CurrentCulture) : ""), p.Ports.Count > 0 ? 1 : 3),
                    Rw(L.T("Calls in 30 days"), p.Calls == 0 ? "—" : p.CallsLag > 0 ? string.Format(L.T("{0} · {1} with lag spikes"), p.Calls, p.CallsLag) : p.Calls.ToString(CultureInfo.CurrentCulture), p.CallsLag > 0 ? 1 : 3) });
                ly = Card(new RectangleF(x, ly + 14 * S, lw, 0), "camera", L.T("Privacy"), new List<Tuple<string, string, int>> {
                    Rw(L.T("Camera this week"), p.Cam == 0 ? (p.CamsKept ? L.T("not used") : "—") : string.Format(L.T("used {0}× · {1} min"), p.Cam, Math.Round(p.CamMin)), 3),
                    Rw(L.T("Microphone this week"), p.Mic == 0 ? (p.CamsKept ? L.T("not used") : "—") : string.Format(L.T("used {0}× · {1} min"), p.Mic, Math.Round(p.MicMin)), 3),
                    Rw(L.T("Starts with Windows"), !p.Startup.HasValue ? L.T("couldn't read") : p.Startup.Value ? L.T("yes") : L.T("no"), 3) });
                {   /* 21 Dec (Adeeb, the GPU view): the graphics card - now, and the most of its memory held in 30 days */
                    var gs = GpuNow.Last; var ga = gs == null || !gs.Real ? null : gs.Apps.FirstOrDefault(z => AppPassport.Mine(p, z.Name)); if (gs != null && gs.Real) GpuNow.Touch();
                    ly = Card(new RectangleF(x, ly + 14 * S, lw, 0), "gpu", L.T("Graphics card"), new List<Tuple<string, string, int>> {
                        Rw(L.T("Busy now"), ga == null ? (running && gs != null && gs.Real ? "0%" : "—") : Math.Round(ga.Busy).ToString(CultureInfo.CurrentCulture) + "%", 3),
                        Rw(L.T("Graphics memory now"), ga == null || ga.DedMb < 1 ? "—" : GpuNow.Gb(ga.DedMb) + (gs != null && gs.DedTotalMb > 0 ? " · " + Math.Round(100 * ga.DedMb / gs.DedTotalMb).ToString(CultureInfo.CurrentCulture) + "%" : ""), ga != null && gs != null && gs.DedTotalMb > 0 && ga.DedMb / gs.DedTotalMb >= 0.5 ? 1 : 3),
                        Rw(L.T("Most memory held in 30 days"), double.IsNaN(p.GpuMax) ? "—" : p.GpuMax <= 0 ? L.T("not seen using it") : GpuNow.Gb(p.GpuMax), 3) });
                }
                float ry2 = wide ? y : ly + 14 * S;
                ry2 = Card(new RectangleF(rx, ry2, rw, 0), "pulse", L.T("Reliability and versions"), new List<Tuple<string, string, int>> {
                    Rw(L.T("Crashes in 30 days"), p.Crashes < 0 ? L.T("couldn't read") : p.Crashes.ToString(CultureInfo.CurrentCulture), p.Crashes > 0 ? 1 : p.Crashes == 0 ? 0 : 3),
                    Rw(L.T("Sessions where memory kept growing"), p.Growing.ToString(CultureInfo.CurrentCulture), p.Growing > 0 ? 1 : 3),
                    Rw(L.T("Versions seen"), p.Versions.Count == 0 ? "—" : string.Join(" → ", p.Versions), 3),
                    Rw(L.T("Last used"), running ? L.T("now") : p.LastUsed == DateTime.MinValue ? L.T("not seen running in 30 days") : MsWhen(p.LastUsed), 3) });
                // History's lines that name it
                var hc = new RectangleF(rx, ry2 + 14 * S, rw, 46 * S + Math.Max(1, Math.Min(6, p.History.Count)) * 26 * S + 30 * S); Kit.Box(g, hc, 14 * S);
                MsLabel(g, "clock", L.T("History"), hc.X + 16 * S, hc.Y + 14 * S);
                float hy = hc.Y + 44 * S;
                if (p.History.Count == 0) Txt(g, L.T("Nothing in History names it in 30 days"), Draw.fSmall, muted, hc.X + 16 * S, hy);
                foreach (var e in p.History.Take(6))
                {
                    Txt(g, MsWhen(e.T), Draw.fSmall, muted, new RectangleF(hc.X + 16 * S, hy, 112 * S, 18 * S), nowrap);
                    string t = e.Text; int dash = t.IndexOf(" - ", StringComparison.Ordinal); if (dash > 0) t = t.Substring(0, dash);
                    using (var eb = new SolidBrush(e.Lv == 1 || e.Lv == 2 ? Theme.LvText(e.Lv) : Theme.Ink)) Txt(g, t, Draw.fSmall, eb, new RectangleF(hc.X + 132 * S, hy, hc.Width - 148 * S, 18 * S), nowrap);
                    hy += 26 * S;
                }
                MsLink(g, passportCanvas, L.T("All in History") + " ›", hc.X + 16 * S, hc.Bottom - 26 * S, delegate { MsGo("changes"); });
                y = Math.Max(ly, hc.Bottom) + 12 * S;
                Txt(g, L.T("Matched by the app's own folder first, then by its name. Nothing new is collected for this page."), Draw.fSmall, muted, x, y); y += 30 * S;
            }
            Need(passportCanvas, y);
        }

        // ================================================================== Passport: apps as tiles
        // 1.1.9 (Adeeb, 21 Dec: "In Passport give some apps as a mid-size box so that it can be opened from there"): up to 12
        // apps, each a box with its icon, name and one line - a problem first (red, then amber), then the most hours used in 30
        // days, what runs now, the last used, the biggest. Only what is kept or already read: the list (PageKeep), its use
        // (AppsUseLoad), what runs now (AppsSample). No app open: they fill the page. One open: one row above its passport.
        //   ┌──────────────────────┐ ┌──────────────────────┐
        //   │ [ic] Microsoft Teams │ │ [ic] Steam           │
        //   │      Camera used ... │ │      used 12 h in 30 │
        //   └──────────────────────┘ └──────────────────────┘
        internal static List<Storage.App> PassPick(List<Storage.App> list, Dictionary<string, AppUse> use, ICollection<string> running, int max)
        {
            if (list == null || max <= 0) return new List<Storage.App>();
            Func<Storage.App, AppUse> U = a => { AppUse u; return use != null && use.TryGetValue(AppKey(a), out u) ? u : null; };
            return list.Where(a => a.Known > 0 || a.Install != "")   /* the list's own filter (PaintApps) */
                .Select(a => new { a, u = U(a), run = running != null && running.Contains(AppKey(a)) })
                .OrderByDescending(z => z.u == null ? 0 : z.u.Lv)
                .ThenByDescending(z => z.u == null ? 0 : z.u.Hours)
                .ThenByDescending(z => z.run)
                .ThenByDescending(z => z.u == null ? DateTime.MinValue : z.u.Last)
                .ThenByDescending(z => z.a.Known)
                .ThenBy(z => z.a.Name, StringComparer.CurrentCultureIgnoreCase)
                .Take(max).Select(z => z.a).ToList();
        }
        // the tile's one line, and its level (1 amber, 2 red, 3 plain)
        string PassTileLine(Storage.App a, AppUse u, out int lv)
        {
            lv = u != null && u.Lv > 0 ? u.Lv : 3;
            if (lv != 3) return L.T("worth a look");   /* 26 Dec: the reason was cut to "AdeeboMeter..." here; the passport says it whole */
            if (appsRun.ContainsKey(AppKey(a))) return L.T("running now");
            if (u != null && u.Hours >= 0.1) return string.Format(L.T("used {0} h in 30 days"), u.Hours.ToString("0.#", CultureInfo.CurrentCulture));
            if (u != null && u.Last != DateTime.MinValue) return string.Format(L.T("last used {0}"), MsWhen(u.Last));
            return a.Known > 0 ? string.Format(L.T("{0} on disk"), Storage.Size(a.Known)) : a.Publisher;
        }
        // the tiles from y; strip: one row, the open app left out. Returns the y under them (y itself when there are none)
        float PassTiles(Graphics g, float x, float y, float w, bool strip)
        {
            passTiles.Clear();
            var list = appsList; if (list == null) return y;
            var use = appsUse; var open = passApp;
            float gap = 12 * S, th = 68 * S; int cols = Math.Max(1, (int)((w + gap) / (164 * S + gap))); float tw = (w - (cols - 1) * gap) / cols;
            var pick = PassPick(list, use, appsRun.Keys, strip ? 2 * cols + 1 : 30).Where(z => !AppPassport.Same(z, open)).Take(strip ? 2 * cols : 30).ToList();   /* 21 Dec (Adeeb: "add more apps"): 30, and two rows above an open passport */
            if (pick.Count == 0) return y;
            PassIconsLoad(pick);
            using (var ink = new SolidBrush(Theme.Ink)) using (var letter = new SolidBrush(Theme.BlueText))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                for (int i = 0; i < pick.Count; i++)
                {
                    var a = pick[i]; AppUse u = null; if (use != null) use.TryGetValue(AppKey(a), out u);
                    var r = new RectangleF(x + (i % cols) * (tw + gap), y + (i / cols) * (th + gap), tw, th); Kit.Box(g, r, 12 * S);
                    var ic = new RectangleF(r.X + 12 * S, r.Y + (th - 40 * S) / 2, 40 * S, 40 * S); Theme.Fill(g, ic, 10 * S, Theme.BlueSoft);
                    var bmp = PassIcon(a);
                    if (bmp != null) Img(g, bmp, ic.X + 8 * S, ic.Y + 8 * S, 24 * S, 24 * S);
                    else { string ch = a.Name.Length > 0 ? a.Name.Substring(0, 1).ToUpperInvariant() : "?"; var cs = g.MeasureString(ch, Draw.fBodyB); Txt(g, ch, Draw.fBodyB, letter, ic.X + (ic.Width - cs.Width) / 2, ic.Y + (ic.Height - cs.Height) / 2); }
                    float tx = ic.Right + 10 * S, tw2 = Math.Max(10 * S, r.Right - 12 * S - tx);
                    Txt(g, a.Name, Draw.fBodyB, ink, new RectangleF(tx, r.Y + 13 * S, tw2, 20 * S), nowrap);
                    int lv; string line = PassTileLine(a, u, out lv);
                    using (var lb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Muted)) Txt(g, line ?? "", Draw.fSmall, lb, new RectangleF(tx, r.Y + 36 * S, tw2, 18 * S), nowrap);
                    var a1 = a; Act(passportCanvas, r, delegate { OpenPassport(a1); }, a.Name);
                    passTiles.Add(Tuple.Create(r, a));
                }
            return y + ((pick.Count + cols - 1) / cols) * (th + gap) - gap;
        }
        // the tiles' icons (and the open app's): the same file My apps reads, off the window's thread, once per visit
        Bitmap PassIcon(Storage.App a)
        {
            Bitmap b; string k = AppKey(a); var ai = appsIcons;
            if (ai != null && ai.TryGetValue(k, out b) && b != null) return b;
            return passIcons.TryGetValue(k, out b) ? b : null;
        }
        void PassIconsLoad(IEnumerable<Storage.App> apps)
        {
            if (PageKeep.Testing) return;
            var want = apps.Where(a => a.IconFile != "" && passIconAsked.Add(AppKey(a))).Select(a => new KeyValuePair<string, string>(AppKey(a), a.IconFile)).ToList();
            if (want.Count == 0) return; var mine = passIcons;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                var got = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in want)
                {
                    try { if (!System.IO.File.Exists(kv.Value)) continue; using (var ico = Icon.ExtractAssociatedIcon(kv.Value)) if (ico != null) got[kv.Key] = ico.ToBitmap(); }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* no icon: the tile shows its first letter */
                }
                try { BeginInvoke((Action)(() => { if (!IsDisposed && passIcons == mine) { foreach (var kv in got) if (mine.ContainsKey(kv.Key)) kv.Value.Dispose(); else mine[kv.Key] = kv.Value; if (tab == "passport" && got.Count > 0) passportCanvas.Invalidate(); } else foreach (var b in got.Values) b.Dispose(); })); }
                catch (InvalidOperationException) { foreach (var b in got.Values) b.Dispose(); }
            });
        }
        void PassIconsDrop()
        {
            var ic = passIcons; passIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase); passIconAsked.Clear();
            foreach (var b in ic.Values) if (b != null) b.Dispose();   /* light: the pictures go with the page */
        }
        // the self-test: fake kept apps - the tiles drawn, problems first, each a labelled click that opens its app; then one row
        internal string PassTilesCheck()
        {
            var bad = new List<string>(); var wasList = appsList; var wasUse = appsUse; var wasApp = passApp; var wasPass = pass; string wasWant = passWant, wasTab = tab; bool wasT = PageKeep.Testing;
            try
            {
                PageKeep.Testing = true;
                var list = new List<Storage.App>(); var use = new Dictionary<string, AppUse>(StringComparer.Ordinal);
                for (int i = 0; i < 16; i++) { var ap = new Storage.App { Name = "Test app " + i, Publisher = "Acme", Install = @"C:\Program Files\TestApp" + i, RegKb = 1024 * (i + 1) }; list.Add(ap); use[AppKey(ap)] = new AppUse { Hours = i, Last = DateTime.Now.AddDays(-i) }; }
                use[AppKey(list[3])].Lv = 1; use[AppKey(list[3])].Why = "Test amber line"; use[AppKey(list[7])].Lv = 2;
                appsList = list; appsUse = use; passApp = null; pass = null; passWant = "";
                Action paint = () => { passportCanvas.Size = new Size(1100, 900); using (var b = new Bitmap(1100, 900)) passportCanvas.DrawToBitmap(b, new Rectangle(0, 0, 1100, 900)); };
                paint();
                var t = passTiles.ToList();
                if (t.Count != 16) bad.Add(t.Count + " tiles for 16 apps (up to 30 are shown)");
                else
                {
                    if (t[0].Item2 != list[7] || t[1].Item2 != list[3]) bad.Add("the apps with a problem aren't first (red, then amber): " + t[0].Item2.Name + ", " + t[1].Item2.Name);
                    if (t[2].Item2 != list[15]) bad.Add("the most used isn't next: " + t[2].Item2.Name);
                    int amb; if (PassTileLine(list[3], use[AppKey(list[3])], out amb) != L.T("worth a look") || amb != 1) bad.Add("the amber tile doesn't say it is worth a look");
                    for (int i = 0; i < t.Count; i++) for (int j = i + 1; j < t.Count; j++) if (t[i].Item1.IntersectsWith(t[j].Item1)) bad.Add("tiles " + i + " and " + j + " overlap");
                    List<KeyValuePair<RectangleF, Action>> al; acts.TryGetValue(passportCanvas, out al);
                    foreach (var z in t)
                    {
                        var hit = al == null ? null : (Action)al.Where(kv => Math.Abs(kv.Key.X - z.Item1.X) < 1 && Math.Abs(kv.Key.Y - z.Item1.Y) < 1 && Math.Abs(kv.Key.Width - z.Item1.Width) < 1).Select(kv => kv.Value).FirstOrDefault();
                        if (hit == null) { bad.Add(z.Item2.Name + ": no click"); continue; }
                        if (!passportCanvas.Acc.Any(c => c.Item1 == z.Item2.Name)) bad.Add(z.Item2.Name + ": no label");
                    }
                    if (bad.Count == 0)
                    {
                        var want = t[2].Item2; var act = al.First(kv => Math.Abs(kv.Key.X - t[2].Item1.X) < 1 && Math.Abs(kv.Key.Y - t[2].Item1.Y) < 1).Value; act();
                        if (passApp != want) bad.Add("a click didn't open " + want.Name);
                        else
                        {
                            paint(); var s = passTiles.ToList();
                            if (s.Count == 0) bad.Add("no row of apps above an open passport");
                            else if (s.Any(z => z.Item2 == want)) bad.Add("the open app is in its own row");
                            else if (s.Select(z => (int)z.Item1.Y).Distinct().Count() > 2) bad.Add("the apps above a passport take more than two rows");
                        }
                    }
                }
                appsList = null; passApp = null; paint(); if (passTiles.Count != 0) bad.Add("tiles drawn with nothing kept");
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add(e.GetType().Name + " " + e.Message); }
            finally { appsList = wasList; appsUse = wasUse; passApp = wasApp; pass = wasPass; passWant = wasWant; PageKeep.Testing = wasT; if (tab != wasTab) { tab = wasTab; ShowTab(); } }
            return string.Join("; ", bad);
        }

        // ================================================================== All apps: last used, internet use, CPU (from what is kept)
        internal sealed class AppUse { public DateTime Last = DateTime.MinValue; public long Net = -1; public double Cpu = double.NaN, Gpu = double.NaN, Hours; public bool Look; public int Lv; public string Why = ""; }   /* Hours: used in 30 days; Lv, Why: its worst History line (Passport's tiles) */
        static volatile Dictionary<string, AppUse> appsUse; volatile bool appsUseBusy; DateTime appsUseAt = DateTime.MinValue;
        List<Storage.App> appsUseNext;   /* a list that came while the last one was worked out */
        int appsInstalled = -1, appsWeek = -1, appsIdle = -1, appsLook = -1; long appsIdleBytes, appsDisk; DateTime appsSince = DateTime.Now;
        void AppsUseLoad(List<Storage.App> list)
        {
            if (tab == "passport" && passApp == null && passWant != "") { PassResolve(); PassName(); PassOpen(); }   /* the list an app was waiting for */
            if (appsUseBusy) { appsUseNext = list; return; }   /* QA-058: the newest list is looked at when this one is done */
            if (!PageKeep.Testing) KeptUseRead();
            /* 22 Dec: 98 days of sessions and Windows' counts take seconds - the soft run works it out ("page:appuse"); here only for an app
               with no answer yet, or on Check again */
            var was = appsUse; if (was != null && (!appsUseAgain || Clock.Age(appsUseAt).TotalMinutes < 1) && list.All(a => was.ContainsKey(AppKey(a)))) { AppsProbes(list); return; }   /* QA-057: an app just installed isn't in it yet */
            appsUseBusy = true; appsUseNext = null; appsUseAgain = false; int epoch0 = ToolMemory.Epoch;
            Task.Factory.StartNew(() =>
            {
                var d = new Dictionary<string, AppUse>(StringComparer.Ordinal); DateTime since = DateTime.Now; bool ok = false; var probes = new Dictionary<string, AppPassport.P>(StringComparer.Ordinal);
                try
                {
                    d = AppsUseRead(list, probes, () => IsDisposed, out since); if (d == null) d = new Dictionary<string, AppUse>(StringComparer.Ordinal); else ok = true;
                    if (ok) { AppsProbesUse(probes); KeepOwn("appuse", PageKeep.Of(d, since), 0, epoch0); }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps use: " + e.Message); }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        appsUseBusy = false; if (IsDisposed) return; if (epoch0 != ToolMemory.Epoch) { AppsUseLoad(appsUseNext ?? list); return; }   /* the history it read was deleted meanwhile */ var next = appsUseNext; appsUseNext = null;
                        if (ok || appsUse == null) { appsUse = d; appsUseAt = DateTime.Now; appsInstalled = 0; appsSince = since; }   /* a failed read doesn't replace a good one */
                        if (tab == "apps") appsCanvas.Invalidate(); if (tab == "passport") passportCanvas.Invalidate();
                        if (next != null) AppsUseLoad(next);
                    });
                }
                catch (InvalidOperationException) { appsUseBusy = false; }
            }, TaskCreationOptions.LongRunning);
        }
        volatile bool appsUseAgain;
        // each app's use from what is kept: its sessions, Windows' counts, its History lines. Off the window's thread; null: stopped
        internal static Dictionary<string, AppUse> AppsUseRead(List<Storage.App> list, Dictionary<string, AppPassport.P> probes, Func<bool> stop, out DateTime since)
        {
            var d = new Dictionary<string, AppUse>(StringComparer.Ordinal);
            var ses = AppTrack.Read(DateTime.Now.AddDays(-98), "", ""); var data = AppBytes.Fresh(8000);
            var ev = Ledger.Events(DateTime.Now.AddDays(-30)).Where(e => (e.Lv == 1 || e.Lv == 2) && (SecWatch.Kinds.Contains(e.Kind) || e.Kind == "usage")).ToList();
            var byProg = ses.Where(c => c.Length >= 16).GroupBy(c => c[2], StringComparer.OrdinalIgnoreCase).ToList();   /* a few hundred programs, matched once per app */
            since = AppPassport.WatchedSince(ses, DateTime.Now);   /* a week more than 90 days is read, so 90 days without a hole can be told */
            foreach (var a in list)
            {
                if (stop()) return null;
                string main; var exes = AppPassport.ExesOf(a, out main); var probe = new AppPassport.P { App = a, Exes = exes }; probes[AppKey(a)] = probe;
                var rows = byProg.Where(gr => AppPassport.Mine(probe, gr.Key)).SelectMany(gr => gr).ToList();
                var p = AppPassport.Make(a, exes, main, rows, data, new List<SecWatch.Sess>(), null, ev);
                var u = new AppUse { Last = p.LastUsed, Net = p.Down >= 0 ? p.Down + p.Up : -1, Cpu = p.CpuAvg, Gpu = p.GpuMax, Look = p.History.Count > 0, Hours = p.Hours };
                var worst = p.History.OrderByDescending(e => e.Lv).ThenByDescending(e => e.T).FirstOrDefault();
                if (worst != null) { u.Lv = worst.Lv == 2 ? 2 : 1; string t = worst.Text ?? ""; int dash = t.IndexOf(" - ", StringComparison.Ordinal); u.Why = dash > 0 ? t.Substring(0, dash) : t; }
                d[AppKey(a)] = u;
            }
            return d;
        }
        void AppsProbesUse(Dictionary<string, AppPassport.P> probes) { lock (gpuProbe) { gpuProbe.Clear(); foreach (var kv in probes) gpuProbe[kv.Key] = kv.Value; } }   /* QA-059: only the apps in the list now */
        // a kept answer has no programs per app: found once for this list, behind the page (the graphics card's column needs them)
        void AppsProbes(List<Storage.App> list)
        {
            if (PageKeep.Testing) return; lock (gpuProbe) if (list.All(a => gpuProbe.ContainsKey(AppKey(a)))) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { var probes = new Dictionary<string, AppPassport.P>(StringComparer.Ordinal); foreach (var a in list) { string main; probes[AppKey(a)] = new AppPassport.P { App = a, Exes = AppPassport.ExesOf(a, out main) }; } AppsProbesUse(probes); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps programs: " + e.Message); }
            });
        }
        // 21 Dec PC test: a session is kept only once a program is busy (10% CPU or 300 MB), so Edge open and quiet all day was
        // "not seen running" while its row said "running" - an app running now is used now
        DateTime AppsLast(Storage.App a, AppUse u) { return appsRun.ContainsKey(AppKey(a)) ? DateTime.Now : u != null ? u.Last : DateTime.MinValue; }
        // the four counts, over the same apps the list shows (21 Dec PC test: "Installed 73" above "68 apps"), with what runs now
        void AppsCount(List<Storage.App> shown)
        {
            var st = appsUse; if (st == null) { appsInstalled = -1; return; }
            int week = 0, idle = 0, look = 0; long idleB = 0, disk = 0; DateTime wk = DateTime.Now.AddDays(-7), old = DateTime.Now.AddDays(-90);
            foreach (var a in shown)
            {
                AppUse u; st.TryGetValue(AppKey(a), out u); var last = AppsLast(a, u); disk += Math.Max(0, a.Known);
                if (last >= wk) week++;
                if (last == DateTime.MinValue || last < old) { idle++; idleB += Math.Max(0, a.Known); }
                if (u != null && u.Look) look++;
            }
            appsInstalled = shown.Count; appsWeek = week; appsIdle = idle; appsIdleBytes = idleB; appsLook = look; appsDisk = disk;
            var sm = appsSum; if (sm != null) { sm.Week = week; sm.Idle = idle; sm.IdleB = idleB; sm.Look = look; }   /* the Summary counts from the last soft run: it said 12 used this week, this page 17 */
        }
        // 21 Dec: is this running program (a GPU counter's process name) part of this app? - the passport's own matching, kept per app
        readonly Dictionary<string, AppPassport.P> gpuProbe = new Dictionary<string, AppPassport.P>(StringComparer.Ordinal);
        bool AppMatchesGpu(Storage.App a, string proc)
        {
            GpuNow.Touch(); AppPassport.P pr; string key = AppKey(a);
            lock (gpuProbe) if (!gpuProbe.TryGetValue(key, out pr)) return false;   /* made once per app by AppsUseLoad, off the screen's thread */
            return AppPassport.Mine(pr, proc);
        }
        string AppsUseText(Storage.App a, string sort)
        {
            var st = appsUse; AppUse u; if (st == null || !st.TryGetValue(AppKey(a), out u)) return L.T("Reading...");
            if (sort == "used") { if (appsRun.ContainsKey(AppKey(a))) return L.T("now"); return u.Last == DateTime.MinValue ? L.T("not seen running") : MsWhen(u.Last); }
            if (sort == "net") return u.Net < 0 ? "—" : Storage.Size(u.Net);
            if (sort == "gpu") return AppsGpuText(a);   /* one answer: summed over its programs, never an old reading */
            return double.IsNaN(u.Cpu) ? "—" : u.Cpu.ToString("0", CultureInfo.CurrentCulture) + "%";
        }
        internal static bool AppsIdleKnown(DateTime since, DateTime now) { return (now - since).TotalDays >= 90; }   /* QA-055: it was 85 */
        // four counts over the list: installed, on disk, not seen running in 90 days (and the space), worth a look
        float AppsSummary(Graphics g, float x, float y, float w)
        {
            var all = appsList; if (all != null) AppsCount(all.Where(a => a.Known > 0 || a.Install != "").ToList());   /* the list's own filter (PaintApps) */
            if (appsInstalled < 0) return y;
            bool full = AppsIdleKnown(appsSince, DateTime.Now);   /* under 90 days of sessions, "not in 90 days" (and "you could free") would be a guess */
            var tiles = new[] {
                Tuple.Create(L.T("Installed (no Store apps)"), appsInstalled.ToString("N0", CultureInfo.CurrentCulture), string.Format(L.T("{0} seen running this week"), appsWeek), 3),
                Tuple.Create(L.T("On disk"), Storage.Size(appsDisk), "", 3),
                full ? Tuple.Create(L.T("Not seen running in 90 days"), appsIdle.ToString("N0", CultureInfo.CurrentCulture), appsIdleBytes > 0 ? string.Format(L.T("{0} you could free"), Storage.Size(appsIdleBytes)) : "", 3)
                     : Tuple.Create(L.T("Not seen running yet"), appsIdle.ToString("N0", CultureInfo.CurrentCulture), string.Format(L.T("watching since {0}"), MsWhen(appsSince)), 3),
                Tuple.Create(L.T("Worth a look"), appsLook.ToString("N0", CultureInfo.CurrentCulture), L.T("named in a security or data line"), appsLook > 0 ? 1 : 3) };
            bool four = w >= 760 * S; int cols = four ? 4 : 2; float tg = 12 * S, tw = (w - (cols - 1) * tg) / cols, th = 74 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                for (int i = 0; i < tiles.Length; i++)
                {
                    var t = tiles[i]; var r = AppsM(new RectangleF(x + (i % cols) * (tw + tg), y + (i / cols) * (th + tg), tw, th), x, w); Kit.Box(g, r, 12 * S);
                    Txt(g, t.Item1, Draw.fSmall, muted, new RectangleF(r.X + 14 * S, r.Y + 9 * S, r.Width - 28 * S, 18 * S), nowrap);
                    using (var vb = new SolidBrush(t.Item4 == 1 ? Theme.LvText(1) : Theme.Ink)) Txt(g, t.Item2, Draw.fHead, vb, new RectangleF(r.X + 14 * S, r.Y + 27 * S, r.Width - 28 * S, 24 * S), nowrap);
                    if (t.Item3 != "") Txt(g, t.Item3, Draw.fSmall, muted, new RectangleF(r.X + 14 * S, r.Y + 51 * S, r.Width - 28 * S, 18 * S), nowrap);
                }
            return y + (tiles.Length / cols) * (th + tg) + 6 * S;
        }

        // ================================================================== Start-up
        void StartupLoad()
        {
            if (stBusy && !StartupLate(stAsked, Clock.Mono)) return; stBusy = true; int gen = ++stGen; PageKeep.Asked("startup"); if (startupCanvas != null) startupCanvas.Invalidate();
            if (PageKeep.Testing) { stBusy = false; return; }
            StartupWait();
            Task.Factory.StartNew(() =>
            {
                List<Startup.Item> l = null; var sig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try { l = Startup.List(); foreach (var full in StartupPrograms(l)) sig[full] = System.IO.File.Exists(full) ? Signed.Name(full) : "?"; }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("start-up page: " + e.Message); }
                try { BeginInvoke((Action)delegate { if (IsDisposed || gen != stGen) return; stBusy = false; stFailed = l == null; if (l != null) { stItems = l; stSigner = sig; stAt = DateTime.Now; } if (tab == "startup") startupCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
        // 22 Dec: "Reading..." has an end. The list waited for My apps' whole read, and one program on a drive that doesn't answer held it for
        // good, with no way to ask again. After 20 seconds the page says so and Check again works; an answer that still comes is shown
        internal const int StartupWaitSec = 20;
        internal static bool StartupLate(DateTime asked, DateTime now) { return asked != DateTime.MinValue && (now - asked).TotalSeconds >= StartupWaitSec; }
        void StartupWait()
        {
            stAsked = Clock.Mono; if (PageKeep.Testing) return;
            Task.Delay(StartupWaitSec * 1000 + 200).ContinueWith(t => { try { if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)delegate { if (!IsDisposed && tab == "startup" && (stItems == null || stBusy)) startupCanvas.Invalidate(); }); } catch (InvalidOperationException) { } });
        }
        // the programs whose signature is looked at, each once, 80 at most (QA-064: the 80 were counted before the doubles went).
        // A Startup-folder entry is a shortcut, not the program
        internal static List<string> StartupPrograms(IEnumerable<Startup.Item> items)
        { return items.Where(z => z.Exe != "" && z.Bucket != "StartupFolder").Select(StartupFull).Distinct(StringComparer.OrdinalIgnoreCase).Take(80).ToList(); }
        // an entry's dot: 1 new, no signature, or its file is gone; 0 signed; 3 turned off or not known (QA-065: that was green).
        // "?" (no file there) counts as gone only for a full path on this PC - "rundll32 x.dll" and a share off the VPN aren't
        // "MicrosoftEdgeAutoLaunch_5EFC0ECB77A7585FE9DCDD0B2E946A2B" is shown without its code
        internal static string StartupShown(string name) { return System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(name ?? "", "_[0-9A-Fa-f]{16,}$", ""), @"^com\.squirrel\.[^.]+\.(?=.)", ""); }   /* and "com.squirrel.Teams.Teams" is Teams */
        // watching began under a day ago (or not yet): "nothing changed in 24 hours" isn't known
        internal static bool FirstDay(DateTime since, DateTime now) { return since == DateTime.MinValue || since > now.AddHours(-24); }
        // entries shown as one line: the same program and list, a name that differs only in its code, and the same state
        internal static string StartupGroup(Startup.Item it, bool isNew) { string s = StartupShown(it.Name); return s == (it.Name ?? "") ? it.Key : (it.User ? "U" : "M") + "|" + it.Bucket + "|" + s + "|" + StartupFull(it).ToUpperInvariant() + "|" + it.Off + "|" + isNew; }
        internal static int StartupDot(Startup.Item it, bool isNew, ref string signer)
        {
            if (signer == "?") { string p = PcMore.PathOf(it); if (p == "" || PcMore.IsUnc(p)) signer = null; }
            return it.Off ? 3 : isNew || signer == "" || signer == "?" ? 1 : signer == null ? 3 : 0;
        }
        // when the watcher first saw an entry. It keeps names: two entries of one name share a line, and whose it is isn't known
        // (QA-066) - its own key (where it is and its name) is used when the watcher has written one
        internal static DateTime StartupSeen(Startup.Item it, List<Startup.Item> all, Func<string, DateTime> first)
        {
            var t = first("start|" + it.Key); if (t != DateTime.MinValue) return t;
            return all.Count(z => string.Equals(z.Name, it.Name, StringComparison.OrdinalIgnoreCase)) > 1 ? DateTime.MinValue : first("start|" + it.Name);
        }
        // 0 not known, 1 there when watching started, 2 new in the last 30 days, 3 came later than that (QA-067: that was said to be there from the start)
        internal static int StartupAge(DateTime seen, DateTime watchFrom, DateTime now)
        { return seen == DateTime.MinValue || watchFrom == DateTime.MinValue ? 0 : seen <= watchFrom.AddMinutes(1) ? 1 : (now - seen).TotalDays <= 30 ? 2 : 3; }
        // a Store app's task is watched from its own first look on: one that was there then is neither new nor there "since the start"
        internal static int StartupAgeOf(Startup.Item it, DateTime seen, DateTime watchFrom, DateTime storeFrom, DateTime now)
        { if (it.Bucket != "Store") return StartupAge(seen, watchFrom, now); int a = StartupAge(seen, storeFrom, now); return a == 1 && storeFrom > watchFrom.AddDays(1) ? 0 : a; }
        static string StartupFull(Startup.Item it)
        {
            string p = Startup.PathOf(it.Command ?? "");
            try { if (p != "" && !System.IO.Path.IsPathRooted(p)) p = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), p); } catch (ArgumentException) { }
            return p;
        }
        void PaintStartupPage(Graphics g)
        {
            g.TranslateTransform(startupCanvas.AutoScrollPosition.X, startupCanvas.AutoScrollPosition.Y);
            float x = 22 * S, y = 16 * S, w = startupCanvas.ClientSize.Width - 44 * S; Begin(startupCanvas);
            var items = stItems; var watchFrom = SecWatch.FirstSeen("base|start");
            int on = items == null ? 0 : items.Count(z => !z.Off), fresh = 0; var now = DateTime.Now;
            var rows = items == null ? null : items.Select(z => { var t = StartupSeen(z, items, SecWatch.FirstSeen); return new { it = z, seen = t, age = StartupAgeOf(z, t, watchFrom, SecWatch.FirstSeen("base|startstore"), now) }; }).OrderBy(z => z.it.Off).ThenByDescending(z => z.seen).ToList();
            if (rows != null) fresh = rows.Count(z => z.age == 2);
            /* 22 Dec: ten entries of one program that differ only in a code are one line that says ten; every count is still of entries */
            var many = rows == null ? null : rows.GroupBy(z => StartupGroup(z.it, z.age == 2)).ToDictionary(z => z.Key, z => z.Count()); if (rows != null) rows = rows.GroupBy(z => StartupGroup(z.it, z.age == 2)).Select(z => z.First()).ToList();
            var tile = new RectangleF(x, y, 34 * S, 34 * S); if (!SideLook) Theme.Fill(g, tile, 9 * S, Theme.BlueSoft); if (!SideLook) Gly(g, "clock", new RectangleF(tile.X + 8 * S, tile.Y + 8 * S, 18 * S, 18 * S), Theme.BlueText);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                if (!SideLook) Txt(g, L.T("Start-up"), Draw.fTitle, ink, x + 46 * S, y + (34 * S - Draw.fTitle.GetHeight(g)) / 2);
                bool reading = (stBusy || items == null && myAppsLoading) && !StartupLate(stAsked, Clock.Mono);
                string wait = !reading && (stFailed || StartupLate(stAsked, Clock.Mono)) ? L.T("couldn't read") : L.T("Reading..."), pill = items == null ? wait : string.Format(L.T("{0} start with Windows"), on) + (fresh > 0 ? " · " + string.Format(L.T("{0} new in 30 days"), fresh) : "");
                var ps = g.MeasureString(pill, Draw.fSmall); var pr = new RectangleF(SideLook ? x : x + w - ps.Width - 18 * S, SideLook ? y : y + 6 * S, ps.Width + 18 * S, 24 * S);
                bool say = items != null || !reading; if (say) Theme.Fill(g, pr, 12 * S, Theme.LvSoft(fresh > 0 ? 1 : 3)); if (say) using (var pb = new SolidBrush(Theme.LvText(fresh > 0 ? 1 : 3))) Txt(g, pill, Draw.fSmall, pb, pr.X + 9 * S, pr.Y + 4 * S);
                y += (SideLook ? say ? 34 : 0 : 50) * S;
                y = KeptLine(g, startupCanvas, x, y, w, items == null ? DateTime.MinValue : stAt, reading, delegate { StartupLoad(); });   /* 1.1.9: read by the soft run with My apps - when, and Check again */
                var card = new RectangleF(x, y, w, 46 * S + Math.Max(1, rows == null ? 1 : rows.Count) * 46 * S + 36 * S); Kit.Box(g, card, 14 * S);
                MsLabel(g, "pc", L.T("What starts with Windows"), card.X + 16 * S, card.Y + 14 * S);
                MsLink(g, startupCanvas, L.T("Windows' setting") + " ›", card.Right - 16 * S - g.MeasureString(L.T("Windows' setting") + " ›", Draw.fSmall).Width, card.Y + 13 * S, delegate { SecFix("ms-settings:startupapps"); });
                float ry = card.Y + 44 * S;
                if (items == null) Txt(g, wait, Draw.fSmall, muted, card.X + 16 * S, ry + 6 * S);
                else foreach (var row in rows)
                {
                    var it = row.it; var seen = row.seen; bool isNew = row.age == 2;
                    using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, card.X + 16 * S, ry, card.Right - 16 * S, ry);
                    string signer = null; if (it.Bucket != "StartupFolder") stSigner.TryGetValue(StartupFull(it), out signer);
                    int lv = StartupDot(it, isNew, ref signer);
                    Draw.LvDot(g, lv, card.X + 16 * S, ry + 17 * S, 8 * S, 8 * S);
                    using (var nb = new SolidBrush(it.Off ? Theme.Muted : Theme.Ink)) Txt(g, StartupShown(it.Name), Draw.fBodyB, nb, new RectangleF(card.X + 32 * S, ry + 5 * S, card.Width * 0.4f, 20 * S), nowrap);
                    string sub2 = string.Join(" · ", new[] { it.Bucket == "Store" ? L.T("Microsoft Store app") : "", System.IO.Path.GetFileName(it.Exe ?? ""), signer == null ? "" : signer == "?" ? L.T("file not found") : signer == "" ? L.T("no signature in its file") : signer, many[StartupGroup(it, isNew)] > 1 ? L.F("{0} entries for the same program", many[StartupGroup(it, isNew)]) : "" }.Where(z => z != ""));
                    Txt(g, sub2, Draw.fSmall, muted, new RectangleF(card.X + 32 * S, ry + 25 * S, card.Width * 0.5f, 18 * S), nowrap);
                    string right = it.Off ? L.T("turned off") : isNew ? string.Format(L.T("new since {0}"), MsWhen(seen)) : row.age == 1 ? L.T("there since AdeeboMeter started watching") : row.age == 3 ? L.T("First seen") + " " + MsWhen(seen) : "";
                    var rs = g.MeasureString(right, Draw.fSmall); using (var rb = new SolidBrush(isNew && !it.Off ? Theme.LvText(1) : Theme.Muted)) Txt(g, right, Draw.fSmall, rb, card.Right - 16 * S - rs.Width, ry + 14 * S);
                    /* QA-014, 068, 069: the whole row, named, and by the program's full path. A shortcut and a program that isn't found go by name */
                    string full = it.Bucket == "StartupFolder" ? "" : StartupFull(it), leaf = System.IO.Path.GetFileNameWithoutExtension(it.Exe ?? ""), want = full.IndexOf('\\') >= 0 || leaf == "" ? it.Name : leaf;
                    Act(startupCanvas, new RectangleF(card.X + 10 * S, ry + 2 * S, card.Width - 20 * S, 42 * S), delegate { OpenPassportAt(want, full); }, L.T("Passport") + " - " + (it.Name != "" ? it.Name : leaf));
                    ry += 46 * S;
                }
                Txt(g, (watchFrom == DateTime.MinValue ? L.T("\"New since\" starts once Watch my security has looked once.") : string.Format(L.T("Watching since {0}. A click opens the app's passport."), MsWhen(watchFrom))) + "  " + L.T("Counted: the Run lists, the Startup folders and Microsoft Store apps."), Draw.fSmall, muted, new RectangleF(card.X + 16 * S, card.Bottom - 28 * S, card.Width - 32 * S, 18 * S), nowrap);
                y = card.Bottom + 24 * S;
            }
            Need(startupCanvas, y);
        }
    }
}
