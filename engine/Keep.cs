// AdeeboMeter's engine - what is kept, and how it survives a pulled plug and a clock that is wrong.
//   - Lines are only ever added, never changed: a power cut can cost the last line, nothing else. Every line of what happened is on
//     the disk before the next thing is done, and carries a checksum, so a damaged one is left out and never misread.
//   - A Pi has no clock battery: it starts at about the time it was cut off, and is put right when a time server answers. So each line
//     has the seconds since the device started, which never jump, beside the time; what was written before the clock was known gets its
//     right time from the day it is, once, for the whole start. Nothing is moved, so nothing can be moved twice.
//   - A long history is read as a stream: asking for the last ten lines never loads a year.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // one kind of lines in files of so many each, named by their first number (events-000000005001.csv)
    sealed class Book
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; readonly string name; readonly bool flush; readonly int each; readonly Func<string> dir; readonly object k = new object();
        long next = -1; int inLast; string last; readonly List<KeyValuePair<long, string>> held = new List<KeyValuePair<long, string>>(); public const int MostHeld = 5000; public static volatile int ReadErrors;   /* goes up when something couldn't be read: "couldn't read" is never "nothing happened" */
        public Book(string name, Func<string> dir, int each, bool flush) { this.name = name; this.dir = dir; this.each = each; this.flush = flush; }
        static uint Sum(string s) { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; return h; }
        static string Seal(string s) { return s + "#" + Sum(s).ToString("x8", C); }
        static string Open(string l) { int i = l.Length - 9; uint h; return i > 0 && l[i] == '#' && uint.TryParse(l.Substring(i + 1), NumberStyles.HexNumber, C, out h) && h == Sum(l.Substring(0, i)) ? l.Substring(0, i) : null; }
        long FirstOf(string f) { long n; return long.TryParse(Path.GetFileNameWithoutExtension(f).Substring(name.Length + 1), NumberStyles.None, C, out n) ? n : -1; }
        public List<string> Files() { try { return Directory.GetFiles(dir(), name + "-*.csv").Where(f => FirstOf(f) >= 0).OrderBy(FirstOf).ToList(); } catch (DirectoryNotFoundException) { return new List<string>(); }   /* not there yet; closed to us is something else */ catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { ReadErrors++; Program.Log("history: " + e.Message); return new List<string>(); } }
        // atLeast: the highest number known from elsewhere, so a damaged last file never gives one out again
        public void Start(long atLeast)
        {
            lock (k) { held.Clear(); inLast = 0; last = null; long top = atLeast; var f = Files(); if (f.Count > 0) { last = f[f.Count - 1]; Mended = Mend(last); long cut = Mended; int bad = 0; foreach (var l in Lines(last, () => bad++)) { inLast++; bad = 0; if (l.Key > top) top = l.Key; } top = Math.Max(top, FirstOf(last) - 1) + bad + (cut > 0 ? cut / 20 + 1 : 0); } next = top + 1; }   /* what can't be read at the end had numbers too, and someone may have seen them: they are passed over */
        }
        internal void Forget() { lock (k) { held.Clear(); next = -1; } }
        long Mended;
        static bool Whole(string file) { try { using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { if (f.Length == 0) return true; f.Seek(-1, SeekOrigin.End); return f.ReadByte() == '\n'; } } catch (FileNotFoundException) { return true; } }
        public long Oldest { get { var f = Files(); return f.Count == 0 ? 0 : FirstOf(f[0]); } }
        public long Next { get { lock (k) { if (next < 0) Start(0); return next; } } }
        public long Written { get { lock (k) return (next < 0 ? 1 : held.Count > 0 ? held[0].Key : next) - 1; } }   /* the last number that's on the disk */
        public int Waiting { get { lock (k) return held.Count; } }
        // text: the line without its number, on one line. Written now, or kept in order until the disk can be written again
        public long Add(string text)
        {
            lock (k)
            {
                if (next < 0) Start(0); long id = next++; held.Add(new KeyValuePair<long, string>(id, Seal(id.ToString(C) + "," + text))); if (held.Count > MostHeld) { held.RemoveAt(0); Program.Log("history: the disk hasn't been writable for too long - the oldest waiting line is given up"); }
                try { Write(); Sys.Wrote(null); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Sys.Wrote(e); Program.Log("history can't be written, kept in memory for now: " + e.Message); } return id;
            }
        }
        void Write()
        {
            while (held.Count > 0)
            {
                bool isNew = last == null || inLast >= each || !File.Exists(last); if (isNew) { string d = dir(); if (!Directory.Exists(d)) { Directory.CreateDirectory(d); Sys.SyncDir(Path.GetDirectoryName(d)); } last = Path.Combine(d, name + "-" + held[0].Key.ToString("000000000000", C) + ".csv"); inLast = 0; } else if (!Whole(last)) Mend(last);   /* a card that couldn't be written at the start: its half line goes now, or the next one would hang on it */
                int n = Math.Min(held.Count, Math.Max(1, each - inLast)); var b = Encoding.UTF8.GetBytes(string.Concat(held.Take(n).Select(h => h.Value + "\n")));
                using (var f = new FileStream(last, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite, 0)) { long was = f.Seek(0, SeekOrigin.End); try { f.Write(b, 0, b.Length); f.Flush(flush); } catch (IOException) { try { f.SetLength(was); } catch (IOException) { } throw; } }   /* a full disk: no half line stays, and the whole line waits */
                if (isNew && flush) Sys.SyncDir(Path.GetDirectoryName(last)); inLast += n; held.RemoveRange(0, n);
            }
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
                        int i = n - 1; for (; i >= 0; i--) if (b[i] == (byte)'\n' && !(i > 0 && b[i - 1] == 0)) break; if (i >= 0) { end = from + i + 1; whole = true; } else end = from;
                    }
                    if (end == len) return 0; f.SetLength(end); f.Flush(true); Program.Log("history: " + Path.GetFileName(file) + " ended in the middle of a line (a power cut) - " + (len - end).ToString(C) + " bytes left out"); return len - end;
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("history: " + Path.GetFileName(file) + ": " + e.Message); return 0; }
        }
        static IEnumerable<KeyValuePair<long, string>> Lines(string f, Action bad = null)
        {
            FileStream s; try { s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { if (!(e is FileNotFoundException)) ReadErrors++; Program.Log("history read: " + e.Message); yield break; }
            using (s) using (var r = new StreamReader(s, Encoding.UTF8))
            {
                var sb = new StringBuilder(); var b = new char[8192]; while (true)
                {
                    int n; try { n = r.Read(b, 0, b.Length); } catch (IOException e) { ReadErrors++; Program.Log("history read: " + e.Message); yield break; } if (n <= 0) { if (sb.Length > 0 && bad != null) bad(); yield break; }
                    for (int i = 0; i < n; i++) { if (b[i] != '\n') { if (sb.Length < 2000) sb.Append(b[i]); continue; } string t = Open(sb.ToString()); sb.Clear(); int c = t == null ? -1 : t.IndexOf(','); long id; if (c > 0 && long.TryParse(t.Substring(0, c), NumberStyles.None, C, out id)) yield return new KeyValuePair<long, string>(id, t.Substring(c + 1)); else if (bad != null) bad(); }
                }
            }
        }
        // everything after a number, in order, one line at a time
        public IEnumerable<KeyValuePair<long, string>> Read(long after, bool waiting = true)
        {
            List<KeyValuePair<long, string>> wait; lock (k) wait = waiting ? held.ToList() : new List<KeyValuePair<long, string>>(); var f = Files(); int from = 0; for (int i = 0; i < f.Count; i++) if (FirstOf(f[i]) <= after + 1) from = i; long top = after;
            for (int i = from; i < f.Count; i++) foreach (var l in Lines(f[i])) if (l.Key > top) { top = l.Key; yield return l; }
            foreach (var h in wait) if (h.Key > top) { string t = Open(h.Value); yield return new KeyValuePair<long, string>(h.Key, t.Substring(t.IndexOf(',') + 1)); }
        }
        public IEnumerable<KeyValuePair<long, string>> Of(string file, Action bad = null) { return Lines(file, bad); }
        // what waits in memory because the disk can't be written just now
        public List<string> Held() { List<KeyValuePair<long, string>> w; lock (k) w = held.ToList(); return w.Select(h => Open(h.Value)).Where(t => t != null).Select(t => t.Substring(t.IndexOf(',') + 1)).ToList(); }
        public KeyValuePair<long, string>? First(string file) { foreach (var l in Lines(file)) return l; return null; }
        public static long Number(string file) { long n; return long.TryParse(Path.GetFileNameWithoutExtension(file).Split('-').Last(), NumberStyles.None, C, out n) ? n : 0; }
        // the oldest files go: past so many, or when gone says that everything in one is old. The two newest always stay
        public void Tidy(int most, Func<string, bool> gone)
        {
            var f = Files(); for (int i = 0; i + 2 < f.Count; i++) if (f.Count - i > most || gone(f[i + 1])) try { File.Delete(f[i]); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("tidy: " + e.Message); return; } else break;
        }
    }

    // the time: is it known, and what was it when a line was written
    static class Clocks
    {
        internal static Func<bool> Synced = Sys.ClockSynced; internal static Func<DateTime> Utc = () => DateTime.UtcNow; internal static Func<double> Up = Sys.BootSeconds; internal static Func<bool> Battery = Sys.HasBattery;
        public static volatile bool Known, Set; static double offset;   /* Set: by a time server. Known: that, or a clock battery's word, which a time server can still correct */ static bool first = true; static readonly DateTime Zero = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static DateTime At(double up, double off) { double s = up + off; return Zero.AddSeconds(s < -6e10 || s > 2e11 || double.IsNaN(s) ? 0 : s); }
        internal static double Seconds(DateTime utc) { return (utc - Zero).TotalSeconds; }
        internal static double Offset { get { return Seconds(Utc()) - Up(); } }
        // every second. Returns how far the clock jumped just now (zero: it didn't)
        public static TimeSpan Look()
        {
            double now = Offset; if (first) { first = false; offset = now; Set = Runs.TrustThisBoot == 2 || Synced(); Known = Set || Runs.TrustThisBoot == 1 || Battery(); if (!Known) Program.Log("clock: no time server has set it yet - what is written now gets its right time when one does"); return TimeSpan.Zero; }
            double by = now - offset; offset = now; bool jumped = Math.Abs(by) >= 2; if (jumped) Program.Log("clock: it moved by " + Math.Round(by).ToString(CultureInfo.InvariantCulture) + " s");
            if (jumped && Known && !Set) Runs.Corrected();   /* only a clock battery vouched for it: whoever set the clock now knows better */
            if (jumped && Set && !Synced()) { Set = Known = false; Program.Log("clock: it was changed by something else than a time server - it isn't trusted until one sets it"); }   /* lines written now get their time from what the time server said before */
            if (!Set && Synced()) { Set = Known = true; Runs.Save(true); Program.Log("clock: set by a time server"); } return jumped ? TimeSpan.FromSeconds(by) : TimeSpan.Zero;
        }
        internal static void ResetForTest() { first = true; Known = Set = false; }
    }

    // when this engine ran. One line a run in runs.txt, the running one in alive.txt every two minutes. A gap is "not watched", never
    // "nothing happened"; a run whose clock was never known is "some time between the one before and the one after"
    sealed class Run
    {
        public int N; public string Boot = ""; public double From, To, Off; public int Trust; public bool Clean; public bool Known { get { return Trust > 0; } } public long LastId;   /* Trust: 0 nobody knew the time, 1 a clock battery, 2 a time server */   /* From, To: seconds since the device started; Off: what makes a time of them */
        public DateTime Start { get { return Clocks.At(From, Off); } } public DateTime End { get { return Clocks.At(To, Off); } }
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        public string Line() { Func<double, string> f = v => v.ToString("0.0", C); return string.Join("\t", N.ToString(C), Boot, f(From), f(To), f(Off), Trust.ToString(C), Clean ? "stopped" : "running", LastId.ToString(C), "."); }
        public static Run Of(string s)
        {
            var c = s.TrimEnd('\r', '\n').Split('\t'); var r = new Run(); if (c.Length != 9 || c[8] != "." || !int.TryParse(c[0], NumberStyles.None, C, out r.N) || !double.TryParse(c[2], NumberStyles.Float, C, out r.From) || !double.TryParse(c[3], NumberStyles.Float, C, out r.To) || !double.TryParse(c[4], NumberStyles.Float, C, out r.Off) || !long.TryParse(c[7], NumberStyles.None, C, out r.LastId)) return null;
            r.Boot = c[1]; r.Trust = c[5] == "2" ? 2 : c[5] == "1" ? 1 : 0; r.Clean = c[6] == "stopped"; return r;
        }
    }
    static class Runs
    {
        static readonly object k = new object(); static readonly Dictionary<int, Run> all = new Dictionary<int, Run>(); static readonly Dictionary<string, double> known = new Dictionary<string, double>(StringComparer.Ordinal); static readonly Dictionary<string, int> trust = new Dictionary<string, int>(StringComparer.Ordinal); static Run me; static DateTime saved; internal static string BootForTest;
        static string F(string n) { return Path.Combine(Cfg.DataDir, n); }
        internal static string BootId { get { return BootForTest ?? Sys.BootId(); } }
        public static Run Me { get { return me; } }
        public static int TrustThisBoot { get { lock (k) { int t; return me != null && trust.TryGetValue(me.Boot, out t) ? t : 0; } } }
        static void Know(string boot, double off, int t) { int had; if (trust.TryGetValue(boot, out had) && had >= t) return; trust[boot] = t; known[boot] = off; }
        internal static void Corrected() { lock (k) { int t; if (me == null || !trust.TryGetValue(me.Boot, out t) || t != 1) return; known[me.Boot] = me.Off = Clocks.Offset; Save(true); } }
        // the run before this one (null: the first ever); this one begins
        public static Run Begin()
        {
            lock (k)
            {
                leaving = false; all.Clear(); known.Clear(); trust.Clear(); Run prev = null; int top = 0;
                try { if (File.Exists(F("runs.txt"))) foreach (var l in File.ReadLines(F("runs.txt"))) { var r = Run.Of(l); if (r != null) all[r.N] = r; } if (File.Exists(F("alive.txt"))) prev = Run.Of(File.ReadLines(F("alive.txt")).FirstOrDefault() ?? ""); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("runs: " + e.Message); }
                if (prev != null && !all.ContainsKey(prev.N))
                {
                    all[prev.N] = prev; try { if (all.Count > 6000) { foreach (var n in all.Keys.OrderBy(n => n).Take(all.Count - 5000).ToList()) all.Remove(n); Program.WriteWhole(F("runs.txt"), string.Join("\n", all.Values.OrderBy(r => r.N).Select(r => r.Line()))); } else { bool cut = File.Exists(F("runs.txt")) && Book.Mend(F("runs.txt")) > 0; using (var f = new FileStream(F("runs.txt"), FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { var b = Encoding.UTF8.GetBytes(prev.Line() + "\n"); f.Write(b, 0, b.Length); f.Flush(true); } Sys.SyncDir(Cfg.DataDir); } }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("runs: " + e.Message); }
                }
                foreach (var r in all.Values.OrderBy(r => r.N)) { top = Math.Max(top, r.N); if (r.Known) Know(r.Boot, r.Off, r.Trust); } if (prev == null && all.Count > 0) prev = all[top];
                me = new Run { N = top + 1, Boot = BootId, From = Clocks.Up(), To = Clocks.Up(), Off = Clocks.Offset }; saved = DateTime.MinValue; return prev;
            }
        }
        public static void Atleast(int run) { lock (k) if (me != null && me.N <= run) me.N = run + 1; }   /* the files were damaged: never a run's number twice */
        // every two minutes, and at once when an outage starts or ends or the clock is known
        static bool leaving;   /* told to stop: from then on this run ended in order, however the rest of the way out goes */
        public static void Save(bool now, bool stopping = false)
        {
            lock (k)
            {
                if (me == null || !now && !stopping && (Clock.Mono - saved).TotalSeconds < 120) return; saved = Clock.Mono; me.To = Clocks.Up(); me.LastId = Ledger.LastId; if (stopping) leaving = true; me.Clean = leaving; int t = Clocks.Set ? 2 : Clocks.Known ? 1 : 0; if (me.Trust < 2) { if (t > me.Trust) Know(me.Boot, Clocks.Offset, t); me.Off = known.ContainsKey(me.Boot) ? known[me.Boot] : Clocks.Offset; me.Trust = Math.Max(t, me.Trust); }   /* once a time server said it, it stays: later small changes are the clock being kept right */
                try { Program.WriteWhole(F("alive.txt"), me.Line()); Sys.Wrote(null); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Sys.Wrote(e); Program.Log("alive: " + e.Message); }
            }
        }
        // the right time of a line written before the clock was known; sure: false when nobody ever knew it
        public static DateTime TimeOf(int run, double up, DateTime written, out bool sure)
        {
            lock (k) { Run r = me != null && run == me.N ? me : all.TryGetValue(run, out r) ? r : null; if (r == null) { sure = false; return written; } double off; if (known.TryGetValue(r.Boot, out off)) { sure = true; return Clocks.At(up, off); } bool here = r == me || me != null && r.Boot == me.Boot; sure = here || Tight(r); return Clocks.At(up, here ? Clocks.Offset : r.Off); }
        }
        // was the clock right when this was written? This start's own time counts only once somebody set it
        public static bool Told(int run) { lock (k) { Run r = me != null && run == me.N ? me : all.TryGetValue(run, out r) ? r : null; return r != null && (known.ContainsKey(r.Boot) || known.Count > 0 && r != me && !(me != null && r.Boot == me.Boot) && Tight(r)); } }
        public static bool SameBoot(int a, int b) { if (a == b) return true; lock (k) { Func<int, string> of = n => { Run r; return me != null && n == me.N ? me.Boot : all.TryGetValue(n, out r) ? r.Boot : "?" + n; }; return of(a) == of(b); } }
        static bool Sure(Run r) { return known.ContainsKey(r.Boot); }
        static bool Tight(Run r) { if (known.Count == 0) return true;   /* no clock was ever known here: the times are what they are, and clock_known says so */ DateTime a, b; Between(r, out a, out b); if (a == DateTime.MinValue) return false; return r.Start >= a.AddMinutes(-1) && r.End <= b.AddMinutes(1) && (b - a) - (r.End - r.Start) < TimeSpan.FromMinutes(10); }   /* no room to be wrong in */
        // for a run whose clock nobody knew: after which time and before which it must have been
        public static void Between(Run r, out DateTime a, out DateTime b)
        {
            var p = all.Values.Where(x => x.N < r.N && Sure(x)).OrderByDescending(x => x.N).FirstOrDefault(); var n = all.Values.Where(x => x.N > r.N && Sure(x)).OrderBy(x => x.N).FirstOrDefault(); a = p != null ? True(p, p.To) : DateTime.MinValue; b = n != null ? True(n, n.From) : me != null && Clocks.Known ? True(me, me.From) : Clocks.Utc();
        }
        public static void Between(int run, out DateTime a, out DateTime b) { lock (k) { Run r; if (all.TryGetValue(run, out r)) Between(r, out a, out b); else { a = DateTime.MinValue; b = Clocks.Utc(); } } }
        static DateTime True(Run r, double up) { double off; return Clocks.At(up, known.TryGetValue(r.Boot, out off) ? off : r == me || me != null && r.Boot == me.Boot ? Clocks.Offset : r.Off); }
        // the parts of a stretch of time (UTC) that were watched, by runs whose time is known
        public static List<KeyValuePair<DateTime, DateTime>> Watched(DateTime a, DateTime b)
        {
            var o = new List<KeyValuePair<DateTime, DateTime>>(); lock (k)
            {
                var l = all.Values.Where(r => Sure(r) || Tight(r)).Select(r => new KeyValuePair<DateTime, DateTime>(True(r, r.From), True(r, r.To))).ToList(); if (me != null) l.Add(new KeyValuePair<DateTime, DateTime>(True(me, me.From), True(me, Clocks.Up())));
                foreach (var x in l.Select(x => new KeyValuePair<DateTime, DateTime>(x.Key < a ? a : x.Key, x.Value > b ? b : x.Value)).Where(x => x.Value > x.Key).OrderBy(x => x.Key)) if (o.Count > 0 && x.Key <= o[o.Count - 1].Value) { if (x.Value > o[o.Count - 1].Value) o[o.Count - 1] = new KeyValuePair<DateTime, DateTime>(o[o.Count - 1].Key, x.Value); } else o.Add(x);
            }
            return o;
        }
        internal static void ResetForTest() { lock (k) { me = null; all.Clear(); known.Clear(); trust.Clear(); saved = DateTime.MinValue; } }
    }

    // everything that happened, each with a number that only goes up
    static class Ledger
    {
        public sealed class E { public long Id, Inc; public int Run, Lv; public double Up; public DateTime Utc; public bool Sure, Told; public string Sev = "", Kind = "", Text = ""; public DateTime T { get { return Utc.ToLocalTime(); } } }   /* Sev: "M" major; Sure: its time can be used; Told: and somebody had set the clock */
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly object k = new object(); static readonly Book book = new Book("events", () => Dir, 5000, true);
        public static string Dir { get { return Path.Combine(Cfg.DataDir, "ledger"); } }
        static bool ready; static E lastInet; static bool majorSaid; static double downUp; static readonly Dictionary<string, List<double>> problems = new Dictionary<string, List<double>>(StringComparer.Ordinal); static long inc; static double incAt = double.NegativeInfinity;
        static string Clean(string s) { s = new string((s ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim(); return s.Length > 300 ? s.Substring(0, char.IsHighSurrogate(s[299]) ? 299 : 300) : s; }
        // run,up,written,clock known,level,sev,kind,incident,text
        internal static E Of(long id, string s)
        {
            var c = s.Split(new[] { ',' }, 9); var e = new E { Id = id }; DateTime w; if (c.Length < 9 || !int.TryParse(c[0], NumberStyles.None, C, out e.Run) || !double.TryParse(c[1], NumberStyles.Float, C, out e.Up) || !DateTime.TryParseExact(c[2], "yyyy-MM-ddTHH:mm:ssZ", C, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out w) || !int.TryParse(c[4], NumberStyles.Integer, C, out e.Lv) || !long.TryParse(c[7], NumberStyles.None, C, out e.Inc)) return null;
            e.Sev = c[5]; e.Kind = c[6]; e.Text = c[8]; if (c[3] == "1") { e.Utc = w; e.Sure = e.Told = true; } else { e.Utc = Runs.TimeOf(e.Run, e.Up, w, out e.Sure); e.Told = Runs.Told(e.Run); } return e;
        }
        // after Runs.Begin: what the last lines say is still going on
        public static void Open(long atLeast)
        {
            lock (k)
            {
                book.Start(atLeast); lastInet = null; majorSaid = false; problems.Clear(); inc = 0; incAt = double.NegativeInfinity; ready = true; int run = 0; var f = book.Files(); long from = f.Count > 3 ? Book.Number(f[f.Count - 3]) - 1 : 0;
                foreach (var l in book.Read(from)) { var e = Of(l.Key, l.Value); if (e == null) continue; run = Math.Max(run, e.Run); if (e.Kind == "inet") { lastInet = e; majorSaid = false; } else if (e.Kind == "major") majorSaid = true; if (Problem(e)) Count(e.Kind, Clocks.Seconds(e.Utc)); } Runs.Atleast(run);
            }
        }
        static bool Problem(E e) { return (e.Lv == 1 || e.Lv == 2) && e.Kind != "major" && e.Kind != "verdict" && e.Kind != "cause"; }
        static int Count(string kind, double at) { List<double> l; if (!problems.TryGetValue(kind, out l)) problems[kind] = l = new List<double>(); l.RemoveAll(x => at - x > 7 * 86400); l.Add(at); if (l.Count > 3) l.RemoveAt(0); return l.Count; }
        public static long LastId { get { return book.Next - 1; } }
        public static long Oldest { get { return book.Oldest; } }
        public static int Waiting { get { return book.Waiting; } }
        public static E Record(string kind, int lv, string text) { return Record(kind, lv, text, Clocks.Up(), null); }
        // up: when it happened, in seconds since the device started (now, or a little earlier); of: a run before this one, whose line it is
        public static E Record(string kind, int lv, string text, double up, Run of)
        {
            if (!Cfg.History) return null; lock (k)
            {
                if (!ready) Open(0); var r = of ?? Runs.Me ?? new Run(); double off = of != null ? of.Off : Clocks.Offset; bool sure = of != null ? of.Trust == 2 : Clocks.Set; var e = new E { Run = r.N, Up = up, Utc = Clocks.At(up, off), Sure = sure || of == null, Lv = lv, Kind = kind.Replace(',', ' '), Text = Clean(text), Id = book.Next };
                if (of == null && Problem(e) && Count(e.Kind, Clocks.Seconds(e.Utc)) >= 3 || kind == "major") e.Sev = "M";
                // problems within ten minutes of each other are one incident; what ends them joins it, a line that only informs doesn't
                if (of == null && (Problem(e) || lv == 0 || kind == "cause" || kind == "major") && kind != "power") { if (up - incAt <= 600 && inc != 0) e.Inc = inc; else if (Problem(e)) e.Inc = inc = e.Id; if (e.Inc != 0) incAt = up; }
                book.Add(e.Run.ToString(C) + "," + e.Up.ToString("0.0", C) + "," + e.Utc.ToString("yyyy-MM-ddTHH:mm:ssZ", C) + "," + (sure ? "1" : "0") + "," + lv.ToString(C) + "," + e.Sev + "," + e.Kind + "," + e.Inc.ToString(C) + "," + e.Text);
                if (kind == "inet") { lastInet = e; majorSaid = false; downUp = up; } else if (kind == "major") majorSaid = true; return e;
            }
        }
        // the outage that was going on when the last line was written; null = none
        internal static E Unended() { lock (k) { if (!ready) Open(0); return lastInet != null && lastInet.Lv == 2 ? lastInet : null; } }
        internal static void StillDown(E e) { lock (k) downUp = e.Up; }   /* the engine started again in the middle of it: its two minutes go on */
        // every second: an outage of two minutes is said on a line of its own, so whoever reads on from the last number gets it
        public static void Tick(bool down) { lock (k) if (down && lastInet != null && lastInet.Lv == 2 && !majorSaid && Clocks.Up() - downUp >= 120) Record("major", 2, "The internet has been out for over 2 minutes."); }

        // ---------- reading
        public static IEnumerable<E> After(long id, bool waiting = true) { foreach (var l in book.Read(id, waiting)) { var e = Of(l.Key, l.Value); if (e != null) yield return e; } }
        // only what's on the disk is handed out by number: a line that waits could be lost with the power, and its number given again
        public static List<E> Since(long after, string sev, int limit, out long newest) { newest = book.Written; return After(after, false).Where(e => sev == "major" ? e.Sev == "M" : sev != "minor" || e.Sev != "M").Take(limit).ToList(); }
        // what a full file ends with. It never changes again, so it is read once
        sealed class Tail { public int Inet = -1; public KeyValuePair<long, string> Last; } static readonly Dictionary<string, Tail> full = new Dictionary<string, Tail>(StringComparer.Ordinal);
        static Tail TailOf(string file) { Tail t; lock (full) if (full.TryGetValue(file, out t)) return t; int errs = Book.ReadErrors; t = new Tail(); foreach (var l in book.Of(file)) { t.Last = l; if (l.Value.IndexOf(",inet,", StringComparison.Ordinal) < 0) continue; var e = Of(l.Key, l.Value); if (e != null && e.Kind == "inet") t.Inet = e.Lv; } if (errs == Book.ReadErrors) lock (full) { if (full.Count > 1000) full.Clear(); full[file] = t; } return t; }
        // a number to read from so that nothing after this time is missed: also after a clock that was set back, and with the start of an outage that was going on then
        public static long Before(DateTime utc)
        {
            var f = book.Files(); int at = 0; for (int i = 0; i < f.Count; i++) { var l = book.First(f[i]); var e = l == null ? null : Of(l.Value.Key, l.Value.Value); if (e != null && e.Sure && e.Utc < utc) at = i; }
            while (at > 0) { var t = TailOf(f[at - 1]).Last; var e = t.Value == null ? null : Of(t.Key, t.Value); if (e != null && e.Sure && e.Utc < utc) break; at--; }
            for (int i = at - 1; i >= 0 && i >= at - 20; i--) { int lv = TailOf(f[i]).Inet; if (lv < 0) continue; if (lv == 2) at = i; break; } return f.Count == 0 || at == 0 ? 0 : Book.Number(f[at]) - 1;
        }
        // 13 months, and never more than 300 files of 5,000 lines. By age only while a time server's word is there: a clock battery can be years off
        public static void Tidy() { var cut = Clocks.Utc().AddMonths(-13); book.Tidy(300, next => { if (!Clocks.Set) return false; var l = book.First(next); var e = l == null ? null : Of(l.Value.Key, l.Value.Value); return e != null && e.Sure && e.Utc < cut; }); }
        internal static void ResetForTest() { lock (k) { ready = false; book.Forget(); full.Clear(); } }
    }

    // one line a minute: worst level, processor, memory, traffic, router and internet times, loss, network, why. For looking back at a slow evening
    static class History
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture; static readonly Book book = new Book("minutes", () => Path.Combine(Cfg.DataDir, "history"), 10080, false);
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.#", C); }
        public static void Minute(double up, double[] v, string net, string link, string why) { if (Cfg.History) book.Add((Runs.Me == null ? 0 : Runs.Me.N).ToString(C) + "," + up.ToString("0", C) + "," + Clocks.Utc().ToString("yyyy-MM-ddTHH:mm:ssZ", C) + "," + (Clocks.Set ? "1" : "0") + "," + string.Join(",", v.Select(N)) + "," + net.Replace(',', ' ') + "," + link + "," + why); }
        internal sealed class M { public DateTime Utc; public bool Sure; public double[] V; public string Net = "", Link = ""; }   /* V: level, cpu, memory, download, router, internet, wifi, upload, slowest router, slowest internet, loss, MB down, MB up */
        internal static M Of(string s)
        {
            var c = s.Split(','); int run; double up; DateTime w; if (c.Length < 20 || !int.TryParse(c[0], NumberStyles.None, C, out run) || !double.TryParse(c[1], NumberStyles.Float, C, out up) || !DateTime.TryParseExact(c[2], "yyyy-MM-ddTHH:mm:ssZ", C, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out w)) return null;
            var m = new M { V = new double[13], Net = c[17], Link = c[18] }; for (int i = 0; i < 13; i++) { double v; m.V[i] = double.TryParse(c[4 + i], NumberStyles.Float, C, out v) ? v : double.NaN; } if (c[3] == "1") { m.Utc = w; m.Sure = true; } else m.Utc = Runs.TimeOf(run, up, w, out m.Sure); return m;
        }
        // the minutes between two moments. Only the files that can hold them are read: each begins where the one before ends
        public static List<M> Between(DateTime a, DateTime b, out DateTime first, out int unsure, out int broken)
        {
            // a file whose first line has no certain time is never passed over; a minute without one belongs to no day
            first = DateTime.MinValue; int no = 0, bad = 0; var f = book.Files(); var begins = f.Select(x => { var l = book.First(x); var m = l == null ? null : Of(l.Value.Value); return m == null || !m.Sure ? DateTime.MinValue : m.Utc; }).ToList(); if (begins.Any(x => x != DateTime.MinValue)) first = begins.First(x => x != DateTime.MinValue);
            var r = new List<M>(); for (int i = 0; i < f.Count; i++) { if (i + 1 < f.Count && begins[i + 1] != DateTime.MinValue && begins[i + 1] < a.AddHours(-1) || begins[i] > b.AddHours(1)) continue; foreach (var l in book.Of(f[i], () => bad++)) { var m = Of(l.Value); if (m == null || m.Utc < a || m.Utc >= b) continue; if (m.Sure) r.Add(m); else no++; } } unsure = no; broken = bad; return r.OrderBy(m => m.Utc).ToList();
        }
        // a file is a week of minutes
        public static void Tidy()
        {
            Ledger.Tidy(); book.Tidy(Cfg.HistoryDays / 7 + 2, f => false);
            try { foreach (var dir in new[] { Cfg.DataDir }) if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.tmp")) if (Math.Abs((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalHours) > 24) File.Delete(f); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Program.Log("tidy: " + e.Message); }
        }
        public static void Event(int lv, string kind, string text) { }   /* the timeline's own copy on Windows; here the ledger has it */
    }
}
