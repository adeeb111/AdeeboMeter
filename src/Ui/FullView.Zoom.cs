// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== zoom and the right-click menu (Adeeb, 14 Nov)
    // Zoom: 80-175 %, Ctrl + / Ctrl - / Ctrl 0, Ctrl + mouse wheel, or the right-click menu. The window is built again at
    // the new size on the same page (text stays sharp - it's drawn at that size, not stretched). The corner widget keeps
    // its own size. Right-click anywhere on a page: zoom, search, refresh, a picture of the window, report, settings.
    sealed partial class FullView
    {
        public static Action ReopenAsked; public static string StartTab;
        internal string CurrentTab { get { return tab; } }   /* a screen-scale rebuild opens on the same page (AppCtx.DpiTick) */
        // QA AM-CG-117-001 (28 Nov): a rebuild (zoom, screen scale) lost what was typed but not run - an address on Check, a search.
        // Every text box of the window is carried over by its field name; pages not built yet in the new window start empty, and
        // password boxes are never copied.
        public static Dictionary<string, string> StartDrafts;
        static TextBox BoxOf(object o) { var rb = o as RoundBox; var b = rb != null ? rb.Box : o as TextBox; return b == null || b.IsDisposed || b.UseSystemPasswordChar || b.PasswordChar != '\0' ? null : b; }
        // QA AM-CG-117-012 (29 Nov): the Toolbox's work came back as the tool index - the open tool, its boxes (a pool, filled by
        // position) and this session's results (each tool shows its last one when it opens) come along too.
        sealed class ToolKeep { public string Sel, Target; public string[] Boxes; public Dictionary<string, PrevRun> Last, Prev; }
        static ToolKeep startTool;
        // everything a rebuild carries: the boxes' text (returned), and the Toolbox's state (kept for the new window)
        internal Dictionary<string, string> Drafts()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var f in typeof(FullView).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic))
            { var b = BoxOf(f.GetValue(this)); if (b != null && b.TextLength > 0) d[f.Name] = b.Text; }
            startTool = new ToolKeep { Sel = toolboxPage != null && !tbHome ? tbSel : null, Target = tbTarget, Last = tbLast, Prev = tbPrev,
                Boxes = tbPool.Select(rb => rb != null && tbBoxes.Contains(rb) && BoxOf(rb) != null ? rb.Box.Text : null).ToArray() };   /* a calculator's boxes are hidden under its form - carried too */
            return d;
        }
        // the self-test's view of it: the open tool and what its boxes hold
        internal void TestTypeInTool(string id, string text) { ShowTool(id, false); var b = tbBoxes.FirstOrDefault(x => x != null); if (b != null) b.Box.Text = text; }
        internal string TestToolState() { return (toolboxPage != null && !tbHome ? tbSel : "-") + " " + string.Concat(tbBoxes.Select(b => b == null ? "[-]" : "[" + b.Box.Text + "]")); }
        void PutDrafts()
        {
            var d = StartDrafts; StartDrafts = null; var ts = startTool; startTool = null; if (d == null) return;
            foreach (var kv in d)
            {
                var f = typeof(FullView).GetField(kv.Key, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var b = f == null ? null : BoxOf(f.GetValue(this));
                if (b != null && b.TextLength == 0) { b.Text = kv.Value; b.SelectionStart = b.TextLength; }
            }
            if (ts == null) return;
            foreach (var kv in ts.Last) tbLast[kv.Key] = kv.Value;
            foreach (var kv in ts.Prev) tbPrev[kv.Key] = kv.Value;
            if (tbTarget == "") tbTarget = ts.Target ?? "";
            if (ts.Sel == null || tab != "toolbox") return;
            SelectTool(ts.Sel);   /* shows its last result from tbLast */
            for (int i = 0; i < tbPool.Length && i < ts.Boxes.Length; i++)
                if (ts.Boxes[i] != null && tbPool[i] != null && tbBoxes.Contains(tbPool[i]) && BoxOf(tbPool[i]) != null) tbPool[i].Box.Text = ts.Boxes[i];
            if (calcNow != null) { ReadBoxes(); CalcNow(); }   /* a calculator: its form from the boxes, and the answer again (arithmetic only) */
        }
        internal static readonly int[] Zooms = { 80, 90, 100, 110, 125, 150, 175 };
        void ZoomBy(int dir)
        {
            // bug-hunt L-178: a size between the steps (120 from an imported file) moves to the next step in that direction, not to 100
            int z = Cfg.Zoom, i = Array.IndexOf(Zooms, z);
            if (i >= 0) ZoomTo(Zooms[Math.Max(0, Math.Min(Zooms.Length - 1, i + dir))]);
            else ZoomTo(dir > 0 ? Zooms.Where(s => s > z).DefaultIfEmpty(Zooms.Last()).First() : Zooms.Where(s => s < z).DefaultIfEmpty(Zooms[0]).Last());
        }
        bool zoomPending;
        void ZoomTo(int z)
        {
            if (z == Cfg.Zoom || ReopenAsked == null) return;
            Cfg.Zoom = z; Cfg.Save(); StartTab = tab;
            Program.Log("zoom " + z + "%");
            if (zoomPending) return; zoomPending = true;   /* review 1.1.6 U4 #7: one rebuild for a burst of steps - it opens at the latest Cfg.Zoom */
            var a = ReopenAsked; BeginInvoke(a);   /* after this click is done: the window closes and comes back at the new size */
        }
        // Settings > Text: the fonts are made again, then the window opens again in them (buttons keep the font they were made with)
        void SetTextFont(string f)
        {
            if (f == Cfg.TextFont) return;
            Cfg.TextFont = f; Cfg.Save(); Draw.UseLanguageFonts(); Program.Log("text font " + f);
            if (ReopenAsked == null) { Invalidate(true); return; }
            StartTab = tab; if (zoomPending) return; zoomPending = true; var a = ReopenAsked; BeginInvoke(a);
        }
        bool IsPopup(Control c) { return c == viewSheet || c == topMenu || c == buddySheet || c == pageMenu || c == langSheet; }   /* T78-3: the language sheet too */

        // ---------- the right-click menu: a small card at the mouse
        DB pageMenu; PopFilter pageFilter; readonly List<string[]> pageItems = new List<string[]>(); readonly List<Action> pageActs = new List<Action>();
        internal void TouchZoom(int d) { ZoomBy(d); }   /* a pinch (Touch.cs) */
        void PageMenu(Control on, Point at)
        {
            pageItems.Clear(); pageActs.Clear();
            Action<string, string, Action> add = (t, k, a) => { pageItems.Add(new[] { t, k }); pageActs.Add(a); };
            add(L.T("Zoom in"), "Ctrl +", () => ZoomBy(1));
            add(L.T("Zoom out"), "Ctrl -", () => ZoomBy(-1));
            add(L.T("Actual size") + (Cfg.Zoom != 100 ? "  (" + L.T("now") + " " + Cfg.Zoom + "%)" : ""), "Ctrl 0", () => ZoomTo(100));   /* bug-hunt L-177: "now 125%" - the size you're at, not what this item gives */
            add("-", "", null);
            add(L.T("Search"), "Ctrl K", OpenPalette);
            add(L.T("Refresh readings"), "", () => { if (M != null) M.Nudge(); RefreshConns(true); Invalidate(true); });
            add(L.T("Save a picture of this window"), "", SaveWindowPicture);
            add("-", "", null);
            add(L.T("Report a bug"), "", () => ReportDialog("bug", ""));
            add(L.T("Settings"), "", () => { tab = "settings"; ShowTab(); });
            if (pageMenu == null)
            {
                pageMenu = new DB { Name = "pageMenu", Visible = false };
                pageMenu.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintPageMenu(e.Graphics); }; Wire(pageMenu);
                // redraw hunt 13 Dec: the menu redraws when the row under the mouse changes, not on every move
                pageMenu.MouseMove += delegate(object s, MouseEventArgs e) { int hi = e.X >= 8 * S && e.X < pageMenu.Width - 8 * S ? PageMenuRow(e.Y) : -1;   /* 19 Dec (H3-21): the row's own width, as the paint highlights */ if (hi != pageMenuHover) { pageMenuHover = hi; pageMenu.Invalidate(); } };
                pageMenu.MouseLeave += delegate { if (pageMenuHover != -1) { pageMenuHover = -1; pageMenu.Invalidate(); } };
                Controls.Add(pageMenu); Deactivate += delegate { HidePageMenu(); };
            }
            int w = Sc(270), h = Sc(16); foreach (var it in pageItems) h += it[0] == "-" ? Sc(11) : Sc(34);
            var p = PointToClient(on.PointToScreen(at));
            pageMenu.Bounds = new Rectangle(Math.Max(0, Math.Min(p.X, ClientSize.Width - w - Sc(6))), Math.Max(0, Math.Min(p.Y, ClientSize.Height - h - Sc(6))), w, h);
            pageMenu.BackColor = header.BackColor; pageMenu.Visible = true; Reveal.Open(pageMenu, false); pageMenu.BringToFront(); pageMenu.Focus(); pageMenu.Invalidate();   /* hunters10 M-3 */
            if (pageFilter == null) pageFilter = new PopFilter(this, () => pageMenu, () => Rectangle.Empty, HidePageMenu);
            Application.RemoveMessageFilter(pageFilter); Application.AddMessageFilter(pageFilter);   /* 19 Dec (T76-4): a second right-click doesn't stack a second filter */
        }
        void HidePageMenu() { if (pageMenu == null || !pageMenu.Visible) return; pageMenu.Visible = false; if (pageFilter != null) Application.RemoveMessageFilter(pageFilter); }
        int pageMenuHover = -1;
        // the menu's row at this height (the paint's own steps: 8 px in, 34 a row, 11 a divider); -1: none
        int PageMenuRow(int my)
        {
            float y = 8 * S;
            for (int i = 0; i < pageItems.Count; i++) { float h = pageItems[i][0] == "-" ? 11 * S : 34 * S; if (my >= y && my < y + h) return pageItems[i][0] == "-" ? -1 : i; y += h; }
            return -1;
        }
        void PaintPageMenu(Graphics g)
        {
            Begin(pageMenu);
            var card = new RectangleF(1, 1, pageMenu.Width - 3, pageMenu.Height - 3);
            Theme.Fill(g, card, 12 * S, Theme.Card); Theme.Stroke(g, card, 12 * S, Theme.Line, 1);
            float x = 8 * S, y = 8 * S, w = card.Width - 16 * S; var mouse = pageMenu.PointToClient(Control.MousePosition);
            for (int i = 0; i < pageItems.Count; i++)
            {
                if (pageItems[i][0] == "-") { using (var p = new Pen(Theme.Line2)) g.DrawLine(p, x + 6 * S, y + 5 * S, x + w - 6 * S, y + 5 * S); y += 11 * S; continue; }
                var r = new RectangleF(x, y, w, 34 * S);
                if (r.Contains(mouse)) Theme.Fill(g, r, 8 * S, Theme.Soft);
                using (var b = new SolidBrush(Theme.Ink)) Draw.Str(g, pageItems[i][0], Draw.fBody, b, r.X + 10 * S, r.Y + (34 * S - g.MeasureString(pageItems[i][0], Draw.fBody).Height) / 2);
                if (pageItems[i][1] != "") { var ks = g.MeasureString(pageItems[i][1], Draw.fSmall); using (var m = new SolidBrush(Theme.Muted)) Draw.Str(g, pageItems[i][1], Draw.fSmall, m, r.Right - ks.Width - 10 * S, r.Y + (34 * S - ks.Height) / 2); }
                var a = pageActs[i]; Act(pageMenu, r, delegate { HidePageMenu(); a(); });
                y += 34 * S;
            }
        }
        // a picture of the window (to show someone, or attach to a provider chat): saved in Pictures\AdeeboMeter
        void SaveWindowPicture()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "AdeeboMeter"); Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "AdeeboMeter " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".png");
                using (var bmp = new Bitmap(ClientSize.Width, ClientSize.Height)) { DrawToBitmap(bmp, new Rectangle(Point.Empty, ClientSize)); bmp.Save(file, ImageFormat.Png); }
                pointsFlash = L.T("Saved to Pictures\\AdeeboMeter"); pointsFlashUntil = DateTime.Now.AddSeconds(6); SyncPointsBtn();
                try { Program.Explorer("/select,\"" + file + "\""); } catch (System.ComponentModel.Win32Exception) { }
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.Runtime.InteropServices.ExternalException || e is ArgumentException)) throw; Program.Log("window picture: " + e.Message); }
        }
    }
}
