// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Ask's asides (30 Dec 2026, 72 questions in the real window: "my name is Sam" got router figures, "what is the capital of canada" opened
// World outages, "how do i fix my wifi" got "I can't speed things up"). What is about the person, the chat or the world is told apart by
// MindBot (AskDo.Strange, ask/adeeboask.js; its word lists here are gone, 31 Dec). Settled here by the words, before any example:
//   what a page of AdeeboMeter is for, how to fix the Wi-Fi, a good ping for games, the provider's name, "explain more"
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AdeeboMeter
{
    static partial class AskDo
    {
        // what each page is for, in one or two sentences. Only names that mean the page and nothing else ("wi-fi" and "memory" are things first)
        static readonly Dictionary<string, string> PageSays = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "lab", "Network Lab is a place to build a network on screen - routers, switches, PCs - and watch what a packet does in it. It can also draw your own network and the path your traffic takes. It changes nothing on the real network." },
            { "toolbox", "The Toolbox has every check AdeeboMeter can run - speed, ping, names (DNS), Wi-Fi, drives, security - in one list you can search. Each says what it does before you start it." },
            { "shell", "The Terminal runs AdeeboMeter from the keyboard: type a check such as \"ping 1.1.1.1\" and read the answer there. Its second tab, Flow, runs a list of checks by itself." },
            { "storage", "My storage shows what fills a drive, as a map you click into, and where space can come back. It only looks: deleting stays with you." },
            { "travel", "Packet journey shows the way your data takes from this PC to a site, step by step, and where on it the time goes." },
            { "replay", "Replay goes back to any minute AdeeboMeter kept: the ping, the losses and the load as they were then." },
            { "passport", "Passport is one app's story: where it connects, what it used and when it first went online." },
            { "windows", "Inside Windows explains the parts of Windows that run in the background, in plain words." },
            { "changes", "What's happened lists the drops, slow spells, crashes and restarts AdeeboMeter noticed, with when each began and ended." },
            { "outages", "World outages shows which big services and regions have trouble now, so you know whether it is only you." },
            { "break", "Where's the break? tests each step on the way out - this PC, the Wi-Fi, the router, the provider - and says which one doesn't answer." },
            { "guide", "What's wrong? checks the line and this PC in about a minute and says what it found, with what to do about it." },
            { "phone", "Your phone lets you see this PC and run its checks from your phone, through a link you make with a QR code." },
            { "machines", "My Machines shows your other computers in one place, read only and on your home network. It is off until you switch it on in Settings." } };
        static R PageMeaning(string t)
        {
            var m = Regex.Match(t, @"^(?:and |so |ok )*(?:what (?:does|do|can) (?:the |my |your )?(.+?)(?: (?:page|tab))? (?:do|show|mean)(?: for me)?|what (?:is|are) (?:the |my |your )?(.+?)(?: (?:page|tab))?(?: (?:for|used for|good for))?|what can i do (?:in|with|on) (?:the |my |your )?(.+?)(?: (?:page|tab))?|(?:explain|describe|tell me about) (?:the |my |your )?(.+?)(?: (?:page|tab))?|how does (?:the |my |your )?(.+?)(?: (?:page|tab))? work)$", Ic); if (!m.Success) return null;
            string x = ""; for (int i = 1; i <= 5; i++) if (m.Groups[i].Success) x = m.Groups[i].Value.Trim().ToLowerInvariant();
            bool whatIs = m.Groups[2].Success, named = Is(t, @"\b(?:page|tab)\b|\b(?:for|used for|good for)$"); string id = "", say;
            if (x == "my machines" || x == "machines" && Is(t, @"\bmy machines\b")) id = "machines"; else if (x == "network lab" || x == "lab") id = "lab"; else id = PageIn(x, false);
            /* "what is my storage", "what are the outages": the thing itself, unless the page is meant */
            if (id == "" || !PageSays.TryGetValue(id, out say) || whatIs && !named && Is(x, @"^(?:storage|disk.*|drives?|outages|events|history|timeline|what happened|windows|phone|console|command line|story|checks?|wrong|disk space|has happened|happened|break)$")) return null;
            if (id == "storage" && x != "storage" || id == "windows" && x == "windows" || id == "phone" && !named || id == "changes" && Is(x, @"^(?:history|events|timeline)$") && whatIs) return null;
            var r = New("about:page", null, t); r.Say(say); r.Chips.Add(id == "machines" && !Cfg.Machines ? Chip("Open that setting", "open:settings:My Machines") : Open(id)); return r;
        }

        // "how do i fix my wifi", "make my internet faster": what a person can do, the reading first. Nothing is changed from here
        static R Steps(string t, Monitor M)
        {
            if (!Is(t, @"\b(?:wi-?fi|wireless|internet|connection|net)\b") || Is(t, @"\b(?:password|printer|vpn|call|calls)\b|\bfor me$")) return null;
            if (!Is(t, @"^(?:please |so |and |ok )*(?:how (?:do|can|could|should|would|to)\b.*|(?:what can i do to|ways to|tips to|help me(?: to)?|i want to) )?(?:i |we |you )?(?:fix|repair|improve|boost|strengthen|speed up|(?:make|get) .*(?:faster|better|stronger|quicker|stable|work))\b")) return null;
            bool wifi = Is(t, @"\b(?:wi-?fi|wireless)\b"); var r = New("steps:" + (wifi ? "wifi" : "internet"), null, t); if (dry) return r; double s = Signal(M);
            if (wifi) r.Say(double.IsNaN(s) ? "This PC isn't on Wi-Fi now, so I can't read the signal. For a PC that is:" : "Your Wi-Fi signal is " + N(s) + "% now, " + Judged("wifi", s) + ". In this order:");
            else r.Say("In this order, the cheapest first:");
            var l = new List<string>();
            if (wifi) { l.Add("Unplug the router for 30 seconds, and wait two minutes."); l.Add("Put the router in the open, off the floor, away from the microwave and the TV. Try the PC closer to it: if that helps, it is the distance."); l.Add("Choose the 5 GHz or 6 GHz name if your router shows two. It is faster, but reaches less far."); l.Add("Use a cable once. If the cable is just as slow, it isn't the Wi-Fi."); }
            else { l.Add("Look at what is using the line: a big download or a backup slows everything else."); l.Add("Unplug the router for 30 seconds, and wait two minutes."); l.Add("Use a cable once. If that is much faster, it is the Wi-Fi."); l.Add("Run a speed test on the cable and compare it with what you pay for. If it is far below, that is for your provider."); }
            for (int i = 0; i < l.Count; i++) r.Say((i + 1) + ". " + l[i]);
            r.Say("I can't do these for you. What's wrong? finds which one it is."); r.Offer = Chip("Run What's wrong? (up to a minute)", "whats_wrong"); r.Chips.Add(r.Offer); if (wifi) r.Chips.Add(Open("link")); else r.Chips.Add(Chip("Run Speed test", "run_check", Args("id", "speedtest", "inputs", new List<object>()))); return r;
        }

        // "good ping for gaming": the figure games need, and this line's own beside it
        static R GamePing(string t, Monitor M)
        {
            if (!Is(t, @"\b(?:ping|latency)\b") || !Is(t, @"\b(?:games?|gaming|gamers?|valorant|fortnite|warzone|cs2|apex)\b") || !Is(t, @"\b(?:good|best|ideal|normal|recommended|acceptable|decent|need|should)\b") || Is(t, @"\b(?:my|slow|high|bad|spik\w*|lag\w*|drop\w*|why|fix|test|check|not)\b") || Is(t, DayRe)) return null;
            var r = New("fact:rule", null, t); r.Ctx["metric"] = "internet"; if (dry) return r; double p = Num1(M == null ? null : M.Latest, "internet");
            r.Say("For games: under 30 ms is excellent, 30 to 60 ms is good, 60 to 100 ms is playable, over 100 ms you feel it. Steady matters as much as low."); if (!double.IsNaN(p)) r.Say("Yours now: " + N(p) + " ms to the internet. A game's own server can be further away."); return r;
        }

        // "is my cpu throttling": the processor's own counters, not the whole hardware list (that took 4 to 40 s the first time)
        static R Throttling(string t)
        {
            if (!Is(t, @"^(?:so |and |ok )*(?:is|are) (?:my |the |this )?(?:cpu|processor|pc|computer|laptop)(?: (?:being|getting))?(?: (?:thermal|thermally))? throttl(?:ing|ed)(?: (?:now|right now|at the moment))?$")) return null;
            var r = New("fact:throttling", null, t); r.Ctx["metric"] = "cpu"; if (dry) return r; HwLive.Live l; try { l = HwLive.Get(3); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ask throttling: " + e.Message); l = null; }
            r.Chips.Add(Open("hw")); if (l == null || double.IsNaN(l.PerfPct) && double.IsNaN(l.Limit)) return r.Say("Windows didn't give the processor's speed just now. Hardware has it when it answers.");
            double to = l.HeldTo(); r.Say(!double.IsNaN(to) && !HwLive.Lasting(l) ? (HwLive.OnBattery() && to >= 60 ? "No: it runs slower on battery, which is how Windows saves power." : "Only for a moment so far: it is busy and runs at " + Pc(Math.Round(to)) + " of its base speed. If it lasts half a minute, it is being held back.") : l.Held() ? "Yes: the firmware holds the processor at " + Pc(l.Limit) + " of its speed now, usually for heat or power." : !double.IsNaN(to) ? "Yes: it is busy but runs at " + Pc(Math.Round(to)) + " of its base speed. Likely why: " + HwLive.HeldWhyNow(l.Limit) + "." : "No: nothing holds the processor back now."); if (!double.IsNaN(l.PerfPct)) r.Say("Speed now: " + Pc(Math.Round(l.PerfPct)) + " of its base speed" + (double.IsNaN(l.Busy) ? "." : ", " + Pc(Math.Round(l.Busy)) + " busy."));
            return !double.IsNaN(to) ? r : r.Say("It shows under load: ask again while a game or a heavy program runs.");
        }

        const string ProviderAsk = @"^(?:so |and )*(?:who|what|which)(?: one)? (?:is|are) (?:my |the |our )?(?:internet |current )?(?:isp|provider|internet company|service provider)(?: (?:here|called|now))?$|^(?:which|what|who) (?:isp|provider|internet provider|internet company) (?:do i (?:have|use)|am i (?:with|on|using))$";
        static R Provider(string t, Monitor M)
        {
            if (!Is(t, ProviderAsk)) return null;
            string p = M == null ? "" : M.Isp ?? ""; if (p == "") return null;   /* not known here: MindBot may have been told */
            return New("fact:provider", null, t).Say("It looks like " + p + ". That is the name the first router after yours gives.");
        }

        // "explain more", "tell me more": about the answer before, never a page
        static readonly Regex MoreAsk = new Regex(@"^(?:please |can you |could you |ok |and )*(?:(?:explain|tell me|say|give me|show me)(?: (?:it|that|this|me))?(?: (?:a bit|a little|some))? (?:more|further|in (?:more )?detail)(?: (?:details?|please|about (?:it|that|this)))?|more details?|elaborate|go on|explain (?:it|that|this))$", Ic);
        static R MoreOf(string t, string was, Dictionary<string, object> c, Monitor M)
        {
            if (!MoreAsk.IsMatch(t) || was == "" && string.IsNullOrWhiteSpace(chat)) return null; var r = was == "" ? null : Why(was, c, M); if (r != null) return r; r = new R { Ctx = c, Keep = true }; r.Did.Add("more");
            if (was.StartsWith("def:", StringComparison.Ordinal))
            {
                string x = was.Substring(4); var l = Knowledge.Learn().FirstOrDefault(z => z.Keys.Contains(x, StringComparer.OrdinalIgnoreCase)); var e = Explain.Find(x); string told = chat ?? "";
                if (l != null) foreach (var s in new[] { l["line"], l["breaks"] == "" ? "" : "When it goes wrong: " + l["breaks"] }) if (s != "" && told.IndexOf(s, StringComparison.Ordinal) < 0) r.Say(s);
                if (e != null) foreach (var s in new[] { e.What, e.How, e.Why }) if (!string.IsNullOrEmpty(s) && told.IndexOf(s, StringComparison.Ordinal) < 0 && r.Text.Count < 3 && !r.Text.Contains(s)) r.Say(s);
                r.Chips.Add(Open("learn")); return r.Text.Count > 0 ? r : r.Say("That is all I have on it here. Lessons has the longer story.");
            }
            return r.Say("That is all I have on that. Ask about one part of it, or say what you want to find out.");
        }
    }
}
