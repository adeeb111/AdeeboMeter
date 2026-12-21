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
        static readonly Dictionary<string, string[]> ShAppCmds = new Dictionary<string, string[]>(StringComparer.Ordinal) {
            { "mynet", new[] { "my_internet", "mynet [--json]", "who this PC talks to on the internet: apps, countries, the busiest addresses" } },
            { "wherebreak", new[] { "where_is_the_break", "wherebreak [--json]", "the Where's the break? ladder: this PC, router, provider, names, big sites, your apps' servers" } },
            { "dest", new[] { "check_destination", "dest <host[:port]> [--json]", "one site or server end to end: DNS, route, ping, TCP, TLS, HTTP, MTU, with a verdict" } },
            { "pcreport", new[] { "pc_report", "pcreport [--json]", "a health report of this PC: memory, disk, processor, startup, stability" } },
            { "pins", new[] { "", "pins [--json]", "the destinations AdeeboMeter watches in the background (at most 5)" } },
            { "pin", new[] { "pin_destination", "pin <host[:port]> [-y]", "watch a destination in the background (asks first)" } },
            { "unpin", new[] { "unpin_destination", "unpin <host[:port]> [-y]", "stop watching a destination (asks first)" } },
            { "fix", new[] { "flush_dns", "fix flush-dns [-y]", "a quick fix: flush-dns empties Windows' name cache (asks first)" } },
            { "outages", new[] { "", "outages [days] [--json]", "the internet outages AdeeboMeter saw, newest first (default 7 days, at most 60)" } } };
        static readonly string[] ShFixes = { "flush-dns" };

        // what an app command needs, from its AppTools call's own level
        static int AppCmdNeeds(string low, List<string> args, List<string> why)
        {
            string[] d; if (!ShAppCmds.TryGetValue(low, out d)) return -1;
            if (low == "fix" && (args.Count == 0 || !ShFixes.Contains(args[0]))) return 0;   /* fix with no fix named only lists them */
            if (d[0] == "") return 0;
            var t = AppTools.Tools.FirstOrDefault(x => x[0] == d[0]); if (t == null) return 0;
            if (t[3] == "3") { why.Add(low + " changes something (" + AppTools.TitleOf(d[0]) + ")"); return NeedAct; }
            if (t[3] == "2") { why.Add(low + " measures the network"); return NeedTraffic; }
            return 0;
        }

        // int.MinValue: not an app command
        int AppCmd(string low, List<string> a, ShCtx c)
        {
            if (low == "history" && a.Count > 0 && HistSubs.Contains(a[0])) return HistoryCmd(a, c);
            string[] d; if (!ShAppCmds.TryGetValue(low, out d)) return int.MinValue;
            var args = a.ToList(); bool json = args.Remove("--json"), yes = args.Remove("-y") | args.Remove("--yes");
            if (args.Contains("-h") || args.Contains("--help")) { OL(c, "usage: " + d[1] + " - " + d[2]); return 0; }
            switch (low)
            {
                case "pins":
                    {
                        List<string> p; lock (Cfg.Pins) p = Cfg.Pins.ToList();
                        if (json) { OL(c, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "watched", p.Select(x => (object)x).ToList() }, { "max", 5.0 } })); return 0; }
                        if (p.Count == 0) OL(c, "nothing watched - pin <host> adds one", ShDim); foreach (var x in p) OL(c, x); return 0;
                    }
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
                    if (args.Count == 0 || !ShFixes.Contains(args[0])) { OL(c, "usage: fix <" + string.Join("|", ShFixes) + "> [-y] - each asks first"); foreach (var f in ShFixes) OL(c, "  " + f.PadRight(12) + "empties Windows' name cache (sites that moved, after a network or VPN change)", ShDim); return args.Count == 0 ? 0 : 2; }
                    break;
            }
            var targs = new Dictionary<string, object>();
            if (low == "dest" || low == "pin" || low == "unpin") { if (args.Count == 0) { Err(c, "usage: " + d[1]); return 2; } targs["target"] = args[0]; }
            if (AppTools.Tools.Any(x => x[0] == d[0] && x[3] == "3") && !yes)
            {
                if (c.Script || c.Job.Bg) { Err(c, low + ": changes something - add -y in a script (it can't ask you)"); return 1; }
                string ans = ShAsk(AppTools.TitleOf(d[0]) + (targs.ContainsKey("target") ? ": " + targs["target"] : "") + "? [y/N] ", false);
                if (ans == null || !ans.Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) { OL(c, "not done", ShDim); return 1; }
            }
            if (c.Out.Screen && !c.Job.Bg && AppTools.Tools.Any(x => x[0] == d[0] && x[3] == "2")) OL(c, "running: " + AppTools.TitleOf(d[0]) + " (up to a minute)", ShDim);
            var r = AppTools.Call(d[0], targs, M, AgentRun);
            if (!r.Item1) { Err(c, low + ": " + r.Item2); return 1; }
            if (json || !r.Item2.TrimStart().StartsWith("{", StringComparison.Ordinal)) { OL(c, r.Item2.TrimEnd()); return 0; }
            var o0 = AdeeboMeter.Json.ParseWhole(r.Item2) as Dictionary<string, object>;
            if (o0 == null) { OL(c, r.Item2); return 0; }
            PrintJsonPlain(o0, "", c);
            object lvO; double lv = o0.TryGetValue("level", out lvO) && lvO is double ? (double)lvO : 0;
            return lv >= 2 ? 2 : lv >= 1 ? 1 : 0;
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
