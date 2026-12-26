using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec (the outside truth test): one order for every surface - what is happening now beats a standing condition, and no sentence
    // contradicts its own numbers. Each fault beside the healthy PC that looks like it.
    static partial class SelfTest
    {
        static partial void R119RankTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); }; const double X = double.NaN;
            Func<Action<Situation.In>, Situation.Result> judge = set => { var x = World(""); x.OtherSent = 0; set(x); return Situation.Judge(x); };
            // a whole monitor with made-up answers: miss = which of the 30 internet checks went unanswered
            Func<Func<int, bool>, Monitor> made = miss =>
            {
                var m = new Monitor(); lock (m.L) { m.AdapterKind = "LAN"; m.Adapter = "Ethernet"; m.IfaceId = "eth0"; m.Gateway = "192.168.1.1"; m.PhysUp = true; m.LinkRead = true; m.NetIcmpEver = true; }
                for (int i = 0; i < 30; i++) { m.Cpu.Add(12); m.Mem.Add(45); m.Commit.Add(50); m.Disk.Add(5); m.Up.Add(0.1); m.Down.Add(1); m.GwSample(2); m.NetSample(miss(i) ? X : 18, "1.1.1.1", -1); } for (int i = 0; i < 6; i++) m.Dns.Add(20); return m;
            };
            T("r119 rank: status is never \"all quiet\" beside its own loss, a jump in delay or a drive with no room", () =>
            {
                var bad = new List<string>(); string head; bool en = L.Code == "en";
                var m = made(i => i == 22 || i == 27); int lv = m.JudgeForTest(out head); var s = m.BuildSnap(); if (lv != 0 || !s.Waiting || s.LossPct != 20 || en && !head.StartsWith("2 of the last 10", StringComparison.Ordinal)) bad.Add("two of ten lost: " + lv + " " + s.LossPct + "% " + head);
                m = made(i => i == 25); lv = m.JudgeForTest(out head); if (lv != 0 || m.BuildSnap().Waiting) bad.Add("one stray reply is made a story: " + head);
                m = made(i => false); m.Room = new Monitor.Drives { Win = "C:", WinFree = 0.5, WinSize = 237 }; lv = m.JudgeForTest(out head); if (lv != 2 || en && !(head.Contains("C:") && head.Contains(0.5.ToString("0.00", CultureInfo.CurrentCulture)))) bad.Add("half a GB left on C:: " + lv + " " + head);
                m = made(i => false); m.Room = new Monitor.Drives { Win = "C:", WinFree = 40, WinSize = 237, Other = "E:", OtherFree = 0.06, OtherSize = 931 }; lv = m.JudgeForTest(out head); if (lv != 0 || m.BuildSnap().Waiting || en && !head.Contains("E:")) bad.Add("a full second drive isn't named, or is an alarm: " + lv + " " + head); if (Mcp.LowDrives(m).Count != 1) bad.Add("status list: " + Mcp.LowDrives(m).Count);
                m = made(i => false); m.Room = new Monitor.Drives { Win = "C:", WinFree = 40, WinSize = 237 }; m.JudgeForTest(out head); var plain = made(i => false); string h2; plain.JudgeForTest(out h2); if (head != h2 || Mcp.LowDrives(m).Count != 0) bad.Add("17% free changes Home: " + head);
                if (Situation.RoomLv(9, 28) != 0 || Situation.RoomLv(1.5, 28) != 1 || Situation.RoomLv(0.4, 28) != 2 || Situation.RoomLv(X, X) != 0 || Situation.RoomGone(0.4, 0.5) || Situation.RoomGone(3, 4000) || !Situation.RoomGone(0.06, 4)) bad.Add("how little is little"); if (!Monitor.MakersOwn("HP RECOVERY") || Monitor.MakersOwn("Photos")) bad.Add("a maker's recovery partition");
                end(bad);
            });
            T("r119 rank: a download that fills the line is named; one that leaves the delay alone isn't", () =>
            {
                var bad = new List<string>(); Action<string, string, Action<Situation.In>> want = (what, k, set) => { var r = judge(set); string got = string.Join(",", r.Found.Where(f => f.Lv > 0).Select(f => f.K + ":" + f.Lv)); if (got != k) bad.Add(what + ": " + got + ", should be " + k); };
                want("a full line", "Download:1", x => { x.DownMbps = 19; x.QuietMs = 10; x.NetMs = 78; });
                want("a full line, 150 ms and more", "Download:1", x => { x.DownMbps = 19; x.QuietMs = 10; x.NetMs = 190; });
                want("a game download on a good router", "", x => { x.DownMbps = 480; x.QuietMs = 10; x.NetMs = 21; });
                want("a stream far under the line's speed", "", x => { x.DownMbps = 8; x.QuietMs = 10; x.NetMs = 78; x.LineMbps = 300; });
                want("a slow line with nothing moving", "Slow:2", x => { x.DownMbps = 1; x.QuietMs = 10; x.NetMs = 190; });
                want("what's usual isn't known", "", x => { x.DownMbps = 19; x.NetMs = 78; });
                want("a satellite", "", x => { x.DownMbps = 40; x.QuietMs = 600; x.UsualNet = 600; x.NetMs = 660; });
                want("a full line that also drops out", "Flaky:1", x => { x.DownMbps = 19; x.QuietMs = 10; x.NetMs = 78; x.NetBad = 8; x.NetSpells = 2; x.NetSpan = 40; x.NetCalm = 3; x.NetLost = 2; x.NetLostLately = 2; });
                var pts = Enumerable.Range(0, 12).Select(i => new PcRecord.Pt { Net = i < 6 ? 10 + i % 2 : 90, Down = i < 6 ? 0.3 : 40, Up = 0.1 }).ToList(); if (!(PcRecord.QuietOf(pts) < 12)) bad.Add("quiet delay: " + PcRecord.QuietOf(pts)); if (!double.IsNaN(PcRecord.QuietOf(pts.Skip(2).ToList()))) bad.Add("four answers are called usual");
                end(bad);
            });
            T("r119 rank: the busiest disk is shown and named, the Windows disk is the one judged", () =>
            {
                var bad = new List<string>(); Func<string, double, KeyValuePair<string, double>> d = (n, idle) => new KeyValuePair<string, double>(n, idle);
                var p = DiskPdh.ForTest(); DiskPdh.Each(new List<KeyValuePair<string, double>> { d("0 C:", 97), d("1 E: F:", 0), d("_Total", 48) }, "C:", p); if (p.Top != 100 || p.TopName != "E: F:" || p.Win != 3) bad.Add("a backup to E:: " + p.Top + " " + p.TopName + " " + p.Win);
                p = DiskPdh.ForTest(); DiskPdh.Each(new List<KeyValuePair<string, double>> { d("0 C:", 0), d("1 D:", 99), d("_Total", 49.5) }, "C:", p); if (p.Top != 100 || p.TopName != "C:" || p.Win != 100) bad.Add("C: flat out: " + p.Win);
                p = DiskPdh.ForTest(); DiskPdh.Each(new List<KeyValuePair<string, double>> { d("_Total", 0) }, "C:", p); if (!double.IsNaN(p.Win) || !double.IsNaN(p.Top)) bad.Add("only the average was read");
                string head; var m = made(i => false); m.DiskTop = 100; m.DiskTopName = "E:"; int lv = m.JudgeForTest(out head); var s = m.BuildSnap(); if (lv != 0 || s.Disk != 100 || s.DiskName != "E:" || s.DiskWin != 5) bad.Add("a copy to another drive: " + lv + " " + s.Disk + " " + head); if (Ask.Answer("pc", s, X, X, 0).Facts.First(f => f.Name == "Disk busy").Lv == 2) bad.Add("Ask calls a copy to another drive flat out");
                end(bad);
            });
            /* rows: check | level | area | name | value; "V" as the name is a guided check's own end */
            Func<string, string[], Checkups.Verdict> checkup = (fam, rows) =>
            {
                var d = Checkups.Find(fam); var v = new Checkups.Verdict { Id = d.Id, Title = d.Title };
                foreach (var row in rows) { var z = row.Split('|'); v.All.Add(new Checkups.Fact { SrcId = z[0], Src = z[0], Lv = int.Parse(z[1].TrimEnd('t'), CultureInfo.InvariantCulture), Tip = z[1].EndsWith("t", StringComparison.Ordinal), Area = z[2], Name = z[3] == "V" ? "Verdict" : z[3], Val = z[4] }); } return v;
            };
            Func<string, string[], string> says = (fam, rows) => { var v = checkup(fam, rows); Checkups.Judge(v, Checkups.Find(fam), new Dictionary<string, string>()); return v.Lv + " " + v.Sentence; };
            string sys = (System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\'), other = sys == "E:" ? "F:" : "E:";
            T("r119 rank: what is wrong now leads; a fairly full drive, a slow part and last week's crash come after", () =>
            {
                var bad = new List<string>(); Action<string, string, string, string[]> want = (what, start, holds, rows) => { string s = says(what.Split(':')[0], rows); if (!s.StartsWith(start, StringComparison.Ordinal) || !s.Contains(holds) || holds == "" && s.Contains("ceiling")) bad.Add(what + " = " + s); };
                want("slow-pc: three of four cores", "1 ", "processor", new[] { "flow:pc|1|Right now|Processor busy|79%", "flow:pc|1|Right now|Disk speed vs its ceiling|126 read / 86 write MB/s", "flow:pc|1|Right now|V|The processor is 79% busy", "drivers|2|Drivers|Devices with a problem|1" });
                want("slow-pc: a full disk", "2 ", "disk is 100% busy", new[] { "flow:pc|2|Right now|V|The disk is 100% busy, 32 ms per request. Python is moving the most data.", "flow:pc|1|Right now|Disk speed vs its ceiling|126 read", "bsod|2|Crashes|Blue screens|3 in 30 days" });
                want("slow-net: loss beside 17% free", "1 ", "losing replies", new[] { "flow:slow|1|Network|V|The internet is losing replies: 6 of the last 40.", "disk|1|This PC|Space on " + sys + "|40 GB free of 237 GB" });
                want("no-net: 17% free and nothing else", "0 ", "Worth knowing", new[] { "flow:whats|1|Network|1. This PC: system drive " + sys + "|17% free (40 GB)", "flow:whats|0|Network|V|No problem found right now", "gateway|0|Router|Your router|2 ms" });
                want("slow-pc: next to nothing left", "2 ", "0.5 GB", new[] { "disk|2|Disk|Space on " + sys + "|0.5 GB free of 237 GB", "drivers|1|Drivers|Old driver|2019", "flow:pc|0|Right now|V|Nothing on this PC looks slow" });
                want("slow-pc: a full second drive", "0 ", "0.06 GB", new[] { "disk|1|Disk|Space on " + other + "|0.06 GB free of 931 GB", "flow:pc|0|Right now|V|Nothing on this PC looks slow" });
                want("slow-pc: a healthy PC with an old disk", "0 ", "Nothing wrong found", new[] { "flow:pc|1t|Right now|V|Nothing is slow right this second, but: disk speed vs its ceiling - 126 read", "flow:pc|1|Right now|Disk speed vs its ceiling|126 read", "pressure|0|Memory|Committed memory|40%" });
                want("healthy: a second drive with no room beside a disk below its best speed", "1 ", "0.30 GB", new[] { "flow:pc|1t|Right now|V|Nothing is slow right this second, but: disk speed vs its ceiling - 329 read", "flow:pc|1|Right now|Disk speed vs its ceiling|329 read", "disk|1|Disk|Space on " + other + "|0.30 GB free of 220 GB" });
                want("healthy: here the state is the question", "2 ", "Devices with a problem", new[] { "drivers|2|Drivers|Devices with a problem|1", "disk|1|Disk|Latency now|16 ms" });
                if (!Rank.Standing("", "Disk " + sys, "40 GB free of 237 GB") || Rank.Standing("", "Disk latency", "80 ms") || Rank.Standing("", "1. This PC: disk", "can't keep up") || !Rank.Standing("", "2. Memory channels", "single channel") || Rank.Standing("", "Memory read back from disk", "340")) bad.Add("what is standing");
                var v = checkup("slow-pc", new[] { "flow:pc|2|Right now|V|The disk is 100% busy.", "pressure|1|Memory|Committed memory|85%", "startup|1|Startup|Verdict|9 programs", "bg|0|Background|Background jobs|none" }); Checkups.Judge(v, Checkups.Find("slow-pc"), new Dictionary<string, string>()); Dx.Shape(v, null); if (v.Basis.StartsWith("3 findings", StringComparison.Ordinal)) bad.Add("findings elsewhere support it: " + v.Basis);
                end(bad);
            });
            T("r119 rank: a dead line leads every checkup that looks at the network, whatever its steps caught", () =>
            {
                var bad = new List<string>(); var down = Situation.Judge(World("net=X other=X dns=fail")); string[] late = { "flow:whats|1|Network|1. This PC: system drive " + sys + "|17% free (40 GB)", "flow:whats|0|Network|V|No fault found right now.", "gateway|0|Router|Your router|2 ms", "pressure|2|This PC|Memory in use|97%", "drivers|2|This PC|Devices with a problem|1" };
                foreach (var fam in new[] { "no-net", "slow-net", "all", "calls" }) { var d = Checkups.Find(fam); var v = checkup(fam, late.Select(z => fam == "slow-net" || fam == "calls" ? z.Replace("flow:whats", "flow:" + d.Steps.First(q => q.Kind == "flow").Id).Replace("|Network|", "|" + d.Steps.First(q => q.Kind == "flow").Area + "|") : z).ToArray()); Checkups.Outage(v, d, down); Checkups.Judge(v, d, new Dictionary<string, string>()); if (v.Lv != 2 || !v.Sentence.Contains("The internet isn't answering")) bad.Add(fam + ": " + v.Lv + " " + v.Sentence); if (v.Do.Count == 0 || v.Do[0].Value != "guide:whats") bad.Add(fam + ": the first step isn't about it"); }
                var ok = checkup("no-net", late); Checkups.Outage(ok, Checkups.Find("no-net"), Situation.Judge(World(""))); if (ok.All.Any(x => x.Out)) bad.Add("a line that answers is called dead"); Checkups.Outage(ok, Checkups.Find("no-net"), Situation.Judge(World("net=X"))); if (ok.All.Any(x => x.Out)) bad.Add("dead before a second thing failed");
                var pc = checkup("slow-pc", new[] { "flow:pc|1|Right now|V|x" }); Checkups.Outage(pc, Checkups.Find("slow-pc"), down); if (pc.All.Any(x => x.Out)) bad.Add("my PC is slow answers about the line");
                var g = new GuideRun(); if (!Investigate.DoubtSaid(g, judge(x => { x.NetLost = 2; x.NetLostLately = 2; })) || g.Lv != 3 || g.Finding.Contains("DNS")) bad.Add("two of ten unanswered ends as fine: " + g.Finding);
                end(bad);
            });
            T("r119 rank: the program to close is the biggest one, never AdeeboMeter beside a bigger one, never Windows", () =>
            {
                var bad = new List<string>(); Func<string, List<AppStat>> apps = w => w.Split(' ').Select(z => new AppStat { Name = z.Split('=')[0], Count = 1, Mem = (long)(double.Parse(z.Split('=')[1], CultureInfo.InvariantCulture) * 1048576) }).ToList();
                Action<string, string, double> want = (w, k, used) => { string got = string.Join(",", HwTools.ToClose(apps(w), used).Select(a => a.Name)); if (got != k) bad.Add(w + ": " + got + ", should be " + k); };
                want("AdeeboMeter=80 python=12800 svchost=900", "python", 15000); want("node=9000 AdeeboMeter=90 zzztool=2000", "node,zzztool", 14000); want("svchost=3000 System=200 AdeeboMeter=70", "", 6000); want("AdeeboMeter=900 zzztool=300", "AdeeboMeter,zzztool", 2000); want("zzztool=60 AdeeboMeter=50", "", 7000);
                Func<string, Dictionary<string, long>> io = w => w.Split(' ').ToDictionary(z => z.Split('=')[0], z => long.Parse(z.Split('=')[1], CultureInfo.InvariantCulture) << 20);
                if (PcHealth.MoverSince(io("python=100 chrome=50"), io("python=400 chrome=52")) != "python") bad.Add("who writes now"); if (PcHealth.MoverSince(io("a=0 b=0 c=0 d=0 e=0"), io("a=10 b=9 c=9 d=9 e=9")) != "") bad.Add("a crowd has one culprit"); if (PcHealth.MoverSince(null, io("a=1")) != "" || PcHealth.MoverSince(io("a=1"), io("a=2")) != "") bad.Add("nothing moved, someone named");
                if (!HwTools.BusyNow(79, 2) || !HwTools.BusyNow(10, 100) || HwTools.BusyNow(20, 5)) bad.Add("when the quick disk test says something");
                end(bad);
            });
            T("r119 rank: a network that answers no ping isn't losing packets; real loss still is", () =>
            {
                var bad = new List<string>(); Func<int, int, List<double>> pings = (lost, ms) => Enumerable.Range(0, 20).Select(i => i < lost ? X : ms + i % 2).ToList(); Func<int, int, bool, double, string[]> v = (gw, net, reached, up) => Tools.CallRows("192.168.1.1", "1.1.1.1", pings(gw, 2), pings(net, 18), up, reached, "").First();
                Action<string, string[], string> want = (what, row, lv) => { if (row[0] != lv) bad.Add(what + ": " + row[0] + " " + row[2] + " " + row[3]); };
                want("ping blocked, TCP through", v(20, 20, true, 0.1), "3"); if ((v(20, 20, true, 0.1)[3] + v(20, 20, true, 0.1)[2]).Contains("get lost")) bad.Add("blocked ping called loss"); want("ping blocked, a router that answers", v(0, 20, true, 0.1), "3");
                want("one stray", v(0, 1, false, 0.1), "0"); want("one stray at the router", v(1, 0, false, 0.1), "0"); want("two", v(0, 2, false, 0.1), "1"); want("20% lost", v(0, 4, false, 0.1), "2"); want("nothing answers", v(0, 20, false, 0.1), "2"); want("a clean line", v(0, 0, false, 0.1), "0"); want("a backup going up", v(0, 0, false, 9), "1");
                end(bad);
            });
            T("r119 rank: an unresolved name is an answer, home addresses stay refused", () =>
            {
                var bad = new List<string>(); var was = Mcp.Resolve; bool dns = true; int asked = 0; bool home = Cfg.McpHome; Cfg.McpHome = false;
                try
                {
                    Mcp.Resolve = h => { asked++; return h == "www.microsoft.com" && dns ? new[] { System.Net.IPAddress.Parse("23.1.2.3") } : h == "nas.example.com" ? new[] { System.Net.IPAddress.Parse("192.168.1.9") } : new System.Net.IPAddress[0]; };
                    string one = Mcp.NoSuchName("https://shop.no-such-name.example/cart"); if (!one.Contains("shop.no-such-name.example can't be found, while other names can") || asked != 1) bad.Add("one name: " + one); dns = false; if (!Mcp.NoSuchName("shop.no-such-name.example").Contains("Names can't be found on this PC")) bad.Add("every name failing is called this site's fault");
                    foreach (var t in new[] { "192.168.1.1", "nas.example.com", "router", "printer.local", "localhost" }) { string b = Mcp.HomeBlocked(t); if (b == null || b == Mcp.Unresolved) bad.Add(t + " isn't refused: " + b); } if (Mcp.HomeBlocked("shop.no-such-name.example") != Mcp.Unresolved) bad.Add("pinning an unresolved name isn't refused");
                }
                finally { Mcp.Resolve = was; Cfg.McpHome = home; }
                end(bad);
            });
        }
    }
}
