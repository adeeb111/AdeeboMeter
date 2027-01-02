// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // The engineer's toolbox: iperf3 client, sustained ping, dig (+ follow the delegation), HTTP / TLS inspector,
    // nearest cloud, ping sweep, Wake-on-LAN, subnet calculator. All on press, all outbound, nothing listens.
    static class Toolkit
    {
        // carry-over (200-bug High #1): an endpoint of the socket's own family for Receive - an IPv4 Any on an IPv6 socket is wrong
        internal static IPEndPoint AnyEp(UdpClient u) { return new IPEndPoint(u.Client.AddressFamily == AddressFamily.InterNetworkV6 ? IPAddress.IPv6Any : IPAddress.Any, 0); }
        // A TCP client that can reach IPv6-only hosts too (dual mode: IPv4 still works through mapped addresses).
        // Where the PC has no IPv6 at all, a plain IPv4 one.
        public static TcpClient Tcp()
        {
            try { var c = new TcpClient(AddressFamily.InterNetworkV6); c.Client.DualMode = true; return c; }
            catch (SocketException) { return new TcpClient(); }
            catch (NotSupportedException) { return new TcpClient(); }
        }
        // Connected to host:port, or null. Every address the name has, IPv6 and IPv4 taken in turn, each with its share of the
        // time - so a PC with a global IPv6 address but no working IPv6 path still gets through over IPv4 (dual-mode "IPv6 first,
        // wait it out" failed there where 1.1.4's IPv4-only client worked).
        /* 19 Dec (T163-2): why the last Open on this thread returned null - in words, for "couldn't connect" rows */
        [ThreadStatic] public static string OpenWhy;
        public static TcpClient Open(string host, int port, int ms)
        {
            OpenWhy = ""; IPAddress ip; if (IPAddress.TryParse((host ?? "").Trim('[', ']'), out ip)) return Open(new[] { ip }, port, ms);
            IPAddress[] all;
            try { var t = Resolve.Ask(host); if (!t.Wait(Math.Min(ms, 5000))) { OpenWhy = "DNS didn't answer in time"; return null; } all = Resolve.Allowed(host, t.Result); }
            catch (AggregateException) { OpenWhy = "the name doesn't resolve"; return null; } catch (SocketException) { OpenWhy = "the name doesn't resolve"; return null; } catch (ArgumentException) { OpenWhy = "not a valid name"; return null; }
            if (all.Length == 0) { OpenWhy = "the name has no address"; return null; }
            return Open(all, port, ms);
        }
        internal static string WaitText(int ms) { return ms < 1000 ? Math.Max(0, ms).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms" : (ms / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s"; }
        public static TcpClient Open(IPAddress ip, int port, int ms) { return Open(new[] { ip }, port, ms); }
        public static TcpClient Open(IPAddress[] all, int port, int ms)
        {
            all = Resolve.Uniq(all);
            var v6 = all.Where(a => a.AddressFamily == AddressFamily.InterNetworkV6).ToList(); var v4 = all.Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToList();
            var order = new List<IPAddress>(); for (int i = 0; i < Math.Max(v6.Count, v4.Count); i++) { if (i < v6.Count) order.Add(v6[i]); if (i < v4.Count) order.Add(v4[i]); }
            var sw = System.Diagnostics.Stopwatch.StartNew(); int refused = 0, tried = 0, nowhere = 0;
            for (int i = 0; i < order.Count && i < 6; i++)
            {
                int left = ms - (int)sw.ElapsedMilliseconds; if (left <= 200) break;
                int each = i < order.Count - 1 ? Math.Min(left, Math.Max(ms >= 5000 ? 2600 : 1500, left / 2)) : left;   /* 22 Dec: Windows needs about 2 s to report a refusal */
                TcpClient c;
                try { c = new TcpClient(order[i].AddressFamily); } catch (SocketException) { continue; } catch (NotSupportedException) { continue; }
                tried++;
                try { var t = c.ConnectAsync(order[i], port); if (t.Wait(each) && c.Connected) { OpenWhy = ""; return c; } }
                catch (AggregateException ae) { var se = ae.InnerException as SocketException; if (se != null && se.SocketErrorCode == SocketError.ConnectionRefused) refused++; else if (se != null && Door.Of(se.SocketErrorCode) == "unreachable") nowhere++; }
                catch (SocketException se) { if (se.SocketErrorCode == SocketError.ConnectionRefused) refused++; else if (Door.Of(se.SocketErrorCode) == "unreachable") nowhere++; } catch (ObjectDisposedException) { }
                c.Close();
            }
            OpenWhy = tried > 0 && refused == tried ? "refused - the host is there, nothing listens on port " + port : tried > 0 && nowhere == tried ? "can't be reached - there's no way to that address from here" : "no answer in " + WaitText(ms);   /* 19 Dec PC review: 800 ms said as 800 ms, not "0 s" */
            return null;
        }
        // What people paste: "https://example.com/path", "example.com:8443", "[2001:db8::1]:22", a bare name or IP.
        // HostOnly gives just the host; Target gives host:port (the URL's own port, or its scheme's: https 443, http 80).
        public static string HostOnly(string input)
        {
            string s = OneSlash(input); IPAddress ip;
            if (s.IndexOf("://", StringComparison.Ordinal) > 0) { Uri u; return Uri.TryCreate(s, UriKind.Absolute, out u) && u.Host != "" ? u.Host.Trim('[', ']') : s; }
            int slash = s.IndexOf('/'); if (slash > 0) s = s.Substring(0, slash);
            if (IPAddress.TryParse(s.Trim('[', ']'), out ip)) return s.Trim('[', ']');            /* an IPv6 address keeps its colons */
            if (s.StartsWith("[", StringComparison.Ordinal)) { int e = s.IndexOf(']'); if (e > 1) return s.Substring(1, e - 1); }
            int c = s.LastIndexOf(':'); if (c > 0 && s.IndexOf(':') == c) s = s.Substring(0, c);   /* name:port */
            return s;
        }
        // "https:/example.com" (one slash, a common slip) is the URL that was meant - never the host "https"
        // a TCP connect with a deadline: true when connected. On timeout the socket is closed and the attempt ended
        // (EndConnect, wait handle released) - nothing left running. A refusal still throws SocketException.
        internal static bool ConnectWithin(Socket s, IPAddress a, int port, int ms) { return ConnectWithin(s, a, port, ms, null); }
        internal static bool ConnectWithin(Socket s, IPAddress a, int port, int ms, Func<bool> stop)   /* stop: given up within a tenth of a second */
        {
#if LINUX
            // .NET 10 can take the wait handle below back while it is being waited for, when the answer is there at once
            var on = s.ConnectAsync(a, port); var t0 = Stopwatch.StartNew(); while (!on.IsCompleted && t0.ElapsedMilliseconds < ms && (stop == null || !stop())) System.Threading.Tasks.Task.WaitAny(new System.Threading.Tasks.Task[] { on }, (int)Math.Max(1, Math.Min(stop == null ? ms : 100, ms - t0.ElapsedMilliseconds)));
            if (on.IsCompleted) { on.GetAwaiter().GetResult(); return true; } s.Dispose(); on.ContinueWith(x => { var seen = x.Exception; }); return false;
#else
            var ar = s.BeginConnect(a, port, null, null); var wh = ar.AsyncWaitHandle; bool done = false;
            try
            {
                bool there; if (stop == null) there = wh.WaitOne(ms); else { var sw = Stopwatch.StartNew(); while (!(there = wh.WaitOne(100)) && sw.ElapsedMilliseconds < ms && !stop()) { } }
                if (there) { done = true; s.EndConnect(ar); return true; }
                try { s.Close(); } catch (SocketException) { }
                try { s.EndConnect(ar); } catch (SocketException) { } catch (ObjectDisposedException) { }
                return false;
            }
            finally { if (done || !OnMono) wh.Close(); }
#endif
        }
        /* Mono's connect callback can still fire after a timed-out attempt and sets the handle - closing it then kills the
           process there (seen in the Linux self-test). Windows ends the attempt with EndConnect, so it is closed there as before. */
        internal static readonly bool OnMono = Type.GetType("Mono.Runtime") != null;
        // a socket error in plain words
        internal static string SockWords(SocketError e)
        {
            switch (e)
            {
                case SocketError.ConnectionRefused: return "refused";
                case SocketError.NetworkUnreachable: return "no route to that network";
                case SocketError.HostUnreachable: return "the host can't be reached";
                case SocketError.TimedOut: return "no answer in time";
                case SocketError.ConnectionReset: return "the connection was reset";
                case SocketError.AccessDenied: return "blocked on this PC (a firewall or security software)";
                case SocketError.AddressNotAvailable: return "that address can't be used from here";
                default: return e.ToString();
            }
        }
        internal static string OneSlash(string input) { return Regex.Replace((input ?? "").Trim(), @"^(https?|ftp|wss?):/(?!/)", "$1://", RegexOptions.IgnoreCase); }
        public static string UrlToTarget(string input, bool withPort)
        {
            string s = OneSlash(input); if (s.IndexOf("://", StringComparison.Ordinal) <= 0) return s;
            Uri u; if (!Uri.TryCreate(s, UriKind.Absolute, out u) || u.Host == "") return s;
            string h = u.Host.Trim('[', ']'); if (h.Contains(":")) h = "[" + h + "]";
            return withPort && u.Port > 0 ? h + ":" + u.Port.ToString(CultureInfo.InvariantCulture) : h;
        }
        static string[] R(int lv, string name, string val, string adv, string ev) { return new[] { lv.ToString(CultureInfo.InvariantCulture), name, val, adv, ev }; }
        // breakB 9/10: closes a connection when its time is up or Stop is pressed, whatever read it is in - a server sending one byte
        // now and then renews every read timeout, and inside TLS one Read can be thousands of small ones
        public sealed class Cutoff : IDisposable
        {
            readonly IDisposable what; readonly Run run; readonly int ms; readonly Stopwatch sw = Stopwatch.StartNew(); readonly Timer t; int busy; volatile bool done; public volatile bool Hit;
            public Cutoff(IDisposable what, int ms, Run run) { this.what = what; this.ms = ms; this.run = run; int every = Math.Max(20, Math.Min(200, ms)); t = new Timer(Look, null, every, every); }
            void Look(object o)
            {
                if (done || Hit || Interlocked.Exchange(ref busy, 1) != 0) return;
                if (sw.ElapsedMilliseconds < ms && !(run != null && run.Stop)) { Interlocked.Exchange(ref busy, 0); return; }
                Hit = true; try { what.Dispose(); } catch (Exception e) { if (e is OutOfMemoryException) throw; }
            }
            public void Dispose() { done = true; t.Dispose(); }
        }
        // up to a buffer of text, within ms in all (each read still has the request's own timeout)
        internal static int ReadSome(System.IO.TextReader rd, char[] buf, int ms) { var sw = Stopwatch.StartNew(); int n = 0, got; while (n < buf.Length && sw.ElapsedMilliseconds < ms && (got = rd.Read(buf, n, buf.Length - n)) > 0) n += got; return n; }
        public sealed class Run { public volatile string Status = ""; public volatile bool Stop, LetGo; public DateTime Deadline; /* UTC (hang hunt 13 Dec) */ public bool Expired { get { return Stop || (Deadline != DateTime.MinValue && DateTime.UtcNow > Deadline); } } public readonly List<double> Series = new List<double>(); public string SeriesUnit = ""; public void Add(double v) { lock (Series) Series.Add(v); } public List<double> Copy() { lock (Series) return Series.ToList(); } public int Count { get { lock (Series) return Series.Count; } } }   /* Count: bug-hunt ML-145, no copy just to count */

        // hang hunt 13 Dec (Topogram's pattern): a soft limit (run.Deadline - the tool returns what it has) and a hard one here - a
        // tool still running hardSec later is told to stop, given 3 s, then let go with a "stopped at its limit" row, so one stuck
        // call (WMI, a dead share, a DNS server gone) can't hold a checkup or an investigation for ever
        public static List<string[]> Guarded(Func<Run, List<string[]>> f, Run run, int hardSec, ThreadPriority pri = ThreadPriority.BelowNormal   /* Normal for a tool someone pressed Run on: on a busy PC below normal hardly ran at all (a file lock: 7 s became minutes) */)
        {
            if (Stuck.WorkFull) return new List<string[]> { R(1, "Not run", Stuck.Work + " earlier checks are still stuck waiting on Windows - this one was not started; try again later or restart AdeeboMeter", "", "u") };
            List<string[]> res = null; Exception err = null; int gone = 0;
            var th = new Thread(() => { try { res = f(run); } catch (Exception e) { err = e; } finally { if (Interlocked.Exchange(ref gone, 2) == 1) Stuck.Ended(); } }) { IsBackground = true, Name = "guarded tool" };
            th.StartLow(pri);
            if (!th.Join(hardSec * 1000)) { run.Stop = true; if (!th.Join(3000) && Interlocked.CompareExchange(ref gone, 1, 0) == 0) { run.LetGo = true; Stuck.LetGoThread("a tool"); Program.Log("tool let go after " + hardSec + " s"); return new List<string[]> { R(1, "Stopped at its limit", "It took longer than " + hardSec + " s and was let go - this part is not complete", "", "u") }; } }
            if (err != null) { if (err is OutOfMemoryException) throw err; throw new InvalidOperationException(err.Message, err); }
            return res;
        }

        // ================================================================== iperf3 client
        const int Cookie = 37;
        // iperf3 options, the same spelling as iperf3 itself: -R -P n -t n -u -b 50M -l 1400 -w 256K -S 0xB8 -O 2 -M 1400 -p 5201 -4 -6, plus --both
        public sealed class Opt { public bool Udp, Reverse, Both, V6, V4; public int Par = 1, Secs = 10, Omit, Mss, Tos, Port = 5201; public long Rate = 50000000, Len, Window; public List<string> Ignored = new List<string>(); }
        // bytes per write: -l as given (1 MB at most), else 1400 for UDP / 128 KB for TCP; a UDP packet carries a 12-byte
        // time + sequence header, so it is never smaller than 16 (iperf3 itself refuses less)
        public static int BlockLen(Opt o) { int len = (int)(o.Len > 0 ? o.Len : o.Udp ? 1400 : 131072); if (o.Udp && len > 65507) len = 65507; /* the most one UDP datagram can carry: -l 1M would fail every send and report 0 Mb/s as fine */ return o.Udp && len < 16 ? 16 : Math.Max(1, len); }
        public static Opt ParseOpts(string text)
        {
            // attached forms iperf3 also accepts: -t20, --time=20, -O3, --omit=3, -P4, -b50M ... become "-t 20" and so on
            text = System.Text.RegularExpressions.Regex.Replace(" " + (text ?? "") + " ", @"(?<=\s)(--[a-z-]+)=(\S+)(?=\s)", "$1 $2");
            // capitals first: the switch below lower-cases, and -P (streams) is not -p (port)
            foreach (var cap in new[] { new[] { "P", "--parallel" }, new[] { "O", "--omit" }, new[] { "S", "--tos" }, new[] { "M", "--set-mss" } })
                text = System.Text.RegularExpressions.Regex.Replace(text, @"(?<=\s)-" + cap[0] + @"(\S+)(?=\s)", cap[1] + " $1");
            text = System.Text.RegularExpressions.Regex.Replace(text, @"(?<=\s)-([tblwp])(\S+)(?=\s)", "-$1 $2");
            var o = new Opt(); var t = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToList();
            Func<string, long, long> size = (v, k) => { v = v.Trim().ToUpperInvariant(); long mul = v.EndsWith("G", StringComparison.Ordinal) ? k * k * k : v.EndsWith("M", StringComparison.Ordinal) ? k * k : v.EndsWith("K", StringComparison.Ordinal) ? k : 1;   /* 21 Dec: as iperf3 - a rate counts in 1000s, a size (-l, -w) in 1024s */ double d; return double.TryParse(v.TrimEnd('G', 'M', 'K'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? (long)(d * mul) : -1; };
            for (int i = 0; i < t.Count; i++)
            {
                string a = t[i].ToLowerInvariant(), v = i + 1 < t.Count ? t[i + 1] : ""; int n;
                switch (a)
                {
                    case "-r": case "--reverse": case "down": o.Reverse = true; break;
                    case "up": o.Reverse = false; break;
                    case "--both": case "both": o.Both = true; break;
                    case "-u": case "--udp": case "udp": o.Udp = true; break;
                    case "-4": o.V4 = true; break; case "-6": o.V6 = true; break;
                    case "x4": o.Par = 4; break;
                    case "-p": case "--port": if (int.TryParse(v, out n) && n > 0 && n < 65536) { o.Port = n; i++; } break;
                    case "--parallel": if (int.TryParse(v, out n)) { o.Par = Math.Max(1, Math.Min(16, n)); i++; } break;
                    case "-t": case "--time": if (int.TryParse(v, out n)) { o.Secs = Math.Max(1, Math.Min(120, n)); i++; } break;
                    case "-o": case "--omit": if (int.TryParse(v, out n)) { o.Omit = Math.Max(0, Math.Min(10, n)); i++; } break;
                    case "-m": case "--set-mss": if (int.TryParse(v, out n)) { o.Mss = Math.Max(0, Math.Min(9000, n)); i++; } break;
                    case "-b": case "--bitrate": case "--bandwidth": { long r = size(v, 1000); if (r > 0) { o.Rate = Math.Min(r, 10000000000L); i++; } break; }   /* at most 10 Gb/s - a typo can't flood the link */
                    case "-l": case "--length": { long r = size(v, 1024); if (r > 0) { o.Len = Math.Min(r, 1 << 20); i++; } break; }
                    case "-w": case "--window": { long r = size(v, 1024); if (r > 0) { o.Window = Math.Min(r, 16 << 20); i++; } break; }
                    case "--tos": if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? int.TryParse(v.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out n) : int.TryParse(v, out n)) { o.Tos = n & 255; i++; } break;
                    default:
                        var m = System.Text.RegularExpressions.Regex.Match(a, @"^(\d+)m$");
                        long mr; if (m.Success && o.Udp && long.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out mr) && mr > 0 && mr <= 10000) o.Rate = mr * 1000000; else o.Ignored.Add(t[i]);   /* same 10 Gb/s cap as -b */
                        break;
                }
            }
            return o;
        }
        static List<string[]> LabOff() { return new List<string[]> { R(3, "Traffic Lab", "turned off by your IT team (AdeeboMeter.policy: traffic_lab = off) - nothing was sent", "", "u") }; }
        public static List<string[]> Iperf(string server, string options, Run run)
        {
            if (Policy.NoLab) return LabOff();   /* traffic_lab = off covers the whole Traffic Lab section, these too */
            var rows = new List<string[]>(); string host = (server ?? "").Trim();
            // -P is parallel and -p is the port: switch() lower-cases, so read -P separately
            var raw = (options ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries).ToList();
            var fixedOpts = string.Join(" ", raw.Select(x => x == "-P" ? "--parallel" : x == "-S" ? "--tos" : x == "-R" ? "--reverse" : x == "-O" ? "--omit" : x == "-M" ? "--set-mss" : x));
            var o = ParseOpts(fixedOpts);
            // [2001:db8::1]:5201 and [2001:db8::1] - the bracketed IPv6 forms the Toolbox documents
            var bm = Regex.Match(host, @"^\[([0-9A-Fa-f:.%]+)\](?::([0-9]+))?$");
            if (bm.Success) { host = bm.Groups[1].Value; if (bm.Groups[2].Success) { int bp; if (int.TryParse(bm.Groups[2].Value, out bp) && bp > 0 && bp < 65536) o.Port = bp; else { rows.Add(R(2, "Server", "port must be 1-65535", "", "u")); return rows; } } }
            int c = host.LastIndexOf(':'); if (!bm.Success && c > 0 && host.IndexOf(':') == c) { int pp; if (int.TryParse(host.Substring(c + 1), out pp) && pp > 0 && pp < 65536) o.Port = pp; else { rows.Add(R(2, "Server", "port must be 1-65535", "", "u")); return rows; } host = host.Substring(0, c); }
            if (host == "") { rows.Add(R(2, "Server", "type your iperf3 server, e.g. 10.0.0.5 or lab.example.com:5201", "On the other machine run:  iperf3 -s   (AdeeboMeter is only the client - it never listens)", "u")); return rows; }
            run.SeriesUnit = "Mb/s";
            rows.Add(R(3, "Settings", (o.Udp ? "UDP at " + (o.Rate / 1e6).ToString("0.#", CultureInfo.CurrentCulture) + " Mb/s" : "TCP") + " · " + o.Par + " stream" + (o.Par == 1 ? "" : "s") + " · " + o.Secs + " s" + (o.Omit > 0 ? " (+" + o.Omit + " s warm-up not counted)" : "") + (o.Len > 0 ? " · " + o.Len + "-byte writes" : "") + (o.Window > 0 ? " · window " + (o.Window / 1024) + " KB" : "") + (o.Mss > 0 ? " · MSS " + o.Mss : "") + (o.Tos > 0 ? " · TOS 0x" + o.Tos.ToString("X2", CultureInfo.InvariantCulture) : "") + " · port " + o.Port,
                o.Ignored.Count > 0 ? "Not understood and ignored: " + string.Join(" ", o.Ignored) + " (supported: -R -P -t -u -b -l -w -S -O -M -p -4 -6 --both)" : o.Tos > 0 ? "Windows usually ignores DSCP / TOS set by a program unless a QoS policy allows it - check with a capture." : "", "i"));
            foreach (var rev in o.Both ? new[] { false, true } : new[] { o.Reverse })
            {
                run.Status = string.Format(rev ? L.T("Download test to {0}...") : L.T("Upload test to {0}..."), host);
                try { rows.AddRange(IperfOne(host, o, rev, run)); }
                catch (Exception e) { var ie = e is AggregateException && e.InnerException != null ? e.InnerException : e; rows.Add(R(2, rev ? "Download" : "Upload", "failed: " + Draw.Trunc(ie.Message.Replace("\r", " ").Replace("\n", " ").Trim(), 90), "Is  iperf3 -s  running there, and is TCP " + o.Port + " allowed through its firewall?", "u")); }
                if (run.Stop) break;
            }
            return rows;
        }
        // ---------- DSCP ping: marked and unmarked pings in turn, so the difference is the marking and not the minute
        public static readonly Dictionary<string, int> Dscp = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "EF", 46 }, { "AF41", 34 }, { "AF42", 36 }, { "AF31", 26 }, { "AF21", 18 }, { "AF11", 10 }, { "CS1", 8 }, { "CS2", 16 }, { "CS3", 24 }, { "CS4", 32 }, { "CS5", 40 }, { "CS6", 48 }, { "CS7", 56 }, { "BE", 0 } };
        public static List<string[]> DscpPing(string target, string dscp, string count, Run run)
        {
            if (Policy.NoLab) return LabOff();   /* traffic_lab = off covers the whole Traffic Lab section, these too */
            var rows = new List<string[]>(); var dst = Icmp.Resolve4(target); if (dst == null) { rows.Add(R(2, "Target", Icmp.Why(target, "couldn't find " + target + " (IPv4)"), "", "u")); return rows; }
            int d; string dn = (dscp ?? "").Trim(); if (!Dscp.TryGetValue(dn, out d) && !(int.TryParse(dn, out d) && d >= 0 && d <= 63)) { rows.Add(R(2, "DSCP", "use a name (EF, AF41, CS6...) or 0-63", "", "u")); return rows; }
            int n; if (!int.TryParse(count, out n)) n = 20; n = Math.Max(2, Math.Min(200, n));
            var mk = new List<double>(); var pl = new List<double>(); run.SeriesUnit = "ms";
            for (int i = 0; i < n && !run.Stop; i++)
            {
                bool marked = i % 2 == 0; var sw = Stopwatch.StartNew();
                var r = Icmp.Echo(dst, 64, 128, false, 1000, false, marked ? (byte)(d << 2) : (byte)0); double v = r.Status == Icmp.Ok ? Math.Max(r.Rtt, 0.5) : double.NaN;
                (marked ? mk : pl).Add(v); if (marked) run.Add(v); run.Status = string.Format(L.T("Ping {0} / {1}{2}"), (i + 1), n, " " + (marked ? "(DSCP " + d + ")" : L.T("(unmarked)")));
                int w = 500 - (int)sw.ElapsedMilliseconds; if (w > 0) Thread.Sleep(w);
            }
            Func<List<double>, string> sum = l => { var ok = l.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList(); return ok.Count == 0 ? "no replies" : "median " + ok[ok.Count / 2] + " ms · " + (l.Count - ok.Count) + " of " + l.Count + " lost"; };
            string name = Dscp.FirstOrDefault(x => x.Value == d).Key;
            bool none = mk.Count + pl.Count > 0 && mk.All(double.IsNaN) && pl.All(double.IsNaN);   /* R2-141: stopped after one ping counts too   // tool-run 22 Nov: "no replies" was marked ok */
            rows.Add(R(none ? 2 : mk.Count(double.IsNaN) > pl.Count(double.IsNaN) + 1 ? 1 : 0, "DSCP " + d + (name != null ? " (" + name + ")" : ""), sum(mk), none ? "Nothing answered, marked or not - the target is off, wrong, or doesn't answer ping. Try your router or 1.1.1.1 first." : "", "m"));
            rows.Add(R(none ? 2 : pl.Count == 0 ? 3 : 0, "Unmarked (0)", pl.Count == 0 ? "not sent - stopped first" : sum(pl), "", "m"));
            rows.Add(R(3, "Was it really marked?", "only a capture can say", "Windows clears the marking a program asks for unless a QoS policy (Group Policy > Policy-based QoS) allows it. To check: Live capture with filter  icmp , look at the DSCP field of the request. Marked pings that are dropped while unmarked ones pass mean something on the way polices that class.", "i"));
            return rows;
        }

        // ---------- latency under load (bufferbloat): ping while your own iperf3 server fills the line, one direction at a time
        public static List<string[]> Loaded(string server, string target, Run run)
        {
            if (Policy.NoLab) return LabOff();   /* traffic_lab = off covers the whole Traffic Lab section, these too */
            var rows = new List<string[]>(); if ((server ?? "").Trim() == "") { rows.Add(R(2, "Server", "type your iperf3 server", "It has to be on the far side of the link you want to test - for your internet line, a server out on the internet (iperf3 -s).", "u")); return rows; }
            // ping target: the one you typed; otherwise the iperf3 server itself (its queue is the one being filled), or 1.1.1.1 if it doesn't answer pings
            bool typed = !string.IsNullOrWhiteSpace(target);
            string srvHost = server.Trim(); int sc = srvHost.LastIndexOf(':'); if (sc > 0 && srvHost.IndexOf(':') == sc) srvHost = srvHost.Substring(0, sc);
            var dst = Icmp.Resolve4(typed ? target : srvHost); if (dst == null) { rows.Add(R(2, typed ? "Ping target" : "Server", Icmp.Why(target, "couldn't find " + (typed ? target : srvHost) + " (or it has no IPv4 address)"), "", "u")); return rows; }
            run.SeriesUnit = "ms";
            Func<int, Func<bool>, List<double>> pings = (max, stop) =>
            {
                var l = new List<double>();
                for (int i = 0; i < max && !stop() && !run.Stop; i++) { if (dst == null) break; var sw = Stopwatch.StartNew(); var r = Icmp.Echo(dst, 32, 128, false, 1000, false); double v = r.Status == Icmp.Ok ? Math.Max(r.Rtt, 0.5) : double.NaN; l.Add(v); run.Add(v); int w = 250 - (int)sw.ElapsedMilliseconds; if (w > 0) Thread.Sleep(w); }
                return l;
            };
            Func<List<double>, double> med = l => Ring.Middle(l.ToArray());   /* QA 21 Dec (BUG-14): a median - an even count gives the mean of the two middles */
            run.Status = string.Format(L.T("Idle latency to {0}..."), dst);
            double idle = med(pings(20, () => false));
            // the server doesn't answer pings: pinging somewhere else could measure a different path (lab server, split-tunnel VPN) - say so instead
            if (double.IsNaN(idle) && !typed) { rows.Add(R(1, "Bufferbloat grade", "inconclusive - " + srvHost + " doesn't answer pings", "Type a ping target that sits beyond the same link (for your internet line: e.g. 1.1.1.1) and run it again.", "i")); return rows; }
            if (double.IsNaN(idle)) { rows.Add(R(2, "Idle", dst + " doesn't answer pings - pick another target", "", "m")); return rows; }
            rows.Add(R(0, "Idle", idle.ToString("0", CultureInfo.CurrentCulture) + " ms to " + dst, "", "m"));
            double worst = 0; bool loaded = true, lost = false;
            foreach (bool down in new[] { true, false })
            {
                if (run.Stop) break;
                run.Status = down ? L.T("Download load + ping...") : L.T("Upload load + ping...");
                bool done = false; List<double> during = null; var load = new Run();   /* its own Run: iperf3's Mb/s stay out of this chart in ms */
                var pt = new Thread(() => { Thread.Sleep(1500); during = pings(400, () => { if (run.Stop) load.Stop = true; return done; }); }) { IsBackground = true, Name = "bloat ping" }; pt.Start();   /* skip TCP's first second-and-a-half (slow start) */
                List<string[]> ip; try { ip = Iperf(server, (down ? "-R" : "") + " -t 10 -P 4", load); } finally { done = true; }
                pt.Join(3000);
                List<double> got = pt.IsAlive ? null : during;   /* a ping thread that hasn't finished is never read while it writes */
                string want = down ? "Download" : "Upload";
                var thr = ip.FirstOrDefault(x => x[0] == "0" && x[1].StartsWith(want, StringComparison.Ordinal) && x[2].Contains("Mb/s"));   /* IsAlive below is what keeps the list safe */
                if (thr == null)
                {
                    // no load, no verdict: pings on an idle line would grade it A for nothing
                    var why = ip.FirstOrDefault(x => x[0] == "2"); loaded = false;
                    rows.Add(R(2, "During " + want.ToLowerInvariant(), "no load - " + (why != null ? Draw.Trunc(why[2], 90) : run.Stop ? "stopped" : "iperf3 gave no result"), why != null ? why[3] : "", "m"));
                    continue;
                }
                int sent = got != null ? got.Count : 0, okN = got != null ? got.Count(x => !double.IsNaN(x)) : 0;
                double ld = okN >= Math.Max(5, sent / 2) ? med(got) : double.NaN, add = ld - idle;   /* under half the pings back: no delay figure is trustworthy */
                if (!double.IsNaN(add)) worst = Math.Max(worst, add); else lost = true;
                string lossTxt = sent > 0 ? " · " + (sent - okN) + " of " + sent + " pings lost" : "";
                rows.Add(R(double.IsNaN(add) ? 2 : add > 200 ? 2 : add > 60 ? 1 : 0, "During " + want.ToLowerInvariant(), (double.IsNaN(ld) ? "too few pings came back to measure" : ld.ToString("0", CultureInfo.CurrentCulture) + " ms (+" + Math.Max(0, add).ToString("0", CultureInfo.CurrentCulture) + " ms)") + lossTxt + " · " + thr[2], "", "m"));
            }
            if (!loaded || run.Stop) { rows.Insert(0, R(1, "Bufferbloat grade", run.Stop ? "stopped - no grade" : "no grade - the line was never loaded in both directions", "The grade needs iperf3 to fill the line; see the row below for why it didn't.", "i")); return rows; }
            if (lost) { rows.Insert(0, R(2, "Bufferbloat grade", "inconclusive - most pings were lost while the line was full, so no delay could be measured", "Losing every ping under load is worse than any grade: the router's queue drops or the line can't carry the load. Try a lower load (iperf3 -b) or SQM on the router.", "i")); return rows; }
            string grade = worst < 5 ? "A+" : worst < 30 ? "A" : worst < 60 ? "B" : worst < 200 ? "C" : worst < 400 ? "D" : "F";
            rows.Insert(0, R(worst >= 200 ? 2 : worst >= 60 ? 1 : 0, "Bufferbloat grade", grade + " · latency rises up to " + worst.ToString("0", CultureInfo.CurrentCulture) + " ms when the line is full",
                (worst >= 60 ? "Calls and games stutter while someone uploads or downloads. The fix is on the router: turn on SQM / Smart Queue / fq_codel / cake, set a little under your real speed." : "Busy line or not, calls stay smooth.")
                + " The grade assumes iperf3 filled the line: if the speeds below are well under what you pay for, the server or this PC was the limit and the line wasn't really full." + (Mood.Grade(grade) != "" ? " " + Mood.Grade(grade) : ""), "i"));
            return rows;
        }
        static List<string[]> IperfOne(string host, Opt o, bool reverse, Run run)
        {
            bool udp = o.Udp; int port = o.Port, par = o.Par, secs = o.Secs + o.Omit; long udpRate = o.Rate; int len = BlockLen(o);
            var rows = new List<string[]>();
            var all = Resolve.Strict(host); if (all.Length == 0) throw new SocketException(11004);   /* 19 Dec (H4-19): a timeout stays a timeout */
            var addr = all.FirstOrDefault(a => o.V6 ? a.AddressFamily == AddressFamily.InterNetworkV6 : o.V4 ? a.AddressFamily == AddressFamily.InterNetwork : a.AddressFamily == AddressFamily.InterNetwork || a.AddressFamily == AddressFamily.InterNetworkV6);
            if (addr == null) throw new InvalidOperationException(o.V6 ? "this server has no IPv6 address" : o.V4 ? "this server has no IPv4 address" : "this name has no address");
            var rnd = new byte[36]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(rnd);
            var cookie = new byte[Cookie]; const string abc = "abcdefghijklmnopqrstuvwxyz234567"; for (int i = 0; i < 36; i++) cookie[i] = (byte)abc[rnd[i] % 32];
            using (var ctl = new TcpClient(addr.AddressFamily))
            {
                ctl.ReceiveTimeout = (secs + 20) * 1000; ctl.SendTimeout = 10000;
                if (!ctl.ConnectAsync(addr, port).Wait(5000)) throw new TimeoutException("no answer on TCP " + port);
                var cs = ctl.GetStream(); cs.Write(cookie, 0, Cookie);
                var streams = new List<Socket>(); long[] bytes = new long[1]; long pkts = 0, lost = 0; double jit = 0; var sw = new Stopwatch(); var threads = new List<Thread>();
                long atOmit = 0, jitN = 0; double jitSum = 0; var lockU = new object();
                // Stop (or a test that runs far past its length) closes every socket - that breaks any read or write that is waiting
                bool finished = false; var deadline = DateTime.UtcNow.AddSeconds(secs + 60);
                var guard = new Thread(() => { while (!finished) { if (run.Stop || DateTime.UtcNow > deadline) { try { ctl.Close(); } catch { } lock (streams) foreach (var s in streams) try { s.Close(); } catch { } return; } Thread.Sleep(200); } }) { IsBackground = true, Name = "iperf guard" };
                guard.Start();
                try
                {
                for (; ; )
                {
                    int st = cs.ReadByte(); if (st < 0) throw new InvalidOperationException("server closed the connection");
                    if (st == 9)   /* PARAM_EXCHANGE */
                    {
                        string js = "{" + (udp ? "\"udp\":true,\"bandwidth\":" + udpRate + "," : "\"tcp\":true,") + "\"len\":" + len + "," + (o.Window > 0 ? "\"window\":" + o.Window + "," : "") + (o.Mss > 0 ? "\"MSS\":" + o.Mss + "," : "") + (o.Tos > 0 ? "\"TOS\":" + o.Tos + "," : "") + "\"omit\":" + o.Omit + ",\"time\":" + o.Secs + ",\"num\":0,\"blockcount\":0,\"parallel\":" + par + (reverse ? ",\"reverse\":true" : "") + ",\"pacing_timer\":1000,\"client_version\":\"3.16\"}";
                        SendJson(cs, js);
                    }
                    else if (st == 10)   /* CREATE_STREAMS - once only: a server that asks again must not make us open socket after socket */
                    {
                        if (streams.Count > 0) throw new InvalidOperationException("the server asked for its streams twice - stopped (that isn't how iperf3 behaves)");
                        for (int i = 0; i < par; i++)
                        {
                            if (udp)
                            {
                                if (run.Stop) break;
                                var s = new Socket(addr.AddressFamily, SocketType.Dgram, ProtocolType.Udp); Tune(s, o); s.Connect(addr, port); s.ReceiveTimeout = 3000;
                                s.Send(new byte[] { 0x39, 0x38, 0x37, 0x36 });   /* UDP_CONNECT_MSG 0x36373839, sent in the server's (little-endian) byte order */
                                var rb = new byte[4]; int rn; try { rn = s.Receive(rb); } catch (SocketException) { throw new InvalidOperationException("UDP to the server is blocked (no reply on UDP " + port + ")"); }
                                bool okReply = rn == 4 && ((rb[0] == 0x36 && rb[1] == 0x37 && rb[2] == 0x38 && rb[3] == 0x39) || (rb[0] == 0xB1 && rb[1] == 0x68 && rb[2] == 0xDE && rb[3] == 0x3A));   /* UDP_CONNECT_REPLY 0x39383736, or the legacy 987654321 */
                                if (!okReply) throw new InvalidOperationException("the server answered the UDP setup with something unexpected");
                                lock (streams) streams.Add(s);
                            }
                            else
                            {
                                if (run.Stop) break;
                                var s = new Socket(addr.AddressFamily, SocketType.Stream, ProtocolType.Tcp); Tune(s, o);
                                var ca = s.BeginConnect(addr, port, null, null); if (!ca.AsyncWaitHandle.WaitOne(5000)) { s.Close(); throw new TimeoutException("stream " + (streams.Count + 1) + " couldn't connect in 5 s"); }
                                s.EndConnect(ca); s.Send(cookie); lock (streams) streams.Add(s);
                            }
                        }
                    }
                    else if (st == 1) { }   /* TEST_START */
                    else if (st == 2)   /* TEST_RUNNING: go */
                    {
                        if (sw.IsRunning) throw new InvalidOperationException("the server started the test twice - stopped");
                        sw.Start(); var end = DateTime.UtcNow.AddSeconds(secs);
                        foreach (var s0 in streams)
                        {
                            var s = s0;
                            var t = new Thread(() =>
                            {
                                var buf = new byte[len]; long seq = 0; var pace = Stopwatch.StartNew(); double perStream = udpRate / 8.0 / streams.Count;
                                long myMax = 0, myPk = 0, myLost = 0; double myJit = 0, myLast = double.NaN;   /* each stream counts its own sequence numbers (iperf3 does too) */
                                try
                                {
                                    s.ReceiveTimeout = 2000;
                                    while (DateTime.UtcNow < end && !run.Stop)
                                    {
                                        if (!reverse)
                                        {
                                            if (udp)
                                            {
                                                if (Interlocked.Read(ref bytes[0]) > perStream * streams.Count * pace.Elapsed.TotalSeconds) { Thread.Sleep(1); continue; }
                                                var now = DateTime.UtcNow - new DateTime(1970, 1, 1); long sec = (long)now.TotalSeconds; long us = (long)((now.TotalSeconds - sec) * 1e6); seq++;
                                                Be(buf, 0, (uint)sec); Be(buf, 4, (uint)us); Be(buf, 8, (uint)seq);
                                            }
                                            int n = s.Send(buf); Interlocked.Add(ref bytes[0], n);
                                        }
                                        else
                                        {
                                            int n; try { n = s.Receive(buf); } catch (SocketException se) { if (se.SocketErrorCode == SocketError.TimedOut) continue; break; }   /* only the 2 s timeout means "wait more" - a reset stream ends here */
                                            if (n <= 0) break; Interlocked.Add(ref bytes[0], n);
                                            if (udp && n >= 12)
                                            {
                                                uint sec = Ub(buf, 0), us = Ub(buf, 4); long sq = Ub(buf, 8);
                                                double sent = sec + us / 1e6, arr = (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds, transit = arr - sent;
                                                myPk++; SeqStep(sq, ref myMax, ref myLost); if (!double.IsNaN(myLast)) myJit += (Math.Abs(transit - myLast) - myJit) / 16; myLast = transit;
                                            }
                                        }
                                    }
                                }
                                catch (SocketException) { }
                                catch (ObjectDisposedException) { }
                                if (myPk > 0) lock (lockU) { pkts += myPk; lost += myLost; jitSum += myJit; jitN++; jit = jitSum / jitN; }
                            }) { IsBackground = true };
                            threads.Add(t); t.Start();
                        }
                        long prev = 0;
                        for (int i = 0; i < secs && !run.Stop; i++) { Thread.Sleep(1000); long b = Interlocked.Read(ref bytes[0]); run.Add((b - prev) * 8 / 1e6); prev = b; if (i + 1 == o.Omit) atOmit = b; run.Status = string.Format(reverse ? L.T("Download {0} / {1} s") : L.T("Upload {0} / {1} s"), i + 1, secs); }
                        var joinBy = DateTime.UtcNow.AddSeconds(5); foreach (var t in threads) t.Join(Math.Max(0, (int)(joinBy - DateTime.UtcNow).TotalMilliseconds));   /* one deadline for all streams */
                        sw.Stop();
                        cs.WriteByte(4);   /* TEST_END */
                    }
                    else if (st == 13)   /* EXCHANGE_RESULTS */
                    {
                        var sb = new StringBuilder("{\"cpu_util_total\":0,\"cpu_util_user\":0,\"cpu_util_system\":0,\"sender_has_retransmits\":-1,\"streams\":[");
                        // stream ids 1, 3, 4, 5...: the same numbering iperf3 itself uses (id 2 is skipped on purpose - it matches what the server expects)
                        for (int i = 0; i < streams.Count; i++) sb.Append(i > 0 ? "," : "").Append("{\"id\":" + (i == 0 ? 1 : i + 2) + ",\"bytes\":" + (Interlocked.Read(ref bytes[0]) / streams.Count) + ",\"retransmits\":-1,\"jitter\":" + (jit).ToString("0.######", CultureInfo.InvariantCulture) + ",\"errors\":" + lost + ",\"omitted_errors\":0,\"packets\":" + pkts + ",\"omitted_packets\":0,\"start_time\":0,\"end_time\":" + sw.Elapsed.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) + "}");
                        sb.Append("]}"); SendJson(cs, sb.ToString());
                        var sj = Json.Parse(ReadJson(cs)) as Dictionary<string, object>;
                        double sBytes = 0, sJit = 0, sErr = 0, sPk = 0;
                        object so = null; var ss = sj != null && sj.TryGetValue("streams", out so) ? so as List<object> : null;
                        if (ss != null) foreach (Dictionary<string, object> x in ss.OfType<Dictionary<string, object>>()) { sBytes += Num(x, "bytes"); sJit = Math.Max(sJit, Num(x, "jitter")); sErr += Num(x, "errors"); sPk += Num(x, "packets"); }
                        double secsDone = Math.Max(0.5, sw.Elapsed.TotalSeconds - o.Omit), mine = Interlocked.Read(ref bytes[0]) - atOmit;
                        // review 29 Nov (F01): an upload's speed is what the server says ARRIVED - a reported 0 is 0, not "missing" (it was
                        // replaced by what we sent, so a failed upload looked fast). No figure from the server: it says it's the sent rate.
                        bool sHave = ss != null && ss.OfType<Dictionary<string, object>>().Any(x => x.ContainsKey("bytes"));
                        double recvBytes = reverse ? mine : (sHave ? sBytes : mine);
                        double mbps = recvBytes * 8 / 1e6 / secsDone, sentMbps = mine * 8 / 1e6 / secsDone;
                        string dir = reverse ? "Download (server → you)" : sHave ? "Upload (you → server)" : "Upload (you → server) - sent, not confirmed";
                        if (!reverse && !sHave) rows.Add(R(1, "Server's figure", "the server didn't say how much arrived", "This is what left this PC. What reached the server is unknown - an older or unusual iperf3 server.", "m"));
                        else if (!reverse && sentMbps > 0 && Math.Abs(sentMbps - mbps) / sentMbps > 0.05) rows.Add(R(mbps < sentMbps * 0.5 ? 2 : 1, "Sent vs arrived", sentMbps.ToString("0.0", CultureInfo.CurrentCulture) + " Mb/s sent · " + mbps.ToString("0.0", CultureInfo.CurrentCulture) + " Mb/s arrived", "The difference was lost or held up on the way.", "m"));
                        rows.Add(R(mbps <= 0 && (reverse || sHave) ? 2 : 0, dir, mbps.ToString("0.0", CultureInfo.CurrentCulture) + " Mb/s" + (par > 1 ? " over " + par + " streams" : "") + (udp ? "" : " (TCP)"), udp ? (mbps >= udpRate / 1e6 * 0.95 ? "The rate you asked for (-b) - raise it to find the limit; loss below shows when the line can't keep up." : "Less than the " + (udpRate / 1e6).ToString("0.#", CultureInfo.CurrentCulture) + " Mb/s asked for - this PC, the line or the server couldn't send that fast.") : Explain(mbps), "m"));
                        if (udp)
                        {
                            rows.Add(UdpRow(reverse, pkts, lost, jit, sHave, sPk, sErr, sJit, udpRate));
                        }
                    }
                    else if (st == 14) { cs.WriteByte(16); break; }   /* DISPLAY_RESULTS -> IPERF_DONE */
                    else if (st == 255 || st == 254) throw new InvalidOperationException(st == 255 ? "the server refused (busy with another test?)" : "server error");
                    else if (st == 11 || st == 15) throw new InvalidOperationException("server ended the test");
                }
                }
                catch (Exception) { if (!run.Stop) throw; rows.Clear(); rows.Add(R(1, "Stopped", "the test was stopped - no result", "", "m")); }
                finally { finished = true; lock (streams) foreach (var s in streams) try { s.Close(); } catch { } }
            }
            return rows;
        }
        // one UDP packet's number: a jump counts the ones between as lost; one that comes late after all is taken off again (as iperf3)
        internal static void SeqStep(long sq, ref long max, ref long lost)
        {
            if (sq > max) { lost += sq - max - 1; max = sq; } else if (lost > 0) lost--;
        }
        static void Tune(Socket s, Opt o)
        {
            if (o.Window > 0) { s.SendBufferSize = (int)o.Window; s.ReceiveBufferSize = (int)o.Window; }
            if (o.Tos > 0 && s.AddressFamily == AddressFamily.InterNetwork) try { s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.TypeOfService, o.Tos); } catch (SocketException) { }
            if (o.Tos > 0 && s.AddressFamily == AddressFamily.InterNetworkV6) try { s.SetSocketOption(SocketOptionLevel.IPv6, (SocketOptionName)39, o.Tos); } catch (SocketException) { }   /* IPV6_TCLASS: the same marking over IPv6 (Windows may still need a QoS policy to send it) */
        }
        static string Explain(double mbps)
        {
            return mbps > 800 ? "Gigabit-class - the link and both machines keep up." : mbps > 300 ? "Fast. Typical for good Wi-Fi 5/6 close to the router, or a cable." : mbps > 80 ? "Fine for everything including 4K and big downloads; on Wi-Fi, distance and walls take the rest."
                : mbps > 20 ? "Enough for calls and HD video; downloads feel slow." : "Slow - on Wi-Fi move closer or plug in; if it's this slow on a cable, check the link speed and the switch.";
        }
        static double Num(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v is double ? (double)v : 0; }
        static void SendJson(NetworkStream s, string js) { var b = Encoding.UTF8.GetBytes(js); var l = new byte[4]; Be(l, 0, (uint)b.Length); s.Write(l, 0, 4); s.Write(b, 0, b.Length); }
        static string ReadJson(NetworkStream s) { var l = ReadN(s, 4); int n = (int)Ub(l, 0); if (n <= 0 || n > 1 << 20) throw new InvalidOperationException("bad results from the server"); return Encoding.UTF8.GetString(ReadN(s, n)); }
        static byte[] ReadN(NetworkStream s, int n, Stopwatch since, int maxMs) { var b = new byte[n]; int got = 0; while (got < n) { if (since.ElapsedMilliseconds > maxMs) throw new System.IO.IOException("too slow - stopped after " + maxMs / 1000 + " s"); int r = s.Read(b, got, n - got); if (r <= 0) throw new InvalidOperationException("server closed the connection"); got += r; } return b; }
        static byte[] ReadN(NetworkStream s, int n) { var b = new byte[n]; int got = 0; while (got < n) { int r = s.Read(b, got, n - got); if (r <= 0) throw new InvalidOperationException("server closed the connection"); got += r; } return b; }
        static void Be(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
        static uint Ub(byte[] b, int o) { return (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]); }

        // ================================================================== sustained ping
        // the longest run of lost pings: how many, and how long it lasted by the clock - a lost ping waits a second or more, not one interval
        internal static void LongestGap(List<double> ms, List<double> at, double end, out int n, out double secs)
        {
            n = 0; secs = 0; int cur = 0;
            for (int i = 0; i < ms.Count; i++)
            {
                if (!double.IsNaN(ms[i])) { cur = 0; continue; }
                if (++cur > n && i < at.Count) { n = cur; secs = (i + 1 < at.Count ? at[i + 1] : end) - at[i - cur + 1]; }
            }
        }
        // is it there although it answers no ping? At home: it has a hardware address (Windows asks for it). Anywhere: a connection to 443, 80 or 53
        // is taken or refused - both come from a machine that is on. "" = nothing at all
        internal static string Alive(IPAddress a)
        {
            if (HomeNet.Here(a)) try { var mac = new byte[6]; int len = 6; if (Native.SendARP(BitConverter.ToInt32(a.GetAddressBytes(), 0), 0, mac, ref len) == 0 && len > 0 && mac.Any(b => b != 0)) return "it answers on your own network"; } catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
            int[] ports = { 443, 80, 53 }; var said = new string[ports.Length]; var go = ports.Select((port, i) => new Thread(() =>
            {
                using (var c = new TcpClient(a.AddressFamily)) try { var w = c.BeginConnect(a, port, null, null); if (!w.AsyncWaitHandle.WaitOne(3000)) return; c.EndConnect(w); said[i] = "a connection on port " + port + " works"; } catch (SocketException e) { if (e.SocketErrorCode == SocketError.ConnectionRefused) said[i] = "it refused a connection on port " + port; }   /* Windows takes two seconds to say "refused" */
            }) { IsBackground = true }).ToList(); foreach (var t in go) t.Start(); foreach (var t in go) t.Join(4000); var first = said.FirstOrDefault(z => z != null); if (first != null) return first;
            return "";
        }
        public static List<string[]> Sustained(string target, string countIn, string ivIn, Run run)
        {
            var rows = new List<string[]>(); var a = Icmp.Resolve4(target);
            if (a == null) { rows.Add(R(2, "Target", Icmp.Why(target, "couldn't find " + target + " (IPv4)"), "", "u")); return rows; }
            int n, iv; if (!int.TryParse(countIn, out n)) n = 200; if (!int.TryParse(ivIn, out iv)) iv = 200; int asked = n; n = Math.Max(10, Math.Min(2000, n)); iv = Math.Max(20, Math.Min(5000, iv));
            if (asked != n) rows.Add(R(3, "How many", n + " pings sent, not " + asked + " - it works from 10 to 2,000", "", "i"));
            run.SeriesUnit = "ms"; var all = Stopwatch.StartNew(); var at = new List<double>();
            for (int i = 0; i < n && !run.Stop; i++)
            {
                at.Add(all.Elapsed.TotalSeconds); var sw = Stopwatch.StartNew(); var r = Icmp.Echo(a, 32, 128, false, Math.Max(1000, iv * 3), false);
                run.Add(r.Status == Icmp.Ok ? r.Rtt : double.NaN); run.Status = string.Format(L.T("{0} / {1} pings to {2}"), (i + 1), n, a);
                int wait = iv - (int)sw.ElapsedMilliseconds; if (wait > 0) Thread.Sleep(wait);
            }
            var s = run.Copy(); var ok = s.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList();
            int lostN = s.Count - ok.Count, burst; double burstS; LongestGap(s, at, all.Elapsed.TotalSeconds, out burst, out burstS);
            double jit = 0; int pairs = 0; for (int i = 1; i < s.Count; i++) if (!double.IsNaN(s[i]) && !double.IsNaN(s[i - 1])) { jit += Math.Abs(s[i] - s[i - 1]); pairs++; } pairs = Math.Max(1, pairs);   /* divide by the pairs actually summed */ jit /= pairs;
            // release check RC-001: a run stopped early says so first, and one stopped before any ping measured nothing - never "0% lost"
            if (s.Count == 0) { rows.Add(R(1, "Stopped", "stopped by you before the first ping - nothing was measured", "", "m")); return rows; }
            if (s.Count < n) rows.Add(R(1, "Stopped", "stopped by you after " + s.Count + " of " + n + " pings - the figures below cover only those", "", "m"));
            double loss = 100.0 * lostN / s.Count;
            if (ok.Count == 0 && s.Count >= 3)
            {
                run.Status = L.T("No ping came back. Trying a connection..."); string how = Alive(a);
                if (how != "") { rows.Add(R(3, "Lost", "can't be measured: " + target + " is there (" + how + "), it just doesn't answer ping", "Many servers, firewalls and some routers ignore ping. That's a setting, not a fault.", "u")); return rows; }
            }
            rows.Add(R(loss > 2 ? 2 : loss > 0 ? 1 : 0, "Lost", lostN + " of " + s.Count + " (" + loss.ToString("0.#", CultureInfo.CurrentCulture) + "%)" + (burst > 1 ? " · longest gap " + burst + " in a row (" + burstS.ToString("0.#", CultureInfo.CurrentCulture) + " s)" : ""), ok.Count == 0 && s.Count > 0 ? "Nothing answered: no ping" + (s.Count >= 3 ? ", and no connection on the usual ports" : "") + ". The address may be wrong or switched off, or the line is down. Try your router or 1.1.1.1 to see if the line itself is fine." : burst > 3 ? "Losses come in bursts - typical of Wi-Fi roaming, interference or a link flapping, not of a busy line." : "", "m"));
            if (ok.Count > 0)
            {
                rows.Add(R(0, "Delay", "min " + ok[0].ToString("0", CultureInfo.CurrentCulture) + " · median " + ok[ok.Count / 2].ToString("0", CultureInfo.CurrentCulture) + " · 95% under " + ok[(int)(ok.Count * 0.95) < ok.Count ? (int)(ok.Count * 0.95) : ok.Count - 1].ToString("0", CultureInfo.CurrentCulture) + " · max " + ok.Last().ToString("0", CultureInfo.CurrentCulture) + " ms", "", "m"));
                rows.Add(R(jit > 30 ? 2 : jit > 10 ? 1 : 0, "Jitter", jit.ToString("0.0", CultureInfo.CurrentCulture) + " ms between pings", jit > 30 ? "Calls will stutter at this jitter." : "", "m"));
            }
            return rows;
        }

        // ================================================================== dig
        static readonly Dictionary<string, int> Types = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "A", 1 }, { "NS", 2 }, { "CNAME", 5 }, { "SOA", 6 }, { "PTR", 12 }, { "MX", 15 }, { "TXT", 16 }, { "AAAA", 28 }, { "SRV", 33 }, { "CAA", 257 }, { "DS", 43 }, { "SSHFP", 44 }, { "DNSKEY", 48 }, { "TLSA", 52 }, { "SVCB", 64 }, { "HTTPS", 65 } };
        public sealed class Rr { public string Name = "", Type = "", Data = ""; public int Ttl; public int Section; }
        public sealed class Msg { public int Lost;   /* records the header promised that weren't in the packet */ public int Rcode; public bool Aa, Ad, Tc; public List<Rr> Rrs = new List<Rr>(); public string From = ""; public long Ms; }
        internal static bool NullMx(Rr r) { if (r.Type != "MX") return false; var p = (r.Data ?? "").Trim().Split(' '); return p.Length >= 1 && p[0] == "0" && (p.Length == 1 || p[1].Trim('.') == ""); }
        public static List<string[]> Dig(string name, string type, string server, Monitor m)
        {
            var rows = new List<string[]>(); name = (name ?? "").Trim().TrimEnd('.'); type = string.IsNullOrWhiteSpace(type) ? "A" : type.Trim().ToUpperInvariant();
            bool trace = type == "TRACE"; if (trace) type = "A";
            int t; if (!Types.TryGetValue(type, out t)) { rows.Add(R(2, "Type", type + " isn't supported - use A, AAAA, MX, TXT, NS, CNAME, SOA, SRV, CAA, PTR, HTTPS, SVCB, DS, DNSKEY, TLSA, SSHFP or TRACE", "", "u")); return rows; }
            if (name == "" || name.Length > 253) { rows.Add(R(2, "Name", "type a name, e.g. cloudflare.com", "", "u")); return rows; }
            IPAddress ipq; if (t == 12 && IPAddress.TryParse(name, out ipq)) name = PtrName(ipq);
            if (trace) return Trace(name, rows);
            IPAddress srv = null; string dns; lock (m.L) dns = m.DnsServer; Msg msg; object srvName;
            string sv = (server ?? "").Trim().TrimStart('@');
            if (sv.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                // over HTTPS (RFC 8484): the same question, POSTed to the DoH address you typed
                Uri du; if (!Uri.TryCreate(sv, UriKind.Absolute, out du)) { rows.Add(R(2, "Server", "not a DoH address - e.g. https://cloudflare-dns.com/dns-query", "", "u")); return rows; }
                if (du.AbsolutePath == "/") du = new Uri(du, "/dns-query");
                string why; msg = QueryDoh(du, name, t, out why); srvName = du.Host + " (DoH)";
                if (msg == null) { rows.Add(R(2, "Answer", "no DNS answer from " + du + " - " + why, "", "m")); return rows; }
            }
            else
            {
                // the server you typed is the server asked - never a quiet fall back to this PC's DNS
                string svh = sv; int c53 = sv.LastIndexOf(':'); if (sv.StartsWith("[", StringComparison.Ordinal) && sv.Contains("]")) svh = sv.Substring(1, sv.IndexOf(']') - 1); else if (c53 > 0 && sv.IndexOf(':') == c53 && sv.Substring(c53 + 1) == "53") svh = sv.Substring(0, c53);
                // a port other than 53 ("1.1.1.1:5353", "[2001:db8::1]:5353"): said, never misread as a name or ignored
                var portM = System.Text.RegularExpressions.Regex.Match(sv, @"^(?:\[[^\]]+\]|[^:\[\]]+):([0-9]+)$");
                if (portM.Success && portM.Groups[1].Value != "53") { rows.Add(R(2, "Server", "only port 53 is supported - type the server without :" + portM.Groups[1].Value, "", "u")); return rows; }
                if (sv != "" && !IPAddress.TryParse(svh, out srv))
                {
                    IPAddress[] byName = null; try { byName = Resolve.Addresses(svh); } catch (SocketException) { } catch (ArgumentException) { }
                    srv = byName == null ? null : byName.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? byName.FirstOrDefault();
                    if (srv == null) { rows.Add(R(2, "Server", "\"" + sv + "\" isn't an address, and the name doesn't resolve - type an IP (1.1.1.1) or a DoH address (https://...)", "", "u")); return rows; }
                    rows.Add(R(3, "Server", svh + " is " + srv + " (looked up with this PC's DNS)", "", "m"));
                }
                else if (sv == "" && !IPAddress.TryParse((dns ?? "").Split(',')[0].Trim(), out srv)) { rows.Add(R(2, "Server", "no DNS server to ask - type one, e.g. 1.1.1.1, or a DoH address", "", "u")); return rows; }
                msg = Query(srv, name, t, true); srvName = srv;
                if (msg == null) { rows.Add(Question(name, 1, true, new byte[2]) == null ? R(2, "Name", "a part of the name is empty or longer than 63 characters - nothing was sent", "", "u") : R(2, "Answer", QueryRefused ? srv + " refused - nothing answers DNS (UDP 53) there" : !string.IsNullOrEmpty(QueryWhy) ? srv + " " + QueryWhy : "no answer from " + srv + " in 3 s", "", "m")); return rows; }
            }
            object srv2 = srvName;
            rows.Add(R(msg.Rcode == 0 ? 0 : msg.Rcode == 3 ? 1 : 2, "Status", (msg.Rcode == 0 ? "NOERROR" : msg.Rcode == 3 ? "NXDOMAIN - the name doesn't exist" : msg.Rcode == 2 ? "SERVFAIL - the server couldn't get an answer" : msg.Rcode == 5 ? "REFUSED - this server won't answer this question for this PC" : msg.Rcode == 1 ? "FORMERR - the server didn't understand the question" : msg.Rcode == 4 ? "NOTIMP - the server doesn't do this kind of question" : "error " + msg.Rcode) + " from " + srv2 + " in " + msg.Ms + " ms" + (msg.Aa ? " · authoritative" : "") + (msg.Ad ? " · DNSSEC validated (AD)" : ""), msg.Rcode == 2 ? "Often a DNSSEC failure or the domain's own servers being down." : "", "m"));
            foreach (var r in msg.Rrs.Where(x => x.Section == 1)) rows.Add(R(3, r.Type + "  " + r.Name, (NullMx(r) ? "0 .   - a \"null MX\": this domain accepts no mail (RFC 7505)" : r.Data) + "   (TTL " + r.Ttl + " s)", "", "m"));   /* the tool run, 22 Nov: a null MX printed as "0 " with nothing after it */
            if (msg.Lost > 0) rows.Add(R(1, "Not complete", msg.Lost + (msg.Lost == 1 ? " record" : " records") + " in this answer couldn't be read", "The packet ended early or is damaged: a server or a filter on the way did that.", "m"));
            else if (!msg.Rrs.Any(x => x.Section == 1) && msg.Rcode == 0) rows.Add(R(1, "Answer", "no " + type + " records for this name", "", "m"));
            foreach (var r in msg.Rrs.Where(x => x.Section == 2).Take(4)) rows.Add(R(3, "authority  " + r.Type, r.Name + " → " + r.Data, "", "m"));
            return rows;
        }
        static List<string[]> Trace(string name, List<string[]> rows)
        {
            var server = IPAddress.Parse("198.41.0.4"); string sname = "a.root-servers.net";
            for (int step = 0; step < 10; step++)
            {
                var msg = Query(server, name, 1, false);
                if (msg == null) { rows.Add(R(2, "step " + (step + 1), sname + " (" + server + ") didn't answer", "", "m")); break; }
                var ans = msg.Rrs.Where(x => x.Section == 1).ToList();
                if (ans.Count > 0 || msg.Aa || msg.Rcode != 0)
                {
                    rows.Add(R(msg.Rcode == 0 ? 0 : 1, "step " + (step + 1), sname + " (" + msg.Ms + " ms): " + (ans.Count > 0 ? string.Join(", ", ans.Select(a => a.Type + " " + a.Data).Take(4)) : msg.Rcode == 3 ? "the name doesn't exist" : "no address"), msg.Aa ? "This server is the domain's own (authoritative) server - the final answer." : "", "m"));
                    break;
                }
                var ns = msg.Rrs.Where(x => x.Section == 2 && x.Type == "NS").Select(x => x.Data).ToList();
                if (ns.Count == 0) { rows.Add(R(1, "step " + (step + 1), sname + " gave no referral", "", "m")); break; }
                string zone = msg.Rrs.First(x => x.Section == 2 && x.Type == "NS").Name;
                rows.Add(R(3, "step " + (step + 1), sname + " (" + msg.Ms + " ms) says: ask the servers for " + (zone == "" ? "." : zone) + " - " + string.Join(", ", ns.Take(3)), step == 0 ? "The root servers only know who runs each top-level domain." : "", "m"));
                var glue = msg.Rrs.Where(x => x.Section == 3 && (x.Type == "A" || x.Type == "AAAA") && ns.Contains(x.Name, StringComparer.OrdinalIgnoreCase)).OrderBy(x => x.Type == "A" ? 0 : 1).FirstOrDefault();   /* IPv6-only glue is glue too */
                IPAddress next = null; if (glue != null && !IPAddress.TryParse(glue.Data, out next)) next = null;
                if (next == null) try { var na = Resolve.Addresses(ns[0]); next = na.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? na.FirstOrDefault(); } catch { }
                if (next == null) { rows.Add(R(1, "next", "couldn't find the address of " + ns[0], "", "m")); break; }
                if (!Online.Shareable(next.ToString())) { rows.Add(R(1, "next", "the referral points at " + next + ", a private or local address - not followed (a public name's servers are public)", "", "m")); break; }   /* 19 Dec (T2-5) */
                server = next; sname = glue != null ? glue.Name : ns[0];
            }
            return rows;
        }
        [ThreadStatic] public static bool QueryRefused;   /* 19 Dec (T161-2): the last Query got "port unreachable" - nothing runs DNS there */
        [ThreadStatic] public static string QueryWhy;   /* 22 Dec: something did come back, but it wasn't a usable answer - in words; "" = nothing came */
        public static Msg Query(IPAddress server, string name, int type, bool rd) { return Query(server, name, type, rd, 53, 3000); }
        internal static Msg Query(IPAddress server, string name, int type, bool rd, int port, int wait)
        {
            QueryRefused = false; QueryWhy = "";
            var id = new byte[2]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(id);
            var qa = Question(name, type, rd, id); if (qa == null) return null; var q = new List<byte>(qa);
            var sw = Stopwatch.StartNew(); byte[] resp = null;
            try
            {
                using (var u = new UdpClient(server.AddressFamily))
                {
                    u.Connect(server, port); u.Send(q.ToArray(), q.Count);   /* connected: only the server we asked can answer */
                    while (true)   /* 22 Dec: a stray or forged packet is passed over, the real answer can still follow */
                    {
                        int left = wait - (int)sw.ElapsedMilliseconds; if (left < 1) return null; u.Client.ReceiveTimeout = left;
                        var from = Toolkit.AnyEp(u); resp = u.Receive(ref from);
                        if (resp.Length >= 12 && resp[0] == id[0] && resp[1] == id[1] && (resp[2] & 0x80) != 0) break;
                        QueryWhy = resp.Length < 12 ? "sent back " + resp.Length + " bytes that aren't a DNS answer" : resp[0] == id[0] && resp[1] == id[1] ? "sent the question back instead of an answer" : "answered with the wrong ID, so the answer was thrown away";
                    }
                }
                if ((resp[2] & 2) != 0)   /* truncated: ask again over TCP */
                {
                    QueryWhy = "answered, but the answer is too big for UDP and TCP " + port + " doesn't work there";
                    using (var tc = new TcpClient(server.AddressFamily))
                    {
                        if (!tc.ConnectAsync(server, port).Wait(Door.Least)) return null; var s = tc.GetStream(); s.ReadTimeout = 3000;
                        var l = new[] { (byte)(q.Count >> 8), (byte)q.Count }; s.Write(l, 0, 2); s.Write(q.ToArray(), 0, q.Count);
                        var lb = ReadN(s, 2, sw, 8000); resp = ReadN(s, lb[0] << 8 | lb[1], sw, 8000);   /* 8 s in all for the whole question - a dripping server can't hold dig */
                        if (resp == null || resp.Length < 12 || resp[0] != id[0] || resp[1] != id[1]) return null;
                    }
                    QueryWhy = "";
                }
            }
            catch (SocketException se) { QueryRefused = se.SocketErrorCode == SocketError.ConnectionReset; return null; }
            catch (InvalidOperationException) { return null; }
            catch (System.IO.IOException) { return null; }   /* the TCP retry cut off */
            catch (AggregateException) { return null; }   /* the TCP retry refused */
            return Parse(resp, sw.ElapsedMilliseconds, server.ToString());
        }
        // ip -> the reverse name: 4.3.2.1.in-addr.arpa, or 32 nibbles .ip6.arpa
        public static string PtrName(IPAddress ip)
        {
            var b = ip.GetAddressBytes();
            if (ip.AddressFamily == AddressFamily.InterNetwork) return string.Join(".", b.Reverse()) + ".in-addr.arpa";
            var sb = new StringBuilder(); for (int i = b.Length - 1; i >= 0; i--) sb.Append("0123456789abcdef"[b[i] & 15]).Append('.').Append("0123456789abcdef"[b[i] >> 4]).Append('.');
            return sb + "ip6.arpa";
        }
        static byte[] Question(string name, int type, bool rd, byte[] id)
        {
            var q = new List<byte> { id[0], id[1], (byte)(rd ? 1 : 0), 0, 0, 1, 0, 0, 0, 0, 0, 1 };
            if (name.Any(ch => ch > 127)) try { name = new IdnMapping().GetAscii(name); } catch (ArgumentException) { return null; }   /* bücher.de -> xn--bcher-kva.de, never "b?cher" */
            foreach (var label in name.Split('.')) { var b = Encoding.ASCII.GetBytes(label); if (b.Length == 0 || b.Length > 63) return null; q.Add((byte)b.Length); q.AddRange(b); }
            q.Add(0); q.Add((byte)(type >> 8)); q.Add((byte)type); q.Add(0); q.Add(1);
            q.AddRange(new byte[] { 0, 0, 41, 0x10, 0, 0, 0, 0x80, 0, 0, 0 });   /* EDNS0, 4096 bytes, DO bit */
            return q.ToArray();
        }
        // DNS over HTTPS: the wire question POSTed as application/dns-message; id 0 as RFC 8484 asks; answer capped at 64 KB
        public static Msg QueryDoh(Uri url, string name, int type, out string why)
        {
            why = ""; var q = Question(name, type, true, new byte[2]); if (q == null) { why = "bad name"; return null; }
            var sw = Stopwatch.StartNew();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(url); req.Method = "POST"; req.ContentType = "application/dns-message"; req.Accept = "application/dns-message";
                req.Timeout = 6000; req.ReadWriteTimeout = 6000; req.AllowAutoRedirect = false; req.UserAgent = "AdeeboMeter/" + Program.Version; req.Proxy = HttpSmall.Proxy(); req.ContentLength = q.Length; req.ServicePoint.BindIPEndPointDelegate = null; Resolve.GuardWeb(req);
                using (var rs = req.GetRequestStream()) rs.Write(q, 0, q.Length);
                using (var resp = (HttpWebResponse)req.GetResponse()) using (var st = resp.GetResponseStream())
                {
                    if (!(resp.ContentType ?? "").StartsWith("application/dns-message", StringComparison.OrdinalIgnoreCase)) { why = "the server answered " + (int)resp.StatusCode + " " + Draw.Trunc(resp.ContentType ?? "", 40) + ", not DNS"; return null; }
                    var ms = new System.IO.MemoryStream(); var buf = new byte[4096]; int n;
                    while ((n = st.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > 65535) { why = "answer too big"; return null; } if (sw.ElapsedMilliseconds > 8000) { why = "too slow - stopped after 8 s"; return null; } }
                    var b = ms.ToArray(); if (b.Length < 12) { why = "short answer"; return null; }
                    return Parse(b, sw.ElapsedMilliseconds, url.Host);
                }
            }
            catch (WebException e) { why = Draw.Trunc(e.Message, 80); return null; }
            catch (System.IO.IOException e) { why = Draw.Trunc(e.Message, 80); return null; }
        }
        static string Hex(byte[] b, int o, int n) { var sb = new StringBuilder(); for (int i = 0; i < n && o + i < b.Length; i++) sb.Append(b[o + i].ToString("X2", CultureInfo.InvariantCulture)); return sb.ToString(); }
        static readonly Dictionary<int, string> DnsAlg = new Dictionary<int, string> { { 5, "RSASHA1" }, { 7, "RSASHA1-NSEC3" }, { 8, "RSASHA256" }, { 10, "RSASHA512" }, { 13, "ECDSAP256SHA256" }, { 14, "ECDSAP384SHA384" }, { 15, "ED25519" }, { 16, "ED448" } };
        static string Alg(int a) { string n; return DnsAlg.TryGetValue(a, out n) ? n : "alg " + a; }
        static readonly string[] SvcKeys = { "mandatory", "alpn", "no-default-alpn", "port", "ipv4hint", "ech", "ipv6hint" };
        // HTTPS / SVCB (RFC 9460): priority, target, then the parameters a browser uses (alpn h3 = HTTP/3, ech = Encrypted Client Hello)
        static string Svcb(byte[] b, int d, int len)
        {
            int x = d + 2, end = d + len; string tgt = Name(b, ref x); var sb = new StringBuilder();
            int pri = b[d] << 8 | b[d + 1]; sb.Append(pri == 0 ? "alias of " : "priority " + pri + " ").Append(tgt == "" ? "." : tgt);
            while (x + 4 <= end)
            {
                int k = b[x] << 8 | b[x + 1], l = b[x + 2] << 8 | b[x + 3]; x += 4; if (x + l > end) break;
                string kn = k < SvcKeys.Length ? SvcKeys[k] : "key" + k, v;
                if (k == 1) { var a = new List<string>(); int y = x; while (y < x + l) { int al = b[y++]; a.Add(Encoding.ASCII.GetString(b, y, Math.Min(al, x + l - y))); y += al; } v = string.Join(",", a); }
                else if (k == 3 && l == 2) v = (b[x] << 8 | b[x + 1]).ToString(CultureInfo.InvariantCulture);
                else if (k == 4) { var a = new List<string>(); for (int y = x; y + 4 <= x + l; y += 4) a.Add(new IPAddress(new[] { b[y], b[y + 1], b[y + 2], b[y + 3] }).ToString()); v = string.Join(",", a); }
                else if (k == 6) { var a = new List<string>(); for (int y = x; y + 16 <= x + l; y += 16) { var z = new byte[16]; Array.Copy(b, y, z, 0, 16); a.Add(new IPAddress(z).ToString()); } v = string.Join(",", a); }
                else if (k == 5) v = "(" + l + " bytes - Encrypted Client Hello is on)";
                else v = l == 0 ? "" : Hex(b, x, Math.Min(l, 16)) + (l > 16 ? "..." : "");
                sb.Append(' ').Append(kn).Append(v != "" ? "=" + v : ""); x += l;
            }
            return sb.ToString();
        }
        public static Msg Parse(byte[] resp, long ms, string from)
        {
            var msg = new Msg { Ms = ms, From = from, Aa = (resp[2] & 4) != 0, Tc = (resp[2] & 2) != 0, Ad = (resp[3] & 0x20) != 0, Rcode = resp[3] & 15 };
            int promised = 0, read = 0; int qd = resp[4] << 8 | resp[5], an = resp[6] << 8 | resp[7], ns = resp[8] << 8 | resp[9], ar = resp[10] << 8 | resp[11], p = 12;
            promised = an; try
            {
                for (int i = 0; i < qd; i++) { Name(resp, ref p); p += 4; }
                for (int sec = 1; sec <= 3; sec++)
                    for (int i = 0; i < (sec == 1 ? an : sec == 2 ? ns : ar); i++)
                    {
                        var r = new Rr { Section = sec, Name = Name(resp, ref p) }; int ty = resp[p] << 8 | resp[p + 1]; r.Ttl = resp[p + 4] << 24 | resp[p + 5] << 16 | resp[p + 6] << 8 | resp[p + 7]; int len = resp[p + 8] << 8 | resp[p + 9]; p += 10; int d = p;
                        if (d + len > resp.Length) break; if (sec == 1) read++;
                        r.Type = Types.FirstOrDefault(x => x.Value == ty).Key ?? (ty == 41 ? "OPT" : ty == 46 ? "RRSIG" : ty == 47 ? "NSEC" : ty == 50 ? "NSEC3" : ty == 51 ? "NSEC3PARAM" : ty == 59 ? "CDS" : ty == 60 ? "CDNSKEY" : ty == 39 ? "DNAME" : ty == 35 ? "NAPTR" : ty == 13 ? "HINFO" : "type" + ty);
                        int need = ty == 1 ? 4 : ty == 28 ? 16 : ty == 15 ? 3 : ty == 33 ? 7 : ty == 257 ? 2 : ty == 43 ? 5 : ty == 48 ? 5 : ty == 44 ? 3 : ty == 52 ? 4 : ty == 64 || ty == 65 ? 3 : 0;
                        if (len < need) { r.Data = "(short record - " + len + " bytes)"; p = d + len; if (ty != 41) msg.Rrs.Add(r); continue; }   /* one bad record never loses the rest */
                        switch (ty)
                        {
                            case 1: r.Data = new IPAddress(new[] { resp[d], resp[d + 1], resp[d + 2], resp[d + 3] }).ToString(); break;
                            case 28: { var b = new byte[16]; Array.Copy(resp, d, b, 0, 16); r.Data = new IPAddress(b).ToString(); break; }
                            case 2: case 5: case 12: { int x = d; r.Data = Name(resp, ref x); break; }
                            case 15: { int x = d + 2; r.Data = (resp[d] << 8 | resp[d + 1]) + " " + Name(resp, ref x); break; }
                            case 33: { int x = d + 6; r.Data = "priority " + (resp[d] << 8 | resp[d + 1]) + " weight " + (resp[d + 2] << 8 | resp[d + 3]) + " port " + (resp[d + 4] << 8 | resp[d + 5]) + " → " + Name(resp, ref x); break; }
                            case 6: { int x = d; string mn = Name(resp, ref x), rn = Name(resp, ref x); r.Data = mn + " " + rn + (x + 4 <= d + len ? " serial " + ((uint)(resp[x] << 24 | resp[x + 1] << 16 | resp[x + 2] << 8 | resp[x + 3])) : " (short record)"); break; }
                            case 16: { var sb = new StringBuilder(); int x = d; while (x < d + len) { int l = resp[x++]; sb.Append('"').Append(Encoding.UTF8.GetString(resp, x, Math.Min(l, d + len - x))).Append("\" "); x += l; } r.Data = sb.ToString().Trim(); break; }
                            case 257: { int tl = Math.Min(resp[d + 1], len - 2); r.Data = (resp[d] != 0 ? "critical " : "") + Encoding.ASCII.GetString(resp, d + 2, tl) + " \"" + Encoding.ASCII.GetString(resp, d + 2 + tl, len - 2 - tl) + "\""; break; }
                            case 43: r.Data = "key tag " + (resp[d] << 8 | resp[d + 1]) + " " + Alg(resp[d + 2]) + " digest " + (resp[d + 3] == 2 ? "SHA-256" : resp[d + 3] == 4 ? "SHA-384" : resp[d + 3] == 1 ? "SHA-1" : "type " + resp[d + 3]) + " " + Hex(resp, d + 4, len - 4); break;
                            case 48: { int fl = resp[d] << 8 | resp[d + 1]; uint ac = 0; for (int i2 = 0; i2 < len; i2++) ac += (i2 & 1) != 0 ? resp[d + i2] : (uint)(resp[d + i2] << 8); ac += ac >> 16 & 0xFFFF;
                                    r.Data = ((fl & 1) != 0 ? "KSK (signs the keys)" : "ZSK (signs the records)") + " · " + Alg(resp[d + 3]) + " · key tag " + (ac & 0xFFFF) + " · " + (len - 4) + "-byte key"; break; }   /* key tag: RFC 4034 appendix B */
                            case 44: r.Data = (resp[d] == 1 ? "RSA" : resp[d] == 3 ? "ECDSA" : resp[d] == 4 ? "Ed25519" : "alg " + resp[d]) + " " + (resp[d + 1] == 2 ? "SHA-256" : resp[d + 1] == 1 ? "SHA-1" : "fp " + resp[d + 1]) + " " + Hex(resp, d + 2, len - 2); break;
                            case 52: r.Data = "usage " + resp[d] + (resp[d] == 3 ? " (this exact cert)" : resp[d] == 2 ? " (this CA)" : "") + " · selector " + (resp[d + 1] == 1 ? "public key" : "full cert") + " · " + (resp[d + 2] == 1 ? "SHA-256" : resp[d + 2] == 2 ? "SHA-512" : "exact") + " " + Hex(resp, d + 3, len - 3); break;
                            case 64: case 65: r.Data = Svcb(resp, d, len); break;
                            default: r.Data = len + " bytes"; break;
                        }
                        p = d + len; if (ty != 41) msg.Rrs.Add(r);
                    }
            }
            catch (IndexOutOfRangeException) { }
            catch (ArgumentException) { }
            msg.Lost = Math.Max(0, promised - read); return msg;
        }
        internal static string Name(byte[] b, ref int p)
        {
            var parts = new List<string>(); int jumps = 0, pos = p; bool jumped = false;
            while (pos < b.Length && jumps < 20)
            {
                int l = b[pos];
                if (l == 0) { pos++; break; }
                if ((l & 0xC0) == 0xC0) { if (pos + 1 >= b.Length) { pos = b.Length; break; } if (!jumped) p = pos + 2; pos = (l & 0x3F) << 8 | b[pos + 1]; jumped = true; jumps++; continue; }
                if (pos + 1 + l > b.Length) { parts.Add("(cut)"); pos = b.Length; break; }   /* a name cut short ends the name, never the whole answer */
                parts.Add(Encoding.ASCII.GetString(b, pos + 1, l)); pos += l + 1;
            }
            if (!jumped) p = pos;
            return string.Join(".", parts);
        }

        // ================================================================== HTTP / TLS inspector
        public static List<string[]> Http(string url) { return Http(url, ""); }
        // sni: the name to ask the server for (TLS SNI and the Host header) when it differs from the address - e.g. testing one
        // server of a pool by its IP, or a site before its DNS is switched over
        // 22 Dec: Stop took up to 5 s (a name lookup, a connection or a handshake under way can't be cut short): the check runs beside
        // this wait, Stop answers at once, and what was under way ends at its own limit without going on to the next step
        public static List<string[]> Http(string url, string sni, Run run)
        {
            if (run == null) return Http(url, sni);
            List<string[]> res = null; Exception err = null;
            var th = new Thread(() => { try { res = HttpRun(url, sni, run); } catch (Exception e) { err = e; } }) { IsBackground = true, Name = "web check" }; th.Start();
            while (!th.Join(100)) if (run.Stop) { if (th.Join(300)) break; return new List<string[]> { R(3, "Stopped", "before the site's answer was complete", "", "m") }; }
            if (err != null) throw new InvalidOperationException(err.Message, err);
            return res;
        }
        public static List<string[]> Http(string url, string sni) { return HttpRun(url, sni, new Run()); }
        static List<string[]> HttpRun(string url, string sni, Run run)
        {
            var rows = new List<string[]>(); url = OneSlash(url ?? ""); sni = (sni ?? "").Trim(); if (!(url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))) url = "https://" + url;
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || (u.Scheme != "https" && u.Scheme != "http")) { rows.Add(R(2, "Address", "not a web address", "", "u")); return rows; }
            if (sni != "" && Uri.CheckHostName(sni) != UriHostNameType.Dns) { rows.Add(R(2, "Name to ask for", "a host name - e.g. www.example.com", "", "u")); return rows; }
            if (sni != "") rows.Add(R(3, "Asking for", sni + " at " + u.Host, "The connection goes to " + u.Host + "; the name sent (TLS SNI and the Host header) is " + sni + ".", "u"));
            string first = u.Host;
            bool followed = false;
            for (int hop = 0; hop < 8 && !run.Stop; hop++)
            {
                followed = false;
                try
                {
                    var req = (HttpWebRequest)WebRequest.Create(u); req.AllowAutoRedirect = false; req.Method = "GET"; req.Timeout = 8000; req.UserAgent = "AdeeboMeter/" + Program.Version; req.Proxy = HttpSmall.Proxy();
                    if (sni != "" && u.Host == first) req.Host = sni + (u.IsDefaultPort ? "" : ":" + u.Port.ToString(CultureInfo.InvariantCulture));
                    if (!u.Host.Equals(first, StringComparison.OrdinalIgnoreCase))   /* hunters17: a redirect's name was checked by name; its address is checked too, when it connects (a *.nip.io name can point at the LAN) */
                    {
                        Uri via = null; try { via = req.Proxy != null ? req.Proxy.GetProxy(u) : null; } catch (Exception pe) { if (!(pe is WebException || pe is InvalidOperationException)) throw; }
                        string host = u.Host; if (via == null || via == u) req.ServicePoint.BindIPEndPointDelegate = (sp, remote, retry) => { if (remote != null && !SpeedTest.Reachable(remote.Address)) throw new WebException(host + " points to a private address - not followed"); return null; };
                    }
                    else { req.ServicePoint.BindIPEndPointDelegate = null; Resolve.GuardWeb(req); }
                    // asking by address for another name: the certificate is for the name, so only that mismatch is let through (the
                    // chain must still be trusted) - the TLS rows below check the certificate against the name you gave
                    if (sni != "" && u.Host == first) req.ServerCertificateValidationCallback = (o, c, ch, e) => (e & ~SslPolicyErrors.RemoteCertificateNameMismatch) == SslPolicyErrors.None;
                    var sw = Stopwatch.StartNew(); HttpWebResponse resp;
                    try { resp = (HttpWebResponse)req.GetResponse(); } catch (WebException we) { resp = we.Response as HttpWebResponse; if (resp == null) throw; }
                    using (resp)
                    {
                        int code = (int)resp.StatusCode; string loc = resp.Headers["Location"] ?? "";
                        rows.Add(R(code >= 500 ? 2 : code >= 400 ? 1 : 0, (hop == 0 ? "" : "then ") + code + " " + resp.StatusDescription, Reach.NoUser(u) + " · " + sw.ElapsedMilliseconds + " ms" + (loc != "" ? " → " + Reach.NoUser(loc) : ""), "", "m"));
                        if (code >= 300 && code < 400 && loc != "") { Uri n; if (Uri.TryCreate(u, loc, out n)) {
                            // security recheck SECN-2: each hop is checked - http(s) only, and a site can't bounce this PC to the router, the LAN,
                            // this PC or a cloud metadata address (only the host you typed may be one of those)
                            bool sameHost = n.Host.Equals(first, StringComparison.OrdinalIgnoreCase);
                            if ((n.Scheme != "https" && n.Scheme != "http") || n.UserInfo != "" || (!sameHost && !SpeedTest.SafeUrl(n.AbsoluteUri))) { rows.Add(R(1, "Not followed", "the redirect points at " + Reach.NoUser(n) + " - a local, private or non-web address, so it wasn't opened", "Redirects are only followed to public web addresses or the same host you typed.", "m")); break; }
                            u = n; followed = true; continue; } }
                        foreach (var h in new[] { "Server", "Alt-Svc", "Content-Type", "Cache-Control", "Via", "X-Cache", "CF-Ray" })
                            if (!string.IsNullOrEmpty(resp.Headers[h])) rows.Add(R(3, h, Draw.Trunc(resp.Headers[h], 120), h == "Alt-Svc" && resp.Headers[h].Contains("h3") ? "The site also offers HTTP/3 (QUIC over UDP 443) - browsers switch to it after the first visit." : "", "m"));
                        rows.AddRange(SecurityHeaders(resp.Headers, u.Scheme == "https"));
                        string shortBy = Short(resp, null, 262144, 6000); if (shortBy != "") rows.Insert(0, R(2, "Page", shortBy, Cut, "m"));   /* 22 Dec: a page is received when all of it arrived */
                        // every header, as the server sent it (cookies shortened - they're often long and never needed here)
                        rows.Add(R(3, "All headers", resp.Headers.Count + " from the final answer" + (resp.Headers.Count > 80 ? " (the first 80 shown)" : ""), "Cookie values are never shown or copied - they are often sign-in sessions; only their length is.", "m"));
                        foreach (string k in resp.Headers.AllKeys.Take(80)) { string v = resp.Headers[k] ?? ""; if (k.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase)) v = "(" + v.Length + " characters)"; rows.Add(new[] { "6", "", (k + ": ").PadRight(28) + Draw.Trunc(v, 300), "", "" }); }
                        break;
                    }
                }
                catch (Exception e) { rows.Add(R(2, "Request", Draw.Trunc(e.Message, 100), "", "m")); break; }
            }
            if (followed) rows.Add(R(1, "Stopped", "after 8 redirects - the chain goes on (a redirect loop?)", "", "m"));
            // a redirect's host gets the TLS rows only when every address it has is on the internet: the TLS check connects
            // straight to it, so a refused *.nip.io hop must not be reached that way either (any port the redirect names)
            bool moved = !u.Host.Equals(first, StringComparison.OrdinalIgnoreCase); if (moved) Resolve.GuardAdd(u.DnsSafeHost);   /* an assistant's check: the second lookup may not land at home either */
            if (!run.Stop && u.Scheme == "https" && (!moved || PublicOnly(u.DnsSafeHost))) rows.AddRange(Tls(u.Host, u.Port, u.Host == first && sni != "" ? sni : u.Host));
            return rows;
        }
        internal const string Cut = "The answer broke off: the server or something on the way closed the connection early. A browser shows a half page or an error.";
        // "" = as long as the server said it would be, or it can't be told (no length given, stopped at our own limit)
        internal static string Short(HttpWebResponse r, long? got, int max, int ms)
        {
            long said = r.ContentLength; int code = (int)r.StatusCode; bool pieces = said < 0 && got == null && (r.Headers["Transfer-Encoding"] ?? "").IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0; if ((said <= 0 && !pieces) || r.Method == "HEAD" || code == 204 || code == 304) return "";
            string broke = "";
            if (got == null)
            {
                long n = 0; var sw = Stopwatch.StartNew();
                try { using (var s = r.GetResponseStream()) { if (s.CanTimeout) s.ReadTimeout = ms; var b = new byte[16384]; int k; while ((k = s.Read(b, 0, b.Length)) > 0) { n += k; if (n >= max || sw.ElapsedMilliseconds > ms) return ""; } } }
                catch (Exception e) { if (!(e is System.IO.IOException || e is WebException)) throw; if (sw.ElapsedMilliseconds >= ms) return ""; broke = " (" + Draw.Trunc(e.Message, 50) + ")"; }
                if (pieces) return broke != "" ? "cut short: the page's end never arrived" : "";   /* sent in pieces: no length, but a last piece that says so */
                got = n;
            }
            return got.Value < said ? "cut short: " + got.Value.ToString("N0", CultureInfo.CurrentCulture) + " of " + said.ToString("N0", CultureInfo.CurrentCulture) + " bytes arrived" + broke : "";
        }
        internal static bool PublicOnly(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;   /* "" would give this PC's own addresses */
            IPAddress[] a; try { a = Resolve.Addresses(host); } catch (SocketException) { return false; } catch (ArgumentException) { return false; }
            return a.Length > 0 && a.All(SpeedTest.Reachable);
        }
        // the headers that make a site safer in a browser - present or missing, each in one plain line
        static readonly string[][] SecHdr = {
            new[] { "Strict-Transport-Security", "HSTS", "browsers only ever use HTTPS for this site - no downgrade to plain HTTP" },
            new[] { "Content-Security-Policy", "CSP", "limits which scripts may run - the main defence against injected scripts" },
            new[] { "X-Content-Type-Options", "nosniff", "the browser won't guess a file's type (stops some disguised scripts)" },
            new[] { "X-Frame-Options", "framing", "other sites can't show this one inside a frame (clickjacking)" },
            new[] { "Referrer-Policy", "referrer", "how much of the address is told to the next site you go to" },
            new[] { "Permissions-Policy", "permissions", "which browser features (camera, location...) the page may ask for" } };
        public static List<string[]> SecurityHeaders(WebHeaderCollection h, bool https)
        {
            var rows = new List<string[]>(); var missing = new List<string>();
            foreach (var s in SecHdr)
            {
                string v = h[s[0]];
                if (s[0] == "X-Frame-Options" && string.IsNullOrEmpty(v) && (h["Content-Security-Policy"] ?? "").Contains("frame-ancestors")) v = "via CSP frame-ancestors";
                if (string.IsNullOrEmpty(v)) { if (https || s[1] != "HSTS") missing.Add(s[1]); continue; }
                rows.Add(R(3, s[0], Draw.Trunc(v, 140), s[2] + ".", "m"));
            }
            if (missing.Count > 0) rows.Add(R(3, "Security headers missing", string.Join(", ", missing), "Not a fault in your network - these are the site's own choices. Pages for sign-in or payments usually send all of them.", "m"));
            return rows;
        }
        // revocation is checked only when you press it: Windows then asks the certificate authority's OCSP / CRL servers
        public static List<string[]> Revocation(string host, int port) { return Revocation(host, port, null); }
        public static List<string[]> Revocation(string host, int port, string sni)
        {
            if (Policy.NoOnline || !CertCfg.Revocation) return new List<string[]> { R(3, "Revocation", "not checked - revocation checks are off", "", "m") };
            sni = string.IsNullOrEmpty(sni) ? host : sni;   /* the name the inspector asked for - the same certificate the rows above described */
            var rows = new List<string[]>(); X509Certificate2 cert = null;
            try
            {
                using (var tc = Toolkit.Open(host, port, 5000))
                {
                    if (tc == null) { rows.Add(NoWay("Revocation", "couldn't connect to " + host, Proxied(host))); return rows; }
                    using (var ssl = new SslStream(tc.GetStream(), false, (s, c, ch, e) => { if (cert == null && c != null) cert = new X509Certificate2(c); return e == SslPolicyErrors.None; }))
                    { ssl.ReadTimeout = 5000; var hs = System.Threading.Tasks.Task.Factory.StartNew(() => ssl.AuthenticateAsClient(sni)); bool hd; try { hd = hs.Wait(8000); } catch (AggregateException) { hd = cert != null; } if (!hd) { tc.Close(); try { hs.Wait(1000); } catch (AggregateException) { } } if (!hd && cert == null) { rows.Add(R(2, "Revocation", "no TLS answer in 8 s", "", "m")); return rows; } }
                }
                if (cert == null) { rows.Add(R(2, "Revocation", "no certificate", "", "m")); return rows; }
                using (cert) using (var chain = new X509Chain())
                {
                    chain.ChainPolicy.RevocationMode = X509RevocationMode.Online; chain.ChainPolicy.RevocationFlag = X509RevocationFlag.EntireChain; chain.ChainPolicy.UrlRetrievalTimeout = TimeSpan.FromSeconds(10);
                    var sw = Stopwatch.StartNew(); chain.Build(cert);
                    var bad = chain.ChainStatus.Where(x => x.Status != X509ChainStatusFlags.NoError).ToList();
                    bool revoked = bad.Any(x => x.Status == X509ChainStatusFlags.Revoked), unknown = bad.Any(x => x.Status == X509ChainStatusFlags.RevocationStatusUnknown || x.Status == X509ChainStatusFlags.OfflineRevocation);
                    var other = bad.Where(x => x.Status != X509ChainStatusFlags.Revoked && x.Status != X509ChainStatusFlags.RevocationStatusUnknown && x.Status != X509ChainStatusFlags.OfflineRevocation).Select(x => x.Status.ToString()).Distinct().ToList();
                    if (other.Count > 0) rows.Add(R(1, "Chain problem", string.Join(", ", other), "The certificate chain fails for another reason, so revocation alone doesn't make it trustworthy.", "m"));
                    rows.Add(R(revoked ? 2 : unknown ? 1 : 0, "Revocation (OCSP / CRL)", revoked ? "REVOKED - the authority has withdrawn this certificate" : unknown ? "couldn't be checked - the authority's server didn't answer" : "not revoked · checked in " + sw.ElapsedMilliseconds + " ms", revoked ? "Don't trust this site. Browsers block it." : unknown ? "A firewall or proxy often blocks the CA's OCSP / CRL servers. Browsers then usually carry on anyway." : "", "m"));
                    foreach (var oid in new[] { "1.3.6.1.5.5.7.1.1", "2.5.29.31" })
                    {
                        var ext = cert.Extensions.Cast<X509Extension>().FirstOrDefault(x => x.Oid != null && x.Oid.Value == oid); if (ext == null) continue;
                        var urls = System.Text.RegularExpressions.Regex.Matches(ext.Format(false), @"https?://[^\s,)]+").Cast<System.Text.RegularExpressions.Match>().Select(mm => mm.Value).Distinct().Take(3).ToList();
                        if (urls.Count > 0) rows.Add(R(3, oid == "2.5.29.31" ? "CRL from" : "OCSP / issuer from", string.Join("  ", urls), "", "m"));
                    }
                }
            }
            catch (Exception e) { rows.Add(R(2, "Revocation", Draw.Trunc(e.Message, 100), "", "m")); }
            return rows;
        }
        // no connection past a proxy: on a network where only the proxy gets out a direct test fails on a site that opens fine (1 Jan 2027)
        internal static string[] NoWay(string what, string said, bool proxied) { return proxied ? R(3, what, "can't be tested here: this network sends web pages through a proxy, and a direct connection doesn't get out", "Your browser goes through the proxy, so the site can still open.", "m") : R(2, what, said, "", "m"); }
        static bool Proxied(string host) { return Monitor.ProxyFor("https://" + (host.IndexOf(':') >= 0 ? "[" + host + "]" : host) + "/"); }
        // a UDP test's loss. Nothing arrived is never "0% lost" (1 Jan 2027). reverse: the server sends and this PC counts (pkts, lost, jit); else the server's own figures
        internal static string[] UdpRow(bool reverse, double pkts, double lost, double jit, bool served, double sPk, double sErr, double sJit, double rate)
        {
            var ci = CultureInfo.CurrentCulture; string at = " at " + (rate / 1e6).ToString("0", ci) + " Mb/s";
            if (reverse ? pkts <= 0 : served && sPk <= 0) return R(2, "UDP loss / jitter", "nothing arrived" + at, "The test's own connection works, but not one UDP packet came through. A firewall or router on the way probably blocks UDP on this port.", "m");
            if (!reverse && !served) return R(3, "UDP loss / jitter", "not known - the server didn't say what arrived", "", "m");
            double total = reverse ? pkts + lost : sPk, pct = total > 0 ? 100 * (reverse ? lost : sErr) / total : 0;
            return R(pct > 2 ? 2 : pct > 0.5 ? 1 : 0, "UDP loss / jitter", pct.ToString("0.##", ci) + "% lost · jitter " + ((reverse ? jit : sJit) * 1000).ToString("0.0", ci) + " ms" + at, pct > 0.5 ? "Loss at this rate means the path can't carry it cleanly - lower the rate to find what it can (e.g. mode 'udp 20m')." : "Clean at this rate.", "m");
        }
        static List<string[]> Tls(string host, int port, string sni)
        {
            host = (host ?? "").Trim('[', ']'); sni = (sni ?? "").Trim('[', ']');
            var rows = new List<string[]>(); X509Certificate2 cert = null; SslPolicyErrors errs = SslPolicyErrors.None, trustBad = SslPolicyErrors.None; List<string[]> chainRows = null; List<X509Certificate2> sentAll = null; IPAddress at = null;
            foreach (var proto in new[] { Tuple.Create("TLS 1.3", (SslProtocols)12288), Tuple.Create("TLS 1.2", SslProtocols.Tls12) })
            {
                errs = SslPolicyErrors.None;   /* 21 Dec: each version's own answer - a TLS 1.2 not offered isn't "certificate not trusted" from the try before */
                // Windows 10 can't speak TLS 1.3 as a client: that's this PC, not the site
                if (proto.Item1 == "TLS 1.3" && !DestCheck.Tls13Client()) { rows.Add(R(3, "TLS 1.3", "this PC can't test it (Windows 10 has no TLS 1.3 client) - not a verdict on the site", "", "m")); continue; }
                try
                {
                    using (var tc = Toolkit.Open(host, port, 5000))
                    {
                        if (tc == null) { rows.Add(NoWay(proto.Item1, "couldn't connect", Proxied(host))); continue; }
                        at = ((IPEndPoint)tc.Client.RemoteEndPoint).Address;
                        using (var ssl = new SslStream(tc.GetStream(), false, (s, c, ch, e) => { if (cert == null && c != null) cert = new X509Certificate2(c); if (chainRows == null && ch != null) chainRows = Chain(ch); if (sentAll == null && ch != null) sentAll = ch.ChainPolicy.ExtraStore.Cast<X509Certificate2>().Select(x => new X509Certificate2(x.RawData)).ToList(); errs = e; return e == SslPolicyErrors.None; }))
                        { ssl.ReadTimeout = 5000; var hs = System.Threading.Tasks.Task.Factory.StartNew(() => ssl.AuthenticateAsClient(sni, null, proto.Item2, false)); bool hd; try { hd = hs.Wait(8000); } catch (AggregateException ae) { throw ae.InnerException ?? ae; } if (!hd) { tc.Close(); try { hs.Wait(1000); } catch (AggregateException) { } throw new TimeoutException("no TLS answer in 8 s"); } rows.Add(R(0, proto.Item1, "supported · " + ssl.CipherAlgorithm + " " + ssl.CipherStrength + "-bit", "", "m")); }
                    }
                }
                catch (Exception e) { if (errs != SslPolicyErrors.None) trustBad = errs; rows.Add(R(errs != SslPolicyErrors.None ? 2 : 3, proto.Item1, errs != SslPolicyErrors.None ? "certificate not trusted - " + Why(cert, sentAll, errs, sni) : "no handshake", "", "m")); }
            }
            if (cert == null && at != null) { var nf = TlsWhy.NoHandshake(at, port, sni, CertChain.ReadHello(at, port, sni, 0x0303), true); if (nf.Bad) rows.Add(R(2, "Why no handshake", nf.Say, nf.Do, "m")); }   /* 22 Dec: "see inner exception" was no answer */
            if (cert != null)
                using (cert)
                {
                    double days = (cert.NotAfter - DateTime.Now).TotalDays;
                    rows.Add(R(days < 0 || trustBad != SslPolicyErrors.None ? 2 : Limits.CertLv(cert.NotBefore, cert.NotAfter, DateTime.Now), "Certificate",   /* review 1.1.6 P3 #8: an untrusted certificate is red, whatever its date */ cert.GetNameInfo(X509NameType.SimpleName, false) + " · from " + cert.GetNameInfo(X509NameType.SimpleName, true) + " · expires " + cert.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + (days < 0 ? " (EXPIRED)" : " (" + CertChain.Until(cert.NotAfter - DateTime.Now) + ")"), trustBad != SslPolicyErrors.None ? "Windows doesn't trust it: " + Why(cert, sentAll, trustBad, sni) + ". " + TlsWhy.Read(cert, sentAll, trustBad, sni).Do : "", "m"));
                    var san = cert.Extensions.Cast<X509Extension>().FirstOrDefault(x => x.Oid != null && x.Oid.Value == "2.5.29.17");
                    if (san != null) rows.Add(R(3, "Names it covers", Draw.Trunc(san.Format(false).Replace("DNS Name=", ""), 200), "", "m"));
                    string ins = ""; try { ins = Inspection.InspectedBy(cert, sentAll ?? new List<X509Certificate2>()); } catch (Exception e) { Program.Log("inspect: " + e.Message); }
                    if (ins != "") rows.Add(R(1, "Inspected on the way", "re-signed by " + ins, "A company proxy (or something in the middle) decrypts and re-encrypts this connection.", "i"));
                    if (cert.NotBefore > DateTime.Now) rows.Add(R(2, "Not valid yet", "valid from " + cert.NotBefore.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy HH:mm"), CultureInfo.CurrentCulture), "Either the site's new certificate went live early, or this PC's clock is behind.", "m"));
                    if (chainRows != null) rows.AddRange(chainRows);
                    if (Policy.NoOnline || !CertCfg.Revocation) rows.Add(R(3, "Revocation", Policy.NoOnline ? "not checked - your IT team has switched online lookups off" : "not checked - certificate revocation checks are off (Settings › Privacy & online lookups)", "Asking the certificate authority is the one part that would contact a server other than the site.", "m"));
                    else rows.Add(new[] { "3", "Revocation", "not checked - press to ask the authority (OCSP / CRL)", "This is the only part that contacts a server other than the site: the certificate authority's own.", "m", "revoke:" + host + ":" + port.ToString(CultureInfo.InvariantCulture) + "|" + sni });
                }
            return rows;
        }
        /* the one reader's words (TlsWhy), or Windows' own when it finds nothing to add */
        static string Why(X509Certificate2 c, List<X509Certificate2> sent, SslPolicyErrors e, string host) { var f = TlsWhy.Read(c, sent, e, host); return f.Bad ? f.Say : e.ToString(); }
        // the whole chain, leaf to root: who, valid from-to, key and signature
        static List<string[]> Chain(X509Chain ch)
        {
            var rows = new List<string[]>(); int i = 0;
            foreach (var el in ch.ChainElements)
            {
                var c = el.Certificate; if (c == null) break;
                if (i > 6) { rows.Add(R(3, "Chain", "+" + (ch.ChainElements.Count - i) + " more certificates not shown", "", "m")); break; }
                string key = c.PublicKey.Oid.FriendlyName ?? c.PublicKey.Oid.Value; int bits = 0;
                try { if (c.PublicKey.Oid.Value == "1.2.840.113549.1.1.1") using (var rsa = c.GetRSAPublicKey()) bits = rsa.KeySize; else if (c.PublicKey.Oid.Value == "1.2.840.10045.2.1") { int kl = c.PublicKey.EncodedKeyValue.RawData.Length; bits = kl >= 133 ? 521 : kl >= 97 ? 384 : kl >= 65 ? 256 : 0; } } catch (CryptographicException) { }
                string name = i == 0 ? "Chain: the site" : i == ch.ChainElements.Count - 1 ? "Chain: root" : "Chain: issuer " + i;
                rows.Add(R(3, name, c.GetNameInfo(X509NameType.SimpleName, false) + " · " + c.NotBefore.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture) + " to " + c.NotAfter.ToString(AdeeboMeter.Draw.Loc("d MMM yyyy"), CultureInfo.CurrentCulture),
                    (key == "RSA" || key == "ECC" || key == "1.2.840.10045.2.1" ? (key == "1.2.840.10045.2.1" ? "ECC" : key) : key) + (bits > 0 ? " " + bits + "-bit" : "") + " key · signed with " + (c.SignatureAlgorithm.FriendlyName ?? c.SignatureAlgorithm.Value) + (el.ChainElementStatus.Length > 0 ? " · " + string.Join(", ", el.ChainElementStatus.Select(z => z.Status.ToString())) : ""), "m"));
                i++;
            }
            return rows;
        }

        // ================================================================== nearest cloud
        static readonly string[][] Clouds = {
            new[] { "Microsoft 365 (Outlook)", "outlook.office365.com" }, new[] { "Teams", "teams.microsoft.com" }, new[] { "Microsoft sign-in", "login.microsoftonline.com" },
            new[] { "Google", "www.google.com" }, new[] { "Cloudflare", "1.1.1.1" }, new[] { "AWS Canada (Montreal)", "ec2.ca-central-1.amazonaws.com" },
            new[] { "AWS US East (Virginia)", "ec2.us-east-1.amazonaws.com" }, new[] { "AWS US West (Oregon)", "ec2.us-west-2.amazonaws.com" }, new[] { "AWS Europe (Ireland)", "ec2.eu-west-1.amazonaws.com" } };
        // which are far, past what this line itself takes: on a satellite or mobile line everything takes long, and that isn't a detour (1 Jan 2027)
        internal static void Far(List<string[]> rows, List<double> times)
        {
            var ok = times.Where(t => !double.IsNaN(t)).ToList(); if (ok.Count == 0) return; double near = ok.Min(); var ci = CultureInfo.CurrentCulture;
            for (int i = 0; i < rows.Count && i < times.Count; i++) if (times[i] > 100 && times[i] - near > 50) rows[i][0] = "1";
            var m365 = times.Take(3).Where(t => !double.IsNaN(t)).ToList(); double avg = m365.Count == 0 ? double.NaN : m365.Average();
            if (near > 100) rows.Insert(0, R(1, "This line", "at least " + near.ToString("0", ci) + " ms to every one of them", "The delay is in the line itself (satellite, mobile, a busy line or a VPN), not in how far the services are.", "i"));
            if (avg > 60 && avg - near > 45) rows.Insert(0, R(1, "Microsoft 365", "far away (" + avg.ToString("0", ci) + " ms, the nearest service here takes " + near.ToString("0", ci) + " ms)", "Microsoft's front doors are usually within 10-30 ms in a city. Far can mean your traffic leaves elsewhere, for example through a VPN or a company proxy in another city. Outlook and Teams feel it.", "i"));
        }
        public static List<string[]> Nearest(Run run)
        {
            var rows = new List<string[]>(); var times = new List<double>();
            // 19 Dec (H3-17): every name looked up at once, 6 s for all of them - not 5 s each, one after another, on a dead DNS
            var look = Clouds.Select(c => System.Threading.Tasks.Task.Factory.StartNew(() => { try { return Resolve.Addresses(c[1]).FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork); } catch (Exception e) { if (e is OutOfMemoryException) throw; return null; } })).ToArray();
            try { System.Threading.Tasks.Task.WaitAll(look, 6000); } catch (AggregateException) { }
            int ci = 0;
            foreach (var c in Clouds)
            {
                var lk = look[ci++];
                if (run.Stop) break; run.Status = string.Format(L.T("Timing {0}..."), c[0]);
                double best = double.NaN; IPAddress a = lk.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? lk.Result : null;
                if (a != null) for (int i = 0; i < 3; i++) { double t = PathTools.Connect(a, 443, 3000); if (!double.IsNaN(t) && (double.IsNaN(best) || t < best)) best = t; }
                times.Add(best); rows.Add(double.IsNaN(best) ? NoWay(c[0], a == null ? "its address wasn't found" : "couldn't connect", Proxied(c[1])) : R(0, c[0], best.ToString("0", CultureInfo.CurrentCulture) + " ms (" + a + ")", "", "m"));
            }
            Far(rows, times);
            return rows;
        }

        // ================================================================== ping sweep (your own subnet, up to 254 addresses)
        public static List<string[]> Sweep(Monitor m, string confirm, Run run)
        {
            var rows = new List<string[]>(); NetworkInterface nic; lock (m.L) nic = m.Primary;
            bool company = Lab.Company(m);
            if (company && !string.Equals((confirm ?? "").Trim(), "yes", StringComparison.OrdinalIgnoreCase))
            { rows.Add(R(1, "Company network?", "this PC is on a company domain or VPN", "Sweeping a company network can trip the security team's alarms. Tick \"This is my own network, or I'm allowed to scan it\" above and press Run if you're sure (home networks are fine).", "i")); return rows; }
            if (nic == null) { rows.Add(R(2, "Network", "no active adapter", "", "u")); return rows; }
            Devices.QuietUntil = DateTime.UtcNow.AddMinutes(10);   /* the sweep fills the ARP table - those devices were already there, they didn't just join */
            var u = nic.GetIPProperties().UnicastAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && x.IPv4Mask != null);
            if (u == null) { rows.Add(R(2, "Network", "no IPv4 address", "", "u")); return rows; }
            var ip = u.Address.GetAddressBytes(); var mask = u.IPv4Mask.GetAddressBytes();
            var targets = new List<IPAddress>();
            bool wide = mask[2] != 255;   /* bigger than a /24: sweep only my own /24 */
            for (int i = 1; i < 255; i++)
            {
                var b = new[] { ip[0], ip[1], ip[2], (byte)i };
                if (!wide) { bool inNet = true; for (int j = 0; j < 4; j++) if ((b[j] & mask[j]) != (ip[j] & mask[j])) inNet = false; if (!inNet) continue; }
                targets.Add(new IPAddress(b));
            }
            var up = new List<Tuple<IPAddress, long>>(); int done = 0;
            // 16 threads of its own, never the shared thread pool (which also runs AdeeboMeter's own timers)
            int next = -1; var workers = new List<Thread>();
            for (int w = 0; w < 16; w++)
            {
                var th = new Thread(() =>
                {
                    for (int i = Interlocked.Increment(ref next); i < targets.Count && !run.Stop; i = Interlocked.Increment(ref next))
                    { var r = Icmp.Echo(targets[i], 32, 64, false, 500, false); if (r.Status == Icmp.Ok) lock (up) up.Add(Tuple.Create(targets[i], r.Rtt)); int d = Interlocked.Increment(ref done); run.Status = string.Format(L.T("{0} / {1} addresses"), d, targets.Count); }
                }) { IsBackground = true, Name = "AdeeboMeter sweep" };
                workers.Add(th); th.Start();
            }
            var allBy = DateTime.UtcNow.AddSeconds(90); foreach (var th in workers) th.Join(Math.Max(0, (int)(allBy - DateTime.UtcNow).TotalMilliseconds));   /* one deadline for the whole sweep */
            var arp = new Dictionary<string, string>(); try { foreach (var a in Arp.Table()) arp[a.Ip] = a.Mac; } catch (Exception e) { Program.Log("sweep arp: " + e.Message); }
            List<Tuple<IPAddress, long>> found; lock (up) found = up.ToList(); int asked = Math.Min(targets.Count, Volatile.Read(ref done));   /* a copy: past the deadline a late thread can still add one */
            foreach (var x in found.OrderBy(x => BitConverter.ToUInt32(x.Item1.GetAddressBytes().Reverse().ToArray(), 0)))
            {
                string mac; arp.TryGetValue(x.Item1.ToString(), out mac); bool me = x.Item1.ToString() == u.Address.ToString();
                if (mac == null && me) mac = OwnMac(u.Address);   /* the PC isn't in its own ARP table: its adapter's address (release check: the row was blank) */
                rows.Add(R(3, x.Item1.ToString(), ((mac != null ? mac + "  " + Vendor(mac) : "") + (me ? "  (this PC)" : "")).Trim() + " · " + x.Item2 + " ms", "", "m"));
            }
            rows.Insert(0, R(asked < targets.Count ? 1 : 0, "Answered", found.Count + " of " + (asked < targets.Count ? "the " + asked + " asked - stopped before all " + targets.Count : targets.Count.ToString(CultureInfo.CurrentCulture)) + (wide ? " (your /24 only - the network is bigger)" : ""), "Devices that ignore ping (many phones, printers in sleep) don't show - the ARP table on Your Wi-Fi may know more.", "m"));
            return rows;
        }
        static readonly Dictionary<string, string> Oui = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "00:1A:11", "Google" }, { "F4:F5:D8", "Google" }, { "3C:5A:B4", "Google" }, { "00:17:88", "Philips Hue" }, { "B8:27:EB", "Raspberry Pi" }, { "DC:A6:32", "Raspberry Pi" }, { "E4:5F:01", "Raspberry Pi" },
            { "00:0C:29", "VMware" }, { "00:50:56", "VMware" }, { "08:00:27", "VirtualBox" }, { "00:15:5D", "Hyper-V" }, { "3C:84:6A", "TP-Link" }, { "50:C7:BF", "TP-Link" }, { "F4:EC:38", "TP-Link" },
            { "00:1B:63", "Apple" }, { "F0:18:98", "Apple" }, { "AC:BC:32", "Apple" }, { "A4:83:E7", "Apple" }, { "FC:FB:FB", "Cisco" }, { "00:1E:BD", "Cisco" }, { "00:24:D4", "Free / Freebox" },
            { "44:65:0D", "Amazon" }, { "F0:27:2D", "Amazon" }, { "68:54:FD", "Amazon" }, { "B0:BE:76", "TP-Link" }, { "00:11:32", "Synology" }, { "00:90:A9", "Western Digital" }, { "00:1D:73", "Buffalo" },
            { "30:B5:C2", "TP-Link" }, { "C8:3A:35", "Tenda" }, { "00:14:BF", "Linksys" }, { "C0:56:27", "Belkin" }, { "00:26:F2", "Netgear" }, { "A0:63:91", "Netgear" }, { "E8:FC:AF", "Netgear" },
            { "00:1F:3B", "Intel" }, { "3C:A9:F4", "Intel" }, { "A4:4E:31", "Intel" }, { "00:23:24", "Lenovo" }, { "54:EE:75", "Wistron / laptop" }, { "D4:BE:D9", "Dell" }, { "F8:BC:12", "Dell" },
            { "00:21:5A", "HP" }, { "3C:D9:2B", "HP" }, { "00:80:77", "Brother" }, { "00:00:48", "Epson" }, { "5C:AA:FD", "Sonos" }, { "00:0E:58", "Sonos" }, { "D0:52:A8", "SmartThings" },
            { "18:B4:30", "Nest" }, { "64:16:66", "Nest" }, { "B4:7C:9C", "Amazon" }, { "8C:85:90", "Apple" }, { "28:6C:07", "Xiaomi" }, { "7C:49:EB", "Xiaomi" }, { "00:E0:4C", "Realtek" },
            { "E8:6F:38", "Hitron (Rogers modem)" }, { "00:FC:8D", "Hitron" }, { "CC:03:FA", "Technicolor" }, { "10:56:11", "Arris" }, { "00:1D:D0", "Arris" }, { "BC:30:7D", "Wistron" } };
        static string OwnMac(System.Net.IPAddress a)
        {
            try
            {
                foreach (var n in AdeeboMeter.Nics.All())
                    if (n.GetIPProperties().UnicastAddresses.Any(z => z.Address.Equals(a)))
                    { var b = n.GetPhysicalAddress().GetAddressBytes(); if (b.Length == 6) return string.Join(":", b.Select(z => z.ToString("x2", CultureInfo.InvariantCulture))); }
            }
            catch (Exception e) { Program.Log("own mac: " + e.Message); }
            return null;
        }
        public static string Vendor(string mac)
        {
            if (string.IsNullOrEmpty(mac) || mac.Length < 8) return ""; string p = mac.Substring(0, 8).Replace('-', ':').ToUpperInvariant();
            int first = Convert.ToInt32(p.Substring(0, 2), 16); if ((first & 2) != 0) return "(random address - a phone or laptop hiding its identity)";
            string v; return Oui.TryGetValue(p, out v) ? "(" + v + ")" : "";
        }

        // ================================================================== Wake-on-LAN
        public static List<string[]> Wake(string macIn) { return Wake(macIn, ""); }
        public static List<string[]> Wake(string macIn, string secureOn)
        {
            if (Policy.NoLab) return LabOff();   /* traffic_lab = off covers the whole Traffic Lab section, these too */
            var rows = new List<string[]>(); string hex = new string((macIn ?? "").Where(Uri.IsHexDigit).ToArray());
            if (hex.Length != 12) { rows.Add(R(2, "Hardware address", "type the PC's MAC, e.g. 3C:84:6A:12:34:56", "Your Wi-Fi > devices on your network lists the ones your PC has seen.", "u")); return rows; }
            var mac = Enumerable.Range(0, 6).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
            string pw = new string((secureOn ?? "").Where(Uri.IsHexDigit).ToArray());
            if ((secureOn ?? "").Trim() != "" && pw.Length != 12) { rows.Add(R(2, "SecureOn password", "6 bytes written like a MAC, e.g. 01:23:45:67:89:AB", "Set in the PC's BIOS or network card; most PCs don't use one - leave it empty.", "u")); return rows; }
            var pkt = new byte[pw.Length == 12 ? 108 : 102]; for (int i = 0; i < 6; i++) pkt[i] = 0xFF; for (int i = 1; i <= 16; i++) Array.Copy(mac, 0, pkt, i * 6, 6);
            if (pw.Length == 12) for (int i = 0; i < 6; i++) pkt[102 + i] = Convert.ToByte(pw.Substring(i * 2, 2), 16);
            using (var u = new UdpClient()) { u.EnableBroadcast = true; u.Send(pkt, pkt.Length, new IPEndPoint(IPAddress.Broadcast, 9)); u.Send(pkt, pkt.Length, new IPEndPoint(IPAddress.Broadcast, 7)); }
            rows.Add(R(3, "Sent (no reply is possible)", "magic packet for " + string.Join(":", mac.Select(b => b.ToString("X2", CultureInfo.InvariantCulture))) + " to your network" + (pw.Length == 12 ? " (with SecureOn password)" : ""), "It only wakes PCs whose network card and BIOS allow Wake-on-LAN, on the same network (not over the internet or most VPNs).", "m"));
            return rows;
        }

        // ================================================================== subnet calculator
        public static List<string[]> Subnet(string input, string inside) { return Subnet(input, inside, "", null); }
        public static List<string[]> Subnet(string input, string inside, string gateway, Monitor m)
        {
            var rows = new List<string[]>(); string s = (input ?? "").Trim(); int prefix = -1; string g0 = (gateway ?? "").Trim();
            if (s != "" && s.IndexOfAny(new[] { '/', ' ' }) < 0 && Regex.IsMatch(g0, @"^255(\.\d{1,3}){3}$")) { s += " " + g0; gateway = ""; }   /* 26 Dec: "10.1.2.3 255.255.240.0" typed in the Terminal: the mask, not a gateway */
            if (s == "" && m != null)
            {   /* empty = this PC's own address, mask and gateway - read from the adapter, nothing sent */
                NetworkInterface nic; string gwNow; lock (m.L) { nic = m.Primary; gwNow = m.Gateway; }
                UnicastIPAddressInformation u = null; try { if (nic != null) u = nic.GetIPProperties().UnicastAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && x.IPv4Mask != null); } catch (NetworkInformationException) { }
                if (u == null) { rows.Add(R(2, "This PC", "no IPv4 address on the active adapter - type one, e.g. 10.1.2.3/22", "", "u")); return rows; }
                s = u.Address + "/" + MaskBits(u.IPv4Mask.GetAddressBytes());
                if (string.IsNullOrWhiteSpace(gateway) && gwNow != "") gateway = gwNow;
                rows.Add(R(3, "This PC", s + (gwNow != "" ? "  ·  gateway " + gwNow : "  ·  no gateway"), "Read from the active adapter.", "i"));
            }
            string ipPart = s;
            int slash = s.IndexOf('/'); var sp = s.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            // a prefix or mask that's there but wrong is an error - only "no prefix at all" means one host
            string bad = null;
            if (slash > 0) { ipPart = s.Substring(0, slash); if (!int.TryParse(s.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out prefix)) bad = "\"/" + s.Substring(slash + 1) + "\" isn't a prefix length"; }
            else if (sp.Length == 2)
            {
                ipPart = sp[0]; IPAddress mk;
                if (!IPAddress.TryParse(sp[1], out mk)) bad = "\"" + sp[1] + "\" isn't a mask";
                else { prefix = MaskBits(mk.GetAddressBytes()); var mb = mk.GetAddressBytes(); var want = new byte[mb.Length]; for (int i = 0; i < Math.Max(0, prefix); i++) want[i / 8] |= (byte)(0x80 >> (i % 8)); if (prefix < 0 || !mb.SequenceEqual(want)) bad = sp[1] + " isn't a contiguous mask"; }
            }
            else if (sp.Length > 2) bad = "too many parts - one address and a prefix or mask";
            if (bad == null && Icmp.OddV4(ipPart)) bad = "write the address as four plain numbers, no leading zeros (Windows reads 010 as 8)";
            IPAddress ip; if (bad != null || !IPAddress.TryParse(ipPart, out ip) || (ip.AddressFamily == AddressFamily.InterNetwork && ipPart.Count(ch => ch == '.') != 3)) { rows.Add(R(2, "Input", (bad != null ? bad + " - " : "") + "type e.g. 10.1.2.3/22, 10.1.2.3 255.255.252.0 or 2001:db8::1/64", "", "u")); return rows; }
            int bits = ip.AddressFamily == AddressFamily.InterNetwork ? 32 : 128; if (prefix < 0) prefix = bits;
            if (sp.Length == 2 && slash < 0 && IPAddress.Parse(sp[1]).AddressFamily != ip.AddressFamily) { rows.Add(R(2, "Mask", "an IPv" + (bits == 32 ? "6" : "4") + " mask on an IPv" + (bits == 32 ? "4" : "6") + " address", "", "u")); return rows; } if (prefix > bits) { rows.Add(R(2, "Prefix", "/" + prefix + " is too long", "", "u")); return rows; }
            var b = ip.GetAddressBytes(); var mask = new byte[b.Length]; for (int i = 0; i < prefix; i++) mask[i / 8] |= (byte)(0x80 >> (i % 8));
            var net = b.Select((x, i) => (byte)(x & mask[i])).ToArray(); var bc = b.Select((x, i) => (byte)(x | ~mask[i])).ToArray();
            long count = bits == 32 ? 1L << (32 - prefix) : 0;
            rows.Add(R(3, "Network", new IPAddress(net) + "/" + prefix, "", "i"));
            if (bits == 32)
            {
                rows.Add(R(3, "Mask / wildcard", new IPAddress(mask) + "  /  " + new IPAddress(mask.Select(x => (byte)~x).ToArray()), "", "i"));
                if (prefix <= 30) { var f = (byte[])net.Clone(); f[3]++; var l = (byte[])bc.Clone(); l[3]--; rows.Add(R(3, "Usable hosts", new IPAddress(f) + " - " + new IPAddress(l) + "  (" + (count - 2) + ")", "", "i")); rows.Add(R(3, "Broadcast", new IPAddress(bc).ToString(), "", "i")); }
                else rows.Add(R(3, "Addresses", count + (prefix == 31 ? " (point-to-point link, RFC 3021)" : " (one host)"), "", "i"));
                rows.Add(R(3, "In binary", string.Join(".", b.Select(x => Convert.ToString(x, 2).PadLeft(8, '0'))), "", "i"));
            }
            else
            {
                rows.Add(R(3, "Expanded", string.Join(":", Enumerable.Range(0, 8).Select(i => (b[i * 2] << 8 | b[i * 2 + 1]).ToString("x4", CultureInfo.InvariantCulture))), "", "i"));
                rows.Add(R(3, "Compressed", ip.ToString(), "", "i"));
                rows.Add(R(3, "Addresses in it", prefix >= 64 && prefix <= 64 ? "2^64 (a standard LAN)" : "2^" + (bits - prefix), "", "i"));
            }
            // AM-CG-302: an "inside?" value that isn't an address, or is from the other family, gets an answer - never silence
            IPAddress q;
            if (!string.IsNullOrWhiteSpace(inside))
            {
                if (Icmp.OddV4(inside.Trim())) rows.Add(R(1, "Inside?", "\"" + inside.Trim() + "\" - write it as four plain numbers, no leading zeros (Windows reads 010 as 8)", "", "u"));   /* FRESH-039: the same rule as the address */
                else if (!IPAddress.TryParse(inside.Trim(), out q)) rows.Add(R(1, "Inside?", "\"" + inside.Trim() + "\" isn't an IP address - type one like " + (ip.AddressFamily == AddressFamily.InterNetwork ? "10.1.2.50" : "2001:db8::50"), "", "u"));
                else if (q.AddressFamily != ip.AddressFamily) rows.Add(R(1, q + " inside?", "can't be - it's IPv" + (q.AddressFamily == AddressFamily.InterNetwork ? "4" : "6") + " and this network is IPv" + (ip.AddressFamily == AddressFamily.InterNetwork ? "4" : "6"), "", "i"));
                else { var qb = q.GetAddressBytes(); bool inNet = qb.Select((x, i) => (byte)(x & mask[i])).SequenceEqual(net); rows.Add(R(inNet ? 0 : 1, q + " inside?", inNet ? "yes" : "no", "", "i")); }
            }
            var gwRows = GatewayRows(ip, prefix, net, bc, gateway);
            int at = rows.FindIndex(r => r[1] == "Network") + 1; rows.InsertRange(at, gwRows);
            return rows;
        }
        // the gateway against the host's subnet: the checks that decide whether anything leaves it
        static List<string[]> GatewayRows(IPAddress ip, int prefix, byte[] net, byte[] bc, string gateway)
        {
            var rows = new List<string[]>(); string g = (gateway ?? "").Trim(); bool v4 = ip.AddressFamily == AddressFamily.InterNetwork; int bits = v4 ? 32 : 128;
            var hb = ip.GetAddressBytes(); var mask = new byte[hb.Length]; for (int i = 0; i < prefix; i++) mask[i / 8] |= (byte)(0x80 >> (i % 8));
            if (g == "")
            {
                if (v4 && prefix <= 30) { var f = (byte[])net.Clone(); f[3]++; var l = (byte[])bc.Clone(); l[3]--; rows.Add(R(3, "Gateway", "none given - the usual choice is " + new IPAddress(f) + " (first) or " + new IPAddress(l) + " (last)", "", "i")); }
                return rows;
            }
            int gp = -1; string gPart = g; var gs = g.Split((char[])null, StringSplitOptions.RemoveEmptyEntries); int gsl = g.IndexOf('/');
            if (gsl > 0) { gPart = g.Substring(0, gsl); if (!int.TryParse(g.Substring(gsl + 1), NumberStyles.None, CultureInfo.InvariantCulture, out gp)) gp = -2; }
            else if (gs.Length == 2) { gPart = gs[0]; IPAddress gm; if (IPAddress.TryParse(gs[1], out gm) && gm.AddressFamily == ip.AddressFamily) { gp = MaskBits(gm.GetAddressBytes()); var mb = gm.GetAddressBytes(); var want = new byte[mb.Length]; for (int i = 0; i < gp; i++) want[i / 8] |= (byte)(0x80 >> (i % 8)); if (!mb.SequenceEqual(want)) gp = -2; } else gp = -2; }
            IPAddress gw; int zone = gPart.IndexOf('%'); string zs = zone > 0 ? gPart.Substring(zone) : ""; if (zone > 0) gPart = gPart.Substring(0, zone);   /* FRESH-060: fe80::1%Office keeps its %Office */
            if (!IPAddress.TryParse(gPart, out gw) || (gw.AddressFamily == AddressFamily.InterNetwork && gPart.Count(ch => ch == '.') != 3) || gp == -2 || gp > bits)
            { rows.Add(R(2, "Gateway", "\"" + g + "\" isn't an address (with an optional /prefix or mask)", "", "u")); return rows; }
            if (gw.AddressFamily != ip.AddressFamily) { rows.Add(R(2, "Gateway", "an IPv" + (v4 ? "6" : "4") + " gateway for an IPv" + (v4 ? "4" : "6") + " address - each family needs its own", "", "u")); return rows; }
            var gb = gw.GetAddressBytes(); bool inNet = gb.Select((x, i) => (byte)(x & mask[i])).SequenceEqual(net);
            if (v4 ? gb[0] >= 224 : gb[0] == 0xff) { rows.Add(R(2, "Gateway", "Will not work: " + gw + " is a " + (v4 && gb[0] >= 240 ? "reserved or broadcast" : "multicast") + " address - a gateway has to be one router's own address", "", "i")); return rows; }   /* FRESH-062 */
            if (v4 && prefix <= 30 && (hb.SequenceEqual(net) || hb.SequenceEqual(bc))) { rows.Add(R(2, "Address", ip + " is the " + (hb.SequenceEqual(net) ? "network" : "broadcast") + " address of " + new IPAddress(net) + "/" + prefix + " - a host can't use it; give it one from the usable range first", "", "i")); return rows; }   /* FRESH-063 */
            if (gw.Equals(ip)) { rows.Add(R(2, "Gateway", "Will not work: the gateway is this host's own address - it would send to itself. Use the router's address.", "", "i")); return rows; }
            if (!v4)
            {
                if (gw.IsIPv6LinkLocal) rows.Add(R(0, "Gateway", gw + zs + " - link-local, the normal IPv6 way (learned from router adverts, always on-link)", "", "i"));
                else if (!inNet) rows.Add(R(1, "Gateway", gw + " is outside " + new IPAddress(net) + "/" + prefix + " - it only works if a route says it's on-link; routers usually give a link-local (fe80::) gateway", "", "i"));
                else if (gp >= 0 && gp != prefix) rows.Add(R(1, "Gateway", gw + " is inside the prefix, but it was written as /" + gp + " and the host's prefix is /" + prefix + " - a gateway is just an address; check which prefix is really on this link", "", "i"));   /* FRESH-059 */
                else rows.Add(R(0, "Gateway", gw + " is inside the prefix", "", "i"));
                return rows;
            }
            string netTxt = new IPAddress(net) + "/" + prefix;
            if (prefix == 32) { rows.Add(R(1, "Gateway", "a /32 has no neighbours: " + gw + " is reachable only with an on-link route (Windows adds one for a /32 point-to-point link; most hosts don't)", "", "i")); return rows; }
            if (!inNet)
            {
                int common = 0; for (int i = 0; i < 32; i++) { int bt = 0x80 >> (i % 8); if ((hb[i / 8] & bt) != (gb[i / 8] & bt)) break; common++; }
                string fix;
                if (gp >= 0 && gp < prefix) { var gm2 = new byte[4]; for (int i = 0; i < gp; i++) gm2[i / 8] |= (byte)(0x80 >> (i % 8)); var gnet = gb.Select((x, i) => (byte)(x & gm2[i])).ToArray(); bool holds = hb.Select((x, i) => (byte)(x & gm2[i])).SequenceEqual(gnet); fix = holds ? "Use /" + gp + " (" + new IPAddress(gm2) + ") - the gateway's network " + new IPAddress(gnet) + "/" + gp + " holds " + ip + " too." : "The gateway's own network " + new IPAddress(gnet) + "/" + gp + " doesn't hold " + ip + " either - one of the two addresses is wrong."; }
                else { var cm = new byte[4]; for (int i = 0; i < common; i++) cm[i / 8] |= (byte)(0x80 >> (i % 8)); fix = common >= 1 ? "The smallest subnet holding both is /" + common + " (" + new IPAddress(cm) + ") - if that's the real network, use that mask; otherwise the gateway address is wrong." : "No sensible subnet holds both - the gateway address is wrong."; }
                rows.Add(R(2, "Gateway", "Won't work as a normal gateway: " + gw + " is outside " + netTxt + ". A host only ARPs for a gateway inside its own subnet, so unless someone adds an on-link route for it, nothing leaves this subnet - no ping beyond it, no internet. " + fix, "", "i"));
                return rows;
            }
            if (prefix <= 30 && gb.SequenceEqual(net)) { rows.Add(R(2, "Gateway", "Will not work: " + gw + " is the network address of " + netTxt + ", not a host", "", "i")); return rows; }
            if (prefix <= 30 && gb.SequenceEqual(bc)) { rows.Add(R(2, "Gateway", "Will not work: " + gw + " is the broadcast address of " + netTxt + ", not a host", "", "i")); return rows; }
            if (gp >= 0 && gp != prefix) { rows.Add(R(1, "Gateway", gw + " is inside, but its mask is /" + gp + " and the host's is /" + prefix + ". These two reach each other; the trouble is the addresses only one of them counts as local - one side ARPs for those, the other sends them to a router, so that traffic can work one way only. Use the same mask on both.", "", "i")); return rows; }
            if (prefix == 31) { rows.Add(R(0, "Gateway", gw + " - the other end of the /31 point-to-point link", "", "i")); return rows; }
            var first = (byte[])net.Clone(); first[3]++; var last = (byte[])bc.Clone(); last[3]--;
            if (gb.SequenceEqual(first) || gb.SequenceEqual(last)) rows.Add(R(0, "Gateway", gw + " is inside " + netTxt + " (the " + (gb.SequenceEqual(first) ? "first" : "last") + " usable address - the usual choice)", "", "i"));
            else rows.Add(R(0, "Gateway", gw + " is inside " + netTxt + " - fine; not the first or last usable address, which is the usual choice", "", "i"));
            return rows;
        }
        static int MaskBits(byte[] m) { int n = 0; foreach (var x in m) for (int i = 7; i >= 0; i--) if ((x >> i & 1) == 1) n++; else return n; return n; }

        // ================================================================== the return path, as far as one PC can know it
        public static List<string[]> ReturnPath(string target, Run run)
        {
            var rows = new List<string[]>(); var a = Icmp.Resolve4(target);
            if (a == null) { rows.Add(R(2, "Target", Icmp.Why(target, "couldn't find " + target + " (IPv4)"), "", "u")); return rows; }
            run.Status = string.Format(L.T("Tracing to {0}..."), a);
            var hops = PathTools.Trace(a, 30, () => run.Stop);
            foreach (var h in hops)
            {
                int back = PathTools.BackHops(h.ReplyTtl);
                string note = h.Ip == "" ? "no answer" : h.Ip + " · out " + h.N + " hops, back ~" + back;
                int lv = h.Ip != "" && back > 0 && Math.Abs(back - h.N) >= 3 ? 1 : 3;
                rows.Add(R(lv, "hop " + h.N, note + (lv == 1 ? "  ← the way back may differ here" : ""), "", "m"));
            }
            var asym = hops.Where(h => h.Ip != "" && PathTools.BackHops(h.ReplyTtl) > 0).ToList();
            if (asym.Count > 0)
            {
                int diffs = asym.Count(h => Math.Abs(PathTools.BackHops(h.ReplyTtl) - h.N) >= 3);
                rows.Insert(0, R(diffs > 0 ? 1 : 0, "Reading the reply TTLs", diffs > 0 ? "From " + diffs + " hop(s) the replies come back over a clearly different number of routers - the way back may be a different road." : "Replies come back over about as many routers as the way out - probably the same road.", "Each reply starts with a TTL of 64, 128 or 255 and loses one per router; what's left tells about how far it travelled back. Some devices start from another number, so this is a guess.", "i"));
            }
            run.Status = L.T("Record Route...");
            rows.Add(R(3, "Record Route to " + a, "", "", "m")); rows.AddRange(PathTools.RecordRoute(a));
            var firstPublic = hops.FirstOrDefault(h => h.Ip != "" && Watch.IsPublic(h.Ip)); IPAddress fp;
            if (firstPublic != null && IPAddress.TryParse(firstPublic.Ip, out fp) && !fp.Equals(a)) { rows.Add(R(3, "Record Route to your provider (" + fp + ")", "", "", "m")); rows.AddRange(PathTools.RecordRoute(fp)); }
            if (Online.On) { run.Status = L.T("How the internet reaches you..."); rows.AddRange(Online.ReachMe()); }
            else rows.Add(R(3, "How the internet reaches you", "turn on Online lookups (Settings › Privacy & online lookups) to see the paths other networks use to reach you", "", "u"));
            string me = Online.On ? Online.MyIp() : "";
            rows.Add(R(3, "From the other side", "on a server you control:  mtr -rwc 20 " + (me != "" ? me : "<your public IP>") + "    or    tracepath " + (me != "" ? me : "<your public IP>"), "The only way to see every router on the way back is to trace from the far end toward you.", "i"));
            return rows;
        }
    }
}
