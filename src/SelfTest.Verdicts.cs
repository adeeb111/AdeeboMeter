// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1 Jan 2027, the wrong-verdict hunt: healthy things called broken, guesses said as facts, the wrong side blamed
    static partial class SelfTest
    {
        static partial void VerdictTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<string, List<string>> done = (ok, bad) => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(8))); sb.AppendLine("      " + ok); };
            T("verdicts, this PC: an idle processor, a full gigabit cable, an hour for a leak, a stopped check, a charger that is fine now", () =>
            {
                var bad = new List<string>();
                if (PcHealth.SpeedLv(40, 5) != 3 || PcHealth.SpeedLv(40, 80) != 1 || PcHealth.SpeedLv(90, 5) != 0 || PcHealth.SpeedLv(40, double.NaN) != 3) bad.Add("held back is said only at work");
                var gig = new HwSpecs.Specs { NicKind = "Cable", NicMbps = 1000 }; var wifi = new HwSpecs.Specs { NicKind = "Wi-Fi", NicMbps = 1000 };
                if (!HwTools.LinkFull(gig, 940) || HwTools.LinkFull(gig, 300) || HwTools.LinkFull(gig, double.NaN) || HwTools.LinkFull(wifi, 940) || HwTools.LinkFull(new HwSpecs.Specs { NicKind = "Cable", NicMbps = 100 }, 95)) bad.Add("a full gigabit cable");
                Func<int, Func<int, long>, Func<int, long>, List<string[]>> leak = (n, mem, hnd) => PcHealth.LeaksOf(Enumerable.Range(0, n).Select(i => Tuple.Create(DateTime.Now.AddMinutes(5 * (i - n)), new Dictionary<string, long[]> { { "app", new[] { mem(i) << 20, hnd(i), 1L } } })).ToList());
                if (leak(4, i => 200 + i * 200, i => 100)[0][0] != "3") bad.Add("15 minutes called a leak");
                if (leak(13, i => 200 + i * 100, i => 100)[0][0] != "2") bad.Add("an hour of growth isn't a leak: " + leak(13, i => 200 + i * 100, i => 100)[0][0]);
                if (leak(13, i => i == 0 ? 200 : 900, i => 100)[0][0] != "0") bad.Add("one jump at the start called a leak");
                if (leak(13, i => 200, i => i == 0 ? 100 : 5000)[0][0] != "0" || leak(13, i => 200, i => 100 + i * 400)[0][0] != "1") bad.Add("handles: one jump, steady growth");
                var none = new List<Tuple<int, string, string>>(); if (PcReport.Done(new List<string[]>(), none, true).Any(r => r[0] == "0") || PcReport.Done(new List<string[]>(), none, false)[0][0] != "0") bad.Add("a stopped check is green");
                var now = new DateTime(2026, 12, 19, 12, 0, 0); var kept = new[] { now.AddDays(-3).ToString("o"), "62", "49", "95" };
                var ch = PcKnows.ChargerRows(true, 50, new List<double> { 0, 0, 0, 0 }, kept, now)[0]; if (ch[0] != "1" || !ch[2].StartsWith("keeping up now", StringComparison.Ordinal)) bad.Add("charger: " + ch[2]);
                if (!PcKnows.ChargerRows(true, 50, new List<double> { 5, 5, 5, 5 }, kept, now)[0][2].Contains("can't keep up")) bad.Add("a charger losing now");
                if (HwSpecs.ChannelsOf(new List<HwSpecs.Ram> { new HwSpecs.Ram { Slot = "Motherboard", Type = 35 } }) != 0) bad.Add("one soldered entry called single channel");
                if (FullView.CarePlain(new[] { 0, 0, 0, 0, 7 }, 7, false) == L.T("Your PC is fine.")) bad.Add("nothing judged, called fine");
                done("held back, link, leaks, stopped, charger, memory channels", bad);
            });
            T("verdicts, against Windows itself: a limit on paper, what woke it, the clock, extensions, blue screens, the Wi-Fi's own lock", () =>
            {
                var bad = new List<string>();
                if (new HwLive.Live { Limit = 77, PerfPct = 146, Busy = 90 }.Held() || new HwLive.Live { Limit = 77, PerfPct = 60, Busy = 10 }.Held() || !new HwLive.Live { Limit = 77, PerfPct = 70, Busy = 90 }.Held()) bad.Add("a 77% limit on paper");
                var at = new DateTime(2026, 12, 19, 0, 24, 30); Func<int, string> exit = c => "<Event><EventData><Data Name='DurationInUs'>3600000000</Data><Data Name='Reason'>" + c + "</Data></EventData></Event>";
                var lid = PcKnows.ParseExit(exit(15), at); if (lid == null || lid.Text != "the lid" || Math.Abs((lid.Woke - lid.Slept).TotalHours - 1) > 0.01 || PcKnows.ParseExit(exit(55), at) != null) bad.Add("standby reasons");
                var woke = PcKnows.WakeRows(PcKnows.Merge(new List<PcKnows.Wake> { new PcKnows.Wake { Woke = at.AddSeconds(-2) } }, new List<PcKnows.Wake> { lid, PcKnows.ParseExit(exit(31), at.AddHours(9)) }), true);
                if (woke.Count != 3 || woke[0][0] != "0" || !woke[0][2].StartsWith("only you", StringComparison.Ordinal) || woke[2][2] != "the lid") bad.Add("the lid at night: " + woke[0][2] + " | " + woke[woke.Count - 1][2]);
                bool lost; string st = "Leap Indicator: 3(not synchronized)\r\nStratum: 0\r\nReferenceId: 0x80070000\r\nLast Successful Sync Time: unspecified\r\nSource: {0}\r\nPoll Interval: 10\r\n";
                if (SysTools.TimeFrom(st.Replace("{0}", "Local CMOS Clock"), out lost) != "Local CMOS Clock" || !lost || SysTools.TimeFrom(st.Replace("{0}", "time.windows.com,0x8"), out lost) != "time.windows.com" || lost || !SysTools.TimeFrom("The service has not been started. (0x80070426)", out lost).Contains("0x80070426")) bad.Add("the clock");
                var ex = PcKnows.Listed(null, "{\"extensions\":{\"settings\":{\"on\":{\"location\":1,\"state\":1},\"off\":{\"location\":6,\"state\":0,\"disable_reasons\":8192},\"own\":{\"location\":5,\"state\":1},\"left\":{}}}}");
                if (ex == null || ex.Count != 2 || ex["on"] || !ex["off"] || PcKnows.Listed(null, "{}") != null) bad.Add("extensions");
                if (PcReport.ErrSaid(Tuple.Create("bsod", "blue screens", 1)) != "1 blue screen" || PcReport.ErrSaid(Tuple.Create("power", "sudden power-offs", 1)) != "1 sudden power-off" || PcReport.ErrSaid(Tuple.Create("whea", "hardware errors (WHEA)", 1)) != "1 hardware error (WHEA)" || PcReport.ErrSaid(Tuple.Create("power", "sudden power-offs", 2)) != "2 sudden power-offs") bad.Add("one and many");
                if (WlanApi.LockOf(true, 9, 4) != "WPA3" || WlanApi.LockOf(true, 7, 4) != "WPA2" || WlanApi.LockOf(false, 1, 0) != "Open" || WlanApi.LockOf(true, 1, 1) != "WEP" || WlanApi.LockOf(true, 99, 4) != "") bad.Add("the lock");
                var t = new List<Arp.Entry> { new Arp.Entry { Ip = "192.168.0.1", IfIndex = 5 }, new Arp.Entry { Ip = "192.168.0.9", IfIndex = 5 }, new Arp.Entry { Ip = "172.20.0.2", IfIndex = 40 } }; if (Arp.OnNet(t, "192.168.0.1").Count != 2 || Arp.OnNet(t, "10.0.0.1").Count != 3) bad.Add("a virtual PC on this Wi-Fi");
                done("limit, wake-ups, clock, extensions, counts, lock, neighbours", bad);
            });
            T("verdicts, this PC now: each cause has its own sentence", () =>
            {
                var bad = new List<string>(); var seen = new HashSet<string>();
                foreach (var k in new[] { Situation.Kind.Cpu, Situation.Kind.Held, Situation.Kind.Driver, Situation.Kind.Graphics })
                {
                    var sit = new Situation.Result(); sit.Found.Add(new Situation.Finding { K = k, P = Situation.Part.Pc, Lv = 1, Pct = 55 }); var s = new Snap { Level = 1, Cpu = 20, Mem = 50, Disk = 5, Sit = sit }; s.Path = new[] { 1, 0, 0, 0, 0 };
                    var r = FullView.PcNow(s); if (r == null || !seen.Add(r.Head)) bad.Add(k + ": " + (r == null ? "nothing" : r.Head));
                }
                done("busy, held back, a driver, graphics memory", bad);
            });
            T("verdicts, connection: the unmeasured home side, one bad evening, a lost cable, your own Wi-Fi switch, upload that fills nothing", () =>
            {
                var bad = new List<string>(); bool keep = Cfg.History;
                if (IspReport.LossPlace(0, 0, -1, false, false, false) != "unknown" || IspReport.LossPlace(2, 0, -1, false, false, false) != "provider" || IspReport.LossPlace(3, 2, 0, false, false, true) != "provider") bad.Add("loss with a silent router");
                var heat = new Dictionary<int, double> { { 20, 3 }, { 21, 2 }, { 3, 0.1 } }; var us = IspReport.Usual(heat, new Dictionary<int, int> { { 20, 2 }, { 21, 1 } }); if (!us.ContainsKey(20) || us.ContainsKey(21) || !us.ContainsKey(3)) bad.Add("one bad day is a pattern");
                string msg = IspReport.Short(new Dictionary<int, double>(), false, false, true, false, "unknown", 2, 30, 600, 5); if (msg.Contains(L.T("The trouble starts past my router, inside your network."))) bad.Add("put to the provider: " + msg);
                try
                {
                    Cfg.History = true; var m = new Monitor(); lock (m.L) { m.AdapterKind = "LAN"; m.WifiSignal = -1; } var w = new Monitor(); lock (w.L) { w.AdapterKind = "Wi-Fi"; w.WifiSignal = 80; }
                    var t0 = DateTime.Now.AddHours(-3); Func<string, int, Timeline.Ev> E = (k, min) => new Timeline.Ev { T = t0.AddMinutes(min), Lv = 2, Kind = k, Text = "gone" };
                    var g = new GuideRun(); Investigate.DropsVerdict(m, g, new List<Timeline.Ev> { E("net", 0), E("inet", 1), E("net", 60) }, 24); if (g.Lv != 2 || !g.Finding.Contains("lost its network connection 2 times")) bad.Add("a loose cable: " + g.Lv + " " + g.Finding);
                    var own = new List<Outages.O> { new Outages.O { From = t0.AddMinutes(1), To = t0.AddMinutes(30), Cause = "you" } };
                    g = new GuideRun(); Investigate.DropsVerdict(w, g, new List<Timeline.Ev> { E("wifi", 0) }, 24, own); if (g.Lv != 0) bad.Add("Wi-Fi turned off by hand: " + g.Finding);
                    g = new GuideRun(); Investigate.DropsVerdict(w, g, new List<Timeline.Ev> { E("wifi", 90) }, 24, own); if (g.Lv != 1) bad.Add("a real drop later: " + g.Lv);
                }
                finally { Cfg.History = keep; }
                Func<double, double, double, bool> q = (up, ms, usual) => Situation.Queues(new Situation.In { UpMbps = up, NetMs = ms, UsualNet = usual, RouterAdds = 100 });
                if (q(2.5, 95, 90) || q(2.5, 30, 20) || !q(18, 140, 20) || !q(18, 140, double.NaN)) bad.Add("upload that fills the line");
                done("provider report, drops, upload", bad);
            });
            T("verdicts, connection: what moved together, Where's the break, VPN, a refused port", () =>
            {
                var bad = new List<string>(); Func<double, double, double, double, string> why = (gwB, downTo, lineDown, ms) =>
                {
                    var v = new[] { Tuple.Create("router_ms", gwB, gwB, 0.0), Tuple.Create("internet_ms", 20.0, ms, 4.0), Tuple.Create("down_mbps", 0.0, downTo, downTo >= 2 ? 3.0 : 0.0), Tuple.Create("up_mbps", 0.0, 0.0, 0.0), Tuple.Create("wifi_signal_pct", 80.0, 80.0, 0.0), Tuple.Create("link_mbps", 400.0, 400.0, 0.0) };
                    return Proof.Probable(v.Where(x => x.Item4 > 0).Select(x => x.Item1).ToList(), v.ToDictionary(x => x.Item1, x => x), false, lineDown);
                };
                if (!why(3, 3, 500, 200).StartsWith("Beyond your router", StringComparison.Ordinal)) bad.Add("3 of 500 Mbps: " + why(3, 3, 500, 200));
                if (!why(3, 400, 500, 200).StartsWith("Your own traffic", StringComparison.Ordinal) || !why(3, 30, double.NaN, 200).StartsWith("Maybe your own", StringComparison.Ordinal)) bad.Add("a full line, an unknown line");
                if (why(double.NaN, 0, 500, 200).Contains("stayed fine")) bad.Add("a router nobody measured stayed fine");
                Func<int[], string> brk = lv => { var r = new BreakResult(); for (int i = 0; i < 6; i++) r.Lv[i] = lv[i]; BreakCheck.Verdict(r, false); return r.Why; };
                if (brk(new[] { 0, 0, 3, 2, 2, 3 }).Contains(L.T("Website addresses are found, but connections don't get out. A firewall on this network may block them, or it's your provider."))) bad.Add("names found while DNS is silent");
                if (VpnAware.Verdict(3, 12, 140, false).Contains("past the VPN") || VpnAware.Verdict(3, 90, 120, false).Contains("every site")) bad.Add("a split tunnel blamed for the internet");
                var d = new DestResult(); DestCheck.Story(d, System.Net.IPAddress.Parse("140.82.114.4"), new List<Tuple<string, double, int>> { Tuple.Create("192.168.0.1", 2.0, 0) }, -1, "192.168.0.50", false, 1420, "refused", 0, 2050, 20, 22, new Dictionary<string, string>());
                if (d.Findings.Any(f => f[0].Contains("the server itself answered")) || d.Findings.Any(f => f[0].StartsWith("Packet size", StringComparison.Ordinal) && f[1] != "-1")) bad.Add("a refused port or a 1420 packet size");
                done("correlation, break, VPN, destination", bad);
            });
        }
    }
}
