// AdeeboMeter's window on Linux - the pages that read this PC itself (Here.cs): they work without the engine too. Laid out as in the Windows app.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;

namespace AdeeboMeter
{
    static partial class Win
    {
        static readonly HashSet<string> Alone = new HashSet<string> { "settings", "toolbox", "hw", "procs", "apps", "startup", "sumsec", "security", "conn", "log", "dest", "shell", "lab", "learn", "terms", "games", "wrong", "privacy", "world", "gamer", "stream", "trade", "ai" };   /* they need no engine */
        static readonly HashSet<string> Moving = new HashSet<string> { "procs", "conn", "privacy" };   /* read again every few seconds while open, never otherwise */
        static float Wait(Graphics g, float x, float y, float w) { T(g, L.T("Checking..."), Draw.fBody, Theme.Muted, x + 2 * S, y, w); return y + 40 * S; }
        static float Line(Graphics g, float x, float y, float w, string s) { return y + Tw(g, s, Draw.fBody, Theme.Sub, x + 2 * S, y, w - 4 * S) + 14 * S; }

        // a section's first page: one line for each thing in it, the ones that need a look in colour
        static float Summary(Graphics g, float x, float y, float w, string of)
        {
            var l = new List<Row>(); var sums = of == "sec" ? null : Sums(); if (of == "net")
            {
                l.Add(sums[0]); var s = Break(); var bad = s.FirstOrDefault(r => r.Lv == 2) ?? s.FirstOrDefault(r => r.Lv == 1); l.Add(new Row { Lv = bad == null ? s.All(r => r.Lv == 0) ? 0 : 3 : bad.Lv, Icon = "route", Head = bad != null ? bad.Head : L.T(s.All(r => r.Lv == 0) ? "Every part of the way answers." : "Not measured yet."), Line = L.T("Where's the break?"), Go = () => Go("break") }); sums[2].Line = L.T("Outages"); l.Add(sums[2]);
                string ssid = D.S("status.network.wifi_name"); double sig = D.N("status.network.wifi_signal_pct"); bool wifi = D.S("status.network.kind") == "Wi-Fi"; l.Add(new Row { Lv = !wifi ? 3 : sig < 40 ? 1 : 0, Icon = wifi ? "wifi" : "g:switch", Head = wifi ? ssid + "  " + Pct(sig) : L.T("This PC isn't on Wi-Fi."), Line = L.T("Your Wi-Fi"), Go = () => Go("link") });
            }
            else if (of == "pc")
            {
                l.Add(sums[1]); var root = D.Ls("device.storage").OrderByDescending(o => Now.Get(o, "level") as double? ?? 0).ThenBy(o => Now.Get(o, "mount") as string == "/" ? 0 : 1).FirstOrDefault(); if (root != null) l.Add(new Row { Lv = (int)(Now.Get(root, "level") as double? ?? 0), Icon = "disk", Head = string.Format(L.T("{0} free of {1}"), Gb(Now.Get(root, "free_gb") as double? ?? double.NaN), Gb(Now.Get(root, "size_gb") as double? ?? double.NaN)), Line = L.T("My storage") + "  ·  " + Now.Get(root, "mount"), Go = () => Go("storage") });
                int f = D.Ls("device.services.failed").Count + D.Ls("device.services.restarting").Count; double sec = D.N("device.updates.security"); l.Add(new Row { Lv = f > 0 ? 2 : sec > 0 || D.B("device.updates.restart_needed") ? 1 : D.B("device.services.known") ? 0 : 3, Icon = "tool", Head = f == 1 ? L.T("One service has trouble.") : f > 1 ? L.F("{0} services have trouble.", f.ToString(C)) : sec == 1 ? L.T("One security update is waiting.") : sec > 0 ? L.F("{0} security updates are waiting.", Num(sec)) : D.B("device.updates.restart_needed") ? L.T("A restart is needed.") : L.T(D.B("device.services.known") ? "Every service works." : "Services can't be read here."), Line = L.T("Services and updates"), Go = () => Go("services") });
                var top = Procs(); if (top != null && top.Count > 0) { var t = top.OrderByDescending(a => a.Mem).First(); l.Add(new Row { Lv = 3, Icon = "app", Head = L.F("{0} uses the most memory: {1}", t.Name, Here.Size(t.Mem)), Line = L.T("What's running"), Go = () => Go("procs") }); }
            }
            else
            {
                var c = SafeNow(); int lv = SafeLevel(c); l.Add(new Row { Lv = lv, Icon = "shield", Head = c == null ? L.T("Checking...") : Verdict(c), Line = L.T("Checkup"), Go = () => Go("security") }); var t = TalksNow(); if (t != null) { int n = t.Where(z => Out(z) && Here.Far(z.There)).Select(z => z.App != "" ? z.App : z.User).Distinct().Count(), d = Here.Doors(t).Count; l.Add(new Row { Lv = 3, Icon = "link", Head = n == 1 ? L.T("One program talks to the internet now.") : L.F("{0} programs talk to the internet now.", n.ToString(C)), Line = L.T("Connections"), Go = () => { talk = "out"; Go("conn"); } }); l.Add(new Row { Lv = 3, Icon = "lock", Head = d == 0 ? L.T("No door is open to your network.") : d == 1 ? L.T("One door is open to your network.") : L.F("{0} doors are open to your network.", d.ToString(C)), Line = L.T("Connections"), Go = () => { talk = "in"; Go("conn"); } }); }
            }
            return Rows(g, x, y, w, l);
        }

