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
        Storage.App passApp; AppPassport.P pass; volatile bool passBusy; string passWant = "";
        List<Startup.Item> stItems; Dictionary<string, string> stSigner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); volatile bool stBusy; DateTime stAt = DateTime.MinValue;

        Panel[] BuildMyAppsPages()
        {
            passportPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            passportCanvas = new DB { Name = "passportCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            passportCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, passportCanvas, () => PaintPassport(e.Graphics)); }; Wire(passportCanvas); passportPage.Controls.Add(passportCanvas);
            startupPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            startupCanvas = new DB { Name = "startupCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            startupCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, startupCanvas, () => PaintStartupPage(e.Graphics)); }; Wire(startupCanvas); startupPage.Controls.Add(startupCanvas);
            return new Panel[] { passportPage, startupPage };
        }
        void MyAppsShow()
        {
            if (passportPage == null) return;
            passportPage.Visible = tab == "passport"; startupPage.Visible = tab == "startup";
            if (tab == "passport")
            {
                if (appsList == null) try { AppsShown(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("passport apps: " + e.Message); }
                if (passApp == null && passWant != "" && appsList != null) { var f = AppPassport.Find(appsList, passWant); if (f != null) { passApp = f; passWant = ""; } }
                if (passApp != null && (pass == null || pass.App != passApp || Clock.Age(pass.At).TotalMinutes >= 5)) PassBuild();
            }
            if (tab == "startup" && (stItems == null || Clock.Age(stAt).TotalMinutes >= 5)) StartupLoad();
        }
        // from All apps, Privacy, Start-up and any other page that names an app
        internal void OpenPassport(Storage.App a) { passApp = a; pass = null; passWant = ""; tab = "passport"; ShowTab(); SyncNav(); passportCanvas.AutoScrollPosition = Point.Empty; }
        internal void OpenPassportByName(string name)
        {
            var f = appsList != null ? AppPassport.Find(appsList, name) : null;
            if (f != null) { OpenPassport(f); return; }
            passApp = null; pass = null; passWant = name ?? ""; tab = "passport"; ShowTab(); SyncNav(); passportCanvas.AutoScrollPosition = Point.Empty;
        }
        void PassBuild()
        {
            if (passBusy || passApp == null) return; passBusy = true; var a = passApp;
            Task.Factory.StartNew(() =>
            {
                AppPassport.P p = null;
                try { p = AppPassport.Build(a, M); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("passport: " + e.Message); }
                finally { passBusy = false; }
                try { BeginInvoke((Action)delegate { if (IsDisposed) return; if (p != null && passApp == a) pass = p; if (tab == "passport") passportCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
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
                var a = passApp; var p = pass != null && pass.App == a ? pass : null;
                if (a == null)
                {
                    Txt(g, passWant != "" ? (appsList == null ? L.T("Reading your apps...") : string.Format(L.T("\"{0}\" isn't in the installed apps list."), passWant)) : L.T("Open an app in All apps to see its passport."), Draw.fBody, muted, x, y + 10 * S);
                    Need(passportCanvas, y + 60 * S); return;
                }
                // ---- who it is
                var hb = new RectangleF(x, y, w, 76 * S); Kit.Box(g, hb, 14 * S);
                var tile = new RectangleF(hb.X + 16 * S, hb.Y + 14 * S, 48 * S, 48 * S); Theme.Fill(g, tile, 12 * S, Theme.BlueSoft);
                Bitmap ico; if (appsIcons != null && appsIcons.TryGetValue(AppKey(a), out ico) && ico != null) Img(g, ico, tile.X + 8 * S, tile.Y + 8 * S, 32 * S, 32 * S);
                else { string ch = a.Name.Length > 0 ? a.Name.Substring(0, 1).ToUpperInvariant() : "?"; var cs = g.MeasureString(ch, Draw.fHead); using (var bb = new SolidBrush(Theme.BlueText)) Txt(g, ch, Draw.fHead, bb, tile.X + (tile.Width - cs.Width) / 2, tile.Y + (tile.Height - cs.Height) / 2); }
                float tx = tile.Right + 14 * S, tw = hb.Right - tx - 16 * S;
                Txt(g, a.Name, Draw.fHead, ink, new RectangleF(tx, hb.Y + 12 * S, tw * 0.6f, 26 * S), nowrap);
                string who = string.Join(" · ", new[] { a.Publisher, a.Version != "" ? L.T("version") + " " + a.Version : "", p == null ? "" : p.Main == "" ? "" : p.Signer == "" ? L.T("no signature in its file") : string.Format(L.T("signed by {0}"), p.Signer) }.Where(z => z != ""));
                Txt(g, who, Draw.fSmall, muted, new RectangleF(tx, hb.Y + 42 * S, tw * 0.62f, 18 * S), nowrap);
                string pill = p == null ? L.T("Reading...") : p.Look.Count == 0 ? L.T("Nothing to look at") : string.Format(L.T("{0} worth a look"), p.Look.Count); int plv = p == null ? 3 : p.PublisherChanged ? 2 : p.Look.Count > 0 ? 1 : 0;
                var ps = g.MeasureString(pill, Draw.fSmall); var pr = new RectangleF(hb.Right - 16 * S - ps.Width - 18 * S, hb.Y + 26 * S, ps.Width + 18 * S, 24 * S);
                Theme.Fill(g, pr, 12 * S, Theme.LvSoft(plv)); using (var pb = new SolidBrush(Theme.LvText(plv))) Txt(g, pill, Draw.fSmall, pb, pr.X + 9 * S, pr.Y + 4 * S);
                y = hb.Bottom + 14 * S;
                /* what's worth a look shows where it belongs: the amber tile or row - the pill counts them */

                // ---- four counts
                double[] run; bool running = appsRun.TryGetValue(AppKey(a), out run) && run != null;
                long disk = a.Measured >= 0 ? a.Measured : a.RegKb > 0 ? a.RegKb * 1024 : -1;
                var tiles = new[] {
                    Tuple.Create(L.T("CPU"), running && !double.IsNaN(run[1]) ? run[1].ToString("0", CultureInfo.CurrentCulture) + "%" : p != null && !double.IsNaN(p.CpuAvg) ? p.CpuAvg.ToString("0", CultureInfo.CurrentCulture) + "%" : "—", running && !double.IsNaN(run[1]) ? run[1] / 100 : p != null && !double.IsNaN(p.CpuAvg) ? p.CpuAvg / 100 : 0, p == null ? "" : !double.IsNaN(p.CpuMax) ? string.Format(L.T("highest {0}% · {1} h in 30 days"), p.CpuMax.ToString("0", CultureInfo.CurrentCulture), p.Hours.ToString("0.#", CultureInfo.CurrentCulture)) : L.T("not seen running in 30 days")),
                    Tuple.Create(L.T("Memory"), running ? Storage.Size((long)run[0]) : p != null && !double.IsNaN(p.MemMaxMb) ? Storage.Size((long)(p.MemMaxMb * 1048576)) : "—", running ? run[0] / 4294967296.0 : 0, p == null ? "" : !double.IsNaN(p.MemMaxMb) ? string.Format(L.T("highest {0}"), Storage.Size((long)(p.MemMaxMb * 1048576))) + (p.Growing > 0 ? " · " + L.T("kept growing") : "") : ""),
                    Tuple.Create(L.T("Data in 30 days"), p != null && p.Down >= 0 ? Storage.Size(p.Down + p.Up) : "—", p != null && p.Down >= 0 ? (p.CapGb > 0 ? (p.Down + p.Up) / (p.CapGb * 1073741824.0) : (p.Down + p.Up) / 53687091200.0) : 0, p == null ? "" : p.Down >= 0 ? "↓ " + Storage.Size(p.Down) + "  ↑ " + Storage.Size(p.Up) + (p.CapGb > 0 ? " · " + string.Format(L.T("limit {0} GB"), p.CapGb.ToString("0.#", CultureInfo.CurrentCulture)) : "") : L.T("not in Windows' count for this connection")),
                    Tuple.Create(L.T("On disk"), disk >= 0 ? AppsSizeText(disk, AppsEstimated(a)) : "—", disk >= 0 ? disk / 10737418240.0 : 0, a.Cache > 0 ? string.Format(L.T("cache {0}"), Storage.Size(a.Cache)) + (a.Data > 0 ? " · " + string.Format(L.T("data {0}"), Storage.Size(a.Data)) : "") : a.Data > 0 ? string.Format(L.T("data {0}"), Storage.Size(a.Data)) : "") };
                bool four = w >= 820 * S; int cols = four ? 4 : 2; float tg = 12 * S, tw2 = (w - (cols - 1) * tg) / cols, th = 92 * S;
                for (int i = 0; i < tiles.Length; i++)
                {
                    var t = tiles[i]; var r = new RectangleF(x + (i % cols) * (tw2 + tg), y + (i / cols) * (th + tg), tw2, th); Kit.Box(g, r, 14 * S);
                    Txt(g, t.Item1, Draw.fSmall, muted, r.X + 14 * S, r.Y + 10 * S);
                    Txt(g, t.Item2, Draw.fHead, ink, new RectangleF(r.X + 14 * S, r.Y + 28 * S, r.Width - 28 * S, 26 * S), nowrap);
                    MsBar(g, r.X + 14 * S, r.Y + 58 * S, r.Width - 28 * S, t.Item3, t.Item1 == L.T("Data in 30 days") && p != null && p.CapGb > 0 && t.Item3 >= 0.8 ? Theme.Amber : Theme.Blue);
                    Txt(g, t.Item4, Draw.fSmall, muted, new RectangleF(r.X + 14 * S, r.Y + 68 * S, r.Width - 28 * S, 18 * S), nowrap);
                }
                y += (tiles.Length / cols) * (th + tg) + 2 * S;
                if (p == null) { Txt(g, L.T("Reading..."), Draw.fSmall, muted, x, y); Need(passportCanvas, y + 40 * S); return; }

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
                    Rw(L.T("Places connected now"), p.PlacesNow < 0 ? "—" : p.PlacesNow.ToString(CultureInfo.CurrentCulture), 3),
                    Rw(L.T("Waiting for connections"), p.Ports.Count == 0 ? L.T("none from the network") : L.T("port") + " " + string.Join(", ", p.Ports), p.Ports.Count > 0 ? 1 : 3),
                    Rw(L.T("Calls in 30 days"), p.Calls == 0 ? "—" : p.CallsLag > 0 ? string.Format(L.T("{0} · {1} with lag spikes"), p.Calls, p.CallsLag) : p.Calls.ToString(CultureInfo.CurrentCulture), p.CallsLag > 0 ? 1 : 3) });
                ly = Card(new RectangleF(x, ly + 14 * S, lw, 0), "camera", L.T("Privacy"), new List<Tuple<string, string, int>> {
                    Rw(L.T("Camera this week"), p.Cam == 0 ? L.T("not used") : string.Format(L.T("used {0}× · {1} min"), p.Cam, Math.Round(p.CamMin)), 3),
                    Rw(L.T("Microphone this week"), p.Mic == 0 ? L.T("not used") : string.Format(L.T("used {0}× · {1} min"), p.Mic, Math.Round(p.MicMin)), 3),
                    Rw(L.T("Starts with Windows"), p.Startup ? L.T("yes") : L.T("no"), 3) });
                {   /* 21 Dec (Adeeb, the GPU view): the graphics card - now, and the most of its memory held in 30 days */
                    var gs = GpuNow.Last; var ga = gs == null || !gs.Real ? null : gs.Apps.FirstOrDefault(z => AppPassport.Mine(p, z.Name)); if (gs != null && gs.Real) GpuNow.Touch();
                    ly = Card(new RectangleF(x, ly + 14 * S, lw, 0), "gpu", L.T("Graphics card"), new List<Tuple<string, string, int>> {
                        Rw(L.T("Busy now"), ga == null ? (running ? "0%" : "—") : Math.Round(ga.Busy).ToString(CultureInfo.CurrentCulture) + "%", 3),
                        Rw(L.T("Graphics memory now"), ga == null || ga.DedMb < 1 ? "—" : GpuNow.Gb(ga.DedMb) + (gs != null && gs.DedTotalMb > 0 ? " · " + Math.Round(100 * ga.DedMb / gs.DedTotalMb).ToString(CultureInfo.CurrentCulture) + "%" : ""), ga != null && gs != null && gs.DedTotalMb > 0 && ga.DedMb / gs.DedTotalMb >= 0.5 ? 1 : 3),
                        Rw(L.T("Most memory held in 30 days"), double.IsNaN(p.GpuMax) || p.GpuMax <= 0 ? L.T("not seen using it") : GpuNow.Gb(p.GpuMax), 3) });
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

        // ================================================================== All apps: last used, internet use, CPU (from what is kept)
        internal sealed class AppUse { public DateTime Last = DateTime.MinValue; public long Net = -1; public double Cpu = double.NaN, Gpu = double.NaN; public bool Look; }
        static volatile Dictionary<string, AppUse> appsUse; volatile bool appsUseBusy; DateTime appsUseAt = DateTime.MinValue;
        int appsInstalled = -1, appsWeek = -1, appsIdle = -1, appsLook = -1; long appsIdleBytes, appsDisk; DateTime appsSince = DateTime.Now;
        void AppsUseLoad(List<Storage.App> list)
        {
            if (appsUseBusy || appsUse != null && Clock.Age(appsUseAt).TotalMinutes < 10) return; appsUseBusy = true;
            Task.Factory.StartNew(() =>
            {
                var d = new Dictionary<string, AppUse>(StringComparer.Ordinal); DateTime since = DateTime.Now;
                try
                {
                    var ses = AppTrack.Read(DateTime.Now.AddDays(-90), "", ""); var data = AppBytes.Fresh(8000);
                    var ev = Ledger.Events(DateTime.Now.AddDays(-30)).Where(e => (e.Lv == 1 || e.Lv == 2) && (SecWatch.Kinds.Contains(e.Kind) || e.Kind == "usage")).ToList();
                    var byProg = ses.Where(c => c.Length >= 16).GroupBy(c => c[2], StringComparer.OrdinalIgnoreCase).ToList();   /* a few hundred programs, matched once per app */
                    DateTime first = DateTime.MaxValue; foreach (var c in ses) { DateTime t0; if (DateTime.TryParseExact(c[0], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t0) && t0 < first) first = t0; }
                    since = first == DateTime.MaxValue ? DateTime.Now : first;
                    foreach (var a in list)
                    {
                        string main; var exes = AppPassport.ExesOf(a, out main); var probe = new AppPassport.P { App = a, Exes = exes }; lock (gpuProbe) gpuProbe[AppKey(a)] = probe;
                        var rows = byProg.Where(gr => AppPassport.Mine(probe, gr.Key)).SelectMany(gr => gr).ToList();
                        var p = AppPassport.Make(a, exes, main, rows, data, new List<SecWatch.Sess>(), null, ev);
                        var u = new AppUse { Last = p.LastUsed, Net = p.Down >= 0 ? p.Down + p.Up : -1, Cpu = p.CpuAvg, Gpu = p.GpuMax, Look = p.History.Count > 0 };
                        d[AppKey(a)] = u;
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("apps use: " + e.Message); }
                appsUseBusy = false;
                try { BeginInvoke((Action)delegate { if (IsDisposed) return; appsUse = d; appsUseAt = DateTime.Now; appsInstalled = 0; appsSince = since; if (tab == "apps") appsCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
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
            if (sort == "gpu") { var gs = GpuNow.Last; var ga = gs == null ? null : gs.Apps.FirstOrDefault(z => AppMatchesGpu(a, z.Name)); return ga != null && ga.DedMb >= 16 ? GpuNow.Gb(ga.DedMb) + " · " + L.T("now") : double.IsNaN(u.Gpu) || u.Gpu <= 0 ? "—" : GpuNow.Gb(u.Gpu) + " · " + L.T("most held"); }
            return double.IsNaN(u.Cpu) ? "—" : u.Cpu.ToString("0", CultureInfo.CurrentCulture) + "%";
        }
        // four counts over the list: installed, on disk, not seen running in 90 days (and the space), worth a look
        float AppsSummary(Graphics g, float x, float y, float w)
        {
            var all = appsList; if (all != null) AppsCount(all.Where(a => a.Known > 0 || a.Install != "").ToList());   /* the list's own filter (PaintApps) */
            if (appsInstalled < 0) return y;
            bool full = (DateTime.Now - appsSince).TotalDays >= 85;   /* under 90 days of sessions, "not in 90 days" (and "you could free") would be a guess */
            var tiles = new[] {
                Tuple.Create(L.T("Installed"), appsInstalled.ToString("N0", CultureInfo.CurrentCulture), string.Format(L.T("{0} seen running this week"), appsWeek), 3),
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
            if (stBusy) return; stBusy = true;
            Task.Factory.StartNew(() =>
            {
                List<Startup.Item> l = null; var sig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try { l = Startup.List(); foreach (var it in l.Where(z => z.Exe != "" && z.Bucket != "StartupFolder").Take(80))   /* a Startup-folder entry is a shortcut, not the program */ { string full = StartupFull(it); if (!sig.ContainsKey(full)) sig[full] = System.IO.File.Exists(full) ? Signed.Name(full) : "?"; } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("start-up page: " + e.Message); }
                finally { stBusy = false; }
                try { BeginInvoke((Action)delegate { if (IsDisposed) return; if (l != null) { stItems = l; stSigner = sig; stAt = DateTime.Now; } if (tab == "startup") startupCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
        // the program's full path: a bare name ("SecurityHealthSystray.exe") is Windows' own, in System32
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
            int on = items == null ? 0 : items.Count(z => !z.Off), fresh = items == null ? 0 : items.Count(z => { var t = SecWatch.FirstSeen("start|" + z.Name); return t != DateTime.MinValue && watchFrom != DateTime.MinValue && t > watchFrom.AddMinutes(1) && (DateTime.Now - t).TotalDays <= 30; });
            var tile = new RectangleF(x, y, 34 * S, 34 * S); Theme.Fill(g, tile, 9 * S, Theme.BlueSoft); Gly(g, "clock", new RectangleF(tile.X + 8 * S, tile.Y + 8 * S, 18 * S, 18 * S), Theme.BlueText);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                Txt(g, L.T("Start-up"), Draw.fHead, ink, x + 46 * S, y + 4 * S);
                string pill = items == null ? L.T("Reading...") : string.Format(L.T("{0} start with Windows"), on) + (fresh > 0 ? " · " + string.Format(L.T("{0} new in 30 days"), fresh) : "");
                var ps = g.MeasureString(pill, Draw.fSmall); var pr = new RectangleF(x + w - ps.Width - 18 * S, y + 6 * S, ps.Width + 18 * S, 24 * S);
                Theme.Fill(g, pr, 12 * S, Theme.LvSoft(fresh > 0 ? 1 : 3)); using (var pb = new SolidBrush(Theme.LvText(fresh > 0 ? 1 : 3))) Txt(g, pill, Draw.fSmall, pb, pr.X + 9 * S, pr.Y + 4 * S);
                y += 50 * S;
                var card = new RectangleF(x, y, w, 46 * S + Math.Max(1, items == null ? 1 : items.Count) * 46 * S + 36 * S); Kit.Box(g, card, 14 * S);
                MsLabel(g, "pc", L.T("What starts with Windows"), card.X + 16 * S, card.Y + 14 * S);
                MsLink(g, startupCanvas, L.T("Windows' setting") + " ›", card.Right - 16 * S - g.MeasureString(L.T("Windows' setting") + " ›", Draw.fSmall).Width, card.Y + 15 * S, delegate { SecFix("ms-settings:startupapps"); });
                float ry = card.Y + 44 * S;
                if (items == null) Txt(g, L.T("Reading..."), Draw.fSmall, muted, card.X + 16 * S, ry + 6 * S);
                else foreach (var it in items.OrderBy(z => z.Off).ThenByDescending(z => SecWatch.FirstSeen("start|" + z.Name)))
                {
                    using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, card.X + 16 * S, ry, card.Right - 16 * S, ry);
                    var seen = SecWatch.FirstSeen("start|" + it.Name); bool isNew = seen != DateTime.MinValue && watchFrom != DateTime.MinValue && seen > watchFrom.AddMinutes(1) && (DateTime.Now - seen).TotalDays <= 30;
                    string signer = null; if (it.Bucket != "StartupFolder") stSigner.TryGetValue(StartupFull(it), out signer);
                    int lv = it.Off ? 3 : isNew ? 1 : signer == "" ? 1 : 0;
                    Draw.LvDot(g, lv, card.X + 16 * S, ry + 17 * S, 8 * S, 8 * S);
                    using (var nb = new SolidBrush(it.Off ? Theme.Muted : Theme.Ink)) Txt(g, it.Name, Draw.fBodyB, nb, new RectangleF(card.X + 32 * S, ry + 5 * S, card.Width * 0.4f, 20 * S), nowrap);
                    string sub2 = string.Join(" · ", new[] { System.IO.Path.GetFileName(it.Exe ?? ""), signer == null ? "" : signer == "?" ? L.T("file not found") : signer == "" ? L.T("no signature in its file") : signer }.Where(z => z != ""));
                    Txt(g, sub2, Draw.fSmall, muted, new RectangleF(card.X + 32 * S, ry + 25 * S, card.Width * 0.5f, 18 * S), nowrap);
                    string right = it.Off ? L.T("turned off") : isNew ? string.Format(L.T("new since {0}"), MsWhen(seen)) : seen != DateTime.MinValue ? L.T("there since AdeeboMeter started watching") : "";
                    var rs = g.MeasureString(right, Draw.fSmall); using (var rb = new SolidBrush(isNew && !it.Off ? Theme.LvText(1) : Theme.Muted)) Txt(g, right, Draw.fSmall, rb, card.Right - 16 * S - rs.Width, ry + 14 * S);
                    var it0 = it; Act(startupCanvas, new RectangleF(card.X + 10 * S, ry + 2 * S, card.Width * 0.55f, 42 * S), delegate { OpenPassportByName(System.IO.Path.GetFileNameWithoutExtension(it0.Exe ?? "") != "" ? System.IO.Path.GetFileNameWithoutExtension(it0.Exe) : it0.Name); });
                    ry += 46 * S;
                }
                Txt(g, watchFrom == DateTime.MinValue ? L.T("\"New since\" starts once Watch my security has looked once.") : string.Format(L.T("Watching since {0}. A click opens the app's passport."), MsWhen(watchFrom)), Draw.fSmall, muted, new RectangleF(card.X + 16 * S, card.Bottom - 28 * S, card.Width - 32 * S, 18 * S), nowrap);
                y = card.Bottom + 24 * S;
            }
            Need(startupCanvas, y);
        }
    }
}
