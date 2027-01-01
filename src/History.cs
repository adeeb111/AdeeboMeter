// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // History (on by default, Settings: 1-180 days, rolling): one line a minute (worst level, averages and peaks) plus every
    // event, one file per day in the data folder's history (%LOCALAPPDATA%\AdeeboMeter\history when installed). Today stays plain text; older days are compressed
    // (.csv.gz, ~15 KB a day) and only opened when you look at them. Every night anything older than your setting goes.
    static class History
    {
        public static string Dir { get { return DirOverride ?? Path.Combine(Program.DataDir, "history"); } }
        internal static string DirOverride;   /* the self-test: a folder of its own */   /* a portable copy keeps its own (data\history beside it); installed: %LOCALAPPDATA%\AdeeboMeter\history */
        static readonly object k = new object(); static DateTime lastPrune = DateTime.UtcNow;   /* review: start-up runs the first tidy (45 s later on a light PC) */ static readonly char[] CommaSep = { ',' };
        static string Name(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        static string FileFor(DateTime d, string kind) { return Path.Combine(Dir, Name(d) + (kind == "ev" ? "-events" : "") + ".csv"); }
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture); }

        // One minute. Columns: time, level, cpu, mem, down, gw, net, wifi, up, gwMax, netMax, loss %, link Mb/s, MB down, MB up, network
        static readonly TimeSpan OneDay = TimeSpan.FromDays(1);   /* a time of day outside 0-24 h is a damaged line: skipped, never a crash */
        public const int Cols = 15;   /* numeric columns after the time (index 1..14 in Day.M rows; index 0 is seconds of day) */
        public const int GwLost = Cols;   /* one more in a row that was read: the router's lost checks, %, NaN when the file doesn't have it */
        public static void Minute(DateTime t, double[] v, string net, double diskMs, double faults, string link = "", string why = "", double gwLost = double.NaN)
        {
            if (Cfg.History) Write(FileFor(t, "m"), MinuteLine(t, v, net, diskMs, faults, link, why, gwLost));
        }
        internal static string MinuteLine(DateTime t, double[] v, string net, double diskMs, double faults, string link, string why, double gwLost = double.NaN)
        {
            var sb = new StringBuilder(t.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            for (int i = 0; i < Cols - 1; i++) sb.Append(',').Append(i < v.Length ? N(v[i]) : "");
            sb.Append(',').Append((net ?? "").Replace(',', ' ')).Append(',').Append(N(diskMs)).Append(',').Append(N(faults));   /* the PC: disk ms per request, pages read back from disk per second */
            sb.Append(',').Append(((int)TimeZoneInfo.Local.GetUtcOffset(t).TotalMinutes).ToString(CultureInfo.InvariantCulture));   /* AM-CG-269: the UTC offset, so the hour the clocks go back is told apart */
            sb.Append(',').Append((link ?? "").Replace(',', ' '));   /* 1.1.8: w / e (+v for a VPN) - Compare my connections */
            sb.Append(',').Append((why ?? "").Replace(',', ' '));   /* 22 Dec: what the judge named - Replay says the cause, not only the level */
            sb.Append(',').Append(N(gwLost));   /* 1 Jan 2027: % of the router's own checks lost. Last, so older versions read past it; a file without it reads "not measured" */
            return sb.ToString();
        }
        public static void Event(int lv, string kind, string text)
        {
            if (Report.Active) return;   /* --report writes only the file it was asked for */
            if (!Cfg.History) return;
            var now = DateTime.Now;   /* 19 Dec: one clock read - just before midnight, the file and the time agree */
            Write(FileFor(now, "ev"), now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "," + lv.ToString(CultureInfo.InvariantCulture) + "," + kind + "," + (text ?? "").Replace('\n', ' ').Replace("\r", ""));
        }
        static readonly Dictionary<string, List<string>> waiting = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);   /* lines waiting for their file (guarded by k) */
        static void Write(string file, string line)
        {
            AppendOrWait(file, line);
            if (Clock.Since(lastPrune).TotalHours > 6) { lastPrune = DateTime.UtcNow; System.Threading.ThreadPool.QueueUserWorkItem(delegate { Tidy(); }); }   /* never on the 1-second sampler */
        }
        // one line to one file, now or as soon as the file can be written: held by another program, write-protected, or on a stick
        // that was pulled (21 Dec, Tomas 8: only the first of the three waited). The ledger's lines go this way too.
        internal static void AppendOrWait(string file, string line)
        {
            lock (k)
            {
                try
                {
                    // memory hunt 13 Dec: the folder is made once per folder (not on every line); if it went away meanwhile, made again and written once more
                    
                    // 19 Dec: a line that couldn't be written (the day file open in another reader) waits and goes with the next one - never lost
                    string text; List<string> mine; if (waiting.TryGetValue(file, out mine)) { mine.Add(line); text = string.Join("\r\n", mine) + "\r\n"; } else text = line + "\r\n";
                    try
                    {
                        try { File.AppendAllText(file, text); }
                        catch (DirectoryNotFoundException) { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.AppendAllText(file, text); }
                        waiting.Remove(file); if (waiting.Count > 0) FlushWaiting(); if (waiting.Count == 0) failedSince = DateTime.MinValue;
                    }
                    catch (Exception e)
                    {
                        if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                        if (mine == null) waiting[file] = mine = new List<string> { line };
                        if (mine.Count > 240) mine.RemoveAt(0);   /* four hours at most */
                        if (failedSince == DateTime.MinValue) failedSince = Clock.Mono;
                        if (!saidNotSaved && (Clock.Mono - failedSince).TotalMinutes >= 3)   /* a scanner lets go in seconds; this is a stick, a share or its rights */
                        {
                            saidNotSaved = true; NotSavedSaid++; string root = Path.GetPathRoot(file);
                            System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { Notes.Log("disk", 1, string.Format(L.T("History isn't being saved - {0} can't be written to. The last 4 hours are held in memory until it can."), root), "", ""); } catch (Exception x) { if (x is OutOfMemoryException) throw; Program.Log("history: " + x.Message); } });
                        }
                        throw;
                    }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("history: " + e.Message); }
            }
        }
        static DateTime failedSince = DateTime.MinValue; static bool saidNotSaved; internal static int NotSavedSaid;   /* said once a run, on What's happened */
        // what waits for the other files (yesterday's, the ledger's) - tried when one file could be written again; caller holds k
        static void FlushWaiting()
        {
            foreach (var f in waiting.Keys.ToList())
                try { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.AppendAllText(f, string.Join("\r\n", waiting[f]) + "\r\n"); waiting.Remove(f); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        internal static int Waiting { get { lock (k) return waiting.Values.Sum(l => l.Count); } }
        internal static void DropWaiting(string dir) { lock (k) foreach (var f in waiting.Keys.Where(f => dir == null || string.Equals(Path.GetDirectoryName(f), dir, StringComparison.OrdinalIgnoreCase)).ToList()) waiting.Remove(f); }
        internal static void WaitingForTest(double minutes) { lock (k) { saidNotSaved = false; if (failedSince != DateTime.MinValue) failedSince = failedSince.AddMinutes(-minutes); } }

        // Rolling delete by the day in the file name, then compress every finished day.
        public static void Tidy()
        {
            // keeping 180 days: before the oldest days go, the six-month review is written once (Toolbox > Six months on your network)
            try { Ledger.Nightly(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger nightly: " + e.Message); }   /* 20 Dec: the hourly lines, the slow week, the year kept */
            // 21 Dec (Tomas 3-6): one judge of the clock (ClockGuard) - while it can't be trusted nothing goes by age and no review is written
            bool good = ClockGuard.Good; if (good) ClockGuard.SetAside(Dir, AheadDay);
            if (good && Cfg.HistoryDays >= 180) OverTime.BeforeRollOff();
            GameHistory.TidyNow();
            TidyData();
            lock (k)
            {
                try
                {
                    if (!Directory.Exists(Dir)) return;
                    var cut = DateTime.Today.AddDays(-(Math.Max(1, Cfg.HistoryDays) - 1));
                    // hunt 19 T5-2: kept days count back from the newest day written, too - a clock set forward (or a long break) never
                    // deletes the last days of history in one go; they leave as new days arrive
                    DateTime newest = DateTime.MinValue;
                    foreach (var f0 in Directory.GetFiles(Dir)) { string n0 = Path.GetFileName(f0); DateTime d0; if (n0.Length >= 10 && DateTime.TryParseExact(n0.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d0) && d0 <= DateTime.Today && d0 > newest) newest = d0; }
                    if (newest != DateTime.MinValue) { var keepFrom = newest.AddDays(-(Math.Max(1, Cfg.HistoryDays) - 1)); if (keepFrom < cut) cut = keepFrom; }
                    foreach (var f in Directory.GetFiles(Dir))
                    {
                        string n = Path.GetFileName(f), day = n.EndsWith(".packing", StringComparison.OrdinalIgnoreCase) ? f.Substring(0, f.Length - ".packing".Length) : f;
                        try
                        {
                            DateTime d;
                            if (n.Length < 10 || !DateTime.TryParseExact(n.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                            if (!File.Exists(f)) continue;   /* its day was packed a moment ago, with its .packing */
                            if (good && !Cfg.Unread && d < cut) { File.Delete(f); continue; }
                            // QA 21 Dec (BUG-13): a .packing left by a pack that stopped is finished now, whatever the day; a finished day's .csv is packed
                            if (day != f || (d < DateTime.Today && n.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))) Pack(day);
                        }
                        // one damaged day never stops the others: it's left as it is (its temp file removed), the rest go on
                        catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("history tidy " + n + ": " + e.Message); try { File.Delete(day + ".gz.tmp"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                    }
                }
                catch (Exception e) { Program.Log("history tidy: " + e.Message); }
            }
        }
        // a day file dated after tomorrow: written while the clock was ahead
        internal static bool AheadDay(string name) { DateTime d; return name.Length >= 10 && DateTime.TryParseExact(name.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d > DateTime.Today.AddDays(1); }
        // Other kept files that only ever grew: old lab drawings (redrawn when opened), old ISP reports (newest 20 stay),
        // reports refused by the server (90 days). Runs with the 6-hourly tidy, off the sampler.
        static DateTime dataTidied = DateTime.UtcNow;   /* start-up already tidied */
        public static void TidyDataSoon()
        {
            if (Clock.Since(dataTidied).TotalHours < 6) return; dataTidied = DateTime.UtcNow;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { TidyData(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("data tidy: " + e.Message); } });
        }
        public static void TidyData()
        {
            if (!ClockGuard.Good) return;
            string d = Program.DataDir;
            foreach (var pat in new[] { "mk-*.txt", "storage-*" }) foreach (var f in SafeFiles(d, pat)) ClockGuard.Restamp(f);   /* 21 Dec (Tomas 4): saved while the clock was ahead - its age starts today */
            Prune(Path.Combine(d, "lab"), "chain-*.json", 30, 0);
            Prune(Path.Combine(d, "lab"), "world-*.json", 30, 0);
            Prune(Path.Combine(d, "reports"), "ISP-report-*.html", 0, 20); foreach (var fun in new[] { "Therapy-*.md", "Therapy-*.html", "Letter-*", "Roast-*.png" }) Prune(Path.Combine(d, "reports"), fun, 0, 20);   /* 19 Dec (cleanup pass): each run of the fun reports writes a new file - the newest 20 of each stay */
            Prune(Path.Combine(d, "outbox", "not-sent"), "*", 0, 500);   /* final check M-6: a refused report kept here is the only copy - never deleted for its age, only past 500 */
            /* review r3: a save cut off by a power cut or a kill leaves <name>.<8 hex>.tmp / .old (SafeFile, ReplaceFile) - a day later they go */
            foreach (var dir in new[] { d, Program.WriteDir }.Distinct()) { Prune(dir, "*.????????.tmp", 1, 0); Prune(dir, "*.????????.old", 1, 0); Prune(dir, ".*.????????.part", 1, 0); }
            /* 19 Dec (cleanup pass): every 6 h with History on or off, not only at start - leftovers of a run cut short, the
               lab's Edge caches, and price history for a market you stopped watching 4 months ago */
            Program.TidyTmp();
            try { LabLink.TidyProfile(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("lab profile tidy: " + e.Message); }
            foreach (var f in SafeFiles(d, "mk-*.txt")) if (!Path.GetFileName(f).StartsWith("mk-calls", StringComparison.OrdinalIgnoreCase) && Clock.Age(File.GetLastWriteTime(f)).TotalDays > 120) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static string[] SafeFiles(string dir, string pattern) { try { return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern) : new string[0]; } catch (IOException) { return new string[0]; } catch (UnauthorizedAccessException) { return new string[0]; } }
        // deletes files older than maxDays (0 = no age limit), and beyond the newest `keep` (0 = no count limit); returns how many went
        public static int Prune(string dir, string pattern, int maxDays, int keep)
        {
            int gone = 0;
            try
            {
                if (!Directory.Exists(dir)) return 0;
                var files = new DirectoryInfo(dir).GetFiles(pattern).OrderByDescending(f => f.LastWriteTimeUtc).ToList();
                var cut = DateTime.UtcNow.AddDays(-maxDays);
                for (int i = 0; i < files.Count; i++)
                    if ((keep > 0 && i >= keep) || (maxDays > 0 && files[i].LastWriteTimeUtc < cut))
                        try { files[i].Delete(); gone++; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("data tidy " + pattern + ": " + e.Message); }
            return gone;
        }
        // Moves a day's plain lines (<day>.csv, and a <day>.csv.packing a stopped pack left) into <day>.csv.gz. Caller holds k.
        // QA 21 Dec (BUG-13): one step counts - the .gz replaced in one go with the old day plus the new lines at its end. Cut off
        // before it, nothing changed; after it, the leftovers are exactly the end of the .gz, which is how the next pass (or the
        // next read) knows they're in, and only deletes them - never added twice, never left unread.
        // a day already compressed can still get a late .csv (clock or time-zone change): added to it, never replacing it
        internal static void Pack(string csv)
        {
            string gz = csv + ".gz", tmp = gz + ".tmp", packing = csv + ".packing";
            if (File.Exists(csv) && !File.Exists(packing)) File.Move(csv, packing);   /* bug-hunt L-46: renamed aside first, so a failed delete never has the day read twice */
            var parts = new List<string>(); if (File.Exists(packing)) parts.Add(packing); if (File.Exists(csv)) parts.Add(csv);
            if (parts.Count == 0) return;
            byte[] old = new byte[0];
            if (File.Exists(gz)) using (var s = File.OpenRead(gz)) using (var oz = new GZipStream(s, CompressionMode.Decompress)) using (var ms = new MemoryStream()) { CopyCapped(oz, ms, 64L << 20); old = ms.ToArray(); }   /* bug-hunt L-265: a day is a few MB - a bigger one isn't ours */
            var data = parts.Select(p => Ended(File.ReadAllBytes(p))).ToList();
            int done = 0;   /* how many of the parts, in order, the .gz already ends with */
            for (int j = data.Count; j >= 1 && done == 0; j--) if (EndsWith(old, data.Take(j).ToList())) done = j;
            var rest = data.Skip(done).Where(b => b.Length > 0).ToList();
            if (rest.Count > 0)
            {
                using (var dst = File.Create(tmp))
                using (var z = new GZipStream(dst, CompressionLevel.Optimal)) { z.Write(old, 0, old.Length); foreach (var b in rest) z.Write(b, 0, b.Length); }
                Program.ReplaceFile(tmp, gz);
            }
            foreach (var p in parts) File.Delete(p);
        }
        static byte[] Ended(byte[] b) { if (b.Length == 0 || b[b.Length - 1] == (byte)'\n') return b; var r = new byte[b.Length + 2]; Buffer.BlockCopy(b, 0, r, 0, b.Length); r[b.Length] = (byte)'\r'; r[b.Length + 1] = (byte)'\n'; return r; }   /* a line cut off by a power cut never joins the next one */
        static bool EndsWith(byte[] all, List<byte[]> tail)
        {
            long n = tail.Sum(b => (long)b.Length); if (n == 0 || n > all.Length) return n == 0;
            long at = all.Length - n;
            foreach (var b in tail) for (int i = 0; i < b.Length; i++) if (all[at++] != b[i]) return false;
            return true;
        }
        // a read that finds a .packing finishes that day's pack first (it's only there if one was cut off)
        static void Recover(string csv)
        {
            lock (k) { try { if (File.Exists(csv + ".packing")) Pack(csv); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("history recover " + Path.GetFileName(csv) + ": " + e.Message); try { File.Delete(csv + ".gz.tmp"); } catch (IOException) { } catch (UnauthorizedAccessException) { } } }
        }
        // QA 21 Dec (BUG-12): every file is tried - one held open by another program never stops the rest. Returns how many are left.
        public static int Clear() { lock (k) { waiting.Clear(); return DeleteAll(Dir) + DeleteAll(Path.Combine(Dir, ClockGuard.AsideDir)); } }
        internal static int DeleteAll(string dir)
        {
            string[] files;
            try { if (!Directory.Exists(dir)) return 0; files = Directory.GetFiles(dir); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("clear " + dir + ": " + e.Message); return 1; }
            int left = 0;
            foreach (var f in files)
                try { File.Delete(f); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; left++; Program.Log("clear: " + Path.GetFileName(f) + " - " + e.Message); }
            return left;
        }
        public static long Bytes() { try { return Directory.Exists(Dir) ? Directory.GetFiles(Dir).Sum(f => new FileInfo(f).Length) : 0; } catch { return 0; } }

        public static List<DateTime> Days() { return Days(false); }
        // withEvents: also the days that only have an events file (hunters17 LAB17-L5: an event logged on a day with no minute row
        // was invisible to the outage log and the six-month review)
        public static List<DateTime> Days(bool withEvents)
        {
            var r = new HashSet<DateTime>();
            try
            {
                if (!Directory.Exists(Dir)) return new List<DateTime>();
                foreach (var f in withEvents ? Directory.GetFiles(Dir, "????-??-??.csv*").Concat(Directory.GetFiles(Dir, "????-??-??-events.csv*")) : Directory.GetFiles(Dir, "????-??-??.csv*"))
                { DateTime d; if (DateTime.TryParseExact(Path.GetFileName(f).Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) r.Add(d); }
            }
            catch { }
            if (r.Count > 0 && ClockGuard.Good) { var last = DateTime.Today.AddDays(1); r.RemoveWhere(d => d > last); }   /* 21 Dec (Tomas 5): a day dated ahead isn't the newest day */
            return r.OrderByDescending(d => d).ToList();
        }

        // the compressed part of a day first, then any plain lines written after it - both, never one hiding the other
        static void CopyCapped(Stream from, Stream to, long cap)
        {
            var b = new byte[81920]; long n = 0; int got;
            while ((got = from.Read(b, 0, b.Length)) > 0) { n += got; if (n > cap) throw new InvalidDataException("the saved day is far too big to be one of ours - left as it is"); to.Write(b, 0, got); }
        }
        static string CapLine(TextReader r)
        {
            var sb = new StringBuilder(); int c; bool any = false;
            while ((c = r.Read()) >= 0) { any = true; if (c == '\n') break; if (c != '\r' && sb.Length < 4096) sb.Append((char)c); }
            return any ? sb.ToString() : null;
        }
        static List<string> Lines(string file, int max) { var list = new List<string>(); EachLine(file, max, list.Add); return list; }
        // one line at a time, so a caller can keep only what it needs (QA 29 Nov CORE-ML12)
        static void EachLine(string file, int max, Action<string> each)
        {
            int n = 0;
            if (File.Exists(file + ".packing")) Recover(file);
            if (File.Exists(file + ".gz"))
                using (var s = File.OpenRead(file + ".gz")) using (var z = new GZipStream(s, CompressionMode.Decompress)) using (var r = new StreamReader(z))
                {
                    // bug-hunt L-47: a damaged .gz gives what it can and the plain lines still load; L-45: each line is capped at 4 KB
                    try { string l; while (n < max && (l = CapLine(r)) != null) { each(l); n++; } } catch (InvalidDataException e) { Program.Log("history: damaged " + Path.GetFileName(file) + ".gz - " + e.Message); }
                }
            foreach (var p in new[] { file + ".packing", file })   /* a .packing still there (its pack couldn't finish): its lines aren't in the .gz - read */
                if (File.Exists(p)) using (var r = new StreamReader(p)) { string l; while (n < max && (l = CapLine(r)) != null) { each(l); n++; } }
        }

        // M rows: [0] seconds of day, then the 14 numeric columns (older 10-second files fill the first 7; the rest are NaN).
        public sealed class Day { public List<double[]> M = new List<double[]>(); public List<string> Net = new List<string>(); public List<double[]> Pc = new List<double[]>(); public List<int> Off = new List<int>(); public List<string> Link = new List<string>(), Why = new List<string>();   /* Why: what the judge named in that minute, "Held:75" ("" = fine, or a minute from before 22 Dec) */ public List<Timeline.Ev> E = new List<Timeline.Ev>(); }
        // just the events of a day (cheap: no measurement rows) - the outage log reads these
        // a day's events file as it is now (size and time of the plain and .gz files): a past day read before is not read again
        internal static string EventsStamp(DateTime d)
        {
            string f = FileFor(d, "ev"), s = "";
            foreach (var p in new[] { f, f + ".gz", f + ".packing" }) { try { var i = new FileInfo(p); if (i.Exists) s += i.Length + ":" + i.LastWriteTimeUtc.Ticks + "|"; } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            return s;
        }
        public static List<Timeline.Ev> EventsOf(DateTime d)
        {
            // the whole day is read, one line at a time (QA 29 Nov CORE-ML12: it used to stop at 20,000 lines, so a very busy day
            // lost its evening before the trim below could keep it); only the newest 2,000 problems and 2,000 others are held
            var probs = new Queue<KeyValuePair<int, Timeline.Ev>>(); var rest = new Queue<KeyValuePair<int, Timeline.Ev>>(); int seen = 0;   /* with its line number: the file's order is kept */
            try
            {
                EachLine(FileFor(d, "ev"), 1000000, line =>
                {
                    var f = line.Split(CommaSep, 4); TimeSpan t; int lv; if (f.Length < 4 || !TimeSpan.TryParse(f[0], CultureInfo.InvariantCulture, out t) || t < TimeSpan.Zero || t >= OneDay || !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return;
                    var q = lv >= 2 ? probs : rest; q.Enqueue(new KeyValuePair<int, Timeline.Ev>(seen++, new Timeline.Ev { T = d.Date + t, Lv = lv, Kind = f[2], Text = f[3] })); if (q.Count > 2000) q.Dequeue();
                });
            }
            catch (Exception e) { Program.Log("history events: " + e.Message); }
            return TrimEvents(probs.ToList(), rest.ToList());
        }
        // more than 2,000: every problem (level 2) is kept, then the newest of the rest - never the morning at the cost of the evening.
        // probs and rest: each in file order with its line number, the newest 2,000 of each at most. The answer is in file order.
        internal static List<Timeline.Ev> TrimEvents(List<KeyValuePair<int, Timeline.Ev>> probs, List<KeyValuePair<int, Timeline.Ev>> rest)
        {
            var keep = probs.Skip(Math.Max(0, probs.Count - 2000)).ToList();
            if (keep.Count < 2000) keep.AddRange(rest.Skip(Math.Max(0, rest.Count - (2000 - keep.Count))));
            return keep.OrderBy(z => z.Key).Select(z => z.Value).ToList();
        }
        public static Day Load(DateTime d)
        {
            var day = new Day();
            Func<string, double> P = s => { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
            try
            {
                foreach (var line in Lines(FileFor(d, "m"), 10000))
                {
                    var f = line.Split(','); TimeSpan t; if (f.Length < 8 || !TimeSpan.TryParse(f[0], CultureInfo.InvariantCulture, out t) || t < TimeSpan.Zero || t >= OneDay) continue;
                    var row = new double[Cols + 1]; row[0] = t.TotalSeconds; row[GwLost] = f.Length > Cols + 6 ? P(f[Cols + 6]) : double.NaN;
                    for (int i = 1; i < Cols; i++) row[i] = i < f.Length ? P(f[i]) : double.NaN;
                    day.M.Add(row); day.Net.Add(f.Length > Cols ? f[Cols] : ""); day.Pc.Add(new[] { f.Length > Cols + 1 ? P(f[Cols + 1]) : double.NaN, f.Length > Cols + 2 ? P(f[Cols + 2]) : double.NaN });
                    int off; day.Off.Add(f.Length > Cols + 3 && int.TryParse(f[Cols + 3], NumberStyles.Integer, CultureInfo.InvariantCulture, out off) && off > -900 && off < 900 ? off : int.MinValue);
                    day.Link.Add(f.Length > Cols + 4 ? f[Cols + 4].Trim() : ""); day.Why.Add(f.Length > Cols + 5 ? f[Cols + 5].Trim() : "");
                }
                day.E.AddRange(EventsOf(d));   /* review 1.1.6 P1 #12: the whole day, trimmed to the problems and the newest - never just the morning */
            }
            catch (Exception e) { Program.Log("history load: " + e.Message); }
            day.E.Reverse();
            return day;
        }

        // The 7 x 24 heatmap: for each of the last 7 days and each hour, the worst minute-level seen and the average router delay.
        // Returns [day 0..6 (0 = 6 days ago), hour] = level (-1 = no data); gw = average gateway ms.
        public static int[,] Week(out double[,] gw) { string[,] why; return Week(out gw, out why); }
        // why: the worst thing logged in each hour (Review-1: a red square could be the PC's memory, not the internet)
        public static int[,] Week(out double[,] gw, out string[,] why)
        {
            var lv = new int[7, 24]; gw = new double[7, 24]; why = new string[7, 24]; var whyLv = new int[7, 24];
            for (int d = 0; d < 7; d++) for (int h = 0; h < 24; h++) { lv[d, h] = -1; gw[d, h] = double.NaN; }
            for (int d = 0; d < 7; d++)
            {
                var day = Load(DateTime.Today.AddDays(d - 6));
                var sum = new double[24]; var cnt = new int[24]; var known = new int[24]; var unknown = new int[24];
                foreach (var r in day.M)
                {
                    int h = Math.Min(23, (int)(r[0] / 3600)); int l = double.IsNaN(r[1]) ? -1 : (int)r[1];
                    if (l >= 0 && l <= 2) known[h]++; else unknown[h]++;
                    if (l >= 0 && l <= 2 && l > lv[d, h]) lv[d, h] = l;
                    if (!double.IsNaN(r[5])) { sum[h] += r[5]; cnt[h]++; }
                }
                for (int h = 0; h < 24; h++) if (cnt[h] > 0) gw[d, h] = sum[h] / cnt[h];
                for (int h = 0; h < 24; h++) if (lv[d, h] == 0 && known[h] < unknown[h]) lv[d, h] = -1;   /* 19 Dec (T15-6): "all good" needs most of the hour measured - a few fine minutes among unknown ones are no data */
                foreach (var e in day.E) { int h = e.T.Hour; if ((e.Lv == 1 || e.Lv == 2) && (why[d, h] == null || e.Lv > whyLv[d, h]))   /* T42-3: an information event (Lv3) never explains a bad hour */ { why[d, h] = (e.Kind ?? "") + "\u0001" + (e.Text ?? ""); whyLv[d, h] = e.Lv; } }
            }
            return lv;
        }
    }
}
