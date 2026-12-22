// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 19 Dec PC review fixes - My storage and the weekly drive check
    static partial class SelfTest
    {
        static partial void Pc19bTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            T("pc19: what grew - a folder only in one check's list counts only when it was really absent", () =>
            {
                var bad = new List<string>(); long MB = 1L << 20, GB = 1L << 30;
                var h = new DriveCheck.History();
                h.Checks.Add(new[] { DateTime.UtcNow.AddDays(-7).Ticks, 100 * GB, 500 * GB }); h.Checks.Add(new[] { DateTime.UtcNow.Ticks, 100 * GB + 300 * MB, 500 * GB });
                h.Before["C:\\Users"] = 50 * GB; h.Before["C:\\Users\\me"] = 40 * GB; h.Before["C:\\Users\\me\\old"] = 2 * GB;
                h.Now["C:\\Users"] = 50 * GB + 300 * MB; h.Now["C:\\Users\\me"] = 40 * GB + 300 * MB;
                h.Now["C:\\Users\\me\\big"] = 5 * GB;     /* left out of last week's list (pruned), not new */
                h.Now["C:\\Users\\me\\new"] = 300 * MB;   /* really new: its parent grew by all of it */
                h.Now["C:\\Games"] = 250 * MB;            /* a new top folder: the drive grew by more */
                var d = DriveCheck.Delta(h, "C:\\Users\\me\\big"); if (d != null) bad.Add("a pruned 5 GB folder grew by " + d);
                d = DriveCheck.Delta(h, "C:\\Users\\me\\new"); if (d != 300 * MB) bad.Add("a new folder: " + d);
                d = DriveCheck.Delta(h, "C:\\Games"); if (d != 250 * MB) bad.Add("a new top folder: " + d);
                d = DriveCheck.Delta(h, "C:\\Users\\me\\old"); if (d != null) bad.Add("a 2 GB folder left out of this week's list shrank by " + d);
                d = DriveCheck.Delta(h, "C:\\Users\\me"); if (d != 300 * MB) bad.Add("in both lists: " + d);
                var grew = DriveCheck.Grew(h, 10);
                if (grew.Any(c => c.Path.EndsWith("big", StringComparison.Ordinal) || c.Path.EndsWith("old", StringComparison.Ordinal))) bad.Add("Grew lists a folder that was only left out");
                if (DriveCheck.AppDelta(h, new Storage.App { Install = "C:\\Users\\me\\big" }) != 0) bad.Add("My apps' +X counted a pruned install folder");
                var h2 = new DriveCheck.History(); h2.Before["D:\\a"] = 20 * GB; h2.Now["D:\\a"] = 20 * GB; h2.Now["D:\\a\\x\\y"] = 3 * GB;
                if (DriveCheck.Delta(h2, "D:\\a\\x\\y") != null) bad.Add("a parent in neither list still told a change");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: a walk that failed or ran out of memory waits before the weekly check starts it again", () =>
            {
                var bad = new List<string>(); var now = DateTime.UtcNow;
                if (DriveCheck.WaitDays("toobig") != DriveCheck.WeekDays || DriveCheck.WaitDays("failed") != 1 || DriveCheck.WaitDays("unreadable") != 1) bad.Add("the waits");
                if (DriveCheck.WaitDays("stopped") != 0 || DriveCheck.WaitDays("") != 0) bad.Add("a stopped or finished walk must not wait");
                if (!DriveCheck.WaitHolds(now.AddHours(20).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), now)) bad.Add("a wait 20 h on doesn't hold");
                if (DriveCheck.WaitHolds(now.AddHours(-1).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), now)) bad.Add("a wait that ended still holds");
                if (DriveCheck.WaitHolds(now.AddDays(60).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), now)) bad.Add("a wait far ahead (clock moved back) holds");
                if (DriveCheck.WaitHolds("junk", now) || DriveCheck.WaitHolds("", now) || DriveCheck.WaitHolds(null, now)) bad.Add("a damaged wait file holds");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: a stopped walk - Stop in the last folder keeps the progress; a resume keeps the newest change and old temp", () =>
            {
                var bad = new List<string>();
                string box = Path.Combine(Path.GetTempPath(), "am-pc19b-" + Guid.NewGuid().ToString("N")), part = box + ".partial";
                string box2 = box + "-2", part2 = box2 + ".partial";
                var saveEvery = Storage.SaveEvery; var linkRoots = Storage.LinkRootsFor; var dataRoots = Storage.DataRootsFor;
                try
                {
                    Storage.LinkRootsFor = new[] { Path.Combine(box, "no-such-folder") }; Storage.SaveEvery = TimeSpan.Zero;
                    // Stop lands on the last file of the last folder (every 256 entries the walk asks Hold)
                    Directory.CreateDirectory(Path.Combine(box, "a")); Directory.CreateDirectory(Path.Combine(box, "b"));
                    File.WriteAllBytes(Path.Combine(box, "a", "one.txt"), new byte[10]);
                    for (int i = 0; i < 255; i++) File.WriteAllBytes(Path.Combine(box, "b", "f" + i + ".txt"), new byte[10]);
                    var p = new Storage.Progress(); p.Hold = () => { p.Stop = true; return 0; };
                    var s = Storage.Run(box, p, null, TimeSpan.Zero, part);
                    if (!p.Stop) bad.Add("(the test's Stop never came)");
                    else { if (!s.Partial) bad.Add("Stop in the last folder: the walk didn't say it stopped"); if (!File.Exists(part)) bad.Add("Stop in the last folder: the saved progress was deleted"); }
                    // an app folder: its own file is new, its folders old; the walk stops inside the second folder and goes on
                    string app = Path.Combine(box2, "Local", "App"); Directory.CreateDirectory(Path.Combine(app, "s1")); Directory.CreateDirectory(Path.Combine(app, "s2"));
                    File.WriteAllBytes(Path.Combine(app, "new.txt"), new byte[10]);
                    var old = DateTime.UtcNow.AddDays(-100);
                    for (int i = 0; i < 3; i++) { string f = Path.Combine(app, "s1", "o" + i + ".txt"); File.WriteAllBytes(f, new byte[10]); File.SetLastWriteTimeUtc(f, old); }
                    for (int i = 0; i < 400; i++) { string f = Path.Combine(app, "s2", "o" + i + ".txt"); File.WriteAllBytes(f, new byte[10]); File.SetLastWriteTimeUtc(f, old); }
                    Storage.DataRootsFor = new[] { Path.Combine(box2, "Local") }; Storage.LinkRootsFor = new[] { Path.Combine(box2, "no-such-folder") };
                    var p2 = new Storage.Progress(); p2.Hold = () => { p2.Stop = true; return 0; };
                    var s2 = Storage.Run(box2, p2, null, TimeSpan.Zero, part2);
                    if (!s2.Partial || !File.Exists(part2)) bad.Add("(the test's walk didn't stop inside the app folder)");
                    else
                    {
                        if (!File.ReadAllText(part2).Contains("\ntempold\t")) bad.Add("the saved progress has no old temp files");
                        var s3 = Storage.Run(box2, new Storage.Progress(), null, TimeSpan.Zero, part2);
                        var rec = s3.Data.FirstOrDefault(x => string.Equals(x.Path.TrimEnd('\\'), Storage.Norm(app), StringComparison.OrdinalIgnoreCase));
                        if (rec == null) bad.Add("no record for the app folder after going on");
                        else if (rec.Newest < DateTime.UtcNow.AddDays(-1).Ticks) bad.Add("after going on the app folder's newest change is " + (rec.Newest == 0 ? "unknown" : new DateTime(rec.Newest, DateTimeKind.Utc).ToString("d MMM yyyy")) + " - it would be called a leftover");
                    }
                }
                finally
                {
                    Storage.SaveEvery = saveEvery; Storage.LinkRootsFor = linkRoots; Storage.DataRootsFor = dataRoots;
                    foreach (var dd in new[] { box, box2 }) try { Directory.Delete(dd, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    foreach (var ff in new[] { part, part2 }) try { File.Delete(ff); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("pc19: My storage - a kept walk looked at is marked opened; a stale crumb never throws; the page mirrored in Arabic", () =>
            {
                var bad = new List<string>();
                // the 90 days count from the last look
                string drive = "zq9pc19\\", f = Storage.FileFor(drive);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f, "storage\t3\n");
                    File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-120)); File.SetLastAccessTimeUtc(f, DateTime.UtcNow.AddDays(-120));
                    Storage.Opened(drive);
                    if (DateTime.UtcNow - File.GetLastAccessTimeUtc(f) > TimeSpan.FromHours(1)) bad.Add("looking at a kept walk didn't mark it opened");
                }
                finally { try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                // the trail: a walk that finished reset it to one crumb - an old crumb's click does nothing
                Storage.Node r = new Storage.Node { Name = "C:\\" }, a = new Storage.Node { Name = "a" }, b = new Storage.Node { Name = "b" };
                var trail = new List<Storage.Node> { r, a, b };
                if (!FullView.TrailBack(trail, 0, r) || trail.Count != 1) bad.Add("back to the root");
                trail = new List<Storage.Node> { new Storage.Node { Name = "C:\\" } };
                try { if (FullView.TrailBack(trail, 1, a) || FullView.TrailBack(trail, 0, r) || trail.Count != 1) bad.Add("a stale crumb changed the new trail"); }
                catch (ArgumentException e) { bad.Add("a stale crumb threw: " + e.Message); }
                // right to left: a piece at the same place from the other side; the header's numbers say their day
                var box = new RectangleF(10, 0, 100, 50); var m = FullView.Mir(new RectangleF(20, 5, 30, 10), box, true);
                if (m.X != 70 || m.Width != 30 || m.Y != 5) bad.Add("mirrored to " + m);
                if (FullView.Mir(new RectangleF(20, 5, 30, 10), box, false).X != 20) bad.Add("left to right moved");
                if (FullView.Mir(m, box, true) != new RectangleF(20, 5, 30, 10)) bad.Add("mirrored twice isn't where it started (My storage places the next button from it)");
                var chip = FullView.Mir(new RectangleF(10, 0, 40, 44), box, true); if (chip.Right != box.Right) bad.Add("the first drive chip isn't at the right edge in Arabic");
                if (FullView.CheckDay(DateTime.Now, DateTime.Now) != "") bad.Add("today's check says its day");
                if (FullView.CheckDay(DateTime.Now.AddDays(-6), DateTime.Now) == "") bad.Add("a 6-day-old check's used and free don't say when");
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("kept pages: My storage opens on the kept walk without walking, says when, Check again walks again; the daily soft run walks it", () =>
            {
                var bad = new List<string>(); var now = new DateTime(2026, 12, 21, 18, 0, 0);
                if (!DriveCheck.DailyDue(now.AddHours(-22), now, -1) || DriveCheck.DailyDue(now.AddHours(-3), now, -1)) bad.Add("daily while away");
                if (DriveCheck.DailyDue(now.AddHours(-22), now, -2)) bad.Add("the soft run off still walks daily");
                if (!DriveCheck.DailyDue(now.AddHours(-10), now, 13) || DriveCheck.DailyDue(now.AddHours(-10), now.Date.AddHours(9), 13)) bad.Add("by the soft run's hour");
                if (FullView.LowLevel(500L << 30, 30L << 30) != 1 || FullView.LowLevel(500L << 30, 20L << 30) != 2 || FullView.LowLevel(500L << 30, 200L << 30) != -1 || FullView.LowLevel(0, 0) != -1) bad.Add("low free space");
                var root = new Storage.Node { Name = "zq9kept\\", Path = "zq9kept\\", Bytes = 1L << 30 }; root.Kids.Add(new Storage.Node { Name = "Users", Path = "zq9kept\\Users", Bytes = 1L << 30 });
                var kept = new Storage.Scan { Drive = "zq9kept\\", At = DateTime.Now.AddHours(-2), Total = 100L << 30, Free = 4L << 30, Counted = 1L << 30, Root = root };
                PageKeep.Testing = true;
                try { using (var v = new FullView(SystemIcons.Application, M)) { var d = v.StorageKeptCheck(kept); if (d != "") bad.Add(d); } }
                finally { PageKeep.Testing = false; }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
        }
    }
}
