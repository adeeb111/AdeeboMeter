using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    /* AppDoor (MindBot's appdoor/native, appdoor.dll beside the exe): the one door for AI agents, on this PC and remote ones
       (Adeeb's decision, 21 December 2026). AppDoor carries the connection, the settings, the one yes card, Windows Hello,
       the remote controllers and the record. What agents may do comes from MindBot (mindbot/agents in the Ask page):
       abilitiesOf makes the manifest from the shell's catalog (a look P0, test traffic P1, an act P2 with AppDoor's yes
       card; ask, status and investigate; "shell": true, so AppDoor offers appdoor_shell over the same commands), and
       agentCalls answers each call AppDoor lets through. No second yes: an act's line runs here only inside the call of
       that act's own ability, after AppDoor asked the person.

         agent --stdio--> AdeeboMeter.exe --mcp (AppDoor's helper) --> AppDoor in the app --> Work --> Ask page (agentCalls)
                                                                                                  <-- agent_shell (one line) */
    static class AppDoorHost
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string path);
        const string AppId = "adeebometer";
        const int CallMs = 16 * 60000;
        static AppDoorSdk.Door door; static readonly object k = new object();
        static string why = "", openKey = "";
        static Dictionary<string, string[]> caps = new Dictionary<string, string[]>(StringComparer.Ordinal);   /* id -> level, its shell command */

        static string DllPath { get { return Path.Combine(Program.Dir ?? "", "appdoor.dll"); } }
        static string SettingsFile { get { return Path.Combine(Program.DataDir, "appdoor-settings.json"); } }
        static string ManifestFile { get { return Path.Combine(Program.DataDir, "appdoor-manifest.json"); } }
        /* the program loads DLLs from System32 only (Program.Main): appdoor.dll is loaded by its whole path first, so the binding finds it */
        static bool Load() { return File.Exists(DllPath) && LoadLibraryW(DllPath) != IntPtr.Zero; }

        /* AdeeboMeter.exe --mcp (an agent on this PC) or --mcp --remote (a remote controller's connection, marked remote by
           AppDoor's helper before its first message, so it can never pass for an agent on this PC) */
        internal static int Helper()
        {
            if (!Load()) { Console.Error.WriteLine("AdeeboMeter: AI agents need appdoor.dll beside AdeeboMeter.exe."); return 1; }
            return AppDoorSdk.Door.Helper(AppId, "AdeeboMeter");
        }

        // ---------- the manifest: made by the Ask page (abilitiesOf), kept here for the catalog it was made from
        /* the catalog and the version it belongs to: a manifest made from another one is made again */
        static string KeyNow()
        {
            string cat = Json.Write(AppTools.HostCatalog());
            using (var sha = SHA256.Create()) return Program.Version + ":" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(cat)), 0, 12).Replace("-", "");
        }
        /* in the running app, once the shell's catalog can be read: off thread. With no manifest for this catalog, the Ask
           page is opened hidden once to make it (it closes again after 3 quiet minutes). */
        internal static void Open()
        {
            if (!Load()) { why = "appdoor.dll isn't beside AdeeboMeter.exe"; return; }
            string key = KeyNow(), json = null;
            try
            {
                var kept = File.Exists(ManifestFile) ? Json.ParseWhole(File.ReadAllText(ManifestFile)) as Dictionary<string, object> : null; object kk, mm;
                if (kept != null && kept.TryGetValue("key", out kk) && (kk as string) == key && kept.TryGetValue("manifest", out mm) && mm is string) json = (string)mm;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("appdoor: the kept manifest - " + e.Message); }
            if (json != null) { OpenWith(json, key); return; }
            why = "the abilities are being made";
            var ui = uiCtx; var m = mon;
            if (ui != null && m != null) ui.Post(_ => { try { AskWindow.AgentIn(m, null); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("appdoor: " + e.Message); } }, null);
        }
        /* the page's manifest ('agents-manifest'): kept, and the door opened again when it changed */
        internal static void Manifest(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length > 4000000) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string key = KeyNow();
                    lock (k) if (door != null && openKey == key) return;
                    try { File.WriteAllText(ManifestFile, Json.Write(new Dictionary<string, object> { { "key", key }, { "manifest", json } })); }
                    catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("appdoor: the manifest wasn't kept - " + e.Message); }
                    if (Load()) OpenWith(json, key);
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("appdoor: " + e.Message); }
            });
        }
        static void OpenWith(string json, string key)
        {
            var map = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var man = Json.ParseWhole(json) as Dictionary<string, object>; object cl;
            if (man != null && man.TryGetValue("capabilities", out cl) && cl is List<object>)
                foreach (var c in ((List<object>)cl).OfType<Dictionary<string, object>>())
                {
                    object sh, nm; string name = c.TryGetValue("shell", out sh) && sh is Dictionary<string, object> && ((Dictionary<string, object>)sh).TryGetValue("name", out nm) ? Convert.ToString(nm, CultureInfo.InvariantCulture) : "";
                    map[Convert.ToString(c["id"], CultureInfo.InvariantCulture)] = new[] { Convert.ToString(c["level"], CultureInfo.InvariantCulture), name.ToLowerInvariant() };
                }
            /* AppDoor's yes card in AdeeboMeter's look as it is now: its palette's accent and its own light or dark */
            if (man != null) { man["brand"] = new Dictionary<string, object> { { "name", "AdeeboMeter" }, { "accent", "#" + (Theme.Blue.ToArgb() & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture) }, { "icon", "exe" }, { "theme", Theme.Dark ? "dark" : "light" } }; json = Json.Write(man); }
            lock (k)
            {
                try
                {
                    if (door != null) { door.Dispose(); door = null; }
                    bool first = !File.Exists(SettingsFile);
                    caps = map;
                    var d = AppDoorSdk.Door.OpenOn(json, SettingsFile, Work, delegate(string q) { return AppDoorSdk.Said.CantAsk; });
                    /* the first time: remote agents off, and when they are turned on, looks and test traffic only, no personal data */
                    if (first) d.Set("{\"remote\":{\"on\":false,\"max_level\":\"P1\",\"personal\":false}}");
                    door = d; openKey = key; why = ""; openedMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                    Program.Log("appdoor: open, " + map.Count + " abilities from MindBot (the shell's catalog)");
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; why = e.Message; Program.Log("appdoor: not open - " + e.Message); }
            }
            synced = -1;
        }
        // ---------- the AI page (FullView.AiDoor.cs): each agent connection, read only from AppDoor's own records - its history
        //            (every call and how it ended) and its jobs (asking now, how long the person was asked, how long it ran)
        static long openedMs;
        internal sealed class Conn { public string Name; public bool Asking; public int Calls, Refused, TimedOut; public long WaitMs, RanMs; }
        internal static List<Conn> Conns()
        {
            var by = new Dictionary<string, Conn>(StringComparer.Ordinal); AppDoorSdk.Door d; long since; lock (k) { d = door; since = openedMs; }
            if (d == null) return new List<Conn>();
            Func<string, Conn> of = n => { Conn c; if (!by.TryGetValue(n, out c)) by[n] = c = new Conn { Name = n }; return c; };
            Func<Dictionary<string, object>, string, string> S = (m, key) => { object v; return m.TryGetValue(key, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; };
            Func<Dictionary<string, object>, string, long> N = (m, key) => { object v; return m.TryGetValue(key, out v) && v is double ? (long)(double)v : -1; };
            var h = Json.ParseWhole(d.History) as List<object>;
            if (h != null) foreach (var e in h.OfType<Dictionary<string, object>>())
                {
                    string o = S(e, "outcome"), n = S(e, "client"); if (n == "") continue; var c = of(n); c.Calls++;
                    if (o == "timeout" || o == "APPROVAL_TIMEOUT" || o == "DEADLINE_EXCEEDED") c.TimedOut++;
                    else if (o != "REVOKED" && o.Length > 0 && o.All(ch => (ch >= 'A' && ch <= 'Z') || ch == '_')) c.Refused++;   /* a refusal is told by its code */
                }
            var j = Json.ParseWhole(d.Jobs) as List<object>;
            if (j != null) foreach (var e in j.OfType<Dictionary<string, object>>())
                {
                    if (N(e, "started_at") < since) continue;   /* the same span as the history: since the door opened */
                    string ctl = S(e, "controller"), n = ctl != "" ? ctl + " (remote)" : S(e, "client"); if (n == "") continue; var c = of(n);
                    object a; if (e.TryGetValue("asking", out a) && a is bool && (bool)a) c.Asking = true;
                    c.WaitMs += Math.Max(0, N(e, "waiting_for_yes_ms")); c.RanMs += Math.Max(0, N(e, "ran_ms"));
                }
            return by.Values.OrderByDescending(c => c.Asking).ThenByDescending(c => c.Calls).ToList();
        }
        internal static void Close() { lock (k) { if (door != null) door.Dispose(); door = null; } }

        // ---------- Settings > General > AI assistants (Off / Look / Act) is AppDoor's switch for agents on this PC
        static SynchronizationContext uiCtx; static volatile int synced = -1; internal static Monitor mon;
        /* every second from the app's tick (the window's thread) */
        internal static void Sync(Monitor m)
        {
            if (uiCtx == null) uiCtx = SynchronizationContext.Current; mon = m;
            int lv = Cfg.McpLevel; if (lv == synced || !Ready) return;
            synced = lv;
            /* (as mindbot/agents settingsFor: Look reads and measures, Act also changes with the yes card; remote agents keep
               their own switch, and are off with this one. Destinations: any public internet address, never this PC or its own
               network, a name checked by every address it resolves to (AppDoor's "public"; Adeeb, 21 Dec 2026) */
            string s = lv <= 0 ? "{\"on\":false,\"remote\":{\"on\":false}}" : "{\"on\":true,\"max_level\":\"" + (lv >= 3 ? "P2" : "P1") + "\",\"personal\":true,\"destinations\":[\"public\"],\"groups\":{\"*\":true},\"tools\":{\"*\":\"searchable\",\"ask\":\"featured\",\"status\":\"featured\",\"investigate\":\"featured\",\"list_files\":\"featured\"}}";
            string e = Set(s); if (e != null) Program.Log("appdoor: settings - " + e);
        }

        // ---------- one call AppDoor let through: to the Ask page's agentCalls, its answer back
        sealed class Pending { public long Id; public string Tool, Level, Command; public AppDoorSdk.Door.Call C; public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false); public bool Ok; public string Result; public volatile bool Gone; }
        static readonly Dictionary<long, Pending> pending = new Dictionary<long, Pending>();
        static long nextId;
        static string Work(AppDoorSdk.Door.Call c)
        {
            string tool = c.Tool; int hash = tool.IndexOf('#'); if (hash >= 0) tool = tool.Substring(0, hash);
            string[] cap; Dictionary<string, string[]> cs; lock (k) cs = caps;
            if (!cs.TryGetValue(tool, out cap)) throw new InvalidOperationException("AdeeboMeter has no such ability.");
            var args = (Json.ParseWhole(string.IsNullOrEmpty(c.ArgsJson) ? "{}" : c.ArgsJson) as Dictionary<string, object>) ?? new Dictionary<string, object>();
            if (c.Checking)
            {
                /* AppDoor's look at the work after an act: the command's own exit says whether it was done; nothing runs again */
                object r, ex; var res = args.TryGetValue("result", out r) ? r as Dictionary<string, object> : null;
                bool done = res != null && res.TryGetValue("exit", out ex) && ex is double && (double)ex == 0;
                return Json.Write(new Dictionary<string, object> { { "verified", done }, { "evidence", done ? "The command ended with exit 0." : "" }, { "reason", done ? "" : "The command did not say it was done." } });
            }
            var p = new Pending { Id = Interlocked.Increment(ref nextId), Tool = tool, Level = cap[0], Command = cap[1], C = c };
            lock (pending) pending[p.Id] = p;
            try
            {
                var ui = uiCtx; var m = mon; if (ui == null || m == null) throw new InvalidOperationException("AdeeboMeter is still starting - try again in a moment.");
                var msg = new Dictionary<string, object> { { "t", "agent-call" }, { "id", (double)p.Id }, { "tool", tool }, { "args", args }, { "preview", c.Preview } };
                ui.Post(_ => { try { AskWindow.AgentIn(m, msg); } catch (Exception e) { if (e is OutOfMemoryException) throw; Answered(p.Id, false, "AdeeboMeter's Ask couldn't take it: " + e.Message); } }, null);
                if (!p.Done.Wait(CallMs)) throw new InvalidOperationException("AdeeboMeter did not answer in time.");
                if (!p.Ok) throw new InvalidOperationException(string.IsNullOrEmpty(p.Result) ? "It failed." : p.Result);
                return p.Result;
            }
            finally { p.Gone = true; lock (pending) pending.Remove(p.Id); }
        }
        /* the page's answer ('agent-answer'), or why there is none */
        internal static void Answered(long id, bool ok, string result)
        {
            Pending p; lock (pending) pending.TryGetValue(id, out p); if (p == null) return;
            p.Ok = ok; p.Result = result ?? ""; p.Done.Set();
        }
        /* the page is gone: every call waiting for it is told */
        internal static void PageGone(string said) { List<Pending> all; lock (pending) all = pending.Values.ToList(); foreach (var p in all) if (!p.Done.IsSet) Answered(p.Id, false, said); }

        /* one line of AdeeboMeter's shell for agentCalls, inside call `id`: a look and test traffic (AppDoor's own limits
           govern agents: calls a minute, heavy ones in ten minutes; the line still counts toward Ask's hourly allowance), an
           act only in the call of that act's own ability, which AppDoor asked the person for, and only while AppDoor still
           lets it commit */
        internal static object Shell(long id, string cmd, double timeoutS)
        {
            Pending p; lock (pending) pending.TryGetValue(id, out p);
            if (p == null || p.Gone) throw new InvalidOperationException("Not run: that agent call is over.");
            cmd = (cmd ?? "").Replace("\r\n", "\n").Trim(); if (cmd == "" || cmd.Length > 4096 || cmd.Contains("\n")) throw new InvalidOperationException("Not run: one line.");
            const string session = "agent:door"; string w; int need = AppTools.ShellNeeds(session, cmd, out w);
            if (need == -2) throw new InvalidOperationException(w); if (need < 0) throw new InvalidOperationException("AdeeboMeter's shell isn't ready yet - try again in a moment.");
            bool act = (need & FullView.NeedAct) != 0, traffic = (need & FullView.NeedTraffic) != 0;
            if (act)
            {
                /* (a command's name may be several words: "am note_incident", "capture start", "config set") */
                string line = System.Text.RegularExpressions.Regex.Replace(cmd, @"\s+", " ").ToLowerInvariant();
                if (p.Level != "P2" || p.Command == null || !(line == p.Command || line.StartsWith(p.Command + " ", StringComparison.Ordinal))) throw new InvalidOperationException("Not run here: this line changes something. Run it with appdoor_shell, where the person is asked: " + AppTools.ShellSay(cmd));
                if (!p.C.MayCommit) throw new InvalidOperationException("Not run: agents were stopped, or the call ended.");
            }
            if (traffic) AppTools.TrafficNote();
            return new Dictionary<string, object> { { "text", AppTools.ShellExec(session, cmd, (int)Math.Max(5, Math.Min(600, timeoutS)), act, traffic, () => !p.Gone, true) } };
        }

        // ---------- AdeeboMeter.exe --tool <a line of AdeeboMeter's shell>: one line through AppDoor, the same as an agent's appdoor_shell
        [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
        internal static int Cli(string[] a)
        {
            Stream outS = null;
            try { if (!Console.IsOutputRedirected) AttachConsole(-1); outS = Console.OpenStandardOutput(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var w = new StreamWriter(outS ?? Stream.Null, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
            if (a.Length == 0 || a[0] == "help" || a[0] == "--help")
            {
                w.WriteLine("AdeeboMeter.exe --tool <command> [inputs]   runs one line of AdeeboMeter's commands through AppDoor, as an agent's appdoor_shell");
                w.WriteLine("example:  AdeeboMeter.exe --tool whatswrong    AdeeboMeter.exe --tool dig example.com");
                return 0;
            }
            string line = string.Join(" ", a.Select(x => x.Length > 0 && x.IndexOfAny(new[] { ' ', '\t', '"' }) < 0 ? x : "\"" + x.Replace("\"", "\\\"") + "\""));
            var psi = new ProcessStartInfo(Application.ExecutablePath, "--mcp") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true, StandardOutputEncoding = new UTF8Encoding(false) };
            using (var h = Process.Start(psi))
            {
                var input = new StreamWriter(h.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                input.WriteLine(Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", 1.0 }, { "method", "initialize" }, { "params", new Dictionary<string, object> { { "protocolVersion", "2025-06-18" }, { "capabilities", new Dictionary<string, object>() }, { "clientInfo", new Dictionary<string, object> { { "name", "adeebometer-cli" }, { "version", Program.Version } } } } } }));
                input.WriteLine(Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "method", "notifications/initialized" } }));
                input.WriteLine(Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", 2.0 }, { "method", "tools/call" }, { "params", new Dictionary<string, object> { { "name", "appdoor_shell" }, { "arguments", new Dictionary<string, object> { { "line", line } } } } } }));
                string answer = null; bool isErr = true; string l;
                while ((l = h.StandardOutput.ReadLine()) != null)
                {
                    var m = Json.ParseWhole(l) as Dictionary<string, object>; object id; if (m == null || !m.TryGetValue("id", out id) || !(id is double) || (double)id != 2) continue;
                    object r, er; if (m.TryGetValue("error", out er)) { var e = er as Dictionary<string, object>; object msg; answer = e != null && e.TryGetValue("message", out msg) ? msg as string : "refused"; }
                    else if (m.TryGetValue("result", out r)) { var res = r as Dictionary<string, object>; object c, ie; var parts = res != null && res.TryGetValue("content", out c) ? c as List<object> : null; answer = parts == null ? "" : string.Join("\n", parts.OfType<Dictionary<string, object>>().Select(p => { object tx; return p.TryGetValue("text", out tx) ? tx as string : ""; })); isErr = res != null && res.TryGetValue("isError", out ie) && ie is bool && (bool)ie; }
                    break;
                }
                try { input.Close(); if (!h.WaitForExit(3000)) h.Kill(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                w.WriteLine(answer ?? "AdeeboMeter isn't answering: open AdeeboMeter on this PC and turn on Settings > General > AI assistants.");
                return answer != null && !isErr ? 0 : 1;
            }
        }

        // ---------- Settings > General (only the app's own screen changes these; an agent never can)
        static Dictionary<string, object> Remote()
        {
            AppDoorSdk.Door d; lock (k) d = door; if (d == null) return null;
            var s = Json.ParseWhole(d.Settings) as Dictionary<string, object>; object r;
            return s != null && s.TryGetValue("remote", out r) ? r as Dictionary<string, object> : null;
        }
        internal static bool Ready { get { lock (k) return door != null; } }
        internal static bool On { get { var r = Remote(); object v; return r != null && r.TryGetValue("on", out v) && v is bool && (bool)v; } }
        internal static bool Personal { get { var r = Remote(); object v; return r != null && r.TryGetValue("personal", out v) && v is bool && (bool)v; } }
        internal static List<string> Controllers
        {
            get
            {
                var r = Remote(); object v; var l = new List<string>();
                if (r != null && r.TryGetValue("controllers", out v) && v is List<object>) foreach (var c in ((List<object>)v).OfType<Dictionary<string, object>>()) l.Add(Convert.ToString(c["name"], CultureInfo.InvariantCulture));
                return l;
            }
        }
        static string Set(string json) { AppDoorSdk.Door d; lock (k) d = door; if (d == null) return L.T("AI agents aren't available: ") + why; try { d.Set(json); return null; } catch (ArgumentException e) { return e.Message; } }
        /* remote agents come in only while AI assistants is on (AppDoor's own switch holds both) */
        internal static string SetOn(bool on)
        {
            if (on && Cfg.McpLevel <= 0) return L.T("Turn on AI assistants first: remote agents get at most what agents on this PC get.");
            return Set("{\"remote\":{\"on\":" + (on ? "true" : "false") + "}}");
        }
        internal static string SetPersonal(bool on) { return Set("{\"remote\":{\"personal\":" + (on ? "true" : "false") + "}}"); }
        internal static string Help()
        {
            if (!Ready) return L.T("Not available: ") + why;
            var c = Controllers; string t = On ? L.T("On: the controllers below, on other PCs, can read and measure - never change anything.") : L.T("Off: no agent on another PC can reach AdeeboMeter. Agents on this PC are set above.");
            return t + " " + (c.Count == 0 ? L.T("No controller is added.") : L.T("Controllers: ") + string.Join(", ", c) + ".");
        }

        /* Add: a controller's name and its public key (64 letters and digits, from the controller). Remove: one by name. */
        internal static string AddController(IWin32Window owner)
        {
            using (var f = new Form { Text = L.T("Add a remote controller"), FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new System.Drawing.Size(460, 150), ShowInTaskbar = false })
            {
                var ln = new Label { Text = L.T("Name"), Left = 12, Top = 14, Width = 90 }; var tn = new TextBox { Left = 110, Top = 10, Width = 336, MaxLength = 40 };
                var lk = new Label { Text = L.T("Public key"), Left = 12, Top = 50, Width = 90 }; var tk = new TextBox { Left = 110, Top = 46, Width = 336, MaxLength = 128 };
                var ok = new Button { Text = L.T("Add"), Left = 270, Top = 104, Width = 84, DialogResult = DialogResult.OK }; var no = new Button { Text = L.T("Cancel"), Left = 362, Top = 104, Width = 84, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { ln, tn, lk, tk, ok, no }); f.AcceptButton = ok; f.CancelButton = no;
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                return Set(Json.Write(new Dictionary<string, object> { { "remote", new Dictionary<string, object> { { "add", new Dictionary<string, object> { { "name", tn.Text.Trim() }, { "key", tk.Text.Trim() } } } } } })) ?? L.T("Added.");
            }
        }
        internal static string RemoveController(IWin32Window owner)
        {
            var names = Controllers; if (names.Count == 0) return L.T("No controller is added.");
            using (var f = new Form { Text = L.T("Remove a remote controller"), FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new System.Drawing.Size(360, 100), ShowInTaskbar = false })
            {
                var cb = new ComboBox { Left = 12, Top = 12, Width = 336, DropDownStyle = ComboBoxStyle.DropDownList }; cb.Items.AddRange(names.Cast<object>().ToArray()); cb.SelectedIndex = 0;
                var ok = new Button { Text = L.T("Remove"), Left = 172, Top = 58, Width = 84, DialogResult = DialogResult.OK }; var no = new Button { Text = L.T("Cancel"), Left = 264, Top = 58, Width = 84, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { cb, ok, no }); f.AcceptButton = ok; f.CancelButton = no;
                if (f.ShowDialog(owner) != DialogResult.OK) return null;
                return Set(Json.Write(new Dictionary<string, object> { { "remote", new Dictionary<string, object> { { "remove", (string)cb.SelectedItem } } } })) ?? L.T("Removed.");
            }
        }
    }
}
