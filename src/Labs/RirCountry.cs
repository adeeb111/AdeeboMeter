// "My internet" map, L5 (1.1.8): which country an address is in, from the five internet registries' public
// "delegated" lists - downloaded only when you switch it on (Settings: worldcc, off by default), at most once a month,
// kept in the data folder. Looking an address up never sends it anywhere: the lists are read on this PC.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace AdeeboMeter
{
    static class RirCountry
    {
        static readonly string[] Urls = {
            "https://ftp.arin.net/pub/stats/arin/delegated-arin-extended-latest",
            "https://ftp.ripe.net/pub/stats/ripencc/delegated-ripencc-latest",
            "https://ftp.apnic.net/stats/apnic/delegated-apnic-latest",
            "https://ftp.lacnic.net/pub/stats/lacnic/delegated-lacnic-latest",
            "https://ftp.afrinic.net/pub/stats/afrinic/delegated-afrinic-latest" };
        public const int MaxAgeDays = 31;
        static uint[] starts, ends; static string[] ccs; static readonly object k = new object();
        static ulong[] starts6, ends6; static string[] ccs6;   /* My Internet (5 Dec): IPv6 ranges by their first 64 bits - a provider never splits a /64 */
        static int busyN;   /* 19 Dec (H7-7): taken with one atomic step - two callers never both download */
        public static string File { get { return Path.Combine(Program.DataDir, "lists", "countries.txt"); } }
        public static bool Busy { get { return System.Threading.Volatile.Read(ref busyN) == 1; } }

        // one line of a registry's list: registry|cc|ipv4|start|count|date|status
        public static bool ParseLine(string line, out uint start, out uint count, out string cc)
        {
            start = 0; count = 0; cc = "";
            var f = line.Split('|'); if (f.Length < 7 || f[2] != "ipv4" || f[1].Length != 2 || f[1] == "ZZ" || !Given(f[6])) return false;
            IPAddress a; if (!IPAddress.TryParse(f[3], out a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
            if (!uint.TryParse(f[4], NumberStyles.None, CultureInfo.InvariantCulture, out count) || count == 0) return false;
            start = ToU(a); cc = f[1].ToUpperInvariant(); return true;
        }
        // an IPv6 line: registry|cc|ipv6|start|prefix length|date|status - kept by the address's first 64 bits
        public static bool ParseLine6(string line, out ulong start, out ulong end, out string cc)
        {
            start = 0; end = 0; cc = "";
            var f = line.Split('|'); if (f.Length < 7 || f[2] != "ipv6" || f[1].Length != 2 || f[1] == "ZZ" || !Given(f[6])) return false;
            IPAddress a; int len; if (!IPAddress.TryParse(f[3], out a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6) return false;
            if (!int.TryParse(f[4], NumberStyles.None, CultureInfo.InvariantCulture, out len) || len < 1 || len > 128) return false;
            start = Top64(a); ulong span = len >= 64 ? 0 : (ulong.MaxValue >> len);
            start &= ~span; end = start | span; cc = f[1].ToUpperInvariant(); return true;
        }
        static bool Given(string status) { string st = (status ?? "").Trim().ToLowerInvariant(); return st == "allocated" || st == "assigned"; }   /* hunt 19 H7-6: reserved and available space belongs to no country */
        public static ulong Top64(IPAddress a) { var b = a.GetAddressBytes(); ulong v = 0; for (int i = 0; i < 8; i++) v = (v << 8) | b[i]; return v; }
        public static uint ToU(IPAddress a) { var b = a.GetAddressBytes(); return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3]; }

        // fresh: under a month old, and from the version that has IPv6 (a 1.1.8-beta file without it is fetched again)
        // review 5 Dec: asked from paints too - the answer is kept 10 s (it opened the file each time), and any I/O trouble is "not fresh"
        static bool freshV; static DateTime freshAt = DateTime.MinValue;
        public static bool Fresh()
        {
            if ((DateTime.UtcNow - freshAt).TotalSeconds < 10) return freshV;
            bool v; try { v = System.IO.File.Exists(File) && Clock.Age(System.IO.File.GetLastWriteTime(File)).TotalDays < MaxAgeDays && HasV6(); } catch (Exception e) { if (e is OutOfMemoryException) throw; v = false; }
            freshV = v; freshAt = DateTime.UtcNow; return v;
        }
        public static volatile string LastError = "";   /* the last download's trouble ("" = none) - pages say "couldn't get them" instead of waiting forever */
        // users: each reader holds the lists while it reads; the memory goes back only when the last one lets go (review 5 Dec)
        static int users;
        public static void Use() { lock (k) users++; }

        // the download, on a worker thread - only asked for by the map, never on a timer
        public static void Refresh() { Refresh(false); }
        // asked: a button you pressed ("Try again", "Yes, show countries") - it never waits for the back-off
        public static void Refresh(bool asked)
        {
            if (!Cfg.WorldCc || Policy.NoOnline) return;
            if (!asked && LastError != "" && Program.LastTried("rir").AddHours(6) > DateTime.UtcNow) return;   /* 19 Dec (T40-3): after a failed download, at most one more try in 6 hours - never 15 MB on every check */
            if (System.Threading.Interlocked.CompareExchange(ref busyN, 1, 0) != 0) return;
            Program.MarkTried("rir");
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    var rows = new List<Tuple<uint, uint, string>>(); var rows6 = new List<Tuple<ulong, ulong, string>>();
                    // hunt 19 H10-7: each registry on its own - one down doesn't throw away the other four; a list cut at the size limit
                    // counts as missing, never as complete
                    var missing = new List<string>();
                    foreach (var url in Urls)
                    {
                      try
                      {
                        var rows0 = new List<Tuple<uint, uint, string>>(); var rows60 = new List<Tuple<ulong, ulong, string>>(); bool cut = false;
                        using (var resp = HttpSmall.SameSite(new Uri(url), x => { var q = (HttpWebRequest)WebRequest.Create(x); q.Timeout = 60000; q.ReadWriteTimeout = 60000; q.UserAgent = "AdeeboMeter/" + Program.Version; q.Proxy = HttpSmall.Proxy(); return q; }))
                        using (var r = new StreamReader(resp.GetResponseStream(), Encoding.ASCII))
                        {
                            string line; long read = 0; var rw = System.Diagnostics.Stopwatch.StartNew();
                            while ((line = r.ReadLine()) != null) { read += line.Length; if (read > 40000000) { cut = true; break; } if (rw.Elapsed.TotalMinutes > 10) throw new InvalidDataException("the list took more than 10 minutes"); uint s, c; string cc; ulong s6, e6; if (ParseLine(line, out s, out c, out cc)) rows0.Add(Tuple.Create(s, c, cc)); else if (ParseLine6(line, out s6, out e6, out cc)) rows60.Add(Tuple.Create(s6, e6, cc)); }   /* 40 MB at most per list */
                        }
                        if (cut) throw new InvalidDataException("the list was longer than 40 MB");
                        rows.AddRange(rows0); rows6.AddRange(rows60);
                      }
                      catch (Exception ue) { if (ue is OutOfMemoryException) throw; missing.Add(new Uri(url).Host); Program.Log("country lists: " + new Uri(url).Host + ": " + Draw.Trunc(ue.Message, 80)); }
                    }
                    if (missing.Count > 0 && Fresh()) { LastError = "couldn't reach " + string.Join(", ", missing) + " - kept the lists you have"; return; }
                    if (rows.Count < 1000) { Program.Log("country lists: too few rows (" + rows.Count + ") - kept the old file"); LastError = "too few rows"; return; }
                    Directory.CreateDirectory(Path.GetDirectoryName(File));
                    var sb = new StringBuilder("# v2 from the five registries' delegated lists, " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ": start count cc; IPv6 lines: 6 start end cc (first 64 bits)\n");
                    foreach (var x in Merge(rows)) sb.Append(x.Item1).Append(' ').Append(x.Item2).Append(' ').Append(x.Item3).Append('\n');
                    foreach (var x in Merge6(rows6)) sb.Append("6 ").Append(x.Item1).Append(' ').Append(x.Item2).Append(' ').Append(x.Item3).Append('\n');
                    string tmp = Program.TmpFor(File); System.IO.File.WriteAllText(tmp, sb.ToString()); if (System.IO.File.Exists(File)) System.IO.File.Replace(tmp, File, null); else System.IO.File.Move(tmp, File);   /* hunt 19 H7-5: no moment with no file */
                    if (missing.Count > 0) try { System.IO.File.SetLastWriteTime(File, DateTime.Now.AddDays(-(MaxAgeDays - 1))); } catch (Exception te) { if (te is OutOfMemoryException) throw; }   /* part of the lists: fetched again tomorrow */
                    lock (k) starts = null; freshAt = DateTime.MinValue; LastError = missing.Count > 0 ? "couldn't reach " + string.Join(", ", missing) : "";
                    Program.Log("country lists: " + rows.Count + " IPv4 and " + rows6.Count + " IPv6 ranges");
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("country lists: " + Draw.Trunc(e.Message, 80)); LastError = Draw.Trunc(e.Message, 80); }
                finally { System.Threading.Volatile.Write(ref busyN, 0); }
            }, System.Threading.Tasks.TaskCreationOptions.LongRunning);
        }
        // neighbouring ranges of one country become one (fewer lines, same answers)
        public static List<Tuple<uint, uint, string>> Merge(List<Tuple<uint, uint, string>> rows)
        {
            var o = new List<Tuple<uint, uint, string>>();
            foreach (var x in rows.OrderBy(r => r.Item1))
            {
                if (o.Count > 0) { var p = o[o.Count - 1]; if (p.Item3 == x.Item3 && (ulong)p.Item1 + p.Item2 == x.Item1) { o[o.Count - 1] = Tuple.Create(p.Item1, p.Item2 + x.Item2, p.Item3); continue; } }
                o.Add(x);
            }
            return o;
        }
        public static List<Tuple<ulong, ulong, string>> Merge6(List<Tuple<ulong, ulong, string>> rows)
        {
            var o = new List<Tuple<ulong, ulong, string>>();
            foreach (var x in rows.OrderBy(r => r.Item1))
            {
                if (o.Count > 0) { var p = o[o.Count - 1]; if (p.Item3 == x.Item3 && p.Item2 != ulong.MaxValue && p.Item2 + 1 == x.Item1) { o[o.Count - 1] = Tuple.Create(p.Item1, x.Item2, p.Item3); continue; } if (x.Item1 <= p.Item2) { if (x.Item2 > p.Item2 && p.Item2 != ulong.MaxValue) o.Add(Tuple.Create(p.Item2 + 1, x.Item2, x.Item3)); continue; } }   /* hunt 19 H7-6: an overlapping line keeps the part past the one before it */
                o.Add(x);
            }
            return o;
        }
        static bool HasV6()
        {
            using (var r = new StreamReader(File)) { var first = r.ReadLine(); return first != null && first.StartsWith("# v2", StringComparison.Ordinal); }
        }
        static bool Load()
        {
            lock (k)
            {
                if (starts != null) return true;
                if (!System.IO.File.Exists(File)) return false;
                var s = new List<uint>(); var e = new List<uint>(); var c = new List<string>(); var s6 = new List<ulong>(); var e6 = new List<ulong>(); var c6 = new List<string>();
                int lines = 0;
                try
                {
                foreach (var line in System.IO.File.ReadLines(File))
                {
                    if (++lines > 3000000) break;   /* hunt 19 H7-5: a planted giant file is cut, not read whole */
                    if (line.StartsWith("#", StringComparison.Ordinal)) continue; var f = line.Split(' '); uint a, n; ulong a6, z6;
                    if (f.Length == 3 && f[2].Length == 2 && uint.TryParse(f[0], out a) && uint.TryParse(f[1], out n) && n > 0) { s.Add(a); e.Add((uint)Math.Min(uint.MaxValue, (ulong)a + n - 1)); c.Add(f[2]); }
                    else if (f.Length == 4 && f[0] == "6" && f[3].Length == 2 && ulong.TryParse(f[1], out a6) && ulong.TryParse(f[2], out z6) && z6 >= a6) { s6.Add(a6); e6.Add(z6); c6.Add(f[3]); }
                }
                }
                catch (Exception x) { if (x is OutOfMemoryException) throw; Program.Log("country lists: " + x.Message); return false; }   /* hunt 19 H7-5: a file being replaced or locked is "no lists", never a crash */
                starts = s.ToArray(); ends = e.ToArray(); ccs = c.ToArray(); starts6 = s6.ToArray(); ends6 = e6.ToArray(); ccs6 = c6.ToArray(); return true;
            }
        }
        public static void Release() { lock (k) { if (users > 0) users--; if (users > 0) return; starts = null; ends = null; ccs = null; starts6 = null; ends6 = null; ccs6 = null; } }   /* the map is built: give the memory back */
        public static string Country(string ip)
        {
            IPAddress a; if (!IPAddress.TryParse(ip ?? "", out a) || !Load()) return "";
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
            if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
            {
                ulong v6 = Top64(a); ulong[] s6, e6; string[] c6; lock (k) { s6 = starts6; e6 = ends6; c6 = ccs6; }
                if (s6 == null || s6.Length == 0) return "";
                int j = Array.BinarySearch(s6, v6); if (j < 0) j = ~j - 1;
                for (int b = j; b >= 0 && b > j - 4; b--) if (v6 <= e6[b]) return c6[b];   /* hunt 19 H7-6: a larger range just before can hold it */
                return "";
            }
            if (a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return "";
            uint v = ToU(a); uint[] s, e; string[] c; lock (k) { s = starts; e = ends; c = ccs; }
            if (s == null) return "";
            int i = Array.BinarySearch(s, v); if (i < 0) i = ~i - 1;
            for (int b = i; b >= 0 && b > i - 4; b--) if (v <= e[b]) return c[b];
            return "";
        }
        // for the self-test
        public static void TestUse(uint[] s, uint[] e, string[] c) { lock (k) { starts = s; ends = e; ccs = c; starts6 = new ulong[0]; ends6 = new ulong[0]; ccs6 = new string[0]; } }
        public static void TestUse6(ulong[] s, ulong[] e, string[] c) { lock (k) { if (starts == null) { starts = new uint[0]; ends = new uint[0]; ccs = new string[0]; } starts6 = s; ends6 = e; ccs6 = c; } }
    }
}
