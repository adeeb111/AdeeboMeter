// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Diagnostics;
using System.Linq;

namespace AdeeboMeter
{
    // Long-running leaks (isolation hunt 13 Dec, "memory and handle leaks over days"): once an hour the app writes its handles,
    // GDI and USER objects, threads and private memory to the log, against the first reading after it settled (30 minutes in).
    // A count that keeps climbing hour after hour is a leak - the line says "climbing" after 3 rises in a row, with what grew,
    // so a bug report from a PC that ran for days carries the evidence. Nothing is changed or freed here: it only looks.
    static class LeakWatch
    {
        static DateTime next = DateTime.MinValue; static long[] first, last; static readonly int[] rises = new int[5];
        static readonly string[] names = { "handles", "GDI", "USER", "threads", "MB" };
        public static void Tick()
        {
            var now = DateTime.UtcNow;
            if (next == DateTime.MinValue) { next = now.AddMinutes(30); return; }
            if (now < next) return;
            next = now.AddHours(1);
            var r = Read(); if (r == null) return;
            if (first == null) { first = r; last = r; Program.Log("leak watch: settled at " + Text(r)); return; }
            string climbing = "";
            for (int i = 0; i < r.Length; i++)
            {
                rises[i] = r[i] > last[i] + Slack(i) ? rises[i] + 1 : 0;
                if (rises[i] >= 3) climbing += (climbing == "" ? "" : ", ") + names[i] + " +" + (r[i] - first[i]);
            }
            last = r;
            Program.Log("leak watch: " + Text(r) + " (since settling: " + Delta(r) + ")" + (climbing != "" ? " - climbing 3 hours running: " + climbing : "") + " - " + Parts());
        }
        static long Slack(int i) { return i == 4 ? 2 : i == 3 ? 2 : 10; }   /* noise allowed per hour: 10 handles/objects, 2 threads, 2 MB */
        public static long[] ReadNow() { return Read(); }
        // 26 Dec: what the MB are - .NET's own, and Windows' main heap in use and held. The rest is code and libraries
        internal static string Parts()
        {
            long used, held; bool ok = Native.MainHeap(out used, out held); Func<long, string> mb = b => (b / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            return (Native.PrivateBytes() >> 20) + " MB: .NET " + mb(GC.GetTotalMemory(false)) + (ok ? ", Windows heap " + mb(used) + " in use of " + mb(held) + " held" : "");
        }
        static long[] Read()
        {
            try
            {
                using (var p = Process.GetCurrentProcess())
                {
                    var me = p.Handle;
                    return new long[] { p.HandleCount, Native.GetGuiResources(me, 0), Native.GetGuiResources(me, 1), p.Threads.Count, Native.PrivateBytes() >> 20 };
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return null; }
        }
        public static string Text(long[] r) { return r[0] + " handles, GDI " + r[1] + ", USER " + r[2] + ", " + r[3] + " threads, " + r[4] + " MB"; }
        // the soak's verdict: the last third against the first third (the first minutes are warm-up: caches filling) - 1 when
        // handles, GDI or USER objects grew past the noise, 0 otherwise
        public static int Verdict(System.Collections.Generic.List<long[]> rows, System.Collections.Generic.List<string> lines)
        {
            if (rows.Count < 3) { lines.Add("too short to judge (needs 3 minutes of readings)"); return 0; }
            int third = Math.Max(1, rows.Count / 3); var a = Avg(rows, 0, third); var b = Avg(rows, rows.Count - third, rows.Count);
            long[] limit = { 50, 30, 30, 4, 8 };   /* growth that is still noise over a soak: handles, GDI, USER, threads, MB */
            var grew = new System.Collections.Generic.List<string>();
            for (int i = 0; i < names.Length; i++) if (b[i] - a[i] > limit[i]) grew.Add(names[i] + " +" + (long)(b[i] - a[i]));
            bool leak = grew.Any(g => !g.StartsWith("MB", StringComparison.Ordinal) && !g.StartsWith("threads", StringComparison.Ordinal));
            lines.Add(grew.Count == 0 ? "VERDICT: steady - nothing grew between the first and the last third" : (leak ? "VERDICT: LEAK - " : "VERDICT: watch - ") + string.Join(", ", grew) + " between the first and the last third");
            return leak ? 1 : 0;
        }
        static double[] Avg(System.Collections.Generic.List<long[]> rows, int from, int to) { var r = new double[names.Length]; for (int k = from; k < to; k++) for (int i = 0; i < r.Length; i++) r[i] += rows[k][i]; for (int i = 0; i < r.Length; i++) r[i] /= Math.Max(1, to - from); return r; }
        static string Delta(long[] r) { var s = new string[r.Length]; for (int i = 0; i < r.Length; i++) s[i] = names[i] + " " + (r[i] - first[i] >= 0 ? "+" : "") + (r[i] - first[i]); return string.Join(", ", s); }
    }
}
