// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace AdeeboMeter
{
    // QA round (29 Nov), data: the figures and facts - exchange calendars, the ISP report's verdict, sports feeds, the Doctor
    static partial class SelfTest
    {
        static partial void DataTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("qa data: exchange early closes and holidays", () =>
            {
                // QA data ML-13 / L-16, from the exchanges' published calendars: LSE 12:30 on the last weekday before Christmas and
                // New Year (24/31 Dec 2026, 22/29 Dec 2028), ASX 14:10 and BME 14:00 on 24/31 Dec; Euronext Paris 14:05 (confirmed 1 Dec 2026)
                var bad = new List<string>();
                Func<string, int, int, int, string> ec = (x, y, m, d) => { var t = MyMarket.EarlyClose(x, new DateTime(y, m, d)); return t.HasValue ? t.Value.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : "-"; };
                if (ec("London", 2026, 12, 24) != "12:30" || ec("London", 2026, 12, 31) != "12:30" || ec("London", 2028, 12, 22) != "12:30" || ec("London", 2028, 12, 29) != "12:30" || ec("London", 2028, 12, 24) != "-" || ec("London", 2026, 12, 23) != "-") bad.Add("London");
                if (ec("Sydney", 2026, 12, 24) != "14:10" || ec("Sydney", 2026, 12, 31) != "14:10" || ec("Sydney", 2026, 12, 30) != "-") bad.Add("Sydney");
                if (ec("Madrid", 2026, 12, 24) != "14:00" || ec("Madrid", 2025, 12, 31) != "14:00" || ec("Madrid", 2026, 12, 23) != "-") bad.Add("Madrid");
                if (ec("Paris", 2026, 12, 24) != "14:05" || ec("Paris", 2026, 12, 31) != "14:05") bad.Add("Paris half days (hunters17)");
                if (ec("New York", 2026, 12, 24) != "-" || ec("Stockholm", 2026, 12, 24) != "-") bad.Add("no early close elsewhere");
                // BME closed on Boxing Day 2025 (and 26 Dec 2026 is a Saturday); its 2026 list is 1 Jan, 3 and 6 Apr, 1 May, 25 Dec
                if (MyMarket.Holiday("Madrid", new DateTime(2025, 12, 26)) != "Boxing Day" || MyMarket.Holiday("Madrid", new DateTime(2026, 4, 3)) != "Good Friday" || MyMarket.Holiday("Madrid", new DateTime(2026, 4, 6)) != "Easter Monday" || MyMarket.Holiday("Madrid", new DateTime(2026, 12, 24)) != "") bad.Add("Madrid holidays");
                // the state follows the early close: London (UTC in December) open at 12:00, closed at 13:00 on 24 Dec 2026
                var lon = MarketData.Exchanges.First(e => e.Name == "London");
                if (MarketData.LocalTo(lon, DateTime.UtcNow) != DateTime.MinValue)
                {
                    if (MarketData.State(lon, new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc)) != "open" || MarketData.State(lon, new DateTime(2026, 12, 24, 13, 0, 0, DateTimeKind.Utc)) != "closed" || MarketData.State(lon, new DateTime(2026, 12, 23, 13, 0, 0, DateTimeKind.Utc)) != "open") bad.Add("London state");
                    var ns = MarketData.NextSession(lon, new DateTime(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc));
                    if (ns == null || ns.Item2.ToUniversalTime() != new DateTime(2026, 12, 24, 12, 30, 0)) bad.Add("London session " + (ns == null ? "none" : ns.Item2.ToUniversalTime().ToString("u", CultureInfo.InvariantCulture)));
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join(", ", bad));
            });
            T("qa data: ISP report verdict with a VPN", () =>
            {
                // QA data ML-3: a VPN's private first hop past the router is the tunnel - loss from there is never put on the provider
                var bad = new List<string>();
                if (IspReport.LossPlace(3, 2, 0, true, true) != "tunnel") bad.Add("router seen, loss in the tunnel");
                if (IspReport.LossPlace(3, 2, 0, false, false) != "provider") bad.Add("no VPN, loss at the provider");
                if (IspReport.LossPlace(3, 2, 0, true, false) != "provider") bad.Add("VPN on but a public first hop (split tunnel)");
                if (IspReport.LossPlace(1, 2, 0, true, true) != "home") bad.Add("loss before the tunnel is home");
                if (IspReport.LossPlace(0, -1, -1, true, false) != "tunnel") bad.Add("router not seen, VPN on");
                if (IspReport.LossPlace(-1, 2, 0, true, true) != "") bad.Add("no loss");
                var hm = new Dictionary<int, double>();
                string sv = IspReport.Short(hm, false, true, false, true), sp = IspReport.Short(hm, true, true, false, false);
                if (sv.IndexOf("inside your network", StringComparison.Ordinal) >= 0 || sv.IndexOf("VPN", StringComparison.Ordinal) < 0) bad.Add("short message, VPN: " + sv);
                if (sp.IndexOf("inside your network", StringComparison.Ordinal) < 0) bad.Add("short message, provider: " + sp);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join(", ", bad));
            });
            T("qa data: Doctor diff and dating", () =>
            {
                // QA data ML-4: a Wi-Fi link speed step isn't a settings change; a status change still is
                var dd = Doctor.Diff(new List<string> { "Adapter | Intel Wi-Fi 6 | Up 866 Mb/s", "Adapter | Realtek LAN | Up 1000 Mb/s" }, new List<string> { "Adapter | Intel Wi-Fi 6 | Up 433 Mb/s", "Adapter | Realtek LAN | Down" });
                if (dd.Count != 1 || !dd[0].StartsWith("~ Adapter | Realtek LAN | ", StringComparison.Ordinal)) throw new InvalidOperationException("adapter diff: " + string.Join("; ", dd));
                // QA data ML-5: of the two days a snapshot change could have landed on, the one with a step is kept
                var early = new UpdateBreak.Finding { Step = true, Lv = 2 }; var late = new UpdateBreak.Finding { Step = false, Lv = 1 }; var none = new UpdateBreak.Finding { Lv = 3 };
                if (Doctor.Likelier(early, late) != early || Doctor.Likelier(late, early) != early || Doctor.Likelier(none, late) != late || Doctor.Likelier(late, none) != late || Doctor.Likelier(null, late) != late) throw new InvalidOperationException("likelier day");
            });
            T("qa data: a league that fails keeps today's games", () =>
            {
                // QA data ML-11: what was on screen for a league that couldn't be read now - today's games and live ones, that league only
                var now = DateTime.Now; var today = now.Date.AddHours(12).ToUniversalTime();
                var was = new List<Sports.Game> {
                    new Sports.Game { Sport = "football", League = "LaLiga", Home = "A", Away = "B", State = "live", StartUtc = today.AddDays(-1) },
                    new Sports.Game { Sport = "football", League = "LaLiga", Home = "C", Away = "D", State = "soon", StartUtc = today },
                    new Sports.Game { Sport = "football", League = "LaLiga", Home = "E", Away = "F", State = "done", StartUtc = today.AddDays(-2) },
                    new Sports.Game { Sport = "football", League = "Serie A", Home = "G", Away = "H", State = "soon", StartUtc = today },
                    new Sports.Game { Sport = "hockey", League = "LaLiga", Home = "I", Away = "J", State = "soon", StartUtc = today } };
                var k = Sports.Kept(was, "LaLiga", now);
                if (k.Count != 2 || !k.Any(z => z.Home == "A") || !k.Any(z => z.Home == "C")) throw new InvalidOperationException("kept: " + string.Join(", ", k.Select(z => z.Home)));
            });
            T("qa data: temperatures round halves away from zero", () =>
            {
                // QA data L-9: 2.5 shows 3 and -2.5 shows -3 - never round-half-even (2.5 -> 2, 3.5 -> 4)
                var deg = typeof(Weather).GetMethod("Deg", BindingFlags.NonPublic | BindingFlags.Static);
                if (deg == null) throw new InvalidOperationException("Weather.Deg not found");
                Func<double, string> f = v => (string)deg.Invoke(null, new object[] { v });
                string m3 = (-3.0).ToString("0", CultureInfo.CurrentCulture);
                if (f(2.5) != 3.ToString(CultureInfo.CurrentCulture) || f(3.5) != 4.ToString(CultureInfo.CurrentCulture) || f(-2.5) != m3 || f(-0.4) != 0.ToString(CultureInfo.CurrentCulture)) throw new InvalidOperationException("deg: " + f(2.5) + " " + f(3.5) + " " + f(-2.5));
            });
        }
    }
}
