// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "yes" to the four cheap ones, and the AI agent view): what an outside agent asks AdeeboMeter about the agents
    // and before / after its own work. Read-only, look-level - the same door as every other question (Mcp, --tool, am in Terminal).
    //   agents         - each agent now: CPU, memory, GPU, processes, connections, status, problems
    //   agent_history  - sessions, crashes, hours, power and tokens per agent over days
    //   ai_cost        - per day: hours, energy (≈), tokens, your plans and power at your price
    //   can_i_start    - "can I start X now?": ready / wait / reduce / no, with the numbers behind it and when to ask again
    //   activity       - what the user is doing, in broad words only: playing, in a call, market hours, away (idle), on battery
    //   snapshot       - measure now and keep it (an id), then verify - the same measures again: better, worse, same or can't tell
    //   ai_lab         - the local models and whether they fit now, the speed tests run, the AI folders and files kept twice
    //   agent_passport - one agent in full: active and idle time, the programs it started by kind, the findings worth a look
    //   agent_timeline - points and events over 5 minutes to 7 days; agent_orphans - what a closed agent left running
    //   workload_plan  - what fits now: a session, a model, a call, a build (AgentPlan)
    //   readiness      - (Memory2) gets mode=compact|standard|evidence and a cursor: pass it back for what changed since then
    // Rules, not a model: every answer says what it rests on. Nothing here changes anything on the PC.
    static class AgentDoor
    {
        public static readonly string[] Tools = { "agents", "agent_history", "ai_cost", "can_i_start", "activity", "snapshot", "verify", "ai_lab", "agent_passport", "agent_timeline", "agent_orphans", "workload_plan" };
        static object R(double v, int d) { return double.IsNaN(v) ? (object)"" : Math.Round(v, d); }
        public static Tuple<bool, string> Answer(string tool, Dictionary<string, object> a, Monitor m)
        {
            switch (tool)
            {
                case "agents":
                    {
                        var nw = Agents.Current;
                        var list = nw.List.Select(x => (object)new Dictionary<string, object> { { "agent", x.Agent }, { "instance", x.Name }, { "status", x.Status }, { "family_truncated", x.Truncated }, { "local_model", x.Local }, { "since", x.Since.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "cpu_pct", R(x.Cpu, 1) }, { "memory_mb", R(x.MemMb, 0) }, { "gpu_memory_mb", R(x.GpuMb, 0) }, { "gpu_busy_pct", R(x.GpuPct, 0) },
                            { "processes", (double)x.Procs }, { "connections", (double)x.Conns }, { "to_the_internet", (double)x.External }, { "disk_writes_mb_last_read", R(x.WriteMb, 1) }, { "ai_service_handshake_ms", R(x.ApiMs, 0) }, { "ai_service_fails", (double)x.ApiFails }, { "model_on_cpu_pct", R(x.OnCpuPct, 0) }, { "models", x.Models.Replace('_', ' ') }, { "problems", x.Problems.Cast<object>().ToList() } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "read_at", nw.At == DateTime.MinValue ? "not yet" : nw.At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "agents", list }, { "agents_cpu_pct", R(nw.AgentsCpu, 1) }, { "agents_memory_mb", R(nw.AgentsMemMb, 0) }, { "agents_gpu_memory_mb", R(nw.AgentsGpuMb, 0) },
                            { "power_watts_estimated", R(nw.Watts, 0) }, { "power_measured", nw.WattsMeasured }, { "gpu_temperature_c", R(nw.GpuTempC, 0) }, { "gpu_watts", R(nw.GpuWatts, 0) }, { "gpu_busy_pct_nvidia", R(nw.GpuBusyNv, 0) }, { "watching", Cfg.AgentWatch }, { "checking_ai_services", Cfg.AiProbe }, { "note", "An agent instance is a program and every process it started (Claude Code #1, #2... when several run), read every 60 s (5 s with its page open). status idle only means no CPU, GPU or disk work right now - not that it is stuck or waiting. ai_service_handshake_ms is AdeeboMeter's own probe, only with Check AI services on - reachable, not proof the API works." } }));
                    }
                case "agent_history":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Memory.Num(a, "days", 7))); string agent = Memory.Word(a, "agent");
                        var l = Agents.Read(DateTime.Now.AddDays(-days), agent);
                        Func<string, double> P = Count;
                        var per = l.GroupBy(c => c[2]).Select(g => (object)new Dictionary<string, object> { { "agent", g.Key }, { "sessions", (double)g.Count() }, { "hours", Math.Round(g.Sum(c => P(c[3])) / 60, 1) }, { "cpu_avg_pct", Math.Round(CpuOf(g.Select(c => Tuple.Create(P(c[3]), P(c[4])))), 1) }, { "memory_max_mb", g.Max(c => P(c[6])) }, { "gpu_memory_max_mb", g.Max(c => P(c[7])) },
                            { "processes_max", g.Max(c => P(c[8])) }, { "crashes", (double)g.Count(c => c[13].StartsWith("crash", StringComparison.Ordinal)) }, { "left_processes_behind", (double)g.Count(c => c[13].Contains("+left")) }, { "ai_service_fails", g.Sum(c => P(c[12])) }, { "energy_wh_estimated", Math.Round(g.Sum(c => P(c[14])), 1) } }).ToList();
                        var rows = l.OrderByDescending(c => c[0], StringComparer.Ordinal).Take(40).Select(c => (object)string.Join(" | ", c[0].Replace('T', ' '), c[1].Replace('T', ' '), c[2], c[3] + " min", c[4] + "% cpu", c[6] + " MB", c[13] == "running" ? "" : c[13]).TrimEnd(' ', '|')).ToList();   /* a running one says so once, in the end column */
                        var events = Ledger.Events(DateTime.Now.AddDays(-days)).Where(e => e.Kind == "agents" && (agent == "" || e.Text.IndexOf(agent, StringComparison.OrdinalIgnoreCase) >= 0)).OrderByDescending(e => e.T).Take(30).Select(e => (object)(e.T.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " " + e.Text)).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "agents", per }, { "sessions", rows }, { "events", events }, { "note", l.Count == 0 ? "No agent sessions kept for that time yet." : "One line per instance (its root process). ended: normal, crash (Windows recorded an application error), paused (not seen for over 5 minutes - asleep or closed), +left (3 or more of its own processes still running after it exited). Read once a minute: a session shorter than that can be missed." } }));
                    }
                case "ai_cost":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Memory.Num(a, "days", 30))); var d = Days.Since(DateTime.Today.AddDays(-(days - 1)));
                        var byDay = d.GroupBy(t => t.Item1).OrderBy(g => g.Key).Select(g => (object)new Dictionary<string, object> { { "day", g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, { "agent_hours", Math.Round(g.Sum(t => t.Item3.Minutes) / 60, 2) }, { "energy_wh_estimated", Math.Round(g.Sum(t => t.Item3.Wh), 1) }, { "tokens_in", g.Sum(t => t.Item3.TokIn) }, { "tokens_out", g.Sum(t => t.Item3.TokOut) }, { "tokens_cached", g.Sum(t => t.Item3.TokCached) } }).ToList();
                        double wh = d.Sum(t => t.Item3.Wh), plans = AiCost.PerDay() * days, power = AiCost.PowerCost(wh);
                        /* 21 Dec: each plan with its day share, and each agent's share of the plans for these days (by its hours) */
                        var pl = AiCost.Plans(); double sharedPlans; var mins = d.GroupBy(t => t.Item2, StringComparer.OrdinalIgnoreCase).ToDictionary(t => t.Key, t => t.Sum(z => z.Item3.Minutes), StringComparer.OrdinalIgnoreCase);
                        var split = AiCost.Split(pl, mins, p => p.Day * days, out sharedPlans);
                        var planList = pl.Select(p => (object)new Dictionary<string, object> { { "name", p.Name }, { "per_month", Math.Round(p.Month, 2) }, { "per_day", Math.Round(p.Day, 4) }, { "for_these_days", Math.Round(p.Day * days, 2) }, { "covers", p.Covers.Count == 0 ? (object)"all agents" : p.Covers.Select(z => (object)z).ToList() } }).ToList();
                        var agentShares = split.OrderByDescending(kv => kv.Value).Select(kv => (object)new Dictionary<string, object> { { "agent", kv.Key }, { "hours", Math.Round((mins.ContainsKey(kv.Key) ? mins[kv.Key] : 0) / 60, 2) }, { "plans_share", Math.Round(kv.Value, 2) } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "per_day", byDay }, { "plans", AiCost.Plans().Select(p => (object)(p.Name + " " + p.Month.ToString("0.##", CultureInfo.InvariantCulture) + " a month")).ToList() }, { "plans_cost_for_these_days", Math.Round(plans, 2) },
                            { "plan_list", planList }, { "plans_by_agent", agentShares }, { "plans_shared_not_split", Math.Round(sharedPlans, 2) },
                            { "plans_counting", "Each plan: monthly price x 12 / 365 a day, all plans added. A plan for some agents is split among them by their hours (equally if none has hours); a plan for all agents by every agent's hours - with no agent hours it stays in plans_shared_not_split." },
                            { "power_cost", double.IsNaN(power) ? (object)"power price not set" : Math.Round(power, 2) }, { "currency", CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol }, { "counting_tokens", Cfg.AiTokens },
                            { "note", "Power is estimated from how busy each agent kept the processor and the graphics card (real watts only where NVIDIA's nvidia-smi reports them). Tokens come from Claude Code's and Codex's own logs on this PC, numbers only, with Count tokens on." } }));
                    }
                case "can_i_start": return CanIStart(Memory.Word(a, "work"), Memory.Num(a, "size_gb", double.NaN), Memory.Num(a, "workers", double.NaN), m);
                case "activity": return Tuple.Create(true, Json.Write(Activity(m)));
                case "ai_lab": return Tuple.Create(true, Json.Write(Lab()));
                case "agent_passport":
                    {
                        string who = Memory.Word(a, "agent"); var ps = AgentWork.Passports().Where(p => who == "" || p.Name.IndexOf(who, StringComparison.OrdinalIgnoreCase) >= 0).ToList(); if (ps.Count == 0 && who != "" && AgentWork.Passports().Count > 0) return Tuple.Create(false, "No running agent named \"" + who + "\". Running: " + string.Join(", ", AgentWork.Passports().Select(p => p.Name)) + ".");
                        var look = AgentLook.Now().Where(f => who == "" || f.Agent.IndexOf(who, StringComparison.OrdinalIgnoreCase) >= 0 || f.Instance.IndexOf(who, StringComparison.OrdinalIgnoreCase) >= 0 || f.Agent == "").Select(f => (object)new Dictionary<string, object> { { "finding", f.Title }, { "level", (double)f.Level }, { "agent", f.Instance != "" ? f.Instance : f.Agent }, { "evidence", Facts(f.Evidence) }, { "not_known", f.NotKnown }, { "next_step", f.Next } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "read_at", When(AgentWork.ReadAt) }, { "watching", Cfg.AgentWatch }, { "agents", ps.Take(12).Select(p => (object)Pass(p)).ToList() }, { "worth_a_look", look }, { "cant_be_known", AgentWork.CantKnow.Cast<object>().ToList() },
                            { "note", ps.Count == 0 ? "No AI agent was running at the last reading." : "active: it used the processor, the graphics card or the disk; idle: none of them - not that it is stuck or waiting. today counts every instance of that agent. A program's kind is read from its name." } }));
                    }
                case "agent_timeline":
                    {
                        string sp = Memory.Word(a, "span"); if (sp == "") sp = "1h"; int si = Array.IndexOf(Spans, sp); if (si < 0) return Tuple.Create(false, "span is one of: " + string.Join(", ", Spans) + ".");
                        var v = AgentTimeline.Load((AiSpan)si, DateTime.Now, 60); Func<DateTime, string> S = x => x.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "span", sp }, { "from", S(v.From) }, { "to", S(v.To) }, { "minutes_read", v.MinutesRead.V },
                            { "points", v.Points.Select(p => (object)new Dictionary<string, object> { { "t", S(p.T) }, { "agents", (double)p.Agents }, { "cpu_pct", Nul(p.Cpu, 1) }, { "memory_mb", Nul(p.MemMb, 0) }, { "gpu_memory_mb", Nul(p.GpuMb, 0) }, { "pc_cpu_pct", Nul(p.PcCpu, 0) }, { "pc_memory_pct", Nul(p.PcMemPct, 0) }, { "gap_before", p.Gap } }).ToList() },
                            { "events", v.Events.Take(100).Select(x => (object)new Dictionary<string, object> { { "t", S(x.T) }, { "what", AgentTimeline.EventWord(x.Kind) }, { "agent", x.Instance }, { "programs", x.Program }, { "kind", x.ProgramKind == "" ? "" : AgentWork.KindWord(x.ProgramKind) }, { "value", Nul(x.Value, 0) } }).ToList() }, { "events_total", (double)v.Events.Count },
                            { "note", string.Join(". ", v.Notes) + "." } }));
                    }
                case "agent_orphans":
                    {
                        var l = AgentWork.LeftBehind();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "read_at", When(AgentWork.ReadAt) }, { "watching", Cfg.AgentWatch }, { "count", (double)l.Count }, { "programs", l.Take(60).Select(x => (object)new Dictionary<string, object> { { "program", x.Program }, { "kind", AgentWork.KindWord(x.Kind) }, { "pid", (double)x.Pid }, { "memory_mb", Nul(x.MemMb.V, 0) }, { "started_by", x.Instance }, { "agent_closed", When(x.Closed) }, { "started", x.Started == DateTime.MinValue ? null : (object)When(x.Started) } }).ToList() },
                            { "note", "Only agents that closed while AdeeboMeter was running. Whether the person still wants one of these (a server the agent started for them) isn't known: ask before ending any." } }));
                    }
                case "workload_plan":
                    {
                        AgentPlan.Ready(m); double gb = Memory.Num(a, "size_gb", double.NaN); var l = double.IsNaN(gb) ? AgentPlan.Now() : new List<AgentPlan.Answer> { AgentPlan.Model(gb) };
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "read_at", When(AgentWork.ReadAt) }, { "answers", l.Select(x => (object)new Dictionary<string, object> { { "work", x.Title + (x.Agent != "" ? ": " + x.Agent : "") }, { "answer", x.Verdict }, { "why", x.Why }, { "size_gb", Nul(x.SizeGb, 1) }, { "numbers", Facts(x.Facts) }, { "limits", x.Caveat } }).ToList() },
                            { "note", "Rules on the numbers now, each alone: two that fit may not fit together. unknown means a number is missing, not a yes." } }));
                    }
                case "snapshot":
                    {
                        var s = Measure(m); string id;
                        lock (snaps) { id = NewId(); snaps[id] = s; Expire(DateTime.Now); while (snaps.Count > 20) snaps.Remove(snaps.OrderBy(x => x.Value.At).First().Key); }
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "id", id }, { "taken", s.At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "measures", s.V.ToDictionary(x => x.Key, x => R(x.Value, 1)) }, { "note", "Do your work, then ask verify with this id (kept 24 hours, the last 20)." } }));
                    }
                case "verify":
                    {
                        string id = Memory.Word(a, "id"); Snap0 before; lock (snaps) { Expire(DateTime.Now); snaps.TryGetValue(id, out before); }
                        if (before == null) return Tuple.Create(false, "No snapshot " + id + " (kept 24 hours, the last 20, and gone when AdeeboMeter restarts). Take one with snapshot first.");
                        string goal = Memory.Word(a, "goal"), odd = goal.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(g => !before.V.ContainsKey(g)); if (odd != null) return Tuple.Create(false, "No measure \"" + odd + "\" in that snapshot - goal is one or more of: " + string.Join(", ", before.V.Keys) + ".");   /* 22 Dec: it said inconclusive, as if it had measured */
                        var after = Measure(m); return Tuple.Create(true, Json.Write(Verify(before.V, after.V, before.At, after.At, Memory.Word(a, "goal"))));
                    }
            }
            return Tuple.Create(false, "Unknown: " + tool);
        }

        // ---------- the engine's values for an assistant: the number, where it comes from, and why when there is none
        internal static readonly string[] Spans = { "5m", "30m", "1h", "today", "7d" };   /* in AiSpan's order */
        static object Nul(double v, int d) { return double.IsNaN(v) ? null : (object)Math.Round(v, d); }
        static string When(DateTime t) { return t == DateTime.MinValue ? "not yet" : t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }
        static Dictionary<string, object> Val(AiVal v, int d) { var r = new Dictionary<string, object> { { "value", Nul(v.V, d) }, { "from", v.Label } }; if (v.Why != "") r["why"] = v.Why; return r; }
        static List<object> Facts(List<AiFact> l) { return l.Select(f => (object)(f.Label + ": " + (f.Value == "" ? "not read" : f.Value) + (f.From == AiBasis.Measured ? "" : " (" + AiVal.Word(f.From).ToLowerInvariant() + ")"))).ToList(); }
        static Dictionary<string, object> Pass(AgentWork.Passport p)
        {
            return new Dictionary<string, object> { { "instance", p.Name }, { "status", p.Status }, { "started", p.Started == DateTime.MinValue ? null : (object)When(p.Started) }, { "watched_since", When(p.Since) }, { "idle_since", p.IdleSince == DateTime.MinValue ? null : (object)When(p.IdleSince) },
                { "active_min", Val(p.ActiveMin, 1) }, { "idle_min", Val(p.IdleMin, 1) }, { "active_today_min", Val(p.ActiveTodayMin, 1) }, { "idle_today_min", Val(p.IdleTodayMin, 1) }, { "cpu_pct", Val(p.Cpu, 1) }, { "memory_mb", Val(p.MemMb, 0) }, { "memory_highest_mb", Val(p.MemPeakMb, 0) }, { "gpu_memory_mb", Val(p.GpuMb, 0) }, { "energy_wh", Val(p.EnergyWh, 1) }, { "tokens_in_today", Val(p.TokensInToday, 0) }, { "tokens_out_today", Val(p.TokensOutToday, 0) },
                { "processes", (double)p.Procs }, { "by_kind", p.Groups.Select(g => (object)new Dictionary<string, object> { { "kind", AgentWork.KindWord(g.Kind) }, { "processes", (double)g.Procs }, { "cpu_pct", Nul(g.Cpu.V, 1) }, { "memory_mb", Nul(g.MemMb.V, 0) }, { "programs", string.Join(", ", g.Programs) } }).ToList() },
                { "tree", p.Tree.Take(40).Select(c => (object)new Dictionary<string, object> { { "pid", (double)c.Pid }, { "parent", c.ParentKey == "" ? null : (object)double.Parse(c.ParentKey.Split(':')[0], CultureInfo.InvariantCulture) }, { "program", c.Program }, { "memory_mb", Nul(c.MemMb.V, 0) } }).ToList() } };
        }

        // ---------- what the user is doing, broad words only (nothing about windows, files or keys - just whether input is idle)
        internal static Dictionary<string, object> Activity(Monitor m)
        {
            string busy = AppTrack.Busy(); double idle = 0; bool battery = false, market = false;
            try { idle = DriveCheck.IdleSeconds(); battery = DriveCheck.Saving(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { market = Trading.MarketOpen(Trading.EasternNow()) && !Cfg.Off("trade") && Cfg.TradeHost != ""; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var states = new List<object>();
            if (busy.StartsWith("playing", StringComparison.Ordinal)) states.Add("gaming");
            if (busy.StartsWith("in a call", StringComparison.Ordinal)) states.Add("in_a_call");
            if (market) states.Add("market_hours");
            if (battery) states.Add("on_battery");
            states.Add(idle >= 600 ? "away" : idle >= 60 ? "idle" : "active");
            string advice = states.Contains("gaming") || states.Contains("in_a_call") ? "light_work_only" : states.Contains("market_hours") ? "keep_the_network_light" : states.Contains("on_battery") ? "postpone_heavy_work" : idle >= 600 && m != null && m.Cpu.Last <= 75 ? "good_time_for_heavy_work" : "normal";   /* 22 Dec: the go-ahead needs a processor that was read and has room (NaN is neither) */
            return new Dictionary<string, object> { { "states", states }, { "idle_minutes", Math.Round(idle / 60, 1) }, { "advice", advice }, { "note", "advice is about the person; good_time_for_heavy_work also needs the processor read and under 75%. readiness and can_i_start look at the rest. market_hours only when a broker is set in Markets. Idle is the time since the last mouse or key - which key is never read." } };
        }

        // ---------- can I start X now? rules on today's numbers, with the numbers
        // 21 Dec (the outside review): a missing measure is "unknown", never read as zero; no free workers is "wait", not one
        internal sealed class In { public double Cpu = double.NaN, RamFree = double.NaN, RamTotal = double.NaN, VramFree = double.NaN, Disk = double.NaN, Net = double.NaN, Loss = double.NaN; public int Cores = 1, Agents, CpuSamples; public bool Offline; public List<object> States = new List<object>(); }
        internal static Tuple<bool, string> CanIStart(string work, double sizeGb, double workers, Monitor m)
        {
            var kinds = new[] { "coding_agent", "local_model", "build", "tests", "download", "heavy" };
            if (!kinds.Contains(work)) return Tuple.Create(false, "work is one of: " + string.Join(", ", kinds) + ". Give size_gb for local_model and download, workers for tests.");
            var x = new In { Cores = Environment.ProcessorCount, Agents = Agents.Current.List.Count }; var act = Activity(m); x.States = (List<object>)act["states"];
            var ms = new Native.MEMORYSTATUSEX(); try { if (Native.GlobalMemoryStatusEx(ms)) { x.RamFree = ms.ullAvailPhys / 1073741824.0; x.RamTotal = ms.ullTotalPhys / 1073741824.0; } } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var cp = m != null ? m.Cpu.Values(10).Where(v => !double.IsNaN(v)).ToArray() : new double[0]; x.Cpu = Ring.Middle(cp); x.CpuSamples = cp.Length;   /* 21 Dec: the middle of the last readings - one busy second said "wait" */
            var card = AppTrack.GpuCard(); x.VramFree = !double.IsNaN(card[0]) && !double.IsNaN(card[1]) ? (card[1] - card[0]) / 1024 : double.NaN;
            try { var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); x.Disk = new DriveInfo(root).AvailableFreeSpace / 1073741824.0; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var snap = m != null ? m.Latest : null; if (snap != null) { x.Net = snap.Ping; x.Loss = snap.LossSteady; x.Offline = snap.Offline; }
            return Tuple.Create(true, Json.Write(Decide(work, sizeGb, workers, x)));
        }
        static readonly string[] Rank = { "ready", "unknown", "reduce", "wait", "no" };
        internal static Dictionary<string, object> Decide(string work, double sizeGb, double workers, In x)
        {
            string verdict = "ready"; var why = new List<object>(); int recheck = 0; double reduceTo = double.NaN;
            Action<string, string, int> Say = (v, reason, again) => { if (Array.IndexOf(Rank, v) > Array.IndexOf(Rank, verdict)) verdict = v; why.Add(reason); if (again > recheck) recheck = again; };
            Action<string> Need = what => Say("unknown", what + " isn't known right now", 60);
            bool userBusy = x.States.Contains("gaming") || x.States.Contains("in_a_call"); string busyWords = string.Join(" and ", x.States.Where(s => (string)s == "gaming" || (string)s == "in_a_call"));
            switch (work)
            {
                case "coding_agent":
                    if (double.IsNaN(x.RamFree)) Need("free memory"); else if (x.RamFree < 1.5) Say("wait", "only " + x.RamFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB of memory free (an agent needs about 0.5-1.5 GB)", 120);
                    if (double.IsNaN(x.Cpu)) Need("CPU use"); else if (x.Cpu > 85) Say("wait", "the CPU is " + Math.Round(x.Cpu) + "% busy", 60);
                    if (x.Offline) Say("wait", "this PC is offline - a cloud agent can't reach its service", 60);
                    break;
                case "local_model":
                    {
                        // an estimate: the file plus ~15% and half a GB for a short context; a long context needs more
                        double need = double.IsNaN(sizeGb) ? double.NaN : sizeGb * 1.15 + 0.5; string fit = AgentLab.FitOf(need, x.VramFree, x.RamFree);
                        if (double.IsNaN(need)) Need("the model's size (give size_gb)");
                        else if (double.IsNaN(x.VramFree) && double.IsNaN(x.RamFree)) Need("free graphics card and system memory");
                        else if (fit == "unknown") Need("free system memory");
                        else if (fit == "gpu") why.Add("fits the graphics card: about " + need.ToString("0.0", CultureInfo.InvariantCulture) + " GB needed, " + x.VramFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB free (an estimate - long contexts need more)");
                        else if (fit == "tight") Say("reduce", "only just fits the graphics card (about " + need.ToString("0.0", CultureInfo.InvariantCulture) + " of " + x.VramFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB) - a long context may spill onto the CPU", 0);
                        else if (fit == "partly") Say("reduce", "runs only partly on the graphics card (slower): about " + need.ToString("0.0", CultureInfo.InvariantCulture) + " GB needed, the card has " + (double.IsNaN(x.VramFree) ? "an unknown amount" : x.VramFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB") + " free - a smaller or more compressed model would fit", 0);
                        else Say("no", "needs about " + need.ToString("0.0", CultureInfo.InvariantCulture) + " GB - more than the card's and the memory's free space together", 300);
                        if (userBusy) Say("wait", "the user is " + busyWords + " - loading a model takes the graphics card from them", 300);
                        break;
                    }
                case "build":
                case "heavy":
                    if (userBusy) Say("wait", "the user is " + busyWords, 300);
                    if (double.IsNaN(x.Cpu)) Need("CPU use"); else if (x.Cpu > 85) Say("wait", "the CPU is " + Math.Round(x.Cpu) + "% busy", 120); else if (x.Cpu > 60) Say("reduce", "the processor is already " + Math.Round(x.Cpu) + "% busy - run builds one at a time", 120);
                    if (double.IsNaN(x.RamFree)) Need("free memory"); else if (x.RamFree < 3) Say("wait", "only " + x.RamFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB of memory free", 120);
                    if (x.States.Contains("on_battery")) Say("wait", "on battery", 600);
                    if (!double.IsNaN(x.Disk) && x.Disk < 5) Say("no", "only " + x.Disk.ToString("0.0", CultureInfo.InvariantCulture) + " GB free on the system drive", 600);
                    break;
                case "tests":
                    {
                        if (double.IsNaN(x.Cpu) || double.IsNaN(x.RamFree)) { Need(double.IsNaN(x.Cpu) ? "CPU use" : "free memory"); break; }
                        double want = double.IsNaN(workers) ? x.Cores : Math.Max(1, workers);
                        double byCpu = Math.Floor(x.Cores * (1 - x.Cpu / 100) * (userBusy ? 0.25 : 0.75)), byRam = Math.Floor((x.RamFree - 2) / 0.5);
                        double ok = Math.Max(0, Math.Min(byCpu, byRam)); reduceTo = ok;
                        string basis = " (" + x.Cores + " cores, CPU " + Math.Round(x.Cpu) + "% busy, " + x.RamFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB free, ~0.5 GB each" + (userBusy ? ", fewer while the user is busy" : "") + ")";
                        if (ok < 1) Say("wait", "no worker fits now" + basis, 120);
                        else if (want > ok) Say("reduce", "about " + ok + " workers fit now" + basis, 120);
                        else why.Add(want + " workers fit" + basis);
                        break;
                    }
                case "download":
                    if (x.Offline) Say("wait", "this PC is offline", 60);
                    if (!double.IsNaN(x.Loss) && x.Loss >= 5) Say("wait", "the line is losing " + x.Loss.ToString("0", CultureInfo.InvariantCulture) + "% of its checks", 120);
                    if (userBusy || x.States.Contains("market_hours")) Say("wait", "the user is " + string.Join(" and ", x.States.Where(s => (string)s == "gaming" || (string)s == "in_a_call" || (string)s == "market_hours")) + " - a big download takes the line from them", 600);
                    if (!double.IsNaN(sizeGb) && double.IsNaN(x.Disk)) Need("free disk space");
                    else if (!double.IsNaN(sizeGb) && sizeGb + 2 > x.Disk) Say("no", "needs " + sizeGb + " GB, " + x.Disk.ToString("0.0", CultureInfo.InvariantCulture) + " GB free on the system drive", 0);
                    break;
            }
            // 21 Dec: "high" was said for a download with the line never measured, and on one CPU reading
            bool thin = x.CpuSamples < Trust.Medium || (work == "download" || work == "coding_agent") && (double.IsNaN(x.Loss) || double.IsNaN(x.Net)) || (work == "build" || work == "heavy" || work == "download") && double.IsNaN(x.Disk);
            // 22 Dec: "ready" for a download on a PC at 100% - right for the line, but the work crawls and slows the person down: always said
            bool cpuFull = !double.IsNaN(x.Cpu) && x.Cpu > 85, ramFull = !double.IsNaN(x.RamFree) && !double.IsNaN(x.RamTotal) && x.RamTotal > 0 && x.RamFree / x.RamTotal < 0.07; string caveat = "";
            if (cpuFull || ramFull) caveat = "this PC is overloaded now (" + string.Join(", ", new[] { cpuFull ? "processor " + Math.Round(x.Cpu) + "% busy" : "", ramFull ? x.RamFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB of memory free" : "" }.Where(z => z != "")) + "): " + (work == "download" ? "a download can start, but saving, checking and unpacking it will be slow and its speed isn't the line's" : work == "local_model" ? "a model loads slowly and any part not on the graphics card answers slowly" : work == "coding_agent" ? "an agent's commands will run slowly and can run out of time" : "it will take much longer than usual, and timings taken now mean little");
            else if (double.IsNaN(x.Cpu) || double.IsNaN(x.RamFree)) caveat = (double.IsNaN(x.Cpu) ? "the processor" : "memory") + " wasn't read, so whether this PC is overloaded isn't known";
            if (caveat != "") { if (verdict == "ready") why.Insert(0, "nothing stops it, but " + caveat); recheck = Math.Max(recheck, 60); }
            if (why.Count == 0) why.Add("nothing in the way right now" + (thin ? " in what was measured" : ""));
            var d = new Dictionary<string, object> { { "work", work }, { "verdict", verdict }, { "caveat", caveat }, { "pc_overloaded", cpuFull || ramFull ? (object)true : double.IsNaN(x.Cpu) || double.IsNaN(x.RamFree) ? null : (object)false }, { "why", why }, { "recheck_seconds", (double)recheck },
                { "measured", new Dictionary<string, object> { { "cpu_pct", R(x.Cpu, 0) }, { "cores", (double)x.Cores }, { "memory_free_gb", R(x.RamFree, 1) }, { "memory_total_gb", R(x.RamTotal, 1) }, { "gpu_memory_free_gb", R(x.VramFree, 1) }, { "disk_free_gb", R(x.Disk, 1) }, { "internet_ms", R(x.Net, 0) }, { "internet_lost_pct", R(x.Loss, 1) }, { "agents_running", (double)x.Agents }, { "user", x.States } } },
                { "confidence", verdict == "unknown" ? "low" : verdict == "ready" && caveat == "" && why.Count == 1 && !thin ? "high" : thin ? "low" : "medium" }, { "note", "Rules on the numbers above, not a prediction; an empty number wasn't measured. Ask again after recheck_seconds when it says wait or unknown." } };
            if (!double.IsNaN(reduceTo)) d["workers"] = reduceTo;
            return d;
        }

        // ---------- before and after
        sealed class Snap0 { public DateTime At; public Dictionary<string, double> V = new Dictionary<string, double>(); }
        static readonly Dictionary<string, Snap0> snaps = new Dictionary<string, Snap0>(); static int snapN;
        // 22 Dec: "s1" came back after every restart, so one agent could verify its work against another's measurement: the id carries
        // this run's own part. And a snapshot over a day old (or dated ahead) is gone when it is asked for, not only when a new one is taken
        static readonly string runPart = Guid.NewGuid().ToString("N").Substring(0, 8);
        static string NewId() { return "s" + (++snapN).ToString(CultureInfo.InvariantCulture) + "-" + runPart; }
        static void Expire(DateTime now) { foreach (var old in snaps.Where(x => (now - x.Value.At).TotalHours >= 24 || x.Value.At > now.AddMinutes(5)).Select(x => x.Key).ToList()) snaps.Remove(old); }
        internal static bool AgeForTest(string id, double hours) { lock (snaps) { Snap0 s; if (!snaps.TryGetValue(id, out s)) return false; s.At = s.At.AddHours(-hours); return true; } }
        // the same measures each time; lower is better for all but the free ones
        static readonly HashSet<string> Higher = new HashSet<string> { "memory_free_gb", "disk_free_gb", "gpu_memory_free_gb" };
        static Snap0 Measure(Monitor m)
        {
            var s = new Snap0 { At = DateTime.Now }; var snap = m != null ? m.Latest : null;
            s.V["cpu_pct"] = m != null ? Ring.Middle(m.Cpu.Values(5)) : double.NaN;   /* the middle of the last readings, not one second */
            var ms = new Native.MEMORYSTATUSEX(); try { if (Native.GlobalMemoryStatusEx(ms)) { s.V["memory_used_pct"] = 100.0 * (ms.ullTotalPhys - ms.ullAvailPhys) / Math.Max(1, ms.ullTotalPhys); s.V["memory_free_gb"] = ms.ullAvailPhys / 1073741824.0; } } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); s.V["disk_free_gb"] = new DriveInfo(root).AvailableFreeSpace / 1073741824.0; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var card = AppTrack.GpuCard(); if (!double.IsNaN(card[0]) && !double.IsNaN(card[1])) s.V["gpu_memory_free_gb"] = (card[1] - card[0]) / 1024;
            if (snap != null) { s.V["internet_ms"] = snap.PingSteady; s.V["internet_lost_pct"] = snap.LossSteady; s.V["router_ms"] = snap.GwSteady; s.V["dns_ms"] = snap.DnsSteady; }
            return s;
        }
        // per measure: better, worse or same - each with its own tolerance (4 points of loss matters; 4 points of CPU doesn't).
        // goal: the measure(s) the work was meant to move - then only they decide; one missing means "inconclusive"
        internal static double Tolerance(string k, double before)
        {
            switch (k)
            {
                case "internet_lost_pct": return 1;
                case "cpu_pct": return 10;
                case "memory_used_pct": return 5;
                case "internet_ms": return Math.Max(10, Math.Abs(before) * 0.25);
                case "router_ms": return Math.Max(3, Math.Abs(before) * 0.5);
                case "dns_ms": return Math.Max(10, Math.Abs(before) * 0.3);
                default: return k.EndsWith("_gb", StringComparison.Ordinal) ? Math.Max(0.5, Math.Abs(before) * 0.03) : Math.Max(0.5, Math.Abs(before) * 0.1);
            }
        }
        internal static Dictionary<string, object> Verify(Dictionary<string, double> a, Dictionary<string, double> b, DateTime at0, DateTime at1, string goal = "")
        {
            var goals = (goal ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToLowerInvariant()).ToList();
            var rows = new List<object>(); var res = new Dictionary<string, string>();
            foreach (var k in a.Keys)
            {
                double x, y; b.TryGetValue(k, out y); x = a[k]; if (!b.ContainsKey(k)) y = double.NaN;
                string r;
                if (double.IsNaN(x) || double.IsNaN(y)) r = "not measured";
                else { double d = y - x; r = Math.Abs(d) < Tolerance(k, x) ? "same" : (Higher.Contains(k) ? d > 0 : d < 0) ? "better" : "worse"; }
                res[k] = r; rows.Add(new Dictionary<string, object> { { "measure", k }, { "before", R(x, 1) }, { "after", R(y, 1) }, { "tolerance", R(Tolerance(k, double.IsNaN(x) ? 0 : x), 1) }, { "result", r } });
            }
            string verdict; string basis;
            if (goals.Count > 0)
            {
                var g = goals.Select(k => res.ContainsKey(k) ? res[k] : "not measured").ToList();
                verdict = g.Any(r => r == "not measured") ? "inconclusive" : g.All(r => r == "better") ? "improved" : g.Any(r => r == "worse") ? (g.Any(r => r == "better") ? "mixed" : "degraded") : g.Any(r => r == "better") ? "partly_improved" : "unchanged";
                basis = "the goal: " + string.Join(", ", goals);
            }
            else
            {
                var known = res.Values.Where(r => r != "not measured").ToList(); int better = known.Count(r => r == "better"), worse = known.Count(r => r == "worse");
                verdict = known.Count == 0 ? "inconclusive" : better > 0 && worse == 0 ? "improved" : worse > 0 && better == 0 ? "degraded" : better > 0 && worse > 0 ? "mixed" : "unchanged";
                basis = "every measure (give goal=<measure> to judge only what the work was meant to change)";
            }
            return new Dictionary<string, object> { { "verdict", verdict }, { "judged_on", basis }, { "before_at", at0.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "after_at", at1.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "measures", rows },
                { "note", "A change within a measure's tolerance counts as same. Other things may have changed meanwhile - see differences." } };
        }

        // ---------- is now a good time for heavy work? One rule for the AI page's pill and readiness (21 Dec: the page said "Free
        // for heavy work" while readiness said "Something is wrong right now" over a minor open incident - a slower Wi-Fi link rate).
        // Returns "" (free), "user" (a game or a call), "gpu" (the card's memory 92% full), "cpu" (over 75%) or "incident" (a major
        // incident is open); detail is the game or call, or the incident's title. The numbers come from the caller - the page paints
        // from Agents.Now, readiness from the Monitor - so nothing slow is read here.
        // 22 Dec: sessions of (minutes, average CPU) as one average - each by its length, so a 2-minute one doesn't weigh as much as a 5-hour one
        internal static double CpuOf(IEnumerable<Tuple<double, double>> l)
        {
            double min = 0, sum = 0, plain = 0; int n = 0; foreach (var t in l) { min += Math.Max(0, t.Item1); sum += Math.Max(0, t.Item1) * t.Item2; plain += t.Item2; n++; }
            return min > 0 ? sum / min : n > 0 ? plain / n : 0;
        }
        internal static double Count(string s) { double v; return double.TryParse((s ?? "").TrimEnd('+'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }   /* gaps4: "400+" (a family too big to count whole) read as 0 */
        internal static string Ready(double cpu, double memPct, double gpuUsedMb, double gpuTotalMb, out string detail)
        {
            detail = ""; string busy = AppTrack.Busy();
            if (busy != "") { detail = busy; return "user"; }
            if (!double.IsNaN(gpuUsedMb) && !double.IsNaN(gpuTotalMb) && gpuTotalMb > 0 && gpuUsedMb / gpuTotalMb >= 0.92) return "gpu";
            if (!double.IsNaN(memPct) && memPct >= AgentLook.MemFull) return "memory";   /* 22 Dec: "Free for heavy work" stood above "memory is nearly full" */
            if (!double.IsNaN(cpu) && cpu > 75) return "cpu";
            var open = Ledger.OpenNow(); if (open != null && open.Major) { detail = open.Title; return "incident"; }
            return "";
        }

        // ---------- the local AI lab, for agents and the Terminal (21 Dec): the models on this PC and whether they fit now, the speed
        // tests already run against the user's own Ollama, and the AI folders on disk with the files kept twice. Read-only: no new speed
        // test is started from here (that sends work to the model - the page's Test speed button does it).
        static Dictionary<string, object> Lab()
        {
            var models = Models().Select(x => (object)new Dictionary<string, object> { { "model", x.Name }, { "size_gb", Math.Round(x.Mb / 1024, 1) }, { "where", x.Where ?? "" }, { "fits_now", x.Fit ?? "" } }).ToList();
            var speeds = Speeds().Where(r => r.Length >= 5).Reverse().Take(10).Select(r => (object)new Dictionary<string, object> { { "at", r[0].Replace('T', ' ') }, { "model", r[1] }, { "tokens_per_s", r[2] }, { "first_token_ms", r[3] }, { "load_ms", r[4] } }).ToList();
            List<string> twice; var st = AgentLab.Storage(new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1), out twice);
            var folders = st.Select(f => (object)new Dictionary<string, object> { { "folder", f.Item1 }, { "gb_now", Math.Round(f.Item3 / 1073741824.0, 1) }, { "gb_month_ago", Math.Round(f.Item2 / 1073741824.0, 1) } }).ToList();
            return new Dictionary<string, object> { { "looking_at_ollama", Cfg.AiLook }, { "models", models }, { "speed_tests", speeds }, { "ai_folders", folders }, { "same_file_twice", (double)twice.Count },
                { "note", models.Count == 0 && !Cfg.AiLook ? "Look at Ollama is off - no models are read. The folders are read once a day." : "Fit is an estimate from free graphics card and system memory now. The folders are read once a day; same_file_twice counts big files kept in two AI folders." } };
        }
        static List<AgentLab.Model> Models() { return AgentLab.Models() ?? new List<AgentLab.Model>(); }
        static List<string[]> Speeds() { return AgentLab.Speeds() ?? new List<string[]>(); }

        // ---------- readiness: compact / standard / evidence, and what changed since the caller's own earlier answer.
        // 21 Dec (the outside review): no shared "last ask" - each answer hands out its own cursor; pass it back to get the changes
        // since that answer. Cursors are random, kept an hour, the last 100. Nobody's name is trusted or needed.
        sealed class Cur { public DateTime At; public Dictionary<string, object> State; }
        static readonly Dictionary<string, Cur> cursors = new Dictionary<string, Cur>(); static readonly object lk = new object();
        internal static Dictionary<string, object> Shape(Dictionary<string, object> full, string mode, string cursor)
        {
            Dictionary<string, object> outD;
            if (mode == "evidence") outD = new Dictionary<string, object>(full);
            else if (mode == "standard") outD = full.Where(x => x.Key != "evidence").ToDictionary(x => x.Key, x => x.Value);
            else outD = full.Where(x => new[] { "verdict", "user_busy", "cpu_pct", "memory_pct", "gpu_memory_free_mb", "agents_running", "open_incident", "advice" }.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value);
            lock (lk)
            {
                foreach (var old in cursors.Where(c => (DateTime.UtcNow - c.Value.At).TotalHours > 1).Select(c => c.Key).ToList()) cursors.Remove(old);
                if (!string.IsNullOrEmpty(cursor))
                {
                    Cur c;
                    if (!cursors.TryGetValue(cursor, out c)) outD["changed_since_cursor"] = "unknown cursor (kept an hour) - this answer is complete";
                    else outD["changed_since_cursor"] = full.Where(x => x.Key != "evidence" && (!c.State.ContainsKey(x.Key) || Json.Write(new Dictionary<string, object> { { "v", c.State[x.Key] } }) != Json.Write(new Dictionary<string, object> { { "v", x.Value } }))).Select(x => (object)x.Key).ToList();
                }
                string id = Guid.NewGuid().ToString("N").Substring(0, 16);
                cursors[id] = new Cur { At = DateTime.UtcNow, State = full };
                while (cursors.Count > 100) cursors.Remove(cursors.OrderBy(x => x.Value.At).First().Key);
                outD["cursor"] = id;
            }
            return outD;
        }
    }
}
