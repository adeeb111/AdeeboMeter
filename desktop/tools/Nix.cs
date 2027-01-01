// AdeeboMeter's tools on Linux - what the Windows app's own tool code asks Windows for, asked of Linux instead. The tools (src/) call these
// between #if LINUX and #endif; everything else in them is the same code on both.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdeeboMeter
{
    // every "new Ping()" in the shared files means this one here: .NET's own refuses an ordinary user a ping of a set size, and starts a program for each
    sealed class PingReply { public IPStatus Status; public IPAddress Address = IPAddress.Any; public long RoundtripTime; public PingOptions Options; public byte[] Buffer = new byte[0]; }
    sealed class Ping : IDisposable
    {
        public PingReply Send(string to, int ms) { IPAddress a; if (!IPAddress.TryParse(to, out a)) try { a = Dns.GetHostAddresses(to).FirstOrDefault(); } catch (SocketException e) { throw new PingException("no address for " + to, e); } if (a == null) throw new PingException("no address for " + to); return Send(a, ms); }
        public PingReply Send(IPAddress to, int ms) { return Send(to, ms, new byte[32], new PingOptions(128, false)); }
        public PingReply Send(IPAddress to, int ms, byte[] b, PingOptions o = null)
        {
            var r = Nix.Echo(to, b.Length, o == null ? 128 : o.Ttl, o != null && o.DontFragment, ms, 0); IPAddress a; if (!IPAddress.TryParse(r.From ?? "", out a)) a = to;
            return new PingReply { Address = a, RoundtripTime = Math.Max(0, r.Rtt), Status = r.Status == Icmp.Ok ? IPStatus.Success : r.Status == Icmp.TtlExpired ? IPStatus.TtlExpired : r.Status == Icmp.TooBig ? IPStatus.PacketTooBig : r.Status == Icmp.NetUnreach ? IPStatus.DestinationNetworkUnreachable : r.Status == Icmp.HostUnreach ? IPStatus.DestinationHostUnreachable : IPStatus.TimedOut };
        }
        public void Dispose() { }
    }
    sealed class NotAllowed : Exception { public NotAllowed(string s) : base(s) { } }   /* asked, and this user may not: never counted as "no answer" */
    static partial class Nix
    {
        [DllImport("libc", SetLastError = true)] static extern unsafe nint recvmsg(int fd, void* msg, int flags);
        static ushort seq;
        public static string Read(string f) { try { return File.ReadAllText(f); } catch (IOException) { return ""; } catch (UnauthorizedAccessException) { return ""; } }
        public const string Hosts = "/etc/hosts";
        // signed in to a company's directory (Active Directory, FreeIPA): its machine key is here
        public static bool Company() { return File.Exists("/etc/krb5.keytab") || File.Exists("/etc/sssd/sssd.conf"); }

        // ---------- one ping, with everything the Windows call can ask for; what went wrong on the way comes from the socket's error queue
        public static Icmp.Res Echo(IPAddress to, int size, int ttl, bool df, int timeout, byte tos)
        {
            var r = new Icmp.Res(); bool six = to.AddressFamily == AddressFamily.InterNetworkV6; Socket s; var kind = six ? ProtocolType.IcmpV6 : ProtocolType.Icmp;
            try { s = new Socket(to.AddressFamily, SocketType.Dgram, kind); } catch (SocketException) { return ByHand(to, size, ttl, df, timeout, tos); }   /* this user may not open one (net.ipv4.ping_group_range) */
            using (s)
            {
                Action<int, int, int> set = (l, o, v) => s.SetRawSocketOption(l, o, BitConverter.GetBytes(v)); int ip = six ? 41 : 0; set(ip, six ? 16 : 2, Math.Max(1, Math.Min(255, ttl))); set(ip, six ? 25 : 11, 1); if (!six && tos != 0) set(0, 1, tos); set(ip, six ? 23 : 10, df ? 3 : 0); s.ReceiveBufferSize = 262144;
                var m = new byte[8 + Math.Max(0, Math.Min(Icmp.MaxPayload, size))]; m[0] = six ? (byte)128 : (byte)8; ushort q = ++seq; m[6] = (byte)(q >> 8); m[7] = (byte)q; for (int i = 8; i < m.Length; i++) m[i] = (byte)('a' + (i - 8) % 23);
                var t = Stopwatch.StartNew(); try { s.SendTo(m, new IPEndPoint(to, 0)); } catch (SocketException e) { r.Status = e.SocketErrorCode == SocketError.MessageSize ? Icmp.TooBig : e.SocketErrorCode == SocketError.NetworkUnreachable ? Icmp.NetUnreach : Icmp.HostUnreach; return r; }
                var b = new byte[70000]; EndPoint from = new IPEndPoint(six ? IPAddress.IPv6Any : IPAddress.Any, 0);
                while (t.ElapsedMilliseconds < timeout)
                {
                    IPAddress who; int type, code; if (Told((int)s.SafeHandle.DangerousGetHandle(), six, out who, out type, out code)) { r.From = who == null ? "" : who.ToString(); r.Rtt = (long)Math.Round(t.Elapsed.TotalMilliseconds); r.Status = type == (six ? 3 : 11) ? Icmp.TtlExpired : type == (six ? 2 : 3) && (six || code == 4) ? Icmp.TooBig : code == 0 ? Icmp.NetUnreach : Icmp.HostUnreach; return r; }
                    try { if (!s.Poll(20000, SelectMode.SelectRead)) continue; s.Blocking = false; int n = s.ReceiveFrom(b, ref from); if (n >= 8 && b[0] == (six ? 129 : 0) && b[6] == m[6] && b[7] == m[7]) { r.Status = Icmp.Ok; r.From = ((IPEndPoint)from).Address.ToString(); r.Rtt = (long)Math.Round(t.Elapsed.TotalMilliseconds); return r; } } catch (SocketException) { }
                }
                return r;
            }
        }
        // the system's own ping program, which may always ask; its answer has no marking (tos). Not there either: said, never shown as "lost"
        static Icmp.Res ByHand(IPAddress to, int size, int ttl, bool df, int timeout, byte tos)
        {
            if (tos != 0) throw new NotAllowed("this user may not send marked pings on this system (net.ipv4.ping_group_range)");
            var i = new ProcessStartInfo("ping") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = "/" }; i.Environment["LC_ALL"] = "C"; var C = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var a in new[] { to.AddressFamily == AddressFamily.InterNetworkV6 ? "-6" : "-4", "-n", "-c", "1", "-W", (Math.Max(200, timeout) / 1000.0).ToString("0.0", C), "-s", Math.Max(0, Math.Min(Icmp.MaxPayload, size)).ToString(C), "-t", Math.Max(1, Math.Min(255, ttl)).ToString(C), "-M", df ? "do" : "dont", to.ToString() }) i.ArgumentList.Add(a);
            try
            {
                using (var p = Process.Start(i)) { var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync(); if (!p.WaitForExit(timeout + 3000)) { p.Kill(); return new Icmp.Res(); } return Heard(o.Result + "\n" + e.Result); }
            }
            catch (System.ComponentModel.Win32Exception) { throw new NotAllowed("this user may not ping on this system (install the package iputils-ping)"); }
        }
        // a name's addresses, with the numbers the app knows: 9003 no such name, 9501 none of this kind, 1460 no answer in time
        public static int Addresses(string host, bool six, List<IPAddress> into)
        {
            try { var a = Dns.GetHostAddresses(host, six ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork); into.AddRange(a); return a.Length > 0 ? 0 : 9501; }
            catch (SocketException e) { return e.SocketErrorCode == SocketError.HostNotFound ? 9003 : e.SocketErrorCode == SocketError.NoData ? 9501 : e.SocketErrorCode == SocketError.TryAgain || e.SocketErrorCode == SocketError.TimedOut ? 1460 : 9002; }
        }
        // the Wi-Fi networks around, as the engine's own answer (wifi_nearby --json) tells them
        public static string WifiAnswer = "", MyAp = "\u0001";
        public static List<WlanApi.Bss> Heard2(out string err)
        {
            var r = new List<WlanApi.Bss>(); err = ""; var d = Json.Parse(WifiAnswer) as Dictionary<string, object>; object o; var l = d != null && d.TryGetValue("networks", out o) ? o as List<object> : null; if (l == null) return r; foreach (var x in l)
            {
                var n = x as Dictionary<string, object>; if (n == null) continue; Func<string, string> s = k => { object v; return n.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : ""; }; double ch, pct; double.TryParse(s("channel"), NumberStyles.Float, CultureInfo.InvariantCulture, out ch); double.TryParse(s("signal_pct"), NumberStyles.Float, CultureInfo.InvariantCulture, out pct); string b = s("band_ghz"); if (ch < 1) continue;
                r.Add(new WlanApi.Bss { Ssid = s("name"), Sec = s("security"), Channel = (int)ch, Rssi = (int)(pct / 2 - 100), Bssid = s("yours") == "True" ? MyAp : " ", FreqMHz = b == "6" ? 5950 + 5 * (int)ch : b == "5" ? 5000 + 5 * (int)ch : ch == 14 ? 2484 : 2407 + 5 * (int)ch, Band = b + " GHz" });
            }
            return r;
        }
        internal static Icmp.Res Heard(string s)
        {
            var r = new Icmp.Res(); var m = System.Text.RegularExpressions.Regex.Match(s, @"bytes from ([0-9a-fA-F:.]+?):? .*time[=<]([0-9.]+) ?ms"); if (m.Success) { r.Status = Icmp.Ok; r.From = m.Groups[1].Value; r.Rtt = (long)Math.Round(double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)); return r; }
            m = System.Text.RegularExpressions.Regex.Match(s, @"^From ([0-9a-fA-F:.]+?):? ", System.Text.RegularExpressions.RegexOptions.Multiline); if (m.Success) r.From = m.Groups[1].Value; Func<string, bool> has = w => s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
            if (has("time to live exceeded") || has("hop limit")) r.Status = Icmp.TtlExpired; else if (has("frag needed") || has("message too long") || has("packet too big")) r.Status = Icmp.TooBig; else if (has("network is unreachable") || has("net unreachable")) r.Status = Icmp.NetUnreach; else if (has("unreachable") || has("refused") || has("filtered") || has("not permitted") && !has("socket")) r.Status = Icmp.HostUnreach; else if (has("not permitted") || has("missing cap_net_raw")) throw new NotAllowed("this user may not ping on this system"); return r;
        }
        static unsafe bool Told(int fd, bool six, out IPAddress who, out int type, out int code)
        {
            who = null; type = code = 0; byte* name = stackalloc byte[64], data = stackalloc byte[256], ctl = stackalloc byte[512]; long* iov = stackalloc long[2]; iov[0] = (long)data; iov[1] = 256; long* msg = stackalloc long[7]; msg[0] = (long)name; msg[1] = 64; msg[2] = (long)iov; msg[3] = 1; msg[4] = (long)ctl; msg[5] = 512; msg[6] = 0;
            if (recvmsg(fd, msg, 0x2000 | 0x40) < 0) return false; long len = msg[5], at = 0; while (at + 16 <= len)
            {
                long l = *(long*)(ctl + at); int level = *(int*)(ctl + at + 8), kind = *(int*)(ctl + at + 12); if (l < 16) break;
                if (level == (six ? 41 : 0) && kind == (six ? 25 : 11) && l >= 16 + 16) { byte* e = ctl + at + 16; if (e[4] == 1) { type = six ? 2 : 3; code = *(int*)e == 90 ? 4 : *(int*)e == 101 ? 0 : 1; if (six && *(int*)e != 90) type = 1; return true; } type = e[5]; code = e[6]; byte* sa = e + 16; ushort f = *(ushort*)sa; if (f == 2) who = new IPAddress(new ReadOnlySpan<byte>(sa + 4, 4)); else if (f == 10) who = new IPAddress(new ReadOnlySpan<byte>(sa + 8, 16)); return true; }
                at += (l + 7) & ~7;
            }
            return false;
        }

        // ---------- was this certificate really signed with that one's key? A way of signing it doesn't know is an error, never a "no"
        public static bool SignedBy(X509Certificate2 subject, X509Certificate2 issuer)
        {
            var c = new AsnReader(subject.RawData, AsnEncodingRules.DER).ReadSequence(); byte[] body = c.PeekEncodedValue().ToArray(); c.ReadEncodedValue(); var alg = c.ReadSequence(); string oid = alg.ReadObjectIdentifier(); int unused; byte[] sig = c.ReadBitString(out unused);
            if (oid == "1.3.101.112" || oid == "1.3.101.113") throw new NotSupportedException("this certificate is signed with " + (oid == "1.3.101.112" ? "Ed25519" : "Ed448") + ", which can't be checked here");
            HashAlgorithmName h; bool pss = oid == "1.2.840.113549.1.1.10"; if (pss) h = PssHash(alg); else switch (oid)
            {
                case "1.2.840.113549.1.1.5": case "1.2.840.10045.4.1": h = HashAlgorithmName.SHA1; break; case "1.2.840.113549.1.1.11": case "1.2.840.10045.4.3.2": h = HashAlgorithmName.SHA256; break; case "1.2.840.113549.1.1.12": case "1.2.840.10045.4.3.3": h = HashAlgorithmName.SHA384; break; case "1.2.840.113549.1.1.13": case "1.2.840.10045.4.3.4": h = HashAlgorithmName.SHA512; break; case "1.2.840.113549.1.1.4": h = HashAlgorithmName.MD5; break;
                default: throw new NotSupportedException("this certificate is signed in a way that can't be checked here (" + oid + ")");
            }
            using (var r = issuer.GetRSAPublicKey()) if (r != null) return r.VerifyData(body, sig, h, pss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1); using (var e = issuer.GetECDsaPublicKey()) if (e != null) return e.VerifyData(body, sig, h, DSASignatureFormat.Rfc3279DerSequence); throw new NotSupportedException("the issuer's kind of key can't be used here");
        }
        // a root everyone's system came with (Mozilla's list), or one that someone added to this machine
        public static bool PublicRoot(X509Certificate2 root)
        {
            Func<string, bool> has = dir => { try { return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Take(2000).Any(f => { try { using (var c = X509CertificateLoader.LoadCertificateFromFile(f)) return c.Thumbprint == root.Thumbprint; } catch (CryptographicException) { return false; } }); } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } };
            if (Directory.Exists("/usr/share/ca-certificates/mozilla")) return has("/usr/share/ca-certificates/mozilla"); return !new[] { "/usr/local/share/ca-certificates", "/etc/pki/ca-trust/source/anchors", "/etc/ca-certificates/trust-source/anchors" }.Any(has);
        }
        static HashAlgorithmName PssHash(AsnReader alg)
        {
            if (alg.HasData) { var p = alg.ReadSequence(); var t = new Asn1Tag(TagClass.ContextSpecific, 0, true); if (p.HasData && p.PeekTag().HasSameClassAndValue(t)) { string o = p.ReadSequence(t).ReadSequence().ReadObjectIdentifier(); return o == "2.16.840.1.101.3.4.2.1" ? HashAlgorithmName.SHA256 : o == "2.16.840.1.101.3.4.2.2" ? HashAlgorithmName.SHA384 : o == "2.16.840.1.101.3.4.2.3" ? HashAlgorithmName.SHA512 : HashAlgorithmName.SHA1; } } return HashAlgorithmName.SHA1;
        }

        // ---------- the network this machine is on
        public static List<Arp.Entry> Neighbours(out bool failed)
        {
            var l = new List<Arp.Entry>(); string t = Read("/proc/net/arp"); failed = t == ""; foreach (var x in t.Split('\n').Skip(1)) { var f = x.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (f.Length < 6 || f[3] == "00:00:00:00:00:00" || f[2] == "0x0") continue; l.Add(new Arp.Entry { Ip = f[0], Mac = f[3].ToLowerInvariant(), IfIndex = Index(f[5]), Dynamic = f[2] != "0x6" }); } return l;
        }
        public static int Index(string iface) { int n; return int.TryParse(Read("/sys/class/net/" + iface + "/ifindex").Trim(), out n) ? n : 0; }
        // interface, destination, gateway, mask, metric - the numbers as the kernel keeps them (first byte lowest)
        public sealed class Way { public string Iface = ""; public uint Dest, Gate, Mask; public int Metric; }
        public static List<Way> Ways()
        {
            var l = new List<Way>(); foreach (var x in Read("/proc/net/route").Split('\n').Skip(1)) { var f = x.Split('\t'); if (f.Length < 8) continue; uint d, g, m; int fl, me; if (uint.TryParse(f[1], NumberStyles.HexNumber, null, out d) && uint.TryParse(f[2], NumberStyles.HexNumber, null, out g) && uint.TryParse(f[7], NumberStyles.HexNumber, null, out m) && int.TryParse(f[3], NumberStyles.HexNumber, null, out fl) && int.TryParse(f[6], out me) && (fl & 1) != 0 && (fl & 0x200) == 0) l.Add(new Way { Iface = f[0], Dest = d, Gate = g, Mask = m, Metric = me }); } return l;
        }
        static uint Net(uint v) { return (uint)IPAddress.NetworkToHostOrder((int)v); }
        public static Way Best(uint dest) { return Ways().Where(w => (dest & w.Mask) == w.Dest).OrderByDescending(w => Net(w.Mask)).ThenBy(w => w.Metric).FirstOrDefault(); }
        public static string NameOf(string ip) { IPAddress a; if (!IPAddress.TryParse(ip ?? "", out a)) return ""; try { var t = Dns.GetHostEntryAsync(a); return t.Wait(5000) && t.Result.HostName != ip ? t.Result.HostName : ""; } catch (AggregateException) { return ""; } }
        // what the Windows app's sampler keeps about the connection, read once for this tool
        public static void Fill(Monitor m)
        {
            var w = Ways().Where(x => x.Dest == 0 && x.Mask == 0 && x.Gate != 0).OrderBy(x => x.Metric).FirstOrDefault(); var all = Nics.All(); var n = w == null ? null : all.FirstOrDefault(x => x.Name == w.Iface);
            lock (m.L)
            {
                m.VpnUp = all.Any(x => x.OperationalStatus != OperationalStatus.Down && Tunnel(x.Name)); if (n == null) return; m.Primary = n; m.Adapter = n.Name; m.IfaceId = n.Id; m.Gateway = new IPAddress(w.Gate).ToString(); m.AdapterKind = Directory.Exists("/sys/class/net/" + n.Name + "/phy80211") ? "Wi-Fi" : "LAN";
                string mac = Neighbours(out _).Where(x => x.Ip == m.Gateway).Select(x => x.Mac).FirstOrDefault() ?? ""; Brain.NetKey = (mac != "" ? mac : m.Gateway).Replace(':', '-'); Brain.NetLabel = m.AdapterKind + " via " + m.Gateway;
                var p = n.GetIPProperties(); var a = p.UnicastAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork); if (a != null) m.LocalIp = a.Address.ToString(); m.DnsServer = string.Join(", ", Servers()); if (n.Speed > 0 && n.Speed < 1000000000000) m.LinkSpeed = (n.Speed / 1000000).ToString(CultureInfo.InvariantCulture) + " Mbps";
            }
        }
        static bool Tunnel(string n) { return n.StartsWith("tun", StringComparison.Ordinal) || n.StartsWith("wg", StringComparison.Ordinal) || n.StartsWith("ppp", StringComparison.Ordinal) || n.StartsWith("tailscale", StringComparison.Ordinal) || n.StartsWith("nordlynx", StringComparison.Ordinal) || n.StartsWith("proton", StringComparison.Ordinal); }
        public static List<string> Servers()
        {
            Func<string, List<string>> of = f => Read(f).Split('\n').Where(l => l.StartsWith("nameserver ", StringComparison.Ordinal)).Select(l => l.Substring(11).Trim()).ToList(); var s = of("/etc/resolv.conf"); if (s.Count > 0 && s.All(x => x == "127.0.0.53")) { var real = of("/run/systemd/resolve/resolv.conf"); if (real.Count > 0) return real; } return s;
        }
    }
}
