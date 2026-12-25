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
    // 21 Dec (Adeeb: "ok good build all" - the My Security mockup): its own section, five pages.
    //   Overview (secview) - the checkup's ring and locks (its kept answers - nothing is checked again), the PC checks that moved
    //                        here from PC Care, what changed in the last 24 hours (History: SecWatch.Kinds), today's counts and
    //                        the camera and microphone today
    //   Connections (conn) - moved from My PC, unchanged
    //   Privacy            - each use of the camera and the microphone (SecWatch keeps them), and location's last use
    //   Checkup (security) - the old Security page, unchanged
    //   World              - a snapshot of where web attacks are aimed and come from (WorldThreats, only on Refresh) and the
    //                        flaws attacked this week, matched with this PC's apps
    // The app's own greys and blue; amber and red only for a problem. No animation. Nothing runs while the pages are closed.
    sealed partial class FullView
    {
        Panel secviewPage, privacyPage, worldPage; DB secviewCanvas, privacyCanvas, worldCanvas;
        List<Ledger.E> msChanges = new List<Ledger.E>(); List<SecWatch.Sess> msSess = new List<SecWatch.Sess>(); List<PcKnows.Use> msLoc = new List<PcKnows.Use>();
        DateTime msMark = DateTime.MinValue; Dictionary<string, object> msBA; int msAwayVer = -1;
        int msOnline = -1, msListen = -1, msVer = -1; DateTime msRead = DateTime.MinValue; volatile bool msBusy;
        string thrMode = "target", thrMsg = "", thrCc = ""; volatile bool thrBusy; Bitmap thrBmp; string thrKey = "";
        List<WorldThreats.Flaw> thrFlaws; bool thrFlawList; DateTime thrFlawsAt = DateTime.MinValue; volatile bool thrFlawsBusy;

        internal static string SecOfForTest(string page) { return SecOf(page); }
        internal static string[][] CareCardsForTest() { return CareCards; }
        Panel[] BuildMySecPages()
        {
            secviewPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            secviewCanvas = new DB { Name = "secviewCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            secviewCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, secviewCanvas, () => PaintSecView(e.Graphics)); }; Wire(secviewCanvas); secviewPage.Controls.Add(secviewCanvas);
            privacyPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            privacyCanvas = new DB { Name = "privacyCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            privacyCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, privacyCanvas, () => PaintPrivacy(e.Graphics)); }; Wire(privacyCanvas); privacyPage.Controls.Add(privacyCanvas);
            worldPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            worldCanvas = new DB { Name = "worldCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            worldCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); MirPaint(e.Graphics, worldCanvas, () => PaintWorld(e.Graphics)); }; Wire(worldCanvas); worldPage.Controls.Add(worldCanvas);
            return new Panel[] { secviewPage, privacyPage, worldPage };
        }
        // from ShowTab: which page shows, and what each needs when it opens
        void MySecShow()
        {
            if (secviewPage == null) return;
            secviewPage.Visible = tab == "secview"; privacyPage.Visible = tab == "privacy"; worldPage.Visible = tab == "world";
            if (tab == "secview") { MsLocks(); KeptShow("secview"); MsReadSoon(true); }
            if (tab == "privacy") { KeptShow("privacy"); MsReadSoon(true); }
            if (tab == "world") { if (thrCc == "") thrCc = WorldOutages.MyCountry(); WorldFlawsSoon(); }
            else if (thrBmp != null) { thrBmp.Dispose(); thrBmp = null; thrKey = ""; }   /* potato PCs: the map's bitmap goes with the page */
        }
        void MySecTick()
        {
            if (secviewPage == null || !Visible) return;
            if (tab == "secview" || tab == "privacy") { if (SecWatch.Ver != msVer || Clock.Since(msRead).TotalSeconds >= 30) MsReadSoon(false); if (Away.Ver != msAwayVer) { msAwayVer = Away.Ver; secviewCanvas.Invalidate(); } }
        }
        // the checkup's ring from its kept answers, when the Checkup page hasn't drawn it yet this run
        void MsLocks() { if (!secBusy) SecFromKept(); }
        DateTime msAt = DateTime.MinValue;   /* when the day shown was read */
        bool MsOld { get { return msAt != DateTime.MinValue && Clock.Age(msAt).TotalMinutes >= 2; } }
        // a kept day onto Overview and Privacy: nothing in it is "in use now", and a change over a day old is no longer in "24 hours"
        void SecDayUse(PageKeep.SecDay d, DateTime at)
        {
            PageKeep.Closed(d, at); d.Changes.RemoveAll(e => (DateTime.Now - e.T).TotalHours > 24);
            msChanges = d.Changes; msSess = d.Sess; msLoc = d.Loc; msOnline = d.Online; msListen = d.Listen; msAt = at; msVer = Math.Max(0, msVer);
        }
        void MsReadSoon(bool now)
        {
            if (msBusy) return; if (!now && Clock.Since(msRead).TotalSeconds < 5) return;
            msBusy = true; msRead = DateTime.UtcNow; int since = ToolMemory.Epoch, ver = SecWatch.Ver;
            Task.Factory.StartNew(() =>
            {
                try
                {
                    var sd = PageKeep.ReadSecDay(M);
                    var mark = BeforeAfter.Mark; Dictionary<string, object> ba = null; try { ba = BeforeAfter.Compare(mark, DateTime.Now, Mins.Read); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("before-after: " + e.Message); }
                    if (since != ToolMemory.Epoch) return;   /* the history it read was deleted meanwhile; the page asks again */
                    msChanges = sd.Changes; msSess = sd.Sess; msLoc = sd.Loc; msOnline = sd.Online; msListen = sd.Listen; msVer = ver; msMark = mark; msBA = ba; msAt = DateTime.Now;
                    KeepOwn("secday", PageKeep.Trim(sd), 30, since);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("my security: " + e.Message); }
                finally { msBusy = false; }
                try { BeginInvoke((Action)delegate { if (IsDisposed) return; if (tab == "secview") secviewCanvas.Invalidate(); if (tab == "privacy") privacyCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }

        // ================================================================== shared bits
        float MsHead(Graphics g, Control c, float x, float y, float w, string title, string pill, int lv)
        {
            if (SideLook)   /* 25 Dec: the name is on the tab - only the state, where the page starts */
            {
                if (string.IsNullOrEmpty(pill)) return y;
                var ss = g.MeasureString(pill, Draw.fSmall); var sr = new RectangleF(x, y, ss.Width + 18 * S, 24 * S);
                Theme.Fill(g, sr, 12 * S, Theme.LvSoft(lv)); using (var sb = new SolidBrush(Theme.LvText(lv))) Txt(g, pill, Draw.fSmall, sb, sr.X + 9 * S, sr.Y + 4 * S);
                return y + 36 * S;
            }
            var tile = new RectangleF(x, y, 34 * S, 34 * S); Theme.Fill(g, tile, 9 * S, Theme.BlueSoft); Ico(g, "shield", new RectangleF(tile.X + 7 * S, tile.Y + 7 * S, 20 * S, 20 * S), Theme.BlueText);
            using (var ink = new SolidBrush(Theme.Ink)) Txt(g, title, Draw.fTitle, ink, x + 46 * S, y + (34 * S - Draw.fTitle.GetHeight(g)) / 2);   /* the size of every other page's title */
            if (!string.IsNullOrEmpty(pill))
            {
                var vs = g.MeasureString(pill, Draw.fSmall); var vr = new RectangleF(x + w - vs.Width - 18 * S, y + 6 * S, vs.Width + 18 * S, 24 * S);
                Theme.Fill(g, vr, 12 * S, Theme.LvSoft(lv)); using (var vb = new SolidBrush(Theme.LvText(lv))) Txt(g, pill, Draw.fSmall, vb, vr.X + 9 * S, vr.Y + 4 * S);
            }
            return y + 50 * S;
        }
        void MsLabel(Graphics g, string icon, string text, float x, float y)
        {
            Gly(g, icon, new RectangleF(x, y + 1 * S, 15 * S, 15 * S), Theme.Muted);
            using (var b = new SolidBrush(Theme.Sub)) Txt(g, text, Draw.fBodyB, b, x + 21 * S, y - 1 * S);
        }
        void MsBar(Graphics g, float x, float y, float w, double frac, Color c)
        {
            var r = new RectangleF(x, y, w, 6 * S); Theme.Fill(g, r, 3 * S, Theme.Track);
            if (frac > 0) Theme.Fill(g, new RectangleF(x, y, Math.Max(6 * S, (float)(w * Math.Min(1, frac))), 6 * S), 3 * S, c);
        }
        RectangleF MsLink(Graphics g, Control c, string text, float x, float y, Action a)
        {
            var s = g.MeasureString(text, Draw.fSmall); var r = new RectangleF(x, y, s.Width, 18 * S);
            using (var b = new SolidBrush(Theme.BlueText)) Txt(g, text, Draw.fSmall, b, x, y);
            Act(c, r, a, text); return r;
        }
        void MsGo(string page) { tab = page; ShowTab(); SyncNav(); }
        static string MsWhen(DateTime t) { return t.Date == DateTime.Today ? t.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : PcKnows.When(t, DateTime.Now); }
        static string MsKindIcon(string kind) { return kind == "startup" ? "clock" : kind == "dns" ? "dns" : kind == "app" ? "laptop" : "shield"; }
        // a 24-hour strip: the uses of one sense today
        void MsDayStrip(Graphics g, float x, float y, float w, string sense, string label, Brush muted)
        {
            Txt(g, label, Draw.fSmall, muted, x, y); float sx = x + 86 * S, sw = w - 86 * S; var r = new RectangleF(sx, y + 1 * S, sw, 14 * S);
            Theme.Fill(g, r, 4 * S, Theme.Soft); var day = DateTime.Today; var now = DateTime.Now;
            foreach (var s in msSess.Where(z => z.Sense == sense && (z.Open ? now : z.Stop) >= day))
            {
                var a = s.Start < day ? day : s.Start; var b = s.Open ? now : s.Stop; if (b < a) b = a;
                float fx = (float)((a - day).TotalMinutes / 1440.0), fw = (float)Math.Max(0.004, (b - a).TotalMinutes / 1440.0);
                Theme.Fill(g, new RectangleF(sx + sw * fx, r.Y, Math.Max(3 * S, sw * fw), r.Height), 3 * S, Theme.Blue);
            }
        }

        // ================================================================== Overview
        void PaintSecView(Graphics g)
        {
            g.TranslateTransform(secviewCanvas.AutoScrollPosition.X, secviewCanvas.AutoScrollPosition.Y);
            float x = 22 * S, y = 16 * S, w = secviewCanvas.ClientSize.Width - 44 * S; Begin(secviewCanvas);
            var d = secVis; var acked = msChanges.Where(SecWatch.Acked).ToList(); var ch = msChanges.Where(e => !acked.Contains(e)).ToList();
            int fix = d == null ? 0 : d.Locks.Count(v => v == 2) + d.Fix.Count(t => t.Item1 == "" && t.Item2[0] == "2");
            int look = (d == null ? 0 : d.Locks.Count(v => v == 1) + d.Fix.Count(t => t.Item1 == "" && t.Item2[0] == "1"));
            { int cf, cl; if (SecCounts(out cf, out cl)) { fix = cf; look = cl; } }   /* 21 Dec PC test: the Checkup's own counts - "Nothing to look at" stood over a Checkup with 3 things to fix */
            look += ch.Count(e => e.Lv == 1 || e.Lv == 2);
            string pill = d == null && ch.Count == 0 ? L.T("Not checked yet") : fix > 0 ? string.Format(L.T("{0} to fix"), fix) : look > 0 ? string.Format(L.T("{0} worth a look"), look) : L.T("Nothing to look at");
            if (SideLook) y = PaintSecPlain(g, x, y, w, d, fix, look);
            else y = MsHead(g, secviewCanvas, x, y, w, L.T("My Security"), pill, d == null && ch.Count == 0 ? 3 : fix > 0 ? 2 : look > 0 ? 1 : 0);
            // the state chips under the title: recording paused (a click resumes), a remote session
            {
                float cx0 = SideLook ? x : x + 46 * S, cy0 = y - (SideLook ? 0 : 14) * S; bool any = false;
                if (Cfg.Paused)
                {
                    string pt = string.Format(L.T("Recording paused until {0} - resume"), Cfg.PausedUntil.Date == DateTime.Today ? Cfg.PausedUntil.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : L.T("tomorrow")); var ps = g.MeasureString(pt, Draw.fSmall);
                    var pr = new RectangleF(cx0, cy0, ps.Width + 16 * S, 22 * S); Theme.Fill(g, pr, 11 * S, Theme.LvSoft(1)); using (var pb = new SolidBrush(Theme.LvText(1))) Txt(g, pt, Draw.fSmall, pb, pr.X + 8 * S, pr.Y + 3 * S);
                    Act(secviewCanvas, pr, delegate { Cfg.PausedUntil = DateTime.MinValue; Cfg.Save(); secviewCanvas.Invalidate(); }, pt); cx0 = pr.Right + 8 * S; any = true;
                }
                if (SecWatch.RemoteNow)
                {
                    string rt = L.T("Remote session"); var rs = g.MeasureString(rt, Draw.fSmall); var rr0 = new RectangleF(cx0, cy0, rs.Width + 16 * S, 22 * S);
                    Theme.Fill(g, rr0, 11 * S, Theme.LvSoft(1)); using (var rb = new SolidBrush(Theme.LvText(1))) Txt(g, rt, Draw.fSmall, rb, rr0.X + 8 * S, rr0.Y + 3 * S); any = true;
                }
                if (any) y += (SideLook ? 32 : 18) * S;
            }
            if (SideLook && Away.Last == null) { y = PaintNumbersBtn(g, secviewCanvas, x, y, w); if (PlainOnly) { Need(secviewCanvas, y); return; } }
            // while you were away: one card, until dismissed or 12 hours old
            var aw = Away.Last;
            if (aw != null)
            {
                var ab = new RectangleF(x, y, w, 92 * S); Theme.Fill(g, ab, 14 * S, Theme.BlueSoft);
                using (var ink0 = new SolidBrush(Theme.Ink)) using (var mut0 = new SolidBrush(Theme.Sub))
                {
                    Gly(g, "clock", new RectangleF(ab.X + 16 * S, ab.Y + 15 * S, 18 * S, 18 * S), Theme.BlueText);
                    Func<int, string> HM = mm => mm >= 60 ? (mm / 60).ToString(CultureInfo.CurrentCulture) + " h" + (mm % 60 > 0 ? " " + (mm % 60).ToString(CultureInfo.CurrentCulture) + " min" : "") : mm.ToString(CultureInfo.CurrentCulture) + " min";
                    Txt(g, string.Format(L.T("While you were away: {0}"), HM(aw.Minutes)), Draw.fBodyB, ink0, ab.X + 42 * S, ab.Y + 13 * S);
                    string wt = aw.Watched >= aw.Minutes - 5 ? L.T("all of it watched") : string.Format(L.T("watched {0} - the rest the PC was asleep or AdeeboMeter closed"), HM(aw.Watched));
                    Txt(g, wt, Draw.fSmall, mut0, ab.X + 42 * S, ab.Y + 35 * S);
                    var bits = new List<string>();
                    bits.Add("↓ " + Usage.Mb(aw.DownMb) + "  ↑ " + Usage.Mb(aw.UpMb));
                    if (aw.Updates > 0) bits.Add(string.Format(L.T("updates: {0}"), aw.Updates)); if (aw.NewApps > 0) bits.Add(string.Format(L.T("apps online for the first time: {0}"), aw.NewApps));
                    if (aw.Startup > 0) bits.Add(string.Format(L.T("new start-up items: {0}"), aw.Startup)); if (aw.Drops > 0) bits.Add(string.Format(L.T("dropouts: {0}"), aw.Drops)); if (aw.Security > 0) bits.Add(string.Format(L.T("security lines: {0}"), aw.Security));
                    if (bits.Count == 1) bits.Add(L.T("nothing else happened"));
                    float bx = ab.X + 42 * S;
                    foreach (var bt in bits) { var bs = g.MeasureString(bt, Draw.fSmall); if (bx + bs.Width + 14 * S > ab.Right - 90 * S) break; var br0 = new RectangleF(bx, ab.Y + 58 * S, bs.Width + 14 * S, 22 * S); Theme.Fill(g, br0, 11 * S, Theme.Card); Txt(g, bt, Draw.fSmall, ink0, br0.X + 7 * S, br0.Y + 3 * S); bx = br0.Right + 6 * S; }
                    var dr0 = MsLink(g, secviewCanvas, L.T("Dismiss"), ab.Right - 16 * S - g.MeasureString(L.T("Dismiss"), Draw.fSmall).Width, ab.Y + 14 * S, delegate { Away.Dismiss(); secviewCanvas.Invalidate(); });
                    ActNamed(secviewCanvas, new RectangleF(ab.X, ab.Y + 50 * S, ab.Width - 100 * S, 40 * S), delegate { MsGo("changes"); }, string.Join(", ", bits));
                }
                y = ab.Bottom + 14 * S;
                if (SideLook) { y = PaintNumbersBtn(g, secviewCanvas, x, y, w); if (PlainOnly) { Need(secviewCanvas, y); return; } }
            }
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                // ---- the checkup's locks (21 Dec, Adeeb: the ring is the Checkup's own - here only the count, beside the title)
                int lockCols = w - 36 * S > 620 * S ? 4 : w - 36 * S > 420 * S ? 3 : 2, lockRows = d == null ? 3 : (SecLocks.Length + lockCols - 1) / lockCols;   /* Rosa 7: a narrow window has more rows - the link below was drawn over the last one */
                var box = new RectangleF(x, y, w, (172 + Math.Max(0, lockRows - 3) * 32) * S); Kit.Box(g, box, 14 * S);
                float lx = box.X + 18 * S, lw = box.Right - 18 * S - lx, ly = box.Y + 16 * S;
                string lt = L.T("Windows' locks"); Txt(g, lt, Draw.fBodyB, sub, lx, ly);
                if (d != null) { string nn = d.Locks.Count(v => v == 0) + "/" + d.Locks.Length + " " + L.T("locks fine"); Txt(g, nn, Draw.fSmall, muted, lx + g.MeasureString(lt, Draw.fBodyB).Width + 10 * S, ly); }
                string at = secBusy ? L.T("Reading...") : d == null ? L.T("Not checked yet") : string.Format(L.T("checked {0}"), MsWhen(SecOldest() != DateTime.MinValue ? SecOldest() : d.At));
                /* 1.1.9 (21 Dec, Adeeb: "Check again is still good but it needs to be visible"): Security's own Check again, as a button beside the time */
                string rf = L.T("Check again"); float rfw = secBusy ? 0 : g.MeasureString(rf, Draw.fBody).Width + 28 * S;
                if (!secBusy) { var rb = AgainBtn(g, rf, box.Right - 18 * S - rfw, ly - 6 * S); Act(secviewCanvas, rb, delegate { SecRun(null, true); secviewCanvas.Invalidate(); }, rf); }
                var ats = g.MeasureString(at, Draw.fSmall); Txt(g, at, Draw.fSmall, muted, box.Right - 18 * S - rfw - (secBusy ? 0 : 10 * S) - ats.Width, ly + 1 * S);
                ly += 28 * S;
                if (d != null)
                {
                    int cols = lockCols; float cg = 6 * S, chw = (lw - (cols - 1) * cg) / cols, chh = 26 * S;
                    for (int i = 0; i < SecLocks.Length; i++)
                    {
                        var r = new RectangleF(lx + (i % cols) * (chw + cg), ly + (i / cols) * (chh + cg), chw, chh); int lv = d.Locks[i];
                        Theme.Fill(g, r, 8 * S, lv == 1 || lv == 2 ? Theme.LvSoft(lv) : Theme.Soft);
                        Draw.LvDot(g, lv, r.X + 9 * S, r.Y + r.Height / 2 - 4 * S, 8 * S, 8 * S);
                        using (var cb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) Txt(g, L.T(SecLocks[i][1]), Draw.fSmall, cb, new RectangleF(r.X + 23 * S, r.Y + (r.Height - Draw.fSmall.GetHeight(g)) / 2, r.Width - 28 * S, Draw.fSmall.GetHeight(g) + 2), nowrap);
                        ActNamed(secviewCanvas, r, delegate { MsGo("security"); }, L.T(SecLocks[i][1]));
                    }
                    MsLink(g, secviewCanvas, L.T("Open the checkup") + " ›", lx, box.Bottom - 26 * S, delegate { MsGo("security"); });
                }
                else
                {
                    using (var two = new StringFormat { Trimming = StringTrimming.EllipsisWord }) Txt(g, L.T("The checkup looks at Windows' 12 locks, this month's Windows fixes and apps with attacked flaws. Nothing is changed."), Draw.fSmall, muted, new RectangleF(lx, ly, lw, 40 * S), two);
                    var br = new RectangleF(lx, ly + 48 * S, g.MeasureString(L.T("Run the checkup"), Draw.fBtn).Width + 28 * S, 34 * S);
                    Theme.Fill(g, br, 10 * S, Theme.Blue); using (var wb = new SolidBrush(Theme.OnBlue)) Txt(g, L.T("Run the checkup"), Draw.fBtn, wb, br.X + 14 * S, br.Y + (br.Height - Draw.fBtn.GetHeight(g)) / 2);
                    Act(secviewCanvas, br, delegate { MsGo("security"); SecRun(null); }, L.T("Run the checkup"));
                }
                y = box.Bottom + 14 * S;

                // ---- two columns: what changed | today, camera and mic, the PC checks
                bool wide = w >= 860 * S; float lw2 = wide ? (w - 14 * S) * 0.58f : w, rx = wide ? x + lw2 + 14 * S : x, rw = wide ? w - lw2 - 14 * S : w;
                /* 25 Dec: eight lines that differ only in a port were a wall - one line says eight, with the numbers; "Expected" marks them all */
                var like = ch.GroupBy(e => e.Lv + "|" + System.Text.RegularExpressions.Regex.Replace(e.Text ?? "", "[0-9]+", "#")).Select(q => q.ToList()).ToList();
                int shown = Math.Min(like.Count, 6); float rowH = 52 * S;
                var cl = new RectangleF(x, y, lw2, 46 * S + Math.Max(1, shown) * rowH + 30 * S); Kit.Box(g, cl, 14 * S);
                MsLabel(g, "clock", L.T("What changed in 24 hours"), cl.X + 16 * S, cl.Y + 14 * S);
                float ry = cl.Y + 44 * S;
                if (!Cfg.SecWatch) MsLink(g, secviewCanvas, L.T("Watch my security is off - turn it on") + " ›", cl.X + 16 * S, ry + 8 * S, delegate { OpenSettingsAt("History & data"); });
                else if (shown == 0) Txt(g, msVer < 0 || MsOld && msBusy ? L.T("Reading...") : FirstDay(SecWatch.FirstSeen("base|start"), DateTime.Now) ? L.T("It started watching less than a day ago. Changes from now on show here.") : L.T("Nothing changed. Watching new apps online, ports, start-up, proxy, hosts file, camera and microphone."), Draw.fSmall, muted, new RectangleF(cl.X + 16 * S, ry + 6 * S, cl.Width - 32 * S, 40 * S));
                foreach (var many in like.Take(shown))
                {
                    var e = many[0];
                    var rr2 = new RectangleF(cl.X + 10 * S, ry, cl.Width - 20 * S, rowH - 4 * S);
                    using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, cl.X + 16 * S, ry - 2 * S, cl.Right - 16 * S, ry - 2 * S);
                    int lv = e.Lv == 1 || e.Lv == 2 ? e.Lv : 3;
                    var ic = new RectangleF(rr2.X + 6 * S, ry + 9 * S, 30 * S, 30 * S); Theme.Fill(g, ic, 8 * S, lv == 3 ? Theme.Soft : Theme.LvSoft(lv));
                    Gly(g, MsKindIcon(e.Kind), new RectangleF(ic.X + 7 * S, ic.Y + 7 * S, 16 * S, 16 * S), lv == 3 ? Theme.Muted : Theme.LvText(lv));
                    string text = e.Text; int dash = text.IndexOf(" - ", StringComparison.Ordinal); string t1 = dash > 0 ? text.Substring(0, dash) : text, t2 = dash > 0 ? text.Substring(dash + 3) : "";
                    if (many.Count > 1)
                    {
                        var nums = many.Select(z => { int d9 = (z.Text ?? "").IndexOf(" - ", StringComparison.Ordinal); var m9 = System.Text.RegularExpressions.Regex.Match(d9 > 0 ? z.Text.Substring(0, d9) : z.Text ?? "", "port ([0-9]{1,5})"); return m9.Success ? int.Parse(m9.Groups[1].Value, CultureInfo.InvariantCulture) : 0; }).Where(z => z > 0).Distinct().OrderBy(z => z).ToList();
                        if (nums.Count > 1) t2 = L.T("Ports") + ": " + string.Join(", ", nums.Take(12)) + (nums.Count > 12 ? "..." : "");
                    }
                    /* 21 Dec PC test: each line ends before what sits at its right (the time, "✓ Expected") - a fixed 56 px let the text run into "✓ Expected" */
                    string tm = (many.Count > 1 ? many.Count.ToString(CultureInfo.CurrentCulture) + "×  ·  " : "") + MsWhen(e.T); var tms = g.MeasureString(tm, Draw.fSmall); string ex = "✓ " + L.T("Expected"); var exs = g.MeasureString(ex, Draw.fSmall);
                    float tx = ic.Right + 12 * S, tw = rr2.Right - tx - tms.Width - 16 * S, tw2 = rr2.Right - tx - (lv == 1 || lv == 2 ? exs.Width + 16 * S : 8 * S);
                    Txt(g, L.T(t1), Draw.fBodyB, ink, new RectangleF(tx, ry + 6 * S, tw, 20 * S), nowrap);
                    if (t2 != "") Txt(g, L.T(t2), Draw.fSmall, muted, new RectangleF(tx, ry + 26 * S, tw2, 18 * S), nowrap);
                    Txt(g, tm, Draw.fSmall, muted, rr2.Right - tms.Width - 4 * S, ry + 8 * S);
                    if (lv == 1 || lv == 2)
                    {
                        var exr = new RectangleF(rr2.Right - exs.Width - 4 * S, ry + 27 * S, exs.Width, 18 * S);
                        using (var eb = new SolidBrush(Theme.BlueText)) Txt(g, ex, Draw.fSmall, eb, exr.X, exr.Y);
                        var ee = many; Act(secviewCanvas, exr, delegate { foreach (var z in ee) SecWatch.Ack(z); MsReadSoon(true); }, L.T("Expected"));
                    }
                    Act(secviewCanvas, new RectangleF(rr2.X, rr2.Y, rr2.Width - 90 * S, rr2.Height), delegate { MsGo("changes"); });
                    ry += rowH;
                }
                if (like.Count > shown) Txt(g, string.Format(L.T("{0} more"), like.Skip(shown).Sum(z => z.Count)), Draw.fSmall, muted, cl.X + 16 * S, cl.Bottom - 24 * S);
                else if (acked.Count > 0) MsLink(g, secviewCanvas, string.Format(L.T("{0} marked expected - show them again"), acked.Count), cl.X + 16 * S, cl.Bottom - 24 * S, delegate { SecWatch.UnackAll(); MsReadSoon(true); });
                MsLink(g, secviewCanvas, L.T("All in History") + " ›", cl.Right - 16 * S - g.MeasureString(L.T("All in History") + " ›", Draw.fSmall).Width, cl.Bottom - 24 * S, delegate { MsGo("changes"); });
                if (MsOld) { string kt = KeptText(msAt, msBusy, DateTime.Now); var ks = g.MeasureString(kt, Draw.fSmall); if (ks.Width < cl.Width * 0.5f) Txt(g, kt, Draw.fSmall, muted, cl.Right - 16 * S - ks.Width, cl.Y + 14 * S); }
                float leftEnd = cl.Bottom;

                float qy = wide ? y : cl.Bottom + 14 * S;
                // today on this PC
                var tc = new RectangleF(rx, qy, rw, 150 * S); Kit.Box(g, tc, 14 * S);
                MsLabel(g, "pc", L.T("Today on this PC"), tc.X + 16 * S, tc.Y + 14 * S);
                float by = tc.Y + 44 * S, bw = tc.Width - 32 * S; int today = ch.Count(e => e.T >= DateTime.Today);
                var bars = new[] { Tuple.Create(L.T("Apps online"), msOnline, 40, Theme.Blue, "conn"), Tuple.Create(L.T("Waiting for connections"), msListen, 40, Theme.Blue, "conn"), Tuple.Create(L.T("Changes today"), today, 10, today > 0 ? Theme.Amber : Theme.Blue, "changes") };
                foreach (var b in bars)
                {
                    Txt(g, b.Item1, Draw.fSmall, ink, tc.X + 16 * S, by); string v = b.Item2 < 0 ? "…" : b.Item2.ToString(CultureInfo.CurrentCulture); var vs = g.MeasureString(v, Draw.fBodyB); Txt(g, v, Draw.fBodyB, ink, tc.Right - 16 * S - vs.Width, by - 1 * S);
                    MsBar(g, tc.X + 16 * S, by + 19 * S, bw, b.Item2 < 0 ? 0 : b.Item2 / (double)b.Item3, b.Item4);
                    string go = b.Item5; ActNamed(secviewCanvas, new RectangleF(tc.X + 10 * S, by - 2 * S, tc.Width - 20 * S, 30 * S), delegate { MsGo(go); }, b.Item1 + " " + (b.Item2 < 0 ? "" : b.Item2.ToString(CultureInfo.CurrentCulture)));
                    by += 33 * S;
                }
                // camera and microphone today
                var cc = new RectangleF(rx, tc.Bottom + 14 * S, rw, 116 * S); Kit.Box(g, cc, 14 * S);
                MsLabel(g, "camera", L.T("Camera and microphone today"), cc.X + 16 * S, cc.Y + 14 * S);
                MsDayStrip(g, cc.X + 16 * S, cc.Y + 44 * S, cc.Width - 32 * S, "webcam", L.T("Camera"), muted);
                MsDayStrip(g, cc.X + 16 * S, cc.Y + 66 * S, cc.Width - 32 * S, "microphone", L.T("Microphone"), muted);
                var apps = msSess.Where(s => (s.Open ? DateTime.Now : s.Stop) >= DateTime.Today).Select(s => s.App).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                Txt(g, apps.Count == 0 ? L.T("Not used today") : string.Join(", ", apps.Take(4)), Draw.fSmall, muted, new RectangleF(cc.X + 16 * S, cc.Y + 90 * S, cc.Width - 32 * S, 18 * S), nowrap);
                ActNamed(secviewCanvas, cc, delegate { MsGo("privacy"); }, L.T("Microphone"));
                // the PC checks that moved here from PC Care (their kept answers; a click runs one again)
                var pc = new RectangleF(rx, cc.Bottom + 14 * S, rw, 46 * S + 3 * 30 * S); Kit.Box(g, pc, 14 * S);
                MsLabel(g, "shield", L.T("This PC's checks"), pc.X + 16 * S, pc.Y + 14 * S);
                float py = pc.Y + 44 * S;
                foreach (var t in new[] { new[] { "pcsecure", "Is this PC secure?" }, new[] { "unwanted", "Unwanted programs" }, new[] { "browserext", "Browser extensions" } })
                {
                    var kept = ToolMemory.Latest(t[0], ToolMemory.View); int lv = kept == null ? 3 : ToolMemory.Level(kept);
                    Draw.LvDot(g, lv, pc.X + 16 * S, py + 5 * S, 8 * S, 8 * S);
                    Txt(g, L.T(t[1]), Draw.fSmall, ink, new RectangleF(pc.X + 32 * S, py, pc.Width * 0.36f, 18 * S), nowrap);
                    string line = kept == null ? L.T("not run yet - click to run it") : ToolMemory.Line(kept) != "" ? ToolMemory.Line(kept) : L.T("Nothing to do");
                    using (var lb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Muted)) Txt(g, line, Draw.fSmall, lb, new RectangleF(pc.X + 32 * S + pc.Width * 0.36f, py, pc.Width * 0.64f - 48 * S, 18 * S), nowrap);
                    string id = t[0]; ActNamed(secviewCanvas, new RectangleF(pc.X + 10 * S, py - 4 * S, pc.Width - 20 * S, 26 * S), delegate { FixGo("run:" + id); }, L.T(t[1]) + ": " + line);
                    py += 30 * S;
                }
                // before and after: a mark, then History before it against since it
                var ba = msBA; int nrow = ba != null && ba.ContainsKey("measures") ? ((List<object>)ba["measures"]).Count : 0;
                var bc = new RectangleF(rx, pc.Bottom + 14 * S, rw, 76 * S + (nrow > 0 ? nrow * 24 * S + 26 * S : 22 * S)); Kit.Box(g, bc, 14 * S);
                MsLabel(g, "chart", L.T("Before and after"), bc.X + 16 * S, bc.Y + 14 * S);
                float by2 = bc.Y + 42 * S;
                if (msMark == DateTime.MinValue) Txt(g, L.T("Before a VPN, a driver, a router or an update: mark now, compare after."), Draw.fSmall, muted, new RectangleF(bc.X + 16 * S, by2, bc.Width - 32 * S, 20 * S), nowrap);
                else if (ba == null) Txt(g, string.Format(L.T("Marked {0}. The comparison starts 30 minutes after."), MsWhen(msMark)), Draw.fSmall, muted, new RectangleF(bc.X + 16 * S, by2, bc.Width - 32 * S, 20 * S), nowrap);
                else
                {
                    string vd = Convert.ToString(ba["verdict"], CultureInfo.InvariantCulture); int vlv = vd == "improved" ? 0 : vd == "degraded" ? 2 : vd == "mixed" ? 1 : 3;
                    string vt = vd == "improved" ? L.T("Better since the mark") : vd == "degraded" ? L.T("Worse since the mark") : vd == "mixed" ? L.T("Some better, some worse") : vd == "unchanged" ? L.T("About the same") : L.T("Not enough history yet");
                    using (var vb = new SolidBrush(vlv == 3 ? Theme.Sub : Theme.LvText(vlv))) Txt(g, vt + " · " + string.Format(L.T("marked {0}"), MsWhen(msMark)), Draw.fBodyB, vb, new RectangleF(bc.X + 16 * S, by2 - 2 * S, bc.Width - 32 * S, 20 * S), nowrap);
                    by2 += 24 * S;
                    var names = new Dictionary<string, string> { { "internet_ms", "Internet delay" }, { "router_ms", "Router delay" }, { "internet_lost_pct", "Lost packets" }, { "cpu_pct", "CPU" }, { "memory_used_pct", "Memory" } };
                    foreach (Dictionary<string, object> r0 in (List<object>)ba["measures"])
                    {
                        string k0 = Convert.ToString(r0["measure"], CultureInfo.InvariantCulture), res = Convert.ToString(r0["result"], CultureInfo.InvariantCulture); string unit = k0.EndsWith("_ms", StringComparison.Ordinal) ? " ms" : "%";
                        Func<object, string> V = o => o is double ? ((double)o).ToString("0.#", CultureInfo.CurrentCulture) + unit : "—";
                        int rl = res == "better" ? 0 : res == "worse" ? 2 : 3;
                        Draw.LvDot(g, rl, bc.X + 16 * S, by2 + 5 * S, 8 * S, 8 * S);
                        Txt(g, L.T(names.ContainsKey(k0) ? names[k0] : k0), Draw.fSmall, ink, bc.X + 32 * S, by2);
                        string vv = V(r0["before"]) + "  →  " + V(r0["after"]); var vs2 = g.MeasureString(vv, Draw.fSmall); Txt(g, vv, Draw.fSmall, muted, bc.Right - 16 * S - vs2.Width, by2);
                        by2 += 24 * S;
                    }
                }
                float bly = bc.Bottom - 28 * S;
                var mk = MsLink(g, secviewCanvas, msMark == DateTime.MinValue ? L.T("Mark now") + " ›" : L.T("Mark again"), bc.X + 16 * S, bly, delegate { BeforeAfter.Save(""); MsReadSoon(true); });
                if (msMark != DateTime.MinValue) MsLink(g, secviewCanvas, L.T("Clear"), mk.Right + 16 * S, bly, delegate { BeforeAfter.Clear(); MsReadSoon(true); });
                y = Math.Max(leftEnd, bc.Bottom) + 24 * S;
            }
            Need(secviewCanvas, y);
        }

        // ================================================================== Privacy
        void PaintPrivacy(Graphics g)
        {
            g.TranslateTransform(privacyCanvas.AutoScrollPosition.X, privacyCanvas.AutoScrollPosition.Y);
            float x = 22 * S, y = 16 * S, w = privacyCanvas.ClientSize.Width - 44 * S; Begin(privacyCanvas);
            var now = DateTime.Now; bool live = msSess.Any(s => s.Open);
            y = MsHead(g, privacyCanvas, x, y, w, L.T("Privacy"), live ? L.T("In use now") : MsOld || msVer < 0 ? KeptText(msAt, true, now) : L.T("Not in use"), live ? 1 : MsOld || msVer < 0 ? 3 : 0);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                foreach (var sense in SecWatch.Senses)
                {
                    var list = msSess.Where(s => s.Sense == sense[0]).ToList();
                    var per = list.GroupBy(s => s.App, StringComparer.OrdinalIgnoreCase).Select(gr => new { App = gr.Key, N = gr.Count(), Min = gr.Sum(s => ((s.Open ? now : s.Stop) - s.Start).TotalMinutes), Last = gr.Max(s => s.Open ? now : s.Stop), Now = gr.Any(s => s.Open) }).OrderByDescending(a => a.Now).ThenByDescending(a => a.Last).Take(8).ToList();
                    var card = new RectangleF(x, y, w, 96 * S + Math.Max(1, per.Count) * 28 * S); Kit.Box(g, card, 14 * S);
                    MsLabel(g, sense[0] == "webcam" ? "camera" : "mic", L.T(sense[1]), card.X + 16 * S, card.Y + 14 * S);
                    MsLink(g, privacyCanvas, L.T("Windows' setting") + " ›", card.Right - 16 * S - g.MeasureString(L.T("Windows' setting") + " ›", Draw.fSmall).Width, card.Y + 13 * S, delegate { SecFix(sense[0] == "webcam" ? "ms-settings:privacy-webcam" : "ms-settings:privacy-microphone"); });
                    MsDayStrip(g, card.X + 16 * S, card.Y + 44 * S, card.Width - 32 * S, sense[0], L.T("Today"), muted);
                    float ty = card.Y + 72 * S;
                    if (per.Count == 0) Txt(g, L.T("No app used it in the last 7 days"), Draw.fSmall, muted, card.X + 16 * S, ty + 2 * S);
                    foreach (var a in per)
                    {
                        Draw.LvDot(g, a.Now ? 1 : 3, card.X + 16 * S, ty + 6 * S, 8 * S, 8 * S);
                        Txt(g, a.App, Draw.fBodyB, ink, new RectangleF(card.X + 32 * S, ty, card.Width * 0.4f, 20 * S), nowrap);
                        string app0 = a.App; Act(privacyCanvas, new RectangleF(card.X + 10 * S, ty - 4 * S, card.Width - 20 * S, 26 * S), delegate { OpenPassportByName(app0); }, app0);   /* 21 Dec: the app's passport */
                        string v = a.Now ? L.T("using it now") : string.Format(L.T("used {0}× · {1} min · last {2}"), a.N, Math.Round(a.Min), MsWhen(a.Last));
                        Txt(g, v, Draw.fSmall, muted, new RectangleF(card.X + 32 * S + card.Width * 0.4f, ty + 1 * S, card.Width * 0.6f - 48 * S, 18 * S), nowrap);
                        ty += 28 * S;
                    }
                    y = card.Bottom + 14 * S;
                }
                // location: Windows keeps only the last use
                var lc = new RectangleF(x, y, w, 50 * S + Math.Max(1, Math.Min(6, msLoc.Count)) * 26 * S); Kit.Box(g, lc, 14 * S);
                MsLabel(g, "pin", L.T("Location"), lc.X + 16 * S, lc.Y + 14 * S);
                MsLink(g, privacyCanvas, L.T("Windows' setting") + " ›", lc.Right - 16 * S - g.MeasureString(L.T("Windows' setting") + " ›", Draw.fSmall).Width, lc.Y + 13 * S, delegate { SecFix("ms-settings:privacy-location"); });
                float ly = lc.Y + 44 * S;
                if (msLoc.Count == 0) Txt(g, L.T("No app on record"), Draw.fSmall, muted, lc.X + 16 * S, ly);
                foreach (var u in msLoc.Take(6)) { Txt(g, u.App, Draw.fSmall, ink, new RectangleF(lc.X + 16 * S, ly, lc.Width * 0.45f, 18 * S), nowrap); Txt(g, u.Now ? L.T("using it now") : L.T("last used") + " " + PcKnows.When(u.At, now), Draw.fSmall, muted, lc.X + 16 * S + lc.Width * 0.45f, ly); ly += 26 * S; }
                y = lc.Bottom + 12 * S;
                Txt(g, L.T("From Windows' own record of each use. Kept 90 days on this PC, never sent."), Draw.fSmall, muted, x, y); y += 30 * S;
            }
            Need(privacyCanvas, y);
        }

        // ================================================================== World
        void WorldRefresh()
        {
            if (thrBusy) return; thrBusy = true; thrMsg = ""; worldCanvas.Invalidate();
            new System.Threading.Thread(() =>
            {
                string r = ""; try { string cc = WorldOutages.MyCountry(M); if (cc != "") thrCc = cc; r = WorldThreats.Refresh(); } catch (Exception e) { if (e is OutOfMemoryException) throw; r = e.Message; }
                finally { thrBusy = false; }
                thrMsg = r;
                try { BeginInvoke((Action)(() => { if (worldCanvas != null && !worldCanvas.IsDisposed) worldCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "threats" }.Start();
        }
        // the flaws attacked this week, matched with the installed apps (a registry walk - off the window's thread, kept 10 minutes)
        // 22 Dec: read by the soft run (PageKeep, "page:flaws"); here only when nothing was kept, when the lists were just turned on, or
        // on Check again
        void FlawsUse(PageKeep.Flaws k, DateTime at) { thrFlaws = k.List; thrFlawList = k.On; thrFlawsAt = at; }
        void WorldFlawsSoon() { WorldFlawsSoon(false); }
        void WorldFlawsSoon(bool again)
        {
            if (thrFlawsBusy || PageKeep.Testing) return; if (thrFlaws == null && !ToolMemory.Ready) { ToolMemory.Warm(); return; }
            KeptShow("world"); if (!again && thrFlaws != null && (thrFlawList || Clock.Age(thrFlawsAt).TotalMinutes < 10)) return; thrFlawsBusy = true;
            Task.Factory.StartNew(() =>
            {
                try { var k = PageKeep.ReadFlaws(); FlawsUse(k, DateTime.Now); KeepOwn("flaws", k, 0); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("world flaws: " + e.Message); }
                finally { thrFlawsBusy = false; }
                try { BeginInvoke((Action)(() => { if (tab == "world" && worldCanvas != null) worldCanvas.Invalidate(); })); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
        static readonly string[] WorldShades = { "#C9D8F8", "#93B2F1", "#4F7FE6", "#1155E0" };
        static Color WorldShade(double pct) { return pct <= 0 || double.IsNaN(pct) ? Theme.Track : Theme.C(WorldShades[pct >= 8 ? 3 : pct >= 3 ? 2 : pct >= 1 ? 1 : 0]); }
        void PaintWorld(Graphics g)
        {
            g.TranslateTransform(worldCanvas.AutoScrollPosition.X, worldCanvas.AutoScrollPosition.Y);
            float x = 22 * S, y = 16 * S, w = worldCanvas.ClientSize.Width - 44 * S; Begin(worldCanvas);
            var snap = WorldThreats.Last(); bool have = snap != null && !snap.NotSetUp && snap.Target.Count > 0;
            y = MsHead(g, worldCanvas, x, y, w, L.T("World"), have ? L.T("Snapshot") : "", 3);
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                // ---- the snapshot bar: when, Refresh, and that nothing about this PC goes
                var sb = new RectangleF(x, y, w, 58 * S); Kit.Box(g, sb, 14 * S);
                Ico(g, "world", new RectangleF(sb.X + 16 * S, sb.Y + 19 * S, 20 * S, 20 * S), Theme.Sub);
                string head = snap == null ? L.T("No snapshot yet") : string.Format(L.T("Snapshot of the last 7 days · taken {0}"), MsWhen(snap.Fetched));
                Txt(g, head, Draw.fBodyB, ink, new RectangleF(sb.X + 46 * S, sb.Y + 10 * S, sb.Width - 200 * S, 20 * S), nowrap);
                string note = thrMsg != "" ? thrMsg : snap != null && snap.NotSetUp ? L.T("The attack figures aren't set up on the Live service yet.") : snap != null && snap.Why != "" ? L.T("The attack figures were unavailable - try again later.") : L.T("Asked only when you press Refresh. Nothing about this PC is sent.");
                using (var nb = new SolidBrush(thrMsg != "" ? Theme.LvText(1) : Theme.Muted)) Txt(g, note, Draw.fSmall, nb, new RectangleF(sb.X + 46 * S, sb.Y + 31 * S, sb.Width - 200 * S, 18 * S), nowrap);
                if (WorldThreats.Allowed)
                {
                    string bt = thrBusy ? L.T("Checking...") : L.T("Check again"); float bw2 = g.MeasureString(bt, Draw.fBody).Width + 28 * S;   /* 21 Dec (Adeeb): "Check again" everywhere, a blue box that stands out (AgainBtn) */
                    var br = thrBusy ? MkBtn(g, bt, sb.Right - 16 * S - bw2, sb.Y + 13 * S, false) : AgainBtn(g, bt, sb.Right - 16 * S - bw2, sb.Y + 13 * S);
                    if (!thrBusy) Act(worldCanvas, br, WorldRefresh, L.T("Check again"));
                }
                else if (!Policy.NoOnline) MsLink(g, worldCanvas, L.T("Turn on World threat snapshot") + " ›", sb.Right - 16 * S - g.MeasureString(L.T("Turn on World threat snapshot") + " ›", Draw.fSmall).Width, sb.Y + 20 * S, delegate { OpenSettingsAt("Privacy & online lookups"); });
                y = sb.Bottom + 14 * S;

                // ---- the map and your country
                bool wide = w >= 860 * S; float mw = wide ? (w - 14 * S) * 0.64f : w, rx = wide ? x + mw + 14 * S : x, rw = wide ? w - mw - 14 * S : w;
                var list = thrMode == "origin" ? (have ? snap.Origin : new List<WorldThreats.Share>()) : (have ? snap.Target : new List<WorldThreats.Share>());
                float mapW = mw - 32 * S, mapH = WorldMap.HeightFor(mapW);
                var mc = new RectangleF(x, y, mw, 92 * S + mapH); Kit.Box(g, mc, 14 * S);
                MsLabel(g, "internet", thrMode == "origin" ? L.T("Where web attacks come from") : L.T("Where web attacks are aimed"), mc.X + 16 * S, mc.Y + 14 * S);
                float px = mc.Right - 16 * S;
                foreach (var m in new[] { new[] { "origin", "Comes from" }, new[] { "target", "Aimed at" } })
                {
                    var pr = MkPill(g, L.T(m[1]), 0, -1000, false); var r = new RectangleF(px - pr.Width, mc.Y + 8 * S, pr.Width, pr.Height);
                    MkPill(g, L.T(m[1]), r.X, r.Y, thrMode == m[0]); string id = m[0]; Act(worldCanvas, r, delegate { thrMode = id; worldCanvas.Invalidate(); }, L.T(m[1])); px = r.X - 6 * S;
                }
                var mapR = new RectangleF(mc.X + 16 * S, mc.Y + 50 * S, mapW, mapH);
                int bw = Math.Max(1, (int)mapR.Width), bh = Math.Max(1, (int)mapR.Height); string key = bw + "x" + bh + "|" + thrMode + "|" + WorldThreats.Ver + "|" + (snap != null ? snap.Fetched.Ticks : 0) + "|" + Theme.Dark + "|" + thrCc;
                if (thrBmp == null || thrKey != key)
                {
                    if (thrBmp != null) thrBmp.Dispose();
                    thrBmp = new Bitmap(bw, bh); var byCc = list.ToDictionary(s => s.Cc, s => s.Pct, StringComparer.OrdinalIgnoreCase);
                    WorldMap.Paint(thrBmp, ld => { double p; return byCc.TryGetValue(ld.Cc, out p) ? WorldShade(p) : Theme.Track; });
                    /* 21 Dec PC test (self-test FAIL, a 2.3 s freeze): your country's outline is drawn into the kept picture once, not on every paint */
                    var mine = WorldMap.Find(thrCc);
                    if (mine != null)
                        using (var bg = Graphics.FromImage(thrBmp)) using (var op = new Pen(Theme.Sub, 1f * S))
                        {
                            bg.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; var br0 = new RectangleF(0, 0, bw, bh);
                            foreach (var ring in mine.Rings) { var pts = ring.Select(p => WorldMap.Proj(p.X, p.Y, br0)).ToArray(); if (pts.Length >= 3 && pts.Max(p => p.X) - pts.Min(p => p.X) < br0.Width / 2) bg.DrawPolygon(op, pts); }
                        }
                    thrKey = key;
                }
                {   /* the kept picture is the map's own size: copied pixel for pixel - the page's high-quality resampling took 60-120 ms a paint */
                    var im = g.InterpolationMode; var pm = g.PixelOffsetMode; g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    Img(g, thrBmp, new Rectangle((int)mapR.X, (int)mapR.Y, bw, bh)); g.InterpolationMode = im; g.PixelOffsetMode = pm;
                }
                if (!have) Txt(g, snap == null ? L.T("Press Refresh for a snapshot.") : L.T("No figures in this snapshot."), Draw.fSmall, muted, mapR.X, mapR.Bottom - 18 * S);
                float ky = mapR.Bottom + 12 * S, kx = mc.X + 16 * S;
                Txt(g, L.T("Less"), Draw.fSmall, muted, kx, ky); kx += g.MeasureString(L.T("Less"), Draw.fSmall).Width + 4 * S;
                foreach (var c in new[] { Theme.Track }.Concat(WorldShades.Select(Theme.C))) { Theme.Fill(g, new RectangleF(kx, ky + 4 * S, 22 * S, 9 * S), 2 * S, c); kx += 26 * S; }
                Txt(g, L.T("More"), Draw.fSmall, muted, kx + 2 * S, ky);
                string ol = L.T("Outlined: your country"); Txt(g, ol, Draw.fSmall, muted, mc.Right - 16 * S - g.MeasureString(ol, Draw.fSmall).Width, ky);

                float qy = wide ? y : mc.Bottom + 14 * S;
                // your country
                var me = have ? WorldThreats.Of(snap.Target, thrCc) : null; var meO = have ? WorldThreats.Of(snap.Origin, thrCc) : null;
                var yc = new RectangleF(rx, qy, rw, 150 * S); Kit.Box(g, yc, 14 * S);
                var land = WorldMap.Find(thrCc);
                MsLabel(g, "pin", land != null ? land.Name : thrCc != "" ? thrCc : L.T("Your country"), yc.X + 16 * S, yc.Y + 14 * S);
                float cy2 = yc.Y + 44 * S;
                foreach (var row in new[] { Tuple.Create(L.T("Share of attacks aimed here"), me), Tuple.Create(L.T("Share that comes from here"), meO) })
                {
                    Txt(g, row.Item1, Draw.fSmall, ink, yc.X + 16 * S, cy2);
                    string v = row.Item2 == null ? (have ? L.T("under the top 100") : "—") : row.Item2.Pct.ToString("0.0", CultureInfo.CurrentCulture) + "% · #" + row.Item2.Rank;
                    var vs = g.MeasureString(v, Draw.fBodyB); Txt(g, v, Draw.fBodyB, ink, yc.Right - 16 * S - vs.Width, cy2 - 1 * S);
                    MsBar(g, yc.X + 16 * S, cy2 + 19 * S, yc.Width - 32 * S, row.Item2 == null ? 0 : row.Item2.Pct / 10.0, Theme.Blue);
                    cy2 += 34 * S;
                }
                if (me != null && !double.IsNaN(me.Prev))
                {
                    double dlt = me.Pct - me.Prev; int lv = dlt > 0.5 ? 1 : 3;
                    string tr = Math.Abs(dlt) < 0.05 ? L.T("Aimed here: the same as the week before") : string.Format(dlt > 0 ? L.T("Aimed here: up from {0}% the week before") : L.T("Aimed here: down from {0}% the week before"), me.Prev.ToString("0.0", CultureInfo.CurrentCulture));
                    using (var tb = new SolidBrush(lv == 1 ? Theme.LvText(1) : Theme.Muted)) Txt(g, tr, Draw.fSmall, tb, new RectangleF(yc.X + 16 * S, cy2 + 2 * S, yc.Width - 32 * S, 18 * S), nowrap);
                }
                // the top five
                var tp = new RectangleF(rx, yc.Bottom + 14 * S, rw, 46 * S + 5 * 32 * S + 40 * S); Kit.Box(g, tp, 14 * S);
                MsLabel(g, "chart", thrMode == "origin" ? L.T("Most attacks come from") : L.T("Most attacks are aimed at"), tp.X + 16 * S, tp.Y + 14 * S);
                float ty = tp.Y + 44 * S; double top = list.Count > 0 ? Math.Max(1, list[0].Pct) : 1;
                if (list.Count == 0) Txt(g, "—", Draw.fSmall, muted, tp.X + 16 * S, ty);
                foreach (var s in list.Take(5))
                {
                    Txt(g, s.Name != "" ? s.Name : s.Cc, Draw.fSmall, ink, new RectangleF(tp.X + 16 * S, ty, tp.Width - 90 * S, 18 * S), nowrap);
                    string v = s.Pct.ToString("0.0", CultureInfo.CurrentCulture) + "%"; var vs = g.MeasureString(v, Draw.fBodyB); Txt(g, v, Draw.fBodyB, ink, tp.Right - 16 * S - vs.Width, ty - 1 * S);
                    MsBar(g, tp.X + 16 * S, ty + 19 * S, tp.Width - 32 * S, s.Pct / top, Theme.Sub); ty += 32 * S;
                }
                using (var two = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                    Txt(g, L.T("Where the machine sits - often a hijacked PC or a rented server - not who is behind it."), Draw.fSmall, muted, new RectangleF(tp.X + 16 * S, tp.Bottom - 40 * S, tp.Width - 32 * S, 36 * S), two);
                y = Math.Max(mc.Bottom, tp.Bottom) + 14 * S;

                // ---- flaws attacked this week
                var fl = thrFlaws ?? new List<WorldThreats.Flaw>(); int fn = Math.Min(fl.Count, 8);
                var fc = new RectangleF(x, y, w, 50 * S + Math.Max(1, fn) * 44 * S + 8 * S); Kit.Box(g, fc, 14 * S);
                MsLabel(g, "firewall", L.T("Flaws attacked for real, new this week"), fc.X + 16 * S, fc.Y + 14 * S);
                float fy = fc.Y + 46 * S;
                if (thrFlaws != null && thrFlawList)
                {
                    string ka = KeptText(thrFlawsAt, thrFlawsBusy, DateTime.Now), kb = L.T("Check again"); float kw = g.MeasureString(kb, Draw.fSmall).Width, aw = g.MeasureString(ka, Draw.fSmall).Width;
                    if (!thrFlawsBusy) MsLink(g, worldCanvas, kb, fc.Right - 16 * S - kw, fc.Y + 14 * S, delegate { WorldFlawsSoon(true); worldCanvas.Invalidate(); });
                    if (aw + kw + g.MeasureString(L.T("Flaws attacked for real, new this week"), Draw.fBodyB).Width + 90 * S < fc.Width) Txt(g, ka, Draw.fSmall, muted, fc.Right - 28 * S - kw - aw, fc.Y + 14 * S);
                }
                if (thrFlaws == null) Txt(g, L.T("Checking..."), Draw.fSmall, muted, fc.X + 16 * S, fy + 4 * S);
                else if (!thrFlawList) { if (!Policy.NoOnline) MsLink(g, worldCanvas, L.T("Turn on Security lists to check your apps") + " ›", fc.X + 16 * S, fy + 4 * S, delegate { OpenSettingsAt("Privacy & online lookups"); }); }
                else if (fn == 0) Txt(g, L.T("None added this week"), Draw.fSmall, muted, fc.X + 16 * S, fy + 4 * S);
                foreach (var f in fl.Take(fn))
                {
                    using (var ln = new Pen(Theme.Line2)) g.DrawLine(ln, fc.X + 16 * S, fy - 2 * S, fc.Right - 16 * S, fy - 2 * S);
                    Draw.LvDot(g, f.State, fc.X + 16 * S, fy + 9 * S, 9 * S, 9 * S);
                    Txt(g, f.Name != "" ? f.Name : f.Cve, Draw.fBodyB, ink, new RectangleF(fc.X + 34 * S, fy + 2 * S, fc.Width * 0.6f, 20 * S), nowrap);
                    Txt(g, f.Product + " · " + f.Cve + " · " + PcKnows.Day(f.Added, DateTime.Now), Draw.fSmall, muted, new RectangleF(fc.X + 34 * S, fy + 21 * S, fc.Width * 0.6f, 18 * S), nowrap);
                    string st = f.State == 2 ? string.Format(L.T("On this PC ({0}) - update it"), f.App) : f.State == 0 ? string.Format(L.T("On this PC ({0}) - updated since"), f.App) : L.T("Not on this PC");
                    using (var sbr = new SolidBrush(f.State == 2 ? Theme.LvText(2) : f.State == 0 ? Theme.LvText(0) : Theme.Muted))
                    { var ss = g.MeasureString(st, Draw.fSmall); Txt(g, st, Draw.fSmall, sbr, new RectangleF(Math.Max(fc.X + 34 * S + fc.Width * 0.6f, fc.Right - 16 * S - ss.Width), fy + 10 * S, Math.Min(ss.Width + 2, fc.Width * 0.4f - 50 * S), 18 * S), nowrap); }
                    fy += 44 * S;
                }
                y = fc.Bottom + 24 * S;
            }
            Need(worldCanvas, y);
        }
    }
}
