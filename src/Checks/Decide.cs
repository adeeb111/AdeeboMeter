// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// The decisions (1.1.8, Adeeb 2 Dec: "What's wrong and the other diagnostics should use everything we have"): after every
// investigation (What's wrong?, slow, site, calls, drops, VPN, this PC, the full checkup - on the page, in the Terminal, from
// the phone or a report) the facts AdeeboMeter already keeps are read - nothing is sent, nothing new is measured - and
// matched against the rules in knowledge/decide.txt:
//   outages this PC saw (Brain/Outages) · the world's outage list from the last Refresh (WorldOutages) · route changes
//   (WorldPath's timeline) · the VPN, the Wi-Fi signal, DNS failures, the router moving, Wi-Fi roams (Monitor, events) ·
//   evenings against the rest of the day (History.Week) · delay under load (Bloat) · PC Care's security look.
// A rule adds what it knows as a row ("inferred"), its next step, and - when it says more than the flow could - leads the
// finding ("Your provider has a reported outage - it's not your PC"). The rules are text so they grow without code.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    static class Decide
    {
        public sealed class Rule { public string Id = "", Finding = "", Next = ""; public string[] Flows = new string[0], When = new string[0]; public int Lv; public bool Lead; }
        static List<Rule> rules; static readonly object k = new object();
        public static List<Rule> Rules()
        {
            lock (k)
            {
                if (rules != null) return rules; var l = new List<Rule>();
                foreach (var line in Knowledge.RawText("decide").Split('\n')) { var r = Parse(line); if (r != null) l.Add(r); }
                return rules = l;
            }
        }
        // id | flows (* = all) | when (facts, comma = and, ! = not) | level 0-3 | lead | finding | next
        public static Rule Parse(string line)
        {
            line = (line ?? "").TrimEnd('\r'); if (line.Trim() == "" || line.StartsWith("#", StringComparison.Ordinal)) return null;
            var f = line.Split('|').Select(s => s.Trim()).ToArray(); int lv;
            if (f.Length < 6 || !int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return null;
            return new Rule { Id = f[0], Flows = f[1].Split(',').Select(s => s.Trim()).Where(s => s != "").ToArray(), When = f[2].Split(',').Select(s => s.Trim()).Where(s => s != "").ToArray(), Lv = Math.Max(0, Math.Min(3, lv)), Lead = f[4] == "lead", Finding = f[5], Next = f.Length > 6 ? f[6] : "" };
        }
        public static bool Matches(Rule r, string flow, Dictionary<string, string> facts)
        {
            if (!r.Flows.Contains("*") && !r.Flows.Contains(flow)) return false;
            foreach (var w in r.When) { bool not = w.StartsWith("!", StringComparison.Ordinal); string n = not ? w.Substring(1) : w, v; if (Find(facts, n, out v) == not) return false; }
            return r.When.Length > 0;
        }
        // a fact by its key. tool[word/word]:lv is a row of that tool, not the tool as a whole: any of the words in the row's name, ~word: in its
        // whole text, -word: not in its name. A rule about memory must not fire on the processor's row of the same tool
        internal static bool Find(Dictionary<string, string> facts, string key, out string v)
        {
            int a = key.IndexOf('['), b = key.LastIndexOf(']'); if (a < 0 || b < a) return facts.TryGetValue(key, out v);
            string head = key.Substring(0, a + 1), tail = key.Substring(b); var words = key.Substring(a + 1, b - a - 1).ToLowerInvariant().Split('/');
            foreach (var kv in facts)
            {
                if (kv.Key.Length < head.Length + tail.Length || !kv.Key.StartsWith(head, StringComparison.Ordinal) || !kv.Key.EndsWith(tail, StringComparison.Ordinal)) continue;
                string name = kv.Key.Substring(head.Length, kv.Key.Length - head.Length - tail.Length), text = (kv.Value ?? "").ToLowerInvariant();
                if (words.Any(w => w.StartsWith("-", StringComparison.Ordinal) && name.Contains(w.Substring(1)))) continue; var want = words.Where(w => !w.StartsWith("-", StringComparison.Ordinal)).ToList();
                if (want.Count == 0 || want.Any(w => w.StartsWith("~", StringComparison.Ordinal) ? text.Contains(w.Substring(1)) : name.Contains(w))) { v = kv.Value; return true; }
            }
            v = null; return false;
        }
        internal static void RowFact(Dictionary<string, string> f, string id, int lv, string name, string val)
        {
            if (lv != 1 && lv != 2) return; name = name ?? ""; string said = name == "Verdict" || name == "Who" ? val : name + (string.IsNullOrEmpty(val) ? "" : ": " + val);
            for (int n = 1; n <= lv; n++) { string k = id + "[" + name.ToLowerInvariant() + "]:" + n; if (!f.ContainsKey(k)) f[k] = said; }
        }
        /* 19 Dec (T119-2): one pass over the text - a value put in (a feed's name with braces in it) is never read again as a {key} */
        public static string Fill(string text, Dictionary<string, string> facts)
        {
            return System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\{([^{}\s]+)\}", m => { string v; if (!Find(facts, m.Groups[1].Value, out v)) return m.Value; int e = m.Index + m.Length; return v != null && v.EndsWith(".", StringComparison.Ordinal) && !v.EndsWith("..", StringComparison.Ordinal) && e < text.Length && text[e] == '.' ? v.Substring(0, v.Length - 1) : v; });   /* 22 Dec: a fact that ends its own sentence gave ".." */
        }

        // ---------- the facts: what's already known, read from what the app keeps (a few files and the live monitor)
        internal static bool OlderThan(DateTime fetched, DateTime outFrom) { return outFrom != DateTime.MinValue && fetched < outFrom; }
        // are this network's evenings (18 to 24) worse than its days (7 to 18)? From the line's own numbers only: its lost or slow minutes, and how
        // long the internet takes. The PC's red minutes counted before (1 Jan 2027). One bad evening isn't "evenings"
        internal static bool EveningsWorse(List<KeyValuePair<DateTime, double[]>> rows, double usualNet)
        {
            Func<KeyValuePair<DateTime, double[]>, int> hour = r => (int)(r.Value[0] / 3600); Func<KeyValuePair<DateTime, double[]>, bool> read = r => r.Value.Length >= 12 && (!double.IsNaN(r.Value[6]) || !double.IsNaN(r.Value[11]));
            var ev = rows.Where(r => read(r) && hour(r) >= 18).ToList(); var day = rows.Where(r => read(r) && hour(r) >= 7 && hour(r) < 18).ToList();
            if (ev.Select(r => r.Key.AddHours(hour(r))).Distinct().Count() < 6 || day.Select(r => r.Key.AddHours(hour(r))).Distinct().Count() < 12) return false;
            Func<List<KeyValuePair<DateTime, double[]>>, double> bad = l => l.Count(r => Passport.LineBad(r.Value, usualNet)) / (double)l.Count, mid = l => { var v = l.Select(r => r.Value[6]).Where(z => !double.IsNaN(z)).ToArray(); return v.Length == 0 ? double.NaN : Ring.Middle(v); };
            var nights = ev.GroupBy(r => r.Key).ToList(); double be = bad(ev), bd = bad(day), me = mid(ev), md = mid(day);
            if (be >= 0.05 && be >= 2 * bd + 0.02 && nights.Count(g => bad(g.ToList()) >= 0.05) >= Math.Max(2, nights.Count / 2)) return true;
            return me >= md * 1.5 && me - md >= 15 && nights.Count >= 2;
        }
        public static Dictionary<string, string> Facts(Monitor m)
        {
            var f = new Dictionary<string, string>(StringComparer.Ordinal); DateTime outFrom = DateTime.MinValue; Func<DateTime, string> hm = t => t.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture);
            Try(() =>
            {
                var today = Outages.Last(m, 1); var week = Outages.Last(m, 7); var now = m.NetQuiet ? week.FirstOrDefault(o => o.Ongoing) : null;   /* review r3: the kept list can be minutes old - "now" only while the internet is quiet now */   /* review r2: an outage that started before midnight is still "now" */
                if (now != null) { f["out_now"] = hm(now.From); outFrom = now.From; }
                if (today.Count > 0) f["out_today"] = today.Count.ToString(CultureInfo.CurrentCulture);
                if (week.Count >= 3) f["out_week_many"] = week.Count.ToString(CultureInfo.CurrentCulture);
            });
            Try(() =>
            {
                // fresh by this PC's own clock at the fetch (the server's time can be off from it)
                var s = WorldOutages.Last(); bool fresh = s != null && Clock.Age(s.Fetched).TotalHours < 6 && s.Fetched <= DateTime.Now.AddMinutes(5);
                if (!fresh || OlderThan(s.Fetched, outFrom)) f["world_stale"] = s == null ? L.T("never fetched") : hm(s.Fetched);   /* 1 Jan 2027: a list from before this outage can't know about it */
                if (fresh)
                {
                    // only an event that overlaps now, or this PC's own outage - not one that ended this morning
                    DateTime to = DateTime.Now, from = outFrom != DateTime.MinValue ? outFrom : to;
                    var p = WorldOutages.MineAt(s.Nets, WorldOutages.MyAsn(m), from, to, s.Fetched); if (p != null) f["provider_reported"] = p.Name + " · " + hm(p.Start);
                    var c = WorldOutages.MineAt(s.Countries, WorldOutages.MyCountrySaved(m), from, to, s.Fetched); if (c != null) f["country_reported"] = c.Name + " · " + hm(c.Start);
                    if (p == null && c == null && (WorldOutages.Mine(s.Odd, WorldOutages.MyCountrySaved(m)) != null || WorldOutages.Mine(s.OddNets, WorldOutages.MyAsn(m)) != null)) f["world_stale"] = L.T("not known");   /* its country or provider was left out of the list: "none is reported" would be made up */
                    if (s.Services.Count > 0) { f["service_reported"] = string.Join(", ", s.Services.Take(4).Select(x => x.Name)); f["service_at"] = hm(s.Fetched); }
                }
            });
            Try(() => { var rc = WorldPath.RecentChanges(48); if (rc.Count > 0) { var last = rc.OrderBy(x => x.Value).Last(); f["route_changed"] = last.Key + " · " + last.Value.ToString(Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture); } });
            Try(() =>
            {
                bool vpn, wifi, dnsBad, gwEver; int sig; string vname; DateTime gAt; lock (m.L) { vpn = m.VpnUp; vname = m.VpnName; wifi = m.AdapterKind == "Wi-Fi"; sig = m.WifiSignal; dnsBad = m.DnsFailedLast; gwEver = m.GwEverReplied; gAt = m.GwAt; }
                // no network at all, or the router that answered is silent now and nothing past it answers: the trouble is at home
                var snap = m.Latest;
                if ((snap != null && snap.Offline) || (m.RouterSilentNow() && m.NetQuiet)) f["link_dead"] = "1";   /* review r3: the sampler's own rule - 3 router misses in a row on a home router, and the internet quiet - never one lost ping */   /* review r2: only a home router - the provider's box going quiet is the provider */
                if (vpn) f["vpn_on"] = vname != "" ? vname : "VPN";
                if (wifi) f["on_wifi"] = "1";
                var now = m.Sit;   /* 22 Dec: a weak signal with quick, complete answers is no finding; DNS failing on a dead line is a result of it */
                if (wifi && sig >= 0 && sig < 50 && (now == null || now.Has(Situation.Kind.WifiWeak) || now.Has(Situation.Kind.LinkSlow) || now.Has(Situation.Kind.LinkLoss) || now.NoNet && now.NoRouter)) f["wifi_weak"] = sig.ToString(CultureInfo.CurrentCulture);
                if (now != null && now.NetFault) f["net_fault"] = "1";
                if (dnsBad && !m.NetProxied && (now == null || !now.NoWayOut)) f["dns_failing"] = "1";
                var gw = m.Events.Recent(200).Where(e => e.Kind == "gw" && Clock.Age(e.T).TotalHours < 24 && IsGwMoved(e.Text)).Select(e => e.Text).FirstOrDefault(); if (gw != null) f["gw_moved"] = gw;   /* newest first; the router's latency notes share the kind */
            });
            Try(() => { int n = RoamCount(Investigate.Roams(m)); if (n >= 6) f["roams_many"] = n.ToString(CultureInfo.CurrentCulture); });
            Try(() =>
            {
                if (!Cfg.History) { f["history_off"] = "1"; return; }
                string key = Brain.NetKey ?? ""; if (key == "" || key == "offline") return; double ug, un; Baseline.Usual(key, out ug, out un); var l = new List<KeyValuePair<DateTime, double[]>>();
                for (int i = 0; i < 7; i++) { var at = DateTime.Today.AddDays(-i); var d = History.Load(at); for (int r = 0; r < d.M.Count; r++) if (IspReport.OnLine(d, r, key)) l.Add(new KeyValuePair<DateTime, double[]>(at, d.M[r])); }
                if (EveningsWorse(l, un)) f["evening_worse"] = "1";
            });
            Try(() => { int nb; double b = Bloat.Extra(out nb); if (!double.IsNaN(b) && b >= 60 && nb >= 3) f["bufferbloat"] = Math.Round(b).ToString(CultureInfo.CurrentCulture); });
            Try(() =>
            {
                var cs = FullView.SecVisualNow; if (cs == null) return;   /* the last security checkup's picture (My PC › Security) */
                if (cs.Patch != null && cs.Patch[0] == "2") f["fixes_missing"] = cs.Patch[2];
                int bad = cs.Risky;   /* at the Home level, whatever the Security page is set to */ if (bad > 0) f["pc_risky"] = bad.ToString(CultureInfo.CurrentCulture);
            });
            // the tools' own kept answers (a day at most): "clock:2" when the clock check last found a problem (2 Dec - every
            // tool someone ran can now tell What's wrong what it saw)
            Try(() => { foreach (var kv in ToolMemory.Facts(2)) if (!f.ContainsKey(kv.Key)) f[kv.Key] = kv.Value; });
            Dx.AddFacts(f, m);   /* 21 Dec (diagnosis): the graphics card, drivers, firmware limit, hardware errors, the uploader, AI models */   /* review: 2 h at most - a clock fixed this morning mustn't lead this afternoon's verdict */
            return f;
        }
        internal static bool IsGwMoved(string text) { return (text ?? "").IndexOf("moved to another device", StringComparison.Ordinal) >= 0; }
        // the Wi-Fi roams tool's rows: only the lines that say the PC changed access point (and the ones a note says it skipped)
        static readonly System.Text.RegularExpressions.Regex RxAp = new System.Text.RegularExpressions.Regex(@"from [0-9A-Fa-f]{2}([:-][0-9A-Fa-f]{2}){5} to [0-9A-Fa-f]{2}([:-][0-9A-Fa-f]{2}){5}\)");
        static readonly System.Text.RegularExpressions.Regex RxMore = new System.Text.RegularExpressions.Regex(@"\(and (\d+) more like it");
        internal static int RoamCount(List<string[]> rows)
        {
            int n = 0;
            foreach (var r in rows ?? new List<string[]>())
            {
                if (r.Length < 3 || (r[0] != "6" && r[0] != "7") || r[1] != "" || !(r[2].IndexOf("access point", StringComparison.OrdinalIgnoreCase) >= 0 || RxAp.IsMatch(r[2]))) continue;   /* "from <bssid> to <bssid>)" stays English in every language */
                n++; var mm = RxMore.Match(r[2]); int more; if (mm.Success && int.TryParse(mm.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out more)) n += more;
            }
            return n;
        }
        static void Try(Action a) { try { a(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("decide: " + e.Message); } }

        // ---------- after an investigation: every matching rule adds what it knows; the strongest "lead" one leads the finding
        public static void Apply(string flow, Monitor m, GuideRun r) { Apply(flow, Facts(m), r); }
        public static void Apply(string flow, Dictionary<string, string> facts, GuideRun r)
        {
            if (r.LinkDead && !facts.ContainsKey("link_dead")) { facts = new Dictionary<string, string>(facts, StringComparer.Ordinal); facts["link_dead"] = "1"; }   /* the flow found the link or router dead: no reported outage leads */
            if (r.NetFault && !facts.ContainsKey("net_fault")) { facts = new Dictionary<string, string>(facts, StringComparer.Ordinal); facts["net_fault"] = "1"; }   /* the flow named the network: no rule leads with "it was this PC" */
            var hits = Rules().Where(x => Matches(x, flow, facts)).OrderByDescending(x => x.Lv == 3 ? -1 : x.Lv).ToList(); if (hits.Count == 0) return;
            var seen = new HashSet<string>(r.ObservedCopy().Select(o => o[2]), StringComparer.Ordinal); int at = 0;
            foreach (var h in hits.Take(6))
            {
                string text = Fill(h.Finding, facts), what = L.T("Also known");
                if (!seen.Add(what + ":" + text)) continue;
                r.Obs("i", h.Lv, what, text);
                if (h.Next != "") { string n = Fill(h.Next, facts); if (r.Next.Contains(n)) { } else if (h.Lv == 3 && r.Lv > 0) r.Next.Add(n); else r.Next.Insert(at++, n); }   /* 19 Dec (H5-13): in the rules' order, strongest first - ahead of the flow's own steps */
            }
            var lead = hits.FirstOrDefault(x => x.Lead && x.Lv >= Math.Max(0, r.Lv == 3 ? 0 : r.Lv));
            string own = r.Finding ?? "", clears = "and it clears."; int cut = own.StartsWith("Your own uploads are filling the line", StringComparison.Ordinal) && facts.ContainsKey("uploader") ? own.IndexOf(clears, StringComparison.Ordinal) : -1; if (cut >= 0) own = own.Substring(cut + clears.Length).Trim();   /* the rule names the uploader: the same thing isn't said twice */
            if (lead != null) r.Conclude(Math.Max(lead.Lv, r.Lv == 3 ? 0 : r.Lv), Fill(lead.Finding, facts) + (own != "" ? " " + own : ""));
        }
    }
}
