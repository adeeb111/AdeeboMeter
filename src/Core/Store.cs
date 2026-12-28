// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== small files in %LOCALAPPDATA%\AdeeboMeter (never leave the PC)
    static partial class Store
    {
        public static string PathOf(string name) { return Path.Combine(Program.DataDir, name); }
        public static void Delete(string name) { lock (unread) unread.Remove(name); try { var p = PathOf(name); if (File.Exists(p)) File.Delete(p); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("forget " + name + ": " + e.Message); } }
        // the lines of the last `max` bytes of a file (the first, cut one dropped) - a runaway or damaged file is never read whole
        static IEnumerable<string> Tail(string f, long max)
        {
            using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                bool cut = fs.Length > max; if (cut) fs.Seek(fs.Length - max, SeekOrigin.Begin);
                using (var rd = new StreamReader(fs, System.Text.Encoding.UTF8))
                {
                    string l; if (cut) rd.ReadLine();
                    var sb = new System.Text.StringBuilder(); int ch;
                    while ((ch = rd.Read()) >= 0)
                    {
                        if (ch == '\n') { l = sb.ToString().TrimEnd('\r'); sb.Clear(); yield return l; continue; }
                        if (sb.Length <= 4096) sb.Append((char)ch);   /* a line with no end stops growing here */
                    }
                    if (sb.Length > 0) yield return sb.ToString();
                }
            }
        }
        public static List<string[]> Read(string name) { return Read(name, 20000); }
        public static List<string[]> Read(string name, int maxRows)   /* 19 Dec (T6-1): a store whose own cap is larger says so */
        {
            var r = new List<string[]>();
            try { var f = PathOf(name); if (File.Exists(f)) { var q = new Queue<string>(); foreach (var l in Tail(f, 8L << 20)) { if (l.Length > 4096) continue; q.Enqueue(l); if (q.Count > maxRows) q.Dequeue(); }   /* 19 Dec (T2-7): only the last 8 MB is read, and no line longer than 4,096 */ foreach (var l in q) { var p = l.Split('\t'); if (p.Length > 1) r.Add(p); } } /* the NEWEST 20,000 rows: the file grows oldest-first */ }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("store " + name + ": " + e.Message); lock (unread) unread.Add(name); return r; }   /* L-322 */
            lock (unread) unread.Remove(name);
            return r;
        }
        // 19 Dec (T56-2): a store that couldn't be read this run is never written over - the caller holds an empty list, and the
        // file on disk (400 days of usage, the baselines) is still the real one; it's read again at the next start
        static readonly HashSet<string> unread = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static void Write(string name, IEnumerable<string[]> rows)
        {
            lock (unread) if (unread.Contains(name)) { Program.Log("store " + name + ": not written - it couldn't be read this run"); return; }
            try
            {
                string f = PathOf(name), tmp = Program.TmpFor(f);
                // security hunt 13 Dec: \r too - ReadLines splits on it, so a name sent with one (the phone relay) split its row in two
                Program.WriteFlushed(tmp, rows.Select(r => string.Join("\t", r.Select(x => (x ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')))), null);
                Program.ReplaceFile(tmp, f);
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("store " + name + ": " + e.Message); }   /* L-322 */
        }
        // 21 Dec (Tomas 1): a file that holds one date ("done up to"). Read skips a line of one column, so these were never read back
        // and 30 days were done again at every start. MinValue: none, unreadable, or dated ahead of today (a clock that was wrong).
        public static DateTime DayMark(string name)
        {
            try
            {
                string f = PathOf(name); if (!File.Exists(f)) return DateTime.MinValue; string l; DateTime d; using (var rd = new StreamReader(f)) l = rd.ReadLine();
                return DateTime.TryParseExact((l ?? "").Split('\t')[0].Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d <= DateTime.Today ? d : DateTime.MinValue;
            }
            catch (IOException e) { Program.Log("store " + name + ": " + e.Message); return DateTime.MinValue; } catch (UnauthorizedAccessException e) { Program.Log("store " + name + ": " + e.Message); return DateTime.MinValue; }
        }
        public static void SetDayMark(string name, DateTime d) { Write(name, new[] { new[] { d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) } }); }
        public static double D(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        public static string S(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
    }
}
