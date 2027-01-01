// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // Hunt5 (2 Dec): data pages and PC Care - the temp clean-up deletes only what it counted, Paris' half days in Paris time,
    // the converter's "today's" rate, and the PC Care tiles' plain words.
    static partial class SelfTest
    {
        static partial void Hunt5Tests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("settings: the checks-a-minute figure counts the Brain PC jobs", () =>
            {
                /* Balanced 67 + 21 PC jobs, Gamer 71 + 21, Penny 8 + 7 (the PC jobs run 3 times less often) */
                int bal = Cfg.JobsForPreset("balanced"), gmr = Cfg.JobsForPreset("gamer"), pen = Cfg.JobsForPreset("penny");
                if (bal != 88 || gmr != 92 || pen != 15) throw new InvalidOperationException("jobs a minute left out the PC jobs: " + pen + "/" + bal + "/" + gmr);
            });
            T("mcp: a refused ask is not listed as Last asked; a run one is", () =>
            {
                int lvWas = Cfg.McpLevel;
                try
                {
                    Cfg.McpLevel = 3;
                    string before = Mcp.RecentText();
                    /* a destination that isn't one is refused before anyone is asked */
                    if (Mcp.Run("pin_destination", new Dictionary<string, object> { { "target", "not a host!!" } }, M).Item1) throw new InvalidOperationException("a bad destination was pinned");
                    if (Mcp.RecentText() != before) throw new InvalidOperationException("a refused ask was listed as Last asked");
                    if (!Mcp.Run("my_internet", new Dictionary<string, object>(), M).Item1) throw new InvalidOperationException("my_internet failed");
                    if (!Mcp.RecentText().StartsWith("my_internet", StringComparison.Ordinal)) throw new InvalidOperationException("a run ask was not listed");
                }
                finally { Cfg.McpLevel = lvWas; }
            });
            T("data: the ISP report's CSV starts with a UTF-8 BOM, as the other Excel CSVs do", () =>
            {
                var routeType = typeof(IspReport).GetNestedType("Route", System.Reflection.BindingFlags.NonPublic);
                var route = Activator.CreateInstance(routeType);
                routeType.GetField("Label").SetValue(route, "test route");
                ((System.Collections.IList)routeType.GetField("Hops").GetValue(route)).Add(new PathTools.Hop { N = 1, Ip = "8.8.8.8", Sent = 4 });
                var routes = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(routeType));
                routes.Add(route);
                var save = typeof(IspReport).GetMethod("SaveCsv", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                string dir = Path.Combine(Path.GetTempPath(), "am-selftest-ispcsv-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    string html = Path.Combine(dir, "report.html");
                    File.WriteAllText(html, "x");
                    byte[] b = File.ReadAllBytes((string)save.Invoke(null, new object[] { routes, html }));
                    /* the Excel CSV starts with the BOM EF BB BF */
                    if (b.Length < 3 || b[0] != 0xEF || b[1] != 0xBB || b[2] != 0xBF) throw new InvalidOperationException("the ISP report CSV has no UTF-8 BOM, so Excel may misread its labels");
                }
                finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
            });
            T("data: PC Care temp clean-up deletes only the files it counted, and only the folders it emptied", () =>
            {
                // a made-up temp folder inside the real temp folder (TMP pointed at it for this test), never the real one itself - not
                // the data folder: a portable copy on the Desktop would have its "temp" refused by CareFix.TempRootOk
                string box = Path.Combine(Path.GetTempPath(), "am-selftest-hunt5-" + Guid.NewGuid().ToString("N")), tmp = Path.Combine(box, "temp");
                string tmp0 = Environment.GetEnvironmentVariable("TMP"), temp0 = Environment.GetEnvironmentVariable("TEMP");
                var old = DateTime.Now.AddDays(-10); var bad = new List<string>();
                Func<string, string, string> mk = (f, text) => { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, text); File.SetLastWriteTime(f, old); File.SetLastAccessTime(f, old); return f; };
                try
                {
                    string a = mk(Path.Combine(tmp, "old.txt"), "x"), b = mk(Path.Combine(tmp, "sub", "changed.txt"), "x"), g = mk(Path.Combine(tmp, "gone", "deep", "x.txt"), "x");
                    string emptyOld = Path.Combine(tmp, "empty-already"); Directory.CreateDirectory(emptyOld); Directory.SetLastWriteTime(emptyOld, old);
                    Environment.SetEnvironmentVariable("TMP", tmp); Environment.SetEnvironmentVariable("TEMP", tmp);
                    var scan = CareFix.ScanTemp();
                    if (scan.Files != 3) bad.Add("counted " + scan.Files + " old files, want 3");
                    if (scan.Bytes != 3) bad.Add("counted " + scan.Bytes + " bytes, want 3");
                    // after the count: one file changes (and is dated back), one appears with an old date - neither was counted
                    mk(b, "changed since");
                    string c = mk(Path.Combine(tmp, "came-later.txt"), "y");
                    CareFix.CleanTemp(scan);
                    if (File.Exists(a) || File.Exists(g)) bad.Add("a counted file stayed");
                    if (!File.Exists(b)) bad.Add("a file changed after the count was deleted");
                    if (!File.Exists(c)) bad.Add("a file made after the count was deleted");
                    if (Directory.Exists(Path.Combine(tmp, "gone"))) bad.Add("the folders it emptied stayed");
                    if (!Directory.Exists(emptyOld)) bad.Add("an empty folder it took nothing out of was deleted");
                    if (!Directory.Exists(tmp)) bad.Add("the temp folder itself went");
                    if (!Directory.Exists(Path.Combine(tmp, "sub"))) bad.Add("a folder that still holds a file went");
                }
                finally
                {
                    Environment.SetEnvironmentVariable("TMP", tmp0); Environment.SetEnvironmentVariable("TEMP", temp0);
                    try { if (Directory.Exists(box)) Directory.Delete(box, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("data: Paris closes 14:05 on 24 and 31 Dec, in Paris time whatever the PC's zone", () =>
            {
                var paris = MarketData.Exchanges.First(z => z.Name == "Paris"); var bad = new List<string>();
                /* Dec 2026 is winter time in Paris: UTC+1, so 14:05 there is 13:05 UTC */
                Func<int, int, int, string> at = (day, h, mi) => MarketData.State(paris, new DateTime(2026, 12, day, h, mi, 0, DateTimeKind.Utc));
                if (at(24, 12, 59) != "open") bad.Add("24 Dec 13:59 Paris: " + at(24, 12, 59));
                if (at(24, 13, 5) != "closed") bad.Add("24 Dec 14:05 Paris: " + at(24, 13, 5));
                if (at(31, 13, 6) != "closed") bad.Add("31 Dec 14:06 Paris: " + at(31, 13, 6));
                if (at(23, 13, 6) != "open") bad.Add("23 Dec 14:06 Paris (a full day): " + at(23, 13, 6));
                var s = MarketData.NextSession(paris, new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc));
                if (s == null || s.Item2.ToUniversalTime() != new DateTime(2026, 12, 24, 13, 5, 0)) bad.Add("24 Dec session ends " + (s == null ? "-" : s.Item2.ToUniversalTime().ToString("u", System.Globalization.CultureInfo.InvariantCulture)) + " UTC, want 13:05");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("data: the converter says \"today's\" rate only for today's or the last business day's", () =>
            {
                var bad = new List<string>();
                if (FullView.CvCurrent(new DateTime(2026, 11, 30), new DateTime(2026, 12, 3))) bad.Add("Monday's rate is today's on Thursday");
                if (!FullView.CvCurrent(new DateTime(2026, 12, 2), new DateTime(2026, 12, 3))) bad.Add("Wednesday's rate isn't current on Thursday");
                if (!FullView.CvCurrent(new DateTime(2026, 12, 4), new DateTime(2026, 12, 7))) bad.Add("Friday's rate isn't current on Monday");
                if (FullView.CvCurrent(new DateTime(2026, 12, 3), new DateTime(2026, 12, 7))) bad.Add("Thursday's rate is today's on Monday");
                if (!FullView.CvCurrent(new DateTime(2026, 12, 31), new DateTime(2027, 1, 1))) bad.Add("31 Dec's rate isn't current on 1 Jan");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("data: PC Care tiles say it plainly - history needed, memory full", () =>
            {
                var bad = new List<string>();
                // 5 Dec (PC screenshot: the Windows tile still read "not enough History yet to compare"): these went through
                // FullView.CareLine, which the tiles no longer call - now the page's own path, kept answers -> PcTiles -> CareTileSays
                Func<string, string, List<string[]>, string> tileSays = (area, tool, rows) =>
                {
                    var t = SectionSay.PcTiles(id => id == tool ? new ToolMemory.Res { Id = id, At = DateTime.Now, Rows = rows } : null).First(z => z.Id == area);
                    string st, line; int tlv; FullView.CareTileSays(t, 0, out st, out line, out tlv); return line;
                };
                string hl = L.Code;
                try
                {
                    foreach (var lc in new[] { "en", "fr", "bn" })
                    {
                        L.Use(lc);   /* the verdict is kept in the language it was checked in */
                        var wu = new List<string[]> { new[] { "3", "Verdict", L.T("not enough History yet to compare - AdeeboMeter needs about two days before and one day after an install"), L.T("Come back in a few days."), "w" }, new[] { "3", "How", "x", "", "i" } };
                        string got = tileSays("windows", "winupdate", wu);
                        if (got != L.T("Needs 2 days of history")) bad.Add(lc + " Windows tile: " + got);
                    }
                }
                finally { L.Use(hl); }
                var mem = new List<string[]> { new[] { "2", "Memory read back from disk", "400 pages/s", "", "w" }, new[] { "0", "Disk latency", "1 ms", "", "w" } };
                string mline = tileSays("speed", "pressure", mem);
                if (mline != L.T("Memory full - Windows is using the disk")) bad.Add("Memory tile: " + mline);
                // 2 Dec Windows test: the tile lines are page words - plain, in the app's language, never a program's file name
                string was = L.Code;
                try
                {
                    L.Use("en");
                    foreach (var bt in new[] {
                        new[] { "Space on C: - 3.1 GB free of 380 GB · 2 GB less than a week ago", "C: 3.1 GB free of 380 GB" },
                        new[] { "Space on C: - 3.1 GB free (1%)", "C: 3.1 GB free (1%)" },
                        new[] { "VLC.Universal.exe - 3 times this week · last Tue 10:04 · in libvlc.dll", "VLC crashed 3 times this week" },
                        new[] { "msedge.exe - 1 time this week · last Tue 10:04", "Edge crashed once this week" },
                        new[] { "Tool.exe (hang) - 4 times (at least) this week · last Tue 10:04", "Tool froze 4 times this week" },
                        new[] { "Memory read back from disk - 400 pages/s", "Memory full - Windows is using the disk" },
                        new[] { "History is off - AdeeboMeter needs a few days of History to compare", "History is off" },
                        new[] { "no blue screens · 1 sudden restart (power lost or held power button) in 30 days", "1 sudden restart in 30 days" },
                        new[] { "14 apps start with Windows · 2 left behind by removed apps", "14 apps start with Windows" },
                        new[] { "Battery - this PC has no battery", "No battery in this PC" } })
                        if (SectionSay.Brief(bt[0]) != bt[1]) bad.Add("tile line \"" + bt[0] + "\" reads \"" + SectionSay.Brief(bt[0]) + "\", want \"" + bt[1] + "\"");
                    // every one of them has its words in all five languages, with the same {0} {1} {2} places
                    var texts = SectionSay.Briefs.SelectMany(b => new[] { b[1], b[2] }).Where(z => z != null).Concat(SectionSay.CrashSays).Concat(new[] { "A program" }).Distinct().ToList();
                    foreach (var code in new[] { "fr", "es", "ar", "bn", "zh" })
                        foreach (var en in texts)
                        {
                            string tr = L.In(code, en); if (tr == en) { bad.Add(code + ": no words for \"" + en + "\""); continue; }
                            for (int k = 0; k < 3; k++) if (en.Contains("{" + k + "}") != tr.Contains("{" + k + "}")) bad.Add(code + ": \"" + en + "\" has other {" + k + "} places");
                        }
                    L.Use("fr");
                    string frLine = SectionSay.Brief("Space on C: - 3,1 GB free of 380 GB");
                    if (frLine.Contains("free") || !frLine.Contains("3,1 GB")) bad.Add("French tile line: " + frLine);
                }
                finally { L.Use(was); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("data: PC Care's count, bar and tiles agree while it checks - never \"Couldn't check\" before a tile's turn", () =>
            {
                var bad = new List<string>(); var areas = SectionSay.PcAreas.Where(a => a[0] != "security").Select(a => a[0]).ToList();   /* 21 Dec: Security is in My Security now - seven tiles */
                Func<string[], string, int> step = (done, now) => FullView.CareStep(new HashSet<string>(done), true, now);
                // the count is out of the eight areas on the bar, not the ten checks behind them
                if (step(new string[0], "") != 1 || step(new[] { "disk" }, "pressure") != 2) bad.Add("count while checking: " + step(new string[0], "") + ", " + step(new[] { "disk" }, "pressure"));
                var allRun = new[] { "disk", "pressure", "fullspeed", "battery", "charger", "woke", "drivers", "winupdate", "crash", "bsod", "pcsecure", "unwanted", "browserext", "startup", "tidy" };
                if (step(allRun, "") != areas.Count) bad.Add("count when every check answered: " + step(allRun, ""));
                if (step(new[] { "disk", "pressure", "fullspeed", "battery", "charger", "woke", "drivers", "winupdate", "crash" }, "bsod") != 6) bad.Add("Stability counted done with one of its two checks still running");
                foreach (var a in areas) if (FullView.CareRunState(a, new HashSet<string>(), true, "") != 2 || FullView.CareRunState(a, new HashSet<string>(), false, "") != 0) bad.Add(a + ": state before its turn / after the run");
                if (FullView.CareRunState("speed", new HashSet<string> { "disk" }, true, "pressure") != 1 || FullView.CareRunState("storage", new HashSet<string> { "disk" }, true, "pressure") != 0) bad.Add("state of the area being checked / already answered");
                // the tile: an old "couldn't check" never shows while it waits; the colour follows the state, not an old problem
                var failed = new SectionSay.Tile { Id = "devices", Title = "Devices", Failed = true, Line = "Couldn't check" };
                var problem = new SectionSay.Tile { Id = "storage", Title = "Storage", Known = true, Lv = 2, Line = "Space on C: - 1.0 GB free of 380 GB" };
                string st, ln; int lv;
                FullView.CareTileSays(failed, 2, out st, out ln, out lv);
                if (st != L.T("Waiting...") || ln == L.T("Couldn't check") || lv != -1) bad.Add("waiting tile: " + st + " / " + ln + " / " + lv);
                FullView.CareTileSays(problem, 1, out st, out ln, out lv);
                if (st != L.T("Checking...") || lv != -1) bad.Add("tile being checked shows the old problem's colour: " + st + " / " + lv);
                FullView.CareTileSays(failed, 0, out st, out ln, out lv);
                if (ln != L.T("Couldn't check") || lv != -1) bad.Add("a check that failed this run: " + st + " / " + ln);
                FullView.CareTileSays(problem, 0, out st, out ln, out lv);
                if (st != L.T("Problem") || lv != 2) bad.Add("a problem found: " + st + " / " + lv);
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("tray: the tip is cut without splitting a surrogate pair", () =>
            {
                var bad = new List<string>();
                var m = typeof(AppCtx).GetMethod("ClipTip", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (m == null) throw new InvalidOperationException("AppCtx.ClipTip is missing");
                Func<string, string> clip = z => (string)m.Invoke(null, new object[] { z });
                /* an emoji with its high half at index 62: a cut at 63 would leave a lone high surrogate */
                string straddle = new string('a', 62) + "\uD83D\uDE00" + "bc";
                string c1 = clip(straddle);
                if (c1.Length != 62 || char.IsHighSurrogate(c1[c1.Length - 1])) bad.Add("straddling pair: length " + c1.Length);
                if (clip(new string('b', 80)).Length != 63) bad.Add("a plain tip is cut to " + clip(new string('b', 80)).Length + ", want 63");
                string exact = new string('c', 63);
                if (clip(exact) != exact) bad.Add("a 63-char tip changed");
                /* a whole pair ending at index 62 stays */
                if (clip(new string('d', 61) + "\uD83D\uDE00" + "e").Length != 63) bad.Add("a whole pair before the cut was not kept");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("search: a right-click, or a release that didn't start on the row, never opens a result", () =>
            {
                var pal = typeof(FullView).Assembly.GetType("AdeeboMeter.Palette");
                if (pal == null) throw new InvalidOperationException("Palette type not found");
                var opens = pal.GetMethod("Opens", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                if (opens == null) throw new InvalidOperationException("Palette.Opens not found: the list opens rows without checking the button or the press");
                Func<System.Windows.Forms.MouseButtons, int, int, bool> o = (b, press, row) => (bool)opens.Invoke(null, new object[] { b, press, row });
                if (o(System.Windows.Forms.MouseButtons.Right, 2, 2)) throw new InvalidOperationException("a right-click opened a result");
                if (o(System.Windows.Forms.MouseButtons.Left, -1, 2)) throw new InvalidOperationException("a release with no press on the list opened a result");
                if (o(System.Windows.Forms.MouseButtons.Left, 1, 2)) throw new InvalidOperationException("a press on one row released on another opened a result");
                if (!o(System.Windows.Forms.MouseButtons.Left, 2, 2)) throw new InvalidOperationException("a left click on a row no longer opens it");
            });
            T("rounding: a number's decimals are chosen after it is rounded - 9.96 ms reads 10, not 10.0", () =>
            {
                var bad = new List<string>();
                var fl = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                var dd = new[] { typeof(double) };
                Func<Type, string, Type[], object[], string> call = (ty, name, types, args) =>
                {
                    var mi = ty.GetMethod(name, fl, null, types, null);
                    return mi == null ? "(missing " + ty.Name + "." + name + ")" : (string)mi.Invoke(null, args);
                };
                var sites = new Dictionary<string, Func<double, string>>();
                sites["Protocols.Ms"] = v => call(typeof(Protocols), "Ms", dd, new object[] { v });
                sites["Sectors.Ms"] = v => call(typeof(Sectors), "Ms", dd, new object[] { v });
                sites["IspReport.N1"] = v => call(typeof(IspReport), "N1", dd, new object[] { v });
                foreach (var kv in sites)
                {
                    string hi = kv.Value(9.96).Replace(',', '.'), lo = kv.Value(9.94).Replace(',', '.'), ten = kv.Value(10.0).Replace(',', '.');
                    if (!(hi == "10" || hi.StartsWith("10 "))) bad.Add(kv.Key + ": 9.96 reads '" + hi + "'");
                    if (!lo.StartsWith("9.9")) bad.Add(kv.Key + ": 9.94 reads '" + lo + "'");
                    if (!(ten == "10" || ten.StartsWith("10 "))) bad.Add(kv.Key + ": 10 reads '" + ten + "'");
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("sports: a kick-off reminder slept through is still given on wake, once", () =>
            {
                var shown = new List<string>(); var showWas = Alerts.Show; var heldWas = Alerts.HeldWhy; string notesWas = Notes.File;
                Notes.File = "notes-selftest.txt";   /* a raised alert also writes a note: not in the user's own list */
                bool alertsWas = Cfg.Alerts, sportsWas = Cfg.Sports, remindWas = Cfg.KickoffRemind; string teamsWas = Cfg.SportTeams;
                List<Sports.Game> gamesWas; DateTime fetchedWas;
                lock (Sports.k) { gamesWas = Sports.Games; fetchedWas = Sports.FetchedAt; }
                try
                {
                    Cfg.Alerts = true; Cfg.Sports = true; Cfg.KickoffRemind = true; Cfg.SportTeams = "Zzhunt5home"; Alerts.HeldWhy = null;
                    try { File.Delete(Store.PathOf(Notes.File)); } catch (IOException) { } Notes.Reload();
                    Alerts.Show = delegate(string title, string text) { shown.Add(text); };
                    lock (Sports.k)
                    {
                        Sports.Games = new List<Sports.Game> { new Sports.Game { Sport = "football", Home = "Zzhunt5home", Away = "Zzhunt5away", State = "soon", StartUtc = DateTime.UtcNow.AddMinutes(-10) } };
                        Sports.FetchedAt = DateTime.UtcNow;   /* a fresh feed: the tick makes no request */
                    }
                    Sports.ReminderTick(); Sports.ReminderTick();
                    if (shown.Count != 1) throw new InvalidOperationException("a game that started 10 minutes ago raised " + shown.Count + " reminders, want 1");
                }
                finally
                {
                    Alerts.Show = showWas; Alerts.HeldWhy = heldWas; Notes.SaveNow(); Notes.File = notesWas; Notes.Reload(); try { File.Delete(Store.PathOf("notes-selftest.txt")); } catch (IOException) { } Cfg.Alerts = alertsWas; Cfg.Sports = sportsWas; Cfg.KickoffRemind = remindWas; Cfg.SportTeams = teamsWas;
                    lock (Sports.k) { Sports.Games = gamesWas; Sports.FetchedAt = fetchedWas; }
                }
            });
            T("knowledge: a pack being unpacked does not hold up Knowledge.Hold", () =>
            {
                /* Cached is private: reached by name so the test builds before and after the fix */
                var cached = typeof(Knowledge).GetMethod("Cached", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).MakeGenericMethod(typeof(string));
                var started = new System.Threading.ManualResetEvent(false); var release = new System.Threading.ManualResetEvent(false);
                bool hold0 = Knowledge.Hold; bool setterDone = false;
                Func<string> slow = () => { started.Set(); release.WaitOne(10000); return "built"; };
                var builder = new System.Threading.Thread(() => { try { cached.Invoke(null, new object[] { "selftest:slow-" + Guid.NewGuid().ToString("N"), slow }); } catch (Exception) { } });
                builder.IsBackground = true; builder.Start();
                try
                {
                    if (!started.WaitOne(5000)) throw new InvalidOperationException("the build never started");
                    var setter = new System.Threading.Thread(() => { Knowledge.Hold = false; setterDone = true; });
                    setter.IsBackground = true; setter.Start();
                    setter.Join(3000);
                    if (!setterDone) throw new InvalidOperationException("Knowledge.Hold waited for a pack that was still being unpacked");
                }
                finally
                {
                    release.Set(); builder.Join(5000); Knowledge.Hold = hold0;
                }
            });
            T("remote: a cut text never keeps half of an emoji pair", () =>
            {
                /* Remote.Cut is private, so it is called by reflection */
                var m = typeof(Remote).GetMethod("Cut", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                string r = (string)m.Invoke(null, new object[] { "ab\uD83D\uDE00cd", 4 });
                bool lone = false;
                for (int i = 0; i < r.Length; i++)
                {
                    if (char.IsHighSurrogate(r[i]) && (i + 1 >= r.Length || !char.IsLowSurrogate(r[i + 1]))) lone = true;
                    if (char.IsLowSurrogate(r[i]) && (i == 0 || !char.IsHighSurrogate(r[i - 1]))) lone = true;
                }
                if (lone || r != "ab\u2026") throw new InvalidOperationException("a cut text kept half of an emoji pair: " + r);
            });
            T("lan: a short keyword is a whole word (Panasonic and Nassim are not a NAS, Nestor not iot, Ringo not a camera), real NAS and Ring names still match", () =>
            {
                string g;
                var bad = new List<string>();
                if (LabViews.KindOf(new Picks.LanDev { Maker = "Panasonic" }, out g) == "database") bad.Add("Panasonic is a NAS");
                if (LabViews.KindOf(new Picks.LanDev { Name = "Nassim's laptop" }, out g) == "database") bad.Add("Nassim's laptop is a NAS");
                if (LabViews.KindOf(new Picks.LanDev { Name = "Nestor" }, out g) == "iot") bad.Add("Nestor is iot");
                if (LabViews.KindOf(new Picks.LanDev { Name = "Ringo" }, out g) == "camera") bad.Add("Ringo is a camera");
                if (LabViews.KindOf(new Picks.LanDev { Name = "String lights" }, out g) == "camera") bad.Add("String lights is a camera");
                if (LabViews.KindOf(new Picks.LanDev { Name = "honest" }, out g) == "iot") bad.Add("honest is iot");
                if (LabViews.KindOf(new Picks.LanDev { Name = "Office NAS" }, out g) != "database") bad.Add("Office NAS is not a NAS");
                if (LabViews.KindOf(new Picks.LanDev { Name = "My-NAS" }, out g) != "database") bad.Add("My-NAS is not a NAS");
                if (LabViews.KindOf(new Picks.LanDev { Name = "Ring Doorbell" }, out g) != "camera") bad.Add("Ring Doorbell is not a camera");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("time pins: after midnight yesterday's last minute is not shown as now", () =>
            {
                var mi = typeof(FullView).GetMethod("TmDayRow", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                if (mi == null) throw new InvalidOperationException("no day-stamp check for the pinned-minute now row");
                var d = new History.Day(); d.M.Add(new double[] { 86340 }); d.Net.Add("home");
                object[] stale = { d, DateTime.Today.AddDays(-1), DateTime.Today, null, null };
                if (mi.Invoke(null, stale) != null) throw new InvalidOperationException("yesterday's last minute was shown as now");
                object[] fresh = { d, DateTime.Today, DateTime.Today, null, null };
                var row = (double[])mi.Invoke(null, fresh);
                if (row == null || (DateTime)fresh[4] != DateTime.Today.AddSeconds(86340) || (string)fresh[3] != "home") throw new InvalidOperationException("today's last minute was not shown as now");
            });
            T("data: a kept answer is stored after one failed build of the checkup list", () =>
            {
                // the first build of the checkup list throws: the answer must still be kept once it works again
                var wantedF = typeof(ToolMemory).GetField("wanted", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                var defs = Checkups.All();
                var steps = defs[0].Steps;
                try
                {
                    defs[0].Steps = null;
                    wantedF.SetValue(null, null);
                    ToolMemory.Put("disk", new string[] { "t1" }, new List<string[]> { new string[] { "ok" } });
                    defs[0].Steps = steps;
                    ToolMemory.Put("disk", new string[] { "t1" }, new List<string[]> { new string[] { "ok" } });
                    if (ToolMemory.Get("disk", "t1", 60) == null) throw new InvalidOperationException("a kept answer was dropped after one failed build of the checkup list");
                }
                finally { defs[0].Steps = steps; wantedF.SetValue(null, null); ToolMemory.Put("disk", new string[0], new List<string[]> { new[] { "3", "Disk", "not read in this test", "", "w" } }); }   /* no later test reads the odd row */
            });
            T("ping: a run stopped before its first ping says 0 of 0, not 0 of 10", () =>
            {
                /* a run stopped before any ping was sent: the row counts the pings sent, not ten */
                var rows = SysTools.Ping6("::1", new Toolkit.Run { Stop = true });
                if (rows.Count == 0 || !rows[0][2].StartsWith("0 of 0 answered", StringComparison.Ordinal)) throw new InvalidOperationException("a run stopped before any ping says: " + (rows.Count == 0 ? "nothing" : rows[0][2]));
            });
            T("QA 21 Dec round 4: AWK - regex operands, side effects once, number output, truth, uninit, string types, arrays, split, POSIX classes, leftmost-longest, gsub, substr, printf flags, OFMT", () =>
            {
                var bad = new List<string>();
                Func<string, string, string> run = (prog, input) => { var a = new ShellAwk(prog, " ", new List<KeyValuePair<string, string>>()); var o = new StringBuilder(); a.Out = x => o.Append(x); a.Cancelled = () => false; try { a.Run(new List<string> { input }); } catch (FormatException e) { return "ERR " + e.Message; } return o.ToString().TrimEnd('\n'); };
                string[][] cases =
                {
                    new[] { "{print ($2 ~ /2/), ($1 ~ /2/)}", "10 2", "1 0" },   /* BUG-66 */
                    new[] { "{print ($1 !~ /2/)}", "10 2", "1" },
                    new[] { "{a = 1; b[a++]++; print a, b[1], (2 in b)}", "x", "2 1 0" },   /* BUG-67 */
                    new[] { "{i = 1; $(i++) += 5; print i, $0}", "1 2", "2 6 2" },
                    new[] { "BEGIN {i = 1; c[i++] -= 3; print i, c[1]}", "", "2 -3" },
                    new[] { "BEGIN {print (1/3)*3, 0.1+0.2, 1/3, 7}", "", "1 0.3 0.333333 7" },   /* BUG-68 */
                    new[] { "BEGIN {if (\"0\") print \"t\"; else print \"f\"}", "", "t" },   /* BUG-69 */
                    new[] { "{if ($1) print \"t\"; else print \"f\"}", "0", "f" },
                    new[] { "BEGIN {print (x == 0), (x == \"\")}", "", "1 1" },   /* BUG-70 */
                    new[] { "BEGIN {x = \"10\"; y = x; print (y < 2)}", "", "1" },   /* BUG-71 */
                    new[] { "{x = $1; y = x; print (y < 2)}", "10", "0" },
                    new[] { "BEGIN {x = a[\"k\"]; print (\"k\" in a), (\"j\" in a)}", "", "1 0" },   /* BUG-72 */
                    new[] { "BEGIN {n = split(\"abc\", a, \"\"); print n, a[1], a[2], a[3]}", "", "3 a b c" },   /* BUG-73 */
                    new[] { "BEGIN {n = split(\"a,b;c\", a, /(,|;)/); print n, a[1], a[2], a[3]}", "", "3 a b c" },   /* BUG-74 */
                    new[] { "{print ($0 ~ /^[[:alpha:]]+[[:digit:]][[:space:]][[:upper:]][[:lower:]][[:punct:]][[:xdigit:]][[:blank:]][[:alnum:]][[:graph:]][[:print:]]$/)}", "ab1 Xy!f 9~ ", "1" },   /* BUG-75 */
                    new[] { "{gsub(/[^[:alnum:]]/, \"_\"); print}", "a-b c", "a_b_c" },
                    new[] { "BEGIN {match(\"aa\", \"a|aa\"); print RSTART, RLENGTH}", "", "1 2" },   /* BUG-76 */
                    new[] { "BEGIN {s = \"aaa\"; gsub(/a|aa/, \"<&>\", s); print s}", "", "<aa><a>" },
                    new[] { "BEGIN {s = \"abc\"; gsub(/.*/, \"X\", s); t = \"abc\"; gsub(/x*/, \"-\", t); print s, t}", "", "X -a-b-c-" },   /* BUG-77 */
                    new[] { "BEGIN {print substr(\"abcdef\", 1.7, 2), substr(\"abc\", 0, 2)}", "", "ab a" },   /* BUG-78 */
                    new[] { "BEGIN {printf \"%#x %#X %#o\", 42, 42, 8}", "", "0x2a 0X2A 010" },   /* BUG-79 */
                    new[] { "BEGIN {printf \"%.4d|%5.3d|%-5.3d|%.0d|%+.3d\", 42, 7, 7, 0, 5}", "", "0042|  007|007  ||+005" },   /* BUG-80 */
                    new[] { "BEGIN {OFMT = \"%.2f\"; print 1.5; x = 1.5 \"\"; print x; print 3}", "", "1.50\n1.5\n3" },   /* BUG-81 */
                    new[] { "BEGIN {CONVFMT = \"%.3f\"; y = 3.14159 \"\"; print y}", "", "3.142" },
                    new[] { "BEGIN {for (i = 0; i < 3; i++) s += i; print s}", "", "3" },
                };
                foreach (var c in cases) { string r = run(c[0], c[1]); if (r != c[2]) bad.Add(c[0] + " => " + Draw.Trunc(r, 60) + " (want " + c[2] + ")"); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("QA 21 Dec round 5: window - no duplicate accessible buttons after 100 paints, header and banner agree, long live times, chart key sees inner changes", () =>
            {
                var bad = new List<string>(); string was = L.Code;
                var fv = new FullView(null, M); fv.WindowState = System.Windows.Forms.FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); System.Windows.Forms.Application.DoEvents();
                try { L.Use("en"); bad.AddRange(fv.AccTest()); }
                finally { L.Use(was); fv.Close(); fv.Dispose(); }
                try
                {
                    L.Use("en");
                    // QA-004: a PC warning beside the header's line
                    string quiet = Voice.P("All quiet. Nothing to fix - go get coffee.", "All quiet.");
                    if (FullView.HeaderScoped(quiet, 0, false, 0, 1) != "The connection is fine. Your PC is worth a look.") bad.Add("header beside a PC warning: " + FullView.HeaderScoped(quiet, 0, false, 0, 1));
                    if (FullView.HeaderScoped(quiet, 0, false, 0, 0) != null || FullView.HeaderScoped(quiet, 0, false, 0, 3) != null || FullView.HeaderScoped(quiet, 0, true, 0, 2) != null || FullView.HeaderScoped("x", 2, false, 0, 2) != null) bad.Add("header changed with no PC warning, while checking, or over a problem");
                    // QA-005: the banner's event, ended or not
                    var at = new DateTime(2026, 12, 21, 19, 22, 0); DateTime end;
                    var red = new Timeline.Ev { T = at, Lv = 2, Kind = "verdict", Text = "CPU 92%" }; var other = new Timeline.Ev { T = at.AddMinutes(1), Lv = 0, Kind = "vpn", Text = "VPN connected" }; var back = new Timeline.Ev { T = at.AddMinutes(2), Lv = 0, Kind = "verdict", Text = "Recovered." }; var later = new Timeline.Ev { T = at.AddMinutes(9), Lv = 0, Kind = "verdict", Text = "Recovered." };
                    if (FullView.MajorState(new List<Timeline.Ev> { later, back, other, red }, at.AddMilliseconds(40), 0, out end) != 2 || end != at.AddMinutes(2)) bad.Add("a past event's end: " + end);
                    if (FullView.MajorState(new List<Timeline.Ev> { other, red }, at, 2, out end) != 1) bad.Add("an event still going isn't said");
                    if (FullView.MajorState(new List<Timeline.Ev> { other, red }, at, 1, out end) != 0 || FullView.MajorState(new List<Timeline.Ev>(), at, 2, out end) != 0) bad.Add("an end that isn't known was guessed");
                    // QA-006: the window named only when the number and the judged average disagree
                    if (FullView.CpuWindow(46, 71) != "10 s average 71%" || FullView.CpuWindow(78, 45) != "10 s average 45%" || FullView.CpuWindow(70, 75) != "" || FullView.CpuWindow(double.NaN, 75) != "") bad.Add("CPU window: " + FullView.CpuWindow(46, 71) + " / " + FullView.CpuWindow(78, 45) + " / " + FullView.CpuWindow(70, 75));
                    // QA-007
                    if (FullView.CareBarLv(0.6, 2) != -1 || FullView.CareBarLv(0.6, 0) != 0 || FullView.CareBarLv(0.95, 2) != 2 || FullView.CareBarLv(0.85, 0) != 1) bad.Add("PC Care bar colour");
                    // QA-008: the next daily look - after 20 hours while away, or after its own hour
                    var am = new DateTime(2026, 12, 20, 8, 7, 0); var idle = "next check the next time the PC is idle"; string tm = new DateTime(2026, 12, 22, 7, 0, 0).ToString(Draw.Loc("HH:mm"), System.Globalization.CultureInfo.CurrentCulture);
                    if (FullView.CareNext(am, new DateTime(2026, 12, 21, 19, 30, 0), -1) != idle || FullView.CareNext(am, am.AddHours(1), -2) != "" || FullView.CareNext(DateTime.MinValue, am, -1) != idle) bad.Add("next check when it is due");
                    if (FullView.CareNext(am, am.AddHours(1), -1) != "next check: tomorrow " + am.AddHours(20).ToString(Draw.Loc("HH:mm"), System.Globalization.CultureInfo.CurrentCulture) + " or later, while the PC is idle") bad.Add("next check: " + FullView.CareNext(am, am.AddHours(1), -1));
                    if (FullView.CareNext(new DateTime(2026, 12, 21, 7, 5, 0), new DateTime(2026, 12, 21, 9, 0, 0), 7) != "next check: tomorrow " + tm + " or later, while the PC is idle") bad.Add("next check at 7: " + FullView.CareNext(new DateTime(2026, 12, 21, 7, 5, 0), new DateTime(2026, 12, 21, 9, 0, 0), 7));
                    // QA-016, QA-099
                    if (FullView.MyNetWas(new MyNet.View { State = MyNet.State.Observing }) != "" || FullView.MyNetWas(new MyNet.View { State = MyNet.State.Done, Started = DateTime.Today.AddMinutes(5), Ended = DateTime.Today.AddMinutes(6) }) != DateTime.Today.AddMinutes(6).ToString(Draw.Loc("HH:mm"), System.Globalization.CultureInfo.CurrentCulture)) bad.Add("an old snapshot is called now");
                    if (FullView.MyNetWas(new MyNet.View { State = MyNet.State.Done, Started = at, Ended = at }) != at.ToString(Draw.Loc("d MMM HH:mm"), System.Globalization.CultureInfo.CurrentCulture)) bad.Add("another day's snapshot doesn't say its day");
                    string live = FullView.MyNetStatus(new MyNet.View { State = MyNet.State.Observing, Secs = MyNet.Live, Elapsed = 3661 });
                    if (!live.EndsWith("1:01:01", StringComparison.Ordinal) || FullView.Clock3(61) != "1:01" || FullView.Clock3(3599) != "59:59" || FullView.Clock3(90061) != "25:01:01") bad.Add("live time: " + live + ", " + FullView.Clock3(3599) + ", " + FullView.Clock3(90061));
                }
                finally { L.Use(was); }
                // QA-100
                if (FullView.HistKey(new double[] { 1, 2, 9, 3, 1 }) == FullView.HistKey(new double[] { 1, 3, 9, 2, 1 })) bad.Add("the chart key misses an inner change");
                if (FullView.HistKey(new double[] { 1, double.NaN, 3 }) != FullView.HistKey(new double[] { 1, double.NaN, 3 }) || FullView.HistKey(new double[] { 1, double.NaN, 3 }) == FullView.HistKey(new double[] { 1, 0, 3 })) bad.Add("the chart key: the same line twice, or a gap read as 0");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
