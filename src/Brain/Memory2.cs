// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec: the program, storage, site and hardware records, asked by an assistant or typed in the Terminal (am sessions ...).
    // Read-only; the same rules as Memory.cs.
    static class Memory2
    {
        public static readonly string[] Tools = { "sessions", "app_compare", "storage_growth", "sites", "devices_and_drivers", "readiness", "security_events", "privacy_log", "privacy", "world_snapshot", "away_summary", "app_passport" };
        static double P(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        static object R(double v, int d) { return double.IsNaN(v) ? (object)"" : Math.Round(v, d); }
        static double Avg(IEnumerable<double> l) { var x = l.Where(v => !double.IsNaN(v)).ToList(); return x.Count == 0 ? double.NaN : x.Average(); }
        // columns of a session line (AppTrack.Header)
        const int Start = 0, End = 1, App = 2, Kind = 3, Ver = 4, Min = 5, Cpu = 6, CpuMax = 7, MemS = 8, MemMax = 9, MemE = 10, Grow = 11, Net = 12, NetMax = 13, Loss = 14, Spikes = 15, Hot = 16, Gw = 17, Sig = 18, Roams = 19, Gpu = 20, Bg = 21, Models = 22, Network = 23;

        public static Tuple<bool, string> Answer(string tool, Dictionary<string, object> a, Monitor m)
        {
            switch (tool)
            {
                // 21 Dec (My Security): what the security watchers and the older watchers wrote to History, read-only
                case "security_events":
                    {
                        double hours = Math.Max(1, Math.Min(24 * 90, Memory.Num(a, "hours", 24)));
                        var l = SecWatch.Changes(DateTime.Now.AddHours(-hours));
                        var rows = l.Take(200).Select(e => (object)new Dictionary<string, object> { { "time", e.T.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "kind", e.Kind }, { "level", e.Lv == 2 ? "problem" : e.Lv == 1 ? "worth a look" : "info" }, { "text", e.Text } }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "hours", hours }, { "changes", rows }, { "count", (double)l.Count }, { "watching", SecWatch.Watching }, { "watched", "new apps online, apps waiting for connections, start-up items, proxy, hosts file, DNS server, camera and microphone, big uploads" }, { "note", !Cfg.History ? "History is off - nothing is kept." : !Cfg.SecWatch ? "Watch my security is off (Settings > History & data)." : Cfg.Paused ? "Recording is paused, so anything since then is missing." : l.Count > 200 ? "The newest 200 of " + l.Count + "." : "" } }));
                    }
                case "app_passport":
                    {
                        string name = Memory.Word(a, "app"); if (name == "") return Tuple.Create(false, "Give app: part of an installed app's name or its program, e.g. app=Teams.");
                        var apps = AppPassport.Installed(); var found = AppPassport.Find(apps, name);
                        if (found == null) return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "found", false }, { "note", "No installed app called \"" + name + "\"." }, { "close", apps.Where(x => x.Name.IndexOf(name.Length > 3 ? name.Substring(0, 3) : name, StringComparison.OrdinalIgnoreCase) >= 0).Take(5).Select(x => (object)x.Name).ToList() } }));
                        var bp = AppPassport.Build(found, m); var pj = AppPassport.Json(bp); int pd = AppNet.DayOf(DateTime.Now); pj["online"] = AppNet.Apps().Where(z => AppPassport.Mine(bp, z.Name)).Select(z => (object)PrivacyNow.App(z, pd)).ToList();   /* 1 Jan 2027: the page's Online record */
                        return Tuple.Create(true, Json.Write(pj));
                    }
                case "away_summary":
                    {
                        var s = Away.Last; var d = new Dictionary<string, object>(); var home = NightNow.Tell(DateTime.UtcNow); if (home != null) d["at_home"] = home;   /* what the always-on machines of My Machines saw (1 Jan 2027) */
                        if (s == null) { d["note"] = "No time away in the last 12 hours (2 hours or more without the keyboard or mouse, or asleep)."; return Tuple.Create(true, Json.Write(d)); }
                        d["from"] = s.From.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); d["to"] = s.To.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                        d["minutes_away"] = (double)s.Minutes; d["minutes_watched"] = (double)s.Watched; d["downloaded_mb"] = Math.Round(s.DownMb); d["uploaded_mb"] = Math.Round(s.UpMb);
                        d["updates"] = (double)s.Updates; d["apps_online_first_time"] = (double)s.NewApps; d["new_startup_items"] = (double)s.Startup; d["dropouts"] = (double)s.Drops; d["security_lines"] = (double)s.Security;
                        d["note"] = s.Watched < s.Minutes - 5 ? "Only part of the time was watched - the PC slept or AdeeboMeter was closed for the rest." : "";
                        return Tuple.Create(true, Json.Write(d));
                    }
                case "privacy_log":
                    {
                        int days = (int)Math.Max(1, Math.Min(90, Memory.Num(a, "days", 7)));
                        var l = SecWatch.Sessions(DateTime.Today.AddDays(-days + 1)); var now = DateTime.Now;
                        var rows = l.Select(s => (object)new Dictionary<string, object> { { "what", s.Sense == "webcam" ? "camera" : "microphone" }, { "app", s.App }, { "start", s.Start.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "end", s.Open ? "in use now" : s.Stop.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "minutes", Math.Round(((s.Open ? now : s.Stop) - s.Start).TotalMinutes, 1) } }).Reverse().Take(300).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "uses", rows }, { "watching", SecWatch.Watching }, { "note", !Cfg.SecWatch || !Cfg.History ? "Each use is kept only with Watch my security and History on." : Cfg.Paused ? "Recording is paused, so uses since then are missing." : "From Windows' own record of each use, kept 90 days on this PC." } }));
                    }
                case "privacy": return Tuple.Create(true, Json.Write(PrivacyNow.Read(DateTime.Now, Memory.Str(a, "site"))));
                case "world_snapshot":
                    {
                        bool refresh = a != null && a.ContainsKey("refresh") && a["refresh"] is bool && (bool)a["refresh"]; string said = "";
                        if (refresh) said = WorldThreats.Refresh();
                        var s = WorldThreats.Last(); string cc = WorldOutages.MyCountry();
                        Func<List<WorldThreats.Share>, List<object>> top = l => l.Take(10).Select(x => (object)new Dictionary<string, object> { { "country", x.Name != "" ? x.Name : x.Cc }, { "code", x.Cc }, { "pct", Math.Round(x.Pct, 2) }, { "pct_week_before", R(x.Prev, 2) } }).ToList();
                        var d = new Dictionary<string, object>();
                        d["taken"] = s == null ? "" : s.Fetched.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                        d["period"] = "the last 7 days, compared with the 7 before (Cloudflare Radar, web attacks)";
                        if (s != null && !s.NotSetUp) { d["aimed_at"] = top(s.Target); d["comes_from"] = top(s.Origin); var me = WorldThreats.Of(s.Target, cc); var mo = WorldThreats.Of(s.Origin, cc); d["your_country"] = new Dictionary<string, object> { { "code", cc }, { "aimed_here_pct", me == null ? (object)"" : Math.Round(me.Pct, 2) }, { "aimed_here_rank", me == null ? (object)"" : (double)me.Rank }, { "comes_from_here_pct", mo == null ? (object)"" : Math.Round(mo.Pct, 2) } }; }
                        DateTime at; var kev = PcSecure.Load(out at);
                        if (kev.Count > 0) d["flaws_this_week"] = WorldThreats.Flaws(kev, PcSecure.Installed(), DateTime.Now, 7).Take(20).Select(f => (object)new Dictionary<string, object> { { "cve", f.Cve }, { "name", f.Name }, { "product", f.Product }, { "added", f.Added.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, { "on_this_pc", f.State == 3 ? (object)false : f.App }, { "updated_since", f.State == 0 } }).ToList();
                        d["note"] = said != "" ? said : s == null ? (WorldThreats.Allowed ? "No snapshot yet - ask again with refresh=true." : "World threat snapshot is off (Settings > Privacy & online lookups).") : s.NotSetUp ? "The attack figures aren't set up on the Live service yet." : "\"Comes from\" is where the attacking machine sits, not who is behind it.";
                        return Tuple.Create(said == "" || s != null, Json.Write(d));
                    }
                case "sessions":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Memory.Num(a, "days", 7))); string app = Memory.Word(a, "app"), kind = Memory.Word(a, "kind");
                        if (kind != "" && kind != "game" && kind != "call" && kind != "ai") return Tuple.Create(false, "kind is game, call or ai.");
                        var l = AppTrack.Read(DateTime.Now.AddDays(-days), app, kind);
                        var per = l.GroupBy(c => c[App], StringComparer.OrdinalIgnoreCase).Select(g => Summary(g.Key, g.ToList())).OrderByDescending(d => (double)d["hours"]).Take(25).Cast<object>().ToList();
                        var rows = (app != "" || kind != "" ? l : l.Where(c => c[Kind] != "" || c[Grow] == "1")).OrderByDescending(c => c[Start], StringComparer.Ordinal).Take(60).Select(c => (object)Row(c)).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "days", (double)days }, { "programs", per }, { "sessions", rows },
                            { "note", l.Count == 0 ? "No sessions kept for that yet. A program is followed from a minute it is busy (10% CPU or 300 MB), or always when it is a game, an AI app or a call." : "end = running: still open. lag_spikes: internet checks lost or over 2.5x the session's own average. No FPS - it needs admin." } }));
                    }
                case "app_compare":
                    {
                        string app = Memory.Word(a, "app"), other = Memory.Word(a, "other"); int days = (int)Math.Max(7, Math.Min(365, Memory.Num(a, "days", 90)));
                        if (app == "") return Tuple.Create(false, "Give the app.");
                        var l = AppTrack.Read(DateTime.Now.AddDays(-days), app, "");
                        if (other != "")
                        {
                            var o = AppTrack.Read(DateTime.Now.AddDays(-days), other, "");
                            return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "a", l.Count == 0 ? (object)"no sessions" : Summary(app, l) }, { "b", o.Count == 0 ? (object)"no sessions" : Summary(other, o) } }));
                        }
                        var vers = l.Where(c => c[Ver] != "").OrderBy(c => c[Start], StringComparer.Ordinal).Select(c => c[Ver]).Distinct().ToList();
                        if (vers.Count < 2) return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "all", l.Count == 0 ? (object)"no sessions" : Summary(app, l) }, { "note", "Only one version seen in " + days + " days - nothing to compare before and after." } }));
                        string now = vers[vers.Count - 1], before = vers[vers.Count - 2];
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "before", Summary(app + " " + before, l.Where(c => c[Ver] == before).ToList()) }, { "after", Summary(app + " " + now, l.Where(c => c[Ver] == now).ToList()) },
                            { "note", "Sessions of the version before the last update against the newest. Other things changed too (drivers, Windows, the network) - see differences." } }));
                    }
                case "storage_growth":
                    {
                        string drive = Memory.Word(a, "drive").TrimEnd('\\', '/', ':'); if (drive == "") drive = "c"; if (drive.Length != 1 || drive[0] < 'a' || drive[0] > 'z') return Tuple.Create(false, "drive is one letter, e.g. drive=C.");
                        bool there = true; try { there = System.IO.Directory.Exists(drive + ":\\"); } catch (Exception e) { if (e is OutOfMemoryException) throw; } int months = (int)Math.Max(1, Math.Min(12, Memory.Num(a, "months", 6)));
                        List<long[]> used; var g = FolderGrowth.Read(drive, DateTime.Today.AddMonths(-months), out used);
                        Func<long, object> Gb = b => Math.Round(b / 1073741824.0, 2);
                        Func<FolderGrowth.G, object> F = x => new Dictionary<string, object> { { "folder", x.Path }, { "gb_then", Gb(x.First) }, { "gb_now", Gb(x.Last) }, { "gb_grew", Gb(x.Delta) }, { "walks", (double)x.Points }, { "walks_it_grew", (double)x.Rises } };
                        var d = new Dictionary<string, object> { { "drive", drive.ToUpperInvariant() + ":" }, { "months", (double)months }, { "walks", (double)used.Count } };
                        if (used.Count > 0) { d["used_gb_first"] = Gb(used.OrderBy(x => x[0]).First()[1]); d["used_gb_now"] = Gb(used.OrderBy(x => x[0]).Last()[1]); }
                        // a folder whose growth is mostly one folder inside it is left out (that one says it better)
                        var grew = g.Where(x => x.Delta >= (200L << 20)).ToList(); grew = grew.Where(x => !grew.Any(o => o != x && o.Path.StartsWith(x.Path.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && o.Delta >= x.Delta * 0.7)).ToList();
                        d["grew_most"] = grew.OrderByDescending(x => x.Delta).Take(15).Select(F).ToList();
                        d["grew_steadily"] = g.Where(x => x.Points >= 4 && x.Rises >= (x.Points - 1) * 0.7 && x.Delta >= (100L << 20)).OrderByDescending(x => x.Delta).Take(10).Select(F).ToList();
                        d["cache_came_back"] = g.Where(x => x.Regrew).OrderByDescending(x => x.Last).Take(10).Select(F).ToList();
                        d["note"] = !there ? "This PC has no drive " + drive.ToUpperInvariant() + ": now." : used.Count < 2 ? "Fewer than two drive checks kept in that time - the weekly drive check (My storage) adds one a week." : "From the weekly drive check's 300 biggest folders. A folder can drop off the list when smaller ones grow past it.";
                        return Tuple.Create(true, Json.Write(d));
                    }
                case "sites":
                    {
                        int days = (int)Math.Max(1, Math.Min(365, Memory.Num(a, "days", 7))); var l = SiteHist.Read(DateTime.Now.AddDays(-days), Memory.Word(a, "site"));
                        var per = l.GroupBy(c => c[1], StringComparer.OrdinalIgnoreCase).Select(g =>
                        {
                            var ok = g.Where(c => c[2] == "1").ToList();
                            Func<int, object> Mid = col => { var v = ok.Select(c => P(c[col])).Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList(); return v.Count == 0 ? (object)"" : Math.Round(Ring.Middle(v.ToArray())); };   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
                            return (object)new Dictionary<string, object> { { "site", g.Key }, { "checks", (double)g.Count() }, { "worked_pct", Math.Round(100.0 * ok.Count / g.Count(), 1) }, { "lookup_ms", Mid(3) }, { "connect_ms", Mid(4) }, { "tls_ms", Mid(5) },
                                { "cert_days_left", g.Last()[6] }, { "failures", g.Where(c => c[2] != "1").Reverse().Take(20).Select(c => (object)(c[0].Replace('T', ' ') + " " + c[8] + (c[9] != "" ? " (on " + c[9] + ")" : ""))).ToList() } };
                        }).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "sites", per }, { "note", !Cfg.SiteHist ? "Pinned sites' history is off (Settings > History & data)." : l.Count == 0 ? "Nothing kept yet - pinned destinations are checked every 10 minutes." : "Times are the middle value of the checks that worked." } }));
                    }
                case "devices_and_drivers":
                    {
                        var now = HwEvents.Now();
                        Func<string, List<object>> K = k => now.Where(r => r.Length >= 3 && r[0] == k).Select(r => (object)(r[1] + " - " + r[2])).ToList();
                        return Tuple.Create(true, Json.Write(new Dictionary<string, object> { { "usb", K("usb") }, { "screens", K("screen") }, { "drivers", K("driver") }, { "note", now.Count == 0 ? "Not read yet - read once a day with the daily checks." : "As read at the last daily check. What changed is in differences." } }));
                    }
                case "readiness":
                    {
                        var d = new Dictionary<string, object>(); string busy = AppTrack.Busy(); d["user_busy"] = busy == "" ? (object)false : busy;
                        if (m != null) { d["cpu_pct"] = R(m.Cpu.Last, 0); d["memory_pct"] = R(m.Mem.Last, 0); }
                        var gpu = AppTrack.GpuCard(); d["gpu_memory_used_mb"] = R(gpu[0], 0); d["gpu_memory_total_mb"] = R(gpu[1], 0);
                        if (!double.IsNaN(gpu[0]) && !double.IsNaN(gpu[1])) d["gpu_memory_free_mb"] = Math.Round(Math.Max(0, gpu[1] - gpu[0]));
                        d["ollama_models"] = Cfg.AiLook ? (object)AppTrack.ModelsNow : "Look at Ollama is off";
                        var open = Ledger.OpenNow(); d["open_incident"] = open == null ? (object)false : open.Title;
                        string detail, why = AgentDoor.Ready(m != null ? m.Cpu.Last : double.NaN, m != null ? m.Mem.Last : double.NaN, gpu[0], gpu[1], out detail);   /* the same rule as the AI page's pill */
                        string say = why == "user" ? "The user is " + detail + " - wait, or keep it light." : why == "gpu" ? "The graphics card's memory is almost full - a local model now would spill onto the CPU." : why == "memory" ? "The PC's memory is almost full - a heavy job now would slow everything down." : why == "cpu" ? "The CPU is busy - a heavy job now would slow the user down." : why == "incident" ? "Something is wrong right now (" + detail + ") - a heavy job may be blamed for it, or make it worse." : m == null || double.IsNaN(m.Cpu.Last) ? "Nothing known in the way, but the CPU hasn't been read yet." : "Looks free.";
                        d["verdict"] = say;
                        var act = AgentDoor.Activity(m); d["advice"] = why == "" || (string)act["advice"] != "good_time_for_heavy_work" && (string)act["advice"] != "normal" ? act["advice"] : "postpone_heavy_work";   /* 22 Dec: "the CPU is busy" came with good_time_for_heavy_work (nobody at the PC) */ if ((m == null || double.IsNaN(m.Cpu.Last)) && (string)d["advice"] == "good_time_for_heavy_work") d["advice"] = "normal";   /* no go-ahead on a processor nobody read */ d["user"] = act["states"]; d["agents_running"] = (double)Agents.Current.List.Count;
                        d["evidence"] = new Dictionary<string, object> { { "agents", Agents.Current.List.Select(x => (object)(x.Name + " " + x.Status + " " + Math.Round(x.Cpu) + "% cpu " + Math.Round(x.MemMb) + " MB")).ToList() }, { "idle_minutes", act["idle_minutes"] }, { "models_fit", AgentLab.Models().Select(x => (object)(x.Name + ": " + x.Fit)).ToList() } };
                        string mode = Memory.Word(a, "mode"); if (mode != "standard" && mode != "evidence") mode = "compact";
                        return Tuple.Create(true, Json.Write(AgentDoor.Shape(d, mode, Memory.Word(a, "cursor"))));
                    }
            }
            return Tuple.Create(false, "Unknown: " + tool);
        }
        static Dictionary<string, object> Row(string[] c)
        {
            var d = new Dictionary<string, object> { { "program", c[App] }, { "start", c[Start].Replace('T', ' ') }, { "end", c[End].Replace('T', ' ') }, { "minutes", R(P(c[Min]), 0) }, { "cpu_avg_pct", R(P(c[Cpu]), 1) }, { "memory_start_mb", R(P(c[MemS]), 0) }, { "memory_max_mb", R(P(c[MemMax]), 0) }, { "memory_end_mb", R(P(c[MemE]), 0) } };
            if (c[Kind] != "") { d["kind"] = c[Kind]; d["internet_ms_avg"] = R(P(c[Net]), 1); d["internet_ms_max"] = R(P(c[NetMax]), 0); d["internet_lost_pct"] = R(P(c[Loss]), 1); d["lag_spikes"] = R(P(c[Spikes]), 0); d["cpu_flat_out_sec"] = R(P(c[Hot]), 0); d["router_ms_avg"] = R(P(c[Gw]), 1); d["wifi_weakest_pct"] = R(P(c[Sig]), 0); d["wifi_roams"] = R(P(c[Roams]), 0); d["busiest_others"] = c[Bg].Replace('_', ' '); }
            if (c[Ver] != "") d["version"] = c[Ver]; if (c[Grow] == "1") d["memory_kept_growing"] = true; if (c[Gpu] != "") d["gpu_memory_max_mb"] = R(P(c[Gpu]), 0); if (c[Models] != "") d["models"] = c[Models].Replace('_', ' '); if (c[Network] != "") d["network"] = c[Network];
            return d;
        }
        static Dictionary<string, object> Summary(string name, List<string[]> l)
        {
            double hours = l.Sum(c => { double v = P(c[Min]); return double.IsNaN(v) ? 0 : v; }) / 60;
            var d = new Dictionary<string, object> { { "program", name }, { "sessions", (double)l.Count }, { "hours", Math.Round(hours, 1) }, { "cpu_avg_pct", R(Avg(l.Select(c => P(c[Cpu]))), 1) }, { "memory_max_mb_typical", R(Avg(l.Select(c => P(c[MemMax]))), 0) }, { "sessions_memory_kept_growing", (double)l.Count(c => c[Grow] == "1") } };
            var q = l.Where(c => c[Kind] != "").ToList();
            if (q.Count > 0)
            {
                double qh = Math.Max(1.0 / 60, q.Sum(c => { double v = P(c[Min]); return double.IsNaN(v) ? 0 : v; }) / 60);
                d["internet_ms_avg"] = R(Avg(q.Select(c => P(c[Net]))), 1); d["internet_lost_pct_avg"] = R(Avg(q.Select(c => P(c[Loss]))), 2);
                d["lag_spikes_per_hour"] = Math.Round(q.Sum(c => { double v = P(c[Spikes]); return double.IsNaN(v) ? 0 : v; }) / qh, 1);
                d["wifi_roams"] = q.Sum(c => { double v = P(c[Roams]); return double.IsNaN(v) ? 0 : v; });
                var bg = q.SelectMany(c => c[Bg].Split(' ')).Where(x => x != "").GroupBy(x => x, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).Take(5).Select(g => (object)(g.Key.Replace('_', ' ') + " (" + g.Count() + (g.Count() == 1 ? " session)" : " sessions)"))).ToList();
                if (bg.Count > 0) d["busy_alongside"] = bg;
                var nets = q.Where(c => c[Network] != "").GroupBy(c => c[Network]).Select(g => (object)new Dictionary<string, object> { { "network", g.Key }, { "sessions", (double)g.Count() }, { "internet_ms_avg", R(Avg(g.Select(c => P(c[Net]))), 1) }, { "lag_spikes", g.Sum(c => { double v = P(c[Spikes]); return double.IsNaN(v) ? 0 : v; }) } }).ToList();
                if (nets.Count > 1) d["by_network"] = nets;
            }
            return d;
        }
    }
}
