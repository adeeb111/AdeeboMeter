// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb, the AI agent view: "yes build it"): the agents on this PC - Claude Code, Codex, OpenClaw, Ollama, Project ONE...
    // - each found by its program (or, for node and python, by its command line) and grouped with every process it started.
    // Per agent: CPU, memory, GPU memory and how busy the graphics card is for it, processes, disk writes, connections, and for
    // the cloud ones the AI service's handshake time. Sessions go to agents-yyyy-MM.csv (kept as long as program records); a
    // crash (Windows' own Application Error record), a crash loop, many more processes than usual, processes left behind after
    // it exits, a local model talking to the internet for the first time, and the graphics card's memory nearly full go to History
    // as minor - never a pop-up. Power is an estimate (≈): CPU share x the processor's usual power, GPU busy x the card's - real
    // watts only where NVIDIA's own nvidia-smi says so. No admin, nothing read from what the agents send or say.
    // Read every 60 s while an agent runs (5 s while its page is open); nothing at all on a PC without one.
    static class Agents
    {
        public sealed class Def { public string Name = "", Icon = "", Api = ""; public bool Local; public string[] Exes = new string[0], Cmd = new string[0]; public string PathHas = "", PathNot = ""; }
        public static readonly Def[] Defs = {
            new Def { Name = "Claude Code", Icon = "shell", Api = "api.anthropic.com", Exes = new[] { "claude" }, PathNot = "AnthropicClaude", Cmd = new[] { "@anthropic-ai/claude-code", "claude-code" } },
            new Def { Name = "Claude app", Icon = "app", Api = "api.anthropic.com", Exes = new[] { "claude" }, PathHas = "AnthropicClaude" },
            new Def { Name = "Codex", Icon = "shell", Api = "chatgpt.com", Exes = new[] { "codex" }, Cmd = new[] { "@openai/codex" } },
            new Def { Name = "Gemini CLI", Icon = "shell", Api = "generativelanguage.googleapis.com", Cmd = new[] { "@google/gemini-cli", "gemini-cli" } },
            new Def { Name = "OpenClaw", Icon = "devices", Exes = new[] { "openclaw" }, Cmd = new[] { "openclaw" } },
            new Def { Name = "Project ONE", Icon = "layout", Cmd = new[] { "projectone", "project_one", "project-one" } },
            new Def { Name = "Aider", Icon = "shell", Cmd = new[] { "aider" } },
            new Def { Name = "Ollama", Icon = "ai", Local = true, Exes = new[] { "ollama", "ollama app", "ollama_llama_server" } },
            new Def { Name = "LM Studio", Icon = "ai", Local = true, Exes = new[] { "LM Studio", "lms", "llmster" } },
            new Def { Name = "Jan", Icon = "ai", Local = true, Exes = new[] { "Jan" } },
            new Def { Name = "GPT4All", Icon = "ai", Local = true, Exes = new[] { "chat", "GPT4All" }, PathHas = "gpt4all" },
            new Def { Name = "llama.cpp", Icon = "ai", Local = true, Exes = new[] { "llama-server", "llama-cli" } },
            new Def { Name = "ChatGPT app", Icon = "app", Api = "chatgpt.com", Exes = new[] { "ChatGPT" } } };
        static readonly HashSet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "node", "python", "pythonw", "python3", "bun", "deno", "uv", "py" };

        // one running agent, as last read
        public sealed class A
        {
            public string Name = "", Icon = "", Status = "", Models = ""; public bool Local; public DateTime Since; public int Procs; public double Cpu, MemMb, GpuMb, GpuPct, WriteMb, ApiMs = double.NaN, OnCpuPct = double.NaN;
            public int Conns, External, ApiFails; public List<string> Problems = new List<string>();
        }
        public sealed class Now { public DateTime At; public List<A> List = new List<A>(); public double CpuAll = double.NaN, MemPct = double.NaN, RamMb, AgentsCpu, AgentsMemMb, GpuUsedMb = double.NaN, GpuTotalMb = double.NaN, AgentsGpuMb, GpuPctAll = double.NaN; public double Watts = double.NaN; public bool WattsMeasured; public double GpuTempC = double.NaN, GpuWatts = double.NaN, GpuBusyNv = double.NaN; }   /* the last three: NVIDIA's own nvidia-smi, where there is one */
        static volatile Now now = new Now(); public static Now Current { get { return now; } }
        public static long Ver;
        internal static bool Testing;

        // ---------- the process list -> agents (pure: the self-test feeds it)
        public sealed class Proc { public int Pid, Parent; public string Name = "", Path = "", Cmd = ""; }
        internal static Dictionary<string, List<int>> Group(List<Proc> procs)
        {
            var by = procs.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
            var owner = new Dictionary<int, string>();
            foreach (var p in procs) { var d = Match(p); if (d != null) owner[p.Pid] = d.Name; }
            // a process belongs to the nearest agent above it (Claude Code's bash, git and node; Ollama's runners)
            var kids = procs.GroupBy(p => p.Parent).ToDictionary(g => g.Key, g => g.ToList());
            var r = new Dictionary<string, List<int>>();
            foreach (var p in procs.Where(x => owner.ContainsKey(x.Pid)))
            {
                string name = owner[p.Pid]; Proc par; string po;
                if (by.TryGetValue(p.Parent, out par) && owner.TryGetValue(par.Pid, out po) && po == name && p.Parent != p.Pid) continue;   /* not a root: its parent is the same agent */
                List<int> l; if (!r.TryGetValue(name, out l)) r[name] = l = new List<int>();
                var stack = new Stack<int>(); stack.Push(p.Pid); var seen = new HashSet<int>();
                while (stack.Count > 0 && l.Count < 400)
                {
                    int x = stack.Pop(); if (!seen.Add(x)) continue; if (!l.Contains(x)) l.Add(x);
                    List<Proc> ks; if (kids.TryGetValue(x, out ks)) foreach (var k2 in ks) { string ko; if (k2.Pid != x && (!owner.TryGetValue(k2.Pid, out ko) || ko == name)) stack.Push(k2.Pid); }   /* another agent started inside it stays its own */
                }
            }
            return r;
        }
        internal static Def Match(Proc p)
        {
            string n = (p.Name ?? "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p.Name.Substring(0, p.Name.Length - 4) : (p.Name ?? "");
            foreach (var d in Defs)
            {
                if (d.PathHas != "" && (p.Path ?? "").IndexOf(d.PathHas, StringComparison.OrdinalIgnoreCase) < 0 && !(d.Name == "GPT4All" && string.Equals(n, "GPT4All", StringComparison.OrdinalIgnoreCase))) { if (d.Exes.Any(e => string.Equals(e, n, StringComparison.OrdinalIgnoreCase))) continue; }
                if (d.PathNot != "" && (p.Path ?? "").IndexOf(d.PathNot, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (d.Exes.Any(e => string.Equals(e, n, StringComparison.OrdinalIgnoreCase))) return d;
                if (Hosts.Contains(n) && d.Cmd.Length > 0 && d.Cmd.Any(c => (p.Cmd ?? "").IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0)) return d;
            }
            return null;
        }

        // ---------- reading
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PE32 { public int dwSize, cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID; public int th32ModuleID, cntThreads, th32ParentProcessID, pcPriClassBase, dwFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(int flags, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snap, ref PE32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snap, ref PE32 e);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [StructLayout(LayoutKind.Sequential)] struct PMC { public uint cb, PageFaultCount; public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage; }
        [DllImport("psapi.dll", SetLastError = true)] static extern bool GetProcessMemoryInfo(IntPtr h, out PMC c, uint size);
        static List<Proc> Snapshot()
        {
            var l = new List<Proc>(); IntPtr h = CreateToolhelp32Snapshot(2, 0); if (h == IntPtr.Zero || h == new IntPtr(-1)) return l;
            try { var e = new PE32 { dwSize = Marshal.SizeOf(typeof(PE32)) }; if (Process32FirstW(h, ref e)) do { l.Add(new Proc { Pid = e.th32ProcessID, Parent = e.th32ParentProcessID, Name = e.szExeFile ?? "" }); } while (Process32NextW(h, ref e) && l.Count < 50000); }
            finally { Native.CloseHandle(h); }
            return l;
        }
        static readonly Dictionary<int, string> cmdOf = new Dictionary<int, string>(), pathOf = new Dictionary<int, string>();
        static string CmdLine(int pid)
        {
            string c; if (cmdOf.TryGetValue(pid, out c)) return c; c = "";
            try { HwSpecs.Wmi(@"\\.\root\cimv2", "SELECT CommandLine FROM Win32_Process WHERE ProcessId = " + pid.ToString(CultureInfo.InvariantCulture), o => { c = HwSpecs.S(o["CommandLine"]); }); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (c.Length > 600) c = c.Substring(0, 600);   /* only to recognise the agent - never kept, never shown */
            cmdOf[pid] = c; return c;
        }
        static string PathOf(int pid) { string p; if (pathOf.TryGetValue(pid, out p)) return p; try { p = Native.ExePath(pid); } catch (Exception e) { if (e is OutOfMemoryException) throw; p = ""; } pathOf[pid] = p; return p; }
        sealed class Last { public long Cpu100ns; public ulong Write; public DateTime At; }
        static readonly Dictionary<int, Last> last = new Dictionary<int, Last>();
        static readonly object k = new object(); static volatile bool busy; static DateTime next = DateTime.MinValue; public static volatile bool PageOpen;
        static GpuEngine gpuEng = new GpuEngine();

        // the window's second tick: every 60 s while an agent runs (5 s with the page open)
        public static void Tick(Monitor m)
        {
            if (busy || Report.Active || DateTime.UtcNow < next) return;
            next = DateTime.UtcNow.AddSeconds(PageOpen ? 5 : 60); busy = true;
            Task.Factory.StartNew(() =>
            {
                try { Read(m); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("agents: " + e.Message); }
                finally { busy = false; }
            });
        }
        static readonly Dictionary<string, S> open = new Dictionary<string, S>();
        sealed class S { public DateTime Start, Last; public int Samples, ProcsMax, RootPid; public double CpuSum, CpuMax, MemMax, GpuMax, WriteMb, ApiSum, Wh; public int ApiN, ApiFails, ConnsMax; public HashSet<int> Pids = new HashSet<int>(); public string Net = ""; }
        static void Read(Monitor m)
        {
            var procs = Snapshot();
            // cheap first: no known program and no node/python - nothing more to do
            bool any = procs.Any(p => { string n = p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p.Name.Substring(0, p.Name.Length - 4) : p.Name; return Hosts.Contains(n) || Defs.Any(d => d.Exes.Any(e => string.Equals(e, n, StringComparison.OrdinalIgnoreCase))); });
            var t = DateTime.Now; var nw = new Now { At = t };
            if (any)
            {
                var alive = new HashSet<int>(procs.Select(p => p.Pid));
                lock (k) { foreach (var dead in cmdOf.Keys.Where(x => !alive.Contains(x)).ToList()) cmdOf.Remove(dead); foreach (var dead in pathOf.Keys.Where(x => !alive.Contains(x)).ToList()) pathOf.Remove(dead); foreach (var dead in last.Keys.Where(x => !alive.Contains(x)).ToList()) last.Remove(dead); }
                foreach (var p in procs)
                {
                    string n = p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p.Name.Substring(0, p.Name.Length - 4) : p.Name;
                    if (Hosts.Contains(n)) p.Cmd = CmdLine(p.Pid);
                    if (Defs.Any(d => (d.PathHas != "" || d.PathNot != "") && d.Exes.Any(e => string.Equals(e, n, StringComparison.OrdinalIgnoreCase)))) p.Path = PathOf(p.Pid);
                }
                var groups = Group(procs);
                if (groups.Count > 0) Measure(groups, procs, nw, m, t);
            }
            Close(nw, t);
            now = nw; System.Threading.Interlocked.Increment(ref Ver);
        }
        static void Measure(Dictionary<string, List<int>> groups, List<Proc> procs, Now nw, Monitor m, DateTime t)
        {
            var gpuMem = AppTrack.GpuNow(); var gpuPct = gpuEng.Read(); var card = AppTrack.GpuCard(); nw.GpuUsedMb = card[0]; nw.GpuTotalMb = card[1];
            if (gpuPct != null) nw.GpuPctAll = Math.Min(100, gpuPct.Values.Sum());
            var ms = new Native.MEMORYSTATUSEX(); if (Native.GlobalMemoryStatusEx(ms)) { nw.RamMb = ms.ullTotalPhys / 1048576.0; nw.MemPct = 100.0 * (ms.ullTotalPhys - ms.ullAvailPhys) / Math.Max(1, ms.ullTotalPhys); }
            if (m != null) nw.CpuAll = m.Cpu.Last;
            List<Conn> conns = null; try { conns = Tables.Tcp(false, new Dictionary<int, string>()); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            int cores = Math.Max(1, Environment.ProcessorCount); var names = procs.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First().Name);
            foreach (var g in groups)
            {
                var def = Defs.First(d => d.Name == g.Key); var a = new A { Name = def.Name, Icon = def.Icon, Local = def.Local, Procs = g.Value.Count };
                foreach (int pid in g.Value)
                {
                    IntPtr h = Native.OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) continue;
                    try
                    {
                        long c0, e0, kt, ut; Last l;
                        if (GetProcessTimes(h, out c0, out e0, out kt, out ut))
                            lock (k)
                            {
                                if (last.TryGetValue(pid, out l) && (t - l.At).TotalSeconds > 0.5) a.Cpu += Math.Max(0, (kt + ut - l.Cpu100ns) / 1e7 / (t - l.At).TotalSeconds / cores * 100);
                                if (l == null) last[pid] = l = new Last(); l.Cpu100ns = kt + ut;
                                var io = ProcIo.Of(pid); if (io != null) { if (l.Write > 0 && io[1] >= l.Write) a.WriteMb += (io[1] - l.Write) / 1048576.0; l.Write = io[1]; }
                                l.At = t;
                            }
                        PMC pm; if (GetProcessMemoryInfo(h, out pm, (uint)Marshal.SizeOf(typeof(PMC)))) a.MemMb += (ulong)pm.PrivateUsage / 1048576.0;
                    }
                    finally { Native.CloseHandle(h); }
                    double gm; if (gpuMem != null && gpuMem.TryGetValue(pid, out gm)) a.GpuMb += gm;
                    double gp; if (gpuPct != null && gpuPct.TryGetValue(pid, out gp)) a.GpuPct += gp;
                }
                a.Cpu = Math.Min(100, a.Cpu); a.GpuPct = Math.Min(100, a.GpuPct);
                if (conns != null)
                {
                    var mine = conns.Where(c => g.Value.Contains(c.Pid) && c.State == "ESTABLISHED").ToList(); a.Conns = mine.Count;
                    var ext = mine.Where(c => { IPAddress ip; return IPAddress.TryParse(c.RemoteIp ?? "", out ip) && !IPAddress.IsLoopback(ip) && !IspReport.Private(ip); }).ToList(); a.External = ext.Count;
                    if (def.Local) foreach (var c in ext) NewAddress(def.Name, c.RemoteIp);
                }
                bool active = a.Cpu >= 2 || a.GpuPct >= 10 || a.WriteMb >= 5;
                a.Status = def.Local ? (a.GpuPct >= 10 || a.Cpu >= 15 ? "generating" : "idle") : active ? "working" : "idle";
                if (def.Local && def.Name == "Ollama") { a.Models = AppTrack.ModelsNow; a.OnCpuPct = AgentLab.OnCpu(); }
                nw.List.Add(a); nw.AgentsCpu += a.Cpu; nw.AgentsMemMb += a.MemMb; nw.AgentsGpuMb += a.GpuMb;
                Track(def, a, g.Value, t);
            }
            Power(nw);
            Health(nw);
            nw.List = nw.List.OrderByDescending(x => x.Status != "idle").ThenByDescending(x => x.Cpu + x.GpuPct).ToList();
        }
        // ---------- power (≈): the processor's share and the graphics card's share, each times its usual power
        static double cpuW = double.NaN, gpuW = double.NaN; static DateTime smiAt = DateTime.MinValue; static double smiW = double.NaN, smiT = double.NaN, smiU = double.NaN; static string smi;
        static void Power(Now nw)
        {
            if (double.IsNaN(cpuW)) { bool laptop = false; try { HwSpecs.Wmi(@"\\.\root\cimv2", "SELECT Name FROM Win32_Battery", o => { laptop = true; }); } catch (Exception e) { if (e is OutOfMemoryException) throw; } cpuW = laptop ? 35 : 105; gpuW = laptop ? 60 : 180; }
            if (smi == null) { smi = ""; foreach (var p in new[] { Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\nvidia-smi.exe"), Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\NVIDIA Corporation\NVSMI\nvidia-smi.exe") }) if (File.Exists(p)) { smi = p; break; } }
            double gw = double.NaN;
            if (smi != "" && (nw.AgentsGpuMb > 0 || PageOpen))   /* 21 Dec: also the card's temperature and how busy it is - once a minute, only while it matters */
            {
                if ((DateTime.UtcNow - smiAt).TotalSeconds >= 55) { smiAt = DateTime.UtcNow; Smi(); }
                gw = nw.AgentsGpuMb > 0 ? smiW : double.NaN; nw.WattsMeasured = !double.IsNaN(gw); nw.GpuWatts = smiW; nw.GpuTempC = smiT; nw.GpuBusyNv = smiU;
            }
            double share = Math.Max(0, Math.Min(100, nw.AgentsCpu)) / 100;
            double gpuShare = nw.List.Sum(a => a.GpuPct) / 100;
            nw.Watts = share * cpuW + (double.IsNaN(gw) ? Math.Min(1, gpuShare) * gpuW : gw * Math.Min(1, nw.GpuPctAll > 0 ? gpuShare * 100 / Math.Max(1, nw.GpuPctAll) : 1));
        }
        static void Smi()
        {
            smiW = smiT = smiU = double.NaN;
            try
            {
                var psi = new ProcessStartInfo(smi, "--query-gpu=power.draw,temperature.gpu,utilization.gpu --format=csv,noheader,nounits") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                using (var p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd(); if (!p.WaitForExit(3000)) { try { p.Kill(); } catch (InvalidOperationException) { } return; }
                    var c = o.Split('\n')[0].Split(','); double v;
                    if (c.Length >= 1 && double.TryParse(c[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) smiW = v;
                    if (c.Length >= 2 && double.TryParse(c[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) smiT = v;
                    if (c.Length >= 3 && double.TryParse(c[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) smiU = v;
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
        }
        // Wh per agent per sample: its CPU share x the processor's power + its GPU share x the card's, over the time since the last read
        static double WhOf(A a, double secs) { if (double.IsNaN(cpuW)) return 0; return (Math.Min(100, a.Cpu) / 100 * cpuW + Math.Min(100, a.GpuPct) / 100 * gpuW) * secs / 3600; }

        // ---------- sessions
        static void Track(Def def, A a, List<int> pids, DateTime t)
        {
            S s; bool fresh;
            lock (k) { fresh = !open.TryGetValue(def.Name, out s); if (fresh) open[def.Name] = s = new S { Start = t, Net = Brain.NetLabel ?? "" }; }
            double secs = fresh ? 0 : Math.Min(300, (t - s.Last).TotalSeconds);
            s.Last = t; s.Samples++; s.CpuSum += a.Cpu; s.CpuMax = Math.Max(s.CpuMax, a.Cpu); s.MemMax = Math.Max(s.MemMax, a.MemMb); s.GpuMax = Math.Max(s.GpuMax, a.GpuMb);
            s.WriteMb += a.WriteMb; s.ProcsMax = Math.Max(s.ProcsMax, a.Procs); s.ConnsMax = Math.Max(s.ConnsMax, a.Conns); s.Wh += WhOf(a, secs); s.RootPid = pids.Count > 0 ? pids[0] : 0;
            foreach (int p in pids) if (s.Pids.Count < 2000) s.Pids.Add(p);
            a.Since = s.Start;
            if (def.Api != "" && a.Status == "working") Api(def, s);
            a.ApiMs = s.ApiN > 0 ? s.ApiSum / s.ApiN : double.NaN; a.ApiFails = s.ApiFails;
            Days.Add(def.Name, secs / 60, WhOf(a, secs));
            // many more processes than this agent usually has
            int usual = Usual(def.Name); if (usual > 0 && a.Procs >= Math.Max(40, usual * 3)) Once(def.Name + "|procs|" + t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), def.Name + " started " + a.Procs + " processes (it usually has about " + usual + ")", 1);
        }
        static void Close(Now nw, DateTime t)
        {
            List<KeyValuePair<string, S>> gone;
            lock (k) { gone = open.Where(x => !nw.List.Any(a => a.Name == x.Key)).ToList(); foreach (var g in gone) open.Remove(g.Key); }
            foreach (var g in gone)
            {
                var s = g.Value; string ended = "normal";
                if (Crashed(g.Key, s.Last.AddMinutes(-2), t)) { ended = "crash"; Crash(g.Key, t); }
                // processes it started that are still running after it is gone (only ones that were its own - ids Windows reused are left out by name)
                int left = 0; try { var ps = Snapshot(); var by = ps.ToDictionary(p => p.Pid, p => p); foreach (int pid in s.Pids) if (pid != s.RootPid && by.ContainsKey(pid) && Match(by[pid]) == null && !by.ContainsKey(by[pid].Parent)) left++; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
                if (left >= 3) { ended += "+left"; Once(g.Key + "|left|" + t.ToString("yyyy-MM-ddTHH", CultureInfo.InvariantCulture), g.Key + " exited and left " + left + " of its processes running", 1); }
                if ((s.Last - s.Start).TotalMinutes < 1 && ended == "normal") continue;
                Write(g.Key, s, ended);
                Usual(g.Key, s.ProcsMax);
            }
        }
        static readonly Dictionary<string, int> usual = new Dictionary<string, int>();
        static int Usual(string agent) { lock (k) { int u; return usual.TryGetValue(agent, out u) ? u : 0; } }
        static void Usual(string agent, int procs) { lock (k) { int u; usual.TryGetValue(agent, out u); usual[agent] = u == 0 ? procs : (int)Math.Round(u * 0.8 + procs * 0.2); } }

        // ---------- crashes: Windows' own Application Error record for one of the agent's programs, near the time it went away
        static bool Crashed(string agent, DateTime from, DateTime to)
        {
            if (Testing) return false;
            var def = Defs.FirstOrDefault(d => d.Name == agent); if (def == null) return false;
            var exes = def.Exes.Concat(def.Cmd.Length > 0 ? new[] { "node", "python", "pythonw", "bun" } : new string[0]).Select(e => e.ToLowerInvariant() + ".exe").ToList();
            try
            {
                long ms = (long)Math.Max(60000, (DateTime.Now - from).TotalMilliseconds + 60000);
                string q = "*[System[(EventID=1000 or EventID=1002) and TimeCreated[timediff(@SystemTime) <= " + ms.ToString(CultureInfo.InvariantCulture) + "]]]";
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("Application", System.Diagnostics.Eventing.Reader.PathType.LogName, q)))
                    for (var ev = r.ReadEvent(); ev != null; ev = r.ReadEvent())
                        using (ev)
                        {
                            var p = ev.Properties; if (p == null || p.Count == 0) continue; string app = (p[0].Value as string ?? "").ToLowerInvariant();
                            if (exes.Contains(app)) return true;
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return false;
        }
        static readonly Dictionary<string, List<DateTime>> crashes = new Dictionary<string, List<DateTime>>();
        static void Crash(string agent, DateTime t)
        {
            int n; lock (k) { List<DateTime> l; if (!crashes.TryGetValue(agent, out l)) crashes[agent] = l = new List<DateTime>(); l.Add(t); l.RemoveAll(x => (t - x).TotalHours > 1); n = l.Count; }
            Say(n >= 3 ? agent + " crashed " + n + " times in an hour (a crash loop)" : agent + " crashed (Windows recorded an application error)", 1);
        }
        // ---------- a local model talking to the internet: once per address block a day
        static void NewAddress(string agent, string ip)
        {
            string block = ip.Contains(":") ? string.Join(":", ip.Split(':').Take(4)) : string.Join(".", ip.Split('.').Take(3));
            Once(agent + "|net|" + block + "|" + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), agent + " (a local model) connected to " + ip + " on the internet", 1);
        }
        // ---------- health now: the card's memory nearly full, agents fighting for the processor
        static void Health(Now nw)
        {
            if (!double.IsNaN(nw.GpuUsedMb) && !double.IsNaN(nw.GpuTotalMb) && nw.GpuTotalMb > 0 && nw.GpuUsedMb / nw.GpuTotalMb >= 0.92 && nw.AgentsGpuMb > 0)
            {
                var top = nw.List.OrderByDescending(a => a.GpuMb).First(); top.Problems.Add("GPU memory " + Math.Round(100 * nw.GpuUsedMb / nw.GpuTotalMb) + "% full");
                Once("gpu|" + DateTime.Now.ToString("yyyy-MM-ddTHH", CultureInfo.InvariantCulture), "Graphics card memory " + Math.Round(100 * nw.GpuUsedMb / nw.GpuTotalMb) + "% full - " + top.Name + " holds " + Math.Round(top.GpuMb / 1024, 1).ToString(CultureInfo.InvariantCulture) + " GB", 1);
            }
            foreach (var a in nw.List.Where(x => !double.IsNaN(x.OnCpuPct) && x.OnCpuPct >= 20)) a.Problems.Add(Math.Round(a.OnCpuPct) + "% of the model on the CPU (slower)");
            var busy = nw.List.Where(a => a.Cpu >= 30 || a.GpuPct >= 40).ToList();
            if (busy.Count >= 2) foreach (var a in busy) a.Problems.Add("sharing the PC with " + string.Join(", ", busy.Where(b => b != a).Select(b => b.Name)));
            lock (k) foreach (var a in nw.List) { List<DateTime> l; if (crashes.TryGetValue(a.Name, out l) && l.Count > 0) a.Problems.Add("crashed " + l.Count + "x in the last hour"); }
        }
        static readonly HashSet<string> said = new HashSet<string>();
        static void Once(string key, string text, int lv) { lock (k) { if (!said.Add(key)) return; if (said.Count > 500) said.Clear(); } Say(text, lv); }
        static void Say(string text, int lv) { if (Testing) { TestSaid.Add(text); return; } try { Notes.Log("agents", lv, text, "", "ai"); } catch (Exception e) { if (e is OutOfMemoryException) throw; } }
        internal static readonly List<string> TestSaid = new List<string>();

        // ---------- the AI service's handshake (TCP + TLS) every 5 minutes while a cloud agent works - nothing is sent over it
        static readonly Dictionary<string, DateTime> apiAt = new Dictionary<string, DateTime>();
        static void Api(Def def, S s)
        {
            if (Testing || !Cfg.History) return;
            lock (k) { DateTime at; if (apiAt.TryGetValue(def.Api, out at) && (DateTime.UtcNow - at).TotalMinutes < 5) return; apiAt[def.Api] = DateTime.UtcNow; }
            double ms = Handshake(def.Api); if (double.IsNaN(ms)) s.ApiFails++; else { s.ApiSum += ms; s.ApiN++; }
        }
        internal static double Handshake(string host)
        {
            try
            {
                var ip = Resolve.Addresses(host, 3000).FirstOrDefault(); if (ip == null) return double.NaN;
                using (var c = new System.Net.Sockets.TcpClient(ip.AddressFamily))
                {
                    var sw = Stopwatch.StartNew(); if (!c.ConnectAsync(ip, 443).Wait(4000) || !c.Connected) return double.NaN;
                    using (var ssl = new System.Net.Security.SslStream(c.GetStream(), false)) { if (!ssl.AuthenticateAsClientAsync(host).Wait(5000)) return double.NaN; }
                    return sw.Elapsed.TotalMilliseconds;
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return double.NaN; }
        }

        // ---------- files
        public const string Header = "start,end,agent,minutes,cpu_avg_pct,cpu_max_pct,memory_max_mb,gpu_memory_max_mb,processes_max,disk_writes_mb,connections_max,api_handshake_ms,api_fails,ended,energy_wh,network";
        static string F(double v, string f) { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }
        static void Write(string agent, S s, string ended)
        {
            var c = new[] { s.Start.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), s.Last.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), agent, ((int)Math.Round((s.Last - s.Start).TotalMinutes)).ToString(CultureInfo.InvariantCulture),
                F(s.CpuSum / Math.Max(1, s.Samples), "0.#"), F(s.CpuMax, "0.#"), F(s.MemMax, "0"), F(s.GpuMax, "0"), s.ProcsMax.ToString(CultureInfo.InvariantCulture), F(s.WriteMb, "0"), s.ConnsMax.ToString(CultureInfo.InvariantCulture),
                s.ApiN > 0 ? F(s.ApiSum / s.ApiN, "0") : "", s.ApiFails.ToString(CultureInfo.InvariantCulture), ended, F(s.Wh, "0.##"), s.Net };
            string line = string.Join(",", c.Select(x => (x ?? "").Replace(',', ' ').Replace('\n', ' ').Replace('\r', ' ')));
            if (Testing) { TestLines.Add(line); return; }
            if (!Cfg.History) return;
            try { Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(Path.Combine(Ledger.Dir, "agents-" + s.Start.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"), line + "\r\n"); } catch (IOException e) { Program.Log("agents: " + e.Message); }
        }
        internal static readonly List<string> TestLines = new List<string>();
        public static void Flush() { List<KeyValuePair<string, S>> l; lock (k) { l = open.ToList(); open.Clear(); } foreach (var g in l) Write(g.Key, g.Value, "running"); Days.Save(); }
        public static List<string[]> Read(DateTime from, string agent)
        {
            var r = new List<string[]>();
            try
            {
                if (Directory.Exists(Ledger.Dir))
                    foreach (var f in Directory.GetFiles(Ledger.Dir, "agents-????-??.csv").OrderBy(x => x, StringComparer.Ordinal))
                        foreach (var s in File.ReadLines(f))
                        {
                            var c = s.Split(','); if (c.Length < 16) continue; DateTime t;
                            if (!DateTime.TryParseExact(c[1], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || t < from) continue;
                            if (agent != "" && c[2].IndexOf(agent, StringComparison.OrdinalIgnoreCase) < 0) continue;
                            r.Add(c); if (r.Count >= 20000) return r;
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("agents read: " + e.Message); }
            lock (k) foreach (var o in open) if (agent == "" || o.Key.IndexOf(agent, StringComparison.OrdinalIgnoreCase) >= 0) { var s = o.Value; r.Add(new[] { s.Start.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), "running", o.Key, ((int)Math.Round((s.Last - s.Start).TotalMinutes)).ToString(CultureInfo.InvariantCulture), F(s.CpuSum / Math.Max(1, s.Samples), "0.#"), F(s.CpuMax, "0.#"), F(s.MemMax, "0"), F(s.GpuMax, "0"), s.ProcsMax.ToString(CultureInfo.InvariantCulture), F(s.WriteMb, "0"), s.ConnsMax.ToString(CultureInfo.InvariantCulture), s.ApiN > 0 ? F(s.ApiSum / s.ApiN, "0") : "", s.ApiFails.ToString(CultureInfo.InvariantCulture), "running", F(s.Wh, "0.##"), s.Net }); }
            return r;
        }
        internal static void ResetForTest() { lock (k) { open.Clear(); said.Clear(); crashes.Clear(); usual.Clear(); } TestSaid.Clear(); TestLines.Clear(); }
        internal static void TrackForTest(string agent, A a, List<int> pids, DateTime t) { Track(Defs.First(d => d.Name == agent), a, pids, t); }
        internal static void CloseForTest(DateTime t) { Close(new Now(), t); }
        internal static void CrashForTest(string agent, DateTime t) { Crash(agent, t); }
    }

    // how busy the graphics card is for each program: Windows' GPU Engine counters (no admin) - two reads make one number
    sealed class GpuEngine
    {
        Dictionary<string, CounterSample> prev;
        public Dictionary<int, double> Read()
        {
            try
            {
                if (!PerformanceCounterCategory.Exists("GPU Engine")) return null;
                var data = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"]; if (data == null) return null;
                var cur = new Dictionary<string, CounterSample>(); var r = new Dictionary<int, double>();
                foreach (InstanceData x in data.Values)
                {
                    string n = x.InstanceName ?? ""; cur[n] = x.Sample; CounterSample p0;
                    if (prev == null || !prev.TryGetValue(n, out p0) || !n.StartsWith("pid_", StringComparison.Ordinal)) continue;
                    if (n.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("engtype_Compute", StringComparison.OrdinalIgnoreCase) < 0 && n.IndexOf("engtype_Cuda", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int us = n.IndexOf('_', 4); int pid; if (us < 0 || !int.TryParse(n.Substring(4, us - 4), NumberStyles.Integer, CultureInfo.InvariantCulture, out pid)) continue;
                    double v; try { v = CounterSample.Calculate(p0, x.Sample); } catch (Exception e) { if (e is OutOfMemoryException) throw; continue; }
                    if (double.IsNaN(v) || v < 0) continue; double o; r.TryGetValue(pid, out o); r[pid] = Math.Max(o, v);   /* the busiest engine it uses */
                }
                prev = cur; return r;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
        }
    }

    // each day per agent: minutes, energy (Wh, estimated), tokens (with "Count tokens" on) - aidays-yyyy-MM.csv, one line per agent per day
    static class Days
    {
        public sealed class D { public double Minutes, Wh, TokIn, TokOut, TokCached; }
        static readonly object k = new object(); static Dictionary<string, D> today = new Dictionary<string, D>(); static DateTime day = DateTime.Today; static DateTime savedAt = DateTime.MinValue; static bool loaded;
        internal static bool Testing;
        static string FileOf(DateTime d) { return Path.Combine(Ledger.Dir, "aidays-" + d.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        public static void Add(string agent, double minutes, double wh) { Add(agent, minutes, wh, 0, 0, 0, DateTime.Today); }
        public static void Add(string agent, double minutes, double wh, double tin, double tout, double tcached, DateTime d)
        {
            lock (k)
            {
                Load();
                if (d.Date != day) { if (d.Date < day) { Past(agent, d.Date, minutes, wh, tin, tout, tcached); return; } Save(); today = new Dictionary<string, D>(); day = d.Date; }
                D x; if (!today.TryGetValue(agent, out x)) today[agent] = x = new D(); x.Minutes += minutes; x.Wh += wh; x.TokIn += tin; x.TokOut += tout; x.TokCached += tcached;
            }
            if ((DateTime.UtcNow - savedAt).TotalMinutes >= 10) Save();
        }
        // a past day (tokens read late): added into that day's lines
        static void Past(string agent, DateTime d, double minutes, double wh, double tin, double tout, double tc)
        {
            if (Testing || !Cfg.History) return;
            var all = ReadFile(d); var key = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); var row = all.FirstOrDefault(r => r[0] == key && r[1] == agent);
            if (row == null) { row = new[] { key, agent, "0", "0", "0", "0", "0" }; all.Add(row); }
            Func<int, double, string> P = (i, v) => { double o; double.TryParse(row[i], NumberStyles.Float, CultureInfo.InvariantCulture, out o); return (o + v).ToString("0.##", CultureInfo.InvariantCulture); };
            row[2] = P(2, minutes); row[3] = P(3, wh); row[4] = P(4, tin); row[5] = P(5, tout); row[6] = P(6, tc);
            WriteFile(d, all);
        }
        static void Load()
        {
            if (loaded) return; loaded = true; if (Testing) return;
            var key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (var r in ReadFile(day).Where(r => r[0] == key)) { Func<int, double> P = i => { double v; return double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }; today[r[1]] = new D { Minutes = P(2), Wh = P(3), TokIn = P(4), TokOut = P(5), TokCached = P(6) }; }
        }
        public static void Save()
        {
            Dictionary<string, D> copy; DateTime d; lock (k) { copy = today.ToDictionary(x => x.Key, x => new D { Minutes = x.Value.Minutes, Wh = x.Value.Wh, TokIn = x.Value.TokIn, TokOut = x.Value.TokOut, TokCached = x.Value.TokCached }); d = day; savedAt = DateTime.UtcNow; }
            if (Testing || !Cfg.History || copy.Count == 0) return;
            try
            {
                var key = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); var all = ReadFile(d).Where(r => r[0] != key).ToList();
                foreach (var x in copy) all.Add(new[] { key, x.Key, x.Value.Minutes.ToString("0.#", CultureInfo.InvariantCulture), x.Value.Wh.ToString("0.##", CultureInfo.InvariantCulture), x.Value.TokIn.ToString("0", CultureInfo.InvariantCulture), x.Value.TokOut.ToString("0", CultureInfo.InvariantCulture), x.Value.TokCached.ToString("0", CultureInfo.InvariantCulture) });
                WriteFile(d, all);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ai days: " + e.Message); }
        }
        static List<string[]> ReadFile(DateTime d) { var f = FileOf(d); var l = new List<string[]>(); try { if (File.Exists(f)) foreach (var s in File.ReadAllLines(f)) { var c = s.Split(','); if (c.Length >= 7) l.Add(c); } } catch (IOException) { } return l; }
        static void WriteFile(DateTime d, List<string[]> all) { try { Directory.CreateDirectory(Ledger.Dir); File.WriteAllLines(FileOf(d), all.OrderBy(r => r[0], StringComparer.Ordinal).ThenBy(r => r[1], StringComparer.Ordinal).Select(r => string.Join(",", r.Select(x => x.Replace(',', ' '))))); } catch (IOException e) { Program.Log("ai days: " + e.Message); } }
        // per day and agent from a date on (today's from memory)
        public static List<Tuple<DateTime, string, D>> Since(DateTime from)
        {
            var r = new List<Tuple<DateTime, string, D>>();
            for (var m = new DateTime(from.Year, from.Month, 1); m <= DateTime.Today; m = m.AddMonths(1))
                foreach (var c in ReadFile(m))
                {
                    DateTime d; if (!DateTime.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d < from.Date || d == DateTime.Today) continue;
                    Func<int, double> P = i => { double v; return double.TryParse(c[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; };
                    r.Add(Tuple.Create(d, c[1], new D { Minutes = P(2), Wh = P(3), TokIn = P(4), TokOut = P(5), TokCached = P(6) }));
                }
            lock (k) { Load(); if (day == DateTime.Today) foreach (var x in today) r.Add(Tuple.Create(day, x.Key, new D { Minutes = x.Value.Minutes, Wh = x.Value.Wh, TokIn = x.Value.TokIn, TokOut = x.Value.TokOut, TokCached = x.Value.TokCached })); }
            return r;
        }
        internal static void ResetForTest() { lock (k) { today = new Dictionary<string, D>(); day = DateTime.Today; loaded = true; } }
    }

    // money: the plans you pay for (a month each) and power at your price; all in your own currency
    static class AiCost
    {
        public sealed class Plan { public string Name = ""; public double Month; }
        public static List<Plan> Plans()
        {
            var l = new List<Plan>();
            foreach (var p in (Cfg.AiPlans ?? "").Split(';'))
            {
                int bar = p.LastIndexOf('|'); if (bar <= 0) continue; double v;
                if (double.TryParse(p.Substring(bar + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= 0 && v < 100000) l.Add(new Plan { Name = p.Substring(0, bar).Trim(), Month = v });
            }
            return l.Take(10).ToList();
        }
        // "Claude Max 200, ChatGPT Plus 20" -> the setting (the last number on each part is the monthly price)
        public static string Parse(string text)
        {
            var l = new List<string>();
            foreach (var part in (text ?? "").Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var m = System.Text.RegularExpressions.Regex.Match(part.Trim(), @"^(.*?)[\s:=$€£৳₹]*([0-9]+(?:[.,][0-9]{1,2})?)\s*(?:[$€£৳₹]|[A-Za-z]{3})?\s*$");
                if (!m.Success) continue; string name = m.Groups[1].Value.Trim().Replace("|", " ").Replace(";", " "); if (name == "") name = "Plan";
                double v; if (!double.TryParse(m.Groups[2].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                l.Add(name + "|" + v.ToString("0.##", CultureInfo.InvariantCulture)); if (l.Count >= 10) break;
            }
            return string.Join(";", l);
        }
        public static double PerDay() { return Plans().Sum(p => p.Month) * 12 / 365.0; }
        public static double PowerCost(double wh) { return Cfg.KwhPrice > 0 ? wh / 1000 * Cfg.KwhPrice : double.NaN; }
        public static string Money(double v) { return double.IsNaN(v) ? "-" : v.ToString(v < 10 ? "C2" : "C0", CultureInfo.CurrentCulture); }
    }
}