        // ---------- My Internet
        static List<Row> Break()
        {
            string kind = D.S("status.network.kind"); bool none = D.S("status.network.gateway") == "" && !D.B("status.network.vpn"); double sig = D.N("status.network.wifi_signal_pct"); bool wifi = kind == "Wi-Fi"; var l = new List<Row> { new Row { Lv = none ? 2 : wifi && sig < 40 ? 1 : 0, Icon = wifi ? "g:wifi" : "g:switch", Head = L.T(none ? "Not connected" : "Connected"), Line = L.T(wifi ? "Wi-Fi" : "Connection") + (wifi && !double.IsNaN(sig) ? "  ·  " + Pct(sig) : "") } };
            foreach (var p in new[] { new[] { "home_network", "Your router", "g:cpe" }, new[] { "provider", "Your provider", "g:tower" }, new[] { "names", "Name lookups", "g:book" }, new[] { "internet", "The internet", "g:internet" } }) { int lv = none ? 3 : D.Lv("status.path." + p[0] + ".level"); string s = none ? "" : Say.It(D.S("status.path." + p[0] + ".says")); l.Add(new Row { Lv = lv, Icon = p[2], Head = L.T(p[1]) + ":  " + L.T(lv == 0 ? "Fine" : lv == 1 ? "Slow" : lv == 2 ? "Problem" : "not measured"), Line = s }); } return l;
        }
        static float Broken(Graphics g, float x, float y, float w)
        {
            var l = Break(); int at = l.FindIndex(r => r.Lv == 2); y = Line(g, x, y, w, at < 0 ? L.T(l.All(r => r.Lv == 0) ? "Every part of the way answers." : l.Any(r => r.Lv == 1) ? "The way is open, but a part of it is slow." : "Not every part could be measured yet.") : L.T("The way is broken at the first red one. What stands after it can't be reached either.")); y = Rows(g, x, y, w, l) - 4 * S; return Run(g, x, y, w, "break", "Check now", () => Begin("break", (j, put, stop) =>
            {
                put(-1, "Asked just now", "", ""); foreach (var h in new[] { "cloudflare.com", "google.com", "wikipedia.org" }) { stop.ThrowIfCancellationRequested(); double dns, tcp; string ip, bad = Reach(h, 443, out dns, out tcp, out ip); put(bad != "" ? 2 : dns > 300 || tcp > 400 ? 1 : 0, h, bad != "" ? bad : "found in " + Num(dns) + " ms, connected in " + Num(tcp) + " ms", ""); }
                put(-1, "The way there, router by router", "", ""); Tools.Run(Tools.All.First(t => t.Id == "trace"), new[] { "1.1.1.1" }, s => { j.Status = s; Repaint(); }, put, stop);
            }));
        }
        // a button that starts something, Stop while it runs, and what it found below
        static float Run(Graphics g, float x, float y, float w, string id, string name, Action go) { var j = Of(id); bool on = j != null && j.On; string t = L.T(on ? "Stop" : name); float bw = Mw(t, Draw.fBtn) + 28 * S; Btn(g, t, L.IsRtl ? x + w - bw : x, y, !on, () => { if (on) Halt(id); else go(); }); y += 50 * S; return j == null ? y : Results(g, x, y, w, j); }
        static readonly Tool Far = new Tool { Id = "dest", Real = "dest", Name = "Check a destination", Hint = "", Icon = "dest", Words = "", Asks = new[] { "Website, name or address|" } }; static Field far;
        static float Destination(Graphics g, float x, float y, float w)
        {
            Action go = () => { string a = far.Text.Trim(); if (a == "") return; walk.Clear(); Begin("dest", (j, put, stop) => Tools.Run(Far, new[] { a, "journey" }, s => { j.Status = s; Repaint(); }, (lv, n, v, z) => { if (n != "!journey") put(lv, n, v, z); else if (!stop.IsCancellationRequested) walk.Put(AdeeboMeter.Whole.Take(Json.Parse(v) as Dictionary<string, object>)); }, stop)); }; if (far == null) far = new Field { Name = "dest" }; far.Enter = go; far.Hint = "example.com"; y = Line(g, x, y, w, L.T("Its name, the way there, its door and its certificate - each step checked, and what stops it.")); float fw = Math.Min(360 * S, w - 130 * S); Box(g, far, Mir(new RectangleF(x, y, fw, 38 * S), x, w)); var j2 = Of("dest"); bool on = j2 != null && j2.On; string t = L.T(on ? "Stop" : "Check"); float bw = Math.Max(90 * S, Mw(t, Draw.fBtn) + 28 * S); var r = Mir(new RectangleF(x + fw + 10 * S, 0, bw, 1), x, w); Btn(g, t, r.X, y + 2 * S, !on, () => { if (on) Halt("dest"); else go(); }, bw); y += 56 * S; return j2 == null ? y : Walked(g, j2, x, y, w);
        }
        static float WifiPage(Graphics g, float x, float y, float w)
        {
            string ssid = D.S("status.network.wifi_name"); double sig = D.N("status.network.wifi_signal_pct"), gw = D.N("status.measured.router_ms"); if (D.S("status.network.kind") != "Wi-Fi") y = Rows(g, x, y, w, new List<Row> { new Row { Lv = 3, Icon = "g:switch", Head = L.T("This PC isn't on Wi-Fi."), Line = D.S("status.network.kind") } }) - 4 * S;
            else { var f = new List<string[]> { new[] { "Wi-Fi", ssid == "" ? "-" : ssid }, new[] { "Wi-Fi signal", Pct(sig), "bar", Num(double.IsNaN(sig) ? 0 : sig), sig < 40 ? "1" : "0" } }; if (!double.IsNaN(gw)) f.Add(new[] { "Your router", Ms(gw) }); if (sig < 40) f.Add(new[] { "Weak", L.T("Move closer to the router, or use a cable.") }); y = Facts(g, x, y, w, "Your Wi-Fi", f); }
            return Run(g, x, y, w, "wifi_nearby", "Look around", () => Begin("wifi_nearby", (j, put, stop) => Tools.Run(Tools.All.First(t => t.Id == "wifi_nearby"), new string[0], s => { j.Status = s; Repaint(); }, put, stop)));
        }

