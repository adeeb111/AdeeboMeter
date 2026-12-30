// AdeeboMeter's window on Linux - the checkup and the Toolbox. They run as the user: nothing here needs more rights, and nothing is measured before it is asked for. Rows are the app's own: level (-1 a heading), name, value. Results stay English, as everywhere.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace AdeeboMeter
{
    sealed class Tool { public string Id, Name, Hint, Icon, Words; public string[] Asks; public bool Waits; }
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
        static void Pick(Tool t) { tool = t; field = null; if (!boxes.ContainsKey(t.Id)) boxes[t.Id] = t.Asks.Select(a => { var p = a.Split('|'); var f = new Field { Name = t.Id + p[0], Hint = p[0], Text = p.Length > 1 ? p[1] : "" }; f.At = f.Text.Length; f.Enter = () => Start(t); return f; }).ToArray(); if (t.Asks.Length > 0) Into(boxes[t.Id][0]); else if (!t.Waits) Start(t);   /* nothing to type: it just runs - but never 500 MB by itself */ float z; if (scroll.TryGetValue("toolbox", out z)) scroll["toolbox"] = 0; Repaint(); }
        static void Start(Tool t) { var a = boxes[t.Id].Select(f => f.Text.Trim()).ToArray(); Begin(t.Id, (put, stop) => Tools.Run(t.Id, a, put, stop)); }
        static float Toolbox(Graphics g, float x, float y, float w)
        {
            if (tool == null) { int n = Math.Max(1, (int)(w / (250 * S))); float cw = (w - (n - 1) * 12 * S) / n, ch = Tools.All.Max(t => Kit.TileHeight(g, cw, t.Hint, 70 * S, t.Name, 0)); for (int i = 0; i < Tools.All.Length; i++) { var t = Tools.All[i]; var r = Mir(new RectangleF(x + i % n * (cw + 12 * S), y + i / n * (ch + 12 * S), cw, ch), x, w); Kit.Tile(g, r, t.Icon, t.Name, t.Hint, "home", Hot(r), -1); Act(r, L.T(t.Name), () => Pick(t)); Ring(g, r, L.T(t.Name), Kit.CardRad); } return y + (Tools.All.Length + n - 1) / n * (ch + 12 * S); }
            var q = tool; string bk = L.T("Toolbox"); float bw = Draw.Measure(bk, Draw.fHead, 0).Width + 46 * S; var br = new RectangleF(L.IsRtl ? x + w - bw : x, y, bw, 36 * S); Kit.Back(g, "Toolbox", br.X, y, "home", Hot(br)); Act(br, "back", () => { tool = null; field = null; }); Ring(g, br, "back", 10 * S); y += 50 * S; T(g, L.T(q.Name), Draw.fBig, Theme.Ink, x, y, w); y += 30 * S; y += Tw(g, L.T(q.Hint), Draw.fBody, Theme.Sub, x + 2 * S, y, w) + 12 * S; float bx = x; var j = Of(q.Id); bool on = j != null && j.On;
            foreach (var f in boxes[q.Id]) { string lb = L.T(f.Hint); float fw = f.Hint == "Port" ? 110 * S : Math.Min(340 * S, w * 0.5f); if (bx + fw > x + w) { bx = x; y += 62 * S; } var r = Mir(new RectangleF(bx, y + 20 * S, fw, 38 * S), x, w); T(g, lb, Draw.fSmall, Theme.Sub, r.X, y, fw); string h = f.Hint; f.Hint = ""; Box(g, f, r); f.Hint = h; bx += fw + 10 * S; }
            string go = L.T(on ? "Stop" : "Run"); float gw = Math.Max(90 * S, Mw(go, Draw.fBtn) + 28 * S); if (bx + gw > x + w) { bx = x; y += 62 * S; } var gr = Mir(new RectangleF(bx, 0, gw, 1), x, w); Btn(g, go, gr.X, y + (boxes[q.Id].Length > 0 ? 22 * S : 0), !on, () => { if (on) Halt(q.Id); else Start(q); }, gw); if (j != null && !on && j.Rows.Count > 0) { string cp = L.T("Copy"); float cpw = Mw(cp, Draw.fBtn) + 28 * S; var cr = Mir(new RectangleF(bx + gw + 10 * S, 0, cpw, 1), x, w); Btn(g, cp, cr.X, y + (boxes[q.Id].Length > 0 ? 22 * S : 0), false, () => Copy(string.Join("\n", j.Rows.Select(r => r.Item2 + (r.Item3 == "" ? "" : ": " + r.Item3))))); } y += boxes[q.Id].Length > 0 ? 76 * S : 50 * S; return j == null ? y : Results(g, x, y, w, j);
        }
    }

    // the tools themselves are the engine program's (linux/Tools): the window starts "adeebometer ping 1.1.1.1 --live" as the user and shows each row as it comes
    static class Tools
    {
        public static readonly Tool[] All = {
            new Tool { Id = "ping", Name = "Ping", Hint = "Does it answer, and how fast?", Icon = "g:pulse", Words = "latency delay loss icmp", Asks = new[] { "Name or address|1.1.1.1" } },
            new Tool { Id = "trace", Name = "Trace route", Hint = "Every router on the way, and where it gets slow.", Icon = "g:route", Words = "traceroute hops mtr path", Asks = new[] { "Name or address|1.1.1.1" } },
            new Tool { Id = "speed_test", Name = "Speed test", Hint = "How fast your line is, and if it stays quick when full. Up to 500 MB.", Icon = "g:chart", Words = "speedtest bandwidth download upload mbps bufferbloat", Asks = new string[0], Waits = true },
            new Tool { Id = "wifi_nearby", Name = "Nearby Wi-Fi", Hint = "Every network around, how strong, and which channels are full.", Icon = "g:wifi", Words = "wireless scan channel ssid signal", Asks = new string[0] },
            new Tool { Id = "lookup", Name = "Look up a name", Hint = "Which addresses a name has, and how long that took.", Icon = "g:dns", Words = "dns nslookup dig resolve", Asks = new[] { "Name or address|adeebometer.com" } },
            new Tool { Id = "port", Name = "Is a port open?", Hint = "Tries to connect to one port, or a few.", Icon = "g:switch", Words = "tcp connect telnet firewall", Asks = new[] { "Name or address|", "Port|443" } },
            new Tool { Id = "website", Name = "Is a website up?", Hint = "Opens it once: every step timed, and its certificate.", Icon = "g:internet", Words = "http https tls certificate site", Asks = new[] { "Website|https://adeebometer.com" } },
            new Tool { Id = "addresses", Name = "My addresses", Hint = "Every adapter of this PC with its addresses.", Icon = "g:laptop", Words = "ip mac adapter interface gateway", Asks = new string[0] },
            new Tool { Id = "neighbours", Name = "Who is on my network?", Hint = "What this PC has talked to nearby, without scanning.", Icon = "g:cpe", Words = "arp neighbours devices lan", Asks = new string[0] },
            new Tool { Id = "subnet", Name = "Subnet calculator", Hint = "Network, range, mask and how many fit.", Icon = "g:calc", Words = "cidr mask ipv4 network", Asks = new[] { "Address / mask|192.168.1.10/24" } } };
        static string Engine { get { string e = Environment.GetEnvironmentVariable("AB_ENGINE"); return string.IsNullOrEmpty(e) ? "/usr/local/bin/adeebometer" : e; } }
        public static void Run(string id, string[] q, Action<int, string, string> put, CancellationToken stop)
        {
            if (q.Any(a => a == "")) { put(1, "Type a name or an address first", ""); return; } if (q.Any(a => a[0] == '-')) { put(1, "That is no address", q.First(a => a[0] == '-')); return; }
            var i = new ProcessStartInfo(Engine) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }; i.ArgumentList.Add(id); foreach (var a in q) i.ArgumentList.Add(a); i.ArgumentList.Add("--live"); int got = 0;
            Process p; try { p = Process.Start(i); } catch (System.ComponentModel.Win32Exception) { put(2, "The engine isn't installed", "Install both again from the same package."); return; }
            using (p) using (stop.Register(() => { try { p.Kill(); } catch (InvalidOperationException) { } }))
            {
                p.ErrorDataReceived += (o, e) => { }; p.BeginErrorReadLine(); string l; while ((l = p.StandardOutput.ReadLine()) != null)
                {
                    var d = Json.Parse(l) as Dictionary<string, object>; object v, n, t; if (d != null && d.TryGetValue("level", out v) && v is double && d.TryGetValue("name", out n) && d.TryGetValue("value", out t)) { put((int)(double)v, n as string ?? "", t as string ?? ""); got++; }
                }
                p.WaitForExit(2000); if (got == 0 && !stop.IsCancellationRequested) put(2, "The engine is older than this window", "Install both again from the same package.");
            }
        }
    }
}
