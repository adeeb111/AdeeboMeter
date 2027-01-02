// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // Protocol tests engineers run every day - each one a client that asks and reads the answer. Nothing listens,
    // nothing logs in. TCP ping, HTTP timing, encrypted DNS, NTP, mail, SSH banner, SNMP, syslog, RADIUS Status-Server,
    // TACACS+, TWAMP-light, the hairpin test and IPv6 ping / trace.
    static class Protocols
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string Ms(double v) { return double.IsNaN(v) ? "-" : v.ToString(Math.Round(v, 1, MidpointRounding.AwayFromZero) < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + " ms"; }
        static bool Split(string target, int defPort, out string host, out int port) { return Lab.Split(target, defPort, out host, out port); }   /* one splitter for every tool */
        static IPAddress Addr(string host) { IPAddress a; if (IPAddress.TryParse(host, out a)) return a; try { return Resolve.Addresses(host).OrderBy(x => x.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault(); } catch { return null; } }
        static int Int(string s, int def, int lo, int hi) { int v; return int.TryParse((s ?? "").Trim(), out v) ? Math.Max(lo, Math.Min(hi, v)) : def; }

        // A TLS handshake with a deadline: a server that accepts TCP and then stalls can't hold the tool forever.
        // On timeout the socket is closed first, so the stuck handshake ends too.
        public static void Tls(SslStream ssl, string host, IDisposable sock, int ms)
        {
            var t = System.Threading.Tasks.Task.Factory.StartNew(() => ssl.AuthenticateAsClient(host));
            bool done; try { done = t.Wait(ms); } catch (AggregateException e) { throw e.InnerException ?? e; }
            if (!done) { try { sock.Dispose(); } catch { } try { t.Wait(1000); } catch { } throw new TimeoutException("the TLS handshake took more than " + ms / 1000 + " s"); }
        }

        // ---------- TCP ping
        public static List<string[]> TcpPing(string target, string countIn, Toolkit.Run run)
        {
            var rows = new List<string[]>(); string h; int p;
            if (!Split(target, 443, out h, out p)) { rows.Add(R(2, "Target", "type host:port, e.g. cloudflare.com:443", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Name", "couldn't find " + h, "", "m")); return rows; }
            int n = Int(countIn, 20, 1, 500); run.SeriesUnit = "ms"; var why = new List<string>();
            for (int i = 0; i < n && !run.Stop; i++)
            {
                var sw = Stopwatch.StartNew(); double t; string st = Door.Try(a, p, Door.Least, out t); if (st != "open") why.Add(st); run.Add(t); run.Status = string.Format(L.T("{0} / {1} connects to {2}:{3}"), (i + 1), n, a, p);
                int wait = 1000 - (int)sw.ElapsedMilliseconds; if (wait > 0 && i < n - 1) Thread.Sleep(wait);
            }
            var s = run.Copy(); var ok = s.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList(); int lost = s.Count - ok.Count;
            rows.Add(R(lost > 0 ? (lost * 10 > s.Count ? 2 : 1) : 0, a + ":" + p, ok.Count + " of " + s.Count + " connected" + (ok.Count > 0 ? " · min " + Ms(ok[0]) + " · median " + Ms(ok[ok.Count / 2]) + " · max " + Ms(ok.Last()) : "") + (why.Count > 0 ? " · " + string.Join(", ", why.GroupBy(x => x).Select(g => (why.Count == s.Count && g.Count() == s.Count ? "" : g.Count() + " ") + g.Key)) : ""), ok.Count == 0 && why.Distinct().Count() == 1 ? Door.Means(why[0]) : "A TCP handshake each time - it works where ping (ICMP) is blocked, and shows what an app actually feels.", "m"));
            return rows;
        }

        // ---------- HTTP timing, repeated (like curl -w)
        internal static int HttpReqMs = 20000;   /* the self-test shortens it */
        public static List<string[]> HttpTiming(string url, string countIn, Toolkit.Run run)
        {
            url = Toolkit.OneSlash(url);   /* "https:/x" is https://x, never the host "https" */
            var rows = new List<string[]>(); if (!(url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))) url = "https://" + url.Trim();
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u)) { rows.Add(R(2, "URL", "not a web address", "", "u")); return rows; }
            int n = Int(countIn, 5, 1, 50); run.SeriesUnit = "ms"; int failed = 0; var all = new List<double[]>(); var allBy = DateTime.UtcNow.AddMinutes(5); string firstStatus = "";
            for (int i = 0; i < n && !run.Stop; i++)
            {
                if (DateTime.UtcNow > allBy) { rows.Add(R(1, "Stopped", "after 5 minutes - " + i + " of " + n + " requests done", "", "m")); break; }   /* one deadline for the whole run */
                run.Status = string.Format(L.T("Request {0} / {1}"), (i + 1), n); var t = new double[5]; string status = "", tlsWhy = "";
                try
                {
                    var sw = Stopwatch.StartNew(); var addrs = Resolve.Strict(u.Host); t[0] = sw.Elapsed.TotalMilliseconds;
                    // every address in turn (IPv4 first), as a browser would: a dead first address (broken IPv6) isn't the site's fault
                    TcpClient conn = null; string connErr = "connect timed out";
                    foreach (var a in addrs.OrderBy(x => x.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Take(4))
                    {
                        var c = new TcpClient(a.AddressFamily);
                        try { if (c.ConnectAsync(a, u.Port).Wait(addrs.Length > 1 ? 3000 : 5000)) { conn = c; break; } } catch (AggregateException ae) { var se2 = ae.InnerException as SocketException; connErr = se2 != null ? Toolkit.SockWords(se2.SocketErrorCode) : (ae.InnerException ?? ae).Message; } catch (SocketException se) { connErr = Toolkit.SockWords(se.SocketErrorCode); }   /* L-16: a synchronous throw closes the socket too */
                        c.Close();
                    }
                    if (conn == null) throw new TimeoutException(connErr);
                    using (var tc = conn)
                    {
                        t[1] = sw.Elapsed.TotalMilliseconds; Stream st = tc.GetStream(); st.ReadTimeout = 8000;
                        if (u.Scheme == "https") { var ssl = new SslStream(st, false, (o1, c1, ch1, e1) => { tlsWhy = TlsWhy.Of(c1, ch1, e1, u.IdnHost).Say; return e1 == SslPolicyErrors.None; }); Tls(ssl, u.IdnHost.Trim('[', ']'), tc, 8000); st = ssl; }   /* SNI: the DNS form of the name, no IPv6 brackets */
                        t[2] = sw.Elapsed.TotalMilliseconds;
                        var req = Encoding.ASCII.GetBytes("GET " + u.PathAndQuery + " HTTP/1.1\r\nHost: " + (u.HostNameType == UriHostNameType.IPv6 ? "[" + u.IdnHost.Trim('[', ']') + "]" : u.IdnHost) + (u.IsDefaultPort ? "" : ":" + u.Port.ToString(CultureInfo.InvariantCulture)) + "\r\nUser-Agent: AdeeboMeter/" + Program.Version + "\r\nAccept: */*\r\nConnection: close\r\n\r\n");
                        using (var cut = new Toolkit.Cutoff(tc, HttpReqMs, run))   /* breakB 10: one deadline over header and body, and Stop, whatever read it is in */
                        try
                        {
                        st.Write(req, 0, req.Length);
                        var buf = new byte[16384]; int r = st.Read(buf, 0, buf.Length); t[3] = sw.Elapsed.TotalMilliseconds;
                        long total = r; int head = r;   /* carry-over (round-2 L122): the status line can come in pieces - keep reading until its end */
                        var top = new MemoryStream(); long bodyAt = -1, said = -1; bool chunked = false; var tail = new List<byte>();   /* 22 Dec: how long the server said the page is, and whether that much came */
                        Action<int, int> note = (from, len) =>
                        {
                            if (len <= 0) return;
                            for (int q = from + Math.Max(0, len - 7); q < from + len; q++) tail.Add(buf[q]); if (tail.Count > 7) tail.RemoveRange(0, tail.Count - 7);
                            if (bodyAt >= 0 || top.Length > 65536) return;
                            top.Write(buf, from, len); string hs = Encoding.ASCII.GetString(top.ToArray()); int e2 = hs.IndexOf("\r\n\r\n", StringComparison.Ordinal); if (e2 < 0) return;
                            bodyAt = e2 + 4; string hd = hs.Substring(0, e2); chunked = Regex.IsMatch(hd, @"(?im)^transfer-encoding:.*chunked") && !Regex.IsMatch(hd, @"(?im)^trailer:");
                            var cl = Regex.Match(hd, @"(?im)^content-length:\s*(\d{1,15})\s*$"); if (cl.Success && !chunked && !Regex.IsMatch(hd, @"^HTTP/\S+ (1\d\d|204|304)")) said = long.Parse(cl.Groups[1].Value, CultureInfo.InvariantCulture);
                        };
                        while (r > 0 && head < 64 && Array.IndexOf(buf, (byte)'\n', 0, head) < 0) { r = st.Read(buf, head, buf.Length - head); head += r; total += r; }
                        note(0, head);
                        if (head == 0) throw new IOException("the server closed the connection without an answer");   /* gaps4: no bytes at all counted as a good request */
                        status = head > 12 ? Encoding.ASCII.GetString(buf, 0, Math.Min(head, 40)).Split('\r', '\n')[0] : "";   /* 20 Dec: a bare \n ends the line too */ 
                        try { while (r > 0 && total < 4 << 20 && !cut.Hit && !(said >= 0 && total - bodyAt >= said)) { r = st.Read(buf, 0, buf.Length); total += r; note(0, r); } }   /* 4 MB or the deadline, whichever first */
                        catch (Exception e) { if (!cut.Hit || run.Stop || !(e is IOException || e is ObjectDisposedException || e is InvalidOperationException)) throw; }   /* a big or slow body cut at the deadline still timed what came */
                        if (run.Stop) throw new OperationCanceledException("stopped");
                        if (r <= 0 && !cut.Hit && said >= 0 && total - bodyAt < said) throw new IOException("cut short: " + (total - bodyAt).ToString("N0", CultureInfo.CurrentCulture) + " of " + said.ToString("N0", CultureInfo.CurrentCulture) + " bytes arrived");
                        if (r <= 0 && !cut.Hit && chunked && !(tail.Count >= 5 && Encoding.ASCII.GetString(tail.ToArray()).EndsWith("0\r\n\r\n", StringComparison.Ordinal))) throw new IOException("cut short: the page's end never arrived");
                        t[4] = sw.Elapsed.TotalMilliseconds; if (!cut.Hit) st.Dispose();
                        }
                        catch (Exception e) { if (e is OutOfMemoryException || !cut.Hit) throw; throw new TimeoutException("the answer didn't arrive in " + (HttpReqMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " s"); }
                    }
                    all.Add(t); run.Add(t[4]);
                }
                catch (Exception e) { if (run.Stop) { rows.Add(R(3, "Stopped", "by you - " + all.Count + " of " + n + " requests done", "", "m")); break; } run.Add(double.NaN); failed++; rows.Add(R(2, "Request " + (i + 1), tlsWhy != "" ? "not trusted: " + tlsWhy : Draw.Trunc(e.Message, 90), "", "m")); }
                bool firstOne = firstStatus == "";   /* gaps4: the first one that answered - with request 1 failed, a later error never reached the headline */
                if (status != "" && (firstOne || status != firstStatus)) rows.Add(R(status.Contains(" 2") || status.Contains(" 3") ? 0 : 1, i == 0 ? "Answer" : "Answer (request " + (i + 1) + ")", status, firstOne ? "" : "This one answered differently from the first.", "m"));   /* bug-hunt L-218: a later different answer is shown too */
                if (firstOne) firstStatus = status;
            }
            if (all.Count > 0)
            {
                Func<int, string> col = k => { var v = all.Select(x => k == 0 ? x[0] : x[k] - x[k - 1]).OrderBy(x => x).ToList(); return "min " + Ms(v[0]) + " · median " + Ms(Journey.Median(v)) + " · max " + Ms(v.Last()); };
                rows.Add(R(3, "Name (DNS)", col(0), "", "m")); rows.Add(R(3, "Connect (TCP)", col(1), "", "m")); if (u.Scheme == "https") rows.Add(R(3, "Lock (TLS)", col(2), "", "m"));   /* plain http has no lock to time */
                rows.Add(R(3, "First byte (server thinking)", col(3), "", "m")); rows.Add(R(3, "Download the rest", col(4), "", "m"));
                var tot = all.Select(x => x[4]).OrderBy(x => x).ToList();
                /* 19 Dec (T123-3): a fast error page isn't a healthy site - the headline is amber when the answer was an error */
                bool errStatus = firstStatus != "" && !(firstStatus.Contains(" 2") || firstStatus.Contains(" 3"));
                rows.Insert(0, R(failed * 2 >= all.Count + failed ? 2 : failed > 0 || Journey.Median(tot) > 1500 || errStatus ? 1 : 0, "Total", (failed > 0 ? failed + " of " + (all.Count + failed) + " requests failed · " : "") + "median " + Ms(Journey.Median(tot)) + " over " + all.Count + (failed > 0 ? " that answered" : " requests") + (errStatus ? " - but the site answered " + firstStatus.Trim() : ""), "Each step's spread tells you where it varies: name (DNS cache), connect (distance / loss), lock, first byte (the server), the rest (bandwidth).", "m"));
            }
            return rows;
        }

        // ---------- encrypted DNS: DNS-over-HTTPS and DNS-over-TLS
        public static List<string[]> EncryptedDns()
        {
            var rows = new List<string[]>();
            foreach (var doh in new[] { "https://cloudflare-dns.com/dns-query?name=example.com&type=A", "https://dns.google/resolve?name=example.com&type=A" })
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(doh); req.Accept = "application/dns-json"; req.Timeout = 6000; req.ReadWriteTimeout = 6000; req.UserAgent = "AdeeboMeter"; req.Proxy = HttpSmall.Proxy();
                    using (var resp = req.GetResponse()) using (var rs = resp.GetResponseStream())
                    {
                        // 16 KB and 8 s at most: an intercepting proxy can't feed it a huge or endless page
                        var ms = new MemoryStream(); var bb = new byte[4096]; int got;
                        while (ms.Length < 16384 && sw.ElapsedMilliseconds < 8000 && (got = rs.Read(bb, 0, bb.Length)) > 0) ms.Write(bb, 0, got);
                        var j = Encoding.UTF8.GetString(ms.ToArray()); bool ok = System.Text.RegularExpressions.Regex.IsMatch(j, @"^\s*\{\s*""Status""\s*:\s*0\s*,") && j.Contains("\"Answer\"");   /* bug-hunt ML-10: a JSON DNS answer, status 0 first, with answers */ rows.Add(R(ok ? 0 : 1, "DNS over HTTPS · " + new Uri(doh).Host, ok ? "works - " + sw.ElapsedMilliseconds + " ms" : "answered, but not with a name", "", "m")); }
                }
                catch (Exception e) { rows.Add(R(1, "DNS over HTTPS · " + new Uri(doh).Host, "blocked or failed (" + Draw.Trunc(e.Message, 50) + ")", "Company networks often block encrypted DNS so their filters keep working.", "m")); }
            }
            var a = IPAddress.Parse("1.1.1.1"); var s2 = Stopwatch.StartNew();
            try
            {
                using (var tc = Toolkit.Open(a, 853, 4000))
                {
                    if (tc == null) throw new TimeoutException("TCP 853 doesn't answer");
                    using (var ssl = new SslStream(tc.GetStream(), false))
                    {
                        ssl.ReadTimeout = 4000; Tls(ssl, "cloudflare-dns.com", tc, 6000);
                        using (new Toolkit.Cutoff(tc, 8000, null))   /* 8 s for the answer, dripped or not */
                        {
                        var q = new List<byte> { 0xAB, 0xCD, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 7 }; q.AddRange(Encoding.ASCII.GetBytes("example")); q.Add(3); q.AddRange(Encoding.ASCII.GetBytes("com")); q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
                        var msg = new[] { (byte)(q.Count >> 8), (byte)q.Count }.Concat(q).ToArray(); ssl.Write(msg, 0, msg.Length);
                        // bug-hunt ML-10: the whole answer - our ID back, marked as a reply, no error, at least one answer
                        var lb = new byte[2]; int got = 0, g0; while (got < 2 && (g0 = ssl.Read(lb, got, 2 - got)) > 0) got += g0;
                        if (got == 2)
                        {
                            int len = lb[0] << 8 | lb[1]; var ans = new byte[Math.Min(len, 4096)]; int have = 0; while (have < ans.Length && (g0 = ssl.Read(ans, have, ans.Length - have)) > 0) have += g0;
                            if (!(have >= 12 && have == ans.Length && ans[0] == 0xAB && ans[1] == 0xCD && (ans[2] & 0x80) != 0 && (ans[3] & 0x0F) == 0 && (ans[6] << 8 | ans[7]) > 0)) got = 0;
                        }
                        rows.Add(R(got == 2 ? 0 : 1, "DNS over TLS · 1.1.1.1:853", got == 2 ? "works - " + s2.ElapsedMilliseconds + " ms" : "connected, no proper DNS answer", "", "m"));
                        }
                    }
                }
            }
            catch (Exception e) { rows.Add(R(1, "DNS over TLS · 1.1.1.1:853", "blocked or failed (" + Draw.Trunc(e.Message, 50) + ")", "", "m")); }
            return rows;
        }

        // ---------- NTP (SNTP v4 client)
        public static List<string[]> Ntp(string server)
        {
            var rows = new List<string[]>(); string h; int p; if (!Split(string.IsNullOrWhiteSpace(server) ? "time.windows.com" : server, 123, out h, out p)) { rows.Add(R(2, "Server", "type an NTP server", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Name", "couldn't find " + h, "", "m")); return rows; }
            try
            {
                using (var u = new UdpClient(a.AddressFamily))
                {
                    u.Client.ReceiveTimeout = 3000; u.Connect(a, p);   /* connected: replies from anyone else are dropped by Windows */
                    var q = new byte[48]; q[0] = 0x23;   /* LI 0, version 4, client */
                    var t1 = DateTime.UtcNow; WriteNtp(q, 40, t1); u.Send(q, 48);
                    var from = Toolkit.AnyEp(u); var r = u.Receive(ref from); var t4 = DateTime.UtcNow;
                    if (r.Length < 48) throw new InvalidOperationException("short answer");
                    bool same = true; for (int i = 0; i < 8; i++) if (r[24 + i] != q[40 + i]) same = false;
                    if (!same || (r[0] & 7) != 4) throw new InvalidOperationException("the answer isn't a reply to this question");
                    if (r[1] == 0) { rows.Add(R(2, h, "refused - 'kiss of death' (" + Encoding.ASCII.GetString(r, 12, 4).TrimEnd('\0') + ")", "The server tells you to stop asking - usually rate limiting. Try another server.", "m")); return rows; }
                    if ((r[0] >> 6) == 3) { rows.Add(R(2, h, "answers, but says its own clock isn't synchronised (alarm)", "Don't trust this server's time.", "m")); return rows; }
                    int stratum = r[1];
                    bool zero32 = true, zero40 = true; for (int i = 0; i < 8; i++) { if (r[32 + i] != 0) zero32 = false; if (r[40 + i] != 0) zero40 = false; }
                    if (zero32 || zero40) { rows.Add(R(2, h, "answered without a time in it (empty timestamps)", "RFC 4330: a reply with no receive or transmit time is thrown away - this server's time can't be used.", "m")); return rows; }
                    var t2 = ReadNtp(r, 32); var t3 = ReadNtp(r, 40);
                    double offset = ((t2 - t1).TotalMilliseconds + (t3 - t4).TotalMilliseconds) / 2, delay = (t4 - t1).TotalMilliseconds - (t3 - t2).TotalMilliseconds;
                    string refid = RefId(stratum, r);
                    if (delay < 0 && delay >= -20 && t3 >= t2) delay = 0;   /* 1 Jan 2027: a server on the same network answers faster than this PC's clock ticks (about 16 ms), so the sum can come out just under 0 */
                if (delay < 0 || delay > 10000 || t3 < t2) { rows.Add(R(2, h, "answered with timestamps that don't add up (delay " + Ms(delay) + ")", "This server's time can't be used.", "m")); return rows; }
                    rows.Add(R(stratum > 15 ? 2 : 0, h, "answers · stratum " + stratum + (stratum == 1 ? " (has its own clock: " + refid + ")" : " (gets time from " + refid + ")") + " · round trip " + Ms(delay), stratum > 15 ? "Stratum 16 means the server has no working time source of its own." : "", "m"));   /* L-14: stratum 0 is handled above as the kiss of death */
                    bool? right = null;
                    if (Math.Abs(offset) > 5000 && !Policy.NoOnline && Cfg.Portal) { var ck = WhyFails.Clock(); if (ck.Count > 0 && ck[0][1] == "Your clock") right = ck[0][2].StartsWith("right", StringComparison.Ordinal); }   /* 22 Dec: one server alone can't say whose clock is wrong */
                    if (Math.Abs(offset) > 5000 && right != false) rows.Add(NtpApart(offset, right));
                    else rows.Add(R(Math.Abs(offset) > 5000 ? 2 : Math.Abs(offset) > 2000 ? 1 : 0, "Your clock vs this server (an estimate from one server)", (offset >= 0 ? "behind by " : "ahead by ") + Span(Math.Abs(offset)), Math.Abs(offset) > 2000 ? "Windows Settings › Time & language › Date & time › Sync now. More than 5 minutes breaks sign-in and certificates." : "", "m"));
                }
            }
            catch (InvalidOperationException e) { rows.Add(R(2, h + ":" + p, "answered, but not as a time server should (" + Draw.Trunc(e.Message, 60) + ")", "Another service uses this port, or something on the way changes the answers.", "m")); }
            catch (SocketException e) { bool shut = e.SocketErrorCode == SocketError.ConnectionReset; rows.Add(R(2, h + ":" + p, shut ? "refused - nothing answers on UDP " + p + " there" : Toolkit.SockWords(e.SocketErrorCode), shut ? "The computer is there, but it isn't a time server." : "UDP 123 may be blocked on this network - company networks often allow only their own time servers.", "m")); }
            catch (Exception e) { rows.Add(R(2, h + ":" + p, "no answer (" + Draw.Trunc(e.Message, 50) + ")", "UDP 123 may be blocked on this network - company networks often allow only their own time servers.", "m")); }
            return rows;
        }
        internal static string[] NtpApart(double offset, bool? pcRight)
        {
            return pcRight == true ? R(2, "This server's clock", "wrong by " + Span(Math.Abs(offset)) + (offset > 0 ? " (it runs ahead)" : " (it runs behind)"), "This PC's clock agrees with another time source, so it's the server. Don't set a clock from it.", "m")
                : R(1, "Your clock vs this server", Span(Math.Abs(offset)) + " apart - one of the two is wrong", "One server alone can't say which. Run it again with another one, e.g. time.windows.com.", "m");
        }
        // a clock difference in the unit that reads best: ms, s, min, h or days
        static string Span(double ms)
        {
            var c = CultureInfo.CurrentCulture;
            if (ms < 2000) return Ms(ms); if (ms < 120000) return (ms / 1000).ToString("0.#", c) + " s"; if (ms < 7200000) return (ms / 60000).ToString("0", c) + " min";
            if (ms < 172800000) return (ms / 3600000).ToString("0.#", c) + " h"; return (ms / 86400000).ToString("0", c) + " days";
        }
        static void WriteNtp(byte[] b, int o, DateTime t) { double s = (t - new DateTime(1900, 1, 1)).TotalSeconds; long whole = (long)Math.Floor(s); uint sec = (uint)(whole & 0xFFFFFFFFL), frac = (uint)((s - whole) * 4294967296.0); b[o] = (byte)(sec >> 24); b[o + 1] = (byte)(sec >> 16); b[o + 2] = (byte)(sec >> 8); b[o + 3] = (byte)sec; b[o + 4] = (byte)(frac >> 24); b[o + 5] = (byte)(frac >> 16); b[o + 6] = (byte)(frac >> 8); b[o + 7] = (byte)frac; }
        static DateTime ReadNtp(byte[] b, int o) { uint sec = (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]); uint frac = (uint)(b[o + 4] << 24 | b[o + 5] << 16 | b[o + 6] << 8 | b[o + 7]); return new DateTime(1900, 1, 1).AddSeconds((sec >= 0x80000000u ? sec : sec + 4294967296.0) + frac / 4294967296.0); }   /* RFC 4330 3: top bit clear = era 1 (from Feb 2036) */

        // ---------- mail: greeting, capabilities, STARTTLS / TLS certificate (no login)
        // A mail server's lines, read with limits: 1 KB a line at most, one deadline for the whole check, and Stop honoured -
        // a server that never ends a line, sends endless "250-" lines or drips a byte at a time can't eat memory or hang the tool
        sealed class Lines
        {
            public Stream S; readonly DateTime until; readonly Toolkit.Run run; readonly byte[] one = new byte[1];
            public Lines(Stream s, int seconds, Toolkit.Run r) { S = s; until = DateTime.UtcNow.AddSeconds(seconds); run = r; }
            public string Next()
            {
                var sb = new StringBuilder();
                while (true)
                {
                    if (DateTime.UtcNow > until) throw new TimeoutException("the server took too long (20 s for the whole check)");
                    if (run != null && run.Stop) throw new OperationCanceledException("stopped");
                    int n = S.Read(one, 0, 1); if (n <= 0) return sb.Length > 0 ? sb.ToString() : null;
                    char c = (char)one[0]; if (c == '\n') return sb.ToString().TrimEnd('\r');
                    if (sb.Length < 1024) sb.Append(c);   /* a longer line is cut, never kept growing */
                }
            }
        }
        public static List<string[]> Mail(string target) { return Mail(target, null); }
        public static List<string[]> Mail(string target, Toolkit.Run run)
        {
            var rows = new List<string[]>(); string h; int p; if (!Split(target, 587, out h, out p)) { rows.Add(R(2, "Server", "type host or host:port, e.g. smtp.office365.com:587", "", "u")); return rows; }
            bool implicitTls = p == 465 || p == 993 || p == 995; string kind = p == 143 || p == 993 ? "IMAP" : p == 110 || p == 995 ? "POP" : "SMTP";
            X509Certificate2 cert = null; var bad = new TlsWhy.Found();   /* out here: an untrusted certificate is still shown when the handshake stops */
            try
            {
                var sw = Stopwatch.StartNew();   /* from before the connect, as it always was */
                using (var tc = Toolkit.Open(h, p, 6000))
                {
                    if (tc == null) throw new TimeoutException(Toolkit.OpenWhy != "" ? Toolkit.OpenWhy : "no answer on port " + p);
                    Stream st = tc.GetStream(); st.ReadTimeout = 8000;
                    using (new Toolkit.Cutoff(tc, 40000, run))   /* over all of it, inside TLS too; Stop ends a read that waits */
                    {
                    if (implicitTls) { var ssl = new SslStream(st, false, (s, c, ch, e) => { if (c != null) cert = new X509Certificate2(c); bad = TlsWhy.Of(c, ch, e, h); return e == SslPolicyErrors.None; }); Tls(ssl, h, tc, 8000); st = ssl; }
                    var rd = new Lines(st, 20, run); var wr = new StreamWriter(st, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
                    string banner; try { banner = rd.Next() ?? ""; } catch (IOException e) { var se = e.InnerException as SocketException; if (se == null || se.SocketErrorCode != SocketError.TimedOut) throw; rows.Add(R(2, h + ":" + p, "the port is open, but no mail greeting came in 8 s", "A mail server speaks first. The service behind the port is hung or slow on purpose, or it isn't a mail server.", "m")); return rows; }
                    /* 1 Jan 2027: a greeting can be several lines ("220-..." and then "220 ...", RFC 5321 4.2) - all of it is read before asking */
                    if (kind == "SMTP") { string more = banner; for (int gi = 0; gi < 50 && more.Length > 3 && more[3] == '-'; gi++) { more = rd.Next(); if (more == null) break; } }
                    rows.Add(R(banner.StartsWith("220", StringComparison.Ordinal) || banner.StartsWith("* OK", StringComparison.Ordinal) || banner.StartsWith("+OK", StringComparison.Ordinal) ? 0 : 1, kind + " greeting (" + sw.ElapsedMilliseconds + " ms)", banner == "" ? "the server closed the connection without a word" : Draw.Trunc(banner, 140), "", "m"));
                    /* 19 Dec (T123-4): a server that refused at its greeting (554, a tarpit, a block) isn't asked anything more - the refusal is the answer */
                    if (kind == "SMTP" && !banner.StartsWith("220", StringComparison.Ordinal)) { if (banner == "") rows.Add(R(2, "No greeting", "connected, then closed before any greeting", "A server that turns this PC away says so with a 554. Silence means the service behind the port is down, busy, or it isn't a mail server.", "m")); else rows.Add(R(2, "Refused", "the server refused at its greeting - nothing more was asked", banner.StartsWith("421", StringComparison.Ordinal) ? "421 means not now: the server is busy or limits how often you connect. Try again in a few minutes." : "A 554 (or any non-220) greeting means no mail service for this PC: blocked address, wrong server, or a tarpit.", "m")); }
                    else if (kind == "SMTP")
                    {
                        wr.WriteLine("EHLO adeebometer.local"); var caps = new List<string>(); string l; while ((l = rd.Next()) != null && caps.Count < 50) { caps.Add(l.Length > 4 ? l.Substring(4) : l); if (l.Length < 4 || l[3] != '-') break; }
                        rows.Add(R(3, "Offers", string.Join(" · ", caps.Skip(1).Take(12)), "", "m"));
                        bool starttls = caps.Any(c => c.StartsWith("STARTTLS", StringComparison.OrdinalIgnoreCase));
                        if (!implicitTls) rows.Add(R(starttls ? 0 : 1, "STARTTLS", starttls ? "offered" : "not offered - mail to this server would travel unencrypted", "", "m"));
                        if (starttls && !implicitTls)
                        {
                            wr.WriteLine("STARTTLS"); string ok = rd.Next() ?? "";
                            if (!ok.StartsWith("220", StringComparison.Ordinal)) rows.Add(R(2, "STARTTLS", "offered, but refused when asked: " + Draw.Trunc(ok, 80), "The server says it can encrypt, then won't - mail to it would go unencrypted or bounce.", "m"));   /* bug-hunt L-219 */
                            if (ok.StartsWith("220", StringComparison.Ordinal)) { var ssl = new SslStream(tc.GetStream(), false, (s, c, ch, e) => { if (c != null) cert = new X509Certificate2(c); bad = TlsWhy.Of(c, ch, e, h); return e == SslPolicyErrors.None; }); Tls(ssl, h, tc, 8000); var w2 = new StreamWriter(ssl, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true }; w2.WriteLine("QUIT"); }
                        }
                        else wr.WriteLine("QUIT");
                    }
                    else if (kind == "IMAP") { wr.WriteLine("a1 CAPABILITY"); string l = ""; for (int li = 0; li < 12; li++) { string x = rd.Next(); if (x == null || x.StartsWith("a1 ", StringComparison.Ordinal)) break; l += (l == "" ? "" : " ") + x.Replace("* CAPABILITY ", ""); }   /* L-13: every line up to the tagged answer */ rows.Add(R(3, "Offers", Draw.Trunc(l, 160), "", "m")); wr.WriteLine("a2 LOGOUT"); }
                    else { wr.WriteLine("CAPA"); var caps = new List<string>(); string l; while ((l = rd.Next()) != null && l != "." && caps.Count < 20) caps.Add(l); rows.Add(R(3, "Offers", string.Join(" · ", caps.Skip(1)), "", "m")); wr.WriteLine("QUIT"); }
                    if (cert != null) using (var cc = cert) { cert = null; double days = (cc.NotAfter - DateTime.Now).TotalDays; rows.Add(R(days < 0 ? 2 : Limits.CertLv(cc.NotBefore, cc.NotAfter, DateTime.Now), "Certificate", cc.GetNameInfo(X509NameType.SimpleName, false) + " · expires " + cc.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture), "", "m")); }
                    }
                }
            }
            catch (Exception e) { if (e is AggregateException && e.InnerException != null) e = e.InnerException; if (cert != null) using (cert) rows.Add(R(2, "Certificate (not trusted)", cert.GetNameInfo(X509NameType.SimpleName, false) + " · from " + cert.GetNameInfo(X509NameType.SimpleName, true) + " · until " + cert.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture), "", "m")); rows.Add(R(2, h + ":" + p, bad.Bad ? "the lock can't be trusted: " + bad.Say : Draw.Trunc(e.Message, 100), bad.Bad ? bad.Do : p == 25 ? "Home providers usually block outgoing port 25 - use 587." : "", "m")); }
            return rows;
        }

        // ---------- SSH banner (no login)
        internal static int BannerMs = 12000;   /* from the connect: a banner dripped a byte at a time had 256 x 2 s */
        internal static string RefId(int stratum, byte[] r)   /* 22 Dec: 86.77.84.80 is no address but the letters VMTP - time.windows.com runs in a virtual machine and says so */
        {
            string word = Encoding.ASCII.GetString(r, 12, 4).TrimEnd('\0'); if (stratum <= 1) return word;
            return word == "VMTP" ? "VMTP: the computer its virtual machine runs on" : new IPAddress(new[] { r[12], r[13], r[14], r[15] }).ToString();
        }
        public static List<string[]> Ssh(string target)
        {
            var rows = new List<string[]>(); string h; int p; if (!Split(target, 22, out h, out p)) { rows.Add(R(2, "Server", "type host or host:port", "", "u")); return rows; }
            try
            {
                var sw = Stopwatch.StartNew();   /* from before the connect, as it always was */
                using (var tc = Toolkit.Open(h, p, 5000))
                {
                    if (tc == null) throw new TimeoutException(Toolkit.OpenWhy != "" ? Toolkit.OpenWhy : "no answer on port " + p);
                    var st = tc.GetStream(); st.ReadTimeout = 5000; var buf = new byte[256]; int n = 0, got;
                    n = st.Read(buf, 0, buf.Length); st.ReadTimeout = 2000;
                    try { while (n > 0 && n < buf.Length && sw.ElapsedMilliseconds < BannerMs && Array.IndexOf(buf, (byte)'\n', 0, n) < 0 && (got = st.Read(buf, n, buf.Length - n)) > 0) n += got; } catch (IOException) { }   /* the rest of a banner that came in pieces   // the banner may arrive in pieces */
                    string b = Encoding.ASCII.GetString(buf, 0, Math.Max(0, n)).Split('\r', '\n')[0]; string old = SshAge(b);
                    rows.Add(R(b.StartsWith("SSH-1.99", StringComparison.Ordinal) ? 1 : b.StartsWith("SSH-1", StringComparison.Ordinal) ? 2 : b.StartsWith("SSH-", StringComparison.Ordinal) ? 0 : 1, h + ":" + p + " (" + sw.ElapsedMilliseconds + " ms)", b.StartsWith("SSH-", StringComparison.Ordinal) ? b : "connected, but it isn't SSH: " + Draw.Trunc(b, 80), b.StartsWith("SSH-1", StringComparison.Ordinal) ? "SSH version 1 is broken and should be off." : "", "m"));
                    if (old != null) rows.Add(R(1, "Version", old, "Distributions often patch without changing the number (the banner then carries their own tag, e.g. 'Ubuntu-3ubuntu13.4') - check the server's package updates before worrying.", "m"));
                }
            }
            catch (IOException e) { var se = e.InnerException as SocketException; bool quiet = se != null && se.SocketErrorCode == SocketError.TimedOut; rows.Add(R(2, h + ":" + p, quiet ? "the port is open, but no SSH greeting came in 5 s" : Draw.Trunc(e.Message, 90), quiet ? "An SSH server speaks first. The service behind the port is hung, or it isn't SSH." : "", "m")); }
            catch (Exception e) { rows.Add(R(2, h + ":" + p, Draw.Trunc(e.Message, 90), "", "m")); }
            return rows;
        }
        // bug-hunt ML-9: what the banner's own version number says - only OpenSSH, whose public advisories map cleanly to versions
        internal static string SshAge(string banner)
        {
            /* hunters17: the 2023-25 flaws too, and the patch level (9.9p2 fixes what 9.9p1 has) */
            var m = System.Text.RegularExpressions.Regex.Match(banner ?? "", @"OpenSSH_(\d{1,4})\.(\d{1,4})(?:p(\d{1,4}))?");   /* 20 Dec: bounded - an 11-digit version threw */ if (!m.Success) return null;
            int v = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * 100 + int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            int pl = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            string ver = "OpenSSH " + m.Groups[1].Value + "." + m.Groups[2].Value + (m.Groups[3].Success ? "p" + pl : "");
            var f = new List<string>();
            if (v >= 805 && v < 908) f.Add("the 2024 'regreSSHion' flaw (CVE-2024-6387, fixed in 9.8)");
            if (v < 906) f.Add("Terrapin (CVE-2023-48795, fixed in 9.6)");
            if (v < 909 || (v == 909 && pl < 2)) f.Add("the 2025 pair CVE-2025-26465 / -26466 (fixed in 9.9p2)");
            if (v < 704) f.Add("many years of other published flaws");
            /* 1 Jan 2027: Ubuntu, Debian and others put the fixes into the version they ship and keep its number - only their own part says so */
            var own = System.Text.RegularExpressions.Regex.Match(banner, @"OpenSSH_\S+\s+((?:Ubuntu|Debian|Raspbian|FreeBSD)\S{0,40})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return f.Count == 0 ? null : ver + " - in the range of " + string.Join("; ", f) + (own.Success ? " - unless the fixes were put in by its maker (" + own.Groups[1].Value + "), which keeps the old number" : "");
        }

        // ---------- SNMP v2c GET (system group)
        static readonly string[][] SysOids = { new[] { "1.3.6.1.2.1.1.5.0", "Name" }, new[] { "1.3.6.1.2.1.1.1.0", "Description" }, new[] { "1.3.6.1.2.1.1.3.0", "Up for" }, new[] { "1.3.6.1.2.1.1.6.0", "Location" }, new[] { "1.3.6.1.2.1.1.4.0", "Contact" } };
        public static List<string[]> Snmp(string target, string community)
        {
            var rows = new List<string[]>(); string h; int p; if (!Split(target, 161, out h, out p)) { rows.Add(R(2, "Device", "type the device's address", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Name", "couldn't find " + h, "", "m")); return rows; }
            string comm = string.IsNullOrWhiteSpace(community) ? "public" : community.Trim();
            var pdu = new List<byte>(); foreach (var o in SysOids) pdu.AddRange(Tlv(0x30, Oid(o[0]).Concat(new byte[] { 5, 0 }).ToArray()));
            var rid = new byte[2]; using (var rng = new System.Security.Cryptography.RNGCryptoServiceProvider()) rng.GetBytes(rid); var reqId = new byte[] { 2, 2, (byte)(rid[0] & 0x7F | 0x01), rid[1] };   /* L-12: a fresh request number each time */
            var getReq = Tlv(0xA0, reqId.Concat(new byte[] { 2, 1, 0, 2, 1, 0 }).Concat(Tlv(0x30, pdu.ToArray())).ToArray());
            var msg = Tlv(0x30, new byte[] { 2, 1, 1 }.Concat(Tlv(4, Encoding.ASCII.GetBytes(comm))).Concat(getReq).ToArray());
            try
            {
                using (var u = new UdpClient(a.AddressFamily))
                {
                    u.Client.ReceiveTimeout = 3000; u.Connect(a, p); var sw = Stopwatch.StartNew(); u.Send(msg, msg.Length);
                    var from = Toolkit.AnyEp(u); var r = u.Receive(ref from);
                    string why = SnmpCheck(r, reqId[2], reqId[3], Encoding.ASCII.GetBytes(comm));
                    if (why != "") { rows.Add(R(2, h, "answered, but " + why, "", "m")); return rows; }
                    var vals = new List<string>(); ParseVarbinds(r, vals);
                    rows.Add(R(0, h + " (" + sw.ElapsedMilliseconds + " ms)", "answered SNMP v2c", "The community string travels in clear text - SNMP v3 is the safe choice on shared networks.", "m"));
                    for (int i = 0; i < SysOids.Length && i < vals.Count; i++) rows.Add(R(3, SysOids[i][1], vals[i], "", "m"));
                }
            }
            catch (SocketException se) { if (se.SocketErrorCode == SocketError.ConnectionReset) { rows.Add(R(2, h + ":" + p, "nothing listens on UDP " + p + " there (port unreachable)", "SNMP is off on that device, or it listens on another port.", "m")); return rows; }   /* 19 Dec (T158-3): an ICMP refusal isn't silence */
                rows.Add(R(2, h + ":" + p, "no answer in 3 s", "Wrong community string, SNMP off, an access list that doesn't include your PC, or UDP 161 blocked - a device stays silent in all four cases.", "m")); }
            return rows;
        }
        // A real answer to our GET: SEQUENCE { version 1, community, GetResponse { request-id, error-status 0, ... } }
        static string SnmpCheck(byte[] r, byte id1, byte id2, byte[] community)
        {
            int t, hl, len, p = 0;
            if (!TryTlv(r, 0, r.Length, out t, out hl, out len) || t != 0x30) return "not with an SNMP message";
            p = hl; int end = hl + len;
            if (!TryTlv(r, p, end, out t, out hl, out len) || t != 2 || len != 1 || r[p + hl] != 1) return "not with SNMP v2c";
            p += hl + len; if (!TryTlv(r, p, end, out t, out hl, out len) || t != 4) return "not with an SNMP message";
            if (community != null && (len != community.Length || !r.Skip(p + hl).Take(len).SequenceEqual(community))) return "with a different community";
            p += hl + len; if (!TryTlv(r, p, end, out t, out hl, out len) || t != 0xA2) return "not with a reply to a GET (PDU " + t.ToString("X2", CultureInfo.InvariantCulture) + ")";
            p += hl; int pend = p + len;
            if (!TryTlv(r, p, pend, out t, out hl, out len) || t != 2 || len != 2 || r[p + hl] != id1 || r[p + hl + 1] != id2) return "to a different request";
            p += hl + len; if (!TryTlv(r, p, pend, out t, out hl, out len) || t != 2) return "with a broken reply";
            int err = -1; if (len >= 1 && len <= 4) { err = 0; for (int i = 0; i < len; i++) err = err << 8 | r[p + hl + i]; } if (err != 0) return "with SNMP error " + err + (err == 2 ? " (noSuchName)" : err == 5 ? " (genErr)" : "");
            return "";
        }
        static byte[] Tlv(byte tag, byte[] v) { var l = v.Length < 128 ? new[] { (byte)v.Length } : v.Length < 256 ? new byte[] { 0x81, (byte)v.Length } : new byte[] { 0x82, (byte)(v.Length >> 8), (byte)v.Length }; return new[] { tag }.Concat(l).Concat(v).ToArray(); }
        static byte[] Oid(string s)
        {
            var p = s.Split('.').Select(x => long.Parse(x, CultureInfo.InvariantCulture)).ToArray(); var b = new List<byte> { (byte)(p[0] * 40 + p[1]) };
            for (int i = 2; i < p.Length; i++) { var st = new List<byte>(); long v = p[i]; st.Add((byte)(v & 0x7F)); v >>= 7; while (v > 0) { st.Add((byte)(0x80 | (v & 0x7F))); v >>= 7; } st.Reverse(); b.AddRange(st); }
            return Tlv(6, b.ToArray());
        }
        // Walks the BER tree of an SNMP reply and collects the value of every varbind (SEQUENCE { OID, value }).
        // The reply comes from the network, so every length is checked before it is used: lengths are at most 3 bytes
        // long, never negative, never past the end of the element that holds them, and the walk always moves forward.
        public static void ParseVarbinds(byte[] r, List<string> vals)
        {
            int depth = 0;
            Action<int, int> walk = null;
            walk = (pos, end) =>
            {
                if (++depth > 16) { depth--; return; }
                try
                {
                while (pos < end && vals.Count < 64)
                {
                    int tag, hl, len; if (!TryTlv(r, pos, end, out tag, out hl, out len)) return;
                    int v = pos + hl, vend = v + len;
                    if (tag == 0x30 && len >= 2 && r[v] == 6)
                    {
                        int ot, ohl, ol; if (!TryTlv(r, v, vend, out ot, out ohl, out ol)) return;
                        int vp = v + ohl + ol; int vt, vhl, vl;
                        if (TryTlv(r, vp, vend, out vt, out vhl, out vl)) vals.Add(Val(r, (byte)vt, vp + vhl, vl));
                    }
                    else if (tag == 0x30 || (tag >= 0xA0 && tag <= 0xA8)) walk(v, vend);
                    pos = vend;   /* len >= 0, hl >= 2: always forward */
                }
                }
                finally { depth--; }   /* every return path gives its level back */
            };
            walk(0, r.Length);
        }
        static bool TryTlv(byte[] r, int pos, int end, out int tag, out int hl, out int len)
        {
            tag = 0; hl = 0; len = 0;
            if (pos < 0 || pos + 2 > end || end > r.Length) return false;
            tag = r[pos]; len = r[pos + 1]; hl = 2;
            if ((len & 0x80) != 0)
            {
                int nb = len & 0x7F; if (nb == 0 || nb > 3 || pos + 2 + nb > end) return false;   /* no indefinite or huge lengths */
                len = 0; for (int i = 0; i < nb; i++) len = len << 8 | r[pos + 2 + i]; hl = 2 + nb;
            }
            return len >= 0 && pos + hl + len <= end;
        }
        static string Val(byte[] r, byte t, int o, int l)
        {
            if (o < 0 || l < 0 || o + l > r.Length) return "(malformed)";
            if ((t == 0x43 || t == 2 || t == 0x41 || t == 0x42) && l > 8) return "(number too long)";
            if (t == 4) return Draw.Trunc(Regex.Replace(Encoding.UTF8.GetString(r, o, l), @"\s+", " "), 160);
            if (t == 0x43 || t == 2 || t == 0x41 || t == 0x42) { long v = t == 2 && l > 0 && (r[o] & 0x80) != 0 ? -1 : 0; for (int i = 0; i < l; i++) v = v << 8 | r[o + i]; /* INTEGER is signed: FF = -1 */ if (t == 0x43) { if (v < 0 || v > uint.MaxValue) return "(out of range)"; var ts = TimeSpan.FromMilliseconds(v * 10); return ts.Days + " days " + ts.Hours + " h " + ts.Minutes + " min"; } return v.ToString(CultureInfo.InvariantCulture); }
            if (t == 0x80 || t == 0x81) return "(not available on this device)";
            return "(type 0x" + t.ToString("X2", CultureInfo.InvariantCulture) + ")";
        }

        // ---------- syslog: one test message
        static readonly string[] Facilities = { "kern", "user", "mail", "daemon", "auth", "syslog", "lpr", "news", "uucp", "cron", "authpriv", "ftp", "ntp", "audit", "alert", "clock", "local0", "local1", "local2", "local3", "local4", "local5", "local6", "local7" };
        static readonly string[] Severities = { "emerg", "alert", "crit", "err", "warning", "notice", "info", "debug" };
        public static List<string[]> Syslog(string target, string text) { return Syslog(target, text, ""); }
        public static List<string[]> Syslog(string target, string text, string level)
        {
            int fac = 1, sev = 6; string lv = (level ?? "").Trim().ToLowerInvariant();
            if (lv != "")
            {
                var pp = lv.Split('.'); int f = Array.IndexOf(Facilities, pp[0]), sv = pp.Length > 1 ? Array.IndexOf(Severities, pp[1] == "warn" ? "warning" : pp[1] == "error" ? "err" : pp[1]) : 6;
                if (pp.Length > 2 || f < 0 || sv < 0) return new List<string[]> { R(2, "Level", "facility.severity - e.g. local7.warning, user.info, auth.err", "Facilities: " + string.Join(" ", Facilities) + ". Severities: " + string.Join(" ", Severities) + ".", "u") };
                fac = f; sev = sv;
            }
            var rows = new List<string[]>(); string h; int p; if (!Split(target, 514, out h, out p)) { rows.Add(R(2, "Collector", "type the syslog server's address", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Name", "couldn't find " + h, "", "m")); return rows; }
            string notOne = Lab.NotOne(a); if (notOne != "") { rows.Add(R(2, "Collector", notOne, "A test message goes to one collector only - never to a whole network.", "")); return rows; }
            string msg = "<" + (fac * 8 + sev).ToString(CultureInfo.InvariantCulture) + ">1 " + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture) + " " + Environment.MachineName + " AdeeboMeter - - - " + (string.IsNullOrWhiteSpace(text) ? "AdeeboMeter test message" : Regex.Replace(text.Trim(), @"[\r\n\t\x00-\x1f]", " ").Substring(0, Math.Min(400, text.Trim().Length)));
            try { using (var u = new UdpClient(a.AddressFamily)) { var b = Encoding.UTF8.GetBytes(msg); u.Send(b, b.Length, new IPEndPoint(a, p)); } }
            catch (SocketException e) { rows.Add(R(2, "Collector", "couldn't send to " + a + ":" + p + " - " + e.SocketErrorCode, "No route from this PC (an IPv6 address on an IPv4-only network, or the network is down).", "m")); return rows; }   /* 20 Dec: it threw out of the tool */
            rows.Add(R(0, "Sent to " + a + ":" + p + " (UDP)", msg, "Syslog over UDP never confirms - look for it on the collector (facility " + Facilities[fac] + ", severity " + Severities[sev] + ").", "m"));
            return rows;
        }

        // ---------- RADIUS Status-Server (RFC 5997) - checks the server is alive and the shared secret matches; no user credentials
        [SuppressMessage("Security", "CA5351", Justification = "RADIUS (RFC 2865 / 3579) defines MD5 and HMAC-MD5; nothing else interoperates")]
        public static List<string[]> Radius(string target, string secret)
        {
            var rows = new List<string[]>(); string h; int p; if (!Split(target, 1812, out h, out p)) { rows.Add(R(2, "Server", "type the RADIUS server's address", "", "u")); return rows; }
            if (string.IsNullOrEmpty(secret)) { rows.Add(R(2, "Shared secret", "type the shared secret (it is used to sign the request, never sent)", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Name", "couldn't find " + h, "", "m")); return rows; }
            var sec = Encoding.UTF8.GetBytes(secret); var auth = new byte[16]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(auth);
            var pkt = new byte[20 + 18]; pkt[0] = 12; pkt[1] = (byte)(auth[0] ^ 0x5A); pkt[2] = 0; pkt[3] = (byte)pkt.Length; Array.Copy(auth, 0, pkt, 4, 16);
            pkt[20] = 80; pkt[21] = 18;   /* Message-Authenticator, HMAC-MD5 over the packet with the field zeroed */
            using (var hm = new HMACMD5(sec)) { var mac = hm.ComputeHash(pkt); Array.Copy(mac, 0, pkt, 22, 16); }
            try
            {
                using (var u = new UdpClient(a.AddressFamily))
                {
                    u.Client.ReceiveTimeout = 3000; u.Connect(a, p); var sw = Stopwatch.StartNew(); u.Send(pkt, pkt.Length);
                    var from = Toolkit.AnyEp(u); var r = u.Receive(ref from);
                    if (r.Length < 20) { Array.Clear(sec, 0, sec.Length); rows.Add(R(2, h + ":" + p, "answered with " + r.Length + " bytes - not a RADIUS reply", "", "m")); return rows; }
                    bool ma; string why = ReplyWhy(r, pkt[1], auth, sec, out ma); bool good = why == null; Array.Clear(sec, 0, sec.Length);
                    if (good && !ma) rows.Add(R(1, "Message-Authenticator", "the reply doesn't carry one", "Not hardened against BlastRADIUS (CVE-2024-3596): turn on require_message_authenticator / limit_proxy_state on the server, or update it.", "m"));
                    string code = r[0] == 2 ? "Access-Accept" : r[0] == 3 ? "Access-Reject" : r[0] == 5 ? "Accounting-Response" : "code " + r[0];
                    bool expected = r[0] == 2 || r[0] == 5;   /* RFC 5997: Access-Accept on the authentication port, Accounting-Response on accounting */
                    rows.Add(R(good ? (expected ? 0 : 1) : 1, h + ":" + p + " (" + sw.ElapsedMilliseconds + " ms)", code + (good ? (expected ? " - the server is alive and the shared secret matches" : " - signed with this secret (so it matches), but not the answer Status-Server expects") : " - but the reply isn't signed with this secret"),
                        !good ? "The reply didn't check out: " + why + "." : expected ? "" : "The server may handle Status-Server as a normal request - check that status_server is enabled (FreeRADIUS) and that this PC is a client.", "m"));
                }
            }
            catch (SocketException se) { Array.Clear(sec, 0, sec.Length); if (se.SocketErrorCode == SocketError.ConnectionReset) { rows.Add(R(2, h + ":" + p, "nothing listens on UDP " + p + " there (port unreachable)", "No RADIUS server on that port - check the port (1812, or 1645 on old setups) and that the service runs.", "m")); return rows; }
                rows.Add(R(2, h + ":" + p, "no answer in 3 s", "RADIUS servers stay silent for: a wrong shared secret, a client (NAS) entry that doesn't include this PC's address, Status-Server not enabled, or UDP " + p + " blocked. FreeRADIUS: status_server = yes and a client entry for this PC.", "m")); }
            finally { Array.Clear(sec, 0, sec.Length); }   /* every exit, including ones that aren't socket errors */
            return rows;
        }

        // Response Authenticator (RFC 2865 section 3): MD5(Code + Identifier + Length + Request Authenticator + Attributes + Secret),
        // over the length the reply declares. Checked against the RFC's own example in the self-test.
        [SuppressMessage("Security", "CA5351", Justification = "RADIUS (RFC 2865) defines MD5; nothing else interoperates")]
        public static bool ReplyOk(byte[] r, byte id, byte[] reqAuth, byte[] secret) { bool ma; return ReplyOk(r, id, reqAuth, secret, out ma); }
        [SuppressMessage("Security", "CA5351", Justification = "RADIUS (RFC 2865 / 3579) defines MD5 and HMAC-MD5; nothing else interoperates")]
        // hasMa: the reply carried a Message-Authenticator that checked out (we always send one; BlastRADIUS hardening wants it back)
        public static bool ReplyOk(byte[] r, byte id, byte[] reqAuth, byte[] secret, out bool hasMa) { return ReplyWhy(r, id, reqAuth, secret, out hasMa) == null; }
        // review 29 Nov (F06): why a reply didn't check out - null when it did. A wrong shared secret is only one of the reasons
        // ("the secret differs" was said for all of them)
        public static string ReplyWhy(byte[] r, byte id, byte[] reqAuth, byte[] secret, out bool hasMa)
        {
            hasMa = false;
            if (r == null || r.Length < 20 || reqAuth == null || reqAuth.Length != 16 || secret == null) return "not a RADIUS reply (too short)";
            int rl = r[2] << 8 | r[3]; if (rl < 20 || rl > r.Length) return "the reply's length field doesn't fit the packet - not a well-formed RADIUS reply";
            if (r[1] != id) return "the reply answers another request (identifier " + r[1] + ", this one was " + id + ") - a late reply, or a proxy mixing requests up";
            var chk = new byte[rl + secret.Length]; Array.Copy(r, chk, rl); Array.Copy(reqAuth, 0, chk, 4, 16); Array.Copy(secret, 0, chk, rl, secret.Length);
            try { using (var md5 = MD5.Create()) { var exp = md5.ComputeHash(chk); for (int i = 0; i < 16; i++) if (exp[i] != r[4 + i]) return "its Response Authenticator doesn't check out - almost always a shared secret that differs between this PC's entry and the server"; } }
            finally { Array.Clear(chk, 0, chk.Length); }
            // a Message-Authenticator (attribute 80), when the reply carries one, must check out too (RFC 3579 3.2: HMAC-MD5 over the reply
            // with the request authenticator in place and the attribute's own value zeroed)
            for (int p = 20; p + 2 <= rl;)
            {
                int t = r[p], l = r[p + 1]; if (l < 2 || p + l > rl) return "an attribute in the reply is malformed (its length runs past the packet) - a server or proxy bug";
                if (t == 80)
                {
                    if (l != 18) return "its Message-Authenticator has the wrong size - a server or proxy bug";
                    var copy = new byte[rl]; Array.Copy(r, copy, rl); Array.Copy(reqAuth, 0, copy, 4, 16); Array.Clear(copy, p + 2, 16);
                    try { using (var h = new HMACMD5(secret)) { var mac = h.ComputeHash(copy); for (int i = 0; i < 16; i++) if (mac[i] != r[p + 2 + i]) return "the secret matches, but its Message-Authenticator doesn't check out - a proxy in between rewrote the reply, or the server computes it wrongly"; } }
                    finally { Array.Clear(copy, 0, copy.Length); }
                    hasMa = true;
                }
                p += l;
            }
            return null;
        }

        // ---------- TACACS+ reachability (TCP 49)
        public static List<string[]> Tacacs(string target)
        {
            var rows = new List<string[]>(); string h; int p; if (!Split(target, 49, out h, out p)) { rows.Add(R(2, "Server", "type the TACACS+ server's address", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Name", "couldn't find " + h, "", "m")); return rows; }
            var ok = new List<double>(); string last = ""; for (int i = 0; i < 3; i++) { double t; string st = Door.Try(a, p, Door.Least, out t); if (st == "open") ok.Add(t); else last = st; }
            if (ok.Count == 0) { rows.Add(R(2, a + ":" + p, last, Door.Means(last), "m")); return rows; }
            /* 22 Dec: an open port says something listens, not what. The first packet of a sign-in (no name, no password in it) is sent; any TACACS+ answer to it proves the service */
            string got = TacacsAsk(a, p); bool real = got == "tacacs";
            rows.Add(R(real ? (ok.Count == 3 ? 0 : 1) : got == "other" ? 2 : 1, a + ":" + p, (real ? "TACACS+ answers" : got == "other" ? "the port is open, but what answers isn't TACACS+" : got == "closed" ? "the port is open, but it closed without a TACACS+ answer" : "the port is open, but no TACACS+ answer came in 4 s") + " · connects in " + Ms(ok.Min()) + " (" + ok.Count + " of 3)",
                real ? "Whether it lets a device in also depends on the key and its client list - check its log for this address." : got == "other" ? "Another service uses this port." : "A TACACS+ server often does this to an address that isn't on its client list - its log says so. It can also be another service, or a hung one.", "m"));
            return rows;
        }
        internal static string TacacsAsk(IPAddress a, int port)
        {
            var q = new byte[] { 0xC0, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 8, 1, 1, 1, 1, 0, 0, 0, 0 };   /* RFC 8907: authentication START, unencrypted flag, ASCII login, every text empty */
            using (var g = RandomNumberGenerator.Create()) { var id = new byte[4]; g.GetBytes(id); Array.Copy(id, 0, q, 4, 4); }
            try
            {
                using (var c = Toolkit.Open(a, port, 3000))
                {
                    if (c == null) return "closed"; var s = c.GetStream(); s.WriteTimeout = 3000; s.Write(q, 0, q.Length); var b = new byte[12]; int n = 0; var w = Stopwatch.StartNew();
                    while (n < 12 && w.ElapsedMilliseconds < 4000) { s.ReadTimeout = Math.Max(100, 4000 - (int)w.ElapsedMilliseconds); int k = s.Read(b, n, 12 - n); if (k <= 0) return n == 0 ? "closed" : "other"; n += k; if ((b[0] & 0xF0) != 0xC0) return "other"; }
                    if (n < 12) return "silent"; for (int i = 4; i < 8; i++) if (b[i] != q[i]) return "other";
                    return b[1] == 1 && b[2] == 2 ? "tacacs" : "other";
                }
            }
            catch (IOException e) { var se = e.InnerException as SocketException; return se != null && se.SocketErrorCode == SocketError.TimedOut ? "silent" : "closed"; }
        }

        // ---------- TWAMP-light sender (RFC 5357, unauthenticated) to a reflector you choose
        public static List<string[]> Twamp(string target, string countIn, Toolkit.Run run)
        {
            var rows = new List<string[]>(); string h; int p; if (!Split(target, 862, out h, out p)) { rows.Add(R(2, "Reflector", "type the reflector's address (port 862, or host:port)", "Most carrier routers can run a TWAMP-light reflector; on Linux, any TWAMP-light reflector works.", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Name", "couldn't find " + h, "", "m")); return rows; }
            string notOne = Lab.NotOne(a); if (notOne != "") { rows.Add(R(2, "Reflector", notOne, "TWAMP sends to one reflector only - never to a whole network.", "")); return rows; }
            int n = Int(countIn, 100, 10, 1000); /* the Traffic Lab's cap: 1,000 packets at most */ run.SeriesUnit = "ms";
            var res = new List<double[]>(); int sentN = 0;   /* sseq, t1, t2, t3, t4, rseq (ms since 1900); sentN: really sent (Stop ends early) */
            using (var u = new UdpClient(a.AddressFamily))
            {
                u.Client.ReceiveTimeout = 1000;
                try { u.Connect(a, p); } catch (SocketException e) { rows.Add(R(2, "Reflector", "no route to " + a + ":" + p + " - " + e.SocketErrorCode, "", "m")); return rows; }   /* 20 Dec */
                var wall0 = DateTime.UtcNow; var mono = Stopwatch.StartNew();   /* L-15: times from a steady clock anchored once, so a clock change mid-run can't skew them */
                for (int i = 0; i < n && !run.Stop; i++)
                {
                    var pkt = new byte[41]; pkt[0] = (byte)(i >> 24); pkt[1] = (byte)(i >> 16); pkt[2] = (byte)(i >> 8); pkt[3] = (byte)i;
                    var t1 = wall0 + mono.Elapsed; WriteNtp(pkt, 4, t1); pkt[12] = 0; pkt[13] = 1;   /* error estimate (RFC 4656): S bit 0 = this PC can't promise its clock is synced to UTC; scale 0, multiplier 1 (a multiplier of 0 isn't allowed) */
                    try { u.Send(pkt, pkt.Length); } catch (SocketException) { run.Add(double.NaN); continue; }   /* 20 Dec: an unreachable answer from the last packet makes the next Send throw - counted as lost */
                    sentN++; var sw = Stopwatch.StartNew();
                    try
                    {
                        while (sw.ElapsedMilliseconds < 1000)
                        {
                            var from = Toolkit.AnyEp(u); var r = u.Receive(ref from); var t4 = wall0 + mono.Elapsed;
                            if (r.Length < 40) continue;
                            int sseq = r[24] << 24 | r[25] << 16 | r[26] << 8 | r[27]; if (sseq != i) continue;
                            bool echoed = true; for (int k = 0; k < 8 && 28 + k < r.Length; k++) if (r[28 + k] != pkt[4 + k]) echoed = false;
                            if (!echoed) continue;   /* a late duplicate of an earlier packet */
                            long rseq = (uint)(r[0] << 24 | r[1] << 16 | r[2] << 8 | r[3]);   /* L-15: unsigned, so it doesn't go negative past 2^31 */
                            var t3 = ReadNtp(r, 4); var t2 = ReadNtp(r, 16);
                            res.Add(new double[] { i, 0, (t2 - t1).TotalMilliseconds, (t4 - t3).TotalMilliseconds, ((t4 - t1) - (t3 - t2)).TotalMilliseconds, rseq });
                            run.Add(((t4 - t1) - (t3 - t2)).TotalMilliseconds); break;
                        }
                    }
                    catch (SocketException) { run.Add(double.NaN); }
                    if (res.Count == 0 || res.Last()[0] != i) { if (run.Count <= i) run.Add(double.NaN); }
                    run.Status = string.Format(L.T("{0} / {1} packets to {2}:{3}"), (i + 1), n, a, p);
                    int wait = 100 - (int)sw.ElapsedMilliseconds; if (wait > 0) Thread.Sleep(wait);
                }
            }
            if (res.Count == 0) { rows.Add(R(2, a + ":" + p, "no reflected packets", "Is a TWAMP-light reflector running there on UDP " + p + ", and does its prefix list include this PC's address?", "m")); return rows; }
            // loss per direction: the reflector numbers what it reflected, so a gap there means lost on the way out
            int sent = sentN, got = res.Count, lostOut = 0, lostBack = 0;
            // review 29 Nov (F04): that only holds for a stateful reflector with its own counter. A stateless one copies our number
            // (RFC 5357 Appendix I), and a reset or shared counter jumps - then the direction is unknown and only the total is said
            bool stateless = got < sent && res.Count > 1 && res.All(x => (long)x[5] == (long)x[0]), jumped = false;   /* no loss: nothing to place, either way */
            for (int i = 1; i < res.Count; i++) { int ds = (int)(res[i][0] - res[i - 1][0]); long drl = (long)(res[i][5] - res[i - 1][5]); if (drl < 0) drl += 4294967296L; int dr = (int)Math.Min(drl, int.MaxValue); if (dr > ds || dr < 1) jumped = true; if (ds > 1) { int miss = ds - 1, reflected = Math.Max(0, dr - 1); lostBack += Math.Min(miss, reflected); lostOut += miss - Math.Min(miss, reflected); } }
            if (stateless || jumped)
            {
                rows.Add(R(got < sent ? ((sent - got) * 20 > sent ? 2 : 1) : 0, "Reflected", got + " of " + sent + " · " + (sent - got) + " lost · which way unknown", stateless ? "The reflector's numbers match ours exactly. Either it echoes our own numbers (stateless), and a lost packet can't be told apart, or it counts for itself, and then every lost packet was lost on the way back. One test can't tell which." /* QA data ML-1: a counting reflector on a fresh session looks the same */ :"The reflector's counter jumped (a restart, or shared with other tests), so the direction can't be worked out.", "m"));
                lostOut = lostBack = -1;
            }
            var rtt = res.Select(x => x[4]).OrderBy(x => x).ToList();
            Func<int, double> ipdv = k => { double s = 0; for (int i = 1; i < res.Count; i++) s += Math.Abs(res[i][k] - res[i - 1][k]); return res.Count > 1 ? s / (res.Count - 1) : 0; };
            int unknown = sent - got - lostOut - lostBack;
            if (lostOut >= 0) rows.Add(R(got < sent ? ((sent - got) * 20 > sent ? 2 : 1) : 0, "Reflected", got + " of " + sent + " · lost on the way out " + lostOut + " · on the way back " + lostBack + (unknown > 0 ? " · " + unknown + " before the first or after the last reply (direction unknown)" : ""), "The reflector numbers what it sends back, so AdeeboMeter can tell which direction lost each packet.", "m"));
            rows.Add(R(0, "Round trip (reflector time removed)", "min " + Ms(rtt[0]) + " · median " + Ms(rtt[rtt.Count / 2]) + " · max " + Ms(rtt.Last()), "", "m"));
            rows.Add(R(ipdv(2) > 10 || ipdv(3) > 10 ? 1 : 0, "Jitter each way", "out " + Ms(ipdv(2)) + " · back " + Ms(ipdv(3)), "Jitter per direction needs no synced clocks - the clock offset cancels out.", "m"));
            double fo = res.Select(x => x[2]).OrderBy(x => x).ElementAt(res.Count / 2), bo = res.Select(x => x[3]).OrderBy(x => x).ElementAt(res.Count / 2);
            rows.Add(R(3, "One-way delay", "out " + Ms(fo) + " · back " + Ms(bo), "Only true if this PC's and the reflector's clocks are synced (PTP / NTP); otherwise the two numbers include the clock difference and only their sum (the round trip) is exact.", "i"));
            return rows;
        }

        // ---------- your own router: the public address and NAT loopback (hairpin), through STUN
        public static List<string[]> Hairpin()
        {
            var rows = new List<string[]>(); IPAddress relay;
            try { relay = Resolve.Strict("worldaz.relay.teams.microsoft.com").First(x => x.AddressFamily == AddressFamily.InterNetwork); }
            catch (Exception e) { rows.Add(R(2, "STUN server", "couldn't find it: " + e.Message, "", "m")); return rows; }
            using (var a = new UdpClient(0, AddressFamily.InterNetwork)) using (var b = new UdpClient(0, AddressFamily.InterNetwork))
            {
                a.Client.ReceiveTimeout = 1500; b.Client.ReceiveTimeout = 1500;
                var ma = Stun(a, relay); var mb = Stun(b, relay);
                if (ma == null || mb == null) { rows.Add(R(2, "Your public address", "no STUN answer (UDP 3478 blocked?)", "", "m")); return rows; }
                rows.Add(R(3, "Your public address", ma.Address.ToString(), Watch.IsPublic(ma.Address.ToString()) ? "" : "That's not a public address - your provider adds its own NAT (CGNAT).", "m"));
                double rt = double.NaN; var r = Icmp.Echo(ma.Address, 32, 64, false, 1500, false); if (r.Status == Icmp.Ok) rt = r.Rtt;
                rows.Add(R(3, "Ping your own public address", double.IsNaN(rt) ? "no answer (many routers ignore ping on their outside)" : Ms(rt) + " - answered by your router itself", "", "m"));
                var probe = Encoding.ASCII.GetBytes("adeebometer-hairpin"); bool back = false;
                try { a.Send(probe, probe.Length, mb); var from = Toolkit.AnyEp(b); var got = b.Receive(ref from); back = got.SequenceEqual(probe); } catch (SocketException) { }
                bool overVpn = false; try { overVpn = AdeeboMeter.Nics.All().Any(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && Monitor.IsVpn(n)); } catch (System.Net.NetworkInformation.NetworkInformationException) { }
                string shared = back || overVpn ? "" : SharedHop(PathTools.Trace(IPAddress.Parse("1.1.1.1"), 4, () => false).Select(z => z.Ip));   /* only when it matters: a shared address at the provider's, seen on the path */
            rows.Add(R(back ? 0 : overVpn || shared != "" || !AdeeboMeter.Watch.IsPublic(ma.Address.ToString()) ? 3 : 1, "Hairpin (NAT loopback)", back ? "works - a packet sent to your own public address came back in" : "this test's packet didn't come back" + (overVpn ? " - a VPN is on, so this may be the VPN's address, not your router's" : shared != "" ? " - your provider shares one public address between homes (" + shared + " is on the path), so this address isn't your router's" : ""), back ? "Devices at home can reach each other (a camera, a NAS, a game server) using the public address or a dynamic-DNS name." : shared != "" ? "Nobody can reach your home by this address, from inside or outside. Port forwarding can't work either: ask the provider for a public address of your own." : "Your public address or dynamic-DNS name may not work from inside your home. Some routers loop back only the ports you forwarded, so try the real device too. If it fails, use the local address at home, or turn on 'NAT loopback' / 'NAT reflection' in the router.", "m"));
                int inner = ((IPEndPoint)a.Client.LocalEndPoint).Port;
                rows.Add(R(3, "Port kept?", inner + " inside → " + ma.Port + " outside" + (inner == ma.Port ? " (kept)" : " (changed by the router)"), "", "m"));
            }
            return rows;
        }
        // the first address of the range only providers use to share one public address between homes (100.64 to 100.127), or "". The router itself is hop 1
        internal static string SharedHop(IEnumerable<string> hops) { return hops.Skip(1).FirstOrDefault(ip => DestCheck.Kind(ip) == "cgnat") ?? ""; }
        static IPEndPoint Stun(UdpClient u, IPAddress relay)
        {
            var tid = new byte[12]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(tid);
            var req = new byte[20]; req[1] = 1; req[4] = 0x21; req[5] = 0x12; req[6] = 0xA4; req[7] = 0x42; Array.Copy(tid, 0, req, 8, 12);
            for (int t = 0; t < 3; t++)
                try
                {
                    u.Send(req, req.Length, new IPEndPoint(relay, 3478)); var from = Toolkit.AnyEp(u); var m = u.Receive(ref from);
                    if (!from.Address.Equals(relay) || m.Length < 20 || m[0] != 1 || m[1] != 1) continue;   /* a Binding Success from the server we asked */
                    bool mine = m[4] == 0x21 && m[5] == 0x12 && m[6] == 0xA4 && m[7] == 0x42; for (int k = 0; k < 12; k++) if (m[8 + k] != tid[k]) mine = false;
                    if (!mine) continue;
                    var got = StunMapped(m); if (got != null) return got;
                }
                catch (SocketException) { }
            return null;
        }
        // the mapped address in a STUN Binding Success, read only inside the length its header declares (RFC 8489) -
        // bytes after the message are never attributes (review 22 Nov)
        public static IPEndPoint StunMapped(byte[] m)
        {
            if (m == null || m.Length < 20) return null;
            int end = 20 + (m[2] << 8 | m[3]);
            if (end > m.Length || (end & 3) != 0) return null;
            for (int p = 20; p + 4 <= end;)
            {
                int type = m[p] << 8 | m[p + 1], len = m[p + 2] << 8 | m[p + 3], v = p + 4;
                if (v + len > end) break;
                if ((type == 0x20 || type == 1) && len >= 8 && m[v + 1] == 1) { int port = m[v + 2] << 8 | m[v + 3]; var ip = new[] { m[v + 4], m[v + 5], m[v + 6], m[v + 7] }; if (type == 0x20) { port ^= 0x2112; ip[0] ^= 0x21; ip[1] ^= 0x12; ip[2] ^= 0xA4; ip[3] ^= 0x42; } return new IPEndPoint(new IPAddress(ip), port); }
                p = v + ((len + 3) & ~3);
            }
            return null;
        }
    }
}
