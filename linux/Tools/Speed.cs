// AdeeboMeter for Linux - the speed test, as in the Windows app: Cloudflare's nearest data centre, about 8 seconds each way, 400 MB down and 100 MB
// up at most, and the delay while the line is full. Only when someone asks. An upload counts what the other side has taken, not what still waits here.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AdeeboMeter
{
    static class Speed
    {
        internal static string Site = "https://speed.cloudflare.com"; internal static double Seconds = 8, Warm = 2; const long MaxDown = 400000000, MaxUp = 100000000; const int Lines = 4;
        [DllImport("libc", SetLastError = true)] static extern int ioctl(int fd, nuint req, out int v);
        static readonly List<Socket> open = new List<Socket>();
        static long Waiting() { long n = 0; lock (open) foreach (var s in open) try { int v; if (ioctl((int)s.SafeHandle.DangerousGetHandle(), 0x5411, out v) == 0) n += v; } catch (ObjectDisposedException) { } return n; }   /* TIOCOUTQ: written, not yet taken */
        static HttpClient Client()
        {
            var h = new SocketsHttpHandler { MaxConnectionsPerServer = Lines, ConnectTimeout = TimeSpan.FromSeconds(6), AllowAutoRedirect = false, ConnectCallback = async (c, stop) => { var s = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true }; try { await s.ConnectAsync(c.DnsEndPoint, stop); } catch { s.Dispose(); throw; } lock (open) open.Add(s); return new NetworkStream(s, true); } };
            var k = new HttpClient(h) { Timeout = Timeout.InfiniteTimeSpan }; k.DefaultRequestHeaders.UserAgent.ParseAdd("AdeeboMeter/" + Program.Version); return k;
        }
        sealed class Zeros : HttpContent
        {
            readonly long n; readonly Action<int> sent; public Zeros(long n, Action<int> sent) { this.n = n; this.sent = sent; Headers.ContentLength = n; }
            protected override bool TryComputeLength(out long length) { length = n; return true; }
            protected override Task SerializeToStreamAsync(Stream to, TransportContext c) { return SerializeToStreamAsync(to, c, CancellationToken.None); }
            protected override async Task SerializeToStreamAsync(Stream to, TransportContext c, CancellationToken stop) { var b = new byte[32768]; new Random(7).NextBytes(b); for (long at = 0; at < n; at += b.Length) { int k = (int)Math.Min(b.Length, n - at); await to.WriteAsync(b.AsMemory(0, k), stop); sent(k); } }
        }
        // Mbit/s once the line is up to speed; NaN: nothing got through, why says why
        static double Fill(bool up, Func<double> ping, List<double> delay, CancellationToken stop, out double mb, out string why)
        {
            long bytes = 0, max = up ? MaxUp : MaxDown; string bad = ""; lock (open) open.Clear(); var marks = new List<Tuple<double, long>>(); var t = Stopwatch.StartNew();
            using (var end = CancellationTokenSource.CreateLinkedTokenSource(stop)) using (var h = Client())
            {
                Action<int> add = n => { if (Interlocked.Add(ref bytes, n) >= max) end.Cancel(); };
                var work = Enumerable.Range(0, Lines).Select(i => Task.Run(async () =>
                {
                    var b = new byte[65536]; while (!end.IsCancellationRequested) try
                    {
                        if (up) using (var r = await h.PostAsync(Site + "/__up", new Zeros(10000000, add), end.Token)) { if (!r.IsSuccessStatusCode) { bad = "the server answered " + (int)r.StatusCode; return; } }
                        else using (var r = await h.GetAsync(Site + "/__down?bytes=25000000", HttpCompletionOption.ResponseHeadersRead, end.Token)) { if (!r.IsSuccessStatusCode) { bad = "the server answered " + (int)r.StatusCode; return; } using (var s = await r.Content.ReadAsStreamAsync(end.Token)) { int n, got = 0; while ((n = await s.ReadAsync(b, end.Token)) > 0) { add(n); got += n; } if (got == 0) { bad = "the server sent nothing"; return; } } }
                    }
                    catch (OperationCanceledException) { return; }
                    catch (Exception e) when (e is HttpRequestException || e is IOException || e is SocketException) { bad = (e.InnerException ?? e).Message; return; }
                })).ToArray();
                var pinger = Task.Run(() => { while (!end.IsCancellationRequested) { double ms = ping(); if (!double.IsNaN(ms) && t.Elapsed.TotalSeconds > 0.2) lock (delay) delay.Add(ms); end.Token.WaitHandle.WaitOne(250); } });
                while (t.Elapsed.TotalSeconds < Seconds && !end.IsCancellationRequested && !Task.WaitAll(work, 0)) { marks.Add(Tuple.Create(t.Elapsed.TotalSeconds, Interlocked.Read(ref bytes) - (up ? Waiting() : 0))); end.Token.WaitHandle.WaitOne(100); }
                marks.Add(Tuple.Create(t.Elapsed.TotalSeconds, Interlocked.Read(ref bytes) - (up ? Waiting() : 0))); end.Cancel(); Task.WaitAll(work.Append(pinger).ToArray(), 3000);
            }
            stop.ThrowIfCancellationRequested(); mb = Interlocked.Read(ref bytes) / 1e6; why = bad; return Rate(marks, Warm);
        }
        // the first seconds are the line getting up to speed: left out when enough comes after them
        internal static double Rate(List<Tuple<double, long>> m, double warm)
        {
            if (m.Count < 2 || m[m.Count - 1].Item2 <= 0) return double.NaN; var z = m[m.Count - 1]; var a = z.Item1 >= warm * 2 ? m.First(x => x.Item1 >= warm) : m[0]; double sec = z.Item1 - a.Item1; return sec <= 0 ? double.NaN : Math.Max(0, z.Item2 - a.Item2) * 8 / sec / 1e6;
        }
        internal static string Grade(double idle, double full) { if (double.IsNaN(idle) || double.IsNaN(full)) return ""; double w = Math.Max(0, full - idle); return w < 5 ? "A+" : w < 30 ? "A" : w < 60 ? "B" : w < 200 ? "C" : w < 400 ? "D" : "F"; }   /* Windows' own scale (SpeedTest.GradeOf) */
        static string M(double v) { return double.IsNaN(v) ? "-" : v.ToString(v >= 100 ? "0" : "0.0", CultureInfo.InvariantCulture); }
        static string P(double v) { return double.IsNaN(v) ? "-" : v.ToString("0", CultureInfo.InvariantCulture) + " ms"; }
        static double Mid(List<double> l) { lock (l) { if (l.Count == 0) return double.NaN; var o = l.OrderBy(x => x).ToList(); return o[o.Count / 2]; } }
        public static void Run(string[] q, Sheet s, CancellationToken stop)
        {
            var u = new Uri(Site); IPAddress to; try { var r = Dns.GetHostAddressesAsync(u.DnsSafeHost); if (!r.Wait(6000, stop)) { s.Row(2, "Server", "its address wasn't found in 6 s"); s.Short = "The speed test's server wasn't found, so nothing was measured."; return; } to = r.Result.OrderBy(z => z.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).First(); } catch (AggregateException e) { s.Row(2, "Server", "not found: " + e.InnerException.Message); s.Short = "The speed test's server wasn't found, so nothing was measured."; return; }
            s.Row(3, "Server", "Cloudflare, the nearest"); Icmp.Warm(); bool icmp = true; Func<double> ping = () => { if (icmp) { double ms = Icmp.Ms(to, 1000); if (!double.IsNaN(ms)) return ms; } return Tcp.Ms(to, u.Port, 1000); };
            var idle = new List<double>(); icmp = !double.IsNaN(Icmp.Ms(to, 1000)); for (int i = 0; i < 6 && !stop.IsCancellationRequested; i++) { double ms = ping(); if (!double.IsNaN(ms)) idle.Add(ms); stop.WaitHandle.WaitOne(150); } stop.ThrowIfCancellationRequested(); double calm = Mid(idle); s.Num("idle_ms", calm); s.Row(3, "Delay when idle", P(calm));
            string why; double mbD, mbU; var full = new List<double>(); double down = Fill(false, ping, full, stop, out mbD, out why); if (double.IsNaN(down)) { s.Row(2, "Download", why == "" ? "nothing came" : why); s.Short = "The speed test couldn't download anything" + (why == "" ? "." : ": " + why + "."); return; }
            double fd = Mid(full); s.Num("download_mbps", down); s.Num("delay_downloading_ms", fd); s.Row(0, "Download", M(down) + " Mbps"); s.Row(3, "Delay while downloading", P(fd));
            var fullU = new List<double>(); double up = Fill(true, ping, fullU, stop, out mbU, out why); double fu = Mid(fullU); s.Num("upload_mbps", up); s.Num("delay_uploading_ms", fu); s.Row(double.IsNaN(up) ? 1 : 0, "Upload", double.IsNaN(up) ? "it wasn't taken" + (why == "" ? "" : ": " + why) : M(up) + " Mbps"); s.Row(3, "Delay while uploading", P(fu));
            double worst = double.IsNaN(fu) ? fd : double.IsNaN(fd) ? fu : Math.Max(fd, fu); string g = Grade(calm, worst); if (g != "") { s.Numbers["grade"] = g; s.Row(g[0] == 'A' ? 0 : g == "B" ? 1 : 2, "Stays quick when full", g); } s.Num("used_mb", mbD + mbU, 0); s.Row(3, "Data used", Math.Round(mbD + mbU).ToString(CultureInfo.InvariantCulture) + " MB");
            s.Short = M(down) + " Mbps down, " + (double.IsNaN(up) ? "upload not measured" : M(up) + " Mbps up") + "." + (g == "" ? "" : g[0] == 'A' ? " The line stays quick when it's full." : " When the line is full, the delay grows from " + P(calm) + " to " + P(worst) + ": calls and games stutter then.");
        }
    }
}
