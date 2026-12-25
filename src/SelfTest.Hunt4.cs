// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // Hunt4 (2 Dec): the widget, the window's shell and its speed - the first minute's graph, the page tabs' look, the disk
    // numbers through one PDH query.
    static partial class SelfTest
    {
        static partial void Hunt4Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("ui: widget graph - a short history sits at the right, never stretched over the whole width", () =>
            {
                var r = Draw.RightAlign(new[] { 5.0, 7.0 }, 30);
                if (r.Length != 30 || !double.IsNaN(r[0]) || !double.IsNaN(r[27]) || r[28] != 5 || r[29] != 7) throw new InvalidOperationException("2 samples not right-aligned: " + string.Join(",", r.Select(v => double.IsNaN(v) ? "-" : v.ToString(System.Globalization.CultureInfo.InvariantCulture))));
                var l = Draw.RightAlign(Enumerable.Range(0, 60).Select(i => (double)i).ToArray(), 30);
                if (l.Length != 30 || l[0] != 30 || l[29] != 59) throw new InvalidOperationException("a long history keeps its last 30");
                if (Draw.RightAlign(null, 4).Length != 4 || !Draw.RightAlign(null, 4).All(double.IsNaN)) throw new InvalidOperationException("no history = gaps only");
                // the graph drawn from 2 samples leaves the left of the plot empty
                using (var bmp = new Bitmap(120, 40))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    Theme.Spark(g, Draw.RightAlign(new[] { 50.0, 50.0 }, 60), new RectangleF(0, 0, 120, 40), Color.Black, 55, true);
                    var px = bmp.GetPixel(20, 30);
                    if (px.R != 255 || px.G != 255 || px.B != 255) throw new InvalidOperationException("the first minute drew a full-width block: " + px);
                }
            });
            T("ui: a page tab is its words - no box when hovered, a 2.5 px line under the open one", () =>
            {
                using (var b = new PillButton("Connections", PillButton.K.Tab))
                {
                    b.BackColor = Color.White;
                    float S = Draw.S;
                    foreach (bool sel in new[] { false, true })
                    {
                        b.TestState(true, sel);
                        using (var bmp = new Bitmap(b.Width, b.Height))
                        {
                            b.DrawToBitmap(bmp, new Rectangle(0, 0, b.Width, b.Height));
                            // left of the words, inside where the old hover pill was: plain background
                            var px = bmp.GetPixel(Math.Max(3, (int)(5 * S)), b.Height / 2);
                            if (px.ToArgb() != Color.White.ToArgb()) throw new InvalidOperationException("hovered tab (selected=" + sel + ") has a fill/box: " + px);
                            var top = bmp.GetPixel(b.Width / 2, 2);
                            if (top.ToArgb() != Color.White.ToArgb()) throw new InvalidOperationException("tab has a top edge: " + top);
                            var under = bmp.GetPixel(b.Width / 2, b.Height - (int)Math.Ceiling(1.75f * S));
                            bool line = under.ToArgb() != Color.White.ToArgb();
                            if (line != sel) throw new InvalidOperationException(sel ? "the open tab has no line under it" : "a closed tab has a line under it");
                        }
                    }
                }
            });
            T("ui: disk numbers come from one PDH query (or the counters fall back)", () =>
            {
                DiskPdh q;
                try { q = DiskPdh.Open(); }
                catch (DllNotFoundException) { sb.AppendLine("      (no pdh.dll here - the counters are used)"); return; }
                catch (EntryPointNotFoundException) { sb.AppendLine("      (no PDH here - the counters are used)"); return; }
                if (q == null) { sb.AppendLine("      (PDH has no disk counters on this PC - the PerformanceCounter fallback is used)"); return; }
                using (q)
                {
                    System.Threading.Thread.Sleep(120);
                    double idle, rd, wr;
                    if (!q.Read(out idle, out rd, out wr)) throw new InvalidOperationException("second collect gave no values");
                    if (idle < 0 || idle > 1000 || rd < 0 || wr < 0) throw new InvalidOperationException("odd disk numbers: idle " + idle + " read " + rd + " write " + wr);
                }
            });
            T("QA 21 Dec round 4: app minutes counted once, missing CPU, 40-app cap, names with commas, month files, newest records, weighting, midnight correlation, sports keys, outage month split, 95th percentile", () =>
            {
                var bad = new List<string>(); var ci = System.Globalization.CultureInfo.InvariantCulture;
                string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-qa4-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Func<string, double, double, AppStat> A = (n, cpu, mb) => new AppStat { Name = n, Cpu = cpu, Mem = (long)(mb * 1048576) };
                Func<List<string[]>, string, string[]> Row = (l, n) => l.FirstOrDefault(c => c[1] == n);
                try
                {
                    string led = System.IO.Path.Combine(tmp, "a"); System.IO.Directory.CreateDirectory(led); Ledger.DirOverride = led; AppHistory.ResetForTest();
                    var h0 = new DateTime(2026, 1, 31, 23, 0, 0);
                    // BUG-51: in both lists the same minute = one minute; BUG-52: a CPU not read is missing
                    AppHistory.Record(new List<AppStat> { A("both", 20, 500) }, new List<AppStat> { A("both", 20, 500) }, h0.AddMinutes(1));
                    AppHistory.Record(new List<AppStat> { A("both", 30, 500), A("nocpu", double.NaN, 10) }, new List<AppStat> { A("both", 30, 500) }, h0.AddMinutes(2));
                    AppHistory.Record(new List<AppStat> { A("a,b", 5, 10), A("a b", 6, 10), A("50%2C,x", 7, 10), A("both", double.NaN, 500) }, null, h0.AddMinutes(3));
                    // BUG-56: the next minute is after a sleep into February - January's hour goes to January's file
                    AppHistory.Record(new List<AppStat> { A("feb", 1, 1) }, null, new DateTime(2026, 2, 3, 9, 5, 0));
                    if (!System.IO.File.Exists(System.IO.Path.Combine(led, "apps-2026-01.csv")) || System.IO.File.Exists(System.IO.Path.Combine(led, "apps-2026-02.csv"))) bad.Add("31 Jan 23:00 was not written to apps-2026-01.csv");
                    bool cut; var l = AppHistory.Read(new DateTime(2026, 1, 1), DateTime.MaxValue, "", out cut);
                    var both = Row(l, "both");
                    if (both == null || both[4] != "3" || both[2] != "25" || both[5] != "2") bad.Add("both lists: " + (both == null ? "missing" : string.Join(",", both)) + " (want 3 minutes, cpu 25 over 2 measured)");
                    var nc = Row(l, "nocpu"); if (nc == null || nc[2] != "") bad.Add("a CPU never read is empty, not 0: " + (nc == null ? "missing" : nc[2]));
                    // BUG-54: commas and spaces stay apart, % survives
                    if (Row(l, "a,b") == null || Row(l, "a b") == null || Row(l, "50%2C,x") == null) bad.Add("names with commas: " + string.Join(" | ", l.Select(c => c[1])));
                    if (AppHistory.Unesc(AppHistory.Esc("x%,y\r\n%25")) != "x%,y\r\n%25") bad.Add("escape is not lossless");
                    // BUG-55: the hour written at exit, the rest of it later - one row
                    AppHistory.Flush(); AppHistory.Record(new List<AppStat> { A("feb", 3, 2) }, null, new DateTime(2026, 2, 3, 9, 6, 0)); AppHistory.Flush();
                    var feb = Row(AppHistory.Read(new DateTime(2026, 2, 1), DateTime.MaxValue, "feb", out cut), "feb");
                    if (feb == null || feb[4] != "2" || feb[2] != "2" || feb[3] != "2") bad.Add("partial hour merged: " + (feb == null ? "missing" : string.Join(",", feb)));
                    // old 5-column lines still read
                    System.IO.File.AppendAllText(System.IO.Path.Combine(led, "apps-2026-01.csv"), "2026-01-30T10,old app,12.5,300,4\r\n");
                    var old = Row(AppHistory.Read(new DateTime(2026, 1, 30), DateTime.MaxValue, "old", out cut), "old app"); if (old == null || old[2] != "12.5" || old[5] != "4") bad.Add("old line: " + (old == null ? "missing" : string.Join(",", old)));
                    // BUG-60: an incident at 00:10 on 1 Feb sees the programs of 23:00 the day (and month) before
                    if (Row(Proof.AppsAround(new DateTime(2026, 2, 1, 0, 10, 0), new DateTime(2026, 2, 1, 0, 15, 0)), "both") == null) bad.Add("midnight correlation missed the hour before");
                    // BUG-53: 40 kept - a 99% newcomer pushes out the least
                    AppHistory.ResetForTest(); var h3 = new DateTime(2026, 3, 10, 14, 0, 0);
                    for (int i = 0; i < 4; i++) AppHistory.Record(Enumerable.Range(0, 5).Select(j => A("p" + i + "c" + j, 1, 10)).ToList(), Enumerable.Range(0, 5).Select(j => A("p" + i + "m" + j, 0.5, 20)).ToList(), h3.AddMinutes(i));
                    if (AppHistory.TrackedForTest != AppHistory.Cap) bad.Add("tracked " + AppHistory.TrackedForTest + ", want " + AppHistory.Cap);
                    AppHistory.Record(new List<AppStat> { A("hot", 99, 50) }, null, h3.AddMinutes(5)); AppHistory.Record(new List<AppStat> { A("hot", 99, 50) }, null, h3.AddMinutes(6));
                    if (AppHistory.TrackedForTest != AppHistory.Cap) bad.Add("the cap grew to " + AppHistory.TrackedForTest);
                    AppHistory.Flush(); var mar = AppHistory.Read(new DateTime(2026, 3, 10), DateTime.MaxValue, "", out cut);
                    var hot = Row(mar, "hot"); if (hot == null || hot[4] != "2") bad.Add("a 99% program after 40 others was lost: " + (hot == null ? "missing" : string.Join(",", hot)));
                    // BUG-58: an hour of 60 minutes outweighs an hour of 1
                    double avg = AppHistory.AvgCpu(new List<string[]> { new[] { "2026-03-01T01", "x", "10", "0", "1", "1" }, new[] { "2026-03-01T02", "x", "40", "0", "60", "60" } });
                    if (Math.Abs(avg - 2410.0 / 61) > 0.01) bad.Add("weighted cpu " + avg + ", want 39.5");
                    // BUG-57: capped - the newest kept, said truncated
                    string led2 = System.IO.Path.Combine(tmp, "b"); System.IO.Directory.CreateDirectory(led2); Ledger.DirOverride = led2;
                    var sb2 = new StringBuilder(); var y0 = new DateTime(2025, 1, 1);
                    for (int i = 0; i < AppHistory.ReadCap + 30; i++) sb2.Append(y0.AddHours(i / 27).ToString("yyyy-MM-ddTHH", ci)).Append(",p").Append(i % 27).Append(",1,1,1,1\r\n");
                    System.IO.File.WriteAllText(System.IO.Path.Combine(led2, "apps-2025-01.csv"), sb2.ToString());
                    System.IO.File.WriteAllText(System.IO.Path.Combine(led2, "apps-2025-04.csv"), "2025-04-01T00,newest,1,1,1,1\r\n");
                    var cap = AppHistory.Read(y0, new DateTime(2025, 12, 31), "", out cut);
                    if (!cut || cap.Count != AppHistory.ReadCap || cap[cap.Count - 1][1] != "newest" || cap[0][0] == "2025-01-01T00") bad.Add("capped read: truncated=" + cut + " rows " + cap.Count + " last " + (cap.Count > 0 ? cap[cap.Count - 1][1] : "") + " first " + (cap.Count > 0 ? cap[0][0] : ""));
                    // BUG-59: one program's newest 500 hours
                    string led3 = System.IO.Path.Combine(tmp, "c"); System.IO.Directory.CreateDirectory(led3); Ledger.DirOverride = led3;
                    var s0 = DateTime.Today.AddDays(-40);
                    for (int i = 0; i < 600; i++) { var t = s0.AddHours(i); System.IO.File.AppendAllText(System.IO.Path.Combine(led3, "apps-" + t.ToString("yyyy-MM", ci) + ".csv"), t.ToString("yyyy-MM-ddTHH", ci) + ",busy,5,10,60,60\r\n"); }
                    var ans = Memory.Answer("app_history", new Dictionary<string, object> { { "days", 365.0 }, { "app", "busy" } }, "test");
                    string newest = s0.AddHours(599).ToString("yyyy-MM-dd HH", ci) + ":00", oldest = s0.ToString("yyyy-MM-dd HH", ci) + ":00";
                    if (!ans.Item1 || !ans.Item2.Contains(newest) || ans.Item2.Contains(oldest) || !ans.Item2.Contains("hours_truncated")) bad.Add("app history hours: not the newest 500 (" + newest + ")");
                    // a file named December 9999 is no overflow
                    System.IO.File.WriteAllText(System.IO.Path.Combine(led3, "apps-9999-12.csv"), "x\r\n");
                    try { AppHistory.Prune(); AppHistory.Read(new DateTime(9999, 12, 1), DateTime.MaxValue, "", out cut); } catch (ArgumentOutOfRangeException) { bad.Add("December 9999 overflowed"); }
                    // BUG-65: the month's slowest 5% over all its minutes, not the slowest day's
                    var m1 = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).ToString("yyyy-MM-dd", ci);
                    var m2 = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 2).ToString("yyyy-MM-dd", ci);   /* 21 Dec: two days, as in life - a day and network has one line now (Passport.OnePerDay) */
                    System.IO.File.WriteAllText(System.IO.Path.Combine(led3, "passport-" + DateTime.Today.Year.ToString(ci) + ".csv"), m1 + ",net,100,3,20,20,0,0,Home,20:100\r\n" + m2 + ",net,10,3,20,500,0,0,Home,20:5;500:5\r\nx,bad line,,,,,,,\r\n");
                    var pm = Passport.Months(1);
                    if (pm.Count != 1 || !(pm[0]["internet_slow_5pct_ms"] is double) || (double)pm[0]["internet_slow_5pct_ms"] != 20) bad.Add("month 95th percentile: " + (pm.Count > 0 ? Convert.ToString(pm[0]["internet_slow_5pct_ms"], ci) : "none") + ", want 20");
                    if (Passport.P95Hist(new[] { "10:18", "100:2" }) != NetProfile.P95(Enumerable.Repeat(10.0, 18).Concat(Enumerable.Repeat(100.0, 2)).ToList())) bad.Add("counted 95th percentile differs from the minutes' own");
                    // BUG-61/62: sports - the exact kick-off, weeks counted back from today
                    if (LineHours.SlotKey(new DateTime(2026, 12, 26, 19, 0, 0), 2) == LineHours.SlotKey(new DateTime(2026, 12, 26, 19, 45, 0), 2)) bad.Add("19:00 and 19:45 share a key");
                    var ko = DateTime.Today.AddDays(23).AddHours(19); var sd = LineHours.SlotDays(ko, DateTime.Today, 6);
                    if (sd.Count != 6 || sd.Any(d => d >= DateTime.Today || d.DayOfWeek != ko.DayOfWeek) || (DateTime.Today - sd[5]).TotalDays > 7) bad.Add("kick-off weeks: " + string.Join(" ", sd.Select(d => d.ToString("MM-dd", ci))));
                    // BUG-63: an outage over midnight into March is split at the month
                    var p = new OverTime.Period { From = new DateTime(2026, 2, 1), To = new DateTime(2026, 3, 31), Months = new Dictionary<DateTime, OverTime.Period>() };
                    p.Months[new DateTime(2026, 2, 1)] = new OverTime.Period(); p.Months[new DateTime(2026, 3, 1)] = new OverTime.Period();
                    OverTime.AddOutage(p, new DateTime(2026, 2, 28, 23, 30, 0), new DateTime(2026, 3, 1, 0, 30, 0), false, null);
                    if (p.OutageCount != 1 || Math.Abs(p.OutageMin - 60) > 0.01 || Math.Abs(p.Months[new DateTime(2026, 2, 1)].OutageMin - 30) > 0.01 || Math.Abs(p.Months[new DateTime(2026, 3, 1)].OutageMin - 30) > 0.01) bad.Add("outage split: total " + p.OutageMin + ", Feb " + p.Months[new DateTime(2026, 2, 1)].OutageMin + ", Mar " + p.Months[new DateTime(2026, 3, 1)].OutageMin);
                    var mar1 = new OverTime.Period { From = new DateTime(2026, 3, 1), To = new DateTime(2026, 3, 31) };
                    OverTime.AddOutage(mar1, new DateTime(2026, 2, 28, 23, 30, 0), new DateTime(2026, 3, 1, 0, 30, 0), false, null);
                    if (mar1.OutageCount != 1 || Math.Abs(mar1.OutageMin - 30) > 0.01) bad.Add("March's report: " + mar1.OutageMin + " min, want its 30");
                    // BUG-64: equal is about the same
                    if (OverTime.Compared(2.0, 2.0) != "about the same" || OverTime.Compared(1.0, 3.0) != "smoother" || OverTime.Compared(3.0, 1.0) != "rougher") bad.Add("month comparison words");
                }
                finally { Ledger.DirOverride = null; AppHistory.ResetForTest(); try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("QA 21 Dec round 5: My apps - UNC paths, crash fields, app keys, pid reuse, shared folders, GPU sums and bars, stale samples", () =>
            {
                var bad = new List<string>();
                // QA-050 to 053: whose crash it was
                Func<string, string, string> d = (n, v) => "<Data" + (n == "" ? "" : " Name='" + n + "'") + ">" + v + "</Data>";
                var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Widget.exe" }; const string dir = @"C:\Widget", main = @"C:\Widget\Widget.exe";
                Action<string, string, int> crash = (what, xml, want) => { int n = FullView.AppsCountCrashes(FullView.AppsParseCrashes(new[] { xml }), exes, dir, main); if (n != want) bad.Add(what + ": " + n + ", want " + want); };
                crash("network copy", d("AppName", "Widget.exe") + d("AppPath", @"\\server\Other\Widget.exe"), 0);
                crash("network copy, long form", d("AppName", "Widget.exe") + d("AppPath", @"\\?\UNC\server\Other\Widget.exe"), 0);
                crash("a space after the path", d("AppName", "Widget.exe") + d("AppPath", @"C:\Other\Widget.exe "), 0);
                crash("module path first", d("ModulePath", @"C:\Other\Service.exe") + d("AppPath", main), 1);
                crash("its module, another app's crash", d("ModulePath", main) + d("AppPath", @"C:\Other\Service.exe"), 0);
                crash("no field names", d("", "Widget.exe") + d("", "1.0") + d("", "Service.exe") + d("", main) + d("", @"C:\Other\Service.exe"), 1);
                crash("no field names, only the module's path", d("", "Other.exe") + d("", "1.0") + d("", main), 0);
                var helper = FullView.AppsParseCrashes(new[] { d("AppPath", @"C:\Widget\NotAnApp.exe") }); if (FullView.AppsCrashWho(helper, exes, dir, main) != "NotAnApp.exe") bad.Add("the helper that crashed isn't named");
                if (FullView.AppsCrashWho(FullView.AppsParseCrashes(new[] { d("AppPath", main) }), exes, dir, main) != "") bad.Add("the app's own program named for nothing");
                // QA-085, QA-086: one read shared; read again when it is old
                try
                {
                    int reads = 0; Func<FullView.AppsCrashLog> read = () => { System.Threading.Interlocked.Increment(ref reads); System.Threading.Thread.Sleep(50); return new FullView.AppsCrashLog(); };
                    FullView.AppsCrashesOld(); var ts = Enumerable.Range(0, 3).Select(i => new System.Threading.Thread(() => FullView.AppsReadCrashesShared(read)) { IsBackground = true }).ToList(); foreach (var t in ts) t.Start(); foreach (var t in ts) t.Join(5000);
                    if (reads != 1) bad.Add("three apps opened together read the crash log " + reads + " times");
                    FullView.AppsCrashesOld(); FullView.AppsReadCrashesShared(read); if (reads != 2) bad.Add("Check again kept the old crash log");
                }
                finally { FullView.AppsCrashesOld(); }
                // QA-049: two versions side by side
                Func<string, string, string, string, Storage.App> A = (n, ins, ver, exe) => new Storage.App { Name = n, Publisher = "Acme", Install = ins, Version = ver, Exe = exe };
                if (FullView.AppKey(A("Acme", @"C:\Acme", "1", @"C:\Acme\v1.exe")) == FullView.AppKey(A("Acme", @"C:\Acme", "2", @"C:\Acme\v2.exe"))) bad.Add("two versions share a key");
                // QA-075, QA-076: whose program it is, whatever the list's order
                var one = A("One", @"C:\Suite", "1", @"C:\Suite\one.exe"); var two = A("Two", @"C:\Suite", "1", @"C:\Suite\two.exe"); var inner = A("Inner", @"C:\Suite\Inner", "1", ""); var alone = A("Alone", "", "1", @"C:\Tools\alone.exe");
                var apps = new List<Storage.App> { one, two, inner, alone }; var own = new FullView.AppsOwners(apps); var rev = new FullView.AppsOwners(Enumerable.Reverse(apps));
                foreach (var o in new[] { own, rev })
                {
                    if (o.Of(@"C:\Suite\two.exe") != FullView.AppKey(two) || o.Of(@"c:\suite\ONE.exe") != FullView.AppKey(one)) bad.Add("shared folder: not told by the program");
                    if (o.Of(@"C:\Suite\Inner\bin\x.exe") != FullView.AppKey(inner)) bad.Add("the nearest folder doesn't win");
                    if (o.Of(@"C:\Tools\alone.exe") != FullView.AppKey(alone) || o.Of(@"C:\Tools\other.exe") != null || o.Of(@"C:\SuiteX\a.exe") != null) bad.Add("no install folder: its own program only");
                }
                if (own.Of(@"C:\Suite\helper.exe") == null || own.Of(@"C:\Suite\helper.exe") != rev.Of(@"C:\Suite\helper.exe")) bad.Add("a shared folder's owner changes with the list's order");
                // QA-074, QA-077 to 079: one program = pid + start time
                var w = new FullView.AppsWatch(); int asked = 0; var t0 = new DateTime(2026, 1, 1); string k1 = FullView.AppKey(one);
                Func<int, string> path = pid => { asked++; return @"C:\Suite\one.exe"; };
                Func<long, double, List<ProcSnap.P>> ps = (born, cpu) => new List<ProcSnap.P> { new ProcSnap.P { Pid = 100, Born = born, Name = "one", WorkingSet = 1000, Cpu = TimeSpan.FromSeconds(cpu) } };
                var r = w.Look(ps(1, 50), own, t0, path, 1); if (r == null || !r.ContainsKey(k1) || r[k1][0] != 1000 || !double.IsNaN(r[k1][1])) { bad.Add("first look: a CPU % from one reading, or not found"); }
                else
                {
                    r = w.Look(ps(1, 51.5), own, t0.AddSeconds(3), path, 1); if (Math.Abs(r[k1][1] - 50) > 0.01) bad.Add("cpu " + r[k1][1] + ", want 50"); if (asked != 1) bad.Add("path asked for " + asked + " times");
                    r = w.Look(ps(2, 60), own, t0.AddSeconds(6), path, 1); if (!double.IsNaN(r[k1][1]) || asked != 2) bad.Add("a new program on an old pid took over its CPU time or path");
                    if (w.Look(null, own, t0.AddSeconds(9), path, 1) != null) bad.Add("a failed list read as nothing running");
                    r = w.Look(ps(2, 90), own, t0.AddMinutes(20), path, 1); if (!double.IsNaN(r[k1][1])) bad.Add("back after 20 minutes: CPU averaged over the absence");
                    r = w.Look(ps(2, 90), own, t0.AddMinutes(20).AddSeconds(3), path, 1); if (r[k1][1] != 0) bad.Add("the second look back has no CPU");
                    r = w.Look(ps(2, 90), new FullView.AppsOwners(new[] { inner }), t0.AddMinutes(20).AddSeconds(6), path, 1); if (r.Count != 0 || asked != 2) bad.Add("a new list: the old owner kept");
                }
                // QA-073: every 3 s by the clock
                int looks = 0; var last = DateTime.MinValue; for (int i = 0; i < 120; i++) { var now = t0.AddMilliseconds(500 * i); if (FullView.AppsDue(last, now)) { looks++; last = now; } } if (looks != 20) bad.Add(looks + " looks in 60 s, want 20");
                // QA-082: only what is shown
                var rows = new List<string> { "a", "b", "c" }; Func<string, bool> none = k => false;
                if (FullView.AppsMoved(new[] { "a" }, new[] { "A" }, "total", rows, 3, none) || FullView.AppsMoved(new string[0], new[] { "z" }, "used", rows, 3, none) || FullView.AppsMoved(new string[0], new[] { "c" }, "total", rows, 2, none)) bad.Add("repainted for an app that isn't shown");
                if (!FullView.AppsMoved(new string[0], new[] { "c" }, "used", rows, 2, none) || !FullView.AppsMoved(new[] { "b" }, new string[0], "total", rows, 2, none) || !FullView.AppsMoved(new string[0], new[] { "z" }, "total", rows, 2, k => k == "z")) bad.Add("a shown app started or ended without a repaint");
                // QA-093, QA-094: graphics memory
                var gpu = new[] { new GpuNow.App { Name = "help", DedMb = 16 }, new GpuNow.App { Name = "other", DedMb = 500 }, new GpuNow.App { Name = "render", DedMb = 4096 } };
                if (FullView.AppsGpuSum(gpu, n => n != "other") != 4112) bad.Add("graphics memory isn't the sum of the app's programs");
                if (!FullView.AppsGpuFresh(t0, t0.AddSeconds(5)) || FullView.AppsGpuFresh(t0, t0.AddSeconds(60))) bad.Add("an old reading of the card counts as now");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
