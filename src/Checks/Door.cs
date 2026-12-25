// AdeeboMeter - part of the source; see src/Program.cs for the overview.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace AdeeboMeter
{
    // One knock on a TCP port, read the same way by every tool: open, refused, no answer, unreachable, failed.
    // Windows tries a refused port again for about 2 seconds before it says so. A shorter wait turns "refused" (the computer is
    // there, nothing listens) into "no answer" (a firewall) - so the wait here is never under 3 seconds.
    static class Door
    {
        internal const int Least = 3000;
        internal static string Try(IPAddress a, int port, int waitMs, out double ms)
        {
            ms = double.NaN; var sw = Stopwatch.StartNew();
            try
            {
                using (var s = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp))
                {
                    if (!Toolkit.ConnectWithin(s, a, port, Math.Max(Least, waitMs))) return "no answer";
                    ms = sw.Elapsed.TotalMilliseconds; return "open";
                }
            }
            catch (SocketException e) { return Of(e.SocketErrorCode); }
        }
        internal static string Of(SocketError e)
        {
            switch (e)
            {
                case SocketError.ConnectionRefused: return "refused";
                case SocketError.TimedOut: return "no answer";
                case SocketError.NetworkUnreachable: case SocketError.HostUnreachable: case SocketError.NetworkDown: case SocketError.HostDown: case SocketError.AddressNotAvailable: return "unreachable";
                default: return "failed";
            }
        }
        // what each one means, in one line - never more than the answer shows
        internal static string Means(string state)
        {
            return state == "refused" ? "The computer is there and answered: nothing listens on that port."
                : state == "no answer" ? "Nothing came back: a firewall drops it, or no computer is at that address."
                : state == "unreachable" ? "There's no way to that address from here: another network, a VPN that's off, or a router that says no."
                : state == "failed" ? "Windows couldn't make the connection - security software on this PC can do this." : "";
        }
    }
}
