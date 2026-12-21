// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace AdeeboMeter
{
    // 2 Dec (the real PC, busy at 100 % with other work): the widget alone used 7.9 CPU-seconds in 610 s and Home open 20 s in
    // 309 s - over the penny budget, and nothing said where. Each regular job now counts the processor cycles of the thread that
    // ran it (exact, not the clock: a job waiting on the network costs nothing), its own part only - a job inside another one is
    // taken out of the outer one. Every 10 minutes the log gets one line: what AdeeboMeter used in all, and each job's share.
    // Counting costs one Windows call per job (well under a microsecond); nothing is kept but a few numbers per job name.
    static class Cost
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool QueryThreadCycleTime(IntPtr h, out ulong cycles);
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool QueryProcessCycleTime(IntPtr h, out ulong cycles);
        static volatile bool off;   /* Mono / Wine without the call: nothing is counted */
        [ThreadStatic] static long inner;   /* this thread's cycles already counted by jobs inside the one now running */
        static readonly object k = new object();
        static readonly Dictionary<string, long[]> jobs = new Dictionary<string, long[]>();   /* name -> { cycles, runs } */
        static bool firstLine = true, fromStart = true;
        static ulong proc0; static TimeSpan cpu0; static DateTime at0 = DateTime.MinValue;
        public const int EveryMinutes = 10;

        public struct Mark { internal ulong T0; internal long Inner0; }
        static ulong Cycles()
        {
            if (off) return 0;
            try { ulong c; return QueryThreadCycleTime(GetCurrentThread(), out c) ? c : 0; }
            catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) { off = true; return 0; } throw; }
        }
        public static Mark Start() { return new Mark { T0 = Cycles(), Inner0 = inner }; }
        public static void Stop(string job, Mark m)
        {
            if (off || m.T0 == 0) return;
            ulong t1 = Cycles(); if (t1 < m.T0) return;
            long total = (long)(t1 - m.T0), self = Math.Max(0, total - (inner - m.Inner0));
            inner = m.Inner0 + total;
            lock (k) { long[] v; if (!jobs.TryGetValue(job, out v)) jobs[job] = v = new long[2]; v[0] += self; v[1]++; }
        }
        // what one job has counted so far (cycles, runs) - for the self-test
        internal static long[] Of(string job) { lock (k) { long[] v; return jobs.TryGetValue(job, out v) ? new[] { v[0], v[1] } : new long[2]; } }

        // once a second from the sampler: every 10 minutes, one line in the log
        public static void Tick()
        {
            if (off) return;
            var now = DateTime.UtcNow;
            if (at0 != DateTime.MinValue && (now - at0).TotalMinutes < (firstLine ? 1 : EveryMinutes)) return;   /* 19 Dec (perf): the first line after one minute - it shows what starting cost */
            ulong pc = 0; TimeSpan cpu = TimeSpan.Zero;
            try { if (!QueryProcessCycleTime(GetCurrentProcess(), out pc)) { at0 = DateTime.MinValue; return; } using   /* 19 Dec (H5-18): a failed read starts the window over - never a lifetime billed to 10 minutes */ (var p = System.Diagnostics.Process.GetCurrentProcess()) cpu = p.TotalProcessorTime; }
            catch (Exception e) { if (e is DllNotFoundException || e is EntryPointNotFoundException) { off = true; return; } if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception)) throw; return; }
            if (fromStart) { fromStart = false; DateTime st; try { using (var p0 = System.Diagnostics.Process.GetCurrentProcess()) st = p0.StartTime.ToUniversalTime(); } catch (Exception e) { if (!(e is InvalidOperationException || e is System.ComponentModel.Win32Exception || e is NotSupportedException)) throw; st = now; } at0 = st < now ? st : now; proc0 = 0; cpu0 = TimeSpan.Zero; return; }   /* the first line counts from the process start: start-up included */
            Dictionary<string, long[]> got; lock (k) { got = new Dictionary<string, long[]>(jobs); jobs.Clear(); }
            if (at0 != DateTime.MinValue) firstLine = false;
            if (at0 != DateTime.MinValue && pc > proc0) Program.Log(Line(got, (long)(pc - proc0), cpu - cpu0, now - at0));
            at0 = now; proc0 = pc; cpu0 = cpu;
        }
        // "cpu, last 10 min: 7.9 s (1.3 % of one core) - probe.procs 31 % (40 runs) · sampler.counters 12 % (600) · ... · not counted 20 %"
        internal static string Line(Dictionary<string, long[]> got, long procCycles, TimeSpan cpu, TimeSpan over)
        {
            var ic = CultureInfo.InvariantCulture; double sec = Math.Max(1, over.TotalSeconds);
            long counted = got.Values.Sum(v => v[0]); double all = Math.Max(1, Math.Max(procCycles, counted));   /* shares never add up past 100% */
            var parts = got.OrderByDescending(kv => kv.Value[0]).Take(14).Select(kv => kv.Key + " " + (100.0 * kv.Value[0] / all).ToString("0.0", ic) + "% (" + kv.Value[1].ToString(ic) + ")").ToList();
            parts.Add("not counted (GC, the runtime, the rest) " + Math.Max(0, 100.0 * (all - counted) / all).ToString("0", ic) + "%");
            return "cpu, last " + Math.Round(sec / 60).ToString(ic) + " min: " + cpu.TotalSeconds.ToString("0.0", ic) + " s (" + (100 * cpu.TotalSeconds / sec).ToString("0.00", ic) + "% of one core) - " + string.Join(" · ", parts);
        }
    }
}
