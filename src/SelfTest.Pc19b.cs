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
            // 21 Dec (Adeeb: "they will hit it everywhere"): the walk holds the same on any drive. A made-up tree of 2 million files
            // and 60,000 folders - one folder of 40,000 folders (the old walk held every one of them: rows, lists and names, ~40 MB)
            // - fed to the walk without touching the disk
            T("walk21: a 2-million-file tree walks in bounded memory - totals, biggest folders, going on after a stop", () =>
            {
                var bad = new List<string>();
                string root = Storage.Norm(Path.Combine(Path.GetTempPath(), "am-walk21-fake")), part = Path.Combine(Path.GetTempPath(), "am-walk21-" + Guid.NewGuid().ToString("N") + ".partial");
                long oldTicks = DateTime.UtcNow.AddDays(-400).Ticks;
                Func<int, int, int, long> size = (n, m, k) => 1 + (n * 7 + m * 3 + k) % 997;
                Func<string, bool, IEnumerable<Storage.Entry>> fake = (path, folders) => Walk21List(root, path, folders, size, oldTicks);
                var saveEvery = Storage.SaveEvery; var linkRoots = Storage.LinkRootsFor; var dataRoots = Storage.DataRootsFor;
                try
                {
                    Storage.ListFor = fake; Storage.LinkRootsFor = new[] { Path.Combine(root, "no-such-folder") }; Storage.DataRootsFor = new string[0];
                    // what it must find, counted here
                    long want = 5 * 1000L, wide = 0; var dBytes = new long[200];
                    for (int n = 0; n < 200; n++) for (int m = 0; m < 100; m++) for (int k = 0; k < 100; k++) dBytes[n] += size(n, m, k);
                    want += dBytes.Sum(); for (int i = 0; i < 40000; i++) wide += i + 1; want += wide;
                    long wantFiles = 2000000 + 40000 + 5, wantFolders = 1 + 1 + 40000 + 200 + 200 * 100;
                    // the memory: .NET's own, after a full collection, every 64th time the walk gives way
                    GC.Collect(); GC.WaitForPendingFinalizers(); long baseMem = GC.GetTotalMemory(true), peak = 0; int calls = 0;
                    var p = new Storage.Progress { AppMax = long.MaxValue };
                    p.Hold = () => { if (++calls % 64 == 0) { long g = GC.GetTotalMemory(true) - baseMem; if (g > peak) peak = g; } return 0; };
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var s = Storage.Run(root, p, null, TimeSpan.Zero, null); sw.Stop();
                    sb.AppendLine("      2,040,005 made-up files: " + sw.ElapsedMilliseconds + " ms, the walk's count " + (p.PeakHeld >> 10) + " KB, .NET memory grew at most " + (peak >> 10) + " KB");
                    if (p.TooBig || p.LowMem || s.Partial) bad.Add("the walk stopped (too big " + p.TooBig + ", low memory " + p.LowMem + ")");
                    if (peak > 24L << 20) bad.Add(".NET memory grew by " + (peak >> 20) + " MB - over the 24 MB bound");
                    if (p.PeakHeld > p.MemLean || s.Lean) bad.Add("the walk's own count reached " + (p.PeakHeld >> 20) + " MB - it went lean");
                    if (s.Files != wantFiles || s.Root.Bytes != want || s.Folders != wantFolders) bad.Add("found " + s.Files + " files, " + s.Root.Bytes + " bytes, " + s.Folders + " folders; there are " + wantFiles + ", " + want + ", " + wantFolders);
                    if (s.TypeBytes.Sum() != want || s.TypeFiles[0] != 200 * 100 * 25) bad.Add("kinds: " + s.TypeBytes.Sum() + " bytes, " + s.TypeFiles[0] + " videos");
                    // the rows: the biggest folders by size, the rest in one "N smaller folders" row, and they add up
                    var kids = s.Root.Kids; var star = kids.LastOrDefault();
                    if (kids.Count != 14 || star == null || star.Name != "*") bad.Add("the drive's rows: " + kids.Count + (star != null ? " ending " + star.Name : ""));
                    else
                    {
                        var all = dBytes.Concat(new[] { wide }).OrderByDescending(x => x).ToList();
                        var shown = kids.Where(k => k.Name != "" && k.Name != "*").Select(k => k.Bytes).ToList();
                        if (!shown.SequenceEqual(all.Take(shown.Count))) bad.Add("the kept rows aren't the biggest folders");
                        if (star.Files != 201 - shown.Count || star.Bytes != all.Skip(shown.Count).Sum()) bad.Add("\"smaller folders\": " + star.Files + " folders, " + star.Bytes + " bytes");
                        if (kids.Sum(k => k.Bytes) != s.Root.Bytes) bad.Add("the rows don't add up to the drive");
                        var w = kids.FirstOrDefault(k => k.Name == "wide");
                        if (w == null || w.Kids.Count != 14 || w.Kids[0].Bytes != 40000 || w.Kids.Last().Name != "*" || w.Kids.Last().Files != 40000 - 13 || w.Kids.Sum(k => k.Bytes) != wide) bad.Add("the folder of 40,000 folders: " + (w == null ? "no row" : w.Kids.Count + " rows, biggest " + (w.Kids.Count > 0 ? w.Kids[0].Bytes : 0)));
                    }
                    var back = Storage.Load(Storage.Save(s));
                    if (back == null || back.Root.Bytes != want) bad.Add("the kept walk didn't read back");
                    // stopped inside the wide folder, then gone on: the same as one walk
                    Storage.SaveEvery = TimeSpan.Zero;
                    int inWide = 0; var p1 = new Storage.Progress { AppMax = long.MaxValue }; p1.Hold = () => { if ((p1.Now ?? "").IndexOf("\\wide\\w", StringComparison.Ordinal) >= 0 && ++inWide >= 2) p1.Stop = true; return 0; };   /* asked every 256 entries: the second time inside the wide folder */
                    var s1 = Storage.Run(root, p1, null, TimeSpan.Zero, part);
                    if (!s1.Partial || !File.Exists(part)) bad.Add("(the test's stop inside the wide folder didn't happen)");
                    else
                    {
                        Storage.SaveEvery = saveEvery;
                        var s2 = Storage.Run(root, new Storage.Progress { AppMax = long.MaxValue }, null, TimeSpan.Zero, part);
                        if (s2.Partial || s2.Files != wantFiles || s2.Root.Bytes != want || s2.Folders != wantFolders) bad.Add("went on to " + s2.Files + " files, " + s2.Root.Bytes + " bytes, " + s2.Folders + " folders");
                        var w2 = s2.Root.Kids.FirstOrDefault(k => k.Name == "wide");
                        if (w2 == null || w2.Kids.Sum(k => k.Bytes) != wide || w2.Kids[0].Bytes != 40000 || w2.Kids.Last().Files != 40000 - 13) bad.Add("after going on, the wide folder's rows differ");
                        if (s2.Root.Kids.Sum(k => k.Bytes) != s2.Root.Bytes) bad.Add("after going on, the rows don't add up");
                    }
                    // the safety net still works: a walk past its own limit stops as too big
                    var p3 = new Storage.Progress { MemLean = 1024, MemStop = 2048, AppMax = long.MaxValue };
                    var s3 = Storage.Run(root, p3, null, TimeSpan.Zero, null);
                    if (!p3.TooBig || !s3.Partial) bad.Add("a walk past a tiny limit didn't stop as too big");
                }
                finally
                {
                    Storage.ListFor = null; Storage.SaveEvery = saveEvery; Storage.LinkRootsFor = linkRoots; Storage.DataRootsFor = dataRoots;
                    try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            T("walk21: a wait written before the bounded walk is cleared; new waits say why and hold", () =>
            {
                var bad = new List<string>(); string drive = "zq9walk21\\", f = Storage.FileFor(drive, ".wait");
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    File.WriteAllText(f, DateTime.UtcNow.AddDays(5).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));   /* the old code's week after "too big" */
                    if (DriveCheck.Waiting(drive)) bad.Add("an old too-big wait still holds");
                    if (File.Exists(f)) bad.Add("an old wait wasn't cleared");
                    DriveCheck.SetWait(drive, "toobig");
                    if (!DriveCheck.Waiting(drive)) bad.Add("a new too-big wait doesn't hold");
                    if (!File.Exists(f) || File.ReadAllText(f).Split('\t').Length != 3) bad.Add("a new wait doesn't say why");
                    DriveCheck.SetWait(drive, "lowmem");
                    if (!DriveCheck.Waiting(drive) || DriveCheck.WaitHolds(File.ReadAllText(f), DateTime.UtcNow.AddHours(3))) bad.Add("a low-memory pause isn't a 2-hour wait");
                    DriveCheck.SetWait(drive, "");
                    if (File.Exists(f) || DriveCheck.Waiting(drive)) bad.Add("a finished walk didn't clear the wait");
                }
                finally { try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                if (bad.Count > 0) throw new InvalidOperationException(string.Join("; ", bad));
            });
            // off unless ADEEBOMETER_WALK_REAL names a folder or drive: walks it for real (read-only, nothing kept) and says how it went
            T("walk21: real drive walk (ADEEBOMETER_WALK_REAL)", () =>
            {
                string real = Environment.GetEnvironmentVariable("ADEEBOMETER_WALK_REAL"); if (string.IsNullOrEmpty(real)) return;
                GC.Collect(); GC.WaitForPendingFinalizers(); long baseMem = GC.GetTotalMemory(true), peak = 0; int calls = 0;
                var p = new Storage.Progress { AppMax = long.MaxValue };
                p.Hold = () => { if (++calls % 64 == 0) { long g = GC.GetTotalMemory(true) - baseMem; if (g > peak) peak = g; } return 0; };
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var s = Storage.Run(real, p, null, TimeSpan.Zero, null); sw.Stop();
                sb.AppendLine("      real walk " + real + ": " + s.Files + " files, " + s.Folders + " folders, " + Storage.Size(s.Counted) + " counted of " + Storage.Size(s.Used) + " used, " + s.BlockedCount + " unreadable, " + (sw.ElapsedMilliseconds / 1000) + " s");
                sb.AppendLine("      real walk memory: the walk's count " + (p.PeakHeld >> 10) + " KB, .NET memory grew at most " + (peak >> 10) + " KB, app private peak " + (p.PeakApp >> 20) + " MB; kept file " + (Storage.Save(s).Length >> 10) + " KB; lean " + s.Lean + ", too big " + p.TooBig);
                if (p.TooBig || s.Partial || peak > 24L << 20) throw new InvalidOperationException("the real walk stopped or grew past 24 MB");
            });
        }
        // the made-up tree of the walk21 check: root\wide (40,000 folders of one file), root\d000..d199, each e000..e099 of 100 files
        static IEnumerable<Storage.Entry> Walk21List(string root, string path, bool folders, Func<int, int, int, long> size, long ticks)
        {
            string rel = path.Length > root.Length ? path.Substring(root.Length).Trim('\\') : "";
            string[] parts = rel == "" ? new string[0] : rel.Split('\\');
            var dir = FileAttributes.Directory; var file = FileAttributes.Normal;
            if (parts.Length == 0)
            {
                if (folders) { yield return new Storage.Entry { Name = "wide", Attr = dir }; for (int n = 0; n < 200; n++) yield return new Storage.Entry { Name = "d" + n.ToString("000"), Attr = dir }; }
                else for (int i = 0; i < 5; i++) yield return new Storage.Entry { Name = "r" + i + ".txt", Attr = file, Length = 1000, WriteUtc = ticks };
                yield break;
            }
            if (parts[0] == "wide")
            {
                if (parts.Length == 1) { if (folders) for (int i = 0; i < 40000; i++) yield return new Storage.Entry { Name = "w" + i.ToString("00000"), Attr = dir }; }
                else if (!folders) yield return new Storage.Entry { Name = "one.dat", Attr = file, Length = int.Parse(parts[1].Substring(1), System.Globalization.CultureInfo.InvariantCulture) + 1, WriteUtc = ticks };
                yield break;
            }
            int dn = int.Parse(parts[0].Substring(1), System.Globalization.CultureInfo.InvariantCulture);
            if (parts.Length == 1) { if (folders) for (int m = 0; m < 100; m++) yield return new Storage.Entry { Name = "e" + m.ToString("000"), Attr = dir }; yield break; }
            int em = int.Parse(parts[1].Substring(1), System.Globalization.CultureInfo.InvariantCulture);
            if (!folders) for (int k = 0; k < 100; k++) yield return new Storage.Entry { Name = "f" + k + (k % 4 == 0 ? ".mp4" : ".txt"), Attr = file, Length = size(dn, em, k), WriteUtc = ticks };
        }
    }
}
