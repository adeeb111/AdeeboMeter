using System;
using System.Diagnostics;
using System.Drawing;
using System.Text;

namespace AdeeboMeter
{
    // QA round (29 Nov), perf: the checks for the perf hunt's fixes
    static partial class SelfTest
    {
        static partial void PerfTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            // M6: the footer's memory number comes from GetProcessMemoryInfo, not from Process (which reads every process on the PC)
            T("perf: private bytes read directly, the same number as Process gives", () =>
            {
                long a = Native.PrivateBytes(); long b; using (var p = Process.GetCurrentProcess()) b = p.PrivateMemorySize64;
                if (a <= 0) throw new InvalidOperationException("PrivateBytes gave " + a);
                if (Math.Abs(a - b) > Math.Max(20L << 20, b / 4)) throw new InvalidOperationException("PrivateBytes " + (a >> 20) + " MB, Process " + (b >> 20) + " MB");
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
