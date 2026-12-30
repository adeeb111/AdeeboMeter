// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Every page's slow checks and who makes them (1.1.9, Adeeb 22 Dec: "people will only open the app for quick look and we
// shouldn't wait then to prepare it, if someone needs to look something that badly they can do check again ... whatever takes
// longer should have been inside soft run, I mean more than 2 seconds").
//   The rule: a check that can take over 2 seconds is a job of the daily soft run (SoftRun.Jobs), kept on disk. Opening the page
//   shows the kept answer with its age and starts nothing slow. What isn't in the soft run says why here.
//   The self-test holds it: a page missing below, a job that doesn't exist, or a page job no page lists fails the build.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdeeboMeter
{
    static class SoftPages
    {
        public const string Drives = "drives";   /* My storage: each drive's free space, noted once a day (the walk is weekly: DriveCheck) */
        // the page · its soft-run jobs ("sec:" = every check of this PC) · what it does outside the soft run, and why
        internal static readonly string[][] Rows = {
            new[] { "overview", "", "live numbers and kept answers; the speed test is heavy traffic: only when pressed" },
            new[] { "sumnet", "page:bytes", "live numbers and kept answers" }, new[] { "sumsec", "sec: page:secday", "" }, new[] { "sumapps", "page:apps page:appuse", "" }, new[] { "machines", "", "the list from the last collection is kept; the machine that collects is asked off the window's thread" }, new[] { "mcompare", "", "the same kept list" }, new[] { "mdetail", "", "the same kept list" },
            new[] { "sumpc", "disk pressure battery drivers winupdate crash startup", "" }, new[] { "sumtime", "", "today and yesterday from History, under a second" },
            new[] { "sumgamer", "fullspeed", "live numbers and kept answers" }, new[] { "sumstream", "page:stream fullspeed", "the kept records, read behind the page" },
            new[] { "sumtrade", "page:line fullspeed clock", "prices are asked online only if turned on" }, new[] { "sumai", "", "its own files, read in the background" }, new[] { "strcheck", "page:stream", "its video is downloaded only when pressed" },
            new[] { "trsave", "", "rates are asked online only if turned on" }, new[] { "trline", "page:line", "a longer look only when pressed, or watched if turned on" },
            new[] { "guide", "", "a check of what is wrong now, for the problem picked: only when pressed" },
            new[] { "mynet", "page:bytes", "one snapshot of this PC's connections, about a second; a longer watch only when pressed" },
            new[] { "break", "page:break", "the eight layers use a public site: only when pressed" },
            new[] { "outages", "page:compare", "the world's outages are asked online: only when pressed, and only if turned on" },
            new[] { "dest", "", "needs a site or address typed in; a saved one's last result is kept by the page" },
            new[] { "travel", "", "quick local reads; following a packet and listening only when pressed" },
            new[] { "care", "disk pressure fullspeed battery charger woke drivers winupdate crash bsod pcsecure unwanted browserext startup tidy bluetooth svcfail page:temp", "" },
            new[] { "storage", Drives + " page:apps", "" },
            new[] { "health", "page:health", "the tools under it only when pressed" },
            new[] { "gpu", "", "live: the graphics card is read every 5 seconds while the page is open, its last reading showing first" },
            new[] { "hw", "page:hw", "the live numbers are read while the page is open" },
            new[] { "doctor", "page:doctor", "" },
            new[] { "procs", "", "live: the programs running now, under a second" },
            new[] { "link", "page:wifi", "the live signal is read while the page is open, the last whole reading showing first" },
            new[] { "live", "", "live capture: only when pressed, with Npcap" },
            new[] { "apps", "page:apps page:appuse", "" },
            new[] { "passport", "page:passport page:appuse", "an app that isn't among the most used is put together when it is opened the first time" },
            new[] { "startup", "page:apps", "" },
            new[] { "secview", "sec: page:secday page:secpic pcsecure unwanted browserext", "" },
            new[] { "conn", "", "live: the connections open now, under a second" },
            new[] { "privacy", "page:secday", "" },
            new[] { "security", "sec: page:secpic", "the network's and your sites' checks ask other machines: only when pressed" },
            new[] { "world", "page:flaws", "the attack figures are asked online: only when pressed, and only if turned on" },
            new[] { "toolbox", "", "a tool runs only when pressed; most take something typed in" },
            new[] { "flows", "", "your own checks: run when pressed or at the time you gave them" },
            new[] { "shell", "", "runs what is typed" },
            new[] { "lab", "", "lessons; a walk or a fault only when pressed" },
            new[] { "gamer", "", "Ready to play? is about the next minutes: a day-old answer says nothing, so only when pressed" },
            new[] { "outlook", "", "7 days of History, under a second; the weather is asked online only if turned on" },
            new[] { "stream", "", "Going live? is about the next minutes: only when pressed" },
            new[] { "sports", "", "scores are asked online only if turned on; the line test is heavy traffic: only when pressed" },
            new[] { "trade", "", "prices are asked online only if turned on; Ready for the open? is about the next minutes: only when pressed" },
            new[] { "ai", "", "its own files, read in the background with the last view staying (Agents)" },
            new[] { "changes", "", "7 days of History, under a second" },
            new[] { "replay", "", "one day of History, under a second" },
            new[] { "learn", "", "lessons" },
            new[] { "windows", "", "the programs, services and start-up now, about a second" },
            new[] { "settings", "", "nothing is checked" }, new[] { "about", "", "nothing is checked" }, new[] { "points", "", "nothing is checked" },
            new[] { "phone", "", "nothing is checked; the phone page starts only when pressed" } };

        // "" when every page keeps the rule. pages: the window's own page ids; jobs: the soft run's
        internal static string Check(IEnumerable<string> pages, ICollection<string> jobs, string[][] rows)
        {
            var bad = new List<string>(); var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var g in rows.GroupBy(r => r[0]).Where(g => g.Count() > 1)) bad.Add(g.Key + ": listed twice");
            foreach (var p in pages.Distinct().Where(p => !rows.Any(r => r[0] == p))) bad.Add(p + ": no line in SoftPages - give its slow checks a soft-run job, or say why not");
            foreach (var r in rows)
            {
                var ids = r[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); if (ids.Length == 0 && r[2] == "") bad.Add(r[0] + ": no job and no reason");
                foreach (var id in ids) { used.Add(id); if (id != Drives && !(id == SoftRun.SecPrefix ? jobs.Any(j => j.StartsWith(id, StringComparison.Ordinal)) : jobs.Contains(id))) bad.Add(r[0] + ": the soft run has no job \"" + id + "\""); }
            }
            foreach (var j in jobs.Where(j => j.StartsWith(PageKeep.Prefix, StringComparison.Ordinal) && !used.Contains(j))) bad.Add(j + ": a page job no page lists");
            return string.Join("; ", bad);
        }
    }
}
