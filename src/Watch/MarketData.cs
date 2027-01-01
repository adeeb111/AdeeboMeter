// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== The markets page's numbers (1.1.6, PLAN-1.1.6 Markets)
    // Everything a casual investor or a trader can read here without an account:
    //  - currencies: any of the 26 the Bank of Canada publishes, the person picks which (Cfg.FxList); a long history for the chart
    //  - commodities: the Bank's weekly commodity price indexes, all seven groups, five years back for the comparison chart
    //  - Canada: the Bank's policy rate (and when it last moved) and inflation (Statistics Canada's CPI, via the Bank)
    //  - the world's exchanges: hours, worked out on this PC (no download)
    //  - index levels and futures prices only with the person's own Financial Modeling Prep key (free: 250 calls a day)
    // Fetched only while a Markets page is open, never more than the source updates. Numbers only - never advice.
    static class MarketData
    {
        public static readonly object k = new object();
        public static long Ver;

        // ---------- the currencies the Bank of Canada publishes each business day (RUB stopped in 2022: left out)
        public static readonly string[][] AllFx = {
            new[] { "USD", "US dollar" }, new[] { "EUR", "Euro" }, new[] { "GBP", "British pound" }, new[] { "JPY", "Japanese yen" },
            new[] { "CNY", "Chinese yuan" }, new[] { "INR", "Indian rupee" }, new[] { "CHF", "Swiss franc" }, new[] { "AUD", "Australian dollar" },
            new[] { "MXN", "Mexican peso" }, new[] { "HKD", "Hong Kong dollar" }, new[] { "NZD", "New Zealand dollar" }, new[] { "SGD", "Singapore dollar" },
            new[] { "KRW", "South Korean won" }, new[] { "SEK", "Swedish krona" }, new[] { "NOK", "Norwegian krone" }, new[] { "BRL", "Brazilian real" },
            new[] { "ZAR", "South African rand" }, new[] { "TRY", "Turkish lira" }, new[] { "SAR", "Saudi riyal" }, new[] { "TWD", "New Taiwan dollar" },
            new[] { "THB", "Thai baht" }, new[] { "IDR", "Indonesian rupiah" }, new[] { "MYR", "Malaysian ringgit" }, new[] { "PEN", "Peruvian sol" },
            new[] { "VND", "Vietnamese dong" }, new[] { "PLN", "Polish zloty" } };
        public const string DefaultFx = "USD,EUR,GBP,JPY,CNY,INR";
        // 1.1.7 (D7): the Canadian dollar is a currency like the others once your market isn't Canada; a few more come from MyMarket's keyless source
        static IEnumerable<string[]> AllFxPlus { get { return AllFx.Concat(new[] { new[] { "CAD", "Canadian dollar" } }).Concat(MyMarket.ExtraFx); } }
        public static string FxName(string code) { var f = AllFxPlus.FirstOrDefault(a => a[0] == code); return f == null ? code : f[1]; }
        public static bool KnownFx(string code) { return AllFxPlus.Any(a => a[0] == code); }
        public static bool Boc(string code) { return AllFx.Any(a => a[0] == code); }
        // the person's list, in their order; junk and duplicates dropped, at most 12
        public static List<string> MyFx()
        {
            var l = new List<string>();
            string home = MyMarket.Home, src = Cfg.FxList ?? DefaultFx; if (src == DefaultFx && !MyMarket.Canada && string.IsNullOrEmpty(Cfg.Market)) src = MyMarket.Current.Fx;   /* CORE-L9: once a market is set, the default six can be a real choice */
            foreach (var c in src.Split(',').Select(z => z.Trim().ToUpperInvariant()))
                if (KnownFx(c) && c != home && !l.Contains(c) && l.Count < 12) l.Add(c);
            if (l.Count == 0) l.Add(MyMarket.Anchor);
            return l;
        }
        public static bool AddFx(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant(); var l = MyFx();
            if (!KnownFx(code) || code == MyMarket.Home || l.Contains(code) || l.Count >= 12) return false;
            l.Add(code); Cfg.FxList = string.Join(",", l); Cfg.Save(); return true;
        }
        public static bool RemoveFx(string code)
        {
            var l = MyFx(); if (!l.Remove(code) || l.Count == 0) return false;   /* the list never goes empty: the page needs something to show */
            Cfg.FxList = string.Join(",", l); Cfg.Save(); return true;
        }
        // the picker's search: code or name, start of a word first
        public static List<string[]> FindFx(string q)
        {
            var all = AllFxPlus.Where(a => a[0] != MyMarket.Home).ToList();
            q = (q ?? "").Trim(); if (q == "") return all;
            return all.Where(a => a[0].StartsWith(q, StringComparison.OrdinalIgnoreCase) || a[1].Split(' ').Any(w => w.StartsWith(q, StringComparison.OrdinalIgnoreCase)))
                .Concat(all.Where(a => a[1].IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).Distinct().ToList();
        }

        // ---------- the Bank's Valet answers, read without a JSON library: {"observations":[{"d":"2026-11-20","FXUSDCAD":{"v":"1.3982"}},...]}
        public sealed class Series { public string Code; public List<DateTime> D = new List<DateTime>(); public List<double> V = new List<double>(); public int Count { get { return V.Count; } } public double Last { get { return V.Count == 0 ? double.NaN : V[V.Count - 1]; } } public DateTime LastDay { get { return D.Count == 0 ? DateTime.MinValue : D[D.Count - 1]; } } }
        static readonly Regex dayRx = new Regex("\"d\"\\s*:\\s*\"(\\d{4}-\\d{2}-\\d{2})\"");
        static readonly Regex valRx = new Regex("\"([A-Za-z0-9_.]+)\"\\s*:\\s*\\{\\s*\"v\"\\s*:\\s*\"(-?[0-9]+(?:\\.[0-9]+)?)\"\\s*\\}");
        public static Dictionary<string, Series> ParseValet(string json)
        {
            json = json ?? ""; var r = new Dictionary<string, Series>();
            var days = dayRx.Matches(json).Cast<Match>().ToList();
            for (int i = 0; i < days.Count; i++)
            {
                DateTime d; if (!DateTime.TryParseExact(days[i].Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) || d > DateTime.Today.AddDays(1)) continue;   /* T26-6: never a day ahead of today */
                if (d.Year < 1990 || d > DateTime.Today.AddDays(2)) continue;   /* 19 Dec (T126-1): only believable dates - and at most 20 years of days a series */
                int from = days[i].Index + days[i].Length, to = i + 1 < days.Count ? days[i + 1].Index : json.Length;
                foreach (Match v in valRx.Matches(json.Substring(from, to - from)))
                {
                    double x; if (!double.TryParse(v.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out x) || double.IsNaN(x) || Math.Abs(x) > 1e7) continue;
                    Series s; if (!r.TryGetValue(v.Groups[1].Value, out s)) r[v.Groups[1].Value] = s = new Series { Code = v.Groups[1].Value };
                    if (s.D.Count > 0 && d <= s.LastDay) { if (d == s.LastDay) continue; }   /* one value a day; out-of-order rows are sorted below */
                    if (s.D.Count >= 7300) continue;
                    s.D.Add(d); s.V.Add(x);
                }
            }
            foreach (var s in r.Values)
                if (s.D.Zip(s.D.Skip(1), (a, b) => b <= a).Any(z => z))
                {
                    var pairs = s.D.Zip(s.V, Tuple.Create).GroupBy(t => t.Item1).Select(g => g.First()).OrderBy(t => t.Item1).ToList();
                    s.D = pairs.Select(t => t.Item1).ToList(); s.V = pairs.Select(t => t.Item2).ToList();
                }
            return r;
        }

        // ---------- the long view: one currency since 2017 (the Bank's series start), the commodity groups for five years,
        // the policy rate and inflation. Each kept in a file; fetched again only once the Bank has had time to add a day.
        public static readonly string[] Groups = { "BCPI", "BCNE", "ENER", "MTLS", "AGRI", "FOPR", "FISH" };
        public static readonly Dictionary<string, string[]> GroupInfo = new Dictionary<string, string[]> {
            { "BCPI", new[] { "All commodities", "everything below, weighted by what Canada produces" } },
            { "BCNE", new[] { "Without energy", "all commodities except oil, gas and coal" } },
            { "ENER", new[] { "Energy", "crude oil, natural gas, coal" } },
            { "MTLS", new[] { "Metals and minerals", "gold, silver, copper, nickel, zinc, aluminum, iron ore, potash" } },
            { "AGRI", new[] { "Agriculture", "wheat, barley, canola, corn, cattle, hogs" } },
            { "FOPR", new[] { "Forestry", "lumber, pulp, newsprint" } },
            { "FISH", new[] { "Fish", "lobster, crab, salmon, shrimp" } } };
        static readonly Dictionary<string, Series> hist = new Dictionary<string, Series>();
        static readonly Dictionary<string, DateTime> tried = new Dictionary<string, DateTime>();
        static readonly HashSet<string> busy = new HashSet<string>();
        public static string Note = "";
        static string HistFile(string what) { return Path.Combine(Program.DataDir, "mk-" + what.ToLowerInvariant() + ".txt"); }

        // what = "FX:USD", "BCPI" (all groups), "CANADA" (rate + inflation)
        public static Series Get(string series)
        {
            lock (k) { Series s; return hist.TryGetValue(series, out s) ? s : null; }
        }
        static string Url(string what)
        {
            string b = "https://www.bankofcanada.ca/valet/observations/";
            if (what.StartsWith("FX:", StringComparison.Ordinal)) return b + "FX" + what.Substring(3) + "CAD/json?start_date=2017-01-03";
            if (what == "BCPI") return b + string.Join(",", Groups.Select(g => "W." + g)) + "/json?start_date=" + DateTime.Today.AddYears(-5).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (what == "CANADA") return b + "V39079,STATIC_TOTALCPICHANGE/json?start_date=" + DateTime.Today.AddYears(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            throw new ArgumentException(what);
        }
        static void Take(string what, Dictionary<string, Series> got)
        {
            lock (k)
            {
                foreach (var kv in got)
                {
                    string key = kv.Key.StartsWith("FX", StringComparison.Ordinal) && kv.Key.EndsWith("CAD", StringComparison.Ordinal) && kv.Key.Length == 8 ? "FX:" + kv.Key.Substring(2, 3)
                        : kv.Key.StartsWith("W.", StringComparison.Ordinal) ? kv.Key.Substring(2) : kv.Key;
                    hist[key] = kv.Value; kv.Value.Code = key;
                }
                Ver++;
            }
        }
        // stale: a daily series misses the last business day (after the Bank's 16:30 posting), a weekly one is 12+ days old,
        // a monthly one is 40+ days old
        public static bool Stale(string what)
        {
            Series s = what == "BCPI" ? Get("ENER") : what == "CANADA" ? Get("V39079") : Get(what);
            if (s == null || s.Count == 0) return true;
            /* 19 Dec (T9-10): a partial answer isn't fresh - every group (and both Canada series) must be there */
            if (what == "BCPI" && Groups.Any(gr => { var x = Get(gr); return x == null || x.Count == 0; })) return true;
            if (what == "CANADA") { var cpi = Get("STATIC_TOTALCPICHANGE"); if (cpi == null || cpi.Count == 0) return true; }
            if (s.LastDay > DateTime.Today.AddDays(1)) return true;   /* 19 Dec: a series dated ahead is from a wrong clock - fetched again, never fresh for ever */
            if (what == "BCPI") return s.LastDay < DateTime.Today.AddDays(-12);
            var et = Trading.EasternNow(); var want = et.TimeOfDay >= new TimeSpan(16, 45, 0) ? et.Date : et.Date.AddDays(-1);
            while (want.DayOfWeek == DayOfWeek.Saturday || want.DayOfWeek == DayOfWeek.Sunday) want = want.AddDays(-1);
            return s.LastDay < (what.StartsWith("FX", StringComparison.Ordinal) ? want : want.AddDays(-3));   /* review 1.1.6 P4 #3: a rate is stale once it is older than the last business day (the tried clock limits holiday refetches) */ /* a Bank holiday or two is not "stale"; anything older is */
        }
        static readonly HashSet<string> emptyRead = new HashSet<string>(StringComparer.Ordinal);
        public static void Load(string what)
        {
            lock (k) if (hist.Count > 0 && (what == "BCPI" ? hist.ContainsKey("ENER") : what == "CANADA" ? hist.ContainsKey("V39079") : hist.ContainsKey(what))) return;
            try
            {
                var f = HistFile(what.Replace(":", "-")); if (!File.Exists(f)) return;
                var fi = new FileInfo(f); string sig = f + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                lock (k) if (emptyRead.Contains(sig)) return;   /* R2-043: a kept file that held no series is read once, not on every paint */
                if (fi.Length < 4 * 1024 * 1024) Take(what, ParseValet(File.ReadAllText(f)));
                lock (k) if (!(what == "BCPI" ? hist.ContainsKey("ENER") : what == "CANADA" ? hist.ContainsKey("V39079") : hist.ContainsKey(what))) emptyRead.Add(sig);
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }
        // fetch in the background when stale; done() runs on that thread (callers marshal to the UI, guarded - see Done())
        public static void Fetch(string what, Action done)
        {
            if (what.StartsWith("FX:", StringComparison.Ordinal) && !Boc(what.Substring(3))) return;   /* CAD itself and the keyless extras: FetchFx */
            Load(what);
            if (Policy.NoOnline || !Stale(what)) return;
            lock (k)
            {
                DateTime t; if (busy.Contains(what) || (tried.TryGetValue(what, out t) && (DateTime.UtcNow - t).TotalMinutes < 30)) return;
                busy.Add(what); tried[what] = DateTime.UtcNow;
            }
            new Thread(() =>
            {
                try
                {
                    string body = HttpSmall.Get(Url(what), 3072);
                    var got = ParseValet(body);
                    if (got.Count == 0 || got.Values.All(s => s.Count == 0)) throw new InvalidDataException("no numbers in the answer");
                    Take(what, got); lock (k) Note = "";
                    try { File.WriteAllText(HistFile(what.Replace(":", "-")), body); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; bool kept = false; try { kept = File.Exists(HistFile(what.Replace(":", "-"))); } catch (Exception e2) { if (!(e2 is IOException || e2 is UnauthorizedAccessException)) throw; }
                    // carry-over: a first fetch that fails has nothing kept to show - it says so, and tries again in 5 minutes, not 30
                    lock (k) { Note = kept ? "Couldn't reach the Bank of Canada just now - showing what was kept. It tries again in 30 minutes." : "Couldn't reach the Bank of Canada yet - nothing to show until it answers. It tries again in 5 minutes."; if (!kept) tried[what] = DateTime.UtcNow.AddMinutes(-25); } Program.Log("markets " + what + ": " + e.Message); }
                finally { lock (k) busy.Remove(what); Done(done); }
            }) { IsBackground = true, Name = "markets" }.Start();
        }
        // bug-hunt M-3/M-4: a callback that touches a closing window must never take the app down from a background thread
        public static void Done(Action done)
        {
            if (done == null) return;
            try { done(); } catch (Exception e) { if (!(e is InvalidOperationException || e is ObjectDisposedException)) throw; }
        }

        // ---------- what the numbers say (pure, for the pages and the self-test)
        // the value on or just before a day (or NaN)
        public static double At(Series s, DateTime day)
        {
            if (s == null) return double.NaN;
            for (int i = s.Count - 1; i >= 0; i--) if (s.D[i] <= day) return s.V[i];
            return double.NaN;
        }
        public static double Pct(double now, double then) { return double.IsNaN(now) || double.IsNaN(then) || then <= 0 ? double.NaN : (now - then) / then * 100; }
        public static double ChangeOver(Series s, TimeSpan span) { return s == null || s.Count == 0 ? double.NaN : Pct(s.Last, At(s, s.LastDay - span)); }
        public static Series Window(Series s, DateTime from)
        {
            var w = new Series { Code = s == null ? "" : s.Code }; if (s == null) return w;
            for (int i = 0; i < s.Count; i++) if (s.D[i] >= from) { w.D.Add(s.D[i]); w.V.Add(s.V[i]); }
            return w;
        }
        // how many periods in a row it went the same way (+n up, -n down, 0 flat or unknown)
        public static int Streak(Series s)
        {
            if (s == null || s.Count < 2) return 0;
            int dir = Math.Sign(s.V[s.Count - 1] - s.V[s.Count - 2]), n = 0; if (dir == 0) return 0;
            for (int i = s.Count - 1; i > 0 && Math.Sign(s.V[i] - s.V[i - 1]) == dir; i--) n++;
            return dir * n;
        }
        // the policy rate's last move: the first day the current value held
        public static DateTime RateSince(Series s)
        {
            if (s == null || s.Count == 0) return DateTime.MinValue;
            int i = s.Count - 1; while (i > 0 && Math.Abs(s.V[i - 1] - s.Last) < 0.001) i--;
            return i == 0 ? DateTime.MinValue : s.D[i];
        }
        // one unit of a buys this much b, through the Canadian dollar (CAD = 1)
        // ---------- 1.1.7 (D7): one unit of a currency in your market's currency, day by day. Canada: the Bank's own series.
        // Elsewhere: two Bank of Canada series crossed on the same days (USD in CAD / BDT... in CAD), or - when either side is a
        // currency the Bank doesn't publish - today's rate only, from the keyless source.
        static readonly Dictionary<string, Series> crossCache = new Dictionary<string, Series>(StringComparer.Ordinal); static long crossVer = -1; static string crossHome = "";
        public static Series FxIn(string c)
        {
            string h = MyMarket.Home; if (c == h) return null;
            if (h == "CAD" && Boc(c)) return Get("FX:" + c);
            lock (k) { if (crossVer != Ver || crossHome != h) { crossCache.Clear(); crossVer = Ver; crossHome = h; } Series cs; if (crossCache.TryGetValue(c, out cs)) return cs; }
            Series r = null;
            if (!(Boc(c) || c == "CAD") || !(Boc(h) || h == "CAD"))
            {
                double vc = c == "CAD" ? 1 : MyMarket.ErCad(c), vh = h == "CAD" ? 1 : MyMarket.ErCad(h);
                if (!double.IsNaN(vc) && !double.IsNaN(vh) && vh > 0) { r = new Series { Code = c + "/" + h }; r.D.Add(MyMarket.ErDay == DateTime.MinValue ? DateTime.Today : MyMarket.ErDay); r.V.Add(vc / vh); }
            }
            else r = CrossSeries(c == "CAD" ? null : Get("FX:" + c), h == "CAD" ? null : Get("FX:" + h), c + "/" + h);
            lock (k) crossCache[c] = r; return r;
        }
        // a in CAD over b in CAD on b's days (a null side is the Canadian dollar itself, worth 1)
        internal static Series CrossSeries(Series a, Series b, string code)
        {
            var bb = b; if (bb == null) return a;   /* home is the Canadian dollar: the Bank's series as it is */
            if (bb.Count == 0 || (a != null && a.Count == 0)) return null;
            var r = new Series { Code = code }; int j = 0;
            for (int i = 0; i < bb.Count; i++)
            {
                double va = 1;
                if (a != null) { while (j + 1 < a.Count && a.D[j + 1] <= bb.D[i]) j++; if (a.D[j] > bb.D[i]) continue; va = a.V[j]; }
                if (bb.V[i] > 0) { r.D.Add(bb.D[i]); r.V.Add(va / bb.V[i]); }
            }
            return r;
        }
        // fetch / load what FxIn(c) needs
        // 19 Dec PC review: Day's numbers off ("Off until you turn it on") or online lookups off by IT - no currency request, whoever asks
        internal static bool FxOnline { get { return Cfg.TradeFx && !Policy.NoOnline; } }
        public static void FetchFx(string c, Action done)
        {
            if (!FxOnline) { LoadFx(c); return; }
            string h = MyMarket.Home;
            if (!(Boc(c) || c == "CAD") || !(Boc(h) || h == "CAD")) { MyMarket.ErFetch(done); return; }
            if (c != "CAD") Fetch("FX:" + c, done); if (h != "CAD" && h != c) Fetch("FX:" + h, done);
        }
        public static void LoadFx(string c) { if (Boc(c)) Load("FX:" + c); if (Boc(MyMarket.Home)) Load("FX:" + MyMarket.Home); }
        // who the rate comes from, for the line under it
        public static string FxSource(string c) { string h = MyMarket.Home; return (Boc(c) || c == "CAD") && (Boc(h) || h == "CAD") ? "Bank of Canada" : "open.er-api.com"; }
        public static double Cross(string a, string b)
        {
            double va = a == "CAD" ? 1 : At(Get("FX:" + a), DateTime.MaxValue), vb = b == "CAD" ? 1 : At(Get("FX:" + b), DateTime.MaxValue);
            return double.IsNaN(va) || double.IsNaN(vb) || vb <= 0 ? double.NaN : va / vb;
        }

        // ---------- the world's exchanges (regular hours, local time) - holidays are known only for New York and Toronto (Markets.cs)
        public sealed class Exchange { public string Name, City, Zone, Ccy; public TimeSpan Open, Close, LunchFrom, LunchTo; public bool FriSat; }   /* FriSat: the weekend is Friday and Saturday (Dhaka, Riyadh) */
        public static bool Weekend(Exchange x, DateTime local) { var d = local.DayOfWeek; return x.FriSat ? d == DayOfWeek.Friday || d == DayOfWeek.Saturday : d == DayOfWeek.Saturday || d == DayOfWeek.Sunday; }
        // a closed day: New York and Toronto from their rules (Markets.cs), the others from MyMarket's rules and tables
        static bool HolidayAt(Exchange x, DateTime localDay) { if (x.Name == "New York" || x.Name == "Toronto") return Markets.Holiday(localDay, x.Name == "New York" ? "us" : "ca") != null; return !string.IsNullOrEmpty(MyMarket.Holiday(x.Name, localDay)); }
        public static readonly Exchange[] Exchanges = {
            new Exchange { Name = "Tokyo", City = "Tokyo", Zone = "Tokyo Standard Time", Ccy = "JPY", Open = new TimeSpan(9, 0, 0), Close = new TimeSpan(15, 30, 0), LunchFrom = new TimeSpan(11, 30, 0), LunchTo = new TimeSpan(12, 30, 0) },
            new Exchange { Name = "Shanghai", City = "Shanghai", Zone = "China Standard Time", Ccy = "CNY", Open = new TimeSpan(9, 30, 0), Close = new TimeSpan(15, 0, 0), LunchFrom = new TimeSpan(11, 30, 0), LunchTo = new TimeSpan(13, 0, 0) },
            new Exchange { Name = "Hong Kong", City = "Hong Kong", Zone = "China Standard Time", Ccy = "HKD", Open = new TimeSpan(9, 30, 0), Close = new TimeSpan(16, 0, 0), LunchFrom = new TimeSpan(12, 0, 0), LunchTo = new TimeSpan(13, 0, 0) },
            new Exchange { Name = "Mumbai", City = "Mumbai", Zone = "India Standard Time", Ccy = "INR", Open = new TimeSpan(9, 15, 0), Close = new TimeSpan(15, 30, 0) },
            new Exchange { Name = "Frankfurt", City = "Frankfurt", Zone = "W. Europe Standard Time", Ccy = "EUR", Open = new TimeSpan(9, 0, 0), Close = new TimeSpan(17, 30, 0) },
            new Exchange { Name = "Paris", City = "Paris", Zone = "Romance Standard Time", Ccy = "EUR", Open = new TimeSpan(9, 0, 0), Close = new TimeSpan(17, 30, 0) },
            new Exchange { Name = "London", City = "London", Zone = "GMT Standard Time", Ccy = "GBP", Open = new TimeSpan(8, 0, 0), Close = new TimeSpan(16, 30, 0) },
            new Exchange { Name = "Toronto", City = "Toronto", Zone = "Eastern Standard Time", Ccy = "CAD", Open = new TimeSpan(9, 30, 0), Close = new TimeSpan(16, 0, 0) },
            new Exchange { Name = "New York", City = "New York", Zone = "Eastern Standard Time", Ccy = "USD", Open = new TimeSpan(9, 30, 0), Close = new TimeSpan(16, 0, 0) },
            // 1.1.7 (D7): the built-in markets' own exchanges, and Warsaw for the first Custom market
            new Exchange { Name = "Madrid", City = "Madrid", Zone = "Romance Standard Time", Ccy = "EUR", Open = new TimeSpan(9, 0, 0), Close = new TimeSpan(17, 30, 0) },
            new Exchange { Name = "Mexico City", City = "Mexico City", Zone = "Central Standard Time (Mexico)", Ccy = "MXN", Open = new TimeSpan(8, 30, 0), Close = new TimeSpan(15, 0, 0) },
            new Exchange { Name = "Riyadh", City = "Riyadh", Zone = "Arab Standard Time", Ccy = "SAR", Open = new TimeSpan(10, 0, 0), Close = new TimeSpan(15, 0, 0), FriSat = true },
            new Exchange { Name = "Dhaka", City = "Dhaka", Zone = "Bangladesh Standard Time", Ccy = "BDT", Open = new TimeSpan(10, 0, 0), Close = new TimeSpan(14, 30, 0), FriSat = true },
            new Exchange { Name = "Warsaw", City = "Warsaw", Zone = "Central European Standard Time", Ccy = "PLN", Open = new TimeSpan(9, 0, 0), Close = new TimeSpan(17, 0, 0) },
            // 29 Nov (Adeeb: India, Brazil, Nigeria, Australia, Sweden) - Mumbai was already here
            new Exchange { Name = "São Paulo", City = "São Paulo", Zone = "E. South America Standard Time", Ccy = "BRL", Open = new TimeSpan(10, 0, 0), Close = new TimeSpan(17, 55, 0) },
            new Exchange { Name = "Lagos", City = "Lagos", Zone = "W. Central Africa Standard Time", Ccy = "NGN", Open = new TimeSpan(10, 0, 0), Close = new TimeSpan(14, 30, 0) },
            new Exchange { Name = "Sydney", City = "Sydney", Zone = "AUS Eastern Standard Time", Ccy = "AUD", Open = new TimeSpan(10, 0, 0), Close = new TimeSpan(16, 0, 0) },
            new Exchange { Name = "Stockholm", City = "Stockholm", Zone = "W. Europe Standard Time", Ccy = "SEK", Open = new TimeSpan(9, 0, 0), Close = new TimeSpan(17, 30, 0) } };
        public static DateTime LocalTo(Exchange x, DateTime utc)
        {
            try { return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(x.Zone)); }
            catch (Exception e) { if (!(e is TimeZoneNotFoundException || e is InvalidTimeZoneException)) throw; return DateTime.MinValue; }
        }
        // Mexico City and São Paulo have no clock change of their own and move their hours with New York's: the same close there all
        // year. Mexico 08:30-15:00, and 07:30-14:00 while New York is on summer time; São Paulo 10:00-17:55, and 10:00-16:55
        // then (B3 circulars 005/2026 and 050/2026; the brokers' notices of the Mexican exchange, 9 Mar - 30 Oct 2026)
        internal static void Hours(Exchange x, DateTime day, out TimeSpan open, out TimeSpan close)
        {
            open = x.Open; close = x.Close; if (x.Name != "Mexico City" && x.Name != "São Paulo") return; if (!UsSummer(day)) return;
            if (x.Name == "Mexico City") open -= TimeSpan.FromHours(1); close -= TimeSpan.FromHours(1);
        }
        // second Sunday of March to the first Sunday of November (the US rule since 2007)
        internal static bool UsSummer(DateTime day) { Func<int, int, DateTime> sun = (m, n) => { var d = new DateTime(day.Year, m, 1); return d.AddDays((7 - (int)d.DayOfWeek) % 7 + 7 * (n - 1)); }; return day.Date >= sun(3, 2) && day.Date < sun(11, 1); }
        // "open", "lunch", "closed" (weekends, holidays and half days where they're known)
        public static string State(Exchange x, DateTime utc)
        {
            var t = LocalTo(x, utc); if (t == DateTime.MinValue) return "unknown";
            if (Weekend(x, t) || HolidayAt(x, t.Date)) return "closed";
            TimeSpan open, close; Hours(x, t.Date, out open, out close);
            if (x.Name == "New York" || x.Name == "Toronto") close = Markets.Close(t.Date, x.Name == "New York" ? "us" : "ca");
            else { var ec = MyMarket.EarlyClose(x.Name, t.Date); if (ec.HasValue) close = ec.Value; }   /* QA data L-16 */
            var tod = t.TimeOfDay;
            if (tod < open || tod >= close) return "closed";
            if (x.LunchTo > x.LunchFrom && tod >= x.LunchFrom && tod < x.LunchTo) return "lunch";
            return "open";
        }
        // the exchange's session today (or the next weekday's) in the PC's own time, for the day-strip
        public static Tuple<DateTime, DateTime> NextSession(Exchange x, DateTime utc)
        {
            TimeZoneInfo tz; try { tz = TimeZoneInfo.FindSystemTimeZoneById(x.Zone); } catch (Exception e) { if (!(e is TimeZoneNotFoundException || e is InvalidTimeZoneException)) throw; return null; }
            var t = TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
            for (int add = 0; add < 8; add++)
            {
                var d = t.Date.AddDays(add);
                if (Weekend(x, d) || HolidayAt(x, d)) continue;
                bool na = x.Name == "New York" || x.Name == "Toronto"; string venue = x.Name == "New York" ? "us" : "ca";
                TimeSpan open, close; Hours(x, d, out open, out close); close = na ? Markets.Close(d, venue) : MyMarket.EarlyClose(x.Name, d) ?? close;
                if (add == 0 && t.TimeOfDay >= close) continue;
                var o = TimeZoneInfo.ConvertTimeToUtc(d + open, tz).ToLocalTime(); var c = TimeZoneInfo.ConvertTimeToUtc(d + close, tz).ToLocalTime();
                return Tuple.Create(o, c);
            }
            return null;
        }

        // ---------- index levels and futures: only with the person's own Financial Modeling Prep key (kept encrypted with the
        // sports keys). 250 calls a day on the free plan: one call per symbol, every 15 minutes at most, stops at 230.
        public sealed class Quote { public string Sym, Name, Region, Ccy, Unit = ""; public double Price = double.NaN, Pct = double.NaN, WeekPct = double.NaN, Lo = double.NaN, Hi = double.NaN; public DateTime When; }   /* Lo/Hi: the day's range (1.1.7 company cards) */
        public static readonly string[][] IndexList = {   /* symbol, name, region, currency, exchange */
            new[] { "^GSPC", "S&P 500", "Americas", "USD", "New York" }, new[] { "^IXIC", "Nasdaq Composite", "Americas", "USD", "New York" },
            new[] { "^DJI", "Dow Jones", "Americas", "USD", "New York" }, new[] { "^GSPTSE", "S&P/TSX Composite", "Americas", "CAD", "Toronto" },
            new[] { "^FTSE", "FTSE 100 (London)", "Europe", "GBP", "London" }, new[] { "^GDAXI", "DAX (Frankfurt)", "Europe", "EUR", "Frankfurt" },
            new[] { "^FCHI", "CAC 40 (Paris)", "Europe", "EUR", "Paris" }, new[] { "^STOXX50E", "Euro Stoxx 50", "Europe", "EUR", "Frankfurt" },
            new[] { "^N225", "Nikkei 225 (Tokyo)", "Asia", "JPY", "Tokyo" }, new[] { "000001.SS", "Shanghai Composite", "Asia", "CNY", "Shanghai" },
            new[] { "^HSI", "Hang Seng (Hong Kong)", "Asia", "HKD", "Hong Kong" }, new[] { "^NSEI", "Nifty 50 (Mumbai)", "Asia", "INR", "Mumbai" },
            // 1.1.7 (D7): fetched and shown only when they're your market's own ("x") - the free plan's calls stay where they were
            new[] { "^IBEX", "IBEX 35 (Madrid)", "Europe", "EUR", "Madrid", "x" }, new[] { "^MXX", "IPC (Mexico)", "Americas", "MXN", "Mexico City", "x" }, new[] { "^TASI.SR", "Tadawul All Share (Riyadh)", "Asia", "SAR", "Riyadh", "x" },
            new[] { "^BVSP", "Ibovespa (São Paulo)", "Americas", "BRL", "São Paulo", "x" }, new[] { "^AXJO", "S&P/ASX 200 (Sydney)", "Asia", "AUD", "Sydney", "x" }, new[] { "^OMX", "OMX Stockholm 30", "Europe", "SEK", "Stockholm", "x" } };
        public static IEnumerable<string[]> IndexShown { get { string home = MyMarket.Current.Index; return IndexList.Where(i => i.Length < 6 || i[0] == home).OrderBy(i => i[0] == home ? 0 : 1); } }
        public static readonly string[][] FuturesList = {   /* symbol, name, unit */
            new[] { "CLUSD", "WTI crude oil", "USD per barrel" }, new[] { "BZUSD", "Brent crude oil", "USD per barrel" }, new[] { "NGUSD", "Natural gas", "USD per MMBtu" },
            new[] { "GCUSD", "Gold", "USD per ounce" }, new[] { "SIUSD", "Silver", "USD per ounce" }, new[] { "HGUSD", "Copper", "USD per pound" } };
        public static Dictionary<string, Quote> Quotes = new Dictionary<string, Quote>(); public static string QuoteNote = "";
        static volatile bool qBusy; static readonly DateTime[] qTried = { DateTime.MinValue, DateTime.MinValue, DateTime.MinValue, DateTime.MinValue };   /* [3]: your companies */   /* R2-066: the indexes and the futures each keep their own clock */
        public static void QuoteKeyChanged() { qTried[0] = qTried[1] = qTried[2] = qTried[3] = DateTime.MinValue; System.Threading.Interlocked.Increment(ref keyGen); }
        static int keyGen;   /* 19 Dec (T11-11): a round started with the old key writes nothing after the key changed */   /* R2-067: a new key is tried at once */
        // ---------- companies to follow (24 Nov, Adeeb: "how do I even add Anthropic, Google, Meta?"): well-known names to pick from,
        // by group - ticker, name, group, exchange. A name with "-" as its ticker has no public shares (it is shown, and says so).
        public static readonly string[][] Companies = {
            new[] { "AAPL", "Apple", "Popular", "Nasdaq" }, new[] { "MSFT", "Microsoft", "Popular", "Nasdaq" }, new[] { "GOOGL", "Alphabet (Google)", "Popular", "Nasdaq" },
            new[] { "AMZN", "Amazon", "Popular", "Nasdaq" }, new[] { "META", "Meta Platforms", "Popular", "Nasdaq" }, new[] { "NVDA", "NVIDIA", "Popular", "Nasdaq" },
            new[] { "TSLA", "Tesla", "Popular", "Nasdaq" }, new[] { "NFLX", "Netflix", "Popular", "Nasdaq" }, new[] { "JPM", "JPMorgan Chase", "Popular", "New York" },
            new[] { "AMD", "AMD", "AI and tech", "Nasdaq" }, new[] { "AVGO", "Broadcom", "AI and tech", "Nasdaq" }, new[] { "TSM", "TSMC", "AI and tech", "New York" },
            new[] { "ORCL", "Oracle", "AI and tech", "New York" }, new[] { "PLTR", "Palantir", "AI and tech", "Nasdaq" }, new[] { "IBM", "IBM", "AI and tech", "New York" },
            new[] { "CRM", "Salesforce", "AI and tech", "New York" }, new[] { "INTC", "Intel", "AI and tech", "Nasdaq" }, new[] { "ADBE", "Adobe", "AI and tech", "Nasdaq" },
            new[] { "-", "Anthropic", "AI and tech", "private" }, new[] { "-", "OpenAI", "AI and tech", "private" }, new[] { "-", "SpaceX", "AI and tech", "private" },
            new[] { "SHOP.TO", "Shopify", "Canada", "Toronto" }, new[] { "RY.TO", "Royal Bank of Canada", "Canada", "Toronto" }, new[] { "TD.TO", "TD Bank", "Canada", "Toronto" },
            new[] { "BNS.TO", "Scotiabank", "Canada", "Toronto" }, new[] { "BMO.TO", "BMO", "Canada", "Toronto" }, new[] { "ENB.TO", "Enbridge", "Canada", "Toronto" },
            new[] { "CNR.TO", "CN Rail", "Canada", "Toronto" }, new[] { "BCE.TO", "BCE (Bell)", "Canada", "Toronto" }, new[] { "CSU.TO", "Constellation Software", "Canada", "Toronto" },
            // QA 1.1.7 data ML-10 (Adeeb, 29 Nov): local names for the new markets - only tickers seen at Financial Modeling Prep (its
            // free plan prices US shares only, so these need a paid plan, like the Canada ones). Lagos: none found there yet.
            new[] { "TCS.NS", "TCS", "India", "Mumbai" }, new[] { "HDFCBANK.NS", "HDFC Bank", "India", "Mumbai" }, new[] { "INFY.NS", "Infosys", "India", "Mumbai" },
            new[] { "ICICIBANK.NS", "ICICI Bank", "India", "Mumbai" }, new[] { "SBIN.NS", "State Bank of India", "India", "Mumbai" },
            new[] { "PETR4.SA", "Petrobras", "Brazil", "São Paulo" }, new[] { "BHP.AX", "BHP", "Australia", "Sydney" },
            new[] { "HM-B.ST", "H&M", "Sweden", "Stockholm" }, new[] { "ASSA-B.ST", "Assa Abloy", "Sweden", "Stockholm" },
            // hunters17 ML-4: Nigeria - the price services don't carry Lagos (NGX) itself, so the two big Nigerian names also listed in London
            new[] { "AAF.L", "Airtel Africa", "Nigeria", "London" }, new[] { "SEPL.L", "Seplat Energy", "Nigeria", "London" },
            new[] { "^GSPC", "S&P 500", "Indexes", "New York" }, new[] { "^IXIC", "Nasdaq Composite", "Indexes", "New York" }, new[] { "^DJI", "Dow Jones", "Indexes", "New York" },
            new[] { "^GSPTSE", "S&P/TSX Composite", "Indexes", "Toronto" }, new[] { "^FTSE", "FTSE 100 (London)", "Indexes", "London" }, new[] { "^N225", "Nikkei 225 (Tokyo)", "Indexes", "Tokyo" },
            new[] { "BTCUSD", "Bitcoin", "Crypto", "24/7" }, new[] { "ETHUSD", "Ethereum", "Crypto", "24/7" }, new[] { "GCUSD", "Gold", "Commodities", "futures" }, new[] { "SIUSD", "Silver", "Commodities", "futures" }, new[] { "CLUSD", "WTI crude oil", "Commodities", "futures" } };
        public static readonly string[] CompanyGroups = { "Popular", "AI and tech", "Canada", "India", "Brazil", "Australia", "Sweden", "Nigeria", "Indexes", "Crypto", "Commodities" };
        // your list (Cfg.Follow): at most 20, in your order, junk dropped
        public static List<string> Follow() { return (Cfg.Follow ?? "").Split(',').Select(z => z.Trim()).Where(ValidSym).Distinct().Take(20).ToList(); }
        public static void SetFollow(IEnumerable<string> l) { Cfg.Follow = string.Join(",", l.Where(ValidSym).Distinct().Take(20)); Cfg.Save(); }
        public static void FetchFollow(Action done) { var l = Follow(); if (l.Count > 0) FetchList(3, l, done); }
        // a name or ticker search at the service you have a key for (the picker's search box) - [ticker, name, exchange]
        public static List<string[]> Search(string q)
        {
            var res = new List<string[]>(); q = (q ?? "").Trim(); if (q.Length < 2 || Policy.NoOnline) return res;
            try
            {
                string k1 = Sports.Key("fmp"), k2 = Sports.Key("finnhub"), k3 = Sports.Key("twelve");
                // PX-ML10: each service you have a key for is tried in turn until one finds something
                if (k1 != "" && Room("fmp"))   /* 20 Dec: the search counts against the free calls like a quote */
                {
                try
                {
                    string b = HttpSmall.Get("https://financialmodelingprep.com/stable/search-name?query=" + Uri.EscapeDataString(q) + "&limit=15&apikey=" + Uri.EscapeDataString(k1), 128); Call();
                    foreach (Match m in Regex.Matches(b ?? "", "\\{[^{}]*?\"symbol\"\\s*:\\s*\"([^\"]{1,20})\"[^{}]*?\"name\"\\s*:\\s*\"([^\"]{1,80})\"[^{}]*?\\}")) { string ex = Regex.Match(m.Value, "\"exchange\"\\s*:\\s*\"([^\"]{1,20})\"").Groups[1].Value; res.Add(new[] { m.Groups[1].Value, m.Groups[2].Value, ex }); }
                }
                catch (Exception e) { if (!(e is System.Net.WebException || e is IOException)) throw; Program.Log("search: " + e.GetType().Name); }
                }
                if (res.Count == 0 && k2 != "" && Room("finnhub"))   /* 19 Dec (T9-11): searches count against the same per-minute and day caps */
                {
                try
                {
                    string b = HttpSmall.Get("https://finnhub.io/api/v1/search?q=" + Uri.EscapeDataString(q) + "&token=" + Uri.EscapeDataString(k2), 128); Spent("finnhub");
                    foreach (Match m in Regex.Matches(b ?? "", "\"description\"\\s*:\\s*\"([^\"]{1,80})\"[^{}]*?\"symbol\"\\s*:\\s*\"([^\"]{1,20})\"")) res.Add(new[] { m.Groups[2].Value, m.Groups[1].Value, "" });
                }
                catch (Exception e) { if (!(e is System.Net.WebException || e is IOException)) throw; Program.Log("search: " + e.GetType().Name); }
                }
                if (res.Count == 0 && k3 != "" && Room("twelve"))
                {
                try
                {
                    string b = HttpSmall.Get("https://api.twelvedata.com/symbol_search?symbol=" + Uri.EscapeDataString(q) + "&apikey=" + Uri.EscapeDataString(k3), 128); Spent("twelve");
                    foreach (Match m in Regex.Matches(b ?? "", "\\{[^{}]*?\"symbol\"\\s*:\\s*\"([^\"]{1,20})\"[^{}]*?\"instrument_name\"\\s*:\\s*\"([^\"]{1,80})\"[^{}]*?\"exchange\"\\s*:\\s*\"([^\"]{1,20})\"")) res.Add(new[] { m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value });
                }
                catch (Exception e) { if (!(e is System.Net.WebException || e is IOException)) throw; Program.Log("search: " + e.GetType().Name); }
                }
            }
            catch (Exception e) { if (!(e is System.Net.WebException || e is IOException)) throw; Program.Log("search: " + e.GetType().Name); }
            foreach (var r in res) if (string.IsNullOrEmpty(r[2])) r[2] = Venue(r[0]);   /* PX-L2: the exchange column is never empty */
            return res.Where(r => ValidSym(r[0])).GroupBy(r => r[0]).Select(gr => gr.First()).Take(15).ToList();
        }
        // the price services, in the order they're asked: key name, name, where to get a free key, what the free plan gives
        public static readonly string[][] Providers = {
            new[] { "fmp", "Financial Modeling Prep", "https://site.financialmodelingprep.com/register", "250 calls a day - indexes, shares, futures" },
            new[] { "finnhub", "Finnhub", "https://finnhub.io/register", "60 calls a minute - US shares" },
            new[] { "twelve", "Twelve Data", "https://twelvedata.com/register", "800 calls a day - US shares and crypto" } };
        public static bool HasQuoteKey() { return KeyCount() > 0; }
        static int KeyCount() { return Providers.Count(p => Sports.Key(p[0]) != ""); }
        // what each service can price on its free plan: FMP anything; Finnhub plain US tickers; Twelve Data plain US tickers and BTC/ETH
        internal static bool Covers(string prov, string sym)
        {
            if (prov == "fmp") return true;
            bool plain = Regex.IsMatch(sym ?? "", "^[A-Z]{1,5}(\\.[AB])?$") && !FuturesList.Any(f => f[0] == sym);   /* PX-L1: BRK.B, BF.A - share classes, still New York */
            if (prov == "finnhub") return plain;
            return plain || sym == "BTCUSD" || sym == "ETHUSD";
        }
        // one price from one service (throws WebException when the service can't be reached or refuses the key)
        internal static Quote Ask(string prov, string key, string sym)
        {
            if (prov == "fmp") return ParseFmp(HttpSmall.Get("https://financialmodelingprep.com/stable/quote?symbol=" + Uri.EscapeDataString(sym) + "&apikey=" + Uri.EscapeDataString(key), 64), sym);
            if (prov == "finnhub") return ParseFinnhub(HttpSmall.Get("https://finnhub.io/api/v1/quote?symbol=" + Uri.EscapeDataString(sym) + "&token=" + Uri.EscapeDataString(key), 16), sym);
            string ts = sym == "BTCUSD" ? "BTC/USD" : sym == "ETHUSD" ? "ETH/USD" : sym;
            return ParseTwelve(HttpSmall.Get("https://api.twelvedata.com/quote?symbol=" + Uri.EscapeDataString(ts) + "&apikey=" + Uri.EscapeDataString(key), 32), sym);
        }
        static double JNum(string json, string key) { var m = Regex.Match(json ?? "", "\"" + key + "\"\\s*:\\s*\"?(-?[0-9]+(?:\\.[0-9]+)?(?:[eE][-+]?[0-9]+)?)\"?"); double v; return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        static Quote Named(Quote q, string json)
        {
            var c = Companies.FirstOrDefault(z => z[0] == q.Sym); if (c != null) { q.Name = c[1]; return q; }
            var nm = Regex.Match(json ?? "", "\"(?:name|instrument_name)\"\\s*:\\s*\"([^\"]{1,60})\""); q.Name = nm.Success ? nm.Groups[1].Value : q.Sym; return q;
        }
        public static Quote ParseFinnhub(string json, string sym)
        {
            double price = JNum(json, "c"), pct = JNum(json, "dp"), ts = JNum(json, "t");
            if (double.IsNaN(price) || price <= 0 || price > 1e7) return null;   /* Finnhub answers 0 for a symbol it doesn't know */
            var fq = Named(new Quote { Sym = sym, Price = price, Pct = Math.Abs(pct) < 1000 ? pct : double.NaN, When = !double.IsNaN(ts) && ts > 946684800 && ts < 4102444800 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts) : DateTime.UtcNow }, json);
            Range(fq, JNum(json, "l"), JNum(json, "h")); return fq;
        }
        static void Range(Quote q, double lo, double hi) { if (q != null && !double.IsNaN(lo) && !double.IsNaN(hi) && lo > 0 && hi >= lo && hi < 1e7) { q.Lo = lo; q.Hi = hi; } }
        public static Quote ParseTwelve(string json, string sym)
        {
            if ((json ?? "").IndexOf("\"status\":\"error\"", StringComparison.Ordinal) >= 0) return null;
            double price = JNum(json, "close"), pct = JNum(json, "percent_change"), ts = JNum(json, "timestamp");
            if (double.IsNaN(price) || price <= 0 || price > 1e7) return null;
            var q = Named(new Quote { Sym = sym, Price = price, Pct = Math.Abs(pct) < 1000 ? pct : double.NaN, When = !double.IsNaN(ts) && ts > 946684800 && ts < 4102444800 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts) : DateTime.UtcNow }, json);
            var cc = Regex.Match(json ?? "", "\"currency\"\\s*:\\s*\"([A-Z]{3})\""); if (cc.Success) q.Ccy = cc.Groups[1].Value;   /* PX-ML7 */
            Range(q, JNum(json, "low"), JNum(json, "high"));
            return q;
        }
        // 21 Nov (Adeeb): your own key, your own speed - every hour, 15 minutes (the free plan's pace), 5 minutes or every minute (paid)
        public static int EveryMin { get { int m; return int.TryParse(Cfg.FmpEvery, out m) && m >= 1 ? m : 15; } }
        public static bool FreePace { get { return EveryMin >= 15; } }
        static string CallsFile(string prov) { return Path.Combine(Program.DataDir, prov == "fmp" ? "mk-calls.txt" : "mk-calls-" + prov + ".txt"); }   /* FMP keeps its old file */
        static int CallsToday() { return CallsToday("fmp"); }
        static int CallsToday(string prov)
        {
            try { string f = CallsFile(prov); if (File.Exists(f)) { var p = File.ReadAllText(f).Split(' '); int n; if (p.Length == 2 && p[0] == DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) && int.TryParse(p[1], out n)) return n; } }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
            return 0;
        }
        static void Call() { Call("fmp"); }
        static void Call(string prov) { try { File.WriteAllText(CallsFile(prov), DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " " + (CallsToday(prov) + 1).ToString(CultureInfo.InvariantCulture)); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; } }
        public static void FetchQuotes(bool futures, Action done) { FetchList(futures ? 1 : 0, futures ? FuturesList.Select(f => f[0]).ToList() : IndexShown.Select(f => f[0]).ToList(), done); }
        // the corner widget's own symbols (24 Nov): any the person typed (AAPL, SHOP.TO) plus the listed ones, at the key's pace
        public static int CallsUsedToday { get { return CallsToday(); } }
        public static readonly Dictionary<string, List<double>> Hist = new Dictionary<string, List<double>>();   /* the widget's little graph: the last 40 prices seen */
        public static void FetchWidget(List<string> syms, Action done) { if (syms.Count > 0) FetchList(2, syms.Take(6).ToList(), done); }
        // hunters13 data M1: symbols the service answered without a price today (a typo, delisted, a wrong suffix): after two, the
        // widget stops asking for it until tomorrow (UTC) and says so - the good symbols keep their calls
        static readonly Dictionary<string, int> noQuote = new Dictionary<string, int>(); static string noQuoteDay = "";
        public static bool Dead(string sym) { lock (k) { NoQuoteDay(); int n; return noQuote.TryGetValue(sym, out n) && n >= 2; } }
        static void NoQuoteDay() { string d = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); if (d != noQuoteDay) { noQuote.Clear(); noQuoteDay = d; } }
        // hunters12 data M3: is this symbol's own market open right now - an index by its exchange, a typed symbol by its suffix
        // (.TO Toronto, .L London, .T Tokyo...; none: New York), futures Sunday evening to Friday evening (Eastern) but their daily hour
        public static bool OpenNow(string sym, DateTime utc)
        {
            if (string.IsNullOrEmpty(sym) || sym.StartsWith("FX:", StringComparison.Ordinal)) return false;
            if (sym == "BTCUSD" || sym == "ETHUSD") return true;   /* PX-ML9: crypto trades around the clock */
            if (FuturesList.Any(f => f[0] == sym))
            {
                var et = Trading.EasternNow(); var t = et.TimeOfDay; var d = et.DayOfWeek;
                if (d == DayOfWeek.Saturday) return false; if (d == DayOfWeek.Sunday) return t >= new TimeSpan(18, 0, 0); if (d == DayOfWeek.Friday) return t < new TimeSpan(17, 0, 0);
                return t < new TimeSpan(17, 0, 0) || t >= new TimeSpan(18, 0, 0);
            }
            string v = Venue(sym); var x = Exchanges.FirstOrDefault(e => e.Name == v); if (x == null || State(x, utc) != "open") return false;   /* hunters14 CORE-L2: a lunch break is not open for fetching (the price can't change) */
            // widget ML-2: where today's holidays aren't known (Mumbai and Lagos always, a table past its end) the price says it
            Quote q; DateTime at; lock (k) { Quotes.TryGetValue(sym, out q); fetchedAt.TryGetValue(sym, out at); }
            return q == null || !QuietDay(x, utc, q.When, at);
        }
        // a day the exchange's calendar can't tell (MyMarket.Holiday: null) that is closed all the same: asked at least half an
        // hour into today's session, the service still had nothing traded since the open - a holiday. Asked again only at the
        // closed pace (Due: 12 h), so a holiday no longer spends the free calls every 15 minutes all session.
        internal static bool QuietDay(Exchange x, DateTime utc, DateTime tradeUtc, DateTime fetchedUtc)
        {
            if (x.Name == "New York" || x.Name == "Toronto" || fetchedUtc == DateTime.MinValue || tradeUtc == DateTime.MinValue) return false;
            var t = LocalTo(x, utc); if (t == DateTime.MinValue || MyMarket.Holiday(x.Name, t.Date) != null) return false;   /* known: State already said */
            TimeSpan op, cl; Hours(x, t.Date, out op, out cl); DateTime open = t.Date + op, asked = LocalTo(x, fetchedUtc), traded = LocalTo(x, tradeUtc);
            return asked >= open.AddMinutes(30) && asked.Date == t.Date && traded < open;
        }
        public static string Venue(string sym)
        {
            var ix = IndexList.FirstOrDefault(i => i[0] == sym); if (ix != null) return ix[4];
            string u = (sym ?? "").ToUpperInvariant();
            foreach (var p in new[] { new[] { ".TO", "Toronto" }, new[] { ".V", "Toronto" }, new[] { ".NE", "Toronto" }, new[] { ".CN", "Toronto" }, new[] { ".L", "London" }, new[] { ".T", "Tokyo" }, new[] { ".SS", "Shanghai" }, new[] { ".SZ", "Shanghai" }, new[] { ".HK", "Hong Kong" }, new[] { ".NS", "Mumbai" }, new[] { ".BO", "Mumbai" }, new[] { ".DE", "Frankfurt" }, new[] { ".F", "Frankfurt" }, new[] { ".PA", "Paris" }, new[] { ".MC", "Madrid" }, new[] { ".MX", "Mexico City" }, new[] { ".SR", "Riyadh" }, new[] { ".WA", "Warsaw" }, new[] { ".SA", "São Paulo" }, new[] { ".AX", "Sydney" }, new[] { ".ST", "Stockholm" } })
                if (u.EndsWith(p[0], StringComparison.Ordinal)) return p[1];
            return "New York";
        }
        public static bool ValidSym(string s) { return !string.IsNullOrEmpty(s) && s.Length <= 20 && Regex.IsMatch(s, @"^[\^A-Za-z0-9.=\-]{1,20}$"); }
        // hunters15 B4: one clock per symbol, shared by the four callers (Markets indexes, futures, the widget, your companies) -
        // a symbol fetched a minute ago by one isn't fetched again by another (PX-ML2)
        static readonly Dictionary<string, DateTime> fetchedAt = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        // per-service pace (PX-ML5): Twelve Data 800 a day and 8 a minute, Finnhub 60 a minute, FMP 250 a day (free plan)
        static readonly Dictionary<string, Queue<DateTime>> perMin = new Dictionary<string, Queue<DateTime>>();
        static int MinuteCap(string prov) { return prov == "twelve" ? 8 : prov == "finnhub" ? 60 : int.MaxValue; }
        static int DayCap(string prov) { return prov == "fmp" ? 230 : prov == "twelve" ? 780 : int.MaxValue; }
        static bool Room(string prov)
        {
            if (FreePace && CallsToday(prov) >= DayCap(prov)) return false;
            lock (k) { Queue<DateTime> q; if (!perMin.TryGetValue(prov, out q)) perMin[prov] = q = new Queue<DateTime>(); while (q.Count > 0 && (DateTime.UtcNow - q.Peek()).TotalSeconds >= 60) q.Dequeue(); return q.Count < MinuteCap(prov); }
        }
        static void Spent(string prov) { lock (k) { Queue<DateTime> q; if (!perMin.TryGetValue(prov, out q)) perMin[prov] = q = new Queue<DateTime>(); q.Enqueue(DateTime.UtcNow); } if (prov != "finnhub") Call(prov); }
        // is it worth asking for this symbol now? (PX-ML1) - its market open, or no price yet since it last closed
        static bool Due(string sym)
        {
            DateTime at; lock (k) fetchedAt.TryGetValue(sym, out at);
            if ((DateTime.UtcNow - at).TotalMinutes < EveryMin) return false;
            if (OpenNow(sym, DateTime.UtcNow)) return true;
            return (DateTime.UtcNow - at).TotalHours >= 12;   /* closed: one look for the closing price, then rest until it opens */
        }
        static void FetchList(int qi, List<string> list, Action done)
        {
            if (qBusy || Policy.NoOnline || (DateTime.UtcNow - qTried[qi]).TotalMinutes < EveryMin) return;
            if (!HasQuoteKey()) return;
            var todo = list.Where(Due).ToList(); if (todo.Count == 0) return;
            qBusy = true; qTried[qi] = DateTime.UtcNow; int gen = keyGen;
            new Thread(() =>
            {
                int got = 0, unreached = 0; bool capped = false, limited = false, badKey = false; var badKeys = new HashSet<string>();   /* the services that refused their key this round */
                var dead = new HashSet<string>();   /* PX-ML6: a service that failed this round isn't asked again this round */
                var fails = new Dictionary<string, int>();   /* PX-ML3: failures counted per service, not per round */
                try
                {
                    foreach (var sym in todo)
                    {
                        // 24 Nov (Adeeb: "give 2-3 websites in case 1 doesn't work"): each symbol is asked of the services you have a key
                        // for, in order, skipping one that can't price it, is out of calls (PX-ML4/5: skip and go on - never end the round)
                        // or failed this round; the next one answers. A call is counted only when the service answered.
                        Quote q = null; bool tried = false;
                        foreach (var pv in Providers)
                        {
                            string pk = Sports.Key(pv[0]); if (pk == "" || !Covers(pv[0], sym) || dead.Contains(pv[0])) continue;
                            if (!Room(pv[0])) { capped = true; continue; }
                            tried = true;
                            try { q = Ask(pv[0], pk, sym); Spent(pv[0]); if (q != null) break; }
                            catch (System.Net.WebException we)
                            {
                                var hr = we.Response as System.Net.HttpWebResponse; if (hr != null) Spent(pv[0]);
                                int code = hr == null ? 0 : (int)hr.StatusCode;
                                if (code == 429) { limited = true; dead.Add(pv[0]); }
                                else if (code == 401 || code == 403) { badKeys.Add(pv[0]); badKey = badKeys.Count >= KeyCount(); dead.Add(pv[0]); }   /* 20 Dec: every key refused, not only when there is one */
                                else { int n; fails.TryGetValue(pv[0], out n); fails[pv[0]] = ++n; if (n >= 2 || hr == null) dead.Add(pv[0]); }
                                Program.Log("quotes: " + pv[0] + " " + sym + " " + we.Status + (code > 0 ? " " + code : ""));
                            }
                            catch (Exception ex2)   /* 20 Dec: a redirect elsewhere or an oversized answer tries the next service - it ended the round */
                            {
                                if (!(ex2 is IOException || ex2 is InvalidDataException || ex2 is FormatException)) throw;
                                int n; fails.TryGetValue(pv[0], out n); fails[pv[0]] = ++n; if (n >= 2) dead.Add(pv[0]);
                                Program.Log("quotes: " + pv[0] + " " + sym + " " + ex2.GetType().Name);
                            }
                        }
                        if (!tried) { if (!Providers.Any(pv => Sports.Key(pv[0]) != "" && Covers(pv[0], sym))) continue; unreached++; if (unreached >= 3 && got == 0) break; continue; }
                        lock (k) { fetchedAt[sym] = DateTime.UtcNow; if (fetchedAt.Count > 120) foreach (var old in fetchedAt.Where(z => (DateTime.UtcNow - z.Value).TotalHours > 12).Select(z => z.Key).ToList()) { fetchedAt.Remove(old); Quotes.Remove(old); Hist.Remove(old); } }   /* hunters17 perf L4: symbols nobody fetched for 12 hours go */
                        if (gen != keyGen) break;   /* the key changed while this round ran: its answers are the old key's */
                        if (q == null) { if (qi == 2) lock (k) { NoQuoteDay(); int n; noQuote.TryGetValue(sym, out n); noQuote[sym] = n + 1; } continue; }
                        if (string.IsNullOrEmpty(q.Ccy)) { var ex = Exchanges.FirstOrDefault(e => e.Name == Venue(sym)); q.Ccy = sym.EndsWith("USD", StringComparison.Ordinal) ? "USD" : ex != null ? ex.Ccy : "USD"; }   /* PX-ML7 */
                        if (qi == 2) lock (k) noQuote.Remove(sym);
                        lock (k) { Quote was; bool same = Quotes.TryGetValue(sym, out was) && was.Price.Equals(q.Price) && was.Pct.Equals(q.Pct) && was.Lo.Equals(q.Lo) && was.Hi.Equals(q.Hi); Quotes[sym] = q; if (!same) Ver++;   /* hunters17: an unchanged quote doesn't redraw the Markets page */ List<double> h; if (!Hist.TryGetValue(sym, out h)) Hist[sym] = h = new List<double>(); if (h.Count == 0 || h[h.Count - 1] != q.Price) h.Add(q.Price); if (h.Count > 40) h.RemoveAt(0); } got++;
                    }
                    // one honest note for the round, most important first (never the provider's own text: it can carry the key)
                    string note = badKey ? "The quote service didn't accept the key. Check it on the Prices page."
                        : limited ? "The price service says too many requests (its rate limit) - it tries again in " + EveryMin + " minutes."
                        : capped ? "Today's free calls are used up - the numbers are from earlier today."
                        : got == 0 && dead.Count > 0 ? "Couldn't reach the quote service just now - it tries again in " + EveryMin + " minutes." : "";
                    lock (k) QuoteNote = note;
                }
                catch (Exception e)
                {
                    if (e is OutOfMemoryException) throw;
                    lock (k) QuoteNote = "Couldn't reach the quote service just now - it tries again in " + EveryMin + " minutes.";   /* R2-172 */
                    Program.Log("quotes: " + e.GetType().Name);
                }
                finally { qBusy = false; Done(done); }
            }) { IsBackground = true, Name = "quotes" }.Start();
        }
        // [{"symbol":"^GSPC","name":"S&P 500","price":6812.4,"changePercentage":0.42,...,"timestamp":1763740800}]
        public static Quote ParseFmp(string json, string sym)
        {
            json = json ?? ""; if (json.IndexOf("\"symbol\"", StringComparison.Ordinal) < 0) return null;
            Func<string, double> num = key => { var m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(-?[0-9]+(?:\\.[0-9]+)?(?:[eE][-+]?[0-9]+)?)"); double v; return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
            var s = Regex.Match(json, "\"symbol\"\\s*:\\s*\"([^\"]{1,20})\""); if (!s.Success || s.Groups[1].Value != sym) return null;
            double price = num("price"), pct = num("changePercentage"), ts = num("timestamp");
            if (double.IsNaN(price) || price <= 0 || price > 1e7) return null;
            var q = new Quote { Sym = sym, Price = price, Pct = Math.Abs(pct) < 1000 ? pct : double.NaN, When = !double.IsNaN(ts) && ts > 946684800 && ts < 4102444800 ? new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(ts) : DateTime.UtcNow };
            var ix = IndexList.FirstOrDefault(i => i[0] == sym); var fu = FuturesList.FirstOrDefault(f => f[0] == sym);
            if (ix != null) { q.Name = ix[1]; q.Region = ix[2]; q.Ccy = ix[3]; }
            if (fu != null) { q.Name = fu[1]; q.Unit = fu[2]; q.Ccy = "USD"; }
            if (ix == null && fu == null) { var nm = Regex.Match(json, "\"name\"\\s*:\\s*\"([^\"]{1,60})\""); q.Name = nm.Success ? nm.Groups[1].Value : sym; }   /* a typed symbol: the company's name */
            Range(q, num("dayLow"), num("dayHigh"));
            return q;
        }
    }
}
