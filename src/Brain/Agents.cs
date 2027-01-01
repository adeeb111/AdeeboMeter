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
    // 21 Dec (Adeeb, the AI agent view: "yes build it"): the agents on this PC - Claude Code, Codex, OpenClaw, Ollama...
    // - each found by its program (or, for node and python, by its command line) and grouped with every process it started.
    // Per agent: CPU, memory, GPU memory and how busy the graphics card is for it, processes, disk writes, connections, and for
    // the cloud ones the AI service's handshake time. Sessions go to agents-yyyy-MM.csv (kept as long as program records); a
    // crash (Windows' own Application Error record), a crash loop, many more processes than usual, processes left behind after
    // it exits, a local model talking to the internet for the first time, and the graphics card's memory nearly full go to History
    // as minor - never a pop-up. Power is an estimate (≈): CPU share x the processor's usual power, GPU busy x the card's - real
    // watts only where NVIDIA's own nvidia-smi says so. No admin, nothing read from what the agents send or say.
    // Read every 60 s while Watch AI agents is on (5 s while its page is open); nothing at all on a PC without an agent.
    // 21 Dec (the outside review): each instance is its own session (its root process - pid and start time, as every cache
    // here is keyed, since Windows reuses pids); a gap over 5 minutes (sleep) ends a session rather than counting the hours;
    // AdeeboMeter's own handshake to an AI service only with "Check AI services" on; a family over 400 processes says so.
    static class Agents
    {
        public sealed class Def { public string Name = "", Icon = "", Api = ""; public bool Local; public string[] Exes = new string[0], Cmd = new string[0]; public string PathHas = "", PathNot = ""; }
        public static readonly Def[] Defs = {
            new Def { Name = "Claude Code", Icon = "shell", Api = "api.anthropic.com", Exes = new[] { "claude" }, PathNot = "AnthropicClaude", Cmd = new[] { "@anthropic-ai/claude-code", "claude-code" } },
            new Def { Name = "Claude app", Icon = "app", Api = "api.anthropic.com", Exes = new[] { "claude" }, PathHas = "AnthropicClaude" },
            new Def { Name = "Codex", Icon = "shell", Api = "chatgpt.com", Exes = new[] { "codex" }, Cmd = new[] { "@openai/codex" } },
            new Def { Name = "Gemini CLI", Icon = "shell", Api = "generativelanguage.googleapis.com", Cmd = new[] { "@google/gemini-cli", "gemini-cli" } },
            new Def { Name = "OpenClaw", Icon = "devices", Exes = new[] { "openclaw" }, Cmd = new[] { "openclaw" } },
            new Def { Name = "Aider", Icon = "shell", Cmd = new[] { "aider" } },
            new Def { Name = "Ollama", Icon = "ai", Local = true, Exes = new[] { "ollama", "ollama app", "ollama_llama_server" } },
            new Def { Name = "LM Studio", Icon = "ai", Local = true, Exes = new[] { "LM Studio", "lms", "llmster" } },
            new Def { Name = "Jan", Icon = "ai", Local = true, Exes = new[] { "Jan" } },
            new Def { Name = "GPT4All", Icon = "ai", Local = true, Exes = new[] { "chat", "GPT4All" }, PathHas = "gpt4all" },
            new Def { Name = "llama.cpp", Icon = "ai", Local = true, Exes = new[] { "llama-server", "llama-cli" } },
            new Def { Name = "ChatGPT app", Icon = "app", Api = "chatgpt.com", Exes = new[] { "ChatGPT" } } };
        static readonly HashSet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "node", "python", "pythonw", "python3", "bun", "deno", "uv", "py" };
        public const int MaxFamily = 400;

        // one running agent instance, as last read. Agent = the kind (Claude Code); Name = what is shown ("Claude Code #2" when
        // several run); Key = its root process's identity (pid + start time - Windows reuses pids, never both)
        public sealed class A
        {
            public string Agent = "", Name = "", Key = "", Icon = "", Status = "", Models = ""; public bool Local, Truncated; public DateTime Since; public int Procs; public double Cpu, MemMb, GpuMb, GpuPct, WriteMb, ApiMs = double.NaN, OnCpuPct = double.NaN;
            public int Conns, External, ApiFails; public List<string> Problems = new List<string>();
        }
        public sealed class Now { public DateTime At; public List<A> List = new List<A>(); public double CpuAll = double.NaN, MemPct = double.NaN, RamMb, AgentsCpu, AgentsMemMb, GpuUsedMb = double.NaN, GpuTotalMb = double.NaN, AgentsGpuMb, GpuPctAll = double.NaN; public double Watts = double.NaN; public bool WattsMeasured; public double GpuTempC = double.NaN, GpuWatts = double.NaN, GpuBusyNv = double.NaN; public bool Off; }   /* the GPU three: NVIDIA's own nvidia-smi, where there is one; Off: Watch AI agents is off */
        static volatile Now now = new Now(); public static Now Current { get { return now; } }
        public static long Ver;
        internal static bool Testing;

        // ---------- the process list -> agent instances (pure: the self-test feeds it)
        public sealed class Proc { public int Pid, Parent; public long Born; public string Name = "", Path = "", Cmd = ""; public string Key { get { return Pid.ToString(CultureInfo.InvariantCulture) + ":" + Born.ToString(CultureInfo.InvariantCulture); } } }
        public sealed class Grp { public string Agent = "", RootKey = ""; public List<int> Pids = new List<int>(); public List<string> Keys = new List<string>(); public long RootBorn; public bool Truncated; }
        internal static List<Grp> Group(List<Proc> procs)
        {
            var by = procs.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
            var owner = new Dictionary<int, string>();
            foreach (var p in procs) { var d = Match(p); if (d != null) owner[p.Pid] = d.Name; }
            var kids = procs.GroupBy(p => p.Parent).ToDictionary(g => g.Key, g => g.ToList());
            // a parent counts only when it started before its child (Windows reuses ids: a newer process with the old parent's id is not it)
            Func<Proc, Proc> ParentOf = p => { Proc par; return p.Parent != p.Pid && by.TryGetValue(p.Parent, out par) && (par.Born == 0 || p.Born == 0 || par.Born <= p.Born) ? par : null; };
            var r = new List<Grp>();
            foreach (var p in procs.Where(x => owner.ContainsKey(x.Pid)))
            {
                string name = owner[p.Pid]; var par = ParentOf(p); string po;
                if (par != null && owner.TryGetValue(par.Pid, out po) && po == name) continue;   /* not a root: its parent is the same agent */
                var g = new Grp { Agent = name, RootKey = p.Key, RootBorn = p.Born }; var stack = new Stack<Proc>(); stack.Push(p); var seen = new HashSet<int>();
                while (stack.Count > 0)
                {
                    var x = stack.Pop(); if (!seen.Add(x.Pid)) continue;
                    if (g.Pids.Count >= MaxFamily) { g.Truncated = true; break; }
                    g.Pids.Add(x.Pid); g.Keys.Add(x.Key);
                    List<Proc> ks; if (kids.TryGetValue(x.Pid, out ks)) foreach (var k2 in ks) { string ko; if (k2.Pid != x.Pid && ParentOf(k2) == x && (!owner.TryGetValue(k2.Pid, out ko) || ko == name)) stack.Push(k2); }   /* another agent started inside it stays its own */
                }
                r.Add(g);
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
        // the shown names: "Claude Code" alone, "Claude Code #1", "#2"... by start time when several run
        internal static Dictionary<string, string> Names(List<Grp> groups)
        {
            var r = new Dictionary<string, string>();
            foreach (var g in groups.GroupBy(x => x.Agent)) { var l = g.OrderBy(x => x.RootBorn).ThenBy(x => x.RootKey, StringComparer.Ordinal).ToList(); for (int i = 0; i < l.Count; i++) r[l[i].RootKey] = l.Count == 1 ? g.Key : g.Key + " #" + (i + 1); }
            return r;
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
            // 21 Dec (duplicate reads): the shared process list - names, parents and start times in one read; Toolhelp only when it is off (Mono, Wine)
            var ps = ProcSnap.Take();
            if (ps != null) return ps.Where(p => p.Pid > 0).Select(p => new Proc { Pid = p.Pid, Parent = p.Parent, Name = p.Name, Born = p.Pid <= 4 ? 0 : p.Born }).ToList();
            var l = new List<Proc>(); IntPtr h = CreateToolhelp32Snapshot(2, 0); if (h == IntPtr.Zero || h == new IntPtr(-1)) return l;
            try { var e = new PE32 { dwSize = Marshal.SizeOf(typeof(PE32)) }; if (Process32FirstW(h, ref e)) do { l.Add(new Proc { Pid = e.th32ProcessID, Parent = e.th32ParentProcessID, Name = e.szExeFile ?? "" }); } while (Process32NextW(h, ref e) && l.Count < 50000); }
            finally { Native.CloseHandle(h); }
            return l;
        }
        // when a process started (100 ns ticks) - with the pid it names one process for good; 0 when Windows won't say
        internal static long Born(int pid)
        {
            if (pid <= 4) return 0; IntPtr h = Native.OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return 0;
            try { long c, e, k2, u; return GetProcessTimes(h, out c, out e, out k2, out u) ? c : 0; } finally { Native.CloseHandle(h); }
        }
        // every cache is keyed by pid + start time, so a reused pid never inherits a dead process's command line, path or CPU time
        static readonly Dictionary<string, string> cmdOf = new Dictionary<string, string>(), pathOf = new Dictionary<string, string>();
        static string CmdLine(Proc p)
        {
            string c; if (cmdOf.TryGetValue(p.Key, out c)) return c; c = "";
            try { HwSpecs.Wmi(@"\\.\root\cimv2", "SELECT CommandLine FROM Win32_Process WHERE ProcessId = " + p.Pid.ToString(CultureInfo.InvariantCulture), o => { c = HwSpecs.S(o["CommandLine"]); }); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (c.Length > 600) c = c.Substring(0, 600);   /* only to recognise the agent - never kept on disk, never shown */
            long bn = Born(p.Pid); if (bn != 0 && bn != p.Born) c = "";   /* 0 = Windows wouldn't say (a protected process): the start time from the list stands */   /* it ended and the pid moved on while we asked: don't pin someone else's line to it */
            cmdOf[p.Key] = c; return c;
        }
        static string PathOf(Proc p) { string s; if (pathOf.TryGetValue(p.Key, out s)) return s; try { s = Native.ExePath(p.Pid); } catch (Exception e) { if (e is OutOfMemoryException) throw; s = ""; } long bn = Born(p.Pid); if (bn != 0 && bn != p.Born) s = ""; pathOf[p.Key] = s; return s; }
        sealed class Last { public long Cpu100ns; public ulong Write; public DateTime At; }
        static readonly Dictionary<string, Last> last = new Dictionary<string, Last>();
        static readonly object k = new object(); static volatile bool busy; static DateTime next = DateTime.MinValue; public static volatile bool PageOpen;

        // the window's second tick: every 60 s while Watch AI agents is on (5 s with the page open)
        public static void Tick(Monitor m)
        {
            if (!Cfg.AgentWatch) { if (!now.Off) { Flush(); now = new Now { Off = true }; AgentWork.Off(); System.Threading.Interlocked.Increment(ref Ver); } return; }
            if (busy || Testing || Report.Active || Clock.Mono < next) return;
            next = Clock.Mono.AddSeconds(PageOpen ? 5 : 60); busy = true;
            Task.Factory.StartNew(() =>
            {
                try { Read(m); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("agents: " + e.Message); }
                finally { busy = false; }
            });
        }
        static readonly Dictionary<string, S> open = new Dictionary<string, S>();   /* by the instance's root identity */
        sealed class S { public string Agent = "", Name = ""; public DateTime Start, Last; public int Samples, ProcsMax; public double CpuSum, CpuMax, MemMax, GpuMax, WriteMb, ApiSum, Wh; public int ApiN, ApiFails, ConnsMax; public HashSet<string> Keys = new HashSet<string>(); public string Net = "", RootKey = ""; public bool Truncated, Rec; public readonly int Epoch = Days.Epoch; }   /* Rec: watched while history was recorded - the only sessions that are written */
        static void Read(Monitor m)
        {
            var procs = Snapshot();
            bool any = procs.Any(p => { string n = p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p.Name.Substring(0, p.Name.Length - 4) : p.Name; return Hosts.Contains(n) || Defs.Any(d => d.Exes.Any(e => string.Equals(e, n, StringComparison.OrdinalIgnoreCase))); });
            var t = DateTime.Now; var nw = new Now { At = t };
            // the PC's own numbers with or without an agent running (gaps4: with none, a PC at 100% was "free for heavy work")
            var ms = new Native.MEMORYSTATUSEX(); if (Native.GlobalMemoryStatusEx(ms)) { nw.RamMb = ms.ullTotalPhys / 1048576.0; nw.MemPct = 100.0 * (ms.ullTotalPhys - ms.ullAvailPhys) / Math.Max(1, ms.ullTotalPhys); }
            if (m != null) nw.CpuAll = m.Cpu.Last;
            if (any)
            {
                // start times: for the candidates (agent programs, node, python) and, below, the families they lead
                Func<Proc, string> Bare = p => p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p.Name.Substring(0, p.Name.Length - 4) : p.Name;
                foreach (var p in procs) { string n = Bare(p); if (Hosts.Contains(n) || Defs.Any(d => d.Exes.Any(e => string.Equals(e, n, StringComparison.OrdinalIgnoreCase)))) { if (p.Born == 0) p.Born = Born(p.Pid); } }
                var cand = procs.Where(p => p.Born != 0).ToList(); var kidsOf = procs.GroupBy(p => p.Parent).ToDictionary(g => g.Key, g => g.ToList());
                var stack = new Stack<Proc>(cand); var seen = new HashSet<int>(); int n2 = 0;
                while (stack.Count > 0 && n2 < 4000) { var x = stack.Pop(); if (!seen.Add(x.Pid)) continue; n2++; List<Proc> ks; if (kidsOf.TryGetValue(x.Pid, out ks)) foreach (var c in ks) { if (c.Born == 0) c.Born = Born(c.Pid); stack.Push(c); } }
                var alive = new HashSet<string>(procs.Where(p => p.Born != 0).Select(p => p.Key));
                lock (k) { foreach (var dead in cmdOf.Keys.Where(x => !alive.Contains(x)).ToList()) cmdOf.Remove(dead); foreach (var dead in pathOf.Keys.Where(x => !alive.Contains(x)).ToList()) pathOf.Remove(dead); foreach (var dead in last.Keys.Where(x => !alive.Contains(x)).ToList()) last.Remove(dead); }
                foreach (var p in cand)
                {
                    string n = Bare(p);
                    if (Hosts.Contains(n)) p.Cmd = CmdLine(p);
                    if (Defs.Any(d => (d.PathHas != "" || d.PathNot != "") && d.Exes.Any(e => string.Equals(e, n, StringComparison.OrdinalIgnoreCase)))) p.Path = PathOf(p);
                }
                var groups = Group(procs);
                if (groups.Count > 0) Measure(groups, procs, nw, m, t);
            }
            Close(nw, t);
            AgentWork.Commit(nw, procs, t, m);   /* 22 Dec: the passports, the timeline, what is worth a look (AgentWork.cs) */
            now = nw; System.Threading.Interlocked.Increment(ref Ver);
        }
        static void Measure(List<Grp> groups, List<Proc> procs, Now nw, Monitor m, DateTime t)
        {
            var gsn = GpuNow.Fresh(70); var gpuMem = gsn == null || !gsn.Real ? null : gsn.PidMem; var gpuPct = gsn == null || !gsn.Real || !gsn.Full ? null : gsn.PidBusy;   /* 21 Dec review: a light reading has no busy figures - not 0% */ var card = AppTrack.GpuCard();   /* 21 Dec: the one GPU reader */ nw.GpuUsedMb = card[0]; nw.GpuTotalMb = card[1];
            if (gpuPct != null) nw.GpuPctAll = Math.Min(100, gpuPct.Values.Sum());
            List<Conn> conns = null; try { conns = Tables.Tcp(false, new Dictionary<int, string>()); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            int cores = Math.Max(1, Environment.ProcessorCount); var byPid = procs.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First()); var born = byPid.ToDictionary(x => x.Key, x => x.Value.Born); var names = Names(groups);
            foreach (var g in groups)
            {
                var def = Defs.First(d => d.Name == g.Agent); var a = new A { Agent = def.Name, Name = names[g.RootKey], Key = g.RootKey, Icon = def.Icon, Local = def.Local, Procs = g.Pids.Count, Truncated = g.Truncated }; var reads = new List<AgentWork.Read>();
                for (int i = 0; i < g.Pids.Count; i++)
                {
                    int pid = g.Pids[i]; string key = g.Keys[i]; var rd = new AgentWork.Read { P = byPid[pid], Key = key }; reads.Add(rd);
                    IntPtr h = Native.OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) continue;
                    try
                    {
                        long c0, e0, kt, ut; Last l;
                        if (GetProcessTimes(h, out c0, out e0, out kt, out ut) && c0 == born[pid])   /* the same process as in the snapshot */
                            lock (k)
                            {
                                if (last.TryGetValue(key, out l) && (t - l.At).TotalSeconds > 0.5) { rd.Cpu = Math.Max(0, (kt + ut - l.Cpu100ns) / 1e7 / (t - l.At).TotalSeconds / cores * 100); a.Cpu += rd.Cpu; }
                                if (l == null) last[key] = l = new Last(); l.Cpu100ns = kt + ut;
                                var io = ProcIo.Of(pid); if (io != null) { if (l.Write > 0 && io[1] >= l.Write) a.WriteMb += (io[1] - l.Write) / 1048576.0; l.Write = io[1]; }
                                l.At = t;
                            }
                        PMC pm; if (GetProcessMemoryInfo(h, out pm, (uint)Marshal.SizeOf(typeof(PMC)))) { rd.MemMb = (ulong)pm.PrivateUsage / 1048576.0; a.MemMb += rd.MemMb; }
                    }
                    finally { Native.CloseHandle(h); }
                    double gm; if (gpuMem != null && gpuMem.TryGetValue(pid, out gm)) a.GpuMb += gm;
                    double gp; if (gpuPct != null && gpuPct.TryGetValue(pid, out gp)) a.GpuPct += gp;
                }
                a.Cpu = Math.Min(100, a.Cpu); a.GpuPct = Math.Min(100, a.GpuPct);
                if (conns != null)
                {
                    var mine = conns.Where(c => g.Pids.Contains(c.Pid) && c.State == "ESTABLISHED").ToList(); a.Conns = mine.Count;
                    var ext = mine.Where(c => { IPAddress ip; return IPAddress.TryParse(c.RemoteIp ?? "", out ip) && !IPAddress.IsLoopback(ip) && !IspReport.Private(ip); }).ToList(); a.External = ext.Count;
                    if (def.Local) foreach (var c in ext) NewAddress(def.Name, c.RemoteIp);
                }
                bool active = a.Cpu >= 2 || a.GpuPct >= 10 || a.WriteMb >= 5;
                a.Status = def.Local ? (a.GpuPct >= 10 || a.Cpu >= 15 ? "generating" : "idle") : active ? "working" : "idle";
                if (def.Local && def.Name == "Ollama") { a.Models = AppTrack.ModelsNow; a.OnCpuPct = AgentLab.OnCpu(); }
                if (a.Truncated) a.Problems.Add("more than " + MaxFamily + " processes - the rest isn't counted");
                nw.List.Add(a); nw.AgentsCpu += a.Cpu; nw.AgentsMemMb += a.MemMb; nw.AgentsGpuMb += a.GpuMb;
                Track(def, a, g, t); AgentWork.Seen(a, reads, gpuMem != null, gpuPct != null, t);
            }
            Power(nw);
            Health(nw);
            nw.List = nw.List.OrderByDescending(x => x.Status != "idle").ThenByDescending(x => x.Cpu + x.GpuPct).ToList();
        }
        // ---------- power (≈)
        static double cpuW = double.NaN, gpuW = double.NaN;
        static void Power(Now nw)
        {
            if (double.IsNaN(cpuW)) { bool laptop = false; try { HwSpecs.Wmi(@"\\.\root\cimv2", "SELECT Name FROM Win32_Battery", o => { laptop = true; }); } catch (Exception e) { if (e is OutOfMemoryException) throw; } cpuW = laptop ? 35 : 105; gpuW = laptop ? 60 : 180; }
            double gw = double.NaN;
            /* 21 Dec (duplicate reads): watts, temperature and busy from the one GPU reader (GpuNow's nvidia-smi), not a second call */
            if (nw.AgentsGpuMb > 0 || PageOpen)
            {
                var sn = GpuNow.Fresh(70);
                if (sn != null && sn.Nv) { gw = nw.AgentsGpuMb > 0 ? sn.Watts : double.NaN; nw.WattsMeasured = !double.IsNaN(gw); nw.GpuWatts = sn.Watts; nw.GpuTempC = sn.TempC; nw.GpuBusyNv = sn.NvBusy; }
            }
            double share = Math.Max(0, Math.Min(100, nw.AgentsCpu)) / 100;
            double gpuShare = nw.List.Sum(a => a.GpuPct) / 100;
            nw.Watts = share * cpuW + (double.IsNaN(gw) ? Math.Min(1, gpuShare) * gpuW : gw * Math.Min(1, nw.GpuPctAll > 0 ? gpuShare * 100 / Math.Max(1, nw.GpuPctAll) : 1));
        }
        internal static bool PowerKnown { get { return !double.IsNaN(cpuW); } }
        internal static double WhOf(A a, double secs) { if (double.IsNaN(cpuW)) return 0; return (Math.Min(100, a.Cpu) / 100 * cpuW + Math.Min(100, a.GpuPct) / 100 * gpuW) * secs / 3600; }

        // ---------- sessions: one per instance (its root process); a gap over 5 minutes (sleep, the app closed) ends it
        internal const double GapMinutes = 5;
        static void Track(Def def, A a, Grp g, DateTime t)
        {
            S s; bool fresh; S paused = null;
            lock (k)
            {
                fresh = !open.TryGetValue(g.RootKey, out s);
                if (!fresh && (t - s.Last).TotalMinutes > GapMinutes) { paused = s; open.Remove(g.RootKey); fresh = true; }   /* asleep or not read for a while: no made-up hours */
                if (!fresh && s.Rec != Recorded) { paused = s; open.Remove(g.RootKey); fresh = true; }   /* 22 Dec: recording was turned on or off - a session never spans both */
                if (fresh) open[g.RootKey] = s = new S { Rec = Recorded, Agent = def.Name, Name = a.Name, Start = t, Last = t, Net = Brain.NetLabel ?? "", RootKey = g.RootKey };
            }
            if (paused != null) Write(paused, "paused");
            double secs = fresh ? 0 : Math.Max(0, (t - s.Last).TotalSeconds);   /* gaps4: the clock going back never takes minutes away */
            s.Last = t; s.Samples++; s.CpuSum += a.Cpu; s.CpuMax = Math.Max(s.CpuMax, a.Cpu); s.MemMax = Math.Max(s.MemMax, a.MemMb); s.GpuMax = Math.Max(s.GpuMax, a.GpuMb); s.Name = a.Name; s.Truncated |= g.Truncated;
            s.WriteMb += a.WriteMb; s.ProcsMax = Math.Max(s.ProcsMax, a.Procs); s.ConnsMax = Math.Max(s.ConnsMax, a.Conns); s.Wh += WhOf(a, secs);
            foreach (var key in g.Keys) if (s.Keys.Count < 4000) s.Keys.Add(key);
            a.Since = s.Start;
            if (def.Api != "" && a.Status == "working" && Cfg.AiProbe) Api(def, s);
            a.ApiMs = s.ApiN > 0 ? s.ApiSum / s.ApiN : double.NaN; a.ApiFails = s.ApiFails;
            Days.Add(def.Name, secs / 60, WhOf(a, secs));
            int usual = Usual(def.Name); if (usual > 0 && a.Procs >= Math.Max(40, usual * 3)) Once(def.Name + "|procs|" + t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), a.Name + " started " + a.Procs + " processes (it usually has about " + usual + ")", 1);
        }
        static void Close(Now nw, DateTime t)
        {
            List<S> gone;
            lock (k) { var here = new HashSet<string>(nw.List.Select(a => a.Key)); gone = open.Where(x => !here.Contains(x.Key)).Select(x => x.Value).ToList(); foreach (var g in gone) open.Remove(g.RootKey); }
            List<Proc> ps = null;
            foreach (var s in gone)
            {
                string ended = "normal"; var mine = new List<Proc>();
                if (Crashed(s.Agent, s.Last.AddMinutes(-2), t, s.Keys)) { ended = "crash"; Crash(s.Agent, t); }
                int left = 0;
                try
                {
                    // processes still running that were this instance's own (the same pid and start time), now without their parent
                    if (ps == null) { ps = Testing ? new List<Proc>() : Snapshot(); foreach (var p in ps) if (p.Born == 0 && s.Keys.Any(x => x.StartsWith(p.Pid.ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal))) p.Born = Born(p.Pid); }
                    var by = ps.GroupBy(p => p.Pid).ToDictionary(x => x.Key, x => x.First());
                    foreach (var p in ps) if (p.Key != s.RootKey && s.Keys.Contains(p.Key) && Match(p) == null) { mine.Add(p); if (!by.ContainsKey(p.Parent)) left++; }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
                AgentWork.Closed(s.RootKey, s.Agent, s.Name, ended == "crash", mine, t);
                if (left >= 3) { ended += "+left"; Once(s.RootKey + "|left", s.Name + " exited and left " + left + " of its processes running", 1); }
                if ((s.Last - s.Start).TotalMinutes < 1 && ended == "normal") continue;
                Write(s, ended);
                Usual(s.Agent, s.ProcsMax);
            }
        }
        static readonly Dictionary<string, int> usual = new Dictionary<string, int>();
        static int Usual(string agent) { lock (k) { int u; return usual.TryGetValue(agent, out u) ? u : 0; } }
        static void Usual(string agent, int procs) { lock (k) { int u; usual.TryGetValue(agent, out u); usual[agent] = u == 0 ? procs : (int)Math.Round(u * 0.8 + procs * 0.2); } }

        // ---------- crashes: Windows' own Application Error record for one of the agent's programs, near the time it went away
        // 1 Jan 2027: node, python and bun run much more than agents: theirs counts only when the process number in Windows' record was this session's own
        internal static bool CrashIsOurs(string app, IEnumerable<object> props, ICollection<string> own, ICollection<string> runtimes, IEnumerable<string> keys)
        {
            app = (app ?? "").ToLowerInvariant(); if (own.Contains(app)) return true; if (!runtimes.Contains(app)) return false;
            var pids = new HashSet<long>(); foreach (var k0 in keys) { long v; if (long.TryParse(k0.Split(':')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) && v > 0) pids.Add(v); }
            foreach (var p in props) { string h = Convert.ToString(p, CultureInfo.InvariantCulture) ?? ""; long v; if (h.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) h = h.Substring(2); if (h.Length >= 1 && h.Length <= 8 && long.TryParse(h, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out v) && pids.Contains(v)) return true; }
            return false;
        }
        static bool Crashed(string agent, DateTime from, DateTime to, ICollection<string> keys)
        {
            if (Testing) return false;
            var def = Defs.FirstOrDefault(d => d.Name == agent); if (def == null) return false;
            Func<IEnumerable<string>, List<string>> exe = l => l.Select(e => e.ToLowerInvariant() + ".exe").ToList(); List<string> exes = exe(def.Exes), runs = exe(def.Cmd.Length > 0 ? new[] { "node", "python", "pythonw", "bun" } : new string[0]); exes.RemoveAll(runs.Contains);
            try
            {
                long ms = (long)Math.Max(60000, (DateTime.Now - from).TotalMilliseconds + 60000);
                string q = "*[System[" + PcHealth.CrashProviders + " and (EventID=1000 or EventID=1002) and TimeCreated[timediff(@SystemTime) <= " + ms.ToString(CultureInfo.InvariantCulture) + "]]]";
                using (var r = new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("Application", System.Diagnostics.Eventing.Reader.PathType.LogName, q)))
                    for (int nEv = 0; nEv < 2000; nEv++)   /* 21 Dec: a timeout and a count, everywhere */
                        using (var ev = r.ReadEvent(TimeSpan.FromSeconds(10)))
                        {
                            if (ev == null) break; var p = ev.Properties; if (p == null || p.Count == 0) continue; int at = ev.Id == 1002 ? 2 : 8;   /* where each record keeps the process number */
                            if (CrashIsOurs(p[0].Value as string, p.Count > at ? new[] { p[at].Value } : new object[0], exes, runs, keys)) return true;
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
        internal static List<DateTime> CrashTimes(string agent) { lock (k) { List<DateTime> l; return crashes.TryGetValue(agent, out l) ? l.ToList() : new List<DateTime>(); } }
        // the memory only this process holds (as Measure reads it); NaN when Windows won't say or the id is another process now
        internal static double MemOf(Proc p)
        {
            IntPtr h = Native.OpenProcess(0x1000, false, p.Pid); if (h == IntPtr.Zero) return double.NaN;
            try { long c, e, kt, ut; PMC pm; return GetProcessTimes(h, out c, out e, out kt, out ut) && c == p.Born && GetProcessMemoryInfo(h, out pm, (uint)Marshal.SizeOf(typeof(PMC))) ? (ulong)pm.PrivateUsage / 1048576.0 : double.NaN; }
            finally { Native.CloseHandle(h); }
        }
        static void NewAddress(string agent, string ip)
        {
            string block = ip.Contains(":") ? string.Join(":", ip.Split(':').Take(4)) : string.Join(".", ip.Split('.').Take(3));
            Once(agent + "|net|" + block + "|" + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), agent + " (a local model) connected to " + ip + " on the internet", 1);
        }
        static void Health(Now nw)
        {
            if (!double.IsNaN(nw.GpuUsedMb) && !double.IsNaN(nw.GpuTotalMb) && nw.GpuTotalMb > 0 && nw.GpuUsedMb / nw.GpuTotalMb >= Limits.GpuMemFull / 100 && nw.AgentsGpuMb > 0 && (GpuNow.Last == null || GpuNow.Last.Short()))
            {
                var top = nw.List.OrderByDescending(a => a.GpuMb).First(); top.Problems.Add("GPU memory " + Math.Round(100 * nw.GpuUsedMb / nw.GpuTotalMb) + "% full");
                /* 21 Dec: History hears "graphics memory nearly full" once, from GpuNow.Keep - not a second note from here */
            }
            foreach (var a in nw.List.Where(x => !double.IsNaN(x.OnCpuPct) && x.OnCpuPct >= 20)) a.Problems.Add(Math.Round(a.OnCpuPct) + "% of the model on the CPU (slower)");
            var busy = nw.List.Where(a => a.Cpu >= 30 || a.GpuPct >= 40).ToList();
            if (busy.Count >= 2) foreach (var a in busy) a.Problems.Add("sharing the PC with " + string.Join(", ", busy.Where(b => b != a).Select(b => b.Name)));
            lock (k) foreach (var a in nw.List) { List<DateTime> l; int n; if (crashes.TryGetValue(a.Agent, out l) && (n = LastHour(l, DateTime.Now)) > 0) a.Problems.Add("crashed " + n + "x in the last hour"); }
        }
        internal static int LastHour(List<DateTime> l, DateTime now) { return l.Count(x => Math.Abs((now - x).TotalHours) <= 1); }   /* gaps4: old crashes only left the list at the next crash */
        static readonly HashSet<string> said = new HashSet<string>();
        static void Once(string key, string text, int lv) { lock (k) { if (!said.Add(key)) return; if (said.Count > 500) said.Clear(); } Say(text, lv); }
        static void Say(string text, int lv) { if (Testing) { TestSaid.Add(text); return; } try { Notes.Log("agents", lv, text, "", "ai"); } catch (Exception e) { if (e is OutOfMemoryException) throw; } }
        internal static readonly List<string> TestSaid = new List<string>();

        // ---------- the AI service's handshake (TCP + TLS) - only with "Check AI services" on (off by default), every 5 minutes
        // while a cloud agent works, on its own thread (never holding up the reading). It is AdeeboMeter's own probe, said as one:
        // a handshake that works shows the service is reachable, not that its API answers well.
        static readonly Dictionary<string, DateTime> apiAt = new Dictionary<string, DateTime>(); internal static int Probes;
        static void Api(Def def, S s)
        {
            if (Testing) { Probes++; return; }
            lock (k) { DateTime at; if (apiAt.TryGetValue(def.Api, out at) && Clock.Since(at).TotalMinutes < 5) return; apiAt[def.Api] = DateTime.UtcNow; }
            Task.Factory.StartNew(() => { double ms = Handshake(def.Api); lock (k) { if (double.IsNaN(ms)) s.ApiFails++; else { s.ApiSum += ms; s.ApiN++; } } });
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
        public const string Header = "start,end,agent,minutes,cpu_avg_pct,cpu_max_pct,memory_max_mb,gpu_memory_max_mb,processes_max,disk_writes_mb,connections_max,api_handshake_ms,api_fails,ended,energy_wh,network,instance";
        static string F(double v, string f) { return double.IsNaN(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture); }
        static string[] Row(S s, string ended)
        {
            return new[] { s.Start.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), ended == "running" ? "running" : s.Last.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), s.Agent, ((int)Math.Round((s.Last - s.Start).TotalMinutes)).ToString(CultureInfo.InvariantCulture),
                F(s.CpuSum / Math.Max(1, s.Samples), "0.#"), F(s.CpuMax, "0.#"), F(s.MemMax, "0"), F(s.GpuMax, "0"), s.ProcsMax.ToString(CultureInfo.InvariantCulture) + (s.Truncated ? "+" : ""), F(s.WriteMb, "0"), s.ConnsMax.ToString(CultureInfo.InvariantCulture),
                s.ApiN > 0 ? F(s.ApiSum / s.ApiN, "0") : "", s.ApiFails.ToString(CultureInfo.InvariantCulture), ended, F(s.Wh, "0.##"), s.Net, s.RootKey }.Select(x => (x ?? "").Replace(',', ' ').Replace('\n', ' ').Replace('\r', ' ')).ToArray();
        }
        static void Write(S s, string ended)
        {
            string line = string.Join(",", Row(s, ended == "running" ? "ended at quit" : ended));
            if (Testing) { TestLines.Add(line); return; }
            if (!Cfg.History || !s.Rec || s.Epoch != Days.Epoch) return;
            try { Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(Path.Combine(Ledger.Dir, "agents-" + s.Start.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"), line + "\r\n"); } catch (IOException e) { Program.Log("agents: " + e.Message); }
        }
        internal static bool Recorded { get { return Testing || SoftRun.Recorded(); } }
        // "Delete all saved history": what is only in memory goes too - sessions going on, today's sums, passports, past peaks (22 Dec:
        // they were written back at quit). An agent still running starts again from now
        internal static void Clear() { lock (k) { open.Clear(); usual.Clear(); } Days.Clear(); AgentTokens.Settle(); AgentWork.Off(); AgentPlan.Forget(); System.Threading.Interlocked.Increment(ref Ver); }
        internal static readonly List<string> TestLines = new List<string>();
        public static void Flush() { List<S> l; lock (k) { l = open.Values.ToList(); open.Clear(); } foreach (var s in l) Write(s, "running"); Days.Save(); AgentTimeline.Flush(); }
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
            lock (k) foreach (var o in open.Values) if (agent == "" || o.Agent.IndexOf(agent, StringComparison.OrdinalIgnoreCase) >= 0) r.Add(Row(o, "running"));
            return r;
        }
        internal static void NowForTest(Now n) { now = n ?? new Now(); System.Threading.Interlocked.Increment(ref Ver); }
        internal static void ResetForTest() { lock (k) { open.Clear(); said.Clear(); crashes.Clear(); usual.Clear(); last.Clear(); cmdOf.Clear(); pathOf.Clear(); } TestSaid.Clear(); TestLines.Clear(); Probes = 0; }
        internal static void TrackForTest(A a, Grp g, DateTime t) { Track(Defs.First(d => d.Name == g.Agent), a, g, t); }
        internal static void CrashForTest(string agent, DateTime t) { Crash(agent, t); }
        internal static int OpenCount { get { lock (k) return open.Count; } }
    }


    // each day per agent: minutes, energy (Wh, estimated), tokens (with "Count tokens" on) - aidays-yyyy-MM.csv, one line per agent per day
    static class Days
    {
        public sealed class D { public double Minutes, Wh, TokIn, TokOut, TokCached, Active, Idle; }   /* Active, Idle: minutes (22 Dec); NaN in Since for a day kept before they were counted */
        static readonly object k = new object(); static Dictionary<string, D> today = new Dictionary<string, D>(), unkept = new Dictionary<string, D>();   /* unkept: seen with recording off or paused - shown while the app is open, never written (22 Dec) */ static DateTime day = DateTime.Today; static DateTime savedAt = DateTime.MinValue; static bool loaded;
        static readonly object fk = new object();   /* gaps4: one reader or writer of the month's file at a time (the agents' thread and the tokens' thread both save); taken after k, never before it */
        internal static bool Testing;
        static string FileOf(DateTime d) { return Path.Combine(Ledger.Dir, "aidays-" + d.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        public static void Add(string agent, double minutes, double wh) { Add(agent, minutes, wh, 0, 0, 0, DateTime.Today); }
        public static void Add(string agent, double minutes, double wh, double tin, double tout, double tcached, DateTime d)
        {
            lock (k)
            {
                Load();
                bool rec = Testing || SoftRun.Recorded();
                if (d.Date != day) { if (d.Date < day) { if (rec) AddPast(new List<Tuple<string, DateTime, double[]>> { Tuple.Create(agent, d.Date, new[] { minutes, wh, tin, tout, tcached }) }, Epoch); return; } if (!SaveNow() && today.Count > 0) unsaved[day] = today; today = new Dictionary<string, D>(); unkept = new Dictionary<string, D>(); day = d.Date; }
                var into = rec ? today : unkept; D x; if (!into.TryGetValue(agent, out x)) into[agent] = x = new D(); x.Minutes += minutes; x.Wh += wh; x.TokIn += tin; x.TokOut += tout; x.TokCached += tcached;
            }
            if (Clock.Since(savedAt).TotalMinutes >= 10) Save();
        }
        // 22 Dec: of those minutes, how many it worked and how many it was idle (told right after Add, by the same reading)
        public static void Work(string agent, double active, double idle)
        {
            lock (k) { if (day != DateTime.Today) return; D x; if (!(Testing || SoftRun.Recorded() ? today : unkept).TryGetValue(agent, out x)) return; x.Active += active; x.Idle += idle; }
        }
        // today so far, from memory; null = nothing yet
        public static D Today(string agent)
        {
            lock (k) { Load(); D x; return day == DateTime.Today && All().TryGetValue(agent, out x) ? Copy(x) : null; }
        }
        // today's kept and unkept numbers together (under k)
        static Dictionary<string, D> All()
        {
            if (unkept.Count == 0) return today; var r = today.ToDictionary(z => z.Key, z => Copy(z.Value));
            foreach (var u in unkept) { D x; if (!r.TryGetValue(u.Key, out x)) { r[u.Key] = Copy(u.Value); continue; } x.Minutes += u.Value.Minutes; x.Wh += u.Value.Wh; x.TokIn += u.Value.TokIn; x.TokOut += u.Value.TokOut; x.TokCached += u.Value.TokCached; x.Active += u.Value.Active; x.Idle += u.Value.Idle; }
            return r;
        }
        // goes up with every deletion: what was read or copied before it is never written after it
        public static volatile int Epoch;
        internal static void Clear() { lock (k) { Epoch++; today = new Dictionary<string, D>(); unkept = new Dictionary<string, D>(); unsaved.Clear(); day = DateTime.Today; loaded = true; } lock (fk) { } }   /* fk: a write under way ends before the files are deleted */
        static D Copy(D x) { return new D { Minutes = x.Minutes, Wh = x.Wh, TokIn = x.TokIn, TokOut = x.TokOut, TokCached = x.TokCached, Active = x.Active, Idle = x.Idle }; }
        static List<Tuple<string, DateTime, double[]>> owed = new List<Tuple<string, DateTime, double[]>>(); static int owedAt;   /* under fk */
        // past days (tokens read late): added into those days' lines, all of them or none. False: the month's file is in use - nothing
        // was added, and the reader keeps its place so the same lines are read again (22 Dec: they were dropped and passed over)
        internal static bool AddPast(List<Tuple<string, DateTime, double[]>> l, int ep)
        {
            if (Testing || !SoftRun.Recorded()) return true;
            lock (fk)
            {
                if (ep != Epoch) return true; if (owedAt != Epoch) owed.Clear(); if (owed.Count > 0) l = l.Concat(owed).ToList(); if (l.Count == 0) return true;
                var months = l.GroupBy(x => new DateTime(x.Item2.Year, x.Item2.Month, 1)).Select(g => Tuple.Create(g.Key, ReadFile(g.Key), g.ToList())).ToList();
                if (months.Any(m => m.Item2 == null)) { Program.Log("ai days: the month's file is in use - read again at the next look"); return false; }
                var before = months.Select(m => Tuple.Create(m.Item1, m.Item2.Select(r => (string[])r.Clone()).ToList())).ToList(); int done = 0;
                foreach (var m in months)
                {
                    foreach (var x in m.Item3)
                    {
                        var key = x.Item2.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); int at = m.Item2.FindIndex(r => r[0] == key && r[1] == x.Item1);
                        if (at < 0) { m.Item2.Add(new[] { key, x.Item1, "0", "0", "0", "0", "0" }); at = m.Item2.Count - 1; } var row = m.Item2[at];
                        for (int i = 0; i < x.Item3.Length && i + 2 < row.Length; i++) { double o; double.TryParse(row[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out o); row[i + 2] = (o + x.Item3[i]).ToString("0.##", CultureInfo.InvariantCulture); }
                    }
                    bool ok = WriteFile(m.Item1, m.Item2); for (int t = 0; !ok && done > 0 && t < 5; t++) { System.Threading.Thread.Sleep(200); ok = WriteFile(m.Item1, m.Item2); }
                    if (ok) { done++; continue; }
                    // 22 Dec (outside review): the months already in are put back, so the reader keeps its place and all of it is read again. One that
                    // can't be put back stays, and the rest is owed: added at the next look (what was owed before is in l, so it is owed again)
                    int back = 0; for (; back < done && WriteFile(before[back].Item1, before[back].Item2); back++) { }
                    if (back == done) { Program.Log("ai days: a month's file is in use - read again at the next look"); return false; }
                    owed = months.Where((z, k) => k < back || k >= done).SelectMany(z => z.Item3).ToList(); owedAt = Epoch; Program.Log("ai days: a month's file is in use - the rest is added at the next look"); return true;
                }
                owed.Clear(); return true;
            }
        }
        // today's part of a late read: not when the history was deleted since it began
        internal static void AddToday(List<Tuple<string, DateTime, double[]>> l, int ep) { foreach (var x in l) lock (k) if (ep == Epoch) Add(x.Item1, 0, 0, x.Item3[2], x.Item3[3], x.Item3[4], x.Item2); }
        static void Load()
        {
            if (loaded) return; if (Testing) { loaded = true; return; }
            List<string[]> kept; lock (fk) kept = ReadFile(day); if (kept == null) return; loaded = true;   /* couldn't be read: tried again at the next look, and nothing is saved over it before then */
            var key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (var r in kept.Where(r => r[0] == key)) { Func<int, double> P = i => { double v; return r.Length > i && double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }; D x; if (!today.TryGetValue(r[1], out x)) today[r[1]] = x = new D(); x.Minutes += P(2); x.Wh += P(3); x.TokIn += P(4); x.TokOut += P(5); x.TokCached += P(6); x.Active += P(7); x.Idle += P(8); }
        }
        static readonly Dictionary<DateTime, Dictionary<string, D>> unsaved = new Dictionary<DateTime, Dictionary<string, D>>();   /* under k: a day that ended while its file was in use (22 Dec: it was lost at midnight) */
        public static void Save() { SaveNow(); }
        static bool SaveNow()
        {
            Dictionary<string, D> copy; DateTime d; int ep; List<KeyValuePair<DateTime, Dictionary<string, D>>> old;
            lock (k) { Load(); if (!loaded) return false; ep = Epoch; copy = today.ToDictionary(x => x.Key, x => Copy(x.Value)); d = day; savedAt = DateTime.UtcNow; old = unsaved.ToList(); }
            if (Testing || !Cfg.History) return true;
            foreach (var o in old) if (Put(o.Key, o.Value, ep)) lock (k) unsaved.Remove(o.Key);
            return copy.Count == 0 || Put(d, copy, ep);
        }
        static bool Put(DateTime d, Dictionary<string, D> copy, int ep)
        {
            try
            {
                var key = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                lock (fk)
                {
                    if (ep != Epoch) return true;   /* deleted since the copy */
                    var was = ReadFile(d); if (was == null) { Program.Log("ai days: the month's file is in use - saved next time"); return false; }   /* gaps4: read as empty, the whole month was written over with today alone */
                    var all = was.Where(r => r[0] != key).ToList();
                    foreach (var x in copy) all.Add(new[] { key, x.Key, x.Value.Minutes.ToString("0.#", CultureInfo.InvariantCulture), x.Value.Wh.ToString("0.##", CultureInfo.InvariantCulture), x.Value.TokIn.ToString("0", CultureInfo.InvariantCulture), x.Value.TokOut.ToString("0", CultureInfo.InvariantCulture), x.Value.TokCached.ToString("0", CultureInfo.InvariantCulture), x.Value.Active.ToString("0.#", CultureInfo.InvariantCulture), x.Value.Idle.ToString("0.#", CultureInfo.InvariantCulture) });
                    return WriteFile(d, all);
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ai days: " + e.Message); return false; }
        }
        static List<string[]> ReadFile(DateTime d) { var f = FileOf(d); var l = new List<string[]>(); try { if (File.Exists(f)) foreach (var s in File.ReadAllLines(f)) { var c = s.Split(','); if (c.Length >= 7) l.Add(c); } } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } return l; }   /* null: it's there but couldn't be read */
        static bool WriteFile(DateTime d, List<string[]> all) { try { Directory.CreateDirectory(Ledger.Dir); SafeFile.WriteText(FileOf(d), string.Concat(all.OrderBy(r => r[0], StringComparer.Ordinal).ThenBy(r => r[1], StringComparer.Ordinal).Select(r => string.Join(",", r.Select(x => x.Replace(',', ' ')))).Select(z => z + "\r\n"))); return true; } catch (IOException e) { Program.Log("ai days: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("ai days: " + e.Message); } return false; }
        // per day and agent from a date on (today's from memory)
        public static List<Tuple<DateTime, string, D>> Since(DateTime from)
        {
            var r = new List<Tuple<DateTime, string, D>>();
            for (var m = new DateTime(from.Year, from.Month, 1); m <= DateTime.Today; m = m.AddMonths(1))
            {
                List<string[]> file; lock (fk) file = ReadFile(m); if (file == null) continue;
                foreach (var c in file)
                {
                    DateTime d; if (!DateTime.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d < from.Date || d == DateTime.Today) continue;
                    Func<int, double> P = i => { double v; return double.TryParse(c[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; };
                    r.Add(Tuple.Create(d, c[1], new D { Minutes = P(2), Wh = P(3), TokIn = P(4), TokOut = P(5), TokCached = P(6), Active = c.Length > 8 ? P(7) : double.NaN, Idle = c.Length > 8 ? P(8) : double.NaN }));
                }
            }
            lock (k) { Load(); if (day == DateTime.Today) foreach (var x in All()) r.Add(Tuple.Create(day, x.Key, Copy(x.Value))); }
            return r;
        }
        internal static void ResetForTest() { ResetForTest(false); }
        internal static void ResetForTest(bool fromDisk) { lock (k) { today = new Dictionary<string, D>(); unkept = new Dictionary<string, D>(); unsaved.Clear(); day = DateTime.Today; loaded = !fromDisk; } }
    }

    // money: the plans you pay for (a month each) and power at your price; all in your own currency
    // 21 Dec (Adeeb: "I've three separate plans, how do you count that ... let them write the plan name and price"): any number
    // of plans up to 20, any name, each optionally for some agents. The setting is "name|price[|agent,agent]" joined by ";";
    // the old "name|price" still reads. %, |, ; and , in a name are %-escaped.
    static class AiCost
    {
        public const int Max = 20;
        public sealed class Plan
        {
            public string Name = ""; public double Month; public List<string> Covers = new List<string>();   /* empty = all agents */
            public double Day { get { return Month * 12 / 365.0; } }
        }
        static string Esc(string s) { return (s ?? "").Replace("%", "%25").Replace("|", "%7C").Replace(";", "%3B").Replace(",", "%2C").Replace("\r", " ").Replace("\n", " "); }
        static string Unesc(string s) { return (s ?? "").Replace("%2C", ",").Replace("%3B", ";").Replace("%7C", "|").Replace("%25", "%"); }
        public static List<Plan> Read(string setting)
        {
            var l = new List<Plan>();
            foreach (var p in (setting ?? "").Split(';'))
            {
                var f = p.Split('|'); if (f.Length < 2) continue; double v;
                if (!double.TryParse(f[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0 || v >= 100000) continue;
                var pl = new Plan { Name = Unesc(f[0]).Trim(), Month = v }; if (pl.Name == "") pl.Name = "Plan";
                if (f.Length >= 3) pl.Covers = f[2].Split(',').Select(z => Unesc(z).Trim()).Where(z => z != "").Distinct(StringComparer.OrdinalIgnoreCase).Take(Agents.Defs.Length).ToList();
                l.Add(pl); if (l.Count >= Max) break;
            }
            return l;
        }
        public static string Write(IEnumerable<Plan> plans)
        {
            return string.Join(";", plans.Take(Max).Select(p => Esc(p.Name.Trim()) + "|" + Math.Round(p.Month, 2).ToString("0.##", CultureInfo.InvariantCulture) + (p.Covers.Count > 0 ? "|" + string.Join(",", p.Covers.Select(Esc)) : "")));
        }
        public static List<Plan> Plans() { return Read(Cfg.AiPlans); }
        // the saved setting as it's read back: "name|price..." entries kept as they are, a free-text part ("Claude Max 200") parsed
        public static string Load(string v)
        {
            var l = new List<Plan>();
            foreach (var part in (v ?? "").Split(';'))
                if (part.IndexOf('|') >= 0) l.AddRange(Read(part)); else l.AddRange(Read(Parse(part)));
            return Write(l);
        }
        // a price as typed: "20", "$20.50", "20,50 €" -> 20.5; NaN if it isn't one
        public static double Price(string s)
        {
            var m = System.Text.RegularExpressions.Regex.Match(s ?? "", @"^[\s$€£৳₹A-Za-z]*([0-9]+(?:[.,][0-9]{1,2})?)[\s$€£৳₹A-Za-z/.]*$");
            double v; if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0 || v >= 100000) return double.NaN;
            return v;
        }
        // each plan's money split onto agents. A plan for some agents goes to them by their time (equally when none has time);
        // a plan for all agents by every agent's time - with no time known it stays a shared amount
        public static Dictionary<string, double> Split(List<Plan> plans, IDictionary<string, double> minutes, Func<Plan, double> amount, out double shared)
        {
            var r = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); shared = 0;
            Func<string, double> M = a => { double v; return minutes != null && minutes.TryGetValue(a, out v) && v > 0 ? v : 0; };
            Action<string, double> add = (a, v) => { double o; r.TryGetValue(a, out o); r[a] = o + v; };
            foreach (var p in plans)
            {
                double amt = amount(p); if (amt <= 0) continue;
                var who = p.Covers.Count > 0 ? p.Covers : (minutes == null ? new List<string>() : minutes.Keys.Where(k => M(k) > 0).ToList());
                double sum = who.Sum(M);
                if (sum > 0) foreach (var a in who) { if (M(a) > 0) add(a, amt * M(a) / sum); }
                else if (p.Covers.Count > 0) foreach (var a in who) add(a, amt / who.Count);
                else shared += amt;
            }
            return r;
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
                l.Add(Esc(name) + "|" + v.ToString("0.##", CultureInfo.InvariantCulture)); if (l.Count >= Max) break;
            }
            return string.Join(";", l);
        }
        public static double PerDay() { return Plans().Sum(p => p.Month) * 12 / 365.0; }
        public static double PowerCost(double wh) { return Cfg.KwhPrice > 0 ? wh / 1000 * Cfg.KwhPrice : double.NaN; }
        public static string Money(double v) { return double.IsNaN(v) ? "-" : v.ToString(v < 10 ? "C2" : "C0", CultureInfo.CurrentCulture); }
    }
}
