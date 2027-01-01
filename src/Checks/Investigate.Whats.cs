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
        // 22 Dec (outside test): one lucky page in an outage made this check say "No fault found". With every direct test failing, the web
        // must come through twice more, a moment apart, before it counts as working
        internal static bool WebHolds(Func<string> again, int pauseMs) { for (int i = 0; i < 2; i++) { System.Threading.Thread.Sleep(pauseMs); if (again() != "") return false; } return true; }
        // the other drives with almost no room left
        static List<KeyValuePair<string, string>> Others()
        {
            var l = new List<KeyValuePair<string, string>>(); try { foreach (var d in System.IO.DriveInfo.GetDrives()) if (PcHealth.OtherFull(d)) l.Add(new KeyValuePair<string, string>(d.Name.TrimEnd('\\'), (d.AvailableFreeSpace / 1073741824.0).ToString("0.00", CultureInfo.CurrentCulture) + " GB free of " + (d.TotalSize / 1073741824.0).ToString("0", CultureInfo.CurrentCulture) + " GB")); }
            catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } return l;
        }
        internal const string ProxyAsks = "a proxy here asks for its own sign-in (407)";
        // the test page said nothing about the web here: its own server is in trouble, or a proxy only wants a sign-in this check doesn't give
        internal static bool PageSilent(string err) { return err == ProxyAsks || err.StartsWith("the test server", StringComparison.Ordinal); }
        static string PageAgain() { string p, e; PortalTest(out p, out e); return p != "" ? p : e; }
        static void PortalTest(out string portal, out string portalErr)
        {
            portal = ""; portalErr = "";
            if (!Cfg.Portal || Policy.NoOnline) { portalErr = "off"; return; }   /* review 1.1.6 P2 #10: the IT switch covers it too   // Settings › Sign-in page check is off: nothing is sent */
            try
            {
                var q = (HttpWebRequest)WebRequest.Create("http://www.msftconnecttest.com/connecttest.txt"); q.Timeout = 5000; q.ReadWriteTimeout = 5000; q.AllowAutoRedirect = false; q.KeepAlive = false; q.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);   /* 22 Dec: a connection of its own, never one kept from before the line went down */
                using (var resp = (HttpWebResponse)q.GetResponse()) using (var rd = new System.IO.StreamReader(resp.GetResponseStream())) { var cb = new char[200]; int got = Toolkit.ReadSome(rd, cb, 6000); var body = new string(cb, 0, got);   /* security recheck SECN-1: 200 characters at most - a hostile hotspot streaming forever can't fill memory */ if ((int)resp.StatusCode != 200 || !body.StartsWith("Microsoft Connect Test", StringComparison.Ordinal)) portal = (int)resp.StatusCode + " instead of Windows' test page"; }
            }
            catch (WebException e) { var resp = e.Response as HttpWebResponse; if (resp != null && (int)resp.StatusCode >= 500 && (int)resp.StatusCode != 511) { portalErr = "the test server answered error " + (int)resp.StatusCode; resp.Dispose(); return; }   /* 21 Dec (Tomas 10): a server in trouble, not a sign-in page */ portal = resp != null ? ((int)resp.StatusCode == 407 ? "" : (int)resp.StatusCode >= 300 && (int)resp.StatusCode < 400 ? "redirected to " + Draw.Trunc(resp.Headers["Location"] ?? "", 60) : "error " + (int)resp.StatusCode) : ""; if (resp != null && (int)resp.StatusCode == 407) portalErr = ProxyAsks;   /* leaf net: a company proxy that wants its own sign-in - no hotel page, and browsers sign in by themselves */
                if (resp != null && (int)resp.StatusCode >= 400 && (int)resp.StatusCode < 500 && (int)resp.StatusCode != 407 && !BreakCheck.IsSignIn(BreakCheck.SignInFrom(e), true)) { portal = ""; portalErr = "refused with error " + (int)resp.StatusCode; }   /* a bare 403 is a filter or a proxy */
                if (resp == null) portalErr = e.Status == WebExceptionStatus.Timeout ? "no answer (a proxy may be required)" : e.Status.ToString();   /* 1 Jan 2027: silence isn't a page put in the way */ if (resp != null) resp.Dispose(); }
        }
        public static double TcpReach(IPAddress a, int port, int ms)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            using (var c = new TcpClient(a.AddressFamily))
            {
                try { if (c.ConnectAsync(a, port).Wait(Math.Max(ms, 2600))) return sw.ElapsedMilliseconds; return double.NaN; }
                catch (AggregateException e) { var se = e.InnerException as SocketException; return se != null && se.SocketErrorCode == SocketError.ConnectionRefused ? sw.ElapsedMilliseconds : double.NaN; }
            }
        }
        static string HopNote(Situation.Result sit)
        {
            var l = sit.Get(Situation.Kind.LinkLoss) ?? sit.Get(Situation.Kind.WifiWeak); if (l != null && l.Sent > 0) return ", " + SituationNow.Lost(l) + " replies lost";
            var j = sit.Get(Situation.Kind.LinkSwing); return j != null ? ", but some answers take " + F(j.Ms, " ms") : "";
        }
        static string LostNote(Monitor m) { var v = m.Loss.Values(30); int n = v.Count(z => z > 0); return n == 0 ? "" : " · " + n + " of the last " + v.Length + " lost"; }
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
            // 22 Dec (the true cause): Home's judgement beside the live test - what comes and goes (loss, a slow line, the disk, a driver) is in it
            var sit = SituationNow.Fresh(m); var pcF = sit.Worst(Situation.Part.Pc); string pcSays = pcF == null || pcF.K == Situation.Kind.Cpu || pcF.K == Situation.Kind.Memory ? "" : PcLine(pcF, sit);
            string busyPc = BusyPc(cpu, mem), diskTip = ""; if (busyPc == "" && pcF != null && pcF.Lv == 2) busyPc = pcF.K == Situation.Kind.Cpu ? "processor " + F(cpu, "%") : pcF.K == Situation.Kind.Memory ? "memory " + F(mem, "%") : pcF.K == Situation.Kind.Disk ? "the disk can't keep up" : pcF.K == Situation.Kind.Driver ? "a driver takes " + F(pcF.Pct, "%") + " of the processor" : pcF.K == Situation.Kind.Held ? "the processor is held back to " + F(pcF.Pct, "%") + " of its speed" : "the graphics card's memory is full";
            bool weakWifi = false;   /* Rosa 1: a busy PC and a full drive are said as well, after what's wrong with the connection - never instead of it */
            Action around = () =>
            {
                if (r.Lv == 2 && weakWifi && !r.Finding.Contains("signal")) r.Finding += " The Wi-Fi signal is weak too (" + sig + "%).";
                if (r.Lv == 2 && busyPc != "" && r.GoTab != "guide:pc" && !r.Finding.Contains("very busy")) r.Finding += " This PC is also struggling (" + busyPc + ").";
                if (busyPc != "" && !fullMode && r.GoTab != "guide:pc") r.Next.Add("This PC is also very busy (" + busyPc + "), which slows everything down - run \"My PC is slow\" after this.");
                if (diskTip != "") r.Next.Add(diskTip);
                var evs = m.Events.Recent(40).Where(e => e.T > DateTime.Now.AddMinutes(-30) && (e.Lv == 1 || e.Lv == 2) &&   /* T42-4: information events aren't "what went wrong around then" */ (e.Text ?? "").IndexOf("AdeeboMeter", StringComparison.Ordinal) < 0).OrderByDescending(e => e.T).Take(4).ToList();
                foreach (var e in evs) r.Obs("m", 3, "Around then, " + e.T.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture), e.Text + " (happened then - not necessarily the cause)");
            };

            // 1. this PC
            step(L.T("Checking this PC..."));
            r.Obs(double.IsNaN(cpu) ? "u" : "w", double.IsNaN(cpu) ? 3 : cpu > 95 ? 2 : cpu > 80 ? 1 : 0, "1. This PC: processor", double.IsNaN(cpu) ? "not measured yet" : F(cpu, "% busy"));   /* hunt 19 T9-2 */
            if (double.IsNaN(mem)) r.Obs("u", 3, "1. This PC: memory", "not measured yet");
            if (!double.IsNaN(mem)) r.Obs("w", mem > 95 || sit.Has(Situation.Kind.Memory) && sit.Get(Situation.Kind.Memory).Lv == 2 ? 2 : sit.Has(Situation.Kind.Memory) || mem > 90 && !m.MemCalmed ? 1 : 0, "1. This PC: memory", F(mem, "% in use"));
            foreach (var pf in sit.Found.Where(z => z.P == Situation.Part.Pc && z.Lv > 0 && z.K != Situation.Kind.Cpu && z.K != Situation.Kind.Memory)) r.Obs("m", pf.Lv, pf.K == Situation.Kind.Disk ? "1. This PC: disk" : pf.K == Situation.Kind.Driver ? "1. This PC: drivers" : pf.K == Situation.Kind.Held ? "1. This PC: processor speed" : "1. This PC: graphics memory", PcLine(pf, sit));
            // 1.1.5: the busiest app and a nearly full system drive - before anything gets blamed on the network
            var busy = Culprit.Of(m);   /* 21 Dec: the headline's own pick, a part of Windows by its plain name */
            if (busy.Named) r.Obs("w", busy.App.Cpu > 60 ? 1 : 0, "1. This PC: busiest program", busy.Name + " - " + F(busy.App.Cpu, "% of the processor"));
            else if (busy.K == Culprit.Kind.None && cpu > 60) r.Obs("w", 0, "1. This PC: busiest program", "no single program stands out");
            try
            {
                var sys = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
                if (sys.IsReady) { double free = sys.AvailableFreeSpace * 100.0 / Math.Max(1, sys.TotalSize); r.Obs("w", Limits.Drive(sys.AvailableFreeSpace, sys.TotalSize), "1. This PC: system drive " + sys.Name.TrimEnd('\\'), F(free, "% free") + " (" + (sys.AvailableFreeSpace / 1073741824.0).ToString(sys.AvailableFreeSpace < 10L << 30 ? "0.0" : "0", CultureInfo.CurrentCulture) + " GB)");
                    foreach (var od in Others()) r.Obs("w", 1, "1. This PC: drive " + od.Key, od.Value + " - saving there may fail");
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
                r.Conclude(2, "This PC isn't connected to any network - " + (wifi ? "Wi-Fi is disconnected." : "no Wi-Fi joined and no cable with a link.") + " Nothing online works until it joins one.");
                r.Next.Add("Join a Wi-Fi network, or check that the cable is firmly in at both ends."); r.GoTab = "link"; r.GoLabel = "Open Your Wi-Fi"; around(); return;
            }
            weakWifi = wifi && sig >= 0 && sig < 30;
            r.Obs("w", weakWifi && sit.NetFault ? 1 : 0, "2. The link", (string.IsNullOrEmpty(adapter) ? "connected" : adapter) + (wifi ? (sig >= 0 ? " · signal " + sig + "%" : " · signal hidden by Windows") : ""));
            // 3. the router (re-test when stale or never answered)
            step(L.T("Asking your router..."));
            IPAddress g; if (!IPAddress.TryParse((gws ?? "").Trim(), out g)) g = null;
            if (double.IsNaN(gw) && g != null) gw = PingNow(g, 3);
            double gwTcp = double.NaN;
            if (double.IsNaN(gw) && g != null) { var knocks = new[] { 53, 80, 443 }.Select(p => System.Threading.Tasks.Task.Factory.StartNew(() => TcpReach(g, p, 2600))).ToArray(); System.Threading.Tasks.Task.WaitAll(knocks); gwTcp = knocks.Select(k => k.Result).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Min(); }   /* 22 Dec: a refusal takes Windows about 2 s to report - at 0.8 s a router that said no counted as silent */
            if (g == null) r.Obs("w", vpn ? 3 : 2, "3. Your router", vpn ? "no local router (the VPN carries everything)" : "no default gateway - Windows has no way out");
            bool gwSilent = g != null && double.IsNaN(gw) && double.IsNaN(gwTcp);   /* judged after the internet test: many routers just ignore ping and TCP */
            if (g != null) r.Obs("m", gwSilent ? 1 : !sit.NoRouter && !sit.RouterQuiet ? sit.Hop : Situation.SlowLv(gw, sit.UsualGw, Situation.RouterAmber, Situation.RouterRed, Situation.RouterAmber) > 0 && !(net < gw * 0.8) ? gw > Situation.RouterRed ? 2 : 1 : 0, "3. Your router (" + g + ")", !double.IsNaN(gw) ? F(gw, " ms") + HopNote(sit) : !double.IsNaN(gwTcp) ? "doesn't answer ping, but answers on TCP in " + F(gwTcp, " ms") + " - it's there" : "no answer to ping or TCP");
            /* Rosa 1: right after the start the gateway may not be read yet - only a silent internet makes "no way out" true */
            if (g == null && !vpn)
            {
                IPAddress t0 = IPAddress.Parse("1.1.1.1"); if (double.IsNaN(net)) net = PingNow(t0, 2);
                if (!double.IsNaN(net) || !double.IsNaN(TcpReach(t0, 443, 2000))) r.Relevel("3. Your router", 3);
            }
            if (g == null && !vpn && r.ObservedCopy().Any(o => o[1] == "2" && o[2].StartsWith("3. Your router", StringComparison.Ordinal))) { r.LinkDead = true; r.Conclude(2, "Windows hasn't found a router on " + (string.IsNullOrEmpty(adapter) ? "this connection" : adapter) + " - so nothing can reach the internet. Usually the router didn't hand out an address."); r.Next.Add("Disconnect and reconnect. If that doesn't help, restart the router."); r.GoTab = "toolbox"; r.GoLabel = "Open the Toolbox"; around(); return; }
            // 4. the internet (ping, or TCP 443 when ping is blocked)
            step(L.T("Testing the internet..."));
            IPAddress t1; if (!IPAddress.TryParse((target ?? "").Trim(), out t1)) t1 = IPAddress.Parse("1.1.1.1");
            // an IPv6-only network (NAT64): no IPv4 address answers there - 1.1.1.1's IPv6 address is asked too
            bool v6only = string.IsNullOrEmpty(gw4) && g != null && g.AddressFamily == AddressFamily.InterNetworkV6; IPAddress t6 = IPAddress.Parse(Monitor.V6Target);
            if (double.IsNaN(net)) net = PingNow(t1, 3);
            if (double.IsNaN(net) && v6only) net = PingNow(t6, 3);
            double netTcp = double.NaN; if (double.IsNaN(net)) { netTcp = TcpReach(t1, 443, 2000); if (double.IsNaN(netTcp)) netTcp = TcpReach(IPAddress.Parse("8.8.8.8"), 443, 2000); if (double.IsNaN(netTcp) && v6only) netTcp = TcpReach(t6, 443, 2000); }
            r.Obs("m", double.IsNaN(net) && double.IsNaN(netTcp) ? 2 : Math.Max(sit.Found.Where(f => f.K == Situation.Kind.Loss || f.K == Situation.Kind.LinkLoss || f.K == Situation.Kind.Slow || f.K == Situation.Kind.Flaky || f.K == Situation.Kind.Upload || f.K == Situation.Kind.Download).Select(f => f.Lv).DefaultIfEmpty(0).Max(), double.IsNaN(m.NetPing.Last) && Situation.SlowLv(net, sit.UsualNet, vpn ? Situation.NetAmberVpn : Situation.NetAmber, vpn ? Situation.NetRedVpn : Situation.NetRed, vpn ? Situation.NetAmberVpn : Situation.NetAmber) == 2 ? 1 : 0), "4. The internet",   /* 22 Dec: Home's judgement of the last checks - one lost reply or one slow answer isn't it */
                !double.IsNaN(net) ? F(net, " ms") + (sit.Has(Situation.Kind.Flaky) ? " now, but it comes and goes: " + SituationNow.Lost(sit.Get(Situation.Kind.Flaky)) + " checks were slow or got no answer" : LostNote(m)) + (sit.Has(Situation.Kind.Download) ? " while this PC downloads - " + F(sit.Get(Situation.Kind.Download).Pct, " ms") + " when little is moving, so its own download fills the line" : sit.Has(Situation.Kind.Upload) ? " while this PC uploads - its own upload fills the line" : vpn && sit.Has(Situation.Kind.Slow) ? " through the VPN - try once with it off" : "") + (Cfg.NetSec == 0 ? " (your internet check is off - tested once now)" : "") : !double.IsNaN(netTcp) ? "ping is blocked here, but a TCP connection works (" + F(netTcp, " ms") + ")" : "no answer to ping or TCP 443");
            if (normal != "") r.Obs("i", 3, "Normal for this network", normal);
            if (double.IsNaN(net) && double.IsNaN(netTcp))
            {
                // before blaming the router or the provider: a hotel / airport sign-in page blocks everything until you sign in
                step(L.T("Checking for a sign-in page...")); string sp, spErr; PortalTest(out sp, out spErr);
                if (sp != "" && sp != "no answer (a proxy may be required)")
                {
                    r.Obs("m", 1, "The way in", "Windows' connectivity test got " + sp);
                    r.Conclude(2, "Your router works, but the internet is blocked until you sign in (" + sp + ") - a hotel / airport / guest network sign-in page.");
                    r.Next.Add("Open http://example.com in your browser to bring up the sign-in page."); r.GoTab = "guide:vpn"; r.GoLabel = "Run Works at home, not at work"; around(); return;
                }
                /* 22 Dec: Windows' own web test came through - the web works here, only direct tests are blocked (a work proxy, a strict firewall) */
                if (spErr == "" && !WebHolds(PageAgain, 1500)) { spErr = "it answered once and then not"; r.Obs("m", 1, "6. The way in", "Windows' connectivity test passed once, then failed"); }
                if (spErr == "")
                {
                    /* the web holds: is the direct way really blocked, or was the line only away for a moment? */
                    double back = PingNow(t1, 2); if (double.IsNaN(back)) back = TcpReach(t1, 443, 2000);
                    if (!double.IsNaN(back) && !m.NetProxied) { r.Obs("m", 0, "6. The way in", "Windows' connectivity test passes, and direct tests answer again"); r.Conclude(1, "The internet didn't answer when this check began, and it is back now."); r.Next.Add("If it happens again, run I keep disconnecting: it watches for this."); r.GoTab = "guide:drops"; r.GoLabel = "Run I keep disconnecting"; around(); return; }
                    r.WebHeld = true; r.Obs("m", 0, "6. The way in", "Windows' connectivity test passes");
                    /* 22 Dec (truth test): the same tests answered on this network until now - that isn't a network that has always blocked them */
                    bool before; lock (m.L) before = m.NetEverReplied; if (before && !m.NetProxied && sit.NoWayOut)
                    { r.Conclude(2, "The internet stopped answering here: ping and secure connections get no answer, though they did before. A plain web page still opens, so something in between lets only that through - the modem, your provider, the VPN or a firewall."); r.Next.Add("Restart the modem and the router once. If a VPN or a security program just changed, turn it off for a moment."); r.GoTab = "guide:drops"; r.GoLabel = "Run I keep disconnecting"; around(); return; }
                    r.Relevel("4. The internet", 3); if (gwSilent) r.Relevel("3. Your router", 3);
                    string how = m.NetProxied ? "Web pages go through this network's proxy and that works; direct tests are blocked, which is normal there." : "Web pages work here; only direct tests are blocked, by a proxy or a firewall.";
                    if (busyPc != "") { r.Conclude(pcF == null ? 1 : pcF.Lv, "Your internet works. This PC is very busy (" + busyPc + "), and that makes everything slow, web pages too."); r.Next.Add("Run \"My PC is slow\" for what's using it."); r.GoTab = "guide:pc"; r.GoLabel = "Run My PC is slow"; around(); return; }
                    r.Conclude(0, "No fault found right now. " + how + " If something still fails, it's one site or app, or it needs a direct connection."); r.Next.Add("If one site or app fails: run A website or app won't open with its address."); r.GoTab = "guide:site"; r.GoLabel = "Run A website won't open"; r.NotEst.Add("How quick the internet is - it can't be timed directly here."); around(); return;
                }
                if (m.NetProxied) { r.Relevel("4. The internet", 3); r.Conclude(2, "Web pages go through a proxy on this network, and Windows' own web test didn't get through it (" + spErr + "). The proxy or the line behind it isn't working."); r.Next.Add("Tell whoever runs this network that the proxy doesn't answer."); r.GoTab = "guide:vpn"; r.GoLabel = "Run Works at home, not at work"; around(); return; }
            }
            if (gwSilent && double.IsNaN(net) && double.IsNaN(netTcp))
            {
                // the router said nothing AND nothing beyond it answers: now it's fair to point at the link or the router
                bool everAns; lock (m.L) everAns = m.GwEverReplied;
                if (!everAns || !Monitor.HomeRouter(g.ToString()))   /* 22 Dec: a router that never answered a check, or the provider's own box: the place can't be told */
                { r.Conclude(2, "Nothing online answers, and neither does the first box past this PC (" + g + "). It could be the router, the modem or your provider - this PC can't tell which."); r.Next.Add("Look at the lights on the router and the modem, then restart both."); r.Next.Add("If another device on this network is online, the trouble is this PC's own link."); r.GoTab = "guide:drops"; r.GoLabel = "Run I keep disconnecting"; around(); return; }
                r.LinkDead = everAns && Monitor.HomeRouter(g.ToString());   /* review r2: a router that never answers (by design), or the provider's own box as the first hop, never hides a provider outage */
                r.Conclude(2, "Your router (" + g + ") doesn't answer, and nothing past it does either. The problem is most likely right next to you: the " + (wifi ? "Wi-Fi link" : "cable") + " or the router itself.");
                r.Next.Add(wifi ? "Move closer, or turn Wi-Fi off and on." : "Check the cable and the router's lights."); r.Next.Add("Restart the router if nothing else on this network works either.");
                r.GoTab = "guide:drops"; r.GoLabel = "Run I keep disconnecting"; around(); return;
            }
            if (gwSilent && !(double.IsNaN(net) && double.IsNaN(netTcp))) r.Relevel("3. Your router", 3);   /* bug-hunt ML-94: the internet answers through it - not amber */
            if (gwSilent) r.Obs("i", 3, "Your router is quiet", "it ignores ping and TCP from this PC, but traffic passes through it - that's a setting on the router, not a fault");
            if (double.IsNaN(net) && double.IsNaN(netTcp))
            {
                if (g == null && vpn) r.Conclude(2, "Nothing answers through the VPN. It could be the VPN, your line or your provider - this PC can't tell which while the VPN carries everything.");
                else if (g == null) r.Conclude(2, "Nothing online answers, and Windows shows no router to ask. It could be the router, the modem or your provider.");
                else if (sit.Has(Situation.Kind.Cut)) r.Conclude(2, "Nothing online answers. Your router does now, but it dropped out in this time or wasn't asked all through it, so it could be the router, the modem or your provider.");
                else r.Conclude(2, "Your router answers, but nothing beyond it does - the break is between your router and the internet: your provider, the modem, or " + (vpn ? "the VPN." : "a company firewall."));
                if (vpn) r.Next.Add("Turn the VPN off for a moment: if the internet comes back, it was the VPN.");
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
            /* one slow answer isn't slow DNS: asked twice more, and the middle of these and the background's last ones counts, as on Home */
            var looks = new List<double>(m.Dns.Values(4)); looks.Add(dnsNow); var onOff = sit.Get(Situation.Kind.NamesSlow); if (onOff != null && onOff.Sent == 0) onOff = null; double line = double.IsNaN(net) ? netTcp : net;
            if (dnsNow > 300 && ds != null) foreach (var again in new[] { "www.cloudflare.com", "www.wikipedia.org" }) { var sw2 = System.Diagnostics.Stopwatch.StartNew(); var q2 = Toolkit.Query(ds, again, 1, true); if (q2 != null && q2.Rcode == 0) looks.Add(sw2.ElapsedMilliseconds); }
            if (!double.IsNaN(dnsNow)) dnsNow = Ring.Middle(looks.ToArray());
            r.Obs("m", double.IsNaN(dnsNow) ? 2 : sit.Has(Situation.Kind.NamesSlow) || looks.Count(z => !double.IsNaN(z)) >= 2 && Situation.NamesSlowAt(dnsNow, line) ? 1 : sit.NamesLately ? 3 : 0, "5. Names (DNS)", !double.IsNaN(dnsNow) ? F(dnsNow, " ms") + (onOff != null ? ", but " + SituationNow.Lost(onOff) + " lookups failed or were slow" : sit.NamesLately ? " now, but failed a few minutes ago" : "") + (viaWindows ? " through Windows (encrypted DNS or the VPN's rules - " + dnsErr + ")" : " from " + ds) : dnsErr);
            if (double.IsNaN(dnsNow))
            {
                r.Conclude(2, "The internet works, but website addresses can't be found (DNS: " + dnsErr + "). Most sites and apps won't open until DNS answers.");
                r.Next.Add("Disconnect and reconnect. If that doesn't help, set DNS to 1.1.1.1: Windows Settings › Network & internet › your connection › DNS server assignment."); r.GoTab = "guide:site"; r.GoLabel = "Run A website won't open"; around(); return;
            }
            // 6. the way in: Windows' own connectivity test (a sign-in page answers it with something else)
            step(L.T("Checking for a sign-in page..."));
            int epoch0 = m.Epoch; string portal, portalErr; PortalTest(out portal, out portalErr); PageKept(m, portal, portalErr, epoch0);
            bool portalOff = portalErr == "off";
            if (portalOff) { r.NotEst.Add("Whether a sign-in page stands in the way - the sign-in page check is off in Settings."); portalErr = ""; }
            else if (PageSilent(portalErr)) { portalOff = true; r.Obs("u", 3, "6. The way in", "not known - " + portalErr); r.NotEst.Add("Whether web pages open - " + portalErr + ", so the web test says nothing either way."); portalErr = ""; }
            else r.Obs(portal == "" && portalErr != "" ? "u" : "m", portal != "" ? 1 : portalErr != "" ? 3 : 0, "6. The way in", portal != "" ? "Windows' connectivity test got " + portal : portalErr != "" ? "Windows' connectivity test couldn't run (" + portalErr + ") - web traffic may need a proxy here" : "Windows' connectivity test passes" + (vpn ? " · VPN on" : ""));
            if (portalErr != "") r.NotEst.Add("Whether a sign-in page or proxy stands in the way - the web test couldn't connect (" + portalErr + ").");
            if (portal != "")
            {
                r.Conclude(2, "Everything up to the internet works, but web traffic is intercepted (" + portal + ") - a hotel / airport sign-in page, or a proxy that needs you to sign in.");
                r.Next.Add("Open http://example.com in your browser to bring up the sign-in page."); r.GoTab = "guide:vpn"; r.GoLabel = "Run Works at home, not at work"; around(); return;
            }
            if (portalErr != "")   /* the web test itself couldn't connect while everything else works: not "all clear" */
            {
                r.Conclude(1, "Your PC, the " + (wifi ? "Wi-Fi" : "link") + ", your router, the internet and names work - but Windows' own web test couldn't connect (" + portalErr + "). Web traffic may need a proxy here, or something blocks plain web requests.");
                r.Next.Add("Open http://example.com in your browser: a sign-in page or a proxy prompt would show there."); r.GoTab = "guide:vpn"; r.GoLabel = "Run Works at home, not at work"; around(); return;
            }
            // nothing broken - but something slow or weak is still worth saying, never "all clear"
            var weak = r.ObservedCopy().Where(o => (o[1] == "1" || o[1] == "2") && o[2].Length > 2 && char.IsDigit(o[2][0]) && !(gwSilent && o[2].StartsWith("3. Your router", StringComparison.Ordinal))).ToList();   /* a router that only ignores ping, with the internet working, isn't "weak" */
            if (busyPc != "" && !fullMode)
            {
                var net1 = weak.Where(o => !o[2].StartsWith("1. ", StringComparison.Ordinal)).OrderByDescending(o => o[1]).Select(o => o[2].Substring(3).ToLowerInvariant() + " (" + o[3] + ")").FirstOrDefault();
                r.Conclude(pcF == null ? 1 : pcF.Lv, "Your internet works. This PC is very busy (" + busyPc + "), and that makes everything slow, web pages too." + (net1 != null ? " Also worth a look: " + net1 + "." : ""));
                r.Next.Add("Run \"My PC is slow\" for what's using it."); r.GoTab = "guide:pc"; r.GoLabel = "Run My PC is slow";
                r.NotEst.Add("Problems that come and go - this is a check of right now."); around(); return;
            }
            /* 22 Dec: a drive that is only fairly full, or another drive, never leads: its row says it, and so does "no problem found" */
            var know = weak.Where(o => o[1] == "1" && Rank.Standing("", o[2], o[3])).ToList(); weak = weak.Except(know).ToList();
            if (weak.Count > 0)
            {
                weak = weak.OrderByDescending(o => Rank.Of(o[1] == "2" ? 2 : 1, Rank.Standing("", o[2], o[3]), false)).ToList();   /* 19 Dec (T36-2): a red row (a nearly full drive) leads, at its own level */
                var w = weak[0]; r.Conclude(w[1] == "2" ? 2 : 1, "The way out works, but " + w[2].Substring(3).ToLowerInvariant() + (w[1] == "2" ? " needs attention: " : w[2].StartsWith("1. ", StringComparison.Ordinal) ? " is worth a look: " : " is weak: ") + w[3] + ". That's where to look if things feel slow or unreliable." + (weak.Count > 1 && weak[1][2][0] != w[2][0] ? " Also worth a look: " + weak[1][2].Substring(3).ToLowerInvariant() + " (" + weak[1][3] + ")." : ""));
                bool own = w[2].StartsWith("1. ", StringComparison.Ordinal);   /* the PC's own part never leads to the internet check */
                if (own) { if (!(diskTip != "" && w[2].Contains("system drive"))) r.Next.Add("Run \"My PC is slow\" for what's behind it."); } else r.Next.Add("Run The internet is slow - it digs into exactly this.");
                r.GoTab = own ? "guide:pc" : "guide:slow"; r.GoLabel = own ? "Run My PC is slow" : "Run The internet is slow";
                r.NotEst.Add("Problems that come and go - this is a check of right now."); around(); return;
            }
            // hunt 19 T9-2: a part that wasn't measured is said, never vouched for
            var unmeasured = r.ObservedCopy().Where(o => o[1] == "3" && o[2].StartsWith("1. This PC", StringComparison.Ordinal) && o[3] == "not measured yet").Select(o => o[2].Substring(12)).ToList();
            if (unmeasured.Count > 0)
            {
                r.Conclude(3, "Nothing looks wrong on the network - but this PC's " + string.Join(" and ", unmeasured) + " wasn't measured yet. Ask again in a few seconds.");
                r.GoTab = "guide:pc"; r.GoLabel = "Run My PC is slow"; around(); return;
            }
            if (DoubtSaid(r, sit)) { around(); return; }
            // all fine: say what was checked, hand to the guided checks for a named symptom
            r.Conclude(0, "No problem found right now: your PC, the " + (wifi ? "Wi-Fi" : "link") + ", your router, the internet" + (portalOff ? " and website addresses (DNS)" : ", website addresses (DNS) and sign-in") + " all work. If something still fails, it's one site or app, or it comes and goes." + (know.Count > 0 ? " Worth knowing: " + string.Join("; ", know.Select(o => o[2].Substring(o[2].IndexOf(": ", StringComparison.Ordinal) + 2) + ", " + o[3]).ToArray()) + "." : ""));
            r.Next.Add("If one site or app fails: run A website or app won't open with its address.");
            r.Next.Add("If it comes and goes: leave AdeeboMeter running - History shows what happened when it breaks.");
            r.GoTab = "guide:site"; r.GoLabel = "Run A website won't open";
            r.NotEst.Add("Problems that come and go - this is a check of right now.");
            r.NotEst.Add("Whether a particular site or app's own servers are working.");
            around();
        }
    }
}
