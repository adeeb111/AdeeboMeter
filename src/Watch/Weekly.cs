// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace AdeeboMeter
{
    // ================================================================== your week, across everything you do online
    // One engine judges every group (streams, the broker, games, the internet itself), so one report can add them up:
    // "most of this week's trouble was your Wi-Fi". Built from records already kept - nothing new is measured or sent.
    static class Weekly
    {
        public sealed class Part { public string Id, Title, Line; public int Lv; public Dictionary<string, int> Blame = NewTally(); }
        public sealed class Report { public List<Part> Parts = new List<Part>(); public Dictionary<string, int> Blame = NewTally(); public string Head = ""; public int Lv; public DateTime From, To; }
        public sealed class Evidence { public DateTime T; public string What, Text; }
        static readonly string[] Order = { "pc", "wifi", "home", "provider", "far", "unsure" };
        static Dictionary<string, int> NewTally() { var d = new Dictionary<string, int>(StringComparer.Ordinal); foreach (var o in Order) d[o] = 0; return d; }

        static Report cache; static DateTime cacheAt = DateTime.MinValue; static int busy; static readonly object k = new object();
        // the last 7 days: the reading happens on a worker thread (a week of game files can take a moment), never in a paint;
        // the screen gets the last result straight away and "ready" when a fresher one is in. Refreshed every 10 minutes.
        public static Report Last7(Monitor m, Action ready)
        {
            Report c; lock (k) c = cache;
            DateTime at; lock (k) at = cacheAt;
            // bug-hunt L-70: one atomic step takes the job; L-71: a failed refresh tries again in a minute, not ten
            if ((DateTime.UtcNow - at).TotalMinutes >= 10 && Interlocked.CompareExchange(ref busy, 1, 0) == 0)
            {
                lock (k) cacheAt = DateTime.UtcNow;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        var to = DateTime.Now; var from = DateTime.Today.AddDays(-6);
                        var all = WatchKit.RecentNow(null);
                        var streams = all.Where(s => s.Mode == "stream" && s.Start >= from).ToList();
                        var trades = all.Where(s => s.Mode == "trade" && s.Start >= from).ToList();
                        var games = new List<GameHistory.Row>();
                        if (Cfg.History && Games.Monitored().Count > 0) for (int i = 0; i < 7; i++) games.AddRange(GameHistory.Read(DateTime.Today.AddDays(-i), null));
                        var outs = m != null ? Outages.Last(m, 7).Where(o => o.From >= from).ToList() : new List<Outages.O>();
                        var r = Build(streams, trades, games, outs, from, to, PastOf());
                        lock (k) cache = r;
                        if (ready != null) ready();
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("weekly: " + e.Message); lock (k) cacheAt = DateTime.UtcNow.AddMinutes(-9); }
                    finally { Interlocked.Exchange(ref busy, 0); }
                });
            }
            return c;
        }
        public static void Drop() { lock (k) { cache = null; cacheAt = DateTime.MinValue; } }

        // five dips in an evening is a bad evening; five in forty hours isn't a bad week. Half an hour of trouble in all is
        internal static int DipLv(int dips, double badMin, double hours) { return dips == 0 ? 0 : dips >= 5 && dips >= hours || badMin >= 30 ? 2 : 1; }
        // whose a rough game minute was. past: what the internet check said that minute (1 bad, 0 fine, -1 not known) - a quick
        // router alone doesn't put it on the provider: the game's own server is past the router too
        internal static string GameBlame(double gw, int past) { return double.IsNaN(gw) ? "unsure" : gw > 80 ? "home" : past == 1 ? "provider" : past == 0 ? "far" : "unsure"; }
        // the internet check's own minutes, from the history (each day read once, only when asked for)
        static Func<DateTime, int> PastOf() { var days = new Dictionary<DateTime, List<double[]>>(); return t => { List<double[]> m; if (!days.TryGetValue(t.Date, out m)) days[t.Date] = m = History.Load(t.Date).M; return PastAt(m, t.TimeOfDay.TotalSeconds); }; }
        // rows as History keeps them (0: second of the day, 6: internet ms, 10: its worst, 11: loss %)
        internal static int PastAt(List<double[]> m, double sec)
        {
            double usual = Ring.Middle(m.Select(x => x[6]).Where(v => !double.IsNaN(v)).ToArray()), limit = Math.Max(100, double.IsNaN(usual) ? 0 : usual * 2 + 20); int r = -1;
            foreach (var x in m) { if (Math.Abs(x[0] - sec) > 75) continue; if (x[11] > 0 || x[10] > limit || x[6] > limit) return 1; if (!double.IsNaN(x[6])) r = 0; }
            return r;
        }
        public static Report Build(List<WatchKit.Session> streams, List<WatchKit.Session> trades, List<GameHistory.Row> games, List<Outages.O> outs, DateTime from, DateTime to, Func<DateTime, int> past = null)
        {
            var r = new Report { From = from, To = to };
            // the internet itself
            if (outs.Count > 0)
            {
                var seen = outs.Where(o => !o.EndUnseen).ToList(); double mins = seen.Sum(o => o.Len.TotalMinutes);
                var p = new Part { Id = "net", Title = "Internet", Lv = mins >= 30 || outs.Count >= 5 ? 2 : 1 };
                /* 19 Dec (T23-5): in the app's language - fixed words through L.T, numbers through formats */
                p.Line = string.Format(L.T(outs.Count == 1 ? "{0} outage" : "{0} outages"), outs.Count) + (seen.Count > 0 ? ", " + string.Format(L.T("{0} in all"), Mins(mins)) : "") + (seen.Count > 0 ? " · " + string.Format(L.T("longest {0} ({1})"), Mins(seen.Max(o => o.Len.TotalMinutes)), seen.OrderByDescending(o => o.Len).First().From.ToString(AdeeboMeter.Draw.Loc("ddd HH:mm"), CultureInfo.CurrentCulture)) : "");
                r.Parts.Add(p);
            }
            // streams and the broker: their dips already carry whose fault
            Action<string, string, List<WatchKit.Session>, string> sessions = (id, title, ss, unit) =>
            {
                if (ss.Count == 0) return;
                var p = new Part { Id = id, Title = title }; int dips = 0;
                foreach (var s in ss) foreach (var d in s.Dips) { int c; string bk = p.Blame.ContainsKey(d.Blame ?? "") ? d.Blame : "unsure"; p.Blame.TryGetValue(bk, out c); p.Blame[bk] = c + 1; dips++; }   /* 19 Dec (T12-18): a blame outside the tally counts as unsure, never dropped */
                double hrs = ss.Sum(s => s.Length.TotalHours);
                bool heard = ss.Any(s => s.Line.Any(x => x.Length > 2 && x[2] >= 0));   /* T12-18: no readings at all is not a smooth week */
                p.Lv = dips == 0 ? (heard ? 0 : 3) : DipLv(dips, ss.Sum(s => s.Dips.Sum(d => (double)d.Secs)) / 60, hrs);
                p.Line = string.Format(L.T("{0} " + unit + (ss.Count == 1 ? "" : "s")), ss.Count) + ", " + Hours(hrs) + " · " + (dips == 0 ? (heard ? L.T("no dips") : L.T("not measured - the server never answered")) : string.Format(L.T(dips == 1 ? "{0} dip:" : "{0} dips:"), dips) + " " + TallyText(p.Blame, id == "trade" ? Trading.FarName : Streams.FarName));
                r.Parts.Add(p);
            };
            sessions("stream", "Streaming", streams, "stream");
            sessions("trade", "Trading", trades, "trading day");
            // games: a rough minute is loss of 2% or more, or a 95th-percentile ping over 150 ms; the router's ping that minute
            // says whether home was to blame (over 80 ms); past the router, the internet check of that minute tells the line from the game
            if (games.Count > 0)
            {
                var p = new Part { Id = "game", Title = "Gaming" };
                var played = Played(games); var bad = new HashSet<GameHistory.Row>(Rough(played));
                var minutes = played.GroupBy(g => g.T).Where(mm => mm.Any(g => !double.IsNaN(g.Loss) || !double.IsNaN(g.P95))).ToList(); int rough = 0;   /* T12-18: only minutes that measured something are watched */
                foreach (var mm in minutes)
                {
                    if (!mm.Any(bad.Contains)) continue;
                    rough++; double gw = mm.Select(g => g.Gw).Where(v => !double.IsNaN(v)).DefaultIfEmpty(double.NaN).Max();
                    p.Blame[GameBlame(gw, past == null ? -1 : past(mm.Key))]++;
                }
                double hrs = minutes.Count / 60.0; string names = string.Join(", ", games.Select(g => g.Game).Distinct().Take(3).Select(GameName));
                p.Lv = minutes.Count == 0 ? 3 : rough == 0 ? 0 : rough >= 15 ? 2 : 1;
                p.Line = names + " · " + string.Format(L.T("{0} watched"), Hours(hrs)) + " · " + (minutes.Count == 0 ? L.T("not measured") : rough == 0 ? L.T("no rough minutes") : string.Format(L.T(rough == 1 ? "{0} rough minute:" : "{0} rough minutes:"), rough) + " " + TallyText(p.Blame, "the game's server"));
                r.Parts.Add(p);
            }
            foreach (var p in r.Parts) foreach (var o in Order) r.Blame[o] += p.Blame[o];
            r.Lv = r.Parts.Count == 0 ? 0 : r.Parts.Where(p => p.Lv <= 2).Select(p => p.Lv).DefaultIfEmpty(3).Max();
            int total = r.Blame.Values.Sum(); var top = r.Blame.OrderByDescending(kv => kv.Value).First();
            if (r.Parts.Count == 0) r.Head = "";
            else if (r.Parts.All(p => p.Lv == 3)) r.Head = L.T("Not enough was measured this week to tell.");
            else if (total == 0) r.Head = L.T(r.Parts.Any(p => p.Lv == 3) ? "No problem was seen, but some of it wasn't measured." : r.Parts.All(p => p.Id == "net") ? "Only the outages below were seen; nothing else was watched." : r.Parts.Any(p => p.Id == "net") ? "Apart from the outages below, everything you did ran smooth." : "A smooth week: no problem was seen in anything watched.");
            else r.Head = string.Format(L.T(top.Value * 2 > total ? "Most of this week's trouble: {0} ({1} of {2})" : "This week's trouble, biggest share: {0} ({1} of {2})"), BlameWord(top.Key, "the services' own servers"), top.Value, total);
            return r;
        }
        // 21 Dec: the history also holds a slow survey of every region of a game, all over the world. A week is judged on the
        // server really played on (30 probes or more in a minute), else on the game's nearest one - never on a far region nobody uses.
        internal static List<GameHistory.Row> Played(List<GameHistory.Row> rows)
        {
            var l = new List<GameHistory.Row>();
            foreach (var g in rows.GroupBy(x => x.Game))
            {
                var used = new HashSet<string>(g.Where(x => x.Samples >= 30 && !double.IsNaN(x.Avg)).Select(x => x.Server));
                if (used.Count > 0) { l.AddRange(g.Where(x => used.Contains(x.Server))); continue; }
                var near = g.GroupBy(x => x.Server).Select(s => new { S = s, Ms = Ring.Middle(s.Where(x => !double.IsNaN(x.Avg)).Select(x => x.Avg).ToArray()) }).Where(x => !double.IsNaN(x.Ms)).OrderBy(x => x.Ms).FirstOrDefault();
                if (near != null) l.AddRange(near.S);
            }
            return l;
        }
        // rough: a 95th-percentile ping over 150 ms and well over that server's own usual, or 2% loss or more that is not one
        // single lost probe (a slow pace sends as little as one a minute: two lost, in this minute or the ones beside it, count)
        internal static List<GameHistory.Row> Rough(List<GameHistory.Row> rows)
        {
            var l = new List<GameHistory.Row>(); Func<GameHistory.Row, double> lost = x => double.IsNaN(x.Loss) ? 0 : x.Loss * x.Samples / 100;
            foreach (var s in rows.GroupBy(x => x.Game + "|" + x.Server))
            {
                var o = s.OrderBy(x => x.T).ToList(); double usual = Ring.Middle(o.Where(x => !double.IsNaN(x.Avg)).Select(x => x.Avg).ToArray());
                double limit = Math.Max(150, double.IsNaN(usual) ? 0 : usual + 100);
                for (int i = 0; i < o.Count; i++)
                {
                    double n = lost(o[i]); if (n > 0 && i > 0 && (o[i].T - o[i - 1].T).TotalMinutes <= 5) n += lost(o[i - 1]); if (n > 0 && i + 1 < o.Count && (o[i + 1].T - o[i].T).TotalMinutes <= 5) n += lost(o[i + 1]);
                    if (o[i].P95 > limit || (o[i].Loss >= 2 && n >= 1.5)) l.Add(o[i]);
                }
            }
            return l;
        }
        public static string TopBlame(Report r) { int total = r.Blame.Values.Sum(); return total == 0 ? null : r.Blame.OrderByDescending(kv => kv.Value).First().Key; }
        // "Your Wi-Fi" -> "your Wi-Fi" (only the first letter: Wi-Fi and PC keep their capitals)
        static string Low(string s) { return string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s.Substring(1); }
        static string GameName(string id) { var g = Games.All.FirstOrDefault(x => x.Id == id); return g != null ? g.Name : id; }
        static string TallyText(Dictionary<string, int> t, string farName) { return string.Join(", ", t.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Select(kv => kv.Value + " " + BlameWord(kv.Key, farName))); }
        // whose fault, in the app's language (English keeps "your Wi-Fi" in lower case, mid-sentence)
        static string BlameWord(string key, string farName) { string n = WatchKit.BlameName(key, farName); return L.Code == "en" ? Low(n) : L.T(n); }
        static string Mins(double m) { return m < 1 ? L.T("under a minute") : m < 60 ? string.Format(L.T("{0} min"), ((int)Math.Round(m)).ToString(CultureInfo.CurrentCulture)) : string.Format(L.T("{0} h {1} min"), ((int)(m / 60)).ToString(CultureInfo.CurrentCulture), ((int)m % 60).ToString(CultureInfo.CurrentCulture)); }
        static string Hours(double h) { return h < 1 ? string.Format(L.T("{0} min"), Math.Max(1, (int)Math.Round(h * 60)).ToString(CultureInfo.CurrentCulture)) : string.Format(L.T("{0} h"), h.ToString(h < 10 ? "0.#" : "0", CultureInfo.CurrentCulture)); }

        public static string Text(Report r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("My week online, " + r.From.ToString("ddd d MMM", CultureInfo.InvariantCulture) + " - " + r.To.ToString("ddd d MMM", CultureInfo.InvariantCulture) + " (measured by AdeeboMeter on my PC)");
            if (r.Head != "") sb.AppendLine(r.Head);
            foreach (var p in r.Parts) sb.AppendLine("- " + p.Title + ": " + p.Line);
            return sb.ToString();
        }

        // ---------- for the provider: every slow moment the records put past the router, dated, with its evidence
        public static List<Evidence> ProviderMoments(int days)
        {
            var from = DateTime.Today.AddDays(-(days - 1)); var l = new List<Evidence>();
            foreach (var s in WatchKit.RecentNow(null).Where(z => z.Start >= from))
                foreach (var d in s.Dips.Where(z => z.Blame == "provider"))
                    l.Add(new Evidence { T = d.T, What = (s.Mode == "trade" ? "Trading (" + s.Far + ")" : "Streaming " + s.What), Text = d.Secs + " s · " + d.Evidence });
            // games: rough minutes (loss 2% or more, or a 95th-percentile ping over 150 ms) with the router fine and the internet check bad in the same minute, by game and hour
            if (Cfg.History && Games.Monitored().Count > 0)
            {
                var past = PastOf(); var rows = new List<GameHistory.Row>(); for (int i = 0; i < days; i++) rows.AddRange(GameHistory.Read(DateTime.Today.AddDays(-i), null));
                foreach (var grp in Rough(Played(rows)).Where(g => GameBlame(g.Gw, past(g.T)) == "provider").GroupBy(g => g.Game + "|" + g.T.ToString("yyyyMMddHH", CultureInfo.InvariantCulture)))
                {
                    var f = grp.OrderBy(g => g.T).First(); int n = grp.Select(g => g.T).Distinct().Count();
                    l.Add(new Evidence { T = f.T, What = "Gaming " + GameName(f.Game), Text = n + (n == 1 ? " rough minute" : " rough minutes") + " on " + f.Server + " · worst " + grp.Max(g => double.IsNaN(g.P95) ? 0 : g.P95).ToString("0", CultureInfo.InvariantCulture) + " ms, loss up to " + grp.Max(g => double.IsNaN(g.Loss) ? 0 : g.Loss).ToString("0.#", CultureInfo.InvariantCulture) + "% · router " + grp.Max(g => g.Gw).ToString("0", CultureInfo.InvariantCulture) + " ms, the internet check was slow or lost replies too" });
                }
            }
            return l.OrderByDescending(e => e.T).ToList();
        }
    }
}
