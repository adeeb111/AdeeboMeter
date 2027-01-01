// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // 22 Dec (an agent used every question with no screen): what an assistant gives, read by the question's own schema before it is
    // asked. A misspelled input (day=30), a word where a number goes (days=abc) or a choice that doesn't exist (severity=critical)
    // was passed over and the default answered, as if it had been understood. Now it is said, with the inputs there are and an
    // example. A number sent as text ("30") is a number; one outside its range is brought in, and the answer says so (adjusted).
    static class AgentInput
    {
        // the choices of an input, by question.input or input alone
        internal static readonly Dictionary<string, string> Choices = new Dictionary<string, string>
        {
            { "compare.metric", "router,internet,loss,cpu,memory,down,up" }, { "compare.a", "today,yesterday,week,month,year" }, { "compare.b", "today,yesterday,week,month,year" },
            { "events_since.severity", "all,major,minor" }, { "incidents.state", "open,closed,all" }, { "sessions.kind", "game,call,ai" }, { "readiness.mode", "compact,standard,evidence" },
            { "can_i_start.work", "coding_agent,local_model,build,tests,download,heavy" }, { "hardware_now.part", "cpu,mem,disk,board,screens,errors" }, { "agent_timeline.span", "5m,30m,1h,today,7d" }, { "all_checks.action", "read,start,stop" }
        };
        // lowest and highest of a number, by question.input or input alone
        internal static readonly Dictionary<string, double[]> Ranges = new Dictionary<string, double[]>
        {
            { "days", new[] { 1.0, 365 } }, { "privacy_log.days", new[] { 1.0, 90 } }, { "app_compare.days", new[] { 7.0, 365 } }, { "months", new[] { 1.0, 12 } }, { "top", new[] { 1.0, 10 } }, { "runs", new[] { 1.0, 100 } },
            { "recent_events.hours", new[] { 1.0, 72 } }, { "differences.hours", new[] { 1.0, 720 } }, { "security_events.hours", new[] { 1.0, 2160 } }, { "coverage.hours", new[] { 0.25, 8760 } }, { "what_happened.hours", new[] { 0.5, 168 } },
            { "window_minutes", new[] { 1.0, 1440 } }, { "limit", new[] { 1.0, 500 } }, { "events_since.limit", new[] { 1.0, 100 } }, { "skip", new[] { 0.0, 1000000 } }, { "page", new[] { 0.0, 100000 } }, { "after", new[] { 0.0, 1e15 } }, { "size_gb", new[] { 0.0, 100000 } }, { "workers", new[] { 1.0, 1024 } }
        };
        // the list limit and skip cut, by question
        internal static readonly Dictionary<string, string> Paged = new Dictionary<string, string>
        {
            { "recent_events", "events" }, { "history_day", "events" }, { "differences", "changes" }, { "security_events", "changes" }, { "sessions", "sessions" }, { "incidents", "incidents" }, { "agent_history", "sessions" }, { "app_history", "hours" }, { "list_checks", "checks" }
        };
        static readonly Dictionary<string, string> sample = new Dictionary<string, string>
        {
            { "id", "12" }, { "app", "chrome" }, { "target", "example.com" }, { "text", "\"restarted the router\"" }, { "flow", "morning-health" }, { "family", "net" }, { "work", "build" }, { "when", "yesterday" }, { "days", "7" }, { "hours", "24" }, { "metric", "internet" }, { "kind", "inet" }, { "limit", "20" }, { "run_check.id", "dig" }, { "run_check.inputs", "\"example.com|A\"" }, { "verify.id", "s1" }, { "tool", "incidents" }, { "sessions.kind", "game" }
        };
        static V Of<V>(Dictionary<string, V> d, string tool, string name) where V : class { V v; return d.TryGetValue(tool + "." + name, out v) || d.TryGetValue(name, out v) ? v : null; }
        static Dictionary<string, object> Props(string tool, out List<object> req)
        {
            req = new List<object>(); var t = Mcp.Tools.FirstOrDefault(x => x[0] == tool); if (t == null) return null;
            var s = Mcp.Schema(t); object r; if (s.TryGetValue("required", out r)) req = (List<object>)r; return (Dictionary<string, object>)s["properties"];
        }
        // choices and ranges, written into a question's schema
        internal static void Rules(string tool, Dictionary<string, object> props)
        {
            foreach (var kv in props)
            {
                var d = (Dictionary<string, object>)kv.Value; string c; if (Choices.TryGetValue(tool + "." + kv.Key, out c)) d["enum"] = c.Split(',').Cast<object>().ToList();
                var r = (string)d["type"] == "number" ? Of(Ranges, tool, kv.Key) : null; if (r != null) { d["minimum"] = r[0]; d["maximum"] = r[1]; }
            }
        }
        internal static string Example(string tool)
        {
            List<object> req; var p = Props(tool, out req); if (p == null) return tool; var names = req.Cast<string>().ToList(); if (names.Count == 0) names = p.Keys.Where(k => Of(sample, tool, k) != null).Take(1).ToList(); if (tool == "run_check") names = new List<string> { "id", "inputs" };
            return (tool + " " + string.Join(" ", names.Select(k => { string c = Of(Choices, tool, k); return k + "=" + (Of(sample, tool, k) ?? (c != null ? c.Split(',')[0] : "1")); }))).Trim();
        }
        // reads the inputs by the schema, in place. "" when they can be asked; else what was wrong. moved: numbers brought into range
        internal static string Read(string tool, Dictionary<string, object> a, List<string> moved)
        {
            List<object> req; var p = Props(tool, out req); if (p == null || a == null) return ""; string eg = " For example: " + Example(tool);
            foreach (var k in a.Keys.ToList())
            {
                var v = a[k]; if (v == null || v is string && ((string)v).Trim() == "" && k != "inputs") { a.Remove(k); continue; }   /* null or empty: not given */
                if (!p.ContainsKey(k)) { string near = Near(k, p.Keys); return tool + " has no input \"" + Clip(k) + "\"" + (near != "" ? " - did you mean " + near + "?" : ".") + (p.Count == 0 ? " It takes none." : " Its inputs: " + string.Join(", ", p.Keys.Select(x => x + (req.Contains(x) ? " (needed)" : ""))) + ".") + eg; }
                string type = (string)((Dictionary<string, object>)p[k])["type"], s = v as string;
                if (type == "number")
                {
                    double d; if (v is double) d = (double)v; else if (s == null || !double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return k + " must be a number, not " + Say(v) + "." + eg;
                    if (double.IsNaN(d) || double.IsInfinity(d)) return k + " must be a number." + eg;
                    var r = Of(Ranges, tool, k); double to = r == null ? d : Math.Max(r[0], Math.Min(r[1], d));
                    if (to != d) moved.Add(k + ": " + N(d) + " is outside " + N(r[0]) + " to " + N(r[1]) + ", so " + N(to) + " was used"); a[k] = to;
                }
                else if (type == "boolean")
                {
                    if (v is bool) continue; string w = s != null ? s.Trim().ToLowerInvariant() : v is double ? N((double)v) : "";
                    if (w == "true" || w == "yes" || w == "1") a[k] = true; else if (w == "false" || w == "no" || w == "0") a[k] = false; else return k + " must be true or false, not " + Say(v) + "." + eg;
                }
                else if (type == "array") { if (s != null) a[k] = s.Split('|').Cast<object>().ToList(); else if (!(v is List<object>)) a[k] = new List<object> { v }; }
                else
                {
                    if (v is double) a[k] = s = N((double)v); else if (s == null) return k + " must be text, not " + Say(v) + "." + eg;
                    string c; if (Choices.TryGetValue(tool + "." + k, out c)) { string w = s.Trim().ToLowerInvariant().Replace('-', '_'); if (!c.Split(',').Contains(w)) return k + " is one of: " + c.Replace(",", ", ") + " - not " + Say(v) + "." + eg; a[k] = w; }
                }
            }
            var gone = req.Cast<string>().FirstOrDefault(x => !a.ContainsKey(x)); if (gone != null) return tool + " needs " + gone + ": " + ((Dictionary<string, object>)p[gone])["description"] + "." + eg;
            return "";
        }
        static string N(double d) { return d.ToString("0.####", CultureInfo.InvariantCulture); }
        static string Clip(string s) { return s.Length > 40 ? s.Substring(0, 40) + "..." : s; }
        static string Say(object v) { return v is string ? "\"" + Clip((string)v) + "\"" : v is bool ? "true/false" : v is List<object> ? "a list" : v is Dictionary<string, object> ? "an object" : v is double ? N((double)v) : "that"; }
        static string Near(string k, IEnumerable<string> names)
        {
            string w = k.ToLowerInvariant().Replace('-', '_'); var l = names.ToList();
            string hit = l.FirstOrDefault(n => n == w || n + "s" == w || w + "s" == n || w.Length > 2 && (n.StartsWith(w, StringComparison.Ordinal) || w.StartsWith(n, StringComparison.Ordinal) && n.Length > 2)); if (hit != null) return hit;
            foreach (var g in new[] { "when,time,at,day,date,before", "app,program,name,process,agent", "target,host,url,site,address,server,destination", "id,incident,incident_id,check", "limit,count,max,top,n", "family,kind,type" }) { var x = g.Split(','); if (x.Contains(w)) { hit = l.FirstOrDefault(n => x.Contains(n)); if (hit != null) return hit; } }
            return "";
        }
        // after the answer: limit and skip, what was adjusted, and null where nothing was measured. A plain-text answer stays as it is.
        internal static string Finish(string tool, Dictionary<string, object> a, List<string> moved, string text)
        {
            if (string.IsNullOrEmpty(text) || text[0] != '{') return text; text = Unmeasured(text); string list; bool cut = Paged.TryGetValue(tool, out list) && a != null && (a.ContainsKey("limit") || a.ContainsKey("skip")) || tool == "list_checks" && a != null && a.Count > 0;
            // 22 Dec: every field the tool list names is in the answer: null when there was nothing to say
            string fields; var gone = Memory.Outputs.TryGetValue(tool, out fields) ? fields.Split(',').Where(f => text.IndexOf("\"" + f + "\":", StringComparison.Ordinal) < 0).ToList() : new List<string>();
            if (!cut && gone.Count == 0 && (moved == null || moved.Count == 0)) return text;
            var d = Json.ParseWhole(text) as Dictionary<string, object>; if (d == null) return text; object lo; foreach (var f in gone) d[f] = null;
            if (cut && d.TryGetValue(list, out lo) && lo is List<object>)
            {
                var l = (List<object>)lo; if (tool == "list_checks") l = Checks(l, a); int all = l.Count, skip = (int)Memory.Num(a, "skip", 0), limit = (int)Memory.Num(a, "limit", all == 0 ? 1 : all);
                bool oldFirst = tool == "history_day"; var some = oldFirst ? Enumerable.Reverse(l).Skip(skip).Take(limit).Reverse().ToList() : l.Skip(skip).Take(limit).ToList();   /* a day is listed from the morning on: limit gives its newest */
                d[list] = some; d["listed"] = (double)some.Count; d["listed_of"] = (double)all; d["next_skip"] = skip + some.Count < all ? (object)(double)(skip + some.Count) : null;
            }
            if (moved != null && moved.Count > 0) d["adjusted"] = moved.Cast<object>().ToList();
            object tr; if (d.TryGetValue("trust", out tr)) { d = d.Where(z => z.Key != "trust").ToDictionary(z => z.Key, z => z.Value); d["trust"] = tr; }   /* last, as in every answer: a removed key's place is used again, so a new dictionary */
            return Json.Write(d);
        }
        static List<object> Checks(List<object> l, Dictionary<string, object> a)
        {
            string id = Memory.Word(a, "id"), find = Memory.Word(a, "find"); bool brief = a.ContainsKey("brief") && a["brief"] is bool && (bool)a["brief"]; Func<Dictionary<string, object>, string, string> S = (d, k) => { object v; return d.TryGetValue(k, out v) ? v as string ?? "" : ""; };
            var r = l.OfType<Dictionary<string, object>>().Where(d => (id == "" || S(d, "id") == id) && (find == "" || find.Split(' ').All(w => (S(d, "id") + " " + S(d, "group") + " " + S(d, "title") + " " + S(d, "what")).ToLowerInvariant().Contains(w)))).ToList();
            if (find != "") r = r.OrderBy(d => S(d, "id") == find ? 0 : (S(d, "id") + " " + S(d, "title")).ToLowerInvariant().Contains(find) ? 1 : 2).ToList();
            return r.Select(d => brief ? (object)new Dictionary<string, object> { { "id", S(d, "id") }, { "title", S(d, "title") }, { "inputs", d.ContainsKey("inputs") && d["inputs"] is List<object> ? string.Join("|", ((List<object>)d["inputs"]).OfType<Dictionary<string, object>>().Select(x => S(x, "label"))) : "" } } : d).ToList();
        }
        static readonly Regex emptyNum = new Regex("(\"(?:[a-z0-9_]*_(?:ms|pct|mb|gb|bytes|c|w|wh|mbps|seconds|minutes|hours|avg|max)|before|during)\":)\"\"", RegexOptions.CultureInvariant);
        // a number that wasn't measured is null, whichever question it is in (some wrote "", which reads as text)
        internal static string Unmeasured(string json) { return emptyNum.Replace(json, "$1null"); }

        // 22 Dec: .NET reads "31 feb" as February 2031 when the day can't be - a day typed beside a month must be the day that came out
        internal static bool RealDay(string typed, DateTime got)
        {
            string s = (typed ?? "").Trim().ToLowerInvariant(); const string mon = "(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\\.?";
            var m = Regex.Match(s, "(?<![0-9:])([0-9]{1,2})(?:st|nd|rd|th)?[ \\-,/]*" + mon); if (!m.Success) m = Regex.Match(s, mon + "[ \\-,/]*([0-9]{1,2})(?![0-9:])");
            if (m.Success) return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) == got.Day;
            m = Regex.Match(s, "^([0-9]{1,2})[/.\\-]([0-9]{1,2})$"); if (!m.Success) return true;
            int a = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); return a == got.Day && b == got.Month || b == got.Day && a == got.Month;
        }

        // a check's rows hold at least one real answer: a wrong file name or an input it can't read gives only rows marked u (unknown),
        // and that isn't a problem found on this PC
        internal static bool Measured(List<string[]> rows) { return rows != null && rows.Any(r => r != null && r.Length > 2 && r[0] != "-1" && !(r.Length > 4 && r[4] == "u")); }

        // how a command line ends: 0 answered, 1 not allowed, 2 a wrong question, 3 it couldn't answer now (closed, busy, a limit, a check that didn't finish)
        internal static int Exit(bool ok, string text)
        {
            if (ok) return 0; string s = text ?? "";
            if (new[] { "Not allowed", "The user didn't allow", "Refused", "This flow was proposed by an assistant", "AI assistants were", "AdeeboMeter is running but assistants are off", "AdeeboMeter is running for another" }.Any(x => s.StartsWith(x, StringComparison.Ordinal))) return 1;
            if (new[] { "Resource limit", "AdeeboMeter is ", "AdeeboMeter isn't", "AdeeboMeter didn't", "AdeeboMeter couldn't", "The check didn't", "The check took", "What's wrong? didn't", "Where's the break didn't", "Checks aren't ready", "The checks list isn't", "The assistant hung up" }.Any(x => s.StartsWith(x, StringComparison.Ordinal))) return 3;
            return 2;
        }
        internal static readonly string[] ExitWord = { "answered", "not_allowed", "wrong_question", "no_answer_now" };
    }
}
