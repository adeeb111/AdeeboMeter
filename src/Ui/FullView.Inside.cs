// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // "Inside Windows": who started whom, what's inside each svchost, what starts with Windows, what a program is doing right now.
    // Read-only; built when you open the tab, released when you leave.
    sealed partial class FullView
    {
        static readonly string[] TurnOff = { "To turn it off", "Task Manager → Startup apps → right-click it → Disable (or the app's own settings). Startup time per app needs admin to measure, so AdeeboMeter doesn't guess it.", "3" };
        Panel insidePage; DB insideList, insideInfo; FlowLayoutPanel insideModes; RoundBox insideSearch;
        string insideMode = "tree"; volatile bool insideBusy;
        List<KeyValuePair<ProcTree.P, int>> treeRows; Dictionary<int, ProcTree.P> treeBy; List<Svc.S> svcs; List<Startup.Item> startups; Dictionary<string, string> startupByExe;
        int insideSelPid = -1, measureGen; string insideSelKey = ""; string[] insideNow; DateTime insideNowAt;

        Panel BuildInsidePage()
        {
            insidePage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, Sc(64)), BackColor = Theme.Page, Padding = new Padding(Sc(14), Sc(14), 0, Sc(8)), WrapContents = true };   /* PC-051: modes wrap onto a second row on a narrow window */
            insideSearch = new RoundBox(Sc(220), Draw.fBody, L.T("Find a process")) { Margin = new Padding(Sc(6), 0, Sc(10), Sc(6)) };
            insideSearch.Box.TextChanged += delegate { insideList.AutoScrollPosition = Point.Empty; insideList.Invalidate(); };
            bar.Controls.Add(insideSearch);
            foreach (var mo in new[] { new[] { "tree", "Who started whom" }, new[] { "boot", "How Windows starts" }, new[] { "services", "Inside svchost" }, new[] { "startup", "Starts with Windows" }, new[] { "dives", "Deep dives" } })
            {
                var b = new PillButton(L.T(mo[1]), PillButton.K.Chip) { Tag = mo[0], Margin = new Padding(Sc(6), Sc(3), 0, Sc(6)) };
                b.Click += delegate(object s, EventArgs e) { insideMode = (string)((Control)s).Tag; insideSelKey = ""; insideSelPid = -1; insideList.AutoScrollPosition = Point.Empty; StyleInsideModes(); InsideFirst(); LoadInside(); };
                bar.Controls.Add(b);
            }
            insideModes = bar;
            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Page };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46)); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            insideList = new DB { Name = "insideList", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true, Margin = new Padding(0) };
            insideList.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintInsideList(e.Graphics); }; Wire(insideList);
            insideInfo = new DB { Name = "insideInfo", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true, Margin = new Padding(0) };
            insideInfo.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintInsideInfo(e.Graphics); }; Wire(insideInfo);
            split.Controls.Add(insideList, 0, 0); split.Controls.Add(insideInfo, 1, 0);
            insidePage.Controls.Add(split); insidePage.Controls.Add(bar);
            StyleInsideModes();
            return insidePage;
        }
        void StyleInsideModes() { foreach (Control c in insideModes.Controls) { var b = c as PillButton; if (b != null) b.Selected = (string)b.Tag == insideMode; } }
        DateTime insideFailed = DateTime.MinValue;
        void LoadInside()
        {
            if (insideBusy) return; insideBusy = true; insideList.Invalidate();
            Task.Factory.StartNew(() =>
            {
                List<KeyValuePair<ProcTree.P, int>> rows = null; Dictionary<int, ProcTree.P> by = null; List<Svc.S> sv = null; List<Startup.Item> st = null; Dictionary<string, string> sbe = null;
                try
                {
                    var roots = ProcTree.Snapshot(out by); rows = new List<KeyValuePair<ProcTree.P, int>>();
                    Action<ProcTree.P, int> walk = null;
                    var seen = new HashSet<int>();   /* PC-053: every process is listed however deep; only the indent is capped (when drawn) */
                    walk = delegate(ProcTree.P p, int d) { if (!seen.Add(p.Pid)) return; rows.Add(new KeyValuePair<ProcTree.P, int>(p, d)); foreach (var k in p.Kids.OrderBy(k => k.Name, StringComparer.OrdinalIgnoreCase)) walk(k, d + 1); };
                    foreach (var r in roots.OrderBy(r => IsExplorer(r) ? 0 : 1).ThenBy(r => r.Orphan).ThenBy(r => r.Pid)) walk(r, 0);   /* 26 Dec: your desktop and what you opened from it come first, Windows itself after */
                    sv = Svc.List(); st = Startup.List(); sbe = Startup.ByExe();
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("inside: " + e.Message); rows = null; }
                /* 19 Dec (T74-2): a refresh that failed keeps the list being read, and paint doesn't retry it in a loop (insideFailed) */
                try { BeginInvoke((Action)delegate { insideBusy = false; if (rows == null) { insideFailed = DateTime.Now; if (treeRows == null) insideList.Invalidate(); return; } insideFailed = DateTime.MinValue; exePathCache.Clear(); treeRows = rows; treeBy = by; svcs = sv; startups = st; startupByExe = sbe; InsideFirst(); insideList.Invalidate(); insideInfo.Invalidate(); }); } catch { insideBusy = false; }
            });
        }

        // a row of the left list. Kids: programs it started (tree); Open: they are shown; Right: the grey words at the row's end
        sealed class InsideRow { public string Key = "", Title = "", Sub = "", Right = "", Icon = "app"; public int Depth, Kids, Pid; public bool Open, Faint; }
        readonly Dictionary<int, bool> insideOpen = new Dictionary<int, bool>();   /* the branches opened or closed by hand */
        static bool IsExplorer(ProcTree.P p) { return string.Equals(p.Name, "explorer.exe", StringComparison.OrdinalIgnoreCase); }
        static Explain.Entry Guide(string exe) { try { return Explain.Find(Path.GetFileNameWithoutExtension(exe)) ?? Explain.Find(exe); } catch (ArgumentException) { return null; } }
        static string InsideIcon(Explain.Entry e) { string c = e == null ? "" : e.Cat; return c == Explain.Core ? "windows" : c == Explain.Sec ? "shield" : c == Explain.Help ? "settings" : c == Explain.It ? "lock" : "app"; }
        List<string> ServicesOf(int pid) { return svcs == null || pid <= 0 ? new List<string>() : svcs.Where(s => s.Pid == pid).Select(s => s.Display != "" ? s.Display : s.Name).ToList(); }
        static string FewOf(List<string> l, int n) { return string.Join(", ", l.Take(n)) + (l.Count > n ? " +" + (l.Count - n).ToString(CultureInfo.CurrentCulture) : ""); }
        // a branch starts open when it is short; services.exe starts a hundred programs, so it starts closed
        bool BranchOpen(ProcTree.P p, int depth) { bool o; return insideOpen.TryGetValue(p.Pid, out o) ? o : IsExplorer(p) || depth < 2 && p.Kids.Count <= 8 && !p.Kids.All(k => string.Equals(k.Name, p.Name, StringComparison.OrdinalIgnoreCase)); }   /* a browser's own copies: one closed row */
        List<InsideRow> InsideItems()
        {
            var r = new List<InsideRow>(); string q = insideSearch.Box.Text.Trim();
            Func<string, bool> hit = s => q == "" || s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
            if (insideMode == "tree" && treeRows != null)
            {
                var host = svcs == null ? null : svcs.Where(s => s.Pid > 0).GroupBy(s => s.Pid).ToDictionary(z => z.Key, z => z.Select(s => s.Display != "" ? s.Display : s.Name).ToList()); int shut = int.MaxValue;
                foreach (var kv in treeRows)
                {
                    var p = kv.Key; int d = kv.Value; if (q == "") { if (d > shut) continue; shut = int.MaxValue; }
                    bool open = p.Kids.Count > 0 && BranchOpen(p, d); if (q == "" && p.Kids.Count > 0 && !open) shut = d;
                    var e = Guide(p.Name); if (!hit(p.Name) && (e == null || !hit(e.Friendly ?? ""))) continue;
                    List<string> mine = null; if (host != null && p.Name.StartsWith("svchost", StringComparison.OrdinalIgnoreCase)) host.TryGetValue(p.Pid, out mine);
                    r.Add(new InsideRow { Key = "pid:" + p.Pid, Pid = p.Pid, Title = p.Name, Sub = mine != null ? FewOf(mine, 2) : e != null ? e.Friendly : "", Right = "PID " + p.Pid, Icon = InsideIcon(e), Depth = q == "" ? d : 0, Kids = q == "" ? p.Kids.Count : 0, Open = open });
                }
            }
            else if (insideMode == "boot")
                foreach (var n in BootOrder) { string when = BootWhen(n); var e = Guide(n + ".exe"); bool off = when == "not running"; if (hit(n)) r.Add(new InsideRow { Key = "boot:" + n, Title = n == "System" ? n : n + ".exe", Sub = n == "userinit" && when.StartsWith("already", StringComparison.Ordinal) ? L.T(when) : e != null ? e.Friendly : "", Right = L.T(when.StartsWith("already", StringComparison.Ordinal) ? "" : when), Icon = InsideIcon(e), Faint = off }); }   /* PC-052 */
            else if (insideMode == "services" && svcs != null)
                foreach (var gr in svcs.Where(s => s.Pid > 0).GroupBy(s => s.Pid).OrderByDescending(g => g.Count()))
                {
                    ProcTree.P hp; string host = treeBy != null && treeBy.TryGetValue(gr.Key, out hp) ? hp.Name : "?";
                    if (!host.StartsWith("svchost", StringComparison.OrdinalIgnoreCase)) continue;   /* PC-054: this view is svchost - other service hosts are in "Who started whom" */
                    if (hit(host) || gr.Any(s => hit(s.Name) || hit(s.Display))) { int n = gr.Count(); r.Add(new InsideRow { Key = "svc:" + gr.Key, Title = FewOf(gr.Select(s => s.Display != "" ? s.Display : s.Name).ToList(), 2), Sub = host + "  ·  PID " + gr.Key, Right = n == 1 ? L.T("1 service") : L.F("{0} services", n), Icon = "settings" }); }
                }
            else if (insideMode == "startup" && startups != null)
                foreach (var s in startups) { if (hit(s.Name) || hit(s.Exe)) r.Add(new InsideRow { Key = "start:" + s.Key, Title = s.Name, Sub = s.Where, Icon = InsideIcon(Guide(s.Exe)), Faint = s.Off }); }
            else if (insideMode == "dives")
                foreach (var t in Knowledge.Learn().Where(t => t["kind"] == "windows")) if (hit(t["title"])) r.Add(new InsideRow { Key = "dive:" + t.Id, Title = L.T(t["title"]), Sub = L.T(t["tag"]), Icon = "learn" });
            return r;
        }
        // something is always open on the right: the first row, unless one is picked
        void InsideFirst() { if (insideSelKey != "" || treeRows == null) return; var l = InsideItems(); if (l.Count > 0) SelectInside(l[0].Key); }
        static readonly string[] BootOrder = { "System", "smss", "csrss", "wininit", "services", "lsass", "svchost", "winlogon", "LogonUI", "fontdrvhost", "dwm", "userinit", "explorer", "sihost", "ctfmon" };
        object bootFor; readonly Dictionary<string, string> bootCache = new Dictionary<string, string>();
        /* review 1.1.6 U1 #14: worked out once per process list, not on every paint (each was an OpenProcess) */
        string BootWhen(string n)
        {
            if (treeRows == null) return "";
            if (!ReferenceEquals(bootFor, treeRows)) { bootCache.Clear(); bootFor = treeRows; }
            string c; if (bootCache.TryGetValue(n, out c)) return c;
            c = BootWhen0(n); bootCache[n] = c; return c;
        }
        string BootWhen0(string n)
        {
            var p = treeRows.Select(kv => kv.Key).Where(x => string.Equals(Path.GetFileNameWithoutExtension(x.Name), n, StringComparison.OrdinalIgnoreCase) || (n == "System" && x.Pid == 4)).ToList();
            if (p.Count == 0) return n == "userinit" ? "already finished - it starts Explorer, then exits" : "not running";
            if (p.Count > 1) return L.F("{0} running", p.Count);
            try { using (var pr = Process.GetProcessById(p[0].Pid)) return L.F("since {0}", pr.StartTime.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture)); } catch (Exception e) { if (e is OutOfMemoryException) throw; return "PID " + p[0].Pid; }   /* Windows keeps the start time of its own */
        }

        void PaintInsideList(Graphics g)
        {
            g.TranslateTransform(insideList.AutoScrollPosition.X, insideList.AutoScrollPosition.Y);
            Begin(insideList);
            float x = 20 * S, y = 4 * S, w = insideList.ClientSize.Width - 28 * S;
            if (treeRows == null)
            {
                bool failed = insideFailed != DateTime.MinValue && Clock.Age(insideFailed).TotalSeconds < 30;
                if (!insideBusy && !failed) LoadInside();
                var wait = new RectangleF(x, y, w, 64 * S); Kit.Box(g, wait, 18 * S);
                using (var mb = new SolidBrush(Theme.Muted)) using (var mid = new StringFormat { LineAlignment = StringAlignment.Center }) g.DrawString(L.T(failed ? "Couldn't look inside Windows - trying again in a moment." : "Looking inside Windows..."), Draw.fBody, mb, new RectangleF(x + 18 * S, y, w - 36 * S, wait.Height), mid);
                return;
            }
            // 26 Dec (Adeeb: "how bad inside windows look"): one white card - what this view is in one line, then rows with an icon, a
            // plain name under the file's name, and branches that open and close
            var items = InsideItems(); float rh = 52 * S, pad = 8 * S;
            string about = L.T(insideMode == "tree" ? "Every program, under the one that started it." : insideMode == "boot" ? "From power on to your desktop, in order." : insideMode == "services" ? "One program, svchost.exe, runs many Windows services." : insideMode == "startup" ? "What starts by itself when you sign in." : "The programs people ask about most.");
            float ah = Draw.Measure(about, Draw.fBody, (int)(w - 36 * S)).Height + 24 * S;
            var card = new RectangleF(x, y, w, ah + Math.Max(1, items.Count) * rh + pad); Kit.Box(g, card, 18 * S);
            using (var sub = new SolidBrush(Theme.Sub)) g.DrawString(about, Draw.fBody, sub, new RectangleF(x + 18 * S, y + 14 * S, w - 36 * S, ah));
            y += ah;
            if (items.Count == 0) using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(L.T("Nothing by that name."), Draw.fBody, mb, x + 18 * S, y + 12 * S);
            int first = (int)Math.Max(0, (-insideList.AutoScrollPosition.Y - y) / rh), last = first + (int)(insideList.ClientSize.Height / rh) + 2;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var tree = new Pen(Theme.Line, 1.5f * S))
            using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                for (int i = first; i < items.Count && i <= last; i++)   /* draw only what's on screen */
                {
                    var it = items[i]; float ry = y + i * rh, step = 18 * S, ix = x + 12 * S + Math.Min(it.Depth, 6) * step; bool twisty = insideMode == "tree" && insideSearch.Box.Text.Trim() == "";
                    var rr = new RectangleF(x + pad, ry, w - 2 * pad, rh); bool on = it.Key == insideSelKey;
                    if (on) Theme.Fill(g, new RectangleF(rr.X, rr.Y + 2 * S, rr.Width, rr.Height - 4 * S), 12 * S, Theme.BlueSoft);
                    if (twisty)
                    {
                        if (it.Kids > 0)
                        {
                            int pid = it.Pid; bool open = it.Open; var tw = new RectangleF(ix, ry + (rh - 28 * S) / 2, 24 * S, 28 * S); float cx = tw.X + tw.Width / 2, cy = tw.Y + tw.Height / 2, a = 4 * S;
                            using (var p = new Pen(Theme.Muted, 1.8f * S) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
                                g.DrawLines(p, open ? new[] { new PointF(cx - a, cy - a / 2), new PointF(cx, cy + a / 2), new PointF(cx + a, cy - a / 2) } : new[] { new PointF(cx - a / 2, cy - a), new PointF(cx + a / 2, cy), new PointF(cx - a / 2, cy + a) });
                            ActNamed(insideList, tw, delegate { insideOpen[pid] = !open; insideList.Invalidate(); }, L.T(open ? "Close" : "Open") + ": " + it.Title);
                        }
                        ix += 28 * S;
                    }
                    var ir = new RectangleF(ix, ry + (rh - 34 * S) / 2, 34 * S, 34 * S);
                    if (insideMode == "boot" && i < items.Count - 1) g.DrawLine(tree, ir.X + ir.Width / 2, ir.Bottom + 2 * S, ir.X + ir.Width / 2, ir.Bottom + rh - ir.Height - 2 * S);
                    Theme.Fill(g, ir, 10 * S, on ? Theme.Card : Theme.Soft); Ico(g, it.Icon, new RectangleF(ir.X + 8 * S, ir.Y + 8 * S, 18 * S, 18 * S), it.Faint ? Theme.Muted : Theme.BlueText);
                    float tx = ir.Right + 12 * S, right = rr.Right - 10 * S;
                    string rt = it.Kids > 0 && !it.Open ? "+" + it.Kids.ToString(CultureInfo.CurrentCulture) : it.Right;   /* a closed branch says how many are in it */
                    if (rt != "") { float rw = g.MeasureString(rt, Draw.fSmall).Width; if (right - rw - tx > 110 * S) { g.DrawString(rt, Draw.fSmall, muted, right - rw, ry + (rh - Draw.fSmall.GetHeight(g)) / 2); right -= rw + 10 * S; } }
                    float h1 = Draw.fBodyB.GetHeight(g), h2 = it.Sub == "" ? 0 : Draw.fSmall.GetHeight(g) + 2 * S, ty = ry + (rh - h1 - h2) / 2;
                    g.DrawString(it.Title, Draw.fBodyB, it.Faint ? muted : ink, new RectangleF(tx, ty, Math.Max(20 * S, right - tx), h1 + 2), nowrap);
                    if (it.Sub != "") g.DrawString(it.Sub, Draw.fSmall, muted, new RectangleF(tx, ty + h1 + 2 * S, Math.Max(20 * S, right - tx), h2 + 2), nowrap);
                    string key = it.Key; float ax = twisty ? ir.X : rr.X; ActNamed(insideList, new RectangleF(ax, rr.Y, rr.Right - ax, rh), delegate { SelectInside(key); }, it.Title + "  " + it.Sub);
                }
            SetNeed(insideList, new Size(0, (int)(card.Bottom + 16 * S)));
        }
        void SelectInside(string key)
        {
            insideSelKey = key; insideNow = null; insideInfo.AutoScrollPosition = Point.Empty;
            insideSelPid = key.StartsWith("pid:", StringComparison.Ordinal) || key.StartsWith("svc:", StringComparison.Ordinal) ? int.Parse(key.Substring(4), CultureInfo.InvariantCulture) : -1;
            if (key.StartsWith("boot:", StringComparison.Ordinal) && treeRows != null)
            {
                string n = key.Substring(5); var p = treeRows.Select(kv => kv.Key).FirstOrDefault(x => string.Equals(Path.GetFileNameWithoutExtension(x.Name), n, StringComparison.OrdinalIgnoreCase) || (n == "System" && x.Pid == 4));
                insideSelPid = p != null ? p.Pid : -1;
            }
            // picked from the steps on the right: the tree shows it, its branches opened
            if (key.StartsWith("pid:", StringComparison.Ordinal) && treeBy != null)
            {
                if (insideMode != "tree") { insideMode = "tree"; StyleInsideModes(); }
                ProcTree.P c; int guard = 0, pid = insideSelPid; while (guard++ < 40 && treeBy.TryGetValue(pid, out c) && c.Parent != pid && treeBy.TryGetValue(c.Parent, out c) && c.Kids.Any(k => k.Pid == pid)) { pid = c.Pid; insideOpen[pid] = true; }
                int at = InsideItems().FindIndex(z => z.Key == key); float top = 48 * S + at * 52 * S, off = -insideList.AutoScrollPosition.Y;
                if (at >= 0 && (top < off || top + 52 * S > off + insideList.ClientSize.Height)) { SetNeed(insideList, new Size(0, (int)(InsideItems().Count * 52 * S + 90 * S))); insideList.AutoScrollPosition = new Point(0, (int)Math.Max(0, top - insideList.ClientSize.Height / 3)); }
            }
            insideList.Invalidate(); insideInfo.Invalidate(); MeasureNow();
        }
        // what it's doing right now: CPU over one second, memory, disk, connections, window, services
        void MeasureNow()
        {
            int pid = insideSelPid; if (pid <= 0) return; int gen = ++measureGen;   /* PC-059: only the newest measurement may answer */
            Task.Factory.StartNew(() =>
            {
                var r = new List<string>();
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    {
                        TimeSpan t0 = TimeSpan.Zero; bool cpuOk = true; try { t0 = p.TotalProcessorTime; } catch { cpuOk = false; }
                        var io0 = ProcIo.Of(pid); var clock = Stopwatch.StartNew(); System.Threading.Thread.Sleep(1000); p.Refresh();
                        double secs = Math.Max(0.001, clock.Elapsed.TotalSeconds);   /* PC-056: per second of what really passed */
                        string cpu = "hidden by Windows"; if (cpuOk) try { cpu = ((p.TotalProcessorTime - t0).TotalSeconds / secs * 100 / Environment.ProcessorCount).ToString("0.0", CultureInfo.CurrentCulture) + "%"; } catch { }
                        string mem = "hidden"; try { var ps = ProcSnap.Take(); var me1 = ps == null ? null : ps.FirstOrDefault(z => z.Pid == pid); mem = ((me1 != null ? me1.Mem : p.WorkingSet64) / 1048576).ToString(CultureInfo.CurrentCulture) + " MB"; } catch { }
                        var io1 = ProcIo.Of(pid);
                        string disk = io0 != null && io1 != null ? "reading " + ((io1[0] - io0[0]) / 1024.0 / secs).ToString("0", CultureInfo.CurrentCulture) + " KB/s · writing " + ((io1[1] - io0[1]) / 1024.0 / secs).ToString("0", CultureInfo.CurrentCulture) + " KB/s · " + ((io1[0] + io1[1]) / 1048576.0).ToString("0", CultureInfo.CurrentCulture) + " MB since it started" : "hidden by Windows";
                        string win = ""; try { win = p.MainWindowTitle; } catch { }
                        Dictionary<int, string> names; lock (M.L) names = M.PidNames;
                        // PC-057/058: a table that couldn't be read is "unavailable", not 0; UDP is counted next to TCP
                        string conns; try { conns = Tables.Tcp(false, names).Count(c => c.Pid == pid).ToString(CultureInfo.CurrentCulture) + " TCP"; } catch (Exception ce) { if (ce is OutOfMemoryException) throw; conns = "TCP unavailable"; }
                        try { conns += " · " + Tables.Udp().Count(u => u.Value == pid).ToString(CultureInfo.CurrentCulture) + " UDP endpoints"; } catch (Exception ue) { if (ue is OutOfMemoryException) throw; conns += " · UDP unavailable"; }
                        string threads = ""; try { threads = p.Threads.Count.ToString(CultureInfo.CurrentCulture); } catch { }
                        r.AddRange(new[] { cpu, mem, disk, conns, win, threads });
                    }
                }
                catch (ArgumentException) { r.Clear(); r.Add("gone"); }   /* PC-060: only "no such process" means it exited */
                catch (Exception e) { if (e is OutOfMemoryException) throw; r.Clear(); bool alive = false; try { using (Process.GetProcessById(pid)) alive = true; } catch (ArgumentException) { } catch (InvalidOperationException) { } r.Add(alive ? "unavailable: " + Draw.Trunc(e.Message, 60) : "gone"); }
                try { BeginInvoke((Action)delegate { if (insideSelPid == pid && gen == measureGen) { insideNow = r.ToArray(); insideNowAt = DateTime.Now; insideInfo.Invalidate(); } }); } catch { }
            });
        }

        void PaintInsideInfo(Graphics g)
        {
            g.TranslateTransform(insideInfo.AutoScrollPosition.X, insideInfo.AutoScrollPosition.Y);
            Begin(insideInfo);
            float x = 8 * S, y = 4 * S, w = insideInfo.ClientSize.Width - 28 * S; string key = insideSelKey;
            if (key == "") return;   /* InsideFirst opens one as soon as the list is read */
            if (key.StartsWith("dive:", StringComparison.Ordinal)) { y = InsideDive(g, Knowledge.Topic(key.Substring(5)), x, y, w); Need(insideInfo, y); return; }
            if (key.StartsWith("start:", StringComparison.Ordinal))
            {
                var s = startups == null ? null : startups.FirstOrDefault(t => t.Key == key.Substring(6));
                if (s != null)
                {
                    var e = Guide(s.Exe);
                    y = InsideHead(g, s.Name, e, "", x, y, w);
                    y = InsideFacts(g, "Why it starts", new List<string[]> { new[] { "Added in", s.Where }, new[] { "Runs", s.Command, "path" }, new[] { TurnOff[0], TurnOff[1] } }, x, y, w);
                    y = InsideStory(g, e, x, y, w);
                }
                Need(insideInfo, y); return;
            }
            // a process (tree, boot step or svchost)
            ProcTree.P p = null; if (treeBy != null && insideSelPid > 0) treeBy.TryGetValue(insideSelPid, out p);
            string exe = p != null ? p.Name : key.StartsWith("boot:", StringComparison.Ordinal) ? key == "boot:System" ? "System" : key.Substring(5) + ".exe" : "";
            string raw = Path.GetFileNameWithoutExtension(exe); var entry = Guide(exe);
            y = InsideHead(g, exe, entry, p != null ? "PID " + p.Pid : "", x, y, w);
            if (p != null)
            {
                y = InsideNow(g, x, y, w);
                y = InsideFamily(g, p, x, y, w);
                var hosted = svcs == null ? new List<Svc.S>() : svcs.Where(s => s.Pid == p.Pid).ToList();
                if (hosted.Count > 0) y = InsideFacts(g, "Services inside", hosted.Select(s => new[] { s.Name, Svc.What(s.Name) != "" ? Svc.What(s.Name) : s.Display }).ToList(), x, y, w);
            }
            y = InsideStory(g, entry, x, y, w);
            var dive = Knowledge.Topic(raw.ToLowerInvariant());
            if (dive != null) y = InsideDive(g, dive, x, y, w);
            Need(insideInfo, y);
        }
        // a deep dive in a card; how tall it is is known once it's drawn, so a new one is drawn twice
        string diveFor = ""; float diveH;
        float InsideDive(Graphics g, Knowledge.Rec t, float x, float y, float w)
        {
            if (t == null) return y; string k = t.Id + "|" + w.ToString(CultureInfo.InvariantCulture) + "|" + L.Code; if (k == diveFor) Kit.Box(g, new RectangleF(x, y, w, diveH), 18 * S);
            float h = PaintTopic(g, insideInfo, t, x + 18 * S, y + 16 * S, w - 36 * S) + 8 * S - y;
            if (k != diveFor || Math.Abs(h - diveH) > 1) { diveFor = k; diveH = h; insideInfo.Invalidate(); }
            return y + h + 12 * S;
        }
        // the card at the top: what it is in plain words, and whether it can be closed
        float InsideHead(Graphics g, string name, Explain.Entry e, string pid, float x, float y, float w)
        {
            string line = e == null ? "" : e.Friendly == name || string.IsNullOrEmpty(e.Friendly) ? e.Tag ?? "" : e.Friendly + (string.IsNullOrEmpty(e.Tag) ? "" : " - " + e.Tag), shut = e != null && e.Close >= 0 && e.Close < InsideClose.Length ? L.T(InsideClose[e.Close]) : "";
            float tx = x + 18 * S + 48 * S + 14 * S, pw = pid == "" ? 0 : g.MeasureString(pid, Draw.fSmall).Width + 4 * S, tw = x + w - 18 * S - tx, h1 = Draw.Measure(name, Draw.fTitle, (int)Math.Max(60 * S, tw - pw)).Height, h2 = line == "" ? 0 : Draw.Measure(line, Draw.fBody, (int)tw).Height + 2 * S, h3 = shut == "" ? 0 : Draw.fBodyB.GetHeight(g) + 8 * S;
            var r = new RectangleF(x, y, w, Math.Max(48 * S, h1 + h2 + h3) + 32 * S); Kit.Box(g, r, 18 * S); if (Kit.Off(g, r)) return r.Bottom + 12 * S;
            var ir = new RectangleF(x + 18 * S, y + 16 * S, 48 * S, 48 * S); Theme.Fill(g, ir, 14 * S, Theme.BlueSoft); Ico(g, InsideIcon(e), new RectangleF(ir.X + 12 * S, ir.Y + 12 * S, 24 * S, 24 * S), Theme.BlueText);
            float ty = y + 16 * S; using (var ink = new SolidBrush(Theme.Ink)) g.DrawString(name, Draw.fTitle, ink, new RectangleF(tx, ty, Math.Max(60 * S, tw - pw), h1 + 4));
            if (pw > 0) using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(pid, Draw.fSmall, mb, x + w - 18 * S - pw, ty + 6 * S);
            if (line != "") using (var sub = new SolidBrush(Theme.Sub)) g.DrawString(line, Draw.fBody, sub, new RectangleF(tx, ty + h1 + 2 * S, tw, h2 + 4));
            if (shut != "") { bool free = e.Close == 0; float sy = ty + h1 + h2 + 8 * S, fh = Draw.fBodyB.GetHeight(g); Color sc = free ? Theme.LvText(0) : Theme.Sub; Ico(g, free ? "check" : "lock", new RectangleF(tx + 1 * S, sy + (fh - 14 * S) / 2, 14 * S, 14 * S), sc); using (var b = new SolidBrush(sc))   /* not red or amber: nothing is wrong with it */ g.DrawString(shut, Draw.fBodyB, b, tx + 18 * S, sy); }
            return r.Bottom + 12 * S;
        }
        static readonly string[] InsideClose = { "Safe to close", "Best left running", "Don't close it", "Managed by your IT team" };
        // what it's doing: four figures, with a bar where there is a whole to compare with
        float InsideNow(Graphics g, float x, float y, float w)
        {
            var now = insideNow; bool ok = now != null && now.Length >= 6; float head = 50 * S, th = 66 * S;
            string say = now == null || ok ? "" : now[0].StartsWith("unavailable", StringComparison.Ordinal) ? L.T("Still running, but Windows wouldn't give its numbers.") : L.T("It has exited.");
            var r = new RectangleF(x, y, w, head + (say != "" ? 40 * S : th + 54 * S)); Kit.Box(g, r, 18 * S);
            string bt = L.T("Measure again"); float bw = g.MeasureString(bt, Draw.fBtn).Width + 24 * S; var br = new RectangleF(r.Right - 14 * S - bw, y + 12 * S, bw, 30 * S); ActNamed(insideInfo, br, MeasureNow, bt);
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var one = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                g.DrawString(L.T("What it's doing now"), Draw.fHead, ink, new RectangleF(x + 18 * S, y + 16 * S, br.X - x - 24 * S, 24 * S), one);
                using (var bb = new SolidBrush(Kit.Btn(g, br, false))) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(bt, Draw.fBtn, bb, br, cf);
                if (say != "") { g.DrawString(say, Draw.fBody, mut, new RectangleF(x + 18 * S, y + head, w - 36 * S, 34 * S), one); return r.Bottom + 12 * S; }
                double cpu = -1, mb = -1; if (ok) { double v; if (double.TryParse(now[0].TrimEnd('%'), NumberStyles.Float, CultureInfo.CurrentCulture, out v)) cpu = v / 100; if (now[1].EndsWith(" MB", StringComparison.Ordinal) && double.TryParse(now[1].Substring(0, now[1].Length - 3), NumberStyles.Float, CultureInfo.CurrentCulture, out v) && M.TotalGB > 0) mb = v / 1024 / M.TotalGB; }
                string[] dk = ok ? now[2].Split(new[] { " · " }, StringSplitOptions.None) : new[] { "" };
                var cells = new[] { new[] { "CPU", ok ? now[0] : "", "" }, new[] { "Memory", ok ? now[1] : "", "" }, new[] { "Disk", dk.Length >= 2 ? dk[0].Replace("reading", "read").Replace(" KB/s", "") + " · " + dk[1].Replace("writing", "write") : dk[0], "" }, new[] { "Network", ok ? now[3] : "", "" } };
                float cw = (w - 36 * S - 16 * S) / 2;
                for (int i = 0; i < 4; i++)
                {
                    float cx = x + 18 * S + (i % 2) * (cw + 16 * S), cy = y + head + (i / 2) * th; double part = i == 0 ? cpu : i == 1 ? mb : -1;
                    g.DrawString(L.T(cells[i][0]), Draw.fSmall, mut, cx, cy);
                    g.DrawString(ok ? cells[i][1] : "...", i < 2 ? Draw.fHead : Draw.fBody, ink, new RectangleF(cx, cy + 17 * S, cw + 4 * S, 24 * S), one);
                    if (i < 2) { var tr = new RectangleF(cx + 2 * S, cy + 46 * S, cw - 4 * S, 5 * S); Theme.Fill(g, tr, 2.5f * S, Theme.Track); if (part > 0) Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(5 * S, tr.Width * (float)Math.Min(1, part)), tr.Height), 2.5f * S, Theme.BlueLine); }
                }
            }
            return r.Bottom + 12 * S;
        }
        // where it comes from: its parents as steps you can open, then why, and the file
        float InsideFamily(Graphics g, ProcTree.P p, float x, float y, float w)
        {
            var chain = new List<ProcTree.P>(); var cur = p; int guard = 0;
            while (cur != null && guard++ < 12) { chain.Insert(0, cur); ProcTree.P up; cur = treeBy.TryGetValue(cur.Parent, out up) && up.Pid != cur.Pid ? up : null; }
            string path; if (!exePathCache.TryGetValue(p.Pid, out path)) { path = Native.ExePath(p.Pid); if (exePathCache.Count > 500) exePathCache.Clear(); exePathCache[p.Pid] = path; }   /* once per process, not per repaint */
            var rows = new List<string[]> { new[] { "Why it started", ProcTree.WhyStarted(p, treeBy, startupByExe) }, new[] { "Runs from", path != "" ? path : "hidden - Windows keeps system processes to itself for normal users", path != "" ? "path" : "" } };
            if (p.Kids.Count > 0) rows.Add(new[] { "It started", FewOf(p.Kids.GroupBy(k => k.Name, StringComparer.OrdinalIgnoreCase).Select(k => k.Count() > 1 ? k.Key + " ×" + k.Count().ToString(CultureInfo.CurrentCulture) : k.Key).ToList(), 6) });
            // the steps wrap onto a second line when they must; measured first, for the card's height
            float left = x + 18 * S, sx = left, sy = 0, end = x + w - 18 * S, line = 36 * S, arrow = 20 * S; var at = new List<PointF>();
            foreach (var c in chain) { float cw = Kit.ChipWidth(g, c.Name, null); if (sx > left && sx + cw > end) { sx = left; sy += line; } at.Add(new PointF(sx, sy)); sx += cw + arrow; }
            return InsideFacts(g, "Where it comes from", rows, x, y, w, sy + line + 6 * S, top =>
            {
                for (int i = 0; i < chain.Count; i++)
                {
                    var c = chain[i]; bool me = i == chain.Count - 1; var cr = Kit.Chip(g, c.Name, at[i].X, top + at[i].Y, "home", me, null);
                    if (!me) { int pid = c.Pid; ActNamed(insideInfo, cr, delegate { SelectInside("pid:" + pid); }, c.Name); using (var ap = new Pen(Theme.Muted, 1.6f * S)) { float ay = cr.Y + cr.Height / 2, a0 = cr.Right + 5 * S, a1 = cr.Right + 14 * S; g.DrawLine(ap, a0, ay, a1, ay); g.DrawLines(ap, new[] { new PointF(a1 - 3.5f * S, ay - 3.5f * S), new PointF(a1, ay), new PointF(a1 - 3.5f * S, ay + 3.5f * S) }); } }
                }
            });
        }
        // a card of facts: the label beside its words, or above them when the page is narrow. A row's third part "path": broken only at a \
        float InsideFacts(Graphics g, string title, List<string[]> rows, float x, float y, float w, float extra = 0, Action<float> top = null)
        {
            bool stack = w < 430 * S; float pad = 18 * S, lw = stack ? 0 : 128 * S, tw = w - 2 * pad - lw, lh = Draw.fSmall.GetHeight(g) + 2 * S;
            var say = rows.Select(r => r.Length > 2 && r[2] == "path" ? PathLines(r[1], tw) : L.T(r[1])).ToList(); var hs = say.Select(s => Draw.Measure(s, Draw.fBody, (int)tw).Height + (stack ? lh : 0) + 12 * S).ToList();
            var card = new RectangleF(x, y, w, 50 * S + extra + hs.Sum() + 8 * S); Kit.Box(g, card, 18 * S);
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var one = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            {
                g.DrawString(L.T(title), Draw.fHead, ink, new RectangleF(x + pad, y + 16 * S, w - 2 * pad, 24 * S), one); if (top != null) top(y + 50 * S);
                float ry = y + 50 * S + extra;
                for (int i = 0; i < rows.Count; i++)
                {
                    g.DrawString(L.T(rows[i][0]), stack ? Draw.fSmall : Draw.fBody, mut, new RectangleF(x + pad, ry, stack ? tw : lw - 8 * S, 22 * S), one);
                    g.DrawString(say[i], Draw.fBody, ink, new RectangleF(x + pad + lw, ry + (stack ? lh : 0), tw + 2, hs[i])); ry += hs[i];
                }
            }
            return card.Bottom + 12 * S;
        }
        // a file's path on lines that end at a folder (Windows broke "sv-chost.exe" in the middle)
        internal static string PathLines(string path, float w)
        {
            var sb = new System.Text.StringBuilder(); string line = "";
            foreach (var part in System.Text.RegularExpressions.Regex.Split(path ?? "", @"(?<=[\\ ])"))
            {
                if (line != "" && Draw.Measure(line + part, Draw.fBody, 0).Width > w - 4 * S) { sb.Append(line.TrimEnd(' ')).Append('\n'); line = ""; }
                line += part;
            }
            return sb.Append(line).ToString();
        }
        // the guide's own words about it, in a card
        float InsideStory(Graphics g, Explain.Entry e, float x, float y, float w)
        {
            if (e == null) return y; var rows = new List<string[]>();
            foreach (var z in new[] { new[] { "What it does", e.What }, new[] { "How it works", e.How }, new[] { "Why you need it", e.Why }, new[] { "If it weren't there", e.Without } }) if (!string.IsNullOrEmpty(z[1])) rows.Add(z);
            return rows.Count == 0 ? y : InsideFacts(g, "About it", rows, x, y, w);
        }
        static float Lead2(Graphics g, string t, float x, float y, float w) { t = L.T(t); var h = Draw.Measure(t, Draw.fBody, (int)w).Height; using (var b = new SolidBrush(Theme.Sub)) using (var sf = new StringFormat { FormatFlags = L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0 }) g.DrawString(t, Draw.fBody, b, new RectangleF(x, y, w, h + 4), sf); return y + h + 12 * S; }
        static float Title2(Graphics g, string t, float x, float y, float w) { t = L.T(t); using (var b = new SolidBrush(Theme.Ink)) using (var sf = new StringFormat { FormatFlags = L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0 }) g.DrawString(t, Draw.fTitle, b, new RectangleF(x, y, w, 30 * S), sf); return y + 36 * S; }
        // when the content height changes, Windows may move the scroll position in the middle of a paint - the half that was
        // already drawn is then at the old position (rows appear twice). Repaint the whole thing once more when that happens.
        // the page's height for scrolling, with a margin: once the scrollbar is there it stays while the page is nearly as tall
        // as the window - otherwise it appears, the text narrows and wraps, it isn't needed, it goes... on every paint
        readonly Dictionary<int, string> exePathCache = new Dictionary<int, string>();
        static void SetNeed(ScrollableControl c, Size need)
        {
            if (c.VerticalScroll.Visible && need.Height <= c.ClientSize.Height && need.Height > c.ClientSize.Height - (int)(48 * S)) need = new Size(need.Width, c.ClientSize.Height + 1);
            if (c.AutoScrollMinSize == need) return;
            c.AutoScrollMinSize = need; c.Invalidate();
        }
        static void Need(ScrollableControl c, float y) { var need = new Size(0, (int)(y + 20 * S)); SetNeed(c, need); }

        // a knowledge topic: what / how / why / look for, its ladder, and (protocols) the live button
        // the second line is skipped when it mostly repeats the first
        static readonly char[] WordSep = { ' ', ',', '.', ':', ';', '-' };
        static bool SaysSame(string a, string b)
        {
            Func<string, HashSet<string>> words = s => new HashSet<string>(s.ToLowerInvariant().Split(WordSep, StringSplitOptions.RemoveEmptyEntries).Where(z => z.Length > 3));
            var wa = words(a); var wb = words(b); if (wa.Count == 0 || wb.Count == 0) return false;
            return wa.Count(z => wb.Contains(z)) * 2 >= Math.Min(wa.Count, wb.Count);
        }
        static float PaintTopic(Graphics g, Control host, Knowledge.Rec t, float x, float y, float w)
        {
            if (t == null) return y;
            y = Title2(g, t["title"], x, y, w);
            if (t["tag"] != "") using (var b = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) { string tag = L.T(t["tag"]); var h = Draw.Measure(tag, Draw.fHead, (int)w).Height; using (var sf = new StringFormat { FormatFlags = L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0 }) g.DrawString(tag, Draw.fHead, b, new RectangleF(x, y, w, h + 4), sf); y += h + 10 * S; }
            // two lines and a picture - people who want the textbook will read it elsewhere
            if (t["line"] != "" && !SaysSame(t["tag"], t["line"])) y = Lead2(g, t["line"], x, y, w);
            if (t["ladder"] != "") { y += 6 * S; y = DrawKnowledgeLadder(g, host, t["ladder"], x, y, w); }
            if (t["pic"] != "") y = MoneyPic(g, t["pic"], x, y, w);   /* the money topics draw their own picture (FullView.Money.cs) */
            if (t["more"] != "")   /* the deeper topics (provider networks, the mobile core): how it works, a paragraph */
            {
                y += 8 * S; using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(Kit.Sent("HOW IT WORKS"), Draw.fTiny, mb, x, y); y += 20 * S;
                y = Lead2(g, t["more"], x, y, w);
            }
            if (t["breaks"] != "")
            {
                y += 8 * S; string bt = L.T("If it goes wrong:") + "  " + L.T(t["breaks"]); float bh = Draw.Measure(bt, Draw.fBody, (int)(w - 28 * S)).Height;
                var br = new RectangleF(x, y, w, bh + 20 * S); Theme.Fill(g, br, 10 * S, Theme.LvSoft(1));
                using (var bb = new SolidBrush(Theme.Dark ? Theme.Ink : Theme.LvText(1))) g.DrawString(bt, Draw.fBody, bb, new RectangleF(x + 14 * S, y + 10 * S, w - 28 * S, bh + 4));
                y += br.Height + 10 * S;
            }
            return y;
        }
    }
}
