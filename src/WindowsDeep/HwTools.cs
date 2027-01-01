// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== Hardware nerds: every part against its own ceiling
    // The rule everywhere: read the specs, work out what the part should do, measure what it does, and judge the gap.
    static class HwTools
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string F(double v) { return HwSpecs.Fmt(v); }
        static readonly string[] DashSep = { " - " };
        static string Pct(double a, double b) { return double.IsNaN(a) || double.IsNaN(b) || b <= 0 ? "?" : (100 * a / b).ToString("0", CultureInfo.CurrentCulture) + "%"; }
        internal static string Gb(double gb) { return gb >= 10 ? gb.ToString("0", CultureInfo.CurrentCulture) + " GB" : gb.ToString("0.#", CultureInfo.CurrentCulture) + " GB"; }
        static string Before(string what, double now, int i)
        {
            // PC-021: measure i (1 = first, 2 = second, 3 = third) against its own previous value, kept after the three new ones
            var l = HwTests.Last(what); double prev; if (l == null || l.Length < 4 + i || !double.TryParse(l[3 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out prev) || prev <= 0 || double.IsNaN(now)) return "";
            double ch = now / prev; return ch < 0.75 ? " · " + (100 - ch * 100).ToString("0", CultureInfo.CurrentCulture) + "% slower than the last run" : ch > 1.33 ? " · faster than the last run" : " · same as the last run";
        }

        // ---------- how each part works, told with this PC's own numbers
        internal static string Explain(string part, HwSpecs.Specs s)
        {
            double ghz = HwLive.BaseMhz(s, HwLive.Last) / 1000.0; string g = ghz > 0 ? ghz.ToString("0.0#", CultureInfo.CurrentCulture) : "3"; var sd = HwSpecs.SystemDisk(s); var ig = s.Gpus.FirstOrDefault(x => x.Integrated); var dg = s.Gpus.FirstOrDefault(x => !x.Integrated && !x.Software);
            switch (part)
            {
                case "cores": return s.Cores + " cores = " + s.Cores + " workers that each run their own job at the same moment. " + (s.Threads > s.Cores ? s.Threads + " threads: each core juggles two streams of work, filling the gaps while one waits for memory. " : "") + "One program often keeps only one or a few workers busy - so a game cares about the speed of one core, while exporting a video or zipping files uses all " + s.Cores + ".";
                case "clock": return g + " GHz = " + g + " billion ticks a second; on each tick a core finishes a few small steps (add, compare, move a number). The clock isn't fixed: it drops when idle to save power, boosts above the rated speed when busy, and is held back when hot or on battery saver - that's what 'speed under load' measures.";
                case "ram": return HwTools.Gb(s.RamGb) + " of memory is the desk: open programs, tabs and files lie here while you use them, because it answers about 1,000 times faster than even an SSD. When the desk is full, Windows puts things back in the drawer (the disk) and fetches them again - that's the slowness called paging. Speed = transfers per second × 8 bytes × channels; " + HwSpecs.ChText(s) + " here - two channels are two lanes to the desk.";
                case "disk": return "The disk is the filing cabinet: everything kept when the power is off - Windows, programs, your files. Two numbers matter: MB/s for big files (copies, installs), and the wait for one small read for how quick everything feels. " + (sd != null && sd.Media == "HDD" ? "This one spins: each small read waits for the platter to turn under the head - half a turn on average, 30,000 ÷ rpm ms." : "An SSD has no moving parts: a small read takes about 0.1 ms, a spinning disk 5-15 ms.");
                case "link": return "A PCIe link is a road made of lanes: x4 = 4 lanes, x16 = 16. Each generation doubles a lane's speed (PCIe 3.0 ≈ 1 GB/s per lane, 4.0 ≈ 2 GB/s). A fast drive on a narrow road can't use its speed.";
                case "gpu": return (dg != null ? dg.Name + " is a separate card with " + HwTools.Gb(dg.DedicatedMb / 1024) + " of its own fast memory. " : "") + "A graphics chip has thousands of small cores doing the same maths on many pixels at once - drawing the screen 60+ times a second. " + (ig != null ? "The built-in graphics (" + ig.Name + ") have no memory of their own: they borrow the PC's memory, so they're only as fast as the memory is. " : "") + "When a card's own memory overflows, it borrows the PC's over the much slower link - that's stutter.";
                case "net": return "The network link is the front door: data can't arrive faster than the door is wide. Mbps = megabits a second; divide by 8 for megabytes (1,000 Mbps ≈ 125 MB/s). Wi-Fi delivers about 60% of its link rate; a cable delivers almost all of it.";
                case "battery": return "Wh (watt-hours) is how much energy the battery holds. Health = today's full charge ÷ the full charge when new. Every full charge and discharge is a cycle; most laptop batteries are made for 300-1,000 cycles before they drop to 80%.";
                case "cache": return "Cheaper SSDs write first into a small fast area (the cache), then move the data to the slower main chips. Short writes all land in the cache and look fast; a long copy fills it and the real speed shows.";
                default: return "";
            }
        }

        // ---------- disk: speed against the ceiling of its own kind and link
        internal static List<string[]> DiskSpeed(string letter, bool full, Toolkit.Run run)
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get(); var d = HwSpecs.DiskFor(s, letter);
            string why = "kind unknown"; double ceil = d == null ? 550 : HwSpecs.DiskCeiling(d, out why);
            if (d != null)
            {
                rows.Add(R(3, "The disk", d.Name + " · " + (d.Media == "" ? "kind not reported" : d.Media == "HDD" ? "hard disk (spinning)" : d.Media) + (d.Bus != "" ? " on " + d.Bus : "") + " · " + F(d.Gb) + " GB" + (d.Letters != "" ? " · " + d.Letters : ""), "", "w"));
                if (d.MaxWidth > 0) rows.Add(R(d.LinkWidth < d.MaxWidth ? 1 : d.LinkGen < d.MaxGen ? 3 : 0, "Its link", "PCIe " + d.LinkGen + ".0 x" + d.LinkWidth + " now · up to PCIe " + d.MaxGen + ".0 x" + d.MaxWidth, d.LinkWidth < d.MaxWidth || d.LinkGen < d.MaxGen ? "The drive sits on a slower link than it can use (the slot, or a power-saving setting) - its ceiling drops with it." : "", "w"));
            }
            rows.Add(R(3, "Ceiling", F(ceil) + " MB/s - " + why, "", "i"));
            double cpu = CpuBusy(400); long i0 = 0, k0 = 0, u0 = 0; bool st0 = Native.GetSystemTimes(out i0, out k0, out u0);
            var r = HwTests.Disk(letter, full, run);
            { long i1, k1, u1; if (st0 && Native.GetSystemTimes(out i1, out k1, out u1)) { double b = BusyOf(i1 - i0, k1 - k0 + u1 - u0); if (b >= 85 && !(b <= cpu)) cpu = b; } }   /* the test itself takes little of the processor */
            bool crowd = cpu >= CpuCrowd;
            if (r.Stopped) { rows.Insert(0, R(3, "Verdict", "Stopped - nothing was measured or kept.", "", "u")); return rows; }
            if (r.IoFailed) { rows.Insert(0, R(2, "Verdict", "The disk test hit an error: " + r.Error, "", "m")); return rows; }   /* PC-015/016: a failure, not a slow disk */
            if (r.Error != "") { rows.Insert(0, R(3, "Verdict", "The speed test didn't run: " + r.Error, "", "u")); return rows; }
            if (r.Volume != "") rows.Add(R(3, "Tested on", r.Volume + (r.Path != "" ? " (" + Path.GetDirectoryName(r.Path) + ")" : ""), "", "m"));   /* PC-013 */
            if (r.BusyUnknown) rows.Add(R(3, "Busy before the test", "not known - Windows' busy counter covers all disks together, and this PC has more than one", "", "u"));   /* PC-014 */
            if (!double.IsNaN(r.BusyBefore)) rows.Add(R(r.BusyBefore > 40 ? 1 : 0, "Busy before the test", F(r.BusyBefore) + "%" + (r.Culprit != "" ? " - mostly " + r.Culprit : ""), r.BusyBefore > 40 ? "Something else was using the disk, so the numbers below are lower than the disk can do. Run it again when it's quiet." : "", "m"));
            if (crowd) rows.Add(CpuRow(cpu, "disk"));
            bool win = d != null ? d.System || d == HwSpecs.SystemDisk(s) : (letter ?? "").Trim().TrimEnd(':', '\\') == "";
            DiskJudge(rows, d, ceil, r, cpu, crowd, win, full);
            rows.Add(R(3, "How a disk works", Explain("disk", s), "", "i")); if (d != null && d.MaxWidth > 0) rows.Add(R(3, "How the link works", Explain("link", s), "", "i")); if (!double.IsNaN(r.CliffGb)) rows.Add(R(3, "How the cache works", Explain("cache", s), "", "i"));
            return rows;
        }
        // the numbers against what this disk can do, and the verdict on top (pure). win: the disk Windows runs from
        internal static void DiskJudge(List<string[]> rows, HwSpecs.Disk d, double ceil, HwTests.DiskResult r, double cpu, bool crowd, bool win, bool full)
        {
            bool link = HwSpecs.LinkCeil(d, ceil), ssd = d != null && d.Media == "SSD"; int rlv = HwSpecs.DiskLv(d, r.ReadMBs, ceil, false, crowd), wlv = HwSpecs.DiskLv(d, r.WriteMBs, ceil, true, crowd); bool slow = rlv == 1 || rlv == 2 || wlv == 1 || wlv == 2;
            bool noCeil = d == null || double.IsNaN(ceil) || ceil <= 0;   /* 20 Dec: a USB disk has no known ceiling (NaN) - every "<" was false, so a failing USB drive read green */
            /* 19 Dec (T22-5): with the disk not found, 550 MB/s is a guess - the speeds are shown, never judged against it */
            rows.Add(R(noCeil ? 3 : rlv, "Read", F(r.ReadMBs) + " MB/s" + (noCeil ? "" : " · " + Pct(r.ReadMBs, ceil) + " of its ceiling") + Before(r.Key, r.ReadMBs, 2), "", "m"));
            rows.Add(R(noCeil ? 3 : wlv, "Write", F(r.WriteMBs) + " MB/s" + (noCeil ? " (" : " · " + Pct(r.WriteMBs, ceil) + " of its ceiling (") + Gb(r.Gb) + " written)" + Before(r.Key, r.WriteMBs, 1), "", "m"));
            if (!double.IsNaN(r.CliffGb)) rows.Add(R(1, "Write cache runs out", "after about " + Gb(Math.Max(0.1, r.CliffGb)) + " the speed drops to " + F(r.CliffMBs) + " MB/s", (ssd ? "This SSD" : "This drive") + " writes fast into a small cache, then slows to its real speed. Copying big files or installing large games feels slow once the cache is full - it's how cheaper drives are built, not a fault.", "m"));
            else if (full && r.Gb >= 2 && r.WriteSeries.Count >= 8) rows.Add(R(0, "Write cache", "no drop in " + Gb(r.Gb) + " - steady all the way", "", "m"));
            else if (full && r.Gb >= 2) rows.Add(R(3, "Write cache", "too quick to tell - " + Gb(r.Gb) + " written in under 4 s", "", "m"));   /* PC-023 */
            // the spin gives itself away: a small random read waits half a turn on average, 30,000 / rpm ms
            string kind = ""; if (!double.IsNaN(r.LatMs))
            {
                if (r.LatMs > 2.5 && crowd) kind = "slow, but the processor was busy";
                else if (r.LatMs > 2.5) { double rpm = 30000 / Math.Max(1, r.LatMs - 1); kind = "behaves like a spinning disk (≈ " + (rpm > 6300 ? "7,200" : "5,400") + " rpm: 30,000 ÷ rpm = the half-turn wait)"; }
                else if (r.LatMs > 0.6) kind = "behaves like eMMC, an SD card or a busy SSD";
                else kind = "SSD-fast";
                rows.Add(R(r.LatMs > 2.5 ? (ssd && !crowd ? 2 : win || ssd || crowd ? 1 : d != null && d.Media == "HDD" ? 0 : 3) : 0, "One small read", F(r.LatMs) + " ms · " + F(r.Iops) + " per second - " + kind, r.LatMs > 2.5 && !crowd && d != null && d.Media == "SSD" ? "Every program start and file open waits for this. This is an SSD already, and one answers in about 0.1 ms: something slows it (a nearly full drive, a driver, its cable or slot, or it is wearing out)." : r.LatMs > 2.5 && !crowd ? (win ? "Every program start and file open waits for this. An SSD answers in about 0.1 ms - the single biggest upgrade an older PC can get." : "Normal for a spinning disk or a simple USB drive. Windows isn't on it, so it only matters for what you open from it.") : "", "m"));
            }
            if (r.WriteSeries.Count >= 2) rows.Add(R(3, "Write speed each ½ s", "MB/s " + string.Join(" ", r.WriteSeries.Take(60).Select(z => Math.Round(z).ToString("0", CultureInfo.InvariantCulture)).ToArray()), "", "m"));
            int lv = rows.Max(x => int.Parse(x[0], CultureInfo.InvariantCulture) == 3 ? 0 : int.Parse(x[0], CultureInfo.InvariantCulture));
            string v = lv == 0 && link ? "Fine for an NVMe SSD: " + F(r.ReadMBs) + " MB/s read, " + F(r.WriteMBs) + " MB/s write. Its link could carry " + F(ceil) + "; how fast the drive itself is made for isn't known here."
                : lv == 0 && r.LatMs > 2.5 && !ssd ? "This spinning disk does what its kind should: " + F(r.ReadMBs) + " MB/s read, " + F(r.WriteMBs) + " MB/s write. Fine for storage."
                : lv == 0 ? "This disk does what its kind should: " + F(r.ReadMBs) + " MB/s read, " + F(r.WriteMBs) + " MB/s write (" + Pct(Math.Min(r.ReadMBs, r.WriteMBs), ceil) + " of its ceiling or better)."
                : !double.IsNaN(r.BusyBefore) && r.BusyBefore > 40 ? "The disk was already busy (" + F(r.BusyBefore) + "%" + (r.Culprit != "" ? ", " + r.Culprit : "") + "), so it measured low - that program is what makes the PC feel slow right now."
                : crowd ? "The processor was " + F(cpu) + "% busy, so the disk measured low (" + F(r.ReadMBs) + " MB/s read, " + F(r.WriteMBs) + " MB/s write). That says nothing about the disk - run it again when the PC is quiet."
                : r.LatMs > 2.5 && !ssd && win && !slow ? "A spinning disk: fine for storage, slow for Windows. Moving Windows to an SSD makes this PC feel new."
                : !double.IsNaN(r.CliffGb) ? "Fast at first, then slow: the drive's write cache fills after about " + Gb(Math.Max(0.1, r.CliffGb)) + ". Normal for a low-cost drive; big copies will crawl."
                : d != null && (d.LinkWidth < d.MaxWidth || d.LinkGen < d.MaxGen) && Math.Min(r.ReadMBs, r.WriteMBs) >= ceil * 0.4 && !(r.LatMs > 2.5) ? (Math.Min(r.ReadMBs, r.WriteMBs) >= ceil * 0.8 ? "The disk is as fast as its link allows: " : "Normal for this disk on this link: ") + F(r.ReadMBs) + " MB/s read, " + F(r.WriteMBs) + " MB/s write. The drive itself could do more in a faster slot; it isn't a fault."
                : ssd && !slow && r.LatMs > 2.5 ? "This SSD moves big files fine, but a small read takes " + F(r.LatMs) + " ms (about 0.1 is normal). A nearly full drive, a driver, its slot or wear can do this."
                : (link ? "Slow for an NVMe SSD: " + F(r.ReadMBs) + " MB/s read, " + F(r.WriteMBs) + " MB/s write (its link could carry " + F(ceil) + ")." : "This disk is slower than its kind should be (" + Pct(Math.Min(r.ReadMBs, r.WriteMBs), ceil) + " of its ceiling).") + " A worn or overheating SSD, a nearly full disk, or a slow link can all do this.";
            if (noCeil && lv <= 1 && !(r.LatMs > 2.5 && win) && double.IsNaN(r.CliffGb) && !(!double.IsNaN(r.BusyBefore) && r.BusyBefore > 40)) { lv = Levels.Unknown; v = "Measured " + F(r.ReadMBs) + " MB/s read, " + F(r.WriteMBs) + " MB/s write - Windows didn't say what kind of disk this is, so there's no ceiling to judge it against."; }   /* 17 Dec (T22-5): not "fine" against a guessed 550 MB/s */
            rows.Insert(0, R(lv, "Verdict", v, "", "m"));
        }

        /* 22 Dec: at 100% CPU every speed test measures the crowd, not the part - so it is measured first and said */
        internal const double CpuCrowd = 70;
        internal static double BusyOf(double idle, double total) { return total <= 0 ? double.NaN : Math.Max(0, Math.Min(100, 100 - idle * 100.0 / total)); }   /* kernel time includes idle */
        internal static double CpuBusy(int ms) { long i0, k0, u0, i1, k1, u1; if (!Native.GetSystemTimes(out i0, out k0, out u0)) return double.NaN; System.Threading.Thread.Sleep(ms); if (!Native.GetSystemTimes(out i1, out k1, out u1)) return double.NaN; return BusyOf(i1 - i0, k1 - k0 + u1 - u0); }
        internal static string[] CpuRow(double cpu, string part) { return R(1, "Processor during the test", F(cpu) + "% busy with other work", "The numbers below are lower than the " + part + " can do. Close what's busy and run it again.", "m"); }

        // ---------- memory: sticks, channels, the integrated GPU's share, measured against the ceiling
        internal static List<string[]> Ram(Toolkit.Run run)
        {
            var s = HwSpecs.Get(); var rows = RamParts(s); double ceil = HwSpecs.RamCeilingGBs(s);
            if (run != null) run.Status = L.T("Measuring memory speed (1.5 s)...");
            double cpu = CpuBusy(400); bool crowd = cpu >= CpuCrowd; string mwhy; double got = HwTests.MemoryGBs(run, out mwhy);
            if (double.IsNaN(got)) { rows.Insert(0, R(mwhy == "stopped" ? 3 : 1, "Verdict", mwhy == "stopped" ? "Stopped - nothing was measured or kept." : "The memory test couldn't run: " + mwhy + ".", "", "u")); return rows; }   /* PC-025/026 */
            if (crowd) rows.Add(CpuRow(cpu, "memory"));
            rows.Add(R(!double.IsNaN(ceil) && got < ceil * 0.25 ? 1 : 0, "Measured", F(got) + " GB/s copying" + (double.IsNaN(ceil) ? "" : " · " + Pct(got, ceil) + " of the ceiling (50-70% is normal for a copy)") + Before("ram", got, 1), "", "m"));
            RamJudge(rows, s, got, cpu, crowd);
            rows.Add(R(3, "How memory works", Explain("ram", s), "", "i"));
            return rows;
        }
        // what is fitted, and how (pure)
        internal static List<string[]> RamParts(HwSpecs.Specs s)
        {
            var rows = new List<string[]>(); string type = HwSpecs.RamTypeOf(s); int one = HwSpecs.OneChannelLv(s);
            /* 19 Dec (T99-x): a stick running below its rated speed is never the one cut - those come first, the rest are counted */
            var sticks = s.Rams.OrderByDescending(r => r.Mts > 0 && r.RatedMts > r.Mts + 100 ? 1 : 0).ToList();
            if (sticks.Count > 8) rows.Add(R(3, "More sticks", "+" + (sticks.Count - 8) + " (at their rated speed)", "", "w"));
            foreach (var r in sticks.Take(8)) rows.Add(R(r.Mts > 0 && r.RatedMts > r.Mts + 100 ? 1 : 3, r.Slot == "" ? "Memory stick" : r.Slot, Gb(r.Gb) + (type != "" ? " " + type : "") + " · " + (r.Mts > 0 ? r.Mts + " MT/s" : "speed not reported") + (r.RatedMts > r.Mts + 100 ? " (rated " + r.RatedMts + ")" : ""), r.RatedMts > r.Mts + 100 ? "Below its rated speed: XMP / EXPO may be off in the BIOS, the other stick may be slower, or the board or processor can't run it faster." : "", "w"));
            rows.Add(R(s.RamGb < 8 ? 1 : 0, "Total", Gb(s.RamGb) + (s.RamGb < 8 ? " - tight for Windows 11 and a browser" : ""), "", "w"));
            rows.Add(R(s.Channels == 1 ? one : s.Channels == 0 ? 3 : 0, "Channels", s.Channels == 0 ? "not reported by Windows - can't tell" : s.Channels + (s.Channels == 1 ? " - single channel: half the memory speed" : s.Channels == 2 ? " - dual channel" : s.Channels == 3 ? " - triple channel" : " - quad channel or more"), s.Channels != 1 ? "" : HwSpecs.IsVm(s) ? "A virtual machine: its memory is the host PC's." : HwSpecs.StickFits(s) ? "Adding a second matching stick doubles memory speed - the integrated graphics gain the most." : s.Soldered ? "" : "This PC has no free memory slot, so that is how it was built.", "i"));
            double ceil = HwSpecs.RamCeilingGBs(s);
            if (!double.IsNaN(ceil)) rows.Add(R(3, "Ceiling", F(ceil) + " GB/s = " + s.Rams.Max(x => x.Mts) + " MT/s × 8 bytes × " + HwSpecs.ChText(s) + (s.Rams.Any(x => x.MtsGuessed) ? " (the sticks' rated speed - Windows didn't report the speed they run at)" : ""), "", "i"));
            var ig = s.Gpus.FirstOrDefault(g => g.Integrated);
            if (ig != null) rows.Add(R(one == 1 ? 1 : 3, "Built-in graphics borrows", "up to " + Gb(ig.SharedMb / 1024) + " of this memory (" + ig.Name + ")", s.Channels == 1 ? "Built-in graphics have no memory of their own: on one channel they get half the speed - games and video show it first." : "", "w"));
            return rows;
        }
        // the verdict over those rows (pure)
        internal static void RamJudge(List<string[]> rows, HwSpecs.Specs s, double got, double cpu, bool crowd)
        {
            double ceil = HwSpecs.RamCeilingGBs(s); int one = HwSpecs.OneChannelLv(s); var ig = s.Gpus.FirstOrDefault(g => g.Integrated); var under = s.Rams.Where(x => x.Mts > 0 && x.RatedMts > x.Mts + 100).OrderByDescending(x => x.RatedMts - x.Mts).FirstOrDefault();
            int lv = rows.Max(x => x[0] == "3" ? 0 : int.Parse(x[0], CultureInfo.InvariantCulture));
            if (lv == 0 && (s.Channels == 0 || double.IsNaN(ceil))) lv = Levels.Unknown;   /* 17 Dec (T22-4): channels or the ceiling unknown - measured, not judged */
            rows.Insert(0, R(lv, "Verdict", s.Channels == 0 ? "Memory: " + Gb(s.RamGb) + ", " + F(got) + " GB/s measured - Windows doesn't say how the sticks are wired, so channels can't be judged." + (under != null ? " It runs at " + under.Mts + " of its rated " + under.RatedMts + " MT/s." : "") : one == 1 ? "Single-channel memory: " + Gb(s.RamGb) + " on one channel runs at half the speed it could." + (ig != null ? " The built-in graphics share it, so they lose the most." : "") + (s.Soldered ? " (It's soldered - this can't be changed.)" : " A second matching stick fixes it.")
                : crowd ? "The processor was " + F(cpu) + "% busy, so memory measured low: " + F(got) + " GB/s. " + Gb(s.RamGb) + " on " + HwSpecs.ChText(s) + " - run it again when the PC is quiet."
                : s.RamGb < 8 ? "Memory is fast enough but small (" + Gb(s.RamGb) + "): with a browser open Windows reads programs back from the disk." : under != null ? "Memory runs at " + under.Mts + " of its rated " + under.RatedMts + " MT/s: a board or processor limit, or XMP / EXPO is off in the BIOS. " + Gb(s.RamGb) + " on " + HwSpecs.ChText(s) + ", " + F(got) + " GB/s measured."
                : !double.IsNaN(ceil) && got < ceil * 0.25 ? "Memory measured slow: " + F(got) + " GB/s, " + Pct(got, ceil) + " of what it can do. Run it again with fewer programs open."
                : one == 3 ? "Memory: " + Gb(s.RamGb) + " on one channel, as this PC is built. " + F(got) + " GB/s measured. Nothing to fix."
                : "Memory is set up right: " + Gb(s.RamGb) + " on " + HwSpecs.ChText(s) + ", " + F(got) + " GB/s measured.", "", "m"));
        }

        // ---------- graphics: dedicated vs borrowed memory, the link, which app runs on which card
        internal static List<string[]> Gpu()
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get(); var real = s.Gpus.Where(g => !g.Software).ToList();
            if (real.Count == 0) { rows.Add(R(3, "Verdict", "Windows didn't list a graphics card here (a remote session or a virtual machine shows none).", "", "u")); return rows; }
            var use = GpuUse();   /* luid -> (3D %, dedicated MB used, shared MB used, [app -> %]) */
            foreach (var g in real)
            {
                Tuple<double, double, double, Dictionary<string, double>> u; use.TryGetValue(g.Luid, out u);
                rows.Add(R(-1, (g.Integrated ? "BUILT-IN: " : "GRAPHICS CARD: ") + g.Name, "", "", ""));
                rows.Add(R(3, "Memory", g.Integrated ? (g.DedicatedMb >= 64 ? Gb(g.DedicatedMb / 1024) + " set aside for it" : "none of its own") + " · borrows up to " + Gb(g.SharedMb / 1024) + " of the PC's memory" : Gb(g.DedicatedMb / 1024) + " of its own" + (g.SharedMb > 0 ? " · can borrow " + Gb(g.SharedMb / 1024) + " more" : ""), "", "w"));
                if (u != null) rows.Add(R(!g.Integrated && GpuNow.Spilled(u.Item2, g.DedicatedMb, u.Item3) ? 1 : double.IsNaN(u.Item1) ? 3 : 0, "In use now", F(u.Item1) + "% busy · " + (g.Integrated ? F(u.Item3) + " MB borrowed" : F(u.Item2) + " MB of its memory" + (u.Item3 > 300 ? " + " + F(u.Item3) + " MB borrowed" + (GpuNow.Spilled(u.Item2, g.DedicatedMb, u.Item3) ? " (overflow - stutter)" : "") : "")), "", "m"));
                if (g.MaxWidth > 0)
                {
                    bool low = g.LinkWidth < g.MaxWidth || g.LinkGen < g.MaxGen; bool narrow = u != null && new GpuNow.Snap { Integrated = g.Integrated, LinkWidth = g.LinkWidth, MaxWidth = g.MaxWidth, Busy = u.Item1 }.Narrow(HwLive.HasBattery());
                    double now = HwSpecs.PcieMBs(g.LinkGen, g.LinkWidth), max = HwSpecs.PcieMBs(g.MaxGen, g.MaxWidth);
                    rows.Add(R(narrow ? 1 : 0, "Link", "PCIe " + g.LinkGen + ".0 x" + g.LinkWidth + " (" + F(now / 1000) + " GB/s) now · up to PCIe " + g.MaxGen + ".0 x" + g.MaxWidth + " (" + F(max / 1000) + " GB/s)",
                        narrow ? "Busy and on fewer lanes than it can use: check the card sits in the top full-length slot, or the riser cable." : low ? (g.Integrated ? "Built-in graphics aren't held back by this link." : "Cards lower the link to save power when they have little to do. It is judged by its lanes, and only while the card works hard.") : "", "w"));
                }
                if (u != null) foreach (var a in u.Item4.OrderByDescending(x => x.Value).Take(4)) rows.Add(R(0, "  " + a.Key, F(Math.Min(100, a.Value)) + "% of the card", "", "m"));   /* PC-042: an app is capped like the card */
                if (u != null) rows.Add(R(3, "Counts", "the busiest engine (3D, compute, video), as Task Manager - the same number as My PC › Hardware › Graphics card", "", "i"));   /* PC-041; 21 Dec: every engine now */
            }
            // a gaming laptop's classic: the game on the weak built-in GPU
            var dg = real.FirstOrDefault(g => !g.Integrated); var igp = real.FirstOrDefault(g => g.Integrated); string verdict; int lv = 0;
            var heavy = igp == null ? null : WrongCard(Use3D(igp.Luid));
            Tuple<double, double, double, Dictionary<string, double>> du = null; if (dg != null) use.TryGetValue(dg.Luid, out du); bool dgIdle = du != null && du.Item1 < 10;   /* PC-043: only "waits" when it was seen idle */
            if (dg != null && igp != null && heavy != null && !dgIdle) { lv = 3; verdict = heavy + " runs on the built-in graphics (" + igp.Name + "); the " + dg.Name + " is " + (du == null || double.IsNaN(du.Item1) ? "not measured" : "busy too (" + F(du.Item1) + "%)") + ", so this may be on purpose."; }
            else if (dg != null && igp != null && heavy != null) { lv = 1; verdict = heavy + " runs on the built-in graphics (" + igp.Name + ") while the stronger " + dg.Name + " waits. Settings > System > Display > Graphics > " + heavy + " > High performance."; }
            else if (dg == null) verdict = "Built-in graphics only (" + igp.Name + "): fine for work and video; light games at low settings. " + (s.Channels == 1 && HwSpecs.StickFits(s) ? "On single-channel memory it runs at half speed - a second stick helps most." : "");
            else verdict = dg.Name + " with " + Gb(dg.DedicatedMb / 1024) + " of its own memory" + (igp != null ? ", plus built-in graphics for light work (laptops switch between them)" : "") + ".";
            // 17 Dec (T25-5): an amber "In use now" (its memory nearly full) or "Link" (busy on a narrow link) reaches the verdict
            if (lv == 0) { var amb = rows.FirstOrDefault(x => x[0] == "1" && (x[1] == "In use now" || x[1] == "Link")); if (amb != null) { lv = 1; verdict = verdict.Trim() + " " + (amb[1] == "Link" ? "It's busy on fewer lanes than it can use - see Link." : "Its own memory is nearly full right now - see In use now."); } }
            // 21 Dec (the GPU view): what each engine does, temperature, power, clocks and what holds it back - the shared reader
            GpuNow.Snap gn = null; try { gn = GpuNow.Get(5); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu tool: " + e.Message); }
            if (gn != null && gn.Real)
            {
                foreach (var gr in GpuNow.Rows(gn).Where(z => z[1] == "Temperature" || z[1] == "Power" || z[1] == "Clocks" || z[1] == "Held back by" || z[1] == "Resizable BAR" || z[1] == "Not read")) rows.Add(gr);
                int glv; GpuNow.Verdict(gn, out glv); if (lv == 0 && glv == 1 && gn.Held == "hardware" && !gn.Hot()) { lv = 1; verdict = verdict.Trim() + " It slows itself down right now (heat or power) - see Held back by."; }
                if (lv == 0 && glv == 1 && gn.Hot()) { lv = 1; verdict = verdict.Trim() + " It is held back by heat right now - see Temperature."; }
            }
            rows.Insert(0, R(lv, "Verdict", verdict.Trim(), "", "m"));
            rows.Add(R(3, "How graphics work", Explain("gpu", s), "", "i")); if (real.Any(g => g.MaxWidth > 0)) rows.Add(R(3, "How the link works", Explain("link", s), "", "i"));
            return rows;
        }
        // a game or a 3D program on the weak card. The desktop and browsers belong there: it saves power, and the big card gains them nothing
        static readonly HashSet<string> Light = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "dwm", "explorer", "chrome", "msedge", "msedgewebview2", "firefox", "brave", "opera", "vivaldi", "zen", "AdeeboMeter" };
        internal static string WrongCard(Dictionary<string, double> use3D) { return use3D.Where(x => x.Value > 25 && !Light.Contains(x.Key)).OrderByDescending(x => x.Value).Select(x => x.Key).FirstOrDefault(); }
        static Dictionary<string, double> Use3D(long luid)
        {
            var r = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); GpuNow.Snap sn = null; try { sn = GpuNow.Get(5); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu use: " + e.Message); }
            var c = sn == null ? null : sn.Cards.FirstOrDefault(z => z.Luid == luid); if (c == null) return r;
            foreach (var kv in c.Pid3D) { if (kv.Value < 1) continue; string n = GpuNow.NameOf(kv.Key); double o; r.TryGetValue(n, out o); r[n] = Math.Min(100, o + kv.Value); } return r;
        }
        // GPU use per card - 21 Dec (duplicate reads): from the one GPU reader (GpuNow, every card), the busiest engine as Task
        // Manager - the same number the GPU page and gpu_now give
        static Dictionary<long, Tuple<double, double, double, Dictionary<string, double>>> GpuUse()
        {
            var r = new Dictionary<long, Tuple<double, double, double, Dictionary<string, double>>>();
            GpuNow.Snap sn = null; try { sn = GpuNow.Get(5); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("gpu use: " + e.Message); }
            if (sn == null) return r;
            foreach (var c in sn.Cards)
            {
                var apps = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in c.PidBusy) { if (kv.Value < 1) continue; string n = GpuNow.NameOf(kv.Key); double o; apps.TryGetValue(n, out o); apps[n] = Math.Min(100, o + kv.Value); }
                r[c.Luid] = Tuple.Create(c.Busy, double.IsNaN(c.DedUsedMb) ? 0 : c.DedUsedMb, double.IsNaN(c.SharedUsedMb) ? 0 : c.SharedUsedMb, apps);
            }
            return r;
        }

        // ---------- the processor under load: how fast it really runs, and what holds it back
        // the shared reason (HwLive.HeldWhy) as the end of the verdict; what the test itself saw comes before a guess
        internal static string HeldSaid(HwTests.CpuResult r, bool saver, bool onBat, string plan)
        {
            string why = HwLive.HeldWhy(r.Limit, saver, onBat, plan);
            if (why == "battery saver") return "battery saver is on."; if (why == "running on battery") return "it's on battery.";
            if (why == "a firmware limit: heat or power") return "a firmware limit, for heat or power. The limit itself is set to " + F(r.Limit) + "%" + (r.PerfAvg > r.Limit + 1 ? ": short bursts can go over it, which lifts the average." : ".");   /* 22 Dec: two figures, each said for what it is - "held back to 86% ... it allows 77%" read as a contradiction */
            if (r.PerfFirst - r.PerfLast > 20) return "it slowed within seconds - heat, or the end of its short boost (a power limit).";
            return why == "the power plan" ? "the power plan (" + plan + ") limits it." : "heat or a power limit (the maker's app may have a quiet / eco mode on).";
        }
        // on battery or in battery saver a slower processor is how it is meant: worth knowing, never a fault
        internal static int CpuLv(double perf, bool onPurpose) { return double.IsNaN(perf) || perf <= 0 ? 3 : perf >= 85 ? 0 : perf < 60 && !onPurpose ? 2 : 1; }
        internal static List<string[]> Cpu(Toolkit.Run run)
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get(); int rated = HwLive.BaseMhz(s, HwLive.Get(600));   /* 22 Dec: the one base speed, as My PC › Hardware */
            rows.Add(R(3, "Processor", (s.Cpu == "" ? "not reported" : s.Cpu) + " · " + s.Cores + " cores / " + s.Threads + " threads · rated " + (rated > 0 ? (rated / 1000.0).ToString("0.0#", CultureInfo.CurrentCulture) + " GHz" : "?"), "", "w"));
            if (run != null) run.Status = L.T("Running every core for 3 seconds...");
            var r = HwTests.Cpu(run);
            if (r.Stopped) { rows.Insert(0, R(3, "Verdict", "Stopped - nothing was measured; the last full score is kept.", "", "u")); return rows; }
            Func<double, string> ghz = p => rated <= 0 || double.IsNaN(p) ? "" : " ≈ " + (rated * p / 100000).ToString("0.0#", CultureInfo.CurrentCulture) + " GHz";
            var plsC = System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus; bool onBat = plsC == System.Windows.Forms.PowerLineStatus.Offline, plugUnk = plsC == System.Windows.Forms.PowerLineStatus.Unknown, saver = HwSpecs.BatterySaver();   /* T47-5: unknown isn't "plugged in" */
            if (r.PerfAvg <= 0) r.PerfAvg = double.NaN;   /* 0%: not reported (some virtual machines) */
            if (!double.IsNaN(r.PerfAvg))
            {
                rows.Add(R(CpuLv(r.PerfAvg, onBat || saver), "Speed under full load", F(r.PerfAvg) + "% of its rated speed" + ghz(r.PerfAvg), "", "m"));
                if (r.PerfFirst - r.PerfLast > 20) rows.Add(R(1, "Slowed while running", F(r.PerfFirst) + "% → " + F(r.PerfLast) + "% within 3 seconds", "It slowed within seconds: heat, or the processor dropping from its short boost to the power it can hold (normal on laptops). If it keeps dropping further, clean the vents and fan and don't run it on a bed or lap.", "m"));
            }
            rows.Add(R(3, "Work done", F(r.Score) + " million steps/s on all threads · " + F(r.OneScore) + " on one" + Before("cpu", r.Score, 1), "", "m"));
            rows.Add(R(onBat ? 1 : plugUnk ? 3 : 0, "Power", (onBat ? "on battery" : plugUnk ? "power source not reported" : "plugged in") + (saver ? " · battery saver ON" : "") + (s.Power != "" ? " · plan: " + s.Power : ""), onBat || saver ? "Laptops hold the processor back on battery and in battery saver - plug in for full speed." : "", "w"));
            string v; int lv;
            if (double.IsNaN(r.PerfAvg)) { lv = 3; v = "Windows didn't report the processor's speed here, so only the work done is shown (compare it with the next run)."; }
            else if (r.PerfAvg >= 85 && !HwLive.Live.Slowed(r.Limit, r.PerfAvg)) { lv = 0; v = "The processor runs at full speed under load (" + F(r.PerfAvg) + "%" + ghz(r.PerfAvg) + ")."; }
            else { lv = Math.Max(1, CpuLv(r.PerfAvg, onBat || saver)); v = "Held back: it averaged " + F(r.PerfAvg) + "% of its rated speed under full load" + ghz(r.PerfAvg) + " - " + HeldSaid(r, saver, onBat, s.Power); }
            /* 19 Dec (T25-6): full speed on average, but it slowed within seconds or runs on battery - the verdict says it and is amber */
            if (lv == 0 && r.PerfFirst - r.PerfLast > 20) { lv = 1; v += " But it slowed within seconds (" + F(r.PerfFirst) + "% → " + F(r.PerfLast) + "%) - heat or the short boost ending; a longer load may run slower."; }
            else if (lv == 0 && (onBat || saver)) { lv = 1; v += " It's " + (saver ? "on battery saver" : "on battery") + " - plugged in it may hold more."; }
            rows.Insert(0, R(lv, "Verdict", v, "", "m"));
            rows.Add(R(3, "How cores work", Explain("cores", s), "", "i")); rows.Add(R(3, "How the clock works", Explain("clock", s), "", "i"));
            return rows;
        }

        // ---------- is it the internet, or what's between the internet and the files?
        internal static List<string[]> NetCap(Monitor m, Toolkit.Run run)
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get();
            var spd = SpeedTest.Last; double plan = spd != null && !double.IsNaN(spd.Down) ? spd.Down : double.NaN; int rate; lock (m.L) rate = m.AdapterKind == "Wi-Fi" ? m.RxRate : -1;   /* plugged into a cable since: the Wi-Fi's last speed isn't the limit */
            rows.Add(R(3, "Internet (last speed test)", double.IsNaN(plan) ? "no speed test yet this session - Toolbox > Speed test" : F(plan) + " Mbps = " + F(plan / 8) + " MB/s", "", double.IsNaN(plan) ? "u" : "m"));
            if (!double.IsNaN(s.NicMbps)) rows.Add(R(LinkFull(s, plan) ? 0 : !double.IsNaN(plan) && s.NicMbps < plan * 1.1 ? 1 : s.NicMbps <= 100 && s.NicKind == "Cable" ? 1 : 0, "This PC's link", s.NicKind + " · " + F(s.NicMbps) + " Mbps" + (s.Nic != "" ? " (" + Cutl(s.Nic, 40) + ")" : ""),
                s.NicKind == "Cable" && s.NicMbps <= 100 ? "A cable link at 100 Mbps: a damaged cable (one of 4 pairs broken), an old cable, or a 100 Mbps port. Most PCs and routers do 1,000." : LinkFull(s, plan) ? "The speed test filled this link. That is all a link like this carries, not a fault." : !double.IsNaN(plan) && s.NicMbps < plan * 1.1 ? "The speed test filled this link, so the link may be the limit, not your provider." : "", "w"));
            if (rate > 0) rows.Add(R(!double.IsNaN(plan) && rate * 0.6 < plan * 1.1 ? 1 : 0, "Wi-Fi link rate",   /* bug-hunt ML-164: judged by the verdict's own 60% rule */ rate + " Mbps (real throughput is about 60% of this)", !double.IsNaN(plan) && rate * 0.6 < plan * 1.1 ? "Wi-Fi delivers about 60% of its link rate, so this Wi-Fi may be the limit in the last speed test. Test once more on a cable, or closer to the router on 5 GHz." : "", "w"));
            if (Usb2(s.Nic)) rows.Add(R(1, "USB adapter", "a USB 2 network adapter tops out near 300 Mbps", "Plug it into a blue USB 3 port, or use a USB 3 adapter.", "w"));
            // the disk can be the slowest part of a download: 1 Gbps internet = 125 MB/s. No speed test yet: no disk work either (PC-030)
            if (double.IsNaN(plan)) { rows.Insert(0, R(3, "Verdict", "Run a speed test first (Toolbox > Speed test); then this compares your plan with every part on the way to your files.", "", "u")); rows.Add(R(3, "How the link works", Explain("net", s), "", "i")); return rows; }
            double wr = HwTests.LastNum("disk", 1);   /* the Windows drive's own result (downloads land there) */
            if (double.IsNaN(wr)) { if (run != null) run.Status = L.T("Quick disk write test (256 MB)..."); var dr = HwTests.Disk("", false, run); wr = dr.WriteMBs; }
            if (!double.IsNaN(wr)) rows.Add(R(!double.IsNaN(plan) && wr < plan / 8 ? 2 : 0, "Disk write speed", F(wr) + " MB/s = " + F(wr * 8) + " Mbps", !double.IsNaN(plan) && wr < plan / 8 ? "Downloads can't land faster than the disk writes: your disk, not your internet, is the limit." : "", "m"));
            rows.Insert(0, CapSay(s, plan, rate, wr));
            rows.Add(R(3, "How the link works", Explain("net", s), "", "i"));
            return rows;
        }
        internal static bool Usb2(string nic) { return Regex.IsMatch(nic ?? "", @"USB ?2(\.0)?(?![\d.])", RegexOptions.IgnoreCase); }   /* not "USB 2.5GbE" */
        // the speed test came over the same link, so it can't be wider than the link: near the link's top, the link MAY be the limit (pure)
        internal static string[] CapSay(HwSpecs.Specs s, double plan, int rate, double wr)
        {
            string v; int lv = 0; double top = rate > 0 ? rate : s.NicMbps;
            double link = Math.Min(double.IsNaN(s.NicMbps) ? double.MaxValue : s.NicMbps, rate > 0 ? rate * 0.6 : double.MaxValue);
            if (double.IsNaN(plan)) { lv = 3; v = "Run a speed test first (Toolbox > Speed test); then this compares your plan with every part on the way to your files."; }
            else if (!double.IsNaN(wr) && wr * 8 < plan && wr * 8 < link) { lv = 2; v = "Your internet does " + F(plan) + " Mbps, but your disk can only take " + F(wr) + " MB/s (" + F(wr * 8) + " Mbps). Big downloads are limited by the disk, not your provider."; }
            else if (LinkFull(s, plan) && !(rate > 0)) v = "Your internet fills your " + F(s.NicMbps) + " Mbps link: " + F(plan) + " Mbps is all a link like this carries. Nothing is wrong. Only a faster port and cable could show more.";
            else if (plan > top * 1.05) { lv = 1; v = "The last speed test got " + F(plan) + " Mbps, more than this " + (rate > 0 ? "Wi-Fi" : "network") + " link carries now (" + F(top) + "). The link is slower than it was, or the test used another one. Run the speed test again."; }
            else if (link < plan * 1.1) { lv = 1; v = "The speed test reached " + F(plan) + " Mbps over a " + F(top) + " Mbps " + (rate > 0 ? "Wi-Fi link, about all such a link carries in practice. Your Wi-Fi may be the limit, not your provider. Test once more on a cable to know." : "link, so the link may be the limit, not your provider. A faster port or cable would show it."); }
            else if (link == double.MaxValue || double.IsNaN(wr)) { lv = 3; v = "Nothing found capping your internet in what could be read - " + (link == double.MaxValue ? "Windows didn't say the link speed" : "") + (link == double.MaxValue && double.IsNaN(wr) ? ", and " : "") + (double.IsNaN(wr) ? "the disk wasn't measured" : "") + ".";   /* 19 Dec (T25-2): unmeasured parts are said, never "nothing caps it" */ }
            else v = "Nothing on this PC caps your internet: link " + (double.IsNaN(s.NicMbps) ? "?" : F(s.NicMbps)) + " Mbps, disk " + F(wr * 8) + " Mbps, internet " + F(plan) + " Mbps.";
            return R(lv, "Verdict", v, "", "m");
        }
        static string Cap(string s) { return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }
        static string Cutl(string s, int n) { return s.Length <= n ? s : s.Substring(0, n - 1) + "…"; }

        // ---------- why is the PC struggling? The same depth as a network diagnosis: what's full, what that does, why it's full,
        // who, the maths behind the feeling, and what fixes it (with how much it frees) - not just "close something".
        // whose memory comes back when it's closed, the biggest first. A program the guide doesn't know counts too (it can be the one that holds it all);
        // a part of Windows doesn't. AdeeboMeter is only named when nothing else is bigger, and nothing is that frees almost nothing
        internal static List<AppStat> ToClose(List<AppStat> apps, double usedMb)
        {
            var l = apps.Where(a => a.Name == "AdeeboMeter" || a.Name != "Memory Compression" && a.Name != "Registry" && a.Name != "Secure System" && Culprit.CanClose(a.Name)).OrderByDescending(a => a.Mem).ToList();
            if (l.Count > 0 && l[0].Name != "AdeeboMeter") l.RemoveAll(a => a.Name == "AdeeboMeter");
            return l.Where(a => a.Mem / 1048576.0 >= Math.Max(100, usedMb * 0.03)).Take(2).ToList();
        }
        internal static List<string[]> WhySlow(Monitor m)
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get(); var sd = HwSpecs.SystemDisk(s);
            var v = PcHealth.Sample(); var io0 = PcHealth.IoNow(); Thread.Sleep(900); v = PcHealth.Sample(); string mover = PcHealth.MoverSince(io0, PcHealth.IoNow()); if (mover == "") mover = PcHealth.TopIo();   /* 22 Dec: who moves the data now, not a minute ago */
            Func<string, double> c = k => { double x; return v.TryGetValue(k, out x) ? x : double.NaN; };
            double cpu = m.Cpu.Avg(10), mem = m.Mem.Last, faults = c("faults"), commit = c("commit"), limit = c("limit"), dms = c("diskms"), q = c("queue"), perf = c("perf"), dpc = c("dpc") + c("intr"), busy = Math.Max(0, Math.Min(100, 100 - c("idle"))); double winDisk = m.Disk.Avg(5); if (!double.IsNaN(winDisk)) busy = winDisk;   /* the disk Windows runs from, not the average of all */
            if (double.IsNaN(cpu)) cpu = m.Cpu.Last;
            List<AppStat> apps; lock (m.L) apps = m.Apps.Where(a => a.Name != "Idle" && a.Name != "_Total").ToList();
            Func<AppStat, string> who = a => { var e = global::AdeeboMeter.Explain.Find(a.Name); string nm = e != null && !string.IsNullOrEmpty(e.Friendly) ? e.Friendly : a.Name; return nm + (a.Count > 1 ? " (" + a.Count + " processes" + (e != null && (e.Tag ?? "").IndexOf("tab", StringComparison.OrdinalIgnoreCase) >= 0 ? "; one per tab" : "") + ")" : ""); };
            var pick = Culprit.Of(m); Func<AppStat, string> named = a => Culprit.IsWindows(a.Name) ? Culprit.English(a.Name) : who(a);   /* 21 Dec: the headline's own pick - one culprit on one screen */
            Func<AppStat, int> closeable = a => { var e = global::AdeeboMeter.Explain.Find(a.Name); return e == null ? 1 : e.Close; };
            double ramMb = s.RamGb * 1024, usedMb = ramMb * (double.IsNaN(mem) ? 0 : mem) / 100;
            // the slowest part of a page read back from the disk: what one costs on this disk (measured if we have it)
            double readMs = HwTests.LastNum("disk", 3); if (double.IsNaN(readMs)) readMs = sd != null && sd.Media == "HDD" ? 10 : 0.15;
            if (!double.IsNaN(dms) && dms > readMs) readMs = dms;
            var pts = PcRecord.Mine(m); var past = new Situation.In(); if (pts.Count >= 3) PcRecord.Into(past, pts); var red = new HashSet<string>(StringComparer.Ordinal);   /* 22 Dec: the lines Home draws - a full memory that causes no waiting, or five busy seconds, is amber here too */
            var causes = new List<Tuple<double, string, string, string, string>>();   /* weight, what's full, what that does, the maths, why */
            // 1. memory
            if (mem > 90 || (commit / limit) > Limits.CommitRed || (faults > Limits.PagesAmber && (mem > 80 || (commit / limit) > Limits.CommitAmber)))   /* pages read back alone are often files being opened */
            {
                double waitMs = double.IsNaN(faults) ? double.NaN : faults * readMs;   /* each page read back waits for the disk */
                var hogs = apps.OrderByDescending(a => a.Mem).Take(3).ToList();
                bool small = s.RamGb > 0 && s.RamGb < 8; var leak = PcHealth.Leaks().FirstOrDefault(x => x[0] != "0" && x[0] != "3");
                causes.Add(Tuple.Create(Math.Max(mem, double.IsNaN(faults) ? 0 : Math.Min(100, faults / 5)) + 10,
                    "Memory is " + F(mem) + "% full (" + F(usedMb / 1024) + " of " + Gb(s.RamGb) + ")" + (limit > 0 && !double.IsNaN(commit) ? ", " + F(100 * commit / limit) + "% of what Windows promised programs" : ""),
                    "When memory is full, Windows moves parts of programs you're not using this second to the disk, and reads them back the moment you touch them again (paging). Each read-back waits for the disk - so the click waits, the tab freezes, the typing lags.",
                    double.IsNaN(faults) ? "" : F(faults) + " pages read back a second × " + F(readMs) + " ms each (" + (sd != null && sd.Media == "HDD" ? "spinning disk" : "this disk") + ") ≈ " + F(waitMs) + " ms of waiting every second" + (waitMs > 500 ? " - that's the freezing you feel" : waitMs > 100 ? " - noticeable as stutter" : " - small on this fast disk, so you'll notice it mostly as apps reloading"),
                    small ? "This PC has only " + Gb(s.RamGb) + " - Windows and a browser alone fill that." : leak != null ? "Something grows and never gives memory back: " + leak[1] + " (" + leak[2] + ")." : hogs.Count > 0 ? "It's the apps: " + string.Join(", ", hogs.Select(a => who(a) + " " + Draw.MemStr(a.Mem)).ToArray()) + "." : ""));
            }
            if (causes.Count > 0 && Limits.Short(mem, 100 * commit / limit, faults) || causes.Count > 0 && (past.MemLv == 2 || mem > 95)) red.Add(causes[0].Item2);
            // 2. the processor
            if (cpu > 80 || (!double.IsNaN(perf) && perf < 60 && cpu > 40))
            {
                double eff = double.IsNaN(perf) ? double.NaN : s.Cores * perf / 100;
                var hog = pick.Named ? pick.App : null; string crowd = pick.K == Culprit.Kind.None ? "No single program stands out - many small ones share it." : "";
                bool held = !double.IsNaN(perf) && perf < 70;
                causes.Add(Tuple.Create(cpu, "The processor is " + F(cpu) + "% busy" + (held ? " - and running at only " + F(perf) + "% of its speed" : ""),
                    "Every program takes turns on the " + s.Cores + " cores. When they're all busy, each click and keystroke waits in line for a turn - the PC feels sluggish even though nothing is 'broken'.",
                    held ? s.Cores + " cores × " + F(perf) + "% speed ≈ " + F(eff) + " cores' worth of work - " + F(100 - perf) + "% of the processor is switched off by heat or power settings" : hog != null ? Cap(named(hog)) + " alone uses " + F(hog.Cpu) + "% of the whole processor" : "",
                    held ? (HwSpecs.BatterySaver() ? "Battery saver is on." : System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline ? "It's on battery - laptops slow down to last longer." : "It's hot or a power setting caps it (plan: " + (s.Power == "" ? "?" : s.Power) + ").") : hog != null ? Cap(named(hog)) + " is doing the work." : crowd));
            }
            if (cpu > 88 && causes.Count > 0) red.Add(causes[causes.Count - 1].Item2); else if (perf < 60 && cpu > 40 && causes.Count > 0 && System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus != System.Windows.Forms.PowerLineStatus.Offline) red.Add(causes[causes.Count - 1].Item2);   /* on battery it's meant to run slower */
            // 3. the disk
            bool waits = busy > 80 || dms > 30 && !(q < 0.5) && !(busy < 20);   /* 22 Dec (outside test): 82 ms per request with nothing waiting and the disk 20% busy slows nobody down */
            if (waits)
            {
                string top = mover == "" ? "" : Culprit.English(mover); double waitQ = double.IsNaN(q) || double.IsNaN(dms) ? double.NaN : q * dms;
                causes.Add(Tuple.Create(Math.Max(busy, Math.Min(100, dms)), "The disk is " + F(busy) + "% busy, " + F(dms) + " ms per request",
                    "Programs start, files open and memory pages come back only as fast as the disk answers. A busy disk makes everything queue behind it - even things that have nothing to do with the program using it.",
                    double.IsNaN(waitQ) ? "" : F(q) + " requests waiting × " + F(dms) + " ms each ≈ " + F(waitQ) + " ms before a new one even starts (Little's law: wait = queue × time per request)",
                    (top != "" ? Cap(top) + " is moving the most data. " : "") + (sd != null && sd.Media == "HDD" ? "Windows runs from a spinning disk, which can only do about 100 small reads a second - an SSD does thousands." : "")));
            }
            if (waits && (past.DiskShare >= 0.5 || dms > Limits.DiskMsRed)) red.Add(causes[causes.Count - 1].Item2);
            // 4. drivers
            if (dpc > Limits.DriverAmber) causes.Add(Tuple.Create(dpc * 4, "Drivers take " + F(dpc) + "% of the processor", "Drivers interrupt the processor to handle hardware (Wi-Fi, sound, USB). A misbehaving one interrupts so often that sound crackles and the mouse jumps.", "", "Usually the Wi-Fi, audio or graphics driver - update them from the PC maker's site.")); if (dpc > Limits.DriverRed) red.Add(causes[causes.Count - 1].Item2);
            if (causes.Count == 0)
            {
                bool blind = double.IsNaN(cpu) || double.IsNaN(mem) || double.IsNaN(busy);   /* 19 Dec (T25-3): a reading not taken is no all-clear */
                var hidden = Hidden(m).Where(x => x[1] != "Verdict" && (x[0] == "1" || x[0] == "2")).Take(4).ToList();
                bool amberRow = hidden.Count > 0 || rows.Any(z => z[0] == "1" || z[0] == "2");
                rows.Add(R(blind ? 3 : amberRow ? 1 : 0, "Verdict", (blind ? "Nothing found struggling in what could be read: processor " : amberRow ? "No single cause stands out, but some readings below are amber: processor " : "Nothing on this PC is struggling right now: processor ") + F(cpu) + "%, memory " + F(mem) + "%, disk " + F(busy) + "% busy. If something feels slow, it's that app or the network - or press Ctrl+Alt+S the moment it happens.", "", "m"));
                rows.AddRange(hidden);
                return rows;
            }
            var main = causes.OrderByDescending(t => red.Contains(t.Item2) ? 1 : 0).ThenByDescending(t => t.Item1).First(); int mainLv = red.Contains(main.Item2) ? 2 : 1;
            rows.Add(R(-1, "WHAT'S FULL", "", "", ""));
            rows.Add(R(mainLv, "1. Symptom", main.Item2, "", "m"));
            rows.Add(R(3, "2. What that does", main.Item3, "", "i"));
            if (main.Item4 != "") rows.Add(R(1, "3. The maths", main.Item4, "", "m"));
            if (main.Item5 != "") rows.Add(R(1, "4. Why it's full", main.Item5, "", "m"));
            foreach (var o in causes.Where(t => t != main)) rows.Add(R(1, "Also", o.Item2 + (o.Item4 != "" ? " - " + o.Item4 : ""), o.Item3, "m"));
            // what to do, each with what it would give back
            rows.Add(R(-1, "WHAT FIXES IT", "", "", ""));
            int n = 0;
            if (main.Item2.StartsWith("Memory", StringComparison.Ordinal))
            {
                foreach (var a in ToClose(apps, usedMb))
                { double after = Math.Max(0, (usedMb - a.Mem / 1048576.0) / ramMb * 100); rows.Add(R(3, "Fix " + (++n), "Close " + who(a) + " - frees about " + Draw.MemStr(a.Mem) + ", memory drops to ≈ " + F(after) + "%" + (after < 80 ? " and the paging stops" : ""), "", "i")); }
                if (s.RamGb > 0 && s.RamGb <= 8 && !s.Soldered) rows.Add(R(3, "Fix " + (++n), "Add memory: " + Gb(s.RamGb) + " → " + Gb(s.RamGb * 2) + (s.Channels == 1 && HwSpecs.StickFits(s) ? " (a second stick also doubles memory speed)" : ""), "", "i"));
            }
            else if (main.Item2.StartsWith("The processor", StringComparison.Ordinal))
            {
                if (main.Item2.Contains("speed")) rows.Add(R(3, "Fix " + (++n), "Plug in, turn battery saver off, and pick Best performance (Settings > System > Power) - that gives back the switched-off part", "", "i"));
                var hog = pick.Named ? pick.App : null; if (hog != null && hog.Cpu > 20) rows.Add(R(3, "Fix " + (++n), (pick.K == Culprit.Kind.Windows ? "Let " + named(hog) + " finish (it isn't a program to close) - it uses about " : (closeable(hog) == 0 ? "Close or pause " : "Wait for, or restart, ") + who(hog) + " - gives back about ") + F(hog.Cpu) + "% of the processor", "", "i"));
            }
            else if (main.Item2.StartsWith("The disk", StringComparison.Ordinal))
            {
                string top = mover == "" ? "" : Culprit.English(mover); if (top != "") rows.Add(R(3, "Fix " + (++n), "Let " + top + " finish, or schedule it for the night (antivirus scans, OneDrive, updates)", "", "i"));
                if (sd != null && sd.Media == "HDD") rows.Add(R(3, "Fix " + (++n), "Move Windows to an SSD - small reads go from about 10 ms to 0.1 ms, a hundred times faster", "", "i"));
            }
            else rows.Add(R(3, "Fix " + (++n), "Update the Wi-Fi, audio and graphics drivers", "", "i"));
            double days = (DateTime.Now - s.Boot).TotalDays; if (days > 14) rows.Add(R(3, "Fix " + (++n), "Restart (it's been " + F(Math.Floor(days)) + " days) - clears leaks and half-finished updates", "", "i"));
            string why = main.Item5 != "" ? " " + main.Item5 : "";
            rows.Insert(0, R(mainLv, "Verdict", main.Item2 + ". " + main.Item3.Split('.')[0] + "." + why + (rows.Any(r => r[1] == "Fix 1") ? " Best fix: " + rows.First(r => r[1] == "Fix 1")[2].Split(DashSep, StringSplitOptions.None)[0].Trim() + "." : ""), "", "m"));
            return rows;
        }

        // ---------- the hidden reasons a PC is slow when the internet is fine
        internal static List<string[]> Hidden(Monitor m)
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get();
            int days = PcMore.DaysAgo(s.Boot, DateTime.Now);
            rows.Add(R(days > 14 ? 1 : 0, "Last restart", PcMore.DaysText(s.Boot, DateTime.Now), days > 14 ? "Windows collects leaks and half-done updates over weeks. A real restart (not shut down - Fast Startup keeps the old state) clears them." : "", "w"));
            if (s.RestartPending) rows.Add(R(1, "Restart waiting", "an update is waiting for a restart", "Until then the update stays half done, and Windows keeps working on it in the background.", "w"));
            rows.Add(R(s.Startup.Count > Limits.StartApps ? 1 : 0, "Start with Windows", s.Startup.Count + " programs" + (s.Startup.Count > 0 ? ": " + string.Join(", ", s.Startup.Take(6).ToArray()) + (s.Startup.Count > 6 ? " …" : "") : ""), s.Startup.Count > Limits.StartApps ? "Each one slows the start and sits in memory. Task Manager > Startup apps turns them off (they still work when you open them)." : "", "w"));
            // browsers: dozens of processes, one bill
            List<AppStat> apps; lock (m.L) apps = m.Apps.ToList();
            foreach (var b in new[] { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi" })
            {
                var mine = apps.Where(a => a.Name.Equals(b, StringComparison.OrdinalIgnoreCase)).ToList(); if (mine.Count == 0) continue;
                double mb = mine.Sum(a => a.Mem) / 1048576.0; int n = mine.Sum(a => Math.Max(1, a.Count));
                rows.Add(R(mb > 3000 ? 1 : 0, "Browser: " + b, F(mb) + " MB in " + n + " processes · " + F(mine.Sum(a => a.Cpu)) + "% processor", mb > 3000 ? "Tabs add up: close what you don't need, or use the browser's sleeping tabs / efficiency mode." : "", "m"));
            }
            bool saver = HwSpecs.BatterySaver(); rows.Add(R(saver || Regex.IsMatch(s.Power, "saver", RegexOptions.IgnoreCase) || HwSpecs.PlanIsSaver() ? 1 : 0, "Power", (s.Power == "" ? "plan not readable" : "plan: " + s.Power) + (saver ? " · battery saver ON" : ""), saver ? "Battery saver holds the processor back." : HwSpecs.PlanIsSaver() ? "This is Windows' Power saver plan: it holds the processor back." : "", "w"));
            var sd = HwSpecs.SystemDisk(s);
            if (sd != null) rows.Add(R(sd.Media == "HDD" ? 2 : 0, "Windows is on", (sd.Media == "HDD" ? "a spinning hard disk" : sd.Media == "" ? "a disk of unreported kind" : "an " + sd.Media) + " (" + sd.Name + ")", sd.Media == "HDD" ? "The biggest single cause of a slow PC. An SSD makes start-up and every program open several times faster." : "", "w"));
            bool freeRead = false; try { var di = new DriveInfo(HwSpecs.SystemLetter()); double fr = (double)di.AvailableFreeSpace / di.TotalSize; freeRead = true; int dlv = Limits.Drive(di.AvailableFreeSpace, di.TotalSize); rows.Add(R(dlv, "Free space on " + di.Name.TrimEnd('\\'), (fr * 100).ToString("0", CultureInfo.CurrentCulture) + "% free", dlv == 1 || dlv == 2 ? "An SSD slows down when nearly full, and Windows can't update. Toolbox > Where did my space go?" : "", "w")); } catch (IOException) { } catch (ArgumentException) { }
            rows.Add(R(s.RamGb < 8 ? 1 : 0, "Memory", Gb(s.RamGb) + " · " + HwSpecs.ChText(s), s.RamGb < 8 ? "8 GB is the comfortable minimum for Windows and a browser." : "", "w"));
            var errs = Errors(30); var loose = LooseRows(errs); errs = errs.Where(e => !Loose(e.Item1)).ToList(); int bad = errs.Sum(e => Math.Max(0, e.Item3)); bool unread = bad == 0 && errs.Any(e => e.Item3 < 0);   /* review: an unreadable log is never "none" */
            if (unread) rows.Add(R(3, "Hardware errors (30 days)", "couldn't be read - Windows' System log didn't answer", "", "u"));
            else rows.Add(R(Math.Max(DiskErrLv(errs), bad > 0 ? 1 : 0), "Hardware errors (30 days)", bad == 0 ? "none" : string.Join(" · ", errs.Where(e => e.Item3 > 0).Select(e => e.Item3 + " " + (e.Item3 == 1 ? Singular(e.Item2) : e.Item2)).ToArray()) + (errs.Any(e => e.Item3 < 0) ? " · a log couldn't be read" : ""), bad > 0 ? (DiskErrLv(errs) > 0 ? DiskErrSay(errs) + " " : "") + (errs.Any(e => e.Item1 == "power" && e.Item3 > 0) ? "Sudden power-offs mean a crash, overheating or a weak battery / charger." : "") : "", "w"));
            rows.AddRange(loose); string pat = PcRecord.Pattern(); if (pat != "") rows.Add(R(3, "When it felt slow", pat, "", "m"));
            var top = rows.Where(x => x[0] == "2").Concat(rows.Where(x => x[0] == "1")).FirstOrDefault();
            // 17 Dec (T25-3): "an SSD with room" only when the disk's kind and its free space were both read
            var notRead = new List<string>(); if (unread) notRead.Add("the hardware error log"); if (sd == null || sd.Media == "") notRead.Add("the kind of disk Windows is on"); if (!freeRead) notRead.Add("its free space");
            rows.Insert(0, R(top == null ? (notRead.Count > 0 ? 3 : 0) : int.Parse(top[0], CultureInfo.InvariantCulture), "Verdict", top == null ? (notRead.Count > 0 ? "None of the usual hidden causes found - but " + string.Join(" and ", notRead) + " couldn't be read." : "None of the usual hidden causes: restarted recently, few startup apps, an SSD with room, no hardware errors.") : "The likeliest hidden cause: " + top[1].ToLowerInvariant() + " - " + top[2] + ". " + top[3], "", "i"));
            return rows;
        }
        static string Singular(string w) { return w.EndsWith("errors", StringComparison.Ordinal) ? w.Substring(0, w.Length - 1) : w.EndsWith("power-offs", StringComparison.Ordinal) ? w.Substring(0, w.Length - 1) : w.EndsWith("resets", StringComparison.Ordinal) ? w.Substring(0, w.Length - 1) : w; }   /* "1 sudden power-off", not "1 sudden power-offs" */
        // (key, words, count): disk errors, controller resets, hardware errors (WHEA), sudden power-offs - the System log, no admin.
        // review: a count of -1 = that log couldn't be read - never "none"
        // 21 Dec (duplicate reads): the one hardware-error reader (HwErrors) - the same four counts everywhere; power = a 41 without
        // a bug-check code (one with a code is the blue screen seen again after the restart)
        internal const string OutWhy = "A USB stick or card pulled out while in use writes these. Copy what matters off it.", GoneWhy = "A USB disk pulled out while in use writes these. If a disk inside this PC has gone missing, that is why: check its cable and back it up.";
        // the two kinds that say nothing sure about this PC's own disks: a row of their own, never counted with the faults
        internal static List<string[]> LooseRows(List<Tuple<string, string, int>> errs)
        {
            var r = new List<string[]>(); foreach (var e in errs.Where(z => Loose(z.Item1) && z.Item3 > 0)) r.Add(R(e.Item1 == "diskgone" ? 1 : 3, "Disk errors elsewhere", e.Item3 + " " + (e.Item3 == 1 ? "error" + e.Item2.Substring(6) : e.Item2), e.Item1 == "diskgone" ? GoneWhy : OutWhy, "w")); return r;
        }
        // one level for every place that shows them: errors from the disk itself are a problem, controller resets alone are worth a look
        internal static int DiskErrLv(List<Tuple<string, string, int>> errs) { return errs.Any(e => e.Item1 == "disk" && e.Item3 > 0) ? 2 : errs.Any(e => e.Item1 == "reset" && e.Item3 > 0) ? 1 : 0; }
        internal static string DiskErrSay(List<Tuple<string, string, int>> errs) { int lv = DiskErrLv(errs); return lv == 2 ? "Disk errors mean a failing disk or cable - back up now." : lv == 1 ? "A controller reset can come from a cable, a driver, power saving or the disk. Keep a backup and see if it comes back." : ""; }
        internal static bool Loose(string key) { return key == "diskout" || key == "diskgone"; }
        internal static List<Tuple<string, string, int>> Errors(int days)
        {
            var e = HwErrors.Get(); bool ok = e != null && e.Read;
            var l = new List<Tuple<string, string, int>> {
                Tuple.Create("disk", "disk errors", ok ? e.DiskErrors : -1), Tuple.Create("reset", "disk controller resets", ok ? e.DiskResets : -1),
                Tuple.Create("whea", "hardware errors (WHEA)", ok ? e.Whea : -1), Tuple.Create("power", "sudden power-offs", ok ? e.PowerOffs : -1), Tuple.Create("bsod", "blue screens", ok ? e.BlueScreens : -1) };
            if (ok && e.DiskOther > 0) l.Add(Tuple.Create("diskout", "errors from a removable disk", e.DiskOther)); if (ok && e.DiskGone > 0) l.Add(Tuple.Create("diskgone", "errors from a disk that isn't connected now", e.DiskGone)); return l;
        }

        // ---------- the whole PC on one page: every part, its ceiling, and the narrowest pipe
        internal static List<string[]> Map(Monitor m)
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get(); var sd = HwSpecs.SystemDisk(s);
            string dw; double dc = sd == null ? double.NaN : HwSpecs.DiskCeiling(sd, out dw);
            double dr = HwTests.LastNum("disk", 2), dwr = HwTests.LastNum("disk", 1), ram = HwTests.LastNum("ram", 1), rc = HwSpecs.RamCeilingGBs(s), perf = HwTests.LastNum("cpu", 3);
            var pv = PcHealth.Sample(); double busy, bytes; pv.TryGetValue("idle", out busy); busy = double.IsNaN(busy) ? double.NaN : 100 - busy; pv.TryGetValue("dbytes", out bytes);
            rows.Add(R(3, "Processor", (s.Cpu == "" ? "?" : s.Cpu) + " · " + s.Cores + "C/" + s.Threads + "T · " + F(m.Cpu.Last) + "% busy now" + (double.IsNaN(perf) ? "" : " · " + F(perf) + "% speed under load (last test)"), "", "w"));
            rows.Add(R(HwSpecs.OneChannelLv(s) == 1 ? 1 : 3, "Memory", Gb(s.RamGb) + " " + HwSpecs.RamTypeOf(s) + " · " + HwSpecs.ChText(s) + " · ceiling " + F(rc) + " GB/s" + (double.IsNaN(ram) ? "" : " · measured " + F(ram)) + " · " + F(m.Mem.Last) + "% in use", "", "w"));
            foreach (var d in s.Disks.Take(3)) { string w; double c = HwSpecs.DiskCeiling(d, out w); rows.Add(R(d.Media == "HDD" && d.System ? 1 : 3, "Disk" + (d.Letters != "" ? " " + d.Letters : ""), d.Name + " · " + (d.Media == "" ? d.Bus : d.Media + " " + d.Bus) + (d.MaxWidth > 0 ? " · PCIe " + d.LinkGen + ".0 x" + d.LinkWidth : "") + " · ceiling " + F(c) + " MB/s" + (d.System && !double.IsNaN(dr) ? " · measured " + F(dr) + " read / " + F(dwr) + " write" : ""), "", "w")); }
            if (!double.IsNaN(busy)) rows.Add(R(busy > 90 ? 1 : 0, "Disk now", F(Math.Max(0, Math.Min(100, busy))) + "% busy · " + F(bytes / 1048576) + " MB/s moving", "", "m"));
            foreach (var g in s.Gpus.Where(g => !g.Software)) rows.Add(R(3, g.Integrated ? "Built-in graphics" : "Graphics card", g.Name + " · " + (g.Integrated ? "borrows up to " + Gb(g.SharedMb / 1024) : Gb(g.DedicatedMb / 1024) + " own memory") + (g.MaxWidth > 0 ? " · PCIe " + g.LinkGen + ".0 x" + g.LinkWidth + " (max x" + g.MaxWidth + ")" : ""), "", "w"));
            rows.Add(R(3, "Network", (s.NicKind == "" ? "?" : s.NicKind) + " · " + F(s.NicMbps) + " Mbps link · " + F(m.Down.Last) + " Mb/s down now", "", "w"));
            // every part explained in its own numbers (the advice line under each row)
            foreach (var x in rows) if (x[3] == "") x[3] = x[1] == "Processor" ? Explain("cores", s) + " " + Explain("clock", s) : x[1] == "Memory" ? Explain("ram", s) : x[1].StartsWith("Disk ", StringComparison.Ordinal) || x[1] == "Disk" ? Explain("disk", s) : x[1].Contains("raphics") ? Explain("gpu", s) : x[1] == "Network" ? Explain("net", s) : "";
            // the narrowest pipe, from what's measured or specified
            string neck = sd != null && sd.Media == "HDD" && sd.System ? "the spinning hard disk Windows runs from" : HwSpecs.OneChannelLv(s) == 1 && s.Gpus.Any(g => g.Integrated) && !s.Gpus.Any(g => !g.Integrated && !g.Software) ? "single-channel memory shared with the built-in graphics"
                : !double.IsNaN(dwr) && !double.IsNaN(dc) && dwr < dc * 0.3 && HwSpecs.DiskLv(sd, dwr, dc, true, false) > 0 ? "the disk's write speed (" + F(dwr) + " MB/s; " + (HwSpecs.LinkCeil(sd, dc) ? "its link could carry " : "its kind can do ") + F(dc) + ")" : s.RamGb < 8 ? "the amount of memory (" + Gb(s.RamGb) + ")" : !double.IsNaN(perf) && perf < 70 ? "the processor held back to " + F(perf) + "%" : "";
            // bug-hunt ML-152: the network is a pipe too - a slow link to the router, or a slow internet in the last speed test
            var st0 = SpeedTest.Last;
            if (neck == "" && HwSpecs.OneChannelLv(s) == 1) neck = "single-channel memory (half its speed" + (HwSpecs.StickFits(s) ? " - a second stick fixes it)" : ")");   /* 19 Dec (T25-8): the Memory row's own amber reaches the headline */
            if (neck == "" && s.NicMbps > 0 && s.NicMbps < 100) neck = "the network link (" + F(s.NicMbps) + " Mbps to your router)";
            else if (neck == "" && st0 != null && !double.IsNaN(st0.Down) && st0.Down < 25) neck = "your internet connection (" + F(st0.Down) + " Mb/s in the last speed test)";
            // 17 Dec (T25-8): "balanced" only from measured numbers - with no disk, memory or processor test kept, nothing is judged
            bool measured = !double.IsNaN(dr) || !double.IsNaN(dwr) || !double.IsNaN(ram) || !double.IsNaN(perf);
            rows.Insert(0, R(neck != "" ? 1 : measured ? 0 : Levels.Unknown, "Narrowest pipe", neck != "" ? neck : measured ? "nothing stands out - the parts are balanced" + (double.IsNaN(dr) ? " (run Disk speed for its measured numbers)" : "") : "not judged yet - nothing has been measured: run Disk speed, Memory and CPU held back? first", "", "i"));
            return rows;
        }

        // ---------- buying a used laptop: everything above, the battery, the seller's words, and hands-on tests
        internal static List<string[]> Laptop(Monitor m, string seller, Toolkit.Run run)
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get(); var bad = new List<string>();
            // deep test (23 Nov): it ignored Stop for over a minute - each step now checks it, and a stopped check says so
            Func<bool> stopped = () => run != null && run.Expired;   /* hunt 19 H3-7: the soft deadline stops it too */
            Func<List<string[]>> halt = () => { rows.Insert(0, R(3, "Stopped", "the check was stopped before it finished - the rows below are what it had", "", "i")); return rows; };
            Action<string> sec = t => rows.Add(R(-1, t, "", "", ""));
            Action<List<string[]>, string> take = (src, title) => { var v = src.FirstOrDefault(x => x[1] == "Verdict"); if (v != null) { rows.Add(R(int.Parse(v[0], CultureInfo.InvariantCulture), title, v[2], v[3], v[4])); if (v[0] == "2" || v[0] == "1") bad.Add(title.ToLowerInvariant() + ": " + Cutl(v[2], 90)); } foreach (var x in src.Where(x => x[1] != "Verdict" && x[0] != "3" && x[0] != "-1").Take(4)) rows.Add(x); };
            sec("WHAT'S INSIDE");
            rows.Add(R(3, "Model", (s.Maker + " " + s.Model).Trim() + (s.Bios != "" ? " · BIOS from " + s.Bios : ""), "", "w"));
            rows.Add(R(3, "Processor", s.Cpu + " · " + s.Cores + " cores", "", "w"));
            rows.Add(R(3, "Memory", Gb(s.RamGb) + " " + HwSpecs.RamTypeOf(s) + " · " + HwSpecs.ChText(s) + (s.Soldered ? " · soldered" : ""), "", "w"));
            foreach (var d in s.Disks.Where(d => d.Bus != "USB" && d.Bus != "Virtual").Take(2)) rows.Add(R(d.Health == 0 ? 3 : d.Health == 1 ? 1 : d.Health == 2 ? 2 : 3, "Disk", d.Name + " · " + F(d.Gb) + " GB " + d.Media + " " + d.Bus + (d.Health == 1 ? " · Windows: WARNING" : d.Health == 2 ? " · Windows: UNHEALTHY" : ""), "", "w"));
            foreach (var g in s.Gpus.Where(g => !g.Software)) rows.Add(R(3, g.Integrated ? "Built-in graphics" : "Graphics card", g.Name + (g.Integrated ? "" : " · " + Gb(g.DedicatedMb / 1024)), "", "w"));
            if (!string.IsNullOrWhiteSpace(seller)) foreach (var x in Seller(seller, s)) { rows.Add(x); if (x[0] == "2") bad.Add(x[1] + ": " + x[2]); }
            if (stopped()) return halt();
            sec("BATTERY");
            double de, fu; int cy; HwSpecs.Battery(out de, out fu, out cy);
            if (double.IsNaN(de) || double.IsNaN(fu) || de <= 0) rows.Add(R(3, "Battery health", System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus == System.Windows.Forms.BatteryChargeStatus.NoSystemBattery ? "no battery" : "Windows didn't report it - run 'powercfg /batteryreport' in a terminal", "", "u"));
            else
            {
                double h = 100 * fu / de; rows.Add(R(h < 60 ? 2 : h < 80 ? 1 : 0, "Battery health", F(h) + "% of new (" + F(fu / 1000) + " of " + F(de / 1000) + " Wh)" + (cy > 0 ? " · " + cy + " charge cycles" : ""), h < 80 ? "Below 80% the battery runs noticeably shorter; a replacement costs real money - count it in the price." : "", "w"));
                if (h < 80) bad.Add("battery at " + F(h) + "% of new");
            }
            if (stopped()) return halt();
            sec("DISK"); take(DiskSpeed("", true, run), "Disk speed");
            if (stopped()) return halt();
            var wsd = HwSpecs.SystemDisk(HwSpecs.Get()); var wear = HwSpecs.Wear(wsd != null && wsd.DeviceId != "" ? wsd.DeviceId : null);
            if (wear != null && wear[4] == 0) rows.Add(R(3, "Disk wear", "this disk doesn't report its wear" + (wear[1] > 0 ? " · " + F(wear[1]) + " hours used" : ""), "", "u"));   /* 20 Dec: no reading isn't "0% worn" */
            else if (wear != null) rows.Add(R(wear[3] > 0 ? 2 : Limits.Wear(wear[0]), "Disk wear" + (wsd != null && wsd.DeviceId != "" ? " (" + wsd.Name + ", Windows' disk)" : ""), F(wear[0]) + "% worn · " + F(wear[1]) + " hours used" + (wear[2] > 0 ? " · " + F(wear[2]) + " °C" : "") + (wear[3] > 0 ? " · " + F(wear[3]) + " read errors" : "") + (wear[0] >= 100 ? " · past its rated writes - back it up" : wear[0] > 0 && wear[1] > 0 ? " · at this pace ≈ " + F((100 - wear[0]) / wear[0] * wear[1] / 2000) + " more years (2,000 h a year)" : ""), "", "w"));
            else rows.Add(R(3, "Disk wear", "needs admin - right-click AdeeboMeter > Run as administrator to see wear %, hours used and temperature", "", "u"));
            if (stopped()) return halt();
            sec("MEMORY, GRAPHICS, PROCESSOR"); take(Ram(run), "Memory"); if (stopped()) return halt(); take(Gpu(), "Graphics"); if (stopped()) return halt(); take(Cpu(run), "Processor");
            if (stopped()) return halt();
            sec("HIDDEN TROUBLE");
            var errs = Errors(30); var loose = LooseRows(errs); errs = errs.Where(e => !Loose(e.Item1)).ToList(); int nbad = errs.Sum(e => Math.Max(0, e.Item3));
            if (nbad == 0 && errs.Any(e => e.Item3 < 0)) { rows.Add(R(3, "Errors in 30 days", "couldn't be read - Windows' System log didn't answer", "", "u")); bad.Add("the error log couldn't be read"); }   /* review: never "none" */
            else rows.Add(R(Math.Max(DiskErrLv(errs), nbad > 0 ? 1 : 0), "Errors in 30 days", nbad == 0 ? "none - no disk, hardware or power-off errors" : string.Join(" · ", errs.Where(e => e.Item3 > 0).Select(e => e.Item3 + " " + (e.Item3 == 1 ? Singular(e.Item2) : e.Item2)).ToArray()) + (errs.Any(e => e.Item3 < 0) ? " · a log couldn't be read" : ""), nbad > 0 ? "Ask the seller about these. " + (DiskErrLv(errs) > 0 ? DiskErrSay(errs) + " " : "") + (errs.Any(e => e.Item1 == "power" && e.Item3 > 0) ? "Sudden power-offs = crashes, heat or the battery." : "") : "", "w"));
            if (nbad > 0) bad.Add("errors in the event log"); rows.AddRange(loose);
            rows.Add(R(3, "Hands-on", "test the screen, every key, the speakers and the mic with the buttons under this result - a camera test opens Windows' Camera app", "", "i"));
            int worst = rows.Where(x => x[0] != "3" && x[0] != "-1").Select(x => int.Parse(x[0], CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Max();
            /* 19 Dec (T25-1): every amber or red row is in the text too - the colour and the words never disagree */
            foreach (var x in rows.Where(z => z[0] == "1" || z[0] == "2").ToList()) if (!bad.Any(b => b.StartsWith(x[1], StringComparison.Ordinal))) bad.Add(x[1] + ": " + x[2]);
            /* 19 Dec (T22-1): the parts that couldn't be read are named - "the battery holds" is never said about a battery nobody read */
            var unread = rows.Where(x => x[0] == "3" && x.Length > 4 && x[4] == "u").Select(x => x[1]).Concat(rows.Where(x => x[0] == "3" && (x[1] == "Disk" || x[1] == "Battery health")).Select(x => x[1])).Distinct().ToList();
            if (bad.Count == 0 && unread.Count > 0 && worst == 0) worst = 3;
            rows.Insert(0, R(worst, "Verdict", bad.Count == 0 && unread.Count > 0 ? "Nothing found against it in what could be read - not read here: " + string.Join(", ", unread.Take(4).ToArray()).ToLowerInvariant() + ". Do the hands-on tests, then decide." : bad.Count == 0 ? "Nothing found against it: the parts do what their specs say, the battery holds, and there are no hidden errors. Do the hands-on tests, then decide." : "Things to weigh (or haggle with): " + string.Join("; ", bad.Take(4).ToArray()) + ".", "", "m"));
            return rows;
        }
        // "Intel(R) Core(TM) Ultra 7 155H" and "core ultra 7" -> "intelultra7155h", "ultra7": marks, "Core" and "AI" left out
        internal static string CpuKey(string name) { return Regex.Replace(Regex.Replace(name ?? "", @"\((?:R|TM)\)|[®™]|\bCore\b|\bAI\b", " ", RegexOptions.IgnoreCase), @"\s+", "").ToLowerInvariant(); }
        // "i7, 16GB, 512 SSD, RTX 3050": each number the seller wrote, against what's inside
        internal static List<string[]> Seller(string said, HwSpecs.Specs s)
        {
            var r = new List<string[]>(); said = said ?? "";
            // 1 Jan 2027: a graphics card's own memory isn't the PC's ("RTX 3050 4GB, 16GB"), and M2 beside an SSD is its slot, not Apple's processor
            said = Regex.Replace(said, @"\b\d{1,2}\s*GB?\s*(?:VRAM|GDDR\d?X?)\b", " ", RegexOptions.IgnoreCase);
            string both = said; said = Regex.Replace(said, @"(\b(?:rtx|gtx|rx)\s*\d{3,4}\w*(?:\s*(?:ti|super|xtx?|laptop|mobile|max-?q|gpu))*[\s(]*)\d{1,2}\s*GB?\b(?!\s*(?:RAM|DDR|LPDDR|memory))", "$1", RegexOptions.IgnoreCase); bool cardSize = said != both;
            said = Regex.Replace(said, @"(SSD|NVMe)\s*M\.?2\b|\bM\.?2\s*(SSD|NVMe)", "$1$2", RegexOptions.IgnoreCase);
            // bug-hunt ML-157: memory needs its word (16GB RAM, 16 GB DDR4) - or a bare size small enough to only be memory (8GB, 16GB, up to 64)
            var ram = Regex.Match(said, @"(\d{1,3})\s*GB?\s*(?:RAM|DDR\d?|LPDDR\d?x?|memory)\b", RegexOptions.IgnoreCase);
            if (!ram.Success) { var bare = Regex.Match(said, @"\b(\d{1,2})\s*GB\b(?!\s*(?:SSD|HDD|NVMe|M\.2|storage|disk|drive|hard|flash|eMMC))", RegexOptions.IgnoreCase); if (bare.Success && int.Parse(bare.Groups[1].Value, CultureInfo.InvariantCulture) <= 64) ram = bare; }
            var disk = Regex.Match(said, @"(?<![0-9.,])([0-9](?:[.,][0-9])?\s*T[BO]|[0-9]{3,4}\s*G[BO]?|(?:120|128|240|250|256|480|500|512|1000|1024|2000|2048)(?=\s*(?:SSD|HDD|NVMe)))\s*(?:SSD|HDD|NVMe|storage|disk|disque|disco)", RegexOptions.IgnoreCase);
            var cpu = Regex.Match(said, @"\b(i[3579]|ryzen\s*(?:ai\s*)?[3579]|core\s*ultra\s*[3579]|celeron|pentium|m[1-4])\b", RegexOptions.IgnoreCase);
            var gpu = Regex.Match(said, @"\b(rtx|gtx|rx)\s*\d{3,4}\w*", RegexOptions.IgnoreCase);
            if (!ram.Success && cardSize) r.Add(R(3, "Seller said: memory", "only one size was written beside the graphics card - ask whether it is the card's or the PC's (this PC has " + Gb(s.RamGb) + ")", "", "u"));
            if (ram.Success) { double want = double.Parse(ram.Groups[1].Value, CultureInfo.InvariantCulture); bool ok = Math.Abs(s.RamGb - want) <= Math.Max(1, want * 0.1); r.Add(R(ok ? 0 : 2, "Seller said: " + want + " GB memory", ok ? "matches (" + Gb(s.RamGb) + ")" : "this PC has " + Gb(s.RamGb), "", "w")); }
            if (disk.Success)
            {
                string t = disk.Groups[1].Value.ToUpperInvariant().Replace(" ", ""); t = t.Replace(',', '.').Replace("TO", "TB").Replace("GO", "GB");   /* review 1.1.6 P4 #9: "1,5 TB" / "1,5 To" */
                double want = t.EndsWith("TB", StringComparison.Ordinal) ? double.Parse(t.Replace("TB", ""), CultureInfo.InvariantCulture) * 1000 : double.Parse(Regex.Replace(t, "[^0-9]", ""), CultureInfo.InvariantCulture);
                // bug-hunt ML-158: the disk that matches the size is the one checked for SSD too (a big data HDD beside a 512 GB system SSD is fine)
                var cands = s.Disks.Where(d => d.Bus != "USB").ToList(); var md = cands.Where(d => d.Gb >= want * 0.9 && d.Gb <= want * 1.15).OrderBy(d => Math.Abs(d.Gb - want)).FirstOrDefault();
                double have = md != null ? md.Gb : cands.Select(d => d.Gb).DefaultIfEmpty(0).Max(); bool ok = md != null;
                bool ssdSaid = Regex.IsMatch(disk.Value, "SSD|NVMe", RegexOptions.IgnoreCase); var sd = md ?? HwSpecs.SystemDisk(s); bool hdd = sd != null && sd.Media == "HDD";
                bool bigger = !ok && have > want * 1.15; r.Add(R((ok || bigger) && !(ssdSaid && hdd) ? 0 : 2, "Seller said: " + disk.Value.Trim(), (ok ? "size matches (" + F(have) + " GB)" : bigger ? "this PC's disk is bigger: " + F(have) + " GB" : "this PC's disk is " + F(have) + " GB") + (ssdSaid && hdd ? " - but it's a spinning hard disk, not an SSD" : ""), "", "w"));
            }
            if (cpu.Success) { bool ok = CpuKey(s.Cpu).IndexOf(CpuKey(cpu.Groups[1].Value), StringComparison.Ordinal) >= 0; r.Add(R(ok ? 0 : 2, "Seller said: " + cpu.Value, ok ? "matches (" + s.Cpu + ")" : "this PC has " + s.Cpu, "", "w")); }
            if (gpu.Success) { bool ok = s.Gpus.Any(g => g.Name.Replace(" ", "").IndexOf(gpu.Value.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) >= 0); r.Add(R(ok ? 0 : 2, "Seller said: " + gpu.Value, ok ? "matches" : "not found - this PC has " + string.Join(", ", s.Gpus.Where(g => !g.Software).Select(g => g.Name).ToArray()), "", "w")); }
            if (r.Count == 0) r.Add(R(3, "Seller said", "couldn't read numbers from \"" + Cutl(said, 40) + "\" - try e.g. i5, 16GB, 512GB SSD, RTX 3050", "", "u"));
            return r;
        }

        // ---------- for the Full checkup and "my PC is slow": the quick, cheap version (no 8 GB writes)
        internal static bool BusyNow(double cpu, double disk) { return cpu >= 70 || disk >= 40; }
        internal static List<string[]> Quick(Monitor m, Toolkit.Run run)
        {
            var rows = new List<string[]>(); var s = HwSpecs.Get(); var sd = HwSpecs.SystemDisk(s);
            double cpu0 = m.Cpu.Avg(5), disk0 = m.Disk.Avg(5); bool crowded = BusyNow(cpu0, disk0);
            if (sd != null && crowded) rows.Add(R(3, "Disk speed vs its ceiling", "not tested - this PC is busy now (processor " + F(cpu0) + "%, disk " + F(disk0) + "%)", "A speed measured now would show what the running programs leave over, not what the disk can do.", "i"));
            else if (sd != null)
            {
                string why; double c = HwSpecs.DiskCeiling(sd, out why); var r = HwTests.Disk("", false, run);
                if (r.Error == "")
                {
                    double worst = Math.Min(r.ReadMBs, r.WriteMBs); bool busy = r.BusyBefore > 40, slow = Math.Max(HwSpecs.DiskLv(sd, r.ReadMBs, c, false, true), HwSpecs.DiskLv(sd, r.WriteMBs, c, true, true)) == 1;
                    rows.Add(R(busy ? 1 : double.IsNaN(c) || c <= 0 ? (r.LatMs > 2.5 ? 1 : 3) : slow || r.LatMs > 2.5 ? 1 : 0, "Disk speed vs its ceiling", F(r.ReadMBs) + " read / " + F(r.WriteMBs) + " write MB/s · " + Pct(worst, c) + " of " + F(c) + " MB/s" + (r.LatMs > 2.5 ? " · " + F(r.LatMs) + " ms per small read (spinning-disk slow)" : ""),
                        busy ? "The disk was already " + F(r.BusyBefore) + "% busy" + (r.Culprit != "" ? " (" + r.Culprit + ")" : "") + " - that's what slows the PC now." : r.LatMs > 2.5 && sd.Media == "SSD" ? "This is an SSD, but it answers as slowly as a spinning disk now: Hardware nerds > Disk speed runs the full test."   /* 22 Dec: it was told to buy what it has */ : r.LatMs > 2.5 ? "Windows on a slow disk: an SSD is the biggest upgrade." : slow ? "Slower than its kind: Hardware nerds > Disk speed runs the full test." : "", "m"));
                }
            }
            if (HwSpecs.OneChannelLv(s) == 1 && s.RamSticks > 0) rows.Add(R(1, "Memory channels", "single channel (" + Gb(s.RamGb) + ")", s.Soldered ? "Half the memory speed (soldered - can't be changed)." : "Half the memory speed: a second matching stick doubles it.", "w"));
            if (s.RamGb > 0 && s.RamGb < 8) rows.Add(R(1, "Memory size", Gb(s.RamGb), "Tight for Windows and a browser.", "w"));
            var errs = Errors(30); var de = errs.Where(e => (e.Item1 == "disk" || e.Item1 == "reset") && e.Item3 > 0).ToList();
            if (de.Count > 0) rows.Add(R(DiskErrLv(errs), "Disk errors (30 days)", string.Join(" · ", de.Select(e => e.Item3 + " " + (e.Item3 == 1 ? Singular(e.Item2) : e.Item2)).ToArray()), DiskErrSay(errs), "w"));
            var pw = errs.FirstOrDefault(e => e.Item1 == "power"); if (pw != null && pw.Item3 > 0) rows.Add(R(1, "Sudden power-offs (30 days)", pw.Item3.ToString(CultureInfo.CurrentCulture), "Crashes, overheating or a weak battery / charger.", "w"));
            int days = PcMore.DaysAgo(s.Boot, DateTime.Now); if (days > 14) rows.Add(R(1, "Last restart", PcMore.DaysText(s.Boot, DateTime.Now), "A real restart clears weeks of leaks and half-done updates.", "w"));
            if (s.RestartPending) rows.Add(R(1, "Restart waiting", "an update is waiting for a restart", "", "w"));
            var link = NetLinkIssue(m, s); if (link != null) rows.Add(link);
            return rows;
        }
        internal static string[] NetLinkIssue(Monitor m, HwSpecs.Specs s)
        {
            var spd = SpeedTest.Last; double plan = spd != null ? spd.Down : double.NaN;
            if (s.NicKind == "Cable" && s.NicMbps > 0 && s.NicMbps <= 100) return R(1, "Cable link", F(s.NicMbps) + " Mbps", "A 100 Mbps cable link: a damaged or old cable, or a 100 Mbps port - most do 1,000.", "w");
            if (!LinkFull(s, plan) && !double.IsNaN(plan) && !double.IsNaN(s.NicMbps) && s.NicMbps < plan * 1.1) return R(1, "Network link vs last speed test", F(s.NicMbps) + " Mbps link, " + F(plan) + " Mbps measured", "The speed test filled this PC's own link, so the link may be the limit, not your provider.", "w");
            return null;
        }
        // 1 Jan 2027: 940 Mbps over a gigabit cable is that cable used to the full - healthy, and it was red
        internal static bool LinkFull(HwSpecs.Specs s, double test) { return s.NicKind == "Cable" && s.NicMbps >= 1000 && !double.IsNaN(test) && s.NicMbps < test * 1.1; }
    }
}
