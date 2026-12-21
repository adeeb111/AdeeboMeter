// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // ================================================================== AdeeboMeter's own tools for AI agents - 20 Dec (Adeeb)
    // An agent (Claude Desktop, Claude Code, VS Code) starts "AdeeboMeter.exe --mcp". That relay only carries lines to the running
    // AdeeboMeter (Door.cs); MindBot's door in the Ask page speaks MCP to the agent and calls these tools through the Ask bridge:
    //
    //   agent --stdio--> AdeeboMeter.exe --mcp --pipe (secret, this user)--> Door --> Ask page (MindBot door) --bridge--> AppTools
    //
    // Three levels, the person's choice (Settings > General > AI assistants): Off, Look (readings, history and checks - test
    // traffic, nothing changed), Act (also a short fixed list of changes - never a free command). Each change asks the person
    // first (door_allow); no answer in 5 minutes is no. No network port is opened, nothing needs admin.
    static class AppTools
    {
        // the tools as the assistant sees them: name, what it does (the assistant reads this to decide), its inputs
        // { name, what the assistant reads, input, the level it needs: 1 look, 2 run checks, 3 act }
        public static readonly string[][] Tools = {
            new[] { "status", "Right now on this PC: the verdict, the path PC > router > provider > names > internet with a level each (0 fine, 1 worth a look, 2 problem, 3 not measured), router and internet delay, jitter, loss, DNS time, CPU, memory, disk, traffic. Instant, measures nothing new.", "", "1" },
            new[] { "whats_wrong", "Runs AdeeboMeter's 'What's wrong?' check once (about 10-30 s): what fails first between this PC and the internet, with the evidence for each step and what to do next.", "", "2" },
            new[] { "where_is_the_break", "Runs the 'Where's the break?' ladder (about 10-30 s): this PC, the router, the provider, name lookups, big public sites, this PC's busiest app servers. Says the first step that fails, and whether that is Confirmed by a direct test or only Likely.", "", "2" },
            new[] { "check_destination", "Checks one site, app server or address end to end (up to about a minute): DNS, route, ping, TCP connect, TLS, HTTP, path MTU and the path, with a verdict. Input: target, e.g. github.com, teams.microsoft.com:443 or 10.0.0.5:3389.", "target", "2" },
            new[] { "pc_report", "A health report of this Windows PC (about 10-30 s): memory, disk space, processor, startup, stability and the busiest programs, each with a level and advice.", "", "1" },
            new[] { "recent_events", "What happened lately: drops, recoveries, network changes and warnings AdeeboMeter noticed, newest first. Input: hours (optional, default 24, at most 72).", "hours", "1" },
            new[] { "my_internet", "Who this PC talks to on the internet now: the apps, the countries the addresses are registered in, the busiest remote addresses with their app and port, and how much is encrypted. From AdeeboMeter's My Internet page (Internet traffic must have been opened or be watching).", "", "1" },
            new[] { "history_day", "AdeeboMeter's history for one day (its Time machine): what it noticed that day - drops, recoveries, network changes, warnings - and which days are kept. Input: date as yyyy-mm-dd (optional, default today).", "date", "1" },
            new[] { "events_since", "Everything AdeeboMeter recorded after an event id, oldest first: id, time, level (0 fine, 1 worth a look, 2 problem, 3 information), major or minor, kind, incident id, what. Ask with the newest id it gives back next time - nothing is missed or repeated. Kept a year. Input: after (0 = from the start), severity (all, major, minor), limit (1-100, default 100).", "since", "1" },
            new[] { "incidents", "Problems grouped into incidents (events within 10 minutes of each other): start, last event, major or not, its events in the order they started, a fix tried and what followed. With id and seconds=true: the flight recorder's seconds for that incident (router and internet ms, lost probes, Wi-Fi signal and link rate, traffic, CPU, memory - 5 minutes before to 5 after), 120 rows a page. Input: state (open, closed, all), days (default 7, up to 365), id, seconds, page.", "incidents", "1" },
            new[] { "compare", "The middle value of one measurement over two periods, and this hour's usual for this PC. metric: router, internet, loss, cpu, memory, down, up. a and b: today, yesterday, week (last 7 days), month (last 30 days), year (hourly lines). Says when there isn't enough data.", "compare", "1" },
            new[] { "seen_before", "Has this happened before: how many times in the kept year, when last, and how its incidents ended. Input: kind (e.g. inet, wifi, gw, dns, pc) or id (an incident id).", "seen", "1" },
            new[] { "differences", "What changed on this PC and network in a window: network changes (adapter, Wi-Fi, DNS, gateway, VPN), Windows updates and restarts, and the daily check's differences (new at startup, drivers, security settings, programs). Input: before (yyyy-mm-dd HH:mm, default now), hours (default 24, up to 720).", "changed", "1" },
            new[] { "incident_file", "Where an incident's flight-recorder file is on this PC and how big it is (a compressed CSV, about 10 KB, 32 KB at most), for an assistant that can read files. Input: id.", "incfile", "1" },
            new[] { "daily_summary", "The daily check's dated lines (from the soft run, kept a year), newest first, e.g. '2026-12-20 23:02  Disk C: 90% full (42 GB free)'. Input: days (default 1, up to 365).", "daily", "1" },
            new[] { "list_checks", "The ~150 Toolbox checks an assistant may run with run_check: id, group, title, whether it is heavy, and each input (label, hint, default). Network paths (MTR, MTU, trace), DNS and web (dig, HTTP/TLS, DoH), security (HTTPS and certificate chain, certificates expiring, VPN leak), gaming (lag, pre-match, best time), streaming (go-live), Wi-Fi roams, PC health (crashes, disk, startup, drivers), reports (ISP report, your month). Read this before run_check.", "", "1" },
            new[] { "run_check", "Runs one Toolbox check from list_checks and returns its rows (level 0 fine / 1 worth a look / 2 problem / -1 section, name, value, advice, evidence). Input: id, and inputs as a list of strings in the order list_checks gives (an empty string takes the default). Heavy checks (speed test, MTR, disk and memory tests) are limited to 3 per 10 minutes; one check runs at a time.", "check", "2" },
            new[] { "shell", "AdeeboMeter's built-in Linux-like shell (not Windows, not a real Linux): starts no programs, writes only inside /data. Every Toolbox tool is a command (ping 1.1.1.1 4, dig example.com MX, mtr 1.1.1.1, https example.com, speedtest), with /pages, /tools, /data, /proc and read-only views of the drives (~, /mnt/c). Start with: help (everything), tools <word> (find a tool), man <command> (one in detail), status (right now). Basics: ls, cd, pwd, cat, head, tail, grep, sed, awk, cut, sort, uniq, wc, find, tree, du, df, xargs, tee, diff, jq, variables, $( ), for/while/if/case, functions, pipes, parallel, scripts (./x.sh in /data). Each call is classed from its own commands: reading runs at once; test traffic (ping, dig, mtr, speed test...) counts toward 2 runs an hour, after that the user is asked, with a warning; anything that writes (> file, cp, mv, rm, mkdir inside /data) needs AI assistants at Act and the user's yes for the exact line. Returns {exit, out, cwd, truncated, data?}; data.tools gives each tool's verdict and parsed fields (average_ms, loss_pct...). Your folder, variables and functions stay between calls. timeout_s: default 60, at most 600 (then Ctrl+C).", "shell", "1" },
            new[] { "catalog", "Everything AdeeboMeter can run, for planning: each Toolbox tool and shell command with its group, what it answers, typed inputs (host, port, integer...), needs (look, traffic or act), typical time, the fields it returns and related tools. Input: word (optional) to keep only the matching ones. Run them with shell.", "word", "1" },
            new[] { "flush_dns", "ACTS: empties Windows' name cache so names are looked up fresh (fixes sites that moved, after a network or VPN change). Needs no admin. The user may be asked to allow it.", "", "3" },
            new[] { "pin_destination", "ACTS: adds a destination to AdeeboMeter's watched list (at most 5) so it is pinged in the background. Input: target. The user may be asked to allow it.", "target", "3" },
            new[] { "unpin_destination", "ACTS: removes a destination from AdeeboMeter's watched list. Input: target. The user may be asked to allow it.", "target", "3" },
        };
        public static string LevelName(int lv) { return lv <= 0 ? "Off" : lv == 3 ? "Act" : "Look"; }
        // Settings' saved level: 0 off, 2 look (the old 1 "look" and 2 "look and run checks" are both Look now), 3 act
        public static int LoadLevel(int saved) { return saved <= 0 ? 0 : saved >= 3 ? 3 : 2; }
        public static string Mode() { int lv = Cfg.McpLevel; return lv <= 0 ? "off" : lv >= 3 ? "act" : "look"; }
        static readonly Dictionary<string, string> Titles = new Dictionary<string, string> {
            { "status", "Status now" }, { "whats_wrong", "What's wrong?" }, { "where_is_the_break", "Where's the break?" }, { "check_destination", "Check a destination" }, { "recent_events", "Recent events" }, { "my_internet", "My Internet" }, { "history_day", "History of a day" },
            { "list_checks", "List the checks" }, { "shell", "Terminal" }, { "catalog", "What AdeeboMeter can run" }, { "run_check", "Run a check" }, { "flush_dns", "Flush DNS" }, { "pin_destination", "Watch a destination" }, { "unpin_destination", "Stop watching a destination" } };
        public static string TitleOf(string tool) { string t; return Titles.TryGetValue(tool, out t) ? t : tool; }
        /* how a person does the same in the app, for Ask's "how do I ..." (the tool text above is written for an AI agent) */
        static readonly Dictionary<string, string> Hows = new Dictionary<string, string> {
            { "pin_destination", "Open Check a destination, type the site, app server or address, and press Pin. Up to 5 are watched; AdeeboMeter keeps pinging them in the background." },
            { "unpin_destination", "Open Check a destination, type the pinned site (or pick it), and press Pin again to stop watching it." },
            { "check_destination", "Open Check a destination, type a site, app server or address (cloudflare.com:443), and press Check." },
            { "my_internet", "Open My Internet, then Internet traffic: who this PC talks to, by app and country." } };
        public static string HowOf(string tool) { string t; return Hows.TryGetValue(tool, out t) ? t : ""; }

        // door_tools: every tool with its input schema and what it needs; MindBot's door lists only those the level allows
        public static List<object> DoorTools()
        {
            var list = new List<object>();
            foreach (var t in Tools)
            {
                var props = new Dictionary<string, object>(); var req = new List<object>();
                if (t[2] == "target") { props["target"] = new Dictionary<string, object> { { "type", "string" }, { "description", "A host name, address or URL, optionally with :port" } }; req.Add("target"); }
                if (t[2] == "date") props["date"] = new Dictionary<string, object> { { "type", "string" }, { "description", "yyyy-mm-dd, e.g. 2026-12-05" } };
                if (t[2] == "check") { props["id"] = new Dictionary<string, object> { { "type", "string" }, { "description", "A check id from list_checks, e.g. https, lag, mtr" } }; props["inputs"] = new Dictionary<string, object> { { "type", "array" }, { "items", new Dictionary<string, object> { { "type", "string" } } }, { "description", "The check's inputs in order" } }; req.Add("id"); }
                if (t[2] == "shell") { props["command"] = new Dictionary<string, object> { { "type", "string" }, { "description", "One line or a whole script, e.g. help · tools dns · ping 1.1.1.1 4 · ls /data | wc -l" } }; props["timeout_s"] = new Dictionary<string, object> { { "type", "number" }, { "description", "Seconds before it is stopped (default 60, 1-600)" } }; req.Add("command"); }
                if (t[2] == "word") props["word"] = new Dictionary<string, object> { { "type", "string" }, { "description", "Keep only tools and commands whose name, group or text has this word" } };
                if (t[2] == "hours") props["hours"] = new Dictionary<string, object> { { "type", "number" }, { "description", "How far back, in hours (1-72)" } };
                Action<string, string, string> P = (n, ty, d) => props[n] = new Dictionary<string, object> { { "type", ty }, { "description", d } };   /* the event log's questions (Memory.cs, 20 Dec) */
                if (t[2] == "since") { P("after", "number", "Event id to read after (0 = from the start)"); P("severity", "string", "all, major or minor"); P("limit", "number", "1-100, default 100"); }
                if (t[2] == "incidents") { P("state", "string", "open, closed or all"); P("days", "number", "How far back, default 7"); P("id", "number", "One incident"); P("seconds", "boolean", "With id: the recorded seconds"); P("page", "number", "Page of 120 rows, from 0"); }
                if (t[2] == "compare") { P("metric", "string", "router, internet, loss, cpu, memory, down or up"); P("a", "string", "today, yesterday, week, month or year"); P("b", "string", "today, yesterday, week, month or year"); }
                if (t[2] == "seen") { P("kind", "string", "An event kind, e.g. inet, wifi, gw, dns, pc"); P("id", "number", "An incident id"); }
                if (t[2] == "changed") { P("before", "string", "yyyy-mm-dd HH:mm, default now"); P("hours", "number", "How far back, default 24"); }
                if (t[2] == "incfile") { P("id", "number", "An incident id"); req.Add("id"); }
                if (t[2] == "daily") P("days", "number", "How many days, default 1");
                var schema = new Dictionary<string, object> { { "type", "object" }, { "properties", props } }; if (req.Count > 0) schema["required"] = req;
                list.Add(new Dictionary<string, object> { { "name", t[0] }, { "title", TitleOf(t[0]) }, { "description", t[1] }, { "inputSchema", schema }, { "needs", t[3] == "3" ? "act" : "look" } });
            }
            return list;
        }

        // door_allow: the person is asked on AdeeboMeter's own card (5 minutes, then no). A yes is kept for that one tool and
        // target for 2 minutes and used up by the run that follows; a run of an acting tool without it asks again itself.
        static readonly List<Tuple<string, DateTime>> grants = new List<Tuple<string, DateTime>>();
        static string GrantKey(string tool, Dictionary<string, object> args) { return tool + "|" + Arg(args, "target").ToLowerInvariant(); }
        public static bool Allow(string title, Dictionary<string, object> args)
        {
            var def = Tools.FirstOrDefault(t => t[0] == title || TitleOf(t[0]) == title);
            if (def == null || def[3] != "3" || Cfg.McpLevel < 3) return false;
            string tool = def[0]; args = args ?? new Dictionary<string, object>();
            string what = WhatActs(tool, args); if (what == null) return false;
            if (tool == "pin_destination" && HomeBlocked(Arg(args, "target")) != null) return false;
            string why; if (!Approve(what, out why, 300000)) { Program.Log("door: " + tool + " not allowed - " + why); return false; }
            lock (grants) { grants.RemoveAll(g => g.Item2 < DateTime.UtcNow); grants.Add(Tuple.Create(GrantKey(tool, args), DateTime.UtcNow.AddMinutes(2))); }
            return true;
        }
        static bool TakeGrant(string tool, Dictionary<string, object> args)
        {
            string k = GrantKey(tool, args);
            lock (grants) { grants.RemoveAll(g => g.Item2 < DateTime.UtcNow); var g0 = grants.FirstOrDefault(g => g.Item1 == k); if (g0 == null) return false; grants.Remove(g0); return true; }
        }
        // what the card says: the destination as parsed (host:port), never the agent's raw text; null when it isn't a destination
        static string WhatActs(string tool, Dictionary<string, object> args)
        {
            if (tool == "flush_dns") return L.T("empty Windows' name cache (flush DNS)");
            string t0 = Arg(args, "target"), h0, e0 = ""; int p0; bool s0;
            if (t0 == "" || !DestCheck.Parse(t0, out h0, out p0, out s0, out e0)) return null;
            string shown = (h0.Contains(":") ? "[" + h0 + "]" : h0) + ":" + p0.ToString(CultureInfo.InvariantCulture);
            return (tool == "pin_destination" ? L.T("watch a destination: ") : L.T("stop watching: ")) + Program.Plain(shown);
        }

        // called every second from the app's tick (the UI thread): Off stops the checks agents started, not only new questions
        static SynchronizationContext ui; static bool wasOn;
        public static void Sync()
        {
            if (ui == null) ui = SynchronizationContext.Current;
            bool on = Cfg.McpLevel > 0;
            if (wasOn && !on) lock (inFlight) { foreach (var r in inFlight) r.Stop = true; }
            wasOn = on;
        }


        static readonly List<Toolkit.Run> inFlight = new List<Toolkit.Run>();   /* the checks assistants are running now */
        static readonly object runLock = new object();
        // one tool, run here in the app. Every one only reads or measures.
        // what the assistant may call now, as a comma list (the helper's tools/list shows only these)
        internal static string Allowed() { int lv = Cfg.McpLevel; return string.Join(",", Tools.Where(t => int.Parse(t[3], CultureInfo.InvariantCulture) <= lv).Select(t => t[0])); }
        // the last few things assistants asked, for Settings (newest first)
        static readonly List<string> recent = new List<string>();
        public static string RecentText() { lock (recent) return string.Join(" · ", recent.Take(3)); }
        static void Note(string what) { lock (recent) { recent.Insert(0, what + " " + DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture)); if (recent.Count > 10) recent.RemoveAt(10); } }
        // runs the ask; only one that succeeded is listed as "Last asked" (H1-41): refused, denied and failed asks are not
        // Ask's own check runs (AskWindow's bridge "run"): Ask asked the person on its own strip first, so the agents' level and
        // card don't apply to them
        [ThreadStatic] static bool fromAsk;
        internal static Tuple<bool, string> RunForAsk(string tool, Dictionary<string, object> args, Monitor m) { fromAsk = true; try { return Run(tool, args, m); } finally { fromAsk = false; } }
        internal static Tuple<bool, string> Run(string tool, Dictionary<string, object> args, Monitor m, Func<bool> alive = null)
        {
            var r = RunAsked(tool, args, m, alive);
            if (r.Item1 && tool != "__allowed") Note(tool);
            return r;
        }
        static Tuple<bool, string> RunAsked(string tool, Dictionary<string, object> args, Monitor m, Func<bool> alive)
        {
            if (tool == "__allowed") return Tuple.Create(true, Allowed());
            var def = Tools.FirstOrDefault(t => t[0] == tool);
            if (def == null) return Tuple.Create(false, "Unknown tool: " + tool);
            int need = int.Parse(def[3], CultureInfo.InvariantCulture);
            lock (askedAt) { askedAt.RemoveAll(t => (DateTime.UtcNow - t).TotalSeconds > 60); if (askedAt.Count >= 30) return Tuple.Create(false, "Resource limit: 30 questions a minute - wait a moment."); askedAt.Add(DateTime.UtcNow); }
            if (!fromAsk && Cfg.McpLevel < need) return Tuple.Create(false, "Not allowed: AdeeboMeter's Settings > General > AI assistants is at '" + LevelName(Cfg.McpLevel) + "'; " + tool + " needs '" + LevelName(need) + "'. Only the user can change that.");
            Program.Log("mcp: " + tool);
            if (tool == "shell") return Shell(args, alive);
            if (need == 3)
            {
                // security review 5 Dec (F5): the card shows the destination as parsed (host:port), never the assistant's raw text,
                // and a target that isn't a destination is turned down before anyone is asked
                if (tool != "flush_dns")
                {
                    string t0 = Arg(args, "target"), h0, e0 = ""; int p0; bool s0;
                    if (t0 == "" || !DestCheck.Parse(t0, out h0, out p0, out s0, out e0)) return Tuple.Create(false, "Not a destination: " + (t0 == "" ? "give a host name or address" : e0));
                }
                string what = WhatActs(tool, args);
                if (tool == "pin_destination") { string hn = HomeBlocked(Arg(args, "target")); if (hn != null) return Tuple.Create(false, hn); }
                if (alive != null && !alive()) return Tuple.Create(false, "The assistant hung up before it was asked.");   /* hunt 19 H1-13: no card for a conversation that's gone */
                /* the person's yes from door_allow is used up here; without one they are asked now */
                string why; if (!fromAsk && !TakeGrant(tool, args) && !Approve(what, out why, 300000)) { Program.Log("mcp: " + tool + " not allowed - " + why); return Tuple.Create(false, "The user didn't allow it (" + why + ")."); }
            }
            if (tool == "check_destination")
            {
                string hn = HomeBlocked(Arg(args, "target")); if (hn != null) return Tuple.Create(false, hn);
                string h0, e0 = ""; int p0; bool t0; string tg0 = Arg(args, "target").Trim();   /* 20 Dec: a target it can't check is said before it costs one of the 6 */
                if (tg0 == "" || !DestCheck.Parse(tg0, out h0, out p0, out t0, out e0)) return Tuple.Create(false, "Not a destination AdeeboMeter can check: " + (tg0 == "" ? "give a host name or address" : e0));
            }
            // hunt 19 H1-15: the tools that measure for up to a minute (or scan the PC) share the heavy limit with heavy checks
            if (Measures(tool))
            {
                lock (heavyAt) { heavyAt.RemoveAll(t => (DateTime.UtcNow - t).TotalMinutes > 10); if (heavyAt.Count(t => (DateTime.UtcNow - t).TotalMinutes <= 10) >= 6) return Tuple.Create(false, "Resource limit: 6 measuring checks (what's wrong, where it breaks, a destination, the PC report) per 10 minutes - try again in a few minutes."); heavyAt.Add(DateTime.UtcNow); }
            }
            if (tool == "run_check")
            {
                object io0; var in0 = args.TryGetValue("inputs", out io0) ? io0 as List<object> : null;
                foreach (var x in (in0 ?? new List<object>()).Take(8)) { var xs = x as string; if (xs == null) continue; string hn = HomeBlocked(xs.Trim(), true); if (hn != null) return Tuple.Create(false, hn); }
            }
            // hunt 19 H1-11: instant answers (status, the list, history, what's been seen) never queue behind a 6-minute check
            if (Instant(tool)) return Do(tool, args, m);
            lock (runLock)
            {
                if (alive != null && !alive()) return Tuple.Create(false, "The assistant hung up while this waited - not run.");
                // hunt 19 H1-4: asked again just before it runs - a Yes clicked after AI assistants were turned off or down (or a request
                // that waited on another one meanwhile) does nothing
                if (!fromAsk && Cfg.McpLevel < need) return Tuple.Create(false, "Not allowed any more: AI assistants were turned off or down in AdeeboMeter's Settings while this waited.");
                return Do(tool, args, m);
            }
        }
        internal static bool Instant(string tool) { return tool == "catalog" || tool == "status" || tool == "list_checks" || tool == "history_day" || tool == "recent_events" || tool == "my_internet"; }
        internal static bool Measures(string tool) { return tool == "whats_wrong" || tool == "where_is_the_break" || tool == "check_destination" || tool == "pc_report"; }
        static Tuple<bool, string> Do(string tool, Dictionary<string, object> args, Monitor m)
        {
            switch (tool)
            {
                case "catalog": return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "items", Catalog(Arg(args, "word")) }, { "how", "run any of them with the shell tool: its usage line, or man <name> first" } }));
                case "my_internet":
                    {
                        var v = MyNet.Current;
                        if (v == null || (v.Samples == 0 && v.Places.Count == 0 && v.Apps.Count == 0)) return Tuple.Create(true, "{\"note\":\"Nothing seen yet - open AdeeboMeter's My Internet > Internet traffic once (it watches who this PC talks to).\"}");
                        int all = Math.Max(1, v.Secure + v.Web + v.OtherPort);
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> {
                            { "watching", v.Running }, { "watched_seconds", (double)v.Secs }, { "connections_seen", (double)v.Unique }, { "open_now", (double)v.Active },
                            /* hunt 19 H1-10: port 443 is what was counted - said so, and over the connections kept (past the cap, a part) */
                            { "port_443_pct", Math.Round(100.0 * v.Secure / all) }, { "ipv6_pct", Math.Round(100.0 * v.V6 / Math.Max(1, v.V4 + v.V6)) }, { "percent_of", (double)(v.Secure + v.Web + v.OtherPort) }, { "truncated", v.Unique > v.Secure + v.Web + v.OtherPort },
                            { "apps", v.Apps.Take(15).Select(a => (object)new Dictionary<string, object> { { "app", a.Name }, { "connections", (double)a.Flows }, { "open_now", (double)a.Active }, { "countries", (double)a.Countries } }).ToList() },
                            { "countries", v.Places.Take(20).Select(p => (object)new Dictionary<string, object> { { "country", p.Cc }, { "connections", (double)p.Flows }, { "apps", string.Join(", ", p.Apps.Take(4).Select(x => x.Key)) } }).ToList() },
                            { "busiest", v.Top.Select(a => (object)new Dictionary<string, object> { { "address", a.Ip }, { "app", a.App }, { "port", (double)a.Port }, { "country", a.Cc ?? "" }, { "connections", (double)a.Conns } }).ToList() },
                            { "note", "Country = where the address is registered, not where the server stands." } }));
                    }
                case "history_day":
                    {
                        string ds = Arg(args, "date"); DateTime d = DateTime.Today;
                        if (ds != "" && !DateTime.TryParseExact(ds, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return Tuple.Create(false, "The date must be yyyy-mm-dd, e.g. " + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                        if (d.Date > DateTime.Today) return Tuple.Create(false, "That date is in the future.");
                        var ev = AdeeboMeter.History.EventsOf(d.Date) ?? new List<Timeline.Ev>();
                        var days = AdeeboMeter.History.Days(true).OrderByDescending(x => x).Take(60).Select(x => (object)x.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> {
                            { "date", d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
                            /* hunt 19 H1-14: the newest 300, said when there were more */
                            { "events_total", (double)ev.Count }, { "truncated", ev.Count > 300 },
                            { "events", ev.OrderByDescending(e => e.T).Take(300).OrderBy(e => e.T).Select(e => (object)new Dictionary<string, object> { { "time", e.T.ToString("HH:mm:ss", CultureInfo.InvariantCulture) }, { "level", (double)e.Lv }, { "kind", e.Kind ?? "" }, { "what", e.Text ?? "" } }).ToList() },
                            { "days_kept", days }, { "note", ev.Count == 0 ? "Nothing recorded that day (AdeeboMeter wasn't running, or nothing happened)." : "level: 0 fine, 1 worth a look, 2 problem." } }));
                    }
                case "list_checks":
                    {
                        var f = CheckList; var l = f != null ? f() : null;
                        if (l == null) return Tuple.Create(false, "The checks list isn't ready - try again in a moment.");
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "checks", l }, { "how", "run_check with id and inputs (strings, in this order; empty = the default)" } }));
                    }
                case "run_check":
                    {
                        string id = Arg(args, "id"); if (id == "") return Tuple.Create(false, "Give the id of a check from list_checks.");
                        object io; var inl = args.TryGetValue("inputs", out io) ? io as List<object> : null;
                        if (io != null && inl == null) return Tuple.Create(false, "inputs must be a list of strings, e.g. [\"example.com\"].");   /* 19 Dec (H1-29): said, never silently the defaults */
                        if (inl != null) { var odd = inl.FirstOrDefault(x => x != null && !(x is string) && !(x is double)); if (odd != null) return Tuple.Create(false, "Each input is a string (or a number) - got " + (odd is bool ? "true/false" : odd is List<object> ? "a list" : "an object") + "."); if (inl.Count > 8 || inl.OfType<string>().Any(x => x.Length > 300)) return Tuple.Create(false, "At most 8 inputs of 300 characters each."); }
                        var ins = (inl ?? new List<object>()).Take(8).Select(x => x is string ? ((string)x).Trim() : x is double ? ((double)x).ToString(CultureInfo.InvariantCulture) : "").Select(x => x.Length > 300 ? x.Substring(0, 300) : x).ToArray();
                        var cr = CheckRun; if (cr == null) return Tuple.Create(false, "Checks aren't ready - try again in a moment.");
                        var ca = CheckAllowed; if (ca != null && !ca(id)) return Tuple.Create(false, "'" + id + "' isn't offered to assistants (it needs a password, sends test packets of your own making, or changes something) - pick one from list_checks.");
                        if (FullView.McpHeavy(id))
                        {
                            lock (heavyAt) { heavyAt.RemoveAll(t => (DateTime.UtcNow - t).TotalMinutes > 10); if (heavyAt.Count >= 3) return Tuple.Create(false, "Resource limit: 3 heavy checks (speed test, MTR, disk or memory tests) per 10 minutes - try again later or use a lighter check."); heavyAt.Add(DateTime.UtcNow); }
                        }
                        var run = new Toolkit.Run { Deadline = DateTime.UtcNow.AddMinutes(6) }; var done = new ManualResetEventSlim(false); string title = id; List<string[]> rows = null;
                        lock (inFlight) inFlight.Add(run);
                        try
                        {
                            cr(id, ins, run, (t, res) => { title = t; rows = res; done.Set(); });
                            var until = DateTime.UtcNow.AddMinutes(6);
                            while (!done.Wait(1000))
                            {
                                if ((!fromAsk && Cfg.McpLevel < 2) || run.Stop) { run.Stop = true; return Tuple.Create(false, "AI assistants were turned off in AdeeboMeter - the check was stopped."); }   /* outstanding report */
                                if (DateTime.UtcNow > until) { run.Stop = true; return Tuple.Create(false, "The check didn't finish in 6 minutes and was stopped."); }
                            }
                        }
                        finally { lock (inFlight) inFlight.Remove(run); }
                        if (!fromAsk && Cfg.McpLevel < 2) return Tuple.Create(false, "AI assistants were turned off in AdeeboMeter - the answer wasn't sent.");
                        var outRows = (rows ?? new List<string[]>()).Take(400).Select(rw => (object)new Dictionary<string, object> {
                            { "level", rw.Length > 0 ? rw[0] : "" }, { "name", rw.Length > 1 ? rw[1] : "" }, { "value", rw.Length > 2 ? rw[2] : "" }, { "advice", rw.Length > 3 ? rw[3] : "" }, { "evidence", rw.Length > 4 ? rw[4] : "" } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "check", id }, { "title", title }, { "measured_at", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) }, { "rows", outRows } }));
                    }
                case "flush_dns": { var fr = OnUi(() => CareFix.FlushDns()); try { Ledger.Fix("Flush DNS", "an assistant"); } catch (Exception e) { if (e is OutOfMemoryException) throw; } return Tuple.Create(true, fr); }   /* 20 Dec: tied to the open incident - what followed is said when it closes */
                case "pin_destination":
                case "unpin_destination":
                    {
                        string raw = Arg(args, "target"), h; int pt; bool tls; string err = "";
                        if (raw == "" || !DestCheck.Parse(raw, out h, out pt, out tls, out err)) return Tuple.Create(false, "Not a destination: " + (raw == "" ? "give a host name or address" : err));
                        /* 13 Dec review: kept as the card showed it (host, or host:port when not 443) - never the assistant's raw text */
                        string target = PinText(h, pt);
                        bool add = tool == "pin_destination";
                        string said = OnUi(() =>
                        {
                            lock (Cfg.Pins)
                            {
                                var have = Cfg.Pins.FirstOrDefault(p => string.Equals(p, target, StringComparison.OrdinalIgnoreCase) || SameDest(p, h, pt));
                                if (add && have != null) return "Already watched: " + target;
                                if (add && Cfg.Pins.Count >= 5) return "Not added: 5 destinations are watched already - unpin one first.";
                                if (!add && have == null) return "Not watched: " + target;
                                if (add) Cfg.Pins.Add(target); else Cfg.Pins.Remove(have);
                            }
                            Cfg.Save(); return (add ? "Now watched: " : "No longer watched: ") + target;
                        });
                        return Tuple.Create(!said.StartsWith("Not", StringComparison.Ordinal), said);
                    }
                case "status": return Tuple.Create(true, Json.Write(Status(m)));
                case "events_since": case "incidents": case "compare": case "seen_before": case "differences": case "incident_file": case "daily_summary":
                    return Memory.Answer(tool, args);
                case "recent_events":
                    {
                        object ho; double h = args.TryGetValue("hours", out ho) && ho is double ? (double)ho : 24; h = Math.Max(1, Math.Min(72, h));
                        var since = DateTime.Now.AddHours(-h);
                        // hunt 19 H1-14: the kept day files too (the screen's list holds two hours) - the newest 300, said when cut
                        var all = new List<Timeline.Ev>(m.Events.Recent(300).Where(e => e.T >= since));
                        for (var day = since.Date; day <= DateTime.Today; day = day.AddDays(1)) { var kept = AdeeboMeter.History.EventsOf(day); if (kept != null) all.AddRange(kept.Where(e => e.T >= since)); }
                        var uniq = all.GroupBy(e => e.T.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "|" + (e.Text ?? "")).Select(g => g.First()).OrderByDescending(e => e.T).ToList();
                        var ev = uniq.Take(300).Select(e => (object)new Dictionary<string, object> { { "time", e.T.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "level", (double)e.Lv }, { "kind", e.Kind ?? "" }, { "what", e.Text ?? "" } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "hours", h }, { "events_total", (double)uniq.Count }, { "truncated", uniq.Count > 300 }, { "events", ev }, { "note", ev.Count == 0 ? "Nothing happened in that time (or AdeeboMeter started after it)." : "Newest first. level: 0 fine, 1 worth a look, 2 problem." } }));
                    }
                case "whats_wrong":
                    {
                        var r = new GuideRun(); Investigate.Run("whats", m, r, delegate { });
                        int lv = Report.Verdict(r);
                        return Tuple.Create(true, Report.Json(m, r, lv));
                    }
                case "where_is_the_break":
                    {
                        var r = new BreakResult(); BreakCheck.Run(m, r, MyNet.Current.Top.ToList(), delegate { });
                        string[] names = { "This PC", "Your router", "Your provider", "Name lookups", "Big sites", "Your apps' servers" };
                        var steps = new List<object>();
                        for (int i = 0; i < 6; i++) steps.Add(new Dictionary<string, object> { { "step", names[i] }, { "level", (double)r.Lv[i] }, { "seen", r.Val[i] ?? "" } });
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> {
                            { "verdict", r.Verdict ?? "" }, { "level", (double)r.Level }, { "break_at", r.BreakAt >= 0 && r.BreakAt < 6 ? names[r.BreakAt] : "none" },
                            { "confidence", r.Sure ? "Confirmed" : "Likely" }, { "basis", r.Basis ?? "" }, { "proxied", r.Proxied }, { "sign_in_page", r.Captive },
                            { "steps", steps }, { "levels", "0 fine, 1 note, 2 failed, 3 skipped" } }));
                    }
                case "check_destination":
                    {
                        object to; string target = args.TryGetValue("target", out to) ? (to as string ?? "").Trim() : "";
                        string h; int pt; bool tls; string err = "";
                        if (target == "" || !DestCheck.Parse(target, out h, out pt, out tls, out err)) return Tuple.Create(false, "Not a destination AdeeboMeter can check: " + (target == "" ? "give a host name or address" : err));
                        var r = new DestResult(); DestCheck.Run(target, r, delegate { }, m);
                        return Tuple.Create(true, r.Text());
                    }
                case "pc_report":
                    {
                        var rows = AdeeboMeter.PcReport.Run(m, new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(60) });
                        var sb = new StringBuilder("AdeeboMeter " + Program.Version + " · PC report · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "\n(level: 0 fine, 1 worth a look, 2 problem)\n");
                        foreach (var rw in rows)
                        {
                            if (rw.Length < 3) continue;
                            if (rw[0] == "-1") { sb.Append("\n").Append(rw[1]).Append("\n"); continue; }
                            sb.Append("  [").Append(rw[0]).Append("] ").Append(rw[1]).Append(": ").Append(rw[2]);
                            if (rw.Length > 3 && rw[3] != "") sb.Append(" - ").Append(rw[3]);
                            sb.Append("\n");
                        }
                        return Tuple.Create(true, sb.ToString());
                    }
            }
            return Tuple.Create(false, "Unknown tool: " + tool);
        }
        // security hunt 13 Dec: an argument with a control character in it (a line break hidden in a pin) counts as not given
        static string Arg(Dictionary<string, object> a, string k) { object v; if (a == null || !a.TryGetValue(k, out v) || !(v is string)) return ""; string s = ((string)v).Trim(); foreach (char ch in s) if (ch < ' ' || ch == '\u007f') return ""; return s; }
        // on the app's own thread (settings, the clipboard, cards are only touched there)
        static string OnUi(Func<string> f, int waitMs = 70000)
        {
            bool fa = fromAsk;
            var c = ui; if (c == null) return f();
            // hang hunt 13 Dec: posted and waited for 70 s (the approval card's own limit is 60) - Send waited for ever, holding the
            // request lock, so a busy window queued every assistant request behind it
            string r = null; Exception ex = null; var done = new ManualResetEventSlim(false);
            // hunt 19 H3-5: a post that waited past the limit never runs later (a pin added after the assistant was told "busy")
            int state = 0;   /* 0 waiting, 1 running, 2 given up */
            c.Post(_ => { if (Interlocked.CompareExchange(ref state, 1, 0) != 0) { done.Dispose(); return; } if (!fa && Cfg.McpLevel == 0) { ex = new InvalidOperationException("AI assistants were turned off in AdeeboMeter - nothing was done."); done.Set(); return; } try { r = f(); }   /* outstanding report: no pin or note lands after Off */ catch (Exception e) { ex = e; } finally { done.Set(); } }, null);
            if (!done.Wait(waitMs))
            {
                if (Interlocked.CompareExchange(ref state, 2, 0) == 0) throw new InvalidOperationException("AdeeboMeter's window is busy - try again in a moment");
                done.Wait();   /* it started just in time: its answer is the answer */
            }
            done.Dispose();
            if (ex != null) throw new InvalidOperationException(ex.Message, ex);
            return r;
        }
        // Settings > AI assistants > Ask before acting: "window" (a card over AdeeboMeter's window, only while it's open),
        // "popup" (a card on top of everything, even with the window closed - the user's choice). Always asked:
        // Adeeb, 20 Dec 2026 - there is no "Don't ask"; an old saved "none" reads as "window".
        // Asked cards answer No by themselves after 60 s, and No is the default button.
        public static Func<string, string, bool> AskHook;
        // the Toolbox checks, through the phone's gate in a never-shown view (AppCtx.WireMcp)
        public static Func<List<object>> CheckList; public static Func<string, bool> CheckAllowed; public static Action<string, string[], Toolkit.Run, Action<string, List<string[]>>> CheckRun;
        // resource limits: at most 30 questions a minute, 3 heavy checks per 10 minutes (a looping assistant can't load the PC)
        internal static readonly List<DateTime> heavyAt = new List<DateTime>(), askedAt = new List<DateTime>();   /* the self-test answers instead of a person */
        internal static DateTime refusedUntil = DateTime.MinValue;
        internal static string PinText(string h, int port) { string host = h.Contains(":") ? "[" + h + "]" : h; return port == 443 ? host : host + ":" + port.ToString(CultureInfo.InvariantCulture); }
        static bool SameDest(string pin, string h, int port) { string h2, e2; int p2; bool t2; return DestCheck.Parse(pin, out h2, out p2, out t2, out e2) && p2 == port && string.Equals(h2, h, StringComparison.OrdinalIgnoreCase); }
        // 13 Dec (Adeeb: "yes blocked"): a check an assistant starts may not point at this PC or the home network (loopback,
        // private, link-local, carrier NAT, multicast; a name that resolves to one, or a single-label/.local name) unless
        // Settings > AI assistants > Home network allows it. null = fine. loose: an input that isn't a destination is fine.
        internal static Func<string, IPAddress[]> Resolve = h => { try { var t = Dns.GetHostAddressesAsync(h); return t.Wait(2000) ? t.Result : new IPAddress[0]; } catch (Exception e) { if (e is OutOfMemoryException) throw; return new IPAddress[0]; } };
        internal static string HomeBlocked(string target, bool loose = false)
        {
            if (Cfg.McpHome || string.IsNullOrEmpty(target)) return null;
            const string no = "Not allowed: checks from an assistant can't reach this PC or the home network. The user can allow it in AdeeboMeter's Settings > General > Home network for assistants.";
            const string unsure = "Not allowed: the name didn't resolve, so it couldn't be confirmed to be outside the home network. Check the spelling, or the user can run it from AdeeboMeter, or allow it in Settings > General > Home network for assistants.";
            string h, e; int p; bool t;
            if (!DestCheck.Parse(target, out h, out p, out t, out e))
            {
                // 19 Dec PC review: not a destination by our rules, but a check's own input may still take it - 127.1, 2130706433,
                // 0x7f000001 and 10.0.0.0/24 are addresses to Windows. Read it as Windows would and judge that address. A bare
                // number that lands in 0.x.x.x (a count, "30") is left alone: Windows can't connect there.
                int pf; var la = LooseAddr(target, out pf);
                if (la == null) return null;
                if (pf >= 0) return CidrHome(la, pf) ? no : null;
                bool zero = la.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && la.GetAddressBytes()[0] == 0;
                return Home(la) && !zero ? no : null;
            }
            string hl = h.ToLowerInvariant().TrimEnd('.'); int zone = hl.IndexOf('%'); if (zone >= 0) hl = hl.Substring(0, zone);
            IPAddress ip;
            if (IPAddress.TryParse(hl, out ip)) return Home(ip) ? no : null;
            bool word = !hl.Contains(".");
            if (hl == "localhost" || hl.EndsWith(".localhost", StringComparison.Ordinal) || hl.EndsWith(".local", StringComparison.Ordinal) || hl.EndsWith(".lan", StringComparison.Ordinal) || hl.EndsWith(".home.arpa", StringComparison.Ordinal) || hl.EndsWith(".internal", StringComparison.Ordinal) || (word && !loose)) return no;
            // 19 Dec PC review: a single word in a check's inputs may be a choice ("google") or a name on this network ("router",
            // "nas") - it is looked up, and blocked if it lands at home
            var all = Resolve(hl) ?? new IPAddress[0];
            if (all.Any(Home)) return no;
            // 19 Dec PC review: no answer (timeout, no such name) used to count as allowed - the check would then look it up again
            // itself and could land at home. A destination, or an input that looks like a host name, is turned down with the reason.
            if (all.Length == 0 && !word && (!loose || NameLike(hl))) return unsure;
            return null;
        }
        static bool NameLike(string hl) { int d = hl.LastIndexOf('.'); string tld = hl.Substring(d + 1); return tld.Length >= 2 && tld.All(c => c >= 'a' && c <= 'z' || c == '-'); }   /* "v1.2" isn't a host; "nas.example.com" is */
        // 19 Dec PC review: the address an input means to Windows, in forms DestCheck.Parse refuses: short and number forms
        // (inet_aton: 127.1, 2130706433, 0x7f000001, 0177.0.0.1), a CIDR range (prefix out, else -1), a URL, [v6]/n
        internal static IPAddress LooseAddr(string s, out int prefix)
        {
            prefix = -1; s = (s ?? "").Trim(); if (s.Length == 0 || s.Length > 300) return null;
            int sc = s.IndexOf("://", StringComparison.Ordinal); if (sc > 0) s = s.Substring(sc + 3);
            int cut = s.IndexOfAny(new[] { '?', '#' }); if (cut >= 0) s = s.Substring(0, cut);
            int at = s.LastIndexOf('@'); if (at >= 0) s = s.Substring(at + 1);
            string host, after = "";
            if (s.StartsWith("[", StringComparison.Ordinal)) { int rb = s.IndexOf(']'); if (rb < 0) return null; host = s.Substring(1, rb - 1); after = s.Substring(rb + 1); }
            else { int sl = s.IndexOf('/'); if (sl >= 0) { after = s.Substring(sl); s = s.Substring(0, sl); } host = s; if (host.Count(c => c == ':') == 1) host = host.Substring(0, host.IndexOf(':')); }
            if (after.StartsWith(":", StringComparison.Ordinal)) { int sl2 = after.IndexOf('/'); after = sl2 >= 0 ? after.Substring(sl2) : ""; }
            if (after.StartsWith("/", StringComparison.Ordinal)) { int pf; string r = after.Substring(1); if (r.Length > 0 && r.Length <= 3 && int.TryParse(r, NumberStyles.None, CultureInfo.InvariantCulture, out pf)) prefix = pf; }
            int z = host.IndexOf('%'); if (z >= 0) host = host.Substring(0, z);
            if (host.Length == 0) return null;
            if (!host.Contains(":")) return InetAton(host);   /* Windows' reading first: 0177.0.0.1 is 127.0.0.1 to it */
            IPAddress a; return IPAddress.TryParse(host, out a) ? a : null;
        }
        // Windows' (and BSD's) reading of an IPv4 address: 1 to 4 parts, each decimal, octal (leading 0) or hex (0x); the last
        // part fills the bytes left over
        internal static IPAddress InetAton(string h)
        {
            var parts = h.Split('.'); if (parts.Length < 1 || parts.Length > 4) return null;
            var v = new ulong[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string x = parts[i]; ulong n = 0;
                if (x.Length == 0 || x.Length > 12) return null;
                if (x.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { if (x.Length == 2 || !ulong.TryParse(x.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out n)) return null; }
                else if (x.Length > 1 && x[0] == '0') { foreach (char c in x.Substring(1)) { if (c < '0' || c > '7') return null; n = n * 8 + (ulong)(c - '0'); } }
                else if (!ulong.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out n)) return null;
                v[i] = n;
            }
            int k = parts.Length; ulong r = 0;
            for (int i = 0; i < k - 1; i++) { if (v[i] > 255) return null; r |= v[i] << (24 - 8 * i); }
            ulong max = k == 1 ? 0xFFFFFFFFUL : k == 2 ? 0xFFFFFFUL : k == 3 ? 0xFFFFUL : 0xFFUL;
            if (v[k - 1] > max) return null;
            r |= v[k - 1];
            return new IPAddress(new[] { (byte)(r >> 24), (byte)(r >> 16), (byte)(r >> 8), (byte)r });
        }
        // a range reaches home if it overlaps any home block (this network, private, carrier NAT, loopback, link-local, multicast and up)
        static readonly uint[] homeNet = { 0x00000000, 0x0A000000, 0x64400000, 0x7F000000, 0xA9FE0000, 0xAC100000, 0xC0A80000, 0xE0000000 };
        static readonly int[] homeLen = { 8, 8, 10, 8, 16, 12, 16, 3 };
        static Tuple<byte[], int> H6(string a, int len) { return Tuple.Create(IPAddress.Parse(a).GetAddressBytes(), len); }
        static readonly Tuple<byte[], int>[] home6 = { H6("::", 127), H6("::ffff:0:0", 96), H6("64:ff9b::", 96), H6("fc00::", 7), H6("fe80::", 10), H6("fec0::", 10), H6("ff00::", 8) };   /* unspecified and loopback, mapped, NAT64, unique-local, link, site, multicast */
        internal static bool CidrHome(IPAddress a, int prefix)
        {
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            if (a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                /* 20 Dec: overlap with each v6 home block, as for v4 - fe00::/8 holds all of fe80::/10 though fe00:: itself isn't home */
                if (Home(a)) return true;
                var b6 = a.GetAddressBytes(); int pl6 = Math.Min(Math.Max(prefix, 0), 128);
                foreach (var hb in home6)
                {
                    int m = Math.Min(pl6, hb.Item2); bool same = true;
                    for (int bit = 0; bit < m && same; bit++) { int by = bit >> 3, sh = 7 - (bit & 7); if (((b6[by] >> sh) & 1) != ((hb.Item1[by] >> sh) & 1)) same = false; }
                    if (same) return true;
                }
                return false;
            }
            var b = a.GetAddressBytes(); uint net = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
            int pl = Math.Min(Math.Max(prefix, 0), 32);
            for (int i = 0; i < homeNet.Length; i++)
            {
                int m = Math.Min(pl, homeLen[i]); uint mask = m == 0 ? 0u : 0xFFFFFFFFu << (32 - m);
                if ((net & mask) == (homeNet[i] & mask)) return true;
            }
            return false;
        }
        internal static bool Home(IPAddress a)
        {
            if (a == null) return true;
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            if (IPAddress.IsLoopback(a) || IspReport.Private(a)) return true;
            var b = a.GetAddressBytes();
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return b[0] == 0 || b[0] >= 224;   /* this network, multicast, reserved, broadcast */
            return a.Equals(IPAddress.IPv6Any) || b[0] == 0xFF;   /* :: and multicast */
        }
        static bool Approve(string what, out string why, int ms)
        {
            string mode = Cfg.McpAsk; why = "";
            // 13 Dec review: after a No, nothing more is asked for a minute - an assistant can't wear the user down with cards
            if (DateTime.UtcNow < refusedUntil) { why = "you said no less than a minute ago - wait, then ask the user again"; return false; }
            if (AskHook != null) { bool ok = AskHook(what, mode); why = ok ? "allowed" : "said no"; if (!ok) refusedUntil = DateTime.UtcNow.AddSeconds(60); return ok; }
            string answer = OnUi(() =>
            {
                Form owner = null;
                foreach (Form f in Application.OpenForms) if ((f is FullView || f is AskWindow) && f.Visible && !f.IsDisposed) { owner = f; break; }
                if (mode == "window" && owner == null) return "closed";
                var r = AskCard.ShowTimed(mode == "window" ? owner : null, L.F("An AI assistant asks to {0}.", what) + "\n\n" + L.T("Allow it only if you asked the assistant for this."), L.T("AI assistant"), ms);
                return r == DialogResult.Yes ? "yes" : "no";
            }, ms + 10000);
            if (answer == "no") refusedUntil = DateTime.UtcNow.AddSeconds(60);
            why = answer == "closed" ? "AdeeboMeter's window is closed - open it to approve, or choose pop-ups in Settings" : answer == "yes" ? "allowed" : "said no or didn't answer in " + (ms / 1000).ToString(CultureInfo.InvariantCulture) + " s";
            return answer == "yes";
        }
        // ---------------------------------------------------------------- the Terminal with no window (FullView.ShellAgent.cs)
        // One path for agents (the shell tool) and Ask (its shell_run bridge call): the line is classed from the shell's own
        // knowledge of its commands, test traffic counts toward an allowance of 2 runs an hour shared by both, and what
        // writes or changes something needs the person's yes for the exact line. The shell itself still holds every command.
        public static Func<FullView> ShellView;   /* the never-shown view the checks run in (AppCtx.WireMcp) */
        public static Action<int> ShellBusy;
        [ThreadStatic] internal static string Session;   /* which agent (AskWindow's door_tool), or Ask */
        internal static readonly List<DateTime> trafficAt = new List<DateTime>();
        internal const int TrafficPerHour = 2;
        internal static int TrafficUsed() { lock (trafficAt) { trafficAt.RemoveAll(t => (DateTime.UtcNow - t).TotalMinutes > 60); return trafficAt.Count; } }
        internal static void TrafficNote() { lock (trafficAt) trafficAt.Add(DateTime.UtcNow); }
        internal static string TrafficWarning() { int n = TrafficUsed(); return string.Format(CultureInfo.InvariantCulture, "Warning: test traffic was already sent {0} times in the last hour (the allowance is {1} an hour). More can slow your network, cost data on a metered link, or set off a company network's alarms.", n, TrafficPerHour); }
        internal static string ShellText(Dictionary<string, object> a)
        {
            object v; if (a == null || !a.TryGetValue("command", out v) || !(v is string)) return "";
            string s = ((string)v).Replace("\r\n", "\n").Trim();
            foreach (char ch in s) if ((ch < ' ' && ch != '\n' && ch != '\t') || ch == '\u007f') return "";
            return s.Length > 20000 ? "" : s;
        }
        static int ShellTimeout(Dictionary<string, object> a) { object v; double d = a != null && a.TryGetValue("timeout_s", out v) && v is double ? (double)v : 60; return (int)Math.Max(1, Math.Min(600, d)); }
        static FullView View() { var f = ShellView; return f == null ? null : f(); }
        // what the line needs (FullView.NeedTraffic / NeedAct bits) and why, in a few words
        internal static int ShellNeeds(string session, string cmd, out string why)
        {
            why = ""; var v = View(); if (v == null) return -1;
            string w = ""; int n = v.AgentNeeds(session, cmd, out w);
            int nv = w.IndexOf(FullView.NeverMark, StringComparison.Ordinal); if (nv >= 0) { string rest = w.Substring(nv + 1); int end = rest.IndexOf("; ", StringComparison.Ordinal); why = "Not run: " + (end >= 0 ? rest.Substring(0, end) : rest); return -2; }
            why = w; return n;
        }
        internal static string ShellSay(string cmd) { string one = Program.Plain(cmd.Replace("\n", " ; ")); return one.Length > 300 ? one.Substring(0, 300) + "..." : one; }
        // runs it (the yes, if one was needed, was given): its answer as JSON {exit, out, cwd, truncated, data?}
        internal static string ShellExec(string session, string cmd, int timeoutS, bool act, bool traffic, Func<bool> alive)
        {
            var v = View(); if (v == null) throw new InvalidOperationException("AdeeboMeter's shell isn't ready yet - try again in a moment");
            var busy = ShellBusy; if (busy != null) busy(1);
            try { Program.Log("shell (" + session + "): " + (act ? "act" : traffic ? "traffic" : "look")); return Json.Write(v.AgentShell(session, cmd, timeoutS, act, traffic, () => (alive == null || alive()) && (fromAskRun || Cfg.McpLevel > 0))); }
            finally { if (busy != null) busy(-1); }
        }
        [ThreadStatic] static bool fromAskRun;
        static Tuple<bool, string> Shell(Dictionary<string, object> args, Func<bool> alive)
        {
            string cmd = ShellText(args); if (cmd == "") return Tuple.Create(false, "Give command: one line or a script, e.g. help, tools dns, ping 1.1.1.1 4 (no control characters, at most 20,000 characters).");
            string session = "agent:" + (Session ?? "0"), why; int need = ShellNeeds(session, cmd, out why);
            if (need == -2) return Tuple.Create(false, why);
            if (need < 0) return Tuple.Create(false, "AdeeboMeter's shell isn't ready yet - try again in a moment.");
            bool act = (need & FullView.NeedAct) != 0, traffic = (need & FullView.NeedTraffic) != 0; string said = ShellSay(cmd);
            if (act)
            {
                if (Cfg.McpLevel < 3) return Tuple.Create(false, "Not run: " + (why == "" ? "this line changes something" : why) + ". AdeeboMeter's AI assistants setting is at '" + LevelName(Cfg.McpLevel) + "', which lets an assistant read and measure only; writing or changing needs 'Act' and the user's yes. Only the user can change that, in Settings > General > AI assistants.");
                if (alive != null && !alive()) return Tuple.Create(false, "The assistant hung up before it was asked.");
                string w; if (!Approve(L.T("run this in AdeeboMeter's Terminal: ") + said + (traffic && TrafficUsed() >= TrafficPerHour ? "\n\n" + TrafficWarning() : ""), out w, 300000)) return Tuple.Create(false, "The user didn't allow it (" + w + ").");
            }
            else if (traffic && TrafficUsed() >= TrafficPerHour)
            {
                if (alive != null && !alive()) return Tuple.Create(false, "The assistant hung up before it was asked.");
                string w; if (!Approve(L.T("send test traffic from AdeeboMeter's Terminal: ") + said + "\n\n" + TrafficWarning(), out w, 300000)) return Tuple.Create(false, "Not run: test traffic is limited to " + TrafficPerHour + " runs an hour without asking, and the user didn't allow more (" + w + "). " + TrafficWarning());
            }
            if (traffic) TrafficNote();
            return Tuple.Create(true, ShellExec(session, cmd, ShellTimeout(args), act, traffic, alive));
        }
        // the app's own calls for the Terminal's commands (FullView.ShellApp.cs): Do itself, without the assistants' level - the shell
        // classed and asked already. For an agent's line the home-network rule and the measuring limit still hold, as here.
        internal static Tuple<bool, string> Call(string tool, Dictionary<string, object> args, Monitor m, bool agent)
        {
            if (agent && (tool == "check_destination" || tool == "pin_destination")) { string hn = HomeBlocked(Arg(args, "target")); if (hn != null) return Tuple.Create(false, hn); }
            if (agent && Measures(tool)) lock (heavyAt) { heavyAt.RemoveAll(t => (DateTime.UtcNow - t).TotalMinutes > 10); if (heavyAt.Count >= 6) return Tuple.Create(false, "Resource limit: 6 measuring checks per 10 minutes - try again in a few minutes."); heavyAt.Add(DateTime.UtcNow); }
            bool was = fromAsk; fromAsk = true;   /* OnUi's "assistants are off" stop is for the assistants' own calls, not the Terminal's */
            try { if (Instant(tool) || tool == "flush_dns" || tool == "pin_destination" || tool == "unpin_destination") return Do(tool, args, m); lock (runLock) return Do(tool, args, m); }
            finally { fromAsk = was; }
        }
        // Ask's orders, after Ask's own strip asked when it had to (AskWindow.ShellRun): the same runner, the same allowance
        internal static string ShellForAsk(Dictionary<string, object> args, bool yes)
        {
            string cmd = ShellText(args); if (cmd == "") throw new InvalidOperationException("No command.");
            string why; int need = ShellNeeds("ask", cmd, out why); if (need == -2) throw new InvalidOperationException(why); if (need < 0) throw new InvalidOperationException("AdeeboMeter's shell isn't ready yet - try again in a moment.");
            bool act = (need & FullView.NeedAct) != 0, traffic = (need & FullView.NeedTraffic) != 0;
            if (act && !yes) throw new InvalidOperationException("Not run: it needs your yes first.");
            if (traffic && !yes && TrafficUsed() >= TrafficPerHour) throw new InvalidOperationException("Not run: " + TrafficWarning());
            if (traffic) TrafficNote();
            fromAskRun = true; try { return ShellExec("ask", cmd, ShellTimeout(args), act && yes, traffic, null); } finally { fromAskRun = false; }
        }
        internal static List<object> HostCatalog() { var v = View(); return v == null ? new List<object>() : v.HostCatalog(); }
        internal static List<object> Catalog(string word)
        {
            var v = View(); if (v == null) return new List<object>();
            var all = v.AgentCatalog();
            if (string.IsNullOrEmpty(word)) return all;
            return all.Where(o => { var d = o as Dictionary<string, object>; return d != null && d.Values.Any(x => x is string && ((string)x).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0); }).ToList();
        }

        static Dictionary<string, object> Status(Monitor m)
        {
            var s = m.Latest; string[] words = { "fine", "worth a look", "problem", "not measured" };
            string kind, adapter, gw, dns, ssid; bool vpn; int sig; lock (m.L) { kind = m.AdapterKind; adapter = m.Adapter; gw = m.Gateway; dns = m.DnsServer; vpn = m.VpnUp; ssid = m.Ssid; sig = m.WifiSignal; }
            var path = new Dictionary<string, object>();
            for (int i = 0; i < 5 && i < s.Path.Length; i++) path[new[] { "pc", "home_network", "provider", "names", "internet" }[i]] = new Dictionary<string, object> { { "level", (double)s.Path[i] }, { "says", (s.PathMain[i] ?? "") + (string.IsNullOrEmpty(s.PathSub[i]) ? "" : " - " + s.PathSub[i]) } };
            Func<double, object> n = v => double.IsNaN(v) || double.IsInfinity(v) ? null : (object)Math.Round(v, 1);
            // 19 Dec (H1-40): how old the readings are - after sleep or a stalled sampler they aren't "now", and an assistant must know
            var newest = m.NetAt > m.GwAt ? m.NetAt : m.GwAt; double ago = newest == DateTime.MinValue ? double.NaN : Math.Max(0, (Clock.Mono - newest).TotalSeconds);
            return new Dictionary<string, object> {
                { "measured_seconds_ago", n(ago) }, { "readings_stale", double.IsNaN(ago) || ago > 30 },
                { "app", "AdeeboMeter " + Program.Version }, { "time", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture) },
                { "verdict", s.Headline ?? "" }, { "level", (double)s.Level }, { "level_means", s.Level >= 0 && s.Level < 4 ? words[s.Level] : "" }, { "still_warming_up", s.Waiting }, { "offline", s.Offline },
                { "path", path },
                { "network", new Dictionary<string, object> { { "kind", kind }, { "adapter", adapter }, { "wifi_name", ssid }, { "wifi_signal_pct", sig >= 0 ? (object)(double)sig : null }, { "gateway", gw }, { "dns_server", dns }, { "vpn", vpn } } },
                { "measured", new Dictionary<string, object> { { "router_ms", n(s.GwMs) }, { "internet_ms", n(s.Ping) }, { "jitter_ms", n(s.Jitter) }, { "loss_pct", n(s.LossPct) }, { "dns_ms", n(s.DnsMs) }, { "download_mbps", n(s.Down) }, { "upload_mbps", n(s.Up) } } },
                { "pc", new Dictionary<string, object> { { "cpu_pct", n(s.Cpu) }, { "memory_pct", n(s.Mem) }, { "disk_busy_pct", n(s.Disk) } } },
                { "hint", s.Hint ?? "" } };
        }
    }
}
