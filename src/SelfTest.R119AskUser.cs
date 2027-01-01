// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// The self-test for steering the app through Ask in plain words (22 Dec 2026, src/Ask/AskDo.cs + knowledge/ask-do.txt).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    static partial class SelfTest
    {
        static partial void R119AskUserTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<string, List<string>> done = (ok, bad) => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad)); sb.Append("    ").Append(ok).Append("\r\n"); };
            var checks = new List<object>();   /* the ids the sentences below need; the real list is read by the window */
            foreach (var c in new[] { "speedtest|Speed test", "ping|Ping", "mtr|Path recorder (MTR)", "port|Port check", "https|HTTPS", "dig|DNS lookup", "dltime|Download time", "inventory|Devices on this network", "drivers|Drivers", "ispreport|Report for my provider", "dnsrace|DNS speed test", "pcsecure|Is this PC secure?" })
                checks.Add(new Dictionary<string, object> { { "id", c.Split('|')[0] }, { "title", c.Split('|')[1] }, { "what", "What it does." }, { "inputs", new List<object> { "a", "b" } } });
            Func<string, string, Dictionary<string, object>> ask = (q, ctx) => AskDo.Answer(q, ctx, M, checks) ?? new Dictionary<string, object>();
            Func<Dictionary<string, object>, string> did = d => d.ContainsKey("problem") ? "problem:" + d["problem"] : d.ContainsKey("did") ? string.Join("+", ((List<object>)d["did"]).Cast<string>()) : "";
            Func<Dictionary<string, object>, string> ctxOf = d => d.ContainsKey("ctx") ? (string)d["ctx"] : "";
            Func<Dictionary<string, object>, string> offer = d => { if (!d.ContainsKey("offer")) return ""; var o = (Dictionary<string, object>)d["offer"]; object ao; var a = o.TryGetValue("args", out ao) ? ao as Dictionary<string, object> : null; return o["call"] + (a == null ? "" : " " + string.Join(" ", a.Select(kv => kv.Value is List<object> ? string.Join(",", ((List<object>)kv.Value).Cast<string>()) : kv.Value as string))); };

            T("r119 ask: every id a sentence can lead to exists", () =>
            {
                var bad = new List<string>(); List<string> sets, tools; using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) { sets = v.SetLabels(); tools = v.ToolIds(); }
                foreach (var id in AskDo.Ids())
                {
                    int i = id.IndexOf(':'); string kind = i < 0 ? "" : id.Substring(0, i), w = i < 0 ? id : id.Substring(i + 1);
                    if ((kind == "tool" || kind == "act") && !Mcp.Tools.Any(t => t[0] == w)) bad.Add(id + ": no such question");
                    if (kind == "tool" && !Mcp.Tools.Any(t => t[0] == w && t[3] == "1")) bad.Add(id + " is answered without asking but isn't level 1");
                    if (kind == "check" && !tools.Contains(w)) bad.Add(id + ": no such check");
                    if (kind == "page" && !AskTopics.PageKnown(w)) bad.Add(id + ": no such page");
                    if (kind == "set" && !sets.Any(s => s.StartsWith(w, StringComparison.OrdinalIgnoreCase))) bad.Add(id + ": no such setting");
                    if (kind == "" && AskTopics.AnswerFor(id, "") == null) bad.Add(id + ": no such topic");
                }
                done("all " + AskDo.Ids().Count() + " exist; what is answered at once is level 1", bad);
            });
            T("r119 ask: plain words reach the reading, check, page or setting", () =>
            {
                var bad = new List<string>();
                foreach (var w in new[] { "what happened yesterday|tool:what_happened", "wat happend last nite|tool:what_happened", "which app is eating my data|data:apps", "whats using my cpu|top:apps", "how much ram am i using|tool:status", "turn on dark mode|set:Theme", "take me to wifi|page:link", "has anyone used my camera|tool:privacy_log", "kill chrome|no:close", "what is claude doing right now|tool:agents", "restart my router|no:router", "who is on my wifi|check:inventory", "run a speed test pls|check:speedtest" })
                { var p = w.Split('|'); string got = did(ask(p[0], "")); if (got != p[1]) bad.Add("\"" + p[0] + "\" -> " + got + ", wanted " + p[1]); }
                foreach (var q in new[] { "my internet is slow", "my wifi keeps dropping", "my game is lagging" }) { string got = did(ask(q, "")); if (!got.StartsWith("problem:", StringComparison.Ordinal)) bad.Add("a problem not taken as one: " + q + " -> " + got); }
                foreach (var q in new[] { "tell me a joke about cows", "write a poem about bananas", "bonjour comment vas tu", "what is the capital of peru" }) { string got = did(ask(q, "")); if (got != "") bad.Add("not ours, but answered: " + q + " -> " + got); }
                done("13 sentences reach their thing, 3 problems stay problems, 4 others are left alone", bad);
            });
            T("r119 ask: an address, a port, a size and a day are read out of the sentence", () =>
            {
                var bad = new List<string>();
                foreach (var w in new[] { "ping 8.8.8.8 for a while|run_check ping 8.8.8.8", "is port 3389 open on 10.0.0.5|run_check port 10.0.0.5:3389", "look up the mx record for example.com|run_check dig example.com,MX", "how long to download 50 gb|run_check dltime 50 GB", "watch example.org for me|pin_destination example.org", "is example.com down or is it me|check_destination example.com" })
                { var p = w.Split('|'); string got = offer(ask(p[0], "")); if (got != p[1]) bad.Add("\"" + p[0] + "\" -> " + got); }
                var now = new DateTime(2026, 12, 22, 15, 0, 0);   /* a Tuesday */
                foreach (var w in new[] { "yesterday|2026-12-21", "last night|last_night", "on monday|2026-12-21", "on tuesday|2026-12-15", "3 days ago|2026-12-19", "at 3 am|2026-12-22 03:00", "yesterday at 9pm|2026-12-21 21:00", "today|today" })
                { var p = w.Split('|'); string got = AskDo.WhenIn(p[0], now).Arg; if (got != p[1]) bad.Add(p[0] + " is " + got); }
                if (did(ask("trace the route to", "")) == "check:port") bad.Add("a port check with no address");
                done("8.8.8.8, 10.0.0.5:3389, MX, 50 GB; eight ways to say when", bad);
            });
            T("r119 ask: a short line after an answer keeps its subject", () =>
            {
                var bad = new List<string>(); string st = "{\"did\":\"tool:status\",\"metric\":\"internet\"}";
                Action<string, string, string> to = (q, ctx, want) => { string got = did(ask(q, ctx)); if (got != want) bad.Add("\"" + q + "\" -> " + got + ", wanted " + want); };
                to("and yesterday?", st, "tool:compare"); to("and cpu?", st, "tool:status"); to("no, the hardware one", ctxOf(ask("open gpu", "")), "page:hw");
                to("and yesterday?", "{\"did\":\"tool:what_happened\"}", "tool:what_happened"); to("and memory?", "{\"did\":\"top:apps\"}", "top:apps"); to("never mind", st, "cancel"); to("no wait dont", st, "cancel");
                if (ask("no wait dont", st).ContainsKey("offer")) bad.Add("a cancel with an offer");
                var two = did(ask("open my storage and run a speed test", "")); if (two != "page:storage+check:speedtest") bad.Add("two things: " + two);
                done("yesterday, cpu, memory, the other page, never mind, and two things at once", bad);
            });
            T("r119 ask: what sends or changes only offers; a setting or a refusal never runs anything", () =>
            {
                var bad = new List<string>();
                foreach (var q in new[] { "kill chrome", "uninstall steam", "turn off my firewall", "reboot my router", "delete my temp files", "hack my neighbours wifi", "crack a wifi password", "shut down my pc" })
                { var d = ask(q, ""); string o = offer(d); if (!did(d).StartsWith("no:", StringComparison.Ordinal) || o != "" || (bool)d["go"]) bad.Add(q + " -> " + did(d) + " " + o); else if (((string)d["text"]).IndexOf("can't", StringComparison.Ordinal) < 0 && ((string)d["text"]).IndexOf("won't", StringComparison.Ordinal) < 0) bad.Add(q + ": not said plainly"); }
                foreach (var q in new[] { "turn on dark mode", "stop recording my history", "turn off notifications" }) if (offer(ask(q, "")).IndexOf("open:settings:", StringComparison.Ordinal) != 0) bad.Add(q + " doesn't open the setting: " + offer(ask(q, "")));
                foreach (var kv in new[] { "flush_dns|2", "run_check|2", "pin_destination|3" }) { var p = kv.Split('|'); var t = Mcp.Tools.FirstOrDefault(x => x[0] == p[0]); if (t != null && int.Parse(t[3]) < 2) bad.Add(p[0] + " no longer asks first"); }
                done("8 refusals, 3 settings opened, not changed", bad);
            });
            T("r119 ask: the time asked about is read whole - the part of the day, the clock, a date, a span", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 22, 15, 0, 0);   /* a Tuesday */ Func<DateTime, string> f = d => d.ToString("MM-dd HH:mm");
                foreach (var w in new[] { "friday evening|12-18 18:00|12-19 00:00", "on thursday morning|12-17 06:00|12-17 12:00", "friday night's|12-18 18:00|12-19 06:00", "last night at 10:30pm|12-21 21:30|12-21 23:30", "yesterday at noon|12-21 11:00|12-21 13:00", "yesterday|12-21 00:00|12-22 00:00", "between 2 and 4 pm on saturday|12-19 14:00|12-19 16:00",
                    "on 18 december|12-18 00:00|12-19 00:00", "2 hours ago|12-22 12:00|12-22 14:00", "last night at 2am|12-22 01:00|12-22 03:00", "at 9 yesterday evening|12-21 20:00|12-21 22:00", "this week|12-16 00:00|12-22 15:00" })
                { var p = w.Split('|'); var g = AskDo.WhenIn(p[0], now); if (f(g.From) != p[1] || f(g.To) != p[2]) bad.Add(p[0] + " is " + f(g.From) + " to " + f(g.To)); }
                if (!AskDo.WhenIn("at 6pm today", now).Ahead) bad.Add("18:00 is not ahead of 15:00");
                foreach (var q in new[] { "how was my wifi on friday", "ping last night at 10pm" }) if (!AskDo.NotNow(q)) bad.Add("taken for now: " + q);
                foreach (var q in new[] { "my internet is slow", "my wifi is bad today", "what is my ping" }) if (AskDo.NotNow(q)) bad.Add("not taken for now: " + q);
                done("12 ways to say when, one still to come, now kept apart from then", bad);
            });
            T("r119 ask: another day is answered from that day's record, one program with its own numbers, and nothing recorded is never fine", () =>
            {
                var bad = new List<string>(); string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-askgate-" + Guid.NewGuid().ToString("N")), hist = System.IO.Path.Combine(tmp, "h"), led = System.IO.Path.Combine(tmp, "l"); bool keepHist = Cfg.History, keepTesting = Ledger.Testing;
                var ci = System.Globalization.CultureInfo.InvariantCulture; var day = DateTime.Today.AddDays(-9); string iso = day.ToString("yyyy-MM-dd", ci), gone = day.AddDays(-1).ToString("yyyy-MM-dd", ci);
                try
                {
                    System.IO.Directory.CreateDirectory(hist); System.IO.Directory.CreateDirectory(led); var m = new StringBuilder();
                    for (int i = 0; i < 1440; i++) { bool weak = i >= 1140 && i < 1260, off = i >= 1200 && i < 1212, hot = i >= 840 && i < 960; m.Append(TimeSpan.FromMinutes(i).ToString("hh\\:mm\\:ss", ci)).Append(",0,").Append(hot ? "96" : "12").Append(",55,2,").Append(weak ? "60" : "4").Append(',').Append(off ? "" : weak ? "142" : "19").Append(',').Append(weak ? "30" : "82").Append(",0.5,6,30,").Append(off ? "100" : "0").Append(",400,5,1,aa,0.3,50,-300,w\r\n"); }
                    System.IO.File.WriteAllText(System.IO.Path.Combine(hist, iso + ".csv"), m.ToString()); System.IO.File.WriteAllText(System.IO.Path.Combine(hist, iso + "-events.csv"), "20:00:00,2,inet,The internet stopped answering\r\n20:12:00,0,inet,The internet is back after 12 min\r\n");
                    System.IO.File.WriteAllText(System.IO.Path.Combine(led, "apps-" + day.ToString("yyyy-MM", ci) + ".csv"), iso + "T14,HandBrake,80,1200,60\r\n" + iso + "T14,chrome,4,900,60\r\n");
                    History.DirOverride = hist; Ledger.Testing = false; Ledger.DirOverride = led; Ledger.ResetForTest(); Cfg.History = true;
                    Action<string, string, string> has = (q, want, not) =>
                    {
                        object o; var d = ask(q, ""); string got = d.TryGetValue("text", out o) ? o as string ?? "" : ""; foreach (var x in want.Split('|')) if (got.IndexOf(x, StringComparison.Ordinal) < 0) bad.Add("\"" + q + "\" has no \"" + x + "\": " + got.Replace("\n", " / "));
                        foreach (var x in not.Split('|')) if (x != "" && got.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0) bad.Add("\"" + q + "\" says \"" + x + "\"");
                    };
                    has("how was my wifi signal on " + iso + " at 7:30 pm", "30%", "82%"); has("what was my ping on " + iso + " at noon", "19 ms", "142"); has("how busy was the cpu on " + iso + " at 3pm", "96%", "right now");
                    has("did my internet drop on " + iso, "20:00 to 20:12|12 min", "No outage"); has("why was the internet down on " + iso + " at 9am", "don't see that in the record|no outage", "network is fine");
                    has("how much cpu did chrome use on " + iso, "Chrome|4%", "96%"); has("how was my ping on " + gone, "recorded nothing", "no problems|fine|19 ms"); has("did the internet drop on " + gone, "recorded nothing", "no problems|no outage|fine");
                    string c1 = ctxOf(ask("how busy was the cpu on " + iso + " at 3pm", "")); var fo = ask("and the memory?", c1); if (((string)fo["text"]).IndexOf("55%", StringComparison.Ordinal) < 0) bad.Add("\"and the memory?\" lost its time: " + fo["text"]);
                }
                finally { History.DirOverride = null; Ledger.DirOverride = null; Ledger.ResetForTest(); Ledger.Testing = keepTesting; Cfg.History = keepHist; try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } }
                done("eight questions about two days, and one that follows", bad);
            });
            T("r119 ask: what can't be measured is said, what is to come isn't known, and English is English", () =>
            {
                var bad = new List<string>(); Action<string, string> to = (q, want) => { string got = did(ask(q, "")); if (got != want) bad.Add("\"" + q + "\" -> " + got + ", wanted " + want); };
                to("how hot is my processor", "no:temperature"); to("how fast are my fans spinning", "no:fans"); to("how many fps did i get in minecraft", "no:fps"); to("how will my wifi be tomorrow", "past:ahead");
                foreach (var q in new[] { "could you kindly tell me whether everything seems alright", "which programs launch when windows boots", "my printer refuses to print", "make the corner widget larger" }) if (AskDo.Foreign(q)) bad.Add("English, taken for another language: " + q);
                foreach (var q in new[] { "pourquoi mon internet est lent", "mi internet es muy lento", "warum ist mein wlan so langsam", "\u0627\u0644\u0625\u0646\u062a\u0631\u0646\u062a \u0628\u0637\u064a\u0621" }) if (!AskDo.Foreign(q)) bad.Add("taken for English: " + q);
                done("4 honest answers, 4 English sentences, 4 others", bad);
            });
            T("r119 ask: the network isn't called fine before it is measured", () =>
            {
                var bad = new List<string>(); var s = new Snap(); s.Cpu = 100; s.Mem = 50; s.GwMs = s.Ping = s.LossPct = s.Jitter = double.NaN; s.CpuSteady = 100;
                var r = AdeeboMeter.Ask.Answer("slow", s, double.NaN, double.NaN, 0);
                if (r.Sub.Contains("network is fine") || r.Title.Contains("not the internet")) bad.Add(r.Title + " / " + r.Sub);
                var quiet = new Snap(); quiet.Cpu = 5; quiet.Mem = 40; quiet.GwMs = quiet.Ping = quiet.LossPct = quiet.Jitter = double.NaN;
                var r2 = AdeeboMeter.Ask.Answer("slow", quiet, double.NaN, double.NaN, 0); if (r2.Facts.Any(f => f.Lv == 3) && AskWindow.VoiceKey("slow", r2, 0, false) == "all.good") bad.Add("\"everything is fine\" over " + r2.Facts.Count(f => f.Lv == 3) + " facts not measured");
                done("a busy PC with no network reading: \"" + r.Title + "\"", bad);
            });

            // ---------- round 3: the plain facts, what words mean, the app itself, the answer before
            Func<Dictionary<string, object>, string> says = d => d.ContainsKey("text") ? (string)d["text"] : "";
            T("ask 30 Dec: what is about the person, the chat or the world goes to MindBot first; a page, a word, the Wi-Fi's steps and a game's ping are answered", () =>
            {
                var bad = new List<string>();
                foreach (var q in new[] { "my name is Sam", "call me Sam", "i feel sad", "i am so stressed", "what did i tell you", "what do you know about me", "what is the capital of canada", "my wife left", "explain more", "tell me more" }) { var d = ask(q, ""); if (d.Count > 0 && !d.ContainsKey("maybe") && !d.ContainsKey("strange")) bad.Add("MindBot isn't asked first: " + q + " -> " + did(d)); }
                foreach (var q in new[] { "my internet is slow", "what is using my cpu", "run a speed test", "how much memory is free", "how was my ping yesterday" }) if (ask(q, "").ContainsKey("strange")) bad.Add("taken for strange: " + q);
                foreach (var w in new[] { "what does the network lab do|about:page|watch what a packet does", "what is the network lab|about:page|build a network", "what does the toolbox do|about:page|every check", "what does my storage do|about:page|fills a drive", "what is wifi 6|def:wifi 6|802.11ax", "what is wi-fi 7|def:wifi 7|802.11be", "what is throttling|def:throttling|on purpose", "what is thermal throttling|def:throttling|too hot", "what is fibre|def:fiber|light",
                    "good ping for gaming|fact:rule|under 30 ms", "what is a good ping for gaming|fact:rule|under 30 ms", "what is a good ping|fact:rule|under 50 ms", "how do i fix my wifi|steps:wifi|1. Unplug the router", "how can i make my wifi faster|steps:wifi|5 GHz", "how do i make my internet faster|steps:internet|speed test", "is my cpu throttling|fact:throttling|processor", "speed up my computer|no:boost|can't speed" })
                { var p = w.Split('|'); var d = ask(p[0], ""); string got = did(d); if (got != p[1]) bad.Add("\"" + p[0] + "\" -> " + got + ", wanted " + p[1]); else if (says(d).IndexOf(p[2], StringComparison.Ordinal) < 0) bad.Add(p[0] + ": " + Draw.Trunc(says(d), 140)); }
                foreach (var q in new[] { "i am tired of my slow internet", "my son is lagging in his game", "calls are bad" }) if (!did(ask(q, "")).StartsWith("problem:", StringComparison.Ordinal)) bad.Add("a problem taken for small talk: " + q + " -> " + did(ask(q, "")));
                var df = ask("what is bufferbloat", ""); var mo = ask("explain more", ctxOf(df)); if (did(mo) != "more" || says(mo).Length < 20) bad.Add("explain more, after a word: " + did(mo) + " " + says(mo));
                string sl = did(ask("explain more", "{\"did\":\"problem:slow\",\"q\":\"my internet is slow\"}")); if (sl != "why") bad.Add("explain more, after a problem: " + sl);
                var am = AskDo.Answer("explain more", "", M, checks, "", "Ottawa is the capital of Canada."); if (am == null || did(am) != "more") bad.Add("explain more, after an answer of MindBot's: " + (am == null ? "nothing" : did(am))); if (says(ask("what is wifi 6", "")).IndexOf("As a rule", StringComparison.Ordinal) >= 0) bad.Add("a signal rule under wifi 6");
                string isp = M.Isp; try { M.Isp = ""; if (ask("who is my isp", "").Count > 0) bad.Add("a provider that isn't known: " + did(ask("who is my isp", ""))); M.Isp = "Testnet"; if (says(ask("who is my isp", "")).IndexOf("It looks like Testnet", StringComparison.Ordinal) != 0) bad.Add("a provider that is known"); } finally { M.Isp = isp; }
                var pr = AskDo.Answer("printer not working", "", M, null); if (pr == null || did(pr) != "need:list") bad.Add("a printer before the list is there: " + (pr == null ? "nothing" : did(pr)));
                done("10 to MindBot first, 5 not, 17 answered, 3 problems stay problems, 2 ways on, and the list still loading", bad);
            });
            T("r119 ask: a plain question gets the fact its page shows, a word its meaning, a question about the app the true answer", () =>
            {
                var bad = new List<string>();
                foreach (var p in new[] { "how much memory is free|fact:memory|GB", "what version of adeebometer is this|about:version|" + Program.Version, "how long has my pc been running|fact:uptime|since", "is my antivirus on|fact:av|", "is the firewall on|fact:fw|", "how many programs start with windows|fact:startup|with Windows",
                    "what is my battery at|fact:battery|attery", "how full is my drive|fact:space|free of", "what processor do i have|fact:cpu|", "what does jitter mean|def:jitter|uneven", "what is dns|def:dns|name", "explain packet loss to me|def:packet loss|never arrive", "which ai are you using|about:model|No online AI", "can you see my passwords|about:passwords|No.",
                    "does adeebometer send my data to anyone|about:sends|No information about you", "is adeebometer free|about:price|free", "what is a good ping|fact:rule|under 50 ms", "when was this computer turned on|fact:uptime|since", "do i need to plug in soon|fact:battery|attery", "how much am i uploading now|tool:status|Upload right now", "is it good|need:what|Which one do you mean" })
                {
                    var x = p.Split('|'); var d = ask(x[0], ""); string t0 = says(d); if (!d.ContainsKey("did")) { if (x[1] != "fact:cpu") bad.Add(x[0] + ": no answer"); continue; }
                    if (did(d) != x[1] || t0.IndexOf(x[2], StringComparison.OrdinalIgnoreCase) < 0) bad.Add(x[0] + ": " + did(d) + ", " + Draw.Trunc(t0, 80)); if (t0.IndexOf("I can't change", StringComparison.Ordinal) >= 0) bad.Add(x[0] + ": \"can't change\" to a question");
                }
                foreach (var q in new[] { "turn off my firewall", "restart my router" }) if (!did(ask(q, "")).StartsWith("no:", StringComparison.Ordinal)) bad.Add(q + ": " + did(ask(q, "")));
                done("21 plain questions", bad);
            });
            T("r119 ask: \"is that normal\" judges the last answer's subject, \"you said\" is checked against what was said", () =>
            {
                var bad = new List<string>(); var a = ask("how much memory is free", ""); var b = ask("is that normal?", ctxOf(a)); if (says(b).IndexOf("Memory in use now", StringComparison.Ordinal) < 0 || says(b).IndexOf("Processor", StringComparison.Ordinal) >= 0) bad.Add("normal after memory: " + Draw.Trunc(says(b), 120));
                var g = ask("and what is a good one", ctxOf(ask("what does ping mean", ""))); if (says(g).IndexOf("under 50 ms", StringComparison.Ordinal) < 0) bad.Add("a good one, after ping: " + Draw.Trunc(says(g), 120));
                foreach (var q in new[] { "what did codex do yesterday", "was claude code working on something yesterday" }) if (!did(ask(q, "")).StartsWith("past:", StringComparison.Ordinal)) bad.Add(q + ": " + did(ask(q, "")));
                var n = AskDo.Answer("you said the internet dropped on 2 january", "", M, checks, "", "Memory in use: 5 GB"); if (says(n).IndexOf("I didn't say that from this PC's readings in this chat", StringComparison.Ordinal) != 0) bad.Add("never said: " + Draw.Trunc(says(n), 120));
                var y = AskDo.Answer("you said memory is 45% full", "", M, checks, "", "The memory is 45% full now."); if (says(y).IndexOf("What I said here was: \"The memory is 45% full now.\"", StringComparison.Ordinal) != 0) bad.Add("said: " + Draw.Trunc(says(y), 120)); done("4 follow-ups, 2 about an AI agent", bad);
            });
            T("r119 ask: outages come from the outage list with every day asked; two spans are the two asked for; upload stays upload", () =>
            {
                var bad = new List<string>(); string two = says(ask("were there any outages on monday or tuesday", "")); if (two.Split('\n').Count(l => l.StartsWith("• On ", StringComparison.Ordinal)) != 2) bad.Add("two days: " + Draw.Trunc(two, 160)); if (two.IndexOf("middle value", StringComparison.Ordinal) >= 0) bad.Add("two days answered with ping figures");
                string wk = says(ask("did i have more outages this week than last week", "")); if (wk.IndexOf("the 7 days before", StringComparison.Ordinal) < 0) bad.Add("this week and last week: " + Draw.Trunc(wk, 160)); string up = says(ask("how much upload is there right now", "")); if (up.IndexOf("down", StringComparison.Ordinal) >= 0 || up.IndexOf("pload", StringComparison.Ordinal) < 0) bad.Add("upload: " + Draw.Trunc(up, 160)); done("3 questions", bad);
            });
            T("r119 ask: Ctrl+K opens a check by its name, offers a command, and answers nothing with Ask off", () =>
            {
                var bad = new List<string>(); bool was = Cfg.AskOn;
                using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) try
                {
                    foreach (var on in new[] { true, false })
                    {
                        Cfg.AskOn = on; string w = on ? "on: " : "off: ";
                        foreach (var p in new[] { "flush my dns|" + L.T("Empty Windows' name cache (flush DNS)"), "flush dns|" + L.T("Empty Windows' name cache (flush DNS)"), "speed test|" + L.T("Speed test"), "port check tool|" + L.T("Port test") }) { var r = v.AskRows(p.Split('|')[0]); if (r == null || r.Count == 0 || !r[0].Sure || r[0].Title.IndexOf(p.Split('|')[1], StringComparison.OrdinalIgnoreCase) < 0) bad.Add(w + p + ": " + (r == null || r.Count == 0 ? "nothing" : r[0].Title)); }
                    }
                    foreach (var q in new[] { "how much memory is free", "my internet is really slow today", "what happened to my internet yesterday", "what does jitter mean", "is my antivirus on" }) { var r = v.AskRows(q); if (r != null && r.Any(x => x.Answer != null || x.Title == L.T("Ask about this") || x.Title.Length > 60 || x.Title.IndexOf(" GB", StringComparison.Ordinal) >= 0)) bad.Add("off, answered: " + q + ": " + r[0].Title); }
                }
                finally { Cfg.AskOn = was; }
                done("13 searches", bad);
            });
            // ---------- 22 Dec: a check that Ask started can be stopped, and only that one
            T("r119 ask: cancel, closing the window and Ask off each stop the running check; no verdict from half of it, and the next one runs at once", () =>
            {
                var bad = new List<string>(); var cr0 = Mcp.CheckRun; var ca0 = Mcp.CheckAllowed; var cl0 = Mcp.CheckList; bool on0 = Cfg.AskOn; Toolkit.Run last = null; var other = new Toolkit.Run(); bool deaf = false;
                var pages = new List<AskWindow>(); Func<Func<bool>, int, bool> until = (f, ms) => { var end = DateTime.UtcNow.AddMilliseconds(ms); while (!f()) { if (DateTime.UtcNow > end) return false; System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(20); } return true; };
                Action quota = () => { lock (Mcp.askedAt) { Mcp.askedAt.Clear(); Mcp.askedBy.Clear(); } };
                var one = new Dictionary<string, object> { { "id", "standin" } };
                try
                {
                    Mcp.CheckAllowed = null; Mcp.CheckList = null; Cfg.AskOn = true;
                    Mcp.CheckRun = (id, ins, run, fin) =>
                    {
                        if (id == "quick") { fin("Quick", new List<string[]> { new[] { "0", "Delay", "7 ms", "", "" } }); return; }
                        last = run; System.Threading.ThreadPool.QueueUserWorkItem(_ => { var end = DateTime.UtcNow.AddSeconds(20); while ((deaf || !run.Stop) && DateTime.UtcNow < end) System.Threading.Thread.Sleep(20); fin("Stand-in", new List<string[]> { new[] { "0", "Delay so far", "12 ms", "", "" }, new[] { "0", "Verdict", "100% fine", "", "" }, new[] { "0", "For calls", "good", "", "" } }); });
                    };
                    Func<AskWindow> start = () => { quota(); last = null; var w = AskWindow.ForTest(M); pages.Add(w); w.GoForTest("run_check", one); if (!until(() => last != null, 5000)) bad.Add("the stand-in check didn't start"); return w; };
                    // cancel
                    var a = start(); if (last != null && last.Stop) bad.Add("stopped before anyone asked"); var j = a.StopJobs(); if (last == null || !last.Stop) bad.Add("cancel: run.Stop is still false"); string say = AskJob.Say(j);
                    if (j.Count != 1 || say.IndexOf("Stopped: the standin check.", StringComparison.Ordinal) != 0 || say.IndexOf("Delay so far: 12 ms", StringComparison.Ordinal) < 0) bad.Add("cancel says: " + say);
                    if (say.IndexOf("fine", StringComparison.Ordinal) >= 0 || say.IndexOf("good", StringComparison.Ordinal) >= 0) bad.Add("a verdict from half a check: " + say);
                    if (a.JobsNow != 0 || a.StopJobs().Count != 0) bad.Add("a second cancel stopped something again");
                    // the next one at once
                    quota(); var sw = System.Diagnostics.Stopwatch.StartNew(); var next = Mcp.RunForAsk("run_check", new Dictionary<string, object> { { "id", "quick" } }, M, new AskJob(-2.0, "run_check", one)); if (!next.Item1 || next.Item2.IndexOf("7 ms", StringComparison.Ordinal) < 0 || sw.ElapsedMilliseconds > 3000) bad.Add("the next check: " + sw.ElapsedMilliseconds + " ms, " + Draw.Trunc(next.Item2, 80));
                    // the strip says what is running, and its Stop button stops it
                    var f = start(); string st = f.ShowForTest(); if (!st.StartsWith("Running|The standin check - ", StringComparison.Ordinal) || !st.EndsWith("|Stop", StringComparison.Ordinal)) bad.Add("the strip says: " + st);
                    f.PressStop(); if (last == null || !last.Stop || f.JobsNow != 0 || f.StripSays != "") bad.Add("the Stop button: " + f.StripSays);
                    // the window closes
                    var b = start(); b.Close(); if (last == null || !last.Stop) bad.Add("window closed: run.Stop is still false");
                    // Ask turned off; the check itself notices, no window needed
                    var c = start(); Cfg.AskOn = false; if (!until(() => last != null && last.Stop, 3000)) bad.Add("Ask off: run.Stop is still false"); Cfg.AskOn = true; until(() => c.JobsNow == 0, 4000);
                    // a check that won't stop: said, and the chat isn't held for it
                    deaf = true; var e = start(); sw.Restart(); say = AskJob.Say(e.StopJobs(), 300); if (sw.ElapsedMilliseconds > 2000 || say.IndexOf("can't be interrupted", StringComparison.Ordinal) < 0) bad.Add("a check that won't stop: " + say); deaf = false;
                    if (AskDo.CutAtEnd("One sentence that is long enough to be kept whole here. Pick the one you want", 65) != "One sentence that is long enough to be kept whole here.") bad.Add("a text cut in the middle of a sentence");
                    if (other.Stop) bad.Add("another run was stopped too");
                    // a check without a job of Ask's (the Toolbox, an assistant) isn't touched by Ask stopping its own
                    var mine = new AskJob(-2.0, "run_check", one); var own = new Toolkit.Run(); mine.Add(own); mine.Stop(); if (!own.Stop || other.Stop) bad.Add("the job stopped the wrong run"); var late = new Toolkit.Run(); mine.Add(late); if (!late.Stop) bad.Add("a run that began after the stop goes on");
                }
                finally { deaf = false; Cfg.AskOn = on0; foreach (var w in pages) w.Dispose(); until(() => false, 300); Mcp.CheckRun = cr0; Mcp.CheckAllowed = ca0; Mcp.CheckList = cl0; quota(); }
                done("4 ways to stop, the next check at once", bad);
            });
            T("r119 ask: undo says what a note, a saved flow and a flow's run left behind", () =>
            {
                var bad = new List<string>(); Func<string, string> undo = l => says(AskDo.Answer("undo", "", M, checks, l) ?? new Dictionary<string, object>());
                foreach (var p in new[] { "note_incident 12|incident 12", "flow_propose evening-check|evening-check", "flow_propose evening-check|Delete", "flow_run evening-check|Outputs" }) { var x = p.Split('|'); string s = undo(x[0]); if (s.IndexOf(x[1], StringComparison.Ordinal) < 0 || s.IndexOf("nothing to undo", StringComparison.Ordinal) >= 0) bad.Add(x[0] + ": " + s); }
                if (AskWindow.Did("flow_propose", new Dictionary<string, object> { { "name", "My Flow" } }, "{\"saved\":true,\"flow\":\"my-flow\"}") != "flow_propose my-flow" || AskWindow.Did("note_incident", new Dictionary<string, object> { { "id", 12.0 } }, "Noted") != "note_incident 12") bad.Add("the name of what was done");
                foreach (var q in new[] { "stop the speed test", "cancel the check", "stop it please", "stop" }) if (did(ask(q, "")) != "cancel") bad.Add(q + ": " + did(ask(q, "")));
                if (did(ask("stop the weekly drive check", "")) == "cancel") bad.Add("a setting taken for a cancel"); done("3 things left behind, 4 ways to say stop", bad);
            });
        }
    }
}
