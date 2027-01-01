// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace AdeeboMeter
{
    // ================================================================== VPN and company proxy awareness
    // Recognises the common VPN and "zero trust" clients by their running programs and adapters, says whether everything goes
    // through the tunnel (full tunnel) or only company traffic (split), whether a proxy or PAC script is set - and measures the
    // tunnel as its own layer: how long it takes just to reach the far side of the VPN, against the whole trip to the internet.
    // Read-only: nothing is changed, and the only packets are a few pings (or timed connections) to the VPN's own DNS server.
    static class VpnAware
    {
        // program name (lower case, no .exe) -> product, kind
        static readonly Dictionary<string, string[]> Clients = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase) {
            { "pangps", new[] { "GlobalProtect (Palo Alto)", "VPN" } }, { "pangpa", new[] { "GlobalProtect (Palo Alto)", "VPN" } },
            { "vpnagent", new[] { "Cisco Secure Client (AnyConnect)", "VPN" } }, { "csc_ui", new[] { "Cisco Secure Client (AnyConnect)", "VPN" } }, { "vpnui", new[] { "Cisco Secure Client (AnyConnect)", "VPN" } },
            { "zsatunnel", new[] { "Zscaler Client Connector", "zero trust (cloud proxy)" } }, { "zsatray", new[] { "Zscaler Client Connector", "zero trust (cloud proxy)" } },
            { "stagentsvc", new[] { "Netskope Client", "zero trust (cloud proxy)" } }, { "stagentui", new[] { "Netskope Client", "zero trust (cloud proxy)" } },
            { "forticlient", new[] { "FortiClient (Fortinet)", "VPN" } }, { "fortitray", new[] { "FortiClient (Fortinet)", "VPN" } }, { "fortisslvpndaemon", new[] { "FortiClient (Fortinet)", "VPN" } },
            // bug-hunt L-287: more enterprise clients (a wrong name only means no product name - the tunnel is still found by its adapter)
            { "swgvc", new[] { "SonicWall Global VPN Client", "VPN" } }, { "neservice", new[] { "SonicWall NetExtender", "VPN" } },
            { "scvpn", new[] { "Sophos Connect", "VPN" } }, { "scgui", new[] { "Sophos Connect", "VPN" } },
            { "nsload", new[] { "Citrix Secure Access", "VPN" } }, { "nsepa", new[] { "Citrix Secure Access", "VPN" } },
            { "pulsesecureservice", new[] { "Ivanti Secure Access (Pulse)", "VPN" } }, { "pulse", new[] { "Ivanti Secure Access (Pulse)", "VPN" } },
            { "tracsrvwrapper", new[] { "Check Point VPN", "VPN" } }, { "trgui", new[] { "Check Point VPN", "VPN" } },
            { "warp-svc", new[] { "Cloudflare WARP / Zero Trust", "zero trust (cloud proxy)" } },
            { "tailscaled", new[] { "Tailscale", "mesh VPN" } }, { "zerotier-one_x64", new[] { "ZeroTier", "mesh VPN" } },
            { "wireguard", new[] { "WireGuard", "VPN" } }, { "openvpn", new[] { "OpenVPN", "VPN" } }, { "openvpn-gui", new[] { "OpenVPN", "VPN" } }, { "openvpnconnect", new[] { "OpenVPN Connect", "VPN" } },
            { "nordvpn", new[] { "NordVPN", "VPN (privacy)" } }, { "nordvpn-service", new[] { "NordVPN", "VPN (privacy)" } }, { "protonvpn", new[] { "Proton VPN", "VPN (privacy)" } }, { "protonvpnservice", new[] { "Proton VPN", "VPN (privacy)" } },
            { "expressvpn", new[] { "ExpressVPN", "VPN (privacy)" } }, { "expressvpnservice", new[] { "ExpressVPN", "VPN (privacy)" } }, { "surfshark", new[] { "Surfshark", "VPN (privacy)" } },
            { "azurevpn", new[] { "Azure VPN Client", "VPN" } }, { "f5fpclientw", new[] { "F5 BIG-IP Edge Client", "VPN" } } };
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }

        public sealed class Info { public List<string> Products = new List<string>(); public string Kind = "", Adapter = "", Proxy = "", Pac = ""; public bool RoutesUnread; public bool AdapterUp, FullTunnel, Zero, AutoDetect, Unread, FarIsDns; public IPAddress FarSide; }
        public static Info Detect()
        {
            var i = new Info();
            var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) { try { if (Clients.ContainsKey(p.ProcessName) && !Native.InstalledPlace(p.Id)) continue;   /* T65-1: a same-named file in Downloads isn't the company client */ running.Add(p.ProcessName); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } finally   /* carry-over: one protected process can't stop the VPN check */ { p.Dispose(); } }
            foreach (var kv in Clients) if (running.Contains(kv.Key) && !i.Products.Contains(kv.Value[0])) { i.Products.Add(kv.Value[0]); if (i.Kind == "" || kv.Value[1].StartsWith("zero", StringComparison.Ordinal)) i.Kind = kv.Value[1]; }
            i.Zero = i.Kind.StartsWith("zero", StringComparison.Ordinal);
            foreach (var n in AdeeboMeter.Nics.All())
            {
                if (n.OperationalStatus != OperationalStatus.Up || !Monitor.IsVpn(n)) continue;
                var ip = n.GetIPProperties(); bool had = i.AdapterUp, full = ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                // WireGuard and OpenVPN full tunnels often have no adapter gateway: a default route (0/0, or 0/1 + 128/1) through it says it
                if (!full)
                    try
                    {
                        var v4 = ip.GetIPv4Properties(); int idx = v4 != null ? v4.Index : -1;
                        var rt = Routes.Read(); if (rt.Count == 0) i.RoutesUnread = true;   /* 19 Dec (T132-1): an empty route table is a failed read - the tunnel's reach is then unknown */
                        if (idx >= 0) full = rt.Any(r => r.IfIndex == idx && (r.Prefix == 0 || (r.Prefix == 1 && (r.Dest == 0 || r.Dest == 0x80000000u))));
                    }
                    catch (NetworkInformationException) { }
                if (had && !full) continue;   /* two VPNs up: the one that carries everything is the one to tell about (1 Jan 2027: the first one listed won) */
                i.AdapterUp = true; i.Adapter = n.Description; i.FullTunnel = full; i.FarIsDns = ip.DnsAddresses.Any(d => d.AddressFamily == AddressFamily.InterNetwork);   /* 19 Dec (T12-7): the row names what it timed */
                i.FarSide = ip.DnsAddresses.FirstOrDefault(d => d.AddressFamily == AddressFamily.InterNetwork) ?? ip.GatewayAddresses.Select(g => g.Address).FirstOrDefault(g => g.AddressFamily == AddressFamily.InterNetwork && !g.Equals(IPAddress.Any));
                if (full) break;
            }
            try
            {
                var px = ProxyReg.Get();   /* T150-3: the effective setting (per-machine when policy says so) */
                if (px.On) i.Proxy = px.Server;
                i.Pac = px.Pac;
                i.AutoDetect = px.AutoDetect;   /* hunt 19 T12-2: WPAD finds a proxy by itself */
            }
            catch (Exception e) { if (!(e is System.Security.SecurityException || e is System.IO.IOException || e is UnauthorizedAccessException)) throw; i.Unread = true; }   /* bug-hunt L-286: an unreadable key is "couldn't read", never the end of the check */
            return i;
        }
        static double Ms(IPAddress ip)
        {
            var r = Icmp.Echo(ip, 32, 64, false, 1500, false); if (r.Status == Icmp.Ok && r.Rtt >= 0) return Math.Max(0.5, r.Rtt);
            double t = GamePing.TcpMs(ip, 53, 1500); return t;   /* DNS servers usually answer TCP 53 when they ignore ping */
        }
        public static double Median(IPAddress ip, int n, Func<bool> stop) { var l = new List<double>(); for (int k = 0; k < n && !stop(); k++) { double v = Ms(ip); if (!double.IsNaN(v)) l.Add(v); System.Threading.Thread.Sleep(200); } return l.Count == 0 ? double.NaN : l.OrderBy(x => x).ElementAt(l.Count / 2); }

        public static List<string[]> Run(Monitor m, Toolkit.Run run)
        {
            var rows = new List<string[]>(); run.Status = L.T("Looking for VPN and zero-trust clients...");
            var i = Detect();
            bool any = i.Products.Count > 0 || i.AdapterUp || i.Proxy != "" || i.Pac != "";
            // hunt 19 T12-2: "straight to the internet" only when the proxy settings were read and Windows' own route says so; a
            // proxy found by auto-detect, or settings that couldn't be read, are said instead of a green "none"
            bool defaultViaVpnLike = false; try { var best = Routes.Read().Where(r => r.Prefix == 0).OrderBy(r => r.Metric).FirstOrDefault(); defaultViaVpnLike = best != null && best.Vpn; } catch (Exception e1) { if (e1 is OutOfMemoryException) throw; }
            if (!any && (i.Unread || i.AutoDetect || defaultViaVpnLike)) { rows.Add(R(3, "VPN or company proxy", i.Unread ? "none found - the proxy settings couldn't be read" : i.AutoDetect ? "none set - but proxy auto-detect is on, so a proxy may be found on this network" : "none recognised - but the default route goes through a tunnel adapter", "", "w")); return rows; }
            if (!any) { rows.Add(R(0, "VPN or company proxy", "none - this PC goes straight to the internet", "", "w")); return rows; }
            if (i.Products.Count > 0) rows.Add(R(3, "Client running", string.Join(", ", i.Products) + " · " + i.Kind, i.Zero ? "Zero-trust clients send your traffic through the company's cloud security service - every site goes the long way round, by design." : "", "w"));
            rows.Add(R(3, "Tunnel adapter", i.AdapterUp ? i.Adapter : "none up" + (i.Zero ? " (normal for zero-trust clients - they capture traffic without a classic tunnel)" : " - the VPN isn't connected right now"), "", "w"));
            if (i.AdapterUp && !i.FullTunnel && i.RoutesUnread) rows.Add(R(3, "What goes through it", "couldn't tell - the route table couldn't be read", "", "u"));   /* T132-1 */
            else if (i.AdapterUp) rows.Add(R(3, "What goes through it", i.FullTunnel ? "everything (full tunnel)" : "only some addresses (split tunnel)", i.FullTunnel ? "Your internet goes to the VPN's server first and out from there - YouTube and games included. That adds distance to everything." : "Internet sites go direct; only the VPN's own addresses use the tunnel.", "w"));
            if (i.Proxy != "") rows.Add(R(3, "Proxy", i.Proxy, "Web traffic goes to this proxy first.", "w"));
            if (i.Pac != "") rows.Add(R(3, "PAC script", i.Pac, "A script picks a proxy per site.", "w"));
            // the tunnel as its own layer
            double net = m.NetPing.Avg(6), gw = m.GwPing.Avg(6);
            if (i.AdapterUp && i.FarSide != null)
            {
                run.Status = string.Format(L.T("Timing the tunnel (to {0})..."), i.FarSide);
                /* 19 Dec (T12-7): a median of the few that answered isn't the tunnel's time - under half answering is said, not timed */
                int asked = 0, got = 0; var farL = new List<double>();
                for (int k2 = 0; k2 < 7 && !run.Stop; k2++) { asked++; double v = Ms(i.FarSide); if (!double.IsNaN(v)) { got++; farL.Add(v); } System.Threading.Thread.Sleep(200); }
                farL.Sort(); double far = got * 2 > asked && got > 0 ? Ring.Middle(farL.ToArray()) : double.NaN;   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
                string farName = i.FarIsDns ? "the VPN's DNS server" : "the VPN's gateway";
                rows.Add(R(3, "-", "", "", "m"));
                rows.Add(R(double.IsNaN(gw) ? 3 : gw > 20 ? 1 : 0, "Your router", double.IsNaN(gw) ? "-" : Math.Round(gw) + " ms", "", "m"));
                rows.Add(R(double.IsNaN(far) ? 3 : far > 80 ? 2 : far > 40 ? 1 : 0, "The VPN's far side", double.IsNaN(far) ? (got > 0 ? "only " + got + " of " + asked + " answered (" + i.FarSide + ", " + farName + ")" : "no answer from " + i.FarSide) : Math.Round(far) + " ms (" + i.FarSide + ", " + farName + ")" + (got < asked ? " · " + (asked - got) + " of " + asked + " lost" : ""), "", "m"));
                rows.Add(R(double.IsNaN(net) ? 3 : net > 150 ? 2 : net > 80 ? 1 : 0, "The whole trip to the internet",   /* T12-7: graded like the rest, never green at any time */ double.IsNaN(net) ? "-" : Math.Round(net) + " ms", "", "m"));
                string verdict = Verdict(gw, far, net, i.FullTunnel);
                if (verdict != "") rows.Add(R(verdict.StartsWith("Your VPN", StringComparison.Ordinal) || verdict.StartsWith("The tunnel adds", StringComparison.Ordinal) ? 1 : 0, "What it means", verdict, "", "i"));
            }
            else if (i.Zero) rows.Add(R(3, "What it means", "With a zero-trust client the extra time is inside the service - compare the same site with the client paused (if your company allows it) using Before / after.", "", "i"));
            return rows;
        }
        // where the time goes: router → tunnel → internet
        public static string Verdict(double gw, double far, double net, bool full)
        {
            if (double.IsNaN(far) || double.IsNaN(gw)) return "";   /* bug-hunt L-268: without the router's time the LAN can't be taken out - say nothing rather than blame the tunnel */
            double tunnel = Math.Max(0, far - gw);
            if (tunnel >= 40 && (double.IsNaN(net) || tunnel >= net * 0.5)) return "Your VPN is the slow part: " + Math.Round(tunnel) + " ms just to reach its far side" + (full ? " - and with a full tunnel every site pays it. Try a nearer VPN server if your client offers a choice, or a split tunnel for internet sites." : ". Only the VPN's own addresses pay it; your other sites go direct. Try a nearer VPN server if your client offers a choice.");
            if (tunnel < 20) return "The tunnel itself is quick (" + Math.Round(tunnel) + " ms) - " + (full ? "if things are slow, the delay is past the VPN, at its internet exit or the site." : "and only the VPN's own addresses use it. If other sites are slow, it isn't the VPN.");
            return "The tunnel adds about " + Math.Round(tunnel) + " ms - noticeable on calls" + (full && !double.IsNaN(net) && net > 0 && tunnel >= net * 0.5 ? ", and most of the " + Math.Round(net) + " ms to the internet. A nearer VPN server would help." : ", not the main problem.");
        }
    }
}
