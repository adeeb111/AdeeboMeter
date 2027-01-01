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
    // ================================================================== Win32
    static class Native
    {
        // hang hunt 13 Dec: a WMI query that gives up (10 s) - the default waits for ever, and a busy or stuck WMI (an offline
        // network printer, a VPN gone) froze whatever asked; every query goes through here or sets its own limit
        internal static System.Management.ManagementObjectSearcher Searcher(string query) { return Searcher(null, query); }
        internal static System.Management.ManagementObjectSearcher Searcher(string scope, string query)
        {
            var s = scope == null ? new System.Management.ManagementObjectSearcher(query) : new System.Management.ManagementObjectSearcher(scope, query);
            s.Options.Timeout = TimeSpan.FromSeconds(10); s.Options.ReturnImmediately = true;
            if (s.Scope != null) s.Scope.Options.Timeout = TimeSpan.FromSeconds(10);
            return s;
        }
        [DllImport("gdi32.dll")] public static extern IntPtr AddFontMemResourceEx(IntPtr pbFont, uint cbFont, IntPtr pdv, out uint pcFonts);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);   /* the freeze watchdog: is a mouse button held right now */
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();   /* W-ML2: a press and release across Alt+Tab is not a click */
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        // ---- each screen's own scale (Adeeb, 28 Nov: text went soft after a scale change - Windows was stretching the window)
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(PT pt, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr hmon, int type, out uint x, out uint y);
        // Per-monitor v2 (Windows 10 1703+): Windows leaves the drawing to the app on every screen and every scale change, instead of
        // stretching it like a picture; older Windows keep the old way (one scale, read at start)
        public static bool PerMonitor;
        public static void DpiAware()
        {
            try { if (SetProcessDpiAwarenessContext((IntPtr)(-4))) { PerMonitor = true; return; } } catch (EntryPointNotFoundException) { }
            try { SetProcessDPIAware(); } catch { }
        }
        // the scale (1 = 96 dpi) of the screen at a point / of a window - the start-up scale when Windows can't say
        public static float ScaleAt(Point p, float fallback)
        {
            if (!PerMonitor) return fallback;
            try { uint x, y; var m = MonitorFromPoint(new PT { x = p.X, y = p.Y }, 2 /*nearest*/); if (m != IntPtr.Zero && GetDpiForMonitor(m, 0 /*effective*/, out x, out y) == 0 && x > 0) return x / 96f; }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            return fallback;
        }
        public static float ScaleOf(IntPtr hwnd, float fallback)
        {
            if (!PerMonitor || hwnd == IntPtr.Zero) return fallback;
            try { uint d = GetDpiForWindow(hwnd); if (d > 0) return d / 96f; } catch (EntryPointNotFoundException) { }
            return fallback;
        }
        // ---- the corner widget's move mode (hunters13 widget input, 24 Nov)
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public int x, y; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO ci);
        // Windows hides the pointer while a finger or a pen is used (CURSOR_SUPPRESSED): the cursor moved by touch, not by a mouse
        public static bool CursorFromTouch() { try { var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) }; return GetCursorInfo(ref ci) && (ci.flags & 2) != 0; } catch (EntryPointNotFoundException) { return false; } }
        [StructLayout(LayoutKind.Sequential)] struct PTI { public int X, Y; }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(PTI p);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref PTI p);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        // a press or a wheel turn the unlocked widget caught, handed to the window under the pointer once the widget lets clicks
        // through again (posted to that window - never typed or clicked as new input). The button's release reaches it by itself.
        // Returns the window it went to (zero: none), so a late release can follow the press there (widget L-2).
        public static IntPtr PassOn(int msg, int keys, int data) { return PassOnTo(IntPtr.Zero, msg, keys, data); }
        // to: the window that got the press - its release goes there too, wherever the pointer is now; zero: the window under it
        public static IntPtr PassOnTo(IntPtr to, int msg, int keys, int data)
        {
            try
            {
                var c = System.Windows.Forms.Cursor.Position; var p = new PTI { X = c.X, Y = c.Y }; IntPtr h = to != IntPtr.Zero ? to : WindowFromPoint(p); if (h == IntPtr.Zero || !IsWindow(h)) return IntPtr.Zero;
                bool wheel = msg == 0x020A || msg == 0x020E; if (!wheel) ScreenToClient(h, ref p);
                var mk = System.Windows.Forms.Control.ModifierKeys; if ((mk & System.Windows.Forms.Keys.Control) != 0) keys |= 0x8; if ((mk & System.Windows.Forms.Keys.Shift) != 0) keys |= 0x4;   /* Ctrl+wheel still zooms */
                long w = (wheel ? ((long)(short)data << 16) : ((long)(data & 0xFFFF) << 16)) | (uint)keys;
                PostMessage(h, msg, new IntPtr(w), new IntPtr(((p.Y & 0xFFFF) << 16) | (p.X & 0xFFFF)));
                return h;
            }
            catch (EntryPointNotFoundException) { return IntPtr.Zero; }
        }
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SystemParametersInfo(uint action, uint param, out bool value, uint winIni);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetDefaultDllDirectories(uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)] public static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetDllDirectory(string path);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
        // milliseconds since Windows started. Environment.TickCount turns negative after 24.9 days and starts over after 49.7
        public static double UpMs() { try { return GetTickCount64(); } catch (EntryPointNotFoundException) { return (uint)Environment.TickCount; } }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetCurrentPackageFullName(ref int length, char[] name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int GetCurrentPackageFamilyName(ref int length, char[] name);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
        // 26 Dec: after every page had been opened the corner alone stayed at 117 MB, 18 of it ours - the rest was heap space Windows
        // keeps for later. This hands the unused part of every heap back (Windows 8.1 and later; before that it only says no)
        [StructLayout(LayoutKind.Sequential)] struct HeapOpt { public uint Version, Flags; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool HeapSetInformation(IntPtr heap, int cls, ref HeapOpt info, UIntPtr len);
        // what screen readers and other window-reading programs asked of us is let go with the window: Windows held about 0.7 MB a look
        // for good (195 MB open, 166 MB after closing). Whoever still reads asks again
        [DllImport("UIAutomationCore.dll")] static extern int UiaDisconnectAllProviders();
        // (26 Dec: this ends only the newer kind of reader's hold. The older kind, MSAA, keeps a closed window alive when it quits without
        // letting go, until Windows notices - CoDisconnectContext isn't supported here (0x80004021) - so ReaderRest looks once more later)
        internal static void DropReaders() { try { UiaDisconnectAllProviders(); } catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { } }
        internal static void TrimHeaps()
        {
            var o = new HeapOpt { Version = 1 }; HeapSetInformation(IntPtr.Zero, 3, ref o, (UIntPtr)8);
        }
        // the process's main heap only: it is never destroyed while we look, as another library's could be
        [StructLayout(LayoutKind.Sequential)] struct HeapSum { public uint cb; public UIntPtr Allocated, Committed, Reserved, MaxReserve; }
        [DllImport("kernel32.dll")] static extern IntPtr GetProcessHeap();
        [DllImport("kernel32.dll")] static extern bool HeapSummary(IntPtr heap, uint flags, ref HeapSum s);
        internal static bool MainHeap(out long used, out long held)
        {
            used = held = 0; try { var s = new HeapSum(); s.cb = (uint)Marshal.SizeOf(typeof(HeapSum)); if (!HeapSummary(GetProcessHeap(), 0, ref s)) return false; used = (long)s.Allocated.ToUInt64(); held = (long)s.Committed.ToUInt64(); return true; }
            catch (EntryPointNotFoundException) { return false; }
        }
        // this process's private bytes, the number Process.PrivateMemorySize64 gives (perf hunt M6, 29 Nov): on .NET Framework that
        // property reads every process and thread on the PC to find this one, and the footer asked once a second. -1: not known.
        [StructLayout(LayoutKind.Sequential)] struct MemCounters { public uint cb, PageFaultCount; public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage; }
        [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")] static extern bool GetProcessMemoryInfo(IntPtr p, ref MemCounters c, uint cb);
        public static long PrivateBytes()
        {
            try { var c = new MemCounters(); c.cb = (uint)Marshal.SizeOf(typeof(MemCounters)); return GetProcessMemoryInfo(GetCurrentProcess(), ref c, c.cb) ? (long)c.PrivateUsage.ToUInt64() : -1; }
            catch (EntryPointNotFoundException) { return -1; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public sealed class MEMORYSTATUSEX
        {
            public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            public uint dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX b);

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; public SIZE(int x, int y) { CX = x; CY = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();

        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int idx, int v);   /* the widget takes clicks only while unlocked to move */
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, [Out] char[] s, int n);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int cls, out int info, int len, out int ret);
        // 1 default (standard user, or UAC off), 2 full (elevated), 3 limited (an admin running without elevation); 0 unknown
        public static int ElevationType()
        {
            IntPtr t; if (!OpenProcessToken(GetCurrentProcess(), 8, out t)) return 0;
            try { int v, r; return GetTokenInformation(t, 18, out v, 4, out r) ? v : 0; } finally { CloseHandle(t); }
        }
        // security review 5 Dec (F4): the process at the other end of a pipe runs as this Windows user - another user on the PC
        // could make AdeeboMeter's pipe name first and answer in its place. A process we can't look into isn't ours.
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint pid);
        public static int PipeClientPid(Microsoft.Win32.SafeHandles.SafePipeHandle pipe) { uint pid; try { return GetNamedPipeClientProcessId(pipe, out pid) ? (int)pid : 0; } catch (EntryPointNotFoundException) { return 0; } }   /* which helper asks: one per assistant's session */
        // 22 Dec: is someone still at the other end? .NET's IsConnected only notices at the next read or write, so a check went on for
        // a minute for an assistant that was gone, and the next one waited behind it
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool PeekNamedPipe(IntPtr pipe, IntPtr buf, uint size, IntPtr read, IntPtr avail, IntPtr left);
        public static bool PipeAlive(IntPtr h) { try { if (PeekNamedPipe(h, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)) return true; int e = Marshal.GetLastWin32Error(); return !(e == 109 || e == 232 || e == 233); } catch (EntryPointNotFoundException) { return true; } catch (DllNotFoundException) { return true; } }   /* 109 broken, 232 closing, 233 nobody there */
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GetStdHandle(int n);
        public static bool StdinAlive() { try { return PipeAlive(GetStdHandle(-10)); } catch (EntryPointNotFoundException) { return true; } catch (DllNotFoundException) { return true; } }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint pid);
        public static bool PipeServerIsMe(Microsoft.Win32.SafeHandles.SafePipeHandle pipe)
        {
            uint pid; if (!GetNamedPipeServerProcessId(pipe, out pid)) return false;
            IntPtr p = OpenProcess(0x1000, false, (int)pid); if (p == IntPtr.Zero) return false;   /* PROCESS_QUERY_LIMITED_INFORMATION */
            try
            {
                IntPtr t; if (!OpenProcessToken(p, 8, out t)) return false;   /* TOKEN_QUERY */
                try
                {
                    using (var them = new System.Security.Principal.WindowsIdentity(t)) using (var me = System.Security.Principal.WindowsIdentity.GetCurrent())
                        return them.User != null && them.User.Equals(me.User);
                }
                finally { CloseHandle(t); }
            }
            finally { CloseHandle(p); }
        }
        [DllImport("iphlpapi.dll")] public static extern uint SendARP(int dest, int src, byte[] mac, ref int len);
        [StructLayout(LayoutKind.Sequential)] public struct DhcpParamsArray { public uint N; public IntPtr P; }
        [DllImport("dhcpcsvc.dll")] public static extern uint DhcpCApiInitialize(out uint version);
        [DllImport("dhcpcsvc.dll")] public static extern void DhcpCApiCleanup();
        [DllImport("dhcpcsvc.dll", CharSet = CharSet.Unicode)] public static extern uint DhcpRequestParams(uint flags, IntPtr reserved, string adapter, IntPtr classId, DhcpParamsArray send, DhcpParamsArray recv, IntPtr buffer, ref int size, string requestId);
        [DllImport("iphlpapi.dll")] public static extern uint GetExtendedTcpTable(IntPtr t, ref int len, bool sort, int af, int cls, uint res);
        [DllImport("iphlpapi.dll")] public static extern uint GetExtendedUdpTable(IntPtr t, ref int len, bool sort, int af, int cls, uint res);

        [DllImport("dnsapi.dll", EntryPoint = "DnsQuery_W", CharSet = CharSet.Unicode)] public static extern int DnsQuery(string name, short type, int options, IntPtr extra, out IntPtr results, IntPtr reserved);
        [DllImport("dnsapi.dll")] public static extern void DnsRecordListFree(IntPtr list, int freeType);
        // The DNS name of an address: one PTR question and nothing else (Dns.GetHostEntry also looks the answer up again, a
        // second query About doesn't list). "" when there's no name. Blocks for at most what the resolver allows.
        // bug-hunt L-297: Windows' DnsQuery has no timeout of its own - the caller waits 5 s at most (the lookup itself ends when
        // the DNS client gives up, on its own pool thread)
        public static string PtrName(string ip)
        {
#if LINUX
            return Nix.NameOf(ip);
#endif
            var t = System.Threading.Tasks.Task.Factory.StartNew(() => PtrNameNow(ip));
            try { return t.Wait(5000) ? t.Result : ""; } catch (AggregateException ae) { throw ae.InnerException ?? ae; }
        }
        static string PtrNameNow(string ip)
        {
            System.Net.IPAddress a; if (!System.Net.IPAddress.TryParse(ip ?? "", out a)) return "";
            var b = a.GetAddressBytes(); string q;
            if (b.Length == 4) q = b[3] + "." + b[2] + "." + b[1] + "." + b[0] + ".in-addr.arpa";
            else { var sb = new System.Text.StringBuilder(); for (int i = 15; i >= 0; i--) sb.Append((b[i] & 0xf).ToString("x", System.Globalization.CultureInfo.InvariantCulture)).Append('.').Append((b[i] >> 4).ToString("x", System.Globalization.CultureInfo.InvariantCulture)).Append('.'); q = sb + "ip6.arpa"; }
            IntPtr res;
            if (DnsQuery(q, 12, 0, IntPtr.Zero, out res, IntPtr.Zero) != 0 || res == IntPtr.Zero) return "";
            try
            {
                int P = IntPtr.Size, typeOff = 2 * P, dataOff = 2 * P + 16;
                for (IntPtr r = res; r != IntPtr.Zero; r = Marshal.ReadIntPtr(r, 0))
                    if ((Marshal.ReadInt16(r, typeOff) & 0xFFFF) == 12) { var n = Marshal.PtrToStringUni(Marshal.ReadIntPtr(r, dataOff)); return (n ?? "").TrimEnd('.'); }
                return "";
            }
            finally { DnsRecordListFree(res, 1); }
        }
        [DllImport("dnsapi.dll")] public static extern bool DnsGetCacheDataTable(out IntPtr table);
        [DllImport("dnsapi.dll")] public static extern void DnsFree(IntPtr p, int freeType);

        [DllImport("user32.dll")] public static extern int GetGuiResources(IntPtr proc, int flags);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, [Out] IntPtr[] list);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, [Out] char[] buf, int cch, uint flags, IntPtr hkl);
        // Does any installed keyboard layout type a character with AltGr (= Ctrl+Alt) + this key? Then a Ctrl+Alt hotkey on it
        // would swallow a letter (Polish "ą", for one) system-wide.
        public static bool AltGrTypes(Keys key)
        {
            try
            {
                int n = GetKeyboardLayoutList(0, null); if (n <= 0) return false; if (n > 512) n = 512;   /* 19 Dec (T50-3): many layouts are all checked (up to 512), never skipped as "safe" */
                var list = new IntPtr[n]; n = GetKeyboardLayoutList(n, list);
                var st = new byte[256]; st[0x11] = st[0x12] = st[0xA2] = st[0xA5] = 0x80;
                for (int i = 0; i < n; i++)
                {
                    var buf = new char[8];
                    int r = ToUnicodeEx((uint)key, 0, st, buf, buf.Length, 4 /*don't change the keyboard state*/, list[i]);
                    if (r != 0) return true;   /* a character, or a dead key that starts one */
                }
            }
            catch (EntryPointNotFoundException) { }
            return false;
        }
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr h, string app, string idList);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
        // a presentation, a full-screen game or video: the corner widget steps aside (states 2 busy, 3 D3D full screen, 4 presenting)
        public static bool Presenting() { try { int s; return SHQueryUserNotificationState(out s) == 0 && (s == 2 || s == 3 || s == 4); } catch (EntryPointNotFoundException) { return false; } }
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);   /* 5 = OK to notify; else presenting / full screen / quiet */
        // Windows says it's fine to pop a notification now (not presenting, not full screen, not in Focus quiet time)
        public static bool CanNotify() { try { int s; return SHQueryUserNotificationState(out s) != 0 || s == 5; } catch (Exception e) { if (e is OutOfMemoryException) throw; return true; } }   /* L-296 */
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool QueryFullProcessImageName(IntPtr h, int flags, [Out] char[] name, ref int size);
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool CloseHandle(IntPtr h);
        /* 19 Dec (T62-3/T65-1/T69-1): is this process's exe in a place programs are installed to (Program Files, Windows, ProgramData,
           the user's AppData\Local), rather than a same-named file in Downloads? A path Windows won't show counts as yes - can't tell
           is not proof of an impostor. `extra` narrows or adds places (whole paths). */
        public static bool InstalledPlace(int pid, params string[] only)
        {
            string path; try { path = ExePath(pid); } catch (Exception e) { if (e is OutOfMemoryException) throw; return true; }
            if (path == "") return true;
            Func<Environment.SpecialFolder, string> sf = k => { try { return Environment.GetFolderPath(k); } catch (Exception e) { if (e is OutOfMemoryException) throw; return ""; } };
            var roots = only != null && only.Length > 0 ? only : new[] { sf(Environment.SpecialFolder.ProgramFiles), sf(Environment.SpecialFolder.ProgramFilesX86), sf(Environment.SpecialFolder.Windows),
                                sf(Environment.SpecialFolder.CommonApplicationData), sf(Environment.SpecialFolder.LocalApplicationData) };
            return roots.Any(r => !string.IsNullOrEmpty(r) && path.StartsWith(r.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
        }
        // Full path of a process's exe without admin (PROCESS_QUERY_LIMITED_INFORMATION); "" when Windows says no.
        public static string ExePath(int pid)
        {
            if (pid <= 4) return "";
            IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return "";
            try { var buf = new char[1024]; int n = buf.Length; return QueryFullProcessImageName(h, 0, buf, ref n) ? new string(buf, 0, n) : ""; }
            finally { CloseHandle(h); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateJobObject(IntPtr attrs, string name);
        [DllImport("kernel32.dll")] public static extern bool SetInformationJobObject(IntPtr job, int cls, IntPtr info, uint len);
        [DllImport("kernel32.dll")] public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);
        [StructLayout(LayoutKind.Sequential)]
        public struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit;
            public UIntPtr Affinity; public uint PriorityClass, SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)] public struct IO_COUNTERS { public ulong R, W, O, RB, WB, OB; }
        [StructLayout(LayoutKind.Sequential)]
        public struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation; public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }
    }
}
