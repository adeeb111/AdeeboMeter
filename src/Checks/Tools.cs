// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== the routing table (IPv4), read without admin
    static class Routes
    {
        public sealed class R { public uint Dest, Mask; public string Gateway = "", Iface = ""; public int IfIndex, Metric, Prefix; public bool OnLink, Vpn; }
        [DllImport("iphlpapi.dll")] static extern int GetIpForwardTable(IntPtr table, ref int size, bool order);
        [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint dest, out uint ifIndex);
        static uint U(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        public static string Ip(uint v) { return ((v >> 24) & 255) + "." + ((v >> 16) & 255) + "." + ((v >> 8) & 255) + "." + (v & 255); }
        public static Dictionary<int, NetworkInterface> Nics()
        {
            var d = new Dictionary<int, NetworkInterface>();
            try { foreach (var n in AdeeboMeter.Nics.All()) try { var p = n.GetIPProperties().GetIPv4Properties(); if (p != null) d[p.Index] = n; } catch { } } catch { }
            return d;
        }
        public static volatile bool LastCapped;   /* T140-1: the last Read stopped at 5000 rows - there were more */
        public static List<R> Read()
        {
            LastCapped = false; var list = new List<R>(); int size = 0; var nics = Nics();
#if LINUX
            foreach (var w in Nix.Ways())
            {
                Func<uint, uint> N = v => (uint)IPAddress.NetworkToHostOrder((int)v); var x = new R { Dest = N(w.Dest), Mask = N(w.Mask), IfIndex = Nix.Index(w.Iface), Metric = w.Metric, Iface = w.Iface, OnLink = w.Gate == 0, Gateway = w.Gate == 0 ? "on this network" : Ip(N(w.Gate)) };
                uint q = x.Mask; while ((q & 0x80000000) != 0) { x.Prefix++; q <<= 1; } NetworkInterface on; if (nics.TryGetValue(x.IfIndex, out on)) x.Vpn = Monitor.IsVpn(on); list.Add(x);
            }
            return list;
#endif
            if (GetIpForwardTable(IntPtr.Zero, ref size, true) != 122 || size <= 0) return list;
            size += 4096; IntPtr buf = Marshal.AllocHGlobal(size);
            try
            {
                if (GetIpForwardTable(buf, ref size, true) != 0) return list;
                int n = Marshal.ReadInt32(buf); if (n > 5000) LastCapped = true;
                for (int i = 0; i < n && i < 5000; i++)
                {
                    IntPtr r = buf + 4 + i * 56;   /* MIB_IPFORWARDROW: 14 DWORDs */
                    Func<int, uint> D = o => (uint)IPAddress.NetworkToHostOrder(Marshal.ReadInt32(r, o));
                    var row = new R { Dest = D(0), Mask = D(4), IfIndex = Marshal.ReadInt32(r, 16), Metric = Marshal.ReadInt32(r, 36) };
                    uint hop = D(12); row.OnLink = hop == 0 || Marshal.ReadInt32(r, 20) == 3; row.Gateway = row.OnLink ? "on this network" : Ip(hop);
                    uint m = row.Mask; int p = 0; while ((m & 0x80000000) != 0) { p++; m <<= 1; } row.Prefix = p;
                    NetworkInterface nic; if (nics.TryGetValue(row.IfIndex, out nic)) { row.Iface = nic.Name; row.Vpn = Monitor.IsVpn(nic); }
                    list.Add(row);
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
            return list;
        }
        // Which route wins for this address, and every route that matched (longest prefix first, then lowest metric).
        public static R Best(List<R> table, IPAddress a, out List<R> matched)
        {
            uint ip = U(a);
            matched = table.Where(r => (ip & r.Mask) == (r.Dest & r.Mask)).OrderByDescending(r => r.Prefix).ThenBy(r => r.Metric).ToList();
            return matched.FirstOrDefault();
        }
        // Windows' own answer for which interface it would use (same rules, plus things like VPN policy)
        public static int WindowsPick(IPAddress a)
        {
            try { uint idx; var b = a.GetAddressBytes(); return GetBestInterface(BitConverter.ToUInt32(b, 0), out idx) == 0 ? (int)idx : -1; } catch { return -1; }
        }
        public static string Plain(R r)
        {
            if (r == null) return "No route - Windows has nowhere to send it.";
            string what = r.Prefix == 0 ? "the default route (\"everything else\")" : r.Prefix == 32 ? "a route for exactly this one address" : "the route for " + Ip(r.Dest) + "/" + r.Prefix;
            return "Uses " + what + ", out of " + (r.Iface == "" ? "interface " + r.IfIndex : r.Iface) + (r.Vpn ? " (your VPN)" : "") + ", " + (r.OnLink ? "straight to the destination on this network" : "via the router " + r.Gateway) + " (metric " + r.Metric + ").";
        }
    }

    // ================================================================== on-demand tools on the Health page
    // Each runs only when you press its button, and stops by itself. Results are { level, name, detail, plain-English advice }.
    static class Tools
    {
        static readonly string[] NoWifi = { "3", "Wi-Fi name, signal and channel", "no Wi-Fi adapter", "" }, DnsFine = { "0", "Verdict", "Your DNS is as quick as the public ones", "Nothing to change." }, NoVpn = { "3", "VPN", "not connected", "Everything goes straight out through your own connection." };
        static readonly string[][] Public = { new[] { "1.1.1.1", "Cloudflare 1.1.1.1" }, new[] { "8.8.8.8", "Google 8.8.8.8" }, new[] { "9.9.9.9", "Quad9 9.9.9.9" } };
        // ---------- what this PC lets AdeeboMeter see (works without admin; on a work PC, IT decides some of these)
        public static List<string[]> Visibility(Monitor m)
        {
            var r = new List<string[]>();
            Action<bool, string, string, string, string> A = delegate(bool ok, string name, string yes, string no, string fix) { r.Add(new[] { ok ? "0" : "1", name, ok ? yes : no, ok ? "" : fix }); };
            NetworkInterface nic; lock (m.L) nic = m.Primary;
            string wl = ""; try { wl = Job.Run(Job.Netsh, "wlan show interfaces", 4000); } catch { }
            bool wifiHw;   /* 19 Dec (T172-2): the adapter list, not netsh's words (they're in the Windows language) */
            try { wifiHw = AdeeboMeter.Nics.All().Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211); }
            catch (NetworkInformationException) { wifiHw = wl.IndexOf("There is no wireless interface", StringComparison.OrdinalIgnoreCase) < 0 && wl.Trim() != ""; }
            bool loc = !LinkInfo.Blocked(wl);
            if (!wifiHw) r.Add(NoWifi);
            else A(loc, "Wi-Fi name, signal and channel", "available", "hidden - location is off for desktop apps", "Settings → Privacy & security → Location → Let desktop apps access your location. On a work PC IT may lock this; Wi-Fi health still works from the router link, link speed and drops.");
            if (wifiHw) A(loc, "Nearby networks (channel map, advisor)", "available", "hidden - same location setting", "Same switch as above.");
            long sp = 0; try { if (nic != null) sp = nic.Speed; } catch { }
            A(sp > 0, "Link speed", sp > 0 ? (sp / 1e6).ToString("0", CultureInfo.CurrentCulture) + " Mb/s" : "", "not reported", "Some adapters (VPN, virtual) don't report one - nothing to fix.");
            bool st = false; try { if (nic != null) { nic.GetIPStatistics(); st = true; } } catch { }
            A(st, "Adapter traffic and error counters", "available", "not readable", "Unusual - restart AdeeboMeter.");
            string err; EvLog.WifiDrops(1, out err);
            A(err == "", "Windows' Wi-Fi drop log", "readable", "not readable" + (err != "" ? " (" + Draw.Trunc(err, 40) + ")" : ""), "Your IT may restrict event logs. Drops still show from AdeeboMeter's own watch.");
            int routes = 0; try { routes = Routes.Read().Count; } catch { }
            A(routes > 0, "Routing table", routes + (Routes.LastCapped ? "+" : "") + " routes", "not readable", "Unusual - nothing to fix.");
            int arp = -1; try { arp = Arp.Table().Count(e => e.Dynamic);   /* T154-1: only learned entries are devices talked to */ } catch (Exception e) { if (e is OutOfMemoryException) throw; }   /* T127-2: -1 = not readable */
            A(arp > 0, "Devices your PC has talked to (ARP)", arp + (Arp.LastCapped ? "+" : "") + " devices", arp < 0 ? "not readable" : "empty", "Normal right after connecting.");
            A(!m.dnsCacheLocked, "Names from Windows' DNS cache", "readable", "admin-only on this PC", "Names then come from live capture (with Wireshark). Nothing to fix.");
            int total = 0, hidden = 0;
            foreach (var p in Process.GetProcesses()) { try { total++; if (p.Id > 4 && Native.ExePath(p.Id) == "") hidden++; } catch { } finally { p.Dispose(); } }
            r.Add(new[] { "0", "Programs: where they run from", (total - hidden) + " of " + total + " visible", hidden > 0 ? hidden + " belong to Windows or other users and are hidden from normal users - that's normal, and they're still listed by name." : "" });
            int svc = 0; try { svc = Svc.List().Count; } catch { }
            A(svc > 0, "Windows services (Inside Windows)", svc + " services", "not readable", "Your IT may restrict this.");
            A(LiveCapture.Available, "Wireshark (live capture, real packets)", "installed", "not installed", "Optional. Install Wireshark with Npcap for live capture, real handshakes and switch-port lookup.");
            A(Native.CanNotify(), "Notifications right now", "allowed", "held back (presenting, full screen or Focus)", "Alerts wait until you're done.");
            return r;
        }

        // ---------- pre-call check: 20 seconds, your router and the internet, plus what's using your upload
        public static List<string[]> PreCall(Monitor m, Action<string> progress)
        {
            string gw, tgt; lock (m.L) { gw = m.Gateway; tgt = m.NetTarget; }
            var g = new List<double>(); var n = new List<double>(); var up = new List<double>(); var down = new List<double>();
            using (var p = new Ping())
                for (int i = 0; i < 20; i++)
                {
                    progress(string.Format(L.T("Listening to your connection... {0} s"), 20 - i));
                    var t0 = DateTime.UtcNow;
                    if (gw != "") try { var rp = p.Send(gw, 800); g.Add(rp.Status == IPStatus.Success ? Math.Max(1, rp.RoundtripTime) : double.NaN); } catch { g.Add(double.NaN); }
                    try { var rp = p.Send(tgt, 900); n.Add(rp.Status == IPStatus.Success ? Math.Max(1, rp.RoundtripTime) : double.NaN); } catch { n.Add(double.NaN); }
                    up.Add(m.Up.Last); down.Add(m.Down.Last);
                    int wait = 1000 - (int)(DateTime.UtcNow - t0).TotalMilliseconds; if (wait > 0) Thread.Sleep(wait);
                }
            bool reached = n.Count > 0 && n.All(double.IsNaN) && TcpReached(tgt);   /* no ping came back at all: is it the line, or only ping that isn't answered here? */
            var sp = SpeedTest.LastHere; double can = sp != null && Clock.Age(sp.T).TotalDays < 30 ? sp.Up : double.NaN;
            return CallRows(gw, tgt, g, n, up.Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Average(), reached, Bloat.Story(), can);
        }
        static bool TcpReached(string tgt) { IPAddress ip; if (!IPAddress.TryParse(tgt, out ip)) ip = IPAddress.Parse("1.1.1.1"); return !double.IsNaN(GamePing.TcpMs(ip, 443, 2000)); }
        // the rows from the numbers alone. 22 Dec (truth test): a network that answers no ping, while connections go through, loses nothing that was
        // measured; and one lost of twenty happens on a good line (one time in five), so it is shown and not judged
        // 3 Mb/s is a lot on a 10 Mb/s upload and nothing on a gigabit: with the line's own speed known, a call needs 5 Mb/s free and a third of the line; not known: 3 Mb/s is the limit
        internal static bool UploadRisk(double used, double can) { return used > 3 && (double.IsNaN(can) || can <= 0 || can - used < 5 || used > can * 2 / 3); }
        internal static List<string[]> CallRows(string gw, string tgt, List<double> g, List<double> n, double ua, bool reached, string underLoad, double canSend = double.NaN)
        {
            bool full = UploadRisk(ua, canSend);
            if (reached) n = new List<double>(); int lostN = n.Count(double.IsNaN), lostG = g.Count(double.IsNaN);
            Func<List<double>, double> loss = l => l.Count == 0 ? double.NaN : 100.0 * l.Count(double.IsNaN) / l.Count;   /* 19 Dec (T18-3): nothing asked is not 0% loss */
            Func<List<double>, double> avg = l => { var o = l.Where(v => !double.IsNaN(v)).ToList(); return o.Count == 0 ? double.NaN : o.Average(); };
            Func<List<double>, double> jit = l => { var o = l.Where(v => !double.IsNaN(v)).ToList(); return o.Count < 3 ? double.NaN : o.Zip(o.Skip(1), (a, b) => Math.Abs(a - b)).Average(); };
            double nl = loss(n), na = avg(n), nj = jit(n), gl = loss(g), ga = avg(g);
            var r = new List<string[]>();
            bool gwBad = lostG >= 2 && !double.IsNaN(ga) && (n.Count == 0 || lostN > 0);   /* leaf net: a router that skips some pings while everything through it arrives loses nothing */
            int lv = lostN >= 3 || nj > 30 || na > 250 ? 2 : lostN == 2 || nj > 15 || na > 150 || full || gwBad ? 1 : reached ? 3 : 0;   /* T18-3: a router that answers but loses some is the room's Wi-Fi - a risk for the call */
            bool far = na > 150, swing = nj > 15;
            string verdict = lv == 3 ? "Can't tell: ping isn't answered on this network, so delay and loss weren't measured. Connections do go through." : lv == 0 ? "Good for a video call." : lv == 1 ? "OK for a call, with risks - see below." : "Not great for a call right now.";
            r.Add(new[] { lv.ToString(CultureInfo.InvariantCulture), "Verdict", verdict, full ? "Something is uploading " + ua.ToString("0.#", CultureInfo.CurrentCulture) + " Mb/s - pause OneDrive / backups before the call." : gwBad ? "The hop to your router drops packets - on Wi-Fi move closer or use a cable; on a cable try another one." : lostN >= 2 ? (lostN == n.Count ? "Nothing past your router answers." : "Packets get lost past your router - your provider or VPN. Audio may clip.") : far ? "The internet answers late (" + na.ToString("0", CultureInfo.CurrentCulture) + " ms) - people will talk over each other. A VPN, a satellite line or a busy provider can do that." : swing ? "The delay jumps around (jitter " + nj.ToString("0", CultureInfo.CurrentCulture) + " ms) - voices freeze and catch up. On Wi-Fi, try a cable." : "" });
            r.Add(new[] { gw == "" ? "3" : double.IsNaN(ga) ? "3" : gwBad ? "1" : "0", "Your router"   /* 20 Dec: a router that never answers ping isn't losing packets */, gw == "" ? "no router to ask" : double.IsNaN(ga) ? "no answer (many routers ignore ping)" : ga.ToString("0", CultureInfo.CurrentCulture) + " ms · loss " + gl.ToString("0", CultureInfo.CurrentCulture) + "%" + (lostG >= 2 && !gwBad ? " of its own pings, none of what passes through it" : ""), "" });
            r.Add(new[] { reached ? "3" : lostN >= 3 || nj > 30 || na > 250 ? "2" : lostN == 2 || far || swing ? "1" : "0", "The internet (" + tgt + ")", reached ? "ping isn't answered here, but a connection goes through - loss can't be measured this way" : double.IsNaN(na) ? "no answer" : na.ToString("0", CultureInfo.CurrentCulture) + " ms · jitter " + (double.IsNaN(nj) ? "-" : nj.ToString("0", CultureInfo.CurrentCulture)) + " ms · loss " + nl.ToString("0", CultureInfo.CurrentCulture) + "%", "Calls want under 150 ms, jitter under 30 ms and no loss." });
            r.Add(new[] { full ? "1" : "0", "Your upload in use", ua.ToString("0.0", CultureInfo.CurrentCulture) + " Mb/s", (double.IsNaN(canSend) ? "" : "Your line sent " + canSend.ToString("0", CultureInfo.CurrentCulture) + " Mb/s in the last speed test. ") + "A video call needs about 1.5-4 Mb/s of upload to itself." });
            r.Add(new[] { "3", "Latency under load", underLoad, "" });
            return r;
        }

        // ---------- DNS speed test: your DNS against three public ones (only when you press it - about 40 small questions)
        static readonly string[] Names = { "github.com", "microsoft.com", "wikipedia.org", "youtube.com", "amazon.com", "apple.com", "cloudflare.com", "bbc.co.uk", "zoom.us", "office.com" };
        public static List<string[]> DnsBench(Monitor m, Action<string> progress)
        {
            string mine; lock (m.L) mine = m.DnsServer;
            var servers = new List<string[]>();
            if (mine != "") servers.Add(new[] { mine, "Your DNS (" + mine + ")" });
            servers.AddRange(Public);
            var res = new List<Tuple<string, double, int>>();
            foreach (var s in servers)
            {
                progress(string.Format(L.T("Asking {0}..."), s[1]));
                var times = new List<double>(); int fails = 0;
                foreach (var name in Names)
                {
                    string err; var sw = Stopwatch.StartNew();
                    var ans = DnsAsk.Ask(name, s[0], 2000, out err);
                    if (!DnsAsk.Answered(ans)) fails++; else times.Add(sw.Elapsed.TotalMilliseconds);   /* "no such name" for these is a failure too */
                }
                times.Sort();
                res.Add(Tuple.Create(s[1], times.Count > 0 ? Ring.Middle(times.ToArray()) : double.NaN, fails));
            }
            return BenchRows(res, mine != "", Names.Length);
        }
        // res: name, typical ms (NaN = no answer at all), how many of "of" failed; yours first when there is one
        internal static List<string[]> BenchRows(List<Tuple<string, double, int>> res, bool hasMine, int of)
        {
            string mine = hasMine ? "yes" : ""; var r = new List<string[]>(); var best = res.Where(t => !double.IsNaN(t.Item2)).OrderBy(t => t.Item3 * 2 >= of ? 1 : 0).ThenBy(t => t.Item2).FirstOrDefault();   /* quick on the few it answers isn't the best */
            var me = res.FirstOrDefault(); var others = res.Skip(hasMine ? 1 : 0).ToList(); bool othersQuiet = others.All(t => double.IsNaN(t.Item2)), meAnswers = hasMine && me != null && !double.IsNaN(me.Item2);
            foreach (var t in res)
                r.Add(new[] { double.IsNaN(t.Item2) ? (t != me && meAnswers ? "3" : "2") : t.Item3 * 2 >= of ? "2" : t.Item3 >= 3 && t == me ? "1" : t == best ? "0" : "3", t.Item1, double.IsNaN(t.Item2) ? "no answers" : t.Item2.ToString("0", CultureInfo.CurrentCulture) + " ms typical" + (t.Item3 > 0 ? " · " + t.Item3 + " failed" : ""), t == best ? "Fastest here." : "" });
            // leaf net (1 Jan 2027): lookups that fail come before the speed of those that don't, and with no public server answering there is nothing to compare
            if (meAnswers && me.Item3 >= 3 && (othersQuiet || me.Item3 - others.Where(t => !double.IsNaN(t.Item2)).Min(t => t.Item3) >= 3)) r.Insert(0, new[] { me.Item3 * 2 >= of ? "2" : "1", "Verdict", "Your DNS server failed " + me.Item3 + " of " + of + " lookups", "Names that fail make sites look down. Restart the router, or use another DNS server in Settings → Network → your connection (on a work PC, tell IT).", "m" });
            else if (meAnswers && othersQuiet) r.Insert(0, new[] { "3", "Verdict", "Nothing to compare with - the public DNS servers don't answer from here", "Your own DNS works. Company networks often allow only their own.", "m" });
            else if (me != null && best != null && me != best && mine != "" && !double.IsNaN(me.Item2) && me.Item2 - best.Item2 > 15)
                r.Insert(0, new[] { "1", "Verdict", "Switching would save about " + (me.Item2 - best.Item2).ToString("0", CultureInfo.CurrentCulture) + " ms per new website", "Change DNS in Settings → Network → your connection → DNS server assignment (on a work PC, leave it: company DNS is often required)." });
            // hunt 19 T14-2: no DNS server of yours, yours not answering, or nobody answering - never "as quick as the public ones"
            else if (mine == "") r.Insert(0, new[] { "3", "Verdict", "No DNS server of yours to compare - Windows didn't say which one this PC uses", "", "u" });
            else if (best == null) r.Insert(0, new[] { "2", "Verdict", "No DNS server answered - names can't be looked up from here", "Check the connection first (What's wrong?).", "w" });
            else if (me != null && double.IsNaN(me.Item2)) r.Insert(0, new[] { "2", "Verdict", "Your DNS server didn't answer, while " + best.Item1 + " did", "Use another DNS server in Settings → Network → your connection, or restart the router.", "w" });
            else r.Insert(0, DnsFine);
            return r;
        }

        internal static string VpnSay(int v, int d, int inside)
        {
            return d > 0 && v > 0 ? "Your VPN is a split tunnel: company traffic goes through it, the rest (often Teams media and Office 365) goes direct - that's normal and usually faster." : v > 0 && inside == v ? "Only company addresses are open right now, through the VPN. Open a website and run this again to see which way the internet goes." : d == 0 ? "Everything goes through the VPN (full tunnel)." : "Nothing currently uses the VPN.";
        }
        // ---------- VPN map: which current connections go through the VPN, which go around it (split tunnel)
        public static List<string[]> VpnMap(Monitor m)
        {
            Dictionary<int, string> names; lock (m.L) names = m.PidNames;
            var conns = Tables.Tcp(false, names).Where(c => c.State == "ESTABLISHED").ToList(); int inside = 0;
            var nics = Routes.Nics(); var tally = new Dictionary<string, int[]>();
            bool anyVpn = nics.Values.Any(n => n.OperationalStatus == OperationalStatus.Up && Monitor.IsVpn(n));
            foreach (var c in conns)
            {
                IPAddress a; if (!IPAddress.TryParse(c.RemoteIp, out a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) continue;
                int idx = Routes.WindowsPick(a); NetworkInterface nic; bool vpn = nics.TryGetValue(idx, out nic) && Monitor.IsVpn(nic);
                if (!Watch.IsPublic(c.RemoteIp)) { if (!vpn) continue; inside++; }   /* leaf net: company servers (10.x) through a split tunnel are what it is for; your own network's aren't counted */
                int[] t; if (!tally.TryGetValue(c.Proc, out t)) tally[c.Proc] = t = new int[2];
                t[vpn ? 0 : 1]++;
            }
            var r = new List<string[]>();
            if (!anyVpn) { r.Add(NoVpn); return r; }
            int v = tally.Values.Sum(t => t[0]), d = tally.Values.Sum(t => t[1]);
            /* 19 Dec (T18-2): no connection to judge is no verdict; nothing through an up VPN is worth a look */
            if (v == 0 && d == 0) { r.Add(new[] { "3", "Verdict", "no open internet connections right now (IPv4)", "Open the app or site you care about, then run this again." }); return r; }
            r.Add(new[] { v == 0 ? "1" : "0", "Verdict", v + " connections through the VPN · " + d + " straight out", VpnSay(v, d, inside) });
            foreach (var kv in tally.OrderByDescending(x => x.Value[0] + x.Value[1]))
                r.Add(new[] { "3", kv.Key, (kv.Value[0] > 0 ? kv.Value[0] + " via VPN" : "") + (kv.Value[0] > 0 && kv.Value[1] > 0 ? " · " : "") + (kv.Value[1] > 0 ? kv.Value[1] + " direct" : ""), "" });
            return r;
        }
    }
}