        // ---------- My PC
        static float Hardware(Graphics g, float x, float y, float w) { var l = Got("hw", Here.Parts, 10); if (l == null) return Wait(g, x, y, w); foreach (var c in l) y = Facts(g, x, y, w, c.Key, c.Value); return y; }
        static List<Here.App> Procs() { return Got("procs", Here.Running, Tab == "procs" ? 2.5 : 60); }
        static string sort = "cpu";
        static float Running(Graphics g, float x, float y, float w)
        {
            if (oneProg != "") return OneProg(g, x, y, w); y = Pills(g, x, y, w, new[] { new[] { "cpu", L.T("Processor") }, new[] { "mem", L.T("Memory") } }, sort, s => { sort = s; Repaint(); }); var l = Procs(); if (l == null) return Wait(g, x, y, w); double all = D.N("health.memory_pct"); var show = (sort == "cpu" ? l.OrderByDescending(a => Math.Round(a.Cpu, 1)).ThenByDescending(a => a.Mem) : l.OrderByDescending(a => a.Mem)).Take(40).ToList(); double top = Math.Max(1, show.Max(a => a.Mem)); float rh = 34 * S, cw = 92 * S, nw = Math.Max(120 * S, w - 2 * cw - 190 * S); bool bars = w - 2 * cw - 190 * S >= 120 * S; if (!bars) nw = Math.Max(60 * S, w - 2 * cw - 40 * S);
            Card(g, new RectangleF(x, y, w, 42 * S + show.Count * rh)); Func<float, float, RectangleF> col = (at, wd) => Mir(new RectangleF(x + at, 0, wd, 1), x, w); var a1 = L.IsRtl ? StringAlignment.Near : StringAlignment.Far; var c1 = col(w - 2 * cw - 16 * S, cw); var c2 = col(w - cw - 16 * S, cw); var cn = col(16 * S, nw); var cb = col(w - 2 * cw - 140 * S, 110 * S);
            T(g, L.T("Programs") + "  " + l.Count.ToString(C), Draw.fSmall, Theme.Sub, cn.X, y + 11 * S, cn.Width); T(g, L.T("Processor"), Draw.fSmall, Theme.Sub, c1.X, y + 11 * S, cw, StringAlignment.Far); T(g, L.T("Memory"), Draw.fSmall, Theme.Sub, c2.X, y + 11 * S, cw, StringAlignment.Far); y += 36 * S;
            foreach (var p in show) { string pn = p.Name; var pr = new RectangleF(x + 6 * S, y + 1, w - 12 * S, rh - 1); if (pn != "Linux itself") { if (Hot(pr)) Theme.Fill(g, pr, 8 * S, Theme.RowHot); Act(pr, pn, () => { oneProg = pn; scroll["procs"] = 0; Repaint(); }); Ring(g, pr, pn, 8 * S); } using (var pen = new Pen(Theme.Line2)) g.DrawLine(pen, x + 16 * S, y, x + w - 16 * S, y); T(g, (p.Name == "Linux itself" ? L.T(p.Name) : p.Name) + (p.Count > 1 ? "  ×" + p.Count.ToString(C) : ""), Draw.fBodyB, Theme.Ink, cn.X, y + 8 * S, cn.Width); if (bars) Bar(g, new RectangleF(cb.X, y + 14 * S, cb.Width, 6 * S), sort == "cpu" ? p.Cpu : 100 * p.Mem / top, 0); T(g, p.Cpu.ToString("0.0", C) + "%", Draw.fBody, p.Cpu >= 25 ? Theme.Ink : Theme.Sub, c1.X, y + 8 * S, cw, StringAlignment.Far); T(g, p.Mem < 1 ? "-" : Here.Size(p.Mem), Draw.fBody, Theme.Sub, c2.X, y + 8 * S, cw, StringAlignment.Far); y += rh; } y += 12 * S; return Line(g, x, y, w, L.T("Processor: the share of the whole PC. Memory: only what is the program's own."));
        }
        static float SysLog(Graphics g, float x, float y, float w)
        {
            var l = Got("log", () => { string n; var r = Here.Log(out n); return Tuple.Create(r, n); }, 60); if (l == null) return Wait(g, x, y, w); y = Line(g, x, y, w, L.T("Errors Linux wrote down since the start, the newest first. Many are harmless: look here when something is wrong.")); if (l.Item2 == "slow") return Rows(g, x, y, w, new List<Row> { new Row { Lv = 3, Icon = "time", Head = L.T("The system's log didn't answer in 15 seconds.") } }); if (l.Item2 == "none") return Rows(g, x, y, w, new List<Row> { new Row { Lv = 3, Icon = "time", Head = L.T("The system's log can't be read here.") } });
            if (l.Item1.Count == 0) y = Rows(g, x, y, w, new List<Row> { new Row { Lv = l.Item2 == "" ? 0 : 3, Icon = "time", Head = L.T("No error since the start.") } }) - 4 * S; else { var j = new Job(); foreach (var e in l.Item1.Take(60)) j.Rows.Add(Tuple.Create(3, e[0] + (e[1] == "1" ? "" : "  ×" + e[1]), e[2], e[3])); y = Results(g, x, y, w, j); } if (l.Item2.Contains("many")) y = Line(g, x, y, w, L.T("Only the newest 500 errors are read.")); if (l.Item2.StartsWith("part", StringComparison.Ordinal)) y = Line(g, x, y, w, L.T("Only your own part of the log is open to you. For all of it: sudo usermod -aG adm $USER, then sign in again.")); return y;
        }

