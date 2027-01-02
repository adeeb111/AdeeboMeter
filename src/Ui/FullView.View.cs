// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== the View button and its sheet (Views.cs)
    // A sheet of coloured cards over the page - each view with what it shows, how hard it watches and what sits in the
    // corner. Picking one shows "Switching to ..." with a line from the buddy, applies everything in one layout pass and
    // fades back; anything that goes wrong puts the old view back - a switch never crashes the app.
    sealed partial class FullView
    {
        DB viewSheet; string switchingTo, switchLine; bool switchFailed; System.Windows.Forms.Timer switchTimer;
        // each view's colour and icon: the group it's for (combinations get both colours)
        static readonly Dictionary<string, string[]> ViewLook = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "everyday", new[] { "home", "", "home" } }, { "gamer", new[] { "gamer", "", "game" } }, { "streamer", new[] { "stream", "", "app" } },
            { "trader", new[] { "trade", "", "traffic" } }, { "engineer", new[] { "toolbox", "", "settings" } }, { "everything", new[] { "learn", "", "layout" } },
            { "play-watch", new[] { "gamer", "stream", "game" } }, { "play-trade", new[] { "gamer", "trade", "game" } }, { "watch-trade", new[] { "stream", "trade", "app" } }, { "ai", new[] { "ai", "", "ai" } }, { "sports", new[] { "sports", "", "star" } }   /* T94-2: the Sports view's own colour and icon (as its page) */
        };
        static string[] LookOf(string id) { string[] l; return ViewLook.TryGetValue(id, out l) ? l : new[] { "mine", "", "mood" }; }
        void SyncViewBtn() { var l = LookOf(Cfg.View); viewBtn.Set(Cfg.View == "" ? L.T("My setup") : Views.NameOf(Cfg.View), l[0], l[1] == "" ? l[0] : l[1], l[2]); }

        void ViewMenu()
        {
            if (viewSheet != null && viewSheet.Visible && switchingTo == null) { HideViewSheet(); return; }
            Views.EnsureStarted();
            if (viewSheet == null)
            {
                viewSheet = new DB { Name = "viewSheet", BackColor = Theme.Bg, AutoScroll = true, Visible = false };
                viewSheet.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintViewSheet(e.Graphics); }; Wire(viewSheet);
                Controls.Add(viewSheet);
                Resize += delegate { if (viewSheet.Visible) viewSheet.Bounds = new Rectangle(0, header.Bottom, ClientSize.Width, Math.Max(Sc(200), ClientSize.Height - header.Bottom)); };
            }
            switchingTo = null; SetTipKey(null);   /* Review-2: the View button's tooltip stayed over the Gamer card */
            viewSheet.BackColor = Theme.Bg;
            viewSheet.Bounds = new Rectangle(0, header.Bottom, ClientSize.Width, Math.Max(Sc(200), ClientSize.Height - header.Bottom));
            viewSheet.AutoScrollPosition = Point.Empty; viewSheet.Visible = true; viewSheet.BringToFront(); viewSheet.Focus(); viewSheet.Invalidate();
            viewBtn.Selected = true;
        }
        void HideViewSheet() { if (viewSheet != null) viewSheet.Visible = false; viewBtn.Selected = false; SetTipKey(null); }

        void PaintViewSheet(Graphics g)
        {
            Begin(viewSheet);
            g.TranslateTransform(viewSheet.AutoScrollPosition.X, viewSheet.AutoScrollPosition.Y);
            float W = viewSheet.ClientSize.Width, w = Math.Min(W - 48 * S, 1080 * S), x = (W - w) / 2, y = 26 * S;
            Act(viewSheet, new RectangleF(0, 0, W, Math.Max(viewSheet.ClientSize.Height, 4000 * S)), delegate { if (switchingTo == null) HideViewSheet(); });   /* outside the cards: close */
            if (switchingTo != null) { PaintSwitching(g, x, w); Need(viewSheet, 10); return; }   /* no scroll bar behind the switching card */
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var muted = new SolidBrush(Theme.Muted))
            {
                Draw.Str(g, L.T("Choose your view"), Draw.fTitle, ink, x, y);
                if (viewNote != "") using (var nb = new SolidBrush(Theme.LvText(1))) Draw.Str(g, viewNote, Draw.fSmall, nb, x + g.MeasureString(L.T("Choose your view"), Draw.fTitle).Width + 16 * S, y + 10 * S);
                string cl = L.T("Close"); var cs = g.MeasureString(cl, Draw.fBodyB); var cr = new RectangleF(x + w - cs.Width, y + 4 * S, cs.Width, cs.Height);
                Draw.Str(g, cl, Draw.fBodyB, sub, cr.X, cr.Y); ActNamed(viewSheet, cr, HideViewSheet, cl);
                y += 36 * S;
                Draw.Str(g, L.T("One click changes the pages, how hard it watches and what sits in the corner. Each view keeps your own changes. Learn is in every view."), Draw.fBody, sub, new RectangleF(x, y, w, 40 * S)); y += 40 * S;
                var all = Views.All(); all = all.Where(v => !Views.IsBuiltIn(v[0])).Concat(all.Where(v => Views.IsBuiltIn(v[0]))).ToList(); int cols = w > 980 * S ? 3 : w > 640 * S ? 2 : 1; float gap = 14 * S, cw = (w - (cols - 1) * gap) / cols, ch = 250 * S;
                for (int i = 0; i < all.Count; i++)
                {
                    var v = all[i]; var r = new RectangleF(x + (i % cols) * (cw + gap), y + (i / cols) * (ch + gap), cw, ch);
                    PaintViewCard(g, v, r);
                    string id = v[0]; ActNamed(viewSheet, r, delegate { StartSwitch(id); }, Views.NameOf(id));
                }
                y += ((all.Count + cols - 1) / cols) * (ch + gap) + 6 * S;
                // make one / put back / remove / pages one by one
                float bx = x;
                Action<string, string, Action> pill = (t, acc, a) =>
                {
                    var ts = g.MeasureString(t, Draw.fBodyB); var pr = new RectangleF(bx, y, ts.Width + 32 * S, 38 * S);
                    Theme.Fill(g, pr, Kit.RBtn * S, acc == null ? Theme.Card : Kit.Soft(acc)); Areas.Tint(g, pr, Kit.RBtn * S, Theme.Ink); Theme.Stroke(g, pr, Kit.RBtn * S, acc == null ? Theme.Line : Kit.Accent(acc), 1);
                    using (var b = new SolidBrush(acc == null ? Theme.Ink : Kit.Ink(acc))) Draw.Str(g, t, Draw.fBodyB, b, pr.X + 16 * S, pr.Y + (38 * S - ts.Height) / 2);
                    ActNamed(viewSheet, pr, a, t); bx = pr.Right + 10 * S;
                };
                pill(L.T("+ Make a view from what I have now"), "mine", MakeView);
                string cur = Cfg.View;
                if (Views.IsBuiltIn(cur)) pill(L.T("Put ") + Views.NameOf(cur) + L.T(" back as it starts"), null, delegate { RunSwitch(cur, true); });
                else if (cur != "") pill(L.T("Remove ") + "\"" + Views.NameOf(cur) + "\"", null, delegate
                {
                    string kept = Views.Line(), nm = Views.NameOf(cur); Views.Delete(cur); Cfg.Save(); AfterView(); viewSheet.Invalidate();
                    OfferUndo(string.Format(System.Globalization.CultureInfo.CurrentCulture, L.T("{0} is removed."), nm), delegate { Views.Load(kept); Views.Switch(cur); Cfg.Save(); AfterView(); if (viewSheet != null) viewSheet.Invalidate(); });
                });
                pill(L.T("Pages one by one ›"), null, delegate { HideViewSheet(); tab = "settings"; setSec = "Navigation"; ShowTab(); });
                y += 60 * S;
            }
            Need(viewSheet, y);
        }
        static void PaintViewCard(Graphics g, string[] v, RectangleF r)
        {
            string id = v[0]; bool cur = id == Cfg.View; var look = LookOf(id); string a1 = look[0], a2 = look[1] == "" ? look[0] : look[1];
            Kit.Card(g, r, a1, cur);
            // the colour band along the top (two halves for a combination)
            using (var clip = Theme.Round(r, 16 * S))
            {
                var st = g.Save(); g.SetClip(clip);
                using (var b1 = new SolidBrush(Kit.Accent(a1))) g.FillRectangle(b1, r.X, r.Y, r.Width / 2 + 1, 6 * S);
                using (var b2 = new SolidBrush(Kit.Accent(a2))) g.FillRectangle(b2, r.X + r.Width / 2, r.Y, r.Width / 2, 6 * S);
                g.Restore(st);
            }
            if (cur) Theme.Stroke(g, r, 16 * S, Kit.Accent(a1), 2.5f * S);
            float cx = r.X + 18 * S, cy = r.Y + 22 * S;
            var ic = new RectangleF(cx, cy, 38 * S, 38 * S); Theme.Fill(g, ic, 12 * S, Kit.Soft(a1)); Kit.Icon(g, look[2], new RectangleF(ic.X + 9 * S, ic.Y + 9 * S, 20 * S, 20 * S), Kit.Accent(a1));
            using (var ink = new SolidBrush(Theme.Ink)) Draw.Str(g, L.T(v[1]), Draw.fHead, ink, cx + 50 * S, cy + 1 * S);
            using (var sb = new SolidBrush(Theme.Sub)) using (var nf = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                Draw.Str(g, L.T(v[2]), Draw.fSmall, sb, new RectangleF(cx + 50 * S, cy + 24 * S, r.Right - cx - 68 * S, 34 * S), nf);   /* two lines at most */
            if (cur)
            {
                string t = Kit.Sent("IN USE"); var ts = g.MeasureString(t, Draw.fTiny); var tr = new RectangleF(r.Right - ts.Width - 30 * S, r.Y + 16 * S, ts.Width + 14 * S, 20 * S);
                Theme.Fill(g, tr, 10 * S, Kit.Accent(a1)); using (var tb = new SolidBrush(Theme.OnBlue)) Draw.Str(g, t, Draw.fTiny, tb, tr.X + 7 * S, tr.Y + (20 * S - ts.Height) / 2);
            }
            // the points: pages, pace, corner
            var stt = ViewStateOf(id); cy += 66 * S;
            var pts = ViewPoints(stt);
            // Review-2: label above value, the value gets two lines before it's cut - no more "Pages: Home, Gam..."
            float lh = Draw.fSmall.GetHeight(g);
            using (var nf = new StringFormat { FormatFlags = StringFormatFlags.LineLimit, Trimming = StringTrimming.EllipsisWord })
                for (int i = 0; i < pts.Length; i++)
                {
                    using (var db = new SolidBrush(Kit.Accent(i == 1 ? a2 : a1))) g.FillEllipse(db, cx + 2 * S, cy + 5 * S, 7 * S, 7 * S);
                    using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, pts[i][0].TrimEnd(' ', ':'), Draw.fTiny, mb, cx + 16 * S, cy);
                    cy += Draw.fTiny.GetHeight(g) + 1 * S;
                    var vr = new RectangleF(cx + 16 * S, cy, r.Right - cx - 34 * S, 2 * lh + 1); float vh = Math.Min(vr.Height, g.MeasureString(pts[i][1], Draw.fSmall, (int)vr.Width).Height);
                    using (var sb = new SolidBrush(Theme.Ink)) Draw.Str(g, pts[i][1], Draw.fSmall, sb, vr, nf);
                    cy += vh + 6 * S;
                }
        }
        static Views.State ViewStateOf(string id)
        {
            if (id == Cfg.View) return Views.Current();
            var kept = Views.KeptState(id); return kept ?? Views.Default(id) ?? Views.Current();
        }
        // "Pages: Home, Gaming, Trading" · "Checks: Gamer pace" · "Corner: ping"
        static string[][] ViewPoints(Views.State s)
        {
            // Review-2: the pages in the bar, as the sidebar shows them - not a guess from what's hidden
            var pages = (s.Nav ?? "").Split(',').Where(p => p != "").Select(p => L.T(NavName(p))).ToList();
            if (pages.Count == 0)   /* a view that leaves the bar as it is: Home, its activity pages, Learn */
            {
                pages.Add(L.T("Home"));
                foreach (var p in new[] { new[] { "gamer", "Gaming" }, new[] { "stream", "Streaming" }, new[] { "trade", "Trading" } }) if (!("," + s.Hidden + ",").Contains("," + p[0] + ",")) pages.Add(L.T(p[1]));
                pages.Add(L.T("Learn"));
            }
            if (s.Mode == "pro") pages.Add(L.T("every tool"));
            string pace = s.Preset == "penny" ? L.T("Penny - the lightest touch") : s.Preset == "gamer" ? L.T("Gamer - game servers every ") + s.GameBg + " s" : s.Preset == "custom" ? L.T("your own mix") : L.T("Balanced - trouble seen in seconds");
            string corner = s.Widget == "gamer" ? L.T("ping to your game") : s.Widget == "engineer" ? L.T("the engineer's card") : s.Widget == "speed" ? L.T("speeds") : s.Widget == "speedstatus" ? L.T("speed + status") : s.Widget == "speedapps" ? L.T("speeds and busy apps") : s.Widget == "calls" ? L.T("call quality") : s.Widget == "everyday" ? L.T("the everyday card") : s.Widget == "markets" ? L.T("Markets") : s.Widget == "sports" ? L.T("Sports") : s.Widget == "data" ? L.T("Data use") : s.Widget == "weather" ? L.T("Weather") : s.Widget == "mine" ? L.T("My widget") : L.T("game ping while a game you added is open, call quality in a call, else speed + status");
            return new[] { new[] { L.T("Featured pages: "), string.Join(", ", pages) }, new[] { L.T("Background checks: "), pace + (s.Details ? " · Details on" : "") }, new[] { L.T("Corner widget: "), corner } };
        }

        // ---------- the switch: a short "switching" screen with a line from the buddy, then everything in one pass
        void StartSwitch(string id) { if (id == Cfg.View) { HideViewSheet(); return; } RunSwitch(id, false); }
        void RunSwitch(string id, bool reset)
        {
            if (switchingTo != null) return;   /* one at a time */
            switchingTo = id; switchFailed = false; SetTipKey(null);
            string name = Views.NameOf(id);
            try { switchLine = Lines.Steady("view.switch", name) ?? ""; } catch (Exception e) { if (e is OutOfMemoryException) throw; switchLine = ""; }
            viewSheet.AutoScrollPosition = Point.Empty; viewSheet.Invalidate(); viewSheet.Update();   /* the "switching" screen shows before the work starts */
            BeginInvoke((Action)delegate
            {
                var before = Views.Current(); string beforeId = Cfg.View, err = null;
                try
                {
                    SuspendLayout();
                    try { if (reset) Views.Reset(id); else Views.Switch(id); Cfg.Save(); AfterView(); }
                    finally { ResumeLayout(true); }
                }
                catch (Exception e)
                {
                    if (e is OutOfMemoryException) throw;
                    // anything odd: the old view comes back, and the app carries on
                    Program.Log("view switch to " + id + ": " + e.GetType().Name + " " + e.Message); err = e.Message;
                    try { Cfg.View = beforeId; Views.Put(before); Policy.Apply(); Cfg.Save(); AfterView(); } catch (Exception e2) { if (e2 is OutOfMemoryException) throw; Program.Log("view restore: " + e2.Message); }
                }
                // motion review (23 Nov): a switch that worked closes the card at once - no minimum wait, the card only stood
                // in for the time the work took. A switch that failed keeps its line up long enough to read, without repainting.
                if (err == null) { switchingTo = null; HideViewSheet(); return; }
                switchFailed = true; switchLine = L.T("That didn't switch cleanly - your previous view is back, nothing lost."); viewSheet.Invalidate();
                if (switchTimer == null) { switchTimer = new System.Windows.Forms.Timer { Interval = 2500 }; switchTimer.Tick += delegate { SwitchTick(); }; }
                switchTimer.Stop(); switchTimer.Start();
            });
        }
        void SwitchTick()
        {
            switchTimer.Stop(); switchingTo = null; HideViewSheet();
        }
        void PaintSwitching(Graphics g, float x, float w)
        {
            var look = LookOf(switchingTo); float H = viewSheet.ClientSize.Height;
            var card = new RectangleF(x + (w - Math.Min(w, 560 * S)) / 2, Math.Max(30 * S, H / 2 - 110 * S), Math.Min(w, 560 * S), 200 * S);
            Kit.Card(g, card, look[0], true);
            var ic = new RectangleF(card.X + 26 * S, card.Y + 30 * S, 48 * S, 48 * S); Theme.Fill(g, ic, 14 * S, Kit.Soft(look[0])); Kit.Icon(g, look[2], new RectangleF(ic.X + 12 * S, ic.Y + 12 * S, 24 * S, 24 * S), Kit.Accent(look[0]));
            using (var ink = new SolidBrush(Theme.Ink)) Draw.Str(g, L.T("Switching to ") + Views.NameOf(switchingTo) + "...", Draw.fTitle, ink, ic.Right + 18 * S, ic.Y + 8 * S);
            if (!string.IsNullOrEmpty(switchLine)) using (var sb = new SolidBrush(Theme.Sub)) Draw.Str(g, switchLine, Draw.fBody, sb, new RectangleF(card.X + 26 * S, card.Y + 100 * S, card.Width - 52 * S, 46 * S));
            // the bar says "working" while the switch runs; once it failed, the line is the message and the bar goes. It is painted
            // once and stays still on purpose: the switch runs on the window thread, so nothing could move it (QA 29 Nov CORE-L7)
            if (switchFailed) return;
            float t = 0; var track = new RectangleF(card.X + 26 * S, card.Bottom - 30 * S, card.Width - 52 * S, 5 * S);
            Theme.Fill(g, track, 2.5f * S, Theme.Track);
            Theme.Fill(g, new RectangleF(track.X + (track.Width * 0.7f) * t, track.Y, track.Width * 0.3f, track.Height), 2.5f * S, Kit.Accent(look[1] == "" ? look[0] : look[1]));
        }

        string viewNote = "";
        void MakeView()
        {
            string n = Ask(L.T("A name for this view (what's on now: pages, pace, widget)"), ""); if (string.IsNullOrWhiteSpace(n)) return;
            if (Views.Make(n) == null)
            {   /* 19 Dec (T8-12): said, never a silent dead end */
                viewNote = Views.Clean(n) == "" ? L.T("That name has no letters or numbers left - try another.") : L.T("You have 12 views - remove one to make another.");
                if (viewSheet != null) viewSheet.Invalidate(); return;
            }
            viewNote = ""; Cfg.Save(); AfterView(); if (viewSheet != null) viewSheet.Invalidate();
        }
        // after a switch: tabs, pages, the Details switch, the pace and the widget all follow
        void AfterView()
        {
            SyncViewBtn();
            ApplyLayout(); ApplyMode();   /* the bar is rebuilt first, then Simple's filter */
            if (detailsBtn.On != Cfg.Details) { detailsBtn.On = Cfg.Details; if (pathPanel != null) pathPanel.Height = PathHeight; }
            if (M != null) M.Nudge();
            string sec = SecOf(tab); if (sec == "stream") { BuildSubTabs(sec); if (!PageOn(tab)) { tab = "sumstream"; ShowTab(); } } if (sec != "" && Cfg.NavOff(sec)) { tab = "overview"; ShowTab(); }
            Invalidate(true);
        }
        // from Settings › View: the same switching screen as the button
        void SwitchView(string id)
        {
            if (id == Cfg.View || Views.Default(id) == null && Views.KeptState(id) == null) return;
            if (viewSheet == null || !viewSheet.Visible) ViewMenu();
            RunSwitch(id, false);
        }
    }

    // the View button: the view's colours (both for a combination), its icon, "VIEW" over its name, and a chevron
    sealed class ViewButton : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() { return new PressAccess(this, () => OnClick(EventArgs.Empty)); }
        string name = "", a1 = "home", a2 = "home", icon = "home"; bool sel; readonly Feel feel; readonly Ease turn;
        public bool Selected { get { return sel; } set { if (sel != value) { sel = value; turn.Go(value ? 1 : 0, Motion.Menu, true); Invalidate(); } } }
        public ViewButton()
        {
            feel = new Feel(this); turn = new Ease(this, "turn", Invalidate);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.ButtonDropDown;
        }
        public void Set(string n, string acc1, string acc2, string ic)
        {
            name = n ?? ""; a1 = acc1; a2 = acc2; icon = ic; AccessibleName = L.T("View: ") + name;
            NaturalWidth = WidthFor(name, Font); Width = NaturalWidth; Height = (int)(36 * Draw.S);
            Invalidate();
        }
        // the width its name wants; the top line may give it less (2 Dec) - then the name ends in "…" (the full name is in the View sheet)
        public int NaturalWidth;
        internal static int WidthFor(string n, Font fallback) { return (int)(Draw.Measure(n, Draw.fBtn ?? fallback, 0).Width + Draw.Measure(Kit.Sent("VIEW"), Draw.fBtn ?? fallback, 0).Width + 66 * Draw.S); }
        internal int NameWidth { get { return NaturalWidth - (int)Math.Ceiling(Draw.Measure(Kit.Sent("VIEW"), Draw.fBtn ?? Font, 0).Width); } }   /* without the word "View" */
        internal static int MinWidth() { return (int)(150 * Draw.S); }
        protected override void OnMouseDown(MouseEventArgs e) { feel.Press(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { feel.Lift(); base.OnMouseUp(e); }
        protected override void OnMouseEnter(EventArgs e) { feel.Enter(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { feel.Leave(); base.OnMouseLeave(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down) { Motion.Key(() => OnClick(EventArgs.Empty)); e.Handled = true; } base.OnKeyDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            float S = Draw.S;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            // 24 Nov (Adeeb: "the View is all pink - shouldn't it follow our theme?"): the theme's own blue, the same in every view -
            // not the current view's section colour
            // 21 Dec (Adeeb: Ask and View didn't match): the bar's one frame, height and text size - the icon plain, as the language's
            // globe, and "View  My setup" on one line. Too narrow for both: the name alone (the word is in its accessible name)
            Kit.BarFrame(g, this, Theme.BlueSoft, feel.Hot, feel.Down, sel, false);
            Kit.Icon(g, icon, new RectangleF(12 * S, (Height - 16 * S) / 2, 16 * S, 16 * S), Theme.BlueText);
            float tx = 34 * S, end = Width - 28 * S; string vw = Kit.Sent("VIEW"); float ww = Draw.Measure(vw, Draw.fBtn, 0).Width, nw = Draw.Measure(name, Draw.fBtn, 0).Width;
            using (var sf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center })
            {
                if (tx + ww + nw <= end + 6 * S) { using (var mb = new SolidBrush(Theme.BlueText)) Draw.Str(g, vw, Draw.fBtn, mb, new RectangleF(tx, 0, ww + 2, Height), sf); tx += ww; }
                if (Width >= 80 * S) using (var nb = new SolidBrush(Theme.Ink)) Draw.Str(g, name, Draw.fBtn, nb, new RectangleF(tx, 0, Math.Max(10 * S, end - tx + 6 * S), Height), sf);   /* a narrow top line: "…" before the chevron, never under it */
            }
            // the chevron, drawn (no font glyph needed)
            if (Width >= 56 * S) {   /* down to its icon: no chevron over it */
            Kit.Turn(g, Width - 18 * S, Height / 2f, 4 * S, turn.V, Theme.Sub, 1.6f * S);
            }
            if (Focused && ShowFocusCues) Theme.Stroke(g, new RectangleF(1.5f, 1.5f, Width - 4, Height - 4), 9 * S, Theme.BlueDark, 2);
        }
    }
}
