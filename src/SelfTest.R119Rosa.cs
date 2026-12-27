using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 1.1.9: what a 68-year-old with a bad line ran into (Rosa, 21 Dec) - one check per finding
    static partial class SelfTest
    {
        static partial void R119RosaTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            Func<double, double, double, double, Monitor> mon = (cpu, mem, gw, net) =>
            {
                var x = new Monitor(); lock (x.L) { x.AdapterKind = "LAN"; x.Adapter = "Ethernet"; x.Gateway = "192.0.2.1"; x.NetTarget = "192.0.2.2"; x.GwEverReplied = true; }
                x.Latest = new Snap { LossPct = double.IsNaN(net) ? 100 : 0, Mem = mem };
                for (int i = 0; i < 20; i++) { x.Cpu.Add(cpu); x.Dns.Add(20); x.Up.Add(0.1); x.Down.Add(1); x.GwPing.Add(gw); x.NetPing.Add(net); }
                return x;
            };
            T("r119 rosa: a busy PC never stands in for the internet check", () =>
            {
                var bad = new List<string>(); var busy = new PcRecord.Capture { Who = "pc", Lv = 2, Text = "this PC.", Cause = "the processor was maxed out" };
                foreach (var x in new[] { mon(100, 40, 2, 20), mon(20, 99, 2, 20) })
                {
                    var r = new GuideRun(); Investigate.Whats(x, r, delegate { });
                    if (!r.ObservedCopy().Any(o => o[2].StartsWith("4. The internet", StringComparison.Ordinal))) bad.Add("no internet row: " + r.Finding);
                    if (r.Finding == "" || r.Finding.StartsWith("This PC itself is overloaded", StringComparison.Ordinal)) bad.Add("only the PC: " + r.Finding);
                    if (!r.Finding.Contains("This PC is very busy") && !r.Next.Any(n => n.Contains("also very busy"))) bad.Add("the busy PC isn't said: " + r.Finding);
                }
                Func<Monitor, GuideRun> slow = x => { var r = new GuideRun(); Investigate.Slow(x, r, double.NaN, busy); return r; };
                var s = slow(mon(100, 40, 2, double.NaN)); if (!s.Finding.Contains("past your router") || !s.Next.Any(n => n.Contains("also very busy"))) bad.Add("slow, line dead, PC busy: " + s.Finding);
                s = slow(mon(100, 40, double.NaN, double.NaN)); if (!s.Finding.StartsWith("Your router isn't answering", StringComparison.Ordinal)) bad.Add("slow, router dead, PC busy: " + s.Finding);
                s = slow(mon(100, 40, 2, 20)); if (!s.Finding.StartsWith("Your PC itself", StringComparison.Ordinal) || !s.Finding.Contains("answers in 20 ms")) bad.Add("slow, line fine, PC busy: " + s.Finding);
                end(bad);
            });
            T("r119 rosa: search - typing returns at once, the last words win, Enter waits for them", () =>
            {
                var bad = new List<string>(); int most = 0, now = 0; string picked = "";
                var all = new List<PalItem>(); foreach (var n in new[] { "alpha", "beta", "gamma" }) { string nn = n; all.Add(new PalItem { Group = "Pages", Title = n, Words = n, Go = delegate { picked = nn; } }); }
                Func<string, List<PalItem>> tools = q => { int c = Interlocked.Increment(ref now); if (c > most) most = c; Thread.Sleep(250); Interlocked.Decrement(ref now); return new List<PalItem>(); };
                Action<Palette, string> until = (p, q) => { var w = Stopwatch.StartNew(); while (p.TestShown != q && w.ElapsedMilliseconds < 10000) { Application.DoEvents(); Thread.Sleep(5); } };
                using (var p = new Palette(all, tools, new HashSet<string>(StringComparer.Ordinal), delegate { }))
                {
                    var h = p.Handle; var sw = Stopwatch.StartNew();
                    p.TestType("a"); p.TestType("al"); p.TestType("alp"); long ms = sw.ElapsedMilliseconds; if (ms > 200) bad.Add("three letters held the window " + ms + " ms");
                    until(p, "alp"); if (!p.TestRows().Contains("alpha")) bad.Add("alp: " + string.Join(",", p.TestRows()));
                    p.TestType("bet"); var w2 = Stopwatch.StartNew(); while (now == 0 && w2.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(5); }
                    p.TestType("gam"); until(p, "gam"); if (!p.TestRows().Contains("gamma") || p.TestRows().Contains("beta")) bad.Add("a stale answer stayed: " + string.Join(",", p.TestRows()));
                    if (most > 1) bad.Add(most + " searches at once");
                    p.TestType("beta"); p.TestEnter(); var w3 = Stopwatch.StartNew(); while (p.Chosen == null && w3.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(5); }
                    if (p.Chosen != null) p.Chosen(); if (picked != "beta") bad.Add("Enter before the answer opened \"" + picked + "\"");
                }
                if (!FullView.HasWord("wi-fi (channel)", "channel", true) || FullView.HasWord("rechannel", "channel", false) || !FullView.HasWord("rechannel channels", "channel", false) || FullView.HasWord("channels", "channel", true) || !FullView.HasWord("ports", "port", false)) bad.Add("word starts");
                end(bad);
            });
            T("r119 rosa: plain questions reach the check that answers them", () =>
            {
                var bad = new List<string>();
                Func<string, string> go = q => { var s = FullView.CaseOf(q); if (s != null) return "case:" + s[0]; var f = FullView.FixMatch(q); return f == null ? "nothing" : f[1]; };
                var want = new[] { "who do I call", "guide:whats", "is it me or the phone company", "guide:whats", "is it my box", "guide:whats", "is it the box in the hallway", "guide:whats", "should I call someone", "guide:whats", "is it my fault", "guide:whats", "whose fault is it", "guide:whats", "did I break it", "guide:whats",
                    "the internet is broken", "guide:whats", "there is a red light on it", "guide:whats", "is it me?", "guide:whats", "do I need a technician", "guide:whats", "what do I tell the phone company", "tool:ispreport", "it is doing it again", "guide:drops", "it keeps going out", "case:drops", "no internet", "guide:whats", "my internet is slow", "case:slow", "nothing happens when I click", "guide:pc",
                    /* and what already worked */ "zoom calls freeze", "case:calls", "is it memory", "case:pc", "calls are choppy", "case:calls", "usb is slow", "guide:slow" };
                for (int i = 0; i < want.Length; i += 2) { string g = go(want[i]); if (g != want[i + 1]) bad.Add("\"" + want[i] + "\" -> " + g); }
                foreach (var q in new[] { "is it me or the phone company", "is it the box in the hallway", "should i call the phone company" }) { var g = Ask.Understand(q); if (g.Sure && g.Intent != "full") bad.Add("Ask: \"" + q + "\" -> " + g.Intent); }
                end(bad);
            });
            T("r200: one security verdict, the view's own bar on Reset, Ask waits only for what passes", () =>
            {
                var bad = new List<string>(); var fv = new FullView(null, M);
                try
                {
                    string got = fv.TestSecSay(), want = "3" + L.T("Not checked yet") + "|1" + string.Format(L.T("{0} worth a look"), 1) + "|3" + L.T("Fine so far") + "|1" + string.Format(L.T("{0} worth a look"), 3) + "|2" + string.Format(L.T("{0} to fix"), 1);
                    if (got != want) bad.Add("security: " + got);
                }
                finally { fv.Dispose(); }
                try { var sw = System.Diagnostics.Stopwatch.StartNew(); using (var s = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp)) if (Toolkit.ConnectWithin(s, System.Net.IPAddress.Parse("192.0.2.1"), 443, 8000, () => sw.ElapsedMilliseconds > 300) || sw.ElapsedMilliseconds > 4000) bad.Add("Stop waited for a connect: " + sw.ElapsedMilliseconds + " ms"); } catch (System.Net.Sockets.SocketException) { }   /* 192.0.2.1: a documentation address, nothing answers; offline it is refused at once */
                foreach (var v in Views.BuiltIn) if (FullView.NavReset(v[0]) != Views.Default(v[0]).Nav) bad.Add("reset: " + v[0]);
                if (FullView.NavReset("my-1") != Views.Default("everyday").Nav || !FullView.NavReset("everyday").Contains("myapps")) bad.Add("reset: an own view");
                if (!WebView2Host.Passing(unchecked((int)0x800700AA)) || WebView2Host.Passing(unchecked((int)0x80070005))) bad.Add("ask: which errors pass");
                end(bad);
            });
            T("r200: offline, the four network Summaries say so and call nothing fine", () =>
            {
                var bad = new List<string>(); var fv = new FullView(null, M);
                try { foreach (var l in fv.TestOffline()) { var p = l.Split('|'); if (p[0] == "fine" || p[1] != "2" || p[2] != L.T("You're offline.")) bad.Add(l); } }
                finally { fv.Dispose(); }
                end(bad);
            });
            T("r119 rosa: the ISP report's game box is optional and says so", () =>
            {
                var bad = new List<string>(); var fv = new FullView(null, M);
                try { string h = fv.TestInputs("ispreport"); if (!h.Split('|')[0].Contains(" - optional: empty = your internet")) bad.Add(h); }
                finally { fv.Dispose(); }
                var run = new Toolkit.Run { Stop = true }; var rows = IspReport.Run(M, "", "1", "", run);
                if (rows.Any(r => r[1] == "Target" && r[2].StartsWith("add a game", StringComparison.Ordinal))) bad.Add("empty is refused");
                end(bad);
            });
            T("r119 rosa: the side bar's Settings row fits the smallest window", () =>
            {
                var bad = new List<string>();
                foreach (var bar in new[] { 1, 7, 15, 18 }) foreach (var more in new[] { 0, 1, 6 }) foreach (var h in new[] { 420f, 512f, 593f, 700f, 813f, 1200f })
                {
                    float b, s; int fb, fm; FullView.NavFit(bar, more, h, out b, out s, out fb, out fm);
                    float used = 14 + fb * (b + 1) + 24 + fm * (s + 1) + (fb < bar || fm < more ? 38 : 0) + 88;
                    if (used > h + 0.5f || fb < 1 || fm < 0) bad.Add(bar + "+" + more + " tabs in " + h + ": " + used + " high, " + fb + "/" + fm + " shown");
                    if (h >= 593 && fb < Math.Min(bar, 15)) bad.Add("a tab hidden at " + h);
                }
                end(bad);
            });
            T("r200: a low window keeps Settings on the side bar, and Home reopens on its answer", () =>
            {
                var bad = new List<string>();
                foreach (var rows in new[] { 1, 7, 12, 15, 18 }) foreach (var sub in new[] { 0, 6 }) foreach (var caps in new[] { 0, 4 }) foreach (var h in new[] { 420f, 480f, 528f, 570f, 640f, 800f, 1200f })
                {
                    float b, s; int fb, fm; bool kept = FullView.NavPlan(rows, sub, caps, h, out b, out s, out fb, out fm); bool folds = fb < rows || fm < sub;
                    float used = 14 + fb * (b + 1) + fm * (s + 1) + (kept ? caps * 23 : 0) + (sub > 0 || folds ? 24 : 0) + (folds ? 38 : 0) + 88;
                    if (used > h + 0.5f || fb < 1) bad.Add(rows + "+" + sub + " rows, " + caps + " captions in " + h + ": " + used + " high");
                }
                var fv = new FullView(null, M); try { if (!fv.TestHomeReopens()) bad.Add("Home reopened on the problem tiles"); } finally { fv.Dispose(); }
                end(bad);
            });
            T("r119 rosa: 'off' only when off, 'just started' instead of 0 hours, Bangla says it", () =>
            {
                var bad = new List<string>(); int keep = Cfg.NetSec; bool hist = Cfg.History; string was = L.Code;
                Func<string> say = () => PcRecord.Judge(Enumerable.Range(0, 10).Select(i => new PcRecord.Pt { T = DateTime.Now, Cpu = 100, Busy = 5, DiskMs = 2, Faults = 5, Perf = 100, Dpc = 1, Mem = 20, Net = double.NaN, Gw = double.NaN }).ToList(), DateTime.Now).Text;
                try
                {
                    L.Use("en"); Cfg.NetSec = 15; if (say().Contains("are off")) bad.Add("on, but: " + say()); Cfg.NetSec = 0; if (!say().Contains("are off")) bad.Add("off, but: " + say());
                    Cfg.History = true; var r = new GuideRun(); Investigate.DropsVerdict(mon(10, 40, 2, 20), r, new List<Timeline.Ev>(), 0.1); if (r.Lv != 3 || r.Finding.Contains("about 0") || !r.Finding.Contains("just started")) bad.Add(r.Finding);
                    L.Use("bn"); if (L.T("AdeeboMeter itself").Contains("\u09B8\u09AE\u09CD\u09AA\u09B0\u09CD\u0995\u09C7")) bad.Add("Bangla: itself reads as About"); if (L.T("{0} {1}% full") == "{0} {1}% full") bad.Add("Bangla: % full");
                }
                finally { Cfg.NetSec = keep; Cfg.History = hist; L.Use(was); }
                end(bad);
            });
        }
    }
}
