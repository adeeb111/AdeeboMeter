// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // The event log (1.1.9, Adeeb 20 Dec: "we will record but not notify ... a major minor concept ... for agents they can sort it
    // out"). Everything that becomes a line in What's happened (Notes.Put - the one place every event, balloon and Windows reading
    // passes) is also written here, with:
    //   - an id that only grows, so an agent asks "what's new since 4812" and never misses or repeats one (a clock change can't move it)
    //   - major or minor, by one fixed list (Major below); everything else is minor. A switch per kind in Settings moves it
    //   - the incident it belongs to: problems within 10 minutes of each other are one incident, with the flight recorder's seconds
    // Nothing here pops anything up. A major (or an app reaching the internet for the first time) only sets Pending: a mark on
    // the tray icon and one line on Home, until History is opened. With Notifications off, not even that.
    // Kept one year, a file a month in the data folder's "ledger" folder; never sent anywhere. Clear in History empties it.
    static class Ledger
    {
        public sealed class E { public long Id; public DateTime T; public int Lv; public string Kind = "", Text = "", Sev = "", Why = ""; public long Inc; }   /* Sev: "M" major, "n" shown (first time online), "" minor */
        public sealed class Inc
        {
            public long Id; public DateTime Start, Last; public bool Major, Open; public int Count; public string Kinds = "", Title = "", Fix = "", Outcome = "", Rec = "";
            public DateTime FixAt = DateTime.MinValue, GoneAt = DateTime.MinValue; /* GoneAt: the first recovery after the fix, of a kind that was in trouble here */ public bool ProblemAfterFix;
            internal Inc Copy() { return (Inc)MemberwiseClone(); }
        }
        // the six kinds a switch can move (Settings > Alerts); the reason a line is major carries one of these
        public static readonly string[] MajorKinds = { "inet", "repeat", "disk", "security", "startup", "slow", "hardware" };
        public static readonly string[] MajorNames = { "Internet down over 2 minutes", "The same problem 3 times in 7 days", "Disk full within 7 days", "Security turned off", "New at startup", "Slower than usual for 7 days", "Disk health turned bad" };
        public static bool KindOn(string kind) { return ("," + (Cfg.MajorOff ?? "") + ",").IndexOf("," + kind + ",", StringComparison.Ordinal) < 0; }
        public static void SetKind(string kind, bool major)
        {
            var l = (Cfg.MajorOff ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Where(x => x != kind).ToList();
            if (!major) l.Add(kind); Cfg.MajorOff = string.Join(",", l.Where(x => MajorKinds.Contains(x)).Distinct()); Cfg.Save();
        }

        public static string Dir { get { return DirOverride ?? Path.Combine(Program.DataDir, "ledger"); } }
        internal static string DirOverride;   /* the self-test: a folder of its own */
        static readonly object k = new object();
        static long nextId = -1; static List<E> week; static Inc open; static readonly List<Inc> closedRecent = new List<Inc>();
        static readonly object fileK = new object();   /* taken after k, never before: a line going to a file, and the files renumbered */
        static DateTime inetDownAt = DateTime.MinValue, inetDownMono;   /* 21 Dec (Tomas 2): the length on the clock that never jumps */ static long inetDownId; static bool inetMajor;
        public static volatile int Version;
        public static volatile string Pending = ""; public static DateTime PendingAt = DateTime.MinValue;   /* the Home line and the tray mark; "" = nothing unseen */
        internal static bool Testing;   /* the self-test: no files, no recorder */

        static string MonthFile(string kind, DateTime t) { return Path.Combine(Dir, kind + "-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        static string Iso(DateTime t) { return t.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture); }
        static DateTime FromIso(string s) { DateTime t; return DateTime.TryParseExact(s, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
        static string Clean(string s) { s = (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim(); return s.Length > 300 ? s.Substring(0, 300) : s; }

        // ---------------------------------------------------------------- reading the files back
        static IEnumerable<string> Files(string kind)
        {
            try { return Directory.Exists(Dir) ? Directory.GetFiles(Dir, kind + "-????-??.csv").OrderBy(f => f, StringComparer.Ordinal) : Enumerable.Empty<string>(); }
            catch (Exception e) { if (e is OutOfMemoryException) throw; return Enumerable.Empty<string>(); }
        }
        static IEnumerable<string> LinesOf(string f)
        {
            var l = new List<string>();
            try { using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(fs, Encoding.UTF8)) { string s; while ((s = r.ReadLine()) != null && l.Count < 200000) if (s.Length < 2000) l.Add(s); } }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger read: " + e.Message); }
            return l;
        }
        // id,time,lv,sev,kind,incident,why,text - an id written twice (a line made major later) keeps its last line
        internal static E ParseE(string s)
        {
            var f = s.Split(new[] { ',' }, 8); if (f.Length < 8) return null;
            long id, inc; int lv; var t = FromIso(f[1]);
            if (!long.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id) || t == DateTime.MinValue || !int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out lv)) return null;
            long.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out inc);
            return new E { Id = id, T = t, Lv = lv, Sev = f[3], Kind = f[4], Inc = inc, Why = f[6], Text = f[7] };
        }
        internal static string LineE(E e) { return e.Id.ToString(CultureInfo.InvariantCulture) + "," + Iso(e.T) + "," + e.Lv.ToString(CultureInfo.InvariantCulture) + "," + e.Sev + "," + e.Kind.Replace(',', ' ') + "," + e.Inc.ToString(CultureInfo.InvariantCulture) + "," + e.Why.Replace(',', ' ') + "," + Clean(e.Text); }
        // with the old lines from before this log began first (Old)
        public static List<E> Events(DateTime from) { List<E> was; List<Inc> i; Old(from, out was, out i); var l = Own(from); if (was.Count == 0) return l; var own = new HashSet<string>(l.Select(e => Iso(e.T) + e.Text)); was.RemoveAll(e => own.Contains(Iso(e.T) + e.Text)); was.AddRange(l); return was; }
        // only the lines this log wrote: their numbers are what events_since counts from
        static List<E> Own(DateTime from)
        {
            var byId = new Dictionary<string, E>(StringComparer.Ordinal); bool ahead = ClockGuard.Good; var soon = DateTime.Now.AddDays(1);   /* 21 Dec (Tomas 5, 7): a line dated ahead isn't "the last days"; two PCs' lines with one number are two lines */
            foreach (var f in Files("events"))
            {
                DateTime m; if (!DateTime.TryParseExact(Path.GetFileName(f).Substring(7, 7), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out m) || m.AddMonths(1) <= from.AddDays(-1)) continue;
                foreach (var s in LinesOf(f)) { var e = ParseE(s); if (e != null && e.T >= from && !(ahead && e.T > soon)) byId[Same(e)] = e; }
            }
            var l = byId.Values.OrderBy(e => e.Id).ToList(); for (int i = 1; i < l.Count; i++) if (l[i].Id == l[i - 1].Id) return l.OrderBy(e => e.T).ThenBy(e => e.Id).ToList();
            return l;
        }
        // id,start,last,major,count,kinds,fix,outcome,rec,title
        internal static Inc ParseI(string s)
        {
            var f = s.Split(new[] { ',' }, 10); if (f.Length < 10) return null;
            long id; int n; if (!long.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return null; int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
            return new Inc { Id = id, Start = FromIso(f[1]), Last = FromIso(f[2]), Major = f[3] == "1", Count = n, Kinds = f[5].Replace(' ', ','), Fix = f[6], Outcome = f[7], Rec = f[8], Title = f[9] };
        }
        static string LineI(Inc i) { return i.Id.ToString(CultureInfo.InvariantCulture) + "," + Iso(i.Start) + "," + Iso(i.Last) + "," + (i.Major ? "1" : "0") + "," + i.Count.ToString(CultureInfo.InvariantCulture) + "," + i.Kinds.Replace(',', ' ') + "," + Clean(i.Fix).Replace(',', ';') + "," + Clean(i.Outcome).Replace(',', ';') + "," + i.Rec + "," + Clean(i.Title); }
        // 22 Dec (outside test): an incident is every problem within 10 minutes of the next, so a 100 s outage after small things at the
        // start read as 7.5 minutes. This is the trouble its title names: from its first line to its own last one (its recovery)
        internal static void Trouble(Inc i, IEnumerable<E> events, out DateTime start, out double minutes)
        {
            start = i.Start; var end = i.Last; var mine = events.Where(e => e.Inc == i.Id && e.T >= i.Start.AddMinutes(-1) && e.T <= i.Last.AddMinutes(1)).OrderBy(e => e.T).ToList();
            var head = i.Title == "" ? null : mine.LastOrDefault(e => (e.Lv == 1 || e.Lv == 2) && e.Text == i.Title);
            if (head != null) { start = mine.First(e => e.Kind == head.Kind && (e.Lv == 1 || e.Lv == 2) && e.Lv >= head.Lv).T; end = mine.Last(e => e.Kind == head.Kind).T; if (i.Open && !mine.Any(e => e.Kind == head.Kind && e.Lv == 0 && e.T >= head.T)) end = i.Last > end ? i.Last : end; }
            minutes = Math.Max(0, (end - start).TotalMinutes);
        }
        public static List<Inc> Incidents(DateTime from)
        {
            var r = new Dictionary<string, Inc>(StringComparer.Ordinal); bool ahead = ClockGuard.Good; var soon = DateTime.Now.AddDays(1);
            foreach (var f in Files("incidents")) foreach (var s in LinesOf(f)) { var i = ParseI(s); if (i != null && i.Last >= from && !(ahead && i.Last > soon)) r[Same(i)] = i; }
            lock (k) { foreach (var c in closedRecent) if (c.Last >= from) r[Same(c)] = c.Copy(); if (open != null) r[Same(open)] = open.Copy(); }
            List<E> we; List<Inc> was; Old(from, out we, out was); return r.Values.Concat(was).OrderByDescending(i => i.Start).ToList();
        }

        static void Append(string file, string line)
        {
            if (Testing || !Cfg.History || Cfg.Paused) return;   /* history off: nothing is kept (the self-test runs with it off); paused: nothing until the pause ends */
            lock (fileK) History.AppendOrWait(file, line);   /* 21 Dec (Tomas 8): a stick pulled or a file held - the line waits and goes with the next one */
        }
        static void Ensure()
        {
            if (week != null) return;
            var from = DateTime.Now.AddDays(-8); List<E> w = Testing ? new List<E>() : Own(from);
            long max = 0; if (!Testing) foreach (var f in Files("events").Reverse().Take(2)) foreach (var s in LinesOf(f)) { var e = ParseE(s); if (e != null && e.Id > max) max = e.Id; }
            week = w; nextId = max + 1;
        }

        // ---------------------------------------------------------------- the days before this log began (22 Dec)
        // 1.1.8 wrote what happened only to the history folder (yyyy-mm-dd-events.csv). After an upgrade those days read "no
        // problems recorded" though the outage was in that file. For the time before this log's first live line the old lines are
        // read and grouped the way Record does; a day whose list isn't there is "not known", never "no problems".
        static readonly object oldK = new object(); static string oldKey = ""; static DateTime oldFrom; static List<E> oldE = new List<E>(); static List<Inc> oldI = new List<Inc>();
        static string startKey = ""; static DateTime startAt;
        static readonly string[] LiveKinds = { "inet", "gw", "net", "wifi", "dns", "vpn", "verdict", "pc", "route", "base", "lan", "wake", "call", "stream", "storage" };   /* written as they happen; a line read from Windows (update, power, disk) can be days older than this log */
        const string ClearedFile = "ledger-cleared.txt";
        internal static DateTime Cleared() { if (DirOverride != null) return DateTime.MinValue; try { string f = Store.PathOf(ClearedFile); return File.Exists(f) ? FromIso(File.ReadAllText(f).Split('\t', '\r', '\n')[0]) : DateTime.MinValue; } catch (IOException) { return DateTime.MinValue; } catch (UnauthorizedAccessException) { return DateTime.MinValue; } }   /* 22 Dec: Store.Read drops a row of one column, so the deletion's time was never known */
        // when this log began: its first live line; now while there is none yet
        internal static DateTime Began()
        {
            var fs = Files("events").ToList(); string key = Dir + "|" + (fs.Count > 0 ? fs[0] : ""); lock (oldK) if (startKey == key) return startAt;
            bool ahead = ClockGuard.Good; var soon = DateTime.Now.AddDays(1);
            foreach (var f in fs)
            {
                var first = DateTime.MaxValue; foreach (var s in LinesOf(f)) { var e = ParseE(s); if (e != null && e.T < first && !(ahead && e.T > soon) && LiveKinds.Contains(e.Kind)) first = e.T; }
                if (first != DateTime.MaxValue) { lock (oldK) { startKey = key; startAt = first; } return first; }
            }
            return DateTime.Now;
        }
        static void Old(DateTime from, out List<E> ev, out List<Inc> inc)
        {
            ev = new List<E>(); inc = new List<Inc>(); if (Testing || !Cfg.History || Report.Active) return;
            var began = Began(); if (from >= began) return; var cleared = Cleared(); if (from < cleared) from = cleared; if (from >= began) return;
            string key = Dir + "|" + History.Dir + "|" + Iso(began > DateTime.Now.AddSeconds(-5) ? DateTime.Today : began) + "|" + Iso(cleared);   /* no line yet: began is now, and the old days stay read */
            lock (oldK)
            {
                if (oldKey != key || from < oldFrom)
                {
                    var day0 = from.Date.AddDays(-1); var l = new List<Timeline.Ev>();   /* a day more: an outage over midnight keeps its start, and its number */
                    foreach (var d in History.Days(true).Where(d => d >= day0 && d <= began.Date).OrderBy(d => d)) l.AddRange(History.EventsOf(d).Where(e => e.T < began && e.T >= cleared));
                    List<Inc> made; oldE = Group(l, out made); oldI = made; oldFrom = from.Date; oldKey = key;
                }
                ev = oldE.Where(e => e.T >= from).ToList(); inc = oldI.Where(i => i.Last >= from).Select(i => i.Copy()).ToList();
            }
        }
        // the old lines as this log would have kept them: problems within 10 minutes are one incident, an outage over 2 minutes is
        // major. An incident's number is its start (202612192100) - far above any number this log gives, and the same every time
        internal static List<E> Group(List<Timeline.Ev> lines, out List<Inc> incs)
        {
            var r = new List<E>(); incs = new List<Inc>(); Inc o = null; DateTime down = DateTime.MinValue;
            foreach (var x in lines.OrderBy(z => z.T))
            {
                if (x.Kind == "app") { down = DateTime.MinValue; continue; }   /* AdeeboMeter started again: an outage left open has no known end */
                var e = new E { T = x.T, Lv = x.Lv, Kind = x.Kind ?? "", Text = Clean(x.Text) }; r.Add(e);
                bool problem = x.Lv == 1 || x.Lv == 2, live = !ChangeKinds.Contains(e.Kind) && e.Kind != "diagnosis", waiting = down != DateTime.MinValue && (x.T - down).TotalHours < 24;
                if (live && o != null && (problem || x.Lv == 0) && (waiting || (x.T - o.Last).TotalMinutes <= 10)) JoinOld(o, e);
                else if (live && problem) { o = new Inc { Id = long.Parse(x.T.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture), Start = x.T, Last = x.T }; while (incs.Count > 0 && incs[incs.Count - 1].Id >= o.Id) o.Id = incs[incs.Count - 1].Id + 1; incs.Add(o); JoinOld(o, e); }
                if (e.Kind == "inet" && x.Lv == 2) { if (!waiting) down = x.T; }
                else if (e.Kind == "inet" && (x.Lv == 0 || x.Lv == 1)) { if (x.Lv == 0 && waiting && (x.T - down).TotalMinutes >= 2 && o != null && KindOn("inet")) { o.Major = true; var first = r.FirstOrDefault(z => z.Kind == "inet" && z.T == down); if (first != null) { first.Sev = "M"; first.Why = "inet"; } } down = DateTime.MinValue; }
            }
            return r;
        }
        static void JoinOld(Inc i, E e)
        {
            e.Inc = i.Id; i.Count++; if (e.T > i.Last) i.Last = e.T; if (i.Title == "") i.Title = e.Text;
            if (e.Lv == 2 && !i.ProblemAfterFix) { i.Title = e.Text; i.ProblemAfterFix = true; }   /* the first real problem names it (the flag is free here: an old incident has no fix) */
            if (("," + i.Kinds + ",").IndexOf("," + e.Kind + ",", StringComparison.Ordinal) < 0) i.Kinds = i.Kinds == "" ? e.Kind : i.Kinds + "," + e.Kind;
        }
        // the days in that time that were watched but have no list of what happened ("" when there are none): before this log, with
        // the old list missing, or emptied with Clear
        internal static string NotKnown(DateTime from, DateTime to)
        {
            if (Testing || !Cfg.History || Report.Active) return ""; var began = Began(); if (from >= began) return ""; var cleared = Cleared();
            var l = History.Days().Where(d => d.AddDays(1) > from && d < to && d < began.Date && (d < cleared || History.EventsStamp(d) == "")).OrderBy(d => d).ToList(); if (l.Count == 0) return "";
            string f = l[0].Year == DateTime.Today.Year ? "ddd d MMM" : "ddd d MMM yyyy";
            return "what happened isn't known for " + (l.Count <= 3 ? string.Join(", ", l.Select(d => d.ToString(f, CultureInfo.InvariantCulture))) : l.Count + " days, " + l[0].ToString(f, CultureInfo.InvariantCulture) + " to " + l[l.Count - 1].ToString("ddd d MMM", CultureInfo.InvariantCulture)) + ": AdeeboMeter ran, but there is no list of events from then";
        }
        // the first day anything is known from: what a count over "the kept year" really covers
        internal static DateTime KnownFrom()
        {
            var y = DateTime.Today.AddYears(-1); var b = Began(); if (Testing || !Cfg.History) return b.Date < y ? y : b.Date;
            var c = Cleared(); var d = History.Days(true).Where(x => x >= y && x.AddDays(1) > c && History.EventsStamp(x) != "").DefaultIfEmpty(b.Date).Min(); if (d > b.Date) d = b.Date; return d < y ? y : d;
        }
        // History's list: the last 7 days' old lines. Read once off the window's thread; landed is called when they are in
        static List<Notes.N> oldNotes; static bool oldNotesBusy; static DateTime oldNotesDay;
        internal static List<Notes.N> OldNotes(Action landed)
        {
            lock (oldK)
            {
                if (oldNotes != null && oldNotesDay == DateTime.Today) return oldNotes.Select(n => n.Copy()).ToList();
                if (!oldNotesBusy) { oldNotesBusy = true; System.Threading.ThreadPool.QueueUserWorkItem(delegate { List<Notes.N> l = null; try { l = MakeOldNotes(DateTime.Now.AddDays(-Notes.KeepDays)); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("old notes: " + e.Message); } lock (oldK) { oldNotes = l ?? new List<Notes.N>(); oldNotesDay = DateTime.Today; oldNotesBusy = false; } if (l != null && l.Count > 0 && landed != null) landed(); }); }
                return new List<Notes.N>();
            }
        }
        internal static List<Notes.N> MakeOldNotes(DateTime from)
        {
            List<E> ev; List<Inc> inc; Old(from, out ev, out inc); var l = new List<Notes.N>();
            foreach (var e in ev)
            {
                var n = new Notes.N { T = e.T, Kind = e.Kind, Lv = Math.Max(0, Math.Min(3, e.Lv)), Title = e.Text, Text = "", Act = e.Kind == "wifi" ? "link" : e.Kind == "pc" ? "procs" : "", More = "", Held = "", Quiet = true, Key = "", Sev = e.Sev };
                string fk = Notes.Fold(n); var same = l.FirstOrDefault(z => z.T.Date == n.T.Date && (n.T - z.T).TotalHours < Notes.FoldHours && Notes.Fold(z) == fk);
                if (same == null) { n.Times.Add(e.T); l.Add(n); continue; }
                same.Count++; same.Times.Add(e.T); if (same.Times.Count > Notes.TimesKept) same.Times.RemoveAt(0); same.T = e.T; same.Title = n.Title; if (n.Sev == "M") same.Sev = "M";
            }
            return l.OrderByDescending(n => n.T).ToList();
        }

        // ---------------------------------------------------------------- writing: every line that reaches What's happened
        // Called by Notes.Put (outside its lock). t: when it happened (a Windows reading can be hours old - it never opens an incident).
        public static E Record(DateTime t, string kind, int lv, string title, string text, bool quiet)
        {
            if (Report.Active) return null;
            string words = title + (text != "" && text != title ? " - " + text : "");
            E e; bool show = false;
            lock (k)
            {
                Ensure();
                e = new E { Id = nextId++, T = t, Lv = lv, Kind = kind ?? "", Text = Clean(words) };
                bool problem = lv == 1 || lv == 2, recent = (DateTime.Now - t).TotalMinutes < 10;
                bool live = !ChangeKinds.Contains(e.Kind) && e.Kind != "diagnosis" && forced == null;   /* a change, an update, a daily-summary finding: a record, never an incident */
                if (forced != null && KindOn(forced)) { e.Sev = "M"; e.Why = forced; }
                // the fixed list, as far as it can be told now (internet down: only after 2 minutes - Tick)
                if (e.Sev == "" && problem && recent && live && week.Count(o => o.Kind == e.Kind && (o.Lv == 1 || o.Lv == 2) && (t - o.T).TotalDays < 7 && o.T <= t) >= 2 && KindOn("repeat")) { e.Sev = "M"; e.Why = "repeat"; }
                if (kind == "app" && !quiet && e.Sev == "") e.Sev = "n";   /* an app reaching the internet for the first time: shown, not major */
                if (kind == "inet" && lv == 2) { inetDownAt = t; var gone = DateTime.Now - t; inetDownMono = Clock.Mono - (gone > TimeSpan.Zero && gone.TotalMinutes < 10 ? gone : TimeSpan.Zero); inetDownId = e.Id; inetMajor = false; }
                if (kind == "inet" && (lv == 0 || lv == 1)) inetDownAt = DateTime.MinValue;   /* 1: checked afresh (after sleep, on another network) - how long it was down isn't known */
                // the incident: problems within 10 minutes are one; a recovery joins the open one; an old reading opens none
                bool joins = JoinKinds.Contains(e.Kind) && problem;   /* 21 Dec (diagnosis): a diagnosis or a hardware finding joins the open incident, never opens one */
                if ((live || joins) && forced == null && recent && open != null && (t - open.Last).TotalMinutes <= 10 && (problem || lv == 0)) { Join(open, e); }
                else if (live && recent && problem) { Close(); open = new Inc { Id = e.Id, Start = t, Last = t, Open = true }; Join(open, e); if (!Testing) Recorder.Start(open.Id); }
                week.Add(e); if (week.Count > 5000) week.RemoveRange(0, week.Count - 5000);
                week.RemoveAll(o => (DateTime.Now - o.T).TotalDays > 8);
                if (e.Sev == "M" && e.Inc != 0 && open != null && open.Id == e.Inc) open.Major = true;
                show = e.Sev != "";
            }
            Append(MonthFile("events", t), LineE(e));
            if (show) Shown(e);
            Version++;
            return e;
        }
        static void Join(Inc i, E e)
        {
            e.Inc = i.Id; i.Count++; if (e.T > i.Last) i.Last = e.T;
            if (e.Lv == 0 && i.FixAt != DateTime.MinValue && e.T > i.FixAt && i.GoneAt == DateTime.MinValue && ("," + i.Kinds + ",").IndexOf("," + e.Kind + ",", StringComparison.Ordinal) >= 0) i.GoneAt = e.T;
            if (i.Title == "" || (e.Lv == 2 && i.Title.IndexOf("[2]", StringComparison.Ordinal) < 0)) i.Title = e.Text;
            if (("," + i.Kinds + ",").IndexOf("," + e.Kind + ",", StringComparison.Ordinal) < 0) i.Kinds = i.Kinds == "" ? e.Kind : i.Kinds + "," + e.Kind;
            if (i.FixAt != DateTime.MinValue && e.T > i.FixAt && (e.Lv == 1 || e.Lv == 2)) i.ProblemAfterFix = true;
            if (!Testing) Recorder.Touch(i.Id, e.T);
        }
        // a major found later, from the daily summary or the nightly look (disk, security, startup, slow): it goes through What's
        // happened like everything else (Notes.Log -> Record), marked with its reason - one path, so the page and the log agree
        [ThreadStatic] static string forced;
        public static void Major(string why, int lv, string kind, string text, string act)
        {
            forced = why;
            try { Notes.Log(kind, lv, text, "", act ?? ""); } finally { forced = null; }
        }
        static void Shown(E e)
        {
            if (!Cfg.Alerts) return;
            Pending = e.Text; PendingAt = e.T; Version++;
        }
        public static void Seen() { if (Pending != "") { Pending = ""; Version++; } }
        // a fix that AdeeboMeter (or an assistant through it) ran: written, tied to the open incident; whether the trouble stopped
        // after it is said when the incident closes ("gone 3 min after Flush DNS") - never "fixed by"
        public static volatile string FixBy;   /* who ran the fix now running: "an assistant" from the agent door, else you */
        public static void FixDone(string what) { try { Fix(what, FixBy ?? "you"); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger fix: " + e.Message); } }
        public static void Fix(string what, string by)
        {
            lock (k) { if (open != null) { open.Fix = what + " (" + by + ")"; open.FixAt = DateTime.Now; open.GoneAt = DateTime.MinValue; open.ProblemAfterFix = false; } }
            Record(DateTime.Now, "fix", 0, what, "run by " + by, true);
        }

        // the seconds this PC slept aren't part of an outage: a drop just before sleep was "over 2 minutes" at the first second awake (1 Jan 2027)
        static DateTime tickMono = DateTime.MinValue;
        internal static void Slept(DateTime mono) { if (tickMono != DateTime.MinValue && (mono - tickMono).TotalSeconds > 30 && inetDownAt != DateTime.MinValue && inetDownMono <= tickMono) inetDownMono += mono - tickMono; tickMono = mono; }
        // ---------------------------------------------------------------- every second, from the sampler (cheap: a few compares)
        public static void Tick()
        {
            if (Report.Active) return;
            E up = null; Inc closed = null; long recDone = 0;
            lock (k)
            {
                if (week == null) return;
                var now = DateTime.Now; var mono = Clock.Mono; Slept(mono);
                if (inetDownAt != DateTime.MinValue && !inetMajor && (Clock.Mono - inetDownMono).TotalMinutes >= 2)
                {
                    inetMajor = true;
                    var e = week.FirstOrDefault(o => o.Id == inetDownId);
                    if (e != null && KindOn("inet")) { e.Sev = "M"; e.Why = "inet"; if (open != null && open.Id == e.Inc) open.Major = true; up = e; }
                }
                if (open != null && (now - open.Last).TotalMinutes >= 5) recDone = open.Id;
                if (open != null && (now - open.Last).TotalMinutes > 10 && inetDownAt == DateTime.MinValue) { closed = CloseLocked(); }
            }
            if (up != null) { Append(MonthFile("events", up.T), LineE(up)); Notes.MarkMajor(up.Kind, up.T); Shown(up); Version++; }
            if (recDone != 0 && !Testing) Recorder.Finish(recDone);
            if (closed != null) Append(MonthFile("incidents", closed.Start), LineI(closed));
        }
        static void Close() { var c = CloseLocked(); if (c != null) Append(MonthFile("incidents", c.Start), LineI(c)); }
        static Inc CloseLocked()
        {
            if (open == null) return null;
            var c = open; open = null; c.Open = false;
            if (c.FixAt != DateTime.MinValue) c.Outcome = c.ProblemAfterFix ? "no change after it" : c.GoneAt == DateTime.MinValue ? "nothing seen after it - no new problem, no recovery either" /* 21 Dec: silence is not "gone" */ : "gone " + Math.Max(0, (int)(c.GoneAt - c.FixAt).TotalMinutes) + " min after it";
            if (!Testing) c.Rec = Recorder.FileOf(c.Id);
            closedRecent.Add(c); if (closedRecent.Count > 50) closedRecent.RemoveAt(0);
            Version++;
            return c;
        }
        // the app is closing: an open incident is written as it stands
        public static void Flush() { lock (k) { if (open != null) { var c = open.Copy(); c.Open = true; Append(MonthFile("incidents", c.Start), LineI(c)); } } }

        // ---------------------------------------------------------------- one number, one line (21 Dec, Tomas 7)
        // Every PC counts its lines from 1. With an old PC's ledger copied beside the new one's (or over it while AdeeboMeter
        // runs), two lines share a number: reading keeps both (Same), and the nightly look gives the later one a new number, in
        // time order, with its incident, its recording and its notes. Files without a clash are never touched.
        static string Same(E e) { return e.Id.ToString(CultureInfo.InvariantCulture) + "|" + Iso(e.T) + "|" + e.Kind; }
        static string Same(Inc i) { return i.Id.ToString(CultureInfo.InvariantCulture) + "|" + Iso(i.Start); }
        // a monthly or yearly file dated after next month / next year began: written while the clock was ahead
        internal static bool AheadFile(string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(name, @"-([0-9]{4})(?:-([0-9]{2}))?\.csv$", System.Text.RegularExpressions.RegexOptions.CultureInvariant); if (!m.Success) return false;
            int y = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), mo = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1; var t = DateTime.Today.AddDays(1);
            return y * 12 + mo > t.Year * 12 + t.Month;
        }
        static bool Clash()
        {
            var seen = new Dictionary<long, string>();
            foreach (var f in Files("events")) foreach (var s in LinesOf(f)) { var e = ParseE(s); if (e == null) continue; string id = Same(e), had; if (seen.TryGetValue(e.Id, out had)) { if (had != id) return true; } else seen[e.Id] = id; }
            return false;
        }
        internal static int Renumber()
        {
            if (!Clash()) return 0;
            lock (k) lock (fileK)
            {
                var files = Files("events").Select(f => new KeyValuePair<string, List<string>>(f, LinesOf(f).ToList())).ToList();
                if (files.Any(f => f.Value.Count >= 200000)) return 0;   /* read in part only: never written back */
                var all = new Dictionary<string, E>(StringComparer.Ordinal); foreach (var f in files) foreach (var s in f.Value) { var e = ParseE(s); if (e != null) all[Same(e)] = e; }
                var to = new Dictionary<string, long>(StringComparer.Ordinal); long last = 0; int changed = 0;
                var order = all.Values.OrderBy(e => e.T).ThenBy(e => e.Id).ToList();
                foreach (var e in order) { long n = e.Id > last ? e.Id : last + 1; if (n != e.Id) changed++; to[Same(e)] = last = n; }
                var byId = order.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.ToList());
                // the line an incident number meant: the latest line of that number not after the moment it was used
                Func<long, DateTime, long> newId = (id, at) => { List<E> l; if (id == 0 || !byId.TryGetValue(id, out l)) return id; var o = l.LastOrDefault(e => e.T <= at.AddSeconds(2)) ?? l[0]; return to[Same(o)]; };
                foreach (var f in files) Rewrite(f.Key, f.Value.Select(s => { var e = ParseE(s); if (e == null) return s; long id = to[Same(e)]; e.Inc = newId(e.Inc, e.T); e.Id = id; return LineE(e); }));
                var incs = new Dictionary<string, Inc>(StringComparer.Ordinal);
                foreach (var f in Files("incidents").ToList())
                {
                    var l = LinesOf(f).ToList(); if (l.Count >= 200000) continue;
                    Rewrite(f, l.Select(s => { var i = ParseI(s); if (i == null) return s; incs[Same(i)] = i.Copy(); i.Id = newId(i.Id, i.Start); if (i.Rec != "") i.Rec = i.Id.ToString(CultureInfo.InvariantCulture) + ".csv.gz"; return LineI(i); }));
                }
                Recorder.Renumber(incs.Values.Select(i => Tuple.Create(i.Id, newId(i.Id, i.Start), i.Start)).ToList());
                IncNotes.Renumber(newId);
                if (open != null) open.Id = newId(open.Id, open.Start); foreach (var c in closedRecent) c.Id = newId(c.Id, c.Start); if (inetDownId != 0) inetDownId = newId(inetDownId, DateTime.Now);
                if (week != null) foreach (var e in week) { long id; if (to.TryGetValue(Same(e), out id)) { e.Inc = newId(e.Inc, e.T); e.Id = id; } }
                nextId = Math.Max(nextId, last + 1); Version++; return changed;
            }
        }
        internal static int MendRecordings()
        {
            lock (k) lock (fileK) return Recorder.Mend(Files("incidents").SelectMany(f => LinesOf(f)).Select(ParseI).Where(i => i != null && i.Rec != "").GroupBy(i => i.Id).Select(g => new KeyValuePair<long, DateTime>(g.Key, g.Last().Start)).ToList());
        }
        static void Rewrite(string f, IEnumerable<string> lines) { string tmp = Program.TmpFor(f); Program.WriteFlushed(tmp, lines, new UTF8Encoding(false)); Program.ReplaceFile(tmp, f); }

        // ---------------------------------------------------------------- the nightly look (History.Tidy): roll-up, slow week, retention
        public static void Nightly()
        {
            if (Report.Active || Testing) return;
            if (!ClockGuard.Good) { Program.Log("ledger: this PC's clock can't be trusted yet - nothing added up, nothing deleted"); return; }   /* 21 Dec (Tomas 3) */
            ClockGuard.SetAside(Dir, AheadFile);
            try { int n = Renumber(); if (n > 0) Program.Log("ledger: two PCs' lines shared numbers - " + n + " got new ones"); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger numbers: " + e.Message); }
            try { int n = MendRecordings(); if (n > 0) Program.Log("ledger: " + n + " recording" + (n == 1 ? "" : "s") + " put back beside the right incident"); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger recordings: " + e.Message); }
            try { Hourly.Roll(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger hourly: " + e.Message); }
            try { SlowWeek(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger slow: " + e.Message); }
            try { Passport.Roll(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("passport: " + e.Message); }
            try { Prune(); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("ledger prune: " + e.Message); }
        }
        static void Prune()
        {
            if (!ClockGuard.Good) return;
            Keep.Nightly();   /* 21 Dec: the keep times and the size limit from Settings */
            var cut = DateTime.Today.AddMonths(-12);
            foreach (var kind in new[] { "events", "incidents", "daily" })
                foreach (var f in Files(kind)) { DateTime m; if (DateTime.TryParseExact(Path.GetFileName(f).Substring(kind.Length + 1, 7), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out m) && m.AddMonths(1) < cut) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            Hourly.Prune();
        }
        internal static bool SlowDay(double times, double moreMs) { return times >= 1.5 && moreMs >= 15; }   /* 1 Jan 2027: 5 ms that became 8 is half as much again, and nobody feels it */
        // Slower than usual for 7 days in a row: each of the last 7 days against the same hours of the week, days 8-35 back
        // (the 168-slot normal for this PC). Said once; again only after it got better.
        // how many of the last 7 days were slow; -1: can't be told. Hours on one network are only held against that network's own (lines from
        // before the mark was kept have none: they count for the network you are on most, as they always did)
        internal static int SlowDays(List<Hourly.H> all, DateTime today, out double worst)
        {
            worst = 0; var week = all.Where(h => h.T >= today.AddDays(-7) && h.T < today && !double.IsNaN(h.Net)).ToList();
            string most = week.Where(h => h.On != "").GroupBy(h => h.On).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? ""; Func<Hourly.H, bool> here = h => most == "" || h.On == "" || h.On == most;
            var norm = all.Where(h => h.T < today.AddDays(-7) && !double.IsNaN(h.Net) && here(h)).GroupBy(h => Hourly.Slot(h.T)).ToDictionary(g => g.Key, g => Ring.Middle(g.Select(h => h.Net).ToArray()));
            if (norm.Count < 24) return -1;   /* not a week of normal yet */
            int slow = 0;
            for (int d = 1; d <= 7; d++)
            {
                var day = today.AddDays(-d); var ratios = new List<double>(); var more = new List<double>();
                foreach (var h in week.Where(z => z.T.Date == day && here(z))) { double n; if (norm.TryGetValue(Hourly.Slot(h.T), out n) && n > 0) { ratios.Add(h.Net / n); more.Add(h.Net - n); } }
                if (ratios.Count < 4) return -1;   /* a day with too little measured here: not a week in a row */
                double mid = Ring.Middle(ratios.ToArray()); if (SlowDay(mid, Ring.Middle(more.ToArray()))) { slow++; worst = Math.Max(worst, mid); }
            }
            return slow;
        }
        static void SlowWeek()
        {
            var all = Hourly.Read(DateTime.Today.AddDays(-35), DateTime.Today); double worst; int slowDays = SlowDays(all, DateTime.Today, out worst); if (slowDays < 0) return;
            string flag = Store.Read("ledger-state.txt").Where(r => r.Length > 1 && r[0] == "slow").Select(r => r[1]).FirstOrDefault() ?? "";
            if (slowDays == 7 && flag != "1") { Major("slow", 1, "slow", "The internet has been slower than your usual for 7 days in a row (about " + worst.ToString("0.0", CultureInfo.InvariantCulture) + "x on the same hours)", "guide:whats"); Store.Write("ledger-state.txt", new[] { new[] { "slow", "1" } }); }
            else if (slowDays < 4 && flag == "1") Store.Write("ledger-state.txt", new[] { new[] { "slow", "0" } });
        }

        // ---------------------------------------------------------------- what History's filters and the agents ask
        public static List<E> Since(long after, string sev, int limit, out long newest)
        {
            var all = Own(DateTime.Now.AddMonths(-13)); newest = all.Count > 0 ? all.Max(e => e.Id) : 0;
            lock (k) if (nextId > 0) newest = Math.Max(newest, nextId - 1);
            return all.Where(e => e.Id > after && (sev == "major" ? e.Sev == "M" : sev == "minor" ? e.Sev != "M" : true)).Take(Math.Max(1, Math.Min(101, limit))).ToList();   /* 101: events_since asks one more than its 100 to know if more wait */
        }
        public static List<E> Recent(int days) { lock (k) { Ensure(); if (days <= 7) return week.Where(e => (DateTime.Now - e.T).TotalDays <= days).ToList(); } return Events(DateTime.Now.AddDays(-days)); }
        internal static readonly string[] JoinKinds = { "diagnosis", "hardware" };
        internal static readonly string[] ChangeKinds = { "change", "update", "power", "fix", "startup", "security", "disk", "hardware", "mark" };   /* what Changes lists besides the network changes below */
        internal static readonly string[] NetChanges = { "net", "wifi", "vpn", "dns", "route" };
        public static List<E> Changes(DateTime from, DateTime to) { return Events(from).Where(e => e.T <= to && (ChangeKinds.Contains(e.Kind) || (NetChanges.Contains(e.Kind) && e.Lv != 2))).ToList(); }
        // everything in the ledger folder: events, incidents, daily summaries, the hourly lines, ISP passport, apps by the hour,
        // folder growth, the GPU minutes (GpuNow.HistFile) - and the flight recorder. Returns how many files couldn't go (QA 21 Dec BUG-12).
        public static int Clear()
        {
            lock (k) { week = new List<E>(); open = null; closedRecent.Clear(); Pending = ""; }
            if (DirOverride == null) Store.Write(ClearedFile, new[] { new[] { Iso(DateTime.Now) } }); Agents.Clear(); AppTrack.Forget(); AgentTimeline.Clear();   /* the time first: a token read that starts now already knows it */   /* the old lines stay in the history folder, for the graphs: this list doesn't bring them back */
            lock (oldK) { startKey = ""; oldKey = ""; oldE = new List<E>(); oldI = new List<Inc>(); oldNotes = null; }
            History.DropWaiting(Dir); int left = History.DeleteAll(Dir) + History.DeleteAll(Path.Combine(Dir, ClockGuard.AsideDir)) + Recorder.Clear(); Version++;
            return left;
        }
        internal static void ResetForTest() { lock (k) { week = new List<E>(); nextId = 1; open = null; closedRecent.Clear(); inetDownAt = DateTime.MinValue; Pending = ""; } }
        internal static Inc OpenNow() { lock (k) return open == null ? null : open.Copy(); }
        internal static void AgeOpenForTest(double minutes) { lock (k) { if (open != null) open.Last = open.Last.AddMinutes(-minutes); if (inetDownAt != DateTime.MinValue) { inetDownAt = inetDownAt.AddMinutes(-minutes); inetDownMono = inetDownMono.AddMinutes(-minutes); } } }
    }

    // ================================================================== one line an hour, kept a year (and the 168-slot normal)
    // From the minute rows the night after: the middle router and internet times, loss, CPU, memory, data. hourly-yyyy.csv.
    static class Hourly
    {
        static string FileOf(int year) { return Path.Combine(Ledger.Dir, "hourly-" + year.ToString(CultureInfo.InvariantCulture) + ".csv"); }
        static double Mid(List<double> l) { return Ring.Middle(l.ToArray()); }   /* QA 21 Dec (BUG-14): an even count gives the mean of the two middles */
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", CultureInfo.InvariantCulture); }
        public static int Slot(DateTime t) { return (int)t.DayOfWeek * 24 + t.Hour; }
        public static void Roll()
        {
            DateTime last = DateTime.Today.AddDays(-31), mark = Store.DayMark("ledger-hourly.txt"); if (mark > last) last = mark;
            for (var day = last.AddDays(1); day < DateTime.Today; day = day.AddDays(1))
            {
                var d = History.Load(day);
                if (d.M.Count > 0) try { RollDay(day, d); } catch (IOException e) { Program.Log("hourly: " + e.Message); return; }
                Store.SetDayMark("ledger-hourly.txt", day);
            }
        }
        // one day's 24 lines. QA 21 Dec (BUG-19): a roll-up cut off before its day was marked done runs again on the next start -
        // lines of that day already in the file are replaced, never added a second time. Column 10 (new): the minutes measured.
        internal static void RollDay(DateTime day, History.Day d)
        {
            var sb = new StringBuilder(); string prefix = day.ToString("yyyy-MM-ddT", CultureInfo.InvariantCulture);
            for (int h = 0; h < 24; h++)
            {
                var rows = d.M.Where(r => (int)(r[0] / 3600) == h).ToList(); if (rows.Count == 0) continue;
                Func<int, List<double>> col = c => rows.Select(r => r[c]).ToList();
                double worst = rows.Where(r => !double.IsNaN(r[1]) && r[1] <= 2).Select(r => r[1]).DefaultIfEmpty(double.NaN).Max();
                sb.Append(day.AddHours(h).ToString("yyyy-MM-ddTHH", CultureInfo.InvariantCulture)).Append(',').Append(N(worst)).Append(',').Append(N(Mid(col(5)))).Append(',').Append(N(Mid(col(6))))
                  .Append(',').Append(N(col(11).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Average())).Append(',').Append(N(Mid(col(2)))).Append(',').Append(N(Mid(col(3))))
                  .Append(',').Append(N(col(13).Where(x => !double.IsNaN(x)).Sum())).Append(',').Append(N(col(14).Where(x => !double.IsNaN(x)).Sum()))
                  .Append(',').Append(rows.Count.ToString(CultureInfo.InvariantCulture)).Append(',').Append(NetOf(d, h)).Append("\r\n");
            }
            Directory.CreateDirectory(Ledger.Dir); string f = FileOf(day.Year);
            if (File.Exists(f) && File.ReadLines(f).Any(s => s.StartsWith(prefix, StringComparison.Ordinal)))
            {
                var keep = File.ReadLines(f).Where(s => !s.StartsWith(prefix, StringComparison.Ordinal)).ToList();
                string tmp = f + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                File.WriteAllText(tmp, (keep.Count > 0 ? string.Join("\r\n", keep) + "\r\n" : "") + sb.ToString());
                Program.ReplaceFile(tmp, f);   /* one step: the year's file as it was, or with this day once */
            }
            else File.AppendAllText(f, sb.ToString());
        }
        // column 11 (1 Jan 2027): a short mark of the network most of that hour was on, so home is never held against the office. The mark says
        // nothing by itself: it is not the network's name
        static string NetOf(History.Day d, int h)
        {
            var k = Enumerable.Range(0, Math.Min(d.M.Count, d.Net.Count)).Where(i => (int)(d.M[i][0] / 3600) == h && !string.IsNullOrEmpty(d.Net[i])).GroupBy(i => d.Net[i]).OrderByDescending(g => g.Count()).FirstOrDefault(); return k == null ? "" : Mark(k.Key);
        }
        internal static string Mark(string net) { uint x = 2166136261; foreach (char c in net) x = unchecked((x ^ c) * 16777619); return x.ToString("x8", CultureInfo.InvariantCulture); }
        public static void Prune() { if (!ClockGuard.Good) return; try { foreach (var f in Directory.Exists(Ledger.Dir) ? Directory.GetFiles(Ledger.Dir, "hourly-????.csv") : new string[0]) { int y; if (int.TryParse(Path.GetFileName(f).Substring(7, 4), out y) && y < DateTime.Today.Year - 1) File.Delete(f); } } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        // rows: hour, worst level, router ms, internet ms, loss %, cpu %, memory %, MB down, MB up, minutes measured (NaN in lines before 21 Dec)
        public sealed class H { public DateTime T; public double Lv, Gw, Net, Loss, Cpu, Mem, Down, Up, Min; public string On = ""; }
        public static List<H> Read(DateTime from, DateTime to)
        {
            var r = new Dictionary<DateTime, H>();   /* QA 21 Dec (BUG-19): an hour written twice by an old cut-off roll-up counts once (the last line) */
            for (int y = from.Year; y <= to.Year; y++)
            {
                var f = FileOf(y); if (!File.Exists(f)) continue;
                try
                {
                    foreach (var s in File.ReadLines(f))
                    {
                        var c = s.Split(','); if (c.Length < 9) continue; DateTime t;
                        if (!DateTime.TryParseExact(c[0], "yyyy-MM-ddTHH", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || t < from || t >= to) continue;
                        Func<int, double> P = i => { double v; return double.TryParse(c[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; };
                        r[t] = new H { T = t, Lv = P(1), Gw = P(2), Net = P(3), Loss = P(4), Cpu = P(5), Mem = P(6), Down = P(7), Up = P(8), Min = c.Length > 9 ? P(9) : double.NaN, On = c.Length > 10 ? c[10].Trim() : "" };
                    }
                }
                catch (IOException e) { Program.Log("hourly read: " + e.Message); }
            }
            return r.Values.OrderBy(h => h.T).ToList();
        }
        // the middle internet time per hour of the week (0-167) over [from, to)
        public static Dictionary<int, double> Normal(DateTime from, DateTime to) { return Normal(from, to, h => h.Net); }
        // the same for any measure of the hourly line (QA 21 Dec BUG-18: compare's usual for CPU, memory, router, loss, data)
        public static Dictionary<int, double> Normal(DateTime from, DateTime to, Func<H, double> of)
        {
            return Read(from, to).Where(h => !double.IsNaN(of(h))).GroupBy(h => Slot(h.T)).ToDictionary(g => g.Key, g => Mid(g.Select(of).ToList()));
        }
        // the average Mb/s of an hour from its MB total: over the minutes measured (an hour line before 21 Dec: the whole hour).
        // 22 Dec (numbers): when the clocks go back one hour holds 120 minutes - capped at 60, its Mb/s came out double
        public static double Rate(double mb, double minutes) { return double.IsNaN(mb) ? double.NaN : mb * 8 / ((double.IsNaN(minutes) || minutes <= 0 ? 60 : Math.Min(120, minutes)) * 60); }
        public static Dictionary<int, double> Day(DateTime day) { return Read(day, day.AddDays(1)).ToDictionary(h => h.T.Hour, h => h.Net); }
    }
}
