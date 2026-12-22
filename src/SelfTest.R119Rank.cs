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
                string head; var m = made(i => false); m.DiskTop = 100; m.DiskTopName = "E:"; int lv = m.JudgeForTest(out head); var s = m.BuildSnap(); if (lv != 0 || s.Disk != 100 || s.DiskName != "E:" || s.DiskWin != 5) bad.Add("a copy to another drive: " + lv + " " + s.Disk + " " + head); if (Ask.Answer("pc", s, X, X, 0).Lv == 2) bad.Add("Ask calls a copy to another drive flat out");
                end(bad);
            });
        }
    }
}
