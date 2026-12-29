// AdeeboMeter's window on Linux - the checkup and the Toolbox. They run in the window, as the user: nothing here needs more rights, and
// nothing goes out before Run is pressed. Rows are the app's own: level (-1 a heading), name, value. Results stay English, as everywhere.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Threading;

namespace AdeeboMeter
{
    sealed class Tool { public string Id, Name, Hint, Icon, Words; public string[] Asks; public Action<string[], Action<int, string, string>, CancellationToken> Run; }
    static partial class Win
    {
        static Tool tool; static readonly Dictionary<string, Field[]> boxes = new Dictionary<string, Field[]>();
        sealed class Job { public List<Tuple<int, string, string>> Rows = new List<Tuple<int, string, string>>(); public bool On; public CancellationTokenSource Stop; public DateTime At; }
        static readonly Dictionary<string, Job> jobs = new Dictionary<string, Job>();
        static Job Of(string id) { lock (jobs) { Job j; return jobs.TryGetValue(id, out j) ? j : null; } }
        static void Begin(string id, Action<Action<int, string, string>, CancellationToken> run)
        {
            lock (jobs) { Job o; if (jobs.TryGetValue(id, out o) && o.On) return; } var j = new Job { On = true, Stop = new CancellationTokenSource(), At = DateTime.Now }; lock (jobs) jobs[id] = j; Repaint();
            new Thread(() => { Action<int, string, string> put = (l, n, v) => { lock (jobs) { var c = new List<Tuple<int, string, string>>(j.Rows); c.Add(Tuple.Create(l, n, v)); j.Rows = c; } Repaint(); }; try { run(put, j.Stop.Token); if (j.Stop.IsCancellationRequested) put(3, "Stopped", ""); } catch (OperationCanceledException) { put(3, "Stopped", ""); } catch (Exception e) { if (e is OutOfMemoryException) throw; put(2, "It didn't work", e.Message); } j.On = false; Repaint(); }) { IsBackground = true, Name = "tool" }.Start();
        }
        static void Halt(string id) { var j = Of(id); if (j != null && j.On) j.Stop.Cancel(); }
        static float Results(Graphics g, float x, float y, float w, Job j)
        {
            var rows = j.Rows; if (rows.Count == 0) { T(g, L.T("Running..."), Draw.fBody, Theme.Muted, x, y, w); return y + 34 * S; } float nw = Math.Min(w * 0.38f, 250 * S), vw = w - nw - 76 * S; var hs = rows.Select(r => r.Item1 < 0 ? 38 * S : Math.Max(Draw.Measure(L.T(r.Item2), Draw.fBodyB, (int)nw).Height, Draw.Measure(r.Item3, Draw.fBody, (int)vw).Height) + 13 * S).ToArray(); Card(g, new RectangleF(x, y, w, hs.Sum() + 12 * S)); y += 6 * S;
            for (int i = 0; i < rows.Count; i++) { var r = rows[i]; if (r.Item1 < 0) T(g, L.T(r.Item2), Draw.fHead, Theme.Ink, x + 16 * S, y + 11 * S, w - 32 * S); else { if (i > 0 && rows[i - 1].Item1 >= 0) using (var p = new Pen(Theme.Line2)) g.DrawLine(p, x + 16 * S, y, x + w - 16 * S, y); Draw.LvDot(g, r.Item1, L.IsRtl ? x + w - 28 * S : x + 18 * S, y + 11 * S, 10 * S, 10 * S); var a = Mir(new RectangleF(x + 38 * S, 0, nw, 1), x, w); Tw(g, L.T(r.Item2), Draw.fBodyB, Theme.Ink, a.X, y + 6 * S + Kit.Drop(Draw.fBody, Draw.fBodyB), nw); a = Mir(new RectangleF(x + 46 * S + nw, 0, vw, 1), x, w); Tw(g, r.Item3, Draw.fBody, r.Item1 == 1 || r.Item1 == 2 ? Theme.LvText(r.Item1) : Theme.Sub, a.X, y + 6 * S, vw); } y += hs[i]; } return y + 18 * S;
        }

