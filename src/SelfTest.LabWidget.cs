using System;
using System.Collections.Generic;
using System.Net;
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
            // 1.1.8 My internet (plan L): router names to cities, the speed-of-light check, satellites, the country lists
            T("new version: numbers compare as versions", () =>
            {
                if (!NewVersion.Newer("v1.1.10", "1.1.9") || NewVersion.Newer("v1.1.7", "1.1.7") || NewVersion.Newer("1.1.6", "1.1.7") || !NewVersion.Newer("v1.2", "1.1.9") || NewVersion.Newer("junk", "1.1.7")) throw new InvalidOperationException("compare");
                if (!Cfg.Known.Contains("newver") || !Cfg.Known.Contains("worldcc")) throw new InvalidOperationException("settings missing from Cfg.Known");
            });
            T("world: city codes in router names", () =>
            {
                Func<string, string> c = h => { var x = WorldPath.FromHostName(h); return x == null ? "" : x.Name; };
                var want = new[] { new[] { "be12.tor2.example.net", "Toronto" }, new[] { "ae-1.r20.nycmny01.example.net", "New York" }, new[] { "xe-0-0-1.lhr01.example.com", "London" }, new[] { "customer.sea.example.net", "Seattle" },
                                   new[] { "core1.fra.example.de", "Frankfurt" }, new[] { "100ge1-2.core2.ash1.example.net", "Ashburn / Washington DC" }, new[] { "router.example.net", "" }, new[] { "tor.net", "" }, new[] { "sw1.tor.example.net", "Toronto" }, new[] { "ae1.edge.example.net", "" }, new[] { "", "" } };
                foreach (var w in want) if (c(w[0]) != w[1]) throw new InvalidOperationException(w[0] + " -> \"" + c(w[0]) + "\", want \"" + w[1] + "\"");
                if (WorldPath.ByName("Singapore") == null || WorldPath.ByName("Dhaka") == null) throw new InvalidOperationException("city names missing");
            });
            T("world: the speed of light rules out impossible places", () =>
            {
                double km = WorldPath.Km(45.42, -75.70, 51.51, -0.13);   /* Ottawa - London, ~5,350 km */
                if (km < 5200 || km > 5500) throw new InvalidOperationException("Ottawa-London " + km + " km");
                if (WorldPath.Possible(km, 8)) throw new InvalidOperationException("8 ms can't reach London from Ottawa");
                if (!WorldPath.Possible(km, 80)) throw new InvalidOperationException("80 ms can reach London");
                if (!WorldPath.Possible(km, double.NaN)) throw new InvalidOperationException("no number means no verdict");
            });
            T("world: satellite internet is recognised", () =>
            {
                string n; if (WorldPath.SatOrbit("AS14593", out n) != "leo" || !n.Contains("Starlink")) throw new InvalidOperationException("Starlink: " + n);
                if (WorldPath.SatOrbit("801", out n) != "leo" || !n.Contains("Amazon")) throw new InvalidOperationException("Amazon Leo: " + n);
                if (WorldPath.SatOrbit("15169", out n) != "") throw new InvalidOperationException("a normal network counted as satellite");
                if (!WorldPath.LooksGeo(620) || WorldPath.LooksGeo(40) || WorldPath.LooksGeo(double.NaN)) throw new InvalidOperationException("the geostationary round trip");
            });
            T("world: delay per hop, and the biggest jump named", () =>
            {
                Func<int, string, long, PathTools.Hop> h = (n, ip, ms) => { var x = new PathTools.Hop { N = n, Ip = ip, Rtt = ms }; return x; };
                var hops = new List<PathTools.Hop> { h(1, "192.168.1.1", 1), h(2, "", -1), h(3, "203.0.113.5", 12), h(4, "203.0.113.9", 95), h(5, "203.0.113.20", 96) };
                var hs = WorldPath.Place(hops, null, false, ip => ip == "203.0.113.9" ? "xe-1.lhr01.example.net" : "");
                if (hs[0].Conf != "near" || hs[3].City != "London" || Math.Abs(hs[3].Add - 83) > 0.1) throw new InvalidOperationException(hs[0].Conf + " " + hs[3].City + " " + hs[3].Add);
                if (!WorldPath.WorstSegment(hs, "").Contains("London") || hs[3].St != "warn") throw new InvalidOperationException(WorldPath.WorstSegment(hs, "") + " / " + hs[3].St);
                var j = WorldPath.HopJson(hs[3]); if (!j.Contains("\"city\":\"London\"") || j.Contains("NaN")) throw new InvalidOperationException(j);
            });
            T("world: registry lists - parse, merge, look up", () =>
            {
                uint s0, n0; string cc;
                if (!RirCountry.ParseLine("ripencc|DE|ipv4|5.1.0.0|256|20120101|allocated", out s0, out n0, out cc) || cc != "DE" || n0 != 256) throw new InvalidOperationException("a normal line");
                if (RirCountry.ParseLine("ripencc|*|ipv4|*|123|summary", out s0, out n0, out cc) || RirCountry.ParseLine("arin|US|ipv6|2001:db8::|32|20100101|allocated", out s0, out n0, out cc) || RirCountry.ParseLine("apnic|ZZ|ipv4|1.0.0.0|256|0|reserved", out s0, out n0, out cc)) throw new InvalidOperationException("summary, IPv6 and ZZ lines are skipped");
                var m = RirCountry.Merge(new List<Tuple<uint, uint, string>> { Tuple.Create(256u, 256u, "CA"), Tuple.Create(0u, 256u, "CA"), Tuple.Create(512u, 256u, "US") });
                if (m.Count != 2 || m[0].Item2 != 512) throw new InvalidOperationException("merge: " + m.Count);
                try
                {
                    RirCountry.TestUse(new[] { RirCountry.ToU(IPAddress.Parse("5.1.0.0")), RirCountry.ToU(IPAddress.Parse("8.8.8.0")) }, new[] { RirCountry.ToU(IPAddress.Parse("5.1.0.255")), RirCountry.ToU(IPAddress.Parse("8.8.8.255")) }, new[] { "DE", "US" });
                    if (RirCountry.Country("5.1.0.9") != "DE" || RirCountry.Country("8.8.8.8") != "US" || RirCountry.Country("5.1.1.1") != "" || RirCountry.Country("x") != "") throw new InvalidOperationException("look-up");
                }
                finally { RirCountry.Release(); }
            });
            T("world: the whole view is valid JSON with online lookups off", () =>
            {
                var hops = new List<PathTools.Hop> { new PathTools.Hop { N = 1, Ip = "192.168.1.1", Rtt = 1 }, new PathTools.Hop { N = 2, Ip = "" }, new PathTools.Hop { N = 3, Ip = "203.0.113.7", Rtt = 20, Reached = true } };
                bool was = Cfg.WorldCc; Cfg.WorldCc = false;
                try
                {
                    string j = WorldPath.Build(M, new List<WorldPath.Trace> { new WorldPath.Trace { Target = "self-test.invalid", Hops = hops } }, false, () => false);
                    var o = Json.Parse(j) as Dictionary<string, object>; if (o == null || (string)o["kind"] != "world") throw new InvalidOperationException("not a world view: " + Draw.Trunc(j, 120));
                    var ps = o["paths"] as List<object>; if (ps == null || ps.Count != 1 || ((ps[0] as Dictionary<string, object>)["hops"] as List<object>).Count != 3) throw new InvalidOperationException("paths: " + Draw.Trunc(j, 200));
                    if (j.Contains("NaN") || j.Contains("Infinity")) throw new InvalidOperationException("a number JavaScript can't read");
                }
                finally { Cfg.WorldCc = was; WorldPath.Forget("self-test.invalid"); }
            });
            T("world: the lab page carries the map, the cables and the view", () =>
            {
                var html = LabLink.PageText();
                foreach (var w in new[] { "const WORLD = ", "const CABLES = ", "const AMWorld = ", "id=\"wCanvas\"", "\"Singapore\"", "\"Bangladesh\"" }) if (!html.Contains(w)) throw new InvalidOperationException("lab.html has no " + w);
            });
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
