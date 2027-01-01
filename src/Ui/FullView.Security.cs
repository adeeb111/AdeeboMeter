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
    // Security: what needs you, what happened, what protects you - every check also runnable on its own.
    // 1.1.9 (Adeeb, 19 Dec: "it just gives you run a security check and after you run you see something, just doesn't feel natural"):
    // the page opens with its answers. Each check's last one is kept (ToolMemory, "sec:<id>") with its time; the daily soft run
    // refreshes this PC's; Check again runs them in front of you, the older answer staying until the new one is in.
    // Defensive only; every fix opens the Windows screen (or your router's page) where you change it yourself.
    sealed partial class FullView
    {
        Panel securityPage; DB secCanvas; RoundBox secSite; PillButton secRun;
        readonly Dictionary<string, List<string[]>> secRes = new Dictionary<string, List<string[]>>();
        volatile bool secBusy; int secOf, secDone;   /* how many checks this run has, and has finished */
        readonly Dictionary<string, DateTime> secWhen = new Dictionary<string, DateTime>(StringComparer.Ordinal);   /* when each shown answer was found (under secRes' lock) */
        volatile string secNow = ""; DateTime secAt; volatile bool secStop; DateTime secCopied;
        readonly HashSet<string> secOpen = new HashSet<string>(StringComparer.Ordinal);   /* the groups opened to show every check */
        static readonly string[][] SecGroups = { new[] { "pc", "THIS PC" }, new[] { "net", "YOUR NETWORK" }, new[] { "sites", "YOUR SITES" } };

        Panel BuildSecurityPage()
        {
            securityPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, Sc(64)), BackColor = Theme.Page, Padding = new Padding(Sc(21), Sc(14), Sc(8), Sc(6)), WrapContents = true };
            secRun = new PillButton(L.T("Check again"), PillButton.K.Primary); secRun.Click += delegate { if (secBusy) secStop = true; else SecRun(null); };
            secSite = new RoundBox(Sc(320), Draw.fInput, L.T("Your website or mail domain (optional)")) { Margin = new Padding(Sc(3), 0, 0, 0) };
            secSite.Box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (!secBusy) SecRun(null); } };
            bar.Controls.Add(secSite);   /* 1 Jan 2027: the button is in the tab row (FullView.Again.cs) */
            secCanvas = new DB { Name = "secCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            secCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintSecurity(e.Graphics); }; Wire(secCanvas);
            securityPage.Controls.Add(secCanvas); securityPage.Controls.Add(bar); securityPage.Controls.Add(HeadStrip("shield", "Checkup"));
            return securityPage;
        }
        static readonly char[] SiteSep = { ' ', ',', ';' };
        List<string> SecSites()
        {
            var l = new List<string>(); string t = secSite.Box.Text.Trim(); if (t != "") l.AddRange(t.Split(SiteSep, StringSplitOptions.RemoveEmptyEntries));
            l.AddRange(Cfg.Pins); return l;
        }
        static bool SecPcOnly(Security.Check c) { return c.Group == "pc"; }
        // the kept answers into the page: the newer one wins; a site's answer only while the same sites are asked about
        void SecLoad()
        {
            string key = string.Join("|", SecSites().Select(s => (s ?? "").Trim())).TrimEnd('|');
            lock (secRes) foreach (var c in Security.All)
            {
                var r = ToolMemory.Latest(SoftRun.SecPrefix + c.Id, ToolMemory.View); DateTime was; if (r == null || c.Group == "sites" && r.Key != key) continue;
                if (secWhen.TryGetValue(c.Id, out was) && was >= r.At) continue; secRes[c.Id] = r.Rows; secWhen[c.Id] = r.At;
            }
        }
        volatile bool secVisBusy; DateTime secVisAt = DateTime.MinValue;
        // the page opens: kept answers at once; this PC's checks run by themselves only when there is nothing to show yet
        void SecShown()
        {
            if (secBusy) return; if (!ToolMemory.Ready) { ToolMemory.Warm(); return; }
            SecFromKept(); int have; lock (secRes) have = Security.All.Count(c => SecPcOnly(c) && secRes.ContainsKey(c.Id));
            if (have == 0) { SecRun(null, true); return; }
            SecPicRead();
        }
        // 26 Dec: Home and the Summary ask for it too - they said "no checkup yet" until the Checkup page had been open
        void SecPicRead()
        {
            if (secVisBusy || secVis == null || !secVis.Waiting || PageKeep.Testing) return;
            secVisBusy = true;   /* no picture was ever kept: read once, off the window's thread, the locks showing meanwhile */
            Task.Factory.StartNew(() =>
            {
                try { var d = SecVisual(SecRowsOf); SecPicKeep(d); secVis = d; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("security picture: " + e.Message); }
                secVisBusy = false; try { BeginInvoke((Action)delegate { if (IsDisposed) return; if (tab == "security") secCanvas.Invalidate(); else if (tab == "secview") secviewCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
        // when the oldest of this PC's shown answers was found
        DateTime SecOldest() { lock (secRes) { var l = Security.All.Where(SecPcOnly).Where(c => secWhen.ContainsKey(c.Id)).Select(c => secWhen[c.Id]).ToList(); return l.Count == 0 ? DateTime.MinValue : l.Min(); } }
        void SecRun(string only) { SecRun(only, false); }
        // one check (id) or all of them (null); results land as they come, the page repaints after each. pcOnly: just this PC's
        void SecRun(string only, bool pcOnly)
        {
            if (secBusy) return; secBusy = true; secStop = false; secRun.Text = AdeeboMeter.L.T("Stop");
            var sites = SecSites(); var list = Security.All.Where(c => (only == null || c.Id == only) && (!pcOnly || SecPcOnly(c))).ToList(); secOf = list.Count; secDone = 0;
            if (only == null) Program.Log("security checkup started");
            secCanvas.Invalidate();
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin(L.T("Running the security checkup")); try { 
                foreach (var c in list)
                {
                    if (secStop) break; secNow = L.T(c.Title);   /* hunt 19 H9-1: the checks' names in the app's language */
                    try { BeginInvoke((Action)delegate { if (IsDisposed) return; secCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
                    var r = Security.RunOne(c, M, sites); lock (secRes) { secRes[c.Id] = r; secWhen[c.Id] = DateTime.Now; } secDone++;
                    ToolMemory.Put(SoftRun.SecPrefix + c.Id, c.Group == "sites" ? sites.ToArray() : null, r);
                }
                // the picture (FullView.SecVisual.cs): the locks from these answers, plus this month's Windows fixes and the apps -
                // after a whole run, or a single check again once there is a picture to update
                if (!secStop && (only == null || secVis != null))
                {
                    secNow = L.T("Windows fixes and apps");
                    try { BeginInvoke((Action)delegate { if (IsDisposed) return; secCanvas.Invalidate(); }); } catch (InvalidOperationException) { }
                    try { var d = SecVisual(SecRowsOf); SecPicKeep(d); secVis = d; }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("security picture: " + e.Message); }
                }
                secNow = ""; secAt = secVisAt = DateTime.Now;
                try { BeginInvoke((Action)delegate { if (IsDisposed) return; secBusy = false; secRun.Text = AdeeboMeter.L.T("Check again"); secCanvas.Invalidate(); if (secviewCanvas != null && tab == "secview") secviewCanvas.Invalidate(); }); } catch (InvalidOperationException) { secBusy = false; }
            } finally { __bz.End(); } }, TaskCreationOptions.LongRunning);
        }
        // 21 Dec PC test: the headline said "3 things to fix", the ring "2 to fix · 11 worth a look" and My Security's Overview
        // "Nothing to look at", all at once - each counted something else. These are the headline's own count, one per check
        // that found something (a problem or worth a look - the headline calls both "to fix"); look stays 0
        // 26 Dec: the one list of what to fix, the red ones first - the checkup's rows, then missing Windows fixes and apps with attacked flaws.
        // Home, the Summary, What changed and the Checkup count this list and show it in this order ("10 to fix" stood over 14 rows)
        internal List<Tuple<string, string[]>> SecFixes()
        {
            Dictionary<string, List<string[]>> res; lock (secRes) res = new Dictionary<string, List<string[]>>(secRes); var vis = secVis; var fix = new List<Tuple<string, string[]>>();
            if (res.Count == 0) return vis == null ? fix : vis.Fix.ToList();
            foreach (var c in Security.All) { List<string[]> rr; if (!res.TryGetValue(c.Id, out rr)) continue; rr = Security.Judge(c.Id, rr, Cfg.SecStrict); foreach (var o in rr.Where(o => o[0] == "2").Concat(rr.Where(o => o[0] == "1"))) fix.Add(Tuple.Create(c.Id, o)); }
            if (vis != null) { bool upd = fix.Any(t => t.Item1 == "updates"); foreach (var t in vis.Fix.Where(t => t.Item1 == "" && (t.Item2 != vis.Patch || !upd))) fix.Add(Tuple.Create("", t.Item2)); }   /* the updates check may have said it already */
            return fix.OrderByDescending(t => t.Item2[0] == "2" ? 2 : 1).ToList();
        }
        internal bool SecCounts(out int fix, out int look)
        {
            fix = 0; look = 0; Dictionary<string, List<string[]>> res; lock (secRes) res = new Dictionary<string, List<string[]>>(secRes);
            if (res.Count == 0) return false;
            fix = SecFixes().Count; return true;
        }
        static int SecLevel(List<string[]> r) { var l = r.Select(x => int.Parse(x[0], CultureInfo.InvariantCulture)).ToList(); return l.Contains(2) ? 2 : l.Contains(1) ? 1 : l.Contains(0) ? 0 : 3; }
        static readonly HashSet<string> SecTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "UserAccountControlSettings.exe", "SystemPropertiesRemote.exe", "optionalfeatures.exe", "ncpa.cpl", "certmgr.msc", "certlm.msc", "taskschd.msc", "netplwiz.exe", "taskmgr.exe" };
        // 26 Dec: an old Wireshark said "Open the router"
        internal static string SecFixWords(string fx) { return fx.IndexOf("wireshark.org", StringComparison.Ordinal) > 0 || fx.IndexOf("npcap.com", StringComparison.Ordinal) > 0 ? "Get the new version" : fx.StartsWith("url:", StringComparison.Ordinal) ? "Open the router" : "Open setting"; }
        string secMsg = "";
        static bool SecFix(string f)
        {
            try
            {
                if (f.StartsWith("ms-settings:", StringComparison.Ordinal) || f.StartsWith("windowsdefender:", StringComparison.Ordinal)) { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true })) { } }
                else if (f.StartsWith("url:http://", StringComparison.Ordinal) || f.StartsWith("url:https://", StringComparison.Ordinal)) { Uri u; if (Uri.TryCreate(f.Substring(4), UriKind.Absolute, out u)) using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true })) { } }
                else if (f == "shell:RecycleBinFolder") { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), f) { UseShellExecute = false })) { } }
                else if (f.StartsWith("folder:", StringComparison.Ordinal))   /* 29 Nov: one of PcHealth's known places, opened in Explorer - a folder, never a file */
                { string p = PcHealth.PlacePath(f.Substring(7)); if (p != null && p.Length > 3) p = p.TrimEnd(System.IO.Path.DirectorySeparatorChar);   /* a quoted path must not end in a backslash */ if (p != null) using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + p + "\"") { UseShellExecute = false })) { } }
                else if (SecTools.Contains(f)) { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, f)) { UseShellExecute = true })) { } }
            }
            catch (Exception e) { if (!(e is System.ComponentModel.Win32Exception || e is InvalidOperationException || e is System.IO.FileNotFoundException)) throw; Program.Log("security fix " + f + ": " + e.Message); return false; }
            return true;
        }
        void PaintSecurity(Graphics g)
        {
            g.TranslateTransform(secCanvas.AutoScrollPosition.X, secCanvas.AutoScrollPosition.Y);
            Begin(secCanvas); Again(secCanvas, L.T(secBusy ? "Stop" : "Check again"), secBusy ? (Action)delegate { secStop = true; } : delegate { SecRun(null); });
            float x = 24 * S, y = 14 * S, w = secCanvas.ClientSize.Width - 48 * S;
            Dictionary<string, List<string[]>> res; lock (secRes) res = new Dictionary<string, List<string[]>>(secRes);
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var link = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue))
            {
                // 24 Nov (the approved mockup): one summary card with the counts, the things to fix first with their button, then
                // the three groups as one line each with their checks as small chips (open a group for all of them)
                foreach (var id in res.Keys.ToList()) res[id] = Security.Judge(id, res[id], Cfg.SecStrict);   /* the kept answers stay as found */
                if (res.Count > 0) y = PaintSecLevel(g, x, y, w, muted);
                int[] n = new int[4]; foreach (var r in res.Values) n[SecLevel(r)]++;
                var fix = SecFixes(); int toFix = fix.Count;
                {
                    /* 19 Dec (T60-1): a stopped or single-check run is never headlined as the whole checkup */
                    /* 1.1.9: this PC's checks are the page's own answer; the network's and the sites' join when Check again runs them.
                       An answer over two days old never says "nothing to fix" - it says how old it is */
                    int pcAll = Security.All.Count(SecPcOnly), pcHave = Security.All.Count(c => SecPcOnly(c) && res.ContainsKey(c.Id)); bool partial = !secBusy && pcHave < pcAll;
                    DateTime oldest = SecOldest(); bool old = !secBusy && oldest > DateTime.MinValue && Clock.Age(oldest).TotalDays > 2; string ago = oldest > DateTime.MinValue ? Checkups.Ago(oldest) : "";
                    string head = secBusy ? L.T("Checking") + ": " + secNow + "..." : res.Count == 0 ? L.T("Security checkup") : toFix == 0 && old ? string.Format(L.T("Last checked {0}. Check again to be sure."), ago) : toFix == 0 ? L.T(partial ? "Nothing to fix in the checks that ran." : "Nothing to fix on this PC.") : string.Format(L.T(toFix == 1 ? "{0} thing to fix on this PC." : "{0} things to fix on this PC."), toFix);
                    string sub = secMsg != "" ? secMsg : secBusy ? Math.Min(secOf, secDone + 1) + " " + L.T("of") + " " + secOf : res.Count == 0 ? Security.All.Count + " " + L.T("checks of this PC, your network and your sites.") : partial ? string.Format(L.T("{0} of {1} checks of this PC ran - press Check again for all of them."), pcHave, pcAll) : res.Count + " " + L.T("checks") + " · " + string.Format(L.T("checked {0}"), ago);
                    float numW = res.Count > 0 ? 270 * S : 0, tw = w - 40 * S - numW;
                    float hh = Draw.Measure(head, Draw.fBig, (int)tw).Height, sh = Draw.Measure(sub, Draw.fSmall, (int)tw).Height;
                    var card = new RectangleF(x, y, w, Math.Max(76 * S, 18 * S + hh + 4 * S + sh + 18 * S)); Kit.Box(g, card, 14 * S);
                    Draw.Str(g, head, Draw.fBig, ink, new RectangleF(x + 20 * S, y + 18 * S, tw, hh + 4));
                    using (var sb = new SolidBrush(Theme.Sub)) Draw.Str(g, sub, Draw.fSmall, sb, new RectangleF(x + 20 * S, y + 22 * S + hh, tw, sh + 4));
                    if (res.Count > 0)
                    {
                        float nx = x + w - 20 * S;
                        if (!secBusy)
                        {
                            string ct = secCopied > DateTime.Now.AddSeconds(-3) ? L.T("Copied") : L.T("Copy as text"); var cs = g.MeasureString(ct, Draw.fSmall);
                            var cr = new RectangleF(nx - cs.Width, y + (card.Height - cs.Height) / 2, cs.Width, cs.Height); Draw.Str(g, ct, Draw.fSmall, link, cr.X, cr.Y);
                            ActNamed(secCanvas, cr, delegate { try { Clipboard.SetText(SecurityText()); secCopied = DateTime.Now; } catch (Exception ce) { CopyFailed(ce); } secCanvas.Invalidate(); }, L.T("Copy as text"));
                            nx = cr.X - 24 * S;
                        }
                        foreach (var it in new[] { Tuple.Create(n[3], L.T("couldn't check"), Theme.Sub), Tuple.Create(n[0], L.T("fine"), Theme.LvText(0)) })   /* what to fix is the headline: one check can find several things, so its number never added up to the checks here */
                        {
                            string v = it.Item1.ToString(CultureInfo.CurrentCulture); var vs = g.MeasureString(v, Draw.fCardNum); var ls = g.MeasureString(it.Item2, Draw.fSmall); float cw0 = Math.Max(vs.Width, ls.Width);
                            using (var vb = new SolidBrush(it.Item3)) Draw.Str(g, v, Draw.fCardNum, vb, nx - cw0 + (cw0 - vs.Width) / 2, y + 12 * S);
                            using (var lb = new SolidBrush(Theme.Sub)) Draw.Str(g, it.Item2, Draw.fSmall, lb, nx - cw0 + (cw0 - ls.Width) / 2, y + 12 * S + vs.Height - 4 * S);
                            nx -= cw0 + 20 * S;
                        }
                    }
                    y += card.Height + 14 * S;
                }
                var vis = secVis;   /* the page opens looking as it does after a run (Adeeb, 19 Dec): the circle first, from the kept answers */
                // the picture: ring, Windows' locks, Windows fixes and apps (merged in from PC Care, 2 Dec)
                if (vis != null) using (var subB = new SolidBrush(Theme.Sub)) y = PaintSecVisual(g, x, y, w, vis, ink, subB, muted);
                // the things to fix first: every risky or worth-a-look row, with the button that opens its Windows setting
                { string wc = L.T("What changed, and what ran while you were away") + " ›"; var ws = g.MeasureString(wc, Draw.fBody); MsLink(g, secCanvas, wc, x, y, delegate { GoTab("secview"); }); y += ws.Height + 14 * S; }
                if (fix.Count > 0)
                {
                    float rowH = 62 * S; var fc = new RectangleF(x, y, w, fix.Count * rowH); Kit.Box(g, fc, 14 * S); float ry = y;
                    using (var lp = new Pen(Theme.Line2))
                        for (int i = 0; i < fix.Count; i++)
                        {
                            var o = fix[i].Item2; string id = fix[i].Item1; int lv = int.Parse(o[0], CultureInfo.InvariantCulture);
                            string fx = o.Length > 5 && o[5].StartsWith("fix:", StringComparison.Ordinal) ? o[5].Substring(4) : "";
                            float bw = 0;
                            if (fx != "")
                            {
                                string bt = L.T(SecFixWords(fx)); var bs = g.MeasureString(bt, Draw.fBtn);
                                var br = new RectangleF(x + w - 16 * S - bs.Width - 28 * S, ry + (rowH - 36 * S) / 2, bs.Width + 28 * S, 36 * S); bw = br.Width + 16 * S;
                                Theme.Fill(g, br, 10 * S, Theme.Card); Theme.Stroke(g, br, 10 * S, Theme.Line, 1);
                                using (var bb = new SolidBrush(Theme.BlueText)) Draw.Str(g, bt, Draw.fBtn, bb, br.X + 14 * S, br.Y + (36 * S - bs.Height) / 2);
                                string f2 = fx; ActNamed(secCanvas, br, delegate { secMsg = SecFix(f2) ? "" : L.T("Windows didn't open that setting."); secCanvas.Invalidate(); }, bt + ": " + L.T(o[1]));
                            }
                            Draw.LvDot(g, lv, x + 18 * S, ry + 16 * S, 8 * S, 8 * S);
                            using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                            {
                                float tx = x + 38 * S, tw2 = w - 38 * S - 20 * S - bw;
                                Draw.Str(g, L.T(o[1]) + (o[2] != "" ? " - " + o[2] : ""), Draw.fBodyB, ink, new RectangleF(tx, ry + 11 * S, tw2, 20 * S), nf);
                                Draw.Str(g, o[3], Draw.fSmall, muted, new RectangleF(tx, ry + 33 * S, tw2, 18 * S), nf);
                            }
                            if (id != "") ActNamed(secCanvas, new RectangleF(x, ry, w - bw, rowH), delegate { SecRun(id); }, L.T(o[1]) + (o[2] != "" ? " - " + o[2] : ""));   /* 20 Dec: missing Windows fixes and attacked apps aren't a check to run again */
                            ry += rowH; if (i + 1 < fix.Count) g.DrawLine(lp, x + 16 * S, ry, x + w - 16 * S, ry);
                        }
                    y = fc.Bottom + 14 * S;
                }
                // what happened: who used the camera, microphone and location (1.1.9)
                y = PaintSecUse(g, x, y, w);
                // the groups: one line each, the checks as chips with their dot; open a group to see every chip
                {
                    // laid out first by the texts' own widths, so the card and each group are exactly as high as their chips: the height was
                    // guessed from a chip's usual width, and an open group's last rows ran over the next group's line (R119 pages)
                    var chips = SecGroups.Select(gr => SecChips(g, Security.All.Where(c => c.Group == gr[0]).Select(c => L.T(c.Title)).ToList(), secOpen.Contains(gr[0]), x + 62 * S, x + w - 20 * S)).ToList();
                    Func<int, float> groupH = i => 58 * S + (chips[i].Max(r => r.Y) + 1) * 32 * S + 12 * S;   /* Y = the row a chip is on */
                    float total = Enumerable.Range(0, SecGroups.Length).Sum(groupH);
                    Kit.Box(g, new RectangleF(x, y, w, total), 14 * S);
                    using (var lp = new Pen(Theme.Line2))
                        for (int gi = 0; gi < SecGroups.Length; gi++)
                        {
                            var grp = SecGroups[gi]; bool open = secOpen.Contains(grp[0]); float gh = groupH(gi);
                            var checks = Security.All.Where(c => c.Group == grp[0]).ToList();
                            int fine = checks.Count(c => { List<string[]> r0; return res.TryGetValue(c.Id, out r0) && SecLevel(r0) == 0; }), cant = checks.Count(c => { List<string[]> r0; return res.TryGetValue(c.Id, out r0) && SecLevel(r0) == 3; });
                            Glyphs.Tile(g, grp[0] == "pc" ? "pc" : grp[0] == "net" ? "cpe" : "lock", new RectangleF(x + 16 * S, y + 14 * S, 34 * S, 34 * S), Kit.Accent("security"), 9 * S);
                            string gname = Kit.Sent(grp[1]); var gs = g.MeasureString(gname, Draw.fBodyB); Draw.Str(g, gname, Draw.fBodyB, ink, x + 62 * S, y + 21 * S);
                            string gsub = checks.Count + " " + L.T("checks") + (!checks.Any(c => res.ContainsKey(c.Id)) ? " · " + L.T("Not checked yet") : res.Count > 0 ? " · " + fine + " " + L.T("fine") + (cant > 0 ? ", " + cant + " " + L.T("couldn't check") : "") : "");
                            Draw.Str(g, gsub, Draw.fSmall, muted, x + 62 * S + gs.Width + 6 * S, y + 23 * S);
                            // the chevron: open or close the group
                            using (var cp = new Pen(Theme.Sub, 1.6f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                            { float ax = x + w - 28 * S, ay = y + 31 * S, d = open ? -1 : 1; g.DrawLines(cp, new[] { new PointF(ax - 5 * S, ay - 2.5f * S * d), new PointF(ax, ay + 2.5f * S * d), new PointF(ax + 5 * S, ay - 2.5f * S * d) }); }
                            string gid = grp[0]; Act(secCanvas, new RectangleF(x, y, w, 58 * S), delegate { if (!secOpen.Remove(gid)) secOpen.Add(gid); secCanvas.Invalidate(); }, gname);
                            int shownN = Math.Min(checks.Count, chips[gi].Count - (open ? 0 : 1));   /* closed: the last place is "+N more"'s */
                            for (int ci = 0; ci < shownN; ci++)
                            {
                                var c = checks[ci]; var at = chips[gi][ci];
                                List<string[]> r0; bool done = res.TryGetValue(c.Id, out r0); int lv = done ? SecLevel(r0) : -1;
                                string t = L.T(c.Title);
                                var chr = new RectangleF(at.X, y + (58 + 32 * at.Y) * S, at.Width, 26 * S); Theme.Fill(g, chr, 7 * S, Theme.Soft);
                                if (lv >= 0) Draw.LvDot(g, lv, chr.X + 10 * S, chr.Y + 9 * S, 8 * S, 8 * S); else using (var ob = new Pen(Theme.Line, 1.4f * S)) g.DrawEllipse(ob, chr.X + 10 * S, chr.Y + 9 * S, 8 * S, 8 * S);
                                using (var cb = new SolidBrush(Theme.Sub)) Draw.Str(g, t, Draw.fSmall, cb, chr.X + 22 * S, chr.Y + (26 * S - Draw.fSmall.GetHeight(g)) / 2);
                                string cid = c.Id; ActNamed(secCanvas, chr, delegate { SecRun(cid); }, t); Hint(secCanvas, chr, "sec." + cid);
                            }
                            if (!open && shownN < checks.Count)
                            {
                                string more = "+" + (checks.Count - shownN) + " " + L.T("more"); var at = chips[gi][shownN];
                                var mr = new RectangleF(at.X, y + (58 + 32 * at.Y) * S, at.Width, 26 * S); Theme.Fill(g, mr, 7 * S, Theme.Soft); using (var mb = new SolidBrush(Theme.BlueText)) Draw.Str(g, more, Draw.fSmall, mb, mr.X + 10 * S, mr.Y + (26 * S - Draw.fSmall.GetHeight(g)) / 2);
                                Act(secCanvas, mr, delegate { secOpen.Add(gid); secCanvas.Invalidate(); }, gname + " " + more);
                            }
                            y += gh; if (gi + 1 < SecGroups.Length) g.DrawLine(lp, x, y, x + w, y);
                        }
                    y += 16 * S;
                }
                string foot = L.T("Not done on purpose: trying default passwords, looking you up in breach databases (that would send your details to a website), scanning other people's devices, or changing anything for you.");
                var fh = Draw.Measure(foot, Draw.fSmall, (int)w).Height; Draw.Str(g, foot, Draw.fSmall, muted, new RectangleF(x, y, w, fh + 4)); y += fh + 10 * S;
            }
            Need(secCanvas, y);
        }
        // where a group's check chips go: X and Width in the page's units, Y the row number. Open: every check, wrapped. Closed: what fits
        // on one row (5 at most when there are over 6), then the place of "+N more" as the last one
        internal List<RectangleF> SecChips(Graphics g, List<string> titles, bool open, float left, float right)
        {
            var l = new List<RectangleF>(); float cx = left; int row = 0; Func<string, float> wide = t => g.MeasureString(t, Draw.fSmall).Width;
            float more = open ? 0 : wide("+" + titles.Count + " " + L.T("more")) + 20 * S;
            foreach (var t in titles)
            {
                if (!open && l.Count >= 5 && titles.Count > 6) break;
                float w = Math.Min(wide(t) + 30 * S, right - left - (open ? 0 : more + 6 * S));
                if (cx + w + (open || l.Count + 1 == titles.Count ? 0 : more + 6 * S) > right && cx > left) { if (!open) break; cx = left; row++; }
                l.Add(new RectangleF(cx, row, w, 26 * S)); cx += w + 6 * S;
            }
            if (!open) l.Add(new RectangleF(cx, row, more, 26 * S));
            return l;
        }
        // Copy as text for the scorecard (Ctrl+C on the page)
        public string SecurityText()
        {
            DateTime when = secAt; if (when == DateTime.MinValue) lock (secRes) if (secWhen.Count > 0) when = secWhen.Values.Max();   /* 20 Dec: answers kept from the daily run - not 0001-01-01 */
            var sb = new System.Text.StringBuilder(); sb.AppendLine("AdeeboMeter " + Program.Version + " security checkup · " + (when == DateTime.MinValue ? "not run yet" : when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
            int ran; lock (secRes) ran = secRes.Count;
            if (ran < Security.All.Count) sb.AppendLine("Partial: " + ran + " of " + Security.All.Count + " checks ran.");   /* T60-1 */
            if (Cfg.SecStrict) sb.AppendLine("Judged at the Strict level.");
            string[] lab = { "good", "worth a look", "risky", "can't tell" };
            lock (secRes) foreach (var c in Security.All) { List<string[]> r; if (!secRes.TryGetValue(c.Id, out r)) continue; foreach (var o in Security.Judge(c.Id, r, Cfg.SecStrict)) sb.AppendLine("[" + lab[int.Parse(o[0], CultureInfo.InvariantCulture)] + "] " + o[1] + ": " + o[2] + (o[3] != "" ? "  - " + o[3] : "")); }
            return sb.ToString();
        }
    }
}
