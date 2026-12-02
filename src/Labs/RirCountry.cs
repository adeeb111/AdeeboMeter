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
        static volatile bool busy;
        public static string File { get { return Path.Combine(Program.DataDir, "lists", "countries.txt"); } }
        public static bool Busy { get { return busy; } }

        // one line of a registry's list: registry|cc|ipv4|start|count|date|status
        public static bool ParseLine(string line, out uint start, out uint count, out string cc)
        {
            start = 0; count = 0; cc = "";
            var f = line.Split('|'); if (f.Length < 7 || f[2] != "ipv4" || f[1].Length != 2 || f[1] == "ZZ") return false;
            IPAddress a; if (!IPAddress.TryParse(f[3], out a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
            if (!uint.TryParse(f[4], NumberStyles.None, CultureInfo.InvariantCulture, out count) || count == 0) return false;
            start = ToU(a); cc = f[1].ToUpperInvariant(); return true;
        }
        public static uint ToU(IPAddress a) { var b = a.GetAddressBytes(); return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3]; }

        public static bool Fresh() { try { return System.IO.File.Exists(File) && (DateTime.Now - System.IO.File.GetLastWriteTime(File)).TotalDays < MaxAgeDays; } catch (IOException) { return false; } }

        // the download, on a worker thread - only asked for by the map, never on a timer
        public static void Refresh()
        {
            if (busy || !Cfg.WorldCc || Policy.NoOnline) return; busy = true;
            System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    var rows = new List<Tuple<uint, uint, string>>();
                    foreach (var url in Urls)
                    {
                        using (var resp = HttpSmall.SameSite(new Uri(url), x => { var q = (HttpWebRequest)WebRequest.Create(x); q.Timeout = 60000; q.ReadWriteTimeout = 60000; q.UserAgent = "AdeeboMeter/" + Program.Version; q.Proxy = HttpSmall.Proxy(); return q; }))
                        using (var r = new StreamReader(resp.GetResponseStream(), Encoding.ASCII))
                        {
                            string line; long read = 0;
                            while ((line = r.ReadLine()) != null) { read += line.Length; if (read > 40000000) break; uint s, c; string cc; if (ParseLine(line, out s, out c, out cc)) rows.Add(Tuple.Create(s, c, cc)); }   /* 40 MB at most per list */
                        }
                    }
                    if (rows.Count < 1000) { Program.Log("country lists: too few rows (" + rows.Count + ") - kept the old file"); return; }
                    Directory.CreateDirectory(Path.GetDirectoryName(File));
                    var sb = new StringBuilder("# from the five registries' delegated lists, " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ": start count cc\n");
                    foreach (var x in Merge(rows)) sb.Append(x.Item1).Append(' ').Append(x.Item2).Append(' ').Append(x.Item3).Append('\n');
                    string tmp = File + ".tmp"; System.IO.File.WriteAllText(tmp, sb.ToString()); if (System.IO.File.Exists(File)) System.IO.File.Delete(File); System.IO.File.Move(tmp, File);
                    lock (k) starts = null;
                    Program.Log("country lists: " + rows.Count + " ranges");
                }
                catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("country lists: " + Draw.Trunc(e.Message, 80)); }
                finally { busy = false; }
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
        static bool Load()
        {
            lock (k)
            {
                if (starts != null) return true;
                if (!System.IO.File.Exists(File)) return false;
                var s = new List<uint>(); var e = new List<uint>(); var c = new List<string>();
                foreach (var line in System.IO.File.ReadLines(File))
                {
                    if (line.StartsWith("#", StringComparison.Ordinal)) continue; var f = line.Split(' '); uint a, n;
                    if (f.Length == 3 && uint.TryParse(f[0], out a) && uint.TryParse(f[1], out n) && n > 0) { s.Add(a); e.Add((uint)Math.Min(uint.MaxValue, (ulong)a + n - 1)); c.Add(f[2]); }
                }
                starts = s.ToArray(); ends = e.ToArray(); ccs = c.ToArray(); return true;
            }
        }
        public static void Release() { lock (k) { starts = null; ends = null; ccs = null; } }   /* the map is built: give the memory back */
        public static string Country(string ip)
        {
            IPAddress a; if (!IPAddress.TryParse(ip ?? "", out a) || a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || !Load()) return "";
            uint v = ToU(a); uint[] s, e; string[] c; lock (k) { s = starts; e = ends; c = ccs; }
            if (s == null) return "";
            int i = Array.BinarySearch(s, v); if (i < 0) i = ~i - 1;
            return i >= 0 && v <= e[i] ? c[i] : "";
        }
        // for the self-test
        public static void TestUse(uint[] s, uint[] e, string[] c) { lock (k) { starts = s; ends = e; ccs = c; } }
    }
}
