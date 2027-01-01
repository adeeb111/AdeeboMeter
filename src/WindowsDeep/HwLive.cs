// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "rename Cooling and hardware to Hardware - what else can we get without admin rights, deep inside the
    // hardware" - "build all"): My PC › Hardware. Everything here is what Windows tells any user: the processor's own counters
    // (its speed now, resting, driver time, threads waiting, switches, the firmware's limit), memory (in use, compressed,
    // paging, committed, each stick and its rated speed), the disks (busy, response, health), the board and BIOS, the screens'
    // refresh rates, the settings that cost speed, and the hardware errors Windows logged. Fans, core temperatures and
    // voltages, CPU watts, memory timings and disk wear need a kernel driver (admin) - not read, and the page says so.
    static class HwLive
    {
        // ---------------------------------------------------------------- live (every 2 s while the page shows it)
        internal sealed class Live
        {
            public DateTime At; public double Busy = double.NaN, PerfPct = double.NaN, Resting = double.NaN, Dpc = double.NaN, Intr = double.NaN, Limit = double.NaN;
            public int Parked = -1; public double Queue = double.NaN, Switches = double.NaN, PagesIn = double.NaN, CommitMb = double.NaN, CommitLimitMb = double.NaN, CacheMb = double.NaN, AvailMb = double.NaN, TotalMb = double.NaN, CompressedMb = double.NaN;
            public double[] Threads = new double[0];
            // 22 Dec: a busy PC can leave the whole processor group out of an answer. Good: the last reading that had it (null = this one has it); CpuLost: this one doesn't
            public bool CpuLost; public Live Good;
            public Live ForCpu(DateTime now) { return !CpuLost ? this : Good != null && now - Good.At < TimeSpan.FromMinutes(GoodMin) && now >= Good.At ? Good : null; }
            internal const double GoodMin = 10;
            public readonly Dictionary<string, double[]> Disks = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);   /* "C:" -> {busy %, ms per read or write} */
            public int NominalMhz;   /* 21 Dec: the "Processor Frequency" counter - what % Processor Performance is measured against (WMI's MaxClockSpeed can differ) */
            public int BaseOf(int specMhz) { return NominalMhz > 0 ? NominalMhz : specMhz; }
            public double GhzNow(int baseMhz) { int b = BaseOf(baseMhz); return double.IsNaN(PerfPct) || b <= 0 ? double.NaN : b * PerfPct / 100000.0; }
            public double DriverPct() { return double.IsNaN(Dpc) ? double.NaN : Dpc + (double.IsNaN(Intr) ? 0 : Intr); }   /* DPC + interrupt, as the Toolbox */
            public bool Held() { return Slowed(Limit, PerfPct) && !(Busy <= 50); }   /* an idle processor slows down by itself */
            // the speed a busy processor is held to, by Home's rule (PcRecord.HeldTo): what it measures when that is low, else the firmware's limit
            public double HeldTo() { return Busy > 50 && PerfPct > 0 && PerfPct < Limits.PerfLow ? PerfPct : Held() ? Limit : double.NaN; }
            // a limit on paper isn't a slow processor: one that runs above its rated speed under it isn't held back (1 Jan 2027: 77% "allowed", 146% measured)
            internal static bool Slowed(double limit, double perf) { return !double.IsNaN(limit) && limit > 0 && limit < Limits.FwLimit && !(perf > 100); }   /* % Performance Limit is what the firmware allows (100 = no limit); 0 = not reported */
            // pages read back only mean memory is short when memory or what Windows promised programs is nearly full (on their own
            // they are often files being opened)
            public bool MemShort() { return !double.IsNaN(PagesIn) && PagesIn >= Limits.PagesAmber && ((CommitLimitMb > 0 && CommitMb / CommitLimitMb >= Limits.CommitAmber) || (TotalMb > 0 && UsedMb() / TotalMb >= Limits.MemShort / 100)); }
            public double UsedMb() { return double.IsNaN(TotalMb) || double.IsNaN(AvailMb) ? double.NaN : TotalMb - AvailMb; }
        }
        static InstanceDataCollectionCollection pPrev, sPrev, mPrev, dPrev; static DateTime prevAt = DateTime.MinValue;
        static volatile Live last; static volatile bool busy; static DateTime touched = DateTime.MinValue; static readonly object k = new object();
        internal static bool Testing; internal static Live TestLive; internal static Facts TestFacts;
        public static Live Last { get { return Testing ? TestLive : last; } }
        public static void Touch() { touched = DateTime.UtcNow; var l = last; if (l == null || Clock.Age(l.At).TotalSeconds >= 2) Refresh(); }
        public static bool Wanted { get { return (DateTime.UtcNow - touched).TotalSeconds < 10; } }
        // 21 Dec: nothing shows it - let go of the kept counter samples (they are whole categories)
        public static void Release() { if (pPrev != null) Drop(); }
        public static void Refresh(Action done = null)
        {
            if (Testing || busy) return; busy = true;
            Task.Factory.StartNew(() =>
            {
                try { lock (k) { var l = Read(); if (l != null) last = l; } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hw live: " + e.Message); }
                finally { busy = false; }
                if (done != null) try { done(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            }, TaskCreationOptions.LongRunning);
        }
        // 21 Dec (duplicate reads): the page closed - let the last whole-category reads go (they hold every counter of every instance)
        public static void Drop()
        {
            if (Wanted || busy || !System.Threading.Monitor.TryEnter(k)) return;   /* 22 Dec: the window asks this every half second. It waited here for a reading under way (over a second) in every PC diagnosis; now the next tick asks again */
            try { pPrev = sPrev = mPrev = dPrev = null; } finally { System.Threading.Monitor.Exit(k); }
        }
        internal static void HoldForTest(Action inside) { lock (k) inside(); }
        public static Live Get(int maxSec)
        {
            if (Testing) return TestLive;
            var l = last; if (l != null && Clock.Age(l.At).TotalSeconds <= maxSec) return l;
            lock (k) { l = last; if (l != null && Clock.Age(l.At).TotalSeconds <= maxSec) return l; l = Read(); if (l != null) last = l; if (!Wanted) pPrev = sPrev = mPrev = dPrev = null; return l; }   /* 21 Dec: a one-off (hwinfo, hardware_now) - no page keeps the samples */
        }
        static InstanceDataCollectionCollection Cat(string name) { try { return PerformanceCounterCategory.Exists(name) ? new PerformanceCounterCategory(name).ReadCategory() : null; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hw live " + name + ": " + e.Message); return null; } }
        static double Calc(InstanceDataCollectionCollection a, InstanceDataCollectionCollection b, string counter, string inst)
        {
            try
            {
                if (a == null || b == null) return double.NaN; var ca = a[counter]; var cb = b[counter]; if (ca == null || cb == null || !ca.Contains(inst) || !cb.Contains(inst)) return double.NaN;
                return CounterSample.Calculate(ca[inst].Sample, cb[inst].Sample);
            }
            catch (InvalidOperationException) { return double.NaN; } catch (ArgumentException) { return double.NaN; }
        }
        static double Raw(InstanceDataCollectionCollection b, string counter, string inst)
        {
            try { if (b == null) return double.NaN; var c = b[counter]; return c != null && c.Contains(inst) ? c[inst].RawValue : double.NaN; }
            catch (InvalidOperationException) { return double.NaN; } catch (ArgumentException) { return double.NaN; }
        }
        // why there are no processor details, in words ("" when they are there)
        public static string CpuNote(Live l, DateTime now, bool english = false)
        {
            if (l == null || !l.CpuLost) return ""; var g = l.ForCpu(now);
            const string none = "Speed and driver time couldn't be read: this PC is very busy. Trying again.", old = "Busy is live. The rest is from {0} s ago: this PC is too busy to answer."; if (g == null) return english ? none : L.T("Speed and driver time couldn't be read: this PC is very busy. Trying again.");
            string s = ((int)Math.Round((now - g.At).TotalSeconds)).ToString(CultureInfo.InvariantCulture); return english ? string.Format(CultureInfo.InvariantCulture, old, s) : L.F("Busy is live. The rest is from {0} s ago: this PC is too busy to answer.", s);
        }
        static Live good; static long tIdle, tKern, tUser; static DateTime lostReset = DateTime.MinValue; static bool lostSaid;
        // the processor's busy share from the scheduler's own clock (never missing): since the last call
        static double TimeBusy()
        {
            long i, k0, u; if (!Native.GetSystemTimes(out i, out k0, out u)) return double.NaN;
            double tot = (k0 - tKern) + (u - tUser), di = i - tIdle; bool had = tKern != 0; tIdle = i; tKern = k0; tUser = u;
            return had && tot > 0 ? Math.Max(0, Math.Min(100, (tot - di) * 100.0 / tot)) : double.NaN;
        }
        // the processor group wasn't in Windows' answer: busy from the clock, the rest from the last reading that had it
        internal static void CpuMissing(Live l, Live lastGood, double timeBusy) { l.CpuLost = true; l.Good = lastGood; l.Busy = timeBusy; }
        static Live Read()
        {
            if (Clock.Age(prevAt).TotalSeconds > 15 || pPrev == null) { pPrev = Cat("Processor Information"); sPrev = Cat("System"); mPrev = Cat("Memory"); dPrev = Cat("PhysicalDisk"); TimeBusy(); Thread.Sleep(800); }
            var p = Cat("Processor Information"); var sy = Cat("System"); var me = Cat("Memory"); var di = Cat("PhysicalDisk");
            var l = new Live { At = DateTime.Now };
            const string T = "_Total";
            l.Busy = Calc(pPrev, p, "% Processor Time", T); if (double.IsNaN(l.Busy)) l.Busy = Calc(pPrev, p, "% Processor Utility", T);   /* 21 Dec (Ines: "Busy 52%" beside "CPU 100%"): the share of the time it worked, as everywhere else in the app - Utility is that times the speed, which has its own row */
            if (!double.IsNaN(l.Busy)) l.Busy = Math.Min(100, l.Busy);
            double tb = TimeBusy(); bool noCpu = double.IsNaN(l.Busy);
            if (noCpu && pPrev != null && p == null || noCpu && Clock.AgeUtc(lostReset).TotalSeconds > 30)
            {
                /* .NET keeps its list of counter groups for the whole run: one missing when the list was made stays missing. Let go of the list, at most twice a minute, and it is made again */
                if (!lostSaid) { lostSaid = true; Program.Log("hw live: no processor counters (" + (p == null ? "the group isn't there" : pPrev == null ? "no earlier sample" : p["% Processor Time"] == null ? "no processor time in it" : "no value") + ") - asking again"); }
                if (Clock.AgeUtc(lostReset).TotalSeconds > 30) { lostReset = DateTime.UtcNow; try { PerformanceCounter.CloseSharedResources(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hw live reset: " + e.Message); } }
            }
            if (!noCpu && lostSaid) { lostSaid = false; Program.Log("hw live: the processor counters are back"); }
            l.PerfPct = Calc(pPrev, p, "% Processor Performance", T);
            { double nf = Raw(p, "Processor Frequency", T); if (!double.IsNaN(nf) && nf > 0 && nf < 100000) l.NominalMhz = (int)nf; }
            double c1 = Calc(pPrev, p, "% C1 Time", T), c2 = Calc(pPrev, p, "% C2 Time", T), c3 = Calc(pPrev, p, "% C3 Time", T);
            if (!double.IsNaN(c1)) l.Resting = Math.Min(100, c1 + (double.IsNaN(c2) ? 0 : c2) + (double.IsNaN(c3) ? 0 : c3));
            l.Dpc = Calc(pPrev, p, "% DPC Time", T); l.Intr = Calc(pPrev, p, "% Interrupt Time", T); l.Limit = Calc(pPrev, p, "% Performance Limit", T);
            if (p != null)
            {
                try
                {
                    var util = p["% Processor Time"] ?? p["% Processor Utility"]; var park = p["Parking Status"];
                    if (util != null)
                    {
                        var th = new List<Tuple<int, int, double>>(); int parked = 0;
                        foreach (System.Diagnostics.InstanceData i in util.Values)
                        {
                            var m = Regex.Match(i.InstanceName, @"^(\d+),(\d+)$"); if (!m.Success) continue;
                            double v = Calc(pPrev, p, util.CounterName, i.InstanceName); th.Add(Tuple.Create(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), double.IsNaN(v) ? 0 : Math.Min(100, v)));
                            if (park != null && park.Contains(i.InstanceName) && park[i.InstanceName].RawValue != 0) parked++;
                        }
                        l.Threads = th.OrderBy(z => z.Item1).ThenBy(z => z.Item2).Select(z => z.Item3).ToArray(); l.Parked = park != null ? parked : -1;
                    }
                }
                catch (InvalidOperationException) { }
            }
            if (noCpu) CpuMissing(l, good, tb); else good = l;
            l.Queue = Raw(sy, "Processor Queue Length", ""); if (double.IsNaN(l.Queue)) l.Queue = Raw(sy, "Processor Queue Length", "systemdiagnosticsperfcounterlibsingleinstance");
            l.Switches = Calc(sPrev, sy, "Context Switches/sec", ""); if (double.IsNaN(l.Switches)) l.Switches = Calc(sPrev, sy, "Context Switches/sec", "systemdiagnosticsperfcounterlibsingleinstance");
            foreach (var inst in new[] { "", "systemdiagnosticsperfcounterlibsingleinstance" })
            {
                if (double.IsNaN(l.PagesIn)) l.PagesIn = Calc(mPrev, me, "Pages Input/sec", inst);
                if (double.IsNaN(l.CommitMb)) l.CommitMb = Raw(me, "Committed Bytes", inst) / 1048576;
                if (double.IsNaN(l.CommitLimitMb)) l.CommitLimitMb = Raw(me, "Commit Limit", inst) / 1048576;
                if (double.IsNaN(l.CacheMb)) l.CacheMb = Raw(me, "Cache Bytes", inst) / 1048576;
            }
            var ms = new MemStatus(); ms.Length = (uint)Marshal.SizeOf(typeof(MemStatus));
            try { if (GlobalMemoryStatusEx(ref ms)) { l.TotalMb = ms.Total / 1048576.0; l.AvailMb = ms.Avail / 1048576.0; } } catch (EntryPointNotFoundException) { }
            var snap = ProcSnap.Recent(4); var mc = snap == null ? null : snap.FirstOrDefault(z => z.Name == "Memory Compression"); if (mc != null) l.CompressedMb = mc.WorkingSet / 1048576.0;   /* 21 Dec: the shared process list, not a lookup every 2 s */
            if (di != null)
                try
                {
                    var idle = di["% Idle Time"]; if (idle != null)
                        foreach (System.Diagnostics.InstanceData i in idle.Values)
                        {
                            if (i.InstanceName == T) continue; var lm = Regex.Matches(i.InstanceName, @"[A-Za-z]:"); if (lm.Count == 0) continue;
                            double id = Calc(dPrev, di, "% Idle Time", i.InstanceName), lat = Calc(dPrev, di, "Avg. Disk sec/Transfer", i.InstanceName);
                            var v = new[] { double.IsNaN(id) ? double.NaN : Math.Max(0, Math.Min(100, 100 - id)), double.IsNaN(lat) ? double.NaN : lat * 1000 };
                            foreach (Match m in lm) l.Disks[m.Value.ToUpperInvariant()] = v;
                        }
                }
                catch (InvalidOperationException) { }
            pPrev = p; sPrev = sy; mPrev = me; dPrev = di; prevAt = DateTime.Now;
            return l;
        }
        [StructLayout(LayoutKind.Sequential)] struct MemStatus { public uint Length, Load; public ulong Total, Avail, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExt; }
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool GlobalMemoryStatusEx(ref MemStatus m);

        // ---------------------------------------------------------------- facts (read once, kept 10 minutes)
        internal sealed class Stick { public string Slot = "", Maker = "", Part = ""; public double Gb; public int Mts, Rated; }
        internal sealed class Screen { public string Name = "", Conn = ""; public int Year, W, H, Hz, MaxHz; }
        internal sealed class Facts
        {
            public DateTime At; public int L2Kb, L3Kb; public string Family = "", Board = "", BiosVer = "", BiosDate = "";
            public readonly List<string> Features = new List<string>(); public int Virt = -1;
            public int Slots; public double MaxGb; public readonly List<Stick> Sticks = new List<Stick>(); public int MemIntegrity = -1;
            public int Uefi = -1, SecureBoot = -1, GameMode = -1, Hags = -1, Usb = -1;
            public readonly List<Screen> Screens = new List<Screen>();
            public int Whea = -1, PowerOffs = -1, BlueScreens = -1, GpuResets = -1, DiskErrors = -1, DiskResets = -1;
            public double BatDesign = double.NaN, BatFull = double.NaN; public int BatCycles = -1;
        }
        static volatile Facts facts; static readonly object fk = new object();
        public static Facts GetFacts(bool fresh)
        {
            if (Testing) return TestFacts;
            var f = facts; if (f != null && !fresh && Clock.Age(f.At).TotalMinutes < 10) return f;
            lock (fk) { f = facts; if (f != null && !fresh && Clock.Age(f.At).TotalMinutes < 10) return f; f = ReadFacts(); facts = f; return f; }
        }
        public static Facts FactsNow { get { return Testing ? TestFacts : facts; } }
        // 1.1.9: the soft run's kept facts for the Hardware page - never over a newer read (GetFacts reads again once they're 10 minutes old)
        internal static void UseKept(Facts f) { if (f == null) return; lock (fk) { var c = facts; if (c == null || c.At < f.At) facts = f; } }
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsProcessorFeaturePresent(uint f);
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool GetFirmwareType(out int t);
        static Facts ReadFacts()
        {
            var f = new Facts { At = DateTime.Now };
            /* 21 Dec (duplicate reads): the processor, the sticks, the board and the BIOS come from HwSpecs - read once, one stick list */
            var hs = Specs();
            if (hs != null)
            {
                f.L2Kb = hs.L2Kb; f.L3Kb = hs.L3Kb; f.Family = hs.Family; f.Virt = hs.Virt; f.Board = hs.Board; f.BiosVer = hs.BiosVer; f.BiosDate = hs.Bios; f.Slots = hs.Slots; f.MaxGb = hs.MaxGb;
                foreach (var r in hs.Rams) f.Sticks.Add(new Stick { Gb = r.Gb, Rated = r.RatedMts, Mts = r.Mts, Slot = r.Locator != "" ? r.Locator : r.Slot, Maker = r.Maker, Part = r.Part });   /* a running speed Windows didn't report shows the rated one, as ramcheck */
            }
            try
            {
                if (IsProcessorFeaturePresent(39)) f.Features.Add("AVX"); if (IsProcessorFeaturePresent(40)) f.Features.Add("AVX2"); if (IsProcessorFeaturePresent(41)) f.Features.Add("AVX-512");
                if (f.Virt < 0 && IsProcessorFeaturePresent(21)) f.Virt = 1;
            }
            catch (EntryPointNotFoundException) { }
            try { int ft; if (GetFirmwareType(out ft)) f.Uefi = ft == 2 ? 1 : ft == 1 ? 0 : -1; } catch (EntryPointNotFoundException) { }
            f.SecureBoot = Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", -1);
            f.MemIntegrity = Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0);
            f.GameMode = Reg(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) != 0 ? 1 : 0;   /* not set = on (Windows' default) */
            int hags = Reg(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", -1); f.Hags = hags == 2 ? 1 : hags == 1 ? 0 : -1;
            try { f.Usb = HwEvents.Read().Count(x => x[0] == "usb"); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hw usb: " + e.Message); }   /* 21 Dec: the same devices devices_and_drivers lists (no hubs, no composite parents) */
            Screens(f);
            {   /* 21 Dec: the one hardware-error reader (HwErrors) */
                var he = HwErrors.Get(); if (he != null && he.Read) { f.Whea = he.Whea; f.PowerOffs = he.PowerOffs; f.BlueScreens = he.BlueScreens; f.GpuResets = he.GpuResets; f.DiskErrors = he.DiskErrors; f.DiskResets = he.DiskResets; }
            }
            try { double de, fu; int cy; HwSpecs.Battery(out de, out fu, out cy); f.BatDesign = de; f.BatFull = fu; f.BatCycles = cy; } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return f;
        }
        static int Reg(RegistryKey root, string path, string name, int def)
        {
            try { using (var k2 = root.OpenSubKey(path)) { if (k2 == null) return def; var v = k2.GetValue(name); return v is int ? (int)v : def; } }
            catch (Exception e) { if (e is System.Security.SecurityException || e is UnauthorizedAccessException || e is System.IO.IOException) return def; throw; }
        }

        // ---------- the screens: each display's mode now and the fastest refresh it offers at that size (no admin)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayDevice { public int cb; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString; public int StateFlags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName; public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields;
            public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput; public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName; public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool EnumDisplayDevices(string dev, uint i, ref DisplayDevice d, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] static extern bool EnumDisplaySettings(string dev, int mode, ref DevMode m);
        static void Screens(Facts f)
        {
            try
            {
                var names = new List<string[]>();   /* WMI's monitors: {name, year, connection} */
                HwSpecs.Wmi(@"\\.\root\wmi", "SELECT UserFriendlyName, YearOfManufacture FROM WmiMonitorID", o =>
                {
                    string n = ""; var u = o["UserFriendlyName"] as ushort[]; if (u != null) n = new string(u.Where(c => c != 0).Select(c => (char)c).ToArray()).Trim();
                    names.Add(new[] { n, HwSpecs.S(o["YearOfManufacture"]), "" });
                });
                int ci = 0; HwSpecs.Wmi(@"\\.\root\wmi", "SELECT VideoOutputTechnology FROM WmiMonitorConnectionParams", o => { if (ci < names.Count) names[ci][2] = ConnName((long)HwSpecs.D(o["VideoOutputTechnology"])); ci++; });
                var dd = new DisplayDevice { cb = Marshal.SizeOf(typeof(DisplayDevice)) }; int shown = 0;
                for (uint i = 0; EnumDisplayDevices(null, i, ref dd, 0) && i < 16; i++, dd.cb = Marshal.SizeOf(typeof(DisplayDevice)))
                {
                    if ((dd.StateFlags & 1) == 0) continue;   /* attached to the desktop */
                    var cur = new DevMode { dmSize = (short)Marshal.SizeOf(typeof(DevMode)) }; if (!EnumDisplaySettings(dd.DeviceName, -1, ref cur)) continue;
                    int max = cur.dmDisplayFrequency; var m = new DevMode { dmSize = (short)Marshal.SizeOf(typeof(DevMode)) };
                    for (int j = 0; j < 2000 && EnumDisplaySettings(dd.DeviceName, j, ref m); j++) if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmDisplayFrequency > max && m.dmDisplayFrequency < 1000) max = m.dmDisplayFrequency;
                    var sc = new Screen { W = cur.dmPelsWidth, H = cur.dmPelsHeight, Hz = cur.dmDisplayFrequency, MaxHz = max, Name = "Screen " + (shown + 1).ToString(CultureInfo.InvariantCulture) };
                    var md = new DisplayDevice { cb = Marshal.SizeOf(typeof(DisplayDevice)) }; if (EnumDisplayDevices(dd.DeviceName, 0, ref md, 0) && md.DeviceString != null && md.DeviceString.Trim() != "" && md.DeviceString.IndexOf("Generic", StringComparison.OrdinalIgnoreCase) < 0) sc.Name = md.DeviceString.Trim();
                    f.Screens.Add(sc); shown++;
                }
                // one name each from WMI, in its order - only when the counts agree (otherwise a name could land on the wrong screen)
                if (names.Count == f.Screens.Count) for (int i = 0; i < names.Count; i++) { if (names[i][0] != "") f.Screens[i].Name = names[i][0]; int y; if (int.TryParse(names[i][1], NumberStyles.None, CultureInfo.InvariantCulture, out y) && y > 1990) f.Screens[i].Year = y; f.Screens[i].Conn = names[i][2]; }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hw screens: " + e.Message); }
        }
        // the main screen as it is set now, "1920 x 1080 at 60 Hz"; "" when Windows doesn't say
        internal static string ScreenNow()
        {
            try { var m = new DevMode { dmSize = (short)Marshal.SizeOf(typeof(DevMode)) }; if (EnumDisplaySettings(null, -1, ref m) && m.dmPelsWidth > 0) return m.dmPelsWidth + " x " + m.dmPelsHeight + (m.dmDisplayFrequency > 1 ? " at " + m.dmDisplayFrequency + " Hz" : ""); }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { } return "";
        }
        internal static string ConnName(long t) { return t == 5 ? "HDMI" : t == 10 ? "DisplayPort" : t == 4 ? "DVI" : t == 0 ? "VGA" : t == 15 ? "Miracast" : t == 0x80000000L || t == -2147483648L || t == 6 || t == 11 || t == 13 ? "built in" : t == 16 ? "USB display adapter" : t == 18 ? "USB-C" : ""; }   /* D3DKMDT_VIDEO_OUTPUT_TECHNOLOGY: 6 LVDS, 11 and 13 embedded panels, 16 indirect wired (DisplayLink), 18 DisplayPort through USB4 */

        // ---------------------------------------------------------------- what holds this PC back (the top line, the Terminal, the assistants)
        // Unread: nothing live could be read, so "nothing holds it back" isn't known
        internal sealed class Finds : List<Find> { public bool Unread; public Finds(IEnumerable<Find> l) : base(l) { } }
        internal sealed class Find { public int Lv; public string Text = "", Where = ""; }
        // has the processor been held back for a while, as Home asks (a quarter of the last two minutes)? Nothing recorded yet: this look alone.
        // On battery a slower processor is how it's meant, unless it is very slow
        internal static bool Lasting(Live l)
        {
            double to = l.HeldTo(); if (double.IsNaN(to)) return false; if (to >= 60 && OnBattery()) return false; var x = new Situation.In(); PcRecord.Into(x, PcRecord.Last(120)); return !(x.HeldShare < 0.25);
        }
        internal static bool HasBattery() { return (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0; }   /* a laptop: its card is often wired with 8 lanes, by design. Unknown (255) counts as no battery */
        internal static bool OnBattery() { return System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline; }
        public static List<Find> Holding(HwSpecs.Specs s, Facts f, Live l, GpuNow.Snap g)
        {
            var r = new List<Find>();
            if (f != null)
            {
                var slow = f.Sticks.Where(z => z.Rated > 0 && z.Mts > 0 && z.Mts + 100 < z.Rated).ToList();
                if (slow.Count > 0) r.Add(new Find { Lv = 1, Where = "memory", Text = "Memory runs at " + slow[0].Mts.ToString("#,0", CultureInfo.InvariantCulture) + " of " + slow[0].Rated.ToString("#,0", CultureInfo.InvariantCulture) + " MT/s - below its rated speed (a board or processor limit, or XMP/EXPO off)" });
                foreach (var sc in f.Screens.Where(z => z.MaxHz > z.Hz + 5 && z.Hz > 0)) r.Add(new Find { Lv = 1, Where = "screens", Text = sc.Name + " is set to " + sc.Hz + " of " + sc.MaxHz + " Hz - Settings › Display › Advanced display" });
                int errs = Math.Max(0, f.Whea);   /* 21 Dec (Ines): a blue screen is Windows stopping, often a driver - said as that, not as a hardware error */
                if (errs > 0) r.Add(new Find { Lv = 2, Where = "errors", Text = errs + " hardware error" + (errs == 1 ? "" : "s") + " in 30 days" });
                if (f.GpuResets > 0) r.Add(new Find { Lv = 1, Where = "errors", Text = "The graphics driver restarted " + (f.GpuResets == 1 ? "once" : f.GpuResets + " times") + " in 30 days" });
                if (f.BlueScreens > 0) r.Add(new Find { Lv = Limits.BlueScreens(f.BlueScreens), Where = "errors", Text = "Windows crashed " + (f.BlueScreens == 1 ? "once" : f.BlueScreens + " times") + " in 30 days (blue screen) - the Blue screens tool says why" });
            }
            if (s != null && s.Channels == 1 && HwSpecs.StickFits(s) && !(f != null && f.Slots > 0 && f.Slots <= s.RamSticks)) r.Add(new Find { Lv = 1, Where = "memory", Text = "Memory runs on one channel - a second matching stick doubles its speed" });
            if (l != null)
            {
                if (!Lasting(l)) { }   /* one look: Home asks for a quarter of two minutes too */
                else if (l.Held()) r.Add(new Find { Lv = 1, Where = "cpu", Text = "The processor is held back by its firmware (heat or power) - allowed " + Math.Round(l.Limit).ToString(CultureInfo.InvariantCulture) + "% of its speed" });
                else if (!double.IsNaN(l.HeldTo())) r.Add(new Find { Lv = 1, Where = "cpu", Text = "The processor is held back to " + Math.Round(l.HeldTo()).ToString(CultureInfo.InvariantCulture) + "% of its speed (" + HeldWhyNow(l.Limit) + ")" });
                if (l.MemShort()) r.Add(new Find { Lv = 1, Where = "memory", Text = "Windows is reading memory back from the disk (" + Math.Round(l.PagesIn).ToString(CultureInfo.InvariantCulture) + " pages/s) - memory is short" });
                if (!double.IsNaN(l.Dpc) && l.DriverPct() >= Limits.DriverAmber) r.Add(new Find { Lv = 1, Where = "cpu", Text = "Drivers take " + l.DriverPct().ToString("0.#", CultureInfo.InvariantCulture) + "% of the processor (DPC) - audio crackle and stutter come from this" });
            }
            if (g != null && g.Real)
            {
                if (g.Short()) r.Add(new Find { Lv = 1, Where = "gpu", Text = "Graphics memory is nearly full (" + GpuNow.Gb(g.DedUsedMb) + " of " + GpuNow.Gb(g.DedTotalMb) + ")" });
                if (g.Hot()) r.Add(new Find { Lv = 1, Where = "gpu", Text = "The graphics card is held back by heat" }); else if (g.Held == "hardware") r.Add(new Find { Lv = 1, Where = "gpu", Text = "The graphics card slows itself down (heat or power)" });
                if (g.Narrow(HasBattery())) r.Add(new Find { Lv = 1, Where = "gpu", Text = "The graphics card runs on fewer lanes than it can use (x" + g.LinkWidth + " of x" + g.MaxWidth + ")" });
            }
            return new Finds(r.OrderBy(z => z.Where == "errors" ? 1 : 0)) { Unread = (l == null || double.IsNaN(l.Busy) && double.IsNaN(l.UsedMb()) && double.IsNaN(l.CommitMb)) && (g == null || !g.Real || double.IsNaN(g.Busy)) };   /* 22 Dec: what slows it now first - "1 thing holds it back" was followed by a past blue screen */
        }
        // 22 Dec: the one reason a held-back processor gets, wherever it is said. What the person can change comes first; the plan is
        // blamed only when its name says it saves power, as a whole word ("ASUS Recommended" has "eco" in it)
        internal static string HeldWhy(double limit, bool saver, bool onBattery, string plan)
        {
            if (saver) return "battery saver"; if (onBattery) return "running on battery";
            if (limit > 0 && limit < Limits.FwLimit) return "a firmware limit: heat or power";
            return PlanSaves(plan) ? "the power plan" : "heat or a power limit";
        }
        internal static bool PlanSaves(string plan) { return System.Text.RegularExpressions.Regex.IsMatch(plan ?? "", @"\b(power saver|battery saver|saver|quiet|silent|whisper|eco)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase); }
        // limit: the firmware's own, % of the speed; NaN = the newest one read
        internal static string HeldWhyNow(double limit = double.NaN)
        {
            if (double.IsNaN(limit)) { var p = PcRecord.Newest(); limit = p != null && Clock.Age(p.T).TotalMinutes < 2 ? p.Limit : double.NaN; }
            if (double.IsNaN(limit)) { var l = Last; if (l != null && Clock.Age(l.At).TotalMinutes < 2) limit = l.Limit; }
            return HeldWhy(limit, HwSpecs.BatterySaver(), System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline, HwSpecs.PlanIsSaver() ? "Power saver" : HwSpecs.PowerPlan());
        }
        // past errors don't hold a PC back - only what slows it now is counted
        internal static int Slowing(List<Find> h) { return h.Count(z => z.Where != "errors"); }
        public static string Headline(List<Find> h, out int lv)
        {
            lv = h.Count == 0 ? 0 : h.Max(z => z.Lv);
            var hf = h as Finds; if (h.Count == 0 && hf != null && hf.Unread) { lv = 3; return "Couldn't read enough to say what holds this PC back"; }
            if (h.Count == 0) return "Nothing is holding this PC back right now";
            int slow = Slowing(h); if (slow == 0) return "Nothing slows this PC right now, but it had errors in the last 30 days";
            return slow == 1 ? "1 thing is holding this PC back" : slow + " things are holding this PC back";
        }

        // what slows it, then the past errors as their own sentence
        internal static string Said(List<Find> h)
        {
            string slow = string.Join("; ", h.Where(z => z.Where != "errors").Select(z => z.Text)), errs = string.Join("; ", h.Where(z => z.Where == "errors").Select(z => z.Text));
            return slow + (slow != "" && errs != "" ? ". Not what slows it now: " : "") + errs + ".";
        }
        // the rows the Terminal, a flow step and an assistant share (part: "", cpu, mem, disk, board, screens, errors)
        public static List<string[]> Rows(string part, HwSpecs.Specs s, Facts f, Live l, GpuNow.Snap g)
        {
            var r = new List<string[]>(); Func<int, string, string, string[]> R = (lv, n, v) => new[] { lv.ToString(CultureInfo.InvariantCulture), n, v, "", "m" };
            Func<double, string> P = v => double.IsNaN(v) ? "?" : Math.Round(v).ToString(CultureInfo.InvariantCulture) + "%";
            Func<double, int, int> L3 = (v, lv) => double.IsNaN(v) ? 3 : lv;   /* not read is never green */
            var h = Holding(s, f, l, g); int hl; string head = Headline(h, out hl);
            if (part == "")
            {
                r.Add(R(hl, "Verdict", head + (h.Count == 0 ? "." : ": " + Said(h))));
            }
            if ((part == "" || part == "cpu") && s != null)
            {
                r.Add(new[] { "-1", "PROCESSOR", "", "", "" });
                r.Add(R(3, "Processor", s.Cpu + " · " + s.Cores + " cores / " + s.Threads + " threads" + (BaseMhz(s, l) > 0 ? " · base " + (BaseMhz(s, l) / 1000.0).ToString("0.0#", CultureInfo.InvariantCulture) + " GHz" : "")));
                if (l != null)
                {
                    var lq = l; string note = CpuNote(l, DateTime.Now, true); if (note != "") { r.Add(R(3, "Processor details", note)); l = l.ForCpu(DateTime.Now) ?? l; }
                    double ghz = l.GhzNow(s.BaseMhz);
                    r.Add(R(L3(ghz, 0), "Speed now", double.IsNaN(ghz) ? "not reported" : ghz.ToString("0.0#", CultureInfo.InvariantCulture) + " GHz (" + P(l.PerfPct) + " of base)"));
                    r.Add(R(L3(lq.Busy, lq.Busy >= 90 ? 1 : 0), "Busy", P(lq.Busy) + (l.Threads.Length > 0 && note == "" ? " · busiest thread " + P(l.Threads.Max()) : "")));
                    r.Add(R(L3(l.Resting, 0), "Resting (C-states)", P(l.Resting) + " of the time"));
                    r.Add(R(L3(l.Dpc, l.DriverPct() >= Limits.DriverAmber ? 1 : 0), "Driver time (DPC)", double.IsNaN(l.Dpc) ? "?" : l.Dpc.ToString("0.#", CultureInfo.InvariantCulture) + "%" + (double.IsNaN(l.Intr) ? "" : " · interrupts " + l.Intr.ToString("0.#", CultureInfo.InvariantCulture) + "%")));
                    r.Add(R(L3(lq.Queue, lq.Queue > s.Threads * 2 ? 1 : 0), "Waiting to run", double.IsNaN(lq.Queue) ? "?" : Math.Round(lq.Queue) + " thread" + (Math.Round(lq.Queue) == 1 ? "" : "s")));
                    r.Add(R(L3(lq.Switches, 0), "Switches", double.IsNaN(lq.Switches) ? "?" : Math.Round(lq.Switches).ToString("#,0", CultureInfo.InvariantCulture) + " /s"));
                    r.Add(R(double.IsNaN(l.Limit) || l.Limit <= 0 ? 3 : l.Held() ? 1 : 0, "Heat / power limit", double.IsNaN(l.Limit) || l.Limit <= 0 ? "not reported" : l.Limit >= 99.5 ? "not used" : l.Held() ? P(100 - l.Limit) + " held back" : "not slowing it now"));
                    if (l.Parked >= 0) r.Add(R(3, "Parked threads", l.Parked.ToString(CultureInfo.InvariantCulture)));
                    l = lq;
                }
                if (f != null) r.Add(R(3, "Inside", string.Join(" · ", new[] { f.L2Kb > 0 ? "L2 " + MbK(f.L2Kb) : "", f.L3Kb > 0 ? "L3 " + MbK(f.L3Kb) : "", string.Join(" ", f.Features), f.Virt == 1 ? "virtualization on" : f.Virt == 0 ? "virtualization off" : "", f.Family }.Where(z => z != ""))));
            }
            if (part == "" || part == "mem")
            {
                r.Add(new[] { "-1", "MEMORY", "", "", "" });
                if (l != null)
                {
                    r.Add(R(L3(l.UsedMb(), 0), "In use", GpuNow.Gb(l.UsedMb()) + " of " + GpuNow.Gb(l.TotalMb) + (double.IsNaN(l.CompressedMb) ? "" : " · " + GpuNow.Gb(l.CompressedMb) + " compressed") + (double.IsNaN(l.CacheMb) ? "" : " · " + GpuNow.Gb(l.CacheMb) + " cache")));
                    r.Add(R(L3(l.PagesIn, l.MemShort() ? 1 : 0), "Hard page reads", double.IsNaN(l.PagesIn) ? "?" : Math.Round(l.PagesIn) + " /s" + (l.PagesIn < Limits.PagesAmber ? " · not swapping" : "")));
                    r.Add(R(L3(l.CommitMb + l.CommitLimitMb, l.CommitMb > l.CommitLimitMb * Limits.CommitRed ? 2 : l.CommitMb > l.CommitLimitMb * Limits.CommitAmber ? 1 : 0), "Committed", GpuNow.Gb(l.CommitMb) + " of " + GpuNow.Gb(l.CommitLimitMb)));
                }
                if (f != null)
                {
                    foreach (var st in f.Sticks) r.Add(R(st.Rated > 0 && st.Mts > 0 && st.Mts + 100 < st.Rated ? 1 : 0, st.Slot == "" ? "Stick" : st.Slot, HwTools.Gb(st.Gb) + " · " + (st.Mts > 0 ? st.Mts + " MT/s" : "speed not reported") + (st.Rated > st.Mts + 100 && st.Mts > 0 ? " (rated " + st.Rated + ")" : "") + (st.Part != "" ? " · " + st.Maker + " " + st.Part : "")));
                    r.Add(R(3, "Slots", f.Sticks.Count + " of " + (f.Slots > 0 ? f.Slots.ToString(CultureInfo.InvariantCulture) : "?") + " used" + (f.MaxGb > 0 ? " · up to " + Math.Round(f.MaxGb) + " GB" : "") + (s != null ? " · " + HwSpecs.ChText(s) : "") + (f.MemIntegrity == 1 ? " · memory integrity on" : "")));
                }
            }
            if ((part == "" || part == "disk") && s != null)
            {
                r.Add(new[] { "-1", "DISKS", "", "", "" });
                foreach (var d in s.Disks)
                {
                    double[] v = null; if (l != null && d.Letters != "") foreach (var lt in d.Letters.Split(',')) { double[] x; if (l.Disks.TryGetValue(lt.Trim(), out x)) { v = x; break; } }
                    r.Add(R(d.Health == 0 ? 0 : d.Health == 1 ? 1 : d.Health == 2 ? 2 : 3, d.Name, d.WinGb() + " GB · " + d.Bus + (d.Media != "" ? " " + d.Media : "") + (d.Letters != "" ? " · " + d.Letters : "") + (v != null ? " · busy " + P(v[0]) + " · " + (double.IsNaN(v[1]) ? "?" : v[1].ToString("0.#", CultureInfo.InvariantCulture)) + " ms" : "") + " · " + HwSpecs.HealthWord(d.Health)));
                }
            }
            if ((part == "" || part == "board") && f != null)
            {
                r.Add(new[] { "-1", "BOARD AND POWER", "", "", "" });
                r.Add(R(3, "Motherboard", f.Board == "" ? "not reported" : f.Board));
                r.Add(R(3, "BIOS", (f.BiosVer == "" ? "?" : f.BiosVer) + (f.BiosDate != "" ? " · " + f.BiosDate : "") + (f.Uefi == 1 ? " · UEFI" : f.Uefi == 0 ? " · legacy BIOS" : "")));
                r.Add(R(3, "Secure Boot", f.SecureBoot == 1 ? "on" : f.SecureBoot == 0 ? "off" : "not reported"));
                if (s != null) r.Add(R(3, "Power plan", s.Power == "" ? "?" : s.Power));
                if (s != null) r.Add(R(3, "Up since", s.Boot.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
                if (!double.IsNaN(f.BatDesign) && f.BatDesign > 0 && !double.IsNaN(f.BatFull)) r.Add(R(f.BatFull < f.BatDesign * Limits.BatteryRed / 100 ? 2 : f.BatFull < f.BatDesign * Limits.BatteryAmber / 100 ? 1 : 0, "Battery", Math.Round(100 * f.BatFull / f.BatDesign) + "% of its new capacity" + (f.BatCycles > 0 ? " · " + f.BatCycles + " cycles" : "")));
                r.Add(R(3, "Game Mode", f.GameMode == 1 ? "on" : "off")); r.Add(R(3, "GPU scheduling", f.Hags == 1 ? "on" : f.Hags == 0 ? "off" : "not offered"));
            }
            if ((part == "" || part == "screens") && f != null)
            {
                r.Add(new[] { "-1", "SCREENS", "", "", "" });
                foreach (var sc in f.Screens) r.Add(R(sc.MaxHz > sc.Hz + 5 ? 1 : 0, sc.Name, sc.W + " × " + sc.H + " · " + sc.Hz + " Hz" + (sc.MaxHz > sc.Hz + 5 ? " of " + sc.MaxHz : "") + (sc.Conn != "" ? " · " + sc.Conn : "") + (sc.Year > 0 ? " · made " + sc.Year : "")));
                if (f.Usb >= 0) r.Add(R(3, "USB devices", f.Usb.ToString(CultureInfo.InvariantCulture)));
            }
            if ((part == "" || part == "errors") && f != null)
            {
                r.Add(new[] { "-1", "HARDWARE ERRORS · 30 DAYS", "", "", "" });
                Action<string, int, int> E = (n, v, lv) => r.Add(R(v < 0 ? 3 : v > 0 ? lv : 0, n, v < 0 ? "couldn't read" : v.ToString(CultureInfo.InvariantCulture)));
                E("Errors the hardware reported (WHEA)", f.Whea, 2); E("Sudden power-offs", f.PowerOffs, 1); E("Blue screens", f.BlueScreens, Limits.BlueScreens(f.BlueScreens)); E("Graphics driver resets", f.GpuResets, 1); E("Disk errors", f.DiskErrors, 2); E("Disk controller resets", f.DiskResets, 1);   /* a reset alone is often the driver, a cable or power saving */
            }
            if (part == "") r.Add(R(3, "Not read", "CPU and case fans, CPU core temperature and voltage, CPU watts, memory timings and disk wear need a kernel driver (admin)"));
            return r;
        }
        // the assistants, the Terminal's am and  AdeeboMeter.exe --tool  (gpu_now, hardware_now)
        public static Tuple<bool, string> Answer(string tool, Dictionary<string, object> a)
        {
            try
            {
                if (tool == "gpu_now") return Tuple.Create(true, AdeeboMeter.Json.Write(GpuNow.ToDict(GpuNow.Get(2))));
                object po; string part = a != null && a.TryGetValue("part", out po) && po is string ? ((string)po).Trim().ToLowerInvariant() : "";
                if (part != "" && !new[] { "cpu", "mem", "disk", "board", "screens", "errors" }.Contains(part)) return Tuple.Create(false, "part is one of: cpu, mem, disk, board, screens, errors");
                return Tuple.Create(true, AdeeboMeter.Json.Write(ToDict(part, Specs(), GetFacts(false), Get(3), part == "" ? GpuNow.Get(5) : null)));
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return Tuple.Create(false, "couldn't read the hardware: " + e.Message); }
        }
        // the hardware list, or null when Windows (WMI) isn't answering - never a reason for a page or an answer to fail
        public static HwSpecs.Specs Specs()
        {
            if (Testing) return null;
            try { return HwSpecs.Get(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("hw specs: " + e.Message); return null; }
        }
        // the processor's base speed: the counter's nominal frequency when read, else WMI's MaxClockSpeed
        public static int BaseMhz(HwSpecs.Specs s, Live l) { int b = s == null ? 0 : s.BaseMhz; return l != null ? l.BaseOf(b) : b; }
        static string MbK(int kb) { return kb >= 1024 ? (kb / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB" : kb + " KB"; }
        public static Dictionary<string, object> ToDict(string part, HwSpecs.Specs s, Facts f, Live l, GpuNow.Snap g)
        {
            var rows = Rows(part, s, f, l, g); var d = new Dictionary<string, object>(); string sec = "summary"; var cur = new Dictionary<string, object>();
            var h = Holding(s, f, l, g); int lv; d["verdict"] = Headline(h, out lv); d["level"] = (double)lv; Func<IEnumerable<Find>, List<object>> each = l0 => l0.Select(z => (object)new Dictionary<string, object> { { "where", z.Where }, { "what", z.Text }, { "level", (double)z.Lv } }).ToList();
            d["holding_back"] = each(h.Where(z => z.Where != "errors")); d["errors_in_30_days"] = each(h.Where(z => z.Where == "errors"));   /* 22 Dec: a past blue screen isn't what holds it back */
            foreach (var row in rows)
            {
                if (row[0] == "-1") { if (cur.Count > 0) d[sec] = cur; sec = row[1].ToLowerInvariant().Replace(" · ", "_").Replace(' ', '_'); cur = new Dictionary<string, object>(); continue; }
                if (row[1] == "Verdict") continue;
                string key = row[1].Trim(); if (key == "") key = "item";
                if (cur.ContainsKey(key)) { int n = 2; while (cur.ContainsKey(key + " #" + n.ToString(CultureInfo.InvariantCulture))) n++; key = key + " #" + n.ToString(CultureInfo.InvariantCulture); }   /* 21 Dec: two same-model disks or unnamed slots each keep their line */
                cur[key] = row[2];
            }
            if (cur.Count > 0) d[sec] = cur;
            d["note"] = "Read now from Windows' own counters, WMI and the System log - no admin. Fans, core temperatures and voltages, CPU watts, memory timings and disk wear need a kernel driver, so they aren't read. Nothing is changed.";
            return d;
        }
    }
}
