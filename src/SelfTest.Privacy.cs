// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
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
            T("the journey and Run all checks without a window: Terminal, command line and assistants get the page's own steps", () =>
            {
                var bad = new List<string>(); var d = FullView.WalkSample(); d.Done = true; string err; string was = L.Code;
                try
                {
                    L.Use("fr"); var fr = PacketWalk.Of(d); var js = PacketTell.Json(d, "", out err); L.Use("en"); var page = PacketWalk.Of(d); if (fr[0].Title == page[0].Title) bad.Add("the page isn't French");
                    var st = ((List<object>)js["steps"]).Cast<Dictionary<string, object>>().ToList(); if (st.Count != page.Count || st.Where((z, i) => (string)z["title"] != page[i].Title || (string)z["layer"] != PacketWalk.Osi[page[i].On]).Any()) bad.Add("steps differ from the page's, or aren't in English");
                    var one = PacketTell.Json(d, "L2", out err); string raw = AdeeboMeter.Json.Write(one); if (!raw.Contains("\"bits\":{") || !raw.Contains("\"frame\"") || ((List<object>)one["steps"]).Count != page.Count(z => z.On == 2)) bad.Add("a layer in full");
                    if (!(AdeeboMeter.Json.Parse(raw) is Dictionary<string, object>)) bad.Add("not JSON"); if (raw.Length > 400000) bad.Add("a layer is " + raw.Length + " characters");
                    for (int i = 0; i < page.Count; i++) { var l = PacketTell.Lines(d, (i + 1).ToString(), true, out err); if (err != "" || l.Count < 3 || !l[0].Key.Contains(page[i].Title) || page[i].Seen.Any(x => !l.Any(y => y.Key.Contains(x)))) bad.Add("step " + (i + 1) + " in the Terminal"); }
                    if (PacketTell.Json(d, "99", out err) != null || !err.Contains("steps 1 to " + page.Count)) bad.Add("step 99"); if (PacketTell.Json(d, "L9", out err) != null || PacketTell.Json(d, "x", out err) != null) bad.Add("a wrong step");
                    PacketTell.Keep("Example.com", d); if (PacketTell.Kept("example.com ") != d || PacketTell.Kept("other.com") != null) bad.Add("kept for five minutes");
                    var a = new Dictionary<string, object> { { "target", "not a host!!" } }; if (Mcp.Run("packet_journey", a, M).Item1) bad.Add("a wrong target"); a["target"] = "192.168.1.1"; if (Mcp.Run("packet_journey", a, M).Item1) bad.Add("reached the router");
                }
                finally { L.Use(was); PacketTell.Keep("", null); }
                foreach (var t in new[] { "packet_journey", "all_checks" }) if (!Mcp.Tools.Any(z => z[0] == t && z[3] == "2")) bad.Add(t + " isn't offered");
                var part = new ToolMemory.Res { Id = "disk", At = DateTime.Now, Rows = new List<string[]> { new[] { "0", "Drive", "healthy", "", "w" }, new[] { "1", "Temperature", "couldn't be read", "", "u" } } }; if (ToolMemory.Level(part) != 1 || ToolMemory.Line(part) != "Temperature - couldn't be read") bad.Add("a warning without words: " + ToolMemory.Line(part));
                var ac = AllChecks.Read(); var cs = ((List<object>)ac["checks"]).Cast<Dictionary<string, object>>().ToList(); foreach (var z in cs) if ((string)z["check"] == (string)z["id"] || (string)z["says"] == "") bad.Add("no name or answer: " + z["id"]); if (cs.Count < 20) bad.Add("only " + cs.Count + " checks");
                if (AllChecks.Do("stop") == "") bad.Add("stopped nothing"); var keepStart = Cfg.GetAutoStart; try { Cfg.GetAutoStart = () => false; if (!AdeeboMeter.Json.Write(Mcp.Starts()).Contains("\"on\":false")) bad.Add("auto start"); } finally { Cfg.GetAutoStart = keepStart; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("the whole journey: every step for each kind of result, the bits, the radio sums and the certificate", () =>
            {
                var bad = new List<string>(); Func<string, string, PacketWalk.Facts> net = (ip, gw) => new PacketWalk.Facts { Adapter = "Wi-Fi", Wifi = true, Ip = ip, Prefix = ip.Contains(":") ? 64 : 24, Mac = "02:00:00:00:00:01", Gw = gw, GwMac = "02:00:00:00:00:02", Dns = gw, Ssid = "Home", Bssid = "02:00:00:00:00:03", Channel = "44", Sec = "WPA3", Phy = 10, Mhz = 5220, Width = 80, Rssi = -50, TxKbps = 1201000, Rate = 1201, WireBps = 1000000000 };
                Func<PacketWalk.Facts, string, int[], string[], DestResult> mk = (f, to, lv, val) => { var r = new DestResult { Target = "example.com:443", Input = "example.com", Port = 443, Done = true, Level = 0, Verdict = "x", DnsMs = 20, TcpMs = 15, TtfbMs = 30, Net = f, Addr = to, LocalPort = 50000 }; lv.CopyTo(r.Lv, 0); val.CopyTo(r.Val, 0); return r; };
                var ok = new[] { 0, 0, 0, 0, 0, 0, 0, 0 }; var okv = new[] { "20 ms", "Wi-Fi", "9 ms", "15 ms", "TLS 1.3", "200", "1500", "4 hops" }; Func<DestResult, string, bool> has = (r, t) => PacketWalk.Of(r).Any(s => s.Title == L.T(t)); Func<DestResult, string> last = r => PacketWalk.Of(r).Last().Title;
                var fine = FullView.WalkSample(); var steps = PacketWalk.Of(fine); if (string.Join("", steps.Select(s => s.On).Distinct().OrderBy(z => z)) != "123467") bad.Add("layers " + string.Join("", steps.Select(s => s.On).Distinct().OrderBy(z => z)));
                if (!has(fine, "Bits to radio waves") || !has(fine, "Swap the address (NAT)") || !has(fine, "Check the certificate") || !has(fine, "Router knows who asked") || !has(fine, "Open the lock") || last(fine) != L.T("Page to your eyes")) bad.Add("the normal one"); if (steps.Any(s => s.Title == "" || s.Why == "" || s.On < 1 || s.On > 7)) bad.Add("an empty step");
                var wire = net("10.0.0.5", "10.0.0.1"); wire.Wifi = false; var w1 = mk(wire, "93.184.1.1", ok, okv); if (!has(w1, "Plug in the cable") || !has(w1, "Bits to volts") || has(w1, "Through the air")) bad.Add("a cable"); if (!PacketWalk.Of(w1).Any(s => s.Calc.Any(z => z.Contains("PAM-5")))) bad.Add("gigabit copper");
                var near = mk(net("10.0.0.5", "10.0.0.1"), "10.0.0.9", ok, okv); if (!has(near, "Your PC unpacks it") || has(near, "The way back") || has(near, "Swap the address (NAT)") || has(near, "The last router") || PacketWalk.Of(near).Any(s => s.Ch == 5 || s.Ch == 6)) bad.Add("a local one went through the router");
                var vf = net("10.0.0.5", "10.0.0.1"); vf.Vpn = true; if (!has(mk(vf, "93.184.1.1", ok, okv), "The VPN server unpacks it")) bad.Add("a VPN"); var six = mk(net("2001:db8::5", "fe80::1"), "2001:db8:9::1", ok, okv); if (has(six, "Swap the address (NAT)")) bad.Add("NAT on IPv6");
                var noname = mk(net("10.0.0.5", "10.0.0.1"), "", new[] { 2, 3, 3, 3, 3, 3, 3, 3 }, new[] { "no such name", "skipped", "skipped", "skipped", "skipped", "skipped", "skipped", "skipped" }); if (last(noname) != L.T("Ask the DNS server")) bad.Add("no name ends at " + last(noname));
                var shut = mk(net("10.0.0.5", "10.0.0.1"), "93.184.1.1", new[] { 0, 0, 3, 2, 3, 3, 3, 3 }, new[] { "20 ms", "Wi-Fi", "no reply", "refused", "skipped", "skipped", "skipped", "skipped" }); if (last(shut) != L.T("No connection") || PacketWalk.Of(shut).Last().Lv != 2) bad.Add("a shut port ends at " + last(shut));
                var cert = mk(net("10.0.0.5", "10.0.0.1"), "93.184.1.1", new[] { 0, 0, 0, 0, 2, 3, 0, 0 }, new[] { "20 ms", "Wi-Fi", "9 ms", "9 ms", "untrusted", "skipped", "1500", "9 hops" }); cert.Certs = fine.Certs; cert.CertWhy = "it expired"; if (last(cert) != L.T("Check the certificate") || PacketWalk.Of(cert).Last().Lv != 2) bad.Add("a bad certificate ends at " + last(cert)); cert.Certs = null; if (last(cert) != L.T("Say hello (TLS)")) bad.Add("no certificate at all ends at " + last(cert));
                if (!PacketWalk.Near(net("10.0.0.5", ""), "10.0.0.200") || PacketWalk.Near(net("10.0.0.5", ""), "10.0.1.5") || PacketWalk.NetOf("172.16.37.9", 20) != "172.16.32.0/20") bad.Add("the mask");
                // the bits: each header's true length, and values that read back
                Func<string, PacketWalk.Table> bits = n => steps.SelectMany(s => s.Frame).Where(l => l.Name == n).Select(l => PacketBits.Of(l, fine.Net)).First(); Func<PacketWalk.Table, int> sum = t => t.Rows.Sum(r => int.Parse(r[1], CultureInfo.InvariantCulture));
                if (sum(bits("Ethernet")) != 144 || sum(bits("IP")) != 160 || sum(bits("TCP")) != 160 || sum(bits("UDP")) != 64 || sum(bits("ARP")) != 224) bad.Add("header lengths " + sum(bits("Ethernet")) + " " + sum(bits("IP")) + " " + sum(bits("TCP")) + " " + sum(bits("UDP")) + " " + sum(bits("ARP")));
                foreach (var n in new[] { "Ethernet", "Wi-Fi", "IP", "TCP", "UDP", "ARP" }) foreach (var r in bits(n).Rows) if (r[4] != "" && r[4].Replace(" ", "").Length != int.Parse(r[1], CultureInfo.InvariantCulture)) bad.Add(n + " " + r[0] + ": " + r[4]);
                if (!bits("TCP").Rows.Any(r => r[0] == "Destination port" && r[3] == "01 bb" && r[4] == "00000001 10111011")) bad.Add("port 443 in bits");
                // the radio: known rates of the standard, and one that two settings share
                Func<int, int, double, string> mod = (gen, width, mbps) => string.Join("|", PacketBits.Match(gen, width, mbps).Select(m => m.Width + " " + m.Mcs + " " + m.Streams + " " + m.Gi.ToString("0.0", CultureInfo.InvariantCulture)));
                if (mod(6, 80, 1201) != "80 11 2 0.8") bad.Add("1201: " + mod(6, 80, 1201)); if (mod(5, 80, 866.7) != "80 9 2 0.4") bad.Add("866.7: " + mod(5, 80, 866.7)); if (!mod(4, 20, 144.4).StartsWith("20 7 2 0.4", StringComparison.Ordinal)) bad.Add("144.4: " + mod(4, 20, 144.4)); if (!mod(7, 320, 5764.7).StartsWith("320 13 2 0.8|", StringComparison.Ordinal)) bad.Add("5764.7: " + mod(7, 320, 5764.7)); if (mod(6, 80, 1000) != "") bad.Add("a speed no setting gives: " + mod(6, 80, 1000));
                int lo, hi; if (!PacketBits.Edges(5220, 80, out lo, out hi) || lo != 5170 || hi != 5250) bad.Add("channel 44 at 80 MHz: " + lo + "-" + hi); if (PacketBits.Edges(2437, 40, out lo, out hi)) bad.Add("2.4 GHz at 40 MHz can't be known");
                if (string.Join(",", CertView.Dns(new byte[] { 0x30, 9, 0x82, 3, 97, 46, 98, 0x87, 2, 1, 1 })) != "a.b" || CertView.Dns(new byte[] { 0x30, 9, 0x82, 90, 97 }).Count != 0 || CertView.Dns(null).Count != 0) bad.Add("the certificate's names");
                // 1 Jan 2027, the independent tester's cases: own address, mixed IP versions, DNS in a tunnel, a public address, mobile data, kinds of Wi-Fi lock
                Func<Action<DestResult>, List<PacketWalk.Step>> with = ch => { var q = FullView.WalkSample(); ch(q); return PacketWalk.Of(q); }; Func<List<PacketWalk.Step>, string, PacketWalk.Step> at = (l, t) => l.FirstOrDefault(z => z.Title == L.T(t)); Func<PacketWalk.Step, string> all = z => z == null ? "" : string.Join(" ", z.Frame.SelectMany(q => q.Cells.Select(ce => q.Name + "." + ce.Name + "=" + ce.Val))) + " " + string.Join(" ", z.Seen);
                if (with(q => q.Addr = "10.0.0.5").Count != 1) bad.Add("its own address went out"); var v6 = with(q => { q.Addr = "2001:db8::5"; q.Net.Vpn = true; q.Net.Inner = "fd00::2"; q.Net.Dns = "10.99.0.1"; }); if (at(v6, "Swap the address (NAT)") == null || all(at(v6, "Build the packet")).Contains("Type=IPv6") || !all(at(v6, "Ask the DNS server")).Contains("Encrypted")) bad.Add("IPv6 inside a VPN");
                var mix = at(with(q => { q.Addr = "2001:db8::5"; q.Net.Ip = "2001:db8:1::9"; q.Net.Prefix = 64; q.Net.Dns = "192.168.1.1"; }), "Ask the DNS server"); if (mix == null || mix.To != PacketWalk.Router || mix.Frame.Any(z => z.Name == "IP")) bad.Add("a DNS server on the other IP version");
                var pub = with(q => { q.Net.Ip = "198.51.100.7"; q.Net.Gw = "198.51.100.1"; }); if (at(pub, "Swap the address (NAT)") != null || pub.Any(z => z.T != null && z.T.Name.StartsWith("NAT", StringComparison.Ordinal))) bad.Add("NAT for a public address");
                var mob = with(q => { q.Net.Wifi = false; q.Net.Mobile = true; q.Net.Mac = q.Net.GwMac = ""; }); if (at(mob, "Join the mobile network") == null || at(mob, "Plug in the cable") != null || mob.Any(z => z.Frame.Any(y => y.Name == "Ethernet" || y.Name == "ARP") || z.Does.Any(y => y.Contains("MAC"))) || at(mob, "From text to a page") == null) bad.Add("mobile data drawn as a cable");
                foreach (var sc in new[] { "WEP", "Enhanced Open", "WPA2-Enterprise", "" }) { var ks = at(with(q => q.Net.Sec = sc), "Agree on a key"); if ((sc == "") != (ks == null) || ks != null && ks.Why.Contains("know the password")) bad.Add("the key for '" + sc + "'"); }
                var far = at(with(q => { q.Hops = new List<Tuple<string, double, int>> { Tuple.Create("10.0.0.1", 1.0, 0) }; for (int i = 1; i <= 12; i++) q.Hops.Add(Tuple.Create("203.0.113." + i, 5.0 + i, 0)); q.Hops.Add(Tuple.Create(q.Addr, 30.0, 0)); }), "Into your provider"); var more = far == null || far.T == null ? null : far.T.Rows.FirstOrDefault(z => z[0] == "..."); int inT = far == null ? 0 : far.HopB - far.HopA + 1; if (more != null && more[1] != (inT - (far.T.Rows.Count - 1)) + " more") bad.Add("hidden routers: " + more[1] + " of " + inT);
                string w0; PageKeep.Testing = true; try { using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) w0 = v.WalkCheck(); } finally { PageKeep.Testing = false; } if (w0 != "") bad.Add(w0);
                // no step's name is cut in the list, in any language
                string lw = L.Code; try { foreach (var lc in new[] { "en", "fr", "es", "ar", "bn", "zh" }) { L.Use(lc); using (var b = new System.Drawing.Bitmap(8, 8)) using (var g = System.Drawing.Graphics.FromImage(b)) { foreach (var z in new[] { fine, w1, near, noname, shut, cert, mk(vf, "93.184.1.1", ok, okv), six }.SelectMany(r => PacketWalk.Of(r)).Select(z => z.Title).Distinct()) { float px = g.MeasureString(z, Draw.fSmall).Width / Draw.S; if (px > 196) bad.Add(lc + " cut: " + z + " " + px.ToString("0", CultureInfo.InvariantCulture)); } } } } finally { L.Use(lw); }
                done("Wi-Fi, cable, local, VPN, IPv6, no name, a shut port, a refused certificate; 6 headers bit by bit, 5 link speeds; every step drawn wide and narrow, every button pressed", bad);
            });
            T("the same words on other hardware: graphics, adapters, batteries, disks, chargers", () =>
            {
                var bad = new List<string>(); Action<bool, string> ok = (v, n) => { if (!v) bad.Add(n); };
                // built in or a card, by what makers call them
                foreach (var n in new[] { "AMD Radeon(TM) Graphics", "AMD Radeon Graphics", "AMD Radeon(TM) Vega 8 Graphics", "AMD Radeon(TM) RX Vega 11 Graphics", "AMD Radeon R5 Graphics", "AMD Radeon 780M Graphics", "AMD Radeon(TM) 890M", "AMD Radeon(TM) 8060S Graphics" }) { ok(HwSpecs.BuiltIn(n, 0x1002, 512), n + " is built in"); ok(HwSpecs.BuiltIn(n, 0x1002, 8192), n + " with 8 GB set aside is built in"); }
                foreach (var n in new[] { "AMD Radeon RX 7800 XT", "AMD Radeon RX Vega", "AMD Radeon RX 6600", "AMD Radeon RX 7700S", "AMD Radeon RX 6800M", "AMD Radeon Pro W6600" }) ok(!HwSpecs.BuiltIn(n, 0x1002, 8192), n + " is a card");
                ok(HwSpecs.BuiltIn("Intel(R) Iris(R) Xe Graphics", 0x8086, 128) && HwSpecs.BuiltIn("Intel(R) Arc(TM) Graphics", 0x8086, 128) && !HwSpecs.BuiltIn("Intel(R) Arc(TM) A380 Graphics", 0x8086, 6000) && !HwSpecs.BuiltIn("Intel(R) Arc(TM) B580 Graphics", 0x8086, 12000), "Intel"); ok(HwSpecs.BuiltIn("Qualcomm(R) Adreno(TM) X1-85 GPU", 0x5143, 0) && !HwSpecs.BuiltIn("NVIDIA GeForce RTX 4060", 0x10DE, 8000) && !HwSpecs.BuiltIn("NVIDIA GeForce MX150", 0x10DE, 2000), "Qualcomm and NVIDIA");
                // only a cable is judged as one
                ok(HwSpecs.KindOf(NetworkInterfaceType.Ethernet, "Intel(R) Ethernet", false) == "Cable" && HwSpecs.KindOf(NetworkInterfaceType.Ethernet, "Bluetooth Device (Personal Area Network)", false) == "Bluetooth" && HwSpecs.KindOf(NetworkInterfaceType.Wwanpp, "Mobile Broadband", false) == "Mobile data" && HwSpecs.KindOf(NetworkInterfaceType.Ethernet, "WireGuard", true) == "VPN" && HwSpecs.KindOf(NetworkInterfaceType.Wireless80211, "x", false) == "Wi-Fi", "the kind of adapter");
                var bt = new HwSpecs.Specs { Nic = "Bluetooth Device", NicKind = "Bluetooth", NicMbps = 3 }; ok(HwTools.NetLinkIssue(M, bt) == null || !HwTools.NetLinkIssue(M, bt)[2].Contains("cable"), "a Bluetooth link called a cable");
                // two batteries: the worn one, never one's size against the other's
                Func<string[], double[], Dictionary<string, double>> dic = (n, v) => { var d = new Dictionary<string, double>(); for (int i = 0; i < n.Length; i++) d[n[i]] = v[i]; return d; }; double de, fu; int cy; var two = new[] { "A", "B" };
                HwSpecs.WorstBattery(dic(two, new[] { 24000.0, 72000 }), dic(new[] { "B", "A" }, new[] { 36000.0, 23000 }), dic(two, new[] { 10.0, 400 }), out de, out fu, out cy); ok(de == 72000 && fu == 36000 && cy == 400, "two batteries " + de + " " + fu + " " + cy);
                HwSpecs.WorstBattery(dic(two, new[] { 24000.0, 72000 }), dic(new[] { "C" }, new[] { 23000.0 }), dic(two, new[] { 1.0, 2 }), out de, out fu, out cy); ok(double.IsNaN(de) && cy == -1, "batteries that don't match up"); HwSpecs.WorstBattery(dic(new[] { "A" }, new[] { 50000.0 }), dic(new[] { "A" }, new[] { 45000.0 }), dic(new[] { "A" }, new[] { 7.0 }), out de, out fu, out cy); ok(de == 50000 && fu == 45000 && cy == 7, "one battery");
                // the Windows disk: never just the first of several
                var sp = new HwSpecs.Specs(); sp.Disks.Add(new HwSpecs.Disk { Name = "data", Media = "HDD", DeviceId = "0" }); ok(HwSpecs.SystemDisk(sp) != null, "the only disk"); sp.Disks.Add(new HwSpecs.Disk { Name = "ssd", Media = "SSD", DeviceId = "1" }); ok(HwSpecs.SystemDisk(sp) == null, "a data disk taken for the Windows disk");
                // errors from a stick that was pulled out aren't this PC's disk dying
                var here = new List<HwSpecs.Disk> { new HwSpecs.Disk { Name = "in", Bus = "NVMe", DeviceId = "0", Letters = "C:", System = true }, new HwSpecs.Disk { Name = "stick", Bus = "USB", DeviceId = "1", Letters = "E:" } };
                Func<string, string, string, string> ev = (pv, n, v) => "<Event><System><Provider Name='" + pv + "'/></System><EventData><Data" + (n == "" ? "" : " Name='" + n + "'") + ">" + v + "</Data></EventData></Event>";
                ok(!HwErrors.Elsewhere(ev("disk", "", "\\Device\\Harddisk0\\DR0"), here) && HwErrors.Elsewhere(ev("disk", "", "\\Device\\Harddisk1\\DR3"), here) && !HwErrors.Elsewhere(ev("disk", "", "\\Device\\Harddisk4\\DR9"), here) && HwErrors.NotHere(ev("disk", "", "\\Device\\Harddisk4\\DR9"), here) && !HwErrors.NotHere(ev("disk", "", "\\Device\\Harddisk1\\DR3"), here), "disk errors by disk"); var lr = HwTools.LooseRows(new List<Tuple<string, string, int>> { Tuple.Create("diskout", "errors from a removable disk", 1), Tuple.Create("diskgone", "errors from a disk that isn't connected now", 2), Tuple.Create("disk", "disk errors", 4) }); ok(lr.Count == 2 && lr[0][0] == "3" && lr[0][2] == "1 error from a removable disk" && lr[1][0] == "1", "a removable disk's own row"); foreach (var usb in new[] { "USB Input Device", "USB Composite Device", "Logitech USB Receiver", "Concentrateur USB racine (USB 3.0)", "Concentrador raíz USB", "USB 根集线器" }) ok(PcKnows.InputLike(usb), "a wake by " + usb); ok(!PcKnows.InputLike("Intel(R) Ethernet Connection"), "a network card taken for a mouse"); ok(HwErrors.Elsewhere(ev("Ntfs", "DriveName", "E:"), here) && !HwErrors.Elsewhere(ev("Ntfs", "DriveName", "C:"), here) && !HwErrors.Elsewhere(ev("Ntfs", "", "x"), here) && !HwErrors.Elsewhere(ev("stornvme", "", "\\Device\\Harddisk1\\DR3"), here) && !HwErrors.Elsewhere(ev("disk", "", "\\Device\\Harddisk1\\DR3"), null), "not sure counts as this PC's");
                var ce = HwErrors.Classify(new List<Tuple<DateTime, int, int, string, string>> { Tuple.Create(DateTime.Now.AddHours(-1), 11, 2, "disk (removable)", ""), Tuple.Create(DateTime.Now.AddHours(-2), 11, 2, "disk", "") }, false, ""); ok(ce.DiskErrors == 1 && ce.DiskOther == 1, "counted " + ce.DiskErrors + " and " + ce.DiskOther);
                // a charge limit isn't a weak charger, and a battery that can't be read isn't a good one
                var now = DateTime.Now; var lim = PcKnows.ChargerRows(true, 80, new List<double> { 5, 6, 5, 5 }, null, now); ok(lim[0][0] == "3" && !lim.Any(r => r[0] == "1") && !lim[0][2].Contains("keeps up"), "a charge limit: " + lim[0][0] + " " + lim[0][2]); ok(PcKnows.ChargerRows(true, 60, new List<double> { 5, 6, 5, 5 }, null, now)[0][0] == "1", "a charger that loses at 60%");
                // held back: Home's rule, the same in Ask and Hardware
                Func<double, double, double, double> held = (busy, perf, limit) => new HwLive.Live { Busy = busy, PerfPct = perf, Limit = limit }.HeldTo(); ok(held(90, Limits.PerfLow - 5, 100) == Limits.PerfLow - 5 && double.IsNaN(held(10, 30, 100)) && double.IsNaN(held(90, 100, 100)) && double.IsNaN(held(90, double.NaN, double.NaN)), "held back");
                done("14 graphics chips, 6 cards, 5 kinds of adapter, two batteries, two disks, a pulled-out stick, a charge limit, a slowed processor", bad);
            });
            T("the same answer on Home, in Ask and for agents", () =>
            {
                var bad = new List<string>(); var s = new Snap { Down = 42.5, Up = 3.25, LossPct = 10, LossSteady = 0, Ping = 300, PingSteady = 24, GwMs = 90, GwSteady = 3, Cpu = 100, CpuSteady = 12 };
                Action<string, double> num = (k, want) => { double v = AskDo.Num1(s, k); if (Math.Abs(v - want) > 0.001) bad.Add(k + " " + v + ", not " + want); }; num("down", 42.5); num("up", 3.25); num("loss", 0); num("internet", 24); num("router", 3); num("cpu", 12);
                s.LossSteady = s.PingSteady = double.NaN; num("loss", 10); num("internet", 300); if (AskDo.Mbps(425) != "425 Mb/s") bad.Add("Ask: " + AskDo.Mbps(425));
                var st = Mcp.LowDrives(M); var room = M.Room; if (room != null) { int lv = Situation.RoomLv(room.WinFree, room.WinSize); if (st.OfType<string>().Any(z => z.StartsWith(room.Win, StringComparison.OrdinalIgnoreCase)) != (lv == 1 || lv == 2)) bad.Add("the Windows drive: agents and Home disagree"); }
                var was = Cfg.PausedUntil; try { Cfg.PausedUntil = DateTime.Now.AddHours(1); foreach (var tool in new[] { "security_events", "privacy_log" }) { var r = Memory2.Answer(tool, new Dictionary<string, object>(), M); if (!r.Item1 || !System.Text.RegularExpressions.Regex.IsMatch(r.Item2, "\"watching\": ?false") || Cfg.SecWatch && Cfg.History && !r.Item2.Contains("paused")) bad.Add(tool + " while paused"); } } finally { Cfg.PausedUntil = was; }
                done("speed, loss, ping, processor, drive room, recording paused", bad);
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
