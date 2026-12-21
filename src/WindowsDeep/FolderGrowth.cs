// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb agreed: storage growth over months): the weekly drive check already keeps the last two walks (what grew this
    // week) and the used space (when it fills). This keeps the 300 biggest folders of every walk, so months can be compared:
    // which folders grew steadily for months, which cache comes back after it was cleaned, where the missing 40 GB went.
    // folders-<drive>-yyyy-MM.csv in the ledger folder (about 30 KB a walk), kept as long as programs are (6 months by default).
    static class FolderGrowth
    {
        static string FileOf(string drive, DateTime t) { return Path.Combine(Ledger.Dir, "folders-" + Letter(drive) + "-" + t.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".csv"); }
        static string Letter(string drive) { var d = (drive ?? "").Trim().TrimEnd('\\', ':'); return d.Length == 1 && char.IsLetter(d[0]) ? d.ToUpperInvariant() : "X"; }
        public static void Add(Storage.Scan s)
        {
            if (s == null || !Cfg.History || s.Partial) return;
            try
            {
                var sb = new StringBuilder(); string day = s.At.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                sb.Append(day).Append(",*used,").Append(s.Used.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                foreach (var kv in DriveCheck.FolderSizes(s).Take(300)) sb.Append(day).Append(',').Append(kv.Key.Replace(',', ';')).Append(',').Append(kv.Value.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                Directory.CreateDirectory(Ledger.Dir); File.AppendAllText(FileOf(s.Drive, s.At), sb.ToString());
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("folder growth: " + e.Message); }
        }
        public sealed class G { public string Path = ""; public long First, Last, Low; public int Points, Rises; public bool Cache, Regrew; public long Delta { get { return Last - First; } } }
        // per folder: its size at the first and last walk in the time asked, how many walks it rose in, a cache that was cleaned and came back
        public static List<G> Read(string drive, DateTime from, out List<long[]> used)
        {
            used = new List<long[]>(); var series = new Dictionary<string, List<Tuple<string, long>>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (Directory.Exists(Ledger.Dir))
                    foreach (var f in Directory.GetFiles(Ledger.Dir, "folders-" + Letter(drive) + "-????-??.csv").OrderBy(x => x, StringComparer.Ordinal))
                        foreach (var line in File.ReadLines(f))
                        {
                            var c = line.Split(','); if (c.Length < 3) continue; DateTime t; long b;
                            if (!DateTime.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || t < from || !long.TryParse(c[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out b)) continue;
                            if (c[1] == "*used") { used.Add(new[] { t.Ticks, b }); continue; }
                            List<Tuple<string, long>> l; if (!series.TryGetValue(c[1], out l)) { if (series.Count >= 5000) continue; series[c[1]] = l = new List<Tuple<string, long>>(); }
                            l.Add(Tuple.Create(c[0], b));
                        }
            }
            catch (Exception e) { if (e is OutOfMemoryException) throw; Program.Log("folder growth read: " + e.Message); }
            return Summarise(series);
        }
        internal static List<G> Summarise(Dictionary<string, List<Tuple<string, long>>> series)
        {
            var r = new List<G>();
            foreach (var kv in series)
            {
                var p = kv.Value.GroupBy(x => x.Item1).Select(x => x.Last()).OrderBy(x => x.Item1, StringComparer.Ordinal).Select(x => x.Item2).ToList(); if (p.Count == 0) continue;
                var g = new G { Path = kv.Key.Replace(';', ','), First = p[0], Last = p[p.Count - 1], Low = p.Min(), Points = p.Count };
                for (int i = 1; i < p.Count; i++) if (p[i] > p[i - 1] + (16L << 20)) g.Rises++;
                g.Cache = Storage.CacheName.IsMatch(System.IO.Path.GetFileName(g.Path.TrimEnd('\\')) ?? "");
                // cleaned and back: fell to under half, then grew back to over 80% of what it was
                for (int i = 1; i < p.Count && !g.Regrew; i++) if (p[i] < p[i - 1] / 2) for (int j = i + 1; j < p.Count; j++) if (p[j] >= p[i - 1] * 0.8) { g.Regrew = true; break; }
                r.Add(g);
            }
            return r;
        }
    }
}
