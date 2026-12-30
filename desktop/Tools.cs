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
    sealed class Tool { public string Id, Name, Hint, Icon, Words; public string[] Asks; public bool Waits; public string Secret = "", Group = "", In = "", Real = ""; }   /* In: its section in the Toolbox; Real: its name in the tools program, "" = the engine's own */
    sealed class Shelf { public string Id, Icon, Name, Hint; }
    static partial class Win
    {
        static Tool tool; static readonly Dictionary<string, Field[]> boxes = new Dictionary<string, Field[]>();
        sealed class Job { public List<Tuple<int, string, string, string>> Rows = new List<Tuple<int, string, string, string>>(); public string Status = ""; public bool On; public CancellationTokenSource Stop; public DateTime At; }
        static readonly Dictionary<string, Job> jobs = new Dictionary<string, Job>();
        static Job Of(string id) { lock (jobs) { Job j; return jobs.TryGetValue(id, out j) ? j : null; } }
        static void Begin(string id, Action<Job, Action<int, string, string, string>, CancellationToken> run)
        {
            lock (jobs) { Job o; if (jobs.TryGetValue(id, out o) && o.On) return; } var j = new Job { On = true, Stop = new CancellationTokenSource(), At = DateTime.Now }; lock (jobs) jobs[id] = j; Repaint();
            new Thread(() => { Action<int, string, string, string> put = (l, n, v, a) => { lock (jobs) { var c = new List<Tuple<int, string, string, string>>(j.Rows); c.Add(Tuple.Create(l, n, v, a)); j.Rows = c; } Repaint(); }; try { run(j, put, j.Stop.Token); if (j.Stop.IsCancellationRequested) put(3, "Stopped", "", ""); } catch (OperationCanceledException) { put(3, "Stopped", "", ""); } catch (Exception e) { if (e is OutOfMemoryException) throw; put(2, "It didn't work", e.Message, ""); } j.On = false; Repaint(); }) { IsBackground = true, Name = "tool" }.Start();
        }
        public static bool HaltAll() { bool any = false; lock (jobs) foreach (var j in jobs.Values) if (j.On) { any = true; j.Stop.Cancel(); } return any; }   /* the window closes: nothing it started goes on alone */
        static void Halt(string id) { var j = Of(id); if (j != null && j.On) j.Stop.Cancel(); }
        // a table a switch gave: its columns stand under each other only in letters of one width
        static bool Columns(Tuple<int, string, string, string> r) { return r.Item1 == 5 || r.Item3 == "" && r.Item1 >= 0 && r.Item2.TrimStart().Contains("   "); }
        static float Results(Graphics g, float x, float y, float w, Job j)
        {
            var rows = j.Rows.Any(r => r.Item1 == 8) ? j.Rows.Where(r => r.Item1 != 8).ToList() : j.Rows;   /* 8: only for Copy */ if (rows.Count == 0 || j.On && j.Status != "") { T(g, j.Status != "" ? j.Status : L.T("Running..."), Draw.fBody, Theme.Muted, x + 2 * S, y, w); y += 30 * S; if (rows.Count == 0) return y; } float nw = Math.Min(w * 0.38f, 250 * S), vw = w - nw - 76 * S;
            var hs = rows.Select(r => r.Item1 < 0 ? 38 * S : Columns(r) ? 24 * S : Math.Max(Draw.Measure(L.T(r.Item2), Draw.fBodyB, (int)nw).Height, (r.Item3 == "" ? 0 : Draw.Measure(r.Item3, Draw.fBody, (int)vw).Height) + (r.Item4 == "" ? 0 : Draw.Measure(L.T(r.Item4), Draw.fSmall, (int)vw).Height + 2 * S)) + 13 * S).ToArray(); Card(g, new RectangleF(x, y, w, hs.Sum() + 12 * S)); y += 6 * S;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i]; if (r.Item1 < 0) { string hn = L.T(r.Item2); float hw = Math.Min(w - 32 * S, Mw(hn, Draw.fHead) + 2); var ha = Mir(new RectangleF(x + 16 * S, 0, hw, 1), x, w); T(g, hn, Draw.fHead, Theme.Ink, ha.X, y + 11 * S, hw); if (r.Item3 != "" && w - hw > 80 * S) { ha = Mir(new RectangleF(x + 26 * S + hw, 0, w - 42 * S - hw, 1), x, w); T(g, r.Item3, Draw.fSmall, Theme.Muted, ha.X, y + 13 * S, ha.Width); } }
                else if (Columns(r)) { var st = g.Save(); g.IntersectClip(new RectangleF(x + 12 * S, y, w - 24 * S, hs[i])); using (var b = new SolidBrush(r.Item1 == 1 || r.Item1 == 2 ? Theme.LvText(r.Item1) : Theme.Ink)) g.DrawString(r.Item2, Draw.fMono, b, x + 14 * S, y + 4 * S); g.Restore(st); }
                else
                {
                    if (i > 0 && rows[i - 1].Item1 >= 0) using (var p = new Pen(Theme.Line2)) g.DrawLine(p, x + 16 * S, y, x + w - 16 * S, y); Draw.LvDot(g, r.Item1, L.IsRtl ? x + w - 28 * S : x + 18 * S, y + 11 * S, 10 * S, 10 * S); var a = Mir(new RectangleF(x + 38 * S, 0, nw, 1), x, w); Tw(g, L.T(r.Item2), Draw.fBodyB, Theme.Ink, a.X, y + 6 * S + Kit.Drop(Draw.fBody, Draw.fBodyB), nw);
                    a = Mir(new RectangleF(x + 46 * S + nw, 0, vw, 1), x, w); float vy = y + 6 * S; if (r.Item3 != "") vy += Tw(g, r.Item3, Draw.fBody, r.Item1 == 1 || r.Item1 == 2 ? Theme.LvText(r.Item1) : Theme.Sub, a.X, vy, vw) + 2 * S; if (r.Item4 != "") Tw(g, L.T(r.Item4), Draw.fSmall, Theme.Muted, a.X, vy, vw);
                }
                y += hs[i];
            }
            return y + 18 * S;
        }

        // ---------- What's wrong?
        static void Checkup()
        {
            Begin("checkup", (j, put4, stop) =>
            {
                Action<int, string, string> put = (a, b, c) => put4(a, b, c, "");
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
        static string shelf = "";
        static void Pick(Tool t)
        {
            tool = t; field = null; if (!boxes.ContainsKey(t.Id)) boxes[t.Id] = t.Asks.Select((a, i) => { var p = a.Split('|'); var f = new Field { Name = t.Id + i, Hint = p[0], Text = p.Length > 1 ? p[1] : "", Secret = i < t.Secret.Length && t.Secret[i] == '1' }; f.At = f.Text.Length; f.Enter = () => Start(t); return f; }).ToArray();
            if (t.Asks.Length > 0) Into(boxes[t.Id][0]); else if (!t.Waits) Start(t);   /* nothing to type: it just runs - but never 500 MB by itself */ float z; if (scroll.TryGetValue("toolbox", out z)) scroll["toolbox"] = 0; Repaint();
        }
        static void Start(Tool t) { var a = boxes[t.Id].Select(f => f.Secret ? f.Text : f.Text.Trim()).ToArray(); Begin(t.Id, (j, put, stop) => Tools.Run(t, a, s => { j.Status = s; Repaint(); }, put, stop)); }
        static float Tiles(Graphics g, float x, float y, float w, string head, float wide, float least, List<Tuple<string, string, string, Action>> l)
        {
            if (head != "") { T(g, head, Draw.fHead, Theme.Ink, x + 2 * S, y, w); y += 28 * S; } int n = Math.Max(1, (int)(w / (wide * S))); float cw = (w - (n - 1) * 12 * S) / n, ch = l.Max(t => Kit.TileHeight(g, cw, t.Item3, least * S, t.Item2, 0));
            for (int i = 0; i < l.Count; i++) { var t = l[i]; var r = Mir(new RectangleF(x + i % n * (cw + 12 * S), y + i / n * (ch + 12 * S), cw, ch), x, w); Kit.Tile(g, r, t.Item1, t.Item2, t.Item3, "home", Hot(r), -1); Act(r, L.T(t.Item2), t.Item4); Ring(g, r, L.T(t.Item2), Kit.CardRad); } return y + (l.Count + n - 1) / n * (ch + 12 * S) + 10 * S;
        }
        static float Toolbox(Graphics g, float x, float y, float w)
        {
            if (tool == null && shelf == "") { y = Tiles(g, x, y, w, L.T("Everyday"), 250, 70, Tools.All.Where(t => t.In == "").Select(t => Tuple.Create(t.Icon, t.Name, t.Hint, (Action)(() => Pick(t)))).ToList()); return Tiles(g, x, y, w, L.T("More tools"), 250, 70, Tools.Shelves.Select(s => Tuple.Create(s.Icon, s.Name, s.Hint, (Action)(() => { shelf = s.Id; scroll["toolbox"] = 0; Repaint(); }))).ToList()); }
            var sh = Tools.Shelves.FirstOrDefault(s => s.Id == (tool != null ? tool.In : shelf)); string bk = tool != null && sh != null ? sh.Name : "Toolbox"; float bw = Draw.Measure(L.T(bk), Draw.fHead, 0).Width + 46 * S; var br = new RectangleF(L.IsRtl ? x + w - bw : x, y, bw, 36 * S); Kit.Back(g, bk, br.X, y, "home", Hot(br)); Act(br, "back", () => Back()); Ring(g, br, "back", 10 * S); y += 50 * S;
            if (tool == null) { T(g, L.T(sh.Name), Draw.fBig, Theme.Ink, x, y, w); y += 30 * S; y += Tw(g, L.T(sh.Hint), Draw.fBody, Theme.Sub, x + 2 * S, y, w) + 16 * S; foreach (var q0 in Tools.All.Where(t => t.In == sh.Id).GroupBy(t => t.Group)) y = Tiles(g, x, y, w, L.T(q0.Key), 270, 52, q0.Select(t => Tuple.Create(t.Icon, t.Name, "", (Action)(() => Pick(t)))).ToList()); return y; }
            var q = tool; T(g, L.T(q.Name), Draw.fBig, Theme.Ink, x, y, w); y += 30 * S; if (q.Hint != "") y += Tw(g, L.T(q.Hint), Draw.fBody, Theme.Sub, x + 2 * S, y, w); y += 12 * S; float bx = x; var j = Of(q.Id); bool on = j != null && j.On; var bs = boxes[q.Id];
            // a box: its name above it, an example inside while it is empty
            foreach (var f in bs) { int cut = f.Hint.IndexOf(" - ", StringComparison.Ordinal); string lb = L.T(cut > 0 ? f.Hint.Substring(0, cut) : f.Hint), eg = cut > 0 ? L.T(f.Hint.Substring(cut + 3)) : ""; float fw = f.Hint == "Port" ? 110 * S : bs.Length > 2 ? Math.Min(w, Math.Max(200 * S, (w - 20 * S) / 2)) : Math.Min(340 * S, w * 0.5f); if (bx > x && bx + fw > x + w) { bx = x; y += 62 * S; } var r = Mir(new RectangleF(bx, y + 20 * S, fw, 38 * S), x, w); T(g, lb, Draw.fSmall, Theme.Sub, r.X, y, fw); string h = f.Hint; f.Hint = eg; Box(g, f, r); f.Hint = h; bx += fw + 10 * S; }
            string go = L.T(on ? "Stop" : "Run"); float gw = Math.Max(90 * S, Mw(go, Draw.fBtn) + 28 * S); if (bx > x && bx + gw + 100 * S > x + w) { bx = x; y += 62 * S; } bool side = bs.Length > 0 && bx > x; if (bs.Length > 0 && bx == x) y += 6 * S; var gr = Mir(new RectangleF(bx, 0, gw, 1), x, w); Btn(g, go, gr.X, y + (side ? 22 * S : 0), !on, () => { if (on) Halt(q.Id); else Start(q); }, gw);
            if (j != null && !on && j.Rows.Count > 0) { string cp = L.T("Copy"); float cpw = Mw(cp, Draw.fBtn) + 28 * S; var cr = Mir(new RectangleF(bx + gw + 10 * S, 0, cpw, 1), x, w); Btn(g, cp, cr.X, y + (side ? 22 * S : 0), false, () => Copy(string.Join("\n", j.Rows.Select(r => r.Item2 + (r.Item3 == "" ? "" : ": " + r.Item3) + (r.Item4 == "" ? "" : "  (" + r.Item4 + ")"))))); } y += side ? 76 * S : 50 * S; return j == null ? y : Results(g, x, y, w, j);
        }
        internal static bool Shelve(string s) { if (!Tools.Shelves.Any(x => x.Id == s)) return false; tool = null; shelf = s; return true; }
        internal static bool Back() { if (tool == null && shelf == "") return false; if (tool != null) { shelf = tool.In; tool = null; } else shelf = ""; field = null; scroll["toolbox"] = 0; Repaint(); return true; }
    }

    // the tools themselves are the engine program's (linux/Tools): the window starts "adeebometer ping 1.1.1.1 --live" as the user and shows each row as it comes
    static class Tools
    {
        static readonly Tool[] Own = {
            new Tool { Id = "ping", Name = "Ping", Hint = "Does it answer, and how fast?", Icon = "g:pulse", Words = "latency delay loss icmp", Asks = new[] { "Name or address|1.1.1.1" } },
            new Tool { Id = "trace", Name = "Trace route", Hint = "Every router on the way, and where it gets slow.", Icon = "g:route", Words = "traceroute hops mtr path", Asks = new[] { "Name or address|1.1.1.1" } },
            new Tool { Id = "speed_test", Name = "Speed test", Hint = "How fast your line is, and if it stays quick when full. Up to 500 MB.", Icon = "g:chart", Words = "speedtest bandwidth download upload mbps bufferbloat", Asks = new string[0], Waits = true },
            new Tool { Id = "wifi_nearby", Name = "Nearby Wi-Fi", Hint = "Every network around, how strong, and which channels are full.", Icon = "g:wifi", Words = "wireless scan channel ssid signal", Asks = new string[0] },
            new Tool { Id = "website", Name = "Is a website up?", Hint = "Opens it once: every step timed, and its certificate.", Icon = "g:internet", Words = "http https tls certificate site", Asks = new[] { "Website|https://adeebometer.com" } },
            new Tool { Id = "addresses", Name = "My addresses", Hint = "Every adapter of this PC with its addresses.", Icon = "g:laptop", Words = "ip mac adapter interface gateway", Asks = new string[0] } };
        public static readonly List<Shelf> Shelves = new List<Shelf>(); public static readonly Tool[] All = Load();
        // the Windows app's own tools (desktop/tools): list.txt says which and where, names.txt what they are called and ask
        static Tool[] Load()
        {
            var names = Knowledge.File("names").Split('\n').Select(l => l.TrimEnd('\r').Split('\t')).Where(f => f.Length == 4).ToDictionary(f => f[0]); var l2 = new List<Tool>(Own); Shelf s = null; string g = ""; foreach (var raw in Knowledge.File("list").Split('\n'))
            {
                string l = raw.Trim(); if (l == "" || l[0] == '#') continue; if (l[0] == '=') { var p = l.Substring(1).Split('|'); s = new Shelf { Id = p[1].Trim(), Icon = p[0].Trim(), Name = p[1].Trim(), Hint = p[2].Trim() }; Shelves.Add(s); continue; } if (l[0] == '+') { g = l.Substring(1).Trim(); continue; }
                foreach (var id in l.Split(' ')) { var f = names[id]; l2.Add(new Tool { Id = "w:" + id, Real = id, Name = f[1], Hint = "", Icon = s.Icon, Words = id, In = s.Id, Group = g, Asks = f[2] == "" ? new string[0] : f[2].Split('|'), Secret = f[3] }); }
            }
            return l2.ToArray();
        }
        internal static string More { get { string e = Environment.GetEnvironmentVariable("AB_TOOLS"); return string.IsNullOrEmpty(e) ? "/usr/local/lib/adeebometer/adeebometer-tools" : e; } }
        static string Engine { get { string e = Environment.GetEnvironmentVariable("AB_ENGINE"); return string.IsNullOrEmpty(e) ? "/usr/local/bin/adeebometer" : e; } }
        // stop, please: a tool then says what it measured so far. One that doesn't listen is ended after 4 seconds
        [System.Runtime.InteropServices.DllImport("libc")] static extern int kill(int pid, int signal);
        static void Ask(Process p) { try { kill(p.Id, 15); } catch (InvalidOperationException) { return; } ThreadPool.QueueUserWorkItem(delegate { try { if (!p.WaitForExit(4000)) p.Kill(true); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }); }
        // one whole answer of the engine's program, as it is
        public static string Whole(string id, CancellationToken stop) { var i = new ProcessStartInfo(Engine) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }; i.ArgumentList.Add(id); i.ArgumentList.Add("--json"); try { using (var p = Process.Start(i)) using (stop.Register(() => Ask(p))) { p.BeginErrorReadLine(); return p.StandardOutput.ReadToEnd(); } } catch (System.ComponentModel.Win32Exception) { return ""; } }
        // Network Lab's page with a drawing of this network in it; "" or what went wrong
        public static string Lab(string v, string file, string wifi, Action<string> status, CancellationToken stop)
        {
            var i = new ProcessStartInfo(More) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true }; foreach (var a in new[] { "lab", v == "" ? "-" : v, file }) i.ArgumentList.Add(a); try { using (var p = Process.Start(i)) using (stop.Register(() => Ask(p))) { p.BeginErrorReadLine(); try { p.StandardInput.Write(wifi); p.StandardInput.Close(); } catch (IOException) { } string o = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); return p.ExitCode == 0 ? "" : o == "" ? "it ended with " + p.ExitCode : o; } } catch (System.ComponentModel.Win32Exception) { return "the tools aren't installed"; }
        }
        public static void Run(Tool w, string[] q, Action<string> status, Action<int, string, string, string> put, CancellationToken stop)
        {
            bool more = w.Real != ""; if (!more && q.Any(a => a == "")) { put(1, "Type a name or an address first", "", ""); return; } if (!more && q.Any(a => a[0] == '-')) { put(1, "That is no address", q.First(a => a[0] == '-'), ""); return; }
            var i = new ProcessStartInfo(more ? More : Engine) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, WorkingDirectory = "/" }; if (more) { i.ArgumentList.Add("run"); i.ArgumentList.Add(w.Real); } else { i.ArgumentList.Add(w.Id); foreach (var a in q) i.ArgumentList.Add(a); i.ArgumentList.Add("--live"); } int got = 0;
            Process p; try { p = Process.Start(i); } catch (System.ComponentModel.Win32Exception) { put(2, more ? "This tool isn't installed" : "The engine isn't installed", "Install both again from the same package.", ""); return; }
            using (p) using (stop.Register(() => Ask(p)))
            {
                p.ErrorDataReceived += (o, e) => { }; p.BeginErrorReadLine(); string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                try { if (more) p.StandardInput.Write(Json.Write(q.Select(a => (object)(a.StartsWith("~/", StringComparison.Ordinal) ? home + a.Substring(1) : a)).ToList())); p.StandardInput.Close(); } catch (IOException) { }   /* the boxes go in here, never on the command line: another user could read a password there */
                string l; while ((l = p.StandardOutput.ReadLine()) != null)
                {
                    var d = Json.Parse(l) as Dictionary<string, object>; if (d == null) continue; Func<string, string> s = k => { object o; return d.TryGetValue(k, out o) ? o as string ?? "" : ""; }; object v; if (d.ContainsKey("status")) status(s("status")); else if (d.TryGetValue("level", out v) && v is double) { put((int)(double)v, s("name"), s("value"), s("advice")); got++; }
                }
                p.WaitForExit(2000); status(""); if (got == 0 && !stop.IsCancellationRequested) put(2, "The engine is older than this window", "Install both again from the same package.", "");
            }
        }
    }
}