        // ---------- What's wrong?
        static void Checkup()
        {
            Begin("checkup", (put, stop) =>
            {
                put(-1, "The way to the internet", ""); foreach (var p in new[] { new[] { "home_network", "Your router" }, new[] { "provider", "Your provider" }, new[] { "names", "Name lookups" }, new[] { "internet", "The internet" } }) put(D.Lv("status.path." + p[0] + ".level"), p[1], Say.It(D.S("status.path." + p[0] + ".says")));
                put(-1, "Asked just now", ""); foreach (var h in new[] { "cloudflare.com", "google.com", "wikipedia.org" }) { stop.ThrowIfCancellationRequested(); double dns, tcp; string ip, bad = Reach(h, 443, out dns, out tcp, out ip); put(bad != "" ? 2 : dns > 300 || tcp > 400 ? 1 : 0, h, bad != "" ? bad : "found in " + Num(dns) + " ms, connected in " + Num(tcp) + " ms"); }
                put(-1, "This PC", ""); var w = Wrongs(); foreach (var t in w) put(t.Item1, t.Item1 == 2 ? "Problem" : "worth a look", Say.It(t.Item2)); if (w.Count == 0) put(PcLevel() == 0 ? 0 : 3, "Health", PcLevel() == 0 ? L.T("Your PC is fine.") : L.T("not yet"));
            });
        }
        static string Reach(string host, int port, out double dns, out double tcp, out string ip)
        {
            dns = tcp = double.NaN; ip = ""; var t = Stopwatch.StartNew(); IPAddress[] a; try { var q = Dns.GetHostAddressesAsync(host); if (!q.Wait(5000)) return "its address wasn't found in 5 s"; a = q.Result; } catch (AggregateException e) { return "its address isn't found (" + e.InnerException.Message + ")"; } if (a.Length == 0) return "it has no address"; dns = t.Elapsed.TotalMilliseconds; string last = "no answer in 5 s";
            foreach (var one in a.OrderBy(z => z.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Take(3)) { t.Restart(); using (var s = new Socket(one.AddressFamily, SocketType.Stream, ProtocolType.Tcp)) try { if (s.ConnectAsync(one, port).Wait(5000)) { tcp = t.Elapsed.TotalMilliseconds; ip = one.ToString(); return ""; } } catch (AggregateException e) { var se = e.InnerException as SocketException; last = se == null ? e.InnerException.Message : se.SocketErrorCode == SocketError.ConnectionRefused ? "refused: it is there, but nothing listens on port " + port.ToString(C) : se.Message; if (se != null && se.SocketErrorCode == SocketError.ConnectionRefused) break; } } return last;
        }
        static float Wrong(Graphics g, float x, float y, float w)
        {
            int lv = D.Lv("status.level"); var l = new List<Row> { new Row { Lv = lv, Icon = "world", Head = Say.It(D.S("status.verdict")), Line = lv == 1 || lv == 2 ? L.T("My Internet") : "", Go = () => Go("traffic") } }; foreach (var t in Wrongs().Take(6)) l.Add(new Row { Lv = t.Item1, Icon = "cpu", Head = Say.It(t.Item2), Line = L.T("My PC"), Go = () => Go("services") }); y = Rows(g, x, y, w, l); var j = Of("checkup"); bool on = j != null && j.On; string bt = L.T(on ? "Stop" : "Full checkup"); float bw = Mw(bt, Draw.fBtn) + 28 * S; Btn(g, bt, L.IsRtl ? x + w - bw : x, y, !on, () => { if (on) Halt("checkup"); else Checkup(); }); y += 48 * S; return j == null ? y : Results(g, x, y, w, j);
        }

        // ---------- the Toolbox
        static void Pick(Tool t) { tool = t; field = null; if (!boxes.ContainsKey(t.Id)) boxes[t.Id] = t.Asks.Select(a => { var p = a.Split('|'); var f = new Field { Name = t.Id + p[0], Hint = p[0], Text = p.Length > 1 ? p[1] : "" }; f.At = f.Text.Length; f.Enter = () => Start(t); return f; }).ToArray(); if (t.Asks.Length > 0) Into(boxes[t.Id][0]); else Start(t);   /* nothing to type: it just runs */ float z; if (scroll.TryGetValue("toolbox", out z)) scroll["toolbox"] = 0; Repaint(); }
        static void Start(Tool t) { var a = boxes[t.Id].Select(f => f.Text.Trim()).ToArray(); Begin(t.Id, (put, stop) => t.Run(a, put, stop)); }
        static float Toolbox(Graphics g, float x, float y, float w)
        {
            if (tool == null) { int n = Math.Max(1, (int)(w / (250 * S))); float cw = (w - (n - 1) * 12 * S) / n, ch = Tools.All.Max(t => Kit.TileHeight(g, cw, t.Hint, 70 * S, t.Name, 0)); for (int i = 0; i < Tools.All.Length; i++) { var t = Tools.All[i]; var r = Mir(new RectangleF(x + i % n * (cw + 12 * S), y + i / n * (ch + 12 * S), cw, ch), x, w); Kit.Tile(g, r, t.Icon, t.Name, t.Hint, "home", Hot(r), -1); Act(r, L.T(t.Name), () => Pick(t)); Ring(g, r, L.T(t.Name), Kit.CardRad); } return y + (Tools.All.Length + n - 1) / n * (ch + 12 * S); }
            var q = tool; string bk = L.T("Toolbox"); float bw = Draw.Measure(bk, Draw.fHead, 0).Width + 46 * S; var br = new RectangleF(L.IsRtl ? x + w - bw : x, y, bw, 36 * S); Kit.Back(g, "Toolbox", br.X, y, "home", Hot(br)); Act(br, "back", () => { tool = null; field = null; }); Ring(g, br, "back", 10 * S); y += 50 * S; T(g, L.T(q.Name), Draw.fBig, Theme.Ink, x, y, w); y += 30 * S; y += Tw(g, L.T(q.Hint), Draw.fBody, Theme.Sub, x + 2 * S, y, w) + 12 * S; float bx = x; var j = Of(q.Id); bool on = j != null && j.On;
            foreach (var f in boxes[q.Id]) { string lb = L.T(f.Hint); float fw = f.Hint == "Port" ? 110 * S : Math.Min(340 * S, w * 0.5f); if (bx + fw > x + w) { bx = x; y += 62 * S; } var r = Mir(new RectangleF(bx, y + 20 * S, fw, 38 * S), x, w); T(g, lb, Draw.fSmall, Theme.Sub, r.X, y, fw); string h = f.Hint; f.Hint = ""; Box(g, f, r); f.Hint = h; bx += fw + 10 * S; }
            string go = L.T(on ? "Stop" : "Run"); float gw = Math.Max(90 * S, Mw(go, Draw.fBtn) + 28 * S); if (bx + gw > x + w) { bx = x; y += 62 * S; } var gr = Mir(new RectangleF(bx, 0, gw, 1), x, w); Btn(g, go, gr.X, y + (boxes[q.Id].Length > 0 ? 22 * S : 0), !on, () => { if (on) Halt(q.Id); else Start(q); }, gw); if (j != null && !on && j.Rows.Count > 0) { string cp = L.T("Copy"); float cpw = Mw(cp, Draw.fBtn) + 28 * S; var cr = Mir(new RectangleF(bx + gw + 10 * S, 0, cpw, 1), x, w); Btn(g, cp, cr.X, y + (boxes[q.Id].Length > 0 ? 22 * S : 0), false, () => Copy(string.Join("\n", j.Rows.Select(r => r.Item2 + (r.Item3 == "" ? "" : ": " + r.Item3))))); } y += boxes[q.Id].Length > 0 ? 76 * S : 50 * S; return j == null ? y : Results(g, x, y, w, j);
        }
    }

