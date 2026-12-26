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
            "S16|cpu=99|2|Cpu", "S17|mem=97 memlv=2 disk=0.2|2|Memory", "S18|disk=1|2|Disk", "S19|driver=1 cpu=45|2|Driver", "S20|held=1 cpu=70|2|Held", "S21|gfx=1|2|Graphics", "S22|up=18 adds=220 net=140|1|Upload",
            "S23|vpn=1 net=260 gw=3 other=255|2|Slow", "S24||0|", "S25|net=400 unet=20 cpu=78 other=390|2|Slow",
            "T1|cpu=99 net=X other=X dns=fail|2|Down,Cpu", "T2|memlv=2 net=320 other=300|2|Memory,Slow", "T3|cpu=99 gw=X net=X other=X dns=fail|2|Near,Cpu", "T4|wifi=25 gw=12 net=X other=X dns=fail|2|Down,WifiLow", "T5|cpu=99 dns=fail|2|NamesDown,Cpu",
            "T6|vpn=1 net=60 memlv=2|2|Memory", "T7|cpu=99 net=20 sign=1|2|SignIn,Cpu", "T8|memlv=2 lost=9 other=18 olost=3 osent=9|2|Memory,Loss", "T9|dns=600 disk=1|2|Disk,NamesSlow", "T10|wifi=30 gw=70 net=420 other=400|2|WifiWeak,Slow", "T11|wifi=25 gw=5 dns=fail|2|NamesDown,WifiLow"
        };
        static Situation.In World(string w)
        {
            var d = w.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(z => z.Split('=')).ToDictionary(z => z[0], z => z[1]);
            Func<string, string, string> s = (k, v) => { string z; return d.TryGetValue(k, out z) ? z : v; }; Func<string, double, double> n = (k, v) => { string z = s(k, ""); return z == "" ? v : z == "X" || z == "-" || z == "fail" ? double.NaN : double.Parse(z, CultureInfo.InvariantCulture); }; Func<string, bool> on = k => s(k, "0") == "1";
            var x = new Situation.In { Offline = on("offline"), NoAddress = on("noaddr"), Wifi = d.ContainsKey("wifi"), Signal = d.ContainsKey("wifi") ? (int)n("wifi", 80) : -1, Vpn = on("vpn"), Proxied = on("proxy"), HomeRouter = s("home", "1") == "1", GwEver = s("gwever", "1") == "1", NetEver = s("netever", "1") == "1", Unconfirmed = on("unconf"), SignIn = on("sign") ? 1 : 0, Page = (int)n("page", 0), NamesLately = on("lately") }; if (on("out")) { x.OutFrom = new DateTime(2026, 12, 22, 14, 2, 0); x.OutTo = new DateTime(2026, 12, 22, 14, 5, 0); }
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
                var bad = new List<string>();
                foreach (var way in new[] { "old", "gone", "fresh" })
                {
                    var o = World("net=X other=18 dns=fail"); o.OtherOld = way == "old"; o.OtherGone = way == "gone"; string got = said(Situation.Judge(o)), want = way == "fresh" ? "NamesDown" : "Down";
                    if (got != want) bad.Add("an outage with the other address " + way + ": " + got + ", should be " + want);
                } if (SitTable.Length != 58) bad.Add("situations: " + SitTable.Length);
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
            T("r119 situation: the link is judged by its own count and spread, hops are compared as rates", () =>
            {
                var bad = new List<string>(); Func<Action<Situation.In>, Situation.Result> j = set => { var x = World("net=18"); x.GwSent = 30; x.OtherSent = 0; set(x); return Situation.Judge(x); };
                Action<string, string, int, Action<Situation.In>> want = (what, k, lv, set) => { var r = j(set); if (said(r) != k || r.Lv != lv) bad.Add(what + ": " + r.Lv + " " + said(r) + ", should be " + lv + " " + k); };
                want("a bad cable", "LinkLoss", 2, x => { x.GwLost = 6; x.NetLost = 5; x.NetLostLately = 2; });
                want("thin loss over the long count", "LinkLoss", 1, x => { x.GwLost = 1; x.GwLongLost = 10; x.GwLongSent = 120; x.NetLongLost = 4; x.NetLongSent = 60; });
                want("a router that drops only its own pings", "", 0, x => { x.GwLost = 9; x.NetLongSent = 120; });
                want("far more loss past the router", "LinkLoss,Loss", 2, x => { x.GwLost = 8; x.GwSent = 60; x.NetLost = 14; x.NetLostLately = 5; });
                want("one lost at the router", "", 0, x => { x.GwLost = 1; });
                want("answers that jump, on the way through too", "LinkSwing", 1, x => { x.GwSwing = 0.3; x.GwHigh = 90; x.NetSwing = 0.3; });
                want("a router whose own answers jump", "", 0, x => { x.GwSwing = 0.5; x.GwHigh = 90; });
                want("slow names on a satellite line", "", 0, x => { x.NetMs = 620; x.UsualNet = 600; x.NamesMs = 1300; });
                want("slow names on a quick line", "NamesSlow", 1, x => { x.NamesMs = 600; });
                Func<int, int, double> shown = (lost, sent) => AdeeboMeter.Situation.LossShown(Enumerable.Range(0, sent).Select(i => i < lost ? 1.0 : 0).ToArray());
                if (shown(1, 12) != 0 || shown(1, 20) != 0 || shown(2, 20) != 2 || shown(5, 20) != 25 || shown(3, 3) != 100 || !double.IsNaN(shown(0, 0))) bad.Add("loss shown: " + shown(1, 12) + " " + shown(2, 20) + " " + shown(5, 20));
                want("the first seconds on a network", "", 3, x => { x.NetSent = 1; x.Few = true; });
                if (!j(x => { }).LinkClean || j(x => { x.GwLost = 2; }).LinkClean || j(x => { x.Wifi = true; x.Signal = 28; }).LinkClean || j(x => { x.GwSwing = 0.3; x.NetSwing = 0.3; }).LinkClean) bad.Add("\"your router answers normally\" beside a doubtful link");
                int l, s; double h; double X = double.NaN; Situation.Count(new[] { 2, X, X, X, X, X, 2, 2, X, 2.0 }, out l, out s); if (l != 1 || s != 5) bad.Add("an outage that's over counts as loss: " + l + "/" + s);
                Situation.Count(new[] { 2.0, 2, X, X, X, X }, out l, out s); if (l != 4) bad.Add("one going on now doesn't count: " + l);
                if (Situation.Swing(Enumerable.Range(0, 30).Select(i => i % 3 == 0 ? 90.0 : 3).ToArray(), out h) < 0.3 || h != 90) bad.Add("swing"); if (Situation.Swing(Enumerable.Range(0, 30).Select(i => 3.0 + i % 9).ToArray(), out h) != 0) bad.Add("a calm link swings");
                end(bad);
            });
            T("r119 situation: steady - healthy lines stay quiet, a coming-and-going fault stays said, a repair clears", () =>
            {
                /* the real rings and rules at the default pace: the router every 2 s, the internet every 15 s, no second address asked. Before = null and no spells is the judge without memory */
                var bad = new List<string>(); double X = double.NaN; const int day = 5760;
                double usual = 20; Action<int, Situation.Result> seen = null;
                Func<int, int, bool, Func<Random, int, double[]>, int, double[]> run = (seed, steps, steady, line, repairAt) =>
                {
                    /* answers: raised, changes, share bad, steps to show, steps to clear after repairAt, changes between showing and the repair */
                    var rnd = new Random(seed); var g = new List<double>(); var n = new List<double>(); var mk = new List<double>(); var wh = new List<double>(); var dn = new List<double>(); double seq = 0; Situation.Result held = null; bool was = false; int raised = 0, flips = 0, sick = 0, show = -1, clear = -1, midFlips = 0;
                    for (int t = -130; t < steps; t++)
                    {
                        for (int i = 0; i < 7 + (t & 1); i++) { g.Add(line(rnd, t)[0]); seq++; } var ln = line(rnd, t); n.Add(ln[1]); mk.Add(seq); wh.Add(t * 15); if (g.Count > 320) g.RemoveRange(0, g.Count - 320); if (n.Count > 120) { n.RemoveAt(0); mk.RemoveAt(0); wh.RemoveAt(0); }
                        if ((t & 3) == 0) { dn.Add(ln.Length > 2 ? ln[2] : rnd.NextDouble() < 0.005 && rnd.NextDouble() < 0.005 ? X /* ProbeDns asks a second name before it says failed */ : rnd.NextDouble() < 0.01 ? 400 + rnd.NextDouble() * 400 : 20); if (dn.Count > 12) dn.RemoveAt(0); }
                        var ga = g.ToArray(); var na = n.ToArray(); if (t < 0 && t < -10) continue; var x = new Situation.In { GwEver = true, NetEver = true, HomeRouter = true, Cpu = 10, Mem = 40, NamesMs = 20, NamesN = 3, UsualGw = steady ? 4 : X, UsualNet = steady ? usual : X, Signal = -1, Before = steady ? held : null };
                        SituationNow.Rings(x, ga.Skip(Math.Max(0, ga.Length - 30)).ToArray(), na.Skip(Math.Max(0, na.Length - 30)).ToArray(), na.Skip(Math.Max(0, na.Length - 20)).Select(v => double.IsNaN(v) ? 1.0 : 0).ToArray(), ga.Skip(Math.Max(0, ga.Length - 120)).ToArray(), na, 0, 40); if (steady) { SituationNow.Same(x, ga, seq, na, mk.ToArray(), wh.ToArray(), 40, 3); var da = dn.ToArray(); SituationNow.Lookups(x, da); var d5 = da.Skip(Math.Max(0, da.Length - 5)).ToArray(); x.NamesMs = Monitor.DnsMedian(d5); x.NamesN = d5.Count(v => !double.IsNaN(v)); x.NamesFailed = x.NamesFailRun > 0; }
                        if (!steady) x.NetSpells = x.GwSpells = 0; held = Situation.Judge(x); if (seen != null) seen(t, held); bool now = held.Lv > 0 && held.Lv < 3; if (t < 0) { was = now; continue; }
                        if (now) sick++; if (now != was) { flips++; if (now) raised++; if (show >= 0 && t < repairAt) midFlips++; } if (now && show < 0) show = t; if (repairAt > 0 && t >= repairAt) { if (now) clear = -1; else if (clear < 0) clear = t - repairAt; } was = now;
                    }
                    return new[] { raised, flips, (double)sick / steps, show, clear, midFlips };
                };
                Func<Random, double, double, double> one = (r, ms, loss) => r.NextDouble() < loss ? X : ms + r.NextDouble() * 4;
                var good = new Dictionary<string, Func<Random, int, double[]>> { { "0.5% random loss", (r, t) => new[] { one(r, 3, 0.005), one(r, 18, 0.005) } }, { "1% random loss", (r, t) => new[] { one(r, 3, 0.01), one(r, 18, 0.01) } },
                    { "Wi-Fi swings, 0.5% loss", (r, t) => { double j = r.NextDouble() < 0.08 ? 20 + r.NextDouble() * 100 : 0, k = r.NextDouble() < 0.08 ? 20 + r.NextDouble() * 100 : 0; return new[] { one(r, 5 + j, 0.005), one(r, 25 + k, 0.005) }; } }, { "a satellite's 600 ms", (r, t) => new[] { one(r, 3, 0.005), one(r, 600, 0.005), 900 + r.NextDouble() * 500 } } };
                foreach (var kv in good) foreach (bool st in new[] { false, true })
                {
                    usual = kv.Key.StartsWith("a sat", StringComparison.Ordinal) ? 602 : 20; if (!st && usual > 100) continue; double a = 0, f = 0; for (int seed = 1; seed <= 4; seed++) { var z = run(seed * 119, day * 10, st, kv.Value, 0); a += z[0]; f += z[1]; } a /= 40; f /= 40;
                    sb.AppendLine("      " + kv.Key + (st ? ", steady" : ", no memory") + ": false alarms " + a.ToString("0.00", CultureInfo.InvariantCulture) + " a day, changes " + f.ToString("0.00", CultureInfo.InvariantCulture) + " a day"); if (st && a > (kv.Key.StartsWith("Wi-Fi", StringComparison.Ordinal) ? 0.5 : 0.1)) bad.Add(kv.Key + ": " + a.ToString("0.00", CultureInfo.InvariantCulture) + " false alarms a day");
                }
                usual = 20; var sickLines = new Dictionary<string, Func<Random, int, double[]>> { { "10% loss past the router", (r, t) => new[] { one(r, 3, 0), one(r, 18, t >= 0 && t < 240 ? 0.1 : 0) } }, { "10% loss on the link", (r, t) => new[] { one(r, 3, t >= 0 && t < 240 ? 0.1 : 0), one(r, 18, t >= 0 && t < 240 ? 0.1 : 0) } },
                    { "a minute down, two up", (r, t) => new[] { one(r, 3, 0), one(r, 18, t >= 0 && t < 240 && t % 12 < 4 ? 1 : 0) } }, { "names fail every third time", (r, t) => new[] { one(r, 3, 0), one(r, 18, 0), t >= 0 && t < 240 && t / 4 % 3 == 0 ? X : 20 } }, { "a minute slow, two quick", (r, t) => new[] { one(r, 3, 0), one(r, t >= 0 && t < 240 && t % 12 < 4 ? 300 : 18, 0) } } };
                foreach (var kv in sickLines) foreach (bool st in new[] { false, true })
                {
                    if (!st && kv.Key.StartsWith("names", StringComparison.Ordinal)) continue;
                    var show = new List<double>(); var clear = new List<double>(); double flips = 0; for (int seed = 1; seed <= 20; seed++) { var z = run(seed * 7, 480, st, kv.Value, 240); show.Add(z[3] < 0 ? 999 : z[3] / 4); clear.Add(z[4] < 0 ? 999 : z[4] / 4); flips += z[5]; }
                    double s = Ring.Middle(show.ToArray()), c = Ring.Middle(clear.ToArray()); flips /= 20; sb.AppendLine("      " + kv.Key + (st ? ", steady" : ", no memory") + ": shows after " + s.ToString("0.0", CultureInfo.InvariantCulture) + " min, " + flips.ToString("0.0", CultureInfo.InvariantCulture) + " changes in the hour, clears " + c.ToString("0.0", CultureInfo.InvariantCulture) + " min after the repair (slowest " + clear.Max().ToString("0.0", CultureInfo.InvariantCulture) + ")");
                    if (st && (s > 20 /* 15 s apart, thin loss takes that long to be more than luck */ || c > 10 || flips > 6)) bad.Add(kv.Key + ": shows " + s + ", clears " + c + ", changes " + flips);
                }
                /* the router itself goes away for a minute every five: the last one is out of its own four minutes while the internet remembers ten. Never "past your router" */
                foreach (int every in new[] { 12, 20, 32 })
                {
                    string wrong = ""; int told = 0; seen = (t, r) => { if (t < every + 8 || t >= 240 || r.Lv == 0) return; if (r.LinkClean) wrong = "cleared at " + t + ": " + said(r); else if (r.Has(Situation.Kind.LinkLoss) || r.Has(Situation.Kind.Near)) told++; };
                    for (int seed = 1; seed <= 3; seed++) run(seed, 240, true, (r, t) => t > 0 && t % every < 4 ? new[] { X, X } : new[] { one(r, 3, 0), one(r, 18, 0) }, 0); if (wrong != "") bad.Add("the router drops out every " + every * 15 + " s, yet it's " + wrong); if (every < 32 && told == 0) bad.Add("the router dropping out every " + every * 15 + " s is never named");
                }
                seen = null;
                var w = World("net=18"); w.NetBad = 8; w.NetSpells = 2; w.NetSpan = 40; w.NetCalm = 3; var cg = Situation.Judge(w); if (!cg.Has(Situation.Kind.Flaky) || cg.Lv != 1) bad.Add("two spells: " + said(cg)); w.NetSpells = 1; if (Situation.Judge(w).Lv != 0) bad.Add("one spell that's over is an alarm");
                end(bad);
            });
            T("r119 situation: the router is cleared only over its own record, a second address's connection never clears loss", () =>
            {
                var bad = new List<string>(); double X = double.NaN; string head;
                Func<Monitor> mon = () => { var m = new Monitor(); lock (m.L) { m.AdapterKind = "LAN"; m.Adapter = "Ethernet"; m.IfaceId = "eth0"; m.Gateway = "192.168.1.1"; m.PhysUp = true; m.LinkRead = true; m.NetIcmpEver = true; } for (int i = 0; i < 30; i++) { m.Cpu.Add(12); m.Mem.Add(45); m.Commit.Add(50); m.Disk.Add(5); } for (int i = 0; i < 6; i++) m.Dns.Add(20); return m; };
                Action<Monitor, int, double, double> go = (m, n, gw, net) => { for (int i = 0; i < n; i++) { for (int k = 0; k < 7; k++) m.GwSample(gw); m.NetSample(net, "1.1.1.1", -1); } };
                var a = mon(); go(a, 20, 2, 18); go(a, 4, X, X); go(a, 6, 2, 18); go(a, 4, X, X); go(a, 1, 2, 18); a.JudgeForTest(out head); if (!a.Sit.Has(Situation.Kind.LinkLoss) || a.Sit.LinkClean) bad.Add("the router took the internet down twice: " + said(a.Sit) + " - " + head);
                a = mon(); go(a, 20, 2, 18); go(a, 4, 2, X); go(a, 6, 2, 18); go(a, 4, 2, X); go(a, 1, 2, 18); a.JudgeForTest(out head); if (!a.Sit.Has(Situation.Kind.Flaky) || !a.Sit.LinkClean) bad.Add("the line stopped twice, the router never: " + said(a.Sit) + " clean " + a.Sit.LinkClean);
                var gap = World("net=320"); SituationNow.Same(gap, Enumerable.Repeat(2.0, 30).ToArray(), 30, Enumerable.Repeat(320.0, 20).ToArray(), Enumerable.Range(1, 20).Select(i => Math.Min(30.0, i * 3)).ToArray(), Enumerable.Range(1, 20).Select(i => i * 15.0).ToArray(), 40, 3); if (gap.GwCover || Situation.Judge(gap).LinkClean) bad.Add("a gap in the router's record is cleared");
                a = mon(); go(a, 10, 2, 18); go(a, 8, 2, 320); a.JudgeForTest(out head); if (!a.Sit.Has(Situation.Kind.Slow) || !a.Sit.LinkClean) bad.Add("a slow line behind a router that answered all through: " + said(a.Sit));
                a = mon(); go(a, 20, 2, 18); go(a, 3, X, X); go(a, 4, 2, X); a.OtherSample(X, X); lock (a.L) { a.DnsFailedLast = true; a.Dns.Add(X); } a.JudgeForTest(out head); if (!a.Sit.Has(Situation.Kind.Cut)) bad.Add("the router is back, the internet isn't: " + said(a.Sit)); var g = new GuideRun(); Investigate.Slow(a, g, X, new PcRecord.Capture { Who = "app", Lv = 1 }); if (g.Finding.Contains("isn't answering at all")) bad.Add("a router that answers is said not to: " + g.Finding);
                /* B: 20% loss; every lost ping of the second address is reached by a connection */
                a = mon(); for (int i = 0; i < 40; i++) { for (int k = 0; k < 7; k++) a.GwSample(2); a.NetSample(i % 5 == 4 ? X : 18, "1.1.1.1", -1); a.OtherSample(i % 5 == 2 ? X : 18, 18); } a.JudgeForTest(out head); if (!a.Sit.Has(Situation.Kind.Loss)) bad.Add("20% loss cleared by connections: " + said(a.Sit));
                a = mon(); go(a, 20, 2, 18); for (int i = 0; i < 5; i++) { a.NetSample(X, "1.1.1.1", -1); a.OtherSample(X, 30); } a.JudgeForTest(out head); if (a.Sit.NoWayOut) bad.Add("a connection gets out, yet it's an outage: " + said(a.Sit));
                a = mon(); go(a, 20, 2, 18); a.ViaTcpNow = true; a.NetSample(40, "1.1.1.1", -1); a.ViaTcpNow = false; if (a.NetLong.Values(120).Length != 20) bad.Add("a ping rescued by a connection counts as an answer");
                /* 22 Dec: no ping here, connections only: a lost first packet comes back after 1 s - likely loss, never measured loss, never an outage */
                Func<int, Func<int, double>, Monitor> tcp = (n, net) => { var m = mon(); lock (m.L) m.NetIcmpEver = false; for (int i = 0; i < n; i++) { for (int k = 0; k < 7; k++) m.GwSample(2); m.ViaTcpNow = true; m.NetSample(net(i), "1.1.1.1", -1); m.ViaTcpNow = false; } return m; };
                a = tcp(30, i => i % 10 == 2 || i % 10 == 5 ? 1008 : i % 10 == 8 ? X : 6 + i % 3 * 5); a.JudgeForTest(out head); if (!a.Sit.Has(Situation.Kind.Loss) && !a.Sit.Has(Situation.Kind.Flaky)) bad.Add("30% of the connections lose their first packet: " + said(a.Sit) + " - " + head); if (a.NetLostN != 3) bad.Add("late answers in the loss figure: " + a.NetLostN);
                a = tcp(30, i => i % 5 == 2 ? 1008 : 6 + i % 3 * 5); a.JudgeForTest(out head); { var f = a.Sit.Get(Situation.Kind.Loss); if (f == null || f.Late == 0 || f.Lv != 1 || f.S != Situation.Sure.Possible) bad.Add("late connections: " + said(a.Sit) + " - " + head); if (a.NetLostN != 0 || a.Loss.Avg(20) != 0) bad.Add("late answers counted as measured loss"); if (head.Contains("losing")) bad.Add("a guess said as a fact: " + head); }
                a = tcp(10, i => i == 6 ? 1200 : 10); a.JudgeForTest(out head); if (a.Loss.Avg(20) != 0 || a.Sit.Has(Situation.Kind.Loss)) bad.Add("one slow connection is loss: " + said(a.Sit));
                a = tcp(30, i => i < 22 ? 6 : 1008); a.JudgeForTest(out head); if (a.Sit.NoWayOut) bad.Add("every connection gets through late, yet it's an outage: " + said(a.Sit));
                a = tcp(30, i => 6 + i % 3 * 10); a.JudgeForTest(out head); if (a.Sit.Lv == 1 || a.Sit.Lv == 2 || a.NetLostN != 0) bad.Add("a healthy line without ping: " + said(a.Sit) + " level " + a.Sit.Lv + ", lost " + a.NetLostN);
                a = tcp(30, i => 640 + i % 5 * 90); if (a.NetLostN != 0) bad.Add("a satellite's slow answers count as lost: " + a.NetLostN);
                if (Monitor.SecondTry(1200, new[] { 9.0, 10, 11 }) || Monitor.SecondTry(1008, new[] { 6.0, 7 }) || Monitor.SecondTry(700, new[] { 6.0, 7, 8 }) || !Monitor.SecondTry(1008, new[] { 6.0, 7, 8, X })) bad.Add("which late answer looks like a second try");
                /* C, D, H */
                var x = World("dns=fail"); x.NamesFirst = true; var r = Situation.Judge(x); if (r.Has(Situation.Kind.NamesDown) || r.Lv != 1 || !r.Has(Situation.Kind.Quiet)) bad.Add("names fail before the internet was asked again: " + said(r)); x = World("dns=fail lost=1"); x.NetMiss = 1; if (Situation.Judge(x).Has(Situation.Kind.NamesDown)) bad.Add("names blamed over an unanswered internet"); x.NetMiss = 2; if (!Situation.Judge(x).Has(Situation.Kind.Down)) bad.Add("two witnesses: " + said(Situation.Judge(x)));
                x = World("dns=20"); x.NamesOf = 12; x.NamesFails = x.NamesBad = 2; x.NamesCalm = 1; r = Situation.Judge(x); if (r.Lv != 1 || !r.Has(Situation.Kind.NamesSlow)) bad.Add("a name server on and off: " + said(r)); x.NamesCalm = 6; if (Situation.Judge(x).Lv != 0) bad.Add("a name server that works again"); x.NamesCalm = 1; x.NetDrops = 1; if (Situation.Judge(x).Lv != 0) bad.Add("names that failed with the line");
                x = World("net=75 unet=18"); x.NetMsLong = 74; if (Situation.Judge(x).Lv != 1) bad.Add("four times the usual delay for ten minutes is fine"); x.NetMsLong = 19; if (Situation.Judge(x).Lv != 0) bad.Add("a short rise is an alarm"); x = World("gw=80 net=40"); x.GwMsSame = 38; if (!Situation.Judge(x).Has(Situation.Kind.LinkSlow)) bad.Add("a router getting slower is dismissed: " + said(Situation.Judge(x))); x = World("gw=40 net=27"); x.GwMsSame = 8; if (Situation.Judge(x).Lv != 0) bad.Add("half a minute of slow router pings is an alarm: " + said(Situation.Judge(x)));
                end(bad);
            });
            T("r119 situation: far away isn't slow, a web page is tried before all is well, sentences stand on their own", () =>
            {
                var bad = new List<string>(); double X = double.NaN; Func<double, PcRecord.Pt> pt = net => new PcRecord.Pt { T = DateTime.Now, Cpu = 10, Busy = 5, DiskMs = 2, Faults = 5, Perf = 100, Dpc = 1, Mem = 40, Net = net, Gw = 2 };
                var sat = Enumerable.Range(0, 12).Select(i => pt(610)).ToList(); var c = PcRecord.Judge(sat, DateTime.Now, Situation.Judge(World("net=610 unet=600 page=1"))); if (c.Who != "app") bad.Add("a satellite's own delay is It felt slow's culprit: " + c.Text); c = PcRecord.Judge(sat, DateTime.Now, Situation.Judge(World("net=610 unet=20"))); if (c.Who != "internet" || c.Lv != 2) bad.Add("a line gone slow: " + c.Who + " " + c.Lv);
                foreach (var one in new[] { new[] { "", "refused", "1" }, new[] { "", "", "0" }, new[] { "", "off", "0" }, new[] { "a sign-in page", "", "1" } }) { var g = new GuideRun(); g.Conclude(0, "fine"); Investigate.PageSaid(g, one[0], one[1]); if (g.Lv.ToString(CultureInfo.InvariantCulture) != one[2]) bad.Add("page '" + one[0] + "' '" + one[1] + "': " + g.Lv); }
                foreach (var row in SitTable) { var p = row.Split('|'); var r = Situation.Judge(World(p[1])); var b = new BreakResult(); for (int i = 0; i < 6; i++) b.Lv[i] = 0; BreakCheck.Verdict(b, false); BreakCheck.SameColour(b, r); if (b.Level > 0 && (b.Verdict == L.T("No break - the way out works") || b.Why == "")) bad.Add(p[0] + ": " + b.Verdict + " / " + b.Why); }
                end(bad);
            });
            T("r119 situation: past and now, a split VPN and the same colour", () =>
            {
                var bad = new List<string>(); var m = new Monitor(); lock (m.L) { m.AdapterKind = "LAN"; m.Adapter = "Ethernet"; m.Gateway = "192.168.1.1"; }
                Func<int, GuideRun> drops = n => { var g = new GuideRun(); Investigate.DropsVerdict(m, g, Enumerable.Range(1, n).Select(i => new Timeline.Ev { T = DateTime.Now.AddHours(-i), Kind = "inet", Lv = 2, Text = "Internet quiet" }).ToList(), 24); return g; };
                if (drops(1).Lv != 1) bad.Add("one gap that's over: " + drops(1).Lv); if (drops(4).Lv != 2) bad.Add("four gaps: " + drops(4).Lv);
                if (drops(1).Finding.Contains("Wi-Fi")) bad.Add("Wi-Fi on a cable: " + drops(1).Finding);
                foreach (bool part in new[] { true, false }) { var r = new BreakResult { VpnPart = part }; for (int i = 0; i < 6; i++) r.Lv[i] = 0; BreakCheck.Verdict(r, true); if (r.Why.Contains(L.T("Your VPN is on - everything goes through it.")) == part) bad.Add("split " + part + ": " + r.Why); }
                var b = new BreakResult(); for (int i = 0; i < 6; i++) b.Lv[i] = 0; BreakCheck.Verdict(b, false); BreakCheck.SameColour(b, Situation.Judge(World("net=320 other=310"))); if (b.Level != 2) bad.Add("a slow line is " + b.Level + " here, red on Home");
                end(bad);
            });
            T("r119 situation: nothing is cleared or blamed past what was measured, a rule matches its own row", () =>
            {
                var bad = new List<string>(); double X = double.NaN; string head;
                /* 1: It felt slow */
                Func<double, bool, PcRecord.Pt> pt = (cpu, lost) => new PcRecord.Pt { T = DateTime.Now, Cpu = cpu, Busy = 5, DiskMs = 2, Faults = 5, Perf = 100, Dpc = 1, Mem = 40, Net = lost ? X : 18, Gw = 2, Lost = lost }; var quiet = Enumerable.Range(0, 12).Select(i => pt(10, false)).ToList(); var hole = Enumerable.Range(0, 12).Select(i => pt(10, i == 5)).ToList(); var busy = Enumerable.Range(0, 12).Select(i => pt(99, false)).ToList();
                foreach (var w in new[] { "", "page=-1", "page=1 lately=1" }) { var c = PcRecord.Judge(quiet, DateTime.Now, Situation.Judge(World(w))); if (c.Who != "notpc" || c.Lv != 3) bad.Add("felt slow, " + w + ": " + c.Who + " " + c.Text); c = PcRecord.Judge(busy, DateTime.Now, Situation.Judge(World(w))); if (c.Who != "pc" || c.Text.Contains(L.T("this PC, not the internet."))) bad.Add("busy PC, " + w + ": " + c.Text); }
                if (PcRecord.Judge(hole, DateTime.Now, Situation.Judge(World("page=1"))).Who != "notpc") bad.Add("a lost reply, yet the site is blamed"); if (PcRecord.Judge(quiet, DateTime.Now, Situation.Judge(World("page=1"))).Who != "app") bad.Add("all measured and fine: not the site"); if (!PcRecord.Judge(busy, DateTime.Now, Situation.Judge(World("page=1"))).Text.Contains(L.T("this PC, not the internet."))) bad.Add("all measured: the internet isn't cleared");
                /* 2: Where's the break? */
                Func<int, Situation.Result, BreakResult> brk = (dns, sit) => { var r = new BreakResult(); for (int i = 0; i < 6; i++) r.Lv[i] = 0; r.Lv[3] = dns; BreakCheck.Verdict(r, false); BreakCheck.SameColour(r, sit); return r; };
                var on = World("dns=20"); on.NamesOf = 12; on.NamesFails = on.NamesBad = 4; on.NamesCalm = 1; var onOff = Situation.Judge(on);
                foreach (int dns in new[] { 0, 2 }) { var r = brk(dns, onOff); if (r.Sure || r.Level != 1 || r.Verdict != L.T("Finding website addresses comes and goes")) bad.Add("name server on and off, step " + dns + ": " + r.Verdict + " " + r.Level + " " + r.Sure); }
                if (!brk(2, Situation.Judge(World("dns=fail"))).Sure || brk(0, Situation.Judge(World("dns=fail"))).Sure || brk(0, Situation.Judge(World(""))).Level != 0) bad.Add("break: steady cases");
                /* 3: Home and Ask */
                foreach (var w in new[] { "page=-1", "lately=1" }) if (Situation.Judge(World(w)).Lv != 3) bad.Add(w + " is plain fine"); if (Situation.Judge(World("page=1")).Lv != 0 || Situation.Judge(World("net=320 page=-1")).Lv != 2) bad.Add("page: other levels moved");
                foreach (int k in new[] { 0, 1, 2 })
                {
                    var m = new Monitor(); lock (m.L) { m.AdapterKind = "LAN"; m.Adapter = "Ethernet"; m.IfaceId = "eth0"; m.Gateway = "192.168.1.1"; m.PhysUp = true; m.LinkRead = true; m.NetIcmpEver = true; } for (int i = 0; i < 30; i++) { m.Cpu.Add(12); m.Mem.Add(45); m.Commit.Add(50); m.Disk.Add(5); m.Up.Add(0.1); m.Down.Add(1); m.GwSample(2); m.NetSample(18, "1.1.1.1", -1); } for (int i = 0; i < 6; i++) m.Dns.Add(20);
                    if (k == 1) m.PageSaw(false, m.Epoch); if (k == 2) lock (m.L) m.NamesBadAt = Clock.Mono; int lv = m.JudgeForTest(out head); var s = m.BuildSnap(); foreach (var q in new[] { "slow", "down" }) { var a = Ask.Answer(q, s, X, X, 0); if (lv != 0 || s.Waiting != (k > 0) || a.Lv != (k > 0 ? 3 : 0)) bad.Add("doubt " + k + ": Home " + lv + " " + head + ", Ask " + a.Lv + " " + a.Title); }
                    if (k == 1) { m.PageSaw(true, m.Epoch); m.JudgeForTest(out head); if (m.BuildSnap().Waiting) bad.Add("a page that opens again: " + head); }
                }
                /* 4: the rules */
                var d = Checkups.Find("slow-pc"); Func<string[][], string> judged = rows => { var v = new Checkups.Verdict { Id = d.Id, Title = d.Title }; foreach (var z in rows) v.All.Add(new Checkups.Fact { SrcId = z[0], Src = z[0], Area = z[0] == "disk" ? "Disk" : "Memory", Lv = int.Parse(z[1], CultureInfo.InvariantCulture), Name = z[2], Val = z[3] }); Checkups.Judge(v, d, new Dictionary<string, string>()); return v.Sentence; };
                string slowCpu = judged(new[] { new[] { "disk", "2", "Space on C:", "4 GB free" }, new[] { "pressure", "0", "Committed memory", "61%" }, new[] { "pressure", "1", "Processor speed", "55% of its rated speed" } }); if (slowCpu.Contains("spilling") || slowCpu.Contains("because of the drive")) bad.Add("the processor's row read as memory: " + slowCpu);
                if (!judged(new[] { new[] { "disk", "2", "Latency now", "80 ms" }, new[] { "pressure", "1", "Memory read back from disk", "340 pages/s" } }).Contains("because of the drive")) bad.Add("a slow drive and paging isn't said"); if (judged(new[] { new[] { "pressure", "2", "Driver interrupts", "20%" } }).Contains("memory is full")) bad.Add("a driver read as full memory");
                foreach (var rule in Decide.Rules()) foreach (var w in rule.When) if (new[] { "pressure:", "disk:", "lag:", "clock:", "vpnleak:", "feltslow:", "ipv6score:", "startup:", "usb:", "speedtest:", "winupdate:" }.Any(z => w.TrimStart('!').StartsWith(z, StringComparison.Ordinal))) bad.Add(rule.Id + " takes any row: " + w);
                /* 5: sentences */
                if (Investigate.RowSaid("Your router", "no answer") != "Your router: no answer" || Investigate.RowSaid("Your router answers in", "60 ms") != "Your router answers in 60 ms") bad.Add("row in a sentence");
                var lossy = new Situation.Finding { K = Situation.Kind.LinkLoss, Lost = 3, Sent = 20 }; if (SituationNow.Plain(lossy, false).Contains("Move closer") || L.Code == "en" && !SituationNow.Plain(lossy, true).Contains("Move closer")) bad.Add("move closer on a cable: " + SituationNow.Plain(lossy, false));
                var felt = new Dictionary<string, string> { { "feltslow[who]:2", "this PC" } }; Func<bool, string> lead = net => { var g = new GuideRun { NetFault = net }; g.Conclude(2, net ? "The internet is losing replies." : "x"); Decide.Apply("slow", felt, g); return g.Finding; }; if (lead(true).Contains("this PC") || !lead(false).Contains("it was this PC")) bad.Add("network named, then this PC: " + lead(true) + " / " + lead(false));
                end(bad);
            });
            T("r119 situation: a name server that comes and goes, and an outage that's over, are told apart everywhere", () =>
            {
                var bad = new List<string>(); double X = double.NaN; string head;
                /* 1: Where's the break? - one failed look after a recent failure comes and goes; steady failure stays Confirmed */
                Func<int, string, BreakResult> brk = (dns, w) => { var r = new BreakResult(); for (int i = 0; i < 6; i++) r.Lv[i] = 0; r.Lv[3] = dns; BreakCheck.Verdict(r, false); BreakCheck.SameColour(r, Situation.Judge(World(w))); return r; };
                foreach (int dns in new[] { 0, 2 }) { var r = brk(dns, "lately=1"); if (r.Sure || r.Level != 3 || r.Verdict != L.T("Finding website addresses comes and goes")) bad.Add("failed lately, step " + dns + ": " + r.Verdict + " " + r.Level + " " + r.Sure); }
                if (brk(2, "").Sure || !brk(2, "dns=fail").Sure || brk(2, "dns=fail").Level != 2) bad.Add("one failed look, or a steady failure");
                var o = brk(0, "out=1"); if (o.Level != 3 || o.Verdict == L.T("Finding website addresses comes and goes") || !o.Why.Contains(SituationNow.DoubtText(Situation.Judge(World("out=1"))))) bad.Add("after an outage: " + o.Verdict + " " + o.Level + " " + o.Why);
                if (L.Code == "en" && SituationNow.DoubtText(Situation.Judge(World("out=1"))).Contains("DNS")) bad.Add("an outage is said as DNS");
                /* 2: the guided checks say what Home says */
                foreach (var w in new[] { "lately=1", "out=1" }) { var g = new GuideRun(); if (!Investigate.DoubtSaid(g, Situation.Judge(World(w))) || g.Lv != 3 || g.Finding.Contains("DNS") != (w == "lately=1")) bad.Add("guided, " + w + ": " + g.Lv + " " + g.Finding); } if (Investigate.DoubtSaid(new GuideRun(), Situation.Judge(World("")))) bad.Add("a healthy line in doubt");
                Func<Monitor> mon = () => { var m = new Monitor(); lock (m.L) { m.AdapterKind = "LAN"; m.Adapter = "Ethernet"; m.IfaceId = "eth0"; m.Gateway = "192.168.1.1"; m.PhysUp = true; m.LinkRead = true; m.NetIcmpEver = true; } for (int i = 0; i < 30; i++) { m.Cpu.Add(12); m.Mem.Add(45); m.Commit.Add(50); m.Disk.Add(5); m.Up.Add(0.1); m.Down.Add(1); m.GwSample(2); m.NetSample(18, "1.1.1.1", -1); } for (int i = 0; i < 6; i++) m.NamesSample(false, 20); return m; };
                foreach (int k in new[] { 0, 1, 2 })
                {
                    var m = mon(); if (k == 1) { m.NamesSample(true, X); m.NetSample(18, "1.1.1.1", -1); m.NamesSample(false, 20); } if (k == 2) lock (m.L) { m.OutFrom = DateTime.Now.AddMinutes(-3); m.OutTo = DateTime.Now.AddMinutes(-1); m.OutStart = Clock.Mono.AddMinutes(-3); m.OutEnd = Clock.Mono.AddMinutes(-1); }
                    m.JudgeForTest(out head); var s = m.BuildSnap(); m.Latest = s; var a = Ask.Answer("slow", s, X, X, 0); var g = new GuideRun(); Investigate.Slow(m, g, X, new PcRecord.Capture { Who = "app", Lv = 1 }); int want = k > 0 ? 3 : 0;
                    if (s.Waiting != (k > 0) || a.Lv != want || g.Lv != want || k > 0 && g.Finding.Contains("that service") || k == 2 && (a.Title + a.Sub + g.Finding).Contains("DNS")) bad.Add("case " + k + ": Home " + head + " / Ask " + a.Lv + " " + a.Title + " / slow " + g.Lv + " " + g.Finding);
                }
                /* 3: only a lookup that failed while the pings got through is the name server's */
                Action<Monitor, bool> cut = (m, first) => { if (first) m.NamesSample(true, X); for (int i = 0; i < 6; i++) { m.NetSample(X, "1.1.1.1", -1); m.OtherForTest(X); if (i == 2) m.NamesSample(true, X); } m.NetSample(18, "1.1.1.1", -1); };
                foreach (bool first in new[] { false, true }) { var m = mon(); cut(m, first); var x = SituationNow.Of(m); if (x.NamesLately || x.NamesFailed || x.NamesFails != 0 || x.OutTo == default(DateTime)) bad.Add("the whole line was out, first " + first + ": lately " + x.NamesLately + ", failed " + x.NamesFailed + ", kept " + x.NamesFails + ", out " + x.OutTo); m.NamesSample(true, X); m.NetSample(18, "1.1.1.1", -1); m.NamesSample(false, 20); if (!SituationNow.Of(m).NamesLately) bad.Add("DNS failing after the outage is forgotten"); }
                { var m = mon(); m.NamesSample(true, X); m.NetSample(18, "1.1.1.1", -1); cut(m, false); var x = SituationNow.Of(m); if (!x.NamesFailed || x.NamesFails != 1) bad.Add("a name server already down before the outage is cleared by it: " + x.NamesFails); }
                { var m = mon(); m.OtherForTest(18); for (int i = 0; i < 2; i++) m.NetSample(X, "1.1.1.1", -1); m.NamesSample(true, X); m.NamesSample(false, 20); if (!SituationNow.Of(m).NamesLately) bad.Add("only the measuring address was quiet, and the DNS failure is lost"); }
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
                if (PcRecord.Judge(Enumerable.Range(0, 12).Select(i => pt(18, 60)).ToList(), DateTime.Now, Situation.Judge(World("page=1"))).Who != "app") bad.Add("a router slow only to its own ping");
                end(bad);
            });
        }
    }
}
