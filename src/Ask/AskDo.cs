// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Ask (22 Dec 2026, "try to steer the app through Ask, see how far you get, and fix everything"): plain words to what AdeeboMeter
// can do. Before this, "what happened yesterday" was answered with the assistants' manual of that question, and most of the
// checks, pages and settings were out of reach. Here a sentence is matched with knowledge/ask-do.txt (and ask.txt's problems, so
// a problem stays a problem), what it names is read out of it (a day, a program, an address, a measure), and it becomes:
//   a reading   the same question an assistant may ask (Mcp.Tools, level 1), said in a few lines with the page's numbers
//   an offer    a check or an act: nothing starts here - AskWindow's Run / Not now strip asks first (levels as before)
//   a page      opened (it only shows), or Settings at the right setting - Ask never changes a setting
//   a no        what AdeeboMeter doesn't do is said, with the nearest thing it can do
// A short line after it ("and yesterday?", "why?", "no, the hardware one") keeps the subject: the page sends back ctx, the few
// words this file gave it with the answer before. Nothing is sent and no model runs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static partial class AskDo
    {
        // ---------------------------------------------------------------- the sentence
        const RegexOptions Ic = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        static readonly string[][] Slang = {
            new[] { @"\bw(?:h)?ats?\s+(?=(?:my|the|this|using|eating|hogging|new|wrong|going|happening|up|inside|in|on|a|making|filling)\b)", "what is " }, new[] { @"\binternets\b", "internet is" }, new[] { @"\bwats\b", "what is" }, new[] { @"\bwat\b", "what" }, new[] { @"\bwhos\b", "who is" }, new[] { @"\bhows\b", "how is" }, new[] { @"\bwheres\b", "where is" }, new[] { @"\bwhens\b", "when is" },
            new[] { @"\b(what|who|how|where|when|that|there|it)'s\b", "$1 is" }, new[] { @"\bi'?m\b", "i am" }, new[] { @"\b(can|won)'?t\b|\bcannot\b", "can not" }, new[] { @"\b(do|does|did|is|are|was|has|have|would|should)n'?t\b", "$1 not" },
            new[] { @"\bni(?:te|ght)s?\b", "night" }, new[] { @"\bppl\b", "people" }, new[] { @"\brly\b", "really" }, new[] { @"\bur\b", "your" }, new[] { @"\bu\b", "you" }, new[] { @"\by(?:es)?t?da?y\b|\byesterda?y\b|\byesturday\b|\byesterdy\b", "yesterday" }, new[] { @"\bgonna\b", "going to" }, new[] { @"\bhappend\b|\bhapened\b|\bhappned\b", "happened" },
            new[] { @"\btwo(?= (?:min|hour|day|week|month))", "2" }, new[] { @"\bthree(?= (?:min|hour|day|week|month))", "3" }, new[] { @"\bfour(?= (?:min|hour|day|week|month))", "4" }, new[] { @"\bfive(?= (?:min|hour|day|week|month))", "5" }, new[] { @"\bsix(?= (?:min|hour|day|week|month))", "6" }, new[] { @"\b(?:an?|one)(?= (?:minute|min|hour|day|week|month)s? ago)", "1" }, new[] { @"\bhalf an hour(?= ago)", "30 minutes" },
            new[] { @"\bspeed ?tests?\b", "speed test" }, new[] { @"\b(please|pls|plz|thanks|thx|hey|hi|hello)\b", " " }, new[] { @"\b(super|really|totally|extremely|kinda|kind of|a bit|a little|damn|bloody|fucking|like crazy|as hell|so much|all the time)\b", " " } };
        static string Tidy(string q)
        {
            string t = (q ?? "").ToLowerInvariant().Replace('\u2019', '\'').Replace('\n', ' ').Trim();
            t = Regex.Replace(t, @"\bwhats (?=\w)", "what is ", Ic);
            foreach (var s in Slang) t = Regex.Replace(t, s[0], s[1], Ic);
            return Regex.Replace(t, @"\s+", " ").Trim(' ', '?', '!', '.', ',');
        }
        const string Host = @"(?:https?://)?(?:(?:[a-z0-9_-]+\.)+(?!(?:exe|dll|txt|log|pdf|zip|gb|mb)\b)[a-z]{2,24}|\d{1,3}(?:\.\d{1,3}){3}(?:/\d{1,2})?)(?::\d{1,5})?(?:/[^\s?,]*)?";
        internal static string HostIn(string t) { var m = Regex.Match(t, @"(?<![\w.@-])" + Host, Ic); return m.Success ? m.Value.TrimEnd('.', '/') : ""; }
        // a few names people say without ".com"
        static readonly Dictionary<string, string> Sites = new Dictionary<string, string>(StringComparer.Ordinal) { { "google", "google.com" }, { "youtube", "youtube.com" }, { "netflix", "netflix.com" }, { "facebook", "facebook.com" }, { "instagram", "instagram.com" }, { "github", "github.com" }, { "reddit", "reddit.com" }, { "amazon", "amazon.com" }, { "wikipedia", "wikipedia.org" }, { "twitch", "twitch.tv" }, { "gmail", "mail.google.com" }, { "cloudflare", "cloudflare.com" }, { "microsoft", "microsoft.com" } };
        static readonly HashSet<string> KnownApps = new HashSet<string>(("chrome edge firefox opera brave teams zoom discord slack skype whatsapp telegram spotify steam epic origin outlook excel word powerpoint onenote onedrive dropbox photoshop premiere obs vlc notepad explorer defender " +
            "claude chatgpt codex cursor copilot ollama docker node python java winword msedge valorant fortnite minecraft roblox").Split(' '), StringComparer.Ordinal);
        const string Providers = @"\b(rogers|bell|telus|shaw|videotron|cogeco|fizz|teksavvy|comcast|xfinity|verizon|at&t|spectrum|cox|t-mobile|virgin|vodafone|sky|bt|orange|starlink)\b";
        const string Mon = "(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";
        const string DateRe = @"\b(?:on )?(?:the )?(?:\d{1,2}(?:st|nd|rd|th)? (?:of )?" + Mon + "|" + Mon + @" \d{1,2}(?:st|nd|rd|th)?)\b(?:,? \d{4}\b)?";
        const string DayRe = @"\b(?:the )?day before yesterday\b|\byesterday(?: (?:morning|afternoon|evening|night))?\b|\b(?:last|over) ?night\b|\btonight\b|\bthis (?:morning|afternoon|evening|week|month|year)\b|\b(?:(?:over )?(?:the )?)(?:last|past) (?:few |couple of |one |\d+ )?(?:days?|weeks?|months?|years?|weekend|hours?|minutes?|mins?|mon|tues|wednes|thurs|fri|satur|sun)(?:day)?\b|\b(?:over |on )?the weekend\b|\b(?:on )?(?:mon|tues|wednes|thurs|fri|satur|sun)day(?:'?s)?(?: (?:morning|afternoon|evening|night)(?:'?s)?)?\b|\b\d{4}-\d\d-\d\d\b|\b\d+ (?:minutes?|mins?|hours?|days?|weeks?) ago\b|" + DateRe + @"|\b(?:on )?the \d{1,2}(?:st|nd|rd|th)\b|\btoday\b";
        const string ClockRe = @"\b(?:(?:at|around|about|by|since) )?(\d{1,2})(?::(\d\d))? ?(am|pm)\b|\b(?:at|around|about) (\d{1,2})(?::(\d\d))?\b(?! ?(?:%|ms|mb|gb|kb|percent|degrees|times|minutes|hours|days))|\b(\d{1,2}):(\d\d)\b|\b(?:at |around )?(noon|midday|midnight)\b";
        internal static string AppIn(string t, Monitor M)
        {
            var ws = Regex.Matches(t, @"[a-z][a-z0-9+_-]{2,}").Cast<Match>().Select(m => m.Value).ToList();
            foreach (var w in ws) if (KnownApps.Contains(w)) return w;
            if (M == null) return "";
            HashSet<string> run; lock (M.L) run = new HashSet<string>(M.Apps.Select(a => a.Name.ToLowerInvariant()));
            foreach (var w in ws) if (w.Length >= 4 && run.Contains(w) && !Common.Contains(w)) return w;
            return "";
        }
        static readonly HashSet<string> Common = new HashSet<string>("it this that them one app program my pc computer system memory registry windows services service search idle start home code phone widgets settings network internet host time calculator store update speed test ping check drive disk".Split(' '), StringComparer.Ordinal);

        internal sealed class When { public string Arg = "", Say = "", Period = ""; public double Hours = double.NaN; public int Days = 1; public bool Given; public DateTime Day = DateTime.MinValue;
            public DateTime From = DateTime.MinValue, To = DateTime.MinValue, At = DateTime.MinValue; public bool Span, Ahead; }   /* From - To: the time asked about (AskGate); At: a clock time; Span: "the last 7 days"; Ahead: still to come */
        static string Iso(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        // the day or time a sentence names, as what_happened, compare and the "days" of the other questions take it
        internal static When WhenIn(string t, DateTime now)
        {
            var w = new When(); var m = Regex.Match(t, DayRe, Ic); string d = m.Success ? m.Value.Trim() : "";
            Action<DateTime, string> day = (x, say) => { w.Given = true; w.Day = x.Date; w.Arg = Iso(x); w.Say = say + " (" + x.ToString("ddd d MMM", CultureInfo.InvariantCulture) + ")"; w.Days = Math.Max(1, (int)(now.Date - x.Date).TotalDays + 1); };
            Action<int, string, string> span = (n, say, per) => { w.Given = true; w.Days = n; w.Period = per; w.Say = say; int k = Math.Min(7, n); w.Arg = Iso(now.Date.AddDays(1 - k)); w.Hours = k * 24; if (n > 7) w.Say = say + " - here the last 7 days, the longest one answer covers"; };
            var num = Regex.Match(d, @"\d+"); int nn = num.Success && num.Length < 5 ? int.Parse(num.Value, CultureInfo.InvariantCulture) : d.Contains("couple") ? 2 : d.Contains("few") ? 3 : 1;
            DateTime iso;
            if (d == "") { }
            else if (d.Contains("before yesterday")) day(now.Date.AddDays(-2), "The day before yesterday");
            else if (d.StartsWith("yesterday", StringComparison.Ordinal)) { day(now.Date.AddDays(-1), "Yesterday"); w.Period = "yesterday"; if (d.EndsWith("evening", StringComparison.Ordinal) || d.EndsWith("night", StringComparison.Ordinal)) { w.Arg += " 21:00"; w.Hours = 6; w.Say += ", 18:00 to midnight"; } else if (d.EndsWith("morning", StringComparison.Ordinal)) { w.Arg += " 09:00"; w.Hours = 6; w.Say += ", 6:00 to noon"; } else if (d.EndsWith("afternoon", StringComparison.Ordinal)) { w.Arg += " 15:00"; w.Hours = 6; w.Say += ", noon to 18:00"; } }
            else if (Regex.IsMatch(d, "^(?:last|over) ?night$|^tonight$")) { w.Given = true; w.Arg = d == "tonight" ? "today" : "last_night"; w.Say = d == "tonight" ? "Today" : "Last night (18:00 to 6:00)"; w.Days = d == "tonight" ? 1 : 2; w.Period = d == "tonight" ? "today" : "yesterday"; }
            else if (d == "this morning") { day(now.Date, "This morning"); w.Arg += " 09:00"; w.Hours = 6; w.Say += ", 6:00 to noon"; w.Period = "today"; if (now.Hour < 7) { w.Arg = "today"; w.Hours = double.NaN; w.Say = "Today so far"; } }
            else if (d == "today" || d == "this afternoon" || d == "this evening") { w.Given = true; w.Arg = "today"; w.Say = "Today so far"; w.Period = "today"; w.Day = now.Date; }
            else if (DateTime.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out iso)) day(iso, "That day");
            else if (Regex.IsMatch(d, @"(?:hours?|minutes?|mins?) ago$")) { w.Given = true; w.Arg = "today"; w.Period = "today"; w.At = now.AddMinutes(-(d.Contains("hour") ? 60 : 1) * (double)Math.Min(nn, 9999)); w.Day = w.At.Date; w.Say = "Around " + w.At.ToString("H:mm, ddd d MMM", CultureInfo.InvariantCulture); }
            else if (Regex.IsMatch(d, @"^(?:on )?the \d{1,2}(?:st|nd|rd|th)$")) { var x = now.Date; for (int i = 0; i < 62 && x.Day != nn; i++) x = x.AddDays(-1); if (x.Day == nn) day(x, "That day"); }
            else if (Regex.IsMatch(d, "^" + DateRe + "$", Ic)) { DateTime x; if (DateOf(d, now, out x)) day(x, "That day"); }
            else if (d.EndsWith("days ago", StringComparison.Ordinal) || d.EndsWith("day ago", StringComparison.Ordinal)) { if (nn <= 366) day(now.Date.AddDays(-nn), nn + " days ago"); }
            else if (d.EndsWith("ago", StringComparison.Ordinal)) { if (nn <= 52) day(now.Date.AddDays(-7 * nn), nn + (nn == 1 ? " week" : " weeks") + " ago"); }
            else if (d.Contains("weekend")) { int back = ((int)now.DayOfWeek + 1) % 7; if (back == 0) back = 7; day(now.Date.AddDays(now.DayOfWeek == DayOfWeek.Sunday ? -1 : -back), "The weekend"); w.Hours = 48; }
            else if (Regex.IsMatch(d, "(mon|tues|wednes|thurs|fri|satur|sun)day"))
            {
                string nm = Regex.Match(d, "(mon|tues|wednes|thurs|fri|satur|sun)day").Value; var x = now.Date.AddDays(-1);
                while (!string.Equals(x.DayOfWeek.ToString(), nm, StringComparison.OrdinalIgnoreCase)) x = x.AddDays(-1);
                day(x, char.ToUpperInvariant(nm[0]) + nm.Substring(1));
            }
            else if (Regex.IsMatch(d, "hour|min")) { w.Given = true; w.Arg = "today"; w.Period = "today"; bool h1 = d.Contains("hour"); w.Say = "The last " + (h1 ? nn == 1 ? "hour" : nn + " hours" : nn == 1 ? "minute" : nn + " minutes"); w.From = now.AddMinutes(-(h1 ? 60 : 1) * (double)Math.Min(nn, 9999)); w.To = now; }
            else if (d.Contains("week")) span(7 * Math.Max(1, nn), nn > 1 ? "The last " + nn + " weeks" : "The last 7 days", nn > 1 ? "month" : "week");
            else if (d.Contains("month")) span(30 * Math.Max(1, nn), nn > 1 ? "The last " + nn + " months" : "The last 30 days", nn > 1 ? "year" : "month");
            else if (d.Contains("year")) span(365, "The last year", "year");
            else if (d.Contains("day")) span(Math.Max(1, nn), "The last " + nn + " days", nn <= 1 ? "today" : nn <= 7 ? "week" : "month");
            Times(t, d, w, now);
            return w;
        }
        internal static string MetricIn(string t)
        {
            return Regex.IsMatch(t, @"\b(cpu|processor)\b", Ic) ? "cpu" : Regex.IsMatch(t, @"\b(ram|memory)\b", Ic) ? "memory" : Regex.IsMatch(t, @"\b(loss|lost|losing|packets?)\b", Ic) ? "loss" : Regex.IsMatch(t, @"\brouter\b", Ic) ? "router"
                : Regex.IsMatch(t, @"\b(disk|drive)\b", Ic) ? "disk" : Regex.IsMatch(t, @"\bjitter\b", Ic) ? "jitter" : Regex.IsMatch(t, @"\bupload\w*\b", Ic) && !Regex.IsMatch(t, @"\bdownload\w*\b", Ic) ? "up" : Regex.IsMatch(t, @"\b(download\w*|traffic|data)\b", Ic) ? "down" : Regex.IsMatch(t, @"\b(ping|latency|internet|net|connection|wi-?fi|delay)\b", Ic) ? "internet" : "";
        }

        // ---------------------------------------------------------------- the meaning: the examples, matched as the problems are
        static AdeeboMeter.Ask.Model model; static readonly object k = new object(); static int titled;
        static Dictionary<string, string> exact = new Dictionary<string, string>(); static Dictionary<string, List<HashSet<string>>> said = new Dictionary<string, List<HashSet<string>>>();   /* the examples whole, little words and all: "what starts with windows" and "start with windows" are not the same */
        static string Tokens(string t, Monitor M, string app, bool dayToo)
        {
            t = Regex.Replace(t, @"(?<![\w.@-])" + Host, " hostname ", Ic); if (dayToo) t = Regex.Replace(t, DayRe, " dayword ", Ic);
            t = Regex.Replace(t, Providers, "provider", Ic); if (app != "") t = Regex.Replace(t, @"\b" + Regex.Escape(app) + @"\b", " appname ", Ic); return t;
        }
        static AdeeboMeter.Ask.Model Model(List<object> checks)
        {
            lock (k)
            {
                int n = checks == null ? 0 : checks.Count;
                if (model != null && (titled > 0 || n == 0)) return model;
                /* the same sentence under two ids is a tie, and a tie is no answer: ask-do.txt's own lines win over ask.txt's and a check's title */
                var mine = new HashSet<string>((Knowledge.RawText("ask-do") ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != "" && l[0] != '#' && l[0] != '=').Select(Tidy)); bool own = false;
                var sb = new StringBuilder(); string cur = "";
                foreach (var l0 in ((Knowledge.RawText("ask") ?? "") + "\n#own\n" + (Knowledge.RawText("ask-do") ?? "")).Split('\n'))
                {
                    string l = l0.Trim(); if (l == "#own") own = true; if (l == "" || l[0] == '#') continue;
                    if (l[0] == '=') { cur = l; sb.Append(l).Append('\n'); continue; }
                    if (l[0] != '~' && !own && mine.Contains(Tidy(l))) continue;
                    sb.Append(l[0] == '~' ? l : Tidy(l)).Append('\n');
                }
                foreach (var c in (checks ?? new List<object>()).OfType<Dictionary<string, object>>()) if (!mine.Contains(Regex.Replace(Tidy(S(c, "title")), @"\([^)]*\)", " ").Trim())) sb.Append("=? check:").Append(S(c, "id")).Append('\n').Append(Regex.Replace(Tidy(S(c, "title")), @"\([^)]*\)", " ")).Append('\n');
                var ex = new Dictionary<string, string>(StringComparer.Ordinal); var sa = new Dictionary<string, List<HashSet<string>>>(StringComparer.Ordinal); cur = "";
                foreach (var l in sb.ToString().Split('\n'))
                {
                    if (l == "" || l[0] == '~') continue; if (l[0] == '=') { cur = l.TrimStart('=', '?').Trim(); continue; }
                    ex[l] = cur; List<HashSet<string>> z; if (!sa.TryGetValue(cur, out z)) sa[cur] = z = new List<HashSet<string>>(); z.Add(new HashSet<string>(l.Split(' ')));
                }
                exact = ex; said = sa; titled = n; return model = AdeeboMeter.Ask.Build(sb.ToString());
            }
        }
        internal static IEnumerable<string> Ids() { return (Knowledge.RawText("ask-do") ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("=?", StringComparison.Ordinal)).Select(l => l.Substring(2).Trim()).Distinct(); }
        // a setting's name as Settings shows it: only those named in ask-do.txt may be opened from here
        internal static bool SettingKnown(string label) { return Ids().Contains("set:" + label); }
        // what a sentence asks for: an id of ask-do.txt, a problem or an app question of ask.txt, or "" - with how sure
        internal static AdeeboMeter.Ask.Guess Read(string q, Monitor M, List<object> checks)
        {
            string t = Tidy(q); var m = Model(checks); string app = AppIn(t, M); AdeeboMeter.Ask.Guess best = null; var site = Sites.Keys.FirstOrDefault(x => Regex.IsMatch(t, @"\b" + x + @"\b"));
            var forms = new List<string> { t, Tokens(t, M, app, false), Tokens(t, M, app, true) }; if (site != null) forms.Add(Tokens(Regex.Replace(t, @"\b" + site + @"\b", "hostname"), M, "", true));
            foreach (var f in forms.Distinct()) { string id; if (exact.TryGetValue(Regex.Replace(f, @"\s+", " ").Trim(), out id)) return new AdeeboMeter.Ask.Guess { Intent = id, Score = 1 }; }
            foreach (var f0 in forms.Distinct())
            {
                string f = f0;
                var g = AdeeboMeter.Ask.Understand(f, m); if (g.Intent == "" || !g.English) continue;
                if (g.Score >= 0.45 && !Clear(g))
                {
                    /* two ids as near as each other: the one whose example shares more of the whole sentence; still equal, a problem's live numbers before a check of it */
                    double a = Like(f, g.Intent), b = Like(f, g.Next); bool pa = Problem(g.Intent), pb = Problem(g.Next);
                    if (b > a + 0.12 || (Math.Abs(a - b) <= 0.12 && pb && !pa)) { string x = g.Intent; g.Intent = g.Next; g.Next = x; g.Second = g.Score - 0.06; }
                    else if (a > b + 0.12 || (Math.Abs(a - b) <= 0.12 && pa && !pb)) g.Second = g.Score - 0.06;
                }
                /* the clearest reading wins: a high score with nothing else near it */
                if (best == null || g.Score + Math.Min(0.15, g.Score - g.Second) > best.Score + Math.Min(0.15, best.Score - best.Second)) best = g;
            }
            /* "it's really bad today, what is going on": now, not a story of the day - the problem's live numbers answer */
            if (best != null && best.Intent == "tool:what_happened" && Regex.IsMatch(t, @"\b(?:slow|bad|lag\w*|drop\w*|broken|terrible|awful|down|dying|frozen|stuck)\b", Ic) && (Regex.IsMatch(t, @"\b(?:is|are|keeps?|now|going on)\b", Ic) || !Regex.IsMatch(t, @"\b(?:was|were|did|happened|broke|went)\b", Ic)) && Regex.Matches(t, DayRe, Ic).Cast<Match>().All(x => x.Value == "today" || x.Value == "tonight"))
            { var p = AdeeboMeter.Ask.Understand(Regex.Replace(t, DayRe + @"|\bwhat is (?:going on|happening|wrong)\b", " ", Ic)); if (p.Score >= 0.4 && !AdeeboMeter.Ask.IsTopic(p.Intent)) { p.Next = ""; p.Second = 0; return p; } }
            return best ?? new AdeeboMeter.Ask.Guess();
        }
        static double Like(string f, string id)
        {
            List<HashSet<string>> z; if (!said.TryGetValue(id, out z)) return 0; var w = new HashSet<string>(f.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            return z.Max(e => { double n = e.Count(w.Contains); return n / (w.Count + e.Count - n); });
        }
        static bool Problem(string id) { return id != "" && id.IndexOf(':') < 0 && !AdeeboMeter.Ask.IsTopic(id) && said.ContainsKey(id) && id.IndexOf('_') < 0; }
        // two readings that end at much the same answer don't cancel each other
        static readonly string[][] Kin = { new[] { "tool:what_happened", "tool:incidents", "tool:away_summary" }, new[] { "top:apps", "tool:status", "check:pcwhy" }, new[] { "tool:differences", "check:changed", "tool:what_happened" }, new[] { "tool:parts", "check:battery" }, new[] { "check:letter", "check:ispreport" }, new[] { "check:aiwhy", "feat_aiwhy" }, new[] { "check:crash", "check:bsod" }, new[] { "tool:security_events", "check:pcsecure" } };
        static bool Alike(string a, string b) { return Kin.Any(x => Array.IndexOf(x, a) >= 0 && Array.IndexOf(x, b) >= 0) || (b != "" && a.IndexOf(':') < 0 && b.IndexOf(':') < 0 && !AdeeboMeter.Ask.IsTopic(a) && !AdeeboMeter.Ask.IsTopic(b)); }
        internal static bool Clear(AdeeboMeter.Ask.Guess g) { double d = Alike(g.Intent, g.Next) ? 0.1 : g.Score - g.Second; return g.Intent != "" && (g.Known >= 0.7 || g.Score >= 0.65) && (g.Score >= 0.6 && d >= 0.02 || g.Score >= 0.48 && d >= 0.05 || g.Score >= 0.4 && d >= 0.1); }

        // ---------------------------------------------------------------- the answer
        sealed class R
        {
            public readonly List<string> Did = new List<string>(), Text = new List<string>(); public readonly List<object> Chips = new List<object>(); public Dictionary<string, object> Offer, Ctx = new Dictionary<string, object>(); public bool Go, Keep; public string Problem = "";
            public R Say(string s) { if (!string.IsNullOrEmpty(s)) Text.Add(s); return this; }
            public Dictionary<string, object> Out()
            {
                var d = new Dictionary<string, object> { { "text", string.Join("\n", Text) }, { "chips", Chips }, { "did", Did.Cast<object>().ToList() }, { "ctx", Json.Write(Ctx) }, { "go", Go }, { "keep", Keep } };
                if (Offer != null) d["offer"] = Offer; if (Problem != "") d["problem"] = Problem; return d;
            }
        }
        static Dictionary<string, object> Chip(string label, string call, Dictionary<string, object> args = null) { var d = new Dictionary<string, object> { { "label", label }, { "call", call } }; if (args != null) d["args"] = args; return d; }
        static Dictionary<string, object> Args(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }
        static string PageName(string id) { return id == "settings" ? "Settings" : FullView.PageNames().Where(p => p.Key == id).Select(p => id == "sumsec" ? "My Security" : p.Value[0]).FirstOrDefault() ?? id; }
        static Dictionary<string, object> Open(string id) { return Chip("Open " + PageName(id), "open:" + id); }
        static string S(Dictionary<string, object> d, string key) { object v; return d != null && d.TryGetValue(key, out v) && v != null ? v is double ? N((double)v) : v is bool ? ((bool)v ? "yes" : "no") : v as string ?? "" : ""; }
        static double D(Dictionary<string, object> d, string key) { object v; return d != null && d.TryGetValue(key, out v) && v is double ? (double)v : double.NaN; }
        static List<object> Lst(Dictionary<string, object> d, string key) { object v; return d != null && d.TryGetValue(key, out v) ? v as List<object> ?? new List<object>() : new List<object>(); }
        static Dictionary<string, object> Obj(Dictionary<string, object> d, string key) { object v; return d != null && d.TryGetValue(key, out v) ? v as Dictionary<string, object> : null; }
        static List<Dictionary<string, object>> Rows(Dictionary<string, object> d, string key) { return Lst(d, key).OfType<Dictionary<string, object>>().ToList(); }
        static string N(double v) { return double.IsNaN(v) ? "not measured" : v.ToString(Math.Abs(v) < 10 && v != Math.Floor(v) ? "0.0" : "#,0", CultureInfo.InvariantCulture); }
        static string Pc(double v) { return double.IsNaN(v) ? "not measured" : N(Math.Round(v, 1)) + "%"; }
        static string Mb(double mb) { return double.IsNaN(mb) ? "not measured" : mb >= 1024 ? (mb / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB" : N(Math.Round(mb)) + " MB"; }
        static string Low(string s) { return string.IsNullOrEmpty(s) ? "" : char.ToLowerInvariant(s[0]) + s.Substring(1); }
        static string Cut(string s, int n) { return Draw.Trunc(s ?? "", n); }
        // whole sentences while they fit ("... downloads. Pick the …" was cut in the middle of the next one)
        internal static string CutAtEnd(string s, int n) { s = s ?? ""; if (s.Length <= n) return s; int at = s.LastIndexOf(". ", n - 1, StringComparison.Ordinal); return at >= 50 ? s.Substring(0, at + 1) : Cut(s, n); }
        static string Times(double n) { return n == 1 ? "once" : N(n) + " times"; }

        [ThreadStatic] static string chat;   /* this chat's answers so far, for "you said ..." */
        // null: nothing here for it (MindBot has it, as before)
        internal static Dictionary<string, object> Answer(string q, string ctx, Monitor M, List<object> checks, string lastCall = "", string said = "")
        {
            chat = said ?? ""; if (string.IsNullOrWhiteSpace(q) || q.Length > 300 || Is(Tidy(q), ProviderAsk) && (M == null || string.IsNullOrEmpty(M.Isp))) return null;
            Dictionary<string, object> c = null; if (!string.IsNullOrEmpty(ctx) && ctx.Length < 4000) try { c = Json.ParseWhole(ctx) as Dictionary<string, object>; } catch (FormatException) { }
            var r = Turn(Tidy(q), c ?? new Dictionary<string, object>(), M, checks, lastCall ?? "", 0); if (r != null) { var o = r.Out(); o["covers"] = (r.Problem != "" || r.Did.Count == 0 ? new List<string> { r.Problem ?? "" } : r.Did.Where((x, i) => i == 0 || !x.StartsWith("no:", StringComparison.Ordinal))).SelectMany(x => Took(Tidy(q), x, M, checks)).Distinct().ToList();   /* (an answer to two things at once took in both; "I can't read that" took in nothing) */ if (Strange(q, M, checks, r.Problem != "" ? "" : r.Did.FirstOrDefault() ?? "")) o["strange"] = true; return o; }
            return null;
        }
        // one check by its id, whatever Ask itself made of the sentence: MindBot found it by what the Toolbox says of it (FullView.AskAbout). A calculator works it out at once where the sentence has all it takes; any other check is offered. null: it isn't one of them
        internal static Dictionary<string, object> Use(string id, string q, Monitor M, List<object> checks)
        {
            string t = Tidy(q); if (string.IsNullOrWhiteSpace(q) || q.Length > 300) return null; var def = (checks ?? new List<object>()).OfType<Dictionary<string, object>>().FirstOrDefault(x => S(x, "id") == id); if (def == null) return null;
            List<string> took = new List<string>(), taken = new List<string>(); string[] boxes; var rows = FullView.AskSum(id, q, took, taken, out boxes); if (taken.Count > 1) rows = null;   /* two choices nobody made: that is no answer yet, the tool is offered with what was said filled in */ var r = new R(); r.Did.Add((rows != null ? "sum:" : "check:") + id); r.Ctx = Args("did", "check:" + id, "q", Cut(t, 200));
            if (rows != null)
            {
                foreach (var l in rows) r.Say(l); if (taken.Count > 0) r.Say("Not said, so taken as usual: " + string.Join(", ", taken.Select(Low)) + ".");
                r.Offer = Chip("Open " + S(def, "title").TrimEnd('?', ' '), "run_check", Args("id", id, "inputs", boxes.Cast<object>().ToList())); r.Chips.Add(r.Offer);
            }
            else if (boxes != null && boxes.Any(x => x != "")) { var args = Args("id", id, "inputs", boxes.Cast<object>().ToList()); string title = S(def, "title"); r.Offer = Chip("Run " + title.TrimEnd('?', ' '), "run_check", args); r.Chips.Add(r.Offer); r.Say(title.TrimEnd('?') + " with " + string.Join(", ", took) + ".").Say("It starts when you press Run."); }
            else if (Check(id, t, r, M, checks, "") == null) return null;
            var o = r.Out(); o["covers"] = new List<object> { S(def, "title"), string.Join(", ", took) }; return o;
        }
        // words its examples never had, or a sentence hardly like any example of what it was taken for: MindBot reads the sentence first, and what is about the person, the talk or the world is its to answer (ask/adeeboask.js)
        static bool Strange(string q, Monitor M, List<object> checks, string id)
        {
            string t = Tidy(q), f = Regex.Replace(Tokens(t, M, AppIn(t, M), true), @"\s+", " ").Trim(); var m = Model(checks); if (id == "data:apps" && BareData(t)) return false;
            return AdeeboMeter.Ask.Strange(f, m) || said.ContainsKey(id) && Like(f, id) < 0.34;
        }
        // what it took the sentence for, in words: the examples most like it, the check's own title, and the day, program and address it read out of it. MindBot counts by these how much of the sentence was taken in, and its judge holds the answer against the others by that (Host.hear): a word that is in none of them wasn't understood here
        static List<object> Took(string t, string id, Monitor M, List<object> checks)
        {
            var l = new List<object>(); if (id == "cancel" || id == "undo" || id == "why") { l.Add(t); return l; } Model(checks); string app = AppIn(t, M), host = HostIn(t), f = Regex.Replace(Tokens(t, M, app, true), @"\s+", " ").Trim(); var w = new HashSet<string>(f.Split(' '));
            string asks = id.StartsWith("need:", StringComparison.Ordinal) ? "check:" + id.Substring(5) : id;
            var near = exact.Where(x => x.Value == asks).Select(x => x.Key).OrderByDescending(x => { var e = x.Split(' '); double n = e.Count(w.Contains); return n / (w.Count + e.Length - n); }).ThenBy(x => x, StringComparer.Ordinal).Take(3);
            foreach (var x in near) l.Add(x.Replace("dayword", "").Replace("appname", app).Replace("hostname", host).Trim());
            if (asks.StartsWith("check:", StringComparison.Ordinal)) foreach (var c in (checks ?? new List<object>()).OfType<Dictionary<string, object>>()) if (S(c, "id") == asks.Substring(6)) l.Add(S(c, "title"));
            /* a reading found by its own rule, not by examples: its name, the measures and the times it read; what something is, and what AdeeboMeter is, is the whole sentence */
            if (l.Count == 0) { int cut = id.IndexOf(':'); string kind = cut > 0 ? id.Substring(0, cut) : ""; if (kind == "def" || kind == "about") l.Add(t); else { l.Add(id.Substring(cut + 1)); foreach (Match x in Regex.Matches(t, @"[a-z][a-z-]+")) if (MetricIn(x.Value) != "") l.Add(x.Value); foreach (Match x in Regex.Matches(t, DayRe + "|" + ClockRe, Ic)) l.Add(x.Value); if (app != "") l.Add(app); } }
            if (asks.StartsWith("page:", StringComparison.Ordinal)) l.Add("open show " + PageName(asks.Substring(5))); if (TakesTime.Contains(asks)) { foreach (Match m in Regex.Matches(t, DayRe + "|" + ClockRe, Ic)) l.Add(m.Value); }
            return l;
        }
        static readonly Regex Cancel = new Regex(@"^(?:(?:no|nope|nah|wait|stop|oh)[ ,]*)*(?:no|nope|nah|never ?mind|cancel(?: (?:it|that))?|stop(?: (?:it|that))?|forget (?:it|that)|do not|do not do (?:it|that)|not now|leave it|wait|(?:please )?(?:stop|cancel|abort|end) (?:it|that|this|(?:(?:the|this|that|my|your) )?(?:running )?(?:check|checks|checkup|test|tests|speed ?test|diagnosis|scan|measurement|run))(?: (?:now|please|running))?|stop (?:running|checking|testing|measuring)(?: (?:it|that|now|please))?)$", Ic);
        static readonly Regex Fix = new Regex(@"^(?:(?:no|nope|nah|sorry|actually|wait|oops|oh|not that|hold on|i mean|i meant|make that|rather)[ ,]+)+(?=\S)", Ic);
        static readonly Regex More = new Regex(@"^(?:and|what about|how about|same for|same but|ok and|also|then|compared (?:to|with)|versus|vs|with|on|for)\b[ ,]*(?:also |then |what about |how about |for |on |the |my |about )*", Ic);

        static R Turn(string t, Dictionary<string, object> c, Monitor M, List<object> checks, string lastCall, int depth)
        {
            string was = S(c, "did"); int words = t.Split(' ').Length;
            if (words <= 7)
            {
                if (Cancel.IsMatch(t)) { var r = new R(); r.Did.Add("cancel"); return r.Say("Okay, nothing more was started."); }
                if (Regex.IsMatch(t, @"^(?:undo(?: (?:it|that|this))?|put it back|take that back|revert(?: it)?|i want to undo (?:it|that))$", Ic)) return Undo(lastCall);
            }
            // "no, the hardware one", "sorry, i meant storage", "no, ping my router instead"
            var fix = Fix.Match(t);
            if (fix.Success && depth == 0)
            {
                string rest = Regex.Replace(t.Substring(fix.Length), @"\s*\b(?:instead|please)$", "", Ic).Trim(); if (rest == "") return null;
                string pg = PageIn(rest, true); if (pg != "" && (was.StartsWith("page:", StringComparison.Ordinal) || Regex.IsMatch(rest, @"\b(?:page|one)$", Ic))) return OpenPage(pg);
                return Turn(rest, c, M, checks, lastCall, 1) ?? (pg != "" ? OpenPage(pg) : null);
            }
            { var aside = MoreOf(t, was, c, M) ?? GamePing(t, M) ?? Steps(t, M) ?? PageMeaning(t); if (aside != null) return aside; if (MoreAsk.IsMatch(t)) return null; }
            if (depth == 0) { var sd = Told(t, chat ?? "", c, M, checks) ?? Normal(t, was, c, M); if (sd != null) return sd; }
            if (was != "" && words <= 9) { var f = Same(t, was, c, M, checks, depth) ?? Follow(t, was, c, M, checks); if (f != null) return f; }
            // "open ...": a page by its own name
            var op = Regex.Match(t, @"^(?:can you |could you |i want (?:to )?(?:see )?|let me see |i need )?(?:open|show(?: me)?|go to|take me to|bring (?:me to|up)|switch to|jump to|where is|where do i find|where are|launch|see|the)?\s*(?:up )?(?:the |my |your )*(.+)$", Ic);
            bool verb = Regex.IsMatch(t, @"^(?:can you |could you )?(?:open|show|go to|take me to|bring (?:me to|up)|switch to|jump to|where is|where are|where do i find|i want|let me see|launch)\b", Ic);
            if (op.Success) { string pg = PageIn(op.Groups[1].Value, verb || Regex.IsMatch(t, @"\b(?:page|tab|screen)$", Ic)); if (pg != "" && (verb || Regex.IsMatch(t, @"\b(?:page|tab|screen)$", Ic))) return OpenPage(pg); }

            var g = Read(t, M, checks); string plain = Plain(t, M, g.Intent); string id0 = plain != "" ? plain : Clear(g) ? g.Intent : "";
            if (id0.StartsWith("no:", StringComparison.Ordinal) && id0 != "no:hack" && g.Score < 1 && !Request(t)) id0 = "";   /* a question, not a request: "I can't change that" is no answer to it */
            R one = Known(t, id0, c, was, M, checks, depth) ?? Gate(id0, t, M, checks) ?? Cover(id0 != "" ? Act(id0, t, c, M, checks) : null, t, M);
            // two things at once: each half must stand on its own, and the whole must not be the better reading
            if (depth == 0 && words >= 5)
                foreach (Match j in Regex.Matches(t, @",? (?:and then|and also|and|then|also|plus)\b |,? or (?=(?:is|are|was|were|does|do|did|has|have) )|, |; ", Ic))
                {
                    string a = t.Substring(0, j.Index).Trim(), b = t.Substring(j.Index + j.Length).Trim(); if (a.Split(' ').Length < 2 || b.Split(' ').Length < 2) continue;
                    var ra = Turn(a, new Dictionary<string, object>(), M, checks, "", 2); if (ra == null || ra.Problem != "" || ra.Did.Contains("cancel") || ra.Did[0].StartsWith("need:", StringComparison.Ordinal)) continue;
                    var rb = Turn(b, ra.Ctx, M, checks, "", 2); if (rb == null || rb.Problem != "" || rb.Did.Contains("cancel") || rb.Did[0] == ra.Did[0] && S(rb.Ctx, "metric") == S(ra.Ctx, "metric")) continue;
                    return Both(ra, rb);
                }
            if (depth == 0 && one != null) Left(one, t, M, checks);
            if (one != null) return one;
            /* "open notepad": only AdeeboMeter's own pages open from here */
            if (depth == 0 && Regex.IsMatch(t, @"^(?:can you |could you )?(?:open|launch|start(?! with)|go to|take me to) \S+(?: \S+){0,2}$", Ic) && HostIn(t) == "") { var r = new R(); r.Did.Add("no:open"); r.Chips.Add(Open("toolbox")); return r.Say("I can't open that: only AdeeboMeter's own pages open from here - Today, Your Wi-Fi, What's running, Internet traffic, Hardware, GPU, My storage, My Security, My Apps, History, Toolbox, Settings..."); }
            return null;
        }
        // nothing in it but the data this PC used, and when
        static bool BareData(string t) { return Regex.IsMatch(t, @"\b(?:data|traffic|internet)\b", Ic) && Regex.Replace(Regex.Replace(t, DayRe, " ", Ic), @"\b(?:the|my|of|for|in|from|over|all|total|data|traffic|internet|us(?:e|age|ed)|history|records?|what|is|was|show|me)\b", " ", Ic).Trim() == ""; }
        // what the words themselves settle, whatever the nearest example is
        static string Plain(string t, Monitor M, string near)
        {
            if (Regex.IsMatch(t, @"\b(?:hack|crack|break into|spy on|steal)\b", Ic) && Regex.IsMatch(t, @"\b(?:wi-?fi|network|password|account|phone|computer|pc|neighbou?rs?|someone|somebody)\b", Ic) && !Regex.IsMatch(t, @"^(?:is|am|was|did|has|have|can|could) (?:any|some|my|i|they|he|she|it)|\bmy\b(?! neighbou?r)", Ic)) return "no:hack";
            if (Regex.IsMatch(t, @"^(?:can you |could you )?(?:note|write|jot|log|mark)(?: this| it)? (?:down )?that ", Ic) || Regex.IsMatch(t, @"^(?:can you |could you )?(?:make|add|put|leave) (?:a )?(?:note|mark)\b", Ic)) return "act:mark_timeline";
            if (Regex.IsMatch(t, @"\b(?:chat ?gpt|claude|cursor|copilot|gemini|codex)\b", Ic) && Regex.IsMatch(t, @"\b(?:set up|setup|hook|connect|link|plug|pair) ", Ic)) return "connect";
            if (Regex.IsMatch(t, @"\bwhat (?:is|are) (?:my )?(?:claude|codex|cursor|copilot|ollama|ai agents?|agents?)\b.*\b(?:doing|running|working)\b", Ic) && !Regex.IsMatch(t, DayRe, Ic)) return "tool:agents";
            if (HostIn(t) != "" && Regex.IsMatch(t, @"\b(?:cert|certs|certificate|ssl|tls)\b", Ic)) return "check:https";
            bool uses = Regex.IsMatch(t, @"\b(?:us(?:e|es|ed|ing|age)|eat\w*|hog\w*|tak(?:e|es|ing)|burn\w*|fill\w*)\b", Ic), who = Regex.IsMatch(t, @"\b(?:what|which|who|how much|biggest|top)\b", Ic), data = Regex.IsMatch(t, @"\b(?:data|bandwidth|gigabytes|internet)\b", Ic); string m = MetricIn(t);
            if (uses && who && Regex.IsMatch(t, @"\b(?:vram|gpu|graphics)\b", Ic) && !near.StartsWith("check:", StringComparison.Ordinal) | near == "check:growth") return "tool:gpu_now";
            if (uses && data && AppIn(t, M) != "" && m != "cpu" && m != "memory") return "data:apps";
            /* "last month data", "my data history of this week", "how much data did I use last month": more than a day of it is what Windows counted per program, not how it is now and not a calculator of it */
            if (data && near != "data:apps" && m == "down") { var w = WhenIn(t, DateTime.Now); if (w.Given && !w.Ahead && w.Days > 1 && w.Period != "yesterday" && w.At == DateTime.MinValue && (uses && (near == "" || near == "tool:status" || near.StartsWith("check:", StringComparison.Ordinal)) || BareData(t))) return "data:apps"; }
            if (near == "data:apps" && (m == "cpu" || m == "memory") && !data) return "top:apps";
            if (near == "tool:status" && uses && data && Regex.IsMatch(t, @"^(?:what|which|who)\b", Ic) && !Regex.IsMatch(t, @"\bhow much\b", Ic)) return "data:apps";
            return "";
        }
        static R Both(R a, R b)
        {
            var r = new R { Ctx = b.Ctx, Go = a.Go || b.Go }; r.Did.AddRange(a.Did); r.Did.AddRange(b.Did); r.Text.AddRange(a.Text); if (a.Text.Count > 0 && b.Text.Count > 0) r.Text.Add(""); r.Text.AddRange(b.Text);
            r.Offer = a.Go || b.Offer == null ? a.Offer ?? b.Offer : b.Offer; r.Chips.AddRange(a.Chips); r.Chips.AddRange(b.Chips);
            foreach (var o in new[] { a.Offer, b.Offer }) if (o != null && o != r.Offer && !r.Chips.Contains(o)) r.Chips.Insert(0, o);
            return r;
        }
        static R OpenPage(string id)
        {
            var r = new R { Go = true, Offer = Chip("Open " + PageName(id), "open:" + id) }; r.Did.Add("page:" + id); r.Ctx = Args("did", "page:" + id); r.Chips.Add(r.Offer); return r.Say("Opening " + PageName(id) + ".");
        }

        // ---------------------------------------------------------------- pages by name
        static readonly Dictionary<string, string> Also = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "home", "overview" }, { "today", "overview" }, { "dashboard", "overview" }, { "main", "overview" }, { "wifi", "link" }, { "wi-fi", "link" }, { "wireless", "link" }, { "running", "procs" }, { "programs", "procs" }, { "processes", "procs" }, { "running programs", "procs" }, { "task manager", "procs" },
            { "capture", "live" }, { "packet capture", "live" }, { "whats wrong", "guide" }, { "what is wrong", "guide" }, { "destination", "dest" }, { "destinations", "dest" }, { "outages", "outages" }, { "outage map", "outages" }, { "traffic", "mynet" }, { "my internet", "mynet" }, { "data usage", "mynet" }, { "data use", "mynet" }, { "break", "break" }, { "wheres the break", "break" }, { "where is the break", "break" },
            { "graphics", "gpu" }, { "graphics card", "gpu" }, { "gpu", "gpu" }, { "hardware", "hw" }, { "parts", "hw" }, { "terminal", "shell" }, { "shell", "shell" }, { "command line", "shell" }, { "console", "shell" }, { "lab", "lab" }, { "network lab", "lab" }, { "doctor", "doctor" }, { "care", "care" }, { "pc care", "care" }, { "cleanup", "care" },
            { "my checks", "flows" }, { "more checks", "health" },
            { "storage", "storage" }, { "disk", "storage" }, { "drive", "storage" }, { "drives", "storage" }, { "disk space", "storage" }, { "apps", "apps" }, { "my apps", "apps" }, { "installed apps", "apps" }, { "programs list", "apps" }, { "passport", "passport" }, { "app passport", "passport" }, { "checks", "flows" }, { "flows", "flows" }, { "flow", "flows" }, { "automations", "flows" }, { "startup", "startup" }, { "start-up", "startup" }, { "startup apps", "startup" }, { "startup programs", "startup" }, { "startup items", "startup" }, { "autostart", "startup" },
            { "toolbox", "toolbox" }, { "tools", "toolbox" }, { "gamer", "gamer" }, { "gaming", "gamer" }, { "games", "gamer" }, { "game", "gamer" }, { "gamer zone", "gamer" }, { "streaming", "stream" }, { "stream", "stream" }, { "sports", "sports" }, { "scores", "sports" }, { "markets", "trade" }, { "market", "trade" }, { "stocks", "trade" }, { "stock market", "trade" }, { "trading", "trade" }, { "outlook", "outlook" },
            { "security", "sumsec" }, { "my security", "sumsec" }, { "security checkup", "security" }, { "checkup", "security" }, { "privacy", "privacy" }, { "world", "world" }, { "threats", "world" }, { "world threats", "world" }, { "network story", "dest" }, { "story", "dest" }, { "packet journey", "travel" }, { "replay", "replay" }, { "time machine", "replay" }, { "history", "changes" }, { "what happened", "changes" }, { "whats happened", "changes" }, { "what has happened", "changes" }, { "timeline", "changes" }, { "events", "changes" },
            { "ai", "ai" }, { "agents", "ai" }, { "ai agents", "ai" }, { "ai and agents", "ai" }, { "ai & agents", "ai" }, { "learn", "learn" }, { "learning", "learn" }, { "topics", "learn" }, { "lessons", "learn" }, { "inside windows", "windows" }, { "windows", "windows" }, { "phone", "phone" }, { "your phone", "phone" }, { "connections", "conn" }, { "health", "care" }, { "settings", "settings" }, { "options", "settings" }, { "preferences", "settings" }, { "settings menu", "settings" } };
        internal static string PageIn(string s, bool typos)
        {
            string x = Regex.Replace((s ?? "").Trim(), @"\s*\b(?:page|tab|screen|section|window|one|thing|part|view)$|\b(?:the|my|your) ", " ", Ic).Trim(); x = Regex.Replace(x, @"\s+(?:of adeebometer|in adeebometer|for me)$", "", Ic).Trim(); if (x == "") return "";
            x = Regex.Replace(x, @"\s*\b(?:page|tab|screen)$", "", Ic).Trim();
            string id; if (Also.TryGetValue(x, out id)) return id;
            foreach (var p in FullView.PageNames()) if (p.Value.Any(n => string.Equals(n.Replace("'", "").TrimEnd('?'), x.Replace("'", ""), StringComparison.OrdinalIgnoreCase))) return p.Key;
            if (typos && x.Length >= 5) foreach (var kv in Also) if (kv.Key.Length >= 5 && kv.Key[0] == x[0] && FullView.EditDist(x, kv.Key, 3) <= (x.Length >= 8 ? 2 : 1)) return kv.Value;
            return "";
        }

        // ---------------------------------------------------------------- the line after: the subject stays
        static R Follow(string t, string was, Dictionary<string, object> c, Monitor M, List<object> checks)
        {
            if (Regex.IsMatch(t, @"^(?:but |and |ok |so )?(?:why|how come|why is that|why so|how do you know|says who|are you sure|really)$", Ic)) return Why(was, c, M);
            if (Regex.IsMatch(t, @"^(?:again|once more|one more time|and now|now|check again|refresh|update)$", Ic) && !was.StartsWith("problem:", StringComparison.Ordinal)) { var again = Regex.IsMatch(was, "^(?:fact|def|about|past):") ? Turn(S(c, "q"), new Dictionary<string, object>(), M, checks, "", 2) : Act(was, S(c, "q"), c, M, checks); if (again != null) return again; }
            string app = S(c, "app"), target = S(c, "target");
            bool aboutIt = Regex.IsMatch(t, @"^(?:tell me |show me |and |what )*(?:more|details|more details)?\s*(?:about |on |is )?(?:it|that|that one|this one|that app|that program|more)$", Ic);
            if (aboutIt && app != "" && (was == "top:apps" || was == "data:apps")) return Act("tool:app_passport", app, c, M, checks, app);
            if (target != "" && Regex.IsMatch(t, @"\b(?:it|that|there|this one|the same)\b", Ic) && HostIn(t) == "")
            {
                string t2 = Regex.Replace(t, @"\b(?:it|that|there|this one|the same)\b", target, Ic); var g2 = Read(t2, M, checks); if (Clear(g2) && (g2.Intent.StartsWith("check:", StringComparison.Ordinal) || g2.Intent.StartsWith("act:", StringComparison.Ordinal))) return Act(g2.Intent, t2, c, M, checks);
            }
            var lead = More.Match(t); string rest = lead.Success ? t.Substring(lead.Length).Trim() : t; bool said = lead.Success;
            string bare = Regex.Replace(Regex.Replace(rest, DayRe + "|" + ClockRe, " ", Ic), @"\b(?:the|day|before|then|my|for|on|at|to|too|now|usual|a|one|page)\b", " ", Ic).Trim(); string metric = MetricIn(rest);
            var w = WhenIn(rest, DateTime.Now);
            if (Regex.IsMatch(rest, @"^(?:the )?day before(?: that)?$", Ic)) { DateTime d; if (DateTime.TryParseExact(S(c, "day"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) w = WhenIn(Iso(d.AddDays(-1)), DateTime.Now); bare = ""; }
            string only = Regex.Replace(rest, @"\b(?:the|my|a|usage|use|now|too|also|is|how)\b", " ", Ic).Trim();
            bool metricOnly = metric != "" && Regex.IsMatch(only, @"^(?:cpu|processor|ram|memory|loss|packet loss|packets|router|disk|drive|jitter|download|upload|traffic|data|ping|latency|internet|connection|wifi)$", Ic);
            if ((said || bare == "") && w.Given && bare == "" && (was.StartsWith("tool:", StringComparison.Ordinal) || was == "data:apps" || was == "top:apps" || was.StartsWith("problem:", StringComparison.Ordinal)))
            {
                string id = was == "tool:status" || was.StartsWith("problem:", StringComparison.Ordinal) || was == "tool:compare" ? "tool:compare" : was == "top:apps" ? "tool:what_happened" : was;
                if (was == "problem:pc" || was == "problem:drops" || was == "problem:disk") id = "tool:what_happened";
                if (id == "tool:compare" && w.Period == "" || w.At != DateTime.MinValue && id != "tool:what_happened") { string mq = S(c, "metric"); var pf = Turn((app != "" ? app + " " : mq == "" || mq == "internet" ? "ping " : mq == "down" ? "traffic " : mq + " ") + rest, new Dictionary<string, object>(), M, checks, "", 2); if (pf != null) { pf.Keep = true; return pf; } }
                if (TakesTime.Contains(id)) { string mt = S(c, "metric"); var f = Act(id, (mt != "" ? mt + " " : "") + rest + (app != "" && id == "tool:app_passport" ? " " + app : ""), c, M, checks); if (f != null) { f.Keep = true; return f; } }
            }
            if (metricOnly && (said || bare.Split(' ').Length <= 2))
            {
                if (was == "tool:status" || was.StartsWith("problem:", StringComparison.Ordinal)) return Act("tool:status", only, c, M, checks);
                if (was == "tool:compare") return Act("tool:compare", only + " " + S(c, "period"), c, M, checks);
                if ((was == "top:apps" || was == "tool:app_passport") && (metric == "cpu" || metric == "memory")) return Act("top:apps", only, c, M, checks);
                if (was == "top:apps" && metric == "down") return Act("data:apps", only, c, M, checks);
            }
            string h = HostIn(rest); if (h == "" && Sites.ContainsKey(only)) h = Sites[only];
            if (h != "" && only.Split(' ').Length <= 1 && (was.StartsWith("check:", StringComparison.Ordinal) || was.StartsWith("act:", StringComparison.Ordinal) || was.StartsWith("need:", StringComparison.Ordinal))) return Act(was.Replace("need:", "check:"), S(c, "q") + " " + h, c, M, checks, h);
            string ap = AppIn(only, M); if (ap != "" && only == ap && (was == "tool:app_passport" || was == "tool:sessions" || was == "top:apps")) return Act(was == "top:apps" ? "tool:app_passport" : was, ap, c, M, checks, ap);
            if (was.StartsWith("page:", StringComparison.Ordinal)) { string pg = PageIn(rest, true); if (pg != "" && only.Split(' ').Length <= 3) return OpenPage(pg); }
            return null;
        }
        static readonly HashSet<string> TakesTime = new HashSet<string> { "tool:compare", "tool:what_happened", "data:apps", "tool:security_events", "tool:privacy_log", "tool:sessions", "tool:incidents", "tool:differences", "tool:ai_cost", "tool:coverage", "tool:app_passport", "tool:agent_history" };
        static R Undo(string lastCall)
        {
            var r = new R(); r.Did.Add("undo"); string call = lastCall, arg = ""; int i = lastCall.IndexOf(' '); if (i > 0) { call = lastCall.Substring(0, i); arg = lastCall.Substring(i + 1); }
            if (call.StartsWith("flow_ready:", StringComparison.Ordinal)) { r.Chips.Add(Open("flows")); return r.Say("That set up a flow. Turn it off or delete it in " + AskTopics.FlowsPage + " - I can't do that from the chat."); }
            if (call == "pin_destination" && arg != "") { r.Offer = Chip("Stop watching " + arg, "unpin_destination", Args("target", arg)); r.Go = true; r.Chips.Add(r.Offer); return r.Say("I can stop watching " + arg + " again."); }
            if (call == "unpin_destination" && arg != "") { r.Offer = Chip("Watch " + arg, "pin_destination", Args("target", arg)); r.Go = true; r.Chips.Add(r.Offer); return r.Say("I can watch " + arg + " again."); }
            if (call == "flush_dns") return r.Say("There is nothing to undo: Windows fills its list of names again by itself as you use the internet.");
            if (call == "mark_timeline") return r.Say("The note stays on the timeline: I can't remove it from the chat.");
            if (call == "note_incident") { r.Chips.Add(Open("changes")); return r.Say("That added a note to incident " + (arg == "" ? "you named" : arg) + ". It stays there: neither this chat nor a page can remove one note. It is a line in incident-notes.txt, in AdeeboMeter's data folder."); }
            if (call == "flow_propose") { r.Chips.Add(Open("flows")); return r.Say("That saved the flow" + (arg == "" ? "" : " " + arg) + ", switched off, so it does nothing by itself. To take it away: " + AskTopics.FlowsPage + " › My flows, right-click it, Delete…. I can't do that from the chat."); }
            if (call == "flow_run") { r.Chips.Add(Open("flows")); return r.Say("That ran the flow" + (arg == "" ? "" : " " + arg) + " once. Its checks changed nothing on this PC, but the run's results were kept: they are in " + AskTopics.FlowsPage + " › Outputs, and go by themselves after " + N(Cfg.FlowKeepDays) + " days."); }
            if (call == "persona" || call == "mood") { r.Chips.Add(Chip("Open Settings at Mood", "open:settings:Mood")); return r.Say("Choose the voice and the mood you had in Settings › Companion."); }
            return r.Say(call == "" ? "I haven't changed anything in this chat, so there is nothing to undo." : "There is nothing to undo: that only measured or showed something, it changed nothing.");
        }
        static R Why(string was, Dictionary<string, object> c, Monitor M)
        {
            var r = new R { Ctx = c, Keep = true }; r.Did.Add("why");
            if (was.StartsWith("problem:", StringComparison.Ordinal))
            {
                var a = Reading(was.Substring(8), M); if (a == null) return null;
                r.Say("Because of these numbers, read now:");
                foreach (var f in a.Facts) r.Say("• " + f.Name + ": " + f.Value + (f.Usual != "" ? " (" + f.Usual + ")" : "") + " - " + (f.Lv == 0 ? "fine" : f.Lv == 1 ? "worth a look" : f.Lv == 2 ? "this is a problem" : "not known"));
                return r.Say("So: " + a.Title + (a.Sub != "" ? ". " + a.Sub : "") + ".").Say("It is what the readings show, not a proof. What's wrong? tests each step on the way.");
            }
            if (was == "tool:status" || was == "top:apps")
            {
                var s = M.Latest; var p = s == null ? null : Culprit.Of(s); if (s == null) return null;
                r.Say("It is AdeeboMeter's own reading of this PC, a few seconds old.");
                if (p != null && p.Named) r.Say((p.K == Culprit.Kind.Windows ? "The biggest part is " : "The busiest program is ") + p.Name + ", at " + Pc(p.App.Cpu) + " of the processor."); else if (p != null && p.K == Culprit.Kind.None) r.Say("No single program stands out: many small ones add up.");
                if (s.Hint != "") r.Say(s.Hint); return r;
            }
            if (was == "tool:what_happened" || was == "tool:incidents" || was == "tool:seen_before") { r.Chips.Add(Open("changes")); return r.Say("That is what AdeeboMeter wrote down as it happened. \"Probably\" means what else moved at the same time - not proof. What's happened has each one in full."); }
            if (was == "tool:compare") return r.Say("Both numbers are the middle value of the minutes AdeeboMeter measured. They say it changed, not why. \"what changed since yesterday\" lists what was different.");
            return null;
        }
        static AdeeboMeter.Ask.Reply Reading(string intent, Monitor M)
        {
            double ug, un; Baseline.Usual(Brain.NetKey, out ug, out un); return AdeeboMeter.Ask.Answer(intent, M.Latest, ug, un, Drops(M, false));
        }
        // the outage log, as the Outages list and Ctrl+K count it: the last hours kept in memory missed the morning's
        internal static int Drops(Monitor M, bool yesterday) { var day = yesterday ? DateTime.Today.AddDays(-1) : DateTime.Today; return Outages.Last(M, 2).Count(o => (!yesterday && o.Ongoing) || o.From.Date == day || o.To.Date == day); }

        // ---------------------------------------------------------------- one id, done
        static R Act(string id, string t, Dictionary<string, object> c, Monitor M, List<object> checks, string named = "")
        {
            var r = new R(); r.Did.Add(id); r.Ctx = Args("did", id, "q", Cut(t, 200)); int cut = id.IndexOf(':'); string kind = cut > 0 ? id.Substring(0, cut) : "", what = cut > 0 ? id.Substring(cut + 1) : id;
            var w = WhenIn(t, DateTime.Now);
            if (kind == "") return Other(id, t, r, M);
            if (kind == "page") return OpenPage(what);
            if (kind == "set")
            {
                r.Offer = Chip("Open that setting", "open:settings:" + what); r.Go = true; r.Chips.Add(r.Offer);
                return r.Say((Request(t) ? "I don't change settings from the chat. This one is Settings › " : "That is in Settings › ") + what + " - opening it there for you.");
            }
            if (kind == "no") return No(what, r);
            if (kind == "top") return Top(t, r, M);
            if (kind == "data") return Data(t, w, r, M);
            if (kind == "check") return Check(what, t, r, M, checks, named);
            if (kind == "act") return Do(what, t, r, M, named);
            return Tool(what, t, w, c, r, M, named);
        }
        // a problem or an app question of ask.txt
        static R Other(string id, string t, R r, Monitor M)
        {
            if (!AdeeboMeter.Ask.IsTopic(id)) { r.Problem = id; return r; }   /* AdeeboMeter's diagnosis and MindBot's advice have it */
            bool about = Regex.IsMatch(t, @"\b(?:page|what is the|what does|how does|explain)\b", Ic);
            string tool = about ? "" : id == "feat_gpu" ? "gpu_now" : id == "feat_hw" ? "hardware_now" : id == "feat_ai" ? "agents" : "";
            if (tool != "") return Act("tool:" + tool, t, new Dictionary<string, object>(), M, null);
            var a = AskTopics.AnswerFor(id, t); if (a == null) return null;
            r.Did[0] = id; r.Ctx["did"] = id; r.Say(a["text"] as string); r.Chips.AddRange((List<object>)a["chips"]); object o; if (a.TryGetValue("offer", out o)) r.Offer = o as Dictionary<string, object>;
            return r;
        }

        // ---------- a check or an act: nothing starts here, the strip asks
        static readonly HashSet<string> NeedsHost = new HashSet<string> { "http", "https", "httptime", "dig", "port", "tcpping", "allips", "ssh", "mail", "rdpcheck", "certcmp", "ip46" };
        static readonly HashSet<string> TakesHost = new HashSet<string> { "ping", "mtr", "mtu", "ret", "route", "ping6", "owners", "asexplore", "proxy", "ispreport", "subnet", "dnscmp", "nbname", "srvchange" };
        static readonly HashSet<string> TakesGame = new HashSet<string> { "lag", "besttime", "gpn", "gamecompare" };
        static string TargetIn(string t)
        {
            string h = HostIn(t); if (h != "") return h;
            foreach (var s in Sites) if (Regex.IsMatch(t, @"\b" + s.Key + @"\b")) return s.Value; return "";
        }
        static R Check(string id, string t, R r, Monitor M, List<object> checks, string named)
        {
            var def = (checks ?? new List<object>()).OfType<Dictionary<string, object>>().FirstOrDefault(x => S(x, "id") == id);
            /* a check the Toolbox has but assistants and Ask may not start (it stays so): said, with where it is */
            if (def == null && id == "dnsrace") { r.Offer = Open("toolbox"); r.Chips.Add(r.Offer); return r.Say("The DNS race measures which server answers fastest here. I can't start that one from the chat: it is in Toolbox › DNS race."); }
            if (def == null && (checks == null || checks.Count == 0)) { r.Did[0] = "need:list"; r.Ctx["did"] = "need:list"; r.Chips.Add(Open("toolbox")); return r.Say("There is a check for that, but my list of checks is still loading. Ask again in a few seconds, or open the Toolbox."); }   /* just opened: the line's figures aren't an answer to "printer not working" */
            if (def == null) return null;
            string title = S(def, "title"), what = S(def, "what"); int u = what.IndexOf(" Use it for", StringComparison.Ordinal); if (u > 0) what = what.Substring(0, u);
            string target = named != "" ? named : TargetIn(t); var ins = new List<object>(); Match m; int boxes = Lst(def, "inputs").Count;
            m = Regex.Match(t, @"\bport (\d{1,5})\b"); string port = m.Success ? m.Groups[1].Value : "";
            if (NeedsHost.Contains(id) && target == "" || id == "port" && port == "" && !Regex.IsMatch(target, @":\d+$"))
            {
                r.Did[0] = "need:" + id; r.Ctx["did"] = "need:" + id; r.Ctx["q"] = Cut(t, 200);
                return r.Say(title + " needs " + (id == "port" ? "an address and a port, for example \"port 443 on example.com\"" : "an address. Which one? For example example.com") + ".");
            }
            if (target != "" && (NeedsHost.Contains(id) || TakesHost.Contains(id)))
            {
                if ((id == "port" || id == "tcpping" || id == "allips") && port != "" && !Regex.IsMatch(target, @":\d+$")) target += ":" + port;
                if (id == "ping" || id == "mtr" || id == "dig" || id == "ping6" || id == "route" || id == "ret") target = Regex.Replace(Regex.Replace(target, @"^https?://", "", Ic), @"[/].*$", "");
                ins.Add(target); r.Ctx["target"] = target;
                if (id == "dig") { m = Regex.Match(t, @"\b(mx|txt|ns|cname|aaaa|soa|srv|caa|ptr)\b", Ic); if (m.Success) ins.Add(m.Value.ToUpperInvariant()); }
            }
            else if (id == "dltime") { m = Regex.Match(t, @"\b\d+(?:\.\d+)? ?(?:tb|gb|mb|gib|mib)\b", Ic); if (m.Success) ins.Add(m.Value.ToUpperInvariant()); }
            else if (id == "plan") { m = Regex.Match(t, @"\b\d+(?:\.\d+)? ?(?:gbps|mbps|mb/s|mbit|megabits?|gig)?\b", Ic); if (m.Success) ins.Add(Regex.Match(m.Value, "gbps|gig", Ic).Success ? N(1000 * double.Parse(Regex.Match(m.Value, @"[\d.]+").Value, CultureInfo.InvariantCulture)).Replace(",", "") : Regex.Match(m.Value, @"[\d.]+").Value); }
            else if (TakesGame.Contains(id)) { m = Regex.Match(t, @"\b(valorant|fortnite|minecraft|roblox|warzone|apex|league of legends|counter-strike|cs2|overwatch|dota)\b", Ic); if (m.Success) ins.Add(m.Value); }
            if (ins.Count > boxes) ins = ins.Take(boxes).ToList();
            var args = Args("id", id, "inputs", ins); string on = ins.Count > 0 ? " on " + string.Join(", ", ins.Select(x => (string)x)) : id == "ping" ? " on your router" : "";
            r.Offer = Chip("Run " + title.TrimEnd('?', ' ') + on, "run_check", args); r.Chips.Add(r.Offer);
            r.Go = Regex.IsMatch(t, @"^(?:ok |yes |now |just |then |can you |could you |i want (?:to |you to )?)*(?:run|do|test|check|ping|trace|traceroute|tracert|mtr|dig|measure|start|scan|look up|make|speed test|redo)\b", Ic);
            bool heavy = def.ContainsKey("heavy") && def["heavy"] is bool && (bool)def["heavy"];
            r.Say(on == "" && title.EndsWith("?", StringComparison.Ordinal) ? title + " " + CutAtEnd(what, 220) : title.TrimEnd('?') + on + ". " + CutAtEnd(what, 220)).Say((heavy ? "It takes a minute or more and uses the line or the PC while it runs. " : "") + "It starts when you press Run."); if (id == "speedtest" && !Request(t)) { string ls = LastSpeed(); if (ls != "") r.Text.Insert(0, ls); } return r;
        }
        static R Do(string call, string t, R r, Monitor M, string named)
        {
            string target = named != "" ? named : TargetIn(t); var args = new Dictionary<string, object>(); string label, say; bool go = Regex.IsMatch(t, @"^(?:ok |can you |could you |i want (?:to |you to )?)*(?:run|check|test|flush|clear|empty|reset|watch|keep|monitor|pin|stop|unpin|do not|remove|forget|find out|diagnose|troubleshoot|note|write|make|add|log|put|examine)\b", Ic);
            switch (call)
            {
                case "whats_wrong": label = "Run What's wrong? (up to a minute)"; say = "What's wrong? tests each step from this PC to the internet and says the first one that fails."; break;
                case "where_is_the_break": label = "Run Where's the break? (up to a minute)"; say = "Where's the break? tests the way out step by step - this PC, the router, your provider, names, big sites - and says where it stops."; break;
                case "pc_report": label = "Check this PC (up to a minute)"; say = "The PC report reads memory, disk space, the processor, start-up, stability and the busiest programs. It changes nothing."; break;
                case "check_destination":
                    if (target == "") { r.Did[0] = "need:"; return r.Say("Which site or address should I check? For example \"is example.com down\"."); }
                    args["target"] = target; label = "Check " + target; say = "I can check " + target + " from here: its name, the way there, the connection and its certificate. That says whether it is the site or your side - not whether it is down for everyone."; break;
                case "flush_dns": label = "Empty the name cache (flush DNS)"; say = "This empties Windows' kept list of site addresses, so names are looked up fresh. Nothing else changes."; break;
                case "pin_destination":
                    if (target == "") r.Did[0] = "need:pin"; if (target == "") return r.Say("Which site or address should I watch? For example \"watch example.com\".");
                    args["target"] = target; label = "Watch " + target; say = "AdeeboMeter can keep " + target + " on its watched list and ping it in the background. It writes down when it stops answering; no pop-up."; break;
                case "unpin_destination":
                    if (target == "") r.Did[0] = "need:unpin"; if (target == "") return r.Say("Which one should I stop watching?" + (Cfg.Pins.Count > 0 ? " You watch " + string.Join(", ", Cfg.Pins) + "." : " You watch none now."));
                    if (!Cfg.Pins.Any(p => p.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0)) { r.Ctx["target"] = target; r.Say(target + " isn't on your watched list" + (Cfg.Pins.Count > 0 ? ": you watch " + string.Join(", ", Cfg.Pins) + "." : ", and nothing else is either.")); r.Offer = null; return r; }
                    args["target"] = target; label = "Stop watching " + target; say = "This takes " + target + " off the watched list. What was recorded stays."; break;
                case "mark_timeline":
                    {
                        string note = Regex.Replace(t, @"^(?:can you |could you )?(?:please )?(?:make a |add a |write a |put a )?(?:note|write|log|put|mark|remember|add)(?: this| it)?(?: down)?(?: in| on| to)?(?: the| my)?(?: history| timeline)?[: ]*(?:that )?", "", Ic).Trim();
                        if (note.Length < 4) return r.Say("What should the note say? For example \"note that I restarted the router\".");
                        note = Cut(char.ToUpperInvariant(note[0]) + note.Substring(1), 200); args["text"] = note; label = "Put it on the timeline"; say = "I can put this on AdeeboMeter's timeline, with the time: \"" + note + "\"."; break;
                    }
                default: return null;
            }
            if (target != "" && args.ContainsKey("target")) r.Ctx["target"] = target;
            r.Offer = Chip(label, call, args); r.Go = go; r.Chips.Add(r.Offer); return r.Say(say);
        }
        // ---------- what it doesn't do, and the nearest thing it can
        static R No(string id, R r)
        {
            Action<string, string[]> say = (s, pages) => { r.Say(s); foreach (var p in pages) r.Chips.Add(Open(p)); };
            switch (id)
            {
                case "close": say("I can't close programs. What's running shows what each one uses; you close it there or in Task Manager.", new[] { "procs" }); break;
                case "uninstall": say("I can't remove programs, and I'm not an antivirus. My Apps lists what is installed; Windows Settings › Apps › Installed apps removes it. For a virus, run a scan in Windows Security.", new[] { "apps", "security" }); break;
                case "security": say("I can't change the firewall or the antivirus. The Checkup says what is on, what is off and what is missing.", new[] { "security" }); break;
                case "router": say("I can't change or restart your router. Unplug it for 30 seconds, or sign in to its own page (ask \"what is my router's address\"). I can check the line before and after.", new[] { "link" }); r.Chips.Insert(0, Chip("Run What's wrong? (up to a minute)", "whats_wrong")); break;
                case "clean": say("I can't delete files. My storage shows what fills the drive, and Health (My PC) opens Windows' own clean-up, where you choose.", new[] { "storage", "care" }); break;
                case "block": say("I can't block sites or devices: that is done in the router or in Windows' family settings. I can show which devices are on your network.", new[] { "conn" }); r.Chips.Insert(0, Chip("Run Devices on this network", "run_check", Args("id", "inventory", "inputs", new List<object>()))); break;
                case "drivers": say("I can't install drivers or updates. I can list your drivers and the devices with a problem; Windows Update installs them.", new string[0]); r.Offer = Chip("Run Drivers, device problems and USB history", "run_check", Args("id", "drivers", "inputs", new List<object>())); r.Chips.Add(r.Offer); break;
                case "power": say("I can't restart, shut down or sleep the PC: use the Start menu. I can say what crashed or what woke it.", new[] { "changes" }); break;
                case "boost": say("I can't speed things up by myself, and nothing here changes your PC. I can find what slows it: ask \"what is using my cpu\", or run a check.", new[] { "care" }); r.Offer = Chip("Check this PC (up to a minute)", "pc_report"); r.Chips.Insert(0, r.Offer); break;
                case "hack": say("I won't help with getting into someone else's network, account or PC. I can check that yours is safe.", new[] { "security" }); break;
                case "send": say("I can't send, post or buy anything: nothing leaves this PC from the chat. I can make a letter or a report for your provider that you send yourself.", new string[0]); r.Chips.Add(Chip("Run Report for my provider", "run_check", Args("id", "ispreport", "inputs", new List<object>()))); break;
                case "settings": say("I can't change Windows' network settings. I can show what is set now, and Toolbox › DNS race finds the fastest DNS; you change it in Windows Settings › Network & internet.", new[] { "link" }); r.Chips.Add(Open("toolbox")); break;
                default: return null;
            }
            return r;
        }

        // ---------------------------------------------------------------- readings
        static R Top(string t, R r, Monitor M)
        {
            var s = M.Latest; string metric = MetricIn(t) == "memory" ? "memory" : "cpu"; r.Ctx["metric"] = metric;
            if (s == null) return r.Say("Still starting - ask again in a few seconds.");
            var l = (metric == "memory" ? s.TopMem : s.TopCpu.Where(a => !a.NoCpu && a.Cpu >= 0.5).ToList()).Take(5).ToList();
            if (l.Count == 0) return r.Say(metric == "cpu" && s.Cpu < 20 && s.TopCpu.Any(a => !a.NoCpu) ? "No program is using the processor much right now." : "The programs aren't read yet - ask again in a few seconds.");
            r.Ctx["app"] = l[0].Name;
            if (metric == "memory") r.Say("Memory is " + Pc(s.Mem) + " full (" + s.MemText + "). The biggest right now:");
            else { var p = Culprit.Of(s); r.Say("The processor is at " + Pc(s.Cpu) + ". " + (p.K == Culprit.Kind.None ? "No single program stands out. The biggest right now:" : p.Named ? (p.K == Culprit.Kind.Windows ? "The biggest part is " + p.Name + "." : p.Name + " uses the most.") : "The biggest right now:")); }
            foreach (var a in l) r.Say("• " + Culprit.English(a.Name) + ": " + (metric == "memory" ? Mb(a.Mem / 1048576.0) : Pc(a.Cpu)) + (a.Count > 1 ? " (" + a.Count + " processes)" : ""));
            r.Chips.Add(Open("procs")); return r;
        }
        static R Data(string t, When w, R r, Monitor M)
        {
            int i = !w.Given || w.Days > 1 && w.Days <= 7 ? 1 : w.Days > 7 ? 2 : 0; r.Chips.Add(Open("mynet"));
            var v = AppBytes.Fresh(20000); string span = i == 0 ? "today" : i == 1 ? "in the last 7 days" : "in the last 30 days"; if (w.Period == "yesterday") { i = 1; span = "in the last 7 days (Windows' count isn't kept day by day here)"; }
            if (v.State != AppBytes.State.Ready) return r.Say(v.State == AppBytes.State.Offline ? "This PC has no internet connection now, so Windows' count per app can't be read." : "Windows' count per app isn't ready" + (v.Why != "" ? ": " + v.Why : "") + ". Ask again in a moment, or open Internet traffic.");
            var l = v.Days[i]; long all = l.Sum(x => x.All); string app = AppIn(t, M);
            if (app != "")
            {
                var one = l.FirstOrDefault(x => x.Name.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0); r.Ctx["app"] = app;
                return r.Say(one == null ? "Windows counted no data for " + app + " " + span + " on " + v.Net + "." : one.Name + " used " + Storage.Size(one.All) + " " + span + " (" + Storage.Size(one.Down) + " down, " + Storage.Size(one.Up) + " up).");
            }
            if (l.Count == 0) return r.Say("Windows counted no data " + span + " on " + v.Net + ".");
            int way = OneWay(t, M); if (way != 0) return r.Say("This PC " + (way > 0 ? "sent " : "received ") + Storage.Size(l.Sum(x => way > 0 ? x.Up : x.Down)) + " " + span + " on " + v.Net + ", as Windows counts it.");
            r.Ctx["app"] = l[0].Name; r.Say("Data " + span + " on " + v.Net + ", as Windows counts it - " + Storage.Size(all) + " in all:");
            foreach (var x in l.Take(5)) r.Say("• " + (x.Name == "" ? "Windows doesn't say which app" : x.Name) + ": " + Storage.Size(x.All) + (x.New ? " (new this week)" : "")); return r;
        }
        static R Status(string t, R r, Monitor M)
        {
            var s = M.Latest; string m = MetricIn(t); r.Ctx["metric"] = m == "" || m == "jitter" || m == "loss" ? "internet" : m;
            if (s == null) return r.Say("Still starting - ask again in a few seconds.");
            double ug, un; Baseline.Usual(Brain.NetKey, out ug, out un); Func<double, double, string> ms = (v, u) => (double.IsNaN(v) ? "not measured yet" : N(Math.Round(v)) + " ms") + (double.IsNaN(u) ? "" : " (usual " + N(Math.Round(u)) + " ms)");
            bool net = m == "internet" || m == "router" || m == "loss" || m == "jitter" || m == "";
            if (m == "") r.Say(s.Headline);
            if (net && s.Offline) r.Say("This PC has no network right now.");
            else if (net) { r.Say("Ping: " + ms(s.Ping, un) + " to the internet, " + ms(s.GwMs, ug) + " to your router."); r.Say("Jitter " + (double.IsNaN(s.Jitter) ? "not measured yet" : N(Math.Round(s.Jitter)) + " ms") + ", lost packets " + (double.IsNaN(Loss(s)) ? "not measured yet" : Pc(Loss(s))) + "."); }
            if (m == "cpu" || m == "") { var p = Culprit.Of(s); r.Say("Processor: " + Pc(s.Cpu) + (p.Named ? " - most by " + p.Name + " (" + Pc(p.App.Cpu) + ")" : "") + "."); }
            if (m == "memory" || m == "") r.Say("Memory: " + Pc(s.Mem) + " in use" + (s.MemText != "" ? " (" + s.MemText + ")" : "") + ".");
            if (m == "disk") r.Say("Disk: " + Pc(s.Disk) + " busy.");
            if (m == "up" || m == "down" && Regex.IsMatch(t, @"\bdownload\w*\b", Ic) && !Regex.IsMatch(t, @"\bupload\w*\b", Ic)) { bool u = m == "up"; r.Say((u ? "Upload" : "Download") + " right now: " + Mbps(u ? s.Up : s.Down) + ".").Say("Today, while AdeeboMeter ran: " + (u ? TodayMb(s)[1] : TodayMb(s)[0]) + (u ? " up" : " down") + ". This is what your programs move now, not what the line can do: that takes a speed test."); }
            else if (m == "down") r.Say("Right now: " + Mbps(s.Down) + " down, " + Mbps(s.Up) + " up.").Say("Today, while AdeeboMeter ran: " + TodayMb(s)[0] + " down, " + TodayMb(s)[1] + " up.");
            r.Chips.Add(Open(m == "cpu" || m == "memory" ? "procs" : m == "down" || m == "up" ? "mynet" : "overview")); return r;
        }
        // 22 Dec: the day's data as the widget shows it (kept over a restart), else since this start
        static string[] TodayMb(Snap s) { var du = Usage.TodayDU(); return du != null && du.Length > 1 ? new[] { Usage.Mb(du[0]), Usage.Mb(du[1]) } : new[] { Usage.Mb(s.TodayDown / 1e6), Usage.Mb(s.TodayUp / 1e6) }; }
        internal static string Mbps(double mbps) { return double.IsNaN(mbps) ? "not measured" : N(Math.Round(mbps, 1)) + " Mb/s"; }   /* Snap.Down and Up are Mb/s already */
        // lost packets as Home judges them: one lost of the last ten isn't 10% loss
        internal static double Loss(Snap s) { return double.IsNaN(s.LossSteady) ? s.LossPct : s.LossSteady; }

        static R Tool(string tool, string t, When w, Dictionary<string, object> c, R r, Monitor M, string named)
        {
            if (tool == "status") return Status(t, r, M);
            var a = new Dictionary<string, object>(); double days = w.Given ? w.Days : 7; bool guessed = false;
            switch (tool)
            {
                case "what_happened": if (!w.Given) w = WhenIn("yesterday", DateTime.Now); a["when"] = w.Arg; if (!double.IsNaN(w.Hours)) a["hours"] = w.Hours; if (w.From != DateTime.MinValue && !w.Span && (w.At != DateTime.MinValue || w.To - w.From < TimeSpan.FromHours(23) || w.To - w.From > TimeSpan.FromHours(26))) { a["when"] = (w.From + TimeSpan.FromTicks((w.To - w.From).Ticks / 2)).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); a["hours"] = (w.To - w.From).TotalHours; } r.Ctx["wt"] = TimeWords(t); if (w.Day != DateTime.MinValue) r.Ctx["day"] = Iso(w.Day); break;
                case "compare":
                    {
                        string mt = MetricIn(t); if (mt == "" || mt == "disk" || mt == "jitter") mt = mt == "" && S(c, "metric") != "" && Array.IndexOf(new[] { "router", "internet", "loss", "cpu", "memory", "down", "up" }, S(c, "metric")) >= 0 ? S(c, "metric") : "internet";
                        var ps = Regex.Matches(t, DayRe, Ic).Cast<Match>().Select(x => WhenIn(x.Value, DateTime.Now).Period).Where(x => x != "").Distinct().ToList();
                        if (ps.Count == 0) ps.Add(Regex.IsMatch(t, @"\b(?:usual|normal|normally)\b", Ic) ? "month" : "yesterday"); if (ps.Count == 1) ps.Insert(0, ps[0] == "today" ? "yesterday" : "today"); if (ps[0] == "yesterday" && ps[1] == "today") ps.Reverse();
                        a["metric"] = mt; a["a"] = ps[0]; a["b"] = ps[1]; r.Ctx["metric"] = mt; r.Ctx["period"] = PeriodWord(ps[1]); break;
                    }
                case "security_events": case "differences": a["hours"] = (w.Given ? Math.Min(days, 30) : 1) * 24.0; break;
                case "privacy_log": case "incidents": a["days"] = Math.Min(days, 90); break;
                case "sessions": a["days"] = days; if (Regex.IsMatch(t, @"\b(?:play\w*|games?|gaming)\b", Ic)) a["kind"] = "game"; else if (Regex.IsMatch(t, @"\bcalls?\b", Ic)) a["kind"] = "call"; else { string ap = named != "" ? named : AppIn(t, M); if (ap != "") a["app"] = ap; } break;
                case "ai_cost": case "agent_history": a["days"] = w.Given ? days : 30.0; break;
                case "seen_before": { string kd = Regex.IsMatch(t, @"\bwi-?fi\b", Ic) ? "wifi" : Regex.IsMatch(t, @"\brouter\b", Ic) ? "gw" : Regex.IsMatch(t, @"\bdns\b", Ic) ? "dns" : "inet"; a["kind"] = kd; break; }
                case "isp_passport": a["months"] = w.Period == "year" ? 12.0 : 3.0; break;
                case "storage_growth": a["months"] = w.Period == "year" ? 12.0 : 6.0; break;
                case "coverage": a["hours"] = (w.Given ? Math.Min(days, 30) : 1) * 24.0; break;
                case "can_i_start": a["work"] = Regex.IsMatch(t, @"\bdownload", Ic) ? "download" : Regex.IsMatch(t, @"\btests?\b", Ic) ? "tests" : Regex.IsMatch(t, @"\bbuild", Ic) ? "build" : Regex.IsMatch(t, @"\bmodel\b", Ic) ? "local_model" : "heavy"; { var sz = Regex.Match(t, @"(\d+(?:\.\d+)?) ?(gb|tb)\b", Ic); if (sz.Success) a["size_gb"] = double.Parse(sz.Groups[1].Value, CultureInfo.InvariantCulture) * (sz.Groups[2].Value.StartsWith("t", StringComparison.OrdinalIgnoreCase) ? 1024 : 1); } break;
                case "app_passport": { string ap = named != "" ? named : AppIn(t, M); guessed = ap == ""; if (guessed) { var ma = Regex.Match(t, @"\b(?:about|makes|does|is|has) (?:the )?([a-z0-9][\w .+-]{1,30}?)(?: (?:app|program|safe|connect\w*|doing|been.*))*$", Ic); ap = ma.Success ? ma.Groups[1].Value.Trim() : ""; } if (ap == "" || Common.Contains(ap) || (guessed && ap.Split(' ').Length > 4)) return null; a["app"] = ap; r.Ctx["app"] = ap; break; }
            }
            var got = Mcp.RunForAsk(tool, a, M); Dictionary<string, object> d = null; if (got.Item1) try { d = Json.ParseWhole(got.Item2) as Dictionary<string, object>; } catch (FormatException) { }
            if (d == null) return r.Say(got.Item2);
            /* "tell me a joke about cows": a word taken for an app that isn't one here is not a question for the passport */
            if (guessed && S(d, "found") == "no") { string gp = S(a, "app"); lock (M.L) if (!M.Apps.Any(x => gp.Length >= 4 && x.Name.IndexOf(gp, StringComparison.OrdinalIgnoreCase) >= 0)) return null; }
            /* one day asked: the rows of that day, and the answer says that day */
            bool oneDay = w.Given && !w.Span && !w.Ahead && w.From != DateTime.MinValue && (tool == "privacy_log" || tool == "security_events");
            if (oneDay) { string lk = tool == "privacy_log" ? "uses" : "changes"; d[lk] = Lst(d, lk).Where(x => { var o1 = x as Dictionary<string, object>; string s1 = S(o1, "start"); if (s1 == "") s1 = S(o1, "time"); DateTime t1; return !DateTime.TryParse(s1, CultureInfo.InvariantCulture, DateTimeStyles.None, out t1) || t1 >= w.From && t1 < w.To; }).ToList(); }
            Say(tool, a, d, w, r, M, t); if (oneDay) for (int i = 0; i < r.Text.Count; i++) r.Text[i] = Regex.Replace(r.Text[i], @"\b(?:in )?the last [\d.,]+ (?:hours?|days?)\b", On(w)); if (r.Text.Count == 0) r.Say(S(d, "note")); return r.Text.Count == 0 ? null : r;
        }
        static string PeriodWord(string p) { return p == "week" ? "last week" : p == "month" ? "last month" : p == "year" ? "last year" : p; }
        static string At(string s) { DateTime d; return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("ddd H:mm", CultureInfo.InvariantCulture) : s; }
        static string AtDay(string s) { DateTime d; return DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("d MMM H:mm", CultureInfo.InvariantCulture) : s; }
        static string Dur(double min) { return min < 1 ? "under a minute" : min < 90 ? N(Math.Round(min)) + " min" : (min / 60).ToString("0.0", CultureInfo.InvariantCulture) + " h"; }
        // how much of the time was watched: a quiet record is not a quiet day
        static string Seen(double pct) { return double.IsNaN(pct) || pct >= 90 ? "" : pct < 1 ? "AdeeboMeter recorded almost none of that time, so nothing here doesn't mean nothing happened." : "AdeeboMeter recorded " + N(Math.Round(pct)) + "% of that time; the rest isn't known (it was closed, or the PC was off)."; }

        static void Say(string tool, Dictionary<string, object> a, Dictionary<string, object> d, When w, R r, Monitor M, string t)
        {
            string note = S(d, "note"); double cov = D(Obj(d, "coverage"), "coverage_pct");
            switch (tool)
            {
                case "what_happened":
                    {
                        double n = D(d, "incidents_total"), ch = D(d, "changes_total"); int maj = Rows(d, "incidents").Count(x => S(x, "major") == "yes"); r.Chips.Add(Open("changes"));
                        string nk = S(d, "not_known"); if (n == 0 && nk != "") r.Say(w.Say + ": " + nk + ".");
                        else r.Say(w.Say + ": " + (n == 0 ? cov < 1 ? "nothing was recorded" : "no problems recorded" : N(n) + (n == 1 ? " problem" : " problems")) + (cov < 1 && n == 0 ? "" : ", " + N(ch) + (ch == 1 ? " change" : " changes")) + ".").Say(Seen(cov));
                        foreach (var i in Rows(d, "incidents")) { string pr = S(i, "probable"); r.Say("• " + At(S(i, "start")) + ", " + Dur(D(i, "minutes")) + ": " + Cut(S(i, "title"), 130) + (pr == "" ? "" : pr.StartsWith("Can't tell", StringComparison.Ordinal) ? " " + pr : " Probably: " + Low(pr))); }
                        if (n > 3) r.Say("(the 3 biggest; the rest is in What's happened)");
                        var pg = Rows(d, "programs").Take(3).Select(x => S(x, "program")).ToList(); if (pg.Count > 0) r.Say("Busiest programs then: " + string.Join(", ", pg.Select(Culprit.English)) + ".");
                        var cs = Lst(d, "changes").OfType<string>().Where(x => x.IndexOf("On Wi-Fi", StringComparison.Ordinal) < 0 && x.IndexOf("gateway", StringComparison.Ordinal) < 0).Take(3).ToList(); foreach (var x in cs) r.Say("• changed: " + Cut(x, 140));
                        break;
                    }
                case "away_summary":
                    if (S(d, "from") == "") { r.Say("I have no time away on record in the last 12 hours (2 hours or more without the keyboard or mouse, or asleep).").Say("Ask \"what happened last night\" for a set time."); break; }
                    r.Say("You were away " + Dur(D(d, "minutes_away")) + ", from " + At(S(d, "from")) + " to " + At(S(d, "to")) + ". Watched: " + Dur(D(d, "minutes_watched")) + ".");
                    r.Say("Data: " + Mb(D(d, "downloaded_mb")) + " down, " + Mb(D(d, "uploaded_mb")) + " up. Dropouts: " + S(d, "dropouts") + ". Updates: " + S(d, "updates") + ". Apps online for the first time: " + S(d, "apps_online_first_time") + ". New at start-up: " + S(d, "new_startup_items") + ".").Say(note); r.Chips.Add(Open("changes")); break;
                case "compare":
                    {
                        string pa = S(a, "a"), pb = S(a, "b"), mt = S(a, "metric"), un = S(d, "unit"); double va = D(d, pa), vb = D(d, pb), us = D(d, "usual_this_hour_of_the_week");
                        string nm = mt == "internet" ? "Ping to the internet" : mt == "router" ? "Ping to your router" : mt == "loss" ? "Lost packets" : mt == "cpu" ? "Processor" : mt == "memory" ? "Memory" : mt == "down" ? "Download traffic" : "Upload traffic";
                        Func<string, string> pw = p => p == "today" ? "today" : p == "yesterday" ? "yesterday" : p == "week" ? "the last 7 days" : p == "month" ? "the last 30 days" : "the last year"; string u = un == "ms" ? " ms" : un == "Mb/s" ? " Mb/s" : "%";
                        Func<double, string> v = x => double.IsNaN(x) ? "not enough recorded" : N(x) + u;
                        r.Say(nm + ", the usual value: " + pw(pa) + " " + v(va) + ", " + pw(pb) + " " + v(vb) + ".");
                        if (!double.IsNaN(va) && !double.IsNaN(vb))
                        {
                            double df = va - vb, tol = Math.Max(un == "ms" ? 3 : mt == "loss" ? 0.5 : mt == "cpu" || mt == "memory" ? 5 : 0.5, Math.Abs(vb) * 0.15); bool delay = mt == "internet" || mt == "router" || mt == "loss";
                            r.Say(Math.Abs(df) <= tol ? "About the same." : delay ? (df > 0 ? "Worse " : "Better ") + pw(pa) + "." : (df > 0 ? "Higher " : "Lower ") + pw(pa) + ".");
                        }
                        double min = D(d, pa + "_minutes"); if (pa == "today" && min < 60) r.Say("Today has " + N(min) + " measured minutes so far, so that is early to judge.");
                        if (!double.IsNaN(us)) r.Say("Normal for this hour of the week: " + N(us) + u + ".");
                        if (mt == "internet" && Regex.IsMatch(t, @"\b(?:speed|slow\w*|fast\w*)\b", Ic)) r.Say("This is the delay, not the download speed: speed is only known when a speed test runs.");
                        r.Chips.Add(Open("replay")); break;
                    }
                case "storage_growth":
                    {
                        var g = Rows(d, "grew_most"); r.Chips.Add(Open("storage")); if (g.Count == 0) { r.Say("Nothing to compare yet. " + note); break; }
                        r.Say(S(d, "drive") + " over " + S(d, "months") + " months: " + S(d, "used_gb_first") + " GB used then, " + S(d, "used_gb_now") + " GB now. Grew most:"); foreach (var x in g.Take(5)) r.Say("• " + S(x, "folder") + ": +" + S(x, "gb_grew") + " GB"); break;
                    }
                case "security_events":
                    {
                        var l = Rows(d, "changes").GroupBy(x => S(x, "text")).Select(x => x.First()).ToList(); r.Chips.Add(Open("secview")); string sp = S(a, "hours") == "24" ? "the last 24 hours" : "the last " + N(D(a, "hours") / 24) + " days";
                        bool held = Cfg.Paused && Cfg.SecWatch && Cfg.History; if (S(d, "watching") != "yes" && !held) { r.Say("I can't say: Watch my security or History is off, so nothing was written down. " + note); break; }
                        if (held) r.Say("Recording is paused, so anything since then is missing."); bool port = Regex.IsMatch(t, @"\b(?:ports?|listen\w*)\b", Ic); if (port) l = l.Where(x => Regex.IsMatch(S(x, "text"), @"waiting for connections|\bport\b", Ic)).ToList();
                        if (port) r.Say(l.Count == 0 ? "No program was seen opening a port in " + sp + "." : N(l.Count) + (l.Count == 1 ? " program" : " programs") + " seen opening a port in " + sp + ", newest first:");
                        else r.Say(l.Count == 0 ? "Nothing new was seen in " + sp + ". I watch for: " + S(d, "watched") + ". That is not the same as \"safe\"." : N(l.Count) + (l.Count == 1 ? " thing" : " things") + " worth knowing in " + sp + ", newest first:");
                        foreach (var x in l.Take(5)) r.Say("• " + At(S(x, "time")) + ": " + Cut(S(x, "text"), 160)); if (l.Count > 5) r.Say("(and " + (l.Count - 5) + " more in My Security)");
                        r.Chips.Add(Chip("Run Is this PC secure?", "run_check", Args("id", "pcsecure", "inputs", new List<object>()))); break;
                    }
                case "privacy_log":
                    {
                        bool cam = Regex.IsMatch(t, @"\b(?:camera|webcam)\b", Ic), mic = Regex.IsMatch(t, @"\b(?:mic|microphone|listening)\b", Ic); var l = Rows(d, "uses").Where(x => cam == mic || S(x, "what") == (cam ? "camera" : "microphone")).ToList(); r.Chips.Add(Open("privacy")); string wh = cam == mic ? "camera or microphone" : cam ? "camera" : "microphone", sp = "the last " + S(a, "days") + (S(a, "days") == "1" ? " day" : " days");
                        if (note.StartsWith("Each use is kept", StringComparison.Ordinal)) { r.Say("I can't say: " + Low(note)); break; }
                        if (Cfg.Paused) r.Say("Recording is paused, so anything since then is missing.");
                        r.Say(l.Count == 0 ? "No use of the " + wh + " on record in " + sp + ", in Windows' own list." : "The " + wh + " in " + sp + ":"); foreach (var g in l.GroupBy(x => S(x, "app") + "|" + S(x, "what")).OrderByDescending(x => x.Count()).Take(5)) r.Say("• " + S(g.First(), "app") + " (" + S(g.First(), "what") + "): " + Times(g.Count()) + ", " + Dur(g.Sum(x => double.IsNaN(D(x, "minutes")) ? 0 : D(x, "minutes"))) + ", last " + AtDay(S(g.First(), "start"))); break;
                    }
                case "app_passport":
                    {
                        string ap = S(a, "app"); r.Chips.Add(Open("passport"));
                        if (S(d, "found") == "no")
                        {
                            AppStat run; lock (M.L) run = M.Apps.FirstOrDefault(x => x.Name.Equals(ap, StringComparison.OrdinalIgnoreCase)) ?? M.Apps.FirstOrDefault(x => ap.Length >= 4 && x.Name.IndexOf(ap, StringComparison.OrdinalIgnoreCase) >= 0);
                            if (run != null) r.Say(Culprit.English(run.Name) + " is running now: " + (run.NoCpu ? "processor not read yet" : Pc(run.Cpu) + " of the processor") + ", " + Mb(run.Mem / 1048576.0) + " of memory" + (run.Count > 1 ? ", " + run.Count + " processes" : "") + ".").Say("It isn't in Windows' list of installed apps, so there is no passport for it.");
                            else { var cl = Lst(d, "close").OfType<string>().ToList(); r.Say("No installed or running app called \"" + ap + "\"." + (cl.Count > 0 ? " Did you mean " + string.Join(", ", cl) + "?" : "")); } break;
                        }
                        var pc = Obj(d, "pc_30_days"); var ne = Obj(d, "network"); var pv = Obj(d, "privacy_7_days");
                        r.Say(S(d, "app") + (S(d, "version") != "" ? " " + S(d, "version") : "") + (S(d, "publisher") != "" ? ", by " + S(d, "publisher") : "") + ". Signed by: " + S(d, "signed_by") + ".");
                        r.Say(D(pc, "sessions") > 0 ? "Last 30 days: " + S(pc, "hours") + " h in " + S(pc, "sessions") + " sessions, up to " + Mb(D(pc, "memory_mb_highest")) + " of memory, crashes: " + S(pc, "crashes") + "." : "Not seen running in the last 30 days.");
                        string dn = double.IsNaN(D(ne, "down_bytes_30_days")) ? S(ne, "down_bytes_30_days") : Storage.Size((long)D(ne, "down_bytes_30_days")) + " down" + (double.IsNaN(D(ne, "up_bytes_30_days")) ? "" : ", " + Storage.Size((long)D(ne, "up_bytes_30_days")) + " up");
                        r.Say("Internet in 30 days: " + dn + ". Connected now to " + (double.IsNaN(D(ne, "places_connected_now")) ? "an unknown number of" : S(ne, "places_connected_now")) + " places.");
                        r.Say("Camera " + Times(D(pv, "camera_uses")) + ", microphone " + Times(D(pv, "microphone_uses")) + " in 7 days" + (S(pv, "starts_with_windows") != "" ? "; starts with Windows: " + S(pv, "starts_with_windows") : "") + ".");
                        var lk = Lst(d, "worth_a_look").OfType<string>().ToList(); if (lk.Count > 0) r.Say("Worth a look: " + string.Join("; ", lk) + "."); if (Regex.IsMatch(t, @"\bsafe\b", Ic)) r.Say("I can't call an app safe. These are the facts I have on it."); break;
                    }
                case "sessions":
                    {
                        var l = Rows(d, "programs"); string kd = S(a, "kind"), sp = "in the last " + S(a, "days") + (S(a, "days") == "1" ? " day" : " days"); if (l.Count == 0) { r.Say("No " + (kd == "game" ? "games" : kd == "call" ? "calls" : S(a, "app") != "" ? S(a, "app") + " sessions" : "sessions") + " on record " + sp + ".").Say(Seen(cov)); break; }
                        r.Say((kd == "game" ? "Games " : kd == "call" ? "Calls " : "Programs ") + sp + ": " + N(Math.Round(l.Sum(x => D(x, "hours")), 1)) + " h."); foreach (var x in l.Take(5)) r.Say("• " + S(x, "program") + ": " + S(x, "hours") + " h, " + S(x, "sessions") + (S(x, "sessions") == "1" ? " session" : " sessions") + (D(x, "lag_spikes_per_hour") > 0 ? ", " + S(x, "lag_spikes_per_hour") + " lag spikes an hour" : "")); r.Say(Seen(cov)); break;
                    }
                case "incidents":
                    {
                        var l = Rows(d, "incidents"); string sp = "in the last " + S(a, "days") + (S(a, "days") == "1" ? " day" : " days"); r.Chips.Add(Open("changes"));
                        string nk = S(d, "not_known"); r.Say(l.Count == 0 ? (nk != "" ? "I can't say: " + nk + "." : "No problems recorded " + sp + ".") : (l.Count >= 100 ? "100 or more" : N(l.Count)) + (l.Count == 1 ? " problem " : " problems ") + sp + ", " + N(l.Count(x => S(x, "major") == "yes")) + " of them major. The newest:");
                        foreach (var x in l.Take(5)) r.Say("• " + AtDay(S(x, "start")) + (S(x, "open") == "yes" ? " (still open)" : "") + ": " + Cut(S(x, "title"), 130)); r.Say(Seen(cov)); break;
                    }
                case "seen_before":
                    {
                        double n = D(d, "times_in_the_year"); string kd = S(a, "kind"), nm = kd == "wifi" ? "Wi-Fi trouble" : kd == "gw" ? "Router trouble" : kd == "dns" ? "Name (DNS) trouble" : "The internet going quiet"; r.Chips.Add(Open("changes"));
                        r.Say(n == 0 ? nm + " is not in the kept history." : nm + ": " + Times(n) + " in the kept history, " + Times(D(d, "last_7_days")) + " in the last 7 days" + (kd == "inet" && !double.IsNaN(D(d, "outages_last_7_days")) ? " (outages that weren't your PC or router: " + N(D(d, "outages_last_7_days")) + ")" : "") + ". Last: " + AtDay(S(d, "last_time")) + "."); r.Say("Counted since " + S(d, "counted_since") + ", while AdeeboMeter was running."); break;
                    }
                case "isp_passport":
                    {
                        var l = Rows(d, "months"); r.Chips.Add(Chip("Run Letter to my provider", "run_check", Args("id", "letter", "inputs", new List<object>()))); if (l.Count == 0) { r.Say(note); break; }
                        r.Say("Your line, month by month:"); foreach (var x in l.Take(6)) r.Say("• " + S(x, "month") + " on " + S(x, "network") + ": ping " + S(x, "internet_ms") + " ms, slowest 5% " + S(x, "internet_slow_5pct_ms") + " ms, lost " + Pc(D(x, "loss_pct")) + ", from " + S(x, "hours_measured") + " hours measured"); if (l.Count == 1) r.Say("One month so far: too little to say better or worse."); break;
                    }
                case "networks":
                    { var l = Rows(d, "networks"); r.Say(l.Count == 0 ? "No networks on record in the last 30 days." : "Networks this PC used in the last 30 days:"); foreach (var x in l.Take(8)) r.Say("• " + S(x, "network") + ": " + S(x, "hours_in_30_days") + " h, looks like " + S(x, "kind")); r.Chips.Add(Open("link")); break; }
                case "sites":
                    { var l = Rows(d, "sites"); if (l.Count == 0) { r.Say(note); r.Chips.Add(Chip("Run My sites", "run_check", Args("id", "mysites", "inputs", new List<object>()))); break; } r.Say("Your pinned sites, last 7 days:"); foreach (var x in l.Take(6)) r.Say("• " + S(x, "site") + ": answered " + Pc(D(x, "worked_pct")) + " of " + S(x, "checks") + " checks"); break; }
                case "world_snapshot":
                    {
                        r.Chips.Add(Open("world")); var to = Rows(d, "aimed_at"); if (to.Count == 0) { r.Say(note); break; } r.Say("Web attacks in the last 7 days (Cloudflare Radar, taken " + AtDay(S(d, "taken")) + "):");
                        r.Say("• aimed at: " + string.Join(", ", to.Take(4).Select(x => S(x, "country") + " " + Pc(D(x, "pct"))))).Say("• from machines in: " + string.Join(", ", Rows(d, "comes_from").Take(4).Select(x => S(x, "country") + " " + Pc(D(x, "pct")))));
                        var y = Obj(d, "your_country"); if (y != null && S(y, "aimed_here_pct") != "") r.Say("Your country: " + Pc(D(y, "aimed_here_pct")) + " of them, place " + S(y, "aimed_here_rank") + "."); r.Say("Where a machine stands doesn't say who is behind it."); break;
                    }
                case "my_internet":
                    {
                        r.Chips.Add(Open("mynet")); var cs = Rows(d, "countries"); if (cs.Count == 0 && Rows(d, "apps").Count == 0)
                        {
                            List<Conn> cn = M.Connections(false).Where(x => x.State == "ESTABLISHED" && Watch.IsPublic(x.RemoteIp)).ToList(); var by = cn.GroupBy(x => x.Proc).OrderByDescending(x => x.Count()).Take(5).ToList();
                            if (by.Count == 0) { r.Say("No open connections to the internet are read yet. Internet traffic shows them, with the countries."); break; }
                            r.Say("Open connections to the internet now: " + cn.Count + ", to " + cn.Select(x => x.RemoteIp).Distinct().Count() + " addresses. By program:"); foreach (var g in by) r.Say("• " + g.Key + ": " + g.Count()); r.Say("Internet traffic adds the countries once it is opened."); break;
                        }
                        r.Say("Seen in " + Dur(D(d, "watched_seconds") / 60) + " of watching: " + S(d, "connections_seen") + " connections, " + (d.ContainsKey("open_now") && d["open_now"] != null ? S(d, "open_now") + " open now." : S(d, "open_when_seen") + " were open at " + S(d, "seen_at") + ".")); r.Say("Countries: " + string.Join(", ", cs.Take(6).Select(x => S(x, "country") + " (" + S(x, "connections") + ")")) + "."); r.Say("Programs: " + string.Join(", ", Rows(d, "apps").Take(5).Select(x => S(x, "app"))) + "."); r.Say(note); break;
                    }
                case "devices_and_drivers":
                    { r.Chips.Add(Chip("Run Drivers, device problems and USB history", "run_check", Args("id", "drivers", "inputs", new List<object>()))); foreach (var kv in new[] { "screens", "usb", "drivers" }) { var l = Lst(d, kv).OfType<string>().ToList(); if (l.Count > 0) r.Say((kv == "usb" ? "USB" : char.ToUpperInvariant(kv[0]) + kv.Substring(1)) + ": " + string.Join("; ", l.Take(6).Select(x => Cut(x, 70))) + (l.Count > 6 ? "; and " + (l.Count - 6) + " more" : "")); } if (r.Text.Count == 0) r.Say(note + " The check below reads them now."); break; }
                case "anomalies":
                    { var l = Rows(d, "anomalies"); r.Say(l.Count == 0 ? "Nothing stands out against this hour's normal." : "What stands out now:"); foreach (var x in l.Take(5)) r.Say("• " + Nice(S(x, "finding"))); r.Say(D(d, "normal_hours") < 8 ? note : ""); r.Chips.Add(Open("overview")); break; }
                case "coverage":
                    { r.Say("Recorded: " + Dur(D(d, "recorded_minutes")) + " of the last " + Dur(D(d, "asked_minutes")) + " (" + Pc(D(d, "coverage_pct")) + ")."); var l = Lst(d, "gaps").OfType<string>().ToList(); if (l.Count > 0) r.Say("Longest gap " + Dur(D(d, "longest_gap_minutes")) + ". Gaps: " + string.Join("; ", l.Take(4)) + "."); r.Say("In a gap AdeeboMeter was closed, or the PC was off or asleep."); break; }
                case "differences":
                    {
                        var l = Rows(d, "changes").Where(x => S(x, "kind") != "net" || S(x, "what").IndexOf("gateway", StringComparison.Ordinal) < 0).GroupBy(x => S(x, "what")).Select(x => x.First()).ToList(); int net = Rows(d, "changes").Count - l.Count; string sp = D(a, "hours") <= 24 ? "the last 24 hours" : "the last " + N(D(a, "hours") / 24) + " days"; r.Chips.Add(Open("changes"));
                        r.Say(l.Count == 0 ? "Nothing was noticed as changed on this PC in " + sp + "." : N(l.Count) + (l.Count == 1 ? " change" : " changes") + " noticed in " + sp + ", newest first:"); foreach (var x in l.Take(6)) r.Say("• " + AtDay(S(x, "time")) + ": " + Cut(S(x, "what"), 150)); if (net > 0) r.Say("(and the network connecting again " + Times(net) + ")"); r.Say("Most of these are noticed once a day, so the time is when it was seen."); break;
                    }
                case "ai_cost":
                    {
                        var l = Rows(d, "per_day"); r.Chips.Add(Open("ai")); double h = l.Sum(x => D(x, "agent_hours")), tin = l.Sum(x => D(x, "tokens_in")), tout = l.Sum(x => D(x, "tokens_out")), wh = l.Sum(x => D(x, "energy_wh_estimated"));
                        r.Say("AI agents in the last " + S(a, "days") + " days: " + N(Math.Round(h, 1)) + " agent hours, about " + N(Math.Round(wh / 1000, 2)) + " kWh (an estimate)."); r.Say(tin + tout > 0 ? "Tokens counted: " + N(tin) + " in, " + N(tout) + " out." + (S(d, "counting_tokens") == "yes" ? "" : " Count tokens is off now, so this isn't all of them.") : S(d, "counting_tokens") == "yes" ? "No tokens counted yet." : "Tokens aren't counted: Count tokens is off.");
                        r.Say(Rows(d, "plan_list").Count == 0 ? "The cost isn't known: add your AI plans on AI & Agents and I can work it out." : "Your plans for these days: " + S(d, "currency") + S(d, "plans_cost_for_these_days") + "."); break;
                    }
                case "agents":
                    {
                        var l = Rows(d, "agents"); r.Chips.Add(Open("ai")); r.Say(S(d, "read_at") == "not yet" ? "The agents aren't read yet: that happens once a minute. Ask again in a moment." : l.Count == 0 ? "No AI agent or model is running now." : N(l.Count) + (l.Count == 1 ? " AI program" : " AI programs") + " running (read at " + S(d, "read_at") + "):");
                        foreach (var x in l.Take(6)) { var pb = Lst(x, "problems").OfType<string>().ToList(); r.Say("• " + S(x, "instance") + ": " + S(x, "status") + ", " + Pc(D(x, "cpu_pct")) + " of the processor, " + Mb(D(x, "memory_mb")) + (pb.Count > 0 ? " - " + string.Join("; ", pb) : "")); } if (l.Count > 0) r.Say("Which program and how busy: what it writes or reads isn't looked at."); break;
                    }
                case "agent_history":
                    { r.Chips.Add(Open("ai")); var l = Rows(d, "agents"); r.Say(l.Count == 0 ? "No agent sessions on record." : "AI agents in the last " + S(a, "days") + " days:"); foreach (var x in l.Take(6)) r.Say("• " + string.Join(", ", x.Where(kv => kv.Value is string || kv.Value is double).Take(5).Select(kv => kv.Value is string ? (string)kv.Value : kv.Key.Replace('_', ' ') + " " + N((double)kv.Value)))); r.Say(Seen(cov)); break; }
                case "can_i_start":
                    {
                        string v = S(d, "verdict"); var ms = Obj(d, "measured"); double cpu = D(ms, "cpu_pct"); bool full = v == "ready" && cpu >= 90; string why = string.Join("; ", Lst(d, "why").OfType<string>());
                        r.Say(full ? "You can, but the processor is already at " + Pc(cpu) + ": it will be slow, and so will the rest." : v == "ready" ? "Yes, nothing is in the way right now." : (v == "reduce" ? "Yes, but smaller" : v == "wait" ? "Better wait" : v == "no" ? "No" : "I can't say") + ": " + why + ".");
                        r.Say("Now: processor " + Pc(cpu) + ", free memory " + S(ms, "memory_free_gb") + " GB, free disk " + S(ms, "disk_free_gb") + " GB, ping " + S(ms, "internet_ms") + " ms."); break;
                    }
                case "parts":
                    { var l = Rows(d, "parts"); r.Chips.Add(Chip("Run Battery health", "run_check", Args("id", "battery", "inputs", new List<object>()))); if (l.Count == 0) { /* nothing is known yet: what it says is what can be run */ r.Did[0] = "need:battery"; r.Ctx["did"] = "need:battery"; r.Say("The parts aren't on record yet: they are read once a day. The battery check reads it now."); break; } r.Say("Parts, and since when I know them:"); foreach (var x in l.Take(8)) r.Say("• " + S(x, "part") + ": " + S(x, "name") + ", since " + S(x, "since")); var rd = Lst(d, "readings").OfType<string>().ToList(); if (rd.Count > 0) r.Say("Latest readings: " + string.Join("; ", rd.Skip(Math.Max(0, rd.Count - 3)))); break; }
                case "gpu_now":
                    {
                        r.Chips.Add(Open("gpu")); r.Say(S(d, "verdict")); double tot = D(d, "memory_total_mb"), used = D(d, "memory_used_mb"), sh = D(d, "shared_used_mb"); r.Say(S(d, "card") + ": " + Pc(D(d, "busy_pct")) + " busy, " + (S(d, "integrated") == "yes" ? "it shares the PC's memory (" + Mb(sh) + " in use)" : Mb(used) + " of " + Mb(tot) + " of its memory in use") + ".");
                        if (!double.IsNaN(D(d, "temperature_c"))) r.Say("Temperature: " + S(d, "temperature_c") + " °C."); else if (Regex.IsMatch(t, @"\b(?:hot|temperature|temp|heat|warm)\b", Ic)) r.Say("Its temperature can't be read here: that needs an NVIDIA card with its own tool installed.");
                        var l = Rows(d, "programs"); if (l.Count > 0) r.Say("Used by: " + string.Join(", ", l.Take(4).Select(x => S(x, "program") + " (" + Pc(D(x, "busy_pct")) + ", " + Mb(D(x, "memory_mb")) + ")")) + "."); break;
                    }
                case "hardware_now":
                    {
                        r.Chips.Add(Open("hw")); var p = Obj(d, "processor"); var m = Obj(d, "memory"); r.Say("Processor: " + S(p, "Processor") + ".").Say("Memory: " + S(m, "In use") + ".");
                        foreach (var x in Lst(d, "disks").Take(3)) { var dd = x as Dictionary<string, object>; r.Say("Disk: " + (dd != null ? string.Join(", ", dd.Values.OfType<string>().Take(3)) : x as string)); }
                        var h = Rows(d, "holding_back"); if (h.Count > 0) { r.Say(S(d, "verdict") + ":"); foreach (var x in h.Take(4)) r.Say("• " + S(x, "what")); } else r.Say(S(d, "verdict")); var er = Rows(d, "errors_in_30_days"); if (er.Count > 0) { r.Say("In the last 30 days, not what slows it now:"); foreach (var x in er.Take(3)) r.Say("• " + S(x, "what")); } break;
                    }
                case "ai_lab":
                    { r.Chips.Add(Open("ai")); var l = Rows(d, "models"); if (l.Count == 0) { r.Say(note != "" ? note : "No local models found."); break; } r.Say("Models here:"); foreach (var x in l.Take(6)) r.Say("• " + string.Join(", ", x.Values.OfType<string>().Take(3))); break; }
                case "diagnoses":
                    { var l = Rows(d, "diagnoses"); r.Chips.Add(Open("changes")); if (l.Count == 0) { r.Say("No finished check in the last hour. Ask me to run What's wrong? for a new one."); r.Offer = Chip("Run What's wrong? (up to a minute)", "whats_wrong"); r.Chips.Insert(0, r.Offer); break; } foreach (var x in l.Take(4)) r.Say("• " + At(S(x, "time")) + ": " + S(x, "headline") + (S(x, "confidence") != "" ? " (" + S(x, "confidence") + ")" : "")); break; }
                default: r.Say(note); break;
            }
        }
        static string Nice(string s) { return (s ?? "").Replace("cpu_pct up:", "processor higher, in %:").Replace("memory_pct up:", "memory higher, in %:").Replace("cpu_pct", "processor %").Replace("memory_pct", "memory %").Replace("internet_ms", "ping (ms)").Replace("router_ms", "router (ms)").Replace("_", " "); }
    }

    sealed partial class FullView
    {
        internal List<string> ToolIds() { return Tools2().Select(t => t.Id).ToList(); }
        internal List<string> SetLabels() { return SetItems().Select(i => i.Label).ToList(); }   /* the self-test: every setting Ask points at is on the page */
    }
}
