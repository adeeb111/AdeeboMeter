using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 22 Dec (the true cause): the 58 situations the tester wrote down before running anything, as a table over the one judgement
    // every page shares (Brain/Situation.cs), and the rules behind it. world: cable, healthy, unless said; X = no answer, - = not asked.
    static partial class SelfTest
    {
        static readonly string[] SitTable =
        {
            /* id | world | overall level | findings above "worth knowing", first one first */
            "N1||0|", "N2|wifi=82|0|", "N3|gw=X gwever=0|0|", "N4|net=22|0|", "N5|vpn=1 net=60 gw=3|0|", "N6|mem=84|0|", "N7|lost=1|0|",
            "N8|net=X netever=0 proxy=1 dns=20|3|", "N9|gw=60 net=18|0|", "N10|net=X other=18|0|", "N11|lost=2 other=18|0|", "N12|dns=20|0|", "N13|wifi=28 gw=3|0|", "N14|net=18|0|",
            "C1|gw=- net=- dns=- cpu=- off=0|3|", "C2|gw=- net=- dns=- cpu=- mem=-|3|", "C3|gw=X gwever=0 net=- dns=-|3|", "C4|gw=X gwever=0 net=X other=X dns=fail|2|Cut", "C5|home=0 gw=X net=X other=X dns=fail|2|Cut",
            "C6|vpn=1 net=X other=X dns=fail|2|DownVpn", "C7|cpu=- mem=-|3|", "C8|net=X other=X dns=20|2|Blocked",
            "S1|offline=1 gw=- net=- dns=-|2|Offline", "S2|offline=1 noaddr=1 gw=- net=- dns=-|2|NoAddress", "S3|gw=X net=X other=X dns=fail|2|Near", "S4|wifi=85 gw=X net=X other=X dns=fail|2|Near",
            "S5|wifi=22 gw=80 net=100|2|WifiWeak", "S6|wifi=85 gw=120 net=140|2|LinkSlow", "S7|gw=90 net=110|2|LinkSlow", "S8|net=X other=X dns=fail|2|Down", "S9|net=320 other=310|2|Slow", "S10|lost=9 other=18 olost=3 osent=9|2|Loss",
            "S11|dns=fail|2|NamesDown", "S12|dns=600|1|NamesSlow", "S13|wifi=80 net=X netever=0 other=X sign=1|2|SignIn", "S14|wifi=80 net=20 unconf=1|3|", "S15|wifi=80 net=20 sign=1|2|SignIn",
            "S16|cpu=99|2|Cpu", "S17|mem=97 memlv=2 disk=0.2|2|Memory", "S18|disk=1|2|Disk", "S19|driver=1 cpu=45|2|Driver", "S20|held=1 cpu=70|2|Held", "S21|gfx=1|2|Graphics", "S22|up=18 adds=220 net=140 gw=60|1|Upload",
            "S23|vpn=1 net=260 gw=3 other=255|2|Slow", "S24||0|", "S25|net=400 unet=20 cpu=78 other=390|2|Slow",
            "T1|cpu=99 net=X other=X dns=fail|2|Down,Cpu", "T2|memlv=2 net=320 other=300|2|Memory,Slow", "T3|cpu=99 gw=X net=X other=X dns=fail|2|Near,Cpu", "T4|wifi=25 gw=12 net=X other=X dns=fail|2|Down,WifiLow", "T5|cpu=99 dns=fail|2|NamesDown,Cpu",
            "T6|vpn=1 net=60 memlv=2|2|Memory", "T7|cpu=99 net=20 sign=1|2|SignIn,Cpu", "T8|memlv=2 lost=9 other=18 olost=3 osent=9|2|Memory,Loss", "T9|dns=600 disk=1|2|Disk,NamesSlow", "T10|wifi=30 gw=70 net=420 other=400|2|WifiWeak,Slow", "T11|wifi=25 gw=5 dns=fail|2|NamesDown,WifiLow"
        };
        static Situation.In World(string w)
        {
            var d = w.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(z => z.Split('=')).ToDictionary(z => z[0], z => z[1]);
            Func<string, string, string> s = (k, v) => { string z; return d.TryGetValue(k, out z) ? z : v; }; Func<string, double, double> n = (k, v) => { string z = s(k, ""); return z == "" ? v : z == "X" || z == "-" || z == "fail" ? double.NaN : double.Parse(z, CultureInfo.InvariantCulture); }; Func<string, bool> on = k => s(k, "0") == "1";
            var x = new Situation.In { Offline = on("offline"), NoAddress = on("noaddr"), Wifi = d.ContainsKey("wifi"), Signal = d.ContainsKey("wifi") ? (int)n("wifi", 80) : -1, Vpn = on("vpn"), Proxied = on("proxy"), HomeRouter = s("home", "1") == "1", GwEver = s("gwever", "1") == "1", NetEver = s("netever", "1") == "1", Unconfirmed = on("unconf"), SignIn = on("sign") ? 1 : 0 };
            x.GwMs = n("gw", 2); x.GwSent = s("gw", "") == "-" ? 0 : 20; x.GwLost = x.GwMiss = s("gw", "") == "X" ? 20 : 0;
            x.NetMs = n("net", 18); x.NetSent = s("net", "") == "-" ? 0 : 30; x.NetMiss = s("net", "") == "X" ? 20 : 0; x.NetLost = x.NetMiss > 0 ? 20 : (int)n("lost", 0); x.NetLostLately = Math.Min(10, x.NetLost);
            string o = s("other", "-"); x.OtherSent = o == "-" ? 0 : (int)n("osent", 9); x.OtherLost = o == "X" ? x.OtherSent : (int)n("olost", 0); x.OtherMs = n("other", double.NaN);
            x.NamesFailed = s("dns", "") == "fail"; x.NamesMs = n("dns", 20); x.NamesN = 3; x.UsualNet = n("unet", double.NaN); x.UsualGw = n("ugw", double.NaN); x.UpMbps = n("up", 0.2); x.RouterAdds = n("adds", double.NaN);
            x.Cpu = n("cpu", 12); x.Mem = n("mem", 45); x.Disk = 5; x.MemLv = (int)n("memlv", 0); x.DiskShare = n("disk", 0); x.DriverShare = n("driver", 0); x.HeldShare = n("held", 0); x.GraphicsShare = n("gfx", 0); return x;
        }
        static partial void R119SituationTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> end = bad => { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); };
            Func<Situation.Result, string> said = r => string.Join(",", r.Found.Where(f => f.Lv > 0).Select(f => f.K.ToString()));
            T("r119 situation: 58 written-down situations, each with its true cause, level and order", () =>
            {
                var bad = new List<string>(); if (SitTable.Length != 58) bad.Add("situations: " + SitTable.Length);
                foreach (var row in SitTable) { var p = row.Split('|'); var r = Situation.Judge(World(p[1])); if (r.Lv.ToString(CultureInfo.InvariantCulture) != p[2] || said(r) != p[3]) bad.Add(p[0] + ": " + r.Lv + " " + said(r) + ", should be " + p[2] + " " + p[3]); }
                end(bad);
            });
            T("r119 situation: loss needs a count, a second address decides, nothing unmeasured is cleared", () =>
            {
                var bad = new List<string>(); Func<string, Situation.Result> j = w => Situation.Judge(World(w));
                for (int n = 1; n <= 2; n++) if (j("lost=" + n).Lv != 0) bad.Add(n + " lost of 30 is called loss");
                if (!j("lost=4").Has(Situation.Kind.Loss) || j("lost=4").Lv != 1) bad.Add("4 of 30 with no second address: worth a look, not red - " + said(j("lost=4")));
                if (j("lost=9 other=18 osent=9").Lv != 0) bad.Add("9 lost at one address, none at the other, is only that address");
                if (j("lost=9 other=18 osent=2").Lv == 0) bad.Add("two answers of another address clear nothing");
                if (j("net=X").Lv != 1 || j("net=X other=X dns=fail").Lv != 2) bad.Add("red before a second thing failed");
                if (j("net=320").Lv != 2 || j("net=320 other=20").Lv != 0) bad.Add("a slow measuring address");
                foreach (var w in new[] { "net=-", "cpu=-", "net=- gw=X gwever=0", "gw=X gwever=0 net=20 cpu=-", "net=20 unconf=1" }) if (j(w).Lv != 3) bad.Add(w + " ends as " + j(w).Lv);
                foreach (Situation.Part p in Enum.GetValues(typeof(Situation.Part))) { var r = j("gw=- net=- dns=- cpu=- mem=-"); if (p != Situation.Part.Web && r.Of(p) != 3) bad.Add(p + " cleared with nothing measured"); }
                var dead = j("net=X other=X dns=fail"); if (dead.Has(Situation.Kind.NamesDown) || dead.Of(Situation.Part.Names) != 3) bad.Add("names are blamed on a dead line");
                if (j("net=650 unet=600").Lv != 0) bad.Add("a satellite's own distance is an alarm"); if (j("gw=60 net=18 ugw=3").Lv != 0) bad.Add("a router slow only to its own ping");
                if (j("gw=60 net=62 ugw=3").Lv != 2) bad.Add("a slow first hop");
                end(bad);
            });
            T("r119 situation: every fault keeps its place when a second one joins it", () =>
            {
                /* any pair of a PC fault and a network fault: both are said, and neither part ends up fine */
                var bad = new List<string>();
                foreach (var pc in new[] { "cpu=99", "memlv=2", "disk=1", "driver=1", "held=1", "gfx=1" }) foreach (var net in new[] { "net=X other=X dns=fail", "gw=X net=X other=X", "net=320 other=300", "lost=9 other=18 olost=3 osent=9", "dns=fail", "dns=600", "gw=90 net=110", "sign=1" })
                    { var r = Situation.Judge(World(pc + " " + net)); if (r.Second == null || r.Of(Situation.Part.Pc) == 0 || !r.NetFault || SituationNow.AlsoEn(r.Second) == "") bad.Add(pc + " + " + net + ": " + said(r)); }
                end(bad);
            });
            T("r119 situation: Home, Ask and The internet is slow name the same part at the same moment", () =>
            {
                var bad = new List<string>(); double X = double.NaN; string head;
                Func<Action<Monitor>, Monitor> mon = set => { var m = new Monitor(); lock (m.L) { m.AdapterKind = "LAN"; m.Adapter = "Ethernet"; m.IfaceId = "eth0"; m.Gateway = "192.168.1.1"; m.PhysUp = true; m.LinkRead = true; m.NetIcmpEver = true; } for (int i = 0; i < 30; i++) { m.Cpu.Add(12); m.Mem.Add(45); m.Commit.Add(50); m.Disk.Add(5); m.Up.Add(0.1); m.Down.Add(1); } for (int i = 0; i < 5; i++) m.Dns.Add(20); for (int i = 0; i < 30; i++) { m.GwSample(2); m.NetSample(18, "1.1.1.1", -1); } set(m); return m; };
                Action<string, Situation.Kind, Action<Monitor>> same = (what, k, set) =>
                {
                    var m = mon(set); int lv = m.JudgeForTest(out head); var s = m.BuildSnap(); m.Latest = s; if (s.Sit == null || s.Sit.Top == null || s.Sit.Top.K != k) { bad.Add(what + ": Home sees " + (s.Sit == null ? "-" : said(s.Sit)) + " - " + head); return; }
                    var a = Ask.Answer("down", s, X, X, 0); var g = new GuideRun(); Investigate.Slow(m, g, X, new PcRecord.Capture { Who = "app", Lv = 1 });
                    if (a.Lv != lv || g.Lv != lv) bad.Add(what + ": levels Home " + lv + ", Ask " + a.Lv + " (" + a.Title + "), slow " + g.Lv + " (" + g.Finding + ")");
                };
                Action<Monitor> dead = m => { for (int i = 0; i < 6; i++) { m.NetSample(X, "1.1.1.1", -1); m.OtherForTest(X); } lock (m.L) { m.DnsFailedLast = true; m.Dns.Add(X); } };
                same("line down", Situation.Kind.Down, dead); same("router gone", Situation.Kind.Near, m => { dead(m); for (int i = 0; i < 6; i++) m.GwSample(X); });
                same("names down", Situation.Kind.NamesDown, m => { lock (m.L) { m.DnsFailedLast = true; m.Dns.Add(X); } });
                same("slow line", Situation.Kind.Slow, m => { for (int i = 0; i < 6; i++) { m.NetSample(320, "1.1.1.1", -1); m.OtherForTest(310); } });
                same("loss", Situation.Kind.Loss, m => { for (int i = 0; i < 27; i++) m.NetSample(i % 3 == 0 ? X : 18, "1.1.1.1", -1); for (int i = 0; i < 9; i++) m.OtherForTest(i % 3 == 0 ? X : 18); });
                same("busy PC", Situation.Kind.Cpu, m => { for (int i = 0; i < 10; i++) m.Cpu.Add(99); });
                foreach (var one in new Action<Monitor>[] { m => { }, m => m.NetSample(X, "1.1.1.1", -1), m => { m.NetSample(X, "1.1.1.1", -1); m.NetSample(18, "1.1.1.1", -1); }, m => m.Dns.Add(900) })
                { var m = mon(one); int lv = m.JudgeForTest(out head); var s = m.BuildSnap(); m.Latest = s; var a = Ask.Answer("slow", s, X, X, 0); var g = new GuideRun(); Investigate.Slow(m, g, X, new PcRecord.Capture { Who = "app", Lv = 1 }); if (lv != 0 || a.Lv != 0 || g.Lv != 0) bad.Add("a healthy line, or one lost reply: " + lv + " " + head + " / " + a.Lv + " " + a.Title + " / " + g.Lv + " " + g.Finding); }
                /* the measuring address dead, another one answering: no outage is logged */
                var o = mon(m => { }); for (int i = 0; i < 6; i++) { o.OtherForTest(18); o.NetSample(X, "1.1.1.1", -1); } if (o.Events.Recent(50).Any(e => e.Kind == "inet" && e.Lv == 2)) bad.Add("an outage logged while another address answers");
                end(bad);
            });
            T("r119 situation: It felt slow and the provider's message claim only what was found", () =>
            {
                var bad = new List<string>(); var none = new Dictionary<int, double>(); var week = new Dictionary<int, double> { { 20, 3 } };
                string q = IspReport.Short(none, false, true, false, false, "", 0, 0, 600, 5); if (q.Contains("losing") || q.Contains("Could you check")) bad.Add("a clean test complains: " + q);
                q = IspReport.Short(none, false, true, false, false, "", 3, 0, 0, 5); if (q.Contains("losing") || q.Contains("no packet loss")) bad.Add("can't tell: " + q);
                q = IspReport.Short(none, true, true, false, false, "provider", 2, 60, 600, 5); if (!q.Contains("60") || !q.Contains("600") || !q.Contains("Could you check")) bad.Add("counts: " + q);
                q = IspReport.Short(none, false, true, false, false, "home", 2, 60, 600, 5); if (q.Contains("Could you check") || q.Contains("found no problem")) bad.Add("loss at home put to the provider: " + q);
                q = IspReport.Short(week, false, true, false, false, "", 0, 0, 600, 5); if (!q.Contains("20:00") || !q.Contains("ran clean")) bad.Add("the week's hours, clean now: " + q);
                Func<double, double, PcRecord.Pt> pt = (net, gw) => new PcRecord.Pt { T = DateTime.Now, Cpu = 10, Busy = 5, DiskMs = 2, Faults = 5, Perf = 100, Dpc = 1, Mem = 40, Net = net, Gw = gw }; var pts = Enumerable.Range(0, 12).Select(i => pt(18, 2)).ToList();
                foreach (var w in new[] { "dns=fail", "gw=X net=X other=X dns=fail", "offline=1 gw=- net=- dns=-", "sign=1" }) { var c = PcRecord.Judge(pts, DateTime.Now, Situation.Judge(World(w))); if (c.Who != "internet" || c.Lv != 2 || c.Text.Contains("was fine (")) bad.Add(w + ": " + c.Who + " " + c.Text); }
                if (PcRecord.Judge(pts, DateTime.Now, Situation.Judge(World("net=20 unconf=1"))).Who == "app") bad.Add("an unconfirmed internet is cleared");
                if (PcRecord.Judge(Enumerable.Range(0, 12).Select(i => pt(18, 60)).ToList(), DateTime.Now).Who != "app") bad.Add("a router slow only to its own ping");
                end(bad);
            });
        }
    }
}
