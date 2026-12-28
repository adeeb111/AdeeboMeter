// AdeeboMeter for Linux - what is kept, and how it survives a pulled plug. One list of what happened (the shared Ledger), minute
// rows beside it, and "alive": when this engine last ran, so a gap is never read as a quiet night.
// Every line of what happened is on the disk before the next thing is done; minute rows go out without waiting, to spare the SD card.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // the minute rows, and the file side of the ledger (same names as the Windows app's History)
    static class History
    {
        public const int Cols = 15;
        public sealed class Day { public List<double[]> M = new List<double[]>(); }
        static readonly object k = new object(); static readonly Dictionary<string, List<string>> waiting = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        public static string Dir { get { return Path.Combine(Cfg.DataDir, "history"); } }
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static string FileOf(DateTime d) { return Path.Combine(Dir, d.ToString("yyyy-MM-dd", C) + ".csv"); }
        // the ledger's lines come here: flushed to the disk, or held and written with the next one
        internal static void AppendOrWait(string file, string line) { lock (k) Append(file, line, true); }
        static void Append(string file, string line, bool flush)
        {
            List<string> mine; var all = waiting.TryGetValue(file, out mine) ? mine : new List<string>(); all.Add(line);
            try { Put(file, string.Join("\n", all) + "\n", flush); waiting.Remove(file); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { if (all.Count > 1000) all.RemoveAt(0); waiting[file] = all; Program.Log("history can't be written, kept in memory for now: " + e.Message); return; }
            foreach (var f in waiting.Keys.ToList()) try { Put(f, string.Join("\n", waiting[f]) + "\n", true); waiting.Remove(f); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return; }
        }
        static readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        static void Put(string file, string text, bool flush)
        {
            bool isNew = !File.Exists(file); if (isNew) { string d = Path.GetDirectoryName(file); if (!Directory.Exists(d)) { Directory.CreateDirectory(d); Sys.SyncDir(Path.GetDirectoryName(d)); } } else if (seen.Add(file)) Mend(file);
            long was = -1;
            using (var f = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            {
                was = f.Length; var b = Encoding.UTF8.GetBytes(text);
                try { f.Write(b, 0, b.Length); f.Flush(flush); } catch (IOException) { try { f.SetLength(was); } catch (IOException) { } throw; }   /* a full disk: no half line stays, and the whole line waits */
            }
            seen.Add(file); if (isNew && flush) Sys.SyncDir(Path.GetDirectoryName(file));
        }
        // a power cut can leave half a line, or a piece of zeros, at the end: cut back to the last whole line. Returns what went, in bytes
        internal static long Mend(string file)
        {
            try
            {
                using (var f = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    long len = f.Length, end = len; if (len == 0) return 0; var b = new byte[4096]; bool whole = false;
                    while (end > 0 && !whole)
                    {
                        long from = Math.Max(0, end - b.Length); int n = (int)(end - from); f.Position = from; int got = 0; while (got < n) { int g = f.Read(b, got, n - got); if (g <= 0) return 0; got += g; }
                        int i = n - 1; for (; i >= 0; i--) if (b[i] == (byte)'\n' && !(i > 0 && b[i - 1] == 0)) break;   /* a line that ends in zeros isn't one */
                        if (i >= 0) { end = from + i + 1; whole = true; } else end = from;
                    }
                    if (end == len) return 0; f.SetLength(end); f.Flush(true); Program.Log("history: " + Path.GetFileName(file) + " ended in the middle of a line (a power cut) - " + (len - end).ToString(C) + " bytes left out"); return len - end;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("history: " + Path.GetFileName(file) + ": " + e.Message); return 0; }
        }
        public static void MendAll() { foreach (var d in new[] { Dir, Ledger.Dir }) try { if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d, "*.csv")) { Mend(f); seen.Add(f); } } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("history: " + e.Message); } }
        internal static int Waiting { get { lock (k) return waiting.Values.Sum(l => l.Count); } }

        // ---------- minute rows: held until the date can be believed (a Pi starts in the past), at most a day of them
        static readonly List<KeyValuePair<DateTime, string>> held = new List<KeyValuePair<DateTime, string>>();
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", C); }
        public static void Minute(DateTime t, double[] v, string net, string link, string why)
        {
            var sb = new StringBuilder(t.ToString("HH:mm:ss", C)); for (int i = 0; i < Cols - 1; i++) sb.Append(',').Append(i < v.Length ? N(v[i]) : "");
            sb.Append(',').Append((net ?? "").Replace(',', ' ')).Append(",,,").Append(((int)TimeZoneInfo.Local.GetUtcOffset(t).TotalMinutes).ToString(C)).Append(',').Append(link).Append(',').Append((why ?? "").Replace(',', ' '));
            lock (k) { held.Add(new KeyValuePair<DateTime, string>(t, sb.ToString())); if (held.Count > 1440) held.RemoveAt(0); if (Clocks.Known) WriteHeld(); }
        }
        static void WriteHeld() { foreach (var g in held.GroupBy(h => h.Key.Date).ToList()) Append(FileOf(g.Key), string.Join("\n", g.Select(h => h.Value)), false); held.Clear(); }
        internal static void ShiftHeld(TimeSpan by) { lock (k) for (int i = 0; i < held.Count; i++) { var t = held[i].Key + by; held[i] = new KeyValuePair<DateTime, string>(t, t.ToString("HH:mm:ss", C) + held[i].Value.Substring(8)); } }
        public static Day Load(DateTime d)
        {
            var r = new Day(); string f = FileOf(d); if (!File.Exists(f)) return r;
            try
            {
                foreach (var line in File.ReadLines(f))
                {
                    var c = line.Split(','); TimeSpan t; if (c.Length < 8 || line.Length > 4096 || !TimeSpan.TryParseExact(c[0], "hh\\:mm\\:ss", C, out t)) continue;
                    var row = new double[Cols]; row[0] = t.TotalSeconds; for (int i = 1; i < Cols; i++) { double v; row[i] = i < c.Length && double.TryParse(c[i], NumberStyles.Float, C, out v) ? v : double.NaN; } r.M.Add(row);
                }
            }
            catch (IOException e) { Program.Log("history: " + e.Message); }
            return r;
        }
        // old days go once the date can be believed; what's left of a cut-off save goes after a day
        public static void Tidy()
        {
            try { Ledger.Nightly(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger nightly: " + e.Message); }
            if (!ClockGuard.Good || !Clocks.Known) return; var cut = DateTime.Today.AddDays(-(Cfg.HistoryDays - 1));
            try
            {
                if (Directory.Exists(Dir)) foreach (var f in Directory.GetFiles(Dir, "????-??-??.csv")) { DateTime d; if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", C, DateTimeStyles.None, out d) && d < cut) File.Delete(f); }
                foreach (var dir in new[] { Cfg.DataDir, Dir, Ledger.Dir }) if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.tmp")) if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalHours > 24) File.Delete(f);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("tidy: " + e.Message); }
        }
        // ---------- what the shared ledger asks about the time before it began: here there is none
        public static void Event(int lv, string kind, string text) { }
        public static List<DateTime> Days(bool withEvents = false) { return new List<DateTime>(); }
        public static List<Timeline.Ev> EventsOf(DateTime d) { return new List<Timeline.Ev>(); }
        public static string EventsStamp(DateTime d) { return ""; }
        public static void DropWaiting(string dir) { lock (k) foreach (var f in waiting.Keys.Where(f => Path.GetDirectoryName(f) == dir).ToList()) waiting.Remove(f); }
        public static int DeleteAll(string dir) { int left = 0; if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir)) try { File.Delete(f); } catch (IOException) { left++; } return left; }
    }

    // a Pi has no clock battery: it starts at about the time it was cut off, and jumps to the right one when a time server answers. What
    // was written meanwhile moves with it, so "last night" is last night
    static class Clocks
    {
        static TimeSpan offset; static bool first = true; static long from; static DateTime began = Clock.Mono;
        public static volatile bool Known; internal static Func<bool> Synced = Sys.ClockSynced; internal static Func<DateTime> Utc = () => DateTime.UtcNow;
        // every second. Returns how far the clock jumped just now (zero: it didn't)
        public static TimeSpan Look()
        {
            var now = Utc() - Clock.Mono; if (first) { first = false; offset = now; from = Ledger.NextId; Known = Synced(); if (!Known) Program.Log("clock: no time server has set it yet - times are written as they are and put right when one does"); return TimeSpan.Zero; }
            var by = now - offset; bool jumped = Math.Abs(by.TotalSeconds) >= 5; offset = now;
            if (jumped && !Known)
            {
                Program.Log("clock: set " + (by > TimeSpan.Zero ? "forward" : "back") + " by " + Math.Round(Math.Abs(by.TotalSeconds)).ToString(CultureInfo.InvariantCulture) + " s - this run's lines move with it"); Ledger.Shift(from, by); History.ShiftHeld(by); Alive.Shift(by); Known = true; return by;
            }
            if (jumped) Program.Log("clock: changed by " + Math.Round(by.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " s by hand - older lines stay as they are");
            if (!Known && (Synced() || (Clock.Mono - began).TotalHours >= 24)) Known = true;   /* right already; or nobody sets clocks here: a day is long enough to wait */
            return jumped ? by : TimeSpan.Zero;
        }
        internal static void ResetForTest() { first = true; Known = false; began = Clock.Mono; }
    }

    // when this engine ran: one line a run in runs.txt (start, end), and alive.txt while it runs. A gap is "not watched", never "nothing happened"
    static class Alive
    {
        static readonly object k = new object(); static DateTime start, saved = DateTime.MinValue; static readonly CultureInfo C = CultureInfo.InvariantCulture; internal static string Boot = null;
        static string F(string n) { return Path.Combine(Cfg.DataDir, n); }
        static string Iso(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:ss", C); }
        static DateTime Of(string s) { DateTime t; return DateTime.TryParseExact(s, "yyyy-MM-ddTHH:mm:ss", C, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
        static string BootId() { return Boot ?? Sys.Read("/proc/sys/kernel/random/boot_id").Trim(); }
        internal sealed class Last { public DateTime Start, End, Down; public bool Clean, SameBoot; }
        // how the last run ended; null = the first run ever. The run is closed in runs.txt
        public static Last Begin()
        {
            lock (k)
            {
                Last r = null; start = DateTime.Now;
                try
                {
                    if (File.Exists(F("alive.txt")))
                    {
                        var c = File.ReadAllText(F("alive.txt")).Trim().Split('\t');
                        if (c.Length >= 5 && Of(c[0]) != DateTime.MinValue && Of(c[1]) != DateTime.MinValue) { r = new Last { Start = Of(c[0]), End = Of(c[1]), Down = Of(c[2]), Clean = c[3] == "stopped", SameBoot = c[4] == BootId() }; Runs(Iso(r.Start) + "\t" + Iso(r.End)); }
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("last run: " + e.Message); }
                return r;
            }
        }
        static void Runs(string line)
        {
            string f = F("runs.txt"); var l = new List<string>(); if (File.Exists(f)) l.AddRange(File.ReadAllLines(f).Where(x => x.Split('\t').Length == 2 && Of(x.Split('\t')[0]) != DateTime.MinValue)); if (l.Count > 0 && l[l.Count - 1] == line) return;
            l.Add(line); Program.WriteWhole(f, string.Join("\n", l.Skip(Math.Max(0, l.Count - 2000))));
        }
        // every two minutes, and at once when an outage starts or ends (down: since when it's quiet, or MinValue)
        public static void Tick(DateTime down, bool now, bool stopping = false)
        {
            lock (k)
            {
                if (start == DateTime.MinValue || !now && !stopping && (Clock.Mono - saved).TotalSeconds < 120) return; saved = Clock.Mono;
                try { Program.WriteWhole(F("alive.txt"), Iso(start) + "\t" + Iso(DateTime.Now) + "\t" + (down == DateTime.MinValue ? "" : Iso(down)) + "\t" + (stopping ? "stopped" : "running") + "\t" + BootId()); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("alive: " + e.Message); }
            }
        }
        internal static void Shift(TimeSpan by) { lock (k) { if (start == DateTime.MinValue) return; start += by; saved = DateTime.MinValue; } }
        // the parts of a stretch of time that were watched
        public static List<KeyValuePair<DateTime, DateTime>> Watched(DateTime a, DateTime b)
        {
            var r = new List<KeyValuePair<DateTime, DateTime>>(); lock (k)
            {
                try { if (File.Exists(F("runs.txt"))) foreach (var x in File.ReadAllLines(F("runs.txt"))) { var c = x.Split('\t'); if (c.Length == 2) r.Add(new KeyValuePair<DateTime, DateTime>(Of(c[0]), Of(c[1]))); } } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("runs: " + e.Message); }
                if (start != DateTime.MinValue) r.Add(new KeyValuePair<DateTime, DateTime>(start, DateTime.Now));
            }
            var l = r.Select(x => new KeyValuePair<DateTime, DateTime>(x.Key < a ? a : x.Key, x.Value > b ? b : x.Value)).Where(x => x.Key != DateTime.MinValue && x.Value > x.Key).OrderBy(x => x.Key).ToList(); var o = new List<KeyValuePair<DateTime, DateTime>>();
            foreach (var x in l) if (o.Count > 0 && x.Key <= o[o.Count - 1].Value) { if (x.Value > o[o.Count - 1].Value) o[o.Count - 1] = new KeyValuePair<DateTime, DateTime>(o[o.Count - 1].Key, x.Value); } else o.Add(x);
            return o;
        }
        internal static void ResetForTest() { lock (k) { start = DateTime.MinValue; saved = DateTime.MinValue; } }
    }

    static partial class Ledger
    {
        internal static long NextId { get { lock (k) { Ensure(); return nextId; } } }
        // the clock was put right: every line from this number on (this run's) moves by the same time, to another month's file if need be
        internal static void Shift(long fromId, TimeSpan by)
        {
            lock (k) lock (fileK)
            {
                Ensure();
                try
                {
                    foreach (var kind in new[] { "events", "incidents" })
                    {
                        var moved = new List<KeyValuePair<DateTime, string>>(); var keep = new Dictionary<string, List<string>>();
                        foreach (var f in Files(kind).ToList())
                        {
                            var stay = new List<string>(); int n = 0;
                            foreach (var s in LinesOf(f))
                            {
                                if (kind == "events") { var e = ParseE(s); if (e != null && e.Id >= fromId) { e.T += by; moved.Add(new KeyValuePair<DateTime, string>(e.T, LineE(e))); n++; continue; } }
                                else { var i = ParseI(s); if (i != null && i.Id >= fromId) { i.Start += by; i.Last += by; moved.Add(new KeyValuePair<DateTime, string>(i.Start, LineI(i))); n++; continue; } }
                                stay.Add(s);
                            }
                            if (n > 0) keep[f] = stay;
                        }
                        // the new lines first, then the old ones go: cut off in between, a line is there twice, never gone
                        foreach (var g in moved.GroupBy(m => MonthFile(kind, m.Key))) { List<string> stay; if (!keep.TryGetValue(g.Key, out stay)) stay = File.Exists(g.Key) ? LinesOf(g.Key).ToList() : new List<string>(); keep.Remove(g.Key); Rewrite(g.Key, stay.Concat(g.Select(m => m.Value))); }
                        foreach (var f in keep) Rewrite(f.Key, f.Value);
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("ledger: the times couldn't be put right: " + e.Message); }
                foreach (var e in week) if (e.Id >= fromId) e.T += by; foreach (var c in closedRecent) if (c.Id >= fromId) { c.Start += by; c.Last += by; } if (open != null) { open.Start += by; open.Last += by; }
                if (inetDownAt != DateTime.MinValue) inetDownAt += by; startKey = ""; Version++;
            }
        }
        // the outage that was going on when the last line was written; null = none
        internal static E Unended() { lock (k) { Ensure(); var e = week.LastOrDefault(o => o.Kind == "inet"); return e != null && e.Lv == 2 ? e : null; } }
        // the engine started again in the middle of an outage it had written: two minutes of it still make it major
        internal static void StillDown() { lock (k) { Ensure(); var e = week.LastOrDefault(o => o.Kind == "inet"); if (e == null || e.Lv != 2 || e.Sev == "M") return; inetDownAt = e.T; inetDownMono = Clock.Mono - (DateTime.Now - e.T); inetDownId = e.Id; inetMajor = false; } }
    }
}
