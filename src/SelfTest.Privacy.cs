// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1 Jan 2027, the Privacy page: what each app does online (AppNet), trackers and the DNS test (Trackers), the page's lines, Ask
    static partial class SelfTest
    {
        static partial void PrivacyTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<string, List<string>> done = (ok, bad) => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(8))); sb.AppendLine("      " + ok); };
            Func<string, string, Conn> c = (app, ip) => new Conn { Proc = app, Pid = 4, State = "ESTABLISHED", RemoteIp = ip, RemotePort = 443, Key = app + ip };
            Func<string, int, List<Conn>> many = (app, n) => Enumerable.Range(1, n).Select(i => c(app, "93.184." + (i / 200 + 1) + "." + (i % 200 + 1))).ToList();
            T("privacy: each app's days online - first and last seen, unseen, new, quiet, sudden, kept and read back", () =>
            {
                var bad = new List<string>(); AppNet.TestReset(true);
                try
                {
                    var t0 = new DateTime(2026, 11, 1, 10, 0, 0); AppNet.Note(many("chat", 4), null, "chat", t0); if (AppNet.Events(t0.AddDays(-1)).Count > 0) bad.Add("the first look called something new"); if (!AppNet.Learning(t0.AddDays(1)) || AppNet.Learning(t0.AddDays(4))) bad.Add("learning isn't 3 days");
                    for (int i = 1; i <= 6; i++) AppNet.Note(many("chat", 4), null, "chat", t0.AddDays(i));
                    AppNet.Note(new List<Conn> { c("lan", "192.168.1.9"), c("pid 77", "8.8.8.8") }, null, "", t0.AddDays(6)); if (AppNet.Apps().Count != 1) bad.Add("a home address or a nameless process was kept");
                    AppNet.Note(many("fresh", 2), null, "", t0.AddDays(6)); var day = t0.AddDays(7); AppNet.Note(many("chat", 40), null, "", day); AppNet.Note(many("chat", 41), null, "", day.AddMinutes(5)); AppNet.Note(many("chat", 4), null, "", day.AddMinutes(10)); for (int i = 8; i < 30; i++) AppNet.Note(new List<Conn>(), null, "", t0.AddDays(i)); AppNet.Note(many("fresh", 2), null, "", t0.AddDays(30));
                    string got = string.Join(",", AppNet.Events(t0).OrderBy(e => e.T).Select(e => e.Kind + ":" + e.App + (e.Arg == "" ? "" : "=" + e.Arg))); if (got != "new:fresh,burst:chat=40/4,back:chat,quiet:fresh=24") bad.Add("noticed: " + got);
                    var a = AppNet.Apps().First(z => z.Name == "chat"); var d = a.On(AppNet.DayOf(day)); if (d == null || d.On != 3 || d.Back != 3 || d.Peak != 41 || d.From != 600 || d.To != 610) bad.Add("the day's figures"); if (a.First != t0 || a.Last != day.AddMinutes(10)) bad.Add("first or last seen");
                    var rows = AppNet.Rows().Select(r => r.ToArray()).ToList(); int n = rows.Count; if (rows.Any(r => r.Any(v => v.IndexOf("93.184.", StringComparison.Ordinal) >= 0))) bad.Add("an address is in the file"); AppNet.Use(rows); string again = string.Join("\n", AppNet.Rows().Select(r => string.Join("|", r))); if (again != string.Join("\n", rows.Select(r => string.Join("|", r)))) bad.Add("read back differently");
                    AppNet.Use(new List<string[]> { new[] { "a" }, new[] { "a", "x", "zz", "", "", "", "1,2;;,", "x", "US", "" }, new[] { "e", "1" }, new[] { "#", "-5" } }); if (AppNet.Apps().Count != 1) bad.Add("a damaged file");
                    for (int i = 0; i < 300; i++) AppNet.Note(many("app" + i, 1), null, "", t0.AddDays(40).AddMinutes(i)); if (AppNet.Apps().Count > AppNet.AppCap) bad.Add("no cap on apps: " + AppNet.Apps().Count); AppNet.Note(many("big", 900), null, "", t0.AddDays(41)); if (AppNet.Apps().First(z => z.Name == "big").Dest.Count > AppNet.DestCap) bad.Add("no cap on addresses");
                }
                finally { AppNet.TestReset(false); }
                done("new, sudden (40 against 4), unseen and quiet for 24 days each said once; no address in the file; 250 apps and 300 addresses at most", bad);
            });
            T("privacy: a new country is said for a settled app only, a tracker once", () =>
            {
                var bad = new List<string>(); AppNet.TestReset(true);
                try
                {
                    var t0 = new DateTime(2026, 11, 1, 10, 0, 0); AppNet.Note(many("player", 2).Concat(many("chrome", 2)).ToList(), new Dictionary<string, string> { { "93.184.1.2", "x.doubleclick.net" } }, "", t0);
                    AppNet.Country("player", "US", t0); AppNet.Country("player", "SE", t0.AddDays(1)); AppNet.Country("player", "DE", t0.AddDays(5)); AppNet.Country("player", "DE", t0.AddDays(6)); AppNet.Country("chrome", "US", t0); AppNet.Country("chrome", "JP", t0.AddDays(9));
                    AppNet.Note(many("player", 2), new Dictionary<string, string> { { "93.184.1.2", "x.doubleclick.net" } }, "", t0.AddDays(7));
                    string got = string.Join(",", AppNet.Events(t0.AddDays(-1)).OrderBy(e => e.T).Select(e => e.Kind + ":" + e.Arg)); if (got != "tracker:doubleclick.net,tracker:doubleclick.net,country:DE") bad.Add(got);   /* two apps at the same address: one each */
                    var rec = FullView.PvRecord(new List<AppNet.App>(), DateTime.MinValue, false, t0); if (rec.Count(z => z.Item3 == "unknown") < 5) bad.Add("nothing seen isn't called unknown"); rec = FullView.PvRecord(AppNet.Apps().Where(a => a.Name == "player").ToList(), t0, true, t0); if (rec[0].Item3 != "seen" || rec[3].Item3 != "likely" || rec[4].Item2.IndexOf("doubleclick.net", StringComparison.Ordinal) < 0) bad.Add("how sure each line is");
                }
                finally { AppNet.TestReset(false); }
                done("Germany after 5 days, not Sweden on day 1 and never for a browser", bad);
            });
            T("privacy: known for longer isn't new, a holiday isn't quiet, countries turned on later and shared addresses say nothing", () =>
            {
                var bad = new List<string>(); AppNet.TestReset(true); var t0 = new DateTime(2026, 11, 1, 10, 0, 0); Func<string> got = () => string.Join(",", AppNet.Events(t0.AddDays(-1)).OrderBy(e => e.T).Select(e => e.Kind + ":" + e.App));
                try
                {
                    AppNet.SinceForTest = a => a == "old" ? t0.AddDays(-90) : a == "late" ? t0.AddDays(5) : DateTime.MinValue;
                    AppNet.Note(many("chat", 2), null, "", t0); AppNet.Note(many("old", 2).Concat(many("late", 2)).Concat(many("fresh", 2)).ToList(), null, "", t0.AddDays(10));
                    if (got() != "new:fresh") bad.Add("new: " + got()); if (AppNet.Apps().First(a => a.Name == "old").First != t0.AddDays(-90)) bad.Add("first seen isn't History's");
                    AppNet.Note(many("old", 2), null, "", t0.AddDays(40)); if (got() != "new:fresh") bad.Add("30 days nobody watched: " + got());
                    AppNet.CcSinceForTest(t0.AddDays(40)); AppNet.Country("old", "US", t0.AddDays(40)); AppNet.Country("old", "SE", t0.AddDays(41)); if (got() != "new:fresh") bad.Add("countries just turned on: " + got()); AppNet.Country("old", "DE", t0.AddDays(44)); if (got() != "new:fresh,country:old") bad.Add("a real new country: " + got());
                    AppNet.Note(new List<Conn> { c("drive", "93.184.9.9") }, new Dictionary<string, string> { { "93.184.9.9", "www.example.com x.doubleclick.net" } }, "", t0.AddDays(44).AddHours(1)); if (got().Contains("tracker")) bad.Add("an address a plain site shares"); AppNet.Note(new List<Conn> { c("drive", "93.184.9.8") }, new Dictionary<string, string> { { "93.184.9.8", "a.doubleclick.net x.doubleclick.net" } }, "", t0.AddDays(44).AddHours(2)); if (!got().Contains("tracker:drive")) bad.Add("two tracker names on one address");
                    var map = new Dictionary<string, string>(); var sh = new Dictionary<string, string>(); Monitor.Put(map, sh, "1.1.1.1", "a.com"); Monitor.Put(map, sh, "1.1.1.1", "a.com"); if (sh.Count != 0) bad.Add("one name twice"); Monitor.Put(map, sh, "1.1.1.1", "b.com"); Monitor.Put(map, sh, "1.1.1.1", "a.com"); if (map["1.1.1.1"] != "a.com" || sh["1.1.1.1"] != "a.com b.com") bad.Add("shared names");
                    var web = new AppNet.App { Name = "msedgewebview2" }; web.Days.Add(new AppNet.Day { D = 1, On = 50, Back = 50 }); if (!double.IsNaN(AppNet.Unseen(new[] { web }))) bad.Add("a built-in browser called unseen");
                    string rows = string.Join("\n", AppNet.Rows().Select(r => string.Join("|", r))); AppNet.Use(AppNet.Rows().Select(r => r.ToArray()).ToList()); if (string.Join("\n", AppNet.Rows().Select(r => string.Join("|", r))) != rows) bad.Add("read back differently");
                }
                finally { AppNet.SinceForTest = null; AppNet.Told.Clear(); AppNet.TestReset(false); }
                done("one new app of three, no false return, one real country, one tracker", bad);
            });
            T("privacy: is this site a tracker - names read out of an address, your word first, the list's shape", () =>
            {
                var bad = new List<string>(); Trackers.TestReset(); bool was = Cfg.TrackList; Cfg.TrackList = false;
                try
                {
                    foreach (var p in new[] { "https://WWW.Example.com:443/a?b=c|www.example.com", "me@example.com|example.com", "8.8.8.8|", "localhost|", "a b.com|", "..|", "|", "example.com.|example.com" }) { var q = p.Split('|'); if (Trackers.Host(q[0]) != q[1]) bad.Add(q[0] + " read as " + Trackers.Host(q[0])); }
                    var a = Trackers.Check("https://stats.g.doubleclick.net/x"); if (a.Is != 1 || a.Rule != "doubleclick.net" || a.From != "built" || a.Owner != "Google") bad.Add("doubleclick"); if (Trackers.Check("notdoubleclick.net").Is != 0) bad.Add("a name that only ends the same"); if (Trackers.Check("nonsense").Is != -1) bad.Add("nonsense");
                    Trackers.Set("g.doubleclick.net", false); if (Trackers.Check("stats.g.doubleclick.net").Is != 2 || Trackers.Known(new[] { "stats.g.doubleclick.net" }).Count != 0) bad.Add("your exception"); Trackers.Set("my.example", true); if (Trackers.Check("my.example").Is != 1) bad.Add("your own mark"); Trackers.Set("my.example", null); if (Trackers.Check("my.example").Is != 0) bad.Add("your mark removed");
                    if (Trackers.Parse(new[] { "<html>", "<body>sign in</body>" }) != null) bad.Add("a sign-in page taken as the list"); var l = Trackers.Parse(new[] { "# a comment", "" }.Concat(Enumerable.Range(0, 12000).Select(i => "t" + i + ".example.com\r"))); if (l == null || l.Count != 12000) bad.Add("a good list refused");
                    if (Trackers.Built.Any(z => Trackers.Host(z[0]) != z[0] || z.Length != 3 || z[2] != "ads" && z[2] != "analytics") || Trackers.Built.GroupBy(z => z[0]).Any(z => z.Count() > 1)) bad.Add("the built-in list");
                }
                finally { Cfg.TrackList = was; Trackers.TestReset(); }
                done("8 ways to type a site, a parent name, your exceptions, a wrong page refused", bad);
            });
            T("privacy: what the DNS blocks - blocked, not blocked and couldn't tell stay apart", () =>
            {
                var bad = new List<string>(); foreach (var p in new[] { "0|0.0.0.0|1", "0|127.0.0.1|1", "0|192.168.1.2|1", "0|142.250.1.1|0", "0|0.0.0.0,142.250.1.1|0", "3||1", "0||-1", "2||-1", "5||-1" }) { var q = p.Split('|'); int got = Trackers.Judge(int.Parse(q[0]), q[1].Split(',').Where(z => z != "")); if (got != int.Parse(q[2])) bad.Add(p + " judged " + got); }
                foreach (var p in new[] { "1,4,0,0|blocks", "1,2,2,0|some", "1,0,4,0|open", "1,0,1,3|unknown", "1,0,0,4|unknown", "0,0,3,0|unknown", "0,1,2,0|blocks" }) { var q = p.Split('|'); var n = q[0].Split(',').Select(int.Parse).ToArray(); var k = new Trackers.Cat { Sure = n[0] == 1, Blocked = n[1], Open = n[2], None = n[3] }; if (k.Say != q[1]) bad.Add(q[0] + " said " + k.Say); }
                if (Trackers.Cats().Any(z => z.Names.Any(v => Trackers.Host(v) != v))) bad.Add("a test name"); done("9 answers, 7 verdicts; an unknown test name is never \"doesn't block\"", bad);
            });
            T("privacy: the timeline is in order, newest first, and only the last day", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 20, 15, 0, 0); var s = new List<SecWatch.Sess> { new SecWatch.Sess { Sense = "microphone", App = "Chat", Start = now.AddHours(-2), Stop = now.AddHours(-1) }, new SecWatch.Sess { Sense = "webcam", App = "Chat", Start = now.AddMinutes(-5) } };
                var l = FullView.PvLines(s, new List<AppNet.App>(), new List<AppNet.Ev> { new AppNet.Ev { T = now.AddDays(-3), Kind = "new", App = "old" }, new AppNet.Ev { T = now.AddHours(-3), Kind = "burst", App = "x", Arg = "40/4" } }, new List<string[]> { new[] { now.AddHours(-4).ToString("s"), "", "Chat", "app" } }, now);
                if (string.Join(",", l.Select(z => z.Icon)) != "camera,mic,pulse,laptop") bad.Add(string.Join(",", l.Select(z => z.Icon))); if (l.Count > 1 && l[1].Text.IndexOf("·", StringComparison.Ordinal) < 0) bad.Add("how long the microphone was used isn't said: " + l[1].Text);
                var five = FullView.PvLines(new List<SecWatch.Sess>(), new List<AppNet.App>(), Enumerable.Range(1, 5).Select(i => new AppNet.Ev { T = now.AddHours(-i), Kind = "new", App = "a" + i }).ToList(), new List<string[]>(), now); if (five.Count != 1 || five[0].T != now.AddHours(-1)) bad.Add("five new apps are " + five.Count + " lines");
                done("camera on, microphone with its minutes, a sudden rise, the app opened; five new apps are one line", bad);
            });
            T("privacy: what was noticed goes into History once, and the answer without a window holds the page's facts", () =>
            {
                var bad = new List<string>(); AppNet.TestReset(true); AppNet.Told.Clear();
                try
                {
                    var t0 = new DateTime(2026, 11, 1, 10, 0, 0); for (int i = 0; i <= 6; i++) AppNet.Note(many("chat", 4), null, "chat", t0.AddDays(i)); AppNet.Note(many("fresh", 2), null, "", t0.AddDays(6));
                    AppNet.Note(many("chat", 40), null, "chat", t0.AddDays(7)); AppNet.Note(many("chat", 41), null, "chat", t0.AddDays(7).AddMinutes(5)); AppNet.Country("chat", "US", t0); AppNet.Tell();
                    if (AppNet.Told.Count(z => z.IndexOf("connections at once", StringComparison.Ordinal) > 0) != 1) bad.Add("a sudden rise is in History " + AppNet.Told.Count + " times"); if (AppNet.Told.Any(z => z.IndexOf("first time", StringComparison.Ordinal) > 0)) bad.Add("a new app is written twice: History has it already");
                    var d = Json.Parse(Json.Write(PrivacyNow.Read(t0.AddDays(8), "x.doubleclick.net"))) as Dictionary<string, object>; foreach (var f in new[] { "camera_now", "microphone_now", "last_24_hours", "unusual_7_days", "apps_online", "dns_filter", "site", "note" }) if (d == null || !d.ContainsKey(f)) bad.Add("no " + f);
                    if (d != null && ((List<object>)d["apps_online"]).Count != 2) bad.Add("apps online"); var st = d == null ? null : d["site"] as Dictionary<string, object>; if (st == null || (string)st["tracker"] != "yes") bad.Add("the site"); if (PrivacyNow.Lines(t0.AddDays(8)).Count(l => l.Value == -1) != 3) bad.Add("the Terminal's three parts");
                }
                finally { AppNet.Told.Clear(); AppNet.TestReset(false); }
                done("one History line for a rise seen twice; camera, microphone, activity, apps, DNS and a site in one answer", bad);
            });
            T("check a destination, step by step: opens on the failure, later steps aren't reached, every step says what was sent", () =>
            {
                var bad = new List<string>(); Func<int[], string[], DestResult> mk = (lv, val) => { var r = new DestResult { Target = "example.com:443", Input = "example.com", Port = 443, Done = true, Level = 0, Verdict = "x", DnsMs = 20 }; lv.CopyTo(r.Lv, 0); val.CopyTo(r.Val, 0); r.AddCard("DNS", new List<string[]> { new[] { "Server", "1.1.1.1" }, new[] { "IPv4", "93.184.1.1" } }); return r; };
                var shut = mk(new[] { 0, 0, 3, 2, 3, 3, 3, 3 }, new[] { "20 ms", "Wi-Fi", "no reply", "timeout", "skipped", "skipped", "skipped", "skipped" });
                if (FullView.StepFirst(shut) != 3) bad.Add("opens on step " + FullView.StepFirst(shut)); for (int i = 0; i < 8; i++) { var s = FullView.StepOf(shut, i); if (s.Reached != (i < 4)) bad.Add("step " + i + " reached " + s.Reached); if (s.Reached && (s.SentText == "" || s.Now == "")) bad.Add("step " + i + " says nothing"); if (!s.Reached && (s.Note.IndexOf("TCP", StringComparison.Ordinal) < 0 || s.Known.Count != 5)) bad.Add("step " + i + ": " + s.Note + " known " + s.Known.Count); }
                if (FullView.StepOf(shut, 3).SentText.IndexOf("93.184.1.1", StringComparison.Ordinal) < 0) bad.Add("the address it went to");
                var noname = mk(new[] { 2, 3, 3, 3, 3, 3, 3, 3 }, new[] { "no such name", "skipped", "skipped", "skipped", "skipped", "skipped", "skipped", "skipped" }); if (FullView.StepFirst(noname) != 0 || Enumerable.Range(1, 7).Any(i => FullView.StepOf(noname, i).Reached)) bad.Add("no such name");
                var cert = mk(new[] { 0, 0, 0, 0, 2, 3, 0, 0 }, new[] { "20 ms", "Wi-Fi", "9 ms", "9 ms", "untrusted", "skipped", "1500", "9 hops" }); if (FullView.StepFirst(cert) != 4 || FullView.StepOf(cert, 5).Reached || !FullView.StepOf(cert, 6).Reached || !FullView.StepOf(cert, 7).Reached) bad.Add("a bad certificate stops only the web question");
                var fine = mk(new[] { 0, 0, 3, 0, 3, 0, 3, 0 }, new[] { "IP given", "VPN", "no reply", "9 ms", "not TLS", "200", "ICMP blocked", "9 hops" }); if (FullView.StepFirst(fine) != 0 || Enumerable.Range(0, 8).Any(i => !FullView.StepOf(fine, i).Reached) || FullView.StepOf(fine, 6).Sent || FullView.StepOf(fine, 4).Sent || FullView.StepOf(fine, 0).Sent) bad.Add("a step that wasn't run says it sent something"); fine.Lv[5] = 1; if (FullView.StepFirst(fine) != 5) bad.Add("the odd one comes first when nothing failed");
                string s0; PageKeep.Testing = true; try { using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) s0 = v.StepCheck(); } finally { PageKeep.Testing = false; } if (s0 != "") bad.Add(s0);
                done("a shut port, no such name, a bad certificate and a plain address; Back, Next, Play, Pause and the circles pressed, wide and narrow", bad);
            });
            T("all checks by hand: runs without waiting, uses none of the day's minutes, and stops", () =>
            {
                var bad = new List<string>(); SoftRun.Wire(M); Func<double, bool> over = s => { var t = DateTime.UtcNow; while (SoftRun.Hand && (DateTime.UtcNow - t).TotalSeconds < s) System.Threading.Thread.Sleep(50); return !SoftRun.Hand; };
                if (!ToolMemory.Ready) ToolMemory.Warm(); var w0 = DateTime.UtcNow; while (!ToolMemory.Ready && (DateTime.UtcNow - w0).TotalSeconds < 10) System.Threading.Thread.Sleep(50);
                if (!SoftRun.GoAll(new List<string> { "battery", "gateway" })) bad.Add("didn't start"); else { if (SoftRun.GoAll(new List<string> { "battery" })) bad.Add("two at once"); if (!over(90)) bad.Add("no end"); else if (SoftRun.HandAt != 2 || SoftRun.Running) bad.Add("ended at " + SoftRun.HandAt + " of 2"); }
                if (SoftRun.GoAll(SoftRun.Ids().ToList())) { SoftRun.StopAll(); if (!over(40)) bad.Add("Stop didn't stop it"); else if (SoftRun.HandAt > 2) bad.Add("went on to " + SoftRun.HandAt + " after Stop"); }
                done("2 of 2, then all of them stopped at once", bad);
            });
            T("privacy: Ask knows the five questions, and leaves the others alone", () =>
            {
                var bad = new List<string>(); foreach (var p in new[] { "which applications recently started communicating online|began", "did anything unusual happen overnight|unusual", "does my dns filter tracking domains|dns", "what changed compared with last week|week", "is doubleclick.net a tracker|site", "which applications used my microphone today|", "my internet is slow|", "what happened yesterday|", "how do i block ads with dns|", "is example.com down|", "why does my pc make a weird noise|", "which apps start with windows|", "is my ping different from last week|" }) { var q = p.Split('|'); string got = AskDo.PvKind(q[0]); if (got != q[1]) bad.Add("\"" + q[0] + "\" -> " + got); }
                done("5 taken, 8 left", bad);
            });
        }
    }
}
