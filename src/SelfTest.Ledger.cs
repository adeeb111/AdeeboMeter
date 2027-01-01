// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 20 Dec: the silent history - the event log, major and minor, incidents, the flight recorder, the daily summary, the agent tools
    static partial class SelfTest
    {
        static partial void LedgerTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("history 20 Dec: major and minor, incidents, the internet down 2 minutes", () =>
            {
                var bad = new List<string>(); string keepOff = Cfg.MajorOff;
                Ledger.Testing = true;
                try
                {
                    Ledger.ResetForTest(); Cfg.MajorOff = "";
                    var now = DateTime.Now;
                    var a = Ledger.Record(now.AddMinutes(-3), "wifi", 2, "Wi-Fi dropped", "", true);
                    var b = Ledger.Record(now.AddMinutes(-2), "wifi", 2, "Wi-Fi dropped", "", true);
                    var c = Ledger.Record(now.AddMinutes(-1), "wifi", 2, "Wi-Fi dropped", "", true);
                    if (a.Sev != "" || b.Sev != "") bad.Add("the 1st and 2nd drop are minor, not '" + a.Sev + b.Sev + "'");
                    if (c.Sev != "M" || c.Why != "repeat") bad.Add("the 3rd drop in 7 days is major (repeat), not '" + c.Sev + "/" + c.Why + "'");
                    if (a.Inc == 0 || b.Inc != a.Inc || c.Inc != a.Inc) bad.Add("three drops within 10 minutes are one incident (" + a.Inc + "/" + b.Inc + "/" + c.Inc + ")");
                    if (!(c.Id > b.Id && b.Id > a.Id)) bad.Add("ids only grow");
                    var o = Ledger.OpenNow(); if (o == null || !o.Major || o.Count != 3) bad.Add("the open incident is major with 3 events");
                    var info = Ledger.Record(now, "update", 0, "Windows updated", "KB1", true);
                    if (info.Inc != 0) bad.Add("an update is a record, never part of an incident");
                    var old = Ledger.Record(now.AddHours(-5), "gw", 2, "Router quiet", "", true);
                    if (old.Inc == a.Inc && a.Inc != 0) bad.Add("a reading hours old joins no open incident");
                    Ledger.AgeOpenForTest(11); Ledger.Tick();
                    if (Ledger.OpenNow() != null) bad.Add("10 quiet minutes close the incident");
                    var d = Ledger.Record(DateTime.Now, "gw", 2, "Router quiet", "", true);
                    if (d.Inc == a.Inc || d.Inc == 0) bad.Add("a problem after the close opens a new incident");
                    Ledger.ResetForTest(); var t1 = DateTime.Now; var small = Ledger.Record(t1.AddMinutes(-8), "wifi", 1, "Weak Wi-Fi", "", true); Ledger.Record(t1.AddMinutes(-3), "dns", 2, "Names stopped", "", true); Ledger.Record(t1.AddMinutes(-1), "dns", 0, "Names work again", "", true);
                    DateTime t0; double len; Ledger.Trouble(Ledger.OpenNow(), Ledger.Recent(1), out t0, out len);
                    if (Math.Abs((t0 - t1.AddMinutes(-3)).TotalSeconds) > 2 || Math.Abs(len - 2) > 0.1) bad.Add("a 2-minute outage after a small problem reads as " + len.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " min");
                    // the internet down: major only once it lasted 2 minutes
                    Ledger.ResetForTest();
                    var down = Ledger.Record(DateTime.Now, "inet", 2, "The internet went quiet", "", true);
                    if (down.Sev == "M") bad.Add("internet down is not major at once");
                    Ledger.AgeOpenForTest(3); Ledger.Tick();
                    if (down.Sev != "M" || down.Why != "inet") bad.Add("internet down 3 minutes is major (inet), not '" + down.Sev + "'");
                    // a kind moved to minor stays minor
                    Ledger.ResetForTest(); Cfg.MajorOff = "repeat";
                    for (int i = 0; i < 3; i++) { var x = Ledger.Record(DateTime.Now, "dns", 1, "Slow names", "", true); if (x.Sev == "M") bad.Add("repeat switched to minor still made a major"); }
                    if (Ledger.KindOn("repeat") || !Ledger.KindOn("disk")) bad.Add("KindOn reads MajorOff");
                    // an app online for the first time: shown, not major
                    Ledger.ResetForTest(); Cfg.MajorOff = "";
                    var app = Ledger.Record(DateTime.Now, "app", 1, "New: app.exe went online", "", false);
                    if (app.Sev != "n") bad.Add("an app's first time online is shown ('n'), not '" + app.Sev + "'");
                    // the line format reads back
                    var back = Ledger.ParseE(Ledger.LineE(new Ledger.E { Id = 42, T = new DateTime(2026, 12, 20, 19, 42, 5), Lv = 2, Kind = "inet", Sev = "M", Why = "inet", Inc = 40, Text = "Down, with a comma" }));
                    if (back == null || back.Id != 42 || back.Sev != "M" || back.Inc != 40 || back.Text != "Down, with a comma") bad.Add("an event line doesn't read back");
                }
                finally { Ledger.ResetForTest(); Ledger.Testing = false; Cfg.MajorOff = keepOff; }
                if (Alerts.Balloon("inet") || Alerts.Balloon("watch|x") || !Alerts.Balloon("broker") || !Alerts.Balloon("kickoff|123")) bad.Add("only the broker and kickoff reminders are balloons");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("history 20 Dec: the daily summary says what changed, not numbers moving", () =>
            {
                var bad = new List<string>(); Daily.Testing = true;
                try
                {
                    Daily.ResetForTest();
                    var first = Daily.Note("startup", new List<string[]> { new[] { "0", "OneDrive", "on" }, new[] { "-1", "Section", "" } });
                    if (first.Count != 0) bad.Add("the first day is the baseline: " + string.Join(" | ", first));
                    var second = Daily.Note("startup", new List<string[]> { new[] { "0", "OneDrive", "on" }, new[] { "1", "Updater.exe", "on" } });
                    if (!second.Any(s => s.StartsWith("M New: Updater.exe", StringComparison.Ordinal))) bad.Add("a new startup item is major: " + string.Join(" | ", second));
                    var gone = Daily.Note("startup", new List<string[]> { new[] { "1", "Updater.exe", "on" } });
                    if (!gone.Any(s => s == "Gone: OneDrive")) bad.Add("a startup item gone is said: " + string.Join(" | ", gone));
                    Daily.Note("drives", new List<string[]> { new[] { "0", "Disk C:", "50% full (100 GB free)" } });
                    var moved = Daily.Note("drives", new List<string[]> { new[] { "0", "Disk C:", "51% full (98.5 GB free)" } });
                    if (moved.Count != 0) bad.Add("a number moving is a trend, not an event: " + string.Join(" | ", moved));
                    Daily.Note("sec:firewall", new List<string[]> { new[] { "0", "Firewall", "On" } });
                    var off = Daily.Note("sec:firewall", new List<string[]> { new[] { "2", "Firewall", "Off" } });
                    if (!off.Any(s => s.StartsWith("M Firewall: On -> Off", StringComparison.Ordinal))) bad.Add("security turned off is major: " + string.Join(" | ", off));
                    var t = DateTime.Today; Func<int, long, string[]> r = (ago, free) => new[] { t.AddDays(-ago).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), "Disk C:", free.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                    int left = Daily.DaysLeft(new List<string[]> { r(5, 10L << 30), r(2, 7L << 30) }, 5L << 30);
                    if (left != 5) bad.Add("10 GB to 5 GB in 5 days is full in 5 days, not " + left);
                    if (Daily.DaysLeft(new List<string[]> { r(5, 10L << 30) }, 11L << 30) != -1) bad.Add("growing free space has no full date");
                    if (Daily.DaysLeft(new List<string[]> { r(1, 10L << 30) }, 5L << 30) != -1) bad.Add("one day is not a trend");
                }
                finally { Daily.ResetForTest(); Daily.Testing = false; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("history 20 Dec: a battery, disk or memory swapped starts its own history", () =>
            {
                var bad = new List<string>(); Parts.Testing = true;
                try
                {
                    string d0 = DateTime.Today.AddDays(-200).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                    Func<string, string, string, string[]> W = (k, id, nm) => new[] { k, id, nm, d0 };
                    var was = new List<string[]> { W("battery", "SN1|50000", "Old battery"), W("disk", "D1", "Samsung SSD"), W("memory", "16GB|A+B", "16 GB of memory") };
                    Func<string, double, Parts.P> B = (id, w) => new Parts.P { Kind = "battery", Id = id, Name = "Battery", Wear = w };
                    Func<string, string, string, Parts.P> Dk = (id, nm, h) => new Parts.P { Kind = "disk", Id = id, Name = nm, Health = h };
                    var mem = new Parts.P { Kind = "memory", Id = "16GB|A+B", Name = "16 GB of memory" };
                    var first = Parts.Compare(new List<Parts.P> { B("SN1|50000", 10), Dk("D1", "Samsung SSD", "healthy"), mem }, new List<string[]>(), new List<string[]>(), false);
                    if (first.Count != 0) bad.Add("the first look says nothing: " + string.Join(" | ", first));
                    var same = Parts.Compare(new List<Parts.P> { B("SN1|50000", 41), Dk("D1", "Samsung SSD", "healthy"), mem }, was, new List<string[]>(), false);
                    if (same.Count != 0) bad.Add("the same parts say nothing: " + string.Join(" | ", same));
                    var swap = Parts.Compare(new List<Parts.P> { B("SN9|52000", 2), Dk("D2", "WD SSD", "healthy"), new Parts.P { Kind = "memory", Id = "32GB|C+D", Name = "32 GB of memory" } }, was, new List<string[]>(), false);
                    if (!swap.Any(s => s.StartsWith("Battery replaced", StringComparison.Ordinal))) bad.Add("a new battery serial is a replaced battery: " + string.Join(" | ", swap));
                    if (!swap.Any(s => s == "Disk replaced: Samsung SSD -> WD SSD")) bad.Add("a disk swapped: " + string.Join(" | ", swap));
                    if (!swap.Any(s => s.StartsWith("Memory changed - now 32 GB", StringComparison.Ordinal))) bad.Add("memory changed: " + string.Join(" | ", swap));
                    var none = Parts.Compare(new List<Parts.P> { Dk("D1", "Samsung SSD", "healthy") }, was, new List<string[]>(), false);
                    if (none.Any(s => s.Contains("Battery") || s.Contains("Memory"))) bad.Add("a battery or memory not read today is not 'removed': " + string.Join(" | ", none));
                    string old = DateTime.Today.AddDays(-60).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                    var wear = Parts.Compare(new List<Parts.P> { B("SN1|50000", 30), Dk("D1", "Samsung SSD", "warning"), mem }, was, new List<string[]> { new[] { old, "SN1|50000", "wear", "18" }, new[] { old, "D1", "health", "healthy" } }, false);
                    if (!wear.Any(s => s.StartsWith("Battery wear rose from 18% to 30%", StringComparison.Ordinal))) bad.Add("battery wear rising 12 points in 60 days: " + string.Join(" | ", wear));
                    if (!wear.Any(s => s.StartsWith("M Disk health turned warning", StringComparison.Ordinal))) bad.Add("a disk no longer healthy is major: " + string.Join(" | ", wear));
                    var newBat = Parts.Compare(new List<Parts.P> { B("SN9|52000", 3) }, was, new List<string[]> { new[] { old, "SN1|50000", "wear", "18" } }, false);
                    if (newBat.Any(s => s.Contains("wear rose"))) bad.Add("the old battery's wear is not the new one's trend");
                }
                finally { Parts.Testing = false; }
                if (Parts.PartOf("charger") != "battery" || Parts.PartOf("wifi") != "") bad.Add("event kinds to parts");
                if (NetProfile.KindOf(6000, 2000, 1000, 25, true) != "home" || NetProfile.KindOf(4000, 0, 3600, 18, false) != "office" || NetProfile.KindOf(200, 0, 50, 1, false) != "public") bad.Add("network kinds: home / office / public");
                var day = new History.Day(); var r1 = new double[History.Cols]; for (int i = 0; i < r1.Length; i++) r1[i] = double.NaN; r1[0] = 3600; r1[1] = 0; r1[5] = 3; r1[6] = 20; r1[11] = 0;
                var r2 = (double[])r1.Clone(); r2[1] = 2; r2[6] = 900; r2[11] = 50;
                day.M.Add(r1); day.Net.Add("aa-bb"); day.M.Add(r2); day.Net.Add("aa-bb"); day.M.Add(r1); day.Net.Add("offline");
                var pl = Passport.DayLines(new DateTime(2026, 12, 20), day);
                if (pl.Count != 1 || !pl[0].StartsWith("2026-12-20,aa-bb,2,3,", StringComparison.Ordinal) || pl[0].Split(',')[7] != "1") bad.Add("passport line: " + string.Join(" | ", pl));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("history 21 Dec: program sessions, a game's line, memory that keeps growing", () =>
            {
                var bad = new List<string>(); AppTrack.Testing = true; AppTrack.ResetForTest();
                try
                {
                    var t0 = new DateTime(2026, 12, 21, 18, 0, 0);
                    Func<string, double, double, AppStat> A = (n, cpu, mb) => new AppStat { Name = n, Cpu = cpu, Mem = (long)(mb * 1048576), Pid = 100 };
                    // a quiet program is not followed; a busy one is; a game always is
                    AppTrack.Minute(new List<AppStat> { A("notepad", 0, 20), A("cs2", 1, 100), A("chrome", 2, 300) }, t0, "Home", null, null);
                    for (int s = 0; s < 22; s++) AppTrack.Second(null, 4, s == 15 ? 250 : s == 18 ? double.NaN : 30, true, 70, s < 3 ? 99 : 40);
                    for (int i = 1; i <= 130; i++) AppTrack.Minute(new List<AppStat> { A("notepad", 0, 20), A("cs2", 30, 2000), A("chrome", 3, 300 + 5 * i), A("OneDrive", 12, 50) }, t0.AddMinutes(i), "Home", null, null);
                    AppTrack.Minute(new List<AppStat> { A("chrome", 3, 960) }, t0.AddMinutes(131), "Home", null, null);
                    var game = AppTrack.TestLines.FirstOrDefault(l => !l.StartsWith("NOTE", StringComparison.Ordinal) && l.Split(',')[2] == "cs2");
                    if (game == null) bad.Add("the game's session wasn't written: " + string.Join(" | ", AppTrack.TestLines));
                    else
                    {
                        var c = game.Split(',');
                        if (c.Length != AppTrack.Header.Split(',').Length) bad.Add("columns: " + c.Length);
                        if (c[3] != "game" || c[5] != "131") bad.Add("kind and minutes: " + c[3] + " " + c[5]);
                        if (c[15] != "2") bad.Add("lag spikes (one slow, one lost): " + c[15]);
                        if (c[14] != "4.5") bad.Add("loss 1 of 22: " + c[14]);
                        if (c[16] != "3") bad.Add("CPU flat out 3 s: " + c[16]);
                        if (!c[21].Contains("OneDrive")) bad.Add("the busiest other program: " + c[21]);
                        if (c[23] != "Home") bad.Add("network: " + c[23]);
                    }
                    if (AppTrack.TestLines.Any(l => l.Split(',').Length > 2 && l.Split(',')[2] == "notepad")) bad.Add("a quiet program was followed");
                    if (AppTrack.TestLines.Count(l => l.StartsWith("NOTE chrome kept growing", StringComparison.Ordinal)) != 1) bad.Add("chrome growing 300 -> 950 MB over 2 h is noted once, while it runs: " + string.Join(" | ", AppTrack.TestLines.Where(l => l.StartsWith("NOTE", StringComparison.Ordinal))));
                    if (AppTrack.Busy() != "") bad.Add("the game ended - not busy: " + AppTrack.Busy());
                }
                finally { AppTrack.Testing = false; AppTrack.ResetForTest(); }
                // folder growth: grew steadily, a cache cleaned and back
                var series = new Dictionary<string, List<Tuple<string, long>>>();
                series["C:\\Users\\a\\Videos"] = new List<Tuple<string, long>> { Tuple.Create("2026-07-01", 10L << 30), Tuple.Create("2026-08-01", 12L << 30), Tuple.Create("2026-09-01", 15L << 30), Tuple.Create("2026-10-01", 19L << 30) };
                series["C:\\Users\\a\\AppData\\Local\\Google\\Chrome\\User Data\\Default\\Cache"] = new List<Tuple<string, long>> { Tuple.Create("2026-07-01", 2L << 30), Tuple.Create("2026-08-01", 100L << 20), Tuple.Create("2026-09-01", 1900L << 20) };
                var gr = FolderGrowth.Summarise(series);
                var v = gr.First(x => x.Path.EndsWith("Videos", StringComparison.Ordinal)); if (v.Rises != 3 || v.Delta != 9L << 30 || v.Cache) bad.Add("videos grew steadily: rises " + v.Rises);
                var ca = gr.First(x => x.Path.EndsWith("Cache", StringComparison.Ordinal)); if (!ca.Cache || !ca.Regrew) bad.Add("the cache came back after cleaning");
                // hardware: a driver updated, a USB device new and one gone, a screen's mode; the first look says nothing
                HwEvents.Testing = true;
                try
                {
                    var was = new List<string[]> { new[] { "usb", "Logitech Webcam", "Image" }, new[] { "usb", "Jabra Headset", "MEDIA" }, new[] { "screen", "NVIDIA RTX", "2560x1440@144" }, new[] { "driver", "Intel Wi-Fi 6E", "23.10.0.8" } };
                    var now = new List<string[]> { new[] { "usb", "Logitech Webcam", "Image" }, new[] { "usb", "Xbox Controller", "HIDClass" }, new[] { "screen", "NVIDIA RTX", "2560x1440@60" }, new[] { "driver", "Intel Wi-Fi 6E", "23.20.0.4" } };
                    var said = HwEvents.Compare(now, was);
                    foreach (var want in new[] { "New USB device: Xbox Controller", "USB device gone: Jabra Headset", "Screen changed: NVIDIA RTX 2560x1440@144 -> 2560x1440@60", "Driver updated: Intel Wi-Fi 6E 23.10.0.8 -> 23.20.0.4" })
                        if (!said.Contains(want)) bad.Add("hardware: missing '" + want + "' in " + string.Join(" | ", said));
                    if (said.Count != 4) bad.Add("hardware: only what changed: " + string.Join(" | ", said));
                    if (HwEvents.Compare(now, new List<string[]>()).Count != 0) bad.Add("hardware: the first look says nothing");
                    if (HwEvents.Compare(now.Where(r => r[0] != "usb").ToList(), was).Any(s => s.Contains("USB"))) bad.Add("hardware: USB not read today is not 'gone'");
                }
                finally { HwEvents.Testing = false; }
                // the keep settings: the choices Settings offers are the ones the settings file accepts
                if (!Keep.RecordMonths.Contains(Cfg.KeepRecords) || !Keep.ProgramMonths.Contains(Cfg.KeepPrograms) || !Keep.CapMbs.Contains(Cfg.HistCapMb)) bad.Add("keep defaults outside their choices");
                if (Keep.Sizes().All < 0) bad.Add("sizes");
                // AI & Agents: where the view shows it, with or without an AI app
                var wasFound = AiApps.TestFound; string wasHid = Cfg.HiddenSecs; Cfg.HiddenSecs = "";   /* as in Everything */
                try
                {
                    AiApps.TestFound = new string[0]; if (!FullView.NavBar().Contains("ai") && !FullView.NavMore().Contains("ai")) bad.Add("AI & Agents must show without an AI app too (21 Dec)");
                    AiApps.TestFound = new[] { "Ollama" }; if (!FullView.NavBar().Contains("ai") && !FullView.NavMore().Contains("ai")) bad.Add("AI & Agents missing with Ollama found");
                }
                finally { AiApps.TestFound = wasFound; Cfg.HiddenSecs = wasHid; }
                if (AiApps.Pretty("ollama_llama_server") != "Ollama" || AiApps.Pretty("lms") != "LM Studio") bad.Add("AI app names");
                foreach (var tool in Memory2.Tools) { var r = Memory.Answer(tool, new Dictionary<string, object> { { "app", "chrome" } }); if (!r.Item1 || !r.Item2.StartsWith("{", StringComparison.Ordinal)) bad.Add(tool + ": " + r.Item2); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("ai agents 21 Dec: instances, reused pids, sleep, probes off, bounded tokens, readiness, verify, coverage, cursors", () =>
            {
                var bad = new List<string>();
                Func<int, int, long, string, string, string, Agents.Proc> P = (pid, par, born, n, path, cmd) => new Agents.Proc { Pid = pid, Parent = par, Born = born, Name = n, Path = path, Cmd = cmd };
                var ps = new List<Agents.Proc> { P(1, 0, 1, "explorer.exe", "", ""), P(10, 1, 100, "claude.exe", @"C:\Users\a\.local\bin\claude.exe", ""), P(11, 10, 110, "bash.exe", "", ""), P(12, 11, 120, "git.exe", "", ""),
                    P(20, 1, 200, "ollama app.exe", "", ""), P(21, 20, 210, "ollama.exe", "", ""), P(22, 21, 220, "ollama_llama_server.exe", "", ""),
                    P(30, 1, 300, "claude.exe", @"C:\Users\a\AppData\\Local\\AnthropicClaude\\app-1\\claude.exe", ""), P(31, 30, 310, "claude.exe", @"C:\Users\a\AppData\\Local\\AnthropicClaude\\app-1\\claude.exe", ""),
                    P(40, 1, 400, "node.exe", "", "node C:\\npm\\node_modules\\@openai/codex/bin/codex.js"), P(41, 40, 410, "node.exe", "", "node worker.js"), P(50, 1, 500, "node.exe", "", "node server.js"), P(60, 10, 600, "codex.exe", "", ""),
                    P(70, 1, 700, "claude.exe", @"C:\Users\a\.local\bin\claude.exe", ""), P(71, 70, 710, "node.exe", "", "node x"),
                    P(80, 10, 50, "notepad.exe", "", "") };   /* 80: its pid's parent is 10, but it started before 10 did - a reused id, not Claude Code's */
                var gr = Agents.Group(ps);
                Func<string, string> Ids = n => string.Join(" | ", gr.Where(g => g.Agent == n).OrderBy(g => g.RootBorn).Select(g => string.Join(",", g.Pids.OrderBy(i => i))));
                if (Ids("Claude Code") != "10,11,12 | 70,71") bad.Add("two Claude Code instances, each with its own family: " + Ids("Claude Code"));
                if (Ids("Ollama") != "20,21,22") bad.Add("Ollama: " + Ids("Ollama"));
                if (Ids("Claude app") != "30,31") bad.Add("Claude app: " + Ids("Claude app"));
                if (Ids("Codex") != "40,41 | 60") bad.Add("Codex by its command line (40), and Codex started from Claude Code stays its own (60): " + Ids("Codex"));   /* 21 Dec (Adeeb): Project ONE taken out of the list */
                if (gr.Any(g => g.Pids.Contains(50) || g.Pids.Contains(1) || g.Pids.Contains(80))) bad.Add("an unknown node, explorer or a reused pid is no agent's");
                var names = Agents.Names(gr); var cc = gr.Where(g => g.Agent == "Claude Code").OrderBy(g => g.RootBorn).Select(g => names[g.RootKey]).ToList();
                if (string.Join(",", cc) != "Claude Code #1,Claude Code #2" || names[gr.First(g => g.Agent == "Ollama").RootKey] != "Ollama") bad.Add("names: " + string.Join(",", cc));
                if (P(5, 1, 100, "a", "", "").Key == P(5, 1, 200, "a", "", "").Key) bad.Add("a reused pid must not share a cache key");
                // sessions: one per instance; a gap over 5 minutes (sleep) ends one ("paused") instead of counting the hours; probes only when asked
                bool probe = Cfg.AiProbe; Agents.Testing = true; Agents.ResetForTest(); Days.Testing = true; Days.ResetForTest();
                try
                {
                    var t0 = DateTime.Now.AddHours(-10); var g1 = gr.First(g => g.Agent == "Claude Code" && g.RootBorn == 100); var g2 = gr.First(g => g.Agent == "Claude Code" && g.RootBorn == 700);
                    Func<Agents.Grp, Agents.A> A = g => new Agents.A { Agent = g.Agent, Name = names[g.RootKey], Key = g.RootKey, Status = "working", Cpu = 20, MemMb = 400, Procs = g.Pids.Count };
                    Cfg.AiProbe = false;
                    Agents.TrackForTest(A(g1), g1, t0); Agents.TrackForTest(A(g2), g2, t0); Agents.TrackForTest(A(g1), g1, t0.AddMinutes(1)); Agents.TrackForTest(A(g2), g2, t0.AddMinutes(1));
                    if (Agents.OpenCount != 2) bad.Add("two instances, two sessions: " + Agents.OpenCount);
                    if (Agents.Probes != 0) bad.Add("no AI service probe with Check AI services off");
                    Agents.TrackForTest(A(g1), g1, t0.AddHours(8));   /* the PC slept 8 hours */
                    if (!Agents.TestLines.Any(l => l.Contains(",paused,"))) bad.Add("a session across sleep ends as paused: " + string.Join(" | ", Agents.TestLines));
                    var day = Days.Since(DateTime.Today).Where(x => x.Item2 == "Claude Code").Sum(x => x.Item3.Minutes);
                    if (day > 10) bad.Add("sleep counted as agent time: " + day + " min");
                    Cfg.AiProbe = true; Agents.TrackForTest(A(g2), g2, t0.AddMinutes(2)); if (Agents.Probes != 1) bad.Add("a probe with Check AI services on: " + Agents.Probes);
                    Agents.CrashForTest("OpenClaw", t0); Agents.CrashForTest("OpenClaw", t0.AddMinutes(5)); Agents.CrashForTest("OpenClaw", t0.AddMinutes(9));
                    if (!Agents.TestSaid.Any(s => s.StartsWith("OpenClaw crashed 3 times in an hour", StringComparison.Ordinal))) bad.Add("crash loop: " + string.Join(" | ", Agents.TestSaid));
                }
                finally { Cfg.AiProbe = probe; Agents.Testing = false; Agents.ResetForTest(); Days.Testing = false; Days.ResetForTest(); }
                // Watch AI agents off: nothing read
                bool watch = Cfg.AgentWatch; try { Cfg.AgentWatch = false; Agents.Tick(null); if (!Agents.Current.Off || Agents.Current.List.Count != 0) bad.Add("Watch AI agents off still reads"); } finally { Cfg.AgentWatch = watch; }
                // tokens: one record at a time, a record over 1 MB skipped (and the reading goes on), the budget stops at a whole line
                var tb = new System.Text.StringBuilder(); tb.Append("{\"a\":1}\n"); tb.Append('x', AgentTokens.LineCap + 10); tb.Append("\n"); tb.Append("{\"b\":2}\n{\"c\":3}");
                var bytes = System.Text.Encoding.UTF8.GetBytes(tb.ToString()); var got = new List<string>(); int skipped0 = AgentTokens.Skipped;
                long end; using (var ms = new System.IO.MemoryStream(bytes)) end = AgentTokens.Lines(ms, 0, bytes.Length, l => got.Add(l));
                if (string.Join("|", got) != "{\"a\":1}|{\"b\":2}" || AgentTokens.Skipped != skipped0 + 1) bad.Add("lines: " + string.Join("|", got.Select(l => l.Length > 20 ? l.Substring(0, 20) : l)) + " skipped " + (AgentTokens.Skipped - skipped0));
                if (end != bytes.Length - "{\"c\":3}".Length) bad.Add("the unfinished last record waits: ended at " + end + " of " + bytes.Length);
                long half; got.Clear(); using (var ms = new System.IO.MemoryStream(bytes)) half = AgentTokens.Lines(ms, 0, 20, l => got.Add(l));
                if (got.Count != 1 || half != 8) bad.Add("a budget stops after a whole line: " + got.Count + " / " + half);
                var cl = AgentTokens.Claude(new[] { "{\"timestamp\":\"2026-12-20T15:00:00Z\",\"message\":{\"id\":\"msg_A1\",\"usage\":{\"input_tokens\":10,\"cache_creation_input_tokens\":100,\"cache_read_input_tokens\":5000,\"output_tokens\":40}}}",
                    "{\"timestamp\":\"2026-12-20T15:00:01Z\",\"message\":{\"id\":\"msg_A1\",\"usage\":{\"input_tokens\":10,\"cache_creation_input_tokens\":100,\"cache_read_input_tokens\":5000,\"output_tokens\":40}}}",
                    "{\"timestamp\":\"2026-12-20T16:00:00Z\",\"message\":{\"id\":\"msg_B2\",\"usage\":{\"input_tokens\":5,\"output_tokens\":7}}}", "{\"type\":\"user\",\"message\":\"secret prompt\"}" });
                var cs = cl.Values.Aggregate(new double[3], (s, v) => new[] { s[0] + v[0], s[1] + v[1], s[2] + v[2] });
                if (cs[0] != 115 || cs[1] != 47 || cs[2] != 5000) bad.Add("Claude Code tokens: " + string.Join("/", cs));
                double pi = 0, po = 0, pc = 0;
                var cx = AgentTokens.Codex(new[] { "{\"timestamp\":\"2026-12-20T10:00:00Z\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":1000,\"cached_input_tokens\":400,\"output_tokens\":100}}}}",
                    "{\"timestamp\":\"2026-12-20T10:05:00Z\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":1500,\"cached_input_tokens\":600,\"output_tokens\":180}}}}" }, ref pi, ref po, ref pc);
                var xs = cx.Values.Aggregate(new double[3], (s, v) => new[] { s[0] + v[0], s[1] + v[1], s[2] + v[2] });
                if (xs[0] != 900 || xs[1] != 180 || xs[2] != 600) bad.Add("Codex tokens: " + string.Join("/", xs));
                if (AiCost.Parse("Claude Max 200, ChatGPT Plus: $20.50, junk") != "Claude Max|200;ChatGPT Plus|20.5") bad.Add("plans: " + AiCost.Parse("Claude Max 200, ChatGPT Plus: $20.50, junk"));
                var mdl = new List<AgentLab.Model> { new AgentLab.Model { Name = "a", Mb = 4700 }, new AgentLab.Model { Name = "b", Mb = 6500 }, new AgentLab.Model { Name = "c", Mb = 9000 }, new AgentLab.Model { Name = "d", Mb = 19000 } };
                AgentLab.Fit(mdl, 8192, 8192, 16384);
                if (string.Join(",", mdl.Select(m => m.Fit)) != "gpu,tight,partly,no") bad.Add("fit: " + string.Join(",", mdl.Select(m => m.Fit)));
                // readiness: CPU flat out and memory gone -> wait (never "one worker is fine"); a measure missing -> unknown
                var full = new AgentDoor.In { Cpu = 100, RamFree = 0.4, Cores = 8 };
                var w1 = AgentDoor.Decide("tests", double.NaN, 1, full); if ((string)w1["verdict"] != "wait" || (double)w1["workers"] != 0) bad.Add("tests at 100% CPU: " + w1["verdict"]);
                if ((string)AgentDoor.Decide("coding_agent", double.NaN, double.NaN, full)["verdict"] != "wait") bad.Add("an agent with 0.4 GB free");
                if ((string)AgentDoor.Decide("tests", double.NaN, 4, new AgentDoor.In { Cores = 8 })["verdict"] != "unknown") bad.Add("tests with nothing measured must be unknown");
                if ((string)AgentDoor.Decide("local_model", 4, double.NaN, new AgentDoor.In { Cores = 8 })["verdict"] != "unknown") bad.Add("a model with no memory known must be unknown");
                var ok = AgentDoor.Decide("tests", double.NaN, 4, new AgentDoor.In { Cpu = 10, RamFree = 16, Cores = 8 }); if ((string)ok["verdict"] != "ready") bad.Add("4 tests on a quiet PC: " + ok["verdict"]);
                if (AgentDoor.CanIStart("dance", double.NaN, double.NaN, null).Item1) bad.Add("an unknown work kind");
                // verify: 4 points of loss matter, 4 of CPU don't; a goal decides alone and a missing goal measure is inconclusive
                var b0 = new Dictionary<string, double> { { "internet_lost_pct", 4 }, { "cpu_pct", 50 }, { "memory_free_gb", 4 } }; var b1 = new Dictionary<string, double> { { "internet_lost_pct", 0 }, { "cpu_pct", 46 }, { "memory_free_gb", 4 } };
                if ((string)AgentDoor.Verify(b0, b1, DateTime.Now, DateTime.Now)["verdict"] != "improved") bad.Add("loss 4 -> 0 is improved");
                if ((string)AgentDoor.Verify(b1, b0, DateTime.Now, DateTime.Now)["verdict"] != "degraded") bad.Add("loss 0 -> 4 is degraded");
                if ((string)AgentDoor.Verify(b0, b1, DateTime.Now, DateTime.Now, "cpu_pct")["verdict"] != "unchanged") bad.Add("with goal cpu_pct, a loss change doesn't count");
                if ((string)AgentDoor.Verify(b0, b1, DateTime.Now, DateTime.Now, "dns_ms")["verdict"] != "inconclusive") bad.Add("a goal not measured is inconclusive");
                // coverage: 60 minutes asked, 20 missing in the middle
                var from = new DateTime(2026, 12, 20, 10, 0, 0); var have = new HashSet<long>(); for (int i = 0; i < 60; i++) if (i < 20 || i >= 40) { have.Add(from.AddMinutes(i).Ticks / TimeSpan.TicksPerMinute); have.Add(from.AddMinutes(i).AddSeconds(30).Ticks / TimeSpan.TicksPerMinute); }
                var cov = Proof.CoverageOf(have, from, from.AddMinutes(60));
                if ((double)cov["recorded_minutes"] != 40 || (double)cov["gap_minutes"] != 20 || (double)cov["longest_gap_minutes"] != 20 || (string)cov["conclusion"] != "partial_evidence") bad.Add("coverage: " + Json.Write(cov));
                // cursors: each caller's changes are against its own earlier answer
                Func<double, Dictionary<string, object>> St = c => new Dictionary<string, object> { { "verdict", "Looks free." }, { "cpu_pct", c }, { "evidence", "x" }, { "gpu_memory_total_mb", 1.0 } };
                var ca = (string)AgentDoor.Shape(St(10), "compact", "")["cursor"]; var cb = (string)AgentDoor.Shape(St(55), "compact", "")["cursor"];
                var againA = AgentDoor.Shape(St(55), "compact", ca); var againB = AgentDoor.Shape(St(55), "compact", cb);
                Func<Dictionary<string, object>, string> Ch = d => d.ContainsKey("changed_since_cursor") && d["changed_since_cursor"] is List<object> ? string.Join(",", ((List<object>)d["changed_since_cursor"]).Cast<string>()) : "?";
                if (Ch(againA) != "cpu_pct" || Ch(againB) != "") bad.Add("cursors: A sees " + Ch(againA) + ", B sees " + Ch(againB));
                if (againA.ContainsKey("evidence") || againA.ContainsKey("gpu_memory_total_mb")) bad.Add("compact keeps only the short keys");
                if (!(AgentDoor.Shape(St(1), "compact", "nope")["changed_since_cursor"] is string)) bad.Add("an unknown cursor says so");
                // what moved together
                if (Proof.Moved("internet_ms", 20, 26) != 0 || Proof.Moved("internet_ms", 20, 340) <= 0 || Proof.Moved("cpu_pct", 24, 29) != 0) bad.Add("moved vs noise");
                Func<string, double, double, Tuple<string, double, double, double>> Mv = (k, b, d) => Tuple.Create(k, b, d, Proof.Moved(k, b, d));
                var own = new[] { Mv("internet_ms", 18, 340), Mv("up_mbps", 2, 48), Mv("router_ms", 2, 3) }.ToDictionary(z => z.Item1, z => z);
                if (!Proof.Probable(own.Values.Where(z => z.Item4 > 0).OrderByDescending(z => z.Item4).Select(z => z.Item1).ToList(), own, false, 500, 50).StartsWith("Your own traffic", StringComparison.Ordinal)) bad.Add("own traffic reading");
                if (!Proof.Probable(new List<string> { "internet_ms", "up_mbps" }, own).StartsWith("Maybe your own traffic", StringComparison.Ordinal)) bad.Add("without a speed test it's only a maybe");
                if (!Proof.Probable(new List<string> { "internet_ms", "up_mbps" }, own, false, 900, 900).StartsWith("Beyond your router", StringComparison.Ordinal)) bad.Add("48 of 900 Mbps fills nothing");
                var home = new[] { Mv("internet_ms", 18, 300), Mv("router_ms", 2, 180) }.ToDictionary(z => z.Item1, z => z);
                if (!Proof.Probable(home.Values.Where(z => z.Item4 > 0).Select(z => z.Item1).ToList(), home).StartsWith("Inside your home", StringComparison.Ordinal)) bad.Add("inside the home reading");
                var withCov = Proof.WithCoverage("events_since", new Dictionary<string, object> { { "hours", 2.0 } }, "{\"events\":[]}");
                if (!withCov.Contains("\"coverage\"") || !withCov.Contains("\"by_kind\"")) bad.Add("coverage on events_since: " + withCov);
                foreach (var tool in new[] { "anomalies", "coverage" }) { var r = Memory.Answer(tool, new Dictionary<string, object>()); if (!r.Item1) bad.Add(tool + ": " + r.Item2); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // 21 Dec (Adeeb: "I've three separate plans, how do you count that ... let them write the plan name and price")
            T("ai plans 21 Dec: three plans, one nobody has heard of, read back; per day; split onto agents; old settings; the editor; ai_cost", () =>
            {
                var bad = new List<string>(); string was = Cfg.AiPlans;
                try
                {
                    var three = new List<AiCost.Plan> { new AiCost.Plan { Name = "Claude Max", Month = 200, Covers = new List<string> { "Claude Code", "Claude app" } }, new AiCost.Plan { Name = "ChatGPT Plus", Month = 20 }, new AiCost.Plan { Name = "Zorblax 50% | team; A,B", Month = 35.5, Covers = new List<string> { "Codex" } } };
                    string set = AiCost.Write(three); var back = AiCost.Read(set);
                    if (back.Count != 3 || back[2].Name != "Zorblax 50% | team; A,B" || back[2].Month != 35.5 || string.Join(",", back[0].Covers) != "Claude Code,Claude app" || back[1].Covers.Count != 0 || string.Join(",", back[2].Covers) != "Codex") bad.Add("round trip: " + set);
                    if (AiCost.Write(back) != set) bad.Add("written twice differently: " + AiCost.Write(back));
                    if (AiCost.Load(set) != set) bad.Add("the saved setting changes when read: " + AiCost.Load(set));
                    Cfg.AiPlans = set; if (Math.Abs(AiCost.PerDay() - 255.5 * 12 / 365) > 1e-9) bad.Add("per day: " + AiCost.PerDay());
                    // old settings: "name|price" and free text still read; 25 plans keep 20
                    var old = AiCost.Read(AiCost.Load("Claude Max|200;ChatGPT Plus|20.5"));
                    if (old.Count != 2 || old[1].Name != "ChatGPT Plus" || old[1].Month != 20.5 || old.Any(p => p.Covers.Count != 0)) bad.Add("old format: " + AiCost.Load("Claude Max|200;ChatGPT Plus|20.5"));
                    if (AiCost.Load("Claude Max 200, ChatGPT Plus 20") != "Claude Max|200;ChatGPT Plus|20") bad.Add("free text: " + AiCost.Load("Claude Max 200, ChatGPT Plus 20"));
                    if (AiCost.Read(string.Join(";", Enumerable.Range(1, 25).Select(i => "P" + i + "|1"))).Count != AiCost.Max) bad.Add("more than 20 plans kept");
                    if (AiCost.Price("$20.50") != 20.5 || AiCost.Price("20,5 €") != 20.5 || AiCost.Price("200") != 200 || !double.IsNaN(AiCost.Price("twenty")) || !double.IsNaN(AiCost.Price(""))) bad.Add("prices as typed");
                    // the split: Claude Max to Claude Code / Claude app by their time, all-agents ChatGPT Plus by everyone's time, Codex's own plan
                    double sh; var mins = new Dictionary<string, double> { { "Claude Code", 90 }, { "Codex", 30 } };
                    var sp = AiCost.Split(back, mins, p => p.Month, out sh);
                    Func<string, double> G = a => { double v; return sp.TryGetValue(a, out v) ? v : 0; };
                    if (Math.Abs(G("Claude Code") - (200 + 15)) > 1e-9 || Math.Abs(G("Codex") - (35.5 + 5)) > 1e-9 || G("Claude app") != 0 || sh != 0) bad.Add("split: " + string.Join(", ", sp.Select(kv => kv.Key + "=" + kv.Value)) + " shared " + sh);
                    if (Math.Abs(sp.Values.Sum() + sh - 255.5) > 1e-9) bad.Add("the split doesn't add up to the plans");
                    var sp0 = AiCost.Split(back, new Dictionary<string, double>(), p => p.Month, out sh);
                    if (Math.Abs(sp0["Claude Code"] - 100) > 1e-9 || Math.Abs(sp0["Claude app"] - 100) > 1e-9 || Math.Abs(sp0["Codex"] - 35.5) > 1e-9 || sh != 20) bad.Add("no time: " + string.Join(", ", sp0.Select(kv => kv.Key + "=" + kv.Value)) + " shared " + sh);
                    // the page's editor
                    using (var v = new FullView(System.Drawing.SystemIcons.Application, M)) { var d = v.AiPlansCheck(); if (d != "") bad.Add("editor: " + d); d = v.AiTabsCheck(); if (d != "") bad.Add("the five tabs: " + d); string pics = Environment.GetEnvironmentVariable("ADEEBOMETER_AIPICS"); if (!string.IsNullOrEmpty(pics)) v.AiTabsPictures(pics); }
                    if (Cfg.AiPlans != set) bad.Add("the editor's check left the plans changed");
                    // ai_cost for assistants: the plan list and each agent's share
                    var ac = Memory.Answer("ai_cost", new Dictionary<string, object> { { "days", 3.0 } });
                    if (!ac.Item1 || !ac.Item2.Contains("\"plan_list\"") || !ac.Item2.Contains("Zorblax") || !ac.Item2.Contains("\"plans_by_agent\"") || !ac.Item2.Contains("\"plans_cost_for_these_days\"")) bad.Add("ai_cost: " + (ac.Item2.Length > 300 ? ac.Item2.Substring(0, 300) : ac.Item2));
                }
                finally { Cfg.AiPlans = was; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("my security 21 Dec: section, listeners, learning, proxy, hosts, start-up, camera, uploads, world snapshot, tools", () =>
            {
                var bad = new List<string>();
                if (FullView.SecOfForTest("security") != "sec" || FullView.SecOfForTest("conn") != "sec" || FullView.SecOfForTest("secview") != "sec" || FullView.SecOfForTest("world") != "sec" || FullView.SecOfForTest("care") != "pc") bad.Add("My Security's pages");
                if (FullView.CareCardsForTest().Any(a => a[0] == "security")) bad.Add("PC Care still has the Security tile");
                if (!Cfg.NavClean("home,check,pc,sec,toolbox,shell,lab,stream,sports,trade,gamer,time,learn").Split(',').Contains("learn")) bad.Add("My Security pushed Learn off the bar");
                if (SecWatch.ListenKey("svchost.exe", "127.0.0.1:5000", 5000) != null || SecWatch.ListenKey("x", "[::1]:80", 80) != null) bad.Add("loopback listener counted");
                if (SecWatch.ListenKey("node.exe", "0.0.0.0:5173", 5173) != "listen|node.exe|5173" || SecWatch.ListenKey("svchost.exe", "0.0.0.0:49670", 49670) != "listen|svchost.exe|high") bad.Add("listener keys");
                SecWatch.ResetForTest(); SecWatch.TestingSet(true);
                try
                {
                    Func<string, string, int, Conn> C = (proc, local, port) => new Conn { Proc = proc, Local = local, LocalPort = port, State = "LISTEN", Key = proc + local };
                    SecWatch.Listeners(new List<Conn> { C("svchost.exe", "0.0.0.0:135", 135) });
                    if (SecWatch.Said.Count != 0) bad.Add("the first look said something (learning)");
                    SecWatch.Listeners(new List<Conn> { C("svchost.exe", "0.0.0.0:135", 135), C("node.exe", "0.0.0.0:5173", 5173), C("app.exe", "127.0.0.1:9000", 9000), C("svchost.exe", "0.0.0.0:49700", 49700) });
                    if (SecWatch.Said.Count != 1 || !SecWatch.Said[0][1].Contains("node.exe") || !SecWatch.Said[0][1].Contains("5173")) bad.Add("a new listener: " + SecWatch.Said.Count);
                    SecWatch.Said.Clear();
                    SecWatch.Proxy(false, "", ""); SecWatch.Proxy(false, "", ""); if (SecWatch.Said.Count != 0) bad.Add("proxy learning");
                    SecWatch.Proxy(true, "10.0.0.5:8080", ""); if (SecWatch.Said.Count != 1 || !SecWatch.Said[0][1].Contains("10.0.0.5")) bad.Add("proxy set not said");
                    SecWatch.Proxy(false, "", ""); if (SecWatch.Said.Count != 2 || !SecWatch.Said[1][1].Contains("off")) bad.Add("proxy off not said");
                    SecWatch.Said.Clear();
                    SecWatch.Hosts("# comment\n127.0.0.1 localhost\n"); SecWatch.Hosts("127.0.0.1   localhost # same\n\n"); if (SecWatch.Said.Count != 0) bad.Add("hosts: comments or spacing counted as a change");
                    SecWatch.Hosts("127.0.0.1 localhost\n1.2.3.4 bank.example\n"); if (SecWatch.Said.Count != 1 || !SecWatch.Said[0][2].Contains("2")) bad.Add("hosts change");
                    if (SecWatch.HostsLines("#x\n a  b \n").Count != 1) bad.Add("hosts lines");
                    SecWatch.Said.Clear();
                    SecWatch.Startup(new List<string> { "OneDrive", "Teams" }); SecWatch.Startup(new List<string> { "OneDrive", "Teams", "Updater" });
                    if (SecWatch.Said.Count != 1 || !SecWatch.Said[0][1].Contains("Updater") || SecWatch.Said[0][0] != "startup") bad.Add("start-up item");
                    SecWatch.Said.Clear();
                    var t0 = DateTime.Today.AddHours(9);
                    Func<string, string, DateTime, DateTime, bool, PcKnows.Use> U = (what, app, a, b, now) => new PcKnows.Use { What = what, App = app, Start = a, Stop = b, At = b == DateTime.MinValue ? a : b, Now = now };
                    SecWatch.Cams(new List<PcKnows.Use> { U("webcam", "Teams", t0, DateTime.MinValue, true) });
                    if (SecWatch.Said.Count != 0) bad.Add("camera learning");
                    SecWatch.Cams(new List<PcKnows.Use> { U("webcam", "Teams", t0, t0.AddMinutes(42), false), U("microphone", "Zoom", t0.AddHours(2), DateTime.MinValue, true) });
                    if (SecWatch.Said.Count != 1 || !SecWatch.Said[0][1].Contains("Zoom") || !SecWatch.Said[0][1].Contains("microphone")) bad.Add("a new app on the microphone");
                    var ss = SecWatch.Sessions(DateTime.Today);
                    var teams = ss.FirstOrDefault(z => z.App == "Teams"); if (teams == null || teams.Open || Math.Abs((teams.Stop - teams.Start).TotalMinutes - 42) > 0.1) bad.Add("camera session not closed at 42 min");
                    if (!ss.Any(z => z.App == "Zoom" && z.Open)) bad.Add("open microphone use");
                    SecWatch.Cams(new List<PcKnows.Use> { U("microphone", "Zoom", t0.AddHours(3), t0.AddHours(3).AddMinutes(5), false) }); if (SecWatch.Sessions(DateTime.Today).Any(z => z.Open)) bad.Add("a microphone use that ended between two looks is still open");
                    double usual;
                    if (SecWatch.BigUpload(300L << 20, 300L << 20, out usual)) bad.Add("300 MB isn't big");
                    if (!SecWatch.BigUpload(2L << 30, 2L << 30, out usual)) bad.Add("2 GB from an app that never uploaded");
                    if (SecWatch.BigUpload(1L << 30, (1L << 30) + 29L * (400L << 20), out usual)) bad.Add("1 GB against a 400 MB a day usual is under 4x");
                    if (!SecWatch.BigUpload(3L << 30, (3L << 30) + 29L * (300L << 20), out usual) || Math.Abs(usual - (300L << 20)) > 1) bad.Add("3 GB against 300 MB a day");
                }
                finally { SecWatch.TestingSet(false); SecWatch.ResetForTest(); }
                var snap = WorldThreats.Parse("{\"at\":1766300000000,\"radar\":{\"target\":[{\"cc\":\"US\",\"name\":\"United States\",\"pct\":20.5,\"prev\":18},{\"cc\":\"CA\",\"name\":\"Canada\",\"pct\":2.1,\"prev\":1.6},{\"cc\":\"XXX\",\"pct\":1}],\"origin\":[{\"cc\":\"de\",\"name\":\"Germany\",\"pct\":9}]}}");
                if (snap == null || snap.Target.Count != 2 || WorldThreats.Of(snap.Target, "CA") == null || WorldThreats.Of(snap.Target, "CA").Rank != 2 || Math.Abs(WorldThreats.Of(snap.Target, "CA").Prev - 1.6) > 1e-9 || WorldThreats.Of(snap.Origin, "DE") == null) bad.Add("snapshot parse");
                var ns = WorldThreats.Parse("{\"at\":1,\"radar\":{\"error\":\"not set up\"}}"); if (ns == null || !ns.NotSetUp) bad.Add("not set up");
                if (WorldThreats.Parse("{\"countries\":[]}") != null) bad.Add("a wrong answer taken as a snapshot");
                var kev = new List<PcSecure.Kev> { new PcSecure.Kev { Cve = "CVE-1", Vendor = "RARLAB", Product = "WinRAR", Name = "WinRAR flaw", Added = DateTime.Today.AddDays(-2) }, new PcSecure.Kev { Cve = "CVE-2", Vendor = "Mozilla", Product = "Firefox", Name = "Firefox flaw", Added = DateTime.Today.AddDays(-3) }, new PcSecure.Kev { Cve = "CVE-3", Vendor = "Ivanti", Product = "Connect Secure", Name = "VPN flaw", Added = DateTime.Today.AddDays(-1) }, new PcSecure.Kev { Cve = "CVE-4", Vendor = "X", Product = "Old thing", Added = DateTime.Today.AddDays(-30) } };
                var apps = new List<PcSecure.App> { new PcSecure.App { Name = "WinRAR 6.02 (64-bit)", Installed = DateTime.Today.AddDays(-100) }, new PcSecure.App { Name = "Mozilla Firefox (x64 en-US)", Installed = DateTime.Today } };
                var fl = WorldThreats.Flaws(kev, apps, DateTime.Today, 7);
                if (fl.Count != 3 || fl[0].Cve != "CVE-1" || fl[0].State != 2 || fl.First(f => f.Cve == "CVE-2").State != 0 || fl.First(f => f.Cve == "CVE-3").State != 3) bad.Add("flaws this week: " + string.Join(",", fl.Select(f => f.Cve + "=" + f.State)));
                foreach (var tool in new[] { "security_events", "privacy_log", "privacy", "world_snapshot" })
                {
                    if (!Mcp.Tools.Any(t => t[0] == tool && t[3] == "1")) bad.Add(tool + " missing or not read-only");
                    var r = Memory.Answer(tool, new Dictionary<string, object>()); if (!r.Item1 || !(Json.Parse(r.Item2) is Dictionary<string, object>)) bad.Add(tool + " answer");
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("my security additions 21 Dec: remote session, Remote Desktop in, publisher change, Wi-Fi downgrade, app limits, away, before and after, pause, expected", () =>
            {
                var bad = new List<string>();
                SecWatch.ResetForTest(); SecWatch.TestingSet(true);
                try
                {
                    SecWatch.Remote(false); if (SecWatch.Said.Count != 0) bad.Add("a local session said something");
                    SecWatch.Remote(true); SecWatch.Remote(true); SecWatch.Remote(false);
                    if (SecWatch.Said.Count != 2 || !SecWatch.Said[0][1].Contains("remote") || !SecWatch.Said[1][1].Contains("ended")) bad.Add("remote session: " + SecWatch.Said.Count);
                    SecWatch.Said.Clear();
                    Func<string, int, string, Conn> E = (ip, lp, st) => new Conn { RemoteIp = ip, LocalPort = lp, State = st, Proc = "svchost.exe", Key = ip + lp };
                    SecWatch.RdpIn(new List<Conn>()); SecWatch.RdpIn(new List<Conn> { E("192.168.1.50", 3389, "ESTABLISHED"), E("8.8.8.8", 443, "ESTABLISHED") }); SecWatch.RdpIn(new List<Conn> { E("192.168.1.50", 3389, "ESTABLISHED") });
                    if (SecWatch.Said.Count != 1 || !SecWatch.Said[0][1].Contains("192.168.1.50")) bad.Add("Remote Desktop in: " + SecWatch.Said.Count);
                    SecWatch.Said.Clear();
                    SecWatch.SignerSeen(@"C:\a\app.exe", "1|1", () => "Mozilla Corporation"); SecWatch.SignerSeen(@"C:\a\app.exe", "1|1", () => "Nobody");
                    SecWatch.SignerSeen(@"C:\a\app.exe", "2|2", () => "Mozilla Corporation"); if (SecWatch.Said.Count != 0) bad.Add("an update by the same publisher was said");
                    SecWatch.SignerSeen(@"C:\a\app.exe", "3|3", () => ""); if (SecWatch.Said.Count != 1 || !SecWatch.Said[0][1].Contains("no longer signed")) bad.Add("unsigned after an update");
                    SecWatch.SignerSeen(@"C:\a\app.exe", "4|4", () => "Other Ltd"); if (SecWatch.Said.Count != 1) bad.Add("from unsigned to signed is not a change of publisher");
                    SecWatch.SignerSeen(@"C:\a\app.exe", "5|5", () => "Evil Ltd"); if (SecWatch.Said.Count != 2 || !SecWatch.Said[1][1].Contains("publisher changed") || !SecWatch.Said[1][2].Contains("Other Ltd")) bad.Add("publisher changed");
                    SecWatch.Said.Clear();
                    if (SecWatch.WifiRank("WPA2-Personal") != 2 || SecWatch.WifiRank("WPA3-Personal") != 3 || SecWatch.WifiRank("Open") != 0 || SecWatch.WifiRank("WEP") != 0 || SecWatch.WifiRank("WPA-Personal") != 1 || SecWatch.WifiRank("") != -1) bad.Add("Wi-Fi ranks");
                    SecWatch.Wifi("Home", "WPA2-Personal"); SecWatch.Wifi("Home", "WPA2-Personal"); SecWatch.Wifi("Cafe", "Open"); if (SecWatch.Said.Count != 0) bad.Add("an open café network was said");
                    SecWatch.Wifi("Both", "WPA3-Personal"); SecWatch.Wifi("Both", "WPA2-Personal"); if (SecWatch.Said.Count != 0) bad.Add("one router's WPA2 band called less secure");
                    SecWatch.Wifi("Home", "Open"); SecWatch.Wifi("Home", "Open"); if (SecWatch.Said.Count != 1 || !SecWatch.Said[0][1].Contains("Home")) bad.Add("Wi-Fi downgrade: " + SecWatch.Said.Count);
                    SecWatch.Said.Clear();
                    var caps = SecWatch.Caps("Chrome=50; OneDrive = 20,Bad; X=-1; Big=1e9"); if (caps.Count != 2 || caps["onedrive"] != 20) bad.Add("limits parse: " + SecWatch.CapsText(caps));
                    if (SecWatch.CapsText(SecWatch.Caps(SecWatch.CapsText(caps))) != SecWatch.CapsText(caps)) bad.Add("limits round trip");
                    Func<long, AppBytes.View> V = gb => { var v = new AppBytes.View { State = AppBytes.State.Ready }; v.Days[2].Add(new AppBytes.Row { Name = "Google Chrome", Down = gb << 30 }); v.Days[0].Add(new AppBytes.Row { Name = "Google Chrome", Down = 1 << 20 }); return v; };
                    var c1 = new Dictionary<string, double> { { "Google Chrome", 50 } };
                    SecWatch.Allowances(V(30), c1); SecWatch.Allowances(V(41), c1); SecWatch.Allowances(V(45), c1); SecWatch.Allowances(V(51), c1);
                    if (SecWatch.Said.Count != 2 || SecWatch.Said[0][0] != "usage" || !SecWatch.Said[1][1].Contains("51")) bad.Add("limits at 80% and 100%: " + SecWatch.Said.Count);
                    SecWatch.Said.Clear();
                    var ev = new Ledger.E { Kind = "security", Lv = 1, Text = "node.exe is waiting for connections on port 5173 - Open to your network" };
                    if (SecWatch.Acked(ev)) bad.Add("acked before"); SecWatch.Ack(ev); if (!SecWatch.Acked(new Ledger.E { Kind = "security", Lv = 1, Text = "Node.exe is waiting for connections on port 5173 - another text" })) bad.Add("expected not remembered");
                    SecWatch.UnackAll(); if (SecWatch.Acked(ev)) bad.Add("expected not undone");
                }
                finally { SecWatch.TestingSet(false); SecWatch.ResetForTest(); }
                var t0 = DateTime.Today.AddDays(-2).AddHours(1);
                var mins = Enumerable.Range(0, 400).Select(i => new Mins.M1 { T = t0.AddMinutes(i), MbDown = 2, MbUp = 0.5, Net = 20, Gw = 2, Loss = 0, Cpu = 10, Mem = 50 }).ToList();
                var evs = new List<Ledger.E> { new Ledger.E { Kind = "update", Lv = 0 }, new Ledger.E { Kind = "inet", Lv = 2 }, new Ledger.E { Kind = "app", Lv = 1 }, new Ledger.E { Kind = "app", Lv = 3 }, new Ledger.E { Kind = "security", Lv = 0 } };
                var aw = Away.Build(t0, t0.AddMinutes(480), mins, evs);
                if (aw.Minutes != 480 || aw.Watched != 400 || Math.Abs(aw.DownMb - 800) > 0.01 || aw.Updates != 1 || aw.Drops != 1 || aw.NewApps != 1 || aw.Security != 0) bad.Add("away summary");
                Away.SetForTest(aw); if (Away.Last != null) bad.Add("an away more than 12 hours old shown");
                var now = DateTime.Now; Away.SetForTest(new Away.Sum { From = now.AddHours(-3), To = now, Minutes = 180 }); if (Away.Last == null) bad.Add("away not shown"); Away.Dismiss(); if (Away.Last != null) bad.Add("away not dismissed");
                var mark = now.AddHours(-2);
                Func<DateTime, DateTime, List<Mins.M1>> rd = (f, t) => Enumerable.Range(0, (int)(t - f).TotalMinutes).Select(i => f.AddMinutes(i)).Select(tt => new Mins.M1 { T = tt, Net = tt < mark ? 80 : 20, Gw = 3, Loss = 0, Cpu = 20, Mem = 50 }).ToList();
                var cmp = BeforeAfter.Compare(mark, now, rd); if (cmp == null || (string)cmp["verdict"] != "improved") bad.Add("before and after: " + (cmp == null ? "none" : cmp["verdict"]));
                if (BeforeAfter.Compare(now.AddMinutes(-10), now, rd) != null) bad.Add("compared under 30 minutes");
                var was = Cfg.PausedUntil; Cfg.PausedUntil = DateTime.Now.AddHours(1); bool p1 = Cfg.Paused; Cfg.PausedUntil = DateTime.Now.AddMinutes(-1); bool p2 = Cfg.Paused; Cfg.PausedUntil = was; if (!p1 || p2) bad.Add("pause");
                var ra = Memory.Answer("away_summary", new Dictionary<string, object>()); if (!ra.Item1 || !(Json.Parse(ra.Item2) is Dictionary<string, object>)) bad.Add("away_summary answer");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("my apps 21 Dec: section, views, AI always, passport matching, sessions, data, camera, ports, history", () =>
            {
                var bad = new List<string>();
                foreach (var pg in new[] { "apps", "passport", "startup" }) if (FullView.SecOfForTest(pg) != "myapps") bad.Add(pg + " not in My Apps");
                if (FullView.SecOfForTest("storage") != "pc") bad.Add("My storage left My PC");
                var ev = Views.Default("everything"); if (ev == null || !ev.Nav.Contains("myapps") || !ev.Nav.Contains("sec") || !ev.Nav.Contains("ai")) bad.Add("Everything misses My Apps, My Security or AI");
                if (ev != null && Cfg.NavClean(ev.Nav).Split(',').Length != ev.Nav.Split(',').Length) bad.Add("Everything's bar was cut: " + Cfg.NavClean(ev.Nav));
                foreach (var v in Views.BuiltIn.Select(z => z[0])) { var st = Views.Default(v); bool own = v == "everything" || v == "ai"; if (st.Hidden.Contains("ai") == own || st.Nav.Split(',').Contains("ai") != own) bad.Add(v + (own ? " misses" : " shows") + " AI & Agents"); }
                {   /* settings from before 22 Dec: the page goes from every kept view but Everything */
                    string l0 = Views.Line(), h0 = Cfg.HiddenSecs, n0 = Cfg.Nav, v0 = Cfg.View;
                    try
                    {
                        Views.Load("gamer~Gamer~simple/stream+trade+sports/gamer/gamer/0/1/2/15/10/5/10/5/home+gamer+ai+time|my-1~Mine~pro//balanced/auto/0/1/2/15/30/5/30/3/home+ai|everything~Everything~pro//balanced/auto/0/1/2/15/30/5/30/3/home+time+learn");
                        Cfg.View = "gamer"; Cfg.HiddenSecs = "stream,trade,sports"; Cfg.Nav = "home,gamer,ai,time"; Views.MigrateAi(); string ml = Views.Line();
                        if (!Cfg.Off("ai") || FullView.NavBar().Contains("ai") || FullView.NavMore().Contains("ai")) bad.Add("AI & Agents still shows in the Gamer view");
                        if (!ml.Contains("/stream+trade+sports+ai/") || !ml.Contains("my-1~Mine~pro/ai/") || !ml.Contains("everything~Everything~pro//") || !ml.Contains("home+time+learn+calc+ai")) bad.Add("kept views: " + ml);
                    }
                    finally { Views.Load(l0); Cfg.HiddenSecs = h0; Cfg.Nav = n0; Cfg.View = v0; }
                }
                foreach (var v in new[] { "everyday", "gamer", "engineer" }) { var st = Views.Default(v); if (st == null || !st.Nav.Contains("myapps") || !st.Nav.Contains("sec")) bad.Add(v + " misses My Apps or My Security"); }
                var app = new Storage.App { Name = "Microsoft Teams", Publisher = "Microsoft Corporation", Version = "25.11.3", Install = "" };
                var exes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ms-teams.exe" };
                var d0 = DateTime.Now.AddDays(-2); Func<string, string, string, string, string[]> Ses = (prog, kind, ver, grow) => { var c = new string[24]; for (int i = 0; i < 24; i++) c[i] = ""; c[0] = d0.ToString("yyyy-MM-ddTHH:mm"); c[1] = d0.AddHours(2).ToString("yyyy-MM-ddTHH:mm"); c[2] = prog; c[3] = kind; c[4] = ver; c[5] = "120"; c[6] = "6"; c[7] = "38"; c[9] = "1400"; c[11] = grow; c[15] = kind == "call" ? "3" : "0"; return c; };
                var sessions = new List<string[]> { Ses("ms-teams", "", "25.11.1", "1"), Ses("ms-teams", "call", "25.11.3", "0"), Ses("chrome", "", "143", "0") };
                var view = new AppBytes.View { State = AppBytes.State.Ready }; view.Days[2].Add(new AppBytes.Row { Name = "Microsoft Teams", Down = 10L << 30, Up = 6L << 30 }); view.Days[2].Add(new AppBytes.Row { Name = "Google Chrome", Down = 20L << 30 });
                var cams = new List<SecWatch.Sess> { new SecWatch.Sess { Sense = "webcam", App = "Teams", Start = DateTime.Now.AddHours(-3), Stop = DateTime.Now.AddHours(-2) }, new SecWatch.Sess { Sense = "microphone", App = "Zoom", Start = DateTime.Now.AddHours(-1), Stop = DateTime.Now } };
                var conns = new List<Conn> { new Conn { Proc = "ms-teams", State = "ESTABLISHED", RemoteIp = "52.1.1.1" }, new Conn { Proc = "ms-teams", State = "ESTABLISHED", RemoteIp = "52.1.1.2" }, new Conn { Proc = "ms-teams", State = "LISTEN", Local = "0.0.0.0:8443", LocalPort = 8443 }, new Conn { Proc = "chrome", State = "ESTABLISHED", RemoteIp = "8.8.8.8" } };
                var events = new List<Ledger.E> { new Ledger.E { T = DateTime.Now.AddDays(-1), Kind = "change", Text = "ms-teams updated to 25.11.3" }, new Ledger.E { T = DateTime.Now, Kind = "security", Lv = 2, Text = "ms-teams.exe's publisher changed - was Microsoft" }, new Ledger.E { T = DateTime.Now, Kind = "app", Text = "chrome went online" } };
                var p = AppPassport.Make(app, exes, "", sessions, view, cams, conns, events);
                if (p.Sessions != 2 || Math.Abs(p.Hours - 2) > 0.01 || p.Calls != 1 || p.CallsLag != 1 || p.Growing != 1) bad.Add("sessions: " + p.Sessions + " " + p.Hours + " " + p.Calls + " " + p.Growing);
                if (string.Join(",", p.Versions) != "25.11.1,25.11.3") bad.Add("versions: " + string.Join(",", p.Versions));
                if (p.Down != 10L << 30 || p.DataName != "Microsoft Teams") bad.Add("data by app not matched");
                if (p.Cam != 1 || p.Mic != 0) bad.Add("camera: Teams yes, Zoom no - " + p.Cam + "/" + p.Mic);
                if (p.PlacesNow != 2 || p.Ports.Count != 1 || p.Ports[0] != 8443) bad.Add("network now");
                if (p.History.Count != 2 || !p.PublisherChanged || p.Look.Count == 0 || !p.Look[0].Contains("publisher")) bad.Add("history and look: " + p.History.Count + " " + string.Join(";", p.Look));
                if (AppPassport.Find(new List<Storage.App> { app, new Storage.App { Name = "Microsoft Teams Classic" } }, "Microsoft Teams") != app) bad.Add("find by exact name");
                /* bug hunt 21 Dec: an open session is "running" (used now); an unreadable row doesn't zero the hours; a short name matches nothing */
                var run = Ses("ms-teams", "", "25.11.3", "0"); run[1] = "running"; var odd = Ses("ms-teams", "", "25.11.3", "0"); odd[5] = "x";
                var p2 = AppPassport.Make(app, exes, "", new List<string[]> { Ses("ms-teams", "", "25.11.3", "0"), run, odd }, null, new List<SecWatch.Sess>(), null, new List<Ledger.E>());
                if ((DateTime.Now - p2.LastUsed).TotalMinutes > 1) bad.Add("a running app isn't used now: " + p2.LastUsed);
                if (Math.Abs(p2.Hours - 2) > 0.01) bad.Add("one unreadable session changed the hours: " + p2.Hours);
                if (AppPassport.Find(new List<Storage.App> { app }, "ms") != null) bad.Add("a 2-letter name matched an app");
                var js = AppPassport.Json(p); if (!(Json.Parse(Json.Write(js)) is Dictionary<string, object>) || !js.ContainsKey("network")) bad.Add("passport JSON");
                if (!Mcp.Tools.Any(t => t[0] == "app_passport" && t[3] == "1")) bad.Add("app_passport tool");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("QA 21 Dec: flow names never clash or loop, a flow too big to read is never saved, MCP answers bad messages", () =>
            {
                var bad = new List<string>(); string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-qa-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Flows.DirOverride = dir; Flows.Testing = true; System.IO.Directory.CreateDirectory(dir);
                    // BUG-02: a 60-letter name, copied again and again - each copy a new file, and it always ends
                    string longName = new string('a', 60); Flows.Save(longName, new Flows.Meta(), "echo 1\n");
                    var names = new HashSet<string>(); var sw = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 12; i++) { string n = Flows.FreeName(longName + "-copy", ""); if (!names.Add(n) || n.Length > 60 || Flows.SafeName(n) != n) bad.Add("copy name " + n); Flows.Save(n, new Flows.Meta(), "echo 1\n"); }
                    if (sw.Elapsed.TotalSeconds > 5) bad.Add("copies took " + sw.Elapsed.TotalSeconds + " s");
                    // BUG-01: a new flow is "my-flow" - when one exists, the new one gets its own name
                    Flows.Save("my-flow", new Flows.Meta(), "echo mine\n"); if (Flows.FreeName("") == "my-flow" || Flows.FreeName("my-flow") == "my-flow") bad.Add("a new flow took my-flow");
                    // BUG-06: the 100th ready-made copy doesn't overwrite the 99th
                    string id = Flows.Ready[0][0]; var made = new HashSet<string>(); for (int i = 0; i < 102; i++) { string n = Flows.UseReady(id); if (!made.Add(n)) { bad.Add("ready-made copy reused " + n); break; } }
                    // BUG-07: over 512 KB is refused at Save
                    try { Flows.Save("huge", new Flows.Meta(), new string('x', 600 * 1024)); bad.Add("a 600 KB flow was saved"); } catch (System.IO.IOException) { }
                    if (System.IO.File.Exists(Flows.FileOf("huge"))) bad.Add("the huge flow left a file");
                }
                finally { Flows.DirOverride = null; Flows.Testing = false; try { System.IO.Directory.Delete(dir, true); } catch (System.IO.IOException) { } }
                // BUG-08/09/10: MCP
                Func<string, Tuple<bool, string>> none = null; Func<string, Dictionary<string, object>, Tuple<bool, string>> fake = (t, a) => Tuple.Create(true, "{}");
                Func<string, double> code = line => { var r = Mcp.Handle(line, fake); var d = r == null ? null : Json.ParseWhole(r) as Dictionary<string, object>; object e; return d != null && d.TryGetValue("error", out e) && e is Dictionary<string, object> ? (double)((Dictionary<string, object>)e)["code"] : 0; };
                if (code("{\"id\":1,\"method\":\"ping\"}") != -32600) bad.Add("no jsonrpc accepted");
                if (code("{\"jsonrpc\":\"1.0\",\"id\":1,\"method\":\"ping\"}") != -32600) bad.Add("jsonrpc 1.0 accepted");
                if (code("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}") != 0) bad.Add("a good ping failed");
                if (code("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"whats\",\"arguments\":[1]}}") != -32602) bad.Add("array arguments taken as none");
                if (code("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\",\"params\":5}") != -32602) bad.Add("number params accepted");
                if (code("[1,2]") != -32600) bad.Add("a batch got no Invalid request");
                if (code("{nope") != -32700) bad.Add("broken JSON got no Parse error");
                var big = Mcp.Handle("{\"jsonrpc\":\"2.0\",\"params\":{\"id\":5},\"id\":9007199254740993,\"method\":\"ping\"}", fake) ?? ""; if (big.IndexOf("\"id\":9007199254740993", StringComparison.Ordinal) < 0) bad.Add("a big id came back changed: " + big);   /* BUG-40 */
                if (none != null) bad.Add("");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("GPU and Hardware 21 Dec: engines, held back, nvidia-smi line, verdicts, holding back, model fits, rows, answers, flow events", () =>
            {
                var bad = new List<string>();
                try
                {
                    if (GpuNow.EngOf("pid_1_luid_0x00000000_0x0000D1A3_phys_0_eng_0_engtype_3D") != "3D" || GpuNow.EngOf("x_engtype_Compute_0") != "Compute" || GpuNow.EngOf("x_engtype_Cuda") != "Compute" || GpuNow.EngOf("x_engtype_VideoDecode") != "Decode" || GpuNow.EngOf("x_engtype_VideoEncode") != "Encode" || GpuNow.EngOf("x_engtype_Copy") != "Copy" || GpuNow.EngOf("x_engtype_Security") != "") bad.Add("engine names");
                    if (GpuNow.HeldBy("0x0000000000000004") != "power" || GpuNow.HeldBy("0x20") != "heat" || GpuNow.HeldBy("0x0000000000000001") != "idle" || GpuNow.HeldBy("0x0") != "none" || GpuNow.HeldBy("[N/A]") != "" || GpuNow.HeldBy("0x44") != "heat") bad.Add("held back by");
                    var s = new GpuNow.Snap { At = DateTime.Now, Real = true, Name = "Test GPU", DedTotalMb = 24576, DedUsedMb = 23000, SharedUsedMb = 1900, Busy = 60 };
                    s.Apps.Add(new GpuNow.App { Name = "ollama", DedMb = 18000, Busy = 50 }); s.Apps.Add(new GpuNow.App { Name = "Game-Win64", DedMb = 3000, Busy = 10 });
                    GpuNow.Parse(s, "74, 312.5, 350.00, 1785, 2100, 9751, 9751, 68, 4, 16, 4, 16, 0x0000000000000004, 566.36".Split(',').Select(z => z.Trim()).ToArray());
                    if (!s.Nv || s.TempC != 74 || s.Watts != 312.5 || s.Held != "power" || s.Driver != "566.36" || s.LinkWidth != 16 || s.Fan != 68) bad.Add("nvidia-smi line: " + s.TempC + " " + s.Held + " " + s.Driver);
                    GpuNow.Parse(s, new[] { "1", "2" }); if (s.TempC != 74) bad.Add("a short nvidia-smi line changed the reading");
                    int lv; string v = GpuNow.Verdict(s, out lv); if (lv != 1 || v.IndexOf("nearly full", StringComparison.Ordinal) < 0 || v.IndexOf("ollama", StringComparison.Ordinal) < 0) bad.Add("verdict full: " + v);
                    v = GpuNow.Blame(s, "Game-Win64", out lv); if (lv != 1 || v.IndexOf("ollama", StringComparison.Ordinal) < 0) bad.Add("blame names the other program: " + v);
                    s.DedUsedMb = 6000; s.TempC = 90; v = GpuNow.Verdict(s, out lv); if (lv != 1 || v.IndexOf("heat", StringComparison.Ordinal) < 0) bad.Add("verdict hot: " + v);
                    s.TempC = 60; v = GpuNow.Verdict(s, out lv); if (lv != 0) bad.Add("verdict fine: " + v);
                    if (GpuNow.Fits(5.2, s, out lv) != "Comfortable" || GpuNow.Fits(20.1, s, out lv) != "Fits, little room left" || GpuNow.Fits(42, s, out lv) != "Part on the processor" || GpuNow.Fits(68, s, out lv) != "Won't fit the card" || lv != 2) bad.Add("model fits");
                    var rows = GpuNow.Rows(s); if (rows[0][1] != "Verdict" || !rows.Any(r => r[1] == "Held back by" && r[2] == "its power limit") || !rows.Any(r => r[1].Trim() == "ollama")) bad.Add("gpu rows");
                    var d = GpuNow.ToDict(s); if (!(d["programs"] is List<object>) || !d.ContainsKey("temperature_c") || !d.ContainsKey("engines_pct")) bad.Add("gpu answer");
                    var none = GpuNow.Verdict(new GpuNow.Snap(), out lv); if (lv != 3) bad.Add("no card: " + none);
                    // hardware: what holds it back
                    var f = new HwLive.Facts { Whea = 0, BlueScreens = 2, GpuResets = 0 }; f.Sticks.Add(new HwLive.Stick { Gb = 16, Mts = 2133, Rated = 3200 }); f.Screens.Add(new HwLive.Screen { Name = "Screen 1", W = 2560, H = 1440, Hz = 60, MaxHz = 165 });
                    var l = new HwLive.Live { Busy = 20, Limit = 100, PagesIn = 900, Dpc = 0.5, CommitMb = 15000, CommitLimitMb = 16000 };   /* pages read back count only with memory pressure; Limit 100 = not held back */
                    var h = HwLive.Holding(null, f, l, null); string hs = string.Join(" | ", h.Select(z => z.Text));
                    if (!h.Any(z => z.Where == "memory" && z.Text.Contains("2,133 of 3,200")) || !h.Any(z => z.Where == "screens" && z.Text.Contains("60 of 165")) || !h.Any(z => z.Where == "errors" && z.Lv == 2) || !h.Any(z => z.Text.Contains("pages/s"))) bad.Add("holding back: " + hs);
                    int hl; if (HwLive.Headline(h, out hl).IndexOf("things are holding", StringComparison.Ordinal) < 0 || hl != 2) bad.Add("headline");
                    if (HwLive.Holding(null, new HwLive.Facts { Whea = 0, BlueScreens = 0, GpuResets = 0 }, new HwLive.Live(), null).Count != 0) bad.Add("a quiet PC holds nothing back");
                    if (!HwLive.Holding(null, null, new HwLive.Live { Limit = 77 }, null).Any(z => z.Where == "cpu") || HwLive.Holding(null, null, new HwLive.Live { Limit = 100, PagesIn = 900, CommitMb = 4000, CommitLimitMb = 16000 }, null).Count != 0) bad.Add("firmware allowing 77% isn't held back, or pages read back with free memory count as short");
                    var hr = HwLive.Rows("", null, f, l, s); if (hr[0][1] != "Verdict" || !hr.Any(r => r[1] == "MEMORY") || !hr.Any(r => r[1] == "Blue screens" && r[2] == "2") || !hr.Any(r => r[1] == "Not read")) bad.Add("hardware rows");
                    var hd = HwLive.ToDict("", null, f, l, s); if (!(hd["holding_back"] is List<object>) || !hd.ContainsKey("hardware_errors_30_days")) bad.Add("hardware answer: " + string.Join(",", hd.Keys));
                    // the assistants and the command line ask the same; flows can start on them
                    foreach (var t in new[] { "gpu_now", "hardware_now" }) if (!Memory.Tools.Contains(t) || !Mcp.Tools.Any(z => z[0] == t && z[3] == "1")) bad.Add(t + " not wired");
                    GpuNow.Testing = true; HwLive.Testing = true; GpuNow.TestSnap = s; HwLive.TestFacts = f; HwLive.TestLive = l;
                    var ga = Memory.Answer("gpu_now", new Dictionary<string, object>()); if (!ga.Item1 || !(Json.Parse(ga.Item2) is Dictionary<string, object>)) bad.Add("gpu_now answer: " + ga.Item2);
                    var ha = Memory.Answer("hardware_now", new Dictionary<string, object> { { "part", "mem" } }); if (!ha.Item1 || ha.Item2.IndexOf("2133", StringComparison.Ordinal) < 0) bad.Add("hardware_now mem: " + ha.Item2);
                    if (Memory.Answer("hardware_now", new Dictionary<string, object> { { "part", "fans" } }).Item1) bad.Add("hardware_now took an unknown part");
                    foreach (var k in new[] { "gpumem", "gpuhot" }) { var tr = Flows.Trig.Parse(k); if (tr == null || !tr.Event || tr.Say() == k) bad.Add("flow event " + k); }
                    if (Flows.Due(new List<Flows.Info>(), DateTime.Now, new Flows.Sig { GpuMemFull = true }).Count != 0) bad.Add("due with no flows");
                    if (!Cfg.Known.Contains("gpuhist")) bad.Add("gpuhist not a known setting");
                }
                finally { GpuNow.Testing = false; HwLive.Testing = false; GpuNow.TestSnap = null; HwLive.TestFacts = null; HwLive.TestLive = null; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("diagnosis 21 Dec: hardware errors, evidence facts, the order of events, one shape, kept, diagnose for agents", () =>
            {
                var bad = new List<string>(); var t0 = DateTime.Now.AddHours(-3);
                var ev = new List<Tuple<DateTime, int, int, string, string>> {
                    Tuple.Create(t0, 17, 2, "Microsoft-Windows-WHEA-Logger", ""), Tuple.Create(t0, 19, 3, "Microsoft-Windows-WHEA-Logger", ""), Tuple.Create(t0.AddMinutes(1), 4101, 3, "Display", ""),
                    Tuple.Create(t0.AddMinutes(2), 129, 3, "stornvme", ""), Tuple.Create(t0.AddMinutes(3), 7, 2, "disk", ""), Tuple.Create(t0.AddMinutes(4), 1001, 2, "Microsoft-Windows-WER-SystemErrorReporting", "0x0000009f"),
                    Tuple.Create(t0.AddMinutes(5), 41, 1, "Microsoft-Windows-Kernel-Power", "159"), Tuple.Create(t0.AddHours(1), 41, 1, "Microsoft-Windows-Kernel-Power", "0") };
                var hc = HwErrors.Classify(ev, false, "");
                if (hc.Whea != 1 || hc.WheaWarn != 1 || hc.GpuResets != 1 || hc.DiskResets != 1 || hc.DiskErrors != 1 || hc.BlueScreens != 1 || hc.PowerOffs != 1) bad.Add("classify: whea " + hc.Whea + "/" + hc.WheaWarn + " gpu " + hc.GpuResets + " reset " + hc.DiskResets + " disk " + hc.DiskErrors + " blue " + hc.BlueScreens + " off " + hc.PowerOffs);
                if (!hc.When.Any(w => w.Item2 == "gpureset") || hc.When[0].Item1 < hc.When[hc.When.Count - 1].Item1) bad.Add("classify: the order of what happened");
                if (HwErrors.Classify(ev, false, "no log").Whea != -1) bad.Add("classify: an unreadable log reads as zero");
                if (HwErrors.Classify(new List<Tuple<DateTime, int, int, string, string>> { Tuple.Create(DateTime.Now.AddDays(3), 17, 2, "Microsoft-Windows-WHEA-Logger", "") }, false, "").Whea != 0) bad.Add("classify: a record stamped ahead of now counted");
                // the order of events: Wi-Fi drops that started after a Wi-Fi driver update; a VPN that fell right after the Wi-Fi
                var now = DateTime.Now; var le = new List<Ledger.E> { new Ledger.E { T = now.AddDays(-2), Kind = "hardware", Lv = 0, Text = "Driver updated: Intel(R) Wi-Fi 6 AX201 23.10 -> 23.20" } };
                for (int i = 0; i < 5; i++) le.Add(new Ledger.E { T = now.AddHours(-30 + i * 5), Kind = "wifi", Lv = 2, Text = "Wi-Fi dropped" });
                le.Add(new Ledger.E { T = now.AddHours(-1).AddSeconds(40), Kind = "vpn", Lv = 2, Text = "VPN dropped" }); le.Add(new Ledger.E { T = now.AddHours(-1), Kind = "wifi", Lv = 2, Text = "Wi-Fi dropped" });
                var sf = new Dictionary<string, string>(); Dx.Sequence(sf, le);
                if (!sf.ContainsKey("wifi_after_driver") || !sf["wifi_after_driver"].Contains("AX201")) bad.Add("sequence: wifi after the driver");
                if (!sf.ContainsKey("vpn_after_wifi")) bad.Add("sequence: vpn after wifi");
                var sf2 = new Dictionary<string, string>(); Dx.Sequence(sf2, le.Where(e => e.Kind != "hardware" && e.Kind != "wifi").ToList()); if (sf2.Count != 0) bad.Add("sequence: facts with nothing before them"); sf2.Clear(); Dx.Sequence(sf2, new List<Ledger.E> { new Ledger.E { T = now.AddHours(-1), Kind = "net", Lv = 1, Text = "Gateway changed" }, new Ledger.E { T = now.AddHours(-1).AddSeconds(30), Kind = "vpn", Lv = 1, Text = "VPN dropped" } }); if (sf2.Count != 0) bad.Add("sequence: a wired PC's VPN blamed on the Wi-Fi");
                // the rules: new facts lead their families
                var gf = new Dictionary<string, string> { { "gpu_mem_full", "7.6 GB of 8 GB" }, { "gpu_holder", "ollama 3.1 GB" } };
                if (!Decide.Rules().Any(r => r.Id == "gpu-holder-game" && Decide.Matches(r, "game", gf)) || Decide.Rules().Any(r => r.Id == "gpu-full" && Decide.Matches(r, "game", gf))) bad.Add("rules: the GPU holder in a game");
                if (!Decide.Rules().Any(r => r.Id == "ai-on-cpu" && Decide.Matches(r, "ai", new Dictionary<string, string> { { "ai_on_cpu", "35%" } }))) bad.Add("rules: ai on the processor");
                if (Checkups.Find("ai") == null || Dx.CheckupOf("pc") != "slow-pc" || Dx.CheckupOf("nothing") != "") bad.Add("families");
                // one shape: confirmed / likely / possible / insufficient
                Func<int[], bool, bool, Checkups.Verdict> V = (lvs, led, kept) => { var v = new Checkups.Verdict { Id = "game", Title = "Game lag", Lv = lvs.Where(x => x <= 2).DefaultIfEmpty(3).Max(), Led = led, LedTested = led && !kept, Sentence = "x" };
                    for (int i = 0; i < lvs.Length; i++) { v.Areas.Add(new Checkups.Area { Name = "A" + i, Lv = lvs[i], Line = "line " + i }); if (lvs[i] == 1 || lvs[i] == 2) v.All.Add(new Checkups.Fact { Lv = lvs[i], Area = "A" + i, Name = "n" + i, Kept = kept, Src = "t" }); } return v; };
                var c1 = V(new[] { 2, 0 }, true, false); Dx.Shape(c1, null); if (c1.Confidence != "confirmed" || c1.Against.Count != 1) bad.Add("shape confirmed: " + c1.Confidence);
                var c2 = V(new[] { 2, 0 }, true, true); Dx.Shape(c2, null); if (c2.Confidence != "likely") bad.Add("shape likely (kept answers): " + c2.Confidence);
                var c2b = V(new[] { 2, 0 }, true, false); c2b.LedTested = false; Dx.Shape(c2b, null); if (c2b.Confidence != "likely") bad.Add("shape: a rule on kept facts beside fresh rows was confirmed: " + c2b.Confidence);
                var c3 = V(new[] { 1, 3 }, false, false); Dx.Shape(c3, null); if (c3.Confidence != "possible") bad.Add("shape possible: " + c3.Confidence);
                var c4 = V(new[] { 3, 3 }, false, false); Dx.Shape(c4, null); if (c4.Confidence != "insufficient") bad.Add("shape insufficient: " + c4.Confidence);
                var dj = Json.Parse(Json.Write(Dx.ToDict(c1))) as Dictionary<string, object>;
                foreach (var key in new[] { "confidence", "confidence_why", "started", "affected", "evidence_for", "less_likely", "what_to_do", "verification", "missing_evidence" }) if (dj == null || !dj.ContainsKey(key)) bad.Add("shape json: " + key);
                // diagnose for assistants, the Terminal and --tool
                if (!Mcp.Tools.Any(z => z[0] == "diagnose" && z[3] == "2") || !Mcp.Tools.Any(z => z[0] == "diagnoses" && z[3] == "1") || !Mcp.Measures("diagnose") || !Memory.Tools.Contains("diagnoses")) bad.Add("diagnose tools");
                var ka = Memory.Answer("diagnoses", new Dictionary<string, object> { { "window_minutes", 30.0 } }); var kj = ka.Item1 ? Json.Parse(ka.Item2) as Dictionary<string, object> : null;
                if (kj == null || !(kj["diagnoses"] is List<object>)) bad.Add("diagnoses answer");
                if (Dx.Run("nothing", null, (a, b, r) => new List<string[]>()).Item1) bad.Add("diagnose an unknown family");
                // the felt-slow judge sees the graphics card; the recorder carries the PC's side; Correlate names a driver
                var pts = Enumerable.Range(0, 6).Select(i => new PcRecord.Pt { T = DateTime.Now.AddSeconds(-5 * i), Cpu = 20, Mem = 40, Busy = 5, DiskMs = 2, Faults = 0, Perf = 100, Dpc = 1, Net = 20, Gw = 3, GpuMem = 97, TopGpu = "ollama" }).ToList();
                var cap = PcRecord.Judge(pts, DateTime.Now); if (cap.Who != "pc" || cap.Culprit != "ollama") bad.Add("felt slow: the graphics card (" + cap.Who + ", " + cap.Culprit + ")");
                if (Recorder.Header.Split(',').Length != 15) bad.Add("recorder columns");
                var mv = new Dictionary<string, Tuple<string, double, double, double>> { { "driver_pct", Tuple.Create("driver_pct", 1.0, 12.0, 2.75) } };
                if (Proof.Probable(new List<string> { "driver_pct" }, mv).IndexOf("driver", StringComparison.Ordinal) < 0) bad.Add("correlate: a driver");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("flows 21 Dec: header, when, scheduler, kept runs, ready-made, skip, marks, agents, a real run", () =>
            {
                var bad = new List<string>(); string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-flows-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Flows.Testing = true; Flows.DirOverride = System.IO.Path.Combine(tmp, "flows"); Flows.OutOverride = System.IO.Path.Combine(tmp, "out"); Flows.ResetForTest();
                int keep0 = Cfg.FlowKeepDays, cap0 = Cfg.FlowCapMb;
                try
                {
                    // the header
                    Flows.Meta m; string body = Flows.Split("# @when weekly mon,fri 17:30\n# @out html,pdf\n# @on 0\n# @by Claude\n# @missed skip\nping 1.1.1.1 3\n", out m);
                    if (body.Trim() != "ping 1.1.1.1 3" || m.When != "weekly mon,fri 17:30" || m.On || m.By != "Claude" || m.Missed != "skip" || !m.Out.Contains("pdf") || m.Out.Contains("json")) bad.Add("header read: " + m.When + " " + m.On + " " + string.Join(",", m.Out));
                    Flows.Meta m2; string b2 = Flows.Split(Flows.Join(m, body), out m2); if (b2.Trim() != body.Trim() || m2.When != m.When || m2.By != "Claude" || m2.On) bad.Add("header round trip");
                    // when
                    foreach (var w in new[] { "manual", "daily 08:00", "weekly mon,fri 17:30", "every 30", "start", "network", "vpn", "game", "call", "app teams", "history inet", "idle 20", "disk 10", "drop", "wifidrop", "router", "bounce", "lag", "calltrouble" }) { var t = Flows.Trig.Parse(w); if (t == null || t.Text() != w || t.Say() == "") bad.Add("when " + w + " -> " + (t == null ? "null" : t.Text())); }
                    foreach (var w in new[] { "daily 25:00", "every 1", "weekly xyz 08:00", "history flow", "disk 0", "bogus" }) if (Flows.Trig.Parse(w) != null) bad.Add("when accepted " + w);
                    // the scheduler: a daily time, missed (run / skip), busy, events once in 10 minutes
                    var day = DateTime.Today.AddDays(-DateTime.Today.Day % 7 == 0 ? 0 : 0);
                    Func<string, string, string, Flows.Info> I = (name, when, missed) => new Flows.Info { Name = name, M = new Flows.Meta { When = when, Missed = missed }, T = Flows.Trig.Parse(when) };
                    var flows = new List<Flows.Info> { I("am", "daily 08:00", "run"), I("late", "daily 06:00", "run"), I("skipper", "daily 06:00", "skip"), I("drop", "history inet", "run"), I("game", "game", "run"), I("hourly", "every 60", "run") };
                    var g0 = new Flows.Sig(); Flows.Due(flows, day.AddHours(5), g0);   /* first seen at 05:00 */
                    var d1 = Flows.Due(flows, day.AddHours(8).AddMinutes(5), new Flows.Sig()).Select(z => z[0]).ToList();
                    if (!d1.Contains("am") || !d1.Contains("late") || d1.Contains("skipper") || !d1.Contains("hourly")) bad.Add("due at 08:05: " + string.Join(",", d1));
                    var d2 = Flows.Due(flows, day.AddHours(8).AddMinutes(10), new Flows.Sig()).Select(z => z[0]).ToList(); if (d2.Contains("am") || d2.Contains("late")) bad.Add("ran twice the same day: " + string.Join(",", d2));
                    var st = Flows.StateOf("skipper"); if (st == null || !st.Said.StartsWith("skipped", StringComparison.Ordinal)) bad.Add("a skipped time isn't said");
                    var busy = Flows.Due(new List<Flows.Info> { I("busy", "daily 08:00", "run") }, day.AddHours(5), new Flows.Sig()); busy = Flows.Due(new List<Flows.Info> { I("busy", "daily 08:00", "run") }, day.AddHours(8).AddMinutes(1), new Flows.Sig { Busy = "playing x" }); if (busy.Count > 0) bad.Add("ran while gaming");
                    var g1 = new Flows.Sig(); g1.Events.Add(new Ledger.E { Kind = "inet", Lv = 2, Text = "internet down", T = day.AddHours(9) }); g1.Started.Add(new[] { "valorant", "game" });
                    var d3 = Flows.Due(flows, day.AddHours(9), g1).Select(z => z[0]).ToList(); if (!d3.Contains("drop") || !d3.Contains("game")) bad.Add("events: " + string.Join(",", d3));
                    var d4 = Flows.Due(flows, day.AddHours(9).AddMinutes(5), g1).Select(z => z[0]).ToList(); if (d4.Contains("drop")) bad.Add("an event flow ran twice in 10 minutes");
                    var g2 = new Flows.Sig(); g2.Events.Add(new Ledger.E { Kind = "flow", Lv = 2, Text = "flow x", T = day.AddHours(10) }); if (Flows.Due(new List<Flows.Info> { I("loop", "history inet", "run") }, day.AddHours(10), g2).Count > 0) bad.Add("a flow's own line started a flow");
                    // two kinds of When (21 Dec): an event flow waits its minutes, stops at its runs a day, counts what came while it ran,
                    // and a drop waits until the line is steady
                    Flows.Meta lm; Flows.Split(Flows.Join(new Flows.Meta { When = "lag", Gap = 30, Cap = 3, Run = "back" }, "lag\n"), out lm); if (lm.Gap != 30 || lm.Cap != 3 || lm.Run != "back") bad.Add("limit header: " + lm.Gap + " " + lm.Cap + " " + lm.Run);
                    if (Flows.Join(new Flows.Meta { When = "daily 08:00" }, "x\n").Contains("@limit")) bad.Add("a schedule got an event limit");
                    var lagF = new Flows.Info { Name = "lagger", M = new Flows.Meta { When = "lag", Gap = 5, Cap = 2 }, T = Flows.Trig.Parse("lag") };
                    Func<DateTime, int> lagAt = at => { var gs = new Flows.Sig(); gs.Spikes.Add(new[] { "valorant", "game", "2" }); return Flows.Due(new List<Flows.Info> { lagF }, at, gs).Count; };
                    var t9 = day.AddHours(11); int r1 = lagAt(t9), r2 = lagAt(t9.AddMinutes(2)), r3 = lagAt(t9.AddMinutes(6)), r4 = lagAt(t9.AddMinutes(12));
                    if (r1 != 1 || r2 != 0 || r3 != 1 || r4 != 0) bad.Add("gap and cap: " + r1 + r2 + r3 + r4 + " (want 1010)");
                    if (Flows.RunsToday("lagger") != 2) bad.Add("runs today: " + Flows.RunsToday("lagger"));
                    var dropF = new Flows.Info { Name = "dropper", M = new Flows.Meta { When = "drop" }, T = Flows.Trig.Parse("drop") };
                    Func<DateTime, bool, bool, int> dropAt = (at, ev, online) => { var gs = new Flows.Sig { Online = online }; if (ev) gs.Events.Add(new Ledger.E { Kind = "inet", Lv = 2, T = at }); return Flows.Due(new List<Flows.Info> { dropF }, at, gs).Count; };
                    var t12 = day.AddHours(12); int a1 = dropAt(t12, true, false), a2 = dropAt(t12.AddSeconds(30), true, false), a3 = dropAt(t12.AddSeconds(100), false, false), a4 = dropAt(t12.AddSeconds(130), false, true);
                    if (a1 + a2 + a3 != 0 || a4 != 1) bad.Add("a drop ran before the line was steady: " + a1 + a2 + a3 + a4);
                    Flows.Begin("dropper"); dropAt(t12.AddMinutes(30), true, true); dropAt(t12.AddMinutes(31), true, true); Flows.End("dropper"); if (Flows.TakeExtra("dropper") != 2) bad.Add("events while it ran weren't counted");
                    // ready-made: each is blocks (not line by line), and round-trips
                    foreach (var r in Flows.Ready) { var bl = FullView.FlowParse(r[3]); if (bl.Count > 0 && bl[0].Kind == "note" && bl[0].Text.StartsWith("(", StringComparison.Ordinal)) bad.Add("ready-made " + r[0] + " isn't blocks"); if (FullView.FlowCanon(FullView.FlowScript(bl)) != FullView.FlowCanon(r[3])) bad.Add("ready-made " + r[0] + " changed"); if (Flows.Trig.Parse(r[1]) == null) bad.Add("ready-made " + r[0] + " when"); }
                    // a skipped step
                    var off = FullView.FlowParse("ping 1.1.1.1 3\n#off speedtest\necho \"x\"\n"); if (off.Count != 3 || !off[1].Off || off[1].Kind != "cmd" || FullView.FlowScript(off) != "ping 1.1.1.1 3\n#off speedtest\necho \"x\"\n") bad.Add("skip: " + FullView.FlowScript(off).Replace("\n", "\\n"));
                    // the marks a run adds
                    string mk = FullView.FlowMarkedForTest(Flows.Ready[0][3]); if (!mk.StartsWith("flowstep 1\n", StringComparison.Ordinal) || !mk.Contains("flowstep 2 yes") || !mk.Contains("flowstep 2 no") || !mk.EndsWith("flowstep end\n", StringComparison.Ordinal) || mk.Contains("# Morning")) bad.Add("marks: " + mk.Replace("\n", "\\n"));
                    // kept runs: 90 days, then the cap
                    var rec = new Flows.Rec { Flow = "t1", Why = "test", Start = DateTime.Now, Secs = 2, Worst = 1, Output = "out" }; rec.Steps.Add(new Flows.Step { N = 1, Title = "Ping", Cmd = "ping x", State = 1, Summary = "1 of 10 lost" });
                    string dir = Flows.Keep(rec, new Flows.Meta()); if (!System.IO.File.Exists(System.IO.Path.Combine(dir, "results.json")) || !System.IO.File.Exists(System.IO.Path.Combine(dir, "report.html"))) bad.Add("kept files");
                    var runs = Flows.Runs(null, 10); if (runs.Count != 1 || runs[0].Flow != "t1" || runs[0].Found != "1 worth a look" || runs[0].Worst != 1) bad.Add("runs read back: " + runs.Count);
                    string old = System.IO.Path.Combine(Flows.OutDir, "t1", DateTime.Now.AddDays(-100).ToString("yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture)); System.IO.Directory.CreateDirectory(old); System.IO.File.WriteAllText(System.IO.Path.Combine(old, "output.txt"), "x");
                    Cfg.FlowKeepDays = 90; if (Flows.Prune(DateTime.Now) != 1 || System.IO.Directory.Exists(old) || !System.IO.Directory.Exists(dir)) bad.Add("90 days");
                    for (int i = 1; i <= 3; i++) { string d = System.IO.Path.Combine(Flows.OutDir, "big", DateTime.Now.AddMinutes(-i).ToString("yyyy-MM-dd_HHmmss", System.Globalization.CultureInfo.InvariantCulture)); System.IO.Directory.CreateDirectory(d); System.IO.File.WriteAllBytes(System.IO.Path.Combine(d, "output.txt"), new byte[6 << 20]); }
                    Cfg.FlowCapMb = 10; Flows.Prune(DateTime.Now); if (Flows.OutBytes() > 10L << 20 || !System.IO.Directory.Exists(dir)) bad.Add("the cap: " + Flows.OutBytes() + " (the newest must stay)");
                    // the agents' questions
                    var p = Flows.Answer("flow_propose", new Dictionary<string, object> { { "name", "monday-check" }, { "script", "ping 1.1.1.1 3\n" }, { "when", "weekly mon 07:30" } }, "Claude");
                    Flows.Meta pm; string pw; if (!p.Item1 || Flows.Read("monday-check", out pm, out pw) == null || pm.On || pm.By != "Claude" || pm.When != "weekly mon 07:30") bad.Add("propose: " + p.Item2);
                    var pr = Flows.Answer("flow_run", new Dictionary<string, object> { { "flow", "monday-check" } }, "Claude"); if (pr.Item1 || pr.Item2.IndexOf("waits", StringComparison.Ordinal) < 0) bad.Add("a proposed flow ran before the person turned it on: " + pr.Item2);
                    Flows.Save("mine", new Flows.Meta(), "ping 1.1.1.1 3\n"); var p2 = Flows.Answer("flow_propose", new Dictionary<string, object> { { "name", "mine" }, { "script", "rm x\n" } }, "Claude"); if (p2.Item1) bad.Add("an assistant wrote over the person's flow");
                    if (!Flows.Answer("flow_propose", new Dictionary<string, object> { { "name", "x" }, { "script", "ping a\n" }, { "when", "every 1" } }, "Claude").Item2.Contains("isn't one")) bad.Add("a bad when was saved");
                    var fl = Flows.Answer("flow_list", new Dictionary<string, object>(), "Claude"); if (!fl.Item1 || !fl.Item2.Contains("monday-check") || !fl.Item2.Contains("morning-health")) bad.Add("flow_list");
                    var fr = Flows.Answer("flow_results", new Dictionary<string, object> { { "flow", "t1" } }, "Claude"); if (!fr.Item1 || !fr.Item2.Contains("1 worth a look")) bad.Add("flow_results: " + fr.Item2);
                    foreach (var t in Flows.Tools) if (!Memory.Tools.Contains(t) || !Mcp.Tools.Any(z => z[0] == t)) bad.Add(t + " not wired");
                    if (Mcp.Tools.First(z => z[0] == "flow_run")[3] != "2" || Mcp.Tools.First(z => z[0] == "flow_propose")[3] != "2" || Mcp.Tools.First(z => z[0] == "flow_list")[3] != "1") bad.Add("flow tools' levels");
                }
                finally { Cfg.FlowKeepDays = keep0; Cfg.FlowCapMb = cap0; Flows.Testing = false; Flows.DirOverride = null; Flows.OutOverride = null; Flows.ResetForTest(); try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("flows 21 Dec: a real run on the page - each step's state, the No way, kept; a flow that deletes never runs by itself", () =>
            {
                var bad = new List<string>(); string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "am-flows-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Flows.Testing = true; Flows.DirOverride = System.IO.Path.Combine(tmp, "flows"); Flows.OutOverride = System.IO.Path.Combine(tmp, "out"); Flows.ResetForTest();
                try
                {
                    // a real run: a message, a tool, an If reading $LEVEL - each step's state, the No way taken, the run kept
                    Flows.Save("real", new Flows.Meta(), "echo \"hello\"\nsubnet 10.0.0.0/24\nif [ $LEVEL -ge 2 ]; then\n  echo \"bad\"\nelse\n  echo \"good\"\nfi\n");
                    Flows.Save("unsafe", new Flows.Meta(), "rm /data/x.txt\n");
                    var fv = new FullView(null, M); fv.WindowState = System.Windows.Forms.FormWindowState.Normal; fv.Opacity = 0; fv.ShowInTaskbar = false; fv.Show(); System.Windows.Forms.Application.DoEvents();
                    try
                    {
                        bool done = false, done2 = false; string why = fv.FlowStart("real", "test", "", false, () => done = true), why2 = fv.FlowStart("unsafe", "test", "", true, () => done2 = true);
                        if (why != null || why2 != null) bad.Add("didn't start: " + why + why2);
                        var until = DateTime.UtcNow.AddSeconds(60); while ((!done || !done2) && DateTime.UtcNow < until) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(50); }
                        var rr = fv.FlowRecForTest("real");
                        if (rr == null) bad.Add("the run didn't finish");
                        else
                        {
                            var ss = rr.Steps; string say = string.Join(" | ", ss.Select(z => z.N + ":" + z.Title + "=" + z.State + "/" + z.Branch + "/" + z.Summary));
                            if (ss.Count != 5 || ss[0].State != 0 || ss[1].State != 0 || ss[2].Branch != "no" || ss[3].State != -1 || ss[4].State != 0 || ss[4].Summary != "good") bad.Add("steps: " + say);
                            if (rr.Folder == "" || !System.IO.File.Exists(System.IO.Path.Combine(rr.Folder, "results.json"))) bad.Add("the run wasn't kept");
                        }
                        var ru = fv.FlowRecForTest("unsafe"); if (ru == null || ru.Blocked == "" || ru.Output.Contains("rm:")) bad.Add("a flow that deletes ran by itself");
                        int ex; string lvl = fv.TestShell("false; flowstep 3; echo $?", out ex).Trim(); if (lvl != "1") bad.Add("flowstep outside a flow changed $?: " + lvl);
                    }
                    finally { fv.Close(); fv.Dispose(); }
                }
                finally { Flows.Testing = false; Flows.DirOverride = null; Flows.OutOverride = null; Flows.ResetForTest(); try { System.IO.Directory.Delete(tmp, true); } catch (System.IO.IOException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("history 20 Dec: the flight recorder's file stays small", () =>
            {
                var bad = new List<string>(); var t0 = new DateTime(2026, 12, 20, 20, 0, 0); var rnd = new Random(7);
                Func<int, List<Recorder.Row>> rows = n => Enumerable.Range(0, n).Select(i => new Recorder.Row { T = t0.AddSeconds(i), Gw = (float)(2 + rnd.NextDouble() * 3), Net = (float)(18 + rnd.NextDouble() * 40), Sig = 70, Link = 866, Down = (float)(rnd.NextDouble() * 80), Up = (float)(rnd.NextDouble() * 9), Cpu = rnd.Next(5, 60), Mem = rnd.Next(40, 80), Lost = rnd.Next(50) == 0 }).ToList();
                var gz = Recorder.Pack(rows(300), rows(300), rows(1440), rows(300));
                if (gz.Length > Recorder.CapBytes) bad.Add("a day-long incident's file is " + gz.Length + " bytes, over the 32 KB cap");
                var small = Recorder.Pack(rows(300), rows(120), new List<Recorder.Row>(), new List<Recorder.Row>());
                if (small.Length > 16 * 1024) bad.Add("a short incident is " + small.Length + " bytes");
                var line = Recorder.Line(new Recorder.Row { T = t0, Gw = 3.2f, Lost = true });
                if (line != "2026-12-20T20:00:00,3.2,,1,,,,,,,,,,," ) bad.Add("a row reads " + line);
                if (Recorder.Header.Split(',').Length != line.Split(',').Length) bad.Add("the header and the rows have different columns");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("history 20 Dec: agents and the Terminal ask the same memory", () =>
            {
                var bad = new List<string>();
                foreach (var name in Memory.Tools) { var def = Mcp.Tools.FirstOrDefault(x => x[0] == name); if (def == null) bad.Add(name + " isn't offered to assistants"); else if (def[3] != (name == "note_incident" || name == "mark_timeline" || name == "flow_run" || name == "flow_propose" ? "2" : "1")) bad.Add(name + " is at level " + def[3]); }
                foreach (var name in Memory.Tools) if (!Memory.Outputs.ContainsKey(name)) bad.Add(name + " has no output fields (Memory.Outputs)");   /* 21 Dec: one catalog entry per question */
                if (Memory.Catalog().Count != Memory.Tools.Length) bad.Add("am catalog lists " + Memory.Catalog().Count + " of " + Memory.Tools.Length + " questions");
                if (Memory.Answer("compare", new Dictionary<string, object> { { "metric", "speed" } }).Item1) bad.Add("compare took an unknown metric");
                if (Memory.Answer("compare", new Dictionary<string, object> { { "metric", "internet" }, { "a", "today" }, { "b", "today" } }).Item2.IndexOf("today_again", StringComparison.Ordinal) < 0) bad.Add("compare with the same period twice");
                if (Memory.Answer("seen_before", new Dictionary<string, object>()).Item1) bad.Add("seen_before without kind or id");
                if (Memory.Answer("incident_file", new Dictionary<string, object> { { "id", "0" } }).Item1) bad.Add("incident_file without an id");
                if (!Memory.Answer("events_since", new Dictionary<string, object> { { "after", "0" }, { "limit", "5" } }).Item1) bad.Add("events_since from the Terminal (numbers as text)");
                if (Type.GetType("Mono.Runtime") == null) using (var ic = Theme.MakeIcon(16, true)) if (ic == null || ic.Width != 16) bad.Add("the tray icon with its mark");   /* Mono has no icon handles */
                // History's filters: patterns are the same thing 3 times in the week
                var t = DateTime.Now; Func<string, int, int, string, Notes.N> n = (title, lv, count, sev) => { var x = new Notes.N { T = t, Kind = "wifi", Lv = lv, Title = title, Count = count, Sev = sev }; x.Times.Add(t); return x; };
                var list = new List<Notes.N> { n("Wi-Fi dropped 3 times", 2, 2, ""), n("Wi-Fi dropped 5 times", 2, 1, "M"), n("Router quiet", 2, 1, ""), n("Windows updated", 0, 4, "") };
                if (FullView.NotePatterns(list).Count != 1) bad.Add("patterns: " + FullView.NotePatterns(list).Count + ", not 1 (the Wi-Fi drops, numbers aside)");
                if (FullView.NoteFilter(list, "major").Count != 1 || FullView.NoteFilter(list, "minor").Count != 3) bad.Add("major / minor filters");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
