// AdeeboMeter for Linux - what systemd is told: ready, still alive, stopping (sd_notify). Without systemd nothing is said.
using System;
using System.Net.Sockets;
using System.Text;

namespace AdeeboMeter
{
    static class Service
    {
        static readonly string to = Environment.GetEnvironmentVariable("NOTIFY_SOCKET") ?? "";
        public static void Ready() { Say("READY=1\nSTATUS=Watching the network"); }
        public static void Beat(bool alive) { if (alive) Say("WATCHDOG=1"); }   /* not alive: silence, and systemd starts it again */
        public static void Stopping() { Say("STOPPING=1"); }
        static void Say(string s)
        {
            if (to.Length < 2 || to[0] != '/' && to[0] != '@') return;
            try
            {
                using (var k = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified))
                {
                    k.SendTimeout = 2000; k.SendTo(Encoding.UTF8.GetBytes(s), new UnixDomainSocketEndPoint(to[0] == '@' ? "\0" + to.Substring(1) : to));
                }
            }
            catch (Exception e) when (e is SocketException || e is ArgumentException || e is PlatformNotSupportedException) { Program.Log("systemd couldn't be told: " + e.Message); }
        }
    }
}
