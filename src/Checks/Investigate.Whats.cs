// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace AdeeboMeter
{
    // What's wrong? - for when you can't name the symptom. Layer by layer from this PC outwards, stopping at the first
    // broken one (a busy PC is noted and never stops it): this PC -> the link -> your router -> the internet -> names -> the way in. It reuses what Monitor already
    // measures and only re-tests what is stale or unknown (a few pings, one TCP connect, one DNS question, Windows' own
    // connectivity test). It never invents a cause and never fixes anything.
    static partial class Investigate
    {
        static double PingNow(IPAddress a, int n)
        {
            if (a == null) return double.NaN; var t = new System.Collections.Generic.List<long>();
            using (var p = new Ping()) for (int i = 0; i < n; i++) { try { var r = p.Send(a, 1000); if (r.Status == IPStatus.Success) t.Add(r.RoundtripTime); } catch (PingException) { } catch (InvalidOperationException) { } }
            return t.Count == 0 ? double.NaN : t.Average();
        }
        // TCP reachability: an answer of any kind (accepted or refused) proves the host is there - for when ping is blocked
        // Windows' own connectivity test page: a sign-in page or proxy answers it with something else.
        // portal = what came back instead ("" when the page is right); err = why it couldn't run ("" when it ran)
        static void PortalTest(out string portal, out string portalErr)
        {
            portal = ""; portalErr = "";
            if (!Cfg.Portal || Policy.NoOnline) { portalErr = "off"; return; }   /* review 1.1.6 P2 #10: the IT switch covers it too   // Settings › Sign-in page check is off: nothing is sent */
            try
            {
                var q = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt"); q.Timeout = 5000; q.ReadWriteTimeout = 5000; q.AllowAutoRedirect = false;
                using (var resp = (HttpWebResponse)q.GetResponse()) using (var rd = new System.IO.StreamReader(resp.GetResponseStream())) { var cb = new char[200]; int got = Toolkit.ReadSome(rd, cb, 6000); var body = new string(cb, 0, got);   /* security recheck SECN-1: 200 characters at most - a hostile hotspot streaming forever can't fill memory */ if ((int)resp.StatusCode != 200 || !body.StartsWith("Microsoft Connect Test", StringComparison.Ordinal)) portal = (int)resp.StatusCode + " instead of Windows' test page"; }
            }
            catch (WebException e) { var resp = e.Response as HttpWebResponse; if (resp != null && (int)resp.StatusCode >= 500 && (int)resp.StatusCode != 511) { portalErr = "the test server answered error " + (int)resp.StatusCode; resp.Dispose(); return; }   /* 21 Dec (Tomas 10): a server in trouble, not a sign-in page */ portal = resp != null ? ((int)resp.StatusCode >= 300 && (int)resp.StatusCode < 400 ? "redirected to " + Draw.Trunc(resp.Headers["Location"] ?? "", 60) : "error " + (int)resp.StatusCode) : e.Status == WebExceptionStatus.Timeout ? "no answer (a proxy may be required)" : ""; if (resp == null && e.Status != WebExceptionStatus.Timeout) portalErr = e.Status.ToString(); if (resp != null) resp.Dispose(); }
        }
        public static double TcpReach(IPAddress a, int port, int ms)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using (var c = new TcpClient(a.AddressFamily))
            {
                try { if (c.ConnectAsync(a, port).Wait(ms)) return sw.ElapsedMilliseconds; return double.NaN; }
                catch (AggregateException e) { var se = e.InnerException as SocketException; return se != null && se.SocketErrorCode == SocketError.ConnectionRefused ? sw.ElapsedMilliseconds : double.NaN; }
            }
        }
        internal static string BusyPc(double cpu, double mem) { return cpu > 95 ? "processor " + F(cpu, "%") : mem > 95 ? "memory " + F(mem, "%") : ""; }
        internal static void Whats(Monitor m, GuideRun r, Action changed)
        {
            var s = m.Latest; double cpu = m.Cpu.Avg(10), mem = s.Mem, gw = m.GwPing.Avg(6), net = m.NetPing.Avg(6), loss = s.LossPct;
            // an average hides a link that is down right now: if the newest ping failed, test again instead of trusting older ones
            if (double.IsNaN(m.GwPing.Last)) gw = double.NaN;
            if (double.IsNaN(m.NetPing.Last)) net = double.NaN;
            // samples from before a sleep (or a slow check pace) aren't "now": anything older than 20 s is measured again
            DateTime gAt, nAt; lock (m.L) { gAt = m.GwAt; nAt = m.NetAt; }
            if ((Clock.Mono - gAt).TotalSeconds > 20) gw = double.NaN;
            if ((Clock.Mono - nAt).TotalSeconds > 20) net = double.NaN;
            bool wifi, vpn; int sig; string adapter, gws, gw4, dnsSrv, target; NetworkInterface nic;
            lock (m.L) { wifi = m.AdapterKind == "Wi-Fi"; sig = m.WifiSignal; adapter = m.Adapter; gw4 = m.Gateway; gws = m.Gateway != "" ? m.Gateway : m.Gateway6; /* an IPv6-only network: its router is the IPv6 one - not "DHCP didn't finish" */ dnsSrv = m.DnsServer; vpn = m.VpnUp; target = m.NetTarget; nic = m.Primary; }
            string normal = Baseline.Normal(Brain.NetKey);
            Action<string> step = t => { r.Status = t; changed(); };

            // the timeline around now: labelled as things that happened, never as causes
            string busyPc = BusyPc(cpu, mem), diskTip = "";   /* Rosa 1: a busy PC and a full drive are said as well, after what's wrong with the connection - never instead of it */
            Action around = () =>
            {
                if (busyPc != "" && !fullMode && r.GoTab != "guide:pc") r.Next.Add("This PC is also very busy (" + busyPc + "), which slows everything down - run \"My PC is slow\" after this.");
                if (diskTip != "") r.Next.Add(diskTip);
                var evs = m.Events.Recent(40).Where(e => e.T > DateTime.Now.AddMinutes(-30) && (e.Lv == 1 || e.Lv == 2) &&   /* T42-4: information events aren't "what went wrong around then" */ (e.Text ?? "").IndexOf("AdeeboMeter", StringComparison.Ordinal) < 0).OrderByDescending(e => e.T).Take(4).ToList();
                foreach (var e in evs) r.Obs("m", 3, "Around then, " + e.T.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), e.Text + " (happened then - not necessarily the cause)");
            };

            // 1. this PC
            step(L.T("Checking this PC..."));
            r.Obs(double.IsNaN(cpu) ? "u" : "w", double.IsNaN(cpu) ? 3 : cpu > 95 ? 2 : cpu > 80 ? 1 : 0, "1. This PC: processor", double.IsNaN(cpu) ? "not measured yet" : F(cpu, "% busy"));   /* hunt 19 T9-2 */
            if (double.IsNaN(mem)) r.Obs("u", 3, "1. This PC: memory", "not measured yet");
            if (!double.IsNaN(mem)) r.Obs("w", mem > 95 ? 2 : mem > 88 ? 1 : 0, "1. This PC: memory", F(mem, "% in use"));
            // 1.1.5: the busiest app and a nearly full system drive - before anything gets blamed on the network
            var busy = Culprit.Of(m);   /* 21 Dec: the headline's own pick, a part of Windows by its plain name */
            if (busy.Named) r.Obs("w", busy.App.Cpu > 60 ? 1 : 0, "1. This PC: busiest program", busy.Name + " - " + F(busy.App.Cpu, "% of the processor"));
            else if (busy.K == Culprit.Kind.None && cpu > 60) r.Obs("w", 0, "1. This PC: busiest program", "no single program stands out");
            try
            {
                var sys = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
                if (sys.IsReady) { double free = sys.AvailableFreeSpace * 100.0 / Math.Max(1, sys.TotalSize); r.Obs("w", PcHealth.SpaceLevel(free / 100), "1. This PC: system drive " + sys.Name.TrimEnd('\\'), F(free, "% free") + " (" + (sys.AvailableFreeSpace / 1073741824.0).ToString("0", CultureInfo.CurrentCulture) + " GB)");
                    if (free < 10) diskTip = "Your system drive is almost full - Windows slows down and updates fail. Free some space (Toolbox > What's using my disk)."; }
            }
            catch (System.IO.IOException) { r.Obs("u", 3, "1. This PC: system drive", "not measured yet"); } catch (UnauthorizedAccessException) { r.Obs("u", 3, "1. This PC: system drive", "not measured yet"); } catch (ArgumentException) { }
            // 2. the link
            step(L.T("Checking the link..."));
            // Windows' "network available" counts WSL / Hyper-V / Docker switches, which are always up: a real adapter is asked for
            if ((nic == null || string.IsNullOrEmpty(adapter)) && (!NetworkInterface.GetIsNetworkAvailable() || !Monitor.RealNicUp()))
            {
                r.LinkDead = true;
                r.Obs("w", 2, "2. The link", "no connected network adapter");
                r.Conclude(2, "This PC isn't connected to any network - " + (wifi ? "Wi-Fi is disconnected." : "no Wi-Fi joined and no cable with a link.") + " Nothing beyond this point can work.");
                r.Next.Add("Join a Wi-Fi network or check the cable - the light on the port should be on."); r.GoTab = "link"; r.GoLabel = "Open Your Wi-Fi"; around(); return;
            }
            r.Obs("w", wifi && sig >= 0 && sig < 30 ? 1 : 0, "2. The link", (string.IsNullOrEmpty(adapter) ? "connected" : adapter) + (wifi ? (sig >= 0 ? " · signal " + sig + "%" : " · signal hidden by Windows") : ""));
            // 3. the router (re-test when stale or never answered)
            step(L.T("Asking your router..."));
            IPAddress g; if (!IPAddress.TryParse((gws ?? "").Trim(), out g)) g = null;
            if (double.IsNaN(gw) && g != null) gw = PingNow(g, 3);
            double gwTcp = double.NaN;
            if (double.IsNaN(gw) && g != null) foreach (var p in new[] { 53, 80, 443 }) { gwTcp = TcpReach(g, p, 800); if (!double.IsNaN(gwTcp)) break; }
            if (g == null) r.Obs("w", vpn ? 3 : 2, "3. Your router", vpn ? "no local router (the VPN carries everything)" : "no default gateway - Windows has no way out");
            bool gwSilent = g != null && double.IsNaN(gw) && double.IsNaN(gwTcp);   /* judged after the internet test: many routers just ignore ping and TCP */
            if (g != null) r.Obs("m", gwSilent ? 1 : gw > 15 ? 1 : 0, "3. Your router (" + g + ")", !double.IsNaN(gw) ? F(gw, " ms") : !double.IsNaN(gwTcp) ? "doesn't answer ping, but answers on TCP in " + F(gwTcp, " ms") + " - it's there" : "no answer to ping or TCP");
            /* Rosa 1: right after the start the gateway may not be read yet - only a silent internet makes "no way out" true */
            if (g == null && !vpn)
            {
                IPAddress t0 = IPAddress.Parse("1.1.1.1"); if (double.IsNaN(net)) net = PingNow(t0, 2);
                if (!double.IsNaN(net) || !double.IsNaN(TcpReach(t0, 443, 2000))) r.Relevel("3. Your router", 3);
            }
            if (g == null && !vpn && r.ObservedCopy().Any(o => o[1] == "2" && o[2].StartsWith("3. Your router", StringComparison.Ordinal))) { r.LinkDead = true; r.Conclude(2, "Windows has no default gateway on " + (string.IsNullOrEmpty(adapter) ? "this connection" : adapter) + " - it doesn't know where to send anything that isn't local. Usually DHCP didn't finish."); r.Next.Add("Disconnect and reconnect; if it stays, DHCP lease and IPv6 lifetimes shows what the network gave you."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; around(); return; }
            // 4. the internet (ping, or TCP 443 when ping is blocked)
            step(L.T("Testing the internet..."));
            IPAddress t1; if (!IPAddress.TryParse((target ?? "").Trim(), out t1)) t1 = IPAddress.Parse("1.1.1.1");
            // an IPv6-only network (NAT64): no IPv4 address answers there - 1.1.1.1's IPv6 address is asked too
            bool v6only = string.IsNullOrEmpty(gw4) && g != null && g.AddressFamily == AddressFamily.InterNetworkV6; IPAddress t6 = IPAddress.Parse(Monitor.V6Target);
            if (double.IsNaN(net)) net = PingNow(t1, 3);
            if (double.IsNaN(net) && v6only) net = PingNow(t6, 3);
            double netTcp = double.NaN; if (double.IsNaN(net)) { netTcp = TcpReach(t1, 443, 2000); if (double.IsNaN(netTcp)) netTcp = TcpReach(IPAddress.Parse("8.8.8.8"), 443, 2000); if (double.IsNaN(netTcp) && v6only) netTcp = TcpReach(t6, 443, 2000); }
            r.Obs("m", double.IsNaN(net) && double.IsNaN(netTcp) ? 2 : net > 150 || (!double.IsNaN(loss) && loss > 1) ? 1 : 0, "4. The internet",   /* the same lines as The internet is slow: over 150 ms, or more than 1% lost (calls stutter from 2%) */
                !double.IsNaN(net) ? F(net, " ms") + (!double.IsNaN(loss) ? " · " + loss.ToString("0.#", CultureInfo.CurrentCulture) + "% lost" : "") + (Cfg.NetSec == 0 ? " (your internet check is off - tested once now)" : "") : !double.IsNaN(netTcp) ? "ping is blocked here, but a TCP connection works (" + F(netTcp, " ms") + ")" : "no answer to ping or TCP 443");
            if (normal != "") r.Obs("i", 3, "Normal for this network", normal);
            if (double.IsNaN(net) && double.IsNaN(netTcp))
            {
                // before blaming the router or the provider: a hotel / airport sign-in page blocks everything until you sign in
                step(L.T("Checking for a sign-in page...")); string sp, spErr; PortalTest(out sp, out spErr);
                if (sp != "" && sp != "no answer (a proxy may be required)")
                {
                    r.Obs("m", 1, "The way in", "Windows' connectivity test got " + sp);
                    r.Conclude(1, "Your router works, but the internet is blocked until you sign in (" + sp + ") - a hotel / airport / guest network sign-in page.");
                    r.Next.Add("Open any http:// site in the browser to get the sign-in page."); r.GoTab = "guide:vpn"; r.GoLabel = "Run Works at home, not at work"; around(); return;
                }
            }
            if (gwSilent && double.IsNaN(net) && double.IsNaN(netTcp))
            {
                // the router said nothing AND nothing beyond it answers: now it's fair to point at the link or the router
                bool everAns; lock (m.L) everAns = m.GwEverReplied;
                r.LinkDead = everAns && Monitor.HomeRouter(g.ToString());   /* review r2: a router that never answers (by design), or the provider's own box as the first hop, never hides a provider outage */
                r.Conclude(2, "Your router (" + g + ") doesn't answer at all, and nothing beyond it does either - the problem is right next to you: the " + (wifi ? "Wi-Fi link" : "cable") + " or the router itself.");
                r.Next.Add(wifi ? "Move closer, or turn Wi-Fi off and on." : "Check the cable and the router's lights."); r.Next.Add("Restart the router if nothing else on this network works either.");
                r.GoTab = "guide:drops"; r.GoLabel = "Run I keep disconnecting"; around(); return;
            }
            if (gwSilent && !(double.IsNaN(net) && double.IsNaN(netTcp))) r.Relevel("3. Your router", 3);   /* bug-hunt ML-94: the internet answers through it - not amber */
            if (gwSilent) r.Obs("i", 3, "Your router is quiet", "it ignores ping and TCP from this PC, but traffic passes through it - that's a setting on the router, not a fault");
            if (double.IsNaN(net) && double.IsNaN(netTcp))
            {
                r.Conclude(2, "Your router answers, but nothing beyond it does - the break is between your router and the internet: your provider, the modem, or " + (vpn ? "the VPN." : "a company firewall."));
                r.Next.Add("Check the modem's lights; restart it if other devices are offline too."); r.Next.Add("If only this PC is affected, try another network to rule out a block on this one.");
                r.GoTab = "guide:slow"; r.GoLabel = "Run The internet is slow"; around(); return;
            }
            // 5. names
            step(L.T("Asking your DNS server..."));
            // every server Windows has (a dead primary with a working secondary is fine), then Windows' own resolver as the
            // last word - with DNS over HTTPS or a VPN's DNS rules, plain UDP 53 to the server can fail while apps resolve fine
            IPAddress ds = null; double dnsNow = double.NaN; string dnsErr = ""; bool viaWindows = false;
            foreach (var one in (dnsSrv ?? "").Split(',').Select(z => z.Trim()).Where(z => z != "").Take(3))
            {
                IPAddress cand; if (!IPAddress.TryParse(one, out cand)) continue;
                var sw = System.Diagnostics.Stopwatch.StartNew(); var q = Toolkit.Query(cand, "www.microsoft.com", 1, true);
                if (q != null && q.Rcode == 0 && q.Rrs.Any(x => x.Section == 1)) { dnsNow = sw.ElapsedMilliseconds; ds = cand; break; }
                dnsErr = q == null ? "no answer from " + cand : cand + " answered with an error";
            }
            if (dnsErr == "" && ds == null) dnsErr = "no DNS server set";
            if (double.IsNaN(dnsNow))
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try { var t = System.Threading.Tasks.Task.Factory.StartNew(() => Dns.GetHostAddresses("www.microsoft.com")); if (t.Wait(4000) && t.Result.Length > 0) { dnsNow = sw.ElapsedMilliseconds; viaWindows = true; } }
                catch (AggregateException) { }
            }
            r.Obs("m", double.IsNaN(dnsNow) ? 2 : dnsNow > 500 ? 1 : 0, "5. Names (DNS)", !double.IsNaN(dnsNow) ? F(dnsNow, " ms") + (viaWindows ? " through Windows (encrypted DNS or the VPN's rules - " + dnsErr + ")" : " from " + ds) : dnsErr);
            if (double.IsNaN(dnsNow))
            {
                r.Conclude(2, "The internet answers, but names don't turn into addresses (" + dnsErr + ") - so every site and app fails, even though the connection is fine.");
                r.Next.Add("Disconnect and reconnect to get DNS again; or set a public DNS (1.1.1.1) in Settings › Network."); r.GoTab = "guide:site"; r.GoLabel = "Run A website won't open"; around(); return;
            }
            // 6. the way in: Windows' own connectivity test (a sign-in page answers it with something else)
            step(L.T("Checking for a sign-in page..."));
            string portal, portalErr; PortalTest(out portal, out portalErr);
            bool portalOff = portalErr == "off";
            if (portalOff) { r.NotEst.Add("Whether a sign-in page stands in the way - the sign-in page check is off in Settings."); portalErr = ""; }
            else r.Obs(portal == "" && portalErr != "" ? "u" : "m", portal != "" ? 1 : portalErr != "" ? 3 : 0, "6. The way in", portal != "" ? "Windows' connectivity test got " + portal : portalErr != "" ? "Windows' connectivity test couldn't run (" + portalErr + ") - web traffic may need a proxy here" : "Windows' connectivity test passes" + (vpn ? " · VPN on" : ""));
            if (portalErr != "") r.NotEst.Add("Whether a sign-in page or proxy stands in the way - the web test couldn't connect (" + portalErr + ").");
            if (portal != "")
            {
                r.Conclude(1, "Everything up to the internet works, but web traffic is intercepted (" + portal + ") - a hotel / airport sign-in page, or a proxy that needs you to sign in.");
                r.Next.Add("Open any http:// site in the browser to get the sign-in page."); r.GoTab = "guide:vpn"; r.GoLabel = "Run Works at home, not at work"; around(); return;
            }
            if (portalErr != "")   /* the web test itself couldn't connect while everything else works: not "all clear" */
            {
                r.Conclude(1, "Your PC, the " + (wifi ? "Wi-Fi" : "link") + ", your router, the internet and names work - but Windows' own web test couldn't connect (" + portalErr + "). Web traffic may need a proxy here, or something blocks plain web requests.");
                r.Next.Add("Open any http:// site in the browser: a sign-in page or a proxy prompt would show there."); r.GoTab = "guide:vpn"; r.GoLabel = "Run Works at home, not at work"; around(); return;
            }
            // nothing broken - but something slow or weak is still worth saying, never "all clear"
            var weak = r.ObservedCopy().Where(o => (o[1] == "1" || o[1] == "2") && o[2].Length > 2 && char.IsDigit(o[2][0]) && !(gwSilent && o[2].StartsWith("3. Your router", StringComparison.Ordinal))).ToList();   /* a router that only ignores ping, with the internet working, isn't "weak" */
            if (busyPc != "" && !fullMode)
            {
                var net1 = weak.Where(o => !o[2].StartsWith("1. ", StringComparison.Ordinal)).OrderByDescending(o => o[1]).Select(o => o[2].Substring(3).ToLowerInvariant() + " (" + o[3] + ")").FirstOrDefault();
                r.Conclude(1, "Your internet works - it's this PC that is overloaded (" + busyPc + "), and that makes everything slow, web pages too." + (net1 != null ? " Also worth a look: " + net1 + "." : ""));
                r.Next.Add("Run \"My PC is slow\" for what's using it."); r.GoTab = "guide:pc"; r.GoLabel = "Run My PC is slow";
                r.NotEst.Add("Problems that come and go - this is a check of right now."); around(); return;
            }
            if (weak.Count > 0)
            {
                weak = weak.OrderByDescending(o => o[1]).ToList();   /* 19 Dec (T36-2): a red row (a nearly full drive) leads, at its own level */
                var w = weak[0]; r.Conclude(w[1] == "2" ? 2 : 1, "Nothing is broken, but " + w[2].Substring(3).ToLowerInvariant() + (w[1] == "2" ? " needs attention: " : " is weak: ") + w[3] + ". That's where to look if things feel slow or unreliable.");
                r.Next.Add("Run The internet is slow - it digs into exactly this."); r.GoTab = "guide:slow"; r.GoLabel = "Run The internet is slow";
                r.NotEst.Add("Problems that come and go - this is a check of right now."); around(); return;
            }
            // hunt 19 T9-2: a part that wasn't measured is said, never vouched for
            var unmeasured = r.ObservedCopy().Where(o => o[1] == "3" && o[2].StartsWith("1. This PC", StringComparison.Ordinal) && o[3] == "not measured yet").Select(o => o[2].Substring(12)).ToList();
            if (unmeasured.Count > 0)
            {
                r.Conclude(3, "Nothing looks wrong on the network - but this PC's " + string.Join(" and ", unmeasured) + " wasn't measured yet. Ask again in a few seconds.");
                r.GoTab = "guide:pc"; r.GoLabel = "Run My PC is slow"; around(); return;
            }
            // all fine: say what was checked, hand to the guided checks for a named symptom
            r.Conclude(0, "Nothing is wrong right now - your PC, the " + (wifi ? "Wi-Fi" : "link") + ", your router, the internet" + (portalOff ? " and names" : ", names and the way in") + " all work. If something still fails, it's one site or app, or it comes and goes.");
            r.Next.Add("If one site or app fails: run A website or app won't open with its address.");
            r.Next.Add("If it comes and goes: leave AdeeboMeter running - History shows what happened when it breaks.");
            r.GoTab = "guide:site"; r.GoLabel = "Run A website won't open";
            r.NotEst.Add("Problems that come and go - this is a check of right now.");
            r.NotEst.Add("Whether a particular site or app's own servers are working.");
            around();
        }
    }
}
