// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Investigate > Toolbox: every on-demand tool in one place - pick one on the left, fill in at most three boxes, Run.
    // Results are rows with where each fact came from; some tools add a chart (iperf, sustained ping) or a live table
    // (MTU per hop, MTR). Nothing runs until you press Run, and Stop always works.
    sealed partial class FullView
    {
        sealed class Tool { public string Id, Group, Title, Kind;   /* Kind: the tool's own group (CALC, LAB...) - Group becomes the question it sits under */ public string[] Inputs = Array.Empty<string>(); public Func<string[], Toolkit.Run, List<string[]>> Do; }
        Panel toolboxPage; DB tbList, tbCanvas, tbPageHead; FlowLayoutPanel tbBar; PillButton tbRun; readonly List<RoundBox> tbBoxes = new List<RoundBox>(); readonly RoundBox[] tbPool = new RoundBox[4]; CheckBox tbSweepOk; string tbIperfSrv = ""; readonly List<string> tbVisible = new List<string>(); readonly Dictionary<string, float> tbRowY = new Dictionary<string, float>();
        /* 19 Dec (T81-3): "same inputs" includes the secrets - a salted fingerprint (never the secret, salt new each run of the app) */
        static readonly byte[] secretSalt = Guid.NewGuid().ToByteArray();
        string SecretPrint(Tool t, string[] a)
        {
            var sec = new System.Text.StringBuilder();
            for (int i = 0; i < t.Inputs.Length && i < a.Length; i++) if (SecretInput(t.Inputs[i]) || (IsSnmp(t.Id) && i == 1)) sec.Append(a[i] ?? "").Append('\u0001');
            if (sec.Length == 0) return "";
            using (var h = new System.Security.Cryptography.HMACSHA256(secretSalt)) return "|#" + BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sec.ToString())), 0, 6).Replace("-", "");
        }
        bool tbInputsEdited;   /* T77-1: the boxes changed after the result shown */
        string tbSel = "mtu", tbRowsKey = ""; List<string[]> tbRows; Toolkit.Run tbRun0; volatile bool tbBusy; string tbTitle = ""; DateTime tbAt;
        List<PathTools.Hop> mtuHops; IPAddress mtuDst; volatile bool mtuBusy;

        List<Tool> tools;
        List<Tool> Tools2()
        {
            if (tools != null) return tools;
            Func<string, string, string, string, Func<string[], Toolkit.Run, List<string[]>>, Tool> T = (id, g, t, ins, f) => new Tool { Id = id, Group = g, Title = t, Inputs = ins == null ? Array.Empty<string>() : ins.Split('|'), Do = g == "CALC" ? (a, r) => Calc.Door(id, a, b => f(b, r)) : f };   /* inputs: "first|second|third" */
            toolsStatic = null;
            tools = new List<Tool> {
                T("mtu", "PATH", "MTU per hop", "Destination - e.g. cloudflare.com", null),
                T("udpmtu", "PATH", "MTU over UDP (QUIC / DNS)", "Target - a website (port 443) or a DNS server (port 53)|Port - 443 or 53", (a, r) => UdpMtu.Run(a[0], a[1], r)),
                T("mtr", "PATH", "MTR - loss per hop over time", "Destination|Minutes (1-60) - longer runs are a recording: a graph and a file you can keep", (a, r) => { var dst = Icmp.Resolve4(a[0]); if (dst == null) return Bad("couldn't find " + a[0]); int min; if (!int.TryParse(a[1], out min)) min = 1; min = Math.Max(1, Math.Min(60, min)); r.Status = L.T("Tracing..."); var start = DateTime.Now; mtrHops = PathTools.Trace(dst, 30, () => r.Stop); r.SeriesUnit = "ms"; var hops = mtrHops; PathTools.Mtr(dst, hops, min * 60, () => r.Stop, delegate { r.Status = L.T("Probing every hop once a second... (the graph is the far end)"); var last = hops.LastOrDefault(h => h.Ip != ""); if (last != null) lock (last.Hist) r.Add(last.Hist.Count > 0 ? last.Hist[last.Hist.Count - 1] : double.NaN); }); LabViews.Remember(a[0], hops); int mlv; string mv = PathTools.MtrVerdict(hops, out mlv); var res = new List<string[]> { new[] { mlv.ToString(CultureInfo.InvariantCulture), "Verdict", mv, "", "i" } }; res.AddRange(PathTools.Flags(hops)); string csv = PathTools.SaveCsv(hops, a[0], start); if (csv != null) res.Add(new[] { "3", "Recording", System.IO.Path.GetFileName(csv) + " - every hop, every second (opens in Excel)", "Kept in AdeeboMeter's folder; nothing is sent.", "m", "show:" + csv }); return res; }),
                T("ret", "PATH", "The way back (return path)", "Destination", (a, r) => Toolkit.ReturnPath(a[0], r)),
                T("asexplore", "PATH", "Explore a network (AS)", "Network (AS13335), address or website", (a, r) => { if (!Online.On) return OnlineOff(); r.Status = L.T("Looking up the network..."); return Online.Explore(a[0], () => r.Stop); }),
                T("owners", "PATH", "Who carries my traffic (BGP)", "Destination", (a, r) => { if (!Online.On) return OnlineOff(); var dst = Icmp.Resolve4(a[0]); if (dst == null) return Bad("couldn't find " + a[0]); r.Status = L.T("Tracing..."); var h = PathTools.Trace(dst, 30, () => r.Stop); r.Status = L.T("Looking up each network..."); return Online.PathOwners(h, a[0]); }),
                T("route", "PATH", "Which route does this take?", "Destination - e.g. 10.20.30.40 or a name", (a, r) => RoutingTools.RouteFor(Host(a[0]))),
                T("gateway", "PATH", "Your gateway and failover", null, (a, r) => RoutingTools.Gateway(M)),
                T("v6routers", "PATH", "IPv6 routers on this network", null, (a, r) => RoutingTools.Ipv6Routers()),
                T("rlisten", "PATH", "Routing protocols on my segment", "Seconds (10-120)", (a, r) => RoutingTools.Listen(M, a[0], r)),
                T("discover", "PATH", "Announcements (mDNS, SSDP, LLMNR, NetBIOS)", "Seconds (10-120)", (a, r) => RoutingTools.Listen(M, a[0], r, true)),
                T("ping6", "PATH", "IPv6 ping and trace", "Destination - e.g. www.google.com", (a, r) => SysTools.Ping6(a[0], r)),
                T("overlap", "PATH", "Overlapping networks (home vs VPN)", null, (a, r) => PathTools.Overlap()),
                T("ip46", "PATH", "IPv6 vs IPv4", "Site - e.g. www.google.com", (a, r) => PathTools.Ip46(Host(a[0]), () => r.Stop)),
                T("vpn", "WHY DOES IT FAIL?", "VPN and company proxy - is it the slow part?", null, (a, r) => VpnAware.Run(M, r)),
                T("proxy", "WHY DOES IT FAIL?", "Which proxy does this URL use?", "URL - e.g. https://outlook.office.com", (a, r) => WhyFails.Proxy(a[0])),
                T("hosts", "WHY DOES IT FAIL?", "Hosts file", "Name to look for (optional)", (a, r) => WhyFails.Hosts(Host(a[0]))),
                T("dnsrules", "WHY DOES IT FAIL?", "DNS hijack and VPN name rules", null, (a, r) => WhyFails.DnsRules()),
                T("port", "WHY DOES IT FAIL?", "Port test", "host:port - e.g. smtp.office365.com:587", (a, r) => WhyFails.Port(a[0])),
                T("teams", "WHY DOES IT FAIL?", "Teams UDP test (and NAT type)", null, (a, r) => WhyFails.TeamsUdp()),
                T("clock", "WHY DOES IT FAIL?", "Clock check", null, (a, r) => WhyFails.Clock(true)),
                T("iperf", "SPEED", "iperf3 to your server", "Your iperf3 server - e.g. 10.0.0.5|Direction - both, upload or download|Seconds (1-60)|Advanced (optional) - iperf3 options: -P 4 -u -b 50M -l -w -S -O -M", (a, r) => { var o = IperfOpts(a); return o == null ? Bad("Direction: type both, upload or download") : Toolkit.Iperf(a[0], o, r); }),
                T("bloat", "SPEED", "Latency under load (bufferbloat)", "Your iperf3 server - on the far side of the line|Ping target (optional) - the server itself, or e.g. 1.1.1.1", (a, r) => Toolkit.Loaded(a[0], a[1], r)),
                T("ping", "SPEED", "Sustained ping", "Target|How many (10-2000)|Every ms (20-5000)", (a, r) => Toolkit.Sustained(a[0], a[1], a[2], r)),
                T("dscp", "SPEED", "DSCP-marked ping", "Target|DSCP - EF, AF41, CS6 or 0-63|How many (2-200)", (a, r) => Toolkit.DscpPing(a[0], a[1], a[2], r)),
                T("tcpping", "SPEED", "TCP ping", "host:port - e.g. cloudflare.com:443|How many (1-500)", (a, r) => Protocols.TcpPing(a[0], a[1], r)),
                T("twamp", "SPEED", "TWAMP-light to a reflector", "Reflector - host or host:port (UDP 862)|Packets (10-1000)", (a, r) => Protocols.Twamp(a[0], a[1], r)),
                T("cloud", "SPEED", "Nearest cloud", null, (a, r) => Toolkit.Nearest(r)),
                T("dig", "DNS AND WEB", "dig - any DNS record", "Name - e.g. cloudflare.com or an IP|Type - A, AAAA, MX, TXT, NS, SRV, CAA, PTR, HTTPS, DS, DNSKEY, TLSA, SSHFP or TRACE|Server (optional) - 1.1.1.1 or https://cloudflare-dns.com/dns-query", (a, r) => Toolkit.Dig(a[0], a[1], a[2], M)),
                T("http", "DNS AND WEB", "HTTP and TLS inspector", "URL - e.g. cloudflare.com or https://203.0.113.5|Name to ask for (optional, SNI) - e.g. www.example.com", (a, r) => Toolkit.Http(a[0], a[1], r)),
                T("httptime", "DNS AND WEB", "HTTP timing, repeated", "URL - e.g. outlook.office.com|How many (1-50)", (a, r) => Protocols.HttpTiming(a[0], a[1], r)),
                T("doh", "DNS AND WEB", "Encrypted DNS (DoH / DoT)", null, (a, r) => Protocols.EncryptedDns()),
                T("ntp", "PROTOCOLS", "NTP - ask a time server", "Server - e.g. time.windows.com or pool.ntp.org", (a, r) => Protocols.Ntp(a[0])),
                T("mail", "PROTOCOLS", "Mail server (SMTP / IMAP / POP)", "host:port - 25 / 587 / 465 SMTP, 143 / 993 IMAP, 110 / 995 POP", (a, r) => Protocols.Mail(a[0], r)),
                T("ssh", "PROTOCOLS", "SSH banner", "host or host:port", (a, r) => Protocols.Ssh(a[0])),
                T("snmp", "SNMP", "SNMP - what is this device?", SnmpIn, (a, r) => SnmpTools.System(a[0], a[1])),
                T("snmpif", "SNMP", "SNMP - interfaces (status, errors)", SnmpIn, (a, r) => SnmpTools.Interfaces(a[0], a[1], r)),
                T("snmptraffic", "SNMP", "SNMP - traffic per port", SnmpIn, (a, r) => SnmpTools.Traffic(a[0], a[1], r)),
                T("snmpcpu", "SNMP", "SNMP - CPU and memory", SnmpIn, (a, r) => SnmpTools.CpuMem(a[0], a[1], r)),
                T("snmplldp", "SNMP", "SNMP - neighbours (LLDP)", SnmpIn, (a, r) => SnmpTools.Lldp(a[0], a[1], r)),
                T("snmpsens", "SNMP", "SNMP - sensors (temperature, optics)", SnmpIn, (a, r) => SnmpTools.Sensors(a[0], a[1], r)),
                T("snmpsnap", "SNMP", "SNMP - device snapshot (everything at once)", SnmpIn, (a, r) => SnmpTools.Snapshot(a[0], a[1], r)),
                T("snmpmac", "SNMP", "SNMP - find a MAC on a switch", SnmpIn + "|MAC or IP to find - empty lists the whole table", (a, r) => SnmpTools.FindMac(a[0], a[1], a[2], r)),
                T("snmpvlan", "SNMP", "SNMP - VLANs and their ports", SnmpIn, (a, r) => SnmpTools.Vlans(a[0], a[1], r)),
                T("snmppoe", "SNMP", "SNMP - PoE power per port", SnmpIn, (a, r) => SnmpTools.Poe(a[0], a[1], r)),
                T("snmplag", "SNMP", "SNMP - link aggregation (LACP)", SnmpIn, (a, r) => SnmpTools.Lag(a[0], a[1], r)),
                T("snmpprn", "SNMP", "SNMP - printer status and toner", SnmpIn, (a, r) => SnmpTools.Printer(a[0], a[1], r)),
                T("snmpups", "SNMP", "SNMP - UPS battery and runtime", SnmpIn, (a, r) => SnmpTools.Ups(a[0], a[1], r)),
                T("snmpwalk", "SNMP", "SNMP - walk any OID or name", SnmpIn + "|OID or MIB name - e.g. ifTable", (a, r) => SnmpTools.Walk(a[0], a[1], a[2], r)),
                T("mibs", "SNMP", "MIB folder and search", "Search your MIBs - e.g. temperature, optic, fan", (a, r) => SnmpTools.Search(a[0], r)),
                T("syslog", "PROTOCOLS", "Syslog - send a test message", "Collector - host or host:port (UDP 514)|Text (optional)|Level (optional) - e.g. local7.warning", (a, r) => { var gate = new List<string[]>(); return Lab.Allowed(M, a[3], gate) ? Protocols.Syslog(a[0], a[1], a[2]) : gate; }),
                T("icmpb", "LAB", "ICMP builder (size, DF, TTL)", "Target - IPv4 or IPv6|How many (1-1000)|Options - e.g. size 1472 df ttl 5 every 200 dscp ef compare", (a, r) => Lab.Icmp(M, a[0], a[1], a[2], a[3], r)),
                T("udpsend", "LAB", "UDP sender", "host:port - e.g. 10.0.0.5:5060|Payload - text, or hex:0a0b0c|How many (1-1000)", (a, r) => Lab.Udp(M, a[0], a[1], a[2], a[3], r)),
                T("tcpsend", "LAB", "TCP sender (send, see the reply)", "host:port - e.g. 10.0.0.5:8080|Payload - text with \\r\\n, or hex:0a0b0c", (a, r) => Lab.Tcp(M, a[0], a[1], a[3], r)),
                T("arpwho", "LAB", "ARP who-has", "IP on your network - e.g. 192.168.1.23", (a, r) => Lab.Arp(M, a[0], a[3])),
                T("dhcpopt", "LAB", "DHCP options from the server", null, (a, r) => Lab.DhcpOptions(M, a[3])),
                T("trap", "LAB", "SNMP test trap (send only)", "Trap receiver - host or host:port (UDP 162)|Community (default public)", (a, r) => Lab.Trap(M, a[0], a[1], a[3])),
                T("netflow", "LAB", "NetFlow test record", "Collector - host or host:port (UDP 2055)", (a, r) => Lab.Flow(M, a[0], a[3])),
                T("httpreq", "WEB", "HTTP request builder", "URL - e.g. https://example.com/api/health|Method - GET, HEAD, POST, PUT, PATCH, DELETE, OPTIONS|Headers (optional) - Name: value; Name: value|Body (optional)", (a, r) => Reach.Http(a[0], a[1], a[2], a[3], r)),
                T("stun", "WEB", "STUN - my public address and port", "STUN server - e.g. stun.example.com:3478", (a, r) => Reach.Stun(a[0])),
                T("nbname", "YOUR NETWORK", "Name of a device (NetBIOS, LLMNR, mDNS)", "IP - e.g. 192.168.1.23", (a, r) => Reach.NameOf(a[0])),
                T("phonevs", "REMOTE", "This PC vs my phone", null, (a, r) => PhoneAsk.Vs(M, r)),
                T("phonedown", "REMOTE", "Is it down - from this PC and my phone", "Website - e.g. netflix.com", (a, r) => PhoneAsk.Down(a[0], r)),
                T("phoneweek", "REMOTE", "My phone's week", null, (a, r) => PhoneAsk.Week(r)),
                // the phone's own tools, run on the phone from here (16 Nov, "vice versa") - only those that need no one at the phone
                T("phconn", "REMOTE", "On my phone: its connection", null, (a, r) => PhoneAsk.Run("phone", "", r)),
                T("phspeed", "REMOTE", "On my phone: speed test", null, (a, r) => PhoneAsk.Run("speed", "", r)),
                T("phregions", "REMOTE", "On my phone: how far is the internet?", null, (a, r) => PhoneAsk.Run("regions", "", r)),
                T("phwifisafe", "REMOTE", "On my phone: is its Wi-Fi safe?", null, (a, r) => PhoneAsk.Run("wifisafe", "", r)),
                T("phvpn", "REMOTE", "On my phone: VPN leak check", null, (a, r) => PhoneAsk.Run("vpnleak", "", r)),
                T("phstun", "REMOTE", "On my phone: calls, games and NAT", null, (a, r) => PhoneAsk.Run("stun", "", r)),
                T("phport", "REMOTE", "On my phone: is a port open at its address?", "Port - e.g. 25565", (a, r) => PhoneAsk.Run("portcheck", a[0], r)),
                T("phsite", "REMOTE", "On my phone: a website from outside", "Website - e.g. example.com", (a, r) => PhoneAsk.Run("site", a[0], r)),
                T("phspam", "REMOTE", "On my phone: is its address on a spam list?", null, (a, r) => PhoneAsk.Run("spamlist", "", r)),
                T("phdns", "REMOTE", "On my phone: DNS lookup", "Name - e.g. cloudflare.com|Type (optional) - A, AAAA, MX, TXT", (a, r) => PhoneAsk.Run("dns", a[0] + (a.Length > 1 && !string.IsNullOrWhiteSpace(a[1]) ? "|" + a[1].Trim() : ""), r)),
                T("phfastdns", "REMOTE", "On my phone: fastest DNS", null, (a, r) => PhoneAsk.Run("fastdns", "", r)),
                T("phemail", "REMOTE", "On my phone: email setup check", "Domain - e.g. gmail.com", (a, r) => PhoneAsk.Run("email", a[0], r)),
                T("phstatus", "REMOTE", "On my phone: is it down for everyone?", "Service - e.g. discord", (a, r) => PhoneAsk.Run("status", a[0], r)),
                T("phwho", "REMOTE", "On my phone: who carries its connection?", null, (a, r) => PhoneAsk.Run("who", "", r)),
                T("phrdap", "REMOTE", "On my phone: who owns a domain or IP?", "Domain or IP - e.g. example.com", (a, r) => PhoneAsk.Run("rdap", a[0], r)),
                T("phmac", "REMOTE", "On my phone: who made a device?", "MAC address - e.g. 3c:22:fb:12:34:56", (a, r) => PhoneAsk.Run("mac", a[0], r)),
                T("remote", "REMOTE", "SSH, SCP and remote commands", "Host - e.g. 10.0.0.1|User (optional)|Port (optional, 22)", (a, r) => Reach.Remote(a[0], a[1], a[2])),
                T("manyports", "WEB", "Many ports for one service", "Host - e.g. dc01 or mail.example.com|Service - web, mail, ad, sql, rdp, ssh, voip, print, smb, vpn, dns - or ports 80,443", (a, r) => MoreTools.ManyPorts(M, a[0], a[1], a[3], r)),
                T("allips", "WEB", "Every IP behind a name", "name:port - e.g. outlook.office.com:443", (a, r) => MoreTools.AllIps(a[0], r)),
                T("rdpcheck", "WEB", "Remote Desktop reachable?", "PC - host or host:port (3389)", (a, r) => MoreTools.Rdp(a[0])),
                T("ldapcheck", "WEB", "Active Directory / LDAP reachable?", "Domain controller or domain (empty = your domain)", (a, r) => MoreTools.Ldap(a[0])),
                T("dnscmp", "WEB", "DNS answer compare", "Name - e.g. outlook.office.com|Other DNS - e.g. 1.1.1.1 or a DoH address (default 1.1.1.1)", (a, r) => MoreTools.DnsCompare(M, a[0], a[1])),
                T("beforeafter", "WEB", "Before / after snapshot", "Name this moment - e.g. VPN off", (a, r) => MoreTools.Snapshot(M, a[0])),
                T("twopc", "WEB", "Compare two saved results (two PCs)", "First saved result (.txt)|Second saved result (.txt)", (a, r) => MoreTools.TwoPc(a[0], a[1])),
                T("srvchange", "WEB", "What changed on my server?", "Server - e.g. mail.example.com", (a, r) => Sectors.ServerChange(a[0], M, r)),
                T("board", "WEB", "Service board - my hosts and ports", "Hosts and ports - e.g. nas.local:445, mail.example.com:587 (empty = your pinned sites)|Keep watching every - minutes, e.g. 5 (empty = once, off = stop)", (a, r) => Sectors.Board(a[0], a[1], r)),
                T("uptime", "WEB", "Uptime report", "Days - 1 to 35 (empty = 7)", (a, r) => Sectors.Uptime(a[0])),
                T("certcal", "WEB", "Certificate calendar", "Sites - e.g. mail.example.com, vpn.example.com (empty = the ones you watch)", (a, r) => Sectors.CertCalendar(a[0], r)),
                T("mysites", "WEB", "My sites", null, (a, r) => MoreTools.MySites(r)),
                T("shares", "YOUR NETWORK", "Shared folders on a PC or NAS (SMB)", "Host - e.g. nas01 or 192.168.1.20", (a, r) => MoreTools.Shares(a[0])),
                T("svcfail", "WINDOWS", "Services that failed to start (7 days)", null, (a, r) => MoreTools.FailedServices()),
                T("speedtest", "SPEED", "Speed test", "Server - empty = your usual, auto, a city (vultr toronto), a file URL - or list / check", (a, r) => SpeedTest.Run(a[0], r)),
                T("gamecompare", "SPEED", "Side by side: Wi-Fi vs cable (a game)", "Game - e.g. valorant (empty = the one you play)|Name this run (Wi-Fi, Cable, Laptop) - or paste a run copied on another PC|Type clear to delete this game's saved runs", (a, r) => GameCompare.Run(M, a[0], a[1], a[2], r)),
                T("join", "ENG", "Why didn't this PC join the network?", null, (a, r) => EngPack.Join(M)),
                T("dot1x", "ENG", "802.1X failure decoder (timeline)", null, (a, r) => EngPack.Dot1x()),
                T("dhcpreplay", "ENG", "DHCP lease replay (from a capture)", "Capture file - path of a .pcap or .pcapng", (a, r) => Replay.DhcpReplay(a[0])),
                T("rareplay", "ENG", "IPv6 RA replay (from a capture)", "Capture file - path of a .pcap or .pcapng", (a, r) => Replay.RaReplay(a[0])),
                T("eapreplay", "ENG", "802.1X replay (from a capture)", "Capture file - path of a .pcap or .pcapng", (a, r) => Replay.EapReplay(a[0])),
                T("icmpexplain", "ENG", "ICMP error translator", "Capture file, or a type/code - e.g. 3/4, or v6 2/0", (a, r) => Replay.IcmpExplain(a[0])),
                T("certcmp", "ENG", "Certificate chain compare", "Site - e.g. outlook.office.com|Name this run - e.g. VPN off", (a, r) => EngPack.CertCompare(a[0], a[1])),
                T("radiuslab", "ENG", "RADIUS client lab (test account)", "Test account and server - e.g. labtest@10.0.0.5 or labtest@radius.lab:1812|Shared secret|Password - the test account's (never your own)", (a, r) => EngPack.RadiusLab(a[0], a[1], a[2], r)),
                T("smtppath", "ENG", "SMTP delivery path (MX, STARTTLS)", "Mail domain - e.g. example.com", (a, r) => EngPack.SmtpPath(M, a[0], r)),
                T("samplelab", "ENG", "Sample captures - good and broken", "Which sample - empty for the list", (a, r) => Replay.Lab(a[0])),
                T("tradetape", "SPEED", "Trading session tape", "Which session - today, yesterday or a date (empty = the latest)", (a, r) => Sectors.SessionRows("trade", a[0])),
                T("marketopen", "SPEED", "Market-open check (GO / HOLD)", "Broker - empty = the one on the Trading page", (a, r) => Sectors.MarketOpen(M, a[0], r)),
                T("ispreport", "SPEED", "Report for my provider", "Website, game or host / IP - optional: empty = your internet|How long - 1, 2 or 5 minutes|Include my public IP? type yes (it asks Cloudflare once) - no by default", (a, r) => IspReport.Run(M, a[0], a[1], a[2], r)),
                T("tidy", "THE PC", "Quick tidy (you do it, I show where)", null, (a, r) => MoreTools.Tidy(M, r)),
                T("unwanted", "THE PC", "Adware and unwanted programs - the usual signs", null, (a, r) => Unwanted.Check(M, r)),   /* PC Care, 29 Nov */
                T("keys", "KEYS", "My keys", null, (a, r) => CertKeys.MyKeys()),
                T("newkey", "KEYS", "New key", "Name - e.g. Adeeb work|Purpose - files (default), server or client|Type for files - standard (RSA, .p7m, opens anywhere) or P-384 (.adeebo, AdeeboMeter only)", (a, r) => CertKeys.NewKey(a[0], a[1], a[2])),
                T("csrmake", "KEYS", "Generate a CSR", "Key - one of My keys, or a new name to make one|Names - DNS names and IPs, e.g. vpn.example.com, 10.0.0.5|Subject (optional) - e.g. CN=vpn.example.com, O=Example", (a, r) => CertKeys.Csr(a[0], a[1], a[2])),
                T("selfsigned", "KEYS", "Create a self-signed certificate", "Preset - Local HTTPS, Lab server or mTLS client|Names - e.g. lab01.lab, 10.0.0.5", (a, r) => CertKeys.SelfSigned(a[0], a[1])),
                T("certmatch", "KEYS", "Check certificate and key", "Certificate - the file your CA sent back, or paste it|Put them together? type yes", (a, r) => CertKeys.Match(a[0], a[1])),
                T("certlive", "KEYS", "Compare file vs live server", "Certificate - the file you meant to deploy|Server - e.g. vpn.example.com or 10.0.0.5:8443", (a, r) => CertKeys.Live(a[0], a[1])),
                T("recipients", "KEYS", "Recipients (their public keys)", "Their key (optional) - the .cer or .adeebokey they sent, to add them|Name - e.g. Munif", (a, r) => CertKeys.Recipients(a[0], a[1])),
                T("encrypt", "KEYS", "Encrypt a file", "File - path of the file|For - code (share with a code) or recipient names, e.g. Munif, Lab team|Also for me? - yes (default) or no", (a, r) => FileCrypt.Encrypt(a[0], a[1], a[2], r)),
                T("decrypt", "KEYS", "Open an encrypted file", "File - a .adeebo or .p7m|Code - for files shared with a code, or a key backup's passphrase", (a, r) => FileCrypt.Decrypt(a[0], a[1], r)),
                T("certfile", "CERTS", "Inspect a certificate file", "File path, or paste the PEM text", (a, r) => CertTools.Inspect(a[0])),
                T("chain", "CERTS", "Chain check (the ladder of trust)", "Certificate - file path or pasted PEM|Its intermediate / root files (optional, separate with ;) - empty uses Windows' own stores", (a, r) => CertChain.Check(a[0], a[1])),
                T("https", "CERTS", "HTTPS check", "Site - e.g. example.com or vpn.example.com:8443", (a, r) => CertChain.Https(a[0], r)),
                T("pfx", "CERTS", "Check a PFX / P12", "File path|Password - used once, never kept", (a, r) => CertTools.Pfx(a[0], a[1])),
                T("csr", "CERTS", "Decode a CSR", "File path, or paste the PEM text", (a, r) => CertTools.Csr(a[0])),
                T("certconv", "CERTS", "Convert a certificate (PEM / DER)", "File path - the new file goes next to it", (a, r) => CertTools.ConvertCert(a[0])),
                T("hashf", "CERTS", "Hash a file and compare", "File path|Expected hash (optional) - SHA-256, SHA-1 or MD5", (a, r) => CertTools.Hash(a[0], a[1], r)),
                T("b64", "CERTS", "Decode Base64 or a JWT", "Paste the text", (a, r) => CertTools.Decode(a[0])),
                T("certcmds", "CERTS", "Certificate commands (certutil, openssl)", "File path (optional) - fills in the commands", (a, r) => CertTools.Commands(a[0])),
                T("radius", "PROTOCOLS", "RADIUS - is the server alive?", "Server - host or host:port (1812)|Shared secret", (a, r) => Protocols.Radius(a[0], a[1])),
                T("tacacs", "PROTOCOLS", "TACACS+ - is the server there?", "Server - host or host:port (49)", (a, r) => Protocols.Tacacs(a[0])),
                T("arp", "YOUR NETWORK", "Neighbours (ARP table)", null, (a, r) => RoutingTools.Neighbours(M)),
                T("hairpin", "YOUR NETWORK", "Your own router (hairpin)", null, (a, r) => Protocols.Hairpin()),
                T("sweep", "YOUR NETWORK", "Ping sweep", null, (a, r) => Toolkit.Sweep(M, a[3], r)),
                T("roams", "YOUR NETWORK", "Wi-Fi roams and drops (24 h)", null, (a, r) => Investigate.Roams(M)),
                T("dhcp", "YOUR NETWORK", "DHCP lease and IPv6 lifetimes", null, (a, r) => SysTools.Dhcp(M)),
                T("wol", "YOUR NETWORK", "Wake-on-LAN", "MAC - e.g. 3C:84:6A:12:34:56|Password (optional) - SecureOn, 6 bytes like a MAC", (a, r) => Toolkit.Wake(a[0], a[1])),
                T("subnet", "YOUR NETWORK", "Subnet calculator", "Address - e.g. 10.1.2.3/22, 10.1.2.3 255.255.252.0 or 2001:db8::1/64 (empty = this PC's)|Gateway (optional) - may carry its own mask, e.g. 10.1.0.1/22|Is this IP inside? (optional)", (a, r) => Toolkit.Subnet(a[0], a[2], a[1], M)),
                T("stack", "CALC", "Packet stack and MTU", "Layers, top to bottom - e.g. tcp ipv4 wireguard pppoe ethernet, or a preset: web, game, call, dsl, vpn, office vpn|Link MTU - empty = 1500|Data size in bytes (optional) - does it fit in one packet?", (a, r) => Calc.Stack(a[0], a[1], a[2])),
                T("vlsm", "CALC", "VLSM planner", "Block - e.g. 10.0.0.0/22|Hosts each subnet needs - e.g. 200, 60, 12, 2", (a, r) => Calc.Vlsm(a[0], a[1])),
                T("bandwidth", "CALC", "Bandwidth and transfer time", "Size - e.g. 4.7 GB (optional)|Speed - e.g. 100 Mbps or 12 MB/s|Time - e.g. 10 min (optional) - any two give the third", (a, r) => Calc.Bandwidth(a[0], a[1], a[2])),
                T("binhex", "CALC", "Decimal, hex and binary", "Number - 200, 0xC8, 0b11001000, an IPv4 address or a MAC", (a, r) => Calc.Number(a[0])),
                // 1.1.5 calculators (PLAN 11.12): our own arithmetic from public formulas - nothing sent, nothing read from the PC
                T("wildcard", "CALC", "Wildcard mask", "Mask - 255.255.252.0, /22 or a wildcard 0.0.3.255", (a, r) => Calc.Wildcard(a[0])),
                T("v6split", "CALC", "IPv6 prefix split", "Prefix - e.g. 2001:db8:abcd::/48|Split into - e.g. /56, /64 or a count like 4", (a, r) => Calc.V6Split(a[0], a[1])),
                T("bdp", "CALC", "BDP and TCP window", "Link speed - e.g. 1 Gbps|Round trip - e.g. 80 ms|TCP window (optional) - e.g. 64 KB", (a, r) => Calc.Bdp(a[0], a[1], a[2])),
                T("units", "CALC", "Bits, bytes and units", "Value - e.g. 100 Mbps, 12 MB/s, 1 GiB or 90 min", (a, r) => Calc.Units(a[0])),
                T("cellular", "CALC", "LTE and 5G throughput", "Technology - LTE or NR|Bandwidth - e.g. 20 MHz or 100 MHz|MIMO and modulation - e.g. 4x4 256QAM|NR subcarrier spacing (kHz) - 15, 30 or 60", (a, r) => Calc.Cellular(a[0], a[1], a[2], a[3])),
                T("wifirate", "CALC", "Wi-Fi speed by channel width", "Wi-Fi generation - 4, 5, 6 or 7|Channel width (MHz) - 20, 40, 80, 160 or 320|Streams - 1, 2, 3 or 4", (a, r) => Calc.WifiRate(a[0], a[1], a[2])),
                T("linkbudget", "CALC", "Link budget (Wi-Fi, microwave)", "Transmit power - e.g. 20 dBm|Antenna gains - TX and RX, e.g. 23 and 23 dBi|Distance and frequency - e.g. 5 km at 5.8 GHz|Receiver sensitivity (optional) - e.g. -80 dBm", (a, r) => Calc.LinkBudget(a[0], a[1], a[2], a[3])),
                T("raid", "CALC", "RAID capacity", "RAID level - 0, 1, 5, 6 or 10|Disks - e.g. 6|Disk size - e.g. 4 TB", (a, r) => Calc.Raid(a[0], a[1], a[2])),
                T("backup", "CALC", "Backup and restore time", "Data - e.g. 2 TB|Link - e.g. 1 Gbps|Changes each day (optional) - e.g. 5% or 100 GB", (a, r) => Calc.Backup(a[0], a[1], a[2])),
                T("ups", "CALC", "UPS runtime", "Battery - e.g. 2 x 12 V 9 Ah, or 216 Wh|Load - e.g. 300 W|Inverter efficiency (optional) - e.g. 85%", (a, r) => Calc.Ups(a[0], a[1], a[2])),
                T("sla", "CALC", "Uptime and downtime (SLA)", "Uptime - e.g. 99.9%, or a downtime like 4 h a year", (a, r) => Calc.Sla(a[0])),
                T("growth", "CALC", "When does storage fill up?", "Storage now - e.g. 10 TB|Growth - e.g. 3% a month or 2 TB a year|Capacity (optional) - e.g. 40 TB", (a, r) => Calc.Growth(a[0], a[1], a[2])),
                T("stream", "CALC", "Streaming bitrate and upload", "Resolution and frame rate - e.g. 1080p60|Codec - H264, HEVC or AV1|Your upload (optional) - e.g. 10 Mbps", (a, r) => Calc.Stream(a[0], a[1], a[2])),
                T("datause", "CALC", "Monthly data use", "Video hours a day - e.g. 3 h HD (or SD, 4K)|Video call hours a day - e.g. 1|Gaming hours a day - e.g. 2", (a, r) => Calc.DataUse(a[0], a[1], a[2])),
                T("plan", "CALC", "Is my plan fast enough?", "Plan download - e.g. 300 Mbps|Plan upload (optional) - e.g. 20 Mbps|Busy at once - e.g. 2 4k, 1 call, 1 game", (a, r) => Calc.Plan(a[0], a[1], a[2])),
                T("tdm", "CALC", "E1 and T1 timeslots", "Line - E1 or T1|Timeslots (optional) - 1 to 31", (a, r) => Calc.Tdm(a[0], a[1])),
                T("jitterbuf", "CALC", "Jitter buffer size", "Delay variation - e.g. 30 ms, or the range 20-70 ms|Packet time (ms) - 10, 20 or 30|Codec (optional) - G711, G729 or Opus", (a, r) => Calc.JitterBuf(a[0], a[1], a[2])),
                T("fxconv", "CALC", "Currency converter", "Amount|From|To|Bank markup", (a, r) => Calc.FxConv(a[0], a[1], a[2], a[3])),
                T("pnl", "CALC", "Profit, loss and break-even", "Buy price|Sell price|Shares|Fees", (a, r) => Calc.Pnl(a[0], a[1], a[2], a[3])),
                T("possize", "CALC", "Position size from risk", "Account|Risk per trade|Entry price|Stop price", (a, r) => Calc.PosSize(a[0], a[1], a[2], a[3])),
                T("avgcost", "CALC", "Average cost of buying in steps", "Prices|Shares", (a, r) => Calc.AvgCost(a[0], a[1])),
                T("compound", "CALC", "Compound growth", "Start with|Add each month|Growth a year|Years", (a, r) => Calc.CompoundCalc(a[0], a[1], a[2], a[3])),
                T("pctback", "CALC", "A fall and the rise to get back", "Change", (a, r) => Calc.PctBack(a[0])),
                T("tradelat", "CALC", "Is my connection fast enough to trade?", "Ping|Price|Daily move", (a, r) => Calc.TradeLat(a[0], a[1], a[2])),
                T("comunits", "CALC", "Commodity units", "Amount|Unit|Crop", (a, r) => Calc.ComConv(a[0], a[1], a[2])),
                T("futures", "CALC", "Futures contract value", "Contract|Price|Contracts|Move", (a, r) => Calc.FuturesCalc(a[0], a[1], a[2], a[3])),
                T("perunit", "CALC", "Commodity price per unit", "Price|Per|Show per|Currency", (a, r) => Calc.PerUnit(a[0], a[1], a[2], a[3])),
                T("tickrate", "CALC", "Ticks behind in a game", "Tick rate|Ping|Smoothing", (a, r) => Calc.TickRate(a[0], a[1], a[2])),
                T("timeline", "WATCH", "What changed when it broke?", "When it broke - e.g. 18:40 or yesterday 18:40 (empty = the last outage)", (a, r) => Picks.Timeline(M, a[0])),
                T("hotel", "YOUR NETWORK", "Is this Wi-Fi OK to use? (hotel, cafe)", null, (a, r) => Picks.Hotel(M, r)),
                T("dnsrace", "NAMES", "DNS race - which server is fastest here", "Extra servers to race (optional) - e.g. 208.67.222.222", (a, r) => Picks.DnsRace(M, a[0], r)),
                T("inventory", "YOUR NETWORK", "Devices on this network", "Label one (optional) - e.g. aa:bb:cc:dd:ee:ff = Living room TV|Watch one (optional) - its address or label, pinged every minute; -name stops", (a, r) => Picks.Inventory(M, a[0], a[1], r)),
                T("drivers", "THE PC", "Drivers, device problems and USB history", null, (a, r) => Picks.Drivers(r)),
                T("mypc", "THE PC", "Check my PC - one report, everything that matters", null, (a, r) => PcReport.Run(M, r)),
                T("pcsecure", "THE PC", "Is this PC secure? - settings, Windows fixes, apps", null, (a, r) => PcSecure.Run(M, r)),   /* 1.1.8 plan S */   /* 28 Nov (Adeeb): your own PC, like the used-laptop check */
                T("usb", "THE PC", "Why isn't my USB device working?", "Which device (optional) - part of its name, e.g. headset, mouse, disk", (a, r) => Guided.Usb(a[0])),
                T("lag", "SPEED", "Why is my game lagging?", "Game (optional) - e.g. valorant (empty = the one you play)", (a, r) => Guided.Lag(M, a[0])),
                T("winupdate", "THE PC", "What did Windows Update break?", null, (a, r) => UpdateBreak.Run()),
                T("gpn", "GAMING", "Would a GPN (ping booster) help me?", "Game (optional) - e.g. valorant (empty = the one you play)", (a, r) => GamerTools.Gpn(M, a[0], r)),
                T("afterstream", "GAMING", "After-stream report", "Which stream - last, yesterday or a date (empty = the latest)", (a, r) => Sectors.SessionRows("stream", a[0])),
                T("obs", "GAMING", "OBS link - why frames drop", "Password - from OBS > Tools > WebSocket Server Settings (empty if none); never saved|Port - empty = 4455", (a, r) => Sectors.Obs(M, a[0], a[1], r)),
                T("golive", "GAMING", "Ready to stream? (go-live check)", "Bitrate in kbps - empty = 6000|Service - Twitch, YouTube, Kick or an ingest host", (a, r) => Sectors.GoLive(M, a[0], a[1], r)),
                T("prematch", "GAMING", "Ready to play? (pre-match checklist)", null, (a, r) => GamerTools.PreMatch(M, r)),
                T("besttime", "GAMING", "Best time to play", "Game (optional) - e.g. fortnite (empty = the one you play)", (a, r) => GamerTools.BestTime(a[0])),
                T("tonight", "GAMING", "Which game plays best right now?", null, (a, r) => GamerTools.Tonight()),
                T("console", "GAMING", "Console mode (PlayStation, Xbox, Switch)", "Console address - e.g. 192.168.1.40|Game (optional) - e.g. fortnite|Seconds (10-120)", (a, r) => GamerTools.ConsoleCheck(M, a[0], a[1], a[2], r)),
                T("month", "OVER TIME", "Your month on the network", "Month (optional) - e.g. october, 2026-10 or this (empty = last month)", (a, r) => OverTime.Month(M, a[0], r)),
                T("sixmonths", "OVER TIME", "Six months on your network (to share)", null, (a, r) => OverTime.SixMonths(M, r)),
                T("rushhour", "OVER TIME", "Wi-Fi rush hour", null, (a, r) => OverTime.RushHour(r)),
                T("wakeup", "OVER TIME", "How fast is it online after waking?", null, (a, r) => OverTime.WakeUp(M)),
                T("capfc", "OVER TIME", "Data cap forecast", null, (a, r) => OverTime.CapForecast()),
                T("dltime", "OVER TIME", "How long will this download take?", "Size - e.g. 50 GB or 800 MB", (a, r) => OverTime.DownloadTime(a[0], r)),
                T("netsnap", "OVER TIME", "Network settings snapshot - what changed?", "Action (optional) - type save for a new snapshot; empty compares with the saved one", (a, r) => OverTime.Snapshot(a[0])),
                T("ipv6score", "PRIVACY & IPV6", "IPv6 readiness score", null, (a, r) => OverTime.Ipv6Score(M, r)),
                T("vpnleak", "PRIVACY & IPV6", "VPN leak test (IPv4, IPv6, DNS)", null, (a, r) => OverTime.VpnLeak(M, r)),
                T("qr", "SHARE A DIAGNOSIS", "QR code to read it on your phone", null, (a, r) => QrRows()),
                T("friend", "SHARE A DIAGNOSIS", "Help-a-friend bundle (encrypted file)", null, (a, r) => OverTime.FriendBundle(M, r)),
                T("roast", "JUST FOR FUN", "Roast my network", null, (a, r) => Fun.Roast(M, r)),
                T("therapy", "JUST FOR FUN", "Network therapy (the story of a bad day)", "Which day - today, yesterday or a date like 2026-11-03 (empty = the worst of the last 7 days)", (a, r) => Fun.Therapy(M, a[0], r)),
                T("letter", "JUST FOR FUN", "Letter to my provider", "How many days to look back (1-180, empty = 30)", (a, r) => Fun.Letter(M, a[0], r)),
                T("bluetooth", "THE PC", "My Bluetooth devices", null, (a, r) => OverTime.Bluetooth()),
                // 1.1.9: what Windows already knows and never says (PcKnows.cs)
                T("fullspeed", "THE PC", "Is this PC running at full speed?", null, (a, r) => PcKnows.FullSpeed(M, r)),
                T("charger", "THE PC", "Is my charger too weak?", null, (a, r) => PcKnows.Charger(r)),
                T("woke", "THE PC", "What woke this PC?", null, (a, r) => PcKnows.Woke()),
                T("headset", "THE PC", "Why does my headset sound bad in calls?", null, (a, r) => PcKnows.Headset()),
                T("camuse", "THE PC", "Who used my camera, microphone or location?", null, (a, r) => PcKnows.CamUse()),
                T("browserext", "THE PC", "What can my browser extensions read?", null, (a, r) => PcKnows.Extensions()),
                T("dupip", "ON YOUR NETWORK", "Is another device using my address?", null, (a, r) => OverTime.DuplicateIp(M)),
                T("winev", "WINDOWS", "Windows' own evidence", null, (a, r) => WinEvidence.All(M)),
                T("auth", "WINDOWS", "Why network sign-in failed (802.1X)", null, (a, r) => WinEvidence.Auth()),
                T("dc", "WINDOWS", "Domain controllers", null, (a, r) => SysTools.DomainControllers(M)),
                T("gpo", "WINDOWS", "Group Policy - what applied", null, (a, r) => SysTools.GroupPolicy()),
                T("certs", "WINDOWS", "Certificates that expire soon", null, (a, r) => SysTools.Certs()),
                T("fw", "WINDOWS", "Firewall rules for an app", "App - e.g. teams or chrome.exe", (a, r) => SysTools.Firewall(a[0])),
                T("listen", "WINDOWS", "What's listening on this PC", null, (a, r) => SysTools.Listening(M)),
                T("events", "WINDOWS", "Event log - errors in 24 h", "Filter (optional) - e.g. DNS, Tcpip or an event ID", (a, r) => SysTools.EventSearch(a[0])),
                T("timesrc", "WINDOWS", "Where the PC gets its time", null, (a, r) => SysTools.TimeSource()),
                T("pressure", "THE PC", "Memory, disk, heat, drivers", null, (a, r) => PcHealth.Pressure(M)),
                T("disk", "THE PC", "Disk: who, health, space", null, (a, r) => PcHealth.Disk(M)),
                T("space", "THE PC", "Where did my space go?", null, (a, r) => PcHealth.Space(s => r.Status = s)),
                T("bg", "THE PC", "Background jobs right now", null, (a, r) => PcHealth.Background()),
                T("crash", "THE PC", "Crashes and hangs (7 days)", null, (a, r) => PcHealth.Crashes()),
                T("leaks", "THE PC", "Slow leaks", null, (a, r) => PcHealth.Leaks()),
                T("gpu", "THE PC", "Graphics card per app", null, (a, r) => PcHealth.Gpu()),
                T("changed", "THE PC", "What changed in 7 days", null, (a, r) => PcHealth.Changes()),
                T("battery", "THE PC", "Battery health", null, (a, r) => PcHealth.Battery()),
                T("startup", "THE PC", "Start-up apps and boot time", null, (a, r) => PcMore.Startup()),
                T("bsod", "THE PC", "Blue screens and sudden restarts (30 days)", null, (a, r) => PcMore.BlueScreens()),
                T("printer", "THE PC", "Why won't it print?", null, (a, r) => PcMore.Printers()),
                // Hardware nerds: every part against its own ceiling, and how it works
                T("pcwhy", "HARDWARE NERDS", "Why is this PC struggling? (step by step)", null, (a, r) => HwTools.WhySlow(M)),
                T("hwmap", "HARDWARE NERDS", "How this PC works - every part, live", null, (a, r) => HwTools.Map(M)),
                T("feltslow", "HARDWARE NERDS", "It felt slow - this PC, the internet or the app?", null, (a, r) => PcRecord.Rows(PcRecord.Latest == null || (DateTime.Now - PcRecord.Latest.T).TotalSeconds > 90)),
                T("diskspeed", "HARDWARE NERDS", "Disk speed vs its ceiling", "Drive (optional) - e.g. D (empty = the Windows drive)|Long test (optional) - yes: up to 8 GB / 25 s, finds a cheap SSD's cache drop", (a, r) => HwTools.DiskSpeed(a[0], Regex.IsMatch(a[1] ?? "", "^(y|yes|long|full|1|on)", RegexOptions.IgnoreCase), r)),
                T("ramcheck", "HARDWARE NERDS", "Memory: sticks, channels, speed", null, (a, r) => HwTools.Ram(r)),
                T("gpucheck", "HARDWARE NERDS", "Graphics: own vs borrowed memory, link, apps", null, (a, r) => HwTools.Gpu()),
                T("cpuheld", "HARDWARE NERDS", "Processor: is it held back?", null, (a, r) => HwTools.Cpu(r)),
                T("aiwhy", "HARDWARE NERDS", "Why is my AI model slow?", null, (a, r) => AgentLab.WhyRows()),
                T("netcap", "HARDWARE NERDS", "My internet vs this PC's link and disk", null, (a, r) => HwTools.NetCap(M, r)),
                T("hidden", "HARDWARE NERDS", "Slow PC, fine internet - the hidden reasons", null, (a, r) => HwTools.Hidden(M)),
                T("laptop", "HARDWARE NERDS", "Used laptop check (before you buy)", "What the seller said (optional) - e.g. i5, 16GB, 512GB SSD, RTX 3050", (a, r) => HwTools.Laptop(M, a[0], r)),
                T("screentest", "HARDWARE NERDS", "Screen test - dead pixels and bleed", null, (a, r) => HandsOn("screen")),
                T("keytest", "HARDWARE NERDS", "Keyboard test - press every key", null, (a, r) => HandsOn("keys")),
                T("soundtest", "HARDWARE NERDS", "Speakers, microphone and camera", null, (a, r) => HandsOn("sound")),
                // 1.1.7 (D6): the PC's insides - read-only, no admin
                T("dlls", "INSIDE WINDOWS", "Which DLLs does a program need?", "Program or DLL - a full path, or a name like notepad.exe", (a, r) => PcInside.Dlls(a[0])),
                T("handles", "INSIDE WINDOWS", "Handles, GDI and USER objects (leak hunt)", null, (a, r) => PcInside.Handles(r)),
                T("envvars", "INSIDE WINDOWS", "Environment variables and PATH", null, (a, r) => PcInside.Env()),
                T("usbtree", "PARTS & LINKS", "USB tree and power budget", null, (a, r) => PcInside.Usb()),
                T("pcie", "PARTS & LINKS", "PCIe links and calculator", "PCIe generation (optional) - e.g. 3 or 4|Lanes (optional) - 1, 2, 4, 8 or 16", (a, r) => PcInside.Pcie(a[0], a[1])),
                T("endurance", "PARTS & LINKS", "How long will my SSD last?", "Rated TBW (optional) - from the drive's spec sheet, e.g. 600", (a, r) => PcInside.Endurance(a[0])),
                T("disklat", "PARTS & LINKS", "Disk latency per disk (30 s)", null, (a, r) => PcInside.DiskLatency(r)),
                T("edid", "PARTS & LINKS", "What my screens say about themselves (EDID)", null, (a, r) => PcInside.Edids()) };
            // grouped by the question you're asking, not by technology
            var pos = new Dictionary<string, int>();
            foreach (var grp in TbLayout) for (int i = 1; i < grp.Length; i++) pos[grp[i]] = pos.Count;
            foreach (var t in tools) { if (t.Kind == null) t.Kind = t.Group; var grp = TbLayout.FirstOrDefault(l => Array.IndexOf(l, t.Id, 1) > 0); if (grp != null) t.Group = grp[0]; }
            tools = tools.OrderBy(t => { int p; return pos.TryGetValue(t.Id, out p) ? p : 999; }).ToList();
            toolsStatic = tools; return tools;
        }
        List<PathTools.Hop> mtrHops;
        // five sections, each grouped by the question you're asking, not by technology
        static readonly string[][] TbLayout = {
            new[] { "PATH & ROUTING", "mtu", "udpmtu", "mtr", "ret", "route", "gateway", "v6routers", "rlisten", "ping6", "ip46", "overlap", "owners", "asexplore" },
            new[] { "IS IT REACHABLE?", "port", "tcpping", "http", "httptime", "httpreq", "stun", "manyports", "allips", "rdpcheck", "ldapcheck", "proxy", "vpn", "teams", "ssh", "mail", "radius", "tacacs" },
            new[] { "SPEED & QUALITY", "lag", "speedtest", "ping", "twamp", "cloud", "ispreport", "marketopen", "tradetape", "gamecompare" },
            new[] { "COMPARE & WATCH", "timeline", "beforeafter", "twopc", "mysites", "board", "srvchange", "uptime", "certcal" },
            new[] { "GAMING", "prematch", "golive", "obs", "afterstream", "gpn", "tonight", "besttime", "console" },
            new[] { "OVER TIME", "month", "sixmonths", "rushhour", "wakeup", "capfc", "dltime", "netsnap" },
            new[] { "PRIVACY & IPV6", "vpnleak", "ipv6score" },
            new[] { "SHARE A DIAGNOSIS", "qr", "friend" },
            new[] { "JUST FOR FUN", "roast", "therapy", "letter" },
            new[] { "WHY CAN'T IT JOIN?", "join", "dot1x", "radiuslab" },
            new[] { "REPLAY A CAPTURE", "dhcpreplay", "eapreplay", "rareplay", "icmpexplain", "samplelab" },
            new[] { "TRUST & MAIL", "certcmp", "smtppath" },
            new[] { "NAMES & TIME", "dig", "dnsrace", "dnscmp", "doh", "hosts", "dnsrules", "ntp", "clock", "timesrc" },
            new[] { "SWITCHES & ROUTERS (SNMP)", "snmp", "snmpif", "snmptraffic", "snmpcpu", "snmplldp", "snmpsens", "snmpsnap", "snmpmac", "snmpvlan", "snmppoe", "snmplag", "snmpprn", "snmpups", "snmpwalk", "mibs" },
            new[] { "ON YOUR NETWORK", "hotel", "inventory", "dupip", "arp", "nbname", "shares", "discover", "dhcp", "roams", "sweep", "hairpin" },
            new[] { "NETWORK MATHS", "subnet", "vlsm", "wildcard", "v6split", "stack", "bdp", "binhex", "units" },
            new[] { "WIRELESS MATHS", "cellular", "wifirate", "linkbudget" },
            new[] { "SERVERS & IT MATHS", "raid", "backup", "ups", "sla", "growth" },
            new[] { "STREAMING & HOME MATHS", "bandwidth", "stream", "datause", "plan" },
            new[] { "VOICE & TDM MATHS", "jitterbuf", "tdm" },
            new[] { "MONEY & MARKETS MATHS", "fxconv", "pnl", "possize", "avgcost", "compound", "pctback", "tradelat" },
            new[] { "COMMODITY MATHS", "comunits", "futures", "perunit" },
            new[] { "GAMING MATHS", "tickrate" },
            new[] { "REMOTE ACCESS", "remote" },
            new[] { "THIS PC AND YOUR PHONE", "phonevs", "phonedown", "phoneweek", "phconn", "phspeed", "phregions", "phwifisafe", "phvpn", "phstun", "phport", "phsite", "phspam", "phdns", "phfastdns", "phemail", "phstatus", "phwho", "phrdap", "phmac" },
            new[] { "BUILD A PACKET", "icmpb", "udpsend", "tcpsend", "arpwho", "dhcpopt", "wol" },
            new[] { "TEST A COLLECTOR", "syslog", "trap", "netflow" },
            new[] { "LOAD & QUEUES", "iperf", "bloat", "dscp" },
            new[] { "WINDOWS", "winev", "auth", "dc", "gpo", "certs", "fw", "listen", "events", "svcfail" },
            new[] { "KEYS & ENCRYPTION", "encrypt", "decrypt", "keys", "newkey", "recipients", "csrmake", "selfsigned", "certmatch", "certlive" },
            new[] { "CERTIFICATES & HTTPS", "https", "certfile", "chain", "pfx", "csr", "certconv", "hashf", "b64", "certcmds" },
            new[] { "INSIDE WINDOWS", "dlls", "handles", "envvars" },
            new[] { "PARTS & LINKS", "usbtree", "pcie", "endurance", "disklat", "edid" },
            new[] { "HARDWARE NERDS", "pcwhy", "hwmap", "feltslow", "hidden", "diskspeed", "ramcheck", "gpucheck", "cpuheld", "aiwhy", "netcap", "laptop", "screentest", "keytest", "soundtest" },
            new[] { "THE PC", "mypc", "fullspeed", "pcsecure", "camuse", "browserext", "charger", "woke", "headset", "usb", "winupdate", "tidy", "unwanted", "drivers", "pressure", "disk", "space", "bg", "crash", "leaks", "gpu", "changed", "battery", "bluetooth", "startup", "bsod", "printer" } };
        static readonly Dictionary<string, string> GroupSection = new Dictionary<string, string> {
            { "PATH & ROUTING", "net" }, { "IS IT REACHABLE?", "net" }, { "SPEED & QUALITY", "net" }, { "NAMES & TIME", "net" }, { "COMPARE & WATCH", "net" }, { "GAMING", "net" }, { "OVER TIME", "net" }, { "PRIVACY & IPV6", "net" }, { "SHARE A DIAGNOSIS", "net" }, { "JUST FOR FUN", "net" }, { "NETWORK MATHS", "net" }, { "WIRELESS MATHS", "net" }, { "SERVERS & IT MATHS", "net" }, { "STREAMING & HOME MATHS", "net" }, { "VOICE & TDM MATHS", "net" }, { "MONEY & MARKETS MATHS", "net" }, { "COMMODITY MATHS", "net" }, { "GAMING MATHS", "net" },
            { "INSIDE WINDOWS", "pc" }, { "PARTS & LINKS", "hw" }, { "THIS PC AND YOUR PHONE", "net" } /* bug-hunt L-220: on purpose - they compare the two connections */, { "SWITCHES & ROUTERS (SNMP)", "dev" }, { "ON YOUR NETWORK", "dev" }, { "REMOTE ACCESS", "dev" }, { "BUILD A PACKET", "lab" }, { "TEST A COLLECTOR", "lab" }, { "LOAD & QUEUES", "lab" }, { "CERTIFICATES & HTTPS", "pc" }, { "KEYS & ENCRYPTION", "pc" }, { "WHY CAN'T IT JOIN?", "eng" }, { "REPLAY A CAPTURE", "eng" }, { "TRUST & MAIL", "eng" }, { "WINDOWS", "pc" }, { "THE PC", "health" }, { "HARDWARE NERDS", "hw" } };   /* the PC checks live in Investigate › Health */
        static readonly string[][] Sections = { new[] { "net", "Network", "The path, reachability, speed, names and time - from this PC to anywhere." }, new[] { "dev", "Devices", "Switches and routers over SNMP, what else is on your network, and remote access." }, new[] { "lab", "Traffic Lab", "Test traffic you build yourself - to one target, small and capped (10 packets a second, 1,000 at most), never a flood or a scan." }, new[] { "eng", "Engineer", "Why a PC can't join, RADIUS and 802.1X, capture replays, certificate and mail paths - offline or one request at a time." }, new[] { "hw", "Hardware nerds", "Every part of this PC against its own ceiling - disk, memory, graphics, processor, the link - how each one works, and what made it feel slow." }, new[] { "pc", "Windows", "Windows' own evidence: sign-in, the domain, policy, certificates and files, firewall and the event log. The PC itself (memory, disk, crashes...) is in Investigate › Health." } };
        // the SNMP views are one tool with tabs: one device and one set of credentials, many questions
        static readonly string[][] SnmpTabs = { new[] { "snmp", "Overview" }, new[] { "snmpsnap", "Snapshot" }, new[] { "snmpif", "Interfaces" }, new[] { "snmptraffic", "Traffic" }, new[] { "snmpcpu", "CPU & memory" }, new[] { "snmplldp", "Neighbours" }, new[] { "snmpsens", "Sensors" }, new[] { "snmpmac", "Find a MAC" }, new[] { "snmpvlan", "VLANs" }, new[] { "snmppoe", "PoE" }, new[] { "snmplag", "LAG" }, new[] { "snmpprn", "Printer" }, new[] { "snmpups", "UPS" }, new[] { "snmpwalk", "Walk" }, new[] { "mibs", "MIBs" } };
        static readonly string[][] QuickTools = { new[] { "snmp", "SNMP" }, new[] { "snmpif", "Switch ports" }, new[] { "mtr", "MTR" }, new[] { "port", "Port test" }, new[] { "dig", "dig" }, new[] { "http", "HTTP & TLS" }, new[] { "iperf", "iperf3" }, new[] { "sweep", "Ping sweep" } };
        static readonly HashSet<string> LabGate = new HashSet<string> { "icmpb", "udpsend", "tcpsend", "arpwho", "dhcpopt", "trap", "netflow", "manyports", "syslog" };   /* need the tick on a company network */
        // tools outside the Traffic Lab that still send traffic of their own making (to a reflector, a RADIUS server, many DNS
        // servers, mail servers, oversized UDP): the same tick on a company network, the same "never for points"
        static readonly HashSet<string> SenderGate = new HashSet<string> { "twamp", "udpmtu", "radius", "radiuslab", "smtppath", "dnsrace" };
        internal static IEnumerable<string> LabGateIds { get { return LabGate.Concat(SenderGate); } }
        // every tool that sends traffic it builds, wherever it sits - the self-test checks each one is behind the tick
        public static readonly string[] Senders = { "icmpb", "udpsend", "tcpsend", "arpwho", "dhcpopt", "trap", "netflow", "manyports", "syslog", "twamp", "udpmtu", "radius", "radiuslab", "smtppath", "dnsrace" };
        // Traffic Lab tools that don't send packets they build (or that came with their own rules before the Lab) - the self-test fails if a new Lab tool is in neither list
        public static readonly HashSet<string> LabExempt = new HashSet<string> { "wol", "iperf", "bloat", "dscp" };
        public static IEnumerable<string> LabToolsMissingGate() { string sec; return TbLayout.Where(l => GroupSection.TryGetValue(l[0], out sec) && sec == "lab").SelectMany(l => l.Skip(1)).Where(id => !LabGate.Contains(id) && !LabExempt.Contains(id)).Concat(LabGate.Concat(SenderGate).Where(id => !TbLayout.Any(l => l.Skip(1).Contains(id)))).Concat(Senders.Where(id => !LabGate.Contains(id) && !SenderGate.Contains(id))); }
        // what may be kept or shown of an HTTP request builder's boxes: no user:password in the URL, no sign-in headers, no body
        static void Redact(string id, string[] shown)
        {
            if (id != "httpreq" || shown == null) return;
            if (shown.Length > 0) shown[0] = Reach.NoUser(shown[0] ?? "");   /* a user:password@ in the URL isn't kept */
            if (shown.Length > 3) { shown[2] = Regex.Replace(shown[2] ?? "", @"(?i)\b(authorization|proxy-authorization|cookie|set-cookie|x-api-key|api-key|x-auth-token|x-amz-security-token)\s*:[^;]*(?:;(?!\s*[A-Za-z][\w-]*\s*:)[^;]*)*", "$1: (hidden)"); if (!string.IsNullOrEmpty(shown[3])) shown[3] = "(" + shown[3].Length + " characters - not kept)"; }
        }
        // a tool's answer kept for the checkups - never one with a secret box (shared secrets, community strings, passwords, codes)
        static void RememberTool(Tool t, string[] inputs, List<string[]> rows) { if (t == null || t.Inputs.Any(SecretInput) || IsSnmp(t.Id)) return; try { ToolMemory.Put(t.Id, inputs, rows); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tool memory: " + e.Message); } }
        static bool SecretInput(string label) { return label.StartsWith("Shared secret", StringComparison.Ordinal) || label.StartsWith("Community", StringComparison.Ordinal) || label.StartsWith("Password", StringComparison.Ordinal) || label.StartsWith("Code", StringComparison.Ordinal) && !label.StartsWith("Codec", StringComparison.Ordinal); }
        static bool SnmpView(string id) { return IsSnmp(id) || id == "mibs"; }
        string tbSection = "net"; bool tbHome = true; PillButton[] tbChips;
        static string SectionOf(Tool t) { string s; return GroupSection.TryGetValue(t.Group, out s) ? s : "net"; }
        static string SectionName(string s) { if (s == "health") return "Investigate › Health"; var x = Sections.FirstOrDefault(z => z[0] == s); return x != null ? x[1] : s; }
        // open a tool from the list, search, a card or Recent: PC checks run in Health, everything else here
        void OpenTool(string id)
        {
            var t = Tools2().FirstOrDefault(z => z.Id == id); if (t == null) return;
            SelectTool(id);   /* every tool opens first and runs when you press Run (a PC check too - never a whole-disk scan from a click) */
        }
        // a click refused while a tool runs: said for 4 s, then the run's own status comes back (most tools set it only once)
        void BusyNote()
        {
            var run = tbRun0; if (run == null) return; string was = run.Status, note = Lines.Speaks("state") ? Lines.Line("speedrunner", null) + "  " + L.T("(Stop first to open something else)") : L.T("still running - press Stop first to open something else");
            if (was == note) return; run.Status = note; if (tbCanvas != null) tbCanvas.Invalidate();
            var t = new System.Windows.Forms.Timer { Interval = 4000 }; t.Tick += delegate { t.Stop(); t.Dispose(); if (run.Status == note) run.Status = was; if (tbCanvas != null && !tbCanvas.IsDisposed) tbCanvas.Invalidate(); }; t.Start();
        }
        void ShowSection(string s)
        {
            if (tbBusy) { BusyNote(); return; }   /* say why the click did nothing */
            tbSection = s; tbHome = true; tbBar.Visible = false; if (tbAssist != null) tbAssist.Visible = false; if (tbHead != null) tbHead.Visible = false; SyncTbPageHead(); foreach (var c in tbChips) c.Selected = (string)c.Tag == s;
            foreach (var t in Tools2().Where(x => SectionOf(x) == s)) tbOpen.Add(t.Group);   /* short lists: every group starts open */
            tbList.AutoScrollPosition = Point.Empty; tbCanvas.AutoScrollPosition = Point.Empty; tbList.Invalidate(); tbCanvas.Invalidate();
        }
        // tools whose first box is "the thing you're looking at" - they share one target, so you type it once
        static readonly HashSet<string> TargetTools = new HashSet<string> { "mtu", "mtr", "ret", "route", "ping6", "ip46", "owners", "port", "tcpping", "http", "httptime", "proxy", "ssh", "mail", "radius", "tacacs", "dig" };   /* not ping or SNMP: those start at your gateway */
        string tbTarget = "", tbFilter = ""; readonly List<string> tbRecent = new List<string>(); readonly HashSet<string> tbOpen = new HashSet<string>();
        RoundBox tbSearch; bool tbCompare;
        sealed class PrevRun { public string Inputs; public DateTime At; public List<string[]> Rows; public string[] Shown; }
        string[] tbShown;   /* the inputs the result on screen was run with - Copy and Save use these, never what's in the boxes now */
        const string SnmpIn = "Device - e.g. 10.0.0.1 or host:161|Community - or v3:user[:authpass[:privpass]]";
        string snmpDev = "", snmpCred = "";   /* the device and credentials typed in one SNMP view carry to the next - this session only, never saved */
        static bool IsSnmp(string id) { return id.StartsWith("snmp", StringComparison.Ordinal); }
        DateTime tbCopied, tbSentPhone;
        // a clickable result row: walk this object, or open the MIB folder
        static readonly char[] PipeSep = { '|' };
        // tools whose boxes take a URL, a file path or free text as it is
        static readonly HashSet<string> UrlTools = new HashSet<string> { "certcmp", "http", "httptime", "httpreq", "proxy", "speedtest", "b64", "certfile", "chain", "https", "csr", "pfx", "certconv", "certcmds", "hashf", "twopc", "encrypt", "decrypt", "recipients", "dhcpreplay", "rareplay", "eapreplay", "icmpexplain", "samplelab", "events", "fw", "hosts", "mibs", "certmatch", "certlive" };
        static bool PayloadBox(string id, int i) { return (id == "udpsend" || id == "tcpsend" || id == "syslog") && i >= 1; }
        PillButton tbEx; string tbAward = ""; readonly HashSet<string> exOpened = new HashSet<string>();
        // a finished real run: points once (only after the Example was opened; replay bonus once, 10+ minutes later)
        void Earn(string id, bool completed) { tbAward = EarnPts(id, exOpened.Contains(id), completed); }
        void ShowExample()
        {
            if (tbBusy) return; var ex = Examples.Get(tbSel); if (ex == null) return;
            if (tourT == null || !tourT.Enabled) exOpened.Add(tbSel);   /* points: a real run after this counts - the tour opening it isn't you opening it (T27-2) */
            tbRows = Examples.Rows(ex, tbBoxes.Any(b => b != null)); tbAward = "";
            if (Cfg.Points && tbRows.Count > 0)
            {
                string note = Points.NoEarn.Contains(tbSel) ? L.T("Doesn't earn points - it sends test traffic.") : Points.Me.Has(tbSel) ? (Points.Replay.Contains(tbSel) && !Points.Me.Replayed(tbSel) ? L.T("Replay bonus · +2 - run it again at least 10 minutes after your first run.") : L.T("Already earned."))   /* review 1.1.6 U3 #12 */ : L.T("Run it for real:") + " +" + Points.Value(tbSel) + " " + L.T("Points") + "." + (Points.Replay.Contains(tbSel) ? "  " + L.T("Replay bonus · +2") : "");
                tbRows[0][3] = (tbRows[0][3] + "  " + note).Trim();
            } tbInputsEdited = false; tbRowsKey = "example"; tbAt = DateTime.Now; tbRun0 = null; tbShown = null; tbCompare = false;
            tbCanvas.AutoScrollPosition = Point.Empty; tbCanvas.Invalidate();
        }
        // "Fill the boxes": the example's inputs into the boxes (never a password box) - you press Run yourself
        void FillExample(string id)
        {
            var ex = Examples.Get(id); if (ex == null || id != tbSel) return;
            for (int i = 0; i < ex.In.Length && i < tbBoxes.Count; i++) { var b = tbBoxes[i]; if (b == null || b.Box.UseSystemPasswordChar) continue; b.Box.Text = ex.In[i]; }
            var first = tbBoxes.FirstOrDefault(b => b != null); if (first != null) first.Box.Focus();
            tbInputsEdited = false; tbRows = null; tbRowsKey = ""; tbCanvas.Invalidate();
            if (calcNow != null && calcNow.Id == id) { ReadBoxes(); CalcNow(); }
        }
        // the P-384 keys' actions: public key file, encrypted backup with a recovery passphrase, delete (asks first)
        List<string[]> EcAction(string what, string keyName)
        {
            var k = EcKeys.All().FirstOrDefault(x => x.KeyName == keyName); if (k == null) return null;
            var rows = new List<string[]>();
            if (what != "pub" && !k.Here) { rows.Add(new[] { "2", k.Name, "its private key isn't on this PC - back it up or delete it on the PC that made it", "", "w" }); return rows; }
            if (what == "pub")
            {
                string txt = EcKeys.PublicFile(k), file = FileCrypt.FreeName(CertKeys.OutDir, new string(k.Name.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-').ToArray()).Trim('-') + "-public.adeebokey"); System.IO.File.WriteAllText(file, txt);
                rows.Add(new[] { "0", "Public key of " + k.Name, System.IO.Path.GetFileName(file) + " - send this file; it's safe to share", "Fingerprint " + EcKeys.Fingerprint(Convert.FromBase64String(k.Pub)) + " - read it out to them once so they know it's yours.", "w", "show:" + file });
                rows.Add(new[] { "3", "Copy as text", "the same, to paste into an email or chat", "", "w", "copy:" + txt });
            }
            else if (what == "backup")
            {
                string pass = FileCrypt.NewCode(), file = FileCrypt.FreeName(CertKeys.OutDir, new string(k.Name.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-').ToArray()).Trim('-') + "-key-backup.adeebo");
                System.IO.File.WriteAllBytes(file, EcKeys.BackupBytes(k, pass)); Program.Log("P-384 key backup written");
                rows.Add(new[] { "0", "Backup", System.IO.Path.GetFileName(file) + " - copy it somewhere safe", "", "w", "show:" + file });
                rows.Add(new[] { "1", "Recovery passphrase", pass, "Save it in your password manager now - AdeeboMeter doesn't keep it. Restore on a new PC with Open an encrypted file.", "k", "copy:" + pass });
            }
            else if (what == "del")
            {
                if (AskCard.Show(this, L.T("Delete this key from Windows?") + "\n\n" + k.Name + "\n\n" + L.T("Files encrypted to it can't be opened afterwards, unless you have a backup. This can't be undone."), "AdeeboMeter", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return null;
                rows.Add(new[] { EcKeys.Delete(k) ? "0" : "2", "Deleted", k.Name, "", "w" }); rows.AddRange(CertKeys.MyKeys());
            }
            return rows;
        }
        // a code or passphrase made for you: shown on screen once - never in Copy, Save, or the result kept for this session
        // bug-hunt L-103: a box is found by what it asks (its hint), never by its position - and an empty slot is skipped
        void Prefill(string id, string hintStart, string value)
        {
            var t = Tools2().FirstOrDefault(z => z.Id == id); if (t == null) return;
            int i = Array.FindIndex(t.Inputs, h => h.StartsWith(hintStart, StringComparison.OrdinalIgnoreCase));
            if (i >= 0 && i < tbBoxes.Count && tbBoxes[i] != null) tbBoxes[i].Box.Text = value;
        }
        static bool IsSecretRow(string[] r) { return r.Length > 4 && r[4] == "k"; }
        static readonly char[] Colon = { ':' };
        void RowAction(string act)
        {
            if (tbBusy) return;
            if (act.StartsWith("tool:", StringComparison.Ordinal) || act.StartsWith("run:", StringComparison.Ordinal) || act.StartsWith("guide:", StringComparison.Ordinal) || act.IndexOf(':') < 0) { FixGo(act); return; }   /* 28 Nov: "the tool that digs deeper" */
            if (act.StartsWith("key:", StringComparison.Ordinal))
            {
                var p = act.Split(':');
                if (p.Length == 4 && p[2] == "ec" && p[1] == "backup")
                {
                    // the backup stretches the passphrase (600,000 rounds) - off the window's thread, so the window never freezes
                    string kn = p[3]; tbRun0 = new Toolkit.Run { Status = "Making the encrypted backup..." }; tbRows = null; tbBusy = UiActivity.ToolRunning = true; tbCanvas.AutoScrollPosition = Point.Empty; tbCanvas.Invalidate();
                    new System.Threading.Thread(() =>
                    {
                        List<string[]> r;
                        try { r = EcAction("backup", kn); }
                        catch (Exception e) { if (!(e is System.IO.IOException || e is UnauthorizedAccessException || e is System.Security.Cryptography.CryptographicException)) throw; r = new List<string[]> { new[] { "2", "Backup", e.Message, "", "w" } }; }
                        try { BeginInvoke((Action)delegate { tbRows = r ?? new List<string[]>(); tbAt = DateTime.Now; tbBusy = UiActivity.ToolRunning = false; tbCanvas.Invalidate(); }); } catch (InvalidOperationException) { tbBusy = UiActivity.ToolRunning = false; }
                    }) { IsBackground = true, Name = "key backup" }.Start();
                    return;
                }
                if (p.Length == 4 && p[2] == "ec") { tbRows = EcAction(p[1], p[3]); if (tbRows != null) { tbAt = DateTime.Now; tbCanvas.AutoScrollPosition = Point.Empty; tbCanvas.Invalidate(); } return; }
                if (p.Length != 3) return; string thumb = p[2];
                List<string[]> res;
                if (p[1] == "pub") res = CertKeys.PublicKey(thumb);
                else if (p[1] == "backup") res = CertKeys.Backup(thumb);
                else if (p[1] == "del")
                {
                    var name = CertKeys.Mine().Where(c => c.Thumbprint == thumb).Select(CertKeys.NameOf).FirstOrDefault(); if (name == null) return;
                    if (AskCard.Show(this, L.T("Delete this key from Windows?") + "\n\n" + name + "\n\n" + L.T("Files encrypted to it can't be opened afterwards, unless you have a backup. This can't be undone."), "AdeeboMeter", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    res = new List<string[]> { new[] { CertKeys.Delete(thumb) ? "0" : "2", "Deleted", name, "", "w" } };
                    res.AddRange(CertKeys.MyKeys());
                }
                else return;
                tbRows = res; tbAt = DateTime.Now; tbCanvas.AutoScrollPosition = Point.Empty; tbCanvas.Invalidate();
                return;
            }
            if (act.StartsWith("restorekey:", StringComparison.Ordinal))
            {
                // AM-CG-239: the key store only changes on this press, with the fingerprint already in front of you
                string file = act.Substring(11), code = tbSel == "decrypt" ? Inputs()[1] : "";
                if (code.Trim() == "") { tbRows = new List<string[]> { Row5("2", "Recovery passphrase", "type it in the Code box again, then press Restore this key", "", "w") }; tbCanvas.Invalidate(); return; }
                var run = new Toolkit.Run { Status = "Restoring the key..." }; tbRun0 = run; tbBusy = UiActivity.ToolRunning = true; tbCanvas.Invalidate();
                new System.Threading.Thread(() =>
                {
                    List<string[]> r = new List<string[]>();
                    try
                    {
                        if (run.Stop) throw new OperationCanceledException();   /* AM-CG-241: Stop before the key store changes means nothing changes */
                        EcKeys.Key k; using (var i = System.IO.File.OpenRead(file)) k = EcKeys.Restore(i, code);
                        r.Add(new[] { "0", "Key restored", k.Name + " is back in My keys (EC P-384, kept by Windows) · fingerprint " + EcKeys.Fingerprint(Convert.FromBase64String(k.Pub)), "", "w" });
                    }
                    catch (OperationCanceledException) { r.Add(Row5("1", "Restore", "stopped - nothing was added", "", "w")); }
                    catch (Exception e) { if (!(e is System.IO.IOException || e is UnauthorizedAccessException || e is System.Security.Cryptography.CryptographicException)) throw; r.Add(new[] { "2", "Restore", e.Message, "", "w" }); }
                    try { BeginInvoke((Action)delegate { tbRows = r; tbAt = DateTime.Now; tbBusy = UiActivity.ToolRunning = false; tbCanvas.Invalidate(); }); } catch (InvalidOperationException) { tbBusy = UiActivity.ToolRunning = false; }
                }) { IsBackground = true, Name = "key restore" }.Start();
                return;
            }
            if (act.StartsWith("recip:", StringComparison.Ordinal))
            {
                // AM-CG-223: a changed recipient key is only used once you've said yes with its fingerprint in front of you
                var p = act.Split(Colon, 3); if (p.Length != 3) return; string who = p[2], fp = CertKeys.PendPrint(who);
                if (fp == null) return;
                if (p[1] == "keep")
                {
                    if (AskCard.Show(this, L.T("Use the new key for") + " " + who + "?\n\n" + L.T("New:") + " " + fp + "\n" + L.T("Now:") + " " + CertKeys.UsedPrint(who) + "\n\n" + L.T("Only say yes if you read this fingerprint together with them (a call, or in person). Files you encrypt for them afterwards use the new key."), "AdeeboMeter", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                    try { CertKeys.ConfirmPending(who); } catch (Exception e) { if (!(e is System.IO.IOException || e is UnauthorizedAccessException || e is System.Security.Cryptography.CryptographicException)) throw; Program.Log("recipient confirm: " + e.Message); }
                }
                else CertKeys.DropPending(who);
                tbRows = CertKeys.Recipients("", ""); tbAt = DateTime.Now; tbCanvas.AutoScrollPosition = Point.Empty; tbCanvas.Invalidate();
                return;
            }
            if (act.StartsWith("exfill:", StringComparison.Ordinal)) { FillExample(act.Substring(7)); return; }
            if (act.StartsWith("qr:", StringComparison.Ordinal)) { ShowQr(act.Substring(3)); return; }
            if (act.StartsWith("tool:", StringComparison.Ordinal))
            {
                var p = act.Substring(5).Split(PipeSep, 2); OpenTool(p[0]);
                if (p.Length > 1 && tbBoxes.Count > 0 && tbBoxes[0] != null) { tbBoxes[0].Box.Text = p[1]; if (p[0] == "samplelab" && !tbBusy) StartTool(); }   /* a sample opens straight away */
                return;
            }
            if (act.StartsWith("walk:", StringComparison.Ordinal))
            {
                SelectTool("snmpwalk"); if (tbBoxes.Count > 2) tbBoxes[2].Box.Text = act.Substring(5);
                if (snmpDev != "" || tbBoxes[0].Box.Text != "") StartTool(); else tbBoxes[0].Box.Focus();
            }
            else if (act.StartsWith("revoke:", StringComparison.Ordinal))
            {
                // runs on press, then its rows replace the "not checked" row in the same result
                if (tbBusy) return;   /* one tool at a time */
                string hp = act.Substring(7), sni = ""; int bar = hp.IndexOf('|'); if (bar >= 0) { sni = hp.Substring(bar + 1); hp = hp.Substring(0, bar); }
                int c = hp.LastIndexOf(':'), port; if (c < 0 || !int.TryParse(hp.Substring(c + 1), out port)) return;
                string host = hp.Substring(0, c); var rows0 = tbRows; string sel = tbSel; if (rows0 == null) return;
                tbBusy = UiActivity.ToolRunning = true; var run = new Toolkit.Run { Status = "Asking the certificate authority..." }; tbRun0 = run; tbRun.Text = AdeeboMeter.L.T("Stop"); tbCanvas.Invalidate();
                Task.Factory.StartNew(() =>
                {
                    /* review 1.1.6 U3 #10: Stop answers at once - the lookup can't be cut short, so its late answer is dropped */
                    List<string[]> got; try { var rt = Task.Factory.StartNew(() => Toolkit.Revocation(host, port, sni), TaskCreationOptions.LongRunning); while (!rt.Wait(200)) if (run.Stop) break; got = run.Stop ? null : rt.Result; } catch (Exception e) { got = Bad((e is AggregateException && e.InnerException != null ? e.InnerException : e).Message); }
                    if (got == null) { try { BeginInvoke((Action)delegate { if (run.LetGo) return; /* 19 Dec (T11-2): let go after Stop - its late ending never touches the next run */ tbBusy = UiActivity.ToolRunning = false; tbRun.Text = AdeeboMeter.L.T("Run"); tbCanvas.Invalidate(); }); } catch (InvalidOperationException) { tbBusy = false; } return; }
                    try { BeginInvoke((Action)delegate { if (run.LetGo) return; /* 19 Dec (T11-2): let go after Stop - its late ending never touches the next run */ tbBusy = UiActivity.ToolRunning = false; tbRun.Text = AdeeboMeter.L.T("Run"); if (tbSel == sel && tbRows == rows0) { var n = new List<string[]>(); foreach (var o in rows0) { if (o.Length > 5 && o[5] == act) n.AddRange(got); else n.Add(o); } tbRows = n; PrevRun l; if (tbLast.TryGetValue(sel, out l)) l.Rows = n; } tbCanvas.Invalidate(); }); } catch { tbBusy = UiActivity.ToolRunning = false; BuddyReact.Clear("sweaty"); }
                }, TaskCreationOptions.LongRunning);
            }
            else if (act.StartsWith("fix:", StringComparison.Ordinal)) SecFix(act.Substring(4));
            else if (act.StartsWith("copy:", StringComparison.Ordinal)) { try { Program.CopySecret(act.Substring(5)); tbCopied = DateTime.Now; } catch (Exception ce) { CopyFailed(ce); } tbCanvas.Invalidate(); }
            else if (act == "ps:")
            {
                // an empty PowerShell window - you paste the command; nothing is typed or run for you
                try { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoLogo -NoExit") { UseShellExecute = false, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })) { } }
                catch (Exception e) { Program.Log("open powershell: " + e.Message); }
            }
            else if (act.StartsWith("show:", StringComparison.Ordinal))
            {
                try { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,\"" + act.Substring(5) + "\"") { UseShellExecute = false })) { } }
                catch (Exception e) { Program.Log("show file: " + e.Message); }
            }
            else if (act.StartsWith("open:", StringComparison.Ordinal))
            {
                try
                {
                    string dir = act.Substring(5); System.IO.Directory.CreateDirectory(dir);
                    using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + dir + "\"") { UseShellExecute = false })) { }
                }
                catch (Exception e) { Program.Log("open mib folder: " + e.Message); }
            }
        }
        // Save: only where you choose, only when you press it - .txt as Copy gives it, or .csv for a spreadsheet
        void SaveResult()
        {
            if (Examples.IsExample(tbRows)) return;   /* made-up data is never saved */
            var t = Tools2().First(x => x.Id == tbSel); bool csvOk = tbRows != null;
            using (var d = new SaveFileDialog { Title = "Save the result", Filter = csvOk ? "Text (*.txt)|*.txt|CSV for Excel (*.csv)|*.csv" : "Text (*.txt)|*.txt", FileName = "AdeeboMeter-" + t.Id + "-" + tbAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), OverwritePrompt = true, AddExtension = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    bool csv = csvOk && d.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
                    System.IO.File.WriteAllText(d.FileName, csv ? ResultCsv() : ResultText(), new System.Text.UTF8Encoding(true));
                    tbSaved = DateTime.Now; tbCanvas.Invalidate();
                }
                catch (Exception e) { Program.Log("save result: " + e.Message); AskCard.Show(this, "Couldn't save: " + e.Message, "AdeeboMeter"); }
            }
        }
        DateTime tbSaved;
        string ResultCsv()
        {
            Func<string, string> q = v => { v = v ?? ""; var lead = new string(v.SkipWhile(ch => char.IsWhiteSpace(ch) || char.IsControl(ch) || ch == '\u200b' || ch == '\ufeff').ToArray());   /* 19 Dec (T1-5): every Unicode space first, as Cv does */ if (lead.Length > 0 && "=+-@".IndexOf(lead[0]) >= 0 || v.Length > 0 && v[0] == '\t') v = "'" + v; return "\"" + v.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\""; };   /* a leading = + - @ can't become a formula */
            var sb = new System.Text.StringBuilder(); char sp = CsvSep; sb.AppendLine("Level" + sp + "Item" + sp + "Value" + sp + "Notes");
            foreach (var o in tbRows.Where(x => !IsSecretRow(x)))
            {
                int lv; int.TryParse(o[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv);
                string word = lv == 2 || lv == 7 ? "problem" : lv == 1 ? "warning" : lv == 0 ? "ok" : "info";
                sb.Append(q(word)).Append(sp).Append(q(o.Length > 1 ? ShareCell(o[1]) : "")).Append(sp).Append(q(o.Length > 2 ? ShareCell(o[2]) : "")).Append(sp).Append(q(o.Length > 3 ? ShareCell(o[3]) : "")).AppendLine();
            }
            return sb.ToString();
        }
        // the result as plain text, for a ticket or a chat - built only when you press Copy; nothing is saved
        // a box's name without its hint: "How many (10-2000)" stays whole, "Target - e.g. x" becomes "Target"
        internal static string BoxLabel(string hint) { int d = hint.IndexOf(" - ", StringComparison.Ordinal); return (d > 0 ? hint.Substring(0, d) : hint).Trim(); }
        string ResultText()
        {
            if (Examples.IsExample(tbRows)) return "";   /* made-up data is never copied */
            var sb = new System.Text.StringBuilder(); var t = Tools2().First(x => x.Id == tbSel);
            sb.AppendLine("AdeeboMeter " + Program.Version + " · " + t.Title + " · " + tbAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            var a = tbShown ?? Inputs(); for (int i = 0; i < t.Inputs.Length && i < 4; i++) if (t.Inputs[i] != "" && a[i] != "" && !t.Inputs[i].StartsWith("Shared secret", StringComparison.Ordinal) && !t.Inputs[i].StartsWith("Password", StringComparison.Ordinal) && !t.Inputs[i].StartsWith("Community", StringComparison.Ordinal) && !t.Inputs[i].StartsWith("Code", StringComparison.Ordinal)) sb.AppendLine(BoxLabel(t.Inputs[i]) + ": " + ShareCell(a[i]));
            sb.AppendLine();
            if (tbSel == "mtu" && mtuHops != null) foreach (var h in mtuHops) sb.AppendLine(("hop " + h.N).PadRight(8) + (h.Ip == "" ? "*" : h.Ip).PadRight(40) + (h.Mtu > 0 ? h.Mtu + "  " + h.MtuNote : h.MtuNote));
            if (tbSel == "mtr" && mtrHops != null)
            {
                sb.AppendLine("hop     router                                   loss  sent  avg   best  worst  jitter");
                foreach (var h in mtrHops) { double loss = h.Sent > 0 ? 100.0 * h.Lost / h.Sent : 0, avg = h.Sent - h.Lost > 0 ? h.Sum / (h.Sent - h.Lost) : double.NaN; sb.AppendLine(h.N.ToString(CultureInfo.InvariantCulture).PadRight(8) + (h.Ip == "" ? "*" : h.Ip).PadRight(40) + (loss.ToString("0", CultureInfo.InvariantCulture) + "%").PadLeft(5) + h.Sent.ToString(CultureInfo.InvariantCulture).PadLeft(6) + PathTools.F(avg).PadLeft(6) + PathTools.F(h.Best).PadLeft(6) + PathTools.F(h.Worst).PadLeft(7) + PathTools.F(h.Jit).PadLeft(8)); }
                sb.AppendLine();
            }
            if (tbRows != null)
                foreach (var o in tbRows.Where(x => !IsSecretRow(x)))
                {
                    if (o[0] == "6" || o[0] == "7" || o[0] == "8") { sb.AppendLine((o[0] == "7" ? "! " : "  ") + ShareCell(o[2])); continue; }   /* table lines, as they are */
                    string lv = o[0] == "2" ? "[!!] " : o[0] == "1" ? "[!]  " : o[0] == "0" ? "[ok] " : "     ";
                    sb.AppendLine(lv + (o[1] == "" ? "" : ShareCell(o[1]) + ": ") + ShareCell(o[2]));
                    if (o.Length > 3 && o[3] != "") sb.AppendLine("      " + ShareCell(o[3]));
                }
            return sb.ToString();
        }
        readonly Dictionary<string, PrevRun> tbPrev = new Dictionary<string, PrevRun>(), tbLast = new Dictionary<string, PrevRun>();   /* the run before, per tool - this session only, never saved */
        static List<string[]> OnlineOff() { var r = new List<string[]>(); r.Add(Row5("3", "Online lookups", "off, and this tool needs them. Turn them on in Settings › Privacy & online lookups, or with the link below", "", "u")); return r; }
        static string[] Row5(params string[] a) { return a; }
        static List<string[]> Bad(string msg) { return new List<string[]> { new[] { "2", "Input", msg, "", "u" } }; }
        static string Host(string s) { s = (s ?? "").Trim(); Uri u; if (s.StartsWith("http", StringComparison.OrdinalIgnoreCase) && s.Contains("://") && Uri.TryCreate(s, UriKind.Absolute, out u)) return u.Host; int c = s.IndexOf('/'); return c > 0 ? s.Substring(0, c) : s; }

        // the plain iperf3 controls become iperf3 options; anything typed under Advanced comes last
        static string IperfOpts(string[] a)
        {
            string adv = " " + (a[3] ?? "").Trim() + " ", al = adv.ToLowerInvariant();
            // -t20, -t 20 and --time=20 all count (iperf3 accepts each)
            bool advDir = System.Text.RegularExpressions.Regex.IsMatch(al, @"\s(-r|--reverse|--both)(\s|$)"), advTime = System.Text.RegularExpressions.Regex.IsMatch(al, @"\s(-t|--time)(\s|=|\d)");
            string d = (a[1] ?? "").Trim().ToLowerInvariant(), o;
            if (advDir) o = "";
            else if (d.StartsWith("down", StringComparison.Ordinal) || d == "-r") o = "-R";
            else if (d.StartsWith("up", StringComparison.Ordinal) || d == "" && adv.Trim() != "") o = "";
            else if (d == "" || d == "both" || d == "--both" || d == L.T("both").ToLowerInvariant()) o = "--both";   /* the box's hint says it in the app's language */
            else return null;   /* a word we don't know - say so rather than guess a direction */
            int sec; if (!advTime && int.TryParse(a[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out sec)) o += " -t " + Math.Max(1, Math.Min(60, sec));
            return (o + adv).Trim();
        }
        // how long a run takes, said before Run is pressed
        static string Duration(string id, string[] a)
        {
            int n, m;
            switch (id)
            {
                case "mtu": return "a few seconds to trace, then about 12 small pings per hop you measure";
                case "dnsrace": return "10-20 seconds for five servers (21 lookups each); longer if a server is slow";
                case "hotel": return "about 10 seconds, up to 20 on a slow network";
                case "whats": return "10-20 seconds - it re-tests what's out of date";
                case "gpn": return "about 30 seconds: a trace, then 5 pings per router on the way";
                case "console": if (!int.TryParse(a.Length > 2 ? a[2] : "", out n)) n = 30; n = Math.Max(10, Math.Min(120, n)); return n + " seconds";
                case "sixmonths": case "month": return "a few seconds to read History";
                case "roast": case "therapy": case "letter": return "a few seconds to read History - nothing is measured or sent";
                case "twamp": if (!int.TryParse(a.Length > 1 ? a[1] : "", out n)) n = 100; n = Math.Max(10, Math.Min(1000, n)); return n >= 600 ? "about " + (n / 600) + " min (" + n + " packets, 10 a second)" : "about " + Math.Max(1, n / 10) + " s (" + n + " packets, 10 a second)";
                case "mtr": if (!int.TryParse(a[1], out n)) n = 1; n = Math.Max(1, Math.Min(60, n)); return n + (n == 1 ? " minute" : " minutes") + ", after 5-30 seconds to find the path";
                case "rlisten": case "discover": if (!int.TryParse(a[0], out n)) n = 60; return Math.Max(10, Math.Min(120, n)) + " seconds";
                case "ping": if (!int.TryParse(a[1], out n)) n = 50; if (!int.TryParse(a[2], out m)) m = 200; n = Math.Max(10, Math.Min(2000, n)); m = Math.Max(20, Math.Min(5000, m)); return RunSecs(n * m / 1000) + " if it answers - up to " + RunSecs(n * Math.Max(m, 1000) / 1000) + " if it doesn't";
                case "tcpping": if (!int.TryParse(a[1], out n)) n = 20; return RunSecs(Math.Max(1, Math.Min(500, n)));
                case "httptime": if (!int.TryParse(a[1], out n)) n = 5; return "about " + RunSecs(Math.Max(1, Math.Min(50, n))) + ", longer for a slow site";
                case "iperf":
                    {
                        // from the options that will really run: both directions are two tests, each its seconds plus any -O
                        var o = IperfOpts(a); if (o == null) return "- first type both, upload or download as the direction";
                        var po = Toolkit.ParseOpts(o);   /* the same reading the run uses - attached -O3 / -t20 included */
                        return "about " + RunSecs((po.Both ? 2 : 1) * (po.Secs + po.Omit) + 2);
                    }
                case "sweep": return "about 20 seconds, never more than 90";
                case "bloat": return "about 30 seconds (idle, 10 s download, 10 s upload)";
                case "join": case "dot1x": case "icmpexplain": case "samplelab": case "dhcpreplay": case "rareplay": case "eapreplay": return "a few seconds - nothing is sent";
                case "certcmp": return "a few seconds - one TLS handshake to the site";
                case "https": return "a few seconds - two short handshakes (no HTTP request); revocation adds up to 10 s when it is on in Settings";
                case "chain": return "a second - all on this PC";
                case "radiuslab": return "up to 4 seconds - one Access-Request, then one TACACS+ connection test";
                case "smtppath": return "usually a few seconds; up to about a minute if a mail server stalls - one DNS question, then a short SMTP conversation with the top 2 mail servers (stops before sending)";
                case "keys": case "newkey": case "recipients": case "certmatch": case "csrmake": case "selfsigned": return "a few seconds - nothing is sent";
                case "encrypt": case "decrypt": return "a second or two to make the key from the code, then about as long as copying the file - nothing is sent";
                case "certlive": return "a few seconds - one TLS handshake to the server";
                case "gamecompare": return "about " + GameCompare.Samples + " seconds - one probe a second to each of the game's servers (up to 8)";
                case "vpn": return "a few seconds - 7 pings to the VPN's own DNS server";
                case "udpmtu": return "about 10-20 seconds · about 12 sizes, two small tries each, to the one target";
                case "speedtest": return a.Length > 0 && (a[0].Trim() == "list") ? "instant - nothing is sent" : a.Length > 0 && a[0].Trim() == "check" ? "about a minute - 1 KB from each server" : "about 20 seconds · up to " + SpeedTest.MaxDownMB + " MB down and " + SpeedTest.MaxUpMB + " MB up - nothing runs until you press Run";
                case "ispreport": return (int.TryParse(a.Length > 1 ? a[1].Trim() : "", out m) && (m == 1 || m == 5) ? m : 2) + " min of measuring, plus about 30 seconds to trace and name the routers";
                case "dscp": if (!int.TryParse(a[2], out n)) n = 20; return RunSecs(Math.Max(1, Math.Min(200, n)) / 2 + 1);
                case "snmptraffic": return "about 10 seconds (two readings 5 seconds apart)";
                case "snmpwalk": return "a second to a minute - stops at 2,000 values";
                case "snmpsnap": return "up to 3 minutes on a big switch";
                case "mysites": return "a few seconds per pinned site";
                case "tidy": return "up to a minute with a big temp folder";
                case "unwanted": return "about 20 seconds";
                case "manyports": return "up to 2 seconds per port";
                case "allips": return "up to 2 seconds per address";
                case "rdpcheck": case "ldapcheck": case "nbname": return "a few seconds";
                case "svcfail": return "a few seconds";
                case "printer": return "a few seconds (a printer that doesn't answer adds about 4)";
                case "icmpb": { if (!int.TryParse(a[1], out n)) n = 10; n = Math.Max(1, Math.Min(1000, n)); var mg = System.Text.RegularExpressions.Regex.Match(a[2] ?? "", @"(?:every|gap)\s*=?\s*(\d{1,5})"); int gp = mg.Success ? Math.Max(100, int.Parse(mg.Groups[1].Value, CultureInfo.InvariantCulture)) : 1000; return RunSecs(n * gp / 1000 + 1); }
                case "udpsend": if (!int.TryParse(a[2], out n)) n = 1; return RunSecs(Math.Max(1, Math.Min(1000, n)) / 10 + 1);
                case "cloud": case "owners": case "ret": return "about 20-40 seconds";
                case "asexplore": return "about 5-10 seconds";
                case "ping6": return "about 10-30 seconds";
                case "mypc": return "about 30-60 seconds";
                case "pcsecure": return "about 10-20 seconds";
                case "handles": return "about 25 seconds"; case "disklat": return "about 30 seconds";
                case "space": return "up to 20 seconds on a big disk";
                case "teams": return "about 10 seconds";
                case "mibs": return "a moment - the first search after you add MIB files reads them once (a minute or two)";
                default: return "a few seconds";
            }
        }
        static readonly char[] LabelStops = { ':', '(' };
        static string RunSecs(int s) { return s < 90 ? s + " seconds" : (s + 30) / 60 + " minutes"; }
        // words people type for a tool that its own text doesn't use
        // everyday words -> the tools they mean, best first (ids, not more words - so "wifi" finds the Wi-Fi tool, not every page that says "speed")
        static readonly Dictionary<string, string> Synonyms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "raid", "raid" }, { "sla", "sla" }, { "uptime", "uptime sla board" }, { "downtime", "sla" }, { "nines", "sla" }, { "bitrate", "stream" }, { "obs", "obs golive stream" }, { "twitch", "golive stream" }, { "streamer", "stream" },
            { "lte", "cellular" }, { "5g", "cellular" }, { "4g", "cellular" }, { "fresnel", "linkbudget" }, { "dbm", "linkbudget" }, { "microwave", "linkbudget" }, { "wildcard", "wildcard" }, { "acl", "wildcard" },
            { "bdp", "bdp" }, { "window", "bdp" }, { "e1", "tdm" }, { "t1", "tdm" }, { "timeslot", "tdm" }, { "units", "units" }, { "gib", "units" }, { "mib", "units snmpwalk mibs" }, { "battery", "ups battery" },
            { "calculator", "subnet bandwidth units plan" }, { "calc", "subnet bandwidth units plan" }, { "prefix", "v6split subnet" }, { "data", "datause" }, { "plan", "plan" },
            { "gpn", "gpn" }, { "exitlag", "gpn" }, { "booster", "gpn prematch" }, { "console", "console" }, { "playstation", "console" }, { "ps5", "console" }, { "xbox", "console" },
            { "month", "month sixmonths" }, { "review", "sixmonths month" }, { "monthly", "month" }, { "rush", "rushhour" }, { "sleep", "wakeup" }, { "lid", "wakeup" }, { "cap", "capfc" }, { "forecast", "capfc" },
            { "download", "dltime speedtest" }, { "ipv6", "ipv6score ping6 v6routers ip46" }, { "leak", "vpnleak" }, { "qr", "qr" }, { "phone", "qr" }, { "friend", "friend" }, { "spf", "smtppath dig" }, { "dkim", "smtppath dig" }, { "dmarc", "smtppath dig" }, { "roast", "roast" }, { "burn", "roast" }, { "grade", "roast" }, { "therapy", "therapy" }, { "story", "therapy" }, { "postmortem", "therapy" }, { "letter", "letter" }, { "complain", "letter ispreport" }, { "complaint", "letter ispreport" },
            { "bluetooth", "bluetooth" }, { "headset", "headset bluetooth usb" }, { "microphone", "camuse headset soundtest" }, { "webcam", "camuse usb" }, { "extension", "browserext" }, { "extensions", "browserext" }, { "charger", "charger battery" }, { "charging", "charger battery" }, { "woke", "woke wakeup" }, { "hz", "fullspeed edid" }, { "refresh", "fullspeed edid" }, { "conflict", "dupip" }, { "duplicate", "dupip" },
            { "wifi", "roams dhcp arp" }, { "wi-fi", "roams dhcp arp" }, { "wireless", "roams" }, { "roaming", "roams" }, { "slow", "speedtest lag bloat ping mtr" }, { "speed", "speedtest iperf bloat cloud" },
            { "bandwidth", "iperf bloat" }, { "throughput", "speedtest iperf" }, { "lag", "ping bloat mtr snmplag" }, { "lacp", "snmplag" }, { "etherchannel", "snmplag" }, { "portchannel", "snmplag" }, { "bond", "snmplag" }, { "vlan", "snmpvlan" }, { "trunk", "snmpvlan snmplag" }, { "poe", "snmppoe" }, { "mac", "snmpmac arp" }, { "toner", "snmpprn" }, { "ups", "ups snmpups" }, { "snapshot", "netsnap snmpsnap beforeafter" }, { "latency", "ping tcpping bloat mtr" }, { "jitter", "ping twamp" }, { "drops", "ping mtr roams" }, { "loss", "ping mtr twamp" },
            { "traceroute", "mtr mtu ret" }, { "tracert", "mtr mtu ret" }, { "trace", "mtr mtu ret" }, { "pathping", "mtr" }, { "nslookup", "dig" }, { "dns", "dig doh dnsrules hosts dnscmp" },
            { "cert", "certs certfile chain https http" }, { "certificate", "https certfile chain http certs pfx csr" }, { "ssl", "https certs http" }, { "https", "https http httptime" }, { "chain", "chain https certcmp" }, { "intermediate", "chain https" }, { "padlock", "https chain" }, { "cipher", "https" }, { "tls", "https http" }, { "web", "http httptime proxy" },
            { "switch", "snmpif snmplldp snmp" }, { "router", "gateway snmp hairpin" }, { "printer", "snmpprn discover arp sweep" }, { "devices", "inventory sweep arp snmp" }, { "scan", "sweep" },
            { "ip", "subnet arp dhcp allips" }, { "lease", "dhcp" }, { "vpn", "vpn overlap route proxy dnsrules" }, { "encrypt", "encrypt decrypt recipients" }, { "decrypt", "decrypt encrypt" }, { "adeebo", "decrypt encrypt" }, { "p7m", "decrypt encrypt" }, { "key", "keys newkey csrmake certmatch" }, { "keys", "keys newkey" }, { "self-signed", "selfsigned" }, { "selfsigned", "selfsigned" }, { "backup", "backup keys" }, { "join", "join dot1x dhcpreplay" }, { "rogue", "dhcpreplay rareplay" }, { "radius", "radius radiuslab tacacs" }, { "pcap", "dhcpreplay rareplay icmpexplain samplelab" }, { "capture", "dhcpreplay rareplay icmpexplain samplelab" }, { "mx", "smtppath dig" }, { "inspection", "certcmp" }, { "email", "mail" }, { "smtp", "smtppath mail" }, { "outlook", "mail http proxy" },
            { "time", "ntp clock timesrc" }, { "temperature", "snmpsens" }, { "fan", "snmpsens mibs" }, { "optic", "snmpsens mibs" }, { "sfp", "snmpsens mibs" }, { "interface", "snmpif" }, { "port", "port snmpif tcpping" },
            { "bgp", "owners" }, { "ospf", "rlisten" }, { "vrrp", "gateway rlisten" }, { "hsrp", "gateway rlisten" }, { "stp", "rlisten" }, { "lldp", "snmplldp rlisten" }, { "mdns", "discover" }, { "bonjour", "discover" }, { "upnp", "discover" }, { "llmnr", "discover nbname" },
            { "qos", "dscp" }, { "dscp", "dscp" }, { "bufferbloat", "bloat" }, { "storage", "space disk growth raid" }, { "crash", "crash" }, { "freeze", "crash bg" }, { "login", "auth radius tacacs" }, { "8021x", "auth" }, { "802.1x", "auth" }, { "packet", "icmpb udpsend tcpsend" }, { "craft", "icmpb udpsend tcpsend" }, { "udp", "udpsend" }, { "tcp", "tcpsend" }, { "icmp", "icmpb" }, { "df", "icmpb mtu" }, { "ttl", "icmpb" }, { "trap", "trap" }, { "netflow", "netflow" }, { "flow", "netflow" }, { "ipfix", "netflow" }, { "dhcp", "dhcpopt" }, { "option", "dhcpopt" }, { "stun", "stun" }, { "nat", "stun teams" }, { "public", "stun" }, { "curl", "httpreq remote" }, { "api", "httpreq" }, { "rest", "httpreq" }, { "post", "httpreq" }, { "netbios", "nbname" }, { "hostname", "nbname" }, { "name", "nbname" }, { "ssdp", "discover" }, { "wsd", "discover" }, { "ssh", "remote" }, { "scp", "remote" }, { "sftp", "remote" }, { "putty", "remote" }, { "telnet", "remote" }, { "pfx", "pfx" }, { "p12", "pfx" }, { "csr", "csr" }, { "pem", "certfile certconv" }, { "der", "certconv certfile" }, { "hash", "hashf" }, { "sha256", "hashf" }, { "checksum", "hashf" }, { "md5", "hashf" }, { "jwt", "b64" }, { "base64", "b64" }, { "token", "b64" }, { "openssl", "certcmds" }, { "certutil", "certcmds" }, { "syslog", "syslog" }, { "wake", "wol wakeup" }, { "iperf", "iperf" }, { "rdp", "rdpcheck remote" }, { "ldap", "ldapcheck" }, { "ad", "ldapcheck dc manyports" }, { "kerberos", "ldapcheck" }, { "smb", "shares manyports" }, { "share", "shares friend qr" }, { "nas", "shares" }, { "service", "svcfail" }, { "services", "board svcfail" }, { "clean", "tidy" }, { "cleanup", "tidy" }, { "temp", "tidy" }, { "junk", "tidy" }, { "recycle", "tidy" }, { "ports", "manyports" }, { "compare", "beforeafter twopc dnscmp" }, { "before", "beforeafter" }, { "after", "beforeafter" }, { "sites", "mysites" }, { "watchlist", "mysites" }, { "arp", "arpwho" }, { "broker", "marketopen" }, { "market", "marketopen" }};
        Panel BuildToolboxPage()
        {
            toolboxPage = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Visible = false };
            return toolboxPage;
        }
        // built the first time it's shown, so opening the engineer view stays fast
        void EnsureToolbox()
        {
            if (tbCanvas != null) return;
            var osw = System.Diagnostics.Stopwatch.StartNew(); try { EnsureToolbox2(); } finally { Program.Log("toolbox opened in " + osw.ElapsedMilliseconds + " ms"); }
        }
        void EnsureToolbox2()
        {
            toolboxPage.SuspendLayout();
            var split = tbSplit = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Page };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Sc(290))); split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            // AM-CG-291: on a narrow window (or 150-200 %) the list gives way - never more than a third of the width, at least 170
            // 16 Nov fix: by question the list is hidden - its column stays 0 on a resize, or the page opens with an empty third on the left
            split.Resize += delegate { float want = ByQuestion ? 0 : Math.Max(Sc(170), Math.Min(Sc(290), split.ClientSize.Width / 3f)); if (Math.Abs(split.ColumnStyles[0].Width - want) > 1) split.ColumnStyles[0].Width = want; };
            tbList = new DB { Name = "tbList", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true, Margin = new Padding(0) };
            // the list works from the keyboard too: arrows move, Enter goes to the first box, Home/End, typing jumps to search.
            // hunters10 ML-1: KeyNav before Wire, so Tab leaves the list in one press instead of walking all ~230 tools
            tbList.KeyNav = true;
            tbList.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintTbList(e.Graphics); }; Wire(tbList);
            tbList.AccessibleName = L.T("Tools"); tbList.AccessibleRole = AccessibleRole.List;
            tbList.GotFocus += delegate { tbList.Invalidate(); }; tbList.LostFocus += delegate { tbList.Invalidate(); };
            tbList.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down) { e.Handled = true; MoveTool(1); }
                else if (e.KeyCode == Keys.Up) { e.Handled = true; if (tbVisible.IndexOf(tbSel) <= 0) tbSearch.Box.Focus(); else MoveTool(-1); }
                else if (e.KeyCode == Keys.PageDown) { e.Handled = true; MoveTool(8); }
                else if (e.KeyCode == Keys.PageUp) { e.Handled = true; MoveTool(-8); }
                else if (e.KeyCode == Keys.Home) { e.Handled = true; MoveTool(-9999); }
                else if (e.KeyCode == Keys.End) { e.Handled = true; MoveTool(9999); }
                else if (e.KeyCode == Keys.Enter) { e.Handled = true; e.SuppressKeyPress = true; var b0 = tbBoxes.FirstOrDefault(b => b != null); if (b0 != null) b0.Box.Focus(); else if (!tbBusy) StartTool(); }
            };
            tbList.KeyPress += delegate(object s, KeyPressEventArgs e) { if (!char.IsControl(e.KeyChar)) { e.Handled = true; tbSearch.Box.Focus(); tbSearch.Box.Text += e.KeyChar; tbSearch.Box.SelectionStart = tbSearch.Box.TextLength; } };
            var left = tbLeft = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Margin = new Padding(0) };
            // top bar: Network · Devices · This PC, and one search across all of them
            var topBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Page, Padding = new Padding(Sc(10), Sc(10), Sc(10), Sc(6)), WrapContents = true };
            tbChips = Sections.Select(sec => { var c = new PillButton(sec[1], PillButton.K.Chip) { Tag = sec[0], Margin = new Padding(0, Sc(3), Sc(8), 0) }; string id = sec[0]; c.Click += delegate { tbSearch.Box.Text = ""; ShowSection(id); }; return c; }).ToArray();
            foreach (var c in tbChips) { topBar.Controls.Add(c); tbClassic.Add(c); }
            tbSearch = new RoundBox(Sc(320), Draw.fInput, "Go to a tool - type ping, DNS, certificate, port, Wi-Fi...") { Margin = new Padding(Sc(16), 0, 0, 0) };
            tbSearch.Box.TextChanged += delegate
            {
                tbFilter = tbSearch.Box.Text.Trim(); tbList.AutoScrollPosition = Point.Empty; tbList.Invalidate();
                if (ByQuestion && !tbBusy) { if (tbFilter != "") { tbHome = true; tbBar.Visible = false; if (tbAssist != null) tbAssist.Visible = false; SyncTbPageHead(); } tbCanvas.AutoScrollPosition = Point.Empty; tbCanvas.Invalidate(); }   /* by question, results show in the page itself */
            };
            tbSearch.Box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; var first = ScopedMatches().FirstOrDefault(); if (first != null) { if (!tbBusy) tbSearch.Box.Text = ""; OpenTool(first.Id);   /* QA 29 Nov: like a click on it - a search left in the box kept the results list on screen */ if (tab != "toolbox") return; var b0 = tbBoxes.FirstOrDefault(b => b != null); if (b0 != null) b0.Box.Focus(); } }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; tbSearch.Box.Text = ""; }
                else if (e.KeyCode == Keys.Down && EveryTool && tbCanvas.ArrowStep != null) { e.SuppressKeyPress = true; tbCanvas.Focus(); tbCanvas.ArrowStep(Keys.Down); }   /* All tools: down from the box into the list */
                else if (e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; tbList.Focus(); MoveTool(tbVisible.IndexOf(tbSel) < 0 ? 0 : 1); }
            };
            topBar.Controls.Add(tbSearch);
            // by question, or the classic all-at-once list - remembered
            tbViewQ = new PillButton("By question", PillButton.K.Chip) { Margin = new Padding(Sc(14), Sc(3), Sc(4), 0) }; tbViewQ.Click += delegate { SetTbView("q"); };
            tbViewT = new PillButton("By topic", PillButton.K.Chip) { Margin = new Padding(0, Sc(3), Sc(4), 0) }; tbViewT.Click += delegate { SetTbView("topic"); };   /* 1.1.6: SNMP, DNS, DHCP... */
            tbViewL = new PillButton("All tools", PillButton.K.Chip) { Margin = new Padding(Sc(14), Sc(3), Sc(4), 0) }; tbViewL.Click += delegate { SetTbView("list"); };
            tbViewQ.Margin = new Padding(0, Sc(3), Sc(4), 0); topBar.Controls.Add(tbViewL); topBar.Controls.Add(tbViewQ); topBar.Controls.Add(tbViewT); topBar.SetFlowBreak(tbViewT, true);   /* All tools first (22 Nov) */
            // one click to the tools people reach for most - from any section
            var quick = new Label { Text = Kit.Sent("QUICK"), AutoSize = true, Font = Draw.fTiny, ForeColor = Theme.Muted, BackColor = Theme.Page, Margin = new Padding(Sc(2), Sc(13), Sc(8), 0) }; topBar.Controls.Add(quick); tbClassic.Add(quick);
            foreach (var q in QuickTools)
            {
                var qb = new PillButton(q[1], PillButton.K.Chip) { Tag = q[0], Margin = new Padding(0, Sc(6), Sc(8), 0) };
                qb.Click += delegate(object s2, EventArgs e2) { tbSearch.Box.Text = ""; OpenTool((string)((Control)s2).Tag); };
                topBar.Controls.Add(qb); tbClassic.Add(qb);
            }
            left.Controls.Add(tbList);
            var right = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Page, Margin = new Padding(0) };
            tbBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, Sc(60)), BackColor = Theme.Page, Padding = new Padding(Sc(10), Sc(12), Sc(8), Sc(6)), WrapContents = true };
            tbRun = new PillButton("Run", PillButton.K.Primary); tbRun.Click += delegate { if (tbBusy) { if (tbRun0 != null) { tbRun0.Stop = true; LetGoLater(tbRun0); } } else StartTool(); };
            for (int i = 0; i < tbPool.Length; i++)
            {
                var rb = new RoundBox(Sc(200), Draw.fInput, "") { Visible = false, Label = " " }; tbPool[i] = rb;
                rb.Box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (!tbBusy) StartTool(); } };
                rb.Box.TextChanged += delegate { if (tbRows == null && !tbBusy) tbCanvas.Invalidate(); else if (tbRows != null && !tbBusy && !tbInputsEdited && rb.Box.Focused) { tbInputsEdited = true; tbCanvas.Invalidate(); } };   /* the expected duration follows the inputs; 19 Dec (T77-1): a result under edited inputs says so */
                int bi = i; rb.Box.Enter += delegate { FillAssist(bi); };   /* the chips under the boxes follow the box you're in */
                tbBar.Controls.Add(rb);
            }
            // a sweep on a company network needs a deliberate tick - not a typed word
            tbSweepOk = new CheckBox { Text = AdeeboMeter.L.T("This is my own network, or I'm allowed to scan it"), AutoSize = true, Visible = false, FlatStyle = FlatStyle.Flat, Font = Draw.fBody, ForeColor = Theme.Ink, BackColor = Theme.Page, Margin = new Padding(0, Sc(24), Sc(14), 0), UseMnemonic = false };
            tbBar.Controls.Add(tbSweepOk);
            tbRun.Margin = new Padding(0, Sc(18), 0, 0);
            tbBar.Controls.Add(tbRun);
            // Example: what the result looks like - made-up data, clearly marked, nothing sent
            tbEx = new PillButton("Example", PillButton.K.Chip) { Action = true, Margin = new Padding(Sc(8), Sc(18), 0, 0) }; tbEx.Click += delegate { ShowExample(); };
            tbBar.Controls.Add(tbEx);
            tbCanvas = new DB { Name = "tbCanvas", Dock = DockStyle.Fill, BackColor = Theme.Page, AutoScroll = true };
            tbCanvas.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintTb(e.Graphics); }; Wire(tbCanvas); tbCanvas.MouseMove += delegate(object s2, MouseEventArgs e2) { IdxHover(e2.Location); }; tbCanvas.MouseLeave += delegate { IdxHover(new Point(-9999, -9999)); };
            tbHead = new DB { Name = "tbHead", Dock = DockStyle.Top, Height = Sc(100), BackColor = Theme.Page, Visible = false };
            tbHead.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintTbHead(e.Graphics); }; Wire(tbHead);
            BuildAssist();
            right.Controls.Add(tbCanvas); right.Controls.Add(tbAssist); right.Controls.Add(tbBar); right.Controls.Add(tbHead);
            split.Controls.Add(left, 0, 0); split.Controls.Add(right, 1, 0);
            // 2 Dec (Windows test: "Toolbox has no page header"): the same header as PC Care, Doctor, Outages, Streaming and Gamer -
            // icon, name, status line - on top of the page, above the search; a tool's own header (tbHead) takes over when one is open
            tbPageHead = new DB { Name = "tbPageHead", Dock = DockStyle.Top, Height = Sc(62), BackColor = Theme.Page };
            tbPageHead.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintTbPageHead(e.Graphics); }; Wire(tbPageHead);
            toolboxPage.Controls.Add(split); toolboxPage.Controls.Add(topBar); toolboxPage.Controls.Add(tbPageHead);
            toolboxPage.ResumeLayout(true);
            SelectTool(tbSel); ShowSection("net"); ThemeScrollbars(toolboxPage);
            toolboxPage.Resize += delegate { if (ByQuestion && tbSearch != null) { int want = TbSearchW(true); if (Math.Abs(tbSearch.Width - want) > 4) tbSearch.Width = want; } };
            ApplyTbView(); if (ByQuestion) ShowQuestions("");
        }
        void SelectTool(string id)
        {
            EnsureToolbox(); if (tbBusy) { if (id != tbSel) BusyNote(); return; }
            if (SnmpView(tbSel) && SnmpView(id) && tbBoxes.Count > 1 && IsSnmp(tbSel)) { snmpDev = tbBoxes[0].Box.Text.Trim(); snmpCred = tbBoxes[1].Box.Text.Trim(); }   /* switching SNMP tabs keeps the device you typed */
            var t = Tools2().FirstOrDefault(x => x.Id == id) ?? Tools2()[0];
            if (t.Id != tbSel && tbCanvas != null) tbCanvas.AutoScrollPosition = Point.Empty;   /* AM-CG-104: a different tool starts at its top, not where the last one was scrolled */
            tbHome = false; tbBar.Visible = true; if (tbHead != null) { tbHead.Visible = ByQuestion; tbHead.Invalidate(); } SyncTbPageHead(); if (tbSection != SectionOf(t) && SectionOf(t) != "health") { tbSection = SectionOf(t); foreach (var c in tbChips) c.Selected = (string)c.Tag == tbSection; foreach (var o in Tools2().Where(z => SectionOf(z) == tbSection)) tbOpen.Add(o.Group); } tbSel = t.Id; tbRows = null; tbRun0 = null; tbTitle = t.Title; tbRowsKey = ""; tbAward = "";
            tbInputsEdited = false; tbShown = null; PrevRun last; if (tbLast.TryGetValue(t.Id, out last)) { tbRows = last.Rows; tbAt = last.At; tbRowsKey = last.Inputs; tbShown = last.Shown; }   /* coming back shows the last result */
            // three input boxes made once and reused - switching tools creates no new windows
            tbBar.SuspendLayout(); tbBoxes.Clear();
            for (int i = 0; i < tbPool.Length; i++)
            {
                var rb = tbPool[i]; string inp = i < t.Inputs.Length ? t.Inputs[i] : "";
                rb.Box.Text = "";
                if (inp == "") { rb.Visible = false; if (i < t.Inputs.Length) tbBoxes.Add(null); continue; }
                bool secret = SecretInput(inp);   /* never shown, never saved, never logged */
                if (rb.Box.UseSystemPasswordChar != secret) rb.Box.UseSystemPasswordChar = secret;
                // the name stays above the box while you type; the example stays inside until you do
                int dash = inp.IndexOf(" - ", StringComparison.Ordinal); string lab = dash > 0 ? inp.Substring(0, dash) : inp, cue = dash > 0 ? inp.Substring(dash + 3) : "";
                if (cue == "" && lab.Length > 34) { cue = lab; int sp = lab.IndexOfAny(LabelStops); lab = sp > 0 ? lab.Substring(0, sp).Trim() : "Input"; }
                lab = L.T(lab); cue = L.T(cue);   /* in French when it's there (the box's meaning, rb.Tag, stays the English key) */
                rb.Label = lab; rb.Cue = cue; rb.Tag = inp; rb.Box.AccessibleName = lab;
                rb.Width = Math.Min(Sc(380), Math.Max(Sc(180), Math.Max(TextRenderer.MeasureText(cue, Draw.fInput).Width + Sc(34), TextRenderer.MeasureText(lab, Draw.fSmall).Width + Sc(10))));   /* wide enough to show the whole hint */
                rb.Visible = true; tbBoxes.Add(rb);
            }
            if (tbTarget == "" && destBox.Box.Text.Trim() != "") tbTarget = destBox.Box.Text.Trim();
            tbOpen.Add(t.Group);
            if (t.Id == "iperf" && tbBoxes.Count > 2) { tbBoxes[1].Box.Text = "both"; tbBoxes[2].Box.Text = "10"; }   /* R119 pages: words a tool reads stay as it reads them - "les deux" was filled in and then refused */
            tbSweepOk.Visible = t.Id == "sweep" || LabGate.Contains(t.Id) || SenderGate.Contains(t.Id); tbSweepOk.Checked = false; tbSweepOk.Text = t.Id == "sweep" ? L.T("This is my own network, or I'm allowed to scan it") : L.T("This is my own network, or I'm allowed to send test traffic to it")   /* hunt 19 H9-2 */;
            if (t.Id == "ping" && tbBoxes.Count > 2) { string gw; lock (M.L) gw = M.Gateway; tbBoxes[0].Box.Text = gw != "" ? gw : "1.1.1.1"; tbBoxes[1].Box.Text = "50"; tbBoxes[2].Box.Text = "200"; }   /* 10 seconds; type more for longer */
            if (t.Id == "mtr" && tbBoxes.Count > 1) tbBoxes[1].Box.Text = "1";
            if (t.Id == "dig" && tbBoxes.Count > 1) tbBoxes[1].Box.Text = "A";
            if (t.Id == "tcpping" && tbBoxes.Count > 1) tbBoxes[1].Box.Text = "20";
            if (t.Id == "dscp" && tbBoxes.Count > 2) { string gw; lock (M.L) gw = M.Gateway; tbBoxes[0].Box.Text = gw; tbBoxes[1].Box.Text = "EF"; tbBoxes[2].Box.Text = "20"; }
            if ((t.Id == "iperf" || t.Id == "bloat") && tbBoxes.Count > 0 && tbIperfSrv != "") tbBoxes[0].Box.Text = tbIperfSrv;
            if (t.Id == "httptime" && tbBoxes.Count > 1) tbBoxes[1].Box.Text = "5";
            if (t.Id == "twamp" && tbBoxes.Count > 1) tbBoxes[1].Box.Text = "100";
            if (t.Id == "ntp" && tbBoxes.Count > 0) tbBoxes[0].Box.Text = "time.windows.com";
            if ((t.Id == "snmp" || t.Id == "ssh" || t.Id == "syslog") && tbBoxes.Count > 0) { string gw; lock (M.L) gw = M.Gateway; tbBoxes[0].Box.Text = gw; }
            if ((t.Id == "rlisten" || t.Id == "discover") && tbBoxes.Count > 0) tbBoxes[0].Box.Text = "60";
            if (IsSnmp(t.Id) && tbBoxes.Count > 1) { string gw; lock (M.L) gw = M.Gateway; tbBoxes[0].Box.Text = snmpDev != "" ? snmpDev : gw; tbBoxes[1].Box.Text = snmpCred; }
            if (TargetTools.Contains(t.Id) && tbTarget != "" && tbBoxes.Count > 0 && tbBoxes[0] != null) tbBoxes[0].Box.Text = tbTarget;   /* the shared target wins over a tool's own default */
            /* 19 Dec (T79-1): a kept result comes back with the inputs it was run with - never under someone else's boxes */
            if (tbShown != null && tbRows != null && !IsCalc(t.Id)) for (int i = 0; i < tbBoxes.Count && i < tbShown.Length; i++) if (tbBoxes[i] != null && !string.IsNullOrEmpty(tbShown[i]) && !tbBoxes[i].Box.UseSystemPasswordChar) tbBoxes[i].Box.Text = tbShown[i];
            tbRun.Text = AdeeboMeter.L.T("Run"); tbRun.Accent = null; tbEx.Visible = Examples.Get(t.Id) != null;   /* Run is always app blue */
            tbBar.ResumeLayout();
            AnimRestart(); EnsureAnim();   /* the picture timer: plays once from here, then rests (CalcForm.cs AnimT) */
            if (IsCalc(t.Id)) { var keep = tbShown; BuildCalcForm(t.Id); if (keep != null && calcNow != null) { FillSpec(calcNow, keep); BuildCalcFormKeep(t.Id); WriteBoxes(); CalcNow(); } EnsureAnim(); }   /* calculators: a form, live (FullView.CalcForm.cs) */
            else if (calcNow != null || (calcHost != null && calcHost.Visible)) { calcNow = null; calcHost.Visible = false; tbRun.Visible = true; }
            FillAssist(tbPool.Select((b, k) => new { b, k }).Where(z => z.b.Visible && z.b.Box.Text == "").Select(z => z.k).DefaultIfEmpty(0).First());
            if (t.Id != "mtu") { mtuHops = null; }
            tbList.Refresh(); tbCanvas.Invalidate();
            float ry; string rid = SnmpView(t.Id) ? "snmp" : t.Id;   /* opened from a card, search or Recent: bring its row into view */
            if (tbRowY.TryGetValue(rid, out ry)) { int top = -tbList.AutoScrollPosition.Y, h = tbList.ClientSize.Height; if (ry < top || ry + 46 * S > top + h) { tbList.AutoScrollPosition = new Point(0, Math.Max(0, (int)ry - Sc(40))); tbList.Invalidate(); } }
        }
        string[] Inputs() { var a = new string[4]; for (int i = 0; i < 4; i++) a[i] = i < tbBoxes.Count && tbBoxes[i] != null ? AsciiDigits(tbBoxes[i].Box.Text.Trim()) : ""; return a; }
        // review 1.1.6 P2 #6 / P3 #18 (round-4 #60): Arabic-Indic, Bengali and other digits typed in a box are read as 0-9 -
        // every tool parses with invariant rules, which would otherwise throw "Input string was not in a correct format"
        internal static string AsciiDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            System.Text.StringBuilder sb = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c > 127 && char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.DecimalDigitNumber) { if (sb == null) sb = new System.Text.StringBuilder(s); sb[i] = (char)('0' + (int)char.GetNumericValue(c)); }
                else if (c == '\u066B' || c == '\u066C') { if (sb == null) sb = new System.Text.StringBuilder(s); sb[i] = c == '\u066B' ? '.' : ','; }   /* Arabic decimal and thousands marks */
            }
            return sb == null ? s : sb.ToString();
        }

        // 21 Dec (a timeout everywhere): the longest any Toolbox tool may run (long captures and iperf runs stay well inside) - past it the
        // tool is told to stop and its partial answer kept
        const int ToolHardSec = 1800;
        void StartTool()
        {
            var t = Tools2().First(x => x.Id == tbSel); var a = Inputs(); UiActivity.Doing = "starting tool " + t.Id;
            bool demo = tourT != null;   /* 19 Dec (T24-1): a demo tour's run keeps no answer and earns nothing - it ran the Example, not your question */
            // a pasted URL where a host is wanted: "https://example.com/x" -> example.com (or example.com:443 when the box asks for host:port);
            // shown back in the box so you see what was used
            if (!UrlTools.Contains(t.Id))
                for (int i = 0; i < a.Length && i < t.Inputs.Length; i++)
                {
                    string v = a[i] ?? ""; Uri u;
                    if (SecretInput(t.Inputs[i]) || PayloadBox(t.Id, i) || t.Inputs[i].IndexOf("DoH", StringComparison.Ordinal) >= 0 || t.Inputs[i].IndexOf("https://", StringComparison.Ordinal) >= 0 /* a DoH server box: the URL IS the server - never turn it into a plain DNS query */ || v.IndexOf("://", StringComparison.Ordinal) <= 0 || v.Contains(" ") || !Uri.TryCreate(v, UriKind.Absolute, out u)) continue;
                    string fixedV = Toolkit.UrlToTarget(v, t.Inputs[i].IndexOf(":port", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (fixedV != v) { a[i] = fixedV; if (i < tbBoxes.Count && tbBoxes[i] != null) tbBoxes[i].Box.Text = fixedV; }
                }
            tbRecent.Remove(t.Id); tbRecent.Insert(0, t.Id); if (tbRecent.Count > 5) tbRecent.RemoveAt(5);
            if (TargetTools.Contains(t.Id) && a[0] != "") tbTarget = a[0];
            if (t.Id == "mtu") { StartMtu(a[0]); return; }
            if (IsSnmp(t.Id)) { snmpDev = a[0]; snmpCred = a[1]; }
            if (t.Id == "sweep" || LabGate.Contains(t.Id)) a[3] = tbSweepOk.Checked ? "yes" : "";
            string senderOk = SenderGate.Contains(t.Id) ? (tbSweepOk.Checked ? "yes" : "") : null;
            if ((t.Id == "iperf" || t.Id == "bloat") && a[0] != "") tbIperfSrv = a[0];
            // what's kept after the run (Copy, Save, Compare, coming back to the tool) never holds a secret: secret boxes are blanked,
            // HTTP sign-in headers hidden and a request body left out
            var shown = (string[])a.Clone();
            for (int i = 0; i < t.Inputs.Length && i < shown.Length; i++) if (SecretInput(t.Inputs[i])) shown[i] = "";
            Redact(t.Id, shown);   /* review 1.1.6 U3 #3: the same redaction for the picture and its export (VisIn) */
            string key = string.Join("|", IsSnmp(t.Id) ? new[] { shown[0], shown[2] } : shown) + SecretPrint(t, a); var run = new Toolkit.Run(); tbRun0 = run; tbRows = null; tbRowsKey = ""; tbAward = ""; tbBusy = UiActivity.ToolRunning = true; BuddyReact.Set("sweaty", 3600);   /* the face is nervous while a tool runs */ tbRun.Text = AdeeboMeter.L.T("Stop"); tbCanvas.AutoScrollPosition = Point.Empty; tbCanvas.Invalidate();
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin("Running " + L.T(t.Title)); try { 
                List<string[]> res; bool crashed = false; string part = null;
                // SNMP's partial note belongs to the thread the tool ran on: taken there
                Func<Toolkit.Run, List<string[]>> doIt = rr => { try { return t.Do(a, rr); } finally { if (IsSnmp(t.Id)) part = SnmpTools.TakePartial(); } };
                try
                {
                    if (senderOk != null) { var gate = new List<string[]>(); res = Lab.Allowed(M, senderOk, gate) ? gate.Concat(Toolkit.Guarded(doIt, run, ToolHardSec, System.Threading.ThreadPriority.Normal) ?? new List<string[]>()).ToList() : gate; }
                    else res = Toolkit.Guarded(doIt, run, ToolHardSec, System.Threading.ThreadPriority.Normal);   /* 21 Dec (a timeout everywhere): Stop was the only way out */
                }
                catch (Exception e) { Program.Log("tool " + t.Id + ": " + e); crashed = true; res = new List<string[]> { new[] { "2", "Couldn't finish", Draw.Trunc(e.Message, 100), "", "u" } }; }
                if (res != null && !run.Stop && !demo) RememberTool(t, a, res);   /* 1.1.8: checkups reuse a fresh answer (ToolMemory) */
                if (IsSnmp(t.Id)) { if (part != null && res != null) res.Insert(0, new[] { "1", part.StartsWith("stopped by you", StringComparison.Ordinal) ? "Stopped - partial result" : "Partial result", part, "The device stopped answering part-way: anything missing below may simply not have arrived - run it again before trusting a gap.", "m" }); }
                try { BeginInvoke((Action)delegate { if (run.LetGo && tbRun0 != run) { Stuck.Ended(); return; } /* tbRun0 still this run: the hard limit let go, not the page - its row is shown */ /* let go after Stop: its late answer is dropped, and it no longer counts as stuck */ tbInputsEdited = false; tbRows = res; tbRowsKey = key; tbAt = DateTime.Now; tbShown = shown; if (!demo) Earn(t.Id, Points.Completed(res, run.Stop)); BuddyReact.ToolDone(res, run.Stop); if (tbAward != "" && !res.Any(z => z != null && z.Length > 0 && z[0] == "2")) BuddyReact.Set("sparkle", 6);   /* R2-157: a red result keeps its tears, points or not */ if (!crashed && !run.Stop) { PrevRun was; if (tbLast.TryGetValue(t.Id, out was)) tbPrev[t.Id] = was; if (!res.Any(IsSecretRow)) tbLast[t.Id] = new PrevRun { Inputs = key, At = tbAt, Rows = res, Shown = shown }; else tbLast.Remove(t.Id); }   /* 19 Dec (T171-1): a crashed or stopped run is never the compare baseline */ tbBusy = UiActivity.ToolRunning = false; tbRun.Text = AdeeboMeter.L.T("Run"); tbCanvas.Invalidate(); tbList.Invalidate(); }); } catch { tbBusy = UiActivity.ToolRunning = false; BuddyReact.Clear("sweaty"); }
            } finally { __bz.End(); } }, TaskCreationOptions.LongRunning);
        }

        // hang hunt 13 Dec (the Terminal's rule): Stop asks the tool to stop; one that hasn't in 15 s (stuck in a call that can't be
        // interrupted - WMI, a dead share, a DNS server gone) is let go, so the Toolbox is free again; whatever it returns later is dropped
        void LetGoLater(Toolkit.Run run)
        {
            var lt = new Timer { Interval = 15000 };
            lt.Tick += delegate
            {
                lt.Stop(); lt.Dispose();
                if (IsDisposed || tbRun0 != run || !tbBusy) return;
                run.LetGo = true; if (!mtuBusy) Stuck.LetGoThread("a Toolbox tool"); /* MTU has its own ending, not counted */ tbRun0 = null; mtuBusy = false; tbBusy = UiActivity.ToolRunning = false; BuddyReact.Clear("sweaty");
                tbRows = new List<string[]> { new[] { "1", "Stopped", "It didn't stop when asked, so it was let go after 15 s - the result is not complete", "", "u" } }; tbRowsKey = "";   /* hunt 19 H3-4: the Stopped row isn't the old run's answer */
                tbRun.Text = AdeeboMeter.L.T("Run"); tbCanvas.Invalidate(); tbList.Invalidate();
            };
            lt.Start();
        }
        // ---------- MTU per hop: trace, then measure hop by hop (Next hop / a row / all)
        void StartMtu(string target)
        {
            tbShown = new[] { target, "", "", "" };
            if (mtuBusy) return; mtuBusy = true; tbBusy = UiActivity.ToolRunning = true; tbRun.Text = AdeeboMeter.L.T("Stop"); tbRows = null; mtuHops = null; var run = new Toolkit.Run(); tbRun0 = run; run.Status = string.Format(L.T("Tracing to {0}..."), target); tbCanvas.Invalidate();
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin("Finding the MTU per hop"); try { 
                var dst = Icmp.Resolve4(target); List<PathTools.Hop> hops = null;
                if (dst != null) hops = PathTools.Trace(dst, 30, () => run.Stop); LabViews.Remember(target, hops, run.Stop);
                try { BeginInvoke((Action)delegate { if (run.LetGo) return; /* 19 Dec (T11-2): let go after Stop - its late ending never touches the next run */ tbAt = DateTime.Now; mtuDst = dst; mtuHops = hops; mtuBusy = false; tbBusy = UiActivity.ToolRunning = false; tbRun.Text = AdeeboMeter.L.T("Run"); if (dst == null) tbRows = Bad("couldn't find " + target + " (IPv4)"); tbCanvas.Invalidate(); }); } catch { mtuBusy = false; tbBusy = UiActivity.ToolRunning = false; }
            } finally { __bz.End(); } }, TaskCreationOptions.LongRunning);
        }
        void MeasureHops(List<PathTools.Hop> which)
        {
            if (mtuBusy || mtuHops == null || mtuDst == null || which.Count == 0) return;
            mtuBusy = true; var run = new Toolkit.Run(); tbRun0 = run; tbBusy = UiActivity.ToolRunning = true; tbRun.Text = AdeeboMeter.L.T("Stop"); tbCanvas.Invalidate();
            var hops = mtuHops; var dst = mtuDst;
            Task.Factory.StartNew(() =>
            { var __bz = Busy.Begin("Finding the MTU per hop"); try { 
                foreach (var h in which)
                {
                    if (run.Stop) break;
                    run.Status = string.Format(L.T("Measuring hop {0}..."), h.N);
                    int local; lock (M.L) local = M.PrimaryMtu; if (local < 576) local = 1500;
                    int hi = hops.Where(x => x.N < h.N && x.Mtu > 0).Select(x => x.Mtu).DefaultIfEmpty(Math.Min(9216, local)).Min();   /* starts at your adapter's own MTU (jumbo if set), then can only stay or shrink */
                    try { PathTools.MtuAt(dst, h, hi); } catch (Exception e) { Program.Log("mtu: " + e.Message); }
                    try { BeginInvoke((Action)tbCanvas.Invalidate); } catch { }
                }
                bool measured = !run.Stop && hops.Any(x => x.Mtu > 0);
                try { BeginInvoke((Action)delegate { if (run.LetGo) return; /* 19 Dec (T11-2): let go after Stop - its late ending never touches the next run */ mtuBusy = false; tbBusy = UiActivity.ToolRunning = false; tbRun.Text = AdeeboMeter.L.T("Run"); Earn("mtu", measured); tbCanvas.Invalidate(); }); } catch { mtuBusy = false; tbBusy = UiActivity.ToolRunning = false; }
            } finally { __bz.End(); } }, TaskCreationOptions.LongRunning);
        }

        // ---------- painting
        // search: every word must appear in the tool's name, its group or its explanation
        // search: every word must match somewhere; the results are ranked - the tool's own name first, then the everyday word's tools, then explanations
        List<Tool> Matches() { return Matches(tbFilter); }
        // bug-hunt M-15: scored once per query (and tool list / language), not on every paint or keystroke repaint
        string matchKey; List<Tool> matchHit; List<Tool> matchList;
        List<Tool> Matches(string query)
        {
            var list = Tools2(); string key = (query ?? "") + "|" + Cfg.Lang;
            if (key == matchKey && ReferenceEquals(list, matchList)) return new List<Tool>(matchHit);
            var hit = MatchesScored(query); matchKey = key; matchList = list; matchHit = hit; return new List<Tool>(hit);
        }
        // Rosa 2: a pattern was built and compiled for every word of every tool on every letter typed - the same reading by hand.
        // whole: the word on its own (a-z and digits around it end it); otherwise the start of a word, in any alphabet
        internal static bool HasWord(string text, string w, bool whole)
        {
            for (int i = text.IndexOf(w, StringComparison.Ordinal); i >= 0; i = i + 1 < text.Length ? text.IndexOf(w, i + 1, StringComparison.Ordinal) : -1)
            {
                char a = i > 0 ? text[i - 1] : ' ', b = i + w.Length < text.Length ? text[i + w.Length] : ' ';
                if (whole ? !AzDigit(a) && !AzDigit(b) : !(char.IsLetter(a) || (a >= '0' && a <= '9'))) return true;
            }
            return false;
        }
        internal string TestInputs(string id) { return string.Join("|", Tools2().First(t => t.Id == id).Inputs); }
        static bool AzDigit(char c) { return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'); }
        List<Tool> MatchesScored(string query)
        {
            var words = (query ?? "").ToLowerInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim(SearchTrim)).Where(w => w != "").ToArray();
            var all = Tools2(); if (words.Length == 0) return all;
            var scored = new List<KeyValuePair<Tool, int>>();
            for (int k = 0; k < all.Count; k++)
            {
                var t = all[k]; var e = Explain.Term("tb." + t.Id);
                // the words you see: in French too ("pare-feu", "vitesse"), the English kept so either finds it
                string tr = L.T(t.Title); string title = (t.Id + " " + t.Title + (tr != t.Title ? " " + tr : "")).ToLowerInvariant(), text = ((e != null ? e.Friendly + " " + e.Tag + " " + e.What + " " + e.Why + " " + L.T(e.Friendly ?? "") : "") + " " + t.Group).ToLowerInvariant();
                int total = 0; bool ok = true;
                foreach (var w0 in words)
                {
                    int best = 0;
                    foreach (var w in new[] { w0, w0.Length > 3 && w0.EndsWith("s", StringComparison.Ordinal) ? w0.Substring(0, w0.Length - 1) : w0 })   /* printers -> printer */
                    {
                        if (t.Id == w) best = Math.Max(best, 100);
                        if (HasWord(title, w, true)) best = Math.Max(best, 70); else if (title.Contains(w)) best = Math.Max(best, 50);
                        string syn; if (Synonyms.TryGetValue(w, out syn)) { int pos = Array.IndexOf(syn.Split(' '), t.Id); if (pos >= 0) best = Math.Max(best, 90 - pos * 5); }
                        // "wifi" finds "Wi-Fi" (hyphens dropped); the explanations match on word starts only ("spf" isn't inside "OSPF")
                        if (best == 0 && title.Replace("-", "").Contains(w)) best = 40;
                        if (best == 0 && (HasWord(text, w, false) || HasWord(text.Replace("-", ""), w, false))) best = 10;
                    }
                    if (best == 0 && words.Length > 1 && w0.All(char.IsDigit)) continue;   /* "port 443": the number is the box's value, not a search word */
                    if (best == 0) { ok = false; break; }
                    total += best;
                }
                if (ok) scored.Add(new KeyValuePair<Tool, int>(t, total * 1000 - k));   /* ties keep the list's order: reordering Tools2 / TbLayout changes which tool a search opens first (the deep test pins a few) */
            }
            return scored.OrderByDescending(x => x.Value).Select(x => x.Key).ToList();
        }
        static readonly char[] TitleSplit = { ' ', '-', '(', ')', ',', '/' };
        string DidYouMean(string q)
        {
            q = (q ?? "").Trim().ToLowerInvariant(); if (q.Length < 3 || q.Contains(" ")) return null;
            // bug-hunt ML-144: the word list built once per language, and the answer kept per query - not redone on every paint
            string lk = Cfg.Lang + "|" + q; if (lk == dymKey) return dymHit;
            if (dymWords == null || dymLang != Cfg.Lang)
            {
                var wl = new List<string>(Synonyms.Keys);
                foreach (var t in Tools2()) { wl.Add(t.Id); wl.AddRange((t.Title + " " + L.T(t.Title)).ToLowerInvariant().Split(TitleSplit, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3)); }
                dymWords = wl.Select(w => w.ToLowerInvariant()).Distinct().ToArray(); dymLang = Cfg.Lang;
            }
            string best = null; int bd = q.Length <= 4 ? 1 : 2;
            foreach (var w in dymWords) { int d = Edit(q, w.ToLowerInvariant(), bd); if (d <= bd && (best == null || d < bd)) { best = w.ToLowerInvariant(); bd = d; } }
            dymKey = lk; dymHit = best; return best;
        }
        string[] dymWords; string dymLang, dymKey, dymHit;
        // edit distance, giving up past "max"
        static int Edit(string a, string b, int max)
        {
            if (Math.Abs(a.Length - b.Length) > max) return max + 1;
            var prev = new int[b.Length + 1]; var cur = new int[b.Length + 1]; for (int j = 0; j <= b.Length; j++) prev[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i; int rowMin = i;
                for (int j = 1; j <= b.Length; j++) { cur[j] = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1)); rowMin = Math.Min(rowMin, cur[j]); }
                if (rowMin > max) return max + 1; var t = prev; prev = cur; cur = t;
            }
            return prev[b.Length];
        }
        static readonly char[] SearchTrim = { '.', ',', ';', ':', '!', '?', '"', '\'', '(', ')' };
        void MoveTool(int by)
        {
            if (tbVisible.Count == 0) return;
            int i = Math.Max(0, Math.Min(tbVisible.Count - 1, tbVisible.IndexOf(tbSel) + by)); string id = tbVisible[i];
            if (id == tbSel && tbVisible.IndexOf(tbSel) >= 0) return;
            SelectTool(id);
            float y; if (tbRowY.TryGetValue(id, out y))
            {
                int top = -tbList.AutoScrollPosition.Y, h = tbList.ClientSize.Height;
                if (y < top) tbList.AutoScrollPosition = new Point(0, (int)y - Sc(30)); else if (y + 46 * S > top + h) tbList.AutoScrollPosition = new Point(0, (int)(y + 46 * S) - h + Sc(10));
            }
        }
        void PaintTbList(Graphics g)
        {
            g.TranslateTransform(tbList.AutoScrollPosition.X, tbList.AutoScrollPosition.Y); Begin(tbList);
            float x = 14 * S, y = 4 * S, w = tbList.ClientSize.Width - 20 * S; bool searching = tbFilter != "";
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var nowrap = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                tbVisible.Clear(); tbRowY.Clear();
                Action<Tool> item = t =>
                {
                    // two lines: the tool, and what it answers in plain words
                    var te = Explain.Term("tb." + t.Id); string tag = te != null ? te.Tag : ""; float rh = tag != "" ? 44 * S : 28 * S;
                    bool snmpRow = !searching && t.Id == "snmp", on = !tbHome && (t.Id == tbSel || snmpRow && SnmpView(tbSel));
                    string title = L.T(snmpRow ? "SNMP - ask a switch or router" : t.Title); if (snmpRow) tag = "Ports, traffic, CPU, neighbours, sensors, any OID.";
                    if (searching && SectionOf(t) != tbSection) tag = L.T(SectionName(SectionOf(t))) + " · " + tag;   /* R2-024   // a result from another section says where it lives */
                    var rr = new RectangleF(0, y, tbList.ClientSize.Width, rh);
                    if (on) Theme.Fill(g, rr, 8 * S, Theme.RowSel);
                    if (on && tbList.Focused) using (var fp = new Pen(Theme.Blue, Math.Max(1, 2 * S))) g.DrawRectangle(fp, 1 * S, y + 1 * S, tbList.ClientSize.Width - 3 * S, rh - 2 * S);   /* where the keyboard is */
                    Draw.Str(g, title, Draw.fBody, ink, new RectangleF(x + 4 * S, y + 5 * S, w - 4 * S, 18 * S), nowrap);
                    if (tag != "") Draw.Str(g, tag, Draw.fSmall, muted, new RectangleF(x + 4 * S, y + 23 * S, w - 4 * S, 17 * S), nowrap);
                    if (tbLast.ContainsKey(t.Id)) using (var db = new SolidBrush(Theme.Green)) g.FillEllipse(db, x - 6 * S, y + 12 * S, 5 * S, 5 * S);   /* run this session */
                    string id = t.Id; ActNamed(tbList, rr, delegate { OpenTool(id); }, title); Hint(tbList, rr, "tb." + id);
                    if (!tbRowY.ContainsKey(id)) { tbVisible.Add(id); tbRowY[id] = y; }
                    y += rh;
                };
                if (searching)
                {
                    var found = Matches();
                    Draw.Str(g, found.Count == 0 ? L.T("Nothing matches - try another word") : found.Count + " " + L.T(found.Count == 1 ? "tool" : "tools") + "  ·  " + L.T("Enter opens the first"), Draw.fSmall, muted, x, y + 4 * S); y += 24 * S;
                    if (found.Count == 0)
                    {
                        // did you mean: the closest tool name or everyday word, one or two letters off
                        string dym = DidYouMean(tbFilter);
                        if (dym != null) using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) { string tx = L.T("Did you mean") + "  " + dym + " ?"; var ts = g.MeasureString(tx, Draw.fBody); Draw.Str(g, tx, Draw.fBody, lb, x, y); string q = dym; ActNamed(tbList, new RectangleF(x, y, ts.Width, ts.Height), delegate { tbSearch.Box.Text = q; tbSearch.Box.SelectionStart = q.Length; }, tx); y += 26 * S; }
                    }
                    foreach (var t in found) item(t);
                }
                else
                {
                    // this section only; SNMP is one row (its views are tabs on the right); recent tools live on the section's home page
                    foreach (var grp in SectionGroups(tbSection))
                    {
                        bool open = tbOpen.Contains(grp.Key); var hr = new RectangleF(0, y, tbList.ClientSize.Width, 30 * S);
                        float cx = x + 1 * S, cy = y + 15 * S;   /* a drawn chevron - not every font has the arrow characters */
                        var tri = open ? new[] { new PointF(cx - 4 * S, cy - 2 * S), new PointF(cx + 4 * S, cy - 2 * S), new PointF(cx, cy + 3 * S) } : new[] { new PointF(cx - 2 * S, cy - 4 * S), new PointF(cx + 3 * S, cy), new PointF(cx - 2 * S, cy + 4 * S) };
                        g.FillPolygon(open ? ink : muted, tri);
                        Draw.Str(g, grp.Key + (grp.Count() > 1 ? "   " + grp.Count() : ""), Draw.fTiny, open ? ink : muted, x + 10 * S, y + 9 * S);
                        string key = grp.Key; ActNamed(tbList, hr, delegate { if (!tbOpen.Remove(key)) tbOpen.Add(key); tbList.Invalidate(); }, grp.Key);
                        y += 30 * S;
                        if (open) { foreach (var t in grp) item(t); y += 4 * S; }
                    }
                }
            }
            Need(tbList, y + 10 * S);
        }
        // bug-hunt L-259: a section's groups are worked out once (the tool list never changes while the app runs), not every paint
        readonly Dictionary<string, List<IGrouping<string, Tool>>> secGroups = new Dictionary<string, List<IGrouping<string, Tool>>>();
        List<IGrouping<string, Tool>> SectionGroups(string sec)
        {
            List<IGrouping<string, Tool>> l;
            if (!secGroups.TryGetValue(sec, out l)) secGroups[sec] = l = Tools2().Where(t => SectionOf(t) == sec && (!SnmpView(t.Id) || t.Id == "snmp")).GroupBy(t => t.Group).ToList();
            return l;
        }
        // the result at a glance (PLAN 11.6): three number cards - fine, to watch, problems - when there are enough rows to count
        float PaintTbSummary(Graphics g, float x, float y, float w)
        {
            int[] n = new int[3]; int lv;
            foreach (var o in tbRows) if (o.Length > 2 && o[1] != "Verdict" && int.TryParse(o[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv) && lv >= 0 && lv <= 2) n[lv]++;   /* 1 Dec PC run: "2 things to fix" sat over "3 problems" - the verdict row is the sum, not one more problem */
            if (n[0] + n[1] + n[2] < 3) return y;
            // 24 Nov: one quiet line of counts on a card (the three tinted tiles read as three more results)
            string[] names = { "fine", "to watch", "problems" }; float h = 46 * S; Kit.Box(g, new RectangleF(x, y, w, h), 12 * S); float cx = x + 18 * S;
            foreach (int i in new[] { 2, 1, 0 })
            {
                Draw.LvDot(g, n[i] > 0 ? i : 3, cx, y + h / 2 - 4 * S, 8 * S, 8 * S); cx += 14 * S;
                string v = n[i].ToString(CultureInfo.CurrentCulture); var vs = g.MeasureString(v, Draw.fHead);
                using (var b = new SolidBrush(n[i] > 0 && i > 0 ? Theme.LvText(i) : Theme.Ink)) Draw.Str(g, v, Draw.fHead, b, cx, y + (h - vs.Height) / 2); cx += vs.Width;
                var ls = g.MeasureString(L.T(names[i]), Draw.fSmall); using (var b = new SolidBrush(Theme.Sub)) Draw.Str(g, L.T(names[i]), Draw.fSmall, b, cx, y + (h - ls.Height) / 2); cx += ls.Width + 22 * S;
            }
            return y + h + 14 * S;
        }
        void PaintTb(Graphics g)
        {
            g.TranslateTransform(tbCanvas.AutoScrollPosition.X, tbCanvas.AutoScrollPosition.Y); Begin(tbCanvas);
            float x = 14 * S, y = 8 * S, w = tbCanvas.ClientSize.Width - 28 * S; var run = tbRun0;
            if (tbHome)
            {
                if (EveryTool && !(SideLook && navOwn != "" && tbFilter != "")) PaintIndex(g, x + 6 * S, y, w - 12 * S); else if (ByTopic && tbFilter == "") PaintTopics(g, x + 6 * S, y, w - 12 * S); else PaintQuestions(g, x + 6 * S, y, w - 12 * S); return;
            }
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
            {
                // where you are: back to the section's home, and the group
                var cur = Tools2().First(z => z.Id == tbSel);
                using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue))
                {
                    if (ByQuestion) { }   /* by question: the way back and the tool's name are in the header above the boxes (tbHead) */
                    else
                    {
                        string back = "‹  " + L.T(SectionName(tbSection)); var bs = g.MeasureString(back, Draw.fSmall);
                        Draw.Str(g, back, Draw.fSmall, lb, x, y); ActNamed(tbCanvas, new RectangleF(x, y, bs.Width, bs.Height), delegate { ShowSection(tbSection); }, back.Trim('‹', ' '));
                        Draw.Str(g, "·  " + L.T(GroupName(cur.Group)), Draw.fSmall, muted, x + bs.Width + 6 * S, y);
                        y += 26 * S;
                    }
                    if (SnmpView(tbSel))
                    {
                        // SNMP: one device, many questions - the views as tabs
                        float tx = x; foreach (var tab0 in SnmpTabs)
                        {
                            // each view a button: filled when it's the one you're on
                            bool on = tab0[0] == tbSel; var ts = g.MeasureString(tab0[1], Draw.fBody); var pr = new RectangleF(tx, y, ts.Width + 26 * S, 32 * S);
                            if (pr.Right > x + w) { tx = x; y += 40 * S; pr = new RectangleF(tx, y, ts.Width + 26 * S, 32 * S); }
                            using (var tb2 = new SolidBrush(Kit.Pick(g, pr, on))) Draw.Str(g, tab0[1], Draw.fBody, tb2, tx + 13 * S, y + (32 * S - ts.Height) / 2);
                            string tid = tab0[0]; if (!on) ActNamed(tbCanvas, pr, delegate { SelectTool(tid); }, tab0[1]);
                            tx += pr.Width + 8 * S;
                        }
                        y += 46 * S; g.DrawLine(line, x, y - 6 * S, x + w, y - 6 * S);
                    }
                }
                // 24 Nov (tool page mockup): what state the run is in, in plain words at a readable size
                bool plain = SideLook && tbRows == null && !tbBusy && mtuHops == null && mtrHops == null;   /* 25 Dec: nothing ran yet - the name and its line are in the head above, never said twice */
                if (!plain) Draw.Str(g, L.T(tbTitle) + (tbBusy && run != null ? "  ·  " + run.Status : tbRows != null ? (Examples.IsExample(tbRows) ? "  ·  " + L.T("an example") : "  ·  " + L.T("done at") + " " + tbAt.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + (tbInputsEdited ? "  ·  " + L.T("for the inputs before your edit - run it again") : "")) : ""), Draw.fSmall, sub, x, y);
                if (tbAward != "" && tbRows != null && !tbBusy)
                {
                    float hw = g.MeasureString(L.T(tbTitle) + "  ·  " + L.T("done at") + " 00:00", Draw.fSmall).Width;   /* the title as drawn (French too) */
                    using (var gb = new SolidBrush(Theme.LvText(0))) Draw.Str(g, "  ·  " + tbAward, Draw.fSmall, gb, x + hw, y - 2 * S);
                }
                bool isEx = Examples.IsExample(tbRows);   /* an example is never saved, copied or compared */
                PrevRun prev = null; bool canCompare = !tbBusy && !isEx && tbRows != null && tbPrev.TryGetValue(tbSel, out prev) && prev.Inputs == tbRowsKey && prev.Rows != tbRows;
                if (!canCompare) prev = null;
                if (!tbBusy && !isEx && (tbRows != null || (tbSel == "mtu" && mtuHops != null) || (tbSel == "mtr" && mtrHops != null)))
                {
                    var cs = g.MeasureString("Copy as text", Draw.fSmall); float cxr = x + w - cs.Width - (prev != null ? g.MeasureString("Compare with the 00:00 run", Draw.fSmall).Width + 18 * S : 0);
                    var cr = new RectangleF(cxr, y - 2 * S, cs.Width, cs.Height);
                    string sv = tbSaved > DateTime.Now.AddSeconds(-3) ? "Saved ✓" : "Save..."; var ss = g.MeasureString(sv, Draw.fSmall); var sr = new RectangleF(cxr - ss.Width - 16 * S, y - 2 * S, ss.Width, ss.Height);
                    using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) Draw.Str(g, sv, Draw.fSmall, lb, sr.X, sr.Y);
                    ActNamed(tbCanvas, sr, SaveResult, sv);
                    // while a phone is linked: the result goes to it as text (Your phone page, 16 Nov) - no QR to scan
                    var rp = Remote.Now;
                    if (rp != null && rp.St == Remote.State.Paired)
                    {
                        string pt = tbSentPhone > DateTime.Now.AddSeconds(-3) ? "Sent ✓" : "To my phone"; var ps = g.MeasureString(pt, Draw.fSmall); var pr = new RectangleF(sr.X - ps.Width - 16 * S, y - 2 * S, ps.Width, ps.Height);
                        using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) Draw.Str(g, pt, Draw.fSmall, lb, pr.X, pr.Y);
                        ActNamed(tbCanvas, pr, delegate { var rn = Remote.Now; if (rn != null && rn.St == Remote.State.Paired) { rn.SendText(ResultText()); tbSentPhone = DateTime.Now; } tbCanvas.Invalidate(); }, pt);
                    }
                    using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) Draw.Str(g, tbCopied > DateTime.Now.AddSeconds(-3) ? "Copied ✓" : "Copy as text", Draw.fSmall, lb, cr.X, cr.Y);
                    ActNamed(tbCanvas, cr, delegate { try { Clipboard.SetText(ResultText()); tbCopied = DateTime.Now; } catch (Exception ce) { CopyFailed(ce); } tbCanvas.Invalidate(); }, "Copy as text");
                }
                if (prev != null)
                {
                    string lk = tbCompare ? "Hide the " + prev.At.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + " run" : "Compare with the " + prev.At.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + " run"; var ls = g.MeasureString(lk, Draw.fSmall);
                    var lr = new RectangleF(x + w - ls.Width, y - 2 * S, ls.Width, ls.Height);
                    using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) Draw.Str(g, lk, Draw.fSmall, lb, lr.X, lr.Y);
                    ActNamed(tbCanvas, lr, delegate { tbCompare = !tbCompare; tbCanvas.Invalidate(); }, lk);
                }
                if (!plain) y += 22 * S;
                var e = Explain.Term("tb." + tbSel);
                if (tbRows == null && !tbBusy && mtuHops == null && e != null) { string ew = plain ? e.What : e.Tag + " " + e.What; float h0 = Draw.Measure(ew, Draw.fBody, (int)w).Height; Draw.Str(g, ew, Draw.fBody, sub, new RectangleF(x, y, w, h0 + 4)); y += h0 + 12 * S; }
                if (tbRows == null && !tbBusy && mtuHops == null)
                {
                    string d = IsCalc(tbSel) ? "" : Duration(tbSel, Inputs());   /* a calculator answers at once */
                    if (d != "") { string dl = L.T("Takes {0}.").Replace("{0}", L.T(d)) + "  " + L.T("Press F1 on anything for what it means."); float dh = Draw.Measure(dl, Draw.fSmall, (int)w).Height; Draw.Str(g, dl, Draw.fSmall, muted, new RectangleF(x, y, w, dh + 4)); y += dh + 10 * S; }
                }
                if ((tbSel == "owners" || tbSel == "asexplore") && !Online.On)
                {
                    string lk = "Turn on online lookups for " + Cfg.OnlineMin + " min  >"; var ls = g.MeasureString(lk, Draw.fBodyB);
                    using (var lb = new SolidBrush(Theme.Dark ? Theme.BlueDark : Theme.Blue)) Draw.Str(g, lk, Draw.fBodyB, lb, x, y);
                    ActNamed(tbCanvas, new RectangleF(x, y, ls.Width, ls.Height), delegate { Online.Start(); tbCanvas.Invalidate(); header.Invalidate(); }, lk);
                    y += 30 * S;
                    Draw.Str(g, L.T("Sends only public IP addresses to RIPEstat and PeeringDB, then switches itself off. The timer is in Settings › Privacy & online lookups."), Draw.fSmall, muted, new RectangleF(x, y, w, 34 * S)); y += 36 * S;
                }
                y = PaintToolVisual(g, x, y, w); y = PaintPictureBar(g, x, y - 4 * S, w);   /* the picture: how it works before a run, the result after (FullView.Visuals.cs) */
                if (tbSel == "mtu" && !isEx) y = PaintMtu(g, x, y, w);
                if (tbSel == "mtr" && mtrHops != null && !isEx) y = PaintMtr(g, x, y, w);
                if (run != null) { var s = run.Copy(); if (s.Count > 1) y = PaintSeries(g, s, run.SeriesUnit, x, y, w); }
                y = PaintBuddyLine(g, x, y, w);
                if (tbRows != null && !tbBusy) y = PaintTbSummary(g, x, y, w);
                if (tbRows != null && !tbBusy && !isEx && !IsCalc(tbSel) && tbRows.Any(o => o.Length > 2 && o[0] == "2"))
                {
                    // a side door: something failed - open it as a case, which looks at the rest of the path too
                    string q = QuestionOf(cur), sym = q == "reach" ? "site" : q == "slow" || q == "path" ? "slow" : q == "join" ? "drops" : q == "game" ? "game" : q == "pc" || q == "win" ? "pc" : "full";
                    var bad = tbRows.First(o => o.Length > 2 && o[0] == "2"); string ctx = sym == "site" ? (tbShown != null && tbShown.Length > 0 ? tbShown[0] : "") : L.T(tbTitle) + ": " + bad[1] + " - " + bad[2];
                    using (var mb = new SolidBrush(Theme.Sub)) Draw.Str(g, L.T("Something failed here."), Draw.fBody, mb, x, y + 1 * S);
                    InvLink(g, tbCanvas, x + g.MeasureString(L.T("Something failed here."), Draw.fBody).Width + 8 * S, y, sym, "tool", ctx, null, null); y += 32 * S;
                }
                if (tbRows != null)
                {
                    // 24 Nov (tool page mockup): the result rows sit on one card, a line between rows, no tinted bands
                    float ox = x, ow = w; x += 16 * S; w -= 32 * S;
                    float nameW = Math.Min(260 * S, w * 0.32f), pillW = Cfg.Details ? 170 * S : 0;
                    {
                        float tot = 8 * S;
                        foreach (var o0 in tbRows)
                        {
                            int l0; int.TryParse(o0.Length > 0 ? o0[0] : "", NumberStyles.Integer, CultureInfo.InvariantCulture, out l0); if (l0 == 8) continue; if (l0 == 6 || l0 == 7) { tot += 19 * S; continue; }
                            string n1 = o0.Length > 1 ? (o0[1] ?? "") : "", v2 = o0.Length > 2 ? (o0[2] ?? "") : "", a3 = o0.Length > 3 ? (o0[3] ?? "") : "";
                            if (n1.Length > 400) n1 = n1.Substring(0, 400); if (v2.Length > 400) v2 = v2.Substring(0, 400); if (a3.Length > 400) a3 = a3.Substring(0, 400);
                            float tw0 = w - nameW - pillW - 10 * S, vh0 = Draw.Measure(v2, Draw.fBody, (int)tw0).Height, ah0 = a3 == "" ? 0 : Draw.Measure(a3, Draw.fSmall, (int)tw0).Height + 4 * S;
                            tot += Math.Max(Math.Max(30 * S, vh0 + ah0 + 12 * S), Draw.Measure(n1, Draw.fBodyB, (int)(nameW - 24 * S)).Height + 12 * S);
                        }
                        if (tbRows.Count > 0) Kit.Box(g, new RectangleF(ox, y, ow, tot + 8 * S), 14 * S);
                        y += 8 * S;
                    }
                    // deep test 23 Nov: a 5000-letter answer with no spaces froze the window for 16 s - GDI+ wraps it letter by letter.
                    // A row shows its first 400 characters (Copy as text keeps all of it), and rows off screen are measured, not drawn.
                    Func<string, string> cap = z => z != null && z.Length > 400 ? z.Substring(0, 400) + "…" : z ?? "";
                    var clip = g.ClipBounds;
                    foreach (var o0 in tbRows)
                    {
                        var o = (string[])o0.Clone(); if (o.Length > 1) o[1] = cap(o[1]); if (o.Length > 2) o[2] = cap(o[2]); if (o.Length > 3) o[3] = cap(o[3]);
                        int lv; int.TryParse(o[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv);
                        if (lv == 8) continue;   /* Copy as text only */
                        if (lv == 6 || lv == 7)
                        {
                            // a table line: fixed width, one line, clipped at the edge (Copy as text has all of it)
                            float lh = 19 * S;
                            if (lv == 7) Theme.Fill(g, new RectangleF(x - 4 * S, y, w + 8 * S, lh), 4 * S, Theme.LvSoft(2));
                            using (var lb = new SolidBrush(lv == 7 ? Theme.LvText(2) : Theme.Ink)) using (var nf = new StringFormat { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.None })
                                Draw.Str(g, o[2], Draw.fMonoS, lb, new RectangleF(x, y + 2 * S, w, lh), nf);
                            y += lh; continue;
                        }
                        string adv = o.Length > 3 ? o[3] : "", ev = o.Length > 4 ? o[4] : "";
                        string was = "";
                        if (tbCompare && prev != null) { var pr = prev.Rows.FirstOrDefault(z => z.Length > 2 && z[1] == o[1]); was = pr == null ? "new since " + prev.At.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : pr[2] != o[2] ? "at " + prev.At.ToString(AdeeboMeter.Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) + ": " + pr[2] : ""; }
                        if (was != "") adv = was + (adv != "" ? "\n" + adv : "");
                        float tw = w - nameW - pillW - 10 * S, vh = Draw.Measure(o[2], Draw.EmojiF(o[2], Draw.fBody), (int)tw).Height, ah = adv == "" ? 0 : Draw.Measure(adv, Draw.fSmall, (int)tw).Height + 4 * S, rh = Math.Max(Math.Max(30 * S, vh + ah + 12 * S), Draw.Measure(o[1], Draw.fBodyB, (int)(nameW - 24 * S)).Height + 12 * S);
                        if (y > clip.Bottom || y + rh < clip.Top) { if (o.Length > 5 && o[5] != "") { var act0 = o[5]; ActNamed(tbCanvas, new RectangleF(x, y, w, rh), delegate { RowAction(act0); }, o[1] + ": " + o[2]); } y += rh; continue; }
                        // the level is the dot and the value's colour - no tinted band behind the row
                        Draw.LvDot(g, lv == 4 ? 3 : lv, x, y + 9 * S, 10 * S, 10 * S);
                        Draw.Str(g, Draw.Plain(o[1]), Draw.EmojiF(o[1], Draw.fBodyB), ink, new RectangleF(x + 20 * S, y + 5 * S, nameW - 24 * S, rh));
                        using (var vb = new SolidBrush(lv == 1 || lv == 2 ? Theme.LvText(lv) : Theme.Ink)) Draw.Str(g, Draw.Plain(o[2]), Draw.EmojiF(o[2], Draw.fBody), vb, new RectangleF(x + nameW, y + 5 * S, tw, vh + 4));
                        if (adv != "") Draw.Str(g, adv, Draw.fSmall, sub, new RectangleF(x + nameW, y + 7 * S + vh, tw, ah));
                        if (ev != "" && pillW > 0) { float px = x + w - pillW + 4 * S; Evidence.Pill(g, ev, px, y + 6 * S, tbAt); Hint(tbCanvas, new RectangleF(px, y, pillW, rh), Evidence.Key(ev)); }
                        if (o.Length > 5 && o[5] != "") { var act = o[5]; ActNamed(tbCanvas, new RectangleF(x, y, w, rh), delegate { RowAction(act); }, o[1] + ": " + o[2]); }
                        y += rh; g.DrawLine(line, x, y, x + w, y);
                    }
                    x = ox; w = ow; y += 16 * S;
                }
            }
            Need(tbCanvas, y + 20 * S);
        }
        float PaintMtu(Graphics g, float x, float y, float w)
        {
            var hops = mtuHops;
            if (hops == null) { if (!tbBusy) using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, L.T("Type a destination and press Run: AdeeboMeter traces the path, then you measure hop by hop."), Draw.fBody, mb, new RectangleF(x, y, w, 40 * S)); return y + 40 * S; }
            float cx = x;
            foreach (var b in new[] { "Next hop  >", "Probe all", "Start again" })
            {
                var ts = g.MeasureString(b, Draw.fBodyB); var br = new RectangleF(cx, y, ts.Width + 26 * S, 32 * S); bool prim = b.StartsWith("Next", StringComparison.Ordinal);
                using (var tb = new SolidBrush(Kit.Btn(g, br, prim))) Draw.Str(g, b, Draw.fBodyB, tb, cx + 13 * S, y + (32 * S - ts.Height) / 2);
                string bb = b;
                ActNamed(tbCanvas, br, delegate
                {
                    if (bb.StartsWith("Next", StringComparison.Ordinal)) { var n = hops.FirstOrDefault(h => h.Mtu == -1 && h.MtuNote == "" && h.Ip != ""); if (n != null) MeasureHops(new List<PathTools.Hop> { n }); }
                    else if (bb.StartsWith("Probe", StringComparison.Ordinal)) MeasureHops(hops.Where(h => h.Mtu == -1 && h.MtuNote == "" && h.Ip != "").ToList());
                    else { foreach (var h in hops) { h.Mtu = -1; h.MtuNote = ""; h.Said = h.BlackHole = false; } tbCanvas.Invalidate(); }
                }, b);
                cx += br.Width + 8 * S;
            }
            y += 46 * S;
            using (var muted = new SolidBrush(Theme.Muted)) Draw.Str(g, Kit.Sent("HOP   ROUTER                                     BIGGEST PACKET THAT GETS THERE  ·  CLICK A HOP TO MEASURE IT"), Draw.fTiny, muted, x, y);
            y += 22 * S; int prev = 99999; float barX = x + w * 0.45f, barW = w * 0.25f;
            using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
                foreach (var h in hops)
                {
                    var rr = new RectangleF(x, y, w, 30 * S);
                    Draw.Str(g, h.N.ToString(CultureInfo.CurrentCulture), Draw.fMono, sub, x, y + 6 * S);
                    Draw.Str(g, h.Ip == "" ? "·  no answer" : h.Ip + (h.Reached ? "  (destination)" : ""), Draw.fBody, h.Ip == "" ? sub : ink, x + 40 * S, y + 6 * S);
                    if (h.Mtu > 0)
                    {
                        bool drop = prev < 99999 && h.Mtu < prev;   /* the first measured hop has nothing before it to drop from */ int dl = MtuLv(h.Mtu, h.BlackHole); float bw = barW * Math.Min(1f, (h.Mtu - 500) / (h.Mtu > 1500 ? 8716f : 1000f));
                        Theme.Fill(g, new RectangleF(barX, y + 9 * S, Math.Max(4, bw), 12 * S), 4 * S, Theme.Lv(dl));
                        using (var vb = new SolidBrush(dl > 0 ? Theme.LvText(dl) : Theme.Ink)) Draw.Str(g, h.Mtu + (drop ? "  ← drops here: " : "  ") + (drop || h.BlackHole ? h.MtuNote : ""), drop ? Draw.fBodyB : Draw.fBody, vb, new RectangleF(barX + barW + 10 * S, y + 6 * S, w - (barX - x) - barW - 10 * S, 20 * S));
                        prev = Math.Min(prev, h.Mtu);
                    }
                    else if (h.MtuNote != "") Draw.Str(g, h.MtuNote, Draw.fBody, sub, barX, y + 6 * S);
                    else if (h.Ip != "") { var hh = h; Act(tbCanvas, rr, delegate { MeasureHops(new List<PathTools.Hop> { hh }); }); Draw.Str(g, L.T("measure"), Draw.fSmall, sub, barX, y + 8 * S); }
                    y += 30 * S; g.DrawLine(line, x, y, x + w, y);
                }
            var measured = hops.Where(h => h.Mtu > 0).ToList();
            if (measured.Count > 0)
            {
                var low = measured.OrderBy(h => h.Mtu).First();
                string sum = low.Mtu >= 1500 ? (low.Mtu > 1500 ? "Jumbo packets (" + low.Mtu + ") get" : "Full-size packets (1500) get") + " as far as hop " + measured.Max(h => h.N) + " - no MTU problem so far." : "The path shrinks to " + low.Mtu + " at hop " + low.N + " - " + PathTools.Kind(low.Mtu) + "." + (low.BlackHole ? " That hop drops big packets silently: apps that send full-size packets hang (pages half-load, VPN stalls) until something lowers the size." : "");
                y += 10 * S; float sh = Draw.Measure(sum, Draw.fBody, (int)(w - 28 * S)).Height; var sr = new RectangleF(x, y, w, sh + 20 * S);
                Theme.Fill(g, sr, 10 * S, Theme.LvSoft(MtuLv(low.Mtu, low.BlackHole))); using (var ib = new SolidBrush(Theme.Ink)) Draw.Str(g, sum, Draw.fBody, ib, new RectangleF(x + 14 * S, y + 10 * S, w - 28 * S, sh + 4));
                y += sr.Height + 10 * S;
            }
            return y + 6 * S;
        }
        float PaintMtr(Graphics g, float x, float y, float w)
        {
            var hops = mtrHops;
            // fixed columns, numbers right-aligned under their headings
            string[] head = { "LOSS", "SENT", "LAST", "AVG", "BEST", "WORST", "JITTER" };
            float c0 = x + Math.Max(300 * S, w * 0.38f), cw = (x + w - c0) / head.Length;
            using (var muted = new SolidBrush(Theme.Muted)) using (var right = new StringFormat { Alignment = StringAlignment.Far })
            {
                Draw.Str(g, Kit.Sent("HOP"), Draw.fTiny, muted, x, y); Draw.Str(g, Kit.Sent("ROUTER"), Draw.fTiny, muted, x + 40 * S, y);
                for (int i = 0; i < head.Length; i++) Draw.Str(g, head[i] + (i >= 2 ? " ms" : ""), Draw.fTiny, muted, new RectangleF(c0 + i * cw, y, cw - 8 * S, 16 * S), right);
                y += 22 * S;
                using (var ink = new SolidBrush(Theme.Ink)) using (var sub = new SolidBrush(Theme.Sub)) using (var line = new Pen(Theme.Line2))
                {
                    var mh = hops.ToList(); var ml = HopLvs(mh); int mi = 0;
                    foreach (var h in mh)
                    {
                        int hl = ml[mi++]; double loss = h.Sent > 0 ? 100.0 * h.Lost / h.Sent : 0; double avg = h.Sent - h.Lost > 0 ? h.Sum / (h.Sent - h.Lost) : double.NaN;
                        Draw.Str(g, h.N.ToString(CultureInfo.CurrentCulture), Draw.fMono, sub, x, y + 5 * S);
                        Draw.Str(g, h.Ip == "" ? "·  no answer" : h.Ip + (h.Owner != "" ? "  " + h.Owner : ""), Draw.fBody, h.Ip == "" ? sub : ink, new RectangleF(x + 40 * S, y + 5 * S, c0 - x - 44 * S, 20 * S));
                        var cells = new[] { loss.ToString("0", CultureInfo.CurrentCulture) + "%", h.Sent.ToString(CultureInfo.CurrentCulture), PathTools.F(h.Last), PathTools.F(avg), PathTools.F(h.Best), PathTools.F(h.Worst), PathTools.F(h.Jit) };
                        for (int i = 0; i < cells.Length; i++)
                            using (var cb = new SolidBrush(i == 0 && (hl == 1 || hl == 2) ? Theme.LvText(hl) : i == 0 ? Theme.Ink : Theme.Sub))
                                Draw.Str(g, cells[i], Draw.fMono, cb, new RectangleF(c0 + i * cw, y + 5 * S, cw - 8 * S, 20 * S), right);
                        y += 26 * S; g.DrawLine(line, x, y, x + w, y);
                    }
                }
            }
            return y + 12 * S;
        }
        static float PaintSeries(Graphics g, List<double> s, string unit, float x, float y, float w)
        {
            float h = 120 * S; var r = new RectangleF(x, y, w, h); Kit.Box(g, r);
            var ok = s.Where(v => !double.IsNaN(v)).ToList(); double max = ok.Count > 0 ? Math.Max(1, ok.Max()) * 1.1 : 1;
            float bw = (w - 20 * S) / Math.Max(1, s.Count), bx = x + 10 * S, base0 = y + h - 10 * S, ph = h - 26 * S;
            using (var bb = new SolidBrush(unit == "ms" ? Theme.Blue : Theme.Green)) using (var lost = new SolidBrush(Theme.Red))
                for (int i = 0; i < s.Count; i++)
                {
                    if (double.IsNaN(s[i])) { g.FillRectangle(lost, bx + i * bw, y + 16 * S, Math.Max(1, bw - 1), ph); continue; }
                    float bh = (float)(s[i] / max) * ph; g.FillRectangle(bb, bx + i * bw, base0 - bh, Math.Max(1, bw - (bw > 4 ? 1 : 0)), bh);
                }
            using (var mb = new SolidBrush(Theme.Muted)) Draw.Str(g, AdeeboMeter.L.T("max ") + max.ToString(max > 10 ? "0" : "0.#", CultureInfo.CurrentCulture) + " " + unit + (unit == "ms" ? "  ·  red = no answer" : "  ·  one bar per second"), Draw.fTiny, mb, x + 10 * S, y + 4 * S);
            return y + h + 14 * S;
        }
    }
}
