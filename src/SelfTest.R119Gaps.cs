using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1.1.9 readiness pass, the folders no other round had read: Watch, Gamer, Labs, and parts of Brain
    static partial class SelfTest
    {
        static partial void R119GapsTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("r119 gaps: broker check - refused is not a missing name, a busy PC is not \"nothing heavy\"", () =>
            {
                var bad = new List<string>(); var none = new List<WatchKit.Session>();
                Func<bool, bool, WatchKit.Sample> S = (noProbe, refused) => new WatchKit.Sample { T = DateTime.Now, Far = double.NaN, FarLost = true, NoProbe = noProbe, Refused = refused };
                Func<List<WatchKit.Sample>, double, LineCheck.Result> D = (l, cpu) => LineCheck.Decide(new LineCheck.Result(), l, none, cpu, 15, false, -1, false, true);
                string watch = D(new List<WatchKit.Sample> { S(true, true), S(true, true) }, 10).Verdict, press = D(new List<WatchKit.Sample> { S(false, true) }, 10).Verdict, name = D(new List<WatchKit.Sample> { S(true, false), S(true, false) }, 10).Verdict;
                if (watch != "Your broker refused") bad.Add("the watch's refused knocks: " + watch);
                if (press != "Your broker refused") bad.Add("a pressed check's refused knock: " + press);
                if (name != "Couldn't find your broker") bad.Add("a name that didn't resolve: " + name);
                Func<double, string> tips = cpu => string.Join("|", D(new List<WatchKit.Sample>(), cpu).Tips.Select(t => t.Title));
                if (tips(80).Contains("This PC is ready") || !tips(10).Contains("This PC is ready") || !tips(95).Contains("very busy")) bad.Add("CPU tips: " + tips(80) + " / " + tips(10) + " / " + tips(95));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 gaps: trading headline - a broker that never answers a knock is not a slow line", () =>
            {
                List<WatchKit.Sample> keep; string status; lock (Trading.k) { keep = Trading.Samples; status = Trading.Status; }
                try
                {
                    Func<double, WatchKit.Sample> S = far => new WatchKit.Sample { T = DateTime.Now, Far = far, FarLost = double.IsNaN(far), Router = 2, Net = 15 };
                    int lv; lock (Trading.k) { Trading.Status = ""; Trading.Samples = new List<WatchKit.Sample> { S(double.NaN), S(double.NaN), S(double.NaN) }; }
                    string never = Trading.Headline(out lv); if (lv != 3) throw new InvalidOperationException("never answered: level " + lv + " " + never);
                    lock (Trading.k) Trading.Samples = new List<WatchKit.Sample> { S(30), S(30), S(double.NaN) };
                    string lost = Trading.Headline(out lv); if (lv != 2) throw new InvalidOperationException("answered, then lost: level " + lv + " " + lost);
                }
                finally { lock (Trading.k) { Trading.Samples = keep; Trading.Status = status; } }
            });
            T("r119 gaps: 4K verdict - an unmeasured path is not called steady, 30 Mb/s is not under 25", () =>
            {
                string unknown = Streams.Verdict4K(100, double.NaN, -1, false)[4], known = Streams.Verdict4K(100, 3, 80, true)[4], tight = Streams.Verdict4K(30, 3, 80, true)[4], under = Streams.Verdict4K(18, 3, 80, true)[4];
                if (unknown.Contains("steady") || !known.Contains("steady") || tight.StartsWith("Under", StringComparison.Ordinal) || !under.StartsWith("Under", StringComparison.Ordinal)) throw new InvalidOperationException(unknown + " / " + known + " / " + tight + " / " + under);
            });
            T("r119 gaps: weekly gaming - far regions nobody plays on and one lost probe are not the provider's fault", () =>
            {
                var bad = new List<string>(); var t0 = new DateTime(2026, 12, 14, 20, 0, 0); var none = new List<WatchKit.Session>();
                Func<int, string, double, double, double, double, GameHistory.Row> G = (min, sv, avg, p95, loss, n) => new GameHistory.Row { T = t0.AddMinutes(min), Game = "valorant", Server = sv, Avg = avg, P95 = p95, Loss = loss, Gw = 4, Samples = n };
                Func<List<GameHistory.Row>, Weekly.Report> W = l => Weekly.Build(none, none, l, new List<Outages.O>(), t0.Date.AddDays(-6), t0.AddDays(1), t => 1 /* 1 Jan: the internet check was bad in the same minutes - else no one is named */);
                var rows = new List<GameHistory.Row>(); for (int i = 0; i < 20; i++) { rows.Add(G(i, "NA East", 35, 40, 0, 60)); rows.Add(G(i, "Sydney", 215, 220, 0, 1)); }
                var far = W(rows); if (far.Blame["provider"] != 0) bad.Add("Sydney at its usual 215 ms: " + far.Blame["provider"] + " rough");
                rows = new List<GameHistory.Row>(); for (int i = 0; i < 20; i++) { rows.Add(G(i * 5, "NA East", 35, 40, i == 7 ? 100 : 0, 1)); rows.Add(G(i * 5, "Sydney", 215, 220, 0, 1)); }
                var one = W(rows); if (one.Blame["provider"] != 0) bad.Add("one lost survey probe: " + one.Blame["provider"] + " rough");
                rows = new List<GameHistory.Row>(); for (int i = 0; i < 20; i++) rows.Add(G(i, "NA East", 35, i < 3 ? 260 : 40, i == 10 ? 5 : 0, 60));
                var real = W(rows); if (real.Blame["provider"] != 4) bad.Add("3 slow minutes and one with 3 of 60 lost: " + real.Blame["provider"] + " rough, wanted 4");
                rows = new List<GameHistory.Row>(); for (int i = 0; i < 20; i++) rows.Add(G(i, "NA East", i == 5 || i == 6 ? double.NaN : 35, i == 5 || i == 6 ? double.NaN : 40, i == 5 || i == 6 ? 100 : 0, 1));
                var gone = W(rows); if (gone.Blame["provider"] != 2) bad.Add("two silent minutes in a row at one probe a minute: " + gone.Blame["provider"] + " rough, wanted 2");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 gaps: match report - a server that wasn't measured is not 100% loss, and an unread internet clears nobody", () =>
            {
                var bad = new List<string>(); var t0 = DateTime.Now.AddMinutes(-1);
                Func<double, bool, GameSession.Sec> S = (g, noGame) => new GameSession.Sec { T = t0, Game = g, NoGame = noGame, Router = 2, Net = 15, Signal = 80, Down = 1, Up = 0.2, Cpu = 10 };
                var none = new GameSession { GameId = "t", GameName = "T", Server = "NA East", Start = t0 }; for (int i = 0; i < 10; i++) none.Add(S(double.NaN, true));
                string r = none.Report(new List<Spike>(), ""); if (r.Contains("loss 100") || !r.Contains("was not measured")) bad.Add("never measured: " + r);
                if (GameSession.Measured(none.All())) bad.Add("a session with no game readings counts as measured");
                var some = new GameSession { GameId = "t", GameName = "T", Server = "NA East", Start = t0 }; some.Add(S(double.NaN, true)); some.Add(S(30, false)); some.Add(S(30, false)); some.Add(S(30, false)); some.Add(S(double.NaN, false));
                r = some.Report(new List<Spike>(), ""); if (!r.Contains("loss 25")) bad.Add("1 lost of 4 measured: " + r);
                string b = GamePing.Blame(4, double.NaN, 80, 4); if (!b.StartsWith("not known", StringComparison.Ordinal)) bad.Add("no internet reading: " + b);
                if (!GamePing.Blame(90, double.NaN, 45, 4).StartsWith("your Wi-Fi", StringComparison.Ordinal)) bad.Add("a slow router still says Wi-Fi without an internet reading");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 gaps: GPN and best time - a trace that stopped short is unknown, a barely recorded server doesn't hide the others", () =>
            {
                if (GamerTools.EndSeen(false, 20, double.NaN) || GamerTools.EndSeen(false, 20, 90) || !GamerTools.EndSeen(false, 20, 35) || !GamerTools.EndSeen(true, 20, double.NaN)) throw new InvalidOperationException("the end of the path");
                var l = new List<Tuple<string, double, int>> { Tuple.Create("New", 20.0, 0), Tuple.Create("Used", 35.0, 40), Tuple.Create("Far", 90.0, 40), Tuple.Create("Silent", double.NaN, 40) };
                string a = GamerTools.PickServer(l), b = GamerTools.PickServer(l.Take(1)), c = GamerTools.PickServer(l.Skip(3)); if (a != "Used" || b != "New" || c != null) throw new InvalidOperationException(a + " / " + b + " / " + c);
            });
            T("r119 gaps: ready to play - no network connection is not \"cable - the best there is\"", () =>
            {
                Monitor m = new Monitor(); lock (m.L) { m.Adapter = ""; m.AdapterKind = "LAN"; }
                var r = GamerTools.PreMatch(m, new Toolkit.Run()); var row = r.First(x => x[1] == "Connection");
                if (row[0] != "3" || r[0][0] == "0") throw new InvalidOperationException(row[0] + " " + row[2] + " / " + r[0][0] + " " + r[0][2]);
                lock (m.L) m.Adapter = "Ethernet"; row = GamerTools.PreMatch(m, new Toolkit.Run()).First(x => x[1] == "Connection"); if (row[0] != "0") throw new InvalidOperationException("a cable: " + row[0] + " " + row[2]);
            });
            T("r119 gaps: correlate - lost checks are counted per check, and a silent router is not \"fine\"", () =>
            {
                var bad = new List<string>(); string keep = Ledger.DirOverride, dir = Path.Combine(Path.GetTempPath(), "am-r119gaps-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Ledger.DirOverride = dir; Directory.CreateDirectory(Path.Combine(dir, "rec")); var start = new DateTime(2026, 12, 20, 12, 0, 0);
                    Action<long, bool> write = (id, routerSilent) =>
                    {
                        var pre = new List<Recorder.Row>(); var head = new List<Recorder.Row>();
                        for (int i = -60; i < 60; i++) { bool probe = i % 5 == 0; var x = new Recorder.Row { T = start.AddSeconds(i), Gw = i >= 0 && routerSilent ? float.NaN : 2, Net = probe && i < 0 ? 15 : float.NaN, Lost = probe && i >= 0, Cpu = 10, Mem = 40 }; (i < 0 ? pre : head).Add(x); }
                        File.WriteAllBytes(Recorder.PathOf(id), Recorder.Pack(pre, head, new List<Recorder.Row>(), new List<Recorder.Row>()));
                    };
                    write(1, false); write(2, true);
                    Func<long, Dictionary<string, object>> C = id => Proof.Correlate(new Ledger.Inc { Id = id, Start = start, Last = start.AddSeconds(59), Title = "t" });
                    var one = C(1); var lost = ((List<object>)one["measures"]).Cast<Dictionary<string, object>>().First(x => (string)x["measure"] == "internet_lost_pct");
                    if (Convert.ToDouble(lost["before"]) != 0 || Convert.ToDouble(lost["during"]) != 100) bad.Add("every check lost reads " + lost["before"] + " -> " + lost["during"] + "%");
                    if (!((string)one["probable"]).StartsWith("Beyond your router", StringComparison.Ordinal)) bad.Add("the router answered: " + one["probable"]);
                    string two = (string)C(2)["probable"]; if (!two.StartsWith("Inside your home", StringComparison.Ordinal)) bad.Add("the router was silent: " + two);
                    var link = Tuple.Create("link_mbps", 600.0, 100.0, 1.0); string lk = Proof.Probable(new List<string> { "link_mbps" }, new Dictionary<string, Tuple<string, double, double, double>> { { "link_mbps", link } });
                    if (lk.Contains("router time up")) bad.Add("only the link speed fell: " + lk);
                }
                finally { Ledger.DirOverride = keep; try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 gaps: after your call - the provider is blamed only when the router kept answering, unmeasured is not clean", () =>
            {
                if (!Calls.LossWhere(30, 0, true).Contains("past your router") || !Calls.LossWhere(30, 30, true).Contains("between this PC and the router") || !Calls.LossWhere(30, 30, false).Contains("can't be told")) throw new InvalidOperationException("where the loss was");
                if (Calls.Unmeasured(true).Contains("clean") || !Calls.Unmeasured(false).Contains("wasn't measured")) throw new InvalidOperationException("a call that wasn't measured");
            });
            R119Gaps4(T, sb, M);
        }
    }
}
