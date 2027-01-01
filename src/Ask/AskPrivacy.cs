// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Ask's answers from the Privacy page (1 Jan 2027): what looked unusual, which apps began to go online, this week against the
// last, whether a site is a tracker, and what the DNS server blocks. It says what was seen, what is a guess and what isn't known.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static partial class AskDo
    {
        const string PvAppRe = @"\b(?:app|apps|application|applications|program|programs|software)\b", PvNetRe = @"\b(?:communicat\w*|online|internet|connect\w*|talk\w*|going out|phon\w+ home)\b";
        // which of the questions this is, by its words; "" when it is none of them
        internal static string PvKind(string t)
        {
            if (Is(t, @"\btracker\b|\btracking (?:site|domain|website)\b") && Is(t, @"[a-z0-9-]+\.[a-z]{2,}") && !Is(t, @"\bdns\b")) return "site";
            if (Is(t, @"\bdns\b") && Is(t, @"\b(?:block\w*|filter\w*)\b") && Is(t, @"\b(?:track\w*|ads?|adverts?|advertis\w*|malware|dangerous|adult|porn|anything|what|which|sites|domains)\b") && !Is(t, @"^(?:how (?:do|can|to)|can you|please|block|set)\b")) return "dns";
            if (Is(t, PvAppRe) && Is(t, PvNetRe) && Is(t, @"\b(?:start\w*|began|begun|recent\w*|new|newly|lately|first)\b") && !Is(t, @"\b(?:startup|start up|starts? with|restart\w*|slow\w*|install\w*)\b")) return "began";
            if (Is(t, @"\b(?:unusual|out of the ordinary|abnormal|odd|weird|strange)\b") && Is(t, @"\b(?:anything|something|happen\w*|activity|any)\b") && !Is(t, @"\b(?:noise|sound|smell|error|message|window|pop ?up|slow\w*|ping|wi-?fi|signal|speed|computer|pc)\b")) return "unusual";
            if (Is(t, @"\b(?:chang\w*|different|new)\b") && Is(t, @"\b(?:compared? (?:to|with)|since|from|than|versus|vs)\b.{0,12}\blast week\b") && !Is(t, @"\b(?:ping|speed|slow\w*|wi-?fi|battery|driver\w*|disk|storage)\b")) return "week";
            return "";
        }
        static R PvAnswer(string t, When w)
        {
            string kd = PvKind(t); if (kd == "") return null; var r = New("priv:" + kd, w, t); r.Chips.Add(Open("privacy")); if (dry) return r; var now = DateTime.Now;
            if (kd == "site") return PvSiteSay(t, r);
            if (kd == "dns") return PvDnsSay(r, Trackers.Last, now);
            if (!Cfg.History || !Cfg.SecWatch) return r.Say("I can't say: Watch my security or History is off, so nothing was written down.");
            if (Cfg.Paused) r.Say("Recording is paused, so anything since then is missing.");
            bool learn = AppNet.Learning(now); string half = learn ? "I have watched your apps for less than " + AppNet.LearnDays + " days, so I can't tell usual from unusual yet." : "";
            if (kd == "began")
            {
                var from = w != null && w.Given && w.From != DateTime.MinValue ? w.From : now.AddDays(-7); var to = w != null && w.Given && w.To != DateTime.MinValue ? w.To : now;
                var seen = Ledger.Events(from).Where(e => e.T <= to && e.Text.IndexOf(" went online for the first time", StringComparison.Ordinal) > 0).Select(e => new { App = AppNet.Nice(e.Text.Substring(0, e.Text.IndexOf(" went online for the first time", StringComparison.Ordinal))), e.T })
                    .Concat(AppNet.Events(from).Where(e => e.T <= to && e.Kind == "new").Select(e => new { App = AppNet.Nice(e.App), e.T })).GroupBy(z => z.App, StringComparer.OrdinalIgnoreCase).Select(z => z.OrderBy(v => v.T).First()).OrderByDescending(z => z.T).ToList();
                string when = w != null && w.Given && w.From != DateTime.MinValue ? "then" : "in the last 7 days";
                r.Say(seen.Count == 0 ? "No app was seen going online for the first time " + when + "." : N(seen.Count) + (seen.Count == 1 ? " app" : " apps") + " seen going online for the first time " + when + ", newest first:"); foreach (var e in seen.Take(6)) r.Say("• " + e.App + ", " + Low(AtDay(Iso2(e.T)))); if (seen.Count > 6) r.Say("(and " + (seen.Count - 6) + " more)");
                var again = AppNet.Events(from).Where(e => e.T <= to && e.Kind == "quiet").ToList(); if (again.Count > 0) r.Say("Talking again after weeks of quiet: " + string.Join(", ", again.Take(4).Select(e => AppNet.Nice(e.App) + " (" + e.Arg + " days)")) + ".");
                return half == "" ? r : r.Say(half);
            }
            if (kd == "unusual")
            {
                bool given = w != null && w.Given && w.From != DateTime.MinValue; var from = given ? w.From : now.AddDays(-1); var to = given && w.To != DateTime.MinValue ? w.To : now; string when = given ? "then" : "in the last 24 hours";
                var l = AppNet.Events(from).Where(e => e.T <= to).Select(e => new { e.T, Text = AppNet.Say(e) }).Concat(SecWatch.Changes(from).Where(e => e.T <= to && (e.Lv == 1 || e.Lv == 2)).Select(e => new { e.T, e.Text })).GroupBy(z => z.Text, StringComparer.OrdinalIgnoreCase).Select(z => z.First()).OrderByDescending(z => z.T).ToList();
                r.Say(l.Count == 0 ? "Nothing unusual was noticed " + when + "." : N(l.Count) + (l.Count == 1 ? " thing" : " things") + " noticed " + when + ". These are observations, not warnings:"); foreach (var e in l.Take(6)) r.Say("• " + Cut(e.Text, 150) + ", " + Low(AtDay(Iso2(e.T)))); if (l.Count > 6) r.Say("(and " + (l.Count - 6) + " more)");
                var cm = SecWatch.Sessions(from).Where(s => s.Start <= to).ToList(); if (cm.Count > 0) r.Say("Camera or microphone used by: " + string.Join(", ", cm.Select(s => s.App).Distinct(StringComparer.OrdinalIgnoreCase).Take(5)) + ".");
                return half == "" ? r : r.Say(half);
            }
            // this week against the one before, from the days each app was online
            var apps = AppNet.Apps(); int d = AppNet.DayOf(now); var began = AppNet.Began; if (began == DateTime.MinValue || (now - began).TotalDays < 8) return r.Say("I can't compare yet: that needs more than a week of watching, and I have " + (began == DateTime.MinValue ? "none" : N((int)(now - began).TotalDays) + " days") + ".");
            Func<AppNet.App, bool> cur = a => a.Days.Any(z => z.D > d - 7), prev = a => a.Days.Any(z => z.D <= d - 7 && z.D > d - 14); var add = apps.Where(a => cur(a) && !prev(a)).Select(a => AppNet.Nice(a.Name)).ToList(); var gone = apps.Where(a => prev(a) && !cur(a)).Select(a => AppNet.Nice(a.Name)).ToList();
            r.Say("This week against the week before:"); r.Say("• Online now but not the week before: " + Few(add)); r.Say("• Online the week before but not now: " + Few(gone)); var ch = SecWatch.Changes(now.AddDays(-7)); r.Say("• Security changes noted this week: " + ch.Count + (ch.Count > 0 ? ", the latest: " + Cut(ch[0].Text, 120) : ""));
            if ((now - began).TotalDays < 14) r.Say("The week before was only partly watched."); return r;
        }
        static string Few(List<string> l) { return l.Count == 0 ? "none" : string.Join(", ", l.Take(5)) + (l.Count > 5 ? " and " + (l.Count - 5) + " more" : ""); }
        static string Iso2(DateTime t) { return t.ToString("s", CultureInfo.InvariantCulture); }
        static R PvSiteSay(string t, R r)
        {
            var m = Regex.Match(t, @"(?:[a-z0-9_-]+\.)+[a-z]{2,}", Ic); var a = Trackers.Check(m.Value); if (a.Is < 0) return r.Say("That isn't a site's name I can look up.");
            string src = a.From == "you" ? "your own list" : a.From == "built" ? "AdeeboMeter's built-in list" : a.From == "list" ? "HaGeZi's Light list, updated " + Iso(a.At) : "";
            if (a.Is == 1) return r.Say("Yes, " + a.Rule + " is a known tracker" + (a.Owner == "" ? "" : ": " + a.Owner + ", " + (a.Kind == "ads" ? "ads" : "visitor statistics")) + ". Source: " + src + ".");
            if (a.Is == 2) return r.Say("You marked " + a.Rule + " as not a tracker.");
            return r.Say(a.Host + " is on no list here. " + (a.List ? "I looked in the built-in list and HaGeZi's Light list." : "I only have the short built-in list; a larger one can be turned on in Privacy.") + " That doesn't prove it is harmless.");
        }
        static R PvDnsSay(R r, Trackers.Dns d, DateTime now)
        {
            if (d == null || (now - d.At).TotalHours > 24) return r.Say("I haven't tested that today. Open Privacy and press Test my DNS. It asks only your own DNS server and takes a few seconds.");
            if (d.Err != "") return r.Say("The test got no answer from your DNS server to a plain question, so I can't say what it blocks.");
            Func<string, string> names = s => string.Join(", ", d.Cats.Where(c => c.Say == s).Select(c => c.Title.ToLowerInvariant())); string b = names("blocks"), so = names("some"), o = names("open"), u = names("unknown");
            r.Say("Tested " + Low(AtDay(Iso2(d.At))) + ", DNS server " + d.Server + "."); if (b != "") r.Say("• Blocks: " + b); if (so != "") r.Say("• Blocks some: " + so); if (o != "") r.Say("• Doesn't block: " + o); if (u != "") r.Say("• Couldn't tell: " + u + " (the filter may not know the test names)"); return r;
        }
    }
}
