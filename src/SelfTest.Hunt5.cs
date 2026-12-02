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
                var wu = new List<string[]> { new[] { "3", "Verdict", L.T("not enough History yet to compare - AdeeboMeter needs about two days before and one day after an install"), L.T("Come back in a few days."), "w" }, new[] { "3", "How", "x", "", "i" } };
                if (FullView.CareLine(wu, 3) != L.T("Needs 2 days of history")) bad.Add("Windows Update tile: " + FullView.CareLine(wu, 3));
                var mem = new List<string[]> { new[] { "2", "Memory read back from disk", "400 pages/s", "", "w" }, new[] { "0", "Disk latency", "1 ms", "", "w" } };
                if (FullView.CareLine(mem, 2) != L.T("Memory full - Windows is using the disk")) bad.Add("Memory tile: " + FullView.CareLine(mem, 2));
                var notes = new List<string[]> { new[] { "3", "How it's counted", "one look a minute", "", "i" } };
                if (FullView.CareLine(notes, 3) != "") bad.Add("a note became the tile's line: " + FullView.CareLine(notes, 3));
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
