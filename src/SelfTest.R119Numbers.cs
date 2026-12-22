// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 21 Dec: the numbers a retired accountant checked against Windows (Ines), one check for each that was wrong
    static partial class SelfTest
    {
        static partial void R119NumbersTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Func<string, double, AppStat> A = (n, c) => new AppStat { Name = n, Cpu = c };
            Action<List<string>> done = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };

            T("r119 numbers: nobody is named before a reading, for a small share, or in front of a bigger one", () =>
            {
                var bad = new List<string>();
                var first = new List<AppStat> { new AppStat { Name = "winlogon", NoCpu = true }, new AppStat { Name = "Edge", NoCpu = true } };
                var w = Culprit.Of(first, 97); if (w.K != Culprit.Kind.Wait || Culprit.Headline(97, w).Contains("winlogon")) bad.Add("named before a reading: " + Culprit.Headline(97, w));
                if (Culprit.Of(new List<AppStat> { A("winlogon", 0), A("Edge", 0) }, 97).K != Culprit.Kind.Wait) bad.Add("a list of zeros named somebody");
                var d = Culprit.Of(new List<AppStat> { A("Edge", 8.4), A("Defender", 45), A("svchost", 15) }, 97);
                if (d.K != Culprit.Kind.Windows || d.App.Name != "Defender" || d.CanClose || !d.Name.Contains("security")) bad.Add("Defender at 45% skipped or closable: " + d.K + " " + d.Name);
                if (Culprit.Of(new List<AppStat> { A("Edge", 8.4), A("Defender", 15.7), A("svchost", 15.3) }, 100).K != Culprit.Kind.None) bad.Add("15.7 of 100 was called the culprit");
                var e = Culprit.Of(new List<AppStat> { A("Edge", 60), A("System", 5) }, 97); if (e.K != Culprit.Kind.App || !e.CanClose || !Culprit.Headline(97, e).Contains("Edge")) bad.Add("a real app wasn't named");
                foreach (var n in new[] { "System", "svchost", "Defender", "winlogon", "dwm", "TiWorker", "WmiPrvSE" }) if (Culprit.CanClose(n) || !Culprit.IsWindows(n)) bad.Add(n + " may be closed");
                done(bad);
            });
            T("r119 numbers: the headline, Ask and a capture agree, and never say to close a part of Windows", () =>
            {
                var bad = new List<string>(); var pick = Culprit.Of(new List<AppStat> { A("Defender", 70) }, 97);
                var s = new Snap { Cpu = 97, Busiest = pick, TopCpu = new List<AppStat> { A("Edge", 9), A("Defender", 70) } };
                if (!ReferenceEquals(Culprit.Of(s), pick)) bad.Add("a second pick was made");
                var at = DateTime.Now; Func<string, double, List<PcRecord.Pt>> pts = (n, c) => Enumerable.Range(0, 30).Select(i => new PcRecord.Pt { T = at.AddSeconds(i - 30), Cpu = 97, TopCpu = n, TopCpuPct = c }).ToList();
                if (PcRecord.CpuWho(pts("Edge", 6)) != "") bad.Add("a capture named 6% of a full processor"); if (PcRecord.CpuWho(pts("Edge", 60)) != "Edge") bad.Add("a capture missed the real one");
                if (PcRecord.CpuWho(pts("chrome", 0)) != "chrome") bad.Add("an old capture without shares lost its name");
                done(bad);
            });
            T("r119 numbers: programs' memory is what only they hold (Task Manager's figure)", () =>
            {
                var bad = new List<string>(); if (new ProcSnap.P { WorkingSet = 1000 }.Mem != 1000 || new ProcSnap.P { WorkingSet = 1000, Own = 300 }.Mem != 300) bad.Add("the figure");
                var l = ProcSnap.Take(); var ms = new Native.MEMORYSTATUSEX();
                if (l != null && Native.GlobalMemoryStatusEx(ms))
                {
                    if (l.Any(p => p.Own > p.WorkingSet && p.WorkingSet > 0 && p.Own - p.WorkingSet > 64L << 20)) bad.Add("own memory above the working set");
                    if (l.Count(p => p.Own > 0) < l.Count / 2) bad.Add("own memory isn't read");
                    if ((ulong)l.Where(p => p.Pid > 4).Sum(p => p.Mem) > ms.ullTotalPhys) bad.Add("the programs add up to more than the PC has");
                }
                done(bad);
            });
            T("r119 numbers: a program without a reading shows a dash, not 0%", () =>
            {
                if (new AppStat { NoCpu = true }.CpuText("0.0") != "-" || A("x", 0).CpuText("0") != "0%") throw new InvalidOperationException("dash");
            });
            T("r119 numbers: a drop-free day says since when it was watched", () =>
            {
                var was = Picks.WatchedFrom;
                try
                {
                    Picks.WatchedFrom = DateTime.Now; string a = Picks.NoDrops(); Picks.WatchedFrom = DateTime.Now.AddDays(-2); string b = Picks.NoDrops();
                    if (a == b || b != L.T("no drops today") || !a.Contains(DateTime.Now.ToString("HH", CultureInfo.InvariantCulture).TrimStart('0')) && !a.Contains(DateTime.Now.ToString("%h", CultureInfo.InvariantCulture))) throw new InvalidOperationException(a + " / " + b);
                }
                finally { Picks.WatchedFrom = was; }
            });
            T("r119 numbers: hardware - virtualization, crashes, driver age, disk size, shown names", () =>
            {
                var bad = new List<string>(); int lv;
                if (HwSpecs.VirtOf(0, true) != 1 || HwSpecs.VirtOf(0, false) != 0 || HwSpecs.VirtOf(-1, false) != -1) bad.Add("virtualization");
                var h = HwLive.Holding(null, new HwLive.Facts { Whea = 0, BlueScreens = 1, GpuResets = 0 }, null, null);
                if (h.Count != 1 || h[0].Text.Contains("hardware error") || HwLive.Headline(h, out lv).Contains("holding")) bad.Add("one blue screen: " + string.Join(" | ", h.Select(z => z.Text)));
                if (LinkInfo.Years(3.73) != (3.7).ToString("0.#", CultureInfo.CurrentCulture) + " years old" || LinkInfo.Years(1.0) != "1 year old") bad.Add("driver age " + LinkInfo.Years(3.73));
                if (new HwSpecs.Disk { Gb = 1024.2 }.WinGb() != "954") bad.Add("disk size " + new HwSpecs.Disk { Gb = 1024.2 }.WinGb());
                if (FullView.StartupShown("MicrosoftEdgeAutoLaunch_5EFC0ECB77A7585FE9DCDD0B2E946A2B") != "MicrosoftEdgeAutoLaunch" || FullView.StartupShown("My_App") != "My_App") bad.Add("start-up name");
                done(bad);
            });
            T("r119 numbers: a Windows file signed in a catalog has a signer", () =>
            {
                string f = Path.Combine(Environment.SystemDirectory, "SecurityHealthSystray.exe"); if (!File.Exists(f)) f = Path.Combine(Environment.SystemDirectory, "notepad.exe");
                if (File.Exists(f) && Signed.Name(f).IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) < 0) throw new InvalidOperationException(Path.GetFileName(f) + ": '" + Signed.Name(f) + "'");
                string own = Path.GetTempFileName(); try { File.WriteAllText(own, "not signed " + Guid.NewGuid()); if (Signed.Name(own) != "") throw new InvalidOperationException("an unsigned file has a signer"); } finally { File.Delete(own); }
            });
            T("r119 numbers: the network chip says checking until cable or Wi-Fi is known", () =>
            {
                using (var m = new Monitor())
                {
                    var s = m.BuildSnap(); if (!s.LinkWait || s.PathLabel[1] == "LAN" || s.Path[1] == 0) throw new InvalidOperationException("before a reading: " + s.PathLabel[1] + " " + s.Path[1] + " " + s.LinkWait);
                }
            });
        }
    }
}
