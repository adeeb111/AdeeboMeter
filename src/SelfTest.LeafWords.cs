// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // The verdict hunt, words: what Watch, Ask and the texts say. Each test has the wrong answer that was found and the real
    // fault beside it, which must still be reported. Made-up numbers only.
    static partial class SelfTest
    {
        static WatchKit.Sample LwPath(DateTime t) { return new WatchKit.Sample { T = t, Router = 3, Net = 20, Far = 40, Down = 8, Cpu = 10, Signal = -1 }; }
        static void LwSay(List<string> bad) { if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad)); }
        // a path looked at every 5 s; each char one look: '.' fine, 'n' a lost internet ping, '=' the same lost ping looked at again, 's' slow internet, 'f' the far end silent
        static List<WatchKit.Dip> LwRun(string looks)
        {
            var mk = new WatchKit.DipMaker(); var l = new List<WatchKit.Dip>(); var t = new DateTime(2026, 12, 1, 20, 0, 0); long id = 1;
            foreach (char c in looks)
            {
                var s = LwPath(t); t = t.AddSeconds(5); if (c != '=') id++; s.NetId = s.RouterId = id;
                if (c == 'n' || c == '=') { s.Net = double.NaN; s.NetLost = true; } if (c == 's') s.Net = 600; if (c == 'f') { s.Far = double.NaN; s.FarLost = true; }
                var d = mk.Add(s, WatchKit.Judge(s, 40, 20), 5, "the stream's server"); if (d != null) l.Add(d);
            }
            var e = mk.Close("the stream's server"); if (e != null) l.Add(e); return l;
        }
        static partial void LeafWordsTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("leaf words: a router that misses a ping while the internet answers is not a fault", () =>
            {
                var bad = new List<string>(); var t = DateTime.Now; Func<Action<WatchKit.Sample>, double, string> j = (set, un) => { var s = LwPath(t); set(s); return WatchKit.Judge(s, 40, un) ?? "fine"; };
                Action<string, string, string> want = (what, got, w) => { if (got != w) bad.Add(what + ": " + got + ", wanted " + w); };
                want("router silent, internet 20 ms", j(s => { s.Router = double.NaN; s.RouterLost = true; }, 20), "fine");
                want("router 200 ms, internet 20 ms", j(s => s.Router = 200, 20), "fine");
                want("router and internet silent", j(s => { s.Router = s.Net = s.Far = double.NaN; s.RouterLost = s.NetLost = s.FarLost = true; }, 20), "home");
                want("router silent, the internet slow", j(s => { s.Router = double.NaN; s.RouterLost = true; s.Net = s.Far = 700; }, 20), "home");
                want("router silent, nothing else measured", j(s => { s.Router = s.Net = s.Far = double.NaN; s.RouterLost = true; }, 20), "home");
                want("router 200 ms and so is the internet", j(s => { s.Router = 200; s.Net = 220; s.Far = 240; s.Wifi = true; }, 20), "wifi");
                want("satellite at its usual 600 ms", j(s => { s.Net = 620; s.Far = 90; }, 600), "fine");
                want("satellite at 1400 ms", j(s => s.Net = 1400, 600), "provider");
                want("an ordinary line at 400 ms", j(s => s.Net = 400, 20), "provider");
                want("400 ms, usual not known", j(s => s.Net = 400, double.NaN), "provider");
                LwSay(bad);
            });
            T("leaf words: one lost ping is no dip, a real break is", () =>
            {
                var bad = new List<string>(); Action<string, int> want = (looks, n) => { var l = LwRun(looks); if (l.Count != n) bad.Add(looks + ": " + l.Count + " dips, wanted " + n); };
                want("......n......", 0); want("...n=====......", 0); want("...f......", 0); want("..n...................................................................n......", 0);
                want("...nn......", 1); want("...nnnn......", 1); want("...n.n......", 1); want("...ff.....", 1); want("...s......", 1); want("..n......n......n......", 1);
                var d = LwRun("..nnn....."); if (d.Count != 1 || d[0].Blame != "provider" || d[0].Secs != 10 || !d[0].Evidence.Contains("lost 3 replies")) bad.Add("three in a row: " + string.Join(",", d.Select(x => x.Blame + " " + x.Secs + " " + x.Evidence)));
                // kept before: one lost reply, a pause filed as a dip, and a real break
                var t0 = new DateTime(2026, 12, 1, 20, 0, 0); var s = new WatchKit.Session { Mode = "stream", What = "Netflix", Start = t0, End = t0.AddHours(2) };
                s.Dips.Add(new WatchKit.Dip { T = t0, Secs = 1, Blame = "provider", Evidence = "The internet check lost a reply; your router was fine (3 ms)" });
                s.Dips.Add(new WatchKit.Dip { T = t0, Secs = 40, Blame = "unsure", Evidence = "no video arrived - the service stayed connected" });
                s.Dips.Add(new WatchKit.Dip { T = t0, Secs = 15, Blame = "provider", Evidence = "The internet check lost a reply; your router was fine (3 ms)" });
                s.Pauses.Add(new WatchKit.Dip { T = t0.AddMinutes(5), Secs = 60 });
                var b = WatchKit.Decode(WatchKit.Encode(s)); if (b.Dips.Count != 1 || b.Dips[0].Secs != 15 || b.Pauses.Count != 2 || b.Pauses[1].Secs != 60) bad.Add("old record: " + b.Dips.Count + " dips, " + b.Pauses.Count + " pauses");
                if (b.Tally()["unsure"] != 0 || b.Copy().Pauses.Count != 2) bad.Add("a pause counted as a dip, or lost in the copy"); string rep = WatchKit.MonthReport(new List<WatchKit.Session> { b }, t0, "Streaming"); if (!rep.Contains("2 times no video arrived") || !rep.Contains("1 dips")) bad.Add("month report: " + rep);
                LwSay(bad);
            });
            T("leaf words: the week is weighed by its hours, and a rough game minute needs the internet check to blame the provider", () =>
            {
                var bad = new List<string>(); if (Weekly.DipLv(5, 2, 40) != 1) bad.Add("5 short dips in 40 h are red"); if (Weekly.DipLv(6, 2, 3) != 2) bad.Add("6 dips in 3 h aren't red"); if (Weekly.DipLv(1, 45, 30) != 2) bad.Add("45 bad minutes aren't red"); if (Weekly.DipLv(1, 1, 2) != 1) bad.Add("one dip");
                Func<double, double, double, double[]> row = (sec, net, loss) => { var r = new double[15]; for (int i = 0; i < 15; i++) r[i] = double.NaN; r[0] = sec; r[6] = net; r[10] = net + 5; r[11] = loss; return r; };
                var day = Enumerable.Range(0, 30).Select(i => row(i * 60, i == 10 ? 300 : 20, i == 20 ? 8 : 0)).ToList();
                if (Weekly.PastAt(day, 300) != 0) bad.Add("a fine minute"); if (Weekly.PastAt(day, 600) != 1) bad.Add("a slow minute"); if (Weekly.PastAt(day, 1200) != 1) bad.Add("a lossy minute"); if (Weekly.PastAt(day, 9000) != -1 || Weekly.PastAt(new List<double[]>(), 0) != -1) bad.Add("a minute not recorded");
                if (Weekly.GameBlame(4, 1) != "provider" || Weekly.GameBlame(4, 0) != "far" || Weekly.GameBlame(4, -1) != "unsure" || Weekly.GameBlame(120, 1) != "home" || Weekly.GameBlame(double.NaN, 1) != "unsure") bad.Add("who a rough game minute is put on");
                var t0 = new DateTime(2026, 12, 14, 20, 0, 0); var none = new List<WatchKit.Session>(); var outs = new List<Outages.O> { new Outages.O { From = t0, To = t0.AddMinutes(12) } };
                string alone = Weekly.Build(none, none, new List<GameHistory.Row>(), outs, t0.AddDays(-6), t0).Head; if (alone != L.T("Only the outages below were seen; nothing else was watched.")) bad.Add("only outages: " + alone);
                var st = new WatchKit.Session { Mode = "stream", What = "Netflix", Start = t0, End = t0.AddHours(2) }; st.Line.Add(new[] { 0f, 20f, 30f });
                string both = Weekly.Build(new List<WatchKit.Session> { st }, none, new List<GameHistory.Row>(), outs, t0.AddDays(-6), t0).Head; if (both != L.T("Apart from the outages below, everything you did ran smooth.")) bad.Add("outages and a smooth stream: " + both);
                LwSay(bad);
            });
            T("leaf words: the broker - its own answer counts, far away is not a slow moment, no answer is no verdict", () =>
            {
                var bad = new List<string>(); List<WatchKit.Sample> keep; string status; lock (Trading.k) { keep = Trading.Samples; status = Trading.Status; }
                try
                {
                    Func<double, WatchKit.Sample> S = far => new WatchKit.Sample { T = DateTime.Now, Far = far, FarLost = double.IsNaN(far), Router = 2, Net = 15 }; int lv; string h;
                    Func<IEnumerable<WatchKit.Sample>, string> head = l => { lock (Trading.k) { Trading.Status = ""; Trading.Samples = l.ToList(); } return Trading.Headline(out lv) + "|" + lv; };
                    var miss = S(30); miss.RouterLost = true; miss.Router = double.NaN; var net = S(30); net.NetLost = true; net.Net = double.NaN; var dead = S(double.NaN); dead.NetLost = dead.RouterLost = true;
                    h = head(new[] { S(30), miss, net, S(30) }); if (!h.EndsWith("|0", StringComparison.Ordinal)) bad.Add("broker at 30 ms: " + h);
                    h = head(new[] { S(30), S(30), S(30), S(180) }); if (!h.StartsWith("Slow", StringComparison.Ordinal) || !h.EndsWith("|2", StringComparison.Ordinal)) bad.Add("a jump to 180 ms: " + h);
                    h = head(new[] { S(130), S(128), S(131), S(130) }); if (h.StartsWith("Slow connection", StringComparison.Ordinal) || !h.EndsWith("|2", StringComparison.Ordinal)) bad.Add("always 130 ms: " + h);
                    h = head(new[] { dead, dead, dead }); if (!h.EndsWith("|2", StringComparison.Ordinal)) bad.Add("everything silent: " + h);
                }
                finally { lock (Trading.k) { Trading.Samples = keep; Trading.Status = status; } }
                if (Trading.SlowNow(130, 128) || Trading.SlowNow(90, 20) || !Trading.SlowNow(130, 30) || !Trading.SlowNow(300, 130) || !Trading.SlowNow(130, double.NaN)) bad.Add("a slow moment");
                var lost = Enumerable.Range(0, 8).Select(i => new WatchKit.Sample { T = DateTime.Now, FarLost = true }).ToList(); var none = new List<WatchKit.Session>();
                Func<double, List<WatchKit.Session>, LineCheck.Result> D = (n, days) => LineCheck.Decide(new LineCheck.Result(), lost, days, 10, n, false, -1, false, true);
                var r = D(15, none); if (r.Score != -1 || r.Verdict != "Can't time your broker") bad.Add("never answered, internet fine: " + r.Verdict + " " + r.Score);
                r = D(double.NaN, none); if (r.Verdict != "Not ready") bad.Add("internet silent too: " + r.Verdict);
                var was = new WatchKit.Session { Mode = "trade", Start = DateTime.Now.AddDays(-1), End = DateTime.Now.AddDays(-1).AddHours(6), FarNormal = 25 }; r = D(15, new List<WatchKit.Session> { was }); if (r.Verdict != "Not ready") bad.Add("answered yesterday, silent now: " + r.Verdict);
                LwSay(bad);
            });
            T("leaf words: market hours follow New York's clock in Mexico and Brazil, and Stockholm's half days are known", () =>
            {
                var bad = new List<string>(); Func<string, MarketData.Exchange> X = n => MarketData.Exchanges.First(e => e.Name == n);
                // utc: Mexico City is UTC-6, São Paulo UTC-3, all year
                Action<string, int, int, int, int, int, string> at = (n, y, mo, d, h, mi, want) => { string got = MarketData.State(X(n), new DateTime(y, mo, d, h, mi, 0, DateTimeKind.Utc)); if (got != want) bad.Add(n + " " + mo + "/" + d + " " + h + ":" + mi + " UTC: " + got); };
                at("Mexico City", 2026, 7, 15, 13, 45, "open"); at("Mexico City", 2026, 7, 15, 20, 30, "closed"); at("Mexico City", 2026, 12, 2, 13, 45, "closed"); at("Mexico City", 2026, 12, 2, 20, 30, "open"); at("Mexico City", 2026, 12, 2, 21, 5, "closed");
                at("São Paulo", 2026, 12, 2, 20, 30, "open"); at("São Paulo", 2026, 12, 2, 21, 0, "closed"); at("São Paulo", 2026, 7, 15, 19, 30, "open"); at("São Paulo", 2026, 7, 15, 20, 0, "closed"); at("São Paulo", 2026, 7, 15, 13, 5, "open");
                if (MarketData.UsSummer(new DateTime(2026, 3, 7)) || !MarketData.UsSummer(new DateTime(2026, 3, 9)) || !MarketData.UsSummer(new DateTime(2026, 10, 30)) || MarketData.UsSummer(new DateTime(2026, 11, 2)) || MarketData.UsSummer(new DateTime(2027, 3, 12)) || !MarketData.UsSummer(new DateTime(2027, 3, 15))) bad.Add("New York's summer time");
                foreach (var s in new[] { "2026-01-05", "2026-04-02", "2026-04-30", "2026-05-13", "2026-10-30", "2027-01-05", "2027-03-25", "2027-04-30", "2027-05-05", "2027-11-05" }) if (MyMarket.EarlyClose("Stockholm", DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture)) != new TimeSpan(13, 0, 0)) bad.Add("Stockholm half day " + s);
                foreach (var s in new[] { "2026-01-07", "2026-04-01", "2026-10-23", "2026-11-06", "2026-12-23", "2027-10-29" }) if (MyMarket.EarlyClose("Stockholm", DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture)) != null) bad.Add("Stockholm full day " + s);
                if (MyMarket.EarlyClose("London", new DateTime(2026, 12, 24)) != new TimeSpan(12, 30, 0) || MyMarket.EarlyClose("London", new DateTime(2026, 4, 30)) != null) bad.Add("London");
                LwSay(bad);
            });
            T("leaf words: a frozen PC opens the PC case, an offline PC is not a wrong link, a rate carries its own day", () =>
            {
                var bad = new List<string>(); foreach (var p in new[] { "windows keeps freezing|pc", "my screen freezes|pc", "pc freezing|pc", "computer keeps freezing|pc", "my teams call keeps freezing|calls", "zoom freezing|calls", "wifi keeps dropping|drops" }) { var q = p.Split('|'); var m = Cases.Match(q[0]); if ((m == null ? "" : m[0]) != q[1]) bad.Add(q[0] + ": " + (m == null ? "none" : m[0])); }
                string off = StreamCheck.DnsFailText(System.Net.Sockets.SocketError.HostNotFound, true); if (off.Contains("doesn't exist") || !off.Contains("offline")) bad.Add(off); if (!StreamCheck.DnsFailText(System.Net.Sockets.SocketError.HostNotFound).Contains("doesn't exist")) bad.Add("a wrong name lost its words");
                var fri = new DateTime(2026, 11, 13); if (Moments.Said(fri, fri) != L.T("% against the Canadian dollar today.")) bad.Add("today: " + Moments.Said(fri, fri)); string sat = Moments.Said(fri, fri.AddDays(1)); if (sat == Moments.Said(fri, fri) || !sat.Contains("13")) bad.Add("Friday's rate on a Saturday: " + sat);
                LwSay(bad);
            });
            T("leaf words: Ask - where the delay was, how far the record goes, what it can't say", () =>
            {
                var bad = new List<string>(); if (AskDo.AtHome(300, 20, 45, 4)) bad.Add("41 of 280 ms put on the home"); if (!AskDo.AtHome(150, 20, 110, 4)) bad.Add("106 of 130 ms not put on the home"); if (!AskDo.AtHome(60, 20, 38, 4)) bad.Add("34 of 40 ms at a router under 40"); if (AskDo.AtHome(200, 20, 45, 44)) bad.Add("a router that is always 45 ms"); if (AskDo.AtHome(200, 20, double.NaN, 4)) bad.Add("a router not measured");
                if (!AskDo.Before(new DateTime(2026, 9, 1), new DateTime(2026, 10, 2, 8, 0, 0)) || AskDo.Before(new DateTime(2026, 10, 2), new DateTime(2026, 10, 2, 8, 0, 0))) bad.Add("where the log begins");
                if (!AskDo.AsShould(30).StartsWith("So that is", StringComparison.Ordinal) || !AskDo.AsShould(0).Contains("isn't known") || !AskDo.AsShould(3).Contains("3 of those 30 days")) bad.Add("days recorded");
                var s = new Snap { Waiting = false, Cpu = 10, Mem = 40, Disk = 99, GwMs = 3, Ping = 20 }; s.Sit = new Situation.Result(); var a = Ask.Answer("pc", s, 4, 20, 0); var disk = a == null ? null : a.Facts.FirstOrDefault(f => f.Name == "Disk busy"); if (disk == null || disk.Lv != 0) bad.Add("a disk Home finds no fault with: " + (disk == null ? "no row" : "level " + disk.Lv));
                LwSay(bad);
            });
            T("leaf words: cards and widgets - one stray ping is not choppy, several are", () =>
            {
                var bad = new List<string>(); Action<string, object, object> want = (what, got, w) => { if (!Equals(got, w)) bad.Add(what + ": " + got + ", wanted " + w); };
                Func<string, double[]> line = looks => looks.Select(c => c == 'x' ? double.NaN : c == 'S' ? 320.0 : c == 'u' ? 90.0 : 20.0).ToArray();
                Func<string, double, Snap> snap = (looks, steady) => { var h = line(looks); return new Snap { Waiting = false, NetHist = h, Ping = h[h.Length - 1], PingSteady = 20, Jitter = GameStat.Jitter(h), LossPct = 10.0 * h.Count(double.IsNaN), LossSteady = steady }; };
                want("a clean line", Draw.CallLv(snap("..........", 0)), 0); want("one lost of ten", Draw.CallLv(snap(".....x....", 0)), 0); want("one slow answer", Draw.CallLv(snap(".....S....", 0)), 0); want("the last one slow", Draw.CallLv(snap(".........S", 0)), 0);
                want("three lost", Draw.CallLv(snap("..x..x..x.", 10)), 2); want("uneven all along", Draw.CallLv(snap(".u.u.u.u.u", 0)), 2); var off = snap("xxxxxxxxxx", 100); off.Offline = true; off.PingSteady = double.NaN; want("no internet", Draw.CallLv(off), 2);
                want("nothing measured", Draw.CallLv(new Snap { Ping = double.NaN, PingSteady = double.NaN, Jitter = double.NaN, LossPct = double.NaN }), 3);
                Func<int, int, double[]> game = (lost, sent) => Enumerable.Range(0, sent).Select(i => i % 7 == 3 && i / 7 < lost ? double.NaN : 20.0).ToArray();
                want("game, one lost of 60", Draw.GameGrade(game(1, 60)), "Competitive"); want("game, two lost of 60", Draw.GameGrade(game(2, 60)), "Casual"); want("game, eight lost of 60", Draw.GameGrade(game(8, 60)), "Laggy"); want("game, never answered", Draw.GameGrade(game(0, 0)), "Waiting");
                want("overlay, one lost of six", StreamOverlay.Lv(line("..x..."), false), 0); want("overlay, silent game server", StreamOverlay.Lv(line("xxxxxx"), true), 3); want("overlay, no internet", StreamOverlay.Lv(line("xxxxxx"), false), 2); want("overlay, game stops answering", StreamOverlay.Lv(line("....xxxx"), true), 2); want("overlay, just one missing", StreamOverlay.Lv(line(".......x"), false), 1); want("overlay, half lost", StreamOverlay.Lv(line(".x.x.x.x.x."), false), 2);
                var s = new Snap { Cpu = 97, Mem = 88 }; s.Sit = new Situation.Result(); want("processor busy for a second", WidgetPlus.PcTileLv(s, Situation.Kind.Cpu, s.Cpu), 0); want("processor not read", WidgetPlus.PcTileLv(s, Situation.Kind.Cpu, double.NaN), 3);
                s.Sit.Found.Add(new Situation.Finding { K = Situation.Kind.Cpu, Lv = 1 }); want("processor Home calls busy", WidgetPlus.PcTileLv(s, Situation.Kind.Cpu, s.Cpu), 1);
                LwSay(bad);
            });
            T("leaf words: the assistant never says cable, or location off, when it isn't known", () =>
            {
                var bad = new List<string>(); Func<string, string, string> ask = (ip, kind) => string.Join(" | ", AskWindow.NetFacts("how strong is my wifi signal", ip, "", "", kind, "", "", -1, -1, "").ToArray());
                string none = ask("", ""), unknown = ask("10.0.0.5", ""), lan = ask("10.0.0.5", "LAN"), wifi = ask("10.0.0.5", "Wi-Fi");
                if (none.Contains("cable") || !none.Contains("isn't connected")) bad.Add("not connected: " + none); if (unknown.Contains("cable")) bad.Add("not known: " + unknown); if (!lan.Contains("on LAN")) bad.Add("a cable: " + lan); if (!wifi.Contains("isn't known right now")) bad.Add("no signal read: " + wifi);
                LwSay(bad);
            });
        }
    }
}
