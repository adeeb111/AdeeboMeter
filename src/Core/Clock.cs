// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;

namespace AdeeboMeter
{
    // A clock for intervals that never jumps: setting the PC's clock back (dual boot, NTP after sleep, by hand) must not
    // freeze the probes or the sampler. Use it for "how long since" and "when is the next run" - never as a time of day.
    static class Clock
    {
        static readonly System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        static readonly DateTime start = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        static double test = -1;   /* the verdict replay (tools/replay): seconds that stand still until it moves them */
        internal static void Test(double seconds) { test = seconds; }
        public static DateTime Mono { get { return test >= 0 ? start.AddSeconds(3600 + test) : start + sw.Elapsed; } }
        // hunt 19 T5-3: how long since a UTC time - a clock set back makes it "long ago" (due), never a negative wait for hours
        public static TimeSpan Since(DateTime utc) { var d = DateTime.UtcNow - utc; return d < TimeSpan.Zero ? TimeSpan.MaxValue : d; }
        // 19 Dec: how old something kept is (a file, a saved answer, a fetched list). Dated ahead of now (the clock went back, or
        // was wrong when it was saved) it is as old as can be - never "fresh" for ever. Five minutes ahead is clock wobble, counted as now.
        static readonly TimeSpan Wobble = TimeSpan.FromMinutes(5);
        public static TimeSpan AgeUtc(DateTime utc) { var d = DateTime.UtcNow - utc; return d < -Wobble ? TimeSpan.MaxValue : d < TimeSpan.Zero ? TimeSpan.Zero : d; }
        public static TimeSpan Age(DateTime local) { var d = DateTime.Now - local; return d < -Wobble ? TimeSpan.MaxValue : d < TimeSpan.Zero ? TimeSpan.Zero : d; }
    }
}
