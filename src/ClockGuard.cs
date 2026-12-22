// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    // ================================================================== can this PC's date be believed? (21 Dec, Tomas 2-6)
    // A flat battery starts a PC in 2019, a slip of the hand in 2031. One judge for everything that deletes by age, adds days up
    // or writes a review: while the date isn't believable, nothing goes and nothing is concluded. Believable is a date after this
    // version was made and at most 45 days past the last good day. A longer break (or a clock set back) is believed once
    // AdeeboMeter has seen it on three separate days - one wrong evening never is.
    static class ClockGuard
    {
        public static readonly DateTime Floor = new DateTime(2026, 12, 1);   /* the month 1.1.9 was made */
        public const int Ahead = 45, Days = 3; public const string AsideDir = "wrong-clock";
        const string MarkFile = "clock-good.txt";
        internal sealed class State { public DateTime Good = DateTime.MinValue; public List<DateTime> Wait = new List<DateTime>(); }
        static readonly object k = new object(); static State st; static bool last; static DateTime askedAt = DateTime.MinValue, askedMono; internal static bool? ForTest;

        public static bool Good
        {
            get
            {
                if (ForTest.HasValue) return ForTest.Value;
                lock (k)
                {
                    DateTime now = DateTime.Now, mono = Clock.Mono;
                    /* asked again every half minute, and at once when the clock jumped */
                    if (st != null && (mono - askedMono).TotalSeconds < 30 && Math.Abs(((now - askedAt) - (mono - askedMono)).TotalSeconds) < 60) return last;
                    if (st == null) st = Load();
                    bool changed; bool was = last, first = askedAt == DateTime.MinValue; last = Judge(st, now, out changed); askedAt = now; askedMono = mono;
                    if (changed && !Report.Active) Store.Write(MarkFile, new[] { new[] { Day(st.Good), string.Join(",", st.Wait.Select(Day)) } });
                    if (last != was || (first && !last)) { bool good = last; System.Threading.ThreadPool.QueueUserWorkItem(delegate { Program.Log(good ? "clock: the date is believable" : "clock: the date can't be believed yet - nothing is deleted by age or added up"); }); }
                    return last;
                }
            }
        }
        // the day before which things may go: none at all while the date can't be believed
        public static DateTime Cut(DateTime d) { return MayDelete ? d : DateTime.MinValue; }
        // 22 Dec (outside test): settings another program held at the start aren't known - "keep 365 days" would read as the default,
        // and the months before it would go. Then nothing goes by age or by size until the next start reads them
        public static bool MayDelete { get { return !Cfg.Unread && Good; } }

        internal static bool Judge(State s, DateTime now, out bool changed)
        {
            changed = false; var d = now.Date; if (d < Floor) return false;
            if (s.Good == DateTime.MinValue) { s.Good = d; changed = true; }
            if (d >= s.Good.AddDays(-2) && d <= s.Good.AddDays(Ahead))
            {
                if (s.Wait.Count > 0) { s.Wait.Clear(); changed = true; }
                if (d > s.Good) { s.Good = d; changed = true; }
                return true;
            }
            var w = s.Wait; if (w.Count > 0 && (d < w[w.Count - 1] || d > w[w.Count - 1].AddDays(Ahead))) { w.Clear(); changed = true; }
            if (w.Count == 0 || w[w.Count - 1] != d) { w.Add(d); changed = true; }
            if (w.Count < Days) return false;
            s.Good = d; w.Clear(); changed = true; return true;
        }
        static string Day(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        static DateTime Of(string s) { DateTime d; return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue; }
        static State Load()
        {
            var s = new State(); var r = Store.Read(MarkFile, 5).LastOrDefault();
            if (r != null) { s.Good = Of(r[0]); s.Wait = r[1].Split(',').Select(Of).Where(d => d > DateTime.MinValue).ToList(); }
            /* the first time: the newest day of history up to now, written while nobody doubted the clock */
            if (s.Good == DateTime.MinValue) s.Good = Newest(History.Dir, DateTime.Today);
            return s;
        }
        internal static DateTime Newest(string dir, DateTime upTo)
        {
            try { return Directory.Exists(dir) ? Directory.GetFiles(dir, "????-??-??*.csv*").Select(f => Of(Path.GetFileName(f).Substring(0, 10))).Where(d => d >= Floor.AddYears(-1) && d <= upTo).DefaultIfEmpty(DateTime.MinValue).Max() : DateTime.MinValue; }
            catch (IOException) { return DateTime.MinValue; } catch (UnauthorizedAccessException) { return DateTime.MinValue; }
        }
        // files dated ahead go to a folder beside them, once the date is believable: kept, never counted, never in the way
        public static void SetAside(string dir, Func<string, bool> ahead)
        {
            if (!Good) return;
            try
            {
                if (!Directory.Exists(dir)) return;
                foreach (var f in Directory.GetFiles(dir).Where(f => ahead(Path.GetFileName(f))))
                {
                    string to = Path.Combine(dir, AsideDir); Directory.CreateDirectory(to); to = Path.Combine(to, Path.GetFileName(f));
                    try { if (File.Exists(to)) File.Delete(to); File.Move(f, to); Program.Log("clock: " + Path.GetFileName(f) + " is dated ahead - set aside"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException e) { Program.Log("set aside: " + e.Message); } catch (UnauthorizedAccessException e) { Program.Log("set aside: " + e.Message); }
        }
        // a file saved while the clock was ahead counts as written today
        public static void Restamp(string f)
        {
            if (!Good) return;
            try
            {
                var now = DateTime.UtcNow; var soon = now.AddDays(1);
                if (File.GetLastWriteTimeUtc(f) > soon) File.SetLastWriteTimeUtc(f, now); if (File.GetLastAccessTimeUtc(f) > soon) File.SetLastAccessTimeUtc(f, now);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
