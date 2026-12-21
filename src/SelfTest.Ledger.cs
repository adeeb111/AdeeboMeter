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
                // AI & Agents: nowhere on a PC without an AI app, on the bar or under More with one
                var wasFound = AiApps.TestFound;
                try
                {
                    AiApps.TestFound = new string[0]; if (FullView.NavBar().Contains("ai") || FullView.NavMore().Contains("ai")) bad.Add("AI & Agents shows without an AI app");
                    AiApps.TestFound = new[] { "Ollama" }; if (!FullView.NavBar().Contains("ai") && !FullView.NavMore().Contains("ai")) bad.Add("AI & Agents missing with Ollama found");
                }
                finally { AiApps.TestFound = wasFound; }
                if (AiApps.Pretty("ollama_llama_server") != "Ollama" || AiApps.Pretty("lms") != "LM Studio") bad.Add("AI app names");
                foreach (var tool in Memory2.Tools) { var r = Memory.Answer(tool, new Dictionary<string, object> { { "app", "chrome" } }); if (!r.Item1 || !r.Item2.StartsWith("{", StringComparison.Ordinal)) bad.Add(tool + ": " + r.Item2); }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("ai agents 21 Dec: grouping, tokens, plans, fit, can I start, before and after", () =>
            {
                var bad = new List<string>();
                // grouping: Claude Code's bash and git are Claude Code's; Ollama's runner is Ollama's; the Claude app is not Claude Code; Project ONE by its command line
                Func<int, int, string, string, string, Agents.Proc> P = (pid, par, n, path, cmd) => new Agents.Proc { Pid = pid, Parent = par, Name = n, Path = path, Cmd = cmd };
                var ps = new List<Agents.Proc> { P(1, 0, "explorer.exe", "", ""), P(10, 1, "claude.exe", @"C:\Users\a\.local\bin\claude.exe", ""), P(11, 10, "bash.exe", "", ""), P(12, 11, "git.exe", "", ""),
                    P(20, 1, "ollama app.exe", "", ""), P(21, 20, "ollama.exe", "", ""), P(22, 21, "ollama_llama_server.exe", "", ""),
                    P(30, 1, "claude.exe", @"C:\Users\a\AppData\Local\AnthropicClaude\app-1\claude.exe", ""), P(31, 30, "claude.exe", @"C:\Users\a\AppData\Local\AnthropicClaude\app-1\claude.exe", ""),
                    P(40, 1, "python.exe", "", "python -m projectone.core"), P(41, 40, "python.exe", "", "python worker.py"), P(50, 1, "node.exe", "", "node server.js"), P(60, 10, "codex.exe", "", "") };
                var gr = Agents.Group(ps);
                Func<string, string> Ids = n => gr.ContainsKey(n) ? string.Join(",", gr[n].OrderBy(i => i)) : "-";
                if (Ids("Claude Code") != "10,11,12") bad.Add("Claude Code: " + Ids("Claude Code"));
                if (Ids("Ollama") != "20,21,22") bad.Add("Ollama: " + Ids("Ollama"));
                if (Ids("Claude app") != "30,31") bad.Add("Claude app: " + Ids("Claude app"));
                if (Ids("Project ONE") != "40,41") bad.Add("Project ONE by its command line: " + Ids("Project ONE"));
                if (Ids("Codex") != "60") bad.Add("Codex started from Claude Code stays its own: " + Ids("Codex"));
                if (gr.Values.Any(l => l.Contains(50) || l.Contains(1))) bad.Add("an unknown node or explorer is no agent");
                // crash loop: the third crash in an hour says so
                Agents.Testing = true; Agents.ResetForTest();
                try { var t0 = DateTime.Now; Agents.CrashForTest("OpenClaw", t0); Agents.CrashForTest("OpenClaw", t0.AddMinutes(5)); Agents.CrashForTest("OpenClaw", t0.AddMinutes(9)); if (!Agents.TestSaid.Any(s => s.StartsWith("OpenClaw crashed 3 times in an hour", StringComparison.Ordinal))) bad.Add("crash loop: " + string.Join(" | ", Agents.TestSaid)); }
                finally { Agents.Testing = false; Agents.ResetForTest(); }
                // tokens: Claude Code counts each message once; Codex counts what its running total grew by
                var cl = AgentTokens.Claude(new[] { "{\"timestamp\":\"2026-12-20T15:00:00Z\",\"message\":{\"id\":\"msg_A1\",\"usage\":{\"input_tokens\":10,\"cache_creation_input_tokens\":100,\"cache_read_input_tokens\":5000,\"output_tokens\":40}}}",
                    "{\"timestamp\":\"2026-12-20T15:00:01Z\",\"message\":{\"id\":\"msg_A1\",\"usage\":{\"input_tokens\":10,\"cache_creation_input_tokens\":100,\"cache_read_input_tokens\":5000,\"output_tokens\":40}}}",
                    "{\"timestamp\":\"2026-12-20T16:00:00Z\",\"message\":{\"id\":\"msg_B2\",\"usage\":{\"input_tokens\":5,\"output_tokens\":7}}}", "{\"type\":\"user\",\"message\":\"secret prompt\"}" });
                var cs = cl.Values.Aggregate(new double[3], (s, v) => new[] { s[0] + v[0], s[1] + v[1], s[2] + v[2] });
                if (cs[0] != 115 || cs[1] != 47 || cs[2] != 5000) bad.Add("Claude Code tokens: " + string.Join("/", cs));
                double pi = 0, po = 0, pc = 0;
                var cx = AgentTokens.Codex(new[] { "{\"timestamp\":\"2026-12-20T10:00:00Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":1000,\"cached_input_tokens\":400,\"output_tokens\":100}}}}",
                    "{\"timestamp\":\"2026-12-20T10:05:00Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"input_tokens\":1500,\"cached_input_tokens\":600,\"output_tokens\":180}}}}" }, ref pi, ref po, ref pc);
                var xs = cx.Values.Aggregate(new double[3], (s, v) => new[] { s[0] + v[0], s[1] + v[1], s[2] + v[2] });
                if (xs[0] != 900 || xs[1] != 180 || xs[2] != 600) bad.Add("Codex tokens: " + string.Join("/", xs));
                // plans typed in a sentence
                if (AiCost.Parse("Claude Max 200, ChatGPT Plus: $20.50, junk") != "Claude Max|200;ChatGPT Plus|20.5") bad.Add("plans: " + AiCost.Parse("Claude Max 200, ChatGPT Plus: $20.50, junk"));
                // fit: 4.7 GB fits 8 GB free on the card; 9 GB only partly; 19 GB not with little memory free
                var ms = new List<AgentLab.Model> { new AgentLab.Model { Name = "a", Mb = 4700 }, new AgentLab.Model { Name = "b", Mb = 9000 }, new AgentLab.Model { Name = "c", Mb = 19000 } };
                AgentLab.Fit(ms, 8192, 8192, 16384);
                if (string.Join(",", ms.Select(m => m.Fit)) != "gpu,partly,no") bad.Add("fit: " + string.Join(",", ms.Select(m => m.Fit)));
                // can I start: an unknown kind is refused with the list; tests get a worker count; a local model without its size asks for it
                if (AgentDoor.CanIStart("dance", double.NaN, double.NaN, null).Item1) bad.Add("an unknown work kind");
                var tests = AgentDoor.CanIStart("tests", double.NaN, 100000, null); if (!tests.Item1 || !tests.Item2.Contains("\"verdict\":\"reduce\"") || !tests.Item2.Contains("\"workers\"")) bad.Add("100000 test workers: " + tests.Item2);
                // before and after: memory free went up, internet time went down - improved; noise is "same"
                var v1 = AgentDoor.Verify(new Dictionary<string, double> { { "memory_free_gb", 4 }, { "internet_ms", 180 }, { "cpu_pct", 40 } }, new Dictionary<string, double> { { "memory_free_gb", 9 }, { "internet_ms", 24 }, { "cpu_pct", 42 } }, DateTime.Now, DateTime.Now);
                if ((string)v1["verdict"] != "improved") bad.Add("verify: " + v1["verdict"]);
                var v2 = AgentDoor.Verify(new Dictionary<string, double> { { "cpu_pct", double.NaN } }, new Dictionary<string, double> { { "cpu_pct", double.NaN } }, DateTime.Now, DateTime.Now);
                if ((string)v2["verdict"] != "inconclusive") bad.Add("verify with nothing measured: " + v2["verdict"]);
                // the readiness short answer keeps only its few keys, and says what changed since the last ask
                var full = new Dictionary<string, object> { { "verdict", "Looks free." }, { "cpu_pct", 10.0 }, { "evidence", "x" }, { "gpu_memory_total_mb", 1.0 } };
                AgentDoor.Shape(full, "compact"); var second = AgentDoor.Shape(new Dictionary<string, object> { { "verdict", "Looks free." }, { "cpu_pct", 55.0 }, { "evidence", "x" }, { "gpu_memory_total_mb", 1.0 } }, "compact");
                if (second.ContainsKey("evidence") || second.ContainsKey("gpu_memory_total_mb")) bad.Add("compact keeps only the short keys");
                var ch = second.ContainsKey("changed_since_last_ask") ? string.Join(",", ((List<object>)second["changed_since_last_ask"]).Cast<string>()) : "";
                if (ch != "cpu_pct") bad.Add("changed since the last ask: " + ch);
                // what moved together: noise is stable; router up = inside the home; internet up while uploading = own traffic
                if (Proof.Moved("internet_ms", 20, 26) != 0 || Proof.Moved("internet_ms", 20, 340) <= 0 || Proof.Moved("cpu_pct", 24, 29) != 0) bad.Add("moved vs noise");
                Func<string, double, double, Tuple<string, double, double, double>> Mv = (k, b, d) => Tuple.Create(k, b, d, Proof.Moved(k, b, d));
                var own = new[] { Mv("internet_ms", 18, 340), Mv("up_mbps", 2, 48), Mv("router_ms", 2, 3) }.ToDictionary(z => z.Item1, z => z);
                if (!Proof.Probable(own.Values.Where(z => z.Item4 > 0).OrderByDescending(z => z.Item4).Select(z => z.Item1).ToList(), own).StartsWith("Your own traffic", StringComparison.Ordinal)) bad.Add("own traffic reading");
                var home = new[] { Mv("internet_ms", 18, 300), Mv("router_ms", 2, 180) }.ToDictionary(z => z.Item1, z => z);
                if (!Proof.Probable(home.Values.Where(z => z.Item4 > 0).Select(z => z.Item1).ToList(), home).StartsWith("Inside your home", StringComparison.Ordinal)) bad.Add("inside the home reading");
                // coverage rides along on the history answers
                var withCov = Proof.WithCoverage("events_since", new Dictionary<string, object> { { "hours", 2.0 } }, "{\"events\":[]}");
                if (!withCov.Contains("\"coverage\"") || !withCov.Contains("\"recorded_minutes\"")) bad.Add("coverage on events_since: " + withCov);
                foreach (var tool in new[] { "anomalies", "coverage" }) { var r = Memory.Answer(tool, new Dictionary<string, object>()); if (!r.Item1) bad.Add(tool + ": " + r.Item2); }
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
                if (line != "2026-12-20T20:00:00,3.2,,1,,,,,," ) bad.Add("a row reads " + line);
                if (Recorder.Header.Split(',').Length != line.Split(',').Length) bad.Add("the header and the rows have different columns");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("history 20 Dec: agents and the Terminal ask the same memory", () =>
            {
                var bad = new List<string>();
                foreach (var name in Memory.Tools) { var def = Mcp.Tools.FirstOrDefault(x => x[0] == name); if (def == null) bad.Add(name + " isn't offered to assistants"); else if (def[3] != (name == "note_incident" || name == "mark_timeline" ? "2" : "1")) bad.Add(name + " is at level " + def[3]); }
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
