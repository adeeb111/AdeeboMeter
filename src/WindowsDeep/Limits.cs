// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
namespace AdeeboMeter
{
    // 21 Dec (Adeeb, the duplicate-reads audit): one table of "when is it a problem", so the Toolbox, My PC › Hardware and GPU, the
    // Terminal, History and the assistants judge the same reading the same way. The Toolbox's values won (they carry the advice).
    static class Limits
    {
        public const double PagesAmber = 60, PagesRed = 300;        /* memory read back from the disk, pages a second */
        public const double MemShort = 85;                           /* % of memory in use: pages read back mean "short of memory" only from here on (below it they are files being opened) */
        public const double CommitAmber = 0.8, CommitRed = 0.9;      /* committed memory / its limit */
        public const double DriverAmber = 6, DriverRed = 15;         /* DPC + interrupt time, % of the processor */
        public const double PerfLow = 60;                            /* % Processor Performance under load: held back below this */
        public const double FwLimit = 90;                            /* % Performance Limit = the speed the firmware allows, % of base (100 = no limit): held back below this */
        public const double DiskMsAmber = 15, DiskMsRed = 50;        /* ms per disk request */
        public const double GpuMemFull = 92;                         /* % of the graphics card's own memory */
        public const double GpuHotC = 87;                            /* °C, NVIDIA's nvidia-smi only */
        public const double BatteryAmber = 80, BatteryRed = 60;      /* % of the battery's design capacity */
        // 22 Dec: is memory short? One rule for It felt slow, the judge, Replay and the pressure check: the promise is nearly full, or many
        // pages come back from the disk while memory is nearly full. 81% used with 3 GB free and pages read back was called short
        internal static bool Short(double mem, double commit, double pages) { return commit > 92 || pages > PagesRed && (mem > MemShort || commit > MemShort); }
    }
}
