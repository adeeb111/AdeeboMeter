// Ask pilot (12 Dec 2026): a small phone-like window running MindBot in WebView2 (ask/index.html).
// Nothing starts until the window opens; closing it closes the view and lets the runtime go (no hidden engine).
// The bridge is narrow: the page sends named calls, C# answers. MindBot never gets a shell, files or the network.
// A call that sends packets or changes something (Mcp.Tools level 2 or 3, a persona or mood) needs the user's OK:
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
    sealed class AskWindow : Form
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
            var w = Current; if (w != null) { w.Activate(); return w; }
            w = new AskWindow(m); open = w; w.Show(); return w;
        }

        AskWindow(Monitor m)
        {
            M = m;
            Text = "Ask"; Icon = Theme.MakeIcon(32); ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual; FormBorderStyle = FormBorderStyle.Sizable; MinimizeBox = true; MaximizeBox = false;
            float sc = DeviceDpi / 96f; ClientSize = new Size((int)(380 * sc), (int)(640 * sc)); MinimumSize = new Size((int)(320 * sc), (int)(420 * sc));
            var wa = Screen.PrimaryScreen.WorkingArea; Location = new Point(wa.Right - Width - (int)(24 * sc), wa.Bottom - Height - (int)(24 * sc));
            BackColor = Theme.Bg;
        }

        public static string Folder { get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath) ?? ".", "ask"); } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!File.Exists(Path.Combine(Folder, "index.html"))) { fail = "The Ask files aren't next to AdeeboMeter.exe (the ask folder)."; Invalidate(); return; }
            view = new WebView2Host(Handle, Folder, "index.html");
            view.Message = OnMessage;
            view.Failed = why => { fail = why; Invalidate(); };
            string data = Path.Combine(Program.DataDir, "ask-webview");
            try { Directory.CreateDirectory(data); } catch (Exception x) { if (!(x is IOException || x is UnauthorizedAccessException)) throw; }
            var sw = Stopwatch.StartNew(); view.Start(data); Program.Log("ask open: Start " + sw.ElapsedMilliseconds + " ms, window shown " + Since.ElapsedMilliseconds + " ms after it was made");
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); if (view != null) view.Resize(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (fail == null) return;   /* the view covers the window; this only shows when it couldn't start */
            TextRenderer.DrawText(e.Graphics, fail, Draw.fBody, Rectangle.Inflate(ClientRectangle, -20, -20), Theme.Ink, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
        public int Blocked { get { return view == null ? 0 : view.Blocked; } }
        public string BlockedHosts { get { if (view == null) return ""; lock (view.BlockedHosts) return string.Join(", ", view.BlockedHosts); } }
        public uint BrowserPid { get { return view == null ? 0 : view.BrowserPid; } }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (open == this) open = null;
            var v = view; view = null;
            if (v != null)
            {
                v.Dispose();
                // the runtime may still call a handler for a moment while it shuts down: their memory goes 30 s later
                var t = new Timer { Interval = 30000 }; t.Tick += delegate { t.Stop(); t.Dispose(); v.FreeHandlers(); }; t.Start();
            }
        }

        // ---------------------------------------------------------------- the bridge
        public void Post(Dictionary<string, object> m) { var v = view; if (v != null && !IsDisposed) v.Post(Json.Write(m)); }
        void Reply(object id, bool ok, object data) { Post(new Dictionary<string, object> { { "t", "reply" }, { "id", id }, { "ok", ok }, { "data", data } }); }

        readonly Dictionary<string, string> pending = new Dictionary<string, string>();   /* one-time code -> the exact call it allows */
        readonly Random rnd = new Random();

        void OnMessage(string raw)
        {
            if (raw == null || raw.Length > 20000) return;
            var m = Json.ParseWhole(raw) as Dictionary<string, object>; if (m == null) return;
            string t = S(m, "t");
            if (t == "ready") { object ms; ReadyMs = Since.Elapsed.TotalMilliseconds; if (m.TryGetValue("ms", out ms) && ms is double) Program.Log("ask: page ready in " + ((double)ms).ToString("0", CultureInfo.InvariantCulture) + " ms"); }
            var fp = FromPage; if (fp != null && t != "call") fp(m);
            if (t != "call") return;
            object id; m.TryGetValue("id", out id);
            string name = S(m, "name"); object ao; var args = m.TryGetValue("args", out ao) ? ao as Dictionary<string, object> : null; if (args == null) args = new Dictionary<string, object>();
            switch (name)
            {
                case "registry": Off(id, () => Registry()); return;
                case "checks": Off(id, () => Checks()); return;   /* off this thread: the checks list asks the window thread itself */
                case "environment": Off(id, () => Machine()); return;
                case "diagnose": Reply(id, true, Diagnose(S(args, "text"))); return;   /* TEMP (MINDBOT-BUGS B1) */
                case "line": { string l = Lines.Line(S(args, "key"), S(args, "v") == "" ? null : S(args, "v")); Reply(id, l != "", l); return; }
                case "run": Run(id, args); return;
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
            var d = Mcp.Tools.FirstOrDefault(x => x[0] == call); return d == null ? -1 : int.Parse(d[3], CultureInfo.InvariantCulture);
        }
        static string Key(string call, Dictionary<string, object> a) { var c = new Dictionary<string, object>(a); c.Remove("nonce"); return call + "|" + Json.Write(c); }

        void Run(object id, Dictionary<string, object> a)
        {
            string call = S(a, "call"); int lv = LevelOf(call);
            if (lv < 0) { Reply(id, false, "Unknown call: " + call); return; }
            var cargs = a.ContainsKey("args") ? a["args"] as Dictionary<string, object> ?? new Dictionary<string, object>() : new Dictionary<string, object>();
            if (lv >= 2)
            {
                string key = Key(call, cargs), nonce = S(a, "nonce"), want;
                bool okd = nonce != "" && pending.TryGetValue(nonce, out want) && want == key;
                if (okd) pending.Remove(nonce);
                else if (!Bench || !BenchMayRun(call))
                {
                    string code = rnd.Next(100000000, 999999999).ToString(CultureInfo.InvariantCulture) + rnd.Next(1000, 9999).ToString(CultureInfo.InvariantCulture);
                    if (pending.Count > 20) pending.Clear(); pending[code] = key;
                    Reply(id, true, new Dictionary<string, object> { { "needOk", true }, { "nonce", code }, { "what", What(call, cargs) }, { "level", (double)lv } });
                    return;
                }
            }
            if (call == "persona" || call == "mood")
            {
                string v = S(cargs, "id"); bool ok = call == "persona" ? Lines.PersonaKnown(v) : Array.IndexOf(Lines.Moods, v) >= 0;
                if (!ok) { Reply(id, false, "Not a " + call + ": " + v); return; }
                if (call == "persona") Lines.Persona = v; else Lines.Mood = v;
                Cfg.Save();
                Reply(id, true, new Dictionary<string, object> { { "done", (call == "persona" ? "Now talking as " + Lines.PersonaName(v) : "Mood: " + Lines.MoodName(v)) + "." }, { "line", Lines.Line("app.open", null) } });
                return;
            }
            var m = M;
            Off(id, () => { var r = Mcp.RunForAsk(call, cargs, m); return new Dictionary<string, object> { { "ok", r.Item1 }, { "text", r.Item2 } }; });
        }
        // the bench runs only the calls a person would be asked about anyway, and its report says it answered Yes for them
        bool BenchMayRun(string call) { return call == "whats_wrong" || call == "where_is_the_break"; }
        static string What(string call, Dictionary<string, object> a)
        {
            switch (call)
            {
                case "whats_wrong": return "Run What's wrong? - up to 30 s, it sends test packets to your router and the internet.";
                case "where_is_the_break": return "Run Where's the break? - up to 30 s, it sends test packets step by step.";
                case "check_destination": return "Check " + S(a, "target") + " end to end - it connects to that server.";
                case "run_check": return "Run the " + S(a, "id") + " check - it may send test packets.";
                case "flush_dns": return "Empty Windows' name cache (flush DNS).";
                case "pin_destination": return "Watch " + S(a, "target") + " in the background.";
                case "unpin_destination": return "Stop watching " + S(a, "target") + ".";
                case "persona": return "Talk as " + Lines.PersonaName(S(a, "id")) + " from now on.";
                case "mood": return "Change the mood to " + Lines.MoodName(S(a, "id")) + ".";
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
                { "pages", pages }, { "checks", checks ?? new List<object>() }, { "calls", calls }, { "personas", personas }, { "moods", moods },
                { "greeting", Lines.Line("app.open", null) }, { "persona", Lines.Who() }, { "bench", Bench },
                { "colors", new Dictionary<string, object> { { "bg", hex(Theme.Bg) }, { "card", hex(Theme.Card) }, { "ink", hex(Theme.Ink) }, { "muted", hex(Theme.Muted) }, { "line", hex(Theme.Line) }, { "blue", hex(Theme.Blue) }, { "soft", hex(Theme.Soft) } } } };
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
                { "os", "Windows" }, { "version", Environment.OSVersion.Version.ToString() }, { "arch", Environment.Is64BitOperatingSystem ? "x64" : "x86" }, { "cpus", (double)Environment.ProcessorCount },
                { "memTotal", (double)ms.Total }, { "memFree", (double)ms.Avail }, { "uptime", Environment.TickCount / 1000.0 },
                { "processes", procs }, { "disks", disks } };
        }

        // ---------- TEMP (MINDBOT-BUGS B1): a "what's wrong" question MindBot couldn't place, read by AdeeboMeter's own Ask
        // and answered from the live numbers (nothing is sent); the deeper check is offered, and needs the user's OK
        Dictionary<string, object> Diagnose(string q)
        {
            var g = AdeeboMeter.Ask.Understand(q);
            if (!g.Sure) return new Dictionary<string, object> { { "sure", false }, { "intent", g.Intent }, { "score", g.Score } };
            double ug, un; Baseline.Usual(Brain.NetKey, out ug, out un);
            int drops = M.Events.Recent(400).Count(e => e.Kind == "inet" && e.Lv == 2 && e.T.Date == DateTime.Today);
            var r = AdeeboMeter.Ask.Answer(g.Intent, M.Latest, ug, un, drops);
            var lines = new List<object>();
            string key = r.Lv == 0 ? "all.good" : g.Intent == "pc" ? "pc.busy" : g.Intent == "drops" && drops > 0 ? "wifi.drops" : (g.Intent == "slow" || g.Intent == "buffer" || g.Intent == "game") && r.Lv >= 1 ? "inet.slow" : null;
            var s0 = M.Latest; if (s0 != null && s0.Offline) key = "net.none";
            if (key != null) { string lead = Lines.Line(key, key == "wifi.drops" ? drops.ToString(CultureInfo.InvariantCulture) : null); if (lead != "") lines.Add(lead); }
            lines.Add(r.Title); if (r.Sub != "") lines.Add(r.Sub);
            foreach (var f in r.Facts) lines.Add(f.Name + ": " + f.Value + (f.Usual != "" ? " (" + f.Usual + ")" : ""));
            string call = g.Intent == "pc" ? "pc_report" : "whats_wrong";
            return new Dictionary<string, object> { { "sure", true }, { "intent", g.Intent }, { "level", (double)r.Lv }, { "lines", lines },
                { "offer", new Dictionary<string, object> { { "call", call }, { "label", call == "pc_report" ? "Check this PC (up to 30 s)" : "Run What's wrong? (up to 30 s)" } } } };
        }
    }
}
