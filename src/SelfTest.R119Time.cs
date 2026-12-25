using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AdeeboMeter
{
    // 1.1.9 readiness, 21 Dec: the laptop with a hard life (Tomas) - wrong clocks, a pulled stick, an old PC's folder, sleep, hotels
    static partial class SelfTest
    {
        static void R119TimeIn(Action<string> body)   /* a folder of its own for history and ledger; the clock is believed unless a check says otherwise */
        {
            string d = Path.Combine(Program.DataDir, "r119time-" + Guid.NewGuid().ToString("N").Substring(0, 8)), h0 = History.DirOverride, l0 = Ledger.DirOverride; bool? g0 = ClockGuard.ForTest; bool c0 = Cfg.History;
            Directory.CreateDirectory(Path.Combine(d, "history")); Directory.CreateDirectory(Path.Combine(d, "ledger"));
            try { History.DirOverride = Path.Combine(d, "history"); Ledger.DirOverride = Path.Combine(d, "ledger"); ClockGuard.ForTest = true; body(d); }
            finally { History.DropWaiting(null); History.DirOverride = h0; Ledger.DirOverride = l0; ClockGuard.ForTest = g0; Cfg.History = c0; try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static void R119Day(DateTime d, int minutes)
        {
            var s = new StringBuilder(); for (int i = 0; i < minutes; i++) s.Append(TimeSpan.FromMinutes(i).ToString("c", CultureInfo.InvariantCulture)).Append(",0,12,40,1,3,15,70,1,4,30,0,300,2,1,Hotel,1,0,-300,w\r\n");
            File.WriteAllText(Path.Combine(History.Dir, d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv"), s.ToString());
        }
        static void R119Same(string what, object want, object got) { if (!Equals(want, got)) throw new InvalidOperationException(what + ": " + got + " instead of " + want); }
        static partial void R119TimeTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("r119 time: the provider record is the same after every nightly look, and a swollen file is mended", () => R119TimeIn(d =>
            {
                foreach (var f in new[] { "passport-state.txt", "ledger-hourly.txt" }) Store.Delete(f);
                try
                {
                    var t = DateTime.Today; for (int i = 1; i <= 3; i++) R119Day(t.AddDays(-i), 60);
                    Func<int> lines = () => Directory.GetFiles(Ledger.Dir, "passport-*.csv").Sum(f => File.ReadAllLines(f).Length);
                    Passport.Roll(); Passport.Roll(); R119Same("lines after two looks", 3, lines()); R119Same("done up to", t.AddDays(-1), Store.DayMark("passport-state.txt"));
                    foreach (var f in Directory.GetFiles(Ledger.Dir, "passport-*.csv")) { var l = File.ReadAllLines(f); File.AppendAllLines(f, l); File.AppendAllLines(f, l); }
                    R119Same("days shown from a swollen file", 3.0, Passport.Months(2).Sum(m => (double)m["days_measured"]));
                    Passport.Roll(); R119Same("lines after mending", 3, lines());
                    Store.SetDayMark("passport-state.txt", new DateTime(2031, 3, 1)); Store.SetDayMark("ledger-hourly.txt", new DateTime(2031, 3, 1));
                    Passport.Roll(); Hourly.Roll(); R119Same("a mark from 2031", t.AddDays(-1), Store.DayMark("ledger-hourly.txt")); R119Same("lines after 2031", 3, lines());
                }
                finally { foreach (var f in new[] { "passport-state.txt", "ledger-hourly.txt" }) Store.Delete(f); }
            }));
            T("r119 time: which dates are believed - 2019 and one evening in 2031 aren't, a long holiday is after three days", () =>
            {
                bool ch; var now = new DateTime(2027, 1, 10); var s = new ClockGuard.State { Good = now };
                if (ClockGuard.Judge(s, new DateTime(2019, 1, 1), out ch) || ClockGuard.Judge(s, new DateTime(2031, 3, 1), out ch) || ClockGuard.Judge(s, new DateTime(2031, 3, 2), out ch)) throw new InvalidOperationException("a wrong date was believed");
                if (!ClockGuard.Judge(s, now.AddDays(1), out ch) || s.Wait.Count != 0) throw new InvalidOperationException("the right date again isn't believed");
                if (ClockGuard.Judge(s, now.AddDays(200), out ch) || ClockGuard.Judge(s, now.AddDays(203), out ch) || !ClockGuard.Judge(s, now.AddDays(204), out ch)) throw new InvalidOperationException("back from 200 days away: the third day");
            });
            T("r119 time: a clock set right mid-outage never makes an outage of years", () =>
            {
                DateTime now = new DateTime(2026, 12, 21, 22, 0, 0), mono = new DateTime(2000, 1, 1, 5, 0, 0);
                Func<DateTime, double, Timeline.Ev> E = (t, minAgo) => new Timeline.Ev { T = t, Mono = mono.AddMinutes(-minAgo), Kind = "inet", Text = "x", Lv = 2 };
                R119Same("2019", now.AddMinutes(-6), Outages.RightTime(E(new DateTime(2019, 1, 1), 6), now, mono, true));
                R119Same("2031", now.AddMinutes(-6), Outages.RightTime(E(new DateTime(2031, 1, 1), 6), now, mono, true));
                R119Same("a right one", now.AddMinutes(-6), Outages.RightTime(E(now.AddMinutes(-6), 6), now, mono, true));
                R119Same("hibernated (the other clock stood still)", now.AddHours(-9), Outages.RightTime(E(now.AddHours(-9), 6), now, mono, true));
            });
            T("r119 time: a wrong clock deletes nothing and writes no review; right again, the old goes and the future is set aside", () => R119TimeIn(d =>
            {
                var t = DateTime.Today; var o = t.AddYears(-3); string ym = o.ToString("yyyy-MM", CultureInfo.InvariantCulture); int keep0 = Cfg.HistoryDays;
                try
                {
                    Cfg.HistoryDays = 30; R119Day(o, 5); R119Day(t.AddDays(-1), 5); R119Day(new DateTime(2031, 3, 1), 5);
                    foreach (var n in new[] { "events-" + ym, "daily-" + ym, "sessions-" + ym, "hourly-" + o.Year.ToString(CultureInfo.InvariantCulture), "events-2031-03" }) File.WriteAllText(Path.Combine(Ledger.Dir, n + ".csv"), "x\r\n");
                    ClockGuard.ForTest = false; History.Tidy(); Keep.Nightly(); Hourly.Prune();
                    R119Same("history while wrong", 3, Directory.GetFiles(History.Dir).Length); R119Same("ledger while wrong", 5, Directory.GetFiles(Ledger.Dir).Length);
                    Cfg.History = true; string said = OverTime.SixMonths(null, null)[0][2]; if (!said.Contains("date looks wrong")) throw new InvalidOperationException("a review with a wrong date: " + said); Cfg.History = false;
                    ClockGuard.ForTest = true; ClockGuard.SetAside(History.Dir, History.AheadDay); ClockGuard.SetAside(Ledger.Dir, Ledger.AheadFile); Keep.Nightly(); Hourly.Prune();
                    R119Same("newest day", t.AddDays(-1), History.Days(true)[0]);
                    R119Same("history set aside", 1, Directory.GetFiles(Path.Combine(History.Dir, ClockGuard.AsideDir)).Length); R119Same("ledger set aside", 1, Directory.GetFiles(Path.Combine(Ledger.Dir, ClockGuard.AsideDir)).Length);
                    R119Same("the old ledger", 0, Directory.GetFiles(Ledger.Dir).Length);
                }
                finally { Cfg.HistoryDays = keep0; }
            }));
            T("r119 time: a file saved in 2031 is as old as today, not older than everything", () => R119TimeIn(d =>
            {
                string f = Path.Combine(d, "mk-x.txt"); File.WriteAllText(f, "x"); File.SetLastWriteTimeUtc(f, new DateTime(2031, 3, 1, 0, 0, 0, DateTimeKind.Utc)); ClockGuard.Restamp(f);
                if (Clock.Age(File.GetLastWriteTime(f)).TotalMinutes > 5) throw new InvalidOperationException("still dated " + File.GetLastWriteTime(f));
            }));
            T("r119 time: one stray day from 2019 doesn't make six months", () => R119TimeIn(d =>
            {
                Cfg.History = true; R119Day(new DateTime(2019, 1, 1), 5); for (int i = 1; i <= 3; i++) R119Day(DateTime.Today.AddDays(-i), 5);
                int keep0 = Cfg.HistoryDays; string rep = Path.Combine(Program.DataDir, "reports"); Func<int> made = () => Directory.Exists(rep) ? Directory.GetFiles(rep, "Six-months-*.html").Length : 0; int before = made();
                try { Cfg.HistoryDays = 180; OverTime.BeforeRollOff(); } finally { Cfg.HistoryDays = keep0; }
                R119Same("reviews written", before, made());
            }));
            T("r119 time: two PCs' lines with the same numbers - all are read, and the later ones get new numbers", () => R119TimeIn(d =>
            {
                var m1 = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); var om = m1.AddMonths(-2); Func<DateTime, string> iso = x => x.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
                Action<DateTime, int, string> file = (mo, n, who) => File.WriteAllLines(Path.Combine(Ledger.Dir, "events-" + mo.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"), Enumerable.Range(1, n).Select(i => i + "," + iso(mo.AddMinutes(i)) + ",2,,inet,1,," + who + " " + i));
                file(om, 60, "old"); file(m1, 20, "new");
                File.AppendAllText(Path.Combine(Ledger.Dir, "events-" + m1.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"), "5," + iso(m1.AddMinutes(5)) + ",2,M,inet,1,inet,new 5\r\n");   /* made major later: the same line, not a clash */
                File.WriteAllText(Path.Combine(Ledger.Dir, "incidents-" + m1.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"), "1," + iso(m1.AddMinutes(1)) + "," + iso(m1.AddMinutes(20)) + ",1,20,inet,,,,new incident\r\n");
                var from = om.AddDays(-1); R119Same("read before", 80, Ledger.Events(from).Count);
                if (Ledger.Renumber() == 0) throw new InvalidOperationException("no clash found");
                var ev = Ledger.Events(from); R119Same("read after", 80, ev.Count); R119Same("different numbers", 80, ev.Select(e => e.Id).Distinct().Count());
                R119Same("old ones keep theirs", 60L, ev.Where(e => e.Text.StartsWith("old", StringComparison.Ordinal)).Max(e => e.Id)); R119Same("the major one", 1, ev.Count(e => e.Sev == "M"));
                long inc = Ledger.Incidents(from).Single(i => i.Title == "new incident").Id; R119Same("the new incident", 61L, inc); R119Same("its lines", 20, ev.Count(e => e.Inc == inc)); R119Same("a second pass", 0, Ledger.Renumber());
            }));
            T("r119 time: a pulled stick and a write-protected file make lines wait, are said once, and nothing is lost", () => R119TimeIn(d =>
            {
                Cfg.History = true; int said = History.NotSavedSaid; string gone = Enumerable.Range('D', 23).Select(c => (char)c + ":\\").First(r => !Directory.Exists(r));
                History.AppendOrWait(gone + "h\\x.csv", "a"); History.AppendOrWait(gone + "h\\x.csv", "b"); R119Same("waiting for the stick", 2, History.Waiting); R119Same("said at once", said, History.NotSavedSaid);
                History.WaitingForTest(4); for (int i = 0; i < 3; i++) History.AppendOrWait(gone + "h\\x.csv", "c" + i); R119Same("said", said + 1, History.NotSavedSaid); History.DropWaiting(null);
                string f = Path.Combine(History.Dir, "p.csv"), g = Path.Combine(History.Dir, "q.csv"); File.WriteAllText(f, ""); File.SetAttributes(f, FileAttributes.ReadOnly);
                try { History.AppendOrWait(f, "1"); History.AppendOrWait(f, "2"); R119Same("waiting for the lock", 2, History.Waiting); } finally { File.SetAttributes(f, FileAttributes.Normal); }
                History.AppendOrWait(g, "other"); R119Same("written with another file's line", "1|2", string.Join("|", File.ReadAllLines(f))); R119Same("still waiting", 0, History.Waiting);
            }));
            T("r119 time: a portable copy that can't write beside itself never uses the installed copy's folder", () =>
            {
                if (!Program.Portable) return;
                if (string.Equals(Program.FallbackPath.TrimEnd('\\'), Program.LocalDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(Program.FallbackPath);
            });
            T("r119 time: a VPN that moves the way out back and forth - its lost probes count", () =>
            {
                var m = new Monitor(); int fresh = 0;
                for (int i = 0; i < 60; i++) { if (m.NetChangePending) { m.NewNetwork(); fresh++; } bool ok = i % 2 == 0; m.NetSample(ok ? 25 : double.NaN, "1.1.1.1", ok ? 7 : 3); }
                if (fresh != 1 || m.NetLostN < 28) throw new InvalidOperationException("started afresh " + fresh + ", lost counted " + m.NetLostN);
            });
            T("r119 time: a sleep mid-outage isn't called a network change", () =>
            {
                var m = new Monitor(); for (int i = 0; i < 4; i++) m.NetSample(20, "1.1.1.1", 3); for (int i = 0; i < 4; i++) m.NetSample(double.NaN, "1.1.1.1", 3); m.Resumed(); m.NewNetwork();
                if (!m.Events.Recent(9).Any(e => e.Lv == 1 && e.Text.StartsWith("PC slept", StringComparison.Ordinal)) || m.Events.Recent(9).Any(e => e.Text.StartsWith("Network changed", StringComparison.Ordinal))) throw new InvalidOperationException(string.Join(" / ", m.Events.Recent(9).Select(e => e.Text)));
                for (int i = 0; i < 4; i++) m.NetSample(20, "1.1.1.1", 3); for (int i = 0; i < 4; i++) m.NetSample(double.NaN, "1.1.1.1", 3); m.NewNetwork();
                if (!m.Events.Recent(9).Any(e => e.Text.StartsWith("Network changed", StringComparison.Ordinal))) throw new InvalidOperationException("a real change isn't said");
            });
            T("r119 time: a night asleep that Windows didn't mention isn't an outage, a slow minute isn't a sleep", () =>
            {
                var bad = new List<string>(); foreach (bool said in new[] { false, true })
                {
                    var m = new Monitor(); DateTime t = Clock.Mono; m.StoodStill(t, 0); for (int i = 0; i < 4; i++) m.NetSample(20, "1.1.1.1", 3); for (int i = 0; i < 4; i++) m.NetSample(double.NaN, "1.1.1.1", 3);
                    if (m.StoodStill(t.AddSeconds(100), 30) || m.StoodStill(t.AddSeconds(270), 0) || m.NetChangePending) bad.Add("a slow minute read as a sleep");
                    if (said) m.Resumed(); else if (!m.StoodStill(t.AddHours(8), 0) || !m.NetChangePending) bad.Add("8 hours not seen");
                    m.NetSample(20, "1.1.1.1", 3); m.NewNetwork(); m.NetSample(20, "1.1.1.1", 3); var ev = m.Events.Recent(9);
                    if (ev.Any(e => e.Text.StartsWith("Internet back", StringComparison.Ordinal))) bad.Add("the night was called an outage"); if (!ev.Any(e => e.Text.StartsWith("PC slept", StringComparison.Ordinal))) bad.Add("the sleep isn't said: " + string.Join(" / ", ev.Select(e => e.Text)));
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("r119 time: sign-in pages sent as 511 or 403 are seen; a proxy's 407, a 503 and a plain 403 aren't", () =>
            {
                const string form = "<html><form action=/login>room</form></html>"; var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
                try
                {
                    Func<string, string, int> ask = (status, body) =>
                    {
                        var serve = System.Threading.Tasks.Task.Factory.StartNew(() => { using (var c = l.AcceptTcpClient()) using (var s = c.GetStream()) { var b = new byte[4096]; s.Read(b, 0, b.Length); var o = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n" + body); s.Write(o, 0, o.Length); } });
                        var q = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port + "/connecttest.txt"); q.Proxy = null; q.Timeout = 5000;
                        try { using (q.GetResponse()) { } return -1; } catch (WebException e) { return BreakCheck.SignInFrom(e); }
                    };
                    R119Same("511", BreakCheck.SignForm, ask("511 Network Authentication Required", "")); R119Same("403 with a form", BreakCheck.SignForm, ask("403 Forbidden", form));
                    R119Same("407", BreakCheck.SignNone, ask("407 Proxy Authentication Required", form)); R119Same("503", BreakCheck.SignNone, ask("503 Service Unavailable", form)); R119Same("plain 403", BreakCheck.SignNone, ask("403 Forbidden", "no"));
                }
                finally { l.Stop(); }
            });
        }
    }
}
