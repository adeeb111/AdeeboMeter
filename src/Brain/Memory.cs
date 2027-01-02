// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // What AdeeboMeter remembers, asked by an AI assistant (Mcp.cs) or typed in the Terminal ("am events_since after=0") - the same
    // answers both ways (20 Dec, Adeeb: "that needs to be wired in cli as well"). Read-only, from the files on this PC: nothing is
    // measured, nothing counts against the checks an assistant may run.
    static class Memory
    {
        public static readonly string[] Tools = { "capabilities", "what_happened", "diagnoses", "events_since", "incidents", "compare", "seen_before", "differences", "incident_file", "daily_summary", "networks", "isp_passport", "app_history", "note_incident", "parts", "sessions", "app_compare", "storage_growth", "sites", "devices_and_drivers", "readiness", "security_events", "privacy_log", "world_snapshot", "away_summary", "app_passport", "agents", "agent_history", "ai_cost", "can_i_start", "activity", "snapshot", "verify", "ai_lab", "agent_passport", "agent_timeline", "agent_orphans", "workload_plan", "correlate", "anomalies", "coverage", "mark_timeline", "flow_list", "flow_results", "flow_run", "flow_propose", "gpu_now", "hardware_now" };

        internal static double Num(Dictionary<string, object> a, string key, double def)
        {
            object v; if (a == null || !a.TryGetValue(key, out v) || v == null) return def;
            if (v is double) return (double)v; double d; return v is string && double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def;
        }
        static double P(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        // QA 21 Dec (BUG-31): the text as given, only trimmed - a flow's script keeps its capitals. A caller comparing a word asks Word.
        internal static string Str(Dictionary<string, object> a, string key) { object v; return a != null && a.TryGetValue(key, out v) && v is string ? ((string)v).Trim() : ""; }
        // breakB 23: a character no name can hold (NUL and the like) is said in plain words, not as Windows' own error further in
        internal static string BadText(Dictionary<string, object> a)
        {
            if (a != null) foreach (var kv in a) { var s = kv.Value as string; if (s != null && s.Any(ch => ch < ' ' && ch != '\t' && ch != '\r' && ch != '\n')) return "\"" + kv.Key + "\" has a character in it that can't be read (a control character) - send it as plain text."; }
            return "";
        }
        // a time typed by the person or an assistant, against the kept year: "" when it can be looked at
        internal static string InYear(DateTime t, DateTime now, double aheadHours = 0) { return t > now && (t - now).TotalHours > aheadHours ? "That time is in the future." : t < now.Date.AddYears(-1) ? "History is kept for a year; that time is older." : ""; }
        internal static string Word(Dictionary<string, object> a, string key) { return Str(a, key).ToLowerInvariant(); }   /* a word matched in any case: "Wifi" is wifi */
        static bool Flag(Dictionary<string, object> a, string key) { object v; return a != null && a.TryGetValue(key, out v) && (v is bool ? (bool)v : v is string && ((string)v == "true" || (string)v == "1" || (string)v == "yes")); }
        static string T(DateTime t) { return t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }
        static Dictionary<string, object> Ev(Ledger.E e)
        {
            return new Dictionary<string, object> { { "id", (double)e.Id }, { "time", T(e.T) }, { "level", (double)e.Lv }, { "major", e.Sev == "M" }, { "why_major", e.Why }, { "shown", e.Sev != "" }, { "kind", e.Kind }, { "incident", (double)e.Inc }, { "what", e.Text } };
        }
        static Dictionary<string, object> In(Ledger.Inc i, bool withEvents)
        {
            var d = new Dictionary<string, object> { { "id", (double)i.Id }, { "start", T(i.Start) }, { "last_event", T(i.Last) }, { "open", i.Open }, { "major", i.Major }, { "events", (double)i.Count }, { "kinds", i.Kinds }, { "title", i.Title }, { "fix_tried", i.Fix }, { "after_the_fix", i.Outcome }, { "recorded_seconds", i.Rec != "" || Recorder.FileOf(i.Id) != "" } };
            var notes = IncNotes.Of(i.Id); if (notes.Count > 0) d["notes"] = notes.Select(n => (object)(n[1] + " " + n[2] + ": " + n[3])).ToList();
            if (withEvents) d["timeline"] = Ledger.Events(i.Start.AddMinutes(-1)).Where(e => e.Inc == i.Id).OrderBy(e => e.T).Select(e => (object)(e.T.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + e.Text)).ToList();
            return d;
        }
        // the catalog of these questions for the Terminal and a planner (am catalog; AppDoor's shell and Ask read it): one entry each,
        // made from Mcp.Tools - its words, its inputs (Mcp.Schema) and its level - so a new question is never left out of the list
        // (21 Dec: the hand-made list had 7 of them). needs: look; traffic for one that measures; changes: what it keeps (Changes).
        // what a question changes (the rest only read): an agent's planner treats these as writes
        internal static readonly Dictionary<string, string> Changes = new Dictionary<string, string>
        {
            { "note_incident", "adds a note to an incident in AdeeboMeter's history (marked as from an assistant)" },
            { "mark_timeline", "adds a note to AdeeboMeter's timeline (marked as from an assistant)" },
            { "snapshot", "keeps the measures in AdeeboMeter for 24 hours (the last 20)" },
            { "flow_run", "runs one of the person's flows (its checks measure; the run's results are kept in /data/flow-output)" },
            { "flow_propose", "saves a new flow in /data/flows, off until the person turns it on" }
        };
        // the fields each answer gives (its JSON's top level; note and coverage come with most) - the self-test holds every question to one
        internal static readonly Dictionary<string, string> Outputs = new Dictionary<string, string>
        {
            { "capabilities", "app,version,schema_version,state,access,next_step,newest_reading_seconds_ago,history_kept,history_since,monthly_record_since,tasks,tools,key,windows_does_as_well,limits" },
            { "what_happened", "from,to,headline,not_known,incidents_total,incidents,more_incident_ids,changes_from,changes_total,changes,programs,agents,coverage,note" },
            { "events_since", "after,events,ask_next_with_after,more_waiting" }, { "diagnoses", "window_minutes,diagnoses,last,note" },
            { "gpu_now", "verdict,level,card,busy_pct,engines_pct,memory_used_mb,memory_total_mb,temperature_c,held_back_by,programs,note" }, { "hardware_now", "verdict,level,holding_back,errors_in_30_days,processor,memory,disks,board_and_power,screens,hardware_errors_30_days,note" },
            { "flow_list", "flows,ready_made,kept_days,note" }, { "flow_results", "runs,note" }, { "flow_run", "started,flow,note" }, { "flow_propose", "saved,flow,on,when,note" },
            { "incidents", "days,not_known,incidents" },
            { "compare", "metric,unit,today,week,usual_this_hour_of_the_week" },
            { "seen_before", "kind,counted_since,fixes_tried,times_in_the_year,last_7_days,outages_last_7_days,last_time,incidents" },
            { "differences", "from,to,changes" },
            { "incident_file", "path,bytes,format" },
            { "daily_summary", "days,lines" },
            { "networks", "networks" },
            { "isp_passport", "months" },
            { "app_history", "days,programs,hours" },
            { "note_incident", "text" },
            { "parts", "parts,readings" },
            { "sessions", "days,programs,sessions" },
            { "app_compare", "all" },
            { "storage_growth", "drive,months,walks,grew_most,grew_steadily,cache_came_back" },
            { "sites", "sites" },
            { "devices_and_drivers", "usb,screens,drivers" },
            { "security_events", "hours,changes,count,watching,watched,note" },
            { "privacy_log", "days,uses,watching,note" },
            { "privacy", "camera_now,microphone_now,last_24_hours,learning,unusual_7_days,apps_online,dns_filter,site,note" },
            { "app_passport", "app,publisher,version,program,signed_by,worth_a_look,pc_30_days,disk,network,privacy_7_days,online,history,note" },
            { "away_summary", "from,to,minutes_away,minutes_watched,downloaded_mb,uploaded_mb,updates,apps_online_first_time,new_startup_items,dropouts,security_lines,at_home,note" },
            { "world_snapshot", "taken,period,aimed_at,comes_from,your_country,flaws_this_week,note" },
            { "readiness", "verdict,user_busy,cpu_pct,memory_pct,gpu_memory_free_mb,agents_running,open_incident,advice,cursor,changed_since_cursor" },
            { "agents", "read_at,agents,agents_cpu_pct,agents_memory_mb,agents_gpu_memory_mb,power_watts_estimated,gpu_temperature_c,watching" },
            { "agent_history", "days,agents,sessions,events" },
            { "ai_cost", "days,per_day,plans,plans_cost_for_these_days,plan_list,plans_by_agent,plans_shared_not_split,plans_counting,power_cost,currency,counting_tokens" },
            { "can_i_start", "work,verdict,why,recheck_seconds,measured,confidence" },
            { "activity", "states,idle_minutes,advice" },
            { "snapshot", "id,taken,measures" },
            { "verify", "verdict,judged_on,before_at,after_at,measures" },
            { "ai_lab", "looking_at_ollama,models,speed_tests,ai_folders,same_file_twice" },
            { "agent_passport", "read_at,watching,agents,worth_a_look,cant_be_known,note" }, { "agent_timeline", "span,from,to,minutes_read,points,events,events_total,note" }, { "agent_orphans", "read_at,watching,count,programs,note" }, { "workload_plan", "read_at,answers,note" },
            { "correlate", "incident,title,start,measures,moved_most,probable,programs_busiest_then,sessions_then,agents_then,events_around" },
            { "anomalies", "anomalies,normal_from" },
            { "coverage", "asked_minutes,recorded_minutes,coverage_pct,gap_minutes,longest_gap_minutes,gaps,by_kind,conclusion" },
            { "mark_timeline", "text" }
        };
        internal static List<object> Catalog()
        {
            var list = new List<object>();
            foreach (var n in Tools)
            {
                var t = Mcp.Tools.FirstOrDefault(x => x[0] == n); if (t == null) continue;
                var sch = Mcp.Schema(t); var props = (Dictionary<string, object>)sch["properties"]; object rq; var req = sch.TryGetValue("required", out rq) ? (List<object>)rq : new List<object>();
                var ins = props.Select(p => { var pd = (Dictionary<string, object>)p.Value; return (object)new Dictionary<string, object> { { "name", p.Key }, { "type", pd["type"] }, { "what", pd["description"] }, { "required", req.Contains(p.Key) } }; }).ToList();
                list.Add(new Dictionary<string, object> { { "name", "am " + n }, { "group", AgentDoor.Tools.Contains(n) || n == "readiness" ? "AI agents" : "History" }, { "what", t[1] }, { "inputs", ins },
                    { "needs", t[3] == "3" ? "act" : Mcp.Measures(n) ? "traffic" : "look" }, { "changes", Changes.ContainsKey(n) ? Changes[n] : "none" }, { "output", n == "note_incident" || n == "mark_timeline" ? "one sentence" : "JSON" },
                    { "fields", Outputs.ContainsKey(n) ? Outputs[n].Split(',').Cast<object>().ToList() : new List<object>() },
                    { "usage", "am " + n + string.Concat(props.Keys.Select(k => " " + (req.Contains(k) ? "" : "[") + k + "=<" + k + ">" + (req.Contains(k) ? "" : "]"))) } });
            }
            return list;
        }
        public static Tuple<bool, string> Answer(string tool, Dictionary<string, object> a, string by = "an assistant", Monitor m = null)   /* by: who a note is from - the Terminal says "you" */
        {
            string odd = BadText(a); if (odd != "") return Tuple.Create(false, odd);
            var r = Answer1(tool, a, by, m); return r.Item1 && !Mcp.FromAsk ? Tuple.Create(true, Trust.Add(tool, a, r.Item2, m)) : r;   /* 21 Dec: where it came from and how sure (Trust.cs) */
        }
        static Tuple<bool, string> Answer1(string tool, Dictionary<string, object> a, string by, Monitor m)
        {
            if (AgentCard.Tools.Contains(tool)) return AgentCard.Answer(tool, a, m, by == "you");
            if (tool == "diagnoses") return Dx.Kept(a);   /* 21 Dec: what was diagnosed lately */
            if (tool == "sessions") { var se = Memory2.Answer(tool, a, m); return se.Item1 ? Tuple.Create(true, Proof.WithCoverage(tool, a, se.Item2)) : se; }
            if (Memory2.Tools.Contains(tool)) return Memory2.Answer(tool, a, m);
            if (Flows.Tools.Contains(tool)) return Flows.Answer(tool, a, by);
            if (tool == "gpu_now" || tool == "hardware_now") return HwLive.Answer(tool, a);   /* 21 Dec: the GPU and Hardware pages */   /* 21 Dec: flows - the person's and the ready-made */
            if (AgentDoor.Tools.Contains(tool)) { var ad = AgentDoor.Answer(tool, a, m); return ad.Item1 && tool == "agent_history" ? Tuple.Create(true, Proof.WithCoverage(tool, a, ad.Item2)) : ad; }
            if (Proof.Tools.Contains(tool)) return Proof.Answer(tool, a, m, by);
            var plain = Answer0(tool, a, by); return plain.Item1 ? Tuple.Create(true, Proof.WithCoverage(tool, a, plain.Item2)) : plain;
        }
        internal static readonly string[] Kinds = { "inet", "gw", "wifi", "dns", "net", "pc", "app", "security", "startup", "update", "verdict", "diagnosis", "base", "call", "flow", "lan", "power", "route", "storage", "stream", "vpn", "wake" };
        static Tuple<bool, string> Answer0(string tool, Dictionary<string, object> a, string by)
        {
            switch (tool)
            {
                case "events_since":
                    {
                        long after = (long)Math.Max(0, Num(a, "after", 0)); string sev = Word(a, "severity"); int limit = (int)Math.Max(1, Math.Min(100, Num(a, "limit", 100)));
                        long newest; var l = Ledger.Since(after, sev == "major" || sev == "minor" ? sev : "all", limit + 1, out newest);   /* QA 21 Dec (BUG-39): one more than asked - "more" only when there is one */
                        bool more = l.Count > limit; if (more) l.RemoveRange(limit, l.Count - limit);
                        long next = l.Count > 0 ? l[l.Count - 1].Id : Math.Max(after, newest);
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "after", (double)after }, { "events", l.Select(e => (object)Ev(e)).ToList() }, { "ask_next_with_after", (double)next }, { "more_waiting", more },
                            { "note", "level: 0 fine, 1 worth a look, 2 problem, 3 information. major: on AdeeboMeter's fixed list (internet down over 2 minutes, the same problem 3 times in 7 days, disk full within 7 days, security turned off, new at startup, slower than usual 7 days). Nothing here ever popped up on the user's screen." } }));
                    }
                case "incidents":
                    {
                        double idn = Num(a, "id", 0);
                        if (idn > 0)
                        {
                            var one = Ledger.Incidents(DateTime.Now.AddYears(-1)).FirstOrDefault(i => i.Id == (long)idn);
                            if (one == null) return Tuple.Create(false, "No incident with id " + (long)idn + " in the kept year.");
                            var d = In(one, true);
                            if (Flag(a, "seconds"))
                            {
                                int total; int page = (int)Math.Max(0, Num(a, "page", 0)); var rows = Recorder.Read(one.Id, page, 120, out total);
                                if (rows == null) d["seconds"] = "No recorded seconds for this incident (still being recorded, older than the recorder keeps, or history is off).";
                                else { d["seconds_csv"] = string.Join("\n", rows); d["rows_total"] = (double)total; d["page"] = (double)page; d["pages"] = (double)Math.Max(1, (total + 119) / 120); }
                            }
                            return Tuple.Create(true, Json.Write(d));
                        }
                        int days = (int)Math.Max(1, Math.Min(365, Num(a, "days", 7))); string st = Word(a, "state");
                        var l = Ledger.Incidents(DateTime.Now.AddDays(-days)).Where(i => st == "open" ? i.Open : st == "closed" ? !i.Open : true).Take(100).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "not_known", Ledger.NotKnown(DateTime.Now.AddDays(-days), DateTime.Now) }, { "incidents", l.Select(i => (object)In(i, l.Count <= 10)).ToList() }, { "note", "An incident is problems within 10 minutes of each other. Ask with id (and seconds=true) for one in full. after_the_fix says what followed a fix AdeeboMeter or an assistant ran - never that it was the cause." } }));
                    }
                case "compare": return Compare(Word(a, "metric"), Word(a, "a"), Word(a, "b"));
                case "seen_before":
                    {
                        string kind = Word(a, "kind"); double idn = Num(a, "id", 0); var year = Ledger.Events(DateTime.Now.AddYears(-1)); var incs = Ledger.Incidents(DateTime.Now.AddYears(-1));
                        Ledger.Inc of = idn > 0 ? incs.FirstOrDefault(i => i.Id == (long)idn) : null;
                        if (idn > 0 && of == null) return Tuple.Create(false, "No incident with id " + (long)idn + " in the kept year.");
                        if (of != null) kind = of.Kinds.Split(',').FirstOrDefault() ?? "";
                        if (kind == "") return Tuple.Create(false, "Give kind (e.g. inet, wifi, gw, dns, pc) or an incident id.");
                        // 22 Dec: a kind that doesn't exist (internet, slow) read as "0 times in the year" - never happened
                        if (of == null && !Kinds.Contains(kind) && Parts.PartOf(kind) == "") { var had = year.Select(e => e.Kind).Where(k => k != "").Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList(); if (!had.Contains(kind)) return Tuple.Create(false, "No kind \"" + kind + "\" - kinds: " + string.Join(", ", Kinds.Union(had)) + ". inet is the internet, gw the router."); }
                        // a part swapped: only the new one's history counts (an old battery's trouble isn't the new one's)
                        string part = Parts.PartOf(kind); DateTime since = part != "" ? Parts.Since(part) : DateTime.MinValue;
                        var same = year.Where(e => e.Kind == kind && (e.Lv == 2 || e.Lv == 1 && !(kind == "inet" && e.Text.Contains("while the internet was quiet")))   /* that line closes an outage already counted */ && (of == null || e.Inc != of.Id) && e.T >= since).ToList();
                        var allInc = incs.Where(i => ("," + i.Kinds + ",").Contains("," + kind + ",") && (of == null || i.Id != of.Id) && i.Start >= since).ToList(); var inc = allInc.Take(10).ToList();
                        // what worked before: each fix tried on this kind of trouble, and how often the trouble stopped soon after it
                        var fixes = allInc.Where(i => i.Fix != "").GroupBy(i => i.Fix.Split('(')[0].Trim()).Select(g => (object)new Dictionary<string, object> { { "fix", g.Key }, { "tried", (double)g.Count() }, { "stopped_soon_after", (double)g.Count(i => i.Outcome.StartsWith("gone", StringComparison.Ordinal)) }, { "no_change", (double)g.Count(i => i.Outcome.StartsWith("no change", StringComparison.Ordinal)) } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "kind", kind }, { "counted_since", since == DateTime.MinValue ? Ledger.KnownFrom().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " (the " + part + " was replaced then)" }, { "fixes_tried", fixes }, { "times_in_the_year", (double)same.Count }, { "last_7_days", (double)same.Count(e => (DateTime.Now - e.T).TotalDays <= 7) }, { "last_time", same.Count > 0 ? T(same[same.Count - 1].T) : "" }, { "outages_last_7_days", kind == "inet" ? (object)(double)Outages.Last(null, 7).Count : null },
                            { "incidents", inc.Select(i => { DateTime t0; double len; Ledger.Trouble(i, year, out t0, out len); return (object)new Dictionary<string, object> { { "id", (double)i.Id }, { "start", T(t0) }, { "minutes", Math.Round(len, 1) }, { "major", i.Major }, { "fix_tried", i.Fix }, { "after_the_fix", i.Outcome } }; }).ToList() } }));
                    }
                case "differences":
                    {
                        DateTime to = DateTime.Now; string b = Str(a, "before"); DateTime bt;
                        if (b != "")
                        {
                            if (!DateTime.TryParseExact(b, new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out bt)) return Tuple.Create(false, "before: yyyy-mm-dd or \"yyyy-mm-dd HH:mm\".");   /* it was ignored, and the last hours answered instead */
                            string off = InYear(bt, to); if (off != "") return Tuple.Create(false, off); to = bt;
                        }
                        double h = Math.Max(1, Math.Min(720, Num(a, "hours", 24))); var from = to.AddHours(-h);
                        var l = Ledger.Changes(from, to).OrderByDescending(e => e.T).Take(200).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "from", T(from) }, { "to", T(to) }, { "changes", l.Select(e => (object)new Dictionary<string, object> { { "time", T(e.T) }, { "kind", e.Kind }, { "level", (double)e.Lv }, { "major", e.Sev == "M" }, { "what", e.Text } }).ToList() },
                            { "note", l.Count == 0 ? (Ledger.NotKnown(from, to) != "" ? "Not known: " + Ledger.NotKnown(from, to) + "." : "Nothing recorded as changed in that window.") : "Network changes are seen as they happen; the rest by the daily check (once a day), so its time is when it was noticed, not when it changed." } }));
                    }
                case "incident_file":
                    {
                        long id = (long)Num(a, "id", 0); if (id <= 0) return Tuple.Create(false, "Give the incident id.");
                        var f = Recorder.PathOf(id); var fi = new System.IO.FileInfo(f);
                        if (!fi.Exists) return Tuple.Create(false, "No recorded seconds for incident " + id + " (still being recorded, older than the recorder keeps, or history is off).");
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "path", f }, { "bytes", (double)fi.Length }, { "format", "gzip-compressed CSV, header: " + Recorder.Header + "; one row a second (one a minute in the middle of a long incident)" } }));
                    }
                case "parts":
                    {
                        var now = Parts.Now().Where(r => r.Length >= 4).Select(r => (object)new Dictionary<string, object> { { "part", r[0] }, { "name", r[2] }, { "since", r[3] } }).ToList();
                        var tr = Parts.Trend().Where(r => r.Length >= 4).Skip(Math.Max(0, Parts.Trend().Count - 200)).Select(r => (object)(r[0] + "  " + r[2] + " " + r[3])).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "parts", now }, { "readings", tr }, { "note", now.Count == 0 ? "Not read yet - the parts are read once a day with the daily checks." : "since = the day AdeeboMeter first saw this part (or the day it was swapped in). readings: battery wear % and disk health, one per day at most." } }));
                    }
                case "networks":
                    {
                        var l = NetProfile.Build(); Func<double, object> R = v => double.IsNaN(v) ? (object)"" : Math.Round(v, 1);
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "networks", l.Take(12).Select(n => (object)new Dictionary<string, object> { { "network", n.Label }, { "kind", n.Kind }, { "hours_in_30_days", Math.Round(n.Minutes / 60, 1) },
                            { "internet_ms_by_hour", n.Hour.Select(R).ToList() }, { "router_ms_by_hour", n.HourGw.Select(R).ToList() } }).ToList() },
                            { "note", "kind is a guess from when the network is used (home: nights; office: weekday 9-17; public: fewer than 3 days). by_hour: the middle value for each hour 0-23 over 30 days, empty where not measured." } }));
                    }
                case "isp_passport":
                    {
                        int months = (int)Math.Max(1, Math.Min(12, Num(a, "months", 3))); var l = Passport.Months(months);
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "months", l.Cast<object>().ToList() }, { "note", l.Count == 0 ? "No passport lines yet - they are written the night after each day AdeeboMeter ran." : "Measured on this PC, every minute it ran; internet_ms is the middle value, internet_slow_5pct_ms the slowest 5% of all the month's minutes (internet_slow_5pct_from says when older lines only had each day's figure - then it is the slowest day's). problem_minutes count only minutes with a measured fault past the router (problem_minutes_are says how); days_counted_the_old_way are left out of that sum, and empty means not counted, not zero. pc_busy_minutes were this PC's own: don't show them to the provider. A provider's own tests are not part of it." } }));
                    }
                case "app_history":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Num(a, "days", 1))); string app = Word(a, "app");
                        bool cut; var l = AppHistory.Read(DateTime.Today.AddDays(-(days - 1)), DateTime.MaxValue, app, out cut);   /* QA 21 Dec round 4 (BUG-57): the newest kept when capped */
                        // QA 21 Dec round 4 (BUG-58): the average CPU weighs each hour by the minutes measured; a CPU never read is not 0
                        var top = l.GroupBy(c => c[1]).Select(g => new { App = g.Key, Hours = g.Count(), Cpu = AppHistory.AvgCpu(g), Mem = g.Select(c => AppHistory.Num(c[3])).Where(x => !double.IsNaN(x)).DefaultIfEmpty(0).Max() })
                            .OrderByDescending(x => x.Hours * (double.IsNaN(x.Cpu) ? 0 : x.Cpu) + x.Mem / 100).Take(20)
                            .Select(x => (object)new Dictionary<string, object> { { "program", x.App }, { "hours_among_the_busiest", (double)x.Hours }, { "average_cpu_pct", double.IsNaN(x.Cpu) ? (object)"not measured" : Math.Round(x.Cpu, 1) }, { "highest_memory_mb", Math.Round(x.Mem) } }).ToList();
                        // QA 21 Dec round 4 (BUG-59): the newest 500 hours, in time order
                        bool more = app != "" && l.Count > 500;
                        var hours = app != "" ? l.Skip(Math.Max(0, l.Count - 500)).Select(c => (object)(c[0].Replace('T', ' ') + ":00  " + c[1] + "  cpu " + (c[2] == "" ? "not measured" : c[2] + "%") + "  memory " + c[3] + " MB")).ToList() : new List<object>();
                        var d = new Dictionary<string, object> { { "days", (double)days }, { "programs", top }, { "hours", hours }, { "note", l.Count == 0 ? "Nothing kept for that time yet (written each hour while AdeeboMeter runs, with history on)." : "Per hour, the programs among the 5 busiest by CPU or memory. Give app for its hours. average_cpu_pct weighs each hour by the minutes its CPU was measured." } };
                        if (more) d["hours_truncated"] = "the newest 500 of " + l.Count + " hours";
                        if (cut) d["truncated"] = "only the newest " + AppHistory.ReadCap + " program-hours were read; older ones in that time are left out";
                        return Tuple.Create(true, Json.Write(d));
                    }
                case "note_incident":
                    {
                        long id = (long)Num(a, "id", 0); if (id <= 0) return Tuple.Create(false, "Give the incident id.");
                        if (!Ledger.Incidents(DateTime.Now.AddYears(-1)).Any(i => i.Id == id)) return Tuple.Create(false, "No incident with id " + id + " in the kept year.");
                        object tv; string text = a != null && a.TryGetValue("text", out tv) && tv is string ? (string)tv : "";
                        string err = IncNotes.Add(id, by, text); return err == "" ? Tuple.Create(true, "Noted on incident " + id + ".") : Tuple.Create(false, err);
                    }
                case "daily_summary":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Num(a, "days", 1)));
                        var l = Daily.Lines(DateTime.Today.AddDays(-(days - 1)), 2000);
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "lines", l.Cast<object>().ToList() }, { "note", l.Count == 0 ? "No daily check in that time (the soft run hasn't run yet, or AdeeboMeter was closed)." : "A day missing here had no daily check (PC off or AdeeboMeter closed) - not 'all fine'." } }));
                    }
            }
            return Tuple.Create(false, "Unknown: " + tool);
        }
        // ---------------------------------------------------------------- compare: the middle of one measurement over two periods
        static readonly string[] Metrics = { "router", "internet", "loss", "cpu", "memory", "down", "up" };
        static readonly int[] MinuteCol = { 5, 6, 11, 2, 3, 4, 8 };
        // the same measure in the hourly line (kept a year): the hour's middle, or its average Mb/s from the MB it moved
        internal static double HourOf(int mi, Hourly.H h) { return mi == 0 ? h.Gw : mi == 1 ? h.Net : mi == 2 ? h.Loss : mi == 3 ? h.Cpu : mi == 4 ? h.Mem : mi == 5 ? Hourly.Rate(h.Down, h.Min) : Hourly.Rate(h.Up, h.Min); }
        static Tuple<bool, string> Compare(string metric, string pa, string pb)
        {
            int mi = Array.IndexOf(Metrics, metric); if (mi < 0) return Tuple.Create(false, "metric: one of " + string.Join(", ", Metrics) + ".");
            if (pa == "") pa = "today"; if (pb == "") pb = "week";
            var now = DateTime.Now; var va = Period(mi, pa, now); var vb = Period(mi, pb, now);
            if (va == null || vb == null) return Tuple.Create(false, "a and b: today, yesterday, week, month or year.");
            // QA 21 Dec (BUG-18): the usual for every measure, not only the internet time
            var norm = Hourly.Normal(DateTime.Today.AddDays(-28), DateTime.Today, h => HourOf(mi, h)); double usual;
            if (!norm.TryGetValue(Hourly.Slot(now), out usual)) usual = double.NaN;
            Func<Pv, object> v = t => double.IsNaN(t.Val) ? (Mcp.FromAsk ? (object)"not enough data" : null) : Math.Round(t.Val, 1);   /* 22 Dec: null to an agent - a number is a number or nothing */
            string unit = mi <= 1 ? "ms" : mi == 2 ? "% lost" : mi <= 4 ? "%" : "Mb/s";
            string kb = pb == pa ? pb + "_again" : pb;
            var d = new Dictionary<string, object> { { "metric", metric }, { "unit", unit } };
            foreach (var x in new[] { Tuple.Create(pa, va), Tuple.Create(kb, vb) })
            {
                d[x.Item1] = v(x.Item2); d[x.Item1 + "_window"] = x.Item2.Window;
                // QA 21 Dec (BUG-16): minutes are minutes; a year counts hours (one line an hour) - and its minutes only where the line kept them
                if (x.Item2.Hours) { d[x.Item1 + "_hours"] = (double)x.Item2.Count; if (!double.IsNaN(x.Item2.Minutes)) d[x.Item1 + "_minutes"] = x.Item2.Minutes; }
                else d[x.Item1 + "_minutes"] = (double)x.Item2.Count;
            }
            d["usual_this_hour_of_the_week"] = double.IsNaN(usual) ? (Mcp.FromAsk ? (object)"not enough data (needs a week)" : null) : Math.Round(usual, 1);
            d["note"] = "The middle value (median) of the minutes AdeeboMeter measured; minutes it wasn't running aren't counted. year: the middle of the hourly lines of the 365 whole days before today (down and up: each hour's average Mb/s from the data it moved). usual: the middle of this hour of the week over the 28 days before today (needs a week). null: too few minutes were measured.";
            return Tuple.Create(true, Json.Write(d));
        }
        internal sealed class Pv { public double Val = double.NaN, Minutes = double.NaN; public int Count; public bool Hours; public string Window = ""; }
        // QA 21 Dec (BUG-17): each window says what it is - today since midnight, yesterday whole, week and month the last
        // 7 x 24 and 30 x 24 hours up to now (no extra part day), year the 365 whole days before today (the hourly lines)
        internal static bool Window(string p, DateTime now, out DateTime from, out DateTime to, out string said)
        {
            to = now; from = now; said = "";
            switch (p)
            {
                case "today": from = now.Date; said = "today since midnight"; break;
                case "yesterday": from = now.Date.AddDays(-1); to = now.Date; said = "yesterday, the whole day"; break;
                case "week": from = now.AddDays(-7); said = "the last 7 x 24 hours"; break;
                case "month": from = now.AddDays(-30); said = "the last 30 x 24 hours"; break;
                case "year": from = now.Date.AddDays(-365); to = now.Date; said = "the 365 whole days before today"; break;
                default: return false;
            }
            said = from.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " to " + to.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " (" + said + ")";
            return true;
        }
        internal static Pv Period(int mi, string p, DateTime now)
        {
            DateTime from, to; string said; if (!Window(p, now, out from, out to, out said)) return null;
            var r = new Pv { Window = said, Hours = p == "year" }; var vals = new List<double>();
            if (r.Hours)
            {
                double mins = 0; bool allMin = true;
                foreach (var h in Hourly.Read(from, to)) { double x = HourOf(mi, h); if (double.IsNaN(x)) continue; vals.Add(x); if (double.IsNaN(h.Min)) allMin = false; else mins += h.Min; }
                if (allMin) r.Minutes = mins;
            }
            else for (var d = from.Date; d <= to.Date && d <= now.Date; d = d.AddDays(1))
                foreach (var row in History.Load(d).M) { if (d.AddSeconds(row[0]) < from || d.AddSeconds(row[0]) >= to) continue; double x = row[MinuteCol[mi]]; if (!double.IsNaN(x) && x >= 0) vals.Add(x); }
            r.Count = vals.Count; r.Val = Ring.Middle(vals.ToArray());   /* QA 21 Dec (BUG-14): an even count - the mean of the two middles */
            return r;
        }
    }
}
