// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace AdeeboMeter
{
    // This PC's last 7 days (Adeeb, 13 Dec: "a notification pops up, I go to the app and there's nothing, I don't know what
    // happened" - then "expand it: PC rebooted, disk was full... it should hold all the history of this PC for 7 days").
    // Every balloon is written here with the same title and text it showed; one Windows never showed (quiet hours, full
    // screen, muted from the phone, notifications off) carries the reason; and everything else that happened - the network
    // events, restarts, unexpected shutdowns, Windows updates, a drive filling up - goes in quietly (Quiet: history only, no
    // balloon). The same thing again within 3 hours folds into its line: a count and the times, never ten lines.
    // What changed > Worth a look lists them. Kept in notes.txt in the data folder, never sent anywhere; Clear empties it.
    static class Notes
    {
        public sealed class N { public DateTime T; public string Kind = "", Title = "", Text = "", More = "", Act = "", Held = "", Key = ""; public int Lv, Count = 1; public bool Quiet; public string Sev = ""; public List<DateTime> Times = new List<DateTime>();
            public N Of;   /* a copy handed out by Recent: the live line it was made of (the page keeps "open" by that) */
            // 19 Dec PC review: Put changes a line's Times (Add, RemoveAt, Sort) on a worker while the page paints it - Recent
            // hands out copies, so a paint never walks a list being changed ("Collection was modified" in OnPaint)
            internal N Copy() { var c = (N)MemberwiseClone(); c.Times = new List<DateTime>(Times); c.Of = Of ?? this; return c; }
        }
        public const int KeepDays = 7, Max = 1500, FoldHours = 3, TimesKept = 40;
        static List<N> all; static readonly object k = new object(); static int saving;
        public static volatile int Version;   /* bumped by every change: the page redraws when it moves */
        public static string File = "notes.txt";

        // kind: net, wifi, phone, app, usage, call, trade, market, sports, report, pc. lv: 0 fine, 1 worth a look, 2 a problem.
        // act: where its button goes (a page id or anything FixGo routes). more: the longer how-to behind Details. held: why no
        // balloon was shown ("" when it was).
        public static N Add(string kind, int lv, string title, string text, string act, string more, string held)
        { return Put(DateTime.Now, kind, lv, title, text, act, more, held, false, ""); }
        // history only - no balloon was meant (a network event, a restart, a drive filling up)
        public static N Log(string kind, int lv, string title, string text, string act)
        { return Put(DateTime.Now, kind, lv, title, text, act, "", "", true, ""); }
        // something read from Windows afterwards (a restart, an update), at its own time; key: its own name, so reading the
        // same thing again adds nothing
        public static N LogAt(DateTime t, string key, string kind, int lv, string title, string text, string act)
        { return Put(t, kind, lv, title, text, act, "", "", true, key); }

        static N Put(DateTime t, string kind, int lv, string title, string text, string act, string more, string held, bool quiet, string key)
        {
            var n = new N { T = t, Kind = kind ?? "", Lv = Math.Max(0, Math.Min(3, lv)), Title = One(title).Replace(" -> ", " \u2192 "), Text = One(text), Act = act ?? "", More = One(more), Held = held ?? "", Quiet = quiet, Key = key ?? "" };
            n.Times.Add(t);
            if (t < DateTime.Now.AddDays(-KeepDays)) return n;
            lock (k)
            {
                Load();
                if (n.Key != "" && all.Any(o => HasKey(o, n.Key))) return n;   /* read from Windows before: already here */
                // the same thing again (numbers aside) within 3 hours, the same day: one line, counted, with its times
                string fk = Fold(n);
                var same = all.FirstOrDefault(o => o.Quiet == n.Quiet && o.T.Date == t.Date && Math.Abs((t - o.T).TotalHours) < FoldHours && Fold(o) == fk);
                if (same != null)
                {
                    all.Remove(same);
                    same.Count++; same.Times.Add(t); if (same.Times.Count > TimesKept) same.Times.RemoveAt(0);
                    if (n.Key != "" && (same.Key + " " + n.Key).Length < 2000) same.Key = (same.Key + " " + n.Key).Trim();
                    // updates: every name kept ("KB5034441; Defender definitions"); the rest: the newest words
                    if (n.Kind == "update") { if (n.Text != "" && same.Text.IndexOf(n.Text, StringComparison.Ordinal) < 0 && same.Text.Length < 400) same.Text = same.Text == "" ? n.Text : same.Text + "; " + n.Text; }
                    else if (t >= same.T) { same.Title = n.Title; same.Text = n.Text; same.Held = n.Held; same.More = n.More != "" ? n.More : same.More; }
                    if (t >= same.T) same.T = t;
                    same.Times.Sort();
                    if (Rank(n.Lv) > Rank(same.Lv)) same.Lv = n.Lv;   /* the line keeps the worst of its times */
                    n = same;
                }
                int at = all.FindIndex(o => o.T <= n.T); all.Insert(at < 0 ? all.Count : at, n);
                Trim();
            }
            // 20 Dec: the event log gets every line (the one place they all pass) - its id, major or minor, its incident
            try { var e = Ledger.Record(t, n.Kind, lv, title, text, quiet); if (e != null && e.Sev != "") lock (k) { if (n.Sev != "M") n.Sev = e.Sev; } } catch (Exception ex) { if (ex is OutOfMemoryException) throw; Program.Log("ledger: " + ex.Message); }
            Version++;
            SaveSoon();
            return n;
        }
        static bool HasKey(N o, string key) { return o.Key != "" && (" " + o.Key + " ").IndexOf(" " + key + " ", StringComparison.Ordinal) >= 0; }
        static int Rank(int lv) { return lv == 3 ? -1 : lv; }   /* 3 = only information, below fine */
        // what makes two lines "the same thing": the kind and the title with its numbers and times taken out
        internal static string Fold(N n) { return n.Kind + "|" + System.Text.RegularExpressions.Regex.Replace(n.Title, @"[0-9][0-9.,:]*", "#"); }
        // newest first, the last 7 days
        public static List<N> Recent()
        {
            lock (k) { Load(); Trim(); return all.Select(n => n.Copy()).ToList(); }   /* copies, made under the lock - see N.Copy */
        }
        public static int Since(DateTime t) { lock (k) { Load(); return all.Count(n => n.T > t); } }
        public static void Clear() { lock (k) { Load(); all.Clear(); } Version++; SaveSoon(); }
        // a line found major later (the internet down for 2 minutes): the line of that kind that has that time
        public static void MarkMajor(string kind, DateTime t)
        {
            lock (k) { Load(); foreach (var n in all) if (n.Kind == kind && n.Times.Any(x => Math.Abs((x - t).TotalSeconds) < 2)) n.Sev = "M"; }
            Version++; SaveSoon();
        }

        static string One(string s) { return (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim(); }
        static void Trim()
        {
            var cut = ClockGuard.Cut(DateTime.Now.AddDays(-KeepDays));
            all.RemoveAll(n => n.T < cut);
            if (all.Count > Max) all.RemoveRange(Max, all.Count - Max);
        }
        static void Load()
        {
            if (all != null) return;
            all = new List<N>();
            foreach (var r in Store.Read(File))
            {
                if (r.Length < 8) continue;
                DateTime t; if (!DateTime.TryParse(r[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) continue;
                int lv; int.TryParse(r[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv);
                var n = new N { T = t.ToLocalTime(), Kind = r[1], Lv = Math.Max(0, Math.Min(3, lv)), Title = r[3], Text = r[4], Act = r[5], More = r[6], Held = r[7] };
                if (r.Length > 8) n.Quiet = r[8] == "1";
                if (r.Length > 9) n.Key = r[9];
                if (r.Length > 10) foreach (var ts in r[10].Split(',')) { DateTime x; if (DateTime.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out x)) n.Times.Add(x.ToLocalTime()); }
                if (n.Times.Count == 0) n.Times.Add(n.T);
                if (r.Length > 12) n.Sev = r[12];
                int c; n.Count = r.Length > 11 && int.TryParse(r[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out c) ? Math.Max(1, c) : n.Times.Count;
                all.Add(n);
            }
            all.Sort((a, b) => b.T.CompareTo(a.T));
            Trim();
        }
        // written off the caller's thread (a balloon can be raised from the window thread); several adds in a row write once
        static readonly object writeLock = new object();
        static void SaveSoon()
        {
            if (Interlocked.CompareExchange(ref saving, 1, 0) != 0) return;
            string file = File;   /* the file it was meant for: the self-test switches files, and a late write must not cross over */
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Thread.Sleep(500);
                    Interlocked.Exchange(ref saving, 0);
                    lock (writeLock)   /* 20 Dec: one write at a time - a second save could start while this one wrote */
                    {
                        List<string[]> rows;
                        lock (k) rows = (all ?? new List<N>()).Select(n => Row(n)).ToList();
                        if (file == File) Store.Write(file, rows);
                    }
                }
                catch (Exception e) { Interlocked.Exchange(ref saving, 0); if (e is OutOfMemoryException) throw; Program.Log("notes: " + e.Message); }
            });
        }
        static string[] Row(N n)
        {
            return new[] { n.T.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture), n.Kind, n.Lv.ToString(CultureInfo.InvariantCulture), n.Title, n.Text, n.Act, n.More, n.Held,
                n.Quiet ? "1" : "", n.Key, string.Join(",", n.Times.Select(x => x.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))), n.Count.ToString(CultureInfo.InvariantCulture), n.Sev };
        }
        // the self-test: forget what's in memory so the file is read again
        internal static void Reload() { lock (k) all = null; }
        internal static void SaveNow()
        {
            List<string[]> rows;
            lock (k) rows = (all ?? new List<N>()).Select(n => Row(n)).ToList();
            Store.Write(File, rows);
        }
    }
}
