using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // QA round (29 Nov), Lab and corner widget: regression checks for the fixes in results-labwidget.md
    static partial class SelfTest
    {
        static partial void LabWidgetTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            // 29 Nov (Adeeb: "make lab outside as Lab"): the Lab is its own bar entry - a saved bar keeps it, the default bar has it
            T("lab: the Lab is its own bar entry", () =>
            {
                if (!Cfg.NavClean("home,toolbox,shell,lab,learn").Split(',').Contains("lab")) throw new InvalidOperationException("NavClean drops lab: " + Cfg.NavClean("home,toolbox,shell,lab,learn"));
                if (!Cfg.NavClean("home,check,pc,toolbox,shell,lab,stream,sports,trade,gamer,time,learn").EndsWith(",learn", StringComparison.Ordinal)) throw new InvalidOperationException("the default bar lost an entry to the cap");
                if (!Cfg.NavIds.Contains("lab")) throw new InvalidOperationException("lab isn't a bar entry");
            });
            // lab ML-4 (Adeeb, 29 Nov): the Learn tick needs all eight faults now, but the six of 1.1.6 done before 1.1.7 keep it -
            // and six watched after the first 1.1.7 start don't
            T("lab: Network Lab tick kept from the six-fault rule", () =>
            {
                string f1 = Path.Combine(Path.GetTempPath(), "am-pts-" + Guid.NewGuid().ToString("N") + ".txt"), f2 = f1 + "2";
                try
                {
                    var t0 = new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);
                    var old = new Points(f1); foreach (var id in Points.OldFaults) old.Award("nlab." + id, true, true, t0, t0);
                    if (LabLink.AllSeen(old)) throw new InvalidOperationException("six faults count as all eight before the carry-over");
                    old.KeepNetLab(); if (!LabLink.AllSeen(old)) throw new InvalidOperationException("a 1.1.6 earner lost the tick");
                    var back = new Points(f1); back.KeepNetLab(); if (!LabLink.AllSeen(back)) throw new InvalidOperationException("the kept tick didn't survive a restart");
                    if (back.Total != Points.OldFaults.Length * Points.Value("nlab.dns")) throw new InvalidOperationException("the carry-over lines changed the total: " + back.Total);
                    var fresh = new Points(f2); fresh.KeepNetLab(); foreach (var id in Points.OldFaults) fresh.Award("nlab." + id, true, true, t0, t0);
                    var fresh2 = new Points(f2); fresh2.KeepNetLab(); if (LabLink.AllSeen(fresh2)) throw new InvalidOperationException("six faults watched on 1.1.7 gave the tick");
                    foreach (var fl in LabLink.Faults) fresh2.Award("nlab." + fl[0], true, true, t0, t0); if (!LabLink.AllSeen(fresh2)) throw new InvalidOperationException("all eight don't give the tick");
                }
                finally { foreach (var f in new[] { f1, f2 }) try { File.Delete(f); File.Delete(f + ".tmp"); } catch (IOException) { } }
            });
            // lab ML-4: every Break it fault the lab page knows earns its points in the app - the two lists can't drift apart
            T("lab: app knows every Break it fault", () =>
            {
                string html;
                using (var rs = typeof(LabLink).Assembly.GetManifestResourceStream("AdeeboMeter.lab.html"))
                {
                    if (rs == null) throw new InvalidOperationException("lab.html is not packed into the exe");
                    using (var rd = new StreamReader(rs, Encoding.UTF8)) html = rd.ReadToEnd();
                }
                var m = Regex.Match(html, @"const FAULTS = \[(.*?)\r?\nlet fault", RegexOptions.Singleline);
                if (!m.Success) throw new InvalidOperationException("lab.html: no FAULTS list found");
                var ids = Regex.Matches(m.Groups[1].Value, @"\{id: ""([a-z]+)""").Cast<Match>().Select(x => x.Groups[1].Value).ToList();
                if (ids.Count < 8) throw new InvalidOperationException("lab.html: only " + ids.Count + " faults read");
                var app = LabLink.Faults.Select(f => f[0]).ToList();
                var missing = ids.Where(i => !app.Contains(i)).ToList(); var extra = app.Where(i => !ids.Contains(i)).ToList();
                if (missing.Count > 0 || extra.Count > 0) throw new InvalidOperationException("faults differ - lab only: " + string.Join(",", missing) + "; app only: " + string.Join(",", extra));
                if (!LabLink.KnownFault("nlab.firewall") || !LabLink.KnownFault("nlab.duplex")) throw new InvalidOperationException("the D3 faults earn nothing");
            });
            // lab L-5: the PCIe calculator's generation - "10" is ten (out of range), never 1
            T("lab: PCIe generation parse", () =>
            {
                var cases = new[] { Tuple.Create("3", 3), Tuple.Create("4.0", 4), Tuple.Create(" 5.00 ", 5), Tuple.Create("4,0", 4), Tuple.Create("10", 10), Tuple.Create("20", 20), Tuple.Create("", 0), Tuple.Create("x", 0) };
                foreach (var c in cases) { int g = PcInside.PcieGen(c.Item1); if (g != c.Item2) throw new InvalidOperationException("\"" + c.Item1 + "\" read as " + g + ", not " + c.Item2); }
            });
            // widget ML-2: an exchange whose holidays aren't known - asked half an hour into the session, nothing traded since the open: closed
            T("widget: unknown-holiday exchange stops asking on a quiet day", () =>
            {
                var mum = MarketData.Exchanges.First(x => x.Name == "Mumbai"); var lon = MarketData.Exchanges.First(x => x.Name == "London");
                var day = new DateTime(2026, 12, 2);   /* a Wednesday; Mumbai's holidays are never "checked" */
                if (MyMarket.Holiday("Mumbai", day) != null) return;   /* a table was added for Mumbai: State() decides, nothing to test here */
                // India Standard Time is UTC+5:30, no daylight time: 11:00 there is 05:30 UTC; the session opens 09:15
                DateTime now = new DateTime(2026, 12, 2, 5, 30, 0, DateTimeKind.Utc), askedLate = new DateTime(2026, 12, 2, 4, 30, 0, DateTimeKind.Utc), askedEarly = new DateTime(2026, 12, 2, 3, 50, 0, DateTimeKind.Utc);
                DateTime tradedYesterday = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), tradedToday = new DateTime(2026, 12, 2, 3, 55, 0, DateTimeKind.Utc);
                if (!MarketData.QuietDay(mum, now, tradedYesterday, askedLate)) throw new InvalidOperationException("an hour in, still yesterday's trade: should be a quiet day");
                if (MarketData.QuietDay(mum, now, tradedToday, askedLate)) throw new InvalidOperationException("traded today: not a quiet day");
                if (MarketData.QuietDay(mum, now, tradedYesterday, askedEarly)) throw new InvalidOperationException("asked in the first half hour: too early to tell");
                if (MarketData.QuietDay(mum, now, tradedYesterday, DateTime.MinValue)) throw new InvalidOperationException("never asked: not a quiet day");
                if (MarketData.QuietDay(lon, new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc), tradedYesterday, new DateTime(2026, 12, 2, 11, 0, 0, DateTimeKind.Utc))) throw new InvalidOperationException("London's calendar is known - State decides");
            });
            // widget L-4: your own currency never becomes a USD/USD tile
            T("widget: home currency is no FX tile", () =>
            {
                string home = MyMarket.Home, other = home == "USD" ? "EUR" : "USD";
                if (!MarketData.KnownFx(home)) return;   /* nothing a person could type */
                string got = Corner.CleanSyms("fx:" + home.ToLowerInvariant() + ",FX:" + other + ",AAPL");
                if (got.Split(',').Contains("FX:" + home)) throw new InvalidOperationException("kept " + home + ": " + got);
                if (!got.Split(',').Contains("FX:" + other) || !got.Split(',').Contains("AAPL")) throw new InvalidOperationException("dropped too much: " + got);
            });
        }
    }
}
