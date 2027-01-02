// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== Report for my ISP
    // What a provider's support desk asks for, in the order they ask: where the problem starts, hop by hop with the "loss that
    // doesn't carry on isn't real" rule, the hour-of-day pattern over 7 days, the same moment over two routes, the line itself
    // (cable modem levels when the modem shows them), what was ruled out, the worst moments - and a message to paste.
    // Everything is measured from this PC when you press Run; the report file is written to AdeeboMeter's own folder.
    static partial class IspReport
    {
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string F(double v, string unit) { return double.IsNaN(v) ? "-" : Draw.D1(v, CultureInfo.InvariantCulture) + unit; }
        public static bool Private(IPAddress a)
        {
            if (a == null) return true;
            if (a.AddressFamily == AddressFamily.InterNetworkV6) return a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || IPAddress.IPv6Loopback.Equals(a) || IPAddress.IPv6Any.Equals(a) || (a.GetAddressBytes()[0] & 0xFE) == 0xFC || (a.IsIPv4MappedToIPv6 && Private(a.MapToIPv4()));   /* 20 Dec: loopback, multicast and mapped too */
            var b = a.GetAddressBytes();
            return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
        }
        static double Avg(PathTools.Hop h) { int got = h.Sent - h.Lost; return got > 0 ? h.Sum / got : double.NaN; }
        // hunters11 core L-3: a grey loss figure says why it is grey - the summary and the chips, not only the hop table
        static string LossNote(double l, bool real) { return l >= 1 && !real ? "doesn't carry on past this hop - a router ignoring probes, not real loss" : ""; }
        static double Loss(PathTools.Hop h) { return h.Sent > 0 ? 100.0 * h.Lost / h.Sent : double.NaN; }

        sealed class Route { public bool V6Only; public string Label, Host; public IPAddress Ip; public List<PathTools.Hop> Hops = new List<PathTools.Hop>(); }

        // input: a game you added ("valorant"), a host name or an IP; minutes: 1, 2 or 5
        public static List<string[]> Run(Monitor m, string what, string minutes, Toolkit.Run run) { return Run(m, what, minutes, "", run); }
        // withIp: "yes" adds your public address (one HTTPS request to Cloudflare's trace page) - off unless you type yes
        public static List<string[]> Run(Monitor m, string what, string minutes, string withIp, Toolkit.Run run)
        {
            var rows = new List<string[]>();
            string q = (what ?? "").Trim(); int min; if (!int.TryParse((minutes ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out min) || (min != 1 && min != 2 && min != 5)) min = 2;
            // which target(s): a game -> its best region + the second-best (two routes); otherwise the host you typed (and 1.1.1.1 for comparison)
            var games = Games.All;
            var game = q == "" ? games.FirstOrDefault(z => z.Id == GamePing.Me.Playing)   /* Rosa 5: a game only while it is being played */
                               : games.FirstOrDefault(z => string.Equals(z.Id, q, StringComparison.OrdinalIgnoreCase) || string.Equals(z.Name, q, StringComparison.OrdinalIgnoreCase));
            var routes = new List<Route>();
            if (game != null && game.Servers.Count > 0)
            {
                var best = GamePing.Me.Best(game) ?? game.Servers[0];
                routes.Add(new Route { Label = game.Name + " " + best.Name, Host = best.Host });
                var second = game.Servers.Where(z => z.Name != best.Name).Select(z => new { z, a = GameStat.Avg(GamePing.Me.Stat(game.Id, z).Window(60, 3600)) }).OrderBy(z => double.IsNaN(z.a) ? 9999 : z.a).Select(z => z.z).FirstOrDefault();
                if (second != null) routes.Add(new Route { Label = game.Name + " " + second.Name, Host = second.Host });
            }
            else if (q != "")
            {
                if (!Games.ValidHost(q)) { rows.Add(R(2, "Target", "type a game you added, a host name or an IP", "", "")); return rows; }
                routes.Add(new Route { Label = q, Host = q }); routes.Add(new Route { Label = "Reference (1.1.1.1)", Host = "1.1.1.1" });
            }
            else { routes.Add(new Route { Label = "The internet (1.1.1.1)", Host = "1.1.1.1" }); routes.Add(new Route { Label = "A second route (8.8.8.8)", Host = "8.8.8.8" }); }   /* Rosa 5: nothing typed = the internet in general */
            foreach (var r in routes)
            {
                try { IPAddress ip; var all = IPAddress.TryParse(r.Host, out ip) ? new[] { ip } : Resolve.Addresses(r.Host); r.Ip = all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); if (r.Ip == null && all.Length > 0) r.V6Only = true; }
                catch (SocketException) { r.Ip = null; } catch (ArgumentException) { r.Ip = null; }
            }
            // this report measures IPv4 (the hop probes are IPv4 ICMP): an IPv6 address, or a name with only IPv6 ones, says so
            if (routes.Count > 0 && routes[0].Ip == null && routes[0].V6Only) { rows.Add(R(3, "Target", routes[0].Host + " has only IPv6 addresses - this report measures the IPv4 path only", "", "u")); return rows; }
            foreach (var r in routes.Skip(1).Where(r => r.Ip == null && r.V6Only)) rows.Add(R(3, r.Label, r.Host + " has only IPv6 addresses - left out (this report measures the IPv4 path)", "", "m"));   /* bug-hunt ML-107: said, not silently dropped */
            routes.RemoveAll(r => r.Ip == null);
            // review 1.1.6 P2 #2: one device only - never minutes of probes to a broadcast or multicast address
            foreach (var r in routes.ToList()) { string why = Lab.NotOne(r.Ip); if (why != "") { rows.Add(R(2, r.Label, why, "", "u")); routes.Remove(r); } }
            if (routes.Count == 0) { rows.Add(R(2, "Target", "that address can't be found. Check the spelling, or run What's wrong?", "", "m")); return rows; }

            // 1. trace, then MTR on every route at the same time
            run.Status = L.T("Tracing the path..."); Func<bool> stop = () => run.Stop;
            foreach (var r in routes) { r.Hops = PathTools.Trace(r.Ip, 24, stop); if (run.Stop) return rows; }
            run.Status = string.Format(L.T("Measuring every hop for {0} min (one probe a second each)..."), min);
            var threads = routes.Select(r => new Thread(() => PathTools.Mtr(r.Ip, r.Hops, min * 60, stop, delegate { })) { IsBackground = true }).ToList();
            threads.ForEach(t => t.Start()); threads.ForEach(t => t.Join(min * 60 * 1000 + 30000));
            if (run.Stop) { rows.Add(R(3, "Stopped", "the report needs the full run - press Run again", "", "m")); return rows; }
            run.Status = L.T("Looking up router names...");
            var names = new Dictionary<string, string>();
            var look = routes.SelectMany(r => r.Hops).Where(h => h.Ip != "").Select(h => h.Ip).Distinct().Take(60)
                .Select(ip => System.Threading.Tasks.Task.Factory.StartNew(() => { try { var h = Native.PtrName(ip); return Tuple.Create(ip, h != "" ? h : ip); } catch (SocketException) { return Tuple.Create(ip, ip); } catch (ArgumentException) { return Tuple.Create(ip, ip); } })).ToArray();
            System.Threading.Tasks.Task.WaitAll(look, 5000);
            foreach (var t in look) if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) names[t.Result.Item1] = t.Result.Item2;
            // a private hop's own name (Johns-MacBook.lan) stays out of a report you send: just its address, which is redacted
            Func<string, string> nm = ip => { string n; IPAddress pa; return ip == "" ? "(no answer)" : IPAddress.TryParse(ip, out pa) && Private(pa) ? ip : names.TryGetValue(ip, out n) && n != ip ? n : ip; };

            var main = routes[0];
            // where the provider starts: the first hop after your router. Providers often number their first hops from 10.x or
            // CGNAT 100.64.x space, so "private" alone isn't "home" - only the router itself and 192.168.x hops behind it are
            // (a provider's modem in front of your own router, double NAT)
            string gwIp; lock (m.L) gwIp = m.Gateway;
            int gwIdx = main.Hops.FindIndex(h => h.Ip != "" && h.Ip == gwIp);
            // the router itself not seen on the path (it ignores the trace, or answers from another of its addresses): the first hop
            // that isn't a 192.168 home address is the provider's - 10.x and CGNAT 100.64.x first hops included
            Func<PathTools.Hop, bool> notHome = h => { IPAddress a; if (!IPAddress.TryParse(h.Ip, out a)) return false; var b = a.GetAddressBytes(); return !(b.Length == 4 && b[0] == 192 && b[1] == 168) && !IPAddress.IsLoopback(a) && !(a.IsIPv6LinkLocal); };
            bool vpnOn; lock (m.L) vpnOn = m.VpnUp;
            int firstIsp = main.Hops.FindIndex(Math.Max(0, gwIdx + 1), h => notHome(h));
            // a modem of your own in front of your router often is 10.0.0.1: as near as the router, and it has a settings page - a provider's router shows neither to its customers
            if (firstIsp >= 0 && firstIsp <= gwIdx + 1 && !vpnOn && ModemLike(main.Hops[firstIsp].Ip, Avg(main.Hops[firstIsp]), gwIdx >= 0 ? Avg(main.Hops[gwIdx]) : double.NaN)) { IPAddress ma = IPAddress.Parse(main.Hops[firstIsp].Ip); if (!double.IsNaN(GamePing.TcpMs(ma, 80, 800)) || !double.IsNaN(GamePing.TcpMs(ma, 443, 800))) firstIsp = main.Hops.FindIndex(firstIsp + 1, h => notHome(h)); }
            string verdict = PathTools.MtrVerdict(main.Hops);
            int start = StartOfLoss(main.Hops);
            // carry-over (hunters15): the home router is the gateway when it's on the path, else the first answering hop BEFORE the
            // provider - never just "the first hop that answered", which can be the provider's when the router ignores probes
            var router = gwIdx >= 0 && main.Hops[gwIdx].Sent > 0 && main.Hops[gwIdx].Lost < main.Hops[gwIdx].Sent ? main.Hops[gwIdx] : main.Hops.Take(firstIsp >= 0 ? firstIsp : 0).FirstOrDefault(h => h.Sent > 0 && h.Lost < h.Sent); var end = main.Hops.LastOrDefault(h => h.Sent > 0 && h.Lost < h.Sent);
            bool silentEnd = !main.Hops.Any(h => h.Reached && h.Sent > 0 && h.Lost < h.Sent);
            bool wifi, cable; string ssid, dns; lock (m.L) { wifi = m.AdapterKind.IndexOf("Wi", StringComparison.OrdinalIgnoreCase) >= 0; ssid = m.Ssid; dns = m.DnsServer; var pt = m.Primary != null ? m.Primary.NetworkInterfaceType : System.Net.NetworkInformation.NetworkInterfaceType.Unknown; cable = !wifi && (pt == System.Net.NetworkInformation.NetworkInterfaceType.Ethernet || pt == System.Net.NetworkInformation.NetworkInterfaceType.GigabitEthernet || pt == System.Net.NetworkInformation.NetworkInterfaceType.FastEthernetT || pt == System.Net.NetworkInformation.NetworkInterfaceType.FastEthernetFx || pt == System.Net.NetworkInformation.NetworkInterfaceType.Ethernet3Megabit); }   /* 19 Dec (T3-11): a cable only when the adapter is one - a VPN, a phone or an unknown adapter isn't */

            // finding in one line
            // QA data ML-3: with a VPN on and a private first hop past the router, that hop is the tunnel's - the provider's own
            // network carries the tunnel and can't be seen, so loss from there on is never put on the provider
            IPAddress fa; bool viaTunnel = firstIsp >= 0 && vpnOn && IPAddress.TryParse(main.Hops[firstIsp].Ip, out fa) && Private(fa);
            string place = LossPlace(start, firstIsp, gwIdx, vpnOn, viaTunnel, router != null);
            string finding; int flv = 2;
            if (place == "tunnel") finding = "Loss starts at hop " + main.Hops[start].N + " (" + nm(main.Hops[start].Ip) + ") - inside the VPN tunnel or at its server. Try once with the VPN off: if the loss goes away, it's the VPN's side.";
            else if (place == "unknown") finding = "Loss shows from the first hop that answers, hop " + main.Hops[start].N + " (" + nm(main.Hops[start].Ip) + "). The home router doesn't answer these tests, so the home side wasn't measured: it can be the Wi-Fi, the router or the provider.";
            else if (place == "provider") finding = "Loss starts at hop " + main.Hops[start].N + " (" + nm(main.Hops[start].Ip) + "), inside or past the provider's network, and carries through to the destination. The home network was clean.";
            else if (start >= 0) finding = "Loss starts at hop " + main.Hops[start].N + " - before the provider (" + (wifi ? "Wi-Fi or the router" : "the home network") + "). Fix the home side first.";
            else finding = Quiet(main.Hops, min, out flv);
            rows.Add(R(flv, "Finding", finding, finding == verdict ? "" : verdict, "m"));

            // each part of the path
            rows.Add(R(-1, "EACH PART OF THE PATH", main.Label + " · " + main.Hops.Sum(h => h.Sent) + " probes", "", "m"));
            if (router != null) rows.Add(R(Shown(Loss(router), start >= 0 && router.N >= main.Hops[start].N), "Home router (hop " + router.N + ")", F(Avg(router), " ms") + " avg · worst " + F(router.Worst, " ms") + " · jitter " + F(router.Jit, " ms") + " · loss " + F(Loss(router), "%"), LossNote(Loss(router), start >= 0 && router.N >= main.Hops[start].N), "m"));
            // bug-hunt ML-95: with a VPN on, a private first hop is the tunnel's far end, not the provider (viaTunnel, above)
            if (firstIsp >= 0) { var h = main.Hops[firstIsp]; rows.Add(R(Shown(Loss(h), start >= 0 && h.N >= main.Hops[start].N), (viaTunnel ? "First hop through the VPN tunnel (" : "Provider, first hop (") + h.N + ")", F(Avg(h), " ms") + " avg · worst " + F(h.Worst, " ms") + " · loss " + F(Loss(h), "%") + " · " + nm(h.Ip), LossNote(Loss(h), start >= 0 && h.N >= main.Hops[start].N), "m")); }
            if (start >= 0) { var h = main.Hops[start]; rows.Add(R(2, "Where loss starts (hop " + h.N + ")", F(Avg(h), " ms") + " avg · worst " + F(h.Worst, " ms") + " · loss " + F(Loss(h), "%") + " · " + nm(h.Ip), "", "m")); }
            if (end != null) rows.Add(R(Shown(Loss(end), start >= 0 && end.N >= main.Hops[start].N), (silentEnd ? "Last router that answers (hop " : "Destination (hop ") + end.N + ")", F(Avg(end), " ms") + " avg · worst " + F(end.Worst, " ms") + " · jitter " + F(end.Jit, " ms") + " · loss " + F(Loss(end), "%"), LossNote(Loss(end), start >= 0 && end.N >= main.Hops[start].N), "m"));

            // hop by hop
            // who owns each public hop: only with online lookups switched on (public addresses go to RIPEstat) - otherwise said
            var owners = new Dictionary<string, string>();
            if (Online.On)
            {
                run.Status = L.T("Looking up who owns each network (online lookups are on)...");
                foreach (var ip in main.Hops.Select(h => h.Ip).Where(Online.Shareable).Distinct().Take(30)) { var o = Online.Owner(ip); if (o.Asn != "") owners[ip] = "AS" + o.Asn + (o.Name != "" ? " " + o.Name : ""); }
            }
            rows.Add(R(-1, "HOP BY HOP", "loss at one hop that doesn't continue to the next ones is that router ignoring probes - not a problem" + (Online.On ? "" : " · turn on online lookups (Settings) to name who owns each network"), "", "m"));
            foreach (var h in main.Hops)
            {
                double l = Loss(h); bool real = start >= 0 && h.N >= main.Hops[start].N; string own; owners.TryGetValue(h.Ip, out own);
                rows.Add(R(h.Ip == "" ? 3 : real ? 2 : l >= 1 ? 3 : 0, "Hop " + h.N, nm(h.Ip) + (h.Ip != "" && nm(h.Ip) != h.Ip ? " (" + h.Ip + ")" : "") + (own != null ? " · " + own : "") + " · avg " + F(Avg(h), " ms") + " · worst " + F(h.Worst, " ms") + " · loss " + F(l, "%"), l >= 3 && !real ? "doesn't carry on - not real" : "", "m"));
            }

            // the same moment over two routes
            if (routes.Count > 1)
            {
                rows.Add(R(-1, "SAME TIME, TWO ROUTES", "", "", "m"));
                foreach (var r in routes)
                {
                    var e = r.Hops.LastOrDefault(h => h.Sent > 0 && h.Lost < h.Sent); int s = StartOfLoss(r.Hops);   /* the last hop that answered - a silent tail hop isn't "100% loss" */
                    string handoff = HandOff(r.Hops, nm);
                    rows.Add(R(e == null ? 3 : s >= 0 ? Lv(Loss(e)) : Loss(e) >= 1 ? 3 : 0, r.Label, (e == null ? "doesn't answer ping" : F(Avg(e), " ms") + " avg · loss " + F(Loss(e), "%") + (s < 0 && Loss(e) >= 1 ? " (at that hop only)" : "") + (r.Hops.Any(h => h.Reached && h.Lost < h.Sent) ? "" : " (up to hop " + e.N + " - the end doesn't answer ping)")) + (handoff != "" ? " · leaves the provider at " + handoff : "") + (s >= 0 ? " · loss from hop " + r.Hops[s].N : ""), "", "m"));
                }
                var a0 = routes[0].Hops.LastOrDefault(h => h.Sent > 0 && h.Lost < h.Sent); var a1 = routes[1].Hops.LastOrDefault(h => h.Sent > 0 && h.Lost < h.Sent);
                string h0 = HandOff(routes[0].Hops, nm), h1 = HandOff(routes[1].Hops, nm);
                bool real0 = StartOfLoss(routes[0].Hops) >= 0, real1 = StartOfLoss(routes[1].Hops) >= 0;   /* only loss that carries on counts - not a router ignoring pings */
                if (a0 != null && a1 != null && h0 != "" && h1 != "" && h0 != h1 && real0 != real1)
                    rows.Add(R(1, "What it means", "Only the route that leaves at " + (real0 ? h0 : h1) + " loses packets - the problem is on that hand-off, not your line. Your provider can steer that traffic another way.", "", "i"));
                else rows.Add(R(3, "What it means", h0 == h1 && h0 != "" ? "Both routes leave the provider at the same place, so this comparison can't single out a hand-off." : "No clear difference between the routes in this run.", "", "i"));
            }

            // 7 days by hour of day
            rows.Add(R(-1, "LOSS BY HOUR OF DAY · LAST 7 DAYS", game != null ? game.Name + " history" : "internet check history", "", "h"));
            Dictionary<int, int> badDays; var heat = Heat(game, routes[0], out badDays); var usual = Usual(heat, badDays);
            if (heat.Count == 0) rows.Add(R(3, "Pattern", "no history yet - it builds up while AdeeboMeter runs (History must be on)", "", "h"));
            else
            {
                var bad = usual.Where(kv => kv.Value >= 1).Select(kv => kv.Key).OrderBy(k => k).ToList(); int once = heat.Count(kv => kv.Value >= 1) - bad.Count;
                rows.Add(R(bad.Count > 0 ? 1 : 0, "Hours with loss of 1% or more", bad.Count == 0 ? "none" : string.Join(", ", bad.Select(hr => hr.ToString("00", CultureInfo.InvariantCulture) + ":00")), bad.Count > 0 && bad.All(hr => hr >= 17 && hr <= 23) ? "Evenings only - the classic sign of a busy (congested) link at peak time." : once > 0 ? once + (once == 1 ? " other hour" : " other hours") + " lost some on one day only - not a pattern." : "", "h"));
                for (int hr = 0; hr < 24; hr += 6) rows.Add(R(-2, hr.ToString("00", CultureInfo.InvariantCulture) + "-" + (hr + 5).ToString("00", CultureInfo.InvariantCulture), string.Join("  ", Enumerable.Range(hr, 6).Select(x => { double v; return x.ToString("00", CultureInfo.InvariantCulture) + ":" + (heat.TryGetValue(x, out v) ? v.ToString("0.0", CultureInfo.InvariantCulture) + "%" : "-"); })), "", "h"));
            }

            // the line
            rows.Add(R(-1, "THE LINE", "", "", "m"));
            rows.Add(R(wifi ? 1 : cable ? 0 : 3, "Connection", wifi ? "Wi-Fi - a provider will ask you to test on a cable first" : cable ? "Ethernet (cable)" : "not Wi-Fi or a cable here (a VPN, a phone or another adapter) - a provider will ask for a cable test", "", "w"));
            rows.Add(R(3, "DNS", string.IsNullOrEmpty(dns) ? "-" : dns, "", "w"));
            int pmtu; lock (m.L) pmtu = m.PrimaryMtu;
            bool v6 = AdeeboMeter.Nics.All().Any(n => { try { return n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && n.GetIPProperties().UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetworkV6 && !u.Address.IsIPv6LinkLocal && !Private(u.Address)); } catch (System.Net.NetworkInformation.NetworkInformationException) { return false; } });   /* one failing adapter must not sink the report */
            rows.Add(R(3, "Addresses", "IPv4" + (v6 ? " and IPv6 (a public IPv6 address)" : " only - no public IPv6") + (pmtu > 0 ? " · adapter MTU " + pmtu : ""), "", "w"));
            var spd = SpeedTest.Last;
            if (spd != null && Clock.Age(spd.T).TotalHours < 24) rows.Add(R(spd.Grade == "" ? 3 : spd.Grade.StartsWith("A", StringComparison.Ordinal) ? 0 : spd.Grade == "B" ? 1 : 2, "Speed and queueing", SpeedTest.Mbps(spd.Down) + " down" + (spd.NoUpload ? "" : " / " + SpeedTest.Mbps(spd.Up) + " up") + " Mbps · ping " + F(spd.Idle, " ms") + " idle, " + (double.IsNaN(spd.LoadDown) && double.IsNaN(spd.LoadUp) ? "-" : F(Math.Max(double.IsNaN(spd.LoadDown) ? 0 : spd.LoadDown, double.IsNaN(spd.LoadUp) ? 0 : spd.LoadUp), " ms")) + " busy · grade " + (spd.Grade == "" ? "-" : spd.Grade) + " · " + spd.T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM, HH:mm"), CultureInfo.CurrentCulture) + " to " + spd.Server, spd.Grade != "" && !spd.Grade.StartsWith("A", StringComparison.Ordinal) ? "The delay grows a lot when the line is full (bufferbloat) - that is the router's queue, usually fixed with Smart Queue / SQM on the router, not by the provider." : "", "m"));
            else rows.Add(R(3, "Speed and queueing", "not measured today - press Test my speed on the home page, then make the report again", "", "u"));
            if (string.Equals((withIp ?? "").Trim(), "yes", StringComparison.OrdinalIgnoreCase) && Policy.NoOnline) rows.Add(R(3, "Public IP", "not asked - online lookups are turned off by your IT team", "", "u"));   /* review 1.1.6 P2 #10 */
            else if (string.Equals((withIp ?? "").Trim(), "yes", StringComparison.OrdinalIgnoreCase))
            {
                run.Status = L.T("Asking Cloudflare for your public address (you said yes)...");
                string pub = PublicIp(); rows.Add(R(3, "Your public address", pub != "" ? pub : "couldn't get it", "Your provider can find your line by it. Leave it out if you'll post the report publicly.", "m"));
            }
            bool pcFine = false;
            {
                var pts = PcRecord.Last(900); var hs = HwSpecs.Get(); var nl = HwTools.NetLinkIssue(m, hs);
                if (pts.Count >= 6) { var pcr = PcRow(pts); pcFine = pcr[0] == "0"; rows.Add(pcr); }
                if (nl != null) rows.Add(R(int.Parse(nl[0], CultureInfo.InvariantCulture), "This PC's link", nl[2], nl[3], "w"));
                else if (!double.IsNaN(hs.NicMbps)) { var sp0 = SpeedTest.Last; bool wide = hs.NicMbps >= 1000 || (sp0 != null && !double.IsNaN(sp0.Down) && hs.NicMbps >= sp0.Down * 1.5); rows.Add(R(wide ? 0 : 3, "This PC's link", hs.NicKind + " at " + HwSpecs.Fmt(hs.NicMbps) + " Mbps" + (wide ? " - wide enough" : " - compare it with your plan's speed"), "", "w")); }   /* 19 Dec (T3-11): "wide enough" only when it is */
            }
            run.Status = L.T("Reading the cable modem (if it shows its levels)...");
            foreach (var l in Modem()) rows.Add(l);

            // worst moments: spikes and outages
            rows.Add(R(-1, "WORST MOMENTS", "", "", "m"));
            List<Spike> sp; lock (GamePing.Me.Spikes) sp = GamePing.Me.Spikes.Where(z => game != null && z.Game == game.Id)   /* a typed host: other games' spikes aren't about it */.OrderByDescending(z => z.Ms).Take(5).ToList();
            foreach (var s in sp) rows.Add(R(1, s.T.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm:ss"), CultureInfo.CurrentCulture), s.Server + " " + F(s.Normal, "") + " -> " + F(s.Ms, " ms") + " · " + s.Blame, "", "m"));
            /* 19 Dec (T115-1): the worst (longest) first, like the spikes, and the rest counted */
            var outs = Outages.Last(m, 7).OrderByDescending(o => o.Len).ToList();
            foreach (var o in outs.Take(5)) rows.Add(R(2, "Internet outage", Outages.Text(o), "", "h"));
            if (outs.Count > 5) rows.Add(R(3, "More outages", "+" + (outs.Count - 5) + " shorter ones this week", "", "h"));
            var spells = SlowWeek(outs).OrderBy(s => s.Elsewhere == "" ? 0 : 1).ThenByDescending(s => s.Minutes).ToList();
            foreach (var s in spells.Take(5)) rows.Add(R(s.Elsewhere == "" ? 1 : 3, "Slow spell", SpellText(s), "", "h"));
            if (spells.Count > 5) rows.Add(R(3, "More slow spells", "+" + (spells.Count - 5) + " shorter ones this week, " + spells.Skip(5).Sum(s => s.Minutes) + " minutes together", "", "h"));
            if (sp.Count == 0) rows.Add(R(3, "Spikes", "none recorded yet", "", "m"));
            // the rest of the week's evidence: every slow moment the streaming, trading and gaming records put past the router
            var pm = Weekly.ProviderMoments(7);
            if (pm.Count > 0)
            {
                rows.Add(R(-1, "FROM YOUR RECORDS · LAST 7 DAYS", pm.Count + (pm.Count == 1 ? " slow moment" : " slow moments") + " while streaming, trading or gaming - each with your router answering fine, so past it", "", "h"));
                foreach (var e in pm.Take(12)) rows.Add(R(1, e.T.ToString(AdeeboMeter.Draw.Loc("ddd d MMM HH:mm"), CultureInfo.CurrentCulture), e.What + " · " + e.Text, "", "h"));
                if (pm.Count > 12) rows.Add(R(3, "And", (pm.Count - 12) + " more - the Streaming and Trading pages keep each record with its evidence", "", "h"));
            }

            // what's already ruled out - the first things a support desk asks you to check
            var ruled = new List<string>();
            var hop1 = router;   /* carry-over: the real home router, not whichever hop came first */
            if (hop1 != null && hop1.Sent > 0 && Loss(hop1) < 1 && Avg(hop1) < 10) ruled.Add("the home network - the router answered " + (hop1.Lost == 0 ? "every probe" : (hop1.Sent - hop1.Lost) + " of " + hop1.Sent + " probes") + ", in " + F(Avg(hop1), " ms"));
            int sig; lock (m.L) sig = m.WifiSignal;
            if (wifi && sig >= 60) ruled.Add("Wi-Fi signal (" + sig + "%)"); else if (cable) ruled.Add("Wi-Fi - measured on a cable");
            double dnsMs = m.Dns.Avg(10); if (!double.IsNaN(dnsMs) && dnsMs < 100) ruled.Add("DNS - names look up in " + Math.Round(dnsMs) + " ms");
            if (pcFine) ruled.Add("this PC - its processor, memory, disk and drivers were fine for the last 15 minutes");
            if (spd != null && Clock.Age(spd.T).TotalHours < 24 && spd.Grade.StartsWith("A", StringComparison.Ordinal)) ruled.Add("the router's queue - grade " + spd.Grade + " under load");
            rows.Add(R(-1, "ALREADY RULED OUT", "", "", "m"));
            if (ruled.Count == 0) rows.Add(R(3, "Nothing yet", "fix what the report found on the home side first, then run it again", "", "m"));
            foreach (var r in ruled) rows.Add(R(0, "Checked", r, "", "m"));

            // the message to paste, and the report file
            string full = GameSession.Redact(Message(finding, routes, main, start, firstIsp, wifi, cable, nm, usual, place, flv, end == null ? 0 : end.Lost, end == null ? 0 : end.Sent, min), ssid);   /* pasted into a support chat: no home addresses, no Wi-Fi name */
            // 28 Nov (Adeeb): the message people actually send is a few words, in their own language; the detailed one stays for a network team
            // QA data ML-2: "my PC and router were checked" only when both were - a DNS or Wi-Fi line isn't the router
            string msg = Short(usual, place == "provider", ruled.Any(z => z.StartsWith("the home network", StringComparison.Ordinal)) && ruled.Any(z => z.StartsWith("this PC", StringComparison.Ordinal)), wifi, place == "tunnel", place, flv, end == null ? 0 : end.Lost, end == null ? 0 : end.Sent, min);
            rows.Add(R(-1, "MESSAGE FOR YOUR PROVIDER'S SUPPORT CHAT", "click to copy", "", "i"));
            rows.Add(new[] { "3", "Message", msg, "", "i", "copy:" + msg });
            rows.Add(new[] { "3", "For their network team", full, "", "i", "copy:" + full });
            string file = Save(rows, ssid, new Visual { Main = main, Routes = routes, Start = start, FirstIsp = firstIsp, GwIdx = gwIdx, Nm = nm, Owners = owners, Heat = heat, Often = usual, Place = place, Wifi = wifi, Tunnel = place == "tunnel", Finding = finding, Ruled = ruled, Msg = msg, Minutes = min, Game = game });
            if (file != null) rows.Add(new[] { "0", "Report saved", Path.GetFileName(file) + " - open it in your browser and Print > Save as PDF to attach it", "", "m", "show:" + file });
            string csv = SaveCsv(routes, file);
            if (csv != null) rows.Add(new[] { "3", "Raw data", Path.GetFileName(csv) + " - every hop of every route, for a network engineer", "", "m", "show:" + csv });
            try { rows.AddRange(IspEvidence.IspRows()); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("isp evidence: " + e.Message); }   /* 20 Dec: the record behind the test - incidents and the months measured */
            return rows;
        }
        // 22 Dec: this PC over the last 15 minutes, by the same judge as Home and What's wrong? (Situation): a processor held back, short
        // memory, a driver or a waiting disk counts too - it said "healthy: the slowness isn't the computer" from two averages
        internal static string[] PcRow(List<PcRecord.Pt> pts)
        {
            Func<Func<PcRecord.Pt, double>, double> avg = f => pts.Select(f).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Average();
            var x = new Situation.In { Cpu = avg(p => p.Cpu), Mem = avg(p => p.Mem), Disk = avg(p => p.Busy) }; PcRecord.Into(x, pts);
            var sit = Situation.Judge(x); var w = sit.Worst(Situation.Part.Pc); int lv = sit.Of(Situation.Part.Pc); const string name = "This PC (last 15 min)";
            string read = "processor " + F(x.Cpu, "%") + ", memory " + F(x.Mem, "%") + ", disk " + F(x.Disk, "%") + " busy";
            if (w != null) return R(w.Lv, name, "not fine - " + Investigate.PcLine(w, sit) + " (" + read + ")", "Put this right before blaming the line: it can feel just like a slow connection.", "m");
            if (double.IsNaN(x.Cpu) && double.IsNaN(x.Mem) && double.IsNaN(x.Disk)) return R(3, name, "not measured - Windows gave no processor, memory or disk counters", "", "u");   /* hunt 19 T3-2/T16-1: no exoneration without a measurement */
            return lv != 0 ? R(3, name, "only partly measured (" + read + "), so it can't be ruled out", "", "u") : R(0, name, "healthy - " + read + ": the slowness isn't the computer", "", "m");
        }
        // 22 Dec: the week's slow spells from the minutes History keeps - the line's trouble as the monthly record counts it (the router
        // answered, checks past it were lost or slow for this network), never minutes on a VPN or inside an outage. Slow, not down.
        internal sealed class Spell { public DateTime From, To; public int Minutes; public double Ms = double.NaN, Loss = double.NaN; public string Elsewhere = ""; /* another network than the one now: its name - not this provider's */ }
        internal static List<Spell> Slow(DateTime date, History.Day day, string net, double usualNet, List<Outages.O> outs)
        {
            var l = new List<Spell>(); Spell s = null;
            for (int i = 0; i < day.M.Count && i < day.Net.Count; i++)
            {
                if (net != "" && day.Net[i] != net || i < day.Link.Count && (day.Link[i] ?? "").Contains("v")) continue;
                var x = day.M[i]; if (!Passport.LineBad(x, usualNet)) continue;
                var t = date.Date.AddSeconds(x[0]); if (outs.Any(o => t >= o.From.AddMinutes(-1) && t <= o.From + o.Len)) continue;
                if (s == null || (t - s.To).TotalMinutes > 10) { s = new Spell { From = t }; l.Add(s); }
                s.To = t; s.Minutes++; if (double.IsNaN(s.Ms) || x[6] > s.Ms) s.Ms = x[6]; if (double.IsNaN(s.Loss) || x[11] > s.Loss) s.Loss = x[11];
            }
            return l;
        }
        internal static string SpellText(Spell s)
        {
            return s.From.ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture) + (s.Minutes > 1 ? "-" + s.To.ToString("HH:mm", CultureInfo.InvariantCulture) : "") + " · " + s.Minutes + (s.Minutes == 1 ? " minute" : " minutes") + " slow or losing replies past your router"
                + (double.IsNaN(s.Ms) ? "" : " · up to " + F(s.Ms, " ms")) + (s.Loss > 0 ? " · up to " + F(s.Loss, "%") + " of the checks lost" : "") + (s.Elsewhere == "" ? "" : " · on another network" + (s.Elsewhere == "unnamed" ? "" : " (" + s.Elsewhere + ")") + ", so maybe not this provider");
        }
        static List<Spell> SlowWeek(List<Outages.O> outs)
        {
            var l = new List<Spell>(); string now = Brain.NetKey;
            for (int i = 6; i >= 0; i--)
                try
                {
                    var date = DateTime.Today.AddDays(-i); var day = History.Load(date);
                    foreach (var key in day.Net.Where(k => k != "" && k != "offline").Distinct().ToList())
                    {
                        double ug, un; Baseline.Usual(key, out ug, out un); string label = Baseline.LabelOf(key);
                        foreach (var s in Slow(date, day, key, un, outs)) { if (now != "" && key != now) s.Elsewhere = label == "" ? "unnamed" : label; l.Add(s); }
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("isp slow spells: " + e.Message); }
            return l;
        }
        // loss at a hop that doesn't carry on is that router ignoring probes: amber at most, never red
        static int Shown(double loss, bool real) { int l = Lv(loss); return real || l == 0 ? l : 3; }   /* release check 24 Nov: loss that stops at that hop is a router ignoring probes - said, not coloured (a report for the provider said "loss 47%" in amber on the home router) */
        static int Lv(double loss) { return double.IsNaN(loss) ? 3 : loss >= 3 ? 2 : loss >= 1 ? 1 : 0; }
        // the finding when no loss carries on from a hop: MTR's own verdict decides - a path that went dark, answered nothing, or loses
        // a little all the way is never "no real loss"
        internal static string Quiet(List<PathTools.Hop> hops, int min, out int lv)
        {
            string v = PathTools.MtrVerdict(hops, out lv);
            if (lv == 1 && v.StartsWith("Loss at the destination only", StringComparison.Ordinal)) { lv = 0; return "Only the destination drops some probes - it rate-limits pings; the path itself is clean."; }
            if (lv != 0) return v;
            var end = hops.LastOrDefault(h => h.Sent > 0 && h.Lost < h.Sent); bool silentEnd = !hops.Any(h => h.Reached && h.Sent > 0 && h.Lost < h.Sent);
            return (silentEnd && end != null ? "The destination doesn't answer pings, so this is judged up to the last router that does (hop " + end.N + "). " : "") + "No real loss on the path during the " + min + "-minute run. If it's an evening problem, run it again in the evening - the 7-day pattern below shows when.";
        }
        // the first hop whose loss carries on to the end (the same rule as MtrVerdict)
        public static int StartOfLoss(List<PathTools.Hop> hops) { return PathTools.LossStart(hops); }
        // where the route leaves the provider: the last hop whose name shares the first public hop's domain (rDNS), else "-"
        internal static string HandOff(List<PathTools.Hop> hops, Func<string, string> nm)
        {
            var pub = hops.Where(h => { IPAddress a; return IPAddress.TryParse(h.Ip, out a) && !Private(a); }).ToList(); if (pub.Count < 2) return "";
            Func<string, string> dom = n => IsIp(n) || n.IndexOf('.') < 0 ? "" : DestCheck.OwnerOf(n) ?? "";   /* knows .co.uk and .com.au: two providers there aren't one */
            string isp = dom(nm(pub[0].Ip)); if (isp == "") return "";
            var outHop = pub.FirstOrDefault(h => dom(nm(h.Ip)) != isp && dom(nm(h.Ip)) != "");
            return outHop == null ? "" : nm(outHop.Ip);
        }
        static bool IsIp(string n) { IPAddress a; return IPAddress.TryParse(n, out a); }
        // a History minute on this network and outside a VPN ("" = the network isn't known: every one counts)
        internal static bool OnLine(History.Day d, int i, string key) { return (key == "" || i >= d.Net.Count || d.Net[i] == key) && !(i < d.Link.Count && (d.Link[i] ?? "").Contains("v")); }
        // hour of day -> average loss % over 7 days
        // 1 Jan 2027: one bad evening isn't "in the evenings" - an hour is named when it lost 1% or more on two days at least
        internal static Dictionary<int, double> Usual(Dictionary<int, double> heat, Dictionary<int, int> badDays) { return heat.Where(kv => { int n; return kv.Value < 1 || badDays.TryGetValue(kv.Key, out n) && n >= 2; }).ToDictionary(kv => kv.Key, kv => kv.Value); }
        static Dictionary<int, double> Heat(Game game, Route main, out Dictionary<int, int> badDays)
        {
            badDays = new Dictionary<int, int>(); string key = Brain.NetKey;   /* this line only: loss at the office, on a hotspot or inside a VPN isn't this provider's */
            var sum = new Dictionary<int, List<double>>();
            for (int d = 0; d < 7; d++)
            {
                var day = DateTime.Today.AddDays(-d); var was = sum.ToDictionary(kv => kv.Key, kv => kv.Value.Count);
                if (game != null)
                {
                    var srv = game.Servers.FirstOrDefault(z => z.Host == main.Host);
                    foreach (var r in GameHistory.Read(day, game.Id).Where(z => srv == null || z.Server == srv.Name))
                        if (!double.IsNaN(r.Loss)) { List<double> l; if (!sum.TryGetValue(r.T.Hour, out l)) sum[r.T.Hour] = l = new List<double>(); l.Add(r.Loss); }
                }
                else if (Cfg.History)
                {
                    var hd = History.Load(day);
                    foreach (var row in hd.M.Where((z, i) => OnLine(hd, i, key))) if (row.Length > 11 && !double.IsNaN(row[11])) { int hr = (int)(row[0] / 3600); List<double> l; if (!sum.TryGetValue(hr, out l)) sum[hr] = l = new List<double>(); l.Add(row[11]); }
                }
                foreach (var kv in sum) { int w0; was.TryGetValue(kv.Key, out w0); if (kv.Value.Count > w0 && kv.Value.Skip(w0).Average() >= 1) { int n; badDays.TryGetValue(kv.Key, out n); badDays[kv.Key] = n + 1; } }
            }
            return sum.ToDictionary(kv => kv.Key, kv => kv.Value.Average());
        }
        // cable modems (DOCSIS) often show their signal page at 192.168.100.1 without a password; read it once, 3 s each, never log in
        internal static bool ModemLike(string ip, double ms, double routerMs)
        {
            IPAddress a; if (!IPAddress.TryParse(ip, out a) || !Private(a) || double.IsNaN(ms)) return false; var b = a.GetAddressBytes(); if (b.Length != 4 || b[0] == 100) return false;
            return (b[3] == 1 || b[3] == 254 || b[3] == 138) && ms <= (double.IsNaN(routerMs) ? 2 : routerMs + 2);
        }
        // the modem counts since it started. Two readings say how fast it grows: errors an hour, or NaN (the first reading, a restart, or too soon to say)
        internal static double ErrRate(double was, DateTime wasAt, double now, DateTime at) { double h = (at - wasAt).TotalHours; return double.IsNaN(was) || now < was || h < 0.25 || h > 24 * 30 ? double.NaN : (now - was) / h; }
        static double Errs(double now)
        {
            var r = Store.Read("modem-errors.txt").FirstOrDefault(z => z.Length > 1); double was = double.NaN, rate = double.NaN; DateTime at = DateTime.MinValue; var C = CultureInfo.InvariantCulture;
            if (r != null && double.TryParse(r[0], NumberStyles.Float, C, out was) && DateTime.TryParseExact(r[1], "o", C, DateTimeStyles.RoundtripKind, out at)) rate = ErrRate(was, at, now, DateTime.UtcNow);
            if (r == null || double.IsNaN(was) || now < was || !double.IsNaN(rate) || (DateTime.UtcNow - at).TotalDays > 30) Store.Write("modem-errors.txt", new[] { new[] { now.ToString("0", C), DateTime.UtcNow.ToString("o", C) } });
            return rate;
        }
        internal static int ModemLv(bool levels, bool fewErrors) { return !levels ? 1 : fewErrors ? 0 : 3; }
        static List<string[]> Modem()
        {
            var r = new List<string[]>();
            foreach (var path in new[] { "/cmSignalData.htm", "/cmconnectionstatus.html", "/RgConnect.asp", "/" })
            {
                string body = Get("http://192.168.100.1" + path); if (body == null) continue;
                var snr = Nums(body, @"(?i)SNR[^0-9-]{0,80}?(-?\d{1,2}(?:\.\d)?)\s*dB"); var pwr = Nums(body, @"(?i)Power(?: Level)?[^0-9-]{0,80}?(-?\d{1,2}(?:\.\d)?)\s*dBmV");
                var unc = Nums(body, @"(?i)Uncorrect\w*[^0-9]{0,80}?(\d{1,12})");
                if (snr.Count == 0 && pwr.Count == 0) continue;
                // the page lists both directions: downstream power sits around 0 (-7 to +7 dBmV is normal), upstream (what the modem
                // transmits) around +35 to +51 - judged apart. Uncorrectable errors are real data loss: thousands of them is a line problem.
                var down = pwr.Where(v => v < 20).ToList(); var upP = pwr.Where(v => v >= 20).ToList(); pwr = down.Count > 0 ? down : pwr;
                // ISP-L4: the published acceptable ranges (DOCSIS 3.0): downstream -15 to +15 dBmV, upstream 35 to 52 dBmV, SNR 30 dB or more
                bool okSnr = snr.Count == 0 || snr.Min() >= 30, okPwr = (down.Count == 0 || (down.Min() >= -15 && down.Max() <= 15)) && (upP.Count == 0 || (upP.Min() >= 35 && upP.Max() <= 52)), okUnc = unc.Count == 0 || unc.Sum() < 10000;   /* counted since the modem started, a day or a year ago: said, never a fault by itself */
                double rate = unc.Count == 0 ? double.NaN : Errs(unc.Sum()); bool grows = rate >= 1000; if (!double.IsNaN(rate)) okUnc = !grows;   /* two readings: how fast it grows is what counts, not how old the modem is */
                r.Add(R(grows ? Math.Max(1, ModemLv(okSnr && okPwr, true)) : ModemLv(okSnr && okPwr, okUnc), "Cable modem (192.168.100.1)", "SNR " + (snr.Count > 0 ? snr.Min().ToString("0.#", CultureInfo.InvariantCulture) + " dB (lowest)" : "-") + " · power " + (pwr.Count > 0 ? pwr.Min().ToString("0.#", CultureInfo.InvariantCulture) + " to " + pwr.Max().ToString("0.#", CultureInfo.InvariantCulture) + " dBmV" : "-") + (down.Count > 0 && upP.Count > 0 ? " · upstream " + upP.Min().ToString("0.#", CultureInfo.InvariantCulture) + " to " + upP.Max().ToString("0.#", CultureInfo.InvariantCulture) + " dBmV" : "") /* QA data L-2: the upstream number too, so it can be quoted */ + " · uncorrectable " + (unc.Count > 0 ? unc.Sum().ToString("0", CultureInfo.InvariantCulture) : "-"), !okSnr || !okPwr ? "Signal levels are outside the usual range - worth telling the provider (they can see the same numbers)." : grows ? "The signal levels are fine, but data is being lost: about " + rate.ToString("0", CultureInfo.CurrentCulture) + " errors an hour since the last reading. Worth telling the provider." : !okUnc ? "The signal levels are fine. The uncorrectable errors are counted since the modem last started, so the number alone doesn't say when they happened. Run this again in an hour: if it grows by thousands, tell the provider." : "The line's signal is in the normal range.", "m"));
                return r;
            }
            r.Add(R(3, "Cable modem", "not readable - fibre / DSL, a locked modem, or no modem page at 192.168.100.1", "", "m"));
            return r;
        }
        static List<double> Nums(string body, string rx) { return Regex.Matches(body, rx).Cast<Match>().Take(64).Select(mm => { double v; return double.TryParse(mm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }).Where(v => !double.IsNaN(v)).ToList(); }
        static string Get(string url) { return Get(url, 1); }
        // one redirect is followed when it stays on the modem itself (a status page that moved): never off to another host
        static string Get(string url, int redirects)
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url); req.Timeout = 3000; req.ReadWriteTimeout = 3000; req.AllowAutoRedirect = false; req.Proxy = null;
                using (var resp = (HttpWebResponse)req.GetResponse()) using (var s = resp.GetResponseStream()) using (var rd = new StreamReader(s))
                {
                    int code = (int)resp.StatusCode; string loc = resp.Headers["Location"] ?? ""; Uri next;
                    if (code >= 300 && code < 400 && loc != "" && redirects > 0 && Uri.TryCreate(new Uri(url), loc, out next) && next.Host == new Uri(url).Host && (next.Scheme == "http" || next.Scheme == "https")) return Get(next.ToString(), redirects - 1);
                    var buf = new char[512 * 1024]; int n = Toolkit.ReadSome(rd, buf, 10000);
                    return new string(buf, 0, n);
                }
            }
            catch (Exception e) { if (!(e is WebException || e is IOException || e is NotSupportedException || e is UriFormatException)) throw; return null; }
        }
        static string Runs(List<int> hours)
        {
            var parts = new List<string>(); int i = 0;
            while (i < hours.Count) { int a = hours[i], b = a; while (i + 1 < hours.Count && hours[i + 1] == b + 1) { i++; b++; } parts.Add(a.ToString("00", CultureInfo.InvariantCulture) + ":00-" + ((b + 1) % 24).ToString("00", CultureInfo.InvariantCulture) + ":00"); i++; }
            return string.Join(", ", parts);
        }
        // where the loss starts, for the finding and both messages: "tunnel" (a VPN's, past the router - the provider can't be
        // seen), "provider", "home", "unknown" (the home side never answered), or "" (no loss that carries on)
        internal static string LossPlace(int start, int firstIsp, int gwIdx, bool vpnOn, bool viaTunnel, bool homeSeen = true)
        {
            if (start < 0) return "";
            if (viaTunnel && start >= firstIsp) return "tunnel";
            if (firstIsp >= 0 && start >= firstIsp) return homeSeen || start > firstIsp ? "provider" : "unknown";   /* 1 Jan 2027: nothing before it answered - a lossy Wi-Fi looks the same. A clean first hop clears the home side too */
            if (vpnOn && gwIdx < 0) return "tunnel";
            return "home";
        }
        // a few words in the app's language: what, when, that the home side is ruled out, the ask
        internal static string Short(Dictionary<int, double> heat, bool inTheirs, bool homeChecked, bool wifi) { return Short(heat, inTheirs, homeChecked, wifi, false); }
        internal static string Short(Dictionary<int, double> heat, bool inTheirs, bool homeChecked, bool wifi, bool vpn) { return Short(heat, inTheirs, homeChecked, wifi, vpn, inTheirs ? "provider" : vpn ? "tunnel" : "", 2, 0, 0, 0); }
        // 22 Dec: the message says only what the report found (place, flv: its finding; lost of sent: at the end of the path). Nothing found
        // is said as that, and isn't a complaint; loss that starts at home isn't put to the provider
        internal static string Short(Dictionary<int, double> heat, bool inTheirs, bool homeChecked, bool wifi, bool vpn, string place, int flv, int lost, int sent, int min)
        {
            var bad = heat.Where(kv => kv.Value >= 1).Select(kv => kv.Key).OrderBy(k => k).ToList(); bool now = place != "" || LostNow(flv, lost, sent);
            if (!now && bad.Count == 0) return flv == 3 ? L.T("My test couldn't tell whether my line loses packets, so there's nothing to report yet. I'll run it again when the trouble is back.") : string.Format(L.T("My {0}-minute test found no packet loss on my line, so there's nothing to report yet. I'll run it again when the trouble is back."), min);
            string s = bad.Count > 0 ? string.Format(CultureInfo.CurrentCulture, L.T("Hi - my internet loses packets at {0} this week."), Runs(bad)) : lost > 0 && sent > 0 ? string.Format(L.T("Hi - my internet is losing packets: {0} of {1} got no reply in a {2}-minute test."), lost, sent, min) : L.T("Hi - my internet keeps losing packets.");
            if (place == "home") return s + " " + L.T("The loss starts on my side, at my Wi-Fi or router, so I'll fix that first.");
            if (inTheirs) s += " " + L.T("The trouble starts past my router, inside your network.");
            else if (vpn) s += " " + L.T("I use a VPN, and the loss starts inside it - I'll test again with the VPN off.");
            else if (place == "unknown") s += " " + L.T("My router doesn't answer these tests, so I can't tell yet which side it starts on.");
            else if (!now) s += " " + L.T("My test just now ran clean, so please look at those hours.");
            else if (homeChecked && !wifi) s += " " + L.T("I checked my PC and router and found no problem there.");
            return s + " " + L.T("Could you check my line? I have a full report if you need it.");
        }
        static bool LostNow(int flv, int lost, int sent) { return (flv == 1 || flv == 2) && lost >= Situation.LossAfter && lost < sent; }
        static string Message(string finding, List<Route> routes, Route main, int start, int firstIsp, bool wifi, bool cable, Func<string, string> nm, Dictionary<int, double> heat, string place, int flv, int lostEnd, int sentEnd, int min)
        {
            var sb = new StringBuilder("Hi - ");
            var bad = heat.Where(kv => kv.Value >= 1).Select(kv => kv.Key).OrderBy(k => k).ToList(); bool now = start >= 0 || LostNow(flv, lostEnd, sentEnd);
            if (!now && bad.Count == 0) return (flv == 3 ? "This test couldn't tell whether the line loses packets." : "No packet loss was found on this line in a " + min + "-minute test, and the hours on record this week show none.") + " There is nothing to report yet; I'll run it again when the trouble is back.";
            // ISP-ML3: the bad hours exactly, as runs (18:00-20:00, 22:00-23:00) - never one span that claims the clean hours in between
            if (bad.Count > 0) sb.Append("I see packet loss " + (bad.All(h => h >= 17 && h <= 23) ? "in the evenings (" : "at (") + Runs(bad) + ") over the last week. ");
            var gw = firstIsp > 0 ? main.Hops.Take(firstIsp).FirstOrDefault(h => h.Sent > 0 && h.Lost < h.Sent) : null;
            var rt = gw;   /* "my router answering normally" only when the router itself was seen (carry-over: not the provider's first hop) */
            bool routerFine = rt != null && Loss(rt) < 1 && !(start >= 0 && rt.N >= main.Hops[start].N);
            sb.Append(wifi ? "This was measured on Wi-Fi. " : !cable ? "" : routerFine ? "This was measured on a cable, with my router answering normally. " : "This was measured on a cable. ");
            if (start >= 0) sb.Append("The loss starts at hop " + main.Hops[start].N + " (" + nm(main.Hops[start].Ip) + ") and continues to the destination (" + main.Label + "). ");
            if (place == "tunnel") sb.Append("This ran through a VPN and the loss starts inside its tunnel, so your network can't be seen in this trace - I'll repeat it with the VPN off. ");
            if (routes.Count > 1) { var e0 = routes[0].Hops.LastOrDefault(h => h.Sent > 0 && h.Lost < h.Sent); var e1 = routes[1].Hops.LastOrDefault(h => h.Sent > 0 && h.Lost < h.Sent); bool r0 = StartOfLoss(routes[0].Hops) >= 0, r1 = StartOfLoss(routes[1].Hops) >= 0; if (e0 != null && e1 != null && r0 != r1) sb.Append("At the same time " + routes[1].Label + " had " + F(Loss(e1), "%") + " loss against " + F(Loss(e0), "%") + ". "); }
            if (now) { if (lostEnd > 0 && sentEnd > 0) sb.Append("At the far end " + lostEnd + " of " + sentEnd + " probes got no reply in a " + min + "-minute test. "); }
            else sb.Append("The " + min + "-minute test just now ran clean. ");
            if (place == "home") { sb.Append("The loss starts on my side of the line, so I'll fix that first and test again."); return sb.ToString(); }
            if (place == "unknown") sb.Append("My router doesn't answer these tests, so I can't rule out my own side yet. ");
            sb.Append(place == "provider" ? "Could your network team check that link, or route this traffic another way? " : "Could you check my line? ");
            sb.Append("I have the full report and raw data if you'd like them.");
            return sb.ToString();
        }
        // a self-contained web page in AdeeboMeter's own folder (data\reports); internal addresses, hardware addresses and the Wi-Fi name removed
        static string Save(List<string[]> rows, string ssid, Visual v)
        {
            try
            {
                string dir = Path.Combine(Program.DataDir, "reports"); Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "ISP-report-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".html");
                var sb = new StringBuilder("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Connection quality report</title><style>body{font:15px/1.55 'Segoe UI Variable Text','Segoe UI',system-ui,sans-serif;color:#16191E;background:#fff;max-width:900px;margin:40px auto;padding:0 20px}h1{font-size:26px;line-height:1.15;margin:0 0 2px;font-weight:700;letter-spacing:-.01em}h2{font-size:19px;line-height:1.25;margin:0 0 6px;font-weight:700}h3{font-size:16px;margin:22px 0 4px;font-weight:700}section{padding:22px 0;border-top:1px solid #DDE1E7;break-inside:avoid}.top{display:flex;gap:14px;align-items:center;margin:0 0 20px}.top .logo{flex:none}.meta{margin:0;color:#5A6270;font-size:13px}.answer{border:0;padding-top:4px}.big{font-size:22px;font-weight:700;line-height:1.3;margin:0 0 18px;max-width:42em}.cap{font-size:13px;color:#5A6270;margin:0 0 12px;max-width:62em}.ruled{list-style:none;margin:6px 0 0;padding:0}.ruled li{display:flex;gap:8px;align-items:center;margin:4px 0}.ask{margin:6px 0 0;padding-left:1.3em}.ask li{margin:0 0 6px}.msg{background:#F1F3F6;border-radius:10px;padding:14px 16px;white-space:pre-wrap}table{border-collapse:collapse;width:100%;font-size:14px}td{padding:6px 8px;border-bottom:1px solid #EEF0F3;vertical-align:top}td.n{font-weight:600;width:240px}.l2{color:#B42318}.l1{color:#875A00}.m{color:#5A6270;font-size:12.5px}.box{background:#F1F3F6;border-radius:10px;padding:12px 14px}.pb{break-before:page;page-break-before:always;height:0}.tier{margin-top:28px}svg{max-width:100%;height:auto;display:block}::selection{background:rgba(17,85,224,.25)}@media print{body{margin:0 auto;max-width:none}}</style></head><body>");
                Func<string, string> XX = z => Esc(GameSession.Redact(z ?? "", ssid));
                bool pages = false; try { sb.Append(Pages(v, XX)); pages = true; } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("isp report pictures: " + e.Message); }
                sb.Append("<div class=\"pb\"></div><section class=\"tier\"><h2>Every measurement, for tier 2</h2><div class=\"m\">Measured from the customer's PC with AdeeboMeter (free, open source) on " + Esc(DateTime.Now.ToString(AdeeboMeter.Draw.Loc("ddd d MMM yyyy HH:mm"), CultureInfo.CurrentCulture)) + ". Pings and TCP connects from this PC - not the game's own data.</div><table>");
                foreach (var r in rows)
                {
                    // redacted as text first, then made HTML (a Wi-Fi name "AT&T" is found before it becomes AT&amp;T, and a name like "td" can't break the tags)
                    Func<string, string> X = z => Esc(GameSession.Redact(z ?? "", ssid));
                    if (r[0] == "-1") { sb.Append("</table><h3>" + X(Sc(r[1])) + "</h3>" + (r[2] != "" && r[2] != "click to copy" ? "<div class=\"m\">" + X(r[2]) + "</div>" : "") + "<table>"); continue; }
                    if (r.Length > 5 && r[5].StartsWith("show:", StringComparison.Ordinal)) continue;
                    if (r[1] == "Message") { if (pages) continue; sb.Append("</table><div class=\"box\">" + X(r[2]) + "</div><table>"); continue; }
                    sb.Append("<tr><td class=\"n\">" + X(r[1]) + "</td><td class=\"l" + Esc(r[0]) + "\">" + X(r[2]) + (r[3] != "" ? "<div class=\"m\">" + X(r[3]) + "</div>" : "") + "</td></tr>");
                }
                sb.Append("</table></section></body></html>");
                File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
                return file;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("isp report: " + e.Message); return null; }
        }
        // every hop of every route, comma-separated (opens in Excel); private addresses are kept out like in the report
        static string SaveCsv(List<Route> routes, string html)
        {
            if (html == null) return null;
            try
            {
                var sb = new StringBuilder("route,hop,address,sent,lost,loss_pct,avg_ms,best_ms,worst_ms,jitter_ms\r\n");
                foreach (var r in routes)
                    foreach (var h in r.Hops)
                    {
                        IPAddress a; string ip = IPAddress.TryParse(h.Ip, out a) && Private(a) ? "(private)" : h.Ip;
                        sb.Append(string.Join(",", new[] { FullView.Cv(r.Label), h.N.ToString(CultureInfo.InvariantCulture), ip, h.Sent.ToString(CultureInfo.InvariantCulture), h.Lost.ToString(CultureInfo.InvariantCulture), Num(Loss(h)), Num(Avg(h)), Num(h.Best), Num(h.Worst), Num(h.Jit) })).Append("\r\n");
                    }
                string file = Path.ChangeExtension(html, ".csv"); File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true)); return file;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Program.Log("isp csv: " + e.Message); return null; }
        }
        static string Num(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        // your public address, from Cloudflare's plain-text trace page - only when you asked for it
        static string PublicIp()
        {
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://www.cloudflare.com/cdn-cgi/trace"); req.Timeout = 6000; req.ReadWriteTimeout = 6000; req.UserAgent = "AdeeboMeter/" + Program.Version; req.Proxy = HttpSmall.Proxy();
                using (var resp = req.GetResponse()) using (var rd = new StreamReader(resp.GetResponseStream()))
                {
                    var buf = new char[4096]; int n = rd.Read(buf, 0, buf.Length);
                    var mm = Regex.Match(new string(buf, 0, n), @"(?m)^ip=([0-9a-fA-F:.]{2,45})\s*$"); IPAddress a;
                    return mm.Success && IPAddress.TryParse(mm.Groups[1].Value, out a) ? a.ToString() : "";
                }
            }
            catch (Exception e) { if (!(e is WebException || e is IOException)) throw; return ""; }
        }
        internal static string Esc(string s) { return System.Net.WebUtility.HtmlEncode(s ?? ""); }
    }
}
