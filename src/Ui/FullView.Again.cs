// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Check again, one button for every page (1 Jan 2027, Adeeb: "check again button is in different places, also in different
    // name, its location should be consistent top right"). It sits at the right end of the tab row, so it never moves between
    // pages and never scrolls away. A page names its action while it draws (Again); the row shows the open page's. On Home
    // the same place starts every background check at once (SoftRun.GoAll) and says how far it is.
    sealed partial class FullView
    {
        sealed class AgainAt { public string Text = ""; public Action Do; }
        readonly Dictionary<string, AgainAt> again = new Dictionary<string, AgainAt>(StringComparer.Ordinal);   /* page -> its button; Do null: busy, or not possible now */
        PillButton againBtn;
        // the page a canvas belongs to, when that page stands under a tab row; "" = it has no such place (Outlook, a page on its own)
        static string AgainPage(Control c)
        {
            string p; if (c == null || !PanelPage.TryGetValue(c.Name ?? "", out p)) return ""; string sec = SecOf(p); return Secs.Any(s => s[0] == sec && s.Length > 3) ? p : "";
        }
        // called while a page draws: text null = this page has nothing to check again. False: no place in the row, the page draws its own
        bool Again(Control c, string text, Action act)
        {
            string p = AgainPage(c); if (p == "") return false; AgainAt was; bool had = again.TryGetValue(p, out was);
            if (text == null) { if (!had) return true; again.Remove(p); }
            else { bool same = had && was.Text == text && (was.Do == null) == (act == null); again[p] = new AgainAt { Text = text, Do = act }; if (same) return true; }
            if (p == tab && IsHandleCreated) try { BeginInvoke((Action)AgainShow); } catch (InvalidOperationException) { }   /* not inside the page's own painting */
            return true;
        }
        void AgainBuild(Control row)
        {
            againBtn = new PillButton("Check again", PillButton.K.Primary) { Name = "again", Visible = false };
            againBtn.Click += delegate { AgainAt a; if (again.TryGetValue(tab, out a) && a.Do != null) { a.Do(); foreach (var c in SweepCanvases(leftPane).Where(z => AgainPage(z) == tab).ToList()) c.Invalidate(); } };
            againBtn.Resize += delegate { AgainPlace(); }; row.Resize += delegate { AgainPlace(); }; row.LocationChanged += delegate { AgainPlace(); }; row.VisibleChanged += delegate { AgainShow(); };
        }
        void AgainPlace() { if (againBtn == null || subTabs == null) return; var at = new Point(subTabs.Right - againBtn.Width - Sc(16), subTabs.Top + (Sc(48) - againBtn.Height) / 2); if (againBtn.Location != at) againBtn.Location = at; }
        // the tabs keep clear of the button whether the open page has one or not: switching pages moves nothing
        int AgainRoom() { return (int)Math.Ceiling(Draw.Measure(L.T("Check again"), Draw.fBtn, 0).Width) + Sc(30 + 16 + 12); }
        void AgainShow()
        {
            if (againBtn == null || IsDisposed) return; AgainAt a; bool on = again.TryGetValue(tab, out a) && subTabs.Visible;
            if (on) { if (againBtn.Text != a.Text) { againBtn.Text = a.Text; againBtn.AccessibleName = againBtn.Text; } if (againBtn.Enabled != (a.Do != null)) againBtn.Enabled = a.Do != null; AgainPlace(); }
            if (againBtn.Visible != on) againBtn.Visible = on; if (on && againBtn.Parent != null && againBtn.Parent.Controls.GetChildIndex(againBtn) != 0) againBtn.BringToFront();   /* a page opened for the first time can land over it */
        }

        // Home: every background check now ("a soft run button in home summary page, so we can do a full soft run whenever we want")
        void HomeRun()
        {
            if (overviewCanvas == null) return; if (!Cfg.SetupDone) { Again(overviewCanvas, null, null); return; }
            if (SoftRun.Hand) Again(overviewCanvas, L.T("Stop") + " · " + string.Format(L.T("{0} of {1}"), SoftRun.HandAt, SoftRun.HandOf), SoftRun.StopAll);
            else Again(overviewCanvas, L.T("Run all checks"), ToolMemory.Ready && !careBusy ? (Action)delegate { SoftRun.GoAll(); HomeRun(); } : null);
        }
        // the self-test: every page that can be checked again names its button in the row, by one of four words
        internal string AgainCheck()
        {
            var bad = new List<string>(); var words = new[] { "Check again", "Check now", "Stop", "Checking...", "Reading..." }.Select(t => L.T(t)).ToList(); again.Clear();
            foreach (var c in new DB[] { careCanvas, storageCanvas, healthCanvas, secCanvas, breakCanvas, mynetCanvas, outCanvas, privacyCanvas, hwCanvas, linkCanvas, appsCanvas, startupCanvas, secviewCanvas })
            {
                string p = AgainPage(c); if (p == "") { bad.Add(c.Name + " has no row"); continue; }
                try { c.Dock = DockStyle.None; c.Size = new Size(1100, 900); using (var b = new Bitmap(1100, 900)) c.DrawToBitmap(b, new Rectangle(0, 0, 1100, 900)); c.Dock = DockStyle.Fill; } catch (Exception e) { if (e is OutOfMemoryException) throw; bad.Add(p + " didn't paint: " + e.Message); continue; }
                string say = AgainSays(p).Split('|')[0]; if (!words.Contains(say) && !((p == "outages" || p == "link") && say == "")) bad.Add(p + ": \"" + say + "\"");
            }
            if (TabOf("passport") != "passport" || SecOf("passport") != "myapps") bad.Add("Passport has no tab of its own"); HomeRun(); if (Cfg.SetupDone && AgainSays("overview") == "") bad.Add("Home has no Run all checks"); return string.Join("; ", bad);
        }
        // the self-test: what the open row would say for a page
        internal string AgainSays(string page) { AgainAt a; return again.TryGetValue(page, out a) ? a.Text + (a.Do == null ? "|busy" : "") : ""; }
    }
}
