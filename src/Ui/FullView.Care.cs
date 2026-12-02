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
        static readonly string[][] CareCards = {
            new[] { "tidy", "Quick tidy", "cabinet", "#BA7517" }, new[] { "winupdate", "Windows Update", "win", "#378ADD" }, new[] { "drivers", "Drivers and devices", "board", "#7F77DD" },
            new[] { "crash", "Crashes and hangs", "shield", "#E24B4A" }, new[] { "disk", "Disk", "database", "#378ADD" }, new[] { "pressure", "Memory, disk, heat", "pc", "#1D9E75" },
            new[] { "battery", "Battery", "bolt", "#BA7517" }, new[] { "unwanted", "Adware and unwanted programs", "firewall", "#D4537E" } };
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
        static volatile bool careBusy; static DateTime careAt; static string careNow = ""; static CareFix.TempScan careTemp;
        static readonly Dictionary<string, KeyValuePair<int, string>> careMsg = new Dictionary<string, KeyValuePair<int, string>>(StringComparer.Ordinal);   /* a fix's answer: level, text */
        static volatile string careFixing = "";
        static readonly Dictionary<string, double> careBar = new Dictionary<string, double>(StringComparer.Ordinal);   /* a tile's bar, 0..1: Disk = the Windows drive's space used, Memory = memory in use (Hunt5: a number people read at a glance) */
        Panel carePage; DB careCanvas; readonly Dictionary<string, RectangleF> careRects = new Dictionary<string, RectangleF>(StringComparer.Ordinal); string careCopied = ""; DateTime careCopiedAt;

        Panel BuildCarePage()
        {
            carePage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Visible = false };
            careCanvas = new DB { Name = "careCanvas", Dock = DockStyle.Fill, BackColor = Theme.Card, AutoScroll = true };
            careCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintCare(e.Graphics); }; Wire(careCanvas);
            careCanvas.MouseMove += delegate(object s, MouseEventArgs e) { CareHover(e.Location); }; careCanvas.MouseLeave += delegate { CareHover(new Point(-100000, -100000)); };
            carePage.Controls.Add(careCanvas);
            return carePage;
        }
        void CareShown() { if (!careBusy && (careAt == DateTime.MinValue || (DateTime.Now - careAt).TotalMinutes >= 10)) CareCheck(); }
        // every card's tool, one after another, at a low priority - the window keeps answering
        void CareCheck()
        {
            if (careBusy) return; careBusy = true; careNow = "";
            var tools = Tools2(); var jobs = CareCards.Select(c => tools.FirstOrDefault(t => t.Id == c[0])).Where(t => t != null).ToList();
            lock (careRes) { careRes.Clear(); careMsg.Clear(); careBar.Clear(); careChanged.Clear(); careChanged.Add("*"); }   /* hunters17: Check again starts clean - no answer from an earlier fix stays on a card */
            new Thread(() =>
            {
                try
                {
                    var ts = CareFix.ScanTemp(); careTemp = ts; lock (careRes) careChanged.Add("fix:temp");
                    foreach (var t in jobs)
                    {
                        careNow = t.Id; lock (careRes) careChanged.Add(t.Id);
                        List<string[]> rows;
                        try { rows = t.Do(new[] { "", "", "", "" }, new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(60) }) ?? new List<string[]>(); }
                        catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care " + t.Id + ": " + e.Message); rows = new List<string[]> { new[] { "3", "Couldn't check", Draw.Trunc(e.Message, 90), "", "u" } }; }
                        RememberTool(t, new[] { "", "", "", "" }, rows);
                        double bar = CareBarNow(t.Id);
                        lock (careRes) { careRes[t.Id] = rows; if (!double.IsNaN(bar)) careBar[t.Id] = bar; careChanged.Add(t.Id); }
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
            foreach (var k in ch.Concat(new[] { "summary", careNow })) if (careRects.TryGetValue(k, out r)) CareInvalidate(r);
        }
        // 0 fine · 1 worth a look · 2 a problem · 3 only information (table lines and notes don't count)
        static int CareLevel(List<string[]> rows)
        {
            int lv = 3; foreach (var o in rows) { if (o.Length < 2) continue; if (o[0] == "2") return 2; if (o[0] == "1") lv = 1; else if (o[0] == "0" && lv == 3) lv = 0; }
            return lv;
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
        internal static string CareLine(List<string[]> rows, int lv)
        {
            string want = lv.ToString(CultureInfo.InvariantCulture);
            // a note ("How", "How it's counted", kind "i") is never the tile's line when nothing else is there to say
            var hits = rows.Where(o => o.Length > 2 && o[0] == want && o[1] != "How this works" && !(lv == 3 && o.Length > 4 && o[4] == "i")).ToList();
            if (lv == 0) return L.T("Nothing to do");
            if (hits.Count == 0) return "";
            // Hunt5 (PC Care tiles, 1 Dec screenshot): the tool's own words were cut mid-sentence or were jargon on a tile
            if (hits[0][1] == "Verdict" && hits[0][2] == L.T("not enough History yet to compare - AdeeboMeter needs about two days before and one day after an install")) return L.T("Needs 2 days of history");
            if (hits[0][1] == "Memory read back from disk") return L.T("Memory full - Windows is using the disk") + (hits.Count > 1 ? "  " + string.Format(L.T("(+{0} more)"), hits.Count - 1) : "");
            string s = hits[0][1].TrimEnd(':', ' ') + (hits[0][2] != "" ? ": " + hits[0][2] : "");   /* "Space on C:" already ends in one */
            return hits.Count > 1 ? s + "  " + string.Format(L.T("(+{0} more)"), hits.Count - 1) : s;
        }
        void CareOpen(string id)
        {
            List<string[]> rows; lock (careRes) careRes.TryGetValue(id, out rows);
            EnsureToolbox();
            if (rows != null) tbLast[id] = new PrevRun { Inputs = "|||", At = careAt, Rows = rows, Shown = new[] { "", "", "", "" } };   /* the card's result, not a second run */
            ShowTool(id, false);
        }
        void CareFixRun(string id)
        {
            if (careFixing != "") return;
            string ask = null;
            if (id == "temp")
            {
                var ts = careTemp; if (ts == null && careBusy) return;   /* still counting: the button says so and does nothing yet (QA 29 Nov CORE-M7) */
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
            new Thread(() =>
            {
                string msg; int lv = 0;
                try { msg = id == "temp" ? CareFix.CleanTemp(careTemp) : id == "dns" ? CareFix.FlushDns() : id == "explorer" ? CareFix.RestartExplorer() : id == "store" ? CareFix.ResetStore() : ""; }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("pc care fix " + id + ": " + e.Message); msg = L.T("That didn't work") + ": " + Draw.Trunc(e.Message, 80); lv = 2; }
                if (id == "temp") careTemp = CareFix.ScanTemp();
                lock (careRes) { careMsg[id] = new KeyValuePair<int, string>(lv, msg); careChanged.Add("*"); }
                careFixing = "";
            }) { IsBackground = true, Name = "pc care fix" }.Start();
        }

        void PaintCare(Graphics g)
        {
            g.TranslateTransform(careCanvas.AutoScrollPosition.X, careCanvas.AutoScrollPosition.Y);
            Begin(careCanvas); careCanvas.Acc.Clear();
            float x = 24 * S, y = 18 * S, w = careCanvas.ClientSize.Width - 48 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            using (var two = new StringFormat { Trimming = StringTrimming.EllipsisWord, FormatFlags = StringFormatFlags.LineLimit })
            {
                g.DrawString(L.T("PC Care"), Draw.fTitle, ink, x, y); y += 38 * S;
                string intro = L.T("Is this PC OK, and what can you do about it? The checks run when you open this page - nothing runs in the background.");
                float ih = Draw.Measure(intro, Draw.fBody, (int)w).Height; g.DrawString(intro, Draw.fBody, sub, new RectangleF(x, y, w, ih + 4)); y += ih + 14 * S;

                // ---- the summary line and Check again
                Dictionary<string, List<string[]>> res; lock (careRes) res = new Dictionary<string, List<string[]>>(careRes);
                int probs = res.Values.Count(r => CareLevel(r) == 2), looks = res.Values.Count(r => CareLevel(r) == 1);
                int failed = res.Values.Count(r => r.Count == 0 || CareLevel(r) == 3 && r.Any(o => o.Length > 1 && o[1] == "Couldn't check"));   /* a check that failed is never "fine" (QA 29 Nov CORE-M3) */
                if (!careBusy && res.Count > 0) failed += Math.Max(0, CareCards.Length - res.Count);   /* hunters17: a card whose tool is missing, or a check that gave nothing, isn't "fine" either */
                string sum = careBusy ? string.Format(L.T("Checking this PC... {0} of {1}"), Math.Min(res.Count + 1, CareCards.Length), CareCards.Length)
                    : res.Count == 0 ? L.T("Not checked yet")
                    : probs + looks + failed == 0 ? L.T("Everything looks fine")
                    : string.Join(" · ", new[] { probs > 0 ? string.Format(L.T(probs == 1 ? "{0} problem" : "{0} problems"), probs) : "", looks > 0 ? string.Format(L.T("{0} worth a look"), looks) : "", failed > 0 ? string.Format(L.T("{0} couldn't be checked"), failed) : "" }.Where(z => z != ""));
                if (!careBusy && careAt != DateTime.MinValue) sum += "  ·  " + L.T("checked") + " " + careAt.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture);
                int slv = careBusy || res.Count == 0 ? 3 : probs > 0 ? 2 : looks > 0 ? 1 : failed > 0 ? 3 : 0;
                var sumR = new RectangleF(x, y, w, 34 * S); careRects["summary"] = sumR;
                Draw.LvDot(g, slv, x, y + 10 * S, 12 * S, 12 * S);   /* the dot carries the colour; the line stays readable ink - a count, not an alarm */
                g.DrawString(sum, Draw.fBodyB, slv == 3 ? sub : ink, new RectangleF(x + 22 * S, y + 6 * S, Math.Max(40 * S, w - 22 * S - (careBusy ? 0 : g.MeasureString(L.T("Check again"), Draw.fBody).Width + 40 * S)), 24 * S), nowrap);   /* Hunt5: up to the button, whatever its language */
                if (!careBusy)
                {
                    float pw = g.MeasureString(L.T("Check again"), Draw.fBody).Width + 28 * S; var b = MkPill(g, L.T("Check again"), x + w - pw, y, false);
                    Act(careCanvas, b, delegate { careAt = DateTime.MinValue; CareCheck(); }); careCanvas.Acc.Add(Tuple.Create(L.T("Check again"), Rectangle.Round(b), (Action)delegate { careAt = DateTime.MinValue; CareCheck(); }));
                }
                y += 48 * S;

                // ---- the cards
                // Look deeper's tile (FullView.Deeper.cs): white at rest, a hairline edge, the tool's icon in its own colour; under the
                // mouse a faint tint and the edge in that colour. Taller here: the finding gets two lines under the name.
                int cols = w > 1100 * S ? 4 : w > 760 * S ? 3 : w > 480 * S ? 2 : 1; float gap = 10 * S, cw = (w - (cols - 1) * gap) / cols, ch = 92 * S;
                for (int i = 0; i < CareCards.Length; i++)
                {
                    var c = CareCards[i]; var r = new RectangleF(x + (i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch); string id = c[0];
                    careRects[id] = r;
                    Act(careCanvas, r, delegate { CareOpen(id); }); Hint(careCanvas, r, "tb." + id);
                    List<string[]> rows; res.TryGetValue(id, out rows);
                    int lv = rows != null ? CareLevel(rows) : 3; string line = rows != null ? CareLine(rows, lv) : careNow == id ? L.T("Checking...") : careBusy ? L.T("Waiting...") : "";
                    careCanvas.Acc.Add(Tuple.Create(L.T(c[1]) + (line != "" ? ": " + line : ""), Rectangle.Round(r), (Action)delegate { CareOpen(id); }));
                    if (Kit.Off(g, r)) continue;
                    Color tc = Hex(c[3]); bool hot = i == careHot;
                    Theme.Fill(g, r, 14 * S, Theme.Card);
                    if (hot) Theme.Fill(g, r, 14 * S, Color.FromArgb(Theme.Dark ? 22 : 14, tc));
                    Theme.Stroke(g, r, 14 * S, hot ? tc : (Theme.Dark ? Theme.Line : Theme.Line2), 1);
                    float ic = 34 * S; var ir = new RectangleF(r.X + 12 * S, r.Y + 14 * S, ic, ic);
                    Glyphs.Tile(g, c[2], ir, tc, 9 * S);
                    float tx = ir.Right + 10 * S, tw = r.Right - tx - 30 * S;
                    g.DrawString(L.T(c[1]), Draw.fBodyB, ink, new RectangleF(tx, r.Y + 14 * S, tw, 22 * S), nowrap);
                    if (rows != null && lv < 3) Draw.LvDot(g, lv, r.Right - 24 * S, r.Y + 19 * S, 11 * S, 11 * S);
                    double bar = 0; bool hasBar = false; if (rows != null) lock (careRes) hasBar = careBar.TryGetValue(id, out bar);
                    using (var lb = new SolidBrush(rows == null ? Theme.Muted : lv == 3 || lv == 0 ? Theme.Sub : Theme.LvText(lv)))
                        g.DrawString(line, Draw.fSmall, lb, new RectangleF(tx, r.Y + 38 * S, r.Right - tx - 12 * S, (hasBar ? 1 : 2) * Draw.fSmall.GetHeight(g) + 1), hasBar ? nowrap : two);
                    if (hasBar)
                    {   /* Hunt5: Disk space and Memory as a bar under the line - how full, and the percent at its end */
                        string pc = (Math.Max(0, Math.Min(1, bar)) * 100).ToString("0", CultureInfo.CurrentCulture) + "%"; float pcw = g.MeasureString(pc, Draw.fSmall).Width;
                        var track = new RectangleF(tx, r.Bottom - 20 * S, Math.Max(10 * S, r.Right - tx - 18 * S - pcw), 6 * S);
                        int blv = bar >= 0.9 ? 2 : bar >= 0.8 ? 1 : 0;
                        Theme.Fill(g, track, 3 * S, Theme.Dark ? Theme.Line : Theme.Line2);
                        var fillR = new RectangleF(track.X, track.Y, Math.Max(track.Height, track.Width * (float)Math.Max(0, Math.Min(1, bar))), track.Height);
                        Theme.Fill(g, fillR, 3 * S, blv > 0 ? Theme.LvText(blv) : tc);
                        g.DrawString(pc, Draw.fSmall, sub, track.Right + 6 * S, track.Y + track.Height / 2 - Draw.fSmall.GetHeight(g) / 2);
                    }
                }
                y += ((CareCards.Length + cols - 1) / cols) * (ch + gap) + 22 * S;

                // ---- security: one line to My PC › Security (2 Dec, Adeeb: "it should be in security, and merge both" - the ring,
                // locks, Windows fixes and apps moved there and are filled by the security checkup; PC Care no longer runs them)
                {
                    string sl = L.T("Security - Windows' locks, Windows fixes and apps with attacked flaws") + " ›"; var ss = g.MeasureString(sl, Draw.fBody); var sr = new RectangleF(x, y, Math.Min(w, ss.Width), ss.Height);
                    using (var lb = new SolidBrush(Theme.BlueText)) g.DrawString(sl, Draw.fBody, lb, sr, nowrap);
                    Act(careCanvas, sr, delegate { OpenNav("security"); }); careCanvas.Acc.Add(Tuple.Create(sl, Rectangle.Round(sr), (Action)delegate { OpenNav("security"); }));
                    y += ss.Height + 22 * S;
                }

                // ---- quick fixes
                g.DrawString(L.T("Quick fixes"), Draw.fHead, ink, x, y); y += 30 * S;
                g.DrawString(L.T("Safe, no admin rights, and the ones that change something ask first."), Draw.fSmall, muted, x, y); y += 26 * S;
                var ts = careTemp;
                string tempLine = ts == null ? L.T("Counting...") : ts.Files == 0 ? L.T("Nothing older than a week - nothing to clean.") : string.Format(L.T(ts.Partial ? "At least {0} files · {1} untouched for a week in your temp folder - the count stopped early." : "{0} files · {1} untouched for a week in your temp folder."), ts.Files.ToString("N0", CultureInfo.CurrentCulture), CareFix.Size(ts.Bytes));   /* Partial: QA 29 Nov CORE-L5 */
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
        // a list of fixes: title, what it does, its answer once done, and its button on the right
        float CareRows(Graphics g, float x, float y, float w, string[][] items, bool admin, Brush ink, Brush sub, StringFormat nowrap, StringFormat two)
        {
            foreach (var it in items)
            {
                string id = it[0], btn = L.T(it[3]); bool counting = !admin && id == "temp" && careTemp == null && careBusy, busy = !admin && careFixing == id || counting;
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
                if (!busy) { Act(careCanvas, br, go); careCanvas.Acc.Add(Tuple.Create(btn + " - " + L.T(it[1]), Rectangle.Round(br), go)); }
                if (folderLink)
                {   /* the folder too, for a look first */
                    var fs = g.MeasureString(L.T("Open the folder"), Draw.fSmall); var fr = new RectangleF(br.X - fs.Width - 16 * S, br.Y + (32 * S - fs.Height) / 2, fs.Width, fs.Height);
                    Action open = delegate { SecFix("folder:Temp files"); }; Act(careCanvas, fr, open); careCanvas.Acc.Add(Tuple.Create(L.T("Open the folder"), Rectangle.Round(fr), open));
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
