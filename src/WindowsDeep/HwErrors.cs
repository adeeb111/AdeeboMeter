// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb, the duplicate-reads audit: "hardware errors were counted five ways"): one read of Windows' System log for the
    // hardware's own error records over 30 days, classified once, kept 10 minutes. The Toolbox (hidden, laptop, bsod), My PC ›
    // Hardware, hwinfo, hardware_now, pc_report and the diagnosis read it. One definition: a 41 carrying a bug-check code is the
    // blue screen seen again after the restart (not a power-off); WHEA errors and corrected-error warnings are kept apart; disk
    // errors and disk-controller resets (iaStor too) are kept apart.
    static class HwErrors
    {
        internal sealed class Counts
        {
            public DateTime At; public string Err = ""; public bool Capped;
            public int Whea = -1, WheaWarn = -1, PowerOffs = -1, BlueScreens = -1, GpuResets = -1, DiskErrors = -1, DiskResets = -1, DiskOther = 0, DiskGone = 0;   /* DiskOther: from a USB stick or a card; DiskGone: from a disk that isn't connected now - a stick, or one inside that dropped out */
            public readonly List<Tuple<DateTime, int, string>> Bsod = new List<Tuple<DateTime, int, string>>();   /* for the bsod tool's rows: (when, 1001 or 41, code text) */
            public readonly List<Tuple<DateTime, string>> When = new List<Tuple<DateTime, string>>();   /* every record: (when, kind) - the diagnosis sequences them */
            public bool Read { get { return Err == ""; } }
        }
        // the drivers of a disk controller: Windows' own, Intel's (iaStorVD: laptops from 2021 on) and AMD's
        static readonly string[] Ports = { "stornvme", "storahci", "iaStorAC", "iaStorA", "iaStorVD", "iaStorAVC", "iaStorV", "rcraid", "rcbottom" };
        internal static bool AsksPort(string provider) { return Q.Contains("'" + provider + "'") && Ports.Contains(provider); }
        // the corrected-error warnings are read on their own: thousands of them must not push the blue screens and disk errors out of one cap
        const string QWarn = "Provider[@Name='Microsoft-Windows-WHEA-Logger'] and Level=3";
        static readonly string Q = "(Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (Level=1 or Level=2))"
            + " or (EventID=41 and Provider[@Name='Microsoft-Windows-Kernel-Power'])"
            + " or (EventID=1001 and (Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting'] or Provider[@Name='BugCheck']))"
            + " or (EventID=4101 and Provider[@Name='Display'])"
            + " or ((Provider[@Name='disk'] or Provider[@Name='Ntfs']) and (EventID=7 or EventID=11 or EventID=55 or EventID=153))"
            + " or ((" + string.Join(" or ", Ports.Select(p => "Provider[@Name='" + p + "']")) + ") and (EventID=129 or EventID=11))";
        static volatile Counts last; static readonly object k = new object();
        public static Counts Get(int maxMin = 10)
        {
            var l = last; if (l != null && Clock.Age(l.At).TotalMinutes < maxMin) return l;
            lock (k)
            {
                l = last; if (l != null && Clock.Age(l.At).TotalMinutes < maxMin) return l;
                string err, werr = ""; EvLog.EvList evs, warn;
                try { evs = EvLog.Recent("System", Q, 24 * 30, 999, out err); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; evs = new EvLog.EvList(); err = Draw.Trunc(e.Message, 80); }
                try { warn = err != "" ? new EvLog.EvList() : EvLog.Recent("System", QWarn, 24 * 30, 500, out werr); }
                catch (Exception e) { if (e is OutOfMemoryException) throw; warn = new EvLog.EvList(); werr = e.Message; }
                List<HwSpecs.Disk> here = null; if (evs.Any(e => Prov(e.Xml) == "disk" || Prov(e.Xml) == "Ntfs")) try { here = HwSpecs.Get().Disks; } catch (TimeoutException) { }
                l = Classify(evs.Concat(warn).Select(e => Tuple.Create(e.T, e.Id, e.Level, Prov(e.Xml) + (Elsewhere(e.Xml, here) ? Out : NotHere(e.Xml, here) ? Gone : ""), e.Id == 1001 ? EvLog.Field(e.Xml, "param1") : e.Id == 41 ? EvLog.Field(e.Xml, "BugcheckCode") : "")).ToList(), evs.Capped, err);
                if (werr != "") l.WheaWarn = -1;   /* 21 Dec: the corrected-error warnings weren't read - not known, never none */
                last = l; return l;
            }
        }
        const string Out = " (removable)", Gone = " (not connected)";
        // which disk a "disk" or "Ntfs" record is about. A USB stick pulled out while in use writes the same errors as a dying disk:
        // true only when the record names a disk that is removable. Not named, or not sure: false. One that isn't here now: NotHere
        internal static bool Elsewhere(string xml, List<HwSpecs.Disk> here)
        {
            string p = Prov(xml); if (here == null || here.Count == 0 || p != "disk" && p != "Ntfs") return false; Func<HwSpecs.Disk, bool> loose = d => !d.System && (d.Bus == "USB" || d.Bus == "SD");
            var n = Regex.Match(xml, @"\\Device\\Harddisk(\d+)\\", RegexOptions.IgnoreCase);
            if (n.Success) { var d = here.FirstOrDefault(z => z.DeviceId == n.Groups[1].Value); return d != null && loose(d); }
            var v = Regex.Match(EvLog.Field(xml, "DriveName") ?? "", @"^([A-Za-z]):"); if (!v.Success) return false; var on = here.FirstOrDefault(z => z.Letters.IndexOf(v.Groups[1].Value + ":", StringComparison.OrdinalIgnoreCase) >= 0); return on != null && loose(on);
        }
        // the record names a disk number this PC doesn't have now: a stick taken out, or a disk inside that dropped off its cable. It can't be told which
        internal static bool NotHere(string xml, List<HwSpecs.Disk> here)
        {
            if (here == null || here.Count == 0 || Prov(xml) != "disk") return false; var n = Regex.Match(xml, @"\\Device\\Harddisk(\d+)\\", RegexOptions.IgnoreCase);
            return n.Success && !here.Any(z => z.DeviceId == n.Groups[1].Value || z.Bus == "RAID" || z.Bus == "Spaces" || z.DeviceId == "");   /* behind RAID the numbers don't match */
        }
        static string Prov(string xml) { var m = Regex.Match(xml ?? "", @"<Provider Name=['""]([^'""]+)['""]"); return m.Success ? m.Groups[1].Value : ""; }
        // pure, for the self-test: (when, id, level, provider, code) -> the counts
        internal static Counts Classify(List<Tuple<DateTime, int, int, string, string>> evs, bool capped, string err)
        {
            var c = new Counts { At = DateTime.Now, Capped = capped, Err = err ?? "" };
            if (c.Err != "") return c;
            c.Whea = c.WheaWarn = c.PowerOffs = c.GpuResets = c.DiskErrors = c.DiskResets = 0;
            var ahead = DateTime.Now.AddMinutes(5);
            foreach (var e in evs)
            {
                if (e.Item1 > ahead) continue;   /* 19 Dec (T31-1): a record stamped ahead of now (a clock that was wrong) isn't recent */
                string p = e.Item4;
                if (p == "Microsoft-Windows-WHEA-Logger") { if (e.Item3 == 3) c.WheaWarn++; else { c.Whea++; c.When.Add(Tuple.Create(e.Item1, "whea")); } }
                else if (e.Item2 == 4101) { c.GpuResets++; c.When.Add(Tuple.Create(e.Item1, "gpureset")); }
                else if (Ports.Contains(p) || p.StartsWith("iaStor", StringComparison.Ordinal)) { c.DiskResets++; c.When.Add(Tuple.Create(e.Item1, "diskreset")); }
                else if (p.EndsWith(Out, StringComparison.Ordinal)) c.DiskOther++;
                else if (p.EndsWith(Gone, StringComparison.Ordinal)) c.DiskGone++;
                else if (p == "disk" || p == "Ntfs") { c.DiskErrors++; c.When.Add(Tuple.Create(e.Item1, "disk")); }
                else if (e.Item2 == 1001 || e.Item2 == 41) c.Bsod.Add(Tuple.Create(e.Item1, e.Item2, e.Item5));
            }
            // the bsod tool's own pairing: a 1001, or a 41 with a code and no 1001 within 15 minutes, is a blue screen; a 41 without a code is a power-off
            var blue = c.Bsod.Where(e => e.Item2 == 1001).Select(e => e.Item1).ToList();
            foreach (var e in c.Bsod.Where(e => e.Item2 == 41 && PcMore.Code(e.Item3) != 0)) if (!blue.Any(b => Math.Abs((b - e.Item1).TotalMinutes) <= 15)) blue.Add(e.Item1);
            c.BlueScreens = blue.Count; foreach (var b in blue) c.When.Add(Tuple.Create(b, "bsod"));
            foreach (var e in c.Bsod.Where(e => e.Item2 == 41 && PcMore.Code(e.Item3) == 0)) { c.PowerOffs++; c.When.Add(Tuple.Create(e.Item1, "poweroff")); }
            c.When.Sort((a, b) => b.Item1.CompareTo(a.Item1));
            return c;
        }
        // what happened in a window (the diagnosis: "a graphics driver reset 40 s before the stutter")
        public static List<Tuple<DateTime, string>> Between(DateTime from, DateTime to)
        {
            var c = Get(); if (c == null || !c.Read) return new List<Tuple<DateTime, string>>();
            return c.When.Where(w => w.Item1 >= from && w.Item1 <= to).ToList();
        }
    }
}
