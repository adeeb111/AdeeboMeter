// AdeeboMeter's window on Linux - "The whole journey" of Check a destination. The steps and their picture are the Windows app's own files (pick-learn.py
// takes them); this is the little they expect around them: a surface to paint on, a clock, and the mouse.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace System.Windows.Forms
{
    enum DockStyle { None, Fill } [Flags] enum MouseButtons { None = 0, Left = 1 }
    sealed class MouseEventArgs : EventArgs { public MouseButtons Button; public Point Location; }
    // ticks come on the window's own thread, and none after Stop
    sealed class Timer : IDisposable
    {
        System.Threading.Timer t; int ms = 100; volatile int run; public event EventHandler Tick;
        public int Interval { get { return ms; } set { ms = value; if (t != null) t.Change(ms, ms); } }
        public void Start() { Stop(); int mine = ++run; t = new System.Threading.Timer(z => AdeeboMeter.Win.Invoke(() => { if (run == mine && t != null && Tick != null) Tick(this, EventArgs.Empty); }), null, ms, ms); }
        public void Stop() { run++; if (t != null) { t.Dispose(); t = null; } }
        public void Dispose() { Stop(); }
    }
}
namespace AdeeboMeter
{
    // the page's surface: where it stands in the window, and what can be pressed on it
    sealed class DB
    {
        public readonly List<Tuple<string, RectangleF, Action>> Acc = new List<Tuple<string, RectangleF, Action>>(); public Graphics On; public Point AutoScrollPosition; public Size Size = new Size(800, 600); public DockStyle Dock; public Size ClientSize { get { return Size; } } public int Width { get { return Size.Width; } } public int Height { get { return Size.Height; } }
        public event Action<object, MouseEventArgs> MouseDown, MouseUp, MouseMove; public Func<Point, bool> TouchGrab; public Action<Point> TouchDrag; public Func<Point, int, bool> WheelGrab;
        public void Invalidate() { Win.Repaint(); } public void Invalidate(Rectangle r) { Win.Repaint(); }
        public void Mouse(int what, float x, float y) { var e = new MouseEventArgs { Button = MouseButtons.Left, Location = new Point((int)x, (int)y) }; var go = what == 0 ? MouseDown : what == 1 ? MouseMove : MouseUp; if (go != null) go(this, e); }
    }
    sealed partial class FullView
    {
        readonly DB destCanvas = new DB(); DestResult dest; Timer stepPlay; Bitmap destMapBmp; string destMapKey = ""; static float S { get { return Draw.S; } }
        string tab { get { return Win.Tab; } set { Win.Tab = value; } } bool IsDisposed { get { return false; } } bool Visible { get { return Link.Seen; } }
        internal FullView() { TrekWire(); }
        void StepStopPlay() { if (stepPlay != null) { stepPlay.Dispose(); stepPlay = null; } }
        void StepDraw() { destCanvas.Invalidate(); }
        static void Prep(Graphics g) { }
        static void Act(DB on, RectangleF r, Action go, string name) { on.Acc.Add(Tuple.Create(name, r, go)); if (on.On != null) Win.Press(on.On, r, name, go); }
        void PaintDest(Graphics g) { destCanvas.Acc.Clear(); float x = 24 * S, w = destCanvas.Width - 48 * S, y = PaintDestSwitch(g, destCanvas, x, 8 * S, w); if (trekOn) PaintWalk(g, dest, x, y, w); }

