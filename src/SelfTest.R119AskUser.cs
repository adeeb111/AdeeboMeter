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
            T("r119 ask: the network isn't called fine before it is measured", () =>
            {
                var bad = new List<string>(); var s = new Snap(); s.Cpu = 100; s.Mem = 50; s.GwMs = s.Ping = s.LossPct = s.Jitter = double.NaN; s.CpuSteady = 100;
                var r = AdeeboMeter.Ask.Answer("slow", s, double.NaN, double.NaN, 0);
                if (r.Sub.Contains("network is fine") || r.Title.Contains("not the internet")) bad.Add(r.Title + " / " + r.Sub);
                var quiet = new Snap(); quiet.Cpu = 5; quiet.Mem = 40; quiet.GwMs = quiet.Ping = quiet.LossPct = quiet.Jitter = double.NaN;
                var r2 = AdeeboMeter.Ask.Answer("slow", quiet, double.NaN, double.NaN, 0); if (r2.Facts.Any(f => f.Lv == 3) && AskWindow.VoiceKey("slow", r2, 0, false) == "all.good") bad.Add("\"everything is fine\" over " + r2.Facts.Count(f => f.Lv == 3) + " facts not measured");
                done("a busy PC with no network reading: \"" + r.Title + "\"", bad);
            });
        }
    }
}
