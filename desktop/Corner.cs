// AdeeboMeter's window on Linux - the corner widget: download and upload, always on top, faded. It takes no clicks (they go to what lies under it) except
// while it is being moved, and never the keyboard. Closing the window leaves it there; Ctrl Q, or Off in the settings, ends it.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using SkiaSharp;

namespace AdeeboMeter
{
    static class Corner
    {
        [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(IntPtr name);
        [DllImport("libX11.so.6")] static extern int XFlush(IntPtr d);
        [DllImport("libXext.so.6")] static extern void XShapeCombineRectangles(IntPtr d, IntPtr w, int kind, int x, int y, IntPtr rects, int n, int op, int order);
        [DllImport("libXext.so.6")] static extern void XShapeCombineMask(IntPtr d, IntPtr w, int kind, int x, int y, IntPtr mask, int op);
        static IntPtr display; static Window at; static Face face; public static bool Moving; public static Action Gone = delegate { }; static string was = "";
        public static bool Shown { get { return at != null; } }
        // the shape clicks can hit: nothing, or (while it is moved) all of it
        static void Through(bool on)
        {
            if (at == null) return; var h = at.TryGetPlatformHandle(); if (h == null) return; try { if (display == IntPtr.Zero) display = XOpenDisplay(IntPtr.Zero); if (display == IntPtr.Zero) return; if (on) XShapeCombineRectangles(display, h.Handle, 2, 0, 0, IntPtr.Zero, 0, 0, 0); else XShapeCombineMask(display, h.Handle, 2, 0, 0, IntPtr.Zero, 0); XFlush(display); } catch (DllNotFoundException e) { Program.Log("corner: " + e.Message); } catch (EntryPointNotFoundException e) { Program.Log("corner: " + e.Message); }
        }
        public static void Set(bool on)
        {
            if (!on) { Moving = false; var old = at; at = null; face = null; if (old != null) old.Close(); return; } if (at != null) return; double k = Cfg.Zoom / 100.0; face = new Face(); at = new Window { Title = "AdeeboMeter corner", Width = 168 * k, Height = 30 * k, CanResize = false, WindowDecorations = WindowDecorations.None, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Focusable = false, Opacity = 0.82, Content = face, WindowStartupLocation = WindowStartupLocation.Manual, TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent }, Background = Brushes.Transparent };
            at.Position = Spot(); var self = at; at.Closed += delegate { if (at != self) return; at = null; face = null; Moving = false; Gone(); };   /* somebody else closed it */ at.Opened += delegate { if (at != self) return; at.Position = Spot(); Through(!Moving); }; at.PositionChanged += (o, e) => { if (Moving) { Cfg.CornerX = e.Point.X; Cfg.CornerY = e.Point.Y; } }; at.Show();
        }
        // where it was put, if that is still on a screen; else the lower right corner
        static PixelPoint Spot()
        {
            var s = at.Screens; var p = new PixelPoint(Cfg.CornerX, Cfg.CornerY); if (Cfg.CornerX > int.MinValue && s.All.Any(z => z.Bounds.Contains(p))) return p; var on = s.Primary ?? s.All.FirstOrDefault(); if (on == null) return new PixelPoint(20, 20); var a = on.WorkingArea; return new PixelPoint((int)(a.Right - (at.Width + 14) * on.Scaling), (int)(a.Bottom - (at.Height + 14) * on.Scaling));
        }
        public static void Move(bool on) { Moving = on; Through(!on); if (!on) Cfg.Save(); if (face != null) face.InvalidateVisual(); }
        internal static string[] Says() { var d = Link.Now; if (d.Trouble != "") return new[] { "-", "-", "3" }; Func<double, string> f = v => double.IsNaN(v) ? "-" : v.ToString(v < 10 ? "0.0" : "0", System.Globalization.CultureInfo.InvariantCulture); return new[] { f(d.N("status.measured.download_mbps")), f(d.N("status.measured.upload_mbps")), d.Lv("status.level").ToString() }; }
        public static void Fresh() { if (at == null) return; string s = string.Join("|", Says()); if (s == was) return; was = s; Dispatcher.UIThread.Post(() => { if (face != null) face.InvalidateVisual(); }, DispatcherPriority.Background); }
        internal static void Paint(System.Drawing.Graphics g, float w, float h)
        {
            float k = h / 30f; var s = Says(); int lv = int.Parse(s[2]); var r = new System.Drawing.RectangleF(0.5f, 0.5f, w - 1, h - 1); Theme.Fill(g, r, 8 * k, Theme.Card); Theme.Stroke(g, r, 8 * k, Moving ? Theme.BlueLine : lv == 1 || lv == 2 ? Theme.Lv(lv) : Theme.Line, Moving || lv == 2 ? 2 : 1); Draw.LvDot(g, lv, 10 * k, 11 * k, 8 * k, 8 * k); using (var ink = new System.Drawing.SolidBrush(Theme.Ink)) using (var f = new System.Drawing.StringFormat { FormatFlags = System.Drawing.StringFormatFlags.NoWrap })
            {
                Arrow(g, 32 * k, 15 * k, k, false); Draw.Str(g, s[0], Draw.fBodyB, ink, new System.Drawing.RectangleF(40 * k, (h - Draw.fBodyB.GetHeight()) / 2, 52 * k, h), f); Arrow(g, 104 * k, 15 * k, k, true); Draw.Str(g, s[1], Draw.fBodyB, ink, new System.Drawing.RectangleF(112 * k, (h - Draw.fBodyB.GetHeight()) / 2, 52 * k, h), f);
            }
        }
        static void Arrow(System.Drawing.Graphics g, float x, float y, float k, bool up) { float d = up ? -1 : 1; using (var p = new System.Drawing.Pen(up ? Theme.Series(1) : Theme.BlueLine, 1.8f * k)) { g.DrawLine(p, x, y - 5 * k * d, x, y + 5 * k * d); g.DrawLine(p, x - 4 * k, y + 1 * k * d, x, y + 5 * k * d); g.DrawLine(p, x + 4 * k, y + 1 * k * d, x, y + 5 * k * d); } }
        sealed class Face : Control
        {
            public override void Render(DrawingContext c) { float w = (float)Bounds.Width, h = (float)Bounds.Height; if (w < 1 || h < 1) return; Draw.Use(Draw.ViewScale); using (var r = new SKPictureRecorder()) { Paint(new System.Drawing.Graphics(r.BeginRecording(new SKRect(0, 0, w, h))), w, h); c.Custom(new Picture { P = r.EndRecording(), Bounds = new Rect(Bounds.Size) }); } }
            protected override void OnPointerPressed(PointerPressedEventArgs e) { if (Moving && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) at.BeginMoveDrag(e); e.Handled = true; }
        }
        // "start with this PC": one small file in the user's own autostart folder, gone again when it is switched off
        static string Auto { get { return Path.Combine(Path.GetDirectoryName(Cfg.Dir), "autostart", "adeebometer-corner.desktop"); } }
        public static bool AtStart
        {
            get { return File.Exists(Auto); }
            set { try { if (value) { Directory.CreateDirectory(Path.GetDirectoryName(Auto)); File.WriteAllText(Auto, "[Desktop Entry]\nType=Application\nName=AdeeboMeter corner widget\nTryExec=" + (Environment.ProcessPath ?? "adeebometer-window") + "\nExec=\"" + (Environment.ProcessPath ?? "adeebometer-window") + "\" --corner\nIcon=adeebometer\nTerminal=false\n"); } else File.Delete(Auto); } catch (IOException e) { Program.Log("autostart: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("autostart: " + e.Message); } }
        }
    }
}