        // ---------- what the page needs of it
        volatile DestResult next;
        internal void Put(DestResult d) { next = d; }   /* from the thread that ran the check; taken at the next paint */
        internal void Clear() { TrekLeave(); next = null; dest = null; trekOf = null; trek = null; }
        internal bool Has { get { var n = next; if (n != null) { Clear(); dest = n; } return dest != null; } }
        internal bool Follows { get { return trekOn; } }
        internal void Leave() { TrekLeave(); }
        internal float Top(Graphics g, float x, float y, float w, PointF at, SizeF view) { destCanvas.Acc.Clear(); destCanvas.On = g; destCanvas.AutoScrollPosition = new Point((int)at.X, (int)at.Y); destCanvas.Size = new Size((int)view.Width, (int)view.Height); return PaintDestSwitch(g, destCanvas, x, y, w); }
        List<Tuple<string, RectangleF, Action>> SwitchHits(Graphics g) { return destCanvas.Acc; }
        internal float Steps(Graphics g, float x, float y, float w) { try { return PaintWalk(g, dest, x, y, w); } finally { destCanvas.On = null; } }
        internal int At { get { return trekAt; } } internal int Last { get { return trek.Count - 1; } } internal PointF Handle { get { return new PointF(trekBar.X + destCanvas.AutoScrollPosition.X + 2, trekBar.Y + destCanvas.AutoScrollPosition.Y + 3); } }   /* for the self-test */
        internal bool Live { get { return TrekLive; } }
        internal bool Down(float x, float y) { if (!TrekLive) return false; destCanvas.Mouse(0, x, y); return trekDrag > 0; }
        internal bool Drag(float x, float y) { if (trekDrag == 0) return false; destCanvas.Mouse(1, x, y); return true; }
        internal void Up() { if (trekDrag > 0) destCanvas.Mouse(2, 0, 0); }
        internal bool Wheel(float x, float y, float d) { return TrekWheel(new Point((int)x, (int)y), (int)(d * 120)); }
        internal void Turn(int by) { WalkGo(dest, trekAt + by, true); }
    }

    static partial class Win
    {
        // the self-test: the Windows app's own check of this view, then the page here with the mouse and the keys
        internal static string WalkTest()
        {
            var go = Invoke; var was = Tab; Invoke = delegate { }; try
            {
                if (PacketWalk.StartTtl != 64) return "a packet of Linux starts with TTL 64"; string r = new FullView().WalkCheck(); if (r != "") return r; var d = Whole.Take(Json.Parse(Json.Write(Whole.Put(FullView.WalkSample()))) as Dictionary<string, object>); if (d == null) return "not carried over"; foreach (var s in PacketWalk.Of(d)) foreach (var t in new[] { s.Title, s.Why }.Concat(s.Does).Concat(s.Seen).Concat(s.Calc)) if (t.Contains("Windows")) return "Windows here: " + t;
                Go("dest"); lock (jobs) jobs["dest"] = new Job(); walk.Put(d); Func<string> look = () => { using (var b = new Bitmap(1028, 749)) using (var g = Graphics.FromImage(b)) Paint(g, 1028, 749); return ""; }; Func<string, bool> press = n => { look(); var h = hits.LastOrDefault(z => z.Said == n); if (h == null) return false; h.Go(); return true; };
                if (!press(L.T("The whole journey"))) return "no switch on the page"; look(); if (!walk.Live) return "the page doesn't open the journey"; if (!press(L.T("Next")) || walk.At != 1) return "Next on the page"; field = null; Press(Key.Right); if (walk.At != 2) return "the right arrow"; Press(Key.Left); Press(Key.Left); if (walk.At != 0) return "the left arrow"; look();
                var at = walk.Handle; Down(at.X, at.Y); Move(at.X + 9999, at.Y); Up(); if (walk.At != walk.Last) return "the slider went to " + walk.At + " of " + walk.Last; Move(5, 5); look(); if (walk.At != walk.Last) return "the slider sticks to the mouse"; Go("today"); if (walk.Live) return "it goes on behind another page"; return "";
            }
            finally { walk.Clear(); lock (jobs) jobs.Remove("dest"); Go(was); Invoke = go; }
        }
        static readonly FullView walk = new FullView();
        // a button of the journey's picture is a button of this window: the mouse, the Tab key and its ring
        internal static void Press(Graphics g, RectangleF r, string name, Action go) { Act(r, name, go); Ring(g, r, name, 6 * S); }
        static bool OnWalk { get { return Tab == "dest" && !finding && view.Contains(mouse) && walk.Live; } }
        // the check and the journey through it: the same answers, looked at in two ways
        static float Walked(Graphics g, Job j, float x, float y, float w) { if (j.On || !walk.Has) return Results(g, x, y, w, j); y = walk.Top(g, x, y, w, new PointF(ox, oy), view.Size); return walk.Follows ? walk.Steps(g, x, y, w) : Results(g, x, y, w, j); }
    }
}
