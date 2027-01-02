// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== navigation (PLAN 11.11, 11.11b)
    // Five sections on the bar (Home, Toolbox, Gamer, History, Learn), everything else under More (Network story,
    // Security, Check a destination, Calculators, Reports, your own tabs). The order and what sits on the bar are the
    // user's (Settings > Navigation); nothing is hidden or dropped. Two looks for the same pages: Classic (coloured tabs
    // along the top) and Sidebar (a navy column on the left, topogram style). Only the frame changes - every page is shared.
    sealed partial class FullView
    {
        // id -> name, icon, the colour (Kit.Accents) and where it opens
        static readonly Dictionary<string, string[]> NavInfo = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "home", new[] { "Home", "home", "home" } }, { "outlook", new[] { "Outlook", "outlook", "outlook" } }, { "toolbox", new[] { "Toolbox", "tool", "toolbox" } },
            { "gamer", new[] { "Gaming", "game", "gamer" } }, { "stream", new[] { "Streaming", "g:play", "stream" } }, { "trade", new[] { "Trading", "traffic", "trade" } }, { "ai", new[] { "AI & Agents", "ai", "ai" } }, { "time", new[] { "History", "time", "time" } },
            { "learn", new[] { "Learn", "learn", "learn" } },
            { "check", new[] { "My Internet", "world", "dest" } }, { "pc", new[] { "My PC", "cpu", "care" } }, { "myapps", new[] { "My Apps", "app", "apps" } }, { "sec", new[] { "My Security", "shield", "secview" } }, { "shell", new[] { "Terminal", "shell", "toolbox" } }, { "lab", new[] { "Lab", "lab", "learn" } },
            { "machines", new[] { "My Machines", "g:pc", "care" } }, { "calc", new[] { "Calculators", "calc", "calc" } }, { "reports", new[] { "Reports", "report", "reports" } }
        };
        static string NavName(string id) { string[] i; if (NavInfo.TryGetValue(id, out i)) return i[0]; var t = MyTab(id); return t != null ? t.Name : id; }
        // QA AM-CG-117-004: what a screen reader calls each painted panel - its page's name (DB.NameFor)
        static readonly Dictionary<string, string> PanelPage = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "overviewCanvas", "overview" }, { "doctorCanvas", "doctor" }, { "careCanvas", "care" }, { "appsCanvas", "apps" }, { "flowCanvas", "shell" }, { "gamerCanvas", "gamer" }, { "guideCanvas", "guide" },
            { "insideList", "windows" }, { "insideInfo", "windows" }, { "labCanvas", "lab" }, { "learnList", "learn" }, { "learnInfo", "learn" },
            { "outlookCanvas", "outlook" }, { "phoneCanvas", "phone" }, { "pointsCanvas", "points" }, { "replayCanvas", "replay" }, { "secCanvas", "security" }, { "outCanvas", "outages" }, { "mynetCanvas", "mynet" }, { "breakCanvas", "break" }, { "storageCanvas", "storage" },
            { "sportsCanvas", "sports" }, { "aiCanvas", "ai" }, { "secviewCanvas", "secview" }, { "privacyCanvas", "privacy" }, { "worldCanvas", "world" }, { "streamCanvas", "stream" }, { "tbList", "toolbox" }, { "tbCanvas", "toolbox" }, { "tbHead", "toolbox" },
            { "gpuCanvas", "gpu" }, { "hwCanvas", "hw" }, { "tradeCanvas", "trade" }, { "travelCanvas", "travel" }, { "destCanvas", "dest" }, { "healthCanvas", "health" },
            { "liveCanvas", "live" }, { "changesCanvas", "changes" }, { "linkCanvas", "link" }, { "procList", "procs" }, { "procInfo", "procs" },
            { "settingsCanvas", "settings" }, { "machinesCanvas", "machines" }, { "connStatus", "conn" }, { "connSum", "conn" },
            { "passportCanvas", "passport" }, { "startupCanvas", "startup" }, { "flowList", "shell" }, { "aboutCanvas", "about" } };
        // every page there is, for the self-test's rule about slow checks (SoftPages)
        internal static List<string> AllPages() { return Secs.SelectMany(s => s.Skip(2)).Concat(Under.Keys).Concat(tabNames.Keys).Concat(PanelPage.Values).Distinct().ToList(); }
        static string PanelName(string n)
        {
            if (n == "sumCanvas") return L.T("Summary");
            if (n == "sideNav") return L.T("Sections");
            if (n == "deeperCanvas") return Kit.Sent("LOOK DEEPER");   /* QA-010: its own heading, not Check a destination */
            string id; string[] t; if (!PanelPage.TryGetValue(n, out id)) return null;
            string at = openTab ?? ""; if (n == "tradeCanvas" && OnTrade(at) || n == "sportsCanvas" && OnSports(at) || n == "machinesCanvas" && OnMachines(at)) id = at;   /* one canvas, several pages: "Your line" was read out as Prices, "Stream check" as Scores */
            if (tabNames.TryGetValue(id, out t)) return L.T(t[0]);
            return id == "settings" ? L.T("Settings") : id == "points" ? L.T("Points") : id == "about" ? L.T("About") : null;
        }
        static string NavIcon(string id) { string[] i; return NavInfo.TryGetValue(id, out i) ? i[1] : "star"; }
        static string NavAccent(string id) { string[] i; return NavInfo.TryGetValue(id, out i) ? i[2] : "mine"; }
        internal static List<string> NavBar() { var l = Cfg.NavClean(Cfg.Nav).Split(',').Where(z => !Cfg.NavOff(z) && (z.StartsWith("mine", StringComparison.Ordinal) ? MyTab(z) != null : true)).ToList(); if (Cfg.Machines) l.Insert(1 + Math.Max(0, Math.Max(l.IndexOf("sec"), Math.Max(l.IndexOf("myapps"), l.IndexOf("pc")))), "machines"); return l; }   /* My Machines stands under My Security while it's on; it isn't a part of a view */
        internal static List<string> NavMore()
        {
            var bar = NavBar(); var l = Cfg.NavIds.Where(z => !bar.Contains(z) && !Cfg.NavOff(z)).ToList();
            foreach (var t in MyTabs()) if (!bar.Contains(t.Id)) l.Add(t.Id);
            return l;
        }
        // the section a page belongs to, in nav terms (Calculators and Reports are Toolbox questions; your tabs are their own)
        string NavOf(string page)
        {
            if (page == "toolbox" && tbQ == "calc") return "calc";
            if (page == "toolbox" && tbQ == "report") return "reports";
            if (page == "mine") return curMine;
            string s = SecOf(page); return s == "" ? "" : s;
        }
        string curMine = "", navOwn = "";   /* navOwn: Calculators or Reports opened from the bar - shown as their own page */
        // Review-1: a search left in the box kept covering Calculators and Reports - each destination opens clean
        void ClearTbSearch() { if (tbSearch != null && tbSearch.Box.Text != "") tbSearch.Box.Text = ""; tbFilter = ""; }
        internal void OpenNav(string id)
        {
            if (tbBusy && tab == "toolbox" && (id == "calc" || id == "reports" || id == "toolbox")) { BusyNote(); return; }
            switch (id)
            {
                // 22 Nov (Adeeb: "why did Calculators open the Toolbox?"): their own page - the tiles of that one section, under its
                // own title, without the Toolbox's chips; the Toolbox's own view setting is left as it was
                case "calc": case "reports": tab = "toolbox"; ShowTab(); EnsureToolbox(); navOwn = id == "calc" ? "calc" : "report"; ClearTbSearch(); ShowQuestions(navOwn); ApplyTbView(); break;
                default:
                    if (id.StartsWith("mine", StringComparison.Ordinal)) { curMine = id; tab = "mine"; ShowTab(); if (mineCanvas != null) mineCanvas.Invalidate(); break; }
                    var def = Secs.FirstOrDefault(x => x[0] == id);
                    // 28 Nov: a page that used to be its own section (dest, shell, lab, security, story) opens straight to that page
                    if (def == null) { string pageId = id == "story" ? "dest" : id; if (SecOf(pageId) == "") return; tab = pageId; ShowTab(); break; }
                    string pg; tab = lastIn.TryGetValue(id, out pg) ? pg : def[2];
                    if (id == "toolbox") { navOwn = ""; if (tbQ == "calc" || tbQ == "report") ShowQuestions(EveryTool ? "*" : ""); ApplyTbView(); }
                    ShowTab(); break;
            }
            SyncNav();
        }

        // ---------- Classic: the tab row
        NavStrip navStrip; NavStrip.Item moreItem;   /* 28 Nov: one window for the whole row (Controls.cs NavStrip), not a button window per tab */
        void BuildNavBar()
        {
            tabs.SuspendLayout();
            if (navStrip == null)
            {
                foreach (Control c in tabs.Controls.Cast<Control>().ToList()) { tabs.Controls.Remove(c); c.Dispose(); }   /* search lives in the top line now */
                navStrip = new NavStrip();
                navStrip.Pick = it => { if (it.Id == "more") { var r = navStrip.BoundsOf(it); ShowMoreMenu(navStrip, new Point(r.X, r.Bottom)); } else OpenNav(it.Id); };
                tabs.Controls.Add(navStrip); tabs.SizeChanged += delegate { NavRoom(); };
            }
            navStrip.Items.Clear();
            foreach (var id in NavBar()) navStrip.Add(id, NavName(id), NavAccent(id));
            moreItem = navStrip.Add("more", L.T("More") + "  ▾", null);
            NavRoom(); navStrip.Relayout(); tabs.ResumeLayout(true); SyncNav();
        }
        // 22 Dec (1.1.9): the row folds into More where it was cut off (History, Learn and More itself were gone at 1600 px)
        void NavRoom() { if (navStrip != null && tabs.ClientSize.Width > tabs.Padding.Left * 4) navStrip.Room = tabs.ClientSize.Width - tabs.Padding.Left * 2; }
        void SyncNav()
        {
            string cur = NavOf(tab); bool onBar = false;
            if (navStrip != null)
            {
                onBar = navStrip.Items.Any(it => it.Id != "more" && it.Id == cur);
                bool more = !onBar && cur != "" && NavMore().Contains(cur);
                navStrip.Select(onBar ? cur : more ? "more" : null);
                if (moreItem != null) { moreItem.Accent = more ? NavAccent(cur) : null; navStrip.SetText(moreItem, L.T(more ? NavName(cur) : "More") + "  ▾"); }
            }
            if (sideNav != null && sideNav.Visible) { NavSlide(); sideNav.Invalidate(); }
            if (SideLook && header != null && headShown != HeadTitle() + "|" + (tab == "toolbox")) { headShown = HeadTitle() + "|" + (tab == "toolbox"); PlaceTop(); }   /* the top line starts with the page's name */
        }
        string headShown = "";
        // the More menu: everything not on the bar, with its icon; and a way to the Navigation settings
        void ShowMoreMenu(Control at, Point p)
        {
            var m = Menus.Make();
            foreach (var id in (at == sideNav ? navHidden : navStrip != null ? navStrip.Items.Where(z => z.Shown && z.Folded).Select(z => z.Id).ToList() : new List<string>()).Concat(NavMore()).Distinct())
            {
                string nid = id; var it = new ToolStripMenuItem(L.T(NavName(id)), NavBitmap(NavIcon(id), Kit.Accent(NavAccent(id))));
                it.Click += delegate { OpenNav(nid); }; it.Padding = new Padding(0, Sc(3), 0, Sc(3)); m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            var set = new ToolStripMenuItem(L.T("Arrange tabs..."), NavBitmap("settings", Theme.Muted)); set.Click += delegate { OpenSettingsAt("Navigation"); }; m.Items.Add(set);
            Menus.LetGo(m);
            m.Show(at, p);
        }
        readonly Dictionary<string, Bitmap> navBmps = new Dictionary<string, Bitmap>();
        Bitmap NavBitmap(string icon, Color c)
        {
            string k = icon + c.ToArgb().ToString(CultureInfo.InvariantCulture); Bitmap b;
            if (navBmps.TryGetValue(k, out b)) return b;
            b = new Bitmap(Sc(18), Sc(18)); using (var g = Graphics.FromImage(b)) { g.Clear(Color.Transparent); Kit.Icon(g, icon, new RectangleF(0, 0, Sc(18), Sc(18)), c); }
            navBmps[k] = b; return b;
        }

        // ---------- Sidebar: the navy column (topogram's look: faint highlight + a 3 px aqua bar, never a solid block)
        DB sideNav;
        // the rail: graphite for the standard themes (23 Nov polish - the website's #15181C, not navy); the colour themes get a
        // deep shade of their own so it doesn't clash (Sunset was navy-on-plum)
        static bool StdRail { get { return Theme.Palette == "standard" || Theme.Palette == ""; } }
        static Color Navy { get { return StdRail ? Theme.C(Theme.Dark ? "#090A0C" : "#15181C") : Theme.Dark ? Kit.Mix(Kit.Mix(Theme.Bg, Color.Black, 0.35f), Theme.Blue, 0.05f) : Kit.Mix(Theme.Blue, Color.Black, 0.78f); } }
        static Color Navy2 { get { return Kit.Mix(Navy, Color.White, 0.08f); } }
        static Color Aqua { get { return StdRail ? Theme.C("#7FA6F8") : Theme.Blue; } }
        static Color NavyText { get { return StdRail ? Theme.C("#C9CED6") : Kit.Mix(Navy, Color.White, 0.72f); } }
        DB BuildSideNav()
        {
            sideNav = new DB { Name = "sideNav", Dock = L.IsRtl ? DockStyle.Right : DockStyle.Left,   /* design 4: Arabic reads from the right - the sections sit there */ Width = Sc(214), BackColor = Navy, Visible = false };
            sideNav.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintSideNav(e.Graphics, sideNav.ClientRectangle); };
            Wire(sideNav);
            return sideNav;
        }
        // review r3 (perf): PC Care's kept verdict for the PC chip, worked out again only when a kept answer changes or a minute passed
        int careLvVer = -1, careLvVal = 3; DateTime careLvAt;
        int CareLvCached()
        {
            if (ToolMemory.Version != careLvVer || (DateTime.UtcNow - careLvAt).TotalMinutes >= 1) { careLvVer = ToolMemory.Version; careLvAt = DateTime.UtcNow; careLvVal = SectionSay.HomePc(id => ToolMemory.Latest(id, 7 * 1440), 0).Lv; }
            return careLvVal;
        }
        List<string> navHidden = new List<string>();   /* tabs a very short window has no row for: in the More... menu */
        // Rosa 7: the rows for a side bar h high (at 100 %): the tabs, the "More" caption, the small rows, then Your phone and Settings,
        // which always have their place. Rows shrink first (40/34 down to 30/28); then the small ones go behind "More...", with the
        // tabs down to 26; what still has no room goes there too. At 980 x 640 Settings was pushed below the window's edge
        internal static void NavFit(int bar, int more, float h, out float bigH, out float smallH, out int fitBar, out int fitMore)
        {
            const float Top = 14, Caption = 24, MoreRow = 38, Foot = 88; float mid = h - Top - Foot; bigH = 40; smallH = 34; fitBar = bar; fitMore = more;
            while (bar * (bigH + 1) + Caption + more * (smallH + 1) > mid && bigH > 30) { bigH -= 1; smallH = Math.Max(28, smallH - 1); }
            float left = mid - Caption - bar * (bigH + 1); if (more * (smallH + 1) <= left) return;
            fitMore = Math.Max(0, Math.Min(more - 1, (int)((left - MoreRow) / (smallH + 1)))); if (left >= MoreRow) return;
            while (bar * (bigH + 1) + Caption + MoreRow > mid && bigH > 26) bigH -= 1;
            fitBar = Math.Max(1, Math.Min(bar, (int)((mid - Caption - MoreRow) / (bigH + 1))));
        }
        // the rows with their captions in a bar h high (below the logo); false: no room for the captions, they go. Nothing under "More":
        // its caption's room goes to the rows - and comes back when rows fold away, or Settings went below the window's edge
        internal static bool NavPlan(int rows, int sub, int caps, float h, out float bigH, out float smallH, out int fitBar, out int fitMore)
        {
            float all = h + (sub == 0 ? 24 : 0); NavFit(rows, sub, all - caps * 23, out bigH, out smallH, out fitBar, out fitMore); if (fitBar >= rows && fitMore >= sub) return true;
            if (caps > 0) NavFit(rows, sub, all, out bigH, out smallH, out fitBar, out fitMore);
            if (fitBar < rows && sub == 0) NavFit(rows, 0, h, out bigH, out smallH, out fitBar, out fitMore);
            return caps == 0;
        }
        internal const float NavBrand = 42;   /* the logo and the name above the rows (25 Dec), at 100 % */
        static readonly string[][] NavGroups = { new[] { "", "home" }, new[] { "Mine", "check", "pc", "myapps", "sec", "machines" }, new[] { "Tools", "toolbox", "shell", "lab" }, new[] { "", "time", "learn", "calc", "reports" }, new[] { "Good for", "gamer", "stream", "trade", "ai" } };   /* 25 Dec (Adeeb: "they look unrelated to our app"): each answers one question - is your internet and PC good enough for this? */
        // where a caption goes: the first row of each group. An order of your own that mixes the groups gets none
        internal static Dictionary<string, string> NavCaps(List<string> bar)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal); var seen = new HashSet<int>(); int last = 0;
            foreach (var id in bar)
            {
                if (id == "toolbox" && (last == 0 || !bar.Contains("shell") && !bar.Contains("lab"))) continue;   /* the short bar: one tool row needs no caption */   /* right after Home, where Adeeb put it (22 Nov): no caption of its own */
                int gi = Array.FindIndex(NavGroups, q => Array.IndexOf(q, id, 1) > 0); if (gi < 0) gi = 3;   /* your own tabs */
                if (gi == last) continue; if (!seen.Add(gi) || gi == 0) return new Dictionary<string, string>(StringComparer.Ordinal);
                last = gi; d[id] = NavGroups[gi][0];
            }
            if (!bar.Contains("shell") && !bar.Contains("lab")) foreach (var id in d.Keys.ToList()) if (d[id] != "Good for") d.Remove(id);   /* the short bar (2.0): eight rows need no captions - only the extras say what they are for */
            return d;
        }
        // the PC's and the internet's level, as the Classic layout's status strip shows them
        int[] NavLevels()
        {
            int pc = snap.Path.Length > 0 ? snap.Path[0] : 3, care = CareLvCached(), net = 0;
            for (int i = 1; i < 5 && i < snap.Path.Length; i++) if (snap.Path[i] == 1 || snap.Path[i] == 2) net = Math.Max(net, snap.Path[i]);
            return new[] { pc == 1 || pc == 2 ? pc : care == 1 || care == 2 ? 1 : 0, net };
        }
        // the small arrow of something that opens in place: down = closed, up = open
        static void Chevron(Graphics g, PointF c, bool up, Color col) { Chevron(g, c, up ? 1f : 0f, col); }
        static void Chevron(Graphics g, PointF c, float t, Color col) { Kit.Turn(g, c.X, c.Y, 4.5f * S, t, col, 1.8f * S); }
        // ---------- what moves here (2 Jan 2027): the blue row slides to the page you open, More's arrow turns and its rows come in, a new warning dot too
        readonly Dictionary<string, RectangleF> navR = new Dictionary<string, RectangleF>(StringComparer.Ordinal); string navAt; RectangleF navA, navB; Ease navGo, navMore; float navMoreY, navMoreEnd;
        readonly Dictionary<string, KeyValuePair<int, Ease>> navDot = new Dictionary<string, KeyValuePair<int, Ease>>(StringComparer.Ordinal);
        string NavRow() { string c = tab == "settings" || tab == "phone" ? tab : NavOf(tab); return !navR.ContainsKey(c) && NavMore().Contains(c) ? "more" : c; }
        bool NavSlides { get { return navGo != null && navGo.Moving; } }
        RectangleF NavMark { get { float t = navGo.V; return new RectangleF(navA.X + (navB.X - navA.X) * t, navA.Y + (navB.Y - navA.Y) * t, navA.Width + (navB.Width - navA.Width) * t, navA.Height + (navB.Height - navA.Height) * t); } }
        void NavPaintPart(float top, float bottom) { if (sideNav != null && !sideNav.IsDisposed) sideNav.Invalidate(new Rectangle(0, (int)top - 2, sideNav.Width, (int)(bottom - top) + 5)); }
        // after a page was opened: from the row it was on (or from where it is now, turned round half way) to the new one
        void NavSlide()
        {
            if (navWas != null) { string t = tab; tab = navWas; try { navAt = NavRow(); } finally { tab = t; } } navWas = tab;
            string to = NavRow(); if (to == navAt) return; bool ok = navAt != null && navR.ContainsKey(navAt) && navR.ContainsKey(to) && !Theme.HighContrast;   /* About and a few more have no row */
            string was = navAt; navAt = to; if (navGo == null) navGo = new Ease(sideNav, "navrow", delegate { var m = NavMark; NavPaintPart(Math.Min(m.Y, navLastY), Math.Max(m.Bottom, navLastY + m.Height)); navLastY = m.Y; });
            if (!ok) { navGo.Set(1); return; } var from = NavSlides ? NavMark : navR[was]; navGo.Set(1); navA = from; navB = navR[to]; navLastY = from.Y; navGo.Set(0); navGo.Go(1, Motion.Menu, true);
        }
        float navLastY;
        // the words of a row the marker is half over: each side of its edge in its own colour, readable in every theme
        void NavInk(Graphics g, RectangleF rr, float on, Color off, Action<Color> draw)
        {
            if (!g.IsVisible(rr)) return;   /* outside the part being repainted */
            if (on <= 0 || on >= 1) { draw(on >= 1 ? Theme.OnBlue : off); return; }
            var m = NavMark; var st = g.Save(); g.SetClip(m, CombineMode.Exclude); draw(off); g.Restore(st); st = g.Save(); g.SetClip(m, CombineMode.Intersect); draw(Theme.OnBlue); g.Restore(st);
        }
        string navWas;   /* the page it stood on: More opened or closed since may have moved its row */
        void NavUnfold() { if (navMore == null) navMore = new Ease(sideNav, "navmore", delegate { NavPaintPart(navMoreY, Math.Max(navMoreEnd, navMoreY + 40 * S)); }); navMore.Set(0); navMore.Go(1, Motion.Menu, true); }
        // how much of a row is blue: all or nothing at rest, what the sliding one covers on its way
        float NavOn(string id, RectangleF rr, bool sel) { navR[id] = rr; if (!NavSlides) return sel ? 1 : 0; if (sel) navB = rr; var m = NavMark; return Math.Max(0, Math.Min(1, (Math.Min(m.Bottom, rr.Bottom) - Math.Max(m.Y, rr.Y)) / rr.Height)); }
        // a dot that wasn't there before comes in; one that goes is gone
        float NavDot(string id, int lv)
        {
            KeyValuePair<int, Ease> d; bool had = navDot.TryGetValue(id, out d); if (!had) { navDot[id] = new KeyValuePair<int, Ease>(lv, null); return 1; }
            if (d.Key == lv) return d.Value == null || !d.Value.Moving ? 1 : d.Value.V;
            var e = d.Value ?? new Ease(sideNav, "dot" + id, delegate { RectangleF r; if (navR.TryGetValue(id, out r)) NavPaintPart(r.Y, r.Bottom); }); bool comes = d.Key != 1 && d.Key != 2; e.Set(comes ? 0 : 1); navDot[id] = new KeyValuePair<int, Ease>(lv, e); if (comes) e.Go(1, 2 * Motion.Fade); return e.V;
        }
        void PaintSideNav(Graphics g, Rectangle r)
        {
            Begin(sideNav); bool hc = Theme.HighContrast; sideNav.Acc.Clear();
            Color bg = hc ? SystemColors.Control : Navy, ink = hc ? SystemColors.ControlText : Color.White, sub = hc ? SystemColors.GrayText : NavyText;
            if (!hc && sideNav.BackColor != bg) sideNav.BackColor = bg;
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
            float x = 10 * S, y = (14 + NavBrand) * S, w = r.Width - 20 * S; string cur = NavOf(tab);
            if (g.IsVisible(new RectangleF(0, 0, r.Width, 52 * S))) PaintBrand(g, 16 * S, 29 * S); if (NavSlides) Theme.Fill(g, NavMark, 9 * S, Theme.Blue); navR.Clear();
            // 23 Nov: no search box here - the top bar's search (Ctrl K) is the one way to search everything
            // too many tabs for the height (short screen, 150-200 % scaling): rows get compact, and what still doesn't fit
            // goes behind a "More..." row that opens the same menu as the top bar's More - nothing is ever cut off unreachable
            var bar = NavBar().ToList(); var more = NavMore().ToList();
            // 22 Nov (Adeeb: "make it tighter when all is enabled"): tighter rows to start with, and they shrink until everything fits
            // (40/34 px down to 30/28); only past that does the rest go behind "More..."
            float bigH, smallH; int fitBar, fitMore; 
            // 25 Dec (2.0): what isn't on the bar sits under one "More" row that opens and closes in place. Too little height for that
            // row: it all goes to the "More..." menu, as before
            bool fold = more.Count > 0, open = fold && (Cfg.NavOpen == 1 || Cfg.NavOpen == 0 && !Cfg.Simple); int rowsN = bar.Count + (fold ? 1 : 0), subN = open ? more.Count : 0;
            // 25 Dec: the sections under short captions (Mine, Tools, Follow) - only in the order they come in, and only when the rows
            // don't have to shrink below 30 px or fold for them
            var caps = NavCaps(bar); if (!NavPlan(rowsN, subN, caps.Count, r.Height / S - NavBrand, out bigH, out smallH, out fitBar, out fitMore)) caps.Clear();
            if (fitBar < rowsN) { fold = open = false; fitMore = 0; fitBar = Math.Min(fitBar, bar.Count); }
            bigH = Math.Min(bigH, 34); smallH = Math.Min(smallH, 32); int[] lvs = NavLevels(); navHidden = bar.Skip(fitBar).ToList();
            Action<string, bool> row = (id, small) =>
            {
                string cap; if (!small && caps.TryGetValue(id, out cap))
                {
                    if (cap == "") y += 9 * S;
                    else { y += 5 * S; string ct = L.T(cap); float cw = g.MeasureString(ct, Draw.fTiny).Width; using (var cb = new SolidBrush(Kit.Mix(sub, bg, 0.42f))) Draw.Str(g, ct, Draw.fTiny, cb, L.IsRtl ? x + w - 12 * S - cw : x + 12 * S, y); y += 18 * S; }
                }
                float h = (small ? smallH : bigH) * S, ind = small ? 14 * S : 0; var rr = new RectangleF(x, y, w, h); bool sel = cur == id && tab != "settings" && tab != "phone"; float on = NavOn(id, rr, sel), came = small && navMore != null && navMore.Moving ? navMore.V : 1;
                if (sel && !NavSlides) { if (hc) Theme.Stroke(g, rr, 9 * S, SystemColors.Highlight, 2 * S); else Theme.Fill(g, rr, 9 * S, Theme.Blue); } Areas.Tint(g, rr, 9 * S, sel ? Color.Black : Color.White);   /* the current page: a solid logo-blue row (review 24 Nov: the faint wash was 1.3:1) */
                bool rtl = L.IsRtl; var nf = Draw.fBtn;   /* design 4: in Arabic the icon sits on the right and the name reads toward it */
                NavInk(g, rr, hc ? 0 : on, sub, c => { Color rc = Kit.Mix(bg, c, came);
                Kit.Icon(g, NavIcon(id), new RectangleF(rtl ? x + w - 32 * S - ind : x + 14 * S + ind, y + (h - 18 * S) / 2, 18 * S, 18 * S), sel && hc ? SystemColors.Highlight : rc);
                using (var b = new SolidBrush(sel && hc ? ink : rc))
                using (var tf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter })
                    Draw.Str(g, L.T(NavName(id)), nf, b, new RectangleF(rtl ? x + 8 * S : x + 42 * S + ind, y + (h - nf.GetHeight(g)) / 2, w - 50 * S - ind, nf.GetHeight(g) + 2), tf); });
                // a dot where something is worth a look: My Internet and My PC (the status strip's chips, on the row they belong to)
                int nlv = id == "check" ? lvs[1] : id == "pc" ? lvs[0] : id == "machines" ? MyMachine.Level() : 0; string nsay = L.T(NavName(id));
                if (nlv == 1 || nlv == 2) { float ds = 8 * S; var dr = new RectangleF(rtl ? x + 12 * S : x + w - 20 * S, y + (h - ds) / 2, ds, ds); using (var db = new SolidBrush(Color.FromArgb((int)(255 * NavDot(id, nlv) * came), Theme.C(nlv == 2 ? "#FF7A6B" : "#FCD34D")))) g.FillEllipse(db, dr); nsay += "  ·  " + L.T(nlv == 2 ? "problem" : "worth a look"); } else if (navDot.ContainsKey(id)) NavDot(id, nlv); else navDot[id] = new KeyValuePair<int, Ease>(nlv, null);
                string nid = id; Act(sideNav, rr, delegate { OpenNav(nid); }); Hint(sideNav, rr, "nav." + id); sideNav.Acc.Add(Tuple.Create(nsay, Rectangle.Round(rr), (Action)delegate { OpenNav(nid); }));
                y += h + 1 * S;
            };
            foreach (var id in bar.Take(fitBar)) row(id, false);
            if (fold)
            {
                bool inside = !open && more.Contains(cur), mr = L.IsRtl; var rr = new RectangleF(x, y, w, bigH * S); string mt = L.T("More"); float mon = NavOn("more", rr, inside); navMoreY = rr.Y;
                Areas.Tint(g, rr, 9 * S, Color.White); if (inside && !NavSlides) { if (hc) Theme.Stroke(g, rr, 9 * S, SystemColors.Highlight, 2 * S); else Theme.Fill(g, rr, 9 * S, Theme.Blue); }   /* closed with the page in it: the row says where you are */
                NavInk(g, rr, hc ? 0 : mon, hc && inside ? ink : sub, mc => {
                Kit.Icon(g, "more", new RectangleF(mr ? x + w - 32 * S : x + 14 * S, y + (rr.Height - 18 * S) / 2, 18 * S, 18 * S), mc);
                using (var b = new SolidBrush(mc)) using (var tf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (mr ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter }) Draw.Str(g, mt, Draw.fBtn, b, new RectangleF(mr ? x + 30 * S : x + 42 * S, y + (rr.Height - Draw.fBtn.GetHeight(g)) / 2, w - 72 * S, Draw.fBtn.GetHeight(g) + 2), tf);
                Chevron(g, new PointF(mr ? x + 18 * S : x + w - 18 * S, y + rr.Height / 2), navMore != null && navMore.Moving ? (open ? navMore.V : 1 - navMore.V) : open ? 1f : 0f, mc); });
                bool was = open; ActNamed(sideNav, rr, delegate { Cfg.NavOpen = was ? 2 : 1; Cfg.Save(); if (navGo != null) navGo.Set(1); sideNav.Invalidate(); NavUnfold(); }, mt); y += rr.Height + 1 * S;
            }
            y += 6 * S;
            if (fitBar < bar.Count) using (var b = new SolidBrush(Kit.Mix(sub, bg, 0.3f))) { string mo = L.T("More"); float mw = g.MeasureString(mo, Draw.fTiny).Width; Draw.Str(g, mo, Draw.fTiny, b, L.IsRtl ? x + w - 14 * S - mw : x + 14 * S, y); } y += (fitBar < bar.Count ? 18 : 0) * S;   /* 25 Dec: a caption over what is simply the rest said nothing */
            foreach (var id in more.Take(fitMore)) row(id, true); navMoreEnd = y;
            if (!fold && more.Count > 0 || open && fitMore < more.Count || fitBar < bar.Count)
            {
                var rr = new RectangleF(x, y, w, 36 * S); bool mrtl = L.IsRtl; Kit.Icon(g, "more", new RectangleF(mrtl ? x + w - 32 * S : x + 14 * S, y + 9 * S, 18 * S, 18 * S), sub);   /* 22 Dec (Arabic): mirrored like the rows above it - "(1" and ")" stood apart */
                using (var b = new SolidBrush(sub)) using (var tf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (mrtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter }) Draw.Str(g, L.T("More...") + "  (" + (more.Count - fitMore + bar.Count - fitBar).ToString(CultureInfo.CurrentCulture) + ")", Draw.fBody, b, new RectangleF(mrtl ? x + 8 * S : x + 42 * S, y + (36 * S - Draw.fBody.GetHeight(g)) / 2, w - 50 * S, Draw.fBody.GetHeight(g) + 2), tf);
                ActNamed(sideNav, rr, delegate { ShowMoreMenu(sideNav, new Point((int)rr.X, (int)rr.Bottom)); }, L.T("More...")); y += 38 * S;
            }
            // Settings at the bottom, always (AM-CG-102: it went missing when the list filled the sidebar); the live meter sits
            // under it when there's room - the gear at the top right is the other way in
            float mh = 77 * S; bool meter = r.Height - 12 * S - mh - 46 * S - 40 * S > y + 8 * S;
            float my = r.Height - mh - 12 * S;
            bool brtl = L.IsRtl; float sx0 = x, sw0 = w;
            Func<RectangleF, RectangleF> mir = q => brtl ? new RectangleF(2 * sx0 + sw0 - q.X - q.Width, q.Y, q.Width, q.Height) : q;   /* design 4: the bottom rows mirror in Arabic too */
            Func<StringFormat> tfmt = () => new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (brtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter };
            {
                var srr = mir(new RectangleF(x, Math.Max(y + 40 * S, (meter ? my : r.Height - 4 * S) - 44 * S), w, 38 * S)); bool ssel = tab == "settings";
                /* 5 Dec (Adeeb): the heart moved from beside Settings to inside it (Settings, under Export / Import) */
                // Your phone, the second way in (Adeeb, 16 Nov: "connect option should also be in the left bar") - its state on the right
                {
                    var prr = new RectangleF(x, srr.Y - 40 * S, w, 38 * S); bool psel = tab == "phone"; string plb; string pst = PhoneHub.StateOf(out plb);
                    // 2 Dec (French test): with a state showing, the name kept 78 px and "Votre téléphone" was cut - it takes what it needs, the state the rest
                    float pnw = plb == "" ? prr.Width - 50 * S : Math.Max(78 * S, Math.Min(g.MeasureString(L.T("Your phone"), Draw.fBody).Width + 4 * S, prr.Width - 50 * S - 40 * S)), psx = Math.Max(prr.X + 120 * S, prr.X + 42 * S + pnw + 6 * S);
                    float pon = NavOn("phone", prr, psel); if (psel && !NavSlides) Theme.Fill(g, prr, 9 * S, hc ? SystemColors.Highlight : Theme.Blue); Areas.Tint(g, prr, 9 * S, psel ? Color.Black : Color.White);
                    NavInk(g, prr, hc ? 0 : pon, sub, psub => {
                    Color pc = pst == "on" ? Theme.Green : pst == "ask" ? Theme.Amber : pst == "wait" ? Aqua : (psel && hc ? SystemColors.Highlight : psub);
                    Kit.Icon(g, "link", mir(new RectangleF(x + 14 * S, prr.Y + 10 * S, 18 * S, 18 * S)), pc);
                    using (var b = new SolidBrush(psel && hc ? ink : psub)) using (var tf = tfmt()) Draw.Str(g, L.T("Your phone"), Draw.fBody, b, mir(new RectangleF(x + 42 * S, prr.Y + (38 * S - Draw.fBody.GetHeight(g)) / 2, pnw, Draw.fBody.GetHeight(g) + 2)), tf);   /* review r3: the whole width when no state shows (French "Votre téléphone" was cut) */
                    if (plb != "") using (var b = new SolidBrush(pc)) using (var nf = new StringFormat { Alignment = brtl ? StringAlignment.Near : StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
                        Draw.Str(g, plb, Draw.fSmall, b, mir(new RectangleF(psx, prr.Y + (38 * S - Draw.fSmall.GetHeight(g)) / 2, Math.Max(1, prr.Right - 8 * S - psx), 20 * S)), nf); });
                    Act(sideNav, prr, LinkClicked); sideNav.Acc.Add(Tuple.Create(L.T("Your phone"), Rectangle.Round(prr), (Action)LinkClicked));
                }
                float son = NavOn("settings", srr, ssel); if (ssel && !NavSlides) Theme.Fill(g, srr, 9 * S, hc ? SystemColors.Highlight : Theme.Blue); Areas.Tint(g, srr, 9 * S, ssel ? Color.Black : Color.White);
                NavInk(g, srr, hc ? 0 : son, sub, ssub => {
                Kit.Icon(g, "settings", mir(new RectangleF(x + 14 * S, srr.Y + 10 * S, 18 * S, 18 * S)), ssel && hc ? SystemColors.Highlight : ssub);
                using (var b = new SolidBrush(ssel && hc ? ink : ssub)) using (var tf = tfmt()) Draw.Str(g, L.T("Settings"), Draw.fBody, b, mir(new RectangleF(x + 42 * S, srr.Y + (38 * S - Draw.fBody.GetHeight(g)) / 2, w - 100 * S, Draw.fBody.GetHeight(g) + 2)), tf); });
                Act(sideNav, srr, delegate { tab = "settings"; ShowTab(); SyncNav(); }); Hint(sideNav, srr, "nav.settings"); sideNav.Acc.Add(Tuple.Create(L.T("Settings"), Rectangle.Round(srr), (Action)delegate { tab = "settings"; ShowTab(); SyncNav(); }));
            }
            if (meter)
            {
                var mr = new RectangleF(x, my, w, mh);
                Theme.Fill(g, mr, 10 * S, hc ? SystemColors.Window : Navy2);
                int lv = snap.Shown; var dr = mir(new RectangleF(mr.X + 12 * S, mr.Y + 13 * S, 9 * S, 9 * S)); Draw.LvDot(g, lv, dr.X, dr.Y, 9 * S, 9 * S); meterRect = mr;
                int ilv; string issue = LiveIssue(out ilv);   /* 2 Dec UX fix: the same live state as the headline - a problem is named, never "All quiet" */
                string mt = issue != "" ? issue : lv == 1 ? L.T("Busy · holding") : snap.Waiting ? snap.WaitWord : L.T("All quiet");
                using (var b = new SolidBrush(hc ? SystemColors.WindowText : Color.White)) using (var ef = tfmt())
                    Draw.Str(g, mt, Draw.fBtn, b, mir(new RectangleF(mr.X + 28 * S, mr.Y + 8 * S, mr.Width - 36 * S, 22 * S)), ef);
                using (var b = new SolidBrush(hc ? SystemColors.GrayText : NavyText))
                {
                    float ly = mr.Y + 34 * S;
                    foreach (var kv in new[] { new[] { "CPU", Draw.Fmt(snap.Cpu, "0", "%") }, new[] { "RAM", Draw.Fmt(snap.Mem, "0", "%") } })   /* review r2: the app's own memory is in the footer only - two readings disagreed */
                    {
                        var ks = g.MeasureString(kv[0], Draw.fBody); var vs = g.MeasureString(kv[1], Draw.fBody);
                        var kr = mir(new RectangleF(mr.X + 12 * S, ly, ks.Width, ks.Height)); var vr = mir(new RectangleF(mr.Right - 12 * S - vs.Width, ly, vs.Width, vs.Height));
                        Draw.Str(g, kv[0], Draw.fBody, b, kr.X, ly); Draw.Str(g, kv[1], Draw.fBody, b, vr.X, ly); ly += 19 * S;
                    }
                }
                ActNamed(sideNav, mr, delegate { tab = "procs"; ShowTab(); SyncNav(); }, mt);
            }
        }

        // the heart's card: community and support (SupportCard.cs); its "share an idea" / "report a bug" open the app's own boxes
        void OpenSupport() { SupportCard.Open(this, k => ReportDialog(k, "")); }

        RectangleF meterRect;   /* the live meter at the foot of the sidebar: redrawn alone when the verdict changes */

        // ---------- applying a layout: which frame shows, how wide the right-hand panel is
        TableLayoutPanel bodyGrid;
        void ApplyLayout()
        {
            bool sb = Cfg.Layout == "sidebar";
            SuspendLayout();
            if (sideNav != null) sideNav.Visible = sb;
            if (tabs != null) tabs.Visible = !sb;
            if (side != null) side.Visible = !sb;
            SizeSide();
            // 25 Dec: beside the side bar the page is the whole surface - no frame round it, no status strip above it, no line under the tabs
            if (bodyGrid != null) bodyGrid.Padding = sb ? new Padding(Sc(6), 0, 0, 0) : new Padding(Sc(14));
            if (pathPanel != null) pathPanel.Height = PathHeight; if (headLine != null) headLine.Visible = !sb; if (tabLine != null) tabLine.Height = sb ? 0 : 1;
            ResumeLayout(true);
            if (tabs != null && !sb) BuildNavBar(); else SyncNav();
            PlaceTop();
        }
        void SizeSide()
        {
            if (bodyGrid == null) return;
            float sw = Cfg.Layout == "sidebar" ? 0 : !Cfg.SideOpen ? Sc(78) : Math.Max(Sc(300), Math.Min(Sc(390), bodyGrid.Width * 0.30f));
            if (Math.Abs(bodyGrid.ColumnStyles[1].Width - sw) > 1) bodyGrid.ColumnStyles[1].Width = sw;
            if (leftPane != null) leftPane.Margin = new Padding(0, 0, sw > 0 ? Sc(14) : 0, 0);
        }
        public void SetLayout(string l)
        {
            Cfg.Layout = l == "sidebar" ? "sidebar" : "classic"; Cfg.SidebarTried = true; Cfg.Save(); ApplyLayout();
            foreach (Control c in Descendants(this)) c.Invalidate();
        }

        // ---------- the slim strip (Classic, side panel closed): CPU, RAM, disk and the app's own size as icons + numbers
        void PaintSlim(Graphics g, Rectangle r)
        {
            Begin(side);
            var card = new RectangleF(4 * S, 0, r.Width - 8 * S, Math.Min(r.Height - 4 * S, 330 * S));
            Kit.Card(g, card, null, false);
            float y = card.Y + 14 * S, cx = card.X + card.Width / 2;
            Kit.Icon(g, "back", new RectangleF(cx - 8 * S, y, 16 * S, 16 * S), Theme.Muted);   /* opens the panel again */
            Act(side, new RectangleF(card.X, card.Y, card.Width, 34 * S), delegate { Cfg.SideOpen = true; Cfg.Save(); SizeSide(); side.Invalidate(); });
            Hint(side, new RectangleF(card.X, card.Y, card.Width, 34 * S), "side.open");
            y += 34 * S;
            Func<double, int> lvOf = v => double.IsNaN(v) ? 3 : v >= 90 ? 2 : v >= 75 ? 1 : 0;
            foreach (var it in new[] { new object[] { "cpu", "CPU", snap.Cpu }, new object[] { "devices", "RAM", snap.Mem }, new object[] { "report", L.T("Disk"), snap.Disk } })
            {
                double v = (double)it[2]; int lv = lvOf(v);
                Kit.Icon(g, (string)it[0], new RectangleF(cx - 10 * S, y, 20 * S, 20 * S), lv == 0 || lv == 3 ? Theme.Muted : Theme.Lv(lv));
                string t = Draw.Fmt(v, "0", "%"); var ts = g.MeasureString(t, Draw.fBtn);
                using (var b = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) Draw.Str(g, t, Draw.fBtn, b, cx - ts.Width / 2, y + 22 * S);
                using (var m = new SolidBrush(Theme.Muted)) { var ls = g.MeasureString((string)it[1], Draw.fTiny); Draw.Str(g, (string)it[1], Draw.fTiny, m, cx - ls.Width / 2, y + 40 * S); }
                y += 64 * S;
            }
            string me = (selfMem / 1048576.0).ToString("0", CultureInfo.CurrentCulture) + " MB"; var mes = g.MeasureString(me, Draw.fSmall);
            using (var m = new SolidBrush(Theme.Muted)) Draw.Str(g, me, Draw.fSmall, m, cx - mes.Width / 2, y);
            Act(side, new RectangleF(card.X, card.Y + 34 * S, card.Width, card.Height - 34 * S), delegate { Cfg.SideOpen = true; Cfg.Save(); SizeSide(); side.Invalidate(); });
        }

        // ---------- the header: the layout switch (Classic tabs <-> Sidebar). The big search sits at the end of the tab row
        // (Classic) or the top of the sidebar, where there's room - the header keeps its width for the headline.
        // ---------- Details off: the plain path - three chips instead of the five-dot strip (11.4)
        void PaintPlainPath(Graphics g, Rectangle r)
        {
            Begin(pathPanel);
            float x = Sc(20), y = (r.Height - 30 * S) / 2;
            int lvPc = snap.Path.Length > 0 ? snap.Path[0] : 3, lvCare = CareLvCached(), lvLan = snap.Path.Length > 1 ? snap.Path[1] : 3, lvNet = 0;
            for (int i = 2; i < 5 && i < snap.Path.Length; i++) if (snap.Path[i] >= 0 && snap.Path[i] <= 2 && snap.Path[i] > lvNet) lvNet = snap.Path[i];
            bool netKnown = false; for (int i = 2; i < 5 && i < snap.Path.Length; i++) netKnown |= snap.Path[i] >= 0 && snap.Path[i] <= 2;
            if (!netKnown) lvNet = 3;
            else if (lvNet == 0 && !(snap.Path.Length > 4 && snap.Path[4] >= 0 && snap.Path[4] <= 2)) lvNet = 3;   /* 19 Dec (T38-1): "fine" needs the internet leg itself - DNS alone answering isn't the internet */
            if (!netKnown && lvLan == 2) lvNet = 2;   /* 3 Dec (Wi-Fi off for 45 s): "Internet · checking..." beside "not connected" - no network is no internet */
            string lan = snap.PathLabel.Length > 1 ? snap.PathLabel[1] : "Wi-Fi";
            var items = new[] {
                lvPc == 0 && (lvCare == 1 || lvCare == 2) ? new object[] { "cpu", "PC", 1, "worth a look", "care" } : new object[] { "cpu", "PC", lvPc, lvPc == 0 ? "fine" : lvPc == 1 ? "busy" : lvPc == 2 ? "struggling" : "?", "procs" },   /* review r2: CPU and memory fine, but PC Care's kept answers found a problem - never "fine" beside it */
                new object[] { lan == "Wi-Fi" ? "wifi" : lan == "Mobile" ? "tower" : "devices", lan, lvLan, lvLan == 3 && Cfg.GwSec == 0 ? "off" : lvLan == 0 ? "fine" : lvLan == 1 ? "shaky" : lvLan == 2 ? "problem" : (lan == "Wi-Fi" && snap.PathMain.Length > 1 && (snap.PathMain[1] ?? "").IndexOf("hidden", StringComparison.OrdinalIgnoreCase) >= 0 ? "hidden by Windows" : snap.LinkWait ? "checking..." : "?"), "link" },
                new object[] { "dest", "Internet", lvNet, lvNet == 3 && Cfg.NetSec == 0 ? "off" : lvNet == 0 ? "fine" : lvNet == 1 ? "slow" : lvNet == 2 ? "problem" : "checking...", "dest" } };   /* 2 Dec: "fine", not "OK" - "OK" is the button's word in the tables (Aceptar, موافق, 确定) */
            foreach (var it in items)
            {
                int lv = (int)it[2]; string t = L.T((string)it[1]) + "  ·  " + L.T((string)it[3]); var ts = g.MeasureString(t, Draw.fBtn);
                var cr = new RectangleF(x, y, ts.Width + 50 * S, 30 * S);
                Theme.Fill(g, cr, 15 * S, lv >= 0 && lv <= 2 ? Theme.LvSoft(lv) : Theme.Soft);
                Draw.LvDot(g, lv, cr.X + 12 * S, cr.Y + 10 * S, 10 * S, 10 * S);
                Kit.Icon(g, (string)it[0], new RectangleF(cr.X + 27 * S, cr.Y + 7 * S, 16 * S, 16 * S), lv >= 0 && lv <= 2 ? Theme.LvText(lv) : Theme.Muted);
                using (var b = new SolidBrush(lv >= 1 && lv <= 2 ? Theme.LvText(lv) : Theme.Ink)) Draw.Str(g, t, Draw.fBtn, b, cr.X + 47 * S, cr.Y + (cr.Height - ts.Height) / 2);
                string go = (string)it[4]; Act(pathPanel, cr, delegate { tab = go; ShowTab(); SyncNav(); }, t);   /* screen readers hear "PC · fine" */ Hint(pathPanel, cr, "path." + it[1]);
                x += cr.Width + 10 * S;
            }
            if (!SideLook) PaintVerdict(g, pathPanel, x + 10 * S, r.Height / 2f, r.Width - (onlineChip.Visible ? onlineChip.Width + 40 * S : 20 * S));
        }
        static int PathHeight { get { return SideLook && !Online.On ? 0 : Sc(58); } }   /* 24 Nov (Adeeb: "details feel spamming"): the big path strip repeated Home's card - the status strip only, always */
        void OpenSettingsAt(string sec)
        {
            tab = "settings"; ShowTab(); SyncNav();
            if (SetSections.Contains(sec)) { setSec = sec; if (settingsSearch != null) settingsSearch.Box.Text = ""; settingsCanvas.AutoScrollPosition = Point.Empty; settingsCanvas.Invalidate(); }
        }

        // ---------- your own tabs (11.11b): "name=kind:id;kind:id" separated by "|" in Cfg.MyTabs, up to 3, up to 24 items each
        sealed class MineTab { public string Id, Name; public List<string> Items = new List<string>(); }
        static List<MineTab> MyTabs()
        {
            var l = new List<MineTab>(); int n = 0;
            foreach (var part in (Cfg.MyTabs ?? "").Split('|'))
            {
                int eq = part.IndexOf('='); if (eq <= 0) continue;
                string name = part.Substring(0, eq).Trim(); if (name == "" || name.Length > 24) continue;
                var t = new MineTab { Id = "mine" + (++n).ToString(CultureInfo.InvariantCulture), Name = name };
                foreach (var it in part.Substring(eq + 1).Split(';')) { var s = it.Trim(); if (s.Length > 0 && s.Length < 200 && t.Items.Count < 24 && !t.Items.Contains(s)) t.Items.Add(s); }
                l.Add(t); if (n == 3) break;
            }
            return l;
        }
        static MineTab MyTab(string id) { return MyTabs().FirstOrDefault(t => t.Id == id); }
        static void SaveMyTabs(List<MineTab> l)
        {
            Cfg.MyTabs = string.Join("|", l.Take(3).Select(t => t.Name.Replace("|", " ").Replace("=", " ").Replace(";", " ") + "=" + string.Join(";", t.Items.Select(i => i.Replace("|", " ").Replace(";", " ")))));
            Cfg.Save();
        }
        // pin something to a tab of your own (the first one, made if there's none)
        public void PinToMine(string item)
        {
            var l = MyTabs(); if (l.Count == 0) l.Add(new MineTab { Id = "mine1", Name = L.T("My tab") });
            var t = l[0]; if (!t.Items.Contains(item) && t.Items.Count < 24) t.Items.Add(item);
            SaveMyTabs(l);
            if (!Cfg.NavClean(Cfg.Nav).Split(',').Contains("mine1")) { Cfg.Nav = Cfg.NavClean(Cfg.Nav + ",mine1"); Cfg.Save(); }
            ApplyLayout();
        }
        DB mineCanvas; Panel minePage;
        Panel BuildMinePage()
        {
            minePage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            mineCanvas = new DB { Name = "mineCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            mineCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintMine(e.Graphics); }; Wire(mineCanvas);
            minePage.Controls.Add(mineCanvas); return minePage;
        }
        void PaintMine(Graphics g)
        {
            g.TranslateTransform(mineCanvas.AutoScrollPosition.X, mineCanvas.AutoScrollPosition.Y); Begin(mineCanvas);
            var t = MyTab(curMine); float x = 24 * S, y = 18 * S, w = mineCanvas.ClientSize.Width - 48 * S;
            if (t == null) { y = Kit.Header(g, x, y, w, "star", "Your tab", "Pin tools here from any tool page or search result.", "mine"); return; }
            y = Kit.Header(g, x, y, w, "star", t.Name, L.T("Your own tab - one click to what you use most."), "mine");
            if (t.Items.Count == 0)
            {
                using (var m = new SolidBrush(Theme.Muted)) Draw.Str(g, L.T("Nothing pinned yet. Open a tool and press the pin, or pin a search result."), Draw.fBody, m, x, y + 8 * S);
                mineCanvas.AutoScrollMinSize = new Size(0, (int)(y + 60 * S)); return;
            }
            int cols = Math.Max(1, (int)(w / (300 * S))); float cw = (w - (cols - 1) * 12 * S) / cols, ch = 64 * S; int i = 0;
            foreach (var it in t.Items)
            {
                string title, icon, acc; Action go = MineTarget(it, out title, out icon, out acc); if (go == null) continue;
                var r = new RectangleF(x + (i % cols) * (cw + 12 * S), y + (i / cols) * (ch + 12 * S), cw, ch);
                Kit.Tile(g, r, icon, title, null, acc, false, -1); ActNamed(mineCanvas, r, go, title);
                var xr = new RectangleF(r.Right - 26 * S, r.Y + 8 * S, 18 * S, 18 * S);   /* unpin */
                using (var m = new SolidBrush(Theme.Muted)) Draw.Str(g, "×", Draw.fHead, m, xr.X + 3 * S, xr.Y - 3 * S);
                string item = it; ActNamed(mineCanvas, xr, delegate { var l = MyTabs(); var tt = l.FirstOrDefault(z => z.Id == curMine); if (tt == null) return; int ix = tt.Items.IndexOf(item); if (ix < 0) return; string tid = tt.Id; tt.Items.RemoveAt(ix); SaveMyTabs(l); mineCanvas.Invalidate();
                    OfferUndo(string.Format(CultureInfo.CurrentCulture, L.T("{0} is unpinned."), title), delegate { var l2 = MyTabs(); var t2 = l2.FirstOrDefault(z => z.Id == tid); if (t2 == null || t2.Items.Contains(item)) return; t2.Items.Insert(Math.Min(ix, t2.Items.Count), item); SaveMyTabs(l2); mineCanvas.Invalidate(); }); }, L.T("Unpin") + " " + title);
                i++;
            }
            mineCanvas.AutoScrollMinSize = new Size(0, (int)(y + ((i + cols - 1) / cols) * (ch + 12 * S) + 30 * S));
        }
        // "tool:mtr", "nav:security", "site:github.com", "set:Wi-Fi watch"
        Action MineTarget(string item, out string title, out string icon, out string acc)
        {
            title = item; icon = "star"; acc = "mine";
            int c = item.IndexOf(':'); if (c <= 0) return null;
            string kind = item.Substring(0, c), id = item.Substring(c + 1);
            switch (kind)
            {
                case "tool":
                    var tl = Tools2().FirstOrDefault(z => z.Id == id); if (tl == null) return null;
                    title = tl.Title; icon = "tool"; acc = "toolbox"; return delegate { tab = "toolbox"; ShowTab(); EnsureToolbox(); OpenTool(id); SyncNav(); };
                case "nav":
                    if (!NavInfo.ContainsKey(id)) return null; title = NavName(id); icon = NavIcon(id); acc = NavAccent(id); return delegate { OpenNav(id); };
                case "site":
                    title = id; icon = "dest"; acc = "dest"; return delegate { tab = "dest"; ShowTab(); destBox.Box.Text = id; StartDest(); SyncNav(); };
                case "set":
                    title = id; icon = "settings"; acc = "reports"; return delegate { tab = "settings"; ShowTab(); if (settingsSearch != null) settingsSearch.Box.Text = id; SyncNav(); };
            }
            return null;
        }
    }
}
