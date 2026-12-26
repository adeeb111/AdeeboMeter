// AdeeboMeter - a small, quiet Windows companion for "is it me or the network?". Created by Adeeb Khan.
// .NET Framework 4.x, C# 5: builds with the csc.exe that ships with Windows (build_exe.cmd), no admin.
// No account. No telemetry. Never listens. Every packet it sends is listed in About ("What leaves your PC") - and you can switch
// each background one off. (It never listens on any port, never updates itself, never downloads anything.)
// In the background (Balanced, the default - Settings changes the pace): a ping to your gateway every 2 s; a ping to 1.1.1.1 every 15 s and
// one DNS lookup a minute at most (TCP 443 to it instead when ping never answers); once per network a 6-hop trace toward 1.1.1.1 with
// reverse-DNS names (to name your provider); and, only if you turn them on, one ping to your first pinned destination every 30 s
// and your added games' servers. Everything else - every Toolbox tool, the speed test, the ISP report, the Steam server list,
// Check a destination - runs only when you press it; when a check you started fails, Windows' own test page
// (msftconnecttest.com) is asked once (Settings can turn that off).
// Settings and the log live next to the exe (a Store copy: in its data folder; a portable copy: next to the exe too); history, usage, baselines, known
// devices and seen apps live in %LOCALAPPDATA%\AdeeboMeter (a portable copy: its data folder; History settings delete them); captures are deleted on exit.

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

// System DLLs (iphlpapi, dnsapi, dwmapi...) load from System32 only - never from the exe's own folder (DLL planting).
// These three suggest APIs that .NET Framework 4.x (what Windows' own csc.exe builds against) does not have.
[assembly: SuppressMessage("Usage", "CA2249", Scope = "module", Justification = ".NET Framework has no string.Contains(string, StringComparison)")]
[assembly: SuppressMessage("Performance", "CA1847", Scope = "module", Justification = ".NET Framework has no string.Contains(char)")]
[assembly: SuppressMessage("Performance", "CA1846", Scope = "module", Justification = ".NET Framework has no AsSpan")]
[assembly: SuppressMessage("Performance", "CA1865", Scope = "module", Justification = ".NET Framework has no string.StartsWith(char)")]
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
[assembly: System.Reflection.AssemblyTitle("AdeeboMeter")]
[assembly: System.Reflection.AssemblyProduct("AdeeboMeter")]
[assembly: System.Reflection.AssemblyDescription("Your PC. Your network. Human-readable. Agent-ready. An offline Windows network and PC companion.")]
[assembly: System.Reflection.AssemblyCopyright("Copyright (c) 2026 Adeeb Khan - GNU GPL v3")]
[assembly: System.Reflection.AssemblyTrademark("AdeeboMeter is a trademark of Adeeb Khan")]
[assembly: System.Reflection.AssemblyVersion(AdeeboMeter.Program.FileVersion)]
[assembly: System.Reflection.AssemblyFileVersion(AdeeboMeter.Program.FileVersion)]
[assembly: System.Reflection.AssemblyInformationalVersion(AdeeboMeter.Program.Version)]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]   /* web requests use Windows' TLS 1.2 / 1.3 defaults */

