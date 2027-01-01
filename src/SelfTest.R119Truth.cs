using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 1.1.9 readiness, 22 Dec: the app's numbers held against Windows' own (the "numbers" test) - one check per fault found
    static partial class SelfTest
    {
        static double[] R119Min(double lv, double cpu, double gw, double net, double loss, double sec = 0) { var r = new double[History.Cols]; for (int i = 0; i < r.Length; i++) r[i] = double.NaN; r[0] = sec; r[1] = lv; r[2] = cpu; r[3] = 40; r[5] = gw; r[6] = net; r[11] = loss; return r; }
        static History.Day R119DayOf(params double[][] rows) { var d = new History.Day(); foreach (var r in rows) { d.M.Add(r); d.Net.Add("aa-bb"); d.Link.Add("w"); } return d; }
        static partial void R119TruthTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            var ci = CultureInfo.InvariantCulture; Func<string, int, string> col = (s, i) => s.Split(',')[i];
            T("r119 truth: the provider's minutes are the line's own - a busy PC, a slow router and a VPN aren't in them", () =>
            {
                var on = new DateTime(2026, 12, 20);
                double[] busy = R119Min(2, 95, 3, 20, 0), lost = R119Min(2, 20, 3, 40, 40), slow = R119Min(2, 20, 3, 300, 0), home = R119Min(2, 20, 90, 120, 0), fine = R119Min(0, 10, 3, 20, 0), outage = R119Min(2, 10, 3, double.NaN, 100), silent = R119Min(2, 10, double.NaN, double.NaN, 100), one = R119Min(1, 10, 3, 20, 10);
                R119Same("minutes", "3", col(Passport.DayLines(on, R119DayOf(busy, busy, lost, slow, home, fine, outage, silent, one))[0], 7));
                var l = Passport.DayLines(on, R119DayOf(busy, busy, fine))[0]; R119Same("a busy PC only", "0", col(l, 7)); R119Same("kept apart", "2", col(l, 11)); R119Same("rule", Passport.Rule.ToString(ci), col(l, 10));
                R119Same("a router that never answers", "", col(Passport.DayLines(on, R119DayOf(silent, silent))[0], 7));
                var v = R119DayOf(slow, slow); v.Link[0] = "wv"; v.Link[1] = "wv"; R119Same("through a VPN", "0", col(Passport.DayLines(on, v)[0], 7));
                R119Same("a satellite's usual 600 ms", false, Passport.LineBad(R119Min(0, 10, 3, 620, 0), 600)); R119Same("slow for a satellite", true, Passport.LineBad(R119Min(0, 10, 3, 1600, 0), 600));
            });
            T("r119 truth: days counted the old way are counted again from their minutes, else left out of the provider's sum", () => R119TimeIn(d =>
            {
                DateTime a = DateTime.Today.AddDays(-1), b = DateTime.Today.AddDays(-2); R119Day(a, 60);
                string f = Path.Combine(Ledger.Dir, "passport-" + a.Year.ToString(ci) + ".csv"); Func<DateTime, string, string> old = (t, n) => t.ToString("yyyy-MM-dd", ci) + ",Hotel," + n + ",3,15,15,0,464,Hotel,15:60";
                File.WriteAllLines(f, new[] { old(b, "60"), old(a, "60") }); Passport.Recount(f); var l = File.ReadAllLines(f);
                R119Same("lines", 2, l.Length); R119Same("no minutes left: as it was", old(b, "60"), l[0]); R119Same("counted again", "0", col(l[1], 7));
                File.WriteAllLines(f, new[] { old(a, "900") }); Passport.Recount(f); R119Same("only part of the day's minutes left", old(a, "900"), File.ReadAllLines(f)[0]);
                File.WriteAllLines(f, new[] { old(a, "60") }); var m = Passport.Months(2).Single(); R119Same("no sum from the old count", "", m["problem_minutes"]); R119Same("said", 1.0, m["days_counted_the_old_way"]); R119Same("nothing to the provider", "", IspEvidence.Minutes(m));
                Passport.Recount(f); m = Passport.Months(2).Single(); R119Same("today's rule", 0.0, m["problem_minutes"]); string say = IspEvidence.Minutes(m); if (!say.Contains("0 minutes of trouble past the router") || say.Contains("busy")) throw new InvalidOperationException(say);
            }));
            T("r119 truth: today, yesterday and days ago are days of the calendar", () =>
            {
                var now = new DateTime(2026, 12, 22, 1, 0, 0); Func<DateTime, string> def = t => Security.DefVerdict(t, now)[0][2];
                R119Same("two hours before, last night", "updated yesterday", def(now.AddHours(-2))); R119Same("an hour before midnight, two days back", "updated 2 days ago", def(new DateTime(2026, 12, 20, 23, 0, 0))); R119Same("since midnight", "updated today", def(now.AddMinutes(-30)));
                R119Same("restart", "yesterday", PcMore.DaysText(now.AddHours(-3), now)); R119Same("a clock behind", "today", PcMore.DaysText(now.AddHours(30), now));
                R119Same("update", "last update installed yesterday (2026-12-21)", Security.UpdatesSay(new DateTime(2026, 12, 21), now, false, false)[0][2]);
                R119Same("over the clock change", 1, PcMore.DaysAgo(new DateTime(2026, 11, 1, 0, 30, 0), new DateTime(2026, 11, 2, 0, 10, 0)));
            });
            T("r119 truth: our own time limit is the reason given, never Windows' silence", () =>
            {
                var now = new DateTime(2026, 12, 22); string late = "Windows didn't answer within 10 seconds";
                R119Same("row", late, PcSecure.PatchRow(now, DateTime.MinValue, new List<PcSecure.Kev>(), false, true)[2]);
                if (PcSecure.PatchRow(now, DateTime.MinValue, new List<PcSecure.Kev>(), false)[2].Contains("within")) throw new InvalidOperationException("no answer called late");
                if (!Security.UpdatesSay(DateTime.MinValue, now, false, true)[0][2].Contains(late)) throw new InvalidOperationException("the checkup hides the limit");
            });
            T("r119 truth: an app seen here before Windows' install date was updated, not installed", () =>
            {
                var t = new DateTime(2026, 12, 18); R119Same("seen in October", "Updated", PcHealth.InstallWord(t, new DateTime(2026, 10, 3))); R119Same("same day", "Installed or updated", PcHealth.InstallWord(t, t.AddHours(9))); R119Same("never seen", "Installed or updated", PcHealth.InstallWord(t, DateTime.MinValue));
            });
            T("r119 truth: crash advice names a file only after three crashes, and never a Windows one", () =>
            {
                Func<int, string, string, List<string[]>> n = (c, m, p) => Enumerable.Range(0, c).Select(i => new[] { m, p }).ToList(); string plain = PcHealth.CrashAdvice("a.exe", new List<string[]>());
                R119Same("once", plain, PcHealth.CrashAdvice("a.exe", n(1, "x.dll", @"C:\Acme\x.dll"))); R119Same("Windows' own", plain, PcHealth.CrashAdvice("a.exe", n(5, "ucrtbase.dll", @"C:\Windows\System32\ucrtbase.dll"))); R119Same("the app itself", plain, PcHealth.CrashAdvice("a.exe", n(5, "a.exe", @"C:\Acme\a.exe"))); R119Same("no path", plain, PcHealth.CrashAdvice("a.exe", n(5, "x.dll", "")));
                if (!PcHealth.CrashAdvice("a.exe", n(3, "x.dll", @"C:\Acme\x.dll")).StartsWith("x.dll was the file in 3", StringComparison.Ordinal)) throw new InvalidOperationException("three times isn't named");
                string drv = PcHealth.CrashAdvice("a.exe", n(4, "nv.dll", @"C:\Windows\System32\DriverStore\FileRepository\nv\nv.dll")); if (!drv.Contains("driver") || drv.Contains("disable")) throw new InvalidOperationException(drv);
            });
            T("r119 truth: a wake-up without a cause is unknown - not \"by itself\", not an alarm", () =>
            {
                Func<int, int, string, PcKnows.Wake> w = (day, type, text) => new PcKnows.Wake { Woke = new DateTime(2026, 12, day, 3, 0, 0), Type = type, Text = text };
                var u = PcKnows.WakeRows(new List<PcKnows.Wake> { w(18, 0, ""), w(19, 0, "") }, false); R119Same("level", "3", u[0][0]); if (u[0][2].Contains("by itself") || !u[0][2].Contains("no cause recorded") || u.Any(r => r[0] == "1")) throw new InvalidOperationException(string.Join("|", u.Select(r => r[0] + " " + r[2])));
                var b = PcKnows.WakeRows(new List<PcKnows.Wake> { w(18, 0, ""), w(19, 5, "Ethernet adapter") }, false); R119Same("one known, one not", "woke 1 time at night by itself - Ethernet adapter · 1 time at night with no cause recorded", b[0][2]);
            });
            T("r119 truth: a program that stopped responding isn't counted as a crash", () =>
            {
                Func<int, string> ev = id => "<Event><System><EventID>" + id + "</EventID></System><EventData><Data Name='AppName'>acme.exe</Data></EventData></Event>"; var log = FullView.AppsParseCrashes(new[] { ev(1000), ev(1002), ev(1002) }); var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "acme.exe" };
                R119Same("crashes", 1, FullView.AppsCountCrashes(log, exes, "", "")); R119Same("hangs", 2, FullView.AppsCountHangs(log, exes, "", ""));
            });
            T("r119 truth: Mb/s is right in the hour the clocks go back and around the one they skip", () => R119TimeIn(d =>
            {
                Func<int, int, double, double[]> r = (sec, i, mb) => { var x = R119Min(0, 10, 3, 20, 0, sec + i * 60); x[13] = mb; return x; };
                var back = new DateTime(2026, 11, 1); var day = new History.Day(); for (int k = 0; k < 2; k++) for (int i = 0; i < 60; i++) day.M.Add(r(3600, i, 15));
                Hourly.RollDay(back, day); var h = Hourly.Read(back, back.AddDays(1)).Single(); R119Same("minutes", 120.0, h.Min); R119Same("Mb/s in the repeated hour", 2.0, Memory.HourOf(5, h));
                var on = new DateTime(2026, 3, 8); day = new History.Day(); foreach (int hr in new[] { 1, 3 }) for (int i = 0; i < 60; i++) day.M.Add(r(hr * 3600, i, 15));
                Hourly.RollDay(on, day); var s = Hourly.Read(on, on.AddDays(1)); R119Same("hours", "1,3", string.Join(",", s.Select(z => z.T.Hour))); if (s.Any(z => Memory.HourOf(5, z) != 2.0)) throw new InvalidOperationException("Mb/s around the skipped hour");
            }));
            T("r119 truth: Windows' own ports are no news, and an unnamed program is one program after every start", () =>
            {
                R119Same("135", true, SecWatch.WindowsPort("pid 1520", 135)); R119Same("135 by a program", false, SecWatch.WindowsPort("evil.exe", 135)); R119Same("5173", false, SecWatch.WindowsPort("pid 1520", 5173));
                R119Same("key", SecWatch.ListenKey("pid 1520", "0.0.0.0:9000", 9000), SecWatch.ListenKey("pid 77", "0.0.0.0:9000", 9000));
            });
            T("r119 truth: Store apps' start-up tasks - on, off, a removed one; the same number everywhere; no alarm at the first look", () =>
            {
                R119Same("family", "Acme.App_8wek", Startup.FamilyOf("Acme.App_1.2.3.0_x64__8wek")); R119Same("not a package", "", Startup.FamilyOf("Acme")); R119Same("on", "2,4", string.Join(",", Enumerable.Range(0, 5).Where(Startup.StoreOn)));
                var mf = new List<string> { "<uap5:StartupTask TaskId=\"Go\" Enabled=\"true\"/>" }; R119Same("there", true, Startup.TaskIn(mf, "go")); R119Same("gone", false, Startup.TaskIn(mf, "Old")); R119Same("not readable", null, Startup.TaskIn(new List<string>(), "Go"));
                int on = Startup.List().Count(z => !z.Off && z.Name != ""); R119Same("start-up apps", on, HwSpecs.StartupApps().Count); string v = PcMore.Startup()[0][2]; if (!v.Contains(on + (on == 1 ? " app starts" : " apps start"))) throw new InvalidOperationException("the tool: " + v + ", not " + on);
                SecWatch.ResetForTest(); SecWatch.TestingSet(true);
                try
                {
                    var run = new Startup.Item { Name = "Old", Bucket = "Run", User = true }; var store = new Startup.Item { Name = "Chat", Bucket = "Store", User = true };
                    SecWatch.Startup(new List<string> { "Old" }); SecWatch.StartupSeen(new List<Startup.Item> { run, store }); R119Same("the first look at Store apps", 0, SecWatch.Said.Count);
                    SecWatch.StartupSeen(new List<Startup.Item> { run, store, new Startup.Item { Name = "Later", Bucket = "Store", User = true } }); R119Same("a Store app added later", 1, SecWatch.Said.Count);
                    var now = DateTime.Now; R119Same("not new on the page", 0, FullView.StartupAgeOf(store, now, now.AddDays(-20), now, now)); R119Same("new since", 2, FullView.StartupAgeOf(store, now, now.AddDays(-20), now.AddDays(-5), now));
                }
                finally { SecWatch.TestingSet(false); SecWatch.ResetForTest(); }
            });
        }
    }
}
