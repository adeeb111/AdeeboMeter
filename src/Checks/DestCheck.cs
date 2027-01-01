// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== Check a destination
    sealed class DestResult
    {
        public static readonly string[] Steps = { "DNS", "Route", "Ping", "TCP", "TLS", "HTTP", "Path MTU", "Path" };
        public string Target = "", Verdict = "", Input = ""; public volatile string Note; public volatile List<string[]> Story, Findings; public volatile int Level = -1, Running = -1; public volatile bool Done; public DateTime At = DateTime.Now;
        public string[] Val = new string[8]; public int[] Lv = { -1, -1, -1, -1, -1, -1, -1, -1 };
        // for "How it travels": the handshake timings and what the TLS step saw
        public double DnsMs = double.NaN, TcpMs = double.NaN, TlsMs = double.NaN, TtfbMs = double.NaN; public string Ip = "", TlsProto = "", TlsIssuer = "", Inspected = "", CertWhy = ""; public int Port, DnsRc = -1; public bool NoReply, SignIn, ClockWrong;   /* CertWhy: why Windows refused the certificate; NoReply: connected, but the request was never answered; DnsRc: Windows' answer when the name gave no address; SignIn: a sign-in page answers here; ClockWrong: this PC's clock explains the certificate's dates */
        // for "The whole journey" (PacketWalk): the network during the check, where it went, from which port, and the hops with their names
        public volatile PacketWalk.Facts Net; public volatile string Addr = ""; public volatile int LocalPort; public volatile List<Tuple<string, double, int>> Hops; public volatile Dictionary<string, string> Names; public volatile List<WorldPath.H> Placed;
        public volatile List<CertView> Certs; public volatile string[][] Suite; public volatile int Mss, Window, BackTtl; public volatile string Sni = "", Asked = "", Head = "";   /* the chain Windows built, the parts of the cipher, and the request as sent with the top of its answer */
        public readonly List<KeyValuePair<string, List<string[]>>> Cards = new List<KeyValuePair<string, List<string[]>>>();
        // for "On the map" (5 Dec): where the destination and each answering hop are registered - read on this PC from the
        // registries' lists, only when they're on (Cfg.WorldCc); "" = no country (private, unknown or lists off)
        public volatile string Cc = ""; public volatile List<string> HopCcs = new List<string>();
        public void AddCard(string title, List<string[]> rows) { lock (Cards) Cards.Add(new KeyValuePair<string, List<string[]>>(title, rows)); }
        public List<KeyValuePair<string, List<string[]>>> CardsCopy() { lock (Cards) return Cards.ToList(); }
        // Copy as text / Save: the verdict, each step and every card's rows
        public string Text()
        {
            var sb = new System.Text.StringBuilder(); sb.AppendLine("AdeeboMeter " + Program.Version + " · Check a destination · " + Target + " · " + At.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture));
            sb.AppendLine("Result: " + Verdict); sb.AppendLine();
            for (int i = 0; i < Steps.Length; i++) if (Lv[i] >= 0) sb.AppendLine(Steps[i] + ": " + (Val[i] ?? ""));
            // findings are [text, level]; card rows are [name, value, level] - the text and the name/value, never the level number
            var f = Findings; if (f != null) { sb.AppendLine(); foreach (var r in f) if (r.Length > 0 && r[0] != "") sb.AppendLine("- " + r[0]); }
            foreach (var c in CardsCopy()) { sb.AppendLine(); sb.AppendLine(c.Key); foreach (var r in c.Value) if (r.Length > 1) sb.AppendLine("  " + r[0] + ": " + r[1]); }
            return sb.ToString();
        }
    }

    static class DestCheck
    {
        static readonly string[] NoHop = { "No hop answered", "routers on the way filter ICMP" }, Nobody = { "Nobody", "no app is connected to it now" }, MtuMethod = { "Method", "ping, don't fragment" };
        static readonly Regex hostRx = new Regex(@"^(?=.{1,253}$)([A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)*[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?$");

        // the HTTP card (5 Dec, Adeeb: "same with HTTP"): what the answer's headers say - English rows, like every tool row
        public static List<string[]> HttpRows(string statusLine, string head, double ttfbMs, bool tls)
        {
            var h = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in (head ?? "").Split('\n').Skip(1)) { var t = l.TrimEnd('\r'); if (t == "") break; int c = t.IndexOf(':'); if (c > 0) { var k = t.Substring(0, c).Trim(); if (!h.ContainsKey(k)) h[k] = t.Substring(c + 1).Trim(); } }
            Func<string, string> get = k => { string v; return h.TryGetValue(k, out v) ? v : ""; };
            var m = Regex.Match(statusLine ?? "", @"^(HTTP/[0-9.]+)\s+([0-9]{3})\s*(.*)$"); int code = m.Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
            var rows = new List<string[]> { new[] { "Status", m.Success ? code + (m.Groups[3].Value != "" ? " " + Draw.Trunc(m.Groups[3].Value, 24) : "") : Draw.Trunc(statusLine ?? "", 32), HttpLv(code, 0).ToString(CultureInfo.InvariantCulture) } };
            rows.Add(new[] { "Time to first byte", ttfbMs.ToString("0", CultureInfo.InvariantCulture) + " ms", ttfbMs > 1500 ? "1" : "0" });
            if ((head ?? "").IndexOf("\r\n\r\n", StringComparison.Ordinal) < 0 && (head ?? "").IndexOf("\n\n", StringComparison.Ordinal) < 0) rows.Add(new[] { "Headers", "only part arrived - a header said missing below may just not have come", "3" });   /* 19 Dec (T155-1) */
            if (m.Success) rows.Add(new[] { "Protocol", m.Groups[1].Value + (tls ? " over TLS" : " (not encrypted)") });
            if (get("Location") != "" && code >= 300 && code < 400) rows.Add(new[] { "Sends you to", Draw.Trunc(get("Location"), 60) });
            if (get("Server") != "") rows.Add(new[] { "Server", Draw.Trunc(get("Server"), 40) });
            string cdn = Cdn(h); if (cdn != "") rows.Add(new[] { "Served by", cdn });
            string alt = get("Alt-Svc"); rows.Add(new[] { "HTTP/3 (QUIC)", alt.Contains("h3") ? "offered - browsers may use UDP 443" : "not offered" });
            if (tls)
            {
                var hsts = Regex.Match(get("Strict-Transport-Security"), @"max-age=""?([0-9]{1,12})"); long age;
                bool on = hsts.Success && long.TryParse(hsts.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out age) && age > 0;
                rows.Add(new[] { "HSTS (always HTTPS)", on ? "on · " + (long.Parse(hsts.Groups[1].Value, CultureInfo.InvariantCulture) / 86400) + " days" : hsts.Success ? "cleared (max-age=0)" : "not set" });
            }
            if (get("Content-Type") != "") rows.Add(new[] { "Content", Draw.Trunc(get("Content-Type").Split(';')[0], 40) });
            DateTime when; if (DateTime.TryParse(get("Date"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when))
            { long agedS; long.TryParse(get("Age"), NumberStyles.Integer, CultureInfo.InvariantCulture, out agedS); double raw = (DateTime.UtcNow - when).TotalMinutes, off = raw - Math.Max(0, Math.Min(agedS, 86400 * 365)) / 60.0;   /* a cached answer's Date is old by its Age */
              if (agedS > 120 && (raw * off <= 0 || Math.Abs(raw) < 2)) off = 0; else if (Math.Abs(raw) < Math.Abs(off)) off = raw;   /* 26 Dec: Cloudflare sends today's Date with the saved copy's Age - example.com said this PC was 168 min behind. When the two readings disagree about the direction, a saved copy can't tell */
              if (Math.Abs(off) >= 2) rows.Add(new[] { "Clock vs this server", "this PC is " + Math.Abs(off).ToString("0", CultureInfo.InvariantCulture) + " min " + (off > 0 ? "ahead of" : "behind") + " the server - a server's clock can be wrong too; the Clock check (ntp) tells which", "1" }); }   /* 19 Dec (H4-13): which way, and not blamed on this PC from one header */
            return rows;
        }
        // what the answer's code says (1 Jan 2027, leaf net): 5xx is a server in trouble, 401 / 403 / 407 / 408 / 429 turn this request away; any other
        // 4xx (a 404 or 405 for "/") is a server that answered - its front page isn't there, the way to it is fine
        internal static int HttpLv(int code, double ttfb) { return code >= 500 ? 2 : code == 401 || code == 403 || code == 407 || code == 408 || code == 429 || ttfb > 2000 ? 1 : 0; }
        // many healthy servers refuse the short question (HEAD): 405, 501, and some 503 or 404 - a real page request tells
        internal static bool AskAgain(int code) { return code == 404 || code == 405 || code == 501 || code == 503; }
        // which delivery network answered, from the headers they add
        static string Cdn(Dictionary<string, string> h)
        {
            Func<string, bool> has = k => h.ContainsKey(k); string sv; h.TryGetValue("Server", out sv); sv = (sv ?? "").ToLowerInvariant();
            if (has("cf-ray") || sv.Contains("cloudflare")) return "Cloudflare";
            if (has("x-amz-cf-id") || sv.Contains("cloudfront")) return "Amazon CloudFront";
            if (has("x-akamai-transformed") || sv.Contains("akamai")) return "Akamai";
            if (has("x-served-by") && (has("x-fastly-request-id") || h.ContainsKey("x-cache"))) return "Fastly";
            if (has("x-azure-ref") || has("x-msedge-ref")) return "Azure Front Door";
            if (sv == "gws" || sv.Contains("gfe") || sv.Contains("google")) return "Google";
            string via; if (h.TryGetValue("Via", out via) && via != "") return "a proxy or cache (" + Draw.Trunc(via, 30) + ")";
            return "";
        }

        // Only a host name, an IP address or an http(s) URL gets through. Nothing typed ever reaches a shell.
        public static bool Parse(string input, out string host, out int port, out bool tls, out string err)
        {
            host = ""; port = 443; tls = true; err = "";
            string s = (input ?? "").Trim();
            if (s.Length == 0 || s.Length > 300) { err = Voice.P("Give me a host, an IP or a URL first.", "Type a host, IP or URL."); return false; }
            if (s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Uri u; if (!Uri.TryCreate(s, UriKind.Absolute, out u) || string.IsNullOrEmpty(u.Host)) { err = "That URL doesn't parse."; return false; }
                host = u.IdnHost.Trim('[', ']'); port = u.Port; tls = u.Scheme == "https";
                // Uri has already turned "http://010.1.1.1/" into 8.1.1.1: judge the host as it was typed
                var typed = Regex.Match(s, @"^https?://(?:[^@/]*@)?(\[[^\]]*\]|[^/:?#]+)", RegexOptions.IgnoreCase);
                if (typed.Success && !typed.Groups[1].Value.StartsWith("[", StringComparison.Ordinal)) { string th = typed.Groups[1].Value; if (Regex.IsMatch(th, @"^(0x[0-9a-fA-F]+|[0-9]+)(\.(0x[0-9a-fA-F]+|[0-9]+))*$")) host = th; }
            }
            else
            {
                var m6 = Regex.Match(s, @"^\[([0-9A-Fa-f:.]+(?:%\w+)?)\](?::([0-9]{1,5}))?$");   /* [fe80::1%12]:8443 keeps its zone and its port */
                IPAddress ip;
                if (m6.Success) { host = m6.Groups[1].Value; if (m6.Groups[2].Success) port = int.Parse(m6.Groups[2].Value, CultureInfo.InvariantCulture); }
                // a bare IPv4 must be written out in full: 1.2.3, 0x7f.1 or 4294967295 aren't what anyone means
                else if (IPAddress.TryParse(s, out ip) && s.Count(c => c == ':') != 1 && (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || Regex.IsMatch(s, @"^[0-9]{1,3}(\.[0-9]{1,3}){3}$"))) host = s;
                else
                {
                    int colon = s.LastIndexOf(':');
                    if (colon > 0) { int p; if (!int.TryParse(s.Substring(colon + 1), out p)) { err = "The port after ':' must be a number."; return false; } port = p; s = s.Substring(0, colon); }
                    host = s;
                    // a name in another script ("bücher.de"): its DNS form (xn--bcher-kva.de), as a URL would get
                    if (host.Any(ch => ch > 127)) { try { host = new System.Globalization.IdnMapping().GetAscii(host); } catch (ArgumentException) { } }
                }
                tls = port != 80;
                if (tls && port != 443 && port != 8443 && port != 993 && port != 995 && port != 465 && port != 636 && port != 853) tls = false;
            }
            IPAddress tmp;
            if (port < 1 || port > 65535) { err = "Ports go from 1 to 65535."; return false; }
            if (host.Length > 1 && host.EndsWith(".", StringComparison.Ordinal) && !host.EndsWith("..", StringComparison.Ordinal)) host = host.Substring(0, host.Length - 1);   /* "example.com." is a full name too */
            // all-number names ("1.2.3", "4294967295", "01.02.03.04", "0x7f.1") are read by Windows as a different IP than they
            // look like - so they're not accepted as names: type the address in full
            if (!Regex.IsMatch(host, @"^[0-9]{1,3}(\.[0-9]{1,3}){3}$") && Regex.IsMatch(host, @"^(0x[0-9a-fA-F]+|[0-9]+)(\.(0x[0-9a-fA-F]+|[0-9]+))*$")) { err = string.Format(CultureInfo.CurrentCulture, L.T("Write an IP address out in full (four numbers, e.g. 10.0.0.1) - {0} would be read as a different address."), host)   /* hunters17: the pin button shows it in your language */; return false; }
            if (Regex.IsMatch(host, @"^[0-9]{1,3}(\.[0-9]{1,3}){3}$") && host.Split('.').Any(o => o.Length > 1 && o[0] == '0')) { err = string.Format(CultureInfo.CurrentCulture, L.T("Write the address without leading zeros ({0}) - Windows would read 0-prefixed numbers as octal."), string.Join(".", host.Split('.').Select(o => int.Parse(o, CultureInfo.InvariantCulture)))); return false; }
            if (!IPAddress.TryParse(host, out tmp) && !hostRx.IsMatch(host)) { err = Voice.P("That doesn't look like a host, an IP or a URL, boss.", "That is not a valid host, IP or URL."); return false; }
            return true;
        }

        public static void Run(string input, DestResult r, Action changed, Monitor m)
        {
            r.Input = (input ?? "").Trim();
            try
            {
                RunSteps(input, r, changed, m);
                // Only when something failed: is a Wi-Fi sign-in page (captive portal) the real reason?
                if (r.Level >= 1 && r.Target != "" && Cfg.Portal && !Policy.NoOnline && !LockOpened(r)) Portal(r, changed);
            }
            finally { r.Running = -1; r.Done = true; changed(); }
        }

        // the site's own trusted certificate came through: no sign-in page stands in its way, whatever Windows' test page answers
        internal static bool LockOpened(DestResult r) { return r.TlsProto != "" && r.TlsProto != "-" && r.Lv[4] != 2; }
        // Same plain-HTTP probe Windows itself sends to decide "No internet / sign in required" (NCSI), so no new destination
        // leaves the PC. Only the status line and the Location host are read; the redirect is never followed.
        const string NcsiHost = "www.msftconnecttest.com", NcsiBody = "Microsoft Connect Test";
        static readonly string[] PortalAsked = { "Asked", "msftconnecttest.com (as Windows does)" }, HeadEnd = { "\r\n\r\n" };
        static readonly object PortalK = new object(); static Task<IPAddress[]> portalDns;
        static void Portal(DestResult r, Action changed)
        {
            r.Note = Voice.P("One more thing - checking whether a Wi-Fi sign-in page is in the way...", "Checking for a captive portal (sign-in page)..."); changed();
            string resp = null, why = ""; bool ncsiPartial = false;
            try
            {
                Task<IPAddress[]> dns;   /* async (no thread held while Windows waits) and shared: a retry while one is pending joins it */
                lock (PortalK) { if (portalDns == null || portalDns.IsCompleted) portalDns = Dns.GetHostAddressesAsync(NcsiHost); dns = portalDns; }
                if (!dns.Wait(4000)) why = "no DNS answer";
                else
                {
                    var ip = dns.Result.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? dns.Result.FirstOrDefault();
                    if (ip == null) why = "no address";
                    else using (var sock = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp))
                    {
                        if (!Toolkit.ConnectWithin(sock, ip, 80, 4000)) why = "port 80 blocked";
                        else
                        {
                            sock.ReceiveTimeout = 4000;
                            var req = Encoding.ASCII.GetBytes("GET /connecttest.txt HTTP/1.1\r\nHost: " + NcsiHost + "\r\nUser-Agent: AdeeboMeter\r\nConnection: close\r\n\r\n");
                            sock.Send(req);
                            var buf = new byte[4096]; int got = 0, n;
                            var total = Stopwatch.StartNew();   /* 6 s in all: a page that drips a byte at a time can't hold the check for hours */
                            bool closed = false;
                            try { while (got < buf.Length && total.ElapsedMilliseconds < 6000) { n = sock.Receive(buf, got, buf.Length - got, SocketFlags.None); if (n <= 0) { closed = true; break; } got += n; } } catch (SocketException) { }
                            ncsiPartial = !closed && got < buf.Length;   /* 19 Dec (T158-1): the read broke or ran out of time - the page may be cut */
                            resp = Encoding.ASCII.GetString(buf, 0, got);
                        }
                    }
                }
            }
            catch (Exception e) { why = e is SocketException ? ((SocketException)e).SocketErrorCode.ToString() : "failed"; }
            string where; int kind = ClassifyPortal(resp, out where);   /* 0 open, 1 portal, 2 can't tell */
            if (kind == 1 && ncsiPartial && Regex.IsMatch(resp ?? "", @"^HTTP/\S+\s+200\b")) kind = 2;   /* a 200 cut short isn't proof of a replaced page */
            if (resp == null) kind = 2;
            r.AddCard("SIGN-IN PAGE (CAPTIVE PORTAL)", new List<string[]> {
                PortalAsked,
                new[] { "Result", kind == 0 ? "none - internet is open" : kind == 1 ? "found" + (where != "" ? ": " + where : "") : "can't tell - " + (why != "" ? why : "odd answer"), kind == 1 ? "2" : kind == 0 ? "0" : "3" } });
            if (kind == 1)
                r.Verdict = Voice.Red("Found the real culprit: a Wi-Fi sign-in page is holding everything hostage" + (where != "" ? " (" + where + ")" : "") + ". Open a browser, sign in or accept the terms, then check again.",
                                    "Captive portal detected" + (where != "" ? " (" + where + ")" : "") + ". Sign in through a browser, then retry.");
            if (kind == 1) { r.Level = 2; r.SignIn = true; }
            r.Note = null;
        }

        // 0 = the expected answer (no portal), 1 = something else answered for it (portal), 2 = unknown
        public static int ClassifyPortal(string resp, out string where)
        {
            where = "";
            if (string.IsNullOrEmpty(resp)) return 2;
            var head = resp.Split(HeadEnd, 2, StringSplitOptions.None);
            var lines = head[0].Split('\n');
            var m = Regex.Match(lines[0].Trim(), @"^HTTP/[0-9](?:\.[0-9])?\s+([0-9]{3})");
            if (!m.Success) return 2;
            int status = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            string body = head.Length > 1 ? head[1].Trim() : "";
            if (status == 200 && body.IndexOf(NcsiBody, StringComparison.Ordinal) >= 0 && body.Length < NcsiBody.Length + 64) return 0;   /* a proxy may re-send it chunked ("16\r\nMicrosoft Connect Test\r\n0") */
            if (status >= 300 && status < 400)
            {
                foreach (var l in lines)
                    if (l.StartsWith("Location:", StringComparison.OrdinalIgnoreCase))
                    {
                        Uri u; if (Uri.TryCreate(l.Substring(9).Trim(), UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https")) where = Draw.Trunc(u.Host, 40);
                    }
                return 1;
            }
            if (status >= 400 && status < 500 && status != 407 && body.IndexOf("<form", StringComparison.OrdinalIgnoreCase) >= 0) return 1;   /* 21 Dec (Tomas 10): a sign-in form sent as 403 */
            if (status == 200 || status == 511) return 1;   /* page replaced, or "network authentication required" */
            return 2;
        }

        static void RunSteps(string input, DestResult r, Action changed, Monitor m)
        {
            var deadline = DateTime.UtcNow.AddSeconds(45);
            string host; int port; bool tls; string err;
            if (!Parse(input, out host, out port, out tls, out err)) { Finish(r, 1, err); changed(); return; }
            r.Target = host + ":" + port;
            Action<int, int, string> step = delegate(int i, int lv, string val) { r.Val[i] = val; r.Lv[i] = lv; r.Running = i + 1; changed(); };
            Action<int> skipRest = delegate(int from) { for (int i = from; i < 8; i++) if (r.Lv[i] < 0) { r.Val[i] = "skipped"; r.Lv[i] = 3; } };
            r.Running = 0; changed();

            // 1. DNS (real lookup, skipping the cache)
            var addrs = new List<IPAddress>(); int rc4 = 0; IPAddress lit; string dnsSrv; bool vpn; lock (m.L) { dnsSrv = m.DnsServer; vpn = m.VpnUp; }
            if (IPAddress.TryParse(host, out lit)) { addrs.Add(lit); step(0, 0, "IP given"); }
            else
            {
                // hunt-5: A and AAAA asked at the same time, as a browser does - two healthy 200 ms answers are 200 ms, not a "slow" 400
                var sw = Stopwatch.StartNew(); var six = new List<IPAddress>(); var t6 = new System.Threading.Thread(() => { try { QueryAll(host, 28, six); } catch (Exception e6) { if (e6 is OutOfMemoryException) throw; } }) { IsBackground = true }; t6.Start();
                rc4 = QueryAll(host, 1, addrs); if (t6.Join(12000)) addrs.AddRange(six); if (addrs.Count > 0) { var fit = Resolve.Allowed(host, addrs.ToArray()); if (fit.Length == 0) rc4 = 9003; if (Resolve.Guarded(host)) addrs = fit.ToList(); } double ms = sw.Elapsed.TotalMilliseconds; r.DnsMs = ms;
                if (addrs.Count == 0)
                {
                    Walk(r, m, null, "", false, dnsSrv);
                    r.DnsRc = rc4; var none = NoAddress(rc4, host, dnsSrv); step(0, 2, none[0]);   /* review r2: never a bare number */
                    r.AddCard("DNS", new List<string[]> { new[] { "Server", (dnsSrv != "" ? dnsSrv : "system default") + (vpn ? " (VPN)" : "") }, new[] { "Answer", none[1], "2" } });
                    skipRest(1);
                    CompareDns(r, host, new List<string>(), m, rc4, true);
                    bool filtered = r.Findings != null && r.Findings.Any(f => f[1] == "2");
                    if (filtered) { Finish(r, 2, Voice.Red("Your DNS says " + host + (rc4 == 9003 ? " doesn't exist" : " has no address") + " - but a public resolver finds it. A DNS filter (AdGuard, a company filter or the VPN's DNS) is blocking this name.", "Blocked by your DNS: the name resolves on a public resolver.")); changed(); return; }
                    Finish(r, 2, Voice.Red(none[2], none[3]));
                    changed(); return;
                }
                step(0, ms > 300 ? 1 : 0, ms.ToString("0", CultureInfo.CurrentCulture) + " ms");
                var dc = new List<string[]> { new[] { "Server", (dnsSrv != "" ? dnsSrv : "system default") + (vpn ? " (VPN)" : "") }, new[] { "Time", ms.ToString("0", CultureInfo.CurrentCulture) + " ms" } };
                foreach (var a in addrs.Take(4)) dc.Add(new[] { a.AddressFamily == AddressFamily.InterNetworkV6 ? "IPv6" : "IPv4", a.ToString() });
                r.AddCard("DNS", dc);
            }
            var target = Pick(addrs, PathTools.HasRoute);
            if (!IPAddress.TryParse(host, out lit)) CompareDns(r, host, addrs.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList(), m, rc4);

            // 2. Route: which adapter the OS would use (a UDP "connect" sends nothing)
            string via = "?"; bool viaVpn = false; string localIp = "";
            try { Leaves(target, port, ref localIp, ref via, ref viaVpn); step(1, 0, viaVpn ? "VPN" : Draw.Trunc(via, 14)); }
            catch { step(1, 2, "no route"); }
            r.AddCard("ROUTE", new List<string[]> { new[] { "Leaves via", via + (viaVpn ? " (VPN)" : "") }, new[] { "Local address", localIp }, new[] { "Proxy (browsers)", ProxyInfo() } });

            r.Addr = target.ToString(); Walk(r, m, target, localIp, viaVpn, dnsSrv);

            // 3. Ping
            int ok = 0, sent = 0; double sum = 0;
            for (int i = 0; i < 4 && DateTime.UtcNow < deadline; i++) { sent++; double t = Monitor.PingMs(target.ToString()); if (!double.IsNaN(t)) { ok++; sum += t; } }
            bool icmp = ok > 0;
            step(2, icmp ? (ok < sent - 1 ? 1 : 0) /* one lost reply is luck, as everywhere else */ : 3, icmp ? (sum / ok).ToString("0", CultureInfo.CurrentCulture) + " ms · " + ((sent - ok) * 100 / sent) + "%" : "no reply");

            // 4. TCP connect
            r.Port = port; Socket sock = null; string tcpErr = ""; double tcpMs = 0, tcpFailMs = 0; Stopwatch tcpSw = null;
            try
            {
                sock = new Socket(target.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                tcpSw = Stopwatch.StartNew();
                if (!Toolkit.ConnectWithin(sock, target, port, 4000)) { tcpErr = "timeout"; sock = null; }
                else { tcpMs = tcpSw.Elapsed.TotalMilliseconds; r.LocalPort = ((IPEndPoint)sock.LocalEndPoint).Port; r.TcpMs = tcpMs; r.Ip = target.ToString(); r.Port = port; }
            }
            catch (SocketException se) { tcpFailMs = tcpSw != null ? tcpSw.Elapsed.TotalMilliseconds : 0; tcpErr = se.SocketErrorCode == SocketError.ConnectionRefused ? "refused" : se.SocketErrorCode.ToString(); if (sock != null) sock.Close(); sock = null; }
            catch (ObjectDisposedException) { tcpErr = "timeout"; sock = null; }
            // the IPv4 address stays shut, but the name has an IPv6 one too: programs use whichever opens (1 Jan 2027, leaf net)
            string shut4 = ""; var six6 = sock == null && target.AddressFamily == AddressFamily.InterNetwork ? addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetworkV6 && PathTools.HasRoute(a)) : null;
            if (six6 != null && DateTime.UtcNow < deadline)
                try
                {
                    var s6 = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp); var sw6 = Stopwatch.StartNew(); bool up6 = false;
                    try { up6 = Toolkit.ConnectWithin(s6, six6, port, 4000); } finally { if (!up6) s6.Close(); }
                    if (up6)
                    {
                        sock = s6; target = six6; tcpMs = sw6.Elapsed.TotalMilliseconds; shut4 = tcpErr; tcpErr = ""; r.LocalPort = ((IPEndPoint)sock.LocalEndPoint).Port; r.TcpMs = tcpMs; r.Ip = r.Addr = target.ToString();
                        try { Leaves(target, port, ref localIp, ref via, ref viaVpn); } catch (SocketException) { } Walk(r, m, target, localIp, viaVpn, dnsSrv);
                        var f6 = r.Findings ?? new List<string[]>(); f6.Add(Row("Port " + port + " opens over IPv6, but not over IPv4 (" + shut4 + "). Browsers use the one that works; a program that only speaks IPv4 can't get there from here.", "1")); r.Findings = f6;
                    }
                }
                catch (SocketException) { } catch (ObjectDisposedException) { }
            if (sock == null)
            {
                step(3, 2, tcpErr); skipRest(4);
                // Even when the port fails, the path tells us a lot (firewall or not) - trace it and tell the story.
                if (target.AddressFamily == AddressFamily.InterNetwork && DateTime.UtcNow < deadline)
                {
                    r.Note = Voice.P("Port's shut - tracing the path to see who shut it...", "Tracing the path..."); changed();
                    var fh = Trace(target, 20); r.Hops = fh; int fl = fh.FindIndex(hp => hp.Item1 == target.ToString());
                    Story(r, target, fh, fl, localIp, viaVpn, 0, tcpErr, 0, tcpFailMs, icmp ? sum / ok : double.NaN, port);
                    r.Note = null;
                }
                Finish(r, 2, r.Lv[1] == 2 || tcpErr == "NetworkUnreachable" || tcpErr == "HostUnreachable" || tcpErr == "NetworkDown" ? "This PC has no way to reach that address right now. Check its own connection, or the VPN, first."
                    : tcpErr == "AccessDenied" ? "This PC itself blocked the connection to port " + port + " before it left: its firewall or a security program doesn't allow it. Another program, such as your browser, may still be allowed."   /* leaf net: nothing was sent, so it says nothing about the server */
                    : tcpErr == "refused"
                    ? Voice.Red("The server is there but slammed the door on port " + port + " (connection refused). Wrong port, or the service isn't running.", "Connection refused on port " + port + ". Wrong port or service not running.")
                    : Voice.Red("Address found, but nobody answers on port " + port + ". A firewall is quietly eating the packets, or the service is down.", "No answer on port " + port + " (timeout). Likely a firewall or the service is down."));
                Who(r, m, addrs); changed(); return;
            }
            step(3, tcpMs > 300 || shut4 != "" ? 1 : 0, tcpMs.ToString("0", CultureInfo.CurrentCulture) + " ms" + (shut4 != "" ? " (only IPv6)" : ""));
            var tcpAt = TcpInfo.Read(sock); if (tcpAt != null) { r.Mss = tcpAt.Mss; r.Window = tcpAt.RcvWnd; }   /* the connection's own TCP numbers right after the handshake (Windows' TCP info - no admin) */

            // 5. TLS - TLS 1.2 / 1.3 only, and real Windows certificate validation (never TLS 1.0/1.1, never skip certificate checks).
            // The callback only *records* the certificate and the verdict so they can be reported; it returns Windows' own answer,
            // so an untrusted certificate ends the handshake and nothing at all is sent to that server.
            bool byAddr = false, tlsStalled = false, tlsUntrusted = false, tlsFailed = false, tlsLegacy = false, tlsLegacySure = false; Stream stream = new NetworkStream(sock, true);
            if (tls)
            {
                SslPolicyErrors errs = SslPolicyErrors.None; X509Certificate2 cert = null; var why = new TlsWhy.Found();
                var ssl = new SslStream(stream, false, delegate(object o, X509Certificate c, X509Chain ch, SslPolicyErrors e)
                {
                    errs = e; if (c != null) { cert = new X509Certificate2(c); r.Certs = CertView.Of(cert, ch); } why = TlsWhy.Of(c, ch, e, host);
                    return e == SslPolicyErrors.None;
                });
                ssl.ReadTimeout = 6000; ssl.WriteTimeout = 6000;
                var sw = Stopwatch.StartNew(); string sni = IPAddress.TryParse(host, out lit) ? target.ToString() : host;
                var allowed = SslProtocols.Tls12 | (Tls13Client() ? (SslProtocols)12288 : 0);
                var task = Task.Factory.StartNew(() => ssl.AuthenticateAsClient(sni, null, allowed, false));
                bool done = false; string tErr = ""; int tCode = 0;
                try { done = task.Wait(8000); } catch (AggregateException ae) { Exception ie = ae; while (ie.InnerException != null) ie = ie.InnerException; tErr = ie.Message; var w32 = ie as System.ComponentModel.Win32Exception; tCode = w32 != null ? w32.NativeErrorCode : ie.HResult; done = true; }
                tlsUntrusted = cert != null && errs != SslPolicyErrors.None;
                byAddr = tlsUntrusted && errs == SslPolicyErrors.RemoteCertificateNameMismatch && IPAddress.TryParse(host, out lit);   /* 26 Dec: a bare address never matches a certificate's name - it was a red "the secure lock fails" for a healthy server. Still not signed in to: nothing is sent */
                if (!done) { tlsStalled = true; step(4, 2, "stalls"); try { sock.Close(); } catch { } try { task.Wait(2000); } catch { } try { ssl.Dispose(); } catch { } stream = Stream.Null; }
                else if (tlsUntrusted || tErr == "")
                {
                    string proto = tlsUntrusted ? "-" : ProtoName(ssl.SslProtocol);
                    int days = cert != null ? (int)Math.Floor((cert.NotAfter - DateTime.Now).TotalDays) : 0;   /* expired an hour ago is -1, not 0 */
                    int near = cert != null ? Limits.CertLv(cert.NotBefore, cert.NotAfter, DateTime.Now) : 0;   /* a 6-day certificate with 4 days left isn't near its end */
                    if (tlsUntrusted) r.CertWhy = why.Say.StartsWith("it's signed", StringComparison.Ordinal) ? "the certificate is" + why.Say.Substring(4) : why.Say;   /* 22 Dec: the one reader's words (TlsWhy) */
                    r.TlsMs = sw.Elapsed.TotalMilliseconds; r.TlsProto = proto; r.TlsIssuer = cert != null ? cert.GetNameInfo(X509NameType.SimpleName, true) : "";
                    bool inspSure = false; if (cert != null && (!tlsUntrusted || byAddr)) r.Inspected = Inspection.InspectedBy(cert, out inspSure);
                    r.Sni = IPAddress.TryParse(sni, out lit) ? "" : sni; if (!tlsUntrusted) r.Suite = CertChain.PartsFrom(ssl, cert, proto);
                    step(4, tlsUntrusted && !byAddr ? 2 : near > 0 ? 1 : 0, byAddr ? "by address" + (near > 0 ? " · expires in " + Math.Max(0, days) + " days" : "") : tlsUntrusted ? "untrusted" : proto + " · " + r.TlsMs.ToString("0", CultureInfo.CurrentCulture) + " ms");
                    if (cert != null)
                        r.AddCard("TLS CERTIFICATE", new List<string[]> {
                            new[] { "Name", Draw.Trunc(cert.GetNameInfo(X509NameType.SimpleName, false), 32) },
                            new[] { "Issuer", Draw.Trunc(cert.GetNameInfo(X509NameType.SimpleName, true), 32), tlsUntrusted && !byAddr ? "2" : "0" },
                            new[] { "Expires", DateTime.Now > cert.NotAfter ? CertChain.ExpiredAgo(cert.NotAfter, DateTime.Now) : "in " + CertChain.Until(cert.NotAfter - DateTime.Now), near.ToString(CultureInfo.InvariantCulture) },
                            new[] { "Version", tlsUntrusted ? "not completed" : proto },
                            new[] { "Trusted by Windows", byAddr ? "yes, but the name can't be checked: you gave an address" : tlsUntrusted ? "no - " + Draw.Trunc(why.Say, 90) : "yes", tlsUntrusted && !byAddr ? "2" : "0" },
                            new[] { "Encryption", tlsUntrusted ? "-" : string.Join(" · ", CertChain.PartsFrom(ssl, cert, proto).Select(p => p[1]).Where(p => p != "-")) },
                            new[] { "Inspected on the way", r.Inspected == "" && !inspSure ? "can't tell - the chain doesn't reach a root this PC knows" : r.Inspected == "" ? "no - straight to the server" :   /* 19 Dec (T4-5) */ Voice.P("yes - your company inspects HTTPS (" + Draw.Trunc(r.Inspected, 20) + "). Not a fault.", "yes - by " + Draw.Trunc(r.Inspected, 26) + " (a company proxy)"), r.Inspected != "" ? "1" : inspSure ? "0" : "3" } });
                    // a certificate out of its dates: is it the site, or this PC's clock? (one HEAD to Windows' own test page)
                    if (cert != null && (DateTime.Now > cert.NotAfter || DateTime.Now < cert.NotBefore))
                    {
                        var clk = WhyFails.Clock().FirstOrDefault();
                        if (clk != null && WhyFails.ClockExplains(cert.NotBefore, cert.NotAfter, DateTime.Now, WhyFails.OffS)) { r.ClockWrong = true; var f0 = r.Findings ?? new List<string[]>(); f0.Add(Row(Voice.P("Your clock is off (" + clk[2] + ") - every certificate looks " + (DateTime.Now < cert.NotBefore ? "'not yet valid'" : "expired") + " to your PC. Fix the clock and HTTPS comes back.", "This PC's clock is wrong (" + clk[2] + "), so certificates look " + (DateTime.Now < cert.NotBefore ? "not yet valid" : "expired") + ". Correct the clock."))); r.Findings = f0; }
                    }
                    if (tlsUntrusted) { try { ssl.Dispose(); } catch { } stream = Stream.Null; }
                    else stream = ssl;
                }
                else
                {
                    // handshake refused before any certificate: most often the server only speaks TLS 1.0 / 1.1
                    tlsLegacySure = cert == null && tCode == unchecked((int)0x80090331);   /* 19 Dec (T176-1): only "no common algorithm" proves an old-TLS server; the rest can be a box in between */
                    tlsLegacy = cert == null && (tCode == unchecked((int)0x80090331) || tCode == unchecked((int)0x80090302) || tCode == unchecked((int)0x80090326) || tErr.IndexOf("algorithm", StringComparison.OrdinalIgnoreCase) >= 0 || tErr.IndexOf("protocol", StringComparison.OrdinalIgnoreCase) >= 0 || tErr.IndexOf("handshake", StringComparison.OrdinalIgnoreCase) >= 0);   /* Windows' own error codes (any language): no common algorithm / unsupported / illegal message; the words are only a fallback */
                    if (cert == null && !tlsLegacySure) { var nf = TlsWhy.NoHandshake(target, port, sni, CertChain.ReadHello(target, port, sni, 0x0303), true); if (nf.Kind == "oldtls") tlsLegacy = tlsLegacySure = true; else if (nf.Bad) { tlsLegacy = false; r.CertWhy = nf.Say; } }   /* 22 Dec: asked, not guessed from the error's words */
                    tlsFailed = true; step(4, 2, tlsLegacy ? "legacy TLS?" : "failed");
                    r.AddCard("TLS", new List<string[]> { new[] { "Error", Draw.Trunc(tErr, 40), "2" }, new[] { "Offered by AdeeboMeter", Tls13Client() ? "TLS 1.2, 1.3" : "TLS 1.2" } });
                    try { ssl.Dispose(); } catch { } stream = Stream.Null;
                }
                if (cert != null) cert.Dispose();   /* bug-hunt ML-13: read for the cards above, then let go */
            }
            else step(4, 3, "not TLS");

            // 6. HTTP (one HEAD request, nothing else sent)
            int status = 0;
            bool webPort = port == 80 || port == 8080 || port == 443 || port == 8443;   /* DNS over TLS (853), LDAPS, mail: no HTTP to ask - a HEAD would only hang */
            if (!webPort && tls && stream != Stream.Null) step(5, 3, "not a web port - no HTTP asked");
            if (webPort && stream != Stream.Null && stream.CanWrite)
            {
                using (new Toolkit.Cutoff(sock, 10000, null))   /* an answer dripped inside TLS renewed the 6 s with every byte */
                try
                {
                    double ttfb; string asked, head = AskTop(stream, "HEAD", host, deadline, out ttfb, out asked); r.TtfbMs = ttfb;
                    var line = head.Split('\n')[0].Trim();
                    var mm = Regex.Match(line, @"^HTTP/[0-9](\.[0-9])?\s+([0-9]{3})");
                    if (mm.Success)
                    {
                        status = int.Parse(mm.Groups[2].Value, CultureInfo.InvariantCulture);
                        if (AskAgain(status) && DateTime.UtcNow < deadline)   /* leaf net: a server that only refuses HEAD isn't broken - ask as a browser does, on a connection of its own */
                        {
                            double t2; string a2, h2 = AskPage(target, port, tls, r.Sni != "" ? r.Sni : host, host, deadline, out t2, out a2), l2 = h2.Split('\n')[0].Trim(); var m2 = Regex.Match(l2, @"^HTTP/[0-9](\.[0-9])?\s+([0-9]{3})");
                            if (m2.Success) { status = int.Parse(m2.Groups[2].Value, CultureInfo.InvariantCulture); head = h2; line = l2; asked = a2; ttfb = r.TtfbMs = t2; }
                        }
                        step(5, HttpLv(status, ttfb), status + " · " + ttfb.ToString("0", CultureInfo.CurrentCulture) + " ms");
                        r.Asked = asked.Trim(); r.Head = head; r.AddCard("HTTP", HttpRows(line, head, ttfb, tls));
                    }
                    else step(5, 3, "not HTTP");
                }
                catch { r.NoReply = true; step(5, 1, "no answer"); }
            }
            else if (webPort || !tls || stream == Stream.Null) step(5, 3, "skipped");
            r.AddCard("TCP", TcpInfo.Rows(tcpMs, tcpAt, TcpInfo.Read(sock), target.AddressFamily == AddressFamily.InterNetworkV6));   /* 5 Dec (Adeeb: "where is TCP - window size and the others"): after the exchange too, for retransmits */
            try { stream.Dispose(); } catch { }
            try { sock.Close(); } catch { }

            // 6b. IPv6: when the name also has an IPv6 address - does the same port work over IPv6, and is it slower?
            var v6 = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetworkV6);
            if (v6 != null && target.AddressFamily == AddressFamily.InterNetwork && DateTime.UtcNow < deadline)
            {
                int ok6 = 0; double sum6 = 0;
                for (int i = 0; i < 3; i++) { var e6 = Icmp.Echo6(v6, 32, 128, 1500); if (e6.Status == Icmp.Ok) { ok6++; sum6 += e6.Rtt; } }
                double t6 = double.NaN; string err6 = "";
                try
                {
                    using (var s6 = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp))
                    {
                        var sw6 = Stopwatch.StartNew();
                        if (Toolkit.ConnectWithin(s6, v6, port, 3000)) { t6 = sw6.Elapsed.TotalMilliseconds; } else err6 = "timeout";
                    }
                }
                catch (SocketException se6) { err6 = se6.SocketErrorCode == SocketError.NetworkUnreachable || se6.SocketErrorCode == SocketError.HostUnreachable ? "this network has no IPv6 route" : se6.SocketErrorCode.ToString(); }
                catch (ObjectDisposedException) { err6 = "timeout"; }
                bool v6ok = !double.IsNaN(t6), slower = v6ok && t6 > tcpMs * 1.5 + 20;
                r.AddCard("IPV6", new List<string[]> {
                    new[] { "Address", v6.ToString() },
                    new[] { "Ping", ok6 > 0 ? (sum6 / ok6).ToString("0", CultureInfo.CurrentCulture) + " ms" : "no reply", ok6 > 0 ? "0" : "3" },
                    new[] { "Port " + port, v6ok ? t6.ToString("0", CultureInfo.CurrentCulture) + " ms (IPv4 " + tcpMs.ToString("0", CultureInfo.CurrentCulture) + " ms)" : err6, v6ok ? (slower ? "1" : "0") : err6.StartsWith("this network", StringComparison.Ordinal) ? "3" : "1" } });
            }

            // 7. Path MTU (IPv4, don't-fragment pings)
            int mtu = 0; bool told = false;   /* told: something said "too big" - silence alone is often just a server that ignores big pings */
            if (target.AddressFamily == AddressFamily.InterNetwork && icmp && DateTime.UtcNow < deadline)
            {
                var to = target; mtu = SizeSearch(size => DfPing(to, size), out told); bool guess = mtu > 0 && mtu < 1500 && !told;
                int lmtu; lock (m.L) lmtu = viaVpn && m.VpnMtu > 0 ? m.VpnMtu : m.PrimaryMtu;
                step(6, mtu < 0 ? 3 : guess ? (tlsStalled ? 1 : 3) : mtu < 1500 && tlsStalled ? 2 : mtu < 1280 ? 1 : 0,   /* 1492 (PPPoE) and about 1420 (VPN, mobile) are normal sizes, not a finding, as long as big packets get through */ mtu < 0 ? "unknown - no don't-fragment ping got an answer (blocked on the way)" : guess ? "unknown - pings over " + mtu + " bytes get no answer, which some servers do on purpose" : mtu.ToString(CultureInfo.CurrentCulture));
                r.AddCard("PATH MTU", new List<string[]> { new[] { "Largest that passes", mtu < 0 ? "unknown (don't-fragment pings blocked)" : guess ? "at least " + mtu + " bytes; bigger pings get no answer, and nothing said they were too big" : mtu + " bytes" + (mtu == 1492 ? " (PPPoE - normal)" : ""), mtu < 0 || guess && !tlsStalled ? "3" : mtu < 1280 || mtu < 1500 && tlsStalled ? "1" : "0" }, new[] { "Your adapter sends", lmtu > 0 ? lmtu + " bytes" : "?" }, MtuMethod });
            }
            else step(6, 3, target.AddressFamily == AddressFamily.InterNetworkV6 ? "IPv6" : icmp ? "skipped" : "ICMP blocked");

            // 8. Path: MTR-style, 3 rounds per hop, all hops at once (~3 s)
            var hopIps = new List<string>();
            if (target.AddressFamily == AddressFamily.InterNetwork && DateTime.UtcNow < deadline)
            {
                var multi = new List<int>();
                var hops = Trace(target, 20, multi); r.Hops = hops;
                int last = hops.FindIndex(hp => hp.Item1 == target.ToString());
                for (int i = 0; i <= (last >= 0 ? last : hops.Count - 1) && i < hops.Count; i++) if (hops[i].Item1 != null) hopIps.Add(hops[i].Item1);
                var rows = new List<string[]>();
                int upto = last >= 0 ? last : Math.Min(hops.Count, 12) - 1;
                for (int i = 0; i <= upto && i < hops.Count; i++)
                    rows.Add(new[] { (i + 1) + "  " + (hops[i].Item1 ?? "*"), hops[i].Item1 == null ? "no reply" : hops[i].Item2.ToString("0", CultureInfo.CurrentCulture) + " ms · loss " + hops[i].Item3 + "%" + (i == upto ? EndLossNote(hops[i].Item3, r.Lv[3]) : ""), i == upto ? EndLossLevel(hops[i].Item3, r.Lv[3]).ToString(CultureInfo.InvariantCulture) : "0" });
                if (hops.All(hp => hp.Item1 == null)) rows = new List<string[]> { NoHop };
                if (rows.Count > 10) rows = rows.Take(4).Concat(new[] { new[] { "...", (rows.Count - 7) + " more hops" } }).Concat(rows.Skip(rows.Count - 3)).ToList();
                r.AddCard("PATH (3 ROUNDS PER HOP)", rows);
                step(7, last >= 0 ? EndLossLevel(hops[last].Item3, r.Lv[3]) : 3, last >= 0 ? (last + 1) + " hops" : "not traced");
                r.Note = Voice.P("Reading the router names along the way...", "Naming the hops..."); changed();
                Story(r, target, hops, last, localIp, viaVpn, told || mtu >= 1500 ? mtu : 0, "", tcpMs, 0, icmp ? sum / ok : double.NaN, port, null, multi);
                r.Note = null;
            }
            else step(7, 3, "skipped");

            // where it all is registered, for the map under the result - the lists are read here, nothing is looked up online
            if (Cfg.WorldCc && !RirCountry.Fresh()) RirCountry.Refresh();   /* stale or old lists: fetch them for next time (review 5 Dec) */
            if (Cfg.WorldCc && RirCountry.Fresh())
                try { RirCountry.Use(); r.Cc = RirCountry.Country(target.ToString()); r.HopCcs = hopIps.Select(h => RirCountry.Country(h)).ToList(); }
                finally { RirCountry.Release(); }
            Who(r, m, addrs);
            if (tlsStalled && !told && mtu > 0 && mtu < 1492) Finish(r, 2, "TCP connects, then TLS stops, and pings over " + mtu + " bytes get no answer. Big packets may be getting lost on the way (an MTU black hole), or a proxy or firewall holds the handshake.");
            else if (tlsStalled && mtu > 0 && mtu < 1492) Finish(   /* 19 Dec (H4-11): 1492 is PPPoE's normal size - a stall there has another cause */r, 2, Voice.Red("Classic MTU black hole: small packets walk through, big ones vanish. Path MTU is " + mtu + " - TLS stalls at the certificate.", "Path MTU is " + mtu + "; large packets are dropped, so TLS stalls. Check MSS clamping on the path."));
            else if (tlsStalled) Finish(r, 2, Voice.Red("TCP connects, then TLS just... stops. Something in the middle is holding the handshake - a proxy, a firewall, or an MTU problem.", "TLS handshake stalls after TCP connects (proxy, firewall or MTU)."));
            else if (byAddr) Finish(r, r.Inspected != "" || r.Lv.Max(x => x == 3 ? 0 : x) >= 1 ? 1 : 0, "The server answers" + (r.Lv.Max(x => x == 3 ? 0 : x) >= 1 ? ", but a step on the way is slow or odd - see the amber line above. " : ". ") + r.CertWhy.Substring(0, 1).ToUpperInvariant() + r.CertWhy.Substring(1) + " - normal when you check an address; use the name to check the whole way.");
            else if (tlsUntrusted) Finish(r, 2, Voice.Red("Gets to the door but the bouncer won't let you in: " + r.CertWhy + ".", "The connection opens, but the secure lock fails: " + r.CertWhy + "."));
            else if (tlsFailed && tlsLegacy && tlsLegacySure) Finish(r, 2, Voice.Red("TCP is fine, but the server won't do TLS 1.2 or newer - it's stuck in the past (TLS 1.0 / 1.1). That's on the server.", "TLS handshake failed: the server likely supports only TLS 1.0/1.1."));
            else if (tlsFailed && tlsLegacy) Finish(r, 2, Voice.Red("TCP is fine, but the secure handshake broke - an old TLS version on the server, or a proxy or filter in between cutting it.", "TLS handshake failed: an old TLS version, or something in the path broke the handshake."));
            else if (tlsFailed) Finish(r, 2, Voice.Red("TCP is fine, TLS fails" + (r.CertWhy != "" ? ": " + r.CertWhy + "." : ". The two sides can't agree on how to talk securely."), "TLS handshake failed" + (r.CertWhy != "" ? ": " + r.CertWhy : "") + "."));
            else if (status == 401 || status == 403 || status == 407) Finish(r, 1, Voice.P("The network's fine and the server answers - it just won't let you in (HTTP " + status + "). Sign in, VPN, or a proxy rule.", "Reachable, but access is refused (HTTP " + status + ")."));
            else if (status == 429 || status == 408) Finish(r, 1, "The network is fine; the server turns this request away for now (HTTP " + status + (status == 429 ? ", too many requests)." : ", it gave up waiting)."));
            else if (status >= 500) Finish(r, 2, Voice.Red("The network's fine - the site itself is broken (HTTP " + status + "). Not you, boss.", "Network is fine; the server returns HTTP " + status + "."));
            else
            {
                int worst = r.Lv.Max(x => x == 3 ? 0 : x);
                string ttfbTxt = r.Lv[5] == 0 && r.Val[5] != null && r.Val[5].Contains("·") ? " - " + r.Val[5].Split('·').Last().Trim() + " to first byte" : "";
                // bug-hunt L-207: an amber step on the way gets a plain verdict that says so - never "it isn't the network"
                string front = status >= 400 ? " Its front page answers HTTP " + status + ": that comes from the site, the way there is fine." : "";
                if (shut4 != "") Finish(r, 1, host + " opens over IPv6, but not over IPv4 (" + shut4 + "). Browsers use the one that works; a program that only speaks IPv4 can't get there from here.");
                else if (worst >= 1) Finish(r, 1, host + " is reachable" + ttfbTxt + ", but a step on the way is slow or odd - see the amber line above.");
                else Finish(r, 0, host + " is reachable" + ttfbTxt + "." + front);
            }
            changed();
            if (Online.On) Task.Factory.StartNew(() => { try { PacketWalk.Place(r); changed(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("journey places: " + e.Message); } });   /* the answer never waits for it */
        }


        // the address the check uses: IPv4 when this PC has a way to it, else an IPv6 one it can reach (an IPv6-only network was "no way to reach that address")
        internal static IPAddress Pick(List<IPAddress> addrs, Func<IPAddress, bool> routed)
        {
            var v4 = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); if (v4 != null && (addrs.Count == 1 || routed(v4))) return v4;
            return addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetworkV6 && routed(a)) ?? v4 ?? addrs[0];
        }
        // which adapter the OS would use for it; throws when there is no route
        static void Leaves(IPAddress target, int port, ref string localIp, ref string via, ref bool viaVpn)
        {
            using (var u = new Socket(target.AddressFamily, SocketType.Dgram, ProtocolType.Udp))
            {
                u.Connect(target, port); localIp = ((IPEndPoint)u.LocalEndPoint).Address.ToString();
                foreach (var n in AdeeboMeter.Nics.All())
                    try { foreach (var ua in n.GetIPProperties().UnicastAddresses) if (ua.Address.ToString() == localIp) { via = n.Name; viaVpn = Monitor.IsVpn(n); } }
                    catch (NetworkInformationException) { }   /* one adapter that can't be read never undoes a route that worked */
            }
        }
        // a name that gave no address, by Windows' answer: { the step, the card, the verdict (Penny), the verdict }. 9501 and 9002 / 9005 are
        // answers: the server was reached (1 Jan 2027, leaf net: a name with no address was "your DNS server didn't answer")
        internal static string[] NoAddress(int rc, string host, string srv)
        {
            string by = srv != "" ? " (" + srv + ")" : "";
            if (rc == 9003) return new[] { "no such name", "NXDOMAIN - no such name", "Can't even find its address, boss - the DNS server says that name doesn't exist. Typo, or an internal name that needs the VPN?", "DNS says the name does not exist. Check the spelling, or connect the VPN for internal names." };
            if (rc == 9501 || rc == 0) return new[] { "the name has no address", "the name exists, but has no address", "The name " + host + " exists, but no address is set for it - so there's no server to open. Maybe it needs www. in front.", "The name exists, but it has no address, so there is nothing to connect to. Check the spelling, or try it with www. in front." };
            if (rc == 9002 || rc == 9005) { string c = rc == 9002 ? "SERVFAIL" : "REFUSED"; return new[] { "the DNS server reported an error (" + c + ")", "error " + rc + " - " + c, "Your DNS server" + by + " answered, but with an error (" + c + ") for " + host + ". The name's own DNS may be broken, or your server refuses it.", "The DNS server" + by + " answered with an error (" + c + ") for " + host + ": the name's own DNS may be broken, or the server refuses it." }; }
            return new[] { rc == 1460 ? "timed out" : "the lookup failed (Windows error " + rc + ")", "error " + rc, "DNS didn't answer for " + host + ". The server" + by + " is slow or unreachable.", "DNS lookup failed for " + host + " (server " + srv + ")." };
        }
        // one short question and the top of its answer: the whole header block, up to 8 KB, at most 2 s more after the first byte (5 Dec)
        static string AskTop(Stream stream, string verb, string host, DateTime deadline, out double ttfb, out string asked)
        {
            asked = verb + " / HTTP/1.1\r\nHost: " + (host.Contains(":") ? "[" + host + "]" : host) + "\r\nUser-Agent: AdeeboMeter\r\nConnection: close\r\n\r\n"; var req = Encoding.ASCII.GetBytes(asked);
            var sw = Stopwatch.StartNew(); stream.ReadTimeout = 6000; stream.Write(req, 0, req.Length);
            var buf = new byte[8192]; int n = stream.Read(buf, 0, buf.Length); ttfb = sw.Elapsed.TotalMilliseconds;
            while (n > 0 && n < buf.Length && Encoding.ASCII.GetString(buf, 0, n).IndexOf("\r\n\r\n", StringComparison.Ordinal) < 0 && sw.Elapsed.TotalMilliseconds < ttfb + 2000 && DateTime.UtcNow < deadline)
            {
                int more; try { stream.ReadTimeout = Math.Max(100, (int)(ttfb + 2000 - sw.Elapsed.TotalMilliseconds)); more = stream.Read(buf, n, buf.Length - n); }   /* each read waits only what's left of the 2 s (review 5 Dec) */
                catch (IOException) { break; } catch (ObjectDisposedException) { break; }
                if (more <= 0) break; n += more;
            }
            return Encoding.ASCII.GetString(buf, 0, Math.Max(0, n));
        }
        // the same page asked with GET on a new connection; Windows' own certificate check decides, "" = it couldn't be asked
        static string AskPage(IPAddress ip, int port, bool tls, string sni, string host, DateTime deadline, out double ttfb, out string asked)
        {
            ttfb = double.NaN; asked = "";
            try
            {
                var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp); bool up = false; try { up = Toolkit.ConnectWithin(s, ip, port, 4000); } finally { if (!up) s.Close(); } if (!up) return "";
                using (new Toolkit.Cutoff(s, 10000, null)) using (Stream plain = new NetworkStream(s, true))
                {
                    if (!tls) return AskTop(plain, "GET", host, deadline, out ttfb, out asked);
                    using (var ssl = new SslStream(plain, false)) { ssl.ReadTimeout = ssl.WriteTimeout = 6000; ssl.AuthenticateAsClient(sni, null, SslProtocols.Tls12 | (Tls13Client() ? (SslProtocols)12288 : 0), false); return AskTop(ssl, "GET", host, deadline, out ttfb, out asked); }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return ""; }
        }
        // the biggest don't-fragment ping that passes, + 28: ask says 1 passed, 0 "too big", -1 silence. -1 = no size passed: unknown, not 576
        internal static int SizeSearch(Func<int, int> ask, out bool told)
        {
            bool t = false; Func<int, bool> ok = size => { int a = ask(size); if (a == 0) t = true; return a == 1; }; told = false; if (ok(1472)) return 1500;
            int lo = 1172, hi = 1471; if (!ok(lo)) { lo = 548; hi = 1171; if (!ok(lo)) { told = t; return -1; } }   /* 1172 failed: the answer is below it */
            for (int i = 0; i < 11 && lo < hi; i++) { int mid = (lo + hi + 1) / 2; if (ok(mid)) lo = mid; else hi = mid - 1; }
            told = t; return lo + 28;
        }

        static void Walk(DestResult r, Monitor m, IPAddress target, string localIp, bool vpn, string dns)
        {
            try { r.Net = PacketWalk.Read(m, target, localIp, vpn, dns); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("journey facts: " + e.Message); }   /* the check itself never fails because of it */
        }

        // ================================================================ The path story
        // Offline, AdeeboMeter can't look up AS numbers - but routers usually have names (reverse DNS), and the name says who runs
        // them. Where the owner changes, your traffic crossed from one network to another: that's a BGP peering / transit handoff.
        // Names are looked up only here, only for a check you started, through your normal DNS server.
        static readonly string[][] Carriers =
        {
            new[] { "rogers.com", "Rogers" }, new[] { "bell.ca", "Bell" }, new[] { "bell.net", "Bell" }, new[] { "telus.net", "TELUS" }, new[] { "telus.com", "TELUS" },
            new[] { "videotron.ca", "Videotron" }, new[] { "shawcable.net", "Shaw / Rogers" }, new[] { "cogentco.com", "Cogent" }, new[] { "ntt.net", "NTT" },
            new[] { "level3.net", "Lumen (Level 3)" }, new[] { "lumen.com", "Lumen" }, new[] { "he.net", "Hurricane Electric" }, new[] { "telia.net", "Arelion (Telia)" },
            new[] { "arelion.net", "Arelion" }, new[] { "zayo.com", "Zayo" }, new[] { "gtt.net", "GTT" }, new[] { "comcast.net", "Comcast" }, new[] { "alter.net", "Verizon" },
            new[] { "verizon-gni.net", "Verizon" }, new[] { "att.net", "AT&T" }, new[] { "cox.net", "Cox" }, new[] { "rr.com", "Charter Spectrum" }, new[] { "charter.com", "Charter Spectrum" },
            new[] { "1e100.net", "Google" }, new[] { "google.com", "Google" }, new[] { "amazonaws.com", "Amazon AWS" }, new[] { "msn.net", "Microsoft" },
            new[] { "microsoft.com", "Microsoft" }, new[] { "akamaitechnologies.com", "Akamai" }, new[] { "akamai.net", "Akamai" }, new[] { "cloudflare.com", "Cloudflare" },
            new[] { "fastly.net", "Fastly" }, new[] { "as6453.net", "Tata Communications" }, new[] { "tatacommunications.com", "Tata Communications" },
            new[] { "seabone.net", "Sparkle" }, new[] { "pccwglobal.net", "PCCW Global" }, new[] { "telstraglobal.net", "Telstra" }, new[] { "starlinkisp.net", "Starlink" },
            new[] { "github.com", "GitHub" }, new[] { "facebook.com", "Meta" }, new[] { "fbcdn.net", "Meta" }, new[] { "torix.ca", "TorIX (internet exchange)" },
            new[] { "ottix.net", "OttIX (internet exchange)" }, new[] { "equinix.com", "Equinix (exchange)" }, new[] { "de-cix.net", "DE-CIX (exchange)" }, new[] { "ams-ix.net", "AMS-IX (exchange)" }
        };
        static readonly string[][] Cities =
        {
            new[] { "yyz", "Toronto" }, new[] { "tor", "Toronto" }, new[] { "toronto", "Toronto" }, new[] { "yow", "Ottawa" }, new[] { "ott", "Ottawa" }, new[] { "ottawa", "Ottawa" },
            new[] { "yul", "Montreal" }, new[] { "mtl", "Montreal" }, new[] { "mon", "Montreal" }, new[] { "yvr", "Vancouver" }, new[] { "van", "Vancouver" }, new[] { "yyc", "Calgary" },
            new[] { "nyc", "New York" }, new[] { "jfk", "New York" }, new[] { "ewr", "Newark" }, new[] { "iad", "Washington DC" }, new[] { "ash", "Ashburn" }, new[] { "wdc", "Washington DC" },
            new[] { "ord", "Chicago" }, new[] { "chi", "Chicago" }, new[] { "dfw", "Dallas" }, new[] { "dal", "Dallas" }, new[] { "lax", "Los Angeles" }, new[] { "sjc", "San Jose" },
            new[] { "sfo", "San Francisco" }, new[] { "sea", "Seattle" }, new[] { "atl", "Atlanta" }, new[] { "mia", "Miami" }, new[] { "bos", "Boston" }, new[] { "den", "Denver" },
            new[] { "lhr", "London" }, new[] { "lon", "London" }, new[] { "fra", "Frankfurt" }, new[] { "ams", "Amsterdam" }, new[] { "par", "Paris" }, new[] { "cdg", "Paris" },
            new[] { "sin", "Singapore" }, new[] { "hkg", "Hong Kong" }, new[] { "nrt", "Tokyo" }, new[] { "tyo", "Tokyo" }, new[] { "syd", "Sydney" }, new[] { "dxb", "Dubai" },
            new[] { "bom", "Mumbai" }, new[] { "del", "Delhi" }, new[] { "dac", "Dhaka" }, new[] { "mrs", "Marseille" }
        };
        static readonly string[] TwoLevel = { "co.uk", "com.au", "net.au", "co.jp", "ne.jp", "co.nz", "com.br", "com.cn", "net.cn", "co.in", "net.in", "com.bd", "net.bd", "com.sg" };
        static readonly char[] LabelSplit = { '.', '-' };

        public static string OwnerOf(string ptr)
        {
            if (string.IsNullOrEmpty(ptr)) return null;
            var parts = ptr.TrimEnd('.').ToLowerInvariant().Split('.');
            if (parts.Length < 2) return null;
            string two = parts[parts.Length - 2] + "." + parts[parts.Length - 1];
            string dom = TwoLevel.Contains(two) && parts.Length >= 3 ? parts[parts.Length - 3] + "." + two : two;
            foreach (var c in Carriers) if (dom == c[0]) return c[1];
            return dom;
        }
        public static string CityOf(string ptr)
        {
            if (string.IsNullOrEmpty(ptr)) return null;
            var labels = ptr.ToLowerInvariant().Split(LabelSplit);
            foreach (var l in labels.Take(Math.Max(0, labels.Length - 2)))   /* skip the domain itself */
            {
                string t = Regex.Replace(l, @"[0-9]+$", "");
                foreach (var c in Cities) if (t == c[0]) return c[1];
            }
            return null;
        }
        public static string Kind(string ip)
        {
            IPAddress a; if (ip == null || !IPAddress.TryParse(ip, out a)) return "public";
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            var b = a.GetAddressBytes();
            if (b.Length == 16) return (b[0] & 0xFE) == 0xFC ? "private" : a.IsIPv6LinkLocal ? "linklocal" : "public";   /* fc00::/7 is a home or company network's own range */
            if (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)) return "private";
            if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return "cgnat";
            if (b[0] == 169 && b[1] == 254) return "linklocal";
            return "public";
        }
        static Dictionary<string, string> Ptrs(IEnumerable<string> ips)
        {
            var tasks = ips.Distinct().Select(ip => Task.Factory.StartNew(() =>
            {
                try { var h = Native.PtrName(ip); return Tuple.Create(ip, h != "" ? h : null); }
                catch { return Tuple.Create(ip, (string)null); }
            })).ToArray();
            try { Task.WaitAll(tasks, 3000); } catch (AggregateException) { }
            return tasks.Where(t => t.Status == TaskStatus.RanToCompletion && t.Result.Item2 != null).ToDictionary(t => t.Result.Item1, t => t.Result.Item2);
        }
        // Initial TTL guess: replies start at 64 (Linux, most servers), 128 (Windows) or 255 (network gear).
        static int ReplyTtl(IPAddress target)
        {
            try { using (var p = new Ping()) { var rep = p.Send(target, 1000); return rep.Status == IPStatus.Success && rep.Options != null ? rep.Options.Ttl : -1; } }
            catch { return -1; }
        }

        static string[] Row(params string[] v) { return v; }
        // Ask a public resolver the same question. Different answers are usually a CDN picking a nearby server;
        // "blocked" answers (0.0.0.0, 127.x, NXDOMAIN while the public resolver finds it) mean a filter is in the way.
        // It sends the name you typed to a public resolver - so an IT policy that turns online lookups off turns this off too,
        // and the card says where the name went.
        // "your DNS blocks it" needs an answer from your DNS: a lookup that timed out or failed (1460, SERVFAIL...) blocked nothing
        internal static bool DnsSaidNo(int rc) { return rc == 0 || rc == 9003 || rc == 9501; }   /* no error, no such name, no records of this kind */
        static void CompareDns(DestResult r, string host, List<string> mine, Monitor m, int rc, bool none = false)
        {
            // IT turned online lookups off: the name stays inside - the second opinion is your own DNS server, asked directly
            // (past Windows' cache and the hosts file): it still shows a stale cache, a hosts-file entry or a VPN name rule
            if (Policy.NoOnline)
            {
                string own; lock (m.L) own = m.DnsServer; IPAddress oa;
                if (!IPAddress.TryParse(own ?? "", out oa)) { r.AddCard("DNS SECOND OPINION", new List<string[]> { Row("Your DNS server", "not known - and online lookups are turned off by your IT team, so no public resolver is asked") }); return; }
                string oerr; var direct = DnsAsk.Ask(host, own, 2500, out oerr);
                if (oerr != "") { r.AddCard("DNS SECOND OPINION", new List<string[]> { Row("Your DNS server (" + own + ")", "didn't answer when asked directly (" + oerr + ")", "1") }); return; }
                var dIps = direct.Where(x => x != "NXDOMAIN").ToList(); bool dNx = direct.Count == 1 && direct[0] == "NXDOMAIN";
                bool agree = mine.Intersect(dIps).Any() || (mine.Count == 0 && dIps.Count == 0);
                // rotating answers (CDNs, round-robin) are normal; only a blocking or private answer the server doesn't give is a flag
                IPAddress mp; bool odd = !agree && mine.Count > 0 && mine.All(ip => ip == "0.0.0.0" || ip.StartsWith("127.", StringComparison.Ordinal) || (IPAddress.TryParse(ip, out mp) && IspReport.Private(mp))) && dIps.Count > 0 && !dIps.All(ip => { IPAddress dp; return IPAddress.TryParse(ip, out dp) && IspReport.Private(dp); });
                r.AddCard("DNS SECOND OPINION", new List<string[]> { Row("Your DNS server (" + own + "), asked directly", dNx ? "no such name" : string.Join(", ", dIps.Take(3))), Row("Verdict", agree ? "same answer as this PC got" : odd ? "this PC got a blocking or private answer its DNS server doesn't give - the hosts file, a stale cache or a VPN name rule" : "different answer (usually a nearby CDN server or round-robin - normal)", agree ? "0" : odd ? "1" : "3"), Row("Public resolver", "not asked - online lookups are turned off by your IT team (AdeeboMeter.policy)") });
                return;
            }
            string err; var pub = DnsAsk.Ask(host, "1.1.1.1", 2500, out err);
            if (err != "") pub = DnsAsk.Ask(host, "8.8.8.8", 2500, out err);
            if (err != "") { r.AddCard("DNS SECOND OPINION", new List<string[]> { Row("Public resolver", "couldn't ask (" + err + ") - the network may only allow its own DNS") }); return; }
            bool pubNx = pub.Count == 1 && pub[0] == "NXDOMAIN"; var pubIps = pub.Where(x => x != "NXDOMAIN").ToList();
            bool blocked = mine.Count > 0 && mine.All(ip => ip == "0.0.0.0" || ip.StartsWith("127.", StringComparison.Ordinal)) && pubIps.Count > 0;
            bool missing = mine.Count == 0 && pubIps.Count > 0 && DnsSaidNo(rc), silent = mine.Count == 0 && pubIps.Count > 0 && !missing;
            bool same = mine.Intersect(pubIps).Any();
            bool v6only = mine.Count == 0 && pubIps.Count == 0 && !pubNx;   /* only IPv6 addresses (AAAA): this second opinion compares IPv4 answers */
            string verdict = v6only ? (none ? "no address on either side - the name has none" : "no IPv4 address on either side - an IPv6-only name, nothing to compare") : silent ? (rc == 9002 || rc == 9005 ? "your DNS reported an error" : "your DNS didn't answer") + "; a public resolver knows the name - it's your DNS server, not the site" : blocked || missing ? "your DNS blocks this name" : pubNx && mine.Count == 0 ? "no DNS knows this name - check the spelling" : pubNx ? "public DNS doesn't know it (internal name?) - nothing to compare" : same ? "same answer - nothing fishy" : "different answer (usually a nearby CDN server)";
            r.AddCard("DNS SECOND OPINION", new List<string[]> { Row("Public resolver (1.1.1.1)", pubNx ? "no such name" : string.Join(", ", pubIps.Take(3))), Row("Verdict", verdict, v6only ? "3" : blocked || missing || (pubNx && mine.Count == 0) ? "2" : silent ? "1" : pubNx ? "3" : same ? "0" : "1") });   /* 17 Dec (T12-23): "no such name" is never green */
            var f = r.Findings ?? new List<string[]>();
            if (blocked || missing) f.Add(Row("Your DNS answered " + (missing ? rc == 9003 ? "'no such name'" : "'no address'" : string.Join(", ", mine.Take(2))) + ", but a public resolver finds " + string.Join(", ", pubIps.Take(2)) + ". Something is filtering names - a DNS blocker (like AdGuard), a corporate filter, or the VPN's DNS.", "2"));
            else if (!same && !pubNx && mine.Count > 0) f.Add(Row("Your DNS and a public resolver gave different addresses. That's normal for big sites (each DNS gets a nearby server). If the TLS check below passes, the answer is genuine - certificates can't be faked that easily.", "-1"));
            r.Findings = f;
        }

        // each hop's delay, no higher than any hop after it: a router slow to answer for itself isn't a delay on the way (PathTools.Flags' rule)
        internal static double[] Floor(List<Tuple<string, double, int>> hops, int upto)
        {
            var f = new double[Math.Max(0, upto + 1)]; double low = double.MaxValue; for (int i = upto; i >= 0; i--) { if (hops[i].Item1 != null) low = Math.Min(low, hops[i].Item2); f[i] = low; } return f;
        }

        public static void Story(DestResult r, IPAddress target, List<Tuple<string, double, int>> hops, int last, string localIp, bool viaVpn, int mtu, string tcpErr, double tcpMs, double tcpFailMs, double pingAvg, int port, Dictionary<string, string> names = null, List<int> multi = null)
        {
            var seg = new List<string[]>(); var find = new List<string[]>(r.Findings ?? new List<string[]>());   /* keep what earlier steps found (DNS) */
            int upto = last >= 0 ? last : Math.Min(hops.Count, 15) - 1;
            while (upto >= 0 && hops[upto].Item1 == null) upto--;
            var answered = hops.Take(upto + 1).Where(h => h.Item1 != null).Select(h => h.Item1).ToList();
            var ptr = names ?? Ptrs(answered); r.Names = ptr;
            Func<string, string> P = ip => { string v; return ip != null && ptr.TryGetValue(ip, out v) ? v : null; };
            Func<double, string> ms = v => v.ToString("0", CultureInfo.CurrentCulture) + " ms";

            // 1. walk the hops into segments
            seg.Add(new[] { "Your PC", localIp == "" ? "this laptop" : localIp, "you" });
            string curKey = null; int curFirst = -1, curCount = 0; double curStart = 0, curEnd = 0; string curCity = null, curCityEnd = null;
            Action flush = delegate
            {
                if (curKey == null) return;
                string kind = curKey == "Your network" ? "lan" : curKey == "Carrier-grade NAT" ? "cgnat" : curKey == "Unnamed routers" ? "hidden" : "net";
                string sub = curCount + (curCount == 1 ? " hop" : " hops") + (curEnd > curStart + 1 ? " · +" + ms(curEnd - curStart) : "") + (curCity != null ? " · " + curCity + "?" + (curCityEnd != null && curCityEnd != curCity ? " → " + curCityEnd + "?" : "") : curCityEnd != null ? " · " + curCityEnd + "?" : "");
                seg.Add(new[] { curKey, sub, kind, (curFirst + 1).ToString(CultureInfo.InvariantCulture) });
            };
            double prevMs = 0, prevFloor = 0; int prevAt = 0; string bigFrom = null, bigTo = null; double bigJump = 0; var homes = new List<string>(); bool mesh = Kind(target.ToString()) == "cgnat", inside = mesh || Kind(target.ToString()) != "public"; var base0 = Floor(hops, upto); bool sawCgnat = false, sawPublic = false, byName = false; int silentMid = 0;
            for (int i = 0; i <= upto; i++)
            {
                var h = hops[i];
                if (h.Item1 == null) { if (i < upto) silentMid++; continue; }
                string kind = Kind(h.Item1), name = P(h.Item1), owner;
                if (kind == "private" || kind == "linklocal") { owner = sawPublic ? "Unnamed routers" : "Your network"; if (!sawPublic) homes.Add(h.Item1); }
                else if (kind == "cgnat" && (mesh || viaVpn)) owner = "Unnamed routers";   /* a mesh VPN (Tailscale) uses the same range: not your provider's */
                else if (kind == "cgnat") { owner = "Carrier-grade NAT"; sawCgnat = true; }
                else { sawPublic = true; owner = OwnerOf(name) ?? "Unnamed routers"; if (owner != "Unnamed routers") byName = true; }
                if (i == last) owner = OwnerOf(name) ?? "Destination";
                if (owner != curKey)
                {
                    if (curKey != null && owner != "Unnamed routers" && curKey != "Unnamed routers" && curKey != "Your network" && curKey != "Carrier-grade NAT" && owner != "Destination")
                        find.Add(new[] { "Handoff at hop " + (i + 1) + ": " + curKey + " → " + owner + ". Two networks meet here - this is where BGP decides your route (peering or paid transit).", "-1" });
                    flush(); curKey = owner; curFirst = i; curCount = 0; curStart = prevMs; curCity = null; curCityEnd = null;
                }
                curCount++; curEnd = h.Item2; string cty = CityOf(name); if (curCity == null) curCity = cty; else if (cty != null) curCityEnd = cty;
                if (prevFloor > 0 && base0[i] - prevFloor > bigJump) { bigJump = base0[i] - prevFloor; bigFrom = prevAt + ""; bigTo = (i + 1) + ""; }
                prevMs = h.Item2; prevFloor = base0[i]; prevAt = i + 1;   /* the previous hop that answered: each jump is measured where it happens, and only what stays (Floor) */
            }
            flush();
            if (last < 0) seg.Add(Row("Destination", "didn't answer the trace", "dest", ""));
            else seg[seg.Count - 1][2] = "dest";

            // 2. what's in the way
            bool localPrivate = Kind(localIp) == "private";
            if (viaVpn) find.Add(Row("Tunnel: your traffic is wrapped in the VPN. The routers inside the tunnel are invisible from here; the first hops you see are on the company side.", "-1"));
            // a target inside (a NAS, a company server) is reached without any NAT. Two home-type routers in a row are most likely two of your own; a second
            // private router of another kind is as often the provider's or the company's own network (1 Jan 2027, leaf net)
            string second = homes.Count > 1 ? homes[1] : ""; bool nat2 = second.StartsWith("192.168.", StringComparison.Ordinal) && homes[0].StartsWith("192.168.", StringComparison.Ordinal) && second.Substring(0, second.LastIndexOf('.')) != homes[0].Substring(0, homes[0].LastIndexOf('.'));
            if (inside) { }
            else if (localPrivate && nat2 && !viaVpn) find.Add(new[] { "Double NAT, most likely: two routers with home addresses (" + homes[0] + ", " + second + ") before the internet - usually your provider's modem plus your own router. It works, but can upset VPNs, games and calls.", "1" });
            else if (localPrivate && second != "" && !viaVpn) find.Add(new[] { "Double NAT may be here: " + homes.Count + " routers with private addresses before the internet. It can be your provider's modem plus your own router, or just how the provider's or company's own network is built - the addresses can't tell.", "3" });
            else if (localPrivate && !viaVpn) find.Add(new[] { "NAT: your router swaps your private address (" + localIp + ") for its public one on the way out. Normal for home and office networks.", "0" });
            if (sawCgnat) find.Add(Row("Carrier-grade NAT: your provider shares one public address between many customers (100.64.x.x hops). Outgoing traffic is fine; nobody can reach you directly.", "1"));
            if (mtu > 0 && mtu < 1500)
                find.Add(new[] { mtu == 1492 ? "Packet size 1492: a PPPoE link (typical for DSL / fibre logins) - 8 bytes of wrapping." : mtu >= 1400 ? "Packet size " + mtu + ": something on the path wraps your traffic (VPN, tunnel or LTE / satellite link)." : mtu >= 1280 ? "Packet size " + mtu + ": a tunnel on the path wraps your traffic (VPN, or several wrappings). Small, but it works." : "Packet size " + mtu + ": several layers of tunnels on the path - big packets get split or dropped.", mtu >= 1280 ? "-1" : "1" });
            if (multi != null && multi.Count > 0)
            {
                var hs = multi.Where(h => h <= upto + 1).OrderBy(h => h).ToList();
                if (hs.Count > 0) find.Add(Row((hs.Count == 1 ? "Hop " + hs[0] + " answered" : "Hops " + string.Join(", ", hs) + " answered") + " from different routers on each try: the network spreads traffic over parallel links (ECMP load balancing). Normal for big networks - but it means each connection may take a slightly different road.", "-1"));
            }
            if (silentMid > 0) find.Add(new[] { silentMid + (silentMid == 1 ? " router" : " routers") + " on the way stayed silent. Normal - many routers don't answer traceroute, and it doesn't slow your traffic.", "-1" });
            if (bigJump >= 30 && bigFrom != null) find.Add(new[] { "Most of the delay (+" + ms(bigJump) + ") is added between hop " + bigFrom + " and " + bigTo + " - usually distance (a long fibre run or an ocean), sometimes a busy link.", bigJump >= 100 ? "1" : "-1" });

            // firewalls
            if (tcpErr == "refused" && !double.IsNaN(pingAvg) && tcpFailMs > 0 && tcpFailMs < pingAvg * 0.5)
                find.Add(new[] { "The 'no' came back in " + ms(tcpFailMs) + ", but the server is " + ms(pingAvg) + " away. Something closer than the server rejected port " + port + " - most likely a firewall or proxy on the way.", "2" });
            else if (tcpErr == "refused" && !double.IsNaN(pingAvg) && tcpFailMs > 0) find.Add(new[] { "Port " + port + " was refused: nothing listens there, or a firewall on the way turned it down. Windows takes too long to report a refusal for the timing to tell which.", "1" });
            else if (tcpErr == "refused") find.Add(new[] { "Port " + port + " was refused - by the server, or by a firewall that rejects instead of dropping (ping is blocked, so the timing can't tell which).", "1" });
            else if (tcpErr == "timeout" && last >= 0) find.Add(new[] { "The server answers ping, but port " + port + " gets silence - a firewall is quietly dropping that port.", "2" });
            else if (tcpErr == "timeout") find.Add(new[] { "Silence on port " + port + " and the trace never reached the server - it's down, or a firewall hides it completely.", "2" });
            else if (last < 0 && tcpMs > 0) find.Add(Row("The trace stops before the server, yet your port connects fine: a firewall near the server blocks traceroute but lets real traffic through.", "0"));

            // return path
            if (last >= 0 && names == null)
            {
                int ttl = ReplyTtl(target); r.BackTtl = Math.Max(0, ttl);
                if (ttl > 0)
                {
                    int init = ttl <= 64 ? 64 : ttl <= 128 ? 128 : 255, back = init - ttl + 1, fwd = last + 1;
                    string os = init == 64 ? "Linux / most servers" : init == 128 ? "Windows" : "network equipment";
                    if (Math.Abs(back - fwd) >= 3) find.Add(new[] { "The way back is different: " + fwd + " hops there, about " + back + " hops back. Internet routes are often one-way streets - normal, but it means a trace only shows half the story.", "-1" });
                    find.Add(new[] { "The reply started life with TTL " + init + " - the far end looks like " + os + ".", "-1" });
                }
            }
            // IDEA-001: who runs each part comes from the routers' own names - say so, it isn't an ownership record
            if (byName) find.Add(Row("Who runs each part is read from the routers' names (reverse DNS) - a good guess, not an ownership (ASN) record.", "-1"));
            r.Story = seg; r.Findings = find;
        }

        // Windows' TLS 1.3 client arrived with Windows 11 / Server 2022 (build 20348+); older builds get TLS 1.2 only.
        internal static bool Tls13Client()
        {
#if LINUX
            return true;
#endif
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                { int b; return k != null && int.TryParse(k.GetValue("CurrentBuildNumber") as string, out b) && b >= 20348; }
            }
            catch { return false; }
        }

        static string ProtoName(SslProtocols p)
        {
            int v = (int)p;
            if (v == 12288) return "TLS 1.3"; if (v == 3072) return "TLS 1.2"; if (v == 768) return "TLS 1.1"; if (v == 192) return "TLS 1.0";
            return p.ToString();
        }
        // IDEA-001: ping loss at the destination while its port connected cleanly is the server rationing its ping replies - not a
        // problem with your connection. It's only worth a look when TCP struggled too; all lost (95%+) is the trace's own "dark" case.
        internal static int EndLossLevel(int lossPct, int tcpLevel) { return lossPct <= 0 ? 0 : tcpLevel == 0 && lossPct < 95 ? 0 : 1; }
        internal static string EndLossNote(int lossPct, int tcpLevel) { return lossPct > 0 && lossPct < 95 && tcpLevel == 0 ? " - likely its ping replies are rationed: the connection to it was clean" : ""; }   /* 19 Dec (H4-12): said as likely, a few lost replies could be real */
        static void Finish(DestResult r, int level, string verdict) { r.Verdict = verdict; r.Level = level; r.Running = -1; }   /* Run() marks it done */

        static void Who(DestResult r, Monitor m, List<IPAddress> addrs)
        {
            try
            {
                var set = new HashSet<string>(addrs.Select(a => a.ToString()));
                var who = m.Connections(false).Where(c => set.Contains(c.RemoteIp)).GroupBy(c => c.Proc).Select(g => new[] { g.Key, g.Count() + " connection" + (g.Count() > 1 ? "s" : "") }).ToList();
                if (who.Count == 0) who.Add(Nobody);
                r.AddCard("WHO'S TALKING TO IT", who);
            }
            catch { }
        }

        static int QueryAll(string host, short type, List<IPAddress> into)
        {
#if LINUX
            return Nix.Addresses(host, type == 28, into);
#endif
            IntPtr res; int rc = Native.DnsQuery(host, type, 0x8, IntPtr.Zero, out res, IntPtr.Zero);
            if (rc != 0 || res == IntPtr.Zero) { if (res != IntPtr.Zero) Native.DnsRecordListFree(res, 1); return rc; }
            try
            {
                int P = IntPtr.Size, typeOff = 2 * P, dataOff = 2 * P + 16;
                for (IntPtr r = res; r != IntPtr.Zero; r = Marshal.ReadIntPtr(r, 0))
                {
                    int t = Marshal.ReadInt16(r, typeOff) & 0xFFFF;
                    if (t == 1) into.Add(new IPAddress((uint)Marshal.ReadInt32(r, dataOff)));
                    else if (t == 28) { var b = new byte[16]; Marshal.Copy(r + dataOff, b, 0, 16); into.Add(new IPAddress(b)); }
                }
            }
            finally { Native.DnsRecordListFree(res, 1); }
            return 0;
        }

        static int DfPing(IPAddress ip, int payload)   /* 1 passed, 0 something said "too big", -1 no answer */
        {
            // hunt-5: a size counts as too big only when two tries both fail - one lost packet isn't a smaller path MTU
            for (int k = 0; k < 2; k++)
                try { using (var p = new Ping()) { var r = p.Send(ip, 1000, new byte[payload], new PingOptions(64, true)); if (r.Status == IPStatus.Success) return 1; if (r.Status == IPStatus.PacketTooBig) return 0; } }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return -1;
        }

        // hop -> (address, avg ms, loss %)
        static List<Tuple<string, double, int>> Trace(IPAddress target, int maxHops) { return Trace(target, maxHops, null); }
        public static List<Tuple<string, double, int>> TraceHops(IPAddress target, int maxHops) { return Trace(target, maxHops, null); }
        // multi: hop numbers (1-based) that answered from more than one router across the rounds = load-balanced paths (ECMP)
        static List<Tuple<string, double, int>> Trace(IPAddress target, int maxHops, List<int> multi)
        {
            var tasks = new List<Task<Tuple<string, double, int>>>();
            for (int ttl = 1; ttl <= maxHops; ttl++)
            {
                int t = ttl;
                tasks.Add(Task.Factory.StartNew(() =>
                {
                    string addr = null; double sum = 0; int got = 0; var seen = new HashSet<string>();
                    for (int i = 0; i < 3; i++)
                    {
                        try
                        {
                            using (var p = new Ping())
                            {
                                var sw = Stopwatch.StartNew(); var rep = p.Send(target, 1000, new byte[32], new PingOptions(t, true)); double ms = sw.Elapsed.TotalMilliseconds;
                                if (rep.Status == IPStatus.TtlExpired || rep.Status == IPStatus.Success) { addr = rep.Address.ToString(); seen.Add(addr); sum += ms; got++; }
                            }
                        }
                        catch { }
                    }
                    if (seen.Count > 1 && multi != null) lock (multi) multi.Add(t);
                    return Tuple.Create(addr, got > 0 ? sum / got : 0, (3 - got) * 100 / 3);
                }, TaskCreationOptions.LongRunning));
            }
            Task.WaitAll(tasks.ToArray(), 6000);
            return tasks.Select(x => x.Status == TaskStatus.RanToCompletion ? x.Result : Tuple.Create((string)null, 0.0, 100)).ToList();
        }

        public static string ProxyInfo()
        {
            try
            {
                var px = ProxyReg.Get();   /* T150-4: the effective setting */
                if (!px.Read) return "?";
                if (px.Pac != "") return "PAC " + Draw.Trunc(px.Pac, 30);
                if (px.On && px.Server != "") return Draw.Trunc(px.Server, 30);
                return "none (direct)";
            }
            catch { return "?"; }
        }
    }
}