namespace AdeeboMeter
{
    // A clock for intervals that never jumps: setting the PC's clock back (dual boot, NTP after sleep, by hand) must not
    // freeze the probes or the sampler. Use it for "how long since" and "when is the next run" - never as a time of day.
    static class Clock
    {
        static readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        static readonly DateTime start = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static DateTime Mono { get { return start + sw.Elapsed; } }
        // hunt 19 T5-3: how long since a UTC time - a clock set back makes it "long ago" (due), never a negative wait for hours
        public static TimeSpan Since(DateTime utc) { var d = DateTime.UtcNow - utc; return d < TimeSpan.Zero ? TimeSpan.MaxValue : d; }
        // 19 Dec: how old something kept is (a file, a saved answer, a fetched list). Dated ahead of now (the clock went back, or
        // was wrong when it was saved) it is as old as can be - never "fresh" for ever. Five minutes ahead is clock wobble, counted as now.
        static readonly TimeSpan Wobble = TimeSpan.FromMinutes(5);
        public static TimeSpan AgeUtc(DateTime utc) { var d = DateTime.UtcNow - utc; return d < -Wobble ? TimeSpan.MaxValue : d < TimeSpan.Zero ? TimeSpan.Zero : d; }
        public static TimeSpan Age(DateTime local) { var d = DateTime.Now - local; return d < -Wobble ? TimeSpan.MaxValue : d < TimeSpan.Zero ? TimeSpan.Zero : d; }
    }
    // ================================================================== entry
    static class Program
    {
        static IDisposable HelperMark;   /* kept for the helper's whole life (hunt 19 T1-1) */
        public static string Dir;
        // 1.1.8 a light ("potato") PC: two cores or fewer, or about 4 GB of memory or less - it starts on Penny and is told so
        static double ramGB = -1;
        public static double RamGB { get { if (ramGB < 0) { ramGB = 0; try { var ms = new Native.MEMORYSTATUSEX(); if (Native.GlobalMemoryStatusEx(ms)) ramGB = ms.ullTotalPhys / 1073741824.0; } catch (Exception e) { if (e is OutOfMemoryException) throw; } } return ramGB; } }
        public static bool LowEnd { get { return IsLowEnd(Environment.ProcessorCount, RamGB); } }
        internal static bool IsLowEnd(int cores, double ram) { return cores <= 2 || ram > 0 && ram <= 4.5; }
        public static readonly DateTime Started = DateTime.Now;   /* the greeting lines speak for the first minute */
        // Installed from the Microsoft Store (an MSIX package): its own folder is read-only and Windows / the Store install,
        // update, start and remove it - so settings and reports go to AppData and the self-install / Run key are left alone.
        public static bool Packaged;
        // where settings and the log go: next to the exe when that folder can be written; a Store copy, or an exe in a
        // read-only place (Program Files, a network share, a locked-down PC), uses %LOCALAPPDATA%\AdeeboMeter instead -
        // so settings are kept and the install offer doesn't come back at every start
        static string writeDir; static int dirWritable = -1;
        static bool DirWritable { get { if (dirWritable < 0) dirWritable = CanWrite(Dir) ? 1 : 0; return dirWritable == 1; } }
        // 19 Dec (T5-5): a write failed - is the exe's folder still writable (a share dropped, a stick pulled, rights taken)?
        // If not, settings, the log and a portable copy's data move to %LOCALAPPDATA%\AdeeboMeter from now on. True = moved.
        internal static bool WriteDirLost()
        {
            if (dirWritable != 1 || Packaged || CanWrite(Dir)) return false;
            bool own = Portable;   /* asked while the answer is still known: its marker went with the stick */
            dirWritable = 0; writeDir = null;
            Log("the app's folder can't be written any more - saving to " + (own ? FallbackDir : LocalDir));
            return true;
        }
        public static string WriteDir { get { if (writeDir == null) writeDir = Packaged || !DirWritable || InDownloads ? FallbackDir : Dir; return writeDir; } }
        // An exe still sitting in Downloads: anything else in that folder may have come from any website, so files beside it
        // (a portable marker, a settings file with game "consent") aren't trusted - settings go to AppData instead.
        static int inDownloads = -1;
        public static bool InDownloads
        {
            get
            {
                if (inDownloads >= 0) return inDownloads == 1;
                inDownloads = 0;
                try
                {
                    if (string.IsNullOrEmpty(Dir)) return false;
                    // the Downloads folder and the Desktop themselves: where loose files arrive from anywhere. A folder unzipped inside them
                    // holds only what came in that zip - its AdeeboMeter.portable marker is honoured (round-3 #5)
                    var dl = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                    { var v = k == null ? null : k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string; if (!string.IsNullOrEmpty(v)) dl.Add(Environment.ExpandEnvironmentVariables(v)); }
                    string here = Path.GetFullPath(Dir).TrimEnd('\\', '/');
                    if (dl.Where(d => !string.IsNullOrEmpty(d)).Select(d => Path.GetFullPath(d).TrimEnd('\\', '/')).Any(d => string.Equals(d, here, StringComparison.OrdinalIgnoreCase))) inDownloads = 1;
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException || e is ArgumentException || e is NotSupportedException)) throw; }
                return inDownloads == 1;
            }
        }
        // 21 Dec (Tomas): a portable copy that can't write beside itself (a locked stick, a stick pulled) used the installed copy's own
        // folder - its settings, history and log mixed into another copy's. It has its own now, beside it.
        internal static string FallbackPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Portable ? "AdeeboMeter-portable" : "AdeeboMeter"); } }
        internal static string FallbackDir
        {
            get
            {
                if (!Portable) return LocalDir;
                string d = FallbackPath; try { Directory.CreateDirectory(d); } catch (IOException) { } catch (UnauthorizedAccessException) { } return d;
            }
        }
        internal static string LocalDir { get { string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdeeboMeter"); try { Directory.CreateDirectory(d); } catch (IOException) { } catch (UnauthorizedAccessException) { } return d; } }
        public static bool CanWrite(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            if (dir.Length > 200) return false;   /* a deep folder: the settings, log and their .tmp files would pass Windows' 260-character limit */
            try { string f = Path.Combine(dir, ".adeebometer-write-test-" + Guid.NewGuid().ToString("N")); File.WriteAllText(f, ""); File.Delete(f); return true; }
            catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is System.Security.SecurityException) return false; throw; }
        }
        static bool DetectPackaged()
        {
            try { int n = 0; return Native.GetCurrentPackageFullName(ref n, null) == 122; }   /* 122 = buffer too small: there IS a package; 15700 = none */
            catch (EntryPointNotFoundException) { return false; }
        }
        public const string Version = "2.0.0";
        public const string FileVersion = "2.0.0.0";   /* Windows wants four numbers - keep it in step with Version (the self-test checks) */
        public static bool DllSafety, IsWine;   /* true once DLLs can only come from System32 */
        public const string Tagline = "Your PC. Your network. Human-readable. Agent-ready.";
        public static int ForceTheme = -1;
        public static bool Restarted;   /* started by the Restart button: open the big window again once running */
        public static int StartViewMs = 1500;
        public static int SoakMin;   /* --soak <minutes>: walk every page, close and reopen the window, and report what grew (LeakWatch) */
        public static int TourHoldMs = 5000, TourCount;   /* --view tour: seconds on each finished result (--hold), how many tools (--count) */
        public static readonly int MyPid = System.Diagnostics.Process.GetCurrentProcess().Id;
        public static bool AskOpen, AskBenchRun;   /* Ask pilot: --ask opens it at start, --askbench measures it and quits */
        public static string StartView, StartTip, StartDest, StartFile;   /* StartFile: a locked .adeebo file to open (bug-hunt ML-127)   // debug: --view <page> [--tip <key>] [--dest <host>] opens the engineer view there (used for screenshots)   // -1 follow Windows, 0 light, 1 dark */
        public static bool WantDark() { return ForceTheme >= 2 && ForceTheme < Theme.Palettes.Length + 2 ? Theme.PaletteDark[ForceTheme - 2] : ForceTheme >= 0 ? ForceTheme == 1 : Theme.SystemDark(); }   /* 0 light, 1 dark, 2+ the named themes */

        // ReDoS guard: every Regex made without its own timeout (Regex.IsMatch, new Regex(...)) gets this one. Normal matches take
        // microseconds; a pattern that backtracks without end on odd input (a network reply, a file in the Terminal) stops here
        // with RegexMatchTimeoutException instead of hanging the app. Set first thing in Main, before any Regex is built.
        public static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(5);

        [STAThread]
        static int Main(string[] args)
        {
            AppDomain.CurrentDomain.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", RegexTimeout);
            System.Text.RegularExpressions.Regex.CacheSize = 64;   /* 19 Dec (perf pass): ~800 Regex.Match/Replace calls with ~hundreds of patterns - .NET keeps only 15 parsed, so the rest were parsed again on every call (measured: 2.8x slower when 40 patterns take turns). 64 costs well under 1 MB. */
            // DLL planting: a downloaded exe often runs from Downloads, where a file named like a Windows DLL could be
            // waiting. From here on, Windows loads DLLs for this process only from System32 (the app's own folder is never searched).
            // (skipped under Wine, whose system DLLs don't live in a real System32 - only the test lab runs there)
            try { IsWine = Native.GetProcAddress(Native.GetModuleHandle("ntdll.dll"), "wine_get_version") != IntPtr.Zero; } catch { }
            if (!IsWine) try { DllSafety = Native.SetDefaultDllDirectories(0x800 /*LOAD_LIBRARY_SEARCH_SYSTEM32*/) && Native.SetDllDirectory(""); } catch { DllSafety = false; }
            Dir = Path.GetDirectoryName(Application.ExecutablePath); Packaged = DetectPackaged();
            Native.DpiAware();
            if (args.Length == 1 && (args[0] == "--help" || args[0] == "-h" || args[0] == "/?")) args = new[] { "--tool", "help" };   /* 22 Dec: it opened the window */
            { int tq = Array.FindIndex(args, a => string.Equals(a, "--tool", StringComparison.OrdinalIgnoreCase)); if (tq >= 0) { HelperMark = Single.MarkHelper(); return AdeeboMeter.Mcp.Cli(args.Skip(tq + 1).ToArray()); } }   /* 20 Dec: one question from a command line, answered by the running copy */
            if (args.Any(a => string.Equals(a, "--mcp", StringComparison.OrdinalIgnoreCase))) { HelperMark = Single.MarkHelper(); return AdeeboMeter.Mcp.Serve(); }   /* hunt 19 T1-1: marked, so a launch never takes it for the running copy */   /* 5 Dec: an AI assistant's helper - stdin/stdout, no window, asks the running copy - before any window setup */
            if (!Packaged && Setup.PassOn(args)) return 0;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log("UI error: " + e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Log("Fatal: " + e.ExceptionObject); Crash.Write(e.ExceptionObject); };

            if (args.Any(a => string.Equals(a, "--dark", StringComparison.OrdinalIgnoreCase))) ForceTheme = 1;
            if (args.Any(a => string.Equals(a, "--light", StringComparison.OrdinalIgnoreCase))) ForceTheme = 0;
            if (args.Any(a => string.Equals(a, "--selftest", StringComparison.OrdinalIgnoreCase))) return SelfTest.Run();
            WidgetTrace = args.Any(a => string.Equals(a, "--widget-trace", StringComparison.OrdinalIgnoreCase));   /* the test script: move mode's steps to widget-trace.txt */
            int wg = Array.FindIndex(args, a => string.Equals(a, "--widget-gallery", StringComparison.OrdinalIgnoreCase)); if (wg >= 0 && wg + 1 < args.Length) return SelfTest.Gallery(args[wg + 1]);
            if (args.Any(a => string.Equals(a, "--perf", StringComparison.OrdinalIgnoreCase))) return SelfTest.Perf();
            int ri = Array.FindIndex(args, a => string.Equals(a, "--report", StringComparison.OrdinalIgnoreCase));
            if (ri >= 0) { if (ri + 1 >= args.Length) return 4;   /* no file name: the report couldn't be made */ int si = Array.FindIndex(args, a => string.Equals(a, "--seconds", StringComparison.OrdinalIgnoreCase)), sec; if (si < 0 || si + 1 >= args.Length || !int.TryParse(args[si + 1], out sec)) sec = 15; return Report.Run(args[ri + 1], sec); }
            int mt = Array.FindIndex(args, a => string.Equals(a, "--mibtest", StringComparison.OrdinalIgnoreCase));
            if (mt >= 0 && mt + 1 < args.Length) return SelfTest.MibTest(args[mt + 1]);
            if (args.Any(a => string.Equals(a, "--deeptest", StringComparison.OrdinalIgnoreCase)))
            {
                int mi = Array.FindIndex(args, a => string.Equals(a, "--minutes", StringComparison.OrdinalIgnoreCase)), min; if (mi < 0 || mi + 1 >= args.Length || !int.TryParse(args[mi + 1], out min)) min = 20;
                return SelfTest.Deep(!args.Any(a => string.Equals(a, "--local", StringComparison.OrdinalIgnoreCase)), Math.Max(2, Math.Min(60, min)));
            }
            AskOpen = args.Any(a => string.Equals(a, "--ask", StringComparison.OrdinalIgnoreCase)); AskBenchRun = args.Any(a => string.Equals(a, "--askbench", StringComparison.OrdinalIgnoreCase));
            { int si = Array.FindIndex(args, a => string.Equals(a, "--soak", StringComparison.OrdinalIgnoreCase)); int sm; if (si >= 0) SoakMin = si + 1 < args.Length && int.TryParse(args[si + 1], out sm) ? Math.Max(2, Math.Min(24 * 60, sm)) : 30; }
            int vi = Array.FindIndex(args, a => string.Equals(a, "--view", StringComparison.OrdinalIgnoreCase)); if (vi >= 0 && vi + 1 < args.Length) StartView = args[vi + 1];
            // --view-after <seconds>: wait for real measurements before opening the view (screenshots; 1.5 s when not given, at most 10 min)
            int va = Array.FindIndex(args, a => string.Equals(a, "--view-after", StringComparison.OrdinalIgnoreCase)); int vs; if (va >= 0 && va + 1 < args.Length && int.TryParse(args[va + 1], out vs)) StartViewMs = Math.Max(1500, Math.Min(600000, vs * 1000));
            int thi = Array.FindIndex(args, a => string.Equals(a, "--hold", StringComparison.OrdinalIgnoreCase)), th; if (thi >= 0 && thi + 1 < args.Length && int.TryParse(args[thi + 1], out th)) TourHoldMs = Math.Max(1, Math.Min(60, th)) * 1000;
            int tci = Array.FindIndex(args, a => string.Equals(a, "--count", StringComparison.OrdinalIgnoreCase)), tc; if (tci >= 0 && tci + 1 < args.Length && int.TryParse(args[tci + 1], out tc)) TourCount = Math.Max(0, tc);
            int tpi = Array.FindIndex(args, a => string.Equals(a, "--tip", StringComparison.OrdinalIgnoreCase)); if (tpi >= 0 && tpi + 1 < args.Length) StartTip = args[tpi + 1];
            int dsi = Array.FindIndex(args, a => string.Equals(a, "--dest", StringComparison.OrdinalIgnoreCase)); if (dsi >= 0 && dsi + 1 < args.Length) StartDest = args[dsi + 1];
            // a double-clicked .adeebo file ("--open <file>", or the bare path the Store's file association passes)
            int opi = Array.FindIndex(args, a => string.Equals(a, "--open", StringComparison.OrdinalIgnoreCase));
            string of = opi >= 0 && opi + 1 < args.Length ? args[opi + 1] : args.FirstOrDefault(a => a.EndsWith(".adeebo", StringComparison.OrdinalIgnoreCase));
            if (of != null && of.EndsWith(".adeebo", StringComparison.OrdinalIgnoreCase) && File.Exists(of)) StartFile = Path.GetFullPath(of);
            int ci = Array.FindIndex(args, a => string.Equals(a, "--check", StringComparison.OrdinalIgnoreCase));
            if (ci >= 0 && ci + 1 < args.Length) return SelfTest.CheckOnce(args[ci + 1]);
            int pi = Array.FindIndex(args, a => string.Equals(a, "--parse-test", StringComparison.OrdinalIgnoreCase));
            if (pi >= 0 && pi + 1 < args.Length) return SelfTest.ParseTest(args[pi + 1]);
            int rf = Array.FindIndex(args, a => string.Equals(a, "--remove-folder", StringComparison.OrdinalIgnoreCase)); if (rf >= 0 && rf + 1 < args.Length) return Setup.RemoveFolder(args[rf + 1]);
            // the uninstaller's helper can't delete itself: any later start tidies it away
            try { string helper = Path.Combine(Path.GetTempPath(), "AdeeboMeter-remove.exe"); if (File.Exists(helper)) File.Delete(helper); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            // test lab: draw the corner widget's card in a given style to a PNG (no window) - --render-card calls out.png
            int rc = Array.FindIndex(args, a => string.Equals(a, "--render-card", StringComparison.OrdinalIgnoreCase));
            if (rc >= 0 && rc + 2 < args.Length && args[rc + 2].EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                Cfg.WidgetStyle = args[rc + 1]; Cfg.Mode = "pro"; Draw.Init(1f); var mon = new Monitor(); mon.RefreshInterfaces(); mon.Start(); Thread.Sleep(8000);
                var snap = mon.Latest ?? new Snap(); using (var bmp = Draw.Card(snap, new Dictionary<string, System.Drawing.RectangleF>())) bmp.Save(args[rc + 2], System.Drawing.Imaging.ImageFormat.Png);
                mon.Stop(); return 0;
            }
            int wi = Array.FindIndex(args, a => string.Equals(a, "--write-icon", StringComparison.OrdinalIgnoreCase)); if (wi >= 0 && wi + 1 < args.Length) { try { File.WriteAllBytes(args[wi + 1], Theme.IcoBytes()); return 0; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)) throw; Console.Error.WriteLine("--write-icon: " + e.Message); return 2; } }

            // A downloaded copy offers to install itself; --uninstall comes from Settings > Apps or the tray menu.
            bool uninstall = args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));
            if (!Packaged && (uninstall || ((args.Length == 0 || args.Any(a => string.Equals(a, "--offer", StringComparison.OrdinalIgnoreCase))) && Setup.ShouldOffer()) || args.Any(a => string.Equals(a, "--offer", StringComparison.OrdinalIgnoreCase))))
            {
                bool here;
                using (var w = new SetupWindow(uninstall)) { Application.Run(w); here = w.RunHere; }
                if (!here) return 0;
            }

            bool created;
            var mtx = new Mutex(true, "Local\\AdeeboMeter.single", out created);
            // the Restart button: this copy was started by the running one, which is closing - wait for it to let go (20 s at most)
            Restarted = args.Any(a => string.Equals(a, "--restart", StringComparison.OrdinalIgnoreCase));
            // 2 Dec (Windows test): a start 2-3 s after the last copy was killed asked "isn't answering - close the stuck one?". The
            // killed copy's lock was left behind (abandoned) while a handle to it still lived, and "created" only says who made the
            // lock, never whether anyone still holds it. A lock nobody holds is ours at once
            if (!created) created = Single.Take(mtx, 0);
            if (!created && Restarted) created = Single.Take(mtx, 20000);
            // 22 Dec: the Store copy's startup task while another copy (the installed one, usually) runs or is just starting: end quietly -
            // it opened the full window at every sign-in. Asked only when the lock is taken; a start by hand goes on below
            if (!created && Packaged && StoreCopy.EndQuietly(StoreCopy.SignInStart(), StoreCopy.Running, () => Single.Take(mtx, 8000), ref created)) { Log("start: Windows' sign-in start, and another AdeeboMeter runs - this one ends"); return 0; }
            if (!created)
            {
                // an OLDER copy is running and this one is newer (a fresh download, maybe renamed "AdeeboMeter (1).exe"):
                // ask it to step aside and take over, instead of opening the old one and leaving you thinking you updated
                if (Single.RunningIsOlder())
                {
                    try { using (var q = EventWaitHandle.OpenExisting(Single.QuitName)) q.Set(); } catch (WaitHandleCannotBeOpenedException) { } catch (UnauthorizedAccessException) { }
                    created = Single.Take(mtx, 6000);
                }
            }
            if (!created)
            {
                string handed = null;
                if (StartFile != null) try { handed = Path.Combine(DataDir, "open-file.txt"); File.WriteAllText(handed, StartFile); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }   /* the running copy picks it up when asked to open */
                if (Single.AskRunningToOpen()) return 0;
                created = Single.Take(mtx, 0);   /* it ended while we knocked */
                // 2 Dec (PC session): a second start 4 s after the first got "isn't answering - close the stuck one?" - the first copy
                // was still starting (its window and doorbell come up seconds later), not stuck. A copy that started in the last
                // 30 s gets up to 20 s more before we ask; a double-click on the shortcut at login is the everyday case
                if (!created && Single.RunningStartedWithin(30)) { var wait = Stopwatch.StartNew(); while (wait.ElapsedMilliseconds < 20000) { if (Single.AskRunningToOpen()) return 0; if (Single.Take(mtx, 1000)) { created = true; break; } } }
                // no AdeeboMeter running in this session: the lock is a dead copy's on its way out - wait for it, never ask
                if (!created) { var others = Single.Others(); int running = others.Count; foreach (var p in others) p.Dispose(); if (running == 0) { created = Single.Take(mtx, 8000); if (!created) Log("start: the single-start lock is held but no AdeeboMeter is running"); } }
                if (created) { Log("start: the AdeeboMeter that held the single-start lock is gone - this one starts"); if (handed != null) try { File.Delete(handed); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; } }
                if (created && handed != null) try { File.Delete(handed); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }   /* 19 Dec (T1-12): this copy took over by any path - the note for "the running copy" goes */
            }
            if (!created)
            {
                // round 6 H6-L12: the running copy gave up stepping aside because a dialog of yours is open - it isn't stuck
                try
                {
                    string qb = Path.Combine(DataDir, "quit-busy.txt"); DateTime at;
                    if (File.Exists(qb) && DateTime.TryParse(File.ReadAllText(qb), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at) && (DateTime.UtcNow - at.ToUniversalTime()).TotalSeconds < 30)
                    { File.Delete(qb); MessageBox.Show("The AdeeboMeter that's running has a window open that's waiting for you (a dialog), so it didn't step aside.\n\nClose that window, then open this copy again.", "AdeeboMeter", MessageBoxButtons.OK, MessageBoxIcon.Information); return 0; }
                }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
                if (Single.Take(mtx, 2000)) Log("start: the AdeeboMeter that held the single-start lock let go - this one starts");   /* a copy still on its way out is never asked about */
                else
                {
                    var r = MessageBox.Show("AdeeboMeter is already running but isn't answering.\n\nClose the stuck one and start fresh?",
                        "AdeeboMeter", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r != DialogResult.Yes) return 0;
                    Single.KillOthers();
                    if (!Single.Take(mtx, 5000)) return 0;
                }
            }
            Log("Start " + Version);
            // release check 24 Nov: the first paint of Home took 250-750 ms cold and 20-40 ms warm - .NET compiling the drawing code
            // on first use. Multicore JIT remembers what start-up compiles and does it ahead on a spare core next time (a few KB
            // file beside the settings; method names only)
            System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"); } catch (Exception) { } });   /* read once off the window's thread (Home's market hours) */
            try { System.Runtime.ProfileOptimization.SetProfileRoot(WriteDir); System.Runtime.ProfileOptimization.StartProfile("AdeeboMeter-start.jit"); } catch (Exception e) { Log("jit profile: " + e.Message); }
            TouchPan.Install();   /* a finger drag scrolls the pages (Touch.cs) */
            Application.Run(new AppCtx());
            Log("Exit");
            // everything is saved and closed: the next copy (Restart, an update) needn't wait for Windows to finish taking this one apart
            // (21 Dec: up to half a minute on a busy PC)
            try { mtx.ReleaseMutex(); } catch (ApplicationException) { }
            GC.KeepAlive(mtx);
            return 0;
        }

        static readonly object logLock = new object();
        // The log: one line per message (newlines from network text flattened), invariant dates, the same message at most
        // once a minute (a stuck error can't write 20 lines a second), and at 256 KB it rolls to .log.1 instead of losing everything
        // tmp -> dst in one step where the drive allows it; on shares and USB sticks where File.Replace isn't supported, the
        // old file is moved aside first and put back if the new one can't take its place - the old file is never deleted
        // before the new one is in (a scanner holding it open used to lose points.txt or the key list)
        // "Show in folder" and the like: Windows' own explorer.exe by its full path (never one found first on the PATH or in
        // the working folder), started directly, and the Process handle let go at once (review)
        public static void Explorer(string args)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows); if (string.IsNullOrEmpty(win)) win = Environment.GetEnvironmentVariable("SystemRoot") ?? "";
            string exe = Path.Combine(win, "explorer.exe"); if (win == "" || !File.Exists(exe)) { Log("explorer.exe not found"); return; }   /* review r2: never a bare "explorer.exe" looked up from the current folder */
            using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args) { UseShellExecute = false })) { }
        }
        // 19 Dec (T7-7): a side file nobody can guess (a fixed "x.tmp" could be a link planted beforehand) - written, then swapped in
        // 19 Dec (H10-10): when an online ask was last tried, kept across restarts - a PC restarted five times a day asks once
        public static DateTime LastTried(string key) { try { var f = Path.Combine(DataDir, "tried-" + key + ".txt"); return File.Exists(f) ? File.GetLastWriteTimeUtc(f) : DateTime.MinValue; } catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) return DateTime.MinValue; throw; } }
        public static void MarkTried(string key) { try { File.WriteAllText(Path.Combine(DataDir, "tried-" + key + ".txt"), ""); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; } }
        // 19 Dec (T7-4): a temp file written and flushed to the disk before it is renamed - a power cut right after can't leave zeros
        internal static void WriteFlushed(string path, IEnumerable<string> lines, Encoding enc)
        {
            using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using (var w = new StreamWriter(f, enc ?? new UTF8Encoding(false))) { foreach (var l in lines) w.WriteLine(l); w.Flush(); f.Flush(true); }
            }
        }
        public static string TmpFor(string dst) { return dst + "." + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp"; }
        // what a failed write left behind (a crash between writing and swapping): gone after a day. A kept walk of a drive
        // (My storage: names of big and old files) not opened for 90 days goes too - 19 Dec (H2-29)
        public static void TidyTmp()
        {
            if (!ClockGuard.Good) return;   /* 21 Dec (Tomas 4): with a wrong clock every file looks days old - the ones in use too */
            /* 19 Dec (cleanup pass): what a run cut short (crash, power cut, sign-out) leaves in TEMP - the battery and policy
               reports, the du test folder - and the disk test's file, up to 8 GB, wherever it was written (TEMP, this user's
               folder, a drive's root). A day old: never a run still going. */
            string tmp = Path.GetTempPath(); Func<string, bool> old = f => { try { return Clock.Age(File.GetLastWriteTime(f)).TotalHours > 24; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } };
            var roots = new List<string> { tmp, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) };
            try { foreach (var dv in DriveInfo.GetDrives()) if (dv.DriveType == DriveType.Fixed && dv.IsReady) roots.Add(dv.RootDirectory.FullName); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            foreach (var r in roots.Where(z => !string.IsNullOrEmpty(z)).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach (var pat in r == tmp ? new[] { "AdeeboMeter-disktest-*.tmp", "adeebometer-battery-*.xml", "adeebometer-gp-*.xml" } : new[] { "AdeeboMeter-disktest-*.tmp" })
                    try { foreach (var f in Directory.GetFiles(r, pat)) if (old(f)) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
            try { foreach (var dd in Directory.GetDirectories(tmp, "am-du-*")) if (old(dd)) try { Directory.Delete(dd, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            /* 19 Dec PC review: by the last write or the last look (Storage.Opened sets the last-access time when My storage shows it) */
            try { if (Directory.Exists(DataDir)) foreach (var f in Directory.GetFiles(DataDir, "storage-*")) { DateTime wr = File.GetLastWriteTime(f), op = File.GetLastAccessTime(f); if (Clock.Age(op > wr ? op : wr).TotalDays > 90) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } } }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            foreach (var dir in new[] { DataDir, Path.Combine(DataDir, "lab") })
                try { if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.tmp")) if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"\.[0-9a-f]{12}\.tmp$") && Clock.Age(File.GetLastWriteTime(f)).TotalDays > 1) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public static void ReplaceFile(string tmp, string dst)
        {
            if (!File.Exists(dst)) { File.Move(tmp, dst); return; }
            try { File.Replace(tmp, dst, null); return; }
            catch (IOException) { } catch (PlatformNotSupportedException) { }
            string bak = dst + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".old";   /* review r2: a name of its own - <name>.bak is SafeFile.WriteKeep's last good copy and is never deleted here */
            File.Move(dst, bak);   /* if this fails, nothing moved: the old file stays and the error goes up */
            try { File.Move(tmp, dst); }
            catch (Exception) { try { if (!File.Exists(dst)) File.Move(bak, dst); } catch (IOException) { } catch (UnauthorizedAccessException) { } throw; }
            try { File.Delete(bak); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static string lastLogMsg = ""; static DateTime lastLogAt = DateTime.MinValue; static int lastLogRepeats;
        // Text that came from outside (a Wi-Fi name, a program's description): without invisible format characters - a
        // right-to-left override or zero-width joiner can make one name look like another, or move "(you)" to the wrong row
        public static string Plain(string t)
        {
            if (string.IsNullOrEmpty(t)) return t ?? "";
            bool any = false; foreach (char c in t) if (char.GetUnicodeCategory(c) == UnicodeCategory.Format || (char.IsControl(c) && c != '\t')) { any = true; break; }
            return any ? new string(t.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format && !char.IsControl(c)).ToArray()) : t;
        }
        // Copy a secret (a generated code): kept out of Win+V history and Cloud Clipboard, and out of clipboard monitors
        public static void CopySecret(string text)
        {
            var d = new System.Windows.Forms.DataObject(); d.SetData(System.Windows.Forms.DataFormats.UnicodeText, text);
            d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 1, 0, 0, 0 }));
            d.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
            d.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
            System.Windows.Forms.Clipboard.SetDataObject(d, false);
        }
        public static bool WidgetTrace;
        public static void Log(string m)
        {
            try
            {
                m = (m ?? "").Replace("\r", " ").Replace("\n", " ");
                lock (logLock)
                {
                    if (m == lastLogMsg && (Clock.Mono - lastLogAt).TotalSeconds < 60) { lastLogRepeats++; return; }
                    string extra = lastLogRepeats > 0 ? " (the line before repeated " + lastLogRepeats + " more times)" : "";
                    lastLogMsg = m; lastLogAt = Clock.Mono; lastLogRepeats = 0;
                    string p = Path.Combine(WriteDir, "AdeeboMeter.log");
                    if (File.Exists(p) && new FileInfo(p).Length > 256 * 1024) { string old = p + ".1"; if (File.Exists(old)) File.Delete(old); File.Move(p, old); }
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + m + extra + Environment.NewLine);
                }
            }
            catch { }
        }

        static int portable = -1;
        public static bool Portable { get { if (portable < 0) { try { portable = !string.IsNullOrEmpty(Dir) && !InDownloads && File.Exists(Path.Combine(Dir, "AdeeboMeter.portable")) ? 1 : 0; } catch (IOException) { portable = 0; } } return portable == 1; } }
        public static string DataDir
        {
            get
            {
                // portable / test copy: an empty file named AdeeboMeter.portable next to the exe keeps all data in a "data"
                // folder beside it - a second copy (a USB stick, a test build) never mixes with the installed one's history
                string d = Portable && DirWritable ? Path.Combine(Dir ?? "", "data") : FallbackDir;   /* a portable copy on read-only media falls back too */
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }
        public static string CaptureDir { get { string d = Path.Combine(DataDir, "captures"); try { Directory.CreateDirectory(d); } catch { } return d; } }
        // Every capture path must resolve inside AdeeboMeter's own capture folder (guards against path traversal).
        public static string SafeCapturePath(string fileName)
        {
            string root = Path.GetFullPath(CaptureDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(root, fileName));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("capture path outside the capture folder");
            return full;
        }
        public static volatile string LastCapture = "";   /* the newest capture this session - "Keep this capture" copies it out before exit deletes it */
        // every capture left from before - the ring, sniff folders, journeys - even after a crash, a kill, a power cut or a
        // logoff (full-payload traffic must not sit on disk). Runs at start and when Windows is ending the session.
        public static void CleanCaptures()
        {
            try
            {
                CleanUnder(CaptureDir, 0);
            }
            catch { }
        }
        // review: walked by hand - a junction or symbolic link inside the capture folder is never followed (it could point
        // anywhere on the PC) and never removed. Returns true when something stays in dir; empty folders below it go.
        static bool CleanUnder(string dir, int depth)
        {
            foreach (var f in Directory.GetFiles(dir, "*.pcap*")) try { File.Delete(f); } catch { }   /* a file link: only the link goes */
            bool left = Directory.GetFiles(dir).Length > 0;
            foreach (var d in Directory.GetDirectories(dir))
            {
                try
                {
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0 || depth >= 16) { left = true; continue; }
                    if (CleanUnder(d, depth + 1)) left = true; else Directory.Delete(d, false);
                }
                catch { left = true; }
            }
            return left;
        }
    }

    // Second launch asks the running copy to open its engineer view; a stuck copy can be replaced.
    // ================================================================== Settings the user controls (Settings page / tray). 0 seconds = off.
    static class Cfg
    {
        // background work while only the widget runs
        public static volatile int GwSec = 2, NetSec = 15, WifiSec = 30, AppsSec = 5;   /* Wi-Fi every 30 s with the window closed (every 10 s while it is open) - one quick Wi-Fi service query each (netsh only as a fallback) */ /* Balanced (Adeeb, 2026-11-12: Balanced takes the old Engineer timings, Penny is the light plan). The internet check is on from a fresh install (Adeeb, 2026-11-09): it pings 1.1.1.1 / 8.8.8.8 - outbound only, nothing is ever accepted; 0 in Settings turns it fully off */
        public static volatile bool Call = true;
        public static string ShWrite = "";   /* 14 Dec: folders Terminal may write in besides /data (allow <folder>), "|"-joined */
        public static volatile bool ShNumbers = true;   /* Terminal: line numbers on the right */
        public static volatile bool DriveWeekly = true;   /* 14 Dec: check every drive once a week while the PC is idle (DriveCheck.cs) */
        public static volatile int SoftHour = -1, SoftMin = 5;   /* 1.1.9, the daily soft run (SoftRun.cs): -2 off, -1 while the PC is idle, 0-23 after that hour; its minutes a day */
        public static volatile bool SecStrict;   /* 1.1.9: My PC > Security judges the same answers as a locked-down PC would (Security.Judge) */
        public static string FindGone = "";   /* Home's "Something you may not know": the findings put away with Got it, "|"-joined */
        public static string NotLeftover = "";            /* folders the user said aren't leftovers of removed apps, "|"-joined */
        public static volatile int McpLevel;   /* 5 Dec: Settings > General > AI assistants (Mcp.cs): 0 off (default), 1 look, 2 look and run checks, 3 act */
        public static volatile bool McpHome;   /* 13 Dec: may assistants point checks at this PC or the home network? Off = blocked */
        public static volatile string McpAsk = "window";   /* before acting: "window", "popup" or "none" (full control, the user's choice) */
        // engineer view (only while it's open)
        public static volatile string WPos = "";   /* where the widget sits: "corner|dx|dy" (tl tr bl br, 96-DPI pixels in from that corner); "" = bottom right, the default */
        // 24 Nov: the widget's presets and takeovers (WidgetPlus.cs)
        public static volatile string WSyms = "^GSPC,FX:USD,GCUSD", WMine = "down,ping,weather,market1", WSportKinds = "", WPinGame = "", WPlan = "m=;w=;e=;n=", WPosGame = "", SportsEvery = "5", WHeld = "", WBack = "";
        public static volatile bool WRainSoon, WSince = true;
        public static bool WHideNear, WHint = true;   /* WHint: the blue "how to move it" line on the card   // fade fully when the mouse comes near (off by default; Ctrl or the tray still unlock it to move) */
        public static volatile string WidgetScreen = "";   /* the screen the widget sits on ("" = the main screen); falls back to the main one if it's gone */
        // 23 Nov: a problem hidden on Home - "kind|mode|value|level|yyyyMMdd" (mode: day or while); HideNever: kinds never shown on Home
        public static string HideProblem = "", HideNever = "";
        public static string SetupUses = "";   /* QA 29 Nov CORE-ML3: the first question's picks ("calls,game"), kept with the step */
        public static volatile bool IpNames = true, Portal = true, SeenTip, Details, BigWidget;   /* BigWidget: the corner widget drawn 1.3x   // Details: the engineer toggle - raw values, sources and times on every finding */
        // history on by default (kept HistoryDays, rolling), alerts with quiet hours, watch-and-suggest, data cap, pinned watch
        public static volatile bool History = true, Alerts = true, Quiet = true, Watch = true, PinWatch, WorldCc, NewVer, OutMap; public static volatile string SecLists = "";   /* SecLists: CISA's exploited-flaws list for "Is this PC secure?" - "" off (default), "weekly", "daily" (1.1.8 plan S) */   /* NewVer: a weekly look for a newer release (off; 1.1.8) */   /* WorldCc: the registries' country lists for the My internet map (off; 1.1.8) */
        public static volatile bool Streams;   /* AM-CG-133: off until turned on (Streaming page) */
        // whole sections someone doesn't want: hidden from the bar and More, and their background work stops
        public static volatile string View = "";
        public static volatile string Corner = "moments";
        // Weather (Adeeb, 14 Nov): off until you turn it on; the place is one you typed (never located); "lat;lon;name"
        public static volatile bool WeatherOn, WeatherF, WWeather;   /* WWeather: the widget shows it only if you ask (Adeeb, 24 Nov) */ public static volatile string WeatherPlace = "", WeatherAcc = "normal", WeatherGeo = "", WeatherApi = "";   /* WeatherGeo/Api: another server than Open-Meteo's (24 Nov); empty = Open-Meteo */
        public static volatile int Zoom = 100;   /* the window's zoom in percent (80-175): Ctrl + / Ctrl - / Ctrl 0, Ctrl+wheel, right-click   // how the corner behaves: quiet (never changes by itself) / moments / view (Moments.cs)   // the view in use (Views.cs): everyday / gamer / streamer / trader / engineer / my-N */
        public static volatile string HiddenSecs = ""; public static readonly string[] Hideable = { "stream", "trade", "gamer", "sports", "ai" };   /* 28 Nov: Sports too - its own view */
        public static bool NavOff(string sec) { return sec == "stream" ? Off("stream") && Off("sports") : Off(sec); }   /* Streaming & sports shows while one of the two does */
        public static bool Off(string sec) { return ("," + HiddenSecs + ",").Contains("," + sec + ","); }
        static readonly char[] CommaOnly = { ',' };
        public static void SetOff(string sec, bool off) { var l = HiddenSecs.Split(CommaOnly, StringSplitOptions.RemoveEmptyEntries).Where(z => z != sec && Hideable.Contains(z)).ToList(); if (off) l.Add(sec); HiddenSecs = string.Join(",", l); }
        // Trading: the live broker panel is opt-in (a check every 2 s in market hours); end-of-day currencies on by default
        public static volatile bool TradeLive, TradeCrypto, TradeAlert = true, TradeFx, TradeEvening, Sports; public static volatile string TradeVenue = "both", SportTeams = "", FxList = MarketData.DefaultFx, Market = "", MarketCcy = "", MarketEx = "", SportLeagues = ""; public static volatile bool KickoffRemind, CasualFriday, CasualMoves, PhoneStandby = true; /* 1.1.6: the markets page's currencies; the Sports/Markets paper (cream, theme, white); reminders off until ticked */ public static volatile string TradeHost = "", TradeMode = "active";   /* Streaming: notice a stream (by its server names) and keep an eye on it while it plays */
        /* hunt-5: DevAlerts, LineAlertOpen and StreamLinks removed - nothing used them */
        public static volatile bool Unread;   /* another program held the settings file at the start: these are defaults or the backup copy, maybe not what the person chose last */
        public static volatile int KeepRecords = 12, KeepPrograms = 6, HistCapMb = 150, FlowKeepDays = 90, FlowCapMb = 200;   /* 21 Dec (Adeeb): flow results kept about 3 months */ public static volatile bool GpuHistory = true, SecWatch = true, ThreatMap, NavSec, NavApps; public static DateTime PausedUntil = DateTime.MinValue; public static volatile string AppCaps = "";   /* 21 Dec: Pause recording (until a time), per-app data limits "Chrome=50;OneDrive=20" (GB in 30 days) */
        public static volatile bool AskOn;   /* 22 Dec (Adeeb): off until turned on, "but easy to turn on" - the tray menu, a question in Ctrl+K, Settings */
        public static bool Paused { get { return DateTime.Now < PausedUntil; } }   /* 21 Dec (Adeeb, My Security): Watch my security (on), World threat snapshot (off - an online lookup, only on Refresh), the section joined a saved bar once */
        public static volatile bool SiteHist, AiLook, AiBar, AiView, AiTokens, AiProbe, AgentWatch = true;   /* 21 Dec (review): Watch AI agents (on), Check AI services - AdeeboMeter's own handshake to them (off) */ public static double KwhPrice; public static volatile string AiPlans = "";   /* 21 Dec (AI agents): Count tokens (off), the price of a kWh (0 = not set), your AI plans "name|monthly;..." */   /* AiBar: AI & Agents was put on the bar once, when an AI app was first found */   /* 21 Dec: History & data - how long records and program records are kept (months), the size limit for all history, pinned sites' history (off), Look at Ollama (off) */
        public static volatile bool Hist30; public static volatile string MajorOff = "";   /* 20 Dec: Hist30 - the old 3-day default became 30 once; MajorOff - the kinds moved from major to minor (Settings > Alerts) */
        public static volatile int HistoryDays = 30, CapGB, OnlineMin = 30;   /* OnlineMin: online lookups switch themselves off after this */
        public static volatile int LiveMin = 15, SniffSec = 30;
        // widget
        public static volatile int Fade = 77, DwellMs = 800; public static string Follow = "";
        // Gamer Zone: GameIds = games the user clicked (consent to contact their servers); background ping every GameBgSec
        // to up to GameBgServers servers; every second while a game is open (GameFast); history kept GameDays
        public static string GameIds = "";
        public static volatile int GameBgSec = 30, GameBgServers = 3, GameDays = 14;
        public static volatile bool GameFast = true, GameAuto = true, GameWidget = true, Buddy = true; public static int OutageBest; public static volatile string BuddyHat = "";   /* Buddy: the widget shows a little face that feels what the network feels */
        public static volatile string WidgetStyle = "auto";
        // Simple (the dots, What's wrong?, speed, history, Gamer Zone) or Pro (every tab). "" = not chosen yet (a new install:
        // shown as Simple with the choice on the home page); an upgrade from 1.1.4 keeps Pro - nothing it had disappears
        // navigation (PLAN 11.11): the tabs on the bar in order (the rest are under More), Classic tabs or the Sidebar, the
        // right-hand strip open or slim, the user's own tabs ("name=item;item" separated by "|"), the one-time Sidebar card seen
        public static volatile string Nav = "home,check,pc,myapps,sec,toolbox,shell,lab,time,learn,calc,gamer,stream,trade,ai", Layout = "sidebar", TextFont = "brand", MyTabs = "", Searches = "", BuddyFace = "drawn", WUnits = "bits", WDir = "both", FmpEvery = "15";   /* the speed widget: Mb/s or MB/s; both directions, download or upload */
        public static volatile int WelcomeStep = -1;   /* 28 Nov: the four welcome cards on Home - -1 not in the file yet, 0-3 the card shown, 4 done */
        public static volatile bool WGraph = true, WTotal = true, SetupDone = true;   /* SetupDone: false only on a fresh install until the 3 questions are answered or skipped   // Searches: the last few "Search anything" words, newest first, "|" between */
        public static volatile bool SideOpen = true, SidebarTried; static bool mood2Seen;
        public static volatile string TbPins = "";   /* your own Toolbox pins (Every tool), tool ids, up to 12 */
        public static volatile string Mode = "", Lang = "en", TbView = "list", LearnView = "goal", OverlayAt = "", AskAt = "";   /* AskAt: where the Ask window was left ("x,y,w,h")   OverlayAt: where the stream overlay was left ("x,y") */   /* TbView: the Toolbox by question ("q") or the classic list ("list")   // Lang: the UI language (L.Languages) */
        public static volatile bool Points = true;   /* points (Settings): on from day 1; off hides the button and pauses earning, the total is kept */
        public static volatile string SpeedServer = "auto";   /* the speed test's server: "auto" (Cloudflare, nearest) or an id from the list */
        public static bool Simple { get { return Mode != "pro"; } }   /* auto (follows what you are doing) / everyday / gamer */
        public static string Preset = "balanced";
        public static readonly List<string> Pins = new List<string>();   /* saved destinations, max 5. Changed on the UI thread under lock (Pins); readers on other threads copy it under the same lock */
        public static Action Save = delegate { };
        public static Action<int> SetTheme = delegate { }; public static Func<int> GetTheme = () => -1;
        public static Action<bool> SetAutoStart = delegate { }; public static Func<bool> GetAutoStart = () => false;

        public static void ApplyPreset(string p)
        {
            Preset = p;
            // Penny: the lightest touch. Balanced (the default; Engineer was merged into it - the same timings): every check close. Gamer: the same, plus more game servers, more often.
            if (p == "penny") { GwSec = 30; NetSec = 300; WifiSec = 120; AppsSec = 30; Call = false; GameBgSec = 60; GameBgServers = 3; }
            else if (p == "gamer") { GwSec = 2; NetSec = 15; WifiSec = 10; AppsSec = 5; Call = true; GameBgSec = 10; GameBgServers = 5; }
            else { Preset = "balanced"; GwSec = 2; NetSec = 15; WifiSec = 30; AppsSec = 5; Call = true; GameBgSec = 30; GameBgServers = 3; }
        }
        // hunt 19 T8-1: the checks' pace is what preset p sets (an imported file's own intervals mean "custom")
        public static bool MatchesPreset(string p)
        {
            int gw = GwSec, net = NetSec, wifi = WifiSec, apps = AppsSec, gbs = GameBgSec, gbn = GameBgServers; bool call = Call; string pre = Preset;
            ApplyPreset(p); bool same = gw == GwSec && net == NetSec && wifi == WifiSec && apps == AppsSec && gbs == GameBgSec && gbn == GameBgServers && call == Call;
            GwSec = gw; NetSec = net; WifiSec = wifi; AppsSec = apps; GameBgSec = gbs; GameBgServers = gbn; Call = call; Preset = pre;
            return same;
        }
        // background checks per minute, on top of the once-a-second counter read the widget always does
        public static int JobsPerMinute() { return JobsPerMinute(GwSec, NetSec, WifiSec, AppsSec, Preset == "penny" ? 60 : 10, Preset == "penny" ? 3 : 1); }
        static int JobsPerMinute(int gw, int net, int wifi, int apps, int ifs, int k)
        {
            Func<int, double> per = delegate(int sec) { return sec > 0 ? 60.0 / sec : 0; };
            /* the Brain PC jobs (Brain.cs): counters 5 s, frozen windows 10 s, router MAC 30 s, disk users 60 s, leaks 300 s - each k times slower on Penny */
            double pc = per(5 * k) + per(10 * k) + per(30 * k) + per(60 * k) + per(300 * k);
            return (int)Math.Round(per(ifs) /*adapters*/ + per(gw) + per(net) + (net > 0 ? per(Math.Max(net, 60)) : 0) /*DNS: at most once a minute*/ + per(wifi) + 2 * per(apps) + pc);
        }
        // what a preset would cost, worked out without touching the live settings the monitor reads
        // game pings in the background, per minute, once a game is watched (more while one is played) - shown next to the checks
        public static int GameJobsPerMinute() { return Games.Monitored().Count == 0 || GameBgSec <= 0 || Off("gamer") ? 0 : GameBgServers * 60 / GameBgSec; }
        public static int GameJobsForPreset(string p) { return p == "penny" ? 3 * 60 / 60 : p == "gamer" ? 5 * 60 / 10 : 3 * 60 / 30; }
        public static bool PresetSaved;   /* the settings file named a preset (an old file without one keeps its own intervals) */
        public static int JobsForPreset(string p)
        {
            if (p == "penny") return JobsPerMinute(30, 300, 120, 30, 60, 3);
            return JobsPerMinute(2, 15, p == "gamer" ? 10 : 30, 5, 10, 1);   /* Balanced checks Wi-Fi every 30 s, Gamer every 10 s */
        }
        // security hunt 13 Dec: one setting is one line - a value holding a line break (a pin an AI assistant sent with "\nmcpask=none"
        // in it) would have become settings of its own at the next start; breaks are written as spaces
        public static IEnumerable<string> Lines() { return Lines0().Select(l => l.IndexOf('\r') >= 0 || l.IndexOf('\n') >= 0 ? l.Replace('\r', ' ').Replace('\n', ' ') : l); }
        // 19 Dec (T5-12): settings this version doesn't know (a newer version wrote them) - written back as they were, so running an
        // older copy once never wipes them
        public static readonly Dictionary<string, string> Newer = new Dictionary<string, string>(StringComparer.Ordinal);
        static IEnumerable<string> Lines0()
        {
            yield return "preset=" + Preset;
            yield return "gw=" + GwSec; yield return "net=" + Policy.Keep("net", NetSec.ToString(CultureInfo.InvariantCulture)); yield return "wifi=" + WifiSec; yield return "apps=" + AppsSec;
            yield return "streams2=" + (Streams ? 1 : 0); yield return "hidden=" + HiddenSecs; yield return "drivecheck=" + (DriveWeekly ? 1 : 0); yield return "notleft=" + NotLeftover; yield return "softhour=" + SoftHour; yield return "softmin=" + SoftMin; yield return "findgone=" + FindGone; yield return "secstrict=" + (SecStrict ? 1 : 0); yield return "shwrite=" + ShWrite; yield return "shnum=" + (ShNumbers ? 1 : 0); yield return "tradelive=" + (TradeLive ? 1 : 0); yield return "tradecrypto=" + (TradeCrypto ? 1 : 0); yield return "tradealert=" + (TradeAlert ? 1 : 0); yield return "tradefx2=" + (TradeFx ? 1 : 0); yield return "tradevenue=" + TradeVenue; yield return "sports=" + (Sports ? 1 : 0); yield return "sportteams=" + (SportTeams ?? "").Replace("\n", " "); yield return "tradeeve=" + (TradeEvening ? 1 : 0); yield return "fxlist=" + FxList; yield return "market=" + Market; yield return "marketccy=" + MarketCcy; yield return "marketex=" + MarketEx; yield return "leagues=" + SportLeagues; yield return "kickremind=" + (KickoffRemind ? 1 : 0); yield return "phonestandby=" + (PhoneStandby ? 1 : 0); yield return "casualfri=" + (CasualFriday ? 1 : 0); yield return "casualmoves=" + (CasualMoves ? 1 : 0); yield return "view=" + View; yield return "corner=" + Corner; yield return "weather=" + (WeatherOn ? 1 : 0); yield return "wplace=" + WeatherPlace; yield return "wgeo=" + WeatherGeo; yield return "wapi=" + WeatherApi; yield return "wacc=" + WeatherAcc; yield return "wtempf=" + (WeatherF ? 1 : 0); yield return "wweather=" + (WWeather ? 1 : 0); yield return "zoom=" + Zoom.ToString(CultureInfo.InvariantCulture); yield return "views=" + Views.Line(); yield return "tradehost=" + TradeHost; yield return "trademode=" + TradeMode; yield return "call=" + (Call ? 1 : 0); yield return "ipnames=" + (IpNames ? 1 : 0); yield return "mood=" + Mood.Name; yield return "crlrev=" + (CertCfg.Revocation ? 1 : 0); yield return "portal=" + (Portal ? 1 : 0); yield return "seentip=" + (SeenTip ? 1 : 0); yield return "hideprob=" + (HideProblem ?? "").Replace("\n", " "); yield return "hidenever=" + (HideNever ?? "").Replace("\n", " "); yield return "details=" + (Details ? 1 : 0); yield return "bigwidget=" + (BigWidget ? 1 : 0); yield return "history2=" + (History ? 1 : 0); yield return "histdays=" + Policy.Keep("histdays", HistoryDays.ToString(CultureInfo.InvariantCulture)); yield return "hist30=1"; yield return "majoroff=" + MajorOff; yield return "keeprec=" + KeepRecords; yield return "keepprog=" + KeepPrograms; yield return "histcap=" + HistCapMb; yield return "sitehist=" + (SiteHist ? 1 : 0); yield return "ailook=" + (AiLook ? 1 : 0); yield return "aibar=" + (AiBar ? 1 : 0); yield return "aitokens=" + (AiTokens ? 1 : 0); yield return "aiprobe=" + (AiProbe ? 1 : 0); yield return "agentwatch=" + (AgentWatch ? 1 : 0); yield return "kwh=" + KwhPrice.ToString("0.####", CultureInfo.InvariantCulture); yield return "aiplans=" + (AiPlans ?? "").Replace("\r", "").Replace("\n", "");
            yield return "alerts=" + (Alerts ? 1 : 0); yield return "quiet=" + (Quiet ? 1 : 0); yield return "watch=" + (Watch ? 1 : 0); yield return "capgb=" + CapGB; yield return "onlinemin=" + OnlineMin; yield return "pinwatch=" + (PinWatch ? 1 : 0); yield return "worldcc=" + (WorldCc ? 1 : 0); yield return "outmap=" + (OutMap ? 1 : 0); yield return "newver=" + (NewVer ? 1 : 0); yield return "seclists=" + SecLists;
            yield return "wscreen=" + WidgetScreen; yield return "wpos=" + WPos; yield return "whidenear=" + (WHideNear ? 1 : 0); yield return "whint=" + (WHint ? 1 : 0); yield return "wsyms=" + WSyms; yield return "wmine=" + WMine; yield return "wsports=" + WSportKinds; yield return "wpin=" + WPinGame; yield return "wplan=" + WPlan; yield return "wposgame=" + WPosGame; yield return "sportsevery=" + SportsEvery; yield return "wrain=" + (WRainSoon ? 1 : 0); yield return "wsince=" + (WSince ? 1 : 0); yield return "wheld=" + WHeld; yield return "wback=" + WBack;
            yield return "gmon=" + Policy.Keep("gmon", GameIds); yield return "gbg=" + GameBgSec; yield return "gsrv=" + GameBgServers; yield return "gdays=" + GameDays;
            yield return "gfast=" + (GameFast ? 1 : 0); yield return "buddy=" + (Buddy ? 1 : 0); yield return "outagebest=" + OutageBest; yield return "hat=" + BuddyHat; yield return "gauto=" + (GameAuto ? 1 : 0); yield return "gwidget=" + (GameWidget ? 1 : 0); yield return "wstyle=" + WidgetStyle; yield return "mode=" + Policy.Keep("mode", Mode); yield return "lang=" + Lang; yield return "tbview2=" + TbView; yield return "tbpins=" + TbPins; yield return "lview=" + LearnView; yield return "ovat=" + OverlayAt; yield return "askat=" + AskAt; yield return "speedsrv=" + SpeedServer; yield return "points=" + (Points ? 1 : 0);
            yield return "fmpevery=" + FmpEvery;   /* 21 Nov: how often your FMP key is asked (60, 15, 5 or 1 minutes; 5 and 1 need a paid plan) */
            yield return "nav=" + Nav; yield return "navsports=1"; yield return "navgroups=1"; yield return "navshell=1"; yield return "navlab=1"; yield return "navsec=1"; yield return "navapps=1"; yield return "navlast=1"; yield return "navsimple=1"; yield return "navopen=" + NavOpen.ToString(CultureInfo.InvariantCulture); yield return "homemore=" + (HomeMore ? 1 : 0); yield return "aiview=1"; yield return "secwatch=" + (SecWatch ? 1 : 0); yield return "threatmap=" + (ThreatMap ? 1 : 0); yield return "pauseuntil=" + (Paused ? PausedUntil.Ticks.ToString(CultureInfo.InvariantCulture) : "0"); yield return "appcaps=" + AppCaps; yield return "gpuhist=" + (GpuHistory ? 1 : 0); yield return "flowkeep=" + FlowKeepDays.ToString(CultureInfo.InvariantCulture); yield return "flowcap=" + FlowCapMb.ToString(CultureInfo.InvariantCulture); yield return "welcome=" + Math.Max(0, WelcomeStep).ToString(CultureInfo.InvariantCulture); yield return "layout=" + Layout; yield return "font=" + TextFont; yield return "mcp=" + McpLevel.ToString(CultureInfo.InvariantCulture); yield return "mcpask=" + McpAsk; yield return "mcphome=" + (McpHome ? "1" : "0"); yield return "sideopen=" + (SideOpen ? 1 : 0); yield return "mytabs=" + MyTabs; yield return "sbtried=" + (SidebarTried ? 1 : 0); yield return "searches=" + Searches; yield return "mood2=" + AdeeboMeter.Lines.Mood; yield return "persona=" + AdeeboMeter.Lines.Persona; yield return "addr=" + AdeeboMeter.Lines.Addr; yield return "addrname=" + AdeeboMeter.Lines.Name; yield return "chatty=" + AdeeboMeter.Lines.Chat; yield return "faith=" + AdeeboMeter.Lines.Faith; yield return "faithlast=" + AdeeboMeter.Lines.LastFaith; yield return "bface=" + BuddyFace; yield return "wunits=" + WUnits; yield return "wdir=" + WDir; yield return "wgraph=" + (WGraph ? 1 : 0); yield return "wtotal=" + (WTotal ? 1 : 0); yield return "setupdone=" + (SetupDone ? 1 : 0);
            yield return "ask=" + (AskOn ? 1 : 0);
            yield return "livemin=" + LiveMin; yield return "sniffsec=" + SniffSec; yield return "fade=" + Fade; yield return "dwell2=" + DwellMs; yield return "follow=" + (Follow ?? "");
            string[] pins; lock (Pins) pins = Pins.ToArray();
            foreach (var p in pins) yield return "pin=" + p;
            yield return "setupuses=" + SetupUses;
        }
        public static readonly int[] OnlineChoices = { 5, 15, 30, 60, 120, 180 }, HistDayChoices = { 1, 3, 7, 14, 30, 60, 90, 180 }, CapChoices = { 0, 10, 25, 50, 100, 250, 500 };
        public static readonly HashSet<string> Known = new HashSet<string> { "navlast", "navsimple", "navopen", "homemore", "ask", "gpuhist", "flowkeep", "flowcap", "secwatch", "threatmap", "navsec", "navapps", "aiview", "pauseuntil", "appcaps", "aiprobe", "agentwatch", "aitokens", "kwh", "aiplans", "aibar", "keeprec", "keepprog", "histcap", "sitehist", "ailook", "hist30", "majoroff", "softhour", "softmin", "findgone", "secstrict", "market", "marketccy", "marketex", "leagues", "wpos", "whidenear", "whint", "wsyms", "wmine", "wsports", "wpin", "wplan", "wposgame", "sportsevery", "wrain", "wsince", "wheld", "wback", "navsports", "navgroups", "navshell", "navlab", "welcome", "tbview2", "fmpevery", "streams", "streams2", "faithlast", "hidden", "tradelive", "tradecrypto", "tradealert", "tradefx", "tradefx2", "tradevenue", "sports", "sportteams", "tradeeve", "view", "views", "corner", "weather", "wplace", "wacc", "wtempf", "wweather", "zoom", "tradehost", "trademode", "nav", "layout", "sideopen", "mytabs", "sbtried", "searches", "mood2", "persona", "addr", "addrname", "chatty", "faith", "bface", "wunits", "wdir", "wgraph", "wtotal", "setupdone", "mood", "crlrev", "buddy", "hat", "outagebest", "ovat", "askat", "lview", "preset", "gw", "net", "wifi", "apps", "call", "ipnames", "portal", "seentip", "details", "bigwidget", "wscreen", "history2", "histdays", "alerts", "quiet", "devalerts", "watch", "capgb", "onlinemin", "pinwatch", "livemin", "sniffsec", "fade", "dwell", "dwell2", "follow", "pin", "gmon", "gbg", "gsrv", "gdays", "gfast", "gauto", "gwidget", "wstyle", "mode", "lang", "tbview", "tbpins", "speedsrv", "points", "autostart", "widget", "serious", "theme", "fxlist", "kickremind", "phonestandby", "linealert", "casualfri", "casualmoves", "hideprob", "hidenever", "setupstep", "wgeo", "wapi", "setupuses", "worldcc", "newver", "seclists", "outmap", "font", "mcp", "mcpask", "mcphome", "drivecheck", "notleft", "shwrite", "shnum" };   /* 1.1.6: Markets and Sports */
        // the bar: known section ids only, no repeats, Home always first, at most NavMax saved (what doesn't fit on screen goes to More by itself)
        public const int NavMax = 16;   /* 21 Dec: My Security joined - nothing else drops to More */   /* hunters17 CORE-L4: one number - the comment said 7, the Sports migration 8, NavClean 12 */
        public static readonly string[] NavIds = { "home", "check", "pc", "myapps", "sec", "toolbox", "shell", "lab", "time", "learn", "calc", "gamer", "stream", "trade", "ai" };   /* 28 Nov: grouped (Check, My PC); the pages that were their own entries live in those groups   // 22 Nov: Outlook is on Home, Reports in the Toolbox ("Make a report") - not pages of their own */
        public static bool NavSports, NavGroups, NavShell, NavLab;   /* NavLab: the Lab joined a saved bar once (29 Nov) */   /* NavShell: the Terminal joined a saved bar once (28 Nov)   // NavGroups: Check and My PC joined a saved bar once (28 Nov)   // Sports became its own page (22 Nov): added once after Streaming in a saved bar */
        public static bool NavSimple; public static volatile int NavOpen; public static volatile bool HomeMore;   /* 25 Dec (2.0, the short side bar): NavSimple - a kept view with the old bar got the short one, once; NavOpen - More in the side bar: 0 = open only for Engineer and Everything, 1 open, 2 closed; HomeMore - Home's More details is open */
        public static bool NavLast;   /* 25 Dec (Adeeb: "we need to put app features first, sports and stream could be one"): a saved bar was put in this order once */
        public static readonly string[] NavExtras = { "gamer", "stream", "trade", "ai" };
        // the app's own sections first, Calculators with them, then the extras
        public static string NavOrder(string v)
        {
            var l = NavClean(v).Split(',').ToList(); var x = NavExtras.Where(l.Contains).ToList(); l.RemoveAll(x.Contains);
            if (!l.Contains("calc") && l.Count + x.Count < NavMax) { int at = l.IndexOf("learn"); l.Insert(at < 0 ? l.Count : at + 1, "calc"); } return string.Join(",", l.Concat(x));
        }
        // a page switched on joins the bar (Sports lives in Streaming)
        public static void NavShow(string sec) { if (sec == "sports") sec = "stream"; if (!NavClean(Nav).Split(',').Contains(sec)) Nav = NavClean(Nav + "," + sec); }
        public static string NavClean(string v)
        {
            var l = new List<string> { "home" };
            var given = (v ?? "").Split(',').Select(p => p.Trim()).ToList();
            foreach (var t0 in given)
            {
                // 28 Nov: the old entries map to the group they now live in
                string t = t0 == "dest" ? "check" :   /* 28 Nov: "shell" is its own entry again (Adeeb) */ t0 == "security" ? "sec" : t0 == "story" ? "time" : t0 == "sports" ? "stream" : t0;   /* 25 Dec: Sports and Streaming are one section */   /* 29 Nov: "lab" is its own entry (Adeeb) */
                if ((NavIds.Contains(t) || (t.StartsWith("mine", StringComparison.Ordinal) && t.Length == 5 && t[4] >= '1' && t[4] <= '3')) && !l.Contains(t) && l.Count < NavMax) l.Add(t);
            }
            return string.Join(",", l);
        }
        // a host name or an IP only: letters, digits, dots and dashes (a pasted URL loses its scheme and path)
        static readonly char[] HostCut = { '/', '?', '#' };
        // a broker's address as people paste it: the scheme, any user:password@ (AM-CG-109 - never the host), the path go;
        // a port the user typed stays (AM-CG-110), and an IPv6 address keeps its brackets: "host", "host:8443", "[v6]:8443"
        public static string CleanHost(string v)
        {
            v = (v ?? "").Trim().ToLowerInvariant(); int i = v.IndexOf("://", StringComparison.Ordinal); if (i >= 0) v = v.Substring(i + 3);
            i = v.IndexOfAny(HostCut); if (i >= 0) v = v.Substring(0, i);
            i = v.LastIndexOf('@'); if (i >= 0) v = v.Substring(i + 1);
            string h; int p; if (v.Length == 0 || v.Length > 110 || !Lab.Split(v, 443, out h, out p)) return "";
            System.Net.IPAddress ip; bool isIp = System.Net.IPAddress.TryParse(h, out ip);
            if (!isIp && !(h.Length <= 100 && h.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-'))) return "";
            return (h.Contains(":") ? "[" + h + "]" : h) + (p == 443 ? "" : ":" + p.ToString(CultureInfo.InvariantCulture));
        }
        static int Pick(string v, int def, params int[] allowed) { int x; return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out x) && allowed.Contains(x) ? x : def; }
        public static void Read(string k, string v)
        {
            switch (k)
            {
                case "preset": PresetSaved = true; Preset = v == "penny" || v == "gamer" || v == "custom" ? v : "balanced";   /* "engineer" (merged): Balanced */ break;
                case "gw": GwSec = Pick(v, 2, 2, 5, 10, 30, 0); break;
                case "net": NetSec = Pick(v, 15, 15, 30, 60, 300, 0); break;
                case "wifi": WifiSec = Pick(v, 30, 10, 30, 120, 0); break;
                case "apps": AppsSec = Pick(v, 5, 5, 10, 30, 0); break;
                case "call": Call = v == "1"; break;
                case "ipnames": IpNames = v == "1"; break;
                case "streams2": Streams = v == "1"; break;   /* (the old "streams" key was on by default and is ignored) */
                case "softhour": { int sh; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out sh) && sh >= -2 && sh <= 23) SoftHour = sh; break; }
                case "softmin": { int sm; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out sm) && (sm == 2 || sm == 5 || sm == 10)) SoftMin = sm; break; }
                case "secstrict": SecStrict = v == "1"; break;
                case "findgone": FindGone = v.Length > 4000 ? "" : v; break;
                case "drivecheck": DriveWeekly = v != "0"; break;
                case "shwrite": ShWrite = string.Join("|", (v ?? "").Split('|').Where(z => z.Length > 3 && z.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0 && System.IO.Path.IsPathRooted(z)).Distinct(StringComparer.OrdinalIgnoreCase).Take(20)); break;
                case "shnum": ShNumbers = v != "0"; break;
                case "notleft": NotLeftover = string.Join("|", (v ?? "").Split('|').Where(z => z.Length > 3).Distinct(StringComparer.OrdinalIgnoreCase).Take(200)); break;
                case "hidden": HiddenSecs = string.Join(",", (v ?? "").Split(',').Where(z => Hideable.Contains(z)).Distinct()); break;
                case "tradelive": TradeLive = v == "1"; break;
                case "tradecrypto": TradeCrypto = v == "1"; break;
                case "tradealert": TradeAlert = v != "0"; break;
                case "tradefx2": TradeFx = v == "1"; break;   /* 1.1.5 r4: off until turned on (the old "tradefx" key was on by default and is ignored) */
                case "tradevenue": TradeVenue = v == "us" || v == "ca" ? v : "both"; break;
                case "sports": Sports = v == "1"; break;
                case "sportteams": SportTeams = v.Length > 300 ? v.Substring(0, 300) : v; break;
                case "tradeeve": TradeEvening = v == "1"; break;
                case "fxlist": FxList = v.Length > 200 ? v.Substring(0, 200) : v; break;
                case "market": Market = v.Length > 10 ? "" : v; break;   /* 1.1.7 (D7): your market - an id, "custom", or empty (from the Windows region) */
                case "marketccy": MarketCcy = v.Length == 3 ? v.ToUpperInvariant() : ""; break;
                case "marketex": MarketEx = v.Length > 30 ? "" : v; break;
                case "leagues": SportLeagues = v.Length > 300 ? v.Substring(0, 300) : v; break;   /* R2-150: capped like its neighbours */
                case "kickremind": KickoffRemind = v == "1"; break;
                case "phonestandby": PhoneStandby = v.Trim() != "0"; break;
                case "linealert": break;   /* hunt-5: a 1.1.5 setting nothing reads any more - an old file still loads */
                case "casualfri": CasualFriday = v == "1"; break;
                case "casualmoves": CasualMoves = v == "1"; break;
                case "view": View = v.Length <= 24 && (Views.IsBuiltIn(v) || v.StartsWith("my-", StringComparison.Ordinal)) ? v : ""; break;
                case "views": Views.Load(v); break;
                case "corner": Corner = v == "quiet" || v == "view" ? v : "moments"; break;
                case "weather": WeatherOn = v == "1"; break;
                case "wplace": WeatherPlace = Weather.CleanPlace(v); break;
                case "wgeo": WeatherGeo = Weather.CleanServer(v); break;
                case "wapi": WeatherApi = Weather.CleanServer(v); break;
                case "wacc": WeatherAcc = v == "better" ? "better" : "normal"; break;
                case "wtempf": WeatherF = v == "1"; break;
                case "wweather": WWeather = v == "1"; break;
                case "zoom": { int z; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out z)) Zoom = Math.Max(80, Math.Min(175, z)); } break;
                case "tradehost": TradeHost = CleanHost(v); break;
                case "trademode": TradeMode = v == "casual" ? "casual" : "active"; break;
                case "mood": if (Array.IndexOf(Mood.Ids, v) >= 0) { Mood.Name = v; if (!mood2Seen) AdeeboMeter.Lines.Mood = v == "sarcastic" ? "roast" : v == "anxious" ? "emo" : v == "brutal" ? "bossy" : "chill"; } break;   /* a 1.1.4 voice carries over to the closest 1.1.5 mood */
                case "crlrev": CertCfg.Revocation = v == "1"; break;
                case "details": Details = v == "1"; break;
                case "bigwidget": BigWidget = v == "1"; break;
                case "wpos": WPos = WidgetPos.Clean(v); break;
                case "whidenear": WHideNear = v == "1"; break;
                case "whint": WHint = v != "0"; break;
                case "wsyms": WSyms = AdeeboMeter.Corner.CleanSyms(v); break;
                case "wmine": WMine = AdeeboMeter.Corner.CleanMine(v); break;
                case "wsports": WSportKinds = string.Join(",", v.Split(',').Where(z => Array.IndexOf(AdeeboMeter.Sports.Kinds, z) >= 0).Distinct()); break;
                case "wpin": WPinGame = v.Length < 200 ? v : ""; break;
                case "wplan": WPlan = AdeeboMeter.Corner.CleanPlan(v); break;
                case "wposgame": WPosGame = WidgetPos.Clean(v, true); break;
                case "sportsevery": SportsEvery = v == "1" || v == "2" ? v : "5"; break;
                case "wrain": WRainSoon = v == "1"; break;
                case "wsince": WSince = v != "0"; break;
                case "wheld": WHeld = AdeeboMeter.Corner.Known(v) ? v : ""; break;
                case "wback": WBack = string.Join(AdeeboMeter.Corner.BackSep, AdeeboMeter.Corner.SplitBacks(v)); break;
                case "wscreen": WidgetScreen = v.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase) && v.Length < 40 ? v : ""; break;
                case "portal": Portal = v.Trim() != "0"; break;
                case "seentip": SeenTip = v == "1"; break;
                case "hideprob": HideProblem = v.Length > 2000 ? v.Substring(0, 2000) : v; break;   /* hunters17 CORE-L3: capped like its neighbours */
                case "hidenever": HideNever = v.Length > 2000 ? v.Substring(0, 2000) : v; break;
                case "setupuses": SetupUses = string.Join(",", v.Split(',').Where(z => z != "" && z.Length < 20)); break;
                case "history2": History = v == "1"; break;     /* (the old "history" key from the first preview is ignored: history is on by default) */
                case "histdays": HistoryDays = Pick(v, 30, HistDayChoices); break;
                case "hist30": Hist30 = v == "1"; break;   /* 20 Dec: written once the 30-day default was applied */
                case "keeprec": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && Keep.RecordMonths.Contains(n)) KeepRecords = n; break; }
                case "keepprog": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && Keep.ProgramMonths.Contains(n)) KeepPrograms = n; break; }
                case "histcap": { int n; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && Keep.CapMbs.Contains(n)) HistCapMb = n; break; }
                case "sitehist": SiteHist = v == "1"; break;
                case "secwatch": SecWatch = v != "0"; break;
                case "threatmap": ThreatMap = v == "1"; break;
                case "ask": AskOn = v == "1"; break;
                case "navsec": NavSec = v == "1"; break;
                case "navapps": NavApps = v == "1"; break;
                case "gpuhist": GpuHistory = v != "0"; break;
                case "flowkeep": { int fk; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out fk)) FlowKeepDays = Math.Max(7, Math.Min(365, fk)); break; }
                case "flowcap": { int fc; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out fc)) FlowCapMb = Math.Max(20, Math.Min(5000, fc)); break; }
                case "pauseuntil": { long pu; PausedUntil = long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out pu) && pu > 0 && pu < DateTime.MaxValue.Ticks ? new DateTime(pu, DateTimeKind.Local) : DateTime.MinValue; break; }
                case "appcaps": AppCaps = v.Length > 400 ? v.Substring(0, 400) : v; break;
                case "ailook": AiLook = v == "1"; break;
                case "aibar": AiBar = v == "1"; break; case "aiview": AiView = v == "1"; break;   /* AI & Agents became its own view, once (22 Dec) */
                case "aitokens": AiTokens = v == "1"; break;
                case "aiprobe": AiProbe = v == "1"; break;
                case "agentwatch": AgentWatch = v != "0"; break;
                case "kwh": { double d; if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d >= 0 && d < 100) KwhPrice = d; break; }
                case "aiplans": AiPlans = AiCost.Load(v); break;   /* 21 Dec: the plan editor's "name|price|agents" kept; old "name|price" and free text still read */
                case "majoroff": MajorOff = string.Join(",", (v ?? "").Split(',').Where(x => Ledger.MajorKinds.Contains(x)).Distinct()); break;
                case "alerts": Alerts = v != "0"; break;
                case "quiet": Quiet = v != "0"; break;
                case "devalerts": break;   /* hunt-5: its pop-ups were removed - read and ignored */
                case "watch": Watch = v != "0"; break;
                case "capgb": CapGB = Pick(v, 0, CapChoices); break;
                case "onlinemin": OnlineMin = Pick(v, 30, OnlineChoices); break;
                case "pinwatch": PinWatch = v == "1"; break;
                case "worldcc": WorldCc = v == "1"; break;
                case "outmap": OutMap = v == "1"; break;   /* 1.1.8 Outages: the world outage list, only when you press Refresh */
                case "newver": NewVer = v == "1"; break;
                case "seclists": SecLists = v == "weekly" || v == "daily" ? v : ""; break;
                case "gmon": GameIds = string.Join(",", v.Split(',').Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0 && x.Length <= 40 && x.All(ch => char.IsLetterOrDigit(ch) || ch == '-')).Distinct().Take(20)); break;
                case "gbg": GameBgSec = Pick(v, 30, 10, 30, 60, 0); break;
                case "gsrv": GameBgServers = Pick(v, 3, 1, 3, 5); break;
                case "gdays": GameDays = Pick(v, 14, 7, 14, 30); break;
                case "gfast": GameFast = v != "0"; break;
                case "buddy": Buddy = v != "0"; break;
                case "hat": BuddyHat = Draw.Hats.Contains(v) ? v : ""; break;
                case "outagebest": int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out OutageBest); OutageBest = Math.Max(0, Math.Min(99999, OutageBest)); break;
                case "gauto": GameAuto = v != "0"; break;
                case "gwidget": GameWidget = v != "0"; break;
                case "points": Points = v == "1"; break;
                case "speedsrv": SpeedServer = System.Text.RegularExpressions.Regex.IsMatch(v ?? "", "^[a-z0-9-]{1,40}$") ? v : "auto"; break;
                case "tbview": break;   /* before 22 Nov 2026: everyone starts again on All tools ("tbview2") */
                case "tbview2": TbView = v == "list" ? "list" : v == "topic" ? "topic" : "q"; break;
                case "tbpins": TbPins = string.Join(",", (v ?? "").Split(',').Select(s => s.Trim()).Where(s => System.Text.RegularExpressions.Regex.IsMatch(s, "^[a-z0-9]{1,24}$")).Distinct().Take(12)); break;
                case "nav": Nav = NavClean(v); break;
                case "navsports": NavSports = v == "1"; break;
                case "navgroups": NavGroups = v == "1"; break;
                case "navshell": NavShell = v == "1"; break;
                case "navlab": NavLab = v == "1"; break;
                case "navlast": NavLast = v == "1"; break; case "navsimple": NavSimple = v == "1"; break; case "navopen": NavOpen = v == "1" ? 1 : v == "2" ? 2 : 0; break; case "homemore": HomeMore = v == "1"; break;
                case "welcome": { int ws; if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out ws)) WelcomeStep = Math.Max(0, Math.Min(4, ws)); } break;
                case "layout": Layout = v == "sidebar" ? "sidebar" : "classic"; break;
                case "font": TextFont = v == "windows" || v == "reading" ? v : "brand"; break;
                case "mcp": { int ml; McpLevel = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out ml) ? Math.Max(0, Math.Min(3, ml)) : 0; } break;
                case "mcphome": McpHome = v == "1"; break;
                case "mcpask": McpAsk = v == "popup" || v == "none" ? v : "window"; break;   /* 5 Dec: AI assistants (MCP), read-only - off unless turned on */   /* 5 Dec: Settings > Text - Barlow or Windows' Segoe UI */
                case "sideopen": SideOpen = v != "0"; break;
                case "mytabs": MyTabs = v.Length > 2000 ? "" : Program.Plain(v); break;   /* SEC-14: no bidi/format characters in tab names */
                case "sbtried": SidebarTried = v == "1"; break;
                case "searches": Searches = v.Length > 400 ? "" : v; break;
                // the companion (1.1.5): mood, who talks, how to address you, how chatty - each checked against its list
                case "mood2": if (Array.IndexOf(AdeeboMeter.Lines.Moods, v) >= 0) { AdeeboMeter.Lines.Mood = v; mood2Seen = true; } break;
                case "persona": if (AdeeboMeter.Lines.PersonaKnown(v)) AdeeboMeter.Lines.Persona = v; break;
                case "addr": if (Array.IndexOf(AdeeboMeter.Lines.Addrs, v) >= 0) AdeeboMeter.Lines.Addr = v; break;
                case "addrname": AdeeboMeter.Lines.Name = new string(Program.Plain(v).Take(24).ToArray()).Trim(); break;   /* SEC-14: every bidi control, isolates too */
                case "chatty": if (Array.IndexOf(AdeeboMeter.Lines.Chatty, v) >= 0) AdeeboMeter.Lines.Chat = v; break;
                case "fmpevery": FmpEvery = v == "60" || v == "5" || v == "1" ? v : "15"; break;
                case "wunits": WUnits = v == "bytes" ? "bytes" : "bits"; break;
                case "wdir": WDir = v == "down" || v == "up" ? v : "both"; break;
                case "wgraph": WGraph = v != "0"; break;
                case "wtotal": WTotal = v != "0"; break;
                case "setupdone": SetupDone = v != "0"; break;
                case "bface": BuddyFace = v == "emoji" ? "emoji" : "drawn"; break;
                case "faith": if (Array.IndexOf(AdeeboMeter.Lines.Faiths, v) >= 0) AdeeboMeter.Lines.Faith = v; break;
                case "faithlast": if (Array.IndexOf(AdeeboMeter.Lines.Faiths, v) >= 0 && v != "off") AdeeboMeter.Lines.LastFaith = v; break;
                case "lview": LearnView = v == "all" ? "all" : "goal"; break;
                case "askat": AskAt = System.Text.RegularExpressions.Regex.IsMatch(v, "^-?[0-9]{1,6},-?[0-9]{1,6},[0-9]{1,6},[0-9]{1,6}$") ? v : ""; break;
                case "ovat": OverlayAt = System.Text.RegularExpressions.Regex.IsMatch(v, "^-?[0-9]{1,6},-?[0-9]{1,6}$") ? v : ""; break;
                case "lang": Lang = L.Languages.Any(l => l[0] == v) ? v : "en"; break;
                case "mode": Mode = v == "simple" || v == "pro" ? v : ""; break;
                case "wstyle": WidgetStyle = AdeeboMeter.Corner.Known(v) ? v : "auto"; break;
                case "livemin": LiveMin = Pick(v, 15, 5, 15, 30); break;
                case "sniffsec": SniffSec = Pick(v, 30, 30, 60); break;
                case "fade": Fade = Pick(v, 77, 51, 77, 128, 191, 255); break;
                case "follow": Follow = (v ?? "").Length > 600 ? v.Substring(0, 600) : v ?? ""; break;   /* 24 Nov: the companies you follow on the Markets page */
                case "dwell2": DwellMs = Pick(v, 800, 450, 800, 1200); break;   /* 24 Nov: a new key - everyone starts at 0.8 s (the old "dwell" was 0.45 s and only for the folded chip) */
                case "pin":
                    string h; int pt; bool t; string e;
                    if (Pins.Count < 5 && DestCheck.Parse(v, out h, out pt, out t, out e) && !Pins.Contains(v, StringComparer.OrdinalIgnoreCase)) lock (Pins) Pins.Add(v.Trim());
                    break;
            }
        }
    }

    static class Single
    {
        public const string OpenName = "Local\\AdeeboMeter.open", AckName = "Local\\AdeeboMeter.ack", QuitName = "Local\\AdeeboMeter.quit";
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        // the single-start lock: ours when nobody holds it, or when its holder ended without letting go (killed, crashed) -
        // Windows then hands it on as "abandoned", which is a take-over, not an error
        public static bool Take(Mutex m, int ms)
        {
            try { return m.WaitOne(ms); }
            catch (AbandonedMutexException) { Program.Log("start: the last AdeeboMeter ended without letting go of the single-start lock (killed or crashed)"); return true; }
        }
        public static bool AskRunningToOpen()
        {
            // we were just started by the user, so we may bring a window forward - pass that right on to the running copy,
            // or its window opens behind everything and only the taskbar flashes
            try { AllowSetForegroundWindow(-1 /*ASFW_ANY*/); } catch (EntryPointNotFoundException) { }
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    using (var o = EventWaitHandle.OpenExisting(OpenName))
                    using (var a = EventWaitHandle.OpenExisting(AckName))
                    {
                        a.Reset(); o.Set();
                        return a.WaitOne(2000);
                    }
                }
                catch (WaitHandleCannotBeOpenedException) { Thread.Sleep(700); }
                catch { return false; }
            }
            return false;
        }
        // is a running copy older than this one? (its exe's file version, read from disk - nothing is asked of it)
        public static bool RunningStartedWithin(int seconds)
        {
            bool young = false;
            foreach (var p in Others())
                using (p)
                    try { if ((DateTime.Now - p.StartTime).TotalSeconds < seconds) young = true; }
                    catch (System.ComponentModel.Win32Exception) { } catch (InvalidOperationException) { } catch (NotSupportedException) { }
            return young;
        }
        public static bool RunningIsOlder()
        {
            Version mine; if (!Version.TryParse(Program.FileVersion, out mine)) return false;
            foreach (var p in Others())
                using (p)
                    try
                    {
                        Version v; var fv = FileVersionInfo.GetVersionInfo(p.MainModule.FileName).FileVersion;
                        if (Version.TryParse(fv, out v) && v < mine && !p.ProcessName.EndsWith("-remove", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    catch (System.ComponentModel.Win32Exception) { } catch (InvalidOperationException) { } catch (ArgumentException) { }
            return false;
        }
        // other AdeeboMeter copies in THIS Windows session - renamed ones too ("AdeeboMeter (1).exe"); never another user's
        // hunt 19 T1-1: the AI assistant's helper (--mcp) is the same exe but never "the running copy" - it says so with a named event
        static string HelperName(int pid) { return "Local\\AdeeboMeter-helper-" + pid.ToString(System.Globalization.CultureInfo.InvariantCulture); }
        public static IDisposable MarkHelper() { try { using (var me = Process.GetCurrentProcess()) return new EventWaitHandle(false, EventResetMode.ManualReset, HelperName(me.Id)); } catch (Exception e) { if (e is OutOfMemoryException) throw; return null; } }
        static bool IsHelper(int pid) { try { EventWaitHandle h; if (EventWaitHandle.TryOpenExisting(HelperName(pid), out h)) { h.Dispose(); return true; } } catch (Exception e) { if (e is OutOfMemoryException) throw; } return false; }
        public static List<Process> Others()
        {
            var me = Process.GetCurrentProcess(); var r = new List<Process>();
            foreach (var p in Process.GetProcesses())
            {
                bool ours = false;
                try { ours = p.Id != me.Id && p.SessionId == me.SessionId && p.ProcessName.StartsWith("AdeeboMeter", StringComparison.OrdinalIgnoreCase) && !p.ProcessName.EndsWith("-remove", StringComparison.OrdinalIgnoreCase); }   /* never the uninstall helper */ catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                if (ours && IsHelper(p.Id)) ours = false;
                if (ours) r.Add(p); else p.Dispose();
            }
            return r;
        }
        public static void KillOthers()
        {
            foreach (var p in Others())
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { } finally { p.Dispose(); }
            }
        }
        // 21 Dec: an uninstall ends the assistants' helpers started from the install folder too - Others() never lists them, and one
        // of them running kept the folder (and the exe) on the disk after "Done". Only helpers whose exe is under root.
        public static void StopHelpers(string root)
        {
            int me; using (var m = Process.GetCurrentProcess()) me = m.Id;
            foreach (var p in Process.GetProcesses())
                using (p)
                    try
                    {
                        if (p.Id == me || !p.ProcessName.StartsWith("AdeeboMeter", StringComparison.OrdinalIgnoreCase) || !IsHelper(p.Id) || !Setup.Under(p.MainModule.FileName, root)) continue;
                        p.Kill(); p.WaitForExit(3000);
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }
    }

    // Child programs (netsh, dumpcap) live in a job that Windows closes with us - even after a crash or a kill.
    static class Job
    {
        static IntPtr h = IntPtr.Zero;
        static readonly object k = new object();
        static volatile bool jobWarned;
        public static void Add(Process p)
        {
            try
            {
                lock (k)
                {
                    if (h == IntPtr.Zero)
                    {
                        h = Native.CreateJobObject(IntPtr.Zero, null);
                        var info = new Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                        info.BasicLimitInformation.LimitFlags = 0x2000 | 0x100; /* KILL_ON_JOB_CLOSE, PROCESS_MEMORY */
                        info.ProcessMemoryLimit = (UIntPtr)(1536UL << 20);   /* isolation hunt 13 Dec: one helper (tshark fed a hostile capture, a runaway script) can take 1.5 GB at most - past it Windows refuses it more, not the PC */
                        int len = Marshal.SizeOf(typeof(Native.JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                        IntPtr buf = Marshal.AllocHGlobal(len);
                        try { Marshal.StructureToPtr(info, buf, false); Native.SetInformationJobObject(h, 9, buf, (uint)len); }
                        finally { Marshal.FreeHGlobal(buf); }
                    }
                }
                if (!Native.AssignProcessToJobObject(h, p.Handle) && !jobWarned) { jobWarned = true; Program.Log("job: couldn't attach a helper to the kill-on-exit job (this app may run inside another job) - helpers may outlive a crash"); }
            }
            catch { }
        }

        // reads a helper's stream to the end, keeping at most `cap` characters (the rest is read and dropped)
        internal static System.Threading.Tasks.Task<string> Drain(StreamReader r, int cap)
        {
            return System.Threading.Tasks.Task.Factory.StartNew(() => { try { return ReadCapped(r, cap); } catch (IOException) { return ""; } catch (ObjectDisposedException) { return ""; } }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
        }
        public static string ReadCapped(TextReader r, int cap)
        {
            var sb = new System.Text.StringBuilder(); var buf = new char[8192]; int n;
            while ((n = r.Read(buf, 0, buf.Length)) > 0) if (sb.Length < cap) sb.Append(buf, 0, Math.Min(n, cap - sb.Length));
            return sb.ToString();
        }

        // Full path, so a netsh.exe planted somewhere on PATH can never be picked up instead.
        public static readonly string Netsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "netsh.exe");
        public static string Sys(string exe) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe); }

        // Runs a fixed program with fixed arguments (never through cmd or PowerShell) and returns its output.
        // review 22 Nov: output is capped (a runaway helper - tshark on a busy capture - can't fill the 64 MB budget), a timed-out
        // helper is killed and reaped, and the caller can tell "timed out" from "printed nothing"
        public const int MaxOutput = 8 * 1024 * 1024;   /* characters kept; the rest is read and dropped so the helper never blocks on a full pipe */
        public static string Run(string exe, string args, int timeoutMs) { bool to; string o = Run(exe, args, timeoutMs, out to); if (to) { Program.Log("helper timed out after " + timeoutMs + " ms: " + System.IO.Path.GetFileName(exe) + " " + (args ?? "").Split(' ')[0]); LastTimedOut = true; } else LastTimedOut = false; return o; }   /* R2-138: said in the log, and readable right after the call */
        [ThreadStatic] public static bool LastTimedOut;
        public static string Run(string exe, string args, int timeoutMs, out bool timedOut)
        {
            timedOut = false;
            var psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false; psi.RedirectStandardOutput = true; psi.RedirectStandardError = true; psi.CreateNoWindow = true;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);   /* never the folder AdeeboMeter runs from (Downloads): a child could load a planted DLL from there */
            if (Path.GetFileName(exe).Equals("tshark.exe", StringComparison.OrdinalIgnoreCase)) { psi.StandardOutputEncoding = System.Text.Encoding.UTF8; psi.StandardErrorEncoding = System.Text.Encoding.UTF8; }   /* tshark writes UTF-8 (→, names); Windows' own tools write the console code page */
            else if (Path.GetFileName(exe).Equals("netsh.exe", StringComparison.OrdinalIgnoreCase))
                try { psi.StandardOutputEncoding = System.Text.Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } catch (ArgumentException) { } catch (NotSupportedException) { }   /* netsh: the OEM page (a Wi-Fi name with é), not ANSI */
            // 20 Dec: tshark never reads live packets at normal integrity. A listening tshark (-i) is split: dumpcap records to a file
            // (capturing needs Npcap, which a low process can't open; dumpcap never looks inside a packet), then tshark reads that
            // file at low integrity below. One place, so every caller (switch port, game servers, routing listener) is covered
            if (Path.GetFileName(exe).Equals("tshark.exe", StringComparison.OrdinalIgnoreCase) && !(args ?? "").TrimStart().StartsWith("-r ", StringComparison.Ordinal) && LiveCapture.SplitLive(args) != null)
                return RunLive(exe, args, timeoutMs, out timedOut);
            var bz = Busy.Begin(Busy.Label(exe, args));
            LowProc lp = null;
            try {
            // isolation hunt 13 Dec: tshark reading a capture file (-r) runs at low integrity (LowProc), so a dissector bug can't reach
            // your files; tshark capturing itself (-i) needs Npcap, which a low process can't open - as before
            lp = Path.GetFileName(exe).Equals("tshark.exe", StringComparison.OrdinalIgnoreCase) && (args ?? "").TrimStart().StartsWith("-r ", StringComparison.Ordinal) ? LowProc.Start(exe, args, psi.WorkingDirectory, false, System.Text.Encoding.UTF8) : null;
            using (var p = lp != null ? lp.P : Process.Start(psi))
            {
                if (lp == null) Add(p);
                var t = Drain(lp != null ? lp.Out : p.StandardOutput, MaxOutput);
                var et = Drain(lp != null ? lp.Err : p.StandardError, 64 * 1024);   /* bug-hunt L-72: drained and observed - kept now, never left unwatched */
                if (!p.WaitForExit(timeoutMs))
                {
                    timedOut = true;
                    try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                    try { p.WaitForExit(3000); } catch (InvalidOperationException) { }   /* reaped, so its pipes close and the readers end */
                    t.Wait(1000); et.Wait(1000); return "";
                }
                p.WaitForExit(10000);   /* 21 Dec (a timeout everywhere): the int overload - the stream readers below have their own 10 s; the no-limit one waited for a child that kept the pipe open */
                bool done = t.Wait(10000); et.Wait(1000);   /* L-72: a long output gets time to finish, not 1 s */
                if (!done) { timedOut = true; Program.Log("helper " + Path.GetFileName(exe) + ": its output didn't finish within 10 s - treated as timed out"); }   /* hunters17 CORE-L8: "" was the same as "printed nothing" */
                return done ? t.Result : "";
            }
            } finally { bz.End(); if (lp != null) { lp.Out.Dispose(); lp.Err.Dispose(); } }   /* the pipe ends close now, not at finalization */
        }
        static string RunLive(string tshark, string args, int timeoutMs, out bool timedOut)
        {
            var sp = LiveCapture.SplitLive(args); string file = Path.Combine(LowProc.LowTemp, "live_" + Guid.NewGuid().ToString("N") + ".pcapng");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                Run(LiveCapture.Dumpcap, sp[0] + " -q -w \"" + file + "\"", timeoutMs, out timedOut);
                if (timedOut || !File.Exists(file)) return "";
                return Run(tshark, "-r \"" + file + "\" " + sp[1], Math.Max(15000, timeoutMs - (int)sw.ElapsedMilliseconds), out timedOut);
            }
            finally { try { if (File.Exists(file)) File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }

    // What AdeeboMeter is waiting on right now. Anything that has taken 5 s or more shows in the footer of the full view with a
    // spinner and its seconds, then disappears when it ends (Adeeb, 1.1.6 test day: "anything that takes more than 5-10 seconds should
    // show a message and disappear" - quiet work looked stuck). English on purpose: it names programs and commands.
    static class Busy
    {
        public sealed class Item { public string What; public DateTime At = DateTime.UtcNow; public void End() { lock (all) all.Remove(this); } }
        static readonly List<Item> all = new List<Item>();
        public static Item Begin(string what) { var i = new Item { What = what ?? "" }; lock (all) all.Add(i); return i; }
        // 22 Dec: a question to Windows, said for people - the query itself ("SELECT ... FROM Win32_...") was on the status bar
        public static Item Asking() { return Begin(L.T("Asking Windows about this PC")); }
        public const int ShowAfterSec = 5;
        // the longest-waiting item past the threshold, and how many others are past it too
        public static Item Oldest(out int others)
        {
            others = 0; Item o = null; var cut = DateTime.UtcNow.AddSeconds(-ShowAfterSec);
            lock (all) foreach (var i in all) if (i.At <= cut) { if (o == null || i.At < o.At) o = i; others++; }
            if (o != null) others--; return o;
        }
        public static string Label(string exe, string args)
        {
            string n = Path.GetFileNameWithoutExtension(exe ?? "").ToLowerInvariant(), a = (args ?? "").Trim(); if (a.Length > 60) a = a.Substring(0, 59) + "…";
            switch (n)
            {
                case "netsh": return "Waiting on Windows' network settings (netsh " + a + ")";
                case "tshark": case "dumpcap": return "Waiting on Wireshark (" + n + ")";
                case "wevtutil": return "Reading the Windows event log";
                case "powershell": case "pwsh": return "Waiting on Windows PowerShell";
                case "ping": case "tracert": case "pathping": return "Waiting on " + n + " " + a;
                default: return "Waiting on Windows (" + n + (a == "" ? "" : " " + a) + ")";
            }
        }
    }

    // The companion voice. First line may be light; the fix is always plain. Serious mode drops the jokes.
    static class Voice
    {
        public static volatile bool Serious;
        public static string P(string fun, string plain) { return L.T(Serious ? plain : fun); }   /* 24 Nov: in your language (the English when a line has no translation yet) */
        public static string Red(string fun, string plain) { return L.T(plain); }
        public static string ByLevel(int level, string fun, string plain) { return level >= 2 ? L.T(plain) : P(fun, plain); }   /* a real problem is never a joke - the plain words, whatever the voice */
        public static string Greet()
        {
            int h = DateTime.Now.Hour;
            return L.T(h < 5 ? "Still up, boss?" : h < 12 ? "Good morning, boss." : h < 17 ? "Good afternoon, boss." : "Good evening, boss.");
        }
    }
}
