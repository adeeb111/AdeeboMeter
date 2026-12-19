using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // QA round (29 Nov), perf: the checks for the perf hunt's fixes
    static partial class SelfTest
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetProcessHeaps(uint count, IntPtr[] heaps);   /* 19 Dec: memory after everything */
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern UIntPtr HeapCompact(IntPtr heap, uint flags);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryInformationJobObject(IntPtr job, int cls, uint[] info, uint len, IntPtr got);
        // the most of the whole processor Windows lets this program use: 100, or less in a job with a hard cap (a build sandbox)
        static double CpuCap()
        {
            try
            {
                var rate = new uint[2];   /* JOBOBJECT_CPU_RATE_CONTROL_INFORMATION: flags, then 1/100 percent */
                if (!QueryInformationJobObject(IntPtr.Zero, 15, rate, 8, IntPtr.Zero) || (rate[0] & 5) != 5) return 100;   /* 1 = on, 4 = hard cap */
                return rate[1] > 0 && rate[1] < 10000 ? rate[1] / 100.0 : 100;
            }
            catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) return 100; throw; }
        }
        static partial void PerfTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            // M6: the footer's memory number comes from GetProcessMemoryInfo, not from Process (which reads every process on the PC)
            T("perf: private bytes read directly, the same number as Process gives", () =>
            {
                long a = Native.PrivateBytes(); long b; using (var p = Process.GetCurrentProcess()) b = p.PrivateMemorySize64;
                if (a <= 0) throw new InvalidOperationException("PrivateBytes gave " + a);
                if (Math.Abs(a - b) > Math.Max(20L << 20, b / 4)) throw new InvalidOperationException("PrivateBytes " + (a >> 20) + " MB, Process " + (b >> 20) + " MB");
            });
            // 2 Dec (real PC at 100 %): the busy-PC rule measures the PC now - a spin on every core reads busy, and this program's
            // own share is taken out of "other programs"
            T("perf: the busy-PC rule measures the processor now and takes this program's own load out", () =>
            {
                double o0, r0 = SysCpu(300, out o0);
                if (double.IsNaN(r0)) { if (Program.IsWine || Type.GetType("Mono.Runtime") != null) { sb.AppendLine("      not measurable here (no GetSystemTimes)"); return; } throw new InvalidOperationException("GetSystemTimes gave nothing"); }
                var on = new[] { 1 }; var spin = new System.Collections.Generic.List<System.Threading.Thread>();
                double raw, others;
                try
                {   /* 19 Dec: started inside the try, and the flag read fresh each time - a thread that fails to start never leaves the others spinning */
                    for (int i = 0; i < Environment.ProcessorCount; i++) { var t = new System.Threading.Thread(() => { long x = 0; while (System.Threading.Volatile.Read(ref on[0]) == 1) x++; }) { IsBackground = true }; t.Start(); spin.Add(t); }
                    System.Threading.Thread.Sleep(100); raw = SysCpu(600, out others);
                }
                finally { System.Threading.Volatile.Write(ref on[0], 0); foreach (var t in spin) t.Join(2000); }
                sb.AppendLine("      before " + Math.Round(r0) + "% (others " + Math.Round(o0) + "%) · a spin on all " + Environment.ProcessorCount + " cores: " + Math.Round(raw) + "% in all, " + Math.Round(others) + "% from other programs");
                double cap = CpuCap(), need = 70 * cap / 100;   /* 70 % of what this program may use: 70 on a normal PC */
                if (raw < need) throw new InvalidOperationException("a spin on every core read as only " + Math.Round(raw) + "% busy (at least " + Math.Round(need) + "% expected, Windows allows this program " + Math.Round(cap) + "%)");
                if (raw - others < 5) throw new InvalidOperationException("this program's own load wasn't taken out (" + Math.Round(raw) + "% vs " + Math.Round(others) + "%)");
                string why; PcBusy(out why); if (why.IndexOf("CPU", StringComparison.Ordinal) < 0) throw new InvalidOperationException("the busy reading doesn't say its numbers: " + why);
            });
            // 2 Dec (widget-only CPU): every program's name, memory and processor time in one call - the same numbers Process gives
            T("perf: one list of every program (no program opened) agrees with Process", () =>
            {
                var all = ProcSnap.Take();
                if (all == null) { if (Program.IsWine || Type.GetType("Mono.Runtime") != null) { sb.AppendLine("      not available here - Process is used instead"); return; } throw new InvalidOperationException("NtQuerySystemInformation gave no list"); }
                int n; var ps = Process.GetProcesses(); n = ps.Length; foreach (var p in ps) p.Dispose();
                if (all.Count < 10 || Math.Abs(all.Count - n) > Math.Max(15, n / 5)) throw new InvalidOperationException(all.Count + " programs listed, Process says " + n);
                using (var me = Process.GetCurrentProcess())
                {
                    var mine = all.FirstOrDefault(p => p.Pid == me.Id);
                    if (mine == null) throw new InvalidOperationException("this program isn't in the list");
                    if (mine.Name != me.ProcessName) throw new InvalidOperationException("name \"" + mine.Name + "\", Process says \"" + me.ProcessName + "\"");
                    if (mine.Cpu <= TimeSpan.Zero || mine.Cpu > me.TotalProcessorTime + TimeSpan.FromSeconds(2)) throw new InvalidOperationException("processor time " + mine.Cpu + ", Process says " + me.TotalProcessorTime);
                    if (mine.WorkingSet <= 0 || mine.Handles <= 0 || mine.Private <= 0) throw new InvalidOperationException("memory / handles empty");
                }
                if (all.All(p => p.ReadBytes == 0 && p.WriteBytes == 0)) throw new InvalidOperationException("no program read or wrote a byte - the disk numbers are misread");
                if (ProcSnap.ShortName(@"\Device\x\Foo.bar.EXE") != "Foo.bar" || ProcSnap.ShortName("System") != "System" || ProcSnap.ShortName("") != "") throw new InvalidOperationException("names aren't cut like Process cuts them");
                sb.AppendLine("      " + all.Count + " programs in one call");
            });
            // the busy-PC line ("X uses the most") reads the last list; with only the widget the list is read at most every 15 s
            T("perf: with only the widget, programs are read at most every 15 s; the window reads them every 4 s", () =>
            {
                if (Monitor.ProcEvery(5, false, false, false) < 15 || Monitor.ProcEvery(30, false, false, false) != 30) throw new InvalidOperationException("widget only: every " + Monitor.ProcEvery(5, false, false, false) + " s");
                if (Monitor.ProcEvery(5, true, false, false) != 4 || Monitor.ProcEvery(5, true, true, false) != 2 || Monitor.ProcEvery(5, false, false, true) != 5 || Monitor.ProcEvery(0, true, true, true) != 0) throw new InvalidOperationException("window / What's running / apps shown / off paces wrong");
                // Judge's "uses the most" is a sort of the kept list: asking it never reads the programs again
                int before = ProcSnap.Taken; M.TopApps(true, 1, true); M.TopApps(false, 2, true);
                if (ProcSnap.Taken != before) throw new InvalidOperationException("asking who uses the most read every program again");
            });
            // 2 Dec: where the processor time goes - a job's own cycles, the one inside it taken out
            T("perf: the CPU-by-job count keeps an inner job out of the outer one", () =>
            {
                var outer = Cost.Start(); long x = 0; for (int i = 0; i < 3000000; i++) x += i;
                var inner = Cost.Start(); for (int i = 0; i < 3000000; i++) x -= i; Cost.Stop("selftest.inner", inner);
                Cost.Stop("selftest.outer", outer);
                long[] a = Cost.Of("selftest.outer"), b = Cost.Of("selftest.inner");
                if (x != 0) throw new InvalidOperationException("arithmetic");
                if (b[0] == 0 && Type.GetType("Mono.Runtime") == null && !Program.IsWine) throw new InvalidOperationException("nothing counted");
                if (b[0] > 0 && (a[1] != 1 || b[1] != 1 || a[0] > b[0] * 4 || a[0] < b[0] / 4)) throw new InvalidOperationException("outer " + a[0] + " cycles, inner " + b[0] + " - the inner one wasn't taken out");
                string line = Cost.Line(new System.Collections.Generic.Dictionary<string, long[]> { { "probe.programs", new long[] { 300, 4 } }, { "widget.draw", new long[] { 100, 600 } } }, 1000, TimeSpan.FromSeconds(6), TimeSpan.FromMinutes(10));
                if (!line.Contains("probe.programs 30.0% (4)") || !line.Contains("not counted (GC, the runtime, the rest) 60%") || !line.Contains("6.0 s (1.00% of one core)")) throw new InvalidOperationException(line);
            });
            // 2 Dec (Home idle CPU): the status strip redraws when what it prints changes, not when a live number in the snapshot moves
            T("perf: the status strip's redraw key ignores the live numbers", () =>
            {
                var a = new Snap { Path = new[] { 0, 0, 0, 0, 0 }, PathLabel = new[] { "PC", "Wi-Fi", "ISP", "DNS", "Internet" }, PathMain = new[] { "CPU 12% · RAM 40%", "signal 80% · gw 3 ms", "+9 ms past router", "12 ms", "20 ms" }, PathSub = new[] { "", "", "", "", "" } };
                var b = new Snap { Path = new[] { 0, 0, 0, 0, 0 }, PathLabel = a.PathLabel, PathMain = new[] { "CPU 57% · RAM 41%", "signal 79% · gw 4 ms", "+11 ms past router", "13 ms", "22 ms" }, PathSub = a.PathSub };
                if (FullView.PathKey(a, 1, 0) != FullView.PathKey(b, 1, 0)) throw new InvalidOperationException("a new CPU or ping number redraws the strip");
                b.Path = new[] { 1, 0, 0, 0, 0 }; if (FullView.PathKey(a, 1, 0) == FullView.PathKey(b, 1, 0)) throw new InvalidOperationException("a new level doesn't redraw the strip");
                b.Path = a.Path; b.PathMain = new[] { "", "signal hidden by Windows · gw 4 ms", "", "", "" }; if (FullView.PathKey(a, 1, 0) == FullView.PathKey(b, 1, 0)) throw new InvalidOperationException("\"hidden by Windows\" doesn't redraw the strip");
                if (FullView.PathKey(a, 1, 0) == FullView.PathKey(a, 1, 1)) throw new InvalidOperationException("PC Care's level doesn't redraw the strip");
            });
            // ML3: the terminal's scrollback is capped by characters too, not only by lines (8,000 x 20,000 was 320 MB)
            T("perf: the terminal keeps at most 4 million characters", () =>
            {
                using (var f = new Font("Consolas", 10f))
                using (var tv = new TermView(f))
                {
                    string row = new string('x', 19000) + "\n";
                    for (int i = 0; i < 320; i++) tv.Write(row, Color.White);   /* 6 million characters in 320 long lines */
                    int n = tv.AllText().Length;
                    if (n > 4100000) throw new InvalidOperationException(n + " characters kept");
                    if (n < 1000000) throw new InvalidOperationException("only " + n + " characters kept - too much dropped");
                    if (tv.AllText().IndexOf("older lines dropped", StringComparison.Ordinal) < 0) throw new InvalidOperationException("no note that lines were dropped");
                }
            });
        }
    }
}
