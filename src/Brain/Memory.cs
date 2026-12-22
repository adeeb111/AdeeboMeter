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
        public static readonly string[] Tools = { "diagnoses", "events_since", "incidents", "compare", "seen_before", "differences", "incident_file", "daily_summary", "networks", "isp_passport", "app_history", "note_incident", "parts", "sessions", "app_compare", "storage_growth", "sites", "devices_and_drivers", "readiness", "security_events", "privacy_log", "world_snapshot", "away_summary", "app_passport", "agents", "agent_history", "ai_cost", "can_i_start", "activity", "snapshot", "verify", "ai_lab", "correlate", "anomalies", "coverage", "mark_timeline", "flow_list", "flow_results", "flow_run", "flow_propose", "gpu_now", "hardware_now" };

        internal static double Num(Dictionary<string, object> a, string key, double def)
        {
            object v; if (a == null || !a.TryGetValue(key, out v) || v == null) return def;
            if (v is double) return (double)v; double d; return v is string && double.TryParse((string)v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def;
        }
        static double P(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        internal static string Str(Dictionary<string, object> a, string key) { object v; return a != null && a.TryGetValue(key, out v) && v is string ? ((string)v).Trim().ToLowerInvariant() : ""; }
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
            { "events_since", "after,events,ask_next_with_after,more_waiting" }, { "diagnoses", "window_minutes,diagnoses,last,note" },
            { "gpu_now", "verdict,level,card,busy_pct,engines_pct,memory_used_mb,memory_total_mb,temperature_c,held_back_by,programs,note" }, { "hardware_now", "verdict,level,holding_back,processor,memory,disks,board_and_power,screens,hardware_errors_30_days,note" },
            { "flow_list", "flows,ready_made,kept_days,note" }, { "flow_results", "runs,note" }, { "flow_run", "started,flow,note" }, { "flow_propose", "saved,flow,on,when,note" },
            { "incidents", "days,incidents" },
            { "compare", "metric,unit,today,week,usual_this_hour_of_the_week" },
            { "seen_before", "kind,counted_since,fixes_tried,times_in_the_year,last_7_days,last_time,incidents" },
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
            { "privacy_log", "days,uses,note" },
            { "app_passport", "app,publisher,version,program,signed_by,worth_a_look,pc_30_days,disk,network,privacy_7_days,history,note" },
            { "away_summary", "from,to,minutes_away,minutes_watched,downloaded_mb,uploaded_mb,updates,apps_online_first_time,new_startup_items,dropouts,security_lines,note" },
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
                    { "needs", t[3] == "3" ? "act" : Mcp.Measures(n) ? "traffic" : "look" }, { "changes", Changes.ContainsKey(n) ? Changes[n] : "none" }, { "output", "JSON" },
                    { "fields", Outputs.ContainsKey(n) ? Outputs[n].Split(',').Cast<object>().ToList() : new List<object>() },
                    { "usage", "am " + n + string.Concat(props.Keys.Select(k => " " + (req.Contains(k) ? "" : "[") + k + "=<" + k + ">" + (req.Contains(k) ? "" : "]"))) } });
            }
            return list;
        }
        public static Tuple<bool, string> Answer(string tool, Dictionary<string, object> a, string by = "an assistant", Monitor m = null)   /* by: who a note is from - the Terminal says "you" */
        {
            if (tool == "diagnoses") return Dx.Kept(a);   /* 21 Dec: what was diagnosed lately */
            if (tool == "sessions") { var se = Memory2.Answer(tool, a, m); return se.Item1 ? Tuple.Create(true, Proof.WithCoverage(tool, a, se.Item2)) : se; }
            if (Memory2.Tools.Contains(tool)) return Memory2.Answer(tool, a, m);
            if (Flows.Tools.Contains(tool)) return Flows.Answer(tool, a, by);
            if (tool == "gpu_now" || tool == "hardware_now") return HwLive.Answer(tool, a);   /* 21 Dec: the GPU and Hardware pages */   /* 21 Dec: flows - the person's and the ready-made */
            if (AgentDoor.Tools.Contains(tool)) { var ad = AgentDoor.Answer(tool, a, m); return ad.Item1 && tool == "agent_history" ? Tuple.Create(true, Proof.WithCoverage(tool, a, ad.Item2)) : ad; }
            if (Proof.Tools.Contains(tool)) return Proof.Answer(tool, a, m, by);
            var plain = Answer0(tool, a, by); return plain.Item1 ? Tuple.Create(true, Proof.WithCoverage(tool, a, plain.Item2)) : plain;
        }
        static Tuple<bool, string> Answer0(string tool, Dictionary<string, object> a, string by)
        {
            switch (tool)
            {
                case "events_since":
                    {
                        long after = (long)Math.Max(0, Num(a, "after", 0)); string sev = Str(a, "severity"); int limit = (int)Math.Max(1, Math.Min(100, Num(a, "limit", 100)));
                        long newest; var l = Ledger.Since(after, sev == "major" || sev == "minor" ? sev : "all", limit, out newest);
                        long next = l.Count > 0 ? l[l.Count - 1].Id : Math.Max(after, newest);
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "after", (double)after }, { "events", l.Select(e => (object)Ev(e)).ToList() }, { "ask_next_with_after", (double)next }, { "more_waiting", l.Count >= limit },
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
                        int days = (int)Math.Max(1, Math.Min(365, Num(a, "days", 7))); string st = Str(a, "state");
                        var l = Ledger.Incidents(DateTime.Now.AddDays(-days)).Where(i => st == "open" ? i.Open : st == "closed" ? !i.Open : true).Take(100).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "incidents", l.Select(i => (object)In(i, l.Count <= 10)).ToList() }, { "note", "An incident is problems within 10 minutes of each other. Ask with id (and seconds=true) for one in full. after_the_fix says what followed a fix AdeeboMeter or an assistant ran - never that it was the cause." } }));
                    }
                case "compare": return Compare(Str(a, "metric"), Str(a, "a"), Str(a, "b"));
                case "seen_before":
                    {
                        string kind = Str(a, "kind"); double idn = Num(a, "id", 0); var year = Ledger.Events(DateTime.Now.AddYears(-1)); var incs = Ledger.Incidents(DateTime.Now.AddYears(-1));
                        Ledger.Inc of = idn > 0 ? incs.FirstOrDefault(i => i.Id == (long)idn) : null;
                        if (idn > 0 && of == null) return Tuple.Create(false, "No incident with id " + (long)idn + " in the kept year.");
                        if (of != null) kind = of.Kinds.Split(',').FirstOrDefault() ?? "";
                        if (kind == "") return Tuple.Create(false, "Give kind (e.g. inet, wifi, gw, dns, pc) or an incident id.");
                        // a part swapped: only the new one's history counts (an old battery's trouble isn't the new one's)
                        string part = Parts.PartOf(kind); DateTime since = part != "" ? Parts.Since(part) : DateTime.MinValue;
                        var same = year.Where(e => e.Kind == kind && (e.Lv == 1 || e.Lv == 2) && (of == null || e.Inc != of.Id) && e.T >= since).ToList();
                        var allInc = incs.Where(i => ("," + i.Kinds + ",").Contains("," + kind + ",") && (of == null || i.Id != of.Id) && i.Start >= since).ToList(); var inc = allInc.Take(10).ToList();
                        // what worked before: each fix tried on this kind of trouble, and how often the trouble stopped soon after it
                        var fixes = allInc.Where(i => i.Fix != "").GroupBy(i => i.Fix.Split('(')[0].Trim()).Select(g => (object)new Dictionary<string, object> { { "fix", g.Key }, { "tried", (double)g.Count() }, { "stopped_soon_after", (double)g.Count(i => i.Outcome.StartsWith("gone", StringComparison.Ordinal)) }, { "no_change", (double)g.Count(i => i.Outcome.StartsWith("no change", StringComparison.Ordinal)) } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "kind", kind }, { "counted_since", since == DateTime.MinValue ? "the start of the kept year" : since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " (the " + part + " was replaced then)" }, { "fixes_tried", fixes }, { "times_in_the_year", (double)same.Count }, { "last_7_days", (double)same.Count(e => (DateTime.Now - e.T).TotalDays <= 7) }, { "last_time", same.Count > 0 ? T(same[same.Count - 1].T) : "" },
                            { "incidents", inc.Select(i => (object)new Dictionary<string, object> { { "id", (double)i.Id }, { "start", T(i.Start) }, { "minutes", Math.Round((i.Last - i.Start).TotalMinutes) }, { "major", i.Major }, { "fix_tried", i.Fix }, { "after_the_fix", i.Outcome } }).ToList() } }));
                    }
                case "differences":
                    {
                        DateTime to = DateTime.Now; string b = Str(a, "before"); DateTime bt;
                        if (b != "" && DateTime.TryParseExact(b, new[] { "yyyy-MM-dd HH:mm", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out bt)) to = bt;
                        double h = Math.Max(1, Math.Min(720, Num(a, "hours", 24))); var from = to.AddHours(-h);
                        var l = Ledger.Changes(from, to).OrderByDescending(e => e.T).Take(200).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "from", T(from) }, { "to", T(to) }, { "changes", l.Select(e => (object)new Dictionary<string, object> { { "time", T(e.T) }, { "kind", e.Kind }, { "level", (double)e.Lv }, { "major", e.Sev == "M" }, { "what", e.Text } }).ToList() },
                            { "note", l.Count == 0 ? "Nothing recorded as changed in that window." : "Network changes are seen as they happen; the rest by the daily check (once a day), so its time is when it was noticed, not when it changed." } }));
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
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "months", l.Cast<object>().ToList() }, { "note", l.Count == 0 ? "No passport lines yet - they are written the night after each day AdeeboMeter ran." : "Measured on this PC, every minute it ran; internet_ms is the middle value, internet_slow_5pct_ms the slowest day's slow 5%. A provider's own tests are not part of it." } }));
                    }
                case "app_history":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Num(a, "days", 1))); string app = Str(a, "app");
                        var l = AppHistory.Read(DateTime.Today.AddDays(-(days - 1)), app);
                        var top = l.GroupBy(c => c[1]).Select(g => new { App = g.Key, Hours = g.Count(), Cpu = g.Average(c => P(c[2])), Mem = g.Max(c => P(c[3])) }).OrderByDescending(x => x.Hours * x.Cpu + x.Mem / 100).Take(20)
                            .Select(x => (object)new Dictionary<string, object> { { "program", x.App }, { "hours_among_the_busiest", (double)x.Hours }, { "average_cpu_pct", Math.Round(x.Cpu, 1) }, { "highest_memory_mb", Math.Round(x.Mem) } }).ToList();
                        var hours = app != "" ? l.Take(500).Select(c => (object)(c[0].Replace('T', ' ') + ":00  " + c[1] + "  cpu " + c[2] + "%  memory " + c[3] + " MB")).ToList() : new List<object>();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "programs", top }, { "hours", hours }, { "note", l.Count == 0 ? "Nothing kept for that time yet (written each hour while AdeeboMeter runs, with history on)." : "Per hour, the programs among the 5 busiest by CPU or memory. Give app for its hours." } }));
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
        static Tuple<bool, string> Compare(string metric, string pa, string pb)
        {
            int mi = Array.IndexOf(Metrics, metric); if (mi < 0) return Tuple.Create(false, "metric: one of " + string.Join(", ", Metrics) + ".");
            if (pa == "") pa = "today"; if (pb == "") pb = "week";
            var va = Period(mi, pa); var vb = Period(mi, pb);
            if (va == null || vb == null) return Tuple.Create(false, "a and b: today, yesterday, week, month or year.");
            var norm = Hourly.Normal(DateTime.Today.AddDays(-28), DateTime.Today); double usual = double.NaN;
            bool hasUsual = mi == 1 && norm.TryGetValue(Hourly.Slot(DateTime.Now), out usual); if (!hasUsual) usual = double.NaN;
            Func<Tuple<double, int>, object> v = t => double.IsNaN(t.Item1) ? (object)"not enough data" : Math.Round(t.Item1, 1);
            string unit = mi <= 1 ? "ms" : mi == 2 ? "% lost" : mi <= 4 ? "%" : "Mb/s";
            string kb = pb == pa ? pb + "_again" : pb;
            return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "metric", metric }, { "unit", unit }, { pa, v(va) }, { pa + "_minutes", (double)va.Item2 }, { kb, v(vb) }, { kb + "_minutes", (double)vb.Item2 },
                { "usual_this_hour_of_the_week", double.IsNaN(usual) ? (object)"not enough data (needs a week)" : Math.Round(usual, 1) }, { "note", "The middle value (median) of the minutes AdeeboMeter measured; minutes it wasn't running aren't counted." } }));
        }
        static Tuple<double, int> Period(int mi, string p)
        {
            DateTime from, to = DateTime.Now;
            switch (p) { case "today": from = DateTime.Today; break; case "yesterday": from = DateTime.Today.AddDays(-1); to = DateTime.Today; break; case "week": from = DateTime.Today.AddDays(-7); break; case "month": from = DateTime.Today.AddDays(-30); break; case "year": from = DateTime.Today.AddDays(-365); break; default: return null; }
            var vals = new List<double>();
            if (p == "year")
            {
                foreach (var h in Hourly.Read(from, to)) { double x = mi == 0 ? h.Gw : mi == 1 ? h.Net : mi == 2 ? h.Loss : mi == 3 ? h.Cpu : mi == 4 ? h.Mem : double.NaN; if (!double.IsNaN(x)) vals.Add(x); }
            }
            else for (var d = from.Date; d <= to.Date && d <= DateTime.Today; d = d.AddDays(1))
                foreach (var r in History.Load(d).M) { if (d.AddSeconds(r[0]) < from || d.AddSeconds(r[0]) >= to) continue; double x = r[MinuteCol[mi]]; if (!double.IsNaN(x) && x >= 0) vals.Add(x); }
            if (vals.Count == 0) return Tuple.Create(double.NaN, 0);
            vals.Sort(); return Tuple.Create(vals[vals.Count / 2], vals.Count);
        }
    }
}
