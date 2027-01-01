// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        static partial void R119ChecksATests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("r119 checksA: calculators - short masks, Wi-Fi 5 MCS 9, grouped thousands, 2k60", () =>
            {
                var bad = new List<string>(); Func<List<string[]>, string> all = l => string.Join(" | ", l.Select(x => x[1] + "=" + x[2]));
                foreach (var junk in new[] { "0.0.255", "255.255.0", "0.0.256.255" }) if (Calc.Wildcard(junk).Any(x => x[1] == "Prefix")) bad.Add("mask " + junk + " accepted");
                if (!all(Calc.Wildcard("0.0.3.255")).Contains("Prefix=/22")) bad.Add("0.0.3.255 isn't /22");
                // IEEE 802.11ac tables, short guard interval: 20 MHz tops out at MCS 8 for 1 and 2 streams (86.7 / 173.3), at MCS 9 for 3 (288.9)
                Action<string, string, string, string> rate = (g, w, s, want) => { var r = Calc.WifiRate(g, w, s); if (r[0][2] != want + " Mbps") bad.Add("Wi-Fi " + g + "/" + w + "/" + s + ": " + r[0][2] + ", wanted " + want); };
                rate("5", "20", "1", "87"); rate("5", "20", "2", "173"); rate("5", "20", "3", "289"); rate("5", "80", "2", "867"); rate("5", "80", "6", "2340"); rate("5", "160", "3", "2340"); rate("4", "40", "2", "300"); rate("6", "80", "2", "1201");
                var one = Calc.LinkBudget("20 dBm", "0", "1500 m at 5800 MHz", "");
                if (Calc.LinkBudget("20 dBm", "0", "1,500 m at 5,800 MHz", "")[0][2] != one[0][2]) bad.Add("1,500 m at 5,800 MHz isn't 1500 m at 5800 MHz");
                if (Calc.LinkBudget("20 dBm", "0", "1,5 km at 5,800 GHz", "")[0][2] != one[0][2]) bad.Add("1,5 km at 5,800 GHz lost its decimal commas");
                if (Calc.Stream("2k60", "", "")[0][2] != Calc.Stream("1440p60", "", "")[0][2]) bad.Add("2k60 isn't 1440p60");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: 802.1X - Windows' own event numbers, and a password network isn't a sign-in", () =>
            {
                var bad = new List<string>(); var t0 = new DateTime(2026, 12, 21, 9, 0, 0); Func<int, int, EvLog.Ev> E = (id, sec) => new EvLog.Ev { Id = id, T = t0.AddSeconds(sec), Text = "" };
                foreach (var k in new[] { "15500:disconnected", "8003:disconnected", "15502:started", "15503:started", "12011:started", "15505:succeeded", "12012:succeeded", "11005:succeeded", "8001:succeeded", "15514:failed", "12013:failed", "8002:failed" })
                { var p = k.Split(':'); string got = EngPack.Kind(E(int.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), 0)); if (got != p[1]) bad.Add(k + " read as " + got); }
                if (EngPack.LastSignIn(new[] { E(8000, 0), E(11005, 1), E(8001, 2) }) != null) bad.Add("a password network counted as 802.1X");
                var f = EngPack.LastSignIn(new[] { E(12011, 0), E(12013, 1), E(8002, 2), E(8001, 900) }); if (f == null || f.Id != 8002) bad.Add("the failure after an 802.1X start was missed");
                if (EngPack.JoinSignIn(new[] { E(12013, 0), E(8001, 60) }) != null) bad.Add("an old failure still stops the join");
                var o = EngPack.JoinSignIn(new[] { E(12012, 0), E(8001, 1) }); if (o == null || o.Id != 12012) bad.Add("a success was lost");
                o = EngPack.JoinSignIn(new[] { E(8001, 0), E(12013, 60) }); if (o == null || o.Id != 12013) bad.Add("a fresh failure was lost");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: certificates - no longer trusted is red, an odd hash isn't a mismatch", () =>
            {
                var bad = new List<string>();
                var a = new EngPack.CertSnap { Name = "before", Trust = "trusted by Windows" }; a.Chain.Add(new[] { "site", "CA", "AA", "2027-01-01" });
                var b = new EngPack.CertSnap { Name = "after", Trust = "NOT trusted: RemoteCertificateChainErrors" }; b.Chain.Add(new[] { "site", "CA", "AA", "2027-01-01" });
                if (EngPack.CertVerdict(a, b)[0] != "2") bad.Add("same certificate, not trusted now: level " + EngPack.CertVerdict(a, b)[0]);
                if (EngPack.CertVerdict(b, a)[0] == "0") bad.Add("not trusted before: green");
                if (EngPack.CertVerdict(a, a)[0] != "0") bad.Add("same and trusted isn't green");
                string f = Path.Combine(Path.GetTempPath(), "am-r119a-" + Guid.NewGuid().ToString("N") + ".txt"); File.WriteAllText(f, "abc", Encoding.ASCII);
                try
                {
                    // FIPS 180-2's "abc": SHA-256 and SHA-224
                    if (CertTools.Hash(f, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", new Toolkit.Run())[0][1] != "Matches") bad.Add("SHA-256 of abc doesn't match");
                    if (CertTools.Hash(f, "23097d223405d8228642a477bda255b32aadbce4bda0b3f7e36c9da7", new Toolkit.Run())[0][1] != "Can't compare") bad.Add("a SHA-224 called a mismatch");
                    if (CertTools.Hash(f, new string('0', 64), new Toolkit.Run())[0][1] != "DOESN'T MATCH") bad.Add("a wrong SHA-256 let through");
                }
                finally { File.Delete(f); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: destination - a silent DNS blocks nothing, IPv6 has private addresses, only tested steps are fine", () =>
            {
                var bad = new List<string>();
                if (DestCheck.DnsSaidNo(1460) || DestCheck.DnsSaidNo(9002) || !DestCheck.DnsSaidNo(9003) || !DestCheck.DnsSaidNo(9501)) bad.Add("DNS answers");
                foreach (var k in new[] { "fd12::1|private", "fe80::1|linklocal", "2606:4700:4700::1111|public", "::ffff:10.0.0.1|private", "8.8.8.8|public" }) { var p = k.Split('|'); if (DestCheck.Kind(p[0]) != p[1]) bad.Add(p[0] + " is " + DestCheck.Kind(p[0])); }
                string web = Investigate.SiteParts(new[] { 0, 0, 0, 0, 0, 0, 0, 0 }), ssh = Investigate.SiteParts(new[] { 0, 0, 0, 0, 3, 3, 0, 0 });
                if (web != "name, route, door, lock and answer all fine") bad.Add("web: " + web);
                if (ssh.Contains("lock") || ssh.Contains("answer") || !ssh.Contains("wasn't tested")) bad.Add("ssh: " + ssh);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: provider report - dark, silent and slightly lossy paths are never \"no real loss\"", () =>
            {
                var bad = new List<string>(); int lv;
                Func<int, string, int, int, bool, PathTools.Hop> H = (n, ip, sent, lost, end) => new PathTools.Hop { N = n, Ip = ip, Sent = sent, Lost = lost, Reached = end, Sum = (sent - lost) * 5.0, Rtt = 5 };
                string q = IspReport.Quiet(new List<PathTools.Hop> { H(1, "", 100, 100, false), H(2, "", 100, 100, false) }, 2, out lv); if (lv == 0 || q.Contains("No real loss")) bad.Add("no hop answered: " + lv + " " + q);
                q = IspReport.Quiet(new List<PathTools.Hop> { H(1, "192.168.1.1", 100, 0, false), H(2, "198.51.100.1", 100, 0, false), H(3, "203.0.113.10", 100, 100, true) }, 2, out lv); if (lv == 0 || q.Contains("No real loss")) bad.Add("destination went dark: " + lv + " " + q);
                q = IspReport.Quiet(new List<PathTools.Hop> { H(1, "192.168.1.1", 100, 0, false), H(2, "198.51.100.1", 100, 2, false), H(3, "203.0.113.10", 100, 2, true) }, 2, out lv); if (lv != 1) bad.Add("2% from hop 2 on: " + lv + " " + q);
                q = IspReport.Quiet(new List<PathTools.Hop> { H(1, "192.168.1.1", 100, 0, false), H(2, "198.51.100.1", 100, 0, false), H(3, "203.0.113.10", 100, 0, true) }, 2, out lv); if (lv != 0 || !q.Contains("No real loss")) bad.Add("a clean path: " + lv + " " + q);
                var names = new Dictionary<string, string> { { "198.51.100.1", "a.one.co.uk" }, { "198.51.100.2", "b.one.co.uk" }, { "203.0.113.1", "c.two.co.uk" } };
                string ho = IspReport.HandOff(names.Keys.Select((ip, i) => H(i + 1, ip, 10, 0, false)).ToList(), ip => names[ip]); if (ho != "c.two.co.uk") bad.Add("hand-off between two .co.uk names: \"" + ho + "\"");
                string svg = IspReport.HourSvg(new Dictionary<int, double> { { 20, 2.5 }, { 21, 0 } }); int no = svg.Split(new[] { "not measured" }, StringSplitOptions.None).Length - 1; if (no != 22) bad.Add(no + " hours drawn as not measured, wanted 22");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: a path's own-ping loss isn't drawn as real, and a damaged browser table is skipped", () =>
            {
                var bad = new List<string>(); Func<int, int, bool, PathTools.Hop> H = (n, lost, end) => new PathTools.Hop { N = n, Ip = "198.51.100." + n, Sent = 100, Lost = lost, Reached = end, Sum = (100 - lost) * 5.0, Rtt = 5 };
                string j = LabViews.PathDoc("x", DateTime.Now, new List<PathTools.Hop> { H(1, 0, false), H(2, 50, false), H(3, 0, false), H(4, 5, true) }, LabViews.TestPc(), "wifi");
                if (j.Contains("\"st\":\"bad\"") || j.Split(new[] { "\"st\":\"warn\"" }, StringSplitOptions.None).Length != 2) bad.Add("only the last hop's 5% is real: " + j);
                // a table whose index says "at 2^31-1, 2^31-1 bytes long": the sum used to wrap round and ask for 2 GB
                string dir = Path.Combine(Path.GetTempPath(), "am-r119a-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
                try
                {
                    var d = new byte[48]; d[0] = 0; d[1] = 0; int p = 2; for (int k = 0; k < 2; k++) { for (int i = 0; i < 4; i++) d[p++] = 0xFF; d[p++] = 0x07; }
                    BitConverter.GetBytes(0xdb4775248b80fb57UL).CopyTo(d, 40); File.WriteAllBytes(Path.Combine(dir, "000005.ldb"), d);
                    if (BrowserStore.LevelDb(dir).Count != 0) bad.Add("a damaged table gave rows");
                }
                finally { Directory.Delete(dir, true); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: TCP sender says when the far side hung up", () =>
            {
                var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
                try
                {
                    var srv = System.Threading.Tasks.Task.Factory.StartNew(() => { using (var c = l.AcceptTcpClient()) { var b = new byte[16]; c.GetStream().Read(b, 0, b.Length); } });
                    var rows = Lab.Tcp(M, "127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port, "hi", "yes", new Toolkit.Run()); srv.Wait(3000);
                    string all = string.Join(" | ", rows.Select(x => x[1] + "=" + x[2]));
                    if (!all.Contains("closed the connection")) throw new InvalidOperationException(all);
                }
                finally { l.Stop(); }
            });
            // gaps1 (21 Dec): the guided verdicts and the two storytellers, on made-up numbers
            Func<int, bool, string, Monitor> mon = (sig, wifi, was) =>
            {
                var x = new Monitor(); lock (x.L) { x.AdapterKind = wifi ? "Wi-Fi" : "LAN"; x.WifiSignal = sig; x.GwEverReplied = was == "answered"; }
                x.Latest = new Snap { LossPct = 0, Mem = 40 }; for (int i = 0; i < 20; i++) { x.Cpu.Add(12); x.Dns.Add(20); x.Up.Add(0.1); x.Down.Add(1); } return x;
            };
            T("r119 checksA: The internet is slow - the first slow leg is named, a silent router isn't always a dead one", () =>
            {
                var bad = new List<string>(); var quiet = new PcRecord.Capture { Who = "unknown", Lv = 3 };
                Func<Monitor, double, double, PcRecord.Capture, GuideRun> go = (x, gw, net, cap) => { for (int i = 0; i < 20; i++) { x.GwPing.Add(gw); x.NetPing.Add(net); } var r = new GuideRun(); Investigate.Slow(x, r, double.NaN, cap); return r; };
                var g = go(mon(80, true, "answered"), 3, 20, quiet); if (g.Lv != 0) bad.Add("all quick: " + g.Lv + " " + g.Finding);
                g = go(mon(80, true, "never"), double.NaN, 20, quiet); if (g.Lv != 0 || g.Finding.Contains("isn't answering at all")) bad.Add("a router that ignores ping: " + g.Lv + " " + g.Finding);
                g = go(mon(80, false, "answered"), double.NaN, double.NaN, quiet); if (g.Lv != 2 || !g.Finding.StartsWith("Your router isn't answering at all", StringComparison.Ordinal) || g.Finding.Contains("Wi-Fi")) bad.Add("router and internet silent on a cable: " + g.Lv + " " + g.Finding);
                g = go(mon(80, true, "answered"), 90, 110, quiet); if (g.Lv != 2 || !g.Finding.Contains("on the Wi-Fi")) bad.Add("slow first hop: " + g.Finding);
                g = go(mon(80, true, "answered"), 3, 400, quiet); if (g.Lv != 2 || !g.Finding.Contains("past your router")) bad.Add("slow past the router: " + g.Finding);
                var x2 = mon(80, true, "answered"); for (int i = 0; i < 20; i++) x2.Dns.Add(600); g = go(x2, 3, 20, quiet); if (g.Lv != 1 || !g.Finding.Contains("name lookups")) bad.Add("slow DNS: " + g.Finding);
                g = go(mon(80, true, "answered"), 3, 20, new PcRecord.Capture { Who = "pc", Lv = 2, Text = "this PC.", Cause = "the disk was busy" }); if (g.Lv != 2 || g.Finding != "this PC.") bad.Add("this PC: " + g.Finding);
                var ro = new GuideRun(); Investigate.Slow(mon(80, true, "never"), ro, double.NaN, quiet); if (ro.Lv != 3) bad.Add("checks off: " + ro.Lv + " " + ro.Finding);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: I keep disconnecting - the internet's outages aren't the Wi-Fi's, and unwatched isn't clean", () =>
            {
                var bad = new List<string>(); bool keep = Cfg.History; var t0 = DateTime.Now.AddHours(-3);
                Func<string, int, int, string, Timeline.Ev> E = (kind, lv, min, text) => new Timeline.Ev { T = t0.AddMinutes(min), Lv = lv, Kind = kind, Text = text };
                Func<Monitor, double, Timeline.Ev[], GuideRun> go = (x, h, ev) => { var r = new GuideRun(); Investigate.DropsVerdict(x, r, ev.ToList(), h); return r; };
                try
                {
                    Cfg.History = true; var cable = mon(-1, false, "answered"); var wifi = mon(80, true, "answered");
                    var g = go(cable, 24, new[] { E("inet", 2, 0, "Internet stopped"), E("inet", 0, 2, "back"), E("inet", 2, 60, "Internet stopped") }); if (g.Lv != 2 || !g.Finding.Contains("own link stayed up") || g.Finding.Contains("Wi-Fi")) bad.Add("internet outages on a cable: " + g.Finding);
                    g = go(wifi, 24, new[] { E("wifi", 1, 0, "Wi-Fi signal fell from 80% to 20%"), E("wifi", 2, 1, "Wi-Fi dropped") }); if (g.Lv != 1 /* one drop, over by now: worth a look, not red */ || !g.Finding.Contains("right after the signal fell")) bad.Add("a drop after a weak signal: " + g.Finding);
                    g = go(wifi, 24, new[] { E("wifi", 1, 0, "Wi-Fi signal fell from 80% to 20%"), E("wifi", 2, 30, "Wi-Fi dropped") }); if (g.Lv != 1 || !g.Finding.Contains("even with a good signal")) bad.Add("a drop with a good signal: " + g.Finding);
                    g = go(wifi, 24, new[] { E("vpn", 1, 0, "VPN dropped"), E("vpn", 0, 1, "VPN connected") }); if (g.Lv != 1 || !g.Finding.Contains("the VPN is what drops")) bad.Add("only the VPN: " + g.Finding);
                    g = go(wifi, 24, new[] { E("vpn", 1, 0, "VPN disconnected") }); if (g.Lv != 3 || !g.Finding.Contains("once, and this can't tell")) bad.Add("a VPN closed for the day: " + g.Lv + " " + g.Finding);
                    g = go(wifi, 24, new Timeline.Ev[0]); if (g.Lv != 0) bad.Add("a clean day: " + g.Lv + " " + g.Finding);
                    g = go(wifi, 5, new Timeline.Ev[0]); if (g.Lv != 3) bad.Add("5 hours watched: " + g.Lv);
                    g = go(wifi, double.NaN, new Timeline.Ev[0]); if (g.Lv != 3) bad.Add("history not read: " + g.Lv);
                    g = go(wifi, 24, new[] { E("wifi", 2, -60 * 23, "Wi-Fi dropped") }); if (g.Lv != 0) bad.Add("a drop 26 hours ago counted: " + g.Finding);
                }
                finally { Cfg.History = keep; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: Works at home, not on VPN - a size problem is the VPN's only when it's up, and unmeasured is said", () =>
            {
                var bad = new List<string>(); var ok = new[] { "0", "DNS", "honest", "", "m" };
                Func<PathTools.Hop, bool, GuideRun> size = (h, vpn) => { var r = new GuideRun(); string v = ""; int lv = 0; Investigate.PathSize(r, h, "srv", vpn, ref v, ref lv); Investigate.VpnVerdict(r, "srv", vpn, null, ok, 0, v, lv, vpn && h.BlackHole, h.Mtu > 0); return r; };
                var hole = new PathTools.Hop { Ip = "192.0.2.9", Mtu = 1380, BlackHole = true, MtuNote = "bigger ones vanish" };
                var g = size(hole, false); if (g.Lv != 1 || !g.Finding.Contains("isn't the VPN's doing")) bad.Add("a hole with no VPN: " + g.Lv + " " + g.Finding);
                g = size(hole, true); if (g.Lv != 2 || !g.Finding.Contains("MTU black hole at 1380")) bad.Add("a hole through the VPN: " + g.Lv + " " + g.Finding);
                g = size(new PathTools.Hop { Ip = "192.0.2.9", MtuNote = "no answer" }, true); if (g.Lv != 0 || !g.Finding.Contains("couldn't be measured") || g.Finding.Contains("full packets get through")) bad.Add("size not measured: " + g.Lv + " " + g.Finding);
                if (g.ObservedCopy()[0][1] != "3") bad.Add("the unmeasured row is level " + g.ObservedCopy()[0][1]);
                g = size(new PathTools.Hop { Ip = "192.0.2.9", Mtu = 1500, MtuNote = "full size" }, true); if (g.Lv != 0 || !g.Finding.Contains("full packets get through")) bad.Add("all fine: " + g.Finding);
                g = size(new PathTools.Hop { Ip = "192.0.2.9", Mtu = 1500, MtuNote = "full size" }, false); if (g.Lv != 3) bad.Add("no VPN up: " + g.Lv);
                Func<string[], string[], int, GuideRun> v2 = (ov, dns, nrpt) => { var r = new GuideRun(); Investigate.VpnVerdict(r, "srv", true, ov, dns, nrpt, "", 0, false, true); return r; };
                g = v2(new[] { "2", "Overlap", "192.168.1.0/24 is on both" }, ok, 0); if (g.Lv != 2 || !g.Finding.StartsWith("192.168.1.0/24 is on both", StringComparison.Ordinal)) bad.Add("overlap: " + g.Finding);
                g = v2(new[] { "1", "Overlap", "the VPN covers your home" }, ok, 0); if (g.Lv != 1) bad.Add("a covered home network: " + g.Lv);
                g = v2(null, new[] { "2", "DNS", "answers made-up names", "", "m" }, 2); if (g.Lv != 1) bad.Add("lying DNS with name rules: " + g.Lv);
                g = v2(null, new[] { "3", "DNS", "no answer", "", "u" }, 0); if (g.Lv != 3) bad.Add("DNS not tested: " + g.Lv);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: Network therapy - a day nobody measured is never a good day", () =>
            {
                var bad = new List<string>(); bool keep = Cfg.History; string tmp = Path.Combine(Path.GetTempPath(), "am-r119t-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp); string hd = History.DirOverride, ld = Ledger.DirOverride;
                try
                {
                    History.DirOverride = tmp; Ledger.DirOverride = tmp; Cfg.History = true; var x = mon(80, true, "answered");
                    var r = Fun.Therapy(x, "2001-01-01", new Toolkit.Run()); if (r.Count != 1 || r[0][0] != "3" || !r[0][2].StartsWith("nothing was measured", StringComparison.Ordinal)) bad.Add("2001: " + r[0][0] + " " + r[0][1] + " " + r[0][2]);
                    r = Fun.Therapy(x, "yesterday", new Toolkit.Run()); if (r[0][0] != "3") bad.Add("yesterday with no history: " + r[0][0]);
                    r = Fun.Therapy(x, "the bad one", new Toolkit.Run()); if (r[0][1] != "Which day?") bad.Add("not a day: " + r[0][1]);
                    Cfg.History = false; r = Fun.Therapy(x, "yesterday", new Toolkit.Run()); if (r[0][1] != "History is off") bad.Add("history off: " + r[0][1]);
                }
                finally { Cfg.History = keep; History.DirOverride = hd; Ledger.DirOverride = ld; try { Directory.Delete(tmp, true); } catch (IOException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 checksA: Packet journey - who said no: this PC, the server or a router on the way", () =>
            {
                var bad = new List<string>(); string me = "192.0.2.50", srv = "203.0.113.40", rtr = "192.0.2.1", m1 = "02:00:5e:10:00:01", m2 = "02:00:5e:20:00:01";
                Func<string, Journey.Note> said = from =>
                {
                    var f = new Journey.Flow { Remote = srv, RemotePort = 7086, LocalPort = 61000, Udp = true }; var w = new Pcap.Writer(); var body = new byte[90];
                    for (int i = 0; i < 20; i++) { w.Add(0.01, Pcap.Eth(m2, m1, 0x0800, Pcap.Ip4(me, srv, 17, 64, Pcap.Udp(61000, 7086, body)))); w.Add(0.01, Pcap.Eth(m1, m2, 0x0800, Pcap.Ip4(srv, me, 17, 52, Pcap.Udp(7086, 61000, body)))); }
                    bool mine = from == me; var about = mine ? Pcap.Ip4(srv, me, 17, 52, Pcap.Udp(7086, 61000, body)) : Pcap.Ip4(me, srv, 17, 64, Pcap.Udp(61000, 7086, body));
                    w.Add(0.01, Pcap.Eth(mine ? m2 : m1, mine ? m1 : m2, 0x0800, Pcap.Ip4(from, mine ? srv : me, 1, 64, Pcap.Icmp4(3, 3, new byte[4].Concat(about.Take(28)).ToArray()))));
                    var pk = Pcap.Parse(w.Bytes(), k => Journey.Belongs(k, f)); var recs = Journey.Records(pk, f, pk[0].Abs); string kind = Journey.Kind(f, recs); Journey.Translate(recs, kind);
                    return Journey.Explain(f, recs, kind, false).FirstOrDefault(n => n.Title == "Something refused delivery");
                };
                foreach (var c in new[] { new[] { me, "1", "This PC said" }, new[] { srv, "2", "The server said" }, new[] { rtr, "2", "A router on the way said" } })
                { var n = said(c[0]); if (n == null || n.Lv.ToString(System.Globalization.CultureInfo.InvariantCulture) != c[1] || !n.Text.StartsWith(c[2], StringComparison.Ordinal)) bad.Add("wanted \"" + c[2] + "\": " + (n == null ? "nothing" : n.Lv + " " + n.Text)); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
