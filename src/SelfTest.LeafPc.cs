// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1 Jan 2027, wrong verdicts about this PC: each healthy case gets its answer, and the real fault beside it still gets its own. Made-up inputs only
    static partial class SelfTest
    {
        static partial void LeafPcTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<string, Action<Action<string, object, object>>> Leaf = (name, body) => T("leaf pc: " + name, () =>
            {
                var bad = new List<string>(); body((what, got, want) => { if (!Equals(got, want)) bad.Add(what + ": " + got + ", should be " + want); });
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad.Take(8)));
            });
            Func<string, string, bool> has = (s, w) => s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
            Leaf("the speed test came over the link, so it can't be wider than it; USB 2.5GbE isn't USB 2", eq =>
            {
                var wifi = new HwSpecs.Specs { NicKind = "Wi-Fi", NicMbps = 1200 }; Func<double, int, double, string[]> say = (test, rate, disk) => HwTools.CapSay(wifi, test, rate, disk);
                eq("Wi-Fi near its top", say(800, 1200, 2000)[0], "1"); eq("it only may be", has(say(800, 1200, 2000)[2], "may be"), true); eq("866 and 490", say(490, 866, 2000)[0], "1"); eq("room to spare", say(200, 1200, 2000)[0], "0");
                eq("a link slower than the last test", has(say(800, 144, 2000)[2], "slower than it was"), true); eq("a disk that can't keep up", say(800, 2400, 50)[0], "2"); eq("no disk speed", say(200, 1200, double.NaN)[0], "3");
                var old = new HwSpecs.Specs { NicKind = "Cable", NicMbps = 100 }; eq("a 100 Mbps cable, filled", HwTools.CapSay(old, 95, -1, 2000)[0], "1"); eq("a gigabit cable, filled", HwTools.CapSay(new HwSpecs.Specs { NicKind = "Cable", NicMbps = 1000 }, 940, -1, 2000)[0], "0");
                foreach (var n in new[] { "Realtek USB 2.5GbE Family Controller", "USB2.5G Ethernet", "ASIX USB 3.0 to Gigabit", "Intel(R) Wi-Fi 6E" }) eq(n, HwTools.Usb2(n), false); foreach (var n in new[] { "ASIX USB2.0 to Fast Ethernet", "Realtek USB 2 Adapter", "USB 2.0 LAN" }) eq(n, HwTools.Usb2(n), true);
                eq("never tested", PcReport.NetFine(wifi, double.NaN)[0], "3"); eq("link not read", PcReport.NetFine(new HwSpecs.Specs { NicKind = "Cable" }, 300)[0], "3"); eq("both known", PcReport.NetFine(wifi, 300)[0], "0");
            });
            Leaf("graphics: Snapdragon is built in, a card full on purpose, lanes, a card that slows itself, the wrong card", eq =>
            {
                eq("Adreno", HwSpecs.BuiltIn("Snapdragon X Elite - X1E80100 - Qualcomm Adreno GPU", 0x4D4F4351, 0), true); eq("its other number", HwSpecs.BuiltIn("x", 0x5143, 0), true); eq("a real card", HwSpecs.BuiltIn("NVIDIA GeForce RTX 4070", 0x10DE, 12000), false); eq("0 of 0 MB", GpuNow.Spilled(0, 0, 0), false);
                Func<GpuNow.Snap> card = () => new GpuNow.Snap { Real = true, Name = "Card", DedTotalMb = 8192, DedUsedMb = 7700, SharedUsedMb = 200, Busy = 90, LinkGen = 4, LinkWidth = 16, MaxGen = 4, MaxWidth = 16, Held = "none" }; int lv;
                var s = card(); eq("full, nothing spilled", s.Short(), false); GpuNow.Verdict(s, out lv); eq("its verdict", lv, 0); eq("blame", has(GpuNow.Blame(s, "Game", out lv), "spills"), false); eq("holding", HwLive.Holding(null, null, null, s).Count, 0);
                s.SharedUsedMb = 2500; GpuNow.Verdict(s, out lv); eq("2.5 GB spilled", lv, 1); eq("blame, spilled", has(GpuNow.Blame(s, "Game", out lv), "spills"), true);
                s = card(); s.LinkGen = 1; s.Busy = 35; eq("a resting link", s.Narrow(false), false); s.Busy = 95; eq("an older generation", s.Narrow(false), false); s.LinkWidth = 4; eq("x4 of x16 at work", s.Narrow(false), true); eq("a laptop", s.Narrow(true), false); s.Integrated = true; eq("built in", s.Narrow(false), false);
                s = card(); s.Held = "hardware"; GpuNow.Verdict(s, out lv); eq("slows itself", lv, 1); eq("slows itself, holding", HwLive.Holding(null, null, null, s).Count, 1);
                eq("a browser on the small card", HwTools.WrongCard(new Dictionary<string, double> { { "chrome", 60 }, { "dwm", 40 } }), null); eq("a game on it", HwTools.WrongCard(new Dictionary<string, double> { { "chrome", 60 }, { "Game-Win64", 55 } }), "Game-Win64");
                eq("how busy not read", PcHealth.GpuRows(new GpuNow.Snap { Real = true }, new Dictionary<string, double>())[0][0], "3"); eq("idle", PcHealth.GpuRows(new GpuNow.Snap { Real = true, Busy = 0 }, new Dictionary<string, double>())[0][0], "0");
            });
            Leaf("a seller's honest words match, a wrong one doesn't", eq =>
            {
                Func<string, double, string, string, double, HwSpecs.Specs> pc = (cpu, ram, gpu, media, gb) => { var s = new HwSpecs.Specs { Cpu = cpu, RamGb = ram }; s.Gpus.Add(new HwSpecs.Gpu { Name = gpu }); s.Disks.Add(new HwSpecs.Disk { Gb = gb, Media = media, Bus = "NVMe", System = true }); return s; };
                var ultra = pc("Intel(R) Core(TM) Ultra 7 155H", 15.6, "NVIDIA GeForce RTX 3050 Laptop GPU", "SSD", 512); Func<string, HwSpecs.Specs, string> lv = (said, s) => string.Join("", HwTools.Seller(said, s).Select(r => r[0]));
                eq("all true", lv("Core Ultra 7, 16GB RAM, 512GB M2 SSD, RTX 3050", ultra), "0000"); eq("the card's own 4 GB", lv("RTX 3050 4GB, 16GB, 512 SSD", ultra), "000"); eq("one size beside the card", lv("RTX 3050 4GB", ultra), "30");
                eq("a wrong processor", lv("Core Ultra 9", ultra), "2"); eq("a wrong memory", lv("RTX 3050 4GB, 32GB", ultra), "20"); eq("a wrong disk", lv("1TB SSD", ultra), "2"); eq("1000 SSD", lv("1000 SSD", ultra), "2");
                eq("Ryzen AI", lv("Ryzen 9", pc("AMD Ryzen AI 9 HX 370 w/ Radeon 890M", 32, "AMD Radeon 890M", "SSD", 1000)), "0"); eq("M2", lv("M2, 8GB", pc("Apple M2", 8, "x", "SSD", 256)), "00"); eq("M2 that isn't", lv("M2 8GB", pc("Apple M1", 8, "x", "SSD", 256)), "02");
            });
            Leaf("hardware: nothing read isn't fine, a driver restart isn't a hardware error, one rule for disks and blue screens", eq =>
            {
                int lv; HwLive.Headline(HwLive.Holding(null, new HwLive.Facts(), new HwLive.Live(), null), out lv); eq("nothing read", lv, 3); var rows = HwLive.Rows("", new HwSpecs.Specs { Threads = 8 }, new HwLive.Facts(), new HwLive.Live(), null); eq("green rows", string.Join(",", rows.Where(r => r[0] == "0").Select(r => r[1])), "");
                HwLive.Headline(HwLive.Holding(null, new HwLive.Facts(), new HwLive.Live { Busy = 10, TotalMb = 16000, AvailMb = 9000 }, null), out lv); eq("a quiet PC", lv, 0);
                var h = HwLive.Holding(null, new HwLive.Facts { Whea = 0, GpuResets = 2 }, null, null); eq("driver restarts", h[0].Lv + (has(h[0].Text, "graphics driver restarted 2 times") ? " said" : h[0].Text), "1 said"); h = HwLive.Holding(null, new HwLive.Facts { Whea = 2, GpuResets = 0 }, null, null); eq("a hardware error", h[0].Lv + " " + has(h[0].Text, "2 hardware errors"), "2 True");
                eq("blue screens", string.Join(",", new[] { -1, 0, 1, 2 }.Select(Limits.BlueScreens)), "3,0,1,2"); var t0 = new DateTime(2026, 12, 20, 9, 0, 0); eq("one in the tool", PcMore.BsodRows(new List<Tuple<DateTime, int, string>> { Tuple.Create(t0, 1001, "0x9f") })[0][0], "1");
                var sp = new HwSpecs.Specs(); sp.Disks.Add(new HwSpecs.Disk { Name = "failing", Health = 2 }); eq("an unhealthy disk", HwLive.Rows("disk", sp, null, null, null).Last()[0], "2"); Func<int, int, string> er = (disk, reset) => string.Join("", HwLive.Rows("errors", null, new HwLive.Facts { DiskErrors = disk, DiskResets = reset }, null, null).Where(r => r[1].StartsWith("Disk", StringComparison.Ordinal)).Select(r => r[0])); eq("resets alone", er(0, 3), "01"); eq("disk errors", er(4, 0), "20");
                Func<int, int, List<Tuple<string, string, int>>> errs = (disk, reset) => new List<Tuple<string, string, int>> { Tuple.Create("disk", "disk errors", disk), Tuple.Create("reset", "disk controller resets", reset) }; eq("one level for disks", HwTools.DiskErrLv(errs(0, 3)) + "" + HwTools.DiskErrLv(errs(1, 3)) + HwTools.DiskErrLv(errs(0, 0)) + HwTools.DiskErrLv(errs(-1, -1)), "1200"); eq("back up now", has(HwTools.DiskErrSay(errs(1, 0)), "back up now") && !has(HwTools.DiskErrSay(errs(0, 1)), "back up now"), true);
                foreach (var p in new[] { "stornvme", "iaStorVD", "iaStorAVC", "rcraid" }) eq(p + " asked for", HwErrors.AsksPort(p), true); eq("its resets counted", HwErrors.Classify(new List<Tuple<DateTime, int, int, string, string>> { Tuple.Create(DateTime.Now.AddDays(-1), 129, 3, "iaStorVD", ""), Tuple.Create(DateTime.Now.AddDays(-1), 129, 3, "rcraid", "") }, false, "").DiskResets, 2);
                eq("0% isn't a speed", PcHealth.SpeedLv(0, 90) + " " + double.IsNaN(new HwLive.Live { Busy = 90, PerfPct = 0 }.HeldTo()), "3 True"); eq("40% is", PcHealth.SpeedLv(40, 90) + " " + new HwLive.Live { Busy = 90, PerfPct = 40 }.HeldTo(), "1 40");
                eq("speed under load", string.Join(",", new[] { HwTools.CpuLv(50, true), HwTools.CpuLv(50, false), HwTools.CpuLv(70, false), HwTools.CpuLv(95, false), HwTools.CpuLv(0, false) }), "1,2,1,0,3"); eq("wear", Limits.Wear(30) + "" + Limits.Wear(60) + Limits.Wear(85), "012"); eq("start-up apps", PcMore.StartupLevel(14, double.NaN, 0) + "" + PcMore.StartupLevel(16, double.NaN, 0), "01");
            });
            Leaf("memory: a second stick only where one fits; below its rated speed is named", eq =>
            {
                Func<int, int, string, bool, HwSpecs.Specs> pc = (sticks, slots, model, solder) => { var s = new HwSpecs.Specs { Model = model, RamGb = 16, Channels = sticks > 1 ? 2 : 1, RamSticks = sticks, Slots = slots, Soldered = solder }; for (int i = 0; i < sticks; i++) s.Rams.Add(new HwSpecs.Ram { Gb = 16 / sticks, Mts = 3200, RatedMts = 3200, Type = 26, Slot = "DIMM " + "AB"[i] + "1" }); return s; };
                Func<HwSpecs.Specs, string[]> judge = s => { var rows = HwTools.RamParts(s); HwTools.RamJudge(rows, s, 15, 5, false); return rows[0]; }; Func<HwSpecs.Specs, bool> advice = s => HwLive.Holding(s, null, null, null).Any(z => has(z.Text, "second"));
                var n100 = pc(1, 1, "Mini PC", false); var vm = pc(1, 0, "Virtual Machine", false); var free = pc(1, 2, "Desktop", false);
                eq("one slot", judge(n100)[0] + advice(n100), "0False"); eq("a virtual machine", judge(vm)[0] + advice(vm), "0False"); eq("a free slot", judge(free)[0] + advice(free), "1True"); eq("slots not reported", advice(pc(1, 0, "Desktop", false)), true);
                var slow = pc(2, 2, "Laptop", false); foreach (var r in slow.Rams) r.RatedMts = 3600; var v = judge(slow); eq("3200 of 3600", v[0] + has(v[2], "set up right") + has(v[2], "3200 of its rated 3600"), "1FalseTrue"); eq("as rated", judge(pc(2, 2, "Laptop", false))[0], "0");
            });
            Leaf("disk speed: the link's limit isn't the drive's, a data disk isn't told to move Windows, a cache isn't a fault", eq =>
            {
                var g4 = new HwSpecs.Disk { Bus = "NVMe", Media = "SSD", LinkGen = 4, LinkWidth = 4, MaxGen = 4, MaxWidth = 4 }; string why; double c4 = HwSpecs.DiskCeiling(g4, out why);
                Func<HwSpecs.Disk, double, double, double, double, double, bool, string[]> say = (d, ceil, rd, wr, lat, cliff, win) => { var rows = new List<string[]>(); HwTools.DiskJudge(rows, d, ceil, new HwTests.DiskResult { Key = "leaf-test", ReadMBs = rd, WriteMBs = wr, LatMs = lat, Gb = 1, CliffGb = cliff > 0 ? 2 : double.NaN, CliffMBs = cliff }, 5, false, win, false); return rows[0]; };
                eq("a low-cost SSD", say(g4, c4, 3200, 1300, 0.1, 0, true)[0], "0"); eq("800 MB/s", say(g4, c4, 3200, 800, 0.1, 0, true)[0], "1"); eq("a slow one", say(g4, c4, 3200, 200, 0.1, 0, true)[0], "2"); var sata = new HwSpecs.Disk { Bus = "SATA", Media = "SSD" }; eq("SATA at 80", say(sata, 550, 500, 80, 0.1, 0, true)[0], "2"); eq("an SSD that answers late", say(sata, 550, 500, 480, 9, 0, true)[0], "2");
                var hdd = new HwSpecs.Disk { Bus = "SATA", Media = "HDD", Rpm = 7200 }; var v = say(hdd, 160, 150, 140, 12, 0, false); eq("a data disk", v[0] + has(v[2], "Windows"), "0False"); v = say(hdd, 160, 150, 140, 12, 0, true); eq("Windows on it", v[0] + has(v[2], "Moving Windows"), "1True"); v = say(hdd, 160, 20, 15, 12, 0, false); eq("a failing data disk", v[0] + has(v[2], "slower than its kind"), "2True");
                v = say(g4, c4, 3200, 1300, 0.1, 90, true); eq("the cache runs out", v[0], "1"); eq("a USB disk", say(new HwSpecs.Disk { Bus = "USB" }, double.NaN, 90, 80, 12, 0, false)[0], "3");
            });
            Leaf("History: one big download isn't a trend, a list that couldn't be read isn't empty, a full data drive isn't Windows' problem", eq =>
            {
                Func<int, double, string[]> r = (ago, gb) => new[] { DateTime.Today.AddDays(-ago).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Disk C:", ((long)(gb * (1L << 30))).ToString(CultureInfo.InvariantCulture) }; Func<double, int, double[], int> days = (now, n, gb) => Daily.DaysLeft(gb.Select((g, i) => r(n - i, g)).ToList(), (long)(now * (1L << 30)));
                eq("one 100 GB game", days(60, 7, new double[] { 160, 160, 160, 160, 160, 160, 160 }), -1); eq("10 GB every day", days(40, 7, new double[] { 110, 100, 90, 80, 70, 60, 50 }), 4); eq("a game on top of it", days(30, 7, new double[] { 200, 190, 180, 170, 160, 150, 140 }), 3);
                eq("space by drive", PcHealth.SpaceLv(2, true, false) + "" + PcHealth.SpaceLv(2, false, false) + PcHealth.SpaceLv(2, false, true) + PcHealth.SpaceLv(1, true, false), "2011");
                Daily.Testing = true; Daily.ResetForTest();
                try
                {
                    Func<string[], List<string[]>> list = a => a.Select(n => new[] { n == "?" ? "3" : "0", n == "?" ? "Drivers" : n, n == "?" ? "couldn't be read" : "fine", "", n == "?" ? "u" : "w" }).ToList();
                    Daily.Note("drivers", list(new[] { "App A", "App B" })); eq("unreadable", string.Join("|", Daily.Note("drivers", list(new[] { "?" }))), ""); eq("partly read", string.Join("|", Daily.Note("drivers", list(new[] { "App A", "?" }))), ""); eq("read again", string.Join("|", Daily.Note("drivers", list(new[] { "App A", "App B" }))), ""); eq("really gone", string.Join("|", Daily.Note("drivers", list(new[] { "App A" }))), "Gone: App B"); eq("really new", Daily.Note("drivers", list(new[] { "App A", "App C" })).Count, 1);
                }
                finally { Daily.ResetForTest(); Daily.Testing = false; }
            });
            Leaf("it felt slow: a well-filled memory isn't short, and a PC whose counters are off isn't cleared", eq =>
            {
                Func<Func<PcRecord.Pt>, PcRecord.Capture> j = p => PcRecord.Judge(Enumerable.Range(0, 20).Select(i => { var x = p(); x.T = DateTime.Now.AddSeconds(-5 * (20 - i)); return x; }).ToList(), DateTime.Now);
                Func<double, double, double, PcRecord.Pt> pt = (mem, commit, pages) => new PcRecord.Pt { Cpu = 10, Mem = mem, Commit = commit, Faults = pages, Busy = 5, DiskMs = 2, Perf = 100, Dpc = 1, Net = 20, Gw = 3 };
                eq("92% used, nothing read back", j(() => pt(92, 60, 0)).Who == "pc", false); eq("95% and pages read back", j(() => pt(95, 80, 900)).Who, "pc"); eq("the promise is full", j(() => pt(80, 95, 0)).Who, "pc");
                Func<double, PcRecord.Pt> off = net => new PcRecord.Pt { Cpu = 10, Mem = 40, Busy = double.NaN, DiskMs = double.NaN, Faults = double.NaN, Perf = double.NaN, Dpc = double.NaN, Net = net, Gw = 3 }; var c = j(() => off(900)); eq("counters off", c.PcBlind + " " + has(c.Text, "itself was fine"), "True False"); eq("counters on", j(() => pt(40, 40, 0)).PcBlind, false);
            });
            Leaf("Wi-Fi bands that couldn't be seen, the lid, heat only when it is heat", eq =>
            {
                Func<string, string, int, string, WlanApi.Bss> b = (mac, band, rssi, name) => new WlanApi.Bss { Bssid = mac, Band = band, Rssi = rssi, Ssid = name }; var me = new WlanApi.Now { Ssid = "home", Bssid = "02:00:00:00:00:01", Channel = "6", State = "connected" }; var mine = b("02:00:00:00:00:01", "2.4 GHz", -50, "home"); Func<WlanApi.Bss[], string> lv = a => PcKnows.BandRow(me, a.ToList())[0];
                eq("an empty list", lv(new WlanApi.Bss[0]), "3"); eq("only 2.4 GHz heard", lv(new[] { mine }), "3"); eq("too far on 5", lv(new[] { mine, b("02:00:00:00:00:02", "5 GHz", -80, "home") }), "0"); eq("strong on 5", lv(new[] { mine, b("02:00:00:00:00:02", "5 GHz", -55, "home") }), "1");
                Func<string, int, string> woke = (text, type) => PcKnows.WakeRows(new List<PcKnows.Wake> { new PcKnows.Wake { Woke = new DateTime(2026, 12, 20, 2, 0, 0), Type = type, Text = text } }, false)[0][0]; foreach (var n in new[] { "ACPI Lid", "ACPI Power Button", "ACPI Sleep Button", "Bouton marche/arrêt ACPI" }) eq(n, woke(n, 5), "0"); eq("a network card", woke("Intel(R) Ethernet Connection", 5), "1"); eq("a task", woke("ACPI Lid report", 6), "1");
                Func<string, string, string> heat = (l, v) => PcKnows.HeatRow(new List<string[]> { new[] { l, "Verdict", v, "", "m" }, new[] { "1", "Power", "on battery", "", "w" } })[0]; eq("on battery", heat("1", "Held back: it averaged 55% - it's on battery."), "3"); eq("by heat", heat("2", "Held back - a firmware limit, for heat or power."), "1"); eq("not held", heat("0", "full speed"), "0"); eq("not measured", heat("3", ""), "3");
            });
            Leaf("a broker that refused, or wasn't asked; a stuck document on any Windows", eq =>
            {
                eq("all refused", PageKeep.LineLv(new PageKeep.LineDay { Tried = 10, Refused = 10 }), 3); eq("no answer", PageKeep.LineLv(new PageKeep.LineDay { Tried = 10, Lost = 10 }), 2); var dead = new PageKeep.LineDay { Tried = 10, Lost = 10 }; eq("this PC offline", PageKeep.Heard(dead, () => false), null); eq("this PC online", PageKeep.Heard(dead, () => true), dead); var good = new PageKeep.LineDay { Tried = 10, Ms = 20 }; eq("it answered", PageKeep.Heard(good, () => false), good);
                eq("paused, in French", PcMore.Stuck(1, "Suspendu"), true); eq("an error", PcMore.Stuck(2, "Fehler"), true); eq("by its word alone", PcMore.Stuck(0, "Error"), true); eq("printing", PcMore.Stuck(16, "Impression"), false); eq("waiting", PcMore.Stuck(8, ""), false);
            });
            Leaf("parts: links, USB power, disk waits, runtimes side by side", eq =>
            {
                Func<int, int, int, int, bool, string> link = (g, w, mg, mw, gpu) => PcInside.LinkRow("x", g, w, mg, mw, gpu)[0]; eq("a resting card", link(1, 16, 4, 16, true), "3"); eq("a 4.0 drive in a 3.0 slot", link(3, 4, 4, 4, false), "3"); eq("a drive on 2 lanes", link(4, 2, 4, 4, false), "1"); eq("as it should", link(4, 4, 4, 4, false), "0");
                eq("a hub's port", PcInside.HubMa(3) + " " + PcInside.HubMa(2), "150 100"); eq("stalls", PcInside.StallLv(0) + "" + PcInside.StallLv(1) + PcInside.StallLv(2), "012"); eq("waits", PcInside.WaitLv(600, 1) + "" + PcInside.WaitLv(600, 5) + PcInside.WaitLv(30, 0) + PcInside.WaitLv(4, 0), "1210");
                string dir = Path.Combine(Path.GetTempPath(), "am-leafpc-" + Guid.NewGuid().ToString("N")), vc = Path.Combine(dir, "x86_microsoft.vc90.crt_1fc8b3b9a1e18e3b_9.0.1_none_0");
                try { Directory.CreateDirectory(vc); File.WriteAllText(Path.Combine(vc, "msvcr90.dll"), ""); eq("in the store", PcInside.SideBySide("MSVCR90.dll", false, dir) != null, true); eq("not for 64-bit", PcInside.SideBySide("msvcr90.dll", true, dir), null); eq("another name", PcInside.SideBySide("libfoo.dll", false, dir), null); eq("2005 isn't there", PcInside.SideBySide("msvcr80.dll", false, dir), null); }
                finally { Directory.Delete(dir, true); }
            });
            Leaf("storage: a real disk with a cloud's name is checked, and a short walk says nothing is new", eq =>
            {
                eq("a cloud's own drive", Storage.CloudLike("Google Drive", "FAT32") && !Storage.DiskVolume(@"\Device\Volume{0}"), true); eq("a disk named like one", Storage.DiskVolume(@"\Device\HarddiskVolume5"), true); eq("a Linux file system", Storage.CloudLike("", "ext4"), true); eq("not known", Storage.DiskVolume(""), false);
                const long GB = 1L << 30; Func<DriveCheck.History> h = () => { var x = new DriveCheck.History(); x.Checks.Add(new[] { 1L, 100 * GB, 500 * GB }); x.Checks.Add(new[] { 2L, 130 * GB, 500 * GB }); x.Before["C:\\Games"] = 20 * GB; x.Now["C:\\Games"] = 50 * GB; x.Now["C:\\Games\\big"] = 15 * GB; return x; };
                var full = h(); eq("a new folder", DriveCheck.Delta(full, "C:\\Games\\big"), (long?)(15 * GB)); var lean = h(); lean.BeforeLean = true; eq("the walk before was short", DriveCheck.Delta(lean, "C:\\Games\\big"), null); eq("in both lists", DriveCheck.Delta(lean, "C:\\Games"), (long?)(30 * GB));
            });
        }
    }
}