    static class Tools
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public static readonly Tool[] All = {
            new Tool { Id = "ping", Name = "Ping", Hint = "Does it answer, and how fast?", Icon = "g:pulse", Words = "latency delay loss icmp", Asks = new[] { "Name or address|1.1.1.1" }, Run = Ping },
            new Tool { Id = "trace", Name = "Trace route", Hint = "Every router on the way, and where it gets slow.", Icon = "g:route", Words = "traceroute hops mtr path", Asks = new[] { "Name or address|1.1.1.1" }, Run = Trace },
            new Tool { Id = "dns", Name = "Look up a name", Hint = "Which addresses a name has, and how long that took.", Icon = "g:dns", Words = "dns nslookup dig resolve", Asks = new[] { "Name or address|adeebometer.com" }, Run = Lookup },
            new Tool { Id = "port", Name = "Is a port open?", Hint = "Tries to connect to one port, or a few.", Icon = "g:switch", Words = "tcp connect telnet firewall", Asks = new[] { "Name or address|", "Port|443" }, Run = Port },
            new Tool { Id = "web", Name = "Is a website up?", Hint = "Opens it once: every step timed, and its certificate.", Icon = "g:internet", Words = "http https tls certificate site", Asks = new[] { "Website|https://adeebometer.com" }, Run = Web },
            new Tool { Id = "mine", Name = "My addresses", Hint = "Every adapter of this PC with its addresses.", Icon = "g:laptop", Words = "ip mac adapter interface gateway", Asks = new string[0], Run = Mine },
            new Tool { Id = "near", Name = "Who is on my network?", Hint = "What this PC has talked to nearby, without scanning.", Icon = "g:cpe", Words = "arp neighbours devices lan", Asks = new string[0], Run = Near },
            new Tool { Id = "subnet", Name = "Subnet calculator", Hint = "Network, range, mask and how many fit.", Icon = "g:calc", Words = "cidr mask ipv4 network", Asks = new[] { "Address / mask|192.168.1.10/24" }, Run = Subnet } };

