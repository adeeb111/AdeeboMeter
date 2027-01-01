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
        // 22 Dec: a drive filling up, one rule for PC Care, Disk, What's wrong?, History, My storage and Ask (they had six): under 10% free is
        // worth a look, under 5% (or 5 GB of a drive under 10%) a problem. Home alone waits until programs can't save (Situation.RoomLv)
        public const double DriveAmber = 0.10, DriveRed = 0.05, DriveRedGb = 5;
        internal static int Drive(double freeBytes, double sizeBytes)
        {
            if (double.IsNaN(freeBytes) || !(sizeBytes > 0) || freeBytes < 0) return 3; double f = freeBytes / sizeBytes;
            return f < DriveRed || f < DriveAmber && freeBytes < DriveRedGb * 1073741824.0 ? 2 : f < DriveAmber ? 1 : 0;
        }
        // 22 Dec: is memory short? One rule for It felt slow, the judge, Replay and the pressure check: the promise is nearly full, or many
        // pages come back from the disk while memory is nearly full. 81% used with 3 GB free and pages read back was called short
        // a certificate near its end, one rule for every tool (1 Jan 2027): the limit follows how long it was made for. A year: amber under 14 days, red
        // under 3. 90 days: the same. 47 days: 7 and 2. 6 days, renewed by itself every few: under a day. 0 fine, 1 soon, 2 very soon or over
        internal static int CertLv(System.DateTime from, System.DateTime to, System.DateTime now)
        {
            double life = System.Math.Max(1, (to - from).TotalDays), left = (to - now).TotalDays;
            return left < 0 || left < System.Math.Min(3, life * 0.04) ? 2 : left < System.Math.Min(14, life * 0.15) ? 1 : 0;
        }
        // 1 Jan 2027, one number each (two tools had two): programs that start with Windows, a drive's rated writes used up, blue screens in 30 days
        public const int StartApps = 15; public const double WearAmber = 50, WearRed = 80;
        internal static int Wear(double used) { return double.IsNaN(used) ? 3 : used > WearRed ? 2 : used > WearAmber ? 1 : 0; }
        internal static int BlueScreens(int n) { return n < 0 ? 3 : n >= 2 ? 2 : n; }
        internal static bool Short(double mem, double commit, double pages) { return commit > 92 || pages > PagesRed && (mem > MemShort || commit > MemShort); }
    }
}
