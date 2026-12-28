// AdeeboMeter for Linux - the only things that leave the device: a ping, a connection that is opened and closed, a name lookup, and
// on a network where nothing ever answered, the sign-in test page. A question that wasn't allowed out is "not known", never "dead".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace AdeeboMeter
{
    static class Ping
    {
        public static volatile bool Allowed = true; static ushort seq; static int kind = -1;   /* kind: 0 a raw socket, 1 Linux' unprivileged ping socket */
        static Socket Open(AddressFamily f)
        {
            var p = f == AddressFamily.InterNetwork ? ProtocolType.Icmp : ProtocolType.IcmpV6;
            foreach (var k in kind >= 0 ? new[] { kind, 1 - kind } : new[] { 0, 1 }) try { var s = new Socket(f, k == 0 ? SocketType.Raw : SocketType.Dgram, p); kind = k; return s; } catch (SocketException) { }
            return null;
        }
        // may this program ping at all? Asked at the start and now and then
        public static bool Test() { using (var s = Open(AddressFamily.InterNetwork)) { Allowed = s != null; return Allowed; } }
        // ms; NaN = no answer; -1 = it couldn't be asked (not allowed, or this device's own firewall stops it)
        // via: the adapter it has to leave by. A router's address can exist twice, at home and at the far end of a VPN: the far one must not answer for it
        public static double Ms(string host, int timeout = 1000, string via = "")
        {
            IPAddress to; if (string.IsNullOrEmpty(host) || !IPAddress.TryParse(host, out to)) return -1; bool six = to.AddressFamily == AddressFamily.InterNetworkV6;
            using (var s = Open(to.AddressFamily))
            {
                if (s == null) { Allowed = false; return -1; } if (via != "") try { s.SetRawSocketOption(1, 25, Encoding.ASCII.GetBytes(via + "\0")); } catch (SocketException) { }   /* SO_BINDTODEVICE; not allowed: asked the way everything goes */
                var key = RandomNumberGenerator.GetBytes(16); ushort id = (ushort)(key[0] << 8 | key[1]), sq = ++seq; var m = new byte[8 + 32]; m[0] = six ? (byte)128 : (byte)8; m[4] = (byte)(id >> 8); m[5] = (byte)id; m[6] = (byte)(sq >> 8); m[7] = (byte)sq; Buffer.BlockCopy(key, 0, m, 8, 16);
                if (!six) { int c = Sum(m); m[2] = (byte)(c >> 8); m[3] = (byte)c; }   /* IPv6: Linux fills it in */
                var sw = Stopwatch.StartNew();
                try { s.SendTo(m, new IPEndPoint(to, 0)); Allowed = true; }
                catch (SocketException e) { if (e.SocketErrorCode != SocketError.AccessDenied && e.NativeErrorCode != 1 && e.SocketErrorCode != SocketError.OperationNotSupported) return double.NaN; Allowed = false; return -1; }
                var b = new byte[2048];
                while (true)
                {
                    int left = timeout - (int)sw.ElapsedMilliseconds; if (left <= 0) return double.NaN; int n;
                    try { if (!s.Poll(left * 1000, SelectMode.SelectRead)) return double.NaN; EndPoint from = new IPEndPoint(six ? IPAddress.IPv6Any : IPAddress.Any, 0); n = s.ReceiveFrom(b, ref from); } catch (SocketException) { return double.NaN; }
                    double ms = sw.Elapsed.TotalMilliseconds; int at = !six && n > 0 && b[0] >> 4 == 4 && b[0] != 0 && (b[0] & 15) >= 5 ? (b[0] & 15) * 4 : 0;
                    if (n - at >= 24 && b[at] == (six ? 129 : 0) && b.AsSpan(at + 8, 16).SequenceEqual(key)) return Math.Max(1, Math.Round(ms));   /* our own 16 random bytes: nobody else's answer */
                }
            }
        }
        static int Sum(byte[] m) { uint s = 0; for (int i = 0; i < m.Length; i += 2) s += (uint)(m[i] << 8 | m[i + 1]); while (s >> 16 != 0) s = (s & 0xFFFF) + (s >> 16); return (int)(~s & 0xFFFF); }
    }
    static class Tcp
    {
        // how long a connection takes to open; NaN = it didn't. Nothing is sent over it
        public static double Ms(IPAddress to, int port, int timeout)
        {
            Socket s; try { s = new Socket(to.AddressFamily, SocketType.Stream, ProtocolType.Tcp); } catch (SocketException) { return double.NaN; } using (s)
            {
                s.Blocking = false; var sw = Stopwatch.StartNew();
                try { s.Connect(new IPEndPoint(to, port)); } catch (SocketException e) { if (e.SocketErrorCode != SocketError.WouldBlock && e.SocketErrorCode != SocketError.InProgress) return double.NaN; }
                try { if (!s.Poll(timeout * 1000, SelectMode.SelectWrite)) return double.NaN; double ms = sw.Elapsed.TotalMilliseconds; int err = (int)s.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error); return err == 0 ? ms : double.NaN; } catch (SocketException) { return double.NaN; }
            }
        }
    }
    static class Names
    {
        public const int Port = 53; internal static int TestPort = Port;
        // one lookup of a name nobody asked before, so no memory on the way can answer for a dead line. "No such name" is a good answer:
        // the server and the line behind it work. ms, or NaN = failed; -1 = there is nobody to ask
        public static double Ms(List<string> servers, string domain)
        {
            if (servers.Count == 0) return -1; var all = Stopwatch.StartNew();
            for (int go = 0; go < 2; go++) foreach (var sv in servers.Take(3))   /* every server once before one gets a second try. What a dead first one costs is part of the time: every program here waits for it too */
                {
                    if (all.ElapsedMilliseconds > 6000) return double.NaN; IPAddress ip; if (!IPAddress.TryParse(sv, out ip)) continue; double ms = One(ip, "a" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant() + "." + domain, 1500); if (ms >= 0) return sv == servers[0] && go == 0 ? ms : all.Elapsed.TotalMilliseconds;
                }
            return double.NaN;
        }
        const double Refused = -2; public static volatile bool Liar;   /* the last answer gave an address for a name that doesn't exist: this server makes answers up, so they don't prove that the line works */
        internal static byte[] Question(string name, ushort id)
        {
            var b = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 }; foreach (var part in name.Split('.')) { b.Add((byte)part.Length); b.AddRange(Encoding.ASCII.GetBytes(part)); } b.Add(0); b.AddRange(new byte[] { 0, 1, 0, 1 }); return b.ToArray();
        }
        // is this the answer to that question? 0 or 3 (no such name) = it works; another number = the server said it can't; -1 = not ours
        internal static int Code(byte[] q, byte[] a, int n) { if (n < 12 || a[0] != q[0] || a[1] != q[1] || (a[2] & 0x80) == 0) return -1; if (n < q.Length || !a.AsSpan(12, q.Length - 12).SequenceEqual(q.AsSpan(12))) return a[4] == 0 && a[5] == 0 && (a[3] & 15) != 0 ? a[3] & 15 : -1; return a[3] & 15; }
        static double One(IPAddress server, string name, int timeout)
        {
            var q = Question(name, (ushort)RandomNumberGenerator.GetInt32(65536)); try   /* the socket too: a system without IPv6 can't even make one for an IPv6 server */
            {
                var sw = Stopwatch.StartNew(); var b = new byte[4096]; using (var s = new Socket(server.AddressFamily, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect(server, TestPort); s.Send(q);
                    while (true) { int left = timeout - (int)sw.ElapsedMilliseconds; if (left <= 0 || !s.Poll(left * 1000, SelectMode.SelectRead)) return double.NaN; int c = Code(q, b, s.Receive(b)); if (c == 0 || c == 3) { Liar = c == 0 && (b[6] | b[7]) != 0; return sw.Elapsed.TotalMilliseconds; } if (c > 0) return Refused; }
                }
            }
            catch (SocketException) { return Refused; }
        }
    }
    static class SignIn
    {
        // the web's plain test page, the one Windows uses: anything else in its place is a sign-in page. 0 none, 1 another page, 2 sent elsewhere (or a form), 3 the real page,
        // 4 another page, but from an address at home: a router's own "no internet" page looks like that too. A name that a blocker points at this device says nothing
        public static int Look()
        {
            if (!Cfg.Portal) return 0;   /* sign_in_check=no: this page is never asked, for whatever reason */
            try
            {
                var ips = Resolve("www.msftconnecttest.com"); if (ips == null) return 0;
                using (var s = new Socket(ips.AddressFamily, SocketType.Stream, ProtocolType.Tcp))
                {
                    s.SendTimeout = 4000; s.ReceiveTimeout = 4000; var ar = s.BeginConnect(ips, 80, null, null); if (!ar.AsyncWaitHandle.WaitOne(4000)) return 0; s.EndConnect(ar); if (IPAddress.IsLoopback(((IPEndPoint)s.RemoteEndPoint).Address) || ((IPEndPoint)s.LocalEndPoint).Address.Equals(((IPEndPoint)s.RemoteEndPoint).Address)) return 0;
                    s.Send(Encoding.ASCII.GetBytes("GET /connecttest.txt HTTP/1.1\r\nHost: www.msftconnecttest.com\r\nUser-Agent: AdeeboMeter\r\nConnection: close\r\n\r\n"));
                    var b = new byte[8192]; int n = 0; var sw = Stopwatch.StartNew(); while (n < b.Length && sw.ElapsedMilliseconds < 5000) { int g = s.Receive(b, n, b.Length - n, SocketFlags.None); if (g <= 0) break; n += g; }
                    int k = Kind(Encoding.Latin1.GetString(b, 0, n)); return k != 0 && k != 3 && NetWatch.HomeRouter(ips.ToString()) ? 4 : k;
                }
            }
            catch (SocketException) { return 0; }
        }
        internal static int Kind(string answer)
        {
            if (!answer.StartsWith("HTTP/", StringComparison.Ordinal)) return 0; var p = answer.Split(' '); int st; if (p.Length < 2 || !int.TryParse(p[1].Substring(0, Math.Min(3, p[1].Length)), NumberStyles.Integer, CultureInfo.InvariantCulture, out st)) return 0; if (st >= 300 && st < 400 || st == 511) return 2;
            int i = answer.IndexOf("\r\n\r\n", StringComparison.Ordinal); string body = i < 0 ? "" : answer.Substring(i + 4); if (st == 200 && body.StartsWith("Microsoft Connect Test", StringComparison.Ordinal)) return 3; if (st != 200 || body.Trim() == "") return 0; string low = body.ToLowerInvariant(); return low.Contains("<form") ? 2 : low.Contains("<html") || low.Contains("<!doctype") ? 1 : 0;
        }
        static IPAddress Resolve(string name) { var t = Dns.GetHostAddressesAsync(name); try { if (!t.Wait(5000)) return null; return t.Result.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? t.Result.FirstOrDefault(); } catch (AggregateException) { return null; } }
    }
}
