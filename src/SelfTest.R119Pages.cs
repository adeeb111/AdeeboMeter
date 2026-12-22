// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 21 Dec, the 1.1.9 release: what the pages' buttons do
    static partial class SelfTest
    {
        static partial void R119PagesTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> say = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad.Take(8)) + (bad.Count > 8 ? "; +" + (bad.Count - 8) + " more" : "")); };
            Action<Action<FullView>> window = a =>
            {
                using (var icon = Theme.MakeIcon(32))
                {
                    var fv = new FullView(icon, M); fv.WindowState = FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); Application.DoEvents();
                    try { a(fv); } finally { fv.Close(); fv.Dispose(); Application.DoEvents(); }
                }
            };
            T("r119 pages: one nearly full drive is one PC Care finding", () =>
            {
                var bad = new List<string>(); var now = DateTime.Now;
                Func<string, List<string[]>, ToolMemory.Res> res = (id, rows) => new ToolMemory.Res { Id = id, At = now, Rows = rows };
                var space = new[] { "2", "Space on C:", "30.5 GB free (8%)", "", "m" };
                var kept = new Dictionary<string, ToolMemory.Res>();
                kept["disk"] = res("disk", new List<string[]> { space });
                kept["startup"] = res("startup", new List<string[]> { new[] { "0", "Start-up programs", "6", "", "m" } });
                kept["tidy"] = res("tidy", new List<string[]> { space, new[] { "0", "Recycle Bin", "empty", "", "m" } });
                kept["winupdate"] = res("winupdate", new List<string[]> { new[] { "0", "Updates", "up to date", "", "m" } });
                kept["hidden"] = res("hidden", new List<string[]> { new[] { "2", "Verdict", "The likeliest hidden cause: free space on C: 8%", "", "m" }, new[] { "2", "Free space on C:", "8%", "", "m" }, new[] { "0", "Power plan", "Balanced", "", "m" } });
                Func<string, ToolMemory.Res> get = id => { ToolMemory.Res r; return kept.TryGetValue(id, out r) ? r : null; };
                var t = SectionSay.PcTiles(get); if (SectionSay.Count(t)[2] != 1 || t.First(z => z.Id == "storage").Lv != 2) bad.Add("problems: " + string.Join(", ", t.Where(z => z.Known && z.Lv == 2).Select(z => z.Id)));
                foreach (var z in t) if (z.Id != "storage" && z.Line.IndexOf("free", StringComparison.OrdinalIgnoreCase) >= 0) bad.Add(z.Id + " says " + z.Line);
                kept.Remove("disk"); if (SectionSay.PcTiles(get).First(z => z.Id == "startup").Lv != 2) bad.Add("without Storage's own answer the full drive isn't said at all");
                kept["hidden"].Rows.Add(new[] { "2", "Memory", "running at half speed", "", "m" }); kept["disk"] = res("disk", new List<string[]> { space });
                if (SectionSay.PcTiles(get).First(z => z.Id == "windows").Lv != 2) bad.Add("another hidden cause went with the drive's");
                say(bad);
            });
            T("r119 pages: 'still going' only beside the same finding", () =>
            {
                if (!FullView.SameFinding("claude is using 82% of the CPU.", "claude is using 91.5% of the CPU.")) throw new InvalidOperationException("the same app with new numbers");
                if (FullView.SameFinding("SystemSettings is using 82% of the CPU.", "claude is using 82% of the CPU.")) throw new InvalidOperationException("two apps read as one");
            });
            T("r119 pages: a page change marks the side bar and leaves the panel drawing", () => window(fv => say(fv.R119Switch())));
            T("r119 pages: every page opens and draws in under 2 seconds", () => window(fv => { string slow; var bad = fv.R119OpenTimes(out slow); sb.AppendLine("      slowest: " + slow); say(bad); }));
            T("r119 pages: Security's buttons with every group open, narrow and wide", () => window(fv => say(fv.R119Security())));
            T("r119 pages: every tool opens, takes its example and can run", () => window(fv => { int n; var bad = fv.R119Tools(out n); sb.AppendLine("      " + n + " tools"); say(bad); }));
        }
    }
    sealed partial class FullView
    {
        // the side bar's row, the panel and the page asked for agree after every change - and the panel's drawing is on again
        internal List<string> R119Switch()
        {
            var bad = new List<string>();
            foreach (var pg in new[] { "overview", "security", "toolbox", "passport", "startup", "flows", "shell", "dest", "about", "settings", "overview" })
            {
                TestShow(pg);
                if (paneHeld) bad.Add(pg + ": the panel is still held");
                if (shownTab != pg) bad.Add(pg + ": " + shownTab + " is shown");
                Application.DoEvents();
                var on = SweepCanvases(leftPane).Where(c => c.Visible).ToList(); if (on.Count == 0 && pg != "shell") bad.Add(pg + ": nothing on the panel");
                foreach (var c in on) { string p; if (PanelPage.TryGetValue(c.Name ?? "", out p) && p != pg) bad.Add(pg + ": " + c.Name + " is still shown"); }
            }
            TestShow("dest"); if (paneHeld) bad.Add("dest held");
            return bad;
        }
        // 22 Dec (Adeeb: nothing over 2 seconds on opening): the time the window's thread is busy from the click to the drawn page, a page
        // over the line measured once more (a test machine stutters). What a page reads behind its first view is the soft run's (SoftPages)
        internal List<string> R119OpenTimes(out string slow)
        {
            var bad = new List<string>(); var ms = new Dictionary<string, long>(StringComparer.Ordinal); var known = new HashSet<string>(SoftPages.Rows.Select(r => r[0]), StringComparer.Ordinal);
            bool was = PageKeep.Testing; PageKeep.Testing = true;
            try
            {
                foreach (var pg in AllPages().Where(known.Contains))
                    for (int pass = 0; pass < 2; pass++)
                    {
                        TestShow("about"); Application.DoEvents(); var sw = System.Diagnostics.Stopwatch.StartNew();
                        TestShow(pg); PerformLayout(); foreach (var c in SweepCanvases(leftPane).Where(c => c.Visible).ToList()) c.Refresh();
                        long t = sw.ElapsedMilliseconds; Application.DoEvents(); long had; ms[pg] = ms.TryGetValue(pg, out had) ? Math.Min(had, t) : t; if (t <= 2000) break;
                    }
            }
            finally { PageKeep.Testing = was; }
            foreach (var kv in ms.Where(z => z.Value > 2000)) bad.Add(kv.Key + ": " + kv.Value + " ms"); if (ms.Count < 25) bad.Add("only " + ms.Count + " pages were opened");
            slow = string.Join(", ", ms.OrderByDescending(z => z.Value).Take(6).Select(z => z.Key + " " + z.Value + " ms")) + " of " + ms.Count; return bad;
        }
        // no two buttons over each other or past the edge, every one with a name, with every group open
        internal List<string> R119Security()
        {
            var bad = new List<string>(); var was = Size;
            lock (secRes) foreach (var c in Security.All) { secRes[c.Id] = new List<string[]> { new[] { "0", c.Title, "fine", "", "m" } }; secWhen[c.Id] = DateTime.Now; }
            secVis = SecLocksOnly(SecRowsOf);
            foreach (var w in new[] { 900, 1180, 1500, 1900 })
                foreach (bool open in new[] { false, true })
                {
                    Size = new Size(Sc(w), Sc(860)); secOpen.Clear(); if (open) foreach (var g in SecGroups) secOpen.Add(g[0]);
                    TestShow("security"); PerformLayout(); Application.DoEvents(); secCanvas.Refresh();
                    List<KeyValuePair<RectangleF, Action>> l; if (!acts.TryGetValue(secCanvas, out l) || l.Count < Security.All.Count / 2) { bad.Add(w + ": no buttons"); continue; }
                    string at = secCanvas.ClientSize.Width + (open ? " open" : "");
                    for (int i = 0; i < l.Count; i++)
                    {
                        var a = l[i].Key; if (a.Right > secCanvas.ClientSize.Width + 1) bad.Add(at + ": button " + i + " ends past the edge");
                        string name = SecNameAt(a); if (name == "") bad.Add(at + ": button " + i + " has no name");
                        for (int j = i + 1; j < l.Count; j++)
                        {
                            var b = l[j].Key; if (a.Contains(b) || b.Contains(a)) continue; var x = RectangleF.Intersect(a, b);
                            if (x.Width > 1 && x.Height > 1) bad.Add(at + ": " + name + " and " + SecNameAt(b) + " touch by " + x.Width.ToString("0") + " x " + x.Height.ToString("0"));
                        }
                    }
                }
            Size = was; return bad.Distinct().ToList();
        }
        string SecNameAt(RectangleF r) { var t = secCanvas.Acc.LastOrDefault(z => z.Item2 == Rectangle.Round(r)); return t != null ? t.Item1 : ""; }
        // nothing is run: each tool opens by its id, fills its boxes from its example, has a Run button and code behind it.
        // Then the words filled in for you in another language are still ones the tool reads
        internal List<string> R119Tools(out int n)
        {
            var bad = new List<string>(); TestShow("toolbox"); EnsureToolbox(); Application.DoEvents(); n = 0;
            foreach (var t in Tools2().ToList())
            {
                n++;
                try
                {
                    OpenTool(t.Id); if (tbSel != t.Id || tbHome) { bad.Add(t.Id + " doesn't open"); continue; }
                    if (t.Do == null && t.Id != "mtu") bad.Add(t.Id + " has nothing to run");   /* mtu draws as it goes: RunTb starts it by name */ if (!tbBar.Visible && tbBar.Parent != null && tbBar.Parent.Visible) bad.Add(t.Id + ": no Run row");
                    if (tbEx == null || !tbRun.Enabled) bad.Add(t.Id + ": Run is off");
                    ShowExample(); if (tbRows == null || tbRows.Count == 0) bad.Add(t.Id + ": its example shows nothing");
                    FillExample(t.Id); var ex = Examples.Get(t.Id);
                    for (int i = 0; ex != null && i < ex.In.Length && i < tbBoxes.Count; i++) { var b = tbBoxes[i]; if (b != null && !b.Box.UseSystemPasswordChar && b.Box.Text != ex.In[i]) bad.Add(t.Id + ": box " + (i + 1) + " didn't take its example"); }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add(t.Id + ": " + e.GetType().Name + " " + e.Message); }
            }
            string was = Cfg.Lang;
            try
            {
                foreach (var lang in new[] { "fr", "zh" })
                {
                    Cfg.Lang = lang; L.Use(lang); OpenTool("mtu"); OpenTool("iperf"); var a = tbBoxes.Select(b => b == null ? "" : b.Box.Text).Concat(new[] { "", "", "", "" }).Take(4).ToArray();
                    if (IperfOpts(a) == null) bad.Add("iperf in " + lang + " is filled with \"" + a[1] + "\" and refuses it");
                }
            }
            finally { Cfg.Lang = was; L.Use(was); }
            return bad;
        }
    }
}
