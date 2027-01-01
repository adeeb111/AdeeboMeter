// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Linq;

namespace AdeeboMeter
{
    // The live numbers handed to the judge on Windows: the network's part is shared (Core/SituationNow.cs), the PC's part is here.
    static partial class SituationNow
    {
        internal static Situation.In Of(Monitor m)
        {
            var x = Net(m);
            if (x.DownMbps > 5 || x.UpMbps > 2) x.QuietMs = PcRecord.QuietNet(m);
            if (x.DownMbps > 5) { var sp = SpeedTest.LastHere; if (sp != null && !double.IsNaN(sp.Down) && Clock.Age(sp.T).TotalDays < 7) x.LineMbps = sp.Down; }
            var rm = m.Room; if (rm != null) { x.WinDrive = rm.Win; x.WinFreeGb = rm.WinFree; x.WinSizeGb = rm.WinSize; x.OtherDrive = rm.Other; x.OtherFreeGb = rm.OtherFree; x.OtherSizeGb = rm.OtherSize; }
            double com = m.Commit.Avg(10); x.Cpu = m.Cpu.Avg(10); x.Mem = m.Mem.Avg(10); x.Disk = m.Disk.Avg(10); bool high = m.MemHigh; int lv = Monitor.MemLevel(x.Mem, com, Monitor.Lasting(x.Disk, m.Disk.Avg(30)), ref high);
            x.MemLv = lv == 2 ? 2 : lv == 1 && high && !m.MemCalmed ? 1 : 0;   /* memory well used isn't short of it */
            var hot = m.Cpu.Values(120); x.CpuHot = hot.Count(v => v > 88) / 120.0; x.CpuBusy = hot.Count(v => v > 80) / 120.0;   /* of two whole minutes, also just after the start */
            try { x.OnBattery = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline || HwSpecs.BatterySaver(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            var pts = PcRecord.Mine(m); if (pts.Count >= 3) PcRecord.Into(x, pts);   /* before that nothing is said about the disk: a PC that just started is always busy reading */
            return x;
        }
        // for a check someone started: a second look at another address first, when this one looks wrong and nobody asked it lately
        internal static Situation.Result Fresh(Monitor m) { m.LookAgain(); var x = Of(m); x.WinFreeGb = x.OtherFreeGb = double.NaN;   /* these checks read the drives themselves; a full drive is no reason the internet is slow */ return Situation.Judge(x); }
    }
}
