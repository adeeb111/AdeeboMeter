// AdeeboMeter for Linux - the tool "journey": one packet to a website, step by step, as far as this device can really see it. Each step is read from Linux or
// measured once; what happens out of sight is named as that and never filled in. The window's own journey (src/Checks/PacketWalk.cs) tells the whole story, this the facts.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    static partial class NetTools
    {
        static readonly string[] unseen = { "inside the router: its own table, and the address it puts in place of this device's (NAT)", "the provider's routers on the way (trace lists those that answer)", "what the server does with the question, and the way back" };
        // a way out of Linux's own table: the longest match, then the lowest metric. null = there is none (or it is IPv6, whose table isn't read here)
        internal static Tuple<string, string, int> Way(string table, uint to)
        {
            Tuple<string, string, int> best = null; int bits = -1, cost = int.MaxValue; foreach (var l in table.Split('\n').Skip(1))
            {
                var f = l.Split('\t'); uint d, g, m; int flags, metric; if (f.Length < 8 || !Hex(f[1], out d) || !Hex(f[2], out g) || !Hex(f[7], out m) || !int.TryParse(f[3], NumberStyles.HexNumber, C, out flags) || (flags & 1) == 0 || (flags & 0x200) != 0 || !int.TryParse(f[6], out metric) || (to & m) != d) continue;
                int n = System.Numerics.BitOperations.PopCount(m); if (n < bits || n == bits && metric >= cost) continue; bits = n; cost = metric; best = Tuple.Create(f[0].Trim(), g == 0 ? "" : D(g), n);
            }
            return best;
        }
        // the table has the first byte of an address lowest
        static bool Hex(string s, out uint v) { if (!uint.TryParse(s, NumberStyles.HexNumber, C, out v)) return false; v = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(v); return true; }
        internal static string MacOf(string arp, string ip) { foreach (var l in arp.Split('\n').Skip(1)) { var f = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (f.Length >= 6 && f[0] == ip && f[2] != "0x0" && f[3] != "00:00:00:00:00:00") return f[3]; } return ""; }
        static void Journey(string[] q, Sheet s, CancellationToken stop)
        {
            string w = q[0]; if (w.IndexOf("://", StringComparison.Ordinal) < 0) w = "https://" + w; Uri u; if (!Uri.TryCreate(w, UriKind.Absolute, out u) || u.Scheme != "http" && u.Scheme != "https" || u.UserInfo != "" || u.Host == "") { s.Row(1, "Website", "an address like example.com"); return; }
            var steps = new List<object>(); s.Numbers["steps"] = steps; s.Numbers["not_seen"] = unseen.Select(x => (object)x).ToList(); string host = u.DnsSafeHost;
            Action<int, string, string, string, double> step = (lv, layer, name, value, ms) => { s.Row(lv, name, value + (double.IsNaN(ms) ? "" : (value == "" ? "" : ", ") + F(ms))); steps.Add(new Dictionary<string, object> { { "step", (double)(steps.Count + 1) }, { "layer", layer }, { "title", name }, { "value", Clean(value) }, { "level", (double)lv }, { "took_ms", double.IsNaN(ms) ? null : (object)Math.Round(ms, 1) } }); };
            const double no = double.NaN; s.Row(-1, "On this device", ""); IPAddress a; var t = Stopwatch.StartNew(); string found = "";
            if (!IPAddress.TryParse(host, out a))
            {
                string why = ""; try { var g = Dns.GetHostAddressesAsync(host); if (!g.Wait(6000, stop)) why = "no answer in 6 s"; else { a = g.Result.OrderBy(z => z.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault(); if (a == null) why = "it has no address"; } } catch (AggregateException e) { why = "not found: " + e.InnerException.Message; }
                if (a == null) { step(2, "L7 Application", "Name to address", host + ": " + why, no); s.Short = "The journey ends at the name: " + host + ", " + why + "."; return; } found = host + " is " + a + ", asked " + (Servers().FirstOrDefault() ?? "the system's own server"); double took = t.Elapsed.TotalMilliseconds; step(took > 300 ? 1 : 0, "L7 Application", "Name to address", found, took);
            }
            // which of its own addresses this device uses for it: Linux decides that without sending anything
            IPAddress me = null; try { using (var k = new Socket(a.AddressFamily, SocketType.Dgram, ProtocolType.Udp)) { k.Connect(a, u.Port); me = ((IPEndPoint)k.LocalEndPoint).Address; } } catch (SocketException) { }
            if (me == null || me.Equals(IPAddress.Any) || me.Equals(IPAddress.IPv6Any)) { step(2, "L3 Network", "Own address", "this device has no way to " + a + ": nothing was sent", no); s.Short = "The journey can't start: this device has no way to " + a + "."; return; }
            if (me.Equals(a)) { step(0, "L3 Network", "Own address", a + " is this device itself: the packet never leaves it", no); s.Short = u.Host + " is this device itself: the packet never leaves it."; return; }
            NetworkInterface nic = null; UnicastIPAddressInformation mine = null; foreach (var n in NetworkInterface.GetAllNetworkInterfaces()) try { var x = n.GetIPProperties().UnicastAddresses.FirstOrDefault(z => z.Address.Equals(me)); if (x != null) { nic = n; mine = x; break; } } catch (NetworkInformationException) { }
            bool four = a.AddressFamily == AddressFamily.InterNetwork, wifi = nic != null && Directory.Exists("/sys/class/net/" + nic.Name + "/phy80211"); string card = nic == null ? "" : nic.Name; int bits = mine == null ? -1 : mine.PrefixLength; step(0, "L3 Network", "Own address", me + (bits > 0 ? "/" + N(bits) : "") + (card == "" ? "" : " on " + card), no);
            if (wifi) { var r = Wifi.Look(card); if (r != null && r.Pct >= 0) step(r.Pct < 25 ? 2 : r.Pct < 40 ? 1 : 0, "L1 Physical", "Wi-Fi", N(r.Pct) + "% signal" + (r.Mhz > 0 ? ", " + Wifi.Band(r.Mhz) + " GHz, channel " + N(Wifi.Channel(r.Mhz)) : "") + (double.IsNaN(r.Mbps) ? "" : ", " + r.Mbps.ToString("0", C) + " Mb/s"), no); } else if (nic != null && nic.Speed > 0 && nic.Speed < 1e12) step(3, "L1 Physical", "Link", (nic.Speed / 1e6).ToString("0", C) + " Mb/s", no);
            // near or far, the way, and the next box's MAC
            string next = "", via = card; bool near = false; if (four) { var way = Way(Sys.Read("/proc/net/route"), U(a)); if (way != null) { next = way.Item2; via = way.Item1; near = next == "" && way.Item3 > 0; } step(way == null ? 3 : 0, "L3 Network", "Which way", way == null ? "not in the table that can be read here" : (near ? "on the same network: straight to it" : next == "" ? "straight out on " + via + ", no router named" : way.Item3 == 0 ? "another network: to the router " + next + ", the default way" : "a route of its own: to " + next) + (via != card && via != "" ? ", through " + via : ""), no); if (near) next = a.ToString(); }
            else { var g = nic == null ? null : nic.GetIPProperties().GatewayAddresses.Select(z => z.Address).FirstOrDefault(z => z.AddressFamily == a.AddressFamily); next = g == null ? "" : g.ToString(); step(3, "L3 Network", "Which way", next == "" ? "the IPv6 table isn't read here" : "the default router is " + next, no); }
            if (next != "") { IPAddress hop; double ms = IPAddress.TryParse(next, out hop) ? Icmp.Ms(hop, 1500) : no; if (stop.IsCancellationRequested) return; string mac = four ? MacOf(Sys.Read("/proc/net/arp"), next) : ""; step(3, "L2 Data link", near ? "Its MAC" : "The router's MAC", mac != "" ? mac + " (ARP table)" : four ? "no entry in the ARP table" : "not read here for IPv6", no); step(double.IsNaN(ms) ? 3 : ms > 50 ? 1 : 0, "L3 Network", near ? "It answers" : "The router answers", double.IsNaN(ms) ? "not to a ping: many don't, that alone is no fault" : "", ms); }
            // out of the house: what can be measured from here
            s.Row(-1, "Out there", ""); string end = u.Host + (u.IsDefaultPort ? "" : ":" + N(u.Port)), bad = ""; using (var c = new TcpClient(a.AddressFamily))
            {
                t.Restart(); try { if (!c.ConnectAsync(a, u.Port).Wait(6000, stop)) bad = "no answer in 6 s"; } catch (AggregateException e) { var x = e.InnerException as SocketException; bad = x != null && x.SocketErrorCode == SocketError.ConnectionRefused ? "refused: it is there, but nothing listens on this port" : e.InnerException.Message; }
                if (bad != "") { step(2, "L4 Transport", "Connect", "port " + N(u.Port) + ": " + bad, no); s.Short = "The packet leaves this device, but " + end + " doesn't let it in: " + bad + "."; return; } double tcp = t.Elapsed.TotalMilliseconds; step(tcp > 300 ? 1 : 0, "L4 Transport", "Connect", "from port " + N(((IPEndPoint)c.Client.LocalEndPoint).Port) + " to port " + N(u.Port), tcp); s.Num("connect_ms", tcp);
                Stream io = c.GetStream(); SslStream ssl = null; try
                {
                    if (u.Scheme == "https")
                    {
                        string trust = ""; t.Restart(); ssl = new SslStream(io, false, (o, cert, chain, err) => { if (err != SslPolicyErrors.None) trust = (err & SslPolicyErrors.RemoteCertificateNameMismatch) != 0 ? "it is for another name" : chain != null && chain.ChainStatus.Any(z => (z.Status & X509ChainStatusFlags.NotTimeValid) != 0) ? "its time is over, or this device's clock is wrong" : "nobody this device trusts has signed it"; return true; });
                        try { if (!ssl.AuthenticateAsClientAsync(host).Wait(8000, stop)) bad = "no answer in 8 s"; } catch (AggregateException e) { bad = (e.InnerException.InnerException ?? e.InnerException).Message; } if (bad != "") { step(2, "L6 Presentation", "Encryption", bad, no); s.Short = end + " lets the packet in, but they can't agree on an encryption: " + bad + "."; return; } double tls = t.Elapsed.TotalMilliseconds; s.Num("tls_ms", tls); step(0, "L6 Presentation", "Encryption", ssl.SslProtocol.ToString().Replace("Tls1", "TLS 1.").Replace("Tls", "TLS 1.0"), tls);
                        using (var x = X509CertificateLoader.LoadCertificate(ssl.RemoteCertificate.GetRawCertData())) { double days = Math.Floor((x.NotAfter - DateTime.Now).TotalDays); s.Num("certificate_days", days, 0); step(trust != "" ? 2 : days < 14 ? 1 : 0, "L6 Presentation", "Certificate", "for " + x.GetNameInfo(X509NameType.SimpleName, false) + ", by " + x.GetNameInfo(X509NameType.SimpleName, true) + ", until " + x.NotAfter.ToString("yyyy-MM-dd", C) + (trust == "" ? "" : ". Not trusted: " + trust), no); }
                        if (trust != "") { s.Short = end + " is reached, but its certificate isn't trusted: " + trust + ". Nothing was asked."; return; } io = ssl;
                    }
                    // only the top of the answer, as a browser would ask for it
                    t.Restart(); var ask = Encoding.ASCII.GetBytes("HEAD / HTTP/1.1\r\nHost: " + u.IdnHost + (u.IsDefaultPort ? "" : ":" + N(u.Port)) + "\r\nUser-Agent: AdeeboMeter\r\nAccept: */*\r\nConnection: close\r\n\r\n"); var b = new byte[512]; int got = 0; double first = no;
                    try { if (!io.WriteAsync(ask, 0, ask.Length).Wait(5000, stop)) bad = "it took nothing for 5 s"; else while (got < b.Length && Array.IndexOf(b, (byte)'\n', 0, got) < 0) { var r = io.ReadAsync(b, got, b.Length - got); if (!r.Wait(10000, stop)) { bad = "no answer in 10 s"; break; } if (r.Result == 0) break; if (got == 0) first = t.Elapsed.TotalMilliseconds; got += r.Result; } } catch (AggregateException e) { bad = e.InnerException.Message; }
                    string line = Encoding.ASCII.GetString(b, 0, got).Split('\n')[0].Trim(); var p = line.Split(new[] { ' ' }, 3); int code; if (bad != "" || p.Length < 2 || !line.StartsWith("HTTP/", StringComparison.Ordinal) || !int.TryParse(p[1], NumberStyles.None, C, out code)) { step(1, "L7 Application", "First answer", bad != "" ? bad : got == 0 ? "it closed without a word" : "not a website's answer", no); s.Short = end + " is reached in " + F(tcp) + ", but it gave no page."; return; }
                    s.Num("code", code, 0); s.Num("answer_ms", first); step(code >= 500 ? 2 : code == 405 || code < 400 ? 0 : 1, "L7 Application", "First answer", N(code) + (p.Length > 2 && p[2] != "" ? " " + p[2] : ""), first); s.Short = "From " + (card == "" ? "this device" : card) + (near || next == "" ? "" : " through the router") + " to " + end + ": connected in " + F(tcp) + ", first answer after " + F(first) + " (" + N(code) + ").";
                }
                finally { if (ssl != null) ssl.Dispose(); }
            }
            s.Row(-1, "Not seen from here", ""); foreach (var x in unseen) s.Row(3, "", x);
        }
    }
}
