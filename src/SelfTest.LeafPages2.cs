// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1 Jan 2027, the verdict hunt, the second page reader: each wrong answer found, and the real fault beside it that must still be said
    static partial class SelfTest
    {
        static partial void LeafPages2Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            Action<List<string>> done = bad => { if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(10))); };
            T("leaf pages2: a check that didn't run is not measured, never a problem", () =>
            {
                var bad = new List<string>(); var r = FullView.NotRun("Didn't finish", "x"); var rows = new List<string[]> { r };
                if (r[0] != "3" || r[4] != "u" || AgentInput.Measured(rows) || ToolMemory.Level(new ToolMemory.Res { Rows = rows }) != 3) bad.Add("a check that didn't run");
                if (FullView.MtuSaid(1500, true)[0] != "0" || FullView.MtuSaid(1500, false)[0] != "3" || FullView.MtuSaid(1420, false)[0] != "0" || FullView.MtuSaid(1200, false)[0] != "1" || FullView.MtuSaid(1500, true, true)[0] != "2" || FullView.MtuSaid(-1, false)[0] != "3") bad.Add("the biggest packet");
                done(bad);
            });
            T("leaf pages2: the phone's loss is the judge's, and real loss still shows", () =>
            {
                var bad = new List<string>(); Func<int, double> shown = lost => FullView.ShareLoss(100.0 * lost / 20, Situation.LossShown(Enumerable.Range(0, 20).Select(i => i < lost ? 1.0 : 0.0).ToArray()));
                if (shown(1) != 0) bad.Add("one lost of 20: " + shown(1)); if (shown(8) != 40) bad.Add("8 lost of 20: " + shown(8)); if (FullView.ShareLoss(3, double.NaN) != 3) bad.Add("no steady count");
                done(bad);
            });
            T("leaf pages2: in the Terminal nothing measured is no level, and a level never stays from the command before", () =>
            {
                var bad = new List<string>(); int ex;
                using (var fv = new FullView(null, M))
                {
                    fv.ShLevel(2, "x", "y"); if (fv.TestShell("echo $LEVEL", out ex).Trim() != "2") bad.Add("a problem's level");
                    if (fv.ShLevel(3, "x", "y") != 3) bad.Add("the exit code");
                    if (fv.TestShell("if [ $LEVEL -ge 1 ]; then echo bad; elif [ $LEVEL -eq 0 ]; then echo fine; else echo unknown; fi", out ex).Trim() != "unknown") bad.Add("not known was read as fine or as a problem");
                    fv.ShLevel(2, "x", "y"); string said = fv.TestShell("tcpping 2> /dev/null; echo \"[$LEVEL]\"", out ex); if (!said.Contains("[-1]")) bad.Add("a tool without its input kept the last level");
                    said = fv.TestShell("subnet 10.0.0.0/24 > /dev/null; echo \"[$LEVEL]\"", out ex); if (!said.Contains("[0]")) bad.Add("a tool that measured: " + said);
                }
                done(bad);
            });
            T("leaf pages2: health-check - a router that ignores ping isn't broken, a dead one is", () =>
            {
                var bad = new List<string>(); int ex;
                using (var fv = new FullView(null, M))
                {
                    Func<string, string, string, string> run = (router, net, dns) => fv.TestShell("status() { echo s; }\nping() { if [ \"$4\" = 1.1.1.1 ]; then return " + net + "; fi; return " + router + "; }\ndig() { return " + dns + "; }\n" + FullView.ShHealth, out ex);
                    string a = run("0", "0", "0"), b = run("1", "0", "0"), c = run("1", "1", "1"), d = run("0", "1", "1"), e = run("1", "1", "0");
                    if (!a.Contains("router: ok\n") || !a.Contains("internet: ok") || !a.Contains("names: ok")) bad.Add("all good: " + a); if (b.Contains("NOT") || !b.Contains("doesn't answer ping")) bad.Add("silent router: " + b);
                    if (!c.Contains("router: NOT answering") || c.Contains("internet:")) bad.Add("nothing answers: " + c); if (!d.Contains("router: ok") || !d.Contains("internet: NOT") || !d.Contains("names: NOT")) bad.Add("no internet: " + d); if (e.Contains("NOT")) bad.Add("ping blocked: " + e);
                    fv.TestShell("unset -f status ping dig", out ex);
                }
                done(bad);
            });
            T("leaf pages2: a hop's loss counts only when it carries on", () =>
            {
                var bad = new List<string>(); Func<int[], bool, string> amber = (lost, end) => { var h = lost.Select((l, i) => new PathTools.Hop { N = i + 1, Ip = "192.0.2." + (i + 1), Sent = 100, Lost = l, Reached = end && i == lost.Length - 1 }).ToList(); return string.Join("", h.Select((z, i) => FullView.HopLoses(h, i) ? "1" : "0")); };
                string a = amber(new[] { 0, 60, 0, 0 }, true), b = amber(new[] { 0, 30, 32, 31 }, true), c = amber(new[] { 0, 0, 0, 20 }, true), d = amber(new[] { 0, 0, 0, 20 }, false); if (d != "0000") bad.Add("the last router seen, the destination silent - nobody can tell: " + d); if (a != "0000") bad.Add("a router that limits pings: " + a); if (b != "0111") bad.Add("real loss: " + b); if (c != "0001") bad.Add("the last one: " + c);
                done(bad);
            });
            T("leaf pages2: the Terminal's colours - no loss and a download speed aren't red", () =>
            {
                var bad = new List<string>();
                using (var fv = new FullView(null, M))
                {
                    var red = System.Drawing.Color.FromArgb(248, 81, 73); Func<string, bool> hot = s => { var l = fv.ShHighlight(s); return l != null && l.Any(z => z.C == red); };
                    foreach (var s in new[] { "4 sent, 0% packet loss", "no errors, no drops", "none dropped", "Down 45 Mb/s", "drops: 0", "errors 0" }) if (hot(s)) bad.Add("red: " + s);
                    foreach (var s in new[] { "4 sent, 100% packet loss", "10% packet loss", "3 errors", "drops: 12", "the link is down", "connection refused", "errors 0.5" }) if (!hot(s)) bad.Add("not red: " + s);
                }
                done(bad);
            });
            T("leaf pages2: last - the power went, and no off time is counted as on", () =>
            {
                var bad = new List<string>(); var t = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc); Func<int, double, EvLog.Ev> ev = (id, h) => new EvLog.Ev { Id = id, T = t.AddHours(h) };
                var all = new List<EvLog.Ev> { ev(6005, 0), ev(6006, 10), ev(6005, 20), ev(6008, 99.9999), ev(6005, 100), ev(6005, 120) }; var boots = all.Where(e => e.Id == 6005).OrderByDescending(e => e.T).ToList();
                var now = FullView.LastEnd(all, boots, 0); var none = FullView.LastEnd(all, boots, 1); var crash = FullView.LastEnd(all, boots, 2); var clean = FullView.LastEnd(all, boots, 3);
                if (now.Item1 != "still running") bad.Add("now: " + now.Item1); if (none.Item1 != "end not logged" || none.Item2 >= TimeSpan.Zero) bad.Add("no end: " + none.Item1); if (crash.Item1 != "crash" || crash.Item2 >= TimeSpan.Zero) bad.Add("crash: " + crash.Item1 + " " + crash.Item2); if (clean.Item2.TotalHours != 10) bad.Add("clean: " + clean.Item2);
                done(bad);
            });
            T("leaf pages2: outages - not compared isn't 'nobody reported it'", () =>
            {
                var bad = new List<string>(); var t = new DateTime(2026, 12, 1, 8, 0, 0); var sn = new WorldOutages.Snap { Fetched = t.AddHours(1) };
                if (FullView.OutKnown(null, "AS64500", t) || FullView.OutKnown(sn, "", t) || FullView.OutKnown(sn, "AS64500", t.AddHours(2)) || !FullView.OutKnown(sn, "AS64500", t)) bad.Add("when it can be said");
                if (FullView.Listed("", false, false) != null || FullView.Listed("XX", false, true) != null || !false.Equals(FullView.Listed("XX", false, false)) || !true.Equals(FullView.Listed("XX", true, false))) bad.Add("listed");
                if (FullView.OutLv("The VPN adds 0 ms", 99, 100) != 3 || FullView.OutLv("The VPN adds 40 ms", 60, 100) != 1 || FullView.OutLv("Often unsteady", 60, 100) != 1 || FullView.OutLv("Steady", 99, 100) != 0) bad.Add("the line under a connection");
                done(bad);
            });
            T("leaf pages2: pages - silent sites, small changes, one packet sent again, a poor stream test", () =>
            {
                var bad = new List<string>(); double n = double.NaN;
                if (!FullView.PingMute(new[] { n, n, n }) || FullView.PingMute(new[] { 12, n, n }) || FullView.PingMute(new double[0])) bad.Add("a pinned site");
                if (FullView.TmMark(12, 33, 20, true, 100) != "c" || FullView.TmMark(12, 180, 20, true, 100) != "w" || FullView.TmMark(180, 12, 20, true, 100) != "b" || FullView.TmMark(90, 70, 10, false, 50) != "c" || FullView.TmMark(90, 30, 10, false, 50) != "w") bad.Add("then and now");
                if (FullView.RetxLv(0, 50) != 0 || FullView.RetxLv(1, 9000) != 3 || FullView.RetxLv(20, 9000) != 3 || FullView.RetxLv(300, 9000) != 1) bad.Add("sent again");
                if (FullView.SpTested(40, 1) != 2 || FullView.SpTested(80, 1) != 1 || FullView.SpTested(80, 20) != 0 || FullView.SpTested(-1, 1) != 0) bad.Add("the stream test");
                if (string.Join("", new[] { "3", "0", "2", "1" }.OrderByDescending(FullView.RowBad)) != "2103") bad.Add("the worst row");
                if (FullView.CsvLv(new[] { "2", "a", "b", "", "u" }) != "not measured" || FullView.CsvLv(new[] { "2", "a", "b", "" }) != "problem" || FullView.CsvLv(new[] { "3", "a", "b", "", "i" }) != "info") bad.Add("the CSV's level");
                done(bad);
            });
        }
    }
}
