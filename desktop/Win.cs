// AdeeboMeter's window on Linux - the frame: side bar, top line, tabs, foot, scrolling, keys and the search. The measures are the Windows
// window's (src/Ui/FullView.Nav.cs, FullView.Paint.cs); the look itself is the same code (src/Look).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace AdeeboMeter
{
    enum Key { None, Tab, BackTab, Enter, Esc, Up, Down, Left, Right, PageUp, PageDown, Home, End, Back, Delete, SelectAll, Copy, Paste, Search, ZoomIn, ZoomOut, ZoomBase }
    sealed class Field { public string Name, Text = "", Hint = ""; public int At; public bool All, Secret; public Action Enter = delegate { }; }

    static partial class Win
    {
        sealed class Hit { public RectangleF R, Full; public Action Go; public string Name, Said; public Field F; }
        static string part = ""; static readonly Dictionary<string, int> twin = new Dictionary<string, int>();   /* two buttons may read the same: each has a name of its own for the keyboard - its part of the window, and which one it is */
        static float S { get { return Draw.S; } }
        public static string Tab = "today"; static readonly Dictionary<string, float> scroll = new Dictionary<string, float>(), need = new Dictionary<string, float>();
        static List<Hit> hits = new List<Hit>(); static PointF mouse = new PointF(-1, -1); static string focus = ""; static Field field; static float ox, oy; static RectangleF view, bar; static float W, H, grab = float.NaN; static bool finding; static readonly Field find = new Field { Name = "find" }; static int findAt; static List<Tuple<string, string, string, Action>> found = new List<Tuple<string, string, string, Action>>();
        public static Action Repaint = delegate { }, Close = delegate { }, ThemeChanged = delegate { }; public static Action<string> Copy = delegate { }; public static Func<string, bool> Open = delegate { return false; };
        static Now D { get { return Link.Now; } }
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        // id, name, icon, its pages: id, name
        static readonly object[][] Secs = {
            new object[] { "home", "Home", "home", new[] { "today", "Today", "wrong", "What's wrong?" } },   /* the Windows app's own sections, in its order (30 Dec, Adeeb) */
            new object[] { "net", "My Internet", "world", new[] { "sumnet", "Summary", "traffic", "Internet traffic", "break", "Where's the break?", "outages", "Outages", "dest", "Check a destination", "link", "Your Wi-Fi" } },
            new object[] { "pc", "My PC", "cpu", new[] { "sumpc", "Summary", "health", "Health", "storage", "My storage", "hw", "Hardware", "procs", "What's running", "services", "Services and updates", "log", "System log" } },
            new object[] { "myapps", "My Apps", "app", new[] { "apps", "All apps", "startup", "Start-up" } }, new object[] { "sec", "My Security", "shield", new[] { "sumsec", "Summary", "security", "Checkup", "conn", "Connections", "privacy", "Privacy", "world", "World" } }, new object[] { "machines", "My Machines", "g:pc", new[] { "machines", "Summary", "mcompare", "Compare", "mdetail", "Details" } }, new object[] { "tools", "Toolbox", "tool", new[] { "toolbox", "Toolbox" } }, new object[] { "shell", "Terminal", "shell", new[] { "shell", "Terminal" } }, new object[] { "lab", "Lab", "lab", new[] { "lab", "Network Lab" } },
            new object[] { "gamer", "Gaming", "game", new[] { "gamer", "Gaming" } }, new object[] { "stream", "Streaming", "g:play", new[] { "stream", "Streaming" } }, new object[] { "trade", "Trading", "g:chart", new[] { "trade", "Trading" } }, new object[] { "ai", "AI & Agents", "ai", new[] { "ai", "AI & Agents" } },
            new object[] { "time", "History", "time", new[] { "history", "What's happened", "replay", "Replay a day", "report", "Report for my provider" } }, new object[] { "learn", "Learn", "learn", new[] { "learn", "Lessons", "games", "Games", "terms", "Terms" } }, new object[] { "settings", "Settings", "settings", new[] { "settings", "Settings" } } };
        static object[] SecOf(string tab) { return Secs.First(s => Array.IndexOf((string[])s[3], tab) >= 0); }
        static readonly Dictionary<string, string> lastIn = new Dictionary<string, string>();
        public static void Go(string tab) { lastIn[(string)SecOf(tab)[0]] = tab; if (tab == "toolbox" && Tab == "toolbox") { tool = null; shelf = ""; } if (tab == "learn" && Tab == "learn") { card = lesson = ""; } if (tab == Tab) { plan = null; oneApp = null; oneProg = ""; play = ""; } if (Tab == "dest") walk.Leave(); if (tab != "world" && map != null) { map.Dispose(); map = null; } Tab = tab; field = null; focus = tab == "shell" ? "terminal" : ""; finding = false; picking = false; Repaint(); }

        // ---------- what the pages paint with
        static bool Hot(RectangleF r) { var p = new PointF(mouse.X - ox, mouse.Y - oy); return r.Contains(p) && view.Contains(mouse); }
        static void Act(RectangleF r, string name, Action go) { Put(r, new Hit { Go = go, Name = name }); }
        static void Put(RectangleF r, Hit h) { r.Offset(ox, oy); if (!r.IntersectsWith(view) && view.Width > 0) { if (Tab == "") return; } h.Said = h.Name; if (h.F == null && h.Name != "") { string k0 = part + h.Name; int nth; twin.TryGetValue(k0, out nth); twin[k0] = nth + 1; h.Name = nth == 0 ? k0 : k0 + "\u0001" + nth; } h.Full = r; h.R = view.Width > 0 ? RectangleF.Intersect(r, view) : r;   /* a click takes only what is seen: what is scrolled under the top line isn't there */ hits.Add(h); }
        static StringFormat Nw(StringAlignment a = StringAlignment.Near) { return new StringFormat { FormatFlags = StringFormatFlags.NoWrap | (L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0), Trimming = StringTrimming.EllipsisCharacter, Alignment = a }; }
        static StringFormat Wrap() { return new StringFormat { FormatFlags = L.IsRtl ? StringFormatFlags.DirectionRightToLeft : 0, Trimming = StringTrimming.EllipsisWord }; }
        static void T(Graphics g, string s, Font f, Color c, float x, float y, float w, StringAlignment a = StringAlignment.Near) { using (var b = new SolidBrush(c)) Draw.Str(g, s, f, b, new RectangleF(x, y, Math.Max(1, w), f.GetHeight() + 2), Nw(a)); }
        static float Tw(Graphics g, string s, Font f, Color c, float x, float y, float w) { float h = Draw.Measure(s, f, (int)w).Height; using (var b = new SolidBrush(c)) Draw.Str(g, s, f, b, new RectangleF(x, y, w, h + 4), Wrap()); return h; }
        static float Mw(string s, Font f) { return Draw.Measure(s, f, 0).Width; }
        static RectangleF Mir(RectangleF r, float x, float w) { return L.IsRtl ? new RectangleF(2 * x + w - r.Right, r.Y, r.Width, r.Height) : r; }   /* in Arabic a row stands the other way round */
        static void Ring(Graphics g, RectangleF r, string name, float rad) { if (focus == "") return; var mine = hits.LastOrDefault(z => z.Said == name); if (mine != null && mine.Name == focus) Theme.Stroke(g, RectangleF.Inflate(r, 2 * S, 2 * S), rad + 2 * S, Theme.BlueLine, 2 * S); }
        static RectangleF Btn(Graphics g, string text, float x, float y, bool main, Action go, float min = 0)
        {
            var r = new RectangleF(x, y, Math.Max(min, Mw(text, Draw.fBtn) + 28 * S), 34 * S); var c = Kit.Btn(g, r, main); if (Hot(r)) Theme.Fill(g, r, Kit.RBtn * S, Color.FromArgb(main ? 40 : 14, main ? Color.Black : Theme.Ink));
            T(g, text, Draw.fBtn, c, r.X, y + (r.Height - Draw.fBtn.GetHeight()) / 2, r.Width, StringAlignment.Center); Act(r, text, go); Ring(g, r, text, Kit.RBtn * S); return r;
        }
        static float Pills(Graphics g, float x, float y, float w, string[][] l, string on, Action<string> pick)
        {
            float cx = x; foreach (var p in l) { string t = p[1]; float pw = Mw(t, Draw.fBody) + 26 * S; if (cx + pw > x + w && cx > x) { cx = x; y += 38 * S; } var r = Mir(new RectangleF(cx, y, pw, 30 * S), x, w); var c = Kit.Pick(g, r, p[0] == on); T(g, t, Draw.fBody, c, r.X, y + (30 * S - Draw.fBody.GetHeight()) / 2, pw, StringAlignment.Center); string id = p[0]; Act(r, t, () => pick(id)); Ring(g, r, t, 15 * S); cx += pw + 8 * S; }
            return y + 44 * S;
        }
        // a box to type in
        static void Box(Graphics g, Field f, RectangleF r)
        {
            bool on = field == f; Theme.Fill(g, r, Kit.RBtn * S, Theme.Dark ? Theme.Soft : Theme.Card); Theme.Stroke(g, r, Kit.RBtn * S, on ? Theme.BlueLine : Theme.Line, on ? 2 : 1); float tx = r.X + 10 * S, ty = r.Y + (r.Height - Draw.fInput.GetHeight()) / 2; var st = g.Save(); g.IntersectClip(RectangleF.Inflate(r, -8 * S, 0));
            string real = f.Text; if (f.Secret) f.Text = new string('\u2022', real.Length);   /* a password: dots, here and nowhere else */
            float cw = f.At == 0 ? 0 : g.MeasureString(f.Text.Substring(0, f.At), Draw.fInput, PointF.Empty, StringFormat.GenericTypographic).Width, over = Math.Max(0, cw - (r.Width - 26 * S)), pad = Draw.fInput.Size / 6;
            if (f.Text == "" && f.Hint != "") T(g, f.Hint, Draw.fInput, Theme.Muted, tx, ty, r.Width - 20 * S); if (on && f.All && f.Text != "") using (var sb = new SolidBrush(Theme.RowSel)) g.FillRectangle(sb, tx + pad - over, ty, g.MeasureString(f.Text, Draw.fInput, PointF.Empty, StringFormat.GenericTypographic).Width, Draw.fInput.GetHeight());
            using (var b = new SolidBrush(Theme.Ink)) g.DrawString(f.Text, Draw.fInput, b, tx - over, ty); if (on) using (var p = new Pen(Theme.Ink, Math.Max(1, 1.2f * S))) g.DrawLine(p, tx + pad + cw - over, ty + 1 * S, tx + pad + cw - over, ty + Draw.fInput.GetHeight() - 1 * S);
            f.Text = real; g.Restore(st); Put(r, new Hit { F = f, Name = "box:" + f.Name, Go = () => Into(f) });
        }
        static void Into(Field f) { field = f; f.At = f.Text.Length; f.All = f.Text != "";   /* typing replaces what stood there; an arrow key keeps it */ focus = "box:" + f.Name; Repaint(); }

        // ---------- the whole window
        static readonly Color navText = Theme.C("#C9CED6"), aqua = Theme.C("#7FA6F8");
        static bool Std { get { return Theme.Palette == "standard"; } }
        static Color Navy { get { return Std ? Theme.C(Theme.Dark ? "#090A0C" : "#15181C") : Theme.Dark ? Kit.Mix(Kit.Mix(Theme.Bg, Color.Black, 0.35f), Theme.Blue, 0.05f) : Kit.Mix(Theme.Blue, Color.Black, 0.78f); } }
        public static void Look() { Theme.Apply(Program.WantDark()); }
        public static void Paint(Graphics g, float w, float h)
        {
            Draw.Use(Math.Max(0.8f, Math.Min(Draw.ViewScale, (float)Math.Floor(Math.Min(w / 620, h / 430) * 20) / 20)));   /* a small window: the letters grow only as far as there is room for the menu and a page */ W = w; H = h; twin.Clear(); part = ""; hits = new List<Hit>(); g.Clear(Theme.Page); ox = oy = 0; view = new RectangleF(0, 0, w, h); float nav = 214 * S, foot = 30 * S, top = 62 * S; bool rtl = L.IsRtl; float cx = rtl ? 0 : nav, cw = w - nav;
            part = "side:"; Side(g, new RectangleF(rtl ? w - nav : 0, 0, nav, h)); part = "top:"; var sec = SecOf(Tab); var pages = (string[])sec[3];
            // the top line: where you are, and the search
            string t = L.T((string)sec[1]); float sw = Math.Min(238 * S, cw * 0.4f); T(g, t, Draw.fHero, Theme.Ink, rtl ? cx + sw + 30 * S : cx + 18 * S, (top - Draw.fHero.GetHeight()) / 2, cw - sw - 50 * S);
            var sr = new RectangleF(rtl ? cx + 20 * S : w - 20 * S - sw, 13 * S, sw, 35 * S); Theme.Fill(g, sr, Kit.RBtn * S, Hot(sr) ? Kit.Mix(Theme.Card, Theme.Ink, 0.05f) : Theme.Card); Theme.Stroke(g, sr, Kit.RBtn * S, Theme.Line, 1); float kw = Mw("Ctrl K", Draw.fTiny); Kit.Icon(g, "search", Mir(new RectangleF(sr.X + 12 * S, sr.Y + 9.5f * S, 16 * S, 16 * S), sr.X, sr.Width), Kit.Accent("home"));
            var st = Mir(new RectangleF(sr.X + 34 * S, 0, Math.Max(1, sw - 70 * S - kw), 1), sr.X, sr.Width); if (st.Width > 40 * S) T(g, L.T("Search tools, pages, problems"), Draw.fSmall, Theme.Muted, st.X, sr.Y + (sr.Height - Draw.fSmall.GetHeight()) / 2, st.Width); var kr = Mir(new RectangleF(sr.Right - kw - 22 * S, sr.Y + 8.5f * S, kw + 8 * S, 18 * S), sr.X, sr.Width); Theme.Stroke(g, kr, 4 * S, Theme.Line, 1); T(g, "Ctrl K", Draw.fTiny, Theme.Muted, kr.X, kr.Y + (18 * S - Draw.fTiny.GetHeight()) / 2, kr.Width, StringAlignment.Center); Act(sr, "search", () => Search(true)); Ring(g, sr, "search", Kit.RBtn * S);
            // its pages
            float y = top; if (pages.Length > 2)
            {
                float tx = rtl ? cx + cw - 22 * S : cx + 22 * S; for (int i = 0; i < pages.Length; i += 2)
                {
                    string id = pages[i], n = L.T(pages[i + 1]); float tw = Mw(n, Draw.fBtn) + 28 * S; if (i > 0 && (rtl ? tx - tw < cx + 10 * S : tx + tw > cx + cw - 10 * S)) { tx = rtl ? cx + cw - 22 * S : cx + 22 * S; y += 36 * S; }   /* no room: a second line */
                    var r = new RectangleF(rtl ? tx - tw : tx, y + 7 * S, tw, 32 * S); bool on = id == Tab; if (on) Theme.Fill(g, r, r.Height / 2, Theme.Dark ? Theme.Track : Theme.Card);
                    T(g, n, Draw.fBtn, on || Hot(r) ? Theme.Ink : Theme.Sub, r.X, r.Y + (r.Height - Draw.fBtn.GetHeight()) / 2, tw, StringAlignment.Center); Act(r, n, () => Go(id)); Ring(g, r, n, 16 * S); tx += rtl ? -tw - 8 * S : tw + 8 * S;
                }
                y += 48 * S;
            }
            // the page itself, in its own scrolled view
            part = "";
            view = new RectangleF(cx, y, cw, h - foot - y); float at; scroll.TryGetValue(Tab, out at); float had; if (need.TryGetValue(Tab, out had)) at = Math.Max(0, Math.Min(at, had - view.Height)); scroll[Tab] = at; var clip = g.Save(); g.IntersectClip(view); g.TranslateTransform(cx, y - at); ox = cx; oy = y - at;
            float used = Page(g, 24 * S, 4 * S, cw - 48 * S) + 18 * S; g.Restore(clip); ox = oy = 0; need[Tab] = used; if (at > Math.Max(0, used - view.Height)) { scroll[Tab] = Math.Max(0, used - view.Height); ThreadPool.QueueUserWorkItem(delegate { Repaint(); }); }
            bar = RectangleF.Empty; if (used > view.Height + 1) { float bh = Math.Max(30 * S, view.Height * view.Height / used), by = view.Y + (view.Height - bh) * at / (used - view.Height); bar = new RectangleF(rtl ? view.X + 3 * S : view.Right - 9 * S, by, 6 * S, bh); Theme.Fill(g, bar, 3 * S, !float.IsNaN(grab) || RectangleF.Inflate(bar, 5 * S, 0).Contains(mouse) ? Theme.Rail : Theme.Track); }
            // the foot
            using (var line = new Pen(Theme.Line)) g.DrawLine(line, cx, h - foot + 0.5f, cx + cw, h - foot + 0.5f); float fy = h - foot + (foot - Draw.fBodyB.GetHeight()) / 2; string who = L.T("AdeeboMeter itself"), how = Self(); float ww = Mw(who, Draw.fBodyB);
            T(g, who, Draw.fBodyB, Theme.Ink, rtl ? cx + cw - 20 * S - ww : cx + 20 * S, fy, ww + 4); if (cw > ww + 70 * S + Mw(how, Draw.fSmall) + Mw(Program.Version, Draw.fSmall)) using (var mb = new SolidBrush(Theme.Muted)) g.DrawString(how, Draw.fSmall, mb, rtl ? cx + cw - 34 * S - ww - Mw(how, Draw.fSmall) : cx + 34 * S + ww, fy); string ver = Program.Version; float vw = Mw(ver, Draw.fSmall); if (cw > ww + vw + 50 * S) T(g, ver, Draw.fSmall, Theme.Muted, rtl ? cx + 20 * S : cx + cw - 20 * S - vw, fy, vw + 4);
            if (finding) Finder(g, w, h);
        }
        static DateTime selfAt; static TimeSpan selfCpu; static string self = "";
        static string Self()
        {
            var now = DateTime.UtcNow; if ((now - selfAt).TotalSeconds < 4) return self; using (var p = System.Diagnostics.Process.GetCurrentProcess()) { var cpu = p.TotalProcessorTime; double pct = selfAt == default(DateTime) ? 0 : 100 * (cpu - selfCpu).TotalSeconds / (now - selfAt).TotalSeconds / Environment.ProcessorCount; self = pct.ToString("0.0", C) + "% CPU     " + (p.WorkingSet64 / 1048576.0).ToString("0", C) + " MB"; selfCpu = cpu; selfAt = now; } return self;
        }
        static void Side(Graphics g, RectangleF r)
        {
            using (var b = new SolidBrush(Navy)) g.FillRectangle(b, r); bool rtl = L.IsRtl; float x = r.X + 10 * S, w = r.Width - 20 * S, y = 56 * S; Color sub = Std ? navText : Kit.Mix(Navy, Color.White, 0.72f);
            Theme.Logo(g, new RectangleF(rtl ? r.Right - 46 * S : r.X + 16 * S, 14 * S, 30 * S, 30 * S), true); var tf = StringFormat.GenericTypographic; float aw = g.MeasureString("Adeebo", Draw.fBig, PointF.Empty, tf).Width, nw = g.MeasureString("AdeeboMeter", Draw.fBig, PointF.Empty, tf).Width, nx = rtl ? r.Right - 58 * S - nw : r.X + 60 * S, ny = 29 * S - Draw.fBig.GetHeight() / 2;
            using (var a = new SolidBrush(Color.White)) using (var m = new SolidBrush(Std ? aqua : Theme.Blue)) { g.DrawString("Adeebo", Draw.fBig, a, nx, ny, tf); g.DrawString("Meter", Draw.fBig, m, nx + aw, ny, tf); }
            float fit = Math.Min(1, (r.Height - y - 58 * S - 50 * S) / ((Shown.Length - 1) * 35 * S)); string cur = (string)SecOf(Tab)[0]; foreach (var s in Shown)
            {
                string id = (string)s[0], name = L.T((string)s[1]); float h = 34 * S * fit;   /* a small window with large letters: the rows move closer, none falls out */ if (id == "net") { y += 5 * S; T(g, L.T("Mine"), Draw.fTiny, Kit.Mix(sub, Navy, 0.42f), x + 12 * S, y, w - 24 * S); y += 18 * S; } if (id == "tools" || id == "time") y += 9 * S; if (id == "settings") { h = 34 * S * Math.Max(fit, 0.7f); y = Math.Max(y + 4 * S, r.Bottom - h - 14 * S); }
                var rr = new RectangleF(x, y, w, h); bool sel = cur == id; if (sel) Theme.Fill(g, rr, 9 * S, Theme.Blue); else if (Hot(rr)) Theme.Fill(g, rr, 9 * S, Kit.Mix(Navy, Color.White, 0.08f)); Color c = sel ? Theme.OnBlue : sub; var ic = Mir(new RectangleF(x + 23 * S - Math.Min(9 * S, h * 0.45f), y + h / 2 - Math.Min(9 * S, h * 0.45f), Math.Min(18 * S, h * 0.9f), Math.Min(18 * S, h * 0.9f)), x, w); Kit.Icon(g, (string)s[2], ic, c); var tr = Mir(new RectangleF(x + 42 * S, 0, w - 66 * S, 1), x, w); T(g, name, Draw.fBtn, c, tr.X, y + (h - Draw.fBtn.GetHeight()) / 2, tr.Width);
                int lv = D.Trouble != "" && id != "sec" ? 0 : id == "net" ? D.Lv("status.level") : id == "pc" ? PcLevel() : id == "sec" ? SafeLevel(SafeNow()) : id == "machines" ? D.Lv("machines.level") : 0; if (lv == 1 || lv == 2) using (var db = new SolidBrush(Theme.C(lv == 2 ? "#FF7A6B" : "#FCD34D"))) g.FillEllipse(db, Mir(new RectangleF(x + w - 20 * S, y + (h - 8 * S) / 2, 8 * S, 8 * S), x, w)); string to; if (!lastIn.TryGetValue(id, out to)) to = ((string[])s[3])[0]; Act(rr, name, () => Go(to)); Ring(g, rr, name, 9 * S); y += h + S;
            }
        }
        static int PcLevel() { int a = D.Lv("health.level"), b = D.Lv("device.level"); return a == 2 || b == 2 ? 2 : a == 1 || b == 1 ? 1 : a == 0 || b == 0 ? 0 : 3; }

        // ---------- Ctrl K
        static bool moved;   /* the mouse counts in the list only once it moves: resting there it never beats what is typed */
        static void Search(bool on) { finding = on; moved = false; if (on) { find.Text = ""; find.At = 0; findAt = 0; find.Hint = L.T("Search tools, pages, problems"); find.Enter = () => { if (findAt < found.Count) { var go = found[findAt].Item4; finding = false; field = null; go(); Repaint(); } }; field = find; focus = "box:find"; } else { field = null; focus = ""; } Repaint(); }
        static void Finder(Graphics g, float w, float h)
        {
            using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillRectangle(b, 0, 0, w, h); hits.Clear(); Act(new RectangleF(0, 0, w, h), "", () => Search(false)); float bw = Math.Min(560 * S, w - 60 * S), x = (w - bw) / 2, y = 80 * S; var all = new List<Tuple<string, string, string, Action>>();
            foreach (var s in Shown) { var p = (string[])s[3]; for (int i = 0; i < p.Length; i += 2) { string id = p[i]; all.Add(Tuple.Create(L.T(p[i + 1]), p.Length > 2 ? L.T((string)s[1]) : "", (string)s[2], (Action)(() => Go(id)))); } } foreach (var t in Tools.All) { var q = t; all.Add(Tuple.Create(L.T(t.Name), L.T(t.In == "" ? "Toolbox" : t.In), t.Icon, (Action)(() => { Go("toolbox"); Pick(q); }))); } foreach (var t in Lessons.All) { var q = t; all.Add(Tuple.Create(L.T(t["title"]), L.T("Learn"), "learn", (Action)(() => OpenLesson(q.Id)))); }
            string f = find.Text.Trim(); found = all.Where(a => f == "" || (a.Item1 + " " + a.Item2).IndexOf(f, StringComparison.CurrentCultureIgnoreCase) >= 0).Concat(f == "" ? all.Take(0) : Tools.All.Where(t => t.Words.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0).Select(t => all.First(a => a.Item1 == L.T(t.Name)))).Distinct().Take(9).ToList(); findAt = Math.Max(0, Math.Min(findAt, found.Count - 1));
            float rh = 42 * S, bh = 68 * S + Math.Max(1, found.Count) * rh + 8 * S; var box = new RectangleF(x, y, bw, bh); Kit.Shadow(g, box, 16 * S); Theme.Fill(g, box, 16 * S, Theme.Card); Act(box, "", () => { }); Box(g, find, new RectangleF(x + 14 * S, y + 14 * S, bw - 28 * S, 40 * S)); y += 66 * S; if (found.Count == 0) T(g, L.T("Nothing matches - try another word."), Draw.fBody, Theme.Muted, x + 24 * S, y + 10 * S, bw - 48 * S);
            for (int i = 0; i < found.Count; i++) { var a = found[i]; var r = new RectangleF(x + 8 * S, y, bw - 16 * S, rh - 2 * S); if (moved && Hot(r)) findAt = i; if (i == findAt) Theme.Fill(g, r, 9 * S, Theme.RowSel); Ico(g, a.Item3, Mir(new RectangleF(r.X + 14 * S, y + 11 * S, 18 * S, 18 * S), r.X, r.Width), Kit.Accent("home")); var q = Mir(new RectangleF(r.X + 44 * S, 0, r.Width - 200 * S, 1), r.X, r.Width); T(g, a.Item1, Draw.fBodyB, Theme.Ink, q.X, y + (rh - Draw.fBodyB.GetHeight()) / 2, q.Width); q = Mir(new RectangleF(r.Right - 150 * S, 0, 140 * S, 1), r.X, r.Width); T(g, a.Item2, Draw.fSmall, Theme.Muted, q.X, y + (rh - Draw.fSmall.GetHeight()) / 2, q.Width, StringAlignment.Far); var go = a.Item4; Act(r, a.Item1, () => { finding = false; field = null; go(); }); y += rh; }
        }
        static void Ico(Graphics g, string n, RectangleF r, Color c) { if (n.StartsWith("g:", StringComparison.Ordinal)) Glyphs.Draw(g, n.Substring(2), r, c); else Kit.Icon(g, n, r, c); }

        // ---------- the mouse and the keys. Each answers: is there something to redraw?
        static int hotAt = -2;
        static int At(PointF p) { for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(p) && (finding || hits[i].R.Bottom > 0)) return i; return -1; }
        public static bool Hand { get { int i = At(mouse); return i >= 0 && hits[i].F == null && hits[i].Name != ""; } } public static bool Beam { get { int i = At(mouse); return i >= 0 && hits[i].F != null; } }
        public static bool Move(float x, float y)
        {
            moved = moved || Math.Abs(mouse.X - x) + Math.Abs(mouse.Y - y) > 0.5f; mouse = new PointF(x, y); if (TermMove(x, y)) return true; if (walk.Drag(x, y)) return false; if (!float.IsNaN(grab)) { float used = need[Tab]; scroll[Tab] = Math.Max(0, Math.Min(used - view.Height, (y - grab - view.Y) * (used - view.Height) / Math.Max(1, view.Height - bar.Height))); return true; }
            int i = At(mouse) * 2 + (RectangleF.Inflate(bar, 5, 0).Contains(mouse) ? 1 : 0); if (i == hotAt) return false; hotAt = i; return true;
        }
        public static void Down(float x, float y) { mouse = new PointF(x, y); if (!bar.IsEmpty && RectangleF.Inflate(bar, 5, 0).Contains(mouse) && !finding) { grab = y - bar.Y; return; } if (TermDown(x, y)) return; if (OnWalk && walk.Down(x, y)) { field = null; focus = ""; return; } int i = At(mouse); var f = i < 0 ? null : hits[i].F; if (f == null && !finding) { field = null; focus = ""; } if (i >= 0) { var h = hits[i]; if (f != null) { Into(f); if (f.Text != "") f.All = true; } else h.Go(); } Repaint(); }
        public static void Up() { grab = float.NaN; picking = false; walk.Up(); }
        public static void Wheel(float d) { if (finding || TermWheel(d) || OnWalk && walk.Wheel(mouse.X, mouse.Y, d)) return; Scroll(-d * 90 * S); }
        static void Scroll(float d) { float used, at; if (!need.TryGetValue(Tab, out used)) return; scroll.TryGetValue(Tab, out at); float to = Math.Max(0, Math.Min(Math.Max(0, used - view.Height), at + d)); if (to == at) return; scroll[Tab] = to; Repaint(); }
        public static void Type(string s)
        {
            if (field == null || string.IsNullOrEmpty(s)) return; moved = false; s = new string(s.Where(c => !char.IsControl(c)).ToArray()); var f = field; if (f.All) { f.Text = ""; f.At = 0; f.All = false; } if (f.Text.Length + s.Length > 300) return; f.Text = f.Text.Insert(f.At, s); f.At += s.Length; Repaint();
        }
        static void Zoom(int to) { Cfg.Zoom = Math.Max(80, Math.Min(175, to)); Cfg.Save(); Draw.ClearMeasured(); if (Corner.Shown) { Corner.Set(false); Corner.Set(true); } Repaint(); }
        public static void Press(Key k)
        {
            switch (k) { case Key.Search: Search(!finding); return; case Key.ZoomIn: Zoom(Cfg.Zoom + 10); return; case Key.ZoomOut: Zoom(Cfg.Zoom - 10); return; case Key.ZoomBase: Zoom(100); return; case Key.Esc: if (finding) Search(false); else if (field != null) { field = null; focus = ""; } else if (Tab == "toolbox") Back(); else if (Tab == "wrong" && plan != null || Tab == "apps" && oneApp != null || Tab == "procs" && oneProg != "" || Tab == "games" && play != "") Go(Tab); else LearnBack(); Repaint(); return; }
            if (finding && (k == Key.Up || k == Key.Down || k == Key.Tab || k == Key.BackTab)) { findAt += k == Key.Up || k == Key.BackTab ? -1 : 1; moved = false; Repaint(); return; }
            if (k == Key.Tab || k == Key.BackTab)
            {
                var l = hits.Where(h => h.Name != "").ToList(); if (l.Count == 0) return; int i = l.FindIndex(h => h.Name == focus); i = i < 0 ? k == Key.Tab ? 0 : l.Count - 1 : (i + (k == Key.Tab ? 1 : l.Count - 1)) % l.Count; focus = l[i].Name; field = l[i].F; if (field != null) field.At = field.Text.Length; var r = l[i].Full;
                if (!finding && r.X >= view.X && r.Right <= view.Right + 1 && (r.Bottom > view.Bottom || r.Y < view.Y) && need.ContainsKey(Tab) && r.Y > 62 * S) Scroll(r.Bottom > view.Bottom ? r.Bottom - view.Bottom + 12 * S : r.Y - view.Y - 12 * S); Repaint(); return;
            }
            var f = field; if (f != null)
            {
                bool all = f.All; f.All = false; switch (k)
                {
                    case Key.Enter: f.Enter(); break; case Key.Left: if (f.At > 0) f.At--; break; case Key.Right: if (f.At < f.Text.Length) f.At++; break; case Key.Home: f.At = 0; break; case Key.End: f.At = f.Text.Length; break; case Key.SelectAll: f.All = true; break; case Key.Copy: if (f.Text != "") Copy(f.Text); f.All = all; break;
                    case Key.Back: if (all) { f.Text = ""; f.At = 0; } else if (f.At > 0) { int n = f.At > 1 && char.IsLowSurrogate(f.Text[f.At - 1]) ? 2 : 1; f.At -= n; f.Text = f.Text.Remove(f.At, n); } break; case Key.Delete: if (all) { f.Text = ""; f.At = 0; } else if (f.At < f.Text.Length) f.Text = f.Text.Remove(f.At, 1); break;
                    case Key.PageUp: Scroll(-view.Height * 0.9f); break; case Key.PageDown: Scroll(view.Height * 0.9f); break;
                }
                Repaint(); return;
            }
            if ((k == Key.Left || k == Key.Right) && Tab == "dest" && walk.Live) { walk.Turn(k == Key.Left ? -1 : 1); return; }   /* a step back or on */
            switch (k) { case Key.Enter: var h = hits.LastOrDefault(z => z.Name == focus && focus != ""); if (h != null) { h.Go(); Repaint(); } break; case Key.Up: Scroll(-50 * S); break; case Key.Down: Scroll(50 * S); break; case Key.PageUp: Scroll(-view.Height * 0.9f); break; case Key.PageDown: Scroll(view.Height * 0.9f); break; case Key.Home: Scroll(-1e7f); break; case Key.End: Scroll(1e7f); break; }
        }
        public static bool Typing { get { return field != null; } }
    }
}
