// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // Traffic Lab: test packets you build yourself, to one target, small and slow - never a flood, never a scan.
    // Caps for every sender: one target, at most 10 packets a second and 1,000 in all; each send is logged; Stop works.
    // Nothing here needs admin: ordinary sockets, Windows' own ping, ARP and DHCP calls. Nothing listens on a port.
    static class Lab
    {
        public const int MaxPackets = 1000, MinGapMs = 100;
        public const string Caps = "Capped at 10 packets a second and 1,000 in all, to this one target.";
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        static string I(long n) { return n.ToString(CultureInfo.InvariantCulture); }

        // on a company domain or VPN a deliberate tick is needed first, as for the ping sweep
        public static bool Company(Monitor m)
        {
            bool vpn; lock (m.L) vpn = m.VpnUp; string machineDomain = "";
            try { machineDomain = IPGlobalProperties.GetIPGlobalProperties().DomainName ?? ""; } catch (NetworkInformationException) { }
            return vpn || machineDomain != "" || !string.Equals(Environment.UserDomainName, Environment.MachineName, StringComparison.OrdinalIgnoreCase) || CloudManaged();   /* the PC's domain too - a local account on a company PC counts */
        }
        // joined to Entra ID (Azure AD) or enrolled in Intune / another MDM: a company PC even with a local account and no VPN
        static int cloudManaged = -1; static DateTime cloudAt;
        static bool CloudManaged()
        {
            if (cloudManaged >= 0 && (DateTime.UtcNow - cloudAt).TotalHours < 24) return cloudManaged == 1;   /* looked at again once a day: a PC can be enrolled later */
            cloudAt = DateTime.UtcNow;
#if LINUX
            cloudManaged = Nix.Company() ? 1 : 0; return cloudManaged == 1;
#endif
            bool yes = false;
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo")) if (k != null && k.SubKeyCount > 0) yes = true;
                if (!yes) using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Enrollments"))
                    if (k != null) foreach (var n in k.GetSubKeyNames()) using (var e = k.OpenSubKey(n)) if (e != null && !string.IsNullOrEmpty(e.GetValue("UPN") as string)) { yes = true; break; }
            }
            catch (Exception e)
            {
                if (!(e is System.Security.SecurityException || e is UnauthorizedAccessException || e is System.IO.IOException)) throw;
                /* 19 Dec (T67-1): keys this PC won't let us read are a managed-PC sign, not proof of "not managed" - the gate stays
                   on the safe side (asks for the tick) and looks again in 10 minutes instead of a day */
                yes = true; cloudAt = DateTime.UtcNow.AddHours(-24).AddMinutes(10);
            }
            cloudManaged = yes ? 1 : 0; return yes;
        }
        public static bool Allowed(Monitor m, string ok, List<string[]> rows)
        {
            if (Policy.NoLab) { rows.Add(R(3, "Traffic Lab", "turned off by your IT team (AdeeboMeter.policy) - nothing was sent", "", "u")); return false; }   /* T88-2: not tried is grey, not a failure */
            if (string.Equals((ok ?? "").Trim(), "yes", StringComparison.OrdinalIgnoreCase)) return true;
            // not a company network as far as this PC can tell - a guess, so say it was one
            if (!Company(m)) { rows.Add(R(3, "Your network", "doesn't look like a company network (no domain, VPN or device management found)", "If it is one, stop here and ask before sending test traffic.", "u")); return true; }
            rows.Add(R(1, "Company network?", "this PC is on a company domain or VPN", "Test traffic on a company network can trip the security team's alarms. Tick \"This is my own network, or I'm allowed to send test traffic to it\" and run again.", "u"));
            return false;
        }
        static void Log(string what) { Program.Log("traffic lab: " + what); }
        public static bool Split(string s, int defPort, out string host, out int port)
        {
            host = (s ?? "").Trim(); port = defPort;
            int c = host.LastIndexOf(':');
            if (host.StartsWith("[", StringComparison.Ordinal))   /* [v6] or [v6]:port - and nothing else after the bracket */
            {
                int rb = host.IndexOf(']'); if (rb < 2) return false;
                string rest = host.Substring(rb + 1);
                if (rest != "") { if (!rest.StartsWith(":", StringComparison.Ordinal) || !int.TryParse(rest.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out port)) return false; }
                host = host.Substring(1, rb - 1);
            }
            else if (c > 0 && host.IndexOf(':') == c) { if (!int.TryParse(host.Substring(c + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port)) return false; host = host.Substring(0, c); }
            return host != "" && host.Length <= 253 && port >= 1 && port <= 65535 && Regex.IsMatch(host, @"^[\w.:%-]+$");
        }
        // one device: not a broadcast (255.255.255.255 or this network's), not multicast, not "any" (0.0.0.0 / ::)
        public static string NotOne(IPAddress a)
        {
            if (a.AddressFamily == AddressFamily.InterNetworkV6 && a.IsIPv4MappedToIPv6) a = a.MapToIPv4();   /* ::ffff:255.255.255.255 is a broadcast too */
            if (a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any) || a.Equals(IPAddress.None)) return a + " isn't one device - it means 'any' or 'everyone'";
            if (a.AddressFamily == AddressFamily.InterNetworkV6) return a.IsIPv6Multicast ? a + " is a multicast group - many devices at once" : "";
            var b = a.GetAddressBytes(); if (b[0] >= 224 && b[0] <= 239) return a + " is a multicast group - many devices at once";
            if (b[0] == 255 || b[0] == 0) return a + " isn't one device";
            bool ownNet = false;
            try
            {
                foreach (var ni in AdeeboMeter.Nics.All())
                    foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        var ip = ua.Address.GetAddressBytes(); var mk = ua.IPv4Mask.GetAddressBytes(); bool bc = true;
                        for (int i = 0; i < 4; i++) if ((byte)(ip[i] | ~mk[i]) != b[i]) { bc = false; break; }
                        if (bc && !mk.All(x => x == 255)) return a + " is the broadcast address of your network - every device on it";
                        bool inside = true; for (int i = 0; i < 4; i++) if ((ip[i] & mk[i]) != (b[i] & mk[i])) { inside = false; break; }
                        if (inside && !mk.All(x => x == 255)) ownNet = true;
                    }
            }
            catch (System.Net.NetworkInformation.NetworkInformationException) { }
            // a network this PC is on: its real mask decided above, so 10.0.1.255 in a /16 is an ordinary host (finding 35). Another
            // network's size can't be seen from here: .255 is refused as almost always a broadcast (SEC-10). A smaller block's
            // broadcast there (.127 of a /25...) can't be told from a host - routers drop such directed broadcasts by default
            // (RFC 2644), and each sender sends at most 10 a second, 1,000 in all (C1)
            if (!ownNet && b[3] == 255) return a + " ends in .255 - almost always a whole network's broadcast address (another network's size can't be seen from this PC)";
            return "";
        }
        public static IPAddress Addr(string h)
        {
            if (AdeeboMeter.Icmp.OddV4(h)) return null;   /* review 1.1.6 P2 #1: "010.000.000.005" is 8.0.0.5 to Windows - never sent there */
            IPAddress a; if (IPAddress.TryParse(h, out a)) return a;
            try { return Resolve.Addresses(h).OrderBy(x => x.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault(); } catch (SocketException) { return null; } catch (ArgumentException) { return null; }
        }
        static int Count(string s, int def) { int n; if (!int.TryParse((s ?? "").Trim(), out n)) n = def; return Math.Max(1, Math.Min(MaxPackets, n)); }
        // "hex:0a0b0c" or "hex 0a 0b", else text with \n \r \t
        public static byte[] Payload(string s)
        {
            s = s ?? "";
            if (s.StartsWith("hex:", StringComparison.OrdinalIgnoreCase) || s.StartsWith("hex ", StringComparison.OrdinalIgnoreCase))
            {
                var h = new string(s.Substring(4).Where(ch => !char.IsWhiteSpace(ch)).ToArray());
                if (h.Length % 2 != 0 || h.Any(ch => !Uri.IsHexDigit(ch))) return null;
                return Enumerable.Range(0, Math.Min(h.Length / 2, 1400)).Select(i => Convert.ToByte(h.Substring(i * 2, 2), 16)).ToArray();
            }
            var t = Encoding.UTF8.GetBytes(s.Replace("\\r", "\r").Replace("\\n", "\n").Replace("\\t", "\t"));
            return t.Length > 1400 ? t.Take(1400).ToArray() : t;
        }
        static string Show(byte[] b, int n)
        {
            n = Math.Min(n, b.Length); if (n == 0) return "(empty)";
            bool text = b.Take(n).All(x => x == 9 || x == 10 || x == 13 || (x >= 32 && x < 127));
            if (text) return Regex.Replace(Encoding.ASCII.GetString(b, 0, n), @"\s+", " ").Trim();
            return string.Join(" ", b.Take(Math.Min(n, 64)).Select(x => x.ToString("x2", CultureInfo.InvariantCulture))) + (n > 64 ? " …" : "");
        }

        // l0 / l1: percent lost with and without the marking, more: how many more packets were lost with it, a0 / a1: the average times
        internal static string CompareSay(int answers, double l0, double l1, int more, double a0, double a1)
        {
            return answers == 0 ? "Nothing answered either way, so this says nothing about the marking." :
                Math.Abs(l0 - l1) > 10 && Math.Abs(more) < 3 ? "Too few lost to tell - send at least 20 packets and compare again." :   /* 1 Jan 2027: 1 lost of 5 is 20% and means nothing */
                l0 > l1 + 10 ? "Marked packets are dropped more - something on the way polices or drops that class." :
                             l1 > l0 + 10 ? "Unmarked packets are dropped more - the marked class is protected (it gets priority)." :
                             !double.IsNaN(a0) && !double.IsNaN(a1) && a0 + 5 < a1 ? "Marked packets come back faster - the marking is honoured somewhere on the way." :
                             "No difference - the marking is ignored, cleared on the way, or the path isn't busy enough to show it.";
        }
        // ---------- ICMP builder: size, don't-fragment, TTL, count and gap - IPv4 or IPv6, through Windows' own ping (no admin)
        public static List<string[]> Icmp(Monitor m, string target, string count, string opts, string ok, Toolkit.Run run)
        {
            var rows = new List<string[]>(); if (!Allowed(m, ok, rows)) return rows;
            string h = (target ?? "").Trim(); if (h == "" || !Regex.IsMatch(h, @"^[\w.:%-]+$") || h.Length > 253) { rows.Add(R(2, "Target", "type an address or name", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Target", "couldn't find " + h, "", "m")); return rows; } string notOne = NotOne(a); if (notOne != "") { rows.Add(R(2, "Target", notOne, "Traffic Lab sends to one device only - never to a whole network.", "")); return rows; }
            int n = Count(count, 10), size = 32, ttl = 128, gap = 1000, dscp = -1; bool df = false, cmp = false; string o = (opts ?? "").ToLowerInvariant(), bad = "";
            // Windows ping's own words work too: -l size, -f don't fragment, -i TTL, -n count is the Count box
            var nOpt = Regex.Match(o, @"(?:^|\s)-n\s*([0-9]+)"); if (nOpt.Success) { n = Count(nOpt.Groups[1].Value, 10); o = o.Remove(nOpt.Index, nOpt.Length); }   /* bug-hunt L-198: -n is the Count box, as the comment says */
            o = Regex.Replace(o, @"(^|\s)-l\s*", "$1size "); o = Regex.Replace(o, @"(^|\s)-i\s*", "$1ttl "); o = Regex.Replace(o, @"(^|\s)-f\b", "$1df");
            const string optRx = @"(size|ttl|every|gap)\s*=?\s*([0-9]+)|\b(df)\b|\bdscp\s*=?\s*([a-z]{2}[0-9]{0,2}|[0-9]{1,4})\b|\b(compare)\b";
            string left = Regex.Replace(o, optRx, " ").Trim(); if (left != "") bad = "not understood: " + Draw.Trunc(left, 40) + " - nothing was sent";
            foreach (Match mm in Regex.Matches(o, optRx))
            {
                if (mm.Groups[3].Success) { df = true; continue; }
                if (mm.Groups[5].Success) { cmp = true; continue; }
                if (mm.Groups[4].Success) { int d; string dn = mm.Groups[4].Value.ToUpperInvariant(); if (Toolkit.Dscp.TryGetValue(dn, out d) || (int.TryParse(dn, out d) && d >= 0 && d <= 63)) dscp = d; else bad = "DSCP is a name (EF, AF41, CS6...) or 0-63"; continue; }
                int v = int.Parse(mm.Groups[2].Value.Length > 6 ? "999999" : mm.Groups[2].Value, CultureInfo.InvariantCulture);
                switch (mm.Groups[1].Value) { case "size": size = v; break; case "ttl": ttl = v; break; default: gap = v; break; }
            }
            if (size > 65500) bad = "size is at most 65,500 bytes"; if (ttl < 1 || ttl > 255) bad = "TTL is 1-255";
            if (cmp && dscp < 0) bad = "compare needs a marking - e.g. dscp ef compare";
            if (dscp >= 0 && a.AddressFamily != AddressFamily.InterNetwork) bad = "DSCP marking works with IPv4 targets here";
            if (bad != "") { rows.Add(R(2, "Options", bad, "e.g. size 1472 df ttl 5 every 200 dscp ef compare", "u")); return rows; }
            gap = Math.Max(MinGapMs, Math.Min(10000, gap));
            Log("icmp " + n + " x " + size + " B to " + a + (df ? " df" : "") + " ttl " + ttl + (dscp >= 0 ? " dscp " + dscp + (cmp ? " compare" : "") : ""));
            var buf = new byte[size]; for (int i = 0; i < size; i++) buf[i] = (byte)('a' + i % 23);
            // two buckets: [0] as asked (marked when dscp is set), [1] unmarked - only used with compare, every other packet
            var times = new[] { new List<long>(), new List<long>() }; var sentB = new int[2]; var lostB = new int[2];
            var froms = new Dictionary<string, int>(); int sent = 0, frag = 0; bool okNow = false;
            using (var p = new Ping())
                for (int i = 0; i < n && !run.Stop; i++)
                {
                    var sw = Stopwatch.StartNew(); sent++; int b = cmp && i % 2 == 1 ? 1 : 0; sentB[b]++;
                    try
                    {
                        IPStatus st = IPStatus.TimedOut; long rtt; string from; okNow = false;
                        if (dscp >= 0)
                        {
                            var r = AdeeboMeter.Icmp.Echo(a, size, ttl, df, 2000, false, b == 0 ? (byte)(dscp << 2) : (byte)0);
                            st = r.Status == AdeeboMeter.Icmp.Ok ? IPStatus.Success : r.Status == AdeeboMeter.Icmp.TooBig ? IPStatus.PacketTooBig : r.Status == AdeeboMeter.Icmp.TtlExpired ? IPStatus.TtlExpired : IPStatus.TimedOut; rtt = Math.Max(0, r.Rtt); from = r.From;
                        }
                        else { var r = p.Send(a, 2000, buf, new PingOptions(ttl, df)); st = r.Status; rtt = r.RoundtripTime; from = r.Address != null ? r.Address.ToString() : ""; }
                        if (st == IPStatus.Success) { times[b].Add(rtt); okNow = true; }
                        else if (st == IPStatus.PacketTooBig) frag++;
                        else if (st == IPStatus.TtlExpired || st == IPStatus.TimeExceeded) { string k = from + " (TTL ran out there)"; int c; froms.TryGetValue(k, out c); froms[k] = c + 1; }
                        else lostB[b]++;
                    }
                    catch (PingException) { lostB[b]++; }
                    catch (InvalidOperationException) { lostB[b]++; }
                    run.Status = string.Format(L.T("Sent {0} of {1}{2}..."), sent, n, (cmp ? " " + (b == 0 ? L.T("(marked)") : L.T("(unmarked)")) : "")); run.Add(okNow ? times[b].Last() : double.NaN);   /* a lost packet is a gap in the chart, not the last reply again */
                    int wait = gap - (int)sw.ElapsedMilliseconds; while (wait > 0 && !run.Stop && i < n - 1) { Thread.Sleep(Math.Min(wait, 100)); wait -= 100; }
                }
            Func<int, string> line = k => I(sentB[k]) + " sent · " + I(times[k].Count) + " answered" + (times[k].Count > 0 ? " · " + times[k].Min() + " / " + (long)times[k].Average() + " / " + times[k].Max() + " ms (min / avg / max)" : "");
            int got = times[0].Count + times[1].Count, lost = lostB[0] + lostB[1];
            string mark = dscp >= 0 ? "DSCP " + dscp + (Toolkit.Dscp.Any(x => x.Value == dscp) ? " (" + Toolkit.Dscp.First(x => x.Value == dscp).Key + ")" : "") : "";
            rows.Add(R(got == 0 && froms.Count == 0 ? 2 : lost > 0 ? 1 : 0, a + (a.ToString() != h ? " (" + h + ")" : "") + (cmp ? " · " + mark : ""), line(0),
                I(size) + "-byte payload" + (df ? ", don't fragment" : "") + ", TTL " + ttl + (mark != "" ? ", " + mark : "") + ", every " + gap + " ms. " + Caps, "m"));
            if (cmp)
            {
                rows.Add(R(lostB[1] > 0 ? 1 : 0, "Same, unmarked", line(1), "Every other packet left without a marking - the same size, TTL and timing.", "m"));
                double a0 = times[0].Count > 0 ? times[0].Average() : double.NaN, a1 = times[1].Count > 0 ? times[1].Average() : double.NaN;
                double l0 = sentB[0] > 0 ? 100.0 * lostB[0] / sentB[0] : 0, l1 = sentB[1] > 0 ? 100.0 * lostB[1] / sentB[1] : 0;
                string verdict = CompareSay(times[0].Count + times[1].Count, l0, l1, lostB[0] - lostB[1], a0, a1);
                rows.Add(R(3, "Compared", verdict, "Windows clears the marking a program asks for unless a QoS policy allows it - Live capture with filter icmp shows whether it left marked.", "i"));
            }
            if (frag > 0) rows.Add(R(1, "Too big", I(frag) + " replies said the packet needs fragmenting", "With don't-fragment set, a link on the way has a smaller MTU than " + I(size + (a.AddressFamily == AddressFamily.InterNetwork ? 28 : 48)) + " bytes.", "m"));
            foreach (var kv in froms) rows.Add(R(3, "Answered by", kv.Key + " × " + kv.Value, "With a small TTL this shows the router at that hop - a manual traceroute.", "m"));
            if (lost > 0) rows.Add(R(1, "No answer", I(lost) + " of " + I(sent), "Loss, or the target or a firewall on the way drops ping.", "m"));
            if (run.Stop) rows.Insert(0, R(1, "Stopped", "stopped by you after " + sent + " packets", "", "m"));
            return rows;
        }

        // ---------- UDP sender: a payload you write, N times, then any answer for a second
        public static List<string[]> Udp(Monitor m, string target, string payload, string count, string ok, Toolkit.Run run)
        {
            var rows = new List<string[]>(); if (!Allowed(m, ok, rows)) return rows;
            string h; int port; if (!Split(target, 0, out h, out port) || port == 0) { rows.Add(R(2, "Target", "type host:port - e.g. 10.0.0.5:5060", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Target", "couldn't find " + h, "", "m")); return rows; } string notOne = NotOne(a); if (notOne != "") { rows.Add(R(2, "Target", notOne, "Traffic Lab sends to one device only - never to a whole network.", "")); return rows; }
            var data = Payload(payload); if (data == null) { rows.Add(R(2, "Payload", "hex: needs pairs of 0-9 a-f", "e.g. hex:0a0b0c or plain text", "u")); return rows; }
            int n = Count(count, 1); Log("udp " + n + " x " + data.Length + " B to " + a + ":" + port);
            var answers = new List<string>(); int sent = 0, refused = 0, got = 0; string cant = "";
            using (var u = new UdpClient(a.AddressFamily))
            {
                u.Client.ReceiveTimeout = 200; try { u.Connect(a, port); } catch (SocketException e) { rows.Add(R(2, a + ":" + port, "couldn't send - " + Draw.Trunc(e.Message, 90), "Nothing left this PC.", "m")); return rows; }
                for (int i = 0; i < n && !run.Stop; i++)
                {
                    try { u.Send(data, data.Length); sent++; } catch (SocketException e) { if (e.SocketErrorCode == SocketError.ConnectionReset) refused++; else cant = Draw.Trunc(e.Message, 90); }   /* only a reset is the host saying "closed" */
                    run.Status = string.Format(L.T("Sent {0} of {1}..."), sent, n);
                    var until = DateTime.UtcNow.AddMilliseconds(i == n - 1 ? 1000 : MinGapMs);
                    while (DateTime.UtcNow < until && !run.Stop)
                    {
                        try { var ep = Toolkit.AnyEp(u); var b = u.Receive(ref ep); got++; if (answers.Count < 20) answers.Add(I(b.Length) + " B: " + Show(b, 200)); }   /* finding 38: every answer counted, 20 shown */
                        catch (SocketException e) { if (e.SocketErrorCode == SocketError.ConnectionReset) { refused++; break; } }
                    }
                    // the gap always holds: a "port unreachable" reply ends the listening early, never the wait (10 a second at most)
                    var left = until - DateTime.UtcNow; if (left > TimeSpan.Zero && !run.Stop) Thread.Sleep(left);
                }
            }
            rows.Add(R(answers.Count > 0 ? 0 : refused > 0 ? 1 : cant != "" ? 2 : 3, "Sent to " + a + ":" + port + " (UDP)", I(sent) + " × " + I(data.Length) + " bytes · " + (got > 0 ? I(got) + " answers" + (got > answers.Count ? " (the first " + answers.Count + " below)" : "") : refused > 0 ? "port closed (the host said so)" : cant != "" ? "couldn't send: " + cant : "no answer"),
                (answers.Count == 0 && refused == 0 && cant == "" ? "UDP has no handshake: silence means delivered and ignored, or dropped on the way - the two look the same. " : "") + Caps, "m"));
            foreach (var s in answers) rows.Add(R(3, "Answer", s, "", "m"));
            return rows;
        }

        // ---------- TCP sender: connect, send what you wrote, show what comes back (up to 4 KB, 3 seconds)
        public static List<string[]> Tcp(Monitor m, string target, string payload, string ok, Toolkit.Run run)
        {
            var rows = new List<string[]>(); if (!Allowed(m, ok, rows)) return rows;
            string h; int port; if (!Split(target, 0, out h, out port) || port == 0) { rows.Add(R(2, "Target", "type host:port - e.g. 10.0.0.5:8080", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Target", "couldn't find " + h, "", "m")); return rows; } string notOne = NotOne(a); if (notOne != "") { rows.Add(R(2, "Target", notOne, "Traffic Lab sends to one device only - never to a whole network.", "")); return rows; }
            var data = Payload(payload); if (data == null) { rows.Add(R(2, "Payload", "hex: needs pairs of 0-9 a-f", "", "u")); return rows; }
            Log("tcp " + data.Length + " B to " + a + ":" + port);
            using (var c = new TcpClient(a.AddressFamily))
            {
                var sw = Stopwatch.StartNew();
                try { if (!c.ConnectAsync(a, port).Wait(3000)) { rows.Add(R(2, a + ":" + port, "no answer to connect in 3 s", "Filtered by a firewall, or nothing there.", "m")); return rows; } }
                catch (AggregateException e) { rows.Add(R(2, a + ":" + port, e.InnerException is SocketException && ((SocketException)e.InnerException).SocketErrorCode == SocketError.ConnectionRefused ? "refused - the host is there, nothing listens on this port" : Draw.Trunc(e.InnerException != null ? e.InnerException.Message : e.Message, 90), "", "m")); return rows; }
                rows.Add(R(0, a + ":" + port, "connected in " + sw.ElapsedMilliseconds + " ms", Caps, "m"));
                var s = c.GetStream(); s.ReadTimeout = 3000; var got = new List<byte>(); string broke = null; bool closed = false;
                try
                {
                    if (data.Length > 0) s.Write(data, 0, data.Length);
                    var buf = new byte[4096]; var until = DateTime.UtcNow.AddSeconds(3);
                    while (got.Count < 4096 && DateTime.UtcNow < until && !run.Stop) { if (!s.DataAvailable) { if (c.Client.Poll(0, SelectMode.SelectRead) && c.Client.Available == 0) { closed = true; break; } Thread.Sleep(50); continue; }   /* closed by the far side: done */ int k = s.Read(buf, 0, Math.Min(buf.Length, 4096 - got.Count)); if (k <= 0) { closed = true; break; } got.AddRange(buf.Take(k)); }
                }
                catch (System.IO.IOException e) { broke = e.Message; }
                string ended = broke != null ? "the connection broke: " + Draw.Trunc(broke, 50) : run.Stop ? "stopped by you" : got.Count >= 4096 ? "first 4 KB" : "";   /* 19 Dec (T155-2): why reading ended */
                if (ended != "" && got.Count > 0) rows.Add(R(broke != null ? 1 : 3, "Reply", "partial - " + ended, "", "m"));
                rows.Add(R(3, data.Length > 0 ? "Sent " + data.Length + " bytes, got back" : "Got (without sending)", got.Count == 0 ? (broke != null ? "nothing - " + ended : closed ? "nothing - the far side closed the connection" : run.Stop ? "nothing - stopped by you" : "nothing in 3 s") : I(got.Count) + " B: " + Show(got.ToArray(), 1500), got.Count == 0 && data.Length > 0 ? "Many protocols wait for a full request - end text lines with \\r\\n." : "", "m"));
            }
            return rows;
        }

        // ---------- ARP who-has: one ARP request from Windows itself (SendARP) - the MAC and how fast it answered
        public static List<string[]> Arp(Monitor m, string ipIn, string ok)
        {
            var rows = new List<string[]>(); if (!Allowed(m, ok, rows)) return rows;
            IPAddress ip; if (!IPAddress.TryParse((ipIn ?? "").Trim(), out ip) || ip.AddressFamily != AddressFamily.InterNetwork) { rows.Add(R(2, "IP", "type an IPv4 address on your own network", "ARP only works on your own subnet; IPv6 uses neighbour discovery instead.", "u")); return rows; }
            string notOne = NotOne(ip); if (notOne != "") { rows.Add(R(2, "IP", notOne, "Traffic Lab asks one device only - never a whole network.", "")); return rows; }   /* finding 36 */
            Log("arp who-has " + ip);
            var mac = new byte[6]; int len = 6; var sw = Stopwatch.StartNew();
            uint res; try { res = Native.SendARP(BitConverter.ToInt32(ip.GetAddressBytes(), 0), 0, mac, ref len); } catch (EntryPointNotFoundException) { res = 1; }
            if (res != 0 || len < 6) { rows.Add(R(2, ip.ToString(), "no ARP answer", res == 67 || res == 31 ? "Nothing answered at that address - it's off, or not on your subnet (then your router would answer for it only if it's the gateway)." : "Windows error " + res + ".", "m")); return rows; }
            string ms = string.Join(":", mac.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
            rows.Add(R(0, ip.ToString(), "is at " + ms + " (" + sw.ElapsedMilliseconds + " ms)", (mac[0] & 2) != 0 ? "A locally administered MAC - often a phone or PC with private (random) addresses, or a virtual machine." : "If this answer came back in 0 ms, Windows already had it cached.", "m"));
            return rows;
        }

        // ---------- DHCP options: ask the DHCP server (DHCPINFORM, through Windows) for the options it hands out
        static readonly int[] DhcpWant = { 1, 3, 6, 15, 42, 44, 51, 54, 66, 67, 119, 121, 150, 252, 43 };
        static readonly Dictionary<int, string> DhcpName = new Dictionary<int, string> { { 1, "Subnet mask" }, { 3, "Router" }, { 6, "DNS servers" }, { 15, "Domain name" }, { 42, "NTP servers" }, { 44, "WINS servers" }, { 51, "Lease time" }, { 54, "DHCP server" }, { 66, "TFTP server name" }, { 67, "Boot file" }, { 119, "DNS search list" }, { 121, "Classless routes" }, { 150, "TFTP servers (150)" }, { 252, "Proxy auto-config (WPAD)" }, { 43, "Vendor options" } };
        public static string DhcpText(int id, byte[] d)
        {
            Func<int, string> ip = o => o + 4 <= d.Length ? d[o] + "." + d[o + 1] + "." + d[o + 2] + "." + d[o + 3] : "?";
            switch (id)
            {
                case 1: case 3: case 6: case 42: case 44: case 54: case 150: return string.Join(", ", Enumerable.Range(0, d.Length / 4).Select(k => ip(k * 4)));
                case 51: { if (d.Length < 4) return "?"; long s = (long)d[0] << 24 | (long)d[1] << 16 | (long)d[2] << 8 | d[3]; if (s == 0xFFFFFFFFL) return "infinite (never expires)";   /* hunt-5: not 1193046.5 h */ return TimeSpan.FromSeconds(s).TotalHours >= 1 ? (s / 3600.0).ToString("0.#", CultureInfo.InvariantCulture) + " h" : I(s) + " s"; }
                case 15: case 66: case 67: case 252: return Encoding.ASCII.GetString(d).TrimEnd('\0');
                case 119:   /* RFC 3397: a list of names; a name may end in a pointer to labels earlier in the option */
                    {
                        var names = new List<string>(); int p = 0;
                        while (p < d.Length && names.Count < 32)
                        {
                            var parts = new List<string>(); int q = p, jumps = 0; bool jumped = false;
                            while (q < d.Length && d[q] != 0)
                            {
                                if ((d[q] & 0xC0) == 0xC0) { if (q + 1 >= d.Length || ++jumps > 10) { q = d.Length; break; } int to = (d[q] & 0x3F) << 8 | d[q + 1]; if (!jumped) p = q + 2; jumped = true; if (to >= d.Length) { q = d.Length; break; } q = to; continue; }   /* loop guard: 10 jumps at most */
                                int l = d[q]; if ((l & 0xC0) != 0 || q + 1 + l > d.Length) { q = d.Length; break; }
                                parts.Add(Encoding.ASCII.GetString(d, q + 1, l)); q += l + 1;
                            }
                            if (!jumped) p = q + 1;
                            if (parts.Count > 0) names.Add(string.Join(".", parts)); else if (!jumped && q >= d.Length) break;
                        }
                        return string.Join(", ", names);
                    }
                case 121:
                    {
                        var r = new List<string>(); int p = 0;
                        while (p < d.Length) { int w = d[p++]; int nb = (w + 7) / 8; if (w > 32 || p + nb + 4 > d.Length) break; var net = new byte[4]; Array.Copy(d, p, net, 0, nb); p += nb; r.Add(new IPAddress(net) + "/" + w + " via " + ip(p)); p += 4; }
                        return string.Join(", ", r);
                    }
                default: return string.Join(" ", d.Take(48).Select(x => x.ToString("x2", CultureInfo.InvariantCulture))) + (d.Length > 48 ? " …" : "");
            }
        }
        public static List<string[]> DhcpOptions(Monitor m, string ok)
        {
            var rows = new List<string[]>(); if (!Allowed(m, ok, rows)) return rows;
            NetworkInterface nic; lock (m.L) nic = m.Primary;
            if (nic == null) { rows.Add(R(2, "Adapter", "no active adapter", "", "u")); return rows; }
            var v4 = nic.GetIPProperties().GetIPv4Properties();
            if (v4 == null || !v4.IsDhcpEnabled) { rows.Add(R(3, nic.Name, "uses a fixed address - no DHCP server to ask", "", "m")); return rows; }
            Log("dhcp inform on " + nic.Name);
            // DHCPAPI_PARAMS: 32 bytes on 64-bit, 20 on 32-bit Windows (the Data pointer and padding differ); zeroed first
            int sz = IntPtr.Size == 8 ? 32 : 20; IntPtr arr = Marshal.AllocHGlobal(sz * DhcpWant.Length), buf = IntPtr.Zero; bool inited = false;
            for (int z = 0; z < sz * DhcpWant.Length; z++) Marshal.WriteByte(arr, z, 0);
            try
            {
                for (int i = 0; i < DhcpWant.Length; i++) { var b = arr + i * sz; Marshal.WriteInt32(b, 0); Marshal.WriteInt32(b, 4, DhcpWant[i]); Marshal.WriteInt32(b, 8, 0); Marshal.WriteIntPtr(b, IntPtr.Size == 8 ? 16 : 12, IntPtr.Zero); Marshal.WriteInt32(b, IntPtr.Size == 8 ? 24 : 16, 0); }
                uint ver; uint res;
                try { if (Native.DhcpCApiInitialize(out ver) == 0) inited = true; else { rows.Add(R(2, "DHCP", "Windows' DHCP client interface didn't start", "", "m")); return rows; } } catch (EntryPointNotFoundException) { rows.Add(R(2, "DHCP", "Windows' DHCP client interface isn't available here", "", "m")); return rows; } catch (DllNotFoundException) { rows.Add(R(2, "DHCP", "Windows' DHCP client interface isn't available here", "", "m")); return rows; }
                int size = 4096; buf = Marshal.AllocHGlobal(size);
                var send = new Native.DhcpParamsArray { N = 0, P = IntPtr.Zero }; var recv = new Native.DhcpParamsArray { N = (uint)DhcpWant.Length, P = arr };
                var sw = Stopwatch.StartNew();
                res = Native.DhcpRequestParams(2, IntPtr.Zero, nic.Id, IntPtr.Zero, send, recv, buf, ref size, null);
                if (res == 234) { Marshal.FreeHGlobal(buf); buf = Marshal.AllocHGlobal(size); res = Native.DhcpRequestParams(2, IntPtr.Zero, nic.Id, IntPtr.Zero, send, recv, buf, ref size, null); }
                if (res != 0) { rows.Add(R(2, nic.Name, "the DHCP server didn't answer (Windows error " + res + ")", "Some networks only answer full DHCP requests, not an information request; your current lease is in DHCP lease and IPv6 lifetimes.", "m")); return rows; }
                rows.Add(R(0, nic.Name, "the DHCP server answered in " + sw.ElapsedMilliseconds + " ms", "Asked with a DHCP information request - your address and lease are not touched.", "m"));
                for (int i = 0; i < DhcpWant.Length; i++)
                {
                    var b = arr + i * sz; IntPtr data = Marshal.ReadIntPtr(b, IntPtr.Size == 8 ? 16 : 12); int n = Marshal.ReadInt32(b, IntPtr.Size == 8 ? 24 : 16);
                    if (data == IntPtr.Zero || n <= 0 || n > 1500) continue;
                    var d = new byte[n]; Marshal.Copy(data, d, 0, n);
                    string txt = (DhcpText(DhcpWant[i], d) ?? "").Trim().Trim('\0').Trim(); if (txt == "") continue;   /* the tool run, 22 Nov: a blank option 15 printed "Domain name (15):" and nothing */
                    rows.Add(R(3, DhcpName[DhcpWant[i]] + " (" + DhcpWant[i] + ")", Draw.Trunc(txt, 300), "", "m"));
                }
            }
            finally { Marshal.FreeHGlobal(arr); if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); if (inited) try { Native.DhcpCApiCleanup(); } catch (EntryPointNotFoundException) { } }
            return rows;
        }

        // ---------- SNMP test trap: one v2c notification to your trap receiver (send only - AdeeboMeter never receives traps)
        static byte[] Tlv(byte t, byte[] v) { return Snmp.Tlv(t, v); }
        static byte[] Cat(params byte[][] p) { return p.SelectMany(x => x).ToArray(); }
        static byte[] Int(long v) { var b = new List<byte>(); do { b.Insert(0, (byte)v); v >>= 8; } while (v != 0 && v != -1); if (v == 0 && (b[0] & 0x80) != 0) b.Insert(0, 0); return Tlv(2, b.ToArray()); }
        static byte[] Vb(string oid, byte[] val) { return Tlv(0x30, Cat(Snmp.OidBytes(oid), val)); }   /* 20 Dec: OidBytes is already the whole OID (06 len ...) - wrapped twice, receivers dropped the trap */
        public static byte[] TrapPacket(string community, uint ticks, int reqId, string text)
        {
            var up = BitConverter.GetBytes(ticks).Reverse().SkipWhile((x, i) => x == 0 && i < 3).ToList();
            if ((up[0] & 0x80) != 0) up.Insert(0, 0);   /* TimeTicks is encoded like an INTEGER: a top bit set would read as negative */
            var vbs = Tlv(0x30, Cat(Vb("1.3.6.1.2.1.1.3.0", Tlv(0x43, up.ToArray())), Vb("1.3.6.1.6.3.1.1.4.1.0", Snmp.OidBytes("1.3.6.1.4.1.8072.2.3.0.1")), Vb("1.3.6.1.2.1.1.1.0", Tlv(4, Encoding.UTF8.GetBytes(text)))));
            var pdu = Tlv(0xA7, Cat(Int(reqId), Int(0), Int(0), vbs));
            return Tlv(0x30, Cat(Int(1), Tlv(4, Encoding.UTF8.GetBytes(community)), pdu));
        }
        public static List<string[]> Trap(Monitor m, string target, string community, string ok)
        {
            var rows = new List<string[]>(); if (!Allowed(m, ok, rows)) return rows;
            string h; int port; if (!Split(target, 162, out h, out port)) { rows.Add(R(2, "Receiver", "type the trap receiver - host or host:port (UDP 162)", "", "u")); return rows; }
            var a = Addr(h); if (a == null) { rows.Add(R(2, "Receiver", "couldn't find " + h, "", "m")); return rows; } string notOne = NotOne(a); if (notOne != "") { rows.Add(R(2, "Receiver", notOne, "Traffic Lab sends to one device only - never to a whole network.", "")); return rows; }
            string cm = (community ?? "").Trim(); if (cm == "") cm = "public";
            string text = "AdeeboMeter test trap from " + Environment.MachineName + " at " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            var pkt = TrapPacket(cm, (uint)(Environment.TickCount & 0x7FFFFFFF) / 10, new Random().Next(1, int.MaxValue), text);
            try { using (var u = new UdpClient(a.AddressFamily)) u.Send(pkt, pkt.Length, new IPEndPoint(a, port)); }
            catch (SocketException e) { rows.Add(R(2, a + ":" + port, "couldn't send: " + e.Message, "No route to it from this PC, or Windows refused the send.", "m")); return rows; }   /* finding 37: a row, like the other senders */
            Log("snmp trap to " + a + ":" + port);
            rows.Add(R(0, "Sent to " + a + ":" + port + " (UDP)", "SNMPv2c trap · heartbeat test (1.3.6.1.4.1.8072.2.3.0.1) · \"" + text + "\"", "Traps are never confirmed - look for it on the receiver. Nothing on a device is changed, and AdeeboMeter never listens for traps.", "m"));
            return rows;
        }

        // ---------- NetFlow v5 test: one flow record, so you can see the collector receives and decodes this PC
        public static byte[] FlowPacket(IPAddress src, IPAddress dst, uint uptimeMs, uint seq)
        {
            var p = new byte[24 + 48]; long unix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
            Action<int, uint> u32 = (o, v) => { p[o] = (byte)(v >> 24); p[o + 1] = (byte)(v >> 16); p[o + 2] = (byte)(v >> 8); p[o + 3] = (byte)v; };
            Action<int, int> u16 = (o, v) => { p[o] = (byte)(v >> 8); p[o + 1] = (byte)v; };
            u16(0, 5); u16(2, 1); u32(4, uptimeMs); u32(8, (uint)unix); u32(12, 0); u32(16, seq);
            int r = 24; Array.Copy(src.GetAddressBytes(), 0, p, r, 4); Array.Copy(dst.GetAddressBytes(), 0, p, r + 4, 4);
            u32(r + 16, 1); u32(r + 20, 100); u32(r + 24, uptimeMs > 1000 ? uptimeMs - 1000 : 0); u32(r + 28, uptimeMs); u16(r + 32, 50000); u16(r + 34, 9); p[r + 38] = 17;   /* 1 packet, 100 bytes, UDP to the discard port */
            return p;
        }
        public static List<string[]> Flow(Monitor m, string target, string ok)
        {
            var rows = new List<string[]>(); if (!Allowed(m, ok, rows)) return rows;
            string h; int port; if (!Split(target, 2055, out h, out port)) { rows.Add(R(2, "Collector", "type the collector - host or host:port (UDP 2055)", "", "u")); return rows; }
            var a = Addr(h); if (a == null || a.AddressFamily != AddressFamily.InterNetwork) { rows.Add(R(2, "Collector", a == null ? "couldn't find " + h : "NetFlow v5 needs an IPv4 collector", "", "m")); return rows; } string notOne = NotOne(a); if (notOne != "") { rows.Add(R(2, "Collector", notOne, "Traffic Lab sends to one device only - never to a whole network.", "")); return rows; }
            IPAddress me; var dst = IPAddress.Parse("192.0.2.10");
            try
            {
                using (var s = new UdpClient(AddressFamily.InterNetwork)) { s.Connect(a, port); me = ((IPEndPoint)s.Client.LocalEndPoint).Address; }
                var pkt = FlowPacket(me, dst, (uint)(Environment.TickCount & 0x7FFFFFFF), 1);
                using (var u = new UdpClient(AddressFamily.InterNetwork)) u.Send(pkt, pkt.Length, new IPEndPoint(a, port));
            }
            catch (SocketException e) { rows.Add(R(2, a + ":" + port, "couldn't send: " + e.Message, "No route to it from this PC, or Windows refused the send.", "m")); return rows; }   /* finding 37 */
            Log("netflow v5 test to " + a + ":" + port);
            rows.Add(R(0, "Sent to " + a + ":" + port + " (UDP)", "NetFlow v5 · 1 flow: " + me + ":50000 -> " + dst + ":9 UDP, 1 packet, 100 bytes", "Look for that flow on the collector. 192.0.2.10 is a documentation address - nothing real is involved. Never confirmed by the collector.", "m"));
            return rows;
        }
    }
}
