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
                foreach (var name in Memory.Tools) { var def = Mcp.Tools.FirstOrDefault(x => x[0] == name); if (def == null) bad.Add(name + " isn't offered to assistants"); else if (def[3] != (name == "note_incident" ? "2" : "1")) bad.Add(name + " is at level " + def[3]); }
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
