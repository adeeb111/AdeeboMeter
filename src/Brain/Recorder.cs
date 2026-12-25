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
    // The incident flight recorder (1.1.9, Adeeb 20 Dec: "we should keep records, no harm in it. But ... the file size is not very
    // big and an agent can check or call that file"). The sampler already reads everything once a second and threw those seconds
    // away after the minute line; the last 10 minutes of them are kept in memory (600 small rows, ~40 KB). When an incident opens
    // (Ledger), the 5 minutes before it are kept, then every second of its first 5 minutes, one a minute in the middle of a long
    // one, and every second of its last 5 minutes - until 5 minutes after its last event. Numbers only (no sites, no packets),
    // calls included. One compressed CSV per incident in ledger\rec (about 10 KB, 32 KB at most); 20 MB for all of them, the
    // oldest incident's seconds going first (its line in the log stays).
    static class Recorder
    {
        public sealed class Row { public DateTime T; public float Gw = float.NaN, Net = float.NaN, Sig = float.NaN, Link = float.NaN, Down = float.NaN, Up = float.NaN, Cpu = float.NaN, Mem = float.NaN, DiskMs = float.NaN, Driver = float.NaN, Limit = float.NaN, GpuMem = float.NaN, GpuBusy = float.NaN; public bool Lost; }   /* 21 Dec: the PC's side (PcRecord's 5-second reading) */
        public const string Header = "time,router_ms,internet_ms,internet_lost,wifi_signal_pct,link_mbps,down_mbps,up_mbps,cpu_pct,memory_pct,disk_ms,driver_pct,cpu_limit_pct,gpu_memory_pct,gpu_busy_pct";
        public const int CapBytes = 32 * 1024; public const long AllBytes = 20L << 20;
        static readonly Row[] ring = new Row[600]; static int at, count;
        static readonly object k = new object();
        sealed class Rec { public long Inc; public List<Row> Pre = new List<Row>(), Head = new List<Row>(), Mid = new List<Row>(); public Queue<Row> Tail = new Queue<Row>(); }
        static Rec cur; static DateTime lastNetAt = DateTime.MinValue;
        static string RecDir { get { return Path.Combine(Ledger.Dir, "rec"); } }
        static float F(double v) { return double.IsNaN(v) ? float.NaN : (float)v; }

        // once a second from the sampler: what the minute line averages, kept for 10 minutes
        public static void Second(double gw, double net, DateTime netAt, int sig, int rate, double down, double up, double cpu, double mem)
        {
            bool newProbe = netAt != lastNetAt; lastNetAt = netAt;
            var r = new Row { T = DateTime.Now, Gw = F(gw), Net = newProbe ? F(net) : float.NaN, Lost = newProbe && double.IsNaN(net), Sig = sig >= 0 ? sig : float.NaN, Link = rate > 0 ? rate : float.NaN, Down = F(down), Up = F(up), Cpu = F(cpu), Mem = F(mem) };
            var p = PcRecord.Newest(); if (p != null && (DateTime.Now - p.T).TotalSeconds <= 12) { r.DiskMs = F(p.DiskMs); r.Driver = F(p.Dpc); r.Limit = F(double.IsNaN(p.Limit) || p.Limit <= 0 ? double.NaN : 100 - p.Limit);   /* cpu_limit_pct = % held back (the counter is the speed allowed) */ r.GpuMem = F(p.GpuMem); r.GpuBusy = F(p.GpuBusy); }
            lock (k)
            {
                ring[at] = r; at = (at + 1) % ring.Length; if (count < ring.Length) count++;
                if (cur != null) Add(cur, r);
            }
        }
        static void Add(Rec c, Row r)
        {
            if (c.Head.Count < 300) { c.Head.Add(r); return; }
            c.Tail.Enqueue(r);
            if (c.Tail.Count > 300) { var o = c.Tail.Dequeue(); if (c.Mid.Count == 0 || (o.T - c.Mid[c.Mid.Count - 1].T).TotalSeconds >= 60) c.Mid.Add(o); }
            if (c.Mid.Count > 1440) c.Mid = c.Mid.Where((x, i) => i % 2 == 0).ToList();   /* a day-long outage: one row in two minutes */
        }
        internal static List<Row> Last(int seconds)
        {
            lock (k) { var l = new List<Row>(); for (int i = Math.Max(0, count - seconds); i < count; i++) l.Add(ring[(at - count + i + ring.Length * 2) % ring.Length]); return l; }
        }
        public static void Start(long inc)
        {
            Rec done = null;
            lock (k) { if (cur != null && cur.Inc != inc) done = cur; cur = new Rec { Inc = inc }; }
            if (done != null) Write(done);
            var pre = Last(300); lock (k) if (cur != null && cur.Inc == inc) cur.Pre = pre;
        }
        public static void Touch(long inc, DateTime t) { }   /* the recording runs until 5 minutes after the incident's last event - Ledger.Tick says when */
        public static void Finish(long inc)
        {
            Rec done = null; lock (k) { if (cur != null && cur.Inc == inc) { done = cur; cur = null; } }
            if (done != null) Write(done);
        }
        public static string FileOf(long inc) { var f = Path.Combine(RecDir, inc.ToString(CultureInfo.InvariantCulture) + ".csv.gz"); return File.Exists(f) ? Path.GetFileName(f) : ""; }
        public static string PathOf(long inc) { return Path.Combine(RecDir, inc.ToString(CultureInfo.InvariantCulture) + ".csv.gz"); }

        static string N(float v, string fmt) { return float.IsNaN(v) ? "" : v.ToString(fmt, CultureInfo.InvariantCulture); }
        internal static string Line(Row r)
        {
            return r.T.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "," + N(r.Gw, "0.#") + "," + N(r.Net, "0.#") + "," + (r.Lost ? "1" : "") + "," + N(r.Sig, "0") + "," + N(r.Link, "0")
                + "," + N(r.Down, "0.##") + "," + N(r.Up, "0.##") + "," + N(r.Cpu, "0") + "," + N(r.Mem, "0")
                + "," + N(r.DiskMs, "0") + "," + N(r.Driver, "0.#") + "," + N(r.Limit, "0") + "," + N(r.GpuMem, "0") + "," + N(r.GpuBusy, "0");
        }
        // the rows as they go in the file: before, the first 5 minutes, the middle (thinned), the last 5 minutes; under the cap
        internal static byte[] Pack(List<Row> pre, List<Row> head, List<Row> mid, List<Row> tail)
        {
            var m = new List<Row>(mid);
            while (true)
            {
                var sb = new StringBuilder(Header + "\n");
                foreach (var r in pre.Concat(head).Concat(m).Concat(tail)) sb.Append(Line(r)).Append('\n');
                byte[] gz; using (var ms = new MemoryStream()) { using (var z = new GZipStream(ms, CompressionLevel.Optimal)) { var b = Encoding.UTF8.GetBytes(sb.ToString()); z.Write(b, 0, b.Length); } gz = ms.ToArray(); }
                if (gz.Length <= CapBytes) return gz;
                if (m.Count > 0) { m = m.Where((x, i) => i % 2 == 0).ToList(); if (m.Count < 2) m.Clear(); continue; }   /* the middle thins first */
                if (pre.Count + head.Count + tail.Count < 10) return gz;
                pre = pre.Where((x, i) => i % 2 == 0).ToList(); head = head.Where((x, i) => i % 2 == 0).ToList(); tail = tail.Where((x, i) => i % 2 == 0).ToList();
            }
        }
        static void Write(Rec c)
        {
            if (!Cfg.History) return;
            try
            {
                var gz = Pack(c.Pre, c.Head, c.Mid, c.Tail.ToList());
                Directory.CreateDirectory(RecDir); string f = PathOf(c.Inc), tmp = f + ".tmp";
                File.WriteAllBytes(tmp, gz); if (File.Exists(f)) File.Delete(f); File.Move(tmp, f);
                Cap();
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("recorder: " + e.Message); }
        }
        // 21 Dec (Tomas 7): incidents that got new numbers take their seconds along. Two PCs had one name for two recordings, and one
        // file is left: it belongs to the incident its first row stands beside
        internal static void Renumber(List<Tuple<long, long, DateTime>> incs)
        {
            lock (k) if (cur != null) { var c = incs.Where(i => i.Item1 == cur.Inc).OrderBy(i => i.Item3).LastOrDefault(); if (c != null) cur.Inc = c.Item2; }
            var moves = new List<Tuple<string, string>>();
            foreach (var g in incs.GroupBy(i => i.Item1))
            {
                if (!File.Exists(PathOf(g.Key)) || g.All(i => i.Item1 == i.Item2)) continue;
                int n; var rows = Read(g.Key, 0, 1, out n); DateTime t; if (rows == null || rows.Count < 2 || !DateTime.TryParseExact(rows[1].Split(',')[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) continue;
                var own = g.OrderBy(i => Math.Abs((i.Item3 - t).TotalSeconds)).First(); if (own.Item1 != own.Item2) moves.Add(Tuple.Create(PathOf(own.Item1), PathOf(own.Item2)));
            }
            foreach (var m in moves) File.Move(m.Item1, m.Item1 + ".moving");   /* aside first: a new name can be another one's old name */
            foreach (var m in moves) Place(m.Item1 + ".moving", m.Item2);
        }
        // 22 Dec (Adeeb's own upgrade): the new name was taken by an older recording that belongs to no incident, so the move stopped
        // halfway and the incident showed the wrong ten minutes. Every new number is one incident's own, so what stands there steps
        // aside ("224-other.csv.gz": kept and removed with the rest, nothing is overwritten)
        static void Place(string from, string to) { if (File.Exists(to)) Aside(to, to); File.Move(from, to); }
        static void Aside(string file, string name)
        {
            string b = name.Substring(0, name.Length - ".csv.gz".Length); int n = 1; string t = b + "-other.csv.gz"; while (File.Exists(t)) t = b + "-other" + (++n).ToString(CultureInfo.InvariantCulture) + ".csv.gz"; File.Move(file, t);
        }
        static bool Span(string file, out DateTime a, out DateTime b)
        {
            a = b = DateTime.MinValue; string first = null, last = null, l; Func<string, DateTime> at = s => { DateTime d; return s != null && DateTime.TryParseExact(s.Split(',')[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue; };
            using (var s = File.OpenRead(file)) using (var z = new GZipStream(s, CompressionMode.Decompress)) using (var r = new StreamReader(z)) { r.ReadLine(); while ((l = r.ReadLine()) != null) if (l != "") { if (first == null) first = l; last = l; } }
            a = at(first); b = at(last); return a != DateTime.MinValue && b != DateTime.MinValue;
        }
        // recordings a renumbering left halfway (that upgrade, or a PC switched off in the middle): each goes to the incident that began
        // while it was recorded, or stays beside the others when that one is gone. How many were put right
        internal static int Mend(List<KeyValuePair<long, DateTime>> incs)
        {
            if (!Directory.Exists(RecDir)) return 0; int done = 0;
            foreach (var f in Directory.GetFiles(RecDir, "*.csv.gz.moving"))
                try
                {
                    string plain = f.Substring(0, f.Length - ".moving".Length); DateTime a, b, a2, b2;
                    var mine = Span(f, out a, out b) ? incs.Where(i => i.Value >= a.AddSeconds(-5) && i.Value <= b.AddSeconds(5)).OrderBy(i => i.Value).ToList() : new List<KeyValuePair<long, DateTime>>();
                    var free = mine.Where(i => !File.Exists(PathOf(i.Key)) || !Span(PathOf(i.Key), out a2, out b2) || i.Value < a2.AddSeconds(-5) || i.Value > b2.AddSeconds(5)).ToList();
                    if (free.Count > 0) Place(f, PathOf(free[0].Key)); else Aside(f, plain); done++;
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("recording left halfway: " + e.Message); }
            return done;
        }
        public static void Cap() { Cap(12); }
        public static void Cap(int months)   /* 21 Dec: kept as long as Settings > History & data keeps records */
        {
            if (!ClockGuard.Good) return;
            try
            {
                if (!Directory.Exists(RecDir)) return;
                var files = new DirectoryInfo(RecDir).GetFiles("*.csv.gz").OrderBy(f => f.LastWriteTimeUtc).ToList(); long all = files.Sum(f => f.Length);
                var yearAgo = DateTime.UtcNow.AddMonths(-Math.Max(1, months));
                foreach (var f in files) { if (all <= AllBytes && f.LastWriteTimeUtc > yearAgo) continue; all -= f.Length; f.Delete(); }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("recorder cap: " + e.Message); }
        }
        public static int Clear() { lock (k) cur = null; return History.DeleteAll(RecDir); }   /* QA 21 Dec (BUG-12): every file tried; how many are left */
        // an incident's seconds, a page at a time (the header first); null when there is no file
        public static List<string> Read(long inc, int page, int per, out int total)
        {
            total = 0; var f = PathOf(inc); if (!File.Exists(f)) return null;
            var all = new List<string>();
            using (var s = File.OpenRead(f)) using (var z = new GZipStream(s, CompressionMode.Decompress)) using (var r = new StreamReader(z)) { string l; r.ReadLine(); while ((l = r.ReadLine()) != null && all.Count < 5000) all.Add(l); }
            total = all.Count;
            var res = new List<string> { Header }; res.AddRange(all.Skip(Math.Max(0, page) * per).Take(per)); return res;
        }
    }
}
