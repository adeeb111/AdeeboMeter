// Ask (12 Dec 2026): a small phone-like window running MindBot in WebView2 (ask/index.html).
// Nothing starts until the window opens; closing it closes the view and lets the runtime go (no hidden engine).
// The bridge is narrow: the page sends named calls, C# answers. MindBot never gets a shell, files or the network.
// A call that sends packets or changes something (Mcp.Tools level 2 or 3, a persona or mood) needs the user's OK:
// the first call returns a card with a one-time code; only the same call with that code, sent when the user presses
// Run in the window, runs it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    sealed class AskWindow : Form
    {
        readonly Monitor M; WebView2Host view; string fail;
        public readonly Stopwatch Since = Stopwatch.StartNew();
        public double ReadyMs = -1;
        internal static bool BenchProfile;   /* set by the bench before it opens Ask: a profile of its own, emptied each run */
        public bool Bench;   /* the bench drives it: approvals are answered Yes for the calls it lists, and it says so */
        public Action<Dictionary<string, object>> FromPage;   /* the bench listens to what the page reports */
        static AskWindow open;
        public static Action<string> OpenPage;   /* set by AppCtx: opens a page of the full window (Ask's "Open ..." chips) */
        public static AskWindow Current { get { return open != null && !open.IsDisposed ? open : null; } }

        public static AskWindow Show(Monitor m)
        {
            var w = Current; if (w != null) { w.Front(); return w; }
            w = new AskWindow(m); open = w; w.Show(); return w;
        }

        // Ctrl+K (option A, 15 Dec): a problem typed in the search box is asked here, so MindBot reads it and the search keeps
        // no second reader of its own. The text waits until the page says it is ready, then goes in as if typed and sent.
        string pendingAsk;
        public static void AskNow(Monitor m, string question)
        {
            if (string.IsNullOrWhiteSpace(question)) { Show(m); return; }
            var w = Current;
            if (w != null && w.ReadyMs > 0) { w.Front(); w.Post(new Dictionary<string, object> { { "t", "type" }, { "text", question.Trim() } }); return; }
            w = Show(m); w.pendingAsk = question.Trim();
        }

        // 21 Dec: Activate alone leaves a minimized window minimized - the Ask button seemed to do nothing
        void Front() { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }
        // 21 Dec (Adeeb: "not correct size"): DeviceDpi says 96 on every screen here (.NET only knows better with an app.config), so on a
        // 125% screen the window opened at 80% of its size. The scale is the screen's own, asked from Windows as the rest of the app does
        internal static Rectangle FirstBounds(Rectangle wa, float sc, Size frame)
        {
            int gap = (int)(24 * sc), w = Math.Min((int)(600 * sc) + frame.Width, wa.Width - 2 * gap), h = Math.Min((int)(760 * sc) + frame.Height, wa.Height - 2 * gap);
            return new Rectangle(wa.Right - w - gap, wa.Bottom - h - gap, w, h);
        }
        // where it was left ("x,y,w,h"): kept inside a screen that is still there; null when that screen is gone or the text is no window
        internal static Rectangle? KeptBounds(string kept, IEnumerable<Rectangle> areas, Size min)
        {
            var p = (kept ?? "").Split(','); int x, y, w, h;
            if (p.Length != 4 || !int.TryParse(p[0], out x) || !int.TryParse(p[1], out y) || !int.TryParse(p[2], out w) || !int.TryParse(p[3], out h) || w <= 0 || h <= 0) return null;
            var r = new Rectangle(x, y, w, h);
            foreach (var wa in areas)
            {
                var on = Rectangle.Intersect(wa, r); if (on.Width < Math.Min(120, w) || on.Height < Math.Min(80, h)) continue;
                r.Width = Math.Min(wa.Width, Math.Max(min.Width, w)); r.Height = Math.Min(wa.Height, Math.Max(min.Height, h));
                r.X = Math.Max(wa.Left, Math.Min(x, wa.Right - r.Width)); r.Y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - r.Height));
                return r;
            }
            return null;
        }
        // dragged to a screen with another scale: Windows says the size that keeps it looking the same
        [StructLayout(LayoutKind.Sequential)] struct RC { public int L, T, R, B; }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0 /*WM_DPICHANGED*/ && m.LParam != IntPtr.Zero && WindowState == FormWindowState.Normal)
            {
                var r = (RC)Marshal.PtrToStructure(m.LParam, typeof(RC)); float sc = ((int)(long)m.WParam & 0xFFFF) / 96f;
                if (sc > 0) MinimumSize = new Size((int)(360 * sc), (int)(440 * sc));
                Bounds = Rectangle.FromLTRB(r.L, r.T, r.R, r.B); return;
            }
            base.WndProc(ref m);
        }

        AskWindow(Monitor m)
        {
            M = m;
            Text = "Ask"; Icon = Theme.MakeIcon(32); ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual; FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = true; MaximizeBox = true;
            /* medium, not phone-sized: room for MindBot's chat and Memory map side by side with their text; never
               more than the screen leaves (a small laptop gets what fits) */
            var at = Cursor.Position; float sc = Native.ScaleAt(at, Draw.S); var wa = Screen.FromPoint(at).WorkingArea;   /* the screen in use, not always the first one */
            var min = new Size((int)(360 * sc), (int)(440 * sc));
            Bounds = KeptBounds(Cfg.AskAt, Screen.AllScreens.Select(s => s.WorkingArea), min) ?? FirstBounds(wa, sc, Size - ClientSize);
            MinimumSize = min;
            BackColor = Theme.Bg;
            trim.Tick += (o, e) => { trim.Stop(); if (view != null) view.Trim(); };
            idle.Tick += (o, e) => { idle.Stop(); Rest(); };
        }

        // where the page is: the copy inside the exe (build_exe.cmd packs it), otherwise the ask folder next to the exe, unpacked once per build into DataDir\ask-page\<stamp> - an installed
        // AdeeboMeter is the exe alone. Null when neither is there. Not on the window thread the first time (it unpacks).
        public static string Folder
        {
            get
            {
                // security hunt 13 Dec: the copy inside the exe first - an "ask" folder dropped next to a copy run from Downloads (an
                // unzipped archive) would have been served with the whole bridge; the side folder serves only an exe without one
                lock (unpackLock) { if (unpacked == null) unpacked = Unpack(); if (unpacked != null) return unpacked; }
                string here = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? ".", "ask");
                return File.Exists(Path.Combine(here, "index.html")) ? here : null;
            }
        }
        static readonly object unpackLock = new object(); static string unpacked;
        internal static string Unpack()   /* internal: the self-test checks it */
        {
            byte[] zip;
            using (var rs = typeof(AskWindow).Assembly.GetManifestResourceStream("AdeeboMeter.ask.zip"))
            {
                if (rs == null) return null;
                using (var ms = new MemoryStream()) { rs.CopyTo(ms); zip = ms.ToArray(); }
            }
            string stamp; using (var h = System.Security.Cryptography.SHA256.Create()) stamp = BitConverter.ToString(h.ComputeHash(zip), 0, 6).Replace("-", "").ToLowerInvariant();
            string root = Path.Combine(Program.DataDir, "ask-page"), dir = Path.Combine(root, stamp);
            if (File.Exists(Path.Combine(dir, ".unpacked"))) return dir;
            var sw = Stopwatch.StartNew();
            string tmp = dir + ".tmp" + System.Threading.Thread.CurrentThread.ManagedThreadId.ToString(CultureInfo.InvariantCulture);
            try
            {
                if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                string full = Path.GetFullPath(tmp) + Path.DirectorySeparatorChar;
                using (var za = new System.IO.Compression.ZipArchive(new MemoryStream(zip), System.IO.Compression.ZipArchiveMode.Read))
                    foreach (var en in za.Entries)
                    {
                        if (en.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        string to = Path.GetFullPath(Path.Combine(tmp, en.FullName.Replace('/', Path.DirectorySeparatorChar)));
                        if (!to.StartsWith(full, StringComparison.OrdinalIgnoreCase)) continue;   /* never outside the folder */
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        using (var s = en.Open()) using (var f = File.Create(to)) s.CopyTo(f);
                    }
                File.WriteAllText(Path.Combine(tmp, ".unpacked"), stamp);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.Move(tmp, dir);
                /* an older build's copy goes */
                foreach (var old in Directory.GetDirectories(root)) if (!string.Equals(old, dir, StringComparison.OrdinalIgnoreCase)) try { Directory.Delete(old, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                Program.Log("ask: page unpacked from the exe in " + sw.ElapsedMilliseconds + " ms (" + stamp + ")");
                return dir;
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)) throw;
                Program.Log("ask: couldn't unpack the page - " + e.Message);
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return null;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Task.Factory.StartNew(() =>
            {
                string f = null;
                try { f = Folder; } catch (Exception x) { if (x is OutOfMemoryException) throw; Program.Log("ask: page folder - " + x.Message); }
                try { if (!IsDisposed) BeginInvoke((Action)(() => StartView(f))); } catch (InvalidOperationException) { }
            });
        }
        void StartView(string folder)
        {
            if (IsDisposed) return;
            if (folder == null || !File.Exists(Path.Combine(folder, "index.html"))) { fail = "The Ask page isn't in this AdeeboMeter.exe or next to it (the ask folder)."; Invalidate(); return; }
            kept = folder; resting = false; fail = null;
            view = new WebView2Host(Handle, folder, waking ? "index.html#wake" : "index.html"); waking = false;   /* #wake: the page keeps the chat it had */
            view.Message = OnMessage;
            view.Failed = why => { fail = why; Invalidate(); };
            string data = Path.Combine(Program.DataDir, BenchProfile ? "ask-webview-bench" : "ask-webview");   /* 21 Dec: the bench has its own - its questions were kept in your Ask's memory */
            try { Directory.CreateDirectory(data); } catch (Exception x) { if (!(x is IOException || x is UnauthorizedAccessException)) throw; }
            var sw = Stopwatch.StartNew(); view.Start(data); Program.Log("ask open: Start " + sw.ElapsedMilliseconds + " ms, window shown " + Since.ElapsedMilliseconds + " ms after it was made");
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (view != null) view.Resize(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            string say = fail ?? (resting ? RestText : null);
            if (say == null) return;   /* the view covers the window; this only shows when it couldn't start, or rests */
            TextRenderer.DrawText(e.Graphics, say, Draw.fBody, Rectangle.Inflate(ClientRectangle, -20, -20), Theme.Ink, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
        public int Blocked { get { return view == null ? 0 : view.Blocked; } }
        public string BlockedHosts { get { if (view == null) return ""; lock (view.BlockedHosts) return string.Join(", ", view.BlockedHosts); } }
        public uint BrowserPid { get { return view == null ? 0 : view.BrowserPid; } }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            var at = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (!Bench && !BenchProfile && at.Width > 0) { string s = string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", at.X, at.Y, at.Width, at.Height); if (s != Cfg.AskAt) { Cfg.AskAt = s; Cfg.Save(); } }
            if (open == this) open = null;
            idle.Stop(); trim.Stop(); stripTick.Stop(); waitingOk.Clear(); showing = null; asking = 0; StopJobs();   /* nothing waits or runs on for a closed window */
            CloseView();
        }
        void CloseView()
        {
            var v = view; view = null;
            if (v == null) return;
            v.Dispose();
            // the runtime may still call a handler for a moment while it shuts down: their memory goes 30 s later
            var t = new Timer { Interval = 30000 }; t.Tick += delegate { t.Stop(); t.Dispose(); v.FreeHandlers(); }; t.Start();
        }

        // ---------------------------------------------------------------- resting
        // 3 minutes in the background (another window active, or minimized) and the browser closes: its 50-90 MB go back to
        // Windows. Coming back to the window starts it again (about 1-2 s); the chat is kept by the page, so it is all there.
        // Never while a call is still being answered (a check can take 30 s or more).
        public const int RestAfterMs = 180000;
        const string RestText = "Ask is resting, to keep AdeeboMeter light.\nClick here to wake it - the chat comes back as it was.";
        readonly System.Windows.Forms.Timer idle = new System.Windows.Forms.Timer { Interval = RestAfterMs };
        string kept; bool resting, waking; int working;   /* working: calls the page made that haven't had their reply yet */
        public bool Resting { get { return resting; } }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (view != null && !Bench) { idle.Stop(); idle.Start(); } }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); idle.Stop(); if (resting) Wake(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (resting) Wake(); }
        public void Rest()
        {
            if (view == null || resting || IsDisposed) return;
            if (working > 0 || asking > 0) { idle.Start(); return; }   /* a check is still running, or waits for Run / Not now: later */
            trim.Stop(); CloseView(); resting = true; ReadyMs = -1;
            Program.Log("ask: resting - the browser closed after " + (RestAfterMs / 60000) + " min in the background");
            Invalidate();
        }
        public void Wake()
        {
            if (!resting || IsDisposed) return;
            Program.Log("ask: waking - the browser starts again");
            resting = false; waking = true; Invalidate(); StartView(kept);
        }

        // ---------------------------------------------------------------- the bridge
        public void Post(Dictionary<string, object> m) { var v = view; if (v != null && !IsDisposed) v.Post(Json.Write(m)); }
        void Reply(object id, bool ok, object data) { if (working > 0) working--; Post(new Dictionary<string, object> { { "t", "reply" }, { "id", id }, { "ok", ok }, { "data", data } }); }


        readonly System.Windows.Forms.Timer trim = new System.Windows.Forms.Timer { Interval = 4000 };
        void OnMessage(string raw)
        {
            if (raw == null || raw.Length > 20000) return;
            var m = Json.ParseWhole(raw) as Dictionary<string, object>; if (m == null) return;
            string t = S(m, "t");
            if (t == "ready" && pendingAsk != null) { string q0 = pendingAsk; pendingAsk = null; BeginInvoke((Action)delegate { Post(new Dictionary<string, object> { { "t", "type" }, { "text", q0 } }); }); }   /* Ctrl+K: the question waiting for the page */
            if (t == "ready") { object ms; ReadyMs = Since.Elapsed.TotalMilliseconds; if (m.TryGetValue("ms", out ms) && ms is double) Program.Log("ask: page ready in " + ((double)ms).ToString("0", CultureInfo.InvariantCulture) + " ms"); }
            if (t == "turn") { trim.Stop(); trim.Start(); }   /* 4 s after the last answer, the browser drops what it cached for it */
            var fp = FromPage; if (fp != null && t != "call") fp(m);
            if (t != "call") return;
            working++;
            object id; m.TryGetValue("id", out id);
            string name = S(m, "name"); object ao; var args = m.TryGetValue("args", out ao) ? ao as Dictionary<string, object> : null; if (args == null) args = new Dictionary<string, object>();
            switch (name)
            {
                case "registry": Off(id, () => Registry()); return;
                case "checks": Off(id, () => Checks()); return;   /* off this thread: the checks list asks the window thread itself */
                case "environment": Off(id, () => Machine(M)); return;
                case "diagnose": Reply(id, true, Diagnose(S(args, "text"), S(args, "kind"), S(args, "sure") == "1")); return;
                case "askapp": { string q1 = S(args, "text"), c1 = S(args, "ctx"), s1 = S(args, "said"); Off(id, () => (object)AskApp(q1, c1, s1)); return; }   /* what AdeeboMeter can do, in plain words (AskDo): its readings, checks, pages and settings */
                case "notnow":   /* "no, wait": the page can say Not now for the person, never Run - and a running check of this chat is stopped */
                    {
                        bool any = showing != null; while (showing != null) Answer(false); var stop = StopJobs(); bool quick = going > 0;
                        if (stop.Count == 0) { Reply(id, true, new Dictionary<string, object> { { "waiting", any }, { "running", quick }, { "say", quick ? "What you allowed is already being done and can't be stopped halfway. Nothing else was started." : any ? "Okay, it wasn't started." : "" } }); return; }
                        Off(id, () => new Dictionary<string, object> { { "waiting", any }, { "running", false }, { "say", AskJob.Say(stop) } }); return;
                    }
            case "netfacts": Reply(id, true, NetFactsNow(S(args, "text"))); return;   /* "what is my ip": the live address, router, DNS, link */   /* MindBot's measure hook: a problem, read with the live numbers */
                case "line": { string l = Lines.Line(S(args, "key"), S(args, "v") == "" ? null : S(args, "v")); Reply(id, l != "", l); return; }
                case "run": Run(id, args); return;
                case "hang": Program.Log("ask: MindBot held the page " + S(args, "ms") + " ms (" + Draw.Trunc(S(args, "doing"), 120) + ")"); Reply(id, true, ""); return;
            }
            Reply(id, false, "Unknown call: " + name);
        }
        volatile string lastDone = "";   /* what was last run or changed here, for "undo it" */
        volatile int going;   /* calls the person let run that haven't answered yet and can't be stopped (a quick change) */
        readonly List<AskJob> jobs = new List<AskJob>();   /* the checks of this chat that are running; only this thread touches the list */
        // every running check of this chat is told to stop; the page hears it at once, and what they still find is dropped
        internal List<AskJob> StopJobs()
        {
            var l = jobs.ToList(); jobs.Clear();
            foreach (var j in l) { j.Stop(); Program.Log("ask: stopped " + j.Name); Reply(j.Id, true, new Dictionary<string, object> { { "stopped", true } }); }
            return l;
        }
        static bool exitWired;
        internal static AskWindow ForTest(Monitor m) { var w = new AskWindow(m) { Bench = true }; var h = w.Handle; return w; }   /* never shown: no browser starts */
        internal void GoForTest(string call, Dictionary<string, object> a) { Go(-2.0, call, a); }
        internal int JobsNow { get { return jobs.Count; } }
        protected override void Dispose(bool disposing) { if (disposing) StopJobs(); base.Dispose(disposing); }
        internal Dictionary<string, object> AskApp(string text, string ctx, string said = "")
        {
            var l = checksKept; if (l == null) l = Checks() as List<object>;
            return AskDo.Answer(text, ctx, M, l, lastDone, said) ?? new Dictionary<string, object>();
        }
        static string S(Dictionary<string, object> m, string k) { object v; return m != null && m.TryGetValue(k, out v) && v is string ? (string)v : ""; }

        // off the window's thread; the answer is posted back on it
        void Off(object id, Func<object> f)
        {
            Task.Factory.StartNew(() =>
            {
                object r; bool ok = true;
                try { r = f(); } catch (Exception e) { if (e is OutOfMemoryException) throw; ok = false; r = e.Message; }
                try { if (!IsDisposed) BeginInvoke((Action)(() => Reply(id, ok, r))); } catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }

        // what a named call needs: 1 look (runs at once), 2 sends test packets, 3 changes something
        static int LevelOf(string call)
        {
            if (call == "persona" || call == "mood") return 3;
            if (call == "run_check") return 2;
            /* Ask's own (AskTopics): opening a page or copying the assistants' setup only shows; setting up a ready-made flow
               changes something, so the strip asks */
            if (call.StartsWith("open:", StringComparison.Ordinal)) return AskTopics.PageKnown(call.Substring(5)) ? 1 : -1;
            if (call == "copy_mcp_setup") return 1;
            if (call.StartsWith("flow_ready:", StringComparison.Ordinal)) return Flows.Ready.Any(r => r[0] == call.Substring(11)) ? 3 : -1;
            var d = Mcp.Tools.FirstOrDefault(x => x[0] == call); return d == null ? -1 : int.Parse(d[3], CultureInfo.InvariantCulture);
        }

        void Run(object id, Dictionary<string, object> a)
        {
            string call = S(a, "call"); int lv = LevelOf(call);
            if (lv < 0) { Reply(id, false, "Unknown call: " + call); return; }
            var cargs = a.ContainsKey("args") ? a["args"] as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>();
            // security hunt 13 Dec: what sends packets or changes something is asked here, on AdeeboMeter's own card - the page
            // asked itself and was handed a one-time code it could send straight back, so any script in the page could approve
            // its own call. The card answers No by itself after 60 s; posted, so the page's message returns first.
            // security hunt 13 Dec: what sends packets or changes something is asked by AdeeboMeter, on a strip it draws below the
            // page - the page used to ask itself and could press its own Run. Not a pop-up (Adeeb's rule): part of the window.
            if (lv >= 2 && (!Bench || !BenchMayRun(call))) { AskFirst(id, call, cargs); return; }
            Go(id, call, cargs);
        }
        int asking;   /* calls waiting for Run / Not now (the idle rest waits for them) */
        public bool Asking { get { return showing != null; } }
        internal void BenchAskFirst(string call) { AskFirst(-1.0, call, new Dictionary<string, object>()); }   /* the bench pictures the strip (id -1: no page waits for it) */
        internal void BenchAnswer(bool yes) { Answer(yes); }

        // ---------- the approval strip: one call at a time, Run held for a second (a click already on its way can't land on
        // it), Esc or 60 s is Not now. The page can't reach it: it's AdeeboMeter's own controls, outside the view.
        sealed class Waiting { public object Id; public string Call; public Dictionary<string, object> Args; }
        readonly Queue<Waiting> waitingOk = new Queue<Waiting>(); Waiting showing; DateTime showingAt;
        Panel strip; Label stripHead, stripText; Button stripRun, stripNo; readonly System.Windows.Forms.Timer stripTick = new System.Windows.Forms.Timer { Interval = 200 };
        void AskFirst(object id, string call, Dictionary<string, object> cargs)
        {
            if (waitingOk.Count >= 5) { Reply(id, false, "Too many things are waiting for an answer already."); return; }
            string odd = AgentInput.Read(call, cargs, new List<string>()); if (odd != "") { Reply(id, false, odd); return; }   /* 22 Dec (security review): read first, so the strip shows exactly what Run would use */
            waitingOk.Enqueue(new Waiting { Id = id, Call = call, Args = cargs }); asking++;
            if (showing == null) NextApproval();
        }
        void NextApproval()
        {
            if (waitingOk.Count == 0) { showing = null; if (ShowJob()) return; stripTick.Stop(); if (strip != null) strip.Visible = false; if (view != null) { view.BottomInset = 0; view.Resize(); } return; }
            showing = waitingOk.Dequeue(); showingAt = DateTime.UtcNow;
            if (strip == null) MakeStrip();
            stripHead.Text = L.T("Ask wants to:"); stripRun.Visible = true; stripNo.Text = L.T("Not now"); jobShown = null;
            stripText.Text = What(showing.Call, showing.Args) + (waitingOk.Count > 0 ? "  (" + waitingOk.Count + " more after this)" : "");
            stripRun.Enabled = false; strip.Visible = true; strip.BringToFront();
            if (view != null) { view.BottomInset = strip.Height; view.Resize(); }
            stripNo.Focus(); stripTick.Start();
            Program.Log("ask: asking before " + showing.Call);
        }
        // 22 Dec (window test): a speed test ran 20 s and nothing said so, and only a typed "stop" ended it. While a check of this
        // chat runs and nothing waits for Run, the same strip says what is running and for how long, with a Stop button
        internal string StripSays { get { return strip == null || jobShown == null ? "" : stripHead.Text + "|" + stripText.Text + "|" + stripNo.Text; } }
        internal void PressStop() { Bench = false; ShowJob(); if (StripSays != "") StopShown(); }
        internal string ShowForTest() { Bench = false; ShowJob(); return StripSays; }
        AskJob jobShown;
        bool ShowJob()
        {
            var j = Bench || IsDisposed || showing != null ? null : jobs.LastOrDefault(); if (j == null) { jobShown = null; return false; }
            if (strip == null) MakeStrip();
            bool first = jobShown != j || !strip.Visible; jobShown = j;
            string s = char.ToUpperInvariant(j.Name[0]) + j.Name.Substring(1) + " - " + ((int)(DateTime.UtcNow - j.At).TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s"; if (stripText.Text != s) stripText.Text = s;
            if (first)
            {
                stripHead.Text = L.T("Running"); stripRun.Visible = false; stripNo.Text = L.T("Stop"); strip.Visible = true; strip.BringToFront();
                if (view != null) { view.BottomInset = strip.Height; view.Resize(); }
            }
            stripTick.Start(); return true;
        }
        void StopShown()
        {
            var j = jobShown; if (j == null || !jobs.Remove(j)) return;
            j.Stop(); Program.Log("ask: stopped " + j.Name + " (button)");
            Off(j.Id, () => new Dictionary<string, object> { { "done", AskJob.Say(new List<AskJob> { j }) } }); NextApproval();
        }
        void Answer(bool yes)
        {
            var w = showing; if (w == null) return;
            showing = null; stripTick.Stop(); asking--;
            Program.Log("ask: " + w.Call + (yes ? " allowed" : " not now"));
            bool bench = w.Id is double && (double)w.Id == -1;   /* the bench's picture of the strip: nothing waits */
            if (bench) { } else if (yes) Go(w.Id, w.Call, w.Args); else Reply(w.Id, false, "Okay, not now.");
            NextApproval();
        }
        void MakeStrip()
        {
            float sc = Native.ScaleOf(Handle, Draw.S); int pad = (int)(14 * sc);
            strip = new Panel { Dock = DockStyle.Bottom, Height = (int)(104 * sc), BackColor = Theme.Card, Visible = false };
            strip.Paint += (o, e) => { using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, 0, strip.Width, 0); };
            var head = stripHead = new Label { Text = L.T("Ask wants to:"), Font = Draw.fBody, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(pad, (int)(10 * sc)), BackColor = Color.Transparent };
            stripText = new Label { Font = Draw.fBody, ForeColor = Theme.Ink, AutoSize = false, Location = new Point(pad, (int)(32 * sc)), BackColor = Color.Transparent, AutoEllipsis = true };
            stripRun = new Button { Text = L.T("Run"), FlatStyle = FlatStyle.Flat, BackColor = Theme.Blue, ForeColor = Theme.OnBlue, Font = Draw.fBodyB, Size = new Size((int)(96 * sc), (int)(32 * sc)), UseVisualStyleBackColor = false };
            stripNo = new Button { Text = L.T("Not now"), FlatStyle = FlatStyle.Flat, BackColor = Theme.Soft, ForeColor = Theme.Ink, Font = Draw.fBody, Size = new Size((int)(96 * sc), (int)(32 * sc)), UseVisualStyleBackColor = false };
            stripRun.FlatAppearance.BorderSize = 0; stripNo.FlatAppearance.BorderColor = Theme.Line;
            /* the app's own pills (the page's buttons are rounded too): blue Run, outlined Not now, no bold */
            stripRun.Font = Draw.fBody; stripRun.Cursor = stripNo.Cursor = Cursors.Hand;
            stripRun.Paint += (o, e) => Kit.PaintPill(stripRun, e.Graphics, true); stripNo.Paint += (o, e) => Kit.PaintPill(stripNo, e.Graphics, false);
            foreach (var b in new[] { stripRun, stripNo }) { var bb = b; bb.MouseEnter += delegate { bb.Invalidate(); }; bb.MouseLeave += delegate { bb.Invalidate(); }; bb.EnabledChanged += delegate { bb.Invalidate(); }; }
            stripRun.Click += (o, e) => Answer(true); stripNo.Click += (o, e) => { if (showing != null) Answer(false); else StopShown(); };
            strip.Controls.AddRange(new Control[] { head, stripText, stripRun, stripNo });
            Action lay = () =>
            {
                int bw = stripRun.Width, by = strip.Height - stripRun.Height - (int)(12 * sc);
                stripNo.Location = new Point(strip.Width - pad - bw, by); stripRun.Location = new Point(stripNo.Left - (int)(8 * sc) - bw, by);
                stripText.Size = new Size(Math.Max(40, strip.Width - 2 * pad), Math.Max(20, by - stripText.Top - (int)(4 * sc)));
            };
            strip.Resize += (o, e) => lay();
            Controls.Add(strip); lay();
            stripTick.Tick += (o, e) =>
            {
                if (showing == null) { NextApproval(); return; }   /* a check is running: its seconds, or the strip away once it ended */
                double s2 = (DateTime.UtcNow - showingAt).TotalSeconds;
                if (!stripRun.Enabled && s2 >= 1) stripRun.Enabled = true;
                if (s2 >= 60) Answer(false);   /* nobody answered: no */
            };
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && showing != null) { Answer(false); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        void Go(object id, string call, Dictionary<string, object> cargs)
        {
            if (call == "persona" || call == "mood")
            {
                string v = S(cargs, "id"); bool ok = call == "persona" ? Lines.PersonaKnown(v) : Array.IndexOf(Lines.Moods, v) >= 0;
                if (!ok) { Reply(id, false, "Not a " + call + ": " + v); return; }
                if (call == "persona") Lines.Persona = v; else Lines.Mood = v;
                Cfg.Save(); lastDone = call;
                Reply(id, true, new Dictionary<string, object> { { "done", (call == "persona" ? "Now talking as " + Lines.PersonaName(v) : "Mood: " + Lines.MoodName(v)) + "." }, { "line", Lines.Line("app.open", null) } });
                return;
            }
            if (call.StartsWith("open:", StringComparison.Ordinal))
            {
                var op = OpenPage; string pg = call.Substring(5);
                if (op == null) { Reply(id, false, "AdeeboMeter's window can't open from here right now."); return; }
                op(pg); Reply(id, true, new Dictionary<string, object> { { "done", "Opened " + PageWords(pg) + " in AdeeboMeter." } }); return;
            }
            if (call == "copy_mcp_setup")
            {
                string setup = Mcp.SetupJson(Application.ExecutablePath), more = StoreCopy.AgentMoves ? "\n" + StoreCopy.AliasOff : "";
                try { Clipboard.SetText(setup); Reply(id, true, new Dictionary<string, object> { { "done", "Copied: " + setup + (Cfg.McpLevel == 0 ? "\nAI assistants is Off - choose a level in Settings › General › AI assistants, or the assistant gets no answers." : "") + more } }); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Reply(id, true, new Dictionary<string, object> { { "done", "Couldn't copy it - here it is: " + setup + more } }); }
                return;
            }
            if (call.StartsWith("flow_ready:", StringComparison.Ordinal)) { string rid = call.Substring(11); lastDone = call; Off(id, () => new Dictionary<string, object> { { "done", AskTopics.SetUpReady(rid) } }); return; }
            var m = M;
            if (AskJob.Can(call))
            {
                if (!exitWired) { exitWired = true; Application.ApplicationExit += delegate { var w = Current; if (w != null) w.StopJobs(); }; }
                var job = new AskJob(id, call, cargs); jobs.Add(job); if (showing == null) stripTick.Start();   /* the strip shows it from the next tick */
                Task.Factory.StartNew(() =>
                {
                    object r; bool ok = true;
                    try { var x = Mcp.RunForAsk(call, cargs, m, job); if (x.Item1 && !job.Stopped) lastDone = Did(call, cargs, x.Item2); r = new Dictionary<string, object> { { "ok", x.Item1 }, { "text", x.Item2 } }; if (job.Off()) r = new Dictionary<string, object> { { "stopped", true } }; }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; ok = false; r = e.Message; } finally { job.Ended.Set(); }
                    try { if (!IsDisposed) BeginInvoke((Action)(() => { if (jobs.Remove(job)) Reply(id, ok, r); })); } catch (InvalidOperationException) { }   /* not in the list: it was stopped, and the page knows */
                }, TaskCreationOptions.LongRunning);
                return;
            }
            going++;
            Off(id, () =>
            {
                Tuple<bool, string> r; try { r = Mcp.RunForAsk(call, cargs, m); } finally { try { if (!IsDisposed) BeginInvoke((Action)(() => { if (going > 0) going--; })); } catch (InvalidOperationException) { } }
                if (r.Item1) lastDone = Did(call, cargs, r.Item2);
                /* the agents' answer ("ask flow_results in a minute") said the person's way */
                if (call == "flow_run" && r.Item1) return new Dictionary<string, object> { { "done", "Started " + S(cargs, "flow") + ". It takes seconds to a few minutes; ask \"what did my flows find\", or see " + AskTopics.FlowsPage + " › Outputs." } };
                return new Dictionary<string, object> { { "ok", r.Item1 }, { "text", r.Item2 } };
            });
        }
        // what "undo" needs of the last thing done: the call and what it was done to (a flow under the name it was saved as)
        internal static string Did(string call, Dictionary<string, object> a, string answer)
        {
            string what = S(a, "target");
            if (call == "note_incident") { object n; what = a.TryGetValue("id", out n) && n != null ? Convert.ToString(n, CultureInfo.InvariantCulture) : ""; }
            if (call == "flow_run" || call == "flow_propose") { what = S(a, "flow"); if (what == "") what = S(a, "name"); try { var d = Json.ParseWhole(answer ?? "") as Dictionary<string, object>; if (S(d, "flow") != "") what = S(d, "flow"); } catch (FormatException) { } }
            return (call + " " + what).Trim();
        }
        // the bench runs only the calls a person would be asked about anyway, and its report says it answered Yes for them
        bool BenchMayRun(string call) { return call == "whats_wrong" || call == "where_is_the_break"; }
        internal static string What(string call, Dictionary<string, object> a)
        {
            switch (call)
            {
                case "whats_wrong": return "Run What's wrong? - up to a minute, it sends test packets to your router and the internet.";
                case "where_is_the_break": return "Run Where's the break? - up to a minute, it sends test packets step by step.";
                case "check_destination": return "Check " + Brief(S(a, "target")) + " end to end - it connects to that server.";
                case "run_check": { string to = Inputs(a); return "Run the " + Brief(S(a, "id")) + " check" + (to != "" ? " on " + to : "") + (S(a, "id") == "speedtest" ? " - it fills the line for about 20 s and can use several hundred MB of data." : FullView.McpHeavy(S(a, "id")) ? " - it takes a minute or more and uses the line or the PC meanwhile." : " - it may send test packets."); }
                case "flush_dns": return "Empty Windows' name cache (flush DNS).";
                case "pin_destination": return "Watch " + Brief(S(a, "target")) + " in the background.";
                case "unpin_destination": return "Stop watching " + Brief(S(a, "target")) + ".";
                case "persona": return "Talk as " + Lines.PersonaName(S(a, "id")) + " from now on.";
                case "flow_run": return "Run the flow " + Brief(S(a, "flow")) + " now - only its checks that change nothing.";
                case "pc_report": return "Check this PC - up to a minute. It reads its parts and settings and changes nothing.";
                case "mark_timeline": return "Put this on AdeeboMeter's timeline: \"" + Brief(S(a, "text")) + "\".";
                case "diagnose": return "Find out why - it looks at the network and this PC together, up to 2 minutes. It changes nothing.";
                case "note_incident": return "Write this note into What's happened: " + Every(a) + ".";
                case "flow_propose": return "Save the flow " + Brief(S(a, "name")) + ", switched off - it runs only after you turn it on.";
                case "mood": return "Change the mood to " + Lines.MoodName(S(a, "id")) + ".";
            }
            if (call.StartsWith("flow_ready:", StringComparison.Ordinal)) { string rid = call.Substring(11); var rr = Flows.Ready.FirstOrDefault(z => z[0] == rid); return "Set up the " + Flows.ReadyTitle(rid) + " flow and turn it on - it runs by itself " + (rr != null ? (Flows.Trig.Parse(rr[1]) ?? new Flows.Trig()).Say().ToLowerInvariant() : "") + " and keeps what it finds."; }
            string ev = Every(a); return call.Replace('_', ' ') + (ev != "" ? " - " + ev : "");
        }
        static string Every(Dictionary<string, object> a) { return Brief(string.Join(", ", a.Where(x => x.Value != null && !(x.Value is Dictionary<string, object>)).Select(x => x.Key + ": " + (x.Value is List<object> ? Inputs(new Dictionary<string, object> { { "inputs", x.Value } }) : Convert.ToString(x.Value, CultureInfo.InvariantCulture))))); }
        // 21 Dec: what a check is pointed at is in the question - Run was pressed without seeing the address. The page's words are
        // shown plain (no line breaks, no hidden marks); a long one keeps its end too, where a host name's real domain is
        static string Inputs(Dictionary<string, object> a)
        {
            object io; var il = a.TryGetValue("inputs", out io) ? io as List<object> : null; if (il == null) return "";
            return Brief(string.Join(", ", il.Where(x => x != null).Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).Where(x => x.Trim() != "")));
        }
        static string Brief(string s) { s = Program.Plain(s ?? ""); return s.Length <= 90 ? s : s.Substring(0, 43) + " ... " + s.Substring(s.Length - 43); }
        static string PageWords(string pg)
        {
            if (pg == "settings:ai") return "Settings › General › AI assistants";
            if (pg == "settings") return "Settings";
            if (pg.StartsWith("settings:", StringComparison.Ordinal)) return "Settings › " + pg.Substring(9);
            var p = FullView.PageNames().FirstOrDefault(x => x.Key == pg); return p.Value != null ? p.Value[0] : pg;
        }

        // the Toolbox checks offered to assistants: the same all run, so read once (the first read makes the hidden Toolbox
        // view, which AppCtx lets go after 3 quiet minutes) and kept for every later open
        static volatile List<object> checksKept;
        // cache first: the list only changes with the exe, so it is kept on disk under this build's stamp and read from there
        // (no hidden view, no window thread); a new build reads it again once
        static string ChecksFile { get { return Path.Combine(Program.DataDir, "ask-checks.json"); } }
        static string BuildStamp { get { try { return Program.Version + "|" + File.GetLastWriteTimeUtc(Application.ExecutablePath).Ticks.ToString(CultureInfo.InvariantCulture); } catch (IOException) { return Program.Version; } } }
        static object Checks()
        {
            var k = checksKept; if (k != null) return k;
            var sw = Stopwatch.StartNew(); List<object> l = null;
            try
            {
                var d = File.Exists(ChecksFile) ? Json.ParseWhole(File.ReadAllText(ChecksFile)) as Dictionary<string, object> : null;
                object st, li; if (d != null && d.TryGetValue("build", out st) && (st as string) == BuildStamp && d.TryGetValue("checks", out li)) l = li as List<object>;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is FormatException || e is ArgumentException)) throw; l = null; }
            bool fromDisk = l != null && l.Count > 0;
            if (!fromDisk)
            {
                try { var f = Mcp.CheckList; l = f != null ? f() : null; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ask: checks list - " + e.Message); }
                if (l != null && l.Count > 0)
                    try { File.WriteAllText(ChecksFile, Json.Write(new Dictionary<string, object> { { "build", BuildStamp }, { "checks", l } })); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            }
            Program.Log("ask: checks list " + (fromDisk ? "from disk" : "read") + " in " + sw.ElapsedMilliseconds + " ms (" + (l == null ? 0 : l.Count) + ")");
            if (l != null && l.Count > 0) checksKept = l;
            return l ?? new List<object>();
        }

        // ---------- what MindBot is given: AdeeboMeter's own registry, nothing written for it
        Dictionary<string, object> Registry()
        {
            var pages = new List<object>();
            foreach (var p in FullView.PageNames()) pages.Add(new Dictionary<string, object> { { "id", p.Key }, { "names", p.Value.Select(x => (object)x).ToList() } });
            var checks = checksKept;   /* only when already read this run: reading it makes the hidden Toolbox view (about 0.3 s on the window thread), so the page asks for it after it is ready ("checks") */
            var calls = Mcp.Tools.Select(x => (object)new Dictionary<string, object> { { "name", x[0] }, { "what", x[1] }, { "level", double.Parse(x[3], CultureInfo.InvariantCulture) } }).ToList();
            var personas = Lines.Personas.Select(x => (object)new Dictionary<string, object> { { "id", x[0] }, { "name", x[1] } }).ToList();
            var moods = Lines.Moods.Select((x, i) => (object)new Dictionary<string, object> { { "id", x }, { "name", Lines.MoodNames[i] } }).ToList();
            Func<Color, string> hex = c => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            return new Dictionary<string, object> {
                { "about", "Ask: the chat inside AdeeboMeter. It reads your network and PC numbers and runs AdeeboMeter's checks when you say so." },
                { "help", "Ask what's wrong (slow internet, Wi-Fi drops, a slow PC, game lag, call quality), ask what a page or check does, or say \"run a speed test\". I only understand English." },
                { "pages", pages }, { "checks", checks ?? new List<object>() }, { "problems", AdeeboMeter.Ask.Problems().Select(p => (object)new Dictionary<string, object> { { "id", p.Key }, { "examples", p.Value.Select(x => (object)x).ToList() } }).ToList() }, { "calls", calls }, { "personas", personas }, { "moods", moods },
                { "greeting", Lines.Line("app.open", null) }, { "persona", Lines.Who() }, { "bench", Bench },
                { "colors", new Dictionary<string, object> { { "bg", hex(Theme.Bg) }, { "card", hex(Theme.Card) }, { "ink", hex(Theme.Ink) }, { "muted", hex(Theme.Muted) }, { "line", hex(Theme.Line) }, { "blue", hex(Theme.Blue) }, { "soft", hex(Theme.Soft) } } } };
        }

        // ---------- the machine, for MindBot's host.environment (its Machine shape)
        [StructLayout(LayoutKind.Sequential)] struct MEMSTAT { public uint Len, Load; public ulong Total, Avail, PageTotal, PageAvail, VirtTotal, VirtAvail, ExtAvail; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMSTAT s);
        static object Machine(Monitor M)
        {
            var ms = new MEMSTAT { Len = (uint)Marshal.SizeOf(typeof(MEMSTAT)) }; GlobalMemoryStatusEx(ref ms);
            var procs = new List<object>();
            /* the same programs and the same private memory as Home, What's running and My PC show (22 Dec: this ranked by working set) */
            List<AppStat> apps; lock (M.L) apps = M.Apps.OrderByDescending(x => x.Mem).Take(8).ToList();
            foreach (var p in apps) procs.Add(new Dictionary<string, object> { { "name", Culprit.English(p.Name) }, { "pid", (double)p.Pid }, { "mem", (double)p.Mem } });
            var disks = new List<object>();
            foreach (var d in DriveInfo.GetDrives()) { try { if (d.DriveType == DriveType.Fixed && d.IsReady) disks.Add(new Dictionary<string, object> { { "path", d.Name }, { "total", (double)d.TotalSize }, { "free", (double)d.AvailableFreeSpace } }); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            return new Dictionary<string, object> {
                { "os", "Windows" }, { "version", FullView.WinVer() }, { "arch", Environment.Is64BitOperatingSystem ? "x64" : "x86" }, { "cpus", (double)Environment.ProcessorCount },
                { "memTotal", (double)ms.Total }, { "memFree", (double)ms.Avail }, { "uptime", Native.UpMs() / 1000.0 },
                { "processes", procs }, { "disks", disks } };
        }

        // ---------- MindBot's measure hook (B1, fixed in MindBot): a problem or "what's wrong" question, read by AdeeboMeter's own Ask
        // and answered from the live numbers (nothing is sent); the deeper check is offered, and needs the user's OK
        internal static string VoiceKey(string intent, AdeeboMeter.Ask.Reply r, int drops, bool offline)
        {
            if (offline) return "net.none";
            if (intent == "drops" && drops == 0) return null;   /* "Nothing's wrong. Promise." to someone who just said it keeps dropping */
            if (r.Lv == 0) return r.Facts.Any(f => f.Lv == 3) ? null : "all.good";   /* "Everything's perfect" stood over "not measured" */
            /* 21 Dec PC bench: "PC's maxed out, bro" stood over CPU 49% and memory 70% - a PC question with a disk finding is not a
               busy PC. The busy line only when the answer's own CPU or memory figure is amber or red */
            if (r.Sub.StartsWith("The network is fine; the processor", StringComparison.Ordinal)) return "pc.busy";
            if (intent == "pc") return r.Facts.Any(f => (f.Name == "CPU" || f.Name == "Memory") && (f.Lv == 1 || f.Lv == 2)) ? "pc.busy" : null;
            if (intent == "drops" && drops > 0) return "wifi.drops";
            return r.Title.StartsWith("The delay starts past your router", StringComparison.Ordinal) ? "inet.slow" : null;
        }
        Dictionary<string, object> Diagnose(string q, string kind, bool sure)
        {
            /* MindBot read which problem it is (ctx.kind, from the registry's problems): taken as read; an older MindBot without
               it still gets AdeeboMeter's own reading */
            if (AskDo.NotNow(q)) return new Dictionary<string, object> { { "sure", false }, { "intent", kind ?? "" }, { "score", 0.0 } };   /* 22 Dec: another day is never answered with the numbers of now (AskGate has it) */
            var g = !string.IsNullOrEmpty(kind) ? AdeeboMeter.Ask.Given(kind, sure) : AdeeboMeter.Ask.Understand(q);
            if (!g.Sure || AdeeboMeter.Ask.IsTopic(g.Intent)) return new Dictionary<string, object> { { "sure", false }, { "intent", g.Intent }, { "score", g.Score } };
            double ug, un; Baseline.Usual(Brain.NetKey, out ug, out un);
            int drops = AskDo.Drops(M, false);   /* the outage log, as the Outages list and Ctrl+K count it */
            var r = AdeeboMeter.Ask.Answer(g.Intent, M.Latest, ug, un, drops);
            var lines = new List<object>();
            /* the voice line says what the answer found, never more: "the provider dawdles" only when the delay starts past the
               router, "thy PC labours" when the processor is the cause (13 Dec pilot: a busy PC got the provider line) */
            var s0 = M.Latest; string key = VoiceKey(g.Intent, r, drops, s0 != null && s0.Offline);
            string kv = key == "wifi.drops" ? drops.ToString(CultureInfo.InvariantCulture) : key == "pc.busy" && s0 != null && !double.IsNaN(s0.Cpu) ? s0.Cpu.ToString("0", CultureInfo.InvariantCulture) + "%" : null;
            string voice = key != null ? Lines.Line(key, kv) : "";   /* the lead: the chat shows it inline, before the title */
            lines.Add(r.Title); if (r.Sub != "") lines.Add(r.Sub);
            foreach (var f in r.Facts) lines.Add(f.Name + ": " + f.Value + (f.Usual != "" ? " (" + f.Usual + ")" : ""));
            if (g.Intent == "pc" && System.Text.RegularExpressions.Regex.IsMatch(q ?? "", @"\b(disk|drive|storage|space)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                /* "my disk is full": the free space on the Windows drive, measured now, and the page that finds what fills it */
                try
                {
                    var d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory));
                    lines.Insert(0, "Drive " + d.Name.TrimEnd('\\') + " " + (d.AvailableFreeSpace / 1073741824.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB free of " + (d.TotalSize / 1073741824.0).ToString("0", CultureInfo.InvariantCulture) + " GB");
                    lines.Insert(1, "My storage (in My PC) shows what fills it and where space can come back.");
                }
                catch (Exception e) { if (!(e is System.IO.IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; }
            }
            string call = g.Intent == "pc" ? "pc_report" : "whats_wrong";
            /* 21 Dec (Adeeb: "someone asked why it lagged, it told him and offer to create a flow for next time if it lags so the user
               has evidence"): the ready-made flow that catches this problem next time, as a second chip (or a line saying it's there) */
            string nextLine; Dictionary<string, object> next = null;
            try { next = AskTopics.NextOffer(g.Intent, q, out nextLine); } catch (Exception e) { if (e is OutOfMemoryException) throw; nextLine = null; }
            if (nextLine != null) lines.Add(nextLine);
            var res = new Dictionary<string, object> { { "sure", true }, { "intent", g.Intent }, { "level", (double)r.Lv }, { "lead", voice ?? "" }, { "lines", lines },
                { "offer", new Dictionary<string, object> { { "call", call }, { "label", call == "pc_report" ? "Check this PC (up to a minute)" : "Run What's wrong? (up to a minute)" } } } };
            if (next != null) res["next"] = next;
            return res;
        }

        /* "what is my ip", "my router's address", "which dns am I using", "my wifi link speed": read from the live sampler, nothing
           sent. The public address is not looked up here: that asks an outside server, so the chat says where to see it. */
        internal static List<string> NetFacts(string q, string ip, string gw, string dns, string kind, string adapter, string ssid, int sig, int rate, string link)
        {
            var l = new List<string>(); string t = " " + (q ?? "").ToLowerInvariant() + " ";
            Func<string, bool> has = p => System.Text.RegularExpressions.Regex.IsMatch(t, p);
            bool wifi = kind == "Wi-Fi", pub = has(@"\b(public|external|outside|wan|internet)\s+(ip|address)\b|\bip\b.{0,20}\b(the internet|outside|public)\b|\bwhat ?is ?my ?ip\b.{0,5}\b(online|from outside)\b");
            if (pub) l.Add("Your public address isn't looked up from the chat: that asks an outside server. Report for my provider can show it, and you can leave it out when you share the report.");
            if (has(@"\b(router|gateway|modem)('?s)?\s+(ip|address)\b|\bdefault gateway\b|\bip of (my|the) router\b"))
                l.Add(gw != "" ? "Your router (default gateway): " + gw + ". Type it in a browser to open its settings page; the login is usually on a sticker on the router." : "No router (gateway) is set on this connection right now.");
            if (!pub && has(@"\b(my|this pc'?s?|the pc'?s?|computer'?s?|local|private|lan|internal)\s+(ip|address|ip address)\b|\bwhat(?:'s| is)? ?my ip\b|\bmy ip\b"))
                l.Add(ip != "" ? "This PC's address: " + ip + (adapter != "" ? " (" + adapter + ")" : "") + ". That is its address at home; the internet sees your router's public one." : "This PC has no network address right now.");
            if (has(@"\bdns\b.{0,12}\b(server|servers|using|set|is)\b|\bwhich dns\b|\bwhat dns\b|\bmy dns\b"))
                l.Add(dns != "" ? "DNS server in use: " + dns + "." : "No DNS server is set on this connection right now.");
            if (has(@"\b(link|connection|wi-?fi|wifi|ethernet|adapter|port|nic)\s+(speed|rate)\b|\b(link|connected) at\b|\bhow fast is my (wi-?fi|wifi|ethernet|connection) (connected|linked)\b"))
                l.Add(wifi && rate > 0 ? "Wi-Fi link rate: " + rate + " Mb/s (the radio's rate to the router, not your internet speed)." : link != "" ? (wifi ? "Wi-Fi" : "Link") + " speed: " + link + " (to the router, not your internet speed)." : "The link speed isn't known right now.");
            if (has(@"\b(wi-?fi|wifi|wireless)\s+(signal|strength)\b|\bsignal strength\b|\bhow (strong|good) is my (wi-?fi|wifi|signal)\b"))
                l.Add(!wifi ? "This PC is on " + (kind != "" ? kind : "a cable") + ", not Wi-Fi." : sig < 0 ? "Windows hides the Wi-Fi signal while location is off." : "Wi-Fi signal: " + sig + "%" + (sig < 40 ? " - weak; closer to the router, or 5 GHz, will help." : sig < 60 ? " - fair." : " - good."));
            if (has(@"\bname of (the|my|this) (wi-?fi|wifi|network)\b|\b(which|what)\s+(wi-?fi|wifi|network)\s+(am i|is this|is my pc|is this pc)\b|\b(wi-?fi|wifi|network)\s+name\b|\bssid\b"))
                l.Add(wifi ? (ssid != "" ? "Connected to Wi-Fi \"" + ssid + "\"." : "Windows hides the Wi-Fi name while location is off.") : "This PC is on " + (kind != "" ? kind : "a cable") + (adapter != "" ? " (" + adapter + ")" : "") + ", not Wi-Fi.");
            return l;
        }

        Dictionary<string, object> NetFactsNow(string q)
        {
            if (AskDo.NotNow(q) || AskDo.Settled(q, M)) return new Dictionary<string, object> { { "lines", new List<object>() } };   /* "my signal on friday" is not the signal now, and "what is dns" asks what the word means */
            string ip, gw, dns, kind, ad, ssid, link; int sig, rate;
            lock (M.L) { ip = M.LocalIp; gw = M.Gateway != "" ? M.Gateway : M.Gateway6; dns = M.DnsServer; kind = M.AdapterKind; ad = M.Adapter; ssid = M.Ssid; sig = M.WifiSignal; rate = M.RxRate; link = M.LinkSpeed; }
            var l = NetFacts(q, ip ?? "", gw ?? "", dns ?? "", kind ?? "", ad ?? "", ssid ?? "", sig, rate, link ?? "");
            return new Dictionary<string, object> { { "lines", l.Cast<object>().ToList() } };
        }
    }
}
