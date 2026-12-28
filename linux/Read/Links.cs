// AdeeboMeter for Linux - which way out there is: the adapter, its router, the address, the name servers, a VPN. Read from /proc and
// /sys; nothing is sent and no program is started.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace AdeeboMeter
{
    sealed class Link
    {
        public string Iface = "", Gw = "", Gw6 = "", Ip = "", Mac = ""; public bool Wifi, Carrier, HasIp, MadeUp, Vpn; public string VpnNames = ""; public List<int> VpnIdx = new List<int>();   /* Carrier: some real adapter has a link; MadeUp: only a 169.254 address */
        public List<string> Dns = new List<string>(); public string Up = "";   /* Up: the real adapter with a link when there is no way out */
        public override string ToString() { return Iface + "|" + Gw + "|" + Gw6 + "|" + Ip + "|" + Carrier + "|" + HasIp + "|" + VpnNames; }
    }
    static class Links
    {
        // the addresses of an adapter (replaced in the tests)
        internal static Func<string, List<IPAddress>> AddressesOf = OfSystem; static Dictionary<string, List<IPAddress>> kept;
        static List<IPAddress> OfSystem(string iface)
        {
            if (kept == null)
            {
                var d = new Dictionary<string, List<IPAddress>>();
                try { foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) d[n.Name] = n.GetIPProperties().UnicastAddresses.Select(u => u.Address).ToList(); } catch (NetworkInformationException e) { Program.Log("adapters: " + e.Message); }
                kept = d;
            }
            List<IPAddress> l; return kept.TryGetValue(iface, out l) ? l : new List<IPAddress>();
        }
        sealed class Route { public string Iface, Gw; public long Metric; }

        // what changes when a network does: cheap enough to look at every two seconds
        public static string Mark() { return Sys.Read("/proc/net/route") + "|" + Sys.Read("/proc/net/ipv6_route").Length.ToString(CultureInfo.InvariantCulture) + "|" + string.Join(",", Names().Where(Real).Select(n => n + Has(n))); }

        public static Link Look()
        {
            kept = null; var r = new Link(); var names = Names().ToList();
            foreach (var v in names.Where(IsVpn).Where(UpNow).OrderBy(x => x, StringComparer.Ordinal)) { r.Vpn = true; r.VpnNames += (r.VpnNames == "" ? "" : ",") + v; long ix = Sys.Num("/sys/class/net/" + v + "/ifindex"); if (ix > 0) r.VpnIdx.Add((int)ix); }
            string by = NameOf(Out(IPAddress.Parse("1.1.1.1")));   /* the way Linux itself takes, whatever table or rule says so: with two ways out only that one's router matters. Over a VPN or nowhere: the lowest metric */
            var best = V4().Where(x => !IsVpn(x.Iface) && !IsVirtual(x.Iface)).OrderBy(x => x.Iface == by ? 0 : 1).ThenBy(x => x.Metric).FirstOrDefault();
            if (best != null) { r.Iface = best.Iface; r.Gw = best.Gw; }
            else { var b6 = V6().Where(x => !IsVpn(x.Iface) && !IsVirtual(x.Iface) && AddressesOf(x.Iface).Any(Global6)).OrderBy(x => x.Metric).FirstOrDefault(); if (b6 != null) { r.Iface = b6.Iface; r.Gw6 = b6.Gw; } }
            if (r.Iface == "" && by != "" && Real(by)) r.Iface = r.Gw = by;   /* a way out in another routing table: there, its router not known */
            foreach (var n in names.Where(Real)) if (Has(n)) { r.Carrier = true; if (r.Up == "" || !IsWifi(n) && IsWifi(r.Up)) r.Up = n; }
            string of = r.Iface != "" ? r.Iface : r.Up; r.Wifi = of != "" && IsWifi(of);
            var ips = of == "" ? new List<IPAddress>() : AddressesOf(of); var ip4 = ips.Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)).ToList(); bool made = ip4.Count > 0 && ip4.All(a => a.GetAddressBytes()[0] == 169 && a.GetAddressBytes()[1] == 254);
            r.HasIp = ip4.Count > 0 && !made || ips.Any(Global6); r.MadeUp = made && !ips.Any(Global6); var ip = ip4.FirstOrDefault(a => !made) ?? ips.FirstOrDefault(Global6); r.Ip = ip == null ? "" : ip.ToString();
            r.Mac = r.Gw == "" ? "" : MacOf(r.Gw, r.Iface); r.Dns = Resolvers(); return r;
        }
        static bool Global6(IPAddress a) { return a.AddressFamily == AddressFamily.InterNetworkV6 && !a.IsIPv6LinkLocal && !IPAddress.IsLoopback(a) && !a.IsIPv6SiteLocal && !a.IsIPv6Multicast; }

        // ---------- adapters
        static IEnumerable<string> Names() { return Sys.Dirs("/sys/class/net").Select(Path.GetFileName).Where(n => n != "lo" && n != "bonding_masters").OrderBy(n => n, StringComparer.Ordinal); }
        static bool There(string n, string what) { string p = Cfg.Root + "/sys/class/net/" + n + "/" + what; return File.Exists(p) || Directory.Exists(p); }
        internal static bool IsWifi(string n) { return There(n, "wireless") || There(n, "phy80211"); }
        internal static bool IsVpn(string n)
        {
            if (There(n, "tun_flags")) return !n.StartsWith("vnet", StringComparison.Ordinal);
            if (Sys.Read("/sys/class/net/" + n + "/uevent").Contains("DEVTYPE=wireguard")) return true;
            foreach (var p in new[] { "tailscale", "zt", "wg", "nordlynx", "tun", "ipsec", "vti", "xfrm" }) if (n.StartsWith(p, StringComparison.Ordinal)) return true; return false;
        }
        // Docker, virtual machines and containers: never the way out. A bridge with a real adapter in it is one, though
        internal static bool IsVirtual(string n)
        {
            if (There(n, "bridge")) return !Sys.Dirs("/sys/class/net/" + n + "/brif").Select(Path.GetFileName).Any(p => There(p, "device"));
            foreach (var p in new[] { "docker", "br-", "veth", "virbr", "vnet", "lxc", "lxd", "cni", "flannel", "cali", "podman", "dummy", "ifb", "vmnet", "vboxnet" }) if (n.StartsWith(p, StringComparison.Ordinal)) return true; return false;
        }
        static bool Real(string n) { return !IsVpn(n) && !IsVirtual(n) && !(There(n, "master") && !There(n, "bridge")); }
        static bool Has(string n) { return Sys.Read("/sys/class/net/" + n + "/carrier").Trim() == "1"; }   /* unreadable while the adapter is switched off: no link */
        static bool UpNow(string n) { string s = Sys.Read("/sys/class/net/" + n + "/operstate").Trim(); return s == "up" || s == "unknown" && Has(n); }

        // ---------- the ways out
        static IEnumerable<Route> V4()
        {
            foreach (var l in Sys.Read("/proc/net/route").Split('\n').Skip(1))
            {
                var c = l.Split(new[] { '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries); uint gw, flags; long metric; if (c.Length < 8 || c[1] != "00000000" || c[7] != "00000000") continue;
                if (!uint.TryParse(c[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out gw) || !uint.TryParse(c[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out flags) || (flags & 1) == 0 || (flags & 0x200) != 0 || !long.TryParse(c[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out metric)) continue;
                yield return new Route { Iface = c[0], Gw = gw == 0 ? c[0] : new IPAddress(BitConverter.GetBytes(gw)).ToString(), Metric = metric };   /* no router's address (a mobile modem): the adapter's name stands for it, and is never pinged */
            }
        }
        static IEnumerable<Route> V6()
        {
            foreach (var l in Sys.Read("/proc/net/ipv6_route").Split('\n'))
            {
                var c = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); uint metric, flags; if (c.Length < 10 || c[1] != "00" || c[0].Trim('0') != "" || c[9] == "lo") continue;
                if (!uint.TryParse(c[5], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out metric) || !uint.TryParse(c[8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out flags) || (flags & 1) == 0 || (flags & 0x200) != 0 || c[4].Length != 32) continue;
                var ip = new IPAddress(Convert.FromHexString(c[4])); string gw = ip.Equals(IPAddress.IPv6Any) ? c[9] : ip.IsIPv6LinkLocal ? ip + "%" + c[9] : ip.ToString(); yield return new Route { Iface = c[9], Gw = gw, Metric = metric };
            }
        }
        internal static string MacOf(string ip, string iface)
        {
            foreach (var l in Sys.Read("/proc/net/arp").Split('\n').Skip(1)) { var c = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (c.Length >= 6 && c[0] == ip && c[5] == iface && c[3] != "00:00:00:00:00:00" && c[2] != "0x0") return c[3].ToLowerInvariant(); }
            return "";
        }
        // the adapter Linux itself sends something out of toward an address (its number), whatever table says so; -1 = none. Nothing is sent
        public static int OutOf(IPAddress to)
        {
            try
            {
                using (var s = new Socket(to.AddressFamily, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect(to, 53); var me = ((IPEndPoint)s.LocalEndPoint).Address;
                    foreach (var n in Names()) if (AddressesOf(n).Any(a => a.Equals(me))) { long ix = Sys.Num("/sys/class/net/" + n + "/ifindex"); return ix > 0 ? (int)ix : -1; }
                }
            }
            catch (SocketException) { } return -1;
        }
        internal static Func<IPAddress, int> Out = to => Cfg.Root == "" ? OutOf(to) : -1;
        static string NameOf(int ix) { if (ix > 0) foreach (var n in Names()) if (Sys.Num("/sys/class/net/" + n + "/ifindex") == ix) return n; return ""; }
        // bytes in and out since the adapter came up; false = not known
        public static bool Bytes(string iface, out long rx, out long tx) { rx = Sys.Num("/sys/class/net/" + iface + "/statistics/rx_bytes"); tx = Sys.Num("/sys/class/net/" + iface + "/statistics/tx_bytes"); return rx >= 0 && tx >= 0; }

        // ---------- name servers: the real ones. systemd's own helper (127.0.0.53) answers from memory while the line is dead
        internal static List<string> Resolvers()
        {
            var l = Servers("/etc/resolv.conf"); if (l.Count == 0 || l.Contains("127.0.0.53") || l.Contains("127.0.0.54")) { var up = Servers("/run/systemd/resolve/resolv.conf"); if (up.Count > 0) l = up; } return l;
        }
        static List<string> Servers(string file)
        {
            var r = new List<string>(); foreach (var raw in Sys.Read(file).Split('\n')) { var c = raw.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); IPAddress a; if (c.Length >= 2 && c[0] == "nameserver" && IPAddress.TryParse(c[1], out a) && c[1].All(x => x > 32 && x < 127) && !r.Contains(c[1])) r.Add(c[1]); } return r;
        }
    }
}
