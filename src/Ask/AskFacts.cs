// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Ask's plain facts (22 Dec 2026, round 3 of the unseen questions: "how much memory is free" got the ping, "what does jitter mean"
// got a figure, "which AI do you use" got "I can't change that"). Four kinds of question, each settled by its words before any guess:
//   a fact a page already shows (battery, free memory, antivirus, start-up, version, longest outage...) - read from that page's own source
//   what a word means - from knowledge/terms.txt and learn.txt, a definition first
//   AdeeboMeter itself (what it sends, which AI, passwords, price) - the privacy page's facts
//   "is that normal?", "you said ..." - about the answer before, and checked against the record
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
        [ThreadStatic] static bool dry;   /* Ctrl+K asks only which one it is: nothing is read then */
        static bool Is(string t, string re) { return Regex.IsMatch(t, re, Ic); }
        // a sentence that wants something done: only such a one may hear "I can't change that"
        internal static bool Request(string t)
        {
            return Is(t, @"^(?:(?:please|can you|could you|would you|will you|i want (?:you )?to|i need (?:you )?to|i would like (?:you )?to|help me(?: to)?|let us|just|now|go and|and|ok|yes|then|do not) )*(?:turn|switch|disable|enable|stop|start(?! with)|restart|reboot|shut|run|close|kill|end|quit|open|remove|uninstall|delete|erase|empty|force|limit|log ?in|get into|clean|clear|free up|block|unblock|ban|kick|install|update|upgrade|change|set|make|fix|repair|boost|speed up|optimi[sz]e|hack|crack|send|email|mail|post|buy|order|flush|reset|renew|put|move|unlock|allow|add|connect|disconnect|sleep|hibernate|lock|log ?out|sign ?out|tweak|overclock|download|defrag\w*|format|wipe|scan|check|test|measure|ping|trace|watch|get rid)\b") ||
                Is(t, @"\bhow (?:do|can|could|should|would) (?:i|you|we)\b|^how to\b|\b(?:can|could|may|should) (?:i|you) (?:turn|switch|disable|enable|stop|close|kill|remove|uninstall|delete|clean|block|install|update|change|set|make|fix|restart|reboot|shut|boost|speed|send|connect|move|free)\b|\b(?:for me|instead)$");
        }
        const string SelfRe = @"\b(?:you|your|yourself|adeebometer|this app|the app|this program|this tool|mindbot|ask(?! (?:my|the|for|a|them|him|her)\b))\b";

        // ---------------------------------------------------------------- the order: the record of what was said, a rule of thumb, itself, a word, a fact
        static R Known(string t, string near, Dictionary<string, object> c, string was, Monitor M, List<object> checks, int depth)
        {
            var now = DateTime.Now; var w = WhenIn(t, now); bool past = Past(w, now);
            return GamePing(t, M) ?? Provider(t, M) ?? Throttling(t) ?? Rule(t) ?? Self(t, near, M) ?? PvAnswer(t, w) ?? (past ? null : Meaning(t)) ?? Spans(t, near, w, M) ?? Dropped(t, near, w, M) ?? Bads(t, w, M) ?? (past || w.Ahead ? null : Fact(t, near, M));
        }

        // ---------------------------------------------------------------- "is that normal?"
        static readonly string[][] Norms = {   /* key, good up to (from, for the signal), poor from, the rule in words */
            new[] { "internet", "50", "100", "As a rule: under 50 ms is good, 50 to 100 ms is fine for most things, over 100 ms shows in games and calls." },
            new[] { "router", "10", "25", "As a rule: under 10 ms to your own router is good; over 25 ms points at the Wi-Fi or a busy router." },
            new[] { "jitter", "15", "30", "As a rule: under 15 ms is good; over 30 ms is heard in calls." },
            new[] { "loss", "0.5", "2", "As a rule: none is normal; from about 1% calls and games suffer." },
            new[] { "cpu", "80", "88", "As a rule: under 30% is normal at rest and short peaks mean nothing; near 100% for minutes makes the PC slow." },
            new[] { "memory", "80", "90", "As a rule: 40 to 80% in use is normal, Windows fills memory on purpose; over 90% it starts to use the disk and gets slow." },
            new[] { "wifi", "60", "40", "As a rule: 60% and up is good, 40 to 60% is fair, under 40% is weak." },
            new[] { "disk", "50", "90", "As a rule: short peaks are normal; a drive that is busy near 100% for minutes makes everything wait." } };
        static string RuleOf(string key) { var n = Norms.FirstOrDefault(x => x[0] == key); return n == null ? key == "down" || key == "up" ? "Traffic has no normal of its own: it is what your programs move at that moment. What your line can do is only known from a speed test." : "" : n[3]; }
        static string Judged(string key, double v)
        {
            var n = Norms.FirstOrDefault(x => x[0] == key); if (n == null || double.IsNaN(v)) return ""; double g = double.Parse(n[1], CultureInfo.InvariantCulture), p = double.Parse(n[2], CultureInfo.InvariantCulture);
            if (key == "cpu" || key == "memory") return v <= g ? "normal" : v < p ? "high" : "very high"; return key == "wifi" ? v >= g ? "good" : v >= p ? "fair" : "weak" : v <= g ? "good" : v < p ? "acceptable" : "poor";
        }
        static string Unit(string key) { var m = Measures.FirstOrDefault(x => x[0] == key); return m == null ? "" : m[4]; }
        const string NormRe = @"\b(?:normal|good|bad|ok|okay|fine|high|low|too (?:much|high|low|many|slow|big|little)|a lot|enough|worrying|a problem|healthy|acceptable|unusual|weird|strange|typical|decent|fast|slow|terrible|great)\b";
        static readonly Regex NormAsk = new Regex(@"^(?:and |so |but |ok |hmm )*(?:(?:is|was) (?:that|this|it|those|these)|are (?:those|these|they)|(?:is|was) (?:that|this) (?:number|value|figure))(?: (?:a|an|really|very|considered|too|still|any|number|value|all|supposed to be))* " + NormRe + @"(?: (?:number|value|one|thing|sign|result|speed|ping|for (?:me|this pc|my pc|a pc|this|gaming|games|calls|a laptop)|or (?:not|bad|high|low|too much|what)))*$|^(?:should i (?:worry|be worried)|do i need to worry|what is normal|what should it be|how (?:good|bad) is (?:that|it|this))(?: about (?:that|it|this))?$", Ic);
        internal static double Num1(Snap s, string key) { return s == null ? double.NaN : key == "cpu" ? Calm(s.CpuSteady, s.Cpu) : key == "memory" ? s.Mem : key == "internet" ? (s.Offline ? s.Ping : Calm(s.PingSteady, s.Ping)) : key == "router" ? Calm(s.GwSteady, s.GwMs) : key == "loss" ? Loss(s) : key == "jitter" ? s.Jitter : key == "disk" ? s.Disk : key == "down" ? s.Down : key == "up" ? s.Up : double.NaN; }
        static double Calm(double steady, double last) { return double.IsNaN(steady) ? last : steady; }   /* the middle of the last five, as Home judges: one busy second isn't a busy PC */
        static R Normal(string t, string was, Dictionary<string, object> c, Monitor M)
        {
            bool which = Is(t, @"^(?:and |so |but |ok )*(?:what(?: is| would be| counts as)?|how much is|how (?:high|low|much) (?:is|should (?:it|that) be)) ?(?:an? )?(?:good|normal|bad|okay|ok|healthy)?(?: (?:one|value|number|figure))?$") && Is(t, @"\b(?:good|normal|bad|okay|ok|healthy|should)\b"); if (!which && !NormAsk.IsMatch(t)) return null; var r = new R { Keep = true }; r.Did.Add("normal"); r.Ctx = new Dictionary<string, object>(c); string key = S(c, "metric"), norm = S(c, "norm"), q = S(c, "q"), wt = S(c, "wt");
            if (key == "" && q != "") { var l = MeasuresIn(q); if (l.Count > 0) key = MainOf(l); }
            if (norm != "") return r.Say(norm); if (which) return RuleOf(key) != "" ? r.Say(RuleOf(key)) : Vague();
            if (was.StartsWith("past:net", StringComparison.Ordinal) || was == "fact:outages" || was == "past:all")
            {
                var o = Outages.Last(M, 30); r.Chips.Add(Open("outages")); return r.Say("A line that works has no outages. In the last 30 days yours has " + N(o.Count) + " on record" + (o.Count == 0 ? "" : ", " + Dur(o.Sum(x => x.Len.TotalMinutes)) + " in all") + ". " + (o.Count == 0 ? AsShould(History.Days().Count(d => d > DateTime.Today.AddDays(-30) && d <= DateTime.Today)) : o.Count <= 2 ? "One or two short ones in a month happen on most lines." : "That is more than a good line has: Report for my provider puts them in order."));
            }
            if (key == "" || Measures.All(x => x[0] != key)) return was == "" ? Vague() : r.Say("I have nothing to compare that with. I can judge a ping, lost packets, jitter, the Wi-Fi signal, the processor, the memory and the battery: ask for example \"is my ping normal\".");
            var m = Measures.First(x => x[0] == key); var now = DateTime.Now; var w = wt == "" ? new When() : WhenIn(wt, now); double v, us; string at;
            if (wt != "" && Past(w, now)) { int col = int.Parse(m[2], CultureInfo.InvariantCulture); v = Mid(Minutes(w).Select(x => x.V[col]).Where(x => !(key == "wifi" && x < 0))); us = Usual(col, w); at = On(w); }
            else { v = key == "wifi" ? Signal(M) : Num1(M.Latest, key); us = UsualNow(key); at = "now"; }
            if (double.IsNaN(v)) return r.Say(m[3] + " " + at + ": not measured, so I can't judge it. " + RuleOf(key));
            return Judge(r, key, v, us, at, at == "now", M.VpnUp);
        }
        static double Signal(Monitor M) { int s; lock (M.L) s = M.WifiSignal; return s < 0 ? double.NaN : s; }
        static double UsualNow(string key)
        {
            double ug, un; if (key == "router" || key == "internet") { Baseline.Usual(Brain.NetKey, out ug, out un); double b = key == "router" ? ug : un; if (!double.IsNaN(b)) return b; }
            int col = int.Parse(Measures.First(x => x[0] == key)[2], CultureInfo.InvariantCulture); if (key == "disk" || key == "jitter") return double.NaN; return Mid(Minutes(DateTime.Now.AddDays(-7), DateTime.Now).Select(x => x.V[col]).Where(x => !(key == "wifi" && x < 0)));
        }
        static R Judge(R r, string key, double v, double us, string at, bool live = false, bool vpn = false)
        {
            var m = Measures.First(x => x[0] == key); string word = Judged(key, v); r.Ctx["metric"] = key;
            if (live && !double.IsNaN(us) && (key == "internet" || key == "router"))   /* Home's own rule: against what is usual on this line (a satellite line is slow every day) */
            {
                bool g = key == "router"; int q = Situation.SlowLv(v, us, g ? Situation.RouterAmber : vpn ? Situation.NetAmberVpn : Situation.NetAmber, g ? Situation.RouterRed : vpn ? Situation.NetRedVpn : Situation.NetRed, g ? Situation.RouterAmber : vpn ? Situation.NetAmberVpn : Situation.NetAmber);
                word = q == 2 ? "poor" : q == 1 ? "slower than it should be" : word == "poor" ? "slow, but fine for this line" : word;
            }
             r.Chips.Add(Open(key == "cpu" || key == "memory" ? "procs" : key == "wifi" ? "link" : "overview"));
            r.Say(m[3] + " " + at + ": " + V(m, v) + (word != "" ? " - that is " + word + "." : "."));
            if (!double.IsNaN(us)) { double tol = Math.Max(m[4] == " ms" ? 8 : key == "loss" ? 0.5 : key == "wifi" ? 8 : 10, Math.Abs(us) * 0.3), d = v - us; r.Say("Usual here is " + V(m, us) + (Math.Abs(d) <= tol ? ", so it is normal for this PC." : ", so it is " + (d > 0 ? "higher" : "lower") + " than usual.")); }
            return r.Say(RuleOf(key));
        }
        // the Windows drive by the one rule Health uses (Limits.Drive); a data drive that is full only limits what fits on it
        static string RoomNorm(string letter)
        {
            string sys = HwSpecs.SystemLetter(), rule = "Windows works best with at least 10% of its drive free";
            try { var d = new DriveInfo(letter == "" ? sys : letter); if (!d.IsReady) return rule + "."; string has = d.Name.TrimEnd('\\') + " has " + Pc(Math.Round(100.0 * d.AvailableFreeSpace / Math.Max(1, d.TotalSize))) + " free"; if (!string.Equals(d.Name.Substring(0, 1), sys, StringComparison.OrdinalIgnoreCase)) return rule + ". " + has + ": Windows isn't on it, so that only limits what fits there."; int lv = Limits.Drive(d.AvailableFreeSpace, d.TotalSize); return rule + "; " + has + ", so that is " + (lv == 0 ? "fine." : lv == 1 ? "getting tight." : "too little."); }
            catch (IOException) { return rule + "."; } catch (ArgumentException) { return rule + "."; } catch (UnauthorizedAccessException) { return rule + "."; }
        }
        static R Vague() { var r = new R(); r.Did.Add("need:what"); r.Chips.Add(Open("overview")); return r.Say("Which one do you mean? I can judge the ping, lost packets, the Wi-Fi signal, the processor, the memory, the battery, the drive's space or the last outages - for example \"is my ping good\" or \"is my memory use normal\"."); }
        // "what is a good ping", "is 80 ms bad", "is my memory use normal"
        static R Rule(string t)
        {
            if (Is(t, @"^(?:is|was|how is) (?:it|that|this|everything)(?: all)? (?:good|bad|ok|okay|fine|normal|high|low)$") && !Is(t, "everything")) return Vague();
            bool what = Is(t, @"^(?:and )?(?:what|which) (?:is|are|would be|counts as|should)\b.*\b(?:good|normal|bad|high|acceptable|ideal|healthy|recommended|decent|be)\b"), num = Is(t, @"^(?:and )?(?:is|are) (?:a |an )?\d+(?:\.\d+)? ?(?:ms|%|percent|milliseconds)?\b.*" + NormRe);
            bool mine = Is(t, @"^(?:and )?(?:is|are) (?:my|the|this) .*\b(?:normal|good|ok|okay|too high|too low|high|low|healthy|acceptable|fine)$"); if (!what && !num && !mine) return null; var l = MeasuresIn(t); string key = l.Count > 0 ? MainOf(l) : num && Is(t, @"\bms\b|milliseconds") ? "internet" : "";
            if (key == "" || Norms.All(n => n[0] != key) || Is(t, DayRe) || Is(t, @"\b(?:gpu|graphics|vram|app|program)\b") || mine && (key == "internet" && !Is(t, @"\b(?:ping|latency|delay)\b") || l.Count > 1)) return null;
            var r = new R(); r.Did.Add("fact:rule"); r.Ctx = Args("did", "fact:rule", "q", Cut(t, 200), "metric", key); var nm = Regex.Match(t, @"\d+(?:\.\d+)?");
            if (dry) return r; if (mine) { double v = key == "wifi" ? Signal(lastM) : Num1(lastM == null ? null : lastM.Latest, key); if (double.IsNaN(v)) return null; r.Did[0] = "normal"; return Judge(r, key, v, UsualNow(key), "now"); }
            if (num) { double v = double.Parse(nm.Value, CultureInfo.InvariantCulture); r.Say(N(v) + Unit(key) + " for " + (key == "internet" ? "a ping to the internet" : key == "cpu" ? "the processor" : Say1(key)) + ": " + Judged(key, v) + "."); }
            r.Say(RuleOf(key)); return r.Say("Yours: ask \"is my " + Say1(key) + " normal\".");
        }
        // several measures in one sentence: "internet" is only the place, "loss" the thing asked
        static string MainOf(List<string> ms) { return ms.Count > 1 && ms[0] == "internet" ? ms[1] : ms.Count > 1 && ms.Contains("internet") && ms[0] == "wifi" ? "wifi" : ms[0]; }

        // ---------------------------------------------------------------- "you said ..."
        static readonly Regex SaidRe = new Regex(@"^(?:but |and |so |wait |hey |ok )*(?:earlier |before |yesterday |just now )?(?:did ?(?:not|n't)? ?(?:you|adeebometer) (?:just |really )?(?:say|tell me|claim|report|write)|(?:you|adeebometer|the app|ask) (?:just |also |already |earlier |once )*(?:said|told me|claimed|say|wrote|reported|showed me|mentioned))\b(?: (?:earlier|before|just now|yesterday|to me))?[ ,:]*(?:that )?(.*)$", Ic);
        static R Told(string t, string said, Dictionary<string, object> c, Monitor M, List<object> checks)
        {
            var m = SaidRe.Match(t); if (!m.Success) return null; string claim = m.Groups[1].Value.Trim().Trim('"'); var r = new R(); r.Did.Add("said"); r.Ctx = new Dictionary<string, object>(c); if (claim == "" || claim.Split(' ').Length < 2) return r.Say("What do you mean exactly? Tell me the sentence - for example \"you said it dropped on friday\" - and I check it against the record.");
            var now = DateTime.Now; var w = WhenIn(claim, now); string line = SaidLine(claim, w, said);
            r.Say(line != "" ? "What I said here was: \"" + Cut(line, 200) + "\"" : "I didn't say that from this PC's readings in this chat.");
            if (!w.Given && S(c, "wt") != "") claim += " " + S(c, "wt"); string topic = MeasuresIn(claim).Count == 0 && !Is(claim, @"\b(?:pc|computer|laptop|app|program|battery|antivirus|firewall|storage)\b") && Is(claim, Bad) && Named(claim, M) == "" ? " internet" : "";
            string q = Regex.Replace(claim, @"^(?:it|there|the internet|my internet) (?:also |only )?", "", Ic); q = (Is(q, @"^(?:did|was|were|had)\b") ? q : "did the" + (topic != "" ? topic : "") + " " + q); if (topic == "" && !Is(claim, "^it ")) q = claim;
            var rec = Turn(Tidy(q), new Dictionary<string, object>(), M, checks, "", 2);
            if (rec == null || rec.Problem != "" || rec.Text.Count == 0 || rec.Did[0].StartsWith("no:", StringComparison.Ordinal)) { r.Chips.Add(Open("changes")); return r.Say("If a page showed it, What's happened keeps what AdeeboMeter wrote down, with the time."); }
            r.Say(rec.Did[0].StartsWith("check:", StringComparison.Ordinal) || rec.Did[0].StartsWith("act:", StringComparison.Ordinal) ? "I can look now:" : "What the record says:"); r.Text.AddRange(rec.Text); r.Chips.AddRange(rec.Chips); r.Ctx = rec.Ctx; return r;
        }
        // the line of an earlier answer the claim is about: the same day or number, and the same thing
        static string SaidLine(string claim, When w, string said)
        {
            var lines = (said ?? "").Split('\n').Select(x => x.Trim()).Where(x => x != "").ToList(); if (lines.Count == 0) return ""; var keys = new List<string>(); if (w.Given && w.Day != DateTime.MinValue) keys.Add(DayName(w.Day)); foreach (Match n in Regex.Matches(Regex.Replace(claim, DayRe, " ", Ic), @"\d+(?:\.\d+)?")) keys.Add(n.Value);
            var words = Regex.Matches(claim.ToLowerInvariant(), @"[a-z][a-z-]{3,}").Cast<Match>().Select(x => x.Value).Where(x => !Is(x, "^(?:also|that|this|with|from|were|have|been|there|then|just|only|very|yesterday|today|(?:mon|tues|wednes|thurs|fri|satur|sun)day)$")).Select(x => x.Length > 5 ? x.Substring(0, 5) : x).ToList(); bool drop = Is(claim, @"\b(?:drop\w*|down|out|outages?|offline|stopp?ed)\b");
            return lines.Where(l => keys.All(k => l.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) && (keys.Count > 0 || words.Count > 1)).Select(l => new { L = l, N = words.Count(x => l.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0) + (drop && Is(l, @"stopped answering|outage") ? 2 : 0) }).Where(x => x.N >= (keys.Count > 0 ? 1 : Math.Max(2, words.Count / 2 + 1))).OrderByDescending(x => x.N).Select(x => x.L).FirstOrDefault() ?? "";
        }

        // ---------------------------------------------------------------- about AdeeboMeter itself: the privacy page's facts
        static R Self(string t, string near, Monitor M)
        {
            if (!Is(t, SelfRe) || Request(t) && !Is(t, @"\b(?:can|could|do) you (?:see|read|look|listen|hear|work)\b")) return null; Func<string, string[], R> say = (id, l) => { var r = New("about:" + id, null, t); foreach (var x in l) r.Say(x); r.Chips.Add(Chip("Open Settings", "open:settings")); return r; };
            if (Is(t, @"\b(?:version|up to date|newest|latest|(?:update|release)d? (?:of|is|out|available))\b") && !Is(t, @"\b(?:windows|driver)") && (AppIn(t, M) == "" || Is(t, "adeebometer"))) { string v = "This is AdeeboMeter " + Program.Version + "."; return say("version", new[] { v, NewVersion.Latest != "" ? "A newer one is out: " + NewVersion.Latest + "." : NewVersion.Applies ? "The weekly look for a newer one found none." : "Whether a newer one is out isn't known here: Look for a new version is off in Settings (it is off unless you turn it on)." }); }
            if (Is(t, @"\b(?:which|what|whose|any)\b.*\b(?:ai|model|llm|gpt|engine|language model)\b.*\b(?:you|your|adeebometer|this app|the app|ask)\b|\b(?:you|adeebometer|this app|the app|ask)\b.*\b(?:which|what|an?|any|use|uses|using) (?:ai|llm|gpt|chat ?gpt|openai|claude|gemini|copilot|language model|cloud ai)\b|^(?:are|is) (?:you|this|ask) (?:really |actually |just )?(?:an? )?(?:ai|chat ?gpt|gpt|claude|gemini|copilot|robot|bot|real|human|llm|person|chatbot|language model)\b|\bwhat are you$|\bwho are you$|\b(?:chat ?gpt|openai|claude|gemini|copilot|llm)\b.*\b(?:inside|in|behind|power\w*|part of)\b.*\b(?:this app|adeebometer|you|ask)\b") && !Is(t, @"\b(?:connect|cost|agents?|running)\b"))
                return say("model", new[] { "No online AI and no language model. Ask runs on this PC: AdeeboMeter's own readings answer first, and MindBot, a small assistant built from rules and word matching, has the rest.", "Nothing you type here is sent anywhere. That is also why it understands plain questions better than long ones." });
            if (Is(t, @"\b(?:passwords?|passcodes?|credentials|pin code|bank(?:ing)?|credit card)\b") && (!Is(t, @"\b(?:wi-?fi|router|forgot|lost|reset|recover)\b") || Is(t, @"\b(?:you|adeebometer) (?:ever )?(?:know|see|have|store|save|read|steal|get|keep|send)\b"))) return say("passwords", new[] { "No. AdeeboMeter doesn't look at passwords: not in your browser, not in Windows, and it doesn't watch the keyboard.", "A password you type into one of its own tools is used for that one action and is never saved, logged or copied." });
            if (Is(t, @"\b(?:see|sees|read|reads|record|records|watch|watches|log|logs|look at|looks at|spy|spies|track|tracks|monitor|monitors|listen\w*|hear|know|access|capture|captures)\b.*\b(?:what i (?:type|write|do|say|browse|watch)|typing|keystrokes?|keyboard|screen|screenshots?|camera|microphone|webcam|messages?|e?mails?|chats?|browsing|browser|websites?|tabs?|photos?|pictures|documents?|files?|conversations?|calls?|everything)\b|\b(?:watch|watching|spy on|spying on|track|tracking|listen(?:ing)? to|record|recording|monitor|monitoring) me\b") && !Is(t, @"\b(?:if|why|whether|for me|ok|okay|slow|problems?)\b") && MeasuresIn(t).Count == 0 && !Is(t, @"\b(?:which|what) (?:apps?|programs?)\b"))
                return say("sees", new[] { "No: AdeeboMeter never watches the keyboard, the screen, the camera or the microphone, and it doesn't read your messages, your documents or the pages you visit.", "What it does see: how busy the PC and the network are, the names of running programs and the addresses they connect to, names and sizes of files when My storage scans a drive, and Windows' own list of which program used the camera or the microphone.", "It stays on this PC." });
            if (Is(t, @"\b(?:sends?|sending|sent|uploads?|shares?|collects?|leaves?|leaving|telemetry|analytics|phones? home|sells?|transmits?|reports? back|privacy|private|anonym\w*|cloud|servers?|track(?:s|ing)?)\b") && !Is(t, @"\b(?:traffic|speed|ping|to my provider|which dns|dns server)\b")) return say("sends", new[] { "No information about you: no account, no telemetry, no analytics. What it learns stays on this PC.", "What does go out: a small ping to your router and to 1.1.1.1 or 8.8.8.8 and one name lookup a minute, to measure; and what you start or turn on yourself (a speed test, the weather, the phone link, a bug report you press Send on).", "If you turn on AI assistants, what an assistant reads goes to that assistant, and an online one sends it to its own provider. That is off unless you turn it on.", "About › What leaves your PC lists each one, and each background item can be turned off." });
            if (Is(t, @"\b(?:free|cost|costs|price|pay|paid|subscription|licen[cs]e|premium|trial|buy|money|charge)\b") && !Is(t, @"\b(?:memory|space|disk|ram|tokens?|agents?|claude|codex|battery)\b")) return say("price", new[] { "AdeeboMeter is free: no account, no subscription, no trial that runs out.", "Donating is there for whoever wants to, and changes nothing in the app." });
            if (Is(t, @"\badmin\w*\b")) return say("admin", new[] { "No: AdeeboMeter never asks for administrator rights. That is why a few things stay out of reach, such as the processor's temperature and the fans." });
            if (Is(t, @"\b(?:safe|virus|malware|spyware|trust\w*|legit|scam)\b") && !Is(t, @"\b(?:find|detect|scan|my pc|protect|remove)\b")) return say("safe", new[] { "I can't vouch for myself, but these are the facts: no administrator rights, no account, no telemetry, it accepts no connection from the network, and it changes nothing on this PC without your Yes.", "About lists every connection it makes, so you can check them." });
            if (Is(t, @"\b(?:who|which company)\b.*\b(?:made|makes|built|builds|wrote|created|develop\w*|behind|owns)\b")) return say("who", new[] { "Adeeb Khan makes AdeeboMeter. It has no company behind it and no servers that keep your data." });
            if (Is(t, @"\b(?:how long|how far back|how many days|since when)\b.*\b(?:keep|kept|history|record\w*|remember|store|save|go(?:es)? back)\b")) { var d = History.Days().OrderBy(x => x).ToList(); return say("keeps", new[] { !Cfg.History ? "History is off in Settings, so nothing is kept." : "History is kept for " + N(Cfg.HistoryDays) + " days on this PC" + (d.Count > 0 ? "; it begins on " + d[0].ToString("d MMM yyyy", CultureInfo.InvariantCulture) + " and has " + N(d.Count) + (d.Count == 1 ? " day" : " days") : "") + ".", "Settings › History & data changes how long, or deletes it." }); }
            if (Is(t, @"\bwhere\b.*\b(?:stor\w*|sav\w*|keep|kept|data|files|history|settings|installed)\b")) return say("where", new[] { "On this PC only, in this folder: " + Program.DataDir + "." });
            if (Is(t, @"\b(?:work|works|run|runs|need|needs)\b.*\b(?:offline|without (?:the )?(?:internet|network)|internet|online)\b") && !Is(t, @"\b(?:how is|my internet)\b")) return say("offline", new[] { "Yes, it works without the internet: it measures this PC and says the internet is away. Only what needs it, like a speed test or the weather, has to wait." });
            if (Is(t, @"\b(?:languages?|french|spanish|arabic|bengali|chinese|german)\b") && !Request(t)) return say("languages", new[] { "AdeeboMeter's windows are in English, French, Spanish, Arabic, Bengali and Chinese (Settings › General › Language). Ask itself understands and answers in English only." });
            if (Is(t, @"\b(?:opens?|listen\w*)\b.*\bports?\b") && Is(t, @"\b(?:you|adeebometer)\b")) return say("ports", new[] { "No: AdeeboMeter accepts no connection from the network. It only gets answers to what it asked. The one thing that can ask it something is an AI assistant on this same PC, and only after you turn that on in Settings." });
            return null;
        }

        // ---------------------------------------------------------------- what a word means
        // words the knowledge files don't have, or only as a figure's name
        static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "jitter", "Jitter is how uneven the delay is: how much the time of one ping differs from the next. A steady 60 ms is easier on a call than one that varies between 20 and 100." },
            { "packet loss", "Packet loss is the share of small pieces of data (packets) that never arrive. The PC has to send them again, so a page takes longer; in a call or a game they are simply missing: the voice breaks up." },
            { "ping", "A ping is a tiny message to another machine that sends it straight back; the time until it returns is the delay, in thousandths of a second (ms). Lower is better: it is what makes games and calls feel quick, and it isn't the download speed." },
            { "bandwidth", "Bandwidth is how much data a line can carry each second, in Mb/s: how wide the road is. The delay (ping) is how long one car takes to drive it." },
            { "ram", "RAM is the PC's working memory: open programs and what you are doing in them are kept there because it is far quicker than the drive. It is emptied when the PC turns off. When it is full, Windows puts part of it on the drive and everything gets slow." },
            { "cpu", "The processor (CPU) is the part that does the computing: every program needs a share of it. At 100% for a while, everything has to wait its turn." },
            { "gpu", "The graphics card (GPU) draws the picture on the screen, and does the many small sums games, video and AI models need. It has its own memory (VRAM), or shares the PC's." },
            { "vram", "VRAM is the graphics card's own memory. Games keep their pictures in it and AI models their weights; when it is full, they get much slower." },
            { "ssd", "An SSD is a drive without moving parts: it finds files at once, where a spinning hard disk (HDD) has to turn to them. For Windows and programs it makes the biggest difference to how quick a PC feels." },
            { "gateway", "The gateway is the machine your PC hands everything to that isn't on your own network: at home that is the router." },
            { "router", "The router joins your home network to your provider's line: it gives every device an address and passes data in and out. Often it is also the Wi-Fi box and the modem." },
            { "modem", "The modem turns your provider's line (cable, phone line, fibre) into something a network can use. It is often built into the router." },
            { "firewall", "A firewall decides which connections may come in from the network, and stops the rest. Windows has its own; the router has one too." },
            { "antivirus", "An antivirus looks at files and programs for known harmful ones and stops them. Windows has its own, Microsoft Defender." },
            { "vpn", "A VPN puts your traffic in an encrypted tunnel to another place, and it goes on to the internet from there. It hides it from the network you are on, not from the VPN's owner, and it adds delay." },
            { "ip address", "An IP address is a device's number on a network, as a phone number is for a phone. Your router gives the PC one for home use; the internet sees the router's public one." },
            { "uptime", "Uptime is how long a PC or a router has been running since it last started." },
            { "bufferbloat", "Bufferbloat is delay your own traffic makes: a big download or upload fills the router's queue, and everything else - calls, games - waits behind it." },
            { "trim", "TRIM is how Windows tells an SSD which parts are free again, so the drive stays quick." },
            { "bios", "The BIOS (now UEFI) is the small program on the motherboard that wakes the parts of the PC and then starts Windows." },
            { "secure boot", "Secure Boot lets the PC start only with software that is signed, so nothing can slip in before Windows." },
            { "bitlocker", "BitLocker encrypts the drive: without your sign-in or the recovery key nobody can read it, not even in another PC." },
            { "throttling", "Throttling is slowing down on purpose. A processor or graphics card does it when it gets too hot or short of power; a provider does it to a line that has used up its data. To see whether this PC does it now, ask \"is my cpu throttling\"." },
            { "wifi 6", "Wi-Fi 6 (802.11ax) is the 2019 kind of Wi-Fi. It is faster than Wi-Fi 5, but its main gain is a home with many devices: the router serves several at once. The router and the PC must both have it. Wi-Fi 6E adds the emptier 6 GHz band." },
            { "wifi 7", "Wi-Fi 7 (802.11be) is the 2024 kind of Wi-Fi: wider lanes, and it can use two bands at the same time, so it is faster and steadier than Wi-Fi 6. The router and the PC must both have it." },
            { "wifi 5", "Wi-Fi 5 (802.11ac) is the 2013 kind of Wi-Fi, on 5 GHz. It is still quick enough for most lines; Wi-Fi 6 copes better with many devices." },
            { "fiber", "Fibre is a line that carries data as light through glass, all the way to the home at best. It is fast both ways, with a low and steady delay." },
            { "5g", "5G is the mobile network after 4G (LTE). As a home line it can be fast, but it changes with the signal and with how many people use the same mast. It isn't the same as 5 GHz Wi-Fi." },
            { "driver", "A driver is the small program that lets Windows talk to a part or a device, such as the graphics card or a printer." },
            { "cache", "A cache is a copy kept close by so that it doesn't have to be fetched again: of web pages, of addresses (DNS), of files." },
            { "mbps", "Mb/s (Mbps) is millions of bits a second, the unit internet lines are sold in. Eight bits make a byte: 100 Mb/s downloads about 12 MB a second." },
            { "telemetry", "Telemetry is a program sending its maker reports about how it is used. AdeeboMeter has none." },
            { "outage", "An outage is a time when the internet doesn't answer though this PC and its network work. A PC that is off or asleep isn't one." },
            { "malware", "Malware is any program made to do harm: viruses, spyware, programs that lock your files for money." },
            { "phishing", "Phishing is a message or page that pretends to be your bank or a shop to get your password. The address of the page gives it away." },
            { "encryption", "Encryption scrambles data so that only someone with the key can read it: a drive, a message, the way to a website (https)." },
            { "handle", "A handle is a program's hold on something in Windows - a file, a window. A program that keeps taking more and never gives them back slows down in the end." },
            { "process", "A process is one running copy of a program. One program, like a browser, can have many." },
            { "page file", "The page file is a part of the drive Windows uses when the memory (RAM) is full. It keeps programs alive, slowly." } };
        static readonly Dictionary<string, string> SameWord = new Dictionary<string, string>(StringComparer.Ordinal) { { "thermal throttling", "throttling" }, { "cpu throttling", "throttling" }, { "throttle", "throttling" }, { "wi-fi 6", "wifi 6" }, { "wifi 6e", "wifi 6" }, { "wi-fi 6e", "wifi 6" }, { "802.11ax", "wifi 6" }, { "wi-fi 7", "wifi 7" }, { "wi-fi 5", "wifi 5" }, { "fibre", "fiber" }, { "fiber internet", "fiber" }, { "fibre internet", "fiber" }, { "fiber optic", "fiber" }, { "loss", "packet loss" }, { "lost packets", "packet loss" }, { "packets lost", "packet loss" }, { "latency", "ping" }, { "lag", "ping" }, { "delay", "ping" }, { "memory", "ram" }, { "processor", "cpu" }, { "graphics card", "gpu" }, { "video card", "gpu" }, { "video memory", "vram" }, { "hard drive", "ssd" }, { "hdd", "ssd" }, { "ip", "ip address" }, { "mb/s", "mbps" }, { "megabits", "mbps" }, { "uefi", "bios" }, { "virus", "malware" }, { "spyware", "malware" }, { "pagefile", "page file" }, { "swap", "page file" }, { "processes", "process" }, { "drivers", "driver" }, { "outages", "outage" }, { "handles", "handle" }, { "network name", "ssid" }, { "wi-fi", "wifi" }, { "wireless", "wifi" }, { "ssl", "tls" }, { "https", "tls" }, { "default gateway", "gateway" }, { "encrypted", "encryption" }, { "anti-virus", "antivirus" }, { "dns server", "dns" }, { "path mtu", "mtu" }, { "certificates", "certificate" } };
        const string DefTail = @"(?: (?:mean|means|exactly|actually|again|for|good for|used for|in (?:networking|computers?|general|plain (?:words|english)|simple (?:words|terms)|english|this app|adeebometer|here)|to (?:me|a beginner)|like i am \w+|simply|in a pc|do|does|in my (?:pc|computer)|on a (?:pc|computer)|stand for|and why does it matter|then))*";
        static readonly Regex[] DefAsk = {
            new Regex(@"^(?:and |so |ok )*(?:what|whats) (?:does|do|did) (?:the (?:word|term) |a |an |the |my |it mean by )?[""']?(.+?)[""']?(?: (?:actually|really|even))? (?:mean|stand for|do|refer to)" + DefTail + "$", Ic), new Regex(@"^(?:and |so |ok )*(?:please )?(?:define|explain|describe|tell me what|the meaning of|meaning of|what is the meaning of|what is meant by|what do you mean by|what do you mean with|can you explain|could you explain|i do not (?:know|understand) what)(?: to me)?(?: what)? (?:a |an |the |my |is |are )*[""']?(.+?)[""']?(?: (?:is|are))?" + DefTail + "$", Ic),
            new Regex(@"^(?:and |so |ok )*(?:what (?:is|are|exactly is)(?: called)?|what even is) (?:an? )?[""']?((?!my |the |this |your |our |on |wrong|using |new |up |it ).+?)[""']?" + DefTail + "$", Ic), new Regex(@"^(?:what is|what are) (?:the )?(.+?) (?:for|good for|used for)$", Ic), new Regex(@"^(.+?) (?:meaning|definition|explained)$", Ic) };
        // a definition, a rule of thumb, a fact: the network settings aren't the answer to it
        internal static bool Settled(string q, Monitor M) { return KnownId(Tidy(q), "", M) != ""; }
        // the word's explanation, or null when nothing here has it
        static string[] Define(string t)
        {
            if (t.Length > 90 || Is(t, @"\b(?:right now|at the moment|currently|usage|today|yesterday|using|eating|normal|a good|on this pc|wrong|happen\w*)\b")) return null;
            foreach (var re in DefAsk)
            {
                var m = re.Match(t); if (!m.Success) continue; string x = Regex.Replace(m.Groups[1].Value.Trim().ToLowerInvariant(), @"^(?:an?|the|my|word|term) ", "").Trim(' ', '"', '\''); if (x == "" || x.Split(' ').Length > 4) continue; string y; if (SameWord.TryGetValue(x, out y)) x = y; string d;
                if (Words.TryGetValue(x, out d)) return new[] { x, d }; if (x.EndsWith("s", StringComparison.Ordinal) && x.Length > 4 && Words.TryGetValue(x.Substring(0, x.Length - 1), out d)) return new[] { x, d };
                var l = Knowledge.Learn().FirstOrDefault(r => r.Keys.Contains(x, StringComparer.OrdinalIgnoreCase)) ?? Knowledge.Learn().FirstOrDefault(r => string.Equals(Regex.Replace(r["title"], @" - .*$", ""), x, StringComparison.OrdinalIgnoreCase));
                if (l != null) return new[] { x, l["title"].TrimEnd('.') + ". " + l["tag"] + " " + l["line"] + (l["breaks"] != "" ? " When it goes wrong: " + l["breaks"] : "") };
                var e = Explain.Find(x) ?? Explain.Find(x.Replace(".exe", "")) ?? Explain.AllTerms.FirstOrDefault(z => string.Equals(z.Friendly, x, StringComparison.OrdinalIgnoreCase) || string.Equals(Regex.Replace(z.Friendly ?? "", @"\s*\(.*$", ""), x, StringComparison.OrdinalIgnoreCase)); if (e != null && !string.IsNullOrEmpty(e.What)) return new[] { x, e.Friendly + ": " + Low(e.Tag) + " " + e.What + (string.IsNullOrEmpty(e.Why) ? "" : " " + e.Why) };
            }
            return null;
        }
        static R Meaning(string t)
        {
            var df = Regex.Match(t, @"\bdifference between (?:an? |the )?(.+?) and (?:an? |the )?(.+)$", Ic); if (df.Success) { var x1 = Define("what is " + df.Groups[1].Value); var x2 = Define("what is " + df.Groups[2].Value); if (x1 != null && x2 != null && x1[1] != x2[1]) { var r2 = New("def:difference", null, t); r2.Chips.Add(Open("learn")); return r2.Say(x1[1]).Say(x2[1]); } }
            var d = Define(t); if (d == null) return null; var r = New("def:" + d[0], null, t); r.Say(d[1]); r.Chips.Add(Open("learn")); var ms = MeasuresIn(d[0]); if (d[0] == "ram") ms = new List<string> { "memory" }; if (Is(d[0], @"^wifi \d")) ms.Clear();   /* a kind of Wi-Fi has no good or bad figure */ if (ms.Count > 0) { r.Ctx["metric"] = ms[0]; if (Norms.Any(n => n[0] == ms[0])) r.Say(RuleOf(ms[0])).Say("Yours: ask \"is my " + Say1(ms[0]) + " normal\"."); } return r;
        }

        // ---------------------------------------------------------------- outages: from the outage list, each day asked about
        const string DropRe = @"\b(?:outages?|drops?|dropped|dropouts?|went down|go(?:es|ne)? down|goes? offline|went offline|go offline|disconnect(?:s|ed|ions?)|cut(?:s| out)|lose (?:the )?(?:internet|connection)|lost (?:the |my )?(?:internet|connection)|(?:internet|connection|line|net) (?:was |were |is |been )?(?:down|out|off|gone|dead)|blackouts?|interruptions?|losing (?:the |my )?(?:internet|connection))\b";
        // the time a sentence asks about, by the calendar: "this month" is this month, "last month" the one before
        static void Range(string t, When w, DateTime now, int none, out DateTime from, out DateTime to, out string say)
        {
            var m0 = new DateTime(now.Year, now.Month, 1); to = now;
            if (Is(t, @"\bthis month\b")) { from = m0; say = "this month (since " + m0.ToString("d MMM", CultureInfo.InvariantCulture) + ")"; } else if (Is(t, @"\blast month\b")) { from = m0.AddMonths(-1); to = m0; say = "in " + from.ToString("MMMM", CultureInfo.InvariantCulture); }
            else if (Is(t, @"\bthis year\b")) { from = new DateTime(now.Year, 1, 1); say = "this year"; }
            else if (Is(t, @"\b(?:ever|on record|all time|of all)\b")) { var d = History.Days(); from = d.Count == 0 ? now.Date : d.Min(); say = "on record (since " + from.ToString("d MMM yyyy", CultureInfo.InvariantCulture) + ")"; }
            else if (!w.Given) { from = now.Date.AddDays(1 - none); say = "in the last " + none + " days"; }
            else if (w.Span) { from = now.Date.AddDays(1 - Math.Min(366, w.Days)); say = "in the last " + w.Days + " days"; }
            else { from = w.From; to = w.To > now ? now : w.To; say = On(w); }
        }
        const string WatchRe = @"^(?:warn|alert|notify|remind|keep|watch|tell me (?:when|if|as soon)|let me know)\b|\bif (?:the|my|it)\b";
        static R Dropped(string t, string near, When w, Monitor M)
        {
            if (!Is(t, DropRe) || Is(t, WatchRe) || Is(t, @"\b(?:wi-?fi|signal|vpn|calls?|teams|zoom|battery|charge|price|speed|router)\b") || Is(t, @"^why\b|\bwhat (?:is|are) (?:an? )?|\bworld|\bcountr|\bneighbou?r|\beveryone\b|\beverybody\b|\bdrop\w* (?:from|to)\b|\bin (?!(?:the|my|all|total|this|last|past|a|one|jan\w*|feb\w*|mar\w*|apr\w*|may|june?|july?|aug\w*|sep\w*|oct\w*|nov\w*|dec\w*)\b)\w+") || Is(t, Providers) || w.Ahead || Request(t) || Named(t, M) != "") return null; lastM = M; var now = DateTime.Now; var days = DaysIn(t, now);
            if (days.Count >= 2)
            {
                if (dry) return New("fact:outages", null, t);
                {
                    var r2 = New("fact:outages", null, t); r2.Ctx["wt"] = TimeWords(t); r2.Chips.Add(Open("outages")); int tot = 0;
                    foreach (var d in days) { var o = OutagesIn(d); tot += o.Count; if (Minutes(d).Count == 0 && o.Count == 0) { r2.Say("• " + Cap(On(d)) + ": nothing was recorded, so not known."); continue; } double cv = Cov(d); r2.Say("• " + Cap(On(d)) + ": " + (o.Count == 0 ? "no outage recorded" + (cv < 90 ? " in the " + N(Math.Round(cv)) + "% of it that was recorded" : "") + "." : string.Join("; ", o.Take(4).Select(x => Line1(x, false))) + (o.Count > 4 ? "; and " + (o.Count - 4) + " more" : "") + ".")); }
                    r2.Text.Insert(0, tot == 0 ? "None on record:" : tot == 1 ? "One outage on record:" : N(tot) + " outages on record:"); return r2;
                }
            }
            bool stat = Is(t, @"\b(?:longest|shortest|biggest|worst|how many|how often|number of|count|total|in all|how much time|which days?|what days?|on what|last (?:outage|drop|time)|latest|most recent|average|usually|when did|when was|when were|list)\b") || Is(t, @"\bhow long (?:was|were|has|have|did)\b"); bool any = Is(t, @"^(?:any|(?:did|have|has|had|was|were|is|are) (?:i|my|the|there|it)\b.*\b(?:any|had|have|been|drops?|outages?|go|down|out|offline|lose|disconnect\w*))|^(?:outages?|drops?|dropouts?)\b"); if (!stat && !(any && (w.Span || !w.Given && Is(t, @"\b(?:any|outages?|lately|recently|been)\b")))) return null; if (!stat && Is(t, @"\b(?:is|are|now|keeps?|right now)\b.*\b(?:down|out|off|dropping)\b") && !w.Given || Is(t, @"\b(?:right now|currently|at the moment|now)$")) return null;
            if (dry) return New("fact:outages", null, t); DateTime from, to; string say; Range(t, w, now, 30, out from, out to, out say); var l = Outages.Last(M, Math.Max(2, Math.Min(366, (int)(DateTime.Today - from.Date).TotalDays + 2))).Where(o => o.From < to && (o.Ongoing || o.To > from)).OrderBy(o => o.From).ToList();
            var r = New("fact:outages", null, t); r.Ctx["wt"] = TimeWords(t); r.Chips.Add(Open("outages")); var kept = History.Days().Where(d => d >= from.Date && d <= to).ToList();
            if (l.Count == 0) { if (kept.Count == 0) return NotKept(w.Given ? w : WhenIn("today", now), t, "whether the internet dropped"); return r.Say("No outage recorded " + say + ". " + Days1(kept, from, to)); }
            var big = l.OrderByDescending(o => o.Len).First(); var last = l[l.Count - 1]; bool lng = Is(t, @"\b(?:longest|biggest|worst)\b"), sh = Is(t, @"\bshortest\b"), lst = Is(t, @"\blast (?:outage|drop|time)|latest|most recent|\bwhen did\b.*\blast\b"); var ended = l.Where(o => !NoEnd(o)).ToList(); if (ended.Count == 0) lng = sh = false; else big = sh ? ended.OrderBy(o => o.Len).First() : ended.OrderByDescending(o => o.Len).First();
            if (lng || sh) r.Say("The " + (sh ? "shortest" : "longest") + " outage " + say + ": " + Dur(big.Len.TotalMinutes) + ", " + Line1(big, true) + ".").Say(l.Count == 1 ? "It is the only one on record for that time." : N(l.Count) + " in all, " + Dur(l.Sum(o => o.Len.TotalMinutes)) + " together.");
            else if (lst) r.Say("The last outage on record: " + Line1(last, true) + Took(last) + ".").Say(N(l.Count) + (l.Count == 1 ? " " : " in all ") + say + ".");
            else { r.Say(N(l.Count) + (l.Count == 1 ? " outage " : " outages ") + say + ", " + Dur(l.Sum(o => o.Len.TotalMinutes)) + " in all:"); foreach (var o in l.AsEnumerable().Reverse().Take(5)) r.Say("• " + Line1(o, true) + Took(o)); if (l.Count > 5) r.Say("(the 5 newest; Outages has them all)"); }
            return r.Say(Days1(kept, from, to));
        }
        static bool NoEnd(Outages.O x) { return x.EndUnseen && !x.Ongoing; }   /* its length isn't known: To is only the last time it was seen quiet */
        internal static string Ends(Outages.O x) { return NoEnd(x) ? ", end not seen" : " to " + (x.Ongoing ? "now" : Clk(x.To)); }
        internal static string Took(Outages.O x) { return NoEnd(x) ? "" : " (" + Dur(x.Len.TotalMinutes) + ")"; }
        static string Line1(Outages.O x, bool day) { return (day ? DayName(x.From) + ", " : "") + Clk(x.From) + Ends(x) + (day ? "" : Took(x)); }
        internal static string AsShould(int kept) { return kept >= 30 ? "So that is as it should be." : kept == 0 ? "But nothing was recorded in that time, so it isn't known." : "AdeeboMeter recorded " + N(kept) + " of those 30 days, and on those it was as it should be; the rest isn't known."; }
        static string Days1(List<DateTime> kept, DateTime from, DateTime to) { int all = Math.Max(1, (int)Math.Ceiling((to - from.Date).TotalDays)); return kept.Count >= all ? "" : "AdeeboMeter recorded " + N(kept.Count) + " of those " + N(all) + " days; the rest isn't known."; }
        // every day a sentence names: "thursday or friday", "from monday to wednesday"
        static List<When> DaysIn(string t, DateTime now)
        {
            var l = Regex.Matches(t, DayRe, Ic).Cast<Match>().Select(m => m.Value.Trim()).Distinct().Select(x => WhenIn(x, now)).Where(w => w.Given && !w.Span && !w.Ahead && w.From != DateTime.MinValue).GroupBy(w => w.From).Select(g => g.First()).OrderBy(w => w.From).ToList();
            if (l.Count == 2 && Is(t, @"\b(?:from|between)\b.*\b(?:to|until|till|through|and)\b") && (l[1].From - l[0].From).TotalDays <= 7) { var r = new List<When>(); for (var d = l[0].From.Date; d <= l[1].From.Date; d = d.AddDays(1)) r.Add(WhenIn(Iso(d), now)); return r; }
            return l;
        }
        static R Bads(string t, When w, Monitor M)
        {
            if (!Is(t, @"\b(?:bad|rough|poor|problem|trouble|slow) minutes?\b|\bminutes? (?:of|with) (?:trouble|problems)\b")) return null; DateTime from, to; string say; var now = DateTime.Now; Range(t, w, now, 30, out from, out to, out say); var r = New("fact:badminutes", null, t); if (dry) return r; r.Chips.Add(Open("replay"));
            var l = Minutes(from, to).Where(x => x.V[1] >= 0 && x.V[1] <= 2).ToList(); if (l.Count == 0) return NotKept(w.Given ? w : WhenIn("today", now), t, "how many minutes were bad"); int bad = l.Count(x => OverTime.Rough(x.V[1])); r.Say(N(bad) + (bad == 1 ? " bad minute " : " bad minutes ") + say + ", of " + N(l.Count) + " measured (" + Pc(100.0 * bad / l.Count) + ")."); r.Ctx["norm"] = "On a PC and a line that work, under 1% of the minutes are bad. Here it is " + Pc(100.0 * bad / l.Count) + ".";
            var top = l.Where(x => OverTime.Rough(x.V[1])).GroupBy(x => x.T.Date).OrderByDescending(g => g.Count()).Take(3).ToList(); if (top.Count > 0) r.Say("Most on " + string.Join(", ", top.Select(g => DayName(g.Key) + " (" + N(g.Count()) + ")")) + "."); return r.Say("A bad minute is one where the network or the PC had a clear problem.");
        }

        // ---------------------------------------------------------------- two spans, the two that were asked for
        /* what MindBot's reading of the question holds against what (AppHears.compares): a part of every day against another, or against the rest of it, and the days it names. AdeeboMeter reads no word of the sentence for it: it measures. "part|other part or nothing|from|to", the two in milliseconds since 1970 */
        sealed class Compared { public string Part = "", Than = ""; public DateTime From, To; public bool Given; }
        [ThreadStatic] static Compared Held;
        static readonly string[] DayParts = { "morning", "afternoon", "evening", "night" };
        internal static void Holds(string s)
        {
            Held = null; var p = (s ?? "").Split('|'); if (p.Length < 4 || Array.IndexOf(DayParts, p[0]) < 0 || p[1] != "" && Array.IndexOf(DayParts, p[1]) < 0) return;
            var h = new Compared { Part = p[0], Than = p[1] }; double a, b; if (double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out a) && double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out b) && b > a && a > 0 && b < 4e12) { var e = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc); h.From = e.AddMilliseconds(a).ToLocalTime(); h.To = e.AddMilliseconds(b).ToLocalTime(); h.Given = true; }
            Held = h;
        }
        static R Spans(string t, string near, When w, Monitor M)
        {
            var now = DateTime.Now; lastM = M; DateTime a0, a1, b0, b1; string an, bn; Func<DateTime, bool> fa = null, fb = null; if (Named(t, M) != "") return null; Func<DateTime, DateTime, string> rg = (x, y) => " (" + x.ToString("d MMM", CultureInfo.InvariantCulture) + " to " + y.AddDays(-1).ToString("d MMM", CultureInfo.InvariantCulture) + ")";
            bool wk = Is(t, @"\bthis week\b") && Is(t, @"\b(?:last week|the week before|previous week)\b") || Is(t, @"\blast week\b.*\bthe week before\b"), mo = Is(t, @"\bthis month\b") && Is(t, @"\b(?:last month|the month before|previous month)\b"); var parts = Regex.Matches(t, @"\b(?:in the |the |at )?(morning|afternoon|evening|night)s?\b", Ic).Cast<Match>().Select(m => m.Groups[1].Value.ToLowerInvariant()).Distinct().ToList(); var held = Held; if (held != null) { parts.Clear(); parts.Add(held.Part); if (held.Than != "") parts.Add(held.Than); } bool rest = held != null && held.Than == "", pt = held != null || parts.Count == 2 && Is(t, @"\b(?:than|or|vs|versus|compar\w*|and)\b") && !Is(t, @"\b(?:yesterday|today|last night|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b"), wd = Is(t, @"\bweekends?\b") && Is(t, @"\b(?:weekdays?|work ?days?|(?:the |during )(?:rest of the )?week)\b");
            if (wk) { b1 = now.Date.AddDays(-6); b0 = b1.AddDays(-7); a0 = b1; a1 = now.Date.AddDays(1); an = "The last 7 days" + rg(a0, a1); bn = "the 7 days before" + rg(b0, b1); }
            else if (mo) { a0 = new DateTime(now.Year, now.Month, 1); a1 = now.Date.AddDays(1); b0 = a0.AddMonths(-1); b1 = a0; an = "This month" + rg(a0, a1); bn = "last month" + rg(b0, b1); }
            else if (pt || wd)
            {
                bool said = pt && held != null && held.Given; a0 = b0 = said ? held.From : now.Date.AddDays(wd ? -13 : -6); a1 = b1 = said ? held.To : now.Date.AddDays(1); string over = said ? ", from " + held.From.ToString("d MMM", CultureInfo.InvariantCulture) + " to " + held.To.AddMinutes(-1).ToString("d MMM", CultureInfo.InvariantCulture) : ", over the last 7 days"; Func<string, Func<DateTime, bool>> f = p => { int x = p == "morning" ? 6 : p == "afternoon" ? 12 : p == "evening" ? 18 : 22, y = p == "morning" ? 12 : p == "afternoon" ? 18 : p == "evening" ? 24 : 30; return d => d.Hour >= x && d.Hour < y || y > 24 && d.Hour < y - 24; };
                Func<string, string> at = p => p == "night" ? "at night" : "in the " + p; if (pt) { fa = f(parts[0]); if (rest) fb = d => !fa(d); else fb = f(parts[1]); an = Cap(at(parts[0])) + over; bn = rest ? "the rest of the day" : at(parts[1]); } else { fa = d => d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday; fb = d => !(d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday); an = "At the weekend, over the last 14 days"; bn = "on the other days"; }
            }
            else return null;
            var ms = MeasuresIn(t); var r = New("fact:compare", null, t); if (dry) return r; r.Chips.Add(Open("replay"));
            if (Is(t, DropRe) && fa == null) { Func<DateTime, DateTime, List<Outages.O>> o = (x, y) => Outages.Last(M, Math.Max(8, Math.Min(366, (int)(DateTime.Today - x).TotalDays + 2))).Where(z => z.From >= x && z.From < y).ToList(); var oa = o(a0, a1); var ob = o(b0, b1); var kb = History.Days().Where(d => d >= b0 && d < b1).ToList(); r.Did[0] = "fact:outages"; r.Ctx["did"] = "fact:outages"; r.Say("Outages: " + Low(an) + ": " + N(oa.Count) + ", " + Dur(oa.Sum(z => z.Len.TotalMinutes)) + " in all; " + bn + ": " + (kb.Count == 0 ? "nothing recorded" : N(ob.Count) + ", " + Dur(ob.Sum(z => z.Len.TotalMinutes)) + " in all") + "."); return r.Say(kb.Count == 0 ? "So the two can't be compared." : Days1(kb, b0, b1)); }
            string key = ms.Count == 0 ? Is(t, @"\b(?:pc|computer|laptop)\b") ? "cpu" : Is(t, Bad + @"|\b(?:faster|slower|internet|better)\b") ? "internet" : "" : MainOf(ms); if (key == "") return null; var la = Minutes(a0, a1).Where(x => fa == null || fa(x.T)).ToList(); var lb = Minutes(b0, b1).Where(x => fb == null || fb(x.T)).ToList(); var m1 = Measures.First(x => x[0] == key); int col = int.Parse(m1[2], CultureInfo.InvariantCulture); r.Ctx["metric"] = key;
            Func<List<Min>, List<double>> ok = z => z.Select(x => x.V[col]).Where(x => !double.IsNaN(x) && !(key == "wifi" && x < 0)).OrderBy(x => x).ToList(); var va = ok(la); var vb = ok(lb); if (va.Count < 10 || vb.Count < 10) return r.Say(m1[3] + ": " + (va.Count < 10 ? Low(an) : bn) + " has nothing recorded, or too little, so the two can't be compared."); Func<List<double>, double> mid = z => z[(z.Count - 1) / 2], edge = z => z[(int)((z.Count - 1) * (key == "wifi" ? 0.05 : 0.95))];
            r.Say(m1[3] + ", middle value and " + (key == "wifi" ? "lowest" : "highest") + " 5%:").Say("• " + an + ": " + V(m1, mid(va)) + ", " + V(m1, edge(va)) + " (" + N(va.Count) + " minutes)").Say("• " + Cap(bn) + ": " + V(m1, mid(vb)) + ", " + V(m1, edge(vb)) + " (" + N(vb.Count) + " minutes)"); double df = mid(va) - mid(vb), tol = Math.Max(m1[4] == " ms" ? 3 : key == "loss" || key == "up" || key == "down" ? 0.5 : 5, Math.Abs(mid(vb)) * 0.15), de = edge(va) - edge(vb); bool even = Math.Abs(df) <= tol, far = Math.Abs(de) > Math.Max(15, Math.Abs(edge(vb)) * 0.3); string first = fa == null ? wk ? "in the last 7 days" : "this month" : Low(an.Split(',')[0]);
            r.Say(even && !far ? "About the same." : even ? "About the same most of the time, but the worst minutes were worse " + ((de > 0) == (key != "wifi") ? first : bn) + "." : (key == "cpu" || key == "memory" || key == "up" || key == "down" ? df > 0 ? "Higher " : "Lower " : (df > 0) == (key == "wifi") ? "Better " : "Worse ") + first + "."); if (key == "internet" && Is(t, @"\b(?:speed|slow\w*|fast\w*)\b")) r.Say("This is the delay, not the download speed: that is only known when a speed test runs."); return r;
        }

        // ---------------------------------------------------------------- the plain facts the pages show
        static string[] SecRow(string id, Monitor M) { var ck = Security.All.FirstOrDefault(x => x.Id == id); if (ck == null) return null; return Security.RunOne(ck, M, null).FirstOrDefault(); }
        static R Sec(string id, string t, Monitor M)
        {
            var ck = Security.All.FirstOrDefault(x => x.Id == id); if (ck == null) return null; var r = New("fact:" + id, null, t); if (dry) return r; r.Chips.Add(Open("security")); foreach (var x in Security.RunOne(ck, M, null).Take(3)) r.Say(x[1] + ": " + x[2].Replace(" · ", ", ").TrimEnd('.') + "." + (x.Length > 3 && x[3] != "" ? " " + x[3] : "")); r.Say(id == "av" || id == "fw" ? "Windows says so itself, read just now." : ""); return r.Text.Count == 0 ? null : r;
        }
        const string PcRe = @"\b(?:pc|computer|laptop|machine|windows|system)\b";
        static R Fact(string t, string near, Monitor M)
        {
            if (Request(t) || near.StartsWith("flow", StringComparison.Ordinal) || Is(t, @"^why\b|\bhow (?:do|can|to)\b|" + WatchRe)) return null; bool uses = Is(t, @"\b(?:using|uses|eating|eats|hogging|taking|takes|filling|fills|burning)\b"), who = Is(t, @"\b(?:which|what) (?:app|apps|program|programs|process|processes|is (?:using|eating|hogging|taking|filling))\b"), gpu = Is(t, @"\b(?:gpu|graphics|vram|video)\b"); string app = Named(t, M); var s = M.Latest; var ci = CultureInfo.InvariantCulture; lastM = M;
            Func<string, string, R> one = (id, page) => { var r = New("fact:" + id, null, t); r.Chips.Add(Open(page)); return r; };
            bool startup = Is(t, @"\b(?:start|starts|launch|launches|open|opens|run|runs|load|loads|boot|boots)\b.*\b(?:with windows|with (?:my|the) (?:pc|computer|laptop)|when (?:windows|i (?:turn|switch|start|boot|log|sign)|(?:the|my) (?:pc|computer|laptop)|it (?:boots|starts))|at (?:boot|start-? ?up|log ?in|sign ?in)|automatically|on (?:boot|start-? ?up)|by (?:itself|themselves))\b|\bstart-? ?up (?:apps?|programs?|items?|list)\b|\bauto-?start\w*|\bprograms? (?:at|in) start-? ?up\b");
            if (startup && !Is(t, @"^(?:please )?(?:start|open|launch|run|load)(?: up)? (?:with|when|at|on|automatically|by)\b") && !Is(t, @"\b(?:slow\w*|speed|disable|remove|adeebometer|you|long|time|crash\w*|new)\b"))
            {
                if (dry) return one("startup", "startup"); var l = HwSpecs.StartupApps().Select(FullView.StartupShown).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(); var r = one("startup", "startup");
                if (app != "") { var hit = l.FirstOrDefault(x => x.IndexOf(app, StringComparison.OrdinalIgnoreCase) >= 0); r.Did[0] = "fact:startup"; r.Ctx["app"] = app; return r.Say(hit != null ? "Yes, " + Cap(app) + " starts with Windows (" + hit + ")." : Cap(app) + " isn't among the " + N(l.Count) + " programs that start with Windows.").Say("Read just now. Windows' services and scheduled tasks aren't in that list."); }
                r.Say(N(l.Count) + (l.Count == 1 ? " program starts" : " programs start") + " with Windows" + (l.Count == 0 ? "." : ": " + string.Join(", ", l.Take(12).Select(x => Cut(x, 40))) + (l.Count > 12 ? " and " + (l.Count - 12) + " more." : "."))); r.Ctx["norm"] = "5 to 15 is common. Each one makes the first minutes after signing in slower; here it is " + N(l.Count) + ". You switch one off in Windows Settings › Apps › Startup."; return r.Say("Windows' services and scheduled tasks aren't counted.");
            }
            if (app != "" && !Is(app, "^defender$")) return null;
            if (Is(t, @"\b(?:up|down)load\w*\b") && Is(t, @"\b(?:now|right now|currently|at the moment)\b") && !who) { if (dry) return one("traffic", "mynet"); var rt = new R(); rt.Did.Add("tool:status"); rt.Ctx = Args("did", "tool:status", "q", Cut(t, 200)); return Status(t, rt, M); }
            if (Is(t, @"\bbatter(?:y|ies)\b|\bplug(?:ged)? (?:(?:it|this|my|the|laptop|pc) )*in\b|\bon (?:the )?charger\b|\bcharging\b") && !uses && !Is(t, @"\b(?:drain\w*|dying|dies|save|improve|replace|swollen|phone|mouse|headset|headphones|keyboard|fast|quick\w*|usb|cable|device|enough|watts?|slow\w*)\b")) return Battery(t, one("battery", "care"), M);
            if (Is(t, @"\b(?:anti-?virus|virus (?:protection|scanner)|defender|real-?time protection)\b") && !uses && MeasuresIn(t).Count == 0 && !Is(t, @"\b(?:scan|find|found|quarantine)\b")) return Is(t, @"\bdefinitions?\b|\bsignatures?\b") ? Sec("defsig", t, M) : Sec("av", t, M);
            if (Is(t, @"\bfire ?wall\b") && !uses && !Is(t, @"\b(?:rule|rules|port|ports|block\w*|let|allow\w*)\b")) return Sec("fw", t, M);
            if (Is(t, @"\bbit ?locker\b|\b(?:disk|drive|laptop|pc|device|computer)\b.*\bencrypt\w*|\bencrypt\w*.*\b(?:disk|drive|laptop|pc|device|computer)\b")) return Sec("bitlocker", t, M); if (Is(t, @"\bsecure ?boot\b")) return Sec("secureboot", t, M); if (Is(t, @"\buac\b|\buser account control\b")) return Sec("uac", t, M); if (Is(t, @"\b(?:remote desktop|rdp)\b") && Is(t, @"\b(?:on|off|enabled|disabled|allowed|open)\b")) return Sec("rdp", t, M); if (Is(t, @"\bsmart ?screen\b")) return Sec("smartscreen", t, M); if (Is(t, @"\bmemory integrity\b|\bcore isolation\b")) return Sec("hvci", t, M);
            if (Is(t, @"\bwindows\b.*\b(?:up to date|updated|last update)\b|\b(?:last|latest) windows update\b|\bwhen (?:was|did) windows\b.*\bupdate\w*\b|\b(?:pc|computer|laptop) (?:is )?up to date\b|\bupdates? (?:waiting|pending|available)\b") && !Is(t, @"\b(?:drivers?|adeebometer)\b")) return Sec("updates", t, M);
            if (Is(t, @"\b(?:version|edition|build|release)\b.*\bwindows\b|\bwindows (?:version|edition|build|release)\b|\b(?:which|what) windows\b|\bwindows 1[01]\b.*\b(?:or|have|on|running)\b|\bversion\b.*\bwindows\b") && !Is(t, @"\bupdates? (?:broke|failed)")) { if (dry) return one("windows", "hw"); var x = SecRow("version", M); if (x == null) return null; var r = one("windows", "hw"); return r.Say("This PC runs " + x[2].Replace(" · ", "; ") + ".").Say(x[3]); }
            if (Is(t, @"\buptime\b|\b(?:how long|since when)\b.*" + PcRe + @".*\b(?:up|on|running|awake|started|restarted|rebooted)\b|\bhow long\b.*\bsince\b.*\b(?:restart\w*|reboot\w*|started|boot\w*|turned on)\b|\bwhen (?:did|was)\b.*" + PcRe + @".*\b(?:start|started|boot|booted|turn on|turned on|switched on)$") && !Is(t, @"\b(?:router|modem|internet|adeebometer|outage|take|takes)\b"))
            {
                double ms = Native.UpMs(); var up = DateTime.Now.AddMilliseconds(-ms); var r = one("uptime", "hw"); double h = ms / 3600000.0; r.Say("This PC has been running for " + (h >= 48 ? N(Math.Floor(h / 24)) + " days and " + N(Math.Floor(h % 24)) + " h" : h >= 1 ? N(Math.Floor(h)) + " h " + N(Math.Floor(ms / 60000 % 60)) + " min" : N(Math.Floor(ms / 60000)) + " min") + ", since " + DayName(up) + " " + Clk(up) + ".");
                r.Ctx["norm"] = "Yes, days or weeks are normal for a PC that sleeps. A restart helps when an update waits, or when it has grown slow after a week or more."; return r.Say("Windows counts sleep in, and Shut down with Fast start-up on doesn't reset it: only Restart does.");
            }
            if (Is(t, @"\b(?:space|storage|room|capacity)\b.*\b(?:left|free|available|have|remaining|total)\b|\b(?:free|available|remaining|left)\b.*\b(?:space|storage|room)\b|\b(?:disk|drive|ssd|hard drive|hdd|storage)\b.*\b(?:full|free|left|big|size|space)\b|\b(?:how big|size of|how full)\b.*\b(?:disk|drive|ssd|hdd|storage)\b") && !uses && !who && !gpu && !Is(t, @"\b(?:memory|ram|grow\w*|biggest (?:files?|folders?)|what|slow|speed)\b"))
            {
                var r = one("space", "storage"); if (dry) return r; double low = double.NaN; var wm = Regex.Match(t, @"\b([b-z])(?::|\s+(?:drive|disk)\b)|\b(?:drive|disk) ([b-z])\b"); string want = (wm.Groups[1].Value + wm.Groups[2].Value).ToUpperInvariant();
                foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType != DriveType.Fixed || !d.IsReady) continue; if ((d.VolumeLabel ?? "").StartsWith("Google Drive", StringComparison.Ordinal)) continue; /* the same drive once more, under another letter */ if (want != "" && !d.Name.StartsWith(want, StringComparison.OrdinalIgnoreCase) && DriveInfo.GetDrives().Any(x => x.Name.StartsWith(want, StringComparison.OrdinalIgnoreCase))) continue; double p = 100.0 * d.AvailableFreeSpace / Math.Max(1, d.TotalSize); if (double.IsNaN(low) || p < low) low = p; r.Say(d.Name.TrimEnd('\\') + " " + Storage.Size(d.AvailableFreeSpace) + " free of " + Storage.Size(d.TotalSize) + " (" + Pc(Math.Round(100 - p)) + " full)."); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                r.Ctx["norm"] = RoomNorm(want); return r.Text.Count == 0 ? null : r;
            }
            if (Is(t, @"\b(?:ram|memory)\b") && !gpu && !uses && !who && !Is(t, @"\b(?:slow|why|leak|top|most|speed test|usual|adeebometer|you|worst|highest|peak|cpu|processor|disk|drive|ping|and|fast)\b") && (Is(t, @"\b(?:how much|free|left|available|total|installed|used|in use|type|kind|size|much|enough|have)\b")) && s != null)
            {
                var r = one("memory", "hw"); if (dry) return r; double tot = M.TotalGB, used = M.UsedGB; if (!(tot > 0)) return null; r.Ctx["metric"] = "memory"; Func<double, string> g = x => x.ToString("0.0", ci) + " GB"; bool free = Is(t, @"\b(?:free|left|available|remaining)\b"), have = Is(t, @"\b(?:installed|total|type|kind|size|do i have|does (?:it|my|this)|have i got)\b") && !Is(t, @"\b(?:in use|used)\b");
                if (free) r.Say(g(tot - used) + " of memory is free: " + g(used) + " of " + g(tot) + " is in use (" + Pc(s.Mem) + ")."); else if (have) { var h = HwSpecs.Get(); r.Say("This PC has " + (h.RamGb > 0 ? HwTools.Gb(h.RamGb) : g(tot)) + " of memory" + (HwSpecs.RamTypeOf(h) != "" ? " (" + HwSpecs.RamTypeOf(h) + (h.RamSticks > 0 ? ", " + N(h.RamSticks) + (h.RamSticks == 1 ? " stick" : " sticks") : "") + ")" : "") + ".").Say("In use now: " + g(used) + " of " + g(tot) + " (" + Pc(s.Mem) + ")."); } else r.Say("Memory in use: " + g(used) + " of " + g(tot) + " (" + Pc(s.Mem) + "); free: " + g(tot - used) + "."); return r;
            }
            bool what = Is(t, @"\b(?:which|name|model|kind|type|brand|make|do i have|does (?:it|my|this)|specs?)\b|\bwhat (?:cpu|processor|gpu|graphics|video|motherboard|main ?board|bios|ssd|hdd|disks?|drives?|hard)\b|^(?:and )?(?:what is|what are|what about) (?:my|the) (?:processor|graphics card|video card|motherboard|bios)$") && !uses && !who && !Is(t, @"\b(?:usage|load|temperature|hot|busy|slow|speed|using|wrong|now|highest|lowest)\b");
            if (Is(t, @"\bhow many (?:cores|threads)\b") || what && Is(t, @"\b(?:cpu|processor)\b") && !Is(t, @"\b(?:program|app|percent|%|is at)\b")) { if (dry) return one("cpu", "hw"); var h = HwSpecs.Get(); if (h.Cpu == "") return null; return one("cpu", "hw").Say("Processor: " + h.Cpu.Trim() + (h.Cores > 0 ? ", " + N(h.Cores) + " cores" + (h.Threads > 0 ? " and " + N(h.Threads) + " threads" : "") : "") + "."); }
            if (what && Is(t, @"\b(?:gpu|graphics card|video card|graphics)\b") && !Is(t, @"\b(?:memory|vram|driver)\b")) { if (dry) return one("gpu", "gpu"); var h = HwSpecs.Get(); var l = h.Gpus.Where(x => !x.Software).ToList(); if (l.Count == 0) return null; return one("gpu", "gpu").Say("Graphics: " + string.Join("; ", l.Select(x => x.Name + (x.Integrated ? " (built in, shares the PC's memory)" : ", " + HwTools.Gb(x.DedicatedMb / 1024) + " of its own"))) + "."); }
            if (Is(t, @"\b(?:motherboard|main ?board|bios)\b") && what) { if (dry) return one("board", "hw"); var h = HwSpecs.Get(); return h.Board + h.BiosVer + h.Bios == "" ? null : one("board", "hw").Say("Board: " + (h.Board != "" ? h.Board : "not reported") + ". BIOS: " + (h.BiosVer + " " + h.Bios).Trim() + "."); }
            if (what && Is(t, @"\b(?:ssd|hdd|hard drives?|disks?|drives?)\b") && !Is(t, @"\b(?:space|letter|full|health\w*|grow\w*|chang\w*)\b")) { if (dry) return one("disks", "storage"); var h = HwSpecs.Get(); if (h.Disks.Count == 0) return null; var r = one("disks", "storage"); foreach (var d in h.Disks.Take(4)) r.Say(d.Name + ", " + d.WinGb() + " GB" + (d.Media != "" ? " " + d.Media : "") + (d.Letters != "" ? " (" + d.Letters + ")" : "") + ", " + (d.Health <= 2 ? "Windows says " + HwSpecs.HealthWord(d.Health) : "health not reported") + "."); return r; }
            if (Is(t, @"\b(?:model|make|brand|manufacturer|kind of|what|specs?)\b") && Is(t, @"^(?:what|which|who|tell me|show me)?.{0,24}\b(?:laptop|pc|computer|machine)\b(?: (?:is this|do i have|am i (?:on|using)|model|brand|specs?|have))?$") && Is(t, @"\b(?:model|make|brand|manufacturer|kind|is this|do i have|am i|specs?)\b")) { if (dry) return one("model", "hw"); var h = HwSpecs.Get(); return one("model", "hw").Say("This PC: " + ((h.Maker + " " + h.Model).Trim() == "" ? "the maker isn't reported" : (h.Maker + " " + h.Model).Trim()) + ".").Say("Processor " + h.Cpu.Trim() + ", " + (h.RamGb > 0 ? HwTools.Gb(h.RamGb) : M.TotalGB.ToString("0", ci) + " GB") + " of memory" + (h.Gpus.Any(x => !x.Software) ? ", " + h.Gpus.First(x => !x.Software).Name : "") + "."); }
            if (Is(t, @"\bpower (?:plan|mode)\b") && !Is(t, @"\bbest\b")) { string p = HwSpecs.PowerPlan(); return p == "" ? null : one("power", "hw").Say("Power plan: " + p + (HwSpecs.BatterySaver() ? "; battery saver is on" : "") + "."); }
            if (Is(t, @"\b(?:pc|computer|laptop|machine)(?:'s)? name\b|\bname of (?:my|this|the) (?:pc|computer|laptop)\b|\b(?:pc|computer|laptop) called\b")) return one("name", "hw").Say("This PC is called " + Environment.MachineName + ".");
            if (Is(t, @"\bhow many (?:apps?|programs?|processes)\b.*\b(?:running|open|active|now)\b")) { int n1, n2; lock (M.L) { n1 = M.Apps.Count; n2 = M.Apps.Sum(a => Math.Max(1, a.Count)); } if (n1 == 0) return null; return one("running", "procs").Say(N(n1) + " different programs are running, with " + N(n2) + " processes in all. Most are Windows' own."); }
            if (Is(t, @"\b(?:last|latest|previous|recent) speed test\b|\bspeed test (?:results?|history)\b")) { var r = one("speedtest", "toolbox"); if (dry) return r; string x = LastSpeed(); return r.Say(x != "" ? x : "No speed test is on record yet: one is only made when you press Run."); }
            return null;
        }
        // the newest speed test History keeps
        static string LastSpeed() { foreach (var d in History.Days(true).OrderByDescending(x => x).Take(90)) { var e = History.EventsOf(d).Where(x => x.Kind == "speed").OrderByDescending(x => x.T).FirstOrDefault(); if (e != null) return "Last speed test, " + DayName(e.T) + " " + Clk(e.T) + ": " + Regex.Replace(e.Text ?? "", @"^Speed test ", "").TrimEnd('.') + "."; } return ""; }
        static R Battery(string t, R r, Monitor M)
        {
            if (dry) return r; Native.SYSTEM_POWER_STATUS ps; try { if (!Native.GetSystemPowerStatus(out ps)) return null; } catch (EntryPointNotFoundException) { return null; }
            if ((ps.BatteryFlag & 128) != 0 && ps.BatteryFlag != 255) return r.Say("Windows reports no battery in this PC" + (ps.ACLineStatus == 1 ? ": it runs on mains power." : "."));
            bool wear = Is(t, @"\b(?:wear|worn|health\w*|capacity|cycles?|condition|old|age|degrad\w*|good|lost|bad|worse|state)\b"); string lv = ps.BatteryLifePercent <= 100 ? "Battery at " + ps.BatteryLifePercent + "%, " + (ps.ACLineStatus == 1 ? (ps.BatteryFlag & 8) != 0 && ps.BatteryFlag != 255 ? "charging" : "plugged in" : ps.ACLineStatus == 0 ? "not plugged in" : "charger not reported") + (ps.ACLineStatus == 0 && ps.BatteryLifeTime > 0 ? ", about " + Dur(ps.BatteryLifeTime / 60.0) + " left by Windows' estimate" : "") + (ps.SystemStatusFlag == 1 ? "; battery saver is on" : "") + "." : "Windows doesn't report the battery's charge now.";
            if (!wear) { r.Ctx["norm"] = "Any charge is fine for the battery; it lasts longest between 20 and 80%, and kept full and hot it ages soonest."; return r.Say(lv); }
            double de, fu; int cy; HwSpecs.Battery(out de, out fu, out cy); if (!(de > 0) || !(fu > 0)) { r.Say("This battery doesn't tell Windows how worn it is.").Say(lv); return r; }
            double left = Math.Min(100, 100.0 * fu / de); r.Say("The battery holds " + Pc(Math.Round(left)) + " of its design capacity (" + (fu / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " of " + (de / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " Wh), so its wear is " + Pc(Math.Round(100 - left)) + (cy > 0 ? "; " + N(cy) + " charge cycles" : "") + ".").Say(lv); r.Ctx["norm"] = "As a rule: above 80% of the design capacity is normal after a few years, 60 to 80% is worn, under 60% it is time for a new one. Yours holds " + Pc(Math.Round(left)) + "."; r.Chips.Add(Chip("Run Battery health", "run_check", Args("id", "battery", "inputs", new List<object>()))); return r;
        }
        // Ctrl+K: the page that shows a fact
        internal static string PageOf(string id)
        {
            switch (id)
            {
                case "fact:startup": return "startup"; case "fact:battery": return "care"; case "fact:av": case "fact:fw": case "fact:bitlocker": case "fact:secureboot": case "fact:uac": case "fact:rdp": case "fact:smartscreen": case "fact:hvci": case "fact:updates": case "fact:defsig": return "security";
                case "fact:space": case "fact:disks": return "storage"; case "fact:outages": return "outages"; case "fact:badminutes": case "fact:compare": return "replay"; case "fact:gpu": return "gpu"; case "fact:running": return "procs"; case "fact:traffic": return "mynet"; case "fact:speedtest": return "toolbox"; case "tool:status": return "overview"; case "top:apps": return "procs"; case "data:apps": return "mynet";
            }
            return id.StartsWith("fact:", StringComparison.Ordinal) ? "hw" : id.StartsWith("def:", StringComparison.Ordinal) ? "learn" : id.StartsWith("about:", StringComparison.Ordinal) ? "settings" : "";
        }
        // which of these a typed question is, with nothing shown: for Ctrl+K
        static string KnownId(string t, string near, Monitor M) { dry = true; try { var r = Known(t, near, new Dictionary<string, object>(), "", M, null, 2); return r == null ? "" : r.Did[0]; } finally { dry = false; } }

        // ---------------------------------------------------------------- AI agents' own record
        static bool Agentish(string app) { return Is(app, @"^(?:claude|codex|ollama|cursor|copilot|gemini|aider|chatgpt)$"); }
        sealed class Ses { public string N = "", More = ""; public DateTime A, Z; public bool Agent; }
        // what every kept list of sessions has for that time: programs, and AI agents
        static List<Ses> Kept(string app, string kind, When w)
        {
            var ci = CultureInfo.InvariantCulture; Func<string, DateTime> T = s => { DateTime d; return s == "running" ? DateTime.Now : DateTime.TryParseExact(s, "yyyy-MM-ddTHH:mm", ci, DateTimeStyles.None, out d) ? d : DateTime.MinValue; };
            var l = AppTrack.Read(w.From, app, kind).Select(c => new Ses { N = Culprit.English(c[2]), A = T(c[0]), Z = T(c[1]) }).ToList(); if (kind == "") l.AddRange(Agents.Read(w.From, app).Where(c => c.Length > 6).Select(c => new Ses { N = c[2], A = T(c[0]), Z = T(c[1]), Agent = true, More = c[4] != "" ? ", " + c[4] + "% of the processor on average" + (c[6] != "" ? ", up to " + Mb(AppHistory.Num(c[6])) + " of memory" : "") : "" }));
            return l.Where(x => x.A != DateTime.MinValue && x.Z != DateTime.MinValue && x.A < w.To && x.Z > w.From).OrderBy(x => x.A).ToList();
        }
        static R AgentsAt(string app, When w, string t)
        {
            var l = Kept(app, "", w).Where(x => x.Agent).ToList(); var r = New("past:agents", w, t); r.Chips.Add(Open("ai")); if (app != "") r.Ctx["app"] = app; if (l.Count == 0 && Minutes(w).Count == 0) return NotKept(w, t, "what the AI agents did");
            if (l.Count == 0) return r.Say("No session of " + (app != "" ? Cap(app) : "an AI agent") + " on record " + On(w) + ".").Say(Seen(Cov(w))); r.Say(l.Count == 1 ? "One session " + On(w) + ":" : N(l.Count) + " sessions " + On(w) + ":"); foreach (var x in l.Take(6)) r.Say("• " + x.N + ": " + Clk(x.A) + " to " + Clk(x.Z) + ", " + Dur((x.Z - x.A).TotalMinutes) + x.More); return r.Say("What it worked on isn't looked at: only which program, when and how busy.").Say(Seen(Cov(w)));
        }
        // a time without a kept minute: what the other lists still have for it
        static List<string> Others(When w)
        {
            var l = new List<string>(); if (w.From == DateTime.MinValue) return l; foreach (var o in OutagesIn(w).Take(3)) l.Add("• the internet stopped answering, " + Line1(o, true)); foreach (var i in Ledger.Incidents(w.From).Where(i => i.Start < w.To && i.Last >= w.From).Take(3)) l.Add("• " + At(i.Start.ToString("s", CultureInfo.InvariantCulture)) + ": " + Cut(i.Title, 130)); foreach (var s in Kept("", "", w).Take(4)) l.Add("• " + s.N + " ran from " + Clk(s.A) + " to " + Clk(s.Z)); foreach (var e in Ledger.Changes(w.From, w.To).Take(3)) l.Add("• changed: " + Cut(e.Text, 130)); return l;
        }
    }
}
