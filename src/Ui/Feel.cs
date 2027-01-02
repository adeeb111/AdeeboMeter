// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== the everyday effects (2 Jan 2027): hover, press, markers that slide
    // An amount from 0 to 1 on its way to a goal. Turned round half way it goes back from where it is. The clock counts at most 40 ms a
    // frame: a page that takes long to open delays the movement, it never swallows it.
    sealed class Ease
    {
        readonly Control c; readonly string key; readonly Action paint; float from, goal, v; double gone, ms; int last; bool runs;
        public Ease(Control c, string key, Action paint) { this.c = c; this.key = key; this.paint = paint; }
        public float V { get { return v; } } public float Goal { get { return goal; } } public bool Moving { get { return runs; } }
        // nothing eases: Motion off, the keyboard, a window that isn't there yet, the self-test (unless it asks)
        internal static bool Instant(Control c, bool travels)
        {
            int lv = Motion.Level; return lv == 0 || travels && lv < 2 || Motion.ByKey || SelfTest.Running && Motion.TestLevel < 0 || c == null || c.IsDisposed || !c.IsHandleCreated;
        }
        public void Set(float to) { goal = to; if (runs) Motion.Stop(c, key); if (v != to) { v = to; paint(); } }
        // travels: something moves across the screen (not with Reduced), else it only changes colour
        public void Go(float to, double time, bool travels = false)
        {
            if (to == goal && (runs || v == to)) return; if (Instant(c, travels)) { Set(to); return; }
            goal = to; from = v; gone = travels ? 16 : 0; ms = time; last = Environment.TickCount; if (travels) { v = from + (goal - from) * Motion.Out(gone / ms); paint(); } if (runs) return;   /* on its way before the page it opens has loaded */
            runs = true; Motion.Run(c, key, Step, delegate { runs = false; if (v != goal) { v = goal; if (!c.IsDisposed) paint(); } }, travels ? 15 : 30);
        }
        bool Step()
        {
            int now = Environment.TickCount; gone += Math.Min(40, Math.Max(1, unchecked(now - last))); last = now;
            v = gone >= ms ? goal : from + (goal - from) * Motion.Out(gone / ms); paint(); return gone < ms;
        }
    }

    // hover and press of a control we draw ourselves: the colour comes in 0.1 s, a press is there at once and lets go in 0.12 s. A finger has no hover
    sealed class Feel
    {
        readonly Ease hot, down;
        public Feel(Control c) { hot = new Ease(c, "hot", c.Invalidate); down = new Ease(c, "down", c.Invalidate); }
        public float Hot { get { return hot.V; } } public float Down { get { return down.V; } }
        public void Enter() { if (!TouchPan.Finger()) hot.Go(1, Motion.Hover); }
        public void Leave() { hot.Go(0, Motion.Hover); down.Go(0, Motion.Press); }
        public void Press() { down.Set(1); }
        public void Lift() { down.Go(0, Motion.Press); }
        public void Clear() { hot.Set(0); down.Set(0); }
    }

    // the same for what a page paints (Kit.Btn, Pick, Chip, the side bar's rows): they say where they are while they paint, the mouse looks it
    // up, and only that one is drawn again. Also the two things a painted button can show: the hold-to-delete fill and the green "done"
    static class Areas
    {
        static Control now; static bool keep;   /* the page being painted, and whether what it paints is listed (a live spot's isn't) */
        static readonly Dictionary<Control, List<RectangleF>> at = new Dictionary<Control, List<RectangleF>>();
        sealed class Spot { public Control C; public RectangleF R; public Ease Hot, Down; }
        static Spot on, off;   /* under the mouse; the one just left, still fading */
        public static void Begin(Control c, bool list) { now = c; keep = list; if (!list) return; List<RectangleF> l; if (at.TryGetValue(c, out l)) l.Clear(); else { at[c] = new List<RectangleF>(); c.Disposed += delegate { Forget(c); }; } }   /* a closed window is let go */
        public static void End() { now = null; }
        public static void Forget(Control c) { at.Remove(c); if (on != null && on.C == c) on = null; if (off != null && off.C == c) off = null; if (now == c) now = null; if (doneC == c) { doneC = null; done = null; } if (holdC == c) { Motion.Stop(c, "hold"); holdC = null; holdGo = null; holdBack = null; hold = 0; } }
        internal static int Count(Control c) { List<RectangleF> l; return at.TryGetValue(c, out l) ? l.Count : 0; }
        internal static float HotNow { get { return on == null ? 0 : on.Hot.V; } } internal static RectangleF HotAt { get { return on == null ? RectangleF.Empty : on.R; } }
        static bool Same(RectangleF a, RectangleF b) { return Math.Abs(a.X - b.X) < 3 && Math.Abs(a.Y - b.Y) < 3 && Math.Abs(a.Right - b.Right) < 3 && Math.Abs(a.Bottom - b.Bottom) < 3; }
        // where r is on the page's control (the page scrolls, and in Arabic it is mirrored)
        internal static RectangleF Client(Graphics g, RectangleF r)
        {
            using (var m = g.Transform) { if (m.IsIdentity) return r; var p = new[] { r.Location, new PointF(r.Right, r.Bottom) }; m.TransformPoints(p); return RectangleF.FromLTRB(Math.Min(p[0].X, p[1].X), Math.Min(p[0].Y, p[1].Y), Math.Max(p[0].X, p[1].X), Math.Max(p[0].Y, p[1].Y)); }
        }
        // called by what paints a button, after its fill and before its edge and words
        public static void Tint(Graphics g, RectangleF r, float rad, Color ink)
        {
            if (now == null) return; List<RectangleF> l; var q = Client(g, r); if (keep && at.TryGetValue(now, out l) && l.Count < 500) l.Add(q);
            if (Theme.HighContrast) return; float a = 0;
            foreach (var s in new[] { on, off }) if (s != null && s.C == now && Same(s.R, q)) a = Math.Max(a, 0.06f * s.Hot.V + 0.08f * s.Down.V);
            if (a > 0.002f) Theme.Fill(g, r, rad, Color.FromArgb((int)(255 * a), ink));
            if (doneC == now && done != null && done.V > 0.01f && q.Contains(doneAt)) Theme.Fill(g, r, rad, Color.FromArgb((int)(90 * done.V), Theme.Green));
            if (holdC == now && hold > 0.001f && Same(holdR, q))
            {
                var st = g.Save(); float w = r.Width * hold; g.SetClip(new RectangleF(L.IsRtl && g.Transform.Elements[0] > 0 ? r.Right - w : r.X, r.Y - 1, w, r.Height + 2), CombineMode.Intersect);
                Theme.Fill(g, r, rad, Color.FromArgb(110, Theme.Red)); g.Restore(st);
            }
        }
        static void Draw1(Control c, RectangleF r) { if (c != null && !c.IsDisposed && c.IsHandleCreated) c.Invalidate(Rectangle.Ceiling(RectangleF.Inflate(r, 2, 2))); }
        // the mouse is over this click area (empty: over none)
        public static void Over(Control c, RectangleF act)
        {
            RectangleF hit = RectangleF.Empty; List<RectangleF> l; if (act.Width > 0 && at.TryGetValue(c, out l)) foreach (var r in l) if (Same(r, act)) { hit = r; break; }
            if (hit.Width <= 0) { if (on != null && on.C == c) Left(); return; }
            if (on != null && on.C == c && Same(on.R, hit)) return; if (on != null) Left(); if (TouchPan.Finger()) return;
            on = Make(c, hit); Go(on.Hot, c, 1, Motion.Hover);
        }
        static Spot Make(Control c, RectangleF r) { var s = new Spot { C = c, R = r }; string k = "area" + (int)r.X + "," + (int)r.Y; s.Hot = new Ease(c, k, delegate { Draw1(c, r); }); s.Down = new Ease(c, k + "d", delegate { Draw1(c, r); }); return s; }
        // a page that takes long to draw changes in one step, as its wheel does
        static void Go(Ease e, Control c, float to, double ms) { var db = c as DB; if (db != null && db.LastFullPaintMs > 16) e.Set(to); else e.Go(to, ms); }
        static void Left() { if (off != null) { off.Hot.Set(0); off.Down.Set(0); } off = on; on = null; Go(off.Hot, off.C, 0, Motion.Hover); Go(off.Down, off.C, 0, Motion.Press); }
        public static void Press(Control c, RectangleF act) { if (on == null || on.C != c) { List<RectangleF> l; if (!at.TryGetValue(c, out l)) return; var r = l.FirstOrDefault(z => Same(z, act)); if (r.Width <= 0) return; if (off != null) { off.Hot.Set(0); off.Down.Set(0); } off = Make(c, r); off.Down.Set(1); return; } on.Down.Set(1); }
        public static void Lift() { if (on != null) Go(on.Down, on.C, 0, Motion.Press); if (off != null) Go(off.Down, off.C, 0, Motion.Press); }

        // ---------- done: the button that copied turns green for a moment, its word says it too
        static Control doneC; static PointF doneAt; static Ease done;
        public static void Done(Control c, Point p)
        {
            if (Ease.Instant(c, false)) return; if (done != null) done.Set(0); doneC = c; doneAt = p;
            done = new Ease(c, "done", delegate { List<RectangleF> l; if (at.TryGetValue(c, out l)) foreach (var r in l) if (r.Contains(p)) Draw1(c, r); }); done.Set(1); done.Go(0, 700);
        }

        // ---------- hold: the red fills the button while it is held; all the way does it, letting go before that does nothing
        public const double HoldMs = 900, HoldWait = 220;
        static Control holdC; static RectangleF holdR; static float hold; static DateTime holdAt; static Action holdGo; static Ease holdBack;
        public static bool Held;   /* the hold ran out or was let go late: the click that follows is not a click */
        public static void Hold(Control c, RectangleF r, Action go)
        {
            Held = false; HoldEnd(false); holdC = c; holdR = r; holdGo = go; holdAt = DateTime.UtcNow; hold = 0;
            Motion.Run(c, "hold", delegate
            {
                double ms = (DateTime.UtcNow - holdAt).TotalMilliseconds - HoldWait; if (ms < 0) return true; Held = ms > 300;   /* a slow click is still a click */
                hold = Motion.Level == 0 ? 1 : (float)Math.Min(1, ms / HoldMs); Draw1(c, holdR); if (ms < HoldMs) return true;
                var a = holdGo; holdGo = null; hold = 0; Draw1(c, holdR); if (a != null) a(); return false;
            }, delegate { if (holdGo != null) HoldEnd(true); });
        }
        public static void HoldEnd(bool back)
        {
            if (holdC == null) return; var c = holdC; holdGo = null; Motion.Stop(c, "hold"); if (hold <= 0) return;
            if (!back) { hold = 0; Draw1(c, holdR); return; }
            float was = hold; holdBack = new Ease(c, "holdback", delegate { hold = was * holdBack.V; Draw1(c, holdR); }); holdBack.Set(1); holdBack.Go(0, 180); if (!holdBack.Moving) { hold = 0; Draw1(c, holdR); }
        }
        internal static float HoldNow { get { return hold; } }
    }

    // text put on the clipboard by a button: the button that did it shows it (FullView.Wire)
    static class Clip { public static bool Done; public static void Text(string s) { Clipboard.SetText(s); Done = true; } }

    // a menu or a small sheet opens out of its button: it is there at once, its far edge follows in 0.18 s. From the keyboard, Reduced or Off: just there
    static class Reveal
    {
        // end: what the shape is when it is open (null = no shape)
        public static void Open(Control c, bool up, Action end = null)
        {
            Action done = end ?? delegate { Shape(c, null); }; if (Ease.Instant(c, true)) { done(); return; }
            float t = 0; double gone = 0; int last = Environment.TickCount; int w = c.Width, h = c.Height; Action show = delegate { int k = (int)(h * (0.35f + 0.65f * t)); Shape(c, new Region(new Rectangle(0, up ? h - k : 0, w, k))); }; show();
            Motion.Run(c, "open", delegate { int n = Environment.TickCount; gone += Math.Min(40, Math.Max(1, unchecked(n - last))); last = n; t = Motion.Out(gone / Motion.Menu); if (gone < Motion.Menu) show(); return gone < Motion.Menu; }, delegate { if (!c.IsDisposed) done(); });
        }
        static void Shape(Control c, Region r) { var old = c.Region; c.Region = r; if (old != null) old.Dispose(); }
    }

    // the row of page tabs: the quiet pill under the open one slides to the next. The tabs are windows of their own, so each draws its part of it
    sealed class TabRow : FlowLayoutPanel
    {
        readonly Ease go; RectangleF a, b; int top, bottom;
        public TabRow() { DoubleBuffered = true; go = new Ease(this, "tab", delegate { Invalidate(new Rectangle(0, top, Width, bottom - top), true); }); }
        public bool Slides { get { return go.Moving; } }
        static RectangleF Of(Control c) { float S = Draw.S; return new RectangleF(c.Left + 1 * S, c.Top + 4 * S, c.Width - 3 * S, c.Height - 10 * S); }
        public RectangleF Pill { get { float t = go.V; return new RectangleF(a.X + (b.X - a.X) * t, a.Y, a.Width + (b.Width - a.Width) * t, a.Height); } }
        // how much of this tab the pill covers, 0..1
        public float Cover(Control c) { var p = Pill; float w = Math.Min(p.Right, c.Right) - Math.Max(p.X, c.Left); return Math.Max(0, Math.Min(1, w / Math.Max(1, c.Width - 3 * Draw.S))); }
        public void Slide(Control was, Control to)
        {
            if (was == null || to == null || was == to || was.Parent != this || to.Parent != this || was.Top != to.Top || Theme.HighContrast || !Visible) { go.Set(1); return; }
            var from = go.Moving ? Pill : Of(was); if (from.Y != Of(to).Y) from = Of(was); go.Set(1); a = from; b = Of(to); top = to.Top; bottom = to.Bottom; go.Set(0); go.Go(1, Motion.Menu, true);
        }
        internal static void Fill(Graphics g, RectangleF r) { Theme.Fill(g, r, r.Height / 2, Theme.HighContrast ? SystemColors.Window : Theme.Dark ? Theme.Track : Theme.Card); if (Theme.HighContrast) Theme.Stroke(g, r, r.Height / 2, SystemColors.Highlight, 2 * Draw.S); }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); if (!Slides) return; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; Fill(e.Graphics, Pill); }
    }

    // "Unpinned. Undo" at the foot of the window: only inside it, after something you did yourself. It waits while you point at it or stand on it
    sealed class UndoBar : Panel
    {
        readonly PillButton undo; readonly Timer t = new Timer { Interval = 6000 }; Action back; string say = "";
        public UndoBar()
        {
            DoubleBuffered = true; Visible = false; TabStop = false; AccessibleRole = AccessibleRole.Alert; undo = new PillButton("Undo", PillButton.K.Quiet) { Margin = Padding.Empty }; Controls.Add(undo);
            undo.Click += delegate { Undo(); }; t.Tick += delegate { if (ContainsFocus || RectangleToScreen(ClientRectangle).Contains(Cursor.Position)) { t.Interval = 1500; return; } Put(); };
        }
        public bool Up { get { return Visible && back != null; } }
        public void Undo() { var a = back; Put(); if (a != null) a(); }
        public void Put() { t.Stop(); back = null; bool had = ContainsFocus; Visible = false; if (had && Parent != null) Parent.SelectNextControl(this, true, true, true, true); }
        // text: what was done; bottom: where its lower edge stands
        public void Say(string text, Action a, int centre, int bottom)
        {
            float S = Draw.S; say = text; back = a; AccessibleName = text + " " + L.T("Undo") + " (Ctrl+Z)"; BackColor = Theme.Card; undo.Text = "Undo"; undo.Font = Draw.fBtn;
            int tw = (int)Math.Ceiling(Draw.Measure(text, Draw.fBody, 0).Width), w = tw + undo.Width + (int)(44 * S), h = (int)(52 * S); w = Math.Min(w, Math.Max(undo.Width + (int)(120 * S), Parent.ClientSize.Width - (int)(24 * S)));
            Bounds = new Rectangle(Math.Max(0, centre - w / 2), bottom - h, w, h); undo.Location = new Point(L.IsRtl ? (int)(8 * S) : w - undo.Width - (int)(8 * S), (h - undo.Height) / 2);
            Visible = true; BringToFront(); Invalidate(true); Reveal.Open(this, true); AccessibilityNotifyClients(AccessibleEvents.SystemAlert, -1); t.Stop(); t.Interval = 6000; t.Start();
        }
        protected override void Dispose(bool d) { if (d) t.Dispose(); base.Dispose(d); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; float S = Draw.S; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast; g.Clear(Theme.Card);
            using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1); bool rtl = L.IsRtl; float x = rtl ? undo.Right + 10 * S : 18 * S;
            using (var b = new SolidBrush(Theme.Ink)) using (var f = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap | (rtl ? StringFormatFlags.DirectionRightToLeft : 0) })
                g.DrawString(say, Draw.fBody, b, new RectangleF(x, 0, rtl ? Width - x - 18 * S : undo.Left - x - 8 * S, Height), f);
        }
    }

    sealed partial class FullView
    {
        // the self-test: each everyday effect starts, ends on the same picture as with Motion off, and does nothing for the keyboard
        internal string EverydayCheck()
        {
            var bad = new List<string>(); int lv = Motion.TestLevel, n0 = Motion.Running, open = Cfg.NavOpen; var keep = MyTabs(); string nav = Cfg.Nav;
            Func<Control, Bitmap> pic = c => { var b = new Bitmap(c.Width, c.Height); c.DrawToBitmap(b, new Rectangle(Point.Empty, c.Size)); return b; };
            int from = 0; Func<Bitmap, Bitmap, bool> same = (a, b) => { for (int y = from; y < a.Height; y += 2) for (int x = 0; x < a.Width; x += 2) if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false; return true; };
            Action<int> run = ms => { var w = System.Diagnostics.Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { Application.DoEvents(); System.Threading.Thread.Sleep(2); } };
            Action<string> rest = what => { var w = System.Diagnostics.Stopwatch.StartNew(); while (Motion.Running > n0 && w.ElapsedMilliseconds < 4000) { Application.DoEvents(); System.Threading.Thread.Sleep(2); } if (Motion.Running > n0) bad.Add(what + " never ends"); };
            try
            {
                Cfg.NavOpen = 2; Motion.TestLevel = 0; OpenNav("home"); Application.DoEvents(); pic(sideNav).Dispose();
                var ids = navR.Keys.Where(k => k != "more" && k != "phone" && k != "settings" && k != "home").ToList(); if (ids.Count < 2) bad.Add("no rows");
                else
                {
                    string one = ids[0], two = ids[ids.Count - 1]; OpenNav(two); Application.DoEvents(); if (NavSlides) bad.Add("Off slides"); using (var want = pic(sideNav))
                    {
                        OpenNav("home"); Application.DoEvents(); pic(sideNav).Dispose(); Motion.TestLevel = 2; OpenNav(two); if (!NavSlides) bad.Add("the side bar doesn't slide"); using (var mid = pic(sideNav)) if (same(mid, want)) bad.Add("the side bar jumps");
                        OpenNav("home"); OpenNav(one); OpenNav(two); rest("the side bar"); from = (int)(50 * S); using (var end = pic(sideNav)) if (!same(end, want))   /* under the logo: its needle is live */
                            bad.Add("the side bar ends on another picture"); from = 0;
                    }
                    Motion.Key(() => OpenNav("home")); if (NavSlides) bad.Add("the keyboard slides"); rest("home"); Motion.TestLevel = 1; OpenNav(two); if (NavSlides) bad.Add("Reduced slides"); Motion.TestLevel = 2; rest("Reduced");
                    OpenNav("home"); rest("home 2"); var s1 = navR["settings"]; Cfg.NavOpen = 1; sideNav.Invalidate(); Application.DoEvents(); pic(sideNav).Dispose(); GoTab("settings"); if (!NavSlides || Math.Abs(navB.Y - s1.Y) > 3) bad.Add("settings: " + NavSlides + " " + navB.Y); rest("settings");
                }
                foreach (string p in new[] { "about", "check", "about", "phone", "about", "overview" }) { GoTab(p); Application.DoEvents(); }
                rest("pages without a row");
                // the page tabs
                OpenNav("check"); rest("check"); var tabs = subTabs.Controls.OfType<PillButton>().Where(z => z.Visible).ToList(); var row = (TabRow)subTabs;
                if (tabs.Count > 1)
                {
                    var a = tabs.First(z => z.Selected); var b = tabs.First(z => z != a && z.Top == a.Top); GoTab((string)b.Tag); if (!b.Selected) bad.Add("the tab"); if (!row.Slides) bad.Add("the tabs don't slide"); else { pic(row).Dispose(); if (row.Cover(a) < 0.2f) bad.Add("the tabs start elsewhere"); }
                    rest("the tabs"); using (var end = pic(row)) { row.Invalidate(true); using (var again = pic(row)) if (!same(end, again)) bad.Add("the tabs end on another picture"); } Motion.Key(() => GoTab((string)a.Tag)); if (row.Slides) bad.Add("the tabs slide from the keyboard"); rest("tabs back");
                }
                else bad.Add("no tabs");
                // what a page paints: hover, press, done, hold
                var at = settingsCanvas; var act = new RectangleF(20, 20, 120, 34); Func<Bitmap> draw = delegate { var b = new Bitmap(200, 80); using (var g = Graphics.FromImage(b)) { Areas.Begin(at, true); g.Clear(Theme.Page); Kit.Btn(g, act, false); Areas.End(); } return b; };
                GoTab("settings"); rest("settings 2");
                using (var plain = draw())
                {
                    if (Areas.Count(at) != 1) bad.Add("a button isn't listed"); Areas.Over(at, act); run(200); using (var hot = draw()) if (same(hot, plain)) bad.Add("no hover"); Areas.Press(at, act); using (var down = draw()) if (same(down, plain)) bad.Add("no press"); Areas.Lift(); Areas.Over(at, RectangleF.Empty); rest("hover"); using (var off = draw()) if (!same(off, plain)) bad.Add("the hover stays");
                    Areas.Done(at, new Point(40, 30)); using (var ok = draw()) if (same(ok, plain)) bad.Add("no green"); rest("done"); using (var off = draw()) if (!same(off, plain)) bad.Add("the green stays");
                    foreach (int level in new[] { 2, 0 }) { int did = 0; Motion.TestLevel = level; Areas.Hold(at, act, () => did++); run(150); Areas.HoldEnd(true); if (did != 0 || Areas.Held) bad.Add("a click counts as a hold"); Areas.Hold(at, act, () => did++); run(900); if (did != 0) bad.Add("the hold is too short"); Areas.HoldEnd(true); rest("let go"); if (did != 0 || !Areas.Held || Areas.HoldNow != 0) bad.Add("letting go: " + did); Areas.Hold(at, act, () => did++); rest("hold"); if (did != 1) bad.Add("the hold did it " + did + " times"); Areas.HoldEnd(true); if (did != 1) bad.Add("twice"); Areas.Held = false; } using (var off = draw()) if (!same(off, plain)) bad.Add("the red stays");
                }
                // Undo
                Motion.TestLevel = 2; int un = 0; OfferUndo("x", () => un++); if (!undoBar.Up || undoBar.Bottom > ClientSize.Height || undoBar.Left < 0) bad.Add("no Undo"); rest("Undo"); if (undoBar.Region != null) bad.Add("Undo stays cut"); undoBar.Undo(); undoBar.Undo(); if (un != 1 || undoBar.Visible) bad.Add("Undo " + un);
                // an interrupted one goes back from where it is
                using (var e = new Panel { Parent = this, Bounds = new Rectangle(0, 0, 5, 5) }) { e.CreateControl(); var ease = new Ease(e, "t", delegate { }); ease.Go(1, 400); run(120); float v = ease.V; ease.Go(0, 400); if (v <= 0 || v >= 1 || Math.Abs(ease.V - v) > 0.001f) bad.Add("turned round at " + v); rest("turned round"); if (ease.V != 0) bad.Add("turned round, not home"); }
            }
            finally { Motion.TestLevel = lv; Cfg.NavOpen = open; SaveMyTabs(keep); Cfg.Nav = nav; Areas.Over(settingsCanvas, RectangleF.Empty); Areas.Held = false; }
            return string.Join("; ", bad.Distinct());
        }
    }
}
