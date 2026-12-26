// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "check the UI if all the button and everything works or not"): the self-test opens every page and looks at
    // the buttons it painted (Act). Each must be inside the page's width, not lie over another one, and have words a screen
    // reader can say. The ones that only move around - tabs, pills, sorting, filters, links to pages - are pressed: none may
    // throw. Buttons that run something, change a setting, delete, copy or send are never pressed here (they would on this PC).
    sealed partial class FullView
    {
        static readonly Regex SweepUnsafe = new Regex(@"\b(run|start|stop|clean|clear|delete|remove|kill|end|uninstall|fix|flush|reset|copy|install|update|send|share|restart|turn|pin|unpin|block|allow|test|check|refresh|scan|export|save|apply|speed|open|launch|ask|trust|expected|forget|undo|redraw|measure|connect|disconnect|enable|disable|on|off|yes|no|keep|import|add|new|edit|rename|change|set|use|free|empty|repair|restore|look|explain|why|report|capture|record|pause|resume|go)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal List<string> ButtonSweep(bool press)
        {
            var bad = new List<string>(); int pages = 0, buttons = 0, pressed = 0; string pressing = null; DateTime pressAt = DateTime.UtcNow; bool told = false;
            /* a press that never comes back (not a dialog - something waiting): the log names it */
            using (new System.Threading.Timer(_ => { var w = pressing; if (w != null && !told && (DateTime.UtcNow - pressAt).TotalSeconds > 15) { told = true; Program.Log("button sweep: still in \"" + w + "\" after 15 s"); } }, null, 5000, 5000))
            {
            foreach (var sec in Secs)
                foreach (var page in sec.Skip(2).SelectMany(p => new[] { p }.Concat(Under.Where(u => u.Value == p).Select(u => u.Key))))
                {
                    OpenMs.Remove(page); TestShow(page); Application.DoEvents(); pages++;
                    foreach (var c in SweepCanvases(this))
                    {
                        try { c.Refresh(); } catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add(page + ": painting threw " + e.GetType().Name + " " + e.Message); continue; }
                        List<KeyValuePair<RectangleF, Action>> l; if (!acts.TryGetValue(c, out l)) continue;
                        List<Tuple<string, Rectangle, Action>> named; actAcc.TryGetValue(c, out named);
                        var list = l.Where(kv => kv.Key.Width > 0 && kv.Key.Height > 0).ToList(); buttons += list.Count;
                        float cw = c.ClientSize.Width;
                        foreach (var kv in list)
                        {
                            string lab = SweepLabel(named, kv.Value);
                            if (kv.Key.Right > cw + 2 * S || kv.Key.Left < -2 * S) bad.Add(page + ": \"" + (lab ?? "?") + "\" is outside the page (" + (int)kv.Key.Left + ".." + (int)kv.Key.Right + " of " + (int)cw + ")");
                        }
                        for (int i = 0; i < list.Count; i++)
                            for (int j = i + 1; j < list.Count; j++)
                            {
                                RectangleF a = list[i].Key, b = list[j].Key; if (a.Contains(b) || b.Contains(a)) continue;   /* a row with a button in it */
                                var x = RectangleF.Intersect(a, b); if (x.Width * x.Height < 0.3f * Math.Min(a.Width * a.Height, b.Width * b.Height)) continue;
                                bad.Add(page + ": \"" + (SweepLabel(named, list[i].Value) ?? "?") + "\" and \"" + (SweepLabel(named, list[j].Value) ?? "?") + "\" lie over each other");
                            }
                        if (!press) continue;
                        foreach (var kv in list)
                        {
                            string lab = SweepLabel(named, kv.Value); if (string.IsNullOrEmpty(lab) || SweepUnsafe.IsMatch(lab)) continue;
                            var forms = Application.OpenForms.Cast<Form>().ToList();
                            /* a press that opens a dialog waits in it: a watchdog, ticking inside that dialog's loop, closes it and says which */
                            bool dlg = false; string lab0 = lab;
                            using (var dog = new Timer { Interval = 400 })
                            {
                                dog.Tick += delegate
                                {
                                    foreach (var f in Application.OpenForms.Cast<Form>().ToList()) if (!forms.Contains(f) && f.Modal) { dlg = true; try { f.Close(); } catch (Exception e) { if (e is OutOfMemoryException) throw; } }
                                    if (SweepCloseDialogs()) dlg = true;
                                };
                                dog.Start();
                                pressing = page + " / " + lab; pressAt = DateTime.UtcNow; told = false;
                                try { kv.Value(); Application.DoEvents(); pressed++; }
                                catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add(page + ": pressing \"" + lab + "\" threw " + e.GetType().Name + " " + e.Message); }
                                dog.Stop(); pressing = null;
                            }
                            if (dlg) Program.Log("button sweep: \"" + lab0 + "\" on " + page + " opened a dialog (closed)");
                            foreach (var f in Application.OpenForms.Cast<Form>().ToList()) if (!forms.Contains(f)) try { f.Close(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                            if (tab != page) { TestShow(page); Application.DoEvents(); }
                        }
                    }
                }
            }
            Program.Log("button sweep: " + pages + " pages, " + buttons + " buttons, " + pressed + " pressed, " + bad.Count + " problems");
            Program.Log("slowest pages to open: " + string.Join(", ", OpenMs.OrderByDescending(kv => kv.Value).Take(15).Select(kv => kv.Key + " " + kv.Value + " ms")));   /* 21 Dec: from each switch to the page's first paint */
            return bad.Distinct().ToList();
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumThreadWindows(int tid, EnumProc cb, IntPtr l);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder sb, int n);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
        /* a message box or a file dialog (#32770) of this thread: closed as Cancel */
        static bool SweepCloseDialogs()
        {
            bool any = false;
            EnumThreadWindows(GetCurrentThreadId(), (h, l) => { var sb = new System.Text.StringBuilder(64); GetClassName(h, sb, 64); if (sb.ToString() == "#32770" && IsWindowVisible(h)) { PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); any = true; } return true; }, IntPtr.Zero);
            return any;
        }
        static string SweepLabel(List<Tuple<string, Rectangle, Action>> named, Action a)
        {
            if (named == null) return null; var t = named.FirstOrDefault(z => z.Item3 == a); return t != null ? t.Item1 : null;
        }
        static IEnumerable<DB> SweepCanvases(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (!c.Visible) continue;
                var db = c as DB; if (db != null && db.ClientSize.Width > 0 && db.ClientSize.Height > 0) yield return db;
                foreach (var d in SweepCanvases(c)) yield return d;
            }
        }
    }
}
