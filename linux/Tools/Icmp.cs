// AdeeboMeter for Linux - one ping, one step of a trace, also for an ordinary user. A ping socket where the system allows it, else a small
// UDP packet; a router on the way that drops it says so, and Linux keeps that in the socket's error queue.
using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace AdeeboMeter
{
    static class Icmp
    {
        [DllImport("libc", SetLastError = true)] static extern unsafe nint recvmsg(int fd, void* msg, int flags);
        static ushort seq;
        // the first time the program itself is what takes long: got over with on this device, before anything is timed
        public static void Warm() { for (int i = 0; i < 3; i++) { Ms(IPAddress.Loopback, 200); Tcp.Ms(IPAddress.Loopback, 9, 100); } }
        public static double Ms(IPAddress to, int timeout) { IPAddress w; bool end, no; double ms = Hop(to, 64, timeout, out w, out end, out no); return end ? ms : double.NaN; }
        // who answered after so many steps, and whether that was the end of the way; no: it said that nothing gets there from here
        public static double Hop(IPAddress to, int ttl, int timeout, out IPAddress who, out bool end, out bool no)
        {
            who = null; end = no = false; bool six = to.AddressFamily == AddressFamily.InterNetworkV6, udp = false; Socket s = null; try { s = new Socket(to.AddressFamily, SocketType.Dgram, six ? ProtocolType.IcmpV6 : ProtocolType.Icmp); } catch (SocketException) { udp = true; s = new Socket(to.AddressFamily, SocketType.Dgram, ProtocolType.Udp); }
            using (s)
            {
                s.SetRawSocketOption(six ? 41 : 0, six ? 16 : 2, BitConverter.GetBytes(ttl)); s.SetRawSocketOption(six ? 41 : 0, six ? 25 : 11, BitConverter.GetBytes(1)); var m = new byte[40]; m[0] = six ? (byte)128 : (byte)8; seq++; m[6] = (byte)(seq >> 8); m[7] = (byte)seq; if (!six) { uint c = 0; for (int i = 0; i < m.Length; i += 2) c += (uint)(m[i] << 8 | m[i + 1]); c = (c & 0xFFFF) + (c >> 16); c = ~(c + (c >> 16)); m[2] = (byte)(c >> 8); m[3] = (byte)c; }
                var t = Stopwatch.StartNew(); try { s.SendTo(m, new IPEndPoint(to, udp ? 33434 + ttl : 0)); } catch (SocketException) { return double.NaN; } var b = new byte[512]; EndPoint from = new IPEndPoint(six ? IPAddress.IPv6Any : IPAddress.Any, 0);
                while (t.ElapsedMilliseconds < timeout)
                {
                    int type; if (Told((int)s.SafeHandle.DangerousGetHandle(), six, out who, out type)) { double e = t.Elapsed.TotalMilliseconds; bool passing = type == (six ? 3 : 11); end = who.Equals(to) && !passing; no = !end && !passing; return e; }
                    try { if (!s.Poll(20000, SelectMode.SelectRead)) continue; s.Blocking = false; int n = s.ReceiveFrom(b, ref from); if (n > 0) { who = ((IPEndPoint)from).Address; end = true; return t.Elapsed.TotalMilliseconds; } } catch (SocketException) { }
                }
                return double.NaN;
            }
        }
        // the oldest entry of the error queue: which router, and what it said
        static unsafe bool Told(int fd, bool six, out IPAddress who, out int type)
        {
            who = null; type = 0; byte* name = stackalloc byte[64], data = stackalloc byte[256], ctl = stackalloc byte[512]; long* iov = stackalloc long[2]; iov[0] = (long)data; iov[1] = 256; long* msg = stackalloc long[7]; msg[0] = (long)name; msg[1] = 64; msg[2] = (long)iov; msg[3] = 1; msg[4] = (long)ctl; msg[5] = 512; msg[6] = 0;
            if (recvmsg(fd, msg, 0x2000 | 0x40) < 0) return false; long len = msg[5], at = 0; while (at + 16 <= len)
            {
                long l = *(long*)(ctl + at); int level = *(int*)(ctl + at + 8), kind = *(int*)(ctl + at + 12); if (l < 16) break; if (level == (six ? 41 : 0) && kind == (six ? 25 : 11) && l >= 16 + 16 + (six ? 28 : 16)) { byte* e = ctl + at + 16; type = e[5]; byte* sa = e + 16; if (*(ushort*)sa != (six ? 10 : 2)) return false; who = six ? new IPAddress(new ReadOnlySpan<byte>(sa + 8, 16)) : new IPAddress(new ReadOnlySpan<byte>(sa + 4, 4)); return true; } at += l + 7 & ~7L;
            }
            return false;
        }
    }
}
