// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // PC Care (My PC › PC Care, Adeeb 29 Nov: "not only a network tool but also PC maintenance and fixing"): one page that says
    // whether this PC is OK and what to do about it.
    // - The cards are the Toolbox's own PC tools, run one after another off the window thread when the page opens - nothing
    //   runs in the background. Results are kept 10 minutes for every window; a card opens its tool with that result.
    // - Quick fixes: safe, no admin, the disruptive ones asked first (CareFix.cs).
    // - Needs admin: shown with the command to copy, never run by AdeeboMeter.
    sealed partial class FullView
    {
        // tool, title, glyph, colour - the same icon, colour and name as Hardware & health › Look deeper, so a tool looks the same
        // wherever it's met
        // 2 Dec ("put the 245 tools to work", the approved tile mockup): eight areas, each made of the Toolbox's own PC tools
        // (SectionSay.PcAreas). Opening the page runs one quick tool per area (CareRun); the area's other tools add their kept
        // answers (ToolMemory, 7 days) when someone ran them. An area with no answer at all is Unknown, never fine.
        static string[][] CareCards { get { return SectionSay.PcAreas.Where(a => a[0] != "security").ToArray(); } }   /* 21 Dec: the Security tile lives in My Security › Overview now (its tools still run here, their answers shown there) */
        static readonly string[] CareRun = { "disk", "pressure", "fullspeed", "battery", "charger", "woke", "drivers", "winupdate", "crash", "bsod", "pcsecure", "unwanted", "browserext", "startup", "tidy" };   /* 1.1.9: fullspeed, charger, woke, browserext */   /* hunt 19 H4-2: Security's own check runs too */
        static string CareAreaOf(string tool) { var a = SectionSay.PcAreas.FirstOrDefault(z => z.Skip(4).Contains(tool)); return a != null ? a[0] : tool; }
        // 2 Dec Windows test ("1 of 10" beside an 8-part bar; "Waiting..." over "Couldn't check"): an area in the run going now is
        // 0 answered (or no run going), 1 being checked, 2 waiting for its turn - the count, the bar and the tile all read this
        internal static int CareRunState(string area, ICollection<string> answered, bool busy, string now)
        {
            if (!busy) return 0;
            var mine = CareRun.Where(c => CareAreaOf(c) == area).ToList();
            if (mine.Count == 0 || mine.All(answered.Contains)) return 0;
            return now != "" && CareAreaOf(now) == area ? 1 : 2;
        }
        // "Checking this PC... n of 8": the area being checked now, out of the eight on the bar
        internal static int CareStep(ICollection<string> answered, bool busy, string now)
        {
            return Math.Min(CareCards.Length, CareCards.Count(a => CareRunState(a[0], answered, busy, now) == 0) + 1);
        }
        string careArea = "";   /* the area opened under the tiles: its tools, each with its last answer */
        int careHot = -1;
        // the mouse over a card: only that card and the one it left are drawn again (page coordinates, the canvas scrolls)
        void CareHover(Point client)
        {
            var asp = careCanvas.AutoScrollPosition; var p = new PointF(client.X - asp.X, client.Y - asp.Y); int hit = -1;
            for (int i = 0; i < CareCards.Length; i++) { RectangleF r; if (careRects.TryGetValue(CareCards[i][0], out r) && r.Contains(p)) { hit = i; break; } }
            if (hit == careHot) return;
            int was = careHot; careHot = hit;
            foreach (int k in new[] { was, hit }) { RectangleF r; if (k >= 0 && careRects.TryGetValue(CareCards[k][0], out r)) CareInvalidate(r); }
        }
        void CareInvalidate(RectangleF page) { var asp = careCanvas.AutoScrollPosition; var rr = Rectangle.Round(page); rr.Offset(asp.X, asp.Y); rr.Inflate(4, 4); careCanvas.Invalidate(rr); }
        // shared by every window: one check at a time, kept 10 minutes
        static readonly Dictionary<string, List<string[]>> careRes = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        static readonly HashSet<string> careChanged = new HashSet<string>(StringComparer.Ordinal);   /* cards that got a result since the page last looked */
        static volatile bool careBusy, careHung; static DateTime careAt; static readonly HashSet<string> careStuck = new HashSet<string>(); static string careNow = ""; static CareFix.TempScan careTemp;
        static readonly Dictionary<string, KeyValuePair<int, string>> careMsg = new Dictionary<string, KeyValuePair<int, string>>(StringComparer.Ordinal);   /* a fix's answer: level, text */
        static volatile string careFixing = "";
        static readonly Dictionary<string, double> careBar = new Dictionary<string, double>(StringComparer.Ordinal);   /* a tile's bar, 0..1: Disk = the Windows drive's space used, Memory = memory in use (Hunt5: a number people read at a glance) */
        Panel carePage; DB careCanvas; readonly Dictionary<string, RectangleF> careRects = new Dictionary<string, RectangleF>(StringComparer.Ordinal); string careCopied = ""; DateTime careCopiedAt;

        Panel BuildCarePage()
        {
            carePage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            careCanvas = new DB { Name = "careCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            careCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintCare(e.Graphics); }; Wire(careCanvas);
            careCanvas.MouseMove += delegate(object s, MouseEventArgs e) { CareHover(e.Location); }; careCanvas.MouseLeave += delegate { CareHover(new Point(-100000, -100000)); };
            carePage.Controls.Add(careCanvas);
            return carePage;
        }
        // 1.1.9 (Adeeb, 19 Dec): the soft run got the answers ready, so the page opens with them and Check again runs the checks in
        // front of you. 22 Dec: an old answer is shown with its age and stays until then - opening the page runs only the checks
        // that never had an answer, behind the ones that do
        static DateTime CareOldest() { DateTime o = DateTime.MaxValue; foreach (var id in CareRun) { var r = ToolMemory.Latest(id, ToolMemory.View); if (r == null) return DateTime.MinValue; if (r.At < o) o = r.At; } return o; }
        static volatile bool careLight;
        void CareShown()
        {
            if (careBusy) return; if (!ToolMemory.Ready) { ToolMemory.Warm(); return; }   /* KeptTick calls again once they're read in */
            CareLight(); if (CareOldest() != DateTime.MinValue) return;
            if (careAt == DateTime.MinValue || (DateTime.Now - careAt).TotalMinutes >= 10) CareCheck(true);
        }
        static CareFix.TempScan careTempKept; static DateTime careTempKeptAt; static volatile bool careCounting;   /* the last count of old temp files, as a line - cleaning up always counts again first */
        static void CareTempKeep(CareFix.TempScan ts) { if (ts != null && !ts.Refused && !SelfTest.Running) PageKeep.Keep("temp", new PageKeep.Temp { Files = ts.Files, Bytes = ts.Bytes, Partial = ts.Partial }); }
        // the live parts of a page shown from kept answers: the two bars and the temp files' count
        void CareLight()
        {
            if (careLight) return; careLight = true;
            new Thread(() =>
            {
                try
                {
                    foreach (var id in new[] { "disk", "pressure" }) { double v = CareBarNow(id); if (!double.IsNaN(v)) lock (careRes) careBar[id] = v; }
                    /* 22 Dec: the walk over a big temp folder takes seconds - its last count is shown with its age; only with none kept is it counted now */
                    if (careTemp == null)
                    {
                        var r = ToolMemory.Latest(PageKeep.Prefix + "temp", ToolMemory.View); var kt = PageKeep.Unrow<PageKeep.Temp>(r);
                        if (kt != null) { careTempKeptAt = r.At; careTempKept = new CareFix.TempScan { Files = kt.Files, Bytes = kt.Bytes, Partial = kt.Partial }; }
                        else if (!PageKeep.Testing) { var ts = CareFix.ScanTemp(TimeSpan.FromMinutes(30)); if (careTemp == null) { careTemp = ts; CareTempKeep(ts); } }
                    }
                    lock (careRes) careChanged.Add("*");
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care: " + e.Message); }
                finally { careLight = false; }
            }) { IsBackground = true, Name = "pc care look", Priority = ThreadPriority.BelowNormal }.Start();
        }
        // Clean up pressed on a kept count: counted again first (seconds), then the question with the new number
        void CareCount()
        {
            if (careCounting) return; careCounting = true; lock (careRes) careChanged.Add("*");
            new Thread(() =>
            {
                bool ok = false;
                try { var ts = CareFix.ScanTemp(TimeSpan.Zero); careTemp = ts; CareTempKeep(ts); ok = true; }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care: " + e.Message); }
                finally { careCounting = false; lock (careRes) careChanged.Add("*"); }
                if (ok) try { BeginInvoke((Action)delegate { if (!IsDisposed && tab == "care") CareFixRun("temp"); }); } catch (InvalidOperationException) { }
            }) { IsBackground = true, Name = "pc care count", Priority = ThreadPriority.BelowNormal }.Start();
        }
        // every card's tool, one after another, at a low priority - the window keeps answering
        void CareCheck() { CareCheck(false); }
        volatile string[] careSkip = new string[0];   /* the checks this run leaves alone: they have an answer, so no tile waits for them */
        // missing: only the checks with no answer yet (the page opened before the soft run got to them); the rest stays as it is
        void CareCheck(bool missing)
        {
            if (careBusy) return; if (PageKeep.Testing) { PageKeep.Asked("care"); return; }
            careBusy = true; careNow = ""; careHung = false; if (!missing) careTemp = careTempKept = null;   /* review r3: the old temp count isn't shown while the new one is counted */
            var tools = Tools2(); var jobs = CareRun.Where(c => !missing || ToolMemory.Latest(c, ToolMemory.View) == null).Select(c => tools.FirstOrDefault(t => t.Id == c)).Where(t => t != null).ToList();
            careSkip = CareRun.Except(jobs.Select(t => t.Id)).ToArray();
            lock (careRes) { careRes.Clear(); careMsg.Clear(); careChanged.Clear(); careChanged.Add("*"); }   /* hunters17: Check again starts clean - no answer from an earlier fix stays on a card */
            new Thread(() =>
            {
                try
                {
                    if (!missing) { var cst = Cost.Start(); var ts = CareFix.ScanTemp(TimeSpan.Zero); Cost.Stop("care.temp-scan", cst);   /* Check again counts fresh; Quick tidy, next in this run, reuses it */ careTemp = ts; CareTempKeep(ts); lock (careRes) careChanged.Add("fix:temp"); }
                    foreach (var t in jobs)
                    {
                        careNow = t.Id; lock (careRes) careChanged.Add(CareAreaOf(t.Id));
                        List<string[]> rows = null; var box = new object[2];   /* the job's answer [0] or error [1]: read only once it has finished - a late answer never lands in this run */
                        /* review: a tool that hangs (WMI, a log) never keeps the page on "Checking..." - after 90 s it's left behind and the run moves on.
                           review r2: on its own low-priority thread (a pool thread ran at Normal), told to stop when left behind, and never started
                           again while an earlier copy is still stuck */
                        bool stuck; lock (careStuck) stuck = careStuck.Contains(t.Id); bool keep = true;
                        if (stuck) { rows = new List<string[]> { new[] { "3", "Couldn't check", "the last check is still running", "", "u" } }; keep = false; }
                        else
                        {
                            var tool = t; var run = new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(careHung ? 25 : 60) };   /* review r3: after a hang a slow tool is told to finish sooner, so it answers with what it has inside its 30 s */
                            var th = new Thread(() =>
                            {
                                var ct = Cost.Start();   /* 19 Dec (perf): each card's check counted by name in the cpu line */
                                try { box[0] = tool.Do(new[] { "", "", "", "" }, run) ?? new List<string[]>(); }
                                catch (Exception e) { if (e is OutOfMemoryException) throw; box[1] = e; }
                                finally { Cost.Stop("care." + tool.Id, ct); lock (careStuck) careStuck.Remove(tool.Id); }
                                /* 19 Dec (H5-23): left behind but it answered after all - that real answer is the one kept, not "Couldn't check" */
                                if (run.Stop && box[0] != null) try { BeginInvoke((Action)delegate { RememberTool(tool, new[] { "", "", "", "" }, (List<string[]>)box[0]); }); } catch (InvalidOperationException) { }
                            }) { IsBackground = true, Name = "pc care " + t.Id, Priority = ThreadPriority.BelowNormal };
                            lock (careStuck) careStuck.Add(t.Id); th.Start();
                            /* once one tool hung (WMI stuck), the others get 30 s each - ten WMI tools used to wait 90 s in turn, 15 minutes */
                            int waitS = careHung ? 30 : 90;
                            if (!th.Join(TimeSpan.FromSeconds(waitS))) { run.Stop = true; careHung = true; keep = false; Program.Log("pc care " + t.Id + ": no answer in " + waitS + " s"); rows = new List<string[]> { new[] { "3", "Couldn't check", "didn't answer in " + waitS + " s", "", "u" } }; }
                            else if (box[1] != null) { var err = (Exception)box[1]; Program.Log("pc care " + t.Id + ": " + err.Message); rows = new List<string[]> { new[] { "3", "Couldn't check", "Windows didn't answer this check", "", "u" } }; }
                            else rows = (List<string[]>)box[0] ?? new List<string[]>();
                        }
                        if (keep) RememberTool(t, new[] { "", "", "", "" }, rows);   /* a failed re-check is kept too (one that's only late isn't: its answer, when it comes, is) */
                        double bar = CareBarNow(t.Id);
                        lock (careRes) { careRes[t.Id] = rows; if (!double.IsNaN(bar)) careBar[t.Id] = bar; careChanged.Add(CareAreaOf(t.Id)); }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care: " + e.Message); }   /* a thread's escaped error would close the app */
                finally { careNow = ""; careAt = DateTime.Now; careBusy = false; lock (careRes) careChanged.Add("*"); }
            }) { IsBackground = true, Name = "pc care", Priority = ThreadPriority.BelowNormal }.Start();
            if (careCanvas != null) careCanvas.Invalidate();
        }
        // the window's tick: only what changed is drawn again - a card that got its result, the line that counts them
        void CareTick()
        {
            if (tab != "care" || careCanvas == null) return;
            List<string> ch; lock (careRes) { if (careChanged.Count == 0) return; ch = careChanged.ToList(); careChanged.Clear(); }
            RectangleF r; if (ch.Contains("*") || ch.Any(k => !careRects.ContainsKey(k))) { careCanvas.Invalidate(); return; }
            foreach (var k in ch.Concat(new[] { "summary", "list", CareAreaOf(careNow) })) if (careRects.TryGetValue(k, out r)) CareInvalidate(r);
        }
        // a tile's bar, read on the check's thread: Disk = how full the Windows drive is, Memory = how much memory is in use
        static double CareBarNow(string id)
        {
            try
            {
                if (id == "disk") { var d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory)); if (d.IsReady && d.TotalSize > 0) return 1 - d.AvailableFreeSpace / (double)d.TotalSize; }
                if (id == "pressure") { var ms = new Native.MEMORYSTATUSEX(); if (Native.GlobalMemoryStatusEx(ms)) return ms.dwMemoryLoad / 100.0; }
            }
            catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
            return double.NaN;
        }
        void CareOpen(string id)
        {
            List<string[]> rows; lock (careRes) careRes.TryGetValue(id, out rows);
            EnsureToolbox();
            // 19 Dec (H5-14): the answer the row shows, with its own time - this run's, or the kept one the line came from
            var kept = ToolMemory.Latest(id, 7 * 24 * 60);
            if (rows != null) tbLast[id] = new PrevRun { Inputs = "|||", At = kept != null && kept.Rows.Count == rows.Count ? kept.At : careAt != DateTime.MinValue ? careAt : DateTime.Now, Rows = rows, Shown = new[] { "", "", "", "" } };   /* the card's result, not a second run */
            else if (kept != null) tbLast[id] = new PrevRun { Inputs = "|||", At = kept.At, Rows = kept.Rows, Shown = new[] { "", "", "", "" } };
            ShowTool(id, false);
        }
        void CareFixRun(string id)
        {
            if (careFixing != "") return;
            string ask = null; CareFix.TempScan asked = null;   /* the count the question showed - what the clean-up may delete */
            if (id == "temp")
            {
                var ts = careTemp; asked = ts; if (ts == null && (careBusy || careCounting)) return; if (ts == null && careTempKept != null) { CareCount(); return; }   /* still counting: the button says so and does nothing yet (QA 29 Nov CORE-M7) */
                if (ts == null || ts.Files == 0) { SecFix("folder:Temp files"); return; }
                /* Hunt5: exactly the files counted - even when the count stopped early, the clean-up deletes only those (CareFix.CleanTemp) */
                ask = string.Format(L.T("Delete {0} files ({1}) from your temp folder that haven't been touched for a week?"), ts.Files.ToString("N0", CultureInfo.CurrentCulture), CareFix.Size(ts.Bytes)) + "\n\n" + L.T("Files in use or marked read-only are left alone. Apps make these again if they need them.");
            }
            else if (id == "explorer") ask = L.T("Restart Windows Explorer?") + "\n\n" + L.T("The taskbar disappears for a few seconds and open folder windows close. Your apps and files stay open.");
            else if (id == "store") ask = L.T("Reset the Microsoft Store's cache?") + "\n\n" + L.T("A black window shows for a moment, then the Store opens. Your apps and purchases stay.");
            else if (id == "startup") { SecFix("ms-settings:startupapps"); return; }
            else if (id == "uninstall") { SecFix("ms-settings:appsfeatures"); return; }
            else if (id == "scan") { SecFix("windowsdefender://threat"); return; }
            if (ask != null && AskCard.Show(this, ask, "AdeeboMeter", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            careFixing = id; lock (careRes) careChanged.Add("fix:" + id); careCanvas.Invalidate();
            /* not careTemp read later: Check again empties it, and CleanTemp(null) would count afresh and delete more than was asked */
            new Thread(() =>
            {
                string msg; int lv = 0;
                try { msg = id == "temp" ? CareFix.CleanTemp(asked) : id == "dns" ? CareFix.FlushDns() : id == "explorer" ? CareFix.RestartExplorer() : id == "store" ? CareFix.ResetStore() : ""; }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care fix " + id + ": " + e.Message); msg = L.T("That didn't work") + ": " + Draw.Trunc(e.Message, 80); lv = 2; }
                try { if (id == "temp") { careTemp = CareFix.ScanTemp(TimeSpan.Zero); CareTempKeep(careTemp); } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care rescan: " + e.Message); }
                finally { lock (careRes) { careMsg[id] = new KeyValuePair<int, string>(lv, msg); careChanged.Add("*"); } careFixing = ""; }   /* review r3: the buttons always come back */
            }) { IsBackground = true, Name = "pc care fix" }.Start();
        }

        // a tool's answer for the tiles: this page's own run first, else what was kept (7 days)
        ToolMemory.Res CareKept(Dictionary<string, List<string[]>> res, string id)
        {
            /* 1.1.9: the soft run may have answered since this page's own run - the newer answer is shown */
            var later = careBusy ? null : ToolMemory.Latest(id, ToolMemory.View); if (later != null && later.At > careAt) return later;
            List<string[]> rows; if (res.TryGetValue(id, out rows) && rows != null && rows.Count > 0) return new ToolMemory.Res { Id = id, At = careBusy || careAt == DateTime.MinValue ? DateTime.Now : careAt, Rows = rows };   /* review r2: an answer from the run going now is now, not the last run's time */
            return ToolMemory.Latest(id, ToolMemory.View);
        }
        // a tile's state word, its line, and the level its colour follows (-1: no judgement, muted). The colour follows the state,
        // never the words (2 Dec, Bengali: "Checking..." showed in red - the colour of the old answer's problem)
        // 3 Dec (Arabic screenshot: "C: 2.5 GB 380 من متاحة GB"): an Arabic line is drawn as a right-to-left paragraph, still
        // starting at the left like the English one (Far is the left edge when the direction is right to left)
        internal static StringFormat RtlLine(string text, StringFormat basis)
        {
            var f = (StringFormat)basis.Clone();
            bool ar = false; if (L.IsRtl) foreach (char c in text ?? "") if (c >= '؀' && c <= 'ࣿ') { ar = true; break; }   /* any Arabic: "C: ..." starts with a Latin letter */
            if (ar) { f.FormatFlags |= StringFormatFlags.DirectionRightToLeft; f.Alignment = StringAlignment.Far; }
            return f;
        }
        internal static void CareTileSays(SectionSay.Tile t, int runState, out string state, out string line, out int lv)
        {
            lv = -1;
            if (runState == 1) { state = L.T("Checking..."); line = !t.Known ? "" : t.Lv == 1 || t.Lv == 2 || t.Info ? SectionSay.Brief(t.Line) : L.T("Nothing to do"); return; }   /* 22 Dec: the older answer stays while its check runs too */
            if (runState == 2) { state = L.T("Waiting..."); line = !t.Known ? L.T("Not checked yet") : t.Lv == 1 || t.Lv == 2 || t.Info ? SectionSay.Brief(t.Line) : L.T("Nothing to do"); return; }   /* 1.1.9: the older answer stays until the new one is in */   /* never "Couldn't check" before its turn */
            if (!t.Known) { state = L.T("Unknown"); line = t.Failed ? L.T("Couldn't check") : L.T("Not checked yet"); return; }
            if (t.Info) { state = L.T("Checked"); line = SectionSay.Brief(t.Line); return; }
            lv = t.Lv == 2 ? 2 : t.Lv == 1 ? 1 : 0;
            state = lv == 2 ? L.T("Problem") : lv == 1 ? L.T("Look") : L.T("Fine");
            line = lv == 0 ? L.T("Nothing to do") : SectionSay.Brief(t.Line);
        }
        // a tile's bar: 1 or 2 when what it measures is high, 0 the area's own colour, -1 a neutral grey - the bar is memory in use or
        // the drive's space, so it never shows a calm green under a red Problem about something else (QA-007)
        internal static int CareBarLv(double bar, int shown) { return bar >= 0.9 ? 2 : bar >= 0.8 ? 1 : shown == 0 ? 0 : -1; }
        // when the daily look comes next (QA-008), by SoftRun.Due's own rule; hour: Cfg.SoftHour. "" = it's off
        internal static string CareNext(DateTime oldest, DateTime now, int hour)
        {
            if (hour == -2) return "";
            DateTime line = now.Date.AddHours(Math.Max(0, hour)), due = oldest == DateTime.MinValue || oldest > now.AddMinutes(5) ? now : hour < 0 ? oldest.AddHours(SoftRun.FreshHours) : oldest >= line ? line.AddDays(1) : line;
            if (due <= now) return L.T("next check the next time the PC is idle");
            string at = due.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture); if (due.Date != now.Date) at = L.T("tomorrow") + " " + at;
            return string.Format(L.T("next check: {0} or later, while the PC is idle"), at);
        }
        List<SectionSay.Tile> CareTiles(Dictionary<string, List<string[]>> res) { return SectionSay.PcTiles(id => CareKept(res, id)).Where(t => t.Id != "security").ToList(); }   /* 21 Dec: shown in My Security */

        void PaintCare(Graphics g)
        {
            g.TranslateTransform(careCanvas.AutoScrollPosition.X, careCanvas.AutoScrollPosition.Y);
            Begin(careCanvas); careCanvas.Acc.Clear();
            float x = 24 * S, y = 18 * S, w = careCanvas.ClientSize.Width - 48 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var two = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
            {
                y = Kit.Header(g, x, y, w, "cpu", "PC Care", Cfg.SoftHour == -2 ? "Checked when you open this page - nothing runs in the background." : "Got ready quietly once a day. Check again runs it in front of you.", "home") + 6 * S;   /* design 3: the same header on every page */

                // ---- the ring and the verdict (2 Dec mockup): how many areas are fine, worth a look, a problem, not checked - words and
                // a count, never a score; then Check again
                Dictionary<string, List<string[]>> res; lock (careRes) res = new Dictionary<string, List<string[]>>(careRes);
                var tiles = CareTiles(res);
                var cnt = SectionSay.Count(tiles);
                bool busy = careBusy; string now = careNow; var answered = new HashSet<string>(res.Keys.Concat(careSkip), StringComparer.Ordinal);   /* read once: the count, the bar and the tiles agree within one paint */
                string sum = busy ? string.Format(L.T("Checking this PC... {0} of {1}"), CareStep(answered, busy, now), tiles.Count) : SectionSay.RingVerdict(tiles);
                DateTime oldest = busy ? DateTime.MinValue : CareOldest(); if (!busy && oldest > DateTime.MinValue) sum += "  ·  " + L.T("checked") + " " + Checkups.Ago(oldest);   /* 1.1.9: the oldest answer's age, wherever it came from */
                else if (!busy && careAt != DateTime.MinValue) sum += "  ·  " + L.T("checked") + " " + careAt.ToString(Draw.Loc(careAt.Date == DateTime.Today ? "HH:mm" : "d MMM HH:mm"), CultureInfo.CurrentCulture);   /* 19 Dec (T4-12): yesterday's check says its day */
                if (!busy) { string nx = CareNext(oldest, DateTime.Now, Cfg.SoftHour); if (nx != "") sum += "  ·  " + nx; }
                /* 2 Dec (Adeeb: the ring "isn't going with the flow, it's distracting"): no ring - the verdict in words, and one thin bar
                   of eight parts under it, one per area in the order of the cards below (grey = not checked) */
                float say0 = y;
                if (SideLook)
                {
                    var worst = tiles.FirstOrDefault(t => !t.Failed && t.Known && !t.Info && t.Lv == (cnt[2] > 0 ? 2 : 1)); string worstLine = ""; if (worst != null && !busy) { string ws, wl; int wv; CareTileSays(worst, 0, out ws, out wl, out wv); worstLine = L.T(worst.Title) + ": " + wl; }
                    y = PaintSay(g, careCanvas, x, y, w, busy || cnt[3] == tiles.Count ? 3 : cnt[2] > 0 ? 2 : cnt[1] > 0 ? 1 : 0, CarePlain(cnt, tiles.Count, busy), worstLine, worst != null && !busy ? L.T("Show me") : "", delegate { careArea = worst.Id; careCanvas.Invalidate(); });
                    y = PaintCareCards(g, x, y, w);
                }
                float ring = (SideLook ? 32 : 50) * S; var sumR = new RectangleF(x, y, w, ring + 4 * S); careRects["summary"] = new RectangleF(x, say0, w, y - say0 + ring + 4 * S);
                float bw = busy ? 0 : g.MeasureString(L.T("Check again"), Draw.fBody).Width + 40 * S;
                float sx = x, sw = Math.Max(60 * S, w - bw);
                if (!SideLook)
                {
                    float segW = Math.Min(28 * S, (sw - 7 * 3 * S) / Math.Max(1, tiles.Count)), segX = sx;
                    foreach (var t in tiles) { Color sc = CareRunState(t.Id, answered, busy, now) != 0 || !t.Known || t.Failed ? Theme.Line : t.Info ? Theme.Muted : Theme.Lv(t.Lv);   /* "Checked" (information only) is never green; an area not re-checked yet in this run is grey, like the count says */ Theme.Fill(g, new RectangleF(segX, y + 40 * S, segW, 4 * S), 2 * S, sc); segX += segW + 3 * S; }
                }
                string head = busy ? L.T("Checking...") : cnt[3] == tiles.Count ? L.T("Not checked yet") : cnt[4] == tiles.Count ? L.T("Checked") : cnt[2] > 0 ? L.T("Needs attention") : cnt[1] > 0 ? L.T("Mostly fine") : cnt[3] > 0 ? L.T("Fine so far") : L.T("All fine");
                string rest = sum.StartsWith(head, StringComparison.Ordinal) ? sum.Substring(head.Length).TrimStart(' ', '·') : sum;
                float hw = SideLook ? -10 * S : Math.Min(sw, g.MeasureString(head, Draw.fHead).Width + 4 * S);   /* the plate says it */
                if (!SideLook) g.DrawString(head, Draw.fHead, ink, new RectangleF(sx, y + 4 * S, hw, 28 * S), nowrap);
                using (var rf = RtlLine(rest, nowrap)) g.DrawString(rest, Draw.fSmall, sub, new RectangleF(sx + hw + 10 * S, y + 4 * S + Kit.Drop(Draw.fHead, Draw.fSmall), Math.Max(10 * S, sw - hw - 10 * S), Draw.fSmall.GetHeight(g) + 2), rf);   /* the counts beside the verdict, one line */
                AccAt(careCanvas, Tuple.Create(head + ". " + rest, Rectangle.Round(sumR), (Action)null));
                if (!busy)
                {
                    float pw = g.MeasureString(L.T("Check again"), Draw.fBody).Width + 28 * S; var bb = AgainBtn(g, L.T("Check again"), x + w - pw, y + 4 * S);   /* 21 Dec: filled - "it needs to be visible" */
                    Act(careCanvas, bb, delegate { careAt = DateTime.MinValue; CareCheck(); }); AccAt(careCanvas, Tuple.Create(L.T("Check again"), Rectangle.Round(bb), (Action)delegate { careAt = DateTime.MinValue; CareCheck(); }));
                }
                y += ring + 22 * S;

                // ---- the eight areas: icon in its colour, the state word, the area's line, the tools it's made of
                int cols = w > 1100 * S ? 4 : w > 480 * S ? 2 : 1; float gap = 10 * S, cw = (w - (cols - 1) * gap) / cols, ch = 86 * S;   /* polish: one line under the name */
                if (SideLook) y = PaintCareSplit(g, x, y, w, tiles, answered, busy, now);
                else for (int i = 0; i < tiles.Count; i++)
                {
                    var t = tiles[i]; var r = new RectangleF(x + (i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch); string id = t.Id;
                    careRects[id] = r;
                    Act(careCanvas, r, delegate { careArea = careArea == id ? "" : id; careCanvas.Invalidate(); });
                    int rs = CareRunState(id, answered, busy, now); string state, line; int shown;
                    CareTileSays(t, rs, out state, out line, out shown);
                    AccAt(careCanvas, Tuple.Create(L.T(t.Title) + ", " + state + (line != "" ? ": " + line : ""), Rectangle.Round(r), (Action)delegate { careArea = careArea == id ? "" : id; careCanvas.Invalidate(); }));
                    if (Kit.Off(g, r)) continue;
                    Color tc = Theme.Palette == "standard" ? Theme.Blue : Hex(t.Color); bool hot = i == careHot, open = careArea == id;
                    Theme.Fill(g, r, 14 * S, Theme.Card);
                    if (hot || open) Theme.Fill(g, r, 14 * S, Color.FromArgb(Theme.Dark ? 22 : 14, tc));
                    if (hot || open || Theme.HighContrast) Theme.Stroke(g, r, 14 * S, hot || open ? tc : Theme.Line, 1);
                    float ic = 30 * S; var ir = new RectangleF(r.X + 12 * S, r.Y + 12 * S, ic, ic);
                    Glyphs.Tile(g, t.Icon, ir, tc, 8 * S);
                    var sw2 = g.MeasureString(state, Draw.fSmall).Width;
                    using (var stb = new SolidBrush(shown < 0 ? Theme.Muted : Theme.LvText(shown))) g.DrawString(state, Draw.fSmall, stb, r.Right - 12 * S - sw2, r.Y + 16 * S);
                    float tx = ir.Right + 10 * S;
                    g.DrawString(L.T(t.Title), Draw.fBodyB, ink, new RectangleF(tx, r.Y + 14 * S, r.Right - tx - sw2 - 18 * S, 22 * S), nowrap);
                    // polish 2 Dec ("too much writing"): the state word carries the colour; the line is one quiet line in ink
                    using (var lb = new SolidBrush(rs != 0 || !t.Known ? Theme.Muted : Theme.Sub))
                        using (var lf = RtlLine(line, nowrap)) g.DrawString(line, Draw.fSmall, lb, new RectangleF(r.X + 12 * S, r.Y + 52 * S, r.Width - 24 * S, Draw.fSmall.GetHeight(g) + 2), lf);
                    // a bar only where it measures something: how full the Windows drive is (Storage), memory in use (Speed)
                    double bar = double.NaN; string barTool = id == "storage" ? "disk" : id == "speed" ? "pressure" : "";
                    if (barTool != "") lock (careRes) { double bv; if (careBar.TryGetValue(barTool, out bv)) bar = bv; }
                    if (!double.IsNaN(bar))
                    {
                        var track = new RectangleF(r.X + 12 * S, r.Bottom - 12 * S, r.Width - 24 * S, 3 * S); int blv = CareBarLv(bar, shown);
                        Theme.Fill(g, track, 2 * S, Theme.Dark ? Theme.Line : Theme.Line2);
                        Theme.Fill(g, new RectangleF(track.X, track.Y, Math.Max(track.Height, track.Width * (float)Math.Max(0, Math.Min(1, bar))), track.Height), 2 * S, blv > 0 ? Theme.LvText(blv) : blv < 0 ? Theme.Muted : tc);
                    }
                }
                if (!SideLook) y += ((tiles.Count + cols - 1) / cols) * (ch + gap) + 6 * S;

                // ---- the opened area: each of its tools with its last answer and age; a click opens the tool with that answer
                var oa = tiles.FirstOrDefault(t => t.Id == careArea); careRects.Remove("list"); float listTop = y;
                if (oa != null)
                {
                    g.DrawString(L.T(oa.Title) + " - " + L.T("each check, with what it last found"), Draw.fBodyB, ink, x, y + 6 * S); y += 34 * S;
                    var tools = Tools2();
                    foreach (var tid in oa.Tools)
                    {
                        var td = tools.FirstOrDefault(z => z.Id == tid); if (td == null) continue;
                        var kept = CareKept(res, tid); int lv = kept == null ? 3 : ToolMemory.Level(kept);
                        string ln = kept == null ? L.T("not run yet - click to run it") : (lv == 0 || lv == 3 ? (ToolMemory.Line(kept) != "" ? ToolMemory.Line(kept) : L.T("Nothing to do")) : ToolMemory.Line(kept)) + "  ·  " + Checkups.Ago(kept.At);
                        var rr = new RectangleF(x, y, w, 30 * S); string go = tid;
                        if (!Kit.Off(g, rr))
                        {
                            Draw.LvDot(g, kept == null ? 3 : lv, x + 4 * S, y + 9 * S, 10 * S, 10 * S);
                            float nw = Math.Min(w * 0.42f, 300 * S);
                            g.DrawString(L.T(td.Title), Draw.fBody, ink, new RectangleF(x + 22 * S, y + 5 * S, nw, 22 * S), nowrap);
                            using (var lb = new SolidBrush(kept == null ? Theme.Muted : lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Sub)) g.DrawString(ln, Draw.fSmall, lb, new RectangleF(x + 30 * S + nw, y + 7 * S, w - nw - 40 * S, 20 * S), nowrap);
                            using (var lp = new Pen(Theme.Line2)) g.DrawLine(lp, x, rr.Bottom, x + w, rr.Bottom);
                        }
                        Action open = kept == null ? (Action)delegate { FixGo("run:" + go); } : delegate { CareOpen(go); };   /* review: "click to run it" runs it */
                        Act(careCanvas, rr, open); AccAt(careCanvas, Tuple.Create(L.T(td.Title) + ": " + ln, Rectangle.Round(rr), open));
                        y += 30 * S;
                    }
                    y += 10 * S; careRects["list"] = new RectangleF(x, listTop, w, y - listTop);   /* redrawn with the tiles while a check runs */
                }
                y += 16 * S;

                // ---- security: one line to My PC › Security (2 Dec, Adeeb: "it should be in security, and merge both" - the ring,
                // locks, Windows fixes and apps moved there and are filled by the security checkup; PC Care no longer runs them)
                if (!SideLook)   /* My Security is in the side bar */
                {
                    string sl = L.T("Security - Windows' locks, Windows fixes and apps with attacked flaws") + " ›"; var ss = g.MeasureString(sl, Draw.fBody); var sr = new RectangleF(x, y, Math.Min(w, ss.Width), ss.Height);
                    using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(sl, Draw.fBody, lb, sr, nowrap);
                    Act(careCanvas, sr, delegate { OpenNav("sec"); }); AccAt(careCanvas, Tuple.Create(sl, Rectangle.Round(sr), (Action)delegate { OpenNav("sec"); }));
                    y += ss.Height + 22 * S;
                }

                // ---- every PC tool, by kind (1.1.9, Adeeb: "hardware ... in my pc section as a section of tools")
                y = PaintToolGroups(g, careCanvas, x, y, w, PcToolGroups);

                // ---- quick fixes
                g.DrawString(L.T("Quick fixes"), Draw.fHead, ink, x, y); y += 30 * S;
                g.DrawString(L.T("Safe, no admin rights, and the ones that change something ask first."), Draw.fSmall, muted, x, y); y += 26 * S;
                var ts = careTemp; bool tKept = ts == null && careTempKept != null && !careCounting; if (tKept) ts = careTempKept;
                string tempLine = ts == null ? L.T("Counting...") : ts.Refused ? L.T("Your temp folder setting looks wrong - nothing to clean.") : ts.Files == 0 ? L.T("Nothing older than a week - nothing to clean.") : string.Format(L.T(ts.Partial ? "At least {0} files · {1} untouched for a week in your temp folder - the count stopped early." : "{0} files · {1} untouched for a week in your temp folder."), ts.Files.ToString("N0", CultureInfo.CurrentCulture), CareFix.Size(ts.Bytes));   /* Partial: QA 29 Nov CORE-L5 */
                if (tKept) tempLine += "  ·  " + KeptText(careTempKeptAt, false, DateTime.Now);
                string su = ""; List<string[]> tidy; if (res.TryGetValue("tidy", out tidy)) { var o = tidy.FirstOrDefault(z => z.Length > 2 && z[1] == "Programs that start with Windows"); if (o != null) su = o[2]; }
                var fixes = new[] {
                    new[] { "temp", "Clean old temp files", tempLine, ts != null && ts.Files == 0 ? "Open the folder" : "Clean up" },
                    new[] { "dns", "Flush the DNS cache", L.T("For a site that won't load after a network or DNS change - Windows looks names up fresh."), "Flush" },
                    new[] { "explorer", "Restart Windows Explorer", L.T("For a frozen taskbar, Start menu or folder window. Your apps and files stay open."), "Restart" },
                    new[] { "store", "Reset the Microsoft Store", L.T("For Store apps that won't download or update. The Store opens when it's done."), "Reset" },
                    new[] { "startup", "Choose what starts with Windows", (su != "" ? su + " · " : "") + L.T("Windows' own switches - turn off what you don't need at once."), "Open" },
                    new[] { "uninstall", "Uninstall a program", L.T("Settings › Apps › Installed apps - sort by install date to find what came along with something else."), "Open" },
                    new[] { "scan", "Scan for malware", L.T("Windows Security's own scan - it finds what AdeeboMeter can't. Full scan for a thorough look."), "Open" } };
                y = CareRows(g, x, y, Math.Min(w, 980 * S), fixes, false, ink, sub, nowrap, two) + 18 * S;   /* a readable width: the button stays near its words */

                // ---- needs admin
                g.DrawString(L.T("Needs admin - AdeeboMeter doesn't run these"), Draw.fHead, ink, x, y); y += 30 * S;
                string how = L.T("Copy the command, right-click the Start button, choose Terminal (Admin), paste it and press Enter.");
                float hh = Draw.Measure(how, Draw.fSmall, (int)w).Height; g.DrawString(how, Draw.fSmall, muted, new RectangleF(x, y, w, hh + 2)); y += hh + 10 * S;
                var admin = new[] {
                    new[] { "sfc /scannow", "Repair Windows system files", L.T("Finds damaged Windows files and puts good copies back. Takes 10-20 minutes."), "Copy" },
                    new[] { "DISM /Online /Cleanup-Image /RestoreHealth", "Repair the Windows image", L.T("When sfc says it couldn't fix everything: run this, then sfc again. Needs the internet."), "Copy" },
                    new[] { "ms-settings:network-status", "Reset the network", L.T("Settings › Network & internet › Advanced network settings › Network reset. Reinstalls the network adapters; restart after."), "Open" } };
                y = CareRows(g, x, y, Math.Min(w, 980 * S), admin, true, ink, sub, nowrap, two);
                Need(careCanvas, y + 10 * S);
            }
        }
        // 25 Dec (Adeeb: "too much clutter"): six cards out of seven said "Nothing to do". What needs a look comes first, a row each; what is
        // fine is one card of names. A click opens the area's own checks, as before
        string careSplit = "";
        float PaintCareSplit(Graphics g, float x, float y, float w, List<SectionSay.Tile> tiles, HashSet<string> answered, bool busy, string now)
        {
            var rows = new List<int>(); var rest = new List<int>(); var says = new string[tiles.Count][]; var lvs = new int[tiles.Count];
            for (int i = 0; i < tiles.Count; i++)
            {
                int rs = CareRunState(tiles[i].Id, answered, busy, now), sh; string st, ln; CareTileSays(tiles[i], rs, out st, out ln, out sh); says[i] = new[] { st, ln }; lvs[i] = rs != 0 ? -1 : sh;
                (rs == 0 && (sh == 1 || sh == 2) ? rows : rest).Add(i);
            }
            string key = string.Join(",", rows) + "|" + w; if (key != careSplit) { bool first = careSplit == ""; careSplit = key; if (!first) try { BeginInvoke((Action)delegate { if (!careCanvas.IsDisposed) careCanvas.Invalidate(); }); } catch (InvalidOperationException) { } }   /* an area moved: a repaint of one tile's box isn't enough */
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var one = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                Action<int, RectangleF> wire = (i, r) =>
                {
                    string id = tiles[i].Id; careRects[id] = r; Action open = delegate { careArea = careArea == id ? "" : id; careCanvas.Invalidate(); };
                    Act(careCanvas, r, open); AccAt(careCanvas, Tuple.Create(L.T(tiles[i].Title) + ", " + says[i][0] + (says[i][1] != "" ? ": " + says[i][1] : ""), Rectangle.Round(r), open));
                };
                foreach (int i in rows)
                {
                    var r = new RectangleF(x, y, w, 64 * S); wire(i, r); y = r.Bottom + 10 * S; if (Kit.Off(g, r)) continue;
                    Theme.Fill(g, r, 16 * S, Theme.Card); if (i == careHot || careArea == tiles[i].Id) Theme.Fill(g, r, 16 * S, Theme.Soft);
                    Glyphs.Tile(g, tiles[i].Icon, new RectangleF(r.X + 14 * S, r.Y + 15 * S, 34 * S, 34 * S), Theme.LvText(lvs[i]), 9 * S);
                    float ew = CareChev(g, r, careArea == tiles[i].Id), stw = g.MeasureString(says[i][0], Draw.fBodyB).Width, tx = r.X + 60 * S, tw = Math.Max(20 * S, r.Right - ew - stw - 24 * S - tx);
                    using (var sb = new SolidBrush(Theme.LvText(lvs[i]))) g.DrawString(says[i][0], Draw.fBodyB, sb, r.Right - ew - stw - 10 * S, r.Y + (r.Height - Draw.fBodyB.GetHeight(g)) / 2);
                    g.DrawString(L.T(tiles[i].Title), Draw.fBodyB, ink, new RectangleF(tx, r.Y + 12 * S, tw, 22 * S), one);
                    using (var lf = RtlLine(says[i][1], one)) g.DrawString(says[i][1], Draw.fSmall, sub, new RectangleF(tx, r.Y + 33 * S, tw, Draw.fSmall.GetHeight(g) + 2), lf);
                }
                if (rest.Count > 0)
                {
                    int cols = w > 1000 * S ? 3 : w > 480 * S ? 2 : 1, n = (rest.Count + cols - 1) / cols; float rh = 42 * S, pad = 8 * S, cw = (w - 2 * pad) / cols;
                    var card = new RectangleF(x, y, w, n * rh + 2 * pad); Theme.Fill(g, card, 16 * S, Theme.Card); if (Theme.HighContrast) Theme.Stroke(g, card, 16 * S, Theme.Line, 1);
                    for (int k = 0; k < rest.Count; k++)
                    {
                        int i = rest[k]; var r = new RectangleF(x + pad + (k % cols) * cw, y + pad + (k / cols) * rh, cw, rh); wire(i, r); if (Kit.Off(g, r)) continue;
                        if (i == careHot || careArea == tiles[i].Id) Theme.Fill(g, RectangleF.Inflate(r, -2 * S, -2 * S), 10 * S, Theme.Soft);
                        Glyphs.Draw(g, tiles[i].Icon, new RectangleF(r.X + 12 * S, r.Y + 11 * S, 20 * S, 20 * S), Theme.Muted);
                        bool ok = lvs[i] == 0; float right = r.Right - 14 * S;
                        if (ok) Kit.Icon(g, "check", new RectangleF(right - 16 * S, r.Y + 13 * S, 16 * S, 16 * S), Theme.LvText(0));
                        else { float sw = g.MeasureString(says[i][0], Draw.fSmall).Width; using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(says[i][0], Draw.fSmall, mb, right - sw, r.Y + (rh - Draw.fSmall.GetHeight(g)) / 2); right -= sw - 16 * S; }
                        g.DrawString(L.T(tiles[i].Title), Draw.fBody, ink, new RectangleF(r.X + 42 * S, r.Y + (rh - Draw.fBody.GetHeight(g)) / 2, Math.Max(20 * S, right - 24 * S - r.X - 42 * S), Draw.fBody.GetHeight(g) + 2), one);
                    }
                    y = card.Bottom + 10 * S;
                }
            }
            return y;
        }
        // the small arrow of a row that opens under itself: down when closed, up when open. Returns the room it takes
        float CareChev(Graphics g, RectangleF r, bool open)
        {
            float cx = r.Right - 22 * S, cy = r.Y + r.Height / 2, d = open ? -1 : 1;
            using (var p = new Pen(Theme.Muted, 1.8f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round }) g.DrawLines(p, new[] { new PointF(cx - 5 * S, cy - 2.5f * S * d), new PointF(cx, cy + 2.5f * S * d), new PointF(cx + 5 * S, cy - 2.5f * S * d) });
            return 38 * S;
        }
        // a list of fixes: title, what it does, its answer once done, and its button on the right
        float CareRows(Graphics g, float x, float y, float w, string[][] items, bool admin, Brush ink, Brush sub, StringFormat nowrap, StringFormat two)
        {
            foreach (var it in items)
            {
                string id = it[0], btn = L.T(it[3]); bool counting = !admin && id == "temp" && careTemp == null && (careBusy && careTempKept == null || careCounting), busy = !admin && careFixing == id || counting;
                var m = new KeyValuePair<int, string>(3, ""); bool has = false; if (!admin) lock (careRes) has = careMsg.TryGetValue(id, out m);
                bool copied = admin && careCopied == id && (DateTime.Now - careCopiedAt).TotalSeconds < 4;
                if (counting) btn = L.T("Counting..."); else if (busy) btn = L.T("Working..."); else if (copied) btn = L.T("Copied");
                var bs = g.MeasureString(btn, Draw.fPill); float brX = x + w - bs.Width - 36 * S;
                bool folderLink = !admin && id == "temp" && careTemp != null && careTemp.Files > 0; float tw = Math.Max(60 * S, Math.Min(w - 180 * S, brX - x - 32 * S));   /* Hunt5: a long (translated) button never sits on the words */
                if (folderLink) tw = Math.Min(tw, brX - g.MeasureString(L.T("Open the folder"), Draw.fSmall).Width - 16 * S - x - 32 * S);   /* narrowed BEFORE the text is measured, so the row grows instead of clipping (QA 29 Nov CORE-L9) */
                float dh = Draw.Measure(it[2], Draw.fSmall, (int)tw).Height, mh = has ? Draw.Measure(m.Value, Draw.fSmall, (int)tw).Height + 4 * S : 0;
                float rh = Math.Max(64 * S, 40 * S + dh + mh + (admin && !id.StartsWith("ms-settings:", StringComparison.Ordinal) ? 20 * S : 0));   /* a command gets its own line */
                var r = new RectangleF(x, y, w, rh); careRects["fix:" + id] = r;
                var br = new RectangleF(brX, r.Y + (rh - 32 * S) / 2, bs.Width + 20 * S, 32 * S);
                Action go = admin ? (id.StartsWith("ms-settings:", StringComparison.Ordinal) ? (Action)delegate { SecFix(id); } : delegate { try { Clipboard.SetText(id); careCopied = id; careCopiedAt = DateTime.Now; careCanvas.Invalidate(); var t = new System.Windows.Forms.Timer { Interval = 4100 }; t.Tick += delegate { t.Stop(); t.Dispose(); if (!careCanvas.IsDisposed) careCanvas.Invalidate(); }; t.Start(); } catch (Exception ce) { CopyFailed(ce); } })
                    : (Action)delegate { CareFixRun(id); };
                if (!busy) { Act(careCanvas, br, go); AccAt(careCanvas, Tuple.Create(btn + " - " + L.T(it[1]), Rectangle.Round(br), go)); }
                if (folderLink)
                {   /* the folder too, for a look first */
                    var fs = g.MeasureString(L.T("Open the folder"), Draw.fSmall); var fr = new RectangleF(br.X - fs.Width - 16 * S, br.Y + (32 * S - fs.Height) / 2, fs.Width, fs.Height);
                    Action open = delegate { SecFix("folder:Temp files"); }; Act(careCanvas, fr, open); AccAt(careCanvas, Tuple.Create(L.T("Open the folder"), Rectangle.Round(fr), open));
                    if (!Kit.Off(g, r)) using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) g.DrawString(L.T("Open the folder"), Draw.fSmall, lb, fr.X, fr.Y);
                }
                if (!Kit.Off(g, r))
                {
                    Theme.Fill(g, r, 10 * S, Theme.Soft);
                    g.DrawString(L.T(it[1]), Draw.fBodyB, ink, new RectangleF(r.X + 16 * S, r.Y + 12 * S, tw, 22 * S), nowrap);
                    float ty = r.Y + 36 * S;
                    if (admin && !id.StartsWith("ms-settings:", StringComparison.Ordinal))
                    {   /* the command itself, in the terminal font, so it reads as something to type */
                        using (var mf = new SolidBrush(Theme.Ink)) g.DrawString(id, Draw.fMono, mf, new RectangleF(r.X + 16 * S, ty, tw, 18 * S), nowrap); ty += 20 * S;
                    }
                    g.DrawString(it[2], Draw.fSmall, sub, new RectangleF(r.X + 16 * S, ty, tw, dh + 2), two); ty += dh + 4 * S;
                    if (has) using (var mb = new SolidBrush(m.Key == 2 ? Theme.LvText(2) : Theme.LvText(0))) g.DrawString(m.Value, Draw.fSmall, mb, new RectangleF(r.X + 16 * S, ty, tw, mh), two);
                    bool primary = !admin && !busy;
                    Theme.Fill(g, br, 9 * S, primary ? Theme.Blue : Theme.Card); if (!primary) Theme.Stroke(g, br, 9 * S, Theme.Line, 1);
                    using (var wb = new SolidBrush(primary ? Theme.OnBlue : Theme.Ink)) g.DrawString(btn, Draw.fPill, wb, br.X + 10 * S, br.Y + (32 * S - bs.Height) / 2);
                }
                y += rh + 8 * S;
            }
            return y;
        }
    }
}
