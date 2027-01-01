// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace AdeeboMeter
{
    // 1 Jan 2027, the verdicts put right in certificates, captures, mail, calculators, security and lab tools: each wrong answer
    // is now right, and the real fault that looks like it still gets its own
    static partial class SelfTest
    {
        static partial void LeafProtoTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<string, List<string>> done = (ok, bad) => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(8))); sb.AppendLine("      " + ok); };
            Action<List<string>, string, object, object> same = (bad, what, want, got) => { if (!Equals(want, got)) bad.Add(what + ": " + got + ", not " + want); };
            Func<List<string[]>, string> all = l => string.Join(" | ", l.Select(x => x[0] + " " + x[1] + "=" + x[2]));
            T("leaf proto: a bad certificate - this PC's clock, a sign-in page, or the site", () =>
            {
                var bad = new List<string>();
                same(bad, "clock off", TlsWhy.PcClock, TlsWhy.Ours("expired", true, false)); same(bad, "clock not compared", TlsWhy.PcClockMaybe, TlsWhy.Ours("notyet", null, false)); same(bad, "sign-in page", TlsWhy.SignInFirst, TlsWhy.Ours("name", false, true));
                same(bad, "clock right, really expired", "", TlsWhy.Ours("expired", false, false)); same(bad, "wrong name, clock off", "", TlsWhy.Ours("name", true, false)); same(bad, "private root, clock off", "", TlsWhy.Ours("privateroot", true, false));
                if (!TlsWhy.WhoSees("expired", "").Contains("visitors get a warning") || TlsWhy.WhoSees("expired", TlsWhy.PcClock).Contains("visitors")) bad.Add("who gets the warning");
                same(bad, "hotel, clock", "1", Picks.HttpsOurs(TlsWhy.PcClock)[0]); same(bad, "hotel, sign-in page", "3", Picks.HttpsOurs(TlsWhy.SignInFirst)[0]);
                done("blamed on the PC only when its clock was compared; a wrong name or an unknown signer stays the site's", bad);
            });
            T("leaf proto: certificates near their end by how long they live", () =>
            {
                var bad = new List<string>(); var ok = new TlsWhy.Found();
                same(bad, "45-day certificate, 20 left", 0, Limits.CertLv(DateTime.Now.AddDays(-25), DateTime.Now.AddDays(20), DateTime.Now)); same(bad, "a year's, 10 left", "1", Sectors.CalRow("a.test", 10, "X", ok)[0]);
                same(bad, "a year's, 60 left", "0", Sectors.CalRow("a.test", 60, "X", ok)[0]); same(bad, "over", "2", Sectors.CalRow("a.test", -1, "X", ok)[0]);
                done("20 of 45 days left is fine, 10 of a year isn't, over is red", bad);
            });
            T("leaf proto: a page's own certificate at a home address, a JWT, two runs compared", () =>
            {
                var bad = new List<string>(); var none = new List<X509Certificate2>();
                using (var own = R119Cert("nas.test", "nas.test", -5, 50, false, null, ""))
                {
                    var rows = new List<string[]>(); CertChain.Ladder(rows, own, none, true, true, true); if (rows.Any(r => r[0] == "2") || !rows.Any(r => r[0] == "1" && r[1] == "In plain words")) bad.Add("at home: " + all(rows));
                    rows = new List<string[]>(); CertChain.Ladder(rows, own, none, true, true, false); if (!rows.Any(r => r[0] == "2")) bad.Add("on the internet it isn't red: " + all(rows));
                }
                using (var late = R119Cert("nas.test", "nas.test", -50, -2, false, null, "")) { var rows = new List<string[]>(); CertChain.Ladder(rows, late, none, true, true, true); if (!rows.Any(r => r[0] == "2")) bad.Add("expired at home isn't red"); }
                string pub = EngPack.TrustWords("", true), old = EngPack.TrustWords("", false), priv = EngPack.TrustWords("Corp Root", true);
                Func<string, string, string, string, EngPack.CertSnap> snap = (n, by, id, trust) => { var s = new EngPack.CertSnap { Name = n, Trust = trust }; s.Chain.Add(new[] { "site", by, id, "2027-01-01" }); return s; };
                Func<EngPack.CertSnap, EngPack.CertSnap, string> v = (a, b) => EngPack.CertVerdict(a, b)[0];
                same(bad, "two public issuers", "0", v(snap("a", "A", "1", pub), snap("b", "B", "2", pub))); same(bad, "saved by an older version", "1", v(snap("a", "A", "1", old), snap("b", "B", "2", old)));
                same(bad, "an added root re-signs", "2", v(snap("a", "A", "1", pub), snap("b", "B", "2", priv))); same(bad, "not trusted", "2", v(snap("a", "A", "1", pub), snap("b", "B", "2", "NOT trusted: x")));
                same(bad, "same one, trusted now", "0", v(snap("a", "A", "1", "NOT trusted: x"), snap("b", "A", "1", pub))); same(bad, "same one, trusted through an added root now", "1", v(snap("a", "A", "1", "NOT trusted: x"), snap("b", "A", "1", priv)));
                Func<string, string> b64 = s => Convert.ToBase64String(Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                string open = all(CertTools.Decode(b64("{\"alg\":\"none\"}") + "." + b64("{\"sub\":\"x\"}") + ".")), sgn = all(CertTools.Decode(b64("{\"alg\":\"HS256\"}") + "." + b64("{\"sub\":\"x\"}") + ".c2lnbmF0dXJl"));
                if (!open.Contains("NOT signed")) bad.Add("unsigned JWT: " + open); if (sgn.Contains("NOT signed")) bad.Add("signed JWT: " + sgn);
                done("normal on a NAS, red on the internet; a change of public issuer is fine, a re-signed site is red", bad);
            });
            T("leaf proto: hosts file - real redirects found, home names and blocking lists fine", () =>
            {
                var bad = new List<string>(); Func<string, string> lv = s => Security.HostsSay(s.Split('\n'), false)[0][0];
                foreach (var r in new[] { "93.184.216.34 chase.com", "10.0.0.9 www.paypal.com", "93.184.216.34 login.contoso.com", "93.184.216.34 www.mybank.com", "192.168.1.5 login.microsoftonline.com" }) same(bad, r, "2", lv(r));
                foreach (var r in new[] { "93.184.216.34 blog.mine.net", "127.0.0.1 download.windowsupdate.com", "10.0.0.9 app.contoso.com" }) same(bad, r, "1", lv(r));
                foreach (var r in new[] { "192.168.1.20 nas", "192.168.1.20 host.docker.internal", "0.0.0.0 ads.example.net", "# 1.2.3.4 chase.com", "" }) same(bad, "[" + r + "]", "0", lv(r));
                same(bad, "a bad line after a good block list", "2", lv("0.0.0.0 ads.example.net\n93.184.216.34 chase.com")); same(bad, "cut", "3", Security.HostsSay(new[] { "0.0.0.0 a.example" }, true)[0][0]);
                done("a bank or a sign-in name sent elsewhere is red, any other public name is a look, home names are fine", bad);
            });
            T("leaf proto: added root certificates, and old TLS as Windows comes", () =>
            {
                var bad = new List<string>(); var no = new List<string>(); var one = new List<string> { "Odd Root" };
                if (Security.RootsOwn(false, no, true, no, no) != null) bad.Add("nothing added"); same(bad, "an unknown one", "1", Security.RootsOwn(false, one, true, no, no)[0][0]); same(bad, "company PC", "3", Security.RootsOwn(true, one, true, no, no)[0][0]); same(bad, "list not read", "3", Security.RootsOwn(false, one, false, no, no)[0][0]);
                if (!Security.RootsOwn(false, one, true, no, no)[0][2].Contains("Odd Root")) bad.Add("its name isn't said");
                same(bad, "nothing set, 24H2", "3", Security.TlsOldSay(-1, -1, -1, 26100)[0][0]); same(bad, "off", "0", Security.TlsOldSay(0, 0, -1, 26100)[0][0]); same(bad, "turned on", "1", Security.TlsOldSay(1, -1, -1, 26300)[0][0]); same(bad, "SSL 3.0 on", "1", Security.TlsOldSay(0, 0, 1, 26100)[0][0]); same(bad, "newer, nothing set", "0", Security.TlsOldSay(-1, -1, -1, 27000)[0][0]);
                var now = new DateTime(2026, 11, 16); same(bad, "waiting for a restart", "1", Security.UpdatesSay(now.AddDays(-2), now, true, false)[0][0]); same(bad, "this month's not in yet, its first week", "0", Security.UpdatesSay(now.AddDays(-4), now, false, false)[0][0]); same(bad, "half a year", "2", Security.UpdatesSay(now.AddDays(-180), now, false, false)[0][0]); same(bad, "not known", "3", Security.UpdatesSay(DateTime.MinValue, now, false, false)[0][0]);
                done("an unknown root is named, a company's isn't an attack; only a setting turns old TLS on", bad);
            });
            T("leaf proto: failed sign-ins - a network's name isn't a reason, the radio isn't a sign-in", () =>
            {
                var bad = new List<string>(); string head = "Profile Name: trust-me\r\nSSID: Certificate Cafe\r\nConnection Mode: Automatic connection with a profile\r\n";
                if (EngPack.Hint(head).Contains("certificate") || WinEvidence.Hint(head).Contains("certificate")) bad.Add("the network's name was read as the reason"); if (EngPack.Why(head + "Failure Reason: The driver disconnected while associating.") != "") bad.Add("association read as a sign-in");
                if (!EngPack.Hint(head + "Failure Reason: The server certificate has expired").Contains("expired")) bad.Add("an expired certificate isn't said"); if (WinEvidence.Hint(head + "Reason: Wrong password").IndexOf("password", StringComparison.Ordinal) < 0) bad.Add("a wrong password isn't said");
                same(bad, "driver failed", true, WinEvidence.NotSignIn(8002, head, "229378")); same(bad, "security timed out", false, WinEvidence.NotSignIn(8002, head, "229382")); same(bad, "the wrong password", false, WinEvidence.NotSignIn(8002, head, "163853")); same(bad, "key exchange", false, WinEvidence.NotSignIn(8002, head, "294914")); same(bad, "802.1X", false, WinEvidence.NotSignIn(8002, head, "327681"));
                same(bad, "mobile", "mobile broadband connected", EngPack.LinkWords(NetworkInterfaceType.Wwanpp)); same(bad, "cable", "cable connected", EngPack.LinkWords(NetworkInterfaceType.Ethernet));
                done("only the event's own reason counts, in any language by Windows' number", bad);
            });
            T("leaf proto: captures - DHCP pairs, a refusal then a lease, Wi-Fi keys alone, two IPv6 routers", () =>
            {
                var bad = new List<string>(); string pc = "02:00:5e:10:00:01";
                Func<int, string, string, string, byte[]> msg = (type, your, srv, router) =>
                {
                    bool cli = type == 1 || type == 3; var b = new byte[240]; b[0] = (byte)(cli ? 1 : 2); b[1] = 1; b[2] = 6; b[7] = 9; IPAddress.Parse(your).GetAddressBytes().CopyTo(b, 16); Pcap.Mac(pc).CopyTo(b, 28); b[236] = 99; b[237] = 130; b[238] = 83; b[239] = 99;
                    var m = b.Concat(new byte[] { 53, 1, (byte)type }).Concat(cli ? new byte[0] : new byte[] { 54, 4 }.Concat(IPAddress.Parse(srv).GetAddressBytes()).Concat(new byte[] { 3, 4 }).Concat(IPAddress.Parse(router).GetAddressBytes())).Concat(new byte[] { 255 }).ToArray();
                    return Pcap.Eth("ff:ff:ff:ff:ff:ff", pc, 0x0800, Pcap.Ip4(cli ? "0.0.0.0" : srv, "255.255.255.255", 17, 64, Pcap.Udp(cli ? 68 : 67, cli ? 67 : 68, m)));
                };
                Func<byte[][], List<Pcap.Pkt>> cap = p => { var w = new Pcap.Writer(); foreach (var x in p) w.Add(0.01, x); return Pcap.Parse(w.Bytes()); };
                byte[] disc = msg(1, "0.0.0.0", "", ""), req = msg(3, "0.0.0.0", "", ""), ack = msg(5, "192.0.2.50", "192.0.2.1", "192.0.2.1"), nak = msg(6, "0.0.0.0", "192.0.2.1", "192.0.2.1"), off1 = msg(2, "192.0.2.50", "192.0.2.1", "192.0.2.1");
                Func<byte[][], string, string> find = (p, name) => { var r = Replay.DhcpRows(cap(p), new List<string[]>()).FirstOrDefault(x => x[1].StartsWith(name, StringComparison.Ordinal)); return r == null ? "-" : r[0]; };
                same(bad, "a pair", "1", find(new[] { disc, off1, msg(2, "192.0.2.90", "192.0.2.2", "192.0.2.1"), req, ack }, "Two DHCP")); same(bad, "a stranger", "2", find(new[] { disc, off1, msg(2, "192.168.137.9", "192.168.137.1", "192.168.137.1"), req, ack }, "Two DHCP"));
                same(bad, "refused, then a lease", "3", find(new[] { req, nak, disc, off1, req, ack }, "Refused")); same(bad, "its lease", "0", find(new[] { req, nak, disc, off1, req, ack }, "Lease for")); same(bad, "refused and no lease", "2", find(new[] { req, nak }, "Refused")); same(bad, "requests unanswered", "2", find(new[] { req, req }, "No answer to"));
                Func<int, byte[], byte[]> eapol = (type, body) => Pcap.Eth("01:80:c2:00:00:03", pc, 0x888e, new byte[] { 2, (byte)type, 0, (byte)body.Length }.Concat(body).ToArray());
                Func<byte[][], string> eap = p => Replay.EapRows(cap(p), new List<string[]>()).First(x => x[1] == "Verdict")[0];
                same(bad, "keys alone", "3", eap(new[] { eapol(3, new byte[8]), eapol(3, new byte[8]) })); same(bad, "a start nobody answered", false, eap(new[] { eapol(1, new byte[0]), eapol(3, new byte[8]) }) == "3");
                Func<string, string, string, byte[]> ra = (mac, src, net) =>
                {
                    var b = new byte[48]; b[0] = 134; b[4] = 64; b[6] = 7; b[16] = 3; b[17] = 4; b[18] = 64; b[19] = 0xc0; b[20] = 0; b[21] = 1; b[24] = 0; b[25] = 1; IPAddress.Parse(net).GetAddressBytes().CopyTo(b, 32);
                    var h = new byte[40]; h[0] = 0x60; h[5] = 48; h[6] = 58; h[7] = 255; IPAddress.Parse(src).GetAddressBytes().CopyTo(h, 8); IPAddress.Parse("ff02::1").GetAddressBytes().CopyTo(h, 24); return Pcap.Eth("33:33:00:00:00:01", mac, 0x86dd, h.Concat(b).ToArray());
                };
                Func<string, string> two = n => { var r = Replay.RaRows(cap(new[] { ra("02:00:5e:00:00:0a", "fe80::a", "2001:db8:1::"), ra("02:00:5e:00:00:0b", "fe80::b", n) }), new List<string[]>()).FirstOrDefault(x => x[1] == "More than one router"); return r == null ? "-" : r[0]; };
                same(bad, "a pair of routers", "1", two("2001:db8:1::")); same(bad, "another network's router", "2", two("2001:db8:2::"));
                done("a pair that agrees is a look, a stranger is red; a lease after a refusal is the outcome", bad);
            });
            T("leaf proto: a mail server with no greeting, SSH's age, a router that doesn't loop back", () =>
            {
                var bad = new List<string>(); string h = "mx.example.com:25";
                same(bad, "no greeting", "MX found > connected > NO greeting", EngPack.HowFar(new List<string[]> { new[] { "2", h, "the port is open, but no mail greeting came in 8 s", "", "m" } })); if (!EngPack.HowFar(new List<string[]> { new[] { "2", h, "timed out", "", "m" } }).EndsWith("connection FAILED", StringComparison.Ordinal)) bad.Add("a closed port");
                string deb = Protocols.SshAge("SSH-2.0-OpenSSH_8.9p1 Ubuntu-3ubuntu0.10"), raw = Protocols.SshAge("SSH-2.0-OpenSSH_8.9p1"); if (deb == null || !deb.Contains("unless the fixes")) bad.Add("Ubuntu's: " + deb); if (raw == null || raw.Contains("unless")) bad.Add("a plain old one: " + raw);
                done("the step that failed is the one named; Ubuntu keeps the old number on a fixed OpenSSH", bad);
            });
            T("leaf proto: DHCP as Windows writes it, leases by their length, slow router pings", () =>
            {
                var bad = new List<string>(); same(bad, "0.0.0.0", "none from DHCP", SysTools.DhcpAddr("0.0.0.0", "0.0.0.0")); same(bad, "a real one", "192.0.2.5 / 255.255.255.0", SysTools.DhcpAddr("192.0.2.5", "255.255.255.0"));
                var t = new DateTime(2026, 11, 1, 10, 0, 0); same(bad, "8 min left of 15", false, SysTools.LeaseLate(t, DateTime.MinValue, t.AddMinutes(15), t.AddMinutes(7))); same(bad, "1 min left of 15", true, SysTools.LeaseLate(t, DateTime.MinValue, t.AddMinutes(15), t.AddMinutes(14))); same(bad, "2 h left of 24", true, SysTools.LeaseLate(t, DateTime.MinValue, t.AddHours(24), t.AddHours(22)));
                if (!SysTools.NoDhcp(true, NetworkInterfaceType.Wwanpp, false).Contains("mobile") || !SysTools.NoDhcp(true, NetworkInterfaceType.Ethernet, true).Contains("VPN") || SysTools.NoDhcp(true, NetworkInterfaceType.Ethernet, false).Contains("VPN")) bad.Add("who gives the address");
                double a = 60, j = 30; int l = 0; var slow = Enumerable.Repeat(60.0, 30).ToArray(); var quick = Enumerable.Repeat(12.0, 30).ToArray(); if (!Guided.SlowPings(slow, quick, 2, 15, ref a, ref j, ref l) || a > 20) bad.Add("a router that is only slow to answer pings: " + a);
                a = 60; j = 0; l = 0; if (Guided.SlowPings(slow, Enumerable.Repeat(75.0, 30).ToArray(), 2, 15, ref a, ref j, ref l) || a != 60) bad.Add("a really slow home leg was excused: " + a);
                if (!Guided.LegName("", NetworkInterfaceType.Wwanpp).Contains("mobile") || !Guided.LegName("Wi-Fi", NetworkInterfaceType.Wireless80211).Contains("Wi-Fi") || !Guided.LegName("", NetworkInterfaceType.Ethernet).Contains("cable")) bad.Add("the first leg's name");
                same(bad, "site down, internet down", false, Sectors.Logged(false, false, false, true)); same(bad, "site down, internet up", true, Sectors.Logged(false, false, true, true)); same(bad, "home device down, router up", true, Sectors.Logged(false, true, false, true)); same(bad, "nothing at home answers", false, Sectors.Logged(false, true, false, false));
                done("a short lease isn't late; an outage here isn't the site's", bad);
            });
            T("leaf proto: ports a server needn't have, changed addresses, ping differences", () =>
            {
                var bad = new List<string>(); var web = new[] { 80, 443, 8080, 8443 }; var must = MoreTools.Musts("web", web); Func<string, List<string>> st = s => s.Split(' ').ToList();
                same(bad, "a normal web server", 0, MoreTools.ManyLv(web, st("open open refused silent"), must)); same(bad, "no 443", 1, MoreTools.ManyLv(web, st("open refused refused refused"), must)); same(bad, "nothing answers", 2, MoreTools.ManyLv(web, st("silent silent silent silent"), must));
                same(bad, "8080 alone", 3, MoreTools.PortLv(8080, "refused", must)); same(bad, "443 silent", 2, MoreTools.PortLv(443, "silent", must)); var mine = new[] { 22, 1194 }; same(bad, "OpenVPN over UDP", 3, MoreTools.PortLv(1194, "silent", MoreTools.Musts("22,1194", mine))); same(bad, "a port asked for by number", 2, MoreTools.PortLv(22, "silent", MoreTools.Musts("22,1194", mine)));
                same(bad, "taking turns", true, Sectors.Rotation("198.51.100.1 198.51.100.2", "198.51.100.2 198.51.100.3")); same(bad, "moved", false, Sectors.Rotation("198.51.100.1", "203.0.113.9")); same(bad, "moved nearby", false, Sectors.Rotation("198.51.100.1", "198.51.100.77"));
                same(bad, "3 and 6 ms", true, MoreTools.SamePing("3 ms", "6 ms")); same(bad, "20 and 80 ms", false, MoreTools.SamePing("20 ms", "80 ms")); same(bad, "an answer, then none", false, MoreTools.SamePing("20 ms", "no answer"));
                done("443 missing is a look, 8080 missing isn't; one moved address is still a change", bad);
            });
            T("leaf proto: switches, UPS and marked packets", () =>
            {
                var bad = new List<string>(); var busy = Enumerable.Repeat(5.0, 15).Concat(new[] { 95.0 }).ToList();
                same(bad, "one busy core of 16", 1, SnmpTools.CpuLv(busy)); same(bad, "all busy", 2, SnmpTools.CpuLv(new List<double> { 90, 95 })); same(bad, "idle", 0, SnmpTools.CpuLv(new List<double> { 5, 9 }));
                same(bad, "dormant", false, SnmpTools.IfDown("up", "dormant")); same(bad, "down", true, SnmpTools.IfDown("up", "down")); same(bad, "lower layer down", true, SnmpTools.IfDown("up", "lowerLayerDown")); same(bad, "turned off", false, SnmpTools.IfDown("down", "down"));
                same(bad, "UPS 4 min", 2, Calc.UpsLv(4)); same(bad, "UPS 8 min", 1, Calc.UpsLv(8)); same(bad, "UPS 15 min", 0, Calc.UpsLv(15)); same(bad, "UPS not known", 3, Calc.UpsLv(-1));
                if (!Lab.CompareSay(9, 20, 0, 1, 10, 10).StartsWith("Too few", StringComparison.Ordinal)) bad.Add("1 lost of 5"); if (!Lab.CompareSay(30, 50, 0, 10, 10, 10).StartsWith("Marked packets are dropped", StringComparison.Ordinal)) bad.Add("10 lost of 20"); if (!Lab.CompareSay(0, 100, 100, 0, double.NaN, double.NaN).StartsWith("Nothing answered", StringComparison.Ordinal)) bad.Add("nothing answered");
                done("the whole processor decides; 1 lost packet says nothing, 10 do", bad);
            });
            T("leaf proto: calculators - live streams, LTE blocks, codec delay, MSS", () =>
            {
                var bad = new List<string>(); Func<List<string[]>, string, string[]> row = (l, n) => l.FirstOrDefault(x => x[1] == n) ?? new[] { "-", n, "-", "" };
                if (Calc.StreamVideo(1080, 30, 1, "H.264") < 5e6 || Calc.StreamVideo(720, 30, 1, "H.264") < 3e6) bad.Add("under YouTube's minimum"); if (Calc.StreamVideo(1080, 60, 1, "H.264") < Calc.StreamVideo(1080, 30, 1, "H.264")) bad.Add("60 fps needs less than 30");
                same(bad, "2 Mbps up", false, Calc.Fits(2e6, 1080, 60, 1, "H.264").Contains("720")); same(bad, "6 Mbps up", true, Calc.Fits(6e6, 1080, 60, 1, "H.264").StartsWith("720p", StringComparison.Ordinal)); same(bad, "0.1 Mbps up", true, Calc.Fits(1e5, 1080, 60, 1, "H.264").StartsWith("no usual", StringComparison.Ordinal));
                Func<string, double> lte = q => { string t = row(Calc.Cellular("LTE", "20 MHz", "1x1 " + q, ""), "Peak (downlink)")[2]; double d; double.TryParse(t.Split(' ')[0], NumberStyles.Float, CultureInfo.CurrentCulture, out d); return d; };
                if (Math.Abs(lte("QPSK") - 15.84) > 0.6 || Math.Abs(lte("16QAM") - 30.576) > 0.6 || Math.Abs(lte("64QAM") - 75.4) > 0.8) bad.Add("LTE: " + lte("QPSK") + ", " + lte("16QAM") + ", " + lte("64QAM"));
                if (Calc.Cellular("NR", "35 MHz", "2x2 64QAM", "15")[0][0] == "2" || Calc.Cellular("NR", "45 MHz", "2x2 64QAM", "30")[0][0] == "2") bad.Add("NR 35 or 45 MHz refused"); if (Calc.Cellular("NR", "37 MHz", "2x2 64QAM", "30")[0][0] != "2") bad.Add("NR 37 MHz taken");
                string mss = row(Calc.Stack("tcp ipv4 ethernet", "1500", ""), "Biggest segment (MSS)")[2].Replace(",", "").Replace(".", "").Replace("\u00a0", ""); if (!mss.StartsWith("1460", StringComparison.Ordinal)) bad.Add("MSS " + mss);
                done("YouTube's own minimum is the floor; LTE peaks from 3GPP's largest blocks", bad);
            });
            T("leaf proto: what broke it - a day without an hour, Store apps, watched devices away from home", () =>
            {
                var bad = new List<string>(); var at = new DateTime(2026, 11, 10, 18, 40, 0); Func<double, string, bool, Picks.Change> c = (h, k, d) => new Picks.Change { T = d ? at.Date.AddDays(h) : at.AddHours(h), Kind = k, What = k, DayOnly = d };
                if (Picks.Suspect(new[] { c(0, "install", true) }, at) != null) bad.Add("an install of the same day was blamed"); var s = Picks.Suspect(new[] { c(0, "install", true), c(-3, "driver", false) }, at); if (s == null || s.Kind != "driver") bad.Add("the driver 3 h before isn't the suspect"); s = Picks.Suspect(new[] { c(-1, "install", true) }, at); if (s == null) bad.Add("an install the day before isn't a suspect");
                var day = new DateTime(2026, 11, 3, 9, 0, 0); Func<string[], string> kind = k => UpdateBreak.ByDay(k.Select(x => new UpdateBreak.Change { T = day, What = x, Kind = x }).ToList()).First().Kind; same(bad, "only Store apps", "app", kind(new[] { "app", "app" })); same(bad, "an app and an update", "update", kind(new[] { "app", "update" })); same(bad, "with a driver", "driver", kind(new[] { "app", "driver" }));
                if (UpdateBreak.Undo("app") == UpdateBreak.Undo("update")) bad.Add("a Store app is sent to Windows' update list");
                var w = new DevWatch.W { Mac = "02:00:5e:00:00:01" }; same(bad, "seen at home", true, DevWatch.Counts(w, true, "home")); same(bad, "quiet at home", true, DevWatch.Counts(w, false, "home")); same(bad, "this PC is elsewhere", false, DevWatch.Counts(w, false, "cafe")); same(bad, "not connected", false, DevWatch.Counts(w, false, ""));
                var kev = new List<PcSecure.Kev> { new PcSecure.Kev { Cve = "CVE-2026-0001", Vendor = "7-Zip", Product = "7-Zip", Name = "flaw", Added = day } }; Func<DateTime, WorldThreats.Flaw> f = t => WorldThreats.Flaws(kev, new List<PcSecure.App> { new PcSecure.App { Name = "7-Zip 24.01 (x64)", Publisher = "Igor Pavlov", Installed = t } }, day.AddDays(2), 7).First();
                same(bad, "install date not known", true, f(DateTime.MinValue).NoDate); same(bad, "installed before", "2 False", f(day.AddDays(-30)).State + " " + f(day.AddDays(-30)).NoDate); same(bad, "updated since", 0, f(day.AddDays(1)).State);
                done("an install with only a day is never the first suspect of that day; a device counts only on its own network", bad);
            });
        }
    }
}
