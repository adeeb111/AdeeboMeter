// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // Running a flow (21 Dec): the flow's own script, with a "flowstep N" line before each step, run by the shell on its own
    // thread (a copy of the Terminal's variables, the same fence and limits) - so the page shows each step as it goes, and the
    // Terminal stays free. A tool sets $LEVEL (0 fine, 1 worth a look, 2 problem); the step takes the worst it saw and the
    // tool's worst row as its one line. At the end the run is kept (Flows.Keep), and a finding becomes a History line.
    // A flow that starts by itself (its time, an event, an assistant) runs only steps that change nothing (FlowBlocked).
    sealed partial class FullView
    {
        sealed class FlowLive
        {
            public string Name = "", Body = ""; public Flows.Rec Rec = new Flows.Rec(); public Flows.Meta M = new Flows.Meta();
            public readonly Dictionary<int, Flows.Step> Steps = new Dictionary<int, Flows.Step>(); public readonly Dictionary<int, string> Kinds = new Dictionary<int, string>();
            public readonly Dictionary<int, List<int>> Inside = new Dictionary<int, List<int>>();   /* a box: the steps in it */
            public int Cur = -1, CurLv = -1, CurSumLv = -1, OutAt; public DateTime CurAt; public string CurSum = ""; public ShJob Job; public volatile bool Done; public readonly object L = new object();
        }
        [ThreadStatic] static FlowLive tFlow;
        internal static bool InFlowThread { get { return tFlow != null; } }   /* 21 Dec review: a flow started from inside a running flow is never "you" */
        internal Flows.Rec FlowRecForTest(string name) { lock (flowLives) { FlowLive l; return flowLives.TryGetValue(name, out l) && l.Done ? l.Rec : null; } }
        FlowLive flowLive; readonly Dictionary<string, FlowLive> flowLives = new Dictionary<string, FlowLive>(StringComparer.OrdinalIgnoreCase);
        const int FlowMaxMinutes = 20;

        // the open flow's step in the run on show (null when the steps have changed since)
        Flows.Step FlowStepOf(FBlock b)
        {
            var live = flowLive; if (live == null || live.Name != flowName || live.Body != FlowScript(flow)) return null;
            int n = 0; foreach (var x in FlowFlat()) { if (x.Kind == "note") continue; n++; if (x == b) { Flows.Step s; lock (live.L) return live.Steps.TryGetValue(n, out s) ? s : null; } }
            return null;
        }
        static string FlowMarked(List<FBlock> l, int ind, Dictionary<FBlock, int> ids)
        {
            var sb = new StringBuilder(); string pad = new string(' ', ind * 2), pad2 = pad + "  ";
            foreach (var b in l)
            {
                if (b.Kind == "note") continue;
                if (b.Off && !b.Box) { sb.Append(pad).Append("#off ").Append(FlowLine(b)).Append('\n'); continue; }
                int n; if (!ids.TryGetValue(b, out n)) continue;
                sb.Append(pad).Append("flowstep ").Append(n).Append('\n');
                switch (b.Kind)
                {
                    case "repeat": case "each": { string head = FlowScript(new List<FBlock> { new FBlock { Kind = b.Kind, Text = b.Text } }).Split('\n')[0]; sb.Append(pad).Append(head).Append('\n').Append(FlowMarked(b.Kids, ind + 1, ids)).Append(pad).Append("done\n"); break; }
                    case "if":
                        sb.Append(pad).Append("if ").Append((b.Text ?? "").Trim() == "" ? "ping 1.1.1.1 3" : b.Text.Trim()).Append("; then\n").Append(pad2).Append("flowstep ").Append(n).Append(" yes\n").Append(FlowMarked(b.Kids, ind + 1, ids));
                        sb.Append(pad).Append("else\n").Append(pad2).Append("flowstep ").Append(n).Append(" no\n").Append(b.Else != null ? FlowMarked(b.Else, ind + 1, ids) : "").Append(pad).Append("fi\n"); break;
                    default: sb.Append(pad).Append(FlowLine(b)).Append('\n'); break;
                }
            }
            return sb.ToString();
        }
        internal static string FlowMarkedForTest(string body) { var bl = FlowParse(body); var ids = new Dictionary<FBlock, int>(); int n = 0; Action<List<FBlock>> walk = null; walk = l => { foreach (var b in l) { if (b.Kind != "note") ids[b] = ++n; walk(b.Kids); if (b.Else != null) walk(b.Else); } }; walk(bl); return FlowMarked(bl, 0, ids) + "flowstep end\n"; }
        // what an unattended run may not do: a tool that changes something, one that needs a person, a line that edits files
        static readonly HashSet<string> FlowAskFirst = new HashSet<string> { "rm", "mv", "rmdir", "nano", "vim", "vi", "open", "kill", "cp", "touch", "mkdir", "tee", "source", ".", "sh", "bash", "allow", "save" };
        /* 21 Dec review: the am questions that write or start something - an unattended run asks first for these too */
        static readonly HashSet<string> FlowAmWrites = new HashSet<string> { "flow_run", "flow_propose", "note_incident", "mark_timeline", "pin_destination" };
        string FlowBlocked(List<FBlock> all)
        {
            if (shTools == null) shTools = Tools2();
            foreach (var b in all)
            {
                if (b.Off || b.Kind == "note" || b.Kind == "say" || b.Kind == "wait" || b.Kind == "set") continue;
                var lines = new List<string> { b.Kind == "if" ? Regex.Replace((b.Text ?? "").Trim(), @"^!\s*", "") : b.Kind == "cmd" ? b.Text : "" };
                foreach (var ln in lines)
                    foreach (var part in Regex.Split(ln ?? "", @"\|\||&&|[|;]"))
                    {
                        var w = FlowArgs(part.Trim()); if (w.Count == 0) continue;
                        /* > and >> write a file */
                        if (Regex.IsMatch(part, @"(^|[^0-9&])>>?\s*(?!/dev/null\b)\S")) return string.Format(L.T("\"{0}\" changes files - it runs only when you press Run"), part.Trim());
                        string no = FlowCmdBlocked(w, part.Trim()); if (no != null) return no;
                    }
            }
            return null;
        }
        // 22 Dec (security review): a flow an assistant started keeps to "Home network for assistants" like a single check does - looked at
        // as each command runs, so a variable can't carry an address past it. The router's own ping stays, as it does there
        static readonly HashSet<string> FlowNet = new HashSet<string> { "ping", "mtr", "dig", "whois", "nc", "netcat", "telnet", "openssl", "nmap", "curl", "wget", "nslookup", "host", "tracert", "traceroute", "iperf", "iperf3", "am" };
        internal static string FlowHome(List<string> a, string gw, Func<string, bool> tool)
        {
            if (Cfg.McpHome || a.Count == 0) return null; int i = 0; string id = a[0].ToLowerInvariant(); if (id == "tool" && a.Count > 1) id = a[i = 1].ToLowerInvariant();
            if (!FlowNet.Contains(id) && !tool(id)) return null;
            if (tool(id)) { string own = Mcp.HomeOwn(id, a.Skip(i + 1).ToArray()); if (own != null) return own; }   /* a check that looks for home devices by itself */
            foreach (var x in a.Skip(i + 1))
            {
                string v = x; int eq = v.IndexOf('='); if (eq > 0 && !v.Contains("/")) v = v.Substring(eq + 1); else if (v.StartsWith("-", StringComparison.Ordinal)) continue;
                v = v.TrimStart('@'); if (id == "ping" && v != "" && v == gw) continue;
                string no = Mcp.HomeBlockedInput(id, v); if (no != null) return no;
            }
            return null;
        }
        // one command of an unattended run: null = it changes nothing. Asked twice - on the flow's lines before it starts, and by
        // Dispatch as each command runs, so time, xargs, parallel, $( ), a variable or an alias can't carry one past the first look
        string FlowCmdBlocked(List<string> w, string shown)
        {
            string c0 = w[0].ToLowerInvariant();   /* the Terminal takes RM for rm */
            if (c0 == "tool" && w.Count > 1) c0 = w[1].ToLowerInvariant();
            /* 21 Dec review: another script (./x.sh, x.sh) runs lines this check never saw */
            if (c0.StartsWith("./", StringComparison.Ordinal) || c0.EndsWith(".sh", StringComparison.Ordinal)) return string.Format(L.T("\"{0}\" runs another script - it runs only when you press Run"), shown);
            if (c0 == "am") w = w.Where(z => z != "--json").ToList();   /* am --json flow_run is am flow_run */
            if (c0 == "am" && w.Count > 1 && FlowAmWrites.Contains(w[1].Replace('-', '_').ToLowerInvariant())) return string.Format(L.T("{0} changes something ({1}) - it runs only when you press Run"), "am " + w[1], "AdeeboMeter");
            if (FlowAskFirst.Contains(c0)) return string.Format(L.T("\"{0}\" changes files - it runs only when you press Run"), shown);
            var t = shTools.FirstOrDefault(z => z.Id.Equals(c0, StringComparison.OrdinalIgnoreCase)); if (t == null) return null;
            if (ToolPersonOnly(t.Id)) return string.Format(L.T("{0} needs a person at the PC"), t.Id);
            string ch = ToolChanges(t.Id) ?? "none"; if (ch != "none" && ch != "new_file") return string.Format(L.T("{0} changes something ({1}) - it runs only when you press Run"), t.Id, ch);
            if (LabGate.Contains(t.Id) || SenderGate.Contains(t.Id)) return string.Format(L.T("{0} sends test traffic - it runs only when you press Run"), t.Id);
            return null;
        }
        // start a flow: null when it started, else why not. by: "" (the person) or the assistant's name
        internal string FlowStart(string name, string why, string by, bool unattended, Action done)
        {
            if (shTools == null) shTools = Tools2();
            Flows.Meta m; string w0; string body = Flows.Read(name, out m, out w0); if (body == null) return w0;
            if (!string.IsNullOrEmpty(by) && !m.On && m.By != "") return "This flow was proposed by " + m.By + " and waits for the person to turn it on.";   /* asked again where it starts */
            var blocks = FlowParse(body); var ids = new Dictionary<FBlock, int>(); var live = new FlowLive { Name = name, M = m, Body = FlowScript(blocks) };
            int n = 0; Action<List<FBlock>, int> walk = null;
            walk = (l, owner) => { foreach (var b in l) { if (b.Kind == "note") continue; ids[b] = ++n; int me = n; live.Kinds[me] = b.Kind; live.Steps[me] = new Flows.Step { N = me, Title = FlowTitle(b, blocks), Cmd = b.Box ? FlowScript(new List<FBlock> { b }).Split('\n')[0] : FlowLine(b), State = b.Off ? 4 : -1 }; if (owner > 0) { List<int> li; if (!live.Inside.TryGetValue(owner, out li)) live.Inside[owner] = li = new List<int>(); li.Add(me); } walk(b.Kids, me); if (b.Else != null) walk(b.Else, me); } };
            walk(blocks, 0);
            /* 22 Dec (R119 Mika): a flow with no step (or every step off) checked nothing - it never reports "all fine" */
            if (live.Steps.Values.All(z => z.State == 4)) { if (unattended) Flows.Ran(name, 1, "nothing to run"); return L.T("Nothing to run yet - add a step first."); }
            live.Rec = new Flows.Rec { Flow = name, Why = why ?? "", By = by ?? "", Start = DateTime.Now };
            if (!Flows.Begin(name)) return L.T("It's running already.");
            lock (flowLives) flowLives[name] = live; if (name == flowName) flowLive = live;
            string blocked = unattended ? FlowBlocked(FlowFlat(blocks)) : null;
            var job = new ShJob { Id = 0, Cmd = "flow " + name, Started = DateTime.UtcNow, Bg = true, Unattended = unattended, Agent = !string.IsNullOrEmpty(by) }; live.Job = job;
            string script = FlowMarked(blocks, 0, ids) + "flowstep end\n";
            var t = new Thread(() =>
            {
                int ex = 0;
                if (blocked == null)
                {
                    var watch = new Timer(_ => { if (!job.Done) { job.Cancel = true; job.CancelAt = DateTime.UtcNow; } }, null, FlowMaxMinutes * 60000, Timeout.Infinite);
                    try
                    {
                        if (job.Agent) Resolve.GuardStart();   /* this thread is the flow's own: it ends with it */
                        tEnv = shMain.Clone(); tEnv.Cwd = "/data/flows"; tEnv.LastExit = 0; lock (tEnv.Vars) tEnv.Vars["LEVEL"] = "0"; tFlow = live;
                        ex = ShRunText(script, new ShCtx { Job = job, Out = new ShOut { Job = job }, Script = true }, "flow: ");
                    }
                    catch (ShCancel) { ex = 130; }
                    catch (OutOfMemoryException) { GC.Collect(); ex = 2; }
                    catch (Exception e2) { Program.Log("flow " + name + ": " + e2); lock (job.Saved) job.Saved.Append("flow: " + e2.Message + "\n"); ex = 2; }
                    finally { tFlow = null; tEnv = null; watch.Dispose(); }
                }
                FlowFinish(live, ex, blocked, job.Cancel);
                job.Done = true; live.Done = true; Flows.End(name);
                Ui(delegate { FlowAfterRun(live); if (done != null) done(); });
            }, 16 * 1024 * 1024) { IsBackground = true, Name = "flow " + name };
            t.Start();
            return null;
        }
        void FlowFinish(FlowLive live, int ex, string blocked, bool stopped)
        {
            var r = live.Rec; r.Secs = (DateTime.Now - r.Start).TotalSeconds; int more = Flows.TakeExtra(live.Name); if (more > 0) r.Why += " (+" + more.ToString(CultureInfo.InvariantCulture) + " more while it ran)"; r.Exit = ex; r.Blocked = blocked ?? ""; r.Stopped = stopped && blocked == null;
            lock (live.Job.Saved) r.Output = live.Job.Saved.ToString();
            if (blocked != null) r.Output = "Not run: " + blocked + "\n";
            lock (live.L)
            {
                // a box: the worst of what ran inside it
                foreach (var kv in live.Inside.OrderByDescending(z => z.Key)) { var st = live.Steps[kv.Key]; if (live.Kinds[kv.Key] == "if") continue; int worst = kv.Value.Select(i => live.Steps[i].State).Where(s => s >= 0 && s <= 3).DefaultIfEmpty(-1).Max(); if (worst >= 0) { if (worst >= 1 && worst >= st.State) st.Inherited = true; /* QA r3 BUG-38: shown on the box, counted on the step */ st.State = Math.Max(st.State, worst); } }
                r.Steps = live.Steps.Values.OrderBy(z => z.N).ToList();
            }
            var ran = r.Steps.Where(s => s.State >= 0 && s.State <= 3).ToList();
            r.Worst = blocked != null ? 3 : ran.Count == 0 ? (ex == 0 ? 0 : 3) : ran.Max(s => s.State);
            int lv = r.Worst >= 3 ? 2 : r.Worst; string found = Flows.Found(r);
            try { Flows.Keep(r, live.M); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("flow keep: " + e.Message); }
            Flows.Ran(live.Name, lv, found);
            if (live.M.Out.Contains("history") && (lv == 1 || lv == 2 || blocked != null))
                try { Notes.Log("flow", blocked != null ? 1 : lv, "Flow " + live.Name + ": " + found, r.Why + " · " + string.Join("; ", r.Steps.Where(s => (s.State == 1 || s.State == 2 || s.State == 3) && !s.Inherited).Take(3).Select(s => s.Title + (s.Summary != "" ? " - " + s.Summary : ""))), "flows"); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (live.M.Out.Contains("pdf") && r.Folder != "") try { FlowPdfSafe(r, Path.Combine(r.Folder, "report.pdf")); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("flow pdf: " + e.Message); }
        }
        void FlowAfterRun(FlowLive live)
        {
            if (IsDisposed || flowPanel == null) return;
            flowInfosAt = DateTime.MinValue; flowKeptAt = DateTime.MinValue;
            if (flowView == "list") { FlowInfosRead(true); flowList.Invalidate(); }
            if (flowView == "out") { FlowKeptRead(true); flowRuns.Invalidate(); }
            if (live == flowLive) { flowCanvas.Invalidate(); flowSide.Invalidate(); flowBar.Invalidate(); FlowOutStripShow(); FlowFlash(Flows.Found(live.Rec)); }
        }
        // the Run button: saved first (a flow IS its file), then run here, on the page
        void FlowRunHere()
        {
            FlowApplyText();
            if (flowDirty || flowFrom == "" || !File.Exists(Flows.FileOf(flowName))) if (FlowSaveNow() == null) return;   /* BUG-04: a new flow never saved is saved first - never someone else's file of the same name */
            flowOutOpen = false; flowSel = null; flowCard = "";
            string why = FlowStart(flowName, L.T("pressed Run"), "", false, null); if (why != null) { FlowFlash(why); return; }
            FlowOutStripShow(); FlowAfterEdit(false);
        }
        void FlowStop() { var l = flowLive; if (l != null && l.Job != null && !l.Done) { l.Job.Cancel = true; l.Job.CancelAt = DateTime.UtcNow; FlowFlash(L.T("Stopping…")); } }
        // the page's tick: a running flow redrawn twice a second; the lists now and then
        DateTime flowTickAt;
        void FlowUiTick()
        {
            if (flowPanel == null || !flowPanel.Visible || !Visible) return;
            if (Clock.Since(flowTickAt).TotalMilliseconds < 450) return; flowTickAt = DateTime.UtcNow;
            var live = flowLive; bool running = live != null && !live.Done;
            if (flowView == "build" && running) { flowCanvas.Invalidate(); flowSide.Invalidate(); FlowOutStripShow(); }
            if (flowView == "list") { int v = flowInfosVer; FlowInfosRead(false); if (v != flowInfosVer || flowInfos.Any(f => Flows.IsRunning(f.Name))) { flowList.Invalidate(); flowBar.Invalidate(); } }
            if (flowView == "out") FlowKeptRead(false);   /* 21 Dec review: re-read (on a worker) only when a run was kept; it redraws when read */
        }
        // the run on the right: how far, what was found
        float PaintFlowRunSide(Graphics g, FlowLive live, float x, float y, float w)
        {
            List<Flows.Step> steps; int cur; lock (live.L) { steps = live.Steps.Values.OrderBy(z => z.N).Select(z => new Flows.Step { N = z.N, Title = z.Title, State = z.State, Summary = z.Summary, Secs = z.Secs, Inherited = z.Inherited }).ToList(); cur = live.Cur; }
            int doneN = steps.Count(s => s.State >= 0), all = Math.Max(1, steps.Count); double secs = live.Done ? live.Rec.Secs : (DateTime.Now - live.Rec.Start).TotalSeconds;
            using (var ink = new SolidBrush(Theme.Ink)) using (var mut = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub))
            {
                Draw.Str(g, live.Done ? L.T("The last run") : L.T("This run"), Draw.fSmall, mut, x, y); y += 18 * S;
                string head = live.Done ? Flows.Found(live.Rec) : string.Format(L.T("Step {0} of {1}"), Math.Max(1, cur), all);
                Draw.Str(g, head + " · " + ((int)secs / 60).ToString(CultureInfo.CurrentCulture) + ":" + ((int)secs % 60).ToString("00", CultureInfo.InvariantCulture), Draw.fHead, ink, new RectangleF(x, y, w, 30 * S)); y += 34 * S;
                MsBar(g, x, y, w, live.Done ? 1 : doneN / (double)all, live.Done && live.Rec.Worst >= 1 ? Theme.Lv(Math.Min(2, live.Rec.Worst)) : Theme.Blue); y += 20 * S;
                var counts = new[] { Tuple.Create(steps.Count(s => s.State == 0), L.T("fine"), 0), Tuple.Create(steps.Count(s => s.State == 1 && !s.Inherited), L.T("worth a look"), 1), Tuple.Create(steps.Count(s => (s.State == 2 || s.State == 3) && !s.Inherited), L.T("problems"), 2) };
                float cw = (w - 16 * S) / 3;
                for (int i = 0; i < 3; i++)
                {
                    var c = counts[i]; var r = new RectangleF(x + i * (cw + 8 * S), y, cw, 54 * S); bool hot = c.Item1 > 0 && c.Item3 > 0;
                    Theme.Fill(g, r, 10 * S, hot ? Theme.LvSoft(c.Item3) : Theme.Soft);
                    using (var nb = new SolidBrush(hot ? Theme.LvText(c.Item3) : Theme.Ink)) { Draw.Str(g, c.Item1.ToString(CultureInfo.CurrentCulture), Draw.fHead, nb, r.X + 10 * S, r.Y + 6 * S); Draw.Str(g, c.Item2, Draw.fSmall, nb, r.X + 10 * S, r.Y + 32 * S); }
                }
                y += 66 * S;
                if (live.Rec.Blocked != "") { Draw.Str(g, L.T("Not run") + ": " + live.Rec.Blocked, Draw.fSmall, sub, new RectangleF(x, y, w, 50 * S)); y += 54 * S; }
                var look = steps.Where(s => s.State == 1 || s.State == 2 || s.State == 3).ToList();
                if (look.Count > 0)
                {
                    Draw.Str(g, L.T("Worth a look"), Draw.fSmall, mut, x, y); y += 20 * S;
                    foreach (var s in look.Take(5))
                    {
                        string t = s.Title + (s.Summary != "" ? " - " + s.Summary : ""); var ts = g.MeasureString(t, Draw.fSmall, (int)(w - 16 * S));
                        Draw.LvDot(g, Math.Min(2, s.State == 3 ? 2 : s.State), x, y + 5 * S, 8 * S, 8 * S);
                        using (var tb = new SolidBrush(Theme.LvText(Math.Min(2, s.State == 3 ? 2 : s.State)))) Draw.Str(g, t, Draw.fSmall, tb, new RectangleF(x + 16 * S, y, w - 16 * S, Math.Min(ts.Height, 54 * S) + 2)); y += Math.Min(ts.Height, 54 * S) + 8 * S;
                    }
                }
                if (live.Done)
                {
                    y += 6 * S; float bx = x; string folder = live.Rec.Folder;
                    if (folder != "" && File.Exists(Path.Combine(folder, "report.html"))) bx = FlowBtn(g, flowSide, L.T("Open the report"), bx, y, false, delegate { Program.Explorer("\"" + Path.Combine(folder, "report.html") + "\""); });
                    FlowBtn(g, flowSide, L.T("All outputs"), bx, y, false, delegate { flowKeptFilter = live.Name; flowKeptSel = folder; FlowViewSet("out"); }); y += 46 * S;
                    Draw.Str(g, L.T("Pick a step to change it; the results stay until the steps change."), Draw.fSmall, mut, new RectangleF(x, y, w, 40 * S)); y += 44 * S;
                }
                else { Draw.Str(g, L.T("The steps stay on screen while it runs. Each run is kept in Outputs."), Draw.fSmall, mut, new RectangleF(x, y, w, 40 * S)); y += 44 * S; }
            }
            return y;
        }

        // ---------------------------------------------------------------- the shell's side: the marker, and $LEVEL
        int FlowStepCmd(List<string> args, ShCtx c)
        {
            int keep = Env.LastExit; var live = tFlow; if (live == null || args.Count == 0) return keep;
            lock (live.L)
            {
                int n; bool num = int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                if (num && args.Count > 1 && (args[1] == "yes" || args[1] == "no"))
                {
                    if (live.Cur == n) FlowClose(live, keep, true);
                    Flows.Step s; if (live.Steps.TryGetValue(n, out s)) { s.Branch = args[1]; s.Summary = args[1] == "yes" ? L.T("went the Yes way") : L.T("went the No way"); }
                    live.Cur = -1; return keep;
                }
                if (live.Cur >= 0) FlowClose(live, keep, false);
                if (num && live.Steps.ContainsKey(n))
                {
                    live.Cur = n; live.CurAt = DateTime.Now; live.CurLv = -1; live.CurSumLv = -1; live.CurSum = "";
                    lock (c.Job.Saved) live.OutAt = c.Job.Saved.Length;
                }
            }
            return keep;
        }
        void FlowClose(FlowLive live, int exit, bool decision)
        {
            Flows.Step s; if (!live.Steps.TryGetValue(live.Cur, out s)) { live.Cur = -1; return; }
            string kind = live.Kinds[live.Cur]; s.Times++; s.Secs += (DateTime.Now - live.CurAt).TotalSeconds;
            /* a decision is never a finding of its own - the step it read was; a message, a wait or a loop is fine */
            int st = decision || kind == "say" || kind == "wait" || kind == "set" || kind == "repeat" || kind == "each" ? 0 : live.CurLv >= 0 ? live.CurLv : exit == 0 ? 0 : 3;
            s.State = s.Times > 1 && s.State >= 0 ? Math.Max(s.State, st) : st;
            string sum = live.CurSum;
            if (sum == "" && !decision)
            {
                string outp; lock (live.Job.Saved) outp = live.Job.Saved.Length > live.OutAt ? live.Job.Saved.ToString(live.OutAt, Math.Min(live.Job.Saved.Length - live.OutAt, 20000)) : "";
                sum = outp.Replace("\r", "").Split('\n').Select(z => z.Trim()).Where(z => z != "" && !z.StartsWith("done in ", StringComparison.Ordinal) && !z.StartsWith("==", StringComparison.Ordinal) || kind == "say" && z != "").LastOrDefault() ?? "";
                if (kind == "say") sum = outp.Trim();
            }
            if (!decision && sum != "") s.Summary = Draw.Trunc(sum, 120);
            live.Cur = -1;
        }
        // after every tool: $LEVEL, and the open step's worst level and line
        internal static bool CouldntCheck(List<string[]> res) { return res != null && res.Any(r => r != null && r.Length > 4 && r[4] == "u") && !res.Any(r => r != null && r.Length > 2 && (r[0] == "0" || r[0] == "1" || r[0] == "2")); }
        void ToolLevel(Tool t, List<string[]> res, int forced)
        {
            int lv = forced >= 0 ? forced : 0; string sum = "";
            if (res != null)
            {
                var rows = res.Where(r => r != null && r.Length > 2 && (r[0] == "0" || r[0] == "1" || r[0] == "2") && !IsSecretRow(r)).ToList();
                if (rows.Count == 0 && forced < 0 && CouldntCheck(res)) lv = -1;   /* nothing judged and a part that couldn't be read: not "fine" */
                if (rows.Count > 0) { lv = rows.Max(r => r[0][0] - '0'); var w = lv > 0 ? rows.First(r => r[0][0] - '0' == lv) : rows[0]; sum = ((w[1] ?? "") + ((w[2] ?? "") != "" ? ": " + Draw.Trunc(w[2], 60) : "")).Trim(); }   /* a finding: the worst row; all fine: the first (the headline) */
            }
            lock (Env.Vars) Env.Vars["LEVEL"] = lv.ToString(CultureInfo.InvariantCulture);
            var live = tFlow; if (live == null) return;
            lock (live.L) { live.CurLv = Math.Max(live.CurLv, lv); if (sum != "" && lv >= live.CurSumLv) { live.CurSum = sum; live.CurSumLv = lv; } }
        }

        // ---------------------------------------------------------------- a PDF of a run (Windows' own Microsoft Print to PDF)
        bool FlowPdfFromFolder(string folder)
        {
            try
            {
                var j = AdeeboMeter.Json.Parse(File.ReadAllText(Path.Combine(folder, "results.json"))) as Dictionary<string, object>; if (j == null) return false;
                Func<Dictionary<string, object>, string, string> V = (d, k) => { object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; };
                var r = new Flows.Rec { Flow = V(j, "flow"), Why = V(j, "why") }; DateTime t; if (DateTime.TryParseExact(V(j, "started"), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) r.Start = t;
                double secs; double.TryParse(V(j, "seconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out secs); r.Secs = secs;
                object so; if (j.TryGetValue("steps", out so) && so is List<object>) foreach (var d in ((List<object>)so).OfType<Dictionary<string, object>>()) { string res = V(d, "result"); r.Steps.Add(new Flows.Step { Title = V(d, "title"), Cmd = V(d, "command"), Summary = V(d, "summary"), State = res == "fine" ? 0 : res == "worth a look" ? 1 : res == "problem" ? 2 : res == "didn't work" ? 3 : res == "skipped" ? 4 : -1, Inherited = V(d, "inherited").Equals("true", StringComparison.OrdinalIgnoreCase) }); }
                string res0 = V(j, "result"); r.Worst = res0 == "fine" ? 0 : res0 == "worth a look" ? 1 : res0 == "problem" ? 2 : res0 == "didn't work" ? 3 : -1;   /* QA r3 BUG-37: the run's own state, for its summary */
                string of = Path.Combine(folder, "output.txt"); r.Output = File.Exists(of) ? File.ReadAllText(of) : "";
                return FlowPdfSafe(r, Path.Combine(folder, "report.pdf"));
            }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }
        // 21 Dec (a timeout everywhere): printing waits on Windows' print spooler, which can hang - always on a thread of its own
        // (printing wants STA), at most 90 s; a stuck one is left behind and the answer is "didn't make it"
        static bool FlowPdfSafe(Flows.Rec r, string pdf)
        {
            bool ok = false; var done = new ManualResetEventSlim(false);
            var th = new Thread(() => { try { ok = FlowPdf(r, pdf); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("flow pdf: " + e.Message); } finally { try { done.Set(); } catch (ObjectDisposedException) { } } }) { IsBackground = true, Name = "flow pdf" };
            th.SetApartmentState(ApartmentState.STA); th.Start();
            if (!done.Wait(90000)) { Program.Log("flow pdf: the print spooler didn't answer in 90 s - left"); return false; }
            done.Dispose(); return ok;
        }
        static bool FlowPdf(Flows.Rec r, string pdf)
        {
            if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains("Microsoft Print to PDF")) return false;
            var lines = new List<Tuple<string, int>> { Tuple.Create(r.Flow, 2), Tuple.Create(r.Start.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " · " + r.Why + " · " + Flows.Found(r), 0), Tuple.Create("", 0) };
            foreach (var s in r.Steps) { lines.Add(Tuple.Create((s.State == 0 ? "[ok] " : s.State == 1 ? "[!]  " : s.State == 2 || s.State == 3 ? "[!!] " : "     ") + s.Title + " - " + Flows.StateWord(s.State), 1)); if (s.Summary != "") lines.Add(Tuple.Create("      " + s.Summary, 0)); }
            lines.Add(Tuple.Create("", 0)); lines.Add(Tuple.Create("Output", 1));
            foreach (var ln in (r.Output ?? "").Replace("\r", "").Split('\n').Take(3000)) lines.Add(Tuple.Create(ln.Length > 110 ? ln.Substring(0, 110) : ln, 3));
            using (var pd = new PrintDocument())
            using (var f0 = new Font("Segoe UI", 9f)) using (var f1 = new Font("Segoe UI", 10f, FontStyle.Bold)) using (var f2 = new Font("Segoe UI", 16f, FontStyle.Bold)) using (var f3 = new Font("Consolas", 8f))
            {
                pd.PrinterSettings.PrinterName = "Microsoft Print to PDF"; pd.PrinterSettings.PrintToFile = true; pd.PrinterSettings.PrintFileName = pdf; pd.DocumentName = r.Flow; pd.PrintController = new StandardPrintController();
                int at = 0;
                pd.PrintPage += (s, e) =>
                {
                    float y = e.MarginBounds.Top;
                    while (at < lines.Count)
                    {
                        var l = lines[at]; var f = l.Item2 == 2 ? f2 : l.Item2 == 1 ? f1 : l.Item2 == 3 ? f3 : f0; float h = f.GetHeight(e.Graphics) + 2;
                        if (y + h > e.MarginBounds.Bottom) break;
                        Draw.Str(e.Graphics, l.Item1, f, Brushes.Black, e.MarginBounds.Left, y); y += h; at++;
                    }
                    e.HasMorePages = at < lines.Count;
                };
                pd.Print();
            }
            for (int i = 0; i < 30 && !File.Exists(pdf); i++) Thread.Sleep(100);
            return File.Exists(pdf);
        }
    }
}
