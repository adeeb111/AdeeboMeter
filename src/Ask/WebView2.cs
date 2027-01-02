// Ask pilot (12 Dec 2026): the smallest WebView2 host AdeeboMeter needs, with no SDK files shipped. It loads
// EmbeddedBrowserWebView.dll from the WebView2 Runtime already on the PC (Windows 10 and 11 have it) and talks to it
// through its COM interfaces, declared below with the ids and order of WebView2.h (_3, _4 ... are members not used here).
// The page is served from one folder through a virtual host name; every other request is refused and counted, so
// "zero network calls" is measured, not assumed.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AdeeboMeter
{
    sealed class WebView2Host : IDisposable
    {
        public const string Host = "adeeboask.example";   /* .example never resolves: nothing can reach a real server by this name */
        public static string Origin { get { return "https://" + Host + "/"; } }

        // ---------- the runtime
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string path);
        // Start loads this file from the runtime's own folder first; by name it is then the loaded one
        [DllImport("EmbeddedBrowserWebView.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int CreateWebViewEnvironmentWithOptionsInternal([MarshalAs(UnmanagedType.U1)] bool checkRunning, int runtimeType, [MarshalAs(UnmanagedType.LPWStr)] string userData, IntPtr options, IEnvDone done);

        // the installed runtime's folder (EdgeUpdate's EBWebView value), machine-wide first, then this user's
        public static string RuntimeDir(out string version)
        {
            version = "";
            const string key = @"SOFTWARE\Microsoft\EdgeUpdate\ClientState\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                try
                {
                    using (var b = RegistryKey.OpenBaseKey(hive, RegistryView.Registry32))
                    using (var k = b.OpenSubKey(key))
                    {
                        var v = k == null ? null : k.GetValue("EBWebView") as string;
                        if (string.IsNullOrEmpty(v)) continue;
                        version = System.IO.Path.GetFileName(v.TrimEnd('\\', '/'));
                        return v;
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
            }
            return null;
        }
        static string ClientDll(string dir)
        {
            string arch = Environment.Is64BitProcess ? "x64" : "x86";
            return System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.Combine(dir, "EBWebView"), arch), "EmbeddedBrowserWebView.dll");
        }

        // ---------- the runtime's interfaces
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [ComImport, Guid("b96d755e-0319-4e92-a296-23436f46a1fc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IEnv
        {
            [PreserveSig] int CreateCoreWebView2Controller(IntPtr hwnd, IViewDone done);
            [PreserveSig] int CreateWebResourceResponse(IntPtr content, int status, [MarshalAs(UnmanagedType.LPWStr)] string reason, [MarshalAs(UnmanagedType.LPWStr)] string headers, [MarshalAs(UnmanagedType.IUnknown)] out object response);
        }
        [ComImport, Guid("4d00c0d1-9434-4eb6-8078-8697a560334f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IViewCtl
        {
            void _3();
            [PreserveSig] int put_IsVisible(int on);
            void _5();
            [PreserveSig] int put_Bounds(RECT r);
            void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19(); void _20();
            void _21(); void _22(); void _23();
            [PreserveSig] int Close();
            [PreserveSig] int get_CoreWebView2(out IView view);
        }
        [ComImport, Guid("e562e4f0-d7fa-43ac-8d71-c05150499f00"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface ISettings
        {
            void _3(); void _4(); void _5();
            [PreserveSig] int put_IsWebMessageEnabled(int on);
            void _7();
            [PreserveSig] int put_AreDefaultScriptDialogsEnabled(int on);
            void _9();
            [PreserveSig] int put_IsStatusBarEnabled(int on);
            void _11();
            [PreserveSig] int put_AreDevToolsEnabled(int on);
            void _13();
            [PreserveSig] int put_AreDefaultContextMenusEnabled(int on);
            void _15();
            [PreserveSig] int put_AreHostObjectsAllowed(int on);
            void _17();
            [PreserveSig] int put_IsZoomControlEnabled(int on);
        }
        [ComImport, Guid("76eceacb-0462-4d94-ac83-423a6793775e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IView
        {
            [PreserveSig] int get_Settings(out ISettings s);
            void _4();
            [PreserveSig] int Navigate([MarshalAs(UnmanagedType.LPWStr)] string uri);
            void _6();
            [PreserveSig] int add_NavigationStarting(IOnNavigate h, out long token);
            [PreserveSig] int remove_NavigationStarting(long token);
            void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16(); void _17(); void _18(); void _19(); void _20(); void _21(); void _22();
            void _23(); void _24();
            [PreserveSig] int add_ProcessFailed(IOnFailed h, out long token);
            [PreserveSig] int remove_ProcessFailed(long token);
            void _27(); void _28(); void _29(); void _30(); void _31(); void _32();
            [PreserveSig] int PostWebMessageAsString([MarshalAs(UnmanagedType.LPWStr)] string s);
            [PreserveSig] int add_WebMessageReceived(IOnMessage h, out long token);
            [PreserveSig] int remove_WebMessageReceived(long token);
            void _36();
            [PreserveSig] int get_BrowserProcessId(out uint pid);
            void _38(); void _39(); void _40(); void _41(); void _42(); void _43();
            [PreserveSig] int add_NewWindowRequested(IOnNewWindow h, out long token);
            [PreserveSig] int remove_NewWindowRequested(long token);
            void _46(); void _47(); void _48(); void _49(); void _50(); void _51(); void _52(); void _53(); void _54();
            [PreserveSig] int add_WebResourceRequested(IOnRequest h, out long token);
            [PreserveSig] int remove_WebResourceRequested(long token);
            [PreserveSig] int AddWebResourceRequestedFilter([MarshalAs(UnmanagedType.LPWStr)] string uri, int context);
        }
        [ComImport, Guid("a0d6df20-3b92-416d-aa0c-437a9c727857"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IView3
        {
            void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16();
            void _17(); void _18(); void _19(); void _20(); void _21(); void _22(); void _23(); void _24(); void _25(); void _26(); void _27(); void _28(); void _29(); void _30();
            void _31(); void _32(); void _33(); void _34(); void _35(); void _36(); void _37(); void _38(); void _39(); void _40(); void _41(); void _42(); void _43(); void _44();
            void _45(); void _46(); void _47(); void _48(); void _49(); void _50(); void _51(); void _52(); void _53(); void _54(); void _55(); void _56(); void _57(); void _58();
            void _59(); void _60(); void _61(); void _62(); void _63(); void _64(); void _65(); void _66(); void _67(); void _68(); void _69(); void _70();
            [PreserveSig] int SetVirtualHostNameToFolderMapping([MarshalAs(UnmanagedType.LPWStr)] string host, [MarshalAs(UnmanagedType.LPWStr)] string folder, int access);
        }
        [ComImport, Guid("6921f954-79b0-437f-a997-c85811897c68"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IView19
        {
            void _3(); void _4(); void _5(); void _6(); void _7(); void _8(); void _9(); void _10(); void _11(); void _12(); void _13(); void _14(); void _15(); void _16();
            void _17(); void _18(); void _19(); void _20(); void _21(); void _22(); void _23(); void _24(); void _25(); void _26(); void _27(); void _28(); void _29(); void _30();
            void _31(); void _32(); void _33(); void _34(); void _35(); void _36(); void _37(); void _38(); void _39(); void _40(); void _41(); void _42(); void _43(); void _44();
            void _45(); void _46(); void _47(); void _48(); void _49(); void _50(); void _51(); void _52(); void _53(); void _54(); void _55(); void _56(); void _57(); void _58();
            void _59(); void _60(); void _61(); void _62(); void _63(); void _64(); void _65(); void _66(); void _67(); void _68(); void _69(); void _70(); void _71(); void _72();
            void _73(); void _74(); void _75(); void _76(); void _77(); void _78(); void _79(); void _80(); void _81(); void _82(); void _83(); void _84(); void _85(); void _86();
            void _87(); void _88(); void _89(); void _90(); void _91(); void _92(); void _93(); void _94(); void _95(); void _96(); void _97(); void _98(); void _99(); void _100();
            void _101(); void _102(); void _103(); void _104(); void _105(); void _106(); void _107(); void _108(); void _109(); void _110(); void _111(); void _112(); void _113(); void _114();
            void _115(); void _116(); void _117(); void _118();
            [PreserveSig] int get_MemoryUsageTargetLevel(out uint level);
            [PreserveSig] int put_MemoryUsageTargetLevel(int level);
        }
        [ComImport, Guid("0f99a40c-e962-4207-9e92-e3d542eff849"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMessageArgs
        {
            void _3(); void _4();
            [PreserveSig] int TryGetWebMessageAsString([MarshalAs(UnmanagedType.LPWStr)] out string s);
        }
        [ComImport, Guid("34acb11c-fc37-4418-9132-f9c21d1eafb9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface INewWindowArgs
        {
            void _3(); void _4(); void _5();
            [PreserveSig] int put_Handled(int on);
        }
        [ComImport, Guid("5b495469-e119-438a-9b18-7604f25f2e49"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface INavigateArgs
        {
            [PreserveSig] int get_Uri([MarshalAs(UnmanagedType.LPWStr)] out string uri);
            void _4(); void _5(); void _6(); void _7();
            [PreserveSig] int put_Cancel(int on);
        }
        [ComImport, Guid("453e667f-12c7-49d4-be6d-ddbe7956f57a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IRequestArgs
        {
            [PreserveSig] int get_Request(out IRequest request);
            void _4();
            [PreserveSig] int put_Response([MarshalAs(UnmanagedType.IUnknown)] object response);
        }
        [ComImport, Guid("97055cd4-512c-4264-8b5f-e3f446cea6a5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IRequest
        {
            [PreserveSig] int get_Uri([MarshalAs(UnmanagedType.LPWStr)] out string uri);
        }
        [ComImport, Guid("4e8a3389-c9d8-4bd2-b6b5-124fee6cc14d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IEnvDone
        {
            [PreserveSig] int Invoke(int hr, IEnv env);
        }
        [ComImport, Guid("6c4819f3-c9b7-4260-8127-c9f5bde7f68c"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IViewDone
        {
            [PreserveSig] int Invoke(int hr, IViewCtl ctl);
        }
        [ComImport, Guid("ab00b74c-15f1-4646-80e8-e76341d25d71"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IOnRequest
        {
            [PreserveSig] int Invoke(IntPtr sender, IRequestArgs args);
        }
        [ComImport, Guid("57213f19-00e6-49fa-8e07-898ea01ecbd2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IOnMessage
        {
            [PreserveSig] int Invoke(IntPtr sender, IMessageArgs args);
        }
        [ComImport, Guid("79e0aea4-990b-42d9-aa1d-0fcc2e5bc7f1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IOnFailed
        {
            [PreserveSig] int Invoke(IntPtr sender, IntPtr args);
        }
        [ComImport, Guid("d4c185fe-c81c-4989-97af-2d3fa7ab5651"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IOnNewWindow
        {
            [PreserveSig] int Invoke(IntPtr sender, INewWindowArgs args);
        }
        [ComImport, Guid("9adbe429-f36d-432b-9ddc-f8881fbd76e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IOnNavigate
        {
            [PreserveSig] int Invoke(IntPtr sender, INavigateArgs args);
        }

        // what the runtime calls back: it holds this object as long as it may still call it
        sealed class Sink : IEnvDone, IViewDone, IOnRequest, IOnMessage, IOnFailed, IOnNewWindow, IOnNavigate
        {
            readonly WebView2Host h; public Action Restore = () => { };
            public Sink(WebView2Host host) { h = host; }
            static int Do(Action a, object args)
            {
                try { a(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ask webview: " + e.Message); }
                finally { if (args != null) Marshal.ReleaseComObject(args); }
                return 0;
            }
            int IEnvDone.Invoke(int hr, IEnv env) { return Do(() => { Restore(); if (hr < 0 || env == null) { h.Fail("WebView2 didn't start (0x" + hr.ToString("X8") + ")."); return; } h.env = env; h.MakeController(); }, null); }
            int IViewDone.Invoke(int hr, IViewCtl ctl) { return Do(() => { if (hr < 0 || ctl == null) { h.NoView(hr); return; } h.Made(ctl); }, null); }
            int IOnRequest.Invoke(IntPtr sender, IRequestArgs args) { return Do(() => h.OnRequest(args), args); }
            int IOnMessage.Invoke(IntPtr sender, IMessageArgs args) { return Do(() => { string m; if (args.TryGetWebMessageAsString(out m) < 0) return; var f = h.Message; if (m != null && f != null) f(m); }, args); }
            int IOnFailed.Invoke(IntPtr sender, IntPtr args) { return Do(() => h.Fail("The Ask view stopped (its process ended)."), null); }
            int IOnNewWindow.Invoke(IntPtr sender, INewWindowArgs args) { return Do(() => { args.put_Handled(1); h.Blocked++; Program.Log("ask: refused a new window"); }, args); }   /* handled with no window = none opens */
            int IOnNavigate.Invoke(IntPtr sender, INavigateArgs args)
            {
                return Do(() =>
                {
                    string uri; if (args.get_Uri(out uri) < 0) uri = null;
                    if (uri != null && (uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase) || uri == "about:blank")) return;
                    args.put_Cancel(1); h.Blocked++; Program.Log("ask: refused to leave the page");
                }, args);
            }
        }

        // ---------- one browser view in one window
        IEnv env; IViewCtl ctl; IView wv; readonly Sink sink; readonly List<Action> unhook = new List<Action>();
        readonly IntPtr hwnd; readonly string folder; readonly string startPage;
        public Action<string> Message; public Action<string> Failed; public Action Retrying;
        public int Blocked; public readonly List<string> BlockedHosts = new List<string>();
        public uint BrowserPid;
        public bool Closed { get; private set; }

        public WebView2Host(IntPtr hwnd, string folder, string startPage) { this.hwnd = hwnd; this.folder = folder; this.startPage = startPage; sink = new Sink(this); }

        // one small page needs one browser process: no separate renderer, GPU, network or storage process, software drawing,
        // and a small JS engine (12 Dec bench, peak while answering: 196 MB in 6 processes -> about 85 MB in 2)
        // 1 Jan 2027: V8's lite mode has no WebAssembly, and the reading model of mindbot-plus runs in that. So lite mode is on with MindBot's small package and off with
        // the one that has the model: which of them is in ask\ is chosen when Ask's page is built (tools/ask/build.mjs, with or without --plus)
        internal static string LeanArgs(string folder) { return System.IO.File.Exists(System.IO.Path.Combine(folder, "mindbot", "c", "mindbot-model.bin")) ? Lean.Replace("--lite-mode ", "") : Lean; }
        const string Lean = "--single-process --in-process-gpu --disable-gpu --disable-gpu-compositing --disable-software-rasterizer --renderer-process-limit=1 --enable-features=NetworkServiceInProcess2 --disable-features=msSmartScreenProtection,SpareRendererForSitePerProcess,BackForwardCache,StorageServiceOutOfProcess \"--js-flags=--lite-mode --optimize-for-size --max-semi-space-size=1\"";
        // starts the runtime on this thread; Failed is called if it can't (the page itself says when it is ready)
        readonly System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew();
        void Took(string what, System.Diagnostics.Stopwatch sw) { Program.Log("ask open: " + what + " " + sw.ElapsedMilliseconds + " ms (at " + since.ElapsedMilliseconds + " ms)"); }   /* where the window thread spends its time while opening */
        // 26 Dec: a new view beside the last one's browser, still closing, got "busy" and no view about one time in ten. So it waits
        // until that browser is gone (10 s at most). A browser left by an earlier run of the app can't be named here: then it tries again each second, 12 times
        static uint last;
        static bool Leaving()
        {
            if (last == 0) return false;
            try { using (var p = System.Diagnostics.Process.GetProcessById((int)last)) if (p.ProcessName == "msedgewebview2" && !p.HasExited) return true; }
            catch (Exception e) { if (!(e is ArgumentException || e is InvalidOperationException || e is System.ComponentModel.Win32Exception)) throw; }
            last = 0; return false;
        }
        public void Start(string userData)
        {
            this.userData = userData; if (!Leaving()) { Open(); return; }
            var w = System.Diagnostics.Stopwatch.StartNew(); var t = new System.Windows.Forms.Timer { Interval = 100 };
            t.Tick += delegate
            {
                if (!Closed && Leaving() && w.ElapsedMilliseconds < 10000) return;
                t.Stop(); t.Dispose(); if (Closed) return; Took("waited for the last browser to close", w); Open();
            };
            t.Start();
        }
        void Open()
        {
            var sw0 = System.Diagnostics.Stopwatch.StartNew();
            string ver, dir = RuntimeDir(out ver);
            if (dir == null) { Fail("The WebView2 Runtime isn't installed (it comes with Windows 10 and 11, and with Edge)."); return; }
            string dll = ClientDll(dir);
            IntPtr mod = LoadLibraryW(dll); Took("runtime folder + LoadLibrary", sw0);
            if (mod == IntPtr.Zero) { Fail("Couldn't load the WebView2 Runtime " + ver + " (error " + Marshal.GetLastWin32Error() + ")."); return; }
            /* fewer, smaller browser processes: the runtime reads its extra arguments from this variable when it starts the
               browser; set only until the environment exists, then the old value is back */
            const string ArgsVar = "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS";
            string oldArgs = Environment.GetEnvironmentVariable(ArgsVar), args = LeanArgs(folder);
            Environment.SetEnvironmentVariable(ArgsVar, args); Program.Log("ask open: browser arguments " + args);
            Action restore = () => Environment.SetEnvironmentVariable(ArgsVar, oldArgs);
            sink.Restore = restore; var sw1 = System.Diagnostics.Stopwatch.StartNew(); int r;
            try { r = CreateWebViewEnvironmentWithOptionsInternal(true, 0, userData, IntPtr.Zero, sink); }
            catch (Exception e) { if (!(e is EntryPointNotFoundException || e is DllNotFoundException || e is BadImageFormatException)) throw; restore(); Fail("This WebView2 Runtime (" + ver + ") is one AdeeboMeter can't start."); return; }
            Took("create environment (call)", sw1);
            if (r < 0) { restore(); Fail("WebView2 didn't start (0x" + r.ToString("X8") + ")."); }
        }
        void Fail(string why) { Program.Log("ask webview: " + why); var f = Failed; if (f != null) f(why); }

        // MemoryUsageTargetLevel = Low; with again, back to Normal first, so the runtime purges its caches once more
        string SetLow(bool again)
        {
            if (wv == null || Closed) return "no view";
            var v = wv as IView19; if (v == null) return "- this runtime has no ICoreWebView2_19";
            uint lv0, lv1;
            if (v.get_MemoryUsageTargetLevel(out lv0) < 0 || lv0 > 1) return "not set (" + lv0 + ")";
            if (again && lv0 == 1) v.put_MemoryUsageTargetLevel(0);
            bool ok = v.put_MemoryUsageTargetLevel(1) >= 0; ok = v.get_MemoryUsageTargetLevel(out lv1) >= 0 && lv1 == 1 && ok;
            return ok ? "on" : "not set (" + lv0 + "/" + lv1 + ")";
        }
        // after an answer, once Ask is quiet: the browser drops the caches the answer filled
        public void Trim() { var sw = System.Diagnostics.Stopwatch.StartNew(); string r = SetLow(true); Program.Log("ask: trimmed (" + r + ") in " + sw.ElapsedMilliseconds + " ms"); }

        void MakeController()
        {
            if (Closed) return;
            int r = env.CreateCoreWebView2Controller(hwnd, sink);
            if (r < 0) NoView(r);
        }
        int tries; string userData;
        internal static bool Passing(int hr) { switch ((uint)hr) { case 0x800700AA: case 0x80070578: case 0x8007139F: case 0x80004004: return true; default: return false; } }
        void NoView(int hr)
        {
            if (Closed) return;
            /* 26 Dec: worth waiting for only while an earlier browser closes (busy, its window going, its state, given up); anything else gets one more go */
            if (++tries > (Passing(hr) ? 12 : 1)) { Fail("WebView2 couldn't make its view (0x" + hr.ToString("X8") + ")."); return; }
            Program.Log("ask open: no view (0x" + hr.ToString("X8") + ") - trying again (" + tries + ")");
            if (env != null) { Marshal.ReleaseComObject(env); env = null; }
            var again = Retrying; if (again != null) again();
            var t = new System.Windows.Forms.Timer { Interval = 1000 }; t.Tick += delegate { t.Stop(); t.Dispose(); if (!Closed) Start(userData); }; t.Start();
        }
        void Made(IViewCtl c)
        {
            if (Closed) { c.Close(); Marshal.ReleaseComObject(c); return; }
            ctl = c; var sw2 = System.Diagnostics.Stopwatch.StartNew();
            if (ctl.get_CoreWebView2(out wv) < 0 || wv == null) { Fail("WebView2 couldn't make its view."); return; }
            Setup(); Took("view made, set up and navigating", sw2);
        }

        void Setup()
        {
            ISettings s;
            if (wv.get_Settings(out s) >= 0 && s != null)
            {
                s.put_IsWebMessageEnabled(1);   /* the bridge */
                s.put_AreDefaultScriptDialogsEnabled(0);   /* no alert/confirm/prompt: no pop-ups */
                s.put_IsStatusBarEnabled(0); s.put_AreDevToolsEnabled(0); s.put_AreDefaultContextMenusEnabled(0);
                s.put_AreHostObjectsAllowed(0);   /* the page reaches C# only by messages */
                s.put_IsZoomControlEnabled(0); Marshal.ReleaseComObject(s);
            }
            uint pid; if (wv.get_BrowserProcessId(out pid) >= 0) BrowserPid = pid;
            // the folder, served under the virtual host (access 2: deny CORS)
            var v3 = wv as IView3; if (v3 == null) { Fail("This WebView2 Runtime is too old for Ask (needs 1.0.864 or newer)."); return; }
            int mr = v3.SetVirtualHostNameToFolderMapping(Host, folder, 2);
            if (mr < 0) { Fail("Couldn't serve the Ask page (0x" + mr.ToString("X8") + ")."); return; }
            Program.Log("ask open: memory target low " + SetLow(false));
            // every request is seen; any that isn't this folder is refused and counted
            var v = wv; long t1, t2, t3, t4, t5; v.AddWebResourceRequestedFilter("*", 0);   /* all kinds */
            if (v.add_WebResourceRequested(sink, out t1) >= 0) unhook.Add(() => v.remove_WebResourceRequested(t1));
            if (v.add_WebMessageReceived(sink, out t2) >= 0) unhook.Add(() => v.remove_WebMessageReceived(t2));
            if (v.add_ProcessFailed(sink, out t3) >= 0) unhook.Add(() => v.remove_ProcessFailed(t3));
            // security hunt 13 Dec: no window of its own (window.open, a target=_blank link) and no page but this folder - a new
            // window would have been the runtime's, outside the request filter
            if (v.add_NewWindowRequested(sink, out t4) >= 0) unhook.Add(() => v.remove_NewWindowRequested(t4));
            if (v.add_NavigationStarting(sink, out t5) >= 0) unhook.Add(() => v.remove_NavigationStarting(t5));
            Resize(); ctl.put_IsVisible(1); v.Navigate(Origin + startPage);
        }

        void OnRequest(IRequestArgs args)
        {
            IRequest req; if (args.get_Request(out req) < 0 || req == null) return;
            string uri; if (req.get_Uri(out uri) < 0) uri = null; Marshal.ReleaseComObject(req);
            if (uri != null && uri.StartsWith(Origin, StringComparison.OrdinalIgnoreCase)) return;   /* the page's own folder */
            Blocked++;
            string host = "?"; Uri u; if (uri != null && Uri.TryCreate(uri, UriKind.Absolute, out u)) host = u.Scheme + "://" + u.Host;
            lock (BlockedHosts) if (BlockedHosts.Count < 20 && !BlockedHosts.Contains(host)) BlockedHosts.Add(host);
            Program.Log("ask: refused a request to " + host);
            object resp; if (env.CreateWebResourceResponse(IntPtr.Zero, 403, "Blocked by AdeeboMeter", "", out resp) >= 0 && resp != null) { args.put_Response(resp); Marshal.ReleaseComObject(resp); }
        }

        public int BottomInset;   /* pixels at the bottom the page leaves to the window (AskWindow's approval strip) */
        public void Resize()
        {
            if (ctl == null || Closed) return;
            RECT r; GetClientRect(hwnd, out r);
            r.Bottom = Math.Max(r.Top, r.Bottom - BottomInset);   /* room for the window's own approval strip */
            ctl.put_Bounds(r);
        }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);

        // to the page, as a string it JSON.parses
        public bool Post(string json) { return wv != null && !Closed && wv.PostWebMessageAsString(json) >= 0; }

        // closes the view and lets go of the runtime: the browser processes end once nothing holds them
        public void Dispose()
        {
            if (Closed) return; Closed = true; if (BrowserPid != 0) last = BrowserPid;
            try
            {
                foreach (var u in unhook) u();
                if (ctl != null) ctl.Close();
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ask webview close: " + e.Message); }
            unhook.Clear();
            foreach (object o in new object[] { wv, ctl, env }) if (o != null) Marshal.FinalReleaseComObject(o);
            wv = null; ctl = null; env = null;
        }
    }
}
