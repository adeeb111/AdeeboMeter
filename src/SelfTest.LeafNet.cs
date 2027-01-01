// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        // the verdict hunt of 1 Jan 2027, network: each wrong verdict now gives the right one, and the real fault that looks like it is still found
        static partial void LeafNetTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<string, List<string>> done = (ok, bad) => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(8))); sb.AppendLine("      " + ok); };
            Func<int, string, int, int, bool, PathTools.Hop> hop = (n, ip, sent, lost, end) => new PathTools.Hop { N = n, Ip = ip, Sent = sent, Lost = lost, Reached = end, Sum = 10.0 * (sent - lost), Best = 9, Worst = 12, Last = 10 };
            Func<string, GuideRun> noGuide = s => new GuideRun { Input = s };

            T("leaf net: a name without an address, a DNS error and no DNS answer are three things", () =>
            {
                var bad = new List<string>();
                if (!DestCheck.NoAddress(9501, "a.example", "")[3].StartsWith("The name exists", StringComparison.Ordinal)) bad.Add("9501");
                if (DestCheck.NoAddress(9002, "a.example", "")[3].IndexOf("SERVFAIL", StringComparison.Ordinal) < 0 || DestCheck.NoAddress(9005, "a.example", "")[3].IndexOf("REFUSED", StringComparison.Ordinal) < 0) bad.Add("server error");
                if (DestCheck.NoAddress(9003, "a.example", "")[0] != "no such name" || DestCheck.NoAddress(1460, "a.example", "")[0] != "timed out") bad.Add("no such name / timed out");
                Func<int, string, string> says = (rc, val) => { var d = new DestResult { Target = "a.example", DnsRc = rc }; d.Lv[0] = 2; d.Val[0] = val; var r = noGuide("a.example"); Investigate.SiteRead(r, d, "a.example"); return r.Lv + " " + r.Finding; };
                if (says(9501, "the name has no address").IndexOf("has no address", StringComparison.Ordinal) < 0) bad.Add("9501 said: " + says(9501, "the name has no address"));
                if (says(9002, "SERVFAIL").IndexOf("answered, but", StringComparison.Ordinal) < 0) bad.Add("9002 said: " + says(9002, "SERVFAIL"));
                if (says(1460, "timed out").IndexOf("didn't answer", StringComparison.Ordinal) < 0) bad.Add("time-out lost: " + says(1460, "timed out"));
                if (says(9003, "no such name").IndexOf("can't be found", StringComparison.Ordinal) < 0) bad.Add("no such name lost");
                done("each DNS answer has its own sentence", bad);
            });
            T("leaf net: what a site answers - IPv6 alone, a refused question, a sign-in page, this PC's own firewall", () =>
            {
                var bad = new List<string>(); var four = IPAddress.Parse("192.0.2.1"); var six = IPAddress.Parse("2001:db8::1"); var both = new List<IPAddress> { four, six };
                if (!DestCheck.Pick(both, a => a.Equals(six)).Equals(six)) bad.Add("IPv6-only network"); if (!DestCheck.Pick(both, a => true).Equals(four)) bad.Add("both work: IPv4 first"); if (!DestCheck.Pick(both, a => false).Equals(four)) bad.Add("no way at all: still said for IPv4");
                if (!DestCheck.AskAgain(405) || !DestCheck.AskAgain(404) || !DestCheck.AskAgain(503) || DestCheck.AskAgain(500) || DestCheck.AskAgain(200)) bad.Add("which answers are asked again");
                if (DestCheck.HttpLv(404, 50) != 0 || DestCheck.HttpLv(200, 50) != 0 || DestCheck.HttpLv(503, 50) != 2 || DestCheck.HttpLv(200, 4000) != 1 || DestCheck.HttpLv(403, 50) != 1) bad.Add("levels of an answer");
                Func<DestResult, string> says = d => { d.Target = "a.example"; var r = noGuide("a.example"); Investigate.SiteRead(r, d, "a.example"); return r.Lv + " " + r.Finding; };
                Func<string, DestResult> door = why => { var d = new DestResult(); d.Lv[0] = d.Lv[1] = 0; d.Lv[3] = 2; d.Val[3] = why; return d; };
                if (says(door("AccessDenied")).IndexOf("This PC itself", StringComparison.Ordinal) < 0) bad.Add("own firewall: " + says(door("AccessDenied")));
                if (says(door("refused")).IndexOf("was refused", StringComparison.Ordinal) < 0 || says(door("no answer")).IndexOf("doesn't answer", StringComparison.Ordinal) < 0) bad.Add("refused / silent lost");
                var si = door("no answer"); si.SignIn = true; if (says(si).IndexOf("sign in first", StringComparison.Ordinal) < 0) bad.Add("sign-in page: " + says(si));
                var open = new DestResult { TlsProto = "TLS 1.3" }; open.Lv[4] = 0; var shut = new DestResult(); shut.Lv[4] = 2; if (!DestCheck.LockOpened(open) || DestCheck.LockOpened(shut)) bad.Add("the lock that clears a sign-in page");
                done("the site, the network and this PC are kept apart", bad);
            });
            T("leaf net: the clock explains a certificate only when its error covers the gap", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2027, 1, 1, 12, 0, 0); Func<double, double, double, bool> c = (fromDays, toDays, off) => WhyFails.ClockExplains(now.AddDays(fromDays), now.AddDays(toDays), now, off);
                if (c(-400, -365, 360) || c(-400, -365, -360)) bad.Add("ended a year ago, clock 6 minutes off"); if (c(-10, 80, 360) || c(-10, 80, -360)) bad.Add("dates fine");
                double two = 60 * 86400.0; if (!c(30, 120, -two) || c(30, 120, two)) bad.Add("a clock two months slow lost"); if (!c(-120, -30, two) || c(-120, -30, -two)) bad.Add("a clock two months fast lost");
                done("minutes don't explain a year", bad);
            });
            T("leaf net: double NAT, the slow stretch and packet size say only what was seen", () =>
            {
                var bad = new List<string>(); Func<string, double, Tuple<string, double, int>> H = (ip, ms) => Tuple.Create(ip, ms, 0);
                Func<string, Tuple<string, double, int>[], DestResult> story = (to, hops) => { var r = new DestResult(); DestCheck.Story(r, IPAddress.Parse(to), hops.ToList(), hops.Length - 1, "192.168.1.50", false, 1500, "", 20, 0, hops.Last().Item2, 443, new Dictionary<string, string>()); return r; };
                Func<DestResult, string, string> lv = (r, w) => r.Findings.Where(f => f[0].IndexOf(w, StringComparison.Ordinal) >= 0).Select(f => f[1]).FirstOrDefault() ?? "";
                var ten = story("198.51.100.9", new[] { H("192.168.1.1", 2), H("10.20.0.1", 8), H("203.0.113.1", 12), H("198.51.100.9", 15) }); if (lv(ten, "Double NAT") != "3") bad.Add("a provider's 10.x router: " + lv(ten, "Double NAT"));
                var two = story("198.51.100.9", new[] { H("192.168.1.1", 2), H("192.168.0.1", 3), H("203.0.113.1", 12), H("198.51.100.9", 15) }); if (lv(two, "Double NAT") != "1") bad.Add("two home routers lost: " + lv(two, "Double NAT"));
                var nas = story("192.168.1.20", new[] { H("192.168.1.20", 1) }); if (lv(nas, "NAT") != "") bad.Add("a NAS at home swaps an address"); var office = story("10.9.9.9", new[] { H("192.168.1.1", 2), H("10.0.0.1", 9), H("10.9.9.9", 12) }); if (lv(office, "Double NAT") != "") bad.Add("a company server behind double NAT");
                var slow = new List<Tuple<string, double, int>> { H("192.168.1.1", 2), H("203.0.113.1", 160), H("203.0.113.2", 14), H("198.51.100.9", 16) }; if (DestCheck.Floor(slow, 3)[1] > 20) bad.Add("one router slow to answer for itself"); slow[2] = H("203.0.113.2", 165); slow[3] = H("198.51.100.9", 170); if (DestCheck.Floor(slow, 3)[1] < 150) bad.Add("a real jump lost");
                bool told; if (DestCheck.SizeSearch(s => s <= 1472 ? 1 : 0, out told) != 1500) bad.Add("full size"); int a = DestCheck.SizeSearch(s => s <= 1352 ? 1 : 0, out told); if (a < 1370 || a > 1380 || !told) bad.Add("a 1380 tunnel that says so: " + a); DestCheck.SizeSearch(s => s <= 1352 ? 1 : -1, out told); if (told) bad.Add("silence taken for \"too big\"");
                done("may be, most likely, and nothing where nothing was", bad);
            });
            T("leaf net: lost pings on a path - one is luck, three are not, and the server itself may skip them", () =>
            {
                var bad = new List<string>(); int lv; Func<int, int, int, int, string> m = (sent, a, b, c) => { PathTools.MtrVerdict(new List<PathTools.Hop> { hop(1, "192.168.1.1", sent, a, false), hop(2, "203.0.113.1", sent, b, false), hop(3, "198.51.100.9", sent, c, true) }, out lv); return lv.ToString(); };
                if (m(25, 1, 1, 1) == "2") bad.Add("one of 25 is real loss"); if (m(60, 2, 2, 2) == "2") bad.Add("two of 60 are real loss"); if (m(25, 6, 6, 6) != "2") bad.Add("six of 25 at every hop: " + m(25, 6, 6, 6)); if (m(25, 0, 6, 6) != "2") bad.Add("loss from hop 2: " + m(25, 0, 6, 6)); if (m(25, 0, 0, 0) != "0") bad.Add("clean");
                var end = new List<PathTools.Hop> { hop(1, "192.168.1.1", 60, 0, false), hop(2, "203.0.113.1", 60, 0, false), hop(3, "198.51.100.9", 60, 20, true) }; if (!PathTools.EndCleanBefore(end)) bad.Add("clean up to the last stretch"); end[1].Lost = 60; if (PathTools.EndCleanBefore(end)) bad.Add("the hop before is silent: nothing known there");
                string q = IspReport.Quiet(end, 10, out lv); if (lv == 0 || q.IndexOf("path itself is clean", StringComparison.Ordinal) >= 0) bad.Add("report: " + lv + " " + q);
                done("1 of 25, 2 of 60 and 6 of 25", bad);
            });
            T("leaf net: IPv4 and IPv6, only judged where there is a way", () =>
            {
                var bad = new List<string>(); int vl; PathTools.Ip46Verdict(true, true, true, false, 20, double.NaN, out vl); if (vl == 2) bad.Add("a network without IPv6 is red"); PathTools.Ip46Verdict(true, true, true, true, 20, 22, out vl); if (vl != 0) bad.Add("both work: " + vl); PathTools.Ip46Verdict(true, true, true, true, 20, double.NaN, out vl); if (vl != 1 && vl != 2) bad.Add("broken IPv6 lost: " + vl); PathTools.Ip46Verdict(true, true, true, true, double.NaN, double.NaN, out vl); if (vl != 2) bad.Add("neither opens: " + vl);
                var rows = new List<string[]> { new[] { "0", "DNS gives IPv6 answers", "yes", "", "m" } }; var h = OverTime.Ipv6Head(1, 5, false, rows); if (h[0] != "3" || h[3].IndexOf("Nothing is wrong", StringComparison.Ordinal) < 0) bad.Add("IPv4-only network: " + h[2]);
                rows.Add(new[] { "2", "Reaches the IPv6 internet", "no answer", "", "m" }); h = OverTime.Ipv6Head(4, 5, true, rows); if (h[0] != "1" || h[3].IndexOf("red line", StringComparison.Ordinal) < 0) bad.Add("an address that leads nowhere: " + h[0] + " " + h[3]);
                done("no IPv6 is fine, half an IPv6 is not", bad);
            });
            T("leaf net: before a call - the router's own pings, the delay and the jitter", () =>
            {
                var bad = new List<string>(); Func<double, double, int, int, List<double>> p = (ms, wob, lost, n) => Enumerable.Range(0, n).Select(i => i < lost ? double.NaN : ms + (i % 2) * wob).ToList();
                Func<List<double>, List<double>, string> v = (g, n) => { var r = Tools.CallRows("192.168.1.1", "1.1.1.1", g, n, 0.1, false, ""); var s = r.First(x => x[1] == "Verdict"); return string.Join(",", r.Select(x => x[0])) + " " + s[2] + " " + s[3]; };
                string skip = v(p(3, 0, 6, 20), p(15, 1, 0, 20)); if (skip[0] != '0') bad.Add("a router that skips pings: " + skip);
                string real = v(p(3, 0, 6, 20), p(15, 1, 5, 20)); if (real[0] != '2') bad.Add("real loss at home: " + real);
                string far = v(p(3, 0, 0, 20), p(200, 1, 0, 20)); if (far[0] != '1' || far.IndexOf("answers late", StringComparison.Ordinal) < 0) bad.Add("200 ms: " + far); string jump = v(p(3, 0, 0, 20), p(20, 25, 0, 20)); if (jump[0] != '1' || jump.IndexOf("jumps", StringComparison.Ordinal) < 0) bad.Add("jitter: " + jump);
                string good = v(p(3, 0, 0, 20), p(20, 1, 0, 20)); if (good[0] != '0') bad.Add("a good line: " + good);
                done("each amber has its reason", bad);
            });
            T("leaf net: DNS speed - lookups that fail count, and silent public servers are nothing to compare with", () =>
            {
                var bad = new List<string>(); Func<double, int, double, int, string> b = (mine, mf, pub, pf) => { var r = Tools.BenchRows(new List<Tuple<string, double, int>> { Tuple.Create("Yours", mine, mf), Tuple.Create("Public", pub, pf) }, true, 10); var v = r.FirstOrDefault(x => x[1] == "Verdict"); return v == null ? "-" : v[0] + " " + v[2]; };
                if (!b(8, 6, 20, 0).StartsWith("2 Your DNS server failed 6", StringComparison.Ordinal)) bad.Add("6 of 10 fail: " + b(8, 6, 20, 0)); if (!b(8, 3, 20, 0).StartsWith("1 Your DNS server failed 3", StringComparison.Ordinal)) bad.Add("3 of 10 fail: " + b(8, 3, 20, 0));
                if (!b(8, 0, double.NaN, 10).StartsWith("3 ", StringComparison.Ordinal)) bad.Add("public blocked: " + b(8, 0, double.NaN, 10)); if (b(8, 0, 20, 0).StartsWith("2", StringComparison.Ordinal)) bad.Add("a good one"); if (b(double.NaN, 10, 20, 0)[0] == '3' || b(double.NaN, 10, 20, 0)[0] == '0') bad.Add("yours silent: " + b(double.NaN, 10, 20, 0));
                var rows = LayerCheck.OtherQuiet(new List<string[]> { new[] { "2", "1.1.1.1", "no answer" }, new[] { "2", "Your server", "no answer" } }, "1.1.1.1"); if (rows[0][0] != "3" || rows[1][0] != "2") bad.Add("the other server is " + rows[0][0] + ", yours " + rows[1][0]);
                done("your own server is judged, a blocked public one isn't", bad);
            });
            T("leaf net: VPN - split or full from what is open, its share of the delay, and a leak no redder than its rows", () =>
            {
                var bad = new List<string>(); Func<int, int, int, string, bool> s = (v, d, i, w) => Tools.VpnSay(v, d, i).IndexOf(w, StringComparison.Ordinal) >= 0;
                if (!s(3, 5, 3, "split tunnel")) bad.Add("company through it, the rest direct"); if (!s(3, 0, 0, "full tunnel") || !s(4, 0, 1, "full tunnel")) bad.Add("full"); if (s(3, 0, 3, "full tunnel")) bad.Add("only company addresses called full"); if (!s(0, 5, 0, "Nothing currently")) bad.Add("unused");
                if (VpnAware.Verdict(3, 38, 50, true).IndexOf("not the main problem", StringComparison.Ordinal) >= 0) bad.Add("35 of 50 ms"); if (VpnAware.Verdict(3, 38, 200, true).IndexOf("not the main problem", StringComparison.Ordinal) < 0) bad.Add("35 of 200 ms"); if (!VpnAware.Verdict(3, 90, 100, true).StartsWith("Your VPN is the slow part", StringComparison.Ordinal)) bad.Add("87 of 100 ms");
                var amber = new List<string[]> { new[] { "1", "DNS", "" } }; if (OverTime.LeakHead(1, 0, amber)[0] != "1" || OverTime.LeakHead(0, 0, new List<string[]>())[0] != "0") bad.Add("an amber DNS line"); amber.Add(new[] { "2", "IPv6 outside the tunnel", "" }); if (OverTime.LeakHead(2, 0, amber)[0] != "2") bad.Add("a real leak lost");
                done("full, split, slow and leaking", bad);
            });
            T("leaf net: sizes and speeds - PPPoE and a VPN's 1280 are normal, a crawl is not green", () =>
            {
                var bad = new List<string>(); if (UdpMtu.SizeLv(1500) != 0 || UdpMtu.SizeLv(1485) != 0 || UdpMtu.SizeLv(1380) != 1 || UdpMtu.SizeLv(1273) != 1 || UdpMtu.SizeLv(900) != 2) bad.Add("UDP sizes");
                if (SpeedTest.SpeedLv(0.3, 3, 25) != 1 || SpeedTest.SpeedLv(12, 3, 25) != 3 || SpeedTest.SpeedLv(300, 3, 25) != 0 || SpeedTest.SpeedLv(double.NaN, 3, 25) != 3) bad.Add("speeds");
                Func<int, bool, bool, string> size = (mtu, hole, vpn) => { var r = new GuideRun(); string v = "x"; int lv = 0; Investigate.PathSize(r, new PathTools.Hop { Mtu = mtu, BlackHole = hole }, "a.example", vpn, ref v, ref lv); return r.Observed.Last()[1]; };
                if (size(1380, false, true) != "0" || size(1200, false, true) != "1" || size(0, false, true) != "3" || size(1380, true, true) != "2") bad.Add("path: " + size(1380, false, true) + size(1200, false, true) + size(0, false, true) + size(1380, true, true));
                Func<int, int, int, string> tcp = (fast, late, bytes) => TcpInfo.Rows(20, new TcpInfo.Info { FastRetrans = fast, Timeouts = late, BytesRetrans = bytes }, null, false).First(x => x[0] == "Retransmitted")[2]; if (tcp(1, 0, 1460) != "0" || tcp(3, 1, 9000) != "1") bad.Add("one packet sent again / many");
                done("normal sizes stay quiet", bad);
            });
            T("leaf net: Microsoft's test page - a proxy or an error there isn't a blocked web", () =>
            {
                var bad = new List<string>(); if (!Investigate.PageSilent("the test server answered with error 503") || Investigate.PageSilent("the connection was reset") || Investigate.PageSilent("")) bad.Add("which answers say nothing");
                var r = new GuideRun(); Investigate.PageSaid(r, "", "the test server answered with error 503"); if (r.Lv > 0 && r.Lv < 3 || !r.Observed.Any(o => o[1] == "3")) bad.Add("503: " + r.Lv + " " + r.Finding);
                var f = new GuideRun(); Investigate.PageSaid(f, "", "the connection was reset"); if (f.Lv != 1 && f.Lv != 2) bad.Add("a cut connection lost: " + f.Lv);
                done("silence isn't a verdict", bad);
            });
            T("leaf net: RPKI - both kinds of invalid count as invalid", () =>
            {
                var bad = new List<string>(); foreach (var p in new[] { "invalid_asn=invalid", "invalid_length=invalid", "invalid=invalid", "valid=valid", "unknown=unknown", "=" }) { var x = p.Split('='); if (Online.RpkiWord(x[0]) != x[1]) bad.Add(x[0] + " -> " + Online.RpkiWord(x[0])); } done("six answers", bad);
            });
            T("leaf net: my connections - minutes nobody could judge aren't unsteady", () =>
            {
                var bad = new List<string>(); Func<int, int, int, string> v = (min, fine, judged) => { var c = new WorldOutages.Conn { Key = "a", Minutes = min, Fine = fine, Judged = judged }; return WorldOutages.Verdict(c, new List<WorldOutages.Conn> { c }); };
                if (v(600, 300, 300) != "Steady") bad.Add("half not judged: " + v(600, 300, 300)); if (v(600, 300, 600) != "Often unsteady") bad.Add("half bad lost: " + v(600, 300, 600)); if (v(600, 0, 0) != "Couldn't tell") bad.Add("none judged: " + v(600, 0, 0)); if (v(100, 99, -1) != "Steady") bad.Add("a kept list from before"); done("judged minutes only", bad);
            });
            T("leaf net: woke up somewhere else, or late to the same network", () =>
            {
                var bad = new List<string>(); var woke = new DateTime(2027, 1, 1, 8, 2, 0); Func<double, string, History.Day, History.Day> add = (min, net, d) => { d.M.Add(new double[] { min * 60, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }); d.Net.Add(net); return d; };
                var night = add(1400, "home", new History.Day()); Func<string, double, bool> w = (net, at) => OverTime.WokeAtHome(add(at, net, add(482, "offline", new History.Day())), night, woke);
                if (!w("home", 490)) bad.Add("same network, late: the real fault lost"); if (w("train", 490)) bad.Add("another network"); if (w("home", 700)) bad.Add("home three hours later"); if (OverTime.WokeAtHome(add(482, "offline", new History.Day()), night, woke)) bad.Add("no network at all"); if (OverTime.WokeAtHome(null, null, woke)) bad.Add("no history");
                done("only the network it slept on counts", bad);
            });
            T("leaf net: neighbour channels - only the place this PC is at now", () =>
            {
                var bad = new List<string>(); var t0 = new DateTime(2027, 1, 1, 9, 0, 0); var rows = new List<AirLog.Row>();
                Action<int, string, string, int, bool> r = (h, id, name, ch, mine) => rows.Add(new AirLog.Row { T = t0.AddHours(h), Bssid = id, Ssid = name, Band = "2.4 GHz", Channel = ch, Width = 20, Rssi = -50, Mine = mine });
                for (int h = 0; h < 6; h++) { r(h, "02:00:00:00:00:01", "Work", 6, true); for (int n = 0; n < 5; n++) r(h, "02:00:00:00:01:0" + n, "Office" + n, 6, false); }
                for (int h = 24; h < 30; h++) { r(h, h < 27 ? "02:00:00:00:02:01" : "02:00:00:00:02:02", "Home", 6, true); r(h, "02:00:00:00:03:01", "Next door", 6, false); if (h == 24) r(h, "02:00:00:00:03:02", "Gone", 6, false); }
                var w = AirLog.Analyse(rows); if (w.Nets.Any(n => n.Name.StartsWith("Office", StringComparison.Ordinal))) bad.Add("the office's networks at home"); if (w.Verdict.IndexOf("1 neighbour now", StringComparison.Ordinal) < 0) bad.Add(w.Verdict); if (!w.Nets.Any(n => n.Name == "Gone")) bad.Add("the same network's earlier hours lost");
                done(w.Verdict, bad);
            });
            T("leaf net: Wi-Fi - a mute router, your own drops, a few lost pings, mobile data and old errors", () =>
            {
                var bad = new List<string>(); double no = double.NaN; var mute = Enumerable.Repeat(no, 30).ToArray(); var net = Enumerable.Repeat(15.0, 30).ToArray(); var five = Enumerable.Range(0, 30).Select(i => i < 5 ? no : 3.0).ToArray(); var lossy = Enumerable.Range(0, 30).Select(i => i < 6 ? no : 15.0).ToArray();
                if (!double.IsNaN(WifiAdvisor.RouterLoss(mute, net)) || !double.IsNaN(WifiAdvisor.RouterLoss(five, net))) bad.Add("a router that skips pings"); if (WifiAdvisor.RouterLoss(mute, mute) != 100 || !(WifiAdvisor.RouterLoss(five, lossy) > 15)) bad.Add("real loss at home lost");
                if (LinkInfo.RouterLossLv(2, 30, 1, 30) != 1 || LinkInfo.RouterLossLv(5, 30, 6, 30) != 2 || LinkInfo.RouterLossLv(5, 30, 0, 30) != 3 || LinkInfo.RouterLossLv(5, 30, 0, 0) != 2 || LinkInfo.RouterLossLv(0, 30, 3, 30) != 0) bad.Add("levels of router loss");
                Func<string, string> drop = why => { var s = new LinkSnap { Wifi = true }; for (int i = 0; i < 3; i++) s.Drops.Add(new[] { "10:00", why }); return WifiAdvisor.Fill(s, M).Health.First(h => h[0] == "Drops in the last 24 hours")[2]; }; if (!EvLog.ByUser("Disconnected by the user")) bad.Add("made-up reason isn't one of the user's words"); else if (drop("Disconnected by the user") != "0") bad.Add("switched off by you: " + drop("Disconnected by the user")); if (drop("The driver lost the access point") != "2") bad.Add("three real drops: " + drop("The driver lost the access point"));
                if (LinkInfo.WiredKind(NetworkInterfaceType.Ethernet, "Intel(R) Ethernet Controller") != "cable" || LinkInfo.WiredKind(NetworkInterfaceType.Wwanpp, "5G Modem") != "mobile" || LinkInfo.WiredKind(NetworkInterfaceType.Ethernet, "Remote NDIS based Internet Sharing Device") != "phone" || LinkInfo.WiredKind(NetworkInterfaceType.Ppp, "PPP") != "") bad.Add("cable, mobile, phone");
                if (LinkInfo.Many(150, 100, 90000000) || !LinkInfo.Many(5000, 100, 1000000) || LinkInfo.Many(20, 100, 50)) bad.Add("errors against packets");
                done("what the router skips isn't lost", bad);
            });
            T("leaf net: walk my home - one lost ping is luck, and a room nobody measured is named", () =>
            {
                var bad = new List<string>(); Func<string, double, HomeWalk.Room> room = (n, loss) => new HomeWalk.Room { Name = n, Signal = 90, Rssi = -45, BestRssi = -45, Ms = 4, Jitter = 1, Loss = loss };
                if (HomeWalk.Level(room("a", 5)) != 0 || HomeWalk.Level(room("a", 10)) != 0 || HomeWalk.Level(room("a", 15)) != 1 || HomeWalk.Level(room("a", 30)) != 2) bad.Add("levels");
                var w = new HomeWalk.Walk(); w.Rooms.AddRange(new[] { room("Kitchen", 0), room("Hall", 0), new HomeWalk.Room { Name = "Attic", Hidden = true } }); var v = HomeWalk.Verdict(w); if (v[1].IndexOf("Attic", StringComparison.Ordinal) < 0) bad.Add(v[1]); w.Rooms[1] = room("Hall", 30); if (HomeWalk.Verdict(w)[0] != "2") bad.Add("a bad room lost");
                done(v[1], bad);
            });
            T("leaf net: a cable modem's error count alone is no fault, its levels are", () => { var bad = new List<string>(); if (IspReport.ModemLv(true, false) != 3 || IspReport.ModemLv(true, true) != 0 || IspReport.ModemLv(false, true) != 1) bad.Add("levels"); done("counted since it started", bad); });
        }
    }
}
