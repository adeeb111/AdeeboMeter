using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // 1.1.9 readiness, 22 Dec: the Toolbox held against servers whose fault was known beforehand (the "tools" test).
    // Every server here is this check's own, on 127.0.0.1; certificates are made in memory and never stored.
    static partial class SelfTest
    {
        // a server on 127.0.0.1 that reads what comes, then sends `answer` (null = says nothing) and closes
        static T R119Serve<T>(byte[] answer, bool readFirst, Func<int, T> ask)
        {
            var ls = new TcpListener(IPAddress.Loopback, 0); ls.Start(); bool stop = false;
            var th = new Thread(() =>
            {
                while (!stop)
                    try
                    {
                        using (var c = ls.AcceptTcpClient())
                        {
                            var s = c.GetStream(); s.ReadTimeout = 1500; var b = new byte[4096]; if (readFirst) s.Read(b, 0, b.Length);
                            if (answer != null) { s.Write(answer, 0, answer.Length); c.Client.Shutdown(SocketShutdown.Send); try { while (s.Read(b, 0, b.Length) > 0) { } } catch (IOException) { } }
                        }
                    }
                    catch (SocketException) { } catch (IOException) { } catch (InvalidOperationException) { }
            }) { IsBackground = true }; th.Start();
            try { return ask(((IPEndPoint)ls.LocalEndpoint).Port); } finally { stop = true; ls.Stop(); }
        }
        static int R119ClosedPort() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }
        static X509Certificate2 R119Cert(string cn, string san, int from, int to, bool ca, X509Certificate2 by, string aia)
        {
            var k = RSA.Create(2048);   /* the certificate keeps it */
            var q = new CertificateRequest("CN=" + cn, k, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            q.CertificateExtensions.Add(new X509BasicConstraintsExtension(ca, false, 0, true));
            if (san != "") { var b = new SubjectAlternativeNameBuilder(); foreach (var n in san.Split(',')) b.AddDnsName(n); q.CertificateExtensions.Add(b.Build()); }
            if (aia != "") { var u = Encoding.ASCII.GetBytes(aia); var d = new List<byte> { 0x30, (byte)(14 + u.Length), 0x30, (byte)(12 + u.Length), 6, 8, 0x2B, 6, 1, 5, 5, 7, 0x30, 2, 0x86, (byte)u.Length }; d.AddRange(u); q.CertificateExtensions.Add(new X509Extension("1.3.6.1.5.5.7.1.1", d.ToArray(), false)); }
            DateTimeOffset a = DateTimeOffset.UtcNow.AddDays(from), z = DateTimeOffset.UtcNow.AddDays(to);
            if (by == null) return q.CreateSelfSigned(a, z);
            var serial = new byte[8]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(serial); serial[0] &= 0x7F;
            using (var pk = by.GetRSAPrivateKey()) using (var c = q.Create(by.SubjectName, X509SignatureGenerator.CreateForRSA(pk, RSASignaturePadding.Pkcs1), a, z, serial)) return c.CopyWithPrivateKey(k);
        }
        static byte[] R119Hello(int version) { var b = new byte[] { 22, 3, 1, 0, 42, 2, 0, 0, 38, (byte)(version >> 8), (byte)version }.Concat(new byte[32]).Concat(new byte[] { 0, 0, 0x2F, 0 }).ToArray(); return b.Concat(new byte[] { 22, 3, 1, 0, 4, 14, 0, 0, 0 }).ToArray(); }
        static void R119No(string what, string text, params string[] never) { foreach (var n in never) if (text.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException(what + " says \"" + n + "\": " + text); }
        static string R119Rows(IEnumerable<string[]> r) { return string.Join(" | ", r.Select(x => string.Join(" ", x.Take(4)))); }

        static partial void R119ToolsTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            var ci = CultureInfo.InvariantCulture; const SslPolicyErrors Bad = SslPolicyErrors.RemoteCertificateChainErrors, Name = SslPolicyErrors.RemoteCertificateNameMismatch; const string Aia = "http://aia.example/ca.cer";
            T("r119 tools: a certificate's fault gets its own name - expired, early, wrong name, self-signed, private root, missing one", () =>
            {
                using (var root = R119Cert("R119 Lab Root", "", -100, 900, true, null, "")) using (var mid = R119Cert("R119 Issuing CA", "", -50, 500, true, root, ""))
                {
                    var none = new List<X509Certificate2>(); Action<string, string, X509Certificate2, List<X509Certificate2>, SslPolicyErrors> want = (what, kind, c, sent, e) =>
                    {
                        using (c) { var f = TlsWhy.Read(c, sent, e, "shop.test"); R119Same(what, kind, f.Kind); R119No(what, f.Say + " " + f.Do, "trusted root", "add it", "turn off", "switch off", "disable", "install"); if (kind == "name" && !f.Say.Contains("other.test")) throw new InvalidOperationException("the name it is for: " + f.Say); }
                    };
                    want("in date and trusted", "", R119Cert("shop.test", "shop.test", -5, 50, false, root, ""), none, SslPolicyErrors.None);
                    want("expired", "expired", R119Cert("shop.test", "shop.test", -50, -2, false, root, ""), none, Bad);
                    want("expired and the wrong name", "expired", R119Cert("shop.test", "other.test", -50, -2, false, root, ""), none, Bad | Name);
                    want("early", "notyet", R119Cert("shop.test", "shop.test", 3, 50, false, root, ""), none, Bad);
                    want("wrong name", "name", R119Cert("x", "other.test", -5, 50, false, root, ""), none, Bad | Name);
                    want("self-signed", "self", R119Cert("shop.test", "shop.test", -5, 50, false, null, ""), none, Bad);
                    want("a private root signed it", "privateroot", R119Cert("shop.test", "shop.test", -5, 50, false, root, ""), none, Bad);
                    want("a private root, sent along", "privateroot", R119Cert("shop.test", "shop.test", -5, 50, false, root, ""), new List<X509Certificate2> { root }, Bad);
                    want("a private CA without 'root' in its name", "privateroot", R119Cert("shop.test", "shop.test", -5, 50, false, mid, ""), none, Bad);
                    want("the one that signed it wasn't sent", "middle", R119Cert("shop.test", "shop.test", -5, 50, false, mid, Aia), none, Bad);
                    using (var leaf = R119Cert("shop.test", "shop.test", -5, 50, false, root, ""))
                    {
                        var rows = new List<string[]>(); CertChain.Ladder(rows, leaf, none, true); string all = R119Rows(rows);
                        R119No("the ladder for a private root", all, "forgot", "middle certificate is missing", "add it to Windows"); if (!rows.Any(r => r[1].Contains("root") && r[2].Contains("R119 Lab Root"))) throw new InvalidOperationException("the root isn't named: " + all);
                    }
                }
            });
            T("r119 tools: a handshake that never got to a certificate - old TLS, not TLS, refused, closed", () =>
            {
                Func<byte[], TlsWhy.Found> ask = a => R119Serve(a, true, p => TlsWhy.NoHandshake(IPAddress.Loopback, p, "shop.test", CertChain.ReadHello(IPAddress.Loopback, p, "shop.test", 0x0303), true));
                var old = ask(R119Hello(0x0301)); R119Same("TLS 1.0 only", "oldtls", old.Kind); R119Same("its version", "TLS 1.0", old.Ver); R119Same("TLS 1.1 only", "TLS 1.1", ask(R119Hello(0x0302)).Ver);
                R119Same("a web page on the port", "nottls", ask(Encoding.ASCII.GetBytes("HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\n\r\n")).Kind);
                R119Same("a mail server on the port", "nottls", ask(Encoding.ASCII.GetBytes("220 lab.example ESMTP ready\r\n")).Kind);
                var mute = new TcpListener(IPAddress.Loopback, 0); mute.Start(); int was = CertChain.HelloMs; CertChain.HelloMs = 900;
                try { int mp = ((IPEndPoint)mute.LocalEndpoint).Port; R119Same("a port that says nothing", "silent", TlsWhy.NoHandshake(IPAddress.Loopback, mp, "shop.test", CertChain.ReadHello(IPAddress.Loopback, mp, "shop.test", 0x0303), false).Kind); } finally { CertChain.HelloMs = was; mute.Stop(); }
                R119Same("an alert", "refused", ask(new byte[] { 21, 3, 3, 0, 2, 2, 40 }).Kind); R119Same("closed", "closed", ask(new byte[0]).Kind);
                var all = R119Serve(R119Hello(0x0301), true, p => CertChain.Https("127.0.0.1:" + p.ToString(ci), new Toolkit.Run())); if (!all[0][2].Contains("TLS 1.0") || all[0][0] != "2") throw new InvalidOperationException("HTTPS check on a TLS 1.0 server: " + all[0][2]);
            });
            T("r119 tools: a closed port is refused in every port tool, never a firewall", () =>
            {
                int p = R119ClosedPort(); string at = "127.0.0.1:" + p.ToString(ci); double ms; R119Same("the knock", "refused", Door.Try(IPAddress.Loopback, p, 100, out ms)); if (!double.IsNaN(ms)) throw new InvalidOperationException("a time for a refused port");
            });
            T("r119 tools: TCP ping, TACACS+ and every address say refused for a closed port", () =>
            {
                string at = "127.0.0.1:" + R119ClosedPort().ToString(ci); var bad = new List<string>(); object lk = new object();
                var jobs = new Dictionary<string, Func<List<string[]>>> { { "tcpping", () => Protocols.TcpPing(at, "1", new Toolkit.Run()) }, { "allips", () => MoreTools.AllIps(at, new Toolkit.Run()) }, { "https", () => CertChain.Https(at, new Toolkit.Run()) }, { "mail", () => Protocols.Mail(at) }, { "ssh", () => Protocols.Ssh(at) } };
                var th = jobs.Select(j => new Thread(() => { string s; try { s = R119Rows(j.Value()); } catch (Exception e) { s = e.Message; } if (s.IndexOf("refused", StringComparison.Ordinal) < 0 || s.IndexOf("firewall", StringComparison.OrdinalIgnoreCase) >= 0) lock (lk) bad.Add(j.Key + ": " + s); }) { IsBackground = true }).ToList();
                th.ForEach(t => t.Start()); foreach (var t in th) if (!t.Join(9000)) throw new InvalidOperationException("a port tool still waits after 9 s");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 tools: Stop ends the web check at once, whatever it is waiting for", () =>
            {
                var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); l.Start();   /* takes the connection and never answers */
                try
                {
                    var run = new Toolkit.Run(); List<string[]> got = null; string at = "http://127.0.0.1:" + ((System.Net.IPEndPoint)l.LocalEndpoint).Port.ToString(ci) + "/";
                    var th = new System.Threading.Thread(() => got = Toolkit.Http(at, "", run)) { IsBackground = true }; th.Start(); System.Threading.Thread.Sleep(500); var sw = System.Diagnostics.Stopwatch.StartNew(); run.Stop = true;
                    if (!th.Join(2500)) throw new InvalidOperationException("still running " + sw.ElapsedMilliseconds + " ms after Stop"); if (got == null || got.Count != 1 || got[0][1] != "Stopped") throw new InvalidOperationException("a stopped check says: " + (got == null ? "nothing" : R119Rows(got)));
                }
                finally { l.Stop(); }
            });
            T("r119 tools: a page that breaks off is never green", () =>
            {
                Func<string, byte[]> page = s => Encoding.ASCII.GetBytes(s); string cut = "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 5000\r\nConnection: close\r\n\r\n" + new string('x', 100), whole = "HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 100\r\nConnection: close\r\n\r\n" + new string('x', 100);
                string chunk = "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n5\r\nhello\r\n", end = "0\r\n\r\n";
                var tools = new Dictionary<string, Func<string, List<string[]>>> { { "httptime", u => Protocols.HttpTiming(u, "1", new Toolkit.Run()) }, { "http", u => Toolkit.Http(u) }, { "httpreq", u => Reach.Http(u, "GET", "", "") } };
                foreach (var t in tools) foreach (var c in new[] { Tuple.Create(cut, true), Tuple.Create(whole, false) })
                    {
                        var r = R119Serve(page(c.Item1), true, p => t.Value("http://127.0.0.1:" + p.ToString(ci) + "/")); bool said = r.Any(x => x[0] == "2" && x[2].Contains("cut short"));
                        if (said != c.Item2) throw new InvalidOperationException(t.Key + (c.Item2 ? " took a page that broke off for a whole one: " : " called a whole page cut: ") + R119Rows(r));
                    }
                foreach (var tl in new[] { "httptime", "http" }) foreach (bool w in new[] { true, false }) { var r = R119Serve(page(chunk + (w ? end : "")), true, p => tools[tl]("http://127.0.0.1:" + p.ToString(ci) + "/")); R119Same("in pieces, whole: " + w, !w, r.Any(x => x[2].Contains("cut short"))); }
            });
            T("r119 tools: TACACS+ is there only after a TACACS+ answer", () =>
            {
                Func<byte[], string> ask = a => R119Serve(a, true, p => Protocols.TacacsAsk(IPAddress.Loopback, p));
                R119Same("closes", "closed", ask(new byte[0])); R119Same("a mail server", "other", ask(Encoding.ASCII.GetBytes("220 mail ready to talk\r\n"))); R119Same("somebody else's answer", "other", ask(new byte[] { 0xC0, 1, 2, 1, 9, 9, 9, 9, 0, 0, 0, 0 }));
                var ls = new TcpListener(IPAddress.Loopback, 0); ls.Start();
                var th = new Thread(() => { try { using (var c = ls.AcceptTcpClient()) { var s = c.GetStream(); var b = new byte[64]; int n = 0; while (n < 20) { int k = s.Read(b, n, 64 - n); if (k <= 0) return; n += k; } var a = new byte[] { 0xC0, 1, 2, 1, b[4], b[5], b[6], b[7], 0, 0, 0, 6, 4, 0, 0, 0, 0, 0 }; s.Write(a, 0, a.Length); } } catch (IOException) { } catch (SocketException) { } }) { IsBackground = true }; th.Start();
                try { R119Same("a real reply", "tacacs", Protocols.TacacsAsk(IPAddress.Loopback, ((IPEndPoint)ls.LocalEndpoint).Port)); } finally { ls.Stop(); }
            });
            T("r119 tools: DNS - a stray packet is passed over, a cut answer is counted, a wrong ID is said", () =>
            {
                NeedsLocalUdp();
                Func<Func<byte[], List<byte[]>>, Func<int, Toolkit.Msg>, Toolkit.Msg> serve = (reply, ask) =>
                {
                    using (var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                    {
                        var th = new Thread(() => { try { var from = new IPEndPoint(IPAddress.Any, 0); var q = u.Receive(ref from); foreach (var a in reply(q)) u.Send(a, a.Length, from); } catch (SocketException) { } catch (ObjectDisposedException) { } }) { IsBackground = true }; th.Start();
                        return ask(((IPEndPoint)u.Client.LocalEndPoint).Port);
                    }
                };
                Func<byte[], byte, int, byte[]> ans = (q, idXor, promised) => { int e = 12; while (q[e] != 0) e += q[e] + 1; e += 5; return new byte[] { (byte)(q[0] ^ idXor), q[1], 0x81, 0x80, 0, 1, 0, (byte)promised, 0, 0, 0, 0 }.Concat(q.Skip(12).Take(e - 12)).Concat(new byte[] { 0xC0, 12, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4, 192, 0, 2, 7 }).ToArray(); };
                Func<int, Toolkit.Msg> ask1 = p => Toolkit.Query(IPAddress.Loopback, "shop.test", 1, true, p, 900);
                var m = serve(q => new List<byte[]> { ans(q, 1, 1), new byte[] { 1, 2, 3 }, ans(q, 0, 1) }, ask1); if (m == null || m.Rrs.Count != 1 || m.Rrs[0].Data != "192.0.2.7" || m.Lost != 0) throw new InvalidOperationException("the real answer after two strays wasn't read");
                m = serve(q => new List<byte[]> { ans(q, 1, 1) }, ask1); if (m != null || !Toolkit.QueryWhy.Contains("wrong ID")) throw new InvalidOperationException("a wrong ID: " + Toolkit.QueryWhy);
                m = serve(q => new List<byte[]> { q }, ask1); if (m != null || !Toolkit.QueryWhy.Contains("question back")) throw new InvalidOperationException("an echo: " + Toolkit.QueryWhy);
                m = serve(q => new List<byte[]> { ans(q, 0, 3) }, ask1); R119Same("records missing from the packet", 2, m.Lost);
            });
            T("r119 tools: a busy processor, a close race, an ignored big question and one time server are said as what they are", () =>
            {
                R119Same("half busy", 50.0, HwTools.BusyOf(50, 100)); R119Same("full", 100.0, HwTools.BusyOf(0, 100)); if (!double.IsNaN(HwTools.BusyOf(0, 0))) throw new InvalidOperationException("no time passed isn't a share");
                R119Same("5 ms behind", 0, Picks.RaceVerdict(17, 17, 12, false, 0)); R119Same("far behind", 1, Picks.RaceVerdict(90, 90, 12, false, 0)); R119Same("quick, one missed", 3, Picks.RaceVerdict(64, 14, 12, false, 1)); R119Same("mostly silent", 1, Picks.RaceVerdict(812, 12, 12, false, 16));
                var d = UdpMtu.DnsRow(540, false, 1500); R119Same("silence on port 53", "3", d[0]); R119No("silence on port 53", d[2] + d[3], "VPN", "PPPoE", "tunnel"); R119Same("full size answered", "0", UdpMtu.DnsRow(1500, false, 1500)[0]);
                R119Same("a machine's own time source", true, Protocols.RefId(4, Encoding.ASCII.GetBytes("xxxxxxxxxxxxVMTP")).StartsWith("VMTP", StringComparison.Ordinal)); R119Same("an address", "192.0.2.1", Protocols.RefId(2, new byte[12].Concat(new byte[] { 192, 0, 2, 1 }).ToArray()));
                R119Same("the server is wrong", "This server's clock", Protocols.NtpApart(3600000, true)[1]); var n = Protocols.NtpApart(-3600000, null); if (!n[2].Contains("one of the two")) throw new InvalidOperationException(n[2]);
            });
            T("r119 tools: browser extensions - an older readable folder is used, an unreadable one is counted", () =>
            {
                string d = Path.Combine(Path.GetTempPath(), "am-ext-" + Guid.NewGuid().ToString("N").Substring(0, 8)), old = Path.Combine(d, "1.0_0"), fresh = Path.Combine(d, "1.1_0");
                try
                {
                    Directory.CreateDirectory(old); File.WriteAllText(Path.Combine(old, "manifest.json"), "{\"name\":\"Reader\"}"); Directory.CreateDirectory(fresh); Directory.SetLastWriteTimeUtc(fresh, DateTime.UtcNow.AddMinutes(5));
                    string ver; var m = PcKnows.Newest(d, out ver); if (m == null || Path.GetFileName(ver) != "1.0_0") throw new InvalidOperationException("the older folder wasn't used: " + ver);
                    File.WriteAllText(Path.Combine(fresh, "manifest.json"), "{\"na"); if (PcKnows.Newest(d, out ver) == null) throw new InvalidOperationException("half a file hid the older one");
                }
                finally { try { Directory.Delete(d, true); } catch (IOException) { } }
                var rows = PcKnows.ExtRows(new List<PcKnows.Ext>(), true, 4); R119No("four unread", rows[0][2], "no extensions installed"); if (!rows.Any(r => r[1] == "Not read" && r[2].StartsWith("4 ", StringComparison.Ordinal))) throw new InvalidOperationException("four unread aren't counted: " + R119Rows(rows));
            });
            T("r119 tools: days left don't make a wrong certificate green, and a silent mail server isn't a refusal", () =>
            {
                R119Same("in order", "0", Sectors.CalRow("a.test", 69, "CA", new TlsWhy.Found())[0]); var w = Sectors.CalRow("a.test", 69, "CA", new TlsWhy.Found { Kind = "name", Say = "the certificate is for b.test" });
                if (w[0] != "2" || !w[2].Contains("b.test") || !w[2].Contains("69 days")) throw new InvalidOperationException("a wrong name: " + string.Join(" ", w));
                string quiet = R119Serve(new byte[0], false, p => R119Rows(Protocols.Mail("127.0.0.1:" + p.ToString(ci)))), no = R119Serve(Encoding.ASCII.GetBytes("554 no service here\r\n"), false, p => R119Rows(Protocols.Mail("127.0.0.1:" + p.ToString(ci))));
                if (quiet.Contains("refused at") || !quiet.Contains("No greeting")) throw new InvalidOperationException("silent: " + quiet); if (!no.Contains("refused at its greeting")) throw new InvalidOperationException("554: " + no);
                string busy = R119Serve(Encoding.ASCII.GetBytes("421 too busy\r\n"), false, p => R119Rows(Protocols.Mail("127.0.0.1:" + p.ToString(ci)))); if (!busy.Contains("Try again in a few minutes") || busy.Contains("blocked address")) throw new InvalidOperationException("421: " + busy);
            });
            T("r119 tools: a new key says what it is for, and P-384 isn't swapped for RSA", () =>
            {
                if (!CertKeys.NextStep("lab").Contains("CSR") || !CertKeys.NextStep("encrypt").Contains("public key")) throw new InvalidOperationException("the next step");
                R119Same("RSA", "", CertKeys.KindProblem("")); if (CertKeys.KindProblem("p384") == "") throw new InvalidOperationException("P-384 for a server passed");
            });
        }
    }
}
