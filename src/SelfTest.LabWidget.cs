using System;
using System.Globalization;
using System.Collections.Generic;
using System.Net;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing;

namespace AdeeboMeter
{
    // QA round (29 Nov), Lab and corner widget: regression checks for the fixes in results-labwidget.md
    static partial class SelfTest
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern bool CreateHardLinkW(string link, string existing, IntPtr sec);
        // a second name for a file (My storage's hard-link check); false where the folder's drive can't hold one (FAT, a network share)
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle h, uint code, IntPtr inBuf, int inLen, IntPtr outBuf, int outLen, out int got, IntPtr ov);
        // a file Windows keeps sparse (as WSL and Docker disks are): its length is large, the disk holds almost nothing of it
        static bool StorageSparse(string path, long length)
        {
            try { using (var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite)) { int got; if (!DeviceIoControl(fs.SafeFileHandle, 0x900C4, IntPtr.Zero, 0, IntPtr.Zero, 0, out got, IntPtr.Zero)) return false; fs.SetLength(length); } return true; }   /* FSCTL_SET_SPARSE */
            catch (EntryPointNotFoundException) { return false; } catch (IOException) { return false; }
        }
        static bool StorageLink(string link, string existing) { try { return CreateHardLinkW(link, existing, IntPtr.Zero); } catch (EntryPointNotFoundException) { return false; } }
        // the corner on a company PC: no ping to the router, the disk unread
        static Snap SampleWork()
        {
            var rnd = new Random(3); var s = new Snap { Level = 0, Waiting = false, Headline = L.T("All quiet."), Chip = "OK", Cpu = 16, CpuSteady = 16, Mem = 67, MemText = "21.4 / 32 GB", Down = 0.0032, Up = 0.0034, Ping = 2, GwMs = double.NaN, DnsMs = 44, LossPct = 0, Jitter = 1, Path = new[] { 0, 0, 0, 0, 0 }, PathLabel = new[] { "PC", "Wi-Fi", "ISP", "DNS", "Internet" } };
            s.DownHist = Enumerable.Range(0, 60).Select(i => 5 + 10 * Math.Abs(Math.Sin(i / 6.0)) + rnd.NextDouble() * 3).ToArray(); s.UpHist = s.DownHist.Select(v => v / 5).ToArray(); s.NetHist = Enumerable.Range(0, 60).Select(i => 2 + rnd.NextDouble() + (i == 41 ? 9 : 0)).ToArray();
            s.TopCpu = new List<AppStat> { new AppStat { Name = "svchost", Cpu = 11, Count = 105 }, new AppStat { Name = "Teams", Cpu = 4 }, new AppStat { Name = "Chrome", Cpu = 1 } }; s.TopMem = new List<AppStat> { new AppStat { Name = "Edge", Mem = 3900000000 }, new AppStat { Name = "Teams", Mem = 1700000000 }, new AppStat { Name = "Outlook", Mem = 640000000 } };
            s.Recent = new List<Timeline.Ev> { new Timeline.Ev { T = new DateTime(2026, 12, 30, 16, 0, 0), Text = "Teams call ended" }, new Timeline.Ev { T = new DateTime(2026, 12, 30, 15, 51, 0), Text = "Back to normal." } };
            var m = new Monitor(); m.PanelPath(s.Path); m.Panels(s, "Wi-Fi", "2.4 Gb/s", "161 GB free of 476 GB", double.NaN, double.NaN, false, "10.0.0.1"); return s;
        }
        static partial void LabWidgetTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            // 1.1.8 My internet (plan L): router names to cities, the speed-of-light check, satellites, the country lists
            T("the PC is only called a problem when it is one: a burst, a fast drive, a game's graphics memory and the battery aren't", () =>
            {
                var bad = new List<string>(); Func<Situation.In, string> say = x => { var r = Situation.Judge(x); var f = r.Worst(Situation.Part.Pc); return f == null ? "fine" : f.K + " " + f.Lv; }; Action<string, string, string> want = (what, got, w) => { if (got != w) bad.Add(what + ": " + got + ", not " + w); }; Func<double, double, double, Situation.In> cpu = (now, hot, busy) => new Situation.In { Cpu = now, Mem = 50, Disk = 5, CpuHot = hot, CpuBusy = busy };
                want("ten seconds flat out", say(cpu(97, 0.09, 0.1)), "fine"); want("half a minute", say(cpu(97, 0.2, 0.27)), "Cpu 1"); want("a minute and more", say(cpu(97, 0.6, 0.65)), "Cpu 2"); want("over now", say(cpu(12, 0.6, 0.65)), "fine"); var held = cpu(75, 0.4, 0.5); held.Before = Situation.Judge(cpu(97, 0.6, 0.65)); want("a dip in the middle", say(held), "Cpu 1"); want("one picture of a moment", say(new Situation.In { Cpu = 95, Mem = 50, Disk = 5 }), "Cpu 2");
                Func<double, double, double, double, List<PcRecord.Pt>> pts = (busy, ms, gpu, spill) => Enumerable.Range(0, 24).Select(i => new PcRecord.Pt { T = DateTime.Now, Cpu = 20, Mem = 50, Busy = busy, DiskMs = ms, GpuMem = gpu, GpuSpill = spill }).ToList(); Func<List<PcRecord.Pt>, string> rec = l => { var x = new Situation.In { Cpu = 20, Mem = 50 }; PcRecord.Into(x, l); return say(x); };
                want("a fast drive copying", rec(pts(97, 0.4, 30, 100)), "fine"); want("a drive that woke up", rec(pts(3, 70, 30, 100)), "fine"); want("a drive that can't keep up", rec(pts(98, 40, 30, 100)), "Disk 2"); want("slow answers, half busy", rec(pts(45, 80, 30, 100)), "Disk 2"); want("busy, its delay unread", rec(pts(97, double.NaN, 30, 100)), "Disk 2");
                want("a game", rec(pts(5, 1, 96, 300)), "fine"); want("more than the card holds", rec(pts(5, 1, 96, 2500)), "Graphics 1"); Func<double, bool, string> slow = (to, bat) => say(new Situation.In { Cpu = 60, Mem = 50, Disk = 5, HeldShare = 1, Held = to, OnBattery = bat }); want("88% of its speed", slow(88, false), "fine"); want("75%", slow(75, false), "Held 1"); want("40%", slow(40, false), "Held 2"); want("75% on the battery", slow(75, true), "fine"); want("40% on the battery", slow(40, true), "Held 1");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("a PC whose disk counters are off: judged all the same, asked another way, and never 'Checking' for good", () =>
            {
                var bad = new List<string>(); var x = new Situation.In { Cpu = 16, Mem = 67 }; var r = Situation.Judge(x); if (r.NoPc || !r.NoDisk) bad.Add("the disk alone unread: NoPc " + r.NoPc + ", NoDisk " + r.NoDisk); r = Situation.Judge(new Situation.In { Cpu = double.NaN, Mem = 67, Disk = 3 }); if (!r.NoPc) bad.Add("no processor reading isn't noticed");
                var a = new byte[DiskIo.Size]; var c = new byte[DiskIo.Size]; Action<int, long> put = (at, v) => BitConverter.GetBytes(v).CopyTo(c, at); put(0, 5 * 1048576L); put(8, 2 * 1048576L); put(16, 600000); put(24, 200000); put(32, 7500000); BitConverter.GetBytes(30u).CopyTo(c, 40); BitConverter.GetBytes(10u).CopyTo(c, 44); put(56, 10000000);
                var d = new DiskIo(); DiskIo.Between(a, c, d); if (Math.Abs(d.Busy - 25) > 0.01 || Math.Abs(d.ReadMBs - 5) > 0.01 || Math.Abs(d.WriteMBs - 2) > 0.01 || Math.Abs(d.Ms - 2) > 0.01) bad.Add("a second of the drive's count read as " + d.Busy + "% " + d.ReadMBs + " " + d.WriteMBs + " " + d.Ms + " ms"); d = new DiskIo(); DiskIo.Between(c, a, d); if (!double.IsNaN(d.Busy)) bad.Add("counted anew: a number all the same");
                if (Environment.OSVersion.Platform == PlatformID.Win32NT && Type.GetType("Mono.Runtime") == null) using (var real = new DiskIo()) { real.Read(); System.Threading.Thread.Sleep(400); real.Read(); if (!(real.Busy >= 0 && real.Busy <= 100) || !(real.ReadMBs >= 0)) bad.Add("this Windows drive gave no answer: " + real.Busy); }
                if (new Snap { Limited = true }.WaitWord == new Snap().WaitWord) bad.Add("something that can't be measured still says it is being checked");
                var s = SampleWork(); foreach (var key in new[] { "cpu", "ram", "disk", "net", "inet", "path", "call" }) { Detail p; if (!s.Details.TryGetValue(key, out p)) { bad.Add("no panel for " + key); continue; } if (p.Lines.Count > 5 || p.Top.Count > 3 || p.Note != "") bad.Add(key + ": too much on it"); using (var bmp = Draw.DetailCard(p)) if (bmp.Height > 260 * Draw.S) bad.Add(key + ": " + bmp.Height + " high"); }
                if (s.Details["cpu"].Top[0][0] != L.T("Windows services")) bad.Add("svchost is called " + s.Details["cpu"].Top[0][0]); if (s.Details["path"].Lines[1][1] != L.T("Doesn't answer pings")) bad.Add("a silent router: " + s.Details["path"].Lines[1][1]); if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("Is this PC secure?: CISA list, Patch Tuesday, app versions, settings verdicts (plan S)", () =>
            {
                var bad = new List<string>();
                string js = "{\"title\":\"x\",\"vulnerabilities\":[{\"cveID\":\"CVE-2026-1\",\"vendorProject\":\"Microsoft\",\"product\":\"Windows\",\"vulnerabilityName\":\"a\",\"dateAdded\":\"2026-11-10\",\"knownRansomwareCampaignUse\":\"Known\"},"
                    + "{\"cveID\":\"CVE-2026-2\",\"vendorProject\":\"RARLAB\",\"product\":\"WinRAR\",\"vulnerabilityName\":\"b\",\"dateAdded\":\"2026-06-03\"},{\"cveID\":\"CVE-2026-3\",\"vendorProject\":\"Google\",\"product\":\"Chromium V8\",\"dateAdded\":\"2026-09-01\"},{\"cveID\":\"bad\",\"dateAdded\":\"junk\"}]}";
                var kev = PcSecure.Parse(js);
                if (kev.Count != 3 || !kev[0].Ransom || kev[1].Product != "WinRAR") bad.Add("parse: " + kev.Count);
                if (PcSecure.Parse("<html>").Count != 0 || PcSecure.Parse(null).Count != 0) bad.Add("parse: junk wasn't an empty list");
                if (PcSecure.PatchTuesday(2026, 12) != new DateTime(2026, 12, 8) || PcSecure.PatchTuesday(2026, 11) != new DateTime(2026, 11, 10) || PcSecure.PatchTuesday(2026, 9) != new DateTime(2026, 9, 8)) bad.Add("patch tuesday");
                if (PcSecure.LatestPatchTuesday(new DateTime(2026, 12, 2)) != new DateTime(2026, 11, 10) || PcSecure.LatestPatchTuesday(new DateTime(2026, 12, 8)) != new DateTime(2026, 12, 8)) bad.Add("latest patch tuesday");
                var now = new DateTime(2026, 12, 2);
                if (PcSecure.PatchRow(now, new DateTime(2026, 11, 12), kev, true)[0] != "0") bad.Add("has November's fixes isn't green");
                if (PcSecure.PatchRow(new DateTime(2026, 11, 14), new DateTime(2026, 10, 20), kev, true)[0] != "3") bad.Add("within a week of Patch Tuesday isn't just a note");
                var miss = PcSecure.PatchRow(now, new DateTime(2026, 10, 20), kev, true); if (miss[0] != "2" || miss[2].IndexOf("being attacked", StringComparison.Ordinal) < 0) bad.Add("missing November with an attacked Windows flaw: " + string.Join("|", miss));
                if (PcSecure.PatchRow(now, new DateTime(2026, 8, 20), new List<PcSecure.Kev>(), false)[2].IndexOf("3 months", StringComparison.Ordinal) < 0) bad.Add("three missing months not counted");
                if (PcSecure.PatchRow(now, DateTime.MinValue, kev, true)[0] != "3") bad.Add("unknown install date isn't 'can't tell'");
                if (PcSecure.VerCmp("6.10", "6.23") >= 0 || PcSecure.VerCmp("7.13", "7.13.0") != 0 || PcSecure.VerCmp("24.09", "24.8") <= 0) bad.Add("version compare");
                var apps = new List<PcSecure.App> { new PcSecure.App { Name = "WinRAR 6.10 (64-bit)", Version = "6.10.0", Installed = new DateTime(2025, 1, 1) }, new PcSecure.App { Name = "Google Chrome", Version = "131.0", Installed = new DateTime(2026, 9, 20) }, new PcSecure.App { Name = "Notepad", Version = "1.0" } };
                var ar = PcSecure.AppRows(apps, kev, now, true);
                if (!ar.Any(r => r[0] == "2" && r[1].StartsWith("WinRAR", StringComparison.Ordinal))) bad.Add("old WinRAR not red");
                if (!ar.Any(r => r[0] == "3" && r[1] == "Google Chrome")) bad.Add("Chrome installed after the newest Chromium flaw is information (an install date doesn't prove the fix), not a problem or green");   /* final check M-4 */
                if (ar.Any(r => r[1] == "Notepad")) bad.Add("an app on no list was flagged");
                if (!PcSecure.AppRows(apps, kev, now, false).Any(r => r[1] == "Apps with attacked flaws" && r[0] == "3")) bad.Add("no list: doesn't say so");
                if (Security.DefVerdict(DateTime.Now.AddDays(-10), DateTime.Now)[0][0] != "2" || Security.DefVerdict(DateTime.Now.AddHours(-3), DateTime.Now)[0][0] != "0" || Security.DefVerdict(DateTime.MinValue, DateTime.Now)[0][0] != "3") bad.Add("defender age");
                if (Security.DefTime("20261130081500.000000-300") != new DateTime(2026, 11, 30, 8, 15, 0)) bad.Add("WMI time");
                if (Security.PauseVerdict("2026-12-15T00:00:00Z", false, new DateTime(2026, 12, 2))[0][0] != "1" || Security.PauseVerdict("2026-11-01T00:00:00Z", false, new DateTime(2026, 12, 2))[0][0] != "0" || Security.PauseVerdict("", true, new DateTime(2026, 12, 2))[0][0] != "1") bad.Add("update pause");
                foreach (var id in new[] { "defsig", "updpause", "tlsold", "guest", "ps2" }) if (!Security.All.Any(c => c.Id == id)) bad.Add("missing check " + id);
                if (!Cfg.Known.Contains("seclists")) bad.Add("seclists not in Cfg.Known");
                var v = PcSecure.Verdict(new List<string[]> { new[] { "0", "A", "fine", "", "i", "" }, new[] { "1", "B", "look", "", "i", "fix:ms-settings:windowsupdate" } }, false);
                if (v[0][1] != "Verdict" || v[0][0] != "1" || v[0][5] != "fix:ms-settings:windowsupdate") bad.Add("verdict row");
                var v2 = PcSecure.Verdict(new List<string[]> { new[] { "0", "A", "fine", "", "i", "" }, new[] { "3", "Apps with attacked flaws", "no list yet", "", "i", "settings" } }, false);
                if (v2[0][0] != "3" || v2[0][2].IndexOf("couldn't be checked", StringComparison.Ordinal) < 0 || v2[0][2].IndexOf("secure", StringComparison.OrdinalIgnoreCase) >= 0) bad.Add("a part not checked must say so: " + v2[0][2]);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("new version: numbers compare as versions", () =>
            {
                if (!NewVersion.Newer("v1.1.10", "1.1.9") || NewVersion.Newer("v1.1.7", "1.1.7") || NewVersion.Newer("1.1.6", "1.1.7") || !NewVersion.Newer("v1.2", "1.1.9") || NewVersion.Newer("junk", "1.1.7")) throw new InvalidOperationException("compare");
                if (!Cfg.Known.Contains("newver") || !Cfg.Known.Contains("worldcc")) throw new InvalidOperationException("settings missing from Cfg.Known");
            });
            T("world: city codes in router names", () =>
            {
                Func<string, string> c = h => { var x = WorldPath.FromHostName(h); return x == null ? "" : x.Name; };
                var want = new[] { new[] { "be12.tor2.example.net", "Toronto" }, new[] { "ae-1.r20.nycmny01.example.net", "New York" }, new[] { "xe-0-0-1.lhr01.example.com", "London" }, new[] { "customer.sea.example.net", "Seattle" },
                                   new[] { "core1.fra.example.de", "Frankfurt" }, new[] { "100ge1-2.core2.ash1.example.net", "Ashburn / Washington DC" }, new[] { "router.example.net", "" }, new[] { "tor.net", "" }, new[] { "sw1.tor.example.net", "Toronto" }, new[] { "ae1.edge.example.net", "" }, new[] { "", "" } };
                foreach (var w in want) if (c(w[0]) != w[1]) throw new InvalidOperationException(w[0] + " -> \"" + c(w[0]) + "\", want \"" + w[1] + "\"");
                if (WorldPath.ByName("Singapore") == null || WorldPath.ByName("Dhaka") == null) throw new InvalidOperationException("city names missing");
            });
            T("world: the speed of light rules out impossible places", () =>
            {
                double km = WorldPath.Km(45.42, -75.70, 51.51, -0.13);   /* Ottawa - London, ~5,350 km */
                if (km < 5200 || km > 5500) throw new InvalidOperationException("Ottawa-London " + km + " km");
                if (WorldPath.Possible(km, 8)) throw new InvalidOperationException("8 ms can't reach London from Ottawa");
                if (!WorldPath.Possible(km, 80)) throw new InvalidOperationException("80 ms can reach London");
                if (!WorldPath.Possible(km, double.NaN)) throw new InvalidOperationException("no number means no verdict");
            });
            T("world: satellite internet is recognised", () =>
            {
                string n; if (WorldPath.SatOrbit("AS14593", out n) != "leo" || !n.Contains("Starlink")) throw new InvalidOperationException("Starlink: " + n);
                if (WorldPath.SatOrbit("801", out n) != "leo" || !n.Contains("Amazon")) throw new InvalidOperationException("Amazon Leo: " + n);
                if (WorldPath.SatOrbit("15169", out n) != "") throw new InvalidOperationException("a normal network counted as satellite");
                if (!WorldPath.LooksGeo(620) || WorldPath.LooksGeo(40) || WorldPath.LooksGeo(double.NaN)) throw new InvalidOperationException("the geostationary round trip");
            });
            T("world: delay per hop, and the biggest jump named", () =>
            {
                Func<int, string, long, PathTools.Hop> h = (n, ip, ms) => { var x = new PathTools.Hop { N = n, Ip = ip, Rtt = ms }; return x; };
                var hops = new List<PathTools.Hop> { h(1, "192.168.1.1", 1), h(2, "", -1), h(3, "203.0.113.5", 12), h(4, "203.0.113.9", 95), h(5, "203.0.113.20", 96) };
                var hs = WorldPath.Place(hops, null, false, ip => ip == "203.0.113.9" ? "xe-1.lhr01.example.net" : "");
                if (hs[0].Conf != "near" || hs[3].City != "London" || Math.Abs(hs[3].Add - 83) > 0.1) throw new InvalidOperationException(hs[0].Conf + " " + hs[3].City + " " + hs[3].Add);
                if (!WorldPath.WorstSegment(hs, "").Contains("London") || hs[3].St != "warn") throw new InvalidOperationException(WorldPath.WorstSegment(hs, "") + " / " + hs[3].St);
                var j = WorldPath.HopJson(hs[3]); if (!j.Contains("\"city\":\"London\"") || j.Contains("NaN")) throw new InvalidOperationException(j);
            });
            T("world: a slow-to-answer router isn't the worst part, loss shows where it starts, satellite needs proof (AM-001/002/005)", () =>
            {
                Func<int, string, long, int, PathTools.Hop> h = (n, ip, ms, lost) => new PathTools.Hop { N = n, Ip = ip, Rtt = ms, Sent = 10, Lost = lost, Sum = ms * (10 - lost), Best = ms };
                /* hop 4 answers pings slowly (150 ms) but hop 5 is back at 14: no carried delay, no "worst" at hop 4 */
                var hs = WorldPath.Place(new List<PathTools.Hop> { h(1, "192.168.1.1", 1, 0), h(3, "203.0.113.5", 12, 0), h(4, "203.0.113.9", 150, 5), h(5, "203.0.113.20", 14, 0), h(6, "203.0.113.30", 15, 0) }, null, false, ip => "");
                if (WorldPath.WorstSegment(hs, "") != "" || hs[2].St != "") throw new InvalidOperationException("a ping-slow router: " + WorldPath.WorstSegment(hs, "") + " / " + hs[2].St);
                if (hs[2].Loss != 0) throw new InvalidOperationException("50% at a router that later hops don't lose: " + hs[2].Loss);
                /* hop 3 drops 60% but every later hop only 30%: 30% from hop 3 on, none before it */
                hs = WorldPath.Place(new List<PathTools.Hop> { h(1, "192.168.1.1", 1, 0), h(3, "203.0.113.5", 12, 6), h(5, "203.0.113.20", 14, 3), h(6, "203.0.113.30", 15, 3) }, null, false, ip => "");
                if (hs[1].Loss != 30 || hs[2].Loss != 30 || hs[0].Loss != 0) throw new InvalidOperationException("carried loss: " + hs[0].Loss + " " + hs[1].Loss + " " + hs[2].Loss);
                if (!WorldPath.LooksGeo(620, 640) || WorldPath.LooksGeo(620, 40)) throw new InvalidOperationException("one slow router counted as a satellite");
            });
            T("decide: every rule in knowledge/decide.txt reads and names known facts; a provider outage leads the finding", () =>
            {
                var known = new HashSet<string> { "uploading_now", "out_now", "out_today", "out_week_many", "world_stale", "provider_reported", "country_reported", "service_reported", "service_at", "route_changed", "vpn_on", "on_wifi", "wifi_weak", "dns_failing", "gw_moved", "roams_many", "history_off", "evening_worse", "bufferbloat", "fixes_missing", "pc_risky", "link_dead", "gpu_mem_full", "gpu_holder", "gpu_hot", "gpu_maxed", "gpu_reset_recent", "driver_time", "fw_limit", "ram_slow", "mem_grower", "hw_errors", "uploader", "ai_on_cpu", "ai_slower", "single_channel", "screen_slow", "wifi_after_driver", "vpn_after_wifi", "net_fault" };
                var raw = Knowledge.RawText("decide").Split('\n').Where(l => l.Trim() != "" && !l.StartsWith("#", StringComparison.Ordinal)).ToList();
                if (raw.Count < 15 || Decide.Rules().Count != raw.Count) throw new InvalidOperationException("rules read: " + Decide.Rules().Count + " of " + raw.Count);
                var toolIds = Checkups.All().SelectMany(d => d.Steps).Select(s => s.Id).Concat(ToolMemory.Sections).Distinct().ToList();   /* 2 Dec: a kept answer is a fact too */ var areas = Checkups.All().SelectMany(d => d.Steps).Select(s => "area." + s.Area.ToLowerInvariant().Replace(' ', '_')).Distinct().ToList();
                foreach (var r in Decide.Rules()) foreach (var w in r.When) { string n = System.Text.RegularExpressions.Regex.Replace(w.TrimStart('!'), @"\[[^\]]+\]", ""); int c = n.LastIndexOf(':'); bool tf = c > 0 && (n.Substring(c) == ":1" || n.Substring(c) == ":2") && (toolIds.Contains(n.Substring(0, c)) || areas.Contains(n.Substring(0, c))); if (!known.Contains(n) && !tf) throw new InvalidOperationException(r.Id + ": unknown fact " + w); }
                foreach (var r in Decide.Rules()) foreach (var fl in r.Flows) if (fl != "*" && !new[] { "whats", "slow", "site", "calls", "drops", "vpn", "pc", "full" }.Contains(fl) && Checkups.Find(fl) == null) throw new InvalidOperationException(r.Id + ": unknown checkup " + fl);
                foreach (var r in Decide.Rules()) foreach (System.Text.RegularExpressions.Match mm in System.Text.RegularExpressions.Regex.Matches(r.Finding + r.Next, @"\{([^{}\s]+)\}")) if (!r.When.Contains(mm.Groups[1].Value)) throw new InvalidOperationException(r.Id + ": {" + mm.Groups[1].Value + "} isn't one of its own facts");
                var g = new GuideRun(); g.Conclude(2, "The internet is down.");
                Decide.Apply("whats", new Dictionary<string, string> { { "out_now", "01:12" }, { "provider_reported", "Example Cable · 01:05" } }, g);
                if (!g.Finding.StartsWith("Your provider has a reported outage (Example Cable", StringComparison.Ordinal) || !g.Finding.EndsWith("The internet is down.", StringComparison.Ordinal) || g.Next.Count == 0) throw new InvalidOperationException(g.Finding);
                var h = new GuideRun(); h.Conclude(0, "Fine."); Decide.Apply("calls", new Dictionary<string, string> { { "on_wifi", "1" } }, h);
                if (h.Finding != "Fine." || !h.ObservedCopy().Any(o => o[0] == "i")) throw new InvalidOperationException("an information rule changed the finding: " + h.Finding);
            });
            T("checkups: the recipes read, everything expands, a full drive plus memory pressure leads the verdict", () =>
            {
                var all = Checkups.All(); if (all.Count < 8 || Checkups.Find("all") == null || Checkups.Find("all").Steps.Count < 15) throw new InvalidOperationException("recipes: " + all.Count);
                var flows = new[] { "whats", "slow", "site", "calls", "drops", "vpn", "pc" };
                foreach (var d0 in all) foreach (var s in d0.Steps) if (!(s.Kind == "tool" || s.Kind == "flow" && flows.Contains(s.Id)) || s.Area == "") throw new InvalidOperationException(d0.Id + ": step " + s.Kind + ":" + s.Id);
                if (Checkups.Find("all").Steps.Any(s => s.Inputs.Any(i => i.Contains("{in}")))) throw new InvalidOperationException("Everything must not need an answer");
                var d = Checkups.Find("slow-pc"); var v = new Checkups.Verdict { Id = d.Id, Title = d.Title };
                v.All.Add(new Checkups.Fact { Lv = 2, Area = "Disk", Name = "Space on C:", Val = "4 GB free of 237 GB", SrcId = "disk", Src = "Disk", Act = "tool:space" });
                v.All.Add(new Checkups.Fact { Lv = 1, Area = "Memory", Name = "Memory read back from disk", Val = "340 pages/s", SrcId = "pressure", Src = "Memory" });
                v.All.Add(new Checkups.Fact { Lv = 0, Area = "Crashes", Name = "Verdict", Val = "no crashes in 7 days", SrcId = "crash", Src = "Crashes" });
                Checkups.Judge(v, d, new Dictionary<string, string>());
                if (!v.Sentence.StartsWith("Your PC is slow because of the drive (Space on C:", StringComparison.Ordinal) || v.Lv != 2) throw new InvalidOperationException(v.Sentence);
                if (!v.RuledOut.Any(r => r.StartsWith("Crashes", StringComparison.Ordinal)) || v.Areas.First(a => a.Name == "Disk").Lv != 2 || v.Areas.First(a => a.Name == "Drivers").Lv != 3) throw new InvalidOperationException("areas");
                if (!v.Do.Any(z => z.Value == "tool:space")) throw new InvalidOperationException("the row's own button isn't in Do this");
                var ok = new Checkups.Verdict(); ok.All.Add(new Checkups.Fact { Lv = 0, Area = "Disk", Name = "Verdict", Val = "fine" }); Checkups.Judge(ok, d, new Dictionary<string, string>());
                if (ok.Lv != 0 || !ok.Sentence.StartsWith("Nothing wrong found", StringComparison.Ordinal)) throw new InvalidOperationException("all fine: " + ok.Sentence);
            });
            T("potato PCs: two cores or 4 GB start on Penny; a gamer on a light PC is still told Penny", () =>
            {
                if (!Program.IsLowEnd(2, 16) || !Program.IsLowEnd(8, 4) || Program.IsLowEnd(4, 8) || Program.IsLowEnd(4, 0)) throw new InvalidOperationException("IsLowEnd");
                if (FullView.SuggestedPreset(new List<string> { "home" }, true) != "penny" || FullView.SuggestedPreset(new List<string> { "game" }, true) != "penny" || FullView.SuggestedPreset(new List<string> { "game" }, false) != "gamer" || FullView.SuggestedPreset(new List<string> { "home" }, false) != "balanced") throw new InvalidOperationException("SuggestedPreset");
            });
            T("kept files: old lab drawings and ISP reports beyond the newest 20 are tidied; the lab page unpacks", () =>
            {
                string box = Path.Combine(Path.GetTempPath(), "am-prune-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(box);
                try
                {
                    for (int i = 0; i < 25; i++) { string f = Path.Combine(box, "ISP-report-" + i.ToString("00", CultureInfo.InvariantCulture) + ".html"); File.WriteAllText(f, "x"); File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(-i)); }
                    string old = Path.Combine(box, "chain-1.json"), fresh = Path.Combine(box, "chain-2.json"); File.WriteAllText(old, "x"); File.WriteAllText(fresh, "x"); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-40));
                    if (History.Prune(box, "ISP-report-*.html", 0, 20) != 5 || File.Exists(Path.Combine(box, "ISP-report-24.html")) || !File.Exists(Path.Combine(box, "ISP-report-00.html"))) throw new InvalidOperationException("newest 20 reports");
                    if (History.Prune(box, "chain-*.json", 30, 0) != 1 || File.Exists(old) || !File.Exists(fresh)) throw new InvalidOperationException("30-day lab files");
                    if (History.Prune(Path.Combine(box, "none"), "*", 1, 1) != 0) throw new InvalidOperationException("missing folder");
                }
                finally { try { Directory.Delete(box, true); } catch (IOException) { } }
                if (!LabLink.PageText().Contains("const WORLD = ")) throw new InvalidOperationException("lab page gzipped in the exe");
            });
            T("outages: your country is where your address is (not a VPN exit); AS577 is a network, AS is a country", () =>
            {
                if (WorldOutages.HomeCc("You (where your address is registered)", "ca") != "CA" || WorldOutages.HomeCc("VPN exit", "NL") != "" || WorldOutages.HomeCc("You", "") != "") throw new InvalidOperationException("HomeCc");
                var l = new List<WorldOutages.Ev> { new WorldOutages.Ev { Code = "", Name = "blank" }, new WorldOutages.Ev { Code = "577", Name = "Bell" }, new WorldOutages.Ev { Code = "AS", Name = "American Samoa" } };
                var a = WorldOutages.Mine(l, "AS577"); var b = WorldOutages.Mine(l, "AS"); var c = WorldOutages.Mine(l, "SA");
                if (a == null || a.Name != "Bell" || b == null || b.Name != "American Samoa" || c != null) throw new InvalidOperationException("Mine");
            });
            T("new PC tools: blue screens grouped by code, sudden restarts apart; printers: stuck job, offline, spooler; start-up verdict", () =>
            {
                var t0 = new DateTime(2026, 11, 24, 7, 58, 0);
                var ev = new List<Tuple<DateTime, int, string>> { Tuple.Create(t0, 1001, "0x0000009f (0x0000000000000003, 0xffff)"), Tuple.Create(t0.AddSeconds(-30), 41, "159"),
                    Tuple.Create(t0.AddDays(-4), 1001, "0x0000009f (0x3)"), Tuple.Create(t0.AddDays(-9), 41, "0") };
                var b = PcMore.BsodRows(ev);
                if (b[0][0] != "2" || !b[0][2].Contains("2 blue screens") || !b[0][2].Contains("1 sudden restart") || !b[0][2].Contains("DRIVER_POWER_STATE_FAILURE")) throw new InvalidOperationException("bsod verdict: " + b[0][2]);
                if (PcMore.BsodRows(new List<Tuple<DateTime, int, string>>())[0][0] != "0" || PcMore.Code("159") != 0x9F || PcMore.Code("0x00000124 (0x0)") != 0x124) throw new InvalidOperationException("bsod codes");
                var ps = new List<PcMore.Prn> { new PcMore.Prn { Name = "Microsoft Print to PDF" }, new PcMore.Prn { Name = "Office", Default = true, Port = "IP_192.0.2.40", Jobs = 1, StuckJobs = 1 } };
                var p = PcMore.PrinterRows(ps, "Running", new Dictionary<string, bool>());
                if (p[0][0] != "2" || !p[0][2].Contains("stuck") || !p.Any(r => r[1] == "Not real printers")) throw new InvalidOperationException("printer stuck");
                if (PcMore.PrinterRows(ps, "Stopped", new Dictionary<string, bool>())[0][2].IndexOf("Spooler", StringComparison.Ordinal) < 0) throw new InvalidOperationException("spooler");
                var off = new List<PcMore.Prn> { new PcMore.Prn { Name = "Home", Default = true, Port = "192.0.2.9" } };
                if (!PcMore.PrinterRows(off, "Running", new Dictionary<string, bool> { { "Home", false } })[0][2].Contains("doesn't answer")) throw new InvalidOperationException("printer unreachable");
                if (PcMore.PortIp("IP_192.0.2.40") != "192.0.2.40" || PcMore.PortIp("WSD-1234") != "" || PcMore.PortIp("USB001") != "") throw new InvalidOperationException("PortIp");
                if (PcMore.StartupLevel(9, 40, 0) != 0 || PcMore.StartupLevel(9, 120, 0) != 1 || PcMore.StartupLevel(20, double.NaN, 0) != 1 || PcMore.StartupLevel(3, double.NaN, 1) != 1) throw new InvalidOperationException("startup level");
                if (PcMore.StartupVerdict(1, double.NaN, 0) != "1 app starts with Windows") throw new InvalidOperationException("startup verdict");
                Func<string, string, string> po = (cmd, bk) => PcMore.PathOf(new Startup.Item { Command = cmd, Bucket = bk });
                if (po("\"C:\\Program Files\\X\\x.exe\" --tray", "Run") != "C:\\Program Files\\X\\x.exe" || po("C:\\Tools\\y.exe -m", "Run") != "C:\\Tools\\y.exe"
                    || po("rundll32.exe shell32.dll,Control_RunDLL", "Run") != "" || po("C:\\x\\a.lnk", "StartupFolder") != "") throw new InvalidOperationException("startup path");
            });
            T("kept answers: a tool's last answer judges like a card and becomes a rule fact", () =>
            {
                var r = new ToolMemory.Res { Id = "clock", Rows = new List<string[]> { new[] { "3", "Source", "time.windows.com", "", "w" }, new[] { "2", "Verdict", "4 min off", "", "w" } } };
                if (ToolMemory.Level(r) != 2 || ToolMemory.Line(r) != "4 min off" || ToolMemory.Level(null) != 3) throw new InvalidOperationException("Level/Line");
                if (!Decide.Rules().Any(x => x.Id == "clock-off") || !Decide.Rules().Any(x => x.Id == "bsod-seen")) throw new InvalidOperationException("new rules not read");
                if (Checkups.Find("after-update") == null || Checkups.Find("before-call") == null) throw new InvalidOperationException("new checkups");
            });
            T("sections: PC Care areas from kept answers (unknown is never fine), Home's PC line, the ready cards, did the fix work", () =>
            {
                Func<string, int, string, ToolMemory.Res> res = (id, lv, val) => new ToolMemory.Res { Id = id, At = DateTime.Now.AddHours(-2), Rows = new List<string[]> { new[] { lv.ToString(System.Globalization.CultureInfo.InvariantCulture), "Verdict", val, "", "w" } } };
                var kept = new Dictionary<string, ToolMemory.Res> { { "disk", res("disk", 2, "C: 96% full") }, { "pressure", res("pressure", 0, "fine") }, { "endurance", res("endurance", 0, "2% worn") } };
                Func<string, ToolMemory.Res> get = id => { ToolMemory.Res r; return kept.TryGetValue(id, out r) ? r : null; };
                var ts = SectionSay.PcTiles(get);
                var st = ts.First(t => t.Id == "storage"); var sp = ts.First(t => t.Id == "speed"); var bat = ts.First(t => t.Id == "battery");
                if (ts.Count != 8 || !st.Known || st.Lv != 2 || st.Line != "C: 96% full" || st.From != "disk" || !sp.Known || sp.Lv != 0 || bat.Known) throw new InvalidOperationException("tiles");
                var info = SectionSay.PcTiles(id => id == "bsod" ? new ToolMemory.Res { Id = "bsod", At = DateTime.Now, Rows = new List<string[]> { new[] { "3", "System log", "can't read", "", "w" } } } : null);
                var st2 = info.First(t => t.Id == "stability"); if (!st2.Known || !st2.Info || SectionSay.Count(info)[0] != 0 || SectionSay.Count(info)[4] != 1) throw new InvalidOperationException("an answer that judges nothing is Checked: never Fine, never not checked");
                var miss = new ToolMemory.Res { Id = "marketopen", Rows = new List<string[]> { new[] { "2", "Broker", "type your broker's address", "", "u" } } };
                if (ToolMemory.Level(miss) != 3) throw new InvalidOperationException("a missing input is not a problem");
                var onlyInfo = SectionSay.HomePc(id => id == "battery" ? new ToolMemory.Res { Id = "battery", At = DateTime.Now, Rows = new List<string[]> { new[] { "3", "Battery", "this PC has no battery", "", "w" } } } : null, 3);
                if (onlyInfo.Lv == 0) throw new InvalidOperationException("Home: information only must not read fine");
                var rdy = SectionSay.Ready("gready", "Ready to play?", "game", "prematch", new[] { "prematch" }, id => new ToolMemory.Res { Id = id, At = DateTime.Now, Rows = new List<string[]> { new[] { "3", "Note", "no game picked", "", "w" } } }, 2);
                if (!rdy.Known || !rdy.Info) throw new InvalidOperationException("ready card: information only is Checked");
                var c = SectionSay.Count(ts); if (c[0] != 1 || c[2] != 1 || c[3] != 6) throw new InvalidOperationException("count");
                if (!SectionSay.RingVerdict(ts).Contains("1 problem") || !SectionSay.RingVerdict(ts).Contains("6 not checked")) throw new InvalidOperationException("ring verdict: " + SectionSay.RingVerdict(ts));
                if (SectionSay.Tidy("Devices with a problem - 1 · listed first below") != "Devices with a problem - 1" || SectionSay.Tidy("Windows updated (Tue 4 Nov) today") != "Windows updated") throw new InvalidOperationException("tidy");
                foreach (var bt in new[] { new[] { "Devices with a problem - 1 - listed first below", "1 device with a problem" }, new[] { "2 blue screens in 30 days - the same code 2 times: X", "2 blue screens in 30 days" },
                    new[] { "Things got worse starting the day after KB5046617 (Cumulative Update)", "Slower since update KB5046617" }, new[] { "Start-up took 1 min 42 s · 14 apps start with Windows", "Start-up took 1 min 42 s" },
                    new[] { "1 blue screen in 30 days", "1 blue screen in 30 days" } })
                    if (SectionSay.Brief(bt[0]) != bt[1]) throw new InvalidOperationException("brief: " + SectionSay.Brief(bt[0]));
                if (SectionSay.Brief("Microsoft Defender Antivirus Service - 1× · last Tue 12:36 AM · stopped unexpectedly") != "Defender Antivirus stopped unexpectedly") throw new InvalidOperationException("brief: a stopped service");
                if (SectionSay.Brief("Intel(R) Ethernet Connection (10) I219-V - 12.19.0.10 · Jul 22; 2020 (6.4 years old) · Intel") != "Ethernet Connection: driver 6.4 years old") throw new InvalidOperationException("brief: an old driver");
                if (SectionSay.Brief(new string('a', 30) + " " + new string('b', 30)).Length > 43) throw new InvalidOperationException("brief length");
                var h = SectionSay.HomePc(get, 3); if (h.Lv != 2 || h.Go != "care" || !h.Text.Contains("Storage")) throw new InvalidOperationException("home pc line");
                var none = SectionSay.HomePc(id => null, 3); if (none.Lv != 3 || none.Go != "ck:healthy") throw new InvalidOperationException("never checked must not read fine");
                var up = SectionSay.HomePc(id => id == "pressure" ? res("pressure", 0, "fine") : null, 38); if (up.Lv != 1 || !up.Text.Contains("38")) throw new InvalidOperationException("restart nudge");
                var ready = SectionSay.Ready("gready", "Ready to play?", "game", "prematch", new[] { "prematch" }, id => id == "prematch" ? new ToolMemory.Res { Id = "prematch", At = DateTime.Now.AddHours(-5), Rows = new List<string[]>() } : null, 2);
                if (ready.Known) throw new InvalidOperationException("a ready card older than its hours is Unknown");
                foreach (var a in SectionSay.PcAreas.SelectMany(z => z.Skip(4)).Concat(ToolMemory.Sections))
                    if (!Knowledge.RawText("examples").Contains("== " + a + "\n") && !Knowledge.RawText("examples").Contains("== " + a + "\r\n")) throw new InvalidOperationException("not a tool: " + a);
                var was = new Checkups.Verdict { At = DateTime.Now.AddMinutes(-10) }; was.Areas.Add(new Checkups.Area { Name = "Disk", Lv = 2 }); was.Areas.Add(new Checkups.Area { Name = "Memory", Lv = 1 });
                var now = new Checkups.Verdict(); now.Areas.Add(new Checkups.Area { Name = "Disk", Lv = 0 }); now.Areas.Add(new Checkups.Area { Name = "Memory", Lv = 1 });
                string since = Checkups.SinceText(was, now); if (!since.Contains("fixed: Disk") || !since.Contains("still there: Memory")) throw new InvalidOperationException("since: " + since);
            });
            // the well-dry hunt's Highs (14 Dec): Fine needs the area's own check, a problem from any judging tool shows, "All fine" only
            // when every area was judged, Home's PC line needs half the areas, unmeasured network isn't fine, secrets by value, Ask shown
            T("hunt 19 Highs: verdicts never green on unknowns, secrets by value, Ask in Ctrl+K", () =>
            {
                var bad = new List<string>();
                Func<string, int, string, ToolMemory.Res> res = (id, lv, val) => new ToolMemory.Res { Id = id, At = DateTime.Now.AddHours(-1), Rows = new List<string[]> { new[] { lv.ToString(System.Globalization.CultureInfo.InvariantCulture), "Verdict", val, "", "w" } } };
                var sec = SectionSay.PcTiles(id => id == "unwanted" ? res("unwanted", 0, "nothing unwanted") : null).First(z => z.Id == "security");
                if (sec.Known && sec.Lv == 0) bad.Add("H4-2: Security Fine without its own check");
                var sec2 = SectionSay.PcTiles(id => id == "unwanted" ? res("unwanted", 2, "adware found") : null).First(z => z.Id == "security");
                if (!sec2.Known || sec2.Lv != 2) bad.Add("H4-2: a problem another tool found must still show");
                var failedNow = new ToolMemory.Res { Id = "unwanted", At = DateTime.Now, Rows = new List<string[]> { new[] { "2", "Scan", "couldn't check", "", "u" } } };
                var sec3 = SectionSay.PcTiles(id => id == "pcsecure" ? res("pcsecure", 0, "fine") : id == "unwanted" ? failedNow : null).First(z => z.Id == "security");
                if (sec3.Known && sec3.Lv == 0 && !sec3.Failed) bad.Add("H5-2: a check that just failed hides behind an older fine one");
                var rdy = SectionSay.Ready("gready", "Ready to play?", "game", "prematch", new[] { "prematch", "cpuheld" }, id => id == "prematch" ? res("prematch", 0, "fine") : id == "cpuheld" ? res("cpuheld", 2, "a core held at 100%") : null, 2);
                if (rdy.Lv != 2) bad.Add("H5-1: Ready card Fine while cpuheld found a problem");
                var one = SectionSay.PcTiles(id => id == "disk" ? res("disk", 0, "fine") : id == "battery" ? new ToolMemory.Res { Id = "battery", At = DateTime.Now, Rows = new List<string[]> { new[] { "3", "Battery", "no battery", "", "w" } } } : null);
                if (SectionSay.RingVerdict(one).StartsWith("All fine", StringComparison.Ordinal)) bad.Add("H5-3: All fine with areas unchecked");
                var home = SectionSay.HomePc(id => id == "disk" ? res("disk", 0, "fine") : null, 2);
                if (home.Lv == 0) bad.Add("H5-3: Home says the PC is fine from 1 area of 8");
                if (!FullView.SearchGroups.Contains("Ask") || !FullView.SearchGroups.Contains("Investigate")) bad.Add("H1-1: Ask or Investigate rows are filtered out of Ctrl+K");
                var sn = new Snap { GwMs = double.NaN, Ping = 20, DnsMs = double.NaN, LossPct = double.NaN, Jitter = 2, Cpu = 5, Mem = 30 };
                var a = Ask.Answer("slow", sn, double.NaN, double.NaN, 0);
                if (a.Lv == 0) bad.Add("H1-5: \"" + a.Title + "\" with the router, names and loss unmeasured");
                foreach (var v in new[] { "postgres://user:pa55@db.local/app", "Server=x;Database=y;User Id=u;Password=p", "http://me:secret@proxy:8080", "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abc" })
                    if (!PcInside.SecretValue(v)) bad.Add("H10-2: not hidden: " + v);
                if (PcInside.SecretValue("C:\\Windows\\system32") || PcInside.SecretValue("https://example.com/")) bad.Add("H10-2: a plain value hidden");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // 16 Dec (Adeeb checked these himself, also in 1.1.8): unknown is never fine, and no green stands over a failed part
            T("unknown is never fine: proxy with DNS down, a silent path with loss at its last router, layers that couldn't be checked", () =>
            {
                var bad = new List<string>();
                if (Levels.Combine(new[] { 0, 3, 0 }) != Levels.Unknown) bad.Add("fine + unknown combined to " + Levels.Combine(new[] { 0, 3, 0 }));
                if (Levels.Combine(new[] { 0, 1, 3 }) != Levels.Look || Levels.Combine(new[] { 1, 2 }) != Levels.Bad || Levels.Combine(new[] { 0, 0 }) != Levels.Fine || Levels.Combine(new int[0]) != Levels.Unknown) bad.Add("Combine order");
                // a working proxy, DNS not answering: not a sure green
                var br = new BreakResult(); int[] lv = { 0, 0, 1, 2, 1, 3 }; for (int i = 0; i < 6; i++) br.Lv[i] = lv[i]; br.Proxied = true;
                BreakCheck.Verdict(br, false);
                if (br.Level == Levels.Fine) bad.Add("proxy + DNS down gave green: " + br.Verdict);
                if (br.BreakAt != 3) bad.Add("proxy + DNS down didn't point at name lookups (" + br.BreakAt + ")");
                // the same with DNS fine is still the proxy's green
                var ok = new BreakResult(); int[] lv2 = { 0, 0, 1, 0, 1, 3 }; for (int i = 0; i < 6; i++) ok.Lv[i] = lv2[i]; ok.Proxied = true;
                BreakCheck.Verdict(ok, false);
                if (ok.Level != Levels.Fine || !ok.Sure) bad.Add("proxy with DNS fine lost its green: " + ok.Verdict);
                // the guard on its own: a green over a failed row is lowered, whatever branch made it
                var g = new BreakResult(); for (int i = 0; i < 6; i++) g.Lv[i] = 0; g.Lv[5] = 2; g.Level = 0; g.Sure = true; g.BreakAt = -1;
                BreakCheck.NoAllClearOverAProblem(g);
                if (g.Level == Levels.Fine || g.Sure) bad.Add("a green stood over a failed row");
                // a silent destination with a little loss at the last router that answers: can't tell, not "no real loss"
                Func<int, int, string, PathTools.Hop> H = (n, lost, ip) => { var h = new PathTools.Hop { N = n, Ip = ip, Sent = 100, Lost = lost }; h.Sum = 10 * (100 - lost); return h; };
                var path = new List<PathTools.Hop> { H(1, 0, "10.0.0.1"), H(2, 0, "203.0.113.1"), H(3, 2, "198.51.100.7"), H(4, 100, "") };
                int mlv; string mv = PathTools.MtrVerdict(path, out mlv);
                if (mlv == 0 || mv.StartsWith("No real loss", StringComparison.Ordinal)) bad.Add("silent end + 2% at the last router: " + mv);
                var clean = new List<PathTools.Hop> { H(1, 0, "10.0.0.1"), H(2, 0, "203.0.113.1"), H(3, 0, "198.51.100.7"), H(4, 100, "") };
                PathTools.MtrVerdict(clean, out mlv); if (mlv != 0) bad.Add("a clean path to a silent destination lost its green (" + mlv + ")");
                // the full check's summary: a layer that couldn't be checked is not "fine"
                var lr = new LayerResult();
                foreach (var ly in lr.Layers) { ly.State = 2; ly.Lv = 0; }
                lr.Layers[3].Lv = 3;
                string sum = FullView.LayerSummary(lr);
                if (sum.Contains("all 8 layers fine") || !sum.Contains("couldn't be checked")) bad.Add("summary with an unknown layer: " + sum);
                lr.Layers[3].Lv = 0; sum = FullView.LayerSummary(lr);
                if (!sum.Contains("all 8 layers fine")) bad.Add("all fine no longer said: " + sum); lr.Layers[5].State = 0; sum = FullView.LayerSummary(lr); if (sum.Contains("all") || !sum.Contains("not checked")) bad.Add("stopped part-way said all fine (T94-7): " + sum);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // 17 Dec: the two families from the agents' report - "unknown called fine" and "still checking shown as fine"
            T("unknown is never fine: waiting is grey everywhere, a run that checked nothing isn't happy, no-such-name isn't green", () =>
            {
                var bad = new List<string>();
                var sn = new Snap { Level = 0, Waiting = true }; if (sn.Shown != Levels.Unknown) bad.Add("waiting snap shows " + sn.Shown);
                sn.Waiting = false; if (sn.Shown != 0) bad.Add("measured fine snap shows " + sn.Shown);
                sn.Waiting = true; sn.Level = 2; if (sn.Shown != 2) bad.Add("a known problem while still checking shows " + sn.Shown);
                var unk = new List<string[]> { new[] { "-1", "SECTION" }, new[] { "3", "a" }, new[] { "3", "b" } };
                if (BuddyReact.ToolMood(unk) == "happy") bad.Add("a run that checked nothing made the buddy happy");
                var ok = new List<string[]> { new[] { "0", "a" }, new[] { "3", "b" } }; if (BuddyReact.ToolMood(ok) != "happy") bad.Add("a run with a fine part isn't happy: " + BuddyReact.ToolMood(ok));
                var red = new List<string[]> { new[] { "3", "a" }, new[] { "2", "b" } }; if (BuddyReact.ToolMood(red) != "tears") bad.Add("red run: " + BuddyReact.ToolMood(red));
                if (StreamCheck.DnsFailText(System.Net.Sockets.SocketError.TimedOut).Contains("doesn't exist")) bad.Add("a DNS timeout was called no-such-name");
                if (!StreamCheck.DnsFailText(System.Net.Sockets.SocketError.HostNotFound).Contains("doesn't exist")) bad.Add("host not found lost its words");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // 16 Dec (work PC flipped between 1.1, 1.1.5 and 1.1.8): "start with Windows" belongs to the newest copy that exists
            T("autostart: the newest copy that exists keeps start with Windows, an older installed one never does", () =>
            {
                var bad = new List<string>();
                Func<string, bool, string, string, bool, bool> keeps = (exe, ex, cv, mv, inst) => AppCtx.StartKeeper(exe, ex, cv, mv, inst) != null;
                if (keeps("C:\\inst\\AdeeboMeter.exe", true, "1.1.0.0", "1.1.8.0", true)) bad.Add("an older installed copy kept it from 1.1.8");
                if (keeps("C:\\dl\\AdeeboMeter.exe", true, "1.1.5.0", "1.1.8.0", false)) bad.Add("an older download kept it");
                if (!keeps("C:\\new\\AdeeboMeter.exe", true, "1.1.8.0", "1.1.5.0", false)) bad.Add("an older copy took it from 1.1.8");
                if (!keeps("C:\\inst\\AdeeboMeter.exe", true, "1.1.8.0", "1.1.8.0", true)) bad.Add("a download of the same version took it from the installed copy");
                if (keeps("C:\\dl\\AdeeboMeter.exe", true, "1.1.8.0", "1.1.8.0", false)) bad.Add("a same-version download kept it from this copy");
                if (keeps("C:\\gone\\AdeeboMeter.exe", false, "9.9.9.9", "1.1.8.0", true)) bad.Add("a copy that no longer exists kept it");
                if (keeps("C:\\odd\\AdeeboMeter.exe", true, null, "1.1.8.0", false)) bad.Add("a copy with no version kept it");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // the well-dry hunt's Mediums (14 Dec): the pure parts, each at the source the fix went into
            T("hunt 19 Mediums: Ask's negations and steady numbers, DNS answers, assistant tools, secrets, ranges, sight, presets, readiness", () =>
            {
                var bad = new List<string>();
                if (!Ask.Denied("my internet is not slow") || !Ask.Denied("wifi isn't dropping anymore") || !Ask.Denied("who is on my network")) bad.Add("H1-7: a negated or who/which question read as sure");
                if (Ask.Denied("internet not working") || Ask.Denied("I can't download anything") || Ask.Denied("why is my internet slow")) bad.Add("H1-7: a real problem read as negated");
                var sn = new Snap { GwMs = 90, GwSteady = 3, Ping = 20, PingSteady = 20, DnsMs = 20, LossPct = 0, LossSteady = 0, Jitter = 2, Cpu = 5, Mem = 30, Waiting = false };
                if (Ask.Answer("slow", sn, 4, 22, 0).Title.Contains("router")) bad.Add("H1-8: one spike blamed the router");
                var mem = new Snap { GwMs = 3, Ping = 20, DnsMs = 20, LossPct = 0, Jitter = 2, Cpu = 30, Mem = 98, Waiting = false };
                if (!Ask.Answer("slow", mem, 4, 22, 0).Title.Contains("memory")) bad.Add("H1-6: full memory not named");
                if (DnsAsk.Answered(new List<string> { "NXDOMAIN" }) || !DnsAsk.Answered(new List<string> { "1.2.3.4" })) bad.Add("H4-5: no-such-name counted as an answer");
                var br = new BreakResult(); for (int i = 0; i < 6; i++) br.Lv[i] = 0; br.Lv[3] = 2; br.Lv[4] = 2; BreakCheck.Verdict(br, false);
                if (br.BreakAt != 3) bad.Add("T1-3: apps getting out hid a DNS break: " + br.Verdict);
                if (!Mcp.Instant("status") || Mcp.Instant("run_check") || !Mcp.Measures("pc_report")) bad.Add("H1-11/H1-15: instant and measuring tools");
                if (!MyNet.Closing("TIME_WAIT") || MyNet.Closing("ESTABLISHED")) bad.Add("H5-12: closing states");
                foreach (var c in new[] { "curl -uadeeb:hunter2 https://x", "curl --cookie=SESSION=abc https://x", "curl -bSESSION=abc https://x" }) if (FullView.ShScrub(c).Contains("hunter2") || FullView.ShScrub(c).Contains("abc ")) bad.Add("H7-4: not masked: " + FullView.ShScrub(c));
                if (FullView.ShScrub("cut -d, -f1 a.csv") != "cut -d, -f1 a.csv" || FullView.ShScrub("grep -F error log.txt") != "grep -F error log.txt") bad.Add("H7-4: an ordinary command masked");
                var m6 = RirCountry.Merge6(new List<Tuple<ulong, ulong, string>> { Tuple.Create(100UL, 200UL, "CA"), Tuple.Create(150UL, 300UL, "US") });
                if (!m6.Any(x => x.Item1 == 201UL && x.Item2 == 300UL && x.Item3 == "US")) bad.Add("H7-6: an overlapping range lost its tail");
                if (FullView.Uncovered(FullView.Uncovered(new List<Rectangle> { new Rectangle(0, 0, 100, 100) }, new Rectangle(0, 0, 50, 100)), new Rectangle(50, 0, 50, 100)).Count != 0) bad.Add("H3-2: two halves don't cover");
                if (Clock.Since(DateTime.UtcNow.AddHours(1)) != TimeSpan.MaxValue) bad.Add("T5-3: a clock set back waits");
                if (Ring.Middle(new[] { 3.0, double.NaN, 90, 4 }) != 4) bad.Add("H1-8: middle");
                var ev = WatchKit.Evidence(new WatchKit.Sample { Net = 300 }, "provider", ""); if (ev.Contains("fine")) bad.Add("T12-6: an unmeasured router called fine: " + ev);
                var one = new List<WatchKit.Sample> { new WatchKit.Sample { T = DateTime.Now, Far = 20 } };
                if (LineCheck.Decide(new LineCheck.Result(), one, new List<WatchKit.Session>(), 10, 15, false, -1, false, true).Verdict == "Ready to trade") bad.Add("T12-4: one knock is ready to trade");
                int gw = Cfg.GwSec; string pre = Cfg.Preset;
                try { Cfg.ApplyPreset("balanced"); if (!Cfg.MatchesPreset("balanced")) bad.Add("T8-1: a preset doesn't match itself"); Cfg.GwSec = 0; if (Cfg.MatchesPreset("balanced")) bad.Add("T8-1: router off still matches balanced"); }
                finally { Cfg.GwSec = gw; Cfg.Preset = pre; }
                if (Storage.OwnFolder(Storage.Norm(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows) == "" ? "C:\\Windows" : Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32"))) && Environment.GetFolderPath(Environment.SpecialFolder.Windows) != "") bad.Add("H2-11: System32 is an app's own folder");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // outstanding report (14 Dec): the helper never holds a giant line in memory; a check an assistant started stops when assistants are turned off
            T("assistants: a giant message is skipped without holding it, a check stops when assistants are turned off", () =>
            {
                var big = new string('x', 3000000);
                using (var rd = new StringReader(big + "\n{\"ok\":1}\r\n"))
                {
                    bool over; string a = Mcp.ReadBounded(rd, 1000000, out over);
                    if (!over || a != "") throw new InvalidOperationException("the 3 MB line wasn't marked as too big");
                    string b = Mcp.ReadBounded(rd, 1000000, out over);
                    if (over || b != "{\"ok\":1}") throw new InvalidOperationException("the next message: " + b);
                    if (Mcp.ReadBounded(rd, 1000000, out over) != null) throw new InvalidOperationException("no end");
                }
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    string pn = "am-selftest-" + Guid.NewGuid().ToString("N");
                    using (var sv = new System.IO.Pipes.NamedPipeServerStream(pn, System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous))
                    {
                        var cl = new System.IO.Pipes.NamedPipeClientStream(".", pn, System.IO.Pipes.PipeDirection.InOut); var ar = sv.BeginWaitForConnection(null, null); cl.Connect(3000); sv.EndWaitForConnection(ar);
                        if (!Native.PipeAlive(sv.SafePipeHandle.DangerousGetHandle())) throw new InvalidOperationException("someone is there and it says nobody");
                        cl.Dispose(); if (Native.PipeAlive(sv.SafePipeHandle.DangerousGetHandle())) throw new InvalidOperationException("the other end closed and it wasn't noticed");
                    }
                }
                int lv = Cfg.McpLevel; var gate = new System.Threading.ManualResetEventSlim(false); var cr0 = Mcp.CheckRun; var ca0 = Mcp.CheckAllowed; Mcp.CheckAllowed = null;
                var began = new System.Threading.ManualResetEventSlim(false); Mcp.CheckRun = (id, ins, run, done) => System.Threading.ThreadPool.QueueUserWorkItem(_ => { began.Set(); gate.Wait(20000); done(id, new List<string[]>()); });
                try
                {
                    Cfg.McpLevel = 2; Tuple<bool, string> res = null;
                    var th = new System.Threading.Thread(() => { res = Mcp.Run("run_check", new Dictionary<string, object> { { "id", "ping" } }, M); }); th.Start();
                    if (!began.Wait(30000)) throw new InvalidOperationException("(the stand-in check never began)"); Cfg.McpLevel = 0;
                    if (!th.Join(5000)) throw new InvalidOperationException("the check kept running after assistants were turned off");
                    if (res == null || res.Item1 || res.Item2.IndexOf("turned off", StringComparison.Ordinal) < 0) throw new InvalidOperationException("answer: " + (res == null ? "none" : res.Item2));
                    // 22 Dec: the assistant was killed in the middle of a check - the next one waited over a minute for its turn
                    began.Reset(); Cfg.McpLevel = 2; res = null; bool here = true;
                    var th2 = new System.Threading.Thread(() => { res = Mcp.Run("run_check", new Dictionary<string, object> { { "id", "ping" } }, M, () => System.Threading.Volatile.Read(ref here)); }); th2.Start();
                    if (!began.Wait(30000)) throw new InvalidOperationException("(the second stand-in check never began)"); System.Threading.Volatile.Write(ref here, false);
                    if (!th2.Join(8000)) throw new InvalidOperationException("a check went on for an assistant that is gone");
                    if (res == null || res.Item1 || res.Item2.IndexOf("hung up", StringComparison.Ordinal) < 0) throw new InvalidOperationException("answer for one that is gone: " + (res == null ? "none" : res.Item2));
                }
                finally { Cfg.McpLevel = lv; gate.Set(); Mcp.CheckRun = cr0; Mcp.CheckAllowed = ca0; }
            });
            T("PC review: temp folder guard, couldn't-check answers stay Unknown, space lines, updates, network start-up paths", () =>
            {
                string lad = @"C:\Users\a\AppData\Local", pr = @"C:\Users\a", win = @"C:\Windows"; var per = new[] { @"C:\Users\a\Documents", @"C:\Users\a\Desktop", @"C:\Users\a\OneDrive", null };
                Func<string, bool> ok = c => CareFix.TempRootOk(c, lad, pr, win, per);
                foreach (var good in new[] { @"C:\Users\a\AppData\Local\Temp", @"c:\users\A\appdata\local\TEMP\", @"C:\Users\a\AppData\Local\Temp\am-box\temp", @"C:\Users\a\AppData\Local\Temp\2", @"\\?\C:\Users\a\AppData\Local\Temp" })
                    if (!ok(good)) throw new InvalidOperationException("temp refused: " + good);
                foreach (var bad in new[] { @"C:\", @"C:\Users\a", @"C:\Users\a\Documents", @"C:\Users\a\Documents\Temp", @"C:\Users\a\Desktop\tmp", @"C:\Users\a\OneDrive\x\Temp", @"C:\Windows\Temp", @"C:\Users", @"D:\Data", @"\\server\Temp", "Temp", "", null, @"\\?\C:\Users\a\Documents\Temp", @"\\?\UNC\srv\Temp",
                    /* 1.1.8: only the user's own %LOCALAPPDATA%\Temp - another Temp folder TMP points at is refused */ @"C:\Temp", @"D:\tmp", "/tmp/am-care-1/temp", @"C:\Users\a\AppData\Local", @"C:\Users\a\AppData\Local\Temporary", @"C:\Users\b\AppData\Local\Temp" })
                    if (ok(bad)) throw new InvalidOperationException("temp allowed: " + (bad ?? "null"));
                if (!CareFix.TempRootOk(@"C:\Users\TEMP\AppData\Local\Temp", @"C:\Users\TEMP\AppData\Local", @"C:\Users\TEMP", win, per) || CareFix.TempRootOk(@"C:\Users\TEMP", "", @"C:\Users\TEMP", win, per)) throw new InvalidOperationException("Windows' temporary profile");
                var uOnly = new ToolMemory.Res { Id = "disk", At = DateTime.Now, Rows = new List<string[]> { new[] { "-1", "DISK", "", "", "" }, new[] { "3", "Couldn't check", "didn't answer in 90 s", "", "u" } } };
                var infoRow = new ToolMemory.Res { Id = "battery", At = DateTime.Now, Rows = new List<string[]> { new[] { "3", "Battery", "this PC has no battery", "", "w" } } };
                if (!ToolMemory.OnlyUnknown(uOnly) || ToolMemory.OnlyUnknown(infoRow) || ToolMemory.OnlyUnknown(new ToolMemory.Res()) || ToolMemory.OnlyUnknown(null)) throw new InvalidOperationException("OnlyUnknown");
                var ts = SectionSay.PcTiles(id => id == "disk" ? uOnly : id == "battery" ? infoRow : null);
                var st = ts.First(t => t.Id == "storage"); var bt = ts.First(t => t.Id == "battery");
                if (st.Known || !st.Failed || st.Info || !bt.Known || !bt.Info) throw new InvalidOperationException("an all-\"u\" answer is Unknown, information is Checked");
                if (SectionSay.Count(ts)[4] != 1 || SectionSay.Count(ts)[3] != 7) throw new InvalidOperationException("count with a failed area");
                var mixed = SectionSay.PcTiles(id => id == "disk" ? uOnly : id == "endurance" ? new ToolMemory.Res { Id = "endurance", At = DateTime.Now, Rows = new List<string[]> { new[] { "0", "Verdict", "2% worn", "", "w" } } } : null).First(t => t.Id == "storage");
                if (mixed.Known || !mixed.Failed) throw new InvalidOperationException("the area's own check failed - another tool's fine doesn't stand in for it");
                var mixedBad = SectionSay.PcTiles(id => id == "disk" ? uOnly : id == "endurance" ? new ToolMemory.Res { Id = "endurance", At = DateTime.Now, Rows = new List<string[]> { new[] { "2", "Verdict", "90% worn", "", "w" } } } : null).First(t => t.Id == "storage");
                if (!mixedBad.Known || mixedBad.Lv != 2 || mixedBad.From != "endurance") throw new InvalidOperationException("a couldn't-check answer must not hide another tool's problem");
                var stale = SectionSay.PcTiles(id => id == "disk" ? uOnly : id == "endurance" ? new ToolMemory.Res { Id = "endurance", At = DateTime.Now.AddDays(-3), Rows = new List<string[]> { new[] { "1", "Verdict", "slow reads", "", "w" } } } : null).First(t => t.Id == "storage");
                if (stale.Known || !stale.Failed) throw new InvalidOperationException("a failed re-check must not bring back a days-old answer");
                if (Limits.Drive(40e9, 1000e9) != 2 || Limits.Drive(90e9, 1000e9) != 1 || Limits.Drive(150e9, 1000e9) != 0 || Limits.Drive(4e9, 60e9) != 2 || Limits.Drive(4e9, 16e9) != 0 || Limits.Drive(double.NaN, 1e9) != 3) throw new InvalidOperationException("space level");
                if (UpdateBreak.NothingLevel(2) != 0 || UpdateBreak.NothingLevel(3) != 0 || UpdateBreak.NothingLevel(4) != 3 || UpdateBreak.NothingLevel(-1) != 3) throw new InvalidOperationException("updates nothing installed");
                if (!PcMore.IsUnc(@"\\srv\apps\x.exe") || PcMore.IsUnc(@"C:\x.exe") || PcMore.IsUnc(null)) throw new InvalidOperationException("unc");
            });
            T("outages: a gap you made, or slept through, isn't an outage", () =>
            {
                var t0 = new DateTime(2026, 12, 1, 14, 2, 0); Func<Outages.O> o = () => new Outages.O { From = t0, To = t0.AddMinutes(8) };
                var none = new List<Timeline.Ev>(); var noWlan = new List<DateTime>(); var noMine = new HashSet<string>();
                if (Outages.CauseOf(o(), none, noWlan, noMine) != "") throw new InvalidOperationException("a plain outage");
                if (Outages.CauseOf(o(), none, new List<DateTime> { t0.AddSeconds(-30) }, noMine) != "you") throw new InvalidOperationException("Wi-Fi turned off by the user");
                if (Outages.CauseOf(o(), new List<Timeline.Ev> { new Timeline.Ev { T = t0.AddSeconds(-40), Lv = 1, Kind = "power", Text = "PC going to sleep" } }, noWlan, noMine) != "sleep") throw new InvalidOperationException("sleep");
                if (Outages.CauseOf(o(), new List<Timeline.Ev> { new Timeline.Ev { T = t0.AddSeconds(5), Lv = 1, Kind = "net", Text = "No network on this PC (Wi-Fi off, cable out or airplane mode)" } }, noWlan, noMine) != "nonet") throw new InvalidOperationException("no network");
                if (Outages.CauseOf(o(), none, noWlan, new HashSet<string> { "2026-12-01T14:02" }) != "you") throw new InvalidOperationException("That was me");
                if (Outages.CauseOf(o(), new List<Timeline.Ev> { new Timeline.Ev { T = t0.AddHours(-2), Lv = 1, Kind = "power", Text = "PC going to sleep" } }, noWlan, noMine) != "") throw new InvalidOperationException("a sleep hours before isn't this one");
                if (new Outages.O { Cause = "sleep" }.Counts || !new Outages.O().Counts) throw new InvalidOperationException("Counts");
            });
            T("network review: router-silent outages, user Wi-Fi off, outage overlap, link-dead verdicts, gw moved, roams, DNS median, virtual NICs", () =>
            {
                var t0 = new DateTime(2026, 12, 1, 14, 2, 0); Func<Outages.O> o = () => new Outages.O { From = t0, To = t0.AddMinutes(8) };
                var noWlan = new List<DateTime>(); var noMine = new HashSet<string>();
                if (Outages.CauseOf(o(), new List<Timeline.Ev> { new Timeline.Ev { T = t0.AddSeconds(-1), Lv = 2, Kind = "gw", Text = "x" } }, noWlan, noMine) != "router") throw new InvalidOperationException("router silent at the start");
                if (Outages.CauseOf(o(), new List<Timeline.Ev> { new Timeline.Ev { T = t0.AddSeconds(5), Lv = 1, Kind = "gw", Text = "Your router got slow: 80 ms (normally 3 ms)" } }, noWlan, noMine) != "") throw new InvalidOperationException("a latency note isn't a silent router");
                if (new Outages.O { Cause = "router" }.Counts || Outages.CauseText("router") == "") throw new InvalidOperationException("router: listed, not counted");
                if (!Outages.ByUser("The network is disconnected by the user.") || !Outages.ByUser("Le réseau a été déconnecté par l'utilisateur.") || Outages.ByUser("The driver reset the adapter.") || Outages.ByUser(null)) throw new InvalidOperationException("Wi-Fi off by the user");
                if (!Outages.ByUser("\u7f51\u7edc\u88ab\u7528\u6237\u65ad\u5f00\u3002") || Outages.ByUser("\u7528\u6237\u672a\u54cd\u5e94") || Outages.ByUser("\u0644\u0645 \u064a\u0633\u062a\u062c\u0628 \u0627\u0644\u0645\u0633\u062a\u062e\u062f\u0645") || !Outages.ByUser("\u062a\u0645 \u0642\u0637\u0639 \u0627\u0644\u0634\u0628\u0643\u0629 \u0628\u0648\u0627\u0633\u0637\u0629 \u0627\u0644\u0645\u0633\u062a\u062e\u062f\u0645")) throw new InvalidOperationException("by the user, not just the word user (zh/ar)");
                if (!Monitor.HomeRouter("192.168.1.1") || !Monitor.HomeRouter("fe80::1%12") || Monitor.HomeRouter("100.64.0.1") || Monitor.HomeRouter("203.0.113.1") || Monitor.HomeRouter("")) throw new InvalidOperationException("a home router vs the provider's first hop");
                var now = DateTime.Now; var fetched = now.AddMinutes(-30);
                var old = new WorldOutages.Ev { Code = "577", Name = "AS577", Start = now.AddHours(-8), Min = 30, Score = 9 };
                var live = new WorldOutages.Ev { Code = "577", Name = "AS577 live", Start = now.AddMinutes(-50), Min = 20, Score = 1 };   /* still going at the fetch */
                if (WorldOutages.MineAt(new List<WorldOutages.Ev> { old }, "AS577", now, now, fetched) != null) throw new InvalidOperationException("an outage from this morning isn't now");
                var hit = WorldOutages.MineAt(new List<WorldOutages.Ev> { old, live }, "AS577", now, now, fetched); if (hit == null || hit.Name != "AS577 live") throw new InvalidOperationException("an outage still going counts");
                if (WorldOutages.MineAt(new List<WorldOutages.Ev> { old }, "AS577", now.AddHours(-8).AddMinutes(10), now, fetched) == null) throw new InvalidOperationException("overlaps this PC's own outage");
                var g = new GuideRun(); g.LinkDead = true; g.Conclude(2, "Your router doesn't answer.");
                Decide.Apply("whats", new Dictionary<string, string> { { "out_now", "01:12" }, { "provider_reported", "Example Cable · 01:05" } }, g);
                if (g.Finding != "Your router doesn't answer." || !g.ObservedCopy().Any(x => x[3].Contains("start there"))) throw new InvalidOperationException("a dead router must lead, not the provider: " + g.Finding);
                if (!Decide.IsGwMoved("The gateway 192.168.1.1 moved to another device (a → b)") || Decide.IsGwMoved("Your router got slow: 80 ms (normally 3 ms)")) throw new InvalidOperationException("gw moved");
                var rows = new List<string[]> { new[] { "0", "Last 24 hours", "3 roams · 1 drop", "", "w" }, new[] { "6", "", "time      event", "", "" },
                    new[] { "6", "", "10:00:00  Wi-Fi roamed to another access point (ch 36, signal 70%, from aa:bb:cc:00:00:01 to aa:bb:cc:00:00:02) (and 4 more like it in the last minutes)", "", "" },
                    new[] { "6", "", "10:05:00  Le Wi-Fi a changé de point d'accès (ch 36, signal 70%, from aa:bb:cc:00:00:02 to aa:bb:cc:00:00:01)", "", "" },
                    new[] { "7", "", "10:06:00  Wi-Fi disconnected.", "", "" }, new[] { "6", "", "10:07:00  Wi-Fi channel changed 36 → 44", "", "" } };
                if (Decide.RoamCount(rows) != 6) throw new InvalidOperationException("roams: " + Decide.RoamCount(rows));
                if (Monitor.DnsMedian(new[] { 20.0, 900, 25 }) != 25 || Monitor.DnsMedian(new[] { double.NaN, 30 }) != 30 || Monitor.DnsMedian(new[] { 400.0, 20 }) != 20 || !double.IsNaN(Monitor.DnsMedian(new double[0]))) throw new InvalidOperationException("DNS median");
                if (!Monitor.IsVirtualNic("vEthernet (WSL) Hyper-V Virtual Ethernet Adapter") || !Monitor.IsVirtualNic("DockerNAT") || Monitor.IsVirtualNic("Wi-Fi Intel(R) Wi-Fi 6 AX201 160MHz") || Monitor.IsVirtualNic("Ethernet Realtek PCIe GbE Family Controller")) throw new InvalidOperationException("virtual adapters");
            });
            // 1.1.8 network rules (TESTER-HANDOVER 3 / 4.D) - they can't be tried live without cutting the PC off, so made-up samples
            // go through the same code the probe loop runs: a VPN, Wi-Fi off and on, another network, the router rule, a sign-in
            // page, a work proxy, the DNS headline. Each has its control too: a real outage is still logged.
            T("network rules 1.1.8: VPN on/off and network changes log no outage, the router is blamed only at home after 3 misses, sign-in pages and proxies are never green or red by mistake", () =>
            {
                var bad = new List<string>();
                Func<string, Monitor> fresh = gwIp =>
                {
                    var m = new Monitor();
                    lock (m.L) { m.Adapter = "Wi-Fi"; m.AdapterKind = "Wi-Fi"; m.IfaceId = "wifi0"; m.Gateway = gwIp; m.Ssid = "Home"; m.PhysUp = true; m.VpnUp = false; m.VpnSet = ""; }
                    m.IfEvents("Wi-Fi", "Wi-Fi", gwIp, gwIp, false, "", "192.168.1.20"); m.NewNetwork();
                    return m;
                };
                Func<Monitor, int> quiets = m => m.Events.Recent(300).Count(e => e.Kind == "inet" && e.Lv == 2);
                Func<Monitor, int> counted = m =>
                {
                    var evs = m.Events.Recent(300);
                    return Outages.Pair(evs.Where(e => e.Kind == "inet").OrderBy(e => e.T).ToList(), DateTime.Now, m.NetQuiet).Count(o => Outages.CauseOf(o, evs, new List<DateTime>(), new HashSet<string>()) == "");
                };
                Action<Monitor, int, double, int> net = (m, k, ms, route) => { for (int i = 0; i < k; i++) m.NetSample(ms, "1.1.1.1", route); };
                Action<Monitor, int, double> gw = (m, k, ms) => { for (int i = 0; i < k; i++) m.GwSample(ms); };
                const double X = double.NaN;

                // control: a real outage on an unchanged network is still logged and counted (the provider's)
                var c = fresh("192.168.1.1"); gw(c, 5, 3); net(c, 3, 20, 7); net(c, 3, X, 7);
                if (quiets(c) != 1 || counted(c) != 1) bad.Add("control: a real outage wasn't logged (" + quiets(c) + "/" + counted(c) + ")");

                // 1. a VPN connects: its address event is handled, then the tunnel takes the route to the internet - no outage
                var v = fresh("192.168.1.1"); gw(v, 5, 3); net(v, 3, 20, 7);
                net(v, 4, X, 42);   /* the tunnel took the route; ping and 443 are blocked inside it */
                if (quiets(v) != 0) bad.Add("VPN: the route moving into the tunnel logged an outage");
                if (!v.NetChangePending) bad.Add("VPN: the route moving wasn't taken as a new network");
                lock (v.L) { v.VpnUp = true; v.VpnSet = "vpn0"; } v.NewNetwork();
                net(v, 20, X, 42); gw(v, 20, 3);   /* five minutes of a tunnel that blocks ping: the internet never answered here */
                if (quiets(v) != 0 || counted(v) != 0) bad.Add("VPN: staying up logged an outage");
                // disconnect and reconnect 3 times: each change is a fresh start, and the misses while it switches are never an outage
                for (int r = 0; r < 3; r++)
                {
                    net(v, 2, 25, 42);
                    string before = v.NetId(); v.AddressEventForTest(); net(v, 3, X, 42);
                    lock (v.L) { v.VpnUp = false; v.VpnSet = ""; }
                    if (Monitor.SameNet(before, v.NetId())) bad.Add("VPN off isn't a new network");
                    v.NewNetwork(); net(v, 2, 20, 7);
                    net(v, 2, X, 42);   /* reconnecting: the tunnel has the route before its adapter is seen */
                    lock (v.L) { v.VpnUp = true; v.VpnSet = "vpn0"; } v.NewNetwork();
                }
                if (quiets(v) != 0 || counted(v) != 0) bad.Add("VPN: 3 reconnects logged " + quiets(v) + " outage(s)");
                // an always-on VPN (Tailscale) up the whole time: a work VPN connecting beside it is still a new network
                string a1 = "wifi0|192.168.1.1||Wi-Fi|True|ts0|Home", a2 = "wifi0|192.168.1.1||Wi-Fi|True|ts0,work0|Home";
                if (Monitor.SameNet(a1, a2)) bad.Add("a second VPN beside Tailscale isn't a new network");
                if (!Monitor.SameNet(a1, "wifi0|192.168.1.1||Wi-Fi|True|ts0|") || !Monitor.SameNet("wifi0|192.168.1.1||Wi-Fi|True|ts0|", a1) || !Monitor.SameNet(null, a1)) bad.Add("a Wi-Fi name Windows hid for a moment isn't another network");
                if (Monitor.SameNet(a1, "wifi0|192.168.1.1||Wi-Fi|True|ts0|Cafe") || Monitor.SameNet(a1, "eth0|192.168.1.1||Ethernet|True|ts0|")) bad.Add("another Wi-Fi with the same router, or the cable, is a new network");

                // 2. a change event that arrives while a ping is out: that miss belongs to the old network
                var e2 = fresh("192.168.1.1"); gw(e2, 5, 3); net(e2, 3, 20, 7); e2.AddressEventForTest(); net(e2, 5, X, -1);
                if (quiets(e2) != 0) bad.Add("misses after the change event (before it was handled) logged an outage");

                // 2. Wi-Fi off, then on: red, "No network on this PC", never a provider outage; then not red again
                var w = fresh("192.168.1.1"); gw(w, 5, 3); lock (w.L) w.NetIcmpEver = true; net(w, 3, 20, 7);
                w.AddressEventForTest(); net(w, 2, X, -1);
                lock (w.L) { w.Adapter = ""; w.IfaceId = ""; w.Gateway = ""; w.Ssid = ""; w.PhysUp = false; } w.NewNetwork();
                for (int i = 0; i < 10; i++) { w.GwSample(X); w.NetSample(X, "1.1.1.1", -1); }
                string head; int lv = w.JudgeForTest(out head);
                if (lv != 2) bad.Add("Wi-Fi off: the headline isn't red (" + lv + ": " + head + ")");
                if (!w.Events.Recent(300).Any(e => e.Kind == "net" && e.Text.StartsWith("No network on this PC", StringComparison.Ordinal))) bad.Add("Wi-Fi off: no \"No network on this PC\" note");
                if (quiets(w) != 0 || counted(w) != 0) bad.Add("Wi-Fi off: logged as a provider outage");
                lock (w.L) { w.Adapter = "Wi-Fi"; w.IfaceId = "wifi0"; w.Gateway = "192.168.1.1"; w.Ssid = "Home"; w.PhysUp = true; } w.NewNetwork();
                gw(w, 3, 3); lock (w.L) w.NetIcmpEver = true; net(w, 3, 20, 7);
                lv = w.JudgeForTest(out head);
                if (lv != 0) bad.Add("Wi-Fi back on: the headline didn't recover (" + lv + ": " + head + ")");
                // behind a VPN adapter that stays up with no network under it (Tailscale, WireGuard): Wi-Fi off is still "no network"
                if (!Monitor.Offline("", true, false) || Monitor.Offline("", true, true) || !Monitor.Offline("", false, true) || Monitor.Offline("192.168.1.1", false, false) || Monitor.Offline("fe80::1%12", true, false)) bad.Add("offline: Wi-Fi off behind an always-on VPN");

                // 3. another network: nothing left over from the last one ("router not answering", DNS failing)
                var s = fresh("192.168.1.1"); gw(s, 3, 3); net(s, 3, 20, 7); gw(s, 6, X); net(s, 3, X, 7); lock (s.L) { s.DnsFailedLast = true; s.Dns.Add(X); }
                lv = s.JudgeForTest(out head);
                if (lv != 2) bad.Add("control: a silent home router with nothing past it isn't red (" + lv + ": " + head + ")");
                s.AddressEventForTest();
                lock (s.L) { s.Gateway = "10.0.0.1"; s.Ssid = "Cafe"; } s.NewNetwork();
                lv = s.JudgeForTest(out head);
                if (lv == 2 || s.RouterSilentNow() || s.GwEverReplied || s.DnsFailedLast) bad.Add("another network: the last one's router or DNS is still judged (" + lv + ": " + head + ")");

                // 4. the router: only a home (private) address, only after 3 misses in a row
                var g = fresh("192.168.1.1"); gw(g, 1, 3); gw(g, 2, X);
                if (g.RouterSilentNow()) bad.Add("router blamed after 2 misses");
                gw(g, 1, X); if (!g.RouterSilentNow()) bad.Add("router not blamed after 3 misses");
                gw(g, 1, 4); gw(g, 2, X); if (g.RouterSilentNow()) bad.Add("misses not in a row");
                lock (g.L) g.Gateway = "100.64.0.1"; gw(g, 3, X); if (g.RouterSilentNow()) bad.Add("a provider's 100.64 first hop blamed as your router");
                if (!Monitor.RouterDown(true, X, X, "192.168.1.1") || Monitor.RouterDown(true, X, X, "203.0.113.1") || Monitor.RouterDown(true, X, X, "100.64.0.1") || Monitor.RouterDown(true, 3, X, "192.168.1.1") || Monitor.RouterDown(false, X, X, "192.168.1.1") || Monitor.RouterDown(true, X, 20, "10.0.0.1")) bad.Add("headline: router blamed outside the rule");
                // end to end: a silent home router makes the outage "your router"; a silent public first hop stays the provider's
                var h1 = fresh("192.168.1.1"); gw(h1, 3, 3); net(h1, 3, 20, 7); gw(h1, 3, X); net(h1, 3, X, 7);
                if (quiets(h1) != 1 || counted(h1) != 0 || !h1.Events.Recent(300).Any(e => e.Kind == "gw" && e.Lv == 2)) bad.Add("a silent home router: the outage isn't put on the router"); var h3 = fresh("192.168.1.1"); gw(h3, 3, 3); net(h3, 3, 20, 7); h3.NamesSample(false, 12); System.Threading.Thread.Sleep(30); net(h3, 1, X, 7); if (h3.NamesOld) bad.Add("one lost ping makes the lookups old"); System.Threading.Thread.Sleep(30); gw(h3, 1, 3); net(h3, 2, X, 7); if (!h3.NamesOld) bad.Add("a lookup from before the outage still counts"); gw(h3, 4, X); net(h3, 5, X, 7); if (quiets(h3) != 1 || h3.Events.Recent(300).Any(e => e.Kind == "gw" && e.Lv == 2)) bad.Add("a router restarted during the provider's outage became its cause");
                var h2 = fresh("203.0.113.1"); gw(h2, 3, 3); net(h2, 3, 20, 7); gw(h2, 3, X); net(h2, 3, X, 7);
                if (quiets(h2) != 1 || counted(h2) != 1 || h2.Events.Recent(300).Any(e => e.Kind == "gw" && e.Lv == 2)) bad.Add("a silent public first hop was blamed as your router");
                gw(h2, 3, X); lv = h2.JudgeForTest(out head);
                if (head == string.Format(L.T("Your router isn't answering, and neither is anything past it. Check the {0}, then restart the router."), L.T("local network"))) bad.Add("headline: a provider's first hop blamed as your router");
                var t0 = DateTime.Now;
                if (!Alerts.RouterNoted(t0, t0.AddSeconds(1)) || Alerts.RouterNoted(t0, t0.AddMinutes(5)) || Alerts.RouterNoted(DateTime.MinValue, t0) || Alerts.RouterNoted(t0.AddSeconds(2), t0)) bad.Add("alert: the router note");
                if (Alerts.InetDownText(true).IndexOf("router isn't answering", StringComparison.Ordinal) < 0 || Alerts.InetDownText(false).IndexOf("provider", StringComparison.Ordinal) < 0) bad.Add("alert: wording");

                // 5. sign-in page: only TCP answered - not green until Windows says "internet"; the last network's answer is never used
                Func<int> local = () => 0, inet = () => 1, unknown = () => -1;
                if (!Monitor.Unconfirmed(true, false, false, 0, false, 5, inet)) bad.Add("portal: TCP only, no lookup yet");
                if (!Monitor.Unconfirmed(true, false, false, 2, false, 30, local)) bad.Add("portal: Windows says local only");
                if (!Monitor.Unconfirmed(true, false, false, 2, false, 5, unknown)) bad.Add("portal: Windows hasn't answered yet on this network");
                if (Monitor.Unconfirmed(true, false, false, 2, false, 30, inet)) bad.Add("portal: signed in (Windows says internet) isn't green");
                if (Monitor.Unconfirmed(true, false, false, 2, false, 120, unknown) || Monitor.Unconfirmed(true, false, false, 2, false, 700, local) || Monitor.Unconfirmed(true, false, false, 2, true, 30, local) || Monitor.Unconfirmed(true, true, false, 2, false, 30, local) || Monitor.Unconfirmed(false, false, false, 0, false, 5, local)) bad.Add("portal: unconfirmed outside the rule");
                int gen0 = WinNet.Gen; WinNet.Forget(); WinNet.Land(gen0, 1);
                if (WinNet.Last != -1) bad.Add("portal: an answer asked on the last network landed on this one");
                WinNet.Land(WinNet.Gen, 0); if (WinNet.Last != 0) bad.Add("portal: this network's answer didn't land");
                WinNet.Forget(); if (WinNet.Last != -1) bad.Add("portal: a network change didn't forget Windows' answer");

                // 6. a work proxy: ping and 443 blocked is never red, nor DNS for outside names
                var p = fresh("10.20.0.1"); gw(p, 3, 3); net(p, 8, X, 7); lock (p.L) { p.DnsFailedLast = true; p.Dns.Add(X); }
                lv = p.JudgeForTest(out head); if (lv != 2) bad.Add("control: no proxy, nothing answers - not red (" + lv + ": " + head + ")");
                p.NetProxied = true; lv = p.JudgeForTest(out head); if (lv == 2) bad.Add("proxy: red because ping is blocked (" + head + ")");
                if (Monitor.NeverLevel(true, 6, true, false) != 3 || Monitor.NeverLevel(true, 6, false, false) != 2 || Monitor.NeverLevel(true, 6, false, true) != 3 || Monitor.NeverLevel(true, 5, false, false) != 3 || Monitor.NeverLevel(false, 9, false, false) != 3) bad.Add("never answered: level");
                if (Monitor.DnsLevel(true, X, 0, true) != 3 || Monitor.DnsLevel(true, X, 0, false) != 2 || Monitor.DnsLevel(false, 400, 3, false) != 2 || Monitor.DnsLevel(false, 400, 1, false) != 1 || Monitor.DnsLevel(false, 150, 1, false) != 1 || Monitor.DnsLevel(false, 20, 3, false) != 0 || Monitor.DnsLevel(false, X, 0, false) != 3) bad.Add("DNS level");

                // 7. plain words first: the internet answers but names don't
                var d = fresh("192.168.1.1"); gw(d, 3, 3); lock (d.L) d.NetIcmpEver = true; net(d, 3, 20, 7); lock (d.L) { d.DnsFailedLast = true; d.Dns.Add(X); }
                lv = d.JudgeForTest(out head);
                if (lv != 2 || head != L.T("Websites may not open: the service that finds their addresses (DNS) isn't answering.")) bad.Add("DNS headline: " + lv + ": " + head);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("outages: the Live service's list reads, your provider and country match, the world outline loads", () =>
            {
                const string j = "{\"at\":1764660000000,\"countries\":{\"at\":1,\"stale\":0,\"list\":[{\"c\":\"IR\",\"n\":\"Iran\",\"s\":1764600000,\"m\":90,\"sc\":5000}]},\"nets\":{\"at\":1,\"stale\":0,\"list\":[{\"c\":\"577\",\"n\":\"AS577 (Example)\",\"s\":1764650000,\"m\":20,\"sc\":300},{\"c\":\"bad\",\"n\":\"x\",\"s\":0}]},\"services\":[{\"n\":\"Zoom\",\"i\":\"minor\",\"d\":\"Partial outage\"}]}";
                var s = WorldOutages.Parse(j);
                if (s == null || s.Countries.Count != 1 || s.Nets.Count != 1 || s.Services.Count != 1 || s.Countries[0].Min != 90) throw new InvalidOperationException("parse");
                if (WorldOutages.Mine(s.Nets, "AS577") == null || WorldOutages.Mine(s.Nets, "5770") != null || WorldOutages.Mine(s.Countries, "ir") == null || WorldOutages.Mine(s.Countries, "") != null) throw new InvalidOperationException("matching");
                if (WorldOutages.Parse("<html>portal</html>") != null || WorldOutages.Parse("{}") != null) throw new InvalidOperationException("a page that isn't the list");
                Func<int, string> many = n => "{\"at\":1764660000000,\"countries\":{\"list\":[{\"c\":\"IR\",\"n\":\"Iran\",\"s\":1764600060,\"m\":90,\"sc\":5}" + string.Concat(Enumerable.Range(0, n).Select(i => ",{\"c\":\"" + (char)('A' + i / 26) + (char)('A' + i % 26) + "\",\"n\":\"x\",\"s\":1764600000,\"m\":9,\"sc\":5}")) + "]},\"nets\":{\"list\":[{\"c\":\"1\",\"n\":\"a\",\"s\":1764600000},{\"c\":\"2\",\"n\":\"b\",\"s\":1764600300}]}}";
                var burst = WorldOutages.Parse(many(WorldOutages.SameMinuteMost)); if (burst.Countries.Count != 1 || burst.Countries[0].Code != "IR" || burst.Odd.Count != WorldOutages.SameMinuteMost || burst.Nets.Count != 1 || burst.OddNets.Count != 1 || WorldOutages.Mine(burst.Odd, "ab") == null) throw new InvalidOperationException("a burst in one minute is the source's fault");
                if (WorldOutages.Parse(many(WorldOutages.SameMinuteMost - 1)).Odd.Count != 0) throw new InvalidOperationException("fewer than that are real");
                var w = FullView.WorldLands(); if (w.Count < 200 || !w.Any(c => c.Cc == "CA" && c.Rings.Count > 0)) throw new InvalidOperationException("world outline: " + w.Count);
                if (!Cfg.Known.Contains("outmap")) throw new InvalidOperationException("outmap not in Cfg.Known");
            });
            T("pc care security: the month blocks - installed, missing, still due, next", () =>
            {
                var m = FullView.CareMonths(new DateTime(2026, 12, 2), new DateTime(2026, 10, 20));   /* Patch Tuesdays: 8 Sep, 13 Oct, 10 Nov, next 8 Dec */
                if (m.Count != 4 || m[0].Item1 != new DateTime(2026, 9, 8) || m[0].Item2 != 0 || m[1].Item2 != 0 || m[2].Item1 != new DateTime(2026, 11, 10) || m[2].Item2 != 2 || m[3].Item2 != -1 || m[3].Item1 != new DateTime(2026, 12, 8))
                    throw new InvalidOperationException(string.Join(" ", m.Select(t => t.Item1.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture) + "=" + t.Item2)));
                var n = FullView.CareMonths(new DateTime(2026, 11, 12), new DateTime(2026, 10, 20));
                if (n[2].Item2 != 3) throw new InvalidOperationException("two days after Patch Tuesday is still due, not missing");
                if (FullView.CareMonths(new DateTime(2026, 12, 2), DateTime.MinValue).Take(3).Any(t => t.Item2 != 3)) throw new InvalidOperationException("no install date: not known, not missing");
            });
            T("world: route history - a new network in the same city is a change, and each network keeps its own (AM-003/009)", () =>
            {
                const string target = "am003-selftest.invalid";
                Func<string, string, double, WorldPath.H> hop = (city, asn, ms) => new WorldPath.H { City = city, Asn = asn, Ms = ms };
                try
                {
                    List<double[]> pts; string at;
                    WorldPath.Compare(target, new List<WorldPath.H> { hop("Toronto", "577", 5), hop("Chicago", "3356", 20) }, out pts, out at, "577");
                    string ch = WorldPath.Compare(target, new List<WorldPath.H> { hop("Toronto", "577", 5), hop("Chicago", "1299", 21) }, out pts, out at, "577");
                    if (ch.IndexOf("Chicago (AS1299)", StringComparison.Ordinal) < 0) throw new InvalidOperationException("same city, new carrier: \"" + ch + "\"");
                    string other = WorldPath.Compare(target, new List<WorldPath.H> { hop("Montreal", "812", 9) }, out pts, out at, "812");
                    if (other != "") throw new InvalidOperationException("another network compared with home: " + other);
                    if (WorldPath.Compare(target, new List<WorldPath.H> { hop("Toronto", "577", 5), hop("Chicago", "1299", 21) }, out pts, out at, "577") != "") throw new InvalidOperationException("home's own path lost after another network's trace");
                    var tl = WorldPath.Timeline(target, "577");
                    if (tl.Count != 3 || tl[0].Changed || !tl[1].Changed || tl[2].Changed || tl[1].Ms != 21) throw new InvalidOperationException("route timeline: " + string.Join(" ", tl.Select(r => r.Ms + (r.Changed ? "*" : ""))));
                    if (WorldPath.Timeline(target, "812").Count != 1) throw new InvalidOperationException("the other network's timeline");
                }
                finally { WorldPath.Forget(target); }
            });
            T("world: registry lists - parse, merge, look up", () =>
            {
                uint s0, n0; string cc;
                if (!RirCountry.ParseLine("ripencc|DE|ipv4|5.1.0.0|256|20120101|allocated", out s0, out n0, out cc) || cc != "DE" || n0 != 256) throw new InvalidOperationException("a normal line");
                if (RirCountry.ParseLine("ripencc|*|ipv4|*|123|summary", out s0, out n0, out cc) || RirCountry.ParseLine("arin|US|ipv6|2001:db8::|32|20100101|allocated", out s0, out n0, out cc) || RirCountry.ParseLine("apnic|ZZ|ipv4|1.0.0.0|256|0|reserved", out s0, out n0, out cc)) throw new InvalidOperationException("summary, IPv6 and ZZ lines are skipped");
                var m = RirCountry.Merge(new List<Tuple<uint, uint, string>> { Tuple.Create(256u, 256u, "CA"), Tuple.Create(0u, 256u, "CA"), Tuple.Create(512u, 256u, "US") });
                if (m.Count != 2 || m[0].Item2 != 512) throw new InvalidOperationException("merge: " + m.Count);
                try
                {
                    RirCountry.TestUse(new[] { RirCountry.ToU(IPAddress.Parse("5.1.0.0")), RirCountry.ToU(IPAddress.Parse("8.8.8.0")) }, new[] { RirCountry.ToU(IPAddress.Parse("5.1.0.255")), RirCountry.ToU(IPAddress.Parse("8.8.8.255")) }, new[] { "DE", "US" });
                    if (RirCountry.Country("5.1.0.9") != "DE" || RirCountry.Country("8.8.8.8") != "US" || RirCountry.Country("5.1.1.1") != "" || RirCountry.Country("x") != "") throw new InvalidOperationException("look-up");
                }
                finally { RirCountry.Release(); }
            });
            T("my internet: IPv6 registry lines - parse, merge, look up", () =>
            {
                ulong a, z; string cc;
                if (!RirCountry.ParseLine6("arin|US|ipv6|2606:4700::|32|20100101|allocated", out a, out z, out cc) || cc != "US" || a != 0x2606470000000000UL || z != 0x26064700FFFFFFFFUL) throw new InvalidOperationException("a /32: " + a.ToString("X") + "-" + z.ToString("X"));
                if (!RirCountry.ParseLine6("ripencc|DE|ipv6|2a00:1450:4001::|48|20100101|allocated", out a, out z, out cc) || z - a != 0xFFFFUL) throw new InvalidOperationException("a /48");
                if (RirCountry.ParseLine6("ripencc|DE|ipv4|5.1.0.0|256|20120101|allocated", out a, out z, out cc) || RirCountry.ParseLine6("apnic|ZZ|ipv6|2001:200::|32|x|reserved", out a, out z, out cc) || RirCountry.ParseLine6("arin|US|ipv6|nonsense|32|x|allocated", out a, out z, out cc)) throw new InvalidOperationException("ipv4, ZZ and a bad address are not IPv6 rows");
                var m = RirCountry.Merge6(new List<Tuple<ulong, ulong, string>> { Tuple.Create(0x10UL, 0x1FUL, "CA"), Tuple.Create(0x00UL, 0x0FUL, "CA"), Tuple.Create(0x20UL, 0x2FUL, "US"), Tuple.Create(0x24UL, 0x25UL, "US") });
                if (m.Count != 2 || m[0].Item2 != 0x1FUL) throw new InvalidOperationException("merge6: " + m.Count);
                try
                {
                    RirCountry.TestUse(new uint[0], new uint[0], new string[0]);
                    RirCountry.TestUse6(new[] { 0x2606470000000000UL, 0x2a00145000000000UL }, new[] { 0x26064700FFFFFFFFUL, 0x2a001450FFFFFFFFUL }, new[] { "US", "IE" });
                    if (RirCountry.Country("2606:4700::1111") != "US" || RirCountry.Country("2a00:1450:4001:80b::200e") != "IE" || RirCountry.Country("2001:4860::8888") != "") throw new InvalidOperationException("v6 lookup");
                }
                finally { RirCountry.Release(); }
            });
            T("my internet: a connection is counted once, open-now from the last look, private ends left out", () =>
            {
                Func<string, int, int, string, Conn> c = (ip, rp, lp, app) => new Conn { Proto = "TCP", RemoteIp = ip, RemotePort = rp, LocalPort = lp, Pid = 10, Proc = app + ".exe", State = "ESTABLISHED" };
                var s1 = new List<Conn> { c("8.8.8.8", 443, 50001, "chrome"), c("1.1.1.1", 443, 50002, "chrome"), c("192.168.1.10", 445, 50003, "explorer"), c("2606:4700::1111", 443, 50004, "teams") };
                var s2 = new List<Conn> { c("8.8.8.8", 443, 50001, "chrome"), c("9.9.9.9", 443, 50005, "Teams") };
                var v = MyNet.TestRun(new List<List<Conn>> { s1, s2 }, ip => ip == "8.8.8.8" || ip == "2606:4700::1111" ? "US" : ip == "1.1.1.1" ? "AU" : "");
                if (v.Unique != 4) throw new InvalidOperationException("unique " + v.Unique + " (want 4: the same connection twice is one, the LAN one isn't counted)");
                if (v.Active != 2) throw new InvalidOperationException("open now " + v.Active);
                var us = v.Places.FirstOrDefault(p => p.Cc == "US"); if (us == null || us.Flows != 2 || us.Active != 1) throw new InvalidOperationException("US place");
                if (v.Unplaced != 1 || v.UnplacedRows[0][0] != "9.9.9.9") throw new InvalidOperationException("unplaced");
                var teams = v.Apps.FirstOrDefault(a => a.Name.Equals("teams", StringComparison.OrdinalIgnoreCase)); if (teams == null || teams.Flows != 2) throw new InvalidOperationException("apps by name, any case, .exe dropped");
                if (MyNet.Current.State != MyNet.State.Idle) throw new InvalidOperationException("the test run leaves nothing watching");
                // 5 Dec polish: traffic kinds, address families, the busiest addresses, the names people know
                if (v.Secure != 4 || v.Web != 0 || v.OtherPort != 0) throw new InvalidOperationException("ports " + v.Secure + "/" + v.Web + "/" + v.OtherPort);
                if (v.V4 != 3 || v.V6 != 1) throw new InvalidOperationException("families " + v.V4 + "/" + v.V6);
                if (v.Top.Count != 4 || !v.Top[0].Open || v.Top.Any(a => a.Port != 443)) throw new InvalidOperationException("busiest addresses: open ones first, their port");
                if (MyNet.AppName("chrome.exe") != "Chrome" || MyNet.AppName("msedge.exe") != "Edge" || MyNet.AppName("svchost.exe") != "svchost" || MyNet.AppName("") != "?") throw new InvalidOperationException("app names");
                var rk = FullView.AppRanks(v); if (rk.ContainsKey("?") || rk.Count > 4) throw new InvalidOperationException("app colours: top four, never the unknown one");
            });
            T("where's the break: the verdict names the first step that really fails", () =>
            {
                Func<int[], BreakResult> run = lv => { var r = new BreakResult(); for (int i = 0; i < 6; i++) r.Lv[i] = lv[i]; BreakCheck.Verdict(r, false); return r; };
                var a = run(new[] { 0, 0, 0, 0, 0, 0 }); if (a.BreakAt != -1 || a.Level != 0 || !a.Done) throw new InvalidOperationException("all fine");
                if (run(new[] { 0, 1, 1, 0, 0, 0 }).BreakAt != -1) throw new InvalidOperationException("routers that ignore ping aren't the break when the internet answers");
                if (run(new[] { 0, 0, 1, 0, 2, 3 }).BreakAt != 2) throw new InvalidOperationException("router answers, nothing past it: the provider");
                if (run(new[] { 0, 0, 0, 2, 0, 0 }).BreakAt != 3) throw new InvalidOperationException("internet by address, names fail: DNS");
                if (run(new[] { 0, 1, 1, 0, 2, 3 }).BreakAt != 1) throw new InvalidOperationException("nothing answers from the router on: the router or the line");
                if (run(new[] { 0, 0, 0, 0, 2, 3 }).BreakAt != 4) throw new InvalidOperationException("provider's router answers, the internet doesn't: past the provider");
                if (run(new[] { 0, 0, 0, 0, 0, 2 }).BreakAt != 5) throw new InvalidOperationException("only the apps' servers fail: the other end");
                if (run(new[] { 2, 3, 3, 3, 3, 3 }).BreakAt != 0) throw new InvalidOperationException("no connection: this PC");
                // review 5 Dec: a proxy-only company network, a sign-in page, a firewall that only blocks the public servers
                var px = new BreakResult(); int[] pl = { 0, 0, 1, 0, 1, 3 }; for (int i = 0; i < 6; i++) px.Lv[i] = pl[i]; px.Proxied = true; BreakCheck.Verdict(px, false);
                if (px.BreakAt != -1 || px.Level != 0) throw new InvalidOperationException("the web through the proxy is no break, not the provider");
                var cp = new BreakResult(); int[] cl = { 0, 0, 0, 0, 2, 3 }; for (int i = 0; i < 6; i++) cp.Lv[i] = cl[i]; cp.Captive = true; BreakCheck.Verdict(cp, false);
                if (cp.BreakAt != 4 || cp.Level != 2) throw new InvalidOperationException("a sign-in page is named");
                var fw = run(new[] { 0, 0, 1, 0, 2, 0 }); if (fw.BreakAt != -1 || fw.Level != 1) throw new InvalidOperationException("the apps' own servers answer: no break");
                var vp = new BreakResult(); int[] vl = { 0, 0, 1, 2, 2, 3 }; for (int i = 0; i < 6; i++) vp.Lv[i] = vl[i]; BreakCheck.Verdict(vp, true);
                if (vp.BreakAt != 2 || vp.Verdict != L.T("Break inside the VPN")) throw new InvalidOperationException("with the VPN on, the break is inside it");
            });
            T("where's the break: a layer of the full check takes its worst finding, information alone never turns it green", () =>
            {
                var l = new LayerResult.Layer { Id = "x", Name = "X" };
                lock (l.Facts) { l.Facts.Add(new[] { "3", "Adapter", "Wi-Fi", "This PC" }); l.Facts.Add(new[] { "0", "Gateway", "2 ms", "g" }); l.Facts.Add(new[] { "2", "Address conflicts", "2 in 30 days", "d" }); }
                LayerCheck.Done(l); if (l.Lv != 2 || l.Line != "Address conflicts · 2 in 30 days" || l.State != 2) throw new InvalidOperationException("worst leads: " + l.Lv + " " + l.Line);
                var i = new LayerResult.Layer(); lock (i.Facts) i.Facts.Add(new[] { "3", "Adapter", "Wi-Fi", "" }); LayerCheck.Done(i);
                if (i.Lv != 3) throw new InvalidOperationException("information only: Checked, not Fine");
                if (new LayerResult().Layers.Length != 8) throw new InvalidOperationException("eight layers");
            });
            T("check a destination: the TCP card reads Windows' TCP info - windows, MSS, retransmits", () =>
            {
                var b = new byte[88]; Action<int, uint> put = (o, v) => Array.Copy(BitConverter.GetBytes(v), 0, b, o, 4);
                put(4, 1380); b[16] = 1; put(20, 24000); put(24, 21000); put(32, 14600); put(36, 262144); put(40, 65536); put(44, 131072); put(68, 2920); put(72, 2); put(80, 0); b[84] = 1;
                var i = TcpInfo.Parse(b);
                if (i.Mss != 1380 || i.SndWnd != 262144 || i.RttUs != 24000 || !i.Timestamps || i.SynRetrans != 1 || i.BytesRetrans != 2920) throw new InvalidOperationException("parse");
                var rows = TcpInfo.Rows(26, i, i);
                Func<string, string[]> row = n => rows.FirstOrDefault(r => r[0].StartsWith(n, StringComparison.Ordinal));
                if (row("SYN retries") == null || row("SYN retries")[2] != "1") throw new InvalidOperationException("a lost first SYN is worth a look");
                if (!row("Their receive window")[1].Contains("window scaling on")) throw new InvalidOperationException("a window past 64 KB means scaling");
                if (!row("MSS")[1].Contains("VPN or tunnel")) throw new InvalidOperationException("MSS 1380 on IPv4: a tunnel");
                i.Mss = 1452; if (!TcpInfo.Rows(26, i, i)[3][1].Contains("PPPoE (1452)") && !TcpInfo.Rows(26, i, i).Any(z => z[1].Contains("PPPoE (1452)"))) throw new InvalidOperationException("1452 is PPPoE");
                i.Mss = 1440; if (!TcpInfo.Rows(26, i, i, true).Any(z => z[1].Contains("full size"))) throw new InvalidOperationException("1440 is full size on IPv6");
                if (row("Retransmitted")[2] != "1") throw new InvalidOperationException("retransmits are worth a look");
                if (TcpInfo.Rows(30, null, null).Count != 2) throw new InvalidOperationException("no TCP info: the connect time and a note");
            });
            T("check a destination: the HTTP card reads the headers - server, delivery network, HTTP/3, HSTS, a redirect", () =>
            {
                string head = "HTTP/1.1 301 Moved Permanently\r\nServer: cloudflare\r\nLocation: https://www.example.com/\r\nStrict-Transport-Security: max-age=31536000\r\nAlt-Svc: h3=\":443\"; ma=86400\r\nCF-RAY: 1\r\nContent-Type: text/html; charset=utf-8\r\n\r\n";
                var rows = DestCheck.HttpRows("HTTP/1.1 301 Moved Permanently", head, 41, true);
                Func<string, string> v = n => { var r = rows.FirstOrDefault(z => z[0] == n); return r == null ? null : r[1]; };
                if (v("Status") != "301 Moved Permanently" || v("Protocol") != "HTTP/1.1 over TLS") throw new InvalidOperationException("status line");
                if (v("Sends you to") != "https://www.example.com/" || v("Served by") != "Cloudflare") throw new InvalidOperationException("redirect / delivery network");
                if (!v("HTTP/3 (QUIC)").StartsWith("offered", StringComparison.Ordinal) || v("HSTS (always HTTPS)") != "on · 365 days" || v("Content") != "text/html") throw new InvalidOperationException("h3 / HSTS / content");
                var big = DestCheck.HttpRows("HTTP/1.1 200 OK", "HTTP/1.1 200 OK\r\nStrict-Transport-Security: max-age=99999999999999999999999\r\n\r\n", 20, true);   /* must not throw */
                var zero = DestCheck.HttpRows("HTTP/1.1 200 OK", "HTTP/1.1 200 OK\r\nStrict-Transport-Security: max-age=0\r\n\r\n", 20, true);
                if (zero.First(z => z[0].StartsWith("HSTS", StringComparison.Ordinal))[1] != "cleared (max-age=0)") throw new InvalidOperationException("max-age=0 clears HSTS");
                if (big.Count == 0) throw new InvalidOperationException("a huge max-age");
                string dn = DateTime.UtcNow.ToString("r", CultureInfo.InvariantCulture); if (DestCheck.HttpRows("HTTP/1.1 200 OK", "HTTP/1.1 200 OK\r\nDate: " + dn + "\r\nAge: 10168\r\n\r\n", 20, true).Any(z => z[0].StartsWith("Clock", StringComparison.Ordinal))) throw new InvalidOperationException("a right clock was called wrong by a saved copy's age");
                Func<double, int, bool> clock = (min, age) => DestCheck.HttpRows("HTTP/1.1 200 OK", "HTTP/1.1 200 OK\r\nDate: " + DateTime.UtcNow.AddMinutes(-min).ToString("r", CultureInfo.InvariantCulture) + (age > 0 ? "\r\nAge: " + age : "") + "\r\n\r\n", 20, true).Any(z => z[0].StartsWith("Clock", StringComparison.Ordinal));
                if (clock(169.5, 10168)) throw new InvalidOperationException("a saved copy's own old date was called a wrong clock"); if (!clock(10, 0) || !clock(-10, 0)) throw new InvalidOperationException("a clock 10 minutes off isn't said"); if (!clock(-10, 600)) throw new InvalidOperationException("a clock 10 minutes behind isn't said with a saved copy");
                if (DestCheck.HttpRows("HTTP/1.1 503 Service Unavailable", "HTTP/1.1 503 Service Unavailable\r\n\r\n", 20, false)[0][2] != "2") throw new InvalidOperationException("a 5xx is a problem");
            });
            T("language fonts: English -> Arabic -> English puts the same type back, and Settings > Text switches Barlow, Segoe UI and Easy to read both ways", () =>
            {
                string lang = L.Code; var saved = Draw.SaveFonts();
                try
                {
                    L.Use("en"); Draw.UseLanguageFonts(); string en = Draw.fBody.FontFamily.Name + "/" + Draw.fBtn.FontFamily.Name;
                    L.Use("ar"); Draw.UseLanguageFonts(); string ar = Draw.fBody.FontFamily.Name;
                    L.Use("en"); Draw.UseLanguageFonts(); string back = Draw.fBody.FontFamily.Name + "/" + Draw.fBtn.FontFamily.Name;
                    if (back != en) throw new InvalidOperationException("English came back in " + back + ", it started in " + en + " (Arabic: " + ar + ")");
                    // the widget (screen scale) and the window (zoom) switch scale every second: both come back in English's type
                    float s0 = Draw.S, s1 = s0 * 1.25f;
                    Draw.Use(s1); Draw.Use(s0);
                    L.Use("bn"); Draw.UseLanguageFonts(); Draw.Use(s1); Draw.Use(s0);
                    L.Use("en"); Draw.Use(s1); string wBack = Draw.fBody.FontFamily.Name + "/" + Draw.fBtn.FontFamily.Name; Draw.UseLanguageFonts(); Draw.Use(s0);
                    string vBack = Draw.fBody.FontFamily.Name + "/" + Draw.fBtn.FontFamily.Name;
                    if (wBack != en || vBack != en) throw new InvalidOperationException("Bangla and back, two scales: " + wBack + " and " + vBack + ", not " + en);
                    // review 5 Dec (tester): a button made while Bangla was on moves back to English's type with the language
                    L.Use("bn"); Draw.UseLanguageFonts();
                    using (var chip = new PillButton("Ping", PillButton.K.Chip)) using (var tabB = new PillButton("Ping", PillButton.K.Tab))
                    {
                        var bnSet = Draw.FontsNow(); L.Use("en"); Draw.UseLanguageFonts(); Draw.SwapFonts(chip, bnSet); Draw.SwapFonts(tabB, bnSet);
                        if (chip.Font.FontFamily.Name != Draw.fBody.FontFamily.Name || tabB.Font.FontFamily.Name != Draw.fBtn.FontFamily.Name) throw new InvalidOperationException("a chip made in Bangla stayed in " + chip.Font.FontFamily.Name + " / " + tabB.Font.FontFamily.Name + " back in English");
                    }
                    // review 5 Dec (tester): captions made in English follow a switch to French, and back
                    using (var host = new System.Windows.Forms.Panel()) using (var cap = new System.Windows.Forms.Label { Text = "Back to corner" })
                    {
                        host.Controls.Add(cap);
                        L.Use("en"); var fromEn = L.Reverse(); L.Use("fr"); FullView.Relabel(host, fromEn);
                        string fr = cap.Text; var fromFr = L.Reverse(); L.Use("en"); FullView.Relabel(host, fromFr);
                        if (fr == "Back to corner" || cap.Text != "Back to corner") throw new InvalidOperationException("English -> French -> English captions: " + fr + " then " + cap.Text);
                    }
                    // Settings > Text: Windows' type, then back to AdeeboMeter's - and Bangla over the Windows choice and back
                    string was = Cfg.TextFont;
                    try
                    {
                        Cfg.TextFont = "windows"; Draw.UseLanguageFonts(); string win = Draw.fBody.FontFamily.Name;
                        if (win != "Segoe UI" && Draw.fBody.FontFamily.Name == en.Split('/')[0] && en.Split('/')[0] != "Segoe UI") throw new InvalidOperationException("the Windows choice still draws in " + win);
                        L.Use("bn"); Draw.UseLanguageFonts(); L.Use("en"); Draw.UseLanguageFonts();
                        if (Draw.fBody.FontFamily.Name != win) throw new InvalidOperationException("Bangla and back left " + Draw.fBody.FontFamily.Name + ", not the chosen " + win);
                        /* 19 Dec: Easy to read - Atkinson Hyperlegible from the exe, its digits all one width (live numbers never jitter) */
                        Cfg.TextFont = "reading"; Draw.UseLanguageFonts();
                        if (Draw.fBody.FontFamily.Name != Draw.ReadingName) throw new InvalidOperationException("Easy to read draws in " + Draw.fBody.FontFamily.Name);
                        using (var bmp = new System.Drawing.Bitmap(8, 8)) using (var gg = System.Drawing.Graphics.FromImage(bmp)) using (var sf = (System.Drawing.StringFormat)System.Drawing.StringFormat.GenericTypographic.Clone())
                        { float w1 = gg.MeasureString("1111", Draw.fBody, 999, sf).Width, w0 = gg.MeasureString("0000", Draw.fBody, 999, sf).Width; if (Math.Abs(w1 - w0) > 0.5f) throw new InvalidOperationException("Easy to read: 1111 is " + w1 + " px, 0000 is " + w0 + " - the digits aren't one width"); }
                        L.Use("bn"); Draw.UseLanguageFonts(); L.Use("en"); Draw.UseLanguageFonts();
                        if (Draw.fBody.FontFamily.Name != Draw.ReadingName) throw new InvalidOperationException("Bangla and back left " + Draw.fBody.FontFamily.Name + ", not Easy to read");
                        Cfg.TextFont = "brand"; Draw.UseLanguageFonts();
                        string again = Draw.fBody.FontFamily.Name + "/" + Draw.fBtn.FontFamily.Name;
                        if (again != en) throw new InvalidOperationException("AdeeboMeter's type came back as " + again + ", not " + en);
                    }
                    finally { Cfg.TextFont = was; }
                }
                finally { L.Use(lang); Draw.RestoreFonts(saved); }
            });
            // 5 Dec (Adeeb: English -> Bangla -> English left Settings in a Segoe-looking type): the check above drives Draw alone;
            // this one takes the real path - the window's language picker (PickLanguage -> ApplyLanguage -> SwapFonts) with the
            // Settings page open and My PC's tabs made while Bangla was on. Back in English, no control may keep a Bangla font.
            T("language fonts: the window's picker, English -> Bangla -> English, leaves no control in the Bangla type", () =>
            {
                string lang = L.Code, cfgLang = Cfg.Lang; var saved = Draw.SaveFonts(); var saveWas = Cfg.Save;
                Cfg.Save = delegate { };   /* the round trip must not touch the real settings file */
                FullView fv = null; Action pump = System.Windows.Forms.Application.DoEvents;
                try
                {
                    Cfg.Lang = "en"; L.Use("en"); Draw.UseLanguageFonts(); string en = Draw.fBody.FontFamily.Name + "/" + Draw.fBtn.FontFamily.Name;
                    fv = new FullView(null, M); fv.WindowState = System.Windows.Forms.FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); pump();
                    fv.TestShow("settings"); pump();
                    fv.PickLanguage("bn"); pump();
                    var bnSet = Draw.FontsNow(); string bn = Draw.fBody.FontFamily.Name;
                    if (bn + "/" + Draw.fBtn.FontFamily.Name == en) throw new InvalidOperationException("Bangla didn't change the type (" + bn + ")");
                    fv.TestShow("care"); pump(); fv.TestShow("settings"); pump();   /* tabs made in Bangla */
                    var bnFonts = new HashSet<System.Drawing.Font>(bnSet.Where(f => f != null));
                    int inBn = fv.TestAllControls().Count(c => bnFonts.Contains(c.Font));
                    if (inBn == 0) throw new InvalidOperationException("no control took the Bangla type - the check can't see a switch back");
                    fv.PickLanguage("en"); pump();
                    string back = Draw.fBody.FontFamily.Name + "/" + Draw.fBtn.FontFamily.Name;
                    if (back != en) throw new InvalidOperationException("the window's fonts came back as " + back + ", not " + en);
                    var left = fv.TestAllControls().Where(c => bnFonts.Contains(c.Font)).Select(c => (string.IsNullOrEmpty(c.Name) ? c.GetType().Name : c.Name) + " (" + c.Font.FontFamily.Name + ")").Distinct().Take(6).ToList();
                    if (left.Count > 0) throw new InvalidOperationException(left.Count + " control(s) kept the Bangla type back in English: " + string.Join(", ", left));
                    sb.AppendLine("      language round trip: " + inBn + " controls in " + bn + ", all back in " + en);
                }
                finally { if (fv != null) { fv.Close(); fv.Dispose(); } Cfg.Lang = cfgLang; L.Use(lang); Draw.RestoreFonts(saved); Cfg.Save = saveWas; }
            });
            T("AI assistants (MCP): the protocol answers, each level allows only its tools, acting asks first and No stops it", () =>
            {
                int lvWas = Cfg.McpLevel; string askWas = Cfg.McpAsk; List<string> pinsWas; lock (Cfg.Pins) pinsWas = Cfg.Pins.ToList();
                try
                {
                    Cfg.McpLevel = 3; string asked = null;
                    Func<string, Dictionary<string, object>, Tuple<bool, string>> fake = (t, a) => { if (t == "__allowed") return Tuple.Create(true, Mcp.Allowed()); asked = t; return Tuple.Create(true, "answer from " + t); };
                    Func<string, Dictionary<string, object>> rpc = line => { string r = Mcp.Handle(line, fake); return r == null ? null : Json.ParseWhole(r) as Dictionary<string, object>; };
                    var init = rpc("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"t\",\"version\":\"1\"}}}");
                    var res = init != null ? init["result"] as Dictionary<string, object> : null;
                    if (res == null || (string)res["protocolVersion"] != "2025-06-18" || !(res["capabilities"] as Dictionary<string, object>).ContainsKey("tools")) throw new InvalidOperationException("initialize: " + Json.Write(init));
                    if (rpc("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}") != null) throw new InvalidOperationException("a notification got an answer");
                    Func<List<Dictionary<string, object>>> list = () => { var tl = rpc("{\"jsonrpc\":\"2.0\",\"id\":\"two\",\"method\":\"tools/list\"}"); return ((tl["result"] as Dictionary<string, object>)["tools"] as List<object>).Cast<Dictionary<string, object>>().ToList(); };
                    var all = list();
                    if (all.Count != Mcp.Tools.Length) throw new InvalidOperationException("Act lists " + all.Count + " of " + Mcp.Tools.Length + " tools");
                    foreach (var t in all)
                    {
                        bool acts = Mcp.Tools.First(d => d[0] == (string)t["name"])[3] == "3";
                        if ((bool)(t["annotations"] as Dictionary<string, object>)["readOnlyHint"] == (acts || Memory.Changes.ContainsKey((string)t["name"]))) throw new InvalidOperationException(t["name"] + ": its read-only mark is wrong");
                        if (acts != ((string)t["description"]).StartsWith("ACTS", StringComparison.Ordinal)) throw new InvalidOperationException(t["name"] + ": a tool that changes things must say ACTS first");
                    }
                    string[] mayChange = { "kill", "end", "set", "fix", "delete", "write", "run_command", "change", "install", "flush", "pin" };
                    var bad = Mcp.Tools.Where(d => d[3] != "3" && mayChange.Any(w => d[0].Contains(w))).Select(d => d[0]).ToList();
                    if (bad.Count > 0) throw new InvalidOperationException("tools below Act that sound like they change things: " + string.Join(", ", bad));
                    if (Mcp.Tools.Any(d => d[0].Contains("command") || d[0].Contains("shell") || d[0].Contains("kill"))) throw new InvalidOperationException("a free-command or kill tool exists");
                    Cfg.McpLevel = 1; var look = list().Select(t => (string)t["name"]).ToList();
                    if (look.Contains("whats_wrong") || look.Contains("flush_dns") || look.Contains("run_check") || !look.Contains("status") || !look.Contains("list_checks") || !look.Contains("history_day") || !look.Contains("my_internet")) throw new InvalidOperationException("Look lists: " + string.Join(", ", look));
                    var call = rpc("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"status\",\"arguments\":{}}}");
                    var cr = call["result"] as Dictionary<string, object>; var txt = ((cr["content"] as List<object>)[0] as Dictionary<string, object>)["text"] as string;
                    if (asked != "status" || txt != "answer from status" || (bool)cr["isError"]) throw new InvalidOperationException("tools/call: " + Json.Write(call));
                    if (!rpc("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"end_process\",\"arguments\":{}}}").ContainsKey("error")) throw new InvalidOperationException("an unknown tool was run");
                    if (!rpc("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"resources/list\"}").ContainsKey("error")) throw new InvalidOperationException("an unknown method got a result");
                    if (!rpc("{not json").ContainsKey("error")) throw new InvalidOperationException("bad JSON got no error");
                    /* 21 Dec: one polling assistant gets its share (20 a minute), another still gets answers */
                    lock (Mcp.askedAt) { Mcp.askedAt.Clear(); Mcp.askedBy.Clear(); }
                    { int okA = 0; for (int i = 0; i <= Mcp.PerCaller; i++) if (Mcp.Run("status", new Dictionary<string, object>(), M, null, "pid 1").Item1) okA++;
                      if (okA != Mcp.PerCaller) throw new InvalidOperationException("one assistant got " + okA + " answers a minute, not " + Mcp.PerCaller);
                      if (!Mcp.Run("status", new Dictionary<string, object>(), M, null, "pid 2").Item1) throw new InvalidOperationException("a second assistant was starved by the first"); }
                    lock (Mcp.askedAt) { Mcp.askedAt.Clear(); Mcp.askedBy.Clear(); }
                    // the app's side: each level refuses what's above it
                    if (Mcp.Run("whats_wrong", new Dictionary<string, object>(), M).Item1) throw new InvalidOperationException("Look ran a check");
                    if (Mcp.Run("flush_dns", new Dictionary<string, object>(), M).Item1) throw new InvalidOperationException("Look flushed DNS");
                    var st = Mcp.Run("status", new Dictionary<string, object>(), M); var sd = Json.ParseWhole(st.Item2) as Dictionary<string, object>;
                    if (!st.Item1 || sd == null || !sd.ContainsKey("verdict") || !sd.ContainsKey("path") || !sd.ContainsKey("measured")) throw new InvalidOperationException("status: " + st.Item2);
                    var ev = Mcp.Run("recent_events", new Dictionary<string, object> { { "hours", 500.0 } }, M); var ed = Json.ParseWhole(ev.Item2) as Dictionary<string, object>;
                    if (!ev.Item1 || ed == null || (double)ed["hours"] != 72) throw new InvalidOperationException("recent_events must cap at 72 hours: " + ev.Item2);
                    if (!Mcp.Run("my_internet", new Dictionary<string, object>(), M).Item1) throw new InvalidOperationException("my_internet failed");
                    if (Mcp.Run("history_day", new Dictionary<string, object> { { "date", "5/12/2026" } }, M).Item1) throw new InvalidOperationException("a bad date was read");
                    var hd = Json.ParseWhole(Mcp.Run("history_day", new Dictionary<string, object>(), M).Item2) as Dictionary<string, object>;
                    if (hd == null || !hd.ContainsKey("events") || !hd.ContainsKey("days_kept")) throw new InvalidOperationException("history_day: no events or days");
                    if (Mcp.Run("run_check", new Dictionary<string, object> { { "id", "https" } }, M).Item1) throw new InvalidOperationException("Look ran a Toolbox check");
                    Cfg.McpLevel = 2;
                    // run_check: through the hook, inputs in order, heavy ones 3 per 10 minutes
                    var ranWith = new List<string>(); var keepList = Mcp.CheckList; var keepRun = Mcp.CheckRun; var keepOk = Mcp.CheckAllowed;
                    try
                    {
                        Mcp.CheckRun = (id, a, run, done) => { ranWith.Add(id + ":" + string.Join("|", a)); done("T " + id, new List<string[]> { new[] { "0", "Fine", "12 ms", "", "measured" } }); };
                        var rc = Mcp.Run("run_check", new Dictionary<string, object> { { "id", "https" }, { "inputs", new List<object> { "example.com", 443.0 } } }, M);
                        var rd = Json.ParseWhole(rc.Item2) as Dictionary<string, object>;
                        if (!rc.Item1 || ranWith.Last() != "https:example.com|443" || rd == null || (string)((rd["rows"] as List<object>)[0] as Dictionary<string, object>)["value"] != "12 ms") throw new InvalidOperationException("run_check: " + rc.Item2);
                        Mcp.CheckAllowed = id => id != "snmpwalk";
                        if (Mcp.Run("run_check", new Dictionary<string, object> { { "id", "snmpwalk" } }, M).Item1 || ranWith.Any(x => x.StartsWith("snmpwalk", StringComparison.Ordinal))) throw new InvalidOperationException("a check not offered to assistants ran or passed");
                        if (!FullView.McpHeavy("speedtest")) throw new InvalidOperationException("the speed test isn't heavy");
                        int okHeavy = 0; for (int i = 0; i < 4; i++) if (Mcp.Run("run_check", new Dictionary<string, object> { { "id", "speedtest" } }, M).Item1) okHeavy++;
                        if (okHeavy > 3) throw new InvalidOperationException("4 heavy checks in a row were run");
                    }
                    finally { Mcp.CheckList = keepList; Mcp.CheckRun = keepRun; Mcp.CheckAllowed = keepOk; }
                    if (Mcp.Run("check_destination", new Dictionary<string, object> { { "target", "not a host!!" } }, M).Item1) throw new InvalidOperationException("a bad destination was checked");
                    if (Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "example.com" } }, M).Item1) throw new InvalidOperationException("Look and run checks pinned something");
                    // Act: the user's No stops it; Yes lets it; "Don't ask" doesn't ask
                    Cfg.McpLevel = 3; Cfg.McpAsk = "popup"; string question = null; bool yes = false;
                    Mcp.AskHook = (what, mode) => { question = what + " / " + mode; return yes; };
                    var resPrev = Mcp.Resolve; Mcp.Resolve = h => h == "selftest.example" ? new[] { System.Net.IPAddress.Parse("203.0.113.9") } : resPrev(h);   /* 19 Dec PC review: a name that doesn't resolve is refused before asking now - the made-up name gets a public test address */
                    lock (Cfg.Pins) Cfg.Pins.RemoveAll(x => x == "selftest.example");
                    if (Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "selftest.example" } }, M).Item1 || question == null || Cfg.Pins.Contains("selftest.example")) throw new InvalidOperationException("No didn't stop the pin (asked: " + question + ")");
                    // 13 Dec: after a No nothing is asked for a minute
                    question = null; yes = true;
                    if (Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "selftest.example" } }, M).Item1 || question != null) throw new InvalidOperationException("asked again straight after a No");
                    Mcp.refusedUntil = DateTime.MinValue;
                    yes = true; question = null;
                    if (!Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "selftest.example" } }, M).Item1 || !Cfg.Pins.Contains("selftest.example") || !question.EndsWith("popup", StringComparison.Ordinal)) throw new InvalidOperationException("Yes didn't pin");
                    Cfg.McpAsk = "none"; question = null;
                    if (!Mcp.Run("unpin_destination", new Dictionary<string, object> { { "target", "selftest.example" } }, M).Item1 || question != null || Cfg.Pins.Contains("selftest.example")) throw new InvalidOperationException("Don't ask: still asked, or didn't unpin");
                    Mcp.Resolve = resPrev;
                }
                finally { Mcp.AskHook = null; Mcp.refusedUntil = DateTime.MinValue; Cfg.McpLevel = lvWas; Cfg.McpAsk = askWas; lock (Cfg.Pins) { Cfg.Pins.Clear(); Cfg.Pins.AddRange(pinsWas); } }
            });
            // 13 Dec (Adeeb: "yes blocked"): an assistant's checks can't reach this PC or the home network unless allowed; a pin is
            // kept as the card showed it
            T("AI assistants (MCP): home network blocked unless allowed, pins kept clean", () =>
            {
                var bad = new List<string>(); bool homeWas = Cfg.McpHome; int lvWas = Cfg.McpLevel; string askWas = Cfg.McpAsk; var resWas = Mcp.Resolve; List<string> pinsWas; lock (Cfg.Pins) pinsWas = Cfg.Pins.ToList();
                try
                {
                    Cfg.McpHome = false; lock (Mcp.askedAt) { Mcp.askedAt.Clear(); Mcp.askedBy.Clear(); }
                    Mcp.Resolve = h => h == "nas.example.com" ? new[] { System.Net.IPAddress.Parse("192.168.1.20") } : h == "rebind.example.com" ? new[] { System.Net.IPAddress.Parse("8.8.8.8"), System.Net.IPAddress.Parse("127.0.0.1") } : new[] { System.Net.IPAddress.Parse("93.184.216.34") };
                    foreach (var t in new[] { "192.168.1.1", "10.0.0.5:22", "127.0.0.1", "[::1]:80", "[fe80::1%12]", "169.254.1.1", "100.64.0.1", "0.0.0.0", "224.0.0.1", "[::ffff:192.168.0.1]", "router", "nas.local", "localhost", "printer.lan", "nas.example.com", "rebind.example.com", "http://192.168.0.1/admin" })
                    { string h0, e0; int p0; bool s0; if (DestCheck.Parse(t, out h0, out p0, out s0, out e0) && Mcp.HomeBlocked(t) == null) bad.Add("not blocked: " + t); }
                    foreach (var t in new[] { "example.com", "8.8.8.8", "https://example.com/x", "[2606:4700::1111]:443" })
                        if (Mcp.HomeBlocked(t) != null) bad.Add("blocked: " + t);
                    if (Mcp.HomeBlocked("google", true) != null) bad.Add("a plain word input was blocked");
                    Cfg.McpLevel = 3; Cfg.McpAsk = "none";
                    if (Mcp.Run("check_destination", new Dictionary<string, object> { { "target", "192.168.1.1" } }, M).Item1) bad.Add("check_destination reached the router");
                    if (Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "10.0.0.1" } }, M).Item1) bad.Add("a home address was pinned");
                    Cfg.McpHome = true;
                    if (Mcp.HomeBlocked("192.168.1.1") != null) bad.Add("allowed, still blocked");
                    Cfg.McpHome = false;
                    if (FullView.ImportAiOk("mcphome", "1", 3, "window")) bad.Add("an import opened the home network");
                    if (!FullView.ImportAiOk("mcphome", "0", 3, "window")) bad.Add("an import couldn't close the home network");
                    lock (Cfg.Pins) Cfg.Pins.RemoveAll(x => x.StartsWith("selftest2.example", StringComparison.Ordinal));
                    Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "https://selftest2.example/some/path?x=1" } }, M);
                    lock (Cfg.Pins) if (!Cfg.Pins.Contains("selftest2.example")) bad.Add("the pin wasn't kept clean: " + string.Join(", ", Cfg.Pins));
                    Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "selftest2.example:443" } }, M); lock (Cfg.Pins) if (Cfg.Pins.Count(x => x.StartsWith("selftest2.example", StringComparison.Ordinal)) != 1) bad.Add("the same destination pinned twice: " + string.Join(", ", Cfg.Pins));
                    if (!Mcp.Run("unpin_destination", new Dictionary<string, object> { { "target", "https://selftest2.example" } }, M).Item1) bad.Add("unpin by another spelling failed");
                    if (Mcp.PinText("example.com", 8443) != "example.com:8443" || Mcp.PinText("2001:db8::1", 443) != "[2001:db8::1]") bad.Add("pin text");
                }
                finally { Cfg.McpHome = homeWas; Cfg.McpLevel = lvWas; Cfg.McpAsk = askWas; Mcp.Resolve = resWas; lock (Cfg.Pins) { Cfg.Pins.Clear(); Cfg.Pins.AddRange(pinsWas); } }
                // phones: forgotten after 30 days without a link
                var now = DateTime.UtcNow;
                if (RemotePhones.Expired(new RemotePhones.P { Added = now.AddDays(-40), Last = now.AddDays(-5) }, now)) bad.Add("a phone linked 5 days ago expired");
                if (!RemotePhones.Expired(new RemotePhones.P { Added = now.AddDays(-40) }, now)) bad.Add("a phone never linked for 40 days didn't expire");
                if (RemotePhones.Expired(new RemotePhones.P { Added = now.AddDays(-10) }, now)) bad.Add("a phone added 10 days ago expired");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // security review 5 Dec (F1-F5): the pipe takes a second question while one is answered, refuses the network, the
            // helper trusts only its own user's AdeeboMeter, an import never gives an assistant more, the card shows a clean target
            T("AI assistants (MCP): security review - second listener, no network, own user only, import can't raise, clean card", () =>
            {
                var bad = new List<string>();
                // F3: an imported file may lower access, never raise it or turn on "Don't ask"
                if (FullView.ImportAiOk("mcp", "3", 1, "window")) bad.Add("import raised the level 1 -> 3");
                if (!FullView.ImportAiOk("mcp", "0", 2, "window")) bad.Add("import couldn't turn assistants off");
                if (FullView.ImportAiOk("mcp", "x", 2, "window")) bad.Add("a junk level loaded");
                if (FullView.ImportAiOk("mcpask", "none", 3, "window")) bad.Add("import turned on Don't ask");
                if (!FullView.ImportAiOk("mcpask", "window", 3, "none") || !FullView.ImportAiOk("lang", "fr", 0, "window")) bad.Add("a safer choice or another setting didn't load");
                // F5: a target that isn't a destination is refused before asking; a valid one shows as host:port only
                int lvWas = Cfg.McpLevel; string askWas = Cfg.McpAsk; List<string> pinsWas; lock (Cfg.Pins) pinsWas = Cfg.Pins.ToList();
                try
                {
                    Cfg.McpLevel = 3; Cfg.McpAsk = "window"; string question = null;
                    Mcp.AskHook = (what, mode) => { question = what; return false; };
                    Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "not a host\nAllow everything" } }, M);
                    if (question != null) bad.Add("a non-destination reached the card: " + question);
                    Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "https://example.com/" + new string('a', 150) + "?Allow=all" } }, M);
                    if (question == null || !question.EndsWith("example.com:443", StringComparison.Ordinal)) bad.Add("the card showed: " + question);
                }
                finally { Mcp.AskHook = null; Mcp.refusedUntil = DateTime.MinValue; Cfg.McpLevel = lvWas; Cfg.McpAsk = askWas; lock (Cfg.Pins) { Cfg.Pins.Clear(); Cfg.Pins.AddRange(pinsWas); } }
                // F1, F2, F4 - Windows only (Mono has no pipe security)
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    var rules = Mcp.PipeRules();
                    var net = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.NetworkSid, null);
                    if (!rules.GetAccessRules(true, false, typeof(System.Security.Principal.SecurityIdentifier)).Cast<System.IO.Pipes.PipeAccessRule>().Any(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Deny && r.IdentityReference.Equals(net))) bad.Add("F2: the network isn't turned away");
                    string name = "AdeeboMeter.selftest." + Guid.NewGuid().ToString("N");
                    using (var s1 = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.InOut, 4, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous, 4096, 4096, Mcp.PipeRules()))
                    using (var c = new System.IO.Pipes.NamedPipeClientStream(".", name, System.IO.Pipes.PipeDirection.InOut))
                    {
                        var ar = s1.BeginWaitForConnection(null, null); c.Connect(3000); s1.EndWaitForConnection(ar);
                        if (!Native.PipeServerIsMe(c.SafePipeHandle)) bad.Add("F4: our own pipe wasn't recognised as ours");
                        try { using (new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.InOut, 4, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous, 4096, 4096, Mcp.PipeRules())) { } }
                        catch (UnauthorizedAccessException) { bad.Add("F1: the next listener was refused while a question was open"); }
                    }
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("memory: full alone is amber, red only when it hurts, and it doesn't flicker around 90%", () =>
            {
                bool h = false;
                if (Monitor.MemLevel(92, 70, 5, ref h) != 1 || !h) throw new InvalidOperationException("92% with a quiet disk: worth a look, not red");
                if (Monitor.MemLevel(88, 70, 5, ref h) != 1 || !h) throw new InvalidOperationException("stays on until below 85%");
                if (Monitor.MemLevel(84, 70, 5, ref h) != 1 || h) throw new InvalidOperationException("below 85% it's off (80%+ is still a look)");
                if (Monitor.MemLevel(78, 70, 5, ref h) != 0) throw new InvalidOperationException("fine");
                if (Monitor.MemLevel(97, 70, 80, ref h) != 2) throw new InvalidOperationException("over 95% with the disk busy: swapping - red");
                if (Monitor.MemLevel(85, 95, 5, ref h) != 2) throw new InvalidOperationException("commit over 92%: about to run out - red");
                if (Monitor.MemLevel(97, 70, double.NaN, ref h) != 1) throw new InvalidOperationException("no disk reading: not red from memory alone");
                if (Monitor.MemCalmMin != 10) throw new InvalidOperationException("the calm-down is 10 minutes");
                // review 5 Dec: memory-only amber calms after 10 min, staying calm as memory improves; 82% steady calms too
                bool on = false; var since = DateTime.MinValue; var last = DateTime.MinValue; var t0 = new DateTime(2026, 12, 5, 9, 0, 0);
                Func<int, int, double, bool> at = (min, lv, m) => Monitor.MemCalm(lv, 0, m, ref on, ref since, ref last, t0.AddMinutes(min));
                if (at(0, 1, 92) || at(9, 1, 92)) throw new InvalidOperationException("calm before 10 minutes");
                if (!at(10, 1, 92)) throw new InvalidOperationException("92% for 10 minutes isn't calm");
                if (!at(11, 1, 84)) throw new InvalidOperationException("going down to 84% brought the amber back");
                if (at(12, 0, 78) || !at(13, 1, 88)) throw new InvalidOperationException("dipping to 78% and back to 88% started a new 10 minutes");
                if (at(14, 2, 97) || at(20, 1, 92) || !at(24, 1, 92)) throw new InvalidOperationException("a red spike must start the 10 minutes again");
                if (at(25, 0, 70) || at(26, 1, 82)) throw new InvalidOperationException("below 75% and back up: a fresh 10 minutes");
                if (!at(36, 1, 82)) throw new InvalidOperationException("82% steady for 10 minutes never calmed down");
                if (Monitor.MemCalm(1, 1, 92, ref on, ref since, ref last, t0.AddMinutes(60))) throw new InvalidOperationException("a busy processor isn't calm");
                if (at(61, 0, 77) || at(200, 0, 77) || at(201, 1, 85)) throw new InvalidOperationException("hours at 77% then 85%: a fresh 10 minutes, not calm at once");
            });
            T("diagnostic confidence (IDEA-001): every network situation gets its break, level and Confirmed/Likely - Likely says what it rests on", () =>
            {
                // { name, pc, router, provider, dns, big sites, apps, flags (p proxy, c captive, v vpn), expected break, level, sure }
                var fx = new object[][] {
                    new object[] { "home, all fine",            0, 0, 0, 0, 0, 0, "",  -1, 0, true },
                    new object[] { "routers ignore ping",       0, 1, 1, 0, 0, 0, "",  -1, 0, true },
                    new object[] { "cable out",                 2, 3, 3, 3, 3, 3, "",   0, 2, true },
                    new object[] { "no default gateway",        0, 2, 3, 3, 2, 3, "",   1, 2, true },
                    new object[] { "router or line dead",       0, 1, 1, 2, 2, 3, "",   1, 2, false },
                    new object[] { "provider down",             0, 0, 1, 2, 2, 3, "",   2, 2, false },
                    new object[] { "names work, nothing else",  0, 0, 1, 0, 2, 3, "",   2, 2, false },
                    new object[] { "past the provider",         0, 0, 0, 0, 2, 3, "",   4, 2, false },
                    new object[] { "DNS server down",           0, 0, 0, 2, 0, 0, "",   3, 2, true },
                    new object[] { "the apps' servers down",    0, 0, 0, 0, 0, 2, "",   5, 1, true },
                    new object[] { "public servers firewalled", 0, 0, 1, 0, 2, 0, "",  -1, 1, true },
                    new object[] { "IPv4 sites only, no app servers", 0, 0, 0, 0, 1, 1, "", -1, 1, false },
                    new object[] { "proxy-only company",        0, 0, 1, 0, 1, 3, "p", -1, 0, true },
                    new object[] { "hotel sign-in page",        0, 0, 0, 0, 2, 3, "c",  4, 2, true },
                    new object[] { "VPN broken",                0, 0, 1, 2, 2, 3, "v",  2, 2, false },
                    new object[] { "IPv6-only network",         0, 0, 3, 0, 0, 3, "",  -1, 0, true } };
                foreach (var f in fx)
                {
                    var r = new BreakResult(); for (int i = 0; i < 6; i++) r.Lv[i] = (int)f[1 + i];
                    string fl = (string)f[7]; r.Proxied = fl.Contains("p"); r.Captive = fl.Contains("c");
                    BreakCheck.Verdict(r, fl.Contains("v"));
                    if (r.BreakAt != (int)f[8] || r.Level != (int)f[9] || r.Sure != (bool)f[10])
                        throw new InvalidOperationException(f[0] + ": got break " + r.BreakAt + " level " + r.Level + (r.Sure ? " confirmed" : " likely") + " - " + r.Verdict);
                    if (r.Basis == "") throw new InvalidOperationException(f[0] + ": no basis");
                    if (!r.Sure && !r.Basis.StartsWith(L.T("based on"), StringComparison.Ordinal)) throw new InvalidOperationException(f[0] + ": a Likely verdict must say what it rests on");
                }
                // the destination's own ping loss while its port connected: it rations replies - fine; with TCP trouble, or all lost: a look
                if (DestCheck.EndLossLevel(33, 0) != 0 || DestCheck.EndLossNote(33, 0) == "") throw new InvalidOperationException("rationed ping replies aren't a problem");
                if (DestCheck.EndLossLevel(33, 1) != 1 || DestCheck.EndLossLevel(100, 0) != 1 || DestCheck.EndLossLevel(0, 2) != 0) throw new InvalidOperationException("end loss levels");
            });
            T("my internet: the shared map finds a country and keeps the band's shape", () =>
            {
                var ca = WorldMap.Find("ca"); if (ca == null || ca.Rings.Count == 0) throw new InvalidOperationException("Canada");
                if (Math.Abs(WorldMap.HeightFor(360) - (WorldMap.Top - WorldMap.Bottom)) > 0.01) throw new InvalidOperationException("height");
                var p = WorldMap.Proj(-180, WorldMap.Top, new System.Drawing.RectangleF(10, 20, 360, 141)); if (Math.Abs(p.X - 10) > 0.01 || Math.Abs(p.Y - 20) > 0.01) throw new InvalidOperationException("projection corner");
            });
            T("world: the whole view is valid JSON with online lookups off", () =>
            {
                var hops = new List<PathTools.Hop> { new PathTools.Hop { N = 1, Ip = "192.168.1.1", Rtt = 1 }, new PathTools.Hop { N = 2, Ip = "" }, new PathTools.Hop { N = 3, Ip = "203.0.113.7", Rtt = 20, Reached = true } };
                bool was = Cfg.WorldCc; Cfg.WorldCc = false;
                try
                {
                    string j = WorldPath.Build(M, new List<WorldPath.Trace> { new WorldPath.Trace { Target = "self-test.invalid", Hops = hops } }, false, () => false);
                    var o = Json.Parse(j) as Dictionary<string, object>; if (o == null || (string)o["kind"] != "world") throw new InvalidOperationException("not a world view: " + Draw.Trunc(j, 120));
                    var ps = o["paths"] as List<object>; if (ps == null || ps.Count != 1 || ((ps[0] as Dictionary<string, object>)["hops"] as List<object>).Count != 3) throw new InvalidOperationException("paths: " + Draw.Trunc(j, 200));
                    if (j.Contains("NaN") || j.Contains("Infinity")) throw new InvalidOperationException("a number JavaScript can't read");
                }
                finally { Cfg.WorldCc = was; WorldPath.Forget("self-test.invalid"); }
            });
            T("world: the lab page carries the map, the cables and the view", () =>
            {
                var html = LabLink.PageText();
                foreach (var w in new[] { "const WORLD = ", "const CABLES = ", "const AMWorld = ", "id=\"wCanvas\"", "\"Singapore\"", "\"Bangladesh\"" }) if (!html.Contains(w)) throw new InvalidOperationException("lab.html has no " + w);
            });
            // 29 Nov (Adeeb: "make lab outside as Lab"): the Lab is its own bar entry - a saved bar keeps it, the default bar has it
            T("lab: the Lab is its own bar entry", () =>
            {
                if (!Cfg.NavClean("home,toolbox,shell,lab,learn").Split(',').Contains("lab")) throw new InvalidOperationException("NavClean drops lab: " + Cfg.NavClean("home,toolbox,shell,lab,learn"));
                if (!Cfg.NavClean("home,check,pc,toolbox,shell,lab,stream,sports,trade,gamer,time,learn").EndsWith(",learn", StringComparison.Ordinal)) throw new InvalidOperationException("the default bar lost an entry to the cap");
                if (!Cfg.NavIds.Contains("lab")) throw new InvalidOperationException("lab isn't a bar entry");
            });
            // lab ML-4 (Adeeb, 29 Nov): the Learn tick needs all eight faults now, but the six of 1.1.6 done before 1.1.7 keep it -
            // and six watched after the first 1.1.7 start don't
            T("lab: Network Lab tick kept from the six-fault rule", () =>
            {
                string f1 = Path.Combine(Path.GetTempPath(), "am-pts-" + Guid.NewGuid().ToString("N") + ".txt"), f2 = f1 + "2";
                try
                {
                    var t0 = new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);
                    var old = new Points(f1); foreach (var id in Points.OldFaults) old.Award("nlab." + id, true, true, t0, t0);
                    if (LabLink.AllSeen(old)) throw new InvalidOperationException("six faults count as all eight before the carry-over");
                    old.KeepNetLab(); if (!LabLink.AllSeen(old)) throw new InvalidOperationException("a 1.1.6 earner lost the tick");
                    var back = new Points(f1); back.KeepNetLab(); if (!LabLink.AllSeen(back)) throw new InvalidOperationException("the kept tick didn't survive a restart");
                    if (back.Total != Points.OldFaults.Length * Points.Value("nlab.dns")) throw new InvalidOperationException("the carry-over lines changed the total: " + back.Total);
                    var fresh = new Points(f2); fresh.KeepNetLab(); foreach (var id in Points.OldFaults) fresh.Award("nlab." + id, true, true, t0, t0);
                    var fresh2 = new Points(f2); fresh2.KeepNetLab(); if (LabLink.AllSeen(fresh2)) throw new InvalidOperationException("six faults watched on 1.1.7 gave the tick");
                    foreach (var fl in LabLink.Faults) fresh2.Award("nlab." + fl[0], true, true, t0, t0); if (!LabLink.AllSeen(fresh2)) throw new InvalidOperationException("all eight don't give the tick");
                }
                finally { foreach (var f in new[] { f1, f2 }) try { File.Delete(f); File.Delete(f + ".tmp"); } catch (IOException) { } }
            });
            // lab ML-4: every Break it fault the lab page knows earns its points in the app - the two lists can't drift apart
            T("lab: app knows every Break it fault", () =>
            {
                string html;
                using (var rs = LabLink.PageStream())
                {
                    if (rs == null) throw new InvalidOperationException("lab.html is not packed into the exe");
                    using (var rd = new StreamReader(rs, Encoding.UTF8)) html = rd.ReadToEnd();
                }
                var m = Regex.Match(html, @"const FAULTS = \[(.*?)\r?\nlet fault", RegexOptions.Singleline);
                if (!m.Success) throw new InvalidOperationException("lab.html: no FAULTS list found");
                var ids = Regex.Matches(m.Groups[1].Value, @"\{id: ""([a-z]+)""").Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                if (ids.Count < 8) throw new InvalidOperationException("lab.html: only " + ids.Count + " faults read");
                var app = LabLink.Faults.Select(f => f[0]).ToList();
                var missing = ids.Where(i => !app.Contains(i)).ToList(); var extra = app.Where(i => !ids.Contains(i)).ToList();
                if (missing.Count > 0 || extra.Count > 0) throw new InvalidOperationException("faults differ - lab only: " + string.Join(",", missing) + "; app only: " + string.Join(",", extra));
                if (!LabLink.KnownFault("nlab.firewall") || !LabLink.KnownFault("nlab.duplex")) throw new InvalidOperationException("the D3 faults earn nothing");
            });
            // lab L-5: the PCIe calculator's generation - "10" is ten (out of range), never 1
            T("lab: PCIe generation parse", () =>
            {
                var cases = new[] { Tuple.Create("3", 3), Tuple.Create("4.0", 4), Tuple.Create(" 5.00 ", 5), Tuple.Create("4,0", 4), Tuple.Create("10", 10), Tuple.Create("20", 20), Tuple.Create("", 0), Tuple.Create("x", 0) };
                foreach (var c in cases) { int g = PcInside.PcieGen(c.Item1); if (g != c.Item2) throw new InvalidOperationException("\"" + c.Item1 + "\" read as " + g + ", not " + c.Item2); }
            });
            // widget ML-2: an exchange whose holidays aren't known - asked half an hour into the session, nothing traded since the open: closed
            T("widget: unknown-holiday exchange stops asking on a quiet day", () =>
            {
                var mum = MarketData.Exchanges.First(x => x.Name == "Mumbai"); var lon = MarketData.Exchanges.First(x => x.Name == "London");
                var day = new DateTime(2026, 12, 2);   /* a Wednesday; Mumbai's holidays are never "checked" */
                if (MyMarket.Holiday("Mumbai", day) != null) return;   /* a table was added for Mumbai: State() decides, nothing to test here */
                // India Standard Time is UTC+5:30, no daylight time: 11:00 there is 05:30 UTC; the session opens 09:15
                DateTime now = new DateTime(2026, 12, 2, 5, 30, 0, DateTimeKind.Utc), askedLate = new DateTime(2026, 12, 2, 4, 30, 0, DateTimeKind.Utc), askedEarly = new DateTime(2026, 12, 2, 3, 50, 0, DateTimeKind.Utc);
                DateTime tradedYesterday = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), tradedToday = new DateTime(2026, 12, 2, 3, 55, 0, DateTimeKind.Utc);
                if (!MarketData.QuietDay(mum, now, tradedYesterday, askedLate)) throw new InvalidOperationException("an hour in, still yesterday's trade: should be a quiet day");
                if (MarketData.QuietDay(mum, now, tradedToday, askedLate)) throw new InvalidOperationException("traded today: not a quiet day");
                if (MarketData.QuietDay(mum, now, tradedYesterday, askedEarly)) throw new InvalidOperationException("asked in the first half hour: too early to tell");
                if (MarketData.QuietDay(mum, now, tradedYesterday, DateTime.MinValue)) throw new InvalidOperationException("never asked: not a quiet day");
                if (MarketData.QuietDay(lon, new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc), tradedYesterday, new DateTime(2026, 12, 2, 11, 0, 0, DateTimeKind.Utc))) throw new InvalidOperationException("London's calendar is known - State decides");
            });
            // widget L-4: your own currency never becomes a USD/USD tile
            T("widget: home currency is no FX tile", () =>
            {
                string home = MyMarket.Home, other = home == "USD" ? "EUR" : "USD";
                if (!MarketData.KnownFx(home)) return;   /* nothing a person could type */
                string got = Corner.CleanSyms("fx:" + home.ToLowerInvariant() + ",FX:" + other + ",AAPL");
                if (got.Split(',').Contains("FX:" + home)) throw new InvalidOperationException("kept " + home + ": " + got);
                if (!got.Split(',').Contains("FX:" + other) || !got.Split(',').Contains("AAPL")) throw new InvalidOperationException("dropped too much: " + got);
            });
            // Ask (8 Dec): the meaning model understands questions in plain English, says so for other languages, and the answer
            // names the first part of the path that's wrong, from the numbers alone
            // 7-day history (13 Dec): repeats fold into one line with a count and their times; a Windows-log entry read twice
            // stays one line; older than 7 days is dropped; a balloon held back keeps its reason and doesn't pop up; it all reads
            // back the same from the file; and the restart reader names Windows Update and runs without admin
            T("History: 7 days kept, repeats folded with their times, held balloons kept with the reason", () =>
            {
                var bad = new List<string>(); string keepFile = Notes.File; bool keepAlerts = Cfg.Alerts; var keepShow = Alerts.Show; int shown = 0;
                Notes.File = "notes-selftest.txt";
                try
                {
                    try { File.Delete(Store.PathOf(Notes.File)); } catch (IOException) { }
                    Notes.Reload(); Notes.Clear();
                    Notes.Log("wifi", 2, "Wi-Fi dropped (signal 41%)", "", "link"); Notes.Log("wifi", 2, "Wi-Fi dropped (signal 38%)", "", "link"); Notes.Log("wifi", 2, "Wi-Fi dropped (signal 40%)", "", "link");
                    Notes.Log("dns", 1, "DNS server changed to 1.1.1.1", "", "");
                    var t0 = DateTime.Now.AddMinutes(-30);
                    Notes.LogAt(t0, "sys:selftest1", "power", 2, "The PC went down without shutting down", "", ""); Notes.LogAt(t0, "sys:selftest1", "power", 2, "The PC went down without shutting down", "", "");
                    Notes.LogAt(DateTime.Now.AddDays(-8), "sys:selftest2", "power", 3, "Windows started", "", "");
                    Alerts.Show = delegate { shown++; }; Cfg.Alerts = false;
                    Alerts.Raise("broker", "trade", 1, "Slow connection to your broker", "Self-test", "", "", 0);   /* 20 Dec: one of the two kinds that still are balloons */
                    var heldWhyWas = Alerts.HeldWhy; Cfg.Alerts = true; Alerts.HeldWhy = null;
                    Alerts.Raise("selftest-quiet", "net", 2, "The internet went quiet", "Self-test 2", "", "", 0);   /* every other alert: recorded, never a balloon */
                    Cfg.Alerts = false; Alerts.HeldWhy = heldWhyWas;
                    var quietLine = Notes.Recent().FirstOrDefault(n => n.Text == "Self-test 2");
                    if (quietLine == null || quietLine.Held != "") bad.Add("an alert that isn't a balloon wasn't recorded plainly (no 'held' reason)");
                    var r = Notes.Recent();
                    var wifi = r.Where(n => n.Kind == "wifi").ToList();
                    if (wifi.Count != 1 || wifi[0].Count != 3 || wifi[0].Times.Count != 3) bad.Add("three Wi-Fi drops weren't one line of 3 (" + wifi.Count + " lines" + (wifi.Count > 0 ? ", " + wifi[0].Count : "") + ")");
                    if (r.Count(n => n.Kind == "power" && n.Lv == 2) != 1) bad.Add("the same Windows-log entry read twice made two lines");
                    if (r.Any(n => n.Title == "Windows started")) bad.Add("an 8-day-old entry was kept");
                    var held = r.FirstOrDefault(n => n.Text == "Self-test");
                    if (held == null || held.Held == "") bad.Add("a balloon held back (notifications off) wasn't kept with its reason");
                    if (shown != 0) bad.Add("a balloon popped up (notifications off, or an alert that is never a balloon)");
                    Notes.SaveNow(); Notes.Reload(); var back = Notes.Recent();
                    if (back.Count != r.Count || back.First(n => n.Kind == "wifi").Count != 3 || back.First(n => n.Kind == "wifi").Times.Count != 3 || !back.Any(n => n.Held != "")) bad.Add("read back from the file differently: " + back.Count + " lines, not " + r.Count);
                    Notes.LogAt(t0, "sys:selftest1", "power", 2, "The PC went down without shutting down", "", "");
                    if (Notes.Recent().Count(n => n.Kind == "power" && n.Lv == 2) != 1) bad.Add("after reading back, the same Windows-log entry was added again");
                    if (PcEvents.Who(@"C:\Windows\servicing\TrustedInstaller.exe") != "Windows Update" || PcEvents.Who(@"C:\Windows\System32\shutdown.exe") != "a shutdown command") bad.Add("the restart reader didn't name who asked");
                    if (PcEvents.Who(@"C:\Program Files\Acme Tools\acmeupd.exe (DESKTOP-1)").IndexOf("acmeupd", StringComparison.OrdinalIgnoreCase) < 0 || PcEvents.Who(@"C:\Windows\system32\winlogon.exe (DESKTOP-1)") != "you (Start menu)") bad.Add("the restart reader cut a path at its first space: " + PcEvents.Who(@"C:\Program Files\Acme Tools\acmeupd.exe (DESKTOP-1)"));   /* 19 Dec PC review */
                    Notes.Clear(); PcEvents.ReadLog();   /* Windows' System log, no admin: it reads, or says nothing - never throws */
                }
                finally
                {
                    Cfg.Alerts = keepAlerts; Alerts.Show = keepShow; Notes.SaveNow(); Notes.File = keepFile; Notes.Reload();
                    try { File.Delete(Store.PathOf("notes-selftest.txt")); } catch (IOException) { }
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // isolation hunt (13 Dec): a helper started at low integrity really is low, reads its pipe and ends; the stuck count
            // goes up for a lookup let go and down when it ends; the soak's verdict calls growth a leak and a flat line steady
            T("Isolation: low-integrity helper, stuck-work count, soak verdict", () =>
            {
                var bad = new List<string>();
                // findstr waits on its input (the way tshark waits on packets): its token is read while it waits, then the
                // input is closed and what it echoed must come back (not whoami: at low integrity it takes ~25 s naming groups)
                string fs = Path.Combine(Environment.SystemDirectory, "findstr.exe");
                if (File.Exists(fs))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var lp = LowProc.Start(fs, "x", Environment.SystemDirectory, true, System.Text.Encoding.ASCII);
                    int il = LowProc.IntegrityOf(lp.P);
                    var bytes = System.Text.Encoding.ASCII.GetBytes("pax\r\nno\r\n"); lp.In.Write(bytes, 0, bytes.Length); lp.In.Dispose();
                    string o = lp.Out.ReadToEnd(); lp.Err.ReadToEnd(); bool ended = lp.P.WaitForExit(10000); lp.P.Dispose();
                    if (!lp.Low) bad.Add("Windows refused the low-integrity start (see the log)");
                    else if (il != 4096) bad.Add("the helper ran at integrity " + il + ", not low (4096)");
                    if (o.Trim() != "pax") bad.Add("the low helper's pipes didn't carry the text: '" + Draw.Trunc(o.Trim(), 60) + "'");
                    if (!ended) bad.Add("the low helper didn't end");
                    if (sw.ElapsedMilliseconds > 15000) bad.Add("the low helper took " + sw.ElapsedMilliseconds / 1000 + " s");
                }
                var gate = new System.Threading.Tasks.TaskCompletionSource<bool>(); int before = Stuck.Dns;
                Stuck.LetGo(gate.Task, true, "self-test"); if (Stuck.Dns != before + 1) bad.Add("a lookup let go wasn't counted");
                gate.SetResult(true); if (Stuck.Dns != before) bad.Add("a lookup that ended still counts as stuck");
                var rows = new List<long[]>(); for (int i = 0; i < 9; i++) rows.Add(new long[] { 900 + i * 40, 50 + i * 10, 40, 30, 60 });
                var lines = new List<string>(); if (LeakWatch.Verdict(rows, lines) != 1 || !lines.Last().Contains("LEAK")) bad.Add("growing handles weren't called a leak: " + lines.Last());
                rows.Clear(); for (int i = 0; i < 9; i++) rows.Add(new long[] { 900 + i % 2, 50, 40, 30, 60 }); lines.Clear();
                if (LeakWatch.Verdict(rows, lines) != 0 || !lines.Last().Contains("steady")) bad.Add("a flat soak wasn't steady: " + lines.Last());
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // My storage and My apps (14 Dec): a game library is Games whatever its files are, a virtual disk a Virtual machine,
            // a repository Code; files by age; an app's logs; the program an uninstall entry names (never its uninstaller)
            T("My storage and My apps: games, virtual machines and code by purpose, file ages, app logs", () =>
            {
                var bad = new List<string>();
                string box = Path.Combine(Path.GetTempPath(), "am-purpose-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(Path.Combine(box, "steamapps", "common", "Game")); Directory.CreateDirectory(Path.Combine(box, "vm")); Directory.CreateDirectory(Path.Combine(box, "proj", ".git", "objects"));
                    File.WriteAllBytes(Path.Combine(box, "steamapps", "common", "Game", "level.pak"), new byte[7000]);
                    File.WriteAllBytes(Path.Combine(box, "steamapps", "common", "Game", "intro.mp4"), new byte[3000]);
                    File.WriteAllBytes(Path.Combine(box, "vm", "disk.vhdx"), new byte[4000]);
                    File.WriteAllBytes(Path.Combine(box, "proj", ".git", "objects", "ab12"), new byte[600]);
                    File.WriteAllBytes(Path.Combine(box, "proj", "main.py"), new byte[400]);
                    string old = Path.Combine(box, "proj", "notes.txt"); File.WriteAllBytes(old, new byte[200]); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-500));
                    var s = Storage.Run(box, new Storage.Progress(), null, TimeSpan.FromMinutes(1));
                    if (s.TypeBytes[Storage.KGames] != 10000) bad.Add("games " + s.TypeBytes[Storage.KGames] + " (want 10000: the pak and the video in steamapps)");
                    if (s.TypeBytes[Storage.KVm] != 4000) bad.Add("virtual machines " + s.TypeBytes[Storage.KVm]);
                    if (s.TypeBytes[Storage.KCode] != 1000) bad.Add("code " + s.TypeBytes[Storage.KCode] + " (want 1000: .git and main.py)");
                    if (s.TypeBytes[0] != 0) bad.Add("a game's video counted as Videos");
                    if (s.AgeBytes[0] != 15000 || s.AgeBytes[Storage.Ages.Length - 1] != 200) bad.Add("ages " + string.Join(",", s.AgeBytes));
                    var back = Storage.Load(Storage.Save(s));
                    if (back == null || back.AgeBytes[0] != 15000 || back.TypeBytes[Storage.KGames] != 10000) bad.Add("ages or games didn't read back");
                    if (Storage.Load(Storage.Save(s).Replace("storage\t3\n", "storage\t1\n")) != null) bad.Add("a walk kept in the old format must be walked again");
                }
                finally { try { Directory.Delete(box, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                var now = DateTime.UtcNow;
                if (Storage.AgeOf(now.AddHours(-2), now) != 0 || Storage.AgeOf(now.AddDays(-3), now) != 1 || Storage.AgeOf(now.AddDays(-20), now) != 2 || Storage.AgeOf(now.AddDays(-200), now) != 3 || Storage.AgeOf(now.AddDays(-900), now) != 4) bad.Add("age buckets");
                if (!Storage.LogFolder("Logs") || !Storage.LogFolder("Crashpad") || Storage.LogFolder("Login")) bad.Add("log folders");
                if (Storage.FolderKind("node_modules") != Storage.KCode || Storage.FolderKind("Epic Games") != Storage.KGames || Storage.FolderKind("Games and stuff") != -1) bad.Add("folder kinds");
                if (Storage.ExeOf("\"C:\\Program Files\\App\\app.exe\",0") != "C:\\Program Files\\App\\app.exe" || Storage.ExeOf("C:\\Program Files\\App\\unins000.exe") != ""
                    || Storage.ExeOf("C:\\App\\app.ico") != "" || Storage.ExeOf("app.exe") != "" || Storage.ExeOf("C:\\x\\Setup.exe,0") != "") bad.Add("the program in DisplayIcon");
                var a1 = new Storage.App { Name = "Spotify", Publisher = "Spotify AB" };
                var sc = new Storage.Scan(); sc.Data.Add(new Storage.DataDir { Name = "Spotify", Path = "C:\\U\\AppData\\Roaming\\Spotify", Level = 1, Bytes = 900, Cache = 500, Logs = 40 , Newest = DateTime.UtcNow.AddDays(-200).Ticks });
                Storage.Fill(new List<Storage.App> { a1 }, sc);
                if (a1.Data != 900 || a1.Cache != 500 || a1.Logs != 40) bad.Add("an app's data, cache and logs: " + a1.Data + "/" + a1.Cache + "/" + a1.Logs);
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });

            // the weekly drive check (14 Dec): a walk stopped part-way goes on from its saved point and ends with the same totals as
            // one walk; what a walk keeps doesn't grow with the number of files; the pace holds the walk to its share of the time;
            // when a drive fills up, what grew, the biggest folders and leftovers of removed apps
            T("Weekly drive check: a stopped walk goes on, memory and pace stay small, fills up, grew, biggest, leftovers", () =>
            {
                var bad = new List<string>();
                string box = Path.Combine(Path.GetTempPath(), "am-check-" + Guid.NewGuid().ToString("N")), part = box + ".partial";
                var saveEvery = Storage.SaveEvery; var linkRoots = Storage.LinkRootsFor;
                try
                {
                    for (int i = 0; i < 40; i++)
                    {
                        string d = Path.Combine(box, "f" + i.ToString("00", CultureInfo.InvariantCulture)); Directory.CreateDirectory(Path.Combine(d, "sub"));
                        for (int j = 0; j < 20; j++) File.WriteAllBytes(Path.Combine(d, "a" + j + (j % 3 == 0 ? ".mp4" : ".txt")), new byte[100 + i + j]);
                        for (int j = 0; j < 5; j++) File.WriteAllBytes(Path.Combine(d, "sub", "b" + j + ".zip"), new byte[50 + j]);
                    }
                    Storage.LinkRootsFor = new[] { Path.Combine(box, "no-such-folder") }; Storage.SaveEvery = TimeSpan.Zero;
                    var full = Storage.Run(box, new Storage.Progress(), null, TimeSpan.Zero, null);
                    int calls = 0; var p1 = new Storage.Progress(); p1.Hold = () => { if (++calls == 3) p1.Stop = true; return 0; };
                    var s1 = Storage.Run(box, p1, null, TimeSpan.Zero, part);
                    if (!s1.Partial) bad.Add("the stopped walk didn't say it stopped");
                    if (!File.Exists(part)) bad.Add("a stopped walk kept no saved point");
                    else
                    {
                        var s2 = Storage.Run(box, new Storage.Progress(), null, TimeSpan.Zero, part);
                        if (s2.Partial) bad.Add("the walk that went on stopped too");
                        if (s2.Files != full.Files || s2.Root.Bytes != full.Root.Bytes || s2.Folders != full.Folders) bad.Add("went on to " + s2.Files + " files, " + s2.Root.Bytes + " bytes, " + s2.Folders + " folders; one walk: " + full.Files + ", " + full.Root.Bytes + ", " + full.Folders);
                        if (s2.TypeBytes.Sum() != full.TypeBytes.Sum() || s2.TypeBytes[0] != full.TypeBytes[0] || s2.AgeBytes.Sum() != full.AgeBytes.Sum()) bad.Add("kinds or ages differ after going on");
                        if (s2.Root.Kids.Count != full.Root.Kids.Count || s2.Root.Kids.Sum(k => k.Bytes) != full.Root.Kids.Sum(k => k.Bytes)) bad.Add("the kept folders differ after going on");
                        if (File.Exists(part)) bad.Add("the saved point stayed after the walk finished");
                    }
                    // 22 Dec: stopped twice inside the same folder - the finished folders beside it are not read again
                    string two = Path.Combine(box, "two"), part2 = box + "-2.partial"; Directory.CreateDirectory(Path.Combine(two, "a"));
                    try
                    {
                        for (int j = 0; j < 300; j++) File.WriteAllBytes(Path.Combine(two, "a", "v" + j + ".mp4"), new byte[100]);
                        for (int i = 0; i < 40; i++) { string d = Path.Combine(two, "b", "s" + i.ToString("00", CultureInfo.InvariantCulture)); Directory.CreateDirectory(d); for (int j = 0; j < 20; j++) File.WriteAllBytes(Path.Combine(d, "t" + j + ".txt"), new byte[10]); }
                        var one = Storage.Run(two, new Storage.Progress(), null, TimeSpan.Zero, null);
                        foreach (int at in new[] { 2, 1 })
                        {
                            int c = 0, stopAt = at; var pr = new Storage.Progress(); pr.Hold = () => { if (++c == stopAt) pr.Stop = true; return 0; };
                            if (!Storage.Run(two, pr, null, TimeSpan.Zero, part2).Partial || !File.Exists(part2)) bad.Add("the walk to stop twice didn't stop");
                            else if (!File.ReadAllText(part2).Contains("\ta\n")) bad.Add("a saved point forgot the finished folder beside it");
                        }
                        var end = Storage.Run(two, new Storage.Progress(), null, TimeSpan.Zero, part2);
                        if (end.Partial || end.Files != one.Files || end.Root.Bytes != one.Root.Bytes || !end.TypeBytes.SequenceEqual(one.TypeBytes) || end.TypeBytes.Sum() != end.Root.Bytes) bad.Add("stopped twice: " + end.Files + " files, kinds " + end.TypeBytes.Sum() + ", total " + end.Root.Bytes + "; one walk: " + one.Files + ", " + one.TypeBytes.Sum() + ", " + one.Root.Bytes);
                    }
                    finally { try { File.Delete(part2); } catch (IOException) { } Directory.Delete(two, true); }
                    // what a walk keeps: the same with 6 times the files (only folders are kept, and few of them)
                    var small = Storage.Save(full).Length;
                    for (int i = 0; i < 40; i++) for (int j = 20; j < 120; j++) File.WriteAllBytes(Path.Combine(box, "f" + i.ToString("00", CultureInfo.InvariantCulture), "c" + j + ".txt"), new byte[10]);
                    var proc = System.Diagnostics.Process.GetCurrentProcess(); var cpu0 = proc.TotalProcessorTime; var sw = System.Diagnostics.Stopwatch.StartNew();
                    var paced = new Storage.Progress { Duty = 1.5f };
                    var big = Storage.Run(box, paced, null, TimeSpan.Zero, null); sw.Stop(); proc.Refresh();
                    if (Storage.Save(big).Length > small + 400) bad.Add("what a walk keeps grew with the files: " + small + " -> " + Storage.Save(big).Length + " characters");
                    double share = (proc.TotalProcessorTime - cpu0).TotalMilliseconds / Math.Max(1, sw.ElapsedMilliseconds) / Environment.ProcessorCount;
                    if (Type.GetType("Mono.Runtime") == null && sw.ElapsedMilliseconds > 300 && share > 0.5) bad.Add("paced at 1.5 the walk still used " + (share * 100).ToString("0", CultureInfo.InvariantCulture) + "% of the PC");
                    if (Storage.OnlineOnly(Path.Combine(box, "f00", "a1.txt"))) bad.Add("a plain local file taken as online only");
                    // cloud folders, code and game piles, virtual disks: kept and read back
                    var ex = Storage.Load(Storage.Save(full)); full.Clouds.Add(new Storage.Cloud { Name = "OneDrive", Path = "C:\\U\\OneDrive", Local = 12, Remote = 38, Unlisted = 2 });
                    full.Piles.Add(new Storage.Pile { Kind = Storage.KCode, Name = "node_modules", Count = 14, Bytes = 5200, Top = "C:\\code\\site\\node_modules", TopBytes = 900 }); full.Vms.Add(new Storage.OldFile { Path = "C:\\vm\\disk.vhdx", Bytes = 2100 });
                    ex = Storage.Load(Storage.Save(full));
                    if (ex == null || ex.Clouds.Count != 1 || ex.Clouds[0].Remote != 38 || ex.Clouds[0].Unlisted != 2 || ex.Piles.Count != 1 || ex.Piles[0].Count != 14 || ex.Vms.Count != 1 || ex.Vms[0].Bytes != 2100) bad.Add("cloud, piles or virtual disks didn't read back");
                }
                finally
                {
                    Storage.SaveEvery = saveEvery; Storage.LinkRootsFor = linkRoots;
                    try { Directory.Delete(box, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                // when it fills up: 476 GB, four weekly checks growing 3.4 GB a week to 110.2 GB used -> about 108 weeks
                long gb = 1L << 30; var h = new DriveCheck.History(); var t = DateTime.UtcNow.AddDays(-21).Ticks;
                h.Checks.Add(new[] { t, 100 * gb, 476 * gb }); h.Checks.Add(new[] { t + 7 * TimeSpan.TicksPerDay, (long)(103.4 * gb), 476 * gb }); h.Checks.Add(new[] { t + 14 * TimeSpan.TicksPerDay, (long)(106.8 * gb), 476 * gb });
                if (DriveCheck.FillsUp(h) != null) bad.Add("two weeks already named a date"); h.Checks.Add(new[] { t + 21 * TimeSpan.TicksPerDay, (long)(110.2 * gb), 476 * gb });
                var f = DriveCheck.FillsUp(h);
                if (f == null || Math.Abs(f.Weeks - 107.6) > 1 || f.Checks != 4) bad.Add("fills up: " + (f == null ? "nothing" : f.Weeks.ToString("0.0", CultureInfo.InvariantCulture) + " weeks"));
                var shrink = new DriveCheck.History(); shrink.Checks.Add(new[] { t, 100 * gb, 476 * gb }); shrink.Checks.Add(new[] { t + 7 * TimeSpan.TicksPerDay, 90 * gb, 476 * gb });
                if (DriveCheck.FillsUp(shrink) != null) bad.Add("a shrinking drive got a date to fill up");
                // what grew: a folder whose growth is one folder inside it gives way to that one
                h.Before["C:\\U\\AppData\\Local"] = 20 * gb; h.Now["C:\\U\\AppData\\Local"] = 23 * gb;
                h.Before["C:\\U\\AppData\\Local\\Docker"] = 9 * gb; h.Now["C:\\U\\AppData\\Local\\Docker"] = 12 * gb;
                h.Before["C:\\U\\Downloads"] = 5 * gb; h.Now["C:\\U\\Downloads"] = 4 * gb;
                var gr = DriveCheck.Grew(h, 6);
                if (gr.Count != 2 || gr[0].Path != "C:\\U\\AppData\\Local\\Docker" || gr[0].Delta != 3 * gb || gr[1].Delta != -gb) bad.Add("what grew: " + string.Join(", ", gr.Select(c => c.Path + " " + c.Delta / gb)));
                // the biggest folders and leftovers, from a made-up walk
                var sc = new Storage.Scan(); sc.Root = new Storage.Node { Name = "C:\\", Path = "C:\\" };
                var users = new Storage.Node { Name = "Users", Path = "C:\\Users", Bytes = 100 * gb }; var me = new Storage.Node { Name = "me", Path = "C:\\Users\\me", Bytes = 90 * gb };
                users.Kids.Add(me); sc.Root.Kids.Add(users); sc.Root.Kids.Add(new Storage.Node { Name = "Games", Path = "C:\\Games", Bytes = 40 * gb });
                sc.Data.Add(new Storage.DataDir { Name = "Zoom", Path = "C:\\Users\\me\\AppData\\Roaming\\Zoom", Level = 1, Bytes = 2 * gb, Newest = DateTime.UtcNow.AddDays(-200).Ticks });
                sc.Data.Add(new Storage.DataDir { Name = "Spotify", Path = "C:\\Users\\me\\AppData\\Roaming\\Spotify", Level = 1, Bytes = 3 * gb });
                sc.Data.Add(new Storage.DataDir { Name = "Microsoft", Path = "C:\\Users\\me\\AppData\\Local\\Microsoft", Level = 1, Bytes = 5 * gb, Newest = DateTime.UtcNow.AddDays(-200).Ticks });
                sc.Data.Add(new Storage.DataDir { Name = "Tiny", Path = "C:\\Users\\me\\AppData\\Roaming\\Tiny", Level = 1, Bytes = 10L << 20, Newest = DateTime.UtcNow.AddDays(-200).Ticks });
                sc.Data.Add(new Storage.DataDir { Name = "Slack", Path = "C:\\Users\\me\\AppData\\Roaming\\Slack", Level = 1, Bytes = gb, Newest = DateTime.UtcNow.AddDays(-2).Ticks });   /* written to this week: in use, not a leftover */
                var big2 = DriveCheck.Biggest(sc, 5);
                if (big2.Count == 0 || big2[0].Key != "C:\\Users\\me" || big2.Any(b => b.Key == "C:\\Users")) bad.Add("biggest: " + string.Join(", ", big2.Select(b => b.Key)));
                var apps = Storage.Fill(new List<Storage.App> { new Storage.App { Name = "Spotify", Publisher = "Spotify AB" } }, sc);
                var notLeft = Cfg.NotLeftover; Cfg.NotLeftover = "";
                try
                {
                    var left = DriveCheck.Leftovers(sc, apps);
                    if (left.Count != 1 || !left[0].Key.EndsWith("Zoom", StringComparison.Ordinal)) bad.Add("leftovers: " + string.Join(", ", left.Select(l => l.Key)) + " (want Zoom only: Spotify is installed, Microsoft is Windows', Tiny is small, Slack changed this week)");
                    Cfg.NotLeftover = "C:\\Users\\me\\AppData\\Roaming\\Zoom";
                    if (DriveCheck.Leftovers(sc, apps).Count != 0) bad.Add("\"Not a leftover\" didn't hide it");
                }
                finally { Cfg.NotLeftover = notLeft; }
                // Ctrl+K: a disk question is the disk answer (no network needed), and it opens My storage
                foreach (var q in new[] { "what's eating my disk", "my c drive is full", "where did my disk space go" }) { var gq = Ask.Understand(q); if (gq.Intent != "disk") bad.Add("\"" + q + "\" was taken as " + (gq.Intent == "" ? "nothing" : gq.Intent)); }
                var da = Ask.Answer("disk", null, double.NaN, double.NaN, 0);
                if (da.Acts.Count == 0 || da.Acts[0][1] != "storage") bad.Add("the disk answer doesn't open My storage");
                if (bad.Count > 0) throw new Exception(string.Join("; ", bad));
            });

            // My storage (12 Dec): a real walk of a folder of its own - sizes, kinds, old big files, data folders, install folders -
            // then the kept text read back the same, the treemap filling its box, and apps matched only to their own folders
            T("My storage: walks a folder, keeps it, lays out the treemap and finds apps' own folders", () =>
            {
                var bad = new List<string>();
                string box = Path.Combine(Path.GetTempPath(), "am-storage-" + Guid.NewGuid().ToString("N"));
                long bigOld = Storage.BigOld;
                try
                {
                    Directory.CreateDirectory(Path.Combine(box, "Videos")); Directory.CreateDirectory(Path.Combine(box, "Work", "Old")); Directory.CreateDirectory(Path.Combine(box, "Tools", "App"));
                    File.WriteAllBytes(Path.Combine(box, "Videos", "trip.mp4"), new byte[30000]);
                    File.WriteAllBytes(Path.Combine(box, "Work", "notes.txt"), new byte[2000]);
                    string old = Path.Combine(box, "Work", "Old", "backup.zip"); File.WriteAllBytes(old, new byte[9000]); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-800));
                    File.WriteAllBytes(Path.Combine(box, "Tools", "App", "app.exe"), new byte[5000]);
                    File.WriteAllBytes(Path.Combine(box, "readme.md"), new byte[100]);
                    Storage.BigOld = 4000;
                    var s = Storage.Run(box, new Storage.Progress(), new[] { Path.Combine(box, "Tools", "App") }, TimeSpan.FromMinutes(1));
                    if (s.Counted != 46100 || s.Files != 5) bad.Add("counted " + s.Counted + " in " + s.Files + " files (want 46100 in 5)");
                    if (s.TypeBytes[0] != 30000 || s.TypeBytes[4] != 9000 || s.TypeBytes[6] != 5000) bad.Add("kinds " + string.Join(",", s.TypeBytes));
                    if (s.Root.Kids.Count == 0 || s.Root.Kids[0].Name != "Videos" || s.Root.Kids.Any(k => k.Name == "" && k.Bytes != 100)) bad.Add("root's blocks: " + string.Join(",", s.Root.Kids.Select(k => k.Name + "=" + k.Bytes)));
                    if (s.Old.Count != 1 || !s.Old[0].Path.EndsWith("backup.zip", StringComparison.Ordinal)) bad.Add("old big files: " + s.Old.Count + " (only the 800-day-old zip is old and big)");
                    long inst; if (!s.Installs.TryGetValue(Storage.Norm(Path.Combine(box, "Tools", "App")), out inst) || inst != 5000) bad.Add("install folder not measured exactly");
                    var back = Storage.Load(Storage.Save(s));
                    if (back == null) bad.Add("the kept text didn't read back");
                    else
                    {
                        if (back.Counted != s.Counted || back.Root.Kids.Count != s.Root.Kids.Count || back.Old.Count != 1 || back.TypeBytes[0] != 30000 || Math.Abs((back.At - s.At).TotalSeconds) > 1) bad.Add("read back differs");
                        if (Storage.Save(back) != Storage.Save(s)) bad.Add("save -> load -> save changed the text");
                    }
                    if (Storage.Load("storage\t1\nnode\t2\t5\t0\t0\tx\ty\n") != null || Storage.Load("nonsense") != null) bad.Add("a damaged file must read as nothing (the page walks again)");
                    if (!Storage.Stale(null, DateTime.Now) || Storage.Stale(new Storage.Scan { At = DateTime.Now.AddHours(-3) }, DateTime.Now) || !Storage.Stale(new Storage.Scan { At = DateTime.Now.AddHours(-25) }, DateTime.Now)) bad.Add("once a day");
                    // hardened (12 Dec): a system file (pagefile, hiberfil) is never "an old file of yours"; past the depth limit a folder
                    // is "can't see", not a stack overflow; a drive that can't be read at all is not kept
                    string sys = Path.Combine(box, "Work", "pagefile.sys");   /* depth 1: walked even with the limit at 1 */ File.WriteAllBytes(sys, new byte[9000]); File.SetLastWriteTimeUtc(sys, DateTime.UtcNow.AddDays(-800));
                    File.SetAttributes(sys, FileAttributes.System);
                    int maxDepth = Storage.MaxDepth; Storage.MaxDepth = 1;
                    Storage.Scan s2;
                    try { s2 = Storage.Run(box, new Storage.Progress(), null, TimeSpan.FromMinutes(1)); }
                    finally { Storage.MaxDepth = maxDepth; File.SetAttributes(sys, FileAttributes.Normal); }
                    if (s2.BlockedCount == 0 || s2.Old.Any(o => o.Path.EndsWith("pagefile.sys", StringComparison.Ordinal))) bad.Add("depth limit or system file: blocked " + s2.BlockedCount + ", old " + string.Join(",", s2.Old.Select(o => Path.GetFileName(o.Path))));
                    s2 = Storage.Run(box, new Storage.Progress(), null, TimeSpan.FromMinutes(1));
                    if (s2.Old.Count != 2 || Storage.Unreadable(s2)) bad.Add("a plain walk again: " + s2.Old.Count + " old (want 2: the zip and the file no longer marked system)");
                    // a hard link (Windows keeps one file under two names in WinSxS and System32): counted once, the extra name as shared
                    // 19 Dec (H3-15): only files of 64 KB or more are opened to look for a second name - a small twin is counted as its own
                    string film = Path.Combine(box, "Videos", "film.mkv"); File.WriteAllBytes(film, new byte[70000]);
                    string twin = Path.Combine(box, "Videos", "film-again.mkv"), small = Path.Combine(box, "Videos", "trip-again.mp4");
                    if (StorageLink(twin, film) && StorageLink(small, Path.Combine(box, "Videos", "trip.mp4")))
                    {
                        Storage.LinkRootsFor = new[] { box };
                        try { s2 = Storage.Run(box, new Storage.Progress(), null, TimeSpan.FromMinutes(1)); } finally { Storage.LinkRootsFor = null; }
                        if (s2.Counted != 55100 + 70000 + 30000 || s2.Shared != 70000) bad.Add("hard link: counted " + s2.Counted + ", shared " + s2.Shared + " (want 155100 and 70000)");
                        var s3 = Storage.Run(box, new Storage.Progress(), null, TimeSpan.FromMinutes(1));
                        if (s3.Shared != 0 || s3.Counted != 55100 + 70000 + 70000 + 30000) bad.Add("outside the Windows folder links aren't looked for: counted " + s3.Counted);
                        var back2 = Storage.Load(Storage.Save(s2)); if (back2 == null || back2.Shared != 70000) bad.Add("shared bytes didn't read back");
                    }
                    if (!Storage.Unreadable(Storage.Run(Path.Combine(box, "not-there"), new Storage.Progress(), null, TimeSpan.FromMinutes(1)))) bad.Add("a drive that can't be read must not be kept as an empty walk");
                    // accuracy hunt 13 Dec: a sparse disk image counts what it holds, not its length; only real links are skipped
                    long before = Storage.Run(box, new Storage.Progress(), null, TimeSpan.FromMinutes(1)).Counted;
                    if (StorageSparse(Path.Combine(box, "Videos", "wsl-disk.vhdx"), 64L << 20))
                    {
                        var s4 = Storage.Run(box, new Storage.Progress(), null, TimeSpan.FromMinutes(1));
                        if (s4.Counted - before > (1L << 20) || s4.Sparse < (63L << 20)) bad.Add("sparse file: counted " + (s4.Counted - before) + " more, sparse " + s4.Sparse + " (want under 1 MB and 63 MB+)");
                        var back3 = Storage.Load(Storage.Save(s4)); if (back3 == null || back3.Sparse != s4.Sparse) bad.Add("sparse bytes didn't read back");
                    }
                    if (Storage.IsLink(box)) bad.Add("a plain folder was taken for a link");
                    string dands = Path.Combine(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? @"C:\", "Documents and Settings");
                    try { if (Directory.Exists(dands) && (File.GetAttributes(dands) & FileAttributes.ReparsePoint) != 0 && !Storage.IsLink(dands)) bad.Add("Windows' own junction (Documents and Settings) wasn't seen as a link"); } catch (UnauthorizedAccessException) { }
                }
                finally { Storage.BigOld = bigOld; try { Directory.Delete(box, true); } catch (IOException) { } }
                // the treemap: every size gets a block, the blocks fill the box and stay inside it
                var sizes = new long[] { 500, 300, 120, 60, 15, 5 };
                var boxes = Storage.Squarify(sizes, 10, 20, 400, 200);
                double area = boxes.Sum(b => (double)b.W * b.H);
                if (boxes.Count != 6 || Math.Abs(area - 80000) > 80 || boxes.Any(b => b.X < 9.9 || b.Y < 19.9 || b.X + b.W > 410.1 || b.Y + b.H > 220.1)) bad.Add("treemap: " + boxes.Count + " blocks, area " + area.ToString("0", CultureInfo.InvariantCulture));
                if (boxes.Any(b => Math.Abs(b.W * b.H - sizes[b.Index] * 80000.0 / 1000) > 2)) bad.Add("treemap: a block's area isn't its share");
                // folding: past 14 blocks the small ones become one
                var n = new Storage.Node(); for (int i = 0; i < 20; i++) n.Kids.Add(new Storage.Node { Name = "f" + i, Bytes = 100 - i }); Storage.Prune(n);
                if (n.Kids.Count != 14 || n.Kids.Last().Name != "*" || n.Kids.Last().Files != 7 || n.Kids.Sum(k => k.Bytes) != Enumerable.Range(0, 20).Sum(i => 100 - i)) bad.Add("folding the small folders");
                // apps: their own AppData folders only
                var data = new List<Storage.DataDir> {
                    new Storage.DataDir { Name = "Google", Level = 1, Path = @"L\Google", Bytes = 900 }, new Storage.DataDir { Name = "Google\\Chrome", Level = 2, Path = @"L\Google\Chrome", Bytes = 700, Cache = 300 },
                    new Storage.DataDir { Name = "Spotify", Level = 1, Path = @"L\Spotify", Bytes = 400, Cache = 350 }, new Storage.DataDir { Name = "Spotify\\Data", Level = 2, Path = @"L\Spotify\Data", Bytes = 350 },
                    new Storage.DataDir { Name = "Microsoft", Level = 1, Path = @"L\Microsoft", Bytes = 5000 }, new Storage.DataDir { Name = "Microsoft\\Teams", Level = 2, Path = @"L\Microsoft\Teams", Bytes = 800 } };
                Func<string, string, string> match = (name, pub) => string.Join("+", Storage.DataOf(new Storage.App { Name = name, Publisher = pub }, data).Select(d => d.Name));
                if (match("Google Chrome", "Google LLC") != "Google\\Chrome") bad.Add("Chrome -> " + match("Google Chrome", "Google LLC") + " (want Google\\Chrome, never all of Google)");
                if (match("Spotify", "Spotify AB") != "Spotify") bad.Add("Spotify -> " + match("Spotify", "Spotify AB") + " (want Spotify, once)");
                if (match("Microsoft Teams", "Microsoft Corporation") != "Microsoft\\Teams") bad.Add("Teams -> " + match("Microsoft Teams", "Microsoft Corporation"));
                if (match("Notepad++", "Notepad++ Team") != "" || match("7-Zip 23.01 (x64)", "Igor Pavlov") != "") bad.Add("an app with no folder of its own must get none (\"can't see\")");
                if (Storage.KindOf("a.MKV") != 0 || Storage.KindOf("x.vhdx") != Storage.KVm || Storage.KindOf("x.iso") != 5 || Storage.KindOf("noext") != Storage.Kinds.Length - 1) bad.Add("kinds of file");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("Ask: understands the question, knows it's English only, and answers from the live numbers", () =>
            {
                var bad = new List<string>();
                if (Ask.Examples < 100) bad.Add("knowledge/ask.txt has only " + Ask.Examples + " examples");
                var want = new[] { new[] { "why is my internet so slow", "slow" }, new[] { "youtube keeps buffering", "buffer" }, new[] { "fortnite lagging bad", "game" },
                    new[] { "my teams meeting froze again", "calls" }, new[] { "wifi keeps cutting out every hour", "drops" }, new[] { "google wont open", "site" },
                    new[] { "nothing is loading at all", "down" }, new[] { "my laptop is really hot and slow", "pc" }, new[] { "is my vpn the problem", "vpn" },
                    new[] { "how is my connection", "full" }, new[] { "netflx keeps bufering", "buffer" }, new[] { "my stock app is slow", "trade" } };
                foreach (var w in want) { var g = Ask.Understand(w[0]); if (!g.Sure || g.Intent != w[1]) bad.Add("\"" + w[0] + "\" -> " + g.Intent + " " + g.Score.ToString("0.00", CultureInfo.InvariantCulture) + (g.Sure ? "" : " (not sure)")); }
                foreach (var q in new[] { "pourquoi mon internet est lent", "mi internet es muy lento", "الإنترنت بطيء جدا" }) if (Ask.Understand(q).English) bad.Add("taken for English: " + q);
                foreach (var q in new[] { "weather tomorrow please", "how do i change my password" }) if (Ask.Understand(q).Sure) bad.Add("off-topic answered: " + q);
                /* MindBot issue #5: the problems sent to MindBot as data, and the problem MindBot read taken as read */
                var probs = Ask.Problems();
                if (probs.Count < 10 || probs.Sum(p => p.Value.Count) != Ask.Examples) bad.Add("problems for MindBot: " + probs.Count + " problems, " + probs.Sum(p => p.Value.Count) + " examples");
                if (Ask.Given("buffer", true).Intent != "buffer" || !Ask.Given("buffer", true).Sure || Ask.Given("nonsense", true).Intent != "" || Ask.Given("slow", false).Sure) bad.Add("a problem MindBot read");
                Func<double, double, double, double, double, Snap> snap = (gw, net, dns, loss, cpu) => new Snap { Waiting = false, GwMs = gw, Ping = net, DnsMs = dns, LossPct = loss, Jitter = 4, Cpu = cpu, Mem = 50, Disk = 5, Path = new[] { 0, 0, 0, 0, 0 } };
                var a = Ask.Answer("slow", snap(3, 25, 842, 0, 10), 4, 22, 0);
                if (a.Lv < 1 || !a.Title.StartsWith("Names", StringComparison.Ordinal) || !a.Acts.Any(x => x[1] == "tool:dnsrace")) bad.Add("slow DNS: " + a.Title);
                a = Ask.Answer("slow", snap(90, 120, 30, 0, 10), 4, 22, 0);
                if (a.Lv != 2 || a.Title.IndexOf("router", StringComparison.Ordinal) < 0) bad.Add("slow router: " + a.Title);
                a = Ask.Answer("slow", snap(4, 200, 30, 0, 10), 4, 22, 0);
                if (a.Lv < 1 || a.Title.IndexOf("past your router", StringComparison.Ordinal) < 0) bad.Add("slow past the router (usual 22 ms): " + a.Title);
                a = Ask.Answer("game", snap(3, 25, 30, 0, 98), 4, 22, 0);
                if (a.Title.IndexOf("might not be", StringComparison.Ordinal) < 0 || !a.Facts.Any(f => f.Name == "CPU")) bad.Add("busy CPU in a game: " + a.Title);
                a = Ask.Answer("calls", snap(3, 25, 30, 6, 10), 4, 22, 0);
                if (a.Lv != 2 || !a.Title.StartsWith("Packets", StringComparison.Ordinal)) bad.Add("6% loss on a call: " + a.Title);
                a = Ask.Answer("slow", snap(3, 25, 30, 0, 10), 4, 22, 0);
                if (a.Lv != 0 || a.Acts[0][1] != "case:slow") bad.Add("all fine: " + a.Title + " / " + a.Acts[0][1]);
                a = Ask.Answer("drops", snap(3, 25, 30, 0, 10), 4, 22, 2);
                if (a.Lv != 1 || a.Title.IndexOf("2 times", StringComparison.Ordinal) < 0) bad.Add("two drops today: " + a.Title);
                if (Ask.Answer("down", snap(3, 25, 30, 0, 10), 4, 22, 0).Acts[0][1] != "guide:whats") bad.Add("no internet doesn't run the layer check");
                if (Ask.Answer("slow", new Snap { Offline = true }, double.NaN, double.NaN, 0).Lv != 2) bad.Add("offline isn't red");
                var wait = Ask.Answer("slow", new Snap(), double.NaN, double.NaN, 0);
                if (wait.Lv != 3 || wait.Facts.Any(f => f.Lv != 3)) bad.Add("nothing measured yet must not judge");
                a = Ask.Answer("slow", snap(3, 25, double.NaN, 0, 10), double.NaN, double.NaN, 0);
                if (a.Facts.Any(f => f.Value.IndexOf("NaN", StringComparison.Ordinal) >= 0)) bad.Add("a missing number shows NaN");
                /* the Ask window's voice line names only the cause the answer found (13 Dec: a busy PC got "thy provider doth dawdle") */
                Func<string, Ask.Reply, string> vk = (i, x) => AskWindow.VoiceKey(i, x, 0, false);
                if (vk("slow", Ask.Answer("slow", snap(3, 25, 30, 0, 99), 4, 22, 0)) != "pc.busy") bad.Add("voice: a busy PC on 'slow' isn't pc.busy");
                if (vk("game", Ask.Answer("game", snap(3, 25, 30, 0, 98), 4, 22, 0)) != "pc.busy") bad.Add("voice: a busy PC in a game isn't pc.busy");
                if (vk("slow", Ask.Answer("slow", snap(4, 200, 30, 0, 10), 4, 22, 0)) != "inet.slow") bad.Add("voice: slow past the router isn't inet.slow");
                if (vk("slow", Ask.Answer("slow", snap(90, 120, 30, 0, 10), 4, 22, 0)) != null) bad.Add("voice: a slow router got a provider line");
                if (vk("slow", Ask.Answer("slow", snap(3, 25, 30, 0, 10), 4, 22, 0)) != "all.good") bad.Add("voice: all fine isn't all.good");
                if (vk("pc", Ask.Answer("pc", snap(3, 25, 30, 0, 49), 4, 22, 0)) == "pc.busy") bad.Add("voice: a PC at 49% got the busy line (21 Dec bench)");
                if (vk("pc", Ask.Answer("pc", snap(3, 25, 30, 0, 99), 4, 22, 0)) != "pc.busy") bad.Add("voice: a PC at 99% isn't pc.busy");
                if (AskWindow.VoiceKey("slow", Ask.Answer("slow", snap(3, 25, 30, 0, 10), 4, 22, 0), 0, true) != "net.none") bad.Add("voice: offline isn't net.none");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
