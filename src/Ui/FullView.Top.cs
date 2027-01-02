// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== the top line (Adeeb, 14 Nov: "crowded - simplify")
    // 23 Nov polish: logo · your view · search · theme · ⋯ · Back to corner. The ⋯ menu holds your phone, the companion,
    // the language, Details, the layout, points and About; it closes on a click anywhere else, on Esc, or when the
    // window loses focus. Settings is in the ⋯ menu (and at the foot of the side bar).
    sealed partial class FullView
    {
        PillButton askBtn;   /* the top bar's Ask (pilot branch) */
        bool placingTop;   /* a button given its new width here asks for the line to be placed again: once is enough */
        void PlaceTop()
        {
            if (header == null || backBtn == null || placingTop) return;
            placingTop = true; try { PlaceTop0(); } finally { placingTop = false; }
        }
        void PlaceTop0()
        {
            SyncHeads(); viewBtn.Visible = true; themeSw.Visible = !SideLook; if (langBtn != null && SideLook) langBtn.Visible = false;   /* 25 Dec: beside the side bar the language and dark mode are in the ⋯ menu. 26 Dec (Adeeb: "where did my view selection go", "put it back where it was"): the view is at the top again */
            if (SideLook) { PlaceSide(); return; }
            Func<Control, int> my = c => (header.Height - c.Height) / 2;
            gearBtn.Visible = false;   /* 24 Nov: no gear in either layout - Settings is in the ⋯ menu (it sat over the logo in Classic) */
            // hidden for good, whatever Visible reads: it reads false while the window is still opening, so "if (x.Visible) x.Visible = false"
            // never ran and the buttons showed up later at their first position, over the logo (24 Nov, Adeeb's screenshot)
            if (linkBtn != null) linkBtn.Visible = false;   /* Your phone: in the ⋯ menu and the side bar */
            // 2 Dec (Windows test, French at 1000 px: "Mon installation" sat over "Français (Canada)"): the whole line is planned from
            // measured widths before anything moves - the search shrinks, then becomes its icon, then the language shows its code,
            // then the search goes, and only then is the view's name cut. Nothing overlaps (self-test "top line fits").
            bool rs = restartBtn != null && restartShown;
            var p = TopPlan(header.Width, LogoEnd(), backBtn.Width, dotsBtn.Width, themeSw.Width, langBtn != null ? langBtn.FullWidth : 0, langBtn != null ? langBtn.ShortWidth : 0, viewBtn.NaturalWidth, ViewButton.MinWidth(), rs ? restartBtn.Width : 0);
            backBtn.Location = new Point(p[0], my(backBtn)); dotsBtn.Location = new Point(p[1], my(dotsBtn)); themeSw.Location = new Point(p[2], my(themeSw));
            /* 1.1.6 (Adeeb): the language is always in sight at the top - a wrong pick is one click from undone (its code when the line is full) */
            if (langBtn != null) { langBtn.Short = p[4] != langBtn.FullWidth; langBtn.Location = new Point(p[3], my(langBtn)); langBtn.Visible = true; }
            // a narrow window: the view button gives up its word "View" before Ask goes
            int askEnd = p[3] - Sc(10), askShort = askBtn == null || !Cfg.AskOn ? 0 : askBtn.Width - (askEnd - (rs && p[7] >= 0 ? p[7] + restartBtn.Width : p[5] + p[6]) - Sc(10));
            // (French and Arabic at 1000 px: that wasn't enough) - then its name is shortened, then the language shows its code, then the
            // View is its icon: Ask is the last to go
            Action<int> give = min => { int cut = Math.Min(askShort, p[6] - min); if (cut <= 0) return; p[6] -= cut; askShort -= cut; if (p[7] >= 0) p[7] -= cut; };
            give(viewBtn.NameWidth); give(Sc(104));
            if (askShort > 0 && langBtn != null && !langBtn.Short)
            {
                int won = langBtn.FullWidth - langBtn.ShortWidth;
                if (won > 0) { p[4] = langBtn.ShortWidth; p[3] += won; askShort -= won; langBtn.Short = true; langBtn.Location = new Point(p[3], my(langBtn)); }
            }
            give(Sc(44));
            if (viewBtn.Width != p[6]) viewBtn.Width = p[6];
            viewBtn.Location = new Point(p[5], my(viewBtn));
            if (rs) { restartBtn.Visible = p[7] >= 0; if (p[7] >= 0) restartBtn.Location = new Point(p[7], my(restartBtn)); }
            headSearch.Visible = p[9] > 0;   /* the one search, in both layouts (the side bar's own box is gone); Ctrl+K opens it too */
            if (p[9] > 0) { headSearch.Size = new Size(p[9], Sc(36)); headSearch.Location = new Point(p[8], (header.Height - headSearch.Height) / 2); }
            // Ask keeps its place beside the language: the search box gives way first, to its icon, then altogether (Ctrl+K still
            // opens it) - in a narrow window Ask used to vanish with it. bug-hunt ML-78: a usable box down to 140 px
            if (askBtn != null)
            {
                int right = langBtn != null ? p[3] - Sc(10) : p[2] - Sc(10), left = (rs && p[7] >= 0 ? p[7] + restartBtn.Width : p[5] + p[6]) + Sc(10), room = right - left, aw = askBtn.Width;
                bool ask = Cfg.AskOn && room >= aw; askBtn.Visible = ask;
                if (ask)
                {
                    askBtn.Location = new Point(right - aw, my(askBtn));
                    int sr = Math.Min(Sc(300), room - aw - Sc(10)), sw2 = sr >= Sc(140) ? sr : sr >= Sc(36) ? Sc(36) : 0;
                    headSearch.Visible = sw2 > 0; if (sw2 > 0) { headSearch.Size = new Size(sw2, Sc(36)); headSearch.Location = new Point(right - aw - Sc(10) - sw2, my(headSearch)); }
                }
            }
            header.Invalidate();
        }
        // 25 Dec: the top line beside the side bar: the page's name, the view, a problem if there is one, the search, the menu, Back
        // to corner. The language and dark mode are in the menu (Adeeb: "too much clutter"). The Toolbox searches with its own box
        void PlaceSide()
        {
            Func<Control, int> my = c => (header.Height - c.Height) / 2; gearBtn.Visible = false; if (linkBtn != null) linkBtn.Visible = false;
            int gap = Sc(8), left = HeadEnd(), xr = header.Width - Sc(20); bool rs = restartBtn != null && restartShown, ask = askBtn != null && Cfg.AskOn;
            int must = backBtn.Width + dotsBtn.Width + (ask ? askBtn.Width + gap : 0) + (rs ? restartBtn.Width + gap : 0) + 2 * gap, room = xr - left - must;
            // the view: whole while a small search and a problem's words still fit, then without the word "View", then a cut name, then its icon
            int vw = Sc(44); foreach (int v in new[] { viewBtn.NaturalWidth, viewBtn.NameWidth, Sc(104) }) if (room - v - gap >= Sc(v == viewBtn.NaturalWidth ? 180 : 44)) { vw = v; break; }
            if (viewBtn.Width != vw) viewBtn.Width = vw; viewBtn.Location = new Point(left, my(viewBtn)); left += vw + gap; room -= vw + gap;
            int searchW = Math.Min(Sc(340), room - Sc(260));   /* 260: what a problem's words need beside it */
            if (searchW < Sc(140)) searchW = room >= Sc(36) ? Sc(36) : 0;
            if (rs && room < 0) rs = false; if (tab == "toolbox") searchW = 0;
            Action<Control, int> put = (c, w) => { if (c.Width != w) c.Width = w; xr -= w; c.Location = new Point(xr, my(c)); xr -= gap; };
            put(backBtn, backBtn.Width); put(dotsBtn, dotsBtn.Width);
            if (restartBtn != null) { restartBtn.Visible = rs; if (rs) put(restartBtn, restartBtn.Width); }
            if (askBtn != null) { askBtn.Visible = ask; if (ask) put(askBtn, askBtn.Width); }
            headSearch.Visible = searchW > 0; if (searchW > 0) { headSearch.Size = new Size(searchW, Sc(36)); put(headSearch, searchW); }
            header.Invalidate();
        }
        // a page's head above its own bar of boxes and buttons: the same tile and title as every other page
        readonly System.Collections.Generic.List<Control> headStrips = new System.Collections.Generic.List<Control>();
        void SyncHeads() { foreach (var h in headStrips) h.Visible = !SideLook; SyncTbPageHead(); }
        DB HeadStrip(string icon, string title)
        {
            var d = new DB { Name = "headStrip", Dock = DockStyle.Top, Height = Sc(54), BackColor = Theme.Page, Visible = !Kit.Said(title) }; headStrips.Add(d);
            d.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); Kit.Header(e.Graphics, 20 * S, 12 * S, d.ClientSize.Width - 40 * S, icon, title, "", "home"); };
            return d;
        }
        // self-test: the bar's buttons are one height, Ask stays down to a 1000 px window, nothing overlaps at any width ("" = fine)
        internal string TestTopBar()
        {
            var bs = new Control[] { viewBtn, askBtn, langBtn, dotsBtn, backBtn };
            foreach (var b in bs) if (Math.Abs(b.Height - viewBtn.Height) > 0) return b.AccessibleName + " is " + b.Height + " px high, View is " + viewBtn.Height;
            for (int wpx = 1900; wpx >= 1000; wpx -= 20)
            {
                Size = new Size(Sc(wpx), Sc(760));
                string o = TestTopOverlap(); if (o != "") return o + " at " + wpx;
                if (!askBtn.Visible) return "Ask is gone at " + wpx; if (!viewBtn.Visible) return "View is gone at " + wpx;
            }
            return "";
        }
        internal static int LogoEnd() { return Sc(18) + Sc(40) + (int)Math.Ceiling(Draw.Measure("AdeeboMeter", Draw.fBig, 0).Width) + Sc(16); }
        // the top line from measured widths. From the right: Back to corner, ⋯, the theme switch, the language; from the left: the
        // logo, the view, Restart (when shown); the search in between. Returns { back x, ⋯ x, theme x, language x, language width,
        // view x, view width, Restart x, search x, search width (0 = hidden) }.
        internal static int[] TopPlan(int width, int logoEnd, int backW, int dotsW, int themeW, int langFull, int langShort, int viewW, int viewMin, int restartW)
        {
            int xr = width - Sc(20) - backW, backX = xr; xr -= Sc(10) + dotsW; int dotsX = xr; xr -= Sc(10) + themeW; int themeX = xr; xr -= Sc(10);   /* one 10 px gap between every two */
            int gaps = langFull > 0 ? Sc(20) : Sc(10), rest = restartW > 0 ? restartW + Sc(10) : 0, free = xr - logoEnd - rest - gaps;
            int langW = langFull, vw = viewW, sw, r = free - viewW - langFull;
            if (r >= Sc(140)) sw = Math.Min(Sc(300), r);
            else if (r >= Sc(40)) sw = Sc(36);
            else
            {
                if (langFull > 0) langW = langShort; r = free - viewW - langW;
                if (r >= Sc(40)) sw = Sc(36);
                else { sw = 0; if (r < 0) vw = Math.Max(Math.Min(viewW, viewMin), viewW + r); }
            }
            // 2 Dec (self-test, 1024 px window in fr/es/bn/ar): with the view at its smallest the line still didn't fit and Restart sat
            // over the language. Last steps: Restart goes (a language switch already applies without it), then the view's name is
            // cut down to its icon. Restart x = -1: hidden
            int restartX = logoEnd + vw + Sc(10);
            if (rest > 0 && restartX + restartW > xr - langW - Sc(8)) restartX = -1;
            int over = logoEnd + vw + (restartX >= 0 ? rest : 0) + Sc(8) - (xr - langW);
            if (over > 0) vw = Math.Max(Sc(44), vw - over);
            int langX = xr - langW, searchRight = langFull > 0 ? langX - Sc(10) : xr;
            return new[] { backX, dotsX, themeX, langX, langW, logoEnd, vw, restartX, searchRight - sw, sw };
        }
        void SetDetails(bool on)
        {
            Cfg.Details = on; if (detailsBtn.On != on) detailsBtn.On = on; Cfg.Save();
            if (pathPanel != null) pathPanel.Height = PathHeight;
            Invalidate(true);   /* redraw hunt 13 Dec: queued, once - not a painted-now Refresh and then every control again */
        }

        // ---------- the ⋯ menu: a small card under the button
        DB topMenu; TopMenuFilter topFilter;
        void TopMenu()
        {
            if (topMenu != null && topMenu.Visible) { HideTopMenu(); return; }
            if (topMenu == null)
            {
                topMenu = new DB { Name = "topMenu", BackColor = Theme.Bg, Visible = false };
                topMenu.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintTopMenu(e.Graphics); }; Wire(topMenu);
                Controls.Add(topMenu);
                Deactivate += delegate { HideTopMenu(); };
            }
            int w = Sc(300), h = Sc((Cfg.Points ? 346 : 308) - (SideLook ? 38 : 0));   /* beside the side bar: one row fewer */
            var at = PointToClient(dotsBtn.Parent.PointToScreen(new Point(dotsBtn.Right, dotsBtn.Bottom)));
            topMenu.Bounds = new Rectangle(Math.Max(Sc(8), at.X - w + Sc(6)), at.Y + Sc(6), w, h);
            topMenu.BackColor = header.BackColor;
            topMenu.Visible = true; Reveal.Open(topMenu, false); topMenu.BringToFront(); topMenu.Focus(); topMenu.Invalidate();   /* hunters10 M-3 */
            dotsBtn.Selected = true;
            if (topFilter == null) topFilter = new TopMenuFilter(this);
            Application.AddMessageFilter(topFilter);
        }
        void HideTopMenu()
        {
            if (topMenu == null || !topMenu.Visible) return;
            topMenu.Visible = false; dotsBtn.Selected = tab == "about" || tab == "points";
            if (topFilter != null) Application.RemoveMessageFilter(topFilter);
        }
        // a click outside the menu (and not on its own button) closes it
        sealed class TopMenuFilter : IMessageFilter
        {
            readonly FullView v; public TopMenuFilter(FullView v) { this.v = v; }
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x201 && m.Msg != 0x204 && m.Msg != 0xA1) return false;   /* left / right button down, title bar */
                try
                {
                    if (v.IsDisposed || v.topMenu == null || !v.topMenu.Visible) return false;
                    var p = Control.MousePosition;
                    if (v.topMenu.RectangleToScreen(v.topMenu.ClientRectangle).Contains(p) || v.dotsBtn.RectangleToScreen(v.dotsBtn.ClientRectangle).Contains(p)) return false;
                    v.BeginInvoke((Action)v.HideTopMenu);
                }
                catch (InvalidOperationException) { }
                return false;
            }
        }
        void PaintTopMenu(Graphics g)
        {
            Begin(topMenu);
            var card = new RectangleF(1, 1, topMenu.Width - 3, topMenu.Height - 3);
            Theme.Fill(g, card, 14 * S, Theme.Card); Theme.Stroke(g, card, 14 * S, Theme.Line, 1);
            float x = 10 * S, y = 10 * S, w = card.Width - 20 * S, rh = 38 * S;
            Action<string, string, bool?, Action> row = (t, right, sw, a) =>
            {
                var r = new RectangleF(x, y, w, rh);
                if (r.Contains(topMenu.PointToClient(Control.MousePosition))) Theme.Fill(g, r, 9 * S, Theme.Soft);
                using (var b = new SolidBrush(Theme.Ink)) Draw.Str(g, t, Draw.fBodyB, b, r.X + 12 * S, r.Y + (rh - g.MeasureString(t, Draw.fBodyB).Height) / 2);
                if (sw.HasValue)
                {
                    var k = new RectangleF(r.Right - 46 * S, r.Y + (rh - 18 * S) / 2, 34 * S, 18 * S);
                    Theme.Fill(g, k, 9 * S, sw.Value ? Theme.Blue : Theme.Track);
                    using (var kb = new SolidBrush(Color.White)) g.FillEllipse(kb, sw.Value ? k.Right - 16 * S : k.X + 2 * S, k.Y + 2 * S, 14 * S, 14 * S);
                }
                else if (right != null) { var rs = g.MeasureString(right, Draw.fSmall); using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, right, Draw.fSmall, mb, r.Right - rs.Width - 12 * S, r.Y + (rh - rs.Height) / 2); }
                Act(topMenu, r, a); y += rh;
            };
            string phoneLabel; PhoneHub.StateOf(out phoneLabel);
            if (!SideLook) row(L.T("Your phone"), phoneLabel, null, delegate { HideTopMenu(); LinkClicked(); });
            row(L.T("Companion"), Voice.Serious ? L.T("Plain") : L.T(Lines.Persona == "none" ? Lines.MoodName(Lines.Mood) : Lines.PersonaName(Lines.Persona == "surprise" ? Lines.Today() : Lines.Persona)), null, delegate { HideTopMenu(); BuddySheet(); });
            row(L.T("Language"), NativeName(L.Code), null, delegate { HideTopMenu(); LangMenu(); });
            if (SideLook) row(L.T("Dark mode"), null, Theme.Dark, delegate { HideTopMenu(); Cfg.SetTheme(Theme.Dark ? 0 : 1); });   /* Your phone and Settings are in the side bar */
            else row(L.T("Settings"), null, null, delegate { HideTopMenu(); tab = "settings"; ShowTab(); SyncNav(); });
            using (var p = new Pen(Theme.Line2)) g.DrawLine(p, x + 6 * S, y + 6 * S, x + w - 6 * S, y + 6 * S); y += 12 * S;
            row(L.T("Sidebar layout"), null, Cfg.Layout == "sidebar", delegate { HideTopMenu(); SetLayout(Cfg.Layout == "sidebar" ? "classic" : "sidebar"); PlaceTop(); });
            using (var p = new Pen(Theme.Line2)) g.DrawLine(p, x + 6 * S, y + 6 * S, x + w - 6 * S, y + 6 * S); y += 12 * S;
            if (Cfg.Points) row(L.T("points"), Points.Me.Total.ToString(CultureInfo.CurrentCulture) + " · " + L.T(Points.Rank(Points.Me.Total)), null, delegate { HideTopMenu(); tab = "points"; ShowTab(); });
            row(L.T("About · Report a bug"), null, null, delegate { HideTopMenu(); tab = "about"; ShowTab(); });
            using (var m = new SolidBrush(Theme.Muted)) Draw.Str(g, L.T("Esc closes this menu"), Draw.fTiny, m, x + 12 * S, y + 8 * S);
        }
    }
}
