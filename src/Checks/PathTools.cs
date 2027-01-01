// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace AdeeboMeter
{
    // Path checks you press: a trace that also reads the reply TTL (the way back), the MTU at each hop, MTR over minutes,
    // Record Route, overlapping networks, IPv6 vs IPv4. Everything outbound, nothing listens.
    static class PathTools
    {
        static string[] Row(params string[] a) { return a; }
        public sealed class Hop { public int N; public string Ip = ""; public long Rtt = -1; public int ReplyTtl = -1, Mtu = -1; public string MtuNote = "", Owner = ""; public bool Reached, BlackHole, Said; public int Sent, Lost, Switches; public bool SeenCapped; public string Cur = ""; public DateTime SwitchedAt; public readonly List<string> Seen = new List<string>(); public double Sum, Best = double.NaN, Worst = double.NaN, Last = double.NaN, Jit; public readonly List<double> Hist = new List<double>(); }   /* Hist: one value a round (NaN = lost), for the graph and the recording */
        public static string F(double v) { return double.IsNaN(v) || v < 0 ? "-" : v.ToString("0", CultureInfo.CurrentCulture); }

        // ---------- trace (ICMP, 2 tries per hop)
        public static List<Hop> Trace(IPAddress dst, int max, Func<bool> stop)
        {
            var hops = new List<Hop>();
            for (int ttl = 1; ttl <= max && !stop(); ttl++)
            {
                var h = new Hop { N = ttl };
                for (int t = 0; t < 2 && h.Ip == ""; t++)
                {
                    var r = dst.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? Icmp.Echo6(dst, 32, ttl, 1200) : Icmp.Echo(dst, 32, ttl, false, 1200, false);   /* 1.1.8: IPv6 too, for My internet's IPv4 vs IPv6 */
                    if (r.Status == Icmp.TtlExpired || r.Status == Icmp.Ok) { h.Ip = r.From; h.Rtt = r.Rtt; h.ReplyTtl = r.ReplyTtl; h.Reached = r.Status == Icmp.Ok; }
                }
                hops.Add(h);
                if (h.Reached) break;
                if (hops.Count >= 6 && hops.Skip(hops.Count - 5).All(x => x.Ip == "")) { hops.RemoveRange(hops.Count - 4, 4); break; }   /* 5 silent hops in a row: the rest won't answer either */
            }
            return hops;
        }
        // the hops the reply needed to come back: starting TTL (64 / 128 / 255) minus what arrived
        public static int BackHops(int replyTtl) { if (replyTtl <= 0) return -1; int start = replyTtl <= 64 ? 64 : replyTtl <= 128 ? 128 : 255; return start - replyTtl + 1; }

        // ---------- the biggest packet that reaches hop `ttl` (IP size), searching between 576 and `hi`
        public static void MtuAt(IPAddress dst, Hop h, int hi)
        {
            Func<int, int> probe = ip =>
            {
                // routers rate-limit their error replies (often 1 a second): silence only counts after a pause and one more try,
                // or rate limiting reads as an "MTU black hole"
                for (int t = 0; t < 3; t++)
                {
                    if (t == 2) Thread.Sleep(1100);
                    var r = Icmp.Echo(dst, ip - 28, h.N, true, 1500, false);
                    if (r.Status == Icmp.TtlExpired || r.Status == Icmp.Ok) return 1;
                    if (r.Status == Icmp.TooBig) { h.Said = true; return 0; }
                }
                return -1;   /* silence */
            };
            hi = Math.Max(576, Math.Min(9216, hi));
            int top = probe(hi); if (top == 1) { h.Mtu = hi; h.MtuNote = hi > 1500 ? "jumbo frames - " + hi + " bytes get through" : hi >= 1500 ? "full size" : "same as before"; return; }
            int low = probe(576); if (low != 1) { h.Mtu = -1; h.MtuNote = "doesn't answer - can't measure"; return; }
            int lo = 576, up = hi; bool silent = top == -1;
            while (up - lo > 1) { int mid = (lo + up) / 2; int p = probe(mid); if (p == 1) lo = mid; else { up = mid; if (p == -1) silent = true; } }
            h.Mtu = lo; h.BlackHole = silent && !h.Said;
            h.MtuNote = Kind(lo) + (h.Said ? " - the router said so (packet too big)" : h.BlackHole ? " - big packets vanish here without a word (black hole)" : "");
        }
        public static string Kind(int mtu)
        {
            if (mtu > 1500) return "jumbo frames (" + mtu + ")"; if (mtu >= 1500) return "full size (Ethernet)"; if (mtu == 1492) return "PPPoE (8 bytes of wrapping)"; if (mtu == 1476) return "GRE tunnel";
            if (mtu >= 1450 && mtu < 1476) return "a tunnel (VXLAN / GRE-like)"; if (mtu > 1476 && mtu < 1500) return "a few bytes under full size (" + mtu + ") - a light wrap or a setting";   /* T91-5: 1480-1499 isn't "heavily wrapped" */ if (mtu >= 1350 && mtu < 1450) return "a VPN (IPsec / WireGuard)"; return "a small link - something wraps your packets heavily";
        }

        // ---------- MTR: one probe per hop per second, for `seconds`
        public static void Mtr(IPAddress dst, List<Hop> hops, int seconds, Func<bool> stop, Action tick)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds && !stop())
            {
                var round = Stopwatch.StartNew();
                foreach (var h in hops.ToList())
                {
                    if (stop()) return;
                    var r = Icmp.Echo(dst, 32, h.N, false, 900, false); h.Sent++;
                    if (r.Status == Icmp.TtlExpired || r.Status == Icmp.Ok)
                    {
                        if (h.Ip == "") h.Ip = r.From;
                        if (h.Cur == "") { h.Cur = r.From; if (!h.Seen.Contains(r.From)) h.Seen.Add(r.From); }
                        else if (r.From != h.Cur) { h.Switches++; h.Cur = r.From; h.SwitchedAt = DateTime.Now; if (!h.Seen.Contains(r.From)) { if (h.Seen.Count < 8) h.Seen.Add(r.From); else h.SeenCapped = true; } }
                        double v = r.Rtt; if (!double.IsNaN(h.Last)) h.Jit += (Math.Abs(v - h.Last) - h.Jit) / 16; h.Last = v; h.Sum += v;
                        h.Best = double.IsNaN(h.Best) ? v : Math.Min(h.Best, v); h.Worst = double.IsNaN(h.Worst) ? v : Math.Max(h.Worst, v);
                        lock (h.Hist) if (h.Hist.Count < 3600) h.Hist.Add(v);
                    }
                    else { h.Lost++; lock (h.Hist) if (h.Hist.Count < 3600) h.Hist.Add(double.NaN); }
                }
                tick();
                int wait = 1000 - (int)round.ElapsedMilliseconds; if (wait > 0) Thread.Sleep(wait);
            }
        }
        // the recording: one row per round, one column per hop - opens in Excel; kept in AdeeboMeter's own folder
        public static string SaveCsv(List<Hop> hops, string target, DateTime start)
        {
            try
            {
                string dir = System.IO.Path.Combine(Program.WriteDir, "mtr"); System.IO.Directory.CreateDirectory(dir);
                string safe = new string((target ?? "").Where(c => char.IsLetterOrDigit(c) || c == '.' || c == '-').Take(40).ToArray());
                string f = System.IO.Path.Combine(dir, "mtr-" + safe + "-" + start.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".csv");
                var sb = new System.Text.StringBuilder(); var list = hops.ToList();
                sb.AppendLine("second," + string.Join(",", list.Select(h => "hop " + h.N + " " + (h.Ip == "" ? "*" : h.Ip))));
                int rounds = list.Count == 0 ? 0 : list.Max(h => { lock (h.Hist) return h.Hist.Count; });
                for (int i = 0; i < rounds; i++) sb.AppendLine(i.ToString(CultureInfo.InvariantCulture) + "," + string.Join(",", list.Select(h => { lock (h.Hist) return i < h.Hist.Count ? (double.IsNaN(h.Hist[i]) ? "lost" : h.Hist[i].ToString("0", CultureInfo.InvariantCulture)) : ""; })));
                System.IO.File.WriteAllText(f, sb.ToString()); return f;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("mtr csv: " + e.Message); return null; }
        }
        // loss at a middle hop only counts if the hops after it lose too
        // a hop that never answered (no reply in the whole run) is a router that ignores probes, not loss - it can't start
        // or carry loss. Loss is real only from the first answering hop whose loss every later answering hop keeps (and there
        // must be a later answering hop that keeps it).
        // A hop that answered the trace and then lost everything during the run did answer once: 100% from there on is an
        // outage, not a quiet router (that's what lets "everything past hop 2 went dark" count as loss).
        // ...but only when it isn't alone: one quiet router at the end that answered the trace and then ignored every ping
        // is just a quiet router. It's an outage when the destination itself goes dark, or two or more traced hops do.
        static bool Answers(Hop h) { return h.Sent > 0 && h.Lost < h.Sent; }
        static bool Answers(List<Hop> hops, int i)
        {
            var h = hops[i]; if (h.Sent <= 0) return false; if (h.Lost < h.Sent) return true; if (h.Ip == "") return false;
            if (h.Reached) return true;
            // traced, then silent: an outage only when the destination (which answered the trace) went silent too - otherwise these
            // are routers that simply ignore pings, however many of them
            return DestDark(hops);
        }
        // the destination answered the trace, then lost every ping of the run: it (or the way to it) went down meanwhile
        static bool DestDark(List<Hop> hops) { var d = hops.LastOrDefault(x => x.Reached); return d != null && d.Sent > 0 && d.Lost * 100 >= d.Sent * 95; }   /* review 1.1.6 P3 #12: 119 of 120 lost is down, not rate limiting */
        static double LossOf(Hop h) { return 100.0 * h.Lost / h.Sent; }
        // one or two lost of a run is a blip, whatever share that is of a short run; real loss takes three (1 Jan 2027, leaf net: 1 of 25 was "real loss")
        static bool Few(Hop h) { return h.Lost < 3 && h.Lost < h.Sent; }
        public static int LossStart(List<Hop> hops)
        {
            for (int i = 0; i < hops.Count; i++)
            {
                var h = hops[i]; if (!Answers(hops, i)) continue; double l = LossOf(h); if (l < 3 || Few(h)) continue;
                var later = Enumerable.Range(i + 1, Math.Max(0, hops.Count - i - 1)).Where(j => Answers(hops, j)).Select(j => hops[j]).ToList();
                if (later.Count == 0) continue;   /* loss only at the last hop that answers (the destination too) is that box rate-limiting pings - it has to carry on to count */
                // a lightly lossy hop before an outage isn't where the outage starts - the first dark hop is
                if (l < 50 && later.Any(x => x.Lost >= x.Sent)) continue;
                if (later.All(x => LossOf(x) >= l * 0.6)) return i;
            }
            return -1;
        }
        public static string MtrVerdict(List<Hop> hops) { int lv; return MtrVerdict(hops, out lv); }
        // lv: 0 clean, 1 a little, 2 real loss or an outage, 3 can't tell
        public static string MtrVerdict(List<Hop> hops, out int lv)
        {
            lv = 2;
            var last = hops.LastOrDefault(Answers);
            if (last == null && hops.Any(h => h.Ip != "" && h.Sent > 0)) return "Every hop answered the trace, then stopped answering during the run - from your own router on, the whole path went dark. Your Wi-Fi or internet connection dropped.";   /* review 1.1.6 P3 #10 */
            if (last == null) { lv = 3; return "No hop answered - probes are blocked on the way out (a firewall or VPN)."; }
            bool dark = DestDark(hops), silentEnd = !dark && !hops.Any(h => h.Reached && Answers(h));
            string tail = dark ? " The destination answered the trace, then stopped answering during the run - it (or the way to it) went down." : silentEnd ? " The destination doesn't answer pings at all, so this is judged by the last router that does (hop " + last.N + ")." : "";
            int i = LossStart(hops);
            if (i >= 0) { var h = hops[i]; return "Real loss starts at hop " + h.N + " (" + h.Ip + ") and carries on to the end - " + LossOf(h).ToString("0", CultureInfo.CurrentCulture) + "% lost from there." + tail; }
            if (dark) { var d = hops.Last(x => x.Reached); return "The destination stopped answering during the run (" + d.Lost + " of " + d.Sent + " pings lost after it answered the trace) - the server or the way to it went down." + (hops.Any(x => x.N < d.N && Answers(x) && x.Lost < x.Sent) ? " The routers before it still answer." : ""); }
            double endLoss = LossOf(last);
            // a little loss (1-3%) that every answering hop from some point on keeps: too little to locate for sure, but it isn't the
            // destination's doing - and it's the kind that makes calls sound robotic
            var ans = hops.Where(Answers).ToList();
            for (int k = 0; k + 1 < ans.Count; k++)
                if (ans.Skip(k).All(x => x.Lost == 1 && x.Sent < 100)) { lv = 3; return "One ping was lost at every router from hop " + ans[k].N + " (" + ans[k].Ip + ") to the end - one is too few to call it loss. Let it run longer to see whether it comes back." + tail; }
                else if (ans.Skip(k).All(x => LossOf(x) >= 1 && (LossOf(x) < 3 || Few(x))))   /* T92-2: "about 1% to the end" needs the end to be about 1% too */
                { lv = 1; return "A little loss (about " + LossOf(ans[k]).ToString("0.#", CultureInfo.CurrentCulture) + "%) from hop " + ans[k].N + " (" + ans[k].Ip + ") to the end - too little to pin down for sure with this many pings, but it carries on, so it isn't one router ignoring pings. Enough to make calls sound robotic; a longer run shows it better." + tail; }
            if (silentEnd && endLoss >= 3) { lv = 3; return "Can't tell: the last router that answers (hop " + last.N + ") loses " + endLoss.ToString("0", CultureInfo.CurrentCulture) + "%, and nothing past it answers pings, so there's no way to see whether the loss carries on." + (last == hops.FirstOrDefault(Answers) ? " It's the first router - your own - so the Wi-Fi or cable is the likely cause." : ""); }   /* review 1.1.6 P3 #11 */
            if (silentEnd && endLoss >= 1) { lv = Levels.Unknown; return "Can't tell: the last router that answers (hop " + last.N + ") loses " + endLoss.ToString("0", CultureInfo.CurrentCulture) + "%, and nothing past it answers pings, so there's no way to see whether that loss carries on to the destination."; }   /* 16 Dec: 1-3% at the last router of a silent path isn't "no real loss" */
            lv = 0;
            if (endLoss < 1 || silentEnd) return "No real loss: any loss at a middle hop doesn't carry on - that router just ignores some pings (normal)." + tail;
            lv = 1; if (EndCleanBefore(hops)) return "Loss at the destination only (" + endLoss.ToString("0", CultureInfo.CurrentCulture) + "%) - the server itself drops or rate-limits pings.";
            return "The destination loses " + endLoss.ToString("0", CultureInfo.CurrentCulture) + "% of the pings, but the hop just before it doesn't answer, so this can't tell whether the server skips pings or they get lost on the last stretch to it. If the site or app also stutters, it's real loss.";
        }

        // the loss is at the far end alone, and it's the far end's own: the hop just before it answered, and lost far less. With silent hops in
        // between nobody can say where it gets lost (1 Jan 2027, leaf net)
        internal static bool EndCleanBefore(List<Hop> hops)
        {
            int e = hops.FindLastIndex(Answers); if (e < 1) return false; var p = hops[e - 1]; return Answers(p) && LossOf(p) * 3 <= LossOf(hops[e]);
        }

        // What routing does that a PC can still see: several routers taking turns at one hop (ECMP / load sharing),
        // a hop that changed once and stayed (a reroute), and hops hidden inside a tunnel (MPLS without TTL propagation).
        public static List<string[]> Flags(List<Hop> hops)
        {
            var rows = new List<string[]>();
            foreach (var h in hops.Where(x => x.Seen.Count > 1))
            {
                if (h.Switches >= 3) rows.Add(Row("3", "Hop " + h.N + ": load sharing", (h.SeenCapped ? "8 or more" : h.Seen.Count.ToString(CultureInfo.InvariantCulture)) + " routers take turns (" + string.Join(", ", h.Seen.Take(4)) + (h.Seen.Count > 4 || h.SeenCapped ? ", ..." : "") + ")"   /* T92-3: the cap isn't the count */, "Equal-cost paths (ECMP) or a bundle: each flow is hashed onto one link. Normal - but an app on a bad link while others are fine can be one of these.", "m"));
                else rows.Add(Row("1", "Hop " + h.N + ": the path changed", "at " + h.SwitchedAt.ToString(AdeeboMeter.Draw.Loc("HH:mm:ss"), CultureInfo.CurrentCulture) + (h.Seen[0] == h.Cur ? " through " + h.Seen.FirstOrDefault(x => x != h.Cur) + " and back to " + h.Cur : " from " + h.Seen[0] + " to " + h.Cur), "A reroute: the network moved your traffic (a link or router went down or came back). Loss in the seconds around it is the convergence time.", "m"));
            }
            var end = hops.LastOrDefault(x => x.Reached);
            if (end != null && end.ReplyTtl > 0)
            {
                int back = BackHops(end.ReplyTtl);
                if (back - end.N >= 3) rows.Add(Row("3", "Hidden hops?", "the reply needed " + back + " hops, your trace saw " + end.N, "Either the way back is longer, or part of the path is a tunnel (MPLS, a VPN) that doesn't show its inside routers.", "i"));
            }
            for (int i = 1; i < hops.Count; i++)
            {
                var a = hops[i - 1]; var b = hops[i]; double ra = !double.IsNaN(a.Best) ? a.Best : a.Rtt, rb = !double.IsNaN(b.Best) ? b.Best : b.Rtt;
                if (ra >= 0 && rb >= 0 && rb - ra >= 25 && hops.Skip(i).Where(x => !double.IsNaN(x.Best) || x.Rtt >= 0).All(x => (!double.IsNaN(x.Best) ? x.Best : x.Rtt) >= rb - 5))
                { rows.Add(Row("3", "Hop " + b.N + ": +" + F(rb - ra) + " ms", "the delay jumps here and stays", "Distance (an ocean or a long-haul link) or a tunnel crossing many routers at once. Not a fault on its own.", "m")); break; }
            }
            return rows;
        }

        // ---------- Record Route
        public static List<string[]> RecordRoute(IPAddress dst)
        {
            var rows = new List<string[]>();
            var r = Icmp.Echo(dst, 32, 64, false, 2000, true);
            if (r.Status != Icmp.Ok) { rows.Add(Row("3", "Record Route", "no reply with the option set", "Many networks drop packets carrying IP options - nothing more can be learned this way.", "u")); return rows; }
            if (r.Route.Count == 0) { rows.Add(Row("3", "Record Route", "reply came back, but no router wrote its address", "The routers on this path ignore the option.", "m")); return rows; }
            string d = dst.ToString(); int at = r.Route.IndexOf(d);
            for (int i = 0; i < r.Route.Count; i++)
                rows.Add(new[] { "3", (at < 0 ? "slot " : i < at ? "there " : i == at ? "turn " : "back ") + (i + 1), r.Route[i] + (i == at ? "  (the destination)" : ""), "", "m" });
            rows.Add(new[] { r.Route.Count >= 9 && at < 0 ? "1" : "0", "Reading it", at < 0 && r.Route.Count >= 9 ? "All 9 slots filled before the destination - it's too far for the way back to show. Try a nearer target (your provider's first hop, the VPN gateway)." : at < 0 ? "Only " + r.Route.Count + " of 9 slots were filled and the destination didn't write itself - the routers after them ignore the request, so the rest of the way doesn't show." /* T91-6 */ : "Before the destination: the way there. After it: the routers on the way back.", "", "i" });
            return rows;
        }

        // ---------- overlapping networks (home LAN vs VPN)
        public static List<string[]> Overlap()
        {
            var rows = new List<string[]>(); var nets = new List<Tuple<string, uint, uint, bool>>(); var virt = new HashSet<string>(StringComparer.Ordinal); int unreadParts = 0;   /* T129-1 */
            foreach (var ni in AdeeboMeter.Nics.All())
            {
                try
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    /* review r2: a virtual switch with a router of its own (Hyper-V External, bridged to the real LAN) is on that LAN by design */
                    if (!Monitor.IsVpn(ni) && Monitor.IsVirtualNic(ni) && !ni.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any))) virt.Add(ni.Name);
                    foreach (var u in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetwork || u.IPv4Mask == null) continue;
                        uint ip = BE(u.Address), m = BE(u.IPv4Mask); if (m == 0) continue;
                        nets.Add(Tuple.Create(ni.Name, ip & m, m, Monitor.IsVpn(ni)));
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("overlap: " + e.Message); unreadParts++; }
            }
            foreach (var n in nets) rows.Add(new[] { "3", n.Item1 + (n.Item4 ? " (VPN)" : ""), Routes.Ip(n.Item2) + "/" + Bits(n.Item3), "", "w" });
            bool found = false; var told = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   /* 19 Dec (H4-17): one row per virtual switch and range */
            for (int i = 0; i < nets.Count; i++) for (int j = i + 1; j < nets.Count; j++)
                {
                    uint m = Math.Min(nets[i].Item3, nets[j].Item3);   /* the wider mask */
                    if (nets[i].Item1 == nets[j].Item1) continue;   /* two addresses on one adapter aren't an overlap */
                    string vs = virt.Contains(nets[i].Item1) ? nets[i].Item1 : virt.Contains(nets[j].Item1) ? nets[j].Item1 : "";
                    if ((nets[i].Item2 & m) == (nets[j].Item2 & m) && vs != "" && !(virt.Contains(nets[i].Item1) && virt.Contains(nets[j].Item1)) && !told.Add(vs + "|" + (nets[i].Item2 & m))) continue;
                    if ((nets[i].Item2 & m) == (nets[j].Item2 & m) && vs != "" && !(virt.Contains(nets[i].Item1) && virt.Contains(nets[j].Item1)))   /* a WSL / Hyper-V / Docker switch took a range in use: the switch is the cause, not the router */
                    { found = true; rows.Insert(0, new[] { "2", "Overlap", nets[i].Item1 + " and " + nets[j].Item1 + " use the same addresses (" + Routes.Ip(nets[i].Item2) + ")", vs + " is a virtual switch (WSL, Hyper-V or Docker) that picked a range already in use - restart it (wsl --shutdown, or restart Docker) so it picks another, or set its range in WSL / Docker settings. Your router isn't the cause.", "i" }); }
                    else if ((nets[i].Item2 & m) == (nets[j].Item2 & m) && !nets[i].Item4 && !nets[j].Item4)   /* review 1.1.6 P3 #13: two LAN adapters on one router is normal */
                        rows.Insert(0, new[] { "3", "Same network twice", nets[i].Item1 + " and " + nets[j].Item1 + " are both on " + Routes.Ip(nets[i].Item2) + " - normal when a laptop has Wi-Fi and a cable to the same router", "Windows sends traffic over the faster one.", "i" });
                    else if ((nets[i].Item2 & m) == (nets[j].Item2 & m))
                    { found = true; rows.Insert(0, new[] { "2", "Overlap", nets[i].Item1 + " and " + nets[j].Item1 + " use the same addresses (" + Routes.Ip(nets[i].Item2) + ")", "Anything in that range can only be reached on one of them - usually the company servers on the VPN become unreachable from home. The fix is on the home router (change its network, e.g. to 192.168.77.x).", "i" }); }
                }
            try
            {
                var routes = Routes.Read(); var lan = nets.Where(n => !n.Item4).ToList(); if (routes.Count == 0) unreadParts++;   /* a route table is never empty - empty is a failed read */
                foreach (var r in routes.Where(r => r.Vpn && r.Prefix > 0 && r.Prefix < 32))
                    // only a VPN route at least as specific as the LAN's own wins over it (0/1 + 128/1 of a full tunnel doesn't)
                    foreach (var l in lan) { uint m = Math.Min(r.Mask, l.Item3); if (r.Mask >= l.Item3 && (r.Dest & m) == (l.Item2 & m)) { found = true; rows.Insert(0, new[] { "1", "VPN route over your LAN", "the VPN claims " + Routes.Ip(r.Dest) + "/" + r.Prefix + ", which covers your home network " + Routes.Ip(l.Item2), "Printers and other home devices may become unreachable while the VPN is up.", "i" }); } }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("overlap routes: " + e.Message); unreadParts++; }
            /* 19 Dec (T129-1): "none" only when everything was read */
            if (!found) rows.Insert(0, unreadParts > 0 ? Row("3", "Overlap", "none found in what could be read - " + unreadParts + " part" + (unreadParts == 1 ? "" : "s") + " (an adapter or the route table) couldn't be read", "", "u")
                                                     : Row("0", "Overlap", "none - your networks and the VPN don't share addresses", "", "i"));
            return rows;
        }
        static uint BE(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        static int Bits(uint m) { int n = 0; while ((m & 0x80000000) != 0) { n++; m <<= 1; } return n; }

        // ---------- IPv6 vs IPv4 to the same site
        static double Middle(List<double> l) { return l.Count == 0 ? double.NaN : l.OrderBy(z => z).ElementAt(l.Count / 2); }
        // does this PC have a way to this address at all? A UDP "connect" sends nothing. An IPv6 way out needs a public address of its own:
        // a private one (fd..) never leaves the home
        internal static bool HasRoute(IPAddress a)
        {
            try
            {
                using (var u = new Socket(a.AddressFamily, SocketType.Dgram, ProtocolType.Udp)) { u.Connect(a, 443); string from = ((IPEndPoint)u.LocalEndPoint).Address.ToString(); return a.AddressFamily != AddressFamily.InterNetworkV6 || DestCheck.Kind(a.ToString()) != "public" || DestCheck.Kind(from) == "public"; }
            }
            catch (SocketException) { return false; }
        }
        // t4 / t6: the middle connect time, NaN = never connected; way4 / way6: this PC has a route for that kind
        internal static string Ip46Verdict(bool has4, bool has6, bool way4, bool way6, double t4, double t6, out int vl)
        {
            bool ok4 = !double.IsNaN(t4), ok6 = !double.IsNaN(t6);
            if (ok4 && ok6) { vl = t6 > t4 + 30 || t4 > t6 + 30 ? 1 : 0; return t6 > t4 + 30 ? "Both work, but IPv6 is slower by " + F(t6 - t4) + " ms (the middle of five connects) - its route may take a detour." : t4 > t6 + 30 ? "Both work, but IPv4 is slower by " + F(t4 - t6) + " ms (the middle of five connects) - its route may take a detour, such as a carrier's shared address (CGNAT)." : "Both work about equally well."; }   /* T91-7: the other direction too */
            if (ok4 && has6 && !way6) { vl = 0; return "This network has no IPv6, so this PC uses IPv4 and loses no time on it - nothing to compare."; }
            if (ok4 && has6) { vl = 2; return "IPv6 is broken here: the PC tries it first and waits before falling back to IPv4 - sites feel slow to start. Fix: the router's IPv6 settings, or ask your provider."; }
            if (ok4) { vl = 0; return "Only IPv4 here - nothing to compare."; }
            if (ok6 && has4 && !way4) { vl = 3; return "This network gives only IPv6, and that works. Sites that have only IPv4 open if the network translates for them - this test can't tell."; }
            if (ok6 && has4) { vl = 2; return "IPv4 is broken here, IPv6 works - anything without IPv6 fails. Check the router, or ask your provider."; }
            if (ok6) { vl = 0; return "The site is IPv6-only, and IPv6 works here."; }
            vl = 2; return !has4 && !has6 ? "The name has no addresses." : "Neither connected - the site, the port (443) or the way out is down.";
        }
        public static List<string[]> Ip46(string host) { return Ip46(host, null); }
        public static List<string[]> Ip46(string host, Func<bool> stop)   /* 26 Dec (release check): Stop waited for connects that never answer, 5 s more */
        {
            var rows = new List<string[]>(); IPAddress[] all;
            try { all = Resolve.Strict(host); } catch (Exception e) { rows.Add(new[] { "2", "Name", host + ": " + e.Message, "", "m" }); return rows; }
            var v4 = all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork); var v6 = all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetworkV6);
            /* 26 Dec: one connect each blamed the route for one slow moment - the middle of five, in turns; one that never connects is asked twice */
            bool way4 = v4 != null && HasRoute(v4), way6 = v6 != null && HasRoute(v6);
            var g4 = new List<double>(); var g6 = new List<double>(); int no4 = 0, no6 = 0;
            for (int i = 0; i < 5; i++)
            {
                if (stop != null && stop()) break;
                if (v4 != null && (g4.Count > 0 || no4 < 2)) { double t = Connect(v4, 443, 3000, stop); if (double.IsNaN(t)) no4++; else g4.Add(t); }
                if (v6 != null && (way6 || v4 == null) && (g6.Count > 0 || no6 < 2)) { double t = Connect(v6, 443, 3000, stop); if (double.IsNaN(t)) no6++; else g6.Add(t); }
                if (no4 + no6 > 4) break;
            }
            if (stop != null && stop()) { rows.Add(new[] { "3", "Stopped", "before both were compared - no result", "", "m" }); return rows; }
            double t4 = Middle(g4), t6 = Middle(g6);
            rows.Add(new[] { v4 == null || !way4 && !double.IsNaN(t6) ? "3" : double.IsNaN(t4) ? "2" : "0", "IPv4", v4 == null ? "the site has no IPv4 address" : !way4 && double.IsNaN(t4) ? "this network has no IPv4 way out" : double.IsNaN(t4) ? "couldn't connect to " + v4 : F(t4) + " ms to " + v4, "", "m" });
            rows.Add(new[] { v6 == null || !way6 && !double.IsNaN(t4) ? "3" : double.IsNaN(t6) ? "2" : "0", "IPv6", v6 != null && !way6 && double.IsNaN(t6) ? "this network has no IPv6 way out" : v6 == null ? "the site has no IPv6 address (or your PC has no IPv6 DNS answer)" : double.IsNaN(t6) ? "couldn't connect to " + v6 : F(t6) + " ms to " + v6, "", "m" });
            // every combination: has v4 / v6, a way out for each, and whether each connected
            int vl; string verdict = Ip46Verdict(v4 != null, v6 != null, way4, way6, t4, t6, out vl);
            rows.Add(new[] { vl.ToString(CultureInfo.InvariantCulture), "Verdict", verdict, "", "i" });
            return rows;
        }
        public static double Connect(IPAddress a, int port, int timeout) { return Connect(a, port, timeout, null); }
        static double Connect(IPAddress a, int port, int timeout, Func<bool> stop)
        {
            var sw = Stopwatch.StartNew();
            try { using (var s = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp)) return Toolkit.ConnectWithin(s, a, port, timeout, stop) ? sw.Elapsed.TotalMilliseconds : double.NaN; }
            catch (SocketException) { return double.NaN; }
        }
    }
}
