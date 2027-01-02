// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Ask's gate (22 Dec 2026, an outside tester's 80 questions: "Wi-Fi on Friday" was answered with today, "how hot" with the load,
// "why did it restart at 3" with a story about a restart that never was). What a sentence fixes - when, which program, which
// measure - is read first, and an answer has to be about exactly that: the kept minutes of that time, that program's own numbers,
// Windows' own log of restarts. What can't be done is said, with the nearest thing that can. The record comes first: a time
// AdeeboMeter didn't watch is "not recorded", never "no problems".
// The minutes are History's (the Replay page's), the outages the Outages list's, the programs AppHistory's: the pages' own figures.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static partial class AskDo
    {
        // ---------------------------------------------------------------- when
        static bool DateOf(string d, DateTime now, out DateTime x)
        {
            x = DateTime.MinValue; var m = Regex.Match(d, Mon, Ic); if (!m.Success) return false;
            int mo = Array.IndexOf(new[] { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" }, m.Value.Substring(0, 3).ToLowerInvariant()) + 1;
            var ym = Regex.Match(d, @"\b\d{4}\b"); var dm = Regex.Match(d, @"(?<!\d)\d{1,2}(?!\d)"); if (mo < 1 || !dm.Success) return false;
            int y = ym.Success ? int.Parse(ym.Value, CultureInfo.InvariantCulture) : now.Year, dd = int.Parse(dm.Value, CultureInfo.InvariantCulture);
            if (y < 2000 || y > 2100 || dd < 1 || dd > DateTime.DaysInMonth(y, mo)) return false;
            x = new DateTime(y, mo, dd); if (!ym.Success && x > now.Date) { if (mo == 2 && dd == 29) return false; x = x.AddYears(-1); } return true;
        }
        // the words of a sentence that say when, as they stand
        static string TimeWords(string t) { return string.Join(" ", Regex.Matches(t, DayRe + "|" + ClockRe + "|" + BetweenRe + @"|\bin the (?:morning|afternoon|evening)\b", Ic).Cast<Match>().Select(m => m.Value.Trim())); }
        const string BetweenRe = @"\b(?:between|from) (\d{1,2})(?::(\d\d))? ?(am|pm)? (?:and|to|until|till) (\d{1,2})(?::(\d\d))? ?(am|pm)?\b";
        static string Clk(DateTime d) { return d.ToString("H:mm", CultureInfo.InvariantCulture); }
        static string DayName(DateTime d) { return d.ToString(d.Year == DateTime.Today.Year ? "ddd d MMM" : "ddd d MMM yyyy", CultureInfo.InvariantCulture); }
        // the part of the day, the clock, "between 2 and 4": From and To are the time asked about
        static void Times(string t, string d, When w, DateTime now)
        {
            if (w.Given && w.From == DateTime.MinValue && w.At == DateTime.MinValue)
            {
                if (w.Arg == "last_night") { w.From = now.Date.AddHours(-6); w.To = now.Date.AddHours(6); }
                else if (w.Day != DateTime.MinValue) { w.From = w.Day; w.To = w.Day.AddHours(w.Hours == 48 ? 48 : 24); }
                else if (w.Arg == "today") { w.From = now.Date; w.To = now; }
                else { w.From = now.Date.AddDays(1 - w.Days); w.To = now; w.Span = true; }
            }
            var pm0 = Regex.Match(d + " | " + t, @"(?:day|ago|\d(?:st|nd|rd|th)?|this|in the|at)(?:'?s)? (morning|afternoon|evening|night)\b|\b(tonight)\b", Ic); string part = pm0.Success ? pm0.Groups[1].Value.ToLowerInvariant() : ""; if (w.Arg == "last_night" || pm0.Groups[2].Success) part = "night";
            if (part != "" && w.Day != DateTime.MinValue && w.Hours != 48 && !(w.Arg == "today" && d == "this morning"))
            {
                int h0 = part == "morning" ? 6 : part == "afternoon" ? 12 : 18, h1 = part == "morning" ? 12 : part == "afternoon" ? 18 : part == "evening" ? 24 : 30;
                w.From = w.Day.AddHours(h0); w.To = w.Day.AddHours(h1); w.Hours = h1 - h0; w.Arg = w.From.AddHours((h1 - h0) / 2.0).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                int comma = w.Say.IndexOf("), ", StringComparison.Ordinal); if (comma > 0) w.Say = w.Say.Substring(0, comma + 1);
                w.Say += part == "morning" ? ", 6:00 to noon" : part == "afternoon" ? ", noon to 18:00" : part == "evening" ? ", 18:00 to midnight" : ", 18:00 to 6:00 the next morning";
            }
            var bt = Regex.Match(t, BetweenRe, Ic); Func<Match, int, int> G = (mm, i) => mm.Groups[i].Success ? int.Parse(mm.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
            Func<int, string, int> h24 = (h, ap) => ap == "pm" && h < 12 ? h + 12 : ap == "am" && h == 12 ? 0 : ap == "" && h < 12 && (part == "afternoon" || part == "evening" || part == "night" && h >= 6) ? h + 12 : h;
            if (bt.Success && w.Hours != 48)
            {
                string a2 = bt.Groups[6].Value.ToLowerInvariant(), a1 = bt.Groups[3].Success ? bt.Groups[3].Value.ToLowerInvariant() : a2; int f = h24(G(bt, 1), a1), u = h24(G(bt, 4), a2);
                if (f < 24 && u <= 24 && G(bt, 2) < 60 && G(bt, 5) < 60)
                {
                    var b = w.Day != DateTime.MinValue ? w.Day : w.Arg == "last_night" && f >= 12 ? now.Date.AddDays(-1) : now.Date; var from = b.AddHours(f).AddMinutes(G(bt, 2)); var to = b.AddHours(u).AddMinutes(G(bt, 5)); if (to <= from) to = to.AddDays(1);
                    if (from > now && w.Day == DateTime.MinValue) { from = from.AddDays(-1); to = to.AddDays(-1); }
                    w.Given = true; w.Span = false; w.From = from; w.To = to; w.Hours = (to - from).TotalHours; w.Arg = from.AddHours(w.Hours / 2).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); w.Say = DayName(from) + ", " + Clk(from) + " to " + Clk(to); w.Period = "";
                    w.Ahead = from > now; return;
                }
            }
            var c = Regex.Match(t, ClockRe, Ic);
            if (c.Success && w.Hours != 48)
            {
                bool word = c.Groups[8].Success; string cw = c.Groups[8].Value.ToLowerInvariant(); int h = word ? cw == "midnight" ? 0 : 12 : c.Groups[1].Success ? G(c, 1) : c.Groups[4].Success ? G(c, 4) : G(c, 6), mi = word ? 0 : c.Groups[1].Success ? G(c, 2) : c.Groups[4].Success ? G(c, 5) : G(c, 7);
                if (!word) h = h24(h, c.Groups[3].Value.ToLowerInvariant());
                if (h < 24 && mi < 60)
                {
                    var b = w.Day != DateTime.MinValue ? w.Day : w.Arg == "last_night" && h >= 12 ? now.Date.AddDays(-1) : now.Date; var at = b.AddHours(h).AddMinutes(mi); if (part == "night" && w.Day != DateTime.MinValue && h < 6) at = at.AddDays(1);
                    if (at > now && w.Day == DateTime.MinValue) at = at.AddDays(-1); w.At = at; w.Period = "";
                    w.Say = "Around " + at.ToString("H:mm, ddd d MMM", CultureInfo.InvariantCulture);
                }
            }
            if (w.At != DateTime.MinValue) { w.Given = true; w.Span = false; w.Arg = w.At.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); w.Hours = 2; w.From = w.At.AddHours(-1); w.To = w.At.AddHours(1); w.Day = w.At.Date; }
            if (w.At == DateTime.MinValue && w.From > now && w.From.Date == now.Date && Regex.IsMatch(d, "^(?:tonight|this (?:afternoon|evening))$")) { w.From = now.Date; w.To = now; w.Hours = double.NaN; w.Arg = "today"; w.Say = "Today so far"; }   /* "bad this evening", said at 3 in the night: the night so far */
            w.Ahead = w.Given && (w.At != DateTime.MinValue ? w.At > now : w.From > now);
        }
        // a time that is over: "today", with no clock in it, is still now
        static bool Past(When w, DateTime now) { return w.Given && !w.Ahead && (w.Span || w.At != DateTime.MinValue && w.At < now.AddMinutes(-3) || w.To < now.AddMinutes(-3) || w.From < now.Date || w.From > now.Date && w.At == DateTime.MinValue); }
        // "on Fri 18 Dec from 18:00 to midnight"
        static string On(When w)
        {
            if (w.Span) return "in " + Low(w.Say); if (w.At != DateTime.MinValue) return "around " + Clk(w.At) + " on " + DayName(w.At);
            var len = w.To - w.From; if (w.From.TimeOfDay == TimeSpan.Zero && Math.Abs(len.TotalHours - 24) < 2) return "on " + DayName(w.From);
            if (w.From.TimeOfDay == TimeSpan.Zero && len.TotalHours > 40) return "on " + DayName(w.From) + " and " + DayName(w.From.AddDays(1));
            if (w.From == DateTime.Today) return "today so far"; if (w.Say.StartsWith("The last ", StringComparison.Ordinal)) return "in " + Low(w.Say);
            return "on " + DayName(w.From) + ", " + Clk(w.From) + " to " + (w.To.TimeOfDay == TimeSpan.Zero ? "midnight" : Clk(w.To) + (w.To.Date != w.From.Date ? " the next morning" : ""));
        }

        // ---------------------------------------------------------------- which measure, which program
        static readonly string[][] Measures = {   /* key, the words, its column in a kept minute, its name, its unit */
            new[] { "cpu", @"\b(?:cpu|processor)\b", "2", "Processor", "%" }, new[] { "memory", @"\b(?:ram|memory)\b", "3", "Memory in use", "%" }, new[] { "wifi", @"\b(?:signal|wi-?fi|wlan|wireless)\b", "7", "Wi-Fi signal", "%" },
            new[] { "router", @"\b(?:router|gateway)\b", "5", "Ping to your router", " ms" }, new[] { "internet", @"\b(?:ping|latency|delay|lag|internet|connection|net)\b", "6", "Ping to the internet", " ms" }, new[] { "loss", @"\b(?:loss|lost|losing|packets?)\b", "11", "Lost packets", "%" },
            new[] { "jitter", @"\bjitter\b", "10", "Slowest answer in the minute", " ms" }, new[] { "down", @"\b(?:download\w*|traffic|bandwidth)\b", "4", "Download traffic", " Mb/s" }, new[] { "up", @"\bupload\w*\b", "8", "Upload traffic", " Mb/s" }, new[] { "disk", @"\b(?:disk|drive|ssd)\b", "15", "Disk answer time", " ms" } };
        static List<string> MeasuresIn(string t) { bool up = Regex.IsMatch(t, @"\bupload\w*\b", Ic) && !Regex.IsMatch(t, @"\bdownload\w*\b", Ic); return Measures.Where(m => Regex.IsMatch(t, m[1], Ic) && !(up && m[0] == "down")).Select(m => m[0]).ToList(); }   /* "upload traffic" is the upload */
        static readonly object namesK = new object(); static HashSet<string> names; static DateTime namesAt = DateTime.MinValue;
        // a program the record knows, though it isn't running now
        static string Named(string t, Monitor M)
        {
            string a = AppIn(t, M); if (a != "") return a; HashSet<string> n;
            lock (namesK)
            {
                if (names == null || Clock.Mono - namesAt > TimeSpan.FromMinutes(3))
                {
                    var from = DateTime.Now.AddDays(-14); names = new HashSet<string>(AppHistory.Read(from, "").Select(c => c[1]).Concat(AppTrack.Read(from, "", "").Select(c => c[2])).Concat(Agents.Read(from, "").Select(c => c[2].Split(' ')[0])).Select(x => x.ToLowerInvariant()).Where(x => x.Length >= 4 && !Common.Contains(x))); namesAt = Clock.Mono;
                }
                n = names;
            }
            foreach (Match m in Regex.Matches(t, @"[a-z][a-z0-9+_-]{3,}", Ic)) if (n.Contains(m.Value)) return m.Value; return "";
        }
        static string Cap(string s) { return s == "" ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        // ---------------------------------------------------------------- the gate
        const string Bad = @"\b(?:slow\w*|lag\w*|bad|worse|worst|down|drop\w*|cut\w*|out|outages?|offline|disconnect\w*|dead|broken?|broke|fail\w*|unstable|spik\w*|stutter\w*|freez\w*|froze|frozen|hang\w*|stuck|wrong|problems?|issues?|trouble|terrible|awful|buffer\w*|busy|crawl\w*|unresponsive|acting up)\b";
        const string RestartRe = @"\b(?:restart(?:ed|s|ing)?|reboot(?:ed|s|ing)?|shut(?:ting)? ?(?:itself )?(?:down|off)|turn(?:ed)? (?:itself )?off|switch(?:ed)? (?:itself )?off|power(?:ed)? off|blue ?screen\w*|bsod)\b";
        // null: nothing in the sentence needs it - the plain reading of now is right
        static R Gate(string id, string t, Monitor M, List<object> checks)
        {
            /* "what did codex do on saturday": its kept sessions, before "how do I connect it" */
            string ag = AppIn(t, M); if (Agentish(ag) && !Request(t) && Regex.IsMatch(t, @"\b(?:work\w*|doing|busy|active|do|run|runs|ran|running|open|used?)\b", Ic) && !Regex.IsMatch(t, @"\b(?:connect\w*|set ?up|cost\w*|data|tokens?|crash\w*|" + "slow|memory|ram|cpu|processor)\\b", Ic)) { var wa = WhenIn(t, DateTime.Now); if (wa.Given && !wa.Ahead && !wa.Span) return AgentsAt(ag, wa, t); }
            if (id.StartsWith("no:", StringComparison.Ordinal) && id != "no:power" || id.StartsWith("set:", StringComparison.Ordinal) || id.StartsWith("page:", StringComparison.Ordinal) || id.StartsWith("act:", StringComparison.Ordinal) || id == "connect" || id.StartsWith("flow", StringComparison.Ordinal) || id == "tool:ai_cost" || id == "tool:away_summary" || id == "tool:world_snapshot") return null;
            lastM = M; var now = DateTime.Now; var w = WhenIn(t, now); bool past = Past(w, now), bad = Regex.IsMatch(t, Bad, Ic), problem = id != "" && id.IndexOf(':') < 0 && !AdeeboMeter.Ask.IsTopic(id); string app = Named(t, M); var ms = MeasuresIn(t);
            // an AI agent at a time that is over: its own kept sessions
            if (past && !w.Span && (id == "tool:agent_history" || id == "tool:agents" || app != "" && Agentish(app) && ms.Count == 0 && !bad && Regex.IsMatch(t, @"\b(?:work\w*|doing|busy|active|do)\b", Ic)) && id != "data:apps") return AgentsAt(app, w, t); if (id == "tool:agent_history") return null;
            // the PC restarted: Windows' own log says whether it did
            if (app == "" && Regex.IsMatch(t, RestartRe, Ic) && Regex.IsMatch(t, @"\b(?:pc|computer|laptop|machine|windows|it|restarts?|reboots?|blue ?screen)\b", Ic) && !Regex.IsMatch(t, @"\b(?:router|modem|service|how (?:do|can) (?:i|you)|wi-?fi|internet)\b", Ic) && !Regex.IsMatch(t, @"^(?:please |can you |could you )?(?:restart|reboot|shut|turn|switch|power)", Ic) && (w.Given || Regex.IsMatch(t, @"\b(?:did|was|has|when|last)\b", Ic))) return Restarts(w, now, t);
            if (id == "no:power") return null;
            if (w.Ahead && !Regex.IsMatch(t, @"\btoday\b", Ic) || Regex.IsMatch(t, @"\bwill\b.*\b(?:tonight|later|this evening)\b|\btomorrow\b|\bnext (?:week|month|year|weekend|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b", Ic))
            {
                if (ms.Count == 0 && !problem && !w.Given) return null; var r0 = New("past:ahead", w, t); r0.Chips.Add(Open("replay"));
                return r0.Say("That time hasn't come yet, and I can't know it in advance: AdeeboMeter only measures. What I can say is how it was - ask for example \"" + (ms.Count > 0 ? "how was my " + Say1(ms[0]) + " yesterday" : "what happened yesterday") + "\".");
            }
            var cant = CanNot(id, t, w, past, app, M, checks); if (cant != null) return cant;
            // two times against each other, where one of them is a day of its own
            var days = Regex.Matches(t, DayRe, Ic).Cast<Match>().Select(m => m.Value.Trim()).Distinct().ToList(); bool versus = Regex.IsMatch(t, @"\b(?:than|compar\w*|vs|versus|better|worse|difference)\b", Ic) || days.Count == 2 && Regex.IsMatch(t, @"\b(?:higher|lower|slower|faster|busier|quicker|stronger|weaker|more|less|same|which)\b", Ic);
            if (app == "" && (ms.Count > 0 || versus && bad) && days.Count == 2 && ClockIn(t) == "")
            {
                var a = WhenIn(days[0], now); var b = WhenIn(days[1], now); if (versus && a.Period != "" && b.Period != "") return Act("tool:compare", t, new Dictionary<string, object>(), M, checks);
                return Two(ms.Count > 0 ? MainOf(ms) : "internet", a, b, versus, t);
            }
            if (versus && days.Count == 1 && w.Period == "" && w.Given && app == "" && w.At == DateTime.MinValue && !w.Span && ms.Count + (bad ? 1 : 0) > 0) return Two(ms.Count > 0 ? MainOf(ms) : "internet", WhenIn("today", now), w, true, t);
            if (id == "tool:compare" && (versus || Regex.IsMatch(t, @"\b(?:usual|normal|normally|slower|faster)\b", Ic))) return null;
            // when was it worst
            var top = Regex.Match(t, @"\b(?:when|what time|which (?:hour|day)|at what)\b.*\b(worst|highest|slowest|weakest|lowest|best|strongest|fastest|peak\w*|busiest|most|max\w*)\b", Ic);
            if (top.Success && app == "" && (ms.Count > 0 || Regex.IsMatch(t, @"\b(?:pc|computer|laptop)\b", Ic))) return Extreme(ms.Count > 0 ? ms[0] : "cpu", top.Groups[1].Value.ToLowerInvariant(), w.Given ? w : WhenIn("today", now), t);
            // the first time a program went online
            if (past && Regex.IsMatch(t, @"\bfirst time\b|\bnew (?:apps?|programs?)\b", Ic) && id != "tool:app_passport") return FirstOnline(w, t);
            if (Regex.IsMatch(t, @"\b(?:vpn)\b", Ic) && past) return EventsLike("vpn", w, t);
            bool play = Regex.IsMatch(t, @"\b(?:play(?:ed|ing)?|gaming)\b", Ic), call = Regex.IsMatch(t, @"\bcalls?\b", Ic), long1 = Regex.IsMatch(t, @"\bhow long\b|\bhow many hours\b|\bhow much time\b", Ic);
            if (w.Given && !w.Ahead && !(w.Span && id == "tool:sessions") && (id == "tool:sessions" || long1 && (play || call || app != "")) && !(bad && !long1)) return SessionsAt(app, play ? "game" : call ? "call" : "", w, t);
            // one program: its own numbers, never the whole PC's
            if (app != "" && id != "tool:privacy_log" && !id.StartsWith("check:", StringComparison.Ordinal) || app != "" && past && id.StartsWith("check:crash", StringComparison.Ordinal))
            {
                bool own = ms.Any(m => m != "wifi" && m != "router"); if (id == "data:apps" && !past) return null;
                if (past && (own || bad || problem || id == "top:apps" || id == "tool:status" || id == "tool:what_happened" || id == "tool:sessions" || id == "tool:coverage" || id == "data:apps" || id.StartsWith("check:", StringComparison.Ordinal) || id == "" && Regex.IsMatch(t, @"\b(?:was|were|did|had|use\w*|run\w*)\b", Ic))) return AppThen(app, w, t, M, id == "data:apps" || Regex.IsMatch(t, @"\b(?:data|gigabytes|gb|traffic|bandwidth)\b", Ic));
                if (!past && id == "calls" && Regex.IsMatch(t, @"\b(?:hear|mic\w*|sounds?|audio|echo)\b", Ic)) return null;   /* the microphone, not the program's load */
                if (!past && (problem || id == "top:apps" || id == "tool:status" || (id == "" || id == "tool:app_passport") && (own || bad || id == "" && Regex.IsMatch(t, @"^how(?: is|'s| are)\b", Ic)) && !Regex.IsMatch(t, @"\bsafe\b", Ic))) return AppNow(app, id, t, M, bad || problem);
            }
            if (!past)
            {
                // several measures of now in one sentence: every one of them
                if (id == "tool:status" && ms.Count > 1 && !(ms.Count == 2 && ms.Contains("internet") && (ms.Contains("loss") || ms.Contains("jitter") || ms.Contains("wifi") || ms.Contains("router") || ms.Contains("down") || ms.Contains("up"))))
                {
                    var r = new R(); r.Did.Add("tool:status"); r.Ctx = Args("did", "tool:status", "q", Cut(t, 200)); foreach (var m in ms) { var s = Status(m == "internet" ? "ping" : m == "down" ? "traffic" : m, new R(), M); foreach (var x in s.Text) if (!r.Text.Contains(x)) r.Text.Add(x); foreach (var x in s.Chips) if (r.Chips.Count == 0) r.Chips.Add(x); } r.Ctx["metric"] = ms[0]; return r;
                }
                return null;
            }
            if (id == "" && ms.Count == 0 && !bad && Regex.IsMatch(t, @"\b(?:chang\w*|new|different|installed|updated)\b", Ic) && !w.Span) return ChangesAt(w, t);
            if (id == "tool:incidents" && !w.Span || id == "tool:differences" && !w.Span && w.Period != "yesterday") return id == "tool:differences" && Regex.IsMatch(t, @"\b(?:chang\w*|new|differ\w*|install\w*|update\w*)\b", Ic) ? ChangesAt(w, t) : Then("", w, t, M, false);
            if (id == "tool:coverage" || Regex.IsMatch(t, @"\badeebometer\b.*\b(?:run\w*|on|open|watch\w*|record\w*)\b", Ic)) return Watched(w, t);
            if ((id == "data:apps" || (id == "tool:status" || id == "") && Regex.IsMatch(t, @"\b(?:data|gigabytes|gigs)\b", Ic)) && !w.Span) { var d = new R(); var rows0 = Minutes(w); if (rows0.Count == 0) return NotKept(w, t, "how much data was used"); int way = OneWay(t, M); if (way != 0) { d = New("data:apps", w, t); d.Chips.Add(Open("mynet")); return d.Say("This PC " + (way > 0 ? "sent " : "received ") + Mb(rows0.Sum(x => Zero(x.V[way > 0 ? 14 : 13]))) + " " + On(w) + ", while AdeeboMeter ran.").Say(Seen(Cov(w))); } d = Data(t, w, New("data:apps", w, t), M); d.Text.Insert(0, "This PC " + On(w) + ", while AdeeboMeter ran: " + Mb(rows0.Sum(x => Zero(x.V[13]))) + " down, " + Mb(rows0.Sum(x => Zero(x.V[14]))) + " up. Which program used it isn't kept day by day, so here is the nearest:"); return d; }
            if (id == "top:apps" || Regex.IsMatch(t, @"\b(?:which|what) (?:apps?|programs?|was (?:using|hogging|eating|busy|slowing))\b", Ic) && !w.Span) return Busiest(w, ms.Contains("memory") ? "memory" : "cpu", t);
            bool open = id == "" || id == "tool:status" || id == "tool:compare" || id == "tool:what_happened" || id == "tool:differences" || id == "tool:incidents" || id == "tool:seen_before" || id == "tool:anomalies" || problem || id.StartsWith("check:", StringComparison.Ordinal);
            if (!open) return null; bool net = ms.Any(m => m != "cpu" && m != "memory" && m != "disk") || Regex.IsMatch(t, @"\b(?:online|outages?|game|gaming|line|provider)\b", Ic), pc = Regex.IsMatch(t, @"\b(?:pc|computer|laptop|machine|windows)\b", Ic) || ms.Contains("cpu") || ms.Contains("memory") || ms.Contains("disk");
            if (id == "tool:seen_before" && w.Span || id.StartsWith("check:", StringComparison.Ordinal) && (TimeChecks.Contains(id.Substring(6)) && id != "check:wifidrop" || !((bad || ms.Count > 0 && Regex.IsMatch(t, @"\b(?:was|were|did|had)\b", Ic)) && (net || pc)))) return null;
            bool said = Regex.IsMatch(t, @"\b(?:signal|ping|latency|cpu|processor|ram|memory|loss|jitter|packets?|upload\w*|download\w*|traffic)\b", Ic);
            if (ms.Count > 0 && (said || !bad) && !(id == "tool:what_happened" && !said && Regex.IsMatch(t, @"\b(?:happen\w*|going on|wrong|anything|everything)\b", Ic)) && !Regex.IsMatch(t, @"\b(?:outages?|drop(?:s|ped)?|stopp?ed|disconnect\w*|down|offline)\b", Ic)) return Reading(ms, w, t);
            if (id == "tool:what_happened" && !net && !pc || id == "tool:differences" && Regex.IsMatch(t, @"\b(?:chang\w*|new|differ\w*)\b", Ic)) return null;
            if (bad || problem) { if (id == "tool:incidents" && w.Span && !net) return null; return Then(problem && (id == "pc" || id == "disk") || pc && !net ? "pc" : net || problem ? "net" : "", w, t, M, true); }
            if (pc && !net) return Then("pc", w, t, M, false);
            return id == "" && Regex.IsMatch(t, @"^(?:how was|how were|what about|and)\b", Ic) ? Act("tool:what_happened", t, new Dictionary<string, object>(), M, checks) : null;
        }
        static string ClockIn(string t) { var m = Regex.Match(t, ClockRe, Ic); return m.Success ? m.Value.Trim() : ""; }
        static double Zero(double v) { return double.IsNaN(v) ? 0 : v; }
        static string Say1(string m) { return m == "cpu" ? "processor" : m == "wifi" ? "Wi-Fi" : m == "internet" ? "ping" : m == "down" ? "download traffic" : m == "up" ? "upload traffic" : m == "loss" ? "packet loss" : m; }
        static R New(string did, When w, string t) { var r = new R(); r.Did.Add(did); r.Ctx = Args("did", did, "q", Cut(t, 200), "wt", TimeWords(t)); if (w != null && w.Given && !w.Span && w.From != DateTime.MinValue) { r.Ctx["day"] = Iso(w.Day != DateTime.MinValue ? w.Day : w.From); } return r; }
        // an answer about now, or about "the last days", to a question about one time: it says so first
        static R Cover(R r, string t, Monitor M)
        {
            if (r == null || r.Did.Count == 0 || r.Text.Count == 0 && r.Problem == "") return r; string id = r.Did[0]; var now = DateTime.Now; var w = WhenIn(t, now); if (!Past(w, now) || r.Problem != "") return r;
            if (id.StartsWith("no:", StringComparison.Ordinal) || id.StartsWith("set:", StringComparison.Ordinal) || id.StartsWith("page:", StringComparison.Ordinal) || id.StartsWith("act:", StringComparison.Ordinal) || id.StartsWith("past:", StringComparison.Ordinal) || id == "tool:what_happened" || id == "tool:compare" || id == "tool:away_summary" || id == "tool:isp_passport" || id == "tool:storage_growth" || id.IndexOf(':') < 0) return r;
            if (id.StartsWith("check:", StringComparison.Ordinal)) { if (!Regex.IsMatch(t, @"\b(?:was|were|did|had)\b", Ic) || TimeChecks.Contains(id.Substring(6))) return r; r.Text.Insert(0, "This check measures now: it can't look back " + On(w) + ". \"what happened " + TimeWords(t) + "\" reads what was kept."); return r; }
            if (TakesTime.Contains(id)) { if (!w.Span && (id == "tool:ai_cost" || id == "tool:agent_history") && w.Period != "today") r.Text.Add("One day alone isn't split out here: this covers every day since " + DayName(now.Date.AddDays(1 - w.Days)) + "."); return r; }
            r.Text.Insert(0, "This is how it is now. It isn't one of the things kept over time, so I can't say how it was " + On(w) + "."); return r;
        }
        static readonly HashSet<string> TimeChecks = new HashSet<string> { "crash", "bsod", "changed", "ispreport", "letter", "mysites", "wifidrop", "drivers", "updates", "growth", "pcsecure" };
        // how much was sent (1) or received (-1), when one of the two is asked and no program is; "not counting downloads" asks nothing of them
        static int OneWay(string t, Monitor M)
        {
            string q = Regex.Replace(t, @"\b(?:excluding|without|not|not counting|except|ignoring|leaving out) (?:counting |any |the |my )*\w+", " ", Ic); bool up = Regex.IsMatch(q, @"\b(?:send|sent|upload\w*)\b", Ic), down = Regex.IsMatch(q, @"\b(?:receiv\w*|download\w*)\b", Ic);
            return up == down || Regex.IsMatch(t, @"\b(?:apps?|programs?|which|who)\b", Ic) || AppIn(t, M) != "" ? 0 : up ? 1 : -1;
        }
        // the half of a sentence that got no answer is named, not dropped
        static void Left(R one, string t, Monitor M, List<object> checks)
        {
            foreach (Match j in Regex.Matches(t, @",? (?:and then|and also|and|also|plus) (?=(?:what|how|why|when|who|which|is|was|did|does|are|can|run|check|test|open|show|ping|trace)\b)|; ", Ic))
            {
                string a = t.Substring(0, j.Index).Trim(), b = t.Substring(j.Index + j.Length).Trim(); if (a.Split(' ').Length < 3 || b.Split(' ').Length < 3) continue;
                var ra = Turn(a, new Dictionary<string, object>(), M, checks, "", 2); var rb = Turn(b, ra == null ? new Dictionary<string, object>() : ra.Ctx, M, checks, "", 2);
                string left = ra != null && ra.Did[0] == one.Did[0] && (rb == null || rb.Did[0] != one.Did[0]) ? b : rb != null && rb.Did[0] == one.Did[0] && (ra == null || ra.Did[0] != one.Did[0]) ? a : ""; if (left == "") continue;
                one.Text.Add("That is one of your two questions. Ask the other by itself: \"" + left + "\"."); return;
            }
        }
        // "and the memory?", "and on sunday?", "and at 10 pm?" after an answer about a time: what isn't said again stays
        static R Same(string t, string was, Dictionary<string, object> c, Monitor M, List<object> checks, int depth)
        {
            string wt = S(c, "wt"), q = S(c, "q"); if (depth > 1 || wt == "" && !was.StartsWith("fact:", StringComparison.Ordinal) || q == "") return null;
            if (Regex.IsMatch(t, @"^(?:but |and |ok |so )?(?:why|how come|why is that|why so)$", Ic) && was != "tool:what_happened" && wt != "") { var y = Act("tool:what_happened", wt, new Dictionary<string, object>(), M, checks); if (y != null) { y.Keep = true; y.Text.Insert(0, "What else was written down at that time:"); } return y; }
            var lead = More.Match(t); string rest = lead.Success ? t.Substring(lead.Length).Trim() : t, tw = TimeWords(t), body = Body(lead.Success ? rest : t); bool day = Regex.IsMatch(t, DayRe, Ic); bool then = Regex.IsMatch(t, @"\b(?:then|that day|that time|that night|back then)$", Ic), step = Regex.IsMatch(t, @"^(?:and )?(?:the )?(?:day|next day)(?: (?:after|before))?(?: that)?$", Ic); if (then) body = Regex.Replace(body, @"\s*\b(?:then|on that day|that day|at that time|that time|that night|back then)$", "", Ic).Trim();
            if (!step && !lead.Success && !then && (tw == "" || body != "")) return null;
            if (!step && body == "" && tw == "") return null; bool about = then || body != "" && (MeasuresIn(body).Count > 0 || Named(body, M) != ""); if (!step && body != "" && !about) return null;
            if (Regex.IsMatch(t, @"\b(?:the )?(?:day|next day) (?:after|before)\b|\bthe next day\b", Ic)) { DateTime d0; if (!DateTime.TryParseExact(S(c, "day"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d0)) return null; tw = Iso(d0.AddDays(Regex.IsMatch(t, @"\bbefore\b", Ic) ? -1 : 1)); day = true; body = ""; }
            string time = tw == "" ? wt : day ? tw : S(c, "day") != "" ? S(c, "day") + " " + tw : tw; if (tw != "" && body != "" && day) return null;   /* it says both itself */
            var r = Turn((body == "" ? Body(q) : Regex.IsMatch(body, @"^(?:what|how|which|who|was|were|did|had|when|why)\b", Ic) ? body : "how was " + body) + " " + time, new Dictionary<string, object>(), M, checks, "", 2); if (r != null) r.Keep = true; return r;
        }
        static string Body(string q) { return Regex.Replace(Regex.Replace(q, DayRe + "|" + BetweenRe + "|" + ClockRe, " ", Ic), @"\s+(?:on|at|the|in the|for)?\s*$|\s{2,}", " ", Ic).Trim(); }

        // ---------------------------------------------------------------- what the record holds
        sealed class Min { public DateTime T; public double[] V; public string Link; }
        static List<Min> Minutes(When w) { return Minutes(w.From, w.To); }
        static List<Min> Minutes(DateTime from, DateTime to)
        {
            var l = new List<Min>(); if (from == DateTime.MinValue || to < from) return l; if (to > DateTime.Now) to = DateTime.Now; if ((to - from).TotalDays > 31) from = to.AddDays(-31);
            for (var d = from.Date; d <= to.Date; d = d.AddDays(1))
            {
                var day = History.Load(d);
                for (int i = 0; i < day.M.Count; i++) { var at = d.AddSeconds(day.M[i][0]); if (at < from || at >= to) continue; var v = new double[16]; Array.Copy(day.M[i], v, 15); v[15] = i < day.Pc.Count ? day.Pc[i][0] : double.NaN; l.Add(new Min { T = at, V = v, Link = i < day.Link.Count ? day.Link[i] : "" }); }
            }
            return l;
        }
        static double Mid(IEnumerable<double> v) { var l = v.Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList(); return l.Count == 0 ? double.NaN : l[(l.Count - 1) / 2]; }   /* a value that was measured: between 19 ms and 142 ms there is no 80 */
        static double Cov(When w) { var c = Proof.Coverage(w.From, w.To > DateTime.Now ? DateTime.Now : w.To); return D(c, "coverage_pct"); }
        static string V(string[] m, double v) { return double.IsNaN(v) ? "not measured" : (m[4] == " ms" && v >= 10 ? N(Math.Round(v)) : N(Math.Round(v, 1))) + m[4]; }
        static R NotKept(When w, string t, string what)
        {
            var r = New("past:none", w, t); r.Chips.Add(Open("replay")); if (!Cfg.History) return r.Say("History is off in Settings, so nothing was recorded and I can't say " + what + " " + On(w) + ".");
            var other = Others(w); if (other.Count > 0) { r.Say("The minutes " + On(w) + " aren't on record, so I can't say " + what + ". What else was written down for that time:"); foreach (var x in other) r.Say(x); return r; }
            r.Say("AdeeboMeter recorded nothing " + On(w) + ": it wasn't running, or the PC was off or asleep. So I can't say " + what + ". Not recorded means not known, either way.");
            var days = History.Days().OrderBy(d => d).ToList(); if (days.Count == 0) return r; if (w.To <= days[0]) return r.Say("The record begins on " + days[0].ToString("d MMM yyyy", CultureInfo.InvariantCulture) + ".");
            var b = days.Where(d => d <= w.From.Date).Reverse().Take(2).SelectMany(d => Minutes(d, d.AddDays(1))).Where(x => x.T < w.From).Select(x => x.T).DefaultIfEmpty(DateTime.MinValue).Max(); var a = days.Where(d => d >= w.To.Date).Take(2).SelectMany(d => Minutes(d, d.AddDays(1))).Where(x => x.T >= w.To).Select(x => x.T).DefaultIfEmpty(DateTime.MaxValue).Min();
            Func<DateTime, string> at = d => Clk(d) + " on " + DayName(d); return r.Say("Nearest it has: " + (b != DateTime.MinValue ? "up to " + at(b) : "") + (b != DateTime.MinValue && a != DateTime.MaxValue ? ", and again " : "") + (a != DateTime.MaxValue ? "from " + at(a) : "") + ".");
        }
        static R Reading(List<string> ms, When w, string t)
        {
            var l = Minutes(w); if (l.Count == 0) return NotKept(w, t, "how your " + Say1(ms[0]) + " was"); var r = New("past:" + ms[0], w, t); r.Ctx["metric"] = ms[0];
            bool wifi = ms.Contains("wifi"), sig = Regex.IsMatch(t, @"\bsignal\b", Ic); if (wifi && !sig) { if (!ms.Contains("router")) ms = ms.Concat(new[] { "router" }).ToList(); if (Regex.IsMatch(t, @"\bspeed|fast\b", Ic)) r.Say("Speed isn't measured by the minute: only a speed test knows it. The signal and the delay are:"); }
            else if (Regex.IsMatch(t, @"\b(?:speed|how fast)\b", Ic) && !ms.Contains("down") && !ms.Contains("up")) r.Say("Speed is only known when a speed test runs. The delay is kept:");
            if (ms.Contains("internet") && !ms.Contains("loss") && Regex.IsMatch(t, @"\b(?:internet|connection|net)\b", Ic)) ms = ms.Concat(new[] { "loss" }).ToList();
            foreach (var k0 in ms) Line(k0, l, w, r);
            if (ms.Contains("internet") || wifi) { var o = OutagesIn(w); foreach (var x in o.Take(3)) r.Say("The internet stopped answering from " + Clk(x.From) + Ends(x) + Took(x) + "."); }
            if (ms.Contains("cpu") || ms.Contains("memory")) Programs(w, ms.Contains("cpu") ? "cpu" : "memory", r, "Busiest programs then: ");
            r.Say(Seen(Cov(w))); r.Chips.Add(Open("replay")); return r;
        }
        static void Line(string key, List<Min> l, When w, R r)
        {
            var m = Measures.First(x => x[0] == key); int col = int.Parse(m[2], CultureInfo.InvariantCulture); bool low = key == "wifi"; var have = l.Where(x => !double.IsNaN(x.V[col]) && !(low && x.V[col] < 0)).ToList();
            if (have.Count == 0) { r.Say(m[3] + ": not measured " + On(w) + (low ? l.All(x => x.Link == "e") ? " - this PC was on a cable." : " - on a cable, or Windows hid it while location was off." : key == "internet" || key == "router" ? " - no answer, or the network wasn't there." : ".")); return; }
            var ext = low ? have.OrderBy(x => x.V[col]).First() : have.OrderByDescending(x => x.V[col]).First(); double mid = Mid(have.Select(x => x.V[col])); string word = low ? "lowest " : "highest ";
            if (w.At != DateTime.MinValue)
            {
                var near = have.OrderBy(x => Math.Abs((x.T - w.At).Ticks)).First(); bool close = Math.Abs((near.T - w.At).TotalMinutes) <= 5;
                r.Say(close ? m[3] + " at " + Clk(near.T) + " on " + DayName(near.T) + ": " + V(m, near.V[col]) + "." : m[3] + ": nothing recorded at " + Clk(w.At) + " on " + DayName(w.At) + "; the nearest is " + V(m, near.V[col]) + " at " + Clk(near.T) + ".");
                var by = have.Where(x => Math.Abs((x.T - w.At).TotalMinutes) <= 15).ToList(); if (by.Count > 2) { ext = low ? by.OrderBy(x => x.V[col]).First() : by.OrderByDescending(x => x.V[col]).First(); r.Say("From " + Clk(w.At.AddMinutes(-15)) + " to " + Clk(w.At.AddMinutes(15)) + " the middle value was " + V(m, Mid(by.Select(x => x.V[col]))) + ", " + word + V(m, ext.V[col]) + " at " + Clk(ext.T) + "."); } return;
            }
            if (key == "loss" && ext.V[col] <= 0) { r.Say("Lost packets " + On(w) + ": none in the " + N(have.Count) + " minutes measured."); return; }
            bool one = w.To - w.From <= TimeSpan.FromHours(25); r.Say(m[3] + " " + On(w) + ": middle value " + V(m, mid) + ", " + word + V(m, ext.V[col]) + " at " + (one ? Clk(ext.T) : Clk(ext.T) + " on " + DayName(ext.T)) + "." + (low ? mid < 40 ? " That is weak." : mid < 60 ? " That is fair." : ext.V[col] < 40 ? " Good most of the time, weak at its lowest." : " That is good." : ""));
        }
        static R Extreme(string key, string word, When w, string t)
        {
            var l = Minutes(w); if (l.Count == 0) return NotKept(w, t, "when it was " + word); var m = Measures.First(x => x[0] == key); int col = int.Parse(m[2], CultureInfo.InvariantCulture); var r = New("past:" + key, w, t); r.Ctx["metric"] = key; r.Chips.Add(Open("replay"));
            bool good = Regex.IsMatch(word, "best|strongest|fastest"), least = key == "wifi" ? !good && !Regex.IsMatch(word, "highest|peak|most|max") : good || word == "lowest"; var have = l.Where(x => !double.IsNaN(x.V[col]) && !(key == "wifi" && x.V[col] < 0)).ToList(); if (have.Count == 0) { Line(key, l, w, r); return r; }
            var x1 = least ? have.OrderBy(x => x.V[col]).First() : have.OrderByDescending(x => x.V[col]).First(); bool one = w.To - w.From <= TimeSpan.FromHours(25); Func<DateTime, string> at = d => Clk(d) + (one ? "" : " on " + DayName(d));
            var hrs = have.GroupBy(x => x.T.Date.AddHours(x.T.Hour)).Where(g => g.Count() >= 10).Select(g => new { T = g.Key, Mid = Mid(g.Select(x => x.V[col])) }).ToList(); var h1 = hrs.Count == 0 ? null : least ? hrs.OrderBy(h => h.Mid).First() : hrs.OrderByDescending(h => h.Mid).First();
            r.Say(m[3] + " was " + (least ? key == "wifi" ? "weakest" : "lowest" : key == "wifi" ? "strongest" : "highest") + " at " + at(x1.T) + (one ? " " + On(w) : "") + ": " + V(m, x1.V[col]) + ". The middle value " + (one ? "of that time" : On(w)) + " was " + V(m, Mid(have.Select(x => x.V[col]))) + ".");
            if (h1 != null && hrs.Count > 1) r.Say("As an hour, " + Clk(h1.T) + " to " + Clk(h1.T.AddHours(1)) + (one ? "" : " on " + DayName(h1.T)) + " stands out: middle value " + V(m, h1.Mid) + ".");
            return r.Say(Seen(Cov(w)));
        }
        static R Two(string key, When a, When b, bool versus, string t)
        {
            var la = Minutes(a); var lb = Minutes(b); if (la.Count == 0) return NotKept(a, t, "how the two compare"); if (lb.Count == 0) return NotKept(b, t, "how the two compare"); var r = New("past:" + key, b, t); r.Ctx["metric"] = key; r.Chips.Add(Open("replay"));
            Line(key, la, a, r); Line(key, lb, b, r); var m = Measures.First(x => x[0] == key); int col = int.Parse(m[2], CultureInfo.InvariantCulture); double va = Mid(la.Select(x => x.V[col])), vb = Mid(lb.Select(x => x.V[col])), df = va - vb;
            bool low = key == "wifi"; Func<List<Min>, double> edge = z => { var q = z.Select(x => x.V[col]).Where(x => !double.IsNaN(x) && !(low && x < 0)).OrderBy(x => low ? -x : x).ToList(); return q.Count == 0 ? double.NaN : q[(int)((q.Count - 1) * 0.95)]; }; double ea = edge(la), eb = edge(lb), gap = Math.Max(m[4] == " ms" ? 15 : 15, Math.Abs(eb) * 0.3); bool far = Math.Abs(ea - eb) > gap;   /* two quiet days with one bad hour in one of them aren't the same */
            if (versus && !double.IsNaN(df)) r.Say(Math.Abs(df) <= Math.Max(m[4] == " ms" ? 3 : key == "loss" ? 0.5 : 5, Math.Abs(vb) * 0.15) ? far ? "About the same most of the time, but its " + (low ? "weakest" : "highest") + " 5% was " + (low ? "weaker " : "higher ") + On(low ? ea < eb ? a : b : ea > eb ? a : b) + ": " + V(m, low ? Math.Min(ea, eb) : Math.Max(ea, eb)) + " against " + V(m, low ? Math.Max(ea, eb) : Math.Min(ea, eb)) + "." : "About the same, by the middle values." : (key == "cpu" || key == "memory" || key == "down" || key == "up" ? df > 0 ? "Higher " : "Lower " : (df > 0) == (key == "wifi") ? "Better " : "Worse ") + On(a) + ".");
            double ca = Cov(a), cb = Cov(b); if (ca < 90) r.Say(Cap(On(a)) + ": " + Low(Seen(ca)).Replace("adeeboMeter", "AdeeboMeter")); if (cb < 90) r.Say(Cap(On(b)) + ": " + Low(Seen(cb)).Replace("adeeboMeter", "AdeeboMeter")); return r;
        }
        // every line the outage log has for that time - the Outages list's own
        static Monitor lastM;
        static List<Outages.O> OutagesIn(When w) { int days = Math.Max(2, Math.Min(366, (int)(DateTime.Today - w.From.Date).TotalDays + 2)); return Outages.Last(lastM, days).Where(o => o.From < w.To && (o.Ongoing || o.To > w.From)).OrderBy(o => o.From).ToList(); }
        static bool Programs(When w, string by, R r, string lead)
        {
            bool cut; var h = w.From.Date.AddHours(w.From.Hour); var l = AppHistory.Read(w.At != DateTime.MinValue ? w.At.Date.AddHours(w.At.Hour) : h, w.At != DateTime.MinValue ? w.At : w.To.AddSeconds(-1), "", out cut).GroupBy(c => c[1]).Select(g => new { N = g.Key, H = g.Count(), Cpu = AppHistory.AvgCpu(g), Mem = g.Select(c => AppHistory.Num(c[3])).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max() })
                .OrderByDescending(x => by == "memory" ? Zero(x.Mem) : Zero(x.Cpu) * x.H).Take(4).ToList(); if (l.Count == 0) return false;
            r.Say(lead + string.Join(", ", l.Select(x => Culprit.English(x.N) + " (" + (by == "memory" ? "up to " + Mb(x.Mem) : Pc(x.Cpu) + " of the processor") + ")")) + "."); if (S(r.Ctx, "app") == "") r.Ctx["app"] = l[0].N; return true;
        }
        static R Busiest(When w, string by, string t)
        {
            var l = Minutes(w); var r = New("past:apps", w, t); r.Ctx["metric"] = by; if (l.Count == 0) return NotKept(w, t, "which program was busiest"); r.Chips.Add(Open("replay"));
            if (!Programs(w, by, r, "Busiest programs " + On(w) + ", by " + (by == "memory" ? "memory" : "processor, while they were among the top ones") + ": ")) r.Say("Which programs were busy " + On(w) + " wasn't kept."); Line(by, l, w, r); return r.Say(Seen(Cov(w)));
        }
        static R Watched(When w, string t)
        {
            var l = Minutes(w); if (l.Count == 0) return NotKept(w, t, "what went on"); var to = w.To > DateTime.Now ? DateTime.Now : w.To; var c = Proof.Coverage(w.From, to); var r = New("tool:coverage", w, t); r.Chips.Add(Open("replay"));
            r.Say("AdeeboMeter recorded " + Dur(D(c, "recorded_minutes")) + " of " + Dur(D(c, "asked_minutes")) + " " + On(w) + " (" + Pc(D(c, "coverage_pct")) + ")."); var g = Lst(c, "gaps").OfType<string>().ToList(); if (g.Count > 0) r.Say("Not recorded: " + string.Join("; ", g.Take(4)) + ". It was closed then, or the PC was off or asleep."); return r;
        }

        // ---------------------------------------------------------------- a problem at a time that is over
        static R Then(string about, When w, string t, Monitor M, bool premise)
        {
            var l = Minutes(w); if (l.Count == 0) return NotKept(w, t, about == "pc" ? "how the PC was" : about == "net" ? "how the internet was" : "what happened");
            var r = New("past:" + (about == "" ? "all" : about), w, t); r.Ctx["metric"] = about == "pc" ? "cpu" : "internet"; double cov = Cov(w); bool net = about != "pc", pc = about != "net"; r.Chips.Add(Open("changes")); r.Chips.Add(Open("replay"));
            if (net)
            {
                var o = OutagesIn(w); bool drop = Regex.IsMatch(t, @"\b(?:down|drop\w*|outages?|offline|disconnect\w*|cut\w*|out|stopp?ed|dead)\b", Ic);
                foreach (var x in o.Take(5)) r.Say("The internet stopped answering " + (w.To - w.From > TimeSpan.FromHours(25) ? "on " + DayName(x.From) + " " : "") + "from " + Clk(x.From) + Ends(x) + Took(x) + "."); if (o.Count > 5) r.Say("(and " + (o.Count - 5) + " more)");
                if (o.Count == 0 && (drop || about == "") && Ledger.NotKnown(w.From, w.To) == "") r.Say((Regex.IsMatch(t, @"^why\b", Ic) ? "I don't see that in the record: no outage " : "No outage recorded ") + On(w) + (cov < 90 ? ", in the part that was recorded." : "."));
            }
            if (net) { var ping = Measures.First(x => x[0] == "internet"); var hrs = l.Where(x => !double.IsNaN(x.V[6])).GroupBy(x => x.T.Date.AddHours(x.T.Hour)).Where(g => g.Count() >= 10).Select(g => new { T = g.Key, Mid = Mid(g.Select(x => x.V[6])), Gw = Mid(g.Select(x => x.V[5])) }).ToList(); double us = Usual(6, w), usGw = Usual(5, w);
                var slow = double.IsNaN(us) ? hrs.Take(0).ToList() : hrs.Where(h => h.Mid > Math.Max(us * 2, us + 25)).ToList();
                foreach (var h in slow.OrderByDescending(h => h.Mid).Take(3).OrderBy(h => h.T)) r.Say("Slow from " + Clk(h.T) + " to " + Clk(h.T.AddHours(1)) + (w.To - w.From > TimeSpan.FromHours(25) ? " on " + DayName(h.T) : "") + ": ping " + V(ping, h.Mid) + " (usual " + V(ping, us) + "), " + (AtHome(h.Mid, us, h.Gw, usGw) ? "and already " + V(ping, h.Gw) + " to your router - the delay was at home, in the Wi-Fi or the router." : double.IsNaN(h.Gw) ? "to the router not measured." : "with " + V(ping, h.Gw) + " to your router - so the delay came after the router."));
                if (slow.Count == 0 && Regex.IsMatch(t, @"\b(?:slow\w*|lag\w*|bad|buffer\w*)\b", Ic) && !double.IsNaN(us)) r.Say("The record shows no slow hour " + On(w) + ": the ping stayed near the usual " + V(ping, us) + ". It can't show a slow download or one slow site.");
                Line("internet", l, w, r); if (Regex.IsMatch(t, @"\bwi-?fi|signal|wireless\b", Ic) || l.Any(x => x.V[7] >= 0 && x.V[7] < 40)) Line("wifi", l, w, r); }
            if (pc) { Line("cpu", l, w, r); Line("memory", l, w, r); Programs(w, "cpu", r, "Busiest programs then: "); if (premise && Regex.IsMatch(t, @"\b(?:slow\w*|lag\w*|busy|freez\w*|froze)\b", Ic) && l.Any(x => !double.IsNaN(x.V[2])) && l.Any(x => !double.IsNaN(x.V[3])) && l.All(x => !(x.V[2] >= 85) && !(x.V[3] >= 90))) r.Say("Nothing there explains a slow PC: neither the processor nor the memory was near full."); }
            var inc = Ledger.Incidents(w.From).Where(i => i.Start <= w.To && (about == "" || PcKind(i) == (about == "pc"))).OrderByDescending(i => i.Major).ThenByDescending(i => i.Last - i.Start).ToList(); if (inc.Count > 0) r.Say("Written down " + (about == "" ? "- " + N(inc.Count) + (inc.Count == 1 ? " problem:" : " problems:") : "at the time:")); var evs = inc.Count > 0 ? Ledger.Events(inc.Min(i => i.Start).AddMinutes(-1)) : new List<Ledger.E>(); foreach (var i in inc.Take(4)) { DateTime t0; double len; Ledger.Trouble(i, evs, out t0, out len); r.Say("• " + At(t0.ToString("s", CultureInfo.InvariantCulture)) + ", " + Dur(len) + ": " + Cut(i.Title, 130)); }
            string nk = Ledger.NotKnown(w.From, w.To); if (nk != "") r.Say("I can't say more: " + nk + "."); else if (inc.Count == 0 && about == "") r.Say("No problems recorded " + On(w) + (cov < 90 ? ", in the part that was recorded." : ".")); return r.Say(Seen(cov));
        }
        // half or more of what the ping rose by was already there on the way to the router
        internal static bool AtHome(double ping, double usual, double gw, double usualGw) { double rise = gw - (double.IsNaN(usualGw) ? 0 : usualGw); return rise > 5 && rise * 2 >= ping - usual; }
        static bool PcKind(Ledger.Inc i) { return Regex.IsMatch(i.Title ?? "", @"\b(?:PC|processor|memory|disk|drive|CPU|program|crash\w*)\b"); }
        // the middle value of the week before that time: what "usual" was then
        static double Usual(int col, When w) { return Mid(Minutes(w.From.AddDays(-4), w.From.AddDays(4) > DateTime.Now ? DateTime.Now : w.From.AddDays(4)).Select(x => x.V[col])); }
        static R ChangesAt(When w, string t)
        {
            var r = New("tool:differences", w, t); r.Chips.Add(Open("changes")); var l = Ledger.Changes(w.From, w.To).Concat(Ledger.Events(w.From).Where(e => e.T <= w.To && e.Text.IndexOf("online for the first time", StringComparison.Ordinal) >= 0)).OrderBy(e => e.T).GroupBy(e => e.Text).Select(g => g.First()).ToList(); if (l.Count == 0 && Minutes(w).Count == 0) return NotKept(w, t, Regex.IsMatch(t, @"\b(?:chang\w*|new|different)\b", Ic) ? "what changed" : "how it was");
            r.Say(l.Count == 0 ? "No change was noticed " + On(w) + "." : N(l.Count) + (l.Count == 1 ? " change" : " changes") + " noticed " + On(w) + ":"); foreach (var e in l.Take(6)) r.Say("• " + AtDay(e.T.ToString("s", CultureInfo.InvariantCulture)) + ": " + Cut(e.Text, 150)); if (l.Count > 6) r.Say("(and " + (l.Count - 6) + " more in What's happened)"); return r.Say(Seen(Cov(w)));
        }
        static R FirstOnline(When w, string t)
        {
            var r = New("past:newapps", w, t); r.Chips.Add(Open("mynet")); var l = Ledger.Events(w.From).Where(e => e.T <= w.To && e.Text.IndexOf("online for the first time", StringComparison.Ordinal) >= 0).OrderBy(e => e.T).ToList(); if (l.Count == 0 && Minutes(w).Count == 0) return NotKept(w, t, "which program was new");
            r.Say(l.Count == 0 ? "No program was seen going online for the first time " + On(w) + "." : "Online for the first time " + On(w) + ":"); foreach (var e in l.Take(6)) r.Say("• " + At(e.T.ToString("s", CultureInfo.InvariantCulture)) + ": " + Cut(e.Text, 150)); return r.Say(Seen(Cov(w)));
        }
        static R EventsLike(string kind, When w, string t)
        {
            var r = New("past:" + kind, w, t); r.Chips.Add(Open("changes")); var l = new List<Timeline.Ev>(); for (var d = w.From.Date; d <= w.To.Date && d <= DateTime.Today; d = d.AddDays(1)) l.AddRange(History.EventsOf(d).Where(e => e.T >= w.From && e.T <= w.To && e.Kind == kind)); if (l.Count == 0 && Minutes(w).Count == 0) return NotKept(w, t, "whether the VPN was on");
            r.Say(l.Count == 0 ? "No VPN connecting or dropping was written down " + On(w) + ". Only those two moments are kept, so I can't say whether one stayed on all along." : "The VPN " + On(w) + ":"); foreach (var e in l.OrderBy(e => e.T).Take(8)) r.Say("• " + At(e.T.ToString("s", CultureInfo.InvariantCulture)) + ": " + Cut(e.Text, 130)); return r.Say(Seen(Cov(w)));
        }
        static R SessionsAt(string app, string kind, When w, string t)
        {
            var l = Kept(app, kind, w); string what = app != "" ? Cap(app) : kind == "game" ? "Games" : kind == "call" ? "Calls" : "Programs";
            var r = New("tool:sessions", w, t); r.Chips.Add(Open("replay")); if (app != "") r.Ctx["app"] = app; if (l.Count == 0 && Minutes(w).Count == 0) return NotKept(w, t, kind == "game" ? "how long you played" : "how long it was open");
            if (l.Count == 0) return r.Say("No " + (app != "" ? "session of " + Cap(app) : kind == "game" ? "game" : kind == "call" ? "call" : "session") + " on record " + On(w) + ". One is kept when it ends, from 2 minutes up.").Say(Seen(Cov(w)));
            Func<DateTime, DateTime, double> len = (a, z) => ((z > w.To ? w.To : z) - (a < w.From ? w.From : a)).TotalMinutes; r.Say(what + " " + On(w) + ": " + Dur(l.Sum(x => len(x.A, x.Z))) + "."); foreach (var x in l.Take(6)) r.Say("• " + x.N + ": " + Clk(x.A) + " to " + Clk(x.Z) + (x.A.Date != w.From.Date || w.To - w.From > TimeSpan.FromHours(25) ? " (" + DayName(x.A) + ")" : "") + ", " + Dur(len(x.A, x.Z)));
            return r.Say(Seen(Cov(w)));
        }

        // ---------------------------------------------------------------- one program
        static R AppThen(string app, When w, string t, Monitor M, bool data)
        {
            var r = New("past:app", w, t); r.Ctx["app"] = app; r.Chips.Add(Open("replay")); bool cut; string nm = Cap(app); var h = w.At != DateTime.MinValue ? w.At.Date.AddHours(w.At.Hour) : w.From.Date.AddHours(w.From.Hour); var to = w.At != DateTime.MinValue ? w.At : w.To.AddSeconds(-1); if (Minutes(w).Count == 0) return NotKept(w, t, "how " + nm + " did");
            var l = AppHistory.Read(h, to, "", out cut).Where(c => c[1].IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0).ToList(); if (l.Count > 0) nm = Cap(l[l.Count - 1][1]);
            if (l.Count > 0) { double cpu = AppHistory.AvgCpu(l), mem = l.Select(c => AppHistory.Num(c[3])).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max(); int hrs = l.Select(c => c[0]).Distinct().Count(); r.Say(nm + " " + (w.At != DateTime.MinValue ? "on " + DayName(w.At) + ", " + Clk(h) + " to " + Clk(h.AddHours(1)) : On(w)) + ": " + Pc(cpu) + " of the processor on average, up to " + Mb(mem) + " of memory" + (w.At == DateTime.MinValue ? ", among the busiest programs in " + N(hrs) + (hrs == 1 ? " hour" : " hours") : "") + "."); }
            else r.Say(nm + " wasn't among the busiest programs " + On(w) + ", so its numbers weren't kept: only the top ones of each hour are.");
            var ss = Kept(app, "", w).Take(3).ToList(); if (ss.Count > 0) r.Say("Open: " + string.Join(", ", ss.Select(x => x.A.ToString("ddd H:mm", CultureInfo.InvariantCulture) + " to " + x.Z.ToString("ddd H:mm", CultureInfo.InvariantCulture) + (x.Agent ? " (" + x.N + ")" : ""))) + ".");
            if (Regex.IsMatch(t, @"\b(?:crash\w*|clos\w*|quit\w*|froze|freez\w*|hang\w*|hung|not respond\w*)\b", Ic))
            {
                string err; var ev = EvLog.Recent("Application", PcHealth.CrashProviders, Math.Min(720, Math.Max(1, (DateTime.Now - w.From).TotalHours)), 200, out err).Where(e => e.T >= w.From && e.T <= w.To && Regex.Match(e.Xml ?? "", @"<Data[^>]*>([^<]*)</Data>").Groups[1].Value.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(e => e.T).ToList();
                r.Text.Insert(0, err != "" ? "Windows' log of crashes couldn't be read: " + err : ev.Count == 0 ? "Windows' own log has no crash of " + nm + " " + On(w) + "." : "Windows wrote down " + Times(ev.Count) + " that " + nm + (ev.All(e => e.Id == 1002) ? " stopped answering " : " crashed or stopped answering ") + On(w) + ": " + string.Join(", ", ev.Take(4).Select(e => Clk(e.T))) + "."); r.Chips.Insert(0, Chip("Run What crashed", "run_check", Args("id", "crash", "inputs", new List<object>())));
            }
            if (data) r.Say("The data one program used isn't kept day by day; Internet traffic has it for today, 7 and 30 days."); else if (Regex.IsMatch(t, Bad, Ic)) r.Say("These are " + nm + "'s own numbers. What happened inside it, or at its servers, isn't recorded here.");
            return r.Say(Seen(Cov(w)));
        }
        static R AppNow(string app, string id, string t, Monitor M, bool trouble)
        {
            var r = New(id != "" && id.IndexOf(':') < 0 ? "problem:" + id : "past:app", null, t); r.Did.Add("app:" + app); r.Ctx["did"] = "tool:app_passport"; r.Ctx["app"] = app; r.Chips.Add(Open("procs")); string nm = Cap(app); var s = M.Latest; List<AppStat> l; lock (M.L) l = M.Apps.Where(a => a.Name.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (l.Count == 0)
            {
                var last = AppTrack.Read(DateTime.Now.AddDays(-30), app, "").LastOrDefault(); lock (M.L) if (M.Apps.Count == 0) return r.Say("The programs aren't read yet - ask again in a few seconds.");
                r.Say(nm + " isn't running now, so there is nothing to measure" + (last != null ? ". Last on record: " + AtDay(last[0]) + " to " + AtDay(last[1]) + "." : ".")); if (trouble) r.Say("Ask again while it runs" + (last != null ? ", or ask about that time: \"how was " + app + " on " + last[0].Substring(0, 10) + "\"." : ".")); return r;
            }
            double cpu = l.Where(a => !a.NoCpu).Sum(a => a.Cpu), mem = l.Sum(a => (double)a.Mem) / 1048576.0; int n = l.Sum(a => Math.Max(1, a.Count));
            r.Say(nm + " right now: " + (l.All(a => a.NoCpu) ? "processor not read" : Pc(cpu) + " of the processor") + ", " + Mb(mem) + " of memory" + (n > 1 ? ", " + N(n) + " processes" : "") + "."); if (!trouble || s == null) return r;
            var p = Culprit.Of(s); bool other = p.Named && p.App != null && p.App.Name.IndexOf(app, StringComparison.OrdinalIgnoreCase) < 0; r.Say("Around it: the processor is at " + Pc(s.Cpu) + " in all" + (other && s.Cpu >= 60 ? ", most of it " + p.Name + " (" + Pc(p.App.Cpu) + ")" : "") + ", memory " + Pc(s.Mem) + " full" + (s.Offline ? ", and this PC has no network." : double.IsNaN(s.Ping) ? "; the internet isn't measured yet." : ", ping " + N(Math.Round(s.Ping)) + " ms, lost packets " + (double.IsNaN(Loss(s)) ? "not measured yet" : Pc(Loss(s))) + "."));
            r.Say("That is what can be measured from outside " + nm + "; what happens inside it or at its servers can't."); r.Offer = Chip("Run What's wrong? (up to a minute)", "whats_wrong"); r.Chips.Insert(0, r.Offer); return r;
        }

        // ---------------------------------------------------------------- what can't be measured here
        static R CanNot(string id, string t, When w, bool past, string app, Monitor M, List<object> checks)
        {
            bool hot = Regex.IsMatch(t, @"\b(?:hot|hotter|temperatures?|heat|overheat\w*|warm|degrees|celsius)\b|\btemps?\b(?! ?(?:files?|folders?))", Ic) && !Regex.IsMatch(t, @"\b(?:outside|weather|city|room|slow\w*|lag\w*|hot ?spot)\b", Ic), gpu = Regex.IsMatch(t, @"\b(?:gpu|graphics|video card)\b", Ic);
            if (hot)
            {
                if (gpu && !past) return Act("tool:gpu_now", t, new Dictionary<string, object>(), M, checks);
                var r = New("no:temperature", w, t); r.Chips.Add(Open("hw"));
                if (past) return r.Say("Temperature isn't recorded, so I can't say how hot it was " + On(w) + ". The nearest I have for that time is how hard the PC worked: ask \"how busy was the cpu " + TimeWords(t) + "\".");
                r.Say("I can't read the temperature of the " + (Regex.IsMatch(t, @"\b(?:disk|drive|ssd)\b", Ic) ? "drive" : Regex.IsMatch(t, @"\b(?:cpu|processor)\b", Ic) ? "processor" : "PC") + ": Windows gives it only to programs with administrator rights, and AdeeboMeter never asks for them. The maker's own tool, or the BIOS, shows it.");
                r.Say("What I can read is the graphics card's temperature, where its driver gives it: ask \"how hot is my graphics card\"."); return r;
            }
            if (Regex.IsMatch(t, @"\bfans?\b", Ic) && Regex.IsMatch(t, @"\b(?:fast|speed|rpm|spin\w*|loud|noisy|noise|running|my)\b", Ic)) { var r = New("no:fans", w, t); r.Chips.Add(Open("hw")); return r.Say("I can't read the fans' speed: that needs a driver with administrator rights, which AdeeboMeter never asks for. Fans get loud when something works hard - ask \"what is using my cpu\" to see what."); }
            if (Regex.IsMatch(t, @"\bfps\b|\bframe ?rates?\b|\bframes per second\b", Ic) && !Regex.IsMatch(t, @"\b(?:what is|explain|mean)\b", Ic)) { var r = New("no:fps", w, t); r.Chips.Add(Open("gamer")); return r.Say("I can't count frames per second: that needs administrator rights. The game's own setting, Steam or Xbox Game Bar (Windows+G) shows it.").Say("What I keep for a game is how long it ran and its delay and lag spikes: ask \"how long did i play " + (past ? TimeWords(t) : "yesterday") + "\"."); }
            return null;
        }

        // ---------------------------------------------------------------- did it restart
        internal static bool Before(DateTime asked, DateTime oldest) { return asked.Date < oldest.Date; }   /* the day it begins on is in it */
        static R Restarts(When w, DateTime now, string t)
        {
            var r = New("past:restart", w, t); r.Offer = Chip("Run Blue screens and sudden restarts", "run_check", Args("id", "bsod", "inputs", new List<object>())); r.Chips.Add(r.Offer); r.Chips.Add(Open("changes")); string err; bool given = w.Given; var from = given ? w.From : now.AddDays(-7); var to = given ? w.To : now;
            var ev = EvLog.Recent("System", "EventID=6005 or EventID=6008 or EventID=1074 or EventID=41", Math.Min(24 * 90, Math.Max(24 * 30, (now - from).TotalHours + 24)), 400, out err).Where(e => e.Xml.IndexOf("EventLog'", StringComparison.Ordinal) >= 0 || e.Xml.IndexOf("EventLog\"", StringComparison.Ordinal) >= 0 || e.Xml.IndexOf("Kernel-Power", StringComparison.Ordinal) >= 0 || e.Xml.IndexOf("User32", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            var starts = ev.Where(e => e.Id == 6005).OrderByDescending(e => e.T).ToList(); if (starts.Count == 0) return r.Say(err != "" ? "Windows' log of restarts couldn't be read: " + err : "Windows' own log has no restart in the time it keeps.");
            Func<EvLog.Ev, string> how = s =>
            {
                if (ev.Any(e => (e.Id == 41 || e.Id == 6008) && Math.Abs((e.T - s.T).TotalMinutes) < 5)) return "it had gone down without shutting down: it lost power, froze or crashed";
                var a = ev.Where(e => e.Id == 1074 && e.T <= s.T && (s.T - e.T).TotalHours < 24).OrderByDescending(e => e.T).FirstOrDefault(); if (a == null) return "why isn't in the log";
                var ps = Regex.Matches(a.Xml, @"<Data[^>]*>([^<]*)</Data>").Cast<Match>().Select(x => System.Net.WebUtility.HtmlDecode(x.Groups[1].Value)).ToList(); return Low(PcEvents.Kind1074(ps.Count > 4 ? ps[4] : "")) + PcEvents.Who(ps.Count > 0 ? ps[0] : "") + " at " + Clk(a.T);
            };
            var hit = starts.Where(s => s.T >= from && s.T <= to).ToList(); Func<EvLog.Ev, string> line = s => DayName(s.T) + " " + Clk(s.T) + " - " + how(s);
            if (w.Ahead) r.Say(Cap(On(w)) + " hasn't come yet: it is " + Clk(now) + ". No restart is on record for it.");
            else if (hit.Count == 0 && given && Before(w.From, ev.Min(e => e.T))) { r.Say("I can't say: Windows' log of restarts, as far as it is read, begins on " + DayName(ev.Min(e => e.T)) + "."); return r; }
            else if (hit.Count == 0) r.Say((Regex.IsMatch(t, @"^(?:why|what)\b", Ic) ? "It didn't: Windows' own log has no restart " : "No restart in Windows' own log ") + (given ? On(w) : "in the last 7 days") + ".");
            if (hit.Count > 0) { r.Say("Windows started " + (hit.Count == 1 ? "once " : N(hit.Count) + " times ") + (given ? On(w) : "in the last 7 days") + ":"); foreach (var s in hit.Take(4)) r.Say("• " + line(s)); }
            else r.Say("The last start: " + line(starts[0]) + ".");
            return r;
        }

        // ---------------------------------------------------------------- Ctrl+K: is it English, and where does it lead
        static readonly HashSet<string> Foreign1 = new HashSet<string>(("le les un une des du est pas pourquoi comment mon ma mes mon ton votre notre je tu il elle nous vous qui quoi quel quelle avec sans dans pour sur et ou tres très lent marche " +
            "el los las una unos es está esta muy por qué que cómo como mi mis tu su con sin para donde dónde cuando lento funciona no-va " + "ich mein meine meinen ist nicht das der den dem ein eine warum wie wo wer und oder zu mit ohne sehr langsam geht kein " + "il lo gli uno è non perché perche come mio mia sono molto lento con " +
            "o os um uma não nao meu minha está muito por porque como com sem " + "het een niet waarom hoe mijn is-niet erg traag met zonder " + "benim neden nasil nasıl çok cok yavas yavaş degil değil").Split(' '), StringComparer.Ordinal);
        static readonly HashSet<string> English1 = new HashSet<string>(("the my is are was were am be a an what why how when where which who whose do does did can could should would will i me you it its this that these those to on in of for with without and or not no from at by about so too very really much many any some all " +
            "have has had get got make makes keep keeps keeps show tell give open run check find turn use uses using used something someone everything seems whether kindly there here up down off out if than then yesterday today").Split(' '), StringComparer.Ordinal);
        // a question about another time than now: the live numbers don't answer it
        internal static bool NotNow(string q) { var now = DateTime.Now; var w = WhenIn(Tidy(q), now); return Past(w, now) || w.Ahead; }
        // another language: another script, or its small words outnumber the English ones. A word this file doesn't know says nothing
        internal static bool Foreign(string q)
        {
            int letters = 0, other = 0; foreach (char ch in q ?? "") if (char.IsLetter(ch)) { letters++; if (ch >= 0x370) other++; } if (letters > 0 && other * 3 > letters) return true;
            int f = 0, e = 0; foreach (Match m in Regex.Matches((q ?? "").ToLowerInvariant(), @"[\p{L}']+")) { string x = m.Value; if (English1.Contains(x)) e++; else if (Foreign1.Contains(x) || x.Any(ch => ch >= 0xC0 && ch < 0x250)) f++; else if (x.Length > 2 && x[1] == '\'' && "ldjnsmtcq".IndexOf(x[0]) >= 0) f++; }
            return f > 0 && f > e;
        }
        // where a typed question leads, with nothing read or run: a page, a setting, a check, "ask" (an answer in words) or ""
        internal static string Leads(string q, Monitor M, List<object> checks)
        {
            string t = Tidy(q); if (t == "" || t.Length > 300) return ""; var now = DateTime.Now; var w = WhenIn(t, now); var g = Read(t, M, checks); string id = Plain(t, M, g.Intent); if (id == "" && Clear(g)) id = g.Intent; if (id.StartsWith("no:", StringComparison.Ordinal) && id != "no:hack" && g.Score < 1 && !Request(t)) id = "";
            if (id.StartsWith("act:", StringComparison.Ordinal) && (Request(t) || id == "act:whats_wrong" || id == "act:where_is_the_break" || id == "act:check_destination")) return id; if (!Request(t)) { string kn = KnownId(t, id, M); if (kn != "") return "ask:" + kn; } bool fixedOne = id.StartsWith("page:", StringComparison.Ordinal) || id.StartsWith("set:", StringComparison.Ordinal) || id.StartsWith("no:", StringComparison.Ordinal);
            var ms = MeasuresIn(t); if (!fixedOne && (Past(w, now) || w.Ahead) && (id != "" || ms.Count > 0 || Regex.IsMatch(t, Bad + "|" + RestartRe, Ic))) return "ask:now";
            if (!fixedOne && !id.StartsWith("check:", StringComparison.Ordinal) && id != "data:apps" && (ms.Count > 0 || Regex.IsMatch(t, Bad, Ic)) && Named(t, M) != "") return "ask:now";
            if (id.StartsWith("page:", StringComparison.Ordinal) || id.StartsWith("set:", StringComparison.Ordinal) || id.StartsWith("check:", StringComparison.Ordinal)) return id; return id == "" ? "" : id.IndexOf(':') < 0 && !AdeeboMeter.Ask.IsTopic(id) ? "problem:" + id : "ask:" + id;
        }
    }
}