        static IPAddress Addr(string h, Action<int, string, string> put)
        {
            IPAddress a; if (IPAddress.TryParse(h, out a)) return a; if (h == "") { put(1, "Type a name or an address first", ""); return null; }
            try { var q = Dns.GetHostAddressesAsync(h); if (!q.Wait(6000)) { put(2, h, "its address wasn't found in 6 s"); return null; } a = q.Result.OrderBy(z => z.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault(); } catch (AggregateException e) { put(2, h, "not found: " + e.InnerException.Message); return null; } if (a == null) put(2, h, "it has no address"); else put(3, "Address", a.ToString()); return a;
        }
        static string F(double v) { return v.ToString(v < 10 ? "0.0" : "0", C) + " ms"; }
        static void Ping(string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            var a = Addr(q[0], put); if (a == null) return; var ok = new List<double>(); int sent = 0; for (int i = 0; i < 10 && !stop.IsCancellationRequested; i++) { double ms = Icmp.Ms(a, 1500); sent++; if (double.IsNaN(ms)) put(2, "Ping " + sent.ToString(C), "no answer"); else { ok.Add(ms); put(ms > 150 ? 1 : 0, "Ping " + sent.ToString(C), F(ms)); } stop.WaitHandle.WaitOne(500); }
            put(-1, "In short", ""); int lost = sent - ok.Count; put(lost == 0 ? 0 : ok.Count == 0 ? 2 : 1, "Lost", lost.ToString(C) + " of " + sent.ToString(C)); if (ok.Count > 0) { put(ok.Average() > 150 ? 1 : 0, "Average", F(ok.Average()) + "  (" + F(ok.Min()) + " to " + F(ok.Max()) + ")"); if (ok.Count > 1) { double j = ok.Skip(1).Zip(ok, (b, c) => Math.Abs(b - c)).Average(); put(j > 30 ? 1 : 0, "Jitter", F(j)); } } else put(3, "Good to know", "Some devices never answer ping and still work. Try \"Is a port open?\".");
        }
        static void Trace(string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            var a = Addr(q[0], put); if (a == null) return; put(-1, "The way there", ""); int quiet = 0; for (int ttl = 1; ttl <= 30 && !stop.IsCancellationRequested; ttl++)
            {
                IPAddress who = null; double best = double.NaN; bool there = false; for (int i = 0; i < 2 && !stop.IsCancellationRequested; i++) { IPAddress w; bool end; double ms = Icmp.Hop(a, ttl, 1200, out w, out end); if (w != null) { who = w; there |= end; if (double.IsNaN(best) || ms < best) best = ms; } }
                if (who == null) { quiet++; put(3, ttl.ToString(C), "no answer"); if (quiet == 6) { put(3, "Stopped", "6 in a row stayed silent: they don't answer, or nothing gets past here"); return; } continue; } quiet = 0; string name = ""; try { var t = Dns.GetHostEntryAsync(who); if (t.Wait(1200)) name = t.Result.HostName; } catch (AggregateException) { } put(best > 200 ? 1 : 0, ttl.ToString(C), F(best) + "   " + who + (name != "" && name != who.ToString() ? "   " + name : "")); if (there) { put(0, "Reached", ttl == 1 ? "1 step" : ttl.ToString(C) + " steps"); return; }
            }
        }
        static void Lookup(string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            string h = q[0]; if (h == "") { put(1, "Type a name or an address first", ""); return; } IPAddress a; var t = Stopwatch.StartNew(); try { if (IPAddress.TryParse(h, out a)) { var r = Dns.GetHostEntryAsync(a); if (!r.Wait(6000)) put(2, h, "no answer in 6 s"); else put(0, "Name", r.Result.HostName); } else { var r = Dns.GetHostAddressesAsync(h); if (!r.Wait(6000)) { put(2, h, "no answer in 6 s"); return; } foreach (var i in r.Result) put(0, i.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6", i.ToString()); if (r.Result.Length == 0) put(1, h, "it has no address"); } } catch (AggregateException e) { put(2, h, "not found: " + e.InnerException.Message); }
            put(3, "Took", F(t.Elapsed.TotalMilliseconds)); try { foreach (var l in File.ReadLines("/etc/resolv.conf")) if (l.StartsWith("nameserver ", StringComparison.Ordinal)) put(3, "Asked", l.Substring(11).Trim()); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static void Port(string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            var a = Addr(q[0], put); if (a == null) return; var ports = q[1].Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(s => { int n; return int.TryParse(s, NumberStyles.None, C, out n) && n > 0 && n < 65536 ? n : 0; }).Distinct().ToList(); if (ports.Count == 0 || ports.Contains(0) || ports.Count > 20) { put(1, "Port", "a number from 1 to 65535, or up to 20 with commas between"); return; }
            foreach (int p in ports) { if (stop.IsCancellationRequested) return; var t = Stopwatch.StartNew(); using (var s = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp)) try { if (s.ConnectAsync(a, p).Wait(4000, stop)) put(0, "Port " + p.ToString(C), "open, " + F(t.Elapsed.TotalMilliseconds)); else put(1, "Port " + p.ToString(C), "no answer in 4 s: a firewall, or nothing there"); } catch (AggregateException e) { var se = e.InnerException as SocketException; put(se != null && se.SocketErrorCode == SocketError.ConnectionRefused ? 1 : 2, "Port " + p.ToString(C), se != null && se.SocketErrorCode == SocketError.ConnectionRefused ? "closed: it answers, but nothing listens there" : e.InnerException.Message); } }
        }
        static void Web(string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            string s = q[0]; if (s.IndexOf("://", StringComparison.Ordinal) < 0) s = "https://" + s; Uri u; if (!Uri.TryCreate(s, UriKind.Absolute, out u) || u.Scheme != "http" && u.Scheme != "https") { put(1, "Website", "an address like https://example.com"); return; } var a = Addr(u.DnsSafeHost, put); if (a == null) return; var t = Stopwatch.StartNew();
            using (var c = new TcpClient(a.AddressFamily)) { try { if (!c.ConnectAsync(a, u.Port).Wait(6000, stop)) { put(2, "Connect", "no answer in 6 s"); return; } } catch (AggregateException e) { put(2, "Connect", e.InnerException.Message); return; } put(0, "Connect", F(t.Elapsed.TotalMilliseconds)); if (u.Scheme == "https") { t.Restart(); string why = ""; using (var ssl = new SslStream(c.GetStream(), false, (o, cert, chain, err) => { if (err != SslPolicyErrors.None) why = err.ToString(); return true; })) try { if (!ssl.AuthenticateAsClientAsync(u.DnsSafeHost).Wait(8000, stop)) { put(2, "Encryption", "no answer in 8 s"); return; } put(why == "" ? 0 : 2, "Encryption", ssl.SslProtocol.ToString().Replace("Tls1", "TLS 1.") + ", " + F(t.Elapsed.TotalMilliseconds) + (why == "" ? "" : ", not trusted: " + why)); using (var x = new System.Security.Cryptography.X509Certificates.X509Certificate2(ssl.RemoteCertificate)) { double d = (x.NotAfter - DateTime.Now).TotalDays; put(d < 0 ? 2 : d < 14 ? 1 : 0, "Certificate", (d < 0 ? "ended on " : "good until ") + x.NotAfter.ToString("yyyy-MM-dd", C) + " (" + Math.Floor(d).ToString(C) + " days)"); } } catch (AggregateException e) { put(2, "Encryption", e.InnerException.Message); return; } } }
            t.Restart(); using (var h = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(8) }) { Timeout = TimeSpan.FromSeconds(15) }) try { h.DefaultRequestHeaders.UserAgent.ParseAdd("AdeeboMeter"); using (var r = h.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, stop).GetAwaiter().GetResult()) { int code = (int)r.StatusCode; put(code < 400 ? 0 : code < 500 ? 1 : 2, "Answer", code.ToString(C) + " " + r.ReasonPhrase + ", " + F(t.Elapsed.TotalMilliseconds)); if (r.RequestMessage.RequestUri != u) put(3, "Led to", r.RequestMessage.RequestUri.ToString()); } } catch (HttpRequestException e) { put(2, "Answer", (e.InnerException ?? e).Message); }
        }
        static void Mine(string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback).OrderBy(n => n.OperationalStatus == OperationalStatus.Up ? 0 : 1)) { put(-1, n.Name, ""); put(n.OperationalStatus == OperationalStatus.Up ? 0 : 3, "State", n.OperationalStatus == OperationalStatus.Up ? "up" + (n.Speed > 0 ? ", " + (n.Speed / 1e6).ToString("0", C) + " Mb/s" : "") : "down"); var p = n.GetIPProperties(); foreach (var a in p.UnicastAddresses) put(3, a.Address.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6", a.Address + "/" + a.PrefixLength.ToString(C)); foreach (var a in p.GatewayAddresses) put(3, "Router", a.Address.ToString()); var m = n.GetPhysicalAddress().GetAddressBytes(); if (m.Length == 6) put(3, "MAC", string.Join(":", m.Select(b => b.ToString("x2", C)))); }
            var dns = new List<string>(); try { dns = File.ReadLines("/etc/resolv.conf").Where(l => l.StartsWith("nameserver ", StringComparison.Ordinal)).Select(l => l.Substring(11).Trim()).ToList(); } catch (IOException) { } catch (UnauthorizedAccessException) { } if (dns.Count > 0) { put(-1, "Name lookups", ""); foreach (var d in dns) put(3, "DNS server", d); }
        }
        static void Near(string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            int n = 0; foreach (var l in File.ReadLines("/proc/net/arp").Skip(1)) { var f = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (f.Length < 6 || f[3] == "00:00:00:00:00:00" || stop.IsCancellationRequested) continue; string name = ""; try { var t = Dns.GetHostEntryAsync(IPAddress.Parse(f[0])); if (t.Wait(1000)) name = t.Result.HostName; } catch (AggregateException) { } put(0, f[0], f[3] + "   " + f[5] + (name != "" && name != f[0] ? "   " + name : "")); n++; } if (n == 0) put(3, "Nobody yet", "This PC hasn't talked to anything nearby in the last minutes."); else put(3, "Good to know", "Only what this PC talked to lately. A quiet device can be missing.");
        }
        internal static void Subnet(string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            var p = q[0].Split(new[] { '/', ' ' }, StringSplitOptions.RemoveEmptyEntries); IPAddress a, m; int bits = 24; IPAddress.TryParse(p.Length > 0 ? p[0] : "", out a); if (p.Length == 2 && !int.TryParse(p[1], NumberStyles.None, C, out bits)) { bits = -1; if (IPAddress.TryParse(p[1], out m) && m.AddressFamily == AddressFamily.InterNetwork) { uint v = U(m); int z = System.Numerics.BitOperations.PopCount(v); if (z == 0 || v == uint.MaxValue << (32 - z)) bits = z; } }
            if (a == null || a.AddressFamily != AddressFamily.InterNetwork || p.Length > 2 || p.Length > 0 && p[0].Split('.').Length != 4 || bits < 0 || bits > 32) { put(1, "Address / mask", "like 192.168.1.10/24 or 192.168.1.10 255.255.255.0"); return; }
            uint ip = U(a), mask = bits == 0 ? 0 : uint.MaxValue << (32 - bits), net = ip & mask, last = net | ~mask; double all = Math.Pow(2, 32 - bits), use = bits >= 31 ? all : all - 2; put(3, "Network", D(net) + "/" + bits.ToString(C)); put(3, "Mask", D(mask)); put(3, "Wildcard", D(~mask)); if (bits < 31) put(3, "Broadcast", D(last)); put(3, "First to last", bits >= 31 ? D(net) + " to " + D(last) : D(net + 1) + " to " + D(last - 1)); put(3, "Addresses to use", use.ToString("#,0", C)); put(3, "Kind", (ip >> 24) == 10 || (ip >> 20) == 0xAC1 || (ip >> 16) == 0xC0A8 ? "private (home and company networks)" : (ip >> 22) == 0x191 ? "shared by the provider (CGNAT)" : (ip >> 16) == 0xA9FE ? "given to itself: no DHCP answered" : (ip >> 24) == 127 ? "this device itself" : (ip >> 28) == 14 ? "multicast" : "public");
        }
        static uint U(IPAddress a) { var b = a.GetAddressBytes(); return (uint)b[0] << 24 | (uint)b[1] << 16 | (uint)b[2] << 8 | b[3]; }
        static string D(uint v) { return (v >> 24) + "." + (v >> 16 & 255) + "." + (v >> 8 & 255) + "." + (v & 255); }
    }
}
