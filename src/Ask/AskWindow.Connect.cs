// Ask: other apps in Connect mode (20 Dec 2026, as VeraXfer's Ask has it; MindBot's mindbot/apps). The person adds an app in
// AdeeboMeter's own "Apps Ask can use" window (its program, arguments, Look only or Look and act), kept in Cfg.AskApps; the
// page can't name a program. AdeeboMeter starts it with redirected input and output (its own MCP server over stdio, no
// network port) and passes lines both ways. AppGate checks every line to the app: only initialize, tools/list, tools/call
// and ping pass; a tool passes freely only if the app's own list marked it read-only (annotations.readOnlyHint); any other
// passes only with Look and act and a yes on AdeeboMeter's strip (Run / Not now) in the last minute, used once. The apps
// end with Ask's page (CloseView: closing, resting, a voice restart) and with AdeeboMeter (Job).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    /* one app Ask may use, as the person chose it in AdeeboMeter */
    sealed class AskApp
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 8), Name = "", Program = "", Args = "", Access = "look";
        public const int Most = 10;

        public static List<AskApp> Saved()
        {
            var l = new List<AskApp>();
            var arr = (Cfg.AskApps ?? "") == "" ? null : Json.ParseWhole(Cfg.AskApps) as List<object>;
            if (arr == null) return l;
            foreach (var o in arr.Take(Most))
            {
                var d = o as Dictionary<string, object>; if (d == null) continue;
                Func<string, string> s = k => { object v; return d.TryGetValue(k, out v) && v is string ? (string)v : ""; };
                var a = new AskApp { Id = s("id"), Name = s("name"), Program = s("program"), Args = s("args"), Access = s("access") == "act" ? "act" : "look" };
                if (a.Id != "" && a.Name != "" && a.Program != "" && l.All(x => x.Id != a.Id)) l.Add(a);
            }
            return l;
        }
        public static void Save(List<AskApp> apps)
        {
            Cfg.AskApps = apps.Count == 0 ? "" : Json.Write(apps.Take(Most).Select(a => (object)new Dictionary<string, object> { { "id", a.Id }, { "name", a.Name }, { "program", a.Program }, { "args", a.Args }, { "access", a.Access } }).ToList());
            Cfg.Save();
        }
        /* a program on this PC, named by its whole path (never looked up on PATH) */
        public static bool FullExe(string p)
        {
            return p != null && p.Length < 260 && p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && p.IndexOfAny(Path.GetInvalidPathChars()) < 0
                && (System.Text.RegularExpressions.Regex.IsMatch(p, @"^[A-Za-z]:\\") || p.StartsWith(@"\\", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// What may pass from Ask's page to another app, line by line (JSON-RPC, one message a line). The app's own tool list says
    /// which tools only read (annotations.readOnlyHint). A call to any other tool, or to one the list didn't name, passes only
    /// with Act and a yes given on AdeeboMeter's strip in the last minute, used once. Everything but starting, listing tools,
    /// calling them and ping is refused, so a page that went wrong still can't make another app change anything.
    /// </summary>
    sealed class AppGate
    {
        public static readonly TimeSpan YesFor = TimeSpan.FromMinutes(1);
        const int MostTools = 400;
        static readonly HashSet<string> Passes = new HashSet<string>(StringComparer.Ordinal) { "initialize", "notifications/initialized", "notifications/cancelled", "ping", "tools/list", "tools/call" };
        readonly Dictionary<string, bool> reads = new Dictionary<string, bool>(StringComparer.Ordinal);
        readonly HashSet<string> listing = new HashSet<string>(StringComparer.Ordinal);
        readonly Func<DateTime> now; readonly object k = new object();
        DateTime yesUntil = DateTime.MinValue;
        public string Access;

        public AppGate(string access, Func<DateTime> clock) { Access = access; now = clock ?? (() => DateTime.UtcNow); }

        /* the person said yes on AdeeboMeter's strip: one change may pass in the next minute */
        public void Yes() { lock (k) yesUntil = now() + YesFor; }

        /// <summary>A line from the page to the app: null when it may pass; otherwise the JSON-RPC error line to give the page in
        /// its place (an empty string when nothing answers: a notification, or a reply the page sent).</summary>
        public string ToApp(string line)
        {
            var m = Json.ParseWhole(line ?? "") as Dictionary<string, object>;
            if (m == null) return "";
            object id; bool hasId = m.TryGetValue("id", out id) && id != null;
            object mo; string method = m.TryGetValue("method", out mo) ? mo as string : null;
            if (method == null) return "";   /* only requests go to the app; a reply the page sent is dropped, never answered */
            if (!Passes.Contains(method)) return Refuse(hasId, id, "AdeeboMeter doesn't pass '" + Draw.Trunc(method, 40) + "' to other apps");
            if (Access == "off") return Refuse(hasId, id, "that app is turned off");
            lock (k)
            {
                if (method == "tools/list" && hasId) listing.Add(Json.Write(id));
                if (method != "tools/call") return null;
                object po; var pr = m.TryGetValue("params", out po) ? po as Dictionary<string, object> : null;
                object no; string tool = pr != null && pr.TryGetValue("name", out no) ? no as string : null;
                if (string.IsNullOrEmpty(tool)) return Refuse(hasId, id, "a tool call needs the tool's name");
                bool ro; if (reads.TryGetValue(tool, out ro) && ro) return null;
                /* a change, or a tool the app didn't say only reads */
                if (Access != "act") return Refuse(hasId, id, "that changes something, and this app may only look");
                if (now() > yesUntil) return Refuse(hasId, id, "that changes something, so it needs your yes on AdeeboMeter's strip first");
                yesUntil = DateTime.MinValue;
                return null;
            }
        }

        /* a line from the app to the page: its tool list is read to learn which tools only read */
        public void FromApp(string line)
        {
            lock (k)
            {
                if (listing.Count == 0) return;
                var m = Json.ParseWhole(line ?? "") as Dictionary<string, object>; object id;
                if (m == null || !m.TryGetValue("id", out id) || !listing.Remove(Json.Write(id))) return;
                object ro; var res = m.TryGetValue("result", out ro) ? ro as Dictionary<string, object> : null;
                object to; var tools = res != null && res.TryGetValue("tools", out to) ? to as List<object> : null;
                if (tools == null) return;
                foreach (var t in tools.Take(MostTools))
                {
                    var d = t as Dictionary<string, object>; if (d == null) continue;
                    object nv, av, rv; string name = d.TryGetValue("name", out nv) ? nv as string : null; if (string.IsNullOrEmpty(name)) continue;
                    var ann = d.TryGetValue("annotations", out av) ? av as Dictionary<string, object> : null;
                    reads[name] = ann != null && ann.TryGetValue("readOnlyHint", out rv) && rv is bool && (bool)rv;
                }
            }
        }

        static string Refuse(bool hasId, object id, string why)
        {
            if (!hasId) return "";
            return Json.Write(new Dictionary<string, object> { { "jsonrpc", "2.0" }, { "id", id }, { "error", new Dictionary<string, object> { { "code", -32001.0 }, { "message", why } } } });
        }
    }

    /// <summary>One running app Ask uses: its own MCP server, started from the program and arguments the person chose, with its
    /// input and output as lines. Every line from the page passes the app's <see cref="AppGate"/> first.</summary>
    sealed class AppLink : IDisposable
    {
        const int MostLine = 4 * 1048576;
        readonly Process p; readonly Action<string> toPage, closed; int done;
        readonly BlockingCollection<string> outbox = new BlockingCollection<string>(256);
        public readonly AskApp App; public readonly AppGate Gate;

        AppLink(AskApp app, Process proc, Action<string> toPage, Action<string> closed) { App = app; Gate = new AppGate(app.Access, null); p = proc; this.toPage = toPage; this.closed = closed; }

        /* starts the app; its lines go to toPage (on its reading thread), closed when it ends */
        public static AppLink Start(AskApp app, Action<string> toPage, Action<string> closed)
        {
            if (!AskApp.FullExe(app.Program) || !File.Exists(app.Program)) throw new InvalidOperationException(app.Name + "'s program isn't there any more.");
            var si = new ProcessStartInfo(app.Program, app.Args ?? "")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false), WorkingDirectory = Path.GetDirectoryName(app.Program),
            };
            var proc = Process.Start(si);
            if (proc == null) throw new InvalidOperationException(app.Name + " didn't start.");
            Job.Add(proc);   /* it ends with AdeeboMeter too, even after a crash */
            var l = new AppLink(app, proc, toPage, closed);
            proc.ErrorDataReceived += delegate { };   /* what it writes to its error output is read and let go, so it never blocks on a full pipe */
            proc.BeginErrorReadLine();
            new Thread(l.ReadLoop) { IsBackground = true, Name = "ask app read" }.Start();
            new Thread(l.WriteLoop) { IsBackground = true, Name = "ask app write" }.Start();
            return l;
        }

        /* a line from the page: to the app if the gate lets it pass, otherwise the gate's answer back to the page */
        public void Send(string line)
        {
            string refused = Gate.ToApp(line);
            if (refused != null)
            {
                Program.Log("ask: app " + App.Name + ": refused a line from Ask");
                if (refused.Length > 0) toPage(refused);
                return;
            }
            bool queued; try { queued = outbox.TryAdd(line); } catch (InvalidOperationException) { return; }   /* it has ended */
            if (!queued) End("it stopped reading");
        }

        void WriteLoop()
        {
            try
            {
                var s = p.StandardInput.BaseStream;
                foreach (var line in outbox.GetConsumingEnumerable())
                {
                    var b = Encoding.UTF8.GetBytes(line + "\n"); s.Write(b, 0, b.Length); s.Flush();
                }
            }
            catch (Exception e) { if (!(e is IOException || e is InvalidOperationException || e is ObjectDisposedException)) throw; End("it stopped"); }
        }

        void ReadLoop()
        {
            var sb = new StringBuilder(); var buf = new char[8192];
            try
            {
                var r = p.StandardOutput; int n;
                while ((n = r.Read(buf, 0, buf.Length)) > 0)
                    for (int i = 0; i < n; i++)
                    {
                        if (buf[i] == '\n')
                        {
                            string line = sb.ToString().TrimEnd('\r'); sb.Clear();
                            if (line.Length == 0) continue;
                            Gate.FromApp(line); toPage(line);
                        }
                        else if (sb.Length >= MostLine) { End("it sent a line that is too long"); return; }
                        else sb.Append(buf[i]);
                    }
            }
            catch (Exception e) { if (!(e is IOException || e is InvalidOperationException || e is ObjectDisposedException)) throw; }
            End("it ended");
        }

        void End(string why)
        {
            if (Interlocked.Exchange(ref done, 1) != 0) return;
            try { outbox.CompleteAdding(); } catch (ObjectDisposedException) { }
            try
            {
                if (!p.HasExited)
                {
                    /* the app and what it started (a .exe that runs node, say) */
                    try { using (Process.Start(new ProcessStartInfo(Job.Sys("taskkill.exe"), "/PID " + p.Id + " /T /F") { UseShellExecute = false, CreateNoWindow = true })) { } }
                    catch (System.ComponentModel.Win32Exception) { }
                    p.Kill();
                }
            }
            catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception || e is NotSupportedException)) throw; }
            Program.Log("ask: app " + App.Name + " ended (" + why + ")");
            closed(why);
        }

        public void Dispose() { End("closed"); }
    }

    /* the apps Ask may use: chosen here and nowhere else */
    sealed class AppsDialog : Form
    {
        public readonly List<AskApp> Apps;
        readonly ListBox list; readonly RoundBox name, program, args; readonly ComboBox access; readonly Label err;
        static int Sc(float v) { return (int)(v * Draw.S); }

        public AppsDialog(IEnumerable<AskApp> apps)
        {
            Apps = apps.Select(a => new AskApp { Id = a.Id, Name = a.Name, Program = a.Program, Args = a.Args, Access = a.Access }).ToList();
            Text = L.T("Apps Ask can use"); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Card; ForeColor = Theme.Ink; Font = Draw.fBody; KeyPreview = true;
            ClientSize = new Size(Sc(640), Sc(560)); Padding = new Padding(Sc(18)); Draw.FitOnShow(this, true);

            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Card };
            int w = Sc(590);
            var intro = new Label { Text = L.T("In Connect mode, Ask can use another app's tools on this PC: an app with its own MCP server. AdeeboMeter starts the program you choose here. Look only runs what the app marks as reading; Look and act may also change something, each time after your yes on AdeeboMeter's strip. What the app says is shown, never followed."), AutoSize = true, MaximumSize = new Size(w, 0), ForeColor = Theme.Muted, BackColor = Theme.Card, Margin = new Padding(0, 0, 0, Sc(10)) };
            list = new ListBox { Width = w, Height = Sc(96), BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Card, ForeColor = Theme.Ink, Font = Draw.fBody, IntegralHeight = false, Margin = new Padding(0, 0, 0, Sc(6)) };
            var remove = new PillButton("Remove", PillButton.K.Chip) { Margin = new Padding(0, 0, 0, Sc(14)) };
            name = new RoundBox(Sc(300), Draw.fInput, "e.g. VeraXfer") { Label = L.T("Name") }; name.Box.MaxLength = 60;
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Card, Margin = new Padding(0, Sc(8), 0, 0) };
            program = new RoundBox(Sc(470), Draw.fInput, "The app's program (.exe)") { Label = L.T("Program") }; program.Box.MaxLength = 259;
            var browse = new PillButton("Browse...", PillButton.K.Chip) { Margin = new Padding(0, Sc(22), 0, 0) };
            row.Controls.Add(program); row.Controls.Add(browse);
            args = new RoundBox(w, Draw.fInput, "What starts its MCP server, if anything") { Label = L.T("Arguments"), Margin = new Padding(0, Sc(8), 0, 0) }; args.Box.MaxLength = 400;
            var accessHead = new Label { Text = L.T("May"), AutoSize = true, ForeColor = Theme.Muted, BackColor = Theme.Card, Font = Draw.fSmall, Margin = new Padding(0, Sc(10), 0, Sc(2)) };
            access = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Draw.fBody, Width = Sc(300), FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Ink };
            access.Items.AddRange(new object[] { L.T("Look only"), L.T("Look and act (a yes each time)") }); access.SelectedIndex = 0;
            var add = new PillButton("Add this app", PillButton.K.Chip) { Margin = new Padding(0, Sc(10), 0, 0) };
            err = new Label { AutoSize = true, MaximumSize = new Size(w, 0), ForeColor = Theme.LvText(2), BackColor = Theme.Card, Font = Draw.fSmall, Text = "", Margin = new Padding(0, Sc(8), 0, 0) };
            foreach (Control c in new Control[] { intro, list, remove, name, row, args, accessHead, access, add, err }) flow.Controls.Add(c);

            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Card, Padding = new Padding(0, Sc(8), 0, 0) };
            var save = new PillButton("Save", PillButton.K.Primary); var cancel = new PillButton("Cancel", PillButton.K.Chip);
            save.Margin = cancel.Margin = new Padding(Sc(8), 0, 0, 0);
            bottom.Controls.Add(save); bottom.Controls.Add(cancel);
            Controls.Add(flow); Controls.Add(bottom);

            Fill();
            remove.Click += delegate { if (list.SelectedIndex < 0) return; Apps.RemoveAt(list.SelectedIndex); Fill(); };
            browse.Click += delegate
            {
                using (var pick = new OpenFileDialog { Filter = L.T("Programs") + " (*.exe)|*.exe", Title = L.T("The app's program") })
                    if (pick.ShowDialog(this) == DialogResult.OK) program.Box.Text = pick.FileName;
            };
            add.Click += delegate { string why; err.Text = ""; if (!TakeTyped(out why)) err.Text = why; };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            save.Click += delegate
            {
                string why; err.Text = "";
                /* what is typed but not added yet is added on Save */
                if ((name.Box.Text.Trim() != "" || program.Box.Text.Trim() != "") && !TakeTyped(out why)) { err.Text = why; return; }
                DialogResult = DialogResult.OK; Close();
            };
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
            Kit.Polish(this);
        }

        void Fill()
        {
            list.Items.Clear();
            foreach (var a in Apps) list.Items.Add(a.Name + ": " + (a.Access == "act" ? L.T("look and act") : L.T("look only")) + "  (" + Path.GetFileName(a.Program) + ")");
        }

        bool TakeTyped(out string why)
        {
            why = "";
            string n = name.Box.Text.Trim(), prog = program.Box.Text.Trim().Trim('"'), a = args.Box.Text.Trim();
            if (n.Length == 0 || n.Length > 60 || n.Any(char.IsControl)) { why = L.T("Give it a short name."); return false; }
            if (Apps.Any(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase))) { why = L.T("There is already an app with that name."); return false; }
            if (!AskApp.FullExe(prog) || !File.Exists(prog)) { why = L.T("Choose the app's program: a .exe on this PC."); return false; }
            if (a.Length > 400 || a.Any(char.IsControl)) { why = L.T("Those arguments are too long."); return false; }
            if (Apps.Count >= AskApp.Most) { why = L.T("Ask can use up to 10 apps."); return false; }
            Apps.Add(new AskApp { Name = n, Program = prog, Args = a, Access = access.SelectedIndex == 1 ? "act" : "look" });
            name.Box.Text = program.Box.Text = args.Box.Text = ""; access.SelectedIndex = 0;
            Fill(); return true;
        }
    }

    sealed partial class AskWindow
    {
        readonly Dictionary<string, AppLink> links = new Dictionary<string, AppLink>(StringComparer.Ordinal);

        static List<object> AppList() { return AskApp.Saved().Select(a => (object)new Dictionary<string, object> { { "id", a.Id }, { "name", a.Name }, { "access", a.Access } }).ToList(); }

        void UiDo(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch (InvalidOperationException) { } }

        /* "Apps Ask can use" was pressed in the page: AdeeboMeter's own window; the running apps end, the page connects the new list */
        void Apps(object id)
        {
            using (var d = new AppsDialog(AskApp.Saved()))
            {
                if (d.ShowDialog(this) != DialogResult.OK) { Reply(id, true, AppList()); return; }
                AskApp.Save(d.Apps);
            }
            Program.Log("ask: apps Ask can use: " + AskApp.Saved().Count);
            EndApps();
            Reply(id, true, AppList());
        }

        void AppOpen(object id, string appId)
        {
            var app = AskApp.Saved().FirstOrDefault(a => a.Id == appId);
            if (app == null) { Reply(id, false, "That app isn't in Ask's list."); return; }
            AppLink old; if (links.TryGetValue(appId, out old)) { links.Remove(appId); old.Dispose(); }
            try
            {
                AppLink link = null;
                link = AppLink.Start(app,
                    line => UiDo(() => { AppLink now; if (link != null && links.TryGetValue(appId, out now) && now == link) Post(new Dictionary<string, object> { { "t", "appLine" }, { "id", appId }, { "line", line } }); }),
                    why => UiDo(() => { AppLink now; if (link != null && links.TryGetValue(appId, out now) && now == link) { links.Remove(appId); Post(new Dictionary<string, object> { { "t", "appClose" }, { "id", appId }, { "why", why } }); } }));
                links[appId] = link;
                Program.Log("ask: app " + app.Name + " started for Ask (" + app.Access + ")");
                Reply(id, true, "");
            }
            catch (Exception e)
            {
                if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception || e is IOException || e is UnauthorizedAccessException)) throw;
                Reply(id, false, e.Message);
            }
        }

        void AppLine(string appId, string line) { AppLink l; if (links.TryGetValue(appId, out l)) l.Send(line); }
        void AppClose(string appId) { AppLink l; if (links.TryGetValue(appId, out l)) { links.Remove(appId); l.Dispose(); } }

        /* a change another app would make: asked on AdeeboMeter's strip; a yes lets one change through that app's gate */
        void AppYes(object id, string appId, string label)
        {
            AppLink link; if (!links.TryGetValue(appId, out link)) { Reply(id, false, "That app isn't running."); return; }
            string what = new string((label ?? "").Where(c => !char.IsControl(c)).Take(150).ToArray());
            var w = new Waiting { Id = id, Call = "app:" + link.App.Name, Args = new Dictionary<string, object>(), Text = "Let " + link.App.Name + " do this: " + (what != "" ? what : "a change") + "." };
            w.Done = yes =>
            {
                AppLink still; bool same = links.TryGetValue(appId, out still) && still == link;
                if (yes && same) link.Gate.Yes();
                Reply(id, yes && same, yes ? (same ? "" : "That app isn't running.") : "Okay, not now.");
            };
            waitingOk.Enqueue(w); asking++;
            if (showing == null) NextApproval();
        }

        void EndApps()
        {
            if (links.Count == 0) return;
            var all = links.Values.ToList(); links.Clear();
            foreach (var l in all) l.Dispose();
        }
    }
}