        // ---------- My Apps
        static float AllApps(Graphics g, float x, float y, float w)
        {
            if (oneApp != null) return OneApp(g, x, y, w); var l = Got("apps", () => Here.Apps(L.Code), 120); if (l == null) return Wait(g, x, y, w); var n = Got("pkgs", () => Tuple.Create(Here.Packages(), Here.Lately()), 120); y = Line(g, x, y, w, L.F("{0} apps", l.Count.ToString(C)) + (n != null && n.Item1 > 0 ? "  ·  " + L.F("{0} packages in all", n.Item1.ToString(C)) : "")); if (l.Count == 0) Kit.Empty(g, x, y, w, "app", "home", "Nothing here yet", "", null);
            if (n != null && n.Item2.Count > 0) { var j = new Job(); j.Rows.Add(Tuple.Create(-1, "Changed lately", "", "")); foreach (var e in n.Item2.Take(6)) j.Rows.Add(Tuple.Create(3, e[1], e[2] + "  " + e[3], e[0])); y = Results(g, x, y, w, j); }
            if (l.Count > 0) { int cols = w > 620 * S ? 2 : 1; float rh = 46 * S, cw = (w - 32 * S - (cols - 1) * 20 * S) / cols; int rows = (l.Count + cols - 1) / cols; Card(g, new RectangleF(x, y, w, rows * rh + 16 * S)); y += 8 * S; for (int i = 0; i < l.Count; i++) { float ry = y + i % rows * rh; if (ry + oy > view.Bottom || ry + rh + oy < view.Y) continue; var r = Mir(new RectangleF(x + 16 * S + i / rows * (cw + 20 * S), ry, cw, rh), x, w); var one = l[i]; var hr = RectangleF.Inflate(r, 8 * S, 0); if (Hot(hr)) Theme.Fill(g, hr, 8 * S, Theme.RowHot); Act(hr, one[0], () => { oneApp = one; scroll["apps"] = 0; Repaint(); }); Ring(g, hr, one[0], 8 * S); string from = l[i][2] == "system" ? "" : l[i][2]; float fw = from == "" ? 0 : Mw(from, Draw.fTiny) + 8 * S; T(g, l[i][0], Draw.fBodyB, Theme.Ink, L.IsRtl ? r.X + fw : r.X, ry + 5 * S, cw - fw); if (from != "") T(g, from, Draw.fTiny, Theme.Muted, L.IsRtl ? r.X : r.Right - fw, ry + 8 * S, fw, L.IsRtl ? StringAlignment.Near : StringAlignment.Far); T(g, l[i][1], Draw.fSmall, Theme.Sub, r.X, ry + 23 * S, cw); } y += rows * rh + 20 * S; } return y;
        }
        static float Startup(Graphics g, float x, float y, float w)
        {
            var l = Got("startup", () => Here.Starts(L.Code, Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? ""), 60); if (l == null) return Wait(g, x, y, w); foreach (var k in new[] { new[] { "app", "Apps that open when you sign in" }, new[] { "service", "Services that start with this PC" } }) { var q = l.Where(e => e[0] == k[0]).ToList(); var j = new Job(); j.Rows.Add(Tuple.Create(-1, k[1], "", "")); if (q.Count == 0) j.Rows.Add(Tuple.Create(3, "none", "", "")); foreach (var e in q) j.Rows.Add(Tuple.Create(3, e[1], e[2], "")); y = Results(g, x, y, w, j); } return y;
        }

