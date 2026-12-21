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
    //   readiness      - (Memory2) gets mode=compact|standard|evidence and "changed since your last ask"
    // Rules, not a model: every answer says what it rests on. Nothing here changes anything on the PC.
    static class AgentDoor
    {
        public static readonly string[] Tools = { "agents", "agent_history", "ai_cost", "can_i_start", "activity", "snapshot", "verify" };
        static object R(double v, int d) { return double.IsNaN(v) ? (object)"" : Math.Round(v, d); }
        public static Tuple<bool, string> Answer(string tool, Dictionary<string, object> a, Monitor m)
        {
            switch (tool)
            {
                case "agents":
                    {
                        var nw = Agents.Current;
                        var list = nw.List.Select(x => (object)new Dictionary<string, object> { { "agent", x.Name }, { "status", x.Status }, { "local_model", x.Local }, { "since", x.Since.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "cpu_pct", R(x.Cpu, 1) }, { "memory_mb", R(x.MemMb, 0) }, { "gpu_memory_mb", R(x.GpuMb, 0) }, { "gpu_busy_pct", R(x.GpuPct, 0) },
                            { "processes", (double)x.Procs }, { "connections", (double)x.Conns }, { "to_the_internet", (double)x.External }, { "disk_writes_mb_last_read", R(x.WriteMb, 1) }, { "ai_service_handshake_ms", R(x.ApiMs, 0) }, { "ai_service_fails", (double)x.ApiFails }, { "model_on_cpu_pct", R(x.OnCpuPct, 0) }, { "models", x.Models.Replace('_', ' ') }, { "problems", x.Problems.Cast<object>().ToList() } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "read_at", nw.At == DateTime.MinValue ? "not yet" : nw.At.ToString("HH:mm:ss", CultureInfo.InvariantCulture) }, { "agents", list }, { "agents_cpu_pct", R(nw.AgentsCpu, 1) }, { "agents_memory_mb", R(nw.AgentsMemMb, 0) }, { "agents_gpu_memory_mb", R(nw.AgentsGpuMb, 0) },
                            { "power_watts_estimated", R(nw.Watts, 0) }, { "power_measured", nw.WattsMeasured }, { "gpu_temperature_c", R(nw.GpuTempC, 0) }, { "gpu_watts", R(nw.GpuWatts, 0) }, { "gpu_busy_pct_nvidia", R(nw.GpuBusyNv, 0) }, { "note", "An agent is a program and every process it started (Claude Code, Codex, OpenClaw, Ollama, Project ONE...), read every 60 s. status idle only means no CPU, GPU or disk work right now - not that it is stuck." } }));
                    }
                case "agent_history":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Memory.Num(a, "days", 7))); string agent = Memory.Str(a, "agent");
                        var l = Agents.Read(DateTime.Now.AddDays(-days), agent);
                        Func<string, double> P = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; };
                        var per = l.GroupBy(c => c[2]).Select(g => (object)new Dictionary<string, object> { { "agent", g.Key }, { "sessions", (double)g.Count() }, { "hours", Math.Round(g.Sum(c => P(c[3])) / 60, 1) }, { "cpu_avg_pct", Math.Round(g.Average(c => P(c[4])), 1) }, { "memory_max_mb", g.Max(c => P(c[6])) }, { "gpu_memory_max_mb", g.Max(c => P(c[7])) },
                            { "processes_max", g.Max(c => P(c[8])) }, { "crashes", (double)g.Count(c => c[13].StartsWith("crash", StringComparison.Ordinal)) }, { "left_processes_behind", (double)g.Count(c => c[13].Contains("+left")) }, { "ai_service_fails", g.Sum(c => P(c[12])) }, { "energy_wh_estimated", Math.Round(g.Sum(c => P(c[14])), 1) } }).ToList();
                        var rows = l.OrderByDescending(c => c[0], StringComparer.Ordinal).Take(40).Select(c => (object)string.Join(" | ", c[0].Replace('T', ' '), c[1].Replace('T', ' '), c[2], c[3] + " min", c[4] + "% cpu", c[6] + " MB", c[13])).ToList();
                        var events = Ledger.Events(DateTime.Now.AddDays(-days)).Where(e => e.Kind == "agents" && (agent == "" || e.Text.IndexOf(agent, StringComparison.OrdinalIgnoreCase) >= 0)).OrderByDescending(e => e.T).Take(30).Select(e => (object)(e.T.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " " + e.Text)).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "agents", per }, { "sessions", rows }, { "events", events }, { "note", l.Count == 0 ? "No agent sessions kept for that time yet." : "ended: normal, crash (Windows recorded an application error), running, +left (it left 3 or more processes running)." } }));
                    }
                case "ai_cost":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Memory.Num(a, "days", 30))); var d = Days.Since(DateTime.Today.AddDays(-(days - 1)));
                        var byDay = d.GroupBy(t => t.Item1).OrderBy(g => g.Key).Select(g => (object)new Dictionary<string, object> { { "day", g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, { "agent_hours", Math.Round(g.Sum(t => t.Item3.Minutes) / 60, 2) }, { "energy_wh_estimated", Math.Round(g.Sum(t => t.Item3.Wh), 1) }, { "tokens_in", g.Sum(t => t.Item3.TokIn) }, { "tokens_out", g.Sum(t => t.Item3.TokOut) }, { "tokens_cached", g.Sum(t => t.Item3.TokCached) } }).ToList();
                        double wh = d.Sum(t => t.Item3.Wh), plans = AiCost.PerDay() * days, power = AiCost.PowerCost(wh);
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "per_day", byDay }, { "plans", AiCost.Plans().Select(p => (object)(p.Name + " " + p.Month.ToString("0.##", CultureInfo.InvariantCulture) + " a month")).ToList() }, { "plans_cost_for_these_days", Math.Round(plans, 2) },
                            { "power_cost", double.IsNaN(power) ? (object)"power price not set" : Math.Round(power, 2) }, { "currency", CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol }, { "counting_tokens", Cfg.AiTokens },
                            { "note", "Power is estimated from how busy each agent kept the processor and the graphics card (real watts only where NVIDIA's nvidia-smi reports them). Tokens come from Claude Code's and Codex's own logs on this PC, numbers only, with Count tokens on." } }));
                    }
                case "can_i_start": return CanIStart(Memory.Str(a, "work"), Memory.Num(a, "size_gb", double.NaN), Memory.Num(a, "workers", double.NaN), m);
                case "activity": return Tuple.Create(true, Json.Write(Activity(m)));
                case "snapshot":
                    {
                        var s = Measure(m); string id;
                        lock (snaps) { id = "s" + (++snapN).ToString(CultureInfo.InvariantCulture); snaps[id] = s; foreach (var old in snaps.Where(x => (DateTime.Now - x.Value.At).TotalHours > 24).Select(x => x.Key).ToList()) snaps.Remove(old); while (snaps.Count > 20) snaps.Remove(snaps.OrderBy(x => x.Value.At).First().Key); }
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "id", id }, { "taken", s.At.ToString("HH:mm:ss", CultureInfo.InvariantCulture) }, { "measures", s.V.ToDictionary(x => x.Key, x => R(x.Value, 1)) }, { "note", "Do your work, then ask verify with this id (kept 24 hours, the last 20)." } }));
                    }
                case "verify":
                    {
                        string id = Memory.Str(a, "id"); Snap0 before; lock (snaps) snaps.TryGetValue(id, out before);
                        if (before == null) return Tuple.Create(false, "No snapshot " + id + " (kept 24 hours, the last 20). Take one with snapshot first.");
                        return Tuple.Create(true, Json.Write(Verify(before, Measure(m))));
                    }
            }
            return Tuple.Create(false, "Unknown: " + tool);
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
            string advice = states.Contains("gaming") || states.Contains("in_a_call") ? "light_work_only" : states.Contains("market_hours") ? "keep_the_network_light" : states.Contains("on_battery") ? "postpone_heavy_work" : idle >= 600 ? "good_time_for_heavy_work" : "normal";
            return new Dictionary<string, object> { { "states", states }, { "idle_minutes", Math.Round(idle / 60, 1) }, { "advice", advice }, { "note", "market_hours only when a broker is set in Markets. Idle is the time since the last mouse or key - which key is never read." } };
        }

        // ---------- can I start X now? rules on today's numbers, with the numbers
        internal static Tuple<bool, string> CanIStart(string work, double sizeGb, double workers, Monitor m)
        {
            var kinds = new[] { "coding_agent", "local_model", "build", "tests", "download", "heavy" };
            if (!kinds.Contains(work)) return Tuple.Create(false, "work is one of: " + string.Join(", ", kinds) + ". Give size_gb for local_model and download, workers for tests.");
            var nw = Agents.Current; var act = Activity(m); var states = (List<object>)act["states"];
            var ms = new Native.MEMORYSTATUSEX(); double ramFree = double.NaN, ramTotal = double.NaN; try { if (Native.GlobalMemoryStatusEx(ms)) { ramFree = ms.ullAvailPhys / 1073741824.0; ramTotal = ms.ullTotalPhys / 1073741824.0; } } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            double cpu = m != null ? m.Cpu.Last : double.NaN; int cores = Environment.ProcessorCount;
            var card = AppTrack.GpuCard(); double vramFree = !double.IsNaN(card[0]) && !double.IsNaN(card[1]) ? (card[1] - card[0]) / 1024 : double.NaN;
            double diskFree = double.NaN; try { var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); diskFree = new DriveInfo(root).AvailableFreeSpace / 1073741824.0; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var snap = m != null ? m.Latest : null; double net = snap != null ? snap.Ping : double.NaN, loss = snap != null ? snap.LossPct : double.NaN; bool offline = snap != null && snap.Offline;
            string verdict = "ready"; var why = new List<object>(); int recheck = 0; double reduceTo = double.NaN;
            Action<string, string, int> Say = (v, reason, again) => { int rank = Array.IndexOf(new[] { "ready", "reduce", "wait", "no" }, v); if (rank > Array.IndexOf(new[] { "ready", "reduce", "wait", "no" }, verdict)) verdict = v; why.Add(reason); if (again > recheck) recheck = again; };
            bool userBusy = states.Contains("gaming") || states.Contains("in_a_call");
            switch (work)
            {
                case "coding_agent":
                    if (!double.IsNaN(ramFree) && ramFree < 1.5) Say("wait", "only " + ramFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB of memory free (an agent needs about 0.5-1.5 GB)", 120);
                    if (!double.IsNaN(cpu) && cpu > 85) Say("wait", "the CPU is " + Math.Round(cpu) + "% busy", 60);
                    if (offline) Say("wait", "this PC is offline - a cloud agent can't reach its service", 60);
                    break;
                case "local_model":
                    {
                        double need = double.IsNaN(sizeGb) ? double.NaN : sizeGb * 1.15 + 0.5;
                        if (double.IsNaN(need)) Say("reduce", "give size_gb (the model file's size) for a real answer", 0);
                        else if (!double.IsNaN(vramFree) && need <= vramFree) why.Add("fits the graphics card: needs about " + need.ToString("0.0", CultureInfo.InvariantCulture) + " GB, " + vramFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB free");
                        else if (need <= (double.IsNaN(vramFree) ? 0 : vramFree) + (double.IsNaN(ramFree) ? 0 : ramFree - 2)) Say("reduce", "runs only partly on the graphics card (slower): needs about " + need.ToString("0.0", CultureInfo.InvariantCulture) + " GB, the card has " + (double.IsNaN(vramFree) ? "an unknown amount" : vramFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB") + " free - a smaller or more compressed model would fit", 0);
                        else Say("no", "needs about " + need.ToString("0.0", CultureInfo.InvariantCulture) + " GB - more than the card's and the memory's free space together", 300);
                        if (userBusy) Say("wait", "the user is " + string.Join(" and ", states.Where(s => (string)s == "gaming" || (string)s == "in_a_call")) + " - loading a model takes the graphics card from them", 300);
                        break;
                    }
                case "build":
                case "heavy":
                    if (userBusy) Say("wait", "the user is " + string.Join(" and ", states.Where(s => (string)s == "gaming" || (string)s == "in_a_call")), 300);
                    if (!double.IsNaN(cpu) && cpu > 60) Say("reduce", "the CPU is already " + Math.Round(cpu) + "% busy - run builds one at a time", 120);
                    if (!double.IsNaN(ramFree) && ramFree < 3) Say("wait", "only " + ramFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB of memory free", 120);
                    if (states.Contains("on_battery")) Say("wait", "on battery", 600);
                    if (!double.IsNaN(diskFree) && diskFree < 5) Say("no", "only " + diskFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB free on the system drive", 600);
                    break;
                case "tests":
                    {
                        double want = double.IsNaN(workers) ? cores : workers;
                        double byCpu = Math.Max(1, Math.Floor(cores * (1 - (double.IsNaN(cpu) ? 0 : cpu) / 100) * (userBusy ? 0.25 : 0.75))), byRam = double.IsNaN(ramFree) ? want : Math.Max(1, Math.Floor((ramFree - 2) / 0.5));
                        double ok = Math.Min(byCpu, byRam);
                        if (want > ok) { reduceTo = ok; Say("reduce", "about " + ok + " workers fit now (" + cores + " cores, CPU " + (double.IsNaN(cpu) ? "?" : Math.Round(cpu).ToString(CultureInfo.InvariantCulture)) + "% busy, " + (double.IsNaN(ramFree) ? "?" : ramFree.ToString("0.0", CultureInfo.InvariantCulture)) + " GB free, ~0.5 GB each)" + (userBusy ? ", fewer while the user is busy" : ""), 120); }
                        break;
                    }
                case "download":
                    if (offline) Say("wait", "this PC is offline", 60);
                    if (!double.IsNaN(loss) && loss >= 5) Say("wait", "the line is losing " + loss.ToString("0", CultureInfo.InvariantCulture) + "% of its checks", 120);
                    if (userBusy || states.Contains("market_hours")) Say("wait", "the user is " + string.Join(" and ", states.Where(s => (string)s == "gaming" || (string)s == "in_a_call" || (string)s == "market_hours")) + " - a big download takes the line from them", 600);
                    if (!double.IsNaN(sizeGb) && !double.IsNaN(diskFree) && sizeGb + 2 > diskFree) Say("no", "needs " + sizeGb + " GB, " + diskFree.ToString("0.0", CultureInfo.InvariantCulture) + " GB free on the system drive", 0);
                    break;
            }
            if (why.Count == 0) why.Add("nothing in the way right now");
            var d = new Dictionary<string, object> { { "work", work }, { "verdict", verdict }, { "why", why }, { "recheck_seconds", (double)recheck },
                { "measured", new Dictionary<string, object> { { "cpu_pct", R(cpu, 0) }, { "cores", (double)cores }, { "memory_free_gb", R(ramFree, 1) }, { "memory_total_gb", R(ramTotal, 1) }, { "gpu_memory_free_gb", R(vramFree, 1) }, { "disk_free_gb", R(diskFree, 1) }, { "internet_ms", R(net, 0) }, { "internet_lost_pct", R(loss, 1) }, { "agents_running", (double)nw.List.Count }, { "user", act["states"] } } },
                { "confidence", verdict == "ready" && why.Count == 1 ? "high" : "medium" }, { "note", "Rules on the numbers above, not a prediction. Ask again after recheck_seconds when it says wait." } };
            if (!double.IsNaN(reduceTo)) d["workers"] = reduceTo;
            return Tuple.Create(true, Json.Write(d));
        }

        // ---------- before and after
        sealed class Snap0 { public DateTime At; public Dictionary<string, double> V = new Dictionary<string, double>(); }
        static readonly Dictionary<string, Snap0> snaps = new Dictionary<string, Snap0>(); static int snapN;
        // the same measures each time; lower is better for all but the free ones
        static readonly HashSet<string> Higher = new HashSet<string> { "memory_free_gb", "disk_free_gb", "gpu_memory_free_gb" };
        static Snap0 Measure(Monitor m)
        {
            var s = new Snap0 { At = DateTime.Now }; var snap = m != null ? m.Latest : null;
            s.V["cpu_pct"] = m != null ? m.Cpu.Last : double.NaN;
            var ms = new Native.MEMORYSTATUSEX(); try { if (Native.GlobalMemoryStatusEx(ms)) { s.V["memory_used_pct"] = 100.0 * (ms.ullTotalPhys - ms.ullAvailPhys) / Math.Max(1, ms.ullTotalPhys); s.V["memory_free_gb"] = ms.ullAvailPhys / 1073741824.0; } } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try { var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); s.V["disk_free_gb"] = new DriveInfo(root).AvailableFreeSpace / 1073741824.0; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var card = AppTrack.GpuCard(); if (!double.IsNaN(card[0]) && !double.IsNaN(card[1])) s.V["gpu_memory_free_gb"] = (card[1] - card[0]) / 1024;
            if (snap != null) { s.V["internet_ms"] = snap.Ping; s.V["internet_lost_pct"] = snap.LossPct; s.V["router_ms"] = snap.GwMs; s.V["dns_ms"] = snap.DnsMs; }
            return s;
        }
        static Dictionary<string, object> Verify(Snap0 a, Snap0 b) { return Verify(a.V, b.V, a.At, b.At); }
        // per measure: better, worse or same (a change smaller than its noise is "same"); overall: improved / degraded / unchanged / mixed / inconclusive
        internal static Dictionary<string, object> Verify(Dictionary<string, double> a, Dictionary<string, double> b, DateTime at0, DateTime at1)
        {
            var rows = new List<object>(); int better = 0, worse = 0, known = 0;
            foreach (var k in a.Keys)
            {
                double x, y; if (!b.TryGetValue(k, out y)) continue; x = a[k]; if (double.IsNaN(x) || double.IsNaN(y)) { rows.Add(new Dictionary<string, object> { { "measure", k }, { "before", R(x, 1) }, { "after", R(y, 1) }, { "result", "not measured" } }); continue; }
                known++;
                double noise = k.EndsWith("_pct", StringComparison.Ordinal) ? 5 : k.EndsWith("_ms", StringComparison.Ordinal) ? Math.Max(5, Math.Abs(x) * 0.2) : Math.Max(0.2, Math.Abs(x) * 0.03);
                double d = y - x; string r = Math.Abs(d) < noise ? "same" : (Higher.Contains(k) ? d > 0 : d < 0) ? "better" : "worse";
                if (r == "better") better++; if (r == "worse") worse++;
                rows.Add(new Dictionary<string, object> { { "measure", k }, { "before", R(x, 1) }, { "after", R(y, 1) }, { "result", r } });
            }
            string verdict = known == 0 ? "inconclusive" : better > 0 && worse == 0 ? "improved" : worse > 0 && better == 0 ? "degraded" : better > 0 && worse > 0 ? "mixed" : "unchanged";
            return new Dictionary<string, object> { { "verdict", verdict }, { "before_at", at0.ToString("HH:mm:ss", CultureInfo.InvariantCulture) }, { "after_at", at1.ToString("HH:mm:ss", CultureInfo.InvariantCulture) }, { "measures", rows },
                { "note", "A change smaller than the usual wobble counts as same. Other things may have changed meanwhile - see differences for what else happened." } };
        }

        // ---------- readiness: compact / standard / evidence, and what changed since the caller's last ask
        static Dictionary<string, object> lastAsk; static readonly object lk = new object();
        internal static Dictionary<string, object> Shape(Dictionary<string, object> full, string mode)
        {
            Dictionary<string, object> outD;
            if (mode == "evidence") outD = full;
            else if (mode == "standard") outD = full.Where(x => x.Key != "evidence").ToDictionary(x => x.Key, x => x.Value);
            else outD = full.Where(x => new[] { "verdict", "user_busy", "cpu_pct", "memory_pct", "gpu_memory_free_mb", "agents_running", "open_incident", "advice" }.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value);
            lock (lk)
            {
                if (lastAsk != null)
                {
                    var changed = full.Where(x => x.Key != "evidence" && x.Key != "changed_since_last_ask" && (!lastAsk.ContainsKey(x.Key) || Json.Write(new Dictionary<string, object> { { "v", lastAsk[x.Key] } }) != Json.Write(new Dictionary<string, object> { { "v", x.Value } }))).Select(x => (object)x.Key).ToList();
                    outD["changed_since_last_ask"] = changed;
                }
                lastAsk = full;
            }
            return outD;
        }
    }
}
