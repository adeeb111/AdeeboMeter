// AdeeboMeter's window on Linux - the program: one window, painted by the app's own drawing code. It asks the engine and shows; closing it changes nothing.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace AdeeboMeter
{
    static partial class Program
    {
        public const string Version = "2.1.0-linux.1"; static Socket alone; public static bool Hidden;
        const string Help = "AdeeboMeter's window. Start it from the menu, or: adeebometer-window [page]\n\n  pages: today, wrong, traffic, outages, health, storage, services, history, replay, report, toolbox, shell, lab, gamer, stream, trade, ai, world, learn, games, settings\n  --corner        only the corner widget, no window\n  --run DIR       where the engine's door is (/run/adeebometer)\n  --shot FILE     one picture of the page and out again\n  --icon FILE     the icon as a PNG\n  --selftest | --version | --help";
        [STAThread]
        static int Main(string[] a)
        {
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture; string shot = "", size = "", page = ""; bool test = false;
            for (int i = 0; i < a.Length; i++) { string x = a[i], v = i + 1 < a.Length ? a[i + 1] : ""; switch (x) { case "--version": Console.WriteLine("AdeeboMeter window " + Version); return 0; case "--help": case "-h": Console.WriteLine(Help); return 0; case "--selftest": test = true; break; case "--run": Link.Dir = v; i++; break; case "--demo": Link.Demo = v; i++; break; case "--shot": shot = v; i++; break; case "--icon": File.WriteAllBytes(v, Shot.Icon(256)); return 0; case "--size": size = v; i++; break; case "--corner": Hidden = true; break; case "--verbose": Verbose = true; break; default: if (x.StartsWith("-", StringComparison.Ordinal)) { Console.Error.WriteLine("There is no option " + x + "."); return 2; } page = x; break; } }
            Sweep.Old(); Cfg.Load(); foreach (var z in new[] { "AB_LANG", "AB_THEME", "AB_ZOOM" }) { string v = Environment.GetEnvironmentVariable(z); int n; if (string.IsNullOrEmpty(v)) continue; if (z == "AB_LANG") Cfg.Lang = v; else if (int.TryParse(v, out n)) { if (z == "AB_THEME") Cfg.Theme = n; else Cfg.Zoom = n; } }
            L.Use(Cfg.Lang); Win.Look(); Draw.Init(Draw.ViewScale); if (page.StartsWith("learn:", StringComparison.Ordinal)) { Win.OpenLesson(page.Substring(6)); page = "learn"; } else if (page != "") try { Win.Go(page); } catch (InvalidOperationException) { Console.Error.WriteLine("There is no page \"" + page + "\"."); return 2; }
            if (test) return SelfTest.Run(); if (shot != "") return Shot.Take(shot, size); if (Regroup(a)) return 0; if (!Alone(page)) return 0; Link.Start();
            // the window speaks X11. A Wayland desktop runs it through XWayland, which nearly all bring along
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))) { Console.Error.WriteLine("This Wayland desktop has no XWayland, and AdeeboMeter's window needs it. Install it (the package is called xwayland, or xorg-x11-server-Xwayland on Fedora, xorg-xwayland on Arch) and sign in again.\nThe same answers without a window: adeebometer status"); return 1; }
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) { Console.Error.WriteLine("There is no screen here. The same answers without a window: adeebometer status"); return 1; }
            try { return AppBuilder.Configure<App>().UseX11().UseSkia().UseHarfBuzz().With(new X11PlatformOptions { RenderingMode = new[] { X11RenderingMode.Software }, WmClass = "adeebometer-window" }).StartWithClassicDesktopLifetime(new string[0]); } catch (Exception e) when (e.Message.Contains("XOpenDisplay")) { Console.Error.WriteLine("The screen " + Environment.GetEnvironmentVariable("DISPLAY") + " can't be opened. The same answers without a window: adeebometer status"); return 1; }
        }
        // the installer put this user in the group, but this session began before that: go on inside the group instead of asking for a new sign-in
        static bool Regroup(string[] a)
        {
            if (Link.Demo != "" || Environment.GetEnvironmentVariable("AB_SG") != null || !File.Exists("/usr/bin/sg")) return false; string me = Environment.UserName; try { if (!File.ReadLines("/etc/group").Any(l => l.StartsWith("adeebometer:", StringComparison.Ordinal) && l.Substring(l.LastIndexOf(':') + 1).Split(',').Contains(me))) return false; } catch (IOException) { return false; }
            try { using (var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)) s.Connect(new UnixDomainSocketEndPoint(Path.Combine(Link.Dir, "door.sock"))); return false; } catch (SocketException e) { if (e.SocketErrorCode != SocketError.AccessDenied) return false; }
            var p = new ProcessStartInfo("/usr/bin/sg") { UseShellExecute = false }; p.ArgumentList.Add("adeebometer"); p.ArgumentList.Add("-c"); p.ArgumentList.Add(string.Join(" ", new[] { Environment.ProcessPath }.Concat(a).Select(x => "'" + x.Replace("'", "'\\''") + "'"))); p.Environment["AB_SG"] = "1"; using (var q = Process.Start(p)) q.WaitForExit(); return true;
        }
        // one window a user: a second start brings the first to the front
        // after "su" the session's folder is still the other user's: only one we can write in is ours
        static bool Mine(string dir) { if (string.IsNullOrEmpty(dir)) return false; string f = Path.Combine(dir, "adeebometer-" + Environment.ProcessId); try { File.WriteAllText(f, ""); File.Delete(f); return true; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        static bool Alone(string page)
        {
            // a folder only this user can write: another account can neither take the name nor call this window. With none at all, a name in memory as a last way
            string screen = new string((Environment.GetEnvironmentVariable("DISPLAY") ?? "").Where(char.IsLetterOrDigit).ToArray()), dir = null; foreach (var d in new[] { Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"), Cfg.Dir, Path.Combine(Here.Home, ".config", "adeebometer") }) { if (dir != null) break; if (d != null && d.EndsWith("adeebometer", StringComparison.Ordinal)) try { Directory.CreateDirectory(d); } catch (IOException) { } catch (UnauthorizedAccessException) { } if (Mine(d) && System.Text.Encoding.UTF8.GetByteCount(d) < 70) dir = d;   /* the name of such a door can be 107 letters at most */ }
            string n = dir == null ? "\0adeebometer-window-" + Environment.UserName + screen : Path.Combine(dir, "adeebometer-window" + screen + ".sock"); if (dir != null) if (File.Exists(n)) try { using (var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)) s.Connect(new UnixDomainSocketEndPoint(n)); } catch (SocketException) { try { File.Delete(n); } catch (IOException) { } }   /* left behind by one that ended badly */ alone = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified); try { alone.Bind(new UnixDomainSocketEndPoint(n)); alone.Listen(4); } catch (SocketException) { try { using (var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)) { s.Connect(new UnixDomainSocketEndPoint(n)); s.Send(System.Text.Encoding.ASCII.GetBytes((Hidden ? "--corner" : page) + "\n")); } } catch (SocketException) { return true; } return false; }
            new Thread(() => { while (true) try { string to = ""; using (var c = alone.Accept()) { c.ReceiveTimeout = 500; var b = new byte[64]; try { to = System.Text.Encoding.ASCII.GetString(b, 0, c.Receive(b)).Trim(); } catch (SocketException) { } } Dispatcher.UIThread.Post(() => { if (to == "--corner") { Win.CornerSet(true); return; } if (App.Main != null) { if (to != "") try { Win.Go(to); } catch (InvalidOperationException) { } if (!App.Main.IsVisible) App.Main.Show(); if (App.Main.WindowState == WindowState.Minimized) App.Main.WindowState = WindowState.Normal; App.Main.Activate(); } }); } catch (SocketException) { return; } catch (ObjectDisposedException) { return; } }) { IsBackground = true }.Start(); return true;
        }
    }

    sealed class App : Application
    {
        public static Window Main; static Page page; public static bool Quit; static volatile bool Shown;
        public override void OnFrameworkInitializationCompleted()
        {
            var life = ApplicationLifetime as IClassicDesktopStyleApplicationLifetime; if (life == null) return; Action dark = () => { Program.SystemDark = PlatformSettings == null || PlatformSettings.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark; Win.Look(); }; dark(); page = new Page(); double k = Draw.ViewScale;
            Main = new Window { Title = "AdeeboMeter", Width = Cfg.W, Height = Cfg.H, MinWidth = 760, MinHeight = 480, Content = page, WindowStartupLocation = WindowStartupLocation.CenterScreen, Icon = new WindowIcon(new MemoryStream(Shot.Icon(128))), Background = new SolidColorBrush(Color.FromRgb(Theme.Page.R, Theme.Page.G, Theme.Page.B)) }; if (Cfg.Max) Main.WindowState = WindowState.Maximized;
            // never bigger than the screen it opens on (a small laptop, or everything at 200%): 40 is the title bar's
            var on = Main.Screens.Primary ?? Main.Screens.All.FirstOrDefault(); if (on != null) { double sw = on.WorkingArea.Width / on.Scaling, sh = on.WorkingArea.Height / on.Scaling - 40; Program.Log("screen: " + on.WorkingArea + " at " + on.Scaling); if (sw > 200 && sh > 200) { Main.MinWidth = Math.Min(Main.MinWidth, sw); Main.MinHeight = Math.Min(Main.MinHeight, sh); Main.Width = Math.Min(Main.Width, sw); Main.Height = Math.Min(Main.Height, sh); } }
            Action look = () => { Main.Background = new SolidColorBrush(Color.FromRgb(Theme.Page.R, Theme.Page.G, Theme.Page.B)); page.InvalidateVisual(); }; Win.ThemeChanged = look; if (PlatformSettings != null) PlatformSettings.ColorValuesChanged += delegate { dark(); look(); };
            Win.Repaint = () => { if (Dispatcher.UIThread.CheckAccess()) page.InvalidateVisual(); else Dispatcher.UIThread.Post(page.InvalidateVisual, DispatcherPriority.Background); }; Win.Copy = async s => { var c = Main.Clipboard; if (c != null) try { await c.SetTextAsync(s); } catch (Exception e) { Program.Log("copy: " + e.Message); } };
            string was = ""; Link.Fresh = () => { Corner.Fresh(); if (!Shown) return; string now = Win.Shows(); if (now == was) return; was = now; Win.Repaint(); }; Main.PropertyChanged += (o, e) => { if (e.Property == Window.WindowStateProperty) { Shown = Main.IsVisible && Main.WindowState != WindowState.Minimized; Link.On = Shown || Corner.Shown; } if (e.Property == Visual.IsVisibleProperty) { Shown = Main.IsVisible && Main.WindowState != WindowState.Minimized; Link.On = Shown || Corner.Shown; } };
            Win.Invoke = a1 => Dispatcher.UIThread.Post(a1);
            Win.CornerSet = on1 => { Cfg.Corner = on1; Cfg.Save(); Corner.Set(on1); Link.On = Shown || on1; if (!on1) Dispatcher.UIThread.Post(() => { if (Shown) { Main.Activate(); page.Focus(); } }); }; Corner.Gone = () => { Link.On = Shown; if (!Main.IsVisible) { Link.Stop(); life.Shutdown(); } }; life.ShutdownMode = ShutdownMode.OnExplicitShutdown; Main.Closed += delegate { Corner.Set(false); life.Shutdown(); };
            Main.Closing += (o, e) => { bool stay = Corner.Shown && !Quit && e.CloseReason != WindowCloseReason.OSShutdown && e.CloseReason != WindowCloseReason.ApplicationShutdown; if (Corner.Moving) Corner.Move(false); Cfg.Max = Main.WindowState == WindowState.Maximized; if (!Cfg.Max) { Cfg.W = (int)Main.Width; Cfg.H = (int)Main.Height; } Cfg.Save(); Win.EndTerm(); bool busy = Win.HaltAll(); if (stay) { e.Cancel = true; Main.Hide(); return; } Link.Stop(); if (busy) Thread.Sleep(150); }; Main.Opened += delegate { page.Focus(); Shown = true; Link.On = true; }; if (Program.Hidden) Cfg.Corner = true; if (Cfg.Corner) Corner.Set(true); if (!Program.Hidden) Main.Show(); base.OnFrameworkInitializationCompleted();
        }
    }
    // the one thing in the window: a picture recorded here, played when the screen wants it
    sealed class Page : Control
    {
        static readonly Cursor hand = new Cursor(StandardCursorType.Hand), beam = new Cursor(StandardCursorType.Ibeam);
        public Page() { Focusable = true; }
        public override void Render(DrawingContext c) { float w = (float)Bounds.Width, h = (float)Bounds.Height; if (w < 1 || h < 1) return; c.Custom(new Picture { P = Shot.Record(w, h), Bounds = new Rect(Bounds.Size) }); }
        void Point() { Cursor = Win.Hand ? hand : Win.Beam ? beam : Cursor.Default; }
        protected override void OnPointerMoved(PointerEventArgs e) { var p = e.GetPosition(this); if (Win.Move((float)p.X, (float)p.Y)) { Point(); InvalidateVisual(); } }
        protected override void OnPointerExited(PointerEventArgs e) { if (Win.Move(-1, -1)) InvalidateVisual(); }
        protected override void OnPointerPressed(PointerPressedEventArgs e) { Focus(); if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return; var p = e.GetPosition(this); Win.Down((float)p.X, (float)p.Y); e.Handled = true; }
        protected override void OnPointerReleased(PointerReleasedEventArgs e) { Win.Up(); InvalidateVisual(); }
        protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { Win.Wheel((float)e.Delta.Y); e.Handled = true; }
        protected override void OnTextInput(TextInputEventArgs e) { if (Win.InTerm) Win.TermType(e.Text, false); else Win.Type(e.Text); e.Handled = true; }
        protected override async void OnKeyDown(KeyEventArgs e)
        {
            bool ctrl = (e.KeyModifiers & KeyModifiers.Control) != 0, shift = (e.KeyModifiers & KeyModifiers.Shift) != 0, alt = (e.KeyModifiers & KeyModifiers.Alt) != 0; if (Win.InTerm) { if (ctrl && shift && e.Key == Avalonia.Input.Key.V || shift && !ctrl && e.Key == Avalonia.Input.Key.Insert) { e.Handled = true; var c = App.Main.Clipboard; string t = null; if (c != null) try { t = await c.TryGetTextAsync(); } catch (Exception x) { Program.Log("paste: " + x.Message); } Win.TermPaste(t); return; } if (Win.TermKey(e.Key.ToString(), ctrl, shift, alt)) { e.Handled = true; return; } if (!ctrl) return; } var k = Key.None; switch (e.Key)
            {
                case Avalonia.Input.Key.Tab: k = shift ? Key.BackTab : Key.Tab; break; case Avalonia.Input.Key.Enter: k = Key.Enter; break; case Avalonia.Input.Key.Escape: k = Key.Esc; break; case Avalonia.Input.Key.Up: k = Key.Up; break; case Avalonia.Input.Key.Down: k = Key.Down; break; case Avalonia.Input.Key.Left: k = Key.Left; break; case Avalonia.Input.Key.Right: k = Key.Right; break; case Avalonia.Input.Key.PageUp: k = Key.PageUp; break; case Avalonia.Input.Key.PageDown: k = Key.PageDown; break; case Avalonia.Input.Key.Home: k = Key.Home; break; case Avalonia.Input.Key.End: k = Key.End; break; case Avalonia.Input.Key.Back: k = Key.Back; break; case Avalonia.Input.Key.Delete: k = Key.Delete; break; case Avalonia.Input.Key.Space: if (!Win.Typing) k = Key.Enter; break;
                case Avalonia.Input.Key.A: if (ctrl) k = Key.SelectAll; break; case Avalonia.Input.Key.C: if (ctrl) k = Key.Copy; break; case Avalonia.Input.Key.V: if (ctrl) k = Key.Paste; break; case Avalonia.Input.Key.K: case Avalonia.Input.Key.F: if (ctrl) k = Key.Search; break; case Avalonia.Input.Key.OemPlus: case Avalonia.Input.Key.Add: if (ctrl) k = Key.ZoomIn; break; case Avalonia.Input.Key.OemMinus: case Avalonia.Input.Key.Subtract: if (ctrl) k = Key.ZoomOut; break; case Avalonia.Input.Key.D0: if (ctrl) k = Key.ZoomBase; break; case Avalonia.Input.Key.W: case Avalonia.Input.Key.Q: if (ctrl) { App.Quit = e.Key == Avalonia.Input.Key.Q; App.Main.Close(); return; } break;
            }
            if (k == Key.None) return; e.Handled = true; if (k == Key.Paste) { var c = App.Main.Clipboard; string t = null; if (c != null) try { t = await c.TryGetTextAsync(); } catch (Exception x) { Program.Log("paste: " + x.Message); } Win.Type(t); return; } Win.Press(k);
        }
    }
    sealed class Picture : ICustomDrawOperation
    {
        public SKPicture P; public Rect Bounds { get; set; } public void Dispose() { P.Dispose(); } public bool Equals(ICustomDrawOperation o) { return ReferenceEquals(o, this); } public bool HitTest(Point p) { return true; }
        public void Render(ImmediateDrawingContext c) { var f = c.TryGetFeature<ISkiaSharpApiLeaseFeature>(); if (f != null) using (var l = f.Lease()) l.SkCanvas.DrawPicture(P); }
    }
    static class Shot
    {
        public static SKPicture Record(float w, float h) { using (var r = new SKPictureRecorder()) { Win.Paint(new System.Drawing.Graphics(r.BeginRecording(new SKRect(0, 0, w, h))), w, h); return r.EndRecording(); } }
        public static byte[] Icon(int n) { using (var b = new System.Drawing.Bitmap(n, n)) { using (var g = System.Drawing.Graphics.FromImage(b)) { g.Clear(System.Drawing.Color.Transparent); Theme.Logo(g, new System.Drawing.RectangleF(0, 0, n, n), n >= 48); } return b.Png(); } }
        // a picture of one page, for looking at a change without a screen
        public static int Take(string file, string size)
        {
            var z = size.Split('x'); int w = z.Length == 2 ? int.Parse(z[0]) : 1028, h = z.Length == 2 ? int.Parse(z[1]) : 749; Link.Start(); var t = Stopwatch.StartNew(); while (Link.Now.Trouble == "wait" && t.ElapsedMilliseconds < 4000) Thread.Sleep(50); if (file == "icon") { File.WriteAllBytes(size, Icon(256)); return 0; } Record(w, h).Dispose(); Thread.Sleep(600);
            using (var b = new System.Drawing.Bitmap(w, h)) { using (var g = System.Drawing.Graphics.FromImage(b)) using (var p = Record(w, h)) g.K.DrawPicture(p); File.WriteAllBytes(file, b.Png()); } return 0;
        }
    }
}
