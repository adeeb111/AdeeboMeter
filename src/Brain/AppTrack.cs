// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "build what we can do for gamers for historic data" - no FPS, that needs admin): each program's sessions.
    //   - a session: from the first minute a program is busy (10% CPU or 300 MB) or is a game, a call app or an AI app, to the
    //     minute it is gone. One line when it ends: how long, CPU, memory at the start / highest / end, its version
    //   - games, calls (Teams, Zoom, Discord...) and AI apps (Ollama, LM Studio...) also get the line while they ran: internet
    //     time and its spikes, loss, router time, the weakest Wi-Fi, roams, CPU flat out, GPU memory, the busiest other programs
    //   - a new version of a program is a change ("Chrome updated: 120 -> 121"), so before / after can be compared
    //   - memory that keeps climbing for 2 hours or more is noted once (minor) - a leak, or just a long session
    //   - Ollama's loaded models (and how much GPU memory they hold) only when "Look at Ollama" is on - it asks 127.0.0.1 only
    // Read from the process list AdeeboMeter already keeps (every 15 s or more); no admin, nothing opened but the exe's version.
    // sessions-yyyy-MM.csv in the ledger folder; kept as long as Settings > History & data says for programs (6 months by default).
    static class AppTrack
    {
        sealed class S
        {
            public string Name = "", Kind = "", Ver = "", Net = "", Models = ""; public DateTime Start, Last; public int Min, GrowMin, Pid;
            public double CpuSum, CpuMax, MemStart = double.NaN, MemMax, MemEnd, GpuMax; public bool Noted;
            public double NetSum, NetMax, GwSum; public int NetN, GwN, Probes, Lost, Spikes, CpuHot, SigMin = 101, Roams; public string Bssid = "";
            public readonly Dictionary<string, int> Bg = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }
        static readonly object k = new object(); static readonly Dictionary<string, S> open = new Dictionary<string, S>(StringComparer.OrdinalIgnoreCase);
        static volatile bool quality;   /* a game, call or AI app is open: the per-second line is followed */
        internal static bool Testing; internal static readonly List<string> TestLines = new List<string>();
        public const string Header = "start,end,program,kind,version,minutes,cpu_avg_pct,cpu_max_pct,memory_start_mb,memory_max_mb,memory_end_mb,memory_kept_growing,internet_ms_avg,internet_ms_max,internet_lost_pct,lag_spikes,cpu_flat_out_sec,router_ms_avg,wifi_weakest_pct,wifi_roams,gpu_memory_max_mb,busiest_others,models,network";
        static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Idle", "System", "Registry", "Memory Compression", "svchost", "csrss", "dwm", "lsass", "smss", "wininit", "services", "fontdrvhost", "audiodg", "WmiPrvSE", "conhost", "SearchIndexer", "_Total" };
        static readonly HashSet<string> Calls = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Teams", "ms-teams", "Zoom", "Discord", "CiscoCollabHost", "Webex", "webexmta", "Skype", "slack-huddle", "GoToMeeting", "RingCentral" };
        static readonly HashSet<string> Ai = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ollama", "ollama app", "ollama_llama_server", "LM Studio", "lms", "llama-server", "koboldcpp", "Jan", "claude", "ChatGPT", "LocalAI", "text-generation-webui", "vllm", "AnythingLLM", "GPT4All", "openclaw" };
        public static string KindOf(string name)
        {
            if (Calls.Contains(name)) return "call";
            if (Ai.Contains(name)) return "ai";
            try { foreach (var g in Games.All) if (g.Exes.Any(e => string.Equals(e, name, StringComparison.OrdinalIgnoreCase))) return "game"; }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return "";
        }

        // once a minute (Brain.Flush): who is running, who started, who ended
        public static void Minute(Monitor m)
        {
            if (m == null || !Cfg.History || Report.Active || Cfg.AppsSec == 0) return;
            List<AppStat> apps; string net = Brain.NetLabel ?? ""; lock (m.L) apps = m.Apps;
            if (apps == null || apps.Count == 0) return;
            Minute(apps, DateTime.Now, net, GpuByPid(apps), m);
        }
        internal static void Minute(List<AppStat> apps, DateTime now, string net, Dictionary<int, double> gpu, Monitor m)
        {
            var ended = new List<S>(); var started = new List<S>();
            lock (k)
            {
                var here = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var busy = apps.Where(a => a != null && !string.IsNullOrEmpty(a.Name) && !Skip.Contains(a.Name)).ToList();
                foreach (var a in busy)
                {
                    here.Add(a.Name); S s; double mb = a.Mem / 1048576.0, cpu = double.IsNaN(a.Cpu) ? 0 : a.Cpu;
                    if (!open.TryGetValue(a.Name, out s))
                    {
                        string kind = KindOf(a.Name); if (kind == "call") kind = "";   /* Teams is open all day: a call is its own session (below) */
                        if (kind == "" && cpu < 10 && mb < 300) continue;
                        if (open.Count >= 30) continue;   /* bounded: 30 programs followed at once */
                        s = new S { Name = a.Name, Kind = kind, Start = now, Pid = a.Pid, Net = net }; open[a.Name] = s; started.Add(s);
                    }
                    s.Last = now; s.Min++; s.CpuSum += cpu; s.CpuMax = Math.Max(s.CpuMax, cpu);
                    if (double.IsNaN(s.MemStart)) s.MemStart = mb;
                    if (mb > s.MemMax + 1) { if (s.Min > 1) s.GrowMin++; s.MemMax = mb; }
                    s.MemEnd = mb;
                    double gm; if (gpu != null && gpu.TryGetValue(a.Pid, out gm)) s.GpuMax = Math.Max(s.GpuMax, gm);
                    if (s.Kind != "") foreach (var o in busy.Where(x => !string.Equals(x.Name, a.Name, StringComparison.OrdinalIgnoreCase) && x.Name != "AdeeboMeter" && x.Cpu >= 5).OrderByDescending(x => x.Cpu).Take(3)) { int c; s.Bg.TryGetValue(o.Name, out c); if (s.Bg.Count < 20 || c > 0) s.Bg[o.Name] = c + 1; }
                    if (!s.Noted && s.Min >= 120 && s.Min % 60 == 0 && Growing(s)) { s.Noted = true; ended.Add(Copy(s, true)); }   /* noted while it runs: Chrome may never close */
                }
                foreach (var name in open.Keys.Where(x => !here.Contains(x)).ToList()) { ended.Add(open[name]); open.Remove(name); }
                if (call != null)
                {
                    var ca = busy.FirstOrDefault(x => string.Equals(x.Name, call.Name, StringComparison.OrdinalIgnoreCase)); call.Min++; call.Last = now;
                    if (ca != null) { double cc = double.IsNaN(ca.Cpu) ? 0 : ca.Cpu; call.CpuSum += cc; call.CpuMax = Math.Max(call.CpuMax, cc); double mb = ca.Mem / 1048576.0; if (double.IsNaN(call.MemStart)) call.MemStart = mb; call.MemMax = Math.Max(call.MemMax, mb); call.MemEnd = mb; }
                    foreach (var o in busy.Where(x => !string.Equals(x.Name, call.Name, StringComparison.OrdinalIgnoreCase) && x.Name != "AdeeboMeter" && x.Cpu >= 5).OrderByDescending(x => x.Cpu).Take(3)) { int c; call.Bg.TryGetValue(o.Name, out c); if (call.Bg.Count < 20 || c > 0) call.Bg[o.Name] = c + 1; }
                }
                quality = open.Values.Any(x => x.Kind != "");
            }
            foreach (var s in started) Version(s);
            if (Cfg.AiLook && m != null && started.Concat(Open()).Any(x => x.Kind == "ai")) Models();
            foreach (var s in ended)
            {
                if (s.Pid == -1) { Note(s); continue; }   /* the "still growing" copy */
                if (s.Min < 2 && s.Kind == "") continue;   /* a blip */
                Write(s, now);
                if (!s.Noted && Growing(s)) Note(s);
            }
        }
        static IEnumerable<S> Open() { lock (k) return open.Values.ToList(); }
        static string CallApp() { var c = open.Keys.FirstOrDefault(x => Calls.Contains(x)); return c ?? "call"; }   /* under k */
        static S Copy(S s, bool note) { return new S { Name = s.Name, Pid = -1, Min = s.Min, MemStart = s.MemStart, MemEnd = s.MemEnd, MemMax = s.MemMax }; }
        static bool Growing(S s) { return s.Min >= 120 && !double.IsNaN(s.MemStart) && s.MemEnd >= s.MemStart * 1.8 && s.MemEnd - s.MemStart >= 400 && s.GrowMin >= s.Min * 0.4; }
        static void Note(S s)
        {
            string t = s.Name + " kept growing: " + s.MemStart.ToString("0", CultureInfo.InvariantCulture) + " MB -> " + s.MemEnd.ToString("0", CultureInfo.InvariantCulture) + " MB over " + (s.Min / 60.0).ToString("0.#", CultureInfo.InvariantCulture) + " h (a leak, or a long session - restarting it gives the memory back)";
            if (Testing) { TestLines.Add("NOTE " + t); return; }
            try { Notes.Log("apps", 1, t, "", "changes"); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }

        // every second (Brain): the line while a game, call or AI app is open
        static S call;   /* a call going on (the call watch says so): its own session, whatever app it is in */
        public static void Second(Monitor m, double gw, double net, bool newProbe, int sig, double cpu)
        {
            bool inCall = false; string bssid = ""; if (m != null) lock (m.L) { inCall = m.CallLikely; bssid = m.Bssid ?? ""; }
            if (!quality && !inCall && call == null) return;
            S done = null;
            lock (k)
            {
                if (inCall && call == null && Cfg.History && !Report.Active) call = new S { Name = CallApp(), Kind = "call", Start = DateTime.Now, Net = Brain.NetLabel ?? "" };
                if (!inCall && call != null) { done = call; call = null; }
            }
            if (done != null && (DateTime.Now - done.Start).TotalMinutes >= 1) { done.Min = Math.Max(done.Min, (int)Math.Round((DateTime.Now - done.Start).TotalMinutes)); Write(done, DateTime.Now); }
            lock (k)
                foreach (var s in open.Values.Concat(call != null ? new[] { call } : new S[0]))
                {
                    if (s.Kind == "") continue;
                    if (!double.IsNaN(gw)) { s.GwSum += gw; s.GwN++; }
                    if (newProbe)
                    {
                        s.Probes++;
                        if (double.IsNaN(net)) { s.Lost++; s.Spikes++; }
                        else { double avg = s.NetN > 10 ? s.NetSum / s.NetN : double.NaN; if (!double.IsNaN(avg) && net > Math.Max(80, avg * 2.5)) s.Spikes++; s.NetSum += net; s.NetN++; s.NetMax = Math.Max(s.NetMax, net); }
                    }
                    if (sig >= 0) s.SigMin = Math.Min(s.SigMin, sig);
                    if (bssid != "") { if (s.Bssid != "" && s.Bssid != bssid) s.Roams++; s.Bssid = bssid; }
                    if (!double.IsNaN(cpu) && cpu >= 95) s.CpuHot++;
                }
        }

        // ---------- the version of the exe, and "updated" when it moved
        static void Version(S s)
        {
            if (Testing) return;
            try
            {
                string path = Native.ExePath(s.Pid); if (path == "" || !File.Exists(path)) return;
                var vi = FileVersionInfo.GetVersionInfo(path); string v = (vi.ProductVersion ?? vi.FileVersion ?? "").Trim(); if (v.Length > 40) v = v.Substring(0, 40);
                v = v.Replace(',', '.'); if (v == "") return; s.Ver = v;
                /* 21 Dec PC test: two programs called claude.exe (Claude desktop 2.1.x, Claude Code 19.x) took turns in one row -
                   "claude updated: 19.39161.4 -> 2.1.353.0". The product and company in the exe tell them apart */
                string prod = ((vi.CompanyName ?? "").Trim() + "/" + (vi.ProductName ?? "").Trim()).Replace(',', ' '); if (prod.Length > 80) prod = prod.Substring(0, 80);
                var known = Store.Read("app-versions.txt", 3000);
                Func<string[], bool> same = r => r.Length >= 3 && string.Equals(r[0], s.Name, StringComparison.OrdinalIgnoreCase) && (r.Length < 4 || string.Equals(r[3], prod, StringComparison.Ordinal));
                var row = known.FirstOrDefault(same);
                if (row != null && row[1] == v && row.Length >= 4) return;
                if (row != null && row[1] != v && row.Length >= 4) Notes.Log("change", 0, s.Name + " updated: " + row[1] + " -> " + v, "", "changes");   /* a row from before 21 Dec has no product: it's learnt again, quietly */
                known.RemoveAll(r => same(r));
                known.Add(new[] { s.Name, v, DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), prod });
                Store.Write("app-versions.txt", known.Skip(Math.Max(0, known.Count - 2000)));
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }

        // ---------- GPU memory per program (Windows' own counter, no admin) - read only while a game or AI app is open
        static DateTime gpuAt = DateTime.MinValue; static Dictionary<int, double> gpuLast;
        static Dictionary<int, double> GpuByPid(List<AppStat> apps)
        {
            if (!quality && !apps.Any(a => a != null && a.Name != null && (Ai.Contains(a.Name) || KindOf(a.Name) == "game"))) return null;
            if ((DateTime.UtcNow - gpuAt).TotalSeconds < 55) return gpuLast; gpuAt = DateTime.UtcNow;
            gpuLast = GpuNow(); return gpuLast;
        }
        // pid -> dedicated GPU memory in MB; null when Windows has no such counter (older Windows, no GPU, Mono)
        public static Dictionary<int, double> GpuNow()
        {
            try
            {
                if (!PerformanceCounterCategory.Exists("GPU Process Memory")) return null;
                var d = new Dictionary<int, double>(); var data = new PerformanceCounterCategory("GPU Process Memory").ReadCategory()["Dedicated Usage"]; if (data == null) return null;
                foreach (InstanceData x in data.Values)
                {
                    var n = x.InstanceName ?? ""; if (!n.StartsWith("pid_", StringComparison.Ordinal)) continue; int us = n.IndexOf('_', 4); int pid;
                    if (us < 0 || !int.TryParse(n.Substring(4, us - 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out pid)) continue;
                    double v; d.TryGetValue(pid, out v); d[pid] = v + x.RawValue / 1048576.0;
                }
                return d;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
        }
        // the whole card: MB in use and the card's size (the driver writes it in the registry, readable without admin); NaN = not known
        public static double[] GpuCard()
        {
            double used = double.NaN, total = double.NaN;
            try
            {
                if (PerformanceCounterCategory.Exists("GPU Adapter Memory"))
                {
                    var data = new PerformanceCounterCategory("GPU Adapter Memory").ReadCategory()["Dedicated Usage"];
                    if (data != null) { double best = 0; foreach (InstanceData x in data.Values) best = Math.Max(best, x.RawValue / 1048576.0); used = best; }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            try
            {
                using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    if (cls != null)
                        foreach (var sub in cls.GetSubKeyNames().Where(n => n.Length == 4 && n.All(char.IsDigit)))
                            try { using (var dk = cls.OpenSubKey(sub)) { var q = dk == null ? null : dk.GetValue("HardwareInformation.qwMemorySize"); if (q is long) total = Math.Max(double.IsNaN(total) ? 0 : total, (long)q / 1048576.0); else if (q is byte[] && ((byte[])q).Length >= 8) total = Math.Max(double.IsNaN(total) ? 0 : total, BitConverter.ToInt64((byte[])q, 0) / 1048576.0); } }
                            catch (System.Security.SecurityException) { }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return new[] { used, total };
        }

        // ---------- Ollama (only with "Look at Ollama" on): the models loaded, and their GPU memory - 127.0.0.1 only
        static DateTime modelsAt = DateTime.MinValue; public static volatile string ModelsNow = "";
        static void Models()
        {
            if ((DateTime.UtcNow - modelsAt).TotalSeconds < 55) return; modelsAt = DateTime.UtcNow;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                string said = "";
                try
                {
                    var j = Json.Parse(HttpSmall.Get("http://127.0.0.1:11434/api/ps", 64)) as Dictionary<string, object>; object ms;
                    if (j != null && j.TryGetValue("models", out ms) && ms is List<object>)
                        said = string.Join(" ", ((List<object>)ms).OfType<Dictionary<string, object>>().Take(6).Select(x => { object n, v; x.TryGetValue("name", out n); x.TryGetValue("size_vram", out v); double mb = v is double ? (double)v / 1048576 : 0; return ((n as string) ?? "?").Replace(',', ' ').Replace(' ', '_') + (mb > 0 ? "(" + mb.ToString("0", CultureInfo.InvariantCulture) + "MB_GPU)" : ""); }));
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; said = ""; }
                ModelsNow = said;
                if (said != "") lock (k) foreach (var s in open.Values.Where(x => x.Kind == "ai")) foreach (var w in said.Split(' ')) if (s.Models.Split(' ').All(x => x != w) && s.Models.Length < 300) s.Models = (s.Models + " " + w).Trim();
            });
        }

        // ---------- the files
        static string FileOf(DateTime t) { return Path.Combine(Ledger.Dir, "sessions-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        static string F(double v, string f) { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }
        static string Line(S s, DateTime end)
        {
            bool q = s.Kind != ""; string bg = string.Join(" ", s.Bg.OrderByDescending(x => x.Value).Take(3).Select(x => x.Key.Replace(' ', '_')));
            var c = new[] { s.Start.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), end.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), s.Name, s.Kind, s.Ver, s.Min.ToString(CultureInfo.InvariantCulture),
                F(s.CpuSum / Math.Max(1, s.Min), "0.#"), F(s.CpuMax, "0.#"), F(s.MemStart, "0"), F(s.MemMax, "0"), F(s.MemEnd, "0"), Growing(s) ? "1" : "0",
                q && s.NetN > 0 ? F(s.NetSum / s.NetN, "0.#") : "", q && s.NetN > 0 ? F(s.NetMax, "0") : "", q && s.Probes > 0 ? F(100.0 * s.Lost / s.Probes, "0.#") : "", q ? s.Spikes.ToString(CultureInfo.InvariantCulture) : "", q ? s.CpuHot.ToString(CultureInfo.InvariantCulture) : "",
                q && s.GwN > 0 ? F(s.GwSum / s.GwN, "0.#") : "", q && s.SigMin <= 100 ? s.SigMin.ToString(CultureInfo.InvariantCulture) : "", q ? s.Roams.ToString(CultureInfo.InvariantCulture) : "", s.GpuMax > 0 ? F(s.GpuMax, "0") : "", bg, s.Models, s.Net };
            return string.Join(",", c.Select(x => (x ?? "").Replace(',', ' ').Replace('\r', ' ').Replace('\n', ' ')));
        }
        static void Write(S s, DateTime end)
        {
            string line = Line(s, end);
            if (Testing) { TestLines.Add(line); return; }
            try { Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(FileOf(s.Start), line + "\r\n"); } catch (IOException e) { Program.Log("sessions: " + e.Message); }
        }
        // on quit: the open sessions end now (the next start begins new ones)
        public static void Flush() { List<S> l; lock (k) { l = open.Values.ToList(); if (call != null) l.Add(call); call = null; open.Clear(); quality = false; } var now = DateTime.Now; foreach (var s in l) if (s.Min >= 2 || s.Kind != "") Write(s, now); }
        internal static void ResetForTest() { lock (k) { open.Clear(); call = null; quality = false; } TestLines.Clear(); }
        public static List<string[]> Read(DateTime from, string app, string kind)
        {
            var r = new List<string[]>();
            try
            {
                if (Directory.Exists(Ledger.Dir))
                    foreach (var f in Directory.GetFiles(Ledger.Dir, "sessions-????-??.csv").OrderBy(x => x, StringComparer.Ordinal))
                        foreach (var s in File.ReadLines(f))
                        {
                            var c = s.Split(','); if (c.Length < 24) continue; DateTime t;
                            if (!DateTime.TryParseExact(c[1], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || t < from) continue;
                            if (app != "" && c[2].IndexOf(app, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            if (kind != "" && c[3] != kind) continue;
                            r.Add(c); if (r.Count >= 20000) return r;
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("sessions read: " + e.Message); }
            lock (k) foreach (var s in open.Values.Concat(call != null ? new[] { call } : new S[0])) if ((app == "" || s.Name.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0) && (kind == "" || s.Kind == kind)) { var c = Line(s, DateTime.Now).Split(','); c[1] = "running"; r.Add(c); }
            return r;
        }
        // what is open right now that says the user is busy: a game in front, a call
        // 21 Dec (Flow's triggers): what is open now - {program, kind}; a call is {its app, "call"}
        public static List<string[]> OpenNow() { lock (k) { var l = open.Values.Select(s => new[] { s.Name, s.Kind, s.Spikes.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList(); if (call != null) l.Add(new[] { call.Name, "call", call.Spikes.ToString(System.Globalization.CultureInfo.InvariantCulture) }); return l;   /* {program, kind, lag spikes so far} */ } }
        public static int OpenCount() { lock (k) return open.Count + (call != null ? 1 : 0); }   /* sessions running now - written only when they end */
        public static string Busy() { lock (k) { var g = open.Values.FirstOrDefault(x => x.Kind == "game"); if (g != null) return "playing " + g.Name; return call != null ? "in a call (" + call.Name + ")" : ""; } }
    }
}
