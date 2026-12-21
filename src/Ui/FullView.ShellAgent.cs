// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== the Terminal with no window: agents and Ask - 21 Dec (Adeeb)
    // An agent's `shell` tool and Ask's orders (AppTools.Shell) run one line or script here: the same shell as the person's
    // Terminal, with no window - its output collected as text, a time limit (then Ctrl+C), and each session its own folder,
    // variables and functions, never the person's. What a line needs is read from the shell's own knowledge of each command
    // before it runs (look, test traffic, act), and the same knowledge holds it while it runs: a write without the person's yes
    // is refused, writes stay inside /data, and nothing that needs the window (an editor, a page, a background job) starts.
    //
    //   agent / Ask --> AppTools.Shell (level, allowance, the yes) --> AgentShell (no window) --> ShRunText --> text + data
    sealed partial class FullView
    {
        // what one run may do; set on the run's thread (and handed to parallel's workers)
        sealed class ShAgent { public bool Act, Traffic; public readonly List<object> Tools = new List<object>(); }
        [ThreadStatic] static ShAgent tAgent;
        [ThreadStatic] static bool tReading;   /* AgentNeeds is reading a line before it runs (on a copy of the session) */
        static readonly Dictionary<string, ShEnv> agentEnvs = new Dictionary<string, ShEnv>(StringComparer.Ordinal);
        static readonly Dictionary<string, DateTime> agentUsed = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        const int AgentMaxOut = 60000;   /* characters of output handed back; the rest is cut and said so */

        static ShEnv AgentEnv(string session)
        {
            lock (agentEnvs)
            {
                ShEnv e;
                if (!agentEnvs.TryGetValue(session, out e))
                {
                    if (agentEnvs.Count >= 16) { var old = agentUsed.OrderBy(kv => kv.Value).First().Key; agentEnvs.Remove(old); agentUsed.Remove(old); }
                    e = new ShEnv(); agentEnvs[session] = e;
                }
                agentUsed[session] = DateTime.UtcNow; return e;
            }
        }
        /* an agent that left: its folder and variables go with it */
        internal static void AgentForget(string session) { lock (agentEnvs) { agentEnvs.Remove(session); agentUsed.Remove(session); } }

        // ---------------------------------------------------------------- what a line needs, before it runs
        // 0 look, 1 test traffic, 2 act (writes or changes something, or the person's yes is part of the command). A script is its
        // worst line; what can't be read for sure (a command named by a variable, a script that can't be opened) is act.
        internal const int NeedTraffic = 1, NeedAct = 2;
        internal int AgentNeeds(string session, string text, out string why)
        {
            if (shTools == null) shTools = Tools2();
            var saved = tEnv; tEnv = AgentEnv(session).Clone(); tReading = true;   /* a copy: the read may follow a cd */
            try { var w = new List<string>(); int n = NeedsOf(text, 0, w); why = string.Join("; ", w.Distinct().Take(4)); return n; }
            finally { tEnv = saved; tReading = false; }
        }
        int NeedsOf(string text, int depth, List<string> why)
        {
            if (depth > 4) { why.Add("nested too deep to read"); return NeedAct; }
            NSeq prog;
            try { prog = new Parser(Lex((text ?? "").Replace("\r", ""))).List(); }
            catch (FormatException) { return 0; }   /* it won't run either: the shell says why */
            return NeedsNode(prog, depth, why);
        }
        int NeedsNode(Node n, int depth, List<string> why)
        {
            if (n == null) return 0;
            int r = 0;
            var seq = n as NSeq; if (seq != null) { foreach (var it in seq.Items) r |= NeedsNode(it, depth, why); return r; }
            var ao = n as NAndOr; if (ao != null) { foreach (var it in ao.Parts) r |= NeedsNode(it, depth, why); return r; }
            var p = n as NPipe; if (p != null) { if (p.Bg) { why.Add("a background job (&)"); r |= NeedAct; } foreach (var it in p.Cmds) r |= NeedsNode(it, depth, why); return r; }
            var f = n as NFor; if (f != null) { r |= NeedsWords(f.In, depth, why); return r | NeedsNode(f.Body, depth, why); }
            var wh = n as NWhile; if (wh != null) return NeedsNode(wh.Cond, depth, why) | NeedsNode(wh.Body, depth, why);
            var nf = n as NIf; if (nf != null) { foreach (var x in nf.Conds) r |= NeedsNode(x, depth, why); foreach (var x in nf.Bodies) r |= NeedsNode(x, depth, why); return r | NeedsNode(nf.Else, depth, why); }
            var cs = n as NCase; if (cs != null) { foreach (var arm in cs.Arms) r |= NeedsNode(arm.Value, depth, why); return r; }
            var fn = n as NFunc; if (fn != null) return NeedsNode(fn.Body, depth, why);
            var gr = n as NGroup; if (gr != null) return NeedsNode(gr.Body, depth, why);
            var sh = n as NSubshell; if (sh != null) return NeedsNode(sh.Body, depth, why);
            var rd = n as NRedir; if (rd != null) return NeedsRedirs(rd.Redirs, why) | NeedsNode(rd.Inner, depth, why);
            var cmd = n as NCmd; if (cmd == null) return 0;
            r |= NeedsRedirs(cmd.Words, why) | NeedsWords(cmd.Words, depth, why);
            var words = new List<Tok>(); bool skipNext = false;
            foreach (var t in cmd.Words) { if (skipNext) { skipNext = false; continue; } if (t.Op != null) { skipNext = NeedsTarget(t.Op); continue; } if (t.Arr == null) words.Add(t); }
            int k = 0; while (k < words.Count && !words[k].Q && Regex.IsMatch(words[k].W ?? "", @"^[A-Za-z_][A-Za-z0-9_]*(\[[^\]]*\])?\+?=")) k++;   /* NAME=value before the command */
            if (k >= words.Count) return r;
            string name = words[k].W ?? "";
            if (name.Contains("$") || name.Contains("`")) { why.Add("a command named by a variable"); return r | NeedAct; }
            var args = words.Skip(k + 1).Select(t => t.W ?? "").ToList();
            return r | CmdNeeds(name, args, depth, why);
        }
        // > file, >> file, &> file, 2> file: writing (to /dev/null writes nothing)
        static int NeedsRedirs(List<Tok> toks, List<string> why)
        {
            for (int i = 0; i < toks.Count; i++)
            {
                string op = toks[i].Op; if (op == null || !NeedsTarget(op) || op == "<" || op == "<<" || op == "<<<") continue;
                string tg = i + 1 < toks.Count ? toks[i + 1].W ?? "" : "";
                if (tg != "/dev/null") { why.Add("writes to " + tg); return NeedAct; }
            }
            return 0;
        }
        // $( ) and ` ` inside words run commands too
        int NeedsWords(List<Tok> toks, int depth, List<string> why)
        {
            int r = 0;
            foreach (var t in toks)
            {
                string w = t.W ?? ""; if (t.Raw) continue;
                for (int i = w.IndexOf("$(", StringComparison.Ordinal); i >= 0; i = w.IndexOf("$(", i + 2, StringComparison.Ordinal))
                {
                    if (i + 2 < w.Length && w[i + 2] == '(') continue;   /* $(( sum )) */
                    int d = 0, j = i + 1; for (; j < w.Length; j++) { if (w[j] == '(') d++; else if (w[j] == ')' && --d == 0) break; }
                    if (j >= w.Length) { why.Add("a $( ) that doesn't close"); return NeedAct; }
                    r |= NeedsOf(w.Substring(i + 2, j - i - 2), depth + 1, why);
                }
                int b = w.IndexOf('`'); if (b >= 0) { int e = w.IndexOf('`', b + 1); if (e < 0) { why.Add("a ` that doesn't close"); return NeedAct; } r |= NeedsOf(w.Substring(b + 1, e - b - 1), depth + 1, why); }
            }
            return r;
        }
        // the commands that write, as the shell's own code has them (each goes through Writable); the Linux-style network commands
        // and the Toolbox tool each stands for (that tool's own "what it sends"); the commands that run other commands
        static readonly HashSet<string> ShWriteCmds = new HashSet<string> { "cp", "mv", "rm", "rmdir", "mkdir", "touch", "tee", "split", "nano", "vim", "vi", "allow", "numbers" };
        static readonly Dictionary<string, string> ShNetTwin = new Dictionary<string, string> { { "nc", "port" }, { "netcat", "port" }, { "ncat", "port" }, { "telnet", "port" }, { "openssl", "https" }, { "whois", "rdap" }, { "iperf3", "iperf" }, { "nslookup", "dig" }, { "host", "dig" }, { "traceroute", "mtr" }, { "tracepath", "mtr" } };
        static readonly HashSet<string> ShRunsOthers = new HashSet<string> { "parallel", "xargs", "watch", "time", "eval", "sh", "bash", "command", "builtin", "exec", "nice", "timeout" };
        int CmdNeeds(string name, List<string> args, int depth, List<string> why)
        {
            string low = name.ToLowerInvariant();
            Node fb; lock (Env.Vars) Env.Funcs.TryGetValue(name, out fb);
            if (fb != null) return depth > 4 ? NeedAct : NeedsNode(fb, depth + 1, why);
            string al = AliasOf(name);
            if (al != null) return NeedsOf(al + " " + string.Join(" ", args), depth + 1, why);
            if (low == "source" || low == "." || low.EndsWith(".sh", StringComparison.Ordinal) || low.StartsWith("./", StringComparison.Ordinal))
            {
                string f = low == "source" || low == "." ? args.FirstOrDefault() : name;
                string real = f == null ? null : Real(Abs(f)); string text = null;
                try { if (real != null && File.Exists(real) && new FileInfo(real).Length < 1048576) text = File.ReadAllText(real); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (text == null) { why.Add("a script that can't be read first (" + (f ?? "?") + ")"); return NeedAct; }
                return NeedsOf(text, depth + 1, why);
            }
            if (ShRunsOthers.Contains(low))
            {
                var rest = args.ToList(); int cut = rest.IndexOf(":::"); if (cut >= 0) rest = rest.Take(cut).ToList();
                while (rest.Count > 0 && rest[0].StartsWith("-", StringComparison.Ordinal)) { rest.RemoveAt(0); if (rest.Count > 0 && Regex.IsMatch(rest[0], @"^\d+(\.\d+)?$")) rest.RemoveAt(0); }
                if (low == "timeout" && rest.Count > 0 && Regex.IsMatch(rest[0], @"^\d")) rest.RemoveAt(0);
                if (rest.Count == 0) return 0;
                return NeedsOf(string.Join(" ", rest.Select(z => z.Contains(" ") ? "'" + z.Replace("'", "'\\''") + "'" : z)).Replace("{}", "x"), depth + 1, why);
            }
            { int an = AppCmdNeeds(low, args, why); if (an >= 0) return an; }
            if (tReading && low == "cd" && args.Count > 0 && !args[0].Contains("$")) { try { string to = args[0] == "-" ? Env.Prev : Abs(args[0]); Env.Prev = Env.Cwd; Env.Cwd = to; } catch (Exception e) { if (e is OutOfMemoryException) throw; } return 0; }   /* the read follows cd, so a script named after it is found */
            if (ShWriteCmds.Contains(low))
            {
                /* a write that can only land outside /data and the allowed folders: refused before anyone is asked (no yes lifts it) */
                var files = args.Where(z => !z.StartsWith("-", StringComparison.Ordinal) && z.IndexOfAny(new[] { '$', '*', '?', '`' }) < 0).ToList();
                var targets = low == "cp" ? files.Skip(Math.Max(0, files.Count - 1)).ToList() : low == "rm" || low == "rmdir" || low == "mkdir" || low == "touch" || low == "mv" || low == "tee" ? files : new List<string>();
                foreach (var f in targets)
                {
                    string real; try { real = Real(Abs(f)); } catch (Exception e) { if (e is OutOfMemoryException) throw; continue; }
                    if (real == null || !InWritable(real)) { why.Add(NeverMark + low + ": " + f + " is outside /data - read-only, it won't be written"); return NeedAct; }
                }
                why.Add(low + " changes files"); return NeedAct;
            }
            if (low == "sed" && args.Any(z => z == "-i" || (z.StartsWith("-i", StringComparison.Ordinal) && z.Length <= 6))) { why.Add("sed -i changes a file"); return NeedAct; }
            if (low == "uniq" && args.Count(z => !z.StartsWith("-", StringComparison.Ordinal)) >= 2) { why.Add("uniq writes its second file"); return NeedAct; }
            if (low == "tool" && args.Count > 0) return CmdNeeds(args[0], args.Skip(1).ToList(), depth, why);
            if (low == "whatswrong" || low == "diagnose" || low == "checkup") { if (low == "checkup" && (args.Count == 0 || args[0] == "list")) return 0; why.Add(low + " measures the network"); return NeedTraffic; }
            string twin; string id = ShNetTwin.TryGetValue(low, out twin) ? twin : low;
            var t = shTools.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            if (t == null && twin != null) { why.Add(low + " sends traffic"); return NeedTraffic; }
            if (t == null) return 0;
            { int wn = WriterNeeds(t.Id, args, why); if (wn >= 0) return wn; }
            return ToolNeeds(t, why);
        }
        // a Toolbox tool: the same knowledge as its hover card (ToolSends) and the Traffic Lab's tick
        /* a Toolbox tool that changes something (ToolChanges: a file, a setting, the certificate store, another device): act. One
           that changes only with some inputs (ToolChangesWhen) is read from the line where it can be (RemoteLocked's inputs,
           netsnap save, httpreq's method); where it can't, it is asked */
        static int WriterNeeds(string id, List<string> args, List<string> why)
        {
            string ch = ToolChanges(id); if (ch == null || ch == "none") return -1;
            string when = ToolChangesWhen(id); int[] locked; bool does;
            if (when == "") does = true;
            else if (RemoteLocked.TryGetValue(id, out locked)) does = locked.Any(i => i < args.Count && args[i].Trim() != "");
            else if (id == "netsnap") does = args.Any(a => string.Equals(a, "save", StringComparison.OrdinalIgnoreCase));
            else if (id == "httpreq") does = args.Any(a => Regex.IsMatch(a, @"^(POST|PUT|PATCH|DELETE)$", RegexOptions.IgnoreCase));
            else does = true;
            if (!does) return -1;
            if (why != null) why.Add(id + " changes something (" + ch.Replace('_', ' ') + (when != "" ? ", " + when : "") + ")");
            return NeedAct;
        }
        /* an am question that keeps a note or a snapshot in AdeeboMeter's own history (Memory.Changes): an agent may, with no yes
           (Adeeb, 21 Dec 2026); the catalog says so (changes: app_note) */
        internal static bool AmKeeps(string q) { return Memory.Changes.ContainsKey(q); }
        static int ToolNeeds(Tool t, List<string> why)
        {
            { string ch = ToolChanges(t.Id); if (ch != null && ch != "none" && ToolChangesWhen(t.Id) == "") { if (why != null) why.Add(t.Id + " changes something (" + ch.Replace('_', ' ') + ")"); return NeedAct; } }
            if (LabGate.Contains(t.Id) || SenderGate.Contains(t.Id) || t.Id == "sweep") { if (why != null) why.Add(t.Id + " sends test traffic you build - the person says yes"); return NeedAct; }
            string sends = ToolSends(t);
            if (sends.StartsWith("nothing", StringComparison.Ordinal)) return 0;
            if (why != null) why.Add(t.Id + " sends " + sends);
            return NeedTraffic;
        }
        internal static string NeedName(int n) { return (n & NeedAct) != 0 ? "act" : (n & NeedTraffic) != 0 ? "traffic" : "look"; }

        // ---------------------------------------------------------------- held while it runs (the read above can be fooled by a
        // variable; this can't): Dispatch asks AgentGate for every command, InWritable refuses a write without act
        string AgentGate(string low, List<string> args)
        {
            var ag = tAgent; if (ag == null) return null;
            switch (low)
            {
                case "nano": case "vim": case "vi": case "less": case "more": return low + ": needs the person's screen - here use cat, head or tail; write with echo ... > /data/file";
                case "open": case "lab": case "clear": case "cls": case "copy": return low + ": works on AdeeboMeter's window, which this shell doesn't have";
                case "allow": return "allow: which folders the Terminal may change is the person's own choice, made in the Terminal";
                case "numbers": return "numbers: a setting of the person's Terminal";
                case "alias": case "unalias": if (args.Count > 0 && (low == "unalias" || args.Any(z => z.Contains("=")))) return low + ": aliases are shared with the person's Terminal - define a function instead (name() { ...; })"; break;
                case "top": case "htop": if (!args.Contains("-n") && !args.Contains("-b")) return low + ": runs until stopped - use top -b -n 1 (or ps --sort=cpu)"; break;
            }
            var w = new List<string>(); int need = CmdNeeds(low, args, 3, w);
            if ((need & NeedAct) != 0 && !ag.Act) return low + ": not run - " + (w.FirstOrDefault() ?? "it changes something") + ", and this run wasn't allowed to act";
            if ((need & NeedTraffic) != 0 && !ag.Traffic && !ag.Act) return low + ": not run - it sends test traffic, which this run wasn't cleared for";
            return null;
        }
        static string AliasOf(string n) { string v; lock (shAliases) shAliases.TryGetValue(n, out v); return v; }
        static bool AgentRun { get { return tAgent != null; } }
        static bool AgentMayWrite { get { return tAgent == null || tAgent.Act; } }

        // ---------------------------------------------------------------- one run: no window, a time limit, its own state
        internal Dictionary<string, object> AgentShell(string session, string text, int timeoutS, bool act, bool traffic, Func<bool> alive)
        {
            if (shTools == null) shTools = Tools2();
            var env = AgentEnv(session);
            if (!System.Threading.Monitor.TryEnter(env, 3000)) return new Dictionary<string, object> { { "exit", 2.0 }, { "out", "busy: this session's last command is still running - wait for it, or give it a shorter timeout_s" }, { "cwd", env.Cwd }, { "truncated", false } };
            try
            {
                var job = new ShJob { Id = 0, Cmd = "agent" };
                var cap = new ShOut { Cap = new StringBuilder(), Job = job }; cap.ErrCap = cap.Cap;
                var ag = new ShAgent { Act = act, Traffic = traffic };
                int ex = 0;
                var th = new Thread(() =>
                {
                    tEnv = env; tAgent = ag;
                    try { ex = ShRunText(text, new ShCtx { Job = job, Out = cap, Yes = act }); }
                    catch (ShCancel) { ex = 130; }
                    catch (ShFlow fl) { ex = fl.Code; }
                    catch (ShTooBig e) { lock (cap.Cap) cap.Cap.Append("\n" + e.Message + "\n"); ex = 2; }
                    catch (OutOfMemoryException) { GC.Collect(); lock (cap.Cap) cap.Cap.Append("\nran out of memory - stopped\n"); ex = 2; }
                    catch (Exception e) { Program.Log("agent shell: " + e); lock (cap.Cap) cap.Cap.Append("\nshell: " + e.Message + "\n"); ex = 2; }
                    finally { tAgent = null; tEnv = null; }
                }, 16 * 1024 * 1024) { IsBackground = true, Name = "agent shell" };
                var sw = System.Diagnostics.Stopwatch.StartNew(); th.Start();
                string stopped = null;
                while (!th.Join(250))
                {
                    if (sw.Elapsed.TotalSeconds >= timeoutS) { stopped = "timed out after " + timeoutS + " s - stopped (Ctrl+C)"; break; }
                    if (alive != null && !alive()) { stopped = "cancelled - stopped (Ctrl+C)"; break; }
                }
                if (stopped != null)
                {
                    job.Cancel = true; job.CancelAt = DateTime.UtcNow; lock (job.Runs) foreach (var r in job.Runs) r.Stop = true;
                    if (!th.Join(15000)) job.Abandoned = true;
                    if (ex == 0) ex = 130;
                }
                string outp; lock (cap.Cap) outp = cap.Cap.ToString();
                outp = ShScrub(outp); bool cut = outp.Length > AgentMaxOut;
                if (cut) outp = outp.Substring(0, AgentMaxOut) + "\n... cut here (" + outp.Length.ToString(CultureInfo.InvariantCulture) + " characters in all) - narrow it with grep, head or tail, or write it to /data and read it in parts\n";
                if (stopped != null) outp += (outp == "" || outp.EndsWith("\n", StringComparison.Ordinal) ? "" : "\n") + "^C " + stopped + "\n";
                var res = new Dictionary<string, object> { { "exit", (double)ex }, { "out", outp }, { "cwd", env.Cwd }, { "truncated", cut } };
                if (stopped != null) res["stopped"] = stopped;
                List<object> tools; lock (ag.Tools) tools = ag.Tools.ToList();
                if (tools.Count > 0)
                {
                    /* the worst finding on top, for a planner: verdict and level ('bad' stops it early - MindBot's investigate) */
                    var vs = tools.OfType<Dictionary<string, object>>().Select(t => t.ContainsKey("verdict") ? t["verdict"] as string : null).Where(v => v != null).ToList();
                    string lvl = vs.Contains("problem") ? "bad" : vs.Contains("worth a look") ? "warn" : vs.Contains("fine") ? "fine" : "unknown";
                    var top = tools.OfType<Dictionary<string, object>>().FirstOrDefault(t => (t.ContainsKey("verdict") ? t["verdict"] as string : "") == (lvl == "bad" ? "problem" : lvl == "warn" ? "worth a look" : "fine"));
                    var data = new Dictionary<string, object> { { "level", lvl }, { "verdict", top != null && top.ContainsKey("headline") ? top["headline"] : "" }, { "tools", tools } };
                    /* one tool: its fields at the top too, where a planner reads a command's outputs */
                    if (tools.Count == 1 && tools[0] is Dictionary<string, object>) foreach (var kv in (Dictionary<string, object>)tools[0]) if (!data.ContainsKey(kv.Key) && kv.Key != "headline") data[kv.Key] = kv.Value;
                    res["data"] = data;
                }
                else
                {
                    /* a command that answers in JSON (am, --json): that JSON is its data */
                    string t = outp.Trim();
                    if (!cut && stopped == null && t.Length > 1 && (t[0] == '{' || t[0] == '[')) { object j = null; try { j = AdeeboMeter.Json.ParseWhole(t); } catch (Exception e) { if (e is OutOfMemoryException) throw; } if (j is Dictionary<string, object>) res["data"] = j; else if (j is List<object>) res["data"] = new Dictionary<string, object> { { "items", j } }; }
                }
                return res;
            }
            finally { System.Threading.Monitor.Exit(env); }
        }

        // ---------------------------------------------------------------- what a tool found, as fields a planner can combine
        // Every row the tool returns ({lv, name, val}) becomes a field: its name in snake case and its value - a number with a
        // unit gets the unit in its name (Average 12.3 ms -> average_ms: 12.3). The worst level is the verdict.
        void AgentNote(string tool, List<string[]> rows, List<PathTools.Hop> hops)
        {
            var ag = tAgent; if (ag == null || rows == null) return;
            var fields = new Dictionary<string, object>(StringComparer.Ordinal); var list = new List<object>(); int worst = -1; string headline = "";
            foreach (var r in rows.Where(x => x != null && x.Length > 2 && !IsSecretRow(x)))
            {
                int lv; if (!int.TryParse(r[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) lv = 3;
                list.Add(new Dictionary<string, object> { { "level", (double)lv }, { "name", r[1] }, { "value", r[2] } });
                if (lv < 0 || r[1] == "") continue;
                if (lv <= 2 && lv > worst) { worst = lv; headline = r[1] + ": " + r[2]; }
                Field(fields, r[1], r[2]);
            }
            var o = new Dictionary<string, object> { { "tool", tool }, { "verdict", worst == 2 ? "problem" : worst == 1 ? "worth a look" : worst == 0 ? "fine" : "not measured" }, { "headline", headline }, { "fields", fields }, { "rows", list.Take(80).ToList() } };
            if (hops != null) o["hops"] = hops.ToList().Select(h => (object)new Dictionary<string, object> { { "hop", (double)h.N }, { "address", h.Ip }, { "loss_pct", h.Sent > 0 ? Math.Round(100.0 * h.Lost / h.Sent, 1) : 0.0 }, { "sent", (double)h.Sent }, { "avg_ms", h.Sent - h.Lost > 0 ? Math.Round(h.Sum / (h.Sent - h.Lost), 1) : -1.0 }, { "best_ms", Num(h.Best) }, { "worst_ms", Num(h.Worst) } }).ToList();
            lock (ag.Tools) if (ag.Tools.Count < 50) ag.Tools.Add(o);
        }
        // What's wrong? from the shell: its finding, level, what was seen and the next steps
        void AgentNoteDiag(string flow, int lv, string finding, List<string[]> observed, List<string> next)
        {
            var ag = tAgent; if (ag == null) return;
            var fields = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var o in observed) if (o.Length > 3) Field(fields, o[2], o[3]);
            var d = new Dictionary<string, object> { { "tool", "whatswrong " + flow }, { "verdict", lv == 2 ? "problem" : lv == 1 ? "worth a look" : lv == 0 ? "fine" : "not measured" }, { "headline", finding }, { "fields", fields },
                { "observed", observed.Where(o => o.Length > 3).Select(o => (object)new Dictionary<string, object> { { "level", o[1] }, { "name", o[2] }, { "value", o[3] } }).ToList() }, { "next", next.Select(x => (object)x).ToList() } };
            lock (ag.Tools) if (ag.Tools.Count < 50) ag.Tools.Add(d);
        }
        static double Num(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? -1 : Math.Round(v, 1); }
        static void Field(Dictionary<string, object> f, string name, string val)
        {
            string key = Regex.Replace((name ?? "").ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_'); if (key == "") return;
            var m = Regex.Match(val ?? "", @"^\s*(-?\d[\d,]*(?:\.\d+)?)\s*(ms|%|Mbps|Mbit/s|Mb/s|Gbps|MB/s|KB/s|MB|GB|KB|s|dBm|hops?)?(?![A-Za-z])", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                double d;
                if (double.TryParse(m.Groups[1].Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                {
                    string u = m.Groups[2].Value.ToLowerInvariant();
                    string suf = u == "" ? "" : u == "%" ? "_pct" : u.StartsWith("hop", StringComparison.Ordinal) ? "_hops" : u == "mbit/s" || u == "mb/s" && m.Groups[2].Value == "Mb/s" ? "_mbps" : "_" + u.Replace("/", "p");
                    if (!key.EndsWith(suf, StringComparison.Ordinal)) key += suf;
                    if (!f.ContainsKey(key)) { f[key] = d; f[key + "_text"] = val; }
                    return;
                }
            }
            if (!f.ContainsKey(key)) f[key] = val ?? "";
        }

        // ---------------------------------------------------------------- the catalog: every tool and command, as the shell knows it
        // for a planner (MindBot) and agents: name, group, what it answers, typed inputs, what it needs, how long it takes, the
        // fields it gives (from its example rows in knowledge/examples.txt) and its neighbours in the same group
        internal List<object> AgentCatalog()
        {
            if (shTools == null) shTools = Tools2();
            var list = new List<object>();
            foreach (var t in shTools)
            {
                var te = Explain.Term("tb." + t.Id);
                string answers = te != null && !string.IsNullOrEmpty(te.Tag) ? te.Tag : te != null && !string.IsNullOrEmpty(te.What) ? te.What : L.T(t.Title);
                var ins = new List<object>(); var ex = Examples.Get(t.Id);
                for (int i = 0; i < t.Inputs.Length; i++)
                {
                    string inp = t.Inputs[i]; if (inp == "") continue;
                    int dash = inp.IndexOf(" - ", StringComparison.Ordinal); string lab = BoxLabel(inp), hint = dash > 0 ? inp.Substring(dash + 3) : "";
                    var d = new Dictionary<string, object> { { "name", Regex.Replace(lab.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_') }, { "label", lab }, { "type", InputType(inp) }, { "hint", hint }, { "optional", inp.IndexOf("optional", StringComparison.OrdinalIgnoreCase) >= 0 || inp.IndexOf("empty", StringComparison.OrdinalIgnoreCase) >= 0 } };
                    if (ex != null && i < ex.In.Length && ex.In[i] != "") d["example"] = ex.In[i];
                    if (SecretInput(inp)) d["secret"] = true;
                    var choices = InputChoices(inp); if (choices.Count > 0) d["choices"] = choices.Cast<object>().ToList();
                    ins.Add(d);
                }
                var outs = new List<object>();
                if (ex != null) foreach (var r in ex.Rows.Where(r => r[0] != "-1" && r[1] != "")) { var f = new Dictionary<string, object>(); Field(f, r[1], r[2]); var k = f.Keys.FirstOrDefault(z => !z.EndsWith("_text", StringComparison.Ordinal)); if (k != null && !Regex.IsMatch(k, @"\d+_\d+") && !outs.Contains(k) && outs.Count < 24) outs.Add(k); }
                int need = ToolNeeds(t, null);
                list.Add(new Dictionary<string, object> {
                    { "name", t.Id }, { "kind", "tool" }, { "group", GroupName(t.Group) }, { "title", L.T(t.Title) }, { "answers", answers },
                    { "what", ToolWhat(t.Id, L.T(t.Title), t.Group) }, { "changes", ToolChanges(t.Id) ?? "none" }, { "changes_when", ToolChangesWhen(t.Id) }, { "person_only", ToolPersonOnly(t.Id) },
                    { "inputs", ins }, { "needs", NeedName(need) }, { "sends", ToolSends(t) }, { "time", ToolTakes(t) }, { "heavy", McpHeavy(t.Id) },
                    { "fields", outs }, { "related", shTools.Where(z => z.Group == t.Group && z.Id != t.Id).Take(6).Select(z => (object)z.Id).ToList() },
                    { "usage", t.Id + (t.Inputs.Length == 0 ? "" : " " + string.Join(" ", t.Inputs.Where(z => z != "").Select(z => "<" + BoxLabel(z).ToLowerInvariant().Replace(' ', '-') + ">"))) },
                    { "runs_headless", t.Do != null } });
            }
            foreach (var c in ShCmds.Distinct())
            {
                if (shTools.Any(t => string.Equals(t.Id, c, StringComparison.OrdinalIgnoreCase))) continue;
                int need = CmdNeeds(c, new List<string>(), 0, new List<string>());
                bool net = ShNetTwin.ContainsKey(c) || c == "whatswrong" || c == "diagnose" || c == "checkup" || c == "iperf3";
                list.Add(new Dictionary<string, object> { { "name", c }, { "kind", "command" }, { "group", net ? "network (Linux-style)" : "shell" }, { "needs", NeedName(need) }, { "usage", "man " + c } });
            }
            return list;
        }
        // MindBot's Host.catalog shape (ShellTool): name, group, what, inputs {name, type, required, positional, choices}, needs,
        // time_s, outputs, related - the Toolbox tools and the app's own commands, the ones with words a planner can match
        internal List<object> HostCatalog()
        {
            var list = new List<object>();
            foreach (Dictionary<string, object> d in AgentCatalog().OfType<Dictionary<string, object>>().Where(x => (string)x["kind"] == "tool" && (bool)x["runs_headless"] && !(bool)x["person_only"]))
            {
                var ins = ((List<object>)d["inputs"]).OfType<Dictionary<string, object>>().Select(i => { var x = new Dictionary<string, object> { { "name", i["name"] }, { "type", HostType((string)i["type"]) }, { "required", !(bool)i["optional"] }, { "positional", true }, { "what", i["label"] + ((string)i["hint"] == "" ? "" : " - " + i["hint"]) } }; if (i.ContainsKey("secret")) x["secret"] = true; if (i.ContainsKey("choices")) { x["type"] = "choice"; x["choices"] = i["choices"]; } return (object)x; }).ToList();
                var m = Regex.Match((string)d["time"], @"(\d+) ?s"); double ts = m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : ((string)d["time"]).StartsWith("nothing", StringComparison.Ordinal) ? 0 : ((string)d["time"]).Contains("minute") ? 60 : 3;
                var e0 = new Dictionary<string, object> { { "name", d["name"] }, { "group", d["group"] }, { "what", d["what"] + ((string)d["changes_when"] != "" ? " It changes something " + d["changes_when"] + "." : "") }, { "inputs", ins }, { "needs", d["needs"] }, { "time_s", ts }, { "outputs", d["fields"] }, { "related", d["related"] } };
                /* what it changes (ToolChanges); one that changes only with some inputs is an act for an agent too: AppDoor asks, and a line without that input needs nothing more */
                { string ch = (string)d["changes"]; if (ch != "none") { e0["changes"] = ch; e0["needs"] = "act"; e0["idempotent"] = false; } }
                /* what stays on this PC (RemoteStaysHere: the environment, the camera's apps, the browser's add-ons): personal data for AppDoor */
                if (RemoteStaysHere.Contains((string)d["name"])) e0["personal"] = true;
                list.Add(e0);
            }
            Func<string, string, bool, object> inp = (n, t, req) => new Dictionary<string, object> { { "name", n }, { "type", t }, { "required", req }, { "positional", true } };
            foreach (var kv in ShAppCmds)
            {
                var w = new List<string>(); int need = AppCmdNeeds(kv.Key, kv.Key == "fix" ? new List<string> { "flush-dns" } : new List<string> { "x" }, w);
                var ins = new List<object>(); if (kv.Value[1].Contains("<host")) ins.Add(inp("target", "target", true)); if (kv.Key == "outages") ins.Add(inp("days", "number", false)); if (kv.Key == "page") { ins.Add(inp("page", "choice", true)); ins.Add(inp("tool", "text", false)); } if (kv.Key == "appdata") ins.Add(new Dictionary<string, object> { { "name", "period" }, { "type", "choice" }, { "required", false }, { "positional", true }, { "choices", new List<object> { "today", "7d", "30d" } } });
                if (kv.Key == "fix") ins.Add(new Dictionary<string, object> { { "name", "fix" }, { "type", "choice" }, { "required", true }, { "positional", true }, { "choices", ShFixes.Select(x => (object)x).ToList() } });
                /* what it does in the words agents had for it (AppTools.Tools: when to use it and what comes back) */
                var at = AppTools.Tools.FirstOrDefault(x => x[0] == AppCmdTool(kv.Key, kv.Key == "fix" ? new List<string> { "flush-dns" } : new List<string> { "x" }));
                var ce = new Dictionary<string, object> { { "name", kv.Key }, { "group", "AdeeboMeter" }, { "what", at != null && kv.Key != "fix" ? at[1] : kv.Value[2] }, { "inputs", ins }, { "needs", NeedName(Math.Max(0, need)) }, { "time_s", need == NeedTraffic ? 30.0 : 1.0 } };
                if (need >= 0 && (need & NeedAct) != 0) { ce["changes"] = kv.Key == "fix" ? "system" : "setting"; ce["idempotent"] = kv.Key == "fix" || kv.Key == "pin" || kv.Key == "unpin"; }
                list.Add(ce);
            }
            /* what AdeeboMeter remembers: every am question from Memory's own catalog (am catalog), its inputs, needs, what it keeps
               and its fields; one that keeps something is an act for an agent */
            foreach (Dictionary<string, object> q in Memory.Catalog().OfType<Dictionary<string, object>>())
            {
                var ins = ((List<object>)q["inputs"]).OfType<Dictionary<string, object>>().Select(i => { object ty, rq, w; string t0 = i.TryGetValue("type", out ty) ? ty as string : "string";
                    return (object)new Dictionary<string, object> { { "name", i["name"] }, { "type", t0 == "number" ? "number" : t0 == "boolean" ? "bool" : "text" }, { "required", i.TryGetValue("required", out rq) && rq is bool && (bool)rq }, { "what", i.TryGetValue("what", out w) ? w : "" } }; }).ToList();
                string n = ((string)q["name"]).Substring(3);
                if (n == "differences") ins.Add(new Dictionary<string, object> { { "name", "range" }, { "type", "range" }, { "what", "a stretch of time" } });
                string ch = (string)q["changes"]; bool keeps = ch != "none";
                var e = new Dictionary<string, object> { { "name", q["name"] }, { "group", q["group"] }, { "what", q["what"] }, { "inputs", ins }, { "needs", keeps ? "act" : q["needs"] }, { "time_s", 1 }, { "outputs", q["fields"] } };
                if (keeps) { e["changes"] = "app_note"; e["idempotent"] = false; }
                list.Add(e);
            }
            /* the Terminal's own commands that are not Toolbox tools (ShCmdNeeds): the Live capture, replay, the world's outages */
            Func<string, string, List<object>, object> sc = (n, w, ins) => { string nd; ShCmdNeeds.TryGetValue(n, out nd); var e = new Dictionary<string, object> { { "name", n }, { "group", "AdeeboMeter" }, { "what", w }, { "inputs", ins }, { "needs", nd ?? "look" }, { "time_s", 2 } }; if (nd == "act") { e["changes"] = "setting"; e["idempotent"] = true; } return e; };
            list.Add(sc("capture start", "Start the Live capture page's own packet capture (needs Wireshark's tshark and Npcap); it runs until capture stop or its own limit.", new List<object>()));
            list.Add(sc("capture stop", "Stop the Live capture started with capture start.", new List<object>()));
            list.Add(sc("capture summary", "What the running or last Live capture saw, as JSON: protocols, top conversations, apps, calls, expert notes.", new List<object>()));
            list.Add(sc("replay", "Replay an incident: with no id, the incidents of the last 30 days; with one, its recorded seconds as CSV in JSON (page=N for the next 120).", new List<object> { inp("id", "number", false) }));
            list.Add(sc("worldoutages", "Internet outages around the world now (countries, networks, services) and whether this PC's provider or country is among them, as JSON. refresh asks AdeeboMeter's Live service again.", new List<object> { new Dictionary<string, object> { { "name", "refresh" }, { "type", "choice" }, { "required", false }, { "positional", true }, { "choices", new List<object> { "refresh" } } } }));
            list.Add(new Dictionary<string, object> { { "name", "whatswrong" }, { "group", "AdeeboMeter" }, { "what", "What's wrong? - the internet is down or slow (slow), a site, calls, drops, the VPN or the PC: the finding, what was seen, the next step" }, { "inputs", new List<object> { new Dictionary<string, object> { { "name", "flow" }, { "type", "choice" }, { "positional", true }, { "choices", DiagFlows.Select(x => (object)x).ToList() } }, inp("site", "target", false) } }, { "needs", "traffic" }, { "time_s", 20.0 } });
            list.Add(new Dictionary<string, object> { { "name", "status" }, { "group", "AdeeboMeter" }, { "what", "right now: the verdict and the path PC, router, provider, names, internet" }, { "inputs", new List<object>() }, { "needs", "look" }, { "time_s", 0.0 } });
            /* settings: each key as the settings file has it, with its values when it is a switch ("alerts=0|1"); never the AI assistants' own */
            var keys = Cfg.Lines().Select(l => { int e = l.IndexOf('='); return e > 0 ? new[] { l.Substring(0, e), l.Substring(e + 1) } : null; }).Where(x => x != null && !ConfigLocked(x[0])).GroupBy(x => x[0]).Select(g => g.Last()).ToList();
            list.Add(new Dictionary<string, object> { { "name", "config set" }, { "group", "Settings" }, { "what", "change one of AdeeboMeter's settings (config get lists them with their values)" }, { "inputs", new List<object> { new Dictionary<string, object> { { "name", "key" }, { "type", "choice" }, { "required", true }, { "positional", true }, { "choices", keys.Select(x => (object)(x[1] == "0" || x[1] == "1" ? x[0] + "=0|1" : x[0])).ToList() } }, inp("value", "text", true) } }, { "needs", "act" }, { "time_s", 0.0 }, { "related", new List<object> { "config get" } } });
            list.Add(new Dictionary<string, object> { { "name", "config get" }, { "group", "Settings" }, { "what", "AdeeboMeter's settings and their values" }, { "inputs", new List<object> { inp("word", "text", false) } }, { "needs", "look" }, { "time_s", 0.0 } });
            list.Add(new Dictionary<string, object> { { "name", "checkup" }, { "group", "AdeeboMeter" }, { "what", "a checkup: several checks in a row and one verdict (checkup list names them)" }, { "inputs", new List<object> { new Dictionary<string, object> { { "name", "id" }, { "type", "choice" }, { "required", true }, { "positional", true }, { "choices", Checkups.All().Select(d0 => (object)d0.Id).ToList() } }, inp("input", "target", false) } }, { "needs", "traffic" }, { "time_s", 60.0 }, { "outputs", new List<object> { "verdict", "level" } } });
            list.Add(new Dictionary<string, object> { { "name", "explain" }, { "group", "AdeeboMeter" }, { "what", "what a word means (jitter, dns, packet loss)" }, { "inputs", new List<object> { inp("word", "text", true) } }, { "needs", "look" }, { "time_s", 0.0 } });
            list.Add(new Dictionary<string, object> { { "name", "whatis" }, { "group", "PC" }, { "what", "what a Windows program is and whether it can be closed" }, { "inputs", new List<object> { inp("program", "text", true) } }, { "needs", "look" }, { "time_s", 0.0 } });
            return list;
        }
        static string HostType(string t) { return t == "host" ? "target" : t == "integer" || t == "number" || t == "port" ? "number" : t == "path" ? "file" : "text"; }
        // an input's type, from its own label and hint
        static string InputType(string inp)
        {
            string s = inp.ToLowerInvariant();
            if (Regex.IsMatch(s, @"\bport\b") && !Regex.IsMatch(s, @"\b(host|address|site|server)\b")) return "port";
            if (Regex.IsMatch(s, @"\b(host|address|site|server|target|destination|domain|url|ip|router|device)\b")) return "host";
            if (Regex.IsMatch(s, @"\b(count|how many|pings|packets|number|times|hops)\b")) return "integer";
            if (Regex.IsMatch(s, @"\b(seconds|minutes|ms|interval|hours|days|mbps|size|bytes)\b")) return "number";
            if (Regex.IsMatch(s, @"\b(file|folder|path)\b")) return "path";
            return "string";
        }
    }
}
