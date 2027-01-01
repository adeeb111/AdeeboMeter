// AdeeboMeter for Linux - the tools: ping, trace, a name, a port, a website, the Wi-Fi around, the line's speed. Each runs in a short program
// of its own ("adeebometer ping 1.1.1.1"), only when someone asks: the engine starts one for Buddy (Runner), the window for its Toolbox, you in a
// terminal. The engine itself never carries them. Rows are the app's own: level (-1 a heading, 0 fine, 1 worth a look, 2 problem, 3 information), name, value.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace AdeeboMeter
{
    // what one tool found: rows to read, numbers to draw, and all of it in one sentence
    sealed class Sheet
    {
        public readonly List<Tuple<int, string, string>> Rows = new List<Tuple<int, string, string>>(); public readonly Dictionary<string, object> Numbers = new Dictionary<string, object>(); public string Short = ""; public Action<int, string, string> Said;
        public void Row(int level, string name, string value) { name = NetTools.Clean(name); value = NetTools.Clean(value); if (Rows.Count >= 200) return; Rows.Add(Tuple.Create(level, name, value)); if (Said != null) Said(level, name, value); }
        public void Num(string key, double v, int digits = 1) { Numbers[key] = double.IsNaN(v) || double.IsInfinity(v) ? null : (object)Math.Round(v, digits); }
    }
    static partial class NetTools
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public sealed class Tool { public string Id, Usage, Does; public int Min, Max, Limit; public Action<string[], Sheet, CancellationToken> Run; }
        // Limit: seconds after which it is ended, whatever it is doing
        public static readonly Tool[] All = {
            new Tool { Id = "ping", Usage = "ping <name or address>", Does = "does it answer, and how fast", Min = 1, Max = 1, Limit = 30, Run = Ping },
            new Tool { Id = "trace", Usage = "trace <name or address>", Does = "every router on the way", Min = 1, Max = 1, Limit = 50, Run = Trace },
            new Tool { Id = "lookup", Usage = "lookup <name>", Does = "which addresses a name has", Min = 1, Max = 1, Limit = 15, Run = Lookup },
            new Tool { Id = "port", Usage = "port <name or address> <port,port>", Does = "is a port open", Min = 2, Max = 2, Limit = 50, Run = Port },
            new Tool { Id = "website", Usage = "website <address>", Does = "is it up, how fast, is its certificate good", Min = 1, Max = 1, Limit = 45, Run = Web },
            new Tool { Id = "journey", Usage = "journey <website>", Does = "one packet there, step by step, as far as this device sees it", Min = 1, Max = 1, Limit = 45, Run = Journey },
            new Tool { Id = "speed_test", Usage = "speed_test", Does = "download, upload and the delay meanwhile (up to 500 MB)", Limit = 45, Run = Speed.Run },
            new Tool { Id = "wifi_nearby", Usage = "wifi_nearby", Does = "the Wi-Fi networks around, and which channels are full", Limit = 30, Run = Around },
            new Tool { Id = "addresses", Usage = "addresses", Does = "every adapter of this device", Limit = 10, Run = Mine },
            new Tool { Id = "neighbours", Usage = "neighbours", Does = "who this device talked to nearby", Limit = 20, Run = Near },
            new Tool { Id = "subnet", Usage = "subnet <address/mask>", Does = "network, range, mask", Min = 1, Max = 2, Limit = 10, Run = Subnet } };
        public static Tool Find(string id) { id = id == "speed" ? "speed_test" : id == "wifi" ? "wifi_nearby" : id; return All.FirstOrDefault(t => t.Id == id); }
        public static string Help() { return string.Join("\n", All.Select(t => "  adeebometer " + t.Usage.PadRight(38) + t.Does)); }

        // ---------- one tool, one program. live: every row at once as a line of JSON, the whole answer last - how the engine and the window read it
        public static int Cli(Tool t, string[] q, bool json, bool live)
        {
            if (q.Length < t.Min || q.Length > t.Max) { Console.Error.WriteLine("adeebometer " + t.Usage); return 2; }
            if (live) try { File.WriteAllText("/proc/self/oom_score_adj", "500"); } catch (IOException) { } catch (UnauthorizedAccessException) { }   /* memory runs out: this goes, never the engine */
            var s = new Sheet(); var stop = new CancellationTokenSource(); var took = Stopwatch.StartNew(); object k = new object(); bool done = false;
            s.Said = (l, n, v) => { lock (k) if (done) return; else if (live) Console.WriteLine(Json.Write(new Dictionary<string, object> { { "level", (double)l }, { "name", n }, { "value", v } })); else if (!json) Console.WriteLine(l < 0 ? "\n" + n : "  " + new[] { "ok  ", "look", "BAD ", "    " }[l] + "  " + (v == "" ? n : n.PadRight(22) + " " + v)); };
            Func<bool, int> end = whole => { lock (k) { if (done) return 0; done = true; } string a = Answer(t.Id, q, s, whole, took.Elapsed.TotalSeconds); if (live) Console.WriteLine(Json.Write(new Dictionary<string, object> { { "answer", Json.Parse(a) } })); else if (json) Console.WriteLine(a); else if (s.Short != "") Console.WriteLine("\n" + s.Short); return s.Rows.Any(r => r.Item1 == 2) ? 1 : 0; };
            Action<PosixSignalContext> on = c => { c.Cancel = true; stop.Cancel(); new Thread(() => { Thread.Sleep(1500); Environment.Exit(end(false)); }) { IsBackground = true }.Start(); };
            using (PosixSignalRegistration.Create(PosixSignal.SIGTERM, on)) using (PosixSignalRegistration.Create(PosixSignal.SIGINT, on)) using (new Timer(o => { stop.Cancel(); Thread.Sleep(1500); Environment.Exit(end(false)); }, null, t.Limit * 1000, Timeout.Infinite))
            {
                Do(t, q, s, stop.Token); return end(!stop.IsCancellationRequested);
            }
        }
        internal static void Do(Tool t, string[] q, Sheet s, CancellationToken stop)
        {
            try { t.Run(q.Select(x => x.Trim()).ToArray(), s, stop); }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (e is OutOfMemoryException) throw; while (e is AggregateException && e.InnerException != null || e is TypeInitializationException && e.InnerException != null) e = e.InnerException; s.Row(2, "It didn't work", e.Message); }
        }
        internal static string Answer(string id, string[] q, Sheet s, bool whole, double sec)
        {
            int lv = s.Rows.Where(r => r.Item1 >= 0 && r.Item1 < 3).Select(r => r.Item1).DefaultIfEmpty(3).Max(); if (s.Short == "") { var w = s.Rows.LastOrDefault(r => r.Item1 == 2) ?? s.Rows.LastOrDefault(r => r.Item1 == 1); s.Short = w != null ? w.Item2 + (w.Item3 == "" ? "" : ": " + w.Item3) + "." : whole ? "" : "Stopped before it was done."; }
            var d = new Dictionary<string, object> { { "tool", id }, { "asked", Clean(string.Join(" ", q)) }, { "finished", whole }, { "took_seconds", Math.Round(sec, 1) }, { "level", (double)lv }, { "summary", s.Short } }; foreach (var n in s.Numbers) d[n.Key] = n.Value;
            d["rows"] = s.Rows.Select(r => (object)new Dictionary<string, object> { { "level", (double)r.Item1 }, { "name", r.Item2 }, { "value", r.Item3 } }).ToList(); return Json.Write(d);
        }
        // names come from the network: nothing in them may move a cursor or start a line
        internal static string Clean(string s) { s = new string((s ?? "").Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ? ' ' : c).ToArray()).Trim(); return s.Length > 300 ? s.Substring(0, 300) + "..." : s; }

        // ---------- the tools
        static IPAddress Addr(string h, Sheet s)
        {
            IPAddress a; if (IPAddress.TryParse(h, out a)) return a; if (h == "") { s.Row(1, "Type a name or an address first", ""); return null; }
            try { var q = Dns.GetHostAddressesAsync(h); if (!q.Wait(6000)) { s.Row(2, h, "its address wasn't found in 6 s"); return null; } a = q.Result.OrderBy(z => z.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault(); } catch (AggregateException e) { s.Row(2, h, "not found: " + e.InnerException.Message); return null; } if (a == null) s.Row(2, h, "it has no address"); else s.Row(3, "Address", a.ToString()); return a;
        }
        static string F(double v) { return v.ToString(v < 10 ? "0.0" : "0", C) + " ms"; }
        static string N(int n) { return n.ToString(C); }
        static string Name(IPAddress a, int ms) { try { var t = Dns.GetHostEntryAsync(a); if (t.Wait(ms) && t.Result.HostName != a.ToString()) return t.Result.HostName; } catch (AggregateException) { } return ""; }
        static void Ping(string[] q, Sheet s, CancellationToken stop)
        {
            var a = Addr(q[0], s); if (a == null) return; Icmp.Warm(); var ok = new List<double>(); int sent = 0;
            for (int i = 0; i < 10 && !stop.IsCancellationRequested; i++) { double ms = Icmp.Ms(a, 1500); sent++; if (double.IsNaN(ms)) s.Row(2, "Ping " + N(sent), "no answer"); else { ok.Add(ms); s.Row(ms > 150 ? 1 : 0, "Ping " + N(sent), F(ms)); } stop.WaitHandle.WaitOne(500); }
            s.Row(-1, "In short", ""); int lost = sent - ok.Count; double avg = ok.Count > 0 ? ok.Average() : double.NaN, jit = ok.Count > 1 ? ok.Skip(1).Zip(ok, (b, c) => Math.Abs(b - c)).Average() : double.NaN; s.Row(lost == 0 ? 0 : ok.Count == 0 ? 2 : 1, "Lost", N(lost) + " of " + N(sent));
            s.Num("sent", sent, 0); s.Num("lost", lost, 0); s.Num("average_ms", avg); s.Num("jitter_ms", jit); s.Num("best_ms", ok.Count > 0 ? ok.Min() : double.NaN); s.Num("worst_ms", ok.Count > 0 ? ok.Max() : double.NaN);
            if (ok.Count == 0) { s.Row(3, "Good to know", "Some devices never answer ping and still work. Check a port instead."); s.Short = q[0] + " doesn't answer ping. Some devices never do and still work."; return; }
            s.Row(avg > 150 ? 1 : 0, "Average", F(avg) + "  (" + F(ok.Min()) + " to " + F(ok.Max()) + ")"); if (ok.Count > 1) s.Row(jit > 30 ? 1 : 0, "Jitter", F(jit)); s.Short = q[0] + " answers in " + F(avg) + ", " + (lost == 0 ? "nothing lost." : N(lost) + " of " + N(sent) + " lost.");
        }
        static void Trace(string[] q, Sheet s, CancellationToken stop)
        {
            var a = Addr(q[0], s); if (a == null) return; Icmp.Warm(); s.Row(-1, "The way there", ""); s.Short = "The way to " + q[0] + " wasn't followed to its end."; int quiet = 0; var hops = new List<object>(); s.Numbers["steps"] = hops;
            for (int ttl = 1; ttl <= 30 && !stop.IsCancellationRequested; ttl++)
            {
                IPAddress who = null; double best = double.NaN; bool there = false, no = false; for (int i = 0; i < 2 && !stop.IsCancellationRequested; i++) { IPAddress w; bool end, shut; double ms = Icmp.Hop(a, ttl, 1200, out w, out end, out shut); if (w != null) { who = w; there |= end; no |= shut; if (double.IsNaN(best) || ms < best) best = ms; } }
                string name = who == null ? "" : Name(who, 1200); hops.Add(new Dictionary<string, object> { { "step", (double)ttl }, { "address", who == null ? null : who.ToString() }, { "name", Clean(name) }, { "ms", double.IsNaN(best) ? null : (object)Math.Round(best, 1) } });
                if (who == null) { quiet++; s.Row(3, N(ttl), "no answer"); if (quiet == 6) { s.Row(3, "Stopped", "6 in a row stayed silent: they don't answer, or nothing gets past here"); s.Short = "The way to " + q[0] + " goes silent after step " + N(ttl - 6) + ": what's behind it doesn't answer, or nothing gets past."; return; } continue; }
                if (no && !there) { s.Row(2, N(ttl), who + "   says it can't be reached"); s.Short = q[0] + " can't be reached: " + who + " says there is no way."; return; } quiet = 0; s.Row(best > 200 ? 1 : 0, N(ttl), F(best) + "   " + who + (name != "" ? "   " + name : "")); if (there) { s.Row(0, "Reached", ttl == 1 ? "1 step" : N(ttl) + " steps"); s.Short = q[0] + " is " + (ttl == 1 ? "1 step" : N(ttl) + " steps") + " away, " + F(best) + "."; return; }
            }
        }
        static void Lookup(string[] q, Sheet s, CancellationToken stop)
        {
            string h = q[0]; if (h == "") { s.Row(1, "Type a name or an address first", ""); return; } IPAddress a; var t = Stopwatch.StartNew(); var got = new List<string>();
            try { if (IPAddress.TryParse(h, out a)) { var r = Dns.GetHostEntryAsync(a); if (!r.Wait(6000)) s.Row(2, h, "no answer in 6 s"); else { got.Add(r.Result.HostName); s.Row(0, "Name", r.Result.HostName); } } else { var r = Dns.GetHostAddressesAsync(h); if (!r.Wait(6000)) { s.Row(2, h, "no answer in 6 s"); return; } foreach (var i in r.Result) { got.Add(i.ToString()); s.Row(0, i.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6", i.ToString()); } if (r.Result.Length == 0) s.Row(1, h, "it has no address"); } } catch (AggregateException e) { s.Row(2, h, "not found: " + e.InnerException.Message); }
            double ms = t.Elapsed.TotalMilliseconds; s.Row(3, "Took", F(ms)); s.Num("took_ms", ms); s.Numbers["found"] = got.Select(x => (object)Clean(x)).ToList(); foreach (var d in Servers()) s.Row(3, "Asked", d); if (got.Count > 0) s.Short = h + " is " + got[0] + (got.Count > 1 ? " and " + N(got.Count - 1) + " more" : "") + ", found in " + F(ms) + "."; else s.Short = h + " wasn't found.";
        }
        static List<string> Servers() { try { return File.ReadLines("/etc/resolv.conf").Where(l => l.StartsWith("nameserver ", StringComparison.Ordinal)).Select(l => l.Substring(11).Trim()).ToList(); } catch (IOException) { } catch (UnauthorizedAccessException) { } return new List<string>(); }
        static void Port(string[] q, Sheet s, CancellationToken stop)
        {
            var a = Addr(q[0], s); if (a == null) return; var ports = Ports(q[1]); if (ports == null) { s.Row(1, "Port", "a number from 1 to 65535, or up to 10 with commas between"); return; } var open = new List<object>(); s.Numbers["open"] = open;
            foreach (int p in ports) { if (stop.IsCancellationRequested) return; var t = Stopwatch.StartNew(); using (var c = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp)) try { if (c.ConnectAsync(a, p).Wait(4000, stop)) { open.Add((double)p); s.Row(0, "Port " + N(p), "open, " + F(t.Elapsed.TotalMilliseconds)); } else s.Row(1, "Port " + N(p), "no answer in 4 s: a firewall, or nothing there"); } catch (AggregateException e) { var se = e.InnerException as SocketException; bool no = se != null && se.SocketErrorCode == SocketError.ConnectionRefused; s.Row(no ? 1 : 2, "Port " + N(p), no ? "closed: it answers, but nothing listens there" : e.InnerException.Message); } }
            s.Short = q[0] + ": " + (open.Count == 0 ? (ports.Count == 1 ? "port " + N(ports[0]) + " isn't open." : "none of these ports is open.") : "port " + string.Join(", ", open.Select(o => N((int)(double)o))) + (open.Count == 1 ? " is open" : " are open") + (open.Count < ports.Count ? ", the others aren't." : "."));
        }
        internal static List<int> Ports(string s) { var l = (s ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(x => { int n; return int.TryParse(x, NumberStyles.None, C, out n) && n > 0 && n < 65536 ? n : 0; }).Distinct().ToList(); return l.Count == 0 || l.Contains(0) || l.Count > 10 ? null : l; }
        static void Web(string[] q, Sheet s, CancellationToken stop)
        {
            string w = q[0]; if (w.IndexOf("://", StringComparison.Ordinal) < 0) w = "https://" + w; Uri u; if (!Uri.TryCreate(w, UriKind.Absolute, out u) || u.Scheme != "http" && u.Scheme != "https" || u.UserInfo != "") { s.Row(1, "Website", "an address like https://example.com"); return; } var a = Addr(u.DnsSafeHost, s); if (a == null) return; var t = Stopwatch.StartNew(); double days = double.NaN; string trust = "";
            using (var c = new TcpClient(a.AddressFamily))
            {
                try { if (!c.ConnectAsync(a, u.Port).Wait(6000, stop)) { s.Row(2, "Connect", "no answer in 6 s"); s.Short = u.Host + " doesn't answer."; return; } } catch (AggregateException e) { s.Row(2, "Connect", e.InnerException.Message); s.Short = u.Host + " doesn't answer: " + e.InnerException.Message + "."; return; }
                s.Num("connect_ms", t.Elapsed.TotalMilliseconds); s.Row(0, "Connect", F(t.Elapsed.TotalMilliseconds)); if (u.Scheme == "https")
                {
                    t.Restart(); using (var ssl = new SslStream(c.GetStream(), false, (o, cert, chain, err) => { if (err != SslPolicyErrors.None) trust = err.ToString(); return true; })) try
                    {
                        if (!ssl.AuthenticateAsClientAsync(u.DnsSafeHost).Wait(8000, stop)) { s.Row(2, "Encryption", "no answer in 8 s"); return; } s.Row(trust == "" ? 0 : 2, "Encryption", ssl.SslProtocol.ToString().Replace("Tls1", "TLS 1.") + ", " + F(t.Elapsed.TotalMilliseconds) + (trust == "" ? "" : ", not trusted: " + trust));
                        using (var x = new System.Security.Cryptography.X509Certificates.X509Certificate2(ssl.RemoteCertificate)) { days = (x.NotAfter - DateTime.Now).TotalDays; s.Num("certificate_days", Math.Floor(days), 0); s.Row(days < 0 ? 2 : days < 14 ? 1 : 0, "Certificate", (days < 0 ? "ended on " : "good until ") + x.NotAfter.ToString("yyyy-MM-dd", C) + " (" + Math.Floor(days).ToString(C) + " days)"); }
                    }
                    catch (AggregateException e) { s.Row(2, "Encryption", e.InnerException.Message); return; }
                }
            }
            t.Restart(); using (var h = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(8) }) { Timeout = TimeSpan.FromSeconds(15) }) try
            {
                h.DefaultRequestHeaders.UserAgent.ParseAdd("AdeeboMeter"); using (var r = h.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, stop).GetAwaiter().GetResult()) { int code = (int)r.StatusCode; double ms = t.Elapsed.TotalMilliseconds; s.Num("answer_ms", ms); s.Num("code", code, 0); s.Row(code < 400 ? 0 : code < 500 ? 1 : 2, "Answer", N(code) + " " + r.ReasonPhrase + ", " + F(ms)); if (r.RequestMessage.RequestUri != u) s.Row(3, "Led to", r.RequestMessage.RequestUri.ToString()); s.Short = u.Host + (code < 400 ? " is up, it answered in " : " is there but answered with an error (" + N(code) + ") in ") + F(ms) + "."; }
            }
            catch (HttpRequestException e) { string m = (e.InnerException ?? e).Message; s.Row(2, "Answer", m); s.Short = trust != "" ? u.Host + " is there, but its certificate can't be trusted." : u.Host + " is there, but gives no page: " + m; }
        }
        static void Mine(string[] q, Sheet s, CancellationToken stop)
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback).OrderBy(n => n.OperationalStatus == OperationalStatus.Up ? 0 : 1).Take(20))
            {
                bool up = n.OperationalStatus == OperationalStatus.Up; s.Row(-1, n.Name, ""); s.Row(up ? 0 : 3, "State", up ? "up" + (n.Speed > 0 && n.Speed < 1e12 ? ", " + (n.Speed / 1e6).ToString("0", C) + " Mb/s" : "") : "down"); var p = n.GetIPProperties(); foreach (var a in p.UnicastAddresses) { if (up && s.Short == "" && a.Address.AddressFamily == AddressFamily.InterNetwork) s.Short = "This device is " + a.Address + " on " + n.Name + "."; s.Row(3, a.Address.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6", a.Address + "/" + N(a.PrefixLength)); }
                foreach (var a in p.GatewayAddresses) s.Row(3, "Router", a.Address.ToString()); var m = n.GetPhysicalAddress().GetAddressBytes(); if (m.Length == 6) s.Row(3, "MAC", string.Join(":", m.Select(b => b.ToString("x2", C))));
            }
            var dns = Servers(); if (dns.Count > 0) { s.Row(-1, "Name lookups", ""); foreach (var d in dns) s.Row(3, "DNS server", d); }
        }
        static void Near(string[] q, Sheet s, CancellationToken stop)
        {
            int n = 0; foreach (var l in File.ReadLines("/proc/net/arp").Skip(1)) { var f = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); IPAddress a; if (stop.IsCancellationRequested) return; if (f.Length < 6 || f[3] == "00:00:00:00:00:00" || !IPAddress.TryParse(f[0], out a)) continue; string name = n < 12 ? Name(a, 1000) : ""; s.Row(0, f[0], f[3] + "   " + f[5] + (name != "" ? "   " + name : "")); n++; }
            s.Num("devices", n, 0); if (n == 0) { s.Row(3, "Nobody yet", "Nothing nearby was talked to in the last minutes."); s.Short = "Nothing nearby was talked to in the last minutes."; } else { s.Row(3, "Good to know", "Only what this device talked to lately. A quiet one can be missing."); s.Short = (n == 1 ? "1 device" : N(n) + " devices") + " nearby talked to this one lately."; }
        }
        static void Around(string[] q, Sheet s, CancellationToken stop)
        {
            var cards = Sys.Dirs("/sys/class/net").Select(Path.GetFileName).Where(n => Directory.Exists("/sys/class/net/" + n + "/phy80211") || Directory.Exists("/sys/class/net/" + n + "/wireless")).ToList(); if (cards.Count == 0) { s.Row(3, "Wi-Fi", "this device has no Wi-Fi adapter"); s.Short = "This device has no Wi-Fi adapter."; return; }
            bool fresh = false; var all = new List<Wifi.Seen>(); foreach (var c in cards) { bool f; all.AddRange(Wifi.Around(c, stop, out f)); fresh |= f; } Show(all, fresh, s);
        }
        internal static void Show(List<Wifi.Seen> all, bool fresh, Sheet s)
        {
            var l = all.GroupBy(x => (x.Ssid == "" ? x.Bssid : x.Ssid) + "|" + Wifi.Band(x.Mhz)).Select(g => Tuple.Create(g.OrderByDescending(x => x.Joined).ThenByDescending(x => x.Dbm).First(), g.Count())).OrderByDescending(x => x.Item1.Joined).ThenByDescending(x => x.Item1.Dbm).Take(40).ToList(); var mine = l.Select(x => x.Item1).FirstOrDefault(x => x.Joined); var list = new List<object>();
            foreach (var x in l) { var w = x.Item1; int pct = Wifi.Pct(w.Dbm); string name = Clean(w.Ssid); if (name == "") name = "(hidden)"; s.Row(w.Joined ? pct < 40 ? 1 : 0 : 3, name, N(pct) + "%   " + Wifi.Band(w.Mhz) + " GHz, channel " + N(Wifi.Channel(w.Mhz)) + "   " + w.Lock + (x.Item2 > 1 ? "   " + N(x.Item2) + " access points" : "") + (w.Joined ? "   yours" : "")); list.Add(new Dictionary<string, object> { { "name", name }, { "signal_pct", (double)pct }, { "band_ghz", Wifi.Band(w.Mhz) }, { "channel", (double)Wifi.Channel(w.Mhz) }, { "security", w.Lock }, { "yours", w.Joined } }); }
            s.Numbers["networks"] = list; s.Numbers["fresh"] = fresh; string count = l.Count == 0 ? "No Wi-Fi network was seen." : l.Count == 1 ? "1 Wi-Fi network around." : N(l.Count) + " Wi-Fi networks around.";
            if (mine != null) { int same = all.Count(x => !x.Joined && x.Mhz == mine.Mhz && x.Dbm > -80); s.Num("others_on_your_channel", same, 0); s.Row(same > 3 ? 1 : 0, "Your channel", same == 0 ? "nobody else near uses it" : N(same) + (same == 1 ? " other uses it too" : " others use it too")); count += " Yours is at " + N(Wifi.Pct(mine.Dbm)) + "%" + (same > 3 ? ", and its channel is crowded." : "."); }
            if (!fresh) { s.Row(3, "Good to know", "The system didn't allow a new look around, so this is only what it saw last: some can be missing."); count += " This is what the system saw last, not a new look."; } s.Short = count;
        }
        internal static void Subnet(string[] q, Sheet s, CancellationToken stop)
        {
            var p = string.Join(" ", q).Split(new[] { '/', ' ' }, StringSplitOptions.RemoveEmptyEntries); IPAddress a, m; int bits = 24; IPAddress.TryParse(p.Length > 0 ? p[0] : "", out a); if (p.Length == 2 && !int.TryParse(p[1], NumberStyles.None, C, out bits)) { bits = -1; if (IPAddress.TryParse(p[1], out m) && m.AddressFamily == AddressFamily.InterNetwork) { uint v = U(m); int z = System.Numerics.BitOperations.PopCount(v); if (z == 0 || v == uint.MaxValue << (32 - z)) bits = z; } }
            if (a == null || a.AddressFamily != AddressFamily.InterNetwork || p.Length > 2 || p.Length > 0 && p[0].Split('.').Length != 4 || bits < 0 || bits > 32) { s.Row(1, "Address / mask", "like 192.168.1.10/24 or 192.168.1.10 255.255.255.0"); return; }
            uint ip = U(a), mask = bits == 0 ? 0 : uint.MaxValue << (32 - bits), net = ip & mask, last = net | ~mask; double all = Math.Pow(2, 32 - bits), use = bits >= 31 ? all : all - 2; s.Row(3, "Network", D(net) + "/" + N(bits)); s.Row(3, "Mask", D(mask)); s.Row(3, "Wildcard", D(~mask)); if (bits < 31) s.Row(3, "Broadcast", D(last)); s.Row(3, "First to last", bits >= 31 ? D(net) + " to " + D(last) : D(net + 1) + " to " + D(last - 1)); s.Row(3, "Addresses to use", use.ToString("#,0", C));
            s.Row(3, "Kind", (ip >> 24) == 10 || (ip >> 20) == 0xAC1 || (ip >> 16) == 0xC0A8 ? "private (home and company networks)" : (ip >> 22) == 0x191 ? "shared by the provider (CGNAT)" : (ip >> 16) == 0xA9FE ? "given to itself: no DHCP answered" : (ip >> 24) == 127 ? "this device itself" : (ip >> 28) == 14 ? "multicast" : "public");
        }
        static uint U(IPAddress a) { var b = a.GetAddressBytes(); return (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3]; }
        static string D(uint v) { return (v >> 24) + "." + (v >> 16 & 255) + "." + (v >> 8 & 255) + "." + (v & 255); }
    }
}
