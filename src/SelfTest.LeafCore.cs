// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;

namespace AdeeboMeter
{
    // 1 Jan 2027, wrong verdicts in the judges, the history and the evidence: each wrong answer once, and the real fault that looks like it
    static partial class SelfTest
    {
        static partial void LeafCoreTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            const double X = double.NaN; Action<List<string>> end = bad => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(10))); };
            T("leaf core: a dial-up or mobile link with no router address is online, a cable with none is not", () =>
            {
                var bad = new List<string>();
                Func<bool, double, Monitor> mon = (link, net) => { var m = new Monitor(); lock (m.L) { m.AdapterKind = link ? "Mobile" : "LAN"; m.Adapter = "x"; m.IfaceId = "x"; m.PhysUp = true; m.LinkRead = true; m.NetIcmpEver = true; m.OnLink = link; } for (int i = 0; i < 30; i++) { m.Cpu.Add(12); m.Mem.Add(45); m.Commit.Add(50); m.Disk.Add(5); m.NetSample(40, "1.1.1.1", -1); } for (int i = 0; i < 6; i++) m.NamesSample(false, 20); if (double.IsNaN(net)) for (int i = 0; i < 10; i++) { m.NetSample(X, "1.1.1.1", -1); m.OtherForTest(X); } return m; };
                string h; int lv = mon(true, 40).JudgeForTest(out h); if (lv != 0) bad.Add("a mobile link that works: " + lv + " " + h);
                lv = mon(true, X).JudgeForTest(out h); if (lv != 2) bad.Add("a mobile link with nothing behind it: " + lv + " " + h);
                lv = mon(false, 40).JudgeForTest(out h); if (lv != 2 && !h.Contains("waiting for Windows")) bad.Add("no router on a cable: " + lv + " " + h);
                if (Monitor.KindOf(NetworkInterfaceType.Wwanpp) != "Mobile" || Monitor.KindOf(NetworkInterfaceType.Ethernet) != "LAN" || Monitor.KindOf(NetworkInterfaceType.Wireless80211) != "Wi-Fi" || Monitor.NoRouterKind(NetworkInterfaceType.Ethernet) || !Monitor.NoRouterKind(NetworkInterfaceType.Ppp)) bad.Add("kinds");
                end(bad);
            });
            T("leaf core: one jump isn't a shaky line, one lost answer isn't the cause of lost packets", () =>
            {
                var bad = new List<string>();
                if (Monitor.Wobbly(new double[] { 10, 10, 400, 10, 10, 10, 10, 10 }) || Monitor.Wobbly(new[] { 10, X, 12, 11, X, 10 })) bad.Add("one spike"); if (!Monitor.Wobbly(new double[] { 10, 90, 15, 120, 20, 95 })) bad.Add("real jitter");
                Func<bool, int, bool, double, int, double, string> H = (wifi, sig, drop, gw, miss, cpu) => Monitor.HintOf(9, wifi, sig, drop, false, gw, miss, false, cpu, 0, 0, false, false);
                if (H(false, -1, false, 2, 1, 10) != "") bad.Add("one lost router check: " + H(false, -1, false, 2, 1, 10)); if (!H(false, -1, false, 2, 3, 10).Contains("close to this PC")) bad.Add("three lost router checks"); if (!H(false, -1, false, 2, 0, 10).Contains("further out")) bad.Add("a clean router");
                if (H(false, -1, false, X, 0, 10) != "") bad.Add("router not measured"); if (!H(true, 30, true, 2, 0, 10).Contains("signal fell") || H(true, 30, false, 2, 0, 10).Contains("fell")) bad.Add("signal"); if (!H(true, 80, false, 60, 0, 10).Contains("slow gateway")) bad.Add("slow router");
                if (Monitor.HintOf(0, true, 30, true, false, 2, 0, false, 10, 3, 3, true, false) != "") bad.Add("a hint from things not measured"); if (!Monitor.HintOf(0, true, 30, true, false, 2, 0, false, 10, 2, 0, true, false).Contains("VPN")) bad.Add("DNS slow in the VPN");
                if (Monitor.Lasting(100, 12) != 12 || Monitor.Lasting(100, 99) != 99 || Monitor.Lasting(5, 60) != 5 || Monitor.Lasting(100, X) != 100) bad.Add("a short disk burst");
                end(bad);
            });
            T("leaf core: a minute lost at home isn't the line's, and the router's losses are kept and read back", () =>
            {
                var bad = new List<string>(); string dir = Path.Combine(Path.GetTempPath(), "am-leafcore-" + Guid.NewGuid().ToString("N")), keep = History.DirOverride; Directory.CreateDirectory(dir);
                try
                {
                    History.DirOverride = dir; var day = new DateTime(2020, 3, 4); Func<double, double, double[]> v = (gw, loss) => { var a = Enumerable.Repeat(X, History.Cols - 1).ToArray(); a[0] = 0; a[4] = gw; a[5] = 30; a[10] = loss; return a; };
                    var l = new List<string> { History.MinuteLine(day.AddHours(1), v(5, 50), "net", X, X, "e", "", 50), History.MinuteLine(day.AddHours(2), v(5, 50), "net", X, X, "e", "", 0), History.MinuteLine(day.AddHours(3), v(5, 50), "net", X, X, "e", ""), History.MinuteLine(day.AddHours(4), v(90, 50), "net", X, X, "e", "", 0) };
                    string old = l[2].Substring(0, l[2].LastIndexOf(',')).Replace("03:00:00", "05:00:00"); l.Add(old); File.WriteAllLines(Path.Combine(dir, "2020-03-04.csv"), l);
                    var d = History.Load(day); string got = string.Join(",", d.M.Select(r => Passport.LineBad(r) ? "1" : "0")); if (got != "0,1,1,0,1") bad.Add("line minutes: " + got); if (d.M.Count == 5 && (d.M[0][History.GwLost] != 50 || !double.IsNaN(d.M[4][History.GwLost]) || d.Link[4] != "e")) bad.Add("the new column or an older file");
                }
                finally { History.DirOverride = keep; try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                end(bad);
            });
            T("leaf core: evenings are worse only on several evenings, against the days of the same line", () =>
            {
                var bad = new List<string>(); var t0 = new DateTime(2026, 12, 1);
                Func<Func<int, int, double>, List<KeyValuePair<DateTime, double[]>>> week = ms => { var l = new List<KeyValuePair<DateTime, double[]>>(); for (int d = 0; d < 6; d++) for (int h = 8; h < 23; h++) for (int m = 0; m < 60; m += 5) { var r = Enumerable.Repeat(X, History.Cols + 1).ToArray(); r[0] = h * 3600 + m * 60; r[5] = 3; r[6] = ms(d, h); r[11] = 0; l.Add(new KeyValuePair<DateTime, double[]>(t0.AddDays(d), r)); } return l; };
                if (Decide.EveningsWorse(week((d, h) => 20), 20)) bad.Add("a steady line"); if (Decide.EveningsWorse(week((d, h) => d == 2 && h == 20 ? 400 : 20), 20)) bad.Add("one bad hour on one evening"); if (!Decide.EveningsWorse(week((d, h) => h >= 19 ? 90 : 20), 20)) bad.Add("every evening slow"); if (Decide.EveningsWorse(week((d, h) => h >= 19 ? 24 : 16), 20)) bad.Add("8 ms more");
                if (!Decide.OlderThan(t0, t0.AddHours(1)) || Decide.OlderThan(t0.AddHours(2), t0.AddHours(1)) || Decide.OlderThan(t0, DateTime.MinValue)) bad.Add("a status page read before the outage");
                end(bad);
            });
            T("leaf core: an outage over a clock change is as long as it was", () =>
            {
                var bad = new List<string>(); var z = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time"); Func<string, DateTime> D = s => DateTime.Parse(s, CultureInfo.InvariantCulture);
                var u = Outages.Utc(new List<DateTime> { D("2026-11-01 00:50"), D("2026-11-01 01:50"), D("2026-11-01 01:10"), D("2026-11-01 02:10") }, z); string got = string.Join(",", u.Select(t => (t - u[0]).TotalMinutes.ToString(CultureInfo.InvariantCulture))); if (got != "0,60,80,140") bad.Add("autumn: " + got);
                u = Outages.Utc(new List<DateTime> { D("2026-03-08 01:50"), D("2026-03-08 03:10") }, z); if ((u[1] - u[0]).TotalMinutes != 20) bad.Add("spring: " + (u[1] - u[0]).TotalMinutes); u = Outages.Utc(new List<DateTime> { D("2026-06-01 10:00"), D("2026-06-01 10:07") }, z); if ((u[1] - u[0]).TotalMinutes != 7) bad.Add("a plain day");
                end(bad);
            });
            T("leaf core: the likely place of an outage follows the router, not the Wi-Fi signal alone", () =>
            {
                var bad = new List<string>(); Func<double, double, double, double, Dictionary<string, Tuple<string, double, double, double>>> m = (gw1, gw2, s1, s2) => new Dictionary<string, Tuple<string, double, double, double>> { { "router_ms", Tuple.Create("router_ms", gw1, gw2, 1.0) }, { "wifi_signal_pct", Tuple.Create("wifi_signal_pct", s1, s2, 1.0) }, { "internet_ms", Tuple.Create("internet_ms", 20.0, 200.0, 5.0) } };
                string a = Proof.Probable(new List<string> { "internet_ms", "wifi_signal_pct" }, m(3, 3, 80, 60)); if (!a.StartsWith("Probably beyond your router", StringComparison.Ordinal)) bad.Add(a); a = Proof.Probable(new List<string> { "internet_ms", "wifi_signal_pct", "router_ms" }, m(3, 150, 80, 30)); if (!a.StartsWith("Inside your home", StringComparison.Ordinal)) bad.Add(a);
                a = Proof.Probable(new List<string>(), new Dictionary<string, Tuple<string, double, double, double>>(), true, X, X, false); if (a.Contains("Inside your home")) bad.Add("a provider's address called home"); a = Proof.Probable(new List<string>(), new Dictionary<string, Tuple<string, double, double, double>>(), true); if (!a.StartsWith("Inside your home", StringComparison.Ordinal)) bad.Add("a home router gone: " + a);
                if (!Proof.NormalNote(200, 0, 9, 0).StartsWith("Not measured", StringComparison.Ordinal) || !Proof.NormalNote(200, 9, 9, 0).StartsWith("Nothing unusual", StringComparison.Ordinal) || !Proof.NormalNote(2, 9, 9, 0).Contains("too few") || !Proof.NormalNote(200, 9, 9, 2).StartsWith("Ranked", StringComparison.Ordinal)) bad.Add("compared with normal");
                if (!Alerts.InetDownText(false, false).Contains("isn't clear") || Alerts.InetDownText(false, true).Contains("isn't clear") || !Alerts.InetDownText(true, true).Contains("Your router isn't answering")) bad.Add("internet down, router not measured");
                end(bad);
            });
            T("leaf core: a call is judged by what it felt, not by one second", () =>
            {
                var bad = new List<string>(); var t0 = new DateTime(2026, 12, 20, 10, 0, 0); int lv; var none = new List<Timeline.Ev>();
                Func<Func<int, Calls.S>, List<Calls.S>> rows = f => Enumerable.Range(0, 600).Select(i => { var s = f(i); s.T = t0.AddSeconds(i); return s; }).ToList(); Func<List<Calls.S>, string> say = r => Calls.Say(r, none, t0, 10, true, 0, 2, 2, () => "", out lv) + "|" + lv;
                string a = say(rows(i => new Calls.S { Gw = 3, Net = 20, Up = 4, Cpu = 10 })); if (!a.EndsWith("|0", StringComparison.Ordinal)) bad.Add("its own picture, 4 Mb/s: " + a);
                a = say(rows(i => new Calls.S { Gw = i == 100 ? 300 : 3, Net = 20, Cpu = 10 })); if (!a.EndsWith("|0", StringComparison.Ordinal)) bad.Add("one slow router answer: " + a);
                a = say(rows(i => new Calls.S { Gw = 3, Net = i < 300 ? 160 : 20, Up = i < 300 ? 9 : 0.1, Cpu = 10 })); if (!a.StartsWith("While something was uploading", StringComparison.Ordinal)) bad.Add("an upload that slowed it: " + a);
                a = say(rows(i => new Calls.S { Gw = 3, Net = i % 10 < 2 ? X : 20, Cpu = 10 })); if (!a.Contains("lost 20") || !a.EndsWith("|1", StringComparison.Ordinal)) bad.Add("20% lost: " + a);
                a = say(rows(i => new Calls.S { Gw = 3, Net = 500, Cpu = 10 })); if (!a.Contains("slow line")) bad.Add("half a second behind: " + a); a = say(rows(i => new Calls.S { Gw = 3, Net = i / 2 % 2 == 0 ? 20 : 150, Cpu = 10 })); if (!a.Contains("unsteady")) bad.Add("jumping: " + a);
                end(bad);
            });
            T("leaf core: a site with a bad certificate isn't down, and a short-lived one isn't ending", () =>
            {
                var bad = new List<string>(); Func<string, string, double, int, bool, string> W = (was, now, days, c, warned) => string.Join(",", SiteHist.Words("a.example", was, now, "why", days, c, "x", "x", warned).Select(r => r[2]));
                if (W("1", "2", -2, 2, true) != "papers") bad.Add("bad certificate: " + W("1", "2", -2, 2, true)); if (W("1", "0", X, 0, false) != "down" || W("0", "1", 60, 0, false) != "up" || W("2", "1", 60, 0, false) != "papers") bad.Add("down, up, fine again"); if (W("1", "1", 5, 0, false) != "" || W("1", "1", 5, 1, false) != "ends" || W("1", "1", 5, 1, true) != "") bad.Add("near its end");
                end(bad);
            });
            T("leaf core: crashes, unsigned files, slow days, a fix, outages by network", () =>
            {
                var bad = new List<string>(); var own = new List<string> { "claude.exe" }; var run = new List<string> { "node.exe" }; var keys = new[] { "4660:1" };
                if (Agents.CrashIsOurs("node.exe", new object[] { "node.exe", "0x999" }, own, run, keys)) bad.Add("another node.exe's crash"); if (!Agents.CrashIsOurs("node.exe", new object[] { "node.exe", "0x1234" }, own, run, keys) || !Agents.CrashIsOurs("claude.exe", new object[0], own, run, keys)) bad.Add("its own crash");
                string said; if (Watch.Unsigned("", false, out said)) bad.Add("unsigned but names its company: red"); if (!Watch.Unsigned("", true, out said)) bad.Add("unsigned, no name: " + said); if (Watch.Unsigned("Some Company", true, out said)) bad.Add("signed"); if (Watch.Unsigned(null, true, out said) || said != "") bad.Add("a file that couldn't be read is unsigned");
                if (Ledger.SlowDay(1.6, 3) || Ledger.SlowDay(1.1, 90) || !Ledger.SlowDay(2, 20)) bad.Add("slow day");
                bool keepT = Ledger.Testing; Ledger.Testing = true;
                try { foreach (bool mine in new[] { false, true }) { Ledger.ResetForTest(); var n = DateTime.Now; Ledger.Record(n.AddMinutes(-5), "gw", 2, "Router quiet", "", true); Ledger.Fix("restarted it", "you"); Ledger.Record(DateTime.Now.AddSeconds(1), mine ? "gw" : "dns", 0, "fine again", "", true); var i = Ledger.OpenNow(); if (i == null || (i.GoneAt != DateTime.MinValue) != mine) bad.Add("a recovery " + (mine ? "of the router isn't" : "of something else is") + " the fix working"); } }
                finally { Ledger.ResetForTest(); Ledger.Testing = keepT; }
                var o = new[] { 1, 2, 3 }.Select(h => new Outages.O { From = new DateTime(2026, 12, 1, h, 0, 0), To = new DateTime(2026, 12, 1, h, 5, 0) }).ToList(); if (IspEvidence.OnNet(o, "home", t => t.Hour == 1 ? "home" : t.Hour == 2 ? "cafe" : "").Count != 2) bad.Add("another network's outage in the provider's list");
                var utc = Floor15(DateTime.UtcNow); Func<double, double, string> strip = (gw, loss) => { var l = new List<Together.Min>(); for (int i = 0; i < 300; i++) l.Add(new Together.Min { Utc = utc.AddMinutes(-i), Gw = i < 30 ? gw : 3, Net = i < 30 && loss > 0 ? X : 20, Loss = i < 30 ? loss : 0, Home = true }); return (string)Together.Strip(l, DateTime.UtcNow)["gw"]; };
                if (strip(X, 0).Contains("2")) bad.Add("a router not asked is out"); if (!strip(X, 40).Contains("2")) bad.Add("a router gone while the internet lost checks");
                end(bad);
            });
            T("leaf core: a checkup says can't tell for each guided check, and what came after a fix", () =>
            {
                var bad = new List<string>(); Func<string, string, Checkups.Verdict> J = (src, val) => { var d = new Checkups.Def { Id = "t" }; d.Steps.Add(new Checkups.Step { Area = "PC", Id = "a" }); d.Steps.Add(new Checkups.Step { Area = "VPN", Id = "b" }); var v = new Checkups.Verdict(); v.All.Add(new Checkups.Fact { Lv = 0, Area = "PC", Name = "Verdict", Val = "fine", SrcId = "flow:pcslow" }); v.All.Add(new Checkups.Fact { Lv = 0, Area = "VPN", Name = "One row", Val = "fine", SrcId = src }); v.All.Add(new Checkups.Fact { Lv = 3, Area = "VPN", Name = "Verdict", Val = val, SrcId = src }); Checkups.Judge(v, d, new Dictionary<string, string>()); return v; };
                if (J("flow:drops", "Couldn't finish").Areas[1].Lv != 3) bad.Add("a second check that couldn't tell is fine"); if (J("flow:vpn", "No VPN here").Areas[1].Lv != 0) bad.Add("no VPN is an answer"); if (J("flow:drops", "Couldn't finish").Areas[0].Lv != 0) bad.Add("the other area");
                string k = L.T("new") + ": a", f = L.T("fixed") + ": b", s = L.T("still there") + ": c"; string got = string.Join(",", new[] { Dx.Verified(2, f), Dx.Verified(2, f + ". " + k), Dx.Verified(2, k), Dx.Verified(1, s), Dx.Verified(1, ""), Dx.Verified(0, f), Dx.Verified(0, "") }); if (got != "improved,mixed,worse,unchanged,pending,improved,none") bad.Add(got);
                if (Dx.SameSide("Wi-Fi", "disk,app") || !Dx.SameSide("Wi-Fi", "inet") || !Dx.SameSide("PC", "app") || Dx.SameSide("PC", "gw")) bad.Add("an incident about something else");
                if (Doctor.NoSuspect(false, false, false).StartsWith("Can't", StringComparison.Ordinal) || !Doctor.NoSuspect(false, true, false).StartsWith("Can't tell yet", StringComparison.Ordinal) || !Doctor.NoSuspect(false, false, true).StartsWith("Can't tell yet", StringComparison.Ordinal) || !Doctor.NoSuspect(true, true, true).StartsWith("Things went wrong", StringComparison.Ordinal)) bad.Add("what changed");
                if (HealthCheck.Beside(6, new[] { 6, 4, 8, 11, 1, 3 }) != 3) bad.Add("channels beside: " + HealthCheck.Beside(6, new[] { 6, 4, 8, 11, 1, 3 }));
                end(bad);
            });
            T("leaf core: tools - a proxy isn't a dead site, no UDP isn't 0% lost, a long line isn't a detour", () =>
            {
                var bad = new List<string>(); if (Toolkit.NoWay("TLS 1.2", "couldn't connect", true)[0] != "3" || Toolkit.NoWay("TLS 1.2", "couldn't connect", false)[0] != "2") bad.Add("behind a proxy");
                if (Toolkit.UdpRow(true, 0, 0, 0, true, 0, 0, 0, 1e7)[0] != "2" || Toolkit.UdpRow(false, 0, 0, 0, true, 0, 0, 0, 1e7)[0] != "2" || Toolkit.UdpRow(false, 0, 0, 0, false, 0, 0, 0, 1e7)[0] != "3") bad.Add("nothing arrived"); if (Toolkit.UdpRow(true, 1000, 0, 0.001, true, 0, 0, 0, 1e7)[0] != "0" || Toolkit.UdpRow(true, 900, 100, 0.001, true, 0, 0, 0, 1e7)[0] != "2" || Toolkit.UdpRow(false, 0, 0, 0, true, 1000, 10, 0.001, 1e7)[0] != "1") bad.Add("some lost");
                Func<double[], string> F = t => { var r = t.Select((z, i) => new[] { double.IsNaN(z) ? "2" : "0", "s" + i, "", "", "m" }).ToList(); Toolkit.Far(r, t.ToList()); return string.Join(",", r.Select(z => z[0] == "0" ? "0" : z[0] + z[1])); };
                string g = F(new double[] { 10, 12, 11, 15 }); if (g != "0,0,0,0") bad.Add("all near: " + g); g = F(new double[] { 620, 630, 640, 610 }); if (g != "1This line,0,0,0,0") bad.Add("satellite: " + g); g = F(new double[] { 120, 130, 125, 10 }); if (g != "1Microsoft 365,1s0,1s1,1s2,0") bad.Add("Microsoft far, the rest near: " + g); g = F(new[] { X, X, X, X }); if (g.Contains("This line")) bad.Add("none answered: " + g);
                end(bad);
            });
        }
        static DateTime Floor15(DateTime u) { return new DateTime(u.Ticks - u.Ticks % TimeSpan.FromMinutes(15).Ticks, DateTimeKind.Utc); }
    }
}
