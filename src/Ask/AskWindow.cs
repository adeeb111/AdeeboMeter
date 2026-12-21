// Ask pilot (12 Dec 2026): a small phone-like window running MindBot in WebView2 (ask/index.html).
// Nothing starts until the window opens; closing it closes the view and lets the runtime go (no hidden engine).
// The bridge is narrow: the page sends named calls, C# answers. MindBot never gets a shell, files or the network.
// A call that sends packets or changes something (AppTools.Tools level 2 or 3, a persona or mood) needs the user's OK:
// the first call returns a card with a one-time code; only the same call with that code, sent when the user presses
// Run in the window, runs it. Pilot only: on branch integration/mindbot-ask, not in a release.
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
    sealed partial class AskWindow : Form   /* voice: AskWindow.Voice.cs; other apps (Connect): AskWindow.Connect.cs */
    {
        readonly Monitor M; WebView2Host view; string fail;
        public readonly Stopwatch Since = Stopwatch.StartNew();
        public double ReadyMs = -1;
        public bool Bench;   /* the bench drives it: approvals are answered Yes for the calls it lists, and it says so */
        public Action<Dictionary<string, object>> FromPage;   /* the bench listens to what the page reports */
        static AskWindow open;
        public static AskWindow Current { get { return open != null && !open.IsDisposed ? open : null; } }

        public static AskWindow Show(Monitor m)
        {
            var w = Current;
            if (w != null && !w.Visible) { w.doorOnly = false; w.idle.Stop(); w.Show(); w.Activate(); return w; }   /* the page an agent opened hidden: shown as it is */
            if (w != null) { w.Activate(); return w; }
            w = new AskWindow(m); open = w; w.Show(); return w;
        }

        AskWindow(Monitor m)
        {
            M = m;
            Text = "Ask"; Icon = Theme.MakeIcon(32); ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual; FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = true; MaximizeBox = false;
            /* medium, not phone-sized: room for MindBot's chat, Memory map and Academy side by side with their text; never
               more than the screen leaves (a small laptop gets what fits) */
            float sc = DeviceDpi / 96f; var wa = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min((int)(600 * sc), wa.Width - (int)(48 * sc)), Math.Min((int)(760 * sc), wa.Height - (int)(48 * sc)));
            MinimumSize = new Size((int)(360 * sc), (int)(440 * sc));
            Location = new Point(wa.Right - Width - (int)(24 * sc), wa.Bottom - Height - (int)(24 * sc));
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
            if (started) return;   /* already started hidden for an agent */
            BeginStart();
        }
        bool started;
        void BeginStart()
        {
            if (started) return; started = true;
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
            if (folder == null || !File.Exists(Path.Combine(folder, "index.html"))) { fail = "The Ask page isn't in this AdeeboMeter.exe or next to it (the ask folder)."; Invalidate(); DoorFail(fail); return; }
            kept = folder; resting = false; fail = null; pageReady = false;
            view = new WebView2Host(Handle, folder, doorOnly ? "index.html#door" : waking ? "index.html#wake" : "index.html"); waking = false;   /* #wake: the page keeps the chat it had; #door: opened hidden for an agent */
            VoiceView(view);   /* voice on: the browser starts with WebAssembly, the pack folder is served */
            view.Message = OnMessage;
            view.Failed = why => { fail = why; Invalidate(); DoorFail("AdeeboMeter's Ask couldn't start: " + why); };
            string data = Path.Combine(Program.DataDir, "ask-webview");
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
            if (open == this) open = null;
            idle.Stop(); trim.Stop();
            while (doorQueue.Count > 0) { var x = doorQueue.Dequeue(); Door.Fail(x.Key, x.Value, "AdeeboMeter's Ask was closed - ask again."); }
            CloseView();
        }
        void CloseView()
        {
            micOn = false;
            EndApps();   /* other apps Ask started end with its page */
            var v = view; view = null;
            if (v == null) return;
            v.Dispose();
            // the runtime may still call a handler for a moment while it shuts down: their memory goes 30 s later
            var t = new Timer { Interval = 30000 }; t.Tick += delegate { t.Stop(); t.Dispose(); v.FreeHandlers(); }; t.Start();
        }

        // ---------------------------------------------------------------- resting
        // 3 minutes in the background (another window active, or minimized) and the browser closes: its 50-90 MB go back to
        // Windows. Coming back to the window starts it again (about 1-2 s); the chat is kept by the page, so it is all there.
        // Never while a call is still being answered (a check can take 30 s or more), a yes is asked, or the microphone listens.
        public const int RestAfterMs = 180000;
        const string RestText = "Ask is resting, to keep AdeeboMeter light.\nClick here to wake it - the chat comes back as it was.";
        readonly System.Windows.Forms.Timer idle = new System.Windows.Forms.Timer { Interval = RestAfterMs };
        string kept; bool resting, waking, micOn; int working; DateTime micAt;   /* working: calls the page made that haven't had their reply yet */
        public bool Resting { get { return resting; } }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (view != null && !Bench) { idle.Stop(); idle.Start(); } }
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); idle.Stop(); if (resting) Wake(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (resting) Wake(); }
        public void Rest()
        {
            if (view == null || resting || IsDisposed) return;
            if (working > 0 || asking > 0 || (micOn && (DateTime.UtcNow - micAt).TotalMinutes < 10) || showing != null || doorQueue.Count > 0 || (doorWaiting > 0 && (DateTime.UtcNow - doorAt).TotalMinutes < 10)) { idle.Start(); return; }   /* a check is still running, waits for Run / Not now, or an agent waits for its answer: later */
            if (doorOnly && !Visible) { Program.Log("ask: the page agents opened closes after " + (RestAfterMs / 60000) + " quiet minutes"); Close(); return; }
            trim.Stop(); CloseView(); resting = true; ReadyMs = -1; pageReady = false;
            Program.Log("ask: resting - the browser closed after " + (RestAfterMs / 60000) + " min in the background");
            Invalidate();
        }
        public void Wake()
        {
            if (!resting || IsDisposed) return;
            Program.Log("ask: waking - the browser starts again");
            resting = false; waking = true; Invalidate(); StartView(kept);
        }

        // ---------------------------------------------------------------- the door: AI agents' lines (Door.cs)
        // A line comes in on the window thread. With no Ask window, one is made and never shown: its page opens at #door. Lines
        // wait until the page is ready; a hidden page closes after 3 quiet minutes (Rest), a resting one wakes.
        bool doorOnly, pageReady; int doorWaiting; DateTime doorAt;
        readonly Queue<KeyValuePair<int, string>> doorQueue = new Queue<KeyValuePair<int, string>>();
        public static void DoorIn(Monitor m, int agent, string line)
        {
            var w = Current;
            if (w == null)
            {
                w = new AskWindow(m) { doorOnly = true }; open = w;
                var h = w.Handle;   /* made, never shown */
                Program.Log("ask: opened hidden for an AI agent");
                w.doorQueue.Enqueue(new KeyValuePair<int, string>(agent, line)); w.DoorBusy();
                w.BeginStart(); return;
            }
            w.doorQueue.Enqueue(new KeyValuePair<int, string>(agent, line)); w.DoorBusy();
            if (w.resting) w.Wake(); else if (w.pageReady) w.DoorFlush();
        }
        void DoorBusy()
        {
            doorAt = DateTime.UtcNow;
            if (!Visible || doorOnly) { idle.Stop(); idle.Start(); }   /* hidden: quiet for 3 minutes, then it closes */
        }
        void DoorFlush()
        {
            while (doorQueue.Count > 0 && view != null && pageReady)
            {
                var x = doorQueue.Dequeue(); if (Asks(x.Value)) doorWaiting++;
                Post(new Dictionary<string, object> { { "t", "door" }, { "agent", (double)x.Key }, { "line", x.Value } });
            }
        }
        void DoorAnswered(string line) { if (doorWaiting > 0 && !Asks(line)) doorWaiting--; DoorBusy(); }
        /* a request (an id and a method) waits for an answer; an answer has an id and no method */
        static bool Asks(string line) { try { var d = Json.ParseWhole(line) as Dictionary<string, object>; return d != null && d.ContainsKey("id") && d.ContainsKey("method"); } catch (Exception e) { if (e is OutOfMemoryException) throw; return false; } }
        void DoorFail(string why)
        {
            while (doorQueue.Count > 0) { var x = doorQueue.Dequeue(); Door.Fail(x.Key, x.Value, why); }
            if (doorOnly && !Visible && !IsDisposed) BeginInvoke((Action)Close);
        }

        // ---------------------------------------------------------------- the bridge
        public void Post(Dictionary<string, object> m) { var v = view; if (v != null && !IsDisposed) v.Post(Json.Write(m)); }
        void Reply(object id, bool ok, object data) { if (working > 0) working--; Post(new Dictionary<string, object> { { "t", "reply" }, { "id", id }, { "ok", ok }, { "data", data } }); }


        readonly System.Windows.Forms.Timer trim = new System.Windows.Forms.Timer { Interval = 4000 };
        void OnMessage(string raw)
        {
            if (raw == null || raw.Length > 8000000 || (raw.Length > 20000 && raw.IndexOf("\"door-out\"", 0, Math.Min(raw.Length, 80), StringComparison.Ordinal) < 0)) return;   /* an agent's answer can be long (a day's history, the checks list); nothing else is */
            var m = Json.ParseWhole(raw) as Dictionary<string, object>; if (m == null) return;
            string t = S(m, "t");
            if (t == "ready") { pageReady = true; DoorFlush(); }
            if (t == "door-out") { object ag; string dl = S(m, "line"); if (m.TryGetValue("agent", out ag) && ag is double && dl != "") { DoorAnswered(dl); Door.Out((int)(double)ag, dl); } return; }
            if (t == "ready") { object ms; ReadyMs = Since.Elapsed.TotalMilliseconds; if (m.TryGetValue("ms", out ms) && ms is double) Program.Log("ask: page ready in " + ((double)ms).ToString("0", CultureInfo.InvariantCulture) + " ms"); }
            if (t == "turn") { trim.Stop(); trim.Start(); if (idle.Enabled) { idle.Stop(); idle.Start(); } }   /* 4 s after the last answer, the browser drops what it cached for it; the rest counts 3 quiet minutes from the last answer */
            if (PageSaid(t, m)) return;   /* voice on/off, a page error, a line to or from another app */
            var fp = FromPage; if (fp != null && t != "call") fp(m);
            if (t != "call") return;
            working++;
            object id; m.TryGetValue("id", out id);
            string name = S(m, "name"); object ao; var args = m.TryGetValue("args", out ao) ? ao as Dictionary<string, object> : null; if (args == null) args = new Dictionary<string, object>();
            switch (name)
            {
                case "registry": Off(id, () => Registry()); return;
                case "checks": Off(id, () => Checks()); return;   /* off this thread: the checks list asks the window thread itself */
                case "environment": Off(id, () => Machine()); return;
                case "know": Off(id, () => Know(S(args, "text"))); return;   /* "what is jitter", "what is svchost": the app's own glossary, process notes and Learn topics */
                case "diagnose": Reply(id, true, Diagnose(S(args, "text"))); return;
            case "netfacts": Reply(id, true, NetFactsNow(S(args, "text"))); return;   /* "what is my ip": the live address, router, DNS, link */   /* MindBot's measure hook: a problem, read with the live numbers */
                case "line": { string l = Lines.Line(S(args, "key"), S(args, "v") == "" ? null : S(args, "v")); Reply(id, l != "", l); return; }
                case "run": Run(id, args); return;
                case "door_get": Reply(id, true, new Dictionary<string, object> { { "mode", AppTools.Mode() } }); return;
                case "door_tools": Reply(id, true, AppTools.DoorTools()); return;
                case "shell_run": ShellRun(id, args); return;
                case "catalog": { string cw = S(args, "word"); Off(id, () => AppTools.Catalog(cw)); return; }
                case "shell_catalog": Off(id, () => AppTools.HostCatalog()); return;
                case "shell_needs": { string nc = S(args, "command"); Off(id, () => AppTools.NeedsWord(nc)); return; }   /* MindBot's Host.needsOf: look, traffic or act (a line no yes can lift is act, and still refused) */   /* MindBot's Host.catalog shape */
                case "door_tool": { string tn = S(args, "name"); object ta; var targs = args.TryGetValue("args", out ta) ? ta as Dictionary<string, object> : null; var mm = M; object ag0; string agent = args.TryGetValue("agent", out ag0) && ag0 is double ? ((double)ag0).ToString("0", CultureInfo.InvariantCulture) : "0"; DoorBusy(); Off(id, () => { AppTools.Session = agent; var r = AppTools.Run(tn, targs ?? new Dictionary<string, object>(), mm); return new Dictionary<string, object> { { "ok", r.Item1 }, { "text", r.Item2 } }; }); return; }
                case "door_allow": { string tt = S(args, "title"); object ta; var targs = args.TryGetValue("args", out ta) ? ta as Dictionary<string, object> : null; DoorBusy(); Off(id, () => new Dictionary<string, object> { { "yes", AppTools.Allow(tt, targs ?? new Dictionary<string, object>()) } }); return; }
                case "voicePack": VoicePack(id); return;
                case "apps": Apps(id); return;
                case "appList": Reply(id, true, AppList()); return;
                case "appOpen": AppOpen(id, S(args, "id")); return;
                case "appYes": AppYes(id, S(args, "id"), S(args, "label")); return;
                case "hang": Program.Log("ask: MindBot held the page " + S(args, "ms") + " ms (" + Draw.Trunc(S(args, "doing"), 120) + ")"); Reply(id, true, ""); return;
            }
            Reply(id, false, "Unknown call: " + name);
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
            var d = AppTools.Tools.FirstOrDefault(x => x[0] == call); return d == null ? -1 : int.Parse(d[3], CultureInfo.InvariantCulture);
        }

        void Run(object id, Dictionary<string, object> a)
        {
            string call = S(a, "call"); int lv = LevelOf(call);
            if (call == "shell") { ShellRun(id, a.ContainsKey("args") ? a["args"] as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>()); return; }   /* an order as a Terminal line: one path (ShellRun) */
            if (lv < 0) { Reply(id, false, "Unknown call: " + call); return; }
            var cargs = a.ContainsKey("args") ? a["args"] as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>();
            // security hunt 13 Dec: what sends packets or changes something is asked here, on AdeeboMeter's own card - the page
            // asked itself and was handed a one-time code it could send straight back, so any script in the page could approve
            // its own call. The card answers No by itself after 60 s; posted, so the page's message returns first.
            // security hunt 13 Dec: what sends packets or changes something is asked by AdeeboMeter, on a strip it draws below the
            // page - the page used to ask itself and could press its own Run. Not a pop-up (Adeeb's rule): part of the window.
            /* Adeeb, 20 December 2026: a check that only sends test traffic (level 2) runs on a press, twice an hour; from the
               third run in the hour it asks first, with a warning. What changes something (level 3) asks every time. One path:
               the press runs as its shell line (ShellRun), with the shell's classes and the one hourly allowance it keeps for
               Ask, agents and the Terminal alike (AppTools.TrafficUsed). */
            if (lv >= 2 && !Bench) { string line = AppTools.ShellLineFor(call, cargs); if (line != null) { ShellRun(id, new Dictionary<string, object> { { "command", line } }); return; } }
            if (lv >= 2 && (!Bench || !BenchMayRun(call))) { AskFirst(id, call, cargs); return; }
            Go(id, call, cargs);
        }
        // an order in Ask, as a Terminal line (shell_run): the same runner, classes and allowance as agents (AppTools.Shell). Reading
        // runs at once; test traffic runs at once while the hourly allowance lasts, then waits for Run on the strip, with the
        // warning; anything that writes or changes something always waits for Run, the strip saying the exact line
        void ShellRun(object id, Dictionary<string, object> a)
        {
            string cmd = AppTools.ShellText(a); if (cmd == "") { Reply(id, false, "No command."); return; }
            Task.Factory.StartNew(() =>
            {
                string why; int need; try { need = AppTools.ShellNeeds("ask", cmd, out why); } catch (Exception e) { if (e is OutOfMemoryException) throw; need = -1; why = e.Message; }
                bool act = need >= 0 && (need & FullView.NeedAct) != 0, traffic = need >= 0 && (need & FullView.NeedTraffic) != 0, over = traffic && AppTools.TrafficUsed() >= AppTools.TrafficPerHour;
                try
                {
                    if (IsDisposed) return;
                    BeginInvoke((Action)delegate
                    {
                        if (need == -2) { Reply(id, false, why); return; } if (need < 0) { Reply(id, false, "AdeeboMeter's shell isn't ready yet - try again in a moment."); return; }
                        var args = new Dictionary<string, object>(a); args.Remove("\u0002yes");   /* only Run on the strip gives the yes, never the page */ args["\u0001say"] = (act ? "Run in the Terminal: " : "Send test traffic: ") + AppTools.ShellSay(cmd) + (over ? "  " + AppTools.TrafficWarning() : "");
                        if (act || over) AskFirst(id, "shell", args); else Go(id, "shell", args);
                    });
                }
                catch (InvalidOperationException) { }
            }, TaskCreationOptions.LongRunning);
        }
        int asking;   /* calls waiting for Run / Not now (the idle rest waits for them) */
        public bool Asking { get { return showing != null; } }
        internal void BenchAskFirst(string call) { AskFirst(-1.0, call, new Dictionary<string, object>()); }   /* the bench pictures the strip (id -1: no page waits for it) */
        internal void BenchAnswer(bool yes) { Answer(yes); }

        // ---------- the approval strip: one call at a time, Run held for a second (a click already on its way can't land on
        // it), Esc or 60 s is Not now. The page can't reach it: it's AdeeboMeter's own controls, outside the view.
        sealed class Waiting { public object Id; public string Call; public Dictionary<string, object> Args; public string Text; public Action<bool> Done; }   /* Text and Done: a yes asked for something else (another app's change) */
        readonly Queue<Waiting> waitingOk = new Queue<Waiting>(); Waiting showing; DateTime showingAt;
        Panel strip; Label stripText; Button stripRun, stripNo; readonly System.Windows.Forms.Timer stripTick = new System.Windows.Forms.Timer { Interval = 200 };
        void AskFirst(object id, string call, Dictionary<string, object> cargs)
        {
            waitingOk.Enqueue(new Waiting { Id = id, Call = call, Args = cargs }); asking++;
            if (showing == null) NextApproval();
        }
        void NextApproval()
        {
            if (waitingOk.Count == 0) { showing = null; stripTick.Stop(); if (strip != null) strip.Visible = false; if (view != null) { view.BottomInset = 0; view.Resize(); } return; }
            showing = waitingOk.Dequeue(); showingAt = DateTime.UtcNow;
            if (strip == null) MakeStrip();
            stripText.Text = (showing.Text ?? What(showing.Call, showing.Args)) + (waitingOk.Count > 0 ? "  (" + waitingOk.Count + " more after this)" : "");
            stripRun.Enabled = false; strip.Visible = true; strip.BringToFront();
            if (view != null) { view.BottomInset = strip.Height; view.Resize(); }
            stripNo.Focus(); stripTick.Start();
            Program.Log("ask: asking before " + showing.Call);
        }
        void Answer(bool yes)
        {
            var w = showing; if (w == null) return;
            showing = null; stripTick.Stop(); asking--;
            Program.Log("ask: " + w.Call + (yes ? " allowed" : " not now"));
            bool bench = w.Id is double && (double)w.Id == -1;   /* the bench's picture of the strip: nothing waits */
            if (bench) { } else if (w.Done != null) w.Done(yes); else if (yes) { if (w.Call == "shell") w.Args["\u0002yes"] = true; Go(w.Id, w.Call, w.Args); } else Reply(w.Id, false, "Okay, not now.");
            NextApproval();
        }
        void MakeStrip()
        {
            float sc = DeviceDpi / 96f; int pad = (int)(14 * sc);
            strip = new Panel { Dock = DockStyle.Bottom, Height = (int)(104 * sc), BackColor = Theme.Card, Visible = false };
            strip.Paint += (o, e) => { using (var p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 0, 0, strip.Width, 0); };
            var head = new Label { Text = L.T("Ask wants to:"), Font = Draw.fBody, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(pad, (int)(10 * sc)), BackColor = Color.Transparent };
            stripText = new Label { Font = Draw.fBody, ForeColor = Theme.Ink, AutoSize = false, Location = new Point(pad, (int)(32 * sc)), BackColor = Color.Transparent, AutoEllipsis = true };
            stripRun = new Button { Text = L.T("Run"), FlatStyle = FlatStyle.Flat, BackColor = Theme.Blue, ForeColor = Theme.OnBlue, Font = Draw.fBodyB, Size = new Size((int)(96 * sc), (int)(32 * sc)), UseVisualStyleBackColor = false };
            stripNo = new Button { Text = L.T("Not now"), FlatStyle = FlatStyle.Flat, BackColor = Theme.Soft, ForeColor = Theme.Ink, Font = Draw.fBody, Size = new Size((int)(96 * sc), (int)(32 * sc)), UseVisualStyleBackColor = false };
            stripRun.FlatAppearance.BorderSize = 0; stripNo.FlatAppearance.BorderColor = Theme.Line;
            /* the app's own pills (the page's buttons are rounded too): blue Run, outlined Not now, no bold */
            stripRun.Font = Draw.fBody; stripRun.Cursor = stripNo.Cursor = Cursors.Hand;
            stripRun.Paint += (o, e) => Kit.PaintPill(stripRun, e.Graphics, true); stripNo.Paint += (o, e) => Kit.PaintPill(stripNo, e.Graphics, false);
            foreach (var b in new[] { stripRun, stripNo }) { var bb = b; bb.MouseEnter += delegate { bb.Invalidate(); }; bb.MouseLeave += delegate { bb.Invalidate(); }; bb.EnabledChanged += delegate { bb.Invalidate(); }; }
            stripRun.Click += (o, e) => Answer(true); stripNo.Click += (o, e) => Answer(false);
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
                Cfg.Save();
                Reply(id, true, new Dictionary<string, object> { { "done", (call == "persona" ? "Now talking as " + Lines.PersonaName(v) : "Mood: " + Lines.MoodName(v)) + "." }, { "line", Lines.Line("app.open", null) } });
                return;
            }
            if (call == "shell") { bool yes = cargs.ContainsKey("\u0002yes"); Off(id, () => { var j = AppTools.ShellForAsk(cargs, yes); return new Dictionary<string, object> { { "ok", true }, { "text", j } }; }); return; }
            var m = M;
            Off(id, () => { var r = AppTools.RunForAsk(call, cargs, m); return new Dictionary<string, object> { { "ok", r.Item1 }, { "text", r.Item2 } }; });
        }
        // the bench runs only the calls a person would be asked about anyway, and its report says it answered Yes for them
        bool BenchMayRun(string call) { return call == "whats_wrong" || call == "where_is_the_break"; }
        static string What(string call, Dictionary<string, object> a)
        {
            switch (call)
            {
                case "shell": return S(a, "\u0001say");
                case "whats_wrong": return "Run What's wrong? - up to 30 s, it sends test packets to your router and the internet.";
                case "where_is_the_break": return "Run Where's the break? - up to 30 s, it sends test packets step by step.";
                case "check_destination": return "Check " + S(a, "target") + " end to end - it connects to that server.";
                case "run_check": return "Run the " + S(a, "id") + " check - it may send test packets.";
                case "flush_dns": return "Empty Windows' name cache (flush DNS).";
                case "pin_destination": return "Watch " + S(a, "target") + " in the background.";
                case "unpin_destination": return "Stop watching " + S(a, "target") + ".";
                case "persona": return "Talk as " + Lines.PersonaName(S(a, "id")) + " from now on.";
                case "mood": return "Change the mood to " + Lines.MoodName(S(a, "id")) + ".";
                case "run_checkup": return "Run the " + S(a, "id") + " checkup - it sends test packets.";
                case "clean_temp": return "Clean Windows' temporary files.";
                case "restart_explorer": return "Restart Explorer (the taskbar and folders blink once).";
                case "reset_store": return "Reset the Microsoft Store's cache.";
            }
            return call;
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
                try { var f = AppTools.CheckList; l = f != null ? f() : null; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ask: checks list - " + e.Message); }
                if (l != null && l.Count > 0)
                    try { File.WriteAllText(ChecksFile, Json.Write(new Dictionary<string, object> { { "build", BuildStamp }, { "checks", l } })); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            }
            Program.Log("ask: checks list " + (fromDisk ? "from disk" : "read") + " in " + sw.ElapsedMilliseconds + " ms (" + (l == null ? 0 : l.Count) + ")");
            if (l != null && l.Count > 0) checksKept = l;
            return l ?? new List<object>();
        }

        /* the problems AdeeboMeter knows (knowledge/ask.txt: "== id", then the questions people type about it), as MindBot's
           Host.problems: its complaint check and its problem match use the app's own examples (pilot 2: "is my wifi bad" was
           answered from a remembered sentence, because MindBot didn't know it was a complaint) */
        static List<object> Problems()
        {
            var l = new List<object>(); List<object> ex = null;
            foreach (var raw in (Knowledge.RawText("ask") ?? "").Split('\n'))
            {
                string t = raw.Trim(); if (t == "" || t[0] == '#' || t[0] == '~') continue;
                if (t.StartsWith("== ", StringComparison.Ordinal)) { ex = new List<object>(); l.Add(new Dictionary<string, object> { { "id", t.Substring(3).Trim() }, { "examples", ex } }); continue; }
                if (ex != null && ex.Count < 40) ex.Add(t);
            }
            return l;
        }

        /* the checkups (knowledge/checkups.txt: id | title | icon | what it looks at | seconds | ask | steps), for Ask's map and
           its run_checkup offers */
        static List<object> Checkups()
        {
            var l = new List<object>();
            foreach (var raw in (Knowledge.RawText("checkups") ?? "").Split('\n'))
            {
                string t = raw.Trim(); if (t == "" || t[0] == '#') continue;
                var c = t.Split('|').Select(x => x.Trim()).ToArray(); if (c.Length < 7) continue;
                l.Add(new Dictionary<string, object> { { "id", c[0] }, { "title", c[1] }, { "what", "Looks at " + c[3] + ", about " + c[4] + " s, with one verdict at the end." }, { "ask", c[5] == "-" ? "" : c[5] } });
            }
            return l;
        }

        static Dictionary<string, object> TopicOf(Knowledge.Rec r)
        {
            var d = new Dictionary<string, object> { { "id", r.Id }, { "names", r["names"].Split('|').Select(x => x.Trim()).Where(x => x != "").Select(x => (object)x).ToList() } };
            foreach (var f in new[] { "words", "what", "how", "where", "open", "reads" }) if (r[f].Trim() != "") d[f] = f == "words" ? (object)r[f].Split(' ').Where(x => x != "").Select(x => (object)x).ToList() : r[f].Trim();
            return d;
        }

        /* "what is jitter", "what is svchost", "what does DHCP mean": the app's own glossary (terms.txt), its notes on Windows'
           programs (processes.txt) and its Learn topics (learn.txt), by the longest name of one said whole in the question.
           Null data when none is named. Nothing is sent. */
        static object Know(string q)
        {
            string t = " " + System.Text.RegularExpressions.Regex.Replace((q ?? "").ToLowerInvariant(), @"[?!.,""():]|'s\b", " ") + " ";
            t = System.Text.RegularExpressions.Regex.Replace(t, @"\s+", " ");
            string best = null, from = null; Explain.Entry be = null; Knowledge.Rec bl = null; int bestLen = 0;
            Action<string, string, Explain.Entry, Knowledge.Rec> consider = (name, src, e, l) =>
            {
                string n = (name ?? "").Trim().ToLowerInvariant(); if (n.Length < 2 || n.Length <= bestLen) return;
                if (n.Length < 3 && !System.Text.RegularExpressions.Regex.IsMatch(n, "^[a-z0-9]+$")) return;
                if (t.IndexOf(" " + n + " ", StringComparison.Ordinal) < 0) return;
                best = name.Trim(); from = src; be = e; bl = l; bestLen = n.Length;
            };
            foreach (var pack in new[] { "processes", "terms" })
                foreach (var kv in Knowledge.Guide(pack))
                {
                    string key = kv.Key; int dot = key.IndexOf('.');
                    if (pack == "terms" && dot > 0 && dot < 8) key = key.Substring(dot + 1);   /* "tb.dig", "path.Wi-Fi": the name after the part's mark */
                    consider(key, pack, kv.Value, null); consider(kv.Value.Friendly, pack, kv.Value, null);
                }
            foreach (var r in Knowledge.Learn()) { foreach (var k in r.Keys) if (!k.StartsWith("use-", StringComparison.Ordinal)) consider(k.Replace('-', ' '), "learn", null, r); consider(r["title"], "learn", null, r); }
            if (best == null) return new Dictionary<string, object> { { "found", false } };
            var lines = new List<object>();
            if (be != null)
            {
                string name = be.Friendly != "" && !string.Equals(be.Friendly, best, StringComparison.OrdinalIgnoreCase) ? best + " (" + be.Friendly + ")" : best;
                lines.Add(name + ": " + (be.What != "" ? be.What : be.Tag));
                if (be.How != "") lines.Add(be.How); if (be.Why != "") lines.Add(be.Why);
            }
            else
            {
                lines.Add(bl["title"] + ": " + (bl["line"] != "" ? bl["line"] : bl["tag"]));
                if (bl["breaks"] != "") lines.Add(bl["breaks"]);
            }
            return new Dictionary<string, object> { { "found", true }, { "name", best }, { "from", from }, { "lines", lines } };
        }

        internal static string ForPeople(string what)
        {
            string t = System.Text.RegularExpressions.Regex.Replace(what ?? "", @"^ACTS:\s*", "");
            t = System.Text.RegularExpressions.Regex.Replace(t, @"\s*(Input:.*?(\.(?=\s+[A-Z])|$)|The user may be asked[^.]*\.|Needs no admin\.)", "");   /* an "Input:" sentence ends at a full stop before a capital ("e.g. github.com" is inside it) */
            t = t.Trim(); return t.Length > 0 ? char.ToUpperInvariant(t[0]) + t.Substring(1) : t;
        }

        // ---------- what MindBot is given: AdeeboMeter's own registry, nothing written for it
        Dictionary<string, object> Registry()
        {
            var pages = new List<object>();
            /* what the app says of itself for Ask (knowledge/ask-app.txt): each page's what, how and where, and the how-tos,
               settings, levels and the things it doesn't do, each with the page it opens */
            var topics = new List<object>(); var pageKnow = new Dictionary<string, Knowledge.Rec>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Knowledge.Parse(Knowledge.RawText("ask-app") ?? ""))
            {
                if (r.Id.StartsWith("page.", StringComparison.Ordinal)) { pageKnow[r.Id.Substring(5)] = r; if (r.Id != "page.settings") continue; }
                topics.Add(TopicOf(r));
            }
            foreach (var p in FullView.PageNames())
            {
                var d = new Dictionary<string, object> { { "id", p.Key }, { "names", p.Value.Select(x => (object)x).ToList() } };
                Knowledge.Rec k; if (pageKnow.TryGetValue(p.Key, out k)) { var t = TopicOf(k); foreach (var kv in t) if (kv.Key != "id" && kv.Key != "names") d[kv.Key] = kv.Value; d["open"] = p.Key; var more = (List<object>)t["names"]; foreach (var n in more) if (!((List<object>)d["names"]).Contains(n)) ((List<object>)d["names"]).Add(n); }
                pages.Add(d);
            }
            var checks = checksKept;   /* only when already read this run: reading it makes the hidden Toolbox view (about 0.3 s on the window thread), so the page asks for it after it is ready ("checks") */
            /* a call as a person reads it: its title, and what it does without the parts written for an AI agent ("ACTS:",
               "Input: ...", "The user may be asked ...") - the chat answers "how do I ..." from this (pilot 2: the agent's text was said) */
            var calls = AppTools.Tools.Select(x => (object)new Dictionary<string, object> { { "name", x[0] }, { "title", AppTools.TitleOf(x[0]) }, { "what", ForPeople(x[1]) }, { "how", AppTools.HowOf(x[0]) }, { "level", double.Parse(x[3], CultureInfo.InvariantCulture) } }).ToList();
            var personas = Lines.Personas.Select(x => (object)new Dictionary<string, object> { { "id", x[0] }, { "name", x[1] } }).ToList();
            var moods = Lines.Moods.Select((x, i) => (object)new Dictionary<string, object> { { "id", x }, { "name", Lines.MoodNames[i] } }).ToList();
            Func<Color, string> hex = c => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            return new Dictionary<string, object> {
                { "about", "Ask: the chat inside AdeeboMeter. It reads your network and PC numbers and runs AdeeboMeter's checks when you say so." },
                { "help", "Ask what's wrong (slow internet, Wi-Fi drops, a slow PC, game lag, call quality), ask what a page or check does, or say \"run a speed test\". I only understand English." },
                { "pages", pages }, { "checks", checks ?? new List<object>() }, { "calls", calls }, { "personas", personas }, { "moods", moods },
                { "problems", Problems() }, { "topics", topics }, { "checkups", Checkups() }, { "version", Program.Version }, { "greeting", Lines.Line("app.open", null) }, { "persona", Lines.Who() }, { "bench", Bench },
                { "colors", new Dictionary<string, object> { { "bg", hex(Theme.Bg) }, { "card", hex(Theme.Card) }, { "ink", hex(Theme.Ink) }, { "muted", hex(Theme.Muted) }, { "line", hex(Theme.Line) }, { "blue", hex(Theme.Blue) }, { "soft", hex(Theme.Soft) }, { "green", hex(Theme.Green) }, { "amber", hex(Theme.Amber) }, { "red", hex(Theme.Red) }, { "onblue", hex(Theme.OnBlue) } } },
                { "dark", Theme.Dark }, { "font", Cfg.TextFont } };
        }

        // ---------- the machine, for MindBot's host.environment (its Machine shape)
        [StructLayout(LayoutKind.Sequential)] struct MEMSTAT { public uint Len, Load; public ulong Total, Avail, PageTotal, PageAvail, VirtTotal, VirtAvail, ExtAvail; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMSTAT s);
        static object Machine()
        {
            var ms = new MEMSTAT { Len = (uint)Marshal.SizeOf(typeof(MEMSTAT)) }; GlobalMemoryStatusEx(ref ms);
            var procs = new List<object>();
            foreach (var p in Process.GetProcesses().Select(p => { long ws = 0; try { ws = p.WorkingSet64; } catch (Exception e) { if (e is OutOfMemoryException) throw; } return new { p, ws }; }).OrderByDescending(x => x.ws).Take(8))
            { procs.Add(new Dictionary<string, object> { { "name", p.p.ProcessName }, { "pid", (double)p.p.Id }, { "mem", (double)p.ws } }); }
            var disks = new List<object>();
            foreach (var d in DriveInfo.GetDrives()) { try { if (d.DriveType == DriveType.Fixed && d.IsReady) disks.Add(new Dictionary<string, object> { { "path", d.Name }, { "total", (double)d.TotalSize }, { "free", (double)d.AvailableFreeSpace } }); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            return new Dictionary<string, object> {
                { "os", "Windows" }, { "version", FullView.WinVer() }, { "arch", Environment.Is64BitOperatingSystem ? "x64" : "x86" }, { "cpus", (double)Environment.ProcessorCount },
                { "memTotal", (double)ms.Total }, { "memFree", (double)ms.Avail }, { "uptime", Environment.TickCount / 1000.0 },
                { "processes", procs }, { "disks", disks } };
        }

        // ---------- MindBot's measure hook (B1, fixed in MindBot): a problem or "what's wrong" question, read by AdeeboMeter's own Ask
        // and answered from the live numbers (nothing is sent); the deeper check is offered, and needs the user's OK
        internal static string VoiceKey(string intent, AdeeboMeter.Ask.Reply r, int drops, bool offline)
        {
            if (offline) return "net.none";
            if (r.Lv == 0) return "all.good";
            if (intent == "pc" || r.Sub.StartsWith("The network is fine; the processor", StringComparison.Ordinal)) return "pc.busy";
            if (intent == "drops" && drops > 0) return "wifi.drops";
            return r.Title.StartsWith("The delay starts past your router", StringComparison.Ordinal) ? "inet.slow" : null;
        }
        Dictionary<string, object> Diagnose(string q)
        {
            var g = AdeeboMeter.Ask.Understand(q);
            if (!g.Sure) return new Dictionary<string, object> { { "sure", false }, { "intent", g.Intent }, { "score", g.Score } };
            double ug, un; Baseline.Usual(Brain.NetKey, out ug, out un);
            int drops = M.Events.Recent(400).Count(e => e.Kind == "inet" && e.Lv == 2 && e.T.Date == DateTime.Today);
            var r = AdeeboMeter.Ask.Answer(g.Intent, M.Latest, ug, un, drops);
            var lines = new List<object>();
            /* the voice line says what the answer found, never more: "the provider dawdles" only when the delay starts past the
               router, "thy PC labours" when the processor is the cause (13 Dec pilot: a busy PC got the provider line) */
            var s0 = M.Latest; string key = VoiceKey(g.Intent, r, drops, s0 != null && s0.Offline);
            string kv = key == "wifi.drops" ? drops.ToString(CultureInfo.InvariantCulture) : key == "pc.busy" && s0 != null && !double.IsNaN(s0.Cpu) ? s0.Cpu.ToString("0", CultureInfo.InvariantCulture) + "%" : null;
            string voice = key != null ? Lines.Line(key, kv) : "";   /* the lead: the chat shows it inline, before the title */
            lines.Add(r.Title); if (r.Sub != "") lines.Add(r.Sub);
            /* the readings go as MindBot's measured facts (name, value, usual, level): its screen shows them as rows and its
               plain text (an AI agent's answer) says each as "name: value (usual ...)" */
            var facts = new List<object>();
            foreach (var f in r.Facts)
            {
                string usual = f.Usual.StartsWith("usual ", StringComparison.OrdinalIgnoreCase) ? f.Usual.Substring(6) : f.Usual;
                facts.Add(new Dictionary<string, object> { { "name", f.Name }, { "value", f.Value }, { "usual", usual }, { "level", f.Lv == 2 ? "bad" : f.Lv == 1 ? "warn" : f.Lv == 0 ? "fine" : "unknown" }, { "icon", f.Icon } });
            }
            if (g.Intent == "disk")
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
            string call = g.Intent == "pc" || g.Intent == "disk" ? "pc_report" : "whats_wrong";
            return new Dictionary<string, object> { { "sure", true }, { "intent", g.Intent }, { "level", (double)r.Lv }, { "lead", voice ?? "" }, { "lines", lines }, { "facts", facts },
                { "offer", new Dictionary<string, object> { { "call", call }, { "label", call == "pc_report" ? "Check this PC (up to 30 s)" : "Run What's wrong? (up to 30 s)" }, { "reads", LevelOf(call) < 3 } } } };   /* reads: it only looks at this PC (level 1), so it runs on a press with no yes; level 2 sends test traffic and AdeeboMeter asks first */
        }

        /* "what is my ip", "my router's address", "which dns am I using", "my wifi link speed": read from the live sampler, nothing
           sent. The public address is not looked up here: that asks an outside server, so the chat says where to see it. */
        internal static List<string> NetFacts(string q, string ip, string gw, string dns, string kind, string adapter, string ssid, int sig, int rate, string link)
        {
            var l = new List<string>(); string t = " " + (q ?? "").ToLowerInvariant() + " ";
            Func<string, bool> has = p => System.Text.RegularExpressions.Regex.IsMatch(t, p);
            bool wifi = kind == "Wi-Fi", pub = has(@"\b(public|external|outside|wan|internet)\s+(ip|address)\b|\bip\b.{0,20}\b(the internet|outside|public)\b|\bwhat ?is ?my ?ip\b.{0,5}\b(online|from outside)\b");
            if (pub) l.Add("Your public address isn't looked up from the chat: that asks an outside server. My ISP report shows it, and you can leave it out when you share the report.");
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
            if (has(@"\b(which|what)\s+(wi-?fi|wifi|network)\s+(am i|is this|is my pc|is this pc)\b|\b(wi-?fi|wifi|network)\s+name\b|\bssid\b"))
                l.Add(wifi ? (ssid != "" ? "Connected to Wi-Fi \"" + ssid + "\"." : "Windows hides the Wi-Fi name while location is off.") : "This PC is on " + (kind != "" ? kind : "a cable") + (adapter != "" ? " (" + adapter + ")" : "") + ", not Wi-Fi.");
            return l;
        }

        Dictionary<string, object> NetFactsNow(string q)
        {
            string ip, gw, dns, kind, ad, ssid, link; int sig, rate;
            lock (M.L) { ip = M.LocalIp; gw = M.Gateway != "" ? M.Gateway : M.Gateway6; dns = M.DnsServer; kind = M.AdapterKind; ad = M.Adapter; ssid = M.Ssid; sig = M.WifiSignal; rate = M.RxRate; link = M.LinkSpeed; }
            var l = NetFacts(q, ip ?? "", gw ?? "", dns ?? "", kind ?? "", ad ?? "", ssid ?? "", sig, rate, link ?? "");
            return new Dictionary<string, object> { { "lines", l.Cast<object>().ToList() } };
        }
    }
}
