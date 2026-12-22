// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "150 is correct ... make some items 6 months only, and have settings on how much they want to keep, and show
    // them where it's saved and how much we will consume"). Three groups, each kept as long as Settings > History & data says:
    //   minutes  - the minute history (its own setting, Keep history for)
    //   records  - events, incidents and their recordings, the daily summary, the line's hourly and daily lines (1 year)
    //   programs - program sessions, the busiest programs each hour, pinned sites, folder growth (6 months)
    // and one size limit for all of it (150 MB). Over the limit, the oldest goes first, in this order: recordings (the newest 20
    // stay), programs, records, then minute days older than 30 days - never this month's files. Checked every night.
    static class Keep
    {
        public static readonly int[] RecordMonths = { 3, 6, 12 }, ProgramMonths = { 1, 3, 6, 12 }, CapMbs = { 50, 100, 150, 250 };
        static readonly string[] RecordFiles = { "events", "incidents", "daily" }, ProgramFiles = { "apps", "sessions", "sites", "agents", "agentline", "aidays", "aistore" };
        public sealed class Use { public long Minutes, Records, Programs, Storage; public long All { get { return Minutes + Records + Programs + Storage; } } }
        // what each group takes now (the data folder's walks of the drives count as storage)
        public static Use Sizes()
        {
            var u = new Use();
            try
            {
                u.Minutes = History.Bytes();
                if (Directory.Exists(Ledger.Dir))
                    foreach (var f in new DirectoryInfo(Ledger.Dir).GetFiles("*", SearchOption.AllDirectories))
                    {
                        string n = f.Name;
                        if (ProgramFiles.Any(p => n.StartsWith(p + "-", StringComparison.Ordinal)) || n.StartsWith("folders-", StringComparison.Ordinal)) u.Programs += f.Length; else u.Records += f.Length;
                    }
                if (Directory.Exists(Program.DataDir))
                    foreach (var f in new DirectoryInfo(Program.DataDir).GetFiles("storage-*")) u.Storage += f.Length;
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; }
            return u;
        }
        static DateTime MonthOf(string name, int at) { DateTime m; return name.Length >= at + 7 && DateTime.TryParseExact(name.Substring(at, 7), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out m) ? m : DateTime.MaxValue; }
        // the monthly files of a group, oldest first: { path, month }
        static List<Tuple<string, DateTime>> Monthly(string[] kinds, bool folders)
        {
            var l = new List<Tuple<string, DateTime>>();
            if (!Directory.Exists(Ledger.Dir)) return l;
            foreach (var f in Directory.GetFiles(Ledger.Dir, "*.csv"))
            {
                string n = Path.GetFileName(f);
                foreach (var k in kinds) if (n.StartsWith(k + "-", StringComparison.Ordinal) && n.Length == k.Length + 12) l.Add(Tuple.Create(f, MonthOf(n, k.Length + 1)));
                if (folders && n.StartsWith("folders-", StringComparison.Ordinal) && n.Length == 21) l.Add(Tuple.Create(f, MonthOf(n, 10)));
            }
            return l.Where(x => x.Item2 != DateTime.MaxValue).OrderBy(x => x.Item2).ThenBy(x => x.Item1, StringComparer.Ordinal).ToList();
        }
        // every night: the keep times, then the size limit; says what it took away (the self-test reads it)
        public static List<string> Nightly()
        {
            if (!ClockGuard.MayDelete) return new List<string>();   /* 21 Dec (Tomas 3): nothing goes by age on a clock that can't be trusted */
            var said = new List<string>(); var thisMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            Func<int, DateTime> cutOf = months => thisMonth.AddMonths(-(Math.Max(1, months) - 1));   /* 6 months: this month and the 5 before */
            foreach (var f in Monthly(RecordFiles, false)) if (f.Item2 < cutOf(Cfg.KeepRecords)) Del(f.Item1, said);
            foreach (var f in Monthly(ProgramFiles, true)) if (f.Item2 < cutOf(Cfg.KeepPrograms)) Del(f.Item1, said);
            Recorder.Cap(Cfg.KeepRecords);
            long cap = (long)Math.Max(20, Cfg.HistCapMb) << 20; var u = Sizes(); long all = u.All;
            if (all <= cap) return said;
            Program.Log("history: " + (all >> 20) + " MB is over the " + Cfg.HistCapMb + " MB limit - the oldest goes");
            try
            {
                string rec = Path.Combine(Ledger.Dir, "rec");
                if (Directory.Exists(rec)) foreach (var f in new DirectoryInfo(rec).GetFiles("*.csv.gz").OrderByDescending(x => x.LastWriteTimeUtc).Skip(20).OrderBy(x => x.LastWriteTimeUtc)) { if (all <= cap) break; all -= f.Length; Del(f.FullName, said); }
                foreach (var f in Monthly(ProgramFiles, true).Concat(Monthly(RecordFiles, false))) { if (all <= cap) break; if (f.Item2 >= thisMonth) continue; all -= new FileInfo(f.Item1).Length; Del(f.Item1, said); }
                if (all > cap && Directory.Exists(History.Dir))
                {
                    var cut = DateTime.Today.AddDays(-30);
                    foreach (var f in new DirectoryInfo(History.Dir).GetFiles().Where(x => { DateTime d; return x.Name.Length >= 10 && DateTime.TryParseExact(x.Name.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d < cut; }).OrderBy(x => x.Name, StringComparer.Ordinal))
                    { if (all <= cap) break; all -= f.Length; Del(f.FullName, said); }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("history limit: " + e.Message); }
            return said;
        }
        static void Del(string f, List<string> said) { try { File.Delete(f); said.Add(Path.GetFileName(f)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        public static string Mb(long b) { double mb = b / 1048576.0; return mb < 10 ? mb.ToString("0.#", CultureInfo.CurrentCulture) + " MB" : mb.ToString("0", CultureInfo.CurrentCulture) + " MB"; }
    }
}
