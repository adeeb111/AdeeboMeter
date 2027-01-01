// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1.1.9 (19 Dec): what Windows knows (PcKnows), the daily soft run (SoftRun), Walk my home (HomeWalk) and Home's finding -
    // each rule against made-up answers.
    static partial class SelfTest
    {
        static partial void KnowsTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            T("full speed: a 100 Mb/s cable, a slow screen, 2.4 GHz beside a strong 5 GHz and a USB 3 drive in a slow port are amber", () =>
            {
                var bad = new List<string>();
                if (PcKnows.CableRow(100)[0] != "1" || PcKnows.CableRow(1000)[0] != "0" || PcKnows.CableRow(double.NaN)[0] != "3") bad.Add("cable");
                var s = PcKnows.ScreenRows(new List<PcKnows.ScreenMode> { new PcKnows.ScreenMode { W = 2560, H = 1440, Hz = 60, MaxHz = 144 }, new PcKnows.ScreenMode { W = 1920, H = 1080, Hz = 59, MaxHz = 60 } });
                if (s[0][0] != "1" || s[0][2].IndexOf("144", StringComparison.Ordinal) < 0 || s[1][0] != "0") bad.Add("screens (59 Hz is 60 Hz)");
                Func<int, int, List<WlanApi.Bss>> air = (r24, r5) => new List<WlanApi.Bss> { new WlanApi.Bss { Bssid = "aa", Ssid = "Home", Band = "2.4 GHz", Rssi = r24 }, new WlanApi.Bss { Bssid = "bb", Ssid = "Home", Band = "5 GHz", Rssi = r5 }, new WlanApi.Bss { Bssid = "cc", Ssid = "Next door", Band = "5 GHz", Rssi = -30 } };
                var me = new WlanApi.Now { Bssid = "AA", Ssid = "Home", State = "connected" };
                if (PcKnows.BandRow(me, air(-50, -55))[0] != "1" || PcKnows.BandRow(me, air(-50, -80))[0] != "0") bad.Add("band (a neighbour's 5 GHz isn't yours)");
                var u = PcKnows.UsbRows(new List<string[]> { new[] { "3", "Power budget", "every device fits", "", "w" }, new[] { "1", "  Port 2: Fast Drive", "USB 2 (480 Mb/s) · " + PcInside.SlowPort, "", "w" }, new[] { "3", "  Port 3: Mouse", "USB 1 low speed (1.5 Mb/s)", "", "w" } });
                if (u.Count != 1 || u[0][0] != "1" || !u[0][2].StartsWith("Fast Drive is in a slow port", StringComparison.Ordinal)) bad.Add("usb");
                if (PcKnows.FullVerdict(u, false)[0] != "1" || PcKnows.FullVerdict(new List<string[]> { new[] { "3", "x", "", "", "u" } }, false)[0] != "3") bad.Add("verdict: nothing read is never full speed");
                end(bad);
            });
            T("charger: a steady drain or a kept fall is a weak charger; a laptop drifting to its 80% limit isn't", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 19, 12, 0, 0);
                if (!PcKnows.Drained(62, 49, 1.6) || PcKnows.Drained(100, 80, 3) || PcKnows.Drained(60, 55, 1) || PcKnows.Drained(60, 40, 9)) bad.Add("the drain rule");
                if (PcKnows.ChargerRows(true, 50, new List<double> { 5, 6, 5, 5 }, null, now)[0][0] != "1") bad.Add("draining now");
                if (PcKnows.ChargerRows(true, 50, new List<double> { 5, 0, 5, 5 }, null, now)[0][0] != "0") bad.Add("one reading without a drain clears it");
                if (PcKnows.ChargerRows(true, 50, new List<double>(), null, now)[0][0] != "3") bad.Add("no meter is unknown, never fine");
                if (PcKnows.ChargerRows(false, 50, new List<double>(), new[] { now.AddDays(-3).ToString("o"), "62", "49", "95" }, now)[0][0] != "1" || PcKnows.ChargerRows(false, 50, new List<double>(), new[] { now.AddDays(-40).ToString("o"), "62", "49", "95" }, now)[0][0] != "3") bad.Add("the kept fall (30 days)");
                end(bad);
            });
            T("wake-ups: Windows' event read, the power button at night isn't a mystery, modern standby says so", () =>
            {
                var bad = new List<string>(); Func<DateTime, int, string, PcKnows.Wake> ev = (t, type, text) => PcKnows.ParseWake("<Event><EventData><Data Name='SleepTime'>" + t.AddHours(-4).ToUniversalTime().ToString("o") + "</Data><Data Name='WakeTime'>" + t.ToUniversalTime().ToString("o") + "</Data><Data Name='WakeSourceType'>" + type + "</Data><Data Name='WakeSourceText'>" + text + "</Data></EventData></Event>");
                var d = new DateTime(2026, 12, 18, 3, 12, 0, DateTimeKind.Local); var w = ev(d, 5, "Mouse &amp; keyboard"); var net = ev(d, 5, "Ethernet adapter");
                if (w == null || w.Woke != d || w.Text != "Mouse & keyboard" || Math.Abs((w.Woke - w.Slept).TotalHours - 4) > 0.01) bad.Add("parse");
                if (PcKnows.ParseWake("<Event/>") != null || PcKnows.ParseWake(null) != null) bad.Add("junk");
                var rows = PcKnows.WakeRows(new List<PcKnows.Wake> { net, ev(d.AddDays(-1), 1, ""), ev(d.AddHours(9), 5, "Mouse") }, false);
                if (rows[0][0] != "1" || !rows[0][2].StartsWith("woke 1 time at night", StringComparison.Ordinal)) bad.Add("verdict: " + rows[0][2]);
                foreach (var dev in new[] { w.Text, "HID-compliant mouse", "USB Root Hub (USB 3.0)", "Intel(R) USB 3.20 eXtensible Host Controller", "HID Keyboard Device", "Souris HID" }) { var q = PcKnows.WakeRows(new List<PcKnows.Wake> { ev(d, 5, dev) }, false); if (q[0][0] != "3" || q[0][2].Contains("by itself") || q.Any(r => r[0] == "1") || !q[1][2].Contains(dev)) bad.Add("maybe you, " + dev + ": " + q[0][2]); }
                /* Windows names a device and also records the mouse: the device stays, and it was you */
                Func<int, string, int, List<string[]>> both = (type, dev, sec) => PcKnows.WakeRows(PcKnows.Merge(new List<PcKnows.Wake> { ev(d, type, dev) }, new List<PcKnows.Wake> { PcKnows.ParseExit("<Data Name='Reason'>32</Data>", d.AddSeconds(sec)) }), true);
                var m = both(5, "Ethernet adapter", 2); if (m.Count != 2 || m[0][0] != "0" || !m[0][2].StartsWith("only you", StringComparison.Ordinal) || !m[1][2].Contains("the mouse") || !m[1][2].Contains("Ethernet adapter") || m[1][0] != "3") bad.Add("named and touched: " + m[0][2] + " | " + m[1][2]);
                m = both(5, "HID-compliant mouse", 2); if (m.Count != 2 || m[0][0] != "0" || m[1][2] != "the mouse") bad.Add("the mouse twice: " + m[1][2]);
                m = both(6, "UpdateOrchestrator", 2); if (m[0][0] != "1" || !m[0][2].Contains("a scheduled task")) bad.Add("a task, then you: " + m[0][2]);
                m = both(5, "Ethernet adapter", 60); if (m.Count != 3 || m[0][0] != "1") bad.Add("touched a minute later: " + m[0][2]);
                if (PcKnows.WakeRows(new List<PcKnows.Wake>(), true)[0][4] != "i" || PcKnows.WakeRows(new List<PcKnows.Wake> { ev(d.AddDays(-1), 1, "") }, false)[0][0] != "0") bad.Add("quiet nights");
                end(bad);
            });
            T("headset, camera and extensions: hands-free is phone quality, app names are plain, every-page access is found", () =>
            {
                var bad = new List<string>();
                if (!PcKnows.PhoneQuality(new PcKnows.Mic { Name = "Headset", Bus = "BTHHFENUM" }) || PcKnows.PhoneQuality(new PcKnows.Mic { Name = "Microphone Array", Bus = "INTELAUDIO", Hz = 16000 }) || PcKnows.PhoneQuality(null)) bad.Add("phone quality");
                if (PcKnows.HeadsetRows(null, null)[0][0] != "3") bad.Add("no microphone");
                if (PcKnows.AppOf("C:#Program Files#Zoom#bin#Zoom.exe", true) != "Zoom" || PcKnows.AppOf("Microsoft.WindowsCamera_8wekyb3d8bbwe", false) != "Windows Camera" || PcKnows.AppOf("MSTeams_8wekyb3d8bbwe", false) != "Teams") bad.Add("app names: " + PcKnows.AppOf("Microsoft.WindowsCamera_8wekyb3d8bbwe", false));
                long t0 = new DateTime(2026, 12, 19, 9, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
                if (PcKnows.UseOf("webcam", "x", false, 0, 0) != null || !PcKnows.UseOf("webcam", "x", false, t0, 0).Now || PcKnows.UseOf("webcam", "x", false, t0, t0 + 10000000).Now || PcKnows.UseOf("webcam", "x", false, t0, -1).Now) bad.Add("in use now only when Windows says it hasn't stopped");
                var e = PcKnows.ChromeExt("Chrome", "id", "{\"name\":\"__MSG_appName__\",\"default_locale\":\"en\",\"host_permissions\":[\"*://*/*\"]}", l => l == "en" ? "{\"appname\":{\"message\":\"Blocker\"}}" : null);
                if (e == null || e.Name != "Blocker" || !e.AllPages) bad.Add("chrome extension");
                var one = PcKnows.ChromeExt("Chrome", "id", "{\"name\":\"One site\",\"content_scripts\":[{\"matches\":[\"https://example.com/*\"]}]}", l => null); if (one == null || one.AllPages) bad.Add("one site isn't every page");
                if (PcKnows.ChromeExt("Chrome", "id", "{\"name\":\"T\",\"theme\":{}}", l => null) != null || PcKnows.ChromeExt("Chrome", "id", "not json", l => null) != null) bad.Add("themes and junk are left out");
                var asked = new List<string>(); PcKnows.ChromeExt("Chrome", "id", "{\"name\":\"__MSG_a__\",\"default_locale\":\"..\\\\..\\\\x\"}", l => { asked.Add(l); return null; }); if (asked.Count > 0) bad.Add("a locale name can't climb out of its folder");
                var ff = PcKnows.FirefoxExts("{\"addons\":[{\"id\":\"a\",\"type\":\"extension\",\"location\":\"app-profile\",\"active\":true,\"defaultLocale\":{\"name\":\"Fox\"},\"userPermissions\":{\"origins\":[\"<all_urls>\"]}},{\"id\":\"b\",\"type\":\"extension\",\"location\":\"app-builtin\"}]}");
                if (ff.Count != 1 || ff[0].Name != "Fox" || !ff[0].AllPages) bad.Add("firefox");
                if (PcKnows.ExtRows(new List<PcKnows.Ext>(), false)[0][4] != "u") bad.Add("no browser is unknown");
                end(bad);
            });
            T("soft run: oldest answer first, fresh ones left alone, an hour you pick", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 19, 13, 0, 0); var at = new Dictionary<string, DateTime?> { { "new", null }, { "old", now.AddDays(-2) }, { "today", now.AddHours(-3) }, { "ahead", now.AddDays(2) } };
                var due = SoftRun.Due(at.Keys, id => at[id], now, -1); if (string.Join(",", due) != "new,old,ahead") bad.Add("away: " + string.Join(",", due));
                if (SoftRun.Due(at.Keys, id => at[id], now, 18).Count != 0) bad.Add("ran before the hour");
                if (!SoftRun.Due(at.Keys, id => at[id], now, 12).Contains("today") || SoftRun.Due(at.Keys, id => at[id], now, 7).Contains("today")) bad.Add("an answer from before today's hour isn't today's");
                {   /* 22 Dec: a PC never idle still has a day-old answer refreshed, oldest first, and today's left alone */
                    var lt = new Dictionary<string, DateTime?> { { "fresh", now.AddHours(-23) }, { "old", now.AddHours(-30) }, { "never", null } };
                    if (string.Join(",", SoftRun.Late(lt.Keys, id => lt[id], now)) != "never,old") bad.Add("catch-up: " + string.Join(",", SoftRun.Late(lt.Keys, id => lt[id], now)));
                }
                if (SoftRun.Jobs.Select(j => j.Id).Distinct().Count() != SoftRun.Jobs.Count) bad.Add("a job twice");
                string g = FullView.ToolGroupsCheck(); if (g != "") bad.Add("no such Toolbox group: " + g);
                end(bad);
            });
            T("security: the page opens with the circle and the locks from the kept answers", () =>
            {
                var bad = new List<string>(); var d = FullView.SecLocksOnly(id => id == "av" ? new List<string[]> { new[] { "0", "Antivirus", "on", "", "w" } } : id == "fw" ? new List<string[]> { new[] { "2", "Firewall", "off", "", "w" } } : null);
                if (!d.Waiting || d.Locks.Count(v => v == 0) != 1 || d.Locks.Count(v => v == 2) != 1 || d.Locks.Count(v => v == 3) != d.Locks.Length - 2 || d.Fix.Count != 1) bad.Add("locks: " + string.Join(",", d.Locks));
                end(bad);
            });
            T("kept pages: a kept answer opens the page as it is, however old; only missing or Check again reads", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 21, 18, 0, 0);
                if (PageKeep.Plan(now.AddHours(-3), false) != 0 || PageKeep.Plan(now.AddDays(-12), false) != 0) bad.Add("a kept answer is read again on opening");
                if (PageKeep.Plan(DateTime.MinValue, false) != 2) bad.Add("nothing kept");
                if (PageKeep.Plan(now.AddHours(-1), true) != 1) bad.Add("Check again");
                if (!FullView.KeptText(now.AddHours(-2), false, now).Contains(Checkups.Ago(now.AddHours(-2))) || !FullView.KeptText(now.AddDays(-3), false, now).Contains(L.T("may be out of date")) || FullView.KeptText(now.AddHours(-3), false, now).Contains(L.T("may be out of date"))) bad.Add("the time line: " + FullView.KeptText(now.AddHours(-2), false, now));
                end(bad);
            });
            T("soft run: every page's check over 2 seconds is a job, or says why not (SoftPages)", () =>
            {
                var bad = new List<string>(); var jobs = SoftRun.Jobs.Select(j => j.Id).ToList(); string s = SoftPages.Check(FullView.AllPages(), jobs, SoftPages.Rows); if (s != "") bad.Add(s);
                if (FullView.AllPages().Count < 35) bad.Add("only " + FullView.AllPages().Count + " pages seen");
                if (!SoftPages.Check(new[] { "care", "newpage" }, jobs, SoftPages.Rows).Contains("newpage")) bad.Add("a new page got by without a line");
                if (!SoftPages.Check(new string[0], jobs.Where(j => j != "page:doctor").ToList(), SoftPages.Rows).Contains("page:doctor")) bad.Add("a job taken away wasn't seen");
                if (!SoftPages.Check(new string[0], jobs.Concat(new[] { "page:zq9" }).ToList(), SoftPages.Rows).Contains("page:zq9")) bad.Add("a page job no page lists wasn't seen");
                foreach (var id in PageKeep.FromHistory.Where(z => z != "mynet" && z != "gpu" && z != "dest")) if (!jobs.Contains(PageKeep.Prefix + id)) bad.Add(id + " isn't a job");
                end(bad);
            });
            T("kept pages: Doctor, Internet traffic, Passport, My security and the rest come back whole from their kept row", () =>
            {
                var bad = new List<string>(); var at = DateTime.Now.AddHours(-5); Func<object, ToolMemory.Res> res = o => new ToolMemory.Res { Id = "page:t", At = at, Rows = PageKeep.Rows(o) };
                var dr = new Doctor.Result { At = at, DataDays = 9 }; dr.Days.Add(new UpdateBreak.DayStat { D = DateTime.Today, Drops = 3, Ping = 21.5 }); var c1 = new Doctor.Item { T = at, Kind = "driver", What = "Test driver", F = new UpdateBreak.Finding { Lv = 1, Text = "worse since" } }; dr.Changes.Add(new Doctor.Item { T = at, Kind = "app", What = "Zoom" }); dr.Changes.Add(c1); dr.Suspect = c1;
                var d = PageKeep.ToDoctor(PageKeep.Unrow<PageKeep.Doc>(res(PageKeep.Of(dr)))); if (d == null || d.Days.Count != 1 || d.Days[0].Drops != 3 || d.Changes.Count != 2 || d.Suspect != d.Changes[1] || d.Suspect.F.Text != "worse since") bad.Add("doctor");
                var mv = new MyNet.View { State = MyNet.State.Done, Samples = 1, Unique = 7, Active = 2, Started = at, Ended = at }; mv.Places.Add(new MyNet.Place { Cc = "CA", Flows = 7, Active = 2, Apps = new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>("Edge", 7) }, Ips = new List<string> { "203.0.113.9" } }); mv.Apps.Add(new MyNet.AppRow { Name = "Edge", Flows = 7 }); mv.Top.Add(new MyNet.Addr { Ip = "203.0.113.9" });
                var raw = res(PageKeep.Of(mv)); if (raw.Rows[0][2].Contains("203.0.113.9")) bad.Add("an address was kept"); var n = PageKeep.ToNet(PageKeep.Unrow<PageKeep.NetView>(raw), at); if (n == null || n.Places.Count != 1 || n.Places[0].Apps[0].Value != 7 || n.Apps[0].Name != "Edge" || n.Ended != at) bad.Add("internet traffic");
                var ca = MyNet.Carry(mv, 5, 0); if (ca.Old != at || ca.Places.Count != 1 || !ca.Running || ca.Samples != 0 || mv.Old != DateTime.MinValue) bad.Add("a new watch emptied the last one's lists"); if (MyNet.Carry(new MyNet.View(), 5, 0).Old != DateTime.MinValue) bad.Add("a first watch has an earlier one");
                var p = new AppPassport.P { App = new Storage.App { Name = "Zoom", Publisher = "Z" }, Startup = false, Hours = 4.5, At = at }; p.Exes.Add("zoom.exe"); p.Ports.Add(443); p.Look.Add("x");
                var pk = PageKeep.Unrow<PageKeep.Passes>(res(PageKeep.Add(null, p))); var q = pk == null ? null : PageKeep.PassOf(pk.List, new Storage.App { Name = "Zoom", Publisher = "Z" }); if (q == null || q.Startup != false || !q.Exes.Contains("ZOOM.EXE") || q.Ports.Count != 1 || q.Hours != 4.5) bad.Add("passport");
                var by = PageKeep.ToBytes(PageKeep.Unrow<PageKeep.Bytes>(res(new PageKeep.Bytes { Net = "Home", Day = new List<AppBytes.Row> { new AppBytes.Row { Name = "Edge", Down = 5 } }, Week = new List<AppBytes.Row> { new AppBytes.Row { Name = "Edge", Down = 9 } } })), DateTime.Now.AddDays(-2)); if (by == null || by.Days[1].Count != 1 || by.Days[1][0].Down != 9 || by.Days[0].Count != 0) bad.Add("data by app: two days ago's today is still shown as today");
                var gs = new GpuNow.Snap { Real = true, Full = true, Name = "Test GPU", Busy = 12, At = at }; gs.Eng["3D"] = 12; gs.Apps.Add(new GpuNow.App { Name = "game" }); var g2 = PageKeep.ToGpu(PageKeep.Unrow<PageKeep.Gpu>(res(PageKeep.Of(gs))), at); if (g2 == null || g2.Eng["3D"] != 12 || g2.Apps.Count != 1 || g2.Busy != 12) bad.Add("gpu");
                var ds = new DestResult { Target = "example.com", Input = "example.com", Verdict = "ok", Level = 0, Done = true }; ds.Lv[0] = 0; ds.Val[0] = "1 ms"; ds.AddCard("DNS", new List<string[]> { new[] { "a", "b" } }); var d2 = PageKeep.ToDest(PageKeep.Unrow<PageKeep.Dest>(res(PageKeep.Of(ds))), at); if (d2 == null || d2.Val[0] != "1 ms" || d2.CardsCopy().Count != 1 || d2.At != at) bad.Add("destination");
                var us = new Dictionary<string, FullView.AppUse> { { "k", new FullView.AppUse { Hours = 2, Net = 1L << 40, Why = "w" } } }; var u2 = PageKeep.Unrow<PageKeep.Uses>(res(PageKeep.Of(us, at))); if (u2 == null || u2.List.Count != 1 || u2.List[0].Use.Net != 1L << 40 || u2.List[0].Key != "k") bad.Add("apps' use");
                end(bad);
            });
            T("kept pages: deleted history stays deleted, recording off keeps nothing, every app counted, the newest wins, open now is now", () =>
            {
                var bad = new List<string>(); string id = PageKeep.Prefix + "zqtest"; var row = new List<string[]> { new[] { "3", "kept page", "{}", "", "i" } };
                try
                {
                    ToolMemory.Get(id, "", 1); int before = ToolMemory.Epoch; ToolMemory.Put(id, null, row, before); if (ToolMemory.Get(id, "", 5) == null) bad.Add("a read isn't kept");
                    ToolMemory.Forget(new[] { id }); if (ToolMemory.Get(id, "", 5) != null) bad.Add("not deleted");
                    ToolMemory.Put(id, null, row, before); if (ToolMemory.Get(id, "", 5) != null) bad.Add("a read begun before the deletion came back after it");
                    ToolMemory.Put(id, null, row, ToolMemory.Epoch); if (ToolMemory.Get(id, "", 5) == null) bad.Add("a read begun after the deletion isn't kept");
                }
                finally { ToolMemory.Forget(new[] { id }); }
                if (!PageKeep.FromHistory.Contains("bytes")) bad.Add("data by app is kept with recording off");
                bool wasH = Cfg.History; try { Cfg.History = false; if (SoftRun.Recorded()) bad.Add("recording off"); foreach (var z in PageKeep.FromHistory) { var j = SoftRun.Jobs.FirstOrDefault(q => q.Id == PageKeep.Prefix + z); if (j != null && j.Do(M, new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(5) }) != null) bad.Add(z + ": the soft run still reads it with recording off"); } } finally { Cfg.History = wasH; }
                var v = new AppBytes.View { State = AppBytes.State.Ready, At = DateTime.Now.AddHours(-1) }; for (int i = 0; i < 137; i++) v.Days[2].Add(new AppBytes.Row { Name = "app" + i, Down = 1000 + i, Up = i });
                var back = PageKeep.ToBytes(PageKeep.Unrow<PageKeep.Bytes>(new ToolMemory.Res { Rows = PageKeep.Rows(PageKeep.Of(v)) }), DateTime.Now);
                if (back == null || back.Days[2].Count != 137 || back.Days[2].Sum(z => z.All) != v.Days[2].Sum(z => z.All)) bad.Add("data by app: the kept total is lower than Windows'"); else if (Math.Abs((back.At - v.At).TotalSeconds) > 1) bad.Add("data by app: the time kept isn't when Windows was asked");
                var newer = new AppBytes.View { State = AppBytes.State.Ready, At = DateTime.Now }; var off = new AppBytes.View { State = AppBytes.State.Offline, At = DateTime.Now };
                if (FullView.DbaPick(v, newer) != newer || FullView.DbaPick(newer, v) != newer || FullView.DbaPick(off, v) != v || FullView.DbaPick(v, null) != v) bad.Add("data by app: an older answer is shown over a newer one");
                var now = DateTime.Now; Func<MyNet.State, int, double, double, MyNet.View> mv = (st, n, ended, old) => new MyNet.View { State = st, Samples = n, Ended = ended < 0 ? DateTime.MinValue : now.AddSeconds(-ended), Old = old < 0 ? DateTime.MinValue : now.AddSeconds(-old) };
                if (!Mcp.OpenIsNow(mv(MyNet.State.Observing, 3, -1, -1), now) || !Mcp.OpenIsNow(mv(MyNet.State.Done, 1, 2, -1), now)) bad.Add("a live look isn't called open now");
                if (Mcp.OpenIsNow(mv(MyNet.State.Done, 1, 3600, -1), now) || Mcp.OpenIsNow(mv(MyNet.State.Observing, 0, -1, 3600), now) || Mcp.OpenIsNow(mv(MyNet.State.Done, 1, 2, 3600), now)) bad.Add("connections from earlier are called open now");
                if (!FullView.BreakPast(2, now.AddSeconds(-90), now) || FullView.BreakPast(2, now.AddSeconds(-5), now) || FullView.BreakPast(0, now.AddHours(-3), now)) bad.Add("break: an earlier problem in the colour of one now");
                end(bad);
            });
            T("kept pages: Doctor, Health, My security, Checkup and Where's the break? show the last view until the new one is whole", () =>
            {
                var at = DateTime.Now.AddHours(-40); var dr = new Doctor.Result { At = at, Why = "test" }; dr.Days.Add(new UpdateBreak.DayStat { D = DateTime.Today, Ping = 20 });
                var day = new PageKeep.SecDay { Online = 3, Listen = 2 }; day.Changes.Add(new Ledger.E { T = DateTime.Now.AddHours(-2), Kind = "app", Text = "Test app - new" }); day.Changes.Add(new Ledger.E { T = DateTime.Now.AddHours(-30), Kind = "app", Text = "Old - gone" }); day.Sess.Add(new SecWatch.Sess { Sense = "microphone", App = "Teams", Start = at.AddMinutes(-5) });
                var pic = new PageKeep.SecPic { LastFix = at, Patch = new[] { "1", "Windows fixes", "one is waiting", "", "w" } }; string s;
                PageKeep.Testing = true;
                try { using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) s = v.KeptMoreCheck(dr, new List<string[]> { new[] { "0", "Memory", "fine", "" } }, day, pic, at); }
                finally { PageKeep.Testing = false; }
                if (s != "") throw new InvalidOperationException(s); if (day.Changes.Count != 1) throw new InvalidOperationException("a change 30 hours old is still under \"24 hours\"");
            });
            T("check again: one button, in the tab row, on every page that has one; Passport has its own tab", () =>
            {
                string s; PageKeep.Testing = true; try { using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) s = v.AgainCheck(); } finally { PageKeep.Testing = false; }
                if (s != "") throw new InvalidOperationException(s);
            });
            Func<PageKeep.Apps> keptApps = () =>
            {
                var k = new PageKeep.Apps { At = DateTime.Now, ScanAt = DateTime.Now.AddDays(-1), ScanDrive = "C:\\", Drives = new List<string> { "C:\\" } };
                k.List.Add(new Storage.App { Name = "Zoom \"Workplace\"", Publisher = "Zoom", Install = "C:\\Program Files\\Zoom", Installed = new DateTime(2026, 3, 1), RegKb = 1234567, Measured = 98765432109, Data = -1, DataPaths = new List<string> { "C:\\x", "C:\\y" } });
                k.Start.Add(new Startup.Item { Name = "Zoom", Command = "\"C:\\z.exe\" /min", Exe = "C:\\z.exe", Bucket = "Run", User = true }); k.Signers.Add(new[] { "C:\\z.exe", "Zoom Video" });
                return k;
            };
            Func<PageKeep.Hw> keptHw = () =>
            {
                var s = new HwSpecs.Specs { Cpu = "Test CPU", Cores = 8, RamGb = 31.7, NicMbps = double.NaN, Boot = DateTime.Now.AddDays(-2), At = DateTime.Now };
                s.Disks.Add(new HwSpecs.Disk { Name = "Test SSD", Gb = 953.9, Rpm = -1, System = true }); s.Gpus.Add(new HwSpecs.Gpu { Name = "Test GPU", Luid = 0x7FFF00000000ABCDL }); s.Rams.Add(new HwSpecs.Ram { Gb = 16, Mts = 5600 });
                var f = new HwLive.Facts { At = DateTime.Now, Whea = 0, BlueScreens = 1 }; f.Screens.Add(new HwLive.Screen { Name = "Test screen", W = 2560, H = 1440, Hz = 60, MaxHz = 144 }); f.Features.Add("AVX2");
                return new PageKeep.Hw { At = DateTime.Now, Specs = s, Facts = f };
            };
            Func<LinkInfo.Air> keptAir = () =>
            {
                var a = new LinkInfo.Air { At = DateTime.Now, Nic = "{test}", Wifi = true, Nets = "SSID 1 : Home", Drv = new[] { "Test driver", "2025-01-01" } };
                a.Bss.Add(new WlanApi.Bss { Bssid = "aa:bb", Ssid = "Home", Band = "5 GHz", Rssi = -55, Channel = 36, Width = 80, K = true }); a.Drops.Add(new[] { "10:00", "reason" });
                return a;
            };
            T("kept pages: My apps, Hardware and Wi-Fi facts come back whole from their kept row", () =>
            {
                var bad = new List<string>(); Func<object, string, ToolMemory.Res> res = (o, id) => new ToolMemory.Res { Id = PageKeep.Prefix + id, At = DateTime.Now, Rows = PageKeep.Rows(o) };
                var a = PageKeep.Unrow<PageKeep.Apps>(res(keptApps(), "apps"));
                if (a == null || a.List.Count != 1 || a.List[0].Name != "Zoom \"Workplace\"" || a.List[0].Measured != 98765432109 || a.List[0].Data != -1 || a.List[0].Installed != new DateTime(2026, 3, 1) || a.List[0].DataPaths.Count != 2 || a.Start.Count != 1 || !a.Start[0].User || a.Signers[0][1] != "Zoom Video") bad.Add("apps");
                var h = PageKeep.Unrow<PageKeep.Hw>(res(keptHw(), "hw"));
                if (h == null || h.Specs.Cpu != "Test CPU" || h.Specs.Disks.Count != 1 || h.Specs.Disks[0].Rpm != -1 || !h.Specs.Disks[0].System || h.Specs.Gpus[0].Luid != 0x7FFF00000000ABCDL || !double.IsNaN(h.Specs.NicMbps) || h.Facts.Screens.Count != 1 || h.Facts.Screens[0].MaxHz != 144 || h.Facts.BlueScreens != 1 || !double.IsNaN(h.Facts.BatDesign) || h.Facts.Features[0] != "AVX2") bad.Add("hardware");
                var w = PageKeep.Unrow<LinkInfo.Air>(res(keptAir(), "wifi"));
                if (w == null || w.Bss.Count != 1 || w.Bss[0].Width != 80 || !w.Bss[0].K || w.Drv[0] != "Test driver" || w.Drops.Count != 1 || w.Nets != "SSID 1 : Home") bad.Add("wi-fi");
                if (PageKeep.Unrow<PageKeep.Apps>(new ToolMemory.Res { Rows = new List<string[]> { new[] { "3", "Couldn't check", "didn't answer in 45 s", "", "u" } } }) != null) bad.Add("a failed soft run isn't a kept page");
                end(bad);
            });
            T("kept pages: My apps, Hardware and Wi-Fi open on the kept answer without reading, say when, and Check again reads again", () =>
            {
                PageKeep.Testing = true;
                try { using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) { var d = v.KeptPagesCheck(keptApps(), keptHw(), keptAir()); if (d != "") throw new InvalidOperationException(d); } }
                finally { PageKeep.Testing = false; }
            });
            T("soft run: every job is a Toolbox tool with nothing to fill in, and PC Care's cards are all among them", () => { using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) { var d = v.SoftRunCheck(); if (d != "") throw new InvalidOperationException(d); } });
            T("data by app: Windows' ids get plain names, copies add up, the biggest first, new only with a past to compare", () =>
            {
                var bad = new List<string>(); Func<string, long, long, KeyValuePair<string, long[]>> b = (id, d, u) => new KeyValuePair<string, long[]>(id, new[] { d, u }); const long MB = 1 << 20; const string V = @"\device\harddiskvolume3\";
                foreach (var p in new[] { new[] { V + @"program files (x86)\microsoft\edge\application\msedge.exe", "Edge" }, new[] { "Claude_pzs8sxrjxfjjc", "Claude" }, new[] { V + @"users\a\.local\bin\claude.exe", "Claude" }, new[] { "OpenAI.Codex_2p2nqsd0c76g0", "Codex" },
                    new[] { "5319275A.WhatsAppDesktop_cv1g1gvanyjgm", "WhatsApp" }, new[] { V + @"windows\system32\svchost.exe [netsvcs]", "Windows" }, new[] { "System", "Windows" }, new[] { V + @"x\google\googleupdater\160.0.8193.0\updater.exe", "Google Updater" }, new[] { "", "" }, new[] { null, "" }, new[] { @"\", "" } })
                    if (AppBytes.NameOf(p[0]) != p[1]) bad.Add(p[0] + " -> " + AppBytes.NameOf(p[0]));
                var week = new List<KeyValuePair<string, long[]>> { b("Claude_x", 5 * MB, MB), b(V + "claude.exe", 5 * MB, MB), b("A.Fresh_x", 3 * MB, 0), b("A.Tiny_x", 1000, 0), b("", 90 * MB, 0), b("A.Idle_x", 0, 0) };
                var past = new List<KeyValuePair<string, long[]>> { b("Claude_x", MB, 0), b("A.One_x", MB, 0), b("A.Two_x", MB, 0) };
                var r = AppBytes.Judge(week, week, past, week)[1]; if (r.Count != 4 || r[0].Name != "" || r[1].Name != "Claude" || r[1].All != 12 * MB) bad.Add("sums: " + string.Join(",", r.Select(z => z.Name + "=" + z.All)));
                if (string.Join(",", r.Where(z => z.New).Select(z => z.Name)) != "Fresh") bad.Add("new: " + string.Join(",", r.Where(z => z.New).Select(z => z.Name)));
                if (AppBytes.Judge(week, week, new List<KeyValuePair<string, long[]>>(), week)[1].Any(z => z.New)) bad.Add("nothing from before, so nothing is new");
                end(bad);
            });
            if (Type.GetType("Mono.Runtime") == null && Convert.ToInt32(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentMajorVersionNumber", 0) ?? 0, System.Globalization.CultureInfo.InvariantCulture) >= 10) T("data by app: Windows' own call is wired right (an answer, offline or refused - never a missing piece)", () =>
            {
                var v = AppBytes.Read(DateTimeOffset.Now); Program.Log("self-test, data by app: " + v.State + " " + v.Days[1].Count + " apps " + v.Why); if (v.Wiring) throw new InvalidOperationException(v.Why);
            });
            T("security, Strict: the same answers judged harder, never softer; an unread one stays unknown; Home changes nothing", () =>
            {
                var bad = new List<string>(); Func<string, string, string, string> lv = (id, l, val) => Security.Judge(id, new List<string[]> { new[] { l, "x", val, "", "w", "" } }, true)[0][0];
                if (lv("bitlocker", "1", "BitLocker OFF for C:") != "2" || lv("bitlocker", "3", "Windows doesn't say for C:") != "3" || lv("bitlocker", "0", "BitLocker on for C:") != "0") bad.Add("bitlocker");
                if (lv("autoplay", "0", "on - Windows offers what to do when a USB drive goes in") != "1" || lv("autoplay", "0", "off") != "0") bad.Add("autoplay");
                if (lv("names", "3", "LLMNR, mDNS on · this PC answers") != "1" || lv("names", "0", "LLMNR, NetBIOS and mDNS all off") != "0" || lv("names", "3", "LLMNR and mDNS off; NetBIOS couldn't be checked") != "3") bad.Add("names");
                if (lv("rdp", "0", "off") != "0" || lv("rdp", "3", "ON · sign-in required first (NLA)") != "2" || lv("av", "0", "on") != "0" || lv("smb1", "2", "ON") != "2") bad.Add("others");
                var row = new List<string[]> { new[] { "1", "x", "BitLocker OFF for C:", "", "w", "" } }; Security.Judge("bitlocker", row, true); if (row[0][0] != "1" || !ReferenceEquals(Security.Judge("bitlocker", row, false), row)) bad.Add("the kept answer was changed");
                end(bad);
            });
            T("security: an old Wireshark and an open Npcap are flagged (Npcap only at Strict); live tshark is split, the low helper gets a short environment", () =>
            {
                var bad = new List<string>();
                foreach (var p in new[] { "4.6.10:1", "4.6.11:0", "4.4.20:1", "5.0.0:1", "5.0.1:0", "5.2.0:0", "6.0.0:0", "4.2.14:1", "3.6.24:1", ":0", "x.y:0", "4.6:0" })
                    if (LiveCapture.WsOld(p.Split(':')[0]) != (p.Split(':')[1] == "1")) bad.Add("wireshark " + p);
                var s1 = LiveCapture.SplitLive("-i \"\\Device\\NPF_{A B}\" -n -c 1 -a duration:30 -f \"ether proto 0x88cc or ether dst 01:00:0c:cc:cc:cc\" -V");
                if (s1 == null || s1[0] != "-i \"\\Device\\NPF_{A B}\" -c 1 -a duration:30 -f \"ether proto 0x88cc or ether dst 01:00:0c:cc:cc:cc\"" || s1[1] != "-n -V") bad.Add("split: " + (s1 == null ? "null" : s1[0] + " | " + s1[1]));
                if (LiveCapture.SplitLive("-r \"x.pcapng\" -n -V") != null) bad.Add("split: a file read isn't split");
                if (LowProc.EnvKeep.Contains("GITHUB_TOKEN") || LowProc.EnvKeep.Contains("SSLKEYLOGFILE") || !LowProc.EnvKeep.Contains("APPDATA")) bad.Add("low env");
                Func<string, string> lv = val => Security.Judge("npcap", new List<string[]> { new[] { "0", "x", val, "", "w", "" } }, true)[0][0];
                if (lv("open to every program on this PC") != "1" || lv("administrators only") != "0" || lv("not installed") != "0") bad.Add("npcap strict");
                end(bad);
            });
            T("walk my home: why a room is bad, before and after, another network never compared, the old walk test's rooms kept", () =>
            {
                var bad = new List<string>(); Func<string, int, int, double, double, HomeWalk.Room> room = (n, rssi, best, ms, loss) => new HomeWalk.Room { Name = n, Signal = 50, Rssi = rssi, BestRssi = best, Band = "5 GHz", Ms = ms, Jitter = 1, Loss = loss, Net = "Home" };
                var good = room("Office", -50, -50, 3, 0); var weak = room("Bedroom", -80, -79, 8, 0); var far = room("Hall", -75, -50, 5, 0); var busy = room("Kitchen", -50, -50, 60, 0); var blind = new HomeWalk.Room { Name = "Attic", Hidden = true };
                foreach (var p in new[] { Tuple.Create(good, "good", 0), Tuple.Create(weak, "weak", 2), Tuple.Create(far, "stuck", 1), Tuple.Create(busy, "air", 1), Tuple.Create(blind, "unknown", 3) }) if (HomeWalk.Kind(p.Item1) != p.Item2 || HomeWalk.Level(p.Item1) != p.Item3) bad.Add(p.Item1.Name + ": " + HomeWalk.Kind(p.Item1) + " " + HomeWalk.Level(p.Item1));
                if (HomeWalk.Dbm(60) != -70 || HomeWalk.Dbm(100) != -50 || HomeWalk.Dbm(0) != -100) bad.Add("percent to dBm");
                var w = new HomeWalk.Walk { At = new DateTime(2026, 12, 19) }; w.Rooms.AddRange(new[] { good, weak }); var v = HomeWalk.Verdict(w); if (v[0] != "2" || v[1].IndexOf("Bedroom", StringComparison.Ordinal) < 0 || v[1].IndexOf("Office", StringComparison.Ordinal) >= 0) bad.Add("verdict: " + v[1]);
                if (HomeWalk.Verdict(null)[1] != "" || HomeWalk.Verdict(new HomeWalk.Walk { Rooms = { blind } })[0] != "3") bad.Add("nothing measured is never good");
                var back = HomeWalk.Read(HomeWalk.Write(new List<HomeWalk.Walk> { w, new HomeWalk.Walk { Rooms = { room("Bedroom", -62, -62, 4, 0) } } }));
                if (back.Count != 2 || back[0].Rooms.Count != 2 || back[0].Rooms[1].Rssi != -80 || back[0].Rooms[1].Net != "Home") bad.Add("kept and read back"); else if (HomeWalk.Change(back[0], back[1].Rooms[0]) != 18) bad.Add("18 dB better");
                back[0].Rooms[1].Net = "Cafe"; if (HomeWalk.Change(back[0], back[1].Rooms[0]) != null) bad.Add("compared with another network");
                var was = HomeWalk.Read(new List<string[]> { new[] { "Kitchen", "4.5", "1", "0", "866000000", "72", "638700000000000000", "Home" }, new[] { "Den", "NaN", "NaN", "100", "0", "-1" } });
                if (was.Count != 1 || was[0].Rooms.Count != 2 || was[0].Rooms[0].Signal != 72 || was[0].Rooms[1].Signal != -1) bad.Add("the old walk test's rooms");
                end(bad);
            });
            T("something you may not know: one at a time, Got it puts it away, a changed one comes back", () =>
            {
                var bad = new List<string>(); Func<string, ToolMemory.Res> get = id => id == "fullspeed" ? new ToolMemory.Res { Id = id, Rows = new List<string[]> { new[] { "1", PcKnows.SpScreen, "at 60 Hz, but it can do 144 Hz", "", "w" }, new[] { "0", PcKnows.SpUsb, "every device has the speed it can use", "", "w" } } } : null;
                var f = Findings.Next(get, ""); if (f == null || f.Key != "screen:60>144" || f.Tool != "fullspeed") { bad.Add("the screen"); end(bad); return; }
                if (Findings.Next(get, Findings.Gone("", f.Key)) != null) bad.Add("Got it didn't put it away"); if (Findings.Next(get, "screen:60>120") == null) bad.Add("another rate is another finding"); if (Findings.Next(id => null, "") != null) bad.Add("nothing kept, nothing said");
                string many = ""; for (int i = 0; i < 80; i++) many = Findings.Gone(many, "k" + i); if (many.Split('|').Length != 60) bad.Add("the list of put-away ones grows for ever");
                end(bad);
            });
        }
    }
}
