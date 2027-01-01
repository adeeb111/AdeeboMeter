// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "for gaming and AI we need more GPU visibility" - "build all"): one reader of the graphics card for every
    // page - My PC › GPU, the passport, All apps, AI & Agents, Gamer, the widget, Flow, the Terminal and the assistants.
    // Windows' own GPU counters (busy per engine, memory per card and per program) need no admin; temperature, power, clocks,
    // the fan, the slot link and what holds the card back come only from NVIDIA's own nvidia-smi, where it is installed.
    // Nothing is set, nothing is controlled. It reads only when something asks (Touch), and once a minute for History.
    static class GpuNow
    {
        internal sealed class App { public string Name = ""; public int Pid; public double Busy, DedMb; }
        internal sealed class Card { public long Luid; public string Name = ""; public bool Integrated; public double DedTotalMb = double.NaN, SharedTotalMb = double.NaN, DedUsedMb = double.NaN, SharedUsedMb = double.NaN, Busy = double.NaN; public readonly Dictionary<string, double> Eng = new Dictionary<string, double>(StringComparer.Ordinal); public readonly Dictionary<int, double> PidBusy = new Dictionary<int, double>(), Pid3D = new Dictionary<int, double>(); internal readonly Dictionary<int, Dictionary<string, double>> PidEng = new Dictionary<int, Dictionary<string, double>>(); }
        internal sealed class Snap
        {
            public readonly List<Card> Cards = new List<Card>();   /* every card (built-in and dedicated) - the main one's numbers are also below */
            public readonly Dictionary<int, double> PidBusy = new Dictionary<int, double>(), PidMem = new Dictionary<int, double>(), PidMemMain = new Dictionary<int, double>();   /* per process: busiest engine on any card; GPU memory on every card / the main card */
            public double NvBusy = double.NaN;   /* nvidia-smi's own utilization.gpu */
            public DateTime At; public string Name = ""; public long Luid; public bool Integrated, Real, Full;   /* Full: engines and nvidia-smi read too (else memory only - Busy not known) */
            public double DedTotalMb = double.NaN, SharedTotalMb = double.NaN, DedUsedMb = double.NaN, SharedUsedMb = double.NaN, Busy = double.NaN;
            public readonly Dictionary<string, double> Eng = new Dictionary<string, double>(StringComparer.Ordinal);   /* 3D, Compute, Decode, Encode, Copy: % busy */
            public readonly List<App> Apps = new List<App>();   /* by memory held, then busy */
            public bool Nv; public double TempC = double.NaN, Watts = double.NaN, WattLimit = double.NaN, Clk = double.NaN, ClkMax = double.NaN, MemClk = double.NaN, MemClkMax = double.NaN, Fan = double.NaN;
            public int LinkGen, LinkWidth, MaxGen, MaxWidth; public string Held = "", Driver = ""; public int Rebar = -1;   /* Held: "" not known, none, idle, power, heat, hardware */
            public bool NvCard;   /* an NVIDIA card: nvidia-smi could read its sensors */
            public bool NeedsSmi() { return NvCard && !Nv; }   /* QA-021: only then is "needs nvidia-smi" true */
            public double HeldMb() { return Integrated ? SharedUsedMb : DedUsedMb; }   /* the memory the card uses - a built-in one borrows the PC's */
            public double RoomMb() { return Integrated ? SharedTotalMb : DedTotalMb; }
            public double FreeMb() { return double.IsNaN(DedTotalMb) || double.IsNaN(DedUsedMb) ? double.NaN : Math.Max(0, DedTotalMb - DedUsedMb); }
            public double MemPct() { return double.IsNaN(DedTotalMb) || DedTotalMb <= 0 || double.IsNaN(DedUsedMb) ? double.NaN : 100 * DedUsedMb / DedTotalMb; }
            // full AND spilled: a game or a model fills the card on purpose. Short only when 1 GB or more had to move into the PC's own memory (as PcRecord.GpuShort)
            public bool Short() { return !Integrated && Spilled(DedUsedMb, DedTotalMb, SharedUsedMb); }
            // on fewer lanes than it can use. The speed of a lane isn't judged: a card lowers it by itself, also at light work. On a laptop 8 lanes are by design
            public bool Narrow(bool laptop) { return !Integrated && !laptop && LinkWidth > 0 && LinkWidth < MaxWidth && Busy >= NarrowBusy; }
            public bool Hot() { return Held == "heat" || TempC >= Limits.GpuHotC; }
        }
        internal const double NarrowBusy = 80;
        internal static bool Spilled(double usedMb, double totalMb, double sharedMb) { return totalMb > 0 && 100 * usedMb / totalMb >= Limits.GpuMemFull && !(sharedMb < 1024); }
        static volatile Snap last; static volatile bool busy; static DateTime touched = DateTime.MinValue; static readonly object k = new object();
        internal static bool Testing; internal static Snap TestSnap;
        public static Snap Last { get { return Testing ? TestSnap : last; } }
        // a page, the widget or Gamer says "I'm showing it" - the next ticks keep it fresh (every everySec) while it is asked for
        // 21 Dec (idle cost): the pages ask every 5 s, the widget's tile every 10 s; a light read (memory only) counts as stale
        public static void Touch() { Touch(ReadEvery); }
        public static void Touch(int everySec) { touched = DateTime.UtcNow; var l = last; if (l == null || !l.Full || Clock.Age(l.At).TotalSeconds >= everySec) Refresh(); }
        public static bool Wanted { get { return (DateTime.UtcNow - touched).TotalSeconds < 15; } }
        // 21 Dec (idle cost): a full read (engines sampled 600 ms apart, nvidia-smi) only while something shows the card (Wanted);
        // otherwise - the agents' tick, AppTrack, Keep - a light read: the memory categories only, as MemNow
        public static void Refresh(Action done = null)
        {
            if (Testing || busy) return; busy = true; bool full = Wanted;
            Task.Factory.StartNew(() =>
            {
                try { var s = Read(full); if (s != null) { last = s; Ring(s); } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu now: " + e.Message); }
                finally { busy = false; }
                if (done != null) try { done(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            }, TaskCreationOptions.LongRunning);
        }
        // 21 Dec (duplicate reads): the last read if it is fresh enough, never waiting - a stale one asks for a new read in the
        // background (the agents' tick, AppTrack's minute); null when there is none that recent
        public static Snap Fresh(int maxSec)
        {
            var l = Last; if (l != null && Clock.Age(l.At).TotalSeconds <= maxSec) return l;
            Refresh(); return l != null && Clock.Age(l.At).TotalSeconds <= maxSec * 3 ? l : null;
        }
        // for a verdict: no older than maxSec (a stale one asks for a new read and says "not known" this time)
        public static Snap Within(int maxSec)
        {
            var l = Last; if (l != null && Clock.Age(l.At).TotalSeconds <= maxSec) return l;
            Refresh(); return null;
        }
        // one answer now, for the Terminal and the assistants (on their own thread): fresh if older than maxSec
        public static Snap Get(int maxSec)
        {
            if (Testing) return TestSnap;
            var l = last; if (l != null && l.Full && Clock.Age(l.At).TotalSeconds <= maxSec) return l;   /* a light read has no busy % - read it all */
            lock (k) { l = last; if (l != null && l.Full && Clock.Age(l.At).TotalSeconds <= maxSec) return l; var s = Read(true); if (s != null) { last = s; Ring(s); } return s; }
        }
        static Snap ReadLight() { lock (k) { var s = Read(false); if (s != null) { last = s; Ring(s); } return s; } }

        // ---------------------------------------------------------------- the read
        static long LuidOf(string n) { var m = Regex.Match(n, @"luid_0x([0-9a-fA-F]{8})_0x([0-9a-fA-F]{8})"); return m.Success ? (long.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) << 32) | long.Parse(m.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : -1; }
        // one engine of one card: "luid_..._phys_0_eng_3" (the group's name when Windows didn't number it)
        static string EngKey(string inst, long luid, string grp) { var m = Regex.Match(inst, @"phys_(\d+)_eng_(\d+)"); return luid.ToString(CultureInfo.InvariantCulture) + "|" + (m.Success ? m.Groups[1].Value + "|" + m.Groups[2].Value : grp); }
        static int PidOf(string n) { var m = Regex.Match(n, @"pid_(\d+)_"); int p; return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out p) ? p : -1; }
        internal static string EngOf(string inst)
        {
            var m = Regex.Match(inst, @"engtype_([A-Za-z0-9]+)"); if (!m.Success) return "";
            string t = m.Groups[1].Value;
            if (t.StartsWith("3D", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Graphics", StringComparison.OrdinalIgnoreCase)) return "3D";
            if (t.StartsWith("Compute", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Cuda", StringComparison.OrdinalIgnoreCase)) return "Compute";
            if (t.StartsWith("VideoDecode", StringComparison.OrdinalIgnoreCase) || t.StartsWith("VideoCodec", StringComparison.OrdinalIgnoreCase)) return "Decode";
            if (t.StartsWith("VideoEncode", StringComparison.OrdinalIgnoreCase)) return "Encode";
            if (t.StartsWith("Copy", StringComparison.OrdinalIgnoreCase)) return "Copy";
            return "";
        }
        // 21 Dec: kept by pid AND the process's start time - a reused pid gets its new name; a failed lookup isn't kept
        static readonly Dictionary<int, KeyValuePair<long, string>> names = new Dictionary<int, KeyValuePair<long, string>>();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        static long StartOf(int pid)
        {
            try
            {
                IntPtr h = Native.OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return 0;   /* PROCESS_QUERY_LIMITED_INFORMATION */
                try { long c, e, kt, u; return GetProcessTimes(h, out c, out e, out kt, out u) ? c : 0; } finally { Native.CloseHandle(h); }
            }
            catch (EntryPointNotFoundException) { return 0; }
        }
        internal static string NameOf(int pid)
        {
            long start = StartOf(pid); KeyValuePair<long, string> kv;
            lock (names) if (start != 0 && names.TryGetValue(pid, out kv) && kv.Key == start) return kv.Value;
            string nm = null;
            try { using (var p = Process.GetProcessById(pid)) nm = p.ProcessName; } catch (ArgumentException) { } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            if (nm == null) return "pid " + pid.ToString(CultureInfo.InvariantCulture);
            if (start != 0) lock (names) { if (names.Count > 2000) names.Clear(); names[pid] = new KeyValuePair<long, string>(start, nm); }
            return nm;
        }
        static long askedLuid;   /* the card whose id Windows' counters didn't have: the specs are read again once for it */
        static Snap Read(bool full)
        {
            HwSpecs.Specs hs; try { hs = HwSpecs.Get(); } catch (TimeoutException) { return null; }
            var real = hs.Gpus.Where(g => !g.Software).ToList();
            var main = real.Where(g => !g.Integrated).OrderByDescending(g => g.DedicatedMb).FirstOrDefault() ?? real.FirstOrDefault();
            var s = new Snap { At = DateTime.Now, Full = full };
            if (main == null) return s;
            s.Real = true; s.Name = main.Name; s.Luid = main.Luid; s.Integrated = main.Integrated; s.DedTotalMb = main.DedicatedMb; s.SharedTotalMb = main.SharedMb; s.NvCard = main.Vendor == 0x10DE || main.Name.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0;
            s.LinkGen = main.LinkGen; s.LinkWidth = main.LinkWidth; s.MaxGen = main.MaxGen; s.MaxWidth = main.MaxWidth;
            foreach (var g in real) s.Cards.Add(new Card { Luid = g.Luid, Name = g.Name, Integrated = g.Integrated, DedTotalMb = g.DedicatedMb, SharedTotalMb = g.SharedMb });
            Func<long, Card> CardOf = l => s.Cards.FirstOrDefault(c => c.Luid == l);
            var byPid = new Dictionary<int, Dictionary<string, double>>(); var mainPid = new Dictionary<int, Dictionary<string, double>>();
            bool memListed = false;
            if (full) try
            {
                if (PerformanceCounterCategory.Exists("GPU Engine"))
                {
                    var cat = new PerformanceCounterCategory("GPU Engine"); var d1 = cat.ReadCategory()["Utilization Percentage"]; Thread.Sleep(600); var d2 = cat.ReadCategory()["Utilization Percentage"];
                    // 21 Dec: summed over processes within ONE engine (luid + phys + eng index), then the busiest engine of each group -
                    // two decode engines at 30% each are 30% "Video decode", not 60%
                    var engSum = new Dictionary<string, double>(StringComparer.Ordinal); var engOf = new Dictionary<string, Tuple<long, string>>(StringComparer.Ordinal);
                    var pidSum = new Dictionary<string, double>(StringComparer.Ordinal); var pidOf = new Dictionary<string, Tuple<int, long, string>>(StringComparer.Ordinal);
                    var has = new HashSet<Tuple<long, string>>();   /* QA-026: the engine groups Windows lists, busy or not */
                    if (d1 != null && d2 != null)
                        foreach (System.Diagnostics.InstanceData i2 in d2.Values)
                        {
                            if (!d1.Contains(i2.InstanceName)) continue;
                            string e = EngOf(i2.InstanceName); if (e == "") continue; long l = LuidOf(i2.InstanceName);
                            double x; try { x = CounterSample.Calculate(d1[i2.InstanceName].Sample, i2.Sample); } catch (InvalidOperationException) { continue; }
                            if (double.IsNaN(x)) continue; has.Add(Tuple.Create(l, e)); if (x <= 0) continue;
                            string ek = EngKey(i2.InstanceName, l, e); double so; engSum.TryGetValue(ek, out so); engSum[ek] = so + x; engOf[ek] = Tuple.Create(l, e);
                            int pid = PidOf(i2.InstanceName); if (pid <= 0) continue;
                            string pk = pid.ToString(CultureInfo.InvariantCulture) + "|" + ek; double ps; pidSum.TryGetValue(pk, out ps); pidSum[pk] = ps + x; pidOf[pk] = Tuple.Create(pid, l, e);
                        }
                    Action<Dictionary<string, double>, string, double> Top = (dd, en, v) => { double o; if (!dd.TryGetValue(en, out o) || v > o) dd[en] = v; };
                    foreach (var kv in engSum) { var card = CardOf(engOf[kv.Key].Item1); if (card != null) Top(card.Eng, engOf[kv.Key].Item2, Math.Min(100, kv.Value)); }
                    foreach (var kv in pidSum)
                    {
                        var w = pidOf[kv.Key]; int pid = w.Item1; long l = w.Item2; string e = w.Item3; double x = Math.Min(100, kv.Value); var card = CardOf(l);
                        if (card != null) { Dictionary<string, double> ce; if (!card.PidEng.TryGetValue(pid, out ce)) card.PidEng[pid] = ce = new Dictionary<string, double>(); Top(ce, e, x); }
                        foreach (var tgt in l == main.Luid ? new[] { byPid, mainPid } : new[] { byPid })
                        { Dictionary<string, double> pe; if (!tgt.TryGetValue(pid, out pe)) tgt[pid] = pe = new Dictionary<string, double>(); Top(pe, e, x); }
                    }
                    foreach (var he in has) { var card = CardOf(he.Item1); if (card != null && !card.Eng.ContainsKey(he.Item2)) card.Eng[he.Item2] = 0; }   /* listed and idle: 0 - not listed: not there, never 0 */
                    foreach (var c in s.Cards) { c.Busy = has.Count == 0 ? double.NaN : c.Eng.Count == 0 ? 0 : c.Eng.Values.Max(); foreach (var kv in c.PidEng) { c.PidBusy[kv.Key] = kv.Value.Values.Max(); double d3; if (kv.Value.TryGetValue("3D", out d3)) c.Pid3D[kv.Key] = d3; } c.PidEng.Clear(); }   /* as Task Manager: the busiest engine */
                    var mc = CardOf(main.Luid); if (mc != null) { foreach (var kv in mc.Eng) s.Eng[kv.Key] = kv.Value; s.Busy = mc.Busy; }
                    foreach (var kv in byPid) s.PidBusy[kv.Key] = kv.Value.Values.Max();   /* per program, as Task Manager: its busiest engine */
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu engines: " + e.Message); }
            try
            {
                if (PerformanceCounterCategory.Exists("GPU Adapter Memory"))
                {
                    var mem = new PerformanceCounterCategory("GPU Adapter Memory").ReadCategory();
                    var dc = mem["Dedicated Usage"]; if (dc != null) foreach (System.Diagnostics.InstanceData i in dc.Values) { memListed = true; var c = CardOf(LuidOf(i.InstanceName)); if (c != null) c.DedUsedMb = (double.IsNaN(c.DedUsedMb) ? 0 : c.DedUsedMb) + i.RawValue / 1048576.0; }
                    var sc = mem["Shared Usage"]; if (sc != null) foreach (System.Diagnostics.InstanceData i in sc.Values) { var c = CardOf(LuidOf(i.InstanceName)); if (c != null) c.SharedUsedMb = (double.IsNaN(c.SharedUsedMb) ? 0 : c.SharedUsedMb) + i.RawValue / 1048576.0; }
                    var m0 = CardOf(main.Luid); if (m0 != null) { s.DedUsedMb = m0.DedUsedMb; s.SharedUsedMb = m0.SharedUsedMb; }   /* not reported stays not known */
                }
                if (PerformanceCounterCategory.Exists("GPU Process Memory"))
                {
                    var pm = new PerformanceCounterCategory("GPU Process Memory").ReadCategory()["Dedicated Usage"];
                    if (pm != null) foreach (System.Diagnostics.InstanceData i in pm.Values)
                    {
                        int pid = PidOf(i.InstanceName); if (pid <= 0) continue;
                        double mb = i.RawValue / 1048576.0; if (mb < 1) continue;
                        double o; s.PidMem.TryGetValue(pid, out o); s.PidMem[pid] = o + mb;   /* every card */
                        if (LuidOf(i.InstanceName) == main.Luid) { double om; s.PidMemMain.TryGetValue(pid, out om); s.PidMemMain[pid] = om + mb; }
                    }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu memory: " + e.Message); }
            // the same program in several processes (Chrome, a game's launcher) is one line - on the main card
            var pids = new HashSet<int>(mainPid.Keys.Concat(s.PidMemMain.Keys));
            foreach (var g in pids.Select(p => new App { Pid = p, Busy = mainPid.ContainsKey(p) ? mainPid[p].Values.Max() : 0, DedMb = s.PidMemMain.ContainsKey(p) ? s.PidMemMain[p] : 0 }).Where(a => a.DedMb >= 16 || a.Busy >= 1).GroupBy(a => NameOf(a.Pid), StringComparer.OrdinalIgnoreCase))
                s.Apps.Add(new App { Name = g.Key, Pid = g.First().Pid, Busy = Math.Min(100, g.Sum(a => a.Busy)), DedMb = g.Sum(a => a.DedMb) });
            s.Apps.Sort((a, b) => b.DedMb != a.DedMb ? b.DedMb.CompareTo(a.DedMb) : b.Busy.CompareTo(a.Busy));
            // 21 Dec: after a driver update a card gets a new id (LUID) while the specs still hold the old one - none of Windows' counters
            // are its, so it isn't "resting": not known, and the specs are read again
            foreach (var c in s.Cards.Where(c => c.Eng.Count == 0 && double.IsNaN(c.DedUsedMb) && double.IsNaN(c.SharedUsedMb))) { c.Busy = double.NaN; if (c.Luid == main.Luid) s.Busy = double.NaN; }
            if (memListed && double.IsNaN(s.DedUsedMb) && double.IsNaN(s.SharedUsedMb) && askedLuid != main.Luid) { askedLuid = main.Luid; HwSpecs.Again(); }
            if (full && s.NvCard) Nvidia(s);   /* a light read: no nvidia-smi */
            return s;
        }
        // 21 Dec (the duplicate-reads audit): the card's memory in use and its size for callers that need only that (readiness,
        // can_i_start, snapshot, anomalies, the agents' tick) - the last full read when fresh enough, else one cheap read of
        // "GPU Adapter Memory" (no engine sampling, no nvidia-smi). {used MB, total MB}; NaN = not known
        static DateTime memAt = DateTime.MinValue; static double[] memLast;
        public static double[] MemNow(int maxSec)
        {
            var l = Last; if (l != null && l.Real && Clock.Age(l.At).TotalSeconds <= maxSec) return new[] { l.DedUsedMb, l.DedTotalMb };
            if (Testing) return new[] { double.NaN, double.NaN };
            if (memLast != null && (DateTime.UtcNow - memAt).TotalSeconds <= maxSec) return memLast;
            double used = double.NaN, total = double.NaN;
            try
            {
                var hs = HwSpecs.Get(); var main = hs.Gpus.Where(g => !g.Software && !g.Integrated).OrderByDescending(g => g.DedicatedMb).FirstOrDefault() ?? hs.Gpus.FirstOrDefault(g => !g.Software);
                if (main != null)
                {
                    total = main.DedicatedMb;
                    if (PerformanceCounterCategory.Exists("GPU Adapter Memory"))
                    {
                        var dc = new PerformanceCounterCategory("GPU Adapter Memory").ReadCategory()["Dedicated Usage"];
                        if (dc != null) { double u = 0; bool any = false; foreach (System.Diagnostics.InstanceData i in dc.Values) if (LuidOf(i.InstanceName) == main.Luid) { u += i.RawValue / 1048576.0; any = true; } if (any) used = u; }
                    }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu mem: " + e.Message); }
            memLast = new[] { used, total }; memAt = DateTime.UtcNow; return memLast;
        }

        // ---------------------------------------------------------------- NVIDIA's own nvidia-smi (temperature, power, clocks, fan, link, what holds it back)
        static string smi; static DateTime nvAt = DateTime.MinValue; static string nvLast; static bool oldNames;
        internal static string SmiPath()
        {
            if (smi == null) { smi = ""; foreach (var p in new[] { Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\nvidia-smi.exe"), Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\NVIDIA Corporation\NVSMI\nvidia-smi.exe") }) if (File.Exists(p)) { smi = p; break; } }
            return smi;
        }
        const string NewQ = "temperature.gpu,power.draw,power.limit,clocks.gr,clocks.max.gr,clocks.mem,clocks.max.mem,fan.speed,pcie.link.gen.gpucurrent,pcie.link.width.current,pcie.link.gen.max,pcie.link.width.max,clocks_event_reasons.active,driver_version,utilization.gpu,name,pci.bus_id";
        const string OldQ = "temperature.gpu,power.draw,power.limit,clocks.gr,clocks.max.gr,clocks.mem,clocks.max.mem,fan.speed,pcie.link.gen.current,pcie.link.width.current,pcie.link.gen.max,pcie.link.width.max,clocks_throttle_reasons.active,driver_version,utilization.gpu,name,pci.bus_id";
        static string Smi(string args)
        {
            var psi = new ProcessStartInfo(SmiPath(), args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            using (var p = Process.Start(psi))
            {
                var t = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(4000)) { try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } return null; }
                return t.Wait(1000) ? t.Result : null;
            }
        }
        static void Nvidia(Snap s)
        {
            if (SmiPath() == "") return;
            try
            {
                if (nvLast == null || (DateTime.UtcNow - nvAt).TotalSeconds >= 4)
                {
                    nvAt = DateTime.UtcNow;
                    string o = Smi("--query-gpu=" + (oldNames ? OldQ : NewQ) + " --format=csv,noheader,nounits");
                    if (o != null && !oldNames && (o.IndexOf("not a valid field", StringComparison.OrdinalIgnoreCase) >= 0 || o.IndexOf("Invalid", StringComparison.OrdinalIgnoreCase) >= 0)) { oldNames = true; o = Smi("--query-gpu=" + OldQ + " --format=csv,noheader,nounits"); }
                    nvLast = o;
                    if (s.Rebar < 0 && rebar == -2) { var one = NvRow(nvLast, s.Name); if (one != null) rebar = Rebar(one.Length > 16 ? one[16] : ""); }
                }
                var row = NvRow(nvLast, s.Name); if (row == null) return;
                Parse(s, row); s.Rebar = rebar < 0 ? -1 : rebar;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("nvidia-smi: " + e.Message); }
        }
        // 21 Dec: one line a card, and the first isn't always the card shown (two NVIDIA cards: the older one's temperature and power
        // were given as the big one's). The line with this card's name; one card: its line; no name fits: none - not another card's
        internal static string[] NvRow(string o, string name)
        {
            var rows = (o ?? "").Split('\n').Select(l => l.Split(',').Select(z => z.Trim()).ToArray()).Where(c => c.Length >= 14).ToList();
            if (rows.Count <= 1) return rows.FirstOrDefault();
            Func<string, string> bare = n => (n ?? "").Trim().StartsWith("NVIDIA ", StringComparison.OrdinalIgnoreCase) ? n.Trim().Substring(7).Trim() : (n ?? "").Trim();
            return rows.FirstOrDefault(c => c.Length > 15 && string.Equals(bare(c[15]), bare(name), StringComparison.OrdinalIgnoreCase));
        }
        static int rebar = -2;
        static int Rebar(string bus)
        {
            try
            {
                string o = Smi((Regex.IsMatch(bus, @"^[0-9A-Fa-f:.]+$") ? "-i " + bus + " " : "") + "-q -d MEMORY"); if (o == null) return -1;
                int i = o.IndexOf("BAR1", StringComparison.OrdinalIgnoreCase); if (i < 0) return -1;
                var m = Regex.Match(o.Substring(i), @"Total\s*:\s*(\d+)\s*MiB"); int mb;
                return m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out mb) ? (mb > 256 ? 1 : 0) : -1;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return -1; }
        }
        static double N(string[] c, int i) { double v; return c != null && i < c.Length && double.TryParse(c[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        internal static void Parse(Snap s, string[] c)
        {
            if (c == null || c.Length < 14) return;
            s.Nv = true; s.TempC = N(c, 0); s.Watts = N(c, 1); s.WattLimit = N(c, 2); s.Clk = N(c, 3); s.ClkMax = N(c, 4); s.MemClk = N(c, 5); s.MemClkMax = N(c, 6); s.Fan = N(c, 7);
            double g = N(c, 8), w = N(c, 9), mg = N(c, 10), mw = N(c, 11);
            if (!double.IsNaN(g) && !double.IsNaN(w)) { s.LinkGen = (int)g; s.LinkWidth = (int)w; }
            if (!double.IsNaN(mg) && !double.IsNaN(mw)) { s.MaxGen = (int)mg; s.MaxWidth = (int)mw; }
            s.Held = HeldBy(c[12]); s.Driver = c[13]; s.NvBusy = N(c, 14);   /* field 15 (21 Dec): appended, so a 14-field line still reads */
        }
        // the active reasons the clocks are held down: a bit mask
        internal static string HeldBy(string hex)
        {
            ulong v; string h = (hex ?? "").Trim(); if (h.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) h = h.Substring(2);
            if (!ulong.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return "";
            if ((v & 0x60) != 0) return "heat";              /* software or hardware thermal slowdown */
            if ((v & 0x84) != 0) return "power";             /* the power cap, or the power brake */
            if ((v & 0x08) != 0) return "hardware";          /* the card slowed itself (heat or power at the board) */
            if ((v & 0x01) != 0) return "idle";              /* nothing to do: clocks down to save power */
            return "none";
        }

        // ---------------------------------------------------------------- the last few minutes, while something shows it (ReadEvery apart)
        internal const int ReadEvery = 5, RecentMin = 10;   /* seconds between a page's readings; minutes "The last few minutes" goes back */
        static readonly List<Pt> ring = new List<Pt>();
        static void Ring(Snap s) { if (s.Real) lock (ring) { ring.Add(PtOf(s)); TrimRecent(ring, DateTime.Now); } }
        public static List<Pt> Recent() { lock (ring) { TrimRecent(ring, DateTime.Now); return ring.ToList(); } }
        // by time, not by count (QA-020) - and nothing dated after now
        internal static void TrimRecent(List<Pt> l, DateTime now) { l.RemoveAll(p => p.T > now || (now - p.T).TotalMinutes > RecentMin); if (l.Count > 600) l.RemoveRange(0, l.Count - 600); }

        // ---------------------------------------------------------------- History: one line a minute, kept 7 days
        internal static string HistFile { get { return Path.Combine(Ledger.Dir, "gpu-history.txt"); } }
        internal static string HistOverride;
        static string HF { get { return HistOverride ?? HistFile; } }
        static DateTime pruneAt = DateTime.MinValue, memSaid = DateTime.MinValue, hotSaid = DateTime.MinValue;
        // once a minute from AppCtx: a quick read (if nothing showed it lately), one line kept, and History told when it is nearly
        // full or held back by heat (at most every 30 minutes each)
        public static void Keep()
        {
            if (!Cfg.GpuHistory) return;
            var s = last; if (s == null || Clock.Age(s.At).TotalSeconds > 50) { s = Wanted ? Get(0) : ReadLight(); }   /* 21 Dec (idle cost): nothing shows the card - memory only, no engine sampling, no nvidia-smi */
            if (s == null || !s.Real) return;
            bool fresh = s.Full && Clock.Age(s.At).TotalSeconds <= 50;   /* busy, heat and watts only from a fresh full read */
            if (Save(LineOf(s, fresh)) && Clock.Age(pruneAt).TotalHours >= 6)
            {
                pruneAt = DateTime.Now;
                try { Prune(DateTime.Now); } catch (IOException e) { Program.Log("gpu history, shortening: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("gpu history, shortening: " + e.Message); }
            }
            double mp = s.MemPct();
            if (!s.Integrated && mp >= Limits.GpuMemFull && (DateTime.Now - memSaid).TotalMinutes >= 30)
            {
                memSaid = DateTime.Now;
                Notes.Log("hardware", 1, "Graphics memory nearly full: " + Gb(s.DedUsedMb) + " of " + Gb(s.DedTotalMb) + (s.Apps.Count > 0 ? " - " + string.Join(", ", s.Apps.Take(3).Select(a => a.Name + " " + Gb(a.DedMb))) : ""), "", "gpu");
            }
            if (s.Hot() && (DateTime.Now - hotSaid).TotalMinutes >= 30)
            {
                hotSaid = DateTime.Now;
                Notes.Log("hardware", 1, "Graphics card held back by heat" + (double.IsNaN(s.TempC) ? "" : " at " + Math.Round(s.TempC).ToString(CultureInfo.InvariantCulture) + "°C") + (double.IsNaN(s.Fan) ? "" : ", fan " + Math.Round(s.Fan).ToString(CultureInfo.InvariantCulture) + "%"), "", "gpu");
            }
        }
        // QA-035: twice in a row it couldn't be saved - the GPU page says so until a line is kept again; the log hears it at most every 30 minutes
        const string Stamp = "yyyy-MM-ddTHH:mm"; static int saveFails; static DateTime saveSaid = DateTime.MinValue;
        internal static bool SaveFailing { get { return System.Threading.Volatile.Read(ref saveFails) >= 2; } }
        internal static bool Save(string line)
        {
            string why;
            try { Directory.CreateDirectory(Path.GetDirectoryName(HF)); File.AppendAllText(HF, line + "\n"); System.Threading.Volatile.Write(ref saveFails, 0); return true; }
            catch (IOException e) { why = e.Message; } catch (UnauthorizedAccessException e) { why = e.Message; }
            Interlocked.Increment(ref saveFails);
            if (SaveFailing && Clock.Age(saveSaid).TotalMinutes >= 30) { saveSaid = DateTime.Now; Program.Log("gpu history not saved: " + why); }
            return false;
        }
        static string F(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        internal static string Gb(double mb) { return double.IsNaN(mb) ? "?" : mb >= 1024 ? (mb / 1024).ToString(mb >= 10240 ? "0" : "0.0", CultureInfo.InvariantCulture) + " GB" : Math.Round(mb).ToString(CultureInfo.InvariantCulture) + " MB"; }
        // QA-032: written beside the file, checked, then put in its place - a failed rewrite leaves the kept lines as they were
        internal static void Prune(DateTime now)
        {
            if (!File.Exists(HF)) return; var keep = now.AddDays(-7).ToString(Stamp, CultureInfo.InvariantCulture);
            var lines = File.ReadAllLines(HF); var kept = lines.Where(l => l.Length >= 16 && string.CompareOrdinal(l.Substring(0, 16), keep) >= 0).ToArray();
            if (kept.Length == lines.Length) return;
            string tmp = HF + ".tmp";
            try
            {
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                using (var w = new StreamWriter(f, new System.Text.UTF8Encoding(false))) { foreach (var l in kept) w.Write(l + "\n"); w.Flush(); f.Flush(true); }
                if (File.ReadLines(tmp).Count() != kept.Length) throw new IOException("the shortened copy came out incomplete");
                Program.ReplaceFile(tmp, HF);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        // QA-034: Adapter "" = a line from before the card was kept (its memory can't be told apart from another card's)
        internal sealed class Pt { public DateTime T; public double Busy = double.NaN, MemMb = double.NaN, TempC = double.NaN, Watts = double.NaN, CapMb = double.NaN, SharedMb = double.NaN; public string Top = "", Adapter = ""; }
        internal static string AdapterKey(string name) { return (name ?? "").Replace(',', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim(); }
        static Pt PtOf(Snap s) { return new Pt { T = s.At, Busy = s.Busy, MemMb = s.DedUsedMb, SharedMb = s.SharedUsedMb, CapMb = s.RoomMb(), TempC = s.TempC, Watts = s.Watts, Adapter = AdapterKey(s.Name) }; }
        // time, busy, dedicated MB, heat, watts, the top programs, then (QA-034) the card, its memory in MB and the borrowed MB
        internal static string LineOf(Snap s, bool fresh)
        {
            string top = string.Join(" ", s.Apps.Take(3).Select(a => a.Name.Replace(' ', '_').Replace(',', '_') + ":" + Math.Round(a.DedMb).ToString(CultureInfo.InvariantCulture)));
            return string.Join(",", s.At.ToString(Stamp, CultureInfo.InvariantCulture), F(fresh ? s.Busy : double.NaN), F(s.DedUsedMb), F(fresh ? s.TempC : double.NaN), F(fresh ? s.Watts : double.NaN), top, AdapterKey(s.Name), F(s.RoomMb()), F(s.SharedUsedMb));
        }
        internal static Pt LinePt(string l)
        {
            var c = l.TrimEnd('\r').Split(','); DateTime t;
            if (c.Length < 5 || !DateTime.TryParseExact(c[0], Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return null;
            return new Pt { T = t, Busy = N(c, 1), MemMb = N(c, 2), TempC = N(c, 3), Watts = N(c, 4), Top = c.Length > 5 ? c[5] : "", Adapter = c.Length > 6 ? c[6] : "", CapMb = N(c, 7), SharedMb = N(c, 8) };
        }
        public static List<Pt> History(DateTime from) { bool failed; return History(from, DateTime.Now, out failed); }
        // from..to, oldest first; a line dated after "to" (the clock was wrong, or went back) is left out (QA-033)
        internal static List<Pt> History(DateTime from, DateTime to, out bool failed)
        {
            var r = new List<Pt>(); failed = false;
            try
            {
                if (!File.Exists(HF)) return r;
                string a = from.ToString(Stamp, CultureInfo.InvariantCulture), b = to.ToString(Stamp, CultureInfo.InvariantCulture); bool sorted = true;
                foreach (var l in Tail(HF, a, (long)Math.Max(0, Math.Min(20000, (to - from).TotalMinutes)) * 160))
                {
                    if (l.Length < 16 || string.CompareOrdinal(l, 0, a, 0, 16) < 0 || string.CompareOrdinal(l, 0, b, 0, 16) > 0) continue;
                    var p = LinePt(l); if (p == null || p.T < from || p.T > to) continue;
                    if (r.Count > 0 && p.T < r[r.Count - 1].T) sorted = false; r.Add(p);
                }
                if (!sorted) r = r.OrderBy(p => p.T).ToList();
            }
            catch (IOException) { failed = true; } catch (UnauthorizedAccessException) { failed = true; }
            return r;
        }
        // QA-031: only the end of the file - enough for the time asked, more while its first line is still inside that time
        const int TailMin = 65536, TailMax = 16 << 20;
        static string[] Tail(string path, string fromKey, long guess)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = f.Length;
                for (long want = Math.Min(TailMax, Math.Max(TailMin, guess)); ; want = Math.Min(TailMax, want * 4))
                {
                    long at = Math.Max(0, len - want); var buf = new byte[(int)(len - at)]; f.Position = at; int got = 0, n;
                    while (got < buf.Length && (n = f.Read(buf, got, buf.Length - got)) > 0) got += n;
                    var ls = System.Text.Encoding.UTF8.GetString(buf, 0, got).Split('\n'); if (at == 0) return ls;
                    ls[0] = "";   /* cut in the middle */
                    string first = ls.FirstOrDefault(l => l.Length >= 16 && l[4] == '-' && l[13] == ':');
                    if (want >= TailMax || (first != null && string.CompareOrdinal(first, 0, fromKey, 0, 16) < 0)) return ls;
                }
            }
        }
        // ---------------------------------------------------------------- what the page's chart and low / usual / high are made from
        internal sealed class View { public string Key = ""; public DateTime At; public bool Failed; public double GapSec; public DateTime[] T = new DateTime[0]; public double[] Busy = new double[0], Mem = new double[0], StBusy, StTemp, StMem; public bool Any; }   /* Busy, Mem: 0..1; At: the right edge */
        // one card's readings: another card's lines are left out; memory only from lines that say whose it is, against the memory that
        // card had then - what it borrows for a built-in one, its own for the rest (QA-018, QA-034)
        internal static View Build(List<Pt> all, string adapter, bool integrated, string key, DateTime at, double gapSec)
        {
            string me = AdapterKey(adapter); var p = all.Where(z => z.Adapter == "" || z.Adapter == me).ToList();
            Func<Pt, double> mem = z => z.Adapter == "" ? double.NaN : integrated ? z.SharedMb : z.MemMb;
            var v = new View { Key = key, At = at, GapSec = gapSec, T = p.Select(z => z.T).ToArray(), Busy = p.Select(z => z.Busy / 100).ToArray(), Mem = p.Select(z => z.CapMb > 0 ? mem(z) / z.CapMb : double.NaN).ToArray(), StBusy = Stats(p.Select(z => z.Busy)), StTemp = Stats(p.Select(z => z.TempC)), StMem = Stats(p.Select(mem)) };
            v.Any = v.T.Length >= 2 && (v.Busy.Any(z => !double.IsNaN(z)) || v.Mem.Any(z => !double.IsNaN(z)));
            return v;
        }
        // the runs a line is drawn through, {first, last}: a missing reading or a long time gap ends one (QA-019)
        internal static List<int[]> Runs(DateTime[] t, double[] v, double gapSec)
        {
            var r = new List<int[]>(); int a = -1;
            for (int i = 0; i < v.Length; i++)
            {
                if (double.IsNaN(v[i])) { if (a >= 0) r.Add(new[] { a, i - 1 }); a = -1; continue; }
                if (a >= 0 && (t[i] - t[i - 1]).TotalSeconds > gapSec) { r.Add(new[] { a, i - 1 }); a = -1; }
                if (a < 0) a = i;
            }
            if (a >= 0) r.Add(new[] { a, v.Length - 1 });
            return r;
        }
        // low / usual (the median) / high of a column
        public static double[] Stats(IEnumerable<double> vals)
        {
            var v = vals.Where(z => !double.IsNaN(z)).OrderBy(z => z).ToList();
            if (v.Count == 0) return new[] { double.NaN, double.NaN, double.NaN };
            return new[] { v[0], AdeeboMeter.Ring.Middle(v.ToArray()), v[v.Count - 1] };   /* QA BUG-14: the true middle (mean of two for an even count) */
        }

        // ---------------------------------------------------------------- what it all means, in one line (the GPU page, Gamer, the Terminal, the assistants)
        public static string Verdict(Snap s, out int lv)
        {
            lv = 3;
            if (s == null) return "Reading the graphics card...";
            if (!s.Real) return "Windows lists no graphics card here (a remote session or a virtual machine shows none).";
            double mp = s.MemPct();
            if (s.Short()) { lv = 1; return "Graphics memory is nearly full (" + Gb(s.DedUsedMb) + " of " + Gb(s.DedTotalMb) + ")" + (s.Apps.Count > 0 ? " - " + s.Apps[0].Name + " holds " + Gb(s.Apps[0].DedMb) : "") + ". Programs already spill into slower shared memory."; }
            if (s.Hot()) { lv = 1; return "The graphics card is held back by heat" + (double.IsNaN(s.TempC) ? "" : " (" + Math.Round(s.TempC).ToString(CultureInfo.InvariantCulture) + "°C)") + " - clean the fans and give it air."; }
            if (s.Held == "hardware") { lv = 1; return "The graphics card slows itself down (heat or power)" + (double.IsNaN(s.TempC) ? "" : ", at " + Math.Round(s.TempC).ToString(CultureInfo.InvariantCulture) + "°C") + " - check its fans and its power cables."; }
            if (s.Held == "power" && s.Busy >= 80) { lv = 0; return "Working hard (" + Math.Round(s.Busy).ToString(CultureInfo.InvariantCulture) + "%) at its power limit - normal under a full load."; }
            if (s.Narrow(HwLive.HasBattery())) { lv = 1; return "Busy on fewer lanes than it can use (x" + s.LinkWidth + " of x" + s.MaxWidth + ") - check it sits in the top full-length slot."; }
            lv = double.IsNaN(s.Busy) ? 3 : 0;   /* 21 Dec: not read isn't fine */
            if (double.IsNaN(s.Busy)) return s.Name + " - Windows didn't report how busy it is.";
            return s.Busy < 5 ? "Resting - nothing is using the graphics card much." : "Fine - " + Math.Round(s.Busy).ToString(CultureInfo.InvariantCulture) + "% busy" + (double.IsNaN(mp) || s.Integrated ? "" : ", " + Math.Round(mp).ToString(CultureInfo.InvariantCulture) + "% of its memory used" + (mp >= Limits.GpuMemFull ? " (full, but nothing spills yet)" : "")) + ".";
        }
        // Gamer's question: is it the graphics card? (a game named: who else holds the card while it runs)
        public static string Blame(Snap s, string game, out int lv)
        {
            lv = 3; if (s == null || !s.Real) return "";
            var others = s.Apps.Where(a => game == null || a.Name.IndexOf(game, StringComparison.OrdinalIgnoreCase) < 0).ToList();
            if (s.Short()) { lv = 1; var big = others.FirstOrDefault(); return "The graphics card is out of memory" + (big != null && big.DedMb >= 1024 ? " - " + big.Name + " holds " + Gb(big.DedMb) : "") + ", so the game spills into slower shared memory."; }
            if (s.Hot()) { lv = 1; return "The graphics card is slowing down from heat."; } if (s.Held == "hardware") { lv = 1; return "The graphics card slows itself down (heat or power)."; }
            if (s.Busy >= 97) { lv = 1; return "The graphics card is the limit right now (" + Math.Round(s.Busy).ToString(CultureInfo.InvariantCulture) + "% busy) - lower the graphics settings for more frames."; }
            if (double.IsNaN(s.Busy)) return "Can't tell - Windows didn't report how busy the graphics card is.";   /* 21 Dec: level 3, never "not the graphics card" */
            lv = 0; return "Not the graphics card - " + Math.Round(s.Busy).ToString(CultureInfo.InvariantCulture) + "% busy, not slowing.";
        }
        // will a local model of this size fit? (4-bit weights + context + the runtime, roughly)
        public static string Fits(double modelGb, Snap s, out int lv)
        {
            lv = 3; if (s == null || double.IsNaN(s.DedTotalMb) || s.Integrated) { return "no graphics card memory to judge"; }
            double card = s.DedTotalMb / 1024, need = modelGb;
            if (need <= card * 0.6) { lv = 0; return "Comfortable"; }
            if (need <= card * 0.95) { lv = 0; return "Fits, little room left"; }
            if (need <= card * 2.2) { lv = 1; return "Part on the processor"; }
            lv = 2; return "Won't fit the card";   /* 22 Dec: the card alone - the free memory can still hold the rest (What fits right now) */
        }
        internal static readonly double[][] ModelSizes = { new[] { 8, 5.2 }, new[] { 14, 9.1 }, new[] { 32, 20.1 }, new[] { 70, 42.0 }, new[] { 120, 68.0 } };   /* {billions of parameters, GB at 4-bit with 8K context} */

        // the rows a tool, the Terminal and an assistant share
        public static List<string[]> Rows(Snap s)
        {
            var r = new List<string[]>(); int lv; string v = Verdict(s, out lv);
            Func<int, string, string, string[]> R = (l, n, val) => new[] { l.ToString(CultureInfo.InvariantCulture), n, val, "", "m" };
            r.Add(R(lv, "Verdict", v)); if (s == null || !s.Real) return r;
            r.Add(R(3, "Card", s.Name + (s.Driver != "" ? " · driver " + s.Driver : "")));
            if (!double.IsNaN(s.Busy)) r.Add(R(0, "Busy", Math.Round(s.Busy).ToString(CultureInfo.InvariantCulture) + "%" + (!s.Eng.Values.Any(v2 => v2 >= 0.5) ? "" : " (" + string.Join(", ", EngOrder.Where(e => s.Eng.ContainsKey(e) && s.Eng[e] >= 0.5).Select(e => EngName(e) + " " + Math.Round(s.Eng[e]).ToString(CultureInfo.InvariantCulture) + "%")) + ")")));
            if (!double.IsNaN(s.DedUsedMb)) r.Add(R(s.Short() ? 1 : 0, "Memory", s.Integrated ? Gb(s.SharedUsedMb) + " borrowed from the PC" : Gb(s.DedUsedMb) + " of " + Gb(s.DedTotalMb) + (s.SharedUsedMb > 300 ? " + " + Gb(s.SharedUsedMb) + " in shared memory" : "")));
            if (!double.IsNaN(s.TempC)) r.Add(R(s.Hot() ? 1 : 0, "Temperature", Math.Round(s.TempC).ToString(CultureInfo.InvariantCulture) + "°C" + (double.IsNaN(s.Fan) ? "" : " · fan " + Math.Round(s.Fan).ToString(CultureInfo.InvariantCulture) + "%")));
            if (!double.IsNaN(s.Watts)) r.Add(R(0, "Power", Math.Round(s.Watts).ToString(CultureInfo.InvariantCulture) + " W" + (double.IsNaN(s.WattLimit) ? "" : " of " + Math.Round(s.WattLimit).ToString(CultureInfo.InvariantCulture) + " W")));
            if (!double.IsNaN(s.Clk)) r.Add(R(0, "Clocks", "core " + Math.Round(s.Clk).ToString(CultureInfo.InvariantCulture) + (double.IsNaN(s.ClkMax) ? "" : " of " + Math.Round(s.ClkMax).ToString(CultureInfo.InvariantCulture)) + " MHz · memory " + Math.Round(s.MemClk).ToString(CultureInfo.InvariantCulture) + " MHz"));
            if (s.Held != "") r.Add(R(s.Held == "heat" || s.Held == "hardware" ? 1 : 0, "Held back by", HeldWords(s.Held)));
            if (s.MaxWidth > 0) r.Add(R(0, "Slot link", "PCIe " + s.LinkGen + ".0 x" + s.LinkWidth + " · best " + s.MaxGen + ".0 x" + s.MaxWidth));
            if (s.Rebar >= 0) r.Add(R(3, "Resizable BAR", s.Rebar == 1 ? "on" : "off"));
            foreach (var a in s.Apps.Take(6)) r.Add(R(0, "  " + a.Name, Gb(a.DedMb) + " · " + Math.Round(a.Busy).ToString(CultureInfo.InvariantCulture) + "% busy"));
            if (!s.Nv) r.Add(R(3, "Not read", "temperature, power, clocks and the fan come from NVIDIA's own nvidia-smi - not on this card or not installed"));
            return r;
        }
        internal static readonly string[] EngOrder = { "Compute", "3D", "Decode", "Encode", "Copy" };
        internal static string EngName(string e) { return e == "Compute" ? "AI compute" : e == "3D" ? "3D (games)" : e == "Decode" ? "Video decode" : e == "Encode" ? "Video encode" : "Copying"; }
        internal static string HeldWords(string h) { return h == "heat" ? "heat" : h == "power" ? "its power limit" : h == "hardware" ? "the card itself (heat or power)" : h == "idle" ? "nothing - idle, saving power" : h == "none" ? "nothing" : "not known"; }

        // one answer for the assistants, the Terminal's am and the command line: what the card is doing now
        public static Dictionary<string, object> ToDict(Snap s)
        {
            var d = new Dictionary<string, object>();
            int lv; d["verdict"] = Verdict(s, out lv); d["level"] = (double)lv;
            if (s == null || !s.Real) { d["note"] = "No graphics card was read."; return d; }
            d["read_at"] = s.At.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); d["card"] = s.Name; d["integrated"] = s.Integrated;
            Action<string, double> P = (k2, v) => { if (!double.IsNaN(v)) d[k2] = Math.Round(v, 1); };
            P("busy_pct", s.Busy); P("memory_used_mb", s.DedUsedMb); P("memory_total_mb", s.DedTotalMb); P("shared_used_mb", s.SharedUsedMb);
            var eng = new Dictionary<string, object>(); foreach (var e in EngOrder) if (s.Eng.ContainsKey(e)) eng[e.ToLowerInvariant()] = Math.Round(s.Eng[e], 1); d["engines_pct"] = eng;
            P("temperature_c", s.TempC); P("power_w", s.Watts); P("power_limit_w", s.WattLimit); P("core_clock_mhz", s.Clk); P("core_clock_max_mhz", s.ClkMax); P("memory_clock_mhz", s.MemClk); P("fan_pct", s.Fan);
            if (s.Held != "") d["held_back_by"] = HeldWords(s.Held);
            if (s.MaxWidth > 0) d["slot_link"] = "PCIe " + s.LinkGen + ".0 x" + s.LinkWidth + " of " + s.MaxGen + ".0 x" + s.MaxWidth;
            if (s.Driver != "") d["driver"] = s.Driver; if (s.Rebar >= 0) d["resizable_bar"] = s.Rebar == 1;
            d["programs"] = s.Apps.Take(10).Select(a => (object)new Dictionary<string, object> { { "program", a.Name }, { "memory_mb", Math.Round(a.DedMb) }, { "busy_pct", Math.Round(a.Busy, 1) } }).ToList();
            d["note"] = "Busy and memory are Windows' own GPU counters (no admin); temperature, power, clocks, the fan and what holds it back come only from NVIDIA's nvidia-smi. Frame rate isn't measured (it needs admin rights). Nothing is changed.";
            return d;
        }
    }
}
