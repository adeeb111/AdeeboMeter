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
                var day = new DateTime(2026, 12, 2);   // a Wednesday; Mumbai's holidays are never "checked"
                if (MyMarket.Holiday("Mumbai", day) != null) return;   // a table was added for Mumbai: State() decides, nothing to test here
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
                if (!MarketData.KnownFx(home)) return;   // nothing a person could type
                string got = Corner.CleanSyms("fx:" + home.ToLowerInvariant() + ",FX:" + other + ",AAPL");
                if (got.Split(',').Contains("FX:" + home)) throw new InvalidOperationException("kept " + home + ": " + got);
                if (!got.Split(',').Contains("FX:" + other) || !got.Split(',').Contains("AAPL")) throw new InvalidOperationException("dropped too much: " + got);
            });
        }
    }
}
