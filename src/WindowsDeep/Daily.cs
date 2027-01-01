// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // The daily summary (1.1.9, Adeeb 20 Dec: "when it does the soft run keep a summary type with useful info, for example date and
    // time disk(c): 90% full ... hold for a year so the diagnostic can be better"). Each soft-run answer replaced yesterday's; now
    // every answer also leaves short dated lines - "2026-12-20 23:02  Disk C: 90% full (42 GB free)" - kept a year in
    // ledger\daily-yyyy-MM.csv (time, check, level, name, value). A line that differs from the last day the run happened becomes
    // an event: its level changed, or (for the lists that matter - startup, drivers, unwanted programs, extensions, services,
    // updates, security) something new or gone. A number moving ("41 GB free" to "40 GB free") is a trend, never an event.
    // The drives' free space is read here directly (one cheap call a day) so "full in N days" comes from a number, not text.
    static class Daily
    {
        static readonly object k = new object();
        static Dictionary<string, Dictionary<string, string[]>> last;   /* check -> name -> {level, value}: the last run day's answer */
        internal static bool Testing;
        // the lists where a new or gone line is news (others change names every day: the busiest programs, the biggest folders)
        static readonly string[] Listy = { "startup", "drivers", "unwanted", "browserext", "svcfail", "winupdate", "bsod", "crash", "pcsecure" };
        static string FileOf(DateTime t) { return Path.Combine(Ledger.Dir, "daily-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        static string One(string s, int max) { s = (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace(',', ';').Trim(); return s.Length > max ? s.Substring(0, max) : s; }
        // "34 GB free", "34.5 GB free" and "33 GB free" are the same line for the diff; "On" and "Off" are not
        internal static string Shape(string v) { return System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(v ?? "", @"[0-9][0-9.,:]*|\b(today|yesterday|AM|PM|Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\b", "#"), @"#([\s;,]*#)+", "#"); }   /* a date is a number too: "arrived today" tomorrow says "arrived yesterday" */
        // the same things in another order aren't a change ("5 · Copilot; Edge" and "5 · Edge; Copilot")
        internal static bool SameThings(string a, string b)
        {
            Func<string, string> k1 = v => string.Join("|", Shape(v).Split(new[] { ';', '·', ',' }).Select(z => z.Trim()).Where(z => z != "").OrderBy(z => z, StringComparer.Ordinal));
            return Shape(a) == Shape(b) || k1(a) == k1(b);
        }
        static void Ensure()
        {
            if (last != null) return;
            last = new Dictionary<string, Dictionary<string, string[]>>();
            if (Testing) return;
            foreach (var r in Store.Read("daily-last.txt", 20000)) { if (r.Length < 4) continue; Dictionary<string, string[]> d; if (!last.TryGetValue(r[0], out d)) last[r[0]] = d = new Dictionary<string, string[]>(); d[r[1]] = new[] { r[2], r[3] }; }
        }
        static void SaveLast()
        {
            if (Testing || !Cfg.History) return;
            Store.Write("daily-last.txt", last.SelectMany(kv => kv.Value.Select(x => new[] { kv.Key, x.Key, x.Value[0], x.Value[1] })).ToList());
        }

        // one check's answer from the soft run (rows: {lv, name, val, ...}); returns the events it made (the self-test reads them)
        public static List<string> Note(string check, List<string[]> rows)
        {
            var made = new List<string>(); if (rows == null) return made;
            var now = DateTime.Now; var sb = new StringBuilder(); var cur = new Dictionary<string, string[]>(); bool unread = false, lists = Listy.Contains(check); int seen = 0;
            foreach (var r in rows)
            {
                if (r.Length < 3 || r[0] == "-1" || string.IsNullOrWhiteSpace(r[1])) continue;
                string name = One(r[1], 80), val = One(r[2], 100); if (cur.ContainsKey(name)) continue; seen++;
                if (lists && r.Length > 4 && r[4] == "u") unread = true; else cur[name] = new[] { r[0], val };   /* a list that couldn't be read is not an empty one, and the line that says so is not a new app */
                sb.Append(now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture)).Append(',').Append(check).Append(',').Append(r[0]).Append(',').Append(name).Append(',').Append(val).Append("\r\n");
            }
            if (seen == 0) return made;
            if (!Testing && Cfg.History) try { Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(FileOf(now), sb.ToString(), new UTF8Encoding(false)); } catch (IOException e) { Program.Log("daily: " + e.Message); }
            Dictionary<string, string[]> before;
            lock (k) { Ensure(); last.TryGetValue(check, out before); if (cur.Count == 0) return made; last[check] = unread ? Kept(before, cur) : cur; }
            if (before != null)
            {
                bool listy = lists, sec = check.StartsWith(SoftRun.SecPrefix, StringComparison.Ordinal);
                foreach (var kv in cur)
                {
                    string[] was; int lv = Lv(kv.Value[0]);
                    if (!before.TryGetValue(kv.Key, out was)) { if (listy) made.Add(Say(check, lv, "New: " + kv.Key + (kv.Value[1] != "" ? " - " + kv.Value[1] : ""), check == "startup" ? "startup" : null)); continue; }
                    int lw = Lv(was[0]);
                    if (lw != lv && (lv <= 2 || lw <= 2)) made.Add(Say(check, lv, Named(kv.Key) + (was[1] != "" ? was[1] : Level(lw)) + " -> " + (kv.Value[1] != "" ? kv.Value[1] : Level(lv)), sec && lv == 2 && lw != 2 ? "security" : null));
                    else if (listy && !SameThings(was[1], kv.Value[1])) made.Add(Say(check, lv, Named(kv.Key) + was[1] + " -> " + kv.Value[1], null));
                    if (made.Count >= 10) break;
                }
                if (listy && !unread && made.Count < 10) foreach (var kv in before) if (!cur.ContainsKey(kv.Key)) { made.Add(Say(check, 0, "Gone: " + kv.Key, null)); if (made.Count >= 10) break; }
            }
            if (!Testing) lock (k) SaveLast();
            return made;
        }
        // part of the list couldn't be read: what was there before stays, until a full look
        static Dictionary<string, string[]> Kept(Dictionary<string, string[]> before, Dictionary<string, string[]> cur) { var d = new Dictionary<string, string[]>(cur); if (before != null) foreach (var kv in before) if (!d.ContainsKey(kv.Key)) d[kv.Key] = kv.Value; return d; }
        static int Lv(string s) { int v; return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 3; }
        static string Level(int lv) { return lv == 0 ? "fine" : lv == 1 ? "worth a look" : lv == 2 ? "a problem" : "no reading"; }
        internal static string Named(string name) { return name.EndsWith(":", StringComparison.Ordinal) ? name + " " : name + ": "; }   /* "Disk C:" already ends in one */
        static string Say(string check, int lv, string text, string major)
        {
            int l = lv >= 0 && lv <= 2 ? lv : 0;
            if (!Testing) { if (major != null) Ledger.Major(major, Math.Max(1, l), major, text, ""); else Notes.Log("change", l, text, "", ""); }
            return (major != null ? "M " : "") + text;
        }

        // the drives, once a day with the soft run: "Disk C: 90% full (42 GB free)", and the free bytes kept 60 days for the
        // trend; full within 7 days at the rate of the last week = major
        public static void Drives()
        {
            if (!Cfg.History) return;
            var rows = new List<string[]>(); var keep = Store.Read("daily-disk.txt", 5000).Where(r => r.Length >= 3).ToList();
            string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize <= 0 || Storage.CloudDrive(d) || Monitor.MakersOwn(d.VolumeLabel)) continue;   /* 21 Dec: Google Drive's G: only repeats another drive's space */
                    string name = "Disk " + d.Name.TrimEnd('\\'); double pct = 100.0 * (d.TotalSize - d.AvailableFreeSpace) / d.TotalSize;
                    rows.Add(new[] { PcHealth.SpaceLv(d).ToString(CultureInfo.InvariantCulture), name, pct.ToString("0", CultureInfo.InvariantCulture) + "% full (" + Storage.Size(d.AvailableFreeSpace) + " free)" });
                    keep.RemoveAll(r => r[0] == today && r[1] == name); keep.Add(new[] { today, name, d.AvailableFreeSpace.ToString(CultureInfo.InvariantCulture) });
                    int days = DaysLeft(keep.Where(r => r[1] == name).ToList(), d.AvailableFreeSpace);
                    if (days >= 0 && days < 7) { if (!keep.Any(r => r[0] == "said" && r[1] == name && r[2] == today)) { Ledger.Major("disk", name == "Disk " + HwSpecs.SystemLetter() + ":" ? 2 : 1, "disk", name + " will be full in about " + days + (days == 1 ? " day" : " days") + " at the rate of the last week", "storage"); keep.Add(new[] { "said", name, today }); } }
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; }
            }
            var cut = ClockGuard.Cut(DateTime.Today.AddDays(-60)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            keep.RemoveAll(r => string.CompareOrdinal(r[0] == "said" ? r[2] : r[0], cut) < 0);
            Store.Write("daily-disk.txt", keep);
            Note("drives", rows);
        }
        // days until full at the rate between the oldest reading within the last 7 days and now, with its largest single fall left out: one big
        // download isn't a trend (1 Jan 2027). -1 when not shrinking or unknown
        internal static int DaysLeft(List<string[]> rows, long freeNow)
        {
            var pts = rows.Where(r => r[0] != "said").Select(r => { DateTime t; long f; return DateTime.TryParseExact(r[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && long.TryParse(r[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out f) ? Tuple.Create(t, f) : null; })
                .Where(p => p != null && (DateTime.Today - p.Item1).TotalDays <= 7 && (DateTime.Today - p.Item1).TotalDays >= 1).OrderBy(p => p.Item1).ToList();
            if (pts.Count == 0) return -1;
            double days = (DateTime.Today - pts[0].Item1).TotalDays, used = pts[0].Item2 - freeNow;
            if (days < 3 || pts.Count < 2) return -1; pts.Add(Tuple.Create(DateTime.Today, freeNow)); int at = Enumerable.Range(1, pts.Count - 1).OrderByDescending(i => pts[i - 1].Item2 - pts[i].Item2).First();
            used -= Math.Max(0, pts[at - 1].Item2 - pts[at].Item2); days -= (pts[at].Item1 - pts[at - 1].Item1).TotalDays; if (days <= 0 || used <= (1L << 28)) return -1;   /* less than 256 MB a few days: no trend */
            return (int)Math.Floor(freeNow / (used / days));
        }
        // the dated lines, for History and the agents: newest first, from 'from'
        public static List<string> Lines(DateTime from, int max)
        {
            var r = new List<string>();
            try
            {
                if (!Directory.Exists(Ledger.Dir)) return r;
                foreach (var f in Directory.GetFiles(Ledger.Dir, "daily-????-??.csv").OrderByDescending(x => x, StringComparer.Ordinal))
                {
                    var l = File.ReadAllLines(f).Reverse().Where(s => s.Length > 16 && string.CompareOrdinal(s.Substring(0, 10), from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) >= 0).ToList();
                    foreach (var s in l) { var c = s.Split(new[] { ',' }, 5); if (c.Length == 5) r.Add(c[0].Replace('T', ' ') + "  " + c[3] + ": " + c[4] + (c[2] == "2" ? "  [problem]" : c[2] == "1" ? "  [worth a look]" : "")); if (r.Count >= max) return r; }
                }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("daily read: " + e.Message); }
            return r;
        }
        // a part was swapped: these checks start over (the next day is their first look - no "wear 41% -> 3%" line)
        public static void ForgetChecks(string[] checks) { lock (k) { Ensure(); foreach (var c in checks) last.Remove(c); SaveLast(); } }
        public static void Forget() { lock (k) last = new Dictionary<string, Dictionary<string, string[]>>(); Store.Delete("daily-last.txt"); Store.Delete("daily-disk.txt"); }
        internal static void ResetForTest() { lock (k) last = new Dictionary<string, Dictionary<string, string[]>>(); }
    }
}
