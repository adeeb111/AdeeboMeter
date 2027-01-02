// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== may the app animate right now, and the one timer that does it
    // Settings › General › Motion (2 Jan 2027): Follow Windows, Reduced (short fades, nothing travels) or Off. Follow Windows reads its
    // own "Show animations in Windows" switch (Settings › Accessibility › Visual effects - SPI_GETCLIENTAREAANIMATION, not the older
    // UI-effects flag). Never in Penny mode and never over Remote Desktop: only instant state changes there.
    static class Motion
    {
        static bool cached = true; static DateTime at = DateTime.MinValue;
        internal static int TestLevel = -1;   /* the self-test sets it: -1 = as set */
        // 2 = all of it, 1 = short fades only, 0 = nothing moves
        public static int Level
        {
            get
            {
                if (TestLevel >= 0) return TestLevel;
                if (Cfg.Preset == "penny" || Cfg.Motion == 2 || SystemInformation.TerminalServerSession) return 0; if (Cfg.Motion == 1) return 1;
                if ((DateTime.UtcNow - at).TotalSeconds < 10) return cached ? 2 : 0;   /* read at most every 10 s - paints ask often */
                at = DateTime.UtcNow;
                try { bool v; if (Native.SystemParametersInfo(0x1042, 0, out v, 0)) cached = v; } catch (EntryPointNotFoundException) { cached = true; } catch (DllNotFoundException) { cached = true; }
                return cached ? 2 : 0;
            }
        }
        public static bool On { get { return Level == 2; } }
        // true while a key press is being answered: what the keyboard starts is instant, however it is set
        public static bool ByKey { get { return byKey || keyAt != 0 && unchecked(Environment.TickCount - keyAt) < 250; } } static bool byKey; static int keyAt;
        public static void Key(Action a) { bool was = byKey; byKey = true; try { a(); } finally { byKey = was; } }
        // the window's own message filter (Touch.cs) says whether the last input was a key or the mouse: a menu or a page opened by a shortcut is instant too
        internal static void Input(bool key) { keyAt = key ? Environment.TickCount | 1 : 0; }

        // the speeds, in milliseconds: the same everywhere
        public const double Press = 120, Hover = 100, Menu = 180, Fade = 150, Step = 900;
        // quick start and soft stop: for what comes in or answers a press
        public static float Out(double t) { return Bez(0.23, 1, 0.32, 1, t); }
        // soft at both ends: for what travels across the screen
        public static float InOut(double t) { return Bez(0.77, 0, 0.175, 1, t); }
        static float Bez(double x1, double y1, double x2, double y2, double t)
        {
            if (!(t > 0)) return 0; if (t >= 1) return 1; double lo = 0, hi = 1, u = t;
            for (int i = 0; i < 20; i++) { double v = 1 - u, x = 3 * v * v * u * x1 + 3 * v * u * u * x2 + u * u * u; if (Math.Abs(x - t) < 0.0005) break; if (x < t) lo = u; else hi = u; u = (lo + hi) / 2; }
            double w = 1 - u; return (float)(3 * w * w * u * y1 + 3 * w * u * u * y2 + u * u * u);
        }

        // the one timer. It exists only while something moves: the last one to finish stops it. Each frame repaints its own small part
        sealed class Item { public Control C; public string Key; public Func<bool> Frame; public Action End; public int Every, Due; }
        static readonly List<Item> items = new List<Item>(); static Timer t;
        internal static int Running { get { return items.Count; } } internal static bool Ticking { get { return t != null; } } internal static long Frames;
        // frame: paints the next picture, false when it is over. end: run once when it is over, stopped by another or out of sight. every: ms between
        // frames (15 = about 63 a second; a small slow one needs fewer). c null: nothing to watch for being hidden
        public static void Run(Control c, string key, Func<bool> frame, Action end = null, int every = 15)
        {
            Stop(c, key); items.Add(new Item { C = c, Key = key, Frame = frame, End = end, Every = every, Due = Environment.TickCount }); Pace();
            if (t == null) { t = new Timer { Interval = Math.Max(15, items.Min(i => i.Every)) }; t.Tick += delegate { Tick(); }; t.Start(); }
        }
        public static void Stop(Control c, string key) { var i = items.FirstOrDefault(z => z.C == c && z.Key == key); if (i != null) Over(i); Rest(); }
        static void Over(Item i) { if (items.Remove(i) && i.End != null) i.End(); }
        static void Pace() { if (t == null || items.Count == 0) return; int ms = Math.Max(15, items.Min(i => i.Every)); if (t.Interval != ms) t.Interval = ms; }
        static void Rest() { if (items.Count > 0) { Pace(); return; } if (t != null) { t.Stop(); t.Dispose(); t = null; } }
        static bool Hidden(Control c) { if (c == null) return false; if (c.IsDisposed || !c.Visible) return true; var f = c.FindForm(); return f != null && f.WindowState == FormWindowState.Minimized; }
        internal static void Tick()
        {
            int now = Environment.TickCount;
            foreach (var i in items.ToArray())
            {
                if (!items.Contains(i)) continue; if (Hidden(i.C)) { Over(i); continue; } if (unchecked(now - i.Due) < 0) continue; i.Due = unchecked(now + i.Every - 8);   /* 8: a tick may come a little early */
                Frames++; bool more; try { more = i.Frame(); } catch { Over(i); Rest(); throw; } if (!more) Over(i);
            }
            Rest();
        }
    }
}
