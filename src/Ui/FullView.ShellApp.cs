// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // ================================================================== what the app does, as Terminal commands - 21 Dec (Adeeb)
    // One implementation each: the command calls the app's own code (AppTools.Call, the same as the assistants' tools, History for
    // the past) and prints short lines, or the same JSON with --json. What it needs comes from that code's own level (AppTools.Tools:
    // 1 look, 2 measures, 3 changes), so the Terminal asks [y/N], an agent's line is classed and asked once, and Ask goes the same way.
    sealed partial class FullView
    {
        // command -> { the AppTools call, usage, what it does }
        internal static readonly Dictionary<string, string[]> ShAppCmds = new Dictionary<string, string[]>(StringComparer.Ordinal) {
            { "mynet", new[] { "my_internet", "mynet [--json]", "who this PC talks to on the internet: apps, countries, the busiest addresses" } },
            { "wherebreak", new[] { "where_is_the_break", "wherebreak [--json]", "the Where's the break? ladder: this PC, router, provider, names, big sites, your apps' servers" } },
            { "dest", new[] { "check_destination", "dest <host[:port]> [--json]", "one site or server end to end: DNS, route, ping, TCP, TLS, HTTP, MTU, with a verdict" } },
            { "pcreport", new[] { "pc_report", "pcreport [--json]", "a health report of this PC: memory, disk, processor, startup, stability" } },
            { "pins", new[] { "watched", "pins [--json]", "the destinations AdeeboMeter watches in the background (at most 5), with the all-day one's ping, loss and state" } },
            { "week", new[] { "week", "week [--json]", "your week, as on Home: outages, streams, trading and games, each with its bad moments and whose fault they were" } },
            { "appdata", new[] { "data_use", "appdata [today|7d|30d] [--json]", "data each app used on the connection in use, from Windows' own counts, biggest first" } },
            { "page", new[] { "open_page", "page <id> [toolbox-tool]", "bring up AdeeboMeter's full window on one page (pages lists them)" } },
            { "pin", new[] { "pin_destination", "pin <host[:port]> [-y]", "watch a destination in the background (asks first)" } },
            { "unpin", new[] { "unpin_destination", "unpin <host[:port]> [-y]", "stop watching a destination (asks first)" } },
            { "fix", new[] { "flush_dns", "fix <flush-dns|clean-temp|restart-explorer|reset-store> [-y]", "PC Care's quick fixes, each asks first: flush-dns, clean-temp, restart-explorer, reset-store" } },
            { "outages", new[] { "", "outages [days] [--json]", "the internet outages AdeeboMeter saw, newest first (default 7 days, at most 60)" } } };
        /* each quick fix and the AppTools call it is (the assistants' tool of the same name) */
        internal static readonly Dictionary<string, string> ShFixTool = new Dictionary<string, string>(StringComparer.Ordinal) { { "flush-dns", "flush_dns" }, { "clean-temp", "clean_temp" }, { "restart-explorer", "restart_explorer" }, { "reset-store", "reset_store" } };
        static readonly string[] ShFixes = ShFixTool.Keys.ToArray();
        static string AppCmdTool(string low, List<string> args) { string[] d; if (!ShAppCmds.TryGetValue(low, out d)) return ""; string ft; if (low == "fix" && args.Count > 0 && ShFixTool.TryGetValue(args[0], out ft)) return ft; return d[0]; }

        // what an app command needs, from its AppTools call's own level
        static int AppCmdNeeds(string low, List<string> args, List<string> why)
        {
            if (low == "config") { if (args.Count > 1 && args[0] == "set" && ConfigLocked(args[1])) { why.Add(NeverMark + "config: " + args[1] + " is set only by the person, in AdeeboMeter's own Settings - never from the Terminal or an assistant"); return NeedAct; } if (args.Count > 0 && args[0] == "set") { why.Add("config set changes a setting"); return NeedAct; } return 0; }
            if (low == "am") { if (args.Count > 0 && AmKeeps(args[0])) { why.Add("am " + args[0] + " keeps something in AdeeboMeter's record"); return NeedAct; } return 0; }
            /* the Terminal's own commands with their needs (ShCmdNeeds: capture start and stop act) */
            { string nd; if (ShCmdNeeds.TryGetValue(low + (args.Count > 0 ? " " + args[0].ToLowerInvariant() : ""), out nd) || ShCmdNeeds.TryGetValue(low, out nd)) { if (nd == "act") { why.Add(low + " " + (args.Count > 0 ? args[0] : "") + " changes something"); return NeedAct; } return nd == "traffic" ? NeedTraffic : 0; } }
            string[] d; if (!ShAppCmds.TryGetValue(low, out d)) return -1;
            if (low == "fix" && (args.Count == 0 || !ShFixes.Contains(args[0]))) return 0;   /* fix with no fix named only lists them */
            string tool = AppCmdTool(low, args); if (tool == "") return 0;
            var t = AppTools.Tools.FirstOrDefault(x => x[0] == tool); if (t == null) return 0;
            if (t[3] == "3") { why.Add(low + " changes something (" + AppTools.TitleOf(tool) + ")"); return NeedAct; }
            if (t[3] == "2") { why.Add(low + " measures the network"); return NeedTraffic; }
            return 0;
        }

        // int.MinValue: not an app command
        int AppCmd(string low, List<string> a, ShCtx c)
        {
            if (a.Contains("--json")) { int jr = JsonCmd(low, a.Where(z => z != "--json").ToList(), c); if (jr != int.MinValue) return jr; }
            if (low == "explain" || low == "whatis") return ExplainCmd(low, a, c);
            if (low == "config") return ConfigCmd(a, c);
            string[] d; if (!ShAppCmds.TryGetValue(low, out d)) return int.MinValue;
            var args = a.ToList(); bool json = args.Remove("--json"), yes = args.Remove("-y") | args.Remove("--yes");
            if (args.Contains("-h") || args.Contains("--help")) { OL(c, "usage: " + d[1] + " - " + d[2]); return 0; }
            switch (low)
            {
                case "outages":
                    {
                        int days = 7; if (args.Count > 0 && !int.TryParse(args[0], out days)) { Err(c, "usage: " + d[1]); return 2; } days = Math.Max(1, Math.Min(60, days));
                        var l = AdeeboMeter.Outages.Last(M, days).OrderByDescending(o => o.From).ToList();
                        if (json) { OL(c, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "count", (double)l.Count }, { "outages", l.Take(200).Select(o => (object)new Dictionary<string, object> { { "from", o.From.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "to", o.To.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "minutes", Math.Round(o.Len.TotalMinutes, 1) }, { "ongoing", o.Ongoing } }).ToList() } })); return 0; }
                        OL(c, l.Count + " outage" + (l.Count == 1 ? "" : "s") + " in " + days + " day" + (days == 1 ? "" : "s") + (l.Count > 0 ? ", " + Math.Round(l.Sum(o => o.Len.TotalMinutes), 1).ToString(CultureInfo.InvariantCulture) + " min in all" : ""), l.Count > 0 ? ShAmber : ShGreen);
                        foreach (var o in l.Take(50)) OL(c, "  " + o.From.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "  " + Math.Round(o.Len.TotalMinutes, 1).ToString(CultureInfo.InvariantCulture) + " min" + (o.Ongoing ? "  (still going)" : ""));
                        return l.Count > 0 ? 1 : 0;
                    }
                case "fix":
                    if (args.Count == 0 || !ShFixes.Contains(args[0])) { OL(c, "usage: fix <" + string.Join("|", ShFixes) + "> [-y] - each asks first"); foreach (var f in ShFixes) OL(c, "  " + f.PadRight(18) + AppTools.TitleOf(ShFixTool[f]), ShDim); return args.Count == 0 ? 0 : 2; }
                    break;
            }
            var targs = new Dictionary<string, object>();
            if (low == "dest" || low == "pin" || low == "unpin" || low == "page") { if (args.Count == 0) { Err(c, "usage: " + d[1]); return 2; } targs[low == "page" ? "page" : "target"] = args[0]; }
            if (low == "page" && args.Count > 1) targs["tool"] = args[1];
            if (low == "appdata" && args.Count > 0) targs["period"] = args[0];
            string tool = AppCmdTool(low, args);
            if (AppTools.Tools.Any(x => x[0] == tool && x[3] == "3") && !yes)
            {
                if (c.Script || c.Job.Bg) { Err(c, low + ": changes something - add -y in a script (it can't ask you)"); return 1; }
                string ans = ShAsk(AppTools.TitleOf(tool) + (targs.ContainsKey("target") ? ": " + targs["target"] : "") + "? [y/N] ", false);
                if (ans == null || !ans.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) { OL(c, "not done", ShDim); return 1; }
            }
            if (c.Out.Screen && !c.Job.Bg && AppTools.Tools.Any(x => x[0] == tool && x[3] == "2")) OL(c, "running: " + AppTools.TitleOf(tool) + " (up to a minute)", ShDim);
            var r = AppTools.Call(tool, targs, M, AgentRun);
            if (!r.Item1) { Err(c, low + ": " + r.Item2); return 1; }
            if (json || !r.Item2.TrimStart().StartsWith("{", StringComparison.Ordinal)) { OL(c, r.Item2.TrimEnd()); return 0; }
            var o0 = AdeeboMeter.Json.ParseWhole(r.Item2) as Dictionary<string, object>;
            if (o0 == null) { OL(c, r.Item2); return 0; }
            PrintJsonPlain(o0, "", c);
            object lvO; double lv = o0.TryGetValue("level", out lvO) && lvO is double ? (double)lvO : 0;
            return lv >= 2 ? 2 : lv >= 1 ? 1 : 0;
        }
        // --json for the shell's own readers (gap batch 2): the same data their text shows, from the same code
        int JsonCmd(string low, List<string> a, ShCtx c)
        {
            Func<object, int> say = o => { OL(c, AdeeboMeter.Json.Write(o)); return 0; };
            switch (low)
            {
                case "status": { var r = AppTools.Call("status", new Dictionary<string, object>(), M, AgentRun); OL(c, r.Item2); return r.Item1 ? 0 : 1; }
                case "pages": return say(ShPageIds().Select(id => (object)new Dictionary<string, object> { { "id", id }, { "name", NavInfo.ContainsKey(id) ? NavName(id) : id } }).ToList());
                case "evidence":
                    {
                        var f = Decide.Facts(M); var fired = new List<object>();
                        foreach (var rule in Decide.Rules()) foreach (var fl in DiagFlows) if (Decide.Matches(rule, fl, f)) { fired.Add(new Dictionary<string, object> { { "rule", rule.Id }, { "level", (double)rule.Lv }, { "finding", Decide.Fill(rule.Finding, f) } }); break; }
                        return say(new Dictionary<string, object> { { "known", f.ToDictionary(kv => kv.Key, kv => (object)kv.Value) }, { "rules_fired", fired } });
                    }
                case "verdict": { var v = Checkups.LastVerdict; if (v == null) { Err(c, "verdict: no checkup has run yet - checkup list"); return 1; } say(VerdictJson(v)); return v.Lv == 2 ? 2 : v.Lv == 1 ? 1 : 0; }
                case "checkup":
                    {
                        if (a.Count == 0 || a[0] == "list") return say(Checkups.All().Select(d0 => (object)new Dictionary<string, object> { { "id", d0.Id }, { "title", L.T(d0.Title) }, { "checks", (double)d0.Steps.Count }, { "seconds", (double)d0.Seconds }, { "input", d0.Ask } }).ToList());
                        var before = Checkups.LastVerdict; int ex = ShCheckup(a, c.With(ShCapture(c), c.Stdin));
                        var v = Checkups.LastVerdict; if (v == null || ReferenceEquals(v, before)) { Err(c, "checkup: no verdict (exit " + ex + ")"); return ex == 0 ? 1 : ex; }
                        say(VerdictJson(v)); return v.Lv == 2 ? 2 : v.Lv == 1 ? 1 : 0;
                    }
                case "whatswrong": case "diagnose":
                    {
                        string id = a.Count > 0 ? a[0].ToLowerInvariant() : "whats"; if (!DiagFlows.Contains(id)) { Err(c, "whatswrong: no check \"" + id + "\" - try " + string.Join(", ", DiagFlows)); return 1; }
                        var r = new GuideRun { Input = a.Count > 1 ? a[1] : "" }; if (id == "site" && r.Input == "") { Err(c, "whatswrong site: which site?"); return 1; }
                        Investigate.Run(id, M, r, delegate { }); int lv = Report.Verdict(r);
                        if (AgentRun) AgentNoteDiag(id, r.Lv, r.Finding, r.ObservedCopy(), r.Next.ToList());
                        OL(c, Report.Json(M, r, lv)); return lv == 2 ? 2 : lv == 1 ? 1 : 0;
                    }
                case "tools": { string w = string.Join(" ", a); return say(AgentCatalog().Where(o => { var d = (Dictionary<string, object>)o; return (string)d["kind"] == "tool" && (w == "" || d.Values.Any(x => x is string && ((string)x).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)); }).ToList()); }
                case "man": { if (a.Count == 0) { Err(c, "usage: man <tool or command> --json"); return 1; } var hit = AgentCatalog().FirstOrDefault(o => string.Equals((string)((Dictionary<string, object>)o)["name"], a[0], StringComparison.OrdinalIgnoreCase)); if (hit == null) { Err(c, "man: no tool or command called " + a[0]); return 1; } return say(hit); }
                case "debug":
                    {
                        var d = new Dictionary<string, object>();
                        lock (M.L) { d["adapter"] = M.Adapter; d["adapter_kind"] = M.AdapterKind; d["ipv4"] = M.LocalIp; d["gateway"] = M.Gateway; d["gateway_v6"] = M.Gateway6; d["dns"] = M.DnsServer; d["wifi_channel"] = M.WifiChannel; d["link"] = M.LinkSpeed; d["vpn"] = M.VpnUp ? M.VpnName : ""; d["wifi_signal_pct"] = (double)M.WifiSignal; }
                        d["version"] = Program.Version;
                        using (var me = System.Diagnostics.Process.GetCurrentProcess()) { d["memory_mb"] = (double)(me.PrivateMemorySize64 / 1048576); d["threads"] = (double)me.Threads.Count; d["handles"] = (double)me.HandleCount; d["running_s"] = Math.Round((DateTime.Now - me.StartTime).TotalSeconds); }
                        return say(d);
                    }
            }
            return int.MinValue;
        }
        static Dictionary<string, object> VerdictJson(Checkups.Verdict v)
        {
            Func<Checkups.Fact, object> fact = f => new Dictionary<string, object> { { "level", (double)f.Lv }, { "area", f.Area }, { "name", f.Name }, { "value", f.Val }, { "advice", f.Adv }, { "source", f.Src }, { "kept", f.Kept }, { "at", f.At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) } };
            return new Dictionary<string, object> { { "checkup", v.Id }, { "title", L.T(v.Title) }, { "level", (double)v.Lv }, { "sentence", v.Sentence }, { "also", v.Also }, { "since", v.Since }, { "at", v.At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "stopped", v.Stopped },
                { "areas", v.Areas.Select(x => (object)new Dictionary<string, object> { { "name", x.Name }, { "level", (double)x.Lv } }).ToList() }, { "why", v.Why.Select(fact).ToList() }, { "do", v.Do.Select(x => (object)x.Key).ToList() }, { "ruled_out", v.RuledOut.Select(x => (object)x).ToList() }, { "facts", v.All.Select(fact).ToList() } };
        }
        // gap batch 3: what a word or a program means, from knowledge/terms.txt and processes.txt (Explain) - the app's own text
        int ExplainCmd(string low, List<string> a0, ShCtx c)
        {
            var a = a0.ToList(); bool json = a.Remove("--json"); string w = string.Join(" ", a).Trim();
            if (w == "") { Err(c, "usage: " + (low == "explain" ? "explain <word> (jitter, dns, tb.ping, path.router ...)" : "whatis <program> (MsMpEng, svchost ...)") + " [--json]"); return 2; }
            Explain.Entry e = null; string key = w; var near = new List<string>();
            if (low == "whatis") { foreach (var k in new[] { w, w + ".exe", w.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? w.Substring(0, w.Length - 4) : null }) if (k != null && e == null) e = Explain.Find(k) ?? Explain.Find(k.ToLowerInvariant()); }
            else
            {
                var all = Knowledge.Guide("terms");
                e = Explain.Term(w) ?? Explain.Term(w.ToLowerInvariant()) ?? Explain.Term("tb." + w.ToLowerInvariant());
                if (e == null) { var hit = all.FirstOrDefault(kv => string.Equals(kv.Value.Friendly, w, StringComparison.OrdinalIgnoreCase)); if (hit.Value != null) { e = hit.Value; key = hit.Key; } }
                if (e == null) near = all.Where(kv => kv.Key.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0 || (kv.Value.Friendly ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0).Select(kv => kv.Key).Distinct().Take(20).ToList();
            }
            if (e == null)
            {
                if (json) { OL(c, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "found", false }, { "near", near.Select(x => (object)x).ToList() } })); return 1; }
                Err(c, low + ": nothing known about \"" + w + "\"" + (near.Count > 0 ? " - near: " + string.Join(", ", near) : "")); return 1;
            }
            var o = new Dictionary<string, object> { { "found", true }, { "key", key }, { "name", e.Friendly ?? "" }, { "kind", e.Cat ?? "" }, { "short", e.Tag ?? "" }, { "what", e.What ?? "" }, { "how", e.How ?? "" }, { "why", e.Why ?? "" }, { "without_it", e.Without ?? "" } };
            if (low == "whatis") o["can_close"] = e.Close >= 0 && e.Close < Explain.CloseText.Length ? Explain.CloseText[e.Close] : "";
            if (json) { OL(c, AdeeboMeter.Json.Write(o)); return 0; }
            OL(c, (e.Friendly ?? w) + (string.IsNullOrEmpty(e.Tag) ? "" : " - " + e.Tag), ShCyan);
            foreach (var kv in new[] { new[] { "WHAT", e.What }, new[] { "HOW", e.How }, new[] { "WHY", e.Why }, new[] { "WITHOUT IT", e.Without } }) if (!string.IsNullOrEmpty(kv[1])) { OL(c, kv[0], ShBlue); OL(c, "  " + kv[1]); }
            if (o.ContainsKey("can_close") && (string)o["can_close"] != "") { OL(c, "CLOSE IT?", ShBlue); OL(c, "  " + o["can_close"]); }
            return 0;
        }
        // gap batch 4: settings, read and set through the settings file's own reader (Cfg.Read) and saver - the keys the file has.
        // Never: the AI assistants' level, how they are asked, the folders the Terminal may write, or anything holding a key.
        // what a run found, for a planner (MindBot's investigate) and an agent: verdict and level in the shell's data
        void ShNote(string what, int lv, string summary)
        {
            var ag = tAgent; if (ag == null) return;
            lock (ag.Tools) if (ag.Tools.Count < 50) ag.Tools.Add(new Dictionary<string, object> { { "tool", what }, { "verdict", lv == 2 ? "problem" : lv == 1 ? "worth a look" : lv == 0 ? "fine" : "not measured" }, { "headline", summary } });
        }
        // the event log's answer, read for its worst: a planner stops early on a problem (level 'bad')
        void AmNote(string tool, string json)
        {
            var o = AdeeboMeter.Json.ParseWhole(json) as Dictionary<string, object>; if (o == null) return;
            object v; var rows = (o.TryGetValue("events", out v) || o.TryGetValue("changes", out v) || o.TryGetValue("incidents", out v)) ? v as List<object> : null;
            if (rows == null) return;
            var ds = rows.OfType<Dictionary<string, object>>().ToList(); object lv0, mj;
            int bad = ds.Count(d => d.TryGetValue("level", out lv0) && lv0 is double && (double)lv0 == 2), look = ds.Count(d => d.TryGetValue("level", out lv0) && lv0 is double && (double)lv0 == 1);
            int major = ds.Count(d => d.TryGetValue("major", out mj) && mj is bool && (bool)mj);
            int lv = major > 0 || bad > 0 ? 2 : look > 0 || (tool == "incidents" && ds.Count > 0) ? 1 : 0;
            ShNote("am " + tool, lv, ds.Count + " " + (tool == "incidents" ? "incidents" : tool == "differences" ? "changes" : "events") + ": " + major + " major, " + bad + " problems, " + look + " worth a look");
        }
        internal const string NeverMark = "\u0003";   /* a reason that no yes can lift: AppTools.ShellNeeds answers -2 */
        static bool ConfigLocked(string k) { return k.StartsWith("mcp", StringComparison.Ordinal) || k.StartsWith("door", StringComparison.Ordinal) || k == "shwrite" || ConfigSecret(k); }
        static bool ConfigSecret(string k) { return Regex.IsMatch(k, "key|token|secret|pass|pwd|auth|cookie|fmp", RegexOptions.IgnoreCase); }
        int ConfigCmd(List<string> a0, ShCtx c)
        {
            var a = a0.ToList(); bool json = a.Remove("--json"), yes = a.Remove("-y");
            var lines = Cfg.Lines().Select(l => { int e = l.IndexOf('='); return e > 0 ? new KeyValuePair<string, string>(l.Substring(0, e), l.Substring(e + 1)) : new KeyValuePair<string, string>(l, ""); }).GroupBy(kv => kv.Key).Select(g => g.Last()).ToList();
            Func<KeyValuePair<string, string>, string> shown = kv => ConfigSecret(kv.Key) && kv.Value != "" ? "(hidden)" : kv.Value;
            if (a.Count == 0 || a[0] == "get" || a[0] == "list")
            {
                string want = a.Count > 1 ? a[1] : "";
                var pick = lines.Where(kv => want == "" || kv.Key.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (json) { OL(c, AdeeboMeter.Json.Write(pick.ToDictionary(kv => kv.Key, kv => (object)shown(kv)))); return pick.Count > 0 ? 0 : 1; }
                foreach (var kv in pick) OL(c, kv.Key + "=" + shown(kv)); if (pick.Count == 0) { Err(c, "config: no setting matches " + want); return 1; }
                return 0;
            }
            if (a[0] != "set" || a.Count < 3) { Err(c, "usage: config [get [word]] [--json] · config set <key> <value> [-y]"); return 2; }
            string k = a[1], v = string.Join(" ", a.Skip(2));
            if (!lines.Any(kv => kv.Key == k) && !Cfg.Known.Contains(k)) { Err(c, "config: no setting called " + k + " (config get lists them)"); return 1; }
            if (ConfigLocked(k)) { Err(c, "config: " + k + " is set only by the person, in AdeeboMeter's own Settings - never from the Terminal"); return 1; }
            string was = lines.Where(kv => kv.Key == k).Select(kv => kv.Value).FirstOrDefault() ?? "";
            if (!yes)
            {
                if (c.Script || c.Job.Bg) { Err(c, "config set: changes a setting - add -y in a script (it can't ask you)"); return 1; }
                string ans = ShAsk("Change the setting " + k + " from \"" + was + "\" to \"" + v + "\"? [y/N] ", false);
                if (ans == null || !ans.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) { OL(c, "not changed", ShDim); return 1; }
            }
            string now = null;
            var done = new System.Threading.ManualResetEventSlim(false);
            Action apply = delegate { try { Cfg.Read(k, v); Cfg.Save(); now = Cfg.Lines().Where(l => l.StartsWith(k + "=", StringComparison.Ordinal)).Select(l => l.Substring(k.Length + 1)).LastOrDefault(); } finally { done.Set(); } };
            try { if (InvokeRequired && IsHandleCreated) BeginInvoke(apply); else apply(); } catch (InvalidOperationException) { apply(); }
            if (!done.Wait(10000)) { Err(c, "config: the window is busy - not changed"); return 1; }
            if (now == null) { OL(c, k + " set (it isn't written back to the settings file, so it lasts until AdeeboMeter restarts)"); return 0; }
            OL(c, k + "=" + now + (now != v ? "   (AdeeboMeter took \"" + now + "\" - the nearest value it allows)" : "") + " · saved; a page shows it the next time it opens", now == v ? ShGreen : ShAmber);
            return 0;
        }
        // the app's JSON as short lines: key: value, and a list as one line an item
        void PrintJsonPlain(Dictionary<string, object> o, string ind, ShCtx c)
        {
            foreach (var kv in o)
            {
                var l = kv.Value as List<object>; var d = kv.Value as Dictionary<string, object>;
                if (l != null)
                {
                    OL(c, ind + kv.Key + ":", ShBlue);
                    foreach (var it in l.Take(60)) { var di = it as Dictionary<string, object>; OL(c, ind + "  " + (di != null ? string.Join(" · ", di.Select(z => z.Key + " " + Plain1(z.Value))) : Plain1(it))); }
                    if (l.Count > 60) OL(c, ind + "  ... " + (l.Count - 60) + " more (--json for all)", ShDim);
                }
                else if (d != null) { OL(c, ind + kv.Key + ":", ShBlue); PrintJsonPlain(d, ind + "  ", c); }
                else OL(c, ind + kv.Key + ": " + Plain1(kv.Value));
            }
        }
        static string Plain1(object v) { if (v == null) return ""; if (v is double) return ((double)v).ToString("0.##", CultureInfo.InvariantCulture); if (v is bool) return (bool)v ? "yes" : "no"; var l = v as List<object>; if (l != null) return string.Join(", ", l.Select(Plain1)); var d = v as Dictionary<string, object>; if (d != null) return string.Join(" · ", d.Select(z => z.Key + " " + Plain1(z.Value))); return v.ToString(); }
    }
}
