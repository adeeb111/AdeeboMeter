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
            if (x.DownMbps > 5) { x.QuietMs = PcRecord.QuietNet(m); var sp = SpeedTest.Last; if (sp != null && !double.IsNaN(sp.Down) && Clock.Age(sp.T).TotalDays < 7) x.LineMbps = sp.Down; }
            var rm = m.Room; if (rm != null) { x.WinDrive = rm.Win; x.WinFreeGb = rm.WinFree; x.WinSizeGb = rm.WinSize; x.OtherDrive = rm.Other; x.OtherFreeGb = rm.OtherFree; x.OtherSizeGb = rm.OtherSize; }
            double com = m.Commit.Avg(10); x.Cpu = m.Cpu.Avg(10); x.Mem = m.Mem.Avg(10); x.Disk = m.Disk.Avg(10); bool high = m.MemHigh; int lv = Monitor.MemLevel(x.Mem, com, x.Disk, ref high);
            x.MemLv = lv == 2 ? 2 : lv == 1 && high && !m.MemCalmed ? 1 : 0;   /* memory well used isn't short of it */
            var pts = PcRecord.Mine(m); if (pts.Count >= 3) PcRecord.Into(x, pts);
            else { var d = m.Disk.Values(20).Where(v => !double.IsNaN(v)).ToArray(); if (d.Length >= 10) x.DiskShare = (double)d.Count(v => v > 90) / d.Length; }
            return x;
        }
        // for a check someone started: a second look at another address first, when this one looks wrong and nobody asked it lately
        internal static Situation.Result Fresh(Monitor m) { m.LookAgain(); var x = Of(m); x.WinFreeGb = x.OtherFreeGb = double.NaN;   /* these checks read the drives themselves; a full drive is no reason the internet is slow */ return Situation.Judge(x); }
    }
}
