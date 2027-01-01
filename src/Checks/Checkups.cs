// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
// Checkups (1.1.8, Adeeb 2 Dec: "we have 200+ tools - make them work together and give a verdict"):
//   ToolMemory  - every tool run (Toolbox, Terminal, PC Care, a checkup) keeps its rows and time, so a checkup reuses a
//                 fresh answer instead of running it again (tool-results.json, the last run of each tool, 7 days).
//   Checkups    - recipes in knowledge/checkups.txt: a problem, its areas, and the tools or investigations that answer each.
//   Verdict     - one sentence (the decision rules may lead it), an area strip, why (each fact with its tool and when), what
//                 to do (the rows' own buttons first), and what was ruled out. The same from the Problem page, the
//                 Terminal (checkup / verdict) and reports.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AdeeboMeter
{
    static class ToolMemory
    {
        public sealed class Res
        {
            public string Id = "", Key = ""; public DateTime At; List<string[]> rows = new List<string[]>(); byte[] small;
            /* 22 Dec (memory): a page's kept answer is one long text, up to 400 KB each and 14 pages - held packed, unpacked when it is
               read. Ask once and keep the result: every call unpacks again */
            public List<string[]> Rows { get { var z = small; return z == null ? rows : ((List<object>)Json.Parse(Unzip(z))).Cast<List<object>>().Select(r => r.Select(x => x as string ?? "").ToArray()).ToList(); } set { rows = value; small = null; Lv = -1; } }
            internal int Lv = -1; bool fail; int size;   /* what Level found, and whether it was a failed check: known without unpacking */
            internal bool Fail { get { return small != null ? fail : Failed(rows); } }
            string Text() { return Json.Write(rows.Select(r => (object)r.Cast<object>().ToList()).ToList()); }
            internal void Pack() { if (small != null || rows.Sum(r => r.Sum(x => (x ?? "").Length)) < 4000) return; fail = Failed(rows); Level(this); string t = Text(); size = System.Text.Encoding.UTF8.GetByteCount(t); small = Zip(t); rows = null; }
            internal int Size { get { return small != null ? size : System.Text.Encoding.UTF8.GetByteCount(Text()); } }   /* the rows' bytes in the file */
            /* the rows as they stand in the file: a packed page goes through as it is, never parsed */
            internal void WriteRows(Stream to)
            {
                if (small == null) { var b = System.Text.Encoding.UTF8.GetBytes(Text()); to.Write(b, 0, b.Length); return; }
                using (var z = new System.IO.Compression.GZipStream(new MemoryStream(small), System.IO.Compression.CompressionMode.Decompress)) z.CopyTo(to, 16384);
            }
            static byte[] Zip(string t) { using (var ms = new MemoryStream()) { using (var z = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Fastest)) using (var w = new StreamWriter(z, new System.Text.UTF8Encoding(false))) w.Write(t); return ms.ToArray(); } }
            static string Unzip(byte[] b) { using (var z = new System.IO.Compression.GZipStream(new MemoryStream(b), System.IO.Compression.CompressionMode.Decompress)) using (var r = new StreamReader(z, System.Text.Encoding.UTF8)) return r.ReadToEnd(); }
        }
        static volatile Dictionary<string, Res> mem; static readonly object k = new object(); static DateTime savedAt = DateTime.MinValue; static bool dirty;
        static string FileName { get { return testFile ?? Path.Combine(Program.DataDir, "tool-results.json"); } }
        static void Load()
        {
            if (mem != null) return; var got = new Dictionary<string, Res>(StringComparer.Ordinal);
            try { Read(got); } finally { mem = got; System.Threading.Interlocked.Increment(ref Version); }   /* set once it's whole: a page that peeks never waits on a half-read file */
        }
        // 22 Dec: a fix to how something is read or judged must not be undone by an answer kept from before it ("virtualization
        // off" stayed on Hardware for a day). Raise an id's number when its answers change meaning: the older kept ones are left out
        // 2: Hardware's virtualization; who signed the start-up programs; memory per program (Clean-up); who keeps the PC busy
        static readonly Dictionary<string, int> rules = new Dictionary<string, int>(StringComparer.Ordinal) { { "page:hw", 2 }, { "page:apps", 2 }, { "tidy", 2 }, { "pcwhy", 3 }, { "precall", 2 }, { "prematch", 2 }, { "golive", 2 }, { "marketopen", 2 } };
        internal static int RuleOf(string id) { int n; return rules.TryGetValue(id ?? "", out n) ? n : 1; }
        internal static List<string> ReadForTest(string file) { var was = testFile; testFile = file; try { var m = new Dictionary<string, Res>(StringComparer.Ordinal); Read(m); return m.Keys.OrderBy(x => x, StringComparer.Ordinal).ToList(); } finally { testFile = was; } }
        [ThreadStatic] static string testFile;
        // 22 Dec (Adeeb: "it should be saving that view until another run is completed"): what a page shows stays, with its time, until a
        // newer answer replaces it. Verdicts (Home, Ask, a checkup) still use 7 days at most
        public const double View = 3650.0 * 1440;
        static bool Shown(string id) { return id.StartsWith(PageKeep.Prefix, StringComparison.Ordinal) || id.StartsWith(SoftRun.SecPrefix, StringComparison.Ordinal) || Sections.Contains(id); }
        static bool Failed(List<string[]> rows) { return rows.Count > 0 && rows.All(r => r.Length > 4 && r[1] == "Couldn't check" && r[4] == "u"); }
        static void Read(Dictionary<string, Res> mem)
        {
            try
            {
                if (!File.Exists(FileName) || new FileInfo(FileName).Length > MaxFile) return;
                var all = Json.Parse(File.ReadAllText(FileName)) as List<object>; if (all == null) { readBad = new FileInfo(FileName).Length > 0; return; }
                foreach (var o in all.OfType<Dictionary<string, object>>())
                {
                    /* review r3: one odd entry (an id that isn't text, a null) is skipped - it used to stop the read and the rest was lost at the next save */
                    try
                    {
                        object idO, key, at, rows; if (!o.TryGetValue("id", out idO) || !o.TryGetValue("at", out at) || !o.TryGetValue("rows", out rows)) continue; o.TryGetValue("key", out key);
                        string id = idO as string; if (string.IsNullOrEmpty(id)) continue;
                        object rl; if ((o.TryGetValue("rule", out rl) && rl is double ? (int)(double)rl : 1) < RuleOf(id)) continue;   /* 22 Dec: made by a rule that was wrong - read again, not shown */
                        DateTime t; if (!DateTime.TryParseExact(Convert.ToString(at, CultureInfo.InvariantCulture), "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) || Clock.Age(t).TotalDays > (Shown(id) ? View / 1440 : 7)) continue;   /* 19 Dec: dated ahead is as old as can be */
                        var rs = (rows as List<object> ?? new List<object>()).OfType<List<object>>().Select(r => r.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture) ?? "").ToArray()).ToList();
                        var kept = new Res { Id = id, Key = Convert.ToString(key, CultureInfo.InvariantCulture) ?? "", At = t, Rows = rs }; if (id.StartsWith(PageKeep.Prefix, StringComparison.Ordinal)) kept.Pack(); mem[id] = kept;
                    }
                    catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tool memory: an entry skipped - " + e.GetType().Name); }
                }
            }
            catch (IOException e) { Program.Log("tool memory: " + e.Message); readBad = true; } catch (UnauthorizedAccessException e) { Program.Log("tool memory: " + e.Message); readBad = true; }
        }
        // 19 Dec (T4-7): the kept file couldn't be read (locked at start, damaged) - it is never written over with only this session's
        // answers; it's read again before the first save, and what it held is kept
        static volatile bool readBad;
        // a tool's answer, kept (inputs make the key: "mtr 1.1.1.1" and "mtr 8.8.8.8" aren't the same answer)
        // only the tools a checkup uses, and the ones a section's tiles read (Sections below), are kept - each to 80 rows,
        // one answer per tool, 7 days: the store stays small in memory and on disk
        static HashSet<string> wanted;
        // 2 Dec ("put the 245 tools to work"): the tools a page shows as a kept answer - Home, PC Care's tiles, Gamer,
        // Streamer, Markets, Sports - and the ones What's wrong's rules read. Read-only tools; none takes a secret.
        public static readonly string[] Sections = {
            "disk", "endurance", "disklat", "space", "diskspeed", "pressure", "bg", "gpu", "leaks", "handles", "cpuheld", "pcwhy",
            "battery", "wakeup", "laptop", "drivers", "usbtree", "pcie", "edid", "bluetooth", "winupdate", "svcfail", "changed", "hidden",
            "crash", "events", "bsod", "startup", "printer", "pcsecure", "unwanted", "tidy",
            "fullspeed", "charger", "woke", "headset", "browserext", "gateway", "ramcheck",   /* 1.1.9: what the soft run and the Home card read */
            "clock", "ntp", "proxy", "dnscmp", "dnsrace", "mtu", "vpnleak", "dupip", "usb", "feltslow", "ipv6score", "netsnap", "roams",
            "prematch", "tonight", "besttime", "gpn", "tickrate", "srvchange", "board", "console", "lag",
            "golive", "obs", "afterstream", "bloat", "speedtest", "capfc", "datause", "netcap", "marketopen", "tradelat", "tradetape", "rushhour", "month" };
        // 22 Dec: "Delete all saved history now" while a page or the soft run was reading brought the deleted days back a moment later.
        // Every deletion moves the epoch on; a read says which one it began in, and what began before the deletion is dropped
        static int epoch; static DateTime forgotAt = DateTime.MinValue; static readonly HashSet<string> forgotIds = new HashSet<string>(StringComparer.Ordinal);
        public static int Epoch { get { lock (k) return epoch; } }
        public static void Put(string id, string[] inputs, List<string[]> rows) { Put(id, inputs, rows, -1); }
        public static void Put(string id, string[] inputs, List<string[]> rows, int since)
        {
            if (string.IsNullOrEmpty(id) || rows == null || rows.Count == 0) return;
            if (wanted == null) { try { wanted = new HashSet<string>(Checkups.All().SelectMany(d => d.Steps).Where(s => s.Kind == "tool").Select(s => s.Id).Concat(Sections).Concat(FullView.ReadyIds()), StringComparer.Ordinal); }   /* 19 Dec (H5-25): every tool a Ready card or chip reads is kept too */ catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tool memory: the checkup list could not be read, tried again on the next answer - " + e.GetType().Name); return; } }
            bool page = id.StartsWith(PageKeep.Prefix, StringComparison.Ordinal);   /* 1.1.9 (21 Dec): a page's kept facts - one row of JSON (PageKeep.cs) */
            if (!wanted.Contains(id) && !page && !id.StartsWith(SoftRun.SecPrefix, StringComparison.Ordinal)) return;   /* 1.1.9: Security's checks are kept the same way */
            if (page && rows.Sum(r => r.Sum(x => (x ?? "").Length)) > 400000) { Program.Log("tool memory: " + id + " too big to keep"); return; }   /* the file is read only up to 6 MB */
            var now = new Res { Id = id, Key = string.Join("|", (inputs ?? new string[0]).Select(s => (s ?? "").Trim())).TrimEnd('|'), At = DateTime.Now, Rows = rows.Take(80).Select(r => r.Select(x => page ? x ?? "" : Draw.Trunc(x ?? "", 400)).ToArray()).ToList() }; if (page) now.Pack();   /* made and packed before the lock */
            lock (k)
            {
                if (since >= 0 && since != epoch && forgotIds.Contains(id)) return;   /* made of what was deleted meanwhile */
                Load(); Res was; if (Failed(rows) && mem.TryGetValue(id, out was) && !was.Fail) return;   /* a check that got no answer never takes the last good one off the page */
                mem[id] = now;
                dirty = true; System.Threading.Interlocked.Increment(ref Version);
            }
            SaveSoon();   /* review: never writes under k (a page reading an answer waited on the disk) */
        }
        // one write a few seconds after the last answer: ten PC Care tools in a row make one save, and none is lost (each was
        // only saved 30 s after the one before, so most of a PC Care run vanished on a restart)
        static int saveQueued;
        static void SaveSoon()
        {
            if (System.Threading.Interlocked.Exchange(ref saveQueued, 1) == 1) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { System.Threading.Thread.Sleep(4000); System.Threading.Interlocked.Exchange(ref saveQueued, 0); Save(); }
                catch (Exception e) { System.Threading.Interlocked.Exchange(ref saveQueued, 0); if (e is OutOfMemoryException) throw; Program.Log("tool memory: " + e.Message); }
            });
        }
        public static Res Get(string id, string key, double maxMinutes)
        {
            lock (k) { Load(); Res r; return mem.TryGetValue(id, out r) && (r.Key == (key ?? "")) && Clock.Age(r.At).TotalMinutes <= maxMinutes ? r : null; }
        }
        // the newest answer whatever was typed in (a tile shows the last one run), or null when older than maxMinutes
        public static Res Latest(string id, double maxMinutes)
        {
            if (mem == null) { Warm(); return null; }   /* pages ask while painting: the file is read once on a worker, never on the window's thread */
            lock (k) { Res r; return mem.TryGetValue(id ?? "", out r) && Clock.Age(r.At).TotalMinutes <= maxMinutes ? r : null; }
        }
        internal static bool Keeps(string id) { return Sections.Contains(id); }
        public static bool Ready { get { return mem != null; } }   /* the kept answers are read in: "never checked" can be told from "not read yet" */
        static int warming;
        public static int Version;   /* goes up when the kept answers are read in or a new one is kept: pages that show them redraw */
        public static void Warm()
        {
            if (mem != null || System.Threading.Interlocked.Exchange(ref warming, 1) == 1) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { var ct = Cost.Start(); lock (k) Load(); Cost.Stop("start.kept-answers", ct); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("tool memory: " + e.Message); } });
        }
        // a kept answer judged: 2 a problem, 1 worth a look, 0 fine, 3 nothing to judge (only information) - like PC Care's cards
        public static int Level(Res r)
        {
            if (r == null) return 3; if (r.Lv >= 0) return r.Lv; int lv = 3; var rows = r.Rows;
            bool judged = rows.Any(x => !(x.Length > 4 && x[4] == "u") && x.Length > 0 && (x[0] == "0" || x[0] == "1" || x[0] == "2"));   /* a u row worth a look counts only beside rows that judged: alone it's a missing input (unknown) */
            foreach (var x in rows) { int v; if (x.Length > 4 && x[4] == "u" && (!judged || x[0] != "1" && x[0] != "2")) continue;   /* "u": an input missing or a part unavailable - not a finding; 19 Dec (T4-8): unless the tool marked it worth a look itself (the one measurement it's for, missing) */ if (x.Length > 1 && int.TryParse(x[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) && v >= 0 && v <= 2 && (lv == 3 || v > lv)) lv = v; }
            r.Lv = lv; return lv;
        }
        // review: every row is "u" (couldn't check, counters off, no answer in time) - nothing was found out at all, so the
        // answer is Unknown, not "Checked"; one information row (no battery, not enough history) is still Checked
        public static bool OnlyUnknown(Res r)
        {
            if (r == null) return false; bool u = false;
            foreach (var x in r.Rows) { if (x.Length < 2 || x[0] == "-1") continue; if (x.Length > 4 && x[4] == "u") u = true; else return false; }
            return u;
        }
        // its one line: the Verdict row when there is one, else the worst row's name and value
        public static string Line(Res r)
        {
            if (r == null) return ""; int lv = Level(r); var rows = r.Rows;
            var v = rows.FirstOrDefault(x => x.Length > 2 && x[1] == "Verdict" && !(x.Length > 4 && x[4] == "u")); if (v != null && v[2] != "") return v[2];
            var w = rows.FirstOrDefault(x => x.Length > 2 && x[0] == lv.ToString(CultureInfo.InvariantCulture) && !(x.Length > 4 && x[4] == "u")); if (w == null && lv == Levels.Unknown) w = rows.FirstOrDefault(x => x.Length > 2 && x[0] != "-1" && x[1] != "");   /* nothing could be measured: its own row says why */ if (w == null) w = rows.FirstOrDefault(x => x.Length > 2 && x[0] == lv.ToString(CultureInfo.InvariantCulture));   /* the level came from a part that couldn't be read (Level counts it): that row is the line, never an empty one */ return w == null ? "" : w[1] + (w[2] != "" ? " - " + w[2] : "");
        }
        // every kept answer younger than maxHours as rule facts: "<tool>:1" worth a look, "<tool>:2" a problem (decide.txt)
        public static Dictionary<string, string> Facts(double maxHours)
        {
            var f = new Dictionary<string, string>(StringComparer.Ordinal); List<Res> all;
            lock (k) { Load(); all = mem.Values.Where(r => Clock.Age(r.At).TotalHours <= maxHours).ToList(); }
            foreach (var r in all)
            {
                if (!string.IsNullOrEmpty(r.Key) || r.Id.StartsWith(SoftRun.SecPrefix, StringComparison.Ordinal)) continue;   /* hunt 19 H5-10: an answer about one server, game or broker isn't evidence about the one in front of you now */
                int lv = Level(r); if (lv != 1 && lv != 2) continue; string line = Line(r);
                f[r.Id + ":1"] = line; if (lv == 2) f[r.Id + ":2"] = line; foreach (var x in r.Rows) { int one; if (x.Length > 2 && !(x.Length > 4 && x[4] == "u") && int.TryParse(x[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out one)) Decide.RowFact(f, r.Id, one, x[1], x[2]); }
            }
            return f;
        }
        // a file that can't be read put aside under name.bad-<date> (one a day: today's older one is replaced); false when it couldn't be moved
        internal static bool MoveAside(string file, DateTime now)
        {
            try
            {
                if (!File.Exists(file)) return true;
                string to = file + ".bad-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                if (File.Exists(to)) File.Delete(to);
                File.Move(file, to); Program.Log("tool memory: an unreadable file was put aside as " + Path.GetFileName(to)); return true;
            }
            catch (IOException e) { Program.Log("tool memory: " + e.Message); return false; } catch (UnauthorizedAccessException e) { Program.Log("tool memory: " + e.Message); return false; }
        }
        static readonly object saving = new object(); static long saveSeq, written;
        internal static List<string> Kept() { lock (k) { Load(); return mem.Keys.ToList(); } }
        // 22 Dec: "Delete all saved history now" takes the pages worked out from it too - off the memory and the disk, now
        internal static void Forget(IEnumerable<string> ids)
        {
            lock (k) { Load(); epoch++; forgotAt = DateTime.Now; foreach (var id in ids) { forgotIds.Add(id); if (mem.Remove(id)) dirty = true; } System.Threading.Interlocked.Increment(ref Version); }
            Save();
        }
        // 22 Dec (memory): one entry at a time, straight to the file - the save used to unpack every page at once, with the pages waiting on the lock
        const int MaxFile = 6000000;   /* bytes: a bigger file is never read, so one is never written */
        static string Head(Res r) { return "{\"id\":" + Json.Write(r.Id) + ",\"rule\":" + RuleOf(r.Id).ToString(CultureInfo.InvariantCulture) + ",\"key\":" + Json.Write(r.Key) + ",\"at\":" + Json.Write(r.At.ToString("o", CultureInfo.InvariantCulture)) + ",\"rows\":"; }
        // what doesn't fit stays in memory only: the biggest pages first, a tool's answer only when no page is left
        static List<Res> Fit(List<Res> list)
        {
            var sizes = list.ToDictionary(r => r, r => (long)System.Text.Encoding.UTF8.GetByteCount(Head(r)) + r.Size + 2); long sum = sizes.Values.Sum() + 2; if (sum <= MaxFile) return list;
            var left = new HashSet<Res>();
            foreach (var r in list.OrderBy(r => r.Id.StartsWith(PageKeep.Prefix, StringComparison.Ordinal) ? 0 : 1).ThenByDescending(r => sizes[r])) { if (sum <= MaxFile) break; left.Add(r); sum -= sizes[r]; }
            Program.Log("tool memory: too big for the file, kept until the app closes: " + string.Join(", ", left.Select(r => r.Id))); return list.Where(r => !left.Contains(r)).ToList();
        }
        static void WriteAll(Stream f, List<Res> list)
        {
            Action<string> put = s => { var b = System.Text.Encoding.UTF8.GetBytes(s); f.Write(b, 0, b.Length); }; bool first = true; put("[");
            foreach (var r in list)
            {
                put((first ? "" : ",") + Head(r));
                r.WriteRows(f); put("}"); first = false;
            }
            put("]");
        }
        internal static void SaveForTest(string file) { testFile = file; try { lock (k) dirty = true; Save(); } finally { testFile = null; } }
        internal static Dictionary<string, Res> AllForTest(string file) { testFile = file; try { var m = new Dictionary<string, Res>(StringComparer.Ordinal); Read(m); return m; } finally { testFile = null; } }
        public static void Save()
        {
            List<Res> list; long seq;
            if (readBad)
            {
                var again = new Dictionary<string, Res>(StringComparer.Ordinal); readBad = false; Read(again);
                /* 19 Dec PC review: still unreadable - it's moved aside once (kept as tool-results.json.bad-<date>) and a fresh one is
                   written; it used to block every save for good. Locked so it can't move either: tried again on the next save */
                if (readBad) { if (!MoveAside(FileName, DateTime.Now)) return; readBad = false; }
                lock (k) if (mem != null) foreach (var kv in again) if (!mem.ContainsKey(kv.Key) && !(forgotIds.Contains(kv.Key) && kv.Value.At <= forgotAt)) mem[kv.Key] = kv.Value;
            }
            lock (k)
            {
                if (mem == null || !dirty) return; dirty = false; savedAt = DateTime.UtcNow; seq = ++saveSeq;
                list = mem.Values.Where(r => Clock.Age(r.At).TotalDays <= (Shown(r.Id) ? View / 1440 : 7)).ToList();   /* only which ones, under the lock */
            }
            lock (saving)   /* written outside k: a page peeking at an answer never waits on the disk */
                try { if (seq < written) return; list = Fit(list); SafeFile.WriteParts(FileName, f => WriteAll(f, list)); written = seq; }   /* an older snapshot never overwrites a newer one */
                catch (IOException e) { Program.Log("tool memory: " + e.Message); lock (k) dirty = true; } catch (UnauthorizedAccessException e) { Program.Log("tool memory: " + e.Message); lock (k) dirty = true; }   /* review r2: a failed write is tried again (on the next save, and on quit) */
        }
    }

    static class Checkups
    {
        public sealed class Step { public string Area = "", Kind = "", Id = ""; public string[] Inputs = new string[0]; public double Ttl; }
        public sealed class Def { public string Id = "", Title = "", Icon = "", Blurb = "", Ask = ""; public List<Step> Steps = new List<Step>(); public int Seconds; }
        static List<Def> defs; static readonly object k = new object();
        public static List<Def> All()
        {
            lock (k)
            {
                if (defs != null) return defs; var l = new List<Def>();
                foreach (var line in Knowledge.RawText("checkups").Split('\n')) { var d = Parse(line); if (d != null) l.Add(d); }
                foreach (var d in l.Where(x => x.Steps.Count == 1 && x.Steps[0].Kind == "all").ToList())   /* "all": every other checkup's steps, once each */
                {
                    var st = new List<Step>(); foreach (var o in l.Where(x => x != d)) foreach (var s in o.Steps) if (!st.Any(z => z.Kind == s.Kind && z.Id == s.Id && (z.Area == s.Area || s.Inputs.SequenceEqual(z.Inputs)))   /* 19 Dec (T10-8): the same tool with the same inputs runs once, whatever area it sits in */ && !(s.Inputs.Any(i => i.Contains("{in}"))) && !(s.Kind == "flow" && o.Ask != "" && o.Ask != "-")) st.Add(s);   /* 19 Dec (T10-4): a flow of a checkup that asks for a site would check a default one (github.com) nobody typed */
                    d.Steps = st;
                }
                return defs = l;
            }
        }
        // id | title | icon | what it looks at | seconds | ask (an input, or -) | steps: Area=tool:id[@minutes][#input#input] or Area=flow:id
        public static Def Parse(string line)
        {
            line = (line ?? "").TrimEnd('\r'); if (line.Trim() == "" || line.StartsWith("#", StringComparison.Ordinal)) return null;
            var f = line.Split('|').Select(s => s.Trim()).ToArray(); int sec; if (f.Length < 7 || !int.TryParse(f[4], out sec)) return null;
            var d = new Def { Id = f[0], Title = f[1], Icon = f[2], Blurb = f[3], Seconds = sec, Ask = f[5] == "-" ? "" : f[5] };
            foreach (var part in f[6].Split(',').Select(s => s.Trim()).Where(s => s != ""))
            {
                if (part == "all") { d.Steps.Add(new Step { Kind = "all" }); continue; }
                int eq = part.IndexOf('='); if (eq <= 0) continue; string area = part.Substring(0, eq), src = part.Substring(eq + 1);
                var ins = src.Split('#'); string head = ins[0]; double ttl = 0; int at = head.IndexOf('@'); if (at > 0) { double.TryParse(head.Substring(at + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out ttl); head = head.Substring(0, at); }
                int c = head.IndexOf(':'); if (c <= 0) continue;
                d.Steps.Add(new Step { Area = area, Kind = head.Substring(0, c), Id = head.Substring(c + 1), Inputs = ins.Skip(1).ToArray(), Ttl = ttl });
            }
            return d.Steps.Count > 0 ? d : null;
        }

        // ---------- the verdict
        public sealed class Area { public string Name = ""; public int Lv = 3; public string Line = ""; }
        public sealed class Fact { public int Lv; public string Area = "", Name = "", Val = "", Adv = "", Src = "", SrcId = "", Act = ""; public DateTime At; public bool Kept, Out, Tip;   /* Out: nothing online works, which leads every answer; Tip: a guided check's end that names no fault of this moment */ }
        public sealed class Verdict
        {
            public readonly List<string> NotRun = new List<string>();   /* the steps the time limit left out, by their check id */
            public string Id = "", Title = "", Sentence = "", Also = "", Since = ""; public int Lv = 3, WhyMore;   /* WhyMore: findings past the 8 shown (T55-2) */ public DateTime At = DateTime.Now; public bool Stopped;
            public List<Area> Areas = new List<Area>(); public List<Fact> Why = new List<Fact>(); public List<KeyValuePair<string, string>> Do = new List<KeyValuePair<string, string>>(); public List<string> RuledOut = new List<string>();
            public List<Fact> All = new List<Fact>();
            /* 21 Dec (diagnosis): one shape for every answer - Dx.Shape fills it */
            public string HeadArea = "";   /* the area the sentence is about: only findings there support it */
            public string Confidence = "", Basis = "", Verify = ""; public DateTime Started = DateTime.MinValue; public bool Led, LedTested;   /* LedTested: the leading rule rests on a test run in this checkup, not on kept facts */
            public List<string> Affected = new List<string>(), Against = new List<string>(), Missing = new List<string>();
        }
        public static volatile Verdict LastVerdict;
        // "Did the fix work?" (2 Dec): the last verdict of each checkup this session - running it again checks everything fresh
        // (no kept answers) and says what changed: fixed, still there, new
        static readonly Dictionary<string, Verdict> previous = new Dictionary<string, Verdict>(StringComparer.Ordinal);
        public static string SinceText(Verdict was, Verdict now)
        {
            if (was == null || now == null) return "";
            var fixedA = new List<string>(); var still = new List<string>(); var fresh = new List<string>();
            foreach (var a in now.Areas)
            {
                var p = was.Areas.FirstOrDefault(z => z.Name == a.Name); if (p == null) continue;
                bool wasBad = p.Lv == 1 || p.Lv == 2, isBad = a.Lv == 1 || a.Lv == 2;
                if (wasBad && !isBad && a.Lv == 0) fixedA.Add(L.T(a.Name)); else if (wasBad && isBad) still.Add(L.T(a.Name)); else if (!wasBad && isBad) fresh.Add(L.T(a.Name));
            }
            if (fixedA.Count + still.Count + fresh.Count == 0) return "";
            var parts = new List<string>();
            if (fixedA.Count > 0) parts.Add(L.T("fixed") + ": " + string.Join(", ", fixedA));
            if (still.Count > 0) parts.Add(L.T("still there") + ": " + string.Join(", ", still));
            if (fresh.Count > 0) parts.Add(L.T("new") + ": " + string.Join(", ", fresh));
            return string.Format(L.T("Since {0}"), was.At.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture)) + " - " + string.Join(" · ", parts);
        }
        static int Lv(string[] r) { int l; return r != null && r.Length > 0 && int.TryParse(r[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out l) ? l : 3; }

        // run a checkup: tool(id, inputs, run) runs one Toolbox tool; titles names it. input fills {in}. status says what's on.
        static readonly object running = new object();
        // 19 Dec (T11-8): one checkup at a time, from any page, the Terminal or an assistant - two at once sent the same tests
        // twice and each overwrote the other's "since last time"
        public static Verdict Run(Def d, Monitor m, string input, Func<string, string[], Toolkit.Run, List<string[]>> tool, Func<string, string> titleOf, Action<string> status, Func<bool> stop, int seconds = 0)
        {
            if (!System.Threading.Monitor.TryEnter(running)) return new Verdict { Id = d.Id, Title = d.Title, Stopped = true, Sentence = L.T("Another checkup is already running - try again when it's done.") };
            try { Dx.InCheckup = true; var v = RunOne(d, m, input, tool, titleOf, status, stop, seconds); Dx.Keep(v); return v; }
            finally { Dx.InCheckup = false; System.Threading.Monitor.Exit(running); }
        }
        internal static List<string[]> NowSpace(List<string[]> kept) { try { var now = PcHealth.SpaceRows(); return kept.Where(r => r.Length < 2 || !(r[1] ?? "").StartsWith("Space on ", StringComparison.Ordinal)).Concat(now).ToList(); } catch (System.IO.IOException) { return kept; } catch (UnauthorizedAccessException) { return kept; } }
        // the same for the pages: read off the window's thread, at most once a minute (null: not read yet)
        static volatile List<string[]> space; static DateTime spaceAt = DateTime.MinValue; static int spaceBusy;
        internal static List<string[]> SpaceSeen()
        {
            if (SelfTest.Running) return null;
            if ((space == null || (Clock.Mono - spaceAt).TotalSeconds > 60) && System.Threading.Interlocked.CompareExchange(ref spaceBusy, 1, 0) == 0)
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { space = PcHealth.SpaceRows(); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } finally { spaceAt = Clock.Mono; System.Threading.Interlocked.Exchange(ref spaceBusy, 0); } });
            return space;
        }
        static Verdict RunOne(Def d, Monitor m, string input, Func<string, string[], Toolkit.Run, List<string[]>> tool, Func<string, string> titleOf, Action<string> status, Func<bool> stop, int seconds)
        {
            /* 22 Dec: seconds is the whole checkup's limit (0: none). 10 s of it are kept for the reading of the rows. A step that finds no time is named in NotRun */
            DateTime until = seconds > 0 ? DateTime.UtcNow.AddSeconds(seconds - 10) : DateTime.MaxValue; Func<double> left = () => until == DateTime.MaxValue ? 1e6 : (until - DateTime.UtcNow).TotalSeconds;
            string pkey = d.Id + "|" + (input ?? "").Trim().ToLowerInvariant();   /* hunt 19 H4-8: "did the fix work?" compares the same site or game, never another */
            var v = new Verdict { Id = d.Id, Title = d.Title }; Verdict was; lock (previous) previous.TryGetValue(pkey, out was);
            if (was != null && Clock.Age(was.At).TotalHours > 2) was = null;   /* "did the fix work?" is a re-run within 2 hours; later runs use kept answers again */
            int ep0 = m == null ? 0 : m.Epoch; bool mixed = false;   /* T5-8: sleep or a new network during the run */
            /* the kind of link comes from the link: no "Wi-Fi" finding on a PC that hangs on a cable */
            if (m != null) { string kind; lock (m.L) kind = m.AdapterKind; if (kind != "Wi-Fi" && d.Steps.Any(s => s.Area == "Wi-Fi")) { var w = new Def { Id = d.Id, Title = d.Title, Icon = d.Icon, Blurb = d.Blurb, Seconds = d.Seconds, Ask = d.Ask }; foreach (var s in d.Steps) w.Steps.Add(s.Area != "Wi-Fi" ? s : new Step { Area = "Connection", Kind = s.Kind, Id = s.Id, Inputs = s.Inputs, Ttl = s.Ttl }); d = w; } }
            bool webHeld = false; foreach (var s in d.Steps)
            {
                if (stop != null && stop()) { v.Stopped = true; break; }
                var ins = s.Inputs.Select(i => i.Replace("{in}", input ?? "")).ToArray(); string key = string.Join("|", ins).TrimEnd('|');
                if (s.Kind == "tool")
                {
                    string title = titleOf != null ? titleOf(s.Id) : s.Id; var kept = s.Ttl > 0 && was == null ? ToolMemory.Get(s.Id, key, s.Ttl) : null;   /* again: checked fresh, so a fix shows */ List<string[]> rows; DateTime at;
                    if (kept != null) { rows = kept.Rows; at = kept.At; if (s.Id == "disk") rows = NowSpace(rows); }
                    else if (left() < 5) { v.NotRun.Add(s.Id); v.Stopped = true; continue; }
                    else
                    {
                        if (status != null) status(L.T("Running") + ": " + L.T(title) + "...");
                        try { var tin = ins.Concat(Enumerable.Repeat("", 4)).Take(Math.Max(4, ins.Length)).ToArray(); string sid = s.Id; rows = Toolkit.Guarded(rr => tool(sid, tin, rr), new Toolkit.Run { Deadline = DateTime.UtcNow.AddSeconds(Math.Min(60, left() - 3)) }, (int)Math.Max(1, Math.Min(90, left() - 3))) ?? new List<string[]>(); }   /* 60 s soft, 90 s hard (hang hunt 13 Dec) */
                        catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("checkup " + s.Id + ": " + e.Message); rows = new List<string[]> { new[] { "3", "Couldn't check", Draw.Trunc(e.Message, 90), "", "u" } }; }
                        at = DateTime.Now; if (m != null && m.Epoch != ep0) mixed = true; if (!mixed && !(stop != null && stop())) ToolMemory.Put(s.Id, ins, rows);   /* a step measured across a change isn't kept */
                    }
                    if (seconds > 0 && left() < 1) { v.NotRun.Add(s.Id); v.Stopped = true; }   /* cut while it ran: its rows so far stand */
                    foreach (var r in rows) if (r.Length >= 3 && Lv(r) >= 0 && r.Length > 4 && r[4] == "u" && v.Missing.Count < 6) v.Missing.Add(L.T(title) + ": " + r[2]);   /* 21 Dec: what couldn't be measured */
                    foreach (var r in rows) if (r.Length >= 3 && Lv(r) >= 0 && !(r.Length > 4 && r[4] == "u")) v.All.Add(   /* review: "u" (an input missing, a part unavailable) isn't a finding */new Fact { Lv = Lv(r), Area = s.Area, Name = r[1], Val = r[2], Adv = r.Length > 3 ? r[3] : "", Act = r.Length > 5 ? r[5] : "", Src = title, SrcId = s.Id, At = kept != null && s.Id == "disk" && r[1].StartsWith("Space on ", StringComparison.Ordinal) ? DateTime.Now : at, Kept = kept != null && !(s.Id == "disk" && r[1].StartsWith("Space on ", StringComparison.Ordinal)) });
                }
                else if (s.Kind == "flow")
                {
                    if (status != null) status(L.T("Running") + ": " + s.Area + "...");
                    var g = new GuideRun { Input = input ?? "" };
                    if (seconds <= 0) Investigate.Run(s.Id, m, g, delegate { });
                    else if (left() < 5) { v.NotRun.Add("whatswrong " + s.Id); v.Stopped = true; continue; }
                    else if (!Investigate.Run(s.Id, m, g, (int)left())) { v.NotRun.Add("whatswrong " + s.Id); v.Stopped = true; g.Lv = -1; }
                    foreach (var o in g.ObservedCopy()) v.All.Add(new Fact { Lv = int.Parse(o[1], CultureInfo.InvariantCulture), Area = s.Area, Name = o[2], Val = o[3], Src = g.Title, SrcId = "flow:" + s.Id, At = DateTime.Now });
                    webHeld |= g.WebHeld; if (g.Lv >= 0 && g.Finding != "") v.All.Add(new Fact { Lv = g.Lv, Area = s.Area, Name = "Verdict", Val = g.Finding, Tip = g.Tip, Adv = g.GoLabel, Src = g.Title, SrcId = "flow:" + s.Id, At = DateTime.Now, Act = g.GoTab });
                }
            }
            if (stop != null && stop()) v.Stopped = true;   /* stopped during its last step */
            if (m != null && m.Epoch != ep0) mixed = true;
            if (m != null && !v.Stopped && !webHeld && !mixed) try { Outage(v, d, Situation.Judge(SituationNow.Of(m)));   /* no new questions: the steps asked them */ } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("checkup outage: " + e.Message); }
            Judge(v, d, Decide.Facts(m));
            if (mixed) v.Also = L.T("The network changed during this checkup (sleep or another network) - run it again for one clean answer.") + (v.Also != "" ? " " + v.Also : "");
            /* 19 Dec (T62-1): a stopped checkup says so - "nothing wrong" from the steps that ran is not a finished all-clear,
               and it never replaces the last finished verdict others read */
            if (v.Stopped)
            {
                if (v.Lv == 0) { v.Lv = 3; v.Sentence = L.T("Stopped early - nothing wrong in the steps that ran. Run it again for a full answer."); }
                else v.Also = L.T("Stopped early - some steps didn't run.") + (v.Also != "" ? " " + v.Also : "");
            }
            if (!v.Stopped && !mixed) { v.Since = SinceText(was, v); lock (previous) previous[pkey] = v; }
            try { Dx.Shape(v, m); } catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("dx shape: " + e.Message); }
            ToolMemory.Save(); if (!v.Stopped) LastVerdict = v; return v;
        }

        // 22 Dec (truth test): a dead line leads the answer of every checkup that looks at the network, whatever its steps caught - one that began
        // a moment before the line went, or saw one late reply, said "17% free". Read once more at the end, by the judgement Home uses
        internal static void Outage(Verdict v, Def d, Situation.Result sit)
        {
            var f = sit == null ? null : sit.Top; if (f == null || f.Lv != 2 || !Situation.IsDead(f.K)) return;
            var step = d.Steps.FirstOrDefault(s => s.Kind == "flow" && s.Id != "pc"); if (step == null) return;
            var own = v.All.FirstOrDefault(x => x.Name == "Verdict" && x.Lv == 2 && x.Area == step.Area && x.SrcId == "flow:" + step.Id); if (own != null && (step.Id == "whats" || step.Id == "slow")) { own.Out = true; return; }   /* these two name the dead part themselves */
            v.All.Add(new Fact { Lv = 2, Area = step.Area, Name = "No internet", Val = SituationNow.OutEn(f), SrcId = "now", Src = "Home", At = DateTime.Now, Out = true, Act = "guide:whats", Adv = "Run What's wrong?" });
        }
        // the facts the rules can name: <tool id>:1 / :2 when that tool found something worth a look / a problem, <area>:2 ...
        public static Dictionary<string, string> ToolFacts(Verdict v)
        {
            var f = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var x in v.All.Where(z => z.Lv == 1 || z.Lv == 2))
            {
                string id = x.SrcId.StartsWith("flow:", StringComparison.Ordinal) ? x.SrcId.Substring(5) : x.SrcId, area = x.Area.ToLowerInvariant().Replace(' ', '_'); if (area == "connection") area = "wi-fi";   /* the same step on a cable: the rules know it by one name */
                string said = x.Name == "Verdict" && x.Val != "" ? x.Val : x.Name + (x.Val != "" ? ": " + x.Val : "");   /* "Fix this first: Verdict: ..." */
                Decide.RowFact(f, id, x.Lv, x.Name, x.Val);
                if (!f.ContainsKey(id + ":1")) f[id + ":1"] = said;
                if (x.Lv == 2 && !f.ContainsKey(id + ":2")) f[id + ":2"] = said;
                if (!f.ContainsKey("area." + area + ":" + x.Lv)) f["area." + area + ":" + x.Lv] = said;
            }
            return f;
        }
        // a guided check's "can't say" (level 3). No VPN on this PC, or no drops but the VPN went off once, is an answer, not a missing one
        internal static bool CantTell(string src, string val) { return (src ?? "").StartsWith("flow:", StringComparison.Ordinal) && src != "flow:vpn" && !(val ?? "").StartsWith("No network drops", StringComparison.Ordinal); }
        // one verdict from every fact: the areas, the sentence (a rule may lead it), why, what to do, what's ruled out
        public static void Judge(Verdict v, Def d, Dictionary<string, string> known)
        {
            var areas = d.Steps.Select(s => s.Area).Distinct().ToList();
            foreach (var a in areas)
            {
                var fs = v.All.Where(x => x.Area == a && x.Lv <= 2).ToList(); int lv = fs.Count == 0 ? 3 : fs.Max(x => x.Lv);
                var top = fs.Where(x => x.Lv == lv).OrderBy(x => x.Name == "Verdict" ? 0 : 1).FirstOrDefault();
                v.Areas.Add(new Area { Name = a, Lv = lv, Line = top == null ? "" : top.Name == "Verdict" ? top.Val : top.Name + (top.Val != "" ? " - " + top.Val : "") });
            }
            /* 22 Dec: when the first guided check ran and couldn't tell (every check off, a sign-in page maybe in the way) it never ends as "nothing wrong" */
            var cant = v.All.Any(x => x.Lv == 1 || x.Lv == 2) ? null : v.All.FirstOrDefault(x => x.Name == "Verdict" && (x.SrcId ?? "").StartsWith("flow:", StringComparison.Ordinal)); if (cant != null && cant.Lv != 3) cant = null;
            if (cant != null) foreach (var a in v.Areas.Where(a => a.Name == cant.Area)) { a.Lv = 3; a.Line = cant.Val; }
            // 1 Jan 2027: the same for every guided check, not only the first: an area whose own check couldn't tell isn't "nothing wrong" because of one fine row in it
            foreach (var f in v.All.Where(x => x.Name == "Verdict" && x.Lv == 3 && CantTell(x.SrcId, x.Val))) foreach (var a in v.Areas.Where(a => a.Name == f.Area && a.Lv == 0)) { a.Lv = 3; a.Line = f.Val; }
            v.Lv = v.Areas.Where(a => a.Lv <= 2).Select(a => a.Lv).DefaultIfEmpty(3).Max();
            bool state = Rank.AsksState(d.Id); Func<Fact, int> rank = x => x.Out ? 9 : Rank.Of(x.Lv, x.Tip || Rank.Standing(x.SrcId, x.Name, x.Val), state);   /* 22 Dec: what is wrong now comes before what is always so (Rank) */
            var bad = v.All.Where(x => x.Lv == 2 || x.Lv == 1).OrderByDescending(rank).ThenBy(x => x.Tip || Rank.Weak(x.Name) ? 1 : 0).ThenBy(x => x.Name == "Verdict" ? 1 : 0).ToList();   /* 22 Dec: "disk speed vs its ceiling" is never said above a drive with no room or another finding of its level */
            var whyAll = bad.GroupBy(x => x.Name + "|" + x.Val).Select(g => g.First()).ToList(); v.Why = whyAll.Take(8).ToList(); v.WhyMore = Math.Max(0, whyAll.Count - 8);
            // the rules: the shared facts and every tool's own, for this checkup
            var facts = new Dictionary<string, string>(known, StringComparer.Ordinal); foreach (var id in v.All.Select(x => x.SrcId ?? "").Distinct()) foreach (var old in facts.Keys.Where(z => z.StartsWith(id + "[", StringComparison.Ordinal)).ToList()) facts.Remove(old);   /* the rows just read, never an older row beside them */ foreach (var kv in ToolFacts(v)) facts[kv.Key] = kv.Value;
            var rules = Decide.Rules().Where(r => Decide.Matches(r, d.Id, facts)).OrderByDescending(r => r.Lv == 3 ? -1 : r.Lv).ToList();
            var worst = v.Why.FirstOrDefault(x => x.Out) ?? v.Why.FirstOrDefault(x => x.Name != "Verdict"); if (worst == null || v.Why.Count > 0 && rank(v.Why[0]) > rank(worst)) worst = v.Why.FirstOrDefault();
            /* 22 Dec: the first guided check already weighed its own rows - at the same level its finding is said, not one of its rows */
            var said = v.All.FirstOrDefault(x => x.Name == "Verdict" && (x.SrcId ?? "").StartsWith("flow:", StringComparison.Ordinal)); if (said != null && worst != null && said.Val != "" && said.Lv <= 2 && said.Lv > 0 && !worst.Out && !(said.Tip && !Rank.Weak(worst.Name)) && rank(said) >= rank(worst)) worst = said;
            int top0 = worst == null ? 0 : rank(worst); bool alsoOnly = !state && top0 == 1 && v.Areas.Any(a => a.Lv == 0);   /* only things that are always so, and none of them bad: nothing is wrong, and they are named */
            if (!state && worst != null) v.Lv = alsoOnly ? 0 : top0 >= 3 || top0 == 2 && d.Id == "all" ? worst.Lv : 1;
            var lead = rules.FirstOrDefault(r => r.Lead && r.Lv >= Math.Min(2, Math.Max(0, v.Lv == 3 ? 0 : v.Lv)) && (state || top0 < 3 || !Rank.HistoryRules.Contains(r.Id)) && (top0 != 9 || r.When.Contains("out_now")));
            v.HeadArea = lead == null && worst != null ? worst.Area : "";
            v.Led = lead != null;
            if (lead != null) { var fresh = new Verdict(); fresh.All.AddRange(v.All.Where(x => !x.Kept)); var ff = ToolFacts(fresh); v.LedTested = lead.When.Any(w => { string got; return !w.StartsWith("!", StringComparison.Ordinal) && Decide.Find(ff, w, out got); }); }
            foreach (var a in v.Areas.Where(a => a.Lv == 3)) if (!v.Missing.Contains(a.Name)) v.Missing.Add(a.Name);
            if (lead != null) { v.Sentence = Decide.Fill(lead.Finding, facts); v.Lv = Math.Max(lead.Lv, v.Lv == 3 ? 0 : v.Lv); }
            else if (worst != null) v.Sentence = (alsoOnly ? string.Format(L.T("Nothing wrong found in {0} areas."), v.Areas.Count(a => a.Lv == 0)) + " " + L.T("Worth knowing") + ": " : v.Lv == 2 ? "" : L.T("Worth a look") + ": ") + worst.Area + " - " + (worst.Name == "Verdict" ? worst.Val : worst.Val != "" ? worst.Name.TrimEnd(':') : worst.Name) + (worst.Name != "Verdict" && worst.Val != "" ? ": " + worst.Val : "");
            else v.Sentence = v.Areas.Any(a => a.Lv == 0) ? string.Format(L.T("Nothing wrong found in {0} areas."), v.Areas.Count(a => a.Lv == 0)) : L.T("Nothing could be checked.");
            if (cant != null && lead == null && worst == null) { v.Lv = 3; v.Sentence = L.T("Can't tell yet") + ": " + cant.Val; }
            var second = v.Areas.Where(a => (a.Lv == 1 || a.Lv == 2) && (worst == null || a.Name != worst.Area)).OrderByDescending(a => a.Lv).FirstOrDefault();
            int fine = v.Areas.Count(a => a.Lv == 0);
            v.Also = (second != null ? L.T("Also") + ": " + second.Name + " - " + second.Line + ". " : "") + (fine > 0 && v.Lv >= 1 ? string.Format(L.T("{0} other areas checked out."), fine) : "");
            foreach (var r in rules.Where(r => r != lead && r.Lv <= 2).Take(4)) v.Why.Insert(Math.Min(v.Why.Count, 1), new Fact { Lv = r.Lv, Area = "", Name = L.T("Also known"), Val = Decide.Fill(r.Finding, facts), Src = L.T("what AdeeboMeter already knew"), SrcId = "decide", At = DateTime.Now, Kept = true });
            // what to do: the rows' own buttons first (worst first), then the rules' next steps
            foreach (var x in bad.Where(x => x.Act != "")) { string t = x.Adv != "" ? x.Adv : x.Name; if (v.Do.Count < 3 && !v.Do.Any(z => z.Value == x.Act)) v.Do.Add(new KeyValuePair<string, string>(t, x.Act)); }
            foreach (var r in rules.Where(r => r.Next != "").Take(3)) if (v.Do.Count < 4) v.Do.Add(new KeyValuePair<string, string>(Decide.Fill(r.Next, facts), ""));
            foreach (var a in v.Areas.Where(a => a.Lv == 0)) v.RuledOut.Add(a.Name + (a.Line != "" ? " - " + a.Line : ""));
        }
        public static Def Find(string id) { return All().FirstOrDefault(d => d.Id.Equals(id ?? "", StringComparison.OrdinalIgnoreCase)); }
        public static string Ago(DateTime t) { var d = DateTime.Now - t; return d.TotalMinutes < 2 ? L.T("now") : d.TotalHours < 1 ? string.Format(L.T("{0} min ago"), (int)d.TotalMinutes) : d.TotalDays < 1 ? string.Format(L.T("{0} h ago"), (int)d.TotalHours) : t.Date == DateTime.Today.AddDays(-1) ? L.T("yesterday") + " " + t.ToString(Draw.Loc("HH:mm"), CultureInfo.CurrentCulture) : t.ToString(Draw.Loc("d MMM HH:mm"), CultureInfo.CurrentCulture); }
    }
}
