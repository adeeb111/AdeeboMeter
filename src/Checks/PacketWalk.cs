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
    // 1 Jan 2027 (from Adeeb's own notebook, "Packet Flow"): the whole journey of the first packet, from joining the Wi-Fi to the
    // page - what each box asks itself, which table it reads, and what the frame looks like when it leaves. The PC's own side is
    // read from Windows during the check; what no PC can see (inside the router, the far end) is kept apart and says so.
    static class PacketWalk
    {
        public const int PC = 0, Air = 1, Router = 2, Net = 3, Server = 4;
        public const string All = "ff:ff:ff:ff:ff:ff", Unseen = "not visible from here";
        public static readonly int StartTtl =
#if LINUX
            64;
#else
            128;
#endif

        // the network as it was during the check: read from Windows, nothing sent
        public sealed class Facts
        {
            public string Adapter = "", Ip = "", Mac = "", Gw = "", GwMac = "", Dhcp = "", Dns = "", DnsMac = "", Ssid = "", Bssid = "", Channel = "", Sec = "", DstMac = "", Screen = "", Inner = "", Isp = "";
            public int Prefix = -1, Signal = -1, Rate = -1, Mhz, Width = 20, Rssi, Phy, TxKbps; public long Lease = -1, WireBps; public bool Wifi, Mobile, Vpn, ByHand;
            public List<Routes.R> Ways = new List<Routes.R>(), DnsWays = new List<Routes.R>();   /* every route that matches, the one used first */
        }
        public sealed class Cell { public string Name, Val; public bool New; }
        public sealed class Layer { public string Name; public List<Cell> Cells = new List<Cell>(); }
        public sealed class Table { public string Name; public string[] Head; public List<string[]> Rows = new List<string[]>(); public int Hit = -1; }
        public static readonly string[] Osi = { "", "L1 Physical", "L2 Data link", "L3 Network", "L4 Transport", "L5 Session", "L6 Presentation", "L7 Application" };
        public sealed class Step
        {
            public int On, Ch, From, To, Lv = 3, HopA = -1, HopB = -1; public bool Everyone, Mine; public string Title = "", Why = "", Label = "";
            public List<string> Seen = new List<string>(), Does = new List<string>(), Calc = new List<string>(); public int Qam;   /* Calc: worked out from what was read */
            public List<Layer> Frame = new List<Layer>(); public Table T;
        }

        public static Facts Read(Monitor m, IPAddress target, string localIp, bool viaVpn, string dns)
        {
            var f = new Facts { Vpn = viaVpn, Dns = dns ?? "", Inner = viaVpn ? localIp : "" }; NetworkInterface nic = null;
            foreach (var n in AdeeboMeter.Nics.All()) try { if (!viaVpn && n.GetIPProperties().UnicastAddresses.Any(u => u.Address.ToString() == localIp)) { nic = n; break; } } catch (NetworkInformationException) { }
            if (nic == null) lock (m.L) nic = m.Primary;   /* a VPN's own packets leave through the real adapter under it */
            try { string asn = WorldOutages.MyAsn(m) ?? ""; if (asn != "") f.Isp = "AS" + asn.TrimStart('A', 'S', 'a', 's'); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (nic == null) return f;
#if LINUX
            f.Screen = Nix.Screen();
#else
            f.Screen = HwLive.ScreenNow();
#endif
            f.Adapter = nic.Name; f.WireBps = nic.Speed; f.Wifi = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; f.Mobile = nic.NetworkInterfaceType == NetworkInterfaceType.Wwanpp || nic.NetworkInterfaceType == NetworkInterfaceType.Wwanpp2; var p = nic.GetIPProperties(); bool six = !viaVpn && target != null && target.AddressFamily == AddressFamily.InterNetworkV6;
            var mac = nic.GetPhysicalAddress().GetAddressBytes(); if (mac.Length == 6) f.Mac = string.Join(":", mac.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
            var fam = six ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork; var ua = p.UnicastAddresses.Where(u => u.Address.AddressFamily == fam).OrderByDescending(u => u.Address.ToString() == localIp).FirstOrDefault();
            if (ua != null)
            {
                f.Ip = ua.Address.ToString(); f.Prefix = six ? 64 : Bits(ua.IPv4Mask);
#if !LINUX
                try { f.ByHand = ua.PrefixOrigin == PrefixOrigin.Manual; if (ua.PrefixOrigin == PrefixOrigin.Dhcp && ua.DhcpLeaseLifetime > 0 && ua.DhcpLeaseLifetime < 365L * 86400) f.Lease = ua.DhcpLeaseLifetime; } catch { }
#endif
            }
            var gw = p.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == fam && !a.Equals(IPAddress.Any)); if (gw != null) f.Gw = gw.ToString();
            try { var d = p.DhcpServerAddresses.FirstOrDefault(); if (d != null) f.Dhcp = d.ToString(); } catch { }
            try
            {
                bool failed; var arp = Arp.Table(out failed); Func<string, string> of = ip => { var e = arp.FirstOrDefault(z => z.Ip == ip); return e == null ? "" : e.Mac; };
                f.GwMac = of(f.Gw); f.DnsMac = of(f.Dns); if (target != null) f.DstMac = of(target.ToString());
                var table = Routes.Read(); IPAddress da; if (IPAddress.TryParse(f.Dns, out da) && da.AddressFamily == AddressFamily.InterNetwork) Routes.Best(table, da, out f.DnsWays);
                if (target != null && target.AddressFamily == AddressFamily.InterNetwork) Routes.Best(table, target, out f.Ways);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            if (f.Wifi) lock (m.L) { f.Ssid = m.Ssid; f.Bssid = (m.Bssid ?? "").ToLowerInvariant().Replace('-', ':'); f.Channel = m.WifiChannel; f.Signal = m.WifiSignal; f.Rate = m.RxRate; }
#if !LINUX
            if (f.Wifi) try { WlanApi.Now now; if (WlanApi.Current(out now, nic.Id) == 0 && now != null)
                {
                    f.Sec = now.Sec; f.Phy = now.Phy; f.TxKbps = now.TxKbps; string err; var b = WlanApi.List(false, out err).FirstOrDefault(q => q.Bssid == now.Bssid);   /* what Windows already knows of it: no new scan */
                    if (b != null) { f.Mhz = b.FreqMHz; f.Width = b.Width; f.Rssi = b.Rssi; }
                }
            } catch (Exception e) { if (e is OutOfMemoryException) throw; }
#else
            Nix.Facts(f, nic.Name, target);
#endif
            return f;
        }
        static int Bits(IPAddress mask) { if (mask == null) return -1; int n = 0; foreach (var b in mask.GetAddressBytes()) for (int i = 7; i >= 0; i--) if ((b >> i & 1) != 0) n++; return n; }
        internal static string NetOf(string ip, int prefix)
        {
            IPAddress a; if (prefix < 0 || !IPAddress.TryParse(ip, out a)) return "?"; var b = a.GetAddressBytes();
            for (int i = 0; i < b.Length; i++) { int keep = Math.Max(0, Math.Min(8, prefix - i * 8)); b[i] &= (byte)(0xFF << (8 - keep)); } return new IPAddress(b) + "/" + prefix;
        }
        internal static bool Near(Facts f, string ip) { IPAddress a, me; return IPAddress.TryParse(ip, out a) && IPAddress.TryParse(f.Ip, out me) && a.AddressFamily == me.AddressFamily && f.Prefix > 0 && NetOf(ip, f.Prefix) == NetOf(f.Ip, f.Prefix); }
        static string Or(string a, string b) { return string.IsNullOrEmpty(a) ? b : a; }
        static string Ms(double v) { return v.ToString(v < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " ms"; }

        static Layer Lay(string name, string fresh, params string[] nv)   /* fresh: the cells this step changed, "|name|name|" */
        {
            var l = new Layer { Name = name }; for (int i = 0; i + 1 < nv.Length; i += 2) l.Cells.Add(new Cell { Name = nv[i], Val = nv[i + 1], New = fresh == "*" || fresh.Contains("|" + nv[i] + "|") }); return l;
        }
        static Layer Eth(string fresh, string to, string from, string type) { return Lay("Ethernet", fresh, "To MAC", to, "From MAC", from, "Type", type, "FCS", fresh == "" ? "ok" : "new"); }
        static Layer Ip(string fresh, string from, string to, int ttl, string proto) { return Lay("IP", fresh, "From", from, "To", to, "TTL", ttl < 0 ? "lower" : ttl.ToString(CultureInfo.InvariantCulture), "Carries", proto); }
        static Table Same(Facts f, string ip, string what)
        {
            bool near = Near(f, ip); string mine = NetOf(f.Ip, f.Prefix), its = NetOf(ip, f.Prefix);
            if (f.Prefix <= 32 && ip.IndexOf(':') < 0)
            {
                Func<string, string> bin = a => string.Join(".", IPAddress.Parse(a).GetAddressBytes().Select(b => Convert.ToString(b, 2).PadLeft(8, '0'))); string mask = NetOf("255.255.255.255", f.Prefix).Split('/')[0], m0 = mine.Split('/')[0], i0 = its.Split('/')[0];
                return new Table { Name = "Address AND mask, in bits", Head = new[] { "", "Address", "Binary" }, Rows = { new[] { "This PC", f.Ip, bin(f.Ip) }, new[] { "Mask /" + f.Prefix, mask, bin(mask) }, new[] { "Network", m0, bin(m0) }, new[] { what, ip, bin(ip) }, new[] { "Its network", i0, bin(i0) }, new[] { near ? "Same: local" : "Different", near ? "deliver directly" : "to the router", "" } }, Hit = 5 };
            }
            return new Table { Name = "Address and mask", Head = new[] { "", "Address", "Network" }, Rows = { new[] { "This PC", f.Ip, mine }, new[] { what, ip, its }, new[] { near ? "Same: local" : "Different: remote", near ? "deliver it directly" : "hand it to the router", "" } }, Hit = 2 };
        }
        static Table WayTable(List<Routes.R> ways)
        {
            var t = new Table { Name = "Routing table: the rows that match", Head = new[] { "Destination", "Next hop", "Metric" }, Hit = 0 };
            foreach (var r in ways.Take(4)) t.Rows.Add(new[] { r.Prefix == 0 ? "0.0.0.0/0 (default)" : Routes.Ip(r.Dest) + "/" + r.Prefix, r.Gateway, r.Metric.ToString(CultureInfo.InvariantCulture) + (r.Vpn ? " · VPN" : "") }); return t;
        }

        static Table HopTable(DestResult d, int a, int b, Facts f)
        {
            var t = new Table { Name = f.Vpn ? "Routers inside the tunnel, as traced" : "Routers, as traced by this check", Head = new[] { "Hop", "Router", "Place", "TTL in, out", "There and back" } };
            for (int i = a; i <= b && i < d.Hops.Count; i++)
            {
                if (b - a > 9 && i == a + 5) { t.Rows.Add(new[] { "...", (b - a - 9) + " more", "", "", "" }); i = b - 4; }
                var h = d.Hops[i]; var s = h.Item1 == null ? null : SpotOf(d, i); string nm = Name(d, h.Item1); t.Rows.Add(new[] { (i + 1).ToString(CultureInfo.InvariantCulture), h.Item1 == null ? "no reply" : h.Item1 + (nm != "" ? "  " + nm : ""), s == null ? "" : s.Name, (StartTtl - i) + ", " + (StartTtl - i - 1), h.Item1 == null ? "" : Ms(h.Item2) });
            }
            if (t.Rows.All(r => r[2] == "")) { t.Head = new[] { t.Head[0], t.Head[1], t.Head[3], t.Head[4] }; t.Rows = t.Rows.Select(r => new[] { r[0], r[1], r[3], r[4] }).ToList(); }   /* no city known: no empty column */
            return t;
        }
        // whose routers they are, in order: the registry's name when online lookups are on, else the one in the router's own name
        internal static List<Tuple<string, int, int>> Nets(DestResult d, int shown)
        {
            var res = new List<Tuple<string, int, int>>(); var hops = d.Hops; if (hops == null) return res; int from = hops.Count > 0 && (hops[0].Item1 == null || DestCheck.Kind(hops[0].Item1) == "private") ? 1 : 0;   /* hop 1 is your own router */
            for (int i = from; i < shown && i < hops.Count; i++)
            {
                string who = hops[i].Item1 == null ? null : OwnerAt(d, i); var last = res.Count > 0 ? res[res.Count - 1] : null;
                if (last != null && (who == null || who == last.Item1)) res[res.Count - 1] = Tuple.Create(last.Item1, last.Item2, i); else res.Add(Tuple.Create(who ?? "", i, i));   /* a silent router stays with the one before it */
            }
            return res;
        }
        internal static string OwnerAt(DestResult d, int i) { var p = d.Placed; return p != null && i < p.Count && p[i].As != "" ? p[i].As : p != null && i < p.Count && p[i].Ix != "" ? p[i].Ix : DestCheck.OwnerOf(Name(d, d.Hops[i].Item1)) ?? ""; }
        // after the check, and only with online lookups switched on: whose each router is and where (the same lookup as My internet)
        public static void Place(DestResult d)
        {
            if (!Online.On || d.Hops == null || !Online.Shareable(d.Addr)) return; int end = d.Hops.FindIndex(h => h.Item1 == d.Addr); var me = Home();
            var l = d.Hops.Take(end >= 0 ? end + 1 : d.Hops.Count).Select((h, i) => new PathTools.Hop { N = i + 1, Ip = h.Item1 ?? "", Rtt = h.Item1 == null ? -1 : (long)Math.Ceiling(h.Item2) }).ToList();
            d.Placed = WorldPath.Place(l, me == null ? null : new Online.Place { City = me.Name, Lat = me.Lat, Lon = me.Lon }, true, ip => Name(d, ip));
        }
        static string Name(DestResult d, string ip) { string n; var all = d.Names; return ip != null && all != null && all.TryGetValue(ip, out n) ? n ?? "" : ""; }

        // ---------- places for the map: a router's city is in its name, and the speed of light can rule it out. Nobody is asked.
        public sealed class Spot { public string Name = "", Cc = ""; public double Lat, Lon; public int A, B; public bool Me, End; }   /* A..B: its hops, from 0 */
        public static Spot Home()
        {
            double la, lo; var p = (Cfg.WeatherPlace ?? "").Split(new[] { ';' }, 3);   /* the place picked for the weather, a whole city */
            if (p.Length < 3 || !double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out la) || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lo)) return null;
            return new Spot { Name = p[2].Split(',')[0].Trim(), Lat = la, Lon = lo, Me = true, A = -1, B = -1 };
        }
        static Spot SpotOf(DestResult d, int hop)
        {
            var h = d.Hops[hop]; if (h.Item1 == null || !Online.Shareable(h.Item1)) return null; var p = d.Placed; if (p != null && hop < p.Count) { var x = p[hop]; return double.IsNaN(x.Lat) || x.City == "" ? null : new Spot { Name = x.City, Cc = x.Cc, Lat = x.Lat, Lon = x.Lon, A = hop, B = hop }; } var c = WorldPath.FromHostName(Name(d, h.Item1)); if (c == null) return null; var me = Home();
            return me != null && !WorldPath.Possible(WorldPath.Km(me.Lat, me.Lon, c.Lat, c.Lon), h.Item2) ? null : new Spot { Name = c.Name, Cc = c.Cc, Lat = c.Lat, Lon = c.Lon, A = hop, B = hop };
        }
        // you, then each city the routers name, in order. reachKm: how far the server can be at most, when nothing says where it is
        public static List<Spot> Spots(DestResult d, out double reachKm)
        {
            var res = new List<Spot>(); reachKm = double.NaN; var me = Home(); if (me != null) res.Add(me); var hops = d.Hops; int end = hops == null ? -1 : hops.FindIndex(h => h.Item1 == d.Addr);
            for (int i = 0; hops != null && i < hops.Count && (end < 0 || i <= end); i++)
            {
                var s = SpotOf(d, i); if (s == null) continue; var last = res.Count > 0 ? res[res.Count - 1] : null;
                if (last != null && !last.Me && last.Name == s.Name) last.B = i; else { res.Add(s); last = s; } if (i == end) last.End = true;
            }
            if (!res.Any(s => s.End)) { double ms = end >= 0 ? hops[end].Item2 : d.TcpMs; if (me != null && ms > 0) reachKm = Math.Max(50, ms * 100); }
            return res;
        }

        static Table CertTable(List<CertView> l)
        {
            var t = new Table { Name = "The chain, from the site up to the root", Head = new[] { "Certificate", "Key", "Signed with", "Until" }, Hit = 0 };
            foreach (var q in l) t.Rows.Add(new[] { q.Name, q.Key, q.Sig, q.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }); return t;
        }
        public static List<Step> Of(DestResult d) { var s = Build(d); return d.Net != null && d.Net.Mobile && !d.Net.Wifi ? Phone(s) : s; }
        // mobile data: no switch, no Ethernet, no MAC addresses and no router of yours. Those steps go, and the two about the signal say radio
        static List<Step> Phone(List<Step> s)
        {
            var no = new HashSet<string> { L.T("Know the router's MAC?"), L.T("Do I know its MAC?"), L.T("Ask: who has this IP?"), L.T("The router answers"), L.T("The other device answers"), L.T("DNS server: near or far?"), L.T("Destination: near or far?"), L.T("Through the air"), L.T("The switch passes it on"), L.T("Is this frame for me?"), L.T("Where does it go next?"), L.T("Swap the address (NAT)"), L.T("TTL minus one, new frame"), L.T("Out on the line"), L.T("Router knows who asked") };
            s.RemoveAll(z => no.Contains(z.Title));
            foreach (var z in s)
            {
                if (z.Title == L.T("Plug in the cable")) { z.Title = L.T("Join the mobile network"); z.Why = L.T("The modem signs in to a cell tower with the SIM card."); z.Label = "SIM"; z.Does.Clear(); z.Seen.RemoveAll(q => q.StartsWith("Your MAC", StringComparison.Ordinal)); }
                else if (z.Title == L.T("Get an address")) { z.Why = L.T("The mobile network gives your PC its address."); z.Everyone = false; z.Label = "IP"; z.Does.Clear(); z.Frame.Clear(); z.Seen.RemoveAll(q => q.StartsWith("Router", StringComparison.Ordinal)); }
                else if (z.Title == L.T("Bits to volts")) { z.Title = L.T("Bits to radio waves"); z.Why = L.T("The modem turns the bits into radio waves. The tower passes them on to the mobile network."); z.Label = "Radio"; z.To = Router; z.Does.Clear(); z.Calc.Clear(); z.Seen.Clear(); z.T = null; z.Qam = 0; z.Does.AddRange(new[] { "Error-correction bits go in first, so a few lost ones can be rebuilt", "The tower tells the modem when to send and how many bits a point may carry", "A weaker signal means fewer bits a point, so the speed drops" }); }
                else if (z.Title == L.T("Volts to bits")) { z.Title = L.T("Radio waves to bits"); z.Label = "Radio"; z.Why = L.T("Your PC's antennas pick up the wave. The radio works out which point each one was meant to be."); z.Does.Clear(); z.Does.Add("Repair wrong bits with the error-correction bits, or ask the tower to send again"); }
                z.Frame.RemoveAll(q => q.Name == "Ethernet"); z.Does.RemoveAll(q => q.Contains("MAC") || q.StartsWith("Ethernet", StringComparison.Ordinal) || q.Contains("NAT table"));
            }
            return s;
        }
        static List<Step> Build(DestResult d)
        {
            var res = new List<Step>(); var f = d.Net; if (f == null) return res;
            int cut = d.Target.LastIndexOf(':'); string host = cut > 0 ? d.Target.Substring(0, cut) : d.Target; string dst = d.Addr; bool named = d.Val[0] != "IP given", noName = d.Lv[0] == 2; IPAddress da;
            bool known = IPAddress.TryParse(dst, out da); IPAddress mine; bool mineKnown = IPAddress.TryParse(f.Ip, out mine), six = f.Vpn && mineKnown ? mine.AddressFamily == AddressFamily.InterNetworkV6 : known && da.AddressFamily == AddressFamily.InterNetworkV6;   /* in a VPN: of the packet outside, the one that is sent */
            bool nat = !six && (!mineKnown || IspReport.Private(mine) || DestCheck.Kind(f.Ip) == "cgnat"); string port = d.Port > 0 ? d.Port.ToString(CultureInfo.InvariantCulture) : "";
            string me = Or(f.Mac, "this PC"), gwMac = Or(f.GwMac, "the router's MAC"), gw = Or(f.Gw, "the router"), ipv = six ? "IPv6" : "IPv4", my = d.LocalPort > 0 ? d.LocalPort.ToString(CultureInfo.InvariantCulture) : "a free port", apName = f.Wifi ? "access point" : "switch";
            Func<int, int, string, string, int, int, Step> add = (ch, osi, title, why, from, to) => { var s = new Step { Ch = ch, On = osi, Title = title, Why = why, From = from, To = to }; res.Add(s); return s; };
            Step z;
            if (da != null && (IPAddress.IsLoopback(da) || dst == f.Ip || f.Inner != "" && dst == f.Inner)) { z = add(0, 3, L.T("It never leaves this PC"), L.T("This address is the PC itself, so Windows hands the packet straight to the program."), PC, PC); z.Seen.Add(dst + " is this PC"); return res; }

            // ---- join the network
            if (f.Wifi)
            {
                z = add(0, 2, L.T("Join the Wi-Fi"), L.T("The access point sends out its name about ten times a second. Your PC hears it and asks to join."), PC, Air); z.Label = "Association";
                if (f.Ssid != "") z.Seen.Add("Network: " + f.Ssid); if (f.Bssid != "") z.Seen.Add("Access point's MAC (BSSID): " + f.Bssid); if (f.Channel != "") z.Seen.Add("Channel: " + f.Channel + (f.Signal >= 0 ? " · signal " + f.Signal + "%" : ""));
                z.Does.AddRange(new[] { "Beacon: the access point announces its name, channel and security", "Authentication: your PC says hello, the access point accepts", "Association: your PC joins and the access point notes its MAC" });
                bool owe = f.Sec == "Enhanced Open", wep = f.Sec == "WEP", ent = f.Sec.Contains("Enterprise");
                if (wep) { z = add(0, 2, L.T("Agree on a key"), L.T("WEP uses one old key for everyone. It can be broken in minutes, so treat this Wi-Fi as open."), Air, PC); z.Label = "WEP"; z.Seen.Add("Security: WEP"); }
                else if (f.Sec != "Open" && f.Sec != "")
                {
                    z = add(0, 2, L.T("Agree on a key"), owe ? L.T("There is no password, but both sides make a fresh key, so what your PC sends over the air is encrypted.") : ent ? L.T("You sign in with an account or a certificate. Both sides get a key from that, and the air is encrypted.") : L.T("Both sides prove they know the password without sending it. After this, what your PC sends over the air is encrypted."), Air, PC); z.Label = "4-way handshake";
                    z.Seen.Add("Security: " + f.Sec); if (owe) z.Does.Add("A key exchange first (Diffie-Hellman): someone who only listens can't work out the key"); if (f.Sec == "WPA3") z.Does.Add("SAE first: a secret made fresh for this visit, so a recorded one can't be guessed later");
                    z.Does.AddRange(new[] { "1. The access point sends a random number", "2. Your PC sends its own, with proof that it knows the secret", "3. The access point proves the same and sends the key for group traffic", "4. Your PC confirms, and both start encrypting" });
                }
            }
            else
            {
                z = add(0, 1, L.T("Plug in the cable"), L.T("Both ends agree on a speed. The switch learns your PC's MAC from the first frame it sends."), PC, Air); z.Label = "Link up"; if (f.Adapter != "") z.Seen.Add("Adapter: " + f.Adapter); z.Seen.Add("Your MAC: " + me);
                z.Does.Add("The switch writes your MAC next to the port it came in on");
            }
            if (six)
            {
                z = add(0, 3, L.T("Get an address"), L.T("The router announces the network. Your PC makes its own address inside it."), Router, PC); z.Label = "Router advertisement"; z.Seen.Add("Your address: " + f.Ip); if (f.Gw != "") z.Seen.Add("Router: " + f.Gw);
                z.Does.AddRange(new[] { "Router advertisement: the network's prefix and the router's own address", "Your PC adds its own half and checks that nobody else uses it" });
            }
            else if (f.ByHand) { z = add(0, 3, L.T("Get an address"), L.T("Someone typed this address in by hand, so your PC keeps it."), PC, PC); z.Seen.Add("Your address: " + f.Ip + "/" + f.Prefix); z.Seen.Add("Router: " + gw); z.Seen.Add("DNS server: " + Or(f.Dns, "?")); }
            else
            {
                z = add(0, 7, L.T("Get an address"), L.T("Your PC has no address yet, so it asks everyone on the network. The DHCP server, usually the router, lends it one."), PC, Router); z.Everyone = true; z.Label = "DHCP"; z.Seen.Add("Your address: " + f.Ip + (f.Prefix > 0 ? "/" + f.Prefix : "")); z.Seen.Add("Router (default gateway): " + gw); z.Seen.Add("DNS server: " + Or(f.Dns, "?"));
                if (f.Dhcp != "") z.Seen.Add("Lent by: " + f.Dhcp + (f.Lease > 0 ? " for " + (f.Lease >= 172800 ? f.Lease / 86400 + " days" : f.Lease >= 7200 ? f.Lease / 3600 + " hours" : Math.Max(1, f.Lease / 60) + " minutes") : ""));
                z.Does.AddRange(new[] { "Discover: is there a DHCP server? (to everyone)", "Offer: you can have this address", "Request: I'll take it (to everyone)", "Ack: it's yours, with the mask, the router and the DNS server" });
                z.Frame.Add(Eth("*", All, me, "IPv4")); z.Frame.Add(Ip("*", "0.0.0.0", "255.255.255.255", StartTtl, "UDP")); z.Frame.Add(Lay("UDP", "*", "From port", "68", "To port", "67", "Says", "DHCP Discover"));
            }

            // ---- the name, and the router it has to go through first
            bool dnsSelf = false, dnsNear = false; IPAddress dn; bool dnsKnown = IPAddress.TryParse(f.Dns, out dn); if (dnsKnown) { dnsSelf = IPAddress.IsLoopback(dn); dnsNear = Near(f, f.Dns); }
            bool dnsOther = dnsKnown && !dnsSelf && mineKnown && dn.AddressFamily != mine.AddressFamily, dnsHome = dnsOther && IspReport.Private(dn), dnsIn = f.Vpn && dnsKnown && !dnsSelf && (f.DnsWays.Count > 0 ? f.DnsWays[0].Vpn : !dnsNear);   /* asked over the other IP version; asked inside the tunnel */
            bool near = !f.Vpn && dst != "" && Near(f, dst), dnsGw = f.Dns == f.Gw && f.Gw != "";
            if (named)
            {
                z = add(1, 7, L.T("Name to address"), L.T("A packet needs a numeric address. Your PC checks the names it remembers, then asks the DNS server."), PC, PC); z.Seen.Add("You typed: " + host); z.Seen.Add("DNS server: " + Or(f.Dns, "the one Windows is set to"));
                if (dnsSelf) z.Seen.Add("That address is a program on this PC, such as a filter. It asks an outside server for you"); z.Does.AddRange(new[] { "Look in the hosts file and the DNS cache", "Nothing there: ask the DNS server" });
                if (dnsKnown && !dnsSelf && dn.AddressFamily == AddressFamily.InterNetwork && f.Prefix > 0 && !six && !f.Vpn)
                { z = add(1, 3, L.T("DNS server: near or far?"), L.T("Your PC applies its mask to both addresses. If the network matches, it delivers directly. If not, the router takes it."), PC, PC); z.T = Same(f, f.Dns, "DNS server"); if (dnsGw) z.Seen.Add("The DNS server is the router itself"); }
            }
            bool askRouter = !near || named && !dnsSelf && (!dnsNear || dnsGw); string hopIp = askRouter ? gw : dst, hopMac = askRouter ? f.GwMac : f.DstMac; int hopAt = askRouter ? Router : Server; string who = askRouter ? "the router" : "the other device";
            var ways = named && dnsKnown && !dnsSelf && !dnsOther && f.DnsWays.Count > 0 ? f.DnsWays : f.Ways;
            z = add(2, 3, L.T("Check the routing table"), L.T("Windows picks the longest match: a single address first, then a network, then the default route."), PC, PC); if (ways.Count > 0) z.T = WayTable(ways); else if (f.Gw != "") z.Seen.Add("Default route: " + gw); if (f.Vpn) z.Seen.Add("The VPN's own route can win here. The wrapped packet then takes the default route");
            z.Does.AddRange(new[] { "Search for a matching host address", "Search for a matching network address", "Search for a default entry" });
            z = add(2, 2, askRouter ? L.T("Know the router's MAC?") : L.T("Do I know its MAC?"), L.T("Your PC has the IP of the next box, but a frame needs its MAC. It looks in the ARP table."), PC, PC);
            z.T = new Table { Name = six ? "Neighbour table" : "ARP table", Head = new[] { "IP", "MAC" }, Rows = { new[] { hopIp, Or(hopMac, six ? "not read here" : "no entry") } }, Hit = 0 }; z.Seen.Add(hopMac != "" ? "It's known by now, so your PC didn't have to ask again" : six ? "IPv6 keeps this in its neighbour table" : "No entry was there when this was read");
            z.Does.Add("No entry: the packet waits, and the next two steps happen first");
            z = add(2, 2, L.T("Ask: who has this IP?"), L.T("Every device on the network gets the question. The one that owns the address answers."), PC, hopAt); z.Everyone = !six; z.Label = six ? "Neighbour solicitation" : "ARP request";
            z.Does.AddRange(six ? new[] { "IPv6 asks a small group instead of everyone", "Only the device with that address answers" } : new[] { "The " + apName + " sends it out of every port. Everything it reaches is the broadcast domain", "Other PCs drop it, because the address isn't theirs", "From the question, " + who + " learns your PC's IP and MAC" });
            z.Frame.Add(Eth("*", six ? "33:33:ff:..." : All, me, six ? "IPv6" : "ARP")); z.Frame.Add(Lay(six ? "NDP" : "ARP", "*", "Asks", "Who has " + hopIp + "?", "Tell", Or(f.Ip, "this PC")));
            z = add(2, 2, askRouter ? L.T("The router answers") : L.T("The other device answers"), L.T("The answer goes to your PC only. Both sides store the IP and MAC pair and reuse it until it expires."), hopAt, PC); z.Label = six ? "Neighbour advertisement" : "ARP reply"; if (hopMac != "") z.Seen.Add(hopIp + " is at " + hopMac);
            z.Frame.Add(Eth("*", me, Or(hopMac, who), six ? "IPv6" : "ARP")); z.Frame.Add(Lay(six ? "NDP" : "ARP", "*", "Says", hopIp + " is at " + Or(hopMac, "its MAC")));
            if (named)
            {
                z = add(1, 7, L.T("Ask the DNS server"), noName ? L.T("No address came back for this name, so the journey ends here.") : L.T("Your PC sends the name and gets an address back."), PC, dnsSelf ? PC : dnsGw || dnsHome && !dnsIn ? Router : dnsNear ? Air : Net); z.Label = "DNS"; z.Lv = noName ? 2 : d.Lv[0];
                if (!double.IsNaN(d.DnsMs)) z.Seen.Add("Took " + Ms(d.DnsMs)); if (noName) z.Seen.Add("Answer: " + d.Val[0]); else z.Seen.Add(host + " = " + dst);
                if (dnsIn) { z.Seen.Add("The question goes through the VPN's tunnel"); z.Frame.Add(Eth("*", gwMac, me, ipv)); z.Frame.Add(Ip("*", Or(f.Ip, "this PC"), "the VPN server", StartTtl, "the VPN tunnel")); z.Frame.Add(Lay("Inside", "*", "Encrypted", "the question to " + f.Dns)); }
                else if (dnsOther) { z.Seen.Add("The question goes over " + (dn.AddressFamily == AddressFamily.InterNetworkV6 ? "IPv6" : "IPv4") + ", the site over " + ipv + ": your PC has both"); z.Frame.Add(Lay("UDP", "*", "From port", "a free port", "To port", "53", "Asks", host + "?")); }
                else if (!dnsSelf) { z.Frame.Add(Eth("*", dnsNear && !dnsGw ? Or(f.DnsMac, "its MAC") : gwMac, me, dn != null && dn.AddressFamily == AddressFamily.InterNetworkV6 ? "IPv6" : "IPv4")); z.Frame.Add(Ip("*", Or(f.Ip, "this PC"), Or(f.Dns, "DNS server"), StartTtl, "UDP")); z.Frame.Add(Lay("UDP", "*", "From port", "a free port", "To port", "53", "Asks", host + "?")); }
                if (noName) return res;
            }
            if (d.Lv[1] == 2) { z = add(3, 3, L.T("No way there"), L.T("Windows has no route to this address. Nothing was sent."), PC, PC); z.Lv = 2; return res; }

            // ---- the packet itself
            string outTo = f.Vpn ? "the VPN server" : dst, outFrom = Or(f.Ip, "this PC"), proto = f.Vpn ? "the VPN tunnel" : "TCP", first = near ? Or(f.DstMac, "its MAC") : gwMac; Func<string, Layer> tcp = (say) => f.Vpn ? Lay("Inside", "", "Encrypted", "your packet to " + dst) : Lay("TCP", "", "From port", my, "To port", port, "Says", say);
            if (f.Prefix > 0 && !f.Vpn) { z = add(3, 3, L.T("Destination: near or far?"), near ? L.T("Same network, so your PC delivers it directly. The router isn't needed.") : L.T("Different network, so it goes to the router. Your PC already knows the router's MAC."), PC, PC); z.T = Same(f, dst, "Destination"); }
            z = add(3, 4, L.T("Build the packet"), L.T("A TCP segment goes inside an IP packet, and the packet goes inside an Ethernet frame."), PC, PC); z.Label = "SYN";
            z.Does.AddRange(new[] { "TCP: may I connect? (SYN), from your port to port " + port, "IP: from your address to the server's. This pair stays the same until the router", "Ethernet: from your MAC to the " + (near ? "other device's" : "router's") + " MAC. This pair lasts one hop only" }); if (d.LocalPort > 0) z.Seen.Add("Your port for this connection: " + d.LocalPort);
            if (f.Vpn) { z.Seen.Add("A VPN is on: your packet, from " + Or(f.Inner, "the tunnel's address") + ", is encrypted and put inside another one"); z.Does.Add("VPN: the outside only sees a packet to the VPN server"); }
            z.Frame.Add(Eth("*", first, me, ipv)); z.Frame.Add(Ip("*", outFrom, outTo, StartTtl, proto)); var t0 = tcp("SYN"); foreach (var c in t0.Cells) c.New = true; z.Frame.Add(t0);

            // ---- first hop
            if (f.Wifi)
            {
                z = add(4, 2, L.T("Through the air"), L.T("Devices on the same channel take turns. Your PC waits until it is free, sends, and waits for a receipt."), PC, Air); z.Label = "Wi-Fi frame"; if (f.Rate > 0) z.Seen.Add("Link speed now: " + f.Rate + " Mbps"); if (f.Channel != "") z.Seen.Add("Channel: " + f.Channel); if (f.Sec != "" && f.Sec != "Open") z.Seen.Add("Encrypted with " + f.Sec);
                z.Does.AddRange(new[] { "Listen until the channel is free, then wait a short random time", "The Wi-Fi frame has three addresses: who transmits, who receives, and the final destination", "The access point confirms every frame. If no receipt comes, your PC sends it again" });
                z.Frame.Add(Lay("Wi-Fi", "*", "Receiver", Or(f.Bssid, "access point"), "Transmitter", me, "Destination", first)); z.Frame.Add(Ip("", outFrom, outTo, StartTtl, proto)); z.Frame.Add(tcp("SYN"));
            }
            z = f.Wifi ? add(4, 1, L.T("Bits to radio waves"), L.T("The radio turns groups of bits into points: each point is one strength and one phase of the wave."), PC, Air) : add(4, 1, L.T("Bits to volts"), L.T("The network card turns the bits into voltage levels on the cable's copper pairs."), PC, Air);
            z.Label = f.Wifi ? "Radio" : "Signal"; if (f.Wifi) { z.Does.AddRange(new[] { "A preamble goes first, so the other radio can lock on to the timing", "Scramble the bits, so long runs of 0 or 1 disappear", "Add error-correction bits, so a few lost ones can be rebuilt", "Turn each group of bits into one point of the modulation", "Send all the points at once, each on its own narrow carrier (OFDM)", "A weaker signal needs fewer points, further apart, so the speed drops" }); PacketBits.Air(f, z); }
            else { z.Does.AddRange(new[] { "Preamble: 7 bytes of 10101010, so the other end finds the rhythm", "SFD: 10101011, the frame starts after this byte", "The frame itself, then a gap of 12 bytes before the next one" }); PacketBits.Wire(f, z); }
            z = add(4, 2, f.Wifi ? L.T("Access point passes it on") : L.T("The switch passes it on"), L.T("It looks up the destination MAC and sends the frame out of that port. It doesn't read the IP address."), Air, near ? Server : Router); z.Label = "SYN";
            z.Does.AddRange(new[] { f.Wifi ? "Take off the Wi-Fi wrapping, put the packet in an Ethernet frame" : "Check the FCS: damaged frames are dropped", "Look up the destination MAC in its table. Unknown: send it out of every port", "On a cable, a preamble and a start marker (SFD) go first, so the other end can sync", "At home, the access point, the switch and the router are often one box" }); z.Frame.Add(Eth(f.Wifi ? "*" : "", first, me, ipv)); z.Frame.Add(Ip("", outFrom, outTo, StartTtl, proto)); z.Frame.Add(tcp("SYN"));

            bool open = d.Lv[3] == 0 || d.Lv[3] == 1; int ttl = StartTtl;
            if (!near)
            {
                // ---- inside the router
                z = add(5, 2, L.T("Is this frame for me?"), L.T("Your router checks the frame for damage and finds its own MAC on it, so it opens the frame."), Router, Router); z.Does.AddRange(new[] { "FCS wrong: drop the frame", "Accept it if the MAC is its own, a broadcast, or a multicast it listens to", "Take the IP packet out and throw the frame away" }); z.Frame.Add(Eth("", first, me, ipv));
                z = add(5, 3, L.T("Where does it go next?"), L.T("The router reads the destination address and looks in its own routing table. On a home router the match is nearly always the provider."), Router, Router);
                z.Does.AddRange(new[] { six ? "IPv6 has no header checksum, so there's none to check" : "IP header checksum wrong: drop the packet", "The firewall allows it: the connection starts from inside", "The longest match wins. At home that's the default route", "The route names a next hop, so it looks up how to reach that one too (recursive lookup)" }); z.Frame.Add(Ip("", outFrom, outTo, StartTtl, proto));
                if (nat)
                {
                    z = add(5, 4, L.T("Swap the address (NAT)"), L.T("Your address only works inside your home. The router replaces it with its public one and remembers who asked."), Router, Router); z.Does.AddRange(new[] { "Write a line in the NAT table, so the answer finds its way back", "Change the sender's address, and often the port", f.Vpn ? "The destination stays the VPN server" : "The destination stays the same" });
                    z.T = new Table { Name = "NAT table: the new line", Head = new[] { "Inside", "Outside", "Talks to" }, Rows = { new[] { outFrom + (f.Vpn ? "" : ":" + my), "public address", outTo + (f.Vpn ? "" : ":" + port) } }, Hit = 0 }; outFrom = "public address"; z.Frame.Add(Ip("|From|", outFrom, outTo, StartTtl, proto));
                }
                ttl--; z = add(5, 3, L.T("TTL minus one, new frame"), L.T("Each router lowers the TTL by one, so a lost packet can't circle forever. It then builds a new frame for the next box."), Router, Net); z.Label = "SYN";
                z.Does.AddRange(new[] { "TTL " + (ttl + 1) + " becomes " + ttl, six ? "No checksum to work out again in IPv6" : "The header changed, so the checksum is worked out again", "Find the provider's MAC the same way: ARP table, or ask (some providers use PPPoE instead)" }); z.Frame.Add(Eth("*", "provider's router", "router's outside MAC", ipv)); z.Frame.Add(Ip("|TTL|", outFrom, outTo, ttl, proto)); z.Frame.Add(tcp("SYN"));

                z = add(5, 1, L.T("Out on the line"), L.T("The bits become a signal again, this time on the line your provider put in."), Router, Net); z.Label = "Signal"; z.Seen.Add("Kind of line: this PC can't see it");
                z.Does.AddRange(new[] { "Fibre: a laser switches on and off. 1 is light, 0 is nearly dark", "TV cable (DOCSIS): radio inside copper, up to 4096-QAM, 12 bits a point", "DSL: hundreds of narrow tones on the phone line, up to 15 bits on each", "4G or 5G: radio again (OFDM), up to 256-QAM, 8 bits a point" });

                // ---- across the internet: one step for each network the trace went through, with its real routers
                var hops = d.Hops; int end = hops == null ? -1 : hops.FindIndex(h => h.Item1 == dst), shown = hops == null ? 0 : end >= 0 ? end : hops.FindLastIndex(h => h.Item1 != null) + 1; bool first6 = true;
                var nets = Nets(d, shown);
                for (int k = 0; k < nets.Count; k++)
                {
                    int a = nets[k].Item2, b = nets[k].Item3; bool named6 = nets[k].Item1 != "";
                    z = add(6, 3, first6 ? L.T("Into your provider") : named6 ? L.T("Into another network") : L.T("Routers without names"), L.T("Each router repeats what yours did: it opens the frame, looks up the route, lowers the TTL and builds a new frame."), Net, Net);
                    z.Label = "SYN"; z.HopA = a; z.HopB = b; z.T = HopTable(d, a, b, f); if (named6) z.Seen.Add("Network: " + nets[k].Item1); if (Enumerable.Range(a, b - a + 1).Any(i => d.Hops[i].Item1 != null && DestCheck.Kind(d.Hops[i].Item1) == "cgnat")) z.Seen.Add("Carrier-grade NAT: your provider swaps the address once more"); if (first6 && f.Isp != "" && !f.Vpn) z.Seen.Add("Your provider: " + f.Isp);
                    if (first6) z.Does.AddRange(new[] { "The MAC addresses change at every hop, the IP addresses don't", "A router that doesn't reply to the trace still passes packets on", "Each one reads its own routing table. Those tables can't be seen from here" }); else z.Does.Add(named6 ? "Two networks meet here. They tell each other which addresses they can reach (BGP)" : "They answer the trace, but have no name to tell whose they are");
                    ttl = StartTtl - (b + 1); z.Frame.Add(Eth("*", "next router's MAC", "this router's MAC", ipv)); z.Frame.Add(f.Vpn ? Ip("|TTL|", "the tunnel's address", dst, ttl, "TCP") : Ip("|TTL|", outFrom, dst, ttl, proto)); first6 = false;
                }
                if (first6)
                {
                    z = add(6, 3, L.T("From router to router"), L.T("Each router repeats what yours did: it opens the frame, looks up the route, lowers the TTL and builds a new frame."), Net, Net); z.Label = "SYN"; if (shown > 0 && hops.Count >= shown) { z.HopA = 0; z.HopB = shown - 1; z.T = HopTable(d, 0, shown - 1, f); }
                    z.Seen.Add(six ? "An IPv6 way isn't traced in this check" : "No router on the way answered the trace"); z.Does.AddRange(new[] { "The MAC addresses change at every hop, the IP addresses don't", "Providers tell each other which networks they can reach (BGP)" });
                }
                z = add(6, 3, f.Vpn ? L.T("The VPN server unpacks it") : L.T("The last router"), f.Vpn ? L.T("It decrypts your packet and sends it on from its own address, so the site sees the VPN server's address.") : L.T("The server's network is connected to this router. It asks for the server's MAC, as your PC did for the router's."), Net, Server); z.Label = "SYN";
                z.Does.AddRange(new[] { "The routing table says: directly connected", "ARP table, or an ARP request, for the server's MAC", "Large sites often have a load balancer here that picks one of many servers" }); z.Frame.Add(Eth("*", "server's MAC", "last router's MAC", ipv)); z.Frame.Add(Ip("|TTL|", f.Vpn ? "the VPN server" : outFrom, dst, end > 0 && !f.Vpn ? StartTtl - end : -1, "TCP")); z.Frame.Add(Lay("TCP", "", "From port", !nat ? my : "may have changed", "To port", port, "Says", "SYN"));
            }

            // ---- the server
            string opens = port == "443" || port == "80" ? "a web server" : "the program that listens there";
            z = add(7, 4, L.T("The server opens it"), open ? L.T("The server makes the same checks, then passes the contents up to the program that listens on the port.") : L.T("If the packet got this far, the server makes the same checks. This PC only knows that no connection followed."), Server, Server);
            z.Does.AddRange(new[] { "Check the FCS", "The MAC is its own: take the packet out of the frame", "The IP is its own: read the protocol field. 6 means TCP", "TCP looks at the port: " + port + " belongs to " + opens }); if (open) z.Seen.Add("Port " + port + " is open");
            if (!open)
            {
                z = add(7, 4, L.T("No connection"), d.Val[3] == "refused" ? L.T("A refusal came back. Nothing listens on this port, or a firewall turned it down.") : L.T("No answer came back. A firewall may have dropped the packet, and this PC can't tell where."), Server, PC);
                z.Lv = 2; z.Label = d.Val[3] == "refused" ? "RST" : "no answer"; z.Seen.Add("Port " + port + ": " + d.Val[3]); return res;
            }
            z = add(7, 4, L.T("The answer comes back"), near ? L.T("Sender and destination swap places, and the answer comes straight to your PC.") : !nat ? L.T("Sender and destination swap places. The way back can be a different one.") : L.T("Sender and destination swap places. Your router finds the line in its NAT table and puts your address back."), Server, PC);
            z.Label = "SYN-ACK"; z.Lv = d.Lv[3]; z.Seen.Add("There and back: " + Ms(d.TcpMs)); double pingAt = d.Hops == null ? double.NaN : d.Hops.Where(h => h.Item1 == dst).Select(h => h.Item2).DefaultIfEmpty(double.NaN).First();
            if (!double.IsNaN(pingAt) && pingAt > 6 && d.TcpMs < pingAt / 3) z.Seen.Add("A ping to the server takes " + Ms(pingAt) + ", so something closer answered: a filter on this PC, or a proxy");
            z.Does.AddRange(near ? new[] { "SYN-ACK: yes, and may I connect back?" } : new[] { "SYN-ACK: yes, and may I connect back?", "The way back can go through other routers", !nat ? "The firewall sees an answer to your question and lets it in" : "NAT table: this port belongs to your PC", "The router knows your MAC from its own ARP table" });
            z.Frame.Add(Eth("*", me, near ? first : gwMac, ipv)); z.Frame.Add(f.Vpn ? Ip("*", "the VPN server", Or(f.Ip, "this PC"), -1, proto) : Ip("*", dst, Or(f.Ip, "this PC"), -1, "TCP")); z.Frame.Add(f.Vpn ? Lay("Inside", "", "Encrypted", "the answer from " + dst) : Lay("TCP", "*", "From port", port, "To port", my, "Says", "SYN-ACK"));
            z = add(7, 4, L.T("Connected"), L.T("Your PC confirms. After three packets, both sides know they can hear each other."), PC, Server); z.Label = "ACK"; z.Lv = 0; z.Does.AddRange(new[] { "ACK: I got your answer", "Every packet from now on makes the same journey, both ways" });

            // ---- the lock and the page
            if (d.Val[4] != "not TLS" && d.Lv[4] >= 0 && d.Val[4] != "skipped")
            {
                bool bad = d.Lv[4] == 2; var certs = d.Certs; bool some = certs != null && certs.Count > 0; string fail = d.CertWhy != "" ? d.CertWhy : d.Val[4];
                z = add(8, 6, L.T("Say hello (TLS)"), bad && !some ? L.T("The secure lock failed, so nothing private was sent. The journey ends here.") : L.T("Your PC and the server agree on how to encrypt, before anything private is sent."), PC, Server); z.Label = "Client hello"; z.Lv = bad && !some ? 2 : 0;
                if (d.Sni != "") z.Seen.Add("Name sent to the server (SNI): " + d.Sni); z.Seen.Add("Offered: " + (DestCheck.Tls13Client() ? "TLS 1.3 and TLS 1.2" : "TLS 1.2")); if (d.TlsProto != "" && d.TlsProto != "-") z.Seen.Add("Picked: " + d.TlsProto); if (bad && !some) z.Seen.Add("TLS: " + fail);
                if (d.Suite != null) { z.T = new Table { Name = "The cipher they picked, in parts", Head = new[] { "Part", "Picked" } }; foreach (var q in d.Suite) if (q[1] != "-") z.T.Rows.Add(new[] { q[0], q[1] }); if (z.T.Rows.Count == 0) z.T = null; }
                z.Does.AddRange(new[] { "Client hello: the site's name, the versions and ciphers your PC knows, and a random number", "Server hello: the version and cipher it picked, and its own random number", "The site's name in the client hello is usually readable on the way" }); if (bad && !some) return res;
                z = add(8, 6, L.T("Check the certificate"), bad ? L.T("Windows refused the certificate, so nothing private was sent. The journey ends here.") : L.T("The certificate says who the server is. Windows follows the signatures up to a root it already trusts."), Server, PC); z.Label = "Certificate"; z.Lv = d.Lv[4]; z.Mine = true;
                if (some)
                {
                    var q = certs[0]; z.Seen.Add("Issued to: " + q.Name); if (q.Names.Count > 0) z.Seen.Add("Good for: " + string.Join(", ", q.Names.Take(4)) + (q.Names.Count > 4 ? " and " + (q.Names.Count - 4) + " more" : "")); z.Seen.Add("Issued by: " + q.By);
                    z.Seen.Add("Valid: " + q.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " to " + q.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); z.Seen.Add("Public key: " + q.Key); z.Seen.Add("Signature: " + q.Sig); z.Seen.Add("Serial number: " + q.Serial); z.Seen.Add("SHA-256 fingerprint: " + q.Print.Substring(0, 23) + "..."); z.T = CertTable(certs);
                }
                else if (d.TlsIssuer != "") z.Seen.Add("Issued by: " + d.TlsIssuer);
                if (bad) z.Seen.Add("Windows says: " + fail); if (d.Inspected != "") z.Seen.Add("Opened and locked again on the way by " + d.Inspected);
                z.Does.AddRange(new[] { "Name: does the certificate cover the name you typed?", "Dates: is today between the two?", "Signature: does the key of the one above confirm it?", "Root: is the last one in Windows' own list?", "The server signs part of this hello with its private key, which proves the certificate is its own", d.TlsProto == "TLS 1.3" ? "In TLS 1.3 the certificate itself travels encrypted" : "In TLS 1.2 the certificate can be read on the way" }); if (bad) return res;
                if (d.TlsProto == "-") { z.Seen.Add("You gave an address, and a certificate covers names. The check stopped here and sent nothing"); return res; }   /* by address: read, but never signed in to */
                string ka = d.Suite == null ? "" : d.Suite[0][1], enc = d.Suite == null ? "" : d.Suite[2][1]; z = add(8, 6, L.T("Make keys, lock it"), L.T("Both sides work out the same secret without sending it. From here on, everything is encrypted."), PC, Server); z.Label = "Finished"; z.Lv = 0;
                if (enc != "" && enc != "-") z.Seen.Add("Encrypted with: " + enc); if (!double.IsNaN(d.TlsMs)) z.Seen.Add("Hello to finished: " + Ms(d.TlsMs));
                z.Does.AddRange(ka == "RSA" ? new[] { "Your PC makes a secret, encrypts it with the server's public key and sends it", "Only the server's private key can open it" } : new[] { "Each side makes a private number and sends only the public half of it", "Your private half and their public half give the same secret on both sides", "A new one is made for every connection, so a key stolen later can't open this one" });
                z.Does.Add("Finished: each side proves it saw the same hello, so nobody changed it on the way"); z.Does.Add("Every record after this starts with 5 readable bytes: type, version and length. The rest is encrypted");
            }
            if (!double.IsNaN(d.TtfbMs))
            {
                z = add(8, 7, L.T("Ask for the page"), L.T("Your PC sends its request. A page can take many packets, and each one makes this same trip."), PC, Server); z.Label = "HTTP"; z.Lv = d.Lv[5] < 0 ? 3 : d.Lv[5]; z.Seen.Add("Answer: " + d.Val[5]);
                if (d.Asked != "")
                {
                    z.T = new Table { Name = d.TlsProto != "" ? "The request and the answer, before encryption" : "The request and the answer, as sent", Head = new[] { "", "Line" } };
                    foreach (var q in d.Asked.Split('\n').Select(q => q.Trim()).Where(q => q != "")) z.T.Rows.Add(new[] { "Sent", q });
                    foreach (var q in d.Head.Split('\n').Select(q => q.Trim()).TakeWhile(q => q != "").Where(q => q.IndexOf("cookie", StringComparison.OrdinalIgnoreCase) < 0).Take(7)) z.T.Rows.Add(new[] { "Got", Draw.Trunc(q, 90) });
                    z.Calc.Add("First bytes sent: 48 45 41 44, which spell HEAD");
                }
                z.Does.AddRange(new[] { d.Asked.StartsWith("GET", StringComparison.Ordinal) ? "GET /: this server refused the short question, so the check asked for the page as a browser does, and read only the top" : "HEAD /: this check asks for the page's header only. A browser asks for the whole page", "Routers on the way see the addresses and the sizes" + (d.TlsProto != "" ? ", not the page" : ", and the page too: it isn't encrypted"), "TCP sends anything that gets lost again" });

                // ---- and back: how the answer is made, finds its way home, and becomes something you can see
                bool web = d.TlsProto != ""; string back = Or(f.Ip, "this PC"), srvMac = near ? first : gwMac; Func<Layer> data = () => f.Vpn ? Lay("Inside", "", "Encrypted", "the answer from " + dst) : Lay("TCP", "", "From port", port, "To port", my, "Carries", web ? "encrypted page data" : "page data");
                z = add(9, 7, L.T("Server builds the answer"), L.T("The program finds or makes the page. Then the same layers go on again, this time on the server's side."), Server, Server); z.Label = "Data";
                if (d.Mss > 0) z.Seen.Add("Biggest piece (MSS): " + d.Mss.ToString("N0", CultureInfo.CurrentCulture) + " bytes"); if (d.Mss > 0) z.Calc.Add("A 1 MB page would take: about " + Math.Ceiling(1000000.0 / d.Mss).ToString("N0", CultureInfo.CurrentCulture) + " packets"); if (!double.IsNaN(d.TtfbMs)) z.Seen.Add("Request to first byte: " + Ms(d.TtfbMs));
                z.Does.AddRange(new[] { "HTTP: a status (200 means OK), some headers, then the page", web ? "TLS: lock it with the key both sides made" : "No lock here: it goes out readable", "TCP: cut it into numbered pieces, so your PC can put them back in order", "IP: from the server's address to " + (near || !nat ? "yours" : "your router's public one") });
                if (!near)
                {
                    z = add(9, 3, L.T("The way back"), L.T("Every router looks up the sender's address this time, which is now the destination. The way back is often a different one."), Server, Router); z.Label = "Data";
                    if (d.BackTtl > 0) { int init = d.BackTtl <= 64 ? 64 : d.BackTtl <= 128 ? 128 : 255; z.Seen.Add("TTL of its ping reply: " + d.BackTtl); z.Calc.Add("Routers on the way back: about " + (init - d.BackTtl) + ", if it started at " + init); }
                    z.Does.AddRange(new[] { "The TTL starts fresh at the server and drops by one at each router", "A new frame for every stretch, as on the way out", "A piece that gets lost isn't missed by the routers. TCP notices, and the server sends it again" }); z.Frame.Add(Eth("*", "router's outside MAC", "provider's router", ipv)); z.Frame.Add(Ip("*", f.Vpn ? "the VPN server" : dst, !nat ? back : "public address", -1, proto)); z.Frame.Add(data());
                    z = add(9, !nat ? 3 : 4, L.T("Router knows who asked"), !nat ? L.T("The firewall remembers your question, so it lets the answer in. Anything nobody asked for is dropped.") : L.T("It finds the line it wrote in the NAT table, puts your address back and lowers the TTL. Anything nobody asked for is dropped."), Router, Air); z.Label = "Data";
                    if (nat) z.T = new Table { Name = "NAT table: the line from before", Head = new[] { "Outside", "Talks to", "Inside" }, Rows = { new[] { "public address", outTo + (f.Vpn ? "" : ":" + port), back + (f.Vpn ? "" : ":" + my) } }, Hit = 0 }; z.Does.AddRange(new[] { "Your MAC is in the router's ARP table, so there's no need to ask", "A new frame: from the router's MAC to yours" }); z.Frame.Add(Eth("*", me, srvMac, ipv)); z.Frame.Add(Ip("|To|TTL|", f.Vpn ? "the VPN server" : dst, back, -1, proto)); z.Frame.Add(data());
                }
                z = add(9, 1, f.Wifi ? L.T("Radio waves to bits") : L.T("Volts to bits"), f.Wifi ? L.T("Your PC's antennas pick up the wave. The radio works out which point each one was meant to be.") : L.T("The network card measures the voltage on the copper pairs and turns it back into bits."), Air, PC); z.Mine = true; z.Label = f.Wifi ? "Radio" : "Signal"; if (f.Wifi && f.Rate > 0) z.Seen.Add("Receiving speed: " + f.Rate + " Mbps"); if (f.Wifi && f.Rssi < 0) z.Seen.Add("Signal here: " + f.Rssi + " dBm");
                z.Does.AddRange(f.Wifi ? new[] { "Lock on to the preamble, to get the timing and the channel's echoes", "For every carrier, pick the nearest point and read its bits", "Repair wrong bits with the error-correction bits", "FCS right: send a receipt to the access point. Wrong: stay silent, and it sends again", "Take off the Wi-Fi encryption" } : new[] { "Lock on to the preamble, then wait for the start marker (SFD)", "Turn voltage levels into bits", "FCS wrong: drop the frame without a word" });
                z = add(9, 4, L.T("Your PC unpacks it"), L.T("The network card puts the packet in memory and tells Windows. Each layer checks its own header, takes it off and passes the rest up."), PC, PC);
                if (d.LocalPort > 0) z.Seen.Add("Port it came to: " + d.LocalPort + ", this check's own"); if (d.Window > 0) z.Seen.Add("Receive window: " + (d.Window / 1024).ToString("N0", CultureInfo.CurrentCulture) + " KB");
                z.Does.AddRange(new[] { "L2: my MAC? Take the packet out of the frame", "L3: my IP? The protocol field says 6, so give it to TCP", "L4: the port says which program it belongs to", "Put the pieces in order by their sequence numbers", "Send an ACK: got everything up to here, send more" }); if (f.Vpn) z.Does.Insert(2, "VPN: decrypt the outer packet first. Your real one is inside");
                z.Frame.Add(Eth("", me, srvMac, ipv)); z.Frame.Add(f.Vpn ? Ip("", "the VPN server", back, -1, proto) : Ip("", dst, back, -1, "TCP")); z.Frame.Add(data());
                if (web) { z = add(9, 6, L.T("Open the lock"), L.T("The same key that locked it opens it. If even one bit changed on the way, the check fails and the connection is closed."), PC, PC); if (d.Suite != null && d.Suite[2][1] != "-") z.Seen.Add("Opened with: " + d.Suite[2][1]); z.Does.AddRange(new[] { "Wait until the whole record is there. It can span several packets", "Check its seal, then decrypt it", "What comes out is plain HTTP" }); }
                z = add(9, 7, L.T("From text to a page"), L.T("The browser reads the page and builds it up. Most pages ask for more files, and each of those makes this whole journey too."), PC, PC);
                z.Seen.Add("This check asked for the header only, so it had no page to draw"); z.Does.AddRange(new[] { "Read the status and the headers, and unzip the page if it was compressed", "Read the HTML into a tree of headings, text and pictures", "Ask for styles, scripts, fonts and pictures, mostly over the same connection", "Work out where everything goes, and in which size" });
                z = add(9, 7, L.T("Page to your eyes"), L.T("The graphics chip paints the page into memory as pixels, and the screen shows them at its next refresh."), PC, PC); z.Lv = 0;
                if (f.Screen != "") { z.Seen.Add("Your screen: " + f.Screen); var sz = f.Screen.Split(' '); double sw, sh, hz; if (sz.Length >= 5 && double.TryParse(sz[0], out sw) && double.TryParse(sz[2], out sh) && double.TryParse(sz[4], out hz) && hz > 1) { z.Calc.Add("Points on it: " + (sw * sh / 1e6).ToString("0.0", CultureInfo.CurrentCulture) + " million, each of red, green and blue"); z.Calc.Add("A new picture every: " + (1000 / hz).ToString("0.0", CultureInfo.CurrentCulture) + " ms"); } }
                z.Does.AddRange(new[] { "The browser draws the page in layers", "The graphics chip puts the layers together", "Windows adds the other windows and sends the picture to the screen", "You click something, and it all starts again" });
            }
            return res;
        }
    }
}
