// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Outages › Where's the break? (5 Dec 2026, Adeeb's go): one press walks out from this PC and names the first step that fails -
//   this PC (a connection up) → your router (ping) → your provider (the first public router on the way out, by TTL) →
//   name lookups (one name through your DNS) → big sites (three public servers by address, a TCP connect on 443 - no DNS needed) →
//   your apps' servers (the busiest addresses My Internet saw, a TCP connect to their port).
// Every step runs (a router that ignores ping isn't the break if the internet answers); the verdict is read from all of them.
// About 10-15 s at most. Only when pressed; nothing about this PC is sent - the only traffic is the probes themselves.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    sealed class BreakResult
    {
        public static readonly string[] Icons = { "windows", "home", "route", "search", "world", "app" };
        public readonly int[] Lv = { -1, -1, -1, -1, -1, -1 };   /* -1 waiting, -2 running, 0 fine, 1 note, 2 failed, 3 skipped */
        public readonly string[] Val = { "", "", "", "", "", "" };
        public volatile int BreakAt = -1, Level = -1; public volatile bool Done, Proxied, Captive, Others, VpnPart;   /* VpnPart: the internet isn't seen going through the VPN */   /* Others: a company's network - its people restart the router, not you (Whose) */
        public volatile bool Sure; public volatile string Basis = "";   /* IDEA-001: Confirmed (a direct test proved it) or Likely, and what the verdict rests on */   /* Proxied: direct ways out blocked, the web works through the system proxy; Captive: a sign-in page answers instead of the internet */ public volatile string Verdict = "", Why = ""; public DateTime At = DateTime.Now;
    }

    static class BreakCheck
    {
        // the big sites: public servers reached by address, so a DNS failure can't hide whether the internet itself answers
        static readonly string[] Big = { "1.1.1.1", "8.8.8.8", "9.9.9.9" }, Big6 = { "2606:4700:4700::1111", "2001:4860:4860::8888" };   /* IPv6 too: an IPv6-only network isn't "broken" */

        public static void Run(Monitor m, BreakResult r, List<MyNet.Addr> apps, Action changed) { Run(m, r, apps, changed, null); }
        // 19 Dec (T11-5): Stop is heard between the steps (and between the TTL probes) - nothing more is sent after it
        public static void Run(Monitor m, BreakResult r, List<MyNet.Addr> apps, Action changed, Func<bool> stop)
        {
            string ad, kind, gw, dns; bool vpn; lock (m.L) { ad = m.Adapter; kind = m.AdapterKind; gw = m.Gateway != "" ? m.Gateway : m.Gateway6; dns = m.DnsServer; vpn = m.VpnUp; }
            Action<int, int, string> set = (i, lv, v) => { r.Lv[i] = lv; r.Val[i] = v; changed(); };
            Func<int, bool> halted = from => { if (stop == null || !stop()) return false; for (int j = from; j < 6; j++) { r.Lv[j] = 3; r.Val[j] = "stopped"; } changed(); return true; };

            r.Others = Whose.Others(m); r.VpnPart = m.VpnWay != 1; if (m.VpnWay == 0) vpn = false;   /* a split VPN carries company traffic only: a dead internet isn't its doing */
            // 1. this PC
            set(0, -2, "");
            bool noWay = ad == "" && Monitor.RealNicUp();   /* 22 Dec: an adapter is up, only the way out is missing - that is the router step's to say, not "no adapter" */
            if (ad == "" && !noWay) { set(0, 2, "no network connection is up"); for (int i = 1; i < 6; i++) set(i, 3, "skipped"); Verdict(r, vpn); changed(); return; }
            set(0, 0, (noWay ? "connected" : kind) + (vpn ? " · VPN on" : ""));
            bool v6only; lock (m.L) v6only = m.Gateway == "" && m.Gateway6 != "";

            if (halted(1)) { Verdict(r, vpn); changed(); return; }
            // 2. your router: the best of three pings
            set(1, -2, "");
            if (gw == "") set(1, 2, "no router (no default gateway)");
            else { double best = Best(3, () => Monitor.PingMs(gw)); set(1, double.IsNaN(best) ? 1 : 0, double.IsNaN(best) ? gw + " · doesn't answer ping" : gw + " · " + best.ToString("0", CultureInfo.InvariantCulture) + " ms"); }

            if (halted(2)) { Verdict(r, vpn); changed(); return; }
            // 3. your provider: the first public router on the way out (TTL 2, 3, ... toward a big public server)
            set(2, -2, "");
            if (v6only) set(2, 3, "IPv6-only network - not traced");
            else try
            {
                string hop = ""; long rtt = -1; var far = IPAddress.Parse(Big[0]);
                for (int ttl = 1; ttl <= 6 && hop == "" && !(stop != null && stop()); ttl++)
                {
                    var e = Icmp.Echo(far, 32, ttl, false, 1000, false);
                    if (e.From != "" && Online.Shareable(e.From) && (e.Status == Icmp.TtlExpired || e.Status == Icmp.Ok)) { hop = e.From; rtt = e.Rtt; }
                }
                set(2, hop == "" ? 1 : 0, hop == "" ? "no router on the way answered" : hop + " · " + Math.Max(1, rtt).ToString(CultureInfo.InvariantCulture) + " ms");
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; set(2, 3, "couldn't send the probe here"); }

            if (halted(3)) { Verdict(r, vpn); changed(); return; }
            // 4. name lookups: one well-known name asked of your DNS server itself - not Windows' cache, which would answer
            // from memory while the server is down (review 5 Dec); no server known: Windows' own lookup
            set(3, -2, "");
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); bool ok = false;
                // hunt 19 H4-4: every DNS server this PC uses is asked (Windows falls over to the second) - one answering is enough;
                // H4-5: "no such name" for a name that exists is not an answer
                var srvs = DnsServers(dns); string answered = "";
                foreach (var srv in srvs) { string err; var a = DnsAsk.Ask("www.microsoft.com", srv, 3000, out err); if (DnsAsk.Answered(a)) { ok = true; answered = srv; break; } }
                if (answered != "") dns = answered;
                else try   /* 1 Jan 2027: Windows itself has the last word - with encrypted or a VPN's DNS the servers stay silent while every site opens */ { var t = Task.Factory.StartNew(() => Dns.GetHostAddresses("www.microsoft.com")); ok = t.Wait(3000) && t.Result.Length > 0; } catch (AggregateException) { ok = false; }
                if (ok && answered == "") dns = "";   /* not that server's answer */
                set(3, ok ? 0 : 2, ok ? sw.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms" + (dns != "" ? " · " + dns : "") : "no answer" + (dns != "" ? " from " + dns : ""));
            }

            if (halted(4)) { Verdict(r, vpn); changed(); return; }
            // 5. big sites: by address (IPv4 and IPv6), a TCP connect on 443; none answers: the system proxy may still carry the web
            set(4, -2, "");
            {
                var all = Big.Concat(Big6).ToArray(); var ms = all.AsParallel().AsOrdered().Select(b => TcpMs(IPAddress.Parse(b), 443)).ToList();
                int ok4 = ms.Take(Big.Length).Count(v => !double.IsNaN(v)), ok6 = ms.Skip(Big.Length).Count(v => !double.IsNaN(v)), ok = ok4 + ok6;
                string best = ok > 0 ? " · best " + ms.Where(v => !double.IsNaN(v)).Min().ToString("0", CultureInfo.InvariantCulture) + " ms" : "";
                if (ok > 0) set(4, ok4 == Big.Length || ok6 == Big6.Length ? 0 : 1, "IPv4 " + ok4 + " of " + Big.Length + " · IPv6 " + ok6 + " of " + Big6.Length + best);
                else if (!Policy.NoOnline && ThroughProxy()) { r.Proxied = true;   /* 19 Dec (T37-1): no fetch when IT turned online lookups off */ set(4, 1, "direct blocked · the web works through the proxy"); }
                else set(4, 2, "none of " + all.Length + " answers");
                // a sign-in page (hotel, airport, guest Wi-Fi): Windows' own test page comes back as something else, or redirects
                // 19 Dec PC review: asked whenever names work (as 1.1.8 did) - hotel portals often let any TCP connect on 443 through,
                // so the big sites "answer"; then only strong evidence (a redirect or a form) counts, a bare page may be a block page (H4-6)
                if (r.Lv[3] == 0 && Cfg.Portal && !Policy.NoOnline && IsSignIn(SignInPage(), r.Lv[4] == 0)) { r.Captive = true;   /* T37-1: the sign-in look honours its switch */ set(4, 2, "a sign-in page answers instead"); }
            }

            if (halted(5)) { Verdict(r, vpn); changed(); return; }
            // 6. your apps' servers: the busiest addresses My Internet saw
            set(5, -2, "");
            var mine = (apps ?? new List<MyNet.Addr>()).Where(a => Online.Shareable(a.Ip) && a.Port > 0).OrderByDescending(a => a.Open).Take(3).ToList();   /* 19 Dec (H4-21): servers in use now first - not one an app left long ago */
            if (mine.Count == 0) set(5, 3, "open Internet traffic first, so it knows them");
            else if (r.Proxied || r.Captive) set(5, 3, "skipped - direct connections don't get out here");
            else
            {
                var res = mine.AsParallel().AsOrdered().Select(   /* 20 Dec: in the same order as mine - res[i] named the wrong app */a => { IPAddress ip; return IPAddress.TryParse(a.Ip, out ip) ? TcpMs(ip, a.Port) : double.NaN; }).ToList();
                int ok = res.Count(v => !double.IsNaN(v));
                set(5, ok == mine.Count ? 0 : ok > 0 ? 1 : 2, ok + " of " + mine.Count + " answer" + (ok < mine.Count ? " · " + string.Join(", ", mine.Where((a, i) => double.IsNaN(res[i])).Select(a => a.App == "?" ? a.Ip : a.App).Distinct()) + " didn't" : ""));
            }
            Verdict(r, vpn); SameColour(r, m.Sit, kind == "Wi-Fi"); changed();
        }
        // the way out works, yet Home sees a slow or losing line right now: the same colour here, and what it is
        internal static void SameColour(BreakResult r, Situation.Result sit, bool wifi = false)
        {
            if (sit != null && !r.Proxied && !r.Captive && ComesAndGoes(r, sit)) return;
            /* one unanswered look, while Home's own lookups aren't failing: likely, not proven */
            if (sit != null && r.BreakAt == 3 && !r.Proxied && !r.Captive && !sit.NoWayOut && !sit.Has(Situation.Kind.NamesDown) && (!sit.NoNames || sit.Doubt)) r.Sure = false;
            if (sit != null && sit.Out && !sit.NetFault && r.BreakAt < 0 && r.Level == 0) { r.Level = 3; r.Why = (SituationNow.DoubtText(sit) + " " + r.Why).Trim(); return; }   /* the outage, by its time: Home is grey for it */
            if (sit == null || r.BreakAt >= 0 || r.Level < 0 || r.Level > 1) return;
            var f = sit.Found.FirstOrDefault(z => z.Lv > 0 && z.P != Situation.Part.Pc && z.K != Situation.Kind.WifiLow); if (f == null || sit.NoWayOut) return;
            string said = SituationNow.Plain(f, wifi); if (said == "") return;
            r.Level = Math.Max(r.Level, f.Lv); r.Verdict = L.T("The way out works, but not well"); r.Why = (said + " " + r.Why).Trim(); r.Sure = f.S == Situation.Sure.Confirmed; r.Basis = L.T("measured over the last minutes");
        }

        // a name server that answers one time and not the next: this one question proves neither. Said as what it is, in Home's colour, and never as Confirmed
        static bool ComesAndGoes(BreakResult r, Situation.Result sit)
        {
            if (sit.NoWayOut || r.Lv[4] != 0 && r.Lv[4] != 1 || r.BreakAt >= 0 && r.BreakAt != 3) return false; bool answered = r.Lv[3] == 0 || r.Lv[3] == 1;
            var f = sit.Get(Situation.Kind.NamesSlow); if (f != null && f.Sent == 0) f = null; var down = sit.Get(Situation.Kind.NamesDown);
            if (f == null && !(answered && down != null || sit.NamesLately && !sit.NetFault)) return false;
            if (f != null && sit.Found.Any(z => z != f && z.Lv > f.Lv && z.P != Situation.Part.Pc)) return false;   /* something worse is said first */
            r.Verdict = L.T("Finding website addresses comes and goes"); r.Level = f != null ? f.Lv : down != null ? down.Lv : 3; r.Sure = false;
            r.Why = f != null ? SituationNow.Names(f) : L.T(answered ? "Your DNS server answered this time, but not a few minutes ago." : "Your DNS server didn't answer just now, and it failed a few minutes ago too. In between it worked."); r.Basis = L.T("measured over the last minutes"); return true;
        }

        // read all six steps into one answer: where it breaks, and why that's the place
        static string NoNames(BreakResult r) { return L.T(r.Others ? "The internet works, but website addresses can't be found because the DNS server isn't answering. Tell whoever runs this network." : "The internet works, but website addresses can't be found because your DNS server isn't answering. Restart the router, or try another DNS server."); }
        public static void Verdict(BreakResult r, bool vpn)
        {
            int[] l = r.Lv;
            if (r.Val.Any(v => v == "stopped")) { Say(r, -1, 3, L.T("Stopped"), L.T("Stopped before it finished - nothing more was sent.")); r.Done = true; return; }   /* T11-5: never a break named from steps that didn't run */
            if (l[0] == 2) Say(r, 0, 2, L.T("Break at: this PC"), L.T("No network connection is up - Wi-Fi off, the cable out, or the adapter turned off."));
            else if (r.Captive) Say(r, 4, 2, L.T("A sign-in page is waiting"), L.T("This network wants you to sign in first (hotel, airport, guest Wi-Fi). Open a browser - the page should appear."));
            else if (r.Proxied && l[3] == 2) Say(r, 3, 1, L.T("The web works through the proxy - name lookups don't"), L.T("Browsers get out through the company proxy, but this PC's DNS server doesn't answer, so apps that don't use the proxy can't find their servers."));
            else if (r.Proxied) Say(r, -1, 0, L.T("No break - this network goes out through a proxy"), L.T("Direct connections are blocked here; the web works through the proxy, as on many company networks."));
            else if (l[4] == 0 || l[4] == 1)
            {
                if (l[3] == 2) Say(r, 3, 2, L.T("Break at: name lookups"), NoNames(r));
                else if (l[5] == 2) Say(r, 5, 1, L.T("Your connection works - those servers don't answer"), L.T("Your way out works. The other end has a problem, or something blocks it."));
                else Say(r, -1, l[4] == 1 || l[3] == 1 ? 1 : 0, L.T("No break - the way out works"), l[1] == 1 || l[2] == 1 ? L.T("Some routers on the way don't answer ping - that's normal.") : "");
            }
            else if ((l[5] == 0 || l[5] == 1) && l[3] == 2) Say(r, 3, 2, L.T("Break at: name lookups"), NoNames(r));   /* hunt 19 T1-3: apps getting out by address says nothing about names */
            else if (l[5] == 0 || l[5] == 1) Say(r, -1, 1, L.T("No break - your apps get out"), L.T("The big public servers are blocked from here, but your apps' own servers answer - a firewall on this network, not a break."));
            else if (l[1] == 2) Say(r, 1, 2, L.T("Break at: your router"), L.T("This PC hasn't found a router on this network. Reconnect to the Wi-Fi or plug the cable in again."));
            else if (l[1] == 1 && l[2] != 0) Say(r, 1, 2, L.T("Break at: your router or the line behind it"), L.T(r.Others ? "Neither your router nor anything past it answers. Check the Wi-Fi or cable, then tell whoever runs this network." : "Neither your router nor anything past it answers. Check the Wi-Fi or cable, then restart the router."));
            else if (l[2] != 0 && vpn) Say(r, 2, 2, L.T("Break inside the VPN"), L.T("Your router answers, but nothing past it gets through the VPN. Reconnect the VPN, or ask your IT team."));
            else if (l[2] != 0 && l[3] == 0) Say(r, 2, 2, L.T("Break past your router"), L.T("Website addresses are found, but connections don't get out. A firewall on this network may block them, or it's your provider."));
            else if (l[2] != 0) Say(r, 2, 2, L.T("Break past your router: the modem, the line or your provider"), L.T(r.Others ? "Your router answers, but nothing past it does. Tell whoever runs this network." : "Your router answers, but nothing past it does. Restart the modem and check its lights. If that doesn't help, call your provider."));
            else Say(r, 4, 2, L.T("Break past your provider"), L.T("Your provider's first router answers, but the internet beyond it doesn't - their network, or a firewall here."));
            Confidence(r, vpn);
            NoAllClearOverAProblem(r);
            if (vpn && !r.VpnPart && r.Verdict != L.T("Break inside the VPN")) r.Why = (r.Why + " " + L.T("Your VPN is on - everything goes through it.")).Trim();
            r.Done = true;
        }
        // IDEA-001 (Adeeb, 5 Dec - "no unsupported root-cause claims"): a verdict is Confirmed only when a direct test showed it
        // (no connection, no gateway, a sign-in page, the proxy answering, DNS failing while addresses connect, the servers refusing
        // while the way out works). Anything read from ping silence or blocked probes is Likely, and says what it rests on.
        static void Confidence(BreakResult r, bool vpn)
        {
            int[] l = r.Lv; int at = r.BreakAt;
            if (r.Proxied && l[3] == 2) { r.Sure = true; r.Basis = L.T("the proxy answered for a well-known site, and your DNS server was asked directly and didn't answer"); return; }
            if (l[0] == 2 || r.Captive || r.Proxied) { r.Sure = true; r.Basis = r.Captive ? L.T("Windows' test page came back as something else") : r.Proxied ? L.T("the proxy answered for a well-known site") : L.T("no network adapter is connected"); return; }
            if (at == -1) { r.Sure = l[4] == 0 || l[5] == 0; r.Basis = l[4] == 0 ? L.T("public servers connect directly") : l[5] == 0 ? L.T("your apps' servers connect") : L.T("based on direct connections to public servers - a firewall can block them too"); return; }
            if (at == 3) { r.Sure = l[4] == 0 || l[4] == 1 || l[5] == 0 || l[5] == 1; r.Basis = L.T("your DNS server was asked directly and didn't answer, while servers connect by address"); return; }
            if (at == 5) { r.Sure = true; r.Basis = L.T("the public servers connect; these didn't"); return; }
            if (at == 1 && l[1] == 2) { r.Sure = true; r.Basis = L.T("Windows hasn't found a router"); return; }
            r.Sure = false;
            r.Basis = at == 1 ? L.T("based on ping - some routers ignore it") : vpn && at == 2 ? L.T("based on ping through the tunnel") : at == 2 && l[2] == 1 ? L.T("based on ping past your router - some networks block it") : L.T("based on direct connections to public servers - a firewall can block them too");
        }
        // the source rule (Levels): a green verdict never stands over a layer that failed, and it is only sure when the
        // layers it rests on were measured. Whatever branch above made the verdict, this holds.
        internal static void NoAllClearOverAProblem(BreakResult r)
        {
            if (r.Level != Levels.Fine) return;
            int[] l = r.Lv; var failed = new List<int>();
            for (int i = 0; i < l.Length; i++) if (l[i] == Levels.Bad) failed.Add(i);
            if (failed.Count == 0) return;
            r.Level = Levels.Look; r.Sure = false; if (r.BreakAt < 0) r.BreakAt = failed[0];
            r.Why = (r.Why + " " + L.T("One part of the check still failed - see the red row.")).Trim();
        }
        static void Say(BreakResult r, int at, int lv, string v, string why) { r.BreakAt = at; r.Level = lv; r.Verdict = v; r.Why = why; }

        // every IPv4 DNS server of the adapters that are up with a router (the one Monitor knows first)
        internal static List<string> DnsServers(string first)
        {
            var l = new List<string>(); IPAddress tmp;
            foreach (var x in (first ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)) if (IPAddress.TryParse(x, out tmp) && !l.Contains(x)) l.Add(x);
            try
            {
                foreach (var ni in AdeeboMeter.Nics.All())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    var ip = ni.GetIPProperties(); if (ip.GatewayAddresses.Count == 0) continue;
                    foreach (var d in ip.DnsAddresses) { string s = d.ToString(); if (d.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !l.Contains(s)) l.Add(s); }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return l.Take(4).ToList();
        }
        // the web through the system proxy (company networks): one HEAD to a well-known site, only when a proxy is set for it
        static bool ThroughProxy()
        {
            try
            {
                var u = new Uri("https://www.microsoft.com/"); var px = WebRequest.GetSystemWebProxy(); if (px == null || px.IsBypassed(u) || px.GetProxy(u) == u) return false;
                px.Credentials = CredentialCache.DefaultCredentials;
                var q = (HttpWebRequest)WebRequest.Create(u); q.Method = "HEAD"; q.Proxy = px; q.Timeout = 6000; q.ReadWriteTimeout = 6000; q.AllowAutoRedirect = false; q.UserAgent = "AdeeboMeter";
                using (var resp = (HttpWebResponse)q.GetResponse()) return true;
            }
            catch (WebException we) { var hr = we.Response as HttpWebResponse; if (we.Response != null) we.Response.Close(); return hr != null && (int)hr.StatusCode < 400; }   /* hunt 19 H4-1: a 403 or 407 from the proxy means the proxy answers, not that the web works */
            catch (Exception e) { if (e is OutOfMemoryException) throw; return false; }
        }
        // what Windows' test page came back as: 0 its own text / nothing, 1 a redirect, 2 a page with a form, 3 another html page
        internal const int SignNone = 0, SignRedirect = 1, SignForm = 2, SignPage = 3;
        // 19 Dec PC review: a bare "http" in the body no longer counts - a proxy error or an ISP block page mentions http too
        internal static int SignInKind(int status, string body)
        {
            if (status >= 300 && status < 400) return SignRedirect;
            body = body ?? "";
            if (body.StartsWith("Microsoft Connect Test", StringComparison.Ordinal)) return SignNone;
            if (body.IndexOf("<form", StringComparison.OrdinalIgnoreCase) >= 0) return SignForm;
            return body.IndexOf("<html", StringComparison.OrdinalIgnoreCase) >= 0 ? SignPage : SignNone;
        }
        // 21 Dec (Tomas 10): an answer .NET calls an error is still an answer. 511 is the code made for sign-in pages; a 4xx with a
        // form or a page is one too; 407 is a proxy's, and another 5xx is a server in trouble - neither is a sign-in page
        internal static int SignInFrom(WebException e)
        {
            using (e.Response)
            {
                var r = e.Response as HttpWebResponse; if (r == null) return SignNone; int st = (int)r.StatusCode;
                if (st >= 300 && st < 400) return SignRedirect; if (st == 511) return SignForm; if (st == 407 || st >= 500) return SignNone;
                try { using (var rd = new System.IO.StreamReader(r.GetResponseStream())) { var buf = new char[2000]; int n = Toolkit.ReadSome(rd, buf, 6000); return SignInKind(st, new string(buf, 0, n)); } }
                catch (WebException) { return SignNone; } catch (System.IO.IOException) { return SignNone; }
            }
        }
        // the way out worked: only a redirect or a form is a sign-in page; it didn't: any page is
        internal static bool IsSignIn(int kind, bool wayOutWorks) { return wayOutWorks ? kind == SignRedirect || kind == SignForm : kind != SignNone; }
        // Windows' own connectivity test page: anything but its known text (or a redirect) is a sign-in page in the way
        internal static int SignInPage()
        {
            try
            {
                var q = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt"); q.Timeout = 5000; q.ReadWriteTimeout = 5000; q.AllowAutoRedirect = false; q.UserAgent = "AdeeboMeter";
                using (var resp = (HttpWebResponse)q.GetResponse())
                {
                    int st = (int)resp.StatusCode; if (st >= 300 && st < 400) return SignRedirect;
                    /* hunt 19 H4-6: a page (a form, html) is a sign-in page; an empty answer isn't */
                    using (var rd = new System.IO.StreamReader(resp.GetResponseStream())) { var buf = new char[2000]; int n = Toolkit.ReadSome(rd, buf, 6000); return SignInKind(st, new string(buf, 0, n)); }
                }
            }
            catch (WebException e) { return SignInFrom(e); }   /* no answer at all isn't a sign-in page - the ladder already says where it stops */
            catch (Exception e) { if (e is OutOfMemoryException) throw; return SignNone; }
        }
        static double Best(int n, Func<double> f) { double b = double.NaN; for (int i = 0; i < n; i++) { var v = f(); if (!double.IsNaN(v) && (double.IsNaN(b) || v < b)) b = v; } return b; }
        public static double TcpMs(IPAddress ip, int port)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using (var s = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp))
                {
                    var ar = s.BeginConnect(ip, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(2000)) return double.NaN;
                    s.EndConnect(ar); return Math.Max(1, sw.Elapsed.TotalMilliseconds);
                }
            }
            catch (SocketException) { return double.NaN; }
            catch (ObjectDisposedException) { return double.NaN; }
        }
    }
}
