// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        // a tiny SNMP v2c agent on this PC only: every question gets the same OIDs back, with the question's own request id
        static byte[] AgentReply(byte[] q, string[] oids)
        {
            Func<byte, byte[], byte[]> tlv = (t, v) => new[] { t }.Concat(v.Length < 128 ? new[] { (byte)v.Length } : new byte[] { 0x81, (byte)v.Length }).Concat(v).ToArray();
            Func<int, int> skip = p => (q[p + 1] & 0x80) != 0 ? 2 + (q[p + 1] & 0x7F) : 2;   /* a header's own size */
            int at = skip(0); at += 2 + q[at + 1]; var comm = q.Skip(at).Take(2 + q[at + 1]).ToArray(); at += comm.Length; at += skip(at);
            var id = q.Skip(at).Take(2 + q[at + 1]).ToArray(); var zero = new byte[] { 2, 1, 0 };
            var vbs = oids.SelectMany(o => { var p = o.Split('.').Select(z => byte.Parse(z, CultureInfo.InvariantCulture)).ToArray(); return tlv(0x30, tlv(6, new[] { (byte)(p[0] * 40 + p[1]) }.Concat(p.Skip(2)).ToArray()).Concat(new byte[] { 2, 1, 7 }).ToArray()); }).ToArray();
            return tlv(0x30, new byte[] { 2, 1, 1 }.Concat(comm).Concat(tlv(0xA2, id.Concat(zero).Concat(zero).Concat(tlv(0x30, vbs)).ToArray())).ToArray());
        }
        static List<Snmp.Vb> WalkAgent(string[] first, string[] later, int max, out string err)
        {
            using (var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            {
                var ep = (IPEndPoint)u.Client.LocalEndPoint; bool stop = false; u.Client.ReceiveTimeout = 200; int n = 0;
                var th = new Thread(() =>
                {
                    while (!stop)
                        try { var from = new IPEndPoint(IPAddress.Any, 0); var q = u.Receive(ref from); var a = AgentReply(q, n++ == 0 ? first : later); u.Send(a, a.Length, from); }
                        catch (SocketException) { } catch (ObjectDisposedException) { return; }
                }) { IsBackground = true };
                th.Start();
                try { return Snmp.Walk(ep, Snmp.Cred.Parse("public"), "1.3.6.1.2.1.2", max, new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(10) }, out err); }
                finally { stop = true; th.Join(2000); }
            }
        }
        static partial void R119ChecksBTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> done = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            T("r119 checksB: graphics card - nvidia-smi's line for the card shown, never another card's", () =>
            {
                var bad = new List<string>(); string v = "45, 120.5, 200, 1500, 2100, 7000, 7000, 30, 4, 16, 4, 16, P2, 0x0";
                string two = "39, " + v.Substring(4) + ", NVIDIA GeForce GTX 1050, 00000000:01:00.0\n61, " + v.Substring(4) + ", NVIDIA GeForce RTX 4080, 00000000:0A:00.0\n";
                two = two.Replace(", 0x0, NVIDIA", ", 0x0, 1, NVIDIA");   /* the name is the 16th field */
                Func<string, string, string> t = (o, n) => { var r = GpuNow.NvRow(o, n); return r == null ? "none" : r[0]; };
                if (t(two, "NVIDIA GeForce RTX 4080") != "61") bad.Add("two cards: " + t(two, "NVIDIA GeForce RTX 4080"));
                if (t(two, "GeForce GTX 1050") != "39") bad.Add("a name without NVIDIA in front: " + t(two, "GeForce GTX 1050"));
                if (t(two, "NVIDIA RTX A2000") != "none") bad.Add("a card that isn't listed got " + t(two, "NVIDIA RTX A2000"));
                if (t(v, "Anything") != "45") bad.Add("one card, an old driver without names: " + t(v, "Anything"));
                if (t("", "x") != "none" || t(null, "x") != "none" || t("Failed to initialize NVML", "x") != "none") bad.Add("no answer read as a card");
                done(bad);
            });
            T("r119 checksB: hardware list - a part Windows didn't answer today isn't new tomorrow", () =>
            {
                var bad = new List<string>();
                var was = new List<string[]> { new[] { "screen", "Dell U2720Q", "" }, new[] { "disk", "Samsung", "" }, new[] { "disk", "Old one", "" } }; var now = new List<string[]> { new[] { "disk", "Samsung", "" } };
                var k = HwEvents.Kept(now, was);
                if (!k.Any(r => r[1] == "Dell U2720Q")) bad.Add("the screen was forgotten");
                if (k.Any(r => r[1] == "Old one")) bad.Add("a disk that is gone was kept");
                if (k.Count != 2) bad.Add(k.Count + " rows, not 2");
                done(bad);
            });
            T("r119 checksB: storage - the biggest virtual disks are the ones kept", () =>
            {
                var bad = new List<string>(); var s = new Storage.Scan { Drive = "C:", At = DateTime.UtcNow };
                for (int i = 1; i <= 14; i++) s.Vms.Add(new Storage.OldFile { Path = "C:\\vm\\d" + i + ".vhdx", Bytes = i * 1000L });
                var b = Storage.Load(Storage.Save(s));
                if (b == null || b.Vms.Count != 10) bad.Add(b == null ? "didn't read back" : b.Vms.Count + " kept");
                else if (b.Vms.Max(x => x.Bytes) != 14000 || b.Vms.Min(x => x.Bytes) != 5000) bad.Add("kept " + b.Vms.Min(x => x.Bytes) + " to " + b.Vms.Max(x => x.Bytes));
                done(bad);
            });
            T("r119 checksB: event log - a slow log is waited for, and one that can't be read is never 'nothing there'", () =>
            {
                if (Toolkit.OnMono) return;
                var bad = new List<string>(); int wait = EvLog.NextWait; double total = EvLog.NextTotal; string e1, e2, e3;
                var all = EvLog.Recent("System", "EventID!=0", 24 * 14, 40, out e1);
                if (e1 != "" || all.Count < 5) { sb.AppendLine("      (event log: " + all.Count + " events, " + (e1 == "" ? "no error" : e1) + " - too few to compare)"); return; }
                try
                {
                    EvLog.NextWait = 1; var slow = EvLog.Recent("System", "EventID!=0", 24 * 14, 40, out e2);
                    if (e2 != "" || slow.Count != all.Count) bad.Add("short waits: " + slow.Count + " of " + all.Count + ", " + e2);
                    EvLog.NextTotal = -1; var none = EvLog.Recent("System", "EventID!=0", 24 * 14, 40, out e3);
                    if (none.Count < all.Count && e3 == "" && !none.Capped) bad.Add("out of time with " + none.Count + " of " + all.Count + " events, and not said");
                }
                finally { EvLog.NextWait = wait; EvLog.NextTotal = total; }
                done(bad);
            });
            T("r119 checksB: Wi-Fi health - an unread drop log is unknown, not zero drops", () =>
            {
                var bad = new List<string>(); Func<string, string> lv = err => { var x = WifiAdvisor.Fill(new LinkSnap { Wifi = true, DropsErr = err }, M).Health.First(h => h[0] == "Drops in the last 24 hours"); return x[1] + "/" + x[2]; };
                if (lv("Couldn't read the log (5).") != "-/3") bad.Add("unread: " + lv("Couldn't read the log (5)."));
                if (lv("") != "0/0") bad.Add("read, none: " + lv(""));
                done(bad);
            });
            T("r119 checksB: outage and threat lists - a time no date can hold is skipped, not a crash", () =>
            {
                var bad = new List<string>();
                var o = WorldOutages.Parse("{\"at\":1e300,\"countries\":{\"list\":[{\"c\":\"XX\",\"n\":\"Bad\",\"s\":1e18},{\"c\":\"CA\",\"n\":\"Canada\",\"s\":1765000000,\"m\":5,\"sc\":3}]},\"nets\":{\"list\":[]}}");
                if (o == null || o.Countries.Count != 1 || o.Countries[0].Code != "CA") bad.Add("outages: " + (o == null ? "nothing" : o.Countries.Count + " countries"));
                var t = WorldThreats.Parse("{\"at\":1e300,\"radar\":{\"target\":[],\"origin\":[]}}"); if (t == null) bad.Add("threats: nothing");
                done(bad);
            });
            T("r119 checksB: failed sign-ins - Windows' reason number, whatever the language", () =>
            {
                var bad = new List<string>();
                foreach (var c in new[] { "163842", "163851", "229396", "229377", "294929" }) if (!WinEvidence.NotSignIn(8002, "Raison de l'échec : Le réseau spécifique n'est pas disponible.", c)) bad.Add(c + " counted as a failed sign-in");
                foreach (var c in new[] { "327685", "294932", "163853", "" }) if (WinEvidence.NotSignIn(8002, "Raison de l'échec : Échec EAP explicite", c)) bad.Add("'" + c + "' left out");
                if (WinEvidence.NotSignIn(12013, "", "229377")) bad.Add("an 802.1X failure left out");
                // Windows' own manifest: 15502 profile applied, 15505 succeeded, 15514 failed
                if (WinEvidence.WiredFailed.Contains("15502") || WinEvidence.WiredFailed.Contains("15505") || !WinEvidence.WiredFailed.Contains("15514")) bad.Add("wired failures read from " + WinEvidence.WiredFailed);
                done(bad);
            });
            T("r119 checksB: SNMP walk - a device that repeats itself is said, not 'stopped at 2000 values'", () =>
            {
                NeedsLocalUdp(); var bad = new List<string>(); string e; const string b = "1.3.6.1.2.1.2.";
                var l = WalkAgent(new[] { b + "1", b + "2", b + "3" }, new[] { b + "3" }, 2000, out e);
                if (l == null || l.Count != 3 || !e.Contains("stopped moving forward")) bad.Add("repeats: " + (l == null ? "nothing" : l.Count + " values") + ", " + e);
                l = WalkAgent(new[] { b + "1", b + "2" }, new string[0], 2000, out e);
                if (l == null || l.Count != 2 || !e.Contains("empty answer")) bad.Add("empty answer: " + (l == null ? "nothing" : l.Count + " values") + ", " + e);
                l = WalkAgent(new[] { b + "1", b + "2" }, new[] { "1.3.6.1.2.1.3.1" }, 2000, out e);
                if (l == null || l.Count != 2 || e != "") bad.Add("a clean end: " + e);
                l = WalkAgent(new[] { b + "1", b + "2", b + "3" }, new[] { b + "4" }, 2, out e);
                if (l == null || l.Count != 2 || !e.Contains("stopped at 2 values")) bad.Add("the cap: " + e);
                done(bad);
            });
            T("r119 checksB: USB speed - green only when every hub was read", () =>
            {
                var bad = new List<string>(); var ok = new[] { "3", "  Port 1: Mouse", "USB 2 (480 Mb/s)", "", "w" }; var un = new[] { "3", "Controller", "not readable here", "", "u" };
                if (PcKnows.UsbRows(new List<string[]> { ok })[0][0] != "0") bad.Add("all read isn't green");
                if (PcKnows.UsbRows(new List<string[]> { ok, un })[0][0] != "3") bad.Add("one unread is still green");
                done(bad);
            });
            // gaps1 (21 Dec)
            T("r119 checksB: plan and SLA calculators - every item counts, commas or spaces; 99.999% is five nines", () =>
            {
                var bad = new List<string>(); Func<string, string> n = who => { var r = Calc.Plan("1 Gbps", "", who).FirstOrDefault(x => x[1] == "Counted"); return r == null ? "refused" : r[2]; };
                foreach (var c in new[] { new[] { "4 4k 2 gaming 3 zoom", "4 4k, 2 game, 3 call" }, new[] { "4 4k, 2 gaming, 3 zoom", "4 4k, 2 game, 3 call" }, new[] { "3x4k 2xhd", "3 4k, 2 hd" }, new[] { "2 x 4k 1 x call", "2 4k, 1 call" }, new[] { "2 hd streams, 1 call", "2 hd, 1 call" }, new[] { "2 hd streams 3 video calls", "2 hd, 3 call" }, new[] { "4k 2 calls", "1 4k, 2 call" } })
                    if (n(c[0]) != c[1]) bad.Add("\"" + c[0] + "\" counted " + n(c[0]));
                if (!Calc.Plan("1 Gbps", "", "4 4k 2 gaming 3 zoom")[0][2].StartsWith("118 Mbps needed", StringComparison.Ordinal) || Calc.Plan("100 Mbps", "", "4 4k 2 gaming 3 zoom")[0][0] != "2") bad.Add("4 4k 2 gaming 3 zoom: " + Calc.Plan("100 Mbps", "", "4 4k 2 gaming 3 zoom")[0][2]);
                foreach (var s in new[] { "99.999%", "99.999", "99.999 percent", "99.999 %" }) { var r = Calc.Sla(s); if (r.Count < 2 || !r[0][2].Contains("(5 nines)") || !r[1][2].EndsWith(" min", StringComparison.Ordinal)) bad.Add(s + ": " + r[0][2]); }
                foreach (var s in new[] { "1.2.345%", "100.500%", "-99.999%" }) if (Calc.Sla(s)[0][0] != "2") bad.Add(s + " taken: " + Calc.Sla(s)[0][2]);
                done(bad);
            });
            T("r119 checksB: Windows support dates - 26H2 and 26H1 are known, the next one isn't guessed", () =>
            {
                var bad = new List<string>(); var d = new DateTime(2026, 12, 21); Func<string, string, DateTime, string> v = (b, ed, on) => { var r = Security.VersionVerdict(b, ed, "", on)[0]; return r[0] + " " + r[2]; }; if (v("26100", "ServerDatacenter", d) != "3 Windows Server build 26100") bad.Add("Windows Server called out of support: " + v("26100", "ServerDatacenter", d));
                if (!v("26300", "Professional", d).StartsWith("0 ", StringComparison.Ordinal) || !v("26300", "Professional", d).Contains("26H2") || !v("26300", "Professional", d).Contains("2028-10-10")) bad.Add(v("26300", "Professional", d));
                if (!v("26300", "Enterprise", d).Contains("2029-10-09")) bad.Add(v("26300", "Enterprise", d));
                if (!v("28000", "Core", d).StartsWith("0 ", StringComparison.Ordinal) || !v("28000", "Core", d).Contains("26H1") || !v("28000", "Core", d).Contains("2028-03-14")) bad.Add(v("28000", "Core", d));
                if (!v("28000", "Core", new DateTime(2028, 3, 15)).StartsWith("2 ", StringComparison.Ordinal)) bad.Add("26H1 after its end: " + v("28000", "Core", new DateTime(2028, 3, 15)));
                foreach (var b in new[] { "26400", "29000" }) if (!v(b, "Professional", d).StartsWith("3 ", StringComparison.Ordinal) || !v(b, "Professional", d).Contains("newer than this release knows")) bad.Add(b + ": " + v(b, "Professional", d));
                done(bad);
            });
            T("r119 checksB: DMARC - a name under a domain is covered by the domain's record", () =>
            {
                var bad = new List<string>(); Func<string, string> n = x => string.Join(" ", Security.DmarcNames(x));
                if (n("example.com") != "example.com" || n("mail.example.com") != "mail.example.com example.com" || n("a.b.c.d.e.example.com") != "a.b.c.d.e.example.com d.e.example.com e.example.com example.com") bad.Add(n("example.com") + " / " + n("mail.example.com") + " / " + n("a.b.c.d.e.example.com"));
                if (Security.DmarcPolicy("v=DMARC1; sp=none; p=reject", false) != "reject" || Security.DmarcPolicy("v=DMARC1; sp=none; p=reject", true) != "none" || Security.DmarcPolicy("v=DMARC1; p=reject", true) != "reject" || Security.DmarcPolicy("v=DMARC1", false) != "") bad.Add("the policy read wrong");
                done(bad);
            });
            T("r119 checksB: Remote Desktop - an old server's 11-byte answer is Remote Desktop", () =>
            {
                var bad = new List<string>();
                Func<string, int, string> v = (s, cut) => { var b = new byte[64]; var h = s.Split(' ').Select(x => Convert.ToByte(x, 16)).ToArray(); h.CopyTo(b, 0); var r = MoreTools.RdpRow(b, cut < 0 ? h.Length : cut, 3389); return r[0] + " " + r[2]; };
                if (v("03 00 00 0B 06 D0 00 00 12 34 00", -1) != "3 answers (old-style, no negotiation)") bad.Add("old: " + v("03 00 00 0B 06 D0 00 00 12 34 00", -1));
                if (!v("03 00 00 13 0E D0 00 00 12 34 00 02 1F 08 00 02 00 00 00", -1).Contains("Network Level")) bad.Add("NLA");
                if (!v("03 00 00 13 0E D0 00 00 12 34 00 03 00 08 00 05 00 00 00", -1).StartsWith("1 answers, but refused", StringComparison.Ordinal)) bad.Add("refused");
                if (!v("48 54 54 50 2F 31 2E 31 20 34 30 30", -1).Contains("isn't Remote Desktop") || !v("00", 0).Contains("no Remote Desktop answer")) bad.Add("not RDP");
                done(bad);
            });
            T("r119 checksB: iperf3 sizes, late packets and the longest ping gap", () =>
            {
                var bad = new List<string>(); var o = Toolkit.ParseOpts("-l 8K -w 256K -b 50M");
                if (o.Len != 8192 || o.Window != 262144 || o.Rate != 50000000) bad.Add("-l 8K -w 256K -b 50M: " + o.Len + " / " + o.Window + " / " + o.Rate);
                long max = 0, lost = 0; foreach (long q in new long[] { 1, 2, 4, 3, 5 }) Toolkit.SeqStep(q, ref max, ref lost); if (lost != 0 || max != 5) bad.Add("one packet late: " + lost + " lost");
                max = 0; lost = 0; foreach (long q in new long[] { 1, 2, 6 }) Toolkit.SeqStep(q, ref max, ref lost); if (lost != 3) bad.Add("three missing: " + lost);
                int n; double s; double no = double.NaN;
                Toolkit.LongestGap(new List<double> { 5, no, no, no, 6, no }, new List<double> { 0, 0.2, 1.2, 2.2, 3.2, 3.4 }, 4.4, out n, out s); if (n != 3 || Math.Abs(s - 3) > 0.001) bad.Add("3 lost at a second each: " + n + ", " + s + " s");
                Toolkit.LongestGap(new List<double> { no, no }, new List<double> { 0, 1 }, 2, out n, out s); if (n != 2 || Math.Abs(s - 2) > 0.001) bad.Add("lost to the end: " + n + ", " + s + " s");
                Toolkit.LongestGap(new List<double> { 5, 6 }, new List<double> { 0, 0.2 }, 0.4, out n, out s); if (n != 0 || s != 0) bad.Add("nothing lost: " + n);
                done(bad);
            });
            T("r119 checksB: capture replay - the refused address, an Inform, rapid commit and a second sign-in", () =>
            {
                var bad = new List<string>(); string pc = "02:00:5e:10:00:01"; Func<List<string[]>, string> all = l => string.Join(" | ", l.Select(x => x[0] + " " + x[1] + "=" + x[2]));
                string nk = all(Replay.DhcpRows(Pcap.Parse(Replay.Build("dhcp-nak")), new List<string[]>())); if (!nk.Contains("the server said no to 10.20.30.40")) bad.Add("NAK: " + nk);
                Func<int, int, string, byte[]> msg = (xid, type, your) =>
                {
                    bool cli = type == 1 || type == 3 || type == 8; var b = new byte[240]; b[0] = (byte)(cli ? 1 : 2); b[1] = 1; b[2] = 6; b[7] = (byte)xid; IPAddress.Parse(your).GetAddressBytes().CopyTo(b, 16); new byte[] { 2, 0, 0x5e, 0x10, 0, 1 }.CopyTo(b, 28); b[236] = 99; b[237] = 130; b[238] = 83; b[239] = 99;
                    var m = b.Concat(new byte[] { 53, 1, (byte)type }).Concat(cli ? new byte[0] : new byte[] { 54, 4, 192, 0, 2, 1 }).Concat(new byte[] { 255 }).ToArray();
                    return Pcap.Eth("ff:ff:ff:ff:ff:ff", pc, 0x0800, Pcap.Ip4(cli ? "0.0.0.0" : "192.0.2.1", "255.255.255.255", 17, 64, Pcap.Udp(cli ? 68 : 67, cli ? 67 : 68, m)));
                };
                Func<object[][], string> play = p => { var w = new Pcap.Writer(); foreach (var x in p) w.Add((double)x[0], msg((int)x[1], (int)x[2], (string)x[3])); return all(Replay.DhcpRows(Pcap.Parse(w.Bytes()), new List<string[]>())); };
                string t = play(new[] { new object[] { 0.0, 1, 8, "0.0.0.0" }, new object[] { 0.01, 1, 5, "0.0.0.0" } }); if (t.Contains("Lease for")) bad.Add("an Inform read as a lease: " + t);
                t = play(new[] { new object[] { 0.0, 1, 1, "0.0.0.0" }, new object[] { 0.01, 1, 5, "192.0.2.50" } }); if (t.Contains("No offer") || !t.Contains("Lease for")) bad.Add("rapid commit: " + t);
                t = play(new[] { new object[] { 0.0, 1, 1, "0.0.0.0" }, new object[] { 60.0, 1, 1, "0.0.0.0" }, new object[] { 1.0, 2, 1, "0.0.0.0" }, new object[] { 0.01, 2, 2, "192.0.2.50" }, new object[] { 0.01, 2, 3, "0.0.0.0" }, new object[] { 0.01, 2, 5, "192.0.2.50" } });
                if (!t.Contains("Lease for") || System.Text.RegularExpressions.Regex.IsMatch(t, "Lease for[^|]* in 6[01]")) bad.Add("lease time counted from another try: " + t);
                Func<int, int, byte[]> eap = (code, type) => { var body = type > 0 ? new byte[] { (byte)code, 1, 0, 6, (byte)type, 0 } : new byte[] { (byte)code, 1, 0, 4 }; return Pcap.Eth("01:80:c2:00:00:03", pc, 0x888e, new byte[] { 2, 0, 0, (byte)body.Length }.Concat(body).ToArray()); };
                Func<int[][], string> sign = p => { var w = new Pcap.Writer(); foreach (var x in p) w.Add(0.1, eap(x[0], x[1])); return Replay.EapRows(Pcap.Parse(w.Bytes()), new List<string[]>()).First(x => x[1] == "Verdict")[2]; };
                t = sign(new[] { new[] { 1, 25 }, new[] { 2, 25 }, new[] { 3, 0 }, new[] { 1, 25 }, new[] { 2, 25 }, new[] { 4, 0 } }); if (!t.StartsWith("The server refused", StringComparison.Ordinal)) bad.Add("worked, then refused: " + t);
                t = sign(new[] { new[] { 1, 25 }, new[] { 2, 25 }, new[] { 4, 0 }, new[] { 1, 25 }, new[] { 2, 25 }, new[] { 3, 0 } }); if (!t.StartsWith("The sign-in worked", StringComparison.Ordinal)) bad.Add("refused, then worked: " + t);
                t = sign(new[] { new[] { 1, 25 }, new[] { 2, 3 }, new[] { 1, 13 }, new[] { 2, 13 }, new[] { 4, 0 } }); if (t.Contains("couldn't agree")) bad.Add("a method agreed after a NAK: " + t);
                t = sign(new[] { new[] { 1, 25 }, new[] { 2, 3 }, new[] { 4, 0 } }); if (!t.Contains("couldn't agree")) bad.Add("no method in common: " + t);
                done(bad);
            });
            T("r119 checksB: memory channels, screen plugs, an unread graphics card, a month not measured", () =>
            {
                var bad = new List<string>(); Func<string[], int> ch = s => HwSpecs.ChannelsOf(s.Select(x => new HwSpecs.Ram { Slot = x }).ToList());
                if (ch(new[] { "Controller0-ChannelA-DIMM0", "Controller1-ChannelA-DIMM0" }) != 2) bad.Add("two controllers: " + ch(new[] { "Controller0-ChannelA-DIMM0", "Controller1-ChannelA-DIMM0" }));
                if (ch(new[] { "Controller0-ChannelA-DIMM0", "Controller0-ChannelA-DIMM1" }) != 1 || ch(new[] { "ChannelA-DIMM1", "ChannelB-DIMM1" }) != 2) bad.Add("one controller");
                if (HwLive.ConnName(10) != "DisplayPort" || HwLive.ConnName(11) != "built in" || HwLive.ConnName(16) != "USB display adapter" || HwLive.ConnName(18) != "USB-C") bad.Add("plugs: " + HwLive.ConnName(11) + ", " + HwLive.ConnName(16) + ", " + HwLive.ConnName(18));
                var g = new GpuNow.Snap { Name = "Card", Real = true, Busy = double.NaN, DedTotalMb = 8000, DedUsedMb = 1000 }; int lv; string say = GpuNow.Blame(g, null, out lv); if (lv != 3 || say.StartsWith("Not the", StringComparison.Ordinal)) bad.Add("busy not read, blame: " + lv + " " + say);
                GpuNow.Verdict(g, out lv); if (lv != 3) bad.Add("busy not read, verdict: " + lv);
                g.Busy = 40; GpuNow.Blame(g, null, out lv); if (lv != 0) bad.Add("40% busy: " + lv);
                var mo = new DateTime(2026, 11, 1); if (OverTime.MonthRow(mo, new OverTime.Period { Days = 3, Minutes = 200 })[0] != "3") bad.Add("a month with nothing judged isn't unknown"); if (OverTime.MonthRow(mo, new OverTime.Period { Days = 3, Minutes = 200, Known = 200 })[0] != "0") bad.Add("a smooth month isn't green");
                done(bad);
            });
        }
    }
}
