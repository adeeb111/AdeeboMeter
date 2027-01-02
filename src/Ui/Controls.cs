// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // A window drawn with per-pixel alpha that never takes the mouse (clicks go to whatever is below).
    sealed class LayeredForm : Form, ITouchDrag, ITouchEnd
    {
        // the unlocked widget under a finger (hunters13 widget input): the drag follows it, the lift drops it
        public Func<Point, bool> TouchGrab; public Action<Point> TouchDrag, TouchUp; public event Action<int> HWheel;
        bool ITouchDrag.Grab(Point screen) { return TouchGrab != null && TouchGrab(screen); }
        void ITouchDrag.DragTo(Point screen) { if (TouchDrag != null) TouchDrag(screen); }
        void ITouchEnd.TouchEnd(Point screen) { if (TouchUp != null) TouchUp(screen); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x020E) { var h = HWheel; if (h != null) h((short)((m.WParam.ToInt64() >> 16) & 0xFFFF)); m.Result = IntPtr.Zero; return; }   /* WM_MOUSEHWHEEL: a sideways scroll (L-7) */
            base.WndProc(ref m);
        }
        public LayeredForm() { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true; }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8; return cp; }
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        // never in a screen share or recording: the hover card lists your apps by name (Windows 10 2004+; older ignore it)
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); try { if (!Native.SetWindowDisplayAffinity(Handle, 0x11 /*WDA_EXCLUDEFROMCAPTURE*/)) Program.Log("widget: capture exclusion not available"); } catch (EntryPointNotFoundException) { } }
        public Rectangle Placed { get; private set; }
        // a part of a picture while it opens: where the whole of it stands is what counts for the mouse
        public void PresentPart(Bitmap bmp, byte alpha, Rectangle whole, int y) { Present(bmp, alpha, whole.X, y); if (!Placed.IsEmpty) Placed = whole; }
        public static volatile bool HoldTop;   /* the tray menu is open: don't climb over it */
        DateTime failLogged, lastTop;
        public void Present(Bitmap bmp, byte alpha, int x, int y)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0)); old = Native.SelectObject(mem, hb);
                var size = new Native.SIZE(bmp.Width, bmp.Height); var src = new Native.POINT(0, 0); var dst = new Native.POINT(x, y);
                var bf = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
                if (!Native.UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref bf, 2))
                {
                    // after sleep or a screen change the call can fail; say so (once a minute) and let the next tick try again
                    if ((DateTime.UtcNow - failLogged).TotalSeconds > 60) { failLogged = DateTime.UtcNow; Program.Log("widget draw failed: error " + System.Runtime.InteropServices.Marshal.GetLastWin32Error()); }
                    Placed = Rectangle.Empty; return;
                }
                Placed = new Rectangle(x, y, bmp.Width, bmp.Height);
                // Windows can drop a small always-on-top window out of the top layer (sleep, unlock, monitors reconnecting) -
                // then a maximised window hides it. Claim the top again, without taking focus.
                if (alpha > 0 && !HoldTop && ((Native.GetWindowLong(Handle, -20) & 0x8) == 0 || (DateTime.UtcNow - lastTop).TotalSeconds > 30)) /* when it lost WS_EX_TOPMOST, else once in 30 s - not on every draw */ { lastTop = DateTime.UtcNow; Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040); }
            }
            finally
            {
                if (Native.ReleaseDC(IntPtr.Zero, screen) == 0) Program.Log("ReleaseDC failed");
                if (hb != IntPtr.Zero) { Native.SelectObject(mem, old); Native.DeleteObject(hb); }
                Native.DeleteDC(mem);
            }
        }
        // claim the top layer back without drawing again (Windows can drop a small top-most window after sleep or unlock)
        public void ClaimTop() { if (Placed.Width > 1 && !HoldTop) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040); }
        public void Vanish() { using (var b = new Bitmap(1, 1, PixelFormat.Format32bppArgb)) Present(b, 0, -10, -10); Placed = Rectangle.Empty; }
        // move mode (24 Nov): click-through is lifted only while the widget is unlocked; everything else stays as it was
        public bool TakesClicks { get; private set; }
        public void SetClickThrough(bool through)
        {
            if (!IsHandleCreated || TakesClicks == !through) return;
            int ex = Native.GetWindowLong(Handle, -20);
            Native.SetWindowLong(Handle, -20, through ? ex | 0x20 : ex & ~0x20);
            Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);   /* hunters12 L-10: NOSIZE NOMOVE NOZORDER NOACTIVATE FRAMECHANGED - the new style takes now */
            TakesClicks = !through;
        }
        // a drag: move the window without drawing it again
        public void MoveTo(int x, int y)
        {
            if (Placed.Width <= 1) return;
            Native.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);   /* NOSIZE NOZORDER NOACTIVATE */
            Placed = new Rectangle(x, y, Placed.Width, Placed.Height);
        }
    }

    // ================================================================== own controls (no stock Windows look - the topogram lesson)
    // what the window was doing last - read by the freeze watchdog so "it hangs" comes with a cause in the log
    static class UiActivity { public static volatile string Doing = ""; public static volatile bool ToolRunning; }
    // a screen reader's every look makes Windows objects that go only with a collection, and this app makes too little garbage of its own
    // for one to come: reading every page left about 13 MB more than opening them did (26 Dec). So one clean-up when the reader has been
    // quiet for 4 s, or once a minute while it never is. With no reader nothing here runs, not even the timer
    static class ReaderRest
    {
        internal const int Quiet = 4000, Longest = 60000, Few = 12, Late = 13 * 60000;   /* Late: a reader that quit without letting go is dropped by Windows after some minutes - one more look then */
        static int looks, last, since; static bool on, late; static readonly object k = new object(); static System.Threading.Timer timer; internal static int Done;
        internal static bool Due(int n, int quiet, int busy) { return n > 0 && (quiet >= Quiet || busy >= Longest); }
        internal static void Looked()
        {
            lock (k)
            {
                int now = Environment.TickCount; looks++; last = now; if (on || looks < Few) return; on = true; late = false; since = now;
                if (timer == null) timer = new System.Threading.Timer(delegate { Tick(); }); timer.Change(2000, 2000);
            }
        }
        static void Tick()
        {
            lock (k)
            {
                int now = Environment.TickCount; if (late) late = false; else if (!on) return; else if (!Due(looks, unchecked(now - last), unchecked(now - since))) return; else late = true;
                looks = 0; on = false; timer.Change(late ? Late : System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); try { Native.TrimHeaps(); } catch (EntryPointNotFoundException) { } System.Threading.Interlocked.Increment(ref Done);
        }
    }
    sealed class DB : Panel, ITouchDrag, ITouchEnd
    {
        public DB() { DoubleBuffered = true; ResizeRedraw = true; }
        // touch (Touch.cs): a page that has something to drag says where - the rest of the page scrolls with the finger
        public Func<Point, bool> TouchGrab; public Action<Point> TouchDrag; public Func<Point, int, bool> WheelGrab;   /* a list inside the page takes the wheel while it can still move */
        public Action TouchUp; void ITouchEnd.TouchEnd(Point screen) { if (TouchUp != null) TouchUp(); }   /* the finger lifted */
        bool ITouchDrag.Grab(Point screen) { return TouchGrab != null && TouchGrab(PointToClient(screen)); }
        void ITouchDrag.DragTo(Point screen) { if (TouchDrag != null) TouchDrag(PointToClient(screen)); }
        // the self-test's paint counter (21 Nov sitting test): how often and how much of this canvas was redrawn
        public int Paints; public long PaintArea;
        public long LastFullPaintMs;   /* how long the last paint of (nearly) the whole panel took - decides whether a wheel notch glides */
        // R2-15: painted buttons named for screen readers and UI automation - the painter lists them (name, place, action)
        // each time it draws, and the panel reports them as buttons a reader can find and press
        public readonly List<Tuple<string, Rectangle, Action>> Acc = new List<Tuple<string, Rectangle, Action>>();
        protected override AccessibleObject CreateAccessibilityInstance() { return new DbAcc(this); }
        public static Func<string, string> NameFor;   /* FullView: a panel's readable name from its Name ("learnInfo" -> Learn) */
        sealed class DbAcc : ControlAccessibleObject
        {
            readonly DB o; readonly List<Item> made = new List<Item>(); public DbAcc(DB owner) : base(owner) { o = owner; }   /* made: one object per place - a screen reader asks for them again and again, and each new one was kept until a collection (26 Dec: 0.7 MB a look) */
            // QA AM-CG-117-004 (28 Nov): with no name of its own, Windows named a panel after a nearby label - Learn's details read
            // "Find a process", Home the live-capture text. Its page's name instead (or none), and no borrowed description.
            public override string Name { get { var n = o.AccessibleName; if (!string.IsNullOrEmpty(n)) return n; var f = NameFor; return (f != null ? f(o.Name ?? "") : null) ?? ""; } }
            public override string Description { get { return o.AccessibleDescription ?? ""; } }
            public override int GetChildCount() { ReaderRest.Looked(); return o.Acc.Count; }
            public override AccessibleObject GetChild(int i) { if (i < 0 || i >= o.Acc.Count) return null; while (made.Count <= i) made.Add(new Item(o, made.Count, this)); return made[i]; }
        }
        sealed class Item : AccessibleObject
        {
            readonly DB o; readonly int i; readonly AccessibleObject parent;
            public Item(DB owner, int index, AccessibleObject p) { o = owner; i = index; parent = p; }
            Tuple<string, Rectangle, Action> T { get { return i < o.Acc.Count ? o.Acc[i] : null; } }
            public override string Name { get { var t = T; return t == null ? "" : t.Item1; } }
            public override AccessibleRole Role { get { return AccessibleRole.PushButton; } }
            public override AccessibleObject Parent { get { return parent; } }
            public override Rectangle Bounds { get { var t = T; return t == null || !o.IsHandleCreated ? Rectangle.Empty : o.RectangleToScreen(t.Item2); } }
            public override string DefaultAction { get { return "Press"; } }
            public override void DoDefaultAction() { var t = T; if (t != null && t.Item3 != null) o.BeginInvoke(t.Item3); }
        }
        // KeyNav: the panel takes focus (click or Tab) and gets the arrow keys - for owner-drawn lists
        bool keyNav;
        public bool KeyNav { get { return keyNav; } set { keyNav = value; SetStyle(ControlStyles.Selectable, value); TabStop = value; } }
        protected override bool IsInputKey(Keys k) { var c = k & Keys.KeyCode; bool arrow = c == Keys.Up || c == Keys.Down || c == Keys.Left || c == Keys.Right; return keyNav && (c == Keys.Up || c == Keys.Down || c == Keys.PageUp || c == Keys.PageDown || c == Keys.Home || c == Keys.End || c == Keys.Enter) || (ArrowStep != null && arrow) || base.IsInputKey(k); }
        // arrow keys move between the painted tiles and links (Adeeb, 22 Nov: "the keyboard doesn't move between them")
        public Func<Keys, bool> ArrowStep;
        public static Func<Control, Keys, bool> Hop;   /* FullView's spatial move between controls (1.1.6 test day: "can't go side to side") */
        protected override void OnKeyDown(KeyEventArgs e)
        {
            var c = e.KeyCode;
            if (!keyNav && ArrowStep != null && e.Modifiers == Keys.None && (c == Keys.Up || c == Keys.Down || c == Keys.Left || c == Keys.Right))
            {
                // nothing further that way on this page: the arrow carries on to the control beside it (the sidebar, the tabs above, the header)
                if (ArrowStep(c) || (Hop != null && Hop(this, c))) { e.Handled = true; return; }
                e.Handled = true; return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnMouseDown(MouseEventArgs e) { if ((keyNav || ArrowStep != null) && !Focused) Focus(); base.OnMouseDown(e); }   /* a click on a page lets the arrow keys work there next */
        // Painted buttons and links reached from the keyboard: Tab / Shift+Tab step through them (then on to the next control),
        // Enter or Space presses the marked one. FullView supplies the steps; the mark is drawn after the page paints.
        Func<bool, bool> tabStep; public Action Press; public Func<RectangleF> Mark;
        public Func<bool, bool> TabStep { get { return tabStep; } set { tabStep = value; if (value != null && !keyNav) { SetStyle(ControlStyles.Selectable, true); TabStop = true; } } }
        protected override bool ProcessDialogKey(Keys k)
        {
            var c = k & Keys.KeyCode; var mods = k & Keys.Modifiers;
            if (Focused && tabStep != null && c == Keys.Tab && (mods & (Keys.Control | Keys.Alt)) == 0 && tabStep((mods & Keys.Shift) == 0)) return true;
            if (Focused && Press != null && (c == Keys.Enter || c == Keys.Space) && mods == 0) { Press(); return true; }
            return base.ProcessDialogKey(k);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        // wheel: 60 px a notch, in proportion for a touchpad's small steps (Windows' default jumps whole screens on some pages)
        // It glides (Adeeb, 17 Nov: "it's not smooth"): each notch sets a target and a 15 ms timer moves a third of the
        // way there per step - about 100 ms a notch, quick notches add up. Instant when Windows' "Show animations" is off.
        int glideTo = -1, glideAt = -1; System.Windows.Forms.Timer glide;
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (WheelGrab != null && WheelGrab(e.Location, e.Delta)) { var hw = e as HandledMouseEventArgs; if (hw != null) hw.Handled = true; return; }
            if (!AutoScroll || !VerticalScroll.Visible) { base.OnMouseWheel(e); return; }
            var h = e as HandledMouseEventArgs; if (h != null) h.Handled = true;
            int max = Math.Max(0, DisplayRectangle.Height - ClientSize.Height);
            int from = glideTo >= 0 ? glideTo : -AutoScrollPosition.Y;
            int y = Math.Max(0, Math.Min(max, from - (int)Math.Round(e.Delta / 120.0 * 60 * Draw.S)));
            // no glide when Windows' animations are off, or when this page took long to draw (a slow PC, a long page): every glide
            // step repaints the page, so 4-8 slow paints per notch felt worse than one jump (motion review, 23 Nov)
            if (!Typing.On || LastFullPaintMs > 16) { glideTo = -1; AutoScrollPosition = new Point(-AutoScrollPosition.X, y); return; }
            // time-based (Adeeb, 22 Nov: "laggy" on long pages): the position follows the clock, so a page that takes 30-40 ms
            // to draw moves in fewer, bigger steps and still arrives in ~130 ms - it never falls behind one paint per step
            glideFrom = -AutoScrollPosition.Y; glideTo = y; glideClock = System.Diagnostics.Stopwatch.StartNew();
            if (glide == null) { glide = new System.Windows.Forms.Timer { Interval = 15 }; glide.Tick += delegate { GlideStep(); }; }
            if (!glide.Enabled) { glideAt = glideFrom; glide.Start(); GlideStep(); }
        }
        int glideFrom; System.Diagnostics.Stopwatch glideClock;
        void GlideStep()
        {
            if (IsDisposed || glideTo < 0) { if (glide != null) glide.Stop(); return; }
            int cur = -AutoScrollPosition.Y, d = glideTo - cur;
            if (cur != glideAt) { glideTo = -1; glide.Stop(); return; }   /* the page jumped elsewhere meanwhile (a click, a new page): stop */
            double t = glideClock == null ? 1 : Math.Min(1.0, glideClock.Elapsed.TotalMilliseconds / 130.0);
            if (t >= 1 || Math.Abs(d) <= 2) { AutoScrollPosition = new Point(-AutoScrollPosition.X, glideTo); glideTo = -1; glideAt = -1; glide.Stop(); return; }
            double ease = 1 - Math.Pow(1 - t, 3);   /* quick start, soft landing */
            int next = glideFrom + (int)Math.Round((glideTo - glideFrom) * ease); if (next == cur) return;   /* nothing to move yet: no paint */
            AutoScrollPosition = new Point(-AutoScrollPosition.X, next); glideAt = -AutoScrollPosition.Y;
            if (glideAt == cur) { glideTo = -1; glide.Stop(); }   /* the edge: nowhere further to go */
        }
        protected override void Dispose(bool disposing) { if (disposing && glide != null) { glide.Stop(); glide.Dispose(); glide = null; } base.Dispose(disposing); }
        public void Announce(string name) { AccessibleName = name; AccessibilityNotifyClients(AccessibleEvents.NameChange, -1); AccessibilityNotifyClients(AccessibleEvents.Focus, -1); }
        // a paint slower than 40 ms is written to the log (at most once a minute per panel), so "it feels laggy" has numbers
        static readonly System.Collections.Generic.HashSet<string> seen = new System.Collections.Generic.HashSet<string>();
        static readonly System.Collections.Generic.Dictionary<string, DateTime> slowAt = new System.Collections.Generic.Dictionary<string, DateTime>();
        protected override void OnPaint(PaintEventArgs e)
        {
            Paints++; PaintArea += (long)e.ClipRectangle.Width * e.ClipRectangle.Height;
            UiActivity.Doing = "drawing " + Name; var sw = System.Diagnostics.Stopwatch.StartNew(); var cm = Cost.Start(); try { base.OnPaint(e); } finally { Areas.End(); sw.Stop(); Cost.Stop("paint." + (Name ?? ""), cm); }   /* 19 Dec (H5-19): counted even when a paint throws */
            if ((long)e.ClipRectangle.Width * e.ClipRectangle.Height * 2 >= (long)Math.Max(1, ClientSize.Width) * Math.Max(1, ClientSize.Height)) LastFullPaintMs = sw.ElapsedMilliseconds;
            if (Focused && Mark != null) { var r = Mark(); if (r.Width > 0) { e.Graphics.ResetTransform(); var sm = e.Graphics.SmoothingMode; e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; Theme.Stroke(e.Graphics, RectangleF.Inflate(r, 2, 2), 12 * Draw.S, Theme.Blue, 2 * Draw.S); e.Graphics.SmoothingMode = sm; } }   /* the keyboard's place: an outline in the accent colour, like a hovered tile */
            string pn = Name ?? "";
            if (sw.ElapsedMilliseconds > 40)
            {
                DateTime t; string n = pn;
                if (!slowAt.TryGetValue(n, out t) || (DateTime.UtcNow - t).TotalSeconds > 60) { slowAt[n] = DateTime.UtcNow; Program.Log("slow paint: " + n + " " + sw.ElapsedMilliseconds + " ms" + (seen.Contains(n) ? "" : " (first paint since start)")); }
            }
            seen.Add(pn);
            var hook = Painted; if (hook != null) hook(this, sw.ElapsedMilliseconds);
        }
        internal static Action<DB, long> Painted;   /* 21 Dec: FullView times a page from its switch to its first paint (page open: ...) */
    }

    // Rounded, owner-drawn button: Primary (blue), Chip (filter / toggle) or Tab. Keyboard: Tab to focus, Enter / Space to press.
    sealed class PillButton : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() { return new PressAccess(this, () => OnClick(EventArgs.Empty)); }
        public bool Action;   /* a small button that does something, drawn with a button's corner - a round chip is a choice */
        public enum K { Primary, Chip, Tab, Quiet }   /* Quiet: the outlined button beside a blue one */
        public readonly K Kind; bool sel; readonly Feel feel;
        // the section colour (Kit.Accents) a tab or button wears; null = the app blue
        string accent; public string Accent { get { return accent; } set { accent = value; Invalidate(); } }
        public bool Selected { get { return sel; } set { if (sel != value) { sel = value; AccessibleDescription = value ? "selected" : null; AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); Invalidate(); } } }
        string badge = ""; int badgeLv = -1;
        // A small count or flag at the end of a tab ("16", "3 new", "REC"). lv: -1 neutral, 0-2 green/amber/red, 4 blue.
        // a count in its little pill (not TextRenderer: in the phone's picture of the window it landed in the corner, or smudged)
        internal static void Badge(Graphics g, string t, RectangleF r, Color c) { using (var b = new SolidBrush(c)) using (var cf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip }) g.DrawString(t, Draw.fTiny, b, r, cf); }
        public void SetBadge(string b, int lv) { b = b ?? ""; if (b == badge && lv == badgeLv) return; badge = b; badgeLv = lv; Fit(); Invalidate(); }
        int BadgeW { get { return badge == "" ? 0 : (int)Draw.Measure(badge, Draw.fTiny, 0).Width + (int)(16 * Draw.S); } }
        void Fit() { if (Font == null) return; var sz = Draw.Measure(Text, Font, 0); Width = (int)Math.Ceiling(sz.Width) + (int)((Kind == K.Chip ? 22 : 30) * Draw.S) + BadgeW; }
        public override string Text { get { return base.Text; } set { base.Text = L.T(value); } }   /* every caption goes through the language table */
        public PillButton(string text, K kind)
        {
            feel = new Feel(this); Kind = kind; Text = text;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Font = kind == K.Chip ? Draw.fBody : Draw.fBtn;
            Cursor = Cursors.Hand; TabStop = true; BackColor = Theme.Card;
            var sz = Draw.Measure(Text, Font, 0);   /* the translated caption, not the English */
            float S = Draw.S;
            Size = new Size((int)Math.Ceiling(sz.Width) + (int)((kind == K.Chip ? 22 : 30) * S), (int)((kind == K.Tab ? 42 : kind == K.Chip ? 30 : 36) * S));
            Margin = new Padding(0, 0, (int)((kind == K.Tab ? 2 : 6) * S), 0);
            AccessibleRole = AccessibleRole.PushButton; AccessibleName = Text;
        }
        protected override void OnMouseEnter(EventArgs e) { feel.Enter(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { feel.Leave(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { feel.Press(); byMouse = true; Focus(); byMouse = false; base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { feel.Lift(); base.OnMouseUp(e); }
        protected override void OnClick(EventArgs e) { feel.Lift(); base.OnClick(e); }   /* let go before what it does: a question it opens leaves it up */
        // Hunt4 (My PC tabs boxed): a tab focused by a click shows no ring - with Windows' "always show focus" setting on, the clicked
        // tab wore a box; the ring is for a tab reached with the keyboard
        bool byMouse, keyFocus;
        protected override void OnGotFocus(EventArgs e) { keyFocus = !byMouse; Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { held = false; keyFocus = false; Invalidate(); base.OnLostFocus(e); }
        // Hunt4: a tab taken out of its strip while the mouse was on it (a section switch) never hears MouseLeave - it came back hovered
        protected override void OnVisibleChanged(EventArgs e) { feel.Clear(); base.OnVisibleChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        // moved to another strip (sections share their tab buttons): paint fresh there, and make the old strip repaint where it stood
        protected override void OnParentChanged(EventArgs e) { feel.Clear(); Invalidate(); if (Parent != null) Parent.Invalidate(Bounds); base.OnParentChanged(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
        // a held key repeats KeyDown: press once per press, not once per repeat (a held Enter mustn't start and stop a capture 30 times)
        bool held;
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; if (!held) { held = true; Motion.Key(() => OnClick(EventArgs.Empty)); } } base.OnKeyDown(e); }
        protected override void OnKeyUp(KeyEventArgs e) { held = false; base.OnKeyUp(e); }
        protected override void OnFontChanged(EventArgs e) { Fit(); Invalidate(); base.OnFontChanged(e); }   /* review 5 Dec: a new type (language change) - the width fits it, even when the caption stays the same */
        protected override void OnTextChanged(EventArgs e) { Fit(); Invalidate(); AccessibleName = Text; AccessibilityNotifyClients(AccessibleEvents.NameChange, -1); base.OnTextChanged(e); }   /* "Start live capture" -> "Stop" is announced */
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            float S = Draw.S; var r = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
            Color ac = Kit.Accent(accent), acSoft = accent == null ? Theme.BlueSoft : Kit.Soft(accent), acInk = accent == null ? Theme.BlueDark : Kit.Ink(accent);
            g.Clear(Parent != null ? Parent.BackColor : BackColor);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            Color fg;
            if (Kind == K.Primary)
            {
                Color bg = !Enabled ? Theme.Grey : Kit.Mix(ac, Color.Black, Math.Max(0.25f * feel.Down, 0.12f * feel.Hot));
                Theme.Fill(g, r, Kit.RBtn * S, bg); fg = Enabled ? Theme.OnBlue : Theme.Sub;   /* white on the light grey was 2:1 */
            }
            else if (Kind == K.Quiet) { Kit.BarFrame(g, this, Theme.Card, feel.Hot, feel.Down, false, false); fg = Enabled ? Theme.Ink : Theme.Muted; }
            else if (Kind == K.Chip)
            {
                float cr = Action ? Kit.RBtn * S : r.Height / 2;
                Theme.Fill(g, r, cr, sel ? acSoft : Kit.Mix(Kit.Mix(Theme.Card, Theme.Soft, feel.Hot), Theme.Track, feel.Down));
                Theme.Stroke(g, r, cr, sel ? ac : Theme.Line, sel ? 1.5f * S : 1);
                fg = sel ? acInk : Action && Enabled ? Theme.Ink : Theme.Sub;
            }
            else
            {
                // 24 Nov (mockups): a page tab is its words and a line under the open one - no pill, no fill
                // Hunt4 (1 Dec, My PC tabs boxed): no hover box either - a hovered tab's words darken, as the Markets/Sports tab rows
                var row = Parent as TabRow; bool slides = row != null && row.Slides; fg = Kit.Mix(Theme.Sub, Theme.Ink, Math.Max(feel.Hot, slides ? row.Cover(this) : sel ? 1 : 0));
                if (slides) { var pr = row.Pill; pr.Offset(-Left, -Top); if (pr.IntersectsWith(ClientRectangle)) TabRow.Fill(g, pr); }   /* on its way: this tab's part of it */
                // 25 Dec (the new look): the open one stands on a quiet pill, as in the mockup - its words and count inside it
                else if (sel) TabRow.Fill(g, new RectangleF(1 * S, 4 * S, Width - 3 * S, Height - 10 * S));
            }
            int bw = BadgeW;
            using (var tb = new SolidBrush(fg)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, HotkeyPrefix = System.Drawing.Text.HotkeyPrefix.None, FormatFlags = StringFormatFlags.NoWrap | (L.RunsRtl(Text) ? StringFormatFlags.DirectionRightToLeft : 0) })
                g.DrawString(Text, Font, tb, new RectangleF(0, Kind == K.Tab ? -1 * S : 0, Width - bw, Height), sf);
            if (bw > 0)
            {
                var br = new RectangleF(Width - bw - 6 * S, Height / 2f - 9 * S, bw - 4 * S, 18 * S);
                Color bb = badgeLv == 2 ? Theme.Red : badgeLv == 1 ? Theme.Amber : badgeLv == 0 ? Theme.Green : badgeLv == 4 ? Theme.Blue : Theme.Line2;
                Color bf = badgeLv >= 0 ? Theme.OnColor(bb) : Theme.Sub;   /* white on the dark theme's light green was 1.5:1 */
                Theme.Fill(g, br, 9 * S, bb);
                Badge(g, badge, br, bf);
            }
            if (Focused && ShowFocusCues && Kind == K.Primary) Theme.Stroke(g, new RectangleF(3.5f, 3.5f, Width - 8, Height - 8), 7 * S, Theme.OnBlue, 1.5f);   /* a blue ring on the blue button was invisible */
            else if (Focused && ShowFocusCues && (Kind != K.Tab || keyFocus)) Theme.Stroke(g, new RectangleF(1.5f, 1.5f, Width - 3, Height - 3), (Kind == K.Chip && !Action ? r.Height / 2 : 8 * S), Theme.BlueDark, 2);
        }
        // the self-test's look at a tab's paint (Hunt4): what a tab draws, hovered or not
        internal void TestState(bool hover, bool selected) { if (hover) feel.Enter(); else feel.Leave(); Selected = selected; } internal float Hot { get { return feel.Hot; } }
    }

    // The Classic layout's tab row as ONE window (28 Nov, perf - smooth on a low-end PC): its 8-12 tab buttons were 8-12
    // windows, and every redraw erased, set up GDI+ and copied each one on its own - 10-15 ms of every Classic page draw.
    // Same look as a PillButton tab (words, a line under the open one, a soft fill when hovered). Tab key: one stop for the
    // row; Left / Right move between its tabs (then on, past the ends); Enter / Space opens. A screen reader sees a tab list.
    sealed class NavStrip : Control
    {
        public sealed class Item { public string Id, Text, Accent, Badge = ""; public int BadgeLv = -1; public bool Selected, Shown = true, Folded; public Rectangle R; public bool Vis { get { return Shown && !Folded; } } }   /* Folded: no room in the row for it now - it is in the More menu */
        // a section's flag at the end of its tab ("3 new", "REC"); lv -1 neutral, 0-2 green/amber/red, 4 blue - as PillButton.SetBadge
        public void SetBadge(Item it, string b, int lv) { b = b ?? ""; if (it.Badge == b && it.BadgeLv == lv) return; bool resize = it.Badge != b; it.Badge = b; it.BadgeLv = lv; if (resize) Relayout(); else Invalidate(Grow(it.R)); }
        static int BadgeW(Item it) { return it.Badge == "" ? 0 : (int)Draw.Measure(it.Badge, Draw.fTiny, 0).Width + (int)(16 * Draw.S); }
        public readonly List<Item> Items = new List<Item>();
        public Action<Item> Pick;
        int hot = -1, down = -1, focusAt = -1; bool held; readonly Ease line; RectangleF lineA, lineB;   /* the line under the open tab, on its way to the next one */
        static RectangleF LineOf(Item it, float h) { return new RectangleF(it.R.X + 8 * Draw.S, h - 3 * Draw.S, it.R.Width - 16 * Draw.S, 2.5f * Draw.S); }
        RectangleF Line { get { float t = line.V; return new RectangleF(lineA.X + (lineB.X - lineA.X) * t, lineA.Y, lineA.Width + (lineB.Width - lineA.Width) * t, lineA.Height); } }
        public NavStrip()
        {
            line = new Ease(this, "line", delegate { Invalidate(new Rectangle(0, Height - (int)(5 * Draw.S), Width, (int)(5 * Draw.S) + 1)); });
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true; BackColor = Theme.Card; Cursor = Cursors.Hand; Margin = Padding.Empty;
            AccessibleRole = AccessibleRole.PageTabList; AccessibleName = L.T("Sections");
        }
        public Item Add(string id, string text, string accent) { var it = new Item { Id = id, Text = L.T(text), Accent = accent }; Items.Add(it); return it; }
        public void SetText(Item it, string t) { t = L.T(t); if (it.Text == t) return; it.Text = t; Relayout(); }
        // 22 Dec (1.1.9): which tabs a row `room` wide shows (0 = no limit). The last one is More: always there. The open one is always
        // there too. The others go in order while there is room; from the first that has none on, they fold into More. w: 0 = not shown at all
        internal static bool[] Fit(int[] w, int gap, int room, int open)
        {
            int n = w.Length; var on = new bool[n]; int all = 0; for (int i = 0; i < n; i++) if (w[i] > 0) { on[i] = true; all += w[i] + gap; }
            if (room <= 0 || n == 0 || all - gap <= room) return on;
            int used = w[n - 1]; bool keep = open >= 0 && open < n - 1 && w[open] > 0; if (keep) used += gap + w[open];
            bool full = false;
            for (int i = 0; i < n - 1; i++)
            {
                if (w[i] == 0 || keep && i == open) continue;
                if (!full && used + gap + w[i] <= room) used += gap + w[i]; else { full = true; on[i] = false; }
            }
            return on;
        }
        int room, need; public bool Folds { get { return Items.Any(z => z.Shown && z.Folded); } }
        // how wide the row may be: the bar it sits in, set again whenever that changes
        public int Room { get { return room; } set { int v = Math.Max(0, value), o = room; if (v == o) return; room = v; if (Folds || o == 0 && need > v || o > 0 && need > Math.Min(o, v)) Relayout(); } }
        // widths from the words; the row is as wide as its tabs, and never wider than its bar
        public void Relayout()
        {
            float S = Draw.S; int x = 0, h = (int)(42 * S), gap = (int)(2 * S);
            var ws = new int[Items.Count]; need = 0;
            for (int i = 0; i < ws.Length; i++) if (Items[i].Shown) { ws[i] = (int)Math.Ceiling(Draw.Measure(Items[i].Text, Draw.fBtn, 0).Width) + (int)(30 * S) + BadgeW(Items[i]); need += ws[i] + gap; }
            var on = Fit(ws, gap, room, Items.FindIndex(z => z.Selected && z.Shown));
            for (int i = 0; i < ws.Length; i++)
            {
                var it = Items[i]; it.Folded = it.Shown && !on[i];
                if (!on[i]) { it.R = Rectangle.Empty; continue; }
                it.R = new Rectangle(x, 0, ws[i], h); x += ws[i] + gap;
            }
            var sz = new Size(Math.Max(1, x), h); if (Size != sz) Size = sz;
            Invalidate();
        }
        public void Select(string id)
        {
            bool moved = false; var was = Items.FirstOrDefault(z => z.Selected && z.Vis); var from = was == null ? RectangleF.Empty : line.Moving ? Line : LineOf(was, Height); foreach (var it in Items) { bool s = it.Id == id; if (it.Selected != s) { it.Selected = s; moved = true; Invalidate(Grow(it.R)); } }
            if (moved && Folds) Relayout();   /* the open tab comes out of More, the one that was there for being open may go back in */
            if (!moved) return; var to = Items.FirstOrDefault(z => z.Selected && z.Vis); line.Set(1); if (was == null || to == null || Folds) return; lineA = from; lineB = LineOf(to, Height); line.Set(0); line.Go(1, Motion.Menu, true);
        }
        static Rectangle Grow(Rectangle r) { r.Inflate(2, 2); return r; }
        int At(Point p) { for (int i = 0; i < Items.Count; i++) if (Items[i].Vis && Items[i].R.Contains(p)) return i; return -1; }
        void Mark(ref int field, int v) { if (field == v) return; if (field >= 0 && field < Items.Count) Invalidate(Grow(Items[field].R)); field = v; if (v >= 0 && v < Items.Count) Invalidate(Grow(Items[v].R)); }
        protected override void OnMouseMove(MouseEventArgs e) { Mark(ref hot, At(e.Location)); base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { Mark(ref hot, -1); Mark(ref down, -1); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { int i = At(e.Location); if (e.Button == MouseButtons.Left && i >= 0) { Mark(ref focusAt, i); Mark(ref down, i); Focus(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { int i = At(e.Location), d = down; Mark(ref down, -1); if (e.Button == MouseButtons.Left && i >= 0 && i == d) Fire(i); base.OnMouseUp(e); }
        void Fire(int i) { if (i < 0 || i >= Items.Count || !Items[i].Vis) return; var p = Pick; if (p != null) p(Items[i]); }
        public Rectangle BoundsOf(Item it) { return it.R; }
        protected override void OnGotFocus(EventArgs e) { if (focusAt < 0 || focusAt >= Items.Count || !Items[focusAt].Vis) { int s = Items.FindIndex(z => z.Selected && z.Vis); Mark(ref focusAt, s >= 0 ? s : Items.FindIndex(z => z.Vis)); } else Invalidate(Grow(Items[focusAt].R)); Announce(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { held = false; if (focusAt >= 0 && focusAt < Items.Count) Invalidate(Grow(Items[focusAt].R)); base.OnLostFocus(e); }
        void Announce() { if (focusAt >= 0) AccessibilityNotifyClients(AccessibleEvents.Focus, focusAt); }
        protected override bool IsInputKey(Keys k) { var c = k & Keys.KeyCode; return c == Keys.Enter || c == Keys.Space || c == Keys.Left || c == Keys.Right || c == Keys.Up || c == Keys.Down || c == Keys.Home || c == Keys.End || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            var c = e.KeyCode;
            if (c == Keys.Enter || c == Keys.Space) { e.Handled = true; if (!held) { held = true; Motion.Key(() => Fire(focusAt)); } }
            else if ((c == Keys.Left || c == Keys.Right || c == Keys.Home || c == Keys.End) && e.Modifiers == Keys.None)
            {
                e.Handled = true; bool fwd = c == Keys.Right || c == Keys.Home; if (RightToLeft == RightToLeft.Yes && (c == Keys.Left || c == Keys.Right)) fwd = !fwd;
                int i = c == Keys.Home ? -1 : c == Keys.End ? Items.Count : focusAt, n = i;
                do n += fwd ? 1 : -1; while (n >= 0 && n < Items.Count && !Items[n].Vis);
                if (n >= 0 && n < Items.Count) { Mark(ref focusAt, n); Announce(); }
                else if (DB.Hop != null && c != Keys.Home && c != Keys.End) DB.Hop(this, c);   /* past the ends: on to what's beside the row */
            }
            else if ((c == Keys.Up || c == Keys.Down) && e.Modifiers == Keys.None) { e.Handled = true; if (DB.Hop != null) DB.Hop(this, c); }
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e) { held = false; base.OnKeyUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            float S = Draw.S; int h = Height;
            using (var b = new SolidBrush(Parent != null ? Parent.BackColor : BackColor)) g.FillRectangle(b, e.ClipRectangle);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, HotkeyPrefix = HotkeyPrefix.None, FormatFlags = StringFormatFlags.NoWrap })
            using (var sfR = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, HotkeyPrefix = HotkeyPrefix.None, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.DirectionRightToLeft })
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub))
                for (int i = 0; i < Items.Count; i++)
                {
                    var it = Items[i]; if (!it.Vis || !(it.Selected && line.Moving) && !e.ClipRectangle.IntersectsWith(Grow(it.R))) continue;
                    var r = it.R; bool sel = it.Selected;
                    if (hot == i && !sel) Theme.Fill(g, new RectangleF(r.X + 2, 6 * S, r.Width - 4, h - 14 * S), 8 * S, Theme.Soft);
                    if (sel) Theme.Fill(g, line.Moving ? Line : LineOf(it, h), 1.25f * S, it.Accent == null ? Theme.Blue : Kit.Accent(it.Accent));
                    int bw = BadgeW(it);
                    g.DrawString(it.Text, Draw.fBtn, sel ? ink : sub, new RectangleF(r.X, -1 * S, r.Width - bw, h), L.RunsRtl(it.Text) ? sfR : sf);
                    if (bw > 0)
                    {
                        var br = new RectangleF(r.Right - bw - 6 * S, h / 2f - 9 * S, bw - 4 * S, 18 * S);
                        Color bb = it.BadgeLv == 2 ? Theme.Red : it.BadgeLv == 1 ? Theme.Amber : it.BadgeLv == 0 ? Theme.Green : it.BadgeLv == 4 ? Theme.Blue : Theme.Line2;
                        Theme.Fill(g, br, 9 * S, bb);
                        PillButton.Badge(g, it.Badge, br, it.BadgeLv >= 0 ? Theme.OnColor(bb) : Theme.Sub);
                    }
                    if (Focused && ShowFocusCues && focusAt == i) Theme.Stroke(g, new RectangleF(r.X + 1.5f, 1.5f, r.Width - 3, h - 3), 8 * S, Theme.BlueDark, 2);
                }
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new Acc(this); }
        sealed class Acc : ControlAccessibleObject
        {
            readonly NavStrip o; public Acc(NavStrip owner) : base(owner) { o = owner; }
            public override int GetChildCount() { return o.Items.Count; }
            public override AccessibleObject GetChild(int i) { return i >= 0 && i < o.Items.Count ? new Tab(o, i, this) : null; }
            public override AccessibleObject GetFocused() { return o.Focused && o.focusAt >= 0 ? GetChild(o.focusAt) : base.GetFocused(); }
        }
        sealed class Tab : AccessibleObject
        {
            readonly NavStrip o; readonly int i; readonly AccessibleObject parent;
            public Tab(NavStrip owner, int index, AccessibleObject p) { o = owner; i = index; parent = p; }
            Item It { get { return i < o.Items.Count ? o.Items[i] : null; } }
            public override string Name { get { var t = It; return t == null ? "" : t.Text; } }
            public override AccessibleRole Role { get { return AccessibleRole.PageTab; } }
            public override AccessibleObject Parent { get { return parent; } }
            public override AccessibleStates State { get { var t = It; var s = AccessibleStates.Focusable | AccessibleStates.Selectable; if (t == null || !t.Vis) s |= AccessibleStates.Invisible; if (t != null && t.Selected) s |= AccessibleStates.Selected; if (o.Focused && o.focusAt == i) s |= AccessibleStates.Focused; return s; } }
            public override Rectangle Bounds { get { var t = It; return t == null || !t.Vis || !o.IsHandleCreated ? Rectangle.Empty : o.RectangleToScreen(t.R); } }
            public override string DefaultAction { get { return "Open"; } }
            public override void DoDefaultAction() { int k = i; if (o.IsHandleCreated) o.BeginInvoke((Action)delegate { o.Fire(k); }); }
        }
    }

    // The big "Search anything" pill at the end of the tab row (PLAN 11.11a): looks like a box, opens the search (Ctrl+K / "/").
    sealed class SearchPill : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() { return new PressAccess(this, () => OnClick(EventArgs.Empty)); }
        readonly Feel feel;
        protected override void OnMouseDown(MouseEventArgs e) { feel.Press(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { feel.Lift(); base.OnMouseUp(e); }
        public SearchPill()
        {
            feel = new Feel(this);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Size = new Size((int)(280 * Draw.S), (int)(36 * Draw.S)); Cursor = Cursors.IBeam; TabStop = true; BackColor = Theme.Card;
            AccessibleRole = AccessibleRole.PushButton; AccessibleName = L.T("Search anything"); Text = AccessibleName;
        }
        protected override void OnMouseEnter(EventArgs e) { feel.Enter(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { feel.Leave(); base.OnMouseLeave(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; Motion.Key(() => OnClick(EventArgs.Empty)); } base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; float S = Draw.S; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            Kit.BarFrame(g, this, Theme.Card, feel.Hot, feel.Down, false, Focused);   /* 21 Dec: the same field frame as its neighbours; the blue magnifier is what catches the eye */
            if (Width < 100 * S) { Kit.Icon(g, "search", new RectangleF((Width - 16 * S) / 2, (Height - 16 * S) / 2, 16 * S, 16 * S), Kit.Accent("home")); return; }   /* narrow: the magnifier alone */
            Kit.Icon(g, "search", new RectangleF(12 * S, (Height - 16 * S) / 2, 16 * S, 16 * S), Kit.Accent("home"));
            string k = "Ctrl K"; var ks = g.MeasureString(k, Draw.fTiny);
            using (var m = new SolidBrush(Theme.Muted)) using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap, LineAlignment = StringAlignment.Center })
            {
                if (L.RunsRtl(L.T("Search tools, pages, problems"))) sf.FormatFlags |= StringFormatFlags.DirectionRightToLeft;   /* review 1.1.6 D1 #16: Arabic keeps its first word, the ellipsis goes at its end */
                g.DrawString(L.T("Search tools, pages, problems"), Draw.fSmall, m, new RectangleF(34 * S, 0, Math.Max(10 * S, Width - 70 * S - ks.Width), Height), sf);   /* review r2: a clear gap before the Ctrl K key on a narrow header */
                var kr = new RectangleF(Width - ks.Width - 22 * S, (Height - 18 * S) / 2, ks.Width + 8 * S, 18 * S);
                Theme.Fill(g, kr, 4 * S, Theme.Card); Theme.Stroke(g, kr, 4 * S, Theme.Line, 1); g.DrawString(k, Draw.fTiny, m, kr.X + 4 * S, kr.Y + 2 * S);
            }
        }
    }

    // A square icon button for the top bar (Settings, the ⋯ menu): the bar's own frame (Kit.BarFrame) and the icon; an
    // optional gold dot (points just earned)
    sealed class IconButton : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() { return new PressAccess(this, () => OnClick(EventArgs.Empty)); }
        readonly string icon; bool sel; readonly Feel feel; public bool Dot;
        protected override void OnMouseDown(MouseEventArgs e) { feel.Press(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { feel.Lift(); base.OnMouseUp(e); }
        public bool Selected { get { return sel; } set { if (sel != value) { sel = value; Invalidate(); } } }
        public IconButton(string icon, string name)
        {
            this.icon = icon; feel = new Feel(this);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Size = new Size((int)(36 * Draw.S), (int)(36 * Draw.S)); Cursor = Cursors.Hand; TabStop = true;
            AccessibleRole = AccessibleRole.PushButton; AccessibleName = L.T(name); Text = AccessibleName;
        }
        protected override void OnMouseEnter(EventArgs e) { feel.Enter(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { feel.Leave(); base.OnMouseLeave(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Enter || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; Motion.Key(() => OnClick(EventArgs.Empty)); } base.OnKeyDown(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; float S = Draw.S; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            Kit.BarFrame(g, this, Theme.Card, feel.Hot, feel.Down, sel, Focused);
            Kit.Icon(g, icon, new RectangleF((Width - 20 * S) / 2, (Height - 20 * S) / 2, 20 * S, 20 * S), sel ? Kit.Accent("home") : Kit.Mix(Theme.Sub, Kit.Accent("home"), feel.Hot));
            if (Dot) using (var d = new SolidBrush(Theme.Amber)) g.FillEllipse(d, Width - 11 * S, 1 * S, 9 * S, 9 * S);
        }
    }

    // A text box inside a rounded frame (the stock 3D border is gone).
    sealed class RoundBox : Panel
    {
        public readonly TextBox Box = new TextBox(); readonly Label cueLbl;
        public string Cue { get { return cueLbl.Text; } set { cueLbl.Text = value; if (string.IsNullOrEmpty(Box.AccessibleName) || Box.AccessibleName == lastCueName) { Box.AccessibleName = value; lastCueName = value; } } }   /* a screen reader says the hint, not just "edit" */
        readonly Ease edge, wrong;   /* the blue edge as you enter it; the red one when what is in it can't be used */
        public void Wrong() { wrong.Set(1); wrong.Go(0, 900); if (!wrong.Moving) wrong.Set(0); }
        string lastCueName; public Func<Color> Ground;   /* what is painted behind it when that isn't the page (a field on a white card) */
        // Label: a name drawn above the box that stays while you type (the cue inside disappears)
        string label = "";
        public string Label
        {
            get { return label; }
            set
            {
                bool had = label != ""; label = value ?? ""; float S = Draw.S; int lh = label != "" ? (int)(18 * S) : 0;
                if (had != (label != "")) { Height = (int)(36 * S) + lh; Padding = new Padding((int)(12 * S), Math.Max(2, (int)((36 * S - Box.PreferredHeight) / 2) - 1) + lh, (int)(12 * S), (int)(3 * S)); }
                Invalidate();
            }
        }
        public RoundBox(int width, Font font, string cue)
        {
            cue = L.T(cue); edge = new Ease(this, "edge", Invalidate); wrong = new Ease(this, "wrong", Invalidate);
            float S = Draw.S;
            DoubleBuffered = true; BackColor = Theme.Card;
            Size = new Size(width, (int)(36 * S)); Margin = new Padding(0, 0, (int)(10 * S), 0);
            Box.BorderStyle = BorderStyle.None; Box.Font = font;
            Padding = new Padding((int)(12 * S), Math.Max(2, (int)((36 * S - Box.PreferredHeight) / 2) - 1), (int)(12 * S), (int)(3 * S));   /* a bottom gap: the hint label must never paint over the border */
            Box.Dock = DockStyle.Fill; Box.BackColor = Theme.Card; Box.ForeColor = Theme.Ink;
            Box.GotFocus += delegate { edge.Go(1, Motion.Hover); }; Box.LostFocus += delegate { edge.Go(0, Motion.Hover); };
            cueLbl = new Label { Text = cue, Dock = DockStyle.Fill, Font = font, ForeColor = Theme.Muted, BackColor = Theme.Card, AutoSize = false, AutoEllipsis = true, Cursor = Cursors.IBeam, UseMnemonic = false };   /* one line, never half a second line */
            cueLbl.Click += delegate { Box.Focus(); };
            // 2 Dec (Arabic test: What's wrong?'s example came out as "...o"): an Arabic hint reads right to left from the box's
            // right edge, its "..." at its end - set again whenever the hint changes (a language switch relabels it)
            Action dir = delegate { cueLbl.RightToLeft = L.RunsRtl(cueLbl.Text) ? RightToLeft.Yes : RightToLeft.No; };
            dir(); cueLbl.TextChanged += delegate { dir(); };
            Controls.Add(cueLbl); Controls.Add(Box); cueLbl.BringToFront();
            // review 5 Dec: a language change gives the box another type (Draw.SwapFonts) - its text stays centred in the new line height
            Box.FontChanged += delegate { int lh = label != "" ? (int)(18 * Draw.S) : 0; Padding = new Padding(Padding.Left, Math.Max(2, (int)((36 * Draw.S - Box.PreferredHeight) / 2) - 1) + lh, Padding.Right, Padding.Bottom); };
            Action sync = delegate { cueLbl.Visible = !Box.Focused && Box.TextLength == 0; if (Box.Focused && Box.TextLength == 0) Native.SendMessage(Box.Handle, 0x1501, (IntPtr)1, cueLbl.Text); };   /* 26 Dec: EM_SETCUEBANNER - the hint stays, beside the cursor, until something is typed */
            Box.GotFocus += delegate { sync(); }; Box.LostFocus += delegate { sync(); }; Box.TextChanged += delegate { sync(); };
            Click += delegate { Box.Focus(); };
            Cue = cue;   /* and its spoken name - only a hint set later had one */
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Ground != null ? Ground() : Parent != null ? Parent.BackColor : Theme.Card);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            float lh = label != "" ? 18 * Draw.S : 0;
            if (lh > 0) using (var lb = new SolidBrush(Theme.Sub)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter }) g.DrawString(label, Draw.fSmall, lb, new RectangleF(2, 0, Width - 4, lh), nf);
            var r = new RectangleF(0.5f, 0.5f + lh, Width - 2, Height - 2 - lh);
            Theme.Fill(g, r, Kit.RMd * Draw.S, Theme.Card);   /* fields: md on the shared corner scale */
            Theme.Stroke(g, r, Kit.RMd * Draw.S, Kit.Mix(Kit.Mix(Theme.Line, Theme.Blue, edge.V), Theme.Red, wrong.V), 1 + Math.Max(edge.V, wrong.V));
        }
    }

    // ================================================================== connection list (owner-drawn, only visible rows painted)
    sealed class ConnList : Control, ITouchPan
    {
        sealed class Row { public Conn C; public DateTime First, Gone = DateTime.MinValue; public bool Initial; }
        readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        List<Row> view = new List<Row>();
        readonly VScrollBar sb = new VScrollBar();
        int hover = -1; string selKey;
        public string Filter = "All", Query = ""; public bool ShowIdle; public volatile bool ReadFailed;   /* review 1.1.6 D1 #17: Windows didn't hand over the table */
        public bool CanSniff;
        public event Action<Conn> SniffRequested, JourneyRequested, AppRequested;   /* AppRequested: the app's badge or name - its passport (21 Dec) */
        bool OnAppCell(int x) { var cols = Cols(Width); float sx = 14 * S; return x >= sx && x <= sx + cols[0] + 8 * S + cols[1]; }
        public event Action Changed;
        public event Action<string> HoverKey;   /* "state.<STATE>" while the pointer is on the hovered row's ?, null otherwise */
        string lastKey; RectangleF stateBadge; string stateBadgeKey;
        public RectangleF BadgeAt { get { return stateBadge; } }
        string KeyAt(Point p)
        {
            int i = RowAt(p.Y); var cols = Cols(Width); float x = 14 * S;
            if (i < 0) return null;
            // review 24 Nov: like the rest of the app, a card only from the small ? beside the hovered row's state
            return stateBadge.Width > 0 && RectangleF.Inflate(stateBadge, 3 * S, 3 * S).Contains(p) ? stateBadgeKey : null;
        }
        bool loaded;
        static readonly HashSet<string> named = new HashSet<string> { "Teams", "Chrome", "Edge", "Outlook", "OneDrive" };
        static float S { get { return Draw.S; } }
        static int RowH { get { return (int)(40 * S); } }
        static int HeadH { get { return (int)(28 * S); } }

        public ConnList()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Card; sb.Dock = DockStyle.Right; sb.Scroll += delegate { Invalidate(); }; Controls.Add(sb);
            TabStop = true;
        }

        public void Merge(List<Conn> fresh)
        {
            // bug-hunt L-263: the view is filtered and sorted again only when something that decides the order or the rows changed;
            // otherwise the same rows are just repainted (their times and the fading of closed ones move on)
            var now = DateTime.Now; var seen = new HashSet<string>(); bool changed = !loaded;
            foreach (var c in fresh)
            {
                seen.Add(c.Key); Row r;
                if (rows.TryGetValue(c.Key, out r)) { if (r.C.State != c.State || r.C.Host != c.Host || r.C.Proc != c.Proc || r.Gone != DateTime.MinValue) changed = true; r.C = c; r.Gone = DateTime.MinValue; }
                else { rows[c.Key] = new Row { C = c, First = now, Initial = !loaded }; changed = true; }
            }
            foreach (var r in rows.Values) if (!seen.Contains(r.C.Key) && r.Gone == DateTime.MinValue) { r.Gone = now; changed = true; }
            foreach (var k in rows.Where(kv => kv.Value.Gone != DateTime.MinValue && (now - kv.Value.Gone).TotalSeconds > 3).Select(kv => kv.Key).ToList()) { rows.Remove(k); changed = true; }
            loaded = true;
            if (changed) Rebuild(); else Invalidate();   /* redraw hunt 13 Dec: same rows, states, names and apps - the counts and the summary bar are the same too, so Changed (status line, summary) is not raised; only the ages move */
        }
        public void Rebuild()
        {
            string q = (Query ?? "").Trim().ToLowerInvariant();
            view = rows.Values.Where(r =>
            {
                var c = r.C;
                if (!ShowIdle && (c.State == "LISTEN" || c.State == "BOUND")) return false;
                if (Filter != "All" && (Filter == "Other" ? named.Contains(c.Proc) : c.Proc != Filter)) return false;
                if (q != "" && (c.Proc + " " + c.Host + " " + c.Remote + " " + c.Local + " " + c.Pid).ToLowerInvariant().IndexOf(q, StringComparison.Ordinal) < 0) return false;
                return true;
            }).OrderBy(r => r.C.Proc, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.C.Pid).ThenBy(r => r.C.State == "ESTABLISHED" ? 0 : 1).ThenBy(r => r.C.Host).ToList();
            int content = view.Count * RowH, visible = Math.Max(1, Height - HeadH);
            sb.Maximum = Math.Max(0, content); sb.LargeChange = visible; sb.SmallChange = RowH; sb.Enabled = content > visible;
            int maxV = Math.Max(0, content - visible); if (sb.Value > maxV) sb.Value = maxV;
            Invalidate();
            if (Changed != null) Changed();
        }
        public int Shown { get { return view.Count; } }
        public int Established { get { return view.Count(r => r.C.State == "ESTABLISHED"); } }
        public int SynSent { get { return view.Count(r => r.C.State == "SYN_SENT"); } }
        public void ReleaseAll() { rows.Clear(); view = new List<Row>(); }
        public Dictionary<int, string> PortToApp()
        {
            var m = new Dictionary<int, string>();
            foreach (var r in rows.Values) if (r.C.LocalPort > 0 && !m.ContainsKey(r.C.LocalPort)) m[r.C.LocalPort] = r.C.Proc;
            return m;
        }

        static readonly Color[] palette = { Theme.C("#0B7A75"), Theme.C("#C2410C"), Theme.C("#4F46E5"), Theme.C("#DC2626"), Theme.C("#2563EB"), Theme.C("#B91C1C"), Theme.C("#0369A1"), Theme.C("#15803D"), Theme.C("#A16207"), Theme.C("#7C3AED") };
        // how many connections each app has right now (the summary bar above the list), busiest first
        public List<KeyValuePair<string, int>> ByApp() { return view.Where(r => r.Gone == DateTime.MinValue).GroupBy(r => r.C.Proc, StringComparer.OrdinalIgnoreCase).Select(gr => new KeyValuePair<string, int>(gr.Key, gr.Count())).OrderByDescending(kv => kv.Value).ToList(); }
        // review 24 Nov (L-2): each app gets the next unused colour the first time it shows up, so the first ten apps never
        // share one (a hash put svchost, Steam, OneDrive, SearchHost and dwm on the same teal); the same app keeps its colour
        static readonly Dictionary<string, int> appSlot = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public static Color AppColor(string n)
        {
            n = n ?? ""; int i;
            lock (appSlot) { if (!appSlot.TryGetValue(n, out i)) { i = appSlot.Count % palette.Length; if (appSlot.Count < 500) appSlot[n] = i; } }
            return palette[i];
        }
        static Color[] StateColors(string st)
        {
            switch (st)
            {
                case "ESTABLISHED": return new[] { Theme.LvSoft(0), Theme.LvText(0) };
                case "SYN_SENT": return new[] { Theme.LvSoft(2), Theme.LvText(2) };
                case "CLOSE_WAIT": case "FIN_WAIT1": case "FIN_WAIT2": case "LAST_ACK": return new[] { Theme.LvSoft(1), Theme.LvText(1) };
                case "LISTEN": return new[] { Theme.BlueSoft, Theme.BlueDark };
                default: return new[] { Theme.Line2, Theme.Muted };
            }
        }
        int[] Cols(int w)
        {
            // badge, app, proto, remote, state, seen, journey + sniff
            int fixedW = (int)((34 + 62 + 116 + 64 + 140 + 6 * 8) * S), flex = Math.Max((int)(240 * S), w - fixedW - sb.Width - (int)(28 * S));
            return new[] { (int)(34 * S), (int)(flex * 0.3), (int)(62 * S), (int)(flex * 0.7), (int)(116 * S), (int)(64 * S), (int)(140 * S) };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            int w = Width - sb.Width; var cols = Cols(Width); float x0 = 14 * S;
            using (var muted = new SolidBrush(Theme.Muted)) using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub))
            using (var line = new Pen(Theme.Line2))
            using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                string[] heads = { "", "App", "Proto", "Remote", "State", "Seen", "" };
                float x = x0; for (int i = 0; i < heads.Length; i++) { g.DrawString(heads[i], Draw.fTiny, muted, x, 8 * S); x += cols[i] + 8 * S; }
                g.DrawLine(line, 0, HeadH - 1, w, HeadH - 1);
                g.SetClip(new Rectangle(0, HeadH, w, Height - HeadH));
                int first = sb.Value / RowH, top = HeadH - sb.Value % RowH;
                var now = DateTime.Now;
                for (int i = first, y = top; i < view.Count && y < Height; i++, y += RowH)
                {
                    var r = view[i]; var c = r.C;
                    Color bg = Theme.Card;
                    if (r.Gone != DateTime.MinValue) bg = Theme.RowGone;
                    else if (!r.Initial && (now - r.First).TotalSeconds < 3) bg = Theme.RowNew;
                    else if (c.Key == selKey) bg = Theme.RowSel;
                    else if (i == hover) bg = Theme.RowHot;
                    using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, 0, y, w, RowH);
                    if (bg != Theme.Card) Theme.Fill(g, new RectangleF(4 * S, y + 2 * S, w - 8 * S, RowH - 4 * S), 10 * S, bg);   /* rounded row tint */
                    else if (i + 1 < view.Count) g.DrawLine(line, x0, y + RowH - 1, w - x0, y + RowH - 1);
                    x = x0; float cy = y + RowH / 2f;
                    // grouped by app (24 Nov mockup): the badge and the name on an app's first row, with how many it has; its
                    // other rows leave that column empty so the app reads as one block
                    // review 24 Nov (ML-1): one block per running copy - two chrome.exe processes are two blocks, each with its PID
                    bool firstOfApp = i == 0 || !string.Equals(view[i - 1].C.Proc, c.Proc, StringComparison.OrdinalIgnoreCase) || view[i - 1].C.Pid != c.Pid;
                    if (firstOfApp)
                    {
                        int many = 1; for (int j = i + 1; j < view.Count && string.Equals(view[j].C.Proc, c.Proc, StringComparison.OrdinalIgnoreCase) && view[j].C.Pid == c.Pid; j++) many++;
                        var badge = new RectangleF(x, cy - 13 * S, 26 * S, 26 * S);
                        Theme.Fill(g, badge, 7 * S, AppColor(c.Proc));
                        using (var wb = new SolidBrush(Color.White)) g.DrawString(c.Proc.Length > 0 ? c.Proc.Substring(0, 1).ToUpperInvariant() : "?", Draw.fPill, wb, badge, center);
                        x += cols[0] + 8 * S;
                        Text2(g, c.Proc, many > 1 ? many + " " + AdeeboMeter.L.T("connections") + (c.Pid > 0 ? " · PID " + c.Pid : "") : c.Pid == 0 ? (c.State == "TIME_WAIT" ? "connection being closed" : "owner not reported") : "PID " + c.Pid, x, y, cols[1], ink, muted, Draw.fBodyB, Draw.fSmall);
                    }
                    else x += cols[0] + 8 * S;
                    x += cols[1] + 8 * S;
                    var ps = g.MeasureString(c.Proto, Draw.fMonoS); Theme.Fill(g, new RectangleF(x, cy - ps.Height / 2 - 2 * S, ps.Width + 6 * S, ps.Height + 4 * S), 5 * S, Theme.Line2);
                    g.DrawString(c.Proto, Draw.fMonoS, sub, x + 3 * S, cy - ps.Height / 2);
                    x += cols[2] + 8 * S;
                    string addr = c.Remote == "*" ? c.Local : c.Remote; if (c.HostFrom != "") addr += "  ·  name from " + c.HostFrom;
                    Text2(g, c.Host, addr, x, y, cols[3], ink, muted, Draw.fBodyB, Draw.fMonoS);
                    x += cols[3] + 8 * S;
                    var sc = StateColors(c.State); var ss = g.MeasureString(c.State, Draw.fMonoS);
                    Theme.Fill(g, new RectangleF(x, cy - ss.Height / 2 - 3 * S, ss.Width + 14 * S, ss.Height + 6 * S), (ss.Height + 6 * S) / 2, sc[0]);
                    using (var b = new SolidBrush(sc[1])) g.DrawString(c.State, Draw.fMonoS, b, x + 7 * S, cy - ss.Height / 2);
                    if (i == hover && !string.IsNullOrEmpty(c.State)) { stateBadge = new RectangleF(x + ss.Width + 20 * S, cy - 9 * S, 18 * S, 18 * S); stateBadgeKey = "state." + c.State; FullView.DrawBadge(g, stateBadge); }
                    x += cols[4] + 8 * S;
                    g.DrawString(Age(r, now), Draw.fMonoS, sub, x, cy - 7 * S);
                    x += cols[5] + 8 * S;
                    bool act = i == hover || c.Key == selKey;   /* the filled buttons on the row pointed at or selected; 26 Dec: Journey also shows, quietly, on each app's first row - it could only be found by pointing */
                    if (!act)
                    {
                        if (firstOfApp && Journeyable(c)) using (var b = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) g.DrawString(L.T("Journey"), Draw.fSmall, b, new RectangleF(x, cy - 13 * S, 66 * S, 26 * S), center);
                        if (firstOfApp && CanSniff && c.State != "BOUND") using (var b = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) g.DrawString(L.T("Sniff"), Draw.fSmall, b, new RectangleF(x + 72 * S, cy - 13 * S, 58 * S, 26 * S), center);
                        continue;
                    }
                    bool can = CanSniff && c.State != "BOUND";
                    bool jn = Journeyable(c); var jr = new RectangleF(x, cy - 13 * S, 66 * S, 26 * S);
                    Theme.Fill(g, jr, Kit.RSm * S, jn ? Theme.BlueSoft : Theme.Line2);
                    using (var b = new SolidBrush(jn ? (Theme.Dark ? Theme.Ink : Theme.BlueDark) : Theme.Muted)) g.DrawString(L.T("Journey"), Draw.fSmall, b, jr, center);
                    x += 72 * S;
                    var br = new RectangleF(x, cy - 13 * S, 58 * S, 26 * S);
                    Theme.Fill(g, br, Kit.RSm * S, can ? Theme.Blue : Theme.Line2);
                    using (var b = new SolidBrush(can ? Theme.OnBlue : Theme.Muted)) g.DrawString(L.T("Sniff"), Draw.fSmall, b, br, center);
                }
                g.ResetClip();
                if (view.Count == 0) g.DrawString(!loaded && !ReadFailed ? L.T("Reading...") : ReadFailed && Filter == "All" && Query == "" ? L.T("Couldn't read Windows' connection list just now - trying again.") : Voice.P("Nothing matches. Either the filter's too picky or it's really quiet out there.", "No connections match."), Draw.fBody, muted, x0, HeadH + 14 * S);
            }
        }
        static void Text2(Graphics g, string a, string b, float x, float y, int w, Brush ink, Brush muted, Font fa, Font fb)
        {
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                g.DrawString(a ?? "", fa, ink, new RectangleF(x, y + 3 * S, w, 18 * S), sf);
                g.DrawString(b ?? "", fb, muted, new RectangleF(x, y + 21 * S, w, 16 * S), sf);
            }
        }
        static string Age(Row r, DateTime now)
        {
            var t = now - r.First;
            string s = t.TotalMinutes < 1 ? ((int)t.TotalSeconds) + "s" : t.TotalHours < 1 ? ((int)t.TotalMinutes) + "m" : ((int)t.TotalHours) + "h " + t.Minutes + "m";
            return r.Initial ? s + "+" : s;
        }
        void InvalidateRow(int i) { if (i < 0) return; Invalidate(new Rectangle(0, HeadH + i * RowH - sb.Value - 1, Width, RowH + 2)); }
        int RowAt(int y) { if (y < HeadH) return -1; int i = (y - HeadH + sb.Value) / RowH; return i >= 0 && i < view.Count ? i : -1; }
        bool OnSniffButton(int x) { var cols = Cols(Width); float sx = 14 * S; for (int i = 0; i < 6; i++) sx += cols[i] + 8 * S; sx += 72 * S; return x >= sx && x <= sx + 58 * S; }
        bool OnJourneyButton(int x) { var cols = Cols(Width); float sx = 14 * S; for (int i = 0; i < 6; i++) sx += cols[i] + 8 * S; return x >= sx && x <= sx + 66 * S; }
        // the packet journey needs a conversation: a remote address and port
        // (a UDP socket has no fixed far end: the journey finds it from the packets)
        static bool Journeyable(Conn c) { return c.State != "LISTEN" && ((!string.IsNullOrEmpty(c.RemoteIp) && c.RemotePort > 0) || (c.Proto.StartsWith("UDP", StringComparison.Ordinal) && c.LocalPort > 0)); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = RowAt(e.Y); if (h != hover) { int was = hover; hover = h; stateBadge = RectangleF.Empty; stateBadgeKey = null; InvalidateRow(was); InvalidateRow(h); Update(); }   /* paint now, so the new row's ? is there for KeyAt (review 24 Nov L-9); the two rows only, not the list (redraw hunt 13 Dec) */
            string k = KeyAt(e.Location);
            Cursor = k != null ? Cursors.Help : h >= 0 && (OnSniffButton(e.X) || OnJourneyButton(e.X) || OnAppCell(e.X)) ? Cursors.Hand : Cursors.Default;
            if (k != lastKey) { lastKey = k; if (HoverKey != null) HoverKey(k); }
        }
        protected override void OnMouseLeave(EventArgs e) { if (hover != -1) { hover = -1; stateBadge = RectangleF.Empty; stateBadgeKey = null; Invalidate(); } lastKey = null; if (HoverKey != null) HoverKey(null); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus(); int i = RowAt(e.Y); if (i < 0) return;
            selKey = view[i].C.Key; Invalidate();
            if (OnSniffButton(e.X) && CanSniff && view[i].C.State != "BOUND" && SniffRequested != null) SniffRequested(view[i].C);
            else if (OnJourneyButton(e.X) && Journeyable(view[i].C) && JourneyRequested != null) JourneyRequested(view[i].C);
            else if (OnAppCell(e.X) && !string.IsNullOrEmpty(view[i].C.Proc) && view[i].C.Pid > 4 && AppRequested != null) AppRequested(view[i].C);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { int i = RowAt(e.Y); if (i >= 0 && CanSniff && view[i].C.State != "BOUND" && SniffRequested != null) SniffRequested(view[i].C); }
        // the keyboard: Up / Down / Page / Home / End move the selection (and scroll to it), Enter sniffs that flow
        protected override bool IsInputKey(Keys k) { var c = k & Keys.KeyCode; return c == Keys.Up || c == Keys.Down || c == Keys.PageUp || c == Keys.PageDown || c == Keys.Home || c == Keys.End || c == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (view.Count == 0) return;
            int cur = view.FindIndex(r => r.C.Key == selKey), page = Math.Max(1, (Height - HeadH) / RowH - 1), n = cur;
            switch (e.KeyCode)
            {
                case Keys.Up: n = cur < 0 ? 0 : cur - 1; break;
                case Keys.Down: n = cur + 1; break;
                case Keys.PageUp: n = cur - page; break;
                case Keys.PageDown: n = cur + page; break;
                case Keys.Home: n = 0; break;
                case Keys.End: n = view.Count - 1; break;
                case Keys.Enter: if (cur >= 0 && CanSniff && view[cur].C.State != "BOUND" && SniffRequested != null) SniffRequested(view[cur].C); e.Handled = true; return;
                default: return;
            }
            n = Math.Max(0, Math.Min(view.Count - 1, n)); selKey = view[n].C.Key; e.Handled = true;
            int top = n * RowH, max = Math.Max(0, sb.Maximum - sb.LargeChange + 1);
            if (top < sb.Value) sb.Value = Math.Min(max, top); else if (top + RowH > sb.Value + Height - HeadH) sb.Value = Math.Max(0, Math.Min(max, top + RowH - (Height - HeadH)));
            AccessibilityNotifyClients(AccessibleEvents.Selection, n);
            Invalidate();
        }
        int wheelRest;
        public bool PanBy(int dx, int dy)   /* a finger drag moves the list with the finger, pixel for pixel (Touch.cs) */
        {
            if (!sb.Visible || dy == 0) return false; int max = Math.Max(0, sb.Maximum - sb.LargeChange + 1);
            sb.Value = Math.Max(0, Math.Min(max, sb.Value + dy)); Invalidate(); return true;
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int max = Math.Max(0, sb.Maximum - sb.LargeChange + 1);
            wheelRest += e.Delta * RowH * 3; int px = wheelRest / 120; wheelRest -= px * 120;   /* touchpads send small steps: keep the remainder */
            sb.Value = Math.Max(0, Math.Min(max, sb.Value - px)); Invalidate();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (IsHandleCreated) Rebuild(); }
    }

    // ================================================================== Ctrl+Alt+A from anywhere (RegisterHotKey: no admin, no keyboard hook)
    sealed class HotKey : NativeWindow, IDisposable
    {
        readonly Action press; public readonly bool Ok;
        public HotKey(Action onPress) : this(Keys.A, onPress) { }
        // Ctrl+Alt+<key>: Ctrl+Alt+A opens the app, Ctrl+Alt+S is "it feels slow right now"
        public HotKey(Keys key, Action onPress)
        {
            press = onPress; CreateHandle(new CreateParams());
            // not on a keyboard where AltGr+<key> types a letter: the hotkey would eat that letter in every app
            Ok = !Native.AltGrTypes(key) && Native.RegisterHotKey(Handle, 1, 0x0001 /*ALT*/ | 0x0002 /*CTRL*/ | 0x4000 /*NOREPEAT*/, (uint)key);
        }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x0312) { try { press(); } catch { } } base.WndProc(ref m); }
        public void Dispose() { if (Handle != IntPtr.Zero) { Native.UnregisterHotKey(Handle, 1); DestroyHandle(); } }
    }

    // Day / night switch in the header: a sun and a moon on a little track. Click flips it; Settings keeps "Follow Windows".
    // A labelled on/off slider ("Details  ( o)"): click, Space or Enter flips it; the knob slides in a few frames.
    sealed class SlideSwitch : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() { return new SwitchAccess(this, () => on, () => OnClick(EventArgs.Empty)); }
        bool on; float knob, knobFrom; DateTime knobAt;
        public bool On { get { return on; } set { if (on != value) { on = value; if (Motion.On && !Motion.ByKey && IsHandleCreated) Slide(); else { Motion.Stop(this, "knob"); knob = on ? 1 : 0; } Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); } } }
        public SlideSwitch(string label, bool start)
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Text = label; on = start; knob = start ? 1 : 0; Cursor = Cursors.Hand; TabStop = true; AccessibleName = label; AccessibleRole = AccessibleRole.CheckButton;
            FitSize();
        }
        // from where the knob is now, so a second press half way turns it round
        void Slide()
        {
            knobFrom = knob; knobAt = DateTime.UtcNow;
            Motion.Run(this, "knob", delegate { double p = (DateTime.UtcNow - knobAt).TotalMilliseconds / Motion.Menu; knob = knobFrom + ((on ? 1 : 0) - knobFrom) * Motion.Out(p); float S = Draw.S; Invalidate(new Rectangle((int)(Width - 42 * S), 0, (int)(42 * S) + 1, Height)); return p < 1; }, delegate { knob = on ? 1 : 0; if (!IsDisposed) Invalidate(); });
        }
        void FitSize() { float S = Draw.S; Size = new Size((int)(TextRenderer.MeasureText(L.T(Text), Draw.fBody).Width + 52 * S), (int)(32 * S)); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); FitSize(); }
        protected override void OnClick(EventArgs e) { On = !On; base.OnClick(e); }
        bool held;
        protected override void OnKeyDown(KeyEventArgs e) { if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && !held) { held = true; Motion.Key(() => OnClick(e)); } base.OnKeyDown(e); }
        protected override void OnKeyUp(KeyEventArgs e) { held = false; base.OnKeyUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { held = false; Invalidate(); base.OnLostFocus(e); }
        protected override void Dispose(bool disposing) { if (disposing) Motion.Stop(this, "knob"); base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast; float S = Draw.S;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            string t = L.T(Text); var ts = g.MeasureString(t, Draw.fBody);
            using (var ink = new SolidBrush(Theme.Ink)) g.DrawString(t, Draw.fBody, ink, 0, (Height - ts.Height) / 2);
            var tr = new RectangleF(Width - 40 * S, (Height - 20 * S) / 2, 38 * S, 20 * S);
            Color off = Theme.Dark ? Theme.C("#3A4456") : Theme.C("#C9D1DC");
            Color fill = Color.FromArgb((int)(off.R + (Theme.Blue.R - off.R) * knob), (int)(off.G + (Theme.Blue.G - off.G) * knob), (int)(off.B + (Theme.Blue.B - off.B) * knob));
            Theme.Fill(g, tr, tr.Height / 2, fill);
            if (Focused && ShowFocusCues) Theme.Stroke(g, tr, tr.Height / 2, Theme.Blue, 2);
            float k = tr.Height - 6 * S, kw = k * (1 + 0.28f * (float)Math.Sin(Math.PI * Math.Max(0, Math.Min(1, knob)))), kx = tr.X + 3 * S + (tr.Width - kw - 6 * S) * knob;   /* a little longer half way, round again where it stops */
            Theme.Fill(g, new RectangleF(kx, tr.Y + 3 * S, kw, k), k / 2, Color.White);
        }
    }

    // 22 Dec: a control of our own drawing said it was a button, but a screen reader's (or any automation's) press did nothing:
    // Windows' own buttons bring the press along, a plain Control doesn't
    class PressAccess : Control.ControlAccessibleObject
    {
        readonly Action press; readonly Control c;
        public PressAccess(Control c, Action press) : base(c) { this.c = c; this.press = press; }
        public override string DefaultAction { get { return "Press"; } }
        public override void DoDefaultAction() { if (c.IsHandleCreated && c.Enabled) c.BeginInvoke(press); }
    }

    // an on/off switch as a screen reader should hear it: a check button that says whether it's checked
    sealed class SwitchAccess : PressAccess
    {
        readonly Func<bool> on;
        public SwitchAccess(Control c, Func<bool> on, Action press) : base(c, press) { this.on = on; }
        public override AccessibleRole Role { get { return AccessibleRole.CheckButton; } }
        public override AccessibleStates State { get { var st = base.State | AccessibleStates.Focusable; if (on()) st |= AccessibleStates.Checked; return st; } }
        public override string DefaultAction { get { return on() ? "Switch off" : "Switch on"; } }
    }
    sealed class ThemeSwitch : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() { return new SwitchAccess(this, () => Theme.Dark, () => OnClick(EventArgs.Empty)); }
        public ThemeSwitch()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size((int)(64 * Draw.S), (int)(32 * Draw.S)); Cursor = Cursors.Hand; TabStop = true; AccessibleName = L.T("Night theme");
        }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Cfg.SetTheme(Theme.Dark ? 0 : 1); }
        bool held;
        protected override void OnKeyDown(KeyEventArgs e) { if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && !held) { held = true; OnClick(e); } base.OnKeyDown(e); }
        protected override void OnKeyUp(KeyEventArgs e) { held = false; base.OnKeyUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { held = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; float S = Draw.S;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            var tr = new RectangleF(1, 2 * S, Width - 2, Height - 4 * S);
            Theme.Fill(g, tr, tr.Height / 2, Theme.Dark ? Theme.C("#2B3445") : Theme.C("#E8EEF7"));
            bool ring = Focused && ShowFocusCues; Theme.Stroke(g, tr, tr.Height / 2, ring ? Theme.Blue : Theme.Line, ring ? 2 : 1);
            float k = tr.Height - 6 * S, kx = Theme.Dark ? tr.Right - k - 3 * S : tr.X + 3 * S, ky = tr.Y + 3 * S;
            using (var kb = new SolidBrush(Theme.Dark ? Theme.C("#0F1622") : Color.White)) g.FillEllipse(kb, kx, ky, k, k);
            float cx = kx + k / 2, cy = ky + k / 2;
            if (!Theme.Dark)
            {   /* sun */
                using (var sun = new SolidBrush(Theme.C("#F5A524"))) g.FillEllipse(sun, cx - k * 0.2f, cy - k * 0.2f, k * 0.4f, k * 0.4f);
                using (var ray = new Pen(Theme.C("#F5A524"), 1.6f * S) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; g.DrawLine(ray, cx + (float)Math.Cos(a) * k * 0.3f, cy + (float)Math.Sin(a) * k * 0.3f, cx + (float)Math.Cos(a) * k * 0.4f, cy + (float)Math.Sin(a) * k * 0.4f); }
            }
            else
            {   /* moon: a disc with a bite taken out */
                using (var moon = new SolidBrush(Theme.C("#C9D5FF"))) g.FillEllipse(moon, cx - k * 0.3f, cy - k * 0.3f, k * 0.6f, k * 0.6f);
                using (var bite = new SolidBrush(Theme.C("#0F1622"))) g.FillEllipse(bite, cx - k * 0.12f, cy - k * 0.38f, k * 0.56f, k * 0.56f);
            }
            // the other icon, faint, on the empty side
            float ox = Theme.Dark ? tr.X + 3 * S + k / 2 : tr.Right - 3 * S - k / 2;
            using (var faint = new SolidBrush(Color.FromArgb(110, Theme.Muted)))
                if (Theme.Dark) g.FillEllipse(faint, ox - k * 0.16f, cy - k * 0.16f, k * 0.32f, k * 0.32f);
                else { g.FillEllipse(faint, ox - k * 0.26f, cy - k * 0.26f, k * 0.52f, k * 0.52f); using (var b2 = new SolidBrush(Theme.C("#E8EEF7"))) g.FillEllipse(b2, ox - k * 0.1f, cy - k * 0.36f, k * 0.5f, k * 0.5f); }
        }
    }

    // Hover card for explanations. Never takes focus, never steals clicks, one instance per engineer view.
    sealed class TipWin : Form
    {
        Explain.Entry e;
        public TipWin()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            if (SelfTest.Running) Opacity = 0;   /* 21 Dec: a test run in the background put its pop-ups on the screen of the person at the PC */
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 /*NOACTIVATE*/ | 0x80 /*TOOLWINDOW*/;   /* takes clicks now: it has a close button (24 Nov) */ return cp; } }
        protected override void OnHandleCreated(EventArgs ev)
        {
            base.OnHandleCreated(ev);
            try { int round = 2; if (Native.DwmSetWindowAttribute(Handle, 33 /*corner preference: round*/, ref round, 4) != 0) Program.Log("rounded tips not supported here"); } catch { }
        }
        public event Action Dismissed;
        RectangleF CloseRect { get { float S = Draw.S; return new RectangleF(Width - 34 * S, 8 * S, 26 * S, 26 * S); } }
        protected override void OnMouseDown(MouseEventArgs me)
        {
            base.OnMouseDown(me);
            if (CloseRect.Contains(me.Location)) { Hide(); if (Dismissed != null) Dismissed(); }
        }
        protected override void OnMouseMove(MouseEventArgs me) { base.OnMouseMove(me); Cursor = CloseRect.Contains(me.Location) ? Cursors.Hand : Cursors.Default; }
        public void ShowAt(Explain.Entry en, Point at, Form owner)
        {
            e = en; float S = Draw.S; int w = (int)(400 * S);
            int h = (int)(ExplainPaint.Paint(null, e, 16 * S, 14 * S, w - 52 * S, true) + 10 * S);
            var wa = Screen.FromPoint(at).WorkingArea;
            int x = at.X + (int)(18 * S), y = at.Y + (int)(22 * S);
            if (x + w > wa.Right) x = Math.Max(wa.Left, at.X - w - (int)(12 * S));
            if (y + h > wa.Bottom) y = Math.Max(wa.Top, at.Y - h - (int)(12 * S));
            h = Math.Min(h, wa.Height); if (y + h > wa.Bottom) y = wa.Bottom - h;   /* a tip taller than the room left: as much as fits, never off the screen */
            BackColor = Theme.Card;
            Bounds = new Rectangle(x, y, w, h);
            if (!Visible) { Owner = owner; Show(); }
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = Draw.WindowText; g.TextContrast = Draw.Contrast;
            g.Clear(Theme.Card);   /* not FillRectangle: with anti-aliasing on, its top and left pixel rows were only half painted - a grey frame (5 Dec, "grid visible") */
            using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            if (e != null) ExplainPaint.Paint(g, e, 16 * Draw.S, 14 * Draw.S, Width - 52 * Draw.S, true);
            // the close button, top right
            var cr = CloseRect; float k = 5 * Draw.S, cx = cr.X + cr.Width / 2, cy = cr.Y + cr.Height / 2;
            using (var p = new Pen(Theme.Sub, 1.6f * Draw.S) { StartCap = LineCap.Round, EndCap = LineCap.Round }) { g.DrawLine(p, cx - k, cy - k, cx + k, cy + k); g.DrawLine(p, cx + k, cy - k, cx - k, cy + k); }
        }
    }
}
