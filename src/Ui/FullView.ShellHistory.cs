// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    // ================================================================== the past, as Terminal commands - 21 Dec (Adeeb)
    // history readings | events | day | week | changes | speed | streams | calls - over History's own files (one line a minute and
    // every event, History.cs) and nothing else: no new store, nothing the History page doesn't show. Each takes a time range
    // (--from / --to, or words: last 2h, yesterday, yesterday 21:00, last night, today), prints rows and a summary line (the worst
    // period, the counts, against the usual), and --json gives the same as data. It only reads: look.
    // `history` alone (or with a number) is still the list of commands typed, as in bash.
    sealed partial class FullView
    {
        static readonly HashSet<string> HistSubs = new HashSet<string> { "readings", "events", "day", "week", "changes", "speed", "streams", "calls", "--help" };
        static readonly Dictionary<string, string[]> HistKinds = new Dictionary<string, string[]> {
            { "changes", new[] { "net", "wifi", "route", "dns", "lan", "gw" } }, { "speed", new[] { "speed" } }, { "streams", new[] { "stream" } }, { "calls", new[] { "call" } } };
        /* History's minute columns (Day.M): 1 level, 2 cpu, 3 mem, 4 down, 5 router ms, 6 internet ms, 7 wifi, 8 up, 9 router max, 10 internet max, 11 loss %, 12 link Mb/s, 13 MB down, 14 MB up */

        int HistoryCmd(List<string> a, ShCtx c)
        {
            string sub = a[0]; var rest = a.Skip(1).ToList(); bool json = rest.Remove("--json");
            if (sub == "--help") { HistoryHelp(c); return 0; }
            DateTime from, to; string err;
            if (sub == "day")
            {
                DateTime d = DateTime.Today; string ds = rest.FirstOrDefault(z => !z.StartsWith("-", StringComparison.Ordinal));
                if (ds != null && ds.Length > 10 && Regex.IsMatch(ds, @"^\d{4}-\d{2}-\d{2}")) ds = ds.Substring(0, 10);   /* a time from MindBot's reader: its day */
                if (ds != null && !HistDay(ds, out d)) { Err(c, "history day: say a date as yyyy-mm-dd, today or yesterday"); return 2; }
                from = d; to = d.AddDays(1); return HistReadings(from, to, 3600, json, "day " + d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), c, true);
            }
            if (sub == "week")
            {
                bool cmp = rest.Remove("--compare"); return HistWeek(cmp, json, c);
            }
            if (!HistRange(rest, sub == "readings" ? TimeSpan.FromHours(2) : TimeSpan.FromHours(24), out from, out to, out err)) { Err(c, "history " + sub + ": " + err); return 2; }
            if (sub == "readings")
            {
                int every = from.AddHours(6) >= to ? 300 : from.AddDays(2) >= to ? 3600 : 86400;
                int ix = rest.IndexOf("--every"); if (ix >= 0 && ix + 1 < rest.Count) { var m = Regex.Match(rest[ix + 1], @"^(\d+)(m|h|d)$"); if (m.Success) every = Math.Max(60, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * (m.Groups[2].Value == "m" ? 60 : m.Groups[2].Value == "h" ? 3600 : 86400)); }
                return HistReadings(from, to, every, json, "readings", c, false);
            }
            return HistEvents(sub, from, to, json, c);
        }
        void HistoryHelp(ShCtx c)
        {
            OL(c, "history readings [range] [--every 5m|1h|1d] [--json]   router, internet, loss, speed and the level, per period");
            OL(c, "history events [range] [--json]       what AdeeboMeter noticed: drops, recoveries, verdicts, warnings");
            OL(c, "history changes [range] [--json]      what changed: network, Wi-Fi, route, DNS server, adapters");
            OL(c, "history speed | streams | calls [range] [--json]   speed tests, streams, calls");
            OL(c, "history day [yyyy-mm-dd|yesterday] [--json]   the day hour by hour, and its events");
            OL(c, "history week [--compare] [--json]     the last 7 days (with --compare: against the 7 before)");
            OL(c, "range: --from X --to Y, or words: last 2h, last 3d, today, yesterday, yesterday 21:00, last night, 2026-12-19 18:00", ShDim);
            OL(c, "history alone: the commands you typed", ShDim);
        }

        // ---------------------------------------------------------------- time words
        static bool HistDay(string s, out DateTime d)
        {
            s = s.Trim().ToLowerInvariant(); d = DateTime.Today;
            if (s == "today") return true; if (s == "yesterday") { d = d.AddDays(-1); return true; }
            return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        }
        static bool HistTime(string s, bool end, out DateTime t)
        {
            s = Regex.Replace(s.Trim().ToLowerInvariant(), @"\s+", " "); t = DateTime.Now;
            if (s == "now") return true;
            var m = Regex.Match(s, @"^(today|yesterday|\d{4}-\d{2}-\d{2})(?: (\d{1,2}):(\d{2}))?$");
            if (m.Success) { DateTime d; if (!HistDay(m.Groups[1].Value, out d)) return false; t = m.Groups[2].Success ? d.AddHours(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)).AddMinutes(int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)) : end ? d.AddDays(1) : d; return true; }
            m = Regex.Match(s, @"^(\d{1,2}):(\d{2})$");
            if (m.Success) { t = DateTime.Today.AddHours(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).AddMinutes(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)); if (t > DateTime.Now) t = t.AddDays(-1); return true; }
            m = Regex.Match(s, @"^(?:last )?(\d+) ?(m|min|h|hours?|d|days?)(?: ago)?$");
            if (m.Success) { int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture); string u = m.Groups[2].Value; t = DateTime.Now - (u.StartsWith("m", StringComparison.Ordinal) ? TimeSpan.FromMinutes(n) : u.StartsWith("h", StringComparison.Ordinal) ? TimeSpan.FromHours(n) : TimeSpan.FromDays(n)); return true; }
            return false;
        }
        // --from/--to, or the words left over: "last 2h", "yesterday", "last night", "yesterday 21:00" (from then to now)
        static bool HistRange(List<string> a, TimeSpan dflt, out DateTime from, out DateTime to, out string err)
        {
            to = DateTime.Now; from = to - dflt; err = "";
            var words = new List<string>(); string f = null, t = null;
            for (int i = 0; i < a.Count; i++)
            {
                if ((a[i] == "--from" || a[i] == "--to") && i + 1 < a.Count) { var v = new List<string> { a[++i] }; while (i + 1 < a.Count && Regex.IsMatch(a[i + 1], @"^\d{1,2}:\d{2}$")) v.Add(a[++i]); if (a[i - v.Count] == "--from") f = string.Join(" ", v); else t = string.Join(" ", v); continue; }
                if (a[i] == "--every") { i++; continue; }
                if (!a[i].StartsWith("-", StringComparison.Ordinal)) words.Add(a[i]);
            }
            string w = string.Join(" ", words).Trim().ToLowerInvariant();
            var iso = Regex.Match(w, @"^(\d{4}-\d{2}-\d{2}(?:t\d{2}:\d{2}(?::\d{2})?)?)\.\.(\d{4}-\d{2}-\d{2}(?:t\d{2}:\d{2}(?::\d{2})?)?)?$");   /* MindBot's time reader: 2026-12-19T21:00..2026-12-19T22:00 */
            if (iso.Success)
            {
                string[] fm = { "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd" };
                if (!DateTime.TryParseExact(iso.Groups[1].Value.ToUpperInvariant(), fm, CultureInfo.InvariantCulture, DateTimeStyles.None, out from)) { err = "can't read " + iso.Groups[1].Value; return false; }
                if (iso.Groups[2].Success && iso.Groups[2].Value != "" && !DateTime.TryParseExact(iso.Groups[2].Value.ToUpperInvariant(), fm, CultureInfo.InvariantCulture, DateTimeStyles.None, out to)) { err = "can't read " + iso.Groups[2].Value; return false; }
                if (iso.Groups[2].Value.Length == 10) to = to.AddDays(1);
                w = "";
            }
            if (w == "") { }
            else if (w == "last night") { from = DateTime.Today.AddDays(DateTime.Now.Hour < 12 ? -1 : 0).AddHours(18); to = from.AddHours(12); if (to > DateTime.Now) to = DateTime.Now; }
            else if (w == "today" || w == "yesterday" || Regex.IsMatch(w, @"^\d{4}-\d{2}-\d{2}$")) { DateTime d; HistDay(w, out d); from = d; to = d.AddDays(1); }
            else if (w != "") { if (!HistTime(w, false, out from)) { err = "can't read \"" + w + "\" as a time - try last 2h, yesterday, yesterday 21:00, last night or --from 2026-12-19 18:00"; return false; } }
            if (f != null && !HistTime(f, false, out from)) { err = "can't read --from " + f; return false; }
            if (t != null && !HistTime(t, true, out to)) { err = "can't read --to " + t; return false; }
            if (to > DateTime.Now) to = DateTime.Now;
            if (from >= to) { err = "the range is empty (from " + from.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " to " + to.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ")"; return false; }
            if ((to - from).TotalDays > 62) from = to.AddDays(-62);
            return true;
        }

        // ---------------------------------------------------------------- readings: per period, from the minute lines
        sealed class HBucket { public DateTime At; public int Min, Worst = -1, Bad, Warn; public double Gw, Net, Loss, Down, Up; public int NGw, NNet, NLoss, NDown; public double NetMax = double.NaN; }
        List<HBucket> HistBuckets(DateTime from, DateTime to, int every)
        {
            var b = new SortedDictionary<DateTime, HBucket>();
            for (var day = from.Date; day < to; day = day.AddDays(1))
            {
                var dd = AdeeboMeter.History.Load(day);
                foreach (var r in dd.M)
                {
                    var t = day.AddSeconds(r[0]); if (t < from || t >= to) continue;
                    var k = from.AddSeconds(Math.Floor((t - from).TotalSeconds / every) * every); HBucket h; if (!b.TryGetValue(k, out h)) { h = new HBucket { At = k }; b[k] = h; }
                    h.Min++; int lv = double.IsNaN(r[1]) ? -1 : (int)r[1]; if (lv >= 0 && lv <= 2 && lv > h.Worst) h.Worst = lv; if (lv == 2) h.Bad++; else if (lv == 1) h.Warn++;
                    if (!double.IsNaN(r[5])) { h.Gw += r[5]; h.NGw++; } if (!double.IsNaN(r[6])) { h.Net += r[6]; h.NNet++; } if (!double.IsNaN(r[11])) { h.Loss += r[11]; h.NLoss++; }
                    if (!double.IsNaN(r[4])) { h.Down += r[4]; h.Up += double.IsNaN(r[8]) ? 0 : r[8]; h.NDown++; }
                    if (!double.IsNaN(r[10]) && (double.IsNaN(h.NetMax) || r[10] > h.NetMax)) h.NetMax = r[10];
                }
            }
            return b.Values.ToList();
        }
        static double Avg(double s, int n) { return n > 0 ? Math.Round(s / n, 1) : -1; }
        static string HMs(double v) { return v < 0 ? "-" : v.ToString("0.#", CultureInfo.InvariantCulture) + " ms"; }
        int HistReadings(DateTime from, DateTime to, int every, bool json, string what, ShCtx c, bool withEvents)
        {
            var bs = HistBuckets(from, to, every);
            // the usual: the same hours of the 7 days before, for the internet delay and the bad minutes
            var before = HistBuckets(from.AddDays(-7), from, 86400);
            double usualNet = Avg(before.Sum(x => x.Net), before.Sum(x => x.NNet)), usualBadPct = before.Sum(x => x.Min) > 0 ? Math.Round(100.0 * before.Sum(x => x.Bad) / before.Sum(x => x.Min), 1) : -1;
            int mins = bs.Sum(x => x.Min), bad = bs.Sum(x => x.Bad), warn = bs.Sum(x => x.Warn);
            double net = Avg(bs.Sum(x => x.Net), bs.Sum(x => x.NNet)), gw = Avg(bs.Sum(x => x.Gw), bs.Sum(x => x.NGw)), loss = Avg(bs.Sum(x => x.Loss), bs.Sum(x => x.NLoss));
            var worst = bs.OrderByDescending(x => x.Bad).ThenByDescending(x => x.Warn).ThenByDescending(x => Avg(x.Net, x.NNet)).FirstOrDefault();
            string fmt = every >= 86400 ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm";
            string summary = mins == 0 ? "no readings kept for that time (AdeeboMeter wasn't running, or History is off)" :
                mins + " minutes measured: " + bad + " bad, " + warn + " worth a look · internet " + HMs(net) + " · router " + HMs(gw) + " · loss " + (loss < 0 ? "-" : loss.ToString("0.#", CultureInfo.InvariantCulture) + "%") +
                (worst != null && (worst.Bad > 0 || worst.Warn > 0) ? " · worst: " + worst.At.ToString(fmt, CultureInfo.InvariantCulture) + " (" + worst.Bad + " bad min)" : " · nothing bad") +
                (usualNet >= 0 && net >= 0 ? " · usual internet " + HMs(usualNet) + (net > usualNet * 1.5 + 5 ? " (worse than usual)" : net < usualNet * 0.8 ? " (better than usual)" : " (as usual)") : "") +
                (usualBadPct >= 0 && mins > 0 ? " · bad " + Math.Round(100.0 * bad / mins, 1).ToString(CultureInfo.InvariantCulture) + "% of minutes, usually " + usualBadPct.ToString(CultureInfo.InvariantCulture) + "%" : "");
            List<Timeline.Ev> evs = withEvents ? HistEvs(from, to, null) : null;
            HistNote(what, bad > 0 ? 2 : warn > 0 ? 1 : mins > 0 ? 0 : -1, summary);
            if (json)
            {
                var o = new Dictionary<string, object> { { "what", what }, { "level", bad > 0 ? "bad" : warn > 0 ? "warn" : "ok" }, { "from", from.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "to", to.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "every_s", (double)every }, { "summary", summary },
                    { "minutes", (double)mins }, { "bad_minutes", (double)bad }, { "warn_minutes", (double)warn }, { "internet_ms", net }, { "router_ms", gw }, { "loss_pct", loss }, { "usual_internet_ms", usualNet }, { "usual_bad_pct", usualBadPct },
                    { "worst_period", worst == null ? "" : worst.At.ToString(fmt, CultureInfo.InvariantCulture) },
                    { "rows", bs.Select(x => (object)new Dictionary<string, object> { { "at", x.At.ToString(fmt, CultureInfo.InvariantCulture) }, { "minutes", (double)x.Min }, { "level", (double)x.Worst }, { "bad_minutes", (double)x.Bad }, { "router_ms", Avg(x.Gw, x.NGw) }, { "internet_ms", Avg(x.Net, x.NNet) }, { "internet_max_ms", double.IsNaN(x.NetMax) ? -1 : x.NetMax }, { "loss_pct", Avg(x.Loss, x.NLoss) }, { "down_kbps", Avg(x.Down, x.NDown) }, { "up_kbps", Avg(x.Up, x.NDown) } }).ToList() },
                    { "levels", "0 fine, 1 worth a look, 2 problem, -1 not measured" } };
                if (evs != null) o["events"] = EvRows(evs);
                OL(c, AdeeboMeter.Json.Write(o)); return bad > 0 ? 1 : 0;
            }
            OL(c, what + ": " + from.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " to " + to.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), ShBlue);
            OL(c, "at".PadRight(17) + "min  lv  bad  router   internet  max      loss", ShDim);
            foreach (var x in bs) OL(c, x.At.ToString(fmt, CultureInfo.InvariantCulture).PadRight(17) + x.Min.ToString(CultureInfo.InvariantCulture).PadLeft(3) + "  " + (x.Worst < 0 ? "-" : x.Worst.ToString(CultureInfo.InvariantCulture)).PadLeft(2) + "  " + x.Bad.ToString(CultureInfo.InvariantCulture).PadLeft(3) + "  " + HMs(Avg(x.Gw, x.NGw)).PadRight(9) + HMs(Avg(x.Net, x.NNet)).PadRight(10) + HMs(double.IsNaN(x.NetMax) ? -1 : x.NetMax).PadRight(9) + (x.NLoss > 0 ? Avg(x.Loss, x.NLoss).ToString("0.#", CultureInfo.InvariantCulture) + "%" : "-"), x.Worst == 2 ? ShRed : x.Worst == 1 ? ShAmber : ShFg);
            if (evs != null) { OL(c, evs.Count + " events", ShBlue); foreach (var e in evs.Take(80)) OL(c, "  " + e.T.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "  " + LvWord(e.Lv).PadRight(6) + (e.Kind ?? "").PadRight(8) + (e.Text ?? "")); }
            OL(c, summary, bad > 0 ? ShAmber : ShGreen);
            return bad > 0 ? 1 : 0;
        }
        void HistNote(string what, int lv, string summary)
        {
            var ag = tAgent; if (ag == null) return;
            lock (ag.Tools) if (ag.Tools.Count < 50) ag.Tools.Add(new Dictionary<string, object> { { "tool", what }, { "verdict", lv == 2 ? "problem" : lv == 1 ? "worth a look" : lv == 0 ? "fine" : "not measured" }, { "headline", summary } });
        }
        static string LvWord(int lv) { return lv == 2 ? "bad" : lv == 1 ? "look" : lv == 0 ? "ok" : "info"; }

        // ---------------------------------------------------------------- events, and the kinds of them
        List<Timeline.Ev> HistEvs(DateTime from, DateTime to, string[] kinds)
        {
            var all = new List<Timeline.Ev>();
            for (var day = from.Date; day < to; day = day.AddDays(1)) { var k = AdeeboMeter.History.EventsOf(day); if (k != null) all.AddRange(k.Where(e => e.T >= from && e.T < to)); }
            if (to >= DateTime.Now.AddMinutes(-5)) all.AddRange(M.Events.Recent(300).Where(e => e.T >= from && e.T < to));
            return all.Where(e => kinds == null || kinds.Contains(e.Kind ?? "")).GroupBy(e => e.T.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "|" + (e.Text ?? "")).Select(g => g.First()).OrderBy(e => e.T).ToList();
        }
        static List<object> EvRows(List<Timeline.Ev> evs) { return evs.Skip(Math.Max(0, evs.Count - 500)).Select(e => (object)new Dictionary<string, object> { { "time", e.T.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }, { "level", (double)e.Lv }, { "kind", e.Kind ?? "" }, { "what", e.Text ?? "" } }).ToList(); }
        int HistEvents(string sub, DateTime from, DateTime to, bool json, ShCtx c)
        {
            string[] kinds; HistKinds.TryGetValue(sub, out kinds);
            var evs = HistEvs(from, to, kinds);
            int bad = evs.Count(e => e.Lv == 2), warn = evs.Count(e => e.Lv == 1);
            var busiest = evs.Where(e => e.Lv == 2 || e.Lv == 1).GroupBy(e => new DateTime(e.T.Year, e.T.Month, e.T.Day, e.T.Hour, 0, 0)).OrderByDescending(g => g.Count(e => e.Lv == 2)).ThenByDescending(g => g.Count()).FirstOrDefault();
            var byKind = evs.GroupBy(e => e.Kind ?? "").OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count()).ToList();
            string summary = evs.Count + " " + (sub == "events" ? "events" : sub) + ": " + bad + " bad, " + warn + " worth a look" + (byKind.Count > 0 ? " · " + string.Join(", ", byKind.Take(6)) : "") + (busiest != null ? " · worst hour " + busiest.Key.ToString("yyyy-MM-dd HH:00", CultureInfo.InvariantCulture) + " (" + busiest.Count() + ")" : "");
            HistNote("history " + sub, bad > 0 ? 2 : warn > 0 ? 1 : 0, summary);
            if (json) { OL(c, AdeeboMeter.Json.Write(new Dictionary<string, object> { { "what", sub }, { "level", bad > 0 ? "bad" : warn > 0 ? "warn" : "ok" }, { "from", from.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "to", to.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) }, { "summary", summary }, { "count", (double)evs.Count }, { "bad", (double)bad }, { "warn", (double)warn }, { "truncated", evs.Count > 500 }, { "events", EvRows(evs) }, { "levels", "0 fine, 1 worth a look, 2 problem, 3 information" } })); return bad > 0 ? 1 : 0; }
            foreach (var e in evs.Skip(Math.Max(0, evs.Count - 200))) OL(c, e.T.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + LvWord(e.Lv).PadRight(6) + (e.Kind ?? "").PadRight(8) + (e.Text ?? ""), e.Lv == 2 ? ShRed : e.Lv == 1 ? ShAmber : ShFg);
            if (evs.Count > 200) OL(c, "... the newest 200 of " + evs.Count + " (--json gives 500, or narrow the range)", ShDim);
            OL(c, summary, bad > 0 ? ShAmber : ShGreen);
            return bad > 0 ? 1 : 0;
        }

        // ---------------------------------------------------------------- the week (and the one before)
        int HistWeek(bool compare, bool json, ShCtx c)
        {
            var now = HistBuckets(DateTime.Today.AddDays(-6), DateTime.Now, 86400);
            var prev = compare ? HistBuckets(DateTime.Today.AddDays(-13), DateTime.Today.AddDays(-6), 86400) : new List<HBucket>();
            Func<List<HBucket>, Dictionary<string, object>> sum = l => new Dictionary<string, object> { { "minutes", (double)l.Sum(x => x.Min) }, { "bad_minutes", (double)l.Sum(x => x.Bad) }, { "warn_minutes", (double)l.Sum(x => x.Warn) }, { "internet_ms", Avg(l.Sum(x => x.Net), l.Sum(x => x.NNet)) }, { "router_ms", Avg(l.Sum(x => x.Gw), l.Sum(x => x.NGw)) }, { "loss_pct", Avg(l.Sum(x => x.Loss), l.Sum(x => x.NLoss)) } };
            int outs = AdeeboMeter.Outages.Last(M, 7).Count, outsPrev = compare ? AdeeboMeter.Outages.Last(M, 14).Count - outs : 0;
            var a = sum(now); var b = sum(prev); a["outages"] = (double)outs; b["outages"] = (double)outsPrev;
            var worstDay = now.OrderByDescending(x => x.Bad).ThenByDescending(x => Avg(x.Net, x.NNet)).FirstOrDefault();
            string summary = "this week: " + a["bad_minutes"] + " bad minutes, " + outs + " outage" + (outs == 1 ? "" : "s") + ", internet " + HMs((double)a["internet_ms"]) + (worstDay != null && worstDay.Bad > 0 ? ", worst day " + worstDay.At.ToString("ddd yyyy-MM-dd", CultureInfo.InvariantCulture) : "") +
                (compare ? " · the week before: " + b["bad_minutes"] + " bad minutes, " + outsPrev + " outage" + (outsPrev == 1 ? "" : "s") + ", internet " + HMs((double)b["internet_ms"]) + " · " + ((double)a["bad_minutes"] > (double)b["bad_minutes"] * 1.2 + 5 ? "worse" : (double)a["bad_minutes"] < (double)b["bad_minutes"] * 0.8 - 5 ? "better" : "about the same") : "");
            if (json)
            {
                var o = new Dictionary<string, object> { { "summary", summary }, { "this_week", a }, { "days", now.Select(x => (object)new Dictionary<string, object> { { "day", x.At.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }, { "minutes", (double)x.Min }, { "level", (double)x.Worst }, { "bad_minutes", (double)x.Bad }, { "internet_ms", Avg(x.Net, x.NNet) }, { "router_ms", Avg(x.Gw, x.NGw) }, { "loss_pct", Avg(x.Loss, x.NLoss) } }).ToList() } };
                if (compare) o["week_before"] = b;
                OL(c, AdeeboMeter.Json.Write(o)); return 0;
            }
            OL(c, "day".PadRight(16) + "min   bad  router   internet  loss", ShDim);
            foreach (var x in now) OL(c, x.At.ToString("ddd yyyy-MM-dd", CultureInfo.InvariantCulture).PadRight(16) + x.Min.ToString(CultureInfo.InvariantCulture).PadLeft(4) + "  " + x.Bad.ToString(CultureInfo.InvariantCulture).PadLeft(4) + "  " + HMs(Avg(x.Gw, x.NGw)).PadRight(9) + HMs(Avg(x.Net, x.NNet)).PadRight(10) + (x.NLoss > 0 ? Avg(x.Loss, x.NLoss).ToString("0.#", CultureInfo.InvariantCulture) + "%" : "-"), x.Worst == 2 ? ShRed : x.Worst == 1 ? ShAmber : ShFg);
            OL(c, summary, ShGreen);
            return 0;
        }
    }
}