        // ---------- My Security
        static List<Tuple<int, string, string, string>> SafeNow() { bool wait = D.Trouble == "wait" && D.At == DateTime.MinValue; if (wait) return null; double age = D.N("device.updates.list_age_days"), s = D.N("device.updates.security"), n = D.N("device.updates.waiting"); bool k = D.Trouble == "" && D.B("device.updates.known"), r = D.B("device.updates.restart_needed"); return Got("safe" + k + s + r + (age > 14), () => Here.Safe(s, n, age, k, r), Tab == "security" ? 30 : 600); }
        static int SafeLevel(List<Tuple<int, string, string, string>> c) { return c == null ? 3 : c.Any(r => r.Item1 == 2) ? 2 : c.Any(r => r.Item1 == 1) ? 1 : Dark(c) ? 3 : 0; }
        static bool Dark(List<Tuple<int, string, string, string>> c) { return c.Any(r => r.Item1 == 3 && r.Item3.StartsWith("can't", StringComparison.Ordinal)); }   /* something that matters couldn't be read: that is no green */
        static string Verdict(List<Tuple<int, string, string, string>> c) { int n = c.Count(r => r.Item1 == 1 || r.Item1 == 2); return n == 0 ? L.T(Dark(c) ? "Nothing risky found in what could be read." : "Nothing risky found.") : n == 1 ? L.T("One thing is worth a look.") : L.F("{0} things are worth a look.", n.ToString(C)); }
        static float Secure(Graphics g, float x, float y, float w)
        {
            var c = SafeNow(); if (c == null) return Wait(g, x, y, w); y = Rows(g, x, y, w, new List<Row> { new Row { Lv = SafeLevel(c), Icon = "shield", Head = Verdict(c) } }) - 4 * S; y = Line(g, x, y, w, L.T("It looks for known risks. No check can prove a PC is safe.")); var j = new Job(); j.Rows.AddRange(c); return Results(g, x, y, w, j);
        }
        static string talk = "out";
        static List<Here.Talk> TalksNow() { return Got("conn", Here.Talks, Tab == "conn" ? 4.5 : 60); }
        static bool Out(Here.Talk t) { return !t.Listens && !IPAddress.IsLoopback(t.There) && !t.There.Equals(IPAddress.Any) && !t.There.Equals(IPAddress.IPv6Any); }
        static float Connections(Graphics g, float x, float y, float w)
        {
            y = Pills(g, x, y, w, new[] { new[] { "out", L.T("Talking now") }, new[] { "in", L.T("Open doors") } }, talk, s => { talk = s; Repaint(); }); var l = TalksNow(); if (l == null) return Wait(g, x, y, w); var j = new Job(); Func<Here.Talk, string> who = t => t.App != "" ? t.App : t.User + "'s program";
            if (talk == "out") foreach (var a in l.Where(Out).GroupBy(who).OrderByDescending(q => q.Count())) { var to = a.GroupBy(t => t.There + "|" + t.To).Select(q => q.First().There + (q.First().To > 0 ? "  :" + q.First().To.ToString(C) : "") + (Here.PortName(q.First().To) == "" ? "" : "  " + Here.PortName(q.First().To)) + (q.Count() > 1 ? "  ×" + q.Count().ToString(C) : "")).ToList(); j.Rows.Add(Tuple.Create(3, a.Key + (a.Count() > 1 ? "  ×" + a.Count().ToString(C) : ""), string.Join("\n", to.Take(6)), to.Count > 6 ? "+" + (to.Count - 6).ToString(C) + " more" : "")); }
            else { var d = Here.Doors(l); if (d.Count > 0) j.Rows.Add(Tuple.Create(-1, "Open to your network", "", "")); foreach (var t in d) j.Rows.Add(Tuple.Create(3, t.Port.ToString(C) + " " + t.Proto, who(t) + (Here.PortName(t.Port) == "" ? "" : "  ·  " + Here.PortName(t.Port)), "")); var own = l.Where(t => t.Listens && t.Proto == "TCP" && IPAddress.IsLoopback(t.Here)).GroupBy(t => t.Port).Select(q => q.First()).OrderBy(t => t.Port).ToList(); if (own.Count > 0) j.Rows.Add(Tuple.Create(-1, "Only for this PC itself", "", "")); foreach (var t in own.Take(30)) j.Rows.Add(Tuple.Create(0, t.Port.ToString(C) + " " + t.Proto, who(t) + (Here.PortName(t.Port) == "" ? "" : "  ·  " + Here.PortName(t.Port)), "")); }
            if (j.Rows.Count == 0) { Kit.Empty(g, x, y, w, "link", "home", "Nothing here yet", "", null); return y + 110 * S; } y = Results(g, x, y, w, j); return Line(g, x, y, w, L.T("Programs of other users are shown by the user's name: Linux doesn't tell more without root."));
        }
    }
}
