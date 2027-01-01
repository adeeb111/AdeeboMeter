// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Check a destination › the TCP card (5 Dec 2026, Adeeb: "where is TCP - if you catch window size and the others, it should say"):
// Windows keeps TCP's own numbers for every connection and hands them to the app that owns it (SIO_TCP_INFO, Windows 10 1703 and
// later, no admin): MSS, round-trip time, both windows, the congestion window, retransmits, SYN retries. Read on the check's own
// connection - right after the handshake and again after the HTTP request. Older Windows (or Wine/Mono): only the connect time.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Sockets;

namespace AdeeboMeter
{
    static class TcpInfo
    {
        public sealed class Info { public int State, Mss, RttUs, MinRttUs, Cwnd, SndWnd, RcvWnd, RcvBuf, BytesRetrans, FastRetrans, DupAcksIn, Timeouts, SynRetrans; public long BytesOut, BytesIn; public bool Timestamps; }
        const int SIO_TCP_INFO = unchecked((int)0xD8000027);   /* _WSAIORW(IOC_VENDOR, 39) */

        public static Info Read(Socket s)
        {
#if LINUX
            return null;   /* Linux keeps them in another shape: left out, not guessed */
#endif
            if (s == null) return null;
            try
            {
                var outb = new byte[88]; int n = s.IOControl(SIO_TCP_INFO, BitConverter.GetBytes(0), outb);   /* version 0 in, TCP_INFO_v0 out */
                return n >= 85 ? Parse(outb) : null;
            }
            catch (SocketException) { return null; }
            catch (ObjectDisposedException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (NotImplementedException) { return null; }
        }
        // TCP_INFO_v0: State 0, Mss 4, ConnectionTimeMs 8 (8), TimestampsEnabled 16, RttUs 20, MinRttUs 24, BytesInFlight 28, Cwnd 32,
        // SndWnd 36, RcvWnd 40, RcvBuf 44, BytesOut 48 (8), BytesIn 56 (8), BytesReordered 64, BytesRetrans 68, FastRetrans 72,
        // DupAcksIn 76, TimeoutEpisodes 80, SynRetrans 84
        public static Info Parse(byte[] b)
        {
            Func<int, int> u = o => (int)Math.Min(int.MaxValue, BitConverter.ToUInt32(b, o));
            return new Info { State = u(0), Mss = u(4), Timestamps = b[16] != 0, RttUs = u(20), MinRttUs = u(24), Cwnd = u(32), SndWnd = u(36), RcvWnd = u(40), RcvBuf = u(44),
                BytesOut = BitConverter.ToInt64(b, 48), BytesIn = BitConverter.ToInt64(b, 56), BytesRetrans = u(68), FastRetrans = u(72), DupAcksIn = u(76), Timeouts = u(80), SynRetrans = b[84] };
        }
        static string Kb(int v) { return v >= 1024 * 1024 ? (v / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB" : v >= 1024 ? (v / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB" : v + " bytes"; }
        static string Ms(int us) { return Draw.D1(us / 1000.0, CultureInfo.InvariantCulture) + " ms"; }

        // the card's rows: { name, value, level } - English, like every tool row
        public static List<string[]> Rows(double connectMs, Info a, Info b) { return Rows(connectMs, a, b, false); }
        // a: right after the handshake (the SYN retries), b: after the exchange - the window then is the scaled one (the SYN-ACK's
        // window is never scaled, RFC 7323), so the windows come from b. v6: the normal MSS is 1440 there, 1460 on IPv4
        public static List<string[]> Rows(double connectMs, Info a, Info b, bool v6)
        {
            var rows = new List<string[]> { new[] { "Connected in", connectMs.ToString("0", CultureInfo.InvariantCulture) + " ms", connectMs > 300 ? "1" : "0" } };
            var i = b ?? a; if (i == null) { rows.Add(new[] { "TCP details", "Windows didn't share them (Windows 10 1703 or later)" }); return rows; }
            var first = a ?? i;
            if (first.SynRetrans > 0) rows.Add(new[] { "SYN retries", first.SynRetrans + " - the first try to connect was lost", "1" });
            if (i.RttUs > 0) rows.Add(new[] { "Round trip (TCP's own)", Ms(i.RttUs) + (i.MinRttUs > 0 && i.MinRttUs < i.RttUs ? " · lowest " + Ms(i.MinRttUs) : ""), "0" });
            if (i.Mss > 0)
            {
                int full = v6 ? 1440 : 1460, gap = full - i.Mss;
                string note = i.Mss < 1200 ? " - small: likely a tunnel or MSS clamping on the way" : gap <= 0 ? " - full size" : gap <= 20 ? " - likely PPPoE (" + (full - 8) + ") or a light tunnel on the way" : " - likely a VPN or tunnel on the way (or the server's own limit)";   /* 19 Dec (H4-14): the number fits several causes - said as likely */
                rows.Add(new[] { "MSS (biggest segment)", i.Mss + " bytes" + note, i.Mss < 1200 ? "1" : "0" });
            }
            if (i.SndWnd > 0) rows.Add(new[] { "Their receive window", Kb(i.SndWnd) + (i.SndWnd > 65535 ? " (window scaling on)" : b != null && i.SndWnd < 16384 ? " - small: slow downloads from far away" : ""), b != null && i.SndWnd < 16384 ? "1" : "0" });
            if (i.RcvWnd > 0) rows.Add(new[] { "Your receive window", Kb(i.RcvWnd) + (i.RcvBuf > 0 ? " · buffer " + Kb(i.RcvBuf) : ""), "0" });
            if (i.Cwnd > 0) rows.Add(new[] { "Congestion window", Kb(i.Cwnd), "0" });
            bool any = i.BytesRetrans > 0 || i.Timeouts > 0 || i.FastRetrans > 0; int lost = i.Timeouts + i.FastRetrans >= 2 || i.BytesRetrans > 3000 ? 1 : 0;   /* leaf net: one packet sent again is luck */
            rows.Add(new[] { "Retransmitted", !any ? "nothing" : Kb(i.BytesRetrans) + " · " + i.FastRetrans + " fast · " + i.Timeouts + " timeouts", lost.ToString(CultureInfo.InvariantCulture) });
            if (i.DupAcksIn > 0) rows.Add(new[] { "Duplicate ACKs in", i.DupAcksIn.ToString(CultureInfo.InvariantCulture), i.DupAcksIn > 3 ? "1" : "0" });
            rows.Add(new[] { "Timestamps", i.Timestamps ? "on" : "off" });
            if (i.BytesOut + i.BytesIn > 0) rows.Add(new[] { "Sent / received", Kb((int)Math.Min(int.MaxValue, i.BytesOut)) + " / " + Kb((int)Math.Min(int.MaxValue, i.BytesIn)) });
            return rows;
        }
    }
}
